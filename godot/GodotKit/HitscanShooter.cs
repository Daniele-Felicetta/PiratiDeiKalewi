using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public enum HitscanFireMode
    {
        Auto = 0,
        Semi = 1,
        Burst = 2,
        Pump = 3,
        Bolt = 4,
        Double = 5,
        Lever = 6
    }

    public sealed class HitscanProfile
    {
        public float Damage { get; set; } = 34f;
        public float HeadMultiplier { get; set; } = 2f;
        public float RangeNear { get; set; } = 15f;
        public float RangeFar { get; set; } = 120f;
        public float FarMultiplier { get; set; } = 0.6f;
        public int Pellets { get; set; } = 1;
        public float ConeDeg { get; set; } = 0f;
        public int PierceCount { get; set; } = 0;
        public float PierceMultiplier { get; set; } = 0.65f;
        public float FireInterval { get; set; } = 0.16f;
        public HitscanFireMode FireMode { get; set; } = HitscanFireMode.Auto;
        public int BurstCount { get; set; } = 3;
        public float BurstGap { get; set; } = 0.12f;
        public float CycleDuration { get; set; } = 0f;
        public int MagSize { get; set; } = 12;
        public float ReloadDuration { get; set; } = 1.1f;
        public float HipSpreadDeg { get; set; } = 1.8f;
        public float AdsSpreadDeg { get; set; } = 0.4f;
        public float BloomPerShot { get; set; } = 0.35f;
        public float BloomMax { get; set; } = 3.0f;
        public float BloomRecover { get; set; } = 6.0f;
        public Color TracerColor { get; set; } = new Color(1f, 0.90f, 0.55f);
        public float TracerWidth { get; set; } = 0.014f;
        public int TracerPellets { get; set; } = 2;
        public bool IsBeam { get; set; } = false;
        public string CasingKind { get; set; } = "rifle";
        public bool Suppressed { get; set; } = false;
    }

    public readonly struct HitscanShotResult
    {
        public readonly Vector3 HitPosition;
        public readonly Vector3 HitNormal;
        public readonly float DamageDealt;
        public readonly bool HitEnemy;
        public readonly bool IsHeadshot;
        public readonly bool IsKill;
        public readonly Node Collider;

        public HitscanShotResult(
            Vector3 hitPosition, Vector3 hitNormal, float damageDealt,
            bool hitEnemy, bool isHeadshot, bool isKill, Node collider)
        {
            HitPosition = hitPosition;
            HitNormal = hitNormal;
            DamageDealt = damageDealt;
            HitEnemy = hitEnemy;
            IsHeadshot = isHeadshot;
            IsKill = isKill;
            Collider = collider;
        }
    }

    /// <summary>
    /// Reusable seat-scoped hitscan weapon controller with pellet/cone dispersion,
    /// distance falloff, multi-target piercing, headshot detection, bullet tracers,
    /// shell casing ejection, impact bursts, and magazine/reload state.
    /// </summary>
    public partial class HitscanShooter : Node3D
    {
        [Export] public float Damage { get; set; } = 34f;
        [Export] public float Range { get; set; } = 120f;
        [Export] public float FireInterval { get; set; } = 0.16f;
        [Export] public int MagSize { get; set; } = 12;
        [Export] public float ReloadDuration { get; set; } = 1.1f;

        /// <summary>Seat-scoped input source; when null, falls back to KeyboardMouseSeatInputSource(0).</summary>
        public ISeatInputSource InputSource { get; set; }
        /// <summary>The id written on what this shooter hits (see EnemyRig.LastHitBy).</summary>
        public int Attacker { get; set; } = -1;
        /// <summary>Set true when a higher-level combat controller (e.g. DesertCombatController) drives WeaponState directly.</summary>
        public bool ExternalControlled { get; set; } = false;
        public HitscanProfile ActiveProfile { get; private set; } = new HitscanProfile();
        public float CurrentBloomDeg { get; private set; } = 0f;
        public bool IsAiming { get; private set; } = false;

        public int AmmoInMag { get; private set; }
        public bool IsReloading => _reloadTimer > 0f;
        public float ReloadProgress => IsReloading ? 1f - (_reloadTimer / Mathf.Max(0.01f, ReloadDuration)) : 1f;

        public Func<Camera3D> GetCamera { get; set; }
        public Action OnShotFired { get; set; }
        public Action<Vector3> OnHitEnemy { get; set; }
        public Action<HitscanShotResult> OnHitDetailed { get; set; }
        public Action OnDryFire { get; set; }

        private float _fireCooldown = 0f;
        private float _reloadTimer = 0f;
        private int _burstRemaining = 0;
        private float _burstTimer = 0f;
        private readonly Random _rng = new(707);
        private ISeatInputSource _fallbackInput;
        private StandardMaterial3D _tracerMat;
        private StandardMaterial3D _impactBloodMat;
        private StandardMaterial3D _impactDustMat;
        private StandardMaterial3D _brassMat;
        private StandardMaterial3D _shellMat;

        public override void _Ready()
        {
            AmmoInMag = MagSize;
            _tracerMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.90f, 0.55f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.85f, 0.45f),
                EmissionEnergyMultiplier = 2.0f,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };
            _impactBloodMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.85f, 0.12f, 0.10f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };
            _impactDustMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.88f, 0.78f, 0.58f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };
            _brassMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.86f, 0.68f, 0.24f),
                Metallic = 0.88f,
                Roughness = 0.28f
            };
            _shellMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.75f, 0.16f, 0.12f),
                Roughness = 0.45f
            };
        }

        public void ApplyProfile(HitscanProfile profile)
        {
            if (profile == null) return;
            ActiveProfile = profile;
            Damage = profile.Damage;
            Range = profile.RangeFar;
            FireInterval = profile.FireInterval;
            MagSize = profile.MagSize;
            ReloadDuration = profile.ReloadDuration;
            AmmoInMag = Math.Clamp(AmmoInMag, 0, MagSize);
        }

        public void TriggerReload()
        {
            if (IsReloading || AmmoInMag == MagSize) return;
            _reloadTimer = ReloadDuration;
        }

        public override void _Process(double delta)
        {
            if (ExternalControlled) return;

            float dt = (float)delta;
            if (_fireCooldown > 0f) _fireCooldown -= dt;
            CurrentBloomDeg = Mathf.MoveToward(CurrentBloomDeg, 0f, ActiveProfile.BloomRecover * dt);

            if (_reloadTimer > 0f)
            {
                _reloadTimer -= dt;
                if (_reloadTimer <= 0f)
                    AmmoInMag = MagSize;
                return;
            }

            ISeatInputSource src = InputSource ?? (_fallbackInput ??= new KeyboardMouseSeatInputSource(0));
            SeatInputState inp = src.Sample(dt);
            IsAiming = inp.AimHeld;

            if (inp.ReloadPressed)
            {
                TriggerReload();
                return;
            }

            if (_burstRemaining > 0)
            {
                _burstTimer -= dt;
                if (_burstTimer <= 0f && AmmoInMag > 0)
                {
                    Fire();
                    _burstRemaining--;
                    _burstTimer = ActiveProfile.BurstGap;
                }
                else if (AmmoInMag <= 0)
                {
                    _burstRemaining = 0;
                }
                return;
            }

            bool wantsFire = ActiveProfile.FireMode == HitscanFireMode.Auto ? inp.FireHeld : inp.FirePressed;
            if (wantsFire && _fireCooldown <= 0f)
            {
                if (AmmoInMag <= 0)
                {
                    OnDryFire?.Invoke();
                    TriggerReload();
                    return;
                }
                Fire();
                if (ActiveProfile.FireMode == HitscanFireMode.Burst && ActiveProfile.BurstCount > 1)
                {
                    _burstRemaining = ActiveProfile.BurstCount - 1;
                    _burstTimer = ActiveProfile.BurstGap;
                }
            }
        }

        private void Fire()
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null) return;

            AmmoInMag--;
            _fireCooldown = MathF.Max(0.02f, FireInterval + ActiveProfile.CycleDuration);
            OnShotFired?.Invoke();

            float spreadDeg = (IsAiming ? ActiveProfile.AdsSpreadDeg : ActiveProfile.HipSpreadDeg) + CurrentBloomDeg;
            CurrentBloomDeg = MathF.Min(ActiveProfile.BloomMax, CurrentBloomDeg + ActiveProfile.BloomPerShot);

            Vector3 from = cam.GlobalPosition;
            Vector3 fwd = -cam.GlobalTransform.Basis.Z;
            Vector3 right = cam.GlobalTransform.Basis.X;
            Vector3 up = cam.GlobalTransform.Basis.Y;
            Vector3 muzzle = from + right * 0.18f - up * 0.14f + fwd * 0.65f;

            ExecuteVolley(
                from, fwd, muzzle, right, up,
                Math.Max(1, ActiveProfile.Pellets),
                spreadDeg,
                ActiveProfile.ConeDeg,
                Range,
                Damage,
                ActiveProfile.HeadMultiplier,
                ActiveProfile.RangeNear,
                ActiveProfile.RangeFar,
                ActiveProfile.FarMultiplier,
                ActiveProfile.PierceCount,
                ActiveProfile.PierceMultiplier,
                ActiveProfile.TracerColor,
                ActiveProfile.TracerWidth,
                ActiveProfile.TracerPellets,
                ActiveProfile.IsBeam,
                ActiveProfile.CasingKind);
        }

        /// <summary>
        /// Authoritative volley raycaster callable by both standalone HitscanShooter and DesertCombatController.
        /// Returns total enemy hits confirmed across all pellets.
        /// </summary>
        public int ExecuteVolley(
            Vector3 rayOrigin,
            Vector3 aimForward,
            Vector3 muzzleWorld,
            Vector3 camRight,
            Vector3 camUp,
            int pellets,
            float spreadDeg,
            float pelletConeDeg,
            float maxRange,
            float baseDamage,
            float headMult,
            float rangeNear,
            float rangeFar,
            float farMult,
            int pierceCount,
            float pierceMult,
            Color tracerColor,
            float tracerWidth,
            int tracerPellets,
            bool isBeam,
            string casingKind,
            Rid? excludeRid = null,
            Func<EnemyRig, float, bool, float> damageOverride = null,
            Func<SniperRig, float, bool, float> sniperOverride = null,
            Action<Node3D, float> afterHit = null,
            Action<Vector3> pelletEnd = null)
        {
            var space = GetWorld3D().DirectSpaceState;
            int enemyHits = 0;

            Vector3 mainDir = ApplyCone(aimForward, spreadDeg);

            for (int p = 0; p < pellets; p++)
            {
                Vector3 dir = pellets > 1
                    ? ApplyCone(mainDir, pelletConeDeg * (p == 0 && pellets > 4 ? 0.2f : 1f))
                    : mainDir;

                float mult = 1f;
                int pierced = 0;
                Vector3 segStart = rayOrigin;
                float remaining = maxRange;
                Vector3 endPos = rayOrigin + dir * maxRange;
                var excluded = new Godot.Collections.Array<Rid>();
                if (excludeRid.HasValue) excluded.Add(excludeRid.Value);

                while (remaining > 0.2f)
                {
                    Vector3 segEnd = segStart + dir * remaining;
                    using var query = PhysicsRayQueryParameters3D.Create(segStart, segEnd);
                    if (excluded.Count > 0) query.Exclude = excluded;
                    var hit = space.IntersectRay(query);

                    if (hit.Count == 0 || !hit.TryGetValue("position", out Variant posVar))
                        break;

                    Vector3 hitPos = posVar.AsVector3();
                    Vector3 hitNrm = hit.TryGetValue("normal", out Variant nrmVar) ? nrmVar.AsVector3() : Vector3.Up;
                    endPos = hitPos;

                    float totalDist = rayOrigin.DistanceTo(hitPos);
                    float fall = totalDist <= rangeNear
                        ? 1f
                        : Mathf.Lerp(1f, farMult, Math.Clamp((totalDist - rangeNear) / MathF.Max(0.1f, rangeFar - rangeNear), 0f, 1f));

                    GodotObject colObj = hit.TryGetValue("collider", out Variant colVar) ? colVar.AsGodotObject() : null;

                    if (colObj is EnemyRig enemy)
                    {
                        bool isHead = enemy.RayCrossesHead(hitPos, dir);
                        float rawDmg = baseDamage * fall * mult * (isHead ? headMult : 1f);
                        enemy.LastHitBy = Attacker;
                        float dmg = damageOverride != null ? damageOverride(enemy, rawDmg, isHead) : rawDmg;
                        bool wasDead = enemy.IsDead;
                        enemy.TakeDamage(dmg, isHead, hitPos, dir);
                        bool killed = !wasDead && enemy.IsDead;
                        afterHit?.Invoke(enemy, dmg);

                        enemyHits++;
                        OnHitEnemy?.Invoke(hitPos);
                        OnHitDetailed?.Invoke(new HitscanShotResult(hitPos, hitNrm, dmg, true, isHead, killed, enemy));
                        SpawnImpactBurst(hitPos, true);

                        if (pierced < pierceCount)
                        {
                            pierced++;
                            mult *= pierceMult;
                            excluded.Add(enemy.GetRid());
                            remaining = MathF.Max(0f, remaining - segStart.DistanceTo(hitPos) - 0.05f);
                            segStart = hitPos + dir * 0.05f;
                            continue;
                        }
                        break;
                    }
                    else if (colObj is SniperRig sniper)
                    {
                        bool isHead = sniper.RayCrossesHead(hitPos, dir);
                        float dmg = baseDamage * fall * mult * (isHead ? headMult : 1f);
                        bool wasDead = sniper.IsDead;
                        sniper.LastHitBy = Attacker;
                        if (sniperOverride != null) dmg = sniperOverride(sniper, dmg, isHead);
                        sniper.TakeDamage(dmg, isHead);
                        bool killed = !wasDead && sniper.IsDead;
                        afterHit?.Invoke(sniper, dmg);

                        enemyHits++;
                        OnHitEnemy?.Invoke(hitPos);
                        OnHitDetailed?.Invoke(new HitscanShotResult(hitPos, hitNrm, dmg, true, isHead, killed, sniper));
                        SpawnImpactBurst(hitPos, true);
                        break;
                    }
                    else
                    {
                        OnHitDetailed?.Invoke(new HitscanShotResult(hitPos, hitNrm, 0f, false, false, false, colObj as Node));
                        SpawnImpactBurst(hitPos, false);
                        break;
                    }
                }

                pelletEnd?.Invoke(endPos);
                if (p < Math.Max(1, tracerPellets))
                    SpawnTracer(muzzleWorld, endPos, tracerColor, tracerWidth, isBeam ? 0.09f : 0.055f);
            }

            if (!string.IsNullOrEmpty(casingKind) && casingKind != "none")
                SpawnCasing(muzzleWorld - aimForward * 0.28f + camRight * 0.08f, camRight, camUp, casingKind);

            return enemyHits;
        }

        private Vector3 ApplyCone(Vector3 unitDir, float halfAngleDeg)
        {
            if (halfAngleDeg <= 0.001f) return unitDir.Normalized();
            Vector3 refAxis = MathF.Abs(unitDir.Y) > 0.95f ? Vector3.Right : Vector3.Up;
            Vector3 right = unitDir.Cross(refAxis).Normalized();
            Vector3 up = right.Cross(unitDir).Normalized();
            float r = MathF.Tan(Mathf.DegToRad(halfAngleDeg) * MathF.Sqrt((float)_rng.NextDouble()));
            float phi = (float)_rng.NextDouble() * Mathf.Tau;
            return (unitDir + right * (r * MathF.Cos(phi)) + up * (r * MathF.Sin(phi))).Normalized();
        }

        public void SpawnTracer(Vector3 start, Vector3 end, Color? color = null, float width = 0.018f, float life = 0.055f)
        {
            float len = start.DistanceTo(end);
            if (len < 0.2f || !IsInsideTree()) return;

            Material mat = _tracerMat;
            if (color.HasValue)
            {
                mat = new StandardMaterial3D
                {
                    AlbedoColor = color.Value,
                    EmissionEnabled = true,
                    Emission = color.Value,
                    EmissionEnergyMultiplier = 2.4f,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
                };
            }

            float w = Math.Clamp(width * 1.8f, 0.012f, 0.06f);
            var beam = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(w, w, len) },
                MaterialOverride = mat
            };
            GetTree().Root.AddChild(beam);
            beam.GlobalPosition = (start + end) * 0.5f;
            Vector3 up = Mathf.Abs((end - start).Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up;
            beam.LookAt(end, up);

            GetTree().CreateTimer(life).Timeout += () =>
            {
                if (IsInstanceValid(beam)) beam.QueueFree();
            };
        }

        public void SpawnImpactBurst(Vector3 pos, bool isEnemy)
        {
            if (!IsInsideTree()) return;
            var particles = new CpuParticles3D
            {
                Emitting = true,
                OneShot = true,
                Explosiveness = 0.92f,
                Amount = isEnemy ? 12 : 8,
                Lifetime = 0.28f,
                Mesh = new BoxMesh { Size = new Vector3(0.07f, 0.07f, 0.07f) },
                MaterialOverride = isEnemy ? _impactBloodMat : _impactDustMat,
                Direction = Vector3.Up,
                Spread = 75f,
                InitialVelocityMin = 2.5f,
                InitialVelocityMax = 6.5f,
                Gravity = new Vector3(0f, -14f, 0f)
            };
            GetTree().Root.AddChild(particles);
            particles.GlobalPosition = pos;

            GetTree().CreateTimer(0.45).Timeout += () =>
            {
                if (IsInstanceValid(particles)) particles.QueueFree();
            };
        }

        public void SpawnCasing(Vector3 origin, Vector3 camRight, Vector3 camUp, string kind)
        {
            if (!IsInsideTree()) return;
            bool isShell = kind == "shell";
            var rb = new RigidBody3D
            {
                Name = "ShellCasing",
                Mass = 0.04f,
                CollisionLayer = 0,
                CollisionMask = 1,
                LinearVelocity = camRight * (1.6f + (float)_rng.NextDouble() * 0.8f) + camUp * (1.2f + (float)_rng.NextDouble() * 0.6f),
                AngularVelocity = new Vector3((float)_rng.NextDouble() * 14f, (float)_rng.NextDouble() * 18f, (float)_rng.NextDouble() * 12f)
            };
            rb.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = isShell ? new Vector3(0.02f, 0.02f, 0.055f) : new Vector3(0.012f, 0.012f, 0.038f) }
            });
            rb.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh
                {
                    TopRadius = isShell ? 0.01f : 0.006f,
                    BottomRadius = isShell ? 0.01f : 0.006f,
                    Height = isShell ? 0.055f : 0.036f,
                    RadialSegments = 8
                },
                MaterialOverride = isShell ? _shellMat : _brassMat,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f)
            });
            GetTree().Root.AddChild(rb);
            rb.GlobalPosition = origin;

            GetTree().CreateTimer(2.2).Timeout += () =>
            {
                if (IsInstanceValid(rb)) rb.QueueFree();
            };
        }

        public void SpawnDroppedMagazine(Vector3 origin, Vector3 velocity, bool magUp = false)
        {
            if (!IsInsideTree()) return;
            var rb = new RigidBody3D
            {
                Name = "DroppedMag",
                Mass = 0.35f,
                CollisionLayer = 0,
                CollisionMask = 1,
                LinearVelocity = velocity,
                AngularVelocity = new Vector3(4f, 6f, -3f)
            };
            rb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.04f, 0.14f, 0.07f) } });
            rb.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.04f, 0.14f, 0.07f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.18f), Metallic = 0.7f, Roughness = 0.45f }
            });
            GetTree().Root.AddChild(rb);
            rb.GlobalPosition = origin;

            GetTree().CreateTimer(6.0).Timeout += () =>
            {
                if (IsInstanceValid(rb)) rb.QueueFree();
            };
        }
    }
}
