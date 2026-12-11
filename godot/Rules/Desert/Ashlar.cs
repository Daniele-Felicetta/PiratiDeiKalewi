using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    /// <summary>Dressed stone masonry on one face of a wall: which stones, where, how far each stands out of the wall and which tone of stone it is cut from. Pure code (no Unity, checked by <c>tools/desertlab</c>):
    /// the cathedral of the desert is built with it, stone by stone (Scripts/Proc/FloorBuilder.Masonry.cs turns the stones into meshes). A face has its own coordinates, u along it (metres) and y up from the floor
    /// of the building, which all the faces share: the courses of two walls that meet at a corner are the same, and their corner stones alternate.</summary>
    public static class Ashlar
    {
        /// <summary>One climbing course (MeshBuilder.ClimbCourse): a joint always falls on its multiples, wider than the others, where the hands of a climber take hold.</summary>
        public const float Course = 0.54f;
        public const float Joint = 0.012f, HoldJoint = 0.024f;
        /// <summary>A corner stone stands out this much; it is long along one face in one course and along the other in the next.</summary>
        public const float QuoinDepth = 0.045f, QuoinLong = 0.74f, QuoinShort = 0.40f;
        /// <summary>The tones of the stone: 0 the stone of the walls, 1 pale, 2 honey, 3 grey, 4 dark and weathered.</summary>
        public const int Tones = 5;
        const int FirstBand = -12;          // below the lowest wall of any building: the courses are counted from here

        public struct Column
        {
            public float u, lo, hi;
            public Column(float u, float lo, float hi) { this.u = u; this.lo = lo; this.hi = hi; }
        }

        public sealed class Stone
        {
            /// <summary>The stone seen from the front: at the u of each column (in order) it goes from lo to hi, straight in between.</summary>
            public readonly List<Column> columns = new List<Column>(2);
            /// <summary>The joints around it (0 on a side that runs flush into the corner stone of the other face).</summary>
            public float gapLo, gapHi, gapStart, gapEnd;
            /// <summary>How far its face stands out of the wall (more at the end than at the start by 'tilt'), and the width of its chamfer.</summary>
            public float depth, tilt, bevel;
            public int tone, course;
            /// <summary>Where in the texture this block was cut: two stones never show the same patch.</summary>
            public float du, dv;
            /// <summary>The first (last) column is the corner of the building: a flat side closes it down to the wall.</summary>
            public bool arrisStart, arrisEnd;
            public float U0 => columns[0].u;
            public float U1 => columns[columns.Count - 1].u;
        }

        /// <summary>A hole in a face (a door, a window, an oculus): between u0 and u1 nothing is built between lo(u) and hi(u).</summary>
        public sealed class Hole
        {
            public float u0, u1;
            public Func<float, float> lo, hi;
        }

        public sealed class Face
        {
            public float u0, u1;
            public Func<float, float> bottom, top;
            /// <summary>Where bottom or top change slope.</summary>
            public float[] breaks;
            public readonly List<Hole> holes = new List<Hole>();
            /// <summary>A corner of the building stands at u0 (u1), where this face meets another: it gets corner stones (quoins).</summary>
            public bool quoinStart, quoinEnd;
            /// <summary>Of the two faces of a corner, the long corner stones are on the primary one in the even courses and on the other in the odd ones.</summary>
            public bool primary;
            public int seed;
        }

        public struct Row
        {
            public float lo, hi, gapLo, gapHi;
            public int index;
        }

        struct Span
        {
            public float a, b;
            public bool quoin, arrisStart, arrisEnd, flushStart, flushEnd;
        }

        /// <summary>A repeatable number in [0, 1) from three integers.</summary>
        public static float Hash(int a, int b, int c)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393) ^ (uint)(b * 668265263) ^ (uint)(c * 1274126177);
                h = (h ^ (h >> 13)) * 1103515245u;
                h = (h ^ (h >> 16)) * 2246822519u;
                return ((h ^ (h >> 13)) & 0xffffff) / 16777216f;
            }
        }

        /// <summary>The courses of a building between two heights, bottom to top: every climbing course is one tall course or two lower ones.</summary>
        public static void Courses(int building, float from, float to, List<Row> into)
        {
            into.Clear();
            int index = 0;
            for (int band = FirstBand; band * Course < to; band++)
            {
                float lo = band * Course, hi = (band + 1) * Course;
                if (Hash(building, band, 17) >= 0.22f)
                {
                    float h = Hash(building, band, 23);
                    float mid = lo + (h < 0.35f ? 0.24f : h < 0.70f ? 0.27f : 0.30f);
                    if (mid > from && lo < to) into.Add(new Row { lo = lo, hi = mid, gapLo = HoldJoint, gapHi = Joint, index = index });
                    if (hi > from && mid < to) into.Add(new Row { lo = mid, hi = hi, gapLo = Joint, gapHi = HoldJoint, index = index + 1 });
                    index += 2;
                }
                else
                {
                    if (hi > from && lo < to) into.Add(new Row { lo = lo, hi = hi, gapLo = HoldJoint, gapHi = HoldJoint, index = index });
                    index++;
                }
            }
        }

        /// <summary>Lays the stones of a face. The same face of the same building always gets the same stones.</summary>
        public static void Lay(Face f, int building, List<Stone> into)
        {
            into.Clear();
            if (f.u1 - f.u0 < 0.06f) return;
            Extent(f, out float yMin, out float yMax);
            var rows = new List<Row>();
            Courses(building, yMin, yMax, rows);
            var below = new List<float>(); var here = new List<float>();
            var spans = new List<Span>();
            var made = new List<Stone>();
            foreach (var row in rows)
            {
                Spans(f, row, below, here, spans);
                for (int i = 0; i < spans.Count; i++)
                {
                    made.Clear();
                    Cut(f, row, spans[i], made);
                    foreach (var s in made) if (Finish(f, row, spans[i], i, s)) into.Add(s);
                }
                below.Clear(); below.AddRange(here);
            }
        }

        static void Extent(Face f, out float yMin, out float yMax)
        {
            float min = float.MaxValue, max = float.MinValue;
            void Look(float u) { min = Math.Min(min, f.bottom(u)); max = Math.Max(max, f.top(u)); }
            for (float u = f.u0; u < f.u1; u += 0.25f) Look(u);
            Look(f.u1);
            if (f.breaks != null) foreach (var b in f.breaks) if (b > f.u0 && b < f.u1) Look(b);
            yMin = min; yMax = max;
        }

        /// <summary>The lengths of the stones of one course: the corner stones first, then the rest of the face, with the joints away from those of the course below.</summary>
        static void Spans(Face f, Row row, List<float> below, List<float> here, List<Span> into)
        {
            into.Clear(); here.Clear();
            bool longHere = (row.index % 2 == 0) == f.primary;
            float len = f.u1 - f.u0, from = f.u0, to = f.u1;
            float quoin = Math.Min(longHere ? QuoinLong : QuoinShort, len * (f.quoinStart && f.quoinEnd ? 0.5f : 1f));
            if (f.quoinStart)
            {
                into.Add(new Span { a = longHere ? f.u0 - QuoinDepth : f.u0, b = f.u0 + quoin, quoin = true, arrisStart = longHere, flushStart = !longHere });
                from = f.u0 + quoin; here.Add(from);
            }
            Span end = default;
            if (f.quoinEnd)
            {
                end = new Span { a = f.u1 - quoin, b = longHere ? f.u1 + QuoinDepth : f.u1, quoin = true, arrisEnd = longHere, flushEnd = !longHere };
                to = f.u1 - quoin; here.Add(to);
            }
            if (to - from < 0.2f && to - from > 0f && into.Count > 0) { var s = into[0]; s.b = to; into[0] = s; from = to; }
            float x = from;
            for (int k = 0; x < to - 0.001f; k++)
            {
                float y = x + 0.42f + 0.55f * Hash(f.seed, row.index, k);
                foreach (var j in below) if (Math.Abs(y - j) < 0.12f) { y = j + 0.15f; break; }
                if (to - y < 0.24f) y = to;
                if (y - x > 1.15f) y = x + (y - x) * 0.52f;
                into.Add(new Span { a = x, b = y });
                if (y < to - 0.001f) here.Add(y);
                x = y;
            }
            if (f.quoinEnd) into.Add(end);
        }

        /// <summary>Cuts a span of a course around the profile of the face and its holes: what is left is one stone, or more where holes split it.</summary>
        static void Cut(Face f, Row row, Span span, List<Stone> into)
        {
            var cuts = new List<float> { span.a, span.b };
            void Add(float u) { if (u > span.a + 0.003f && u < span.b - 0.003f) cuts.Add(u); }
            Add(f.u0); Add(f.u1);   // where a corner stone runs past the corner the profile stops sloping
            if (f.breaks != null) foreach (var b in f.breaks) Add(b);
            foreach (var h in f.holes)
            {
                if (h.u1 <= span.a || h.u0 >= span.b) continue;
                Add(h.u0); Add(h.u1); Add(h.u0 + 0.008f); Add(h.u0 + 0.02f); Add(h.u0 + 0.05f); Add(h.u1 - 0.008f); Add(h.u1 - 0.02f); Add(h.u1 - 0.05f);
                for (float u = h.u0 + 0.1f; u < h.u1 - 0.05f; u += 0.1f) Add(u);
            }
            cuts.Sort();
            // a quoin's end past the corner (u beyond the face) takes the profile of the corner
            float Floor(float u) => f.bottom(Math.Max(f.u0, Math.Min(f.u1, u)));
            float Roof(float u) => f.top(Math.Max(f.u0, Math.Min(f.u1, u)));
            // where the profile of the face or the edge of a hole crosses the bed or the top of the course, the outline of a stone has a corner
            var corners = new List<float>();
            foreach (var level in new[] { row.lo, row.hi })
            {
                Crossings(cuts, Floor, level, span.a, span.b, corners);
                Crossings(cuts, Roof, level, span.a, span.b, corners);
                foreach (var h in f.holes)
                {
                    if (h.u1 <= span.a || h.u0 >= span.b) continue;
                    Crossings(cuts, h.lo, level, Math.Max(span.a, h.u0), Math.Min(span.b, h.u1), corners);
                    Crossings(cuts, h.hi, level, Math.Max(span.a, h.u0), Math.Min(span.b, h.u1), corners);
                }
            }
            foreach (var u in corners) Add(u);
            cuts.Sort();

            var open = new List<Stone>(); var next = new List<Stone>(); var holes = new List<Hole>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float p = cuts[i], q = cuts[i + 1];
                if (q - p < 0.002f) continue;
                float m = (p + q) * 0.5f;
                holes.Clear();
                foreach (var h in f.holes) if (m > h.u0 && m < h.u1) holes.Add(h);
                if (holes.Count > 1) holes.Sort((x, y) => x.lo(m).CompareTo(y.lo(m)));
                float lp = Math.Max(row.lo, Floor(p)), lq = Math.Max(row.lo, Floor(q)), tp = Math.Min(row.hi, Roof(p)), tq = Math.Min(row.hi, Roof(q));
                next.Clear();
                // from the bed upward: the stone under each hole, then what is left above the last one
                foreach (var h in holes)
                {
                    float hp = Math.Max(h.u0, p), hq = Math.Min(h.u1, q);
                    Piece(p, q, lp, Math.Min(tp, h.lo(hp)), lq, Math.Min(tq, h.lo(hq)), open, next, into);
                    lp = Math.Max(lp, h.hi(hp)); lq = Math.Max(lq, h.hi(hq));
                }
                Piece(p, q, lp, tp, lq, tq, open, next, into);
                open.Clear(); open.AddRange(next);
            }
        }

        /// <summary>The places between two cuts where a profile crosses a height (found by bisection: profiles may be arches).</summary>
        static void Crossings(List<float> cuts, Func<float, float> profile, float level, float from, float to, List<float> into)
        {
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = Math.Max(cuts[i], from), b = Math.Min(cuts[i + 1], to);
                if (b - a < 0.006f) continue;
                float at = profile(a) - level;
                if (at * (profile(b) - level) >= 0f) continue;
                for (int k = 0; k < 14; k++)
                {
                    float mid = (a + b) * 0.5f, there = profile(mid) - level;
                    if (there * at < 0f) b = mid; else { a = mid; at = there; }
                }
                into.Add((a + b) * 0.5f);
            }
        }

        static void Piece(float p, float q, float lo0, float hi0, float lo1, float hi1, List<Stone> open, List<Stone> next, List<Stone> into)
        {
            if (hi0 - lo0 <= 0.012f && hi1 - lo1 <= 0.012f) return;
            hi0 = Math.Max(hi0, lo0); hi1 = Math.Max(hi1, lo1);
            foreach (var s in open)
            {
                var last = s.columns[s.columns.Count - 1];
                if (Math.Abs(last.u - p) < 0.003f && Math.Abs(last.lo - lo0) < 0.004f && Math.Abs(last.hi - hi0) < 0.004f)
                {
                    s.columns.Add(new Column(q, lo1, hi1)); next.Add(s); open.Remove(s);
                    return;
                }
            }
            var made = new Stone();
            made.columns.Add(new Column(p, lo0, hi0)); made.columns.Add(new Column(q, lo1, hi1));
            next.Add(made); into.Add(made);
        }

        /// <summary>Gives a cut stone its joints, tone and relief. False for a sliver too small to be a stone.</summary>
        static bool Finish(Face f, Row row, Span span, int index, Stone s)
        {
            float tallest = 0f;
            foreach (var c in s.columns) tallest = Math.Max(tallest, c.hi - c.lo);
            if (s.U1 - s.U0 < 0.07f || tallest < 0.045f) return false;
            Straighten(s.columns);
            bool atStart = Math.Abs(s.U0 - span.a) < 0.003f, atEnd = Math.Abs(s.U1 - span.b) < 0.003f;
            s.arrisStart = span.arrisStart && atStart;
            s.arrisEnd = span.arrisEnd && atEnd;
            s.gapStart = atStart && (span.flushStart || span.arrisStart) ? 0f : Joint;
            s.gapEnd = atEnd && (span.flushEnd || span.arrisEnd) ? 0f : Joint;
            bool onBed = true, underBed = true;
            foreach (var c in s.columns)
            {
                if (Math.Abs(c.lo - row.lo) > 0.004f) onBed = false;
                if (Math.Abs(c.hi - row.hi) > 0.004f) underBed = false;
            }
            s.gapLo = onBed ? row.gapLo : Joint;
            s.gapHi = underBed ? row.gapHi : Joint;
            s.course = row.index;

            int key = row.index * 977 + index * 31;
            float t = Hash(f.seed, key, 1), m = (s.U0 + s.U1) * 0.5f, mid = (row.lo + row.hi) * 0.5f;
            m = Math.Max(f.u0, Math.Min(f.u1, m));
            s.tone = span.quoin ? (t < 0.65f ? 1 : 0) : t < 0.44f ? 0 : t < 0.62f ? 1 : t < 0.80f ? 2 : t < 0.93f ? 3 : 4;
            // the weather: splashes and sand darken the lowest stones, the water running off a coping those just under the top
            if (!span.quoin && mid - f.bottom(m) < 0.9f && Hash(f.seed, key, 2) < 0.38f) s.tone = Hash(f.seed, key, 3) < 0.55f ? 3 : 4;
            else if (!span.quoin && f.top(m) - mid < 0.55f && Hash(f.seed, key, 4) < 0.24f) s.tone = 3;
            float d = Hash(f.seed, key, 5), e = Hash(f.seed, key, 6);
            s.depth = span.quoin ? QuoinDepth : e > 0.95f ? 0.036f : e < 0.07f ? 0.008f : 0.016f + 0.016f * d;
            s.tilt = span.quoin ? 0f : (Hash(f.seed, key, 7) - 0.5f) * 0.007f;
            s.bevel = e < 0.07f ? 0.006f : 0.008f + 0.007f * Hash(f.seed, key, 8);
            s.du = Hash(f.seed, key, 9) * 9.1f; s.dv = Hash(f.seed, key, 10) * 7.3f;
            return true;
        }

        /// <summary>Drops the columns that lie on the straight line between their neighbours.</summary>
        static void Straighten(List<Column> c)
        {
            for (int i = c.Count - 2; i > 0; i--)
            {
                float w = c[i + 1].u - c[i - 1].u;
                if (w < 1e-4f) continue;
                float k = (c[i].u - c[i - 1].u) / w;
                if (Math.Abs(c[i - 1].lo + (c[i + 1].lo - c[i - 1].lo) * k - c[i].lo) < 0.002f && Math.Abs(c[i - 1].hi + (c[i + 1].hi - c[i - 1].hi) * k - c[i].hi) < 0.002f)
                    c.RemoveAt(i);
            }
        }

        /// <summary>A two-centred (pointed) arch over an opening of half-width hw whose crown rises 'rise' above the springing at height 'spring', grown outward by 'grow' (its concentric twin): the height
        /// at dx from the axis. Beyond the springing (dx past hw + grow) it is the springing height.</summary>
        public static float ArchHead(float dx, float hw, float spring, float rise, float grow = 0f)
        {
            float d = (rise * rise - hw * hw) / (2f * hw), r = hw + d + grow, x = Math.Abs(dx) + d;
            return spring + (float)Math.Sqrt(Math.Max(0f, r * r - x * x));
        }

        /// <summary>The angle, from the horizontal at the springing, at which a half of that grown arch reaches the axis.</summary>
        public static float ArchAngle(float hw, float rise, float grow)
        {
            float d = (rise * rise - hw * hw) / (2f * hw);
            return (float)Math.Acos(Math.Max(-1f, Math.Min(1f, d / (hw + d + grow))));
        }

        /// <summary>The point of the right half (side = 1) or the left (-1) of the grown arch at angle a from the springing, as (dx from the axis, height).</summary>
        public static void ArchPoint(float hw, float spring, float rise, float grow, float a, int side, out float dx, out float y)
        {
            float d = (rise * rise - hw * hw) / (2f * hw), r = hw + d + grow;
            dx = side * (-d + r * (float)Math.Cos(a));
            y = spring + r * (float)Math.Sin(a);
        }
    }
}
