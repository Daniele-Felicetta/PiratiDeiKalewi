using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    // The air round the other islands of the sky: the warm columns that lift a wingsuit, and the lines strung between the
    // islands. No engine; checked by tools/desertlab (IslandChecks).
    public static partial class DesertSkyIslands
    {
        /// <summary>The wingsuit at its best, a little under what it does (ParkourMotor: about 9.2 m along for 3.7 down) so that
        /// what is checked with it holds in the game: metres along for each metre down.</summary>
        public const float GlideRatio = 2.4f;
        /// <summary>How fast the wingsuit sinks at its slowest, banked as when it circles (m/s).</summary>
        public const float GlideSink = 4.3f;

        /// <summary>No part of an island (deck or rock) is farther than this from its middle, on the flat (m).</summary>
        public static float Radius(Isle i) => (float)Math.Sqrt(i.ReachX * i.ReachX + i.ReachZ * i.ReachZ);

        /// <summary>The height of an island's deck (world).</summary>
        public static float DeckHeight(Isle i) => i.floor + DesertIsland.DeckY;

        /// <summary>How far from its middle an island's coast is, looking along (c, s) (a unit), less <paramref name="inset"/> (m).</summary>
        public static float CoastAlong(Isle i, float c, float s, float inset = 0f)
        {
            float lo = 0f, hi = i.HalfX + i.HalfZ;
            for (int n = 0; n < 30; n++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Inside(i, c * mid, s * mid) >= inset) lo = mid; else hi = mid;
            }
            return lo;
        }

        /// <summary>Would the player's island, sailing south from where it starts, pass within <paramref name="margin"/> of a point?</summary>
        public static bool OnTheWayAt(float x, float z, float margin) =>
            z - margin < DesertIsland.PlateauZ1 + PathMargin
            && x + margin > DesertIsland.PlateauX0 - PathMargin && x - margin < DesertIsland.PlateauX1 + PathMargin;

        // ------------------------------------------------------------------ the rising air

        /// <summary>A column of warm air beside an island, from the sand to a little over its deck: a wingsuit that circles in it
        /// is carried up (<see cref="Lift(in Thermal, float, float, float)"/>), so that every island can be reached through the
        /// air, and not only the wreck. Its foot is a whirl of dust on the sand.</summary>
        public readonly struct Thermal
        {
            public readonly int isle;
            public readonly float x, z, ground, top;

            public Thermal(int isle, float x, float z, float ground, float top)
            {
                this.isle = isle;
                this.x = x;
                this.z = z;
                this.ground = ground;
                this.top = top;
            }
        }

        /// <summary>The radius of a column, how fast its core rises, how far over the deck it reaches and how much air it leaves
        /// between itself and the coast (m, m/s). The lift fades over the last <see cref="ThermalFadeTop"/> under the top and
        /// the first <see cref="ThermalFadeFoot"/> over the sand.</summary>
        public const float ThermalRadius = 14f, ThermalLift = 11f, ThermalOver = 30f, ThermalGap = 9f;
        public const float ThermalFadeTop = 16f, ThermalFadeFoot = 8f;

        // the bearings tried, as turns from the side of the rope (degrees): beside the rope, never on it
        static readonly float[] ThermalTurns = { 45f, -45f, 80f, -80f, 115f, -115f, 150f, -150f, 180f };

        /// <summary>The columns of a world, one beside each island and in the same order.</summary>
        public static Thermal[] Thermals(Isle[] isles)
        {
            var near = new List<Site>(8);
            var columns = new Thermal[isles.Length];
            for (int k = 0; k < isles.Length; k++) columns[k] = ThermalOf(isles[k], isles, near);
            return columns;
        }

        static Thermal ThermalOf(Isle i, Isle[] isles, List<Site> near)
        {
            float rope = (float)Math.Atan2(i.outZ, i.outX);
            Thermal first = default;
            for (int n = 0; n < ThermalTurns.Length; n++)
            {
                float a = rope + ThermalTurns[n] * (float)Math.PI / 180f;
                float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                float far = CoastAlong(i, c, s) + ThermalRadius + ThermalGap;
                float x = i.x + c * far, z = i.z + s * far;
                var t = new Thermal(i.index, x, z, DesertWorld.Height(x, z), DeckHeight(i) + ThermalOver);
                if (n == 0) first = t;
                if (ThermalClear(t, isles, near)) return t;
            }
            return first;
        }

        /// <summary>Is a column's foot on dry sand with nothing built within its reach, away from the other islands and off the
        /// way of the player's island?</summary>
        public static bool ThermalClear(in Thermal t, Isle[] isles, List<Site> near)
        {
            if (DesertWorld.LakeAt(t.x, t.z, out _, out _) || OnTheWayAt(t.x, t.z, ThermalRadius)) return false;
            DesertWorld.SitesNear(t.x, t.z, ThermalRadius + 4f, near);
            if (near.Count > 0) return false;
            foreach (Isle o in isles)
                if (o.index != t.isle && Far2(t.x - o.x, t.z - o.z) < Sq(Radius(o) + ThermalRadius + 4f)) return false;
            return true;
        }

        /// <summary>How fast the air of a column rises at a point (m/s; 0 outside it): full in the core, nothing at its rim, and
        /// fading near the sand and over the last metres under its top.</summary>
        public static float Lift(in Thermal t, float x, float y, float z)
        {
            if (y <= t.ground || y >= t.top) return 0f;
            float dx = x - t.x, dz = z - t.z, r2 = dx * dx + dz * dz;
            if (r2 >= ThermalRadius * ThermalRadius) return 0f;
            float across = 1f - DesertNoise.Smooth(0.45f, 1f, (float)Math.Sqrt(r2) / ThermalRadius);
            float high = 1f - DesertNoise.Smooth(t.top - ThermalFadeTop, t.top, y);
            float low = DesertNoise.Smooth(t.ground, t.ground + ThermalFadeFoot, y);
            return ThermalLift * across * high * low;
        }

        /// <summary>The rising air at a point, from whichever column it is in (m/s).</summary>
        public static float Lift(Thermal[] columns, float x, float y, float z)
        {
            float most = 0f;
            if (columns == null) return most;
            foreach (Thermal t in columns) most = Math.Max(most, Lift(t, x, y, z));
            return most;
        }

        /// <summary>The height up to which a column lifts a circling wingsuit faster than it sinks (world).</summary>
        public static float ThermalCeiling(in Thermal t)
        {
            float lo = t.ground + ThermalFadeFoot, hi = t.top;
            for (int n = 0; n < 30; n++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Lift(t, t.x, mid, t.z) > GlideSink) lo = mid; else hi = mid;
            }
            return lo;
        }

        // ------------------------------------------------------------------ the lines between the islands

        /// <summary>A line strung between two islands: from the arm of a boom that leans out over the coast of the higher
        /// (<see cref="upper"/>) down to a post on the deck of the lower. It is ridden as the ropes are, with the winch of the
        /// harness, either way: from the higher one a rider steps off the coast holding it, on the lower one he is set down
        /// by the post. Its points hang on a parabola under the chord.</summary>
        public sealed class Line
        {
            public int upper, lower;
            /// <summary>The end on the arm of the boom and the top of the post (world).</summary>
            public float ax, ay, az, bx, by, bz;
            /// <summary>The foot of the boom and the way its arm looks (a unit), in the higher island's frame; the foot of the
            /// post, in the lower's; where a rider who comes up the line is put down on the higher island.</summary>
            public float footX, footZ, armX, armZ, postX, postZ, landX, landZ;
            /// <summary>How far its middle hangs under the chord, and its length (m).</summary>
            public float dip, length;
            /// <summary>The length along it at each of <see cref="LineSteps"/> + 1 even steps of the chord.</summary>
            public float[] along;
        }

        /// <summary>The longest line; how far beyond the coast the arm of a boom holds its end, and how high over the deck;
        /// how far inside the coast the boom and the post stand; the post, where a line ends at the height of a rider's hands
        /// when his feet are on the deck (m).</summary>
        public const float LineMost = 430f, LineOut = 2f, LineTopHeight = 2.6f, BoomIn = 1.1f, PostIn = 2.6f, PostHeight = 2.05f;
        /// <summary>How much a line hangs for its length, at least and at most; the least air under a rider's feet over the
        /// sand and what stands on it (m); how far under the line a rider's feet hang, with a margin (m).</summary>
        public const float LineSagLeast = 0.006f, LineSagMost = 0.028f, LineClearance = 10f, LineFeet = 2.3f;
        /// <summary>Where a rider takes hold of a line on the higher island and is put down when he comes up it: this far
        /// along it from the arm (m).</summary>
        public const float LineGrip = 1.2f;
        public const int LineSteps = 64;

        // the bearings tried for a boom or a post, as turns from the way to the other island (degrees)
        static readonly float[] AnchorTurns = { 0f, 14f, -14f, 27f, -27f, 38f, -38f };

        /// <summary>The lines of a world: the shortest set that joins the islands (a spanning tree), leaving out what cannot be
        /// strung (longer than <see cref="LineMost"/>, across the way of the player's island, past another island, nearer than
        /// <see cref="LineClearance"/> to the sand or to what stands on it, under the coast of its higher island, rising into
        /// its post, or with nowhere for its boom and post to stand).</summary>
        public static Line[] Lines(Isle[] isles)
        {
            var near = new List<Site>(8);
            var pairs = new List<(int a, int b, float far)>();
            for (int a = 0; a < isles.Length; a++)
                for (int b = a + 1; b < isles.Length; b++)
                    pairs.Add((a, b, Dist(isles[a].x, isles[a].z, isles[b].x, isles[b].z)));
            pairs.Sort((p, q) => p.far.CompareTo(q.far));
            var group = new int[isles.Length];
            for (int k = 0; k < group.Length; k++) group[k] = k;
            var tree = new List<Line>(isles.Length);
            var taken = new List<(int isle, float x, float z)>();
            foreach (var (a, b, _) in pairs)
            {
                int ga = Root(group, a), gb = Root(group, b);
                if (ga == gb) continue;
                if (Between(isles[a], isles[b], isles, near, taken) is not Line line) continue;
                group[ga] = gb;
                tree.Add(line);
                taken.Add((line.upper, line.footX, line.footZ));
                taken.Add((line.lower, line.postX, line.postZ));
            }
            return tree.ToArray();
        }

        static int Root(int[] group, int k)
        {
            while (group[k] != k) k = group[k] = group[group[k]];
            return k;
        }

        static Line Between(Isle p, Isle q, Isle[] isles, List<Site> near, List<(int isle, float x, float z)> taken)
        {
            Isle hi = p.floor >= q.floor ? p : q, lo = ReferenceEquals(hi, p) ? q : p;
            float dx = lo.x - hi.x, dz = lo.z - hi.z, flat = (float)Math.Sqrt(dx * dx + dz * dz);
            if (flat < 1f || flat - Radius(hi) - Radius(lo) > LineMost) return null;
            dx /= flat;
            dz /= flat;
            var line = new Line { upper = hi.index, lower = lo.index };
            foreach (float turn in AnchorTurns)
            {
                if (!Boom(hi, dx, dz, turn, taken, line)) continue;
                foreach (float back in AnchorTurns)
                {
                    if (!Post(lo, -dx, -dz, back, taken, line)) continue;
                    if (Hang(line, hi, lo) && Strung(line, hi, lo, isles, near)) return line;
                }
            }
            return null;
        }

        /// <summary>Stands the boom on the higher island, its arm looking along the way to the other turned by
        /// <paramref name="turn"/>, if its foot and the spot where riders are put down are clear of what is on the deck.</summary>
        static bool Boom(Isle i, float dx, float dz, float turn, List<(int isle, float x, float z)> taken, Line line)
        {
            float a = (float)Math.Atan2(dz, dx) + turn * (float)Math.PI / 180f, c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            float foot = CoastAlong(i, c, s, BoomIn), coast = CoastAlong(i, c, s), land = CoastAlong(i, c, s, BoomIn + 2.6f);
            if (!Free(i, c * foot, s * foot, taken) || !Free(i, c * land, s * land, taken)) return false;
            line.footX = c * foot;
            line.footZ = s * foot;
            line.armX = c;
            line.armZ = s;
            line.landX = c * land;
            line.landZ = s * land;
            line.ax = i.x + c * (coast + LineOut);
            line.az = i.z + s * (coast + LineOut);
            line.ay = DeckHeight(i) + LineTopHeight;
            return true;
        }

        /// <summary>Stands the post on the lower island, looking back along the way to the higher turned by
        /// <paramref name="turn"/>, if it is clear of what is on the deck.</summary>
        static bool Post(Isle i, float dx, float dz, float turn, List<(int isle, float x, float z)> taken, Line line)
        {
            float a = (float)Math.Atan2(dz, dx) + turn * (float)Math.PI / 180f, c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            float r = CoastAlong(i, c, s, PostIn);
            if (!Free(i, c * r, s * r, taken)) return false;
            line.postX = c * r;
            line.postZ = s * r;
            line.bx = i.x + line.postX;
            line.bz = i.z + line.postZ;
            line.by = DeckHeight(i) + PostHeight;
            return true;
        }

        /// <summary>Is a spot on an island's deck clear of the davit and the landing of its rope, of the chest, the camp, the
        /// landmark and the other lines' booms and posts?</summary>
        static bool Free(Isle i, float x, float z, List<(int isle, float x, float z)> taken)
        {
            Landing(i, out float landX, out float landZ);
            Chest(i, out float chestX, out float chestZ);
            Camp(i, out float campX, out float campZ);
            Landmark(i, out float markX, out float markZ);
            if (Dist(x, z, i.outX * i.edge, i.outZ * i.edge) < 10f || Dist(x, z, landX, landZ) < 7f || Dist(x, z, chestX, chestZ) < 5f
                || Dist(x, z, campX, campZ) < 8f || Dist(x, z, markX, markZ) < 12f)
                return false;
            foreach (var (isle, ox, oz) in taken)
                if (isle == i.index && Dist(x, z, ox, oz) < 9f) return false;
            return true;
        }

        /// <summary>Hangs the line between its ends: as slack as it may while still coming down into the post, measured along.</summary>
        static bool Hang(Line line, Isle hi, Isle lo)
        {
            float chord = Dist3(line.ax - line.bx, line.ay - line.by, line.az - line.bz);
            if (chord > LineMost) return false;
            float sag = Math.Max(LineSagLeast, Math.Min(LineSagMost, (line.ay - line.by) * 0.7f / (4f * chord)));
            line.dip = sag * chord;
            line.along ??= new float[LineSteps + 1];
            line.along[0] = 0f;
            float x0 = line.ax, y0 = line.ay, z0 = line.az;
            for (int k = 1; k <= LineSteps; k++)
            {
                LinePoint(line, (float)k / LineSteps, out float x, out float y, out float z);
                line.along[k] = line.along[k - 1] + Dist3(x - x0, y - y0, z - z0);
                x0 = x;
                y0 = y;
                z0 = z;
            }
            line.length = line.along[LineSteps];
            return true;
        }

        /// <summary>Can the line be strung: coming down into its post, off the way of the player's island, away from the other
        /// islands, clear of the rock of its higher island and of what stands on the deck of the lower, and high over the sand
        /// and what stands on it?</summary>
        static bool Strung(Line line, Isle hi, Isle lo, Isle[] isles, List<Site> near)
        {
            // rising into the post, a rider would be dragged through the coast
            if (EndSlope(line) > -0.5f) return false;
            float deckHi = DeckHeight(hi), deckLo = DeckHeight(lo);
            Landing(lo, out float landX, out float landZ);
            Chest(lo, out float chestX, out float chestZ);
            Camp(lo, out float campX, out float campZ);
            Landmark(lo, out float markX, out float markZ);
            bool Sound(float x, float y, float z)
            {
                if (OnTheWayAt(x, z, 6f)) return false;
                float inHi = Inside(hi, x - hi.x, z - hi.z);
                // close beside the higher island a rider's feet stay over its coast: under it are its rock and roots
                if (inHi > -3f) return inHi <= -1f && y - LineFeet >= deckHi - 0.3f;
                float lx = x - lo.x, lz = z - lo.z, inLo = Inside(lo, lx, lz);
                if (inLo > -3f)
                    return y >= deckLo + PostHeight - 0.2f
                        && (inLo <= 0f || (Dist(lx, lz, lo.outX * lo.edge, lo.outZ * lo.edge) >= 4f && Dist(lx, lz, landX, landZ) >= 3f
                            && Dist(lx, lz, chestX, chestZ) >= 3f && Dist(lx, lz, campX, campZ) >= 5f && Dist(lx, lz, markX, markZ) >= 8f));
                foreach (Isle o in isles)
                    if (!ReferenceEquals(o, hi) && !ReferenceEquals(o, lo) && Far2(x - o.x, z - o.z) < Sq(Radius(o) + 8f)) return false;
                return y - LineFeet - TopUnder(x, z, near) >= LineClearance;
            }
            // a metre at a time near the islands, where it passes close to their rock and decks; four elsewhere
            for (float d = 0f; ; d = Math.Min(line.length, d + (d < 40f || d > line.length - 30f ? 1f : 4f)))
            {
                LineAt(line, d, out float x, out float y, out float z);
                if (!Sound(x, y, z)) return false;
                if (d >= line.length) break;
            }
            return true;
        }

        /// <summary>How the line goes at its post, per unit of the chord (negative: down into it).</summary>
        public static float EndSlope(Line line) => line.by - line.ay + 4f * line.dip;

        /// <summary>The point of a line at a step of its chord, from 0 at the arm to 1 at the post (world).</summary>
        public static void LinePoint(Line line, float t, out float x, out float y, out float z)
        {
            x = line.ax + (line.bx - line.ax) * t;
            z = line.az + (line.bz - line.az) * t;
            y = line.ay + (line.by - line.ay) * t - 4f * line.dip * t * (1f - t);
        }

        /// <summary>The point of a line at a length along it from the arm (world).</summary>
        public static void LineAt(Line line, float along, out float x, out float y, out float z)
        {
            LinePoint(line, StepAt(line, along), out x, out y, out z);
        }

        /// <summary>The step of the chord (0 at the arm, 1 at the post) at a length along the line.</summary>
        public static float StepAt(Line line, float along)
        {
            float[] a = line.along;
            if (along <= 0f) return 0f;
            if (along >= line.length) return 1f;
            int lo = 0, hi = LineSteps;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (a[mid] <= along) lo = mid; else hi = mid;
            }
            return (lo + (along - a[lo]) / Math.Max(1e-4f, a[hi] - a[lo])) / LineSteps;
        }

        /// <summary>The length along a line at a step of its chord.</summary>
        public static float AlongAt(Line line, float t)
        {
            float f = Math.Max(0f, Math.Min(1f, t)) * LineSteps;
            int k = Math.Min(LineSteps - 1, (int)f);
            return line.along[k] + (line.along[k + 1] - line.along[k]) * (f - k);
        }

        /// <summary>Is a point of an island within <paramref name="r"/> of the boom of one of these lines, or of its post and the
        /// first metres of the line over the deck?</summary>
        public static bool NearAnchor(Isle i, Line[] lines, float x, float z, float r)
        {
            if (lines == null) return false;
            foreach (Line l in lines)
            {
                if (l.upper == i.index && SegDist(x, z, l.footX, l.footZ, l.ax - i.x, l.az - i.z) < r) return true;
                if (l.lower != i.index) continue;
                float ux = l.ax - l.bx, uz = l.az - l.bz, flat = Math.Max(0.01f, (float)Math.Sqrt(ux * ux + uz * uz));
                if (SegDist(x, z, l.postX, l.postZ, l.postX + ux / flat * 14f, l.postZ + uz / flat * 14f) < r) return true;
            }
            return false;
        }

        static float SegDist(float px, float pz, float ax, float az, float bx, float bz)
        {
            float ux = bx - ax, uz = bz - az, l2 = ux * ux + uz * uz;
            float t = l2 < 1e-6f ? 0f : Math.Max(0f, Math.Min(1f, ((px - ax) * ux + (pz - az) * uz) / l2));
            return Dist(px, pz, ax + ux * t, az + uz * t);
        }

        static float Sq(float v) => v * v;
        static float Far2(float dx, float dz) => dx * dx + dz * dz;
        static float Dist3(float dx, float dy, float dz) => (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
