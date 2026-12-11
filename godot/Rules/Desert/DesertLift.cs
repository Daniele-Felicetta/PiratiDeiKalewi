using System;

namespace PryingEyes.Deserto
{
    /// <summary>The lift of the flying island: a steel platform that hangs on four cables from a gantry at the east edge of the rock, and goes down to the sand and up again with whatever stands on it (a rider and
    /// his bike, a plane, people on foot). It is the way UP for the vehicles of the player (the way down is the slide, <see cref="DesertSlide"/>, and the lift again).
    ///
    /// The island does not stay still with its cables out: while the platform is away from its dock the men do not pull (<see cref="HoldsIsland"/>) and the island stops. The platform lands on the sand under
    /// the dock, level, over the highest point of its footprint; a ramp folds down from its outer end and rests on the sand (<see cref="Ground"/> says where this can be done and how long the ramp is).
    ///
    /// Pure code (no Unity, checked by <c>tools/desertlab</c> against the real ground of the desert along the whole path of the island). Island frame: metres, x east, z north, y over the church floor.</summary>
    public static class DesertLift
    {
        // ------------------------------------------------------------------ where it is
        /// <summary>The dock is on the straight part of the east edge, north of the runway's parked planes and of the slide: the platform hangs outside the rock, so that nothing of the island is in its way.</summary>
        public const float DockZ = 74f;
        public const float Length = 5.8f, Width = 4.6f;
        /// <summary>The gantry runs on a rail along the straight part of the east edge: the platform can dock anywhere between these two z (island frame, its centre), except where the slide leaves the rock.
        /// Before it goes down it runs along the rail to the place where the sand under it is good (<see cref="Ground"/>), and it stays docked where it comes back up.</summary>
        public const float RailZ0 = -8f, RailZ1 = 78f, RailStep = 4f;
        /// <summary>The platform never docks within this distance of the slide's axis (the chute leaves the rock there).</summary>
        public const float SlideClear = 8f;
        public static bool Parkable(float z) => z >= RailZ0 - 1e-3f && z <= RailZ1 + 1e-3f && Math.Abs(z - DesertSlide.MountZ) >= SlideClear - 1e-3f;
        /// <summary>The platform starts 0.3 m outside the edge of the plateau (the rock's lip would touch it on its way down); a fixed apron on the rim, <see cref="ApronX0"/>..edge, bridges the gap.</summary>
        public const float PlatformX0 = DesertIsland.PlateauX1 + 0.3f, PlatformX1 = PlatformX0 + Length;
        public const float ApronX0 = DesertIsland.PlateauX1 - 1.4f;
        public const float RailHeight = 1.05f;
        /// <summary>A bike ridden onto the platform stops this far before its outer end.</summary>
        public const float StopMargin = 1.0f;

        /// <summary>Is the point (island frame) on the platform's deck, within 'grow' metres of it?</summary>
        public static bool OnPlatform(float x, float z, float dockZ, float grow = 0f) => x >= PlatformX0 - grow && x <= PlatformX1 + grow && Math.Abs(z - dockZ) <= Width * 0.5f + grow;

        /// <summary>The part of the rim a bike may ride over while the platform is docked at dockZ: the apron and the deck (not the last metre of it). The rest of the edge stops a bike (<see cref="DesertIslandYard"/>).</summary>
        public static bool DockOpen(float x, float z, float dockZ) => x >= ApronX0 && x <= PlatformX1 - StopMargin && Math.Abs(z - dockZ) <= Width * 0.5f - 0.3f;

        /// <summary>Is a bike on the plateau at (x, z), going (vx, vz), headed for the platform docked at dockZ: carried straight on, would it come onto the deck between its rails? Such a bike is still braked on its
        /// way there, so that it stops before the far gate, while anywhere else the rim lets a ridden bike go.</summary>
        public static bool HeadsForDock(float x, float z, float vx, float vz, float dockZ) => vx > 0f && x < PlatformX0 && Math.Abs(z + vz * (PlatformX0 - x) / vx - dockZ) <= Width * 0.5f - 0.3f;

        /// <summary>How fast the gantry runs along its rail (m/s).</summary>
        public const float RailSpeed = 5f;

        // ------------------------------------------------------------------ the deck
        /// <summary>A bike on the deck keeps this far from the rails along the sides and from an end that is shut (a gate), and brakes at <see cref="DesertIslandYard.EdgeBrake"/> to stop there: it never hits a
        /// gate or a rail at speed (a crash would hurt the rider). An end that is open (the west one, when the platform is docked; the east one, when the ramp is down) is not an edge.</summary>
        public const float DeckSideMargin = 0.9f, DeckEndMargin = 0.9f;

        /// <summary>How far inside the room of the deck a point is (m, negative outside): u metres east of the west end of the deck, v metres north of its centre line. The open ends and what lies beyond them
        /// (the apron, the ramp, the sand) are not limited here.</summary>
        public static float DeckDepth(float u, float v, bool westOpen, bool eastOpen)
        {
            float d = 1000f;
            if (u >= 0f && u <= Length) d = Math.Min(d, Width * 0.5f - DeckSideMargin - Math.Abs(v));
            if (!westOpen) d = Math.Min(d, u - DeckEndMargin);
            if (!eastOpen) d = Math.Min(d, Length - DeckEndMargin - u);
            return d;
        }

        /// <summary>How deep inside the margin of the shut ends a point is (m, negative inside it): 1000 where no end is shut.</summary>
        static float EndDepth(float u, bool westOpen, bool eastOpen)
        {
            float d = 1000f;
            if (!westOpen) d = Math.Min(d, u - DeckEndMargin);
            if (!eastOpen) d = Math.Min(d, Length - DeckEndMargin - u);
            return d;
        }

        /// <summary>How far one can go from (u, v) in the direction (du, dv) before the margins of the deck (m), looking up to 'reach' metres ahead. A bike that is already inside a margin (put there, squeezed
        /// against a rail by a turn, or come onto the deck a little to one side, up the ramp) may go on along it and back in, never further out than it is: it is not stopped for being where it is.</summary>
        public static float DeckRoomAhead(float u, float v, float du, float dv, float reach, bool westOpen, bool eastOpen)
        {
            float len = (float)Math.Sqrt(du * du + dv * dv);
            if (len < 1e-4f) return reach;
            du /= len; dv /= len;
            float sideMax = Math.Max(Math.Abs(v), Width * 0.5f - DeckSideMargin) + 0.02f;
            float endFloor = Math.Min(EndDepth(u, westOpen, eastOpen), 0f) - 0.02f;
            for (float d = 0.25f; d <= reach; d += 0.25f)
            {
                float uu = u + du * d, vv = v + dv * d;
                if ((uu >= 0f && uu <= Length && Math.Abs(vv) > sideMax) || EndDepth(uu, westOpen, eastOpen) < endFloor) return Math.Max(0f, d - 0.25f);
            }
            return reach;
        }

        /// <summary>The velocity of a bike on the deck (u east, v north) after the margins have had their say: the same direction, the speed it may have (what it can still stop from before the margin). A bike that
        /// stands still, or goes away from the margin, is not touched.</summary>
        public static void LimitOnDeck(float u, float v, ref float vu, ref float vv, float top, float dt, bool westOpen, bool eastOpen)
        {
            float speed = (float)Math.Sqrt(vu * vu + vv * vv);
            if (speed < 0.05f) return;
            float t = Math.Max(top, speed);
            float reach = t * t / (2f * DesertIslandYard.EdgeBrake) + 2f;
            float room = DeckRoomAhead(u, v, vu, vv, reach, westOpen, eastOpen);
            float limit = room >= reach ? t : Math.Min(t, (float)Math.Sqrt(2f * DesertIslandYard.EdgeBrake * room));
            if (speed <= limit) return;
            float to = Math.Max(limit, speed - 22f * Math.Max(0f, dt));
            float k = to / speed;
            vu *= k; vv *= k;
        }

        // ------------------------------------------------------------------ the ride
        public const float MaxSpeed = 11f, Accel = 2.4f;

        /// <summary>One step of the platform: how far it hangs under its dock (m) and how fast it goes (m/s, positive down) towards 'target' (m under the dock). It speeds up gently, goes at <see cref="MaxSpeed"/> and
        /// brakes so as to stop exactly on the mark.</summary>
        public static void Advance(ref float drop, ref float speed, float target, float dt)
        {
            dt = Math.Max(0f, dt);
            float to = target - drop, dist = Math.Abs(to), dir = to >= 0f ? 1f : -1f;
            float vmax = Math.Min(MaxSpeed, (float)Math.Sqrt(2f * Accel * 0.9f * dist));
            float want = dir * vmax;
            float step = Accel * dt;
            speed = speed < want ? Math.Min(want, speed + step) : Math.Max(want, speed - step);
            drop += speed * dt;
            if (dist < 0.02f && Math.Abs(speed) < 0.35f || (to > 0f) != (target - drop > 0f) && dist < 0.5f) { drop = target; speed = 0f; }
        }

        /// <summary>The platform is docked, going down, on the sand, or going up.</summary>
        public enum State { Docked, Lowering, Grounded, Raising }

        /// <summary>While the platform is not at its dock the island holds still: its men stop pulling (the cables are out).</summary>
        public static bool HoldsIsland(State s) => s != State.Docked;

        /// <summary>A platform that nobody calls or rides comes back up after this long (s) on the sand, so that the island is let go.</summary>
        public const float IdleOnTheSand = 90f;

        // ------------------------------------------------------------------ the landing
        public const float Clear = 0.25f, MaxRelief = 3.0f, RampAngleDeg = 20f, MaxRamp = 14f;

        public struct Site
        {
            public bool ok;
            /// <summary>Why it cannot land here (empty when it can).</summary>
            public string why;
            /// <summary>The height of the deck on the sand (world y): 25 cm over the highest point of its footprint.</summary>
            public float plateY;
            /// <summary>How much the sand rises and falls under the platform (m).</summary>
            public float relief;
            /// <summary>The ramp from the outer end of the platform to the sand: its length along the slope (m) and where the sand is at its foot (world y).</summary>
            public float rampLength, rampFootY;
        }

        /// <summary>Where the platform would land: the sand under it (its centre is (cx, cz), world metres) must be nearly flat and clear of water and buildings, and a ramp of <see cref="RampAngleDeg"/> degrees
        /// folded down from its outer (east) end must meet the sand within <see cref="MaxRamp"/> metres. 'ground' is the height of the sand (or the water) at a point, 'blocked' says if a lake or a building is there.</summary>
        public static Site Ground(float cx, float cz, Func<float, float, float> ground, Func<float, float, bool> blocked)
        {
            var s = new Site { why = "" };
            float hx = Length * 0.5f, hz = Width * 0.5f;
            float hi = float.MinValue, lo = float.MaxValue;
            for (float dx = -hx; dx <= hx + 1e-3f; dx += 0.5f)
                for (float dz = -hz - 1f; dz <= hz + 1f + 1e-3f; dz += 0.5f)
                {
                    if (blocked(cx + dx, cz + dz)) { s.why = "c'è acqua o un edificio sotto la piattaforma"; return s; }
                    if (Math.Abs(dz) > hz) continue;
                    float g = ground(cx + dx, cz + dz);
                    hi = Math.Max(hi, g); lo = Math.Min(lo, g);
                }
            s.plateY = hi + Clear;
            s.relief = hi - lo;
            if (s.relief > MaxRelief) { s.why = "il terreno sotto la piattaforma è troppo ripido"; return s; }
            float tan = (float)Math.Tan(RampAngleDeg * Math.PI / 180.0), cos = (float)Math.Cos(RampAngleDeg * Math.PI / 180.0);
            float xe = cx + hx;
            for (float d = 0f; d <= MaxRamp + 1e-3f; d += 0.5f)
            {
                float y = s.plateY - tan * d;
                float g = Math.Max(ground(xe + d, cz), Math.Max(ground(xe + d, cz - 1.6f), ground(xe + d, cz + 1.6f)));
                if (blocked(xe + d, cz)) { s.why = "c'è acqua o un edificio davanti alla rampa"; return s; }
                if (y <= g + 0.05f) { s.ok = true; s.rampLength = d / cos; s.rampFootY = g; return s; }
            }
            s.why = "la sabbia scende troppo per la rampa";
            return s;
        }
    }
}
