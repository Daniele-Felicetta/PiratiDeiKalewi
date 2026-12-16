using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Combat;

namespace DesertPrototype
{
    /// <summary>The harpooner's line: a barbed iron flies straight from the hand with its rope paying out behind; a player it
    /// meets is struck and hauled in (the director's OnStrike), a wall stops it; then the rope is reeled back in.</summary>
    public partial class DesertHarpoon : Node3D
    {
        private const float Size = 0.1f, Reel = 0.45f, Held = Corsairs.HaulTime + 0.1f;

        private static StandardMaterial3D _iron, _hemp;
        private static BoxMesh _shaft, _barb;
        private static CylinderMesh _point, _line;

        private List<DesertTarget> _party;
        private EnemyRig _rig;
        private Vector3 _dir, _stoppedAt;
        private float _flown, _back = -1f, _trailTimer;
        private DesertTarget _hooked;
        private Node3D _tip;
        private MeshInstance3D _rope;

        /// <summary>A player struck; a wall met.</summary>
        public Action<DesertTarget> OnStrike;
        public Action<Vector3> OnWall;

        public static DesertHarpoon Launch(Node parent, List<DesertTarget> party, EnemyRig rig, Vector3 from, Vector3 dir)
        {
            var line = new DesertHarpoon { Name = "Harpoon", TopLevel = true, _party = party, _rig = rig, _dir = dir };
            parent.AddChild(line);
            line.Build();
            line._tip.GlobalPosition = from;
            line.Aim(dir);
            line.Stretch(from, from);
            return line;
        }

        private void Build()
        {
            _iron ??= new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.21f, 0.2f), Metallic = 0.8f, Roughness = 0.45f };
            _hemp ??= new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.5f, 0.32f), Roughness = 0.95f };
            _shaft ??= new BoxMesh { Size = new Vector3(0.035f, 0.035f, 0.75f) };
            _barb ??= new BoxMesh { Size = new Vector3(0.02f, 0.02f, 0.16f) };
            _point ??= new CylinderMesh { TopRadius = 0f, BottomRadius = 0.05f, Height = 0.2f, RadialSegments = 8 };
            _line ??= new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = 1f, RadialSegments = 5, CapTop = false, CapBottom = false };

            _tip = new Node3D { Name = "Tip" };
            AddChild(_tip);
            // the iron points along -Z, the way LookAt faces it
            _tip.AddChild(new MeshInstance3D { Mesh = _shaft, MaterialOverride = _iron, Position = new Vector3(0f, 0f, 0.3f) });
            _tip.AddChild(new MeshInstance3D { Mesh = _point, MaterialOverride = _iron, Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f), Position = new Vector3(0f, 0f, -0.15f) });
            foreach (float side in new[] { -1f, 1f })
                _tip.AddChild(new MeshInstance3D { Mesh = _barb, MaterialOverride = _iron, Position = new Vector3(side * 0.04f, 0f, -0.02f), Rotation = new Vector3(0f, side * 0.5f, 0f) });
            _rope = new MeshInstance3D { Mesh = _line, MaterialOverride = _hemp, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(_rope);
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;
            if (!IsInstanceValid(_rig) || _rig.IsDead)
            {
                QueueFree();
                return;
            }
            Vector3 hand = _rig.HandPoint;
            Vector3 tip = _tip.GlobalPosition;
            if (_back < 0f)
            {
                float step = Corsairs.HarpoonSpeed * dt;
                float wall = WallDistance(tip, step);
                float first = MathF.Min(wall, step);
                DesertTarget victim = null;
                foreach (DesertTarget t in _party)
                {
                    if (!t.IsStanding) continue;
                    float hit = DesertBolt.BodyHit(tip - t.Position(), _dir, t.Height(), Size);
                    if (hit >= 0f && hit < first) { first = hit; victim = t; }
                }
                tip += _dir * MathF.Max(0f, first);
                _flown += first;
                _trailTimer -= dt;
                if (_trailTimer <= 0f)
                {
                    _trailTimer = 0.045f;
                    ImpactFx.Of(this)?.FuseSparks(tip - _dir * 0.12f, 1, new Color(0.82f, 0.90f, 1f));
                }
                if (victim != null)
                {
                    _hooked = victim;
                    _back = 0f;
                    OnStrike?.Invoke(victim);
                }
                else if (wall <= step)
                {
                    _back = 0f;
                    OnWall?.Invoke(tip);
                }
                else if (_flown >= Corsairs.HarpoonRange) _back = 0f;
                _stoppedAt = tip;
            }
            else
            {
                _back += dt;
                if (_hooked != null && _back < Held) tip = _hooked.At(1.1f);   // taut while it hauls
                else
                {
                    if (_hooked != null)
                    {
                        _stoppedAt = tip;
                        _hooked = null;
                        _back = 0f;
                    }
                    float k = Math.Clamp(_back / Reel, 0f, 1f);
                    tip = _stoppedAt.Lerp(hand, k * k * (3f - 2f * k));
                    if (k >= 1f)
                    {
                        _rig.LineBack();
                        QueueFree();
                        return;
                    }
                }
                Vector3 back = tip - hand;
                if (back.LengthSquared() > 0.01f) Aim(back.Normalized());
            }
            _tip.GlobalPosition = tip;
            Stretch(hand, tip);
        }

        private void Aim(Vector3 dir) =>
            _tip.GlobalBasis = Basis.LookingAt(dir, MathF.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up);

        private void Stretch(Vector3 from, Vector3 to)
        {
            Vector3 along = to - from;
            float length = along.Length();
            _rope.Visible = length > 0.05f;
            if (!_rope.Visible) return;
            Vector3 y = along / length;
            Vector3 x = y.Cross(MathF.Abs(y.Y) < 0.95f ? Vector3.Up : Vector3.Right).Normalized();
            Vector3 mid = (from + to) * 0.5f;
            if (_hooked != null) mid += x * (MathF.Sin(_back * 85f) * 0.022f);
            _rope.GlobalTransform = new Transform3D(new Basis(x, y * length, x.Cross(y)), mid);
        }

        private float WallDistance(Vector3 from, float distance)
        {
            World3D world = GetWorld3D();
            if (world == null) return float.PositiveInfinity;
            using var query = PhysicsRayQueryParameters3D.Create(from, from + _dir * (distance + Size));
            var hit = world.DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0 || hit["collider"].AsGodotObject() is CharacterBody3D) return float.PositiveInfinity;
            return MathF.Max(0f, hit["position"].AsVector3().DistanceTo(from) - Size);
        }
    }

    /// <summary>The grenadier's bomb: a ball of black iron with a spitting fuse, thrown in an arc. It bounces and rolls a
    /// little where it lands and goes off when the fuse is done (the director's OnBurst); the spark blinks faster at the end.</summary>
    public partial class DesertBomb : Node3D
    {
        private const float Radius = 0.14f;

        private static StandardMaterial3D _iron, _spark, _dangerMat;
        private static SphereMesh _ball, _sparkMesh;
        private static CylinderMesh _fuseMesh;
        private static TorusMesh _dangerMesh;

        private Vector3 _vel;
        private float _gravity, _fuse, _sparkTimer;
        private bool _resting, _landed;
        private Node3D _body;
        private MeshInstance3D _sparkNode, _dangerRing;
        private OmniLight3D _light;

        public Action<Vector3> OnBurst, OnLand;

        public static DesertBomb Launch(Node parent, Vector3 from, Vector3 velocity, float gravity, float fuse)
        {
            var bomb = new DesertBomb
            {
                Name = "Bomb", TopLevel = true, _vel = velocity, _gravity = gravity, _fuse = fuse,
                PhysicsInterpolationMode = PhysicsInterpolationModeEnum.On
            };
            parent.AddChild(bomb);
            bomb.GlobalPosition = from;
            bomb.Build();
            bomb.ResetPhysicsInterpolation();
            return bomb;
        }

        private void Build()
        {
            _iron ??= new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.07f, 0.075f), Metallic = 0.6f, Roughness = 0.5f };
            _spark ??= new StandardMaterial3D
            {
                AlbedoColor = Colors.Black, EmissionEnabled = true, Emission = new Color(1f, 0.62f, 0.2f), EmissionEnergyMultiplier = 4f
            };
            _ball ??= new SphereMesh { Radius = Radius, Height = Radius * 2f, RadialSegments = 14, Rings = 7 };
            _sparkMesh ??= new SphereMesh { Radius = 0.035f, Height = 0.07f, RadialSegments = 6, Rings = 3 };
            _fuseMesh ??= new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.02f, Height = 0.09f, RadialSegments = 6 };
            _body = new Node3D();
            AddChild(_body);
            _body.AddChild(new MeshInstance3D { Mesh = _ball, MaterialOverride = _iron });
            _body.AddChild(new MeshInstance3D { Mesh = _fuseMesh, MaterialOverride = _iron, Position = new Vector3(0f, Radius + 0.03f, 0f) });
            _sparkNode = new MeshInstance3D { Mesh = _sparkMesh, MaterialOverride = _spark, Position = new Vector3(0f, Radius + 0.08f, 0f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _body.AddChild(_sparkNode);
            AddChild(_light = new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.18f), OmniRange = 2.5f, LightEnergy = 1.2f, Position = Vector3.Up * 0.3f });
            _dangerMesh ??= new TorusMesh { InnerRadius = 0.94f, OuterRadius = 1.0f };
            _dangerMat ??= new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.24f, 0.08f, 0.52f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.34f, 0.08f),
                EmissionEnergyMultiplier = 2.2f,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            };
            _dangerRing = new MeshInstance3D
            {
                Name = "DangerRing",
                Mesh = _dangerMesh,
                MaterialOverride = _dangerMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            AddChild(_dangerRing);
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;
            _fuse -= dt;
            if (_fuse <= 0f)
            {
                OnBurst?.Invoke(GlobalPosition + Vector3.Up * 0.2f);
                QueueFree();
                return;
            }
            // the spark spits, and blinks ever faster as the fuse runs out
            float blink = _fuse < 0.7f ? (MathF.Sin(_fuse * 60f) > 0f ? 1f : 0.2f) : 0.75f + 0.25f * GD.Randf();
            _sparkNode.Scale = Vector3.One * (0.7f + 0.8f * blink);
            _light.LightEnergy = 0.4f + 1.6f * blink;
            _sparkTimer -= dt;
            if (_sparkTimer <= 0f)
            {
                _sparkTimer = _fuse < 0.7f ? 0.035f : 0.06f;
                ImpactFx.Of(this)?.FuseSparks(_sparkNode.GlobalPosition, _fuse < 0.7f ? 3 : 1, new Color(1f, 0.56f, 0.14f));
            }
            if (_landed && _dangerRing != null)
            {
                _dangerRing.Visible = true;
                float r = Corsairs.BombRadius * (0.96f + 0.04f * blink);
                _dangerRing.Position = new Vector3(0f, -Radius + 0.04f, 0f);
                _dangerRing.Scale = new Vector3(r, 0.25f + 0.2f * blink, r);
            }
            if (_resting) return;

            _vel.Y -= _gravity * dt;
            Vector3 from = GlobalPosition, step = _vel * dt;
            using var query = PhysicsRayQueryParameters3D.Create(from, from + step + step.Normalized() * Radius);
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count > 0 && hit["collider"].AsGodotObject() is not CharacterBody3D)
            {
                Vector3 normal = hit["normal"].AsVector3();
                GlobalPosition = hit["position"].AsVector3() + normal * Radius;
                if (!_landed)
                {
                    _landed = true;
                    OnLand?.Invoke(GlobalPosition);
                }
                _vel = _vel.Bounce(normal) * 0.35f;
                if (normal.Y > 0.6f && _vel.Length() < 2.5f) _resting = true;
                return;
            }
            GlobalPosition = from + step;
            _body.Rotate(Vector3.Right, dt * 9f);
        }
    }
}
