using System;
using System.Collections.Generic;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// The creatures Unity builds in code or animates part by part: the Sentinella (an imported brass machine), the
    /// Veglia (a wax votive mask with candles and veils) and the Portachiavi (the reception's pigeonholes on key legs).
    /// Each builder returns a body facing +Z, as the models do; coordinates are Unity's, the creatures being symmetrical.
    /// </summary>
    public static partial class DesertCreatureModels
    {
        public static Node3D Sentinel(EnemyRig rig)
        {
            Node3D model = AssetLoader.InstantiateOrFallback("res://assets/Sentinel/Sentinel.fbx", () => null);
            if (model == null) return null;
            return new SentinelBody(rig, model);
        }

        public static Node3D Vigil(EnemyRig rig) => PryingEyes.Edition.Pirate ? new LanternBody(rig) : new VigilBody(rig);

        public static Node3D KeyKeeper(EnemyRig rig) => new KeeperBody(rig);

        /// <summary>The red embers in a statue's eyes, lit only while it moves.</summary>
        public static Node3D StatueEyes() => new EyeEmbers { Position = new Vector3(0f, 1.59f, 0.17f) };

        // ------------------------------------------------------------------ shared

        private static float Smooth(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static Basis Euler(float x, float y, float z) =>
            Basis.FromEuler(new Vector3(Mathf.DegToRad(x), Mathf.DegToRad(y), Mathf.DegToRad(z)));

        private static StandardMaterial3D Glow(Color color, float energy) => new()
        {
            AlbedoColor = color * 0.25f,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = energy
        };

        private static StandardMaterial3D _dark;
        private static StandardMaterial3D Dark => _dark ??= new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.045f, 0.04f) };

        /// <summary>A body animated from its enemy's state.</summary>
        private abstract partial class CreatureBody : Node3D
        {
            protected readonly EnemyRig Rig;
            protected float Clock, DeadFor;

            protected CreatureBody(EnemyRig rig) => Rig = rig;

            // The rig and its joints share a physics tick so Godot can interpolate the whole pose at render time.
            public override void _PhysicsProcess(double delta)
            {
                float dt = (float)delta;
                Clock += dt;
                DeadFor = Rig.IsDead ? DeadFor + dt : 0f;
                Animate(dt);
            }

            protected abstract void Animate(float dt);

            /// <summary>Carry the last visible pose across a change of state while the new pose keeps advancing.</summary>
            protected sealed class PoseTransition
            {
                private readonly Node3D[] _joints;
                private readonly Transform3D[] _from;
                private float _elapsed, _duration;

                public PoseTransition(params Node3D[] joints)
                {
                    _joints = joints;
                    _from = new Transform3D[joints.Length];
                }

                public void Begin(float duration)
                {
                    for (int i = 0; i < _joints.Length; i++) _from[i] = _joints[i].Transform;
                    _elapsed = 0f;
                    _duration = duration;
                }

                public void Apply(float dt)
                {
                    if (_elapsed >= _duration) return;
                    _elapsed += dt;
                    float blend = Smooth(_elapsed / _duration);
                    for (int i = 0; i < _joints.Length; i++)
                        _joints[i].Transform = _from[i].InterpolateWith(_joints[i].Transform, blend);
                }
            }

            /// <summary>How far a lunge has wound up (1 as it strikes), and the body's pitch along it.</summary>
            protected static float Tension(float t) => t <= EnemyRig.LungeWindup
                ? Smooth(t / EnemyRig.LungeWindup)
                : 1f - Smooth((t - EnemyRig.LungeWindup) / (EnemyRig.LungeDuration - EnemyRig.LungeWindup));

            protected static float Pitch(float t) => t <= EnemyRig.LungeWindup ? -16f * Tension(t)
                : t <= EnemyRig.LungeContact
                    ? Mathf.Lerp(-16f, 22f, Smooth((t - EnemyRig.LungeWindup) / (EnemyRig.LungeContact - EnemyRig.LungeWindup)))
                    : Mathf.Lerp(22f, 0f, Smooth((t - EnemyRig.LungeContact) / (EnemyRig.LungeDuration - EnemyRig.LungeContact)));
        }

        private partial class EyeEmbers : OmniLight3D
        {
            private EnemyRig _rig;

            public EyeEmbers()
            {
                LightColor = new Color(1f, 0.22f, 0.08f);
                OmniRange = 2.2f;
                LightEnergy = 0f;
            }

            public override void _Ready()
            {
                for (Node n = GetParent(); n != null && _rig == null; n = n.GetParent()) _rig = n as EnemyRig;
            }

            public override void _Process(double delta)
            {
                bool moving = _rig != null && !_rig.IsDead && new Vector2(_rig.Velocity.X, _rig.Velocity.Z).LengthSquared() > 0.25f;
                LightEnergy = Mathf.MoveToward(LightEnergy, moving ? 2.2f : 0f, (float)delta * 12f);
            }
        }

        // ------------------------------------------------------------------ the Sentinella
        private partial class SentinelBody : CreatureBody
        {
            private static readonly Color Ember = new(1f, 0.41f, 0.09f);
            private const int EyeSteps = 16;
            private static Dictionary<string, Material> _palette;
            private static readonly StandardMaterial3D[] EyeLevels = new StandardMaterial3D[EyeSteps + 1];

            /// <summary>A part of the machine, moved in the model's space around its own pivot.</summary>
            private readonly struct Limb
            {
                private readonly Node3D _node;
                private readonly Transform3D _toModel, _rest;

                public Limb(Node3D node, Node3D model)
                {
                    _node = node;
                    Transform3D t = Transform3D.Identity;
                    for (Node n = node.GetParent(); n != null && n != model; n = n.GetParent())
                        if (n is Node3D spatial) t = spatial.Transform * t;
                    _toModel = t;
                    _rest = t * node.Transform;
                }

                public Vector3 RestAt => _rest.Origin;
                public void Move(Basis turn, Vector3 by = default) =>
                    _node.Transform = _toModel.AffineInverse() * new Transform3D(turn * _rest.Basis, _rest.Origin + by);
            }

            private readonly Limb _chassis, _censer, _aperture;
            private readonly Limb[] _wings = new Limb[2];
            private readonly float[] _side = new float[2];
            private readonly Limb[,] _feathers = new Limb[2, 3];
            private readonly Limb[] _shutters = new Limb[6];
            private bool _whole;
            private readonly MeshInstance3D _eye;
            private readonly OmniLight3D _light;

            public SentinelBody(EnemyRig rig, Node3D model) : base(rig)
            {
                var core = new Node3D { Position = new Vector3(0f, 0.45f, 0f) };
                AddChild(core);
                core.AddChild(model);
                Dress(model);

                _whole = true;
                Limb Find(string name)
                {
                    if (model.FindChild(name, true, false) is Node3D node) return new Limb(node, model);
                    _whole = false;
                    return default;
                }
                _chassis = Find("Chassis");
                _censer = Find("Censer");
                _aperture = Find("Aperture");
                for (int side = 0; side < 2; side++)
                {
                    string label = side == 0 ? "Left" : "Right";
                    _wings[side] = Find("Wing" + label);
                    _side[side] = _whole ? MathF.Sign(_wings[side].RestAt.X) : 0f;
                    for (int i = 0; i < 3; i++) _feathers[side, i] = Find($"Feather{label}{i}");
                }
                for (int i = 0; i < _shutters.Length; i++) _shutters[i] = Find($"Shutter{i}");
                _eye = model.FindChild("Aperture_Mesh", true, false) as MeshInstance3D;
                _light = new OmniLight3D { Position = new Vector3(0f, 0.04f, 0.67f), LightColor = Ember, OmniRange = 2.4f, LightEnergy = 0f };
                core.AddChild(_light);
            }

            private static void Dress(Node node)
            {
                if (_palette == null)
                {
                    var wear = AssetLoader.LoadTextureOrNull("res://assets/Sentinel/Patina.png");
                    StandardMaterial3D Metal(Color color, float metallic, float smoothness) =>
                        new() { AlbedoColor = color, AlbedoTexture = wear, Metallic = metallic, Roughness = 1f - smoothness };
                    _palette = new Dictionary<string, Material>
                    {
                        ["Iron"] = Metal(new Color(0.24f, 0.20f, 0.17f), 0.53f, 0.37f),
                        ["Brass"] = Metal(new Color(0.78f, 0.50f, 0.23f), 0.59f, 0.50f),
                        ["Verdigris"] = Metal(new Color(0.17f, 0.38f, 0.33f), 0.39f, 0.41f),
                        ["Enamel"] = Metal(new Color(0.34f, 0.095f, 0.06f), 0.32f, 0.43f),
                        ["Ember"] = Glow(Ember, 0.4f)
                    };
                }
                if (node is MeshInstance3D mi && mi.Mesh != null)
                    for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                        if (_palette.TryGetValue(mi.Mesh.SurfaceGetMaterial(s)?.ResourceName ?? "", out Material m))
                            mi.SetSurfaceOverrideMaterial(s, m);
                foreach (Node child in node.GetChildren()) Dress(child);
            }

            protected override void Animate(float dt)
            {
                float charge = Rig.IsDead ? 0f : Rig.ShotCharge;
                float fire = Rig.IsDead ? 1f : Rig.ShotRecovered;
                float recoil = Smooth(fire / 0.09f) * MathF.Pow(1f - fire, 3f);
                float brace = Smooth(charge) * 0.8f + (1f - fire) * 0.8f;
                float limp = Math.Clamp(DeadFor * 3.5f, 0f, 1f);
                float hit = Math.Clamp(Rig.HitPulse, 0f, 1f);
                float beat = Clock * 5.4f + Rig.Phase;

                if (_whole)
                {
                    _chassis.Move(Euler(-15f * recoil + 7f * limp, 0f, (4f * MathF.Sin(beat * 0.53f) + 9f * hit) * (1f - brace)),
                        new Vector3(0f, MathF.Sin(beat) * 0.04f * (1f - brace) * (1f - limp), -0.16f * recoil));
                    _censer.Move(Euler(MathF.Sin(beat * 0.71f) * 12f + 34f * recoil, 0f, MathF.Sin(beat * 0.51f) * 15f));
                    for (int side = 0; side < 2; side++)
                    {
                        float s = _side[side];
                        float flap = MathF.Sin(beat + side * 0.14f) * (16f - 13f * brace) + 14f * brace - 36f * limp;
                        _wings[side].Move(Euler(0f, s * (brace * 13f + limp * 32f), s * flap));
                        for (int i = 0; i < 3; i++)
                            _feathers[side, i].Move(Euler(0f, 0f,
                                s * (MathF.Sin(beat - i * 0.41f) * (4f + 3f * i) * (1f - brace) * (1f - limp) - 6f * i * brace + 10f * recoil)));
                    }
                    // the shutters draw back from the eye and twist, like an iris
                    float open = Mathf.Lerp(0.25f, 0.95f, brace) * (1f - limp);
                    var twist = new Basis(new Vector3(0f, 0f, 1f), Mathf.DegToRad(-35f * open));
                    foreach (Limb shutter in _shutters)
                    {
                        Vector3 radial = shutter.RestAt - _aperture.RestAt;
                        radial.Z = 0f;
                        shutter.Move(twist, radial.Normalized() * (0.066f * open));
                    }
                }

                float flash = MathF.Pow(1f - fire, 12f);
                int level = limp >= 0.5f ? 0 : Math.Clamp((int)MathF.Round((charge * charge + flash) * EyeSteps), 0, EyeSteps);
                if (_eye != null) _eye.SetSurfaceOverrideMaterial(0, limp >= 0.5f ? Dark : EyeAt(level));
                _light.LightEnergy = (charge * charge * 1.7f + flash * 3.1f) * (1f - limp);
            }

            private static StandardMaterial3D EyeAt(int level)
            {
                if (EyeLevels[level] != null) return EyeLevels[level];
                float k = level / (float)EyeSteps;
                Color c = (Ember * 0.65f).Lerp(new Color(1f, 0.78f, 0.32f) * 3.9f, k);
                float energy = MathF.Max(0.65f, MathF.Max(c.R, MathF.Max(c.G, c.B)));
                return EyeLevels[level] = Glow(new Color(c.R / energy, c.G / energy, c.B / energy), energy);
            }
        }

        // ------------------------------------------------------------------ the Veglia
        private partial class VigilBody : CreatureBody
        {
            private static ArrayMesh _mask, _iris, _halo, _candles, _flame;
            private static readonly ArrayMesh[] _veils = new ArrayMesh[3];
            private static SphereMesh _socket;
            private static StandardMaterial3D _wax, _veil, _glow, _brass, _fire, _heart;

            private readonly Node3D _body, _haloNode, _irisNode;
            private readonly Node3D[] _flames = new Node3D[3];
            private readonly Node3D[] _drapes = new Node3D[3];
            private readonly List<(MeshInstance3D Mesh, int Surface)> _lit = new();
            private float _beat;

            public VigilBody(EnemyRig rig) : base(rig)
            {
                Sculpt();
                _body = new Node3D { Position = new Vector3(0f, 0.45f, 0f) };
                AddChild(_body);
                Put(_body, _mask);
                MeshInstance3D socket = Put(_body, _socket, new Vector3(0f, 0.025f, 0.06f));
                socket.Scale = new Vector3(0.135f, 0.12f, 0.11f);
                socket.SetSurfaceOverrideMaterial(0, _veil);
                _irisNode = Put(_body, _iris, new Vector3(0f, 0.025f, 0.123f));
                _haloNode = Put(_body, _halo, new Vector3(0f, 0.035f, -0.045f));
                Put(_body, _candles);
                for (int i = 0; i < 3; i++)
                {
                    float x = (i - 1) * 0.225f, bottom = i == 1 ? 0.29f : 0.13f, height = i == 0 ? 0.19f : 0.12f;
                    _flames[i] = Put(_body, _flame, new Vector3(x, bottom + height + 0.015f, 0f));
                    _drapes[i] = Put(_body, _veils[i]);
                }
                var candleLight = new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.2f), LightEnergy = 0.7f, OmniRange = 2.6f, Position = new Vector3(0f, 0.42f, 0.1f) };
                _body.AddChild(candleLight);
            }

            private MeshInstance3D Put(Node3D parent, Mesh mesh, Vector3 at = default)
            {
                var mi = new MeshInstance3D { Mesh = mesh, Position = at };
                parent.AddChild(mi);
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    Material m = mesh.SurfaceGetMaterial(s);
                    if (m != null && (m == _glow || m == _fire || m == _heart)) _lit.Add((mi, s));
                }
                return mi;
            }

            protected override void Animate(float dt)
            {
                _beat += dt * (Rig.IsAwake ? 5.5f : 2.5f);
                float t = _beat + Rig.Phase;
                if (Rig.IsDead)
                {
                    foreach (var (mesh, surface) in _lit) mesh.SetSurfaceOverrideMaterial(surface, Dark);
                    _body.Scale = new Vector3(1f, 0.55f, 1f);
                    return;
                }
                float lunge = Rig.LungeTime;
                float attack = lunge >= 0f ? Tension(lunge) : 0f;
                _body.Basis = Euler((lunge >= 0f ? Pitch(lunge) : 0f) + MathF.Sin(t * 0.5f) * 2f, 0f, MathF.Sin(t * 0.7f) * 2f);
                _haloNode.Basis = Euler(0f, MathF.Sin(t * 0.3f) * 5f, attack * 12f) * Basis.FromScale(new Vector3(1f, 1.19f, 1f));
                _irisNode.Scale = Vector3.One * (1f + attack * 0.45f);
                for (int i = 0; i < 3; i++)
                {
                    float flutter = 1f + 0.09f * MathF.Sin(Clock * 17f + i * 1.8f);
                    _flames[i].Basis = Euler(MathF.Sin(t + i) * 4f, 0f, MathF.Sin(Clock * 11f + i) * 5f)
                        * Basis.FromScale(new Vector3(1f - attack * 0.18f, flutter + attack * 0.7f, 1f));
                    _drapes[i].Basis = new Basis(new Vector3(0f, 0f, 1f),
                        Mathf.DegToRad(MathF.Sin(t + i * 1.9f) * (i == 1 ? 2f : 5f) + attack * 8f));
                }
            }

            private static void Sculpt()
            {
                if (_mask != null) return;
                _wax = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.66f, 0.47f), AlbedoTexture = Patina(913, 1), Roughness = 0.8f, Uv1Scale = Vector3.One * 3f };
                _veil = new StandardMaterial3D { AlbedoColor = new Color(0.075f, 0.085f, 0.105f), AlbedoTexture = Patina(571, 0), Roughness = 0.88f, Uv1Scale = Vector3.One * 12f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                _glow = DesertCreatureModels.Glow(new Color(1f, 0.64f, 0.24f), 0.9f);
                _brass = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.18f, 0.085f), Metallic = 0.78f, Roughness = 0.62f };
                _fire = DesertCreatureModels.Glow(new Color(1f, 0.34f, 0.045f), 2.2f);
                _heart = DesertCreatureModels.Glow(new Color(1f, 0.8f, 0.42f), 4f);
                _socket = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 20, Rings = 10 };

                // a concave mask around the socket: the hole and the rim have real thickness
                var mask = new MeshSculpt();
                static Vector3 Face(float angle, float r)
                {
                    float x = MathF.Cos(angle) * Mathf.Lerp(0.068f, 0.167f, r);
                    float y = MathF.Sin(angle) * Mathf.Lerp(0.061f, 0.238f, r);
                    x *= 1f + MathF.Min(0f, y) * 1.1f;
                    float cheek = 0.036f * MathF.Sin(r * MathF.PI);
                    float nose = 0.055f * MathF.Exp(-x * x * 900f - (y + 0.086f) * (y + 0.086f) * 1100f);
                    return new Vector3(x, y + 0.025f, 0.135f + cheek + nose - r * 0.045f);
                }
                static Vector3 Normal(float a, float r)
                {
                    Vector3 n = (Face(a + 0.002f, r) - Face(a - 0.002f, r)).Normalized()
                        .Cross((Face(a, r + 0.002f) - Face(a, r - 0.002f)).Normalized()).Normalized();
                    return n.Z < 0f ? -n : n;
                }
                const int around = 48, rows = 8;
                for (int row = 0; row < rows; row++)
                    for (int i = 0; i < around; i++)
                    {
                        float a = i * MathF.Tau / around, b = (i + 1) * MathF.Tau / around;
                        float r = (float)row / rows, next = (row + 1f) / rows;
                        mask.Quad(_wax, Face(a, r), Face(b, r), Face(b, next), Face(a, next), Normal(a, r), Normal(b, r), Normal(b, next), Normal(a, next));
                        if (row != 0 && row != rows - 1) continue;
                        float edge = row == 0 ? r : next;
                        Vector3 p = Face(a, edge), q = Face(b, edge), back = new(0f, 0f, 0.065f);
                        mask.Quad(_wax, p, q, q - back, p - back, row == 0 ? new Vector3(-p.X, -p.Y, 0f) : new Vector3(p.X, p.Y, 0f));
                    }
                // a broken lip and thin drips under the chin
                for (int i = 0; i < 8; i++)
                {
                    float x = -0.055f + i * 0.014f;
                    mask.Beam(_veil, new Vector3(x, -0.121f + 0.008f * MathF.Cos(i), 0.153f),
                        new Vector3(x + 0.014f, -0.121f + 0.008f * MathF.Cos(i + 1), 0.153f), 0.006f, 0.008f);
                }
                for (int i = 0; i < 7; i++)
                {
                    float x = (i - 3) * 0.032f, y = -0.17f - 0.03f * MathF.Cos(i * 0.7f);
                    float length = 0.045f + 0.08f * (0.5f + 0.5f * MathF.Sin(i * 2.1f));
                    mask.Turn(_wax, new Vector3(x, y, 0.09f), 12, new Vector2(0.014f, 0f), new Vector2(0.011f, -length), new Vector2(0.004f, -length - 0.014f));
                }
                _mask = mask.Build();

                var iris = new MeshSculpt();
                iris.Ring(_glow, Vector3.Zero, 0.031f, 0.008f);
                _iris = iris.Build();

                var halo = new MeshSculpt();
                halo.Ring(_brass, Vector3.Zero, 0.268f, 0.014f);
                halo.Ring(_brass, Vector3.Zero, 0.292f, 0.007f);
                for (int i = 0; i < 16; i++)
                {
                    float a = i * MathF.Tau / 16f;
                    var radial = new Vector3(MathF.Sin(a), MathF.Cos(a), 0f);
                    halo.Beam(_brass, radial * 0.27f, radial * (i % 2 == 0 ? 0.345f : 0.318f), 0.012f, 0.009f);
                }
                _halo = halo.Build();

                var candles = new MeshSculpt();
                for (int i = 0; i < 3; i++)
                {
                    float x = (i - 1) * 0.225f, bottom = i == 1 ? 0.29f : 0.13f, height = i == 0 ? 0.19f : 0.12f;
                    var foot = new Vector3(x, bottom, 0f);
                    candles.Turn(_brass, foot, 20, new Vector2(0.023f, -0.05f), new Vector2(0.05f, -0.018f), new Vector2(0.049f, 0f), new Vector2(0.033f, 0.018f));
                    candles.Turn(_wax, foot, 20, new Vector2(0.024f, 0f), new Vector2(0.026f, height - 0.018f), new Vector2(0.019f, height), new Vector2(0.009f, height - 0.008f));
                    candles.Beam(_veil, foot + new Vector3(0f, height - 0.006f, 0f), foot + new Vector3(0f, height + 0.025f, 0f), 0.005f, 0.005f);
                }
                _candles = candles.Build();

                var flame = new MeshSculpt();
                flame.Turn(_fire, Vector3.Zero, 16, new Vector2(0.003f, 0f), new Vector2(0.014f, 0.012f), new Vector2(0.018f, 0.035f),
                    new Vector2(0.013f, 0.061f), new Vector2(0.006f, 0.09f), new Vector2(0.001f, 0.112f));
                flame.Turn(_heart, new Vector3(0f, 0.004f, 0.006f), 16, new Vector2(0.002f, 0f), new Vector2(0.009f, 0.015f), new Vector2(0.005f, 0.039f), new Vector2(0.001f, 0.06f));
                _flame = flame.Build();

                for (int panel = 0; panel < 3; panel++)
                {
                    var cloth = new MeshSculpt();
                    int id = panel;
                    Vector3 P(float u, float v)
                    {
                        float t = v / 14f, a = Mathf.DegToRad(55f + id * 84f + u * 80f / 24f);
                        float radius = 0.207f + 0.075f * MathF.Sin(t * MathF.PI) - 0.025f * t;
                        radius += 0.018f * MathF.Cos(u * MathF.PI / 3f) * (0.25f + t);
                        return new Vector3(MathF.Sin(a) * radius + 0.05f * t * t * MathF.Sin(id * 2f),
                            0.27f - t * 0.94f + t * t * 0.025f * MathF.Sin(u * 0.65f + id), MathF.Cos(a) * radius - 0.13f * t * t);
                    }
                    Vector3 N(float u, float v)
                    {
                        Vector3 n = (P(u + 0.01f, v) - P(u - 0.01f, v)).Normalized().Cross((P(u, v + 0.01f) - P(u, v - 0.01f)).Normalized()).Normalized();
                        Vector3 p = P(u, v);
                        return n.Dot(new Vector3(p.X, 0f, p.Z)) < 0f ? -n : n;
                    }
                    for (int v = 0; v < 14; v++)
                        for (int u = 0; u < 24; u++)
                        {
                            cloth.Quad(_veil, P(u, v), P(u + 1, v), P(u + 1, v + 1), P(u, v + 1), N(u, v), N(u + 1, v), N(u + 1, v + 1), N(u, v + 1),
                                new Vector2(u * 0.012f, v * 0.025f), new Vector2((u + 1) * 0.012f, v * 0.025f),
                                new Vector2((u + 1) * 0.012f, (v + 1) * 0.025f), new Vector2(u * 0.012f, (v + 1) * 0.025f));
                            if (u == 0 || u == 23) cloth.Beam(_brass, P(u == 0 ? 0 : 24, v), P(u == 0 ? 0 : 24, v + 1), 0.003f, 0.003f);
                        }
                    _veils[panel] = cloth.Build();
                }
            }
        }

        // ------------------------------------------------------------------ the Portachiavi
        private partial class KeeperBody : CreatureBody
        {
            private static ArrayMesh _cabinet;
            private static readonly ArrayMesh[] _keys = new ArrayMesh[4];
            private static SphereMesh _lens;
            private static StandardMaterial3D _wood, _brass, _glow;

            private readonly Node3D _body;
            private readonly Node3D[] _legs = new Node3D[4];
            private readonly List<(MeshInstance3D Mesh, int Surface)> _lit = new();
            private float _beat;

            public KeeperBody(EnemyRig rig) : base(rig)
            {
                Sculpt();
                _body = new Node3D();
                AddChild(_body);
                Put(_body, _cabinet);
                MeshInstance3D lens = Put(_body, _lens);
                lens.Position = new Vector3(0f, 0.985f, 0.405f);
                lens.Scale = new Vector3(0.10f, 0.10f, 0.02f);
                lens.SetSurfaceOverrideMaterial(0, _glow);
                _lit.Add((lens, 0));
                for (int i = 0; i < 4; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1;
                    float z = i < 2 ? 0.24f : -0.24f;
                    _legs[i] = new Node3D { Position = new Vector3(side * 0.30f, 0.64f, z) };
                    _body.AddChild(_legs[i]);
                    Put(_legs[i], _keys[i]);
                }
            }

            private MeshInstance3D Put(Node3D parent, Mesh mesh)
            {
                var mi = new MeshInstance3D { Mesh = mesh };
                parent.AddChild(mi);
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                    if (mesh.SurfaceGetMaterial(s) == _glow) _lit.Add((mi, s));
                return mi;
            }

            protected override void Animate(float dt)
            {
                if (Rig.IsDead)
                {
                    foreach (var (mesh, surface) in _lit) mesh.SetSurfaceOverrideMaterial(surface, Dark);
                    _body.Scale = new Vector3(1f, 0.58f, 1f);
                    return;
                }
                _beat += dt * 7f;
                float t = _beat + Rig.Phase;
                float strength = Math.Clamp(new Vector2(Rig.Velocity.X, Rig.Velocity.Z).Length(), 0f, 1f);
                for (int i = 0; i < 4; i++)
                {
                    float phase = i == 0 || i == 3 ? 0f : MathF.PI;
                    float swing = MathF.Sin(t + phase) * (i % 2 == 0 ? -14f : 14f) * strength;
                    _legs[i].Basis = new Basis(new Vector3(0f, 0f, 1f), Mathf.DegToRad(swing));
                }
                _body.Basis = Euler(Rig.IsStriking ? 12f : MathF.Sin(t * 0.5f) * 2f, 0f, MathF.Sin(t * 0.7f) * 2f);
            }

            private static void Sculpt()
            {
                if (_cabinet != null) return;
                _wood = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.045f, 0.022f), AlbedoTexture = Patina(913, 2), Roughness = 0.58f, Uv1Scale = Vector3.One * 2f };
                _brass = new StandardMaterial3D { AlbedoColor = new Color(0.43f, 0.28f, 0.10f), AlbedoTexture = Patina(913, 1), Metallic = 0.8f, Roughness = 0.62f, Uv1Scale = Vector3.One * 3f };
                _glow = DesertCreatureModels.Glow(new Color(1f, 0.62f, 0.22f), 0.9f);
                _lens = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 20, Rings = 10 };

                var mb = new MeshSculpt();
                mb.Box(_wood, new Vector3(0f, 0.83f, 0f), new Vector3(0.68f, 0.55f, 0.68f));
                // brass edges and the sunk panels of the old reception pigeonholes
                for (int side = -1; side <= 1; side += 2)
                {
                    mb.Box(_brass, new Vector3(side * 0.31f, 0.83f, 0.345f), new Vector3(0.035f, 0.59f, 0.025f));
                    mb.Box(_brass, new Vector3(0f, 0.83f + side * 0.25f, 0.35f), new Vector3(0.67f, 0.027f, 0.035f));
                    for (int row = 0; row < 3; row++)
                    {
                        var p = new Vector3(side * 0.15f, 0.68f + row * 0.14f, 0.35f);
                        mb.Box(_brass, p, new Vector3(0.22f, 0.105f, 0.025f));
                        mb.Box(_wood, p + new Vector3(0f, 0f, 0.018f), new Vector3(0.175f, 0.065f, 0.015f));
                        mb.Box(_brass, p + new Vector3(0f, -0.015f, 0.035f), new Vector3(0.055f, 0.012f, 0.035f));
                    }
                }
                // the reception bell on its back
                mb.Turn(_brass, new Vector3(0f, 1.08f, 0f), 32, new Vector2(0.29f, 0f), new Vector2(0.30f, 0.035f),
                    new Vector2(0.22f, 0.08f), new Vector2(0.19f, 0.20f), new Vector2(0.10f, 0.27f), new Vector2(0.015f, 0.29f));
                mb.Turn(_brass, new Vector3(0f, 1.37f, 0f), 20, new Vector2(0.018f, 0f), new Vector2(0.018f, 0.06f),
                    new Vector2(0.065f, 0.06f), new Vector2(0.065f, 0.08f), new Vector2(0f, 0.08f));
                mb.Ring(_brass, new Vector3(0f, 0.99f, 0.40f), 0.10f, 0.027f);
                mb.Box(_glow, new Vector3(0f, 0.89f, 0.405f), new Vector3(0.045f, 0.11f, 0.02f));
                _cabinet = mb.Build();

                for (int i = 0; i < 4; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1;
                    float z = i < 2 ? 0.24f : -0.24f;
                    var key = new MeshSculpt();
                    key.Ring(_brass, Vector3.Zero, 0.085f, 0.025f);
                    var elbow = new Vector3(side * 0.25f, -0.18f, z * 0.5f);
                    var foot = new Vector3(side * 0.31f, -0.55f, z);
                    key.Beam(_brass, Vector3.Zero, elbow, 0.055f, 0.055f);
                    key.Beam(_brass, elbow, foot, 0.052f, 0.052f);
                    for (int tooth = 0; tooth < 3; tooth++)
                        key.Box(_brass, foot + new Vector3(side * (0.03f + tooth * 0.045f), 0f, 0f), new Vector3(0.035f, 0.07f + tooth % 2 * 0.04f, 0.085f));
                    _keys[i] = key.Build();
                }
            }
        }

        // ------------------------------------------------------------------ procedural cloth, wood and brass wear
        private static ImageTexture Patina(int seed, int kind)
        {
            const int size = 128;
            var rng = new Random(seed);
            var coarse = new float[9, 9];
            for (int y = 0; y < 9; y++)
                for (int x = 0; x < 9; x++) coarse[x, y] = (float)rng.NextDouble();
            var pixels = new byte[size * size * 3];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // slow stains, a little grain, and the weave (0), the metal's brushing (1) or the wood's veins (2)
                    float fx = x * 8f / size, fy = y * 8f / size;
                    int ix = (int)fx, iy = (int)fy;
                    float tx = Smooth(fx - ix), ty = Smooth(fy - iy);
                    float stain = Mathf.Lerp(Mathf.Lerp(coarse[ix, iy], coarse[ix + 1, iy], tx), Mathf.Lerp(coarse[ix, iy + 1], coarse[ix + 1, iy + 1], tx), ty);
                    float grain = kind == 2 ? 0.08f * MathF.Sin(x * 0.7f + MathF.Sin(y * 0.12f))
                        : kind == 0 ? (x % 3 == 0 || y % 3 == 0 ? -0.16f : 0.04f) : 0.04f * MathF.Sin(y * 2.3f);
                    byte value = (byte)(255f * Math.Clamp(0.60f + stain * 0.24f + (float)rng.NextDouble() * 0.10f + grain, 0f, 1f));
                    int at = (y * size + x) * 3;
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = value;
                }
            using Image image = Image.CreateFromData(size, size, false, Image.Format.Rgb8, pixels);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }

        /// <summary>A mesh put together from quads, turned profiles, rings and beams, one surface per material.</summary>
        internal sealed class MeshSculpt
        {
            private sealed class Surface
            {
                public Material Material;
                public readonly List<Vector3> Verts = new(), Normals = new();
                public readonly List<Vector2> Uvs = new();
                public readonly List<int> Indices = new();
            }

            private readonly List<Surface> _surfaces = new();

            private Surface Of(Material material)
            {
                foreach (Surface s in _surfaces)
                    if (s.Material == material) return s;
                var added = new Surface { Material = material };
                _surfaces.Add(added);
                return added;
            }

            public void Quad(Material mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
                Vector2 ua = default, Vector2 ub = default, Vector2 uc = default, Vector2 ud = default)
            {
                Surface s = Of(mat);
                int start = s.Verts.Count;
                s.Verts.Add(a); s.Verts.Add(b); s.Verts.Add(c); s.Verts.Add(d);
                s.Normals.Add(na.Normalized()); s.Normals.Add(nb.Normalized()); s.Normals.Add(nc.Normalized()); s.Normals.Add(nd.Normalized());
                bool bare = ua == default && ub == default && uc == default && ud == default;
                s.Uvs.Add(bare ? new Vector2(a.X + a.Z, a.Y) : ua);
                s.Uvs.Add(bare ? new Vector2(b.X + b.Z, b.Y) : ub);
                s.Uvs.Add(bare ? new Vector2(c.X + c.Z, c.Y) : uc);
                s.Uvs.Add(bare ? new Vector2(d.X + d.Z, d.Y) : ud);
                Face(s, start, 0, 1, 2);
                Face(s, start, 0, 2, 3);
            }

            /// <summary>A flat quad facing the way <paramref name="outward"/> points.</summary>
            public void Quad(Material mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                Vector3 n = (c - a).Cross(d - b).Normalized();
                if (n.Dot(outward) < 0f) n = -n;
                Quad(mat, a, b, c, d, n, n, n, n);
            }

            /// <summary>Godot's front faces wind clockwise.</summary>
            private static void Face(Surface s, int start, int i, int j, int k)
            {
                Vector3 a = s.Verts[start + i], b = s.Verts[start + j], c = s.Verts[start + k];
                Vector3 normal = s.Normals[start + i] + s.Normals[start + j] + s.Normals[start + k];
                if ((b - a).Cross(c - a).Dot(normal) > 0f) (j, k) = (k, j);
                s.Indices.Add(start + i);
                s.Indices.Add(start + j);
                s.Indices.Add(start + k);
            }

            public void Box(Material mat, Vector3 centre, Vector3 size) => Box(mat, centre, size, Basis.Identity);

            private void Box(Material mat, Vector3 centre, Vector3 size, Basis basis)
            {
                Vector3 x = basis.X * (size.X * 0.5f), y = basis.Y * (size.Y * 0.5f), z = basis.Z * (size.Z * 0.5f);
                void Side(Vector3 n, Vector3 u, Vector3 v) => Quad(mat, centre + n - u - v, centre + n + u - v, centre + n + u + v, centre + n - u + v, n);
                Side(x, y, z); Side(-x, y, z);
                Side(y, x, z); Side(-y, x, z);
                Side(z, x, y); Side(-z, x, y);
            }

            /// <summary>A square rod between two points.</summary>
            public void Beam(Material mat, Vector3 from, Vector3 to, float width, float depth)
            {
                Vector3 along = to - from;
                float length = along.Length();
                if (length < 1e-4f) return;
                Vector3 y = along / length;
                Vector3 x = y.Cross(MathF.Abs(y.Z) < 0.95f ? new Vector3(0f, 0f, 1f) : Vector3.Right).Normalized();
                Box(mat, (from + to) * 0.5f, new Vector3(width, length, depth), new Basis(x, y, x.Cross(y)));
            }

            /// <summary>A turned profile (radius, height) round the vertical axis.</summary>
            public void Turn(Material mat, Vector3 origin, int sides, params Vector2[] profile)
            {
                for (int row = 0; row < profile.Length - 1; row++)
                    for (int i = 0; i < sides; i++)
                    {
                        float a = i * MathF.Tau / sides, b = (i + 1) * MathF.Tau / sides;
                        Vector2 p = profile[row], q = profile[row + 1];
                        Vector3 At(Vector2 v, float angle) => origin + new Vector3(MathF.Cos(angle) * v.X, v.Y, MathF.Sin(angle) * v.X);
                        Vector3 N(float angle) => new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (q.Y - p.Y) + Vector3.Up * (p.X - q.X);
                        Quad(mat, At(p, a), At(p, b), At(q, b), At(q, a), N(a), N(b), N(b), N(a),
                            new Vector2((float)i / sides, p.Y), new Vector2((i + 1f) / sides, p.Y),
                            new Vector2((i + 1f) / sides, q.Y), new Vector2((float)i / sides, q.Y));
                    }
            }

            /// <summary>A ring of wire in the XY plane.</summary>
            public void Ring(Material mat, Vector3 centre, float radius, float wire)
            {
                const int around = 24, section = 6;
                for (int i = 0; i < around; i++)
                    for (int j = 0; j < section; j++)
                    {
                        Vector3 At(int u, int v)
                        {
                            float a = u * MathF.Tau / around, b = v * MathF.Tau / section;
                            return centre + new Vector3(MathF.Cos(a) * (radius + wire * MathF.Cos(b)),
                                MathF.Sin(a) * (radius + wire * MathF.Cos(b)), wire * MathF.Sin(b));
                        }
                        Vector3 p = At(i, j), q = At(i + 1, j), r = At(i + 1, j + 1), s = At(i, j + 1);
                        float mid = (i + 0.5f) * MathF.Tau / around;
                        Quad(mat, p, q, r, s, (p + q + r + s) * 0.25f - centre - new Vector3(MathF.Cos(mid), MathF.Sin(mid), 0f) * radius);
                    }
            }

            public ArrayMesh Build()
            {
                var mesh = new ArrayMesh();
                foreach (Surface s in _surfaces)
                {
                    using var arrays = new Godot.Collections.Array();
                    arrays.Resize((int)Mesh.ArrayType.Max);
                    arrays[(int)Mesh.ArrayType.Vertex] = s.Verts.ToArray();
                    arrays[(int)Mesh.ArrayType.Normal] = s.Normals.ToArray();
                    arrays[(int)Mesh.ArrayType.TexUV] = s.Uvs.ToArray();
                    arrays[(int)Mesh.ArrayType.Index] = s.Indices.ToArray();
                    mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                    mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, s.Material);
                }
                return mesh;
            }
        }
    }
}
