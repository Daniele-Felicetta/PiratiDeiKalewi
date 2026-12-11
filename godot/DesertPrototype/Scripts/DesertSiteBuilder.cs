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
    public sealed class ShellStyle
    {
        public Material Wall = null!;
        public Material Floor = null!;
        public Material Ceiling = null!;
        public Material Stair = null!;
    }

    /// <summary>The materials of the port's own room shells by theme: walls, floors, ceilings and stairs. These are the
    /// insides of the cathedral and the stairs; the rooms of the buildings and dungeons are dressed one by one
    /// (DesertInteriors), and what is seen from outdoors is drawn by Scripts/Facades.</summary>
    public static class ShellKit
    {
        private static readonly Dictionary<int, ShellStyle> Cache = new();
        private static Texture2D? _texStone, _texStoneNorm, _texWood, _texPlaster, _texPlasterNorm;

        private const float PlasterGain = 1.35f;
        private const float StoneGain = 1.25f;
        private const float ColdGain = 1.35f;

        private static Color Wash(float r, float g, float b)
        {
            float m = (r + g + b) / 3f;
            return new Color(
                Mathf.Lerp(r, m, 0.35f) * PlasterGain,
                Mathf.Lerp(g, m, 0.35f) * PlasterGain,
                Mathf.Lerp(b, m, 0.35f) * PlasterGain);
        }

        private static readonly Color[] Plaster =
        {
            Wash(0.84f, 0.74f, 0.58f),
            Wash(0.82f, 0.66f, 0.44f),
            Wash(0.80f, 0.56f, 0.47f),
            Wash(0.88f, 0.85f, 0.80f),
            Wash(0.62f, 0.71f, 0.80f),
            Wash(0.70f, 0.72f, 0.52f)
        };

        private static readonly Color[] Stone =
        {
            new Color(0.68f * StoneGain, 0.62f * StoneGain, 0.55f * StoneGain),
            new Color(0.56f * StoneGain, 0.60f * StoneGain, 0.64f * StoneGain),
            new Color(0.45f * StoneGain, 0.45f * StoneGain, 0.48f * StoneGain),
            new Color(0.74f * StoneGain, 0.63f * StoneGain, 0.48f * StoneGain)
        };

        private static readonly Color[] Cold =
        {
            new Color(0.68f * ColdGain, 0.68f * ColdGain, 0.69f * ColdGain),
            new Color(0.72f * ColdGain, 0.70f * ColdGain, 0.56f * ColdGain),
            new Color(0.58f * ColdGain, 0.65f * ColdGain, 0.72f * ColdGain)
        };

        // Unity's theatre walls: its dark plaster (tint 0.44) times the palette, doubled
        private static readonly Color[] Dark =
        {
            new Color(0.88f, 0.86f, 0.84f),
            new Color(1.67f, 0.77f, 0.76f),
            new Color(0.84f, 0.96f, 1.09f)
        };

        private static Material MakePbr(Color color, float roughness, Texture2D? albedo = null, Texture2D? normal = null)
        {
            var m = new StandardMaterial3D { AlbedoColor = color, Roughness = roughness };
            if (albedo != null)
            {
                m.AlbedoTexture = albedo;
                m.Uv1Triplanar = true;
                m.Uv1Scale = new Vector3(0.45f, 0.45f, 0.45f);
            }
            if (normal != null)
            {
                m.NormalEnabled = true;
                m.NormalTexture = normal;
            }
            return m;
        }

        public static ShellStyle For(ProcTheme theme, bool church, int palette)
        {
            palette = palette < 0 ? -palette : palette;
            int key = ((int)theme * 2 + (church ? 1 : 0)) * 64 + (palette & 63);
            if (Cache.TryGetValue(key, out var cached)) return cached;

            _texStone ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_muro_base.png");
            _texStoneNorm ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_muro_normal.png");
            _texPlaster ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/intonaco_base.png");
            _texPlasterNorm ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/intonaco_normal.png");
            _texWood ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/noce_base.png");

            var st = new ShellStyle();
            if (church && PryingEyes.Edition.Pirate)
            {
                // the island-ship's rooms and the stairs of a tower: planks, a deck underfoot, dark timber overhead
                var plank = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/parquet_base.png");
                var grain = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/parquet_normal.png");
                float warm = palette % 3 == 1 ? 0.84f : palette % 3 == 2 ? 1.14f : 1f;
                st.Wall = MakePbr(new Color(2.1f * warm, 1.75f * warm, 1.4f * warm), 0.72f, plank, grain);
                st.Floor = MakePbr(new Color(1.55f, 1.35f, 1.15f), 0.7f, plank, grain);
                st.Ceiling = MakePbr(new Color(1.7f, 1.45f, 1.2f), 0.8f, _texWood);
                st.Stair = st.Ceiling;
            }
            else if (church)
            {
                Color c = Stone[palette % Stone.Length];
                st.Wall = MakePbr(c, 0.88f, _texStone, _texStoneNorm);
                st.Floor = MakePbr(c * 0.62f, 0.90f, _texStone, _texStoneNorm);
                st.Ceiling = MakePbr(c * 1.12f, 0.82f, _texStone, _texStoneNorm);
                st.Stair = st.Ceiling;
            }
            else
            {
                if (theme == ProcTheme.Teatro)
                {
                    st.Wall = MakePbr(Dark[palette % Dark.Length], 0.86f, _texPlaster, _texPlasterNorm);
                    st.Floor = MakePbr(new Color(0.34f, 0.32f, 0.31f), 0.90f, _texStone);
                    st.Ceiling = MakePbr(new Color(0.78f, 0.64f, 0.42f), 0.78f, _texStone);
                }
                else if (theme == ProcTheme.Sanatorio)
                {
                    st.Wall = MakePbr(Cold[palette % Cold.Length], 0.85f, _texPlaster, _texPlasterNorm);
                    st.Floor = MakePbr(new Color(0.42f, 0.44f, 0.45f), 0.90f, _texStone);
                    st.Ceiling = MakePbr(new Color(0.76f, 0.76f, 0.74f), 0.80f, _texStone);
                }
                else
                {
                    st.Wall = MakePbr(Plaster[palette % Plaster.Length], 0.88f, _texPlaster, _texPlasterNorm);
                    st.Floor = MakePbr(new Color(0.46f, 0.40f, 0.33f), 0.90f, _texStone);
                    st.Ceiling = MakePbr(new Color(0.84f, 0.76f, 0.62f), 0.82f, _texStone);
                }
                st.Stair = MakePbr(new Color(0.24f, 0.31f, 0.22f), 0.72f, _texWood);
            }

            Cache[key] = st;
            return st;
        }
    }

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
        private ArrayMesh _clothMesh = null!;
        private Vector3[] _rest = null!;
        private Vector3[] _pos = null!;
        private Vector3[] _norms = null!;
        private Vector2[] _uvs = null!;
        private int[] _tris = null!;
        private int _halfVerts;
        private float _phase;
        private int _slot;
        private int _frameTick;
        private bool _wall;

        private static Texture2D? _crimsonEmblem;
        private static Texture2D? _darkEmblem;
        private static Material? _crimsonClothMat;
        private static Material? _darkClothMat;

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
                _phase = phase,
                _slot = Mathf.FloorToInt(phase * 10f) % 3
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
                _slot = Mathf.FloorToInt(phase * 10f) % 3,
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
            _frameTick++;
            if ((_frameTick + _slot) % 2 != 0 && Scale.X > 1.5f) return;
            Animate((float)Time.GetTicksMsec() * 0.001f);
        }

        private void BuildCloth(bool dark, Vector3 localPos)
        {
            int cols = Cols + 1;
            int rows = Rows + 1;
            _halfVerts = cols * rows;
            int total = _halfVerts * 2;
            _rest = new Vector3[total];
            _pos = new Vector3[total];
            _norms = new Vector3[total];
            _uvs = new Vector2[total];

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
                    int i1 = _halfVerts + i0;
                    _rest[i0] = p;
                    _rest[i1] = p;
                    _pos[i0] = p;
                    _pos[i1] = p;
                    _uvs[i0] = new Vector2(u, v);
                    _uvs[i1] = new Vector2(u, v);
                    _norms[i0] = Vector3.Forward;
                    _norms[i1] = Vector3.Back;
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
                    int a2 = _halfVerts + a;
                    int b2 = _halfVerts + b;
                    int d2 = _halfVerts + d;
                    int e2 = _halfVerts + e;
                    tris.Add(a2); tris.Add(e2); tris.Add(d2);
                    tris.Add(a2); tris.Add(b2); tris.Add(e2);
                }
            }
            _tris = tris.ToArray();

            _clothMesh = new ArrayMesh();
            UploadClothMesh();

            _clothMeshInstance = new MeshInstance3D
            {
                Name = "Cloth",
                Mesh = _clothMesh,
                Position = localPos,
                MaterialOverride = dark ? GetDarkClothMat() : GetCrimsonClothMat(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            AddChild(_clothMeshInstance);
        }

        private void Animate(float timeSec)
        {
            if (_clothMesh == null) return;
            float wind = Atmosphere != null ? MathF.Max(0.25f, Atmosphere.WindIntensity + Atmosphere.GustIntensity * 0.8f) : 0.45f;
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
                    int i0 = r * cols + c;
                    int i1 = _halfVerts + i0;
                    Vector3 basePos = _rest[i0];

                    float wave = Mathf.Sin(timeSec * (2.6f + wind * 2.1f) - v * 5.2f + u * 1.4f + _phase);
                    float flutter = Mathf.Sin(timeSec * 6.5f - v * 9f + u * 3.1f + _phase * 2f) * 0.25f;
                    float z = -(0.28f * wind + 0.16f * (wave + flutter) * wind) * weight;
                    // on a wall +z is into it: pushed there the cloth lies on it softly and never goes in
                    if (_wall && z > 0f) z = MathF.Min(z * 0.25f, MaxIn);
                    float dx = Mathf.Sin(timeSec * 1.9f + v * 3f + _phase) * 0.08f * wind * weight;

                    Vector3 moved = new Vector3(basePos.X + dx, basePos.Y, basePos.Z + z);
                    _pos[i0] = moved;
                    _pos[i1] = moved;

                    float mag = moved.DistanceTo(basePos);
                    if (r == 0 && mag > topOff) topOff = mag;
                    if (r == Rows && mag > hemOff) hemOff = mag;
                    if (_wall) MinGap = MathF.Min(MinGap, (ArmLen - ClothZ - z) * WallScale);
                }
            }

            TopOffset = topOff;
            HemOffset = hemOff;
            UploadClothMesh();
        }

        // passed on purpose: Godot's binding makes empty ones itself and the collector can take them mid call
        private static readonly Godot.Collections.Array<Godot.Collections.Array> NoShapes = new();
        private static readonly Godot.Collections.Dictionary NoLods = new();

        private void UploadClothMesh()
        {
            _clothMesh.ClearSurfaces();
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _pos;
            arrays[(int)Mesh.ArrayType.Normal] = _norms;
            arrays[(int)Mesh.ArrayType.TexUV] = _uvs;
            arrays[(int)Mesh.ArrayType.Index] = _tris;
            _clothMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoLods);
        }

        private static Material GetCrimsonClothMat()
        {
            if (_crimsonClothMat != null) return _crimsonClothMat;
            _crimsonEmblem ??= BuildEmblemTexture(false);
            _crimsonClothMat = new StandardMaterial3D
            {
                AlbedoTexture = _crimsonEmblem,
                Roughness = 0.86f
            };
            return _crimsonClothMat;
        }

        private static Material GetDarkClothMat()
        {
            if (_darkClothMat != null) return _darkClothMat;
            _darkEmblem ??= BuildEmblemTexture(true);
            _darkClothMat = new StandardMaterial3D
            {
                AlbedoTexture = _darkEmblem,
                Roughness = 0.88f
            };
            return _darkClothMat;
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

    /// <summary>
    /// Builds the places of the desert: each floor's shell with its outside (Scripts/Facades), room-by-room FBX furniture
    /// dressing, RareFinds tower relics/chests, free WallBuy weapon panels, and DungeonGate entries.
    /// </summary>
    public static class DesertSiteBuilder
    {
        /// <summary>The floor's own walkable mesh, from its walls and furniture, so whoever keeps it goes round through the
        /// doors (Unity bakes the buildings into its navigation too). On a layer of its own: the sand's mesh runs under the
        /// walls.</summary>
        public static void BakeUnitNavigation(Node3D unit)
        {
            var mesh = new NavigationMesh
            {
                GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders,
                CellSize = 0.25f,
                CellHeight = 0.25f,
                AgentRadius = 0.25f, // more would close the 1.2 m passages on the grid
                AgentHeight = 1.75f,
                AgentMaxClimb = 0.5f
            };
            using var geometry = new NavigationMeshSourceGeometryData3D();
            NavigationServer3D.ParseSourceGeometryData(mesh, geometry, unit);
            NavigationServer3D.BakeFromSourceGeometryData(mesh, geometry);
            unit.AddChild(new NavigationRegion3D { Name = "Navigation", NavigationLayers = DesertEnemyDirector.IndoorNavLayer, NavigationMesh = mesh });
        }

        public static Node3D BuildUnitShellGeometry(Site site, Plan plan, int unitIndex, int totalUnits, Node3D unitRoot)
        {
            var st = ShellKit.For(plan.theme, site.church, site.palette);

            // 1. Interior structural floor + walls, and the paving of the terraces (open to the sky: no shell of theirs)
            var roomBoxes = new List<RoomBox>(plan.rooms.Count);
            foreach (var room in plan.rooms)
            {
                if (room.Open) continue;
                roomBoxes.Add(RoomBoxFromPlan(room, DesertInteriors.Of(room, plan.theme, plan.catacombe)));
            }
            var openings = new List<WallOpening>(plan.openings.Count);
            foreach (var op in plan.openings)
            {
                openings.Add(new WallOpening(
                    op.alongX,
                    op.line * 0.1f,
                    op.Lo * 0.1f,
                    op.Hi * 0.1f,
                    op.sill,
                    op.top,
                    op.Gap,
                    op.Pointed,
                    op.RiseFactor));
            }
            unitRoot.AddChild(RoomPlanMeshBuilder.BuildFloor("Shell", 0f, roomBoxes, openings, st.Wall, st.Floor, st.Ceiling));
            BuildTerraces(plan, unitRoot);

            // 2. What is seen of it from outdoors: of a catacomb, only the floor at its mouth
            if (!site.IsCatacomb || unitIndex == site.entrance)
                BuildOutside(site, plan, unitIndex, unitRoot);

            // 3. Multi-story stairs & tower exterior east balcony
            if (site.IsStack)
            {
                var stairRoom = plan.rooms[0];
                bool hasUpper = unitIndex < totalUnits - 1;
                bool roofExit = site.IsTower && !hasUpper;
                // Every level, as Unity does (DesertStairs.Build): above the ground floor the stair room has no
                // floor, and this is what puts the entry landing back, on the top floor too.
                const float StairWall = Facades.FloorBuilder.TH;
                float ix0 = stairRoom.x0 * 0.1f + StairWall;
                float ix1 = stairRoom.x1 * 0.1f - StairWall;
                float iz0 = stairRoom.z0 * 0.1f + StairWall;
                float iz1 = stairRoom.z1 * 0.1f - StairWall;
                unitRoot.AddChild(StairMeshBuilder.CreateDoubleFlightInRoom(
                    "Stairs", 0f, ix0, ix1, iz0, iz1, StairWall,
                    stairRoom.noFloor, hasUpper, roofExit, PlanGen.LevelHeight, st.Stair));
                if (site.IsTower && unitIndex != site.entrance)
                    BuildTowerBalcony(unitRoot, plan.rooms[PlanGen.StackRooms - 1], Facades.FacadeKit.Tower(TowerLookOf(site)));
            }

            return unitRoot;
        }

        /// <summary>The floor with the roof: a house has only one, a tower's is at the top, a catacomb's at its mouth.</summary>
        public static bool TopFloor(Site site, int unit) =>
            !site.IsStack || (site.IsTower ? unit == site.LevelCount - 1 : unit == site.entrance);

        public static TowerLook TowerLookOf(Site site) =>
            TowerDress.LookFor(site.seed, site.church, site.theme == ProcTheme.Sanatorio, site.state == BuildingState.Ruin);

        /// <summary>Tells the facade drawing which place and floor it draws (Unity's FloorBuilder statics): a tower has its
        /// own stone or brick, and only walls that stand on the ground have sand drifted against them.</summary>
        public static void SetFacadeSite(Site site, int unit, bool drift)
        {
            Facades.FloorBuilder.FacadeTower = site.IsTower ? TowerLookOf(site) : null;
            Facades.FloorBuilder.FacadeLevel = unit;
            Facades.FloorBuilder.FacadeLevels = site.LevelCount;
            Facades.FloorBuilder.FacadeDrift = drift;
        }

        public static void ClearFacadeSite()
        {
            Facades.FloorBuilder.FacadeTower = null;
            Facades.FloorBuilder.FacadeDrift = false;
        }

        /// <summary>What of a floor is seen from outdoors, drawn as Unity draws it (Scripts/Facades): the outer faces of its
        /// walls, the facade (towers and theatres have their own), on the top floor the roofs, merlons and turrets, and what
        /// of all this stops a walker or can be stood on.</summary>
        private static void BuildOutside(Site site, Plan plan, int unit, Node3D unitRoot)
        {
            bool top = TopFloor(site, unit);
            SetFacadeSite(site, unit, !site.IsStack || unit == site.entrance);
            var drawing = new Facades.MeshBuilder();
            var roof = new Facades.MeshBuilder();
            var solids = new List<(Facades.Vector3 centre, Facades.Vector3 size)>();
            Material? tower = site.IsTower ? Facades.FacadeKit.Tower(TowerLookOf(site)).wall : null;
            Facades.FloorBuilder.Skins(plan, drawing, r => tower ?? (plan.theme == ProcTheme.Guardaroba
                ? Facades.FacadeKit.Kit("mur_pietra")
                : Facades.FacadeKit.For(plan.theme, r.church, site.palette).wall), solids);
            Facades.FloorBuilder.FacadeBuild(plan, 0f, site.palette, top, site.IsStack && top, false, true, drawing, null,
                0, int.MaxValue, site.IsTower && top, top ? roof : null);
            ClearFacadeSite();
            Facades.FloorBuilder.Glazing(plan, drawing, site.IsTower);
            drawing.Flush(unitRoot, "Facade");
            AddOutsideSolid(unitRoot, "FacadeSolid", solids, roof);
        }

        /// <summary>The paving of a floor's terraces.</summary>
        private static void BuildTerraces(Plan plan, Node3D unitRoot)
        {
            var slabs = new Facades.MeshBuilder();
            var solids = new List<(Facades.Vector3 centre, Facades.Vector3 size)>();
            foreach (var r in plan.rooms)
            {
                if (!r.Open || r.noFloor || r.IsLift) continue;
                var size = new Vector3(r.W * 0.1f, 0.16f, r.D * 0.1f);
                var centre = new Vector3(r.CenterX, -0.08f, r.CenterZ);
                slabs.Box(Facades.FacadeKit.Kit("pav_lastre"), centre, size);
                solids.Add((centre, size));
            }
            slabs.Flush(unitRoot, "Terraces");
            AddOutsideSolid(unitRoot, "TerracesSolid", solids, null);
        }

        /// <summary>The physics of something drawn outdoors: boxes (parapets, piers) and the roofs one can stand on.</summary>
        public static void AddOutsideSolid(Node3D parent, string name,
            List<(Facades.Vector3 centre, Facades.Vector3 size)> boxes, Facades.MeshBuilder? roof)
        {
            bool roofed = roof != null && !roof.Empty;
            if (boxes.Count == 0 && !roofed) return;
            var body = new StaticBody3D { Name = name };
            parent.AddChild(body);
            foreach (var (centre, size) in boxes)
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = centre });
            if (!roofed) return;
            // held until the end: a mesh nothing else holds can be collected while the engine still reads it
            using var mesh = roof!.ToMesh(name);
            var shape = mesh.CreateTrimeshShape();
            shape.BackfaceCollision = true;
            body.AddChild(new CollisionShape3D { Shape = shape });
        }

        /// <summary>The balcony on the east side of a tower's upper floor, where the grapple and the climbers get in (Unity's
        /// DesertTowerTraversal): the stone as the facade draws it, with its landing, parapet and corbels solid.</summary>
        public static void BuildTowerBalcony(Node3D floorRoot, Room room, Facades.FacadeStyle stone)
        {
            var balcony = new Node3D
            {
                Name = "TowerBalcony",
                Position = new Vector3(room.x1 * 0.1f + Facades.FloorBuilder.TH - 0.04f, 0f, PlanGen.TowerBalconyCenter(room) * 0.1f)
            };
            floorRoot.AddChild(balcony);
            Facades.FloorBuilder.TowerBalconyDress(balcony, stone);
            AddOutsideSolid(balcony, "BalconySolid", new List<(Facades.Vector3 centre, Facades.Vector3 size)>
            {
                (new Vector3(0.85f, -0.13f, 0f), new Vector3(1.78f, 0.26f, 2.42f)),   // the landing
                (new Vector3(1.65f, 0.45f, 0f), new Vector3(0.20f, 0.90f, 2.38f)),    // the outer parapet
                (new Vector3(1.65f, 0.94f, 0f), new Vector3(0.27f, 0.10f, 2.48f)),    // its coping
                (new Vector3(0.35f, -0.43f, -0.78f), new Vector3(0.80f, 0.38f, 0.27f)),
                (new Vector3(0.35f, -0.43f, 0.78f), new Vector3(0.80f, 0.38f, 0.27f))
            }, null);
        }

        public static RoomBox RoomBoxFromPlan(Room r, RoomSurfaces surfaces = null)
        {
            // Ruined rooms are open to the sky (the cathedral nave until the vaults are built, collapsed halls), and the
            // walls of a crumbled one end in teeth.
            return new RoomBox(r.x0 * 0.1f, r.z0 * 0.1f, r.x1 * 0.1f, r.z1 * 0.1f, r.wallH, !r.noFloor, !r.noCeil && !r.ruined && !r.Open,
                Facades.FloorBuilder.BrokenTops(r), surfaces);
        }

        // what stands out in a room; everything else has its back to a wall
        private static readonly string[] OutInTheRoom = { "arr_tavolo", "arr_tavolo_acciaio", "arr_tavolino" };
        private static readonly ProcSide[] Sides = { ProcSide.S, ProcSide.N, ProcSide.W, ProcSide.E };
        private const float WallFace = Facades.FloorBuilder.TH + 0.02f;

        /// <summary>
        /// Dresses one room. A kind Unity composes gets its furniture, lamps and candles from <see cref="DesertRoomKits"/>;
        /// the others (the wardrobe wing, the cathedral's forecourt) a few pieces with their backs to a wall and tables out
        /// in the room. Nothing in a doorway or through another piece, and every piece is solid, so the floor's walkable
        /// mesh goes round it.
        /// </summary>
        /// <param name="underground">No daylight: the fill stays strong, so that what comes at the player can be seen.</param>
        /// <param name="keepClear">Ground, in the plan's metres, where something else will be put (a gate, an altar).</param>
        public static List<Node3D> DressRoomProps(Node3D roomParent, Plan plan, Room room, float yOffset, bool underground, params Rect2[] keepClear)
        {
            var spawned = new List<Node3D>();
            var inside = new Rect2(room.x0 * 0.1f, room.z0 * 0.1f, room.W * 0.1f, room.D * 0.1f).Grow(0.01f - WallFace);
            bool furnish = !room.noFloor && !room.noCeil && !room.Open && !room.IsLift && inside.Size.X > 1f && inside.Size.Y > 1f;
            DesertRoomLights.Add(roomParent, plan, room, yOffset, spawned, furnish && !underground && DesertRoomKits.Has(room.kind));
            if (!furnish) return spawned;

            // Unity's own seed for the room's furniture, so that a room is composed alike in both
            var rng = new Rng(room.seed != 0 ? room.seed : unchecked(plan.seed * 193 + room.id * 71 + room.variant * 13));
            if (DesertRoomKits.Dress(roomParent, plan, room, yOffset, rng, keepClear, spawned)) return spawned;

            var taken = new List<Rect2>(keepClear);
            foreach (var side in Sides)
                foreach (var o in plan.OpeningsOn(room, side))
                    if (o.sill < 0.5f) taken.Add(BeforeWall(room, side, o.center * 0.1f, o.width * 0.05f + 0.2f, 1.3f));

            string[] pool =
            {
                "res://assets/Models/Arredi/arr_tavolo.fbx",
                "res://assets/Models/Arredi/arr_sedia.fbx",
                "res://assets/Models/Arredi/arr_armadio.fbx",
                "res://assets/Models/Arredi/arr_scaffale.fbx"
            };

            int count = Math.Clamp((int)((room.W * 0.1f - 2f) * (room.D * 0.1f - 2f) / 14f), 1, 5);
            for (int i = 0; i < count; i++)
            {
                string path = pool[rng.Range(0, pool.Length)];
                Node3D prop = Furniture(path);
                Aabb own = AssetLoader.ModelBounds(prop);
                bool free = Array.IndexOf(OutInTheRoom, path.GetFile().GetBaseName()) >= 0;
                bool placed = false;
                for (int attempt = 0; attempt < 16 && !placed; attempt++)
                {
                    Vector3 at;
                    float yaw;
                    if (free)
                    {
                        yaw = rng.Range(0, 4) * (MathF.PI * 0.5f);
                        // a way round it on every side: none in a corridor
                        Rect2 middle = inside.Grow(-(MathF.Max(own.Size.X, own.Size.Z) * 0.5f + 1.1f));
                        if (middle.Size.X < 0f || middle.Size.Y < 0f) break;
                        at = new Vector3(rng.Range(middle.Position.X, middle.End.X), yOffset, rng.Range(middle.Position.Y, middle.End.Y));
                    }
                    else
                    {
                        var side = Sides[rng.Range(0, Sides.Length)];
                        bool alongX = Plan.AlongX(side);
                        float half = Math.Max(-own.Position.X, own.End.X);
                        // a way past it in a narrow room
                        if ((alongX ? room.D : room.W) * 0.1f - own.Size.Z < 1.5f) continue;
                        float corner = MathF.Max(room.cornerRadius, WallFace);
                        float lo = (alongX ? room.x0 : room.z0) * 0.1f + corner + half;
                        float hi = (alongX ? room.x1 : room.z1) * 0.1f - corner - half;
                        if (hi < lo) continue;
                        float c = rng.Range(lo, hi);
                        if (plan.OpeningsOn(room, side).Exists(o => o.sill < own.End.Y && MathF.Abs(c - o.center * 0.1f) < o.width * 0.05f + half))
                            continue;
                        Vector3 inward = side == ProcSide.S ? Vector3.Back : side == ProcSide.N ? Vector3.Forward
                            : side == ProcSide.W ? Vector3.Right : Vector3.Left;
                        float line = Plan.Line(room, side) * 0.1f;
                        // the models face -Z: their backs are at +Z
                        at = (alongX ? new Vector3(c, yOffset, line) : new Vector3(line, yOffset, c)) + inward * (WallFace + own.End.Z);
                        yaw = Mathf.Atan2(-inward.X, -inward.Z);
                    }
                    placed = TryStand(roomParent, prop, $"Prop_{room.id}_{i}", own, at, yaw, inside, 1.1f, taken, spawned);
                }
                if (!placed) prop.Free();
            }
            return spawned;
        }

        private static Node3D Furniture(string path) => DesertPirateProps.For(path) ?? AssetLoader.InstantiateOrFallback(path, () => new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.9f, 0.85f, 0.9f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.25f, 0.16f), Roughness = 0.85f }
        });

        /// <summary>The ground before a stretch of one of the room's walls.</summary>
        private static Rect2 BeforeWall(Room room, ProcSide side, float centre, float half, float depth) => side switch
        {
            ProcSide.S => new Rect2(centre - half, room.z0 * 0.1f, half * 2f, depth),
            ProcSide.N => new Rect2(centre - half, room.z1 * 0.1f - depth, half * 2f, depth),
            ProcSide.W => new Rect2(room.x0 * 0.1f, centre - half, depth, half * 2f),
            _ => new Rect2(room.x1 * 0.1f - depth, centre - half, depth, half * 2f)
        };

        /// <summary>Puts a piece down, solid, if its ground is inside the room and nobody's; false leaves it out. The next
        /// ones stay <paramref name="gap"/> metres from it: closer than that the walkable mesh could not pass between.</summary>
        private static bool TryStand(Node3D parent, Node3D prop, string name, Aabb own, Vector3 at, float yaw,
            Rect2 inside, float gap, List<Rect2> taken, List<Node3D> spawned)
        {
            var stand = new Transform3D(new Basis(Vector3.Up, yaw) * Basis.FromScale(Handedness.Mirror), at);
            Aabb box = stand * own;
            var ground = new Rect2(box.Position.X, box.Position.Z, box.Size.X, box.Size.Z);
            if (!inside.Encloses(ground)) return false;
            foreach (var t in taken)
                if (t.Intersects(ground)) return false;
            taken.Add(ground.Grow(gap));

            prop.Name = name;
            prop.Transform = stand;
            parent.AddChild(prop);
            // a body of its own: a mirrored node cannot carry one. Never so low that the walkable mesh climbs onto it.
            float height = MathF.Max(box.Size.Y, 0.55f);
            var solid = new StaticBody3D
            {
                Name = name + "_Solid",
                Position = new Vector3(ground.GetCenter().X, at.Y + height * 0.5f, ground.GetCenter().Y)
            };
            solid.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(ground.Size.X, height, ground.Size.Y) } });
            solid.SetMeta("ground", ground);
            parent.AddChild(solid);
            spawned.Add(prop);
            spawned.Add(solid);
            return true;
        }
    }

    /// <summary>
    /// Unity's Scrigno: the mystery chest. In a dungeon's shop it costs 950 points a turn; the tall towers hold free ones
    /// that open once. The lid goes up, the weapons rise one after another, ever more slowly, until one stays for nine
    /// seconds: take it, or it goes back in and the points are lost.
    /// </summary>
    public partial class ScrignoChestNode : Node3D
    {
        public const int ShopPrice = 950;
        private const float Unlatch = 0.18f, OpenDur = 1.30f, RollAt = 1.0f, RollTime = 3.2f, OfferTime = 9f,
            CloseDelay = 0.25f, CloseDur = 0.62f, LidMax = 116f, RestY = 0.52f, ShowY = 0.98f;

        private enum ChestState { Closed, Rolling, Offering, Closing }

        public int Price;
        public int MinGrade = 3;
        public bool OneShot = true;
        /// <summary>The floor the chest stands on: the deeper, the likelier the high grades.</summary>
        public int Depth = 1;
        public bool Spent { get; private set; }
        public string? OfferedWeaponId { get; private set; }
        public bool IsOffering => _phase == ChestState.Offering;
        public Action? OnSpent;

        private Node3D _lidPivot = null!;
        private Node3D _show = null!;
        private OmniLight3D _glow = null!;
        private ChestState _phase;
        private float _t;
        private float _nextSwap;
        private int _shown;

        public static ScrignoChestNode Build(Node3D parent, Vector3 pos, float yawDeg, int price, int minGrade, bool oneShot)
        {
            var chest = new ScrignoChestNode
            {
                Name = "ScrignoChest",
                Position = pos,
                Rotation = new Vector3(0f, Mathf.DegToRad(yawDeg), 0f),
                Price = price,
                MinGrade = minGrade,
                OneShot = oneShot
            };
            parent.AddChild(chest);

            // blackened wood, rusty iron, and an eye for a lock
            var wood = new StandardMaterial3D { AlbedoColor = new Color(0.17f, 0.11f, 0.07f), Roughness = 0.72f };
            var iron = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.25f, 0.18f), Metallic = 0.7f, Roughness = 0.48f };
            Vector3 front = new(Mathf.Pi * 0.5f, 0f, 0f);
            void Box(Node3D on, Vector3 size, Vector3 at, Material mat, float pitch = 0f) =>
                on.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, Rotation = new Vector3(pitch, 0f, 0f), MaterialOverride = mat });
            void Disc(float radius, float z, Color color, float glow) => chest.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 0.012f, RadialSegments = 20 },
                Position = new Vector3(0f, 0.23f, z), Rotation = front,
                MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.25f, EmissionEnabled = glow > 0f, Emission = color, EmissionEnergyMultiplier = glow }
            });

            // hollow, with a dull heap of old coin that the open lid uncovers
            Box(chest, new Vector3(1.29f, 0.06f, 0.66f), new Vector3(0f, 0.03f, 0f), iron);
            foreach (float z in new[] { -0.29f, 0.29f })
            {
                Box(chest, new Vector3(1.25f, 0.50f, 0.05f), new Vector3(0f, 0.25f, z), wood);
                Box(chest, new Vector3(1.29f, 0.05f, 0.075f), new Vector3(0f, 0.49f, z), iron);
                foreach (float x in new[] { -0.61f, -0.38f, 0.38f, 0.61f })
                    Box(chest, new Vector3(0.055f, 0.50f, 0.065f), new Vector3(x, 0.25f, z), iron);
            }
            foreach (float x in new[] { -0.60f, 0.60f })
            {
                Box(chest, new Vector3(0.05f, 0.50f, 0.58f), new Vector3(x, 0.25f, 0f), wood);
                Box(chest, new Vector3(0.075f, 0.05f, 0.58f), new Vector3(x, 0.49f, 0f), iron);
            }
            Box(chest, new Vector3(1.16f, 0.03f, 0.54f), new Vector3(0f, 0.24f, 0f),
                new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.17f, 0.06f), Metallic = 0.8f, Roughness = 0.55f });
            if (PryingEyes.Edition.Pirate)
            {
                // a brass lock plate with its keyhole instead of the eye
                Disc(0.090f, 0.315f, new Color(0.78f, 0.58f, 0.20f), 0f);
                Disc(0.028f, 0.322f, new Color(0.01f, 0.005f, 0.005f), 0f);
                Box(chest, new Vector3(0.022f, 0.058f, 0.008f), new Vector3(0f, 0.195f, 0.324f),
                    new StandardMaterial3D { AlbedoColor = new Color(0.01f, 0.005f, 0.005f) });
            }
            else
            {
                Disc(0.095f, 0.315f, new Color(0.30f, 0.22f, 0.16f), 0f);
                Disc(0.062f, 0.322f, new Color(0.62f, 0.07f, 0.05f), 1.3f);
                Disc(0.020f, 0.329f, new Color(0.01f, 0.005f, 0.005f), 0f);
            }

            // the barrel lid, stave by stave, with two bands over it
            chest._lidPivot = new Node3D { Name = "LidPivot", Position = new Vector3(0f, 0.50f, -0.31f) };
            chest.AddChild(chest._lidPivot);
            const float R = 0.31f;
            const int Staves = 6;
            for (int i = 0; i < Staves; i++)
            {
                float a = (i + 0.5f) * Mathf.Pi / Staves, width = R * Mathf.Pi / Staves + 0.012f;
                var radial = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                Vector3 mid = new Vector3(0f, 0f, R) + radial * R * 0.97f;
                Box(chest._lidPivot, new Vector3(1.25f, 0.035f, width), mid, wood, Mathf.Pi * 0.5f - a);
                foreach (float x in new[] { -0.38f, 0.38f })
                    Box(chest._lidPivot, new Vector3(0.055f, 0.045f, width), mid + radial * 0.006f + new Vector3(x, 0f, 0f), iron, Mathf.Pi * 0.5f - a);
            }
            foreach (float x in new[] { -0.61f, 0.61f })
            {
                Box(chest._lidPivot, new Vector3(0.04f, R * 0.62f, R * 1.85f), new Vector3(x, R * 0.31f, R), wood);
                Box(chest._lidPivot, new Vector3(0.042f, R * 0.34f, R * 1.15f), new Vector3(x, R * 0.78f, R), wood);
            }

            // the weapon on show: sideways to whoever stands in front, and mirrored back like anything seen in the world
            chest._show = new Node3D { Name = "Offer", Position = new Vector3(0f, RestY, 0f), Scale = Handedness.Mirror, Visible = false };
            chest.AddChild(chest._show);
            chest._glow = new OmniLight3D
            {
                Position = new Vector3(0f, 0.75f, 0.15f),
                LightColor = new Color(0.55f, 0.82f, 1.0f),
                LightEnergy = 0.9f,
                OmniRange = 2.6f,
                Visible = false
            };
            chest.AddChild(chest._glow);

            var body = new StaticBody3D();
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.28f, 0.72f, 0.68f) }, Position = new Vector3(0f, 0.36f, 0f) });
            chest.AddChild(body);
            return chest;
        }

        public string GetPrompt(int playerScore)
        {
            if (Spent) return string.Empty;
            if (_phase == ChestState.Offering && OfferedWeaponId != null)
            {
                var def = DesertCatalog.FindWeaponDef(OfferedWeaponId);
                return def == null ? "PRENDI" : $"PRENDI {def.name} — {def.cls.ToLowerInvariant()}, grado {def.grade}";
            }
            if (_phase != ChestState.Closed) return string.Empty;
            if (Price <= 0) return "SCRIGNO ANTICO — un'arma rara, gratis";
            return playerScore >= Price ? $"SCRIGNO — un'arma a caso — {Price} punti" : $"SCRIGNO — un'arma a caso — {Price} punti (ti mancano {Price - playerScore})";
        }

        /// <summary>Pays and sets the roll going, or hands over the weapon on show (the only time it returns true).</summary>
        public bool TryInteract(IDesertWorldServices? world, Func<string, bool> owns, out string? grantedWeaponId)
        {
            grantedWeaponId = null;
            if (Spent) return false;
            if (_phase == ChestState.Offering)
            {
                grantedWeaponId = OfferedWeaponId;
                Spent = OneShot;
                Close();
                OnSpent?.Invoke();
                return true;
            }
            if (_phase != ChestState.Closed) return false;
            if (Price > 0 && (world == null || !world.TrySpendPoints(Price))) return false;

            OfferedWeaponId = PickWeaponId(owns, Depth, MinGrade);
            _phase = ChestState.Rolling;
            _t = 0f;
            _nextSwap = RollAt;
            return false;
        }

        public override void _Process(double delta)
        {
            if (_phase == ChestState.Closed) return;
            _t += (float)delta;
            if (_phase == ChestState.Rolling)
            {
                Lid(Smooth((_t - Unlatch) / (OpenDur - Unlatch)));
                if (_t < RollAt) return;
                float k = Math.Min(1f, (_t - RollAt) / RollTime);
                _show.Visible = _glow.Visible = true;
                _show.Position = new Vector3(0f, Mathf.Lerp(RestY, ShowY, Smooth(k * 2.6f)), 0f);
                if (k >= 1f)
                {
                    Show(OfferedWeaponId!);
                    _phase = ChestState.Offering;
                    _t = 0f;
                }
                else if (_t >= _nextSwap)
                {
                    var defs = DesertCatalog.WeaponDefinitions;
                    _shown = (_shown + 1 + (int)(GD.Randi() % 5)) % defs.Length;
                    Show(defs[_shown].id);
                    _nextSwap = _t + Mathf.Lerp(0.09f, 0.42f, k * k);
                }
            }
            else if (_phase == ChestState.Offering)
            {
                _show.Position = new Vector3(0f, ShowY + Mathf.Sin(_t * 3f) * 0.035f, 0f);
                if (_t >= OfferTime) Close();
            }
            else
            {
                // first the weapon goes back in, then the lid drops
                _show.Position = new Vector3(0f, Mathf.Lerp(ShowY, RestY, Smooth(_t / CloseDelay)), 0f);
                float fall = Math.Clamp((_t - CloseDelay) / CloseDur, 0f, 1f);
                _show.Visible = _glow.Visible = _t < CloseDelay;
                Lid(1f - fall * fall);
                if (fall >= 1f) _phase = ChestState.Closed;
            }
        }

        private void Close()
        {
            _phase = ChestState.Closing;
            _t = 0f;
        }

        private void Lid(float open) => _lidPivot.Rotation = new Vector3(-Mathf.DegToRad(LidMax * open), 0f, 0f);

        private static float Smooth(float x)
        {
            x = Math.Clamp(x, 0f, 1f);
            return x * x * (3f - 2f * x);
        }

        private void Show(string weaponId)
        {
            foreach (Node old in _show.GetChildren()) { _show.RemoveChild(old); old.QueueFree(); }
            Node3D model = AssetLoader.InstantiateOrFallback($"res://assets/Models/Armi/{weaponId}.fbx", () => new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.10f, 0.44f) }
            });
            var side = new Node3D { Rotation = new Vector3(0f, Mathf.Pi * 0.5f, 0f) };
            model.Position = -AssetLoader.ModelBounds(model).GetCenter();
            side.AddChild(model);
            _show.AddChild(side);
        }

        /// <summary>Unity's PickWeapon: one you do not carry, never the starting pistol, weighted by grade and depth.</summary>
        public static string PickWeaponId(Func<string, bool> owns, int depth, int minGrade)
        {
            float[] shallow = { 30f, 28f, 22f, 12f, 5f }, deep = { 8f, 16f, 26f, 30f, 22f };
            float f = Math.Clamp((depth - 1) / 6f, 0f, 1f);
            var pool = new List<(string Id, float Weight)>();
            float sum = 0f;
            // a tower's treasure asks for a high grade; with all of those already carried, any other will do
            for (int pass = 0; pass < 2 && pool.Count == 0; pass++)
                foreach (var w in DesertCatalog.WeaponDefinitions)
                {
                    if (w.id == "p9_pieta" || w.cityOnly || w.grade < (pass == 0 ? minGrade : 1) || owns(w.id)) continue;
                    int g = Math.Clamp(w.grade, 1, 5) - 1;
                    float weight = Mathf.Lerp(shallow[g], deep[g], f);
                    pool.Add((w.id, weight));
                    sum += weight;
                }
            if (pool.Count == 0) return "p9_pieta";
            float r = GD.Randf() * sum;
            foreach (var (id, weight) in pool)
            {
                r -= weight;
                if (r <= 0f) return id;
            }
            return pool[^1].Id;
        }
    }

    /// <summary>A weapon on the wall: bought for points (free if found in a house), and ammunition for it from the
    /// same board when it is already carried.</summary>
    public partial class WallBuyPanelNode : Node3D
    {
        public string WeaponId = "smg_vesper9";
        public string DisplayName = "";
        public int Price;
        public bool FreeFind;
        public int AmmoPrice => Price <= 0 ? 150 : Math.Max(150, Price / 2);

        public static WallBuyPanelNode Place(Node3D parent, string weaponId, int price, Vector3 pos, Basis rot, Color tint, bool freeFind)
        {
            var def = DesertCatalog.FindWeaponDef(weaponId);
            string displayName = def?.name ?? weaponId;
            var node = new WallBuyPanelNode
            {
                Name = $"WallBuy_{weaponId}",
                Transform = new Transform3D(rot, pos),
                WeaponId = weaponId,
                DisplayName = displayName,
                Price = freeFind ? 0 : price,
                FreeFind = freeFind
            };
            parent.AddChild(node);

            var metal = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.22f, 0.26f), Metallic = 0.50f, Roughness = 0.28f };
            var trim = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.18f, 0.09f), Metallic = 0.95f, Roughness = 0.65f };
            var dark = new StandardMaterial3D { AlbedoColor = new Color(0.051f, 0.067f, 0.086f), Roughness = 0.9f };
            var chalk = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.76f, 0.82f), Roughness = 1f };
            var strip = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.02f, 0.03f, 0.04f), Roughness = 0.6f,
                EmissionEnabled = true, Emission = tint, EmissionEnergyMultiplier = 1.4f
            };

            void Box(Vector3 size, Vector3 at, Material m) => node.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = m
            });
            Box(new Vector3(1.32f, 0.86f, 0.06f), Vector3.Zero, metal);
            Box(new Vector3(1.38f, 0.92f, 0.02f), new Vector3(0f, 0f, -0.02f), trim);
            Box(new Vector3(1.26f, 0.80f, 0.012f), new Vector3(0f, 0f, 0.035f), dark);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                {
                    Box(new Vector3(0.133f, 0.006f, 0.002f), new Vector3(sx * 0.524f, sy * 0.36f, 0.042f), chalk);
                    Box(new Vector3(0.006f, 0.133f, 0.002f), new Vector3(sx * 0.59f, sy * 0.294f, 0.042f), chalk);
                }
            Box(new Vector3(0.035f, 0.80f, 0.02f), new Vector3(-0.70f, 0f, 0.04f), strip);

            node.HangWeapon(weaponId);

            node._glow = new OmniLight3D
            {
                Position = new Vector3(0f, 0.2f, 1.15f), LightColor = new Color(1f, 0.93f, 0.82f),
                LightEnergy = 1.1f, OmniRange = 4.2f
            };
            node.AddChild(node._glow);

            // the name, then what it costs and how good it is
            void Line(string words, float y, float size, Color colour) => node.AddChild(new Label3D
            {
                Text = words,
                Position = new Vector3(0f, y, 0.055f),
                FontSize = 48,
                PixelSize = size,
                Modulate = colour,
                OutlineSize = 6,
                Scale = Handedness.Mirror
            });
            int grade = Math.Clamp(def?.grade ?? 1, 1, 5);
            string cost = price > 0 && !freeFind ? $"{price} PUNTI" : freeFind ? "DA PRENDERE" : "MUNIZIONI";
            Line(displayName, -0.30f, 0.0018f, new Color(0.93f, 0.89f, 0.80f).Lerp(tint, 0.55f));
            Line($"{cost}  ·  GRADO {new[] { "I", "II", "III", "IV", "V" }[grade - 1]}", -0.385f, 0.0013f, tint);

            return node;
        }

        private OmniLight3D? _glow;
        private double _noticedUntil;

        /// <summary>Somebody is looking at the board from close by: its light beats for as long as they do.</summary>
        public void Notice() => _noticedUntil = Time.GetTicksMsec() / 1000.0 + 0.2;

        public override void _Process(double delta)
        {
            if (_glow == null) return;
            double now = Time.GetTicksMsec() / 1000.0;
            _glow.LightEnergy = now < _noticedUntil ? 2.4f + MathF.Sin((float)now * 3.2f) * 0.5f : 1.1f;
        }

        // the gun itself, flat against the board with the muzzle to its +X, fitted into 1.12 x 0.64 m (Unity's wall gun);
        // a small one is drawn up to twice its size, so a pistol can be told from across a room
        private void HangWeapon(string weaponId)
        {
            Node3D? gun = AssetLoader.InstantiateOrFallback($"res://assets/Models/Armi/{weaponId}.fbx", () => new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.1f, 0.7f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.2f, 0.22f), Metallic = 0.7f, Roughness = 0.4f }
            });
            if (gun == null) return;
            var hold = new Node3D { Name = "HungGun" };
            AddChild(hold);
            hold.AddChild(gun);

            var turn = new Basis(Vector3.Up, -Mathf.Pi / 2f);   // the imported models point down -Z
            hold.Basis = turn * Basis.FromScale(Handedness.Mirror);
            Aabb box = BoundsWithin(this, hold);
            float k = MathF.Min(2f, MathF.Min(1.12f / MathF.Max(0.05f, box.Size.X), 0.5f / MathF.Max(0.05f, box.Size.Y)));
            hold.Basis = turn * Basis.FromScale(Handedness.Mirror * k);
            hold.Position = new Vector3(0f, -0.01f, 0.13f) - BoundsWithin(this, hold).GetCenter();
            foreach (Node n in hold.FindChildren("*", "GeometryInstance3D", true, false))
                ((GeometryInstance3D)n).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        private static Aabb BoundsWithin(Node3D frame, Node3D what)
        {
            Aabb? all = null;
            var nodes = new List<Node> { what };
            nodes.AddRange(what.FindChildren("*", "MeshInstance3D", true, false));
            foreach (Node n in nodes)
            {
                if (n is not MeshInstance3D { Mesh: not null } m) continue;
                Transform3D t = m.Transform;
                for (Node p = m.GetParent(); p != frame && p is Node3D above; p = p.GetParent()) t = above.Transform * t;
                Aabb part = t * m.Mesh.GetAabb();
                all = all == null ? part : all.Value.Merge(part);
            }
            return all ?? new Aabb();
        }

        public string GetPrompt(bool playerOwnsWeapon, int playerScore)
        {
            if (playerOwnsWeapon)
            {
                int ammo = AmmoPrice;
                return playerScore >= ammo
                    ? $"{DisplayName.ToUpperInvariant()} — MUNIZIONI — {ammo} punti"
                    : $"{DisplayName.ToUpperInvariant()} — MUNIZIONI — {ammo} punti (ti mancano {ammo - playerScore})";
            }
            if (FreeFind) return $"{DisplayName.ToUpperInvariant()} — DA PRENDERE";
            return playerScore >= Price
                ? $"{DisplayName.ToUpperInvariant()} — {Price} punti"
                : $"{DisplayName.ToUpperInvariant()} — {Price} punti (ti mancano {Price - playerScore})";
        }

        public bool TryBuy(IDesertWorldServices? world, bool playerOwnsWeapon, out bool isAmmoRefill)
        {
            isAmmoRefill = playerOwnsWeapon;
            if (playerOwnsWeapon)
            {
                return world != null && world.TrySpendPoints(AmmoPrice);
            }
            if (FreeFind) return true;
            return world != null && world.TrySpendPoints(Price);
        }
    }

    /// <summary>Someone who keeps a floor of a place (Unity's Guard): where they rest, the room they keep to, the house
    /// itself, how tough they are; a lord also has a title, a branch and the mark that remembers its fall.</summary>
    public readonly record struct SiteGuard(string Kind, Vector3 Position, Vector2 HomeMin, Vector2 HomeMax, Rect2 House,
        float HpMul, float SpeedMul, string? LordTitle = null, int Branch = -1, long Memory = 0, float LordHealth = 0f);

    public sealed class SiteRuntime
    {
        public readonly Site Site;
        public Node3D? Root;
        public readonly Node3D?[] UnitRoots;
        public readonly bool[] Want;
        private readonly Dictionary<int, List<Node3D>>[] _roomProps;
        private readonly List<Node3D>[] _loot;
        private readonly bool[] _populated;   // the fixtures: a weapon on a wall, a chest, the gate
        private readonly bool[] _inhabited;   // who and what is about: guards and things to pick up
        private readonly ulong[] _furnishedAt;
        private DesertSiteManager? _host;

        public float Dist { get; set; }
        public float HorizonDist { get; set; }
        public bool DressedAny { get; private set; }
        public int Units => Site.IsStack ? Site.LevelCount : 1;

        public bool ShellComplete
        {
            get
            {
                if (Site.IsCatacomb) return UnitRoots[Site.entrance] != null;
                for (int u = 0; u < Units; u++)
                    if (UnitRoots[u] == null) return false;
                return true;
            }
        }

        public Plan PlanOf(int u) => Site.IsStack ? Site.levels[u] : Site.plan;
        public float YOf(int u) => Site.IsStack ? Site.LevelY(u) : Site.padY;

        public SiteRuntime(Site site)
        {
            Site = site;
            int n = Units;
            UnitRoots = new Node3D?[n];
            Want = new bool[n];
            _roomProps = new Dictionary<int, List<Node3D>>[n];
            _loot = new List<Node3D>[n];
            _populated = new bool[n];
            _inhabited = new bool[n];
            _furnishedAt = new ulong[n];
            for (int i = 0; i < n; i++)
            {
                _roomProps[i] = new Dictionary<int, List<Node3D>>();
                _loot[i] = new List<Node3D>();
            }
        }

        public void UpdateWant(Vector3 primary, IReadOnlyList<Vector3>? others, float dressIn, float dressOut)
        {
            for (int u = 0; u < Units; u++) Want[u] = false;
            float limit = DressedAny ? dressOut : dressIn;
            WantFor(primary, FootDist(Site, primary), limit);
            if (others != null)
            {
                for (int i = 0; i < others.Count; i++)
                    WantFor(others[i], FootDist(Site, others[i]), limit);
            }
        }

        public bool Step(Vector3 primary, DesertSiteManager host)
        {
            _host = host;
            int prefer = PreferredUnit(primary, FootDist(Site, primary));
            int best = -1;
            for (int u = 0; u < Units; u++)
            {
                if (UnitRoots[u] == null && (best < 0 || Math.Abs(u - prefer) < Math.Abs(best - prefer)))
                    best = u;
            }

            if (best >= 0)
            {
                BuildShell(best, host);
                return true;
            }

            for (int k = 0; k < Units; k++)
            {
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    int u = prefer + sgn * k;
                    if (k == 0 && sgn == 1) continue;
                    if (u < 0 || u >= Units) continue;

                    if (Want[u])
                    {
                        if (DressNext(u)) return true;
                        if (!_populated[u]) { Populate(u); return true; }
                        // the furniture has to be in the physics space before anyone is placed among it
                        if (!_inhabited[u] && Engine.GetPhysicsFrames() > _furnishedAt[u] + 1) { Inhabit(u); return true; }
                    }
                    else if (_roomProps[u].Count > 0 || _populated[u])
                    {
                        Undress(u);
                        return true;
                    }
                }
            }
            return false;
        }

        private void BuildShell(int u, Node3D host)
        {
            if (Root == null)
            {
                Root = new Node3D { Name = $"Luogo_{Site.cx}_{Site.cz}_{Site.kind}" };
                host.AddChild(Root);
            }
            var plan = PlanOf(u);
            var unit = new Node3D
            {
                Name = $"Unit_{u}",
                Position = new Vector3(0f, YOf(u), 0f)
            };
            Root.AddChild(unit);
            DesertSiteBuilder.BuildUnitShellGeometry(Site, plan, u, Units, unit);
            UnitRoots[u] = unit;
        }

        private bool DressNext(int u)
        {
            var unitRoot = UnitRoots[u];
            if (unitRoot == null) return false;
            var plan = PlanOf(u);
            Room? next = null;
            foreach (var r in plan.rooms)
            {
                if (!r.noFloor && !r.noCeil && !r.Open && !r.IsLift && !_roomProps[u].ContainsKey(r.id))
                {
                    next = r;
                    break;
                }
            }
            if (next == null) return false;

            // the way down goes in the middle of its hall's south wall (PlaceGate), after the furniture
            var gate = Site.IsDungeon && u == Site.entrance && GateRoom(plan) == next
                ? new[] { new Rect2(next.CenterX - 2.2f, next.z0 * 0.1f, 4.4f, 2.4f) }
                : Array.Empty<Rect2>();
            _roomProps[u][next.id] = DesertSiteBuilder.DressRoomProps(unitRoot, plan, next, 0f, Site.IsCatacomb, gate);
            DressedAny = true;
            return true;
        }

        private List<Room> RoomsOf(Plan plan)
        {
            var rooms = new List<Room>();
            foreach (var r in plan.rooms)
                if (!r.noFloor && !r.noCeil && !r.Open && !r.IsLift) rooms.Add(r);
            return rooms;
        }

        private Room? HallOf(Plan plan) => Site.IsStack && plan.rooms.Count > 1 ? plan.rooms[1] : null;

        /// <summary>The first half of Unity's PlaceLoot, once per dressing: the floor's walkable mesh, a weapon on a wall,
        /// the great chests and the way down.</summary>
        private void Populate(int u)
        {
            _populated[u] = true;
            _furnishedAt[u] = Engine.GetPhysicsFrames();
            var unitRoot = UnitRoots[u];
            if (unitRoot == null) return;
            if (!unitRoot.HasNode("Navigation")) DesertSiteBuilder.BakeUnitNavigation(unitRoot);
            var plan = PlanOf(u);
            var rng = new Rng(Site.seed * 31 + u * 131 + 17);
            var rooms = RoomsOf(plan);
            if (rooms.Count == 0) return;
            bool bossUnit = Site.IsStack && u == Site.boss;

            double wChance = Site.IsStack ? (bossUnit ? 1.0 : Site.IsCatacomb ? 0.22 : 0.16) : 0.45;
            if (rng.Chance(wChance))
            {
                int grade = bossUnit ? 2 : 1;
                var pool = new List<Production.Weapons.WeaponDef>();
                foreach (var w in DesertCatalog.WeaponDefinitions)
                {
                    if (w.id != "p9_pieta" && !w.cityOnly && w.grade <= grade) pool.Add(w);
                }
                if (pool.Count > 0)
                {
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        var room = rooms[rng.Range(0, rooms.Count)];
                        if (!TryWallSpot(plan, room, rng, out Vector3 localPos, out Basis rot)) continue;
                        // not behind a piece of furniture
                        if (_roomProps[u].TryGetValue(room.id, out var pieces) && pieces.Exists(n => n.HasMeta("ground")
                            && n.GetMeta("ground").AsRect2().Grow(0.6f).HasPoint(new Vector2(localPos.X, localPos.Z)))) continue;
                        var def = pool[rng.Range(0, pool.Count)];
                        var wb = WallBuyPanelNode.Place(unitRoot, def.id, 0, localPos, rot, GradeColor(def.grade), true);
                        _loot[u].Add(wb);
                        break;
                    }
                }
            }

            if (Site.IsTower)
                RareChest(u, unitRoot, HallOf(plan));

            if (Site.IsDungeon && u == Site.entrance)
                PlaceGate(u, unitRoot, plan, rng);
        }

        /// <summary>The second half, on every visit: things lying about, the guards and, on one floor of the great places,
        /// their lord.</summary>
        private void Inhabit(int u)
        {
            _inhabited[u] = true;
            if (UnitRoots[u] == null) return;
            var plan = PlanOf(u);
            var rooms = RoomsOf(plan);
            if (rooms.Count == 0) return;
            float danger = DesertMode.Danger(Site.x, Site.z);
            Room? lordHall = Site.IsStack && u == Site.boss ? HallOf(plan) : null;
            var unit = (DesertSiteManager.Key(Site), u);

            Supplies(unit, rooms, lordHall, u, danger);
            if (Site.IsTower)
                RareRelic(u, plan, danger);
            _host?.OnGuards?.Invoke(unit, Guards(u, plan, rooms, lordHall, danger));
        }

        public void Reinhabit() => Array.Clear(_inhabited);

        // points, ammunition, medikits and essence (Unity's KindWeights)
        private static readonly double[] SupplyWeights = { 36, 26, 16, 22 };

        /// <summary>Not inside the furniture or a wall.</summary>
        private bool Free(int u, Vector3 at)
        {
            var space = UnitRoots[u]!.GetWorld3D()?.DirectSpaceState;
            if (space == null) return true;
            using var ball = new SphereShape3D { Radius = 0.4f };
            using var query = new PhysicsShapeQueryParameters3D { Shape = ball, Transform = new Transform3D(Basis.Identity, at) };
            return space.IntersectShape(query, 1).Count == 0;
        }

        private void Supplies((long, int) unit, List<Room> rooms, Room? lordHall, int u, float danger)
        {
            var rng = new Rng(Site.seed * 61 + u * 307 + 11);
            int n = Site.IsStack ? 3 + (lordHall != null ? 3 : 0) : Math.Clamp((int)MathF.Round(rooms.Count * 0.55f), 2, 9);
            for (int i = 0; i < n; i++)
            {
                var room = lordHall != null && i < 3 ? lordHall : rooms[rng.Range(0, rooms.Count)];
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    var at = new Vector3(rng.Range(room.x0 * 0.1f + 1.2f, room.x1 * 0.1f - 1.2f), YOf(u) + 0.05f,
                        rng.Range(room.z0 * 0.1f + 1.2f, room.z1 * 0.1f - 1.2f));
                    if (!Free(u, at + Vector3.Up * 0.55f)) continue;
                    var kind = rng.Weighted(SupplyWeights) switch
                    {
                        0 => PickupVisualKind.Points, 1 => PickupVisualKind.Ammo, 2 => PickupVisualKind.Medikit, _ => PickupVisualKind.Essence
                    };
                    int amount = kind == PickupVisualKind.Points ? (int)MathF.Round(rng.Range(40f, 110f) * danger / 10f) * 10
                        : kind == PickupVisualKind.Medikit ? 50 : kind == PickupVisualKind.Essence ? 30 : 0;
                    _host?.OnSupply?.Invoke(unit, kind, at, amount, DesertMode.Pack(Site, u, i));
                    break;
                }
            }
        }

        private List<SiteGuard> Guards(int u, Plan plan, List<Room> rooms, Room? lordHall, float danger)
        {
            // a new watch on every visit, as in Unity
            var rng = new Rng(Site.seed * 17 + u * 7919 + (int)(Time.GetTicksMsec() / 100));
            int n = Site.IsStack ? 3 + (int)MathF.Round(danger) + (lordHall != null ? 1 : 0)
                : Math.Clamp((int)MathF.Round(rooms.Count * 0.4f * MathF.Sqrt(danger)), 1, 9);
            if (Site.IsDungeon) n = Math.Max(1, n / 2);   // the fight is behind the gate: the house over it keeps half the watch
            float hp = 0.85f + 0.30f * danger, speed = 1f + 0.06f * (danger - 1f);

            Rect2 house = default;
            foreach (var r in plan.rooms)
            {
                var rect = new Rect2(r.x0 * 0.1f, r.z0 * 0.1f, r.W * 0.1f, r.D * 0.1f);
                house = house.HasArea() ? house.Merge(rect) : rect;
            }

            SiteGuard Post(Room room, bool middle, string kind)
            {
                float x0 = room.x0 * 0.1f + 1f, x1 = room.x1 * 0.1f - 1f, z0 = room.z0 * 0.1f + 1f, z1 = room.z1 * 0.1f - 1f;
                var at = new Vector3((x0 + x1) * 0.5f, YOf(u) + 0.1f, (z0 + z1) * 0.5f);
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    var spot = middle && attempt == 0 ? at : new Vector3(rng.Range(x0, x1), at.Y, rng.Range(z0, z1));
                    if (!Free(u, spot + Vector3.Up * 0.8f)) continue;
                    at = spot;
                    break;
                }
                return new SiteGuard(kind, at, new Vector2(x0, z0), new Vector2(x1, z1), house, hp, speed);
            }

            var list = new List<SiteGuard>(n + 1);
            for (int i = 0; i < n; i++)
            {
                var room = rooms[rng.Range(0, rooms.Count)];
                list.Add(Post(room, false, DesertBestiary.PickDesert(rng, Site.theme, danger)));
            }

            long mark = DesertMode.Pack(Site, u, 0);
            if (lordHall != null && !DesertMode.BossesDown.Contains(mark))
            {
                int branch = DesertEnemyDirector.BranchOf(Site);
                var def = Rami.Tutti[branch];
                list.Add(Post(lordHall, true, def.bossTipo ?? "Cardinale") with
                {
                    LordTitle = def.bossTitolo, Branch = branch, Memory = mark,
                    LordHealth = (3200f + 700f * (danger - 1f)) * (1f + 0.25f * branch)
                });
            }
            return list;
        }

        private void RareRelic(int u, Plan plan, float danger)
        {
            int n = Site.LevelCount;
            var rng = new Rng(Site.seed * 53 + u * 977 + 29);
            float y = YOf(u);

            if (u >= 2 && u < n - 1 && (u - 2) % 3 == 0)
            {
                long mem = DesertMode.Pack(Site, u, 100);
                if (!DesertMode.Taken.Contains(mem))
                {
                    var rooms = new List<Room>();
                    foreach (var r in plan.rooms)
                        if (!r.noFloor && !r.noCeil && r != plan.rooms[0]) rooms.Add(r);
                    if (rooms.Count > 0)
                    {
                        string[] rare = { Risorse.Brace, Risorse.Cuori, Risorse.Sangue };
                        string what = rare[rng.Range(0, rare.Length)];
                        int amount = 1 + (rng.Chance(0.5) ? 1 : 0) + (danger >= 2.5f ? 1 : 0);
                        var room = rooms[rng.Range(0, rooms.Count)];
                        Vector3 worldPos = new Vector3(
                            rng.Range(room.x0 * 0.1f + 1.4f, room.x1 * 0.1f - 1.4f),
                            y + 0.35f,
                            rng.Range(room.z0 * 0.1f + 1.4f, room.z1 * 0.1f - 1.4f));
                        _host?.OnRelicSpawn?.Invoke((DesertSiteManager.Key(Site), u), what, worldPos, amount, mem);
                    }
                }
            }
        }

        private void RareChest(int u, Node3D unitRoot, Room? hall)
        {
            int n = Site.LevelCount;
            var rng = new Rng(Site.seed * 53 + u * 977 + 31);

            int grade = u == n - 1 ? 4 : (n >= 9 && u == n / 2) ? 3 : 0;
            if (grade > 0 && hall != null)
            {
                long mem = DesertMode.Pack(Site, u, 300);
                if (!DesertMode.Taken.Contains(mem))
                {
                    float x0 = hall.x0 * 0.1f + 3f, x1 = hall.x1 * 0.1f - 3f;
                    float z0 = hall.z0 * 0.1f + 3f, z1 = hall.z1 * 0.1f - 3f;
                    if (x1 > x0 && z1 > z0)
                    {
                        Vector3 localPos = new Vector3(rng.Range(x0, x1), 0.02f, rng.Range(z0, z1));
                        var chest = ScrignoChestNode.Build(unitRoot, localPos, rng.Range(0, 4) * 90f, 0, grade, true);
                        chest.OnSpent = () => DesertMode.Taken.Add(mem);
                        _loot[u].Add(chest);
                    }
                }
            }
        }

        /// <summary>The floor's biggest hall: the way down is against its south wall.</summary>
        private static Room? GateRoom(Plan plan)
        {
            var cands = new List<Room>();
            foreach (var r in plan.rooms)
                if (!r.noFloor && !r.noCeil && !r.IsLift && r.kind != RoomKind.Corridoio && r.wallH >= 2.8f) cands.Add(r);
            cands.Sort((a, b) => ((b.x1 - b.x0) * (b.z1 - b.z0)).CompareTo((a.x1 - a.x0) * (a.z1 - a.z0)));
            return cands.Count > 0 ? cands[0] : null;
        }

        private void PlaceGate(int u, Node3D unitRoot, Plan plan, Rng rng)
        {
            var big = GateRoom(plan);
            if (big == null) return;
            Vector3 localPos = new Vector3(big.CenterX, 0f, big.z0 * 0.1f + 0.30f);
            float wallH = big.wallH;
            var gate = DungeonGateNode.Build(unitRoot, Site, localPos, Vector3.Back, wallH, YOf(u));
            gate.AddToGroup(DungeonGateNode.Group);
            _loot[u].Add(gate);
        }

        private void Empty(int u)
        {
            if (_inhabited[u]) _host?.OnEmptied?.Invoke((DesertSiteManager.Key(Site), u));
            _inhabited[u] = false;
        }

        private void Undress(int u)
        {
            Empty(u);
            foreach (var list in _roomProps[u].Values)
                foreach (var n in list)
                    if (GodotObject.IsInstanceValid(n)) n.QueueFree();
            _roomProps[u].Clear();

            foreach (var l in _loot[u])
                if (GodotObject.IsInstanceValid(l)) l.QueueFree();
            _loot[u].Clear();
            _populated[u] = false;

            bool any = false;
            for (int i = 0; i < Units; i++)
                if (_roomProps[i].Count > 0) any = true;
            DressedAny = any;
        }

        public void Unload()
        {
            for (int u = 0; u < Units; u++) Empty(u);
            if (Root != null && GodotObject.IsInstanceValid(Root))
                Root.QueueFree();
            Root = null;
        }

        private int PreferredUnit(Vector3 p, float h)
        {
            if (!Site.IsStack) return 0;
            if (h >= 6f) return Site.entrance;
            return Math.Clamp(Mathf.RoundToInt((p.Y - Site.LevelY(0)) / PlanGen.LevelHeight), 0, Units - 1);
        }

        private void WantFor(Vector3 q, float h, float limit)
        {
            if (h > limit) return;
            if (!Site.IsStack) { Want[0] = true; return; }
            int pu = PreferredUnit(q, h);
            if (h < 6f)
            {
                for (int u = pu - 1; u <= pu + 1; u++)
                    if (u >= 0 && u < Units) Want[u] = true;
            }
            else
            {
                Want[Site.entrance] = true;
                int adj = Site.IsTower ? 1 : Site.entrance - 1;
                if (adj >= 0 && adj < Units) Want[adj] = true;
            }
        }

        internal static bool TryWallSpot(Plan plan, Room r, Rng rng, out Vector3 pos, out Basis rot)
        {
            pos = Vector3.Zero;
            rot = Basis.Identity;
            if (r.kind == RoomKind.Corridoio || r.wallH < 2.2f) return false;
            const float T = 0.25f;
            var sides = new List<ProcSide> { ProcSide.S, ProcSide.N, ProcSide.W, ProcSide.E };
            for (int i = sides.Count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                (sides[i], sides[j]) = (sides[j], sides[i]);
            }

            foreach (var s in sides)
            {
                bool ax = Plan.AlongX(s);
                float inset = MathF.Max(T + 1.2f, r.cornerRadius > 0f ? r.cornerRadius + 0.85f : 0f);
                float lo = (ax ? r.x0 : r.z0) * 0.1f + inset;
                float hi = (ax ? r.x1 : r.z1) * 0.1f - inset;
                if (hi - lo < 0.5f) continue;
                Vector3 inward = s == ProcSide.S ? Vector3.Back : s == ProcSide.N ? Vector3.Forward : s == ProcSide.W ? Vector3.Right : Vector3.Left;
                float face = s == ProcSide.S ? r.z0 * 0.1f + T : s == ProcSide.N ? r.z1 * 0.1f - T : s == ProcSide.W ? r.x0 * 0.1f + T : r.x1 * 0.1f - T;
                var ops = plan.OpeningsOn(r, s);
                for (int tries = 0; tries < 24; tries++)
                {
                    float c = rng.Range(lo, hi);
                    bool blocked = false;
                    foreach (var o in ops)
                        if (MathF.Abs(c - o.center * 0.1f) < o.width * 0.05f + 1.05f) { blocked = true; break; }
                    if (blocked) continue;
                    pos = (ax ? new Vector3(c, 1.55f, face) : new Vector3(face, 1.55f, c)) + inward * 0.04f;
                    rot = Basis.LookingAt(-inward, Vector3.Up);
                    return true;
                }
            }
            return false;
        }

        internal static Color GradeColor(int grade) => grade switch
        {
            >= 4 => new Color(0.95f, 0.78f, 0.28f),
            3 => new Color(0.74f, 0.42f, 0.92f),
            2 => new Color(0.32f, 0.68f, 0.95f),
            _ => new Color(0.78f, 0.84f, 0.88f)
        };

        public static float FootDist(Site s, Vector3 p)
        {
            float dx = MathF.Max(MathF.Max(s.fx0 - p.X, p.X - s.fx1), 0f);
            float dz = MathF.Max(MathF.Max(s.fz0 - p.Z, p.Z - s.fz1), 0f);
            return MathF.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>
    /// Amortized runtime streaming manager coordinating SiteRt shells/interiors and SiteFacade far skins.
    /// </summary>
    public partial class DesertSiteManager : Node3D
    {
        public const float LoadBuilding = 280f;
        public const float LoadTower = 340f;
        public const float Unhook = 90f;
        public const float DressInBuilding = 85f;
        public const float DressOutBuilding = 135f;
        public const float DressInStack = 75f;
        public const float DressOutStack = 120f;

        public Node3D? Viewer { get; set; }
        public List<Vector3> AdditionalViewers { get; } = new();
        // what lives on a floor (the key is the place and the floor) while it is furnished
        public Action<(long, int), string, Vector3, int, long>? OnRelicSpawn { get; set; }
        public Action<(long, int), PickupVisualKind, Vector3, int, long>? OnSupply { get; set; }
        public Action<(long, int), List<SiteGuard>>? OnGuards { get; set; }
        public Action<(long, int)>? OnEmptied { get; set; }

        private readonly Dictionary<long, SiteRuntime> _rts = new();
        private readonly List<Site> _nearSites = new();
        private readonly List<Site> _otherSites = new();
        private readonly List<SiteRuntime> _order = new();
        private readonly List<long> _goneKeys = new();
        private readonly Stopwatch _watch = new();
        private float _planTimer;

        public int LoadedSites => _rts.Count;

        /// <summary>Drops every loaded site, to be rebuilt around the viewer (a new run brings loot back).</summary>
        public void Clear()
        {
            foreach (var rt in _rts.Values) rt.Unload();
            _rts.Clear();
            _order.Clear();
            _planTimer = 0f;
        }

        /// <summary>The enemies were swept away: the places still furnished get their guards and finds back.</summary>
        public void Reinhabit()
        {
            foreach (var rt in _rts.Values) rt.Reinhabit();
        }

        /// <summary>Down among the floors of a catacomb, under the sand.</summary>
        public static bool InCatacomb(Vector3 p)
        {
            Site s = DesertWorld.SiteOf(DesertWorld.CellOf(p.X), DesertWorld.CellOf(p.Z));
            if (s == null || !s.IsCatacomb || p.Y < s.LevelY(0) - 2f) return false;
            foreach (var level in s.levels)
                if (p.X > level.minX * 0.1f - 3f && p.X < level.maxX * 0.1f + 3f && p.Z > level.minZ * 0.1f - 3f && p.Z < level.maxZ * 0.1f + 3f)
                    return true;
            return false;
        }

        public bool IsShellBuilt(Site s) => s != null && _rts.TryGetValue(Key(s), out var rt) && rt.ShellComplete;

        public override void _Process(double delta)
        {
            Vector3 primary = Viewer != null && IsInstanceValid(Viewer) ? Viewer.GlobalPosition : Vector3.Zero;
            _planTimer -= (float)delta;
            if (_planTimer <= 0f)
            {
                _planTimer = 0.25f;
                PlanNearSites(primary);
            }
            WorkBudget(primary);
        }

        /// <summary>From the site to the nearest player (the viewer, or another in split screen).</summary>
        private float NearestFoot(Site s, Vector3 primary)
        {
            float d = SiteRuntime.FootDist(s, primary);
            for (int i = 0; i < AdditionalViewers.Count; i++)
                d = MathF.Min(d, SiteRuntime.FootDist(s, AdditionalViewers[i]));
            return d;
        }

        private void PlanNearSites(Vector3 primary)
        {
            _nearSites.Clear();
            DesertWorld.SitesNear(primary.X, primary.Z, LoadTower, _nearSites);
            for (int i = 0; i < AdditionalViewers.Count; i++)
            {
                _otherSites.Clear();
                DesertWorld.SitesNear(AdditionalViewers[i].X, AdditionalViewers[i].Z, LoadTower, _otherSites);
                _nearSites.AddRange(_otherSites);
            }
            var keep = new HashSet<long>();

            for (int i = 0; i < _nearSites.Count; i++)
            {
                var s = _nearSites[i];
                float dist = NearestFoot(s, primary);
                float radius = s.IsTower ? LoadTower : LoadBuilding;
                if (dist > radius) continue;

                long k = Key(s);
                keep.Add(k);
                if (!_rts.ContainsKey(k))
                    _rts[k] = new SiteRuntime(s);
            }

            _goneKeys.Clear();
            foreach (var kv in _rts)
            {
                float dist = NearestFoot(kv.Value.Site, primary);
                float radius = (kv.Value.Site.IsTower ? LoadTower : LoadBuilding) + Unhook;
                if (dist > radius && !keep.Contains(kv.Key))
                    _goneKeys.Add(kv.Key);
            }
            for (int i = 0; i < _goneKeys.Count; i++)
            {
                long k = _goneKeys[i];
                _rts[k].Unload();
                _rts.Remove(k);
            }

            _order.Clear();
            foreach (var rt in _rts.Values)
            {
                rt.HorizonDist = NearestFoot(rt.Site, primary);
                rt.Dist = rt.HorizonDist;
                float dressIn = rt.Site.IsStack ? DressInStack : DressInBuilding;
                float dressOut = rt.Site.IsStack ? DressOutStack : DressOutBuilding;
                rt.UpdateWant(primary, AdditionalViewers, dressIn, dressOut);
                _order.Add(rt);
            }
            _order.Sort((a, b) => a.HorizonDist.CompareTo(b.HorizonDist));
        }

        private void WorkBudget(Vector3 primary)
        {
            _watch.Restart();
            const double budgetMs = 4.5;
            for (int i = 0; i < _order.Count; i++)
            {
                if (_order[i].Step(primary, this))
                {
                    if (_watch.Elapsed.TotalMilliseconds >= budgetMs) break;
                }
            }
        }

        public static long Key(Site s) => ((long)(s.cx + 4096) << 20) ^ (long)(uint)(s.cz + 4096);
    }
}
