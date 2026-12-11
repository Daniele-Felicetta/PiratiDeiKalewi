using System;
using System.Collections.Generic;

namespace PryingEyes.Combat
{
    /// <summary>What makes a gunman hit or miss, as numbers: the cone of a shot, where the shooter believes the target is, the bullet against the body,
    /// and the turns (only a few may pull the trigger at the same player at once). No engine: points are plain floats in metres, y up.</summary>
    public static class Marksmanship
    {
        /// <summary>A shooter who has just found the target shoots wider: this much more at first, fading with <see cref="SettleTime"/> seconds.</summary>
        public const float SettlePenalty = 2.4f, SettleTime = 0.9f;
        public const float WalkingShooter = 1.45f, Night = 1.6f, Shaken = 1.6f;
        /// <summary>A target that moves across the line of sight is harder: degrees of cone for every degree per second of its angle, up to <see cref="CrossingMax"/>.</summary>
        public const float Crossing = 0.08f, CrossingMax = 3.0f;
        /// <summary>A target on its feet and going (faster than <see cref="MovingFrom"/> m/s) is harder whichever way it goes, towards the shooter too.</summary>
        public const float MovingTarget = 1.35f, MovingFrom = 1.5f;
        /// <summary>For <see cref="AfterHitSeconds"/> after a bullet has hit a player, the ones that follow at them go wide: one hit is not followed by the whole volley,
        /// nor by the next man's.</summary>
        public const float AfterHit = 2.2f, AfterHitSeconds = 1.0f;
        /// <summary>How late the aim runs behind what the eyes see (s), and how much of the target's speed it leads by (s): see <see cref="AimTrack"/>.</summary>
        public const float FollowDelay = 0.30f, FollowLead = 0.10f;
        /// <summary>The body a bullet must meet (m): the radius of the capsule round the player's spine.</summary>
        public const float BodyRadius = 0.33f;
        /// <summary>A bullet that passes this close to the eyes is heard going by (m).</summary>
        public const float WhizzRadius = 2.5f;

        const float Deg = (float)(180.0 / Math.PI);

        /// <summary>The half angle (degrees) of the cone of one shot. 'spread' is the weapon's settled cone, 'aimedFor' the seconds the shooter has had the target in sight,
        /// 'lateral' the target's speed across the line of sight (m/s), 'distance' the metres between them, 'speed' the target's own (m/s), 'sinceHit' the seconds since a
        /// bullet last hit it.</summary>
        public static float Cone(float spread, float aimedFor, float lateral, float distance, bool shooterMoving, bool night, bool shaken, float speed = 0f, float sinceHit = 99f)
        {
            float cone = spread * (1f + SettlePenalty * (float)Math.Exp(-Math.Max(0f, aimedFor) / SettleTime));
            if (shooterMoving) cone *= WalkingShooter;
            if (night) cone *= Night;
            if (shaken) cone *= Shaken;
            if (speed > MovingFrom) cone *= MovingTarget;
            if (sinceHit < AfterHitSeconds) cone *= AfterHit;
            float angular = Math.Abs(lateral) / Math.Max(1f, distance) * Deg;
            return cone + Math.Min(CrossingMax, Crossing * angular);
        }

        /// <summary>A direction inside the cone of half angle 'degrees' round (dx, dy, dz), which must be a unit vector; u and v are two uniform numbers 0..1.</summary>
        public static void InCone(float dx, float dy, float dz, float degrees, float u, float v, out float x, out float y, out float z)
        {
            // two axes across the direction
            float ax = 0f, ay = 1f, az = 0f;
            if (Math.Abs(dy) > 0.95f) { ax = 1f; ay = 0f; }
            float rx = ay * dz - az * dy, ry = az * dx - ax * dz, rz = ax * dy - ay * dx;
            Normalize(ref rx, ref ry, ref rz);
            float ux = dy * rz - dz * ry, uy = dz * rx - dx * rz, uz = dx * ry - dy * rx;
            double r = Math.Tan(Math.Max(0f, degrees) / Deg * Math.Sqrt(Gunmen.Clamp01(u)));
            double phi = 2.0 * Math.PI * v;
            float c = (float)(r * Math.Cos(phi)), s = (float)(r * Math.Sin(phi));
            x = dx + rx * c + ux * s; y = dy + ry * c + uy * s; z = dz + rz * c + uz * s;
            Normalize(ref x, ref y, ref z);
        }

        /// <summary>Does the bullet from o along the unit vector d (up to 'range') meet the capsule of radius 'radius' round the segment a..b? 'along' is how far it travels to get there.</summary>
        public static bool Meets(float ox, float oy, float oz, float dx, float dy, float dz, float range,
            float ax, float ay, float az, float bx, float by, float bz, float radius, out float along)
        {
            float d = SegmentDistance(ox, oy, oz, ox + dx * range, oy + dy * range, oz + dz * range, ax, ay, az, bx, by, bz, out float s);
            along = s * range;
            return d <= radius;
        }

        /// <summary>The distance from a point to the bullet's path (up to 'range'): for the sound of a near miss.</summary>
        public static float PassingDistance(float ox, float oy, float oz, float dx, float dy, float dz, float range, float px, float py, float pz)
        {
            float t = (px - ox) * dx + (py - oy) * dy + (pz - oz) * dz;
            t = t < 0f ? 0f : t > range ? range : t;
            float x = ox + dx * t - px, y = oy + dy * t - py, z = oz + dz * t - pz;
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }

        /// <summary>The shortest distance between the segments p0..p1 and q0..q1; 's' is where on the first (0..1) the closest point lies.</summary>
        public static float SegmentDistance(float p0x, float p0y, float p0z, float p1x, float p1y, float p1z,
            float q0x, float q0y, float q0z, float q1x, float q1y, float q1z, out float s)
        {
            float d1x = p1x - p0x, d1y = p1y - p0y, d1z = p1z - p0z;
            float d2x = q1x - q0x, d2y = q1y - q0y, d2z = q1z - q0z;
            float rx = p0x - q0x, ry = p0y - q0y, rz = p0z - q0z;
            float a = d1x * d1x + d1y * d1y + d1z * d1z, e = d2x * d2x + d2y * d2y + d2z * d2z, f = d2x * rx + d2y * ry + d2z * rz;
            float t;
            const float Tiny = 1e-8f;
            if (a <= Tiny && e <= Tiny) { s = 0f; t = 0f; }
            else if (a <= Tiny) { s = 0f; t = Gunmen.Clamp01(f / e); }
            else
            {
                float c = d1x * rx + d1y * ry + d1z * rz;
                if (e <= Tiny) { t = 0f; s = Gunmen.Clamp01(-c / a); }
                else
                {
                    float b = d1x * d2x + d1y * d2y + d1z * d2z, denom = a * e - b * b;
                    s = denom > Tiny ? Gunmen.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Gunmen.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Gunmen.Clamp01((b - c) / a); }
                }
            }
            float x = p0x + d1x * s - (q0x + d2x * t), y = p0y + d1y * s - (q0y + d2y * t), z = p0z + d1z * s - (q0z + d2z * t);
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }

        internal static void Normalize(ref float x, ref float y, ref float z)
        {
            float l = (float)Math.Sqrt(x * x + y * y + z * z);
            if (l < 1e-6f) { x = 0f; y = 0f; z = 1f; return; }
            x /= l; y /= l; z /= l;
        }
    }

    /// <summary>Where a shooter believes the target is: it follows with a delay (<see cref="Delay"/>) and leads by part of the target's speed (<see cref="Lead"/>).
    /// Someone who keeps moving, and above all who changes direction, is missed; someone standing still is found at once.</summary>
    public sealed class AimTrack
    {
        public readonly float Delay, Lead;
        /// <summary>A target that jumps this far in one step (a respawn, a teleport) is picked up anew.</summary>
        public const float Jump = 8f;
        public float X { get; private set; }
        public float Y { get; private set; }
        public float Z { get; private set; }
        public float VX { get; private set; }
        public float VY { get; private set; }
        public float VZ { get; private set; }
        public bool Has { get; private set; }
        float px, py, pz;

        public AimTrack(float delay, float lead) { Delay = delay; Lead = lead; }

        public void Reset() { Has = false; VX = VY = VZ = 0f; }

        public void Follow(float tx, float ty, float tz, float dt)
        {
            if (!Has || Far(tx - px, ty - py, tz - pz))
            {
                X = tx; Y = ty; Z = tz; VX = VY = VZ = 0f; px = tx; py = ty; pz = tz; Has = true;
                return;
            }
            if (dt <= 0f) return;
            float k = 1f - (float)Math.Exp(-dt / Math.Max(0.001f, Delay));
            VX += ((tx - px) / dt - VX) * k; VY += ((ty - py) / dt - VY) * k; VZ += ((tz - pz) / dt - VZ) * k;
            X += (tx - X) * k; Y += (ty - Y) * k; Z += (tz - Z) * k;
            px = tx; py = ty; pz = tz;
        }

        static bool Far(float x, float y, float z) => x * x + y * y + z * z > Jump * Jump;

        /// <summary>The point to shoot at.</summary>
        public void Point(out float x, out float y, out float z) { x = X + VX * Lead; y = Y + VY * Lead; z = Z + VZ * Lead; }
    }

    /// <summary>Gunmen have no eyes for the dark: at night someone who shows no light (no torch, no headlight, no shot just fired) is made out only close by, closer
    /// still crouched. Distances are on the flat, so a sniper looking down from a tower counts them as a man on the sand does.</summary>
    public static class NightSight
    {
        public const float Standing = 30f, Crouched = 16f;
        /// <summary>A shot that is not silenced gives its shooter away for this long (s).</summary>
        public const float ShotShows = 2f;

        public static bool Sees(float flatDistance, bool showsLight, bool crouched) => showsLight || flatDistance <= (crouched ? Crouched : Standing);
    }

    /// <summary>Only so many pull the trigger at the same player at once: the others keep their aim and wait for their turn, so that a group is a danger and
    /// not a firing squad. A turn ends when it is given back or after its time.</summary>
    public sealed class FireTurns
    {
        public const int Gunners = 2, Snipers = 1;

        /// <summary>How many gunmen fire at the same player at once: two, but only one at night and when there are several players (a team already draws fire from all sides).</summary>
        public static int AtOnce(int players, bool night) => players > 1 || night ? 1 : Gunners;
        struct Turn { public int shooter, target; public bool sniper; public float until; }
        readonly List<Turn> turns = new List<Turn>();

        /// <summary>The turn of 'shooter' on 'target' for 'seconds' from 'now': yes if theirs already (renewed) or one is free.</summary>
        public bool Take(int shooter, int target, bool sniper, float now, float seconds, int limit = 0)
        {
            if (limit <= 0) limit = sniper ? Snipers : Gunners;
            int busy = 0, own = -1;
            for (int i = turns.Count - 1; i >= 0; i--)
            {
                var t = turns[i];
                if (t.until <= now) { turns.RemoveAt(i); if (own > i) own--; continue; }
                if (t.shooter == shooter) own = i;
                else if (t.target == target && t.sniper == sniper) busy++;
            }
            if (busy >= limit) { if (own >= 0) turns.RemoveAt(own); return false; }
            var turn = new Turn { shooter = shooter, target = target, sniper = sniper, until = now + seconds };
            if (own >= 0) turns[own] = turn; else turns.Add(turn);
            return true;
        }

        public void Release(int shooter)
        {
            for (int i = turns.Count - 1; i >= 0; i--) if (turns[i].shooter == shooter) turns.RemoveAt(i);
        }

        public int Count(int target, bool sniper, float now)
        {
            int n = 0;
            foreach (var t in turns) if (t.until > now && t.target == target && t.sniper == sniper) n++;
            return n;
        }

        public void Clear() => turns.Clear();
    }

    /// <summary>What a gunman who is hunting does with their legs.</summary>
    public enum Footwork { Advance, Hold, Strafe, Retreat }

    public static class Tactics
    {
        /// <summary>The share of a quiet moment spent stepping sideways rather than standing.</summary>
        public const float StrafeShare = 0.45f;

        /// <summary>No sight, or too far for the weapon: closer. Too close: back. Otherwise stand or step aside.</summary>
        public static Footwork Choose(Arm arm, float distance, bool sees, float roll)
        {
            if (!sees || distance > Math.Min(arm.Far, arm.Range)) return Footwork.Advance;
            if (distance < arm.Near) return Footwork.Retreat;
            return roll < StrafeShare ? Footwork.Strafe : Footwork.Hold;
        }

        public static bool MayShoot(Arm arm, float distance, bool sees) => sees && distance <= arm.Range;
    }
}
