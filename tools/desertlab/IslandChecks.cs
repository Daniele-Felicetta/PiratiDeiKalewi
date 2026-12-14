using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using PryingEyes;
using PryingEyes.Deserto;
using PryingEyes.Proc;

// The flying island: its body, scenery, yard, lift and slide; and the other islands of the sky.
static partial class Program
{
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

    /// <summary>The air round the islands of the sky: the columns that lift a wingsuit beside each island, the lines strung
    /// between them, and that every island can be reached from home through the air.</summary>
    static void SkyAir(int seeds)
    {
        var near = new List<Site>(16);
        int[] worlds = { 1000, 12345, 7, 90210, 31, 555, 2024, 8 };
        bool columnsClear = true, columnsLift = true, linesSound = true, linesDown = true, anchorsOnDeck = true, treesClear = true;
        int worldsSeen = 0, linesStrung = 0, joinedAll = 0, unreachable = 0;
        float leastAir = float.MaxValue, longest = 0f, leastOverDeck = float.MaxValue, leastBesideHigh = float.MaxValue, worstArrival = float.MaxValue;
        string lost = null;
        static float Far(float dx, float dz) => (float)Math.Sqrt(dx * dx + dz * dz);
        float home = DesertIsland.FloorY + DesertIsland.DeckY;
        for (int w = 0; w < seeds && w < worlds.Length; w++)
        {
            DesertWorld.Reset(worlds[w]);
            for (int growth = 0; growth < 3; growth++, worldsSeen++)
            {
                var isles = DesertSkyIslands.Place(worlds[w], growth);
                var air = DesertSkyIslands.Thermals(isles);
                var lines = DesertSkyIslands.Lines(isles);
                int n = isles.Length;
                // the coast of each island, every 5 degrees (world)
                var coasts = new (float x, float z)[n][];
                for (int k = 0; k < n; k++)
                {
                    coasts[k] = new (float, float)[72];
                    for (int a = 0; a < 72; a++)
                    {
                        float c = (float)Math.Cos(a * Math.PI / 36.0), s = (float)Math.Sin(a * Math.PI / 36.0);
                        float r = DesertSkyIslands.CoastAlong(isles[k], c, s);
                        coasts[k][a] = (isles[k].x + c * r, isles[k].z + s * r);
                    }
                }
                float Nearest(int k, float x, float z)
                {
                    float best = float.MaxValue;
                    foreach (var p in coasts[k]) best = Math.Min(best, Far(p.x - x, p.z - z));
                    return best;
                }

                // the columns: clear of everything, and a glide from the top of each comes down on its island's deck
                for (int k = 0; k < n; k++)
                {
                    var t = air[k];
                    columnsClear &= t.isle == k && DesertSkyIslands.ThermalClear(t, isles, near)
                        && Nearest(k, t.x, t.z) >= DesertSkyIslands.ThermalRadius + 2f;
                    float arrival = DesertSkyIslands.ThermalCeiling(t) - Nearest(k, t.x, t.z) / DesertSkyIslands.GlideRatio - DesertSkyIslands.DeckHeight(isles[k]);
                    worstArrival = Math.Min(worstArrival, arrival);
                    columnsLift &= arrival >= 2f;
                }

                // the lines: a tree, sound all along, coming down into the post, their feet on the deck and clear of the trees
                linesStrung += lines.Length;
                if (lines.Length == n - 1) joinedAll++;
                foreach (var l in lines)
                {
                    var hi = isles[l.upper];
                    var lo = isles[l.lower];
                    longest = Math.Max(longest, l.length);
                    linesDown &= DesertSkyIslands.EndSlope(l) < -0.5f;
                    anchorsOnDeck &= DesertSkyIslands.Inside(hi, l.footX, l.footZ) >= DesertSkyIslands.BoomIn - 0.3f
                        && DesertSkyIslands.Inside(hi, l.landX, l.landZ) >= DesertSkyIslands.BoomIn + 1.5f
                        && DesertSkyIslands.Inside(hi, l.ax - hi.x, l.az - hi.z) <= 0.3f - DesertSkyIslands.LineOut
                        && DesertSkyIslands.Inside(lo, l.postX, l.postZ) >= DesertSkyIslands.PostIn - 0.3f
                        && Far(l.footX - hi.outX * hi.edge, l.footZ - hi.outZ * hi.edge) >= 9.9f
                        && Far(l.postX - lo.outX * lo.edge, l.postZ - lo.outZ * lo.edge) >= 9.9f
                        && Math.Abs(DesertSkyIslands.AlongAt(l, 1f) - l.length) < 0.01f;
                    for (float along = 0f; along <= l.length; along += 2f)
                    {
                        DesertSkyIslands.LineAt(l, along, out float x, out float y, out float z);
                        linesSound &= !DesertSkyIslands.OnTheWayAt(x, z, 4f);
                        float inHi = DesertSkyIslands.Inside(hi, x - hi.x, z - hi.z);
                        if (inHi > -3f)
                        {
                            // close beside the higher island: never over its deck, the rider's feet never under its coast
                            leastBesideHigh = Math.Min(leastBesideHigh, y - DesertSkyIslands.LineFeet - DesertSkyIslands.DeckHeight(hi));
                            linesSound &= inHi <= -1f;
                            continue;
                        }
                        if (DesertSkyIslands.Inside(lo, x - lo.x, z - lo.z) > -3f)
                        {
                            leastOverDeck = Math.Min(leastOverDeck, y - DesertSkyIslands.DeckHeight(lo));
                            continue;
                        }
                        for (int o = 0; o < n; o++)
                            if (o != l.upper && o != l.lower && Nearest(o, x, z) < 8f) linesSound = false;
                        leastAir = Math.Min(leastAir, y - DesertSkyIslands.LineFeet - DesertSkyIslands.TopUnder(x, z, near));
                    }
                }
                for (int k = 0; k < n; k++)
                {
                    var trees = DesertSkyIslands.Trees(isles[k], lines);
                    bool grows = isles[k].kind == DesertSkyIslands.Kind.Palms || isles[k].kind == DesertSkyIslands.Kind.Coral || isles[k].kind == DesertSkyIslands.Kind.Mushrooms;
                    treesClear &= trees.All(p => !DesertSkyIslands.NearAnchor(isles[k], lines, p.x, p.z, 4.4f)) && (!grows || trees.Count >= 7);
                }

                // from home, gliding from its deck, circling up the columns and riding the lines, every island is reached
                var reached = new bool[n];
                var queue = new Queue<int>();
                for (int k = 0; k < n; k++)
                {
                    float toDeck = float.MaxValue;
                    foreach (var p in coasts[k]) toDeck = Math.Min(toDeck, DesertIsland.RoundedBox(p.x, p.z));
                    var t = air[k];
                    float toColumn = DesertIsland.RoundedBox(t.x, t.z) - DesertSkyIslands.ThermalRadius * 0.5f;
                    bool glide = home - toDeck / DesertSkyIslands.GlideRatio >= DesertSkyIslands.DeckHeight(isles[k]) + 2f;
                    bool rise = home - toColumn / DesertSkyIslands.GlideRatio >= t.ground + DesertSkyIslands.ThermalFadeFoot + 4f;
                    if (glide || rise) { reached[k] = true; queue.Enqueue(k); }
                }
                while (queue.Count > 0)
                {
                    int k = queue.Dequeue();
                    float deck = DesertSkyIslands.DeckHeight(isles[k]);
                    for (int m = 0; m < n; m++)
                    {
                        if (reached[m]) continue;
                        var t = air[m];
                        float toColumn = float.MaxValue;
                        foreach (var p in coasts[k]) toColumn = Math.Min(toColumn, Far(p.x - t.x, p.z - t.z) - DesertSkyIslands.ThermalRadius * 0.5f);
                        bool rise = deck - toColumn / DesertSkyIslands.GlideRatio >= t.ground + DesertSkyIslands.ThermalFadeFoot + 4f;
                        bool strung = lines.Any(l => (l.upper == k && l.lower == m) || (l.upper == m && l.lower == k));
                        if (rise || strung) { reached[m] = true; queue.Enqueue(m); }
                    }
                }
                for (int k = 0; k < n; k++)
                    if (!reached[k])
                    {
                        unreachable++;
                        lost ??= $"{isles[k].name} in world {worlds[w]} (growth {growth})";
                    }
            }
        }
        Check("SKY_COLUMNS_STAND_CLEAR", columnsClear, $"{worldsSeen} worlds: each island has its column of rising air, on dry open sand, away from every rock and off the way of the player's island");
        Check("SKY_COLUMNS_CARRY_A_WINGSUIT_ONTO_THE_DECK", columnsLift, $"from the top of each column a glide comes down at least {worstArrival:F1} m over its island's deck");
        Check("SKY_LINES_JOIN_THE_ISLANDS", joinedAll * 10 >= worldsSeen * 8 && linesStrung >= worldsSeen * 3,
            $"{linesStrung} lines in {worldsSeen} worlds, all five islands joined in {joinedAll}; the longest {longest:F0} m (at most {DesertSkyIslands.LineMost:F0})");
        Check("SKY_LINES_ARE_STRUNG_CLEAR", linesSound && leastAir >= DesertSkyIslands.LineClearance - 0.5f,
            $"never across the way of the player's island nor past another island; a rider's feet at least {leastAir:F1} m over the sand and what stands on it");
        Check("SKY_LINES_COME_DOWN_INTO_THEIR_POSTS", linesDown && leastOverDeck >= DesertSkyIslands.PostHeight - 0.25f && leastBesideHigh >= -0.35f,
            $"over the lower deck a line is never lower than {leastOverDeck:F2} m (the post is {DesertSkyIslands.PostHeight} m); beside the higher coast a rider's feet are never more than {Math.Max(0f, -leastBesideHigh):F2} m under it");
        Check("SKY_LINES_STAND_ON_THE_DECKS", anchorsOnDeck && treesClear, "booms and posts inside the coasts, the arms out over them, away from the davits; no tree on them; the growths keep their woods");
        Check("SKY_ISLANDS_ARE_ALL_REACHED_THROUGH_THE_AIR", unreachable == 0,
            unreachable == 0 ? "from home every island is reached by gliding, circling up the columns and riding the lines" : $"{unreachable} islands out of reach, first {lost}");
    }

    /// <summary>The swivel guns on the coasts of the islands of the sky: where they stand, their gunners, and that a ball
    /// aimed with the lead strikes what it was aimed at.</summary>
    static void SkyGuns(int seeds)
    {
        int[] worlds = { 1000, 12345, 7, 90210, 31, 555, 2024, 8 };
        bool onCoast = true, clear = true, gunners = true;
        bool beatsOnDeck = true, beatsRoom = true;
        int beats = 0;
        float leastBeat = float.MaxValue, gunnerMost = 0f;
        int isles = 0, armed = 0, guns = 0;
        static float Far(float dx, float dz) => (float)Math.Sqrt(dx * dx + dz * dz);
        for (int w = 0; w < seeds && w < worlds.Length; w++)
        {
            DesertWorld.Reset(worlds[w]);
            for (int growth = 0; growth < 3; growth++)
            {
                var all = DesertSkyIslands.Place(worlds[w], growth);
                var lines = DesertSkyIslands.Lines(all);
                foreach (var i in all)
                {
                    isles++;
                    var set = DesertSkyIslands.Guns(i, lines);
                    guns += set.Length;
                    if (set.Length == DesertSkyIslands.GunCount(i.kind)) armed++;
                    DesertSkyIslands.Landing(i, out float landX, out float landZ);
                    DesertSkyIslands.Camp(i, out float campX, out float campZ);
                    var trees = DesertSkyIslands.Trees(i, lines);
                    foreach (var g in set)
                    {
                        float inside = DesertSkyIslands.Inside(i, g.x, g.z);
                        onCoast &= inside > 1.6f && inside < 3.5f && DesertSkyIslands.Inside(i, g.GunnerX, g.GunnerZ) >= 3f;
                        clear &= Far(g.x - landX, g.z - landZ) >= 6f && Far(g.x - campX, g.z - campZ) >= 6f
                            && Far(g.x - i.outX * i.edge, g.z - i.outZ * i.edge) >= 8f && !DesertSkyIslands.NearAnchor(i, lines, g.x, g.z, 4.9f)
                            && trees.All(t => Far(t.x - g.x, t.z - g.z) >= 3.4f);
                    }
                    var hands = DesertSkyIslands.Gunners(i, set);
                    foreach (var (h, most) in DesertSkyIslands.Crew(i).Select(h => (h, DesertSkyIslands.CrewBeat))
                                 .Concat(hands.Select(h => (h, DesertSkyIslands.GunnerBeat))))
                    {
                        beats++;
                        DesertSkyIslands.Beat(i, h.x, h.z, most, out float x0, out float z0, out float x1, out float z1);
                        beatsRoom &= x0 <= h.x && x1 >= h.x && z0 <= h.z && z1 >= h.z;
                        for (float bx = x0; bx <= x1 + 0.01f; bx += 0.5f)
                            for (float bz = z0; bz <= z1 + 0.01f; bz += 0.5f)
                                beatsOnDeck &= DesertSkyIslands.Inside(i, bx, bz) >= DesertSkyIslands.BeatInside - 0.35f;
                        if (most == DesertSkyIslands.CrewBeat) leastBeat = Math.Min(leastBeat, x1 - x0);
                        else gunnerMost = Math.Max(gunnerMost, Far(x1 - h.x, z1 - h.z));
                    }
                    gunners &= hands.Length == set.Length && hands.All(h => h.title == null && (h.kind == "Predone" || h.kind == "Soldato"));
                }
            }
        }

        // a ball aimed with the lead at a glider, at a climber and at someone standing still strikes within a metre
        float worstMiss = 0f;
        int aimed = 0;
        var cases = new (float tx, float ty, float tz, float vx, float vy, float vz)[]
        {
            (60f, -20f, 30f, 0f, 0f, 0f), (40f, -35f, -70f, 9.5f, -3.8f, 2f), (-90f, 10f, 20f, 0f, 1.6f, 0f),
            (25f, -5f, 10f, -12f, 0f, 9f), (110f, -30f, 0f, 0f, -6f, 14f)
        };
        foreach (var c in cases)
        {
            if (!DesertSkyIslands.Lead(0f, 0f, 0f, c.tx, c.ty, c.tz, c.vx, c.vy, c.vz, out float dx, out float dy, out float dz, out float time)) continue;
            aimed++;
            float x = 0f, y = 0f, z = 0f, ux = dx * DesertSkyIslands.BallSpeed, uy = dy * DesertSkyIslands.BallSpeed, uz = dz * DesertSkyIslands.BallSpeed;
            const float step = 1f / 240f;
            for (float t = 0f; t < time; t += step)
            {
                x += ux * step;
                z += uz * step;
                uy -= DesertSkyIslands.BallFall * step;
                y += uy * step;
            }
            float miss = (float)Math.Sqrt(Math.Pow(x - (c.tx + c.vx * time), 2) + Math.Pow(y - (c.ty + c.vy * time), 2) + Math.Pow(z - (c.tz + c.vz * time), 2));
            worstMiss = Math.Max(worstMiss, miss);
        }
        bool steep = !DesertSkyIslands.Lead(0f, 0f, 0f, 5f, -60f, 0f, 0f, 0f, 0f, out _, out _, out _, out _);

        Check("SKY_GUNS_STAND_ON_THE_COASTS", onCoast && clear && armed * 10 >= isles * 9,
            $"{guns} guns on {isles} islands, {armed} with all theirs: on the deck by the coast, their gunners inside, clear of the rope, the camp, the lines and the trees");
        Check("SKY_GUNS_HAVE_GUNNERS", gunners, "a gunman of the crew beside each gun, none of them the captain");
        Check("SKY_CREWS_WANDER_ON_THE_DECK", beatsOnDeck && beatsRoom,
            $"{beats} hands: each wanders in a square round its spot that is all {DesertSkyIslands.BeatInside} m inside the coast; the least crew square {leastBeat:F1} m, gunners within {gunnerMost:F1} m of their posts");
        Check("SKY_GUN_BALLS_STRIKE_WHERE_AIMED", aimed == cases.Length && worstMiss < 1f && steep,
            $"{aimed}/{cases.Length} aimed with the lead, the worst {worstMiss:F2} m off; nothing straight under the barrel");
    }
}
