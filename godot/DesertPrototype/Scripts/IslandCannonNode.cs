using System;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// Usable naval deck cannon mounted on the player's island-ship (Pirati dei Kalewi):
    /// press F to fire an aimed round shot or chain shot toward enemy sky-ships.
    /// </summary>
    public partial class IslandCannonNode : Node3D
    {
        public DesertShipBattle.ShotKind Ammo { get; set; } = DesertShipBattle.ShotKind.RoundShot;
        public Func<DesertSkyIslandSystem> GetSkyIslands { get; set; }
        public Action<string, Vector3, float, float> OnPlaySound { get; set; }
        public Action<string> OnNotice { get; set; }

        private float _cooldown = 0f;
        private MeshInstance3D _barrel;
        private readonly System.Collections.Generic.List<CannonShot> _shots = new();

        private sealed class CannonShot
        {
            public MeshInstance3D Mesh;
            public Vector3 Vel;
            public DesertShipBattle.ShotKind Kind;
            public float Life;
        }

        public override void _Ready()
        {
            var iron = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.18f), Metallic = 0.72f, Roughness = 0.45f };
            var wood = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.22f, 0.12f), Roughness = 0.85f };
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.85f, 0.52f, 1.25f) }, MaterialOverride = wood, Position = new Vector3(0f, 0.26f, 0f) });
            _barrel = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.18f, Height = 1.65f, RadialSegments = 10 },
                MaterialOverride = iron,
                Position = new Vector3(0f, 0.68f, -0.25f),
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f)
            };
            AddChild(_barrel);
        }

        public string Prompt()
            => _cooldown > 0f
                ? $"CANNONE IN RICARICA ({_cooldown:0.0} s)"
                : $"SPARA {(Ammo == DesertShipBattle.ShotKind.ChainShot ? "PALLA INCATENATA" : "PALLA DI CANNONE")}";

        public void ToggleAmmo()
        {
            Ammo = Ammo == DesertShipBattle.ShotKind.RoundShot ? DesertShipBattle.ShotKind.ChainShot : DesertShipBattle.ShotKind.RoundShot;
            OnNotice?.Invoke(Ammo == DesertShipBattle.ShotKind.ChainShot ? "Cannone: caricate palle incatenate (rallentano le navi)." : "Cannone: caricate palle piene (danno scafo).");
        }

        public bool TryFire(Vector3 aimDir)
        {
            if (_cooldown > 0f) return false;
            _cooldown = DesertShipBattle.CannonReload;
            Vector3 dir = aimDir.LengthSquared() > 1e-4f ? aimDir.Normalized() : -GlobalTransform.Basis.Z;
            Vector3 muzzle = GlobalPosition + Vector3.Up * 0.75f + dir * 1.15f;
            float speed = DesertShipBattle.SpeedOf(Ammo);
            var ball = new MeshInstance3D
            {
                Name = "CannonBall",
                TopLevel = true,
                GlobalPosition = muzzle,
                Mesh = new SphereMesh { Radius = Ammo == DesertShipBattle.ShotKind.ChainShot ? 0.24f : 0.18f, Height = 0.36f },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = Ammo == DesertShipBattle.ShotKind.ChainShot ? new Color(0.85f, 0.55f, 0.20f) : new Color(0.12f, 0.12f, 0.14f),
                    EmissionEnabled = true,
                    Emission = new Color(1f, 0.45f, 0.12f),
                    EmissionEnergyMultiplier = 1.2f
                }
            };
            AddChild(ball);
            _shots.Add(new CannonShot { Mesh = ball, Vel = dir * speed + Vector3.Up * 3.5f, Kind = Ammo, Life = 6.5f });
            ImpactFx.Of(this)?.Blast(muzzle, 2.2f, new Color(1f, 0.65f, 0.25f));
            OnPlaySound?.Invoke("blast", muzzle, 1.0f, 0.78f);
            return true;
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;
            if (_cooldown > 0f) _cooldown = MathF.Max(0f, _cooldown - dt);
            DesertSkyIslandSystem sky = GetSkyIslands?.Invoke();
            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                CannonShot s = _shots[i];
                s.Life -= dt;
                s.Vel.Y -= DesertShipBattle.CannonGravity * dt;
                s.Mesh.GlobalPosition += s.Vel * dt;
                bool hit = false;
                if (sky != null && IsInstanceValid(sky))
                {
                    foreach (var ship in sky.Ships)
                    {
                        if (!IsInstanceValid(ship)) continue;
                        if (ship.GlobalPosition.DistanceTo(s.Mesh.GlobalPosition) <= 22f)
                        {
                            float dmg = DesertShipBattle.HullDamageOf(s.Kind);
                            bool sunk = sky.HitShipHull(ship, dmg, s.Kind == DesertShipBattle.ShotKind.ChainShot);
                            ImpactFx.Of(this)?.Blast(s.Mesh.GlobalPosition, 6f, new Color(1f, 0.52f, 0.15f));
                            OnPlaySound?.Invoke("blast", s.Mesh.GlobalPosition, 1.0f, 0.85f);
                            if (sunk) OnNotice?.Invoke($"{ship.Plan.name} è stata affondata!");
                            else if (s.Kind == DesertShipBattle.ShotKind.ChainShot) OnNotice?.Invoke($"{ship.Plan.name}: alberatura danneggiata, rallenta!");
                            hit = true;
                            break;
                        }
                    }
                }
                if (hit || s.Life <= 0f)
                {
                    if (IsInstanceValid(s.Mesh)) s.Mesh.QueueFree();
                    _shots.RemoveAt(i);
                }
            }
        }
    }
}
