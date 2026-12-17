using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// The tricks of creatures that are not plain walkers or flyers: one that swims under the ground and breaches at its
    /// quarry, one that throws a hooked line and hauls its quarry in, one that lobs bombs from afar, one that runs in with
    /// a charge it lights close by, one that comes down a rope from the sky and strikes more than once, one that falls apart
    /// and gets up again unless what brought it down was final, and a flyer that circles high and cries its quarry out.
    /// What the line, the bombs and the blasts do is the game's (the callbacks); here is only how the bodies move.
    /// </summary>
    public partial class EnemyRig
    {
        // ------------------------------------------------------------------ what the game hears and gives
        /// <summary>A bomber's charge goes off here (lit to the end, or it died).</summary>
        public Action<EnemyRig, Vector3> OnBlast { get; set; }
        /// <summary>The bomber has lit its charge.</summary>
        public Action<EnemyRig> OnFuse { get; set; }
        /// <summary>The line leaves the hand: where from and which way (a unit vector). Call <see cref="LineBack"/> once it is in.</summary>
        public Action<EnemyRig, Vector3, Vector3> OnHarpoon { get; set; }
        /// <summary>The harpooner has started its throw: the warning.</summary>
        public Action<EnemyRig> OnHarpoonAim { get; set; }
        /// <summary>A bomb leaves the hand: where from, and the quarry's feet it is meant for (the game leads them).</summary>
        public Action<EnemyRig, Vector3, Vector3> OnLob { get; set; }
        public Action<EnemyRig> OnLobAim { get; set; }
        /// <summary>The swimmer comes up out of the ground.</summary>
        public Action<EnemyRig> OnBreach { get; set; }
        /// <summary>The bones fall apart, and get up again.</summary>
        public Action<EnemyRig> OnFallApart { get; set; }
        public Action<EnemyRig> OnGetUp { get; set; }
        /// <summary>Down the rope and onto its feet.</summary>
        public Action<EnemyRig> OnTouchDown { get; set; }
        /// <summary>Whether fallen bones get up again: shot in the head, a blast, a blade, a spell, and how often they have
        /// already. Null: never after the first two of those, never more than <see cref="Revives"/> times.</summary>
        public Func<bool, bool, bool, bool, int, bool> GetsUp { get; set; }

        // ------------------------------------------------------------------ numbers
        /// <summary>Strikes in one swing, and the time between them.</summary>
        public int Strikes { get; set; } = 1;
        public float StrikeGap { get; set; } = 0.34f;
        /// <summary>Counts every strike as it starts, so that a body can swing each arm in turn.</summary>
        public int SwingCount { get; private set; }
        public float StrikeTimeLeft => _strikeTimer;
        public float StrikeDuration { get; private set; }

        public float CircleRadius { get; set; } = 6f;
        public float BreachReach { get; set; } = 2.6f;
        public float BreachLeap { get; set; } = 6.5f;
        public float ExposedSeconds { get; set; } = 1.7f;

        public float HarpoonRange { get; set; } = 20f;
        public float HarpoonMin { get; set; } = 4.5f;
        public float HarpoonWindup { get; set; } = 0.9f;
        public float HarpoonCooldown { get; set; } = 6.5f;

        public float LobRange { get; set; } = 20f;
        public float LobNear { get; set; } = 7f;
        public float LobWindup { get; set; } = 0.8f;
        public float LobCooldown { get; set; } = 3.6f;

        public float FuseSeconds { get; set; } = 0.85f;
        public float LightRange { get; set; } = 3f;

        public int Revives { get; set; } = 2;
        public float ReviveDelay { get; set; } = 5f;
        public float ReviveShare { get; set; } = 0.5f;

        public float DropSpeed { get; set; } = 7f;

        public float OrbitRadius { get; set; } = 8f;
        public float OrbitHeight { get; set; } = 4.5f;
        public float DiveSeconds { get; set; } = 3.5f;

        // ------------------------------------------------------------------ what a body built in code animates from
        /// <summary>Under the ground (bullets pass over it), and going under.</summary>
        public bool Buried { get; private set; }
        public bool Diving => _swim == Swim.Dive;
        /// <summary>Up out of the ground and lying there, open to every shot.</summary>
        public bool Exposed => _swim == Swim.Exposed;
        public float HarpoonCharge => _hookT >= 0f ? 1f - _hookT / MathF.Max(0.01f, HarpoonWindup) : 0f;
        public bool LineOut { get; private set; }
        public float LineTime => _lineT;
        public bool WindingLob => _lobT >= 0f;
        public float LobCharge => _lobT >= 0f ? 1f - _lobT / MathF.Max(0.01f, LobWindup) : 0f;
        /// <summary>The bomber's fuse: what is left of it, below zero while unlit.</summary>
        public float FuseLeft => _fuse;
        /// <summary>Fallen apart: 0 standing, 1 a heap of bones.</summary>
        public float Fallen { get; private set; }
        /// <summary>Out of the ground it slept in: 0 still buried, 1 standing.</summary>
        public float Risen => _emerge < 0f ? 0f : MathF.Min(1f, _emerge);
        public bool Dropping { get; private set; }
        public bool DivingAtTarget => _diveFor > 0f;
        /// <summary>The hand that throws the line or the bomb.</summary>
        public Vector3 HandPoint => GlobalPosition + Vector3.Up * 1.45f * ModelScale - Basis.Z * 0.3f + Basis.X * 0.28f;

        private enum Swim { Circle, Charge, Breach, Peek, Exposed, Dive }
        private Swim _swim;
        private float _swimT = 2f, _circleAngle, _airT;
        private bool _bitten, _bladeBlow;
        private uint _layerAbove;
        private float _hookT = -1f, _hookCd = 1.5f, _lineT;
        private float _lobT = -1f, _lobStrafeT, _lobSide = 1f;
        private float _fuse = -1f;
        private bool _apart;
        private float _apartT, _rise, _emerge = -1f;
        private int _revived;
        private float _dropT, _diveFor;
        private int _strikesLeft;

        /// <summary>Slides down a rope from where it was put until it stands on something.</summary>
        public void DropIn() => Dropping = true;

        /// <summary>The game has its line back (in, or gone).</summary>
        public void LineBack() => LineOut = false;

        private void SetBuried(bool buried)
        {
            if (Buried == buried) return;
            Buried = buried;
            if (_dying) return;
            if (buried)
            {
                _layerAbove = CollisionLayer;
                CollisionLayer = 0;
            }
            else CollisionLayer = _layerAbove;
        }

        private void EndTricks()
        {
            Buried = false;   // the death clears the layers itself
            LineOut = Dropping = false;
            _hookT = _lobT = -1f;
            _apart = false;
        }

        /// <summary>Its own way of moving this step; false leaves it to the walk, the blow and the flight.</summary>
        private bool StepTrick(float dt, ref Vector3 vel, Vector3 target, Vector3 toTarget, Vector3 flatToTarget, float dist, float speed)
        {
            if (Dropping) return StepDrop(dt, ref vel, toTarget, dist);
            switch (Behavior)
            {
                case EnemyBehaviorKind.Burrower: return StepBurrower(dt, ref vel, target, toTarget, flatToTarget, dist, speed);
                case EnemyBehaviorKind.Harpooner: return StepHarpooner(dt, ref vel, target, toTarget, flatToTarget, dist);
                case EnemyBehaviorKind.Lobber: return StepLobber(dt, ref vel, target, toTarget, flatToTarget, dist, speed);
                case EnemyBehaviorKind.Bomber: return StepBomber(dt, toTarget, flatToTarget, dist);
                case EnemyBehaviorKind.Reviver: return StepReviver(dt, ref vel, flatToTarget);
                case EnemyBehaviorKind.Hauler: return StepHauler(dt, ref vel, toTarget, dist, speed);
                default: return false;
            }
        }

        private Vector3 Toward(Vector3 flatToTarget, float dist) => dist > 0.01f ? flatToTarget / dist : -Basis.Z;

        // ------------------------------------------------------------------ the swimmer under the sand
        private bool StepBurrower(float dt, ref Vector3 vel, Vector3 target, Vector3 toTarget, Vector3 flatToTarget, float dist, float speed)
        {
            _swimT -= dt;
            Vector3 toward = Toward(flatToTarget, dist);
            // a quarry up on a rock or a roof cannot be reached: it circles under them and now and then comes up to look
            bool reachable = toTarget.Y < 1.4f && !_unreachable;
            switch (_swim)
            {
                case Swim.Circle:
                {
                    SetBuried(true);
                    float side = Phase % 2f < 1f ? 1f : -1f;
                    _circleAngle += dt * speed * 1.4f / MathF.Max(1f, CircleRadius) * side;
                    Vector3 goal = target + new Vector3(MathF.Cos(_circleAngle), 0f, MathF.Sin(_circleAngle)) * CircleRadius;
                    Vector3 dir = Chase(goal, target, dt, out _);
                    vel.X = dir.X * speed * 1.4f;
                    vel.Z = dir.Z * speed * 1.4f;
                    FaceDirection(dir, dt * 6f);
                    if (_swimT > 0f) return true;
                    if (reachable)
                    {
                        _swim = Swim.Charge;
                        _swimT = 3f;
                    }
                    else Breach(ref vel, Vector3.Zero, peek: true);
                    return true;
                }
                case Swim.Charge:
                {
                    Vector3 dir = Chase(target, target, dt, out _);
                    float chargeSpeed = MathF.Min(speed * 1.8f, 4.6f);
                    vel.X = dir.X * chargeSpeed;
                    vel.Z = dir.Z * chargeSpeed;
                    FaceDirection(dir, dt * 10f);
                    if (dist < BreachReach && MathF.Abs(toTarget.Y) < 1.2f) Breach(ref vel, toward * 4.5f, peek: false);
                    else if (_swimT <= 0f || !reachable) Circle(target, 2f);
                    return true;
                }
                case Swim.Breach:
                case Swim.Peek:
                {
                    _airT += dt;
                    if (_swim == Swim.Breach && !_bitten && _airT > 0.08f && dist < 1.9f && MathF.Abs(toTarget.Y) < 1.6f)
                    {
                        _bitten = true;
                        OnAttackHit?.Invoke(MeleeDamage + (IsEnraged ? EnrageDamage : 0f) + GD.Randf() * MeleeSpread);
                    }
                    if ((_airT > 0.15f && IsOnFloor()) || _airT > 1.6f)
                    {
                        _swimT = _swim == Swim.Peek ? ExposedSeconds * 0.7f : ExposedSeconds;
                        _swim = Swim.Exposed;
                        vel.X = vel.Z = 0f;
                    }
                    return true;
                }
                case Swim.Exposed:
                {
                    // flopping on the sand: it turns to its quarry but cannot go anywhere
                    float slide = MathF.Exp(-10f * dt);
                    vel.X *= slide;
                    vel.Z *= slide;
                    FaceDirection(toward, dt * 3f);
                    if (_swimT <= 0f)
                    {
                        _swim = Swim.Dive;
                        _swimT = 0.5f;
                    }
                    return true;
                }
                default:   // Dive
                    vel.X = vel.Z = 0f;
                    if (_swimT <= 0f) Circle(target, 2.5f + GD.Randf() * 1.5f);
                    return true;
            }
        }

        private void Breach(ref Vector3 vel, Vector3 run, bool peek)
        {
            SetBuried(false);
            _swim = peek ? Swim.Peek : Swim.Breach;
            _airT = 0f;
            _bitten = false;
            vel = new Vector3(run.X, BreachLeap * (peek ? 0.7f : 1f), run.Z);
            _attackCooldown = MeleeCooldown;
            OnBreach?.Invoke(this);
        }

        private void Circle(Vector3 target, float seconds)
        {
            SetBuried(true);
            _swim = Swim.Circle;
            _swimT = seconds;
            _circleAngle = MathF.Atan2(GlobalPosition.Z - target.Z, GlobalPosition.X - target.X);
        }

        // ------------------------------------------------------------------ the harpooner
        private bool StepHarpooner(float dt, ref Vector3 vel, Vector3 target, Vector3 toTarget, Vector3 flatToTarget, float dist)
        {
            _hookCd -= dt;
            Vector3 toward = Toward(flatToTarget, dist);
            if (LineOut)
            {
                // braced on its heels while the line is out
                _lineT += dt;
                vel.X = vel.Z = 0f;
                FaceDirection(toward, dt * 8f);
                if (_lineT > 2.5f) LineOut = false;
                return true;
            }
            if (_hookT >= 0f)
            {
                _hookT -= dt;
                vel.X = vel.Z = 0f;
                FaceDirection(toward, dt * 10f);
                if (_hookT >= 0f) return true;
                // slight lead on moving quarry so the harpoon is a real threat without homing
                Vector3 from = HandPoint;
                float leadT = Math.Clamp(dist / 26f, 0f, 0.35f) * 0.55f;
                Vector3 aim = target + _quarryVelocity * leadT + Vector3.Up * 1.1f - from;
                LineOut = true;
                _lineT = 0f;
                _hookCd = HarpoonCooldown + GD.Randf() * 1.5f;
                _attackCooldown = MathF.Min(_attackCooldown, 0.3f);   // a quarry hauled in is met with the spear
                OnHarpoon?.Invoke(this, from, aim.LengthSquared() > 0.01f ? aim.Normalized() : -Basis.Z);
                return true;
            }
            if (_hookCd <= 0f && dist > HarpoonMin && dist < HarpoonRange && MathF.Abs(toTarget.Y) < 6f && _meleeLock <= 0f
                && (-Basis.Z).Dot(toward) > 0.7f && Sees(HandPoint, target + Vector3.Up * 1.1f, dt))
            {
                _hookT = HarpoonWindup;
                vel.X = vel.Z = 0f;
                _clips?.Play("attacco");
                OnHarpoonAim?.Invoke(this);
                return true;
            }
            // while harpoon is on cooldown at mid-range, strafe and maintain spacing instead of rushing blindly
            if (_hookCd > 0f && dist > HarpoonMin + 1.5f && dist < HarpoonRange * 0.85f && _meleeLock <= 0f
                && Sees(HandPoint, target + Vector3.Up * 1.1f, dt))
            {
                Vector3 side = toward.Cross(Vector3.Up) * _flank;
                if (IsOnFloor() && Blocked(side, 0.35f)) { _flank = -_flank; side = -side; }
                vel.X = side.X * MoveSpeed * 0.75f;
                vel.Z = side.Z * MoveSpeed * 0.75f;
                FaceDirection(toward, dt * 8f);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the grenadier
        private bool StepLobber(float dt, ref Vector3 vel, Vector3 target, Vector3 toTarget, Vector3 flatToTarget, float dist, float speed)
        {
            Vector3 toward = Toward(flatToTarget, dist);
            if (_lobT >= 0f)
            {
                _lobT -= dt;
                vel.X = vel.Z = 0f;
                FaceDirection(toward, dt * 8f);
                if (_lobT >= 0f) return true;
                _attackCooldown = MathF.Max(_attackCooldown, 0.4f);
                _hookCd = LobCooldown + GD.Randf() * 0.8f;
                OnLob?.Invoke(this, HandPoint + Vector3.Up * 0.35f, target);
                return true;
            }
            if (_meleeLock > 0f || dist > LobRange) return false;
            bool sees = Sees(GlobalPosition + Vector3.Up * 1.5f * ModelScale, target + Vector3.Up * 1.1f, dt);
            if (!sees) return false;
            _hookCd -= dt;
            if (_hookCd <= 0f && dist > 3.5f && MathF.Abs(toTarget.Y) < 8f)
            {
                Throw();
                _clips?.Play("attacco");
                vel.X = vel.Z = 0f;
                return true;
            }
            if (dist < 2.2f) return false;   // in its face: it fights
            Vector3 dir;
            if (dist < LobNear)
                dir = Chase(GlobalPosition - toward * 4f, target, dt, out _);   // backs off, still facing its quarry
            else
            {
                if ((_lobStrafeT -= dt) <= 0f)
                {
                    _lobStrafeT = 1.6f + GD.Randf() * 1.6f;
                    _lobSide = GD.Randf() < 0.5f ? -1f : 1f;
                }
                dir = toward.Cross(Vector3.Up) * _lobSide * 0.55f;
                if (Blocked(dir.Normalized(), 0.3f)) _lobSide = -_lobSide;
            }
            vel.X = dir.X * speed * 0.9f;
            vel.Z = dir.Z * speed * 0.9f;
            FaceDirection(toward, dt * 8f);
            return true;
        }

        // ------------------------------------------------------------------ the powder keg
        private bool StepBomber(float dt, Vector3 toTarget, Vector3 flatToTarget, float dist)
        {
            if (_fuse >= 0f)
            {
                _fuse -= dt;
                if (_fuse >= 0f) return false;   // still running in
                _bursted = true;
                BurstOnItsOwn = true;
                OnBlast?.Invoke(this, AimPoint);
                Die(-flatToTarget, 0f, true);
                return true;
            }
            if (dist < LightRange && MathF.Abs(toTarget.Y) < 1.6f
                && Sees(GlobalPosition + Vector3.Up * 1.2f, GlobalPosition + toTarget + Vector3.Up * 1.1f, dt))
            {
                _fuse = FuseSeconds;
                OnFuse?.Invoke(this);
            }
            return false;
        }

        // ------------------------------------------------------------------ the bones that get up again
        private bool StepReviver(float dt, ref Vector3 vel, Vector3 flatToTarget)
        {
            Fallen = Mathf.MoveToward(Fallen, _apart ? 1f : 0f, dt * (_apart ? 3f : 1.2f));
            SetBuried(false);
            if (_emerge < 0f) _emerge = 0f;   // woken: up out of the sand
            if (_emerge < 1f)
            {
                _emerge += dt / 1.3f;
                vel.X = vel.Z = 0f;
                FaceDirection(flatToTarget, dt * 3f);
                return true;
            }
            if (_apart)
            {
                vel.X = vel.Z = 0f;
                if ((_apartT -= dt) > 0f) return true;
                _apart = false;
                _rise = 0.9f;
                Health = MaxHealth * ReviveShare;
                OnGetUp?.Invoke(this);
                return true;
            }
            if (_rise > 0f)
            {
                _rise -= dt;
                vel.X = vel.Z = 0f;
                FaceDirection(flatToTarget, dt * 4f);
                return true;
            }
            return false;
        }

        /// <summary>Brought to nothing: bones that may still get up fall into a heap instead of dying.</summary>
        private bool TryFallApart(bool headshot, bool blast)
        {
            if (Behavior != EnemyBehaviorKind.Reviver || _apart) return false;
            if (OneShot?.Invoke() == true || FinalBlow) return false;
            bool magic = MagicBlow || DamageOverTime;
            bool up = GetsUp?.Invoke(headshot, blast, _bladeBlow, magic, _revived)
                      ?? (!headshot && !blast && !_bladeBlow && !magic && _revived < Revives);
            if (!up) return false;
            _apart = true;
            _apartT = ReviveDelay;
            _revived++;
            Health = 1f;
            _strikeTimer = -1f;
            _strikesLeft = 0;
            OnFallApart?.Invoke(this);
            return true;
        }

        /// <summary>A heap of bones goes to pieces at the next blow.</summary>
        private bool FinishFallen(float amount, bool headshot, Vector3 hitPoint, Vector3 hitDir, bool blast)
        {
            if (!_apart) return false;
            if (DamageOverTime) return true;   // fire and blood do nothing to bare bones
            Health = 0f;
            KilledByHeadshot = headshot;
            KilledByBlast = blast;
            KilledByMagic = MagicBlow;
            OnDamaged?.Invoke(this, amount, headshot, hitPoint);
            Die(hitDir, amount, blast);
            return true;
        }

        // ------------------------------------------------------------------ down the rope
        private bool StepDrop(float dt, ref Vector3 vel, Vector3 toTarget, float dist)
        {
            _dropT += dt;
            vel = new Vector3(0f, -DropSpeed, 0f);
            if ((!IsOnFloor() || _dropT < 0.1f) && _dropT < 6f) return true;
            Dropping = false;
            vel = Vector3.Zero;
            _homePos = GlobalPosition;
            _patrolGoal = _homePos;
            if (dist < 2.6f && MathF.Abs(toTarget.Y) < 1.5f) OnAttackHit?.Invoke(MeleeDamage);
            _attackCooldown = 0.5f;
            OnTouchDown?.Invoke(this);
            return true;
        }

        /// <summary>A lobber begins a throw at its quarry now, wherever the quarry is (the game has its own reason: a ship's
        /// rail over a captain). False if it is already throwing.</summary>
        public bool Throw()
        {
            if (Behavior != EnemyBehaviorKind.Lobber || _lobT >= 0f || _dying) return false;
            _lobT = LobWindup;
            OnLobAim?.Invoke(this);
            return true;
        }

        // ------------------------------------------------------------------ the hauler
        /// <summary>On its line, and where the game wants it to walk (it is moved there each step) and to face.</summary>
        public bool Hauling { get; private set; } = true;
        public Vector3 HaulPlace { get; set; }
        public Vector3 HaulAhead { get; set; } = Vector3.Forward;
        /// <summary>A quarry this near lets it go of the line; one farther than <see cref="CalmRange"/> (or out of its reach)
        /// for <see cref="CalmSeconds"/> sends it back to it.</summary>
        public float ProvokeRange { get; set; } = 7f;
        public float CalmRange { get; set; } = 26f;
        public float CalmSeconds { get; set; } = 4f;
        public Action<EnemyRig> OnLetGo { get; set; }
        public Action<EnemyRig> OnTakeUp { get; set; }
        private bool _provoked;
        private float _calmT;

        private bool StepHauler(float dt, ref Vector3 vel, Vector3 toTarget, float dist, float speed)
        {
            Vector3 to = HaulPlace - GlobalPosition;
            to.Y = 0f;
            if (Hauling)
            {
                if (_provoked || (dist < ProvokeRange && MathF.Abs(toTarget.Y) < 3f))
                {
                    Hauling = _provoked = false;
                    _calmT = 0f;
                    OnLetGo?.Invoke(this);
                    return false;
                }
                // it keeps to its place on the line: pulled along with it, it catches up when it falls behind
                Vector3 walk = to * 3f;
                if (walk.LengthSquared() > 36f) walk = walk.Normalized() * 6f;
                vel.X = walk.X;
                vel.Z = walk.Z;
                FaceDirection(HaulAhead, dt * 4f);
                return true;
            }
            _calmT = dist > CalmRange || _unreachable ? _calmT + dt : 0f;
            if (_calmT < CalmSeconds) return false;
            if (to.Length() < 1.2f)
            {
                Hauling = true;
                _calmT = 0f;
                OnTakeUp?.Invoke(this);
                return true;
            }
            Vector3 dir = Chase(HaulPlace, HaulPlace, dt, out _);
            vel.X = dir.X * speed * 1.3f;
            vel.Z = dir.Z * speed * 1.3f;
            FaceDirection(dir, dt * 6f);
            return true;
        }

        // ------------------------------------------------------------------ the lookout
        /// <summary>The lookout's high circle over its quarry, until its blow is ready; then it dives for a while.</summary>
        private bool Circling(float dt, bool sees, Vector3 chest, float bob, out Vector3 goal)
        {
            goal = Vector3.Zero;
            if (Behavior != EnemyBehaviorKind.Lookout) return false;
            if (_diveFor > 0f)
            {
                _diveFor -= dt;
                return false;
            }
            if (sees && _attackCooldown <= 0f)
            {
                _diveFor = DiveSeconds;
                return false;
            }
            float side = Phase % 2f < 1f ? 1f : -1f;
            _circleAngle += dt * MoveSpeed * 0.8f / MathF.Max(1f, OrbitRadius) * side;
            float targetY = chest.Y + OrbitHeight + bob * 2f;
            var space = GetWorld3D()?.DirectSpaceState;
            if (space != null)
            {
                var q = PhysicsRayQueryParameters3D.Create(chest + Vector3.Up * 0.4f, new Vector3(chest.X, targetY + 0.8f, chest.Z), 1u);
                q.CollideWithAreas = false;
                var hit = space.IntersectRay(q);
                if (hit.Count > 0)
                {
                    float ceilY = ((Vector3)hit["position"]).Y - 0.85f;
                    targetY = MathF.Min(targetY, MathF.Max(chest.Y + 0.9f, ceilY));
                }
            }
            goal = new Vector3(chest.X + MathF.Cos(_circleAngle) * OrbitRadius, targetY, chest.Z + MathF.Sin(_circleAngle) * OrbitRadius);
            return true;
        }
    }
}
