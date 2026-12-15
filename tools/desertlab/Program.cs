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
static partial class Program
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
        if (Array.IndexOf(args, "--sky") >= 0) { subject = "sky"; SkyIslands(quick ? 3 : 8); SkyAir(quick ? 3 : 8); SkyGuns(quick ? 3 : 8); Console.WriteLine(ok ? "ALL PASS" : "FAILED"); return ok ? 0 : 1; }
        if (Array.IndexOf(args, "--ships") >= 0) { subject = "ships"; SkyShips(quick ? 1 : 3); Console.WriteLine(ok ? "ALL PASS" : "FAILED"); return ok ? 0 : 1; }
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
        subject = "sky"; SkyIslands(quick ? 3 : 8); SkyAir(quick ? 3 : 8); SkyGuns(quick ? 3 : 8);
        subject = "ships"; SkyShips(quick ? 1 : 3);
        Console.WriteLine(ok ? "ALL PASS" : "FAILED");
        if (report >= 0)
            File.WriteAllText(args[report + 1], JsonSerializer.Serialize(new { schemaVersion = 1, operation = "desert.rules", ok, findings }, new JsonSerializerOptions { WriteIndented = true }));
        return ok ? 0 : 1;
    }
}
