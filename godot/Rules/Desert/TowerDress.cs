using System;
using System.Collections.Generic;
using PryingEyes.Proc;

namespace PryingEyes.Deserto
{
    /// <summary>The four kinds of desert tower: a fortress keep of sandstone, the bell tower of a church, a tall palace of warm stone and the brick ward of a sanatorium.</summary>
    public enum TowerKind { Keep, Belfry, Palace, Ward }

    /// <summary>The shapes of a window in a tower wall.</summary>
    public enum Pane { Slit, Cross, Square, Tall, Arched, Lancet, Twin, Eye, Louvre, Barred }

    /// <summary>What fills a window: glass (dark by day), glass with a light behind it, a wall of rubble or brick, jagged remains, planks, shutters closed, open, one ajar, one hanging.</summary>
    public enum Fill { Glass, Lit, Walled, Broken, Boarded, Closed, Open, Ajar, Hanging }

    public enum ScarKind { Patch, Crack, Putlog, Anchor }

    /// <summary>What one tower looks like from outside: everything that changes from a tower to another.</summary>
    public sealed class TowerLook
    {
        public TowerKind kind;
        public bool ruined;
        public int seed;
        /// <summary>Which of the colours of its stone or brick.</summary>
        public int tint;
        /// <summary>A string course runs above every 'stringEvery' floors, the first above floor 'stringShift'.</summary>
        public int stringEvery, stringShift;
        /// <summary>Metres between two columns of windows.</summary>
        public float pitch;
        /// <summary>Courses of dressed stone (0.54 m each, the climbing course) at the foot.</summary>
        public int baseCourses;
        /// <summary>The variant of the crown: notched merlons on a keep, urns instead of balls on a palace, pinnacles on every corner of a bell tower.</summary>
        public bool ornate;
        /// <summary>Drain pipes run down some walls.</summary>
        public bool pipes;
        public float BaseHeight => baseCourses * Ashlar.Course;
    }

    /// <summary>A window drawn on a wall: the axis along the stretch, its half width, sill and highest point (m above the floor).</summary>
    public struct TowerWindow
    {
        public float c, hw, sill, head;
        public Pane pane;
        public Fill fill;
        public int variant;
    }

    /// <summary>The damage and the iron of a wall: a patch of repair or fallen facing (x, y its middle, w by h), a crack from y up to y + h, a scaffold hole, an iron anchor plate.</summary>
    public struct TowerScar
    {
        public ScarKind kind;
        public float x, y, w, h;
        public int seed;
    }

    /// <summary>The outside of a desert tower (no Unity, checked by <c>tools/desertlab</c>): which kind it is, where the windows are on each stretch of outside wall and what fills them, where the
    /// facing has fallen and the cracks run. Only the look: the floor plans, the real openings, the way in and the climb are the generator's (Scripts/Proc/FloorBuilder.Tower.cs draws it).</summary>
    public static class TowerDress
    {
        /// <summary>The height of a floor (PlanGen.LevelHeight).</summary>
        public const float Floor = 5.4f;
        /// <summary>How close to the end of a stretch a window may reach, with its frame.</summary>
        public const float EndGap = 0.12f;
        public const int Tints = 3;

        static int Mix(int a, int b, int c)
        {
            unchecked { return (a * 73856093) ^ (b * 19349663) ^ (c * 83492791); }
        }

        /// <summary>A key of one stretch of outside wall of a tower: the same on every floor (the floors share the plan).</summary>
        public static int Run(int room, int side, int a0) => room * 4 + side + a0 * 64;

        public static TowerLook LookFor(int seed, bool church, bool sanatorium, bool ruined)
        {
            var r = new Rng(Mix(seed, 11, 3));
            var k = new TowerLook { seed = seed, ruined = ruined };
            k.kind = church ? TowerKind.Belfry : sanatorium ? (r.Chance(0.7) ? TowerKind.Ward : TowerKind.Keep) : (r.Chance(0.5) ? TowerKind.Keep : TowerKind.Palace);
            k.tint = r.Range(0, Tints);
            switch (k.kind)
            {
                case TowerKind.Keep:
                    k.stringEvery = r.Range(3, 5); k.pitch = r.Range(3.9f, 4.4f); k.baseCourses = 6; k.ornate = r.Chance(0.5); break;
                case TowerKind.Belfry:
                    k.stringEvery = 2; k.pitch = r.Range(3.3f, 3.8f); k.baseCourses = 5; k.ornate = r.Chance(0.6); break;
                case TowerKind.Palace:
                    k.stringEvery = r.Chance(0.4) ? 1 : 2; k.pitch = r.Range(3.0f, 3.4f); k.baseCourses = 7; k.ornate = r.Chance(0.6); k.pipes = r.Chance(0.4); break;
                default:
                    k.stringEvery = 2; k.pitch = r.Range(2.9f, 3.3f); k.baseCourses = 3; k.ornate = r.Chance(0.5); k.pipes = true; break;
            }
            k.stringShift = r.Range(0, k.stringEvery);
            return k;
        }

        /// <summary>The axes of the columns of windows on a stretch 'len' metres long: the same on every floor.</summary>
        public static void Columns(TowerLook k, float len, List<float> into)
        {
            into.Clear();
            const float margin = 1.55f;        // clear of what dresses the corners, even for the widest window
            if (len < 1.7f) return;
            if (len < k.pitch + 2f * margin) { into.Add(len * 0.5f); return; }
            int n = (int)Math.Floor((len - 2f * margin) / k.pitch) + 1;
            for (int i = 0; i < n; i++) into.Add(margin + (len - 2f * margin) * i / (n - 1));
        }

        public static float HalfWidth(Pane p)
        {
            switch (p)
            {
                case Pane.Slit: return 0.09f;
                case Pane.Cross: return 0.07f;
                case Pane.Square: return 0.45f;
                case Pane.Tall: return 0.55f;
                case Pane.Arched: return 0.48f;
                case Pane.Lancet: return 0.38f;
                case Pane.Twin: return 0.82f;
                case Pane.Eye: return 0.45f;
                case Pane.Louvre: return 0.80f;
                default: return 0.50f;
            }
        }

        /// <summary>The width of the stone frame on each side of the opening.</summary>
        public static float Frame(Pane p)
        {
            switch (p)
            {
                case Pane.Slit: return 0.22f;
                case Pane.Cross: return 0.36f;
                case Pane.Square: return 0.16f;
                case Pane.Tall: return 0.18f;
                case Pane.Arched: return 0.20f;
                case Pane.Lancet: return 0.18f;
                case Pane.Twin: return 0.20f;
                case Pane.Eye: return 0.20f;
                case Pane.Louvre: return 0.24f;
                default: return 0.18f;
            }
        }

        public static void Heights(Pane p, out float sill, out float head)
        {
            switch (p)
            {
                case Pane.Slit: sill = 1.60f; head = 3.00f; break;
                case Pane.Cross: sill = 1.50f; head = 3.10f; break;
                case Pane.Square: sill = 1.35f; head = 2.45f; break;
                case Pane.Tall: sill = 1.00f; head = 3.15f; break;
                case Pane.Arched: sill = 1.15f; head = 3.25f; break;
                case Pane.Lancet: sill = 1.00f; head = 3.75f; break;
                case Pane.Twin: sill = 1.05f; head = 3.90f; break;
                case Pane.Eye: sill = 1.95f; head = 2.85f; break;
                case Pane.Louvre: sill = 0.90f; head = 4.30f; break;
                default: sill = 1.35f; head = 2.65f; break;
            }
        }

        public static bool Shutters(Fill f) => f == Fill.Closed || f == Fill.Open || f == Fill.Ajar || f == Fill.Hanging;

        /// <summary>How far the window and what hangs on it reach from its axis along the wall.</summary>
        public static float HalfSpan(in TowerWindow w)
        {
            float span = w.hw + Frame(w.pane) + 0.08f;
            if (w.fill == Fill.Open || w.fill == Fill.Hanging) span = Math.Max(span, w.hw + Frame(w.pane) + w.hw + 0.04f);
            return span;
        }

        /// <summary>The bottom and top of what the window covers (sill stone to arch or pediment).</summary>
        public static void Reach(in TowerWindow w, out float lo, out float hi)
        {
            lo = w.sill - 0.22f;
            hi = w.head + (w.pane == Pane.Tall ? 0.72f : 0.40f);
        }

        static bool Free(float x0, float x1, IReadOnlyList<(float a, float b)> taken)
        {
            if (taken != null)
                foreach (var t in taken) if (x1 > t.a && x0 < t.b) return false;
            return true;
        }

        static bool Fits(in TowerWindow w, float len, IReadOnlyList<(float a, float b)> taken, List<TowerWindow> before)
        {
            float span = HalfSpan(w);
            if (w.c - span < EndGap || w.c + span > len - EndGap) return false;
            if (!Free(w.c - span, w.c + span, taken)) return false;
            foreach (var o in before) if (w.c - span < o.c + HalfSpan(o) + 0.05f && w.c + span > o.c - HalfSpan(o) - 0.05f) return false;
            return true;
        }

        static bool PickPane(TowerLook k, int level, int levels, Rng r, out Pane pane)
        {
            // the zones of a tower, bottom to top: the ground floor, the two above it, the middle, the two under the top and the top
            int zone = level == 0 ? 0 : level == levels - 1 ? 4 : level >= levels - 3 ? 3 : level <= 2 ? 1 : 2;
            (Pane p, double w)[] table; double blank;
            switch (k.kind)
            {
                case TowerKind.Keep:
                    table = zone == 0 ? new[] { (Pane.Slit, .55), (Pane.Cross, .25), (Pane.Barred, .20) }
                          : zone == 1 ? new[] { (Pane.Slit, .45), (Pane.Cross, .20), (Pane.Square, .20), (Pane.Arched, .15) }
                          : zone == 2 ? new[] { (Pane.Slit, .20), (Pane.Cross, .10), (Pane.Arched, .40), (Pane.Square, .20), (Pane.Eye, .05), (Pane.Twin, .05) }
                          : zone == 3 ? new[] { (Pane.Arched, .35), (Pane.Twin, .40), (Pane.Slit, .10), (Pane.Eye, .15) }
                          : new[] { (Pane.Twin, .45), (Pane.Arched, .30), (Pane.Slit, .25) };
                    blank = zone == 0 ? .28 : zone == 1 ? .22 : zone == 2 ? .16 : .07;
                    break;
                case TowerKind.Belfry:
                    table = zone == 0 ? new[] { (Pane.Slit, .40), (Pane.Lancet, .35), (Pane.Barred, .25) }
                          : zone == 1 ? new[] { (Pane.Lancet, .50), (Pane.Slit, .20), (Pane.Cross, .15), (Pane.Eye, .15) }
                          : zone == 2 ? new[] { (Pane.Lancet, .56), (Pane.Arched, .20), (Pane.Eye, .09), (Pane.Twin, .10), (Pane.Slit, .05) }
                          : zone == 3 ? new[] { (Pane.Twin, .50), (Pane.Lancet, .35), (Pane.Eye, .15) }
                          : new[] { (Pane.Louvre, .90), (Pane.Twin, .10) };
                    blank = zone == 0 ? .25 : zone == 4 ? 0 : .08;
                    break;
                case TowerKind.Palace:
                    table = zone == 0 ? new[] { (Pane.Barred, .60), (Pane.Arched, .40) }
                          : zone == 1 ? new[] { (Pane.Tall, .75), (Pane.Arched, .25) }
                          : zone == 2 ? new[] { (Pane.Tall, .65), (Pane.Square, .15), (Pane.Arched, .20) }
                          : zone == 3 ? new[] { (Pane.Arched, .60), (Pane.Tall, .30), (Pane.Twin, .10) }
                          : new[] { (Pane.Eye, .55), (Pane.Square, .45) };
                    blank = zone == 0 ? .10 : .04;
                    break;
                default:
                    table = zone == 0 ? new[] { (Pane.Barred, .80), (Pane.Square, .20) }
                          : zone <= 2 ? new[] { (Pane.Tall, .55), (Pane.Barred, .30), (Pane.Square, .15) }
                          : zone == 3 ? new[] { (Pane.Arched, .50), (Pane.Tall, .40), (Pane.Eye, .10) }
                          : new[] { (Pane.Arched, .55), (Pane.Square, .25), (Pane.Eye, .20) };
                    blank = zone == 0 ? .15 : .05;
                    break;
            }
            pane = table[table.Length - 1].p;
            if (r.Chance(blank)) return false;
            double v = r.Value();
            foreach (var t in table) { v -= t.w; if (v < 0) { pane = t.p; break; } }
            return true;
        }

        static Fill PickFill(TowerLook k, Pane p, bool litFloor, Rng r)
        {
            double v = r.Value();
            if (p == Pane.Louvre) return v < (k.ruined ? 0.30 : 0.04) ? Fill.Broken : Fill.Glass;
            bool small = p == Pane.Slit || p == Pane.Cross;
            bool lit = litFloor ? r.Chance(small ? 0.30 : 0.60) : r.Chance(small ? 0.01 : 0.025);
            Fill open = lit && !k.ruined ? Fill.Lit : Fill.Glass;
            if (small) return v < (k.ruined ? 0.22 : 0.06) ? Fill.Walled : open;
            if (k.ruined)
            {
                if (v < 0.16) return Fill.Walled;
                if (v < 0.28) return Fill.Boarded;
                if (v < 0.64) return Fill.Broken;
                if (v < 0.73 && Takes(k, p)) return Fill.Hanging;
                return lit && r.Chance(0.2) ? Fill.Lit : Fill.Glass;
            }
            if (v < 0.08) return Fill.Walled;
            if (v < 0.11) return Fill.Boarded;
            if (v < 0.14) return Fill.Broken;
            if (Takes(k, p))
            {
                bool palace = k.kind == TowerKind.Palace;
                if (v < 0.14 + (palace ? 0.12 : 0.08)) return Fill.Closed;
                if (palace && v < 0.42) return Fill.Open;
                if (palace && v < 0.48) return Fill.Ajar;
                if (v < (palace ? 0.50 : 0.24)) return Fill.Hanging;
            }
            return open;
        }

        /// <summary>The measures of a window from its shape. The ground floor of a keep stands on a battered foot, so its loopholes sit higher.</summary>
        static void Size(TowerLook k, int level, ref TowerWindow w)
        {
            w.hw = HalfWidth(w.pane);
            Heights(w.pane, out w.sill, out w.head);
            if (level == 0 && k.kind == TowerKind.Keep) { w.sill += 0.5f; w.head += 0.5f; }
        }

        /// <summary>The windows that carry shutters: the plain and arched ones of a palace and of a keep.</summary>
        static bool Takes(TowerLook k, Pane p) => (k.kind == TowerKind.Palace || k.kind == TowerKind.Keep) && (p == Pane.Square || p == Pane.Tall || p == Pane.Arched);

        /// <summary>The windows of one stretch of wall on one floor. 'taken' are the lengths of the wall kept for something else (the real openings, a pipe, the portal): nothing is drawn there.</summary>
        public static void Windows(TowerLook k, int run, int level, int levels, float len, IReadOnlyList<(float a, float b)> taken, List<TowerWindow> into)
        {
            into.Clear();
            var columns = new List<float>();
            Columns(k, len, columns);
            bool litFloor = new Rng(Mix(k.seed, run, 1000 + level)).Chance(k.ruined ? 0.08 : 0.30);
            for (int i = 0; i < columns.Count; i++)
            {
                // the character of a column, the same on every floor: some are stairs lit by slits, some of a keep are blank wall
                var column = new Rng(Mix(k.seed, run, 100 + i));
                bool slits = k.kind != TowerKind.Palace && column.Chance(0.12);
                if (k.kind == TowerKind.Keep && column.Chance(0.07)) continue;
                var r = new Rng(Mix(k.seed, run * 61 + i, 7000 + level));
                if (!PickPane(k, level, levels, r, out Pane pane)) continue;
                if (slits && level > 0 && level < levels - 1) pane = r.Chance(0.7) ? Pane.Slit : Pane.Cross;
                var w = new TowerWindow { c = columns[i], pane = pane, variant = r.Range(0, 1000) };
                w.fill = PickFill(k, pane, litFloor, r);
                Size(k, level, ref w);
                if ((w.fill == Fill.Open || w.fill == Fill.Hanging) && !Fits(w, len, taken, into)) w.fill = Fill.Closed;
                if (!Fits(w, len, taken, into))
                {
                    w.pane = Pane.Slit; w.fill = w.fill == Fill.Lit ? Fill.Lit : Fill.Glass;
                    Size(k, level, ref w);
                    if (!Fits(w, len, taken, into)) continue;
                }
                into.Add(w);
            }
        }

        /// <summary>The damage and the iron of one stretch of wall on one floor, clear of its windows and of what is taken, no lower than 'yMin'.</summary>
        public static void Scars(TowerLook k, int run, int level, int levels, float len, float yMin, List<TowerWindow> windows, IReadOnlyList<(float a, float b)> taken, List<TowerScar> into)
        {
            into.Clear();
            var r = new Rng(Mix(k.seed, run, 5000 + level));
            bool Clear(float x0, float x1, float y0, float y1)
            {
                if (!Free(x0, x1, taken)) return false;
                foreach (var w in windows)
                {
                    Reach(w, out float lo, out float hi);
                    float span = HalfSpan(w) + 0.06f;
                    if (x1 > w.c - span && x0 < w.c + span && y1 > lo && y0 < hi) return false;
                }
                return true;
            }
            int patches = r.Chance(k.ruined ? 0.60 : 0.13) ? 1 : 0;
            if (k.ruined && r.Chance(0.30)) patches++;
            for (int n = 0; n < patches; n++)
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    float w = r.Range(0.6f, k.ruined ? 1.9f : 1.4f), h = r.Range(0.45f, k.ruined ? 1.4f : 1.0f);
                    if (len < 1.5f + w) continue;
                    float x = r.Range(0.75f + w * 0.5f, len - 0.75f - w * 0.5f), y = r.Range(yMin + h * 0.5f, Math.Max(yMin + h * 0.5f + 0.01f, 4.5f - h * 0.5f));
                    if (y + h * 0.5f > 4.6f || !Clear(x - w * 0.5f, x + w * 0.5f, y - h * 0.5f, y + h * 0.5f)) continue;
                    into.Add(new TowerScar { kind = ScarKind.Patch, x = x, y = y, w = w, h = h, seed = r.Range(0, 100000) });
                    break;
                }
            if (r.Chance(k.ruined ? 0.50 : 0.07))
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    if (len < 2.2f) break;
                    float x = r.Range(0.95f, len - 0.95f), y = r.Range(yMin, Math.Max(yMin + 0.01f, 2.6f)), h = r.Range(1.2f, 2.9f);
                    if (y + h > 5.0f || !Clear(x - 0.32f, x + 0.32f, y, y + h)) continue;
                    into.Add(new TowerScar { kind = ScarKind.Crack, x = x, y = y, w = 0.5f, h = h, seed = r.Range(0, 100000) });
                    break;
                }
            if (k.kind == TowerKind.Keep && level % 2 == 1)
                for (float x = 1.15f; x < len - 1.05f; x += 1.9f)
                    if (Clear(x - 0.14f, x + 0.14f, 4.28f, 4.56f)) into.Add(new TowerScar { kind = ScarKind.Putlog, x = x, y = 4.42f, w = 0.17f, h = 0.2f, seed = r.Range(0, 100000) });
            if (k.kind == TowerKind.Ward && level % 2 == 0 && level < levels - 1)
                for (float x = 1.2f; x < len - 1.1f; x += 3.6f)
                    if (Clear(x - 0.24f, x + 0.24f, 4.48f, 4.96f)) into.Add(new TowerScar { kind = ScarKind.Anchor, x = x, y = 4.72f, w = 0.44f, h = 0.44f, seed = r.Range(0, 100000) });
        }

        /// <summary>Where a drain pipe runs on this stretch (metres from its start), or a negative number.</summary>
        public static float Pipe(TowerLook k, int run, float len) => !k.pipes || len < 4.5f || new Rng(Mix(k.seed, run, 31)).Value() > 0.30 ? -1f : len - 0.50f;
    }
}
