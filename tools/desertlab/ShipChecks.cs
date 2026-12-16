using System;
using System.Collections.Generic;
using System.Linq;
using PryingEyes.Deserto;

// The island-ships of the pirates (Rules/Desert/DesertSkyShips*.cs): their three floors and the stairwell, the rock worked to
// hold them, the guns, the crew and the haulers, and how a ship sails.
static partial class Program
{
    static void SkyShips(int worlds)
    {
        // ---- the floors
        float rise = DesertSkyShips.Rise, slope = DesertSkyShips.Slope;
        Check("SHIP_STAIRS_WALKABLE", slope >= 18f && slope <= 35f && rise <= 2.6f, $"{DesertSkyShips.Flights} flights of {rise:F2} m over {DesertSkyShips.Run:F1} m: {slope:F1}°", "18° to 35°");
        float overFlight = 2f * rise - DesertSkyShips.Slab;
        Check("SHIP_STAIRS_HEADROOM", overFlight >= 2.1f, $"{overFlight:F2} m between a flight and the one over it", ">= 2.1 m");
        Check("SHIP_HOLD_ON_A_LANDING", DesertSkyShips.BowEnd(DesertSkyShips.HoldLevel) && DesertSkyShips.HoldFloor == DesertSkyShips.LevelY(DesertSkyShips.HoldLevel)
            && DesertSkyShips.HoldHigh >= 2.6f && DesertSkyShips.HoldCeiling < DesertIsland.DeckY - 0.6f,
            $"hold floor {DesertSkyShips.HoldFloor:F2}, ceiling {DesertSkyShips.HoldCeiling:F2}, on the bow landing of level {DesertSkyShips.HoldLevel}", "a bow landing, 2.6 m high, under the deck");
        Check("SHIP_HULL_UNDER_THE_WELL", DesertSkyShips.BowEnd(DesertSkyShips.Flights) && DesertSkyShips.HullZ0 < DesertSkyShips.WellZ0 - 3f
            && DesertSkyShips.HullZ1 > DesertSkyShips.WellZ1 + 2f && DesertSkyShips.HullHalfX > DesertSkyShips.WellHalfX + 1.5f
            && DesertSkyShips.LandingZ > DesertSkyShips.WellZ1 + 0.8f && DesertSkyShips.Headroom >= 2.8f,
            $"gun deck {DesertSkyShips.GunDeck:F1} under a sole at {DesertSkyShips.Sole:F1}; the well's foot opens to the bow, the rope lands at z {DesertSkyShips.LandingZ:F1}",
            "the well's foot on the hull, room to stand, a landing clear of it");

        var guns = DesertSkyShips.Guns();
        bool gunsRight = guns.Length == 4 && guns.All(g => Math.Abs(g.x) < DesertSkyShips.HullHalfX && Math.Abs(g.outX) == 1f && g.outZ == 0f && Math.Sign(g.x) == Math.Sign(g.outX)
            && g.y == DesertSkyShips.GunDeck && Math.Abs(g.GunnerX) < DesertSkyShips.HullHalfX - 0.5f
            && DesertSkyShips.OffRect(g.GunnerX, g.GunnerZ, -DesertSkyShips.WellHalfX, DesertSkyShips.WellZ0, DesertSkyShips.WellHalfX, DesertSkyShips.WellZ1) > 0.8f);
        Check("SHIP_BROADSIDE", gunsRight, $"{guns.Length} guns, two to a side, their gunners on the gun deck clear of the well", "4");

        var crew = DesertSkyShips.Crew();
        bool crewRight = crew[0].captain && crew.Count(h => h.captain) == 1, apart = true;
        foreach (var h in crew)
        {
            float wellOff = DesertSkyShips.OffRect(h.x, h.z, -DesertSkyShips.WellHalfX, DesertSkyShips.WellZ0, DesertSkyShips.WellHalfX, DesertSkyShips.WellZ1);
            crewRight &= wellOff > 0.8f && h.floor switch
            {
                DesertSkyShips.Floor.Hold => h.y == DesertSkyShips.HoldFloor && Math.Abs(h.x) < DesertSkyShips.HoldHalfX - 0.7f && h.z > DesertSkyShips.HoldZ0 + 0.7f && h.z < DesertSkyShips.WellZ0 - 0.7f,
                DesertSkyShips.Floor.Hull => h.y == DesertSkyShips.GunDeck && Math.Abs(h.x) < DesertSkyShips.HullHalfX - 0.5f && h.z > DesertSkyShips.HullZ0 && h.z < DesertSkyShips.HullZ1,
                _ => h.y >= 0f
            };
            DesertSkyShips.Beat(h, out float x0, out float z0, out float x1, out float z1);
            crewRight &= x0 <= h.x && h.x <= x1 && z0 <= h.z && h.z <= z1;
            foreach (var o in crew)
                if ((o.x != h.x || o.z != h.z) && o.y == h.y && Math.Abs(o.x - h.x) + Math.Abs(o.z - h.z) < 1.5f) apart = false;
        }
        DesertSkyShips.Chest(out float chestX, out float chestY, out float chestZ);
        crewRight &= chestY == DesertSkyShips.HoldFloor && crew.Where(h => h.floor == DesertSkyShips.Floor.Hold).All(h => Math.Abs(h.x - chestX) + Math.Abs(h.z - chestZ) > 1.5f);
        Check("SHIP_CREW_ON_THEIR_FLOORS", crewRight && apart, $"{crew.Length} hands: {crew.Count(h => h.floor == DesertSkyShips.Floor.Deck)} on deck, "
            + $"{crew.Count(h => h.floor == DesertSkyShips.Floor.Hold)} in the hold, {crew.Count(h => h.floor == DesertSkyShips.Floor.Hull)} on the gun deck; the chest in the hold", "each on its floor, apart, none in the well");

        // ---- the rock, worked, and the deck
        int[] seeds = { 1000, 12345, 7, 90210 };
        bool keel = true, sole = true, hatch = true, bottom = true, decks = true, lip = true;
        string why = "";
        float worstKeel = float.NegativeInfinity, worstSole = float.PositiveInfinity;
        for (int w = 0; w < worlds && w < seeds.Length; w++)
        {
            DesertWorld.Reset(seeds[w]);
            for (int d = 0; d < DesertSkyShips.Designs; d++)
            {
                var plan = DesertSkyShips.Plan(seeds[w], d);
                var raw = DesertSkyShips.Shrink(DesertIslandGen.Build(plan.seed), plan);
                var rock = DesertSkyShips.Carve(raw);
                lip &= rock.underFirst - rock.lipFirst == raw.underFirst - raw.lipFirst;
                for (float x = -DesertSkyShips.HoldHalfX; x <= DesertSkyShips.HoldHalfX + 1e-3f; x += 0.5f)
                    for (float z = DesertSkyShips.HoldZ0; z <= DesertSkyShips.WellZ0 + 1e-3f; z += 0.5f)
                        if (DesertSkyShips.Underside(rock, x, z, out float hi, out _))
                        {
                            worstKeel = Math.Max(worstKeel, hi);
                            keel &= hi <= DesertSkyShips.KeelLine + 0.05f;
                        }
                for (float x = -DesertSkyShips.HullHalfX - 0.5f; x <= DesertSkyShips.HullHalfX + 0.5f; x += 0.5f)
                    for (float z = DesertSkyShips.HullZ0 - DesertSkyShips.Prow; z <= DesertSkyShips.HullZ1 + 0.5f; z += 0.5f)
                        if (DesertSkyShips.Underside(rock, x, z, out _, out float lo))
                        {
                            worstSole = Math.Min(worstSole, lo);
                            sole &= lo >= DesertSkyShips.Sole - 0.05f;
                        }
                // the holes: nothing of the deck or the underside inside the well, the deck right up to it outside
                for (float x = -DesertSkyShips.WellHalfX + 0.1f; x < DesertSkyShips.WellHalfX; x += 0.4f)
                    for (float z = DesertSkyShips.WellZ0 + 0.1f; z < DesertSkyShips.WellZ1; z += 0.4f)
                    {
                        hatch &= !DesertSkyShips.Over(rock, 0, rock.lipFirst, x, z, out _, out _);
                        bottom &= !DesertSkyShips.Underside(rock, x, z, out _, out _);
                    }
                foreach (var (x, z) in new[] { (0f, DesertSkyShips.WellZ0 - 0.2f), (0f, DesertSkyShips.WellZ1 + 0.2f), (-DesertSkyShips.WellHalfX - 0.2f, 6f), (DesertSkyShips.WellHalfX + 0.2f, 6f) })
                    hatch &= DesertSkyShips.Over(rock, 0, rock.lipFirst, x, z, out _, out _);
                // the deck holds the hatch, the hold under it, the haulers' cleats and the crew
                void Holds(string what, float x, float z, float least)
                {
                    float inside = DesertSkyIslands.Inside(plan, x, z);
                    if (inside > least) return;
                    decks = false;
                    why += $" {what} of design {d} in world {seeds[w]} is {inside:F1} m inside;";
                }
                Holds("the hold's port bow corner", -DesertSkyShips.HoldHalfX, DesertSkyShips.HoldZ0, 4f);
                Holds("the hold's starboard bow corner", DesertSkyShips.HoldHalfX, DesertSkyShips.HoldZ0, 4f);
                Holds("the well's stern end", 0f, DesertSkyShips.WellZ1, 4f);
                for (int k = 0; k < DesertSkyShips.Haulers; k++)
                {
                    DesertSkyShips.Cleat(plan, k, out float cx, out float cz);
                    Holds($"cleat {k}", cx, cz, 0.6f);
                    if (cz > -DesertSkyShips.BowReach + 6f) Holds($"cleat {k} (too far aft at {cz:F1})", 0f, 1e4f, 0f);
                }
                foreach (var h in crew.Where(h => h.floor == DesertSkyShips.Floor.Deck)) Holds(h.kind, h.x, h.z, 3f);
            }
        }
        Check("SHIP_KEEL_UNDER_THE_HOLD", keel, $"the rock under the hold comes up to {worstKeel:F2} at most", $"<= {DesertSkyShips.KeelLine:F2}");
        Check("SHIP_SOLE_OVER_THE_HULL", sole, $"the rock over the hull comes down to {worstSole:F2} at least", $">= {DesertSkyShips.Sole:F2}");
        Check("SHIP_STAIRWELL_THROUGH_THE_ROCK", hatch && bottom && lip, $"hatch {hatch}, hole in the underside {bottom}, lip untouched {lip}", "both holes clean, the deck up to the hatch");
        Check("SHIP_DECK_HOLDS_ITS_WORKS", decks, decks ? "the hold, the well, the cleats and the deck's crew within the coast" : why, "all inside");

        // ---- the haulers
        bool files = true, angle = true;
        foreach (float over in new[] { 30f, 50f, 80f, 120f })
            for (int k = 0; k < DesertSkyShips.Haulers; k++)
            {
                DesertSkyShips.HaulerPlace(k, over, out float x, out float z);
                float cx = 0f, cz = -DesertSkyShips.BowReach;
                files &= z < -DesertSkyShips.BowReach - 10f;
                for (int o = 0; o < k; o++)
                {
                    DesertSkyShips.HaulerPlace(o, over, out float ox, out float oz);
                    files &= Math.Sqrt((ox - x) * (ox - x) + (oz - z) * (oz - z)) >= 2.4f;
                }
                float run = (float)Math.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz)), rope = (float)(Math.Atan2(over, run) * 180.0 / Math.PI);
                angle &= rope >= 30f && rope <= 62f;
            }
        Check("SHIP_HAULERS_IN_FILES", files && angle, "six men in two files ahead of the bow, their ropes rising between 30° and 62°", "apart, ahead");
        Check("SHIP_SLOWER_THAN_A_RUN", DesertSkyShips.Speed(DesertSkyShips.Haulers) < 5.9f * 0.6f && DesertSkyShips.Speed(0) == 0f
            && Enumerable.Range(1, DesertSkyShips.Haulers).All(n => DesertSkyShips.Speed(n) > DesertSkyShips.Speed(n - 1)),
            $"{DesertSkyShips.Speed(DesertSkyShips.Haulers):F2} m/s with all six, nothing with none", "under six tenths of a sprint; each man counts");

        // ---- the voyage
        var rng = new Random(5);
        bool course = true, unseen = true;
        float closest = float.MaxValue, farthest = 0f;
        for (int n = 0; n < 400; n++)
        {
            float px = (float)rng.NextDouble() * 2000f - 1000f, pz = (float)rng.NextDouble() * 2000f - 1000f;
            float look = (float)(rng.NextDouble() * Math.PI * 2.0);
            float lx = (float)Math.Cos(look), lz = (float)Math.Sin(look);
            DesertSkyShips.Course(px, pz, lx, lz, rng.NextDouble(), rng.NextDouble(), rng.NextDouble(), out float sx, out float sz, out float yaw);
            float far = (float)Math.Sqrt((sx - px) * (sx - px) + (sz - pz) * (sz - pz));
            course &= Math.Abs(far - DesertSkyShips.SpawnFar) < 0.5f;
            unseen &= ((sx - px) * lx + (sz - pz) * lz) / far <= (float)Math.Cos(69.9 * Math.PI / 180.0);
            float pass = DesertSkyShips.Passes(sx, sz, yaw, px, pz);
            closest = Math.Min(closest, pass);
            farthest = Math.Max(farthest, pass);
        }
        course &= closest >= DesertSkyShips.PassMin - 0.5f && farthest <= DesertSkyShips.PassMax + 0.5f;
        Check("SHIP_COURSE_PASSES_BY", course && unseen, $"from {DesertSkyShips.SpawnFar:F0} m out, behind or beside the look; passing {closest:F0} to {farthest:F0} m away",
            $"{DesertSkyShips.PassMin:F0} to {DesertSkyShips.PassMax:F0} m, never from in front");

        const float clearing = DesertSkyShips.FromIsland + 25f;
        float straight = DesertSkyShips.Yaw(0f, 1f);
        float skirted = DesertSkyShips.Skirt(0f, -DesertSkyShips.SpawnFar, straight, 0f, 0f, clearing);
        float clearance = DesertSkyShips.Passes(0f, -DesertSkyShips.SpawnFar, skirted, 0f, 0f);
        float away = DesertSkyShips.Skirt(0f, -60f, straight, 0f, 0f, clearing);
        Check("SHIP_COURSE_SKIRTS_HOME", Math.Abs(clearance - clearing) < 0.05f && DesertSkyShips.AheadZ(away) < -0.99f
            && DesertSkyShips.Skirt(0f, -DesertSkyShips.SpawnFar, away, 0f, 0f, clearing) == away,
            $"clears by {clearance:F1} m; steers outward from inside the circle", $"{clearing:F0} m and outward");

        float yaw0 = 0f, turned = yaw0;
        for (int s = 0; s < 10; s++) turned = DesertSkyShips.Turn(turned, (float)Math.PI * 0.9f, 1f);
        bool turns = Math.Abs(turned - 50f * (float)Math.PI / 180f) < 1e-3f && Math.Abs(DesertSkyShips.Turn(3.1f, -3.1f, 1f) - DesertSkyShips.Wrap(3.1f + 0.0832f)) < 0.01f;
        var ahead = new Site { fx0 = -10f, fx1 = 10f, fz0 = -90f, fz1 = -70f };
        var behind = new Site { fx0 = -10f, fx1 = 10f, fz0 = 70f, fz1 = 90f };
        var aside = new Site { fx0 = 200f, fx1 = 220f, fz0 = -90f, fz1 = -70f };
        var starboard = new Site { fx0 = 4f, fx1 = 24f, fz0 = -90f, fz1 = -70f };
        bool detours = DesertSkyShips.Detour(0f, 0f, 0f, new List<Site> { starboard }) > 0.05f
            && DesertSkyShips.Detour(0f, 0f, 0f, new List<Site> { behind, aside }) == 0f
            && Math.Abs(DesertSkyShips.Detour(0f, 0f, 0f, new List<Site> { ahead })) > 0.3f;
        Check("SHIP_TURNS_SLOWLY_AND_AROUND", turns && detours, $"ten seconds of turning: {turned * 180f / Math.PI:F0}°; a place to starboard ahead turns it to port", "5°/s; around what stands ahead");

        float deck = DesertSkyShips.DeckOver(30f);
        bool high = Math.Abs(deck + DesertSkyShips.HullBottom - 30f - DesertSkyShips.Clear) < 1e-3f
            && DesertSkyShips.Settle(50f, 80f, 1f) == 50f + DesertSkyShips.Climb && DesertSkyShips.Settle(50f, 20f, 1f) == 50f - DesertSkyShips.Sink;
        Check("SHIP_KEEPS_ITS_AIR", high, $"over a top at 30 m the deck is at {deck:F1}, the belly {DesertSkyShips.Clear:F0} m over it", "rises and sinks gently");

        // ---- dynamic desert wind, ship battle hull/chain shot, and pirate events (treasures, ghost galleon, flagship)
        DesertWind.Sample(77, 14f, 0f, out float wYaw, out float calmStr);
        DesertWind.Sample(77, 14f, 0.9f, out _, out float stormStr);
        float tailwind = DesertWind.SailBoost(wYaw, wYaw, stormStr);
        float headwind = DesertWind.SailBoost(wYaw + (float)Math.PI, wYaw, stormStr);
        Check("WIND_SAIL_BOOST", stormStr > calmStr && tailwind > 0.8f && headwind < 0f && tailwind > -headwind,
            $"tailwind +{tailwind:F2} m/s, headwind {headwind:F2} m/s", "tailwind boosts more than headwind drags, storms strengthen wind");

        float hull = DesertShipBattle.StandardHullMax;
        hull -= DesertShipBattle.HullDamageOf(DesertShipBattle.ShotKind.RoundShot) * 3f;
        bool burning = DesertShipBattle.IsBurning(hull, DesertShipBattle.StandardHullMax) && !DesertShipBattle.IsSunk(hull);
        hull -= DesertShipBattle.HullDamageOf(DesertShipBattle.ShotKind.RoundShot) * 2f;
        bool sunk = DesertShipBattle.IsSunk(hull);
        float slowed = DesertShipBattle.EffectiveShipSpeed(3f, 10f);
        Check("SHIP_BATTLE_HULL_AND_CHAIN", burning && sunk && slowed < 2f && DesertShipBattle.EffectiveShipSpeed(3f, 0f) == 3f,
            $"burning={burning}, sunk={sunk}, chained={slowed:F2} m/s", "round shots burn then sink; chain shots slow");

        DesertWorld.Reset(101);
        bool placed = PirateEvents.TryPlaceTreasure(0f, 0f, 55, out PirateEvents.TreasureSite site);
        bool dry = placed && !DesertWorld.LakeAt(site.X, site.Z, out _, out _);
        Check("PIRATE_EVENTS_TREASURE_GHOST_FLAGSHIP", dry
            && PirateEvents.CanSpawnGhostGalleon(0.7f, 0.5f) && !PirateEvents.CanSpawnGhostGalleon(0.1f, 0.5f)
            && PirateEvents.ShouldSpawnFlagship(3, false, false) && !PirateEvents.ShouldSpawnFlagship(2, false, false),
            $"treasure=({site.X:F0},{site.Z:F0}) dry={dry}", "dry treasure site, night-storm ghost galleon, flagship at 3 ships");
    }
}
