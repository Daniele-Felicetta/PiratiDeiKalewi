using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using PryingEyes;
using PryingEyes.Deserto;
using PryingEyes.Proc;

// How one moves and sees: the plane, the leap, the landing, parkour, swimming, the view, the grapple.
static partial class Program
{
    static void Flight()
    {
        const float dt = 0.02f;
        float speed = 0f;
        for (int i = 0; i < 150; i++) speed = DesertFlight.ForwardSpeed(speed, 1f, true, dt);
        Check("FLIGHT_TAKEOFF", speed >= DesertFlight.TakeoffSpeed && speed <= DesertFlight.TopSpeed
            && DesertFlight.VerticalSpeed(0f, true, true, false, 100f) < 0f
            && DesertFlight.VerticalSpeed(speed, true, true, false, 100f) > 0f
            && DesertFlight.VerticalSpeed(speed, true, false, false, 100f) < 0f,
            $"{speed:F1} m/s after three seconds");
        Check("FLIGHT_CRUISE", DesertFlight.VerticalSpeed(speed, false, false, false, 100f) == 0f
            && DesertFlight.VerticalSpeed(speed, false, true, false, 0f) == 0f
            && DesertFlight.VerticalSpeed(10f, false, true, false, 100f) < 0f, "level flight, ceiling and stall");
        bool descends = DesertFlight.VerticalSpeed(speed, false, true, true, 100f) < 0f;
        for (int i = 0; i < 150; i++) speed = DesertFlight.ForwardSpeed(speed, -1f, true, dt);
        Check("FLIGHT_LANDING", descends && speed == 0f, $"{speed:F1} m/s after landing and braking");
        // the way back to the flying island: its deck is far over the ceiling above the sand, and near it a plane in the air may climb over the deck again
        const float sand = 0f, deck = DesertIsland.FloorY + DesertIsland.DeckY;
        float open = sand + DesertFlight.Ceiling;
        float y = open, flown = 0f, fast = DesertFlight.TopSpeed;
        for (int i = 0; i < 4000 && y < deck + 10f; i++)
        {
            y += DesertFlight.VerticalSpeed(fast, false, true, false, DesertFlight.CeilingAt(sand, deck, DesertFlight.IslandReach - flown, false) - y) * dt;
            flown += fast * dt;
        }
        Check("FLIGHT_COMES_BACK_TO_THE_ISLAND", deck > open + 20f && y >= deck + 10f && flown < DesertFlight.IslandReach - 80f
            && DesertFlight.CeilingAt(sand, deck, 100f, false) >= deck + 30f && DesertFlight.CeilingAt(sand, deck, 100f, true) == open
            && DesertFlight.CeilingAt(sand, deck, DesertFlight.IslandReach + 1f, false) == open && DesertFlight.CeilingAt(sand, deck, float.MaxValue, false) == open,
            $"from the ceiling over the sand ({open:F0} m) at top speed the plane is {y - deck:F0} m over the deck after {flown:F0} m of the {DesertFlight.IslandReach:F0} m round the island");
    }

    /// <summary>The leap off a moving bike (Rules/Desert/BikeJump.cs). The first rule doubled the height at each higher price and the dearest bike threw its rider 1,280 m up.</summary>
    static void Leap()
    {
        float lowest = float.MaxValue, highest = 0f, previous = 0f;
        bool monotone = true;
        for (float v = 0f; v <= 60f; v += 0.25f)
        {
            float h = BikeJump.Height(v);
            lowest = Math.Min(lowest, h); highest = Math.Max(highest, h);
            monotone &= h >= previous - 1e-6f;
            previous = h;
        }
        Check("BIKEJUMP_HEIGHT_IS_BOUNDED", lowest >= BikeJump.MinHeight - 1e-4f && highest <= BikeJump.MaxHeight + 1e-4f && monotone,
            $"every speed from 0 to 60 m/s leaps between {lowest:F2} and {highest:F2} m, never lower for a faster bike");
        Check("BIKEJUMP_FIRST_BIKE_KEEPS_ITS_HEIGHT", Math.Abs(BikeJump.Height(23f) - 2.5f) < 0.005f,
            $"{BikeJump.Height(23f):F2} m at the 23 m/s (83 km/h) of the first bike, as before");
        Check("BIKEJUMP_FASTEST_BIKE_IS_NOT_A_ROCKET", BikeJump.Height(33f) > BikeJump.Height(23f) && BikeJump.Height(33f) < 4f && BikeJump.Height(38f) <= 4f,
            $"{BikeJump.Height(33f):F2} m at 33 m/s and {BikeJump.Height(38f):F2} m at the 38 m/s of the turbo (it was 1,280 m on the dearest bike)");
        bool apex = true; string worst = "";
        foreach (float v in new[] { 4f, 9f, 14f, 23f, 28f, 33f, 38f })
        {
            float up = BikeJump.TakeoffVelocity(v, 17.5f);
            float reached = up * up / (2f * 17.5f);
            if (Math.Abs(reached - BikeJump.Height(v)) > 0.005f * BikeJump.Height(v)) { apex = false; worst = $"{v} m/s"; }
        }
        Check("BIKEJUMP_TAKEOFF_REACHES_THE_HEIGHT", apex, apex ? "under the player's gravity (17.5) the upward speed reaches the height" + " for seven speeds from 4 to 38 m/s" : "wrong at " + worst);
        Check("BIKEJUMP_CARRY_IS_CAPPED", BikeJump.CarriedSpeed(10f) == 10f && BikeJump.CarriedSpeed(38f) == BikeJump.MaxCarry && BikeJump.CarriedSpeed(-12f) == 12f,
            $"10 m/s keeps 10, the 38 m/s of the turbo keeps {BikeJump.CarriedSpeed(38f):F0}, reverse at 12 keeps 12");
        Check("BIKEJUMP_NEEDS_SPEED_ON_THE_WHEELS_AND_NOTHING_IN_THE_AIR", !BikeJump.Leaps(BikeJump.MinSpeed - 0.1f, true) && BikeJump.Leaps(BikeJump.MinSpeed, true) && BikeJump.Leaps(-6f, true) && BikeJump.Leaps(20f, false) && BikeJump.Leaps(0f, false),
            "on the wheels, under 4 m/s the rider steps off and from 4 he leaps (in reverse too); in the air he leaps at any speed, even a bike that hangs still");
        // the leap in the air: the push is on top of the climb or the fall the bike had (a bike that falls at 20 m/s leaves the rider falling at 15.5, one at the top of its arc throws him 4.5 up)
        Check("BIKEJUMP_AIR_LAUNCH_KEEPS_THE_WAY_OF_THE_BIKE_AND_ADDS_A_PUSH", Math.Abs(BikeJump.AirLaunch(0f) - BikeJump.AirPush) < 1e-5f && Math.Abs(BikeJump.AirLaunch(-20f) - (BikeJump.AirPush - 20f)) < 1e-5f && BikeJump.AirLaunch(6f) > BikeJump.AirLaunch(0f) && BikeJump.AirPush > 0f && BikeJump.AirPush < BikeJump.TakeoffVelocity(BikeJump.MinSpeed, 17.5f),
            $"at the top of the arc {BikeJump.AirLaunch(0f):F1} m/s up, falling at 20 {BikeJump.AirLaunch(-20f):F1}, climbing at 6 {BikeJump.AirLaunch(6f):F1}; a leap on the wheels at the slowest speed throws {BikeJump.TakeoffVelocity(BikeJump.MinSpeed, 17.5f):F1}");
        // a plane in the air is left with Use held: a tap lands it and the time of the hold is a few tenths of a second, never instant and never long
        Check("BIKEJUMP_BAIL_HOLD_IS_A_SHORT_DELIBERATE_HOLD", BikeJump.BailHold >= 0.4f && BikeJump.BailHold <= 1f,
            $"the hold that leaves a plane in the air is {BikeJump.BailHold:F1} s");
        // what nobody rides falls under the gravity of the body, never faster than its terminal speed, and a landing from under the thud speed is quiet, from the stop speed is the loudest
        Check("BIKEJUMP_FALL_NUMBERS", BikeJump.FallGravity == 17.5f && BikeJump.FallTerminal > 30f && BikeJump.LandingThud(BikeJump.FallThud) == 0f && BikeJump.LandingThud(BikeJump.FallStops) == 1f && BikeJump.LandingThud(1000f) == 1f && BikeJump.LandingThud(-3f) == 0f && BikeJump.FallStops < BikeJump.FallTerminal,
            $"gravity {BikeJump.FallGravity:F1}, terminal {BikeJump.FallTerminal:F0}, quiet under {BikeJump.FallThud:F0} m/s, loudest from {BikeJump.FallStops:F0}");
        foreach (float v0 in new[] { 23f, 33f, 38f })
        {
            float v = v0, t = 0f, d = 0f;
            const float dt = 0.02f;
            while (v > 0.6f && t < BikeJump.CoastMaxTime) { v -= BikeJump.CoastDeceleration(v) * dt; d += v * dt; t += dt; }
            Check("BIKEJUMP_EMPTY_BIKE_STOPS", v <= 0.6f && d < 80f, $"from {v0:F0} m/s the bike with nobody on it stops after {t:F1} s and {d:F0} m");
        }
    }

    /// <summary>What a landing is worth (Rules/Desert/DesertLanding.cs).</summary>
    static void Landing()
    {
        Check("LANDING_ORDINARY_JUMP_IS_NOT_FELT", !DesertLanding.Felt(4.6f) && !DesertLanding.Felt(3f) && DesertLanding.Felt(6.5f),
            "a jump comes down at 4.6 m/s and a stair at less: nothing; a 1.2 m drop is 6.5 m/s: felt");
        float previous = -1f;
        bool monotone = true;
        for (float f = 0f; f <= 22.5f; f += 0.5f) { float s = DesertLanding.Strength(f); monotone &= s >= previous && s >= 0f && s <= 1f; previous = s; }
        Check("LANDING_STRENGTH_RISES_TO_ONE", monotone && DesertLanding.Strength(DesertLanding.FeltFrom) == 0f && DesertLanding.Strength(DesertLanding.FullAt) == 1f && DesertLanding.Strength(22f) == 1f,
            $"0 at {DesertLanding.FeltFrom} m/s, 1 at {DesertLanding.FullAt} m/s and at the 22 m/s that a fall is capped at");
        Check("LANDING_EFFECTS_GROW_WITH_STRENGTH", DesertLanding.Dip(1f) > DesertLanding.Dip(0f) && DesertLanding.Dip(1f) <= 0.21f && DesertLanding.Nod(1f) > DesertLanding.Nod(0f)
            && DesertLanding.Volume(1f) > DesertLanding.Volume(0f) && DesertLanding.Volume(1f) <= 1f,
            $"dip {DesertLanding.Dip(0f) * 100f:F0} to {DesertLanding.Dip(1f) * 100f:F0} cm, nod {DesertLanding.Nod(0f):F1} to {DesertLanding.Nod(1f):F1} degrees");
        Check("LANDING_SPEED_IS_CARRIED_A_WHILE", DesertLanding.CarrySeconds(0f, 3f) >= 0.3f && DesertLanding.CarrySeconds(1f, 3f) <= 0.7f + 1e-4f && DesertLanding.CarrySeconds(0f, 20f) > DesertLanding.CarrySeconds(0f, 3f)
            && DesertLanding.CarryBrake < 118f / 4f,
            $"{DesertLanding.CarrySeconds(0f, 3f):F1} to {DesertLanding.CarrySeconds(1f, 3f):F1} s, a fast body {DesertLanding.CarrySeconds(0f, 20f):F1} s, braking at {DesertLanding.CarryBrake} m/s2 and not 118");
        Check("LANDING_ROLL_NEEDS_ARMING_AND_SPEED", DesertLanding.Rolls(true, 8f) && !DesertLanding.Rolls(false, 20f) && !DesertLanding.Rolls(true, 1f),
            "only the first landing after a leap off a bike, and only when the body is going");
        Check("LANDING_A_FAST_SOFT_FLIGHT_STILL_CARRIES", DesertLanding.Carries(9f) && DesertLanding.Carries(17f) && !DesertLanding.Carries(5.9f) && !DesertLanding.Carries(3.9f) && !DesertLanding.Felt(3.7f),
            "a glide that comes in at 9 m/s and sinks at 3.7 is not felt but its speed is carried; a sprint (5.9 m/s) and a walk (3.9) are never touched");
    }

    /// <summary>The pace and the reach of the parkour (Rules/Desert/ParkourPace.cs).</summary>
    static void Parkour()
    {
        Check("PARKOUR_HURRY_IS_FASTER_AND_OPTIONAL", ParkourPace.Seconds(0.24f, true) < 0.17f && ParkourPace.Seconds(0.24f, true) > 0.15f && ParkourPace.Seconds(0.24f, false) == 0.24f,
            $"a step up the courses takes {ParkourPace.Seconds(0.24f, false):F2} s, hurried {ParkourPace.Seconds(0.24f, true):F2} s ({0.54f / ParkourPace.Seconds(0.24f, false):F2} to {0.54f / ParkourPace.Seconds(0.24f, true):F2} m/s)");
        bool never = true, monotone = true, unchanged = true;
        float previous = 0f;
        foreach (float b in new[] { ParkourPace.Near, ParkourPace.Long, ParkourPace.Transfer })
        {
            previous = 0f;
            for (float v = 0f; v <= 45f; v += 0.5f)
            {
                float r = ParkourPace.Reach(b, v);
                never &= r >= b && r <= ParkourPace.Max + 1e-4f;
                monotone &= r >= previous - 1e-6f;
                previous = r;
            }
            unchanged &= Math.Abs(ParkourPace.Reach(b, 5.9f) - b) < 0.02f && ParkourPace.Reach(b, 0f) == b;
        }
        Check("PARKOUR_REACH_GROWS_WITH_SPEED_WITHIN_A_CAP", never && monotone && ParkourPace.Reach(ParkourPace.Near, 20f) > ParkourPace.Near + 0.5f,
            $"{ParkourPace.Near:F2} m at rest, {ParkourPace.Reach(ParkourPace.Near, 20f):F2} m at 20 m/s, never more than {ParkourPace.Max:F2} m or less than the base");
        Check("PARKOUR_A_SPRINT_KEEPS_THE_OLD_REACH", unchanged, "a walking or sprinting body (5.9 m/s) finds a grip at the distances of before, to within 2 cm");
        float carry = ParkourPace.MantleCarry(5.4f, 0.4f, 1.8f);
        float last = ParkourPace.MantleAcross(0.999f, carry);
        float exit = (1f - last) * 1.8f / 0.0004f;
        Check("VAULT_PATH_CARRIES_SPEED_INTO_LANDING", ParkourPace.MantleAcross(0f, carry) == 0f &&
            ParkourPace.MantleAcross(1f, carry) == 1f && Math.Abs(exit - 5.4f) < 0.05f,
            $"{exit:F2} m/s at the end of the vault path");
        float flat = ParkourPace.SlideSpeed(6f, 0.5f, 1f, 0f, 17.5f, 5.9f, 0.1f);
        float uphill = ParkourPace.SlideSpeed(6f, 0.5f, 1f, -0.2f, 17.5f, 5.9f, 0.1f);
        float downhill = ParkourPace.SlideSpeed(6f, 0.5f, 1f, 0.2f, 17.5f, 5.9f, 0.1f);
        float ice = ParkourPace.SlideSpeed(6f, 0.5f, 0.29f, 0f, 17.5f, 5.9f, 0.1f);
        Check("SLIDE_DRAG_AND_SLOPE_SHAPE_SPEED", uphill < flat && flat < ice && ice < downhill,
            $"{uphill:F2} uphill, {flat:F2} flat, {ice:F2} on ice, {downhill:F2} downhill");
        Check("MANTLE_POSE_TUCKS_AND_RELEASES_THE_RIGHT_HANDS",
            ParkourPace.MantleTuck(0f) == 0f && ParkourPace.MantleTuck(0.5f) == 1f && ParkourPace.MantleTuck(1f) == 0f &&
            ParkourPace.MantlePlant(0.4f, true, true) == 1f && ParkourPace.MantlePlant(0.4f, true, false) == 0f &&
            ParkourPace.MantlePlant(0.4f, false, false) == 1f && ParkourPace.MantlePlant(0.84f, false, true) == 0f,
            "one hand plants for a vault, both for a mantle, then the arms and legs release");
    }

    /// <summary>The swimmer's arms (SwimStroke): the keys of the crawl, of the breaststroke and of the sculling stay inside the reach of an arm (0.30 m of arm and 0.26 of forearm, so an elbow is never locked
    /// straight), the hand meets the water where the splash is timed, the recovery lifts the elbow and not the fist, the palm pushes the water back.</summary>
    static void Swim()
    {
        const float arm = 0.30f + 0.26f;
        const int steps = 512;
        float crawlMax = 0f, crawlMin = 9f, pullMax = 0f, pullMin = 9f, top = -9f, deepest = 9f, unit = 0f;
        int under = 0;
        float elbowTop = 0f;
        for (int i = 0; i < steps; i++)
        {
            float p = i / (float)steps;
            SwimArm crawl = SwimStroke.Crawl(p), pull = SwimStroke.Pull(p);
            crawlMax = Math.Max(crawlMax, crawl.Wrist.Length); crawlMin = Math.Min(crawlMin, crawl.Wrist.Length);
            pullMax = Math.Max(pullMax, pull.Wrist.Length); pullMin = Math.Min(pullMin, pull.Wrist.Length);
            top = Math.Max(top, crawl.Wrist.Up); deepest = Math.Min(deepest, crawl.Wrist.Up);
            if (crawl.Wrist.Up < 0f) under++;
            unit = Math.Max(unit, Math.Max(Math.Abs(crawl.Palm.Length - 1f), Math.Abs(pull.Palm.Length - 1f)));
            if (crawl.Wrist.Up > top - 1e-4f) elbowTop = crawl.Elbow.Up / crawl.Elbow.Length;
        }
        Check("SWIM_ARMS_STAY_WITHIN_REACH", crawlMax <= arm * 0.93f && pullMax <= arm * 0.95f && crawlMin >= 0.25f && pullMin >= 0.25f,
            $"the wrist is {crawlMin:F2} to {crawlMax:F2} m from the shoulder in the crawl and {pullMin:F2} to {pullMax:F2} m in the breaststroke, out of {arm:F2} m of arm");
        float meet = SwimStroke.Crawl(SwimStroke.Catch).Wrist.Up;
        Check("SWIM_THE_HAND_MEETS_THE_WATER_AT_THE_SPLASH", Math.Abs(meet) < 0.04f && SwimStroke.Crawl(0f).Wrist.Up > 0.02f && SwimStroke.Crawl(0.07f).Wrist.Up < -0.05f,
            $"the wrist is {meet * 100f:F1} cm from the water at the catch phase {SwimStroke.Catch:F3}, {SwimStroke.Crawl(0f).Wrist.Up * 100f:F0} cm above it a moment before");
        float share = under / (float)steps;
        Check("SWIM_THE_PULL_TAKES_MORE_THAN_HALF_THE_STROKE", share > 0.5f && share < 0.65f, $"the hand is under the water for {share * 100f:F0}% of the cycle");
        Check("SWIM_THE_RECOVERY_LIFTS_THE_ELBOW_NOT_THE_FIST", top >= 0.10f && top <= 0.18f && elbowTop > 0.6f && deepest > -0.36f,
            $"the wrist peaks {top * 100f:F0} cm over the water and dips {-deepest * 100f:F0} cm under it; the elbow points {elbowTop * 100f:F0}% up when it is highest");
        Check("SWIM_PALM_NORMALS_ARE_UNIT_VECTORS", unit < 2e-3f, $"the palm normal is a unit vector to {unit:E1}");
        SwimArm entry = SwimStroke.Crawl(0f), mid = SwimStroke.Crawl(0.30f), exit = SwimStroke.Crawl(0.625f);
        Check("SWIM_THE_PALM_PUSHES_THE_WATER_BACK", entry.Palm.Up < -0.6f && mid.Palm.Forward < -0.8f && exit.Palm.Out < -0.4f,
            $"palm normal: down at the entry ({entry.Palm.Up:F2}), to the back in the pull ({mid.Palm.Forward:F2}), toward the thigh at the exit ({exit.Palm.Out:F2})");
        float lowest = 9f, widest = 0f, glide = 0f;
        for (int i = 0; i < steps; i++)
        {
            SwimArm a = SwimStroke.Pull(i / (float)steps);
            widest = Math.Max(widest, a.Wrist.Out);
            lowest = Math.Min(lowest, a.Wrist.Out);
        }
        glide = SwimStroke.Pull(0f).Wrist.Length;
        Check("SWIM_BREASTSTROKE_GLIDES_THEN_SWEEPS_OUT", glide > 0.46f && SwimStroke.Pull(0f).Wrist.Out < 0.02f && widest > 0.22f && widest < 0.34f && lowest > -0.08f,
            $"the arms start out streamlined ({glide:F2} m long, {SwimStroke.Pull(0f).Wrist.Out * 100f:F0} cm from the shoulder line) and sweep {widest * 100f:F0} cm wide");
        Check("SWIM_THE_STROKE_CLOSES_ON_ITSELF", (SwimStroke.Crawl(0.9999f).Wrist - SwimStroke.Crawl(0f).Wrist).Length < 0.003f &&
            (SwimStroke.Pull(0.9999f).Wrist - SwimStroke.Pull(0f).Wrist).Length < 0.003f && (SwimStroke.Tread(0.9999f).Wrist - SwimStroke.Tread(0f).Wrist).Length < 0.003f,
            "phase 1 is phase 0, for the crawl, the breaststroke and the sculling");
        float mirror = SwimStroke.Tread(0f).Wrist.Out + SwimStroke.Tread(0.5f).Wrist.Out;
        float outMin = 9f, outMax = 0f, upMax = -9f;
        for (int i = 0; i < steps; i++)
        {
            SwimArm t = SwimStroke.Tread(i / (float)steps);
            outMin = Math.Min(outMin, t.Wrist.Out); outMax = Math.Max(outMax, t.Wrist.Out); upMax = Math.Max(upMax, t.Wrist.Up);
        }
        Check("SWIM_SCULLING_STAYS_BESIDE_THE_BODY", outMin > 0.12f && outMax < 0.42f && upMax < -0.08f && Math.Abs(mirror - 0.52f) < 0.02f,
            $"the hand sculls {outMin * 100f:F0} to {outMax * 100f:F0} cm out and at most {-upMax * 100f:F0} cm under the water, the two hands in and out together");
        bool rises = true;
        float before = -1f;
        for (float e = 0f; e <= 1.0001f; e += 0.05f)
        {
            float s = SwimStroke.Stroking(e);
            rises &= s >= before - 1e-6f;
            before = s;
        }
        Check("SWIM_EFFORT_BLENDS_SCULLING_INTO_STROKING", SwimStroke.Stroking(0f) == 0f && SwimStroke.Stroking(0.05f) == 0f && SwimStroke.Stroking(1f) == 1f && rises && SwimStroke.Rate(0f) < SwimStroke.Rate(1f),
            $"{SwimStroke.Stroking(0.3f):F2} at a light push, {SwimStroke.Rate(0f):F2} to {SwimStroke.Rate(1f):F2} strokes a second");
        int[] counted = new int[2];
        float phase = 0f;
        for (int i = 0; i < 4000; i++)
        {
            float next = phase + 0.0123f;
            for (int a = 0; a < 2; a++) if (SwimStroke.Crossed(phase % 1f, next % 1f, a, SwimStroke.Catch)) counted[a]++;
            phase = next;
        }
        float cycles = 4000 * 0.0123f;
        Check("SWIM_EACH_ARM_SPLASHES_ONCE_PER_CYCLE", Math.Abs(counted[0] - cycles) <= 1.01f && Math.Abs(counted[1] - cycles) <= 1.01f,
            $"{counted[0]} and {counted[1]} entries in {cycles:F1} cycles");
    }

    // The picture of a shared screen (Rules/View/SplitLook.cs): lighter only with two or more players and the setting on.
    static void SharedScreen()
    {
        bool alone = true;
        foreach (bool wanted in new[] { false, true })
        {
            bool light = SplitLook.Light(1, wanted);
            alone &= !light && SplitLook.Cascades(4, light) == 4 && SplitLook.FarSceneryShadows(light) && SplitLook.BodyShadows(light) == 1f
                && SplitLook.LampShadows(4, 1) == 4 && SplitLook.ShadowReach(light) == 1f;
        }
        Check("SPLIT_ONE_PLAYER_IS_NEVER_CHANGED", alone, "alone, the setting on or off, nothing is given up");
        bool full = !SplitLook.Light(2, false) && !SplitLook.Light(4, false) && SplitLook.LampShadows(4, 2) == 5 && SplitLook.LampShadows(4, 4) == 7;
        Check("SPLIT_FULL_PICTURE_KEEPS_THE_OLD_RULE", full, "with the setting off each further player still adds a lamp shadow and nothing else changes");
        bool lighter = SplitLook.Light(2, true) && SplitLook.Light(4, true) && SplitLook.Cascades(4, true) == 2 && SplitLook.Cascades(1, true) == 1
            && !SplitLook.FarSceneryShadows(true) && SplitLook.BodyShadows(true) > 0.3f && SplitLook.BodyShadows(true) < 1f
            && SplitLook.ShadowReach(true) >= 0.5f && SplitLook.ShadowReach(true) < 1f;
        Check("SPLIT_LIGHT_PICTURE_NEVER_COSTS_MORE", lighter, "two cascades at most, sun shadows reaching less far (but at least half), no shadows of the far scenery, a smaller share for the bodies");

        // the lamps that cast: players and lamps along a corridor, positions in metres
        int Pick(float[] players, float[] lamps, bool[] cast)
        {
            var d = new List<float>();
            foreach (var l in lamps) foreach (var p in players) d.Add(Math.Abs(l - p));
            SplitLook.PickLamps(d, players.Length, 11f, cast);
            int n = 0;
            foreach (var c in cast) if (c) n++;
            return n;
        }
        var on = new bool[16];
        int together = Pick(new[] { 0f, 0.8f, 1.6f, 2.4f }, new[] { 1f, 4f, 8f, 10f }, on);
        Check("SPLIT_PLAYERS_SIDE_BY_SIDE_SHARE_THEIR_LAMPS", together == SplitLook.LampsAtLeast && on[0] && on[1], $"{together} lamps cast for four players next to each other, with four lamps in reach");
        int apart = Pick(new[] { 0f, 100f, 200f, 300f }, new[] { 2f, 4f, 102f, 202f, 302f }, on);
        Check("SPLIT_PLAYERS_APART_HAVE_ONE_EACH", apart == 4 && on[0] && !on[1] && on[2] && on[3] && on[4], $"{apart} lamps for four players far from each other, the nearest of each");
        bool none = Pick(new[] { 0f, 100f }, new[] { 40f, 60f }, on) == 0 && Pick(new[] { 0f, 100f }, new float[0], on) == 0;
        Check("SPLIT_NO_LAMP_OUT_OF_REACH_CASTS", none, "lamps farther than the reach from everyone stay without a shadow");
        var rng = new Random(7);
        bool bounded = true, everyone = true;
        for (int round = 0; round < 2000; round++)
        {
            var players = new float[2 + rng.Next(3)];
            var lamps = new float[rng.Next(12)];
            for (int i = 0; i < players.Length; i++) players[i] = (float)rng.NextDouble() * 40f;
            for (int i = 0; i < lamps.Length; i++) lamps[i] = (float)rng.NextDouble() * 40f;
            int n = Pick(players, lamps, on);
            bounded &= n <= Math.Max(players.Length, SplitLook.LampsAtLeast);
            foreach (var p in players)
            {
                bool inReach = false, lit = false;
                for (int i = 0; i < lamps.Length; i++)
                    if (Math.Abs(lamps[i] - p) <= 11f) { inReach = true; if (on[i]) lit = true; }
                everyone &= !inReach || lit;
            }
        }
        Check("SPLIT_EVERY_PLAYER_NEAR_A_LAMP_HAS_A_SHADOW", bounded && everyone, "2000 rooms: never more than one lamp a player (two at the least), and nobody with a lamp in reach is left without");
    }

    // The field of view (Rules/View/ViewField.cs): the picture may not be wider than a ceiling across, whatever the shape of the screen.
    static void View()
    {
        const float wide = 3440f / 1440f, hd = 16f / 9f;      // the monitor this was found on, and the usual one
        float[] shapes = { 0.89f, 1f, 4f / 3f, 1.6f, hd, 2f, wide, 32f / 9f };
        float oldWide = ViewField.Across(75f, wide), oldHd = ViewField.Across(75f, hd);
        Check("VIEW_ACROSS_OF_KNOWN_PICTURES", Math.Abs(oldHd - 107.5f) < 0.1f && Math.Abs(oldWide - 122.8f) < 0.1f && Math.Abs(ViewField.Across(60f, 1f) - 60f) < 1e-3f,
            $"the old default of 75 degrees top to bottom is {oldHd:F1} across on 16:9 and {oldWide:F1} on 3440x1440; on a square picture the two angles are the same");
        bool roundTrip = true;
        foreach (float v in new[] { 45f, 60f, 70f, 75f, 90f }) foreach (float a in shapes) roundTrip &= Math.Abs(ViewField.FromAcross(ViewField.Across(v, a), a) - v) < 1e-3f;
        Check("VIEW_ACROSS_AND_BACK", roundTrip, "FromAcross undoes Across for five angles on eight shapes of picture");
        Check("VIEW_THE_DEFAULT_FITS_A_USUAL_MONITOR", ViewField.Standing(ViewField.DefaultVertical, hd) == ViewField.DefaultVertical && ViewField.Standing(ViewField.DefaultVertical, 1.6f) == ViewField.DefaultVertical
            && ViewField.Standing(ViewField.DefaultVertical, 0.89f) == ViewField.DefaultVertical && ViewField.Across(ViewField.DefaultVertical, hd) < ViewField.MaxAcross,
            $"{ViewField.DefaultVertical} degrees top to bottom are {ViewField.Across(ViewField.DefaultVertical, hd):F1} across on 16:9 (ceiling {ViewField.MaxAcross}): nothing is cut on 16:9, 16:10 or a window narrower than tall");
        float atWide = ViewField.Standing(ViewField.DefaultVertical, wide);
        Check("VIEW_THE_ULTRAWIDE_IS_HELD_AT_THE_CEILING", Math.Abs(ViewField.Across(atWide, wide) - ViewField.MaxAcross) < 0.05f && atWide < ViewField.DefaultVertical && atWide >= ViewField.MinVertical,
            $"on 3440x1440 the default is {atWide:F1} top to bottom and {ViewField.Across(atWide, wide):F1} across, not {ViewField.Across(ViewField.DefaultVertical, wide):F1}");
        bool held = true, grows = true;
        foreach (float a in shapes)
        {
            float before = 0f;
            for (float v = ViewField.MinVertical; v <= ViewField.MaxVertical + 1e-3f; v += 0.5f)
            {
                float s = ViewField.Standing(v, a);
                held &= s <= v + 1e-4f && (ViewField.Across(s, a) <= ViewField.MaxAcross + 0.01f || s <= ViewField.MinVertical + 1e-3f);
                grows &= s >= before - 1e-4f;
                before = s;
            }
        }
        Check("VIEW_NO_CHOICE_GOES_OVER_THE_CEILING", held, $"every angle of the setting on eight shapes of picture is at most {ViewField.MaxAcross} across (or at the {ViewField.MinVertical} degrees that the ceiling never cuts below)");
        Check("VIEW_A_LARGER_CHOICE_NEVER_SHOWS_LESS", grows && ViewField.Standing(45f, hd) < ViewField.Standing(60f, hd) && ViewField.Standing(60f, hd) < ViewField.Standing(70f, hd),
            "the setting only ever opens the view, up to the ceiling");
        bool allTravel = true;
        foreach (float a in shapes)
        {
            float end = ViewField.SliderMax(a);
            for (float v = ViewField.MinVertical; v <= end + 1e-3f; v += 0.5f) allTravel &= Math.Abs(ViewField.Standing(v, a) - Math.Min(v, end)) < 1e-3f;
            allTravel &= ViewField.Standing(ViewField.MaxVertical, a) == end && end >= ViewField.MinVertical && end <= ViewField.MaxVertical;
        }
        Check("VIEW_THE_SLIDER_ENDS_WHERE_THE_PICTURE_STOPS_OPENING", allTravel && ViewField.SliderMax(hd) == ViewField.MaxVertical && ViewField.SliderMax(wide) < ViewField.DefaultVertical,
            $"up to its end every setting is shown as chosen, on eight shapes of picture: the end is {ViewField.SliderMax(hd):F0} on 16:9 and {ViewField.SliderMax(wide):F1} on 3440x1440, where the rest of the old slider changed nothing");
        float narrow = ViewField.Standing(ViewField.DefaultVertical, 4.8f);
        Check("VIEW_A_VERY_WIDE_WINDOW_KEEPS_A_USABLE_HEIGHT", narrow == ViewField.MinVertical && ViewField.Across(narrow, 4.8f) > ViewField.MaxAcross,
            $"a window 4.8 times wider than tall (the bottom third of a 3440x1440 screen shared by three) is {narrow:F0} degrees top to bottom and {ViewField.Across(narrow, 4.8f):F0} across, not a slit");
        Check("VIEW_MOVING_OPENS_THE_VIEW_BUT_HAS_ITS_OWN_CEILING", Math.Abs(ViewField.Moving(70f, 7f, hd) - 77f) < 1e-3f && ViewField.Moving(70f, 0f, hd) == 70f && Math.Abs(ViewField.Moving(70f, -5f, hd) - 65f) < 1e-3f
            && ViewField.Across(ViewField.Moving(atWide, 7f, wide), wide) > ViewField.MaxAcross && ViewField.Across(ViewField.Moving(atWide, 7f, wide), wide) <= ViewField.MaxAcrossMoving + 0.01f,
            $"a sprint (7 degrees) is {ViewField.Across(ViewField.Moving(70f, 7f, hd), hd):F1} across on 16:9 and {ViewField.Across(ViewField.Moving(atWide, 7f, wide), wide):F1} on 3440x1440; nothing opens by 0 and a kick that closes closes");
        bool movingHeld = true;
        foreach (float a in shapes) for (float open = 0f; open <= 40f; open += 1f) movingHeld &= ViewField.Across(ViewField.Moving(ViewField.Standing(ViewField.DefaultVertical, a), open, a), a) <= ViewField.MaxAcrossMoving + 0.01f
            || ViewField.Moving(ViewField.Standing(ViewField.DefaultVertical, a), open, a) <= ViewField.MinVertical + 1e-3f;
        Check("VIEW_NOTHING_OPENS_THE_VIEW_PAST_ITS_CEILING", movingHeld, $"from 0 to 40 degrees of opening on eight shapes of picture the view stays under {ViewField.MaxAcrossMoving} across");
        float ride = ViewField.Across(ViewField.Moving(atWide, ViewField.RideOpening, wide), wide);
        Check("VIEW_THE_BIKE_AT_TOP_SPEED_IS_NOT_A_FISHEYE", ride <= ViewField.MaxAcrossMoving + 0.01f && ViewField.RideOpening < 17f && ViewField.Across(75f + 17f, wide) > 130f,
            $"on 3440x1440 the bike at top speed was {ViewField.Across(75f + 17f, wide):F0} across (75 + 17 degrees) and is {ride:F0} now");
        bool aimNeverOpens = true, aimZooms = true;
        foreach (float a in shapes) foreach (float w in new[] { 48f, 56f, 62f, 64f }) for (float chosen = ViewField.MinVertical; chosen <= ViewField.MaxVertical; chosen += 5f)
        {
            float s = ViewField.Standing(chosen, a), aimed = ViewField.Aimed(w, chosen, s);
            aimNeverOpens &= aimed <= s + 1e-3f;
            if (w < s - 0.1f) aimZooms &= aimed < s;
        }
        Check("VIEW_AIMING_NEVER_OPENS_THE_VIEW", aimNeverOpens && aimZooms, "for four weapon angles, nine choices and eight shapes of picture, the aimed view is never wider than the standing one, and narrower when the weapon is");
        float s70 = ViewField.Standing(70f, wide), aimedWide = ViewField.Aimed(62f, 70f, s70);
        double zoomWide = Math.Tan(s70 * 0.5 * Math.PI / 180) / Math.Tan(aimedWide * 0.5 * Math.PI / 180), zoomHd = Math.Tan(70f * 0.5 * Math.PI / 180) / Math.Tan(62f * 0.5 * Math.PI / 180);
        Check("VIEW_AIMING_KEEPS_ITS_ZOOM_WHEN_THE_CEILING_CUT_THE_VIEW", ViewField.Aimed(62f, 70f, 70f) == 62f && Math.Abs(zoomWide - zoomHd) < 1e-3,
            $"a weapon of 62 degrees zooms {zoomHd:F3} times from the standing view on 16:9 and {zoomWide:F3} on 3440x1440 ({aimedWide:F1} degrees top to bottom there)");
        Check("VIEW_A_PICTURE_OF_NO_KNOWN_SHAPE_IS_LEFT_ALONE", ViewField.Held(70f, 0f, 105f) == 70f && ViewField.Held(70f, float.NaN, 105f) == 70f && ViewField.Held(70f, float.PositiveInfinity, 105f) == 70f
            && ViewField.Held(70f, -2f, 105f) == 70f, "an aspect of zero, below zero, infinite or not a number gives back the angle it was given");
    }

    static void Grapple()
    {
        foreach (int fps in new[] { 30, 60, 144 })
        {
            float dt = 1f / fps, distance = 26f, speed = 0f, peak = 0f;
            for (int i = 0; i < fps * 4 && distance > GrappleReel.StopDistance + 0.06f; i++)
            {
                speed = GrappleReel.Advance(speed, distance, dt);
                distance -= speed * dt;
                peak = Math.Max(peak, speed);
            }
            Check("GRAPPLE_REEL", peak >= 19.9f && peak <= 20f && speed <= 5f &&
                  Math.Abs(distance - GrappleReel.StopDistance) < 0.2f,
                  $"{fps} fps: peak {peak:F2} m/s, arrival {speed:F2} m/s and {distance:F2} m from the anchor");
        }
    }
}
