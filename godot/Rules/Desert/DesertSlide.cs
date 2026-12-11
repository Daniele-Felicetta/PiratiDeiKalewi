using System;

namespace PryingEyes.Deserto
{
    /// <summary>The slide of the flying island: a long chute that is let down from the east edge of the rock to the sand when the lever is pulled, with walls on both sides, and that bikes and people use to go
    /// down (the way up is the lift, <see cref="DesertLift"/>). It is the way DOWN that has to be done well, because a bad slide throws a rider off the island:
    ///
    ///  - it is a real surface, a ramp the controller rides on (not a scripted fall): a flat apron over the rim, a crest that turns gently into a straight descent, and walls that keep the rider on it;
    ///  - its shape is made once, when it is let down, from the ground under it: it goes on to where it meets the sand, whatever the sand is like there, and it is only let down where that is safe
    ///    (<see cref="Try"/>: no water or building in its way, the sand at its foot not steeper than <see cref="MaxEndRise"/>, a contact within <see cref="MaxLength"/>); it chooses among a few directions;
    ///  - a rider cannot go too fast on it (<see cref="SpeedLimit"/>), nor leave it sideways;
    ///  - while it is out the island holds still.
    ///
    /// Pure code (no Unity, checked by <c>tools/desertlab</c> against the real ground of the desert along the whole path of the island). Island frame for the mount, world metres for the plan.</summary>
    public static class DesertSlide
    {
        // ------------------------------------------------------------------ where it is
        /// <summary>The chute leaves the east edge at this z (island frame), 16 m south of the lift's dock and clear of the planes' runway.</summary>
        public const float MountZ = 58f;
        public const float MountX = DesertIsland.PlateauX1;
        public const float Width = 4.4f, WallHeight = 1.15f, Thickness = 0.5f;
        /// <summary>How high the barrier at the sides stops anybody (m over the deck). The wall that can be seen is <see cref="WallHeight"/>, but a person who jumps (and jumps again in the air) can get over 1.15 m, and over a
        /// chute that drops away under the jump (24 degrees) the arc is higher than on the flat: over the wall the barrier goes on, invisible, to this height, so that nobody leaves the chute by mistake (the fall is 100 m or
        /// more). A leap off a bike (BikeJump) is allowed up here as anywhere, and its arc can clear the barrier: whoever does that leaves the chute on purpose.</summary>
        public const float RailHeight = 4.5f;
        /// <summary>The slope of the straight part, in degrees: steep enough to be a slide and not so steep that a bike cannot be held on it.</summary>
        public const float AngleDeg = 24f;
        /// <summary>The flat apron over the rim and the length (horizontal) of the crest where it turns into the slope.</summary>
        public const float Apron = 3f, Crest = 12f;
        public const float MaxLength = 640f;
        public const float Step = 2f;
        /// <summary>The foot is buried this deep in the sand: the surface of the chute meets the sand with no gap.</summary>
        public const float Bury = 2.5f;
        /// <summary>The contact is found when the chute is this far over the sand (m).</summary>
        public const float Clearance = 0.12f;
        /// <summary>The sand at the foot may rise at most this much along the chute (degrees); a wall of sand would stop a bike dead.</summary>
        public const float MaxEndRise = 28f;
        /// <summary>The chute stays this far over the top of any building along its line (m); and the sand at its foot (and for <see cref="RunOut"/> metres beyond) must not be water.</summary>
        public const float OverBuildings = 8f, RunOut = 14f;
        /// <summary>A bike goes down at most this fast along the slope (m/s): 54 km/h along it, 49 km/h over the ground (<see cref="HorizontalLimit"/>, what the speedometer shows), a ride of about half a minute.</summary>
        public const float SpeedLimit = 15f;
        /// <summary>The directions tried, degrees from due east towards the north: straight first, then each side.</summary>
        public static readonly float[] Yaws = { 0f, 15f, -15f, 30f, -30f };

        public static float Tan => (float)Math.Tan(AngleDeg * Math.PI / 180.0);

        /// <summary>Why a plan is refused (<see cref="Plan.why"/>), in the words the player reads.</summary>
        public const string WhyBuilding = "un edificio sulla via dello scivolo", WhyLake = "lo scivolo finirebbe in un lago",
            WhySteep = "la sabbia alla fine dello scivolo è troppo ripida", WhyNoSand = "lo scivolo non trova la sabbia";

        /// <summary>The height of the chute's surface over the deck at horizontal distance s from the rim (m, negative below): flat for the apron, a parabola that reaches the slope over the crest, then straight.</summary>
        public static float Drop(float s)
        {
            if (s <= Apron) return 0f;
            float u = s - Apron;
            if (u < Crest) return -Tan * u * u / (2f * Crest);
            return -Tan * (u - Crest * 0.5f);
        }

        /// <summary>The slope of the surface at horizontal distance s (rise over run, negative down).</summary>
        public static float Slope(float s)
        {
            if (s <= Apron) return 0f;
            float u = s - Apron;
            return u < Crest ? -Tan * u / Crest : -Tan;
        }

        public struct Plan
        {
            public bool ok;
            /// <summary>Why it cannot be let down (empty when it can).</summary>
            public string why;
            /// <summary>The direction (degrees from due east towards the north) and the horizontal length down to the sand (m), where it meets it and how much the sand rises there (degrees).</summary>
            public float yaw, length, contactY, endRise;
        }

        /// <summary>The first direction in <see cref="Yaws"/> in which the chute can be let down from (x0, z0) at height baseY (world metres, the deck at the rim), or the reason of the first.</summary>
        public static Plan Choose(float x0, float z0, float baseY, Func<float, float, float> ground, Func<float, float, float> buildingTop, Func<float, float, bool> water)
        {
            Plan first = default; bool any = false;
            foreach (float yaw in Yaws)
            {
                var p = Try(x0, z0, baseY, yaw, ground, buildingTop, water);
                if (p.ok) return p;
                if (!any) { first = p; any = true; }
            }
            return first;
        }

        /// <summary>The chute in one direction: walks along its line from the rim until its surface (or, for the width of the chute, its lowest edge) meets the sand, and judges the contact. 'ground' is the
        /// height of the sand, 'buildingTop' the height of the top of what is built there (a very low number where nothing is), 'water' says if a lake is there.</summary>
        public static Plan Try(float x0, float z0, float baseY, float yawDeg, Func<float, float, float> ground, Func<float, float, float> buildingTop, Func<float, float, bool> water)
        {
            var plan = new Plan { why = "", yaw = yawDeg };
            double a = yawDeg * Math.PI / 180.0;
            float dx = (float)Math.Cos(a), dz = (float)Math.Sin(a), px = -dz, pz = dx;
            float half = Width * 0.5f + 0.4f;
            for (float s = 0f; s <= MaxLength; s += Step)
            {
                float x = x0 + dx * s, z = z0 + dz * s;
                float y = baseY + Drop(s);
                float g = Math.Max(ground(x, z), Math.Max(ground(x + px * half, z + pz * half), ground(x - px * half, z - pz * half)));
                if (s > Apron)
                {
                    // a building: the chute passes over it with room to spare, or it is not let down here
                    float top = Math.Max(buildingTop(x, z), Math.Max(buildingTop(x + px * half, z + pz * half), buildingTop(x - px * half, z - pz * half)));
                    if (y < top + OverBuildings) { plan.why = WhyBuilding; return plan; }
                }
                if (s > Apron + Crest && y <= g + Clearance)
                {
                    for (float r = -half; r <= RunOut + 1e-3f; r += 2f)
                        if (water(x + dx * r, z + dz * r) || water(x + dx * r + px * half, z + dz * r + pz * half) || water(x + dx * r - px * half, z + dz * r - pz * half)) { plan.why = WhyLake; return plan; }
                    float g1 = ground(x + dx * 4f, z + dz * 4f), g0 = ground(x - dx * 4f, z - dz * 4f);
                    float rise = (float)(Math.Atan2(g1 - g0, 8f) * 180.0 / Math.PI);
                    plan.length = s; plan.contactY = y; plan.endRise = rise;
                    if (rise > MaxEndRise) { plan.why = WhySteep; return plan; }
                    plan.ok = true;
                    return plan;
                }
            }
            plan.why = WhyNoSand;
            return plan;
        }

        /// <summary>The speed along the chute that a bike is held to (m/s): the limit, or what it has if that is less.</summary>
        public static float Held(float alongSpeed) => Math.Min(alongSpeed, SpeedLimit);

        // ------------------------------------------------------------------ the shape, in pieces
        /// <summary>The chute goes this much further than where it meets the sand: its foot is buried (<see cref="Bury"/> m under the sand at the contact), so that the surface runs into the sand with no gap.</summary>
        public static float BuriedLength(float length) => length + Bury / Tan;

        /// <summary>The pad under the entrance: the chute starts this far back on the deck (a plate a little over the paving), so that its start is inside the rim whatever way it leaves.</summary>
        public const float PadBack = 3f;
        /// <summary>The surface of the chute is this far over the line of <see cref="Drop"/> (the plate over the paving of the deck; the colliders and the picture have the same).</summary>
        public const float SurfaceLift = 0.02f;
        /// <summary>Over the straight part the chute is made in pieces of this length (m).</summary>
        public const float Piece = 12f;

        /// <summary>Where the chute has its cross-sections (horizontal metres from the rim, from <see cref="PadBack"/> before it to 'total'): every 1.5 m over the apron and the crest, where it bends, then every
        /// <see cref="Piece"/> metres, where it is straight, and the last at 'total'. Between two of them the surface, the walls and the colliders are straight.</summary>
        public static void Sections(float total, System.Collections.Generic.List<float> into)
        {
            into.Clear();
            into.Add(-PadBack);
            float bend = Apron + Crest;
            for (float s = 0f; s < bend - 1e-3f; s += 1.5f) into.Add(s);
            for (float s = bend; s < total - 1e-3f; s += Piece) into.Add(s);
            into.Add(total);
        }

        // ------------------------------------------------------------------ the way down: the funnel before the chute and the speed on it
        /// <summary>A bike is brought down to the limit before it reaches the chute, at this rate (m/s2), from this far (m), and on the chute it is held to it at most at <see cref="RideBrake"/>.</summary>
        public const float ApproachBrake = 8f, Approach = 30f, RideBrake = 14f;

        /// <summary>The most a bike may go at, horizontally (m/s): <see cref="SpeedLimit"/> along the slope.</summary>
        public static float HorizontalLimit => SpeedLimit * (float)Math.Cos(AngleDeg * Math.PI / 180.0);

        /// <summary>The speed along the axis (m/s) a bike may have at s metres from the rim: on the chute the limit; before it what it can still be brought down to the limit from by braking at <see cref="ApproachBrake"/>.</summary>
        public static float Allowed(float s) => s >= 0f ? HorizontalLimit : (float)Math.Sqrt(HorizontalLimit * HorizontalLimit + 2f * ApproachBrake * -s);

        /// <summary>Where a point of the plan is in the frame of the chute: s metres along its axis from the mount (negative before the rim), t metres to the left of the axis.</summary>
        public static void ToChute(float x, float z, float x0, float z0, float yawDeg, out float s, out float t)
        {
            double a = yawDeg * Math.PI / 180.0;
            float dx = (float)Math.Cos(a), dz = (float)Math.Sin(a), px = x - x0, pz = z - z0;
            s = px * dx + pz * dz;
            t = -px * dz + pz * dx;
        }

        /// <summary>Is the point in the funnel that leads to the chute, or on the chute (down to its foot, 'length' metres from the rim)?</summary>
        public static bool InFunnel(float s, float t, float length) => s >= -Approach && s <= length + 2f && Math.Abs(t) <= Width * 0.5f + (s < 0f ? 1.2f : 0.7f);

        /// <summary>The speed of a bike along the axis (m/s, positive down the chute) after the chute has had its say. Before the rim a bike that goes towards it is brought down to what <see cref="Allowed"/> says;
        /// on the chute, either way, it is held to the limit. Never harder than the brakes (so never a crash), and a bike that is not in the funnel is not touched.</summary>
        public static float LimitAlong(float s, float t, float length, float along, float dt)
        {
            if (!InFunnel(s, t, length)) return along;
            if (s < 0f && along <= 0f) return along;
            float cap = Allowed(s), a = Math.Abs(along);
            if (a <= cap) return along;
            float to = Math.Max(cap, a - (s < 0f ? 22f : RideBrake) * Math.Max(0f, dt));
            return along < 0f ? -to : to;
        }
    }
}
