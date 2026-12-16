using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PryingEyes.Combat;

// The rules of the gunmen, outside Unity: what the raiders and the soldiers carry (Rules/Combat/Gunmen.cs), how they aim, hit and take turns
// (Marksmanship.cs), the snipers of the desert towers (Sniping.cs), and Pirati dei Kalewi's own enemies (Corsairs.cs: who replaces which old
// kind, the bombs' arc, the blasts, the harpoon's haul, the drowned getting up). They are compiled from the files the game compiles, never from copies; the
// weapon ids are checked against the game's weapon catalogue. The statistical checks fire thousands of shots with a fixed seed. What needs the engine
// (bodies, walls, effects, the posts on a real tower) stays with the in-player checks.
// Usage: dotnet run -c Release -- <weapons.json> [report.json]
static class Program
{
    static readonly List<object> findings = new List<object>();
    static bool ok = true;
    static string subject = "arms";
    static int checks, reported;

    static void Check(bool condition, string message, string observed = null)
    {
        checks++; ok &= condition;
        findings.Add(new { code = Code(message), subject, passed = condition, observed = observed ?? (condition ? "holds" : "violated"), expected = message });
        Console.WriteLine((condition ? "PASS " : "FAIL ") + message + (observed != null ? "  [" + observed + "]" : ""));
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

    static void Block(string name)
    {
        Console.WriteLine("  " + name.PadRight(18) + (checks - reported).ToString().PadLeft(4));
        reported = checks;
    }

    static bool Near(double a, double b, double eps = 1e-4) => Math.Abs(a - b) < eps;

    static int Main(string[] args)
    {
        if (args.Length < 1) { Console.Error.WriteLine("usage: combatlab <weapons.json> [report.json]"); return 2; }
        subject = "arms"; ArmChecks(args[0]); Block("arms");
        subject = "mix"; MixChecks(); Block("mix");
        subject = "geometry"; GeometryChecks(); Block("geometry");
        subject = "accuracy"; AccuracyChecks(); Block("accuracy");
        subject = "turns"; TurnChecks(); Block("turns");
        subject = "sniper"; SniperChecks(); Block("sniper");
        subject = "towers"; TowerChecks(); Block("towers");
        subject = "corsairs"; CorsairChecks(); Block("corsairs");
        var report = new { schemaVersion = 1, operation = "combat.rules", ok, findings };
        if (args.Length > 1) File.WriteAllText(args[1], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine((ok ? "PASS: " : "FAIL: ") + checks + " assertions; gunmen arms, spawn mix, aim, turns, snipers, tower posts and the corsairs.");
        Console.WriteLine(ok ? "COMBAT_RULES_PASS" : "COMBAT_RULES_FAIL");
        return ok ? 0 : 1;
    }

    // ------------------------------------------------------------------ Pirati dei Kalewi's own enemies (Corsairs.cs)
    static void CorsairChecks()
    {
        var rolls = Enumerable.Range(0, 100).Select(i => i / 100.0).ToArray();
        Check(Corsairs.OldKinds.All(k => rolls.All(r => Corsairs.IsCorsair(Corsairs.Recast(k, true, r)) && Corsairs.IsCorsair(Corsairs.Recast(k, false, r)))),
            "Every old kind comes as one of the corsairs, on the sand and off it");
        Check(Corsairs.Recast("Cardinale", true, 0.5) == "Cardinale" && Corsairs.Recast("Soldato", true, 0.5) == "Soldato", "The boss and the gunmen stay what they are");
        Check(Corsairs.Kinds.All(k => Corsairs.Recast(k, true, 0.3) == k), "A corsair is never recast");
        Check(Corsairs.OldKinds.All(k => rolls.All(r => Corsairs.Recast(k, false, r) != Corsairs.Shark)), "The shark swims only in open sand");
        Check(Corsairs.Kinds.All(c => Corsairs.OldKinds.Any(k => rolls.Any(r => Corsairs.Recast(k, true, r) == c))), "Every corsair comes in place of some old kind");
        Check(Corsairs.OldKinds.Where(k => k is "Occhio" or "Veglia" or "Medusa").All(k => Corsairs.Flies(Corsairs.Recast(k, false, 0.5))), "What flew still flies");

        // the bombs land where they are thrown, close in or far out, uphill or down
        const float g = 18f;
        bool lands = true;
        foreach (float d in new[] { 3f, 8f, 14f, 20f })
            foreach (float dy in new[] { -3f, 0f, 2.5f })
            {
                float t = Corsairs.LobTime(d);
                Corsairs.LobVelocity(d * 0.6f, dy, d * 0.8f, t, g, out float vx, out float vy, out float vz);
                float x = 0f, y = 0f, z = 0f, vY = vy;
                const int steps = 2000;
                for (int i = 0; i < steps; i++) { float dt = t / steps; x += vx * dt; z += vz * dt; y += (vY - 0.5f * g * dt) * dt; vY -= g * dt; }
                lands &= Math.Abs(x - d * 0.6f) < 0.01f && Math.Abs(z - d * 0.8f) < 0.01f && Math.Abs(y - dy) < 0.02f;
            }
        Check(lands, "A lobbed bomb lands on the spot it was thrown at");
        Check(Enumerable.Range(1, 40).All(d => Corsairs.LobTime(d) >= Corsairs.LobTime(d - 1)) && Corsairs.LobTime(0f) >= 0.6f && Corsairs.LobTime(100f) <= 1.4f,
            "A longer throw flies longer, between six tenths of a second and a second and a half");
        Check(Corsairs.BombFuse - Corsairs.LobTime(Corsairs.HarpoonRange) >= 0.6f, "A bomb that has landed still gives six tenths of a second to run",
            $"{Corsairs.BombFuse - Corsairs.LobTime(Corsairs.HarpoonRange):0.00} s");

        // from a ship's rail: tossed out, not hurled down, and with time to run once it lands
        bool fromAbove = true;
        foreach (float drop in new[] { 10f, 30f, 60f })
            foreach (float d in new[] { 5f, 20f, 40f })
            {
                float t = Corsairs.LobTime(d, drop, g);
                Corsairs.LobVelocity(d, -drop, 0f, t, g, out _, out float vy, out _);
                fromAbove &= vy > -0.6f * MathF.Sqrt(2f * g * drop) && Corsairs.FuseFor(t) - t >= 0.6f;
            }
        Check(fromAbove, "A bomb thrown down from a ship is tossed out, not hurled, and still gives time to run");
        Check(Corsairs.IsCorsair(Corsairs.Hauler) && !Corsairs.Kinds.Contains(Corsairs.Hauler)
              && Corsairs.OldKinds.All(k => rolls.All(r => Corsairs.Recast(k, true, r) != Corsairs.Hauler)), "The haulers come only with their ships");

        // blasts
        Check(Corsairs.Falloff(40f, 10f, 0f, 3.8f) == 40f && Near(Corsairs.Falloff(40f, 10f, 3.8f, 3.8f), 10f) && Corsairs.Falloff(40f, 10f, 3.9f, 3.8f) == 0f,
            "A blast does all of it at its heart, the least at its edge and nothing past it");
        Check(Enumerable.Range(0, 38).All(i => Corsairs.Falloff(58f, 14f, i * 0.1f, 4.5f) >= Corsairs.Falloff(58f, 14f, (i + 1) * 0.1f, 4.5f)), "A blast weakens with distance");
        Check(Corsairs.KegNear * 1.5f < 100f && Corsairs.BombNear * 1.5f < 75f, "Neither a keg nor a bomb kills from full health, even at the heart of it");
        Check(Corsairs.KegOnCrew > Corsairs.KegNear && Corsairs.BombOnCrew > Corsairs.BombNear, "A blast hurts the crew worse than the player: luring them in pays");
        Check(Corsairs.KegFuse >= 0.6f && Corsairs.KegLight * 1.0f < Corsairs.KegRadius, "The keg is lit close enough to hurt, with time enough to dodge it");

        // the harpoon
        Check(Corsairs.HarpoonWindup >= 0.6f, "The harpoon is drawn back for more than half a second before it flies");
        Check(Corsairs.HaulSpeed * Corsairs.HaulTime <= 5f && Corsairs.HaulFor(Corsairs.HaulStop) == 0f && Corsairs.HaulFor(Corsairs.HarpoonRange) == Corsairs.HaulTime,
            "The haul pulls at most five metres and never right onto the harpooner");
        Check(Corsairs.HarpoonDamage * 1.5f < 25f, "The harpoon's sting is light: the danger is where it pulls you");

        // the drowned
        Check(Corsairs.GetsUp(false, false, false, false, 0) && Corsairs.GetsUp(false, false, false, false, Corsairs.MostRevives - 1), "Bones shot in the body get up again");
        Check(!Corsairs.GetsUp(true, false, false, false, 0) && !Corsairs.GetsUp(false, true, false, false, 0) && !Corsairs.GetsUp(false, false, true, false, 0)
              && !Corsairs.GetsUp(false, false, false, true, 0), "The skull, a blast, a blade or a spell put them down for good");
        Check(!Corsairs.GetsUp(false, false, false, false, Corsairs.MostRevives), "They get up only so many times");
        Check(Corsairs.ReviveDelay >= 3f && Corsairs.ReviveHealth <= 0.5f, "A heap of bones gives time to finish it, and gets up weaker");

        // the boarding cutlass (CutlassRules)
        Check(CutlassRules.StepDamage(2, false) > CutlassRules.StepDamage(1, false) && CutlassRules.StepDamage(1, false) > CutlassRules.StepDamage(0, false),
            "Cutlass 3-hit combo escalates in damage");
        Check(CutlassRules.StepDamage(0, true) > CutlassRules.StepDamage(2, false), "Heavy sweep hits harder than light combo finisher");
        Check(CutlassRules.NextComboStep(0, 0.3f) == 1 && CutlassRules.NextComboStep(2, 0.3f) == 0 && CutlassRules.NextComboStep(1, 2.0f) == 0,
            "Cutlass combo wraps and resets after idle window");
        float blocked = CutlassRules.DamageThroughBlock(40f, 30f, out float used);
        Check(blocked < 15f && used == CutlassRules.BlockStaminaCost, "Blocking with stamina cuts most incoming melee damage");
        float unblocked = CutlassRules.DamageThroughBlock(40f, 0f, out float usedEmpty);
        Check(unblocked == 40f && usedEmpty == 0f, "Blocking without stamina lets full damage through");
    }

    // ------------------------------------------------------------------ what they carry
    static void ArmChecks(string catalogue)
    {
        var ids = new HashSet<string>(JsonDocument.Parse(File.ReadAllText(catalogue)).RootElement.GetProperty("weapons").EnumerateArray()
            .Select(w => w.GetProperty("definition").GetProperty("id").GetString()));
        Check(Gunmen.Arms.All(a => ids.Contains(a.Id)), "Every gunman weapon is a weapon of the catalogue");
        var lists = new[] { Gunmen.RaiderArms, Gunmen.SoldierArms, Gunmen.RaiderSniperArms, Gunmen.SoldierSniperArms, new[] { Gunmen.Sidearm } };
        Check(lists.SelectMany(l => l).All(id => Gunmen.Arms.Any(a => a.Id == id)), "Every weapon a gunman draws has its numbers");
        Check(Gunmen.Arms.All(a => a.Pellets >= 1 && a.Burst >= 1 && a.Damage > 0f), "Every volley carries something");
        Check(Gunmen.Arms.All(a => a.Near < a.Far && a.Far <= a.Range), "Every weapon keeps its distances in order");
        var rank = Gunmen.RaiderArms.Concat(Gunmen.SoldierArms).Select(Gunmen.ArmOf).ToList();
        Check(rank.All(a => a.Windup >= 0.5f), "The rank and file give half a second of warning before the first shot");
        Check(rank.All(a => a.Volley * 1.5f <= 40f), "No volley of the rank and file takes more than 40 health even if all of it lands",
            string.Join(" ", rank.Select(a => $"{a.Id}={a.Volley * 1.5f:0.#}")));
        float PerSecond(Arm a) => a.Volley * 1.5f / (a.Rest + a.Windup * 0.5f + (a.Burst - 1) * a.Gap);
        Check(rank.All(a => PerSecond(a) <= 20f), "No gunman can do more than 20 health a second", string.Join(" ", rank.Select(a => $"{a.Id}={PerSecond(a):0.#}")));
        Check(Gunmen.SniperDamage * 1.5f < 50f, "A sniper's shot does not take half of a full health bar");
        Check(Enumerable.Range(-5, 40).All(v => Gunmen.RaiderArms.Contains(Gunmen.Weapon(GunmanKind.Predone, false, v))
              && Gunmen.SoldierSniperArms.Contains(Gunmen.Weapon(GunmanKind.Soldato, true, v))), "Any network id picks a weapon of the right list");
        Check(Gunmen.RaiderArms.All(id => Enumerable.Range(0, 12).Any(v => Gunmen.Weapon(GunmanKind.Predone, false, v) == id)), "Every raider weapon is carried by someone");
        Check(Gunmen.Health(GunmanKind.Soldato, false) > Gunmen.Health(GunmanKind.Predone, false) && Gunmen.Health(GunmanKind.Predone, true) < Gunmen.Health(GunmanKind.Predone, false),
            "Soldiers are tougher than raiders and snipers frailer than the rank and file");
        Check(Gunmen.Speed(GunmanKind.Predone, 0f) > 1.8f && Gunmen.Speed(GunmanKind.Soldato, 1f) < 3.0f, "Gunmen walk slower than a player runs");
    }

    // ------------------------------------------------------------------ who comes
    static void MixChecks()
    {
        Check(GunmanMix.WaveChance(1) == 0f && GunmanMix.WaveChance(2) == 0f && GunmanMix.WaveAlive(2) == 0, "No gunmen in the first two waves");
        Check(Enumerable.Range(3, 60).All(r => GunmanMix.WaveChance(r) >= GunmanMix.WaveChance(r - 1)), "The share of gunmen never falls from one wave to the next");
        Check(GunmanMix.WaveChance(60) <= 0.22f + 1e-6f && GunmanMix.WaveAlive(60) == 4, "A wave never holds more than four gunmen alive, 22% of its spawns");
        Check(Near(Enumerable.Range(0, 1000).Count(i => GunmanMix.WaveKind(i / 1000f) == GunmanKind.Soldato) / 1000.0, 0.65, 0.002), "Most gunmen of the waves are soldiers");
        Check(GunmanMix.PatrolChance(1.0f) < GunmanMix.PatrolChance(1.2f) && GunmanMix.PatrolChance(4f) <= 0.45f + 1e-6f, "Patrols are rarer near the cathedral and never most of the sand");
        Check(Enumerable.Range(0, 100).All(i => GunmanMix.PatrolSize(1.0f, i / 100f) == 1), "Near the cathedral a gunman walks alone");
        Check(Enumerable.Range(0, 101).All(i => GunmanMix.PatrolSize(3f, i / 100f) >= 1 && GunmanMix.PatrolSize(3f, i / 100f) <= 3)
              && GunmanMix.PatrolSize(3f, 1f) == 3 && GunmanMix.PatrolSize(1.2f, 1f) == 2, "Patrols are one to two close in, one to three far out");
        Check(GunmanMix.PatrolKind(GunmanMix.Land.Town, 1.0f, 0f) == GunmanKind.Predone, "No soldiers right by the cathedral");
        Check(GunmanMix.SoldierChance(GunmanMix.Land.Town, 2f) > 0.5f && GunmanMix.SoldierChance(GunmanMix.Land.Wild, 2f) < 0.2f,
              "Soldiers hold the dead towns, raiders the open sand");
        Check(GunmanMix.PatrolCap(1) == 4 && GunmanMix.PatrolCap(3) == 6 && GunmanMix.PatrolCap(4) == 7, "Four on the sand alone, one more for every companion");
        Check(GunmanMix.PatrolChance(2f, true) < GunmanMix.PatrolChance(2f) && GunmanMix.NightHunting <= 0.3f, "Fewer patrols at night, and few of them come hunting");
    }

    // ------------------------------------------------------------------ bullets and bodies
    static void GeometryChecks()
    {
        float d = Marksmanship.SegmentDistance(0, 0, 0, 10, 0, 0, 5, 1, -1, 5, 1, 1, out float s);
        Check(Near(d, 1) && Near(s, 0.5), "Two crossing segments are their gap apart");
        d = Marksmanship.SegmentDistance(0, 0, 0, 1, 0, 0, 3, 0, 0, 4, 0, 0, out s);
        Check(Near(d, 2) && Near(s, 1), "Two segments in a line are their ends apart");
        d = Marksmanship.SegmentDistance(0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 3, 0, out s);
        Check(Near(d, 2), "A point and a segment");
        Check(Marksmanship.Meets(0, 1.2f, 0, 0, 0, 1, 50, 0.2f, 0.33f, 20, 0.2f, 1.42f, 20, Marksmanship.BodyRadius, out float along) && Near(along, 20, 0.01),
              "A bullet a hand's breadth from the spine meets the body, where the body is");
        Check(!Marksmanship.Meets(0, 1.2f, 0, 0, 0, 1, 50, 0.6f, 0.33f, 20, 0.6f, 1.42f, 20, Marksmanship.BodyRadius, out _), "A bullet half a metre wide misses");
        Check(!Marksmanship.Meets(0, 1.2f, 0, 0, 0, 1, 10, 0f, 0.33f, 20, 0f, 1.42f, 20, Marksmanship.BodyRadius, out _), "A bullet that stops short misses");
        Check(!Marksmanship.Meets(0, 1.2f, 0, 0, 0, 1, 50, 0f, 0.33f, -20, 0f, 1.42f, -20, Marksmanship.BodyRadius, out _), "Nothing behind the muzzle is hit");
        Check(Near(Marksmanship.PassingDistance(0, 0, 0, 0, 0, 1, 50, 1.5f, 0, 25), 1.5, 1e-3), "A near miss is measured at its closest");

        var rng = new Random(11);
        bool inside = true; double mx = 0, my = 0;
        for (int i = 0; i < 4000; i++)
        {
            Marksmanship.InCone(0, 0, 1, 3f, (float)rng.NextDouble(), (float)rng.NextDouble(), out float x, out float y, out float z);
            double angle = Math.Acos(Math.Min(1.0, z)) * 180 / Math.PI;
            inside &= angle <= 3.0 + 1e-3 && Near(x * x + y * y + z * z, 1, 1e-4);
            mx += x; my += y;
        }
        Check(inside && Math.Abs(mx / 4000) < 0.002 && Math.Abs(my / 4000) < 0.002, "Every shot of a cone stays inside it and the cone is centred");
        Marksmanship.InCone(0, 1, 0, 2f, 0.7f, 0.3f, out float ux, out float uy, out float uz);
        Check(uy > 0.999f && Near(ux * ux + uy * uy + uz * uz, 1, 1e-4), "A cone straight up still works");
    }

    // ------------------------------------------------------------------ who gets hit
    /// <summary>A gunman at the origin, 'distance' metres from a player who stands, or walks sideways at 'speed', or swings left and right: the share of
    /// aimed shots that meet the body, after the shooter has had them in sight for 'aimed' seconds.</summary>
    static double HitShare(float spread, float distance, float speed, float swing, float aimed, bool night = false, int shots = 3000, bool sniper = false, float lockMove = 0f)
    {
        var rng = new Random(1234);
        int hits = 0;
        const float dt = 1f / 60f, eye = 1.55f;
        for (int n = 0; n < shots; n++)
        {
            var track = sniper ? new AimTrack(0.12f, 0.12f) : new AimTrack(Marksmanship.FollowDelay, Marksmanship.FollowLead);
            float phase = (float)(rng.NextDouble() * 6.28), px = 0f;
            float Position(float t) => swing > 0f ? (float)Math.Sin(t * speed / swing + phase) * swing : speed * (t - 1.5f);
            for (float t = 0f; t <= 1.5f; t += dt) { px = Position(t); track.Follow(px, 1.2f, distance, dt); }
            track.Point(out float ax, out float ay, out float az);
            if (lockMove > 0f) px += speed * lockMove;       // the point is locked, the player moves on
            float lateral = swing > 0f ? speed * 0.7f : speed;
            float cone = Marksmanship.Cone(spread, aimed, lateral, distance, false, night, false, speed);
            if (sniper) cone = spread;
            float dx = ax, dy = ay - eye, dz = az;
            float len = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz); dx /= len; dy /= len; dz /= len;
            Marksmanship.InCone(dx, dy, dz, cone, (float)rng.NextDouble(), (float)rng.NextDouble(), out float x, out float y, out float z);
            if (Marksmanship.Meets(0, eye, 0, x, y, z, 200f, px, 0.33f, distance, px, 1.42f, distance, Marksmanship.BodyRadius, out _)) hits++;
        }
        return hits / (double)shots;
    }

    static void AccuracyChecks()
    {
        var ar = Gunmen.ArmOf("ar9_malleus");
        Check(Marksmanship.Cone(2f, 0f, 0f, 20f, false, false, false) > Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false), "A shooter who has just found you shoots wider");
        Check(Marksmanship.Cone(2f, 3f, 5f, 20f, false, false, false) > Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false), "Crossing the sight widens the cone");
        Check(Marksmanship.Cone(2f, 3f, 50f, 2f, false, false, false) <= Marksmanship.Cone(2f, 3f, 0f, 2f, false, false, false) + Marksmanship.CrossingMax + 1e-4f,
              "Crossing the sight never widens the cone without limit");
        Check(Marksmanship.Cone(2f, 3f, 0f, 20f, true, true, true) > Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false) * 2f, "Walking, night and pain add up");

        double still = HitShare(ar.Spread, 20f, 0f, 0f, 3f), first = HitShare(ar.Spread, 20f, 0f, 0f, 0f), walk = HitShare(ar.Spread, 20f, 3.9f, 0f, 3f),
               run = HitShare(ar.Spread, 20f, 5.9f, 0f, 3f), dodge = HitShare(ar.Spread, 20f, 3.9f, 1.2f, 3f), night = HitShare(ar.Spread, 20f, 0f, 0f, 3f, true),
               far = HitShare(ar.Spread, 45f, 0f, 0f, 3f);
        string table = $"still {still:P0}, first sight {first:P0}, walking {walk:P0}, running {run:P0}, weaving {dodge:P0}, night {night:P0}, 45 m {far:P0}";
        Check(still > 0.2 && still < 0.5, "At 20 m a settled soldier hits a standing player about one time in three", table);
        Check(HitShare(ar.Spread, 12f, 0f, 0f, 3f) < 0.75 && HitShare(ar.Spread, 12f, 0f, 0f, 3f, true) < 0.5, "Even close and standing still not every bullet lands, at night fewer than half");
        Check(Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false, 3.9f) > Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false), "Moving helps whichever way you go");
        Check(Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false, 0f, 0.2f) > Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false) * 2f
              && Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false, 0f, Marksmanship.AfterHitSeconds + 0.1f) == Marksmanship.Cone(2f, 3f, 0f, 20f, false, false, false),
              "After a hit the next shots go wide, for a moment");
        Check(NightSight.Sees(100f, true, true) && !NightSight.Sees(40f, false, false) && NightSight.Sees(25f, false, false) && !NightSight.Sees(25f, false, true) && NightSight.Sees(10f, false, true),
              "At night a target without a light is made out only close, closer crouched");
        Check(first < still * 0.65, "The first moment of sight is much safer", table);
        Check(walk < still * 0.65 && run < walk, "Moving across the sight saves you, running more than walking", table);
        Check(dodge < still * 0.8, "Weaving left and right helps", table);
        Check(night < still, "Night hides you a little", table);
        Check(far < still * 0.55, "Distance protects", table);

        double sniperStill = HitShare(Gunmen.SniperSpread, 90f, 0f, 0f, 3f, sniper: true);
        double sniperMoved = HitShare(Gunmen.SniperSpread, 90f, 3.9f, 0f, 3f, sniper: true, lockMove: SniperAim.LockTime);
        string sn = $"still {sniperStill:P0}, moving after the lock {sniperMoved:P0}";
        Check(sniperStill > 0.75, "A sniper hits someone who stands still at 90 m", sn);
        Check(sniperMoved < 0.1, "A sniper misses someone who keeps walking when the aim locks", sn);

        var t = new AimTrack(0.2f, 0.1f);
        t.Follow(0, 0, 0, 0.016f); t.Follow(50, 0, 0, 0.016f);
        t.Point(out float jx, out _, out _);
        Check(Near(jx, 50, 1e-3), "A target that jumps is found anew, not dragged across the map");
        t.Reset(); t.Follow(3, 0, 0, 0.016f); t.Point(out jx, out _, out _);
        Check(Near(jx, 3, 1e-3), "A fresh aim starts on the target");

        // the aim lags the same at any frame rate
        float Lag(float dt) { var a = new AimTrack(0.22f, 0.10f); float at = 0f; for (int i = 0; i * dt < 2f; i++) { at = 4f * i * dt; a.Follow(at, 0, 0, dt); } a.Point(out float x, out _, out _); return at - x; }
        Check(Math.Abs(Lag(1f / 30f) - Lag(1f / 120f)) < 0.12f, "The aim lags about the same at 30 and at 120 frames a second", $"{Lag(1f / 30f):0.00} m and {Lag(1f / 120f):0.00} m");
    }

    // ------------------------------------------------------------------ taking turns, and legs
    static void TurnChecks()
    {
        var f = new FireTurns();
        Check(f.Take(1, 0, false, 0f, 2f) && f.Take(2, 0, false, 0f, 2f) && !f.Take(3, 0, false, 0f, 2f), "Two gunmen fire at a player at once, a third waits");
        Check(f.Take(1, 0, false, 1f, 2f) && f.Count(0, false, 1f) == 2, "A turn renewed is the same turn");
        Check(f.Take(4, 0, true, 1f, 5f) && !f.Take(5, 0, true, 1f, 5f), "One sniper at a time, beside the gunmen");
        Check(f.Take(3, 1, false, 1f, 2f), "Each player has their own turns");
        f.Release(2);
        Check(f.Take(6, 0, false, 1f, 2f), "A turn given back is free");
        Check(!f.Take(7, 0, false, 2.9f, 2f) && f.Take(7, 0, false, 3.1f, 2f), "A turn left unused runs out");
        Check(f.Take(8, 0, false, 5.2f, 2f, 3) && f.Take(9, 0, false, 5.2f, 2f, 3) && f.Take(10, 0, false, 5.2f, 2f, 3) && !f.Take(11, 0, false, 5.2f, 2f, 3),
              "A larger limit lets more in");
        f.Clear();
        Check(f.Count(0, false, 0f) == 0, "Cleared turns are free");
        Check(FireTurns.AtOnce(1, false) == 2 && FireTurns.AtOnce(1, true) == 1 && FireTurns.AtOnce(3, false) == 1, "Two at once alone by day, one at night or with company");

        var arm = Gunmen.ArmOf("ar9_malleus");
        Check(Tactics.Choose(arm, 20f, false, 0.9f) == Footwork.Advance && Tactics.Choose(arm, arm.Far + 1f, true, 0.9f) == Footwork.Advance, "Out of sight or too far: closer");
        Check(Tactics.Choose(arm, arm.Near - 1f, true, 0.9f) == Footwork.Retreat, "Too close: back off");
        Check(Tactics.Choose(arm, 18f, true, 0.1f) == Footwork.Strafe && Tactics.Choose(arm, 18f, true, 0.9f) == Footwork.Hold, "In their range they stand or step aside");
        Check(!Tactics.MayShoot(arm, arm.Range + 1f, true) && !Tactics.MayShoot(arm, 10f, false) && Tactics.MayShoot(arm, 10f, true), "Shots only in sight and in range");
    }

    // ------------------------------------------------------------------ the sniper's rifle in time
    static (List<(float t, SniperAim.Step step)> log, SniperAim aim) Run(SniperAim aim, float seconds, Func<float, bool> can, float roll = 0.5f, float t0 = 0f)
    {
        var log = new List<(float, SniperAim.Step)>();
        const float dt = 0.02f;
        for (float t = t0; t < t0 + seconds - 1e-4f; t += dt) { var s = aim.Tick(dt, can(t), roll); if (s != SniperAim.Step.None) log.Add((t + dt, s)); }
        return (log, aim);
    }

    static void SniperChecks()
    {
        var (log, aim) = Run(new SniperAim(), 12f, t => true);
        var fired = log.Where(e => e.step == SniperAim.Step.Fired).ToList();
        var raised = log.Where(e => e.step == SniperAim.Step.Raised).ToList();
        var locked = log.Where(e => e.step == SniperAim.Step.Locked).ToList();
        Check(fired.Count >= 2 && Near(fired[0].t - raised[0].t, SniperAim.FirstAim, 0.05), "The first shot comes 2.2 s after the rifle goes up",
              string.Join(" ", log.Select(e => $"{e.step}@{e.t:0.00}")));
        Check(Near(fired[0].t - locked[0].t, SniperAim.LockTime, 0.05), "The aim locks half a second before the shot");
        var (slow, _) = Run(new SniperAim { Slower = SniperAim.NightExtra }, 6f, t => true);
        Check(Near(slow.First(e => e.step == SniperAim.Step.Fired).t - slow.First(e => e.step == SniperAim.Step.Raised).t, SniperAim.FirstAim + SniperAim.NightExtra, 0.05), "At night the aim takes longer");
        Check(Near(fired[1].t - raised[1].t, SniperAim.NextAim, 0.05), "Later aims on the same target are quicker");
        Check(raised[1].t - fired[0].t >= SniperAim.RestMin - 0.05f && raised[1].t - fired[0].t <= SniperAim.RestMax + 0.05f, "A long rest after every shot");

        (log, aim) = Run(new SniperAim(), 3f, t => t < 1f || t > 1.3f);
        Check(log.Count(e => e.step == SniperAim.Step.Lost) == 0, "A blink behind cover does not break the aim");
        (log, aim) = Run(new SniperAim(), 3f, t => t < 1f);
        Check(log.Any(e => e.step == SniperAim.Step.Lost && Near(e.t, 1f + SniperAim.Blind, 0.05)) && aim.State == SniperAim.Phase.Watching, "Half a second out of sight breaks it");
        (log, aim) = Run(new SniperAim(), 2.4f, t => t < 1.75f);
        Check(log.Any(e => e.step == SniperAim.Step.Fired), "A locked shot goes off even if you duck at the last moment");

        var a = new SniperAim();
        Run(a, 1f, t => true);
        Check(a.Disturb() && a.State == SniperAim.Phase.Resting, "Hitting a sniper who aims at you brings the rifle down");
        var (l2, _) = Run(a, 6f, t => true, t0: 1f);
        Check(l2.First(e => e.step == SniperAim.Step.Raised).t - 1f >= SniperAim.Shaken - 0.05f
              && Near(l2.First(e => e.step == SniperAim.Step.Fired).t - l2.First(e => e.step == SniperAim.Step.Raised).t, SniperAim.FirstAim, 0.05),
              "After being hit the aim starts over, slow");
        Check(!new SniperAim().Disturb(), "A sniper at rest has no aim to break");

        Check(!TowerSnipers.InRange(10f, false) && TowerSnipers.InRange(40f, false) && TowerSnipers.InRange(140f, false) && !TowerSnipers.InRange(100f, true)
              && TowerSnipers.InRange(80f, true) && !TowerSnipers.InRange(160f, false), "Snipers shoot from 18 to 150 m, 90 at night");
        Check(TowerSnipers.Appear > TowerSnipers.Furthest && TowerSnipers.Vanish > TowerSnipers.Appear + 20f, "Snipers are there before they can shoot and leave only well beyond");
    }

    // ------------------------------------------------------------------ the towers
    static void TowerChecks()
    {
        int with = Enumerable.Range(1, 20000).Count(s => TowerSnipers.Count(s, false, 1.2f) > 0);
        Check(Near(with / 20000.0, TowerSnipers.Share / 100.0, 0.02), "About two towers in three have a sniper", $"{with / 200.0:0.0}%");
        Check(Enumerable.Range(1, 500).All(s => TowerSnipers.Count(s, true, 1f) >= 1), "The tower on the horizon always has one");
        Check(Enumerable.Range(1, 500).All(s => TowerSnipers.Count(s, true, 1.2f) == 1 && TowerSnipers.Count(s, true, 2f) == 2), "Two snipers only in dangerous lands");
        bool posts = true, apart = true; int roofs = 0, n = 0;
        for (int s = 1; s <= 3000; s++)
        {
            for (int levels = 1; levels <= 9; levels += 2)
            {
                var a = TowerSnipers.PostOf(s, 0, levels);
                var b = TowerSnipers.PostOf(s, 1, levels);
                foreach (var p in new[] { a, b })
                {
                    posts &= p.Corner >= 0 && p.Corner < TowerSnipers.RoofPosts && (p.Side == 1 || p.Side == -1);
                    posts &= p.Roof ? p.Level == levels - 1 : p.Level >= 1 && p.Level <= Math.Min(levels - 1, TowerSnipers.HighestBalcony);
                }
                apart &= !(a.Roof && b.Roof && a.Corner == b.Corner) && !(!a.Roof && !b.Roof && a.Level == b.Level && a.Side == b.Side);
                n++; if (a.Roof) roofs++;
            }
        }
        Check(posts, "Every post is a roof corner or a balcony that exists");
        Check(apart, "Two snipers of a tower never share a post");
        Check(roofs > n / 2, "The first sniper is mostly on the roof", $"{100.0 * roofs / n:0}%");
        var spots = TowerSnipers.RoofSpots(new[] { 66, 117, 166, 217 }, new[] { 66, -183, 166, -83 }, new[] { 266, -83, 366, 117 });
        Check(spots.Length == TowerSnipers.RoofPosts && spots.All(p => p.x >= 66 && p.x <= 366 && p.z >= -183 && p.z <= 217), "Roof posts lie on the tower");
        Check(spots.All(p => p.x == 359 || p.x == 73 || p.z == 210 || p.z == -176), "Roof posts stand at an outer parapet",
              string.Join(" ", spots.Select(p => $"({p.x},{p.z})")));
    }
}
