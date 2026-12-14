using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using PryingEyes;
using PryingEyes.Deserto;
using PryingEyes.Proc;

// The places: buildings, stacks, the world of sites, regions, buttes and the cathedral's plan.
static partial class Program
{
    static readonly List<Site> sitesNearby = new List<Site>();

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
}
