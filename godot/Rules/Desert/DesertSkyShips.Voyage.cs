using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    // How the island-ships sail: where one comes from, the course it keeps, how it turns away from what stands on the sand,
    // when it leaves the course to hunt a captain, how high it keeps over the sand. No engine; checked by tools/desertlab.
    // A heading is a yaw as Godot turns a node: the bow looks along (-sin yaw, -cos yaw).
    public static partial class DesertSkyShips
    {
        /// <summary>A ship starts this far from the captain it sails towards, and goes
        /// once it is farther than <see cref="GoneFar"/> from all of them.</summary>
        public const float SpawnFar = 340f, SpawnClear = 200f, GoneFar = 720f;
        /// <summary>No more than this many at once; the first comes this long into a run, the next ones every so often.</summary>
        public const int MostAtOnce = 3;
        public const float FirstAfter = 18f, EveryMin = 55f, EveryMax = 95f;
        /// <summary>How far beside the captain a course passes (m).</summary>
        public const float PassMin = 18f, PassMax = 60f;
        /// <summary>The least room between two ships, and between a ship and the player's island (m, on the flat).</summary>
        public const float Apart = 105f, FromIsland = 155f;
        /// <summary>How fast a ship turns (degrees a second): a slow beast.</summary>
        public const float TurnRate = 5f;
        /// <summary>A captain within ChaseFrom of a ship (on the flat) is hunted for ChaseFor seconds; then the ship goes back
        /// to its course and hunts no one for ChaseRest seconds.</summary>
        public const float ChaseFrom = 240f, ChaseFor = 45f, ChaseRest = 50f;
        /// <summary>The air kept under the hull's belly (m), and how fast the ship rises or sinks to keep it (m/s): the haulers
        /// pay out or take in their ropes.</summary>
        public const float Clear = 12f, Climb = 1.6f, Sink = 0.8f;
        /// <summary>The bottom of the hull (y, ship frame).</summary>
        public static float HullBottom => GunDeck - Belly;
        /// <summary>The height of the deck over the highest thing under the ship.</summary>
        public static float DeckOver(float top) => top + Clear - HullBottom;

        public static float AheadX(float yaw) => -(float)Math.Sin(yaw);
        public static float AheadZ(float yaw) => -(float)Math.Cos(yaw);
        /// <summary>The yaw that looks along (x, z).</summary>
        public static float Yaw(float x, float z) => (float)Math.Atan2(-x, -z);

        /// <summary>Where a voyage begins and the way it sails: from behind or beside a captain at (px, pz) who looks along
        /// (lookX, lookZ), towards a point beside them; the rolls are in [0, 1).</summary>
        public static void Course(float px, float pz, float lookX, float lookZ, double r1, double r2, double r3,
            out float sx, out float sz, out float yaw)
        {
            float look = (float)Math.Atan2(lookZ, lookX);
            if (lookX * lookX + lookZ * lookZ < 1e-6f) look = 0f;
            float bearing = look + (float)Math.PI + (float)((r1 * 2.0 - 1.0) * 110.0 * Math.PI / 180.0);
            sx = px + (float)Math.Cos(bearing) * SpawnFar;
            sz = pz + (float)Math.Sin(bearing) * SpawnFar;
            float tx = px - sx, tz = pz - sz, t = (float)Math.Sqrt(tx * tx + tz * tz);
            tx /= t;
            tz /= t;
            float side = r2 < 0.5 ? -1f : 1f, off = PassMin + (float)r3 * (PassMax - PassMin);
            float ax = px - tz * side * off, az = pz + tx * side * off;
            yaw = Yaw(ax - sx, az - sz);
        }

        /// <summary>How far, on the flat, the course from (sx, sz) along <paramref name="yaw"/> passes from (px, pz).</summary>
        public static float Passes(float sx, float sz, float yaw, float px, float pz)
        {
            float hx = AheadX(yaw), hz = AheadZ(yaw);
            float rx = px - sx, rz = pz - sz, along = Math.Max(0f, rx * hx + rz * hz);
            float cx = sx + hx * along - px, cz = sz + hz * along - pz;
            return (float)Math.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>Keep a course outside a circular clearance, turning to the nearer tangent if it would cross.</summary>
        public static float Skirt(float x, float z, float yaw, float cx, float cz, float clearance)
        {
            if (Passes(x, z, yaw, cx, cz) >= clearance) return yaw;
            float dx = cx - x, dz = cz - z;
            float distance = (float)Math.Sqrt(dx * dx + dz * dz);
            float toward = Yaw(dx, dz);
            if (distance <= clearance) return Wrap(toward + (float)Math.PI);
            float tangent = (float)Math.Asin(clearance / distance);
            return Wrap(toward + (Wrap(yaw - toward) >= 0f ? tangent : -tangent));
        }

        /// <summary>A yaw moved towards another at the ship's pace (radians).</summary>
        public static float Turn(float yaw, float want, float dt)
        {
            float d = Wrap(want - yaw), most = TurnRate * (float)Math.PI / 180f * dt;
            return Wrap(yaw + Math.Max(-most, Math.Min(most, d)));
        }

        public static float Wrap(float a)
        {
            while (a > Math.PI) a -= 2f * (float)Math.PI;
            while (a < -Math.PI) a += 2f * (float)Math.PI;
            return a;
        }

        /// <summary>How far to turn away (radians, positive to port) from what stands on the sand ahead of a ship at (x, z)
        /// sailing along <paramref name="yaw"/>, so that its haulers, who walk far ahead, go round it: the nearer and the more
        /// in the way, the harder.</summary>
        public static float Detour(float x, float z, float yaw, List<Site> near)
        {
            float hx = AheadX(yaw), hz = AheadZ(yaw), turn = 0f;
            foreach (Site s in near)
            {
                float cx = (s.fx0 + s.fx1) * 0.5f, cz = (s.fz0 + s.fz1) * 0.5f, half = Math.Max(s.fx1 - s.fx0, s.fz1 - s.fz0) * 0.5f;
                float rx = cx - x, rz = cz - z;
                float along = rx * hx + rz * hz, across = -rx * hz + rz * hx;   // across: to starboard
                if (along < -10f || along > DetourReach) continue;
                float need = BandHalf + half + 8f;
                if (Math.Abs(across) >= need) continue;
                float w = (1f - Math.Max(0f, along) / DetourReach) * (1f - Math.Abs(across) / need);
                turn += (across >= 0f ? 1f : -1f) * w;
            }
            return Math.Max(-1f, Math.Min(1f, turn)) * 0.9f;
        }

        /// <summary>How far ahead and how wide the band of haulers is looked at for what stands in their way (m).</summary>
        public const float DetourReach = 170f, BandHalf = 12f;

        /// <summary>The height the deck moves to (world) from where it is and where it wants to be.</summary>
        public static float Settle(float deck, float want, float dt) =>
            want > deck ? Math.Min(want, deck + Climb * dt) : Math.Max(want, deck - Sink * dt);

        /// <summary>The speed after dt from the haulers on their ropes (m/s).</summary>
        public static float Pace(float speed, int hauling, float dt)
        {
            float want = Speed(hauling), step = Speeding * dt;
            return speed < want ? Math.Min(want, speed + step) : Math.Max(want, speed - step);
        }
    }
}
