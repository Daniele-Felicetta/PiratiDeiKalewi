using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public enum EnemyBehaviorKind
    {
        Walker = 0,
        Flying = 1,
        Gunman = 2,
        PlagueBurst = 3,
        Leaper = 4,
        Statue = 5,
        BossCaster = 6,
        Caster = 7,
        /// <summary>A flyer that keeps its distance and shoots a charged bolt.</summary>
        Marksman = 8,
        /// <summary>Swims under the ground (out of reach of bullets), circles its quarry and breaches at it (EnemyRig.Tricks).</summary>
        Burrower = 9,
        /// <summary>Throws a hooked line from mid range and hauls its quarry in.</summary>
        Harpooner = 10,
        /// <summary>Keeps its distance and lobs bombs.</summary>
        Lobber = 11,
        /// <summary>Runs in with a charge it lights close by; the charge goes off when it dies too.</summary>
        Bomber = 12,
        /// <summary>A walker whose blow comes in several strikes; it may come down a rope from the sky.</summary>
        Boarder = 13,
        /// <summary>A walker that falls apart when killed and gets up again, unless what killed it was final.</summary>
        Reviver = 14,
        /// <summary>A flyer that circles high over its quarry, cries it out, and now and then dives at it.</summary>
        Lookout = 15,
        /// <summary>Walks where the game puts it, pulling a line; let go of when hurt or come at close, it fights, and it takes
        /// the line up again once its quarry is gone.</summary>
        Hauler = 16
    }

    /// <summary>What a bullet throws out of a creature it strikes (drawn by HitscanShooter through ImpactFx): blood, wood
    /// splinters, brass sparks, teal jelly, black feathers.</summary>
    public enum EnemyImpact
    {
        Blood = 0,
        Splinters = 1,
        Sparks = 2,
        Ichor = 3,
        Feathers = 4
    }

    /// <summary>
    /// Reusable 3D enemy CharacterBody3D with head/body hitboxes, NavigationAgent3D pathfinding,
    /// dormant/wake/leash states, telegraphed blows (a step into the swing, a flyer's committed lunge),
    /// bolts (casters, marksmen, bosses), variant mechanics (plague burst, leaper, watched-statue freeze,
    /// boss abilities, gunman ranged firing), status effects (burn/bleed/frost/shock/corrode),
    /// hit flash, procedural gait, and impulse ragdoll + corpse sink.
    /// </summary>
    public partial class EnemyRig : CharacterBody3D
    {
        [Export] public float MaxHealth { get; set; } = 100f;
        [Export] public float MoveSpeed { get; set; } = 4.2f;
        /// <summary>It wakes by itself when its target comes this near on the flat; 0 leaves the waking to the game.</summary>
        [Export] public float AggroRange { get; set; } = 36f;
        [Export] public float AttackRange { get; set; } = 2.2f;
        [Export] public float Gravity { get; set; } = 18f;
        [Export] public bool CanShoot { get; set; } = false;
        [Export] public float ShootRange { get; set; } = 32f;

        public string EnemyId { get; set; } = "";
        public string ArchetypeName { get; set; } = "Enemy";
        public EnemyBehaviorKind Behavior { get; set; } = EnemyBehaviorKind.Walker;
        /// <summary>What a bullet throws out of it.</summary>
        public EnemyImpact Impact { get; set; } = EnemyImpact.Blood;
        public float ModelScale { get; set; } = 1f;
        public bool IsBoss { get; set; } = false;
        public string BossTitle { get; set; } = "";
        public bool IsFlying { get; set; } = false;
        public float MeleeDamage { get; set; } = 14f;
        public float MeleeCooldown { get; set; } = 1.3f;
        public float DamageResistance { get; set; } = 1f;
        /// <summary>What a blade or a takedown does instead (0: as everything else).</summary>
        public float MeleeResistance { get; set; }

        /// <summary>How far the blow reaches (0: the walking stop distance, <see cref="AttackRange"/>).</summary>
        public float MeleeReach { get; set; }
        /// <summary>Random extra damage on each blow, and what below half health adds to it and to the pace.</summary>
        public float MeleeSpread { get; set; }
        public float EnrageDamage { get; set; }
        public float EnrageSpeed { get; set; } = 1f;
        public bool IsEnraged => Health < MaxHealth * 0.5f;

        // Hit shapes at model scale 1 (0 or zero: the defaults). The head, or a weak point, may sit inside the body.
        public float BodyRadius { get; set; }
        public float BodyHeight { get; set; }
        public Vector3 HeadAt { get; set; }
        public float HeadRadius { get; set; }

        /// <summary>A body built in code instead of <see cref="ModelPath"/>, facing +Z as the models do.</summary>
        public Func<EnemyRig, Node3D> VisualFactory { get; set; }

        // Bolts: a walker's volley (VolleyCount > 0), a marksman's shot (CastWindup, CastCooldown, ShootRange)
        public int VolleyCount { get; set; }
        public int EnragedVolley { get; set; }
        public float CastWindup { get; set; } = 0.9f;
        public float CastCooldown { get; set; } = 2.6f;
        public float StandoffDistance { get; set; } = 7f;
        /// <summary>Origin, aim point and how many bolts leave.</summary>
        public Action<EnemyRig, Vector3, Vector3, int> OnBolts { get; set; }
        public Action<EnemyRig> OnShotCharge { get; set; }
        public Action<EnemyRig> OnMeleeBegin { get; set; }
        /// <summary>Raised when it catches sight of its target, at most once every <see cref="SpottedEvery"/> seconds (0: never).</summary>
        public Action<EnemyRig> OnSpotted { get; set; }
        public float SpottedEvery { get; set; }

        // What bodies built in code animate from
        public float LungeTime => _lungeT;
        public bool IsStriking => _strikeTimer >= 0f || _castT >= 0f;
        public float ShotCharge => _shotCharging ? 1f - _shotTimer / MathF.Max(0.01f, CastWindup) : 0f;
        public float ShotRecovered => !_shotCharging && _shotTimer > 0f ? 1f - _shotTimer / ShotRecovery : 1f;
        public float HitPulse => _hitRecoil;
        public float Phase { get; private set; }

        public const float LungeWindup = 0.55f, LungeContact = 0.71f, LungeDuration = 1.13f;
        public const float RingRadius = 7f;
        private const float LungeTravel = 0.85f, LungeReach = 1.2f, ShotRecovery = 0.66f;
        public float VisualTintR { get; set; } = 1f;
        public float VisualTintG { get; set; } = 1f;
        public float VisualTintB { get; set; } = 1f;
        public Color GlowColor { get; set; } = new Color(0.95f, 0.35f, 0.18f);
        public Vector2 HomeMinXZ { get; set; }
        public Vector2 HomeMaxXZ { get; set; }
        public bool HasHomeBounds { get; set; } = false;

        // Gunman parameters (when Behavior == Gunman or CanShoot == true)
        public float GunNearDist { get; set; } = 8f;
        public float GunFarDist { get; set; } = 28f;
        public float GunWindup { get; set; } = 0.65f;
        public float GunRest { get; set; } = 1.6f;
        public float GunDamage { get; set; } = 7f;
        public int GunBurstCount { get; set; } = 1;
        public float GunBurstGap { get; set; } = 0.1f;
        /// <summary>Rounds before the shooter must stop and reload; 0 never.</summary>
        public int GunMagazine { get; set; }
        /// <summary>The game's eyes for a gunman: how long the target has been in sight, below zero when it is not. Without it, a plain line of sight.</summary>
        public Func<float> GunSeenFor { get; set; }
        public Action<EnemyRig> OnGunAim { get; set; }
        public Action<EnemyRig> OnGunReload { get; set; }
        private const float GunReloadSeconds = 2.2f;

        public float Health { get; private set; }
        public bool IsDead => Health <= 0f;
        public bool IsAwake { get; private set; }
        public bool IsDormant { get; private set; } = true;
        public bool IsWatched { get; private set; }
        public bool IsCorroded => Ill.Corroded;
        public float FarTime { get; set; } = 0f;
        public float SlowMultiplier => Ill.Pace;
        /// <summary>Fire, blood, acid, shock and cold on this body.</summary>
        public Afflictions Ill { get; } = new();
        public Vector3 AimPoint => GlobalPosition + Vector3.Up * (IsFlying ? 0.25f : 1.15f);
        /// <summary>The middle of the head's hit sphere.</summary>
        public Vector3 HeadPoint => GlobalTransform * _headCentre;

        public Func<Vector3> GetTargetPosition { get; set; }
        public Func<Vector3> GetViewerPosition { get; set; }
        public Func<Vector3> GetViewerForward { get; set; }
        /// <summary>Several players: whether anyone at all is looking (replaces the one viewer above).</summary>
        public Func<EnemyRig, bool> WatchedByAnyone { get; set; }
        public Func<Vector3, Vector3, bool> CheckLineOfSight { get; set; }
        public Func<EnemyRig, bool> CanTakeFireTurn { get; set; }
        public Action<EnemyRig> ReleaseFireTurn { get; set; }
        public Action<EnemyRig> OnWoken { get; set; }
        public Action<EnemyRig, float, bool, Vector3> OnDamaged { get; set; }
        public Action<EnemyRig> OnKilled { get; set; }
        public bool KilledByHeadshot { get; private set; }
        public bool KilledByBlast { get; private set; }
        /// <summary>Set while a spell strikes, so that the kill can be told apart.</summary>
        public bool MagicBlow { get; set; }
        /// <summary>Killed by a spell, or by the fire, blood or acid one left behind.</summary>
        public bool KilledByMagic { get; private set; }
        /// <summary>It burst by itself next to its quarry: nobody's kill.</summary>
        public bool BurstOnItsOwn { get; set; }
        /// <summary>The blow being told about is no hit (fire, bleeding, a drain): nothing to flinch at, nothing to pay.</summary>
        public bool DamageOverTime { get; private set; }
        /// <summary>The attacker who struck last (the game's own id), -1 when nobody's blow is known.</summary>
        public int LastHitBy { get; set; } = -1;
        /// <summary>While it says yes, any hit kills (the insta-kill power-up).</summary>
        public Func<bool> OneShot { get; set; }
        public Action<float> OnAttackHit { get; set; }
        public Action<EnemyRig, Vector3, Vector3, float> OnRangedShot { get; set; }
        public Action<EnemyRig, Vector3> OnPlagueBurst { get; set; }
        public Action<EnemyRig, Vector3> OnBossSummon { get; set; }
        public Action<EnemyRig, Vector3, float> OnBossRingWave { get; set; }
        public Action<EnemyRig> OnBossEnrage { get; set; }
        public Action<EnemyRig, Vector3> OnBossRingStart { get; set; }
        public Func<EnemyRig, bool> CanBeginMelee { get; set; }
        public bool IsSwinging => _meleeLock > 0f;
        /// <summary>When set on the current blow (e.g. motorbike roadkill), revivers cannot get back up.</summary>
        public bool FinalBlow { get; set; }
        public string ModelPath { get; set; } = "";
        /// <summary>Changes to the model once it is in the tree (costume, accessories).</summary>
        public Action<Node3D> DressVisual { get; set; }
        /// <summary>The file with the blow of a creature that has clips of its own.</summary>
        public string MeleeClipPath { get; set; } = "";
        /// <summary>How fast the clips play (the abbot is slower).</summary>
        public float ClipPace { get; set; } = 1f;
        /// <summary>The weapon in a person's hands.</summary>
        public string WeaponId { get; set; } = "";

        private Node3D _visualRoot;
        private CreatureClips _clips;
        private HumanPose _pose;
        private float _strikeTimer = -1f;
        private bool _animatedDeath;
        private NavigationAgent3D _navAgent;
        private uint _navLayers = 1;

        /// <summary>Which walkable meshes it finds its way on.</summary>
        public uint NavigationLayers
        {
            get => _navLayers;
            set
            {
                if (_navLayers == value) return;
                _navLayers = value;
                if (_navAgent != null) _navAgent.NavigationLayers = value;
            }
        }
        private MeshInstance3D _bodyMesh;
        private MeshInstance3D _ringTelegraph;
        private MeshInstance3D _ringTelegraphOuter;
        private StandardMaterial3D _mat;
        private StandardMaterial3D _flashMat;
        // shared by every enemy: materials made per enemy are garbage for the finalizer, which races the engine
        private static StandardMaterial3D _flashShared, _tracerMat, _ringMat, _ringOuterMat;
        private static TorusMesh _ringTorus;
        private static BoxMesh _tracerMesh;
        private static readonly Dictionary<(Material, Color), Material> Tinted = new();
        private readonly List<(MeshInstance3D mesh, int surface, Material original)> _flashSurfaces = new();
        private readonly Color _baseColor = new Color(0.58f, 0.22f, 0.18f);

        private float _flashTimer = 0f;
        private float _hitRecoil = 0f;
        private float _attackCooldown = 0f;
        private float _gaitPhase = 0f;
        private float _deathTimer = 0f;
        private bool _dying = false;
        private Vector3 _deathVel = Vector3.Zero;
        private Vector3 _deathSpinAxis = Vector3.Right;
        private Vector3 _homePos;
        private Vector3 _patrolGoal;
        private float _patrolWait = 1f;
        private float _repathTimer = 0f;

        // Blows, lunges and bolts
        private float _meleeLock, _meleeAdvance;
        private float _lungeT = -1f, _lungeTravel;
        private Vector3 _lungeDir = Vector3.Forward;
        private float _shotTimer;
        private bool _shotCharging;
        private Vector3 _shotAim = Vector3.Forward;
        private float _castT = -1f;
        private MeshInstance3D _castOrb;
        private float _seesTimer, _spottedTimer, _age, _centreY = 0.45f, _floorY = float.NegativeInfinity;
        private bool _sees, _hadSight;
        private Vector3 _headCentre = new(0f, 1.58f, 0f);
        private float _headRadius = 0.20f;
        private static StandardMaterial3D _orbMat;
        private static SphereMesh _orbMesh;

        // Variant & gunman runtime state
        private float _leapCooldown;
        private float _leapTimer = -1f;
        private Vector3 _leapDir = Vector3.Forward;
        private float _watchTimer = 0f;
        private bool _bursted = false;
        private float _gunTimer = 0.6f;
        private int _gunState = 0; // 0 ready, 1 windup, 2 firing
        private int _burstLeft = 0;
        private float _burstGapTimer = 0f;
        private int _roundsFired;
        private float _shaken;
        private float _bossRingCd = 6f;
        private float _bossRingTelegraph = -1f;
        private float _bossVolleyCd = 4f;
        private float _bossSummonCd = 14f;
        private bool _bossEnraged = false;

        private AfflictionLook _look;
        private Vector3 _push;
        private float _bodyRadius, _bodyHeight;

        public override void _Ready()
        {
            // it moves on the physics step: drawn between its last two steps it glides at any frame rate, as it did
            // in Unity where it moved every frame (the tree must have interpolation on; reset below, once built)
            PhysicsInterpolationMode = PhysicsInterpolationModeEnum.On;
            Health = MaxHealth;
            _homePos = GlobalPosition;
            _patrolGoal = _homePos;

            // Shape 0: body capsule; Shape 1: head sphere (mostly inside it: see RayCrossesHead)
            float tall = MathF.Max(0.1f, ModelScale), wide = MathF.Min(tall, 1.3f);
            float radius = (BodyRadius > 0f ? BodyRadius : IsFlying ? 0.42f : 0.38f) * wide;
            float height = MathF.Max(2f * radius, (BodyHeight > 0f ? BodyHeight : IsFlying ? 0.9f : 1.72f) * tall);
            _centreY = height * 0.5f;
            _bodyRadius = radius;
            _bodyHeight = height;
            _headCentre = (HeadAt != Vector3.Zero ? HeadAt : new Vector3(0f, IsFlying ? 0.48f : 1.58f, 0f)) * tall;
            _headRadius = (HeadRadius > 0f ? HeadRadius : IsFlying ? 0.28f : 0.20f) * wide;
            AddChild(new CollisionShape3D
            {
                Name = "BodyCollider",
                Shape = new CapsuleShape3D { Radius = radius, Height = height },
                Position = new Vector3(0f, _centreY, 0f)
            });
            AddChild(new CollisionShape3D
            {
                Name = "HeadCollider",
                Shape = new SphereShape3D { Radius = _headRadius },
                Position = _headCentre
            });
            Phase = GD.Randf() * 10f;
            SetUpPack();
            _leapCooldown = GD.Randf() * 0.35f;

            _visualRoot = new Node3D { Name = "VisualRoot", Scale = Handedness.Mirror };
            AddChild(_visualRoot);

            _navAgent = new NavigationAgent3D
            {
                Name = "NavAgent",
                PathDesiredDistance = 1.2f,
                TargetDesiredDistance = 1.6f,
                PathHeightOffset = IsFlying ? -1.2f : 0f, // flyers tick off the path's points from up there
                NavigationLayers = _navLayers,
                AvoidanceEnabled = false
            };
            AddChild(_navAgent);

            _flashMat = _flashShared ??= new StandardMaterial3D
            {
                AlbedoColor = Colors.White,
                EmissionEnabled = true,
                Emission = Colors.White,
                EmissionEnergyMultiplier = 2.0f
            };

            Node3D built = VisualFactory?.Invoke(this);
            Node3D visual = built ?? AssetLoader.InstantiateOrFallback(ModelPath, () =>
            {
                _mat = new StandardMaterial3D
                {
                    AlbedoColor = new Color(_baseColor.R * VisualTintR, _baseColor.G * VisualTintG, _baseColor.B * VisualTintB),
                    Roughness = 0.78f
                };
                _bodyMesh = new MeshInstance3D
                {
                    Name = "Body",
                    Mesh = IsFlying
                        ? new SphereMesh { Radius = 0.40f, Height = 0.80f }
                        : new CapsuleMesh { Radius = 0.36f, Height = 1.70f },
                    MaterialOverride = _mat,
                    Position = new Vector3(0f, IsFlying ? 0.45f : 0.85f, 0f)
                };
                return _bodyMesh;
            });

            if (MathF.Abs(ModelScale - 1f) > 0.01f)
                visual.Scale = Vector3.One * ModelScale;

            // the models face +Z, the body walks along -Z
            if (built != null || ResourceLoader.Exists(ModelPath)) visual.RotateY(Mathf.Pi);
            _visualRoot.AddChild(visual);
            DressVisual?.Invoke(visual);
            CacheAndTintVisuals(visual);
            _clips = CreatureClips.For(visual, MeleeClipPath, ClipPace);
            if (_clips == null)
            {
                _pose = HumanPose.For(visual);
                _pose?.Carry(WeaponId);
                _pose?.Step(0f, false, 0f);
            }
            ResetPhysicsInterpolation();   // born where it stands, not sliding in from the last place drawn
        }

        private void CacheAndTintVisuals(Node node)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
            {
                _flashMeshes.Add(mi);
                bool tinted = MathF.Abs(VisualTintR - 1f) > 0.02f || MathF.Abs(VisualTintG - 1f) > 0.02f || MathF.Abs(VisualTintB - 1f) > 0.02f;
                int count = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < count; s++)
                {
                    Material orig = mi.GetActiveMaterial(s);
                    if (tinted && orig != _mat && orig is StandardMaterial3D std)
                    {
                        var tint = new Color(VisualTintR, VisualTintG, VisualTintB);
                        if (!Tinted.TryGetValue((std, tint), out Material shared))
                        {
                            var copy = (StandardMaterial3D)std.Duplicate();
                            copy.AlbedoColor = new Color(copy.AlbedoColor.R * tint.R, copy.AlbedoColor.G * tint.G, copy.AlbedoColor.B * tint.B, copy.AlbedoColor.A);
                            Tinted[(std, tint)] = shared = copy;
                        }
                        mi.SetSurfaceOverrideMaterial(s, shared);
                        orig = shared;
                    }
                    _flashSurfaces.Add((mi, s, orig));
                }
            }
            foreach (Node child in node.GetChildren())
                CacheAndTintVisuals(child);
        }

        /// <summary>Whether a shot that reached this body at <paramref name="from"/> going <paramref name="dir"/> (a unit vector) also
        /// crosses the head: the head sits inside the body's capsule, so the capsule is what a ray meets first.</summary>
        public bool RayCrossesHead(Vector3 from, Vector3 dir) => RayMeetsSphere(from, dir, GlobalTransform * _headCentre, _headRadius + 0.01f);

        public static bool RayMeetsSphere(Vector3 from, Vector3 dir, Vector3 centre, float radius)
        {
            Vector3 m = from - centre;
            float outside = m.LengthSquared() - radius * radius;
            if (outside <= 0f) return true;
            float towards = m.Dot(dir);
            return towards < 0f && towards * towards >= outside;
        }

        public void SetDormant(bool dormant)
        {
            IsDormant = dormant;
            IsAwake = !dormant;
            FarTime = 0f;
            if (dormant) EndLeap();
        }

        public void WakeUp(bool notify = true)
        {
            if (_dying || !IsDormant) return;
            IsDormant = false;
            IsAwake = true;
            FarTime = 0f;
            if (notify) OnWoken?.Invoke(this);
        }

        public void Doze()
        {
            if (_dying || IsBoss) return;
            IsDormant = true;
            IsAwake = false;
            FarTime = 0f;
            EndLeap();
            _gunState = 0;
            ReleaseFireTurn?.Invoke(this);
        }

        public void SetHomeBounds(Vector2 minXZ, Vector2 maxXZ)
        {
            HomeMinXZ = minXZ;
            HomeMaxXZ = maxXZ;
            HasHomeBounds = true;
        }

        public void ApplyBurn(float dps, float duration) { Ill.Burn(dps, duration); Mark(); }
        public void ApplyBleed(float dps, float duration) { Ill.Bleed(dps, duration); Mark(); }
        public void ApplyCorrosion(float duration) { Ill.Corrode(duration); Mark(); }
        public void ApplyStun(float duration) => Ill.Stun(duration);
        public void ApplySlow(float amount, float duration) => Ill.Slow(amount, duration);
        public void ApplyChill(float amount, float slowFor, float freeze) { Ill.Chill(amount, slowFor, freeze); Mark(); }

        private void Mark() => _look ??= AfflictionLook.Attach(this, Ill, _visualRoot, _centreY);

        /// <summary>Moved along with what it stands on (a ship that sails and turns): the body, where it rests and walks to,
        /// the bounds of its home and, if it is falling dead, the floor it falls to.</summary>
        public void Carry(Transform3D move)
        {
            Vector3 was = GlobalPosition;
            GlobalPosition = move * was;
            _homePos = move * _homePos;
            _patrolGoal = move * _patrolGoal;
            if (_dying && !float.IsInfinity(_floorY)) _floorY += GlobalPosition.Y - was.Y;
            if (!HasHomeBounds) return;
            var middle = new Vector3((HomeMinXZ.X + HomeMaxXZ.X) * 0.5f, was.Y, (HomeMinXZ.Y + HomeMaxXZ.Y) * 0.5f);
            Vector3 d = move * middle - middle;
            HomeMinXZ += new Vector2(d.X, d.Z);
            HomeMaxXZ += new Vector2(d.X, d.Z);
        }

        /// <summary>Shoves it along: it slides on and soon stops.</summary>
        public void Push(Vector3 velocity)
        {
            if (!_dying) _push += velocity;
        }

        /// <summary>The body as a flying bolt meets it: an upright segment and its radius.</summary>
        public void BodySegment(out Vector3 bottom, out Vector3 top, out float radius)
        {
            radius = _bodyRadius;
            Vector3 feet = GlobalPosition;
            bottom = feet + Vector3.Up * MathF.Min(0.3f, _centreY);
            top = feet + Vector3.Up * MathF.Max(MathF.Min(0.3f, _centreY), _bodyHeight - 0.25f);
        }

        /// <summary>Damage that is no blow (fire, bleeding, a drain): no flinch and no flash.</summary>
        public void TakeQuiet(float amount)
        {
            bool was = DamageOverTime;
            DamageOverTime = true;
            Hurt(amount, false, AimPoint, Vector3.Zero, false, DamageResistance);
            DamageOverTime = was;
        }

        public void TakeDamage(float amount)
        {
            TakeDamage(amount, isHeadshot: false, GlobalPosition + Vector3.Up, -Transform.Basis.Z, isBlast: false);
        }

        /// <summary>A blade's blow: a stone body barely chips (<see cref="MeleeResistance"/>).</summary>
        public void TakeMelee(float amount, Vector3 hitPoint, Vector3 hitDir)
        {
            _bladeBlow = true;
            Hurt(amount, false, hitPoint, hitDir, false, MeleeResistance > 0f ? MeleeResistance : DamageResistance);
            _bladeBlow = false;
        }

        public void TakeDamage(float amount, bool isHeadshot, Vector3 hitPoint, Vector3 hitDir, bool isBlast = false) =>
            Hurt(amount, isHeadshot, hitPoint, hitDir, isBlast, DamageResistance);

        private void Hurt(float amount, bool isHeadshot, Vector3 hitPoint, Vector3 hitDir, bool isBlast, float resistance)
        {
            if (_dying) return;
            if (Buried && !isBlast) return;   // under the ground only a blast reaches it
            if (IsDormant) WakeUp();
            if (Behavior == EnemyBehaviorKind.Hauler && Hauling) _provoked = true;
            if (FinishFallen(amount, isHeadshot, hitPoint, hitDir, isBlast)) return;

            float scale = resistance * (Ill.Corroded ? 1.30f : 1f);
            float dmg = amount * scale;
            if (OneShot != null && OneShot()) dmg = MathF.Max(dmg, Health + 1f);

            Health = MathF.Max(0f, Health - dmg);
            if (!DamageOverTime)
            {
                if (Health > 0f && !IsBoss && Behavior != EnemyBehaviorKind.Statue && _clips != null && !_clips.Swinging)
                    _clips.Play("colpito");
                _flashTimer = FlashSeconds;
                _hitRecoil = 1.0f;
                Flinch(hitDir);
                ShowFlash(0);

                // Shaken aim slows gunman volley & triggers tactical evade sidestep
                _shaken = 1f;
                if (Health > 0f) OnHitEvade();
                if (Behavior == EnemyBehaviorKind.Gunman && _gunState == 1)
                    _gunTimer += 0.15f;
            }

            if (Health <= 0f && TryFallApart(isHeadshot, isBlast))
            {
                OnDamaged?.Invoke(this, dmg, isHeadshot, hitPoint);
                return;
            }

            OnDamaged?.Invoke(this, dmg, isHeadshot, hitPoint);

            if (Health <= 0f)
            {
                KilledByHeadshot = isHeadshot;
                KilledByBlast = isBlast;
                KilledByMagic = MagicBlow || DamageOverTime;
                Die(hitDir, dmg, isBlast);
            }
        }

        private void Die(Vector3 hitDir, float lastDmg, bool isBlast)
        {
            if (_dying) return;
            _dying = true;
            _deathTimer = 2.6f;
            _strikeTimer = -1f;
            _lungeT = _castT = -1f;
            _shotCharging = false;
            _shotTimer = 0f;
            HideCastOrb();
            // a thrown body rests on the ground below it instead of falling through
            using (var down = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.5f, GlobalPosition + Vector3.Down * 30f))
            {
                down.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
                var under = GetWorld3D().DirectSpaceState.IntersectRay(down);
                _floorY = under.Count > 0 ? under["position"].AsVector3().Y : float.NegativeInfinity;
            }
            // the fall of the clip; a blast still throws the body
            if (_clips != null && _clips.Dies && !isBlast)
            {
                _animatedDeath = true;
                _deathTimer = 3.4f;
                _visualRoot.Position = Vector3.Zero;
                _visualRoot.Rotation = Vector3.Zero;
                _clips.Play("morte");
            }
            EndLeap();
            _visualRoot.Scale = Handedness.Mirror;
            ReleaseFireTurn?.Invoke(this);

            if (Behavior == EnemyBehaviorKind.PlagueBurst && !_bursted)
            {
                _bursted = true;
                OnPlagueBurst?.Invoke(this, GlobalPosition + Vector3.Up);
            }
            if (Behavior == EnemyBehaviorKind.Bomber && !_bursted)
            {
                _bursted = true;
                OnBlast?.Invoke(this, AimPoint);
            }
            EndTricks();

            if (_ringTelegraph != null)
            {
                _ringTelegraph.QueueFree();
                _ringTelegraph = null;
            }
            if (_ringTelegraphOuter != null)
            {
                _ringTelegraphOuter.QueueFree();
                _ringTelegraphOuter = null;
            }

            CollisionLayer = 0;
            CollisionMask = 0;

            Vector3 flat = new Vector3(hitDir.X, 0f, hitDir.Z);
            Vector3 dir = flat.LengthSquared() > 0.001f ? flat.Normalized() : -Transform.Basis.Z;
            float impulse = isBlast ? 7.5f : Math.Clamp(1.8f + lastDmg * 0.04f, 2f, 8f);
            _deathVel = dir * impulse + Vector3.Up * (isBlast ? 4.8f : 1.8f);
            // the top of the body goes the way it was thrown: the axis in the rig's own frame, where the visual turns
            Vector3 thrown = GlobalTransform.Basis.Orthonormalized().Transposed() * dir;
            _deathSpinAxis = Vector3.Up.Cross(new Vector3(thrown.X, 0f, thrown.Z));
            _deathSpinAxis = _deathSpinAxis.LengthSquared() > 1e-4f ? _deathSpinAxis.Normalized() : Vector3.Right;

            OnKilled?.Invoke(this);
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;

            if (_dying)
            {
                _deathTimer -= dt;
                TickFlash(dt);
                if (_animatedDeath)
                {
                    if (_deathTimer < 2.65f) Landed(2.5f);   // the clip's fall has reached the ground
                    if (_deathTimer < 0.9f) GlobalPosition += Vector3.Down * (0.65f * dt);
                }
                else if (_deathTimer > 0.9f)
                {
                    _deathVel.Y -= Gravity * dt;
                    GlobalPosition += _deathVel * dt;
                    if (GlobalPosition.Y < _floorY)
                    {
                        GlobalPosition = new Vector3(GlobalPosition.X, _floorY, GlobalPosition.Z);
                        if (_deathVel.Y < 0f) Landed(-_deathVel.Y);
                        _deathVel = new Vector3(_deathVel.X, 0f, _deathVel.Z);
                    }
                    _deathVel.X *= MathF.Exp(-4f * dt);
                    _deathVel.Z *= MathF.Exp(-4f * dt);
                    float fallT = Math.Clamp((2.6f - _deathTimer) / 0.42f, 0f, 1f);
                    _visualRoot.Rotation = _deathSpinAxis * (fallT * DeathTopple);
                }
                else
                {
                    // Corpse sink
                    GlobalPosition += Vector3.Down * (0.65f * dt);
                }
                if (_deathTimer <= 0f) QueueFree();
                return;
            }

            TickFlash(dt);

            if (_hitRecoil > 0f) _hitRecoil = Mathf.MoveToward(_hitRecoil, 0f, dt * 6f);
            if (_evadeTimer > 0f) _evadeTimer = MathF.Max(0f, _evadeTimer - dt);
            if (_attackCooldown > 0f) _attackCooldown -= dt;
            if (_meleeLock > 0f) _meleeLock -= dt;
            _age += dt;

            float due = Ill.Tick(dt);
            if (due > 0f) TakeQuiet(due);
            if (_dying) return;
            if (_push.LengthSquared() > 0.01f)
            {
                // a slide of its own, so that it follows the ground and stops at walls without bending the walk below
                Vector3 walking = Velocity;
                Velocity = _push;
                MoveAndSlide();
                Velocity = walking;
                _push = _push.MoveToward(Vector3.Zero, 26f * dt);
            }
            else _push = Vector3.Zero;
            if (Ill.Held)
            {
                _clips?.Freeze();
                Velocity = new Vector3(0f, IsFlying ? 0f : IsOnFloor() ? 0f : Velocity.Y - Gravity * dt, 0f);
                MoveAndSlide();
                return;
            }

            Vector3 vel = Velocity;
            if (!IsFlying && !IsOnFloor()) vel.Y -= Gravity * dt;

            Vector3 target = GetTargetPosition != null ? GetTargetPosition() : _homePos;
            Vector3 toTarget = target - GlobalPosition;
            Vector3 flatToTarget = new Vector3(toTarget.X, 0f, toTarget.Z);
            float dist = flatToTarget.Length();

            if (!IsAwake && dist <= AggroRange) WakeUp();
            if (IsAwake) TrackQuarry(target, dt);
            else _quarryKnown = false;

            if (_strikeTimer >= 0f) StepStrike(dt, toTarget, flatToTarget, dist);

            // Statue freezes when watched
            if (Behavior == EnemyBehaviorKind.Statue && IsAwake)
            {
                _watchTimer -= dt;
                if (_watchTimer <= 0f)
                {
                    _watchTimer = 0.08f;
                    IsWatched = EvaluateWatched();
                }
                if (IsWatched)
                {
                    _clips?.Freeze();
                    Velocity = new Vector3(0f, IsFlying ? 0f : vel.Y, 0f);
                    MoveAndSlide();
                    return;
                }
            }

            // Plague enemy bursts near player
            if (Behavior == EnemyBehaviorKind.PlagueBurst && IsAwake && !_bursted && dist < 1.9f && MathF.Abs(toTarget.Y) < 1.5f
                && (CheckLineOfSight == null || CheckLineOfSight(GlobalPosition + Vector3.Up * 1.2f, target + Vector3.Up * 1.1f)))
            {
                _bursted = true;
                BurstOnItsOwn = true;
                OnPlagueBurst?.Invoke(this, GlobalPosition + Vector3.Up);
                Die(-flatToTarget, 0f, true);
                return;
            }

            // Boss abilities (Cardinale)
            if (Behavior == EnemyBehaviorKind.BossCaster && IsAwake)
                TickBossAbilities(dt, target, dist);

            float effSpeed = MoveSpeed * SlowMultiplier * (IsEnraged ? EnrageSpeed : 1f);

            if (SpottedEvery > 0f)
            {
                _spottedTimer -= dt;
                bool sight = IsAwake && Sees(GlobalPosition + Vector3.Up * 1.6f * ModelScale, target + Vector3.Up * 1.2f, dt);
                if (sight && !_hadSight && _spottedTimer <= 0f)
                {
                    _spottedTimer = SpottedEvery;
                    OnSpotted?.Invoke(this);
                }
                _hadSight = sight;
            }

            if (!IsAwake || IsDormant)
            {
                // Dormant patrol around home area (the buried bones wait where they lie; the swimmer patrols under the sand;
                // a hauler keeps hauling)
                if (Behavior == EnemyBehaviorKind.Hauler && Hauling)
                    StepHauler(dt, ref vel, toTarget, float.MaxValue, effSpeed);
                else if (Behavior == EnemyBehaviorKind.Reviver)
                {
                    vel.X = vel.Z = 0f;
                    SetBuried(_emerge < 0f);
                }
                else
                {
                    if (Behavior == EnemyBehaviorKind.Burrower) SetBuried(true);
                    StepDormantPatrol(dt, ref vel, effSpeed * 0.42f);
                }
            }
            else if (StepTrick(dt, ref vel, target, toTarget, flatToTarget, dist, effSpeed))
            {
                if (_dying) return;
            }
            else if (IsFlying)
            {
                StepFlyer(dt, ref vel, target, flatToTarget, dist, effSpeed);
            }
            else if (_castT >= 0f)
            {
                StepCast(dt, ref vel, target, flatToTarget);
            }
            else if (Behavior == EnemyBehaviorKind.Leaper && StepLeaper(dt, ref vel, target, flatToTarget, dist))
            {
                // Leaping forward
            }
            else if (_meleeLock > 0f || (_clips != null && _clips.Swinging))
            {
                // rooted until the blow or the cast is over; the direction of a blow is committed when it starts
                vel.X = 0f;
                vel.Z = 0f;
                if (_meleeLock <= 0f && flatToTarget.LengthSquared() > 0.001f)
                    FaceDirection(flatToTarget.Normalized(), dt * 6f);
            }
            else if ((CanShoot || Behavior == EnemyBehaviorKind.Gunman) && dist <= ShootRange)
            {
                StepGunman(dt, ref vel, target, flatToTarget, dist, effSpeed);
            }
            else
            {
                float reach = MeleeReach > 0f ? MeleeReach : AttackRange;
                Vector3 toward = dist > 0.01f ? flatToTarget / dist : -Basis.Z;
                bool waiting = _unreachable && new Vector2(_pathEnd.X - GlobalPosition.X, _pathEnd.Z - GlobalPosition.Z).Length() < 1.5f;
                if (dist > AttackRange && !waiting)
                {
                    // the last few metres to a quarry in sight are rushed
                    bool rush = dist < 6f && !IsBoss && Behavior is EnemyBehaviorKind.Walker or EnemyBehaviorKind.Leaper or EnemyBehaviorKind.Caster
                        or EnemyBehaviorKind.Boarder or EnemyBehaviorKind.Bomber
                        && Sees(GlobalPosition + Vector3.Up * 1.4f * ModelScale, target + Vector3.Up * 1.1f, dt);
                    float pace = effSpeed * (rush ? RushPace : 1f);
                    Vector3 moveDir = Chase(_unreachable ? target : Lead(target, dist, pace), target, dt, out bool open);
                    moveDir = Crowd(Flank(moveDir, dist, open), target, dist, goRound: true);
                    vel.X = moveDir.X * pace;
                    vel.Z = moveDir.Z * pace;
                    FaceDirection(moveDir, dt * 8f);
                }
                else
                {
                    // in reach (or under a quarry it cannot get to): circle the quarry while waiting for a melee slot or cooldown
                    if (waiting)
                    {
                        Chase(target, target, dt, out _);
                        Vector3 elbows = Elbows();
                        float shove = elbows.LengthSquared() > 0.04f ? effSpeed * 0.6f : 0f;
                        vel.X = elbows.X * shove;
                        vel.Z = elbows.Z * shove;
                    }
                    else
                    {
                        Vector3 orbit = CircleQuarry(toward, dist, effSpeed);
                        vel.X = orbit.X;
                        vel.Z = orbit.Z;
                    }
                    FaceDirection(toward, dt * 10f);
                }
                if (_attackCooldown <= 0f && MeleeDamage > 0f && dist < reach && MathF.Abs(toTarget.Y) < 1.5f && (-Basis.Z).Dot(toward) >= 0.57f
                    && (CanBeginMelee == null || CanBeginMelee(this)))
                    BeginMelee(dist);
                else if (_attackCooldown <= 0f && VolleyCount > 0 && dist > 3f && dist < 26f
                    && Sees(GlobalPosition + Vector3.Up * 1.6f * ModelScale, target + Vector3.Up * 1.2f, dt))
                    BeginCast();
            }

            if (!IsFlying && IsOnFloor())
                vel = Steer(vel, dt, Behavior == EnemyBehaviorKind.Hauler && Hauling ? HaulPlace : IsAwake && !IsDormant ? target : null);

            Velocity = vel;
            MoveAndSlide();

            // Procedural walk gait + hit recoil tilt
            float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
            if (_clips != null)
            {
                _clips.Move(horizSpeed / MathF.Max(0.1f, ModelScale));
                _visualRoot.Position = Vector3.Zero;
                _visualRoot.Rotation = FlinchTilt(0.12f) + LeapTilt();
                _visualRoot.Scale = Handedness.Mirror * LeapSquash();
                return;
            }
            _pose?.Step(horizSpeed, _gunState != 0, dt);
            if (horizSpeed > 0.25f) _gaitPhase += dt * horizSpeed * 2.2f;
            // a body built in code moves its own parts; flyers bob in their flight
            float bob = !IsFlying && VisualFactory == null && horizSpeed > 0.25f ? MathF.Abs(MathF.Sin(_gaitPhase)) * 0.08f : 0f;
            float sway = !IsFlying && VisualFactory == null && horizSpeed > 0.25f ? MathF.Sin(_gaitPhase) * 0.06f : 0f;
            _visualRoot.Position = new Vector3(0f, bob, 0f);
            _visualRoot.Rotation = (VisualFactory != null ? Vector3.Zero : FlinchTilt(0.22f)) + LeapTilt() + new Vector3(0f, 0f, sway);
            _visualRoot.Scale = Handedness.Mirror * LeapSquash();
        }

        /// <summary>The line of sight, looked at a few times a second.</summary>
        private bool Sees(Vector3 from, Vector3 to, float dt)
        {
            if ((_seesTimer -= dt) > 0f) return _sees;
            _seesTimer = 0.15f;
            return _sees = CheckLineOfSight == null || CheckLineOfSight(from, to);
        }

        private static float Smooth01(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        // ------------------------------------------------------------------ the walker's blow: windup, a step in, contact
        private void BeginMelee(float dist)
        {
            float rate = MathF.Max(0.1f, ClipPace);
            _attackCooldown = MeleeCooldown;
            _strikeTimer = StrikeDuration = 0.6f / rate;
            _strikesLeft = Math.Max(0, Strikes - 1);
            _meleeLock = 38f / 30f / rate + 0.05f + _strikesLeft * StrikeGap;
            _meleeAdvance = Math.Min(0.36f, Math.Max(0f, dist - 0.95f));
            SwingCount++;
            _clips?.Play("mischia");
            OnMeleeBegin?.Invoke(this);
        }

        private void StepStrike(float dt, Vector3 toTarget, Vector3 flatToTarget, float dist)
        {
            float before = _strikeTimer;
            _strikeTimer -= dt;
            float window = 0.18f / MathF.Max(0.1f, ClipPace);
            float step = _meleeAdvance * (Smooth01((window - _strikeTimer) / window) - Smooth01((window - before) / window));
            if (step > 0f) MoveAndCollide(new Vector3(-Basis.Z.X, 0f, -Basis.Z.Z).Normalized() * step);
            // the blow lands when the staff comes down, on whoever is still there and in front
            float reach = MeleeReach > 0f ? MeleeReach : AttackRange;
            if (_strikeTimer < 0f && dist <= reach + 0.1f && MathF.Abs(toTarget.Y) < 1.8f
                && (dist < 0.1f || (-Basis.Z).Dot(flatToTarget / dist) >= 0.57f))
                OnAttackHit?.Invoke(MeleeDamage + (IsEnraged ? EnrageDamage : 0f) + GD.Randf() * MeleeSpread);
            // the next strike of the same swing, a little step further in
            if (_strikeTimer < 0f && _strikesLeft > 0)
            {
                _strikesLeft--;
                _strikeTimer = StrikeDuration = StrikeGap;
                _meleeAdvance = Math.Min(0.25f, Math.Max(0f, dist - 0.95f));
                SwingCount++;
                OnMeleeBegin?.Invoke(this);
            }
        }

        // ------------------------------------------------------------------ the walker's volley
        private Vector3 CastTip => GlobalPosition + Vector3.Up * 2.0f * ModelScale - Basis.Z * 0.5f;

        private void BeginCast()
        {
            _castT = CastWindup;
            _attackCooldown = CastCooldown + GD.Randf() * 0.8f;
            _clips?.Play("attacco", 1.2f / MathF.Max(0.3f, CastWindup));
            _castOrb = new MeshInstance3D
            {
                Name = "CastOrb",
                Mesh = _orbMesh ??= new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 12, Rings = 6 },
                MaterialOverride = _orbMat ??= new StandardMaterial3D
                {
                    AlbedoColor = Colors.Black,
                    EmissionEnabled = true,
                    Emission = new Color(0.48f, 0.82f, 1f),
                    EmissionEnergyMultiplier = 3f
                }
            };
            AddChild(_castOrb);
            _castOrb.Position = new Vector3(0f, 2.0f * ModelScale, -0.5f);
            _castOrb.Scale = Vector3.One * 0.2f;
        }

        private void StepCast(float dt, ref Vector3 vel, Vector3 target, Vector3 flatToTarget)
        {
            _castT -= dt;
            vel.X = 0f;
            vel.Z = 0f;
            if (flatToTarget.LengthSquared() > 0.001f) FaceDirection(flatToTarget.Normalized(), dt * 6f);
            if (_castOrb != null) _castOrb.Scale = Vector3.One * (0.2f + 1.1f * Smooth01(1f - _castT / MathF.Max(0.01f, CastWindup)));
            if (_castT >= 0f) return;
            _castT = -1f;
            _meleeLock = 0.5f;
            HideCastOrb();
            OnBolts?.Invoke(this, CastTip, target + Vector3.Up * 1.2f, VolleyCount + (IsEnraged ? EnragedVolley : 0));
        }

        private void HideCastOrb()
        {
            _castOrb?.QueueFree();
            _castOrb = null;
        }

        // ------------------------------------------------------------------ flyers
        private void StepFlyer(float dt, ref Vector3 vel, Vector3 target, Vector3 flatToTarget, float dist, float speed)
        {
            Vector3 centre = GlobalPosition + Vector3.Up * _centreY;
            Vector3 chest = target + Vector3.Up * 1.2f;
            if (_lungeT >= 0f)
            {
                StepLunge(dt, ref vel, centre, chest);
                return;
            }
            bool sees = Sees(centre, chest, dt);
            bool marksman = Behavior == EnemyBehaviorKind.Marksman;
            if (marksman && StepShot(dt, ref vel, centre, chest, sees)) return;

            float bob = MathF.Sin(_age * 1.7f + Phase) * 0.22f;
            Vector3 goal;
            if (sees)
            {
                Vector3 away = centre - chest;
                away.Y = 0f;
                away = away.LengthSquared() > 0.01f ? away.Normalized() : Basis.Z;
                // close enough to lunge from, or far enough to aim from; each at a height of its own; a lookout circles
                // high until it is time to dive
                goal = marksman ? chest + away * StandoffDistance + Vector3.Up * (0.45f + bob)
                    : Circling(dt, sees, chest, bob, out Vector3 high) ? high
                    : chest + away * 1.55f + Vector3.Up * ((0.10f + Phase % 1f * 0.55f + bob) * 0.25f);
            }
            else
            {
                // round through the doors like everyone else, keeping height
                goal = centre + ComputeMoveDirection(target, flatToTarget, dist, dt) * 2f;
                goal.Y = target.Y + 2f + bob;
            }
            Vector3 to = goal - centre;
            float d = to.Length();
            Vector3 desired = d > 0.01f ? to / d * speed * Math.Clamp(d / 1.2f, 0f, 1f) : Vector3.Zero;
            desired += Elbows() * speed;   // a flock, not one bird inside another
            vel = vel.Lerp(desired, Math.Min(1f, 3f * dt));
            FaceDirection(sees ? chest - centre : desired, 1f - MathF.Exp(-4.5f * dt));

            if (!marksman && sees && (chest - centre).LengthSquared() < 4f && _attackCooldown <= 0f)
                BeginLunge(ref vel, chest - centre);
        }

        /// <summary>The lunge is committed: no homing once it starts, so a step aside dodges it.</summary>
        private void BeginLunge(ref Vector3 vel, Vector3 delta)
        {
            _lungeDir = delta.LengthSquared() > 0.01f ? delta.Normalized() : -Basis.Z;
            _lungeTravel = Math.Min(LungeTravel, Math.Max(0f, delta.Length() - 0.75f));
            _lungeT = 0f;
            _attackCooldown = MeleeCooldown;
            _diveFor = 0f;
            vel = Vector3.Zero;
            FaceDirection(_lungeDir, 1f);
            OnMeleeBegin?.Invoke(this);
        }

        private void StepLunge(float dt, ref Vector3 vel, Vector3 centre, Vector3 chest)
        {
            static float Curve(float t) => Smooth01((t - LungeWindup) / (LungeContact - LungeWindup));
            float before = _lungeT;
            _lungeT += dt;
            vel = dt > 0f ? _lungeDir * (_lungeTravel * (Curve(_lungeT) - Curve(before)) / dt) : Vector3.Zero;
            if (before < LungeContact && _lungeT >= LungeContact)
            {
                Vector3 delta = chest - centre - vel * dt;
                if (delta.Length() < LungeReach && (delta.LengthSquared() < 0.01f || _lungeDir.Dot(delta.Normalized()) >= 0.57f)
                    && (CheckLineOfSight == null || CheckLineOfSight(centre, chest)))
                    OnAttackHit?.Invoke(MeleeDamage + GD.Randf() * MeleeSpread);
            }
            if (_lungeT >= LungeDuration) _lungeT = -1f;
        }

        /// <summary>The marksman's charge and recovery; the aim is committed when the charge starts, so a sidestep or cover
        /// still defeats the shot.</summary>
        private bool StepShot(float dt, ref Vector3 vel, Vector3 centre, Vector3 chest, bool sees)
        {
            if (_shotTimer > 0f)
            {
                _shotTimer = MathF.Max(0f, _shotTimer - dt);
                if (_shotCharging && _shotTimer == 0f)
                {
                    Vector3 muzzle = centre + _shotAim * 0.46f;
                    OnBolts?.Invoke(this, muzzle, muzzle + _shotAim, 1);
                    _shotCharging = false;
                    _shotTimer = ShotRecovery;
                }
                vel = Vector3.Zero;
                FaceDirection(_shotAim, dt * 10f);
                return true;
            }
            Vector3 aim = chest - centre;
            float length = aim.Length();
            if (_attackCooldown > 0f || !sees || length > ShootRange || length < 0.3f) return false;
            aim /= length;
            var flat = new Vector3(aim.X, 0f, aim.Z);
            if (flat.LengthSquared() > 0.001f && (-Basis.Z).Dot(flat.Normalized()) < 0.96f) return false;
            _attackCooldown = CastCooldown + GD.Randf() * 0.65f;
            _shotAim = aim;
            _shotCharging = true;
            _shotTimer = CastWindup;
            vel = Vector3.Zero;
            OnShotCharge?.Invoke(this);
            return true;
        }

        private Vector3 ComputeMoveDirection(Vector3 target, Vector3 flatToTarget, float dist, float dt) => Chase(target, target, dt, out _);

        /// <summary>The way towards <paramref name="goal"/> (along the navigation's path where there is one), and whether
        /// that is the straight way (<paramref name="open"/>: nothing to go round). Whether <paramref name="quarry"/> can be
        /// reached at all is weighed as the path is asked for again.</summary>
        private Vector3 Chase(Vector3 goal, Vector3 quarry, float dt, out bool open)
        {
            var flat = new Vector3(goal.X - GlobalPosition.X, 0f, goal.Z - GlobalPosition.Z);
            float d = flat.Length();
            Vector3 straight = d > 0.01f ? flat / d : Vector3.Forward;
            Vector3 dir = straight;
            open = true;
            if (_navAgent != null && _navAgent.IsInsideTree())
            {
                _repathTimer -= dt;
                bool repath = _repathTimer <= 0f;
                if (repath)
                {
                    _repathTimer = 0.25f;
                    _navAgent.TargetPosition = goal;
                }
                if (!_navAgent.IsNavigationFinished())
                {
                    Vector3 next = _navAgent.GetNextPathPosition();
                    Vector3 toNext = new Vector3(next.X - GlobalPosition.X, 0f, next.Z - GlobalPosition.Z);
                    if (toNext.LengthSquared() > 0.04f)
                        dir = toNext.Normalized();
                }
                if (repath) WeighReach(goal, quarry);
                open = dir.Dot(straight) > 0.97f;
            }
            return dir;
        }

        /// <summary>The path ends well short of the quarry, or well below it (a roof, the top of a wall): the walker will
        /// wait at its end, looking up, instead of walking round and round for a way up that is not there.</summary>
        private void WeighReach(Vector3 goal, Vector3 quarry)
        {
            Vector3[] path = _navAgent.GetCurrentNavigationPath();
            if (path.Length == 0)
            {
                _unreachable = false;   // no map here: the straight way and Steer
                return;
            }
            if (path.Length < 2) return;   // standing at the end of it: as before
            _pathEnd = path[path.Length - 1];
            float shortBy = new Vector2(goal.X - _pathEnd.X, goal.Z - _pathEnd.Z).Length();
            _unreachable = quarry.Y - _pathEnd.Y > 1.6f || (shortBy > 2.5f && goal.DistanceSquaredTo(quarry) < 0.25f);
        }

        // ------------------------------------------------------------------ getting round what is in the way
        private bool _following;
        private float _side = 1f, _followTime, _followFrom, _lostTime, _stallTime;
        private Vector3 _heading, _stallAt;

        /// <summary>
        /// Rocks, trunks, walls and furniture are not all on the navigation map. A walker whose way is shut follows the
        /// edge of what shuts it, keeping it on the same hand, until the way opens somewhere nearer the goal than where
        /// it began, so that hollow corners are walked out of too; what is only knee high it hops over.
        /// </summary>
        private Vector3 Steer(Vector3 walk, float dt, Vector3? goal)
        {
            var flat = new Vector3(walk.X, 0f, walk.Z);
            float speed = flat.Length();
            if (speed < 0.3f)
            {
                _following = false;
                _stallTime = 0f;
                _stallAt = GlobalPosition;
                return walk;
            }
            Vector3 want = flat / speed;
            float left = goal.HasValue ? new Vector2(goal.Value.X - GlobalPosition.X, goal.Value.Z - GlobalPosition.Z).Length() : 0f;
            bool open = !Blocked(want, 0.3f);

            // wedged: less than a quarter of the way it should have gone
            bool wedged = false;
            _stallTime += dt;
            if (_stallTime >= 0.45f)
            {
                var gone = new Vector2(GlobalPosition.X - _stallAt.X, GlobalPosition.Z - _stallAt.Z);
                wedged = gone.Length() < speed * _stallTime * 0.25f;
                _stallTime = 0f;
                _stallAt = GlobalPosition;
            }

            if (!_following)
            {
                // wedged though the way looks open: a low step under the feet (and not just a crowd) is hopped
                if (open) return wedged && Blocked(want, 0.02f) ? Hop(walk) : walk;
                if (!Blocked(want, 1.1f)) return Hop(walk);
                float one = FirstOpen(want, 1f), other = FirstOpen(want, -1f);
                _side = one <= other ? 1f : -1f;
                _heading = want.Rotated(Vector3.Up, _side * Mathf.DegToRad(MathF.Min(one, other)));
                _following = true;
                _followTime = _lostTime = 0f;
                _followFrom = left;
            }
            else
            {
                _followTime += dt;
                // the edge is gone (nothing on that hand for a while), or the way is open again, nearer than before
                _lostTime = Blocked(_heading.Rotated(Vector3.Up, -_side * Mathf.Pi * 0.5f), 0.3f) ? 0f : _lostTime + dt;
                if (open && _followTime > 0.4f && (!goal.HasValue || left < _followFrom - 0.8f || _lostTime > 1.2f))
                {
                    _following = false;
                    return walk;
                }
                if (wedged || _followTime > 9f)   // stopped, or going the long way round: try the other one
                {
                    _side = -_side;
                    _heading = -_heading;
                    _followTime = 0f;
                    _followFrom = left;
                }
            }

            // toward the edge as fast as a body turns, away from it as far as it takes
            for (int i = 0; i < Turns.Length; i++)
            {
                float turn = i == 0 ? -240f * dt : Turns[i];
                Vector3 to = _heading.Rotated(Vector3.Up, _side * Mathf.DegToRad(turn));
                if (Blocked(to, 0.3f)) continue;
                _heading = to;
                break;
            }
            FaceDirection(_heading, dt * 16f);
            return new Vector3(_heading.X * speed, walk.Y, _heading.Z * speed);
        }

        private Vector3 Hop(Vector3 walk) => new Vector3(walk.X, MathF.Sqrt(2f * Gravity * 1.1f), walk.Z);

        // the first is the turn toward the edge, set by how long the frame was
        private static readonly float[] Turns = { 0f, 0f, 25f, 50f, 75f, 100f, 135f, 180f };

        // how far round, to that side, the first open heading is
        private float FirstOpen(Vector3 want, float side)
        {
            for (float a = 30f; a < 180f; a += 25f)
                if (!Blocked(want.Rotated(Vector3.Up, side * Mathf.DegToRad(a)), 0.3f)) return a + GD.Randf();
            return 180f + GD.Randf();
        }

        // is a stride that way stopped by something solid, `lift` above the feet? Whoever else walks does not count
        private bool Blocked(Vector3 dir, float lift)
        {
            Vector3 stride = dir;
            if (IsOnFloor()) stride = dir.Slide(GetFloorNormal()).Normalized();   // uphill is not a wall
            var from = GlobalTransform;
            from.Origin += Vector3.Up * lift;
            var hit = new KinematicCollision3D();
            if (!TestMove(from, stride * 0.75f, hit)) return false;
            return hit.GetCollider() is not CharacterBody3D && hit.GetNormal().Y < 0.7f;
        }

        private void StepDormantPatrol(float dt, ref Vector3 vel, float speed)
        {
            _patrolWait -= dt;
            Vector3 toGoal = _patrolGoal - GlobalPosition;
            toGoal.Y = 0f;
            if (toGoal.LengthSquared() < 0.6f || _patrolWait <= -6f)
            {
                vel.X = Mathf.MoveToward(vel.X, 0f, speed * dt * 6f);
                vel.Z = Mathf.MoveToward(vel.Z, 0f, speed * dt * 6f);
                if (_patrolWait <= 0f)
                {
                    _patrolWait = 1.5f + (float)(GD.Randf() * 2.5f);
                    if (HasHomeBounds)
                    {
                        float rx = (float)GD.RandRange(HomeMinXZ.X, HomeMaxXZ.X);
                        float rz = (float)GD.RandRange(HomeMinXZ.Y, HomeMaxXZ.Y);
                        _patrolGoal = new Vector3(rx, GlobalPosition.Y, rz);
                    }
                    else
                    {
                        float ang = (float)(GD.Randf() * Mathf.Tau);
                        float rad = (float)GD.RandRange(3f, 8f);
                        _patrolGoal = _homePos + new Vector3(MathF.Cos(ang) * rad, 0f, MathF.Sin(ang) * rad);
                    }
                }
                return;
            }
            Vector3 d = toGoal.Normalized();
            vel.X = d.X * speed;
            vel.Z = d.Z * speed;
            FaceDirection(d, dt * 4f);
        }

        private bool EvaluateWatched()
        {
            if (WatchedByAnyone != null) return WatchedByAnyone(this);
            if (GetViewerPosition == null || GetViewerForward == null) return false;
            return IsSeenFrom(GetViewerPosition(), GetViewerForward());
        }

        public bool IsSeenFrom(Vector3 eye, Vector3 fwd)
        {
            Vector3 to = AimPoint - eye;
            float d = to.Length();
            if (d < 0.01f) return true;
            if (d > 60f) return false;
            if (fwd.Dot(to / d) < 0.57f) return false; // ~55 deg
            return CheckLineOfSight == null || CheckLineOfSight(eye, AimPoint);
        }

        private void StepGunman(float dt, ref Vector3 vel, Vector3 target, Vector3 flatToTarget, float dist, float speed)
        {
            Vector3 dir = dist > 0.01f ? flatToTarget / dist : Vector3.Forward;
            FaceDirection(dir, dt * 9f);
            if (_shaken > 0f) _shaken -= dt;

            Vector3 muzzle = GlobalPosition + Vector3.Up * 1.42f;
            float seenFor = GunSeenFor?.Invoke() ?? (CheckLineOfSight == null || CheckLineOfSight(muzzle, target + Vector3.Up * 1.15f) ? 1f : -1f);
            bool sees = seenFor >= 0f;
            if (sees)
            {
                _lastSeenPos = target;
                _hasLastSeen = true;
                _lostSightTimer = 0f;
            }
            else
            {
                _lostSightTimer += dt;
            }

            // Tactics: closer without a sight or too far, back when too close; plant feet when winding up / firing
            if (_gunState == 1 || _gunState == 2)
            {
                vel.X = Mathf.MoveToward(vel.X, 0f, speed * dt * 10f);
                vel.Z = Mathf.MoveToward(vel.Z, 0f, speed * dt * 10f);
            }
            else if (!sees || dist > GunFarDist)
            {
                // flank toward last known position briefly before resuming full pursuit
                Vector3 goal = !sees && _hasLastSeen && _lostSightTimer < 2.2f ? _lastSeenPos : Lead(target, dist, speed * 1.25f);
                Vector3 moveDir = Chase(goal, target, dt, out _);
                moveDir = Crowd(moveDir, target, dist, goRound: false);
                vel.X = moveDir.X * speed * 1.25f;
                vel.Z = moveDir.Z * speed * 1.25f;
            }
            else
            {
                Vector3 feet = GunmanFeet(dir, dist, speed, dt) + Elbows() * speed;
                vel.X = feet.X;
                vel.Z = feet.Z;
            }

            switch (_gunState)
            {
                case 0: // Ready
                    _gunTimer -= dt;
                    // not the instant the eyes find the target: a moment to react (Unity)
                    if (_gunTimer <= 0f && seenFor >= 0.2f && (CanTakeFireTurn == null || CanTakeFireTurn(this)))
                    {
                        _gunState = 1;
                        _gunTimer = GunWindup * (_shaken > 0f ? 1.3f : 1f);
                        OnGunAim?.Invoke(this);
                    }
                    break;
                case 1: // Aiming windup
                    if (!sees && _lostSightTimer > 0.35f)
                    {
                        _gunState = 0;
                        _gunTimer = 0.35f;
                        ReleaseFireTurn?.Invoke(this);
                        break;
                    }
                    if (!sees) break; // hold angle briefly if target just ducked behind cover
                    _gunTimer -= dt;
                    if (_gunTimer <= 0f)
                    {
                        _gunState = 2;
                        _burstLeft = Math.Max(1, GunBurstCount);
                        _burstGapTimer = 0f;
                    }
                    break;
                case 2: // Firing burst
                    _burstGapTimer -= dt;
                    if (_burstGapTimer <= 0f)
                    {
                        FireRanged(_pose?.Muzzle ?? muzzle, target + Vector3.Up * 1.15f);
                        _burstLeft--;
                        bool empty = GunMagazine > 0 && ++_roundsFired >= GunMagazine;
                        if (_burstLeft <= 0 || empty)
                        {
                            _gunState = 0;
                            _gunTimer = GunRest + (float)GD.Randf() * 0.6f;
                            AfterBurst();
                            ReleaseFireTurn?.Invoke(this);
                            if (empty)
                            {
                                _roundsFired = 0;
                                _gunTimer = GunReloadSeconds;
                                OnGunReload?.Invoke(this);
                            }
                        }
                        else
                        {
                            _burstGapTimer = Math.Max(0.03f, GunBurstGap);
                        }
                    }
                    break;
            }
        }

        private void FireRanged(Vector3 origin, Vector3 targetPos)
        {
            _pose?.KickRecoil();
            if (OnRangedShot != null)
            {
                OnRangedShot.Invoke(this, origin, targetPos, GunDamage);
                return;
            }
            FireRangedTracer(targetPos);
        }

        private void TickBossAbilities(float dt, Vector3 target, float dist)
        {
            if (!_bossEnraged && IsEnraged)
            {
                _bossEnraged = true;
                MoveSpeed *= 1.35f;
                OnBossEnrage?.Invoke(this);
            }
            float rate = _bossEnraged ? 1.45f : 1f;
            _bossRingCd -= dt * rate;
            _bossVolleyCd -= dt * rate;
            _bossSummonCd -= dt * rate;

            if (_bossRingTelegraph >= 0f)
            {
                _bossRingTelegraph -= dt;
                float k = 1f - Math.Clamp(_bossRingTelegraph / 1.1f, 0f, 1f);
                float pulse = 0.72f + 0.28f * MathF.Sin(k * Mathf.Pi * 9f);
                if (_ringTelegraph != null)
                {
                    float rad = Mathf.Lerp(1.2f, MathF.Max(2f, RingRadius), k * k);
                    _ringTelegraph.Scale = new Vector3(rad, 0.35f + 0.25f * pulse, rad);
                }
                if (_ringTelegraphOuter != null)
                {
                    float outer = MathF.Max(2f, RingRadius);
                    _ringTelegraphOuter.Scale = new Vector3(outer, 0.28f + 0.22f * pulse, outer);
                }
                if (_ringMat != null)
                    _ringMat.EmissionEnergyMultiplier = 2.2f + 2.4f * k * pulse;
                if (_bossRingTelegraph < 0f)
                {
                    if (_ringTelegraph != null) { _ringTelegraph.QueueFree(); _ringTelegraph = null; }
                    if (_ringTelegraphOuter != null) { _ringTelegraphOuter.QueueFree(); _ringTelegraphOuter = null; }
                    OnBossRingWave?.Invoke(this, GlobalPosition, RingRadius);
                }
                return;
            }

            if (_bossRingCd <= 0f && dist < 8f)
            {
                _bossRingCd = 8f + (float)GD.Randf() * 3f;
                _bossRingTelegraph = 1.1f;
                OnBossRingStart?.Invoke(this, GlobalPosition);
                _clips?.Play("attacco", 1.2f);
                _ringTorus ??= new TorusMesh { InnerRadius = 0.90f, OuterRadius = 1.0f };
                _ringMat ??= new StandardMaterial3D
                {
                    AlbedoColor = new Color(1f, 0.34f, 0.08f, 0.72f),
                    EmissionEnabled = true,
                    Emission = new Color(1f, 0.30f, 0.06f),
                    EmissionEnergyMultiplier = 2.8f,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha
                };
                _ringOuterMat ??= new StandardMaterial3D
                {
                    AlbedoColor = new Color(1f, 0.72f, 0.20f, 0.55f),
                    EmissionEnabled = true,
                    Emission = new Color(1f, 0.55f, 0.10f),
                    EmissionEnergyMultiplier = 2.0f,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha
                };
                _ringTelegraph = new MeshInstance3D
                {
                    Name = "BossRingTelegraph",
                    Mesh = _ringTorus,
                    MaterialOverride = _ringMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(0f, 0.08f, 0f)
                };
                _ringTelegraphOuter = new MeshInstance3D
                {
                    Name = "BossRingTelegraphOuter",
                    Mesh = _ringTorus,
                    MaterialOverride = _ringOuterMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(0f, 0.06f, 0f),
                    Scale = new Vector3(MathF.Max(2f, RingRadius), 0.3f, MathF.Max(2f, RingRadius))
                };
                AddChild(_ringTelegraph);
                AddChild(_ringTelegraphOuter);
                return;
            }

            if (_bossVolleyCd <= 0f && dist > 4f && dist < 30f
                && (CheckLineOfSight == null || CheckLineOfSight(GlobalPosition + Vector3.Up * 2.4f, target + Vector3.Up * 1.15f)))
            {
                _bossVolleyCd = 5f + (float)GD.Randf() * 2f;
                _clips?.Play("attacco", 1.4f);
                OnBolts?.Invoke(this, GlobalPosition + Vector3.Up * 2.6f - Basis.Z * 0.6f, target + Vector3.Up * 1.15f, _bossEnraged ? 7 : 5);
                return;
            }

            if (_bossSummonCd <= 0f)
            {
                _bossSummonCd = 18f + (float)GD.Randf() * 6f;
                OnBossSummon?.Invoke(this, GlobalPosition);
            }
        }

        private void FaceDirection(Vector3 dir, float weight)
        {
            Vector3 flat = new Vector3(dir.X, 0f, dir.Z);
            if (flat.LengthSquared() < 0.001f) return;
            Basis targetBasis = Basis.LookingAt(flat.Normalized(), Vector3.Up);
            // frame after frame a slerped basis drifts off true; a debug build refuses to slerp it then (and the step is lost)
            Basis = Basis.Orthonormalized().Slerp(targetBasis, Math.Clamp(weight, 0f, 1f));
        }

        private void FireRangedTracer(Vector3 targetPos)
        {
            Vector3 origin = GlobalPosition + Vector3.Up * 1.45f;
            float len = origin.DistanceTo(targetPos);
            if (len < 0.5f) return;

            var beam = new MeshInstance3D
            {
                Mesh = _tracerMesh ??= new BoxMesh { Size = new Vector3(0.035f, 0.035f, 1f) },
                MaterialOverride = _tracerMat ??= new StandardMaterial3D
                {
                    AlbedoColor = new Color(1f, 0.42f, 0.16f),
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
                }
            };
            GetTree().Root.AddChild(beam);
            beam.GlobalPosition = (origin + targetPos) * 0.5f;
            Vector3 up = Mathf.Abs((targetPos - origin).Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up;
            beam.LookAt(targetPos, up);
            beam.Scale = new Vector3(1f, 1f, len);

            GetTree().CreateTimer(0.07).Timeout += () =>
            {
                if (IsInstanceValid(beam)) beam.QueueFree();
            };

            if (len < 22f) OnAttackHit?.Invoke(8f);
        }
    }
}
