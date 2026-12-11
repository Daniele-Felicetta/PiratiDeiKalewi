using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    /// <summary>The cathedral of the desert is a flying island: a giant rock that hangs far above the towers, with the church, the churchyard and the market on top.
    /// It does not move by itself. Men that the player hires pull it with ropes from the sand, one rope each, walking ahead of it; with nobody pulling it hangs where it is.
    /// The way down is a rope that is always tied to the tip of a stone jetty and always reaches the ground, and it is also the only way up.
    ///
    /// This file is the pure part (no Unity, checked by <c>tools/desertlab</c>): where the island flies, how fast it goes for so many men, what a man costs, where the ropes are tied
    /// and where the men stand, how a climber moves on the rope and what the island carries along. The body of the rock is <see cref="DesertIslandGen"/>; what is seen and touched is in
    /// <c>Scripts/Deserto/DesertIsland*.cs</c>.
    ///
    /// <b>Frames.</b> The cathedral is built where it always was (its plan is in decimetres from the origin, the church floor at y = 0): that is the <i>island frame</i>. The island is that
    /// frame moved by <see cref="OffsetX"/>, <see cref="FloorY"/> and <see cref="OffsetZ"/> of the path length <c>s</c>: world = island + (OffsetX, FloorY, OffsetZ(s)). Nothing but a
    /// translation, so the plan of the church, the furniture and the colliders keep their own coordinates inside it.</summary>
    public static class DesertIsland
    {
        // ------------------------------------------------------------------ where it flies
        /// <summary>The world height of the church floor (m). The sand at the cathedral is <see cref="DesertWorld.GroundY"/>, 172 m lower: the tallest tower is 76 m, the tallest butte 95 m.
        /// (It was 208 m: "a little lower" was asked on 30 November, and the rope is that much shorter to climb.)</summary>
        public const float FloorY = 170f;
        /// <summary>How much rock hangs under the plateau (m). The tip of the island is 124 m over the flat sand at the start and, with the dunes (up to 33 m), the tallest tower on the
        /// tallest pad and the roof banners, always more than <see cref="MinClearance"/> over everything (checked along the whole path by the lab, for several seeds).</summary>
        public const float Thickness = 46f;
        /// <summary>The least distance (m) between the rock and anything under it, along the whole path (the lab checks it).</summary>
        public const float MinClearance = 15f;
        /// <summary>The top of the plateau, a little under the church floor (island frame, m).</summary>
        public const float DeckY = -0.04f;
        /// <summary>The plateau (island frame, m): a rounded rectangle with the cathedral (x 0..47, z 0..66) near its middle. The forecourt lies south of the churchyard.</summary>
        public const float PlateauX0 = -34f, PlateauX1 = 81f, PlateauZ0 = -34f, PlateauZ1 = 104f, CornerRadius = 22f;
        public static float PlateauCentreX => (PlateauX0 + PlateauX1) * 0.5f;
        public static float PlateauCentreZ => (PlateauZ0 + PlateauZ1) * 0.5f;

        /// <summary>The stone jetty that leaves the south edge of the plateau on the axis of the churchyard's gate (x 18): its width, its length, and the rope that hangs from the davit at its end.</summary>
        public const float JettyX = 18f, JettyHalfWidth = 2.2f, JettyLength = 15f;
        /// <summary>Where the climbing rope hangs (island frame): 1.4 m beyond the end of the jetty. The pulley is <see cref="RopeTopHeight"/> over the deck.</summary>
        public const float RopeX = JettyX, RopeZ = PlateauZ0 - JettyLength - 1.4f, RopeTopHeight = 4.6f;
        /// <summary>The end of the jetty and the point where a climber who reaches the top is put down (island frame, z).</summary>
        public const float JettyEndZ = PlateauZ0 - JettyLength, LandingZ = JettyEndZ + 0.9f;

        /// <summary>Where the player is born and reborn: on the churchyard, by the gate to the forecourt (island frame).</summary>
        public const float SpawnX = 18f, SpawnZ = 2.2f;

        // ------------------------------------------------------------------ the path
        /// <summary>The island goes due south (-z, the way the churchyard faces) in a straight line; at path length s it is s metres from where it started. It stops at <see cref="MaxPath"/>:
        /// the desert ends at <see cref="DesertWorld.WorldRadius"/> and the men walk ahead of it.</summary>
        public const float MaxPath = 17000f;
        public static float OffsetX => 0f;
        public static float OffsetZ(float s) => -s;
        /// <summary>World position of a point of the island frame when the island has gone s metres.</summary>
        public static void ToWorld(float x, float z, float s, out float wx, out float wz) { wx = x + OffsetX; wz = z + OffsetZ(s); }
        /// <summary>The point of the island frame under a world position (x, z) when the island has gone s metres.</summary>
        public static void ToLocal(float wx, float wz, float s, out float x, out float z) { x = wx - OffsetX; z = wz - OffsetZ(s); }

        // ------------------------------------------------------------------ the men
        public const int MaxMen = 12;
        /// <summary>How fast the island goes for so many men (m/s): half a metre a second for each of the first four, then three tenths for each. Nobody pulls: it hangs. Twelve men go at
        /// 4.4 m/s, slower than a sprint (5.9), so that a walker always catches up with the rope.</summary>
        public static float TargetSpeed(int men)
        {
            if (men <= 0) return 0f;
            men = Math.Min(men, MaxMen);
            return men <= 4 ? 0.5f * men : 2f + 0.3f * (men - 4);
        }

        /// <summary>The island speeds up and slows down gently (m/s^2): a hired man does not make it jump.</summary>
        public const float Acceleration = 0.18f;
        public static float Accelerate(float speed, float target, float dt)
        {
            float step = Acceleration * Math.Max(0f, dt);
            if (speed < target) return Math.Min(target, speed + step);
            return Math.Max(target, speed - step * 1.5f);
        }

        /// <summary>While the platform of the lift is out, or the slide is let down, the island is held: its men let go of the ropes and the brakes of the gantry stop it, much sooner than the men's own brake
        /// (m/s^2): at 4.4 m/s it is still in four seconds and nine metres. Nothing is let down onto the sand before that.</summary>
        public const float HoldBrake = 1.2f;

        /// <summary>One step of the path: the new length and speed after dt seconds. The island never goes beyond <see cref="MaxPath"/>. 'hold': the brakes of the lift or the slide are on.</summary>
        public static void Advance(ref float s, ref float speed, int men, bool halted, float dt, bool hold = false)
        {
            float target = halted ? 0f : TargetSpeed(men);
            if (s >= MaxPath) target = 0f;
            speed = hold ? Math.Max(0f, speed - HoldBrake * Math.Max(0f, dt)) : Accelerate(speed, target, dt);
            s = Math.Min(MaxPath, s + speed * Math.Max(0f, dt));
            if (s >= MaxPath) speed = 0f;
        }

        /// <summary>What a man costs when 'hired' men are already pulling: points, wood, iron and, from the sixth, one of the three rare resources (embers, hearts, blood, in turn).</summary>
        public struct HireCost
        {
            public int points, wood, iron, rare;
            /// <summary>0 embers (brace), 1 hearts (cuori), 2 blood (sangue).</summary>
            public int rareKind;
            public bool Free => points == 0 && wood == 0 && iron == 0 && rare == 0;
        }

        public static HireCost Cost(int hired)
        {
            int c = Math.Max(0, hired);
            return new HireCost
            {
                points = 400 + 200 * c,
                wood = 6 + 2 * c,
                iron = 4 + 2 * c,
                rare = c >= 5 ? 1 + (c - 5) / 3 : 0,
                rareKind = c % 3,
            };
        }

        // ------------------------------------------------------------------ the ropes of the men
        /// <summary>The cleats the men's ropes are tied to, on the south edge of the plateau (island frame): the first man on the left of the climbing rope, the second on the right, and so on
        /// outwards; the climbing rope hangs in the middle with 8 m on each side clear, so that no rope crosses it.</summary>
        public const float AnchorGap = 8f, AnchorSpacing = 3.8f, AnchorHeight = 1.15f, AnchorZ = PlateauZ0 + 1.6f;
        public static float AnchorX(int k) => RopeX + ((k & 1) == 0 ? -1f : 1f) * (AnchorGap + AnchorSpacing * (k >> 1));
        /// <summary>How far beyond the south edge the man stands (m): the farthest are 40 m farther than the nearest.</summary>
        public static float Ahead(int k) => 140f + 8f * (k >> 1);
        /// <summary>The height of a hand on the rope above the sand (m).</summary>
        public const float HandHeight = 1.25f;

        /// <summary>The widest band the men's lines can fill (world x, when the island is at the start): the lines of all <see cref="MaxMen"/> men, so that it does not change when a man is hired.</summary>
        public static float BandX0 => RopeX + OffsetX - AnchorGap - AnchorSpacing * ((MaxMen - 1) >> 1);
        public static float BandX1 => RopeX + OffsetX + AnchorGap + AnchorSpacing * ((MaxMen - 1) >> 1);

        public const float AvoidMargin = 3.5f, AvoidTaper = 28f;
        /// <summary>How far from a man the places that bend the band are looked for (m).</summary>
        public const float AvoidReach = AvoidTaper + AvoidMargin + 12f;
        [ThreadStatic] static List<Site> scratch;

        /// <summary>How far to the side (m) the band of men walks at a z, so that no one crosses a place: it keeps its line until a footprint (with its margin) lies within
        /// <see cref="AvoidTaper"/> metres ahead and then moves, the shorter way, to clear it and is clear all along it. The men keep their order and their distance from each other:
        /// they all move by the same amount (each at his own z). A pure function of z and the list of places (in the order <see cref="DesertWorld.SitesNear"/> gives them), so that two
        /// machines with the same places put the men in the same spots. (When two places stand closer together than the band is wide, no move clears both: the men cross the second.)</summary>
        public static float Shift(float z, List<Site> places)
        {
            float d = 0f;
            for (int i = 0; i < places.Count; i++)
            {
                var s = places[i];
                float x0 = s.fx0 - AvoidMargin, x1 = s.fx1 + AvoidMargin, z0 = s.fz0 - AvoidMargin, z1 = s.fz1 + AvoidMargin;
                float dz = Math.Max(Math.Max(z0 - z, z - z1), 0f);
                float w = 1f - DesertNoise.Smooth(0f, AvoidTaper, dz);
                if (w <= 0f) continue;
                float a = BandX0 + d - 0.6f, b = BandX1 + d + 0.6f;
                if (b <= x0 || a >= x1) continue;
                float left = x0 - b, right = x1 - a;                 // the moves that clear it (left is negative)
                d += (-left < right ? left : right) * w;
            }
            return d;
        }

        /// <summary>The world position of man k when the island has gone s metres: on his own line, in front of the south edge, moved aside round the places. 'generate' asks the world for
        /// every place near him (the lab, and the first look); otherwise only the places that are already made are used, which costs nothing and is what every frame does.</summary>
        public static void ManAt(int k, float s, out float x, out float z, bool generate = false)
        {
            z = PlateauZ0 - Ahead(k) + OffsetZ(s);
            var near = scratch ??= new List<Site>();
            float mid = (BandX0 + BandX1) * 0.5f, reach = AvoidReach + (BandX1 - BandX0) * 0.5f + 60f;     // the 60 m: a second place that the move round the first runs into
            if (generate) DesertWorld.SitesNear(mid, z, reach, near);
            else DesertWorld.SitesNearKnown(mid, z, reach, near);
            x = AnchorX(k) + OffsetX + Shift(z, near);
        }

        /// <summary>Where the rope of man k is tied on the island (island frame).</summary>
        public static void AnchorPoint(int k, out float x, out float y, out float z) { x = AnchorX(k); y = AnchorHeight; z = AnchorZ; }

        // ------------------------------------------------------------------ the climbing rope
        /// <summary>The height at which the end of the rope hangs over a point of the desert: the sand, or the water of a lake (m, world).</summary>
        public static float RopeGround(float x, float z) => DesertWorld.LakeAt(x, z, out var lake, out _) ? lake.Surface : DesertWorld.Height(x, z);

        /// <summary>The lowest end of the rope, a little over the sand (m, world).</summary>
        public static float RopeBottom(float groundY) => groundY + 0.12f;
        /// <summary>The length of the rope that hangs over a ground at 'groundY' (world), pulley included.</summary>
        public static float RopeLength(float groundY) => FloorY + RopeTopHeight - RopeBottom(groundY);
        /// <summary>The height of the deck of the jetty over the end of the rope: a climber whose feet are this high steps off onto the jetty.</summary>
        public static float DeckAlong(float groundY) => FloorY + DeckY - RopeBottom(groundY);

        /// <summary>The rope is ridden like the cable of the grappling hook: the winch of the harness clamps on it and takes the rider along it, with the pull, the top speed and the brake of the
        /// grapple's reel (<see cref="GrappleReel"/>). 'speed' is the speed along the rope (m/s, positive up, towards the pulley); 'way' is 1 (up), -1 (down) or 0 (held still); 'left' is how far
        /// the end of the line is that way (m). Returns the speed after dt seconds: the reel brakes into the end.</summary>
        public static float LineSpeed(float speed, int way, float left, float dt)
        {
            if (dt <= 0f) return speed;
            if (way == 0)
            {
                float step = GrappleReel.Brake * dt;
                return speed > 0f ? Math.Max(0f, speed - step) : Math.Min(0f, speed + step);
            }
            return way * GrappleReel.Advance(way * speed, Math.Max(0f, left) + GrappleReel.StopDistance, dt);
        }

        /// <summary>The ride has arrived at an end of the line when so little of it is left (m).</summary>
        public const float LineEnd = 0.05f;

        /// <summary>A hand's reach for the rope (m, horizontal): a player on the sand this close to the line of the rope, and no higher than <see cref="GrabHeight"/> over its end, can take it.
        /// The rope end is dragged over the sand at the speed of the island, so the reach is generous.</summary>
        public const float GrabReach = 3.4f, GrabHeight = 4.0f;
        /// <summary>On the jetty the rope is taken from within this distance of its line (m).</summary>
        public const float JettyGrabReach = 3.0f;

        /// <summary>How far the rope sways at a depth (0 at the pulley, 1 at the foot) and a time: slowly, a little more at the foot; and it trails behind the island a little more the faster it goes.
        /// The same offset is used to draw the rope and to hold the climber on it.</summary>
        public static void RopeSway(float depth, float time, float speed, out float dx, out float dz)
        {
            float d = Math.Max(0f, Math.Min(1f, depth));
            float shape = d * d * (0.55f + 0.45f * d);
            float a = (float)Math.Sin(time * 0.71f + d * 1.9f), b = (float)Math.Sin(time * 0.53f + 2.3f - d * 1.3f);
            dx = shape * (0.55f * a + 0.15f * b);
            dz = shape * (0.45f * b + 0.10f * a) + shape * 0.28f * speed;     // moving to -z, the rope trails to +z
        }

        // ------------------------------------------------------------------ what the island carries
        /// <summary>Is the point (island frame) over the plateau or the jetty, within 'grow' metres of the edge?</summary>
        public static bool OverPlate(float x, float z, float grow = 0f)
        {
            if (Math.Abs(x - JettyX) <= JettyHalfWidth + grow && z <= PlateauZ0 + grow && z >= JettyEndZ - grow) return true;
            return RoundedBox(x, z, grow) <= 0f;
        }

        /// <summary>Signed distance (m) from the edge of the rounded rectangle of the plateau: negative inside.</summary>
        public static float RoundedBox(float x, float z, float grow = 0f)
        {
            float hx = (PlateauX1 - PlateauX0) * 0.5f - CornerRadius, hz = (PlateauZ1 - PlateauZ0) * 0.5f - CornerRadius;
            float qx = Math.Abs(x - PlateauCentreX) - hx, qz = Math.Abs(z - PlateauCentreZ) - hz;
            float ox = Math.Max(qx, 0f), oz = Math.Max(qz, 0f);
            return (float)Math.Sqrt(ox * ox + oz * oz) + Math.Min(Math.Max(qx, qz), 0f) - CornerRadius - grow;
        }

        /// <summary>The island carries whoever stands on it (or jumps from it): over the plateau, from just under the deck to 60 m over it (the bell tower). All three are in the island frame
        /// (y over the church floor).</summary>
        public static bool Carries(float x, float y, float z) => y >= -2.5f && y <= 60f && OverPlate(x, z, 1.5f);

        /// <summary>The island is a sanctuary: nothing hunts on it and nothing that flies stays over it (the cathedral, with a margin of the plateau). In the island frame.</summary>
        public static bool Sanctuary(float x, float y, float z) => y >= -6f && y <= 80f && OverPlate(x, z, 12f);
    }
}
