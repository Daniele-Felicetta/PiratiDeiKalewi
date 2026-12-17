using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using Isle = PryingEyes.Deserto.DesertSkyIslands.Isle;
using Line = PryingEyes.Deserto.DesertSkyIslands.Line;
using Thermal = PryingEyes.Deserto.DesertSkyIslands.Thermal;

namespace DesertPrototype
{
    // The air round the other islands of the sky (DesertSkyIslands.Air): beside each one a column of warm air that lifts a
    // wingsuit up to its deck, marked by a whirl of sand at its foot and faint streaks that climb it; and the lines strung
    // between the islands, from the boom of the higher one to a post on the lower, ridden with the winch of the harness.
    public partial class DesertSkyIslandSystem
    {
        private Thermal[] _thermals = Array.Empty<Thermal>();
        private Line[] _linePlans = Array.Empty<Line>();
        private readonly List<SkyLine> _skyLines = new();
        private readonly List<DustColumn> _columns = new();
        // the seats that have been told what the column they are in does
        private readonly HashSet<int> _toldOfAir = new();
        private static Shader _airShader;
        private static ShaderMaterial _lineLook;

        /// <summary>The look of the ropes and lines of the sky islands: the islands' rope (island_rope.gdshader), as thick as a
        /// rope up close and thicker the farther each view's eye is, so that from afar it is still there. Each view widens it
        /// for itself: sized for one camera, a line near another player was a wide pale band in his view.</summary>
        internal static Material LineLook()
        {
            if (_lineLook != null) return _lineLook;
            _lineLook = new ShaderMaterial { Shader = new Shader { Code = LineCode } };
            _lineLook.SetShaderParameter("_Color", new Color(0.46f, 0.38f, 0.27f));
            ProceduralMaterials.RegisterAtmosphereMaterial(_lineLook, AtmosphereMaterialRole.Prop);
            return _lineLook;
        }

        private const string LineCode = @"
shader_type spatial;
render_mode unshaded;
uniform vec4 _Color : source_color = vec4(0.50, 0.39, 0.25, 1.0);
uniform float _DSNight = 0.0;
uniform vec3 _DSSceneFog = vec3(0.45, 0.40, 0.31);
uniform float _DSFogDensity = 0.0016;
varying float v_along;
varying float v_turn;
varying vec3 v_world;
void vertex() {
	// drawn on cylinders 12 cm across along their own y: widened about their axis with this view's distance
	vec3 middle = (MODEL_MATRIX * vec4(0.0, VERTEX.y, 0.0, 1.0)).xyz;
	VERTEX.xz *= clamp(distance(INV_VIEW_MATRIX[3].xyz, middle) * 0.0032 / 0.12, 0.75, 9.0);
	vec3 axis = normalize(MODEL_MATRIX[1].xyz);
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_along = dot(v_world, axis);
	v_turn = atan(VERTEX.z, VERTEX.x) / TAU;
}
void fragment() {
	float phase = v_along * 14.0 + v_turn * 3.0;
	float aa = clamp(1.0 - fwidth(v_along * 14.0) * 1.6, 0.0, 1.0);
	float strand = smoothstep(0.0, 1.0, abs(fract(phase) - 0.5) * 2.0);
	float side = sqrt(max(0.0, 1.0 - pow(abs(dot(NORMAL, VIEW)), 2.0)));
	float round_look = 1.0 - 0.38 * pow(side, 2.5);
	vec3 c = _Color.rgb * (1.0 - 0.62 * clamp(_DSNight, 0.0, 1.0));
	ALBEDO = c * mix(1.0, mix(0.66, 1.08, strand) * round_look, aa);
	const float k = 0.015;
	float hc = max(CAMERA_POSITION_WORLD.y + 2.4, 0.0);
	float hp = max(v_world.y + 2.4, 0.0);
	float a = exp(-k * hc);
	float b = exp(-k * hp);
	float dh = k * (hp - hc);
	float low = max(abs(dh) < 0.002 ? a : (a - b) / dh, 0.45);
	float dist = distance(CAMERA_POSITION_WORLD, v_world);
	FOG = vec4(_DSSceneFog, clamp(1.0 - exp(-dist * _DSFogDensity * low), 0.0, 1.0));
}";

        /// <summary>How fast the air rises at a point (m/s): what lifts a wingsuit in a column beside an island.</summary>
        public float Updraft(Vector3 p)
        {
            float lift = DesertSkyIslands.Lift(_thermals, p.X, p.Y, p.Z);
            // dynamic warm-air wake behind sailing pirate sky-ships so wingsuits can climb aboard
            for (int i = 0; i < _ships.Count; i++)
            {
                SkyShip ship = _ships[i];
                if (!IsInstanceValid(ship)) continue;
                Vector3 wake = ship.GlobalPosition - new Vector3(DesertSkyShips.AheadX(ship.Yaw), 0f, DesertSkyShips.AheadZ(ship.Yaw)) * 28f;
                float top = ship.Deck + 26f;
                if (p.Y > top) continue;
                float dx = p.X - wake.X, dz = p.Z - wake.Z;
                float r2 = dx * dx + dz * dz;
                const float radius = 16f;
                if (r2 >= radius * radius) continue;
                float core = 1f - MathF.Sqrt(r2) / radius;
                float taper = Math.Clamp((top - p.Y) / 14f, 0f, 1f);
                lift = MathF.Max(lift, 11f * core * taper);
            }
            return lift;
        }

        /// <summary>How far from the eye a line is taken hold of: its end hangs out over the coast, beyond the reach of a rope.</summary>
        public const float LineReach = 5f;

        public IReadOnlyList<SkyLine> SkyLines => _skyLines;
        public IReadOnlyList<Thermal> Thermals => _thermals;

        private void BuildAir()
        {
            var streaks = new ShaderMaterial { Shader = _airShader ??= new Shader { Code = AirCode } };
            ProceduralMaterials.RegisterAtmosphereMaterial(streaks, AtmosphereMaterialRole.Prop);
            // sand, darker than the pale haze behind it: a light dust is lost against the sky
            Material dust = SoftSprites.Material(new Color(0.74f, 0.57f, 0.38f, 0.55f));
            Material specks = SoftSprites.Material(new Color(0.50f, 0.40f, 0.28f, 0.9f));
            foreach (Thermal t in _thermals)
            {
                var column = new DustColumn(t, streaks, dust, specks) { Name = $"Updraft{t.isle}" };
                AddChild(column);
                column.GlobalPosition = new Vector3(t.x, t.ground, t.z);
                _columns.Add(column);
            }

            Material rope = LineLook();
            foreach (Line plan in _linePlans)
            {
                SkyIsle upper = IsleOf(plan.upper), lower = IsleOf(plan.lower);
                if (upper == null || lower == null) continue;
                var line = new SkyLine { Name = $"Line{plan.upper}{plan.lower}", Plan = plan, Upper = upper, Lower = lower };
                AddChild(line);
                line.Build(rope);
                _skyLines.Add(line);
                _lines.Add(line);
            }
        }

        private SkyIsle IsleOf(int index)
        {
            foreach (SkyIsle isle in _isles)
                if (isle.Plan.index == index) return isle;
            return null;
        }

        private void TickAir(float dt)
        {
            foreach (DustColumn column in _columns) column.Spin(dt);
        }

        /// <summary>A few times a second: the columns far from everybody stop stirring their sand, and whoever first rises in
        /// one is told what it does.</summary>
        private void LookAtAir()
        {
            foreach (DustColumn column in _columns)
            {
                bool near = false;
                foreach (DesertTarget who in Enemies.Party)
                {
                    Vector3 p = who.Position();
                    float flat = new Vector2(p.X - column.Air.x, p.Z - column.Air.z).Length();
                    near |= flat < 650f;
                    if (flat < DesertSkyIslands.ThermalRadius && p.Y > column.Air.ground + 8f && p.Y < column.Air.top
                        && !who.Standing() && _toldOfAir.Add(who.Seat))
                        OnBanner?.Invoke(who.Seat, "CORRENTE CALDA", "In tuta alare gira qui dentro: l'aria ti porta su, fino al ponte dell'isola.");
                }
                column.Stir(near);
            }
        }

        /// <summary>The rope or line an eye is on within reach, with what the key would do with it.</summary>
        public IRopeHost RopeAt(Vector3 eye, Vector3 look, out string prompt)
        {
            prompt = null;
            foreach (SkyIsle isle in _isles)
            {
                float reach = isle is SkyShip ? DesertIsland.GrabReach + 1.8f : DesertIsland.GrabReach;
                if (isle.TryAimRope(eye, look, reach, out _, out _))
                {
                    prompt = isle.IsOnDeck(eye) ? "AGGANCIATI ALLA CORDA E SCENDI" : $"AGGANCIATI ALLA CORDA E SALI: {isle.Plan.name.ToUpperInvariant()}";
                    return isle;
                }
            }
            foreach (SkyLine line in _skyLines)
                if (line.TryAimRope(eye, look, LineReach, out _, out _))
                {
                    SkyIsle to = line.IsOnDeck(eye) ? line.Lower : line.Upper;
                    prompt = $"AGGANCIATI ALLA TELEFERICA: {to.Plan.name.ToUpperInvariant()}";
                    return line;
                }
            return null;
        }

        /// <summary>Takes hold of a rope or a line, if the player is looking at it.</summary>
        public static bool Climb(IRopeHost rope, PlayerRig player)
        {
            float reach = (rope is SkyLine ? LineReach : rope is SkyShip ? DesertIsland.GrabReach + 1.8f : DesertIsland.GrabReach) + 1.5f;
            Camera3D eye = player.Camera;
            if (eye != null && rope.TryAimRope(eye.GlobalPosition, -eye.GlobalTransform.Basis.Z, reach, out float depth, out _))
                return player.BeginRopeClimb(rope, depth);
            return rope.TryAimRope(player.GlobalPosition + Vector3.Up * 1.4f, -player.GlobalTransform.Basis.Z, reach, out depth, out _)
                && player.BeginRopeClimb(rope, depth);
        }

        // ------------------------------------------------------------------ booms and posts

        /// <summary>The booms that hold the lines leaving an island, out over its coast, and the posts that the lines from
        /// higher islands are tied to.</summary>
        private void Anchors(SkyIsle isle, Build3D made)
        {
            Isle p = isle.Plan;
            IslandMesh m = made.Mesh;
            foreach (Line l in _linePlans)
            {
                if (l.upper == p.index)
                {
                    var arm = new Vector3(l.armX, 0f, l.armZ);
                    var side = new Vector3(-l.armZ, 0f, l.armX);
                    var foot = new Vector3(l.footX, DesertIsland.DeckY, l.footZ);
                    var end = new Vector3(l.ax - p.x, l.ay - p.floor, l.az - p.z);
                    float top = DesertSkyIslands.LineTopHeight + 0.62f, yaw = Mathf.Atan2(l.armX, l.armZ);
                    Vector3 over = new(end.X, top, end.Z);

                    m.Surf = IslandMesh.Organic;
                    foreach (float s in new[] { -0.85f, 0.85f })
                    {
                        m.Beam(foot + side * s, foot + side * s + Vector3.Up * top, 0.24f, 0.24f, Timber);
                        made.Block(foot + side * s + Vector3.Up * (top * 0.5f), new Vector3(0.28f, top, 0.28f), yaw);
                    }
                    m.Beam(foot - side * 1.1f + Vector3.Up * top, foot + side * 1.1f + Vector3.Up * top, 0.26f, 0.28f, Timber);
                    m.Beam(foot - arm * 0.5f + Vector3.Up * top, over + arm * 0.3f, 0.22f, 0.25f, Timber);
                    m.Beam(foot + Vector3.Up * (top - 1.45f), over - arm * 0.7f + Vector3.Down * 0.1f, 0.13f, 0.13f, Timber);
                    // the block the line runs through, hung under the end of the arm
                    m.Surf = IslandMesh.Smooth;
                    m.Beam(over, end + Vector3.Up * 0.2f, 0.05f, 0.05f, Iron);
                    m.Frustum(end + Vector3.Up * 0.08f - side * 0.09f, end + Vector3.Up * 0.08f + side * 0.09f, 0.19f, 0.19f, 14, Iron);
                    m.Lantern(foot + side * 0.85f + Vector3.Up * (top + 0.15f), 0.26f, 0.34f, Iron, Glass);
                    isle.Lamp(foot + Vector3.Up * (top - 0.3f), new Color(1f, 0.7f, 0.35f), 12f, 0f, 1.3f);
                }
                if (l.lower == p.index)
                {
                    var post = new Vector3(l.postX, DesertIsland.DeckY, l.postZ);
                    var toward = new Vector3(l.ax - l.bx, 0f, l.az - l.bz).Normalized();
                    var side = new Vector3(-toward.Z, 0f, toward.X);
                    float high = DesertSkyIslands.PostHeight + 0.25f;

                    m.Surf = IslandMesh.Organic;
                    m.Frustum(post, post + Vector3.Up * high, 0.2f, 0.16f, 10, Timber);
                    // two struts against the pull of the line
                    foreach (float s in new[] { -0.7f, 0.7f })
                        m.Beam(post + toward * -1.3f + side * s, post + Vector3.Up * (high * 0.62f), 0.11f, 0.11f, Timber);
                    made.Post(post, 0.24f, high);
                    m.Surf = IslandMesh.Smooth;
                    m.Frustum(post + Vector3.Up * (high - 0.32f), post + Vector3.Up * (high - 0.16f), 0.23f, 0.23f, 12, Iron);
                    m.Knob(post + Vector3.Up * (high + 0.04f), 0.12f, Iron);
                }
            }
        }

        // ------------------------------------------------------------------ the columns

        private const string AirCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_draw_never, shadows_disabled;
uniform vec4 tint : source_color = vec4(0.70, 0.55, 0.37, 1.0);
uniform float strength = 0.42;
uniform float _DSNight = 0.0;
varying float v_up;
varying float v_high;
void vertex() {
	v_up = VERTEX.y + 0.5;
	v_high = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
	float around = UV.x;
	// slanted bands of sand that climb as the air does, broken into gusts; thinner the higher it goes
	float band = pow(0.5 + 0.5 * sin((around * 7.0 + v_high * 0.03 - TIME * 0.5) * 6.2831853), 2.5);
	float gust = 0.5 + 0.5 * sin(v_high * 0.07 - around * 18.8496 - TIME * 1.2);
	float a = mix(0.3, 1.0, band) * mix(0.45, 1.0, gust) * mix(1.0, 0.4, v_up);
	a *= smoothstep(0.0, 0.03, v_up) * (1.0 - smoothstep(0.8, 1.0, v_up));
	// thicker where the wall is seen edge on, through more of the sand; thin close by, a haze and not a wall
	float edge = 1.0 - abs(dot(NORMAL, VIEW));
	a *= mix(0.5, 1.0, edge);
	a *= mix(0.25, 1.0, smoothstep(8.0, 40.0, length(VERTEX)));
	ALBEDO = tint.rgb * (1.0 - 0.7 * clamp(_DSNight, 0.0, 1.0));
	ALPHA = clamp(a * strength, 0.0, 1.0);
}";

        /// <summary>A column of rising air: a whirl of sand at its foot, specks carried up it, and faint streaks that climb
        /// it from the sand to over the deck.</summary>
        public sealed partial class DustColumn : Node3D
        {
            public readonly Thermal Air;
            private readonly CpuParticles3D _whirl, _specks;
            private float _turn;

            public DustColumn() { }

            public DustColumn(Thermal air, Material streaks, Material dust, Material specks)
            {
                Air = air;
                float high = air.top - air.ground, r = DesertSkyIslands.ThermalRadius;
                AddChild(new MeshInstance3D
                {
                    Name = "Streaks",
                    Mesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 40, Rings = 1, CapTop = false, CapBottom = false },
                    MaterialOverride = streaks,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(0f, high * 0.5f, 0f),
                    Scale = new Vector3(r * 0.9f, high, r * 0.9f)
                });

                // the whirl of sand at the foot, widening as it climbs; the whole of it is spun
                _whirl = new CpuParticles3D
                {
                    Name = "Whirl",
                    Amount = 140,
                    Lifetime = 7f,
                    Preprocess = 7f,
                    LocalCoords = true,
                    EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring,
                    EmissionRingAxis = Vector3.Up,
                    EmissionRingRadius = 3.6f,
                    EmissionRingInnerRadius = 0.8f,
                    EmissionRingHeight = 0.8f,
                    Direction = Vector3.Up,
                    Spread = 14f,
                    InitialVelocityMin = 6f,
                    InitialVelocityMax = 9.5f,
                    Gravity = Vector3.Zero,
                    VisibilityRangeEnd = 900f
                };
                SoftSprites.Dress(_whirl, dust, new Vector2(3.8f, 3.8f), 0.6f, 3.6f);
                AddChild(_whirl);

                // specks carried up the whole height of it, turning with it
                _specks = new CpuParticles3D
                {
                    Name = "Specks",
                    Amount = 110,
                    Lifetime = 9f,
                    Preprocess = 9f,
                    LocalCoords = true,
                    Position = new Vector3(0f, high * 0.5f, 0f),
                    EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring,
                    EmissionRingAxis = Vector3.Up,
                    EmissionRingRadius = r * 0.8f,
                    EmissionRingInnerRadius = 2f,
                    EmissionRingHeight = high * 0.9f,
                    Direction = Vector3.Up,
                    Spread = 8f,
                    InitialVelocityMin = 4f,
                    InitialVelocityMax = 7f,
                    Gravity = Vector3.Zero,
                    VisibilityRangeEnd = high * 0.5f + 140f
                };
                SoftSprites.Dress(_specks, specks, new Vector2(0.7f, 0.7f), 1f, 0.6f);
                AddChild(_specks);
            }

            public void Spin(float dt)
            {
                _turn = (_turn + Mathf.Min(dt, 0.1f) * 1.7f) % Mathf.Tau;
                if (_whirl != null) _whirl.Rotation = new Vector3(0f, _turn, 0f);
                if (_specks != null) _specks.Rotation = new Vector3(0f, _turn * 0.25f, 0f);
            }

            /// <summary>Far from everybody its sand settles, and nothing is spent on it.</summary>
            public void Stir(bool near)
            {
                if (_whirl == null || _whirl.Emitting == near) return;
                _whirl.Emitting = near;
                _specks.Emitting = near;
                _whirl.Visible = _specks.Visible = near;
            }
        }

        // ------------------------------------------------------------------ the lines

        /// <summary>A line strung from the boom of a higher island down to a post on a lower one, ridden as the ropes are:
        /// its depth is the length along it from the boom.</summary>
        public sealed partial class SkyLine : Node3D, IRopeHost
        {
            private const int Segments = 32;

            public Line Plan;
            public SkyIsle Upper, Lower;

            private readonly List<MeshInstance3D> _drawn = new(Segments);
            private readonly Vector3[] _points = new Vector3[DesertSkyIslands.LineSteps + 1];
            private Aabb _box;

            public void Build(Material look)
            {
                for (int k = 0; k <= DesertSkyIslands.LineSteps; k++)
                {
                    DesertSkyIslands.LinePoint(Plan, (float)k / DesertSkyIslands.LineSteps, out float x, out float y, out float z);
                    _points[k] = new Vector3(x, y, z);
                }
                _box = new Aabb(_points[0], Vector3.Zero);
                foreach (Vector3 p in _points) _box = _box.Expand(p);

                // pieces 12 cm across, widened by the look with the distance of each view's eye (LineLook)
                var mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 1f, RadialSegments = 8, Rings = 0 };
                int per = DesertSkyIslands.LineSteps / Segments;
                for (int i = 0; i < Segments; i++)
                {
                    var seg = new MeshInstance3D { Mesh = mesh, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                    AddChild(seg);
                    Vector3 a = _points[i * per], b = _points[(i + 1) * per];
                    seg.GlobalTransform = Piece(a, b);
                    seg.CustomAabb = new Aabb(new Vector3(-0.6f, -0.5f, -0.6f), new Vector3(1.2f, 1f, 1.2f));
                    _drawn.Add(seg);
                }
            }

            /// <summary>A piece of rope 12 cm across from one point to another.</summary>
            public static Transform3D Piece(Vector3 a, Vector3 b)
            {
                float length = Mathf.Max(0.001f, a.DistanceTo(b));
                Vector3 dir = (b - a) / length, axis = Vector3.Up.Cross(dir);
                Basis turn = axis.LengthSquared() > 1e-6f
                    ? new Basis(axis.Normalized(), Mathf.Acos(Mathf.Clamp(Vector3.Up.Dot(dir), -1f, 1f)))
                    : Basis.Identity;
                return new Transform3D(turn * Basis.FromScale(new Vector3(1f, length, 1f)), (a + b) * 0.5f);
            }

            public float RopeLength => Plan.length;
            public float HandsAboveFeet => 1.85f;
            public float RopeLowestHands => Plan.length - 0.6f;
            public float RopeDeckHands => DesertSkyIslands.LineGrip;
            public Vector3 LandingWorldPos => Upper.WorldOf(new Vector3(Plan.landX, DesertIsland.DeckY + 0.05f, Plan.landZ));
            public Vector3 LocalOf(Vector3 world) => Upper.LocalOf(world);
            public Vector3 WorldOf(Vector3 local) => Upper.WorldOf(local);
            /// <summary>On the deck of the higher island: from there a rider goes down the line.</summary>
            public bool IsOnDeck(Vector3 world) => Upper.IsOnDeck(world);

            public Vector3 RopePointAt(float depth)
            {
                DesertSkyIslands.LineAt(Plan, depth, out float x, out float y, out float z);
                return new Vector3(x, y, z);
            }

            /// <summary>Forward is towards where the rider looks, along the line.</summary>
            public int WayAlong(int push, Vector3 facing, float depth)
            {
                Vector3 up = RopePointAt(depth - 1f) - RopePointAt(depth + 1f);
                up.Y = 0f;
                return up.Dot(facing) >= 0f ? push : -push;
            }

            public bool TryAimRope(Vector3 origin, Vector3 dir, float range, out float depth, out Vector3 point)
            {
                depth = 0f;
                point = default;
                if (!_box.Grow(range).HasPoint(origin)) return false;
                float best = float.MaxValue;
                for (int k = 0; k < DesertSkyIslands.LineSteps; k++)
                {
                    Vector3 a = _points[k], ab = _points[k + 1] - a, w = origin - a;
                    float b = dir.Dot(ab), c = ab.Dot(ab), d = dir.Dot(w), e = ab.Dot(w), den = c - b * b;
                    // the point of the piece nearest the look, then of the look nearest that
                    float u = den > 1e-6f ? Mathf.Clamp((e - b * d) / den, 0f, 1f) : 0f;
                    float t = b * u - d;
                    if (t <= 0f) continue;
                    u = Mathf.Clamp((t * b + e) / c, 0f, 1f);
                    Vector3 on = a + ab * u, to = on - origin;
                    float far = to.Length(), ahead = to.Dot(dir);
                    if (far > range || ahead <= 0f || far >= best) continue;
                    if ((to - dir * ahead).Length() > Mathf.Max(0.55f, far * 0.028f)) continue;
                    best = far;
                    depth = Plan.along[k] + (Plan.along[k + 1] - Plan.along[k]) * u;
                    point = on;
                }
                if (best == float.MaxValue) return false;
                depth = Mathf.Clamp(depth, RopeDeckHands + 0.1f, RopeLowestHands - 0.4f);
                return true;
            }
        }
    }
}
