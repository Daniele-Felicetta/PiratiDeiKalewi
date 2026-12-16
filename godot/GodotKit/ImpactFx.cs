using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>What a bullet strikes, as the eye and the ear tell it: Unity's eight families, then earth and water.</summary>
    public enum ImpactSurface
    {
        Plaster = 0,
        Stone = 1,
        Tile = 2,
        Wood = 3,
        Metal = 4,
        Fabric = 5,
        Glass = 6,
        Sand = 7,
        Earth = 8,
        Water = 9
    }

    /// <summary>
    /// The small things a fight throws about, pooled in one node of the scene: chips (lit boxes), sparks (additive streaks),
    /// dust and drops (lit soft sprites lit as if they lay flat, so that they stay dark in the dark), glows (additive soft
    /// sprites) and tracers, each kind one MultiMesh drawn in one call; up to 64 bullet holes as Decals, the oldest reused;
    /// and the pieces of a blast, its light and its ring. Once the pools have grown nothing is allocated per shot.
    /// </summary>
    public partial class ImpactFx : Node3D
    {
        public const int HoleCap = 64;
        public const float HoleLife = 28f, HoleFade = 4f;
        private const int LightCap = 12, RingCap = 8;

        private static ImpactFx s_host;
        private static Shader s_dustShader, s_glowShader, s_streakShader;
        private static GradientTexture2D s_ember;

        private enum BitLook { Chip, Streak, Dust, Glow, Beam }

        // how a bit grows and fades: dust (a puff that swells and thins), drop (holds, then fades), ember (in, then out),
        // flash (swells and fades at once), held (constant, a tracer)
        private const byte Puff = 0, Drop = 1, Ember = 2, Flare = 3, Held = 4;

        private struct ImpactBit
        {
            public Vector3 Pos, Vel, Axis, Shape;
            public Color Col;
            public float Age, Life, Size0, Size1, Gravity, Drag, Angle, Spin, Floor, Alpha;
            public int Bounces;
            public byte Fade;
        }

        private sealed class ImpactPool
        {
            public readonly ImpactBit[] Bits;
            public readonly float[] Buffer;
            public readonly MultiMesh Mesh;
            public readonly MultiMeshInstance3D Node;
            public readonly BitLook Look;
            public readonly Rid MeshRid;
            public int Count;
            public bool Shown;
            private int _cursor;

            public ImpactPool(BitLook look, int capacity, Mesh mesh, Material material)
            {
                Look = look;
                Bits = new ImpactBit[capacity];
                Buffer = new float[capacity * 16];
                Mesh = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors = true,
                    UseCustomData = false,
                    Mesh = mesh,
                    InstanceCount = capacity,
                    VisibleInstanceCount = 0,
                    CustomAabb = new Aabb(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f))
                };
                MeshRid = Mesh.GetRid();
                Node = new MultiMeshInstance3D
                {
                    Name = look + "Bits",
                    Multimesh = Mesh,
                    MaterialOverride = material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                    Visible = false
                };
            }

            /// <summary>A fresh bit; when all are in use the one after the last reused goes.</summary>
            public ref ImpactBit Add()
            {
                int i;
                if (Count < Bits.Length) i = Count++;
                else i = _cursor = (_cursor + 1) % Bits.Length;
                Bits[i] = default;
                return ref Bits[i];
            }
        }

        private readonly Random _rng = new(4242);
        private ImpactPool _chips, _streaks, _dust, _glows, _beams;
        private readonly Decal[] _holes = new Decal[HoleCap];
        private readonly float[] _holeAge = new float[HoleCap];
        private int _holeNext;
        private readonly OmniLight3D[] _lights = new OmniLight3D[LightCap];
        private readonly float[] _lightAge = new float[LightCap], _lightSpan = new float[LightCap], _lightEnergy = new float[LightCap];
        private int _lightNext;
        private const float RingLife = 0.38f;
        private readonly MeshInstance3D[] _rings = new MeshInstance3D[RingCap];
        private readonly float[] _ringAge = new float[RingCap];
        private readonly Vector3[] _ringTo = new Vector3[RingCap], _ringAt = new Vector3[RingCap];
        private int _ringNext;
        private TorusMesh _torus;
        private readonly Dictionary<Color, StandardMaterial3D> _ringMats = new();
        private PhysicsRayQueryParameters3D _floorQuery;

        /// <summary>The scene's effects node, made on first use (added to the current scene at the end of the frame; what is
        /// spawned before then shows from the next frame). Null when <paramref name="anyNode"/> is not in a tree.</summary>
        public static ImpactFx Of(Node anyNode)
        {
            if (s_host != null && IsInstanceValid(s_host) && !s_host.IsQueuedForDeletion()) return s_host;
            if (anyNode == null || !anyNode.IsInsideTree()) return null;
            SceneTree tree = anyNode.GetTree();
            Node parent = tree.CurrentScene ?? tree.Root;
            s_host = new ImpactFx { Name = "ImpactFx", TopLevel = true };
            s_host.Build();
            parent.CallDeferred(Node.MethodName.AddChild, s_host);
            return s_host;
        }

        private void Build()
        {
            Array.Fill(_holeAge, HoleLife);   // every slot out until used
            Array.Fill(_ringAge, RingLife);
            var box = new BoxMesh { Size = Vector3.One };
            var quad = new QuadMesh { Size = Vector2.One };
            _chips = new ImpactPool(BitLook.Chip, 384, box, new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f
            });
            _streaks = new ImpactPool(BitLook.Streak, 256, quad, new ShaderMaterial { Shader = s_streakShader ??= new Shader { Code = StreakCode } });
            var dust = new ShaderMaterial { Shader = s_dustShader ??= new Shader { Code = DustCode } };
            dust.SetShaderParameter("puff", SoftSprites.Puff);
            _dust = new ImpactPool(BitLook.Dust, 384, quad, dust);
            var glow = new ShaderMaterial { Shader = s_glowShader ??= new Shader { Code = GlowCode } };
            glow.SetShaderParameter("puff", EmberTexture);
            _glows = new ImpactPool(BitLook.Glow, 384, quad, glow);
            _beams = new ImpactPool(BitLook.Beam, 96, box, new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true
            });
            foreach (ImpactPool pool in new[] { _chips, _streaks, _dust, _glows, _beams }) AddChild(pool.Node);
        }

        // ------------------------------------------------------------------ shaders
        // turned to the camera keeping the bit's size; lit as a surface facing up, so that dust in a dark room stays dark
        private const string DustCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert, specular_disabled;
uniform sampler2D puff : source_color, filter_linear_mipmap, repeat_disable;
void vertex() {
	float s = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
}
void fragment() {
	ALBEDO = COLOR.rgb;
	ALPHA = COLOR.a * texture(puff, UV).a;
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
}";

        private const string GlowCode = @"
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, fog_disabled;
uniform sampler2D puff : source_color, filter_linear_mipmap, repeat_disable;
void vertex() {
	float s = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
}
void fragment() {
	vec4 t = texture(puff, UV);
	ALBEDO = COLOR.rgb * t.rgb;
	ALPHA = COLOR.a * t.a;
}";

        // a thin streak along the bit's Y (its length), its X the width, turned about Y to face the camera
        private const string StreakCode = @"
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, fog_disabled;
void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	vec3 along = MODEL_MATRIX[1].xyz;
	float width = length(MODEL_MATRIX[0].xyz);
	float len = length(along);
	vec3 dir = len > 0.00001 ? along / len : vec3(0.0, 1.0, 0.0);
	vec3 side = cross(dir, INV_VIEW_MATRIX[3].xyz - origin);
	side = length(side) > 0.00001 ? normalize(side) : vec3(1.0, 0.0, 0.0);
	vec3 world = origin + side * (VERTEX.x * width) + dir * (VERTEX.y * len);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
}
void fragment() {
	vec2 q = UV * 2.0 - 1.0;
	ALBEDO = COLOR.rgb;
	ALPHA = COLOR.a * (1.0 - q.x * q.x) * (1.0 - q.y * q.y);
}";

        /// <summary>The spells' soft spark (AfflictionLook.Puffs): white, fading from the middle to the rim.</summary>
        private static GradientTexture2D EmberTexture => s_ember ??= new GradientTexture2D
        {
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
            Gradient = new Gradient { Offsets = new[] { 0f, 0.45f, 1f }, Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0.6f), new Color(1f, 1f, 1f, 0f) } }
        };

        // ------------------------------------------------------------------ the frame
        public override void _Process(double delta)
        {
            float dt = MathF.Min((float)delta, 0.1f);
            Step(_chips, dt);
            Step(_streaks, dt);
            Step(_dust, dt);
            Step(_glows, dt);
            Step(_beams, dt);
            StepHoles(dt);
            StepLights(dt);
            StepRings(dt);
        }

        private static void Step(ImpactPool pool, float dt)
        {
            if (pool.Count == 0)
            {
                if (pool.Shown) pool.Node.Visible = pool.Shown = false;
                return;
            }
            ImpactBit[] bits = pool.Bits;
            float[] buf = pool.Buffer;
            int live = 0;
            Vector3 lo = new(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            float reach = 0f;
            for (int i = 0; i < pool.Count; i++)
            {
                ImpactBit b = bits[i];
                b.Age += dt;
                if (b.Age >= b.Life) continue;
                float k = b.Age / b.Life;
                Vector3 x, y, z;
                Color c = b.Col;
                switch (pool.Look)
                {
                    case BitLook.Chip:
                    {
                        if (b.Bounces < 3)
                        {
                            b.Vel.Y -= b.Gravity * dt;
                            if (b.Drag > 0f) b.Vel *= MathF.Max(0f, 1f - b.Drag * dt);
                            b.Pos += b.Vel * dt;
                            b.Angle += b.Spin * dt;
                            // on the floor found under the impact: a couple of bounces, then it lies there
                            if (b.Pos.Y < b.Floor + 0.004f && b.Vel.Y < 0f)
                            {
                                if (++b.Bounces >= 3 || -b.Vel.Y < 0.6f)
                                {
                                    b.Bounces = 3;
                                    b.Pos.Y = b.Floor + 0.004f;
                                    b.Vel = Vector3.Zero;
                                }
                                else
                                {
                                    b.Vel = new Vector3(b.Vel.X * 0.45f, -b.Vel.Y * 0.3f, b.Vel.Z * 0.45f);
                                    b.Spin *= 0.5f;
                                }
                            }
                        }
                        float s = b.Size0 * (k > 0.7f ? (1f - k) / 0.3f : 1f);
                        var turn = new Basis(b.Axis, b.Angle);
                        x = turn.X * (s * b.Shape.X);
                        y = turn.Y * (s * b.Shape.Y);
                        z = turn.Z * (s * b.Shape.Z);
                        break;
                    }
                    case BitLook.Streak:
                    {
                        b.Vel.Y -= b.Gravity * dt;
                        b.Pos += b.Vel * dt;
                        float s = b.Size0 + (b.Size1 - b.Size0) * k;
                        float speed = b.Vel.Length();
                        Vector3 dir = speed > 0.001f ? b.Vel / speed : Vector3.Up;
                        x = new Vector3(s, 0f, 0f);
                        y = dir * (s * (2f + speed * 0.9f));
                        z = Vector3.Back;
                        c.A = b.Alpha * (1f - k);
                        break;
                    }
                    case BitLook.Beam:
                    {
                        Vector3 along = b.Shape - b.Pos;
                        float len = along.Length();
                        Vector3 dir = along / MathF.Max(len, 0.0001f);
                        Vector3 side = dir.Cross(MathF.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up).Normalized();
                        x = side * b.Size0;
                        y = side.Cross(dir) * b.Size0;
                        z = dir * len;
                        float w = MathF.Max(len, b.Size0);
                        reach = MathF.Max(reach, w);
                        WriteBit(buf, live++, x, y, z, (b.Pos + b.Shape) * 0.5f, c, ref lo, ref hi);
                        bits[live - 1] = b;
                        continue;
                    }
                    default:   // dust, drops and glows: turned to the camera in the shader, only the size matters here
                    {
                        b.Vel.Y -= b.Gravity * dt;
                        if (b.Drag > 0f) b.Vel *= MathF.Max(0f, 1f - b.Drag * dt);
                        b.Pos += b.Vel * dt;
                        if (b.Pos.Y < b.Floor) b.Age = b.Life;    // a drop that reaches the floor is gone
                        float s;
                        switch (b.Fade)
                        {
                            case Puff:
                                s = b.Size0 + (b.Size1 - b.Size0) * MathF.Sqrt(k);
                                c.A = b.Alpha * (1f - k) * MathF.Min(1f, b.Age / 0.05f);
                                break;
                            case Drop:
                                s = b.Size0 + (b.Size1 - b.Size0) * k;
                                c.A = b.Alpha * (k > 0.7f ? (1f - k) / 0.3f : 1f);
                                break;
                            case Ember:
                                s = b.Size0;
                                c.A = b.Alpha * (k < 0.2f ? k / 0.2f : (1f - k) / 0.8f);
                                break;
                            case Flare:
                                s = b.Size0 + (b.Size1 - b.Size0) * k;
                                c.A = b.Alpha * (1f - k);
                                break;
                            default:
                                s = b.Size0;
                                c.A = b.Alpha;
                                break;
                        }
                        x = new Vector3(s, 0f, 0f);
                        y = new Vector3(0f, s, 0f);
                        z = new Vector3(0f, 0f, s);
                        break;
                    }
                }
                reach = MathF.Max(reach, x.Length() + y.Length());
                WriteBit(buf, live++, x, y, z, b.Pos, c, ref lo, ref hi);
                bits[live - 1] = b;
            }
            pool.Count = live;
            if (live == 0)
            {
                pool.Node.Visible = pool.Shown = false;
                pool.Mesh.VisibleInstanceCount = 0;
                return;
            }
            RenderingServer.MultimeshSetBuffer(pool.MeshRid, buf);
            pool.Mesh.VisibleInstanceCount = live;
            Vector3 pad = new(reach + 0.05f, reach + 0.05f, reach + 0.05f);
            pool.Node.CustomAabb = new Aabb(lo - pad, hi - lo + pad * 2f);
            if (!pool.Shown) pool.Node.Visible = pool.Shown = true;
        }

        private static void WriteBit(float[] b, int i, Vector3 x, Vector3 y, Vector3 z, Vector3 o, Color c, ref Vector3 lo, ref Vector3 hi)
        {
            int k = i * 16;
            b[k] = x.X; b[k + 1] = y.X; b[k + 2] = z.X; b[k + 3] = o.X;
            b[k + 4] = x.Y; b[k + 5] = y.Y; b[k + 6] = z.Y; b[k + 7] = o.Y;
            b[k + 8] = x.Z; b[k + 9] = y.Z; b[k + 10] = z.Z; b[k + 11] = o.Z;
            b[k + 12] = c.R; b[k + 13] = c.G; b[k + 14] = c.B; b[k + 15] = c.A;
            lo = new Vector3(MathF.Min(lo.X, o.X), MathF.Min(lo.Y, o.Y), MathF.Min(lo.Z, o.Z));
            hi = new Vector3(MathF.Max(hi.X, o.X), MathF.Max(hi.Y, o.Y), MathF.Max(hi.Z, o.Z));
        }

        // ------------------------------------------------------------------ spawning bits
        private float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        /// <summary>A point in the unit ball (Unity's insideUnitSphere).</summary>
        private Vector3 InBall()
        {
            while (true)
            {
                var p = new Vector3(Rand(-1f, 1f), Rand(-1f, 1f), Rand(-1f, 1f));
                if (p.LengthSquared() <= 1f) return p;
            }
        }

        private Vector3 OnSphere()
        {
            Vector3 p = InBall();
            float l = p.Length();
            return l > 0.001f ? p / l : Vector3.Up;
        }

        /// <summary>The floor under a point, three metres down at most (where chips come to rest); very low when none.</summary>
        private float FloorUnder(Vector3 p)
        {
            if (!IsInsideTree()) return -1e4f;
            _floorQuery ??= new PhysicsRayQueryParameters3D { CollisionMask = 1 };
            _floorQuery.From = p;
            _floorQuery.To = p + Vector3.Down * 3f;
            Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(_floorQuery);
            return hit.Count > 0 && hit.TryGetValue("position", out Variant at) ? at.AsVector3().Y : -1e4f;
        }

        private void AddDust(Vector3 pos, Vector3 vel, float size0, float size1, float life, float alpha, Color col, float drag, float gravity = 0f, byte fade = Puff, float floor = -1e4f)
        {
            ref ImpactBit b = ref _dust.Add();
            b.Pos = pos; b.Vel = vel; b.Size0 = size0; b.Size1 = size1; b.Life = life; b.Alpha = alpha;
            b.Col = col.SrgbToLinear(); b.Drag = drag; b.Gravity = gravity; b.Fade = fade; b.Floor = floor;
        }

        private void AddGlow(Vector3 pos, Vector3 vel, float size0, float size1, float life, float alpha, Color col, byte fade, float gravity = 0f)
        {
            ref ImpactBit b = ref _glows.Add();
            b.Pos = pos; b.Vel = vel; b.Size0 = size0; b.Size1 = size1; b.Life = life; b.Alpha = alpha;
            b.Col = col.SrgbToLinear(); b.Fade = fade; b.Gravity = gravity; b.Floor = -1e4f;
        }

        private void AddSpark(Vector3 pos, Vector3 vel, float size0, float size1, float life, Color col, float gravity = 9f)
        {
            ref ImpactBit b = ref _streaks.Add();
            b.Pos = pos; b.Vel = vel; b.Size0 = size0; b.Size1 = size1; b.Life = life; b.Alpha = 1f;
            b.Col = col.SrgbToLinear(); b.Gravity = gravity;
        }

        private void AddChip(Vector3 pos, Vector3 vel, float size, Vector3 shape, float life, Color col, float gravity, float drag, float floor)
        {
            ref ImpactBit b = ref _chips.Add();
            b.Pos = pos; b.Vel = vel; b.Size0 = size; b.Shape = shape; b.Life = life;
            b.Col = col.SrgbToLinear(); b.Gravity = gravity; b.Drag = drag; b.Floor = floor;
            b.Axis = OnSphere(); b.Angle = Rand(0f, Mathf.Tau); b.Spin = Mathf.DegToRad(Rand(-900f, 900f));
        }

        // ------------------------------------------------------------------ tracers
        /// <summary>A straight streak of light from a muzzle to where the bullet stopped (unlit, as wide as asked within
        /// 1.2-6 cm), for <paramref name="life"/> seconds.</summary>
        public void Tracer(Vector3 start, Vector3 end, Color color, float width, float life)
        {
            if (start.DistanceSquaredTo(end) < 0.04f) return;
            ref ImpactBit b = ref _beams.Add();
            b.Pos = start; b.Shape = end; b.Life = life; b.Alpha = 1f;
            b.Size0 = Math.Clamp(width * 1.8f, 0.012f, 0.06f);
            b.Col = color.SrgbToLinear();
            b.Fade = Held;
        }

        // ------------------------------------------------------------------ holes
        private void Hole(ImpactSurface surface, Vector3 p, Vector3 n, float size)
            => PlaceDecal(HoleTexture(surface), Colors.White, p, n, size);

        private void PlaceDecal(Texture2D tex, Color modulate, Vector3 p, Vector3 n, float size)
        {
            int i = _holeNext;
            _holeNext = (_holeNext + 1) % HoleCap;
            Decal d = _holes[i];
            if (d == null || !IsInstanceValid(d))
            {
                d = _holes[i] = new Decal
                {
                    Name = "Hole" + i,
                    AlbedoMix = 1f,
                    NormalFade = 0.5f,
                    UpperFade = 0.15f,
                    LowerFade = 0.15f,
                    CullMask = 1,
                    DistanceFadeEnabled = true,
                    DistanceFadeBegin = 30f,
                    DistanceFadeLength = 10f
                };
                AddChild(d);
            }
            _holeAge[i] = 0f;
            d.TextureAlbedo = tex;
            d.Modulate = modulate;
            d.Size = new Vector3(size, 0.08f, size);
            // the decal projects along its -Y: Y out of the wall, a random turn about it
            Vector3 t = (MathF.Abs(n.Y) > 0.95f ? Vector3.Right : Vector3.Up).Cross(n).Normalized();
            Vector3 b = n.Cross(t);
            float roll = Rand(0f, Mathf.Tau), cs = MathF.Cos(roll), sn = MathF.Sin(roll);
            Vector3 x = t * cs + b * sn;
            d.Transform = new Transform3D(new Basis(x, n, x.Cross(n)), p);
            d.Visible = true;
        }

        // ages are kept here, so that an idle frame asks the engine nothing: a slot past its life (or never used) is out
        private void StepHoles(float dt)
        {
            for (int i = 0; i < HoleCap; i++)
            {
                if (_holeAge[i] >= HoleLife) continue;
                Decal d = _holes[i];
                float age = _holeAge[i] += dt;
                if (age >= HoleLife) d.Visible = false;
                else if (age > HoleLife - HoleFade) d.Modulate = new Color(1f, 1f, 1f, (HoleLife - age) / HoleFade);
            }
        }

        // ------------------------------------------------------------------ the pieces of a blast (once the spells' own)
        /// <summary>Soft additive sparks flung every way from a point and falling a little (the spells' sparks: 16 cm each,
        /// in for a fifth of their life and out over the rest).</summary>
        public void Embers(Vector3 at, Color col, int amount, float speed, float life)
        {
            for (int i = 0; i < amount; i++)
                AddGlow(at + InBall() * 0.15f, OnSphere() * Rand(speed * 0.5f, speed), 0.16f, 0.16f, life, col.A, col, Ember, 4f);
        }

        /// <summary>A light at a point that goes out over <paramref name="seconds"/>.</summary>
        public void Glow(Vector3 at, Color col, float energy, float range, float seconds)
        {
            int i = _lightNext;
            _lightNext = (_lightNext + 1) % LightCap;
            OmniLight3D light = _lights[i];
            if (light == null || !IsInstanceValid(light))
            {
                light = _lights[i] = new OmniLight3D { Name = "Glow" + i, ShadowEnabled = false, Visible = false };
                AddChild(light);
            }
            light.LightColor = col;
            light.LightEnergy = energy;
            light.OmniRange = range;
            light.Position = at;
            light.Visible = true;
            _lightAge[i] = 0f;
            _lightSpan[i] = MathF.Max(0.01f, seconds);
            _lightEnergy[i] = energy;
        }

        private void StepLights(float dt)
        {
            for (int i = 0; i < LightCap; i++)
            {
                if (_lightAge[i] >= _lightSpan[i]) continue;
                OmniLight3D light = _lights[i];
                float age = _lightAge[i] += dt;
                if (age >= _lightSpan[i]) light.Visible = false;
                else light.LightEnergy = _lightEnergy[i] * (1f - age / _lightSpan[i]);
            }
        }

        /// <summary>A glowing ring that runs out across the ground to <paramref name="radius"/> in 0.35 s.</summary>
        public void Ring(Vector3 at, float radius, Color col)
        {
            int i = _ringNext;
            _ringNext = (_ringNext + 1) % RingCap;
            MeshInstance3D ring = _rings[i];
            if (ring == null || !IsInstanceValid(ring))
            {
                ring = _rings[i] = new MeshInstance3D
                {
                    Name = "Ring" + i,
                    Mesh = _torus ??= new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f },
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Visible = false
                };
                AddChild(ring);
            }
            if (!_ringMats.TryGetValue(col, out StandardMaterial3D mat))
            {
                var c = new Color(col, 0.55f);
                mat = _ringMats[col] = new StandardMaterial3D
                {
                    AlbedoColor = c,
                    EmissionEnabled = true,
                    Emission = c,
                    EmissionEnergyMultiplier = 2.4f,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha
                };
            }
            ring.MaterialOverride = mat;
            ring.Transform = new Transform3D(Basis.Identity.Scaled(new Vector3(0.4f, 0.4f, 0.4f)), at);
            ring.Visible = true;
            _ringAge[i] = 0f;
            _ringAt[i] = at;
            _ringTo[i] = new Vector3(radius, radius * 0.25f, radius);
        }

        private void StepRings(float dt)
        {
            for (int i = 0; i < RingCap; i++)
            {
                if (_ringAge[i] >= RingLife) continue;
                MeshInstance3D ring = _rings[i];
                float age = _ringAge[i] += dt;
                if (age >= RingLife)
                {
                    ring.Visible = false;
                    continue;
                }
                float k = MathF.Min(1f, age / 0.35f);
                k = 1f - (1f - k) * (1f - k);   // quadratic, easing out
                Vector3 s = new Vector3(0.4f, 0.4f, 0.4f).Lerp(_ringTo[i], k);
                ring.Transform = new Transform3D(new Basis(new Vector3(s.X, 0f, 0f), new Vector3(0f, s.Y, 0f), new Vector3(0f, 0f, s.Z)), _ringAt[i]);
            }
        }

        /// <summary>A device going off: a flash of <paramref name="tint"/>, a cloud of dust and grit, sparks and a ring out to
        /// <paramref name="radius"/>.</summary>
        public void Blast(Vector3 at, float radius, Color tint)
        {
            Glow(at + Vector3.Up * 0.5f, tint, 8f, 10f, 0.35f);
            Embers(at + Vector3.Up * 0.2f, tint.Lerp(Colors.White, 0.5f), 48, 9f, 0.55f);
            for (int i = 0; i < 36; i++)
            {
                Vector3 v = InBall() * 11f + Vector3.Up * 3f;
                AddSpark(at + Vector3.Up * 0.2f, v, 0.05f, 0.008f, Rand(0.3f, 0.7f), tint.Lerp(Colors.White, 0.5f));
            }
            Ring(at + Vector3.Up * 0.15f, radius, tint);
            float floor = FloorUnder(at + Vector3.Up * 0.3f);
            var dust = new Color(0.62f, 0.56f, 0.46f);
            for (int i = 0; i < 12; i++)
            {
                Vector3 v = OnSphere() * Rand(1.5f, 3.5f) + Vector3.Up * 1.2f;
                AddDust(at + InBall() * 0.4f + Vector3.Up * 0.3f, v, 0.3f, Rand(1.1f, 1.8f), Rand(1.2f, 1.8f), 0.45f, dust, 1.8f);
            }
            for (int i = 0; i < 16; i++)
            {
                Vector3 v = (OnSphere() + Vector3.Up * 0.8f).Normalized() * Rand(3f, 7f);
                AddChip(at + Vector3.Up * 0.1f, v, Rand(0.012f, 0.028f), new Vector3(1f, Rand(0.8f, 1.6f), 0.7f), Rand(1.2f, 1.8f),
                        new Color(0.46f, 0.40f, 0.32f).Lerp(new Color(0.30f, 0.26f, 0.21f), Rand(0f, 1f)), 9.8f, 0f, floor);
            }
        }
    }
}
