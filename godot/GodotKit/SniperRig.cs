using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable tower sniper rig with FBX body visual, HP/headshot damageability,
    /// aim-disturb flinch, crouch/stand posture, post repositioning, visible crimson laser thread
    /// raycasted to obstacles, pulsing camera-facing scope glint, and audio/lock cues.
    /// </summary>
    public partial class SniperRig : CharacterBody3D
    {
        public enum AimPhase
        {
            Watching = 0,
            Aiming = 1,
            Locked = 2,
            Resting = 3
        }

        public float MaxHealth { get; set; } = 140f;
        public float Range { get; set; } = 150f;
        public float NightRange { get; set; } = 90f;
        public float MinRange { get; set; } = 18f;
        public float LockDuration { get; set; } = 2.2f;
        public float NextLockDuration { get; set; } = 1.7f;
        public float LockFreezeWindow { get; set; } = 0.35f;
        public float Cooldown { get; set; } = 3.2f;
        public float Damage { get; set; } = 28f;
        public string ModelPath { get; set; } = "";
        public string WeaponId { get; set; } = "";
        private HumanPose _pose;
        public List<Vector3> OtherPosts { get; set; } = new();

        public Func<Vector3> GetTargetPos { get; set; }
        public Func<bool> IsNight { get; set; }
        public Func<bool> CanTakeFireTurn { get; set; }
        /// <summary>The game's say on whether the target can be made out at all (the dark, holy ground).</summary>
        public Func<bool> CanSee { get; set; }
        /// <summary>Where to shoot; without it, the chest of whoever stands at GetTargetPos.</summary>
        public Func<Vector3> GetAimPoint { get; set; }
        /// <summary>Seconds more to take aim by night.</summary>
        public float NightExtra { get; set; }
        public Action ReleaseFireTurn { get; set; }
        public Action<float> OnShotHit { get; set; }
        public Action<Vector3, Vector3, bool> OnShotFired { get; set; }
        public Action<Vector3> OnAimStarted { get; set; }
        public Action<Vector3> OnAimLocked { get; set; }
        public Action<SniperRig, float, bool> OnDamaged { get; set; }
        public Action<SniperRig> OnKilled { get; set; }
        public bool KilledByHeadshot { get; private set; }
        /// <summary>The blow landing now is a blade.</summary>
        public bool MeleeBlow { get; set; }
        /// <summary>The blow landing now is a spell.</summary>
        public bool MagicBlow { get; set; }
        public bool KilledByMagic { get; private set; }
        /// <summary>Fire, blood, acid, shock and cold on this body.</summary>
        public Afflictions Ill { get; } = new();
        private AfflictionLook _look;
        private bool _quiet;
        /// <summary>The attacker who struck last (the game's own id), -1 when nobody's blow is known.</summary>
        public int LastHitBy { get; set; } = -1;

        public float Health { get; private set; }
        public bool IsDead => Health <= 0f;
        /// <summary>The chest, for blows that are aimed rather than traced.</summary>
        public Vector3 AimPoint => GlobalPosition + Vector3.Up * 1.15f;
        public AimPhase Phase { get; private set; } = AimPhase.Watching;
        public bool SightVisible => Phase == AimPhase.Aiming || Phase == AimPhase.Locked;

        private Node3D _visualRoot;
        private MeshInstance3D _laser;
        private MeshInstance3D _glint;
        private StandardMaterial3D _laserMat;
        private StandardMaterial3D _glintMat;
        private readonly List<(MeshInstance3D mesh, int surface, Material original)> _flashSurfaces = new();
        private StandardMaterial3D _flashMat;

        private Vector3 _homePos;
        private Vector3 _postFacing = Vector3.Forward;
        private Vector3 _lockPoint;
        private Vector3 _trackedAim;
        private float _phaseTimer = 0f;
        private float _aimLength = 2.2f;
        private float _blindTimer = 0f;
        private float _flashTimer = 0f;
        private float _sweepPhase = 0f;
        private float _repostCooldown = 0f;
        private bool _hasFoundBefore = false;
        private bool _walkingPost = false;
        private Vector3 _walkTarget;
        private float _deathTimer = 0f;
        private bool _dying = false;

        public override void _Ready()
        {
            Health = MaxHealth;
            _homePos = GlobalPosition;

            // Shape 0: body capsule; Shape 1: head sphere for headshot detection
            AddChild(new CollisionShape3D
            {
                Name = "BodyCollider",
                Shape = new CapsuleShape3D { Radius = 0.34f, Height = 1.65f },
                Position = new Vector3(0f, 0.84f, 0f)
            });
            AddChild(new CollisionShape3D
            {
                Name = "HeadCollider",
                Shape = new SphereShape3D { Radius = 0.19f },
                Position = new Vector3(0f, 1.56f, 0f)
            });

            _visualRoot = new Node3D { Name = "VisualRoot", Scale = Handedness.Mirror };
            AddChild(_visualRoot);

            _flashMat = new StandardMaterial3D
            {
                AlbedoColor = Colors.White,
                EmissionEnabled = true,
                Emission = Colors.White,
                EmissionEnergyMultiplier = 2.0f
            };

            Node3D body = AssetLoader.InstantiateOrFallback(ModelPath, () =>
            {
                var root = new Node3D { Name = "SniperFallback" };
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new CapsuleMesh { Radius = 0.30f, Height = 1.62f },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.22f, 0.20f), Roughness = 0.85f },
                    Position = new Vector3(0f, 0.81f, 0f)
                });
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 0.85f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.14f, 0.16f), Metallic = 0.7f, Roughness = 0.35f },
                    Position = new Vector3(0.16f, 1.25f, -0.35f)
                });
                return root;
            });
            // the models face +Z, the sniper turns -Z to the target
            if (ResourceLoader.Exists(ModelPath)) body.RotateY(Mathf.Pi);
            _visualRoot.AddChild(body);
            CacheVisualSurfaces(_visualRoot);
            _pose = HumanPose.For(body);
            _pose?.Carry(WeaponId);
            _pose?.Step(0f, false, 0f);

            _laserMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.10f, 0.06f, 0.75f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.12f, 0.08f),
                EmissionEnergyMultiplier = 2.8f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };

            _laser = new MeshInstance3D
            {
                Name = "LaserBeam",
                Mesh = new BoxMesh { Size = new Vector3(0.016f, 0.016f, 1f) },
                MaterialOverride = _laserMat,
                Visible = false
            };
            AddChild(_laser);

            _glintMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.42f, 0.32f, 0.92f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.35f, 0.24f),
                EmissionEnergyMultiplier = 3.5f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };

            _glint = new MeshInstance3D
            {
                Name = "ScopeGlint",
                Mesh = new QuadMesh { Size = new Vector2(0.24f, 0.24f) },
                MaterialOverride = _glintMat,
                Position = new Vector3(-0.12f, 1.48f, -0.35f), // on the rifle at the sniper's right: Handedness
                Visible = false
            };
            AddChild(_glint);
        }

        private void CacheVisualSurfaces(Node node)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
            {
                int count = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < count; s++)
                    _flashSurfaces.Add((mi, s, mi.GetActiveMaterial(s)));
            }
            foreach (Node child in node.GetChildren())
                CacheVisualSurfaces(child);
        }

        public void SetPost(Vector3 worldPos, Vector3 facing)
        {
            GlobalPosition = worldPos;
            _homePos = worldPos;
            Vector3 flat = new Vector3(facing.X, 0f, facing.Z);
            if (flat.LengthSquared() > 0.001f)
            {
                _postFacing = flat.Normalized();
                LookAt(GlobalPosition + _postFacing, Vector3.Up);
            }
        }

        /// <summary>While it says yes, any hit kills (the insta-kill power-up).</summary>
        public Func<bool> OneShot { get; set; }

        /// <summary>The head sits inside the body capsule: a shot that goes on through it is a headshot.</summary>
        public bool RayCrossesHead(Vector3 from, Vector3 dir) => EnemyRig.RayMeetsSphere(from, dir, GlobalTransform * new Vector3(0f, 1.56f, 0f), 0.20f);

        public void ApplyBurn(float dps, float duration) { Ill.Burn(dps, duration); Mark(); }
        public void ApplyBleed(float dps, float duration) { Ill.Bleed(dps, duration); Mark(); }
        public void ApplyCorrosion(float duration) { Ill.Corrode(duration); Mark(); }
        public void ApplyStun(float duration) => Ill.Stun(duration);
        public void ApplyChill(float amount, float slowFor, float freeze) { Ill.Chill(amount, slowFor, freeze); Mark(); }

        private void Mark() => _look ??= AfflictionLook.Attach(this, Ill, _visualRoot, 1.1f);

        /// <summary>Damage that is no blow (fire, bleeding, a drain): it neither flashes nor spoils the aim.</summary>
        public void TakeQuiet(float amount)
        {
            _quiet = true;
            TakeDamage(amount);
            _quiet = false;
        }

        public void TakeDamage(float amount, bool isHeadshot = false)
        {
            if (_dying) return;
            if (Ill.Corroded) amount *= 1.3f;
            if (OneShot != null && OneShot()) amount = MathF.Max(amount, Health + 1f);
            Health = MathF.Max(0f, Health - amount);
            if (!_quiet)
            {
                _flashTimer = 0.14f;
                SetFlash(true);
                OnDamaged?.Invoke(this, amount, isHeadshot);
                BreakAim(1.1f);
            }

            if (Health <= 0f)
            {
                KilledByHeadshot = isHeadshot;
                KilledByMagic = MagicBlow || _quiet;
                _dying = true;
                _deathTimer = 2.4f;
                SightOff();
                ReleaseFireTurn?.Invoke();
                CollisionLayer = 0;
                CollisionMask = 0;
                OnKilled?.Invoke(this);
            }
        }

        private void SetFlash(bool active)
        {
            foreach (var (mesh, surf, orig) in _flashSurfaces)
            {
                if (!IsInstanceValid(mesh)) continue;
                mesh.SetSurfaceOverrideMaterial(surf, active ? _flashMat : orig);
            }
        }

        /// <summary>Hit or held while aiming: the lock is lost, as in Unity's SniperAim.Disturb().</summary>
        private void BreakAim(float rest)
        {
            if (Phase != AimPhase.Aiming && Phase != AimPhase.Locked) return;
            Phase = AimPhase.Resting;
            _phaseTimer = rest;
            _hasFoundBefore = false;
            _blindTimer = 0f;
            SightOff();
            ReleaseFireTurn?.Invoke();
        }

        private void SightOff()
        {
            if (_laser != null) _laser.Visible = false;
            if (_glint != null) _glint.Visible = false;
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            if (_dying)
            {
                _deathTimer -= dt;
                float fallT = Math.Clamp((2.4f - _deathTimer) / 0.45f, 0f, 1f);
                _visualRoot.Rotation = new Vector3(-fallT * Mathf.Pi * 0.48f, 0f, 0f);
                if (_deathTimer < 0.8f)
                    _visualRoot.Position = new Vector3(0f, -(0.8f - _deathTimer) * 0.9f, 0f);
                if (_deathTimer <= 0f) QueueFree();
                return;
            }

            if (_flashTimer > 0f)
            {
                _flashTimer -= dt;
                if (_flashTimer <= 0f) SetFlash(false);
            }

            float due = Ill.Tick(dt);
            if (due > 0f) TakeQuiet(due);
            if (_dying) return;
            if (Ill.Held)
            {
                BreakAim(0.6f);
                return;
            }

            if (GetTargetPos == null)
            {
                SightOff();
                return;
            }

            Vector3 target = GetAimPoint?.Invoke() ?? GetTargetPos() + Vector3.Up * 1.15f;
            Vector3 flatDelta = target - GlobalPosition;
            flatDelta.Y = 0f;
            float flatDist = flatDelta.Length();
            bool night = IsNight != null && IsNight();
            float maxWatch = night ? MathF.Min(Range, NightRange) : Range;
            Vector3 muzzle = GlobalPosition + Vector3.Up * 1.46f;
            bool hasLos = flatDist >= MinRange && flatDist <= maxWatch && HasLineOfSight(muzzle, target) && (CanSee?.Invoke() ?? true);

            // Smooth aim tracking lag
            float trackK = 1f - MathF.Exp(-dt / 0.22f);
            _trackedAim = _trackedAim.LengthSquared() < 0.001f ? target : _trackedAim.Lerp(target, trackK);

            if (_repostCooldown > 0f) _repostCooldown -= dt;

            if (_walkingPost)
            {
                Vector3 toPost = _walkTarget - GlobalPosition;
                toPost.Y = 0f;
                float left = toPost.Length();
                float step = 2.2f * dt;
                if (left <= step)
                {
                    GlobalPosition = _walkTarget;
                    _walkingPost = false;
                }
                else
                {
                    Vector3 dir = toPost / left;
                    GlobalPosition += dir * step;
                    LookAt(GlobalPosition + dir, Vector3.Up);
                }
            }

            // State machine matching Rules/Combat/SniperAim
            bool canAim = hasLos && !_walkingPost && (CanTakeFireTurn == null || CanTakeFireTurn());
            switch (Phase)
            {
                case AimPhase.Watching:
                    SightOff();
                    if (!canAim)
                    {
                        _blindTimer += dt;
                        if (_blindTimer > 3f) _hasFoundBefore = false;
                        // Try stepping to another post if target exists but blocked
                        if (!hasLos && flatDist <= maxWatch && OtherPosts != null && OtherPosts.Count > 0 && _repostCooldown <= 0f && _blindTimer > 1.5f)
                            TryReposition(target);
                        SweepView(dt, flatDist <= maxWatch ? target : (Vector3?)null);
                    }
                    else
                    {
                        _blindTimer = 0f;
                        Phase = AimPhase.Aiming;
                        _aimLength = (_hasFoundBefore ? NextLockDuration : LockDuration) + (night ? NightExtra : 0f);
                        _phaseTimer = _aimLength;
                        _trackedAim = target;
                        OnAimStarted?.Invoke(muzzle);
                    }
                    break;

                case AimPhase.Aiming:
                    if (!canAim)
                    {
                        _blindTimer += dt;
                        if (_blindTimer > 0.4f)
                        {
                            Phase = AimPhase.Watching;
                            _blindTimer = 0f;
                            _hasFoundBefore = false;
                            SightOff();
                            ReleaseFireTurn?.Invoke();
                            break;
                        }
                    }
                    else
                    {
                        _blindTimer = 0f;
                    }
                    _phaseTimer -= dt;
                    FaceTarget(_trackedAim, dt * 6f);
                    UpdateLaserAndGlint(muzzle, _trackedAim, locked: false, dt);
                    if (_phaseTimer <= LockFreezeWindow)
                    {
                        Phase = AimPhase.Locked;
                        _phaseTimer = LockFreezeWindow;
                        _lockPoint = _trackedAim;
                        OnAimLocked?.Invoke(muzzle);
                    }
                    break;

                case AimPhase.Locked:
                    _phaseTimer -= dt;
                    FaceTarget(_lockPoint, dt * 10f);
                    UpdateLaserAndGlint(muzzle, _lockPoint, locked: true, dt);
                    if (_phaseTimer <= 0f)
                    {
                        Phase = AimPhase.Resting;
                        _phaseTimer = Cooldown;
                        _hasFoundBefore = true;
                        _blindTimer = 0f;
                        SightOff();
                        ReleaseFireTurn?.Invoke();
                        FireShot(muzzle, _lockPoint, target);
                    }
                    break;

                case AimPhase.Resting:
                    SightOff();
                    _phaseTimer -= dt;
                    if (_phaseTimer <= 0f)
                        Phase = AimPhase.Watching;
                    break;
            }

            _pose?.Step(_walkingPost ? 1.4f : 0f, SightVisible, dt);

            // Crouch down behind battlements while resting
            bool crouched = Phase == AimPhase.Resting && !_walkingPost;
            if (_visualRoot != null)
            {
                float targetScaleY = crouched ? 0.72f : 1.0f;
                _visualRoot.Scale = new Vector3(-1f, Mathf.MoveToward(_visualRoot.Scale.Y, targetScaleY, dt * 4f), 1f); // mirrored: Handedness
            }
        }

        private void SweepView(float dt, Vector3? lastTarget)
        {
            if (lastTarget.HasValue)
            {
                FaceTarget(lastTarget.Value, dt * 2.5f);
                return;
            }
            _sweepPhase += dt * 0.35f;
            float angle = Mathf.Sin(_sweepPhase) * 0.95f;
            Vector3 look = _postFacing.Rotated(Vector3.Up, angle);
            FaceTarget(GlobalPosition + look * 10f, dt * 2.2f);
        }

        private void FaceTarget(Vector3 pt, float rate)
        {
            Vector3 flat = new Vector3(pt.X - GlobalPosition.X, 0f, pt.Z - GlobalPosition.Z);
            if (flat.LengthSquared() < 0.001f) return;
            Basis targetBasis = Basis.LookingAt(flat.Normalized(), Vector3.Up);
            // kept true: a debug build refuses to slerp a basis that has drifted (and the step is lost)
            Basis = Basis.Orthonormalized().Slerp(targetBasis, Math.Clamp(rate, 0f, 1f));
        }

        private void TryReposition(Vector3 target)
        {
            _repostCooldown = 3.5f;
            if (GlobalPosition.DistanceSquaredTo(_homePos) > 0.25f)
            {
                _walkTarget = _homePos;
                _walkingPost = true;
                return;
            }
            foreach (Vector3 candidate in OtherPosts)
            {
                if (candidate.DistanceSquaredTo(GlobalPosition) < 0.2f) continue;
                if (HasLineOfSight(candidate + Vector3.Up * 1.46f, target))
                {
                    _walkTarget = candidate;
                    _walkingPost = true;
                    return;
                }
            }
        }

        private bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            var space = GetWorld3D().DirectSpaceState;
            using var q = PhysicsRayQueryParameters3D.Create(from, to);
            q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            var hit = space.IntersectRay(q);
            if (hit.Count == 0) return true;
            Vector3 hitPos = hit["position"].AsVector3();
            return hitPos.DistanceTo(to) < 0.7f;     // the target's own body; a parapet a stride before it still covers
        }

        private void UpdateLaserAndGlint(Vector3 muzzle, Vector3 aimPos, bool locked, float dt)
        {
            Vector3 dir = aimPos - muzzle;
            float d = dir.Length();
            if (d < 0.5f) return;
            dir /= d;

            var space = GetWorld3D().DirectSpaceState;
            using var q = PhysicsRayQueryParameters3D.Create(muzzle, aimPos);
            q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            var hit = space.IntersectRay(q);
            Vector3 end = hit.Count > 0 ? hit["position"].AsVector3() : aimPos;
            float beamLen = MathF.Max(0.2f, muzzle.DistanceTo(end));

            _laser.Visible = true;
            _laser.GlobalPosition = (muzzle + end) * 0.5f;
            _laser.Scale = new Vector3(1f, 1f, beamLen);
            Vector3 up = Mathf.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up;
            _laser.LookAt(end, up);

            float elapsed = MathF.Max(0f, _aimLength - _phaseTimer);
            float grow = Math.Clamp(elapsed / MathF.Max(0.1f, _aimLength - LockFreezeWindow), 0f, 1f);
            float pulse = locked
                ? 1.35f + 0.35f * MathF.Sin(elapsed * 55f)
                : 0.55f + 0.50f * grow + 0.08f * MathF.Sin(elapsed * 11f);
            _glint.Visible = true;
            _glint.Scale = Vector3.One * ((0.55f + d * 0.015f) * pulse);
        }

        private void FireShot(Vector3 muzzle, Vector3 lockPos, Vector3 currentTargetPos)
        {
            // Player who moved out of the lock point during the 0.35s freeze window dodges the sniper shot!
            bool hit = lockPos.DistanceTo(currentTargetPos) < 1.35f && HasLineOfSight(muzzle, lockPos);
            OnShotFired?.Invoke(muzzle, lockPos, hit);
            if (hit) OnShotHit?.Invoke(Damage);
        }
    }
}
