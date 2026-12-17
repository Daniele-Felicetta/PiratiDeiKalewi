using System;
using Godot;

namespace GodotKit
{
    public enum ParkourClimbMove
    {
        Free,
        Catch,
        Step,
        Corner,
        Exit,
        Hold
    }

    public enum GrappleHookPhase : byte
    {
        Ready,
        Flying,
        Attached,
        Returning
    }

    public enum RopeClimbPhase
    {
        None,
        Grab,
        Hang,
        ExitTop
    }

    public interface IRopeHost
    {
        float RopeLength { get; }
        float RopeLowestHands { get; }
        float RopeDeckHands { get; }
        float HandsAboveFeet { get; }
        Vector3 RopePointAt(float depth);
        Vector3 LandingWorldPos { get; }
        Vector3 LocalOf(Vector3 world);
        Vector3 WorldOf(Vector3 local);
        bool IsOnDeck(Vector3 world);
        bool TryAimRope(Vector3 origin, Vector3 dir, float range, out float depth, out Vector3 point);
        /// <summary>Which way along it a push of the stick sends someone facing that way (flat, a unit) with their hands at that
        /// depth: +1 up (towards depth 0), -1 down. A rope that hangs: as pushed; a line strung across: towards where they look.</summary>
        int WayAlong(int push, Vector3 facing, float depth) => push;
    }

    /// <summary>
    /// Engine-free stateful Parkour, Mantle, Slide, Landing, Wingsuit, GrappleReel & Rope-Climb motor
    /// consuming SeatInputState. Works for any CharacterBody3D explorer across split-screen seats.
    /// </summary>
    public sealed class ParkourMotor
    {
        // ---- Parkour Pace & Climb constants
        public const float ClimbCourse = 0.72f;
        public const float GripHeight = 1.70f;
        public const float WallDistance = 0.58f;
        public const float TransferWindow = 0.90f;
        public const float HurryScale = 0.68f;
        public const float ReachNear = 0.96f;
        public const float ReachLong = 1.38f;
        public const float ReachTransfer = 1.62f;
        public const float ReachMax = 2.05f;
        public const float FastFrom = 5.5f;
        public const float ReachPerSpeed = 0.045f;

        // ---- Mantle constants
        public const float MantleMin = 0.42f;
        public const float MantleMax = 1.35f;
        /// <summary>How high an edge is still caught at the end of a grapple's pull.</summary>
        public const float GrappleLedgeReach = 2.8f;

        // ---- Slide constants
        public const float SlideSeconds = 0.85f;
        public const float SlideMinSpeed = 2.5f;
        public const float SlideBuffer = 0.16f;
        /// <summary>How much faster than the run a slide starts (at most 1.6 m/s more).</summary>
        public const float SlideBoost = 1.22f;

        // ---- Landing constants
        public const float LandFeltFrom = 5.5f;
        public const float LandFullAt = 16.5f;
        public const float LandCarryBrake = 15f;
        public const float LandCarryFriction = 0.22f;
        public const float LandRollSeconds = 0.9f;
        public const float LandRollMinSpeed = 4f;
        public const float LandCarryMinSpeed = 7f;
        public const float LandRecovery = 7f;

        // ---- GrappleReel constants
        public const float GrappleRange = 72f;
        public float GrappleReachMult { get; set; } = 1f;
        private float EffectiveGrappleRange => GrappleRange * MathF.Max(0.5f, GrappleReachMult);
        public const float GrappleStopDistance = 1.12f;
        public const float GrappleTopSpeed = 20f;
        public const float GrappleBrake = 58f;
        public const float GrapplePull = 36f;
        private const float GrappleShotSpeed = 145f;
        private const float GrappleReturnSpeed = 120f;

        // ---- Rope constants
        private const float RopeBehind = 0.35f;
        private const float RopeBesideRight = 0.23f;
        private const float RopeExitTime = 0.50f;
        public const float RopeLineEnd = 0.05f;

        // ---- Wall Climb state
        private struct Grip
        {
            public Vector3 Point;
            public Vector3 Normal;
            public Node3D Wall;
            public Vector3 Feet => Point + Normal * WallDistance - Vector3.Up * GripHeight;
        }

        public ParkourClimbMove ClimbMove { get; private set; } = ParkourClimbMove.Free;
        /// <summary>When false (inside closed dungeons), desert grapple and wingsuit are disabled.</summary>
        public Func<bool> AllowDesertMoves { get; set; }
        public bool OnClimbWall => ClimbMove != ParkourClimbMove.Free;
        private Grip _grip, _lastGrip;
        private Vector3 _climbFrom, _climbTo, _climbLift, _climbOver;
        private float _climbTime, _climbDuration, _climbLockout;
        public float ParkourStow { get; private set; }
        public float TransferTime { get; private set; }
        private Vector3 _transferFrom;
        public bool AirJumpUsed { get; private set; }
        public bool RightHandLeads { get; private set; }
        public bool LowClimb { get; private set; }
        private bool _transferAcross;
        public float ClimbProgress => _climbDuration > 1e-4f ? Mathf.Clamp(_climbTime / _climbDuration, 0f, 1f) : 1f;
        public Vector3 CurrentGripPoint => _grip.Point;
        public Vector3 PreviousGripPoint => _lastGrip.Point;
        public Vector3 CurrentGripNormal => _grip.Normal;
        public Vector3 PreviousGripNormal => _lastGrip.Normal;
        public bool IsClimbStepping => ClimbMove == ParkourClimbMove.Step || ClimbMove == ParkourClimbMove.Corner;

        /// <summary>The ground of a move in progress went somewhere (a moving deck): the points that a vault or a wall
        /// climb was measured on go with it, or the body would finish the move where they used to be.</summary>
        public void Shift(Vector3 delta)
        {
            _mantleFrom += delta;
            _mantleTo += delta;
            _mantleHand += delta;
            _mantleCrest += delta.Y;
            _climbFrom += delta;
            _climbTo += delta;
            _climbLift += delta;
            _climbOver += delta;
            _transferFrom += delta;
            _grip.Point += delta;
            _lastGrip.Point += delta;
        }

        // ---- Mantle state
        private float _mantleT = -1f, _mantleDur, _mantleWindow, _mantleSide = 1f;
        private float _mantleCrest, _mantleExitSpeed, _mantleCarry;
        private Vector3 _mantleFrom, _mantleTo, _mantleDir, _mantleHand;
        private bool _mantleVault, _mantleCrouch;
        public bool Mantling => _mantleT >= 0f;
        public bool LastMantleVault => _mantleVault;
        public float MantleProgress => Mantling && _mantleDur > 1e-4f ? Mathf.Clamp(_mantleT / _mantleDur, 0f, 1f) : 0f;
        public float MantlePitchDeg { get; private set; }
        public float MantleRollDeg { get; private set; }
        public Vector3 MantleHandPos => _mantleHand;
        public Vector3 MantleDirection => _mantleDir;
        public float MantleLeadSide => _mantleSide;

        // ---- Slide & Crouch state
        public bool IsSliding { get; private set; }
        public bool IsCrouching { get; private set; }
        private bool _slideCrouchHeld;
        private float _slideT, _slideAirT, _slideDuration, _slideDustT, _slideBufferT;
        public float SlideViewAmount { get; private set; }
        public float SlideBankDeg { get; private set; }

        // ---- Landing state
        private bool _landAir, _landRolling, _wasGrounded;
        private float _landAirT, _landFall, _landCarryT, _landRollArmed, _landDustT, _landSide = 1f;
        public float LandDrop { get; private set; }
        public float LandNodDeg { get; private set; }
        public float LandTiltDeg { get; private set; }
        public float LandCarryRemaining => _landCarryT;
        public bool Rolling => _landRolling && IsSliding;
        public int LandingCount { get; private set; }

        // ---- Wingsuit state
        private Vector3 _wingHeading = Vector3.Forward;
        private float _wingHold;
        private bool _wingBlocked;
        public bool IsGliding { get; private set; }
        public float WingAmount { get; private set; }
        public float WingBankDeg { get; private set; }
        /// <summary>The air rising at a point (m/s), for the wingsuit: a glider in it is carried up. Null: still air everywhere.</summary>
        public Func<Vector3, float> Updraft { get; set; }
        /// <summary>How fast the air rose under the wingsuit in the last step (m/s); 0 when not gliding.</summary>
        public float RisingAir { get; private set; }

        // ---- Grapple state
        public GrappleHookPhase HookPhase { get; private set; } = GrappleHookPhase.Ready;
        public bool GrappleLive => HookPhase == GrappleHookPhase.Flying || HookPhase == GrappleHookPhase.Attached;
        public bool GrappleAttached => HookPhase == GrappleHookPhase.Attached;
        public bool GrappleVisible => HookPhase != GrappleHookPhase.Ready;
        public Vector3 GrappleTip => _hookTip;
        /// <summary>Where the winch hangs: on the chest, on the side away from the gun.</summary>
        public static Vector3 HarnessMount(CharacterBody3D body, float playerYawRad, bool low)
        {
            var facing = new Vector3(-Mathf.Sin(playerYawRad), 0f, -Mathf.Cos(playerYawRad));
            return body.GlobalPosition + Vector3.Up * (low ? 0.9f : 1.37f) + body.GlobalTransform.Basis.X * 0.25f + facing * 0.2f;
        }
        /// <summary>On a hanging rope: where the winch is clamped on it (below the hands) and where its strap leaves the
        /// body.</summary>
        public bool RopeClamp(Vector3 feet, out Vector3 harness, out Vector3 onRope)
        {
            harness = onRope = Vector3.Zero;
            if (!OnRope || _ropeHost == null || (_ropeHost is GodotObject go && !GodotObject.IsInstanceValid(go))) return false;
            const float belowHands = 0.82f;
            Vector3 toward = new Vector3(-_ropeSide.X, 0f, -_ropeSide.Z).Normalized();
            harness = feet + Vector3.Up * (_ropeHost.HandsAboveFeet - belowHands) + toward * 0.16f;
            onRope = _ropeHost.RopePointAt(RopeDepth + belowHands);
            return true;
        }
        /// <summary>For a moment after a pull ends, a ledge within reach is climbed over without asking for it.</summary>
        public float LedgeWindow { get; private set; }
        public Vector3 LedgeWay { get; private set; }
        public void TickLedgeWindow(float dt) => LedgeWindow = Mathf.Max(0f, LedgeWindow - dt);
        public void CloseLedgeWindow() => LedgeWindow = 0f;
        public Action OnHookLaunched { get; set; }
        public Action<Vector3> OnHookBit { get; set; }
        private Node3D _hookSurface;
        private Vector3 _hookLocalPoint, _hookTip, _hookFrom;
        private float _hookTravel, _hookBlocked;
        private IRopeHost _hookRopeHost;
        private float _hookRopeDepth;

        // ---- Island Rope state
        public RopeClimbPhase RopePhase { get; private set; } = RopeClimbPhase.None;
        public bool OnRope => RopePhase != RopeClimbPhase.None;
        public float RopeDepth { get; private set; }
        public float RopeSpeed { get; private set; }
        private IRopeHost _ropeHost;
        private float _ropeBlend, _ropeGrabTime, _ropeExitT;
        private int _ropeWay, _ropeStick;
        private bool _ropeFresh, _ropeHoldIgnored, _ropeFromTop;
        private Vector3 _ropeSide, _ropeFrom, _ropeExitFrom;

        // ---- Buffering & FOV
        private float _jumpBuf;
        private float _coyote;
        public float FovKickDeg { get; set; }

        // ---- External world/material hooks (wired by PlayerRig / DesertPrototype)
        public Func<GodotObject, bool> IsSandCollider { get; set; }
        public Func<GodotObject, bool> IsGlassCollider { get; set; }
        public Func<Vector3, bool> IsOutdoorTerrain { get; set; }
        public Action<Vector3, float> OnStepAudio { get; set; }
        public Action<Vector3, float, float> OnLandingEffect { get; set; }
        public Action<Vector3, float> OnSlideDust { get; set; }
        public Action<bool, float> OnGlideChanged { get; set; }
        public Action<bool> OnGrappleChanged { get; set; }
        public Action<float, float, float> OnCameraKick { get; set; }

        public bool ParkourHandsBusy => Mantling || OnClimbWall || IsGliding || TransferTime > 0f || ParkourStow > 0.3f;

        public Vector3 ClimbEyeOffset => OnClimbWall
            ? (-_grip.Normal * 0.075f - Vector3.Up * 0.035f) * (ParkourStow * (1f - WingAmount))
            : Vector3.Zero;

        public void BufferJump() => _jumpBuf = 0.14f;

        public void ArmBikeJumpRoll(float rollWindowSeconds = 4f)
        {
            _landRollArmed = rollWindowSeconds;
            _landAir = false;
            _landAirT = 0f;
            _landFall = 0f;
            AirJumpUsed = false;
            _mantleWindow = 1.4f;
        }

        public void ResetAll()
        {
            ClimbMove = ParkourClimbMove.Free;
            _grip = _lastGrip = default;
            AirJumpUsed = false;
            _climbLockout = ParkourStow = TransferTime = 0f;
            _mantleT = -1f;
            _mantleWindow = 0f;
            MantlePitchDeg = MantleRollDeg = 0f;
            IsSliding = IsCrouching = _slideCrouchHeld = false;
            SlideViewAmount = SlideBankDeg = _slideBufferT = 0f;
            _landAir = _landRolling = false;
            _landAirT = _landFall = _landCarryT = _landRollArmed = LandDrop = LandNodDeg = LandTiltDeg = 0f;
            StopWingsuit();
            WingAmount = WingBankDeg = 0f;
            _wingBlocked = false;
            ClearGrapple();
            RopePhase = RopeClimbPhase.None;
            _ropeHost = null;
            RopeSpeed = 0f;
        }

        public bool TryAirJump(CharacterBody3D body, Vector3 wish, float walkSpeed, float jumpVelocity)
        {
            if (AirJumpUsed || body == null) return false;
            AirJumpUsed = true;
            _jumpBuf = 0f;
            _mantleWindow = 0.38f;
            Vector3 vel = body.Velocity;
            Vector3 horiz = new Vector3(vel.X, 0f, vel.Z);
            if (wish.LengthSquared() > 0.001f)
            {
                Vector3 target = wish.Normalized() * Mathf.Max(walkSpeed, horiz.Length());
                horiz = horiz.MoveToward(target, 1.8f);
            }
            body.Velocity = new Vector3(horiz.X, jumpVelocity * 1.12f, horiz.Z);
            FovKickDeg += 2f;
            return true;
        }

        public bool BeginRope(CharacterBody3D body, IRopeHost host, float depth, float playerYawRad)
        {
            if (body == null || host == null || OnRope) return false;
            _ropeFromTop = host.IsOnDeck(body.GlobalPosition);
            if (Mantling) _mantleT = -1f;
            ClearGrapple();
            IsSliding = IsCrouching = false;
            ClimbMove = ParkourClimbMove.Free;
            StopWingsuit();

            _ropeHost = host;
            RopePhase = RopeClimbPhase.Grab;
            float top = host.RopeDeckHands + 0.1f;
            RopeDepth = _ropeFromTop
                ? top + 0.3f
                : Mathf.Clamp(depth, top, Mathf.Max(top + 0.1f, host.RopeLowestHands - 0.4f));
            _ropeWay = _ropeFromTop ? -1 : 1;
            _ropeFresh = true;
            RopeSpeed = 0f;

            Vector3 ropePt = host.RopePointAt(RopeDepth);
            Vector3 toward = ropePt - body.GlobalPosition;
            toward.Y = 0f;
            toward = toward.LengthSquared() > 0.04f
                ? toward.Normalized()
                : new Vector3(-Mathf.Sin(playerYawRad), 0f, -Mathf.Cos(playerYawRad));
            _ropeSide = -toward * RopeBehind + new Vector3(toward.Z, 0f, -toward.X) * RopeBesideRight;
            _ropeFrom = body.GlobalPosition - RopeBodyAt(RopeDepth);
            _ropeBlend = 0f;
            _ropeGrabTime = Mathf.Max(0.28f, _ropeFrom.Length() * 1.6f / GrappleTopSpeed);
            body.Velocity = Vector3.Zero;
            _jumpBuf = _coyote = _mantleWindow = 0f;
            FovKickDeg += 2.2f;
            OnStepAudio?.Invoke(ropePt, 0.38f);
            return true;
        }

        private Vector3 RopeBodyAt(float depth)
        {
            return _ropeHost.RopePointAt(depth) + _ropeSide + Vector3.Down * _ropeHost.HandsAboveFeet;
        }

        public static float LineSpeed(float speed, int way, float left, float dt)
        {
            if (dt <= 0f) return speed;
            if (way == 0)
            {
                float step = GrappleBrake * dt;
                return speed > 0f ? Mathf.Max(0f, speed - step) : Mathf.Min(0f, speed + step);
            }
            return way * AdvanceGrappleReel(way * speed, Mathf.Max(0f, left) + GrappleStopDistance, dt);
        }

        public static float AdvanceGrappleReel(float closingSpeed, float distance, float dt)
        {
            float step = GrappleBrake * dt;
            float remaining = Mathf.Max(0f, distance - GrappleStopDistance);
            float target = Mathf.Min(GrappleTopSpeed, Mathf.Sqrt(step * step + 2f * GrappleBrake * remaining) - step);
            return closingSpeed < target
                ? Mathf.Min(target, closingSpeed + GrapplePull * dt)
                : Mathf.Max(target, closingSpeed - step);
        }

        public bool StepRope(CharacterBody3D body, SeatInputState input, float playerYawRad, float dt, ref bool jumpPressed, ref bool grapplePressed)
        {
            if (!OnRope) return false;
            if (_ropeHost == null || body == null || (_ropeHost is GodotObject go && !GodotObject.IsInstanceValid(go)))
            {
                EndRope(body, playerYawRad, groundedEnd: false, jumpHop: false);
                return false;
            }

            if (RopePhase == RopeClimbPhase.ExitTop)
            {
                _ropeExitT = Mathf.Min(1f, _ropeExitT + dt / RopeExitTime);
                Vector3 to = _ropeHost.LandingWorldPos;
                float s = Mathf.SmoothStep(0f, 1f, _ropeExitT);
                Vector3 p = _ropeHost.WorldOf(_ropeExitFrom).Lerp(to, s);
                p.Y += Mathf.Sin(_ropeExitT * Mathf.Pi) * 0.55f;
                body.GlobalPosition = p;
                if (_ropeExitT >= 1f)
                {
                    body.GlobalPosition = to;
                    EndRope(body, playerYawRad, groundedEnd: false, jumpHop: false);
                }
                return true;
            }

            if (jumpPressed || grapplePressed)
            {
                jumpPressed = false;
                grapplePressed = false;
                EndRope(body, playerYawRad, groundedEnd: false, jumpHop: true);
                return true;
            }

            int stick = input.Move.Y > 0.5f ? 1 : (input.Move.Y < -0.5f ? -1 : 0);
            if (stick != 0)
                stick = _ropeHost.WayAlong(stick, new Vector3(-Mathf.Sin(playerYawRad), 0f, -Mathf.Cos(playerYawRad)), RopeDepth);
            bool hold = input.CrouchHeld;
            if (_ropeFresh)
            {
                _ropeFresh = false;
                _ropeHoldIgnored = hold;
            }
            else if (stick != 0 && stick != _ropeStick)
            {
                _ropeWay = stick;
            }
            _ropeStick = stick;
            _ropeHoldIgnored &= hold;
            int way = hold && !_ropeHoldIgnored ? 0 : _ropeWay;

            if (RopePhase == RopeClimbPhase.Grab)
            {
                _ropeBlend = Mathf.MoveToward(_ropeBlend, 1f, dt / _ropeGrabTime);
                if (_ropeBlend >= 1f) RopePhase = RopeClimbPhase.Hang;
                else if (_ropeFromTop) way = 0;
            }

            float lowest = _ropeHost.RopeLowestHands;
            float highest = _ropeHost.RopeDeckHands - 0.3f;
            RopeSpeed = LineSpeed(RopeSpeed, way, way > 0 ? RopeDepth - highest : lowest - RopeDepth, dt);
            RopeDepth -= RopeSpeed * dt;

            if (RopeDepth <= highest + RopeLineEnd)
            {
                RopeDepth = Mathf.Max(RopeDepth, highest);
                if (RopeSpeed > 0f) RopeSpeed = 0f;
                if (way > 0 && RopePhase == RopeClimbPhase.Hang)
                {
                    body.GlobalPosition = RopeBodyAt(RopeDepth);
                    _ropeExitFrom = _ropeHost.LocalOf(body.GlobalPosition);
                    _ropeExitT = 0f;
                    RopePhase = RopeClimbPhase.ExitTop;
                    return true;
                }
            }

            bool landed = RopeDepth >= lowest - RopeLineEnd && (way < 0 || (way == 0 && RopeDepth > lowest + RopeLineEnd));
            RopeDepth = Mathf.Min(RopeDepth, lowest);
            Vector3 grab = RopePhase == RopeClimbPhase.Grab ? _ropeFrom * (1f - Mathf.SmoothStep(0f, 1f, _ropeBlend)) : Vector3.Zero;
            body.GlobalPosition = RopeBodyAt(RopeDepth) + grab;

            if (landed)
                EndRope(body, playerYawRad, groundedEnd: true, jumpHop: false);

            return true;
        }

        private void EndRope(CharacterBody3D body, float playerYawRad, bool groundedEnd, bool jumpHop)
        {
            if (!OnRope) return;
            Vector3 off = RopePhase == RopeClimbPhase.Grab && _ropeFrom.LengthSquared() > 1f
                ? -_ropeFrom * (6f * _ropeBlend * (1f - _ropeBlend) / _ropeGrabTime)
                : _ropeSide.LengthSquared() > 1e-4f
                    ? _ropeSide.Normalized() * 2.8f
                    : new Vector3(Mathf.Sin(playerYawRad), 0f, Mathf.Cos(playerYawRad)) * 2.8f;

            float speed = RopeSpeed;
            RopePhase = RopeClimbPhase.None;
            _ropeHost = null;
            RopeSpeed = 0f;

            if (body != null)
            {
                if (groundedEnd)
                {
                    var space = body.GetWorld3D()?.DirectSpaceState;
                    if (space != null)
                    {
                        using var ray = PhysicsRayQueryParameters3D.Create(
                            body.GlobalPosition + Vector3.Up * 2f,
                            body.GlobalPosition + Vector3.Down * 2.5f);
                        // not the climber's own body: from over the head the ray met its top and stood it on itself
                        ray.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
                        var hit = space.IntersectRay(ray);
                        if (hit.Count > 0 && hit.TryGetValue("position", out Variant pv))
                        {
                            Vector3 p = body.GlobalPosition;
                            p.Y = pv.AsVector3().Y + 0.04f;
                            body.GlobalPosition = p;
                        }
                    }
                }
                body.Velocity = jumpHop
                    ? new Vector3(off.X, Mathf.Clamp(3.2f + 0.3f * speed, -3f, 7.5f), off.Z)
                    : Vector3.Zero;
            }
            _jumpBuf = _coyote = _mantleWindow = 0f;
        }

        // ---- Grapple Reel ----

        public void LaunchGrapple(CharacterBody3D body, Camera3D cam, IRopeHost ropeHost, float playerYawRad)
        {
            if (body == null || cam == null || Mantling || OnRope) return;
            _hookTravel = 0f;
            _hookBlocked = 0f;
            _hookRopeHost = null;
            _hookSurface = null;

            Vector3 origin = cam.GlobalPosition;
            Vector3 fwd = -cam.GlobalTransform.Basis.Z;
            Vector3 facing = new Vector3(-Mathf.Sin(playerYawRad), 0f, -Mathf.Cos(playerYawRad));
            Vector3 mount = HarnessMount(body, playerYawRad, IsCrouching);
            LedgeWindow = 0f;

            var space = body.GetWorld3D()?.DirectSpaceState;
            if (ropeHost != null && ropeHost.TryAimRope(origin, fwd, EffectiveGrappleRange, out float ropeDepth, out Vector3 onRope))
            {
                bool clear = true;
                if (space != null)
                {
                    using var q = PhysicsRayQueryParameters3D.Create(origin, onRope - fwd * 0.08f);
                    q.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
                    clear = space.IntersectRay(q).Count == 0;
                }
                if (clear)
                {
                    _hookRopeHost = ropeHost;
                    _hookRopeDepth = ropeDepth;
                    _hookFrom = _hookTip = GrappleGear.Muzzle(mount, facing, onRope);
                    StopWingsuit();
                    HookPhase = GrappleHookPhase.Flying;
                    OnGrappleChanged?.Invoke(true);
                    OnHookLaunched?.Invoke();
                    return;
                }
            }

            Vector3 target = origin + fwd * EffectiveGrappleRange;
            bool found = false;
            Vector3 hitNormal = Vector3.Up;
            if (space != null && SolidAlong(body, space, origin, target, out var seen))
            {
                found = true;
                (target, hitNormal, _hookSurface) = seen;
            }
            _hookFrom = _hookTip = GrappleGear.Muzzle(mount, facing, target);
            // the hook leaves from the chest, not from the eyes: it bites what is in its own way
            if (space != null && SolidAlong(body, space, _hookFrom, target, out var first))
            {
                found = true;
                (target, hitNormal, _hookSurface) = first;
            }
            if (found && _hookSurface != null)
            {
                _hookLocalPoint = _hookSurface.ToLocal(target + hitNormal * 0.025f);
            }
            else
            {
                _hookSurface = null;
                _hookLocalPoint = target;
            }
            StopWingsuit();
            HookPhase = GrappleHookPhase.Flying;
            OnGrappleChanged?.Invoke(true);
            OnHookLaunched?.Invoke();
        }

        // the first solid thing along a line; whoever walks there is not something to hang from
        private static bool SolidAlong(CharacterBody3D body, PhysicsDirectSpaceState3D space, Vector3 from, Vector3 to,
            out (Vector3 point, Vector3 normal, Node3D surface) found)
        {
            found = default;
            using var q = PhysicsRayQueryParameters3D.Create(from, to);
            var skip = new Godot.Collections.Array<Rid> { body.GetRid() };
            for (int i = 0; i < 6; i++)
            {
                q.Exclude = skip;
                var hit = space.IntersectRay(q);
                if (hit.Count == 0) return false;
                var collider = hit["collider"].AsGodotObject() as Node3D;
                if (collider is CharacterBody3D walker) { skip.Add(walker.GetRid()); continue; }
                found = (hit["position"].AsVector3(), hit["normal"].AsVector3(), collider);
                return collider != null;
            }
            return false;
        }

        public void TickGrapple(CharacterBody3D body, Camera3D cam, IRopeHost ropeHost, float playerYawRad, bool grapplePressed, bool jumpPressed, float dt)
        {
            if (body == null) return;

            if (GrappleLive && (grapplePressed || jumpPressed))
            {
                ReleaseGrapple();
                _coyote = _jumpBuf = 0f;
            }
            else if (grapplePressed && HookPhase == GrappleHookPhase.Ready && (AllowDesertMoves == null || AllowDesertMoves()))
            {
                LaunchGrapple(body, cam, ropeHost, playerYawRad);
                return;
            }

            if (HookPhase == GrappleHookPhase.Returning)
            {
                Vector3 mount = body.GlobalPosition + Vector3.Up * 1.15f;
                _hookTip = _hookTip.MoveToward(mount, GrappleReturnSpeed * dt);
                if (_hookTip.DistanceSquaredTo(mount) < 0.16f)
                    ClearGrapple();
                return;
            }
            if (!GrappleLive) return;

            Vector3 target = _hookLocalPoint;
            if (_hookRopeHost != null)
            {
                target = _hookRopeHost.RopePointAt(_hookRopeDepth);
            }
            else if (_hookSurface != null && GodotObject.IsInstanceValid(_hookSurface) && _hookSurface.IsInsideTree())
            {
                target = _hookSurface.ToGlobal(_hookLocalPoint);
            }
            else if (HookPhase == GrappleHookPhase.Attached || _hookSurface != null)
            {
                ReleaseGrapple();
                return;
            }

            Vector3 lineOrigin = body.GlobalPosition + Vector3.Up * 1.32f;
            if (HookPhase == GrappleHookPhase.Flying)
            {
                _hookTravel += GrappleShotSpeed * dt;
                float length = _hookFrom.DistanceTo(target);
                _hookTip = _hookFrom.Lerp(target, Mathf.Clamp(_hookTravel / Mathf.Max(length, 0.01f), 0f, 1f));
                if (_hookTravel < length) return;

                if (_hookRopeHost != null)
                {
                    if (!GrappleLineClear(body, lineOrigin, target) || !BeginRope(body, _hookRopeHost, _hookRopeDepth, playerYawRad))
                        ReleaseGrapple();
                    return;
                }
                if (_hookSurface == null || !GrappleLineClear(body, lineOrigin, target))
                {
                    ReleaseGrapple();
                    return;
                }
                ClimbMove = ParkourClimbMove.Free;
                HookPhase = GrappleHookPhase.Attached;
                _coyote = _jumpBuf = _mantleWindow = 0f;
                IsSliding = false;
                FovKickDeg += 2.2f;
                OnHookBit?.Invoke(target);
            }
            else if (!GrappleLineClear(body, lineOrigin, target))
            {
                ReleaseGrapple();
                return;
            }
            _hookTip = target;
        }

        public bool MoveGrapple(CharacterBody3D body, Vector3 steer, float gravity, float dt)
        {
            if (HookPhase != GrappleHookPhase.Attached || body == null) return false;
            Vector3 bodyMid = body.GlobalPosition + Vector3.Up * 0.9f;
            Vector3 gap = _hookTip - bodyMid;
            float distance = gap.Length();
            float closingNow = distance > 1e-4f ? body.Velocity.Dot(gap / distance) : 0f;
            if (gap.Y > 0.6f && distance <= GrappleStopDistance + 0.9f && closingNow > 3f)
            {
                // hooked over the head (an edge, a roof): let go a moment early with some of what the pull built and a
                // hop, so the body carries on up to the edge and over it instead of stopping dead under the hook
                Vector3 axisEnd = gap / distance;
                Vector3 along = axisEnd * Mathf.Min(closingNow, 5f);
                body.Velocity = body.Velocity - axisEnd * closingNow + along + Vector3.Up * 2f;
                OpenLedgeWindow(body);
                ReleaseGrapple();
                return true;
            }
            if (distance <= GrappleStopDistance + 0.06f)
            {
                Vector3 axisEnd = distance > 1e-4f ? gap / distance : Vector3.Up;
                float c = body.Velocity.Dot(axisEnd);
                Vector3 sw = body.Velocity - axisEnd * c;
                body.Velocity = sw + axisEnd * Mathf.Min(c, 2f);
                OpenLedgeWindow(body);
                ReleaseGrapple();
                return true;
            }

            Vector3 axis = gap / distance;
            float closing = body.Velocity.Dot(axis);
            Vector3 sideways = body.Velocity - axis * closing;
            Vector3 desired = (steer * 8f + Vector3.Down * (gravity * 0.24f));
            desired -= axis * desired.Dot(axis);
            sideways = sideways.MoveToward(desired, 9f * dt);
            closing = AdvanceGrappleReel(closing, distance, dt);

            Vector3 cmdVel = axis * closing + sideways;
            float commandedUp = Mathf.Max(cmdVel.Y, 0f);
            Vector3 before = body.GlobalPosition;
            body.Velocity = cmdVel;
            body.MoveAndSlide();

            if (dt <= 0f) return true;
            Vector3 actual = (body.GlobalPosition - before) / dt;
            if (actual.Y > commandedUp) actual.Y = commandedUp;
            body.Velocity = actual;

            if (closing > 0.5f && actual.Dot(axis) < closing * 0.25f)
                _hookBlocked += dt;
            else
                _hookBlocked = 0f;

            if (_hookBlocked >= 0.18f)
            {
                OpenLedgeWindow(body);
                ReleaseGrapple();
            }
            return true;
        }

        private void OpenLedgeWindow(CharacterBody3D body)
        {
            Vector3 way = _hookTip - body.GlobalPosition;
            way.Y = 0f;
            if (way.LengthSquared() < 1e-4f) return;
            LedgeWay = way.Normalized();
            LedgeWindow = 0.7f;
        }

        private bool GrappleLineClear(CharacterBody3D body, Vector3 from, Vector3 to)
        {
            Vector3 line = to - from;
            float length = line.Length();
            if (length > EffectiveGrappleRange + 2f) return false;
            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null) return true;
            using var q = PhysicsRayQueryParameters3D.Create(from, to);
            q.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var hit = space.IntersectRay(q);
            if (hit.Count == 0) return true;
            if (hit.TryGetValue("collider", out Variant cv) && cv.AsGodotObject() == _hookSurface &&
                hit.TryGetValue("position", out Variant pv) && pv.AsVector3().DistanceTo(to) < 0.12f)
                return true;
            return false;
        }

        public void ReleaseGrapple()
        {
            HookPhase = GrappleHookPhase.Returning;
            _hookSurface = null;
            _hookRopeHost = null;
            OnGrappleChanged?.Invoke(false);
        }

        public void ClearGrapple()
        {
            bool was = HookPhase != GrappleHookPhase.Ready;
            HookPhase = GrappleHookPhase.Ready;
            _hookSurface = null;
            _hookRopeHost = null;
            if (was) OnGrappleChanged?.Invoke(false);
        }

        // ---- Mantle / Vault ----

        public bool TryMantle(CharacterBody3D body, Vector3 dir, float walkSpeed, float sprintSpeed, float crouchSpeed,
            float reach = MantleMax)
        {
            if (body == null || Mantling || OnClimbWall || OnRope) return false;
            dir.Y = 0f;
            if (dir.LengthSquared() < 1e-4f) return false;
            dir = dir.Normalized();

            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null) return false;

            Vector3 feet = body.GlobalPosition;
            const float bodyR = 0.36f;

            // 1) Front wall face
            using var frontQ = PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * 0.42f, feet + Vector3.Up * 0.42f + dir * 1.15f);
            frontQ.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var front = space.IntersectRay(frontQ);
            if (front.Count == 0) return false;
            Vector3 fn = front["normal"].AsVector3();
            fn.Y = 0f;
            if (fn.LengthSquared() < 1e-4f || fn.Normalized().Dot(-dir) < 0.55f) return false;
            Vector3 frontPt = front["position"].AsVector3();

            // 2) Top surface above front face
            Vector3 probe = frontPt + dir * 0.16f;
            probe.Y = feet.Y + reach + 0.4f;
            using var topQ = PhysicsRayQueryParameters3D.Create(probe, probe + Vector3.Down * (reach + 0.4f - MantleMin + 0.05f));
            topQ.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var top = space.IntersectRay(topQ);
            if (top.Count == 0) return false;
            Vector3 topPt = top["position"].AsVector3();
            Vector3 topN = top["normal"].AsVector3();
            float h = topPt.Y - feet.Y;
            if (h < MantleMin || h > reach || topN.Y < 0.75f) return false;

            // 3a) Vault across obstacle if flat floor exists on the far side
            for (int i = 0; i < 3; i++)
            {
                float d = 0.45f + 0.25f * i;
                Vector3 beyond = frontPt + dir * (d + bodyR + 0.05f);
                Vector3 from = new Vector3(beyond.X, topPt.Y + 0.3f, beyond.Z);
                using var flQ = PhysicsRayQueryParameters3D.Create(from, from + Vector3.Down * (h + 0.8f));
                flQ.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
                var fl = space.IntersectRay(flQ);
                if (fl.Count == 0) continue;
                Vector3 flPt = fl["position"].AsVector3();
                Vector3 flN = fl["normal"].AsVector3();
                if (Mathf.Abs(flPt.Y - feet.Y) > 0.35f || flN.Y < 0.75f) continue;
                if (!StandFree(space, body.GetRid(), flPt, 1.75f, bodyR) || !WayOver(space, body.GetRid(), feet, topPt.Y, flPt)) continue;
                if (StartMantle(body, true, dir, flPt, topPt, 0.32f + 0.15f * h, false, walkSpeed, sprintSpeed, crouchSpeed))
                    return true;
            }

            // 3b) Mantle onto top ledge
            Vector3 land = new Vector3(topPt.X, topPt.Y, topPt.Z) + dir * (bodyR + 0.12f);
            using var ltQ = PhysicsRayQueryParameters3D.Create(land + Vector3.Up * 0.4f, land + Vector3.Down * 0.3f);
            ltQ.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var lt = space.IntersectRay(ltQ);
            if (lt.Count == 0) return false;
            Vector3 ltPt = lt["position"].AsVector3();
            if (Mathf.Abs(ltPt.Y - topPt.Y) > 0.12f || lt["normal"].AsVector3().Y < 0.75f) return false;

            bool stand = StandFree(space, body.GetRid(), ltPt, 1.75f, bodyR) && WayOver(space, body.GetRid(), feet, topPt.Y, ltPt);
            if (!stand && (!StandFree(space, body.GetRid(), ltPt, 1.05f, bodyR) || !WayOver(space, body.GetRid(), feet, topPt.Y, ltPt, 1.05f)))
                return false;
            return StartMantle(body, false, dir, ltPt, topPt, 0.38f + 0.16f * h, !stand, walkSpeed, sprintSpeed, crouchSpeed);
        }

        /// <summary>
        /// At the end of a pull: over the edge it brought us to. An ordinary ledge is caught from further below, and a
        /// parapet is crossed down onto the floor behind it (the roofs are walled round by thin ones).
        /// </summary>
        public bool TryLedgeAfterPull(CharacterBody3D body, Vector3 dir, float walkSpeed, float sprintSpeed, float crouchSpeed)
        {
            if (TryMantle(body, dir, walkSpeed, sprintSpeed, crouchSpeed, GrappleLedgeReach)) return true;
            if (body == null || Mantling || OnClimbWall || OnRope) return false;
            dir.Y = 0f;
            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null || dir.LengthSquared() < 1e-4f) return false;
            dir = dir.Normalized();
            Vector3 feet = body.GlobalPosition;
            var skip = new Godot.Collections.Array<Rid> { body.GetRid() };
            using var q = PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * 0.42f, feet + Vector3.Up * 0.42f + dir * 1.15f);
            q.Exclude = skip;
            var front = space.IntersectRay(q);
            if (front.Count == 0) return false;
            Vector3 face = front["position"].AsVector3();
            for (int i = 0; i < 4; i++)
            {
                Vector3 behind = face + dir * (0.72f + 0.25f * i);
                q.From = new Vector3(behind.X, feet.Y + GrappleLedgeReach, behind.Z);
                q.To = new Vector3(behind.X, feet.Y + MantleMin, behind.Z);
                var down = space.IntersectRay(q);
                if (down.Count == 0 || down["normal"].AsVector3().Y < 0.75f) continue;
                Vector3 floor = down["position"].AsVector3();
                // the top of what stands between, if anything does
                Vector3 over = face + dir * 0.12f;
                q.From = new Vector3(over.X, floor.Y + 1.8f, over.Z);
                q.To = new Vector3(over.X, floor.Y - 0.05f, over.Z);
                var rim = space.IntersectRay(q);
                float crest = rim.Count > 0 ? Mathf.Max(floor.Y, rim["position"].AsVector3().Y) : floor.Y;
                if (crest - feet.Y > GrappleLedgeReach + 1.7f) continue;   // up to the merlons
                if (!StandFree(space, body.GetRid(), floor, 1.75f, 0.36f) || !WayOver(space, body.GetRid(), feet, crest, floor)) continue;
                return StartMantle(body, false, dir, floor, new Vector3(face.X, crest, face.Z), 0.42f + 0.14f * (crest - feet.Y), false,
                    walkSpeed, sprintSpeed, crouchSpeed);
            }
            return false;
        }

        private bool StartMantle(CharacterBody3D body, bool vault, Vector3 dir, Vector3 to, Vector3 hand, float duration, bool crouchAfter,
            float walkSpeed, float sprintSpeed, float crouchSpeed)
        {
            _mantleFrom = body.GlobalPosition;
            _mantleTo = to;
            _mantleCrest = Mathf.Max(hand.Y, to.Y) + (vault ? 0.10f : 0.065f);
            float entry = Mathf.Max(0f, body.Velocity.Dot(dir));
            float exitSpeed = vault ? entry : Mathf.Min(entry * 0.75f, walkSpeed);
            if (crouchAfter) exitSpeed = Mathf.Min(exitSpeed, crouchSpeed);
            float tSprint = Mathf.Clamp((entry - 2f) / Mathf.Max(0.1f, sprintSpeed - 2f), 0f, 1f);
            float seconds = duration * Mathf.Lerp(1f, vault ? 0.78f : 0.88f, tSprint);
            float dist = new Vector2(to.X - _mantleFrom.X, to.Z - _mantleFrom.Z).Length();
            _mantleCarry = dist > 0.01f ? Mathf.Min(0.20f, exitSpeed * seconds * 0.29f / (2f * dist)) : 0f;

            _mantleVault = vault;
            _mantleDir = dir;
            _mantleHand = hand;
            _mantleExitSpeed = exitSpeed;
            _mantleDur = seconds;
            _mantleCrouch = crouchAfter;
            _mantleT = 0f;
            _mantleSide = -_mantleSide;
            _mantleWindow = 0f;
            _jumpBuf = _coyote = 0f;
            IsSliding = false;
            _grip = _lastGrip = default;
            StopWingsuit();
            return true;
        }

        private Vector3 MantleAt(float t)
        {
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(t / 0.36f, 0f, 1f));
            float step = Mathf.Clamp((t - 0.29f) / 0.50f, 0f, 1f);
            float tail = Mathf.Max(0f, (t - 0.71f) / 0.29f);
            float across = (1f - _mantleCarry) * step * step * (3f - 2f * step) + _mantleCarry * tail * tail;
            float drop = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((t - 0.81f) / 0.19f, 0f, 1f));
            Vector3 p = _mantleFrom.Lerp(_mantleTo, across);
            p.Y = Mathf.Lerp(Mathf.Lerp(_mantleFrom.Y, _mantleCrest, rise), _mantleTo.Y, drop);
            return p;
        }

        public bool TickMantle(CharacterBody3D body, float dt)
        {
            if (!Mantling || body == null) return false;
            float prev = MantleProgress;
            float end = Mathf.Min(1f, prev + dt / Mathf.Max(0.05f, _mantleDur));
            bool plant = prev < 0.28f && end >= 0.28f;

            body.GlobalPosition = MantleAt(end);
            _mantleT = end * _mantleDur;
            if (plant) OnStepAudio?.Invoke(body.GlobalPosition, 0.28f);

            float bump = Mathf.Sin(end * Mathf.Pi);
            MantlePitchDeg = Mathf.Lerp(-3f, 6f, Mathf.Clamp((end - 0.12f) / 0.53f, 0f, 1f)) * bump;
            MantleRollDeg = (_mantleVault ? 4f : 2.6f) * bump * _mantleSide;

            if (end >= 1f)
            {
                _mantleT = -1f;
                MantlePitchDeg = MantleRollDeg = 0f;
                body.Velocity = _mantleDir * _mantleExitSpeed + Vector3.Down;
                IsCrouching = _mantleCrouch;
                if (_mantleExitSpeed > 6f)
                    _landCarryT = Mathf.Max(_landCarryT, 0.18f);
                OnStepAudio?.Invoke(body.GlobalPosition, _mantleVault ? 0.46f : 0.35f);
            }
            return true;
        }

        // ---- Wall Climb (Snap-to-course, Shimmy, Corner, Window, Exit, Wall Leap) ----

        public bool StepParkourWall(CharacterBody3D body, SeatInputState input, Vector3 wish, Vector3 facing, float jumpVelocity, float dt)
        {
            _climbLockout = Mathf.Max(0f, _climbLockout - dt);
            TransferTime = Mathf.Max(0f, TransferTime - dt);
            _mantleWindow = Mathf.Max(0f, _mantleWindow - dt);
            _jumpBuf = Mathf.Max(0f, _jumpBuf - dt);
            if (input.JumpPressed) BufferJump();

            if (body == null)
            {
                ClimbMove = ParkourClimbMove.Free;
                return false;
            }

            bool onFloor = body.IsOnFloor();
            float forward = input.Move.Y;
            float sideways = input.Move.X;
            bool hurry = input.SprintHeld;

            if (!OnClimbWall)
            {
                if (onFloor)
                {
                    AirJumpUsed = false;
                    TransferTime = 0f;
                }
                bool transferring = TransferTime > 0f;
                if (Mantling || onFloor || _climbLockout > 0f ||
                    (!transferring && (forward < 0.15f || (!IsGliding && _jumpBuf <= 0f && _mantleWindow <= 0f))))
                    return false;
                if (transferring && body.GlobalPosition.DistanceSquaredTo(_transferFrom) < 0.91f)
                    return false;

                Vector3 reachOrigin = body.GlobalPosition + Vector3.Up * GripHeight;
                float horizSpeed = new Vector2(body.Velocity.X, body.Velocity.Z).Length();
                if (!TryReachWall(body, reachOrigin, facing, horizSpeed, transferring || IsGliding || _jumpBuf > 0f, out Grip contact))
                    return false;

                TransferTime = 0f;
                StopWingsuit();
                _lastGrip = _grip = contact;
                StartClimbMove(body, ParkourClimbMove.Catch, _grip.Feet, 0.15f, hurry, low: false);
            }
            else if (_grip.Wall == null || !GodotObject.IsInstanceValid(_grip.Wall) || !_grip.Wall.IsInsideTree() || input.CrouchPressed)
            {
                LeaveWall(body, _grip.Normal * 1.1f + Vector3.Down * 1.7f);
                return false;
            }
            else if (ClimbMove == ParkourClimbMove.Hold)
            {
                if (_jumpBuf > 0f)
                {
                    JumpFromWall(body, forward, sideways, wish, facing, jumpVelocity);
                    return false;
                }
                AdvanceClimb(body, forward, sideways, hurry);
                _jumpBuf = 0f;
            }

            body.Velocity = Vector3.Zero;
            _coyote = 0f;
            IsCrouching = LowClimb;
            IsSliding = false;

            if (ClimbMove == ParkourClimbMove.Hold) return true;

            _climbTime += dt;
            float t = _climbDuration > 1e-4f ? Mathf.Clamp(_climbTime / _climbDuration, 0f, 1f) : 1f;
            // a step keeps half its pace at its ends, so that steps one after the other flow into each other instead of
            // stopping dead at every hold; a corner is one curve round its point, not two moves with a stop between
            float eased = Mathf.SmoothStep(0f, 1f, t);
            Vector3 target = ClimbMove switch
            {
                ParkourClimbMove.Exit => ExitAt(t),
                ParkourClimbMove.Corner => _climbFrom.Lerp(_climbOver, eased).Lerp(_climbOver.Lerp(_climbTo, eased), eased),
                ParkourClimbMove.Step => _climbFrom.Lerp(_climbTo, Mathf.Lerp(t, eased, 0.5f)),
                _ => _climbFrom.Lerp(_climbTo, eased)
            };

            Vector3 prev = body.GlobalPosition;
            body.GlobalPosition = target;
            if (t >= 1f)
            {
                if (ClimbMove == ParkourClimbMove.Exit)
                {
                    LeaveWall(body, Vector3.Down * 0.8f);
                    OnStepAudio?.Invoke(body.GlobalPosition, 0.42f);
                }
                else
                {
                    // only the catch jolts the view: a nod at every hold of a climb made it shake
                    if (ClimbMove == ParkourClimbMove.Catch) OnCameraKick?.Invoke(0.36f, 0f, 13f);
                    ClimbMove = ParkourClimbMove.Hold;
                    AirJumpUsed = false;
                    OnStepAudio?.Invoke(_grip.Point, 0.13f);
                }
            }
            return true;
        }

        private bool TryReachWall(CharacterBody3D body, Vector3 reach, Vector3 facing, float horizSpeed, bool longReach, out Grip contact)
        {
            float baseDist = TransferTime > 0f ? ReachTransfer : longReach ? ReachLong : ReachNear;
            float dist = Mathf.Max(baseDist, Mathf.Min(ReachMax, baseDist + ReachPerSpeed * Mathf.Max(0f, horizSpeed - FastFrom)));
            if (ReachGrip(body, reach, facing, dist, out contact)) return true;
            if (!longReach) return false;
            if (ReachGrip(body, reach + Vector3.Up * 0.29f, facing, dist, out contact) ||
                ReachGrip(body, reach - Vector3.Up * 0.28f, facing, dist, out contact))
                return true;
            if (TransferTime <= 0f && !IsGliding) return false;
            Vector3 left21 = facing.Rotated(Vector3.Up, Mathf.DegToRad(21f));
            Vector3 right21 = facing.Rotated(Vector3.Up, Mathf.DegToRad(-21f));
            if (ReachGrip(body, reach, left21, dist, out contact) ||
                ReachGrip(body, reach, right21, dist, out contact))
                return true;
            return TransferTime > 0f && !_transferAcross && ReachGrip(body, reach, -_grip.Normal, dist, out contact);
        }

        private bool ReachGrip(CharacterBody3D body, Vector3 origin, Vector3 facing, float dist, out Grip contact)
        {
            if (!FindGrip(body, origin, facing, dist, out contact)) return false;
            if (TransferTime > 0f && contact.Wall == _grip.Wall &&
                ((_transferAcross && contact.Normal.Dot(_grip.Normal) > 0.9f) ||
                 contact.Point.DistanceSquaredTo(_grip.Point) < 0.36f))
                return false;
            return ClimbClear(body, body.GlobalPosition, contact.Feet);
        }

        private bool FindGrip(CharacterBody3D body, Vector3 origin, Vector3 toward, float distance, out Grip grip)
        {
            grip = default;
            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null) return false;
            using var q = PhysicsRayQueryParameters3D.Create(origin, origin + toward.Normalized() * distance);
            q.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var hit = space.IntersectRay(q);
            if (hit.Count == 0) return false;

            Vector3 hitN = hit["normal"].AsVector3();
            if (Mathf.Abs(hitN.Y) > 0.3f) return false;
            GodotObject colObj = hit["collider"].AsGodotObject();
            if (colObj is CharacterBody3D || colObj is RigidBody3D) return false;
            if (IsSandCollider != null && IsSandCollider(colObj)) return false;
            if (IsGlassCollider != null && IsGlassCollider(colObj)) return false;

            Vector3 normal = new Vector3(hitN.X, 0f, hitN.Z).Normalized();
            if ((-toward.Normalized()).Dot(normal) < 0.35f) return false;

            Vector3 hitPt = hit["position"].AsVector3();
            Node3D wallNode = colObj as Node3D;
            if (wallNode != null)
            {
                float baseY = wallNode.GlobalPosition.Y;
                float snap = baseY + Mathf.Round((hitPt.Y - baseY) / ClimbCourse) * ClimbCourse;
                Vector3 snapOrig = origin + Vector3.Up * (snap - hitPt.Y);
                using var qSnap = PhysicsRayQueryParameters3D.Create(snapOrig, snapOrig + toward.Normalized() * distance);
                qSnap.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
                var inset = space.IntersectRay(qSnap);
                if (inset.Count > 0 && inset["collider"].AsGodotObject() == colObj &&
                    inset["normal"].AsVector3().Dot(hitN) > 0.85f)
                {
                    hitPt = inset["position"].AsVector3();
                }
            }

            grip = new Grip { Wall = wallNode, Point = hitPt, Normal = normal };
            return true;
        }

        private void JumpFromWall(CharacterBody3D body, float forward, float sideways, Vector3 wish, Vector3 facing, float jumpVelocity)
        {
            float tangent = Mathf.Abs(sideways) > 0.15f ? sideways : 0f;
            bool rising = forward > 0.15f;
            bool directed = rising || Mathf.Abs(tangent) > 0.15f;
            Vector3 along = _grip.Normal.Cross(Vector3.Up).Normalized();
            bool across = rising && facing.Dot(_grip.Normal) > 0.32f;
            Vector3 launch = across
                ? facing * 7.4f + along * tangent * 2f
                : directed
                    ? _grip.Normal * (rising ? 0.9f : 1.6f) + along * tangent * 6.4f
                    : (_grip.Normal + (wish - _grip.Normal * wish.Dot(_grip.Normal)) * 0.42f).Normalized() * 4.6f;

            _transferFrom = body.GlobalPosition;
            LeaveWall(body, launch + Vector3.Up * jumpVelocity * (rising ? 1.46f : directed ? 1.08f : 1f));
            if (directed)
            {
                _climbLockout = 0.17f;
                TransferTime = TransferWindow;
                _transferAcross = across;
                RightHandLeads = Mathf.Abs(tangent) > 0.15f ? tangent > 0f : !RightHandLeads;
                FovKickDeg += rising ? 4f : 2.8f;
            }
        }

        private void AdvanceClimb(CharacterBody3D body, float forward, float sideways, bool hurry)
        {
            Vector3 along = _grip.Normal.Cross(Vector3.Up).Normalized();
            Vector3 lateral = along * Mathf.Sign(sideways);
            float vertical = Mathf.Abs(forward) > 0.15f ? Mathf.Sign(forward) : 0f;
            bool movingSide = Mathf.Abs(sideways) > 0.15f;
            if (vertical == 0f && !movingSide) return;

            if (movingSide && vertical == 0f && TryClimbExit(body, lateral, lateral: true, hurry)) return;
            if (vertical > 0f && !movingSide && TryWindowEntry(body, hurry)) return;

            Vector3 offset = (Vector3.Up * vertical + (movingSide ? lateral : Vector3.Zero)) * ClimbCourse;
            Vector3 probe = _grip.Point + offset + _grip.Normal * (WallDistance + 0.12f);
            if (FindGrip(body, probe, -_grip.Normal, 0.95f, out Grip next) && ClimbClear(body, body.GlobalPosition, next.Feet))
            {
                _lastGrip = _grip;
                _grip = next;
                RightHandLeads = movingSide ? sideways > 0f : !RightHandLeads;
                StartClimbMove(body, ParkourClimbMove.Step, _grip.Feet, 0.24f, hurry, low: false);
                return;
            }

            if (movingSide && vertical == 0f && WrapClimbCorner(body, lateral, sideways > 0f, hurry)) return;
            if (vertical > 0f) TryClimbExit(body, -_grip.Normal, lateral: false, hurry);
        }

        private bool WrapClimbCorner(CharacterBody3D body, Vector3 side, bool right, bool hurry)
        {
            Vector3 search = _grip.Point + side * 0.78f - _grip.Normal * 0.30f;
            if (!FindGrip(body, search, -side, 0.70f, out Grip next) || next.Normal.Dot(side) < 0.80f) return false;
            Vector3 corner = _grip.Feet + side * (next.Point - _grip.Point).Dot(side) + next.Normal * WallDistance;
            if (!ClimbClear(body, body.GlobalPosition, corner) || !ClimbClear(body, corner, next.Feet)) return false;

            _climbOver = corner;
            _lastGrip = _grip;
            _grip = next;
            RightHandLeads = right;
            StartClimbMove(body, ParkourClimbMove.Corner, _grip.Feet, 0.42f, hurry, low: false);
            return true;
        }

        private bool TryWindowEntry(CharacterBody3D body, bool hurry)
        {
            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null) return false;
            Vector3 inward = -_grip.Normal;
            Vector3 from = body.GlobalPosition;
            Vector3 opening = _grip.Point + Vector3.Up * 0.65f;

            using var qOpen = PhysicsRayQueryParameters3D.Create(opening - inward * 0.18f, opening + inward * 0.87f);
            qOpen.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            if (space.IntersectRay(qOpen).Count > 0) return false;

            using var qSill = PhysicsRayQueryParameters3D.Create(opening + inward * 0.14f, opening + inward * 0.14f + Vector3.Down * 1.2f);
            qSill.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var sill = space.IntersectRay(qSill);
            if (sill.Count == 0 || sill["normal"].AsVector3().Y < 0.68f) return false;

            Vector3 sillPt = sill["position"].AsVector3();
            Vector3 inside = sillPt + inward * 0.96f;
            using var qFloor = PhysicsRayQueryParameters3D.Create(inside + Vector3.Up * 0.25f, inside + Vector3.Down * 1.7f);
            qFloor.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var floor = space.IntersectRay(qFloor);
            if (floor.Count == 0 || floor["normal"].AsVector3().Y < 0.7f) return false;
            if (IsSandCollider != null && IsSandCollider(floor["collider"].AsGodotObject())) return false;
            Vector3 floorPt = floor["position"].AsVector3();
            if (floorPt.Y > sillPt.Y - 0.18f) return false;

            float y = sillPt.Y + 0.07f;
            Vector3 lift = new Vector3(from.X, y, from.Z);
            Vector3 over = new Vector3(inside.X, y, inside.Z);
            Vector3 land = floorPt + Vector3.Up * 0.045f;
            if (!ClimbClear(body, from, lift, 1.05f) || !ClimbClear(body, lift, over, 1.05f) || !ClimbClear(body, over, land, 1.05f))
                return false;

            _climbLift = lift;
            _climbOver = over;
            StartClimbMove(body, ParkourClimbMove.Exit, land, 0.68f, hurry, low: true);
            return true;
        }

        private bool TryClimbExit(CharacterBody3D body, Vector3 direction, bool lateral, bool hurry)
        {
            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null) return false;
            Vector3 from = body.GlobalPosition;
            float rise = lateral ? 1.35f : 2.55f;
            Vector3 approach = from + direction * (lateral ? 1.03f : 1.64f);
            using var qSup = PhysicsRayQueryParameters3D.Create(approach + Vector3.Up * rise, approach + Vector3.Down * 0.35f);
            qSup.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            var sup = space.IntersectRay(qSup);
            if (sup.Count == 0 || sup["normal"].AsVector3().Y < 0.7f) return false;
            if (IsSandCollider != null && IsSandCollider(sup["collider"].AsGodotObject())) return false;
            Vector3 supPt = sup["position"].AsVector3();
            if (supPt.Y < from.Y + (lateral ? 0.10f : 0.16f)) return false;

            float lift = Mathf.Max(from.Y, supPt.Y + 0.09f);
            if (!lateral)
            {
                Vector3 edgeStart = _grip.Point + direction * 0.13f + Vector3.Up * 0.85f;
                using var qEdge = PhysicsRayQueryParameters3D.Create(edgeStart, edgeStart + Vector3.Down * 1.45f);
                qEdge.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
                var edge = space.IntersectRay(qEdge);
                if (edge.Count > 0)
                    lift = Mathf.Max(lift, edge["position"].AsVector3().Y + 0.09f);
            }
            Vector3 up = new Vector3(from.X, lift, from.Z);
            Vector3 over = new Vector3(approach.X, lift, approach.Z);
            Vector3 land = supPt + Vector3.Up * 0.045f;
            if (!ClimbClear(body, from, up) || !ClimbClear(body, up, over) || !ClimbClear(body, over, land))
                return false;

            _climbLift = up;
            _climbOver = over;
            StartClimbMove(body, ParkourClimbMove.Exit, land, lateral ? 0.46f : 0.75f, hurry, low: false);
            return true;
        }

        // up, over and down in one movement: the body starts across as the rise ends (by then within a few centimetres of
        // its top) and settles onto the floor as it arrives, instead of stopping at each corner of the path
        private Vector3 ExitAt(float t)
        {
            static float Ease(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp(x, 0f, 1f));
            float rise = Ease(t / 0.52f), across = Ease((t - 0.38f) / 0.47f), down = Ease((t - 0.82f) / 0.18f);
            var flat = new Vector3(_climbFrom.X, 0f, _climbFrom.Z).Lerp(new Vector3(_climbOver.X, 0f, _climbOver.Z), across);
            flat = flat.Lerp(new Vector3(_climbTo.X, 0f, _climbTo.Z), down);
            float y = Mathf.Lerp(Mathf.Lerp(_climbFrom.Y, _climbLift.Y, rise), _climbTo.Y, down);
            return new Vector3(flat.X, y, flat.Z);
        }

        private void StartClimbMove(CharacterBody3D body, ParkourClimbMove move, Vector3 to, float duration, bool hurry, bool low)
        {
            ClimbMove = move;
            LowClimb = low;
            _climbFrom = body.GlobalPosition;
            _climbTo = to;
            _climbDuration = move == ParkourClimbMove.Catch ? duration : (hurry ? duration * HurryScale : duration);
            _climbTime = 0f;
            _jumpBuf = 0f;
            _mantleWindow = 0f;
        }

        private void LeaveWall(CharacterBody3D body, Vector3 velocity)
        {
            ClimbMove = ParkourClimbMove.Free;
            _climbLockout = 0.25f;
            _jumpBuf = _mantleWindow = 0f;
            body.Velocity = velocity;
        }

        private static bool ClimbClear(CharacterBody3D body, Vector3 from, Vector3 to, float bodyHeight = 1.75f)
        {
            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null) return true;
            if (!StandFree(space, body.GetRid(), to, bodyHeight, 0.34f)) return false;
            return SweepClear(space, body.GetRid(), bodyHeight, from, to);
        }

        // the way over an edge is open: the whole body goes up, across just above the top and down onto the floor behind
        // without passing through anything (a wall met at the height of a floor behind it is not an edge to climb, nor is
        // a window too low for the body: a line at one height let the rest of the body through them)
        private static bool WayOver(PhysicsDirectSpaceState3D space, Rid exclude, Vector3 feet, float topY, Vector3 land, float height = 1.75f)
        {
            float y = Mathf.Max(topY, land.Y) + 0.15f;
            return SweepClear(space, exclude, height, feet, new Vector3(feet.X, y, feet.Z), new Vector3(land.X, y, land.Z), land);
        }

        private const float SweepRadius = 0.2f, SweepLift = 0.12f;

        /// <summary>Whether a body of that height can be carried from point to point (the feet) without passing through
        /// anything: a capsule thinner than the body, its foot just off the ground, swept along each stretch. The moves that
        /// place the body by hand (a vault, a climb) are checked this way; a ray at one height let walls through.</summary>
        private static bool SweepClear(PhysicsDirectSpaceState3D space, Rid exclude, float height, params Vector3[] path)
        {
            float tall = Mathf.Max(2f * SweepRadius + 0.02f, height - SweepLift - 0.05f);
            using var capsule = new CapsuleShape3D { Radius = SweepRadius, Height = tall };
            using var q = new PhysicsShapeQueryParameters3D
            {
                Shape = capsule,
                Exclude = new Godot.Collections.Array<Rid> { exclude }
            };
            Vector3 up = Vector3.Up * (SweepLift + tall * 0.5f);
            for (int i = 0; i + 1 < path.Length; i++)
            {
                Vector3 motion = path[i + 1] - path[i];
                if (motion.LengthSquared() < 1e-6f) continue;
                q.Transform = new Transform3D(Basis.Identity, path[i] + up);
                q.Motion = motion;
                float[] cast = space.CastMotion(q);
                if (cast.Length == 0 || cast[0] >= 0.999f) continue;
                // already touching something where it starts (a lip under the foot): that is not the way being blocked, so
                // the rest of the stretch is tried from a little further on
                if (cast[0] <= 0f && space.IntersectShape(q, 1).Count > 0)
                {
                    float nudge = Mathf.Min(0.12f, motion.Length() * 0.5f);
                    Vector3 on = motion.Normalized() * nudge;
                    q.Transform = new Transform3D(Basis.Identity, path[i] + on + up);
                    q.Motion = motion - on;
                    cast = space.CastMotion(q);
                    if (cast.Length == 0 || cast[0] >= 0.999f || (cast[0] <= 0f && space.IntersectShape(q, 1).Count > 0)) continue;
                }
                return false;
            }
            return true;
        }

        private static bool StandFree(PhysicsDirectSpaceState3D space, Rid exclude, Vector3 at, float height, float r)
        {
            using var q1 = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * (r + 0.05f), at + Vector3.Up * (height - 0.05f));
            q1.Exclude = new Godot.Collections.Array<Rid> { exclude };
            return space.IntersectRay(q1).Count == 0;
        }

        // ---- Slide ----

        public void UpdateSlide(CharacterBody3D body, bool allowed, bool grounded, bool wantCrouch, bool sprintInput, float horizSpeed, float dt)
        {
            bool canBuffer = allowed || (Mantling && _mantleVault);
            if (!canBuffer || !wantCrouch || _jumpBuf > 0f) _slideBufferT = 0f;
            else if (!_slideCrouchHeld) _slideBufferT = SlideBuffer;
            else _slideBufferT -= dt;
            _slideCrouchHeld = wantCrouch;

            if (allowed && grounded && _slideBufferT > 0f && !IsSliding &&
                (sprintInput || _landCarryT > 0f) && horizSpeed > 4.4f)
            {
                StartSlide(body.GlobalPosition, SlideSeconds);
                // the drop into the slide throws the body forward a little: it starts faster than the run it came from
                Vector3 v = body.Velocity;
                float boost = Mathf.Min(horizSpeed * (SlideBoost - 1f), 1.6f) / Mathf.Max(0.01f, horizSpeed);
                body.Velocity = new Vector3(v.X * (1f + boost), v.Y, v.Z * (1f + boost));
            }

            if (IsSliding)
            {
                // a bump of the sand under a slide is not the end of it: only a real drop is
                _slideAirT = grounded ? 0f : _slideAirT + dt;
                _slideT -= dt;
                if (!allowed || _slideAirT > 0.16f || _slideT <= 0f || horizSpeed < SlideMinSpeed || _jumpBuf > 0f)
                    IsSliding = false;
            }
            IsCrouching = IsSliding || (!OnRope && (wantCrouch || (Mantling && _mantleCrouch)));

            float targetView = IsSliding ? Mathf.Lerp(0.55f, 1f, Mathf.Clamp((horizSpeed - SlideMinSpeed) / 10f, 0f, 1f)) : 0f;
            SlideViewAmount = Mathf.Lerp(SlideViewAmount, targetView, 1f - Mathf.Exp(-dt * (IsSliding ? 17f : 10f)));
            Vector3 right = body != null ? -body.GlobalTransform.Basis.X : Vector3.Right; // the body's right is -X: Handedness
            float bankTarget = IsSliding && body != null ? Mathf.Clamp(body.Velocity.Dot(right) * -0.65f, -2.2f, 2.2f) : 0f;
            SlideBankDeg = Mathf.Lerp(SlideBankDeg, bankTarget, 1f - Mathf.Exp(-dt * 12f));
        }

        private void StartSlide(Vector3 pos, float duration)
        {
            IsSliding = IsCrouching = true;
            _slideT = _slideDuration = duration;
            _slideAirT = _slideDustT = _slideBufferT = 0f;
            OnStepAudio?.Invoke(pos, 0.35f);
        }

        public void MoveSlide(CharacterBody3D body, Vector3 wish, float wishAmount, float gravity, float sprintSpeed, float dt)
        {
            if (body == null) return;
            Vector3 vel = body.Velocity;
            Vector3 horiz = new Vector3(vel.X, 0f, vel.Z);
            float speed = horiz.Length();
            Vector3 dir = speed > 0.01f ? horiz / speed : -body.GlobalTransform.Basis.Z;
            if (wishAmount > 0.01f && wish.LengthSquared() > 0.001f)
                dir = dir.Slerp(wish.Normalized(), Mathf.Clamp(wishAmount * 2.5f * dt, 0f, 1f)).Normalized();

            if (body.IsOnFloor())
            {
                Vector3 groundN = body.GetFloorNormal();
                float along = dir.Dot(groundN);
                float downhillGrade = Mathf.Max(0f, along / Mathf.Max(0.25f, groundN.Y));
                float slope = along * groundN.Y;
                float progress = 1f - Mathf.Clamp(_slideT / Mathf.Max(0.05f, _slideDuration), 0f, 1f);
                float drag = (1.4f + 3.7f * progress) * 1.0f;
                speed = Mathf.Max(0f, Mathf.Min(Mathf.Max(speed, sprintSpeed * 1.45f), speed + (gravity * slope - drag) * dt));
                vel.Y = -Mathf.Max(2.5f, speed * downhillGrade + 1.15f);
            }
            vel.X = dir.X * speed;
            vel.Z = dir.Z * speed;
            body.Velocity = vel;
            body.MoveAndSlide();

            if (body.IsOnWall() && new Vector2(body.Velocity.X, body.Velocity.Z).Length() < SlideMinSpeed)
                IsSliding = false;

            if (IsSliding && !_landRolling && body.IsOnFloor())
            {
                _slideDustT -= dt;
                if (_slideDustT <= 0f)
                {
                    _slideDustT = 0.14f;
                    OnSlideDust?.Invoke(body.GlobalPosition, speed);
                }
            }
        }

        // ---- Landing ----

        public void LandingTick(CharacterBody3D body, bool onFoot, float dt)
        {
            float ease = Mathf.Exp(-LandRecovery * dt);
            LandDrop *= ease;
            LandNodDeg *= ease;
            LandTiltDeg *= ease;
            if (_landCarryT > 0f) _landCarryT -= dt;
            if (_landRollArmed > 0f) _landRollArmed -= dt;
            if (_landRolling && !IsSliding) _landRolling = false;

            if (!onFoot || body == null)
            {
                _landAir = false;
                _landAirT = 0f;
                _landFall = 0f;
                _landRollArmed = 0f;
                _wasGrounded = false;
                return;
            }

            if (_landRolling && body.IsOnFloor())
            {
                _landDustT -= dt;
                float hs = new Vector2(body.Velocity.X, body.Velocity.Z).Length();
                if (_landDustT <= 0f && hs >= 3f)
                {
                    _landDustT = 0.14f;
                    OnSlideDust?.Invoke(body.GlobalPosition, hs);
                }
            }

            bool grounded = body.IsOnFloor();
            if (!grounded)
            {
                _landAirT += dt;
                if (_landAirT > 0.12f) _landAir = true;
                _landFall = Mathf.Max(_landFall, -body.Velocity.Y);
                _wasGrounded = false;
                return;
            }

            if (_landAir && !_wasGrounded)
            {
                float fall = Mathf.Max(_landFall, -body.Velocity.Y);
                float hs = new Vector2(body.Velocity.X, body.Velocity.Z).Length();
                bool felt = fall > LandFeltFrom;
                bool roll = _landRollArmed > 0f && hs >= LandRollMinSpeed;
                if (roll) _landRollArmed = 0f;
                float k = Mathf.Clamp((fall - LandFeltFrom) / (LandFullAt - LandFeltFrom), 0f, 1f);
                if (hs >= LandCarryMinSpeed)
                    _landCarryT = Mathf.Max(_landCarryT, 0.3f + 0.4f * (hs > 8f ? 1f : k));

                if (felt || roll)
                {
                    LandingCount++;
                    OnLandingEffect?.Invoke(body.GlobalPosition, Mathf.Max(k, roll ? 0.6f : 0f), hs);
                    LandDrop = Mathf.Max(LandDrop, 0.04f + 0.16f * k);
                    LandNodDeg = Mathf.Max(LandNodDeg, 1.5f + 4.5f * k);
                    FovKickDeg = Mathf.Max(FovKickDeg, 2f + 4f * k);
                    _landCarryT = Mathf.Max(_landCarryT, 0.3f + 0.4f * (hs > 8f ? 1f : k));

                    if (roll)
                    {
                        StartSlide(body.GlobalPosition, LandRollSeconds);
                        _landRolling = true;
                        _landDustT = 0f;
                        _landSide = -_landSide;
                        LandTiltDeg = 7f * _landSide;
                        LandNodDeg = Mathf.Max(LandNodDeg, 5f);
                        FovKickDeg = Mathf.Max(FovKickDeg, 7f);
                        _landCarryT = Mathf.Max(_landCarryT, LandRollSeconds + 0.6f);
                    }
                }
            }
            _landAir = false;
            _landAirT = 0f;
            _landFall = 0f;
            _wasGrounded = true;
        }

        // ---- Wingsuit ----

        public bool CanOpenWingsuit(CharacterBody3D body)
        {
            if (body == null || body.IsOnFloor() || OnClimbWall || Mantling || body.Velocity.Y >= -2.8f)
                return false;
            var space = body.GetWorld3D()?.DirectSpaceState;
            if (space == null) return true;
            using var q = PhysicsRayQueryParameters3D.Create(body.GlobalPosition + Vector3.Up * 0.2f, body.GlobalPosition + Vector3.Down * 3.8f);
            q.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            return space.IntersectRay(q).Count == 0;
        }

        public bool StepWingsuit(CharacterBody3D body, SeatInputState input, Vector3 facing, float pitchRad, float gravity, float dt)
        {
            if (body == null) return false;
            bool held = input.JumpHeld;
            if (!held || body.IsOnFloor()) _wingBlocked = false;

            if (!held || input.CrouchHeld || body.IsOnFloor() || OnClimbWall || Mantling || OnRope)
            {
                StopWingsuit();
            }
            else if (!IsGliding && !_wingBlocked && (AllowDesertMoves == null || AllowDesertMoves()))
            {
                _wingHold = CanOpenWingsuit(body) && _jumpBuf <= 0f ? _wingHold + dt : 0f;
                if (_wingHold >= 0.14f)
                {
                    _wingHeading = new Vector3(facing.X, 0f, facing.Z).Normalized();
                    if (_wingHeading.LengthSquared() < 0.01f) _wingHeading = Vector3.Forward;
                    IsGliding = true;
                    FovKickDeg += 3f;
                    OnGlideChanged?.Invoke(true, body.Velocity.Length());
                }
            }

            WingAmount = Mathf.MoveToward(WingAmount, IsGliding ? 1f : 0f, dt / (IsGliding ? 0.24f : 0.20f));
            if (!IsGliding)
            {
                WingBankDeg = Mathf.MoveToward(WingBankDeg, 0f, 40f * dt);
                RisingAir = 0f;
                return false;
            }

            Vector3 flatFacing = new Vector3(facing.X, 0f, facing.Z).Normalized();
            if (flatFacing.LengthSquared() < 0.01f) flatFacing = _wingHeading;
            float errDeg = Mathf.RadToDeg(_wingHeading.SignedAngleTo(flatFacing, Vector3.Up));
            float turnStep = Mathf.DegToRad(105f) * dt;
            float turnRad = Mathf.Clamp(Mathf.DegToRad(errDeg), -turnStep, turnStep);
            _wingHeading = _wingHeading.Rotated(Vector3.Up, turnRad).Normalized();
            WingBankDeg = Mathf.Lerp(WingBankDeg, Mathf.Clamp(-errDeg * 0.45f, -15f, 15f), 1f - Mathf.Exp(-6f * dt));

            // Godot pitchRad: negative = looking down (dive), positive = looking up (flare)
            float dive = Mathf.Clamp(-pitchRad / 0.80f, 0f, 1f);
            float flare = Mathf.Clamp(pitchRad / 0.55f, 0f, 1f);
            float targetSpeed = Mathf.Lerp(9.2f, 17.4f, dive) - 3.5f * flare;
            Vector3 horiz = new Vector3(body.Velocity.X, 0f, body.Velocity.Z);
            float lift = flare * Mathf.Clamp((horiz.Length() - 5.7f) / (12f - 5.7f), 0f, 1f);
            float descent = Mathf.Lerp(3.7f, 9.2f, dive) - 2.8f * lift + Mathf.Abs(WingBankDeg) * 0.040f;

            horiz = horiz.MoveToward(_wingHeading * targetSpeed, (flare > 0f ? 10f : 16f) * dt);
            // warm air rising (a column beside an island) carries the suit up, softly, as air does
            RisingAir = Updraft?.Invoke(body.GlobalPosition) ?? 0f;
            float vert = Mathf.Lerp(body.Velocity.Y, RisingAir - descent, 1f - Mathf.Exp(-(RisingAir > 0f ? 2.6f : 7f) * dt));
            body.Velocity = new Vector3(horiz.X, vert, horiz.Z);
            body.MoveAndSlide();

            if (body.IsOnFloor() || body.IsOnWall())
            {
                Vector3 afterHoriz = new Vector3(body.Velocity.X, 0f, body.Velocity.Z);
                if (!body.IsOnFloor() && afterHoriz.Length() > 7.5f)
                    afterHoriz = afterHoriz.Normalized() * 7.5f;
                body.Velocity = new Vector3(afterHoriz.X, -0.6f, afterHoriz.Z);
                _wingBlocked = true;
                StopWingsuit();
                if (body.IsOnFloor()) OnStepAudio?.Invoke(body.GlobalPosition, 0.54f);
            }
            return IsGliding;
        }

        public void StopWingsuit()
        {
            if (IsGliding)
                OnGlideChanged?.Invoke(false, 0f);
            IsGliding = false;
            RisingAir = 0f;
            _wingHold = 0f;
        }

        public void UpdateStow(float dt)
        {
            bool busy = Mantling || OnClimbWall || IsGliding || TransferTime > 0f;
            ParkourStow = Mathf.MoveToward(ParkourStow, busy ? 1f : 0f, dt / (busy ? 0.12f : 0.20f));
        }

        public void TickVisualState(float dt)
        {
            FovKickDeg *= Mathf.Max(0f, 1f - 6f * dt);
        }

        /// <summary>Backwards-compatible static wall climb helper.</summary>
        public static bool StepWallClimb(CharacterBody3D body, float dt, out bool climbingWall, SeatInputState? inputOverride = null)
        {
            SeatInputState input = inputOverride ?? SeatInputState.Empty(0);
            climbingWall = false;
            if (body.IsOnFloor() || !body.IsOnWall() || input.Move.Y <= 0.1f)
                return false;

            climbingWall = true;
            float speed = input.SprintHeld ? 6.8f : 4.6f;
            Vector3 vel = body.Velocity;
            vel.Y = speed;
            body.Velocity = vel;
            body.MoveAndSlide();
            return true;
        }

        /// <summary>Backwards-compatible static wingsuit helper.</summary>
        public static bool StepWingsuit(CharacterBody3D body, Camera3D cam, float dt, out bool gliding, SeatInputState? inputOverride = null)
        {
            SeatInputState input = inputOverride ?? SeatInputState.Empty(0);
            gliding = false;
            if (body.IsOnFloor() || body.Velocity.Y > -4.5f || !input.JumpHeld || cam == null)
                return false;

            gliding = true;
            Vector3 fwd = -cam.GlobalTransform.Basis.Z;
            float dive = Mathf.Clamp(-fwd.Y, -0.4f, 0.9f);
            float glideSpeed = Mathf.Lerp(16f, 34f, Mathf.Clamp(dive, 0f, 1f));
            float sinkRate = Mathf.Lerp(2.4f, 11.5f, Mathf.Clamp(dive, 0f, 1f));

            Vector3 horiz = new Vector3(fwd.X, 0f, fwd.Z).Normalized();
            Vector3 target = new Vector3(horiz.X * glideSpeed, -sinkRate, horiz.Z * glideSpeed);
            body.Velocity = body.Velocity.Lerp(target, Mathf.Clamp(dt * 4.5f, 0f, 1f));
            body.MoveAndSlide();
            return true;
        }
    }
}
