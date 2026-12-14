using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// The jellyfish's effects, a lighter Unity JellyFx: motes sucked into the mouth while it gathers, a jet of slime from the
    /// mouth as it lunges, a spray where a blow lands, a burst of slime and a green cloud when it dies, and, near whoever
    /// looks, drops falling from its tips and spores rising from its bell. No flash lights (the organ light flares instead)
    /// and no contact splash, which belongs to the blow that lands. Every emitter is made the first time it is needed and
    /// shares its material and mesh with every other jellyfish.
    /// </summary>
    public partial class DesertJellyRig
    {
        private static readonly Color Slime = new(0.50f, 0.80f, 0.16f), Venom = new(0.72f, 1.00f, 0.32f), Lime = new(0.55f, 1.00f, 0.15f);
        private static QuadMesh s_drop, s_mote, s_mist;
        private static Gradient s_slimes, s_limes, s_fadeOut;
        private static Curve s_shrink, s_swell;

        private CpuParticles3D _jet, _spray, _splash, _cloud, _motes, _drips, _spores;
        private bool _motesOn, _dripsOn, _sporesOn;

        private static void MakeShared()
        {
            if (s_drop != null) return;
            StandardMaterial3D blob = SoftSprites.Material(Colors.White), glint = SoftSprites.Material(Colors.White, additive: true);
            s_drop = new QuadMesh { Size = new Vector2(0.07f, 0.07f), Material = blob };
            s_mote = new QuadMesh { Size = new Vector2(0.06f, 0.06f), Material = glint };
            s_mist = new QuadMesh { Size = new Vector2(0.9f, 0.9f), Material = blob };
            s_slimes = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { Slime, Venom } };
            s_limes = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { Lime, Venom } };
            s_fadeOut = new Gradient { Offsets = new[] { 0f, 0.7f, 1f }, Colors = new[] { Colors.White, Colors.White, new Color(1f, 1f, 1f, 0f) } };
            s_shrink = SoftSprites.Grow(1f, 0.25f);
            s_swell = SoftSprites.Grow(0.4f, 1f);
        }

        /// <summary>A particle system of this rig: in the world (left behind as it flies) or riding it.</summary>
        private CpuParticles3D Emitter(int amount, float life, QuadMesh mesh, bool burst, bool world)
        {
            var p = new CpuParticles3D
            {
                Amount = amount,
                Lifetime = life,
                LifetimeRandomness = 0.4f,
                OneShot = burst,
                Explosiveness = burst ? 1f : 0f,
                Emitting = false,
                LocalCoords = !world,
                TopLevel = world,
                Mesh = mesh,
                Direction = Vector3.Forward,
                ColorRamp = s_fadeOut,
                ScaleAmountCurve = s_shrink,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            // moved by hand every step: drawn where it is put, not between physics ticks
            if (world) p.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
            AddChild(p);
            return p;
        }

        private static void Fire(CpuParticles3D p, Vector3 at, Vector3 dir)
        {
            p.GlobalTransform = new Transform3D(Facing(dir), at);
            p.Restart();
        }

        /// <summary>A turn whose -Z looks along <paramref name="dir"/>.</summary>
        private static Basis Facing(Vector3 dir)
        {
            Vector3 z = dir.LengthSquared() > 1e-8f ? -dir.Normalized() : Vector3.Back;
            Vector3 x = (Mathf.Abs(z.Y) < 0.95f ? Vector3.Up : Vector3.Right).Cross(z).Normalized();
            return new Basis(x, z.Cross(x), z);
        }

        /// <summary>The lunge: a jet of slime out of the mouth.</summary>
        private void LungeFx(Vector3 mouth, Vector3 dir)
        {
            MakeShared();
            if (_jet == null)
            {
                _jet = Emitter(26, 0.6f, s_drop, true, true);
                _jet.Spread = 12f;
                _jet.InitialVelocityMin = 5f;
                _jet.InitialVelocityMax = 11f;
                _jet.Gravity = new Vector3(0f, -9.8f, 0f);
                _jet.ColorInitialRamp = s_slimes;
                _jet.ScaleAmountMin = 0.5f;
                _jet.ScaleAmountMax = 0.9f;
            }
            Fire(_jet, mouth, dir);
        }

        /// <summary>A blow: glowing drops knocked along the shot, from the side it lands on.</summary>
        private void HitFx(Vector3 at, Vector3 away)
        {
            MakeShared();
            if (_spray == null)
            {
                _spray = Emitter(12, 0.5f, s_drop, true, true);
                _spray.Spread = 40f;
                _spray.InitialVelocityMin = 1.5f;
                _spray.InitialVelocityMax = 4.5f;
                _spray.Gravity = new Vector3(0f, -9.8f, 0f);
                _spray.ColorInitialRamp = s_slimes;
                _spray.ScaleAmountMin = 0.4f;
                _spray.ScaleAmountMax = 0.7f;
            }
            Fire(_spray, at, away);
        }

        /// <summary>Death: slime bursting out all round, and a green cloud.</summary>
        private void DeathFx(Vector3 center)
        {
            MakeShared();
            if (_splash == null)
            {
                _splash = Emitter(40, 0.9f, s_drop, true, true);
                _splash.Spread = 180f;
                _splash.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere;
                _splash.EmissionSphereRadius = 0.25f;
                _splash.InitialVelocityMin = 2f;
                _splash.InitialVelocityMax = 7f;
                _splash.Gravity = new Vector3(0f, -9.8f, 0f);
                _splash.ColorInitialRamp = s_slimes;
                _splash.ScaleAmountMin = 0.5f;
                _splash.ScaleAmountMax = 1f;
                _cloud = Emitter(7, 1.8f, s_mist, true, true);
                _cloud.Spread = 180f;
                _cloud.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere;
                _cloud.EmissionSphereRadius = 0.4f;
                _cloud.InitialVelocityMin = 0.3f;
                _cloud.InitialVelocityMax = 1.6f;
                _cloud.Gravity = new Vector3(0f, 0.25f, 0f);
                _cloud.Color = new Color(0.38f, 0.60f, 0.14f, 0.5f);
                _cloud.ColorRamp = SoftSprites.Fade;
                _cloud.ScaleAmountCurve = s_swell;
            }
            Fire(_splash, center, Vector3.Up);
            Fire(_cloud, center, Vector3.Up);
        }

        /// <summary>While it gathers, glowing motes from all round crash into its mouth.</summary>
        private void Gathering(bool on)
        {
            if (on && _motes == null)
            {
                MakeShared();
                _motes = Emitter(18, 0.3f, s_mote, false, false);
                _motes.Position = _gPos[_mouth] - _up * 0.06f;
                _motes.LifetimeRandomness = 0f;
                _motes.EmissionShape = CpuParticles3D.EmissionShapeEnum.SphereSurface;
                _motes.EmissionSphereRadius = 0.85f;
                _motes.RadialAccelMin = -22f;   // towards the mouth, there by the end of their life
                _motes.RadialAccelMax = -16f;
                _motes.Gravity = Vector3.Zero;
                _motes.ColorInitialRamp = s_limes;
                _motes.ColorRamp = SoftSprites.Fade;
            }
            if (_motes == null || on == _motesOn) return;
            _motesOn = on;
            _motes.Emitting = on;
        }

        /// <summary>Drops from the tips and spores from the bell, only near whoever looks (Unity: 24 m).</summary>
        private void Ambient(Vector3 upW)
        {
            bool near = _viewDist <= 24f;
            bool drip = near && !(_dead && _deadT > 3f), spore = near && !_dead;
            if (drip && _strands.Length > 0)
            {
                if (_drips == null)
                {
                    MakeShared();
                    _drips = Emitter(5, 1.1f, s_drop, false, true);
                    _drips.Direction = Vector3.Down;
                    _drips.Spread = 8f;
                    _drips.InitialVelocityMin = 0.1f;
                    _drips.InitialVelocityMax = 0.2f;
                    _drips.Gravity = new Vector3(0f, -9.8f, 0f);
                    _drips.ColorInitialRamp = s_slimes;
                    _drips.ScaleAmountMin = 0.3f;
                    _drips.ScaleAmountMax = 0.4f;
                }
                JellyStrand r = _strands[(int)(Rand() * _strands.Length) % _strands.Length];
                if (r.Primed && r.Kind != StrandKind.Thread) _drips.GlobalPosition = r.P[r.Bones.Length];
            }
            Switch(_drips, drip, ref _dripsOn);
            if (spore)
            {
                if (_spores == null)
                {
                    MakeShared();
                    _spores = Emitter(10, 2.4f, s_mote, false, true);
                    _spores.Direction = Vector3.Up;
                    _spores.Spread = 30f;
                    _spores.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere;
                    _spores.EmissionSphereRadius = 0.55f;
                    _spores.InitialVelocityMin = 0.12f;
                    _spores.InitialVelocityMax = 0.4f;
                    _spores.Gravity = Vector3.Zero;
                    _spores.Color = new Color(Lime, 0.6f);
                    _spores.ColorRamp = SoftSprites.Fade;
                    _spores.ScaleAmountMin = 0.5f;
                    _spores.ScaleAmountMax = 0.7f;
                }
                _spores.GlobalPosition = BellCenter(upW);
            }
            Switch(_spores, spore, ref _sporesOn);
        }

        private static void Switch(CpuParticles3D p, bool on, ref bool state)
        {
            if (p == null || on == state) return;
            state = on;
            p.Emitting = on;
        }
    }
}
