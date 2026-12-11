using System;

namespace PryingEyes.Deserto
{
    /// <summary>What stands on the plateau of the flying island besides the cathedral and the jetty: the hangar with a bay for every bike, the runway of the planes, and the rule that keeps a bike from riding
    /// off the edge. The vehicles of the player live up here (a bike that is parked on the island goes where the island goes); the way down for them is the lift and the slide, and the way back is the lift.
    ///
    /// Pure code (no Unity, checked by <c>tools/desertlab</c>), in the island frame (metres, y over the church floor, x east, z north: the cathedral is at x 0..47, z 0..66, the forecourt with the bell is south of
    /// it, and the plateau is <see cref="DesertIsland.PlateauX0"/>..<see cref="DesertIsland.PlateauX1"/> by <see cref="DesertIsland.PlateauZ0"/>..<see cref="DesertIsland.PlateauZ1"/>). The east strip, between the
    /// wall of the cathedral and the edge, is 34 m wide and 100 m long and nothing else is built on it: the hangar is on its west side and the runway on its east side, 18 m apart.</summary>
    public static class DesertIslandYard
    {
        // ------------------------------------------------------------------ the hangar
        /// <summary>The bays of the hangar: a bike is parked in each, side by side along x, the muzzle to the south (the way the desert lies, and the way the bikes of the old garage on the sand looked), so
        /// that none of them has another in front of it. The rows (one for every seat of a split screen) stand one behind the other to the north, each under a shelter of its own, far enough apart that a
        /// bike pulls out of its bay into an open lane and turns there.</summary>
        public const float HangarX0 = 50.4f, BayPitch = 1.75f, HangarZ0 = 10f, RowPitch = 7f;
        public const int Bays = 10, MaxRows = 4;
        /// <summary>How far the shelter of a row reaches past the middle of its outer bays (<see cref="ShelterSide"/>) and past the middle of its bikes, to the front and to the back (<see cref="ShelterEnd"/>).</summary>
        public const float ShelterSide = 1.2f, ShelterEnd = 2.2f;
        /// <summary>A parked bike: the width and the length of its collider (DesertBike), for the rules of the spacing.</summary>
        public const float BikeWidth = 0.62f, BikeLength = 1.95f;
        /// <summary>Radians as the riders count them (0 = +z): the bikes face south.</summary>
        public const float BayHeading = (float)Math.PI;

        public static void Bay(int row, int bay, out float x, out float z)
        {
            x = HangarX0 + BayPitch * Math.Max(0, Math.Min(Bays - 1, bay));
            z = HangarZ0 + RowPitch * Math.Max(0, Math.Min(MaxRows - 1, row));
        }

        /// <summary>The ground that the shelter of one row covers (x0, z0, x1, z1).</summary>
        public static void ShelterRect(int row, out float x0, out float z0, out float x1, out float z1)
        {
            Bay(row, 0, out float first, out float z);
            Bay(row, Bays - 1, out float last, out _);
            x0 = first - ShelterSide; x1 = last + ShelterSide;
            z0 = z - ShelterEnd; z1 = z + ShelterEnd;
        }

        /// <summary>The ground that the shelters of so many rows cover, lanes between them included (x0, z0, x1, z1).</summary>
        public static void HangarRect(int rows, out float x0, out float z0, out float x1, out float z1)
        {
            int r = Math.Max(1, Math.Min(MaxRows, rows));
            ShelterRect(0, out x0, out z0, out x1, out _);
            ShelterRect(r - 1, out _, out _, out _, out z1);
        }

        // ------------------------------------------------------------------ the runway
        /// <summary>The runway runs south along x = <see cref="RunwayX"/>, from its north end to the edge of the island, where the plane leaves the rock. A plane needs to roll about 30 m to reach the speed it
        /// flies at (<see cref="DesertFlight.TakeoffSpeed"/>); the first parks 70 m from the edge. It flies on level at the height of the deck, which is above the ceiling that the flight keeps over the
        /// sand; near the island a plane in the air may climb over the deck again (<see cref="DesertFlight.CeilingAt"/>), so that it can come back and land here.</summary>
        public const float RunwayX = 72f, RunwayHalfWidth = 3.6f, RunwayNorthZ = 92f, FirstPlaneZ = 40f, PlanePitch = 9f;
        /// <summary>The painted strip stops this far before the edge: the rounded corner of the plateau cuts into the last few metres, and the plane leaves the rock over the corner.</summary>
        public const float RunwayPaintStop = 4f;

        public static void PlaneSpot(int row, out float x, out float z)
        {
            x = RunwayX;
            z = FirstPlaneZ + PlanePitch * Math.Max(0, Math.Min(MaxRows - 1, row));
        }

        /// <summary>How far from a point of the runway to the edge of the island, going south (m).</summary>
        public static float RunwayLengthFrom(float z)
        {
            float edge = PlateauEdgeSouth(RunwayX);
            return z - edge;
        }

        /// <summary>The z of the south edge of the plateau at a given x (the rounded corner makes it come in).</summary>
        public static float PlateauEdgeSouth(float x)
        {
            float lo = DesertIsland.PlateauZ0 - 1f, hi = DesertIsland.PlateauCentreZ;
            for (int i = 0; i < 30; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (DesertIsland.RoundedBox(x, mid) <= 0f) hi = mid; else lo = mid;
            }
            return hi;
        }

        /// <summary>The distance a plane takes to reach a speed from standstill with the throttle held (m): the same law as the flight (<see cref="DesertFlight.ForwardSpeed"/>), integrated.</summary>
        public static float TakeoffRoll(float speed)
        {
            float v = 0f, s = 0f;
            for (int i = 0; i < 20000 && v < speed; i++) { v = DesertFlight.ForwardSpeed(v, 1f, true, 0.005f); s += v * 0.005f; }
            return s;
        }

        // ------------------------------------------------------------------ the edge
        /// <summary>At the pace of a manoeuvre a bike keeps this far from the edge of the island (m), and brakes at this rate (m/s^2) to stop there; ridden faster it goes off the rim and falls
        /// (<see cref="GoesOffEdge"/>). The other ways down are the lift, the slide and the rope. A person on foot is not stopped: the island has always had an edge that one can jump from.</summary>
        public const float EdgeMargin = 1.4f, EdgeBrake = 7f;

        /// <summary>How far one can go from the point (x, z) in the direction (dx, dz) before the margin of the edge (m), looking up to 'reach' metres ahead. The 'open' parts of the edge (the dock of the lift,
        /// where a bike rides onto its platform) do not count as edge.</summary>
        public static float RoomAhead(float x, float z, float dx, float dz, float reach, Func<float, float, bool> open = null)
        {
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-4f) return reach;
            dx /= len; dz /= len;
            // already inside the margin (put there, or squeezed against the edge by a turn): it may go back in, never further out
            float here = EdgeDepth(x, z);
            if (here < EdgeMargin && !(open != null && open(x, z)))
                return EdgeDepth(x + dx, z + dz) > here + 0.05f ? reach : 0f;
            for (float d = 0f; d <= reach; d += 0.5f)
            {
                float px = x + dx * d, pz = z + dz * d;
                if (!(DesertIsland.RoundedBox(px, pz, -EdgeMargin) <= 0f || (open != null && open(px, pz)))) return Math.Max(0f, d - 0.5f);
            }
            return reach;
        }

        /// <summary>How far inside the edge of the plateau a point is (m, negative outside). The jetty does not count: a bike treats its mouth as the edge, and never goes on it.</summary>
        public static float EdgeDepth(float x, float z) => -DesertIsland.RoundedBox(x, z);

        /// <summary>The speed a bike may have at a point of the island going in a direction (m/s): what it can still stop from before the margin of the edge, with <see cref="EdgeBrake"/>. Never limited when the
        /// edge is farther than the distance in which it would stop from <paramref name="top"/>.</summary>
        public static float EdgeSpeedLimit(float x, float z, float dx, float dz, float top, Func<float, float, bool> open = null)
        {
            float reach = top * top / (2f * EdgeBrake) + 2f;
            float room = RoomAhead(x, z, dx, dz, reach, open);
            if (room >= reach) return top;
            return Math.Min(top, (float)Math.Sqrt(2f * EdgeBrake * room));
        }

        /// <summary>The velocity of a bike (island frame, horizontal) after the edge has had its say: the same direction, the speed it may have. A bike that stands still, or is going away from the edge, is not touched.</summary>
        public static void LimitAtEdge(float x, float z, ref float vx, ref float vz, float top, float dt, Func<float, float, bool> open = null)
        {
            float speed = (float)Math.Sqrt(vx * vx + vz * vz);
            if (speed < 0.05f) return;
            float limit = EdgeSpeedLimit(x, z, vx, vz, Math.Max(top, speed), open);
            if (speed <= limit) return;
            float to = Math.Max(limit, speed - 22f * Math.Max(0f, dt));
            float k = to / speed;
            vx *= k; vz *= k;
        }

        /// <summary>The speed along its heading (m/s, 14 km/h: the one from which Use leaps off a bike) from which the edge no longer brakes a bike. Slower, and in reverse, it still stops it
        /// (<see cref="LimitAtEdge"/>), so that manoeuvring and parking by the rim does not tip a bike over. Until 9 December 2026 it took the turbo held and 50 km/h: nobody found the way down.</summary>
        public const float EdgeCrawl = BikeJump.MinSpeed;

        /// <summary>Whether a bike that goes at <paramref name="along"/> m/s along its heading goes off the edge of the plateau instead of being stopped before it.</summary>
        public static bool GoesOffEdge(float along) => along >= EdgeCrawl;

        /// <summary>Whether the edge of the plateau (the margin of it) is within <paramref name="within"/> metres straight ahead of a bike at (x, z) going (vx, vz), for the hint of the rim. A bike that is
        /// nearly still, or goes away from the edge, has none ahead.</summary>
        public static bool RimAhead(float x, float z, float vx, float vz, float within)
        {
            if (vx * vx + vz * vz < 9f) return false;
            return RoomAhead(x, z, vx, vz, within) < within;
        }
    }
}
