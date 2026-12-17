using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>Generic shootable world prop (e.g. explosive barrel or switch) notified by HitscanShooter.</summary>
    public interface IShootable
    {
        void OnShot(Vector3 at, float damage);
    }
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
    /// shell casing ejection, surface impacts (<see cref="ImpactFx"/>), and magazine/reload state.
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
        /// <summary>What the world is made of where a bullet struck (point, normal, collider); stone when unset.</summary>
        public Func<Vector3, Vector3, Node, ImpactSurface> SurfaceAt { get; set; }
        /// <summary>A sound of the shot's aftermath: id (impact_*, ricochet, casing, casing_shell), where, volume, pitch.</summary>
        public Action<string, Vector3, float, float> OnSound { get; set; }

        private float _fireCooldown = 0f;
        private float _reloadTimer = 0f;
        private int _burstRemaining = 0;
        private float _burstTimer = 0f;
        private readonly Random _rng = new(707);
        private ISeatInputSource _fallbackInput;
        private PhysicsRayQueryParameters3D _query;
        private readonly Godot.Collections.Array<Rid> _excluded = new();
        private ulong _impactSoundMs;
        private ulong _surfaceFrame = ulong.MaxValue;
        private Vector3 _surfacePoint;
        private Node _surfaceCollider;
        private ImpactSurface _surface;

        // casings and magazines: rigid bodies made once and thrown again, each heard once on its first touch
        private const int ShellCap = 20, MagCap = 3;
        private const float ShellLife = 7f, MagLife = 15f;
        private sealed class ShellDrop
        {
            public RigidBody3D Body;
            public MeshInstance3D Mesh;
            public CollisionShape3D Shape;
            public float Left, Volume, Pitch;
            public bool Heard;
            public string Sound;
        }
        private readonly ShellDrop[] _shells = new ShellDrop[ShellCap];
        private readonly ShellDrop[] _mags = new ShellDrop[MagCap];
        private int _shellNext, _magNext;
        private static readonly Dictionary<string, (CylinderMesh mesh, BoxShape3D shape)> s_shellForms = new();
        private static StandardMaterial3D s_brassMat, s_shellMat, s_magMat;
        private static BoxMesh s_magMesh;
        private static BoxShape3D s_magShape;

        public override void _Ready()
        {
            AmmoInMag = MagSize;
        }

        public override void _ExitTree()
        {
            // what this shooter threw lies under the effects node, and only this shooter puts it away: it goes now
            FreeDrops(_shells);
            FreeDrops(_mags);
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
            TickDrops((float)delta);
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
            ImpactFx fx = ImpactFx.Of(this);
            float scale = pellets > 1 ? 0.6f : 1f;   // a shotgun's pellets strike smaller (Unity)

            Vector3 mainDir = ApplyCone(aimForward, spreadDeg);
            _query ??= new PhysicsRayQueryParameters3D();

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
                _excluded.Clear();
                if (excludeRid.HasValue) _excluded.Add(excludeRid.Value);

                while (remaining > 0.2f)
                {
                    Vector3 segEnd = segStart + dir * remaining;
                    _query.From = segStart;
                    _query.To = segEnd;
                    _query.Exclude = _excluded;
                    var hit = space.IntersectRay(_query);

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
                        FleshImpact(fx, enemy.Impact, hitPos, hitNrm, dir, isHead, scale, rayOrigin);

                        if (pierced < pierceCount)
                        {
                            pierced++;
                            mult *= pierceMult;
                            _excluded.Add(enemy.GetRid());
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
                        FleshImpact(fx, EnemyImpact.Blood, hitPos, hitNrm, dir, isHead, scale, rayOrigin);
                        break;
                    }
                    else
                    {
                        if (colObj is IShootable shootable)
                            shootable.OnShot(hitPos, baseDamage);
                        OnHitDetailed?.Invoke(new HitscanShotResult(hitPos, hitNrm, 0f, false, false, false, colObj as Node));
                        WorldImpact(fx, hitPos, hitNrm, dir, colObj as Node, scale, rayOrigin);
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

        /// <summary>The bullet struck the world: the family of what it struck decides dust, chips, sparks, hole and sound
        /// (one sound every 45 ms at most, the pellets of a shotgun make one, and only within 45 m of the shooter).</summary>
        private void WorldImpact(ImpactFx fx, Vector3 at, Vector3 normal, Vector3 dir, Node collider, float scale, Vector3 eye)
        {
            if (fx == null) return;
            ImpactSurface surface = SurfaceOf(at, normal, collider);
            // a hole only on what stays where it is
            bool hole = (collider is StaticBody3D && collider is not AnimatableBody3D) || collider is CsgShape3D || collider is GridMap;
            fx.Surface(surface, at, normal, dir, scale, hole, out float volume, out bool ricochet);
            if (OnSound == null || eye.DistanceSquaredTo(at) > 45f * 45f) return;
            ulong now = Time.GetTicksMsec();
            if (now - _impactSoundMs >= 45)
            {
                _impactSoundMs = now;
                OnSound(ImpactFx.SoundOf(surface), at + normal * 0.05f, volume * Mathf.Lerp(0.75f, 1f, Math.Clamp(scale, 0f, 1f)),
                        0.92f + (float)_rng.NextDouble() * 0.16f);
            }
            if (ricochet) OnSound("ricochet", at + normal * 0.05f, 0.30f, 0.9f + (float)_rng.NextDouble() * 0.22f);
        }

        // the pellets of one shot that strike close together ask the world once
        private ImpactSurface SurfaceOf(Vector3 at, Vector3 normal, Node collider)
        {
            if (SurfaceAt == null) return ImpactSurface.Stone;
            ulong frame = Engine.GetProcessFrames();
            if (frame == _surfaceFrame && collider == _surfaceCollider && at.DistanceSquaredTo(_surfacePoint) < 1.5f * 1.5f) return _surface;
            _surfaceFrame = frame;
            _surfaceCollider = collider;
            _surfacePoint = at;
            return _surface = SurfaceAt(at, normal, collider);
        }

        /// <summary>The bullet struck a creature: what comes out of it (EnemyRig.Impact), and the knock of wood or the ring of
        /// brass.</summary>
        private void FleshImpact(ImpactFx fx, EnemyImpact kind, Vector3 at, Vector3 normal, Vector3 dir, bool head, float scale, Vector3 eye)
        {
            string sound = fx?.Flesh(kind, at, normal, dir, head, scale);
            if (sound == null || OnSound == null || eye.DistanceSquaredTo(at) > 45f * 45f) return;
            ulong now = Time.GetTicksMsec();
            if (now - _impactSoundMs < 45) return;
            _impactSoundMs = now;
            OnSound(sound, at, 0.5f, 0.92f + (float)_rng.NextDouble() * 0.16f);
        }

        public void SpawnTracer(Vector3 start, Vector3 end, Color? color = null, float width = 0.018f, float life = 0.055f)
        {
            if (start.DistanceTo(end) < 0.2f || !IsInsideTree()) return;
            ImpactFx.Of(this)?.Tracer(start, end, color ?? new Color(1f, 0.90f, 0.55f), width, life);
        }

        public void SpawnImpactBurst(Vector3 pos, bool isEnemy)
        {
            if (!IsInsideTree()) return;
            ImpactFx.Of(this)?.Burst(pos, isEnemy);
        }

        /// <summary>An empty case thrown out to the right and up, real size by kind (pistol, rifle, big, shell: Unity's), heard
        /// once when it first touches something; 20 a shooter, each lying 7 s.</summary>
        public void SpawnCasing(Vector3 origin, Vector3 camRight, Vector3 camUp, string kind)
        {
            if (!IsInsideTree()) return;
            ImpactFx host = ImpactFx.Of(this);
            if (host == null) return;
            ShellDrop drop = _shells[_shellNext];
            if (drop == null || !IsInstanceValid(drop.Body)) drop = _shells[_shellNext] = NewDrop(host);
            _shellNext = (_shellNext + 1) % ShellCap;

            bool isShell = kind == "shell";
            (CylinderMesh mesh, BoxShape3D shape) = ShellForm(kind);
            drop.Mesh.Mesh = mesh;
            drop.Mesh.MaterialOverride = isShell ? s_shellMat : s_brassMat;
            drop.Shape.Shape = shape;
            drop.Sound = isShell ? "casing_shell" : "casing";
            drop.Pitch = (kind == "pistol" ? 1.2f : kind == "big" ? 0.8f : 1f) * (0.9f + (float)_rng.NextDouble() * 0.25f);
            drop.Volume = 0.3f + (float)_rng.NextDouble() * 0.1f;
            // along the bore, as it leaves the breech, spinning
            Vector3 x = camRight.Normalized(), axis = camRight.Cross(camUp).Normalized();
            Vector3 velocity = camRight * (1.6f + (float)_rng.NextDouble() * 0.8f) + camUp * (1.2f + (float)_rng.NextDouble() * 0.6f);
            var spin = new Vector3((float)_rng.NextDouble() * 14f, (float)_rng.NextDouble() * 18f, (float)_rng.NextDouble() * 12f);
            Throw(drop, new Transform3D(new Basis(x, axis, x.Cross(axis)), origin), velocity, spin, ShellLife, 0.02f);
        }

        /// <summary>The empty magazine of an empty reload: it falls, clatters once (the casing's sound, lower and louder) and
        /// lies 15 s; three a shooter.</summary>
        public void SpawnDroppedMagazine(Vector3 origin, Vector3 velocity, bool magUp = false, Mesh magMesh = null, Material magMat = null)
        {
            if (!IsInsideTree()) return;
            ImpactFx host = ImpactFx.Of(this);
            if (host == null) return;
            ShellDrop drop = _mags[_magNext];
            if (drop == null || !IsInstanceValid(drop.Body)) drop = _mags[_magNext] = NewDrop(host);
            _magNext = (_magNext + 1) % MagCap;

            Materials();
            s_magMesh ??= new BoxMesh { Size = new Vector3(0.04f, 0.14f, 0.07f) };
            s_magShape ??= new BoxShape3D { Size = new Vector3(0.04f, 0.14f, 0.07f) };
            drop.Mesh.Mesh = magMesh ?? s_magMesh;
            drop.Mesh.MaterialOverride = magMesh != null ? magMat : s_magMat;
            drop.Shape.Shape = s_magShape;
            drop.Sound = "casing";
            drop.Pitch = 0.55f + (float)_rng.NextDouble() * 0.08f;
            drop.Volume = 0.85f;
            Throw(drop, new Transform3D(Basis.Identity, origin), velocity, new Vector3(4f, 6f, -3f), MagLife, 0.35f);
        }

        private ShellDrop NewDrop(ImpactFx host)
        {
            var drop = new ShellDrop();
            drop.Body = new RigidBody3D
            {
                Name = "DroppedShell",
                Mass = 0.02f,
                CollisionLayer = 0,
                CollisionMask = 1,
                ContactMonitor = true,
                MaxContactsReported = 4,
                ContinuousCd = true,
                Freeze = true,
                Visible = false,
                TopLevel = true
            };
            drop.Shape = new CollisionShape3D();
            drop.Mesh = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            drop.Body.AddChild(drop.Shape);
            drop.Body.AddChild(drop.Mesh);
            drop.Body.BodyEntered += other => Touched(drop, other);
            host.AddChild(drop.Body);
            return drop;
        }

        private void Throw(ShellDrop drop, Transform3D at, Vector3 velocity, Vector3 spin, float life, float mass)
        {
            RigidBody3D body = drop.Body;
            body.Mass = mass;
            body.Freeze = false;
            body.Visible = true;
            body.Transform = at;
            body.LinearVelocity = velocity;
            body.AngularVelocity = spin;
            body.Sleeping = false;
            drop.Heard = false;
            drop.Left = life;
        }

        private void Touched(ShellDrop drop, Node other)
        {
            // the world rings, a body does not: brass leaving the gun brushes the shooter's own capsule (the magazine is let go
            // inside it), and that is not the clink one waits for
            if (drop.Heard || drop.Left <= 0f || other is CharacterBody3D || !IsInstanceValid(drop.Body)) return;
            drop.Heard = true;
            OnSound?.Invoke(drop.Sound, drop.Body.GlobalPosition, drop.Volume, drop.Pitch);
        }

        private void TickDrops(float dt)
        {
            Expire(_shells, dt);
            Expire(_mags, dt);
        }

        private static void FreeDrops(ShellDrop[] drops)
        {
            for (int i = 0; i < drops.Length; i++)
            {
                if (drops[i] != null && IsInstanceValid(drops[i].Body)) drops[i].Body.QueueFree();
                drops[i] = null;
            }
        }

        private static void Expire(ShellDrop[] drops, float dt)
        {
            for (int i = 0; i < drops.Length; i++)
            {
                ShellDrop drop = drops[i];
                if (drop == null || drop.Left <= 0f) continue;
                if ((drop.Left -= dt) > 0f || !IsInstanceValid(drop.Body)) continue;
                drop.Body.Visible = false;
                drop.Body.Freeze = true;
            }
        }

        private static (CylinderMesh, BoxShape3D) ShellForm(string kind)
        {
            Materials();
            kind = kind is "pistol" or "big" or "shell" ? kind : "rifle";
            if (s_shellForms.TryGetValue(kind, out (CylinderMesh mesh, BoxShape3D shape) form)) return form;
            (float r, float h) = kind switch
            {
                "pistol" => (0.0048f, 0.019f),
                "big" => (0.0105f, 0.075f),
                "shell" => (0.0102f, 0.070f),
                _ => (0.0057f, 0.045f)
            };
            form = (new CylinderMesh { TopRadius = r, BottomRadius = r, Height = h, RadialSegments = 8, Rings = 1 },
                    new BoxShape3D { Size = new Vector3(r * 2f, h, r * 2f) });
            s_shellForms[kind] = form;
            return form;
        }

        private static void Materials()
        {
            s_brassMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.68f, 0.24f), Metallic = 0.88f, Roughness = 0.28f };
            s_shellMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.16f, 0.12f), Roughness = 0.45f };
            s_magMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.18f), Metallic = 0.7f, Roughness = 0.45f };
        }
    }
}
