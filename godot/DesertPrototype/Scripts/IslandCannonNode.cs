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
        private float _aimActiveTimer = 0f;
        private MeshInstance3D _barrel;
        private readonly MeshInstance3D[] _arcDots = new MeshInstance3D[14];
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

            var dotMesh = new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 6, Rings = 4 };
            var dotMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.82f, 0.36f, 0.85f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.72f, 0.24f),
                EmissionEnergyMultiplier = 1.4f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            };
            for (int i = 0; i < _arcDots.Length; i++)
            {
                _arcDots[i] = new MeshInstance3D
                {
                    Mesh = dotMesh,
                    MaterialOverride = dotMat,
                    TopLevel = true,
                    Visible = false,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                AddChild(_arcDots[i]);
            }
        }

        /// <summary>Rotates the barrel toward the player's aim direction and shows a ballistic arc preview.</summary>
        public void PreviewAim(Vector3 aimDir)
        {
            _aimActiveTimer = 0.18f;
            Vector3 dir = aimDir.LengthSquared() > 1e-4f ? aimDir.Normalized() : -GlobalTransform.Basis.Z;
            if (_barrel != null && IsInstanceValid(_barrel))
            {
                Vector3 localDir = GlobalTransform.Basis.Inverse() * dir;
                float yaw = Mathf.Atan2(-localDir.X, -localDir.Z);
                float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(localDir.Y, -0.85f, 0.85f)), -0.75f, 0.65f);
                _barrel.Rotation = new Vector3(Mathf.Pi * 0.5f + pitch, yaw, 0f);
            }
            Vector3 muzzle = GlobalPosition + Vector3.Up * 0.75f + dir * 1.15f;
            Vector3 vel = dir * DesertShipBattle.SpeedOf(Ammo) + Vector3.Up * 3.5f;
            for (int i = 0; i < _arcDots.Length; i++)
            {
                float t = (i + 1) * 0.28f;
                Vector3 pt = muzzle + vel * t + Vector3.Down * (0.5f * DesertShipBattle.CannonGravity * t * t);
                _arcDots[i].GlobalPosition = pt;
                _arcDots[i].Visible = true;
            }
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
            if (_aimActiveTimer > 0f)
            {
                _aimActiveTimer -= dt;
                if (_aimActiveTimer <= 0f)
                    for (int i = 0; i < _arcDots.Length; i++)
                        if (_arcDots[i] != null && IsInstanceValid(_arcDots[i])) _arcDots[i].Visible = false;
            }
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
                        if (!IsInstanceValid(ship) || ship.Sinking) continue;
                        Vector3 shipCenter = ship.GlobalPosition + Vector3.Up * (DesertSkyShips.GunDeck * 0.45f);
                        if (shipCenter.DistanceTo(s.Mesh.GlobalPosition) <= 24f * ship.HullScale)
                        {
                            float dmg = DesertShipBattle.HullDamageOf(s.Kind);
                            bool sunk = sky.HitShipHull(ship, dmg, s.Kind == DesertShipBattle.ShotKind.ChainShot);
                            ImpactFx.Of(this)?.Blast(s.Mesh.GlobalPosition, 6f, new Color(1f, 0.52f, 0.15f));
                            OnPlaySound?.Invoke("blast", s.Mesh.GlobalPosition, 1.0f, 0.85f);
                            int pct = Mathf.Clamp(Mathf.RoundToInt(100f * ship.HullHealth / MathF.Max(1f, ship.MaxHullHealth)), 0, 100);
                            if (sunk) OnNotice?.Invoke($"{ship.Plan.name} è stata affondata!");
                            else if (s.Kind == DesertShipBattle.ShotKind.ChainShot) OnNotice?.Invoke($"{ship.Plan.name}: alberatura colpita, rallenta! (scafo {pct}%)");
                            else OnNotice?.Invoke($"{ship.Plan.name} colpita! (scafo {pct}%)");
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
