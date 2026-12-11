using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

// The rules of magic, outside Unity: the two grimoires of the secret book room (Rules/Magic/Grimoire.cs: nineteen nodes each, what a node
// costs and what it waits for, the book a floor brings) and the magic state of one player (Rules/Magic/MagicState.cs: essence, spells and
// seals, cooldowns, the numbers of the passive effects, what a run saves). They are compiled from the files the game compiles, never from
// copies; MagicState saves through Production.Saves.JsonItem, so the package's Json.cs is compiled with them. What needs the engine (the
// room, the open book, the arms, the effects on screen) stays with the in-player suite magiatest.
// Usage: dotnet run -c Release -- [report.json]
static partial class Program
{
    static readonly List<object> findings = new List<object>();
    static bool ok = true;
    static string subject = "grimoire";
    static int checks, reported;

    // The sentence says what must hold; the code of the finding is the same sentence in capitals, so a rule keeps its name wherever it is read.
    static void Check(bool condition, string message)
    {
        checks++; ok &= condition;
        findings.Add(new { code = Code(message), subject, passed = condition, observed = condition ? "holds" : "violated", expected = message });
        Console.WriteLine((condition ? "PASS " : "FAIL ") + message);
    }

    static string Code(string message)
    {
        var code = new StringBuilder();
        foreach (char c in message.ToUpperInvariant())
        {
            if (c >= 'A' && c <= 'Z' || c >= '0' && c <= '9') code.Append(c);
            else if (code.Length > 0 && code[code.Length - 1] != '_') code.Append('_');
        }
        return code.ToString().TrimEnd('_');
    }

    // One line per block with the assertions it ran.
    static void Block(string name)
    {
        Console.WriteLine("  " + name.PadRight(18) + (checks - reported).ToString().PadLeft(4));
        reported = checks;
    }

    // The game's numbers are floats: two of them are the same number when they differ by less than this.
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-4;

    static int Main(string[] args)
    {
        subject = "grimoire"; GrimoireChecks(); Block("grimoire");
        subject = "magic state"; MagicStateChecks(); Block("magic state");
        subject = "book texts"; BookTextChecks(); Block("book texts");
        subject = "run save"; SaveChecks(); Block("run save");
        var report = new { schemaVersion = 1, operation = "magic.rules", ok, findings };
        if (args.Length > 0) File.WriteAllText(args[0], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine((ok ? "PASS: " : "FAIL: ") + checks + " assertions; grimoires, magic state, book texts and run save.");
        Console.WriteLine(ok ? "MAGIC_RULES_PASS" : "MAGIC_RULES_FAIL");
        return ok ? 0 : 1;
    }
}
