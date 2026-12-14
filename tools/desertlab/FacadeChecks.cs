using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using PryingEyes;
using PryingEyes.Deserto;
using PryingEyes.Proc;

// What is seen from outdoors: towers, theatres and the cathedral's masonry.
static partial class Program
{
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
}
