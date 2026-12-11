using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using PryingEyes;
using PryingEyes.Deserto;
using PryingEyes.Proc;

/// <summary>Checks of the desert's pure code (ground, sites, clock) and of the building and stack generators, with no Unity: tools/desertlab.
/// Usage: dotnet run --project tools/desertlab [-- --quick] [--report FILE]. --report writes every check as JSON (the studio's `test desert` reads it).</summary>
static class Program
{
    static bool ok = true;
    // Every check, kept for --report in the shape of the other labs: code, subject (the group that ran it), passed, observed, expected.
    static readonly List<object> findings = new List<object>();
    static string subject = "desert";
    static void Check(string code, bool passed, string observed, string expected = "")
    {
        ok &= passed;
        findings.Add(new { code, subject, passed, observed, expected });
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {code}: {observed}");
    }

    static int Main(string[] args)
    {
        int map = Array.IndexOf(args, "--map");
        if (map >= 0) return Map(args, map);
        int mini = Array.IndexOf(args, "--minimap");
        if (mini >= 0) return Minimap(args, mini);
        int card = Array.IndexOf(args, "--island-card");
        if (card >= 0 && card + 1 < args.Length) return CardPicture(args[card + 1]);
        int probe = Array.IndexOf(args, "--probe");
        if (probe >= 0) return Probe(args, probe);
        bool quick = Array.IndexOf(args, "--quick") >= 0;
        if (Array.IndexOf(args, "--ashlar") >= 0) { subject = "ashlar"; Masonry(); Console.WriteLine(ok ? "ALL PASS" : "FAILED"); return ok ? 0 : 1; }
        if (Array.IndexOf(args, "--towers") >= 0) { subject = "towers"; Towers(); Console.WriteLine(ok ? "ALL PASS" : "FAILED"); return ok ? 0 : 1; }
        if (Array.IndexOf(args, "--theatres") >= 0) { subject = "theatres"; Theatres(); Console.WriteLine(ok ? "ALL PASS" : "FAILED"); return ok ? 0 : 1; }
        if (Array.IndexOf(args, "--lift") >= 0) { subject = "island"; IslandLiftSlideChecks(4, 20f); Console.WriteLine(ok ? "ALL PASS" : "FAILED"); return ok ? 0 : 1; }
        int report = Array.IndexOf(args, "--report");
        if (report >= 0 && report + 1 >= args.Length) { Console.Error.WriteLine("--report needs a file name"); return 2; }
        subject = "noise"; Noise();
        subject = "clock"; Clock();
        subject = "ground"; Ground();
        subject = "lakes"; Lakes();
        subject = "biomes"; Biomes();
        subject = "terrain"; Terrain();
        subject = "buildings"; Buildings(quick ? 120 : 600);
        subject = "stacks"; Stacks(quick ? 40 : 200);
        subject = "world"; World(quick ? 9 : 20);
        subject = "map"; MapPaint();
        subject = "regions"; Regions();
        subject = "buttes"; Buttes();
        subject = "scatter"; Scatter(quick ? 14 : 30);
        subject = "yards"; Yards(quick ? 10 : 20);
        subject = "hub"; Hub();
        subject = "ashlar"; Masonry();
        subject = "towers"; Towers();
        subject = "theatres"; Theatres();
        subject = "weather"; Weather();
        subject = "grading"; Grading();
        subject = "traversal"; Grapple();
        subject = "compass"; Compass();
        subject = "flight"; Flight();
        subject = "leap"; Leap();
        subject = "landing"; Landing();
        subject = "parkour"; Parkour();
        subject = "swim"; Swim();
        subject = "view"; View(); SharedScreen();
        subject = "island"; Island(quick ? 2 : 4, quick ? 30f : 15f);
        subject = "sky"; SkyIslands(quick ? 3 : 8);
        Console.WriteLine(ok ? "ALL PASS" : "FAILED");
        if (report >= 0)
            File.WriteAllText(args[report + 1], JsonSerializer.Serialize(new { schemaVersion = 1, operation = "desert.rules", ok, findings }, new JsonSerializerOptions { WriteIndented = true }));
        return ok ? 0 : 1;
    }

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
                && SplitLook.LampShadows(4, 1) == 4;
        }
        Check("SPLIT_ONE_PLAYER_IS_NEVER_CHANGED", alone, "alone, the setting on or off, nothing is given up");
        bool full = !SplitLook.Light(2, false) && !SplitLook.Light(4, false) && SplitLook.LampShadows(4, 2) == 5 && SplitLook.LampShadows(4, 4) == 7;
        Check("SPLIT_FULL_PICTURE_KEEPS_THE_OLD_RULE", full, "with the setting off each further player still adds a lamp shadow and nothing else changes");
        bool lighter = SplitLook.Light(2, true) && SplitLook.Light(4, true) && SplitLook.Cascades(4, true) == 2 && SplitLook.Cascades(1, true) == 1
            && !SplitLook.FarSceneryShadows(true) && SplitLook.BodyShadows(true) > 0.3f && SplitLook.BodyShadows(true) < 1f;
        Check("SPLIT_LIGHT_PICTURE_NEVER_COSTS_MORE", lighter, "two cascades at most, no shadows of the far scenery, a smaller share for the bodies");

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

    /// <summary>The flying island (Rules/Desert/DesertIsland.cs and DesertIslandGen.cs): the speed for the men, what a man costs, where the ropes are tied and the men stand, that it flies
    /// clear of everything along the whole path, the rope to climb, what it carries and the shape of the rock. 'seeds' worlds are walked along the path every 'step' metres.</summary>
    static void Island(int seeds, float step)
    {
        // ---- the men and the speed
        bool rises = true;
        for (int m = 1; m <= DesertIsland.MaxMen; m++) rises &= DesertIsland.TargetSpeed(m) > DesertIsland.TargetSpeed(m - 1);
        float s0 = 0f, v0 = 0f;
        for (int i = 0; i < 1200; i++) DesertIsland.Advance(ref s0, ref v0, 0, false, 0.05f);
        Check("ISLAND_HANGS_STILL_WITHOUT_MEN", DesertIsland.TargetSpeed(0) == 0f && DesertIsland.TargetSpeed(-3) == 0f && s0 == 0f && v0 == 0f,
            $"nobody pulls: after a minute it has gone {s0:F1} m at {v0:F1} m/s");
        Check("ISLAND_SPEED_GROWS_WITH_MEN", rises && DesertIsland.TargetSpeed(1) == 0.5f && DesertIsland.TargetSpeed(DesertIsland.MaxMen) < 5.9f
            && DesertIsland.TargetSpeed(DesertIsland.MaxMen + 7) == DesertIsland.TargetSpeed(DesertIsland.MaxMen),
            $"1 man {DesertIsland.TargetSpeed(1):F1} m/s, 4 men {DesertIsland.TargetSpeed(4):F1}, 8 men {DesertIsland.TargetSpeed(8):F1}, {DesertIsland.MaxMen} men {DesertIsland.TargetSpeed(DesertIsland.MaxMen):F1} (a sprint is 5.9)");
        float sa = 0f, va = 0f, tUp = 0f, worstJerk = 0f, prev = 0f;
        for (int i = 0; i < 4000 && va < DesertIsland.TargetSpeed(12); i++) { DesertIsland.Advance(ref sa, ref va, 12, false, 0.05f); tUp += 0.05f; worstJerk = Math.Max(worstJerk, Math.Abs(va - prev) / 0.05f); prev = va; }
        float reached = va, tDown = 0f; sa = 0f;
        for (int i = 0; i < 4000 && va > 0f; i++) { DesertIsland.Advance(ref sa, ref va, 12, true, 0.05f); tDown += 0.05f; worstJerk = Math.Max(worstJerk, Math.Abs(va - prev) / 0.05f); prev = va; }
        Check("ISLAND_STARTS_AND_STOPS_GENTLY", Math.Abs(reached - DesertIsland.TargetSpeed(12)) < 1e-3f && worstJerk <= DesertIsland.Acceleration * 1.5f + 1e-3f && tUp > 10f && tUp < 40f && tDown < tUp && tDown > 5f,
            $"twelve men take {tUp:F0} s to bring it to {reached:F1} m/s, 'stop' brings it down in {tDown:F0} s, never more than {worstJerk:F2} m/s2");
        float sEnd = 0f, vEnd = 0f;
        for (int i = 0; i < 12000; i++) DesertIsland.Advance(ref sEnd, ref vEnd, 12, false, 0.5f);
        Check("ISLAND_STOPS_AT_THE_END_OF_THE_DESERT", sEnd == DesertIsland.MaxPath && vEnd == 0f && DesertIsland.MaxPath + 1.4f + DesertIsland.JettyLength + DesertIsland.Ahead(DesertIsland.MaxMen - 1) < DesertWorld.WorldRadius,
            $"after {12000 * 0.5f / 3600f:F1} hours with twelve men it has gone {sEnd:F0} m and hangs still; the men's last place is {DesertIsland.MaxPath + 34f + DesertIsland.Ahead(DesertIsland.MaxMen - 1):F0} m from the start of a desert {DesertWorld.WorldRadius:F0} m deep");

        // ---- what a man costs
        bool dearer = true, allThree = true; int rareFrom = -1; long points = 0, wood = 0, iron = 0, rare = 0; var kinds = new HashSet<int>();
        DesertIsland.HireCost last = default;
        for (int c = 0; c < DesertIsland.MaxMen; c++)
        {
            var cost = DesertIsland.Cost(c);
            dearer &= c == 0 || (cost.points > last.points && cost.wood >= last.wood && cost.iron >= last.iron && cost.rare >= last.rare);
            allThree &= cost.points > 0 && cost.wood > 0 && cost.iron > 0;
            if (cost.rare > 0) { if (rareFrom < 0) rareFrom = c; kinds.Add(cost.rareKind); }
            points += cost.points; wood += cost.wood; iron += cost.iron; rare += cost.rare; last = cost;
        }
        Check("ISLAND_EVERY_MAN_COSTS_POINTS_AND_MATERIALS", dearer && allThree && rareFrom == 5 && kinds.Count == 3 && DesertIsland.Cost(-4).points == DesertIsland.Cost(0).points,
            $"the first man {DesertIsland.Cost(0).points} points, {DesertIsland.Cost(0).wood} wood, {DesertIsland.Cost(0).iron} iron; the twelfth {DesertIsland.Cost(11).points} points, {DesertIsland.Cost(11).wood} wood, {DesertIsland.Cost(11).iron} iron and {DesertIsland.Cost(11).rare} of a rare resource; from the {rareFrom + 1}th a rare one is asked; all twelve: {points} points, {wood} wood, {iron} iron, {rare} rare");

        // ---- where the ropes are tied
        bool apart = true, onEdge = true, onSides = true; float minGap = float.MaxValue;
        for (int a = 0; a < DesertIsland.MaxMen; a++)
        {
            float ax = DesertIsland.AnchorX(a);
            onEdge &= ax >= DesertIsland.PlateauX0 + DesertIsland.CornerRadius && ax <= DesertIsland.PlateauX1 - DesertIsland.CornerRadius && DesertIsland.OverPlate(ax, DesertIsland.AnchorZ, -1f);
            onSides &= (a % 2 == 0) == (ax < DesertIsland.RopeX) && Math.Abs(ax - DesertIsland.RopeX) >= DesertIsland.AnchorGap - 1e-4f;
            for (int b2 = a + 1; b2 < DesertIsland.MaxMen; b2++) { float g = Math.Abs(ax - DesertIsland.AnchorX(b2)); minGap = Math.Min(minGap, g); apart &= g > 1f; }
        }
        Check("ISLAND_ROPES_ARE_TIED_APART_AND_CLEAR_OF_THE_CLIMBING_ROPE", apart && onEdge && onSides && minGap >= DesertIsland.AnchorSpacing - 1e-4f,
            $"twelve cleats on the straight south edge from x {DesertIsland.AnchorX(DesertIsland.MaxMen - 2):F1} to {DesertIsland.AnchorX(DesertIsland.MaxMen - 1):F1}, at least {minGap:F1} m apart, the climbing rope between them with {DesertIsland.AnchorGap:F0} m clear each side");

        // ---- the worlds along the path: the men and the clearance
        long samples = 0, crossedPlain = 0, crossedShifted = 0; float minSep = float.MaxValue, minClear = float.MaxValue, minClearS = 0f, minClearSeed = 0f, maxShift = 0f;
        var near = new List<Site>();
        var sw = Stopwatch.StartNew();
        int[] worldSeeds = { 1000, 12345, 20261118, 777 };
        for (int w = 0; w < seeds; w++)
        {
            int seed = worldSeeds[w];
            DesertWorld.Reset(seed);
            var xs = new float[DesertIsland.MaxMen]; var zs = new float[DesertIsland.MaxMen];
            var spurs = DesertIslandGen.Build(seed);
            for (float s = 0f; s <= DesertIsland.MaxPath; s += step)
            {
                // the points of the spurs of rock, which hang under the bowl
                for (int q = 0; q < spurs.tipY.Length; q++)
                {
                    DesertIsland.ToWorld(spurs.tipX[q], spurs.tipZ[q], s, out float wx, out float wz);
                    float top = DesertWorld.Height(wx, wz);
                    DesertWorld.SitesNear(wx, wz, 0f, near);
                    for (int i = 0; i < near.Count; i++) top = Math.Max(top, near[i].padY + (near[i].IsTower ? near[i].Height : 12f) + 5f);
                    float clear = DesertIsland.FloorY + spurs.tipY[q] - top;
                    if (clear < minClear) { minClear = clear; minClearS = s; minClearSeed = seed; }
                }
                for (int k = 0; k < DesertIsland.MaxMen; k++)
                {
                    DesertIsland.ManAt(k, s, out xs[k], out zs[k], true);
                    samples++;
                    DesertWorld.SitesNear(xs[k], zs[k], 0f, near); if (near.Count > 0) crossedShifted++;
                    DesertWorld.SitesNear(DesertIsland.AnchorX(k) + DesertIsland.OffsetX, zs[k], 0f, near); if (near.Count > 0) crossedPlain++;
                    maxShift = Math.Max(maxShift, Math.Abs(xs[k] - (DesertIsland.AnchorX(k) + DesertIsland.OffsetX)));
                }
                for (int a = 0; a < DesertIsland.MaxMen; a++)
                    for (int b2 = a + 1; b2 < DesertIsland.MaxMen; b2++)
                        minSep = Math.Min(minSep, (float)Math.Sqrt((xs[a] - xs[b2]) * (xs[a] - xs[b2]) + (zs[a] - zs[b2]) * (zs[a] - zs[b2])));
                // the island over this part of the path: the lowest point of the rock over the highest thing under it
                for (float lx = DesertIsland.PlateauX0; lx <= DesertIsland.PlateauX1; lx += 12f)
                    for (float lz = DesertIsland.PlateauZ0; lz <= DesertIsland.PlateauZ1; lz += 12f)
                    {
                        if (!DesertIsland.OverPlate(lx, lz)) continue;
                        DesertIsland.ToWorld(lx, lz, s, out float wx, out float wz);
                        float top = DesertWorld.Height(wx, wz);
                        DesertWorld.SitesNear(wx, wz, 0f, near);
                        for (int q = 0; q < near.Count; q++) top = Math.Max(top, near[q].padY + (near[q].IsTower ? near[q].Height : 12f) + 5f);
                        float clear = DesertIsland.FloorY + DesertIslandGen.UndersideY(lx, lz, seed) - top;
                        if (clear < minClear) { minClear = clear; minClearS = s; minClearSeed = seed; }
                    }
            }
        }
        Check("ISLAND_MEN_KEEP_APART", minSep >= 7.9f, $"{samples / DesertIsland.MaxMen} places along {seeds} paths: the nearest two men are never closer than {minSep:F1} m");
        Check("ISLAND_MEN_WALK_ROUND_THE_PLACES", crossedShifted * 200L <= samples && crossedShifted < crossedPlain,
            $"of {samples} steps of men along {seeds} paths {crossedPlain} would stand inside a building on a straight line; moved aside, {crossedShifted} ({crossedShifted * 100.0 / samples:F2}%), at most {maxShift:F0} m to the side");
        Check("ISLAND_FLIES_OVER_EVERYTHING", minClear >= DesertIsland.MinClearance,
            $"over {seeds} paths of {DesertIsland.MaxPath / 1000f:F0} km the rock never comes nearer than {minClear:F0} m to the sand, a butte or the top of a tower (worst at {minClearS:F0} m from the start of world {minClearSeed:F0}); the tip hangs {DesertIsland.FloorY - DesertIsland.Thickness:F0} m over the zero of the world, the tallest tower is 76 m [{sw.Elapsed.TotalSeconds:F1} s]");

        // ---- the climbing rope
        float shortest = float.MaxValue, longest = 0f; bool reaches = true;
        DesertWorld.Reset(1000);
        for (float s = 0f; s <= DesertIsland.MaxPath; s += 61f)
        {
            DesertIsland.ToWorld(DesertIsland.RopeX, DesertIsland.RopeZ, s, out float rx, out float rz);
            float g = DesertIsland.RopeGround(rx, rz), len = DesertIsland.RopeLength(g);
            reaches &= DesertIsland.RopeBottom(g) >= g && DesertIsland.RopeBottom(g) - g < 0.5f && len > DesertIsland.RopeTopHeight && DesertIsland.DeckAlong(g) > 0f && Math.Abs(DesertIsland.DeckAlong(g) - (len - DesertIsland.RopeTopHeight + DesertIsland.DeckY)) < 1e-3f;
            shortest = Math.Min(shortest, len); longest = Math.Max(longest, len);
        }
        Check("ISLAND_ROPE_ALWAYS_REACHES_THE_GROUND", reaches && longest < 260f && shortest > 100f,
            $"hanging from its davit the rope is between {shortest:F0} and {longest:F0} m long all along the path and its end is always within half a metre of the sand or the water; at most {longest / GrappleReel.TopSpeed:F0} s up or down it at the full speed of the winch");
        // ridden as the grapple's cable: pulls hard, never past its top speed, brakes into the end without running past it, holds still, turns round through standstill
        float longestRide = 0f, fastest = 0f, arrival = 0f, pulled = 0f; bool arrives = true;
        foreach (int fps in new[] { 30, 60, 240 })
        {
            float dt = 1f / fps, left = longest, v = 0f, t = 0f;
            while (left > DesertIsland.LineEnd && t < 60f)
            {
                v = DesertIsland.LineSpeed(v, 1, left, dt);
                left -= v * dt; t += dt;
                fastest = Math.Max(fastest, v);
                if (pulled == 0f && v >= GrappleReel.TopSpeed - 0.1f) pulled = t;
            }
            arrives &= left <= DesertIsland.LineEnd && left > -DesertIsland.LineEnd;
            arrival = Math.Max(arrival, v); longestRide = Math.Max(longestRide, t);
        }
        float held = GrappleReel.TopSpeed, heldT = 0f;
        while (held != 0f && heldT < 3f) { held = DesertIsland.LineSpeed(held, 0, 0f, 0.01f); heldT += 0.01f; }
        float turned = GrappleReel.TopSpeed, turnT = 0f, biggest = 0f;
        while (turned > -GrappleReel.TopSpeed + 0.1f && turnT < 5f) { float was = turned; turned = DesertIsland.LineSpeed(turned, -1, 100f, 0.01f); biggest = Math.Max(biggest, Math.Abs(turned - was)); turnT += 0.01f; }
        Check("ISLAND_LINE_PULLS_LIKE_THE_GRAPPLE", arrives && fastest <= GrappleReel.TopSpeed + 1e-3f && pulled > 0f && pulled < 0.7f && arrival < 3f && longestRide < longest / GrappleReel.TopSpeed + 1.5f
            && held == 0f && heldT < 0.4f && turnT < 1.4f && biggest <= GrappleReel.Brake * 0.01f + 1e-3f && DesertIsland.LineSpeed(5f, 1, 10f, 0f) == 5f,
            $"full speed ({fastest:F0} m/s) in {pulled:F2} s, {longest:F0} m in {longestRide:F1} s arriving at {arrival:F1} m/s without running past the end (30, 60 and 240 frames a second), still in {heldT:F2} s, round the other way in {turnT:F2} s");
        float sx0, sz0, sx1, sz1;
        DesertIsland.RopeSway(1f, 3.1f, 0f, out sx0, out sz0); DesertIsland.RopeSway(0f, 3.1f, 4f, out sx1, out sz1);
        DesertIsland.RopeSway(1f, 3.1f, 4.4f, out float fx, out float fz);
        Check("ISLAND_ROPE_SWAYS_FROM_THE_FOOT_AND_TRAILS", sx1 == 0f && sz1 == 0f && Math.Abs(sx0) < 1.2f && Math.Abs(sz0) < 1.2f && fz - sz0 > 0.5f && Math.Abs(fz) < 3f,
            $"the pulley never moves, the foot sways by less than {Math.Max(Math.Abs(sx0), Math.Abs(sz0)):F2} m and trails {fz - sz0:F2} m behind at 4.4 m/s");

        // ---- what the island holds
        Check("ISLAND_CARRIES_THE_PLATEAU_AND_THE_JETTY",
            DesertIsland.OverPlate(DesertIsland.PlateauCentreX, DesertIsland.PlateauCentreZ) && DesertIsland.OverPlate(DesertIsland.JettyX, DesertIsland.JettyEndZ + 0.5f)
            && !DesertIsland.OverPlate(DesertIsland.JettyX, DesertIsland.JettyEndZ - 3f) && !DesertIsland.OverPlate(DesertIsland.PlateauX0 + 1f, DesertIsland.PlateauZ0 + 1f)
            && !DesertIsland.OverPlate(DesertIsland.JettyX + DesertIsland.JettyHalfWidth + 2f, DesertIsland.PlateauZ0 - 3f)
            && DesertIsland.Carries(23f, 1.7f, 30f) && !DesertIsland.Carries(23f, 100f, 30f) && !DesertIsland.Carries(23f, -40f, 30f) && !DesertIsland.Carries(300f, 1f, 30f)
            && DesertIsland.Sanctuary(23f, 5f, 30f) && DesertIsland.Sanctuary(DesertIsland.PlateauX1 + 8f, 5f, 30f) && !DesertIsland.Sanctuary(DesertIsland.PlateauX1 + 30f, 5f, 30f),
            "the plateau, the jetty and 60 m of air over them are carried; the corner that the rock cuts, the sky beside the jetty and everything 40 m under are not");
        Check("ISLAND_SPAWN_IS_ON_THE_CHURCHYARD", DesertIsland.OverPlate(DesertIsland.SpawnX, DesertIsland.SpawnZ, -10f) && DesertIsland.SpawnX >= HubPlan.StairX0 && DesertIsland.SpawnX <= HubPlan.StairX1 + 1f
            && DesertIsland.RopeX >= HubPlan.StairX0 && DesertIsland.RopeX <= HubPlan.StairX1 && DesertIsland.LandingZ > DesertIsland.JettyEndZ && DesertIsland.RopeZ < DesertIsland.JettyEndZ,
            $"born at ({DesertIsland.SpawnX:F0}, {DesertIsland.SpawnZ:F1}) on the churchyard, the jetty and the rope on the axis of the gate (x {DesertIsland.RopeX:F0}), the rope {DesertIsland.JettyEndZ - DesertIsland.RopeZ:F1} m past the end of the jetty");

        // ---- the yard: the hangar, the runway, the edge
        IslandYardChecks();
        IslandLiftSlideChecks(seeds, Math.Max(step * 4f, 40f));

        // ---- the rock
        var body = DesertIslandGen.Build(1000);
        var again = DesertIslandGen.Build(1000);
        var other = DesertIslandGen.Build(12345);
        bool same = body.VertexCount == again.VertexCount, differs = false, inside = true, below = true;
        for (int i = 0; same && i < body.VertexCount; i++) same &= body.x[i] == again.x[i] && body.y[i] == again.y[i] && body.z[i] == again.z[i];
        for (int i = 0; i < body.VertexCount; i++)
        {
            differs |= body.y[i] != other.y[i];
            inside &= DesertIsland.OverPlate(body.x[i], body.z[i], 0.02f);
            below &= body.y[i] <= DesertIsland.DeckY + 1e-4f;
        }
        string closed = BodyProblem(body, out double volume, out int openEdges, out int tooMany);
        Check("ISLAND_BODY_IS_A_CLOSED_SOLID", closed == null && volume > 100000.0, closed ?? $"{body.VertexCount} vertices, {body.TriangleCount} triangles, every edge shared by two faces turned the right way, {volume / 1000.0:F0} thousand cubic metres of rock");
        Check("ISLAND_BODY_FOLLOWS_THE_OUTLINE_AND_THE_TIP", inside && below && Math.Abs(body.LowestY - (DesertIsland.DeckY - DesertIsland.Thickness)) < 1e-3f,
            $"no vertex outside the plateau or over the deck; the lowest point is {body.LowestY:F1} m (deck {DesertIsland.DeckY:F2}, thickness {DesertIsland.Thickness:F0})");
        Check("ISLAND_BODY_COMES_FROM_THE_SEED", same && differs, "the same world builds the same rock, another world another");
        // the alpha of the vertices is the amount of paving (the shader draws slabs where it is high and the face looks up): the middle of the deck is all paving, the rim is turf and bare earth, the rock none
        int around = DesertIslandGen.Around, deckRings = DesertIslandGen.DeckRings, deckEnd = 1 + deckRings * around;
        bool pavedInside = body.a[0] == 1f, bareRock = true; double rim = 0.0;
        for (int i = 1; i < deckEnd; i++)
        {
            int ring = (i - 1) / around;
            if (ring <= 1) pavedInside &= body.a[i] == 1f;
            if (ring == deckRings - 1) rim += body.a[i];
        }
        for (int i = deckEnd; i < body.VertexCount; i++) bareRock &= body.a[i] == 0f;
        rim /= around;
        Check("ISLAND_DECK_IS_PAVED_INSIDE_AND_THE_ROCK_IS_BARE", pavedInside && bareRock && rim < 0.5,
            $"the middle of the deck and its two inner rings are all paving, the outer ring is {rim * 100.0:F0}% paving (turf and bare earth at the edge), the lip, the underside and the tip none");
        IslandUndersideChecks(body);
        IslandSceneryChecks();
    }

    /// <summary>What makes the island look like a place and not a model (Rules/Desert/DesertIslandScenery.cs): old paving only round the cathedral and at the ways out, trodden ways and the runway, bare
    /// rock at the edge, the graveyard and the stones where nothing must pass, the torn rim, the rocks that float beside it and the sand that pours off it.</summary>
    static void IslandSceneryChecks()
    {
        int[] seeds = { 1000, 12345, 20261118, 777 };
        var paved = new (float x, float z, string what)[] { (DesertIsland.SpawnX, DesertIsland.SpawnZ, "the churchyard"), (11.5f, -27f, "the bell"), (24.5f, -27f, "the lever"),
            (DesertIsland.JettyX, -32f, "the mouth of the jetty"), (58f, 10f, "the floor of the hangar"), (79f, DesertLift.DockZ, "the head of the lift"), (79f, DesertSlide.MountZ + 2f, "the head of the slide") };
        var bare = new List<string>(); var untrodden = new List<string>(); int rim = 0, rimRock = 0; double pavedShare = 0;
        foreach (int seed in seeds)
        {
            foreach (var p in paved) { var g = DesertIslandScenery.At(p.x, p.z, seed); if (g.paving < 0.8f) bare.Add($"{p.what} is {g.paving:F2} paved in world {seed}"); }
            foreach (var w in DesertIslandScenery.Ways)
            {
                float mx = (w.ax + w.bx) * 0.5f, mz = (w.az + w.bz) * 0.5f; var g = DesertIslandScenery.At(mx, mz, seed);
                if (g.paving + g.trod < 0.65f) untrodden.Add($"the way at ({mx:F0},{mz:F0}) is only {g.paving + g.trod:F2} in world {seed}");
            }
            foreach (float z in new[] { -4f, 20f, 45f, 70f, 88f }) { var g = DesertIslandScenery.At(DesertIslandYard.RunwayX, z, seed); if (g.paving + g.trod < 0.75f) untrodden.Add($"the runway at z {z:F0} is only {g.trod:F2} in world {seed}"); }
            for (int i = 0; i < 360; i++)
            {
                float theta = i * (float)Math.PI / 180f, edge = DesertIslandGen.EdgeRadius(theta) - 0.6f;
                float x = DesertIsland.PlateauCentreX + (float)Math.Cos(theta) * edge, z = DesertIsland.PlateauCentreZ + (float)Math.Sin(theta) * edge;
                if (DesertIslandScenery.PavedDistance(x, z) < 3f || DesertIslandScenery.TrodDistance(x, z) < 3f) continue;
                rim++; if (DesertIslandScenery.At(x, z, seed).rock > 0.6f) rimRock++;
            }
            int cells = 0, flags = 0;
            for (float x = DesertIsland.PlateauX0 + 1f; x < DesertIsland.PlateauX1; x += 2f)
                for (float z = DesertIsland.PlateauZ0 + 1f; z < DesertIsland.PlateauZ1; z += 2f)
                    if (DesertIsland.OverPlate(x, z)) { cells++; if (DesertIslandScenery.At(x, z, seed).paving > 0.5f) flags++; }
            pavedShare = Math.Max(pavedShare, flags / (double)cells);
        }
        Check("ISLAND_GROUND_IS_PAVED_ROUND_THE_CHURCH_AND_AT_THE_WAYS_OUT", bare.Count == 0 && pavedShare < 0.45,
            bare.Count > 0 ? string.Join("; ", bare.Take(4)) : $"old flagstones at the {paved.Length} places where one walks from the island, and on at most {pavedShare * 100.0:F0}% of the plateau (the rest is earth, rock and ways)");
        Check("ISLAND_GROUND_IS_TRODDEN_ON_THE_WAYS_AND_THE_RUNWAY", untrodden.Count == 0, untrodden.Count > 0 ? string.Join("; ", untrodden.Take(4)) : $"{DesertIslandScenery.Ways.Length} stretches of way and the runway are hard earth (or paving) all along");
        Check("ISLAND_GROUND_IS_BARE_ROCK_AT_THE_EDGE", rim > 400 && rimRock >= rim * 0.9, $"at 0.6 m inside the edge, away from paving and ways, {rimRock} of {rim} places show the bare rock");
        var map = DesertIslandScenery.Map(1000);
        var at = DesertIslandScenery.At(DesertIslandScenery.MapX0 + 0.5f / DesertIslandScenery.TexelsPerMetre, DesertIslandScenery.MapZ0 + 0.5f / DesertIslandScenery.TexelsPerMetre, 1000);
        Check("ISLAND_GROUND_MAP_COVERS_THE_PLATEAU", map.Length == DesertIslandScenery.MapWidth * DesertIslandScenery.MapHeight * 4 && map[0] == (byte)(at.paving * 255f + 0.5f) && map[2] == (byte)(at.rock * 255f + 0.5f)
            && DesertIslandScenery.MapX0 < DesertIsland.PlateauX0 && DesertIslandScenery.MapX1 > DesertIsland.PlateauX1 && DesertIslandScenery.MapZ0 < DesertIsland.PlateauZ0 && DesertIslandScenery.MapZ1 > DesertIsland.PlateauZ1,
            $"{DesertIslandScenery.MapWidth} x {DesertIslandScenery.MapHeight} texels, {DesertIslandScenery.TexelsPerMetre:F0} to the metre, from the seed of the world");

        // what lies on it
        var wrong = new List<string>(); int tufts = 0, graves = 0, trees = 0, rimStones = 0; float innerMost = 0f;
        foreach (int seed in seeds)
        {
            var pieces = DesertIslandScenery.Scatter(seed);
            tufts = pieces.Count(p => p.kind == DesertIslandScenery.Kind.Tuft);
            graves = pieces.Count(p => p.kind == DesertIslandScenery.Kind.Headstone || p.kind == DesertIslandScenery.Kind.Cross || p.kind == DesertIslandScenery.Kind.BrokenColumn || p.kind == DesertIslandScenery.Kind.Sarcophagus);
            trees = pieces.Count(p => p.kind == DesertIslandScenery.Kind.DeadTree);
            rimStones = 0;
            foreach (var p in pieces)
            {
                float r = DesertIslandScenery.Reach(p.kind) * p.scale, depth = DesertIslandYard.EdgeDepth(p.x, p.z);
                if (depth < -0.2f) wrong.Add($"a {p.kind} stands {-depth:F1} m off the island");
                if (!DesertIslandScenery.Solid(p.kind)) continue;
                bool rimRockPiece = (p.kind == DesertIslandScenery.Kind.Boulder || p.kind == DesertIslandScenery.Kind.BoulderRed) && depth < 0.8f;
                if (rimRockPiece)
                {
                    rimStones++; innerMost = Math.Max(innerMost, depth + r);
                    if (DesertIslandScenery.RimTaken(p.x, p.z, r)) wrong.Add($"a rim boulder at ({p.x:F0},{p.z:F0}) where the ropes, the lift, the slide or the planes pass");
                    if (DesertIslandScenery.KeepClear(p.x, p.z, r * 0.4f)) wrong.Add($"a rim boulder at ({p.x:F0},{p.z:F0}) on something that must stay clear");
                }
                else if (DesertIslandScenery.KeepClear(p.x, p.z, r)) wrong.Add($"a {p.kind} at ({p.x:F0},{p.z:F0}) on something that must stay clear");
            }
        }
        var again = DesertIslandScenery.Scatter(1000); var same = DesertIslandScenery.Scatter(1000); var other = DesertIslandScenery.Scatter(12345);
        bool seeded = again.Count == same.Count && again.Zip(same, (a, b) => a.x == b.x && a.z == b.z && a.kind == b.kind).All(v => v) && (again.Count != other.Count || again[40].x != other[40].x);
        Check("ISLAND_SCENERY_KEEPS_EVERY_WAY_CLEAR", wrong.Count == 0 && innerMost <= DesertIslandYard.EdgeMargin && seeded,
            wrong.Count > 0 ? string.Join("; ", wrong.Take(5)) : $"nothing solid on the cathedral, the forecourt, the quay, the hangar, the runway, the lift, the slide, the ways or the place of birth, in 4 worlds; the rim boulders come at most {innerMost:F2} m in from the edge (the bikes stop at {DesertIslandYard.EdgeMargin:F1})");
        Check("ISLAND_IS_NOT_EMPTY", tufts >= 500 && graves >= 20 && trees >= 8 && rimStones >= 25,
            $"{tufts} dry tufts, {graves} graves west of the church, {trees} dead trees, {rimStones} boulders over the rim");

        // the torn rim
        var work = DesertIslandGen.Rim(1000);
        var faults = new List<string>();
        foreach (var (b, name, outMax, topMin) in new[] { (work.slabs, "slabs", DesertIslandGen.SlabOut, -DesertIslandGen.SlabRise), (work.ledges, "ledges", DesertIslandGen.LedgeOut, DesertIslandGen.LedgeTop),
            (work.bulges, "bulges", DesertIslandGen.BulgeOut, DesertIslandGen.BulgeTop) })
        {
            string closed = BodyProblem(b, out _, out _, out _);
            if (closed != null) faults.Add(name + ": " + closed);
            float far = float.MinValue, high = float.MinValue;
            for (int i = 0; i < b.VertexCount; i++)
            {
                far = Math.Max(far, DesertIsland.RoundedBox(b.x[i], b.z[i])); high = Math.Max(high, b.y[i]);
                if (DesertIslandScenery.RimTaken(b.x[i], b.z[i], 0f)) { faults.Add($"{name}: rock at ({b.x[i]:F0},{b.z[i]:F0}) where the ropes, the lift or the planes pass"); break; }
            }
            if (far > outMax + 0.02f) faults.Add($"{name}: {far:F1} m past the edge");
            if (high > DesertIsland.DeckY - topMin + 0.001f) faults.Add($"{name}: up to {high:F2} m, over {DesertIsland.DeckY - topMin:F2}");
        }
        // what of a slab stands over the deck is at its edge only: further in it is sunk under it, or it would be a plate lying on the ground
        int raised = 0;
        for (int i = 0; i < work.slabs.VertexCount; i++)
            if (work.slabs.y[i] > DesertIsland.DeckY + 0.001f && DesertIsland.RoundedBox(work.slabs.x[i], work.slabs.z[i]) < -0.55f) raised++;
        if (raised > 0) faults.Add($"slabs: {raised} points over the deck more than half a metre inside the edge");
        Check("ISLAND_RIM_IS_TORN", faults.Count == 0 && work.slabs.TriangleCount > 80 * 200 && work.ledges.TriangleCount > 40 * 90 && work.bulges.TriangleCount > 18 * 150,
            faults.Count > 0 ? string.Join("; ", faults.Take(4)) : $"{work.slabs.TriangleCount} triangles of slabs at the lip, {work.ledges.TriangleCount} of ledges (at most {DesertIslandGen.LedgeOut:F1} m out, under the deck) and {work.bulges.TriangleCount} of rock lower down, every one closed, none where the ropes, the lift, the slide or the planes pass");

        // from the deck only what is nearly level with it shows past the edge: round the free sides, at one degree after another, there must be rock like that often
        var broken = new bool[720];
        for (int i = 0; i < work.slabs.VertexCount; i++)
        {
            if (work.slabs.y[i] < DesertIsland.DeckY - 0.2f || DesertIsland.RoundedBox(work.slabs.x[i], work.slabs.z[i]) < 0.15f) continue;
            double dx = work.slabs.x[i] - DesertIsland.PlateauCentreX, dz = work.slabs.z[i] - DesertIsland.PlateauCentreZ;
            int bin = (int)Math.Round(Math.Atan2(dz, dx) / (Math.PI * 2) * broken.Length), spread = (int)Math.Ceiling(0.5 / Math.Sqrt(dx * dx + dz * dz) / (Math.PI * 2) * broken.Length);
            for (int k = -spread; k <= spread; k++) broken[((bin + k) % broken.Length + broken.Length) % broken.Length] = true;
        }
        int freeSides = 0, torn = 0;
        for (int i = 0; i < broken.Length; i++)
        {
            float theta = i * 2f * (float)Math.PI / broken.Length, edge = DesertIslandGen.EdgeRadius(theta);
            float x = DesertIsland.PlateauCentreX + (float)Math.Cos(theta) * edge, z = DesertIsland.PlateauCentreZ + (float)Math.Sin(theta) * edge;
            if (DesertIslandScenery.RimTaken(x, z, 2.5f) || DesertIslandScenery.InAFall(x, z, 2f, 1000)) continue;
            freeSides++; if (broken[i]) torn++;
        }
        Check("ISLAND_EDGE_IS_BROKEN_AT_THE_LEVEL_OF_THE_DECK", freeSides > 250 && torn > freeSides * 0.5,
            $"round the free sides of the edge, rock nearly level with the deck juts past it at {torn} of {freeSides} half degrees");

        // where the ropes, the lift, the slide and the planes pass, the paving is only chipped: a few centimetres past the edge, under the deck, never as far as the platform of the lift
        var chips = work.chips;
        var poor = new List<string>();
        string shut = BodyProblem(chips, out _, out _, out _);
        if (shut != null) poor.Add(shut);
        for (int i = 0; i < chips.VertexCount && poor.Count < 4; i++)
        {
            float cx = chips.x[i], cz = chips.z[i];
            if (DesertIsland.RoundedBox(cx, cz) > DesertIslandGen.ChipOut + 0.005f || chips.y[i] > DesertIsland.DeckY - 0.005f || cx > DesertLift.PlatformX0 - 0.02f)
                poor.Add($"a chip at ({cx:F2},{chips.y[i]:F2},{cz:F2}) is too far out or too high");
            else if (cx > DesertIsland.PlateauX1 - 1f && Math.Abs(cz - DesertSlide.MountZ) < DesertSlide.Width * 0.5f + DesertSlide.Thickness + 0.3f) poor.Add($"a chip at z {cz:F1} in the way of the slide");
            else if (cz < DesertIsland.PlateauZ0 + 1f && (Math.Abs(cx - DesertIsland.JettyX) < DesertIsland.JettyHalfWidth + 0.2f || Enumerable.Range(0, DesertIsland.MaxMen).Any(k => Math.Abs(cx - DesertIsland.AnchorX(k)) < 0.3f)))
                poor.Add($"a chip at x {cx:F1} where a rope or the jetty leaves");
        }
        // along the straight east side, where one stands to call the lift: half a metre after half a metre, something goes past the edge, and not by the same amount
        var jut = new List<float>();
        for (float from = DesertIsland.PlateauZ0 + DesertIsland.CornerRadius; from < DesertIsland.PlateauZ1 - DesertIsland.CornerRadius; from += 0.5f)
        {
            if (Math.Abs(from + 0.25f - DesertSlide.MountZ) < 4.5f) continue;
            float most = 0f;
            for (int i = 0; i < chips.VertexCount; i++)
                if (chips.x[i] > DesertIsland.PlateauX1 - 1f && chips.z[i] >= from && chips.z[i] < from + 0.5f) most = Math.Max(most, chips.x[i] - DesertIsland.PlateauX1);
            jut.Add(most);
        }
        int jutting = jut.Count(v => v >= 0.06f), uneven = jut.Zip(jut.Skip(1), (a, b) => Math.Abs(a - b)).Count(d => d >= 0.025f);
        Check("ISLAND_PAVED_EDGE_IS_CHIPPED", poor.Count == 0 && jutting > jut.Count * 0.6 && uneven > jut.Count * 0.3,
            poor.Count > 0 ? string.Join("; ", poor.Take(4))
                : $"{chips.TriangleCount} triangles of broken paving, closed, under the deck and at most {DesertIslandGen.ChipOut:F2} m out; along the east side something juts at {jutting} of {jut.Count} half metres, unevenly at {uneven}");

        // what floats and what pours off
        var loose = DesertIslandScenery.Floating(1000);
        var badRocks = loose.Where(f => !(DesertIsland.RoundedBox(f.x, f.z) > f.scale && f.y < DesertIsland.DeckY - 3f && !DesertIslandScenery.RimTaken(f.x, f.z, 0f))).ToList();
        var falls = DesertIslandScenery.Falls(1000);
        var badFalls = falls.Where(f => !(Math.Abs(DesertIsland.RoundedBox(f.x, f.z)) < 0.5f && !DesertIslandScenery.RimTaken(f.x, f.z, f.width) && f.length > 30f)).ToList();
        Check("ISLAND_ROCKS_FLOAT_AND_SAND_POURS_BESIDE_IT", loose.Count >= 24 && badRocks.Count == 0 && falls.Count >= 4 && badFalls.Count == 0,
            badRocks.Count + badFalls.Count > 0
                ? string.Join("; ", badRocks.Take(3).Select(f => $"a loose rock at ({f.x:F1},{f.y:F1},{f.z:F1}) scale {f.scale:F2}").Concat(badFalls.Take(3).Select(f => $"a fall at ({f.x:F1},{f.z:F1}) is {DesertIsland.RoundedBox(f.x, f.z):F2} m from the edge")))
                : $"{loose.Count} loose rocks off the lip and under the deck, {falls.Count} streams of sand from the edge, none where the ropes, the lift, the slide or the planes pass");

        var struck = new List<string>();
        foreach (int seed in seeds)
        {
            var rimwork = DesertIslandGen.Rim(seed);
            foreach (var f in DesertIslandScenery.Falls(seed))
                for (float down = 0.5f; down < f.length; down += 0.5f)
                {
                    float out_ = DesertIslandScenery.FallOut(down), x = f.x + f.outX * out_, z = f.z + f.outZ * out_, y = DesertIsland.DeckY - down;
                    bool hit = false;
                    foreach (var b in new[] { rimwork.slabs, rimwork.ledges, rimwork.bulges })
                        for (int i = 0; i < b.VertexCount && !hit; i++) hit = Math.Abs(b.y[i] - y) < 0.6f && (b.x[i] - x) * (b.x[i] - x) + (b.z[i] - z) * (b.z[i] - z) < f.width * f.width * 0.16f;
                    if (hit) { struck.Add($"world {seed}: the sand from ({f.x:F0},{f.z:F0}) strikes the rim {down:F0} m down"); break; }
                }
        }
        Check("ISLAND_SAND_POURS_CLEAR_OF_THE_RIM", struck.Count == 0, struck.Count > 0 ? string.Join("; ", struck.Take(4)) : "every stream of sand falls clear of the ledges and of the rock under the rim");

        var shards = new List<string>(); int shardTris = 0; float widest = 0f;
        for (int k = 0; k < DesertIslandGen.ShardShapes; k++)
        {
            var b = DesertIslandGen.Shard(1000, k);
            string closed = BodyProblem(b, out double volume, out _, out _);
            if (closed != null || volume < 4.0) shards.Add($"shape {k}: {closed ?? $"only {volume:F1} cubic metres"}");
            for (int i = 0; i < b.VertexCount; i++) widest = Math.Max(widest, (float)Math.Sqrt(b.x[i] * b.x[i] + b.z[i] * b.z[i]));
            shardTris += b.TriangleCount;
        }
        Check("ISLAND_LOOSE_ROCKS_ARE_CLOSED_LUMPS", shards.Count == 0 && widest <= DesertIslandGen.ShardReach * 1.2f,
            shards.Count > 0 ? string.Join("; ", shards) : $"{DesertIslandGen.ShardShapes} shapes, {shardTris / DesertIslandGen.ShardShapes} triangles each, every one closed and no wider than {widest:F1} m from its middle at scale 1");
    }

    /// <summary>What makes the island look like a rock from the sand: ledges in the underside, spurs hung under it, roots under its edge and lanterns on chains.</summary>
    static void IslandUndersideChecks(DesertIslandGen.Body body)
    {
        double shelves = 0, faces = 0, whole = 0;
        for (int t = body.underFirst * 3; t < body.cragFirst * 3; t += 3)
        {
            int a = body.tris[t], b = body.tris[t + 1], c = body.tris[t + 2];
            double ux = body.x[b] - body.x[a], uy = body.y[b] - body.y[a], uz = body.z[b] - body.z[a], vx = body.x[c] - body.x[a], vy = body.y[c] - body.y[a], vz = body.z[c] - body.z[a];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx, len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-9) continue;
            double area = len * 0.5, flat = Math.Abs(ny) / len;
            whole += area;
            if (flat > 0.94) shelves += area;          // within 20 degrees of the horizontal
            if (flat < 0.6) faces += area;             // steeper than 53 degrees
        }
        Check("ISLAND_UNDERSIDE_IS_CUT_INTO_LEDGES", whole > 1000 && shelves > whole * 0.12 && faces > whole * 0.12,
            $"of {whole:F0} m2 of the underside {shelves * 100.0 / whole:F0}% are shelves (within 20 degrees of the horizontal) and {faces * 100.0 / whole:F0}% steep faces (over 53 degrees)");

        float highTip = float.MinValue, lowTip = float.MaxValue;
        for (int i = 0; i < body.tipY.Length; i++) { highTip = Math.Max(highTip, body.tipY[i]); lowTip = Math.Min(lowTip, body.tipY[i]); }
        Check("ISLAND_UNDERSIDE_IS_HUNG_WITH_SPURS", body.tipY.Length >= (DesertIslandGen.BigCrags + DesertIslandGen.SmallCrags) * 3 / 4 && lowTip >= DesertIsland.DeckY - DesertIslandGen.CragDeepest - 1e-3f,
            $"{body.tipY.Length} spurs of rock (the {DesertIslandGen.BigCrags} big ones first), their points from {-highTip:F0} to {-lowTip:F0} m under the deck; none reaches the tip of the island ({DesertIsland.Thickness:F0} m)");

        var roots = DesertIslandGen.Roots(1000);
        int points = 0; float longest = 0f; string wrong = "";
        foreach (var r in roots)
        {
            for (int k = 1; k < r.x.Length; k++)
            {
                points++;
                float surface = DesertIsland.DeckY - DesertIslandGen.SurfaceDepth(r.x[k], r.z[k], 1000);
                if (r.y[k] > surface + 0.1f) wrong = $"a root point is {r.y[k] - surface:F2} m inside the rock";
                if (r.y[k] < DesertIsland.DeckY - DesertIsland.Thickness + 1f || r.y[k] >= r.y[k - 1]) wrong = "a root goes up, or under the tip";
                if (!DesertIsland.OverPlate(r.x[k], r.z[k], 0.45f) || r.z[k] < DesertIsland.PlateauZ0 + 1.2f) wrong = "a root leaves the island, or hangs where the ropes of the men go out";
            }
            longest = Math.Max(longest, r.y[0] - r.y[r.y.Length - 1]);
        }
        Check("ISLAND_ROOTS_HANG_IN_THE_AIR_UNDER_THE_EDGE", roots.Count >= DesertIslandGen.RootCount * 3 / 4 && wrong.Length == 0 && longest > 8f && DesertIslandGen.Roots(1000)[0].x[1] == roots[0].x[1],
            wrong.Length > 0 ? wrong : $"{roots.Count} roots ({points} points below the surface of the rock), the longest {longest:F1} m, the same for the same world");

        var lanterns = DesertIslandGen.Lanterns(1000);
        bool hang = lanterns.Count == 7; string lampWhy = ""; float lowest = float.MaxValue, shortest = float.MaxValue;
        foreach (var l in lanterns)
        {
            float surface = DesertIsland.DeckY - DesertIslandGen.SurfaceDepth(l.x, l.z, 1000), bottom = l.y - l.chain - DesertIslandGen.LanternHeight;
            lowest = Math.Min(lowest, bottom); shortest = Math.Min(shortest, l.chain);
            if (Math.Abs(l.y - surface) > 1.5f) { hang = false; lampWhy += $" a chain starts {l.y - surface:F1} m off the rock;"; }
            if (bottom < DesertIsland.DeckY - DesertIsland.Thickness + 1.9f || !DesertIsland.OverPlate(l.x, l.z, -3f)) { hang = false; lampWhy += " a lantern hangs under the tip or off the island;"; }
            for (int i = 0; i < body.VertexCount; i++)
                if (body.y[i] < l.y - 1.5f && body.y[i] > bottom - 0.3f && (body.x[i] - l.x) * (body.x[i] - l.x) + (body.z[i] - l.z) * (body.z[i] - l.z) < 0.8f)
                { hang = false; lampWhy += $" rock goes through the chain or the lantern at ({l.x:F0},{l.z:F0});"; break; }
        }
        Check("ISLAND_LANTERNS_HANG_CLEAR_UNDER_THE_ROCK", hang && shortest >= 2f,
            lampWhy.Length > 0 ? lampWhy : $"{lanterns.Count} lanterns on chains of {shortest:F0} m and more, the lowest {-lowest:F0} m under the deck, nothing through them");
    }

    /// <summary>The vehicles of the island (<see cref="DesertIslandYard"/>): a bay for every bike inside the hangar and the hangar clear of the cathedral and the runway, the runway long enough for the
    /// planes of every seat and wide enough for their wings, and a bike that is ridden at the edge in any direction stops before it, and is not slowed anywhere else.</summary>
    static void IslandYardChecks()
    {
        // the hangar
        bool inside = true, spaced = true, clear = true; string why = "";
        for (int rows = 1; rows <= DesertIslandYard.MaxRows; rows++)
        {
            DesertIslandYard.HangarRect(rows, out float x0, out float z0, out float x1, out float z1);
            foreach (var (cx, cz) in new[] { (x0, z0), (x0, z1), (x1, z0), (x1, z1) })
                if (!DesertIsland.OverPlate(cx, cz, -3f)) { inside = false; why += $" corner ({cx:F1},{cz:F1}) of {rows} rows is not on the plateau;"; }
            if (x0 < 47f + 2f) { clear = false; why += $" {rows} rows reach x {x0:F1}, too near the wall of the cathedral;"; }
            if (x1 + 1f > DesertIslandYard.RunwayX - 3.2f) { clear = false; why += $" {rows} rows reach x {x1:F1}, into the wing of a plane;"; }
            if (z1 > DesertIslandYard.FirstPlaneZ - 3f) { clear = false; why += $" {rows} rows reach z {z1:F1}, by the first plane;"; }
            for (int r = 0; r < rows; r++)
            {
                DesertIslandYard.ShelterRect(r, out float sx0, out float sz0, out float sx1, out float sz1);
                for (int b = 0; b < DesertIslandYard.Bays; b++)
                {
                    DesertIslandYard.Bay(r, b, out float bx, out float bz);
                    if (bx < sx0 || bx > sx1 || bz < sz0 || bz > sz1) { inside = false; why += $" bay {r}/{b} is outside its shelter;"; }
                    if (b > 0) { DesertIslandYard.Bay(r, b - 1, out float px, out float pz); if (Math.Abs(bx - px - DesertIslandYard.BayPitch) > 1e-4f || Math.Abs(bz - pz) > 1e-4f) spaced = false; }
                    if (r > 0) { DesertIslandYard.Bay(r - 1, b, out float px, out float pz); if (Math.Abs(bz - pz - DesertIslandYard.RowPitch) > 1e-4f || Math.Abs(bx - px) > 1e-4f) spaced = false; }
                }
            }
        }
        Check("ISLAND_HANGAR_HAS_A_BAY_FOR_EVERY_BIKE_AND_IS_CLEAR", inside && spaced && clear && Math.Abs(Math.Abs(DesertIslandYard.BayHeading) - (float)Math.PI) < 1e-6f,
            why.Length > 0 ? why : $"{DesertIslandYard.Bays} bays {DesertIslandYard.BayPitch:F2} m apart in each of up to {DesertIslandYard.MaxRows} rows {DesertIslandYard.RowPitch:F0} m apart, on the plateau, 2 m from the wall of the cathedral and clear of the planes, facing south");
        // side by side, never one behind another: the way out of a bay (south, where its nose looks) is open for the whole lane up to the row in front, and there is room to walk between two bikes
        float between = DesertIslandYard.BayPitch - DesertIslandYard.BikeWidth, lane = DesertIslandYard.RowPitch - DesertIslandYard.BikeLength;
        bool noseClear = true; string noseWhy = "";
        for (int r = 0; r < DesertIslandYard.MaxRows; r++)
            for (int b = 0; b < DesertIslandYard.Bays; b++)
            {
                DesertIslandYard.Bay(r, b, out float bx, out float bz);
                for (int r2 = 0; r2 < DesertIslandYard.MaxRows; r2++)
                    for (int b2 = 0; b2 < DesertIslandYard.Bays; b2++)
                    {
                        DesertIslandYard.Bay(r2, b2, out float ox, out float oz);
                        if ((r2 != r || b2 != b) && Math.Abs(ox - bx) < DesertIslandYard.BikeWidth && oz < bz && bz - oz < DesertIslandYard.BikeLength + 4.5f)
                        { noseClear = false; noseWhy = $" bay {r2}/{b2} stands {bz - oz:F1} m in front of bay {r}/{b};"; }
                    }
            }
        Check("ISLAND_HANGAR_BIKES_STAND_SIDE_BY_SIDE_NEVER_ONE_IN_FRONT_OF_ANOTHER", noseClear && between >= 1f && lane >= 4.5f,
            noseWhy.Length > 0 ? noseWhy : $"{between:F2} m of free space between two bikes side by side, {lane:F2} m of open lane in front of every row");

        // the runway
        double roll = DesertIslandYard.TakeoffRoll(DesertFlight.TakeoffSpeed);
        bool runway = true; string runwayWhy = "";
        float shortest = float.MaxValue;
        for (int row = 0; row < DesertIslandYard.MaxRows; row++)
        {
            DesertIslandYard.PlaneSpot(row, out float px, out float pz);
            float room = DesertIslandYard.RunwayLengthFrom(pz);
            shortest = Math.Min(shortest, room);
            if (room < roll + 15f) { runway = false; runwayWhy += $" plane {row} has {room:F0} m to roll;"; }
            foreach (float wing in new[] { -3.2f, 3.2f })
                if (!DesertIsland.OverPlate(px + wing, pz, -0.5f)) { runway = false; runwayWhy += $" a wing of plane {row} is over the edge;"; }
        }
        for (float z = DesertIslandYard.RunwayNorthZ; z >= DesertIslandYard.PlateauEdgeSouth(DesertIslandYard.RunwayX) + DesertIslandYard.RunwayPaintStop; z -= 2f)
            if (!DesertIsland.OverPlate(DesertIslandYard.RunwayX - DesertIslandYard.RunwayHalfWidth, z, -0.3f) || !DesertIsland.OverPlate(DesertIslandYard.RunwayX + DesertIslandYard.RunwayHalfWidth, z, -0.3f))
            { runway = false; runwayWhy += $" the runway leaves the plateau at z {z:F0};"; break; }
        Check("ISLAND_RUNWAY_IS_LONG_ENOUGH_FOR_EVERY_PLANE", runway && roll > 10f && roll < 45f,
            runwayWhy.Length > 0 ? runwayWhy : $"a plane rolls {roll:F0} m to reach {DesertFlight.TakeoffSpeed:F0} m/s; the nearest to the edge has {shortest:F0} m of runway in front of it, the strip is {2 * DesertIslandYard.RunwayHalfWidth:F0} m wide and on the plateau all along");

        // the edge: a bike ridden from any point in any direction stops before the margin, at any speed up to the boost of the fastest bike; and it is not slowed when nothing is near
        int beyond = 0; int rides = 0; double slowedFar = 0.0; int stopped = 0;
        for (float sx = DesertIsland.PlateauX0 + 4f; sx <= DesertIsland.PlateauX1 - 4f; sx += 9f)
            for (float sz = DesertIsland.PlateauZ0 + 4f; sz <= DesertIsland.PlateauZ1 - 4f; sz += 9f)
            {
                if (!DesertIsland.OverPlate(sx, sz, -DesertIslandYard.EdgeMargin - 0.5f)) continue;
                for (int a = 0; a < 24; a++)
                {
                    float ang = a * (float)Math.PI / 12f, dx = (float)Math.Sin(ang), dz = (float)Math.Cos(ang);
                    // it starts at the speed that it may legally have there (a bike is never at 31 m/s ten metres from the edge: the limit holds it back from 70 m away)
                    float v = DesertIslandYard.EdgeSpeedLimit(sx, sz, dx, dz, 31f);
                    float x = sx, z = sz, vx = dx * v, vz = dz * v;
                    float far = DesertIslandYard.RoomAhead(sx, sz, dx, dz, 120f);
                    for (int step = 0; step < 60 * 12; step++)
                    {
                        DesertIslandYard.LimitAtEdge(x, z, ref vx, ref vz, 31f, 1f / 60f, null);
                        x += vx / 60f; z += vz / 60f;
                        if (far > 120f - 1f && step < 30 && Math.Abs(Math.Sqrt(vx * vx + vz * vz) - v) > 1e-3) slowedFar = Math.Max(slowedFar, Math.Abs(Math.Sqrt(vx * vx + vz * vz) - v));
                        if (Math.Sqrt(vx * vx + vz * vz) < 0.2) { stopped++; break; }
                    }
                    rides++;
                    if (DesertIsland.RoundedBox(x, z, -(DesertIslandYard.EdgeMargin - 0.3f)) > 0f) beyond++;
                }
            }
        Check("ISLAND_BIKE_STOPS_BEFORE_THE_EDGE", rides > 500 && beyond == 0 && slowedFar < 1e-3 && stopped > rides / 3,
            $"{rides} rides at 31 m/s from every part of the plateau in 24 directions: {beyond} of them went nearer to the edge than {DesertIslandYard.EdgeMargin - 0.3f:F1} m (the margin is {DesertIslandYard.EdgeMargin:F1}), {stopped} ran into the edge and stopped, none was slowed where the edge is 120 m away");

        // a dock that is open lets a bike through (the platform of the lift), and a bike going away from the edge is not touched
        float ex = DesertIsland.PlateauX1 - 2f, ez = 30f;
        float vxo = 12f, vzo = 0f;
        DesertIslandYard.LimitAtEdge(ex, ez, ref vxo, ref vzo, 23f, 1f / 60f, null);
        float vxd = 12f, vzd = 0f;
        DesertIslandYard.LimitAtEdge(ex, ez, ref vxd, ref vzd, 23f, 1f / 60f, (px, pz) => pz > 20f && pz < 40f && px < DesertIsland.PlateauX1 + 12f);
        float vxa = -12f, vza = 0f;
        DesertIslandYard.LimitAtEdge(ex, ez, ref vxa, ref vza, 23f, 1f / 60f, null);
        Check("ISLAND_EDGE_HAS_OPEN_DOCKS_AND_LETS_A_BIKE_BACK_AWAY", vxo < 12f && Math.Abs(vxd - 12f) < 1e-4f && Math.Abs(vxa + 12f) < 1e-4f,
            $"at the edge a bike going out is slowed to {vxo:F1} m/s, in front of an open dock it keeps {vxd:F1}, and one going back in keeps {Math.Abs(vxa):F1}");
        // a bike that is already inside the margin (put there by a respawn, or by a turn) is stopped if it goes on out and free if it goes in: it is never stuck
        float sxo = 10f, szo = 0f, sxi = -10f, szi = 0f, px0 = DesertIsland.PlateauX1 - 0.5f;
        for (int i = 0; i < 90; i++) { DesertIslandYard.LimitAtEdge(px0, 30f, ref sxo, ref szo, 23f, 1f / 60f, null); DesertIslandYard.LimitAtEdge(px0, 30f, ref sxi, ref szi, 23f, 1f / 60f, null); }
        Check("ISLAND_BIKE_INSIDE_THE_MARGIN_IS_STOPPED_GOING_OUT_AND_FREE_GOING_IN", sxo < 0.2f && Math.Abs(sxi + 10f) < 1e-4f && DesertIslandYard.EdgeDepth(px0, 30f) < DesertIslandYard.EdgeMargin,
            $"half a metre from the edge a bike going out is down to {sxo:F1} m/s after a second and a half, and one going in still has {Math.Abs(sxi):F1} m/s");
        // the way off the edge: ridden forward from the pace of a manoeuvre on (14 km/h, the speed of the leap off a bike) the edge does not brake it, turbo or no turbo; slower, standing or in reverse it does
        Check("ISLAND_BIKE_GOES_OFF_THE_EDGE_FROM_THE_PACE_OF_A_MANOEUVRE",
            DesertIslandYard.GoesOffEdge(DesertIslandYard.EdgeCrawl) && DesertIslandYard.GoesOffEdge(31f)
            && !DesertIslandYard.GoesOffEdge(DesertIslandYard.EdgeCrawl - 0.1f) && !DesertIslandYard.GoesOffEdge(0f) && !DesertIslandYard.GoesOffEdge(-20f)
            && DesertIslandYard.EdgeCrawl == BikeJump.MinSpeed,
            $"from {DesertIslandYard.EdgeCrawl:F0} m/s ({DesertIslandYard.EdgeCrawl * 3.6f:F0} km/h) forward; slower, standing or reversing at 20 m/s the edge stops the bike");
        // riding for the lift keeps the old braking: along its lane the bike is headed for the dock; beside the lane, going away or cutting across it, it is not
        float dz0 = DesertLift.DockZ;
        Check("ISLAND_BIKE_HEADED_FOR_THE_LIFT_IS_TOLD_FROM_ONE_RIDING_OFF",
            DesertLift.HeadsForDock(66f, dz0, 14f, 0f, dz0) && DesertLift.HeadsForDock(DesertLift.ApronX0 + 0.5f, dz0 + 1f, 5f, 0f, dz0) && DesertLift.HeadsForDock(66f, dz0 - 3f, 14f, 2.7f, dz0)
            && !DesertLift.HeadsForDock(66f, dz0 - 4f, 14f, 0f, dz0) && !DesertLift.HeadsForDock(66f, dz0, -14f, 0f, dz0) && !DesertLift.HeadsForDock(66f, dz0, 3f, 14f, dz0)
            && !DesertLift.HeadsForDock(DesertLift.PlatformX0 + 1f, dz0, 14f, 0f, dz0),
            "on the lane, on the apron and aimed at the deck from 3 m to one side: headed for it; 4 m beside the lane, going west, cutting across, or already past the start of the deck (its own rule): not");
        // the hint of the rim: only for a bike that goes at least 3 m/s towards an edge that is within the distance, not for one that stands, one that goes away from it or one in the middle of the plateau
        float hx = DesertIsland.PlateauX1 - 12f, hz = 30f;
        Check("ISLAND_RIM_HINT_IS_FOR_A_BIKE_GOING_AT_THE_EDGE", DesertIslandYard.RimAhead(hx, hz, 12f, 0f, 45f) && !DesertIslandYard.RimAhead(hx, hz, 1f, 0f, 45f) && !DesertIslandYard.RimAhead(hx, hz, -12f, 0f, 45f) && !DesertIslandYard.RimAhead(DesertIsland.PlateauCentreX, DesertIsland.PlateauCentreZ, 0f, 12f, 8f),
            "12 m from the east edge going east: the hint; slowly, going back, or at a point far from the edge for the short distance: none");
    }

    static readonly List<Site> sitesNearby = new List<Site>();
    /// <summary>Is there a lake or a building within 'r' metres of the point? (what the lift refuses to be over.)</summary>
    static bool WaterOrBuilding(float x, float z, float r)
    {
        if (DesertWorld.LakeAt(x, z, out _, out _)) return true;
        DesertWorld.SitesNear(x, z, r, sitesNearby);
        return sitesNearby.Count > 0;
    }

    /// <summary>The top of what is built within a few metres of a point (a very low number where nothing is): the pad of the site and the height of its tower, or 12 m for a ruin, with a margin of 5 m.</summary>
    static float BuildingTop(float x, float z)
    {
        DesertWorld.SitesNear(x, z, 6f, sitesNearby);
        float top = -1e9f;
        for (int q = 0; q < sitesNearby.Count; q++) top = Math.Max(top, sitesNearby[q].padY + (sitesNearby[q].IsTower ? sitesNearby[q].Height : 12f) + 5f);
        return top;
    }

    static bool Lake(float x, float z) => DesertWorld.LakeAt(x, z, out _, out _);

    /// <summary>The lift and the slide of the island (<see cref="DesertLift"/>, <see cref="DesertSlide"/>): where they are, how the platform moves, and above all that they work on the real ground of the desert
    /// along the whole path of the island (the shape of the chute and the landing of the platform are made from the sand under them), not only on the ground of a test.</summary>
    static void IslandLiftSlideChecks(int seeds, float step)
    {
        // ---- the dock and the mount
        float edgeS = DesertIsland.PlateauZ0 + DesertIsland.CornerRadius, edgeN = DesertIsland.PlateauZ1 - DesertIsland.CornerRadius;
        var body = DesertIslandGen.Build(1000);
        float rockEast = float.MinValue;
        for (int i = 0; i < body.VertexCount; i++) rockEast = Math.Max(rockEast, body.x[i]);
        bool dockOk = DesertLift.RailZ0 - DesertLift.Width * 0.5f - 1.5f >= edgeS && DesertLift.RailZ1 + DesertLift.Width * 0.5f + 1.5f <= edgeN
            && DesertLift.PlatformX0 > DesertIsland.PlateauX1 + 0.2f && rockEast < DesertLift.PlatformX0 - 0.15f
            && DesertIsland.OverPlate(DesertLift.ApronX0, DesertLift.DockZ, -1.0f) && DesertLift.ApronX0 < DesertIsland.PlateauX1 - 1f
            && DesertLift.Parkable(DesertLift.DockZ) && !DesertLift.Parkable(DesertSlide.MountZ) && DesertLift.SlideClear >= (DesertLift.Width + DesertSlide.Width) * 0.5f + 1.5f
            && DesertIslandYard.RunwayX + DesertIslandYard.RunwayHalfWidth + 2f < DesertLift.ApronX0;
        Check("LIFT_DOCK_IS_ON_THE_STRAIGHT_EAST_EDGE_AND_CLEAR", dockOk,
            $"the platform ({DesertLift.Length:F1} by {DesertLift.Width:F1} m) hangs on a rail just outside the straight edge (it runs from z {edgeS:F0} to {edgeN:F0}; the platform's centre goes from z {DesertLift.RailZ0:F0} to {DesertLift.RailZ1:F0}), {DesertLift.PlatformX0 - rockEast:F2} m clear of the rock; it never docks within {DesertLift.SlideClear:F0} m of the slide (z {DesertSlide.MountZ:F0}), the runway is {DesertLift.ApronX0 - DesertIslandYard.RunwayX - DesertIslandYard.RunwayHalfWidth:F1} m to the west");
        bool slideOk = DesertSlide.MountZ - DesertSlide.Width * 0.5f - 3f >= edgeS && DesertSlide.MountZ + DesertSlide.Width * 0.5f + 3f <= edgeN && DesertSlide.MountX == DesertIsland.PlateauX1;
        // the surface: continuous and smooth, never steeper than its angle, and exactly that angle after the crest
        float prevDrop = 0f, prevSlope = 0f, worstJump = 0f, worstBend = 0f, steepest = 0f;
        for (float s = 0f; s <= 80f; s += 0.05f)
        {
            float d = DesertSlide.Drop(s), sl = DesertSlide.Slope(s);
            worstJump = Math.Max(worstJump, Math.Abs(d - prevDrop - sl * 0.05f)); worstBend = Math.Max(worstBend, Math.Abs(sl - prevSlope) / 0.05f);
            steepest = Math.Min(steepest, sl); prevDrop = d; prevSlope = sl;
        }
        float afterCrest = DesertSlide.Apron + DesertSlide.Crest + 5f;
        double crestDegPerM = Math.Atan(DesertSlide.Tan) * 180.0 / Math.PI / DesertSlide.Crest;
        Check("SLIDE_SURFACE_IS_SMOOTH_AND_HAS_THE_SLOPE_OF_ITS_ANGLE", slideOk && worstJump < 0.003f && Math.Abs(steepest + DesertSlide.Tan) < 1e-4f && DesertSlide.Drop(0f) == 0f && DesertSlide.Drop(DesertSlide.Apron) == 0f
            && Math.Abs(DesertSlide.Slope(afterCrest) + DesertSlide.Tan) < 1e-5f && Math.Abs(Math.Atan(-DesertSlide.Slope(afterCrest)) * 180.0 / Math.PI - DesertSlide.AngleDeg) < 1e-3 && crestDegPerM < 3f,
            $"flat for {DesertSlide.Apron:F0} m over the rim, a crest of {DesertSlide.Crest:F0} m that turns the surface down at about {crestDegPerM:F1} degrees a metre (never a jump of more than {worstJump * 100f:F2} cm), then {DesertSlide.AngleDeg:F0} degrees straight; it leaves the east edge at z {DesertSlide.MountZ:F0}, on the straight part");

        // ---- the chute in pieces and the speed on it: the cross-sections follow the surface closely (the walls, the picture and the colliders between two of them are straight), and a bike that comes at the chute
        // fast, or is put on it, is brought down to the limit gently (never harder than the brakes, so never a crash), and one that is not in the funnel is not touched
        {
            var secs = new List<float>();
            float worstChord = 0f, longestPiece = 0f, longestBend = 0f; bool ordered = true; int pieces = 0;
            foreach (float total in new[] { 198f, 250.5f, 394f, 640f })
            {
                DesertSlide.Sections(total, secs);
                ordered &= secs[0] == -DesertSlide.PadBack && secs[secs.Count - 1] == total;
                for (int i = 0; i + 1 < secs.Count; i++)
                {
                    float a = secs[i], b = secs[i + 1], len = b - a;
                    ordered &= b > a; pieces++;
                    longestPiece = Math.Max(longestPiece, len);
                    if (a >= 0f && b <= DesertSlide.Apron + DesertSlide.Crest + 1e-3f) longestBend = Math.Max(longestBend, len);
                    for (int k = 1; k < 8; k++)
                    {
                        float sk = a + len * k / 8f, chord = DesertSlide.Drop(a) + (DesertSlide.Drop(b) - DesertSlide.Drop(a)) * k / 8f;
                        worstChord = Math.Max(worstChord, Math.Abs(DesertSlide.Drop(sk) - chord));
                    }
                }
            }
            const float dtS = 0.01f, Len = 300f;
            // from far, the throttle held at 22 m/s (79 km/h): the funnel brings it down before the rim, at 8 m/s2
            float v = 22f, sPos = -40f, worstDecel = 0f, vAtRim = -1f, vMax = 0f;
            for (int i = 0; i < 20000 && sPos < 100f; i++)
            {
                float vNew = DesertSlide.LimitAlong(sPos, 0f, Len, Math.Min(22f, v + 10f * dtS), dtS);
                worstDecel = Math.Max(worstDecel, (v - vNew) / dtS);
                if (sPos < 0f && sPos + vNew * dtS >= 0f) vAtRim = vNew;
                if (sPos >= 0f) vMax = Math.Max(vMax, vNew);
                v = vNew; sPos += v * dtS;
            }
            // put on the rim at full speed (no run-up), and put on the chute at full speed: the brakes, no more
            float v2 = 22f, s2 = -2f, decel2 = 0f;
            for (int i = 0; i < 3000 && s2 < 40f; i++) { float n = DesertSlide.LimitAlong(s2, 0f, Len, Math.Min(22f, v2 + 10f * dtS), dtS); decel2 = Math.Max(decel2, (v2 - n) / dtS); v2 = n; s2 += v2 * dtS; }
            float v3 = 22f, s3 = 10f, decel3 = 0f;
            for (int i = 0; i < 3000 && s3 < 60f; i++) { float n = DesertSlide.LimitAlong(s3, 0f, Len, Math.Min(22f, v3 + 10f * dtS), dtS); decel3 = Math.Max(decel3, (v3 - n) / dtS); v3 = n; s3 += v3 * dtS; }
            float up = DesertSlide.LimitAlong(50f, 0f, Len, -20f, 1f), leaving = DesertSlide.LimitAlong(-10f, 0f, Len, -20f, 1f), outside = DesertSlide.LimitAlong(-10f, 5f, Len, 22f, 1f), pastFoot = DesertSlide.LimitAlong(Len + 5f, 0f, Len, 22f, 1f);
            float lim = DesertSlide.HorizontalLimit;
            Check("SLIDE_IN_PIECES_FOLLOWS_THE_SURFACE_AND_THE_SPEED_IS_HELD_GENTLY", ordered && worstChord < 0.03f && longestPiece <= DesertSlide.Piece + 1e-3f && longestBend <= 1.5f + 1e-3f
                && Math.Abs(lim - DesertSlide.SpeedLimit * (float)Math.Cos(DesertSlide.AngleDeg * Math.PI / 180.0)) < 1e-4f
                && vAtRim > 0f && vAtRim <= lim + 0.05f && vMax <= lim + 0.05f && worstDecel <= DesertSlide.ApproachBrake + 1.0f
                && decel2 <= 22.05f && v2 <= lim + 0.05f && decel3 <= DesertSlide.RideBrake + 0.05f && v3 <= lim + 0.05f
                && Math.Abs(up + lim) < 1e-3f && leaving == -20f && outside == 22f && pastFoot == 22f,
                $"{pieces} pieces in four chutes of 198 to 640 m: never longer than {longestPiece:F0} m (1.5 m over the bend), the surface is never more than {worstChord * 100f:F1} cm from the straight line between two cross-sections; "
                + $"a bike with the throttle held at 22 m/s is brought down to {vAtRim:F1} m/s ({vAtRim * 3.6f:F0} km/h) at the rim at {worstDecel:F1} m/s2 and goes no faster than {vMax:F1} m/s on the chute; put on the rim at full speed it is braked at {decel2:F1} m/s2 at most, "
                + $"put on the chute {decel3:F1} m/s2 (the limit is 22 and {DesertSlide.RideBrake:F0}, the crash threshold is far above); uphill it is held to {-up:F1} m/s, leaving the funnel on the deck, outside it and below the foot it is not touched");
        }

        // ---- the ride of the platform
        bool gentle = true, exact = true; float worstAcc = 0f, longest = 0f; string ride = "";
        foreach (float dist in new[] { 1.5f, 6f, 40f, 120f, 168f })
            foreach (float dt in new[] { 0.004f, 1f / 60f, 0.05f })
            {
                float drop = 0f, v = 0f, prevV = 0f, t = 0f, overshoot = 0f, vTop = 0f;
                for (; t < 120f; t += dt)
                {
                    DesertLift.Advance(ref drop, ref v, dist, dt);
                    if (!(drop == dist && v == 0f)) worstAcc = Math.Max(worstAcc, Math.Abs(v - prevV) / dt);
                    prevV = v;
                    overshoot = Math.Max(overshoot, drop - dist); vTop = Math.Max(vTop, v);
                    if (drop == dist && v == 0f) break;
                }
                longest = Math.Max(longest, t);
                exact &= drop == dist && v == 0f && overshoot < 0.05f && vTop <= DesertLift.MaxSpeed + 1e-3f;
                float back = dist, vb = 0f, tb = 0f;
                for (; tb < 120f; tb += dt) { DesertLift.Advance(ref back, ref vb, 0f, dt); if (back == 0f && vb == 0f) break; }
                exact &= back == 0f && vb == 0f;
                if (!exact && ride.Length == 0) ride = $"{dist:F1} m at {dt * 1000f:F0} ms: ends at {drop:F2} with {v:F2} m/s (overshoot {overshoot:F2}), back {back:F2}";
            }
        gentle = worstAcc <= DesertLift.Accel * 1.02f + 0.05f;
        Check("LIFT_PLATFORM_GOES_GENTLY_AND_STOPS_EXACTLY_ON_THE_MARK", gentle && exact && longest < 40f && DesertLift.HoldsIsland(DesertLift.State.Lowering) && DesertLift.HoldsIsland(DesertLift.State.Grounded)
            && DesertLift.HoldsIsland(DesertLift.State.Raising) && !DesertLift.HoldsIsland(DesertLift.State.Docked),
            ride.Length > 0 ? ride : $"never more than {worstAcc:F2} m/s2 (the limit is {DesertLift.Accel:F1}), never faster than {DesertLift.MaxSpeed:F0} m/s, down and up from 1.5 to 168 m at 4, 17 and 50 ms steps it stops on the mark with no overshoot; 168 m takes {longest:F0} s; the island is held except when docked");

        // ---- the island held by the lift or the slide: it stops much sooner than with the men's own brake, never goes back, and picks up gently when it is let go
        float heldTime = 0f, heldPath = 0f, heldSpeed = DesertIsland.TargetSpeed(DesertIsland.MaxMen); bool heldNeg = false;
        for (; heldTime < 30f && heldSpeed > 0f; heldTime += 1f / 60f) { float before = heldPath; DesertIsland.Advance(ref heldPath, ref heldSpeed, DesertIsland.MaxMen, false, 1f / 60f, true); heldNeg |= heldSpeed < 0f || heldPath < before; }
        float freePath = 0f, freeSpeed = DesertIsland.TargetSpeed(DesertIsland.MaxMen), freeTime = 0f;
        for (; freeTime < 60f && freeSpeed > 0f; freeTime += 1f / 60f) DesertIsland.Advance(ref freePath, ref freeSpeed, DesertIsland.MaxMen, true, 1f / 60f);
        float restart = 0f, restartSpeed = 0f;
        DesertIsland.Advance(ref restart, ref restartSpeed, DesertIsland.MaxMen, false, 1f, false);
        Check("ISLAND_IS_HELD_WHILE_THE_LIFT_OR_THE_SLIDE_IS_OUT", heldSpeed == 0f && !heldNeg && heldTime <= 4.2f && heldPath <= 9.5f && freeTime > 2.5f * heldTime && restartSpeed > 0f && restartSpeed <= DesertIsland.Acceleration + 1e-4f,
            $"from {DesertIsland.TargetSpeed(DesertIsland.MaxMen):F1} m/s it stops in {heldTime:F1} s and {heldPath:F1} m (with the men's own brake: {freeTime:F0} s and {freePath:F0} m) and, let go, picks up again at {restartSpeed:F2} m/s2 at most");

        // ---- the deck of the platform: a bike is stopped softly before a shut end and before the rails, and goes through an open end; inside a margin it may only go back in
        {
            // the rider holds the throttle (the wish): his speed follows it at 10 m/s2, and the deck's rule takes away what it must
            void Ride(float u, float v, float wu, float wv, bool west, bool east, int steps, out float fu, out float fv, out float fs, out float worstDecel)
            {
                float vu = 0f, vv = 0f; worstDecel = 0f; const float dt = 0.01f;
                for (int i = 0; i < steps; i++)
                {
                    vu = Math.Abs(wu - vu) <= 10f * dt ? wu : vu + Math.Sign(wu - vu) * 10f * dt; vv = Math.Abs(wv - vv) <= 10f * dt ? wv : vv + Math.Sign(wv - vv) * 10f * dt;
                    float s0 = (float)Math.Sqrt(vu * vu + vv * vv);
                    DesertLift.LimitOnDeck(u, v, ref vu, ref vv, 12f, dt, west, east);
                    float s1 = (float)Math.Sqrt(vu * vu + vv * vv);
                    worstDecel = Math.Max(worstDecel, (s0 - s1) / dt - 10f);
                    u += vu * dt; v += vv * dt;
                }
                fu = u; fv = v; fs = (float)Math.Sqrt(vu * vu + vv * vv);
            }
            float ln = DesertLift.Length, wd = DesertLift.Width;
            Ride(-2f, 0f, 12f, 0f, true, false, 1500, out float eu, out _, out float es, out float ed);                    // from the apron onto the deck, the east end shut
            Ride(-2f, 0f, 12f, 0f, true, true, 1500, out float ou, out _, out float os, out _);                            // both ends open: through
            Ride(4f, 0f, -8f, 0f, false, true, 1500, out float wu2, out _, out float ws, out float wdc);                   // towards a shut west end
            Ride(2.9f, 0f, 3f, 8f, true, true, 1500, out _, out float sv, out float ss, out float sdc);                    // towards the north rail
            Ride(0.4f, 0f, 3f, 0f, false, false, 30, out float iu, out _, out float isp, out _);                         // inside the margin of the west gate, going in: not held
            Ride(0.4f, 0f, -3f, 0f, false, false, 30, out float ju, out _, out float jsp, out _);                        // inside the margin, going further out: not at all
            Ride(5.0f, 1.5f, -6f, 0f, false, true, 1500, out float pu, out float pv, out float ps, out _);                // come up the ramp a little to one side (inside the side margin), going west along it: on to the shut west end
            Ride(3.0f, 1.5f, 0f, 4f, true, true, 60, out _, out float qv, out float qs, out _);                            // inside the side margin, going towards the rail: not at all
            bool deckOk = eu <= ln - DesertLift.DeckEndMargin + 0.03f && eu >= ln - DesertLift.DeckEndMargin - 0.6f && es < 0.2f && ed <= 14f
                && ou > ln + 4f && os > 11.5f
                && wu2 >= DesertLift.DeckEndMargin - 0.03f && ws < 0.2f && wdc <= 14f
                && Math.Abs(sv) <= wd * 0.5f - DesertLift.DeckSideMargin + 0.03f && ss < 0.2f && sdc <= 14f
                && isp > 2.9f && iu > 0.4f && jsp < 0.05f && Math.Abs(ju - 0.4f) < 0.01f
                && pu >= DesertLift.DeckEndMargin - 0.03f && pu < DesertLift.DeckEndMargin + 0.6f && Math.Abs(pv - 1.5f) < 0.01f && ps < 0.2f && qs < 0.05f && Math.Abs(qv - 1.5f) < 0.02f
                && DesertLift.DeckDepth(ln * 0.5f, 0f, false, false) > 0.5f && DesertLift.DeckDepth(ln * 0.5f, 0f, false, false) < Math.Min(ln, wd) * 0.5f;
            Check("LIFT_DECK_STOPS_A_BIKE_SOFTLY_BEFORE_A_SHUT_END_AND_THE_RAILS_AND_LETS_IT_THROUGH_AN_OPEN_ONE", deckOk,
                $"a bike held at 12 m/s from the apron stops at {eu:F2} m of a {ln:F1} m deck with the east end shut (margin {DesertLift.DeckEndMargin:F1} m; it brakes at {ed + 10f:F0} m/s2 at most, the limit is 22) and goes through when it is open (still {os:F1} m/s at {ou:F1} m); "
                + $"towards a shut west end it stops at {wu2:F2} m; towards the north rail at {sv:F2} m of {wd * 0.5f:F1}; inside a margin it may go back in ({isp:F1} m/s) and not out ({jsp:F1} m/s); "
                + $"a bike that comes up the ramp 1.5 m off the middle goes on along the rail to {pu:F2} m (it is not stopped for being there) and cannot go further out ({qv:F2} m)");
        }

        // ---- on the synthetic ground: what each rule refuses and what it accepts
        Func<float, float, float> flat = (x, z) => 0f, hill = (x, z) => x > 150f ? (x - 150f) * 0.27f : 0f, cliff = (x, z) => x > 300f ? 400f : 0f;
        Func<float, float, bool> clear = (x, z) => false;
        Func<float, float, float> nothing = (x, z) => -1e9f, tower = (x, z) => x > 200f && x < 230f ? 150f : -1e9f;
        float baseY = DesertIsland.FloorY + DesertIsland.DeckY;
        var onFlat = DesertSlide.Try(81f, 58f, baseY, 0f, flat, nothing, clear);
        var onHill = DesertSlide.Try(81f, 58f, baseY, 0f, hill, nothing, clear);
        var onCliff = DesertSlide.Try(81f, 58f, baseY, 0f, cliff, nothing, clear);
        var inLake = DesertSlide.Try(81f, 58f, baseY, 0f, flat, nothing, (x, z) => x > 440f && x < 520f);
        var onTower = DesertSlide.Try(81f, 58f, baseY, 0f, flat, tower, clear);
        var overTower = DesertSlide.Try(81f, 58f, baseY, 0f, flat, (x, z) => x > 200f && x < 230f ? 20f : -1e9f, clear);
        var offered = DesertSlide.Choose(81f, 58f, baseY, flat, nothing, clear);
        var wall = DesertSlide.Choose(81f, 58f, baseY, cliff, nothing, clear);
        float expectFlat = DesertSlide.Apron + DesertSlide.Crest * 0.5f + baseY / DesertSlide.Tan;
        var landLift = DesertLift.Ground(84f, DesertLift.DockZ, flat, clear);
        var gentleLift = DesertLift.Ground(84f, DesertLift.DockZ, (x, z) => (x - 81.1f) * 0.25f, clear);
        var steepLift = DesertLift.Ground(84f, DesertLift.DockZ, (x, z) => (x - 84f) * 0.6f, clear);
        var fallLift = DesertLift.Ground(84f, DesertLift.DockZ, (x, z) => x > 87.3f ? -(x - 87.3f) * 1.6f : 0f, clear);
        var waterLift = DesertLift.Ground(84f, DesertLift.DockZ, flat, (x, z) => x > 84f);
        Check("SLIDE_AND_LIFT_REFUSE_BAD_GROUND_AND_ACCEPT_GOOD",
            onFlat.ok && Math.Abs(onFlat.length - expectFlat) < DesertSlide.Step + 0.1f && Math.Abs(onFlat.contactY) < 1f + DesertSlide.Clearance
            && onHill.ok && onHill.length < onFlat.length - 100f && Math.Abs(onHill.endRise - 15f) < 1f
            && !onCliff.ok && onCliff.why.Length > 0 && !inLake.ok && !onTower.ok && overTower.ok && offered.ok && offered.yaw == 0f && !wall.ok
            && landLift.ok && landLift.plateY == DesertLift.Clear && landLift.rampLength > 0f && landLift.rampLength < 1.5f
            && gentleLift.ok && gentleLift.relief > 1.3f && gentleLift.relief < DesertLift.MaxRelief && gentleLift.plateY > 1.5f && !steepLift.ok && !fallLift.ok && !waterLift.ok,
            $"the chute on flat ground meets the sand after {onFlat.length:F0} m (expected {expectFlat:F0}), on a 15 degree rise that starts 150 m out after {onHill.length:F0} m with the sand {onHill.endRise:F0} degrees up; it refuses a wall ({onCliff.why}), a lake where it lands ({inLake.why}) and a tower in its way ({onTower.why}) but passes over a low building; "
            + $"the platform lands on flat sand at {landLift.plateY:F2} m with a ramp of {landLift.rampLength:F1} m, on a gentle slope over its highest point, and refuses a slope of 31 degrees ({steepLift.why}), a sand that falls away under the ramp ({fallLift.why}) and water ({waterLift.why})");

        // ---- the real ground along the whole path
        long positions = 0, slideOk2 = 0, liftOk = 0, bothOk = 0, straight = 0; float worstRise = 0f, shortestChute = float.MaxValue, longestChute = 0f, longestGapLift = 0f, longestGapSlide = 0f, longestGapBoth = 0f;
        float worstUnder = 0f, longestRamp = 0f, worstRelief = 0f, travelSum = 0f, travelWorst = 0f; long onlyOne = 0; string firstWhy = "";
        var sw = Stopwatch.StartNew();
        var whySlide = new Dictionary<string, int>(); var whyLift = new Dictionary<string, int>();
        int[] worldSeeds = { 1000, 12345, 20261118, 777 };
        for (int w = 0; w < seeds; w++)
        {
            DesertWorld.Reset(worldSeeds[w]);
            float gapLift = 0f, gapSlide = 0f, gapBoth = 0f;
            for (float s = 0f; s <= DesertIsland.MaxPath; s += step)
            {
                DesertIsland.ToWorld(DesertSlide.MountX, DesertSlide.MountZ, s, out float mx, out float mz);
                float by = DesertIsland.FloorY + DesertIsland.DeckY;
                var plan = DesertSlide.Choose(mx, mz, by, DesertWorld.Height, BuildingTop, Lake);
                // the platform runs along its rail to the place where the sand is good: the first one found, nearest to where it hangs in the middle of the rail
                DesertLift.Site site = default; float placeZ = 0f; int places = 0;
                float middle = (DesertLift.RailZ0 + DesertLift.RailZ1) * 0.5f;
                for (float cz = DesertLift.RailZ0; cz <= DesertLift.RailZ1 + 1e-3f; cz += DesertLift.RailStep)
                {
                    if (!DesertLift.Parkable(cz)) continue;
                    DesertIsland.ToWorld(0.5f * (DesertLift.PlatformX0 + DesertLift.PlatformX1), cz, s, out float lx, out float lz);
                    var t = DesertLift.Ground(lx, lz, DesertWorld.Height, (x, z) => WaterOrBuilding(x, z, 3f));
                    if (!t.ok) continue;
                    places++;
                    if (!site.ok || Math.Abs(cz - middle) < Math.Abs(placeZ - middle)) { site = t; placeZ = cz; }
                }
                if (site.ok) { travelSum += Math.Abs(placeZ - middle); travelWorst = Math.Max(travelWorst, Math.Abs(placeZ - middle)); }
                if (places == 1) onlyOne++;
                positions++;
                if (plan.ok)
                {
                    slideOk2++; if (plan.yaw == 0f) straight++;
                    worstRise = Math.Max(worstRise, plan.endRise); shortestChute = Math.Min(shortestChute, plan.length); longestChute = Math.Max(longestChute, plan.length);
                    // the surface is never under the sand before the contact (the walk found the first contact): sampled on the line
                    double a = plan.yaw * Math.PI / 180.0; float dx = (float)Math.Cos(a), dz = (float)Math.Sin(a);
                    for (float q = DesertSlide.Apron; q < plan.length - DesertSlide.Step; q += 5f)
                        worstUnder = Math.Max(worstUnder, DesertWorld.Height(mx + dx * q, mz + dz * q) - (by + DesertSlide.Drop(q)));
                    gapSlide = 0f;
                }
                else { gapSlide += step; longestGapSlide = Math.Max(longestGapSlide, gapSlide); if (firstWhy.Length == 0) firstWhy = plan.why; whySlide[plan.why] = whySlide.TryGetValue(plan.why, out int ws) ? ws + 1 : 1; }
                if (site.ok)
                {
                    liftOk++;
                    longestRamp = Math.Max(longestRamp, site.rampLength); worstRelief = Math.Max(worstRelief, site.relief);
                    gapLift = 0f;
                }
                else { gapLift += step; longestGapLift = Math.Max(longestGapLift, gapLift); string lw = site.why ?? "nowhere on the rail"; whyLift[lw] = whyLift.TryGetValue(lw, out int wl) ? wl + 1 : 1; }
                if (plan.ok && site.ok) { bothOk++; gapBoth = 0f; } else { gapBoth += step; longestGapBoth = Math.Max(longestGapBoth, gapBoth); }
            }
        }
        Console.WriteLine("  slide refusals: " + string.Join("; ", whySlide) + " | lift refusals: " + string.Join("; ", whyLift));
        Check("SLIDE_CAN_BE_LET_DOWN_NEARLY_EVERYWHERE_ALONG_THE_PATH", positions > 100 && slideOk2 * 100L >= positions * 80 && worstRise <= DesertSlide.MaxEndRise && worstUnder <= 0.05f,
            $"{seeds} worlds, {positions} places along the path every {step:F0} m: a safe chute exists in {slideOk2 * 100.0 / positions:F1}% ({straight * 100.0 / positions:F1}% straight east), from {shortestChute:F0} to {longestChute:F0} m long, the sand at its foot never rises more than {worstRise:F0} degrees, "
            + $"the surface is never under the sand ({worstUnder:F2} m worst); the longest stretch of the path with none is {longestGapSlide:F0} m (the first reason: {firstWhy}) [{sw.Elapsed.TotalSeconds:F1} s]");
        Check("LIFT_CAN_LAND_NEARLY_EVERYWHERE_ALONG_THE_PATH", positions > 100 && liftOk * 100L >= positions * 97 && worstRelief <= DesertLift.MaxRelief + 1e-3f && longestGapLift <= 200f,
            $"the platform finds a flat landing with a ramp somewhere along its rail in {liftOk * 100.0 / positions:F1}% of the places (only one place on the rail in {onlyOne * 100.0 / positions:F1}%); it runs {travelSum / Math.Max(1, liftOk):F0} m from the middle of the rail on average and {travelWorst:F0} m at most; the ramp is never longer than {longestRamp:F1} m, the sand under it never varies more than {worstRelief:F1} m; the longest stretch of the path without a landing is {longestGapLift:F0} m"
            + $", and where both the slide and the lift can go down: {bothOk * 100.0 / positions:F1}% (longest gap {longestGapBoth:F0} m)");
    }

    /// <summary>Is the body a closed, outward-facing solid? Welded by position (the lip and the deck share their edge with separate vertices to keep it sharp): every directed edge must have its reverse
    /// exactly once. Null when it is; the problem otherwise. 'volume' is the signed volume (positive: the faces point outwards).</summary>
    static string BodyProblem(DesertIslandGen.Body body, out double volume, out int open, out int many)
    {
        var ids = new Dictionary<(long, long, long), int>();
        var weld = new int[body.VertexCount];
        for (int i = 0; i < body.VertexCount; i++)
        {
            var key = ((long)Math.Round(body.x[i] * 1000.0), (long)Math.Round(body.y[i] * 1000.0), (long)Math.Round(body.z[i] * 1000.0));
            if (!ids.TryGetValue(key, out int id)) { id = ids.Count; ids[key] = id; }
            weld[i] = id;
        }
        var edges = new Dictionary<(int, int), int>();
        volume = 0.0; open = 0; many = 0; int degenerate = 0;
        for (int t = 0; t < body.tris.Length; t += 3)
        {
            int a = body.tris[t], b = body.tris[t + 1], c = body.tris[t + 2];
            int[] w = { weld[a], weld[b], weld[c] };
            if (w[0] == w[1] || w[1] == w[2] || w[2] == w[0]) { degenerate++; continue; }
            for (int e = 0; e < 3; e++) { var edge = (w[e], w[(e + 1) % 3]); edges[edge] = edges.TryGetValue(edge, out int n) ? n + 1 : 1; }
            double ax = body.x[a], ay = body.y[a], az = body.z[a], bx = body.x[b], by = body.y[b], bz = body.z[b], cx = body.x[c], cy = body.y[c], cz = body.z[c];
            volume += (ax * (by * cz - bz * cy) + ay * (bz * cx - bx * cz) + az * (bx * cy - by * cx)) / 6.0;
        }
        foreach (var kv in edges)
        {
            if (kv.Value > 1) many++;
            if (!edges.ContainsKey((kv.Key.Item2, kv.Key.Item1))) open++;
        }
        if (open > 0 || many > 0 || degenerate > 0) return $"{open} edges without a partner, {many} edges used twice the same way, {degenerate} flat triangles";
        if (volume <= 0.0) return $"the faces point inwards (signed volume {volume:F0})";
        return null;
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

    // ------------------------------------------------------------------ a picture of the ground
    /// <summary>--map out.ppm x z size pixels [seed]: a hill-shaded picture of the ground (the sun low in the north-west) with the sites as dots, to look at the landforms without Unity.
    /// The colour is the region's sand, rock where the ground is steep; red dots are the sites.</summary>
    static int Map(string[] a, int i)
    {
        string path = a[i + 1];
        float x0 = float.Parse(a[i + 2], System.Globalization.CultureInfo.InvariantCulture), z0 = float.Parse(a[i + 3], System.Globalization.CultureInfo.InvariantCulture);
        float size = float.Parse(a[i + 4], System.Globalization.CultureInfo.InvariantCulture); int px = int.Parse(a[i + 5]);
        DesertWorld.Reset(a.Length > i + 6 ? int.Parse(a[i + 6]) : 1000);
        bool heights = a.Length > i + 7 && a[i + 7] == "h";
        float step = size / px;
        var h = new float[px + 2, px + 2];
        for (int r = 0; r < px + 2; r++)
            for (int c = 0; c < px + 2; c++) h[c, r] = DesertWorld.Height(x0 + (c - 1) * step, z0 + (r - 1) * step);
        var bytes = new byte[px * px * 3];
        float[] lightDir = { -0.6f, 0.45f, 0.66f };
        for (int r = 0; r < px; r++)
            for (int c = 0; c < px; c++)
            {
                float dx = (h[c + 2, r + 1] - h[c, r + 1]) / (2f * step), dz = (h[c + 1, r + 2] - h[c + 1, r]) / (2f * step);
                float nx = -dx, ny = 1f, nz = -dz, len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                nx /= len; ny /= len; nz /= len;
                float shade = Math.Max(0f, nx * lightDir[0] + ny * lightDir[1] + nz * lightDir[2]);
                float slope = (float)Math.Sqrt(dx * dx + dz * dz);
                DesertWorld.TintAt(x0 + c * step, z0 + r * step, out float tr, out float tg, out float tb, out float des);
                float rock = Math.Min(1f, Math.Max(0f, (slope - 0.6f) / 0.5f));
                float cr = 0.80f * tr, cg = 0.64f * tg, cb = 0.42f * tb;
                cr = cr * (1f - rock) + 0.45f * rock; cg = cg * (1f - rock) + 0.33f * rock; cb = cb * (1f - rock) + 0.24f * rock;
                float lum = 0.3f * cr + 0.59f * cg + 0.11f * cb;
                cr += (lum - cr) * des; cg += (lum - cg) * des; cb += (lum - cb) * des;
                float k = 0.28f + 0.95f * shade;
                int o = (r * px + c) * 3;
                bytes[o] = (byte)Math.Min(255, cr * k * 255f); bytes[o + 1] = (byte)Math.Min(255, cg * k * 255f); bytes[o + 2] = (byte)Math.Min(255, cb * k * 255f);
                if (heights)
                {
                    // elevation: a colour ramp every 40 m of height above the flat sand, with a contour line every 4 m, over the shading
                    float e = h[c + 1, r + 1] - DesertWorld.GroundY;
                    float t = Math.Min(1f, e / 40f);
                    float rr = t < 0.5f ? 0.15f + 1.2f * t : 0.75f + 0.5f * (t - 0.5f), gg = t < 0.5f ? 0.35f + 1.0f * t : 0.85f - 1.4f * (t - 0.5f), bb = t < 0.5f ? 0.60f - 1.1f * t : 0.05f + 0.3f * (t - 0.5f);
                    float cont = Math.Abs(e / 4f - (float)Math.Round(e / 4f)) < 0.5f * step / 4f * Math.Max(0.5f, slope * 2f) ? 0.55f : 1f;
                    float sh = 0.55f + 0.6f * shade;
                    bytes[o] = (byte)Math.Min(255, rr * sh * cont * 255f); bytes[o + 1] = (byte)Math.Min(255, gg * sh * cont * 255f); bytes[o + 2] = (byte)Math.Min(255, bb * sh * cont * 255f);
                }
            }
        var list = new List<Site>();
        DesertWorld.SitesNear(x0 + size * 0.5f, z0 + size * 0.5f, size * 0.75f, list);
        foreach (var s in list)
        {
            int cx = (int)((s.CentreX - x0) / step), cz = (int)((s.CentreZ - z0) / step);
            for (int dz2 = -1; dz2 <= 1; dz2++)
                for (int dx2 = -1; dx2 <= 1; dx2++)
                {
                    int c = cx + dx2, r = cz + dz2;
                    if (c < 0 || r < 0 || c >= px || r >= px) continue;
                    int o = (r * px + c) * 3; bytes[o] = 230; bytes[o + 1] = 30; bytes[o + 2] = 30;
                }
        }
        using (var f = System.IO.File.Create(path))
        {
            var head = System.Text.Encoding.ASCII.GetBytes("P6\n" + px + " " + px + "\n255\n");
            f.Write(head, 0, head.Length); f.Write(bytes, 0, bytes.Length);
        }
        Console.WriteLine($"{path}: {px}x{px}, {size} m, from ({x0}, {z0}), seed {DesertWorld.Seed}");
        return 0;
    }

    /// <summary>--probe x0 z0 x1 z1 [n] [seed]: the ground and the regions along a line (height, the two regions that meet, how much the first counts, the sand tint), to see what a picture shows.</summary>
    static int Probe(string[] a, int i)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        float x0 = float.Parse(a[i + 1], inv), z0 = float.Parse(a[i + 2], inv), x1 = float.Parse(a[i + 3], inv), z1 = float.Parse(a[i + 4], inv);
        int n = a.Length > i + 5 ? int.Parse(a[i + 5]) : 20;
        DesertWorld.Reset(a.Length > i + 6 ? int.Parse(a[i + 6]) : 1000);
        for (int k = 0; k <= n; k++)
        {
            float t = (float)k / n, x = x0 + (x1 - x0) * t, z = z0 + (z1 - z0) * t;
            DesertWorld.RegionBlend(x, z, out var ra, out var rb, out float wa);
            DesertWorld.TintAt(x, z, out float r, out float g, out float b, out float d);
            Console.WriteLine(string.Format(inv, "({0,7:F1},{1,7:F1}) h {2,6:F2}  {3}/{4} {5:F2}  tint {6:F2} {7:F2} {8:F2} desat {9:F2}", x, z, DesertWorld.Height(x, z), ra, rb, wa, r, g, b, d));
        }
        return 0;
    }

    // ------------------------------------------------------------------ the minimap
    /// <summary>--minimap out.ppm cx cz [size] [seed]: the minimap of the game (DesertMapGen, 2 m a pixel) around a point, north up, to look at the paper without Unity.</summary>
    static int Minimap(string[] a, int i)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string path = a[i + 1];
        float cx = float.Parse(a[i + 2], inv), cz = float.Parse(a[i + 3], inv), size = a.Length > i + 4 ? float.Parse(a[i + 4], inv) : DesertMapGen.WindowSize;
        DesertWorld.Reset(a.Length > i + 5 ? int.Parse(a[i + 5]) : 1000);
        int t0x = DesertMapGen.TileOf(cx - size * 0.5f), t1x = DesertMapGen.TileOf(cx + size * 0.5f - 0.01f);
        int t0z = DesertMapGen.TileOf(cz - size * 0.5f), t1z = DesertMapGen.TileOf(cz + size * 0.5f - 0.01f);
        int T = DesertMapGen.TilePx, W = (t1x - t0x + 1) * T, H = (t1z - t0z + 1) * T;
        var img = new byte[W * H * 3];
        var tile = new byte[T * T * 4];
        var list = new List<Site>();
        var sw = Stopwatch.StartNew();
        int n = 0;
        for (int tz = t0z; tz <= t1z; tz++)
            for (int tx = t0x; tx <= t1x; tx++)
            {
                DesertWorld.SitesNear((tx + 0.5f) * DesertMapGen.TileSize, (tz + 0.5f) * DesertMapGen.TileSize, DesertMapGen.SiteReach, list);
                DesertMapGen.Paint(tx, tz, list, tile);
                n++;
                for (int j = 0; j < T; j++)
                    for (int c = 0; c < T; c++)
                    {
                        int X = (tx - t0x) * T + c, Y = H - 1 - ((tz - t0z) * T + j);
                        int o = (Y * W + X) * 3, s = (j * T + c) * 4;
                        img[o] = tile[s]; img[o + 1] = tile[s + 1]; img[o + 2] = tile[s + 2];
                    }
            }
        using (var f = System.IO.File.Create(path))
        {
            var head = System.Text.Encoding.ASCII.GetBytes("P6\n" + W + " " + H + "\n255\n");
            f.Write(head, 0, head.Length); f.Write(img, 0, img.Length);
        }
        Console.WriteLine($"{path}: {W}x{H} px, {n} tiles in {sw.ElapsedMilliseconds} ms ({(double)sw.ElapsedMilliseconds / n:F1} ms each), centre ({cx}, {cz}), seed {DesertWorld.Seed}");
        return 0;
    }

    static int Dark(byte[] px, int from = 0) { int n = 0; for (int k = from; k < px.Length; k += 4) if (px[k] < 70 && px[k + 1] < 70 && px[k + 2] < 70) n++; return n; }

    /// <summary>The pure painter of the minimap: same tile, same bytes; opaque; the cathedral, its golden stairs, a chapel and a tower show; the cost of a tile.</summary>
    static void MapPaint()
    {
        DesertWorld.Reset(1000);
        int T = DesertMapGen.TilePx;
        var a = new byte[T * T * 4]; var b = new byte[T * T * 4]; var list = new List<Site>();
        void PaintAt(int tx, int tz, byte[] into, bool cathedral = true)
        {
            DesertWorld.SitesNear((tx + 0.5f) * DesertMapGen.TileSize, (tz + 0.5f) * DesertMapGen.TileSize, DesertMapGen.SiteReach, list);
            DesertMapGen.Paint(tx, tz, list, into, cathedral);
        }
        int Stone(byte[] px) { int n = 0; for (int k = 0; k < px.Length; k += 4) if (px[k + 3] == 255 && Math.Abs(px[k] - 214) <= 4 && Math.Abs(px[k + 1] - 207) <= 4 && Math.Abs(px[k + 2] - 189) <= 4) n++; return n; }
        int Golden(byte[] px) { int n = 0; for (int k = 0; k < px.Length; k += 4) if (px[k + 3] == 255 && px[k] > 190 && px[k] > px[k + 1] + 25 && px[k + 1] > px[k + 2] + 40) n++; return n; }
        PaintAt(-3, 4, a); PaintAt(-3, 4, b);
        Check("MAP_TILE_IS_DETERMINISTIC", a.AsSpan().SequenceEqual(b), "the same tile painted twice gives the same bytes");
        bool opaque = true; int tiles = 0; var sw = Stopwatch.StartNew();
        for (int tz = -2; tz <= 2; tz++)
            for (int tx = -2; tx <= 2; tx++)
            {
                PaintAt(tx, tz, a); tiles++;
                for (int k = 3; k < a.Length; k += 4) if (a[k] != 255) opaque = false;
            }
        double ms = (double)sw.ElapsedMilliseconds / tiles;
        Check("MAP_TILES_ARE_OPAQUE", opaque, tiles + " tiles around the cathedral, every pixel alpha 255");
        Check("MAP_TILE_COST", ms < 60.0, $"{ms:F1} ms a tile on one thread (the game paints them on workers, three at a time)");
        // the cathedral: pale stone under a cross, and the stairs in gold
        PaintAt(0, 0, a);
        int stone = Stone(a);
        Check("MAP_CATHEDRAL_IS_STONE", stone >= 150, stone + " pale stone pixels in the tile of the cathedral (a nave, aisles, tower and armoury of about 2000 m2 are 500 pixels)");
        Check("MAP_CATHEDRAL_HAS_ITS_WALLS", Dark(a) >= 100, Dark(a) + " ink pixels in the tile of the cathedral");
        PaintAt(0, -1, a);
        int gold = 0;
        for (int j = 0; j < T; j++)
            for (int c = 0; c < T; c++)
            {
                float wx = (c + 0.5f) * DesertMapGen.Mpp, wz = -DesertMapGen.TileSize + (j + 0.5f) * DesertMapGen.Mpp;
                int o = (j * T + c) * 4;
                if (wx >= HubPlan.StairX0 && wx <= HubPlan.StairX1 && wz >= -6f && wz <= 0f && a[o] > 190 && a[o] > a[o + 1] + 25 && a[o + 1] > a[o + 2] + 40) gold++;
            }
        Check("MAP_STAIRS_ARE_GOLD", gold >= 14, gold + " golden pixels on the stairs of the churchyard (14 m x 6 m: 21 pixels)");
        // a ruined chapel and the tower on the horizon
        var chapel = DesertWorld.Welcome(); var tower = DesertWorld.Landmark();
        PaintAt(DesertMapGen.TileOf(chapel.CentreX), DesertMapGen.TileOf(chapel.CentreZ), a);
        Check("MAP_CHAPEL_SHOWS", Dark(a) >= 25, Dark(a) + " ink pixels where the welcome chapel stands");
        PaintAt(DesertMapGen.TileOf(tower.CentreX), DesertMapGen.TileOf(tower.CentreZ), a);
        Check("MAP_TOWER_SHOWS", Dark(a) >= 40, Dark(a) + " ink pixels where the landmark tower stands");
        // a dungeon is the only red on the paper: an arch with its bars, 11 x 11 pixels (the first one is always near the stairs)
        var dungeon = DesertWorld.FirstDungeon();
        PaintAt(DesertMapGen.TileOf(dungeon.CentreX), DesertMapGen.TileOf(dungeon.CentreZ), a);
        int red = 0;
        for (int k = 0; k < a.Length; k += 4) if (a[k] > 130 && a[k + 1] < 50 && a[k + 2] < 50) red++;
        Check("MAP_DUNGEON_IS_RED", red >= 30, red + " red pixels in the tile of the first dungeon (the whole glyph is 85, and a tile can hold only part of it)");
        PaintAt(DesertMapGen.TileOf(tower.CentreX), DesertMapGen.TileOf(tower.CentreZ), a);
        int towerRed = 0;
        for (int k = 0; k < a.Length; k += 4) if (a[k] > 130 && a[k + 1] < 50 && a[k + 2] < 50) towerRed++;
        Check("MAP_ONLY_DUNGEONS_ARE_RED", towerRed == 0, towerRed + " red pixels where the landmark tower stands (a tower is ink, never red)");
        // the sand away from everything: no ink at all, only paper and contour lines
        PaintAt(40, 40, a);
        Check("MAP_BARE_SAND_HAS_NO_INK", Dark(a) == 0 || list.Count > 0, "far sand: " + Dark(a) + " ink pixels, " + list.Count + " sites near");
        // with the flying island nothing of the cathedral stays on the sand: no stone, no golden stairs, no golden circle around it
        PaintAt(0, 0, a, false); PaintAt(0, -1, b, false);
        int left = Stone(a), goldLeft = Golden(a) + Golden(b);
        Check("MAP_NO_CATHEDRAL_ON_THE_SAND_WITH_THE_ISLAND", left < 10 && goldLeft < 5, $"{left} pale stone pixels and {goldLeft} golden ones where the cathedral stood, with the island");
        IslandCard();
    }

    /// <summary>The card of the flying island: transparent around, the plateau with its rim and golden sanctuary, the cathedral, the jetty through the rim, the knot of the rope and the shadow.</summary>
    static void IslandCard()
    {
        int w = DesertMapGen.CardW, h = DesertMapGen.CardH;
        var a = new byte[w * h * 4]; var b = new byte[w * h * 4];
        DesertMapGen.PaintIsland(a); DesertMapGen.PaintIsland(b);
        Check("MAP_CARD_IS_DETERMINISTIC", a.AsSpan().SequenceEqual(b), w + " x " + h + " pixels, the same twice");
        int At(float x, float z) => ((int)Math.Floor((z - DesertMapGen.CardZ0) / DesertMapGen.Mpp) * w + (int)Math.Floor((x - DesertMapGen.CardX0) / DesertMapGen.Mpp)) * 4;
        string Px(int o) => $"({a[o]},{a[o + 1]},{a[o + 2]},{a[o + 3]})";
        Check("MAP_CARD_IS_CLEAR_AROUND", a[3] == 0 && a[(w - 1) * 4 + 3] == 0 && a[(h - 1) * w * 4 + 3] == 0 && a[w * h * 4 - 1] == 0 && a[At(-35f, 40f) + 3] == 0, "the corners and the west of the island let the paper through");
        int deck = At(-20f, 40f), rim = At(-5f, -33f);
        Check("MAP_CARD_PLATEAU", a[deck + 3] == 255 && a[deck] > 190 && a[deck + 2] > 130 && a[rim + 3] == 255 && a[rim] < 70, "the deck is pale paper " + Px(deck) + " with an inked rim " + Px(rim));
        int stone = 0, gold = 0, edge = 0;
        for (int k = 0; k < a.Length; k += 4)
        {
            if (a[k + 3] != 255) continue;
            if (Math.Abs(a[k] - 214) <= 4 && Math.Abs(a[k + 1] - 207) <= 4 && Math.Abs(a[k + 2] - 189) <= 4) stone++;
            if (Math.Abs(a[k] - 237) <= 4 && Math.Abs(a[k + 1] - 189) <= 4 && Math.Abs(a[k + 2] - 77) <= 4) gold++;
            if (a[k] < 70 && a[k + 1] < 50) edge++;
        }
        Check("MAP_CARD_HAS_THE_CATHEDRAL", stone >= 150 && edge >= 100, $"{stone} pale stone pixels, {edge} of ink");
        int knot = At(DesertIsland.RopeX, DesertIsland.RopeZ);
        Check("MAP_CARD_GOLD", gold >= 60 && Math.Abs(a[knot] - 237) <= 4 && a[knot + 3] == 255, $"{gold} golden pixels (the sanctuary's dashes and the knot of the rope), the knot {Px(knot)}");
        bool planks(float x, float z) { int o = At(x, z); return a[o + 3] == 255 && a[o] > 95 && a[o] < 135 && a[o + 1] < 95 && a[o + 2] < 65; }
        Check("MAP_CARD_JETTY", planks(17f, -41f) && planks(17f, -33f) && planks(19f, -45f), "planks from the rim to the knot at its end " + Px(At(17f, -41f)) + " " + Px(At(17f, -33f)) + " " + Px(At(19f, -45f)));
        int shadow = At(84f, 40f);
        Check("MAP_CARD_CASTS_A_SHADOW", a[shadow + 3] > 40 && a[shadow + 3] < 130, "the shadow east of the island " + Px(shadow));
    }

    /// <summary>--island-card out.ppm: the card of the flying island laid on the paper colour, north up, to look at it without Unity.</summary>
    static int CardPicture(string path)
    {
        int w = DesertMapGen.CardW, h = DesertMapGen.CardH;
        var a = new byte[w * h * 4];
        DesertMapGen.PaintIsland(a);
        var img = new byte[w * h * 3];
        int[] paper = { 230, 207, 158 };
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                int s = (j * w + i) * 4, o = ((h - 1 - j) * w + i) * 3;
                for (int c = 0; c < 3; c++) img[o + c] = (byte)((a[s + c] * a[s + 3] + paper[c] * (255 - a[s + 3])) / 255);
            }
        using (var f = System.IO.File.Create(path))
        {
            var head = System.Text.Encoding.ASCII.GetBytes("P6\n" + w + " " + h + "\n255\n");
            f.Write(head, 0, head.Length); f.Write(img, 0, img.Length);
        }
        Console.WriteLine($"{path}: {w}x{h} px");
        return 0;
    }

    // ------------------------------------------------------------------ noise
    static void Noise()
    {
        bool same = true, range = true;
        for (int i = 0; i < 2000; i++)
        {
            float x = i * 3.17f - 1000f, z = i * 1.91f + 55f;
            float a = DesertNoise.Fbm(x, z, 7), b = DesertNoise.Fbm(x, z, 7);
            if (a != b) same = false;
            if (a < 0f || a >= 1f || DesertNoise.Ridged(x, z, 3) < 0f || DesertNoise.Ridged(x, z, 3) > 1f || DesertNoise.Value(x, z, 1) < 0f || DesertNoise.Value(x, z, 1) >= 1f) range = false;
        }
        Check("NOISE_DETERMINISTIC", same, "same seed, same value");
        Check("NOISE_RANGE", range, "fbm, ridged and value stay inside their ranges");
        int below = 0;
        for (int i = 0; i < 4000; i++) if (DesertNoise.Hash01(i, -i * 7, 5) < 0.5f) below++;
        Check("NOISE_HASH_BALANCED", below > 1850 && below < 2150, below + " of 4000 under one half");
    }

    // ------------------------------------------------------------------ clock
    static void Clock()
    {
        var start = DesertClock.Evaluate(DesertClock.StartHour);
        var noon = DesertClock.Evaluate(12f);
        var midnight = DesertClock.Evaluate(0f);
        Check("CLOCK_STARTS_IN_DAYLIGHT", start.daylight > 0.55f && start.sunHeight > 0.1f, $"07:00 daylight {start.daylight:F2}, sun height {start.sunHeight:F2}");
        Check("CLOCK_NOON_HIGHEST", noon.sunHeight > start.sunHeight && noon.sunHeight > 0.9f, $"noon sun height {noon.sunHeight:F2}");
        Check("CLOCK_MIDNIGHT_DARK", midnight.daylight < 0.01f && midnight.night > 0.95f && midnight.stars > 0.9f && midnight.moonY > 0.5f, $"midnight daylight {midnight.daylight:F2} stars {midnight.stars:F2}");
        Check("CLOCK_SUN_AND_MOON_OPPOSITE", Math.Abs(noon.sunY + noon.moonY) < 1e-5f && Math.Abs(noon.sunX + noon.moonX) < 1e-5f, "the moon is always opposite the sun");
        bool unit = true, monotone = true;
        float prev = -2f;
        for (float h = 0f; h < 24f; h += 0.25f)
        {
            var s = DesertClock.Evaluate(h);
            float len = (float)Math.Sqrt(s.sunX * s.sunX + s.sunY * s.sunY + s.sunZ * s.sunZ);
            if (Math.Abs(len - 1f) > 1e-3f) unit = false;
            if (h >= 6f && h <= 12f) { if (s.sunHeight < prev - 1e-4f) monotone = false; prev = s.sunHeight; }
        }
        Check("CLOCK_SUN_DIRECTION_UNIT", unit, "the sun direction is a unit vector all day");
        Check("CLOCK_SUN_RISES_UNTIL_NOON", monotone, "sun height only grows from 06:00 to 12:00");
        var dawn = DesertClock.Evaluate(6.2f);
        Check("CLOCK_DAWN_IS_ORANGE", dawn.sunColor.r > dawn.sunColor.b * 1.6f, $"dawn sun colour {dawn.sunColor.r:F2}/{dawn.sunColor.g:F2}/{dawn.sunColor.b:F2}");
        var clock = new DesertClock();
        for (int i = 0; i < 1200; i++) clock.Advance(1f);
        Check("CLOCK_FULL_DAY_LENGTH", clock.day == 1 && Math.Abs(clock.hour - DesertClock.StartHour) < 0.05f, $"after {DesertClock.DaySeconds}s: day {clock.day}, hour {clock.hour:F2}");
    }

    // ------------------------------------------------------------------ ground
    static void Lakes()
    {
        int failures = 0;
        float shallowestVariation = float.PositiveInfinity;
        for (int seed = 960; seed < 1040; seed++)
        {
            DesertWorld.Reset(seed);
            if (DesertWorld.Lakes.Count != 2) failures++;
            foreach (var lake in DesertWorld.Lakes)
            {
                float shortest = float.PositiveInfinity, longest = 0f;
                if (!DesertWorld.LakeAt(lake.X, lake.Z, out _, out float depth) || depth < 7.5f) failures++;
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * (float)(Math.PI / 6);
                    var shore = lake.PointAt(angle, 1f);
                    float dx = (shore.x - lake.X) / lake.RadiusX, dz = (shore.z - lake.Z) / lake.RadiusZ;
                    float reach = (float)Math.Sqrt(dx * dx + dz * dz);
                    shortest = Math.Min(shortest, reach);
                    longest = Math.Max(longest, reach);
                    var outside = lake.PointAt(angle, 1.08f);
                    var inside = lake.PointAt(angle, 0.75f);
                    if (Math.Abs(DesertWorld.Height(shore.x, shore.z) - lake.Surface) > 0.01f ||
                        DesertWorld.Height(outside.x, outside.z) <= lake.Surface ||
                        DesertWorld.LakeAt(outside.x, outside.z, out _, out _) ||
                        !DesertWorld.LakeAt(inside.x, inside.z, out _, out depth) ||
                        Math.Abs(DesertWorld.Height(inside.x, inside.z) + depth - lake.Surface) > 0.01f)
                        failures++;
                }
                shallowestVariation = Math.Min(shallowestVariation, longest - shortest);
            }
        }
        Check("LAKES_SHARE_A_WALKABLE_SHORE_WITH_TERRAIN", failures == 0, $"{failures} mismatches across 80 seeds");
        Check("LAKES_HAVE_COVES_AND_HEADLANDS", shallowestVariation > 0.24f, $"minimum variation in normalized shore reach {shallowestVariation:F2}");
    }

    static void Ground()
    {
        DesertWorld.Reset(12345);
        float maxFlat = 0f;
        for (float x = -50f; x <= 90f; x += 7f)
            for (float z = -60f; z <= 12f; z += 6f)
                if (DesertWorld.DistToCathedral(x, z) < 30f) maxFlat = Math.Max(maxFlat, Math.Abs(DesertWorld.Height(x, z) - DesertWorld.GroundY));
        Check("GROUND_FLAT_AROUND_CATHEDRAL", maxFlat < 0.001f, $"largest deviation {maxFlat:F4} m within 30 m of the cathedral");
        // the same seed gives the same ground; another seed does not
        float a = DesertWorld.Height(1234.5f, -987.6f);
        DesertWorld.Reset(12345);
        float b = DesertWorld.Height(1234.5f, -987.6f);
        DesertWorld.Reset(999);
        float c = DesertWorld.Height(1234.5f, -987.6f);
        Check("GROUND_DETERMINISTIC", a == b && a != c, $"{a:F2} {b:F2} / other seed {c:F2}");
        DesertWorld.Reset(12345);
        // slopes on a 2 m grid, away from the sites' own pads: the sand must be walkable almost everywhere
        float worst = 0f, tall = float.MinValue, low = float.MaxValue;
        int steep = 0, n = 0;
        for (float x = -1500f; x <= 1500f; x += 31.3f)
            for (float z = -1500f; z <= 1500f; z += 29.7f)
            {
                float h0 = DesertWorld.Height(x, z), hx = DesertWorld.Height(x + 2f, z), hz = DesertWorld.Height(x, z + 2f);
                float slope = Math.Max(Math.Abs(hx - h0), Math.Abs(hz - h0)) / 2f;
                worst = Math.Max(worst, slope); tall = Math.Max(tall, h0);
                if (!DesertWorld.LakeAt(x, z, out _, out _)) low = Math.Min(low, h0);
                if (slope > 0.9f) steep++;
                n++;
            }
        Check("DRY_GROUND_NOT_BELOW_SEA", low >= DesertWorld.GroundY - 0.2f, $"lowest dry point {low:F2} m (sea level {DesertWorld.GroundY} m)");
        Check("GROUND_MOSTLY_WALKABLE", steep < n * 0.02f, $"{steep} of {n} samples steeper than 42 degrees (worst {Math.Atan(worst) * 57.3f:F0} deg), highest {tall:F1} m");
        // Compare exposed dunes near the cathedral with the dune fields in the southern desert.
        float nearMax = 0f, farMax = 0f;
        for (float x = -410f; x <= 410f; x += 13f)
            for (float z = -410f; z <= 410f; z += 13f)
                if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert >= 0.999f)
                    nearMax = Math.Max(nearMax, DesertWorld.Raw(x, z) - DesertWorld.Buttes(x, z) - DesertWorld.GroundY);
        for (float x = -2100f; x <= 2100f; x += 23f)
            for (float z = -9000f; z <= -5000f; z += 27f)
                if (DesertWorld.RegionWeight(Region.Dunes, x, z) >= 0.99f)
                    farMax = Math.Max(farMax, DesertWorld.Raw(x, z) - DesertWorld.Buttes(x, z) - DesertWorld.GroundY);
        Check("GROUND_DUNES_GROW_WITH_DISTANCE", farMax > nearMax * 1.2f, $"{nearMax:F1} m near, {farMax:F1} m far");
        // the dunes have a long gentle windward face and a steep slip face: along the wind (u) the sand rises slowly and falls fast
        double up = 0, down = 0; int nu = 0, nd = 0, cliffs = 0, badSamples = 0;
        for (float x = -7000f; x <= 7000f; x += 41.3f)
            for (float z = -7000f; z <= 7000f; z += 43.7f)
            {
                if (DesertWorld.DistToCathedral(x, z) < 500f) continue;
                if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert < 0.99f) continue;
                if (DesertWorld.RegionWeight(Region.Dunes, x, z) > 0.99f)
                {
                    float s0 = (DesertWorld.Height(x + 2.2f, z + 1.25f) - DesertWorld.Height(x - 2.2f, z - 1.25f)) / 5.06f;       // along the wind (0.87, 0.5)
                    if (s0 > 0.04f) { up += s0; nu++; } else if (s0 < -0.04f) { down -= s0; nd++; }
                }
                if (DesertWorld.RegionWeight(Region.Badlands, x, z) > 0.99f)
                {
                    badSamples++;
                    float g = Math.Max(Math.Abs(DesertWorld.Height(x + 2f, z) - DesertWorld.Height(x, z)), Math.Abs(DesertWorld.Height(x, z + 2f) - DesertWorld.Height(x, z))) / 2f;
                    if (g > 1.0f) cliffs++;
                }
            }
        double meanUp = nu > 0 ? up / nu : 0, meanDown = nd > 0 ? down / nd : 0;
        Check("GROUND_DUNES_HAVE_SLIP_FACES", nu > 200 && nd > 200 && meanDown > meanUp * 1.25, $"along the wind the sand rises at {meanUp:F2} on average ({nu} samples) and falls at {meanDown:F2} ({nd} samples): {(meanUp > 0 ? meanDown / meanUp : 0):F2} times steeper");
        Check("GROUND_BADLANDS_HAVE_CLIFFS", badSamples > 1000 && cliffs >= 8 && cliffs < badSamples * 0.15, $"{cliffs} of {badSamples} badlands samples are steeper than 45 degrees (walls of mesas, not most of the land)");

        // the brine on the salt flats: a film of water in lakes, only in the middle of the flats, riding on the top fifth of the vertex alpha
        DesertWorld.Reset(12345);
        int flats = 0, flooded = 0, stray = 0, badAlpha = 0, badDecode = 0, brineSamples = 0;
        for (float x = -9000f; x <= 9000f; x += 31.1f)
            for (float z = -9000f; z <= 9000f; z += 36.3f)
            {
                float bn = DesertWorld.Brine(x, z), sw = DesertWorld.RegionWeight(Region.Salt, x, z);
                if (bn > 0f && sw < 0.9f) stray++;
                if (sw > 0.99f && DesertBiomes.At(x, z, DesertWorld.Seed).Desert > 0.99f) { flats++; if (bn > 0.5f) flooded++; }
                DesertWorld.TintAt(x, z, out _, out _, out _, out float td);
                float al = DesertWorld.BrineAlpha(x, z, td);
                if (bn <= 0f) { if (Math.Abs(al - td) > 1e-6f) badAlpha++; }
                else
                {
                    brineSamples++;
                    if (al < 0.8f || al > 1.0001f) badAlpha++;
                    if (sw > 0.99f && Math.Abs((al - 0.8f) * 5f - bn) > 0.01f) badDecode++;
                }
            }
        Check("BRINE_ONLY_IN_THE_FLATS", stray == 0 && brineSamples > 500, $"{stray} samples with water where the flats are less than 90 % of the ground, {brineSamples} samples with water in all");
        Check("BRINE_COVERS_ABOUT_A_THIRD_OF_THE_FLATS", flats > 2000 && flooded > flats * 0.15f && flooded < flats * 0.40f, $"{flooded} of {flats} samples in the middle of the flats are more than half under water ({100.0 * flooded / Math.Max(1, flats):F0} %)");
        Check("BRINE_RIDES_ON_THE_TINT_ALPHA", badAlpha == 0 && badDecode == 0, $"{badAlpha} vertices whose alpha does not say what the water does (dry ones keep the region's alpha, wet ones sit between 0.8 and 1), {badDecode} where the shader would decode another depth");
        // the same seed gives the same lakes, whenever and in whatever order they are asked for (a worker thread makes the sand)
        int moved = 0;
        var wet = new List<(float x, float z, float b)>();
        for (float x = -9000f; x <= 9000f && wet.Count < 40; x += 211f)
            for (float z = -9000f; z <= 9000f && wet.Count < 40; z += 233f)
            {
                float bn = DesertWorld.Brine(x, z);
                if (bn > 0.5f) wet.Add((x, z, bn));
            }
        DesertWorld.Reset(999);
        DesertWorld.Reset(12345);
        for (int k = wet.Count - 1; k >= 0; k--) if (DesertWorld.Brine(wet[k].x, wet[k].z) != wet[k].b) moved++;
        Check("BRINE_DETERMINISTIC", wet.Count >= 10 && moved == 0, $"{wet.Count} wet places asked again after another seed and a reset, in reverse order: {moved} changed");
    }

    static void Biomes()
    {
        bool reachable = true, smooth = true;
        float smallestRidge = float.PositiveInfinity, smallestMeadow = float.PositiveInfinity;
        foreach (int seed in new[] { 1, 84, 1000, 1017, 431792, -3 })
        {
            DesertWorld.Reset(seed);
            foreach (Biome kind in Enum.GetValues(typeof(Biome)))
            {
                var (x, z) = DesertBiomes.Landmark(kind);
                reachable &= DesertBiomes.At(x, z, seed).Dominant == kind;
                if (kind == Biome.Desert) continue;
                BiomeMix previous = default;
                for (int i = 0; i <= 100; i++)
                {
                    float t = i / 100f;
                    var now = DesertBiomes.At(x * t, z * t, seed);
                    float sum = now.Desert + now.Forest + now.Meadow + now.Ice;
                    smooth &= Math.Abs(1f - sum) < 0.0001f && Math.Abs(now.Desert - previous.Desert) < 0.12f &&
                        Math.Abs(now.Forest - previous.Forest) < 0.12f && Math.Abs(now.Ice - previous.Ice) < 0.12f &&
                        Math.Abs(now.Meadow - previous.Meadow) < 0.12f;
                    previous = now;
                }
            }
            foreach (var lake in DesertWorld.Lakes)
                reachable &= DesertBiomes.At(lake.X, lake.Z, seed).Dominant == Biome.Desert;
            var (iceX, iceZ) = DesertBiomes.Landmark(Biome.Ice);
            float iceFloor = DesertWorld.Raw(iceX, iceZ), peak = iceFloor;
            for (float z = 1080f; z <= 1400f; z += 22f)
                for (float x = -155f; x <= 270f; x += 24f)
                    peak = Math.Max(peak, DesertWorld.Raw(x, z));
            smallestRidge = Math.Min(smallestRidge, peak - iceFloor);
            float meadowLow = float.PositiveInfinity, meadowHigh = float.NegativeInfinity;
            for (float x = -1000f; x < -620f; x += 23f)
                for (float z = -130f; z <= 290f; z += 28f)
                {
                    float h = DesertWorld.Raw(x, z);
                    meadowLow = Math.Min(meadowLow, h);
                    meadowHigh = Math.Max(meadowHigh, h);
                }
            smallestMeadow = Math.Min(smallestMeadow, meadowHigh - meadowLow);
        }
        Check("BIOMES_REACHABLE_AND_CATHEDRAL_STAYS_DESERT", reachable, "all four landmark climates and both desert lakes on six seeds");
        Check("BIOME_BOUNDARIES_BLEND", smooth, "weights stay normalized and continuous along three routes from the cathedral");
        Check("BIOMES_HAVE_LANDMARK_RELIEF", smallestRidge > 20f && smallestMeadow > 10f,
            $"at least {smallestRidge:F1} m from the icefield to the ridge and {smallestMeadow:F1} m from meadow valleys to hilltops on all six seeds");

        DesertWorld.Reset(1000);
        var groups = new Dictionary<Biome, int[]>();
        var props = new List<PropItem>();
        foreach (Biome kind in new[] { Biome.Forest, Biome.Ice, Biome.Meadow })
        {
            var (x, z) = DesertBiomes.Landmark(kind);
            int cx = (int)Math.Floor(x / DesertScatterGen.Chunk), cz = (int)Math.Floor(z / DesertScatterGen.Chunk);
            var tally = groups[kind] = new int[(int)Prop.Count];
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    DesertScatterGen.Build(cx + dx, cz + dz, props);
                    foreach (var prop in props) tally[prop.kind]++;
                }
        }
        int trees = groups[Biome.Forest][(int)Prop.Broadleaf] + groups[Biome.Forest][(int)Prop.Fir];
        int ferns = groups[Biome.Forest][(int)Prop.ForestFern];
        int frosted = groups[Biome.Ice][(int)Prop.FrostFir], glaciers = groups[Biome.Ice][(int)Prop.GlacierShard];
        int meadows = groups[Biome.Meadow][(int)Prop.MeadowGrass], flowers = groups[Biome.Meadow][(int)Prop.Wildflowers];
        Check("BIOMES_HAVE_DISTINCT_SCENERY", trees >= 90 && ferns >= 45 && frosted >= 12 && glaciers >= 12 && meadows >= 220 && flowers >= 90,
            $"{trees} woodland trees, {ferns} fern patches, {frosted} snowy trees, {glaciers} glacial rocks, {meadows} grass patches and {flowers} flower patches");
        var forest = DesertTerrainGen.Build(11, 2, 4f, null);
        var next = DesertTerrainGen.Build(12, 2, 4f, null);
        bool seam = true;
        for (int row = 0; row < 17; row++)
            for (int channel = 0; channel < 4; channel++)
                seam &= forest.biome[(row * 17 + 16) * 4 + channel] == next.biome[row * 17 * 4 + channel];
        Check("BIOME_TERRAIN_BORDERS_MATCH", seam && forest.biome[0] > 180, "vertex climate channels meet without seams on adjacent chunks");
    }

    // ------------------------------------------------------------------ the sand mesh
    /// <summary>Area of the chunk seen from above (m2), and whether every triangle faces the way it should: the sand up, the skirts outwards.</summary>
    static double Projected(ChunkData d, out bool facing, out bool unitNormals)
    {
        double area = 0; facing = true; unitNormals = true;
        float mid = DesertTerrainGen.ChunkSize * 0.5f;
        for (int t = 0; t < d.tris.Length; t += 3)
        {
            int i0 = d.tris[t] * 3, i1 = d.tris[t + 1] * 3, i2 = d.tris[t + 2] * 3;
            double ux = d.pos[i1] - d.pos[i0], uy = d.pos[i1 + 1] - d.pos[i0 + 1], uz = d.pos[i1 + 2] - d.pos[i0 + 2];
            double vx = d.pos[i2] - d.pos[i0], vy = d.pos[i2 + 1] - d.pos[i0 + 1], vz = d.pos[i2 + 2] - d.pos[i0 + 2];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            area += Math.Abs(ny) * 0.5;      // the shadow of the triangle on the ground (ny is twice its area when seen from above)
            if (Math.Abs(ny) > 1e-9)
            {
                if (ny < 0) facing = false;
            }
            else if (Math.Abs(nx) + Math.Abs(nz) > 1e-9)
            {
                double cx = (d.pos[i0] + d.pos[i1] + d.pos[i2]) / 3.0 - mid, cz = (d.pos[i0 + 2] + d.pos[i1 + 2] + d.pos[i2 + 2]) / 3.0 - mid;
                if (nx * cx + nz * cz <= 0) facing = false;
            }
        }
        for (int v = 0; v < d.vertexCount; v++)
        {
            double len = Math.Sqrt(d.nrm[v * 3] * d.nrm[v * 3] + d.nrm[v * 3 + 1] * d.nrm[v * 3 + 1] + d.nrm[v * 3 + 2] * d.nrm[v * 3 + 2]);
            if (Math.Abs(len - 1.0) > 1e-3) unitNormals = false;
        }
        return area;
    }

    static void Terrain()
    {
        DesertWorld.Reset(20261118);
        var cuts = new List<float> { 13.37f, 20.01f, 20.2f, 63.9f, -5f, 70f };
        var ax = DesertTerrainGen.Axis(0f, 64f, 2f, cuts);
        float minGap = float.MaxValue;
        for (int i = 1; i < ax.Length; i++) minGap = Math.Min(minGap, ax[i] - ax[i - 1]);
        bool hits = ax[0] == 0f && ax[ax.Length - 1] == 64f;
        foreach (float c in new[] { 13.37f, 20.01f, 20.2f, 63.9f }) hits &= Array.IndexOf(ax, c) >= 0;
        Check("TERRAIN_AXIS_KEEPS_THE_EDGES_AND_THE_CUTS", hits && minGap >= 0.05f, $"{ax.Length} lines, narrowest gap {minGap:F2} m, both ends and the four cuts are lines");

        // a plain chunk covers its whole square
        var plain = DesertTerrainGen.Build(3, -2, 4f, null);
        double flat = Projected(plain, out bool plainFacing, out bool plainUnit);
        Check("TERRAIN_CHUNK_COVERS_THE_SQUARE", Math.Abs(flat - 4096.0) < 0.01, $"{flat:F3} m2 of 4096");
        Check("TERRAIN_FACES_AND_NORMALS", plainFacing && plainUnit, "the sand faces up, the skirts face out, every normal is a unit vector");

        // a catacomb's well is cut out exactly: the missing area is the hole's, whatever the step and wherever the chunk border runs
        int wells = 0, chunks = 0, bad = 0; double worst = 0; string first = "";
        for (int cx = -14; cx <= 14; cx++)
            for (int cz = -14; cz <= 14; cz++)
            {
                var s = DesertWorld.SiteOf(cx, cz);
                if (s == null || !s.WellRect(out var r)) continue;
                wells++;
                int px = (int)Math.Floor((r.x0 + r.x1) * 0.5f / DesertTerrainGen.ChunkSize), pz = (int)Math.Floor((r.z0 + r.z1) * 0.5f / DesertTerrainGen.ChunkSize);
                foreach (float step in new[] { 1.5f, 4f, 8f })
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            float ox = (px + dx) * DesertTerrainGen.ChunkSize, oz = (pz + dz) * DesertTerrainGen.ChunkSize;
                            var d = DesertTerrainGen.Build(px + dx, pz + dz, step, new[] { r });
                            float lx = Math.Min(r.x1, ox + 64f) - Math.Max(r.x0, ox), lz = Math.Min(r.z1, oz + 64f) - Math.Max(r.z0, oz);
                            // a hole edge less than 1 cm inside a chunk edge gets no grid line of its own (see Axis): that hair of sand is not cut
                            float overlap = lx < 0.0105f || lz < 0.0105f ? 0f : lx * lz;
                            double got = Projected(d, out bool facing, out bool unit);
                            double err = Math.Abs(got - (4096.0 - overlap));
                            worst = Math.Max(worst, err);
                            chunks++;
                            if (err > 0.02 || !facing || !unit) { bad++; if (first.Length < 400) first += $"\n     {s} step {step} chunk ({px + dx},{pz + dz}) off by {err:F3} m2, facing {facing}, unit {unit}, hole x {r.x0:F3}..{r.x1:F3} z {r.z0:F3}..{r.z1:F3}"; }
                        }
            }
        Check("TERRAIN_WELL_CUT_EXACTLY", wells > 0 && bad == 0, wells == 0 ? "no catacomb found" : bad == 0 ? $"{wells} wells, {chunks} chunks at three steps, worst error {worst:F4} m2" : bad + " bad chunks, first: " + first);

        // ... and nothing of the chunk hangs inside it either: a well that straddles the edge of two chunks must not have the skirt of that edge across it (in the game the player of the
        // catacomb of cell (0,-2), seed 1000, stopped on the stair landing against that wall of sand). Two synthetic holes, one over an edge and one over a corner, and the real wells.
        int across = 0, wallTris = 0, wallHoles = 0; string wallFirst = "";
        void NoWall(HoleRect r, string what)
        {
            int cx0 = (int)Math.Floor(r.x0 / DesertTerrainGen.ChunkSize), cx1 = (int)Math.Floor((r.x1 - 1e-3f) / DesertTerrainGen.ChunkSize);
            int cz0 = (int)Math.Floor(r.z0 / DesertTerrainGen.ChunkSize), cz1 = (int)Math.Floor((r.z1 - 1e-3f) / DesertTerrainGen.ChunkSize);
            wallHoles++;
            if (cx1 > cx0 || cz1 > cz0) across++;
            foreach (float step in new[] { 1.5f, 4f, 8f })
                for (int px = cx0; px <= cx1; px++)
                    for (int pz = cz0; pz <= cz1; pz++)
                    {
                        var d = DesertTerrainGen.Build(px, pz, step, new[] { r });
                        float ox = px * DesertTerrainGen.ChunkSize, oz = pz * DesertTerrainGen.ChunkSize;
                        for (int t = 0; t < d.tris.Length; t += 3)
                        {
                            int a = d.tris[t] * 3, b = d.tris[t + 1] * 3, c = d.tris[t + 2] * 3;
                            float mx = ox + (d.pos[a] + d.pos[b] + d.pos[c]) / 3f, mz = oz + (d.pos[a + 2] + d.pos[b + 2] + d.pos[c + 2]) / 3f;
                            if (r.Contains(mx, mz)) { wallTris++; if (wallFirst.Length == 0) wallFirst = $"{what}, chunk ({px},{pz}) step {step}"; }
                        }
                    }
        }
        NoWall(new HoleRect(40f, -195f, 46f, -189f), "a hole over the edge z = -192");
        NoWall(new HoleRect(61f, -195f, 67f, -189f), "a hole over the corner (64, -192)");
        for (int cx = -14; cx <= 14; cx++)
            for (int cz = -14; cz <= 14; cz++)
            {
                var s = DesertWorld.SiteOf(cx, cz);
                if (s != null && s.WellRect(out var r)) NoWall(r, s.ToString());
            }
        Check("TERRAIN_NO_WALL_ACROSS_A_WELL", across >= 2 && wallTris == 0, wallTris == 0 ? $"{wallHoles} holes ({across} over a chunk edge) at three steps: no triangle of the sand or of a skirt inside any" : $"{wallTris} triangles inside a hole, first: {wallFirst}");
    }

    // ------------------------------------------------------------------ the building generator
    static void Buildings(int count)
    {
        var rng = new Random(11);
        var kinds = (BuildingKind[])Enum.GetValues(typeof(BuildingKind));
        var states = (BuildingState[])Enum.GetValues(typeof(BuildingState));
        int built = 0, faults = 0, noDoor = 0, tooBig = 0, none = 0, gaps = 0, gapStrays = 0, gapBuildings = 0, lowWholeDoors = 0;
        string firstStray = "";
        var perKind = new Dictionary<BuildingKind, int>();
        var rooms = new Dictionary<BuildingKind, int>();
        var firstFault = "";
        var giveUps = new Dictionary<string, int>();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < count; i++)
        {
            var kind = kinds[i % kinds.Length];
            var state = states[(i / kinds.Length) % states.Length];
            var p = PlanGen.Building(rng.Next(1, 1 << 28), kind, state);
            if (p == null)
            {
                none++;
                string key = kind + "/" + state + ": " + PlanGen.LastBuildingFailure;
                giveUps[key] = (giveUps.TryGetValue(key, out int g) ? g : 0) + 1;
                continue;
            }
            built++;
            OpenRoomCensus(p, kind + "/" + state);
            perKind[kind] = (perKind.TryGetValue(kind, out int c) ? c : 0) + 1;
            rooms[kind] = (rooms.TryGetValue(kind, out int r0) ? r0 : 0) + p.rooms.Count;
            string why = PlanGen.BuildingFault(p);
            if (why != null) { faults++; if (firstFault.Length == 0) firstFault = kind + "/" + state + ": " + why; }
            bool door = false;
            foreach (var o in p.openings) if (o.b < 0 && o.sill < 0.01f && !o.oneSided) door = true;
            if (!door) noDoor++;
            // a floor-level opening lower than a person (Opening.Gap) is a doorway whose lintel a lowered wall took away: its head is that wall and a room of it crumbled.
            // Anything else low would be closed from above by a soffit, which the navmesh agent (1.9 m) cannot pass.
            int gapsHere = 0;
            foreach (var o in p.openings)
            {
                if (o.sill >= 0.01f || o.style == OpenStyle.Passaggio || o.style == OpenStyle.Ascensore || o.top >= Opening.WalkTop) continue;
                gapsHere++;
                float hMax = p.rooms[o.a].wallH; bool crumbled = p.rooms[o.a].crumble;
                if (o.b >= 0) { hMax = Math.Min(hMax, p.rooms[o.b].wallH); crumbled |= p.rooms[o.b].crumble; }
                if (!o.Gap || !crumbled || Math.Abs(o.top - hMax) > 0.002f)
                {
                    gapStrays++;
                    if (firstStray.Length == 0) firstStray = $"{kind}/{state}: opening {o.a}-{o.b} head {o.top:F2} m, wall {hMax:F2} m, crumbled {crumbled}";
                }
            }
            gaps += gapsHere;
            if (gapsHere > 0) gapBuildings++;
            if (state == BuildingState.Intact) lowWholeDoors += gapsHere;
            if (p.maxX - p.minX > PlanGen.BuildingSpan || p.maxZ - p.minZ > PlanGen.BuildingSpan) tooBig++;
            // every rotation and mirror keeps the plan valid
            var turned = PlanGen.Place(p, i % 4, i % 2 == 0, 40, -60);
            if (PlanGen.BuildingFault(turned) != null) faults++;
        }
        sw.Stop();
        Check("BUILDING_GENERATOR_FINDS_PLANS", none <= count / 25, $"{built} plans out of {count} ({none} gave up) in {sw.ElapsedMilliseconds} ms");
        Check("BUILDING_PLANS_VALID", faults == 0, faults == 0 ? "every plan passes BuildingFault, also turned and mirrored" : faults + " faults, first: " + firstFault);
        Check("BUILDING_HAS_A_DOOR_TO_THE_SAND", noDoor == 0, noDoor + " buildings without an entrance");
        Check("BUILDING_FITS_THE_CELL", tooBig == 0, tooBig + " buildings wider than " + PlanGen.BuildingSpan + " dm");
        Check("BUILDING_LOW_DOORWAYS_ARE_GAPS", gaps > 50 && gapStrays == 0 && lowWholeDoors == 0,
              gapStrays == 0 ? $"{gaps} doorways lower than {Opening.WalkTop} m in {gapBuildings} buildings, every one is a lintel-less gap cut down to a crumbled wall ({lowWholeDoors} in whole buildings)" : $"{gapStrays} low doorways that are not gaps, first: {firstStray}");
        foreach (var kv in giveUps) Console.WriteLine($"     gave up {kv.Value,3}x  {kv.Key}");
        foreach (var k in kinds)
            if (perKind.TryGetValue(k, out int n)) Console.WriteLine($"     {k,-10} {n,4} plans, {rooms[k] / (float)n:F1} rooms on average");
        // a ruin has fewer roofs than a whole building, a split one is wider than the same wing whole
        int roofsIntact = 0, roofsRuin = 0, total = 0;
        for (int i = 0; i < 80; i++)
        {
            var a = PlanGen.Building(1000 + i, BuildingKind.Albergo, BuildingState.Intact);
            var b = PlanGen.Building(1000 + i, BuildingKind.Albergo, BuildingState.Collapse);
            if (a == null || b == null) continue;
            total++;
            roofsIntact += a.rooms.FindAll(r => r.ruined).Count * 100 / Math.Max(1, a.rooms.Count);
            roofsRuin += b.rooms.FindAll(r => r.ruined).Count * 100 / Math.Max(1, b.rooms.Count);
        }
        Check("BUILDING_COLLAPSE_LOSES_ROOFS", total > 0 && roofsRuin > roofsIntact + total * 30, $"{(total > 0 ? roofsIntact / total : 0)}% roofless whole, {(total > 0 ? roofsRuin / total : 0)}% collapsing");
        int splitApart = 0, splitTotal = 0, wholeApart = 0;
        foreach (var kind in new[] { BuildingKind.Albergo, BuildingKind.Chiesa, BuildingKind.Complesso, BuildingKind.Teatro, BuildingKind.Sanatorio })
            for (int i = 0; i < 24; i++)
            {
                var whole = PlanGen.Building(2000 + i, kind, BuildingState.Intact);
                var split = PlanGen.Building(2000 + i, kind, BuildingState.Split);
                if (whole == null || split == null) continue;
                splitTotal++;
                if (Components(split) > 1) splitApart++;
                if (Components(whole) > 1) wholeApart++;
            }
        Check("BUILDING_SPLIT_DRIFTS_APART", splitTotal > 0 && splitApart > splitTotal * 0.6f && wholeApart == 0, $"{splitApart} of {splitTotal} split buildings are in separate pieces ({wholeApart} whole ones are)");
    }

    /// <summary>How many pieces a plan is made of, joining the rooms that share a stretch of wall.</summary>
    static int Components(Plan p)
    {
        var parent = new int[p.rooms.Count];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
        foreach (var room in p.rooms)
            foreach (Side s in new[] { Side.S, Side.N, Side.W, Side.E })
                foreach (var seg in p.Segments(room, s))
                    if (seg.other >= 0) parent[Find(room.id)] = Find(seg.other);
        int n = 0;
        for (int i = 0; i < parent.Length; i++) if (Find(i) == i) n++;
        return n;
    }

    // ------------------------------------------------------------------ the stacks
    static void Stacks(int count)
    {
        int bad = 0, flags = 0, align = 0, unreachable = 0, noEntrance = 0, noBoss = 0, balconies = 0, tallWindows = 0, entryWindows = 0;
        string first = "";
        var rng = new Random(5);
        for (int i = 0; i < count; i++)
        {
            int levels = 2 + i % 13;
            bool church = i % 3 == 0;
            var theme = i % 2 == 0 ? Theme.Albergo : Theme.Sanatorio;
            bool tower = i % 4 != 3;
            int entrance = tower ? 0 : levels - 1, boss = tower ? -1 : 0;      // a tower has no boss level (what is rare is found on its floors)
            int seed = rng.Next(1, 1 << 28);
            Plan stairAt = null;
            for (int l = 0; l < levels; l++)
            {
                var p = PlanGen.StackLevel(seed, l, levels, entrance, boss, theme, church, false);
                OpenRoomCensus(p, $"stack {i} level {l}");
                string why = PlanGen.BuildingFault(p);
                if (why != null) { bad++; if (first.Length == 0) first = why; }
                var stair = PlanGen.StairRoom(p);
                if (stair.noFloor != (l > 0) || stair.noCeil != (tower || l < levels - 1)) flags++;
                var wing = p.rooms[PlanGen.StackRooms - 1];
                int doors = p.openings.FindAll(o => o.a == wing.id && o.b < 0 && !o.alongX && o.sill < 0.01f &&
                    o.line == wing.x1 && o.center == PlanGen.TowerBalconyCenter(wing) && o.noGlass).Count;
                if (doors != (tower && l > 0 ? 1 : 0)) balconies++;
                if (p.openings.Exists(o => o.b < 0 && o.sill > 0.01f && o.top >= p.rooms[o.a].wallH)) tallWindows++;
                int openWindows = p.openings.FindAll(o => o.b < 0 && o.sill == PlanGen.TowerEntrySill && o.noGlass &&
                    o.width >= 16 && o.top - o.sill > 1.5f).Count;
                if (openWindows != (tower ? 3 : 0)) entryWindows++;
                if (stair.x0 != 0 || stair.z0 != 0 || stair.W != PlanGen.StairW || stair.D != PlanGen.StairD) align++;
                if (stairAt != null && (stairAt.rooms[0].x0 != stair.x0 || stairAt.rooms[0].z0 != stair.z0)) align++;
                stairAt = p;
                var hops = p.Hops(0);
                foreach (int h in hops) if (h < 0) { unreachable++; break; }
                bool door = false;
                foreach (var o in p.openings) if (o.b < 0 && o.sill < 0.01f && o.a == 1) door = true;
                if (l == entrance && !door) noEntrance++;
                if ((l == boss) != (PlanGen.HallRoom(p).type == RoomType.Boss)) noBoss++;
            }
        }
        Check("STACK_LEVELS_VALID", bad == 0, bad == 0 ? "every level passes BuildingFault" : bad + " faults, first: " + first);
        Check("STACK_STAIR_ROOM_FLAGS", flags == 0, "stair wells are open between levels and through the tower roof");
        Check("TOWER_BALCONY_DOORS", balconies == 0, "one exterior doorway per upper tower floor");
        Check("STACK_WINDOWS_BELOW_ROOF", tallWindows == 0, "every window stays below the top of its level");
        Check("TOWER_ENTRY_WINDOWS", entryWindows == 0, "three glassless entrances per tower floor");
        Check("STACK_STAIR_ROOM_ALIGNED", align == 0, "the stair room is at the same place and size on every level");
        Check("STACK_EVERY_ROOM_REACHABLE", unreachable == 0, "all seven rooms of a level are reachable from the stair room");
        Check("STACK_ENTRANCE_DOOR", noEntrance == 0, "the entrance level has a door to the sand");
        Check("STACK_BOSS_HALL_MARKED", noBoss == 0, "only a catacomb's deepest hall is of type Boss, a tower's halls never are");
    }

    // ------------------------------------------------------------------ the world of sites
    static void World(int radius)
    {
        DesertWorld.Reset(20261118);
        var counts = new Dictionary<SiteKind, int>();
        var states = new Dictionary<BuildingState, int>();
        var all = new List<Site>();
        var sw = Stopwatch.StartNew();
        for (int cx = -radius; cx <= radius; cx++)
            for (int cz = -radius; cz <= radius; cz++)
            {
                var s = DesertWorld.SiteOf(cx, cz);
                if (s == null) continue;
                all.Add(s);
                counts[s.kind] = (counts.TryGetValue(s.kind, out int c) ? c : 0) + 1;
                states[s.state] = (states.TryGetValue(s.state, out int d) ? d : 0) + 1;
            }
        sw.Stop();
        int cells = (2 * radius + 1) * (2 * radius + 1);
        Check("WORLD_SITE_DENSITY", all.Count > cells * 0.30f && all.Count < cells * 0.85f, $"{all.Count} sites in {cells} cells of {DesertWorld.Cell} m ({all.Count * 100 / cells} %), made in {sw.ElapsedMilliseconds} ms");
        foreach (var kv in counts) Console.WriteLine($"     {kv.Key,-10} {kv.Value,4}");
        foreach (var kv in states) Console.WriteLine($"     state {kv.Key,-9} {kv.Value,4}");
        bool inCell = true, noOverlap = true, clearOfCathedral = true, padsOk = true;
        string whyCell = "", whyPad = "", whyOverlap = "";
        for (int i = 0; i < all.Count; i++)
        {
            var s = all[i];
            if (s.fx0 < s.cx * DesertWorld.Cell + 12f || s.fx1 > (s.cx + 1) * DesertWorld.Cell - 12f || s.fz0 < s.cz * DesertWorld.Cell + 12f || s.fz1 > (s.cz + 1) * DesertWorld.Cell - 12f)
            { inCell = false; if (whyCell.Length == 0) whyCell = $" ({s}: x {s.fx0:F1}..{s.fx1:F1} z {s.fz0:F1}..{s.fz1:F1} in the cell x {s.cx * DesertWorld.Cell}..{(s.cx + 1) * DesertWorld.Cell} z {s.cz * DesertWorld.Cell}..{(s.cz + 1) * DesertWorld.Cell})"; }
            if (DesertWorld.DistToCathedral(s.CentreX, s.CentreZ) < 100f) clearOfCathedral = false;
            for (int j = i + 1; j < all.Count; j++)
            {
                var t = all[j];
                if (s.fx0 < t.fx1 + 20f && t.fx0 < s.fx1 + 20f && s.fz0 < t.fz1 + 20f && t.fz0 < s.fz1 + 20f) { noOverlap = false; if (whyOverlap.Length == 0) whyOverlap = $" ({s} and {t})"; }
            }
            // the ground under a site is flat at its pad height
            float cxm = (s.fx0 + s.fx1) * 0.5f, czm = (s.fz0 + s.fz1) * 0.5f;
            float e1 = Math.Abs(DesertWorld.Height(cxm, czm) - (s.padY - 0.08f)), e2 = Math.Abs(DesertWorld.Height(s.fx0 + 1f, s.fz1 - 1f) - (s.padY - 0.08f));
            if (e1 > 0.01f || e2 > 0.01f) { padsOk = false; if (whyPad.Length == 0) whyPad = $" ({s}: {e1:F3} m at the middle, {e2:F3} m at a corner)"; }
        }
        Check("WORLD_SITES_INSIDE_THEIR_CELL", inCell, "every footprint keeps 12 m from the edge of its cell" + whyCell);
        Check("WORLD_SITES_DO_NOT_OVERLAP", noOverlap, "no two footprints within 20 m of each other" + whyOverlap);
        Check("WORLD_CLEAR_AROUND_CATHEDRAL", clearOfCathedral, "no site within 100 m of the cathedral");
        Check("WORLD_PADS_ARE_FLAT", padsOk, "the sand under every footprint is at its pad height" + whyPad);
        var welcome = DesertWorld.Welcome();
        var landmark = DesertWorld.Landmark();
        Check("WORLD_WELCOME_CHAPEL", welcome != null && welcome.kind == SiteKind.Cappella && welcome.state == BuildingState.Ruin, welcome == null ? "missing" : welcome.ToString());
        Check("WORLD_LANDMARK_TOWER", landmark != null && landmark.IsTower && landmark.LevelCount >= 7, landmark == null ? "missing" : landmark.ToString());
        // the dungeons: a gate-house in sight of the stairs, always, and a share of what would have been catacombs everywhere else
        var firstDungeon = DesertWorld.FirstDungeon();
        float toStairs = firstDungeon == null ? 0f : (float)Math.Sqrt((firstDungeon.CentreX - 18f) * (firstDungeon.CentreX - 18f) + (firstDungeon.CentreZ - 2f) * (firstDungeon.CentreZ - 2f));
        Check("WORLD_FIRST_DUNGEON", firstDungeon != null && firstDungeon.IsDungeon && firstDungeon.forced && firstDungeon.state == BuildingState.Intact && firstDungeon.plan != null && firstDungeon.plan.rooms.Count >= 6 && toStairs > 150f && toStairs < 350f,
            firstDungeon == null ? "missing" : $"{firstDungeon}, {toStairs:F0} m from the top of the stairs");
        int dungeons = 0, catacombs = 0, dungeonsBad = 0, dungeonsNoHall = 0;
        foreach (var s in all)
        {
            if (s.IsCatacomb) catacombs++;
            if (!s.IsDungeon) continue;
            dungeons++;
            if (s.state != BuildingState.Intact || s.plan == null || s.levels != null || s.IsStack) dungeonsBad++;
            // a hall of at least 7 x 5 m with walls of at least 2.8 m: the gate (3.6 m of opening, 5.4 m clear in front of it) has somewhere to stand
            bool hall = false;
            if (s.plan != null) foreach (var r in s.plan.rooms) if (!r.IsLift && r.kind != RoomKind.Corridoio && r.wallH >= 2.8f && Math.Max(r.x1 - r.x0, r.z1 - r.z0) >= 70 && Math.Min(r.x1 - r.x0, r.z1 - r.z0) >= 50) hall = true;
            if (!hall) dungeonsNoHall++;
        }
        Check("WORLD_DUNGEONS_ARE_WHOLE_COMPOUNDS", dungeons > 0 && dungeonsBad == 0, $"{dungeons} dungeons, {dungeonsBad} that are not a whole building of rooms");
        Check("WORLD_DUNGEONS_HAVE_A_HALL", dungeonsNoHall == 0, $"{dungeons - dungeonsNoHall} of {dungeons} have a hall for the gate");
        float share = dungeons + catacombs == 0 ? 0f : dungeons / (float)(dungeons + catacombs);
        Check("WORLD_DUNGEONS_TAKE_A_SHARE_OF_THE_CATACOMBS", dungeons >= 3 && share > 0.05f && share < 0.45f,$"{dungeons} dungeons and {catacombs} catacombs ({share * 100f:F0} % of the two are dungeons, the first one is forced)");
        int stacks = 0, tallest = 0, bossOk = 0;
        foreach (var s in all)
        {
            if (!s.IsStack) continue;
            stacks++;
            tallest = Math.Max(tallest, s.LevelCount);
            if (s.IsTower ? s.boss == -1 && s.entrance == 0 : s.boss == 0 && s.entrance == s.LevelCount - 1) bossOk++;
        }
        Check("WORLD_BOSSES_ONLY_IN_CATACOMBS", stacks > 0 && bossOk == stacks, $"{stacks} towers and catacombs, tallest {tallest} levels ({tallest * PlanGen.LevelHeight:F0} m): no boss in a tower, one at the bottom of a catacomb");
        Check("WORLD_TOWERS_TALLER_THAN_THE_GAME", tallest > 8, $"a tower of {tallest} floors (the standard branches have 3 levels each)");
        // the same seed makes the same world
        var again = new List<string>();
        DesertWorld.Reset(20261118);
        for (int cx = -3; cx <= 3; cx++) for (int cz = -3; cz <= 3; cz++) { var s = DesertWorld.SiteOf(cx, cz); again.Add(s == null ? "-" : s.ToString()); }
        var first = new List<string>();
        DesertWorld.Reset(20261118);
        for (int cx = -3; cx <= 3; cx++) for (int cz = -3; cz <= 3; cz++) { var s = DesertWorld.SiteOf(cx, cz); first.Add(s == null ? "-" : s.ToString()); }
        Check("WORLD_REPRODUCIBLE", string.Join("|", again) == string.Join("|", first), "two worlds with the same seed list the same sites");
    }

    // ------------------------------------------------------------------ the regions
    static void Regions()
    {
        DesertWorld.Reset(20261118);
        Check("REGION_CATHEDRAL_IS_HAMLETS", DesertWorld.RegionAt(23f, 33f) == Region.Hamlets && DesertWorld.RegionAt(60f, 80f) == Region.Hamlets, "the region the player starts in is the Hamlets, whatever the seed");
        bool hamlets = true;
        for (int seed = 1; seed <= 40; seed++) { DesertWorld.Reset(seed * 7919); hamlets &= DesertWorld.RegionAt(23f, 33f) == Region.Hamlets; }
        Check("REGION_CATHEDRAL_IS_HAMLETS_EVERY_SEED", hamlets, "forty seeds, forty times the Hamlets at the steps");
        DesertWorld.Reset(20261118);
        var seen = new Dictionary<Region, int>();
        int samples = 0; bool blendOk = true, tintOk = true, ampOk = true;
        for (float x = -7000f; x <= 7000f; x += 97f)
            for (float z = -7000f; z <= 7000f; z += 101f)
            {
                var r = DesertWorld.RegionAt(x, z);
                seen[r] = (seen.TryGetValue(r, out int c) ? c : 0) + 1;
                samples++;
                DesertWorld.RegionBlend(x, z, out var a, out var b, out float wa);
                if (wa < 0.5f - 1e-4f || wa > 1f + 1e-4f || a != r) blendOk = false;
                DesertWorld.TintAt(x, z, out float tr, out float tg, out float tb, out float td);
                if (tr < 0.6f || tr > 1.4f || tg < 0.6f || tg > 1.4f || tb < 0.5f || tb > 1.4f || td < 0f || td > 1f) tintOk = false;
                float amp = DesertWorld.RegionAmp(x, z);
                if (amp < 0.2f || amp > 1.6f) ampOk = false;
            }
        var parts = new List<string>();
        foreach (var kv in seen) parts.Add($"{kv.Key} {kv.Value * 100 / samples} %");
        Check("REGION_ALL_SIX_EXIST", seen.Count == 6, string.Join(", ", parts));
        Check("REGION_BLEND_WEIGHTS", blendOk, "the first region counts between one half and all, and is the one RegionAt names");
        Check("REGION_TINT_IN_RANGE", tintOk, "the sand colour multiplier stays between 0.5 and 1.4 and the loss of colour between 0 and 1");
        Check("REGION_DUNE_AMPLITUDE_IN_RANGE", ampOk, "the dune height multiplier stays between 0.2 and 1.6");
        // the places of a region are the region's: the dead town has hotels and theatres, the hamlets have houses
        int hamletHouses = 0, hamletBig = 0, deadBig = 0, deadHouses = 0;
        for (int cx = -40; cx <= 40; cx++)
            for (int cz = -40; cz <= 40; cz++)
            {
                var s = DesertWorld.SiteOf(cx, cz);
                if (s == null || s.forced) continue;
                bool big = s.kind == SiteKind.Albergo || s.kind == SiteKind.Teatro || s.kind == SiteKind.Sanatorio || s.kind == SiteKind.Complesso;
                if (s.region == Region.Hamlets) { if (s.kind == SiteKind.Casa) hamletHouses++; if (big) hamletBig++; }
                if (s.region == Region.DeadTown) { if (s.kind == SiteKind.Casa) deadHouses++; if (big) deadBig++; }
            }
        Check("REGION_SITES_FOLLOW_THEIR_REGION", hamletHouses > hamletBig * 2 && deadBig > deadHouses, $"hamlets: {hamletHouses} houses, {hamletBig} big buildings; dead town: {deadHouses} houses, {deadBig} big buildings");
        // a site names its own region and a palette
        bool names = true;
        for (int cx = -8; cx <= 8; cx++)
            for (int cz = -8; cz <= 8; cz++)
            {
                var s = DesertWorld.SiteOf(cx, cz);
                if (s == null) continue;
                if (s.palette < 0 || s.palette > 63 || s.region != DesertWorld.RegionAt((cx + 0.5f) * DesertWorld.Cell, (cz + 0.5f) * DesertWorld.Cell)) names = false;
            }
        Check("REGION_SITE_FIELDS", names, "every site has a region (that of its cell) and a palette 0..63");
    }

    // ------------------------------------------------------------------ the buttes
    static void Buttes()
    {
        DesertWorld.Reset(1000);
        int total = 0, count = 0, badlands = 0, badlandsCells = 0; float tallest = 0f, shortest = float.MaxValue, nearest = float.MaxValue;
        for (int i = -5; i <= 5; i++)
            for (int j = -5; j <= 5; j++)
            {
                total++;
                float px0, pz0;
                bool has = DesertWorld.ButteOfCell(i, j, out px0, out pz0, out float r, out float h, out _, out _);
                if (DesertWorld.RegionAt(px0, pz0) == Region.Badlands) badlandsCells++;
                if (!has) continue;
                count++; tallest = Math.Max(tallest, h); shortest = Math.Min(shortest, h);
                nearest = Math.Min(nearest, DesertWorld.DistToCathedral(px0, pz0) - DesertWorld.ButteReachRadii * r);
                if (DesertWorld.RegionAt(px0, pz0) == Region.Badlands) badlands++;
            }
        Check("BUTTES_EXIST", count >= 12 && count <= total * 0.5, $"{count} buttes in {total} squares of {DesertWorld.ButteCell:F0} m (a few in each region, never one in every square)");
        Check("BUTTES_HEIGHTS", shortest >= 28f - 0.01f && tallest <= 95.01f && tallest > 60f, $"from {shortest:F0} to {tallest:F0} m");
        Check("BUTTES_MOSTLY_IN_THE_BADLANDS", badlandsCells > 5 && badlands > count * 0.3, $"{badlands} of {count} buttes stand in the badlands ({badlandsCells} squares have their middle there)");
        Check("BUTTES_KEEP_AWAY_FROM_HOME", nearest >= DesertWorld.ButteKeepOut - 0.5f, $"the nearest skirt is {nearest:F0} m from the cathedral");
        // the height itself, not just the table: nothing round the cathedral, the welcome chapel and the landmark tower, and the nearest butte has a flat top and a steep wall
        float near = 0f;
        for (float x = -250f; x <= 350f; x += 11f)
            for (float z = -450f; z <= 300f; z += 11f)
                if (DesertWorld.DistToCathedral(x, z) < 240f || Math.Abs(x - DesertWorld.LandmarkX) + Math.Abs(z - DesertWorld.LandmarkZ) < 100f) near = Math.Max(near, DesertWorld.Buttes(x, z));
        Check("BUTTES_NOT_AROUND_THE_LANDMARKS", near < 1e-4f, $"largest butte height round home and the landmark tower {near:F3} m");
        float bx = 0, bz = 0, br = 0, bh = 0, ba = 0, bs = 0; float bd = float.MaxValue;
        for (int i = -4; i <= 4; i++)
            for (int j = -4; j <= 4; j++)
                if (DesertWorld.ButteOfCell(i, j, out float px, out float pz, out float r, out float h, out float ang, out float asp))
                {
                    float d = DesertWorld.DistToCathedral(px, pz);
                    if (d < bd) { bd = d; bx = px; bz = pz; br = r; bh = h; ba = ang; bs = asp; }
                }
        float top = 0f, steepest = 0f, topSpread = 0f, minTop = float.MaxValue, maxTop = 0f;
        for (float t = 0f; t <= 2.2f; t += 0.01f)
        {
            float cx = bx + (float)Math.Cos(ba) * br * t, cz = bz + (float)Math.Sin(ba) * br * t;
            float h0 = DesertWorld.Buttes(cx, cz), gx = DesertWorld.Buttes(cx + 0.5f, cz) - DesertWorld.Buttes(cx - 0.5f, cz), gz = DesertWorld.Buttes(cx, cz + 0.5f) - DesertWorld.Buttes(cx, cz - 0.5f);
            steepest = Math.Max(steepest, (float)Math.Sqrt(gx * gx + gz * gz));
            if (t < 0.5f) { minTop = Math.Min(minTop, h0); maxTop = Math.Max(maxTop, h0); }
            if (t == 0f) top = h0;
        }
        topSpread = maxTop - minTop;
        Check("BUTTES_FLAT_TOP_STEEP_WALL", top > bh * 0.85f && topSpread < bh * 0.2f && steepest > 1.4f, $"butte of {bh:F0} m at {bd:F0} m from home: top {top:F0} m, spread {topSpread:F1} m over its middle, steepest wall {Math.Atan(steepest) * 57.3f:F0} degrees");
        // no place under a butte: a pad cut into a wall would be a cliff with a floor
        int sites = 0, touching = 0;
        var near2 = new List<Site>();
        DesertWorld.SitesNear(0f, 0f, 2500f, near2);
        foreach (var s in near2) { sites++; if (!s.forced && DesertWorld.ButteTouches(s.fx0, s.fz0, s.fx1, s.fz1, 44f)) touching++; }
        Check("BUTTES_NEVER_UNDER_A_PLACE", sites > 100 && touching == 0, $"{touching} of {sites} places within 2.5 km touch a butte");
    }

    // ------------------------------------------------------------------ the cathedral's plan and the open-air rooms
    static int openVoid, openTall;
    static string openFirst = "";

    /// <summary>An opening of an open-air room (CeilKind.Open) that looks onto the void is cut in a parapet (Opening.ParapetTop): above it there is no wall to hang a head on.</summary>
    static void OpenRoomCensus(Plan p, string what)
    {
        foreach (var o in p.openings)
        {
            if (o.b >= 0 || !p.rooms[o.a].Open) continue;
            openVoid++;
            if (o.top <= Opening.ParapetTop + 0.01f) continue;
            openTall++;
            if (openFirst.Length == 0) openFirst = $"{what}: {p.rooms[o.a].label} {o.style} on {o.line}/{o.center}, head {o.top:F2} m";
        }
    }

    /// <summary>The cathedral (HubPlan) with and without the desert, nothing built and everything built: it validates, and the wide door of the churchyard onto the stairs is a gap in the parapet.
    /// It was three metres high over a parapet of 1.55 m, and its two reveals and its soffit hung in the air: a black beam of 14 m seen from below as a diagonal in the sky.</summary>
    static void Hub()
    {
        int faults = 0, exits = 0, exitStrays = 0;
        string first = "", exitFirst = "";
        foreach (bool desert in new[] { false, true })
            foreach (bool all in new[] { false, true })
            {
                var plan = HubPlan.Build(_ => all, desert);
                var f = HubPlan.Validate(plan);
                if (f.Count > 0) { faults += f.Count; if (first.Length == 0) first = $"desert {desert}, all built {all}: {f[0]}"; }
                OpenRoomCensus(plan, $"hub (desert {desert}, all built {all})");
                if (!desert) continue;
                foreach (var o in plan.openings)
                {
                    if (o.b >= 0 || o.a != HubPlan.Sagrato || o.style != OpenStyle.PortaLarga) continue;
                    exits++;
                    bool onStairs = Math.Abs((o.Lo + o.Hi) * 0.05f - (HubPlan.StairX0 + HubPlan.StairX1) * 0.5f) < 0.06f && Math.Abs((o.Hi - o.Lo) * 0.1f - (HubPlan.StairX1 - HubPlan.StairX0)) < 0.11f;
                    if (!o.Gap || !o.noGlass || o.sill > 0.001f || !onStairs)
                    {
                        exitStrays++;
                        if (exitFirst.Length == 0) exitFirst = $"head {o.top:F2} m, gap {o.Gap}, no glass {o.noGlass}, sill {o.sill:F2}, as wide as the stairs {onStairs}";
                    }
                }
            }
        Check("HUB_PLANS_VALID", faults == 0, faults == 0 ? "the cathedral passes HubPlan.Validate with and without the desert, with nothing built and with everything" : faults + " faults, first: " + first);
        Check("HUB_EXIT_IS_A_GAP_IN_THE_PARAPET", exits == 2 && exitStrays == 0,
              exitStrays == 0 && exits == 2 ? $"the churchyard's door onto the stairs is as wide as the stairs, glassless, level with the floor and a lintel-less gap at the parapet ({Opening.ParapetTop:F2} m): no soffit, no reveals above the wall" : $"{exitStrays} of {exits} exits are wrong, first: {exitFirst}");
        Check("OPEN_ROOMS_OPEN_ONTO_THE_VOID_UNDER_THE_PARAPET", openVoid > 0 && openTall == 0,
              openTall == 0 ? $"{openVoid} openings of open-air rooms onto the void (the cathedral, buildings, towers) and none is higher than the parapet" : $"{openTall} of {openVoid} are higher than the parapet, first: {openFirst}");
    }

    /// <summary>The outside of the desert towers (Rules/Desert/TowerDress.cs) over 400 towers and stretches of wall of many lengths: every kind appears and follows the theme, the windows stay on their wall,
    /// on the same columns on every floor, clear of the real openings and of each other, the damage stays clear of the windows, a ruin is more broken than a whole tower and a few windows are lit at night.</summary>
    static void Towers()
    {
        var kinds = new HashSet<TowerKind>();
        var panes = new HashSet<Pane>();
        var fills = new HashSet<Fill>();
        int windows = 0, offWall = 0, inCut = 0, crossed = 0, tooHigh = 0, offColumn = 0, wrongTheme = 0, changed = 0, plainest = int.MaxValue;
        int whole = 0, wholeLit = 0, wholeDamaged = 0, ruins = 0, ruinsDamaged = 0, scars = 0, badScars = 0, badPipes = 0, pipes = 0;
        float[] lengths = { 0.9f, 1.7f, 2.4f, 3.4f, 5f, 6.8f, 10f, 13.2f, 20f, 25.4f };
        var columns = new List<float>(); var a = new List<TowerWindow>(); var b = new List<TowerWindow>(); var s = new List<TowerScar>(); var s2 = new List<TowerScar>();
        for (int seed = 0; seed < 400; seed++)
        {
            bool church = seed % 4 == 0, sanatorium = !church && seed % 2 == 0, ruined = (seed / 4) % 2 == 0;
            int levels = 7 + seed % 8;
            var k = TowerDress.LookFor(seed * 7919, church, sanatorium, ruined);
            var again = TowerDress.LookFor(seed * 7919, church, sanatorium, ruined);
            if (k.kind != again.kind || k.tint != again.tint || k.pitch != again.pitch || k.stringEvery != again.stringEvery || k.stringShift >= k.stringEvery) changed++;
            kinds.Add(k.kind);
            if (church ? k.kind != TowerKind.Belfry : sanatorium ? k.kind != TowerKind.Ward && k.kind != TowerKind.Keep : k.kind != TowerKind.Palace && k.kind != TowerKind.Keep) wrongTheme++;
            var own = new HashSet<Pane>();
            for (int n = 0; n < lengths.Length; n++)
            {
                float len = lengths[n];
                int run = TowerDress.Run(n, n % 4, n * 3);
                var taken = new List<(float a, float b)>();
                if (len >= 5f && n % 2 == 1) taken.Add((len * 0.5f - 1.15f, len * 0.5f + 1.15f));
                TowerDress.Columns(k, len, columns);
                float pipe = TowerDress.Pipe(k, run, len);
                if (pipe >= 0f) { pipes++; if (len < 4.5f || pipe > len - 0.3f || !k.pipes) badPipes++; }
                for (int level = 0; level < levels; level++)
                {
                    TowerDress.Windows(k, run, level, levels, len, taken, a);
                    TowerDress.Windows(k, run, level, levels, len, taken, b);
                    if (a.Count != b.Count) changed++;
                    else for (int i = 0; i < a.Count; i++) if (a[i].c != b[i].c || a[i].pane != b[i].pane || a[i].fill != b[i].fill) changed++;
                    for (int i = 0; i < a.Count; i++)
                    {
                        var w = a[i];
                        windows++; panes.Add(w.pane); fills.Add(w.fill); own.Add(w.pane);
                        float span = TowerDress.HalfSpan(w);
                        TowerDress.Reach(w, out float lo, out float hi);
                        if (w.c - span < TowerDress.EndGap - 0.001f || w.c + span > len - TowerDress.EndGap + 0.001f) offWall++;
                        foreach (var t in taken) if (w.c + span > t.a + 0.001f && w.c - span < t.b - 0.001f) inCut++;
                        for (int j = 0; j < i; j++) if (Math.Abs(a[j].c - w.c) < span + TowerDress.HalfSpan(a[j])) crossed++;
                        if (lo < 0.6f || hi > 5.1f) tooHigh++;
                        if (!columns.Any(c => Math.Abs(c - w.c) < 0.001f)) offColumn++;
                        bool damaged = w.fill == Fill.Broken || w.fill == Fill.Boarded || w.fill == Fill.Walled || w.fill == Fill.Hanging;
                        if (ruined) { ruins++; if (damaged) ruinsDamaged++; }
                        else { whole++; if (damaged) wholeDamaged++; if (w.fill == Fill.Lit) wholeLit++; }
                    }
                    TowerDress.Scars(k, run, level, levels, len, 0.6f, a, taken, s);
                    TowerDress.Scars(k, run, level, levels, len, 0.6f, a, taken, s2);
                    if (s.Count != s2.Count) changed++;
                    foreach (var d in s)
                    {
                        scars++;
                        float x0 = d.x - d.w * 0.5f, x1 = d.x + d.w * 0.5f;
                        float y0 = d.kind == ScarKind.Crack ? d.y : d.y - d.h * 0.5f, y1 = d.kind == ScarKind.Crack ? d.y + d.h : d.y + d.h * 0.5f;
                        bool bad = x0 < 0.3f || x1 > len - 0.3f || y0 < 0.2f || y1 > 5.1f;
                        foreach (var t in taken) if (x1 > t.a && x0 < t.b) bad = true;
                        foreach (var w in a)
                        {
                            TowerDress.Reach(w, out float lo, out float hi);
                            float span = TowerDress.HalfSpan(w);
                            if (x1 > w.c - span && x0 < w.c + span && y1 > lo && y0 < hi) bad = true;
                        }
                        if (bad) badScars++;
                    }
                }
            }
            if (levels >= 7) plainest = Math.Min(plainest, own.Count);
        }
        Check("TOWER_KINDS_FOLLOW_THE_THEME", kinds.Count == 4 && wrongTheme == 0 && changed == 0, $"{kinds.Count} kinds over 400 towers, {wrongTheme} of the wrong theme, {changed} differences between two drawings of the same tower");
        Check("TOWER_WINDOWS_STAY_ON_THEIR_WALL", windows > 20000 && offWall == 0 && inCut == 0 && crossed == 0 && tooHigh == 0 && offColumn == 0,
              $"{windows} windows: {offWall} past the end of a wall, {inCut} over a real opening, {crossed} over each other, {tooHigh} through a floor, {offColumn} off their column");
        Check("TOWER_WINDOWS_DIFFER", panes.Count == 10 && fills.Count == 9 && plainest >= 4, $"{panes.Count} shapes and {fills.Count} fillings in all; the plainest tower has {plainest} shapes");
        float lit = wholeLit / (float)Math.Max(1, whole), broken = wholeDamaged / (float)Math.Max(1, whole), fallen = ruinsDamaged / (float)Math.Max(1, ruins);
        Check("TOWER_LIT_AND_RUINED", lit > 0.06f && lit < 0.3f && fallen > broken * 2f && broken < 0.25f, $"a whole tower has {100 * lit:F1}% of its windows lit and {100 * broken:F1}% walled, boarded or broken; a ruin {100 * fallen:F1}%");
        Check("TOWER_DAMAGE_CLEAR_OF_THE_WINDOWS", scars > 2000 && badScars == 0 && pipes > 0 && badPipes == 0, $"{scars} patches, cracks, holes and anchors, {badScars} over a window, an opening or the edge; {pipes} drain pipes, {badPipes} misplaced");
    }

    /// <summary>The outside of the desert theatres (Rules/Desert/TheatreDress.cs) over the theatre buildings of 150 seeds in every state: the front is the foyer's wall away from the hall, its columns, round
    /// windows, playbills, pediment and sign stay on the wall and clear of the real openings, the tall bays too, the pitched roofs stand only where they can (a leaning one against a taller room) and start
    /// from zero at their eaves, and the letters and the playbills fit.</summary>
    static void Theatres()
    {
        int plans = 0, theatres = 0, fronts = 0, walls = 0, offWall = 0, onOpening = 0, columns = 0, columned = 0, signs = 0, smallSigns = 0, posters = 0, badPosters = 0;
        int bays = 0, badBays = 0, hips = 0, gables = 0, leans = 0, wrongRoof = 0, badLean = 0, badHeight = 0, pitched = 0, lifted = 0, doors = 0;
        var pil = new List<float>(); var win = new List<float>();
        int entered = 0, atDoor = 0, dressedDoors = 0, breaches = 0, dressedBreaches = 0;
        float narrowest = float.MaxValue, lowest = float.MaxValue;     // of the great arches left bare
        void Examine(List<(float c, float hw, float sill, float top)> open, float len, TheatreFront f)
        {
            columns += f.columns.Count;
            if (f.columns.Count >= 2) columned++;
            if (f.letters > 0f) { signs++; if (TheatreDress.WordWidth(TheatreDress.Sign) * f.letters > len - 0.2f) offWall++; }
            if (f.letters > 0f && f.letters < 0.3f) smallSigns++;
            if (f.pediment > 0f && (f.c - f.pediment < -0.2f || f.c + f.pediment > len + 0.2f)) offWall++;
            bool Over(float a, float b) => open.Any(o => b > o.c - o.hw + 0.001f && a < o.c + o.hw - 0.001f);
            foreach (var x in f.columns)
            {
                if (x - TheatreDress.ColumnHalf < 0f || x + TheatreDress.ColumnHalf > len) offWall++;
                if (Over(x - TheatreDress.ColumnHalf, x + TheatreDress.ColumnHalf)) onOpening++;
            }
            if (!f.opening && Over(f.c - f.hw, f.c + f.hw)) onOpening++;
            foreach (var x in f.oculi) if (f.columns.Any(c => Math.Abs(c - x) < TheatreDress.ColumnHalf + TheatreDress.OculusRadius)) onOpening++;
            foreach (var (x, w) in f.posters)
            {
                posters++;
                if (x - w * 0.5f < 0.4f || x + w * 0.5f > len - 0.4f || Over(x - w * 0.5f, x + w * 0.5f) || f.columns.Any(c => Math.Abs(c - x) < TheatreDress.ColumnHalf + w * 0.5f - 0.001f) || Math.Abs(x - f.c) < f.hw + w * 0.5f) badPosters++;
            }
        }
        foreach (BuildingState state in Enum.GetValues(typeof(BuildingState)))
            for (int seed = 0; seed < 150; seed++)
            {
                var p = PlanGen.Building(seed * 4513 + 17, BuildingKind.Teatro, state);
                if (p == null) continue;
                plans++;
                if (!TheatreDress.Is(p)) continue;
                theatres++;
                if (TheatreDress.Front(p, out var foyer, out var side))
                {
                    fronts++;
                    var g = TheatreDress.FrontStretch(p, foyer, side);
                    if (g != null && g.a1 - g.a0 >= 40)
                    {
                        walls++;
                        var f = TheatreDress.Composition(p, foyer, side, g);
                        if (f.door) doors++;
                        Examine(TheatreDress.Openings(p, foyer, side, g), (g.a1 - g.a0) * 0.1f, f);
                    }
                }
                // every door of the foyer and of the hall onto the sand has its composition around it
                bool street = false;
                foreach (var r in p.rooms)
                {
                    if (r.kind != RoomKind.Foyer && r.kind != RoomKind.Platea) continue;
                    foreach (Side s in new[] { Side.S, Side.N, Side.W, Side.E })
                        foreach (var g in p.Segments(r, s))
                        {
                            if (g.other >= 0) continue;
                            var open = TheatreDress.Openings(p, r, s, g);
                            if (g.a1 - g.a0 < 30 || !open.Any(o => o.sill < 0.01f)) continue;
                            street = true;
                            var f = TheatreDress.Composition(p, r, s, g);
                            // the great arch of a theatre split in two is a breach, not a door: its wall stays bare
                            var great = open.Where(o => o.sill < 0.01f && o.top > TheatreDress.TallestDoor).ToList();
                            if (great.Count > 0)
                            {
                                breaches++;
                                if (f != null) dressedBreaches++;
                                foreach (var o in great) { narrowest = Math.Min(narrowest, o.hw * 2f); lowest = Math.Min(lowest, o.top); }
                                continue;
                            }
                            bool isFront = TheatreDress.Front(p, out var fr, out var fs) && fr == r && fs == s && TheatreDress.FrontStretch(p, fr, fs).a0 == g.a0;
                            if (isFront) continue;
                            atDoor++;
                            if (f != null && f.door) { dressedDoors++; Examine(open, (g.a1 - g.a0) * 0.1f, f); }
                        }
                }
                if (street) entered++;
                foreach (var r in p.rooms)
                {
                    if (r.kind == RoomKind.Platea || r.kind == RoomKind.Palcoscenico)
                        foreach (Side s in new[] { Side.S, Side.N, Side.W, Side.E })
                            foreach (var g in p.Segments(r, s))
                            {
                                if (g.other >= 0) continue;
                                float len = (g.a1 - g.a0) * 0.1f;
                                var taken = TheatreDress.Openings(p, r, s, g).Select(o => (o.c - o.hw - 0.2f, o.c + o.hw + 0.2f)).ToList();
                                TheatreDress.Bays(len, taken, pil, win);
                                bays += win.Count;
                                foreach (var x in win) if (x - 0.85f < -0.001f || x + 0.85f > len + 0.001f || taken.Any(t => x + 0.85f > t.Item1 && x - 0.85f < t.Item2)) badBays++;
                            }
                    var roof = TheatreDress.Roof(p, r);
                    if (roof.kind == TheatreRoofKind.Flat) { if (TheatreDress.Lift(p, r) != 0f) badHeight++; continue; }
                    pitched++;
                    if (roof.kind == TheatreRoofKind.HipGable) { hips++; if (r.kind != RoomKind.Platea) wrongRoof++; }
                    if (roof.kind == TheatreRoofKind.Gable) { gables++; if (r.kind != RoomKind.Palcoscenico) wrongRoof++; }
                    if (roof.kind == TheatreRoofKind.LeanTo)
                    {
                        leans++;
                        if (r.kind != RoomKind.Palco && r.kind != RoomKind.Ridotto) wrongRoof++;
                        var tall = TheatreDress.Find(p, r.kind == RoomKind.Palco ? RoomKind.Platea : RoomKind.Foyer);
                        if (tall == null || tall.wallH < r.wallH + roof.rise + 0.4f || !p.Segments(r, roof.side).Any(g => g.other == tall.id)) badLean++;
                    }
                    if (r.ruined || r.noCeil) wrongRoof++;
                    float lift = TheatreDress.Lift(p, r);
                    if (lift > 0.1f) lifted++;
                    float top = 0f;
                    for (int i = 0; i <= 20; i++)
                        for (int j = 0; j <= 20; j++)
                        {
                            float x = r.x0 * 0.1f + r.W * 0.1f * i / 20f, z = r.z0 * 0.1f + r.D * 0.1f * j / 20f;
                            float h = TheatreDress.Height(p, r, x, z);
                            if (h < 0f || h > roof.rise + 0.001f) badHeight++;
                            top = Math.Max(top, h);
                        }
                    if (top < roof.rise * 0.8f || TheatreDress.Height(p, r, r.x0 * 0.1f - 1f, r.CenterZ) != 0f) badHeight++;
                }
            }
        Check("THEATRE_FRONT_FOUND", theatres > 300 && fronts == theatres && walls > theatres * 9 / 10, $"{theatres} theatres of {plans} plans: {fronts} with a front, {walls} with a front wall of 4 m or more, {doors} with the door in it");
        Check("THEATRE_DOORS_COMPOSED", entered > theatres / 2 && dressedDoors == atDoor, $"{entered} of {theatres} theatres have a street door on the foyer or the hall: {dressedDoors} of the {atDoor} doors away from the front have their own composition");
        Check("THEATRE_BREACHES_BARE", breaches > 0 && dressedBreaches == 0 && narrowest >= 6f && lowest > 6f, $"{breaches} walls with the great arch of a split theatre (the narrowest {narrowest:F1} m, the lowest {lowest:F1} m): {dressedBreaches} with a portico across it");
        Check("THEATRE_FRONT_CLEAR", offWall == 0 && onOpening == 0 && badPosters == 0 && columned > (walls + dressedDoors) * 8 / 10 && posters > walls / 2,
              $"{columns} columns on {columned} of {walls + dressedDoors} compositions, {posters} playbills ({badPosters} badly placed): {offWall} things past a wall, {onOpening} over an opening or each other");
        Check("THEATRE_SIGN", signs > (walls + dressedDoors) * 8 / 10 && smallSigns < signs / 10, $"{signs} of {walls + dressedDoors} compositions carry the sign, {smallSigns} with letters under 30 cm");
        Check("THEATRE_BAYS", bays > theatres * 4 && badBays == 0, $"{bays} tall windows, {badBays} off their wall or over an opening");
        Check("THEATRE_ROOFS", hips > theatres / 2 && gables > theatres / 3 && leans > theatres && wrongRoof == 0 && badLean == 0 && badHeight == 0 && lifted == pitched,
              $"{hips} hipped, {gables} gabled, {leans} leaning roofs: {wrongRoof} on the wrong room, {badLean} leaning on nothing, {badHeight} wrong heights, {lifted} of {pitched} higher over the middle");
        int strokes = 0, outside = 0, missing = 0;
        foreach (var c in TheatreDress.Sign)
        {
            if (!TheatreDress.Letter(c, out float w, out var list)) { missing++; continue; }
            foreach (var st in list) { strokes++; if (Math.Min(st.x0, st.x1) < -0.001f || Math.Max(st.x0, st.x1) > w + 0.001f || Math.Min(st.y0, st.y1) < -0.001f || Math.Max(st.y0, st.y1) > 1.001f) outside++; }
        }
        var maps = new List<string>();
        int badText = 0;
        for (int k = 0; k < TheatreDress.Posters; k++)
        {
            TheatreDress.PosterText(k, out string title, out string line, out int scale);
            foreach (var c in title + line) if (!TheatreDress.HasGlyph(c)) missing++;
            if (TheatreDress.TextWidth(title, 2) > TheatreDress.PosterW - 12 || TheatreDress.TextWidth(line, scale) > TheatreDress.PosterW - 12) badText++;
            var map = TheatreDress.Poster(k);
            if (map.Length != TheatreDress.PosterW * TheatreDress.PosterH || map.Any(v => v > TheatreDress.Shade) || map.Count(v => v == TheatreDress.Paper) < map.Length / 3) badText++;
            maps.Add(Convert.ToBase64String(map));
        }
        Check("THEATRE_LETTERS", missing == 0 && outside == 0 && badText == 0 && strokes >= 30 && maps.Distinct().Count() == TheatreDress.Posters,
              $"{strokes} strokes in {TheatreDress.Sign}, {outside} outside their letter, {missing} letters missing; {maps.Distinct().Count()} different playbills, {badText} badly lettered");
    }

    /// <summary>The stone-by-stone masonry of the cathedral (Rules/Desert/Ashlar.cs) on a west front: a wall under a gable, with the pointed portal and an oculus in it and a corner at either end. The stones cover the
    /// wall and nothing else, none covers another, none straddles a climbing course, the joints of one course fall away from those of the course below, the corner stones alternate and the wall is laid the same way twice.</summary>
    static void Masonry()
    {
        const float hw = 1.6f, spring = 2.52f, rise = 2.08f, eyeY = 9.4f, eyeR = 0.55f;
        float Ring(float u) => (float)Math.Sqrt(Math.Max(0f, eyeR * eyeR - (u - 6f) * (u - 6f)));
        Ashlar.Face Front(int seed, bool primary)
        {
            var f = new Ashlar.Face { u0 = 0f, u1 = 12f, bottom = u => 0f, top = u => 8.7f + 2.7f * Math.Max(0f, 1f - Math.Abs(u - 6f) / 6f), breaks = new[] { 6f }, seed = seed, primary = primary, quoinStart = true, quoinEnd = true };
            f.holes.Add(new Ashlar.Hole { u0 = 6f - hw, u1 = 6f + hw, lo = u => 0f, hi = u => Ashlar.ArchHead(u - 6f, hw, spring, rise) });
            f.holes.Add(new Ashlar.Hole { u0 = 6f - eyeR, u1 = 6f + eyeR, lo = u => eyeY - Ring(u), hi = u => eyeY + Ring(u) });
            return f;
        }
        int Covering(List<Ashlar.Stone> list, float u, float y)
        {
            int n = 0;
            foreach (var s in list)
                for (int i = 0; i + 1 < s.columns.Count; i++)
                {
                    var a = s.columns[i]; var b = s.columns[i + 1];
                    if (u < a.u || u >= b.u) continue;
                    float t = (u - a.u) / (b.u - a.u);
                    if (y > a.lo + (b.lo - a.lo) * t + 0.001f && y < a.hi + (b.hi - a.hi) * t - 0.001f) { n++; break; }
                }
            return n;
        }

        var wall = Front(7, true);
        var stones = new List<Ashlar.Stone>();
        Ashlar.Lay(wall, 1717, stones);
        int inside = 0, covered = 0, twice = 0, inHole = 0, above = 0;
        for (float u = 0.013f; u < 12f; u += 0.037f)
            for (float y = 0.011f; y < 11.45f; y += 0.031f)
            {
                int n = Covering(stones, u, y);
                if (n > 1) twice++;
                bool near = false, deep = false;
                foreach (var h in wall.holes)
                {
                    float c = Math.Max(h.u0, Math.Min(h.u1, u));
                    if (u > h.u0 - 0.02f && u < h.u1 + 0.02f && y > h.lo(c) - 0.02f && y < h.hi(c) + 0.02f) near = true;
                    if (u > h.u0 + 0.02f && u < h.u1 - 0.02f && y > h.lo(u) + 0.02f && y < h.hi(u) - 0.02f) deep = true;
                }
                if (deep && n > 0) inHole++;
                if (y > wall.top(u) + 0.01f && n > 0) above++;
                if (!near && y < wall.top(u) - 0.03f) { inside++; if (n > 0) covered++; }
            }
        Check("ASHLAR_COVERS_THE_WALL_AND_ONLY_THE_WALL", stones.Count > 300 && covered > inside * 0.99 && twice == 0 && inHole == 0 && above == 0,
              $"{stones.Count} stones cover {100f * covered / Math.Max(1, inside):F2}% of the wall; {twice} points under two stones, {inHole} in the portal or the oculus, {above} over the gable");

        int straddle = 0;
        foreach (var s in stones)
            foreach (var c in s.columns)
            {
                float k = (float)Math.Floor(c.lo / Ashlar.Course + 0.01f) + 1f;
                if (c.hi > k * Ashlar.Course + 0.003f) straddle++;
            }
        Check("ASHLAR_HAS_A_JOINT_ON_EVERY_CLIMBING_COURSE", straddle == 0, straddle == 0 ? $"no stone straddles a multiple of {Ashlar.Course} m" : $"{straddle} columns of stones straddle one");

        var joints = new SortedDictionary<int, List<float>>();
        foreach (var s in stones)
        {
            if (s.U1 > 11.9f) continue;
            if (wall.holes.Any(h => Math.Abs(s.U1 - h.u0) < 0.03f || Math.Abs(s.U1 - h.u1) < 0.03f)) continue;
            if (!joints.TryGetValue(s.course, out var l)) joints[s.course] = l = new List<float>();
            l.Add(s.U1);
        }
        int counted = 0, stacked = 0;
        foreach (var kv in joints)
            if (joints.TryGetValue(kv.Key - 1, out var under))
                foreach (var u in kv.Value) { counted++; if (under.Any(v => Math.Abs(u - v) < 0.07f)) stacked++; }
        Check("ASHLAR_JOINTS_ARE_STAGGERED", counted > 100 && stacked < counted * 0.08f, $"{stacked} of {counted} vertical joints sit over one of the course below");

        var other = new List<Ashlar.Stone>();
        Ashlar.Lay(Front(7, false), 1717, other);
        int courses = 0, wrong = 0;
        foreach (var list in new[] { stones, other })
        {
            bool primary = ReferenceEquals(list, stones);
            // the courses above the corners belong to the gable alone
            foreach (var g in list.GroupBy(s => s.course).Where(g => g.Min(s => s.columns.Min(c => c.lo)) < 8.65f))
            {
                var first = g.OrderBy(s => s.U0).First();
                bool longHere = (g.Key % 2 == 0) == primary;
                courses++;
                if (longHere ? !(first.arrisStart && Math.Abs(first.U0 + Ashlar.QuoinDepth) < 0.002f) : !(!first.arrisStart && first.gapStart == 0f && Math.Abs(first.U0) < 0.002f)) wrong++;
            }
        }
        Check("ASHLAR_CORNER_STONES_ALTERNATE", courses > 40 && wrong == 0, $"{wrong} of {courses} courses have the wrong corner stone on one of the two faces");

        string Print(List<Ashlar.Stone> list) => string.Join(";", list.Select(s => string.Join(",", s.columns.Select(c => $"{c.u:F3}/{c.lo:F3}/{c.hi:F3}")) + $":{s.tone}:{s.depth:F4}"));
        var again = new List<Ashlar.Stone>(); Ashlar.Lay(Front(7, true), 1717, again);
        var elsewhere = new List<Ashlar.Stone>(); Ashlar.Lay(Front(8, true), 1717, elsewhere);
        Check("ASHLAR_IS_REPEATABLE", Print(again) == Print(stones) && Print(elsewhere) != Print(stones), "the same wall is laid the same way twice, another wall differently");

        float x, y2;
        Ashlar.ArchPoint(hw, spring, rise, 0.4f, Ashlar.ArchAngle(hw, rise, 0.4f), 1, out x, out y2);
        Check("ASHLAR_ARCH_TWIN_MEETS_ON_THE_AXIS", Math.Abs(x) < 0.001f && Math.Abs(y2 - Ashlar.ArchHead(0f, hw, spring, rise, 0.4f)) < 0.001f
              && Math.Abs(Ashlar.ArchHead(0f, hw, spring, rise) - (spring + rise)) < 0.001f, $"the grown arch meets itself at {x:F4}, {y2:F3} m");
    }

    // ------------------------------------------------------------------ the sand by the walls
    static void Yards(int radius)
    {
        DesertWorld.Reset(20261118);
        var yard = new List<DesertScatterGen.YardItem>(); var doors = new List<(float x, float z)>();
        int sites = 0, withYard = 0, items = 0, atDoor = 0, onFootprint = 0, doorsSeen = 0, badDoors = 0, wanted = 0, found = 0, twice = 0, sampled = 0;
        for (int i = -radius; i <= radius; i++)
            for (int j = -radius; j <= radius; j++)
            {
                var s = DesertWorld.SiteOf(i, j);
                if (s == null || s.plan == null || s.IsTower || s.IsCatacomb) continue;
                sites++;
                DesertScatterGen.Yard(s, yard);
                DesertScatterGen.Doors(s, doors);
                if (yard.Count > 0) withYard++;
                items += yard.Count;
                // a door sits on the wall of its room: for a wall along x the z is the room's edge and the x lies between its sides (and the other way round)
                foreach (var o in s.plan.openings)
                {
                    if (!(o.b < 0 && o.sill < 0.01f && !o.oneSided)) continue;
                    doorsSeen++;
                    var r = s.plan.rooms[o.a];
                    bool onEdge = o.alongX ? (Math.Abs(o.line - r.z0) <= 2 || Math.Abs(o.line - r.z1) <= 2) && o.center >= r.x0 && o.center <= r.x1
                                           : (Math.Abs(o.line - r.x0) <= 2 || Math.Abs(o.line - r.x1) <= 2) && o.center >= r.z0 && o.center <= r.z1;
                    if (!onEdge) badDoors++;
                }
                foreach (var y in yard)
                {
                    foreach (var dr in doors) if ((y.x - dr.x) * (y.x - dr.x) + (y.z - dr.z) * (y.z - dr.z) < 4f * 4f) atDoor++;
                    if (y.x > s.fx0 && y.x < s.fx1 && y.z > s.fz0 && y.z < s.fz1) onFootprint++;
                }
                // each prop of a yard comes out of the square that holds it, and out of no other
                if (sampled < 40 && (i + j) % 4 == 0 && yard.Count > 0)
                {
                    sampled++;
                    var cache = new Dictionary<(int, int), List<PropItem>>();
                    List<PropItem> Squares(int cx, int cz)
                    {
                        if (!cache.TryGetValue((cx, cz), out var l)) { l = new List<PropItem>(); DesertScatterGen.Build(cx, cz, l); cache[(cx, cz)] = l; }
                        return l;
                    }
                    foreach (var y in yard)
                    {
                        wanted++;
                        int hits = 0, mine = 0;
                        int hx = (int)Math.Floor(y.x / DesertScatterGen.Chunk), hz = (int)Math.Floor(y.z / DesertScatterGen.Chunk);
                        for (int a = -1; a <= 1; a++)
                            for (int b = -1; b <= 1; b++)
                                foreach (var it in Squares(hx + a, hz + b))
                                    if (it.kind == (byte)y.kind && Math.Abs(it.x - y.x) < 1e-3f && Math.Abs(it.z - y.z) < 1e-3f) { hits++; if (a == 0 && b == 0) mine++; }
                        if (hits > 1) twice++;
                        if (mine == 1) found++;
                    }
                }
            }
        Check("YARDS_EXIST", sites > 100 && withYard >= 0.9 * sites && items >= 2.5 * sites, $"{withYard} of {sites} buildings have a yard, {items} props ({(sites > 0 ? items / (float)sites : 0f):F1} each)");
        Check("YARDS_KEEP_THE_DOORS_CLEAR", doorsSeen > 100 && atDoor == 0, $"{atDoor} yard props within 4 m of one of {doorsSeen} doors");
        Check("YARDS_DOORS_SIT_ON_THEIR_ROOM_WALL", badDoors == 0, $"{badDoors} of {doorsSeen} doors are not on the wall of their room (the yards read the wrong place)");
        Check("YARDS_STAY_OFF_THE_BUILDINGS", onFootprint == 0, $"{onFootprint} yard props inside a footprint");
        Check("YARDS_COME_OUT_ONCE", wanted > 80 && twice == 0 && found >= 0.75 * wanted, $"{found} of {wanted} yard props come out of their square, {twice} out of two");
    }

    // ------------------------------------------------------------------ what lies on the sand
    static void Scatter(int radius)
    {
        DesertWorld.Reset(20261118);
        var items = new List<PropItem>(); var again = new List<PropItem>();
        int chunks = 0, inFootprint = 0, outOfChunk = 0, same = 0, tooMany = 0, badScale = 0, onCathedral = 0, total = 0;
        var byRegion = new Dictionary<Region, int[]>();
        var squares = new Dictionary<Region, int>();
        var sites = new List<Site>();
        int maxPer = 0;
        for (int cx = -radius; cx <= radius; cx++)
            for (int cz = -radius; cz <= radius; cz++)
            {
                DesertScatterGen.Build(cx, cz, items);
                DesertScatterGen.Build(cx, cz, again);
                chunks++;
                bool eq = items.Count == again.Count;
                for (int i = 0; eq && i < items.Count; i++) eq = items[i].kind == again[i].kind && items[i].x == again[i].x && items[i].z == again[i].z && items[i].y == again[i].y;
                if (eq) same++;
                maxPer = Math.Max(maxPer, items.Count);
                if (items.Count > 400) tooMany++;
                total += items.Count;
                float ox = cx * DesertScatterGen.Chunk, oz = cz * DesertScatterGen.Chunk;
                foreach (var it in items)
                {
                    float lk = DesertScatterGen.Leak;
                    if (it.x < ox - lk || it.x > ox + DesertScatterGen.Chunk + lk || it.z < oz - lk || it.z > oz + DesertScatterGen.Chunk + lk) outOfChunk++;
                    if (it.scale < 0.4f || it.scale > 2.6f) badScale++;
                    if (DesertWorld.DistToCathedral(it.x, it.z) < 14f) onCathedral++;
                    DesertWorld.SitesNear(it.x, it.z, 2f, sites);
                    foreach (var s in sites) if (it.x > s.fx0 && it.x < s.fx1 && it.z > s.fz0 && it.z < s.fz1) inFootprint++;
                }
            }
        Check("SCATTER_DETERMINISTIC", same == chunks, $"{same} of {chunks} squares give the same props twice");
        Check("SCATTER_NOT_ON_SITES", inFootprint == 0, $"{inFootprint} props inside a footprint, {total} props in {chunks} squares");
        Check("SCATTER_NOT_ON_THE_CATHEDRAL", onCathedral == 0, $"{onCathedral} props within 14 m of the cathedral");
        Check("SCATTER_STAYS_NEAR_ITS_SQUARE", outOfChunk == 0, $"{outOfChunk} props more than {DesertScatterGen.Leak:F0} m outside their square");
        Check("SCATTER_COUNT_IN_RANGE", tooMany == 0 && badScale == 0, $"{maxPer} props at most in a square, {badScale} out of scale");
        // per square, by the region of its middle: each region has its own look (a lattice over a few thousand metres, so that every region shows up)
        int span = radius > 14 ? 110 : 70;
        for (int cx = -span; cx <= span; cx += 7)
            for (int cz = -span; cz <= span; cz += 7)
            {
                float x = cx * DesertScatterGen.Chunk + 32f, z = cz * DesertScatterGen.Chunk + 32f;
                if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert < 0.98f) continue;
                DesertScatterGen.Build(cx, cz, items);
                var reg = DesertWorld.RegionAt(x, z);
                if (!byRegion.TryGetValue(reg, out var counts)) byRegion[reg] = counts = new int[(int)Prop.Count];
                squares[reg] = (squares.TryGetValue(reg, out int sq) ? sq : 0) + 1;
                foreach (var it in items) counts[it.kind]++;
            }
        float Per(Region r, params Prop[] ps)
        {
            if (!byRegion.TryGetValue(r, out var c) || !squares.TryGetValue(r, out int n) || n == 0) return 0f;
            int t = 0; foreach (var p in ps) t += c[(int)p];
            return (float)t / n;
        }
        var reds = new[] { Prop.RockRed, Prop.BoulderRed };
        float badReds = Per(Region.Badlands, reds), saltReds = Per(Region.Salt, reds);
        float saltCacti = Per(Region.Salt, Prop.Cactus, Prop.Barrel), dunesCacti = Per(Region.Dunes, Prop.Cactus, Prop.Barrel);
        float holyStone = Per(Region.Holy, Prop.Column, Prop.Stele), dunesStone = Per(Region.Dunes, Prop.Column, Prop.Stele);
        float hamletBush = Per(Region.Hamlets, Prop.Bush), saltBush = Per(Region.Salt, Prop.Bush);
        bool every = squares.Count == 6;
        Check("SCATTER_FOLLOWS_THE_REGION", every && badReds > 3f * saltReds + 1f && saltCacti < 0.5f * dunesCacti && holyStone > 3f * dunesStone && hamletBush > 3f * saltBush,
              $"per square: red rocks {badReds:F1} in badlands vs {saltReds:F1} in salt; cacti {saltCacti:F1} in salt vs {dunesCacti:F1} in dunes; columns and steles {holyStone:F1} in holy land vs {dunesStone:F1} in dunes; bushes {hamletBush:F1} in hamlets vs {saltBush:F1} in salt ({squares.Count} regions seen)");
        // the solid ones have a size, the others none
        bool solidOk = true;
        for (int k = 0; k < (int)Prop.Count; k++)
        {
            DesertScatterGen.Solid((Prop)k, out float r, out float h);
            var p = (Prop)k;
            bool big = p == Prop.BoulderTan || p == Prop.BoulderDark || p == Prop.BoulderRed || p == Prop.Slab || p == Prop.Cactus || p == Prop.DeadTree || p == Prop.Column || p == Prop.Stele
                       || p == Prop.Tent || p == Prop.FirePit || p == Prop.Crate || p == Prop.Well || p == Prop.Obelisk || p == Prop.Windmill || p == Prop.Wagon
                       || p == Prop.Broadleaf || p == Prop.Fir || p == Prop.FrostFir || p == Prop.GlacierShard;
            if (big != (r > 0f) || (r > 0f && h <= 0f)) solidOk = false;
        }
        Check("SCATTER_SOLID_SHAPES", solidOk, "boulders, slabs, cacti, dead trees, columns, steles, tents, fires, crates, wells, obelisks, windmills and wagons are solid (a capsule with a radius and a height), the rest are not");
        // a camp: a fire with one to three tents round it, doors to the fire, and supplies
        int camps = 0, campsOk = 0, tentsTotal = 0, orphanTents = 0;
        for (int cx = -radius; cx <= radius; cx++)
            for (int cz = -radius; cz <= radius; cz++)
            {
                DesertScatterGen.Build(cx, cz, items);
                var fireList = new List<PropItem>(); var tentList = new List<PropItem>();
                foreach (var it in items) { if (it.kind == (byte)Prop.FirePit) fireList.Add(it); else if (it.kind == (byte)Prop.Tent) tentList.Add(it); }
                camps += fireList.Count; tentsTotal += tentList.Count;
                foreach (var f in fireList)
                {
                    int tents = 0; bool facing = true;
                    foreach (var t in tentList)
                    {
                        float dx = t.x - f.x, dz = t.z - f.z, d = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (d > 6.2f) continue;
                        tents++;
                        // the door looks at the fire: the tent's local -x, turned by its yaw, points towards the fire
                        double yr = t.yaw * Math.PI / 180.0;
                        double fx = -Math.Cos(yr), fz = Math.Sin(yr);       // local -x after Euler(0, yaw, 0): (-cos yaw, 0, +sin yaw)
                        if (fx * (-dx / d) + fz * (-dz / d) < 0.95) facing = false;
                    }
                    if (tents >= 1 && tents <= 3 && facing) campsOk++;
                }
                foreach (var t in tentList) { bool near = false; foreach (var f in fireList) { float dx = t.x - f.x, dz = t.z - f.z; if (dx * dx + dz * dz < 6.3f * 6.3f) near = true; } if (!near) orphanTents++; }
            }
        Check("SCATTER_CAMPS", camps >= 3 && campsOk >= camps - 2 && orphanTents <= camps, $"{camps} fires in {radius * 2 + 1}x{radius * 2 + 1} squares, {campsOk} with one to three tents with their doors to the fire, {tentsTotal} tents ({orphanTents} cut off from their fire by the edge of a square)");
        // somewhere to get behind: from open sand, how far is the nearest prop that hides a body
        var cache = new Dictionary<(int, int), List<PropItem>>();
        var rng = new Random(99);
        var gaps = new List<float>();
        for (int i = 0; i < 4000 && gaps.Count < 600; i++)
        {
            float x = (float)(rng.NextDouble() - 0.5) * 5000f, z = (float)(rng.NextDouble() - 0.5) * 5000f;
            if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert < 0.98f || DesertWorld.DistToCathedral(x, z) < DesertScatterGen.CoverFromHome + 20f) continue;
            DesertWorld.SitesNear(x, z, 25f, sites);
            if (sites.Count > 0) continue;                  // by a building there is the building
            int cx = (int)Math.Floor(x / DesertScatterGen.Chunk), cz = (int)Math.Floor(z / DesertScatterGen.Chunk);
            float best = 999f;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!cache.TryGetValue((cx + dx, cz + dz), out var l)) { l = new List<PropItem>(); DesertScatterGen.Build(cx + dx, cz + dz, l); cache[(cx + dx, cz + dz)] = l; }
                    foreach (var it in l)
                        if (DesertScatterGen.Hides(it)) best = Math.Min(best, (float)Math.Sqrt((it.x - x) * (it.x - x) + (it.z - z) * (it.z - z)));
                }
            gaps.Add(best);
        }
        gaps.Sort();
        float half = gaps[gaps.Count / 2], most = gaps[gaps.Count * 9 / 10];
        Check("COVER_IS_NEVER_FAR", gaps.Count >= 300 && half < 22f && most < 40f, $"from {gaps.Count} points of open sand the nearest thing to get behind is {half:F0} m away at half of them, {most:F0} m at nine in ten (the farthest {gaps[gaps.Count - 1]:F0} m)");
        // the rolling bushes: never born already too far (from the island they used to jump about)
        float farthest = (float)Math.Sqrt(DesertWeeds.BornUpMax * DesertWeeds.BornUpMax + DesertWeeds.BornAside * DesertWeeds.BornAside);
        Check("WEED_IS_NOT_BORN_TOO_FAR", farthest < DesertWeeds.Keep && !DesertWeeds.TooFar(DesertWeeds.BornUpMax, DesertWeeds.BornAside) && DesertWeeds.TooFar(DesertWeeds.Keep + 1f, 0f),
              $"the farthest birth is {farthest:F0} m away on the flat, kept to {DesertWeeds.Keep:F0} m");
    }

    // ------------------------------------------------------------------ the air
    static void Weather()
    {
        bool det = true, range = true, firstClear = true, unit = true, smooth = true;
        float maxStep = 0f;
        for (int seed = 1; seed <= 40; seed++)
        {
            for (int day = 0; day < 12; day++)
                for (float h = 0f; h < 24f; h += 0.25f)
                {
                    float dl = DesertClock.Evaluate(h).daylight;
                    var a = DesertWeather.Evaluate(seed, day, h, dl);
                    var b = DesertWeather.Evaluate(seed, day, h, dl);
                    if (a.wind != b.wind || a.storm != b.storm || a.dirX != b.dirX) det = false;
                    if (a.wind < 0f || a.wind > 1f || a.gust < 0f || a.gust > 1f || a.storm < 0f || a.storm > 1f || a.fogMul < 1f || a.fogMul > 4f || a.sunMul < 0.4f || a.sunMul > 1f || a.sand < 0f || a.sand > 1f) range = false;
                    if (Math.Abs(a.dirX * a.dirX + a.dirZ * a.dirZ - 1f) > 1e-3f) unit = false;
                    if (day == 0 && h < DesertWeather.FirstClear && a.storm > 0f) firstClear = false;
                }
            // a storm grows and fades smoothly: no jump bigger than a few percent in a quarter of a game hour
            float prev = 0f;
            for (float t = 0f; t < 12f * 24f; t += 0.1f)
            {
                var s = DesertWeather.Evaluate(seed, (int)(t / 24f), t % 24f, 1f);
                if (t > 0f) maxStep = Math.Max(maxStep, Math.Abs(s.storm - prev));
                prev = s.storm;
            }
        }
        smooth = maxStep < 0.45f;
        Check("WEATHER_DETERMINISTIC", det, "the same seed, day and hour give the same weather");
        Check("WEATHER_RANGES", range && unit, "wind, gust, storm and sand stay in 0..1, the fog grows at most four times, the sun loses at most 60 %, the wind direction is a unit vector");
        Check("WEATHER_FIRST_MORNING_CLEAR", firstClear, "no storm before 12:00 of the first day, on forty worlds");
        Check("WEATHER_STORM_IS_SMOOTH", smooth, $"the storm never changes by more than {maxStep:F2} in a tenth of a game hour");
        int days = 0, stormy = 0; float peak = 0f, wettest = 0f;
        for (int day = 0; day < 200; day++)
        {
            if (DesertWeather.Storm(77, day, out float s0, out float len, out float str))
            {
                stormy++;
                if (len < 1.6f || len > 3.21f || str < 0.7f || str > 1.001f || s0 < day * 24f + 7.99f || s0 > day * 24f + 22.01f) peak = -99f;
            }
            days++;
        }
        for (float t = 0f; t < 24f * 200f; t += 0.2f)
        {
            var s = DesertWeather.Evaluate(77, (int)(t / 24f), t % 24f, 1f);
            peak = Math.Max(peak, s.storm);
            wettest = Math.Max(wettest, s.fogMul);
        }
        float rate = (float)stormy / days;
        Check("WEATHER_STORMS_HAPPEN", rate > 0.4f && rate < 0.7f && peak >= 0.7f, $"{stormy} of {days} days have a storm ({rate * 100f:F0} %), the strongest reaches {peak:F2} and thickens the day's fog {wettest:F1} times");
        var noon = DesertWeather.Evaluate(77, 0, 12f, 1f);
        float tStorm = 0f; bool found = false;
        for (int day = 1; day < 40 && !found; day++)
            if (DesertWeather.Storm(77, day, out float s0, out float len, out float str)) { tStorm = s0 + len * 0.5f; found = true; }
        var mid = DesertWeather.Evaluate(77, (int)(tStorm / 24f), tStorm % 24f, 1f);
        var dark = DesertWeather.Evaluate(77, (int)(tStorm / 24f), tStorm % 24f, 0f);
        Check("WEATHER_STORM_BLOWS_AND_DARKENS", found && mid.storm > 0.69f && mid.wind > 0.9f && mid.fogMul > 2.3f && mid.sunMul < 0.7f && dark.fogMul < mid.fogMul && noon.storm == 0f,
              $"in the middle of a storm: wind {mid.wind:F2}, fog x{mid.fogMul:F1} by day and x{dark.fogMul:F1} by night, sun x{mid.sunMul:F2}");
    }

    // ------------------------------------------------------------------ the picture's grading
    static void Grading()
    {
        bool range = true;
        float maxStep = 0f, minSat = 999f, maxSat = -999f;
        for (int seed = 1; seed <= 12; seed++)
            for (int day = 0; day < 4; day++)
            {
                Grade prev = default; bool havePrev = false;
                for (float h = 0f; h < 24f; h += 0.05f)
                {
                    var s = DesertClock.Evaluate(h);
                    var w = DesertWeather.Evaluate(seed, day, h, s.daylight);
                    var g = DesertGrade.Outdoors(s, w);
                    minSat = Math.Min(minSat, g.saturation); maxSat = Math.Max(maxSat, g.saturation);
                    if (g.saturation < -40f || g.saturation > 40f || g.contrast < 0f || g.contrast > 40f || g.bloom < 0.2f || g.bloom > 1.6f || g.bloomThreshold < 0.8f || g.bloomThreshold > 3.2f || g.vignette < 0.1f || g.vignette > 0.5f || g.grain < 0.05f || g.grain > 0.35f
                        || g.balance < -50f || g.balance > 50f) range = false;
                    foreach (var c in new[] { g.filter, g.shadows, g.highlights })
                        if (c.r < 0f || c.g < 0f || c.b < 0f || c.r > 1.5f || c.g > 1.5f || c.b > 1.5f) range = false;
                    // the clock alone (no weather) moves the grade smoothly: a storm has its own pace (the weather's, checked above)
                    var calm = DesertGrade.Outdoors(s, DesertWeather.WithStorm(w, 0f, s.daylight));
                    if (havePrev) maxStep = Math.Max(maxStep, Math.Max(Math.Abs(calm.saturation - prev.saturation), Math.Max(Math.Abs(calm.bloom - prev.bloom) * 20f, Math.Abs(calm.bloomThreshold - prev.bloomThreshold) * 3f)));
                    prev = calm; havePrev = true;
                }
            }
        bool smooth = maxStep < 3.0f;
        Check("GRADE_RANGES", range, $"saturation {minSat:F0}..{maxSat:F0}; contrast, bloom, vignette, grain, balance and the three tints stay in sane ranges for 12 worlds x 4 days x 24 hours");
        Check("GRADE_IS_SMOOTH", smooth, $"between two samples 3 game minutes apart the saturation changes by at most {maxStep:F1} points (and the bloom by a twentieth of that scale)");
        var none = DesertWeather.WithStorm(DesertWeather.Evaluate(1, 0, 12f, 1f), 0f, 1f);
        var noon = DesertGrade.Outdoors(DesertClock.Evaluate(12f), none);
        var gold = DesertGrade.Outdoors(DesertClock.Evaluate(17.9f), DesertWeather.WithStorm(DesertWeather.Evaluate(1, 0, 17.9f, DesertClock.Evaluate(17.9f).daylight), 0f, DesertClock.Evaluate(17.9f).daylight));
        var night = DesertGrade.Outdoors(DesertClock.Evaluate(0.5f), DesertWeather.WithStorm(DesertWeather.Evaluate(1, 0, 0.5f, 0f), 0f, 0f));
        var sand = DesertGrade.Outdoors(DesertClock.Evaluate(12f), DesertWeather.WithStorm(none, 1f, 1f));
        Check("GRADE_GOLDEN_HOUR_IS_WARM", gold.highlights.r - gold.highlights.b > noon.highlights.r - noon.highlights.b && gold.saturation > noon.saturation && gold.bloom > noon.bloom,
              $"at 17:54 the highlights are redder ({gold.highlights.r - gold.highlights.b:F2} vs {noon.highlights.r - noon.highlights.b:F2} at noon), the colours stronger ({gold.saturation:F0} vs {noon.saturation:F0}) and the bloom bigger ({gold.bloom:F2} vs {noon.bloom:F2})");
        Check("GRADE_NIGHT_IS_COOL", night.highlights.b > night.highlights.r && night.shadows.b > night.shadows.r && night.saturation < noon.saturation && night.grain > noon.grain,
              $"at midnight the lights and shadows lean blue, the colour is lower ({night.saturation:F0} vs {noon.saturation:F0} at noon) and the grain higher ({night.grain:F2} vs {noon.grain:F2})");
        Check("GRADE_STORM_IS_DUSTY", sand.saturation < noon.saturation - 15f && sand.filter.r > sand.filter.b + 0.1f && sand.vignette > noon.vignette,
              $"in a full sandstorm the colour drops ({sand.saturation:F0} vs {noon.saturation:F0}), the picture is filtered orange and the corners darken more");
        Check("GRADE_BLOOM_IS_HIGH_IN_THE_SUN", noon.bloomThreshold >= 2.2f && night.bloomThreshold <= 1.3f && gold.bloomThreshold < noon.bloomThreshold && gold.bloomThreshold > night.bloomThreshold,
              $"the bloom picks up only the very bright parts by day (threshold {noon.bloomThreshold:F1} at noon, {gold.bloomThreshold:F1} at golden hour, {night.bloomThreshold:F1} at night): the sand is above 1 almost everywhere in the sun, and with the rooms' threshold of 1 the whole picture glowed milky");
        Check("GRADE_DAY_PUSHES_COLOUR", noon.saturation > 5f && noon.contrast > 10f, $"a clear noon is graded with saturation {noon.saturation:F0} and contrast {noon.contrast:F0}: the rooms' grey look (-26) does not reach the sand");
        // URP's split toning is a 'soft light' blend: a warm tint on the highlights lifts the red of everything bright, the sky included, and a blue sky turns grey-lilac (it did, with 0.98 / 0.80 / 0.58)
        Check("GRADE_DAY_HIGHLIGHTS_KEEP_THE_SKY_BLUE", noon.highlights.r - noon.highlights.b < 0.20f && noon.highlights.r - noon.highlights.b >= 0f,
              $"by day the highlights are only a touch warm (red - blue = {noon.highlights.r - noon.highlights.b:F2}, golden hour {gold.highlights.r - gold.highlights.b:F2}): a strong tint made the blue sky grey-lilac");
    }

    // ------------------------------------------------------------------ the way home, said in words
    static void Compass()
    {
        bool good = true; string bad = "";
        for (int h = 0; h < 24; h++)
        {
            double th = h * Math.PI / 12 + 0.07, fx = Math.Sin(th), fz = Math.Cos(th);      // the heading, clockwise from +z
            for (int k = 0; k < 8; k++)
            {
                double a = th + k * Math.PI / 4 + (k % 2 == 0 ? 0.2 : -0.2);                // the target: k times 45 degrees to the right of the heading, a little off
                int s = DesertWorld.Sector((float)(Math.Sin(a) * 120.0), (float)(Math.Cos(a) * 120.0), (float)fx, (float)fz);
                if (s != k) { good = false; if (bad.Length < 90) bad += $" (heading {h}, sector {k} gave {s})"; }
            }
        }
        Check("COMPASS_SECTORS", good, good ? "24 headings x 8 targets: each lands in its own sector of 45 degrees (0 ahead, 2 right, 4 behind, 6 left)" : bad);
        Check("COMPASS_UNDEFINED", DesertWorld.Sector(0f, 0f, 0f, 1f) == -1 && DesertWorld.Sector(5f, 5f, 0f, 0f) == -1, "no sector when the target is on the spot or the look is undefined");
        DesertWorld.CathedralCentre(out float cx, out float cz);
        Check("COMPASS_CATHEDRAL_CENTRE", DesertWorld.DistToCathedral(cx, cz) < 0.001f, $"the landmark the HUD points to is inside the cathedral ({cx:F1}, {cz:F1})");
    }
    static void SkyIslands(int seeds)
    {
        var near = new List<Site>(16);
        int[] worlds = { 1000, 12345, 7, 90210, 31, 555, 2024, 8 };
        bool kindsRight = true, offWay = true, same = true, onDeck = true, armed = true, glide = true, ragged = true;
        float leastRagged = float.MaxValue, mostOut = 0f;
        float minClear = float.MaxValue, minApart = float.MaxValue, longest = 0f, shortest = float.MaxValue, worstGlide = 0f;
        int placed = 0, badFeet = 0;
        static float Far(float dx, float dz) => (float)Math.Sqrt(dx * dx + dz * dz);
        for (int w = 0; w < seeds && w < worlds.Length; w++)
        {
            DesertWorld.Reset(worlds[w]);
            for (int growth = 0; growth < 3; growth++)
            {
                var isles = DesertSkyIslands.Place(worlds[w], growth);
                var twice = DesertSkyIslands.Place(worlds[w], growth);
                var own = growth == 0 ? DesertSkyIslands.Kind.Palms : growth == 1 ? DesertSkyIslands.Kind.Coral : DesertSkyIslands.Kind.Mushrooms;
                kindsRight &= isles.Length == DesertSkyIslands.Count && isles.Select(i => i.kind).Distinct().Count() == isles.Length && isles.All(i => i.kind != own);
                for (int k = 0; k < isles.Length; k++, placed++)
                {
                    var i = isles[k];
                    same &= i.x == twice[k].x && i.z == twice[k].z && i.floor == twice[k].floor && i.ground == twice[k].ground;
                    offWay &= !DesertSkyIslands.OnTheWay(i);
                    for (int o = 0; o < k; o++) minApart = Math.Min(minApart, Far(i.x - isles[o].x, i.z - isles[o].z));
                    // the coast: not the same all round, never past what the island reaches, sound where the davit stands
                    float least = float.MaxValue, most = 0f;
                    for (int a = 0; a < 90; a++)
                    {
                        float c = (float)Math.Cos(a * Math.PI / 45.0), s = (float)Math.Sin(a * Math.PI / 45.0);
                        float coast = DesertSkyIslands.Coast(i, c * 10f, s * 10f), lo = 0f, hi = i.ReachX + i.ReachZ;
                        for (int n = 0; n < 24; n++)
                        {
                            float mid = (lo + hi) * 0.5f;
                            if (DesertSkyIslands.Inside(i, c * mid, s * mid) >= 0f) lo = mid; else hi = mid;
                        }
                        least = Math.Min(least, coast);
                        most = Math.Max(most, coast);
                        mostOut = Math.Max(mostOut, Math.Max(Math.Abs(c * lo) - i.ReachX, Math.Abs(s * lo) - i.ReachZ));
                    }
                    leastRagged = Math.Min(leastRagged, most - least);
                    ragged &= most <= 1f + DesertSkyIslands.Ragged + 1e-4f && least >= 1f - DesertSkyIslands.Ragged - 1e-4f
                        && DesertSkyIslands.Inside(i, i.outX * (i.edge - 0.7f) - i.outZ * 1.15f, i.outZ * (i.edge - 0.7f) + i.outX * 1.15f) > 0f
                        && DesertSkyIslands.Inside(i, i.outX * (i.edge - 0.7f) + i.outZ * 1.15f, i.outZ * (i.edge - 0.7f) - i.outX * 1.15f) > 0f;
                    // finer than the placing looked, under the whole deck
                    for (float lx = -i.ReachX; lx <= i.ReachX; lx += 3f)
                        for (float lz = -i.ReachZ; lz <= i.ReachZ; lz += 3f)
                            if (DesertSkyIslands.Inside(i, lx, lz) >= -0.5f)
                                minClear = Math.Min(minClear, i.floor - i.Deep - DesertSkyIslands.TopUnder(i.x + lx, i.z + lz, near));
                    DesertWorld.SitesNear(i.RopeX, i.RopeZ, 6f, near);
                    if (near.Count > 0 || DesertWorld.LakeAt(i.RopeX, i.RopeZ, out _, out _)) badFeet++;
                    longest = Math.Max(longest, i.RopeLength);
                    shortest = Math.Min(shortest, i.RopeLength);

                    DesertSkyIslands.Landing(i, out float landX, out float landZ);
                    DesertSkyIslands.Chest(i, out float chestX, out float chestZ);
                    DesertSkyIslands.Landmark(i, out float markX, out float markZ);
                    var crew = DesertSkyIslands.Crew(i);
                    onDeck &= DesertSkyIslands.Inside(i, landX, landZ) > 1.5f
                        && DesertSkyIslands.Inside(i, i.outX * (i.edge + DesertSkyIslands.RopeOut), i.outZ * (i.edge + DesertSkyIslands.RopeOut)) < -0.8f
                        && crew.All(h => DesertSkyIslands.Inside(i, h.x, h.z) >= 2f && Far(h.x - landX, h.z - landZ) >= 8f)
                        && DesertSkyIslands.Inside(i, chestX, chestZ) > 2f && DesertSkyIslands.Inside(i, markX, markZ) > 4f
                        && Far(chestX - markX, chestZ - markZ) > 2.5f
                        && DesertSkyIslands.Trees(i).All(t => DesertSkyIslands.Inside(i, t.x, t.z) >= 2f && Far(t.x - landX, t.z - landZ) >= 6f);
                    bool grows = i.kind == DesertSkyIslands.Kind.Palms || i.kind == DesertSkyIslands.Kind.Coral || i.kind == DesertSkyIslands.Kind.Mushrooms;
                    armed &= crew.Length >= 4 && crew.Count(h => h.title != null) == (i.kind == DesertSkyIslands.Kind.Skull ? 1 : 0)
                        && DesertSkyIslands.Hold(i.kind).Length >= 2 && DesertSkyIslands.Coins(i.kind) > 0
                        && DesertSkyIslands.ChestGrade(i.kind) >= 2 && DesertSkyIslands.ChestGrade(i.kind) <= 4
                        && (DesertSkyIslands.Trees(i).Count >= 8) == grows
                        && DesertSkyIslands.Zone(i).Length == DesertSkyIslands.ZoneWidth(i) * DesertSkyIslands.ZoneHeight(i) * 4;
                }
                // the wreck: low and near enough to glide to from home (the suit goes about 2.4 m for every metre down)
                var wreck = isles[0];
                float gap = DesertIsland.RoundedBox(wreck.x + wreck.outX * wreck.edge, wreck.z + wreck.outZ * wreck.edge);
                float drop = DesertIsland.FloorY - wreck.floor;
                glide &= wreck.kind == DesertSkyIslands.Kind.Wreck && gap <= drop * 2.4f;
                worstGlide = Math.Max(worstGlide, gap / Math.Max(1f, drop));
            }
        }
        Check("SKY_ISLANDS_ARE_FIVE_AND_NOT_THE_CAPTAINS_OWN", kindsRight, $"{placed} islands placed: five different ones in each world, never the growth the captain chose");
        Check("SKY_ISLANDS_KEEP_APART_AND_OFF_THE_WAY", offWay && minApart >= DesertSkyIslands.Apart - 0.5f, $"never nearer each other than {minApart:F0} m, none on the way the player's island sails");
        Check("SKY_ISLANDS_HANG_HIGH_OVER_EVERYTHING", minClear >= DesertSkyIslands.Clearance - 3f, $"the rock never nearer than {minClear:F0} m to the sand or to the top of what stands under it");
        Check("SKY_ISLANDS_ROPES_REACH_DRY_OPEN_GROUND", badFeet == 0 && longest < 260f && shortest > 70f, $"ropes from {shortest:F0} to {longest:F0} m; {badFeet} feet in a lake or against a building");
        Check("SKY_ISLANDS_THINGS_STAND_ON_THE_DECK", onDeck, "the landing, the crew, the chest, the landmark and the trees are on the deck, and the way from the rope is open");
        Check("SKY_ISLANDS_ARE_WORTH_THE_CLIMB", armed, "a crew of four or more, a captain on the skull island only, a chest, resources and coins on each");
        Check("SKY_ISLANDS_HAVE_COASTS_OF_THEIR_OWN", ragged && leastRagged > 0.12f && mostOut <= 0f,
            $"each coast bulges and bites in (at least {leastRagged:F2} of the radius between its widest and narrowest), sound under the davit");
        Check("SKY_ISLANDS_THE_WRECK_IS_A_GLIDE_FROM_HOME", glide, $"from the edge of home to the wreck at most {worstGlide:F2} m along for each metre down");
        Check("SKY_ISLANDS_COME_FROM_THE_SEED", same, "the same world and captain put the same islands in the same places");
    }
}
