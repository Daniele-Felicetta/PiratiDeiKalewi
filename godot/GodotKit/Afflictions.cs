using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// What fire, blood, acid, shock and cold leave on a body: damage over time every half second, a slower or stopped
    /// step, a harder time under acid. No scene of its own: the body that carries it asks and acts.
    /// </summary>
    public sealed class Afflictions
    {
        private float _burnDps, _burnLeft, _bleedDps, _bleedLeft, _acidLeft, _stunLeft, _slow, _slowLeft, _chill, _freezeLeft, _tickLeft;
        private int _bleedStacks;

        public bool Burning => _burnLeft > 0f;
        public bool Bleeding => _bleedLeft > 0f;
        public bool Corroded => _acidLeft > 0f;
        public bool Frozen => _freezeLeft > 0f;
        /// <summary>Stunned or frozen: it neither walks nor strikes.</summary>
        public bool Held => _stunLeft > 0f || _freezeLeft > 0f;
        /// <summary>Already touched by frost (a second freezing blow bites deeper).</summary>
        public bool Cold => _chill > 0.1f || _freezeLeft > 0f;
        /// <summary>How fast it walks, 1 when nothing slows it.</summary>
        public float Pace => _slowLeft > 0f ? 1f - _slow : 1f;
        public bool Any => Burning || Bleeding || Corroded || _stunLeft > 0f || _slowLeft > 0f || _freezeLeft > 0f || _chill > 0f;

        public void Burn(float dps, float seconds)
        {
            _burnDps = MathF.Max(_burnDps, dps);
            _burnLeft = MathF.Max(_burnLeft, seconds);
        }

        /// <summary>Bleeding stacks up to three cuts.</summary>
        public void Bleed(float dps, float seconds)
        {
            _bleedStacks = Math.Min(3, _bleedStacks + 1);
            _bleedDps = dps;
            _bleedLeft = MathF.Max(_bleedLeft, seconds);
        }

        public void Corrode(float seconds) => _acidLeft = MathF.Max(_acidLeft, seconds);

        public void Stun(float seconds) => _stunLeft = MathF.Max(_stunLeft, seconds);

        public void Slow(float amount, float seconds)
        {
            _slow = MathF.Max(_slow, Math.Clamp(amount, 0f, 0.9f));
            _slowLeft = MathF.Max(_slowLeft, seconds);
        }

        /// <summary>Cold adds up and wears off; from 1 the body freezes solid for <paramref name="freeze"/> seconds.</summary>
        public void Chill(float amount, float slowFor, float freeze)
        {
            _chill = MathF.Min(1.5f, _chill + amount);
            Slow(0.45f, slowFor);
            if (_chill >= 1f && _freezeLeft <= 0f)
            {
                _freezeLeft = freeze;
                _chill = 0f;
            }
        }

        /// <summary>Time passes. Returns the damage that has come due: fire, blood and acid, every half second.</summary>
        public float Tick(float dt)
        {
            _burnLeft -= dt;
            _bleedLeft -= dt;
            _acidLeft -= dt;
            _stunLeft -= dt;
            _slowLeft -= dt;
            _freezeLeft -= dt;
            _chill = MathF.Max(0f, _chill - dt * 0.25f);
            if (_burnLeft <= 0f) _burnDps = 0f;
            if (_bleedLeft <= 0f) _bleedStacks = 0;
            if (_slowLeft <= 0f) _slow = 0f;

            _tickLeft -= dt;
            float dps = (Burning ? _burnDps : 0f) + (Bleeding ? _bleedDps * _bleedStacks : 0f) + (Corroded ? 4f : 0f);
            if (_tickLeft > 0f || dps <= 0f) return 0f;
            _tickLeft = 0.5f;
            return dps * 0.5f;
        }
    }

    /// <summary>The marks <see cref="Afflictions"/> leave to the eye: flames, drops of blood, green vapour, a coat of ice.</summary>
    public partial class AfflictionLook : Node3D
    {
        private Afflictions _state;
        private Node3D _body;
        private CpuParticles3D _fire, _drops, _vapour;
        private bool _iced;
        private static GradientTexture2D s_soft;
        private static StandardMaterial3D s_ice;

        /// <summary>Hangs the marks on <paramref name="carrier"/>, <paramref name="height"/> up; ice coats the meshes of <paramref name="body"/>.</summary>
        public static AfflictionLook Attach(Node3D carrier, Afflictions state, Node3D body, float height)
        {
            var look = new AfflictionLook { Name = "Afflictions", _state = state, _body = body, Position = new Vector3(0f, height, 0f) };
            carrier.AddChild(look);
            return look;
        }

        public override void _Process(double delta)
        {
            if (_state == null) return;
            Show(ref _fire, _state.Burning, new Color(1f, 0.52f, 0.12f, 0.95f), BaseMaterial3D.BlendModeEnum.Mix, 30, 0.5f, 0.3f, new Vector3(0f, 2.4f, 0f), 0.5f);
            if (_fire != null) _fire.EmissionSphereRadius = 0.46f;   // wider than a body, or the flames burn unseen inside it
            Show(ref _drops, _state.Bleeding, new Color(0.45f, 0.02f, 0.02f), BaseMaterial3D.BlendModeEnum.Mix, 8, 0.6f, 0.055f, new Vector3(0f, -7f, 0f), 0.1f);
            Show(ref _vapour, _state.Corroded, new Color(0.35f, 0.9f, 0.2f, 0.4f), BaseMaterial3D.BlendModeEnum.Mix, 12, 1.1f, 0.24f, new Vector3(0f, 0.5f, 0f), 0.15f);
            if (_iced == _state.Frozen) return;
            _iced = _state.Frozen;
            s_ice ??= new StandardMaterial3D
            {
                AlbedoColor = new Color(0.6f, 0.86f, 1f, 0.55f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.15f,
                EmissionEnabled = true,
                Emission = new Color(0.3f, 0.6f, 0.9f),
                EmissionEnergyMultiplier = 0.35f
            };
            Coat(_body, _iced ? s_ice : null);
        }

        private static void Coat(Node node, Material over)
        {
            if (node == null || !IsInstanceValid(node)) return;
            if (node is GeometryInstance3D g && node is not CpuParticles3D) g.MaterialOverlay = over;
            foreach (Node child in node.GetChildren()) Coat(child, over);
        }

        private void Show(ref CpuParticles3D p, bool on, Color color, BaseMaterial3D.BlendModeEnum blend, int amount, float life, float size, Vector3 gravity, float rise)
        {
            if (!on)
            {
                if (p != null) p.Emitting = false;
                return;
            }
            if (p == null) AddChild(p = Puffs(color, blend, amount, life, size, gravity, rise));
            p.Emitting = true;
        }

        /// <summary>A small soft cloud of particles that stay in the world as their carrier moves.</summary>
        public static CpuParticles3D Puffs(Color color, BaseMaterial3D.BlendModeEnum blend, int amount, float life, float size, Vector3 gravity, float rise)
        {
            s_soft ??= new GradientTexture2D
            {
                Width = 64,
                Height = 64,
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f),
                FillTo = new Vector2(1f, 0.5f),
                Gradient = new Gradient { Offsets = new[] { 0f, 0.45f, 1f }, Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0.6f), new Color(1f, 1f, 1f, 0f) } }
            };
            return new CpuParticles3D
            {
                Amount = amount,
                Lifetime = life,
                LocalCoords = false,
                Mesh = new QuadMesh { Size = new Vector2(size, size) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = color,
                    AlbedoTexture = s_soft,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = blend,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                    BillboardKeepScale = true,
                    VertexColorUseAsAlbedo = true,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled   // a mirrored camera would cull them
                },
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.32f,
                Direction = Vector3.Up,
                Spread = 35f,
                InitialVelocityMin = rise * 0.5f,
                InitialVelocityMax = rise,
                Gravity = gravity,
                ColorRamp = new Gradient { Offsets = new[] { 0f, 0.2f, 1f }, Colors = new[] { new Color(1f, 1f, 1f, 0f), Colors.White, new Color(1f, 1f, 1f, 0f) } },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
        }
    }
}
