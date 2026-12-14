#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

using ProcTheme = PryingEyes.Proc.Theme;
using ProcSide = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    /// <summary>
    /// Procedural swaying desert banner with golden eye emblem, crimson or dark-dungeon cloth,
    /// pinned top bar and wind-driven vertex cloth displacement.
    /// </summary>
    public partial class DesertBanner : Node3D
    {
        public const float Width = 1.3f;
        public const float Height = 3.4f;
        public const float Notch = 0.45f;
        private const int Cols = 8;
        private const int Rows = 24;
        private const float PoleHeight = 5.7f;
        private const float BarHeight = 5.25f;

        private MeshInstance3D _clothMeshInstance = null!;
        private Vector3[] _rest = null!;
        private float _phase;
        private bool _wall;

        private static Texture2D? _crimsonEmblem;
        private static Texture2D? _darkEmblem;
        private static ShaderMaterial? _crimsonClothMat;
        private static ShaderMaterial? _darkClothMat;
        private static Shader? _clothShader;
        private static ulong _windFrame = ulong.MaxValue;
        private static double _clothClock, _waveClock;
        private static IDesertAtmosphereState? _weather;

        public bool OnWall => _wall;
        public float MinGap { get; private set; } = float.MaxValue;
        public float TopOffset { get; private set; }
        public float HemOffset { get; private set; }
        public IDesertAtmosphereState? Atmosphere { get; set; }

        public static DesertBanner Place(
            Node3D parent,
            Vector3 at,
            Vector3 facing,
            float phase,
            float scale = 1f,
            bool solid = true,
            bool dark = false)
        {
            var banner = new DesertBanner
            {
                Name = "Banner",
                Position = at,
                Scale = Vector3.One * scale,
                _phase = phase
            };
            Vector3 look = new Vector3(-facing.X, 0f, -facing.Z);
            if (look.LengthSquared() < 1e-4f) look = Vector3.Back;
            banner.Basis = Basis.LookingAt(look.Normalized(), Vector3.Up);
            parent.AddChild(banner);

            var stoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.40f, 0.36f, 0.31f), Roughness = 0.88f };
            var ironMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.18f, 0.20f), Metallic = 0.85f, Roughness = 0.42f };
            var brassMat = new StandardMaterial3D { AlbedoColor = new Color(0.80f, 0.62f, 0.24f), Metallic = 0.88f, Roughness = 0.32f };

            StaticBody3D? body = null;
            if (solid)
            {
                body = new StaticBody3D { Name = "BannerSolid" };
                banner.AddChild(body);
            }

            AddBox(banner, body, "Base", new Vector3(0f, 0.22f, 0f), new Vector3(0.46f, 0.44f, 0.46f), stoneMat);
            float poleHalf = (PoleHeight - 0.44f) * 0.5f;
            AddCyl(banner, body, "Pole", new Vector3(0f, 0.44f + poleHalf, 0f), 0.045f, poleHalf * 2f, ironMat, Basis.Identity);
            AddCyl(banner, null, "Crossbar", new Vector3(0f, BarHeight, 0f), 0.025f, 1.60f, ironMat, Basis.FromEuler(new Vector3(0f, 0f, Mathf.Pi * 0.5f)));
            AddSphere(banner, "PommelL", new Vector3(-0.82f, BarHeight, 0f), 0.045f, brassMat);
            AddSphere(banner, "PommelR", new Vector3(0.82f, BarHeight, 0f), 0.045f, brassMat);
            AddSphere(banner, "FinialOrb", new Vector3(0f, PoleHeight + 0.06f, 0f), 0.085f, brassMat);
            AddCyl(banner, null, "FinialSpike", new Vector3(0f, PoleHeight + 0.26f, 0f), 0.018f, 0.28f, brassMat, Basis.Identity);

            banner.BuildCloth(dark, new Vector3(0f, BarHeight - 0.04f, -0.05f));
            banner.Animate(0f);
            return banner;
        }

        // the banners on a tower's walls (Unity's DesertBanner.Hang), in lengths of the cloth
        private const float WallScale = 3.2f, ArmLen = 0.30f, ClothZ = 0.05f, MaxIn = 0.14f, MinWall = 7.5f;
        private static Material? _bracketMat;

        /// <summary>A banner hung from a wall: an iron bar held out of it by two arms, the cloth in front of the facade.
        /// 'wallPoint' is on the outer face of the wall (x and z; the bar's height is 'barY') and 'outward' the level way
        /// out of it. The wind never drives the cloth into the wall.</summary>
        public static DesertBanner Hang(Node3D parent, Vector3 wallPoint, Vector3 outward, float barY, float phase)
        {
            Vector3 into = -outward.Normalized(); // local z runs into the wall, as in Unity
            var banner = new DesertBanner
            {
                Name = "WallBanner",
                Transform = new Transform3D(
                    new Basis(Vector3.Up.Cross(into) * WallScale, Vector3.Up * WallScale, into * WallScale),
                    new Vector3(wallPoint.X, barY, wallPoint.Z) - into * (ArmLen * WallScale)),
                _phase = phase,
                _wall = true
            };
            parent.AddChild(banner);

            var iron = _bracketMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.18f, 0.20f), Metallic = 0.85f, Roughness = 0.42f };
            AddCyl(banner, null, "Bar", Vector3.Zero, 0.026f, 1.60f, iron, Basis.FromEuler(new Vector3(0f, 0f, Mathf.Pi * 0.5f)));
            var along = Basis.FromEuler(new Vector3(Mathf.Pi * 0.5f, 0f, 0f));
            foreach (float side in new[] { -1f, 1f })
            {
                AddSphere(banner, "Knob", new Vector3(0.82f * side, 0f, 0f), 0.048f, iron);
                AddCyl(banner, null, "Arm", new Vector3(0.5f * side, 0f, (ArmLen + 0.02f) * 0.5f), 0.028f, ArmLen + 0.02f, iron, along);
                AddCyl(banner, null, "Plate", new Vector3(0.5f * side, 0f, ArmLen - 0.018f), 0.07f, 0.075f, iron, along);
            }

            banner.BuildCloth(false, new Vector3(0f, -0.04f, ClothZ));
            banner.Animate(0f);
            return banner;
        }

        public static DesertBanner? OnTower(Node3D parent, Site site)
        {
            if (!site.IsTower || site.state != BuildingState.Intact || site.levels == null) return null;
            int top = site.LevelCount - 1;
            Room? best = null;
            int area = 0;
            foreach (var r in site.levels[top].rooms)
            {
                if (!FlatRoof(r)) continue;
                if (r.W * r.D > area) { area = r.W * r.D; best = r; }
            }
            if (best == null) return null;
            Vector3 face = new Vector3(-best.CenterX, 0f, -best.CenterZ);
            if (face.LengthSquared() < 1f) face = Vector3.Back;
            return Place(parent, new Vector3(best.CenterX, site.LevelY(top) + best.wallH + 0.14f, best.CenterZ), face.Normalized(), ((site.cx * 7 + site.cz * 13) & 15) * 0.4f, 2.0f, false);
        }

        /// <summary>The wall banners of a whole tower: one a side, on the longest outer stretch of the top floor's walls
        /// (at least 7.5 m), under the cornice.</summary>
        public static List<DesertBanner> OnTowerWalls(Node3D parent, Site site)
        {
            var list = new List<DesertBanner>();
            if (!site.IsTower || site.state != BuildingState.Intact || site.levels == null) return list;
            int top = site.LevelCount - 1;
            var plan = site.levels[top];
            for (int si = 0; si < 4; si++)
            {
                var side = (ProcSide)si;
                Room? best = null;
                Seg? run = null;
                int len = 0;
                foreach (var r in plan.rooms)
                {
                    if (!FlatRoof(r)) continue;
                    foreach (var sg in plan.Segments(r, side))
                        if (sg.other < 0 && sg.a1 - sg.a0 > len) { len = sg.a1 - sg.a0; best = r; run = sg; }
                }
                if (best == null || run == null || len < MinWall * 10f) continue;
                float along = (run.a0 + run.a1) * 0.05f, line = Plan.Line(best, side) * 0.1f;
                Vector3 outward = side == ProcSide.S ? Vector3.Forward : side == ProcSide.N ? Vector3.Back : side == ProcSide.W ? Vector3.Left : Vector3.Right;
                Vector3 wall = (Plan.AlongX(side) ? new Vector3(along, 0f, line) : new Vector3(line, 0f, along)) + outward * Facades.FloorBuilder.TH;
                list.Add(Hang(parent, wall, outward, site.LevelY(top) + best.wallH - 0.95f, ((site.cx * 7 + site.cz * 13 + si * 5) & 15) * 0.4f));
            }
            return list;
        }

        public static DesertBanner? OnDungeon(Node3D parent, Site site)
        {
            if (!site.IsDungeon || DesertMode.IsWon(site)) return null;
            var plan = site.IsStack && site.levels != null ? site.levels[site.entrance] : site.plan;
            float baseY = site.IsStack ? site.LevelY(site.entrance) : site.padY;
            Room? best = null;
            int area = 0;
            if (plan != null)
            {
                foreach (var r in plan.rooms)
                {
                    if (!FlatRoof(r)) continue;
                    if (r.W * r.D > area) { area = r.W * r.D; best = r; }
                }
            }
            float phase = ((site.cx * 7 + site.cz * 13) & 15) * 0.4f;
            if (best != null)
            {
                Vector3 face = new Vector3(-best.CenterX, 0f, -best.CenterZ);
                face = face.LengthSquared() < 1f ? Vector3.Forward : face.Normalized();
                // on a theatre the mast stands on the ridge of the pitched roof (FloorBuilder.Theatre.cs)
                float roof = TheatreDress.Lift(plan!, best);
                return Place(parent, new Vector3(best.CenterX, baseY + best.wallH + 0.14f + roof, best.CenterZ), face, phase, 2.0f, false, true);
            }
            // no flat roof: a mast on the sand, by the corner of the footprint nearest to the cathedral
            float ax = MathF.Abs(site.fx0) < MathF.Abs(site.fx1) ? site.fx0 : site.fx1;
            float az = MathF.Abs(site.fz0) < MathF.Abs(site.fz1) ? site.fz0 : site.fz1;
            Vector3 toward = new Vector3(-ax, 0f, -az);
            toward = toward.LengthSquared() < 1f ? Vector3.Forward : toward.Normalized();
            return Place(parent, new Vector3(ax, baseY, az) + toward * 3f, toward, phase, 1.6f, false, true);
        }

        private static bool FlatRoof(Room r) =>
            !(r.IsLift || r.noCeil || r.ruined || r.Open || r.ceil == CeilKind.Open || r.kind == RoomKind.Campanile
              || (r.ceil == CeilKind.Gable && r.ridgeH - r.wallH > 0.4f)
              || ((r.ceil == CeilKind.BarrelRound || r.ceil == CeilKind.BarrelPointed) && r.ridgeH - r.wallH > 0.3f));

        public override void _Process(double delta)
        {
            // the cloth moves on the GPU (ClothShader): the first banner each frame moves the clocks all of them share, in
            // the weather's wind (the cathedral's own banners are given none: they wave in the same wind as the rest)
            if (Atmosphere != null) _weather = Atmosphere;
            ulong frame = Engine.GetProcessFrames();
            if (frame == _windFrame) return;
            _windFrame = frame;
            if (_weather is GodotObject gone && !GodotObject.IsInstanceValid(gone)) _weather = null;
            float wind = Wind(_weather);
            _clothClock += delta;
            _waveClock += delta * (2.6 + wind * 2.1);   // a stronger wind runs the wave faster, without a jump
            SetWind(_crimsonClothMat, wind);
            SetWind(_darkClothMat, wind);
        }

        private static float Wind(IDesertAtmosphereState? atmosphere) =>
            atmosphere != null ? MathF.Max(0.25f, atmosphere.WindIntensity + atmosphere.GustIntensity * 0.8f) : 0.45f;

        private static void SetWind(ShaderMaterial? mat, float wind)
        {
            if (mat == null) return;
            mat.SetShaderParameter("wind", wind);
            mat.SetShaderParameter("wave", (float)(_waveClock % Math.Tau));
            mat.SetShaderParameter("flutter", (float)(_clothClock * 6.5 % Math.Tau));
            mat.SetShaderParameter("sway", (float)(_clothClock * 1.9 % Math.Tau));
        }

        private void BuildCloth(bool dark, Vector3 localPos)
        {
            int cols = Cols + 1;
            int rows = Rows + 1;
            int halfVerts = cols * rows;
            int total = halfVerts * 2;
            _rest = new Vector3[total];
            var norms = new Vector3[total];
            var uvs = new Vector2[total];

            for (int r = 0; r < rows; r++)
            {
                float v = r / (float)Rows;
                for (int c = 0; c < cols; c++)
                {
                    float u = c / (float)Cols;
                    float x = (u - 0.5f) * Width;
                    float tailDip = Mathf.Abs(u - 0.5f) * 2f;
                    float len = Height - Notch * (1f - tailDip);
                    float y = -v * len;
                    var p = new Vector3(x, y, 0f);
                    int i0 = r * cols + c;
                    int i1 = halfVerts + i0;
                    _rest[i0] = p;
                    _rest[i1] = p;
                    uvs[i0] = new Vector2(u, v);
                    uvs[i1] = new Vector2(u, v);
                    norms[i0] = Vector3.Forward;
                    norms[i1] = Vector3.Back;
                }
            }

            var tris = new List<int>(Rows * Cols * 12);
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    int a = r * cols + c;
                    int b = a + 1;
                    int d = a + cols;
                    int e = d + 1;
                    // Front (-Z) & Back (+Z)
                    tris.Add(a); tris.Add(d); tris.Add(e);
                    tris.Add(a); tris.Add(e); tris.Add(b);
                    int a2 = halfVerts + a;
                    int b2 = halfVerts + b;
                    int d2 = halfVerts + d;
                    int e2 = halfVerts + e;
                    tris.Add(a2); tris.Add(e2); tris.Add(d2);
                    tris.Add(a2); tris.Add(b2); tris.Add(e2);
                }
            }

            // the cloth at rest, uploaded once: the shader waves it
            var mesh = new ArrayMesh();
            using (var arrays = new Godot.Collections.Array())
            {
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = _rest;
                arrays[(int)Mesh.ArrayType.Normal] = norms;
                arrays[(int)Mesh.ArrayType.TexUV] = uvs;
                arrays[(int)Mesh.ArrayType.Index] = tris.ToArray();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoLods);
            }

            _clothMeshInstance = new MeshInstance3D
            {
                Name = "Cloth",
                Mesh = mesh,
                Position = localPos,
                MaterialOverride = dark ? GetDarkClothMat() : GetCrimsonClothMat(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                ExtraCullMargin = 0.6f   // the wind carries the cloth out of its box at rest
            };
            AddChild(_clothMeshInstance);
            _clothMeshInstance.SetInstanceShaderParameter("phase", _phase);
            _clothMeshInstance.SetInstanceShaderParameter("on_wall", _wall ? 1f : 0f);
        }

        /// <summary>Where the cloth stands at a time, as ClothShader puts it: how far its top and its hem are from rest, and
        /// (on a wall) the narrowest gap left between it and the wall.</summary>
        private void Animate(float timeSec)
        {
            if (_rest == null) return;
            float wind = Wind(Atmosphere);
            float topOff = 0f;
            float hemOff = 0f;
            int cols = Cols + 1;
            int rows = Rows + 1;

            for (int r = 0; r < rows; r++)
            {
                float v = r / (float)Rows;
                float weight = v * v;
                for (int c = 0; c < cols; c++)
                {
                    float u = c / (float)Cols;
                    float wave = Mathf.Sin(timeSec * (2.6f + wind * 2.1f) - v * 5.2f + u * 1.4f + _phase);
                    float flutter = Mathf.Sin(timeSec * 6.5f - v * 9f + u * 3.1f + _phase * 2f) * 0.25f;
                    float z = -(0.28f * wind + 0.16f * (wave + flutter) * wind) * weight;
                    // on a wall +z is into it: pushed there the cloth lies on it softly and never goes in
                    if (_wall && z > 0f) z = MathF.Min(z * 0.25f, MaxIn);
                    float dx = Mathf.Sin(timeSec * 1.9f + v * 3f + _phase) * 0.08f * wind * weight;

                    float mag = new Vector2(dx, z).Length();
                    if (r == 0 && mag > topOff) topOff = mag;
                    if (r == Rows && mag > hemOff) hemOff = mag;
                    if (_wall) MinGap = MathF.Min(MinGap, (ArmLen - ClothZ - z) * WallScale);
                }
            }

            TopOffset = topOff;
            HemOffset = hemOff;
        }

        // passed on purpose: Godot's binding makes empty ones itself and the collector can take them mid call
        private static readonly Godot.Collections.Array<Godot.Collections.Array> NoShapes = new();
        private static readonly Godot.Collections.Dictionary NoLods = new();

        /// <summary>The cloth waving in the wind, moved on the GPU: Animate does the same sums on the CPU. Its 'wave',
        /// 'flutter' and 'sway' are phases the CPU keeps running (_Process); +z is into the wall a wall banner hangs from.</summary>
        private const string ClothShader = @"
shader_type spatial;

uniform sampler2D emblem : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float roughness_value = 0.86;
uniform float wind = 0.45;
uniform float wave = 0.0;
uniform float flutter = 0.0;
uniform float sway = 0.0;
instance uniform float phase = 0.0;
instance uniform float on_wall = 0.0;

void vertex() {
	float u = UV.x;
	float v = UV.y;
	float weight = v * v;
	float w = sin(wave - v * 5.2 + u * 1.4 + phase) + 0.25 * sin(flutter - v * 9.0 + u * 3.1 + phase * 2.0);
	float z = -(0.28 * wind + 0.16 * w * wind) * weight;
	if (on_wall > 0.5 && z > 0.0) {
		z = min(z * 0.25, 0.14);
	}
	VERTEX.x += sin(sway + v * 3.0 + phase) * 0.08 * wind * weight;
	VERTEX.z += z;
}

void fragment() {
	ALBEDO = texture(emblem, UV).rgb;
	ROUGHNESS = roughness_value;
}
";

        private static ShaderMaterial GetCrimsonClothMat() => _crimsonClothMat ??= ClothMaterial(_crimsonEmblem ??= BuildEmblemTexture(false), 0.86f);

        private static ShaderMaterial GetDarkClothMat() => _darkClothMat ??= ClothMaterial(_darkEmblem ??= BuildEmblemTexture(true), 0.88f);

        private static ShaderMaterial ClothMaterial(Texture2D emblem, float roughness)
        {
            _clothShader ??= new Shader { Code = ClothShader };
            var mat = new ShaderMaterial { Shader = _clothShader };
            mat.SetShaderParameter("emblem", emblem);
            mat.SetShaderParameter("roughness_value", roughness);
            SetWind(mat, 0.45f);
            return mat;
        }

        private static Texture2D BuildEmblemTexture(bool dark)
        {
            const int W = 128, H = 256;
            var img = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
            Color baseCol = dark ? new Color(0.08f, 0.10f, 0.16f) : new Color(0.55f, 0.10f, 0.10f);
            Color gold = dark ? new Color(0.45f, 0.68f, 0.92f) : new Color(0.90f, 0.72f, 0.24f);
            Color darkPupil = new Color(0.03f, 0.03f, 0.04f);

            for (int y = 0; y < H; y++)
            {
                float v = y / (float)(H - 1);
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)(W - 1);
                    float weave = ((x + y) % 2 == 0 ? 0.03f : -0.02f) + Mathf.Sin(u * 40f) * 0.015f;
                    float weather = Mathf.Clamp(1f - Mathf.Max(0f, v - 0.65f) * 0.9f, 0.5f, 1f);
                    Color c = new Color(baseCol.R * weather + weave, baseCol.G * weather + weave * 0.5f, baseCol.B * weather + weave * 0.5f, 1f);

                    // Golden side borders
                    if (u < 0.07f || u > 0.93f || v < 0.035f) c = gold;

                    // Eye emblem centered at (0.5, 0.36)
                    float dx = (u - 0.5f) * 2f;
                    float dy = (v - 0.36f) * 3.6f;
                    if (PryingEyes.Edition.Pirate) c = SkullAndBones(dx, dy, c, new Color(0.86f, 0.82f, 0.70f), darkPupil);
                    else
                    {
                        float eyeOuter = dx * dx + dy * dy * 1.45f;
                        float iris = dx * dx + dy * dy;
                        if (eyeOuter < 0.38f && eyeOuter > 0.28f) c = gold;
                        else if (iris < 0.055f) c = darkPupil;
                        else if (iris < 0.13f) c = gold;

                        // Rays below eye
                        float rayAngle = Mathf.Atan2(dy, dx);
                        float rayDist = Mathf.Sqrt(dx * dx + dy * dy);
                        if (rayDist > 0.42f && rayDist < 0.85f && MathF.Abs(Mathf.Sin(rayAngle * 6f)) > 0.92f)
                            c = gold;
                    }

                    img.SetPixel(x, y, c);
                }
            }
            img.GenerateMipmaps();   // seen from afar the emblem would shimmer without them
            return ImageTexture.CreateFromImage(img);
        }

        /// <summary>Pirati dei Kalewi's emblem on the banners, in the eye's place: a skull over two crossed bones, at (dx, dy)
        /// from its middle, dy going down; elsewhere the cloth as it was.</summary>
        private static Color SkullAndBones(float dx, float dy, Color cloth, Color bone, Color hole)
        {
            float Round(float x, float y) => Mathf.Sqrt((dx - x) * (dx - x) + (dy - y) * (dy - y));
            float Bone(float x0, float y0, float x1, float y1)
            {
                float bx = x1 - x0, by = y1 - y0, t = Mathf.Clamp(((dx - x0) * bx + (dy - y0) * by) / (bx * bx + by * by), 0f, 1f);
                return Round(x0 + bx * t, y0 + by * t);
            }
            if (Round(-0.14f, 0.02f) < 0.095f || Round(0.14f, 0.02f) < 0.095f || Round(0f, 0.17f) < 0.045f) return hole;
            if (dy > 0.28f && dy < 0.40f && (MathF.Abs(dx) < 0.012f || MathF.Abs(MathF.Abs(dx) - 0.085f) < 0.012f)) return hole;
            if (Round(0f, -0.04f) < 0.36f || (MathF.Abs(dx) < 0.19f && dy > 0.12f && dy < 0.40f)) return bone;
            if (Bone(-0.50f, 0.54f, 0.50f, 0.84f) < 0.055f || Bone(-0.50f, 0.84f, 0.50f, 0.54f) < 0.055f) return bone;
            foreach (float x in new[] { -0.52f, 0.52f })
                foreach (float y in new[] { 0.53f, 0.85f })
                    if (Round(x, y - 0.035f) < 0.075f || Round(x, y + 0.035f) < 0.075f) return bone;
            return cloth;
        }

        private static void AddBox(Node3D parent, StaticBody3D? body, string name, Vector3 pos, Vector3 size, Material mat)
        {
            var mi = new MeshInstance3D
            {
                Name = name,
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = mat,
                Position = pos
            };
            parent.AddChild(mi);
            if (body != null)
            {
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = pos });
            }
        }

        private static void AddCyl(Node3D parent, StaticBody3D? body, string name, Vector3 pos, float r, float h, Material mat, Basis rot)
        {
            var mi = new MeshInstance3D
            {
                Name = name,
                Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = h, RadialSegments = 10 },
                MaterialOverride = mat,
                Transform = new Transform3D(rot, pos)
            };
            parent.AddChild(mi);
            if (body != null)
            {
                body.AddChild(new CollisionShape3D
                {
                    Shape = new CylinderShape3D { Radius = r, Height = h },
                    Transform = new Transform3D(rot, pos)
                });
            }
        }

        private static void AddSphere(Node3D parent, string name, Vector3 pos, float r, Material mat)
        {
            parent.AddChild(new MeshInstance3D
            {
                Name = name,
                Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 8, Rings = 4 },
                MaterialOverride = mat,
                Position = pos
            });
        }
    }
}
