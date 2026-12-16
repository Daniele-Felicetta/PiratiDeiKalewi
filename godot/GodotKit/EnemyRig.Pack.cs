using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>How a body hunts among others of its kind: it keeps its elbow room and goes round the one in front instead of
    /// queueing behind it, comes at its quarry from a side of its own (so a pack closes in a ring, not a file), heads for
    /// where the quarry is going rather than where it was, rushes the last few metres, and waits under a quarry it cannot
    /// reach instead of circling for a way that is not there. A gunman keeps a side to strafe to, changes it when walled
    /// in or after a burst, and keeps to the range of its weapon.</summary>
    public partial class EnemyRig
    {
        private static readonly List<EnemyRig> Living = new();
        /// <summary>How much faster than its walk it closes the last metres.</summary>
        private const float RushPace = 1.3f;

        public override void _EnterTree() => Living.Add(this);
        public override void _ExitTree() => Living.Remove(this);

        // which side it comes round from (+1/-1) and how wide (degrees): set once from its phase, so a pack spreads out
        private float _flank, _flankDegrees, _evadeTimer;
        private Vector3 _quarryWas, _quarryVelocity, _lastSeenPos;
        private bool _quarryKnown, _hasLastSeen;
        private float _lostSightTimer;
        private bool _unreachable;
        private Vector3 _pathEnd;

        /// <summary>Triggers a brief lateral evade burst when hit by gunfire.</summary>
        private void OnHitEvade()
        {
            if (_evadeTimer > 0.1f) return;
            _evadeTimer = Behavior == EnemyBehaviorKind.Gunman ? 0.65f : 0.45f;
            _strafeSide = -_strafeSide;
            _flank = -_flank;
            _strafeTimer = 1.1f + (float)GD.Randf() * 1.1f;
        }

        private void SetUpPack()
        {
            _flank = Phase % 2f < 1f ? -1f : 1f;
            _flankDegrees = 14f + (Phase * 7.3f % 1f) * 26f;
            _strafeSide = _flank;
            _strafeTimer = 1f + Phase % 1.5f;
        }

        /// <summary>How the quarry moves on the flat (m/s), smoothed; a jump of many metres (a teleport) is not a run.</summary>
        private void TrackQuarry(Vector3 target, float dt)
        {
            if (!_quarryKnown || dt <= 0f)
            {
                _quarryWas = target;
                _quarryKnown = true;
                return;
            }
            Vector3 v = (target - _quarryWas) / dt;
            v.Y = 0f;
            if (v.LengthSquared() > 30f * 30f) v = Vector3.Zero;
            _quarryVelocity = _quarryVelocity.Lerp(v, 1f - MathF.Exp(-4f * dt));
            _quarryWas = target;
        }

        /// <summary>Where to head for: ahead of a quarry on the move, by about the time it takes to get there (at most a
        /// second), half of it so that a feint is not swallowed whole.</summary>
        private Vector3 Lead(Vector3 target, float dist, float speed)
        {
            if (dist < AttackRange + 1f) return target;
            float t = Math.Clamp(dist / MathF.Max(0.5f, speed), 0f, 2f) * 0.5f;
            return target + _quarryVelocity * t;
        }

        /// <summary>The way to walk with others about: away from whoever is too close, and round (on its own side) the one
        /// that stands between it and its quarry. Flyers keep apart from flyers, walkers from walkers.</summary>
        private Vector3 Crowd(Vector3 dir, Vector3 target, float dist, bool goRound)
        {
            Vector3 push = Push(dir, target, dist, goRound, out bool queued);
            Vector3 way = dir + push * 1.5f;
            if (queued) way += new Vector3(-dir.Z, 0f, dir.X) * (_flank * 0.9f);
            if (!IsFlying) way.Y = 0f;
            return way.LengthSquared() > 1e-4f ? way.Normalized() : dir;
        }

        /// <summary>What pushes it aside where it stands (nobody stands inside another): 0 to about 1 per neighbour.</summary>
        private Vector3 Elbows() => Push(Vector3.Zero, GlobalPosition, 0f, false, out _);

        private Vector3 Push(Vector3 dir, Vector3 target, float dist, bool goRound, out bool queued)
        {
            Vector3 push = Vector3.Zero;
            queued = false;
            Vector3 me = GlobalPosition;
            for (int i = 0; i < Living.Count; i++)
            {
                EnemyRig o = Living[i];
                if (o == this || o._dying || o.IsFlying != IsFlying) continue;
                Vector3 d = me - o.GlobalPosition;
                if (!IsFlying)
                {
                    if (MathF.Abs(d.Y) > 1.5f) continue;   // one on another floor
                    d.Y = 0f;
                }
                float room = _bodyRadius + o._bodyRadius + 0.8f;
                float l2 = d.LengthSquared();
                if (l2 > room * room) continue;
                if (l2 < 1e-6f)
                {
                    d = new Vector3(_flank, 0f, 0.3f);
                    l2 = d.LengthSquared();
                }
                float l = MathF.Sqrt(l2);
                push += d / l * (1f - l / room);
                if (goRound && !queued && dist < 9f && (-d / l).Dot(dir) > 0.7f)
                {
                    var theirs = new Vector2(target.X - o.GlobalPosition.X, target.Z - o.GlobalPosition.Z);
                    queued = theirs.Length() < dist - 0.3f;
                }
            }
            return push;
        }

        /// <summary>In the open and near, it comes in from its own side: the way turned towards its flank, less and less
        /// as it arrives, so a pack fans out round its quarry.</summary>
        private Vector3 Flank(Vector3 dir, float dist, bool open)
        {
            if (!open) return dir;
            // brief lateral weave when taking fire at mid-range
            if (_evadeTimer > 0f && dist > 3.2f && dist < 24f)
                return dir.Rotated(Vector3.Up, Mathf.DegToRad(_flank * 38f));
            if (dist < AttackRange + 0.6f || dist > 11f) return dir;
            float k = Mathf.SmoothStep(AttackRange + 0.6f, 4.5f, dist) * (1f - Mathf.SmoothStep(8f, 11f, dist));
            return dir.Rotated(Vector3.Up, Mathf.DegToRad(_flank * _flankDegrees * k));
        }

        /// <summary>Circling motion while waiting for a melee slot or attack cooldown so packs surround instead of freezing.</summary>
        private Vector3 CircleQuarry(Vector3 toward, float dist, float speed)
        {
            var tangent = new Vector3(-toward.Z, 0f, toward.X) * _flank;
            if (IsOnFloor() && Blocked(tangent, 0.35f))
            {
                _flank = -_flank;
                tangent = -tangent;
            }
            float wantDist = AttackRange * 0.95f;
            float radial = Math.Clamp((dist - wantDist) * 0.8f, -0.55f, 0.55f);
            Vector3 way = tangent * 0.72f + toward * radial + Elbows() * 0.65f;
            way.Y = 0f;
            return way.LengthSquared() > 1e-4f ? way.Normalized() * (speed * 0.72f) : Vector3.Zero;
        }

        // ------------------------------------------------------------------ the gunman's feet
        private float _strafeSide = 1f, _strafeTimer = 2f;

        /// <summary>A gunman in range and in sight: strafes to a side it keeps for a while (and changes when walled in or
        /// after a burst), drifting towards the middle of its weapon's range; backs off from one too close unless its back
        /// is to a wall.</summary>
        private Vector3 GunmanFeet(Vector3 dir, float dist, float speed, float dt)
        {
            _strafeTimer -= dt;
            var side = new Vector3(-dir.Z, 0f, dir.X) * _strafeSide;
            if (_strafeTimer <= 0f || (IsOnFloor() && Blocked(side, 0.3f)))
            {
                _strafeSide = -_strafeSide;
                _strafeTimer = 1.4f + (float)GD.Randf() * 1.8f;
                side = -side;
            }
            if (dist < GunNearDist)
            {
                if (!IsOnFloor() || !Blocked(-dir, 0.3f)) return (-dir * 1.05f + side * 0.35f) * speed;
                return side * speed;   // back to the wall: sideways out of it instead
            }
            float middle = (GunNearDist + GunFarDist) * 0.5f;
            float radial = Math.Clamp((dist - middle) / 8f, -1f, 1f) * 0.45f;
            float burst = _evadeTimer > 0f ? 1.45f : 1f;
            Vector3 way = side * (0.68f * burst) + dir * radial;
            return way * speed;
        }

        /// <summary>A burst fired: half the time it moves off the other way.</summary>
        private void AfterBurst()
        {
            if (GD.Randf() < 0.5f) _strafeSide = -_strafeSide;
            _strafeTimer = 1.2f + (float)GD.Randf() * 1.5f;
        }
    }
}
