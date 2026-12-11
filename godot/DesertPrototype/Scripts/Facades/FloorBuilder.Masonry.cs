// Translated for the Godot port from the Unity edition's Scripts/Proc/FloorBuilder.Masonry.cs:
// the same drawing, with the few Unity maths types it uses replaced by UnityMath.cs.
using System;
using System.Collections.Generic;
using PryingEyes.Proc;
using Material = Godot.Material;
using Ashlar = PryingEyes.Deserto.Ashlar;

namespace DesertPrototype.Facades
{
    /// <summary>The cathedral of the desert is dressed stone by stone: this turns the courses of <see cref="Ashlar"/> (Rules/Desert/Ashlar.cs) into meshes, and draws the shapes its facade is made of: mouldings run along a face and mitred
    /// at the corners, bars of a given section, pinnacles, balls, eight-sided spires of slate, turned shafts and round bars. The elements themselves (walls, windows, portal, eye, turrets, parapet) are in FloorBuilder.Gothic.cs.</summary>
    public static partial class FloorBuilder
    {
        /// <summary>The seed of the cathedral's courses: every face of the building is laid on the same beds.</summary>
        const int CathedralSeed = 1717;
        /// <summary>The plan being built is the cathedral of the desert (Build): it is built with its own stone, block by block.</summary>
        static readonly bool cathedralStone = true;          // always asked together with plan.hub: the cathedral is stone by stone
        static readonly List<Ashlar.Stone> laid = new List<Ashlar.Stone>();
        static readonly List<Ashlar.Column> backColumns = new List<Ashlar.Column>(), frontColumns = new List<Ashlar.Column>();

        /// <summary>A vertical plane of masonry: x metres along it from its start, y above the floor of the building, d metres out of it.</summary>
        struct WallPlane
        {
            public Vector3 o, u, n;
            public WallPlane(Vector3 o, Vector3 u, Vector3 n) { this.o = o; this.u = u; this.n = n; }
            public Vector3 P(float x, float y, float d = 0f) => o + u * x + Vector3.up * y + n * d;
            /// <summary>The same plane with its start moved x along and itself moved d out.</summary>
            public WallPlane Shifted(float x, float d) => new WallPlane(o + u * x + n * d, u, n);
        }

        // ------------------------------------------------------------------ the stones
        /// <summary>Lays and draws the stones of a face of 'len' metres between bottom and top. A quoin end is a corner of the building: of its two faces, one (primary) has the long corner stones in the even courses.</summary>
        static void Masonry(MeshBuilder mb, FacadeStyle st, in WallPlane w, float len, Func<float, float> bottom, Func<float, float> top, float[] breaks = null, List<Ashlar.Hole> holes = null,
                            bool quoinStart = false, bool quoinEnd = false, bool primary = false)
        {
            if (len < 0.06f) return;
            int seed = unchecked(Mathf.RoundToInt(w.o.x * 31f) * 73856093 ^ Mathf.RoundToInt(w.o.z * 31f) * 19349663 ^ Mathf.RoundToInt(w.n.x * 3f + w.n.z * 7f) * 83492791);
            var face = new Ashlar.Face { u0 = 0f, u1 = len, bottom = bottom, top = top, breaks = breaks, quoinStart = quoinStart, quoinEnd = quoinEnd, primary = primary, seed = seed };
            if (holes != null) face.holes.AddRange(holes);
            Ashlar.Lay(face, CathedralSeed, laid);
            if (PryingEyes.Edition.Pirate) Planks(laid);
            foreach (var s in laid) StoneMesh(mb, st.stones[s.tone], w, s);
            // past a corner, where the corner stones run over it, the mortar fills the notch a little behind their faces: nobody looks through the joints
            if (primary && quoinStart) CornerPost(mb, st.wall, w, 0f, -1f, bottom(0f), top(0f));
            if (primary && quoinEnd) CornerPost(mb, st.wall, w, len, 1f, bottom(len), top(len));
        }

        static void CornerPost(MeshBuilder mb, Material m, in WallPlane w, float x, float side, float y0, float y1)
        {
            const float k = Ashlar.QuoinDepth - 0.007f;
            if (y1 - y0 < 0.1f) return;
            float x1 = x + side * k;
            // all four sides: a face is seen from one side only, and open towards the face of the wall the post let the sight in through a joint and out at the corner, to the sky
            mb.QuadW(m, w.P(x, y0, k), w.P(x1, y0, k), w.P(x1, y1, k), w.P(x, y1, k), w.n);
            mb.QuadW(m, w.P(x1, y0, 0f), w.P(x1, y0, k), w.P(x1, y1, k), w.P(x1, y1, 0f), w.u * side);
            mb.QuadW(m, w.P(x, y0, 0f), w.P(x, y0, k), w.P(x, y1, k), w.P(x, y1, 0f), w.u * -side);
            mb.QuadW(m, w.P(x, y0, 0f), w.P(x1, y0, 0f), w.P(x1, y1, 0f), w.P(x, y1, 0f), -w.n);
        }

        static void Sample(List<Ashlar.Column> c, float u, out float lo, out float hi)
        {
            int i = 0;
            while (i + 2 < c.Count && u > c[i + 1].u) i++;
            var p = c[i]; var q = c[i + 1];
            float t = Mathf.Clamp01((u - p.u) / Mathf.Max(1e-5f, q.u - p.u));
            lo = Mathf.Lerp(p.lo, q.lo, t); hi = Mathf.Lerp(p.hi, q.hi, t);
        }

        /// <summary>One stone: its face stands out of the wall inside the joints, with a chamfer down to it all round. At the corner of the building the side of a corner stone is a flat face; a side that runs into the corner stone of
        /// the other face has none.</summary>
        static void StoneMesh(MeshBuilder mb, Material m, in WallPlane w, Ashlar.Stone s)
        {
            float a = s.U0 + s.gapStart * 0.5f, b = s.U1 - s.gapEnd * 0.5f;
            if (b - a < 0.02f) return;
            bool flushStart = s.gapStart == 0f && !s.arrisStart, flushEnd = s.gapEnd == 0f && !s.arrisEnd;
            float fa = s.gapStart == 0f ? a : a + s.bevel, fb = s.gapEnd == 0f ? b : b - s.bevel;
            if (fb - fa < 0.008f) fa = fb = (a + b) * 0.5f;
            backColumns.Clear(); frontColumns.Clear();
            float under = s.gapLo * 0.5f, over = s.gapHi * 0.5f;
            void Add(float back, float front)
            {
                Sample(s.columns, back, out float lo, out float hi);
                lo += under; hi -= over;
                if (hi < lo) lo = hi = (lo + hi) * 0.5f;
                backColumns.Add(new Ashlar.Column(back, lo, hi));
                Sample(s.columns, front, out float flo, out float fhi);
                flo += under + s.bevel; fhi -= over + s.bevel;
                if (fhi < flo) flo = fhi = (flo + fhi) * 0.5f;
                frontColumns.Add(new Ashlar.Column(front, flo, fhi));
            }
            Add(a, fa);
            foreach (var c in s.columns) if (c.u > a + 0.003f && c.u < b - 0.003f) Add(c.u, Mathf.Clamp(c.u, fa, fb));
            Add(b, fb);

            var p = w;
            float width = Mathf.Max(0.01f, s.U1 - s.U0);
            float Depth(float u) => s.depth + s.tilt * Mathf.Clamp01((u - s.U0) / width);
            Vector2 T(float u, float y) => new Vector2(u + s.du, y + s.dv);
            void Face(Ashlar.Column a0, float d0, Ashlar.Column a1, float d1, bool high0, bool high1, Vector3 facing)
            {
                float y0 = high0 ? a0.hi : a0.lo, y1 = high1 ? a1.hi : a1.lo;
                mb.Quad(m, p.P(a0.u, a0.lo, d0), p.P(a1.u, a1.lo, d1), p.P(a1.u, y1, d1), p.P(a0.u, y0, d0), T(a0.u, a0.lo), T(a1.u, a1.lo), T(a1.u, y1), T(a0.u, y0), facing);
            }
            for (int i = 0; i + 1 < frontColumns.Count; i++)
            {
                Ashlar.Column f0 = frontColumns[i], f1 = frontColumns[i + 1], b0 = backColumns[i], b1 = backColumns[i + 1];
                float d0 = Depth(f0.u), d1 = Depth(f1.u);
                if (f0.hi - f0.lo > 0.001f || f1.hi - f1.lo > 0.001f) Face(f0, d0, f1, d1, true, true, p.n);
                // the chamfers under and over
                mb.Quad(m, p.P(b0.u, b0.lo), p.P(b1.u, b1.lo), p.P(f1.u, f1.lo, d1), p.P(f0.u, f0.lo, d0), T(b0.u, b0.lo), T(b1.u, b1.lo), T(f1.u, f1.lo), T(f0.u, f0.lo), p.n - Vector3.up);
                mb.Quad(m, p.P(b0.u, b0.hi), p.P(b1.u, b1.hi), p.P(f1.u, f1.hi, d1), p.P(f0.u, f0.hi, d0), T(b0.u, b0.hi), T(b1.u, b1.hi), T(f1.u, f1.hi), T(f0.u, f0.hi), p.n + Vector3.up);
            }
            void End(int i, float side)
            {
                Ashlar.Column f = frontColumns[i], k = backColumns[i];
                float d = Depth(f.u);
                mb.Quad(m, p.P(k.u, k.lo), p.P(k.u, k.hi), p.P(f.u, f.hi, d), p.P(f.u, f.lo, d), T(k.u, k.lo), T(k.u, k.hi), T(f.u + d, f.hi), T(f.u + d, f.lo), p.u * side + p.n * 0.3f);
            }
            if (!flushStart) End(0, -1f);
            if (!flushEnd) End(frontColumns.Count - 1, 1f);
        }

        /// <summary>A flat surface at depth d of a plane between bottom and top, with holes: the mortar behind stones that no wall stands behind, and the glass of the blind windows.</summary>
        static void Sheet(MeshBuilder mb, Material m, in WallPlane w, float d, float u0, float u1, Func<float, float> bottom, Func<float, float> top, float[] breaks = null, List<Ashlar.Hole> holes = null)
        {
            var cuts = new List<float> { u0, u1 };
            for (float u = u0 + 0.1f; u < u1 - 0.02f; u += 0.1f) cuts.Add(u);
            for (float e = 0.012f; e < 0.06f; e *= 2f) { cuts.Add(u0 + e); cuts.Add(u1 - e); }
            if (breaks != null) foreach (var b in breaks) if (b > u0 && b < u1) cuts.Add(b);
            if (holes != null) foreach (var h in holes) { if (h.u0 > u0 && h.u0 < u1) cuts.Add(h.u0); if (h.u1 > u0 && h.u1 < u1) cuts.Add(h.u1); }
            cuts.Sort();
            var plane = w;
            void Strip(float p, float q, float lp, float lq, float tp, float tq)
            {
                if (tp - lp <= 0.001f && tq - lq <= 0.001f) return;
                tp = Mathf.Max(tp, lp); tq = Mathf.Max(tq, lq);
                mb.Quad(m, plane.P(p, lp, d), plane.P(q, lq, d), plane.P(q, tq, d), plane.P(p, tp, d), new Vector2(p, lp), new Vector2(q, lq), new Vector2(q, tq), new Vector2(p, tp), plane.n);
            }
            var here = new List<Ashlar.Hole>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float p = cuts[i], q = cuts[i + 1];
                if (p < u0 - 1e-4f || q > u1 + 1e-4f || q - p < 0.002f) continue;
                float mid = (p + q) * 0.5f;
                here.Clear();
                if (holes != null) foreach (var h in holes) if (mid > h.u0 && mid < h.u1) here.Add(h);
                if (here.Count > 1) here.Sort((x, y) => x.lo(mid).CompareTo(y.lo(mid)));
                float lp = bottom(p), lq = bottom(q), tp = top(p), tq = top(q);
                foreach (var h in here)
                {
                    float hp = Mathf.Max(h.u0, p), hq = Mathf.Min(h.u1, q);
                    Strip(p, q, lp, lq, Mathf.Min(tp, h.lo(hp)), Mathf.Min(tq, h.lo(hq)));
                    lp = Mathf.Max(lp, h.hi(hp)); lq = Mathf.Max(lq, h.hi(hq));
                }
                Strip(p, q, lp, lq, tp, tq);
            }
        }

        // ------------------------------------------------------------------ mouldings and small shapes
        static readonly Vector2[] CorniceProfile =
        {
            new Vector2(0f, -0.30f), new Vector2(0.05f, -0.30f), new Vector2(0.07f, -0.24f), new Vector2(0.16f, -0.20f), new Vector2(0.16f, -0.12f), new Vector2(0.23f, -0.09f), new Vector2(0.25f, -0.02f), new Vector2(0.25f, 0.03f), new Vector2(0f, 0.06f),
        };
        static readonly Vector2[] StringProfile = { new Vector2(0f, -0.07f), new Vector2(0.06f, -0.07f), new Vector2(0.10f, -0.02f), new Vector2(0.10f, 0.03f), new Vector2(0f, 0.09f) };
        static readonly Vector2[] CorbelProfile = { new Vector2(0f, -0.22f), new Vector2(0.05f, -0.20f), new Vector2(0.10f, -0.14f), new Vector2(0.13f, -0.06f), new Vector2(0.16f, -0.04f), new Vector2(0.16f, 0f), new Vector2(0f, 0f) };
        static readonly Vector2[] SillProfile = { new Vector2(0f, -0.14f), new Vector2(0.16f, -0.14f), new Vector2(0.18f, -0.08f), new Vector2(0.02f, 0.03f), new Vector2(0f, 0.03f) };

        static Vector2[] PlinthProfile(float h, float out_ = 0.15f) =>
            new[] { new Vector2(0f, 0f), new Vector2(out_, 0f), new Vector2(out_, h - 0.16f), new Vector2(0.045f, h - 0.03f), new Vector2(0.045f, h + 0.02f), new Vector2(0f, h + 0.05f) };

        /// <summary>Runs a moulding along a face from u0 to u1 at height y: its profile is (d out of the wall, h above y) from the bottom to the top. At a corner of the building (mitre) it turns with it, each point of the profile
        /// running on by its own d; a free end is closed.</summary>
        static void Mould(MeshBuilder mb, Material m, in WallPlane w, float u0, float u1, float y, Vector2[] profile, bool mitreStart = false, bool mitreEnd = false)
        {
            if (u1 - u0 < 0.02f) return;
            float arc = 0f;
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                Vector2 p = profile[i], q = profile[i + 1];
                float len = (q - p).magnitude;
                if (len < 1e-4f) continue;
                float a0 = mitreStart ? u0 - p.x : u0, a1 = mitreStart ? u0 - q.x : u0, b0 = mitreEnd ? u1 + p.x : u1, b1 = mitreEnd ? u1 + q.x : u1;
                var facing = w.n * (q.y - p.y) - Vector3.up * (q.x - p.x);
                mb.Quad(m, w.P(a0, y + p.y, p.x), w.P(b0, y + p.y, p.x), w.P(b1, y + q.y, q.x), w.P(a1, y + q.y, q.x),
                        new Vector2(a0, arc), new Vector2(b0, arc), new Vector2(b1, arc + len), new Vector2(a1, arc + len), facing);
                arc += len;
            }
            if (!mitreStart) MouldEnd(mb, m, w, u0, y, profile, -w.u);
            if (!mitreEnd) MouldEnd(mb, m, w, u1, y, profile, w.u);
        }

        static void MouldEnd(MeshBuilder mb, Material m, in WallPlane w, float u, float y, Vector2[] profile, Vector3 facing)
        {
            Vector2 first = profile[0], last = profile[profile.Length - 1], mid = (first + last) * 0.5f;
            var centre = w.P(u, y + mid.y, mid.x);
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                var a = w.P(u, y + profile[i].y, profile[i].x); var b = w.P(u, y + profile[i + 1].y, profile[i + 1].x);
                mb.QuadW(m, centre, a, b, b, facing);
            }
        }

        /// <summary>A moulding made of blocks with a joint between them, not of one long strip (cornices, plinths, copings).</summary>
        static void MouldRun(MeshBuilder mb, Material m, WallPlane w, float u0, float u1, float y, Vector2[] profile, bool mitreStart, bool mitreEnd, Rng rng, float shortest = 1.0f, float longest = 1.7f)
        {
            float x = u0; bool first = true;
            while (x < u1 - 0.02f)
            {
                float next = x + rng.Range(shortest, longest);
                if (u1 - next < shortest * 0.6f) next = u1;
                bool last = next >= u1 - 0.001f;
                Mould(mb, m, w, first ? x : x + 0.006f, last ? u1 : next - 0.006f, y, profile, first && mitreStart, last && mitreEnd);
                x = next; first = false;
            }
        }

        /// <summary>The little stone brackets that carry a cornice, one every 46 cm.</summary>
        static void Corbels(MeshBuilder mb, Material m, in WallPlane w, float u0, float u1, float y, List<Vector2> skip = null)
        {
            if (u1 - u0 < 0.3f) return;
            int n = Mathf.Max(1, Mathf.FloorToInt((u1 - u0) / 0.46f));
            float pitch = (u1 - u0) / n;
            for (int i = 0; i < n; i++)
            {
                float c = u0 + pitch * (i + 0.5f);
                if (skip == null || !Overlaps(skip, c, 0.07f)) Mould(mb, m, w, c - 0.065f, c + 0.065f, y, CorbelProfile);
            }
        }

        /// <summary>A bar of one section from a to b: the section is a convex polygon of (across, up) round the line, 'across' horizontal (out of the wall). Copings along slopes, the rakes of a gable, tracery.</summary>
        static void Bar(MeshBuilder mb, Material m, Vector3 a, Vector3 b, Vector3 across, Vector2[] section, bool caps = true)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.005f) return;
            d /= len;
            across = (across - d * Vector3.Dot(across, d)).normalized;
            var up = Vector3.Cross(d, across).normalized;
            if (up.y < 0f) up = -up;
            Vector2 mid = Vector2.zero;
            foreach (var s in section) mid += s;
            mid /= section.Length;
            Vector3 At(Vector2 s) => across * s.x + up * s.y;
            float arc = 0f;
            for (int i = 0; i < section.Length; i++)
            {
                Vector2 p = section[i], q = section[(i + 1) % section.Length];
                float wide = (q - p).magnitude;
                mb.Quad(m, a + At(p), b + At(p), b + At(q), a + At(q), new Vector2(0f, arc), new Vector2(len, arc), new Vector2(len, arc + wide), new Vector2(0f, arc + wide), At((p + q) * 0.5f - mid));
                arc += wide;
            }
            if (!caps) return;
            for (int i = 1; i + 1 < section.Length; i++)
            {
                mb.QuadW(m, a + At(section[0]), a + At(section[i]), a + At(section[i + 1]), a + At(section[i + 1]), -d);
                mb.QuadW(m, b + At(section[0]), b + At(section[i]), b + At(section[i + 1]), b + At(section[i + 1]), d);
            }
        }

        /// <summary>A rectangular section for <see cref="Bar"/>: x0 to x1 across, y0 to y1 up.</summary>
        static Vector2[] Section(float x0, float x1, float y0, float y1) => new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) };

        static void Tri(MeshBuilder mb, Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 facing) => mb.QuadW(m, a, b, c, c, facing);

        static void Pyramid(MeshBuilder mb, Material m, Vector3 foot, float half, float height)
        {
            var apex = foot + Vector3.up * height;
            Vector3 Corner(int i) => foot + new Vector3(i == 1 || i == 2 ? half : -half, 0f, i >= 2 ? half : -half);
            for (int i = 0; i < 4; i++)
            {
                var a = Corner(i); var b = Corner((i + 1) % 4);
                Tri(mb, m, a, b, apex, (a + b) * 0.5f - foot + Vector3.up * half);
            }
        }

        /// <summary>A faceted ball (an octahedron): finials and crockets.</summary>
        static void Ball(MeshBuilder mb, Material m, Vector3 at, float r)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.right, b = Quaternion.Euler(0f, (i + 1) * 90f, 0f) * Vector3.right;
                Tri(mb, m, at + a * r, at + b * r, at + Vector3.up * r, a + b + Vector3.up);
                Tri(mb, m, at + a * r, at + b * r, at - Vector3.up * r, a + b - Vector3.up);
            }
        }

        /// <summary>A pinnacle: a square shaft with a band, four little gables, a spirelet and a ball on its point. 'foot' is the middle of its base.</summary>
        static void Pinnacle(MeshBuilder mb, FacadeStyle st, Vector3 foot, float side, float shaft, float spire)
        {
            if (PryingEyes.Edition.Pirate && st.gold != null) { LanternPost(mb, st, foot, side, shaft, spire); return; }
            float half = side * 0.5f;
            mb.Box(st.stones[1], foot + Vector3.up * (shaft * 0.5f), new Vector3(side, shaft, side), 0f, false, true);
            mb.Box(st.trim, foot + Vector3.up * (shaft + 0.03f), new Vector3(side + 0.08f, 0.06f, side + 0.08f));
            float gy = shaft + 0.06f, gable = side * 0.85f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 n = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward, along = Vector3.Cross(Vector3.up, n);
                var f = foot + Vector3.up * gy + n * (half + 0.015f);
                Tri(mb, st.trim, f - along * half, f + along * half, f + Vector3.up * gable, n);
                Tri(mb, st.trim, f - along * half, f + along * half, f + Vector3.up * gable, -n);
            }
            Pyramid(mb, st.stones[0], foot + Vector3.up * gy, half * 0.92f, spire);
            Ball(mb, st.trim, foot + Vector3.up * (gy + spire + side * 0.1f), side * 0.2f);
            mb.Box(st.trim, foot + Vector3.up * (gy + spire + side * 0.34f), new Vector3(side * 0.12f, side * 0.24f, side * 0.12f));
        }

        /// <summary>An eight-sided spire of slate, bell-cast at the foot, laid course over course, with a roll of lead on every hip and an iron spike with its balls on the point. Its faces look the four ways.</summary>
        static void SlateSpire(MeshBuilder mb, FacadeStyle st, Vector3 foot, float radius, float height, bool detail)
        {
            Vector3 Dir(int k) { float a = (k + 0.5f) * Mathf.PI / 4f; return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
            float R(float t) { float flare = Mathf.Max(0f, 1f - t / 0.17f); return radius * (1f - t) + radius * 0.15f * flare * flare; }
            Vector3 At(int k, float r, float y) => foot + Dir(k) * r + Vector3.up * y;
            int courses = detail ? Mathf.Max(8, Mathf.RoundToInt(height / 0.23f)) : 6;
            float arc = 0f;
            for (int i = 0; i < courses; i++)
            {
                float t0 = i / (float)courses, t1 = (i + 1f) / courses;
                float lip = detail && i > 0 ? 0.025f : 0f;
                float r0 = R(t0) + lip, r1 = R(t1), y0 = height * t0 - (lip > 0f ? 0.015f : 0f), y1 = height * t1;
                float slant = Vector2.Distance(new Vector2(r0, y0), new Vector2(r1, y1));
                for (int k = 0; k < 8; k++)
                {
                    Vector3 a = At(k, r0, y0), b = At(k + 1, r0, y0), c = At(k + 1, r1, y1), d = At(k, r1, y1), mid = (Dir(k) + Dir(k + 1)).normalized;
                    float low = Vector3.Distance(a, b) * 0.5f, high = Vector3.Distance(c, d) * 0.5f, u = k * 0.37f + (i % 2) * 0.1f;
                    mb.Quad(st.roofPitch, a, b, c, d, new Vector2(u - low, arc), new Vector2(u + low, arc), new Vector2(u + high, arc + slant), new Vector2(u - high, arc + slant), mid + Vector3.up * 0.3f);
                    if (lip > 0f) mb.QuadW(st.roofPitch, At(k, R(t0), height * t0), At(k + 1, R(t0), height * t0), b, a, mid - Vector3.up * 2f);   // the edge of the course, seen from below
                }
                arc += slant;
            }
            var tip = foot + Vector3.up * height;
            if (!detail) return;
            for (int k = 0; k < 8; k++)
                for (int j = 0; j < 4; j++)
                {
                    float t0 = j / 4f, t1 = j == 3 ? 0.99f : (j + 1) / 4f;
                    mb.Beam(st.roofFlat, At(k, R(t0) + 0.022f, height * t0), At(k, R(t1) + 0.014f, height * t1), 0.05f, 0.035f, Dir(k));
                }
            Ball(mb, st.roofFlat, tip + Vector3.up * 0.02f, 0.12f);
            mb.Beam(st.metal, tip, tip + Vector3.up * 0.75f, 0.035f, 0.035f, Vector3.forward);
            Ball(mb, st.metal, tip + Vector3.up * 0.4f, 0.065f);
            Ball(mb, st.metal, tip + Vector3.up * 0.78f, 0.04f);
        }

        /// <summary>A turned shaft: rings of (height above the foot, radius) from the bottom up.</summary>
        static void Lathe(MeshBuilder mb, Material m, Vector3 foot, Vector2[] profile, int faces)
        {
            Vector3 Radial(int i) { float a = i * (2f * Mathf.PI / faces); return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
            Vector3 P(Vector2 ring, Vector3 radial) => foot + Vector3.up * ring.x + radial * ring.y;
            for (int r = 1; r < profile.Length; r++)
                for (int i = 0; i < faces; i++)
                {
                    Vector3 a = Radial(i), b = Radial(i + 1);
                    Vector2 low = profile[r - 1], high = profile[r];
                    Vector3 n0 = (a * (high.x - low.x) + Vector3.up * (low.y - high.y)).normalized, n1 = (b * (high.x - low.x) + Vector3.up * (low.y - high.y)).normalized;
                    float u0 = i * (0.6f / faces), u1 = (i + 1) * (0.6f / faces);
                    mb.QuadSmooth(m, P(low, a), P(low, b), P(high, b), P(high, a), n0, n1, n1, n0, new Vector2(u0, low.x), new Vector2(u1, low.x), new Vector2(u1, high.x), new Vector2(u0, high.x));
                }
        }

        /// <summary>A round bar along a path: the lids of the eye and the ring round its iris.</summary>
        static void Tube(MeshBuilder mb, Material m, Vector3[] path, Func<int, float> radius, int sides, Vector3 hint, bool closed = false)
        {
            int n = path.Length;
            var ring = new Vector3[n, sides]; var normal = new Vector3[n, sides];
            for (int i = 0; i < n; i++)
            {
                Vector3 prev = path[closed ? (i + n - 1) % n : Mathf.Max(0, i - 1)], next = path[closed ? (i + 1) % n : Mathf.Min(n - 1, i + 1)];
                Vector3 t = (next - prev).normalized, s = Vector3.Cross(t, hint).normalized, b = Vector3.Cross(s, t);
                float r = radius(i);
                for (int k = 0; k < sides; k++)
                {
                    float a = k * 2f * Mathf.PI / sides;
                    normal[i, k] = s * Mathf.Cos(a) + b * Mathf.Sin(a);
                    ring[i, k] = path[i] + normal[i, k] * r;
                }
            }
            for (int i = 0; i < (closed ? n : n - 1); i++)
            {
                int j = (i + 1) % n;
                for (int k = 0; k < sides; k++)
                {
                    int l = (k + 1) % sides;
                    mb.QuadSmooth(m, ring[i, k], ring[j, k], ring[j, l], ring[i, l], normal[i, k], normal[j, k], normal[j, l], normal[i, l],
                                  new Vector2(i * 0.05f, k * 0.05f), new Vector2(i * 0.05f + 0.05f, k * 0.05f), new Vector2(i * 0.05f + 0.05f, k * 0.05f + 0.05f), new Vector2(i * 0.05f, k * 0.05f + 0.05f));
                }
            }
        }
    }
}
