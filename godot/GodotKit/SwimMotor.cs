using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable swimming and underwater diving motor consuming SeatInputState.
    /// Implements surface front-crawl, treading, underwater breaststroke pull, dive pitch,
    /// damped buoyancy, and stroke splash/bubble callbacks.
    /// </summary>
    public sealed class SwimMotor
    {
        public const float DefaultSwimSpeed = 2.65f;
        public const float FloatDepth = 1.32f;
        public const float StrokeCatchPhase = 0.035f;

        public bool IsSwimming { get; private set; }
        public bool IsUnderwater { get; private set; }
        public float Phase { get; private set; }
        public float Effort { get; private set; }
        public float SwimYaw { get; private set; }
        public float Turn { get; private set; }
        public float SurfaceY { get; private set; }
        public float Submersion { get; private set; }
        public float DivePitchDeg { get; private set; }

        private float _entrySink;
        private float _depthTarget = FloatDepth;
        private float _bubbleTimer;

        public Action<Vector3, float> OnEntrySplash;
        public Action<Vector3, bool> OnStroke;
        public Action<Vector3> OnBubbles;

        public void Reset()
        {
            IsSwimming = false;
            IsUnderwater = false;
            Effort = 0f;
            Turn = 0f;
            _entrySink = 0f;
            Submersion = 0f;
            DivePitchDeg = 0f;
            _depthTarget = FloatDepth;
            _bubbleTimer = 0f;
        }

        public bool Step(
            CharacterBody3D body,
            float? waterSurfaceY,
            float groundHeightY,
            SeatInputState input,
            float playerYawRad,
            float eyeHeight,
            float dt,
            float swimSpeed = DefaultSwimSpeed,
            bool downed = false)
        {
            if (body == null || !waterSurfaceY.HasValue)
            {
                if (IsSwimming)
                {
                    IsSwimming = false;
                    IsUnderwater = false;
                    Submersion = 0f;
                    DivePitchDeg = 0f;
                }
                return false;
            }

            float surface = waterSurfaceY.Value;
            float depth = Mathf.Max(0f, surface - groundHeightY);
            Vector3 p = body.GlobalPosition;
            bool wet = p.Y < surface - 0.06f && p.Y >= surface - depth - 0.65f;
            bool wantSwim = wet && depth >= (IsSwimming ? 1.02f : 1.42f) && (IsSwimming || p.Y <= surface - 0.96f);

            if (wantSwim != IsSwimming)
            {
                IsSwimming = wantSwim;
                if (wantSwim)
                {
                    float entry = Mathf.Clamp((-body.Velocity.Y - 1.8f) / (9f - 1.8f), 0f, 1f);
                    Vector3 horizEntry = new Vector3(body.Velocity.X, 0f, body.Velocity.Z);
                    if (horizEntry.Length() > swimSpeed)
                        horizEntry = horizEntry.Normalized() * swimSpeed;
                    body.Velocity = new Vector3(horizEntry.X, -entry * 1.1f, horizEntry.Z);
                    SwimYaw = playerYawRad;
                    Phase = 0.88f;
                    SurfaceY = surface;
                    _depthTarget = FloatDepth;
                    _entrySink = 0.17f * entry;
                    _bubbleTimer = 0f;
                    OnEntrySplash?.Invoke(new Vector3(p.X, surface + 0.02f, p.Z), 0.42f + entry * 0.9f);
                }
                else
                {
                    Vector3 v = body.Velocity;
                    v.Y = Mathf.Min(0f, v.Y);
                    body.Velocity = v;
                    IsUnderwater = false;
                    Submersion = 0f;
                    DivePitchDeg = 0f;
                    return false;
                }
            }

            if (!IsSwimming)
            {
                IsUnderwater = false;
                return false;
            }

            // Compute wish direction from seat input in player's facing frame
            Vector3 wishLocal = new Vector3(-input.Move.X, 0f, -input.Move.Y); // right is -X: Handedness
            float wishAmount = Mathf.Clamp(wishLocal.Length(), 0f, 1f);
            Vector3 wish = Vector3.Zero;
            if (wishAmount > 0.001f)
                wish = (body.Transform.Basis * wishLocal).Normalized();

            float dive = 0f;
            if (input.CrouchHeld) dive += 1f;
            if (input.JumpHeld) dive -= 1f;

            float speed = downed ? 0.85f : swimSpeed;
            float targetEffort = wishAmount * (downed ? 0.45f : 1f);
            Effort = Mathf.Lerp(Effort, targetEffort, 1f - Mathf.Exp(-(targetEffort > Effort ? 5.4f : 4.3f) * dt));
            SurfaceY = surface;

            float prevPhase = Phase;
            float rate = 0.46f + (0.88f - 0.46f) * Mathf.Clamp(Effort, 0f, 1f);
            Phase = Mathf.PosMod(Phase + rate * dt, 1f);

            Vector3 heading = new Vector3(body.Velocity.X, 0f, body.Velocity.Z);
            float targetYaw = heading.LengthSquared() > 0.12f ? Mathf.Atan2(-heading.X, -heading.Z) : playerYawRad;
            float errRad = Mathf.AngleDifference(SwimYaw, targetYaw);
            SwimYaw += errRad * (1f - Mathf.Exp(-8f * dt));
            Turn = Mathf.Lerp(Turn, Mathf.Clamp(Mathf.RadToDeg(errRad) / 55f, -1f, 1f), 1f - Mathf.Exp(-6f * dt));

            float stroke = Mathf.Cos(4f * Mathf.Pi * (Phase - 0.28f));
            _entrySink *= Mathf.Exp(-4.8f * dt);
            _depthTarget = Mathf.Clamp(_depthTarget + dive * 2.55f * dt, FloatDepth, Mathf.Max(FloatDepth, depth - 0.16f));

            float submersionTarget = Mathf.Clamp(((surface - p.Y) - (FloatDepth + 0.10f)) / 0.78f, 0f, 1f);
            Submersion = Mathf.Lerp(Submersion, submersionTarget, 1f - Mathf.Exp(-10f * dt));

            float bob = Mathf.Sin(4f * Mathf.Pi * Phase) * (0.014f + 0.019f * Effort) * (1f - Submersion * 0.7f);
            float lift = Mathf.Clamp((surface - _depthTarget + bob - _entrySink - p.Y) * 6f, -2.65f, 3.3f);

            Vector3 targetHoriz = wish * (speed * wishAmount * (1f + stroke * Mathf.Lerp(0.16f, 0.09f, Submersion) * Effort));
            heading = heading.Lerp(targetHoriz, 1f - Mathf.Exp(-(wishAmount > 0.05f ? 5.8f : 5.2f) * dt));
            float newVy = Mathf.Lerp(body.Velocity.Y, lift, 1f - Mathf.Exp(-9f * dt));

            body.Velocity = new Vector3(heading.X, newVy, heading.Z);
            body.MoveAndSlide();

            if (body.IsOnFloor() && dive <= 0f && Submersion > 0.45f)
                _depthTarget = Mathf.Min(_depthTarget, surface - body.GlobalPosition.Y + 0.08f);

            float grade = Mathf.RadToDeg(Mathf.Atan2(-body.Velocity.Y, Mathf.Max(0.65f, heading.Length())));
            DivePitchDeg = Mathf.Lerp(DivePitchDeg, Mathf.Clamp(grade, -45f, 59f) * Submersion, 1f - Mathf.Exp(-7f * dt));

            float eyeY = body.GlobalPosition.Y + eyeHeight;
            IsUnderwater = eyeY < surface - 0.065f;

            // Emit stroke events when left or right arm crosses catch phase
            for (int arm = 0; arm < 2; arm++)
            {
                if (CrossedArmPhase(prevPhase, Phase, arm, StrokeCatchPhase) && Effort > 0.12f)
                    OnStroke?.Invoke(new Vector3(body.GlobalPosition.X, surface + 0.02f, body.GlobalPosition.Z), IsUnderwater);
            }

            if (Submersion < 0.82f)
            {
                _bubbleTimer = 0f;
            }
            else
            {
                _bubbleTimer -= dt;
                if (_bubbleTimer <= 0f)
                {
                    Vector3 fwd = new Vector3(-Mathf.Sin(SwimYaw), 0f, -Mathf.Cos(SwimYaw));
                    OnBubbles?.Invoke(body.GlobalPosition + Vector3.Up * 0.92f + fwd * 0.35f);
                    _bubbleTimer = Mathf.Lerp(1.7f, 0.95f, Effort);
                }
            }

            return true;
        }

        public static bool CrossedArmPhase(float before, float after, int arm, float key)
        {
            float from = Mathf.PosMod(before + arm * 0.5f, 1f);
            float distToKey = Mathf.PosMod(key - from, 1f);
            float delta = Mathf.PosMod(after - before, 1f);
            return distToKey < delta;
        }

        /// <summary>Backwards-compatible static helper delegating to a temporary/one-shot step.</summary>
        public static bool Step(
            CharacterBody3D body,
            float surfaceY,
            float dt,
            float swimSpeed,
            out bool isUnderwater,
            SeatInputState? inputOverride = null)
        {
            SeatInputState input = inputOverride ?? SeatInputState.Empty(0);
            float depth = surfaceY - body.GlobalPosition.Y;
            isUnderwater = (surfaceY - (body.GlobalPosition.Y + 1.5f)) > 0.05f;
            if (depth < 1.15f) return false;

            Vector3 horiz = (body.Transform.Basis * new Vector3(-input.Move.X, 0f, -input.Move.Y)).Normalized();
            float vert = 0f;
            if (input.JumpHeld) vert += 1f;
            if (input.CrouchHeld) vert -= 1f;
            if (Mathf.IsZeroApprox(vert) && depth < 1.65f)
                vert = (surfaceY - 1.32f - body.GlobalPosition.Y) * 2.5f;

            Vector3 targetVel = new Vector3(horiz.X * swimSpeed, vert * swimSpeed * 0.72f, horiz.Z * swimSpeed);
            body.Velocity = body.Velocity.Lerp(targetVel, Mathf.Clamp(dt * 6f, 0f, 1f));
            body.MoveAndSlide();
            return true;
        }
    }
}
