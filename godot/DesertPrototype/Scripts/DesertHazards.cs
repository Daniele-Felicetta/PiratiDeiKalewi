using System;
using System.Collections.Generic;
using Godot;

namespace DesertPrototype
{
    /// <summary>A caster's or marksman's bolt: flies straight, slow enough to step aside from, and bursts on the first
    /// wall or player (Unity MagicBolt).</summary>
    public partial class DesertBolt : Node3D
    {
        private const float Radius = 0.17f, BodyRadius = 0.38f, TrailLength = 1.5f, BurstTime = 0.16f;

        private static SphereMesh _ball;
        private static CylinderMesh _tail;
        private static StandardMaterial3D _blueCore, _blueGlow, _amberCore, _amberGlow;

        private List<DesertTarget> _party;
        private Vector3 _dir;
        private Vector3 _from;
        private float _speed, _life, _damage, _flown, _burst = -1f;
        private MeshInstance3D _core, _halo, _trail;
        private OmniLight3D _light;

        /// <summary>Called where it hits (a player or a wall).</summary>
        public Action<Vector3> OnImpact;

        /// <summary>Blue for a caster's magic; amber, faster and short-lived for a marksman's.</summary>
        public static DesertBolt Launch(Node parent, List<DesertTarget> party, Vector3 origin, Vector3 aim, float damage, bool amber)
        {
            Vector3 dir = aim - origin;
            var bolt = new DesertBolt
            {
                Name = "Bolt",
                _party = party,
                _dir = dir.LengthSquared() > 0.001f ? dir.Normalized() : Vector3.Forward,
                _from = origin,
                _damage = damage,
                _speed = amber ? 14f : 9.5f,
                _life = amber ? 1.6f : 5f,
                // it flies on the physics step: drawn between its last two steps, it does not skip at a high frame rate
                PhysicsInterpolationMode = PhysicsInterpolationModeEnum.On
            };
            parent.AddChild(bolt);
            bolt.GlobalPosition = origin;
            bolt.LookAt(origin + bolt._dir, Mathf.Abs(bolt._dir.Y) > 0.98f ? Vector3.Right : Vector3.Up);
            bolt.Build(amber);
            bolt.ResetPhysicsInterpolation();
            return bolt;
        }

        private static StandardMaterial3D Core(Color emission) => new()
        {
            AlbedoColor = Colors.Black,
            EmissionEnabled = true,
            Emission = emission,
            EmissionEnergyMultiplier = 3f
        };

        private static StandardMaterial3D Glow(Color color, float alpha) => new()
        {
            AlbedoColor = new Color(color, alpha),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add
        };

        private void Build(bool amber)
        {
            _ball ??= new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 };
            _tail ??= new CylinderMesh { TopRadius = 0f, BottomRadius = 0.07f, Height = 1f, RadialSegments = 8, CapBottom = false };
            _blueCore ??= Core(new Color(0.55f, 0.88f, 1f));
            _blueGlow ??= Glow(new Color(0.2f, 0.65f, 1f), 0.4f);
            _amberCore ??= Core(new Color(1f, 0.57f, 0.17f));
            _amberGlow ??= Glow(new Color(1f, 0.42f, 0.08f), 0.35f);

            StandardMaterial3D core = amber ? _amberCore : _blueCore, glow = amber ? _amberGlow : _blueGlow;
            AddChild(_core = new MeshInstance3D { Mesh = _ball, MaterialOverride = core, Scale = new Vector3(0.07f, 0.07f, amber ? 0.46f : 0.35f) });
            AddChild(_halo = new MeshInstance3D { Mesh = _ball, MaterialOverride = glow, Scale = Vector3.One * 0.28f });
            // the tail's point (the cylinder's top) trails behind
            AddChild(_trail = new MeshInstance3D { Mesh = _tail, MaterialOverride = glow, Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f), Visible = false });
            AddChild(_light = new OmniLight3D
            {
                LightColor = amber ? new Color(1f, 0.57f, 0.17f) : new Color(0.48f, 0.82f, 1f),
                LightEnergy = 1.6f,
                OmniRange = 3f
            });
            foreach (Node child in GetChildren())
                if (child is MeshInstance3D mesh) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;
            if (_burst >= 0f)
            {
                _burst += dt;
                float k = _burst / BurstTime;
                _halo.Scale = Vector3.One * (0.28f + 0.9f * k);
                _light.LightEnergy = 2.6f * MathF.Max(0f, 1f - k);
                if (k >= 1f) QueueFree();
                return;
            }

            Vector3 from = GlobalPosition;
            float distance = _speed * dt;
            float wall = WallDistance(from, distance);
            float first = MathF.Min(wall, distance);
            DesertTarget victim = null;
            foreach (DesertTarget t in _party)
            {
                if (!t.IsStanding) continue;
                float hit = BodyHit(from - t.Position(), _dir, t.Height());
                if (hit >= 0f && hit < first) { first = hit; victim = t; }
            }
            if (victim != null || wall <= distance)
            {
                GlobalPosition = from + _dir * MathF.Max(0f, first);
                victim?.Hurt?.Invoke(_damage, _from, "Magia");
                Burst();
                return;
            }

            GlobalPosition = from + _dir * distance;
            _flown += distance;
            float tail = MathF.Min(TrailLength, _flown);
            _trail.Visible = true;
            _trail.Position = new Vector3(0f, 0f, tail * 0.5f);
            _trail.Scale = new Vector3(1f, tail, 1f);
            if ((_life -= dt) <= 0f) QueueFree();
        }

        private void Burst()
        {
            _burst = 0f;
            _core.Visible = _trail.Visible = false;
            OnImpact?.Invoke(GlobalPosition);
        }

        /// <summary>The first still thing (ground, wall) on the way; bodies that move are the players' business.</summary>
        private float WallDistance(Vector3 from, float distance)
        {
            World3D world = GetWorld3D();
            if (world == null) return float.PositiveInfinity;
            using var query = PhysicsRayQueryParameters3D.Create(from, from + _dir * (distance + Radius));
            Godot.Collections.Array<Rid> skip = null;
            for (int i = 0; i < 4; i++)
            {
                var hit = world.DirectSpaceState.IntersectRay(query);
                if (hit.Count == 0) break;
                if (hit["collider"].AsGodotObject() is StaticBody3D)
                    return MathF.Max(0f, hit["position"].AsVector3().DistanceTo(from) - Radius);
                (skip ??= new Godot.Collections.Array<Rid>()).Add(hit["rid"].AsRid());
                query.Exclude = skip;
            }
            return float.PositiveInfinity;
        }

        /// <summary>How far along a ray (origin relative to the feet) a standing capsule widened by the bolt is met.</summary>
        private static float BodyHit(Vector3 o, Vector3 dir, float height) => BodyHit(o, dir, height, Radius);

        /// <summary>The same for a projectile of any <paramref name="size"/> (its radius).</summary>
        internal static float BodyHit(Vector3 o, Vector3 dir, float height, float size)
        {
            float radius = BodyRadius + size;
            float low = BodyRadius, high = MathF.Max(low, height - BodyRadius);
            float result = MathF.Min(SphereHit(o - new Vector3(0f, low, 0f), dir, radius), SphereHit(o - new Vector3(0f, high, 0f), dir, radius));
            float a = dir.X * dir.X + dir.Z * dir.Z;
            float b = o.X * dir.X + o.Z * dir.Z;
            float c = o.X * o.X + o.Z * o.Z - radius * radius;
            if (c <= 0f && o.Y >= low && o.Y <= high) return 0f;
            float disc = b * b - a * c;
            if (a > 1e-6f && disc >= 0f)
            {
                float hit = (-b - MathF.Sqrt(disc)) / a;
                float y = o.Y + dir.Y * hit;
                if (hit >= 0f && y >= low && y <= high) result = MathF.Min(result, hit);
            }
            return result;
        }

        private static float SphereHit(Vector3 offset, Vector3 dir, float radius)
        {
            float c = offset.LengthSquared() - radius * radius;
            if (c <= 0f) return 0f;
            float b = offset.Dot(dir), disc = b * b - c;
            if (disc < 0f) return float.PositiveInfinity;
            float hit = -b - MathF.Sqrt(disc);
            return hit >= 0f ? hit : float.PositiveInfinity;
        }
    }

    /// <summary>What an Appestato leaves behind: a green cloud that burns whoever stands in it, creatures too
    /// (Unity ToxicCloud).</summary>
    public partial class DesertToxicCloud : Node3D
    {
        public const float Radius = 3f, Seconds = 6.5f;

        private static SphereMesh _puff;
        private static StandardMaterial3D _puffMat;
        private static Gradient _fade;

        /// <summary>Called twice a second with the cloud's centre.</summary>
        public Action<Vector3> OnTick;

        private float _age, _tick = 0.3f;
        private OmniLight3D _light;
        private CpuParticles3D _puffs;

        public static DesertToxicCloud Spawn(Node parent, Vector3 at)
        {
            var cloud = new DesertToxicCloud { Name = "ToxicCloud" };
            parent.AddChild(cloud);
            cloud.GlobalPosition = at + Vector3.Up * 0.1f;
            cloud.Build();
            return cloud;
        }

        private void Build()
        {
            _puff ??= new SphereMesh { Radius = 0.45f, Height = 0.9f, RadialSegments = 10, Rings = 5 };
            _puffMat ??= new StandardMaterial3D
            {
                AlbedoColor = new Color(0.36f, 0.62f, 0.14f, 0.30f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                VertexColorUseAsAlbedo = true
            };
            _fade ??= new Gradient { Offsets = new[] { 0f, 0.25f, 1f }, Colors = new[] { new Color(1f, 1f, 1f, 0f), Colors.White, new Color(1f, 1f, 1f, 0f) } };
            AddChild(_puffs = new CpuParticles3D
            {
                Name = "Puffs",
                Mesh = _puff,
                MaterialOverride = _puffMat,
                Amount = 36,
                Lifetime = 1.7f,
                LocalCoords = false,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(Radius * 0.65f, 0.35f, Radius * 0.65f),
                Position = new Vector3(0f, 0.45f, 0f),
                Direction = Vector3.Up,
                Spread = 40f,
                InitialVelocityMin = 0.1f,
                InitialVelocityMax = 0.35f,
                Gravity = Vector3.Zero,
                ScaleAmountMin = 0.7f,
                ScaleAmountMax = 1.5f,
                ColorRamp = _fade,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Emitting = true
            });
            AddChild(_light = new OmniLight3D { LightColor = new Color(0.45f, 1f, 0.22f), LightEnergy = 1.6f, OmniRange = 6.5f });
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;
            _age += dt;
            float k = Math.Clamp(_age / Seconds, 0f, 1f);
            if (k > 0.85f) _puffs.Emitting = false;
            _light.LightEnergy = 1.6f * (1f - k) * (0.85f + 0.15f * MathF.Sin(_age * 7f));
            if (_age < Seconds && (_tick -= dt) <= 0f)
            {
                _tick = 0.5f;
                OnTick?.Invoke(GlobalPosition);
            }
            if (_age >= Seconds + 1.7f) QueueFree();   // the last puffs fade out
        }
    }
}
