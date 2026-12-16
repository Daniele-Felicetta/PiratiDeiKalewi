// Translated for the Godot port from the Unity edition's Scripts/Proc/FloorBuilder.Tower.cs:
// the same drawing, with the few Unity maths types it uses replaced by UnityMath.cs.
using System.Collections.Generic;
using PryingEyes.Proc;
using Material = Godot.Material;
using Ashlar = PryingEyes.Deserto.Ashlar;
using Fill = PryingEyes.Deserto.Fill;
using PaneKind = PryingEyes.Deserto.Pane;
using ScarKind = PryingEyes.Deserto.ScarKind;
using TowerDress = PryingEyes.Deserto.TowerDress;
using TowerKind = PryingEyes.Deserto.TowerKind;
using TowerLook = PryingEyes.Deserto.TowerLook;
using TowerScar = PryingEyes.Deserto.TowerScar;
using TowerWindow = PryingEyes.Deserto.TowerWindow;

namespace DesertPrototype.Facades
{
    /// <summary>The towers of the desert seen from outside. A tower was a stack of identical boxes with the same blind window stamped every three metres, a band at every floor and the same pyramid on every
    /// corner: it read as a toy. Here every tower is one of four kinds (Rules/Desert/TowerDress.cs decides which, and where each window, patch and crack goes): a foot of dressed stone on a battered plinth,
    /// quoins, buttresses or pilasters at its corners, strings every few floors, windows with their frames, sills and arches (walled up, broken, boarded, shuttered or lit), a doorway with the eye of the
    /// house over it, and a crown and turrets of its own. Only what is seen: the shell, its colliders, the openings, the climbing grooves and the parapet that holds up whoever walks the roof stay as they
    /// were. The skin seen from far (SiteFacade) shows the same windows and the same silhouette with a handful of quads.</summary>
    public static partial class FloorBuilder
    {
        /// <summary>The look of the tower whose floor is being built (null: the place is not a tower) and which floor of how many; DesertSites and SiteFacade set them.</summary>
        public static TowerLook FacadeTower;
        public static int FacadeLevel, FacadeLevels;
        static bool Towered => FacadeTower != null && !LegacyWalls;

        /// <summary>How a stretch of outside wall ends: at a corner of the building, straight into the next stretch of the same face, or against a wall that stands out of it.</summary>
        enum RunEnd { Convex, Straight, Concave }

        /// <summary>One stretch of outside wall of a floor of a tower.</summary>
        sealed class Stretch
        {
            public WallPlane p;                          // x along the stretch, y above the floor, d out of the outer face
            public float len, top, x0, x1;               // the length of the segment, the height of its wall, where the face starts and ends (past a corner, short of an inner one)
            public RunEnd e0, e1;
            public bool primary, ground, crown;          // along x (of the two faces of a corner, the one the long corner stones pass it on); the floor with the door; the one with the crown
            public TowerLook k;
            public int level, levels, key;
        }

        static readonly List<TowerWindow> drawnWindows = new List<TowerWindow>();
        static readonly List<TowerScar> drawnScars = new List<TowerScar>();
        static readonly List<float> columnXs = new List<float>();

        static RunEnd EndOf(Plan plan, Room r, Side s, Seg seg, bool atStart)
        {
            bool ax = Plan.AlongX(s);
            int line = Plan.Line(r, s), along = atStart ? seg.a0 - 1 : seg.a1 + 1;
            int step = s == Side.S || s == Side.W ? -1 : 1;
            if (Covered(plan, ax ? along : line + step, ax ? line + step : along)) return RunEnd.Concave;
            return Covered(plan, ax ? along : line - step, ax ? line - step : along) ? RunEnd.Straight : RunEnd.Convex;
        }

        /// <summary>The stretch of outside wall of a run: where its face starts and ends and how its ends meet the rest of the building.</summary>
        static Stretch StretchOf(Plan plan, Room r, Side s, Seg seg, in Run w)
        {
            var t = new Stretch { p = new WallPlane(w.o, w.u, w.n), len = w.len, top = w.top(0f), primary = Plan.AlongX(s) };
            t.e0 = EndOf(plan, r, s, seg, true); t.e1 = EndOf(plan, r, s, seg, false);
            t.x0 = t.e0 == RunEnd.Convex ? -TH : t.e0 == RunEnd.Concave ? TH : 0f;
            t.x1 = t.len + (t.e1 == RunEnd.Convex ? TH : t.e1 == RunEnd.Concave ? -TH : 0f);
            return t;
        }

        static void TowerRun(Plan plan, Room r, Side s, Seg seg, in Run w, FacadeStyle st, bool roofed, bool crown, bool farSkin, bool detail, MeshBuilder dress, MeshBuilder skin)
        {
            var k = FacadeTower;
            var t = StretchOf(plan, r, s, seg, w);
            t.k = k; t.level = FacadeLevel; t.levels = Mathf.Max(1, FacadeLevels);
            t.ground = t.level == 0;
            t.crown = roofed && crown;
            t.key = TowerDress.Run(r.id, (int)s, seg.a0);

            // the real openings of this stretch, and what the drawn windows keep clear of: them, the corners, a drain pipe
            var reals = new List<(float c, float hw, Opening o)>();
            var doors = new List<Vector2>();
            var taken = new List<(float a, float b)>();
            foreach (var o in plan.OpeningsOn(r, s))
            {
                if (o.b >= 0 || o.oneSided) continue;
                float c = M(o.center) - w.sa, hw = o.width * 0.05f;
                if (c - hw < -0.001f || c + hw > t.len + 0.001f) continue;
                reals.Add((c, hw, o));
                bool door = o.sill < 0.01f;
                if (door) doors.Add(new Vector2(c - hw, c + hw));
                float margin = door ? (t.ground ? 0.72f : 0.4f) : 0.38f;
                taken.Add((c - hw - margin, c + hw + margin));
            }
            float pipe = TowerDress.Pipe(k, t.key, t.len);
            if (pipe >= 0f)
                foreach (var g in taken) if (pipe + 0.2f > g.a && pipe - 0.2f < g.b) { pipe = -1f; break; }
            if (pipe >= 0f) taken.Add((pipe - 0.22f, pipe + 0.22f));
            if (t.e0 != RunEnd.Straight) taken.Add((-9f, t.e0 == RunEnd.Convex ? 0.45f : TH + 0.2f));
            if (t.e1 != RunEnd.Straight) taken.Add((t.len - (t.e1 == RunEnd.Convex ? 0.45f : TH + 0.2f), t.len + 9f));
            TowerDress.Windows(k, t.key, t.level, t.levels, t.len, taken, drawnWindows);

            if (!detail)
            {
                if (farSkin && skin != null) TowerFar(skin, st, t, reals, drawnWindows, unchecked(r.seed * 131 + (int)s * 977 + seg.a0 * 3 + t.level * 7919));
                if (t.crown) TowerCrown(dress, st, plan, r, s, seg, t, false);
                return;
            }

            if (t.ground) TowerBase(dress, st, t, reals, drawnWindows);
            TowerCorners(dress, st, t, taken, drawnWindows);
            if (t.level < t.levels - 1 && t.level % k.stringEvery == k.stringShift)
                Mould(dress, st.trim, t.p, t.x0, t.x1, TowerDress.Floor - 0.04f, StringProfile, t.e0 == RunEnd.Convex, t.e1 == RunEnd.Convex);
            foreach (var win in drawnWindows) DrawWindow(dress, st, t.p, win, k, t.level);
            foreach (var (c, hw, o) in reals)
            {
                if (o.sill >= 0.01f) RealWindow(dress, st, t.p, c, hw, o, k);
                else if (t.ground) TowerPortal(dress, st, t.p, c, hw, o.top, k);
                else DoorFrame(dress, st, t.p, c, hw, o.top);
            }
            TowerDress.Scars(k, t.key, t.level, t.levels, t.len, t.ground ? k.BaseHeight + 0.25f : 0.4f, drawnWindows, taken, drawnScars);
            foreach (var scar in drawnScars) DrawScar(dress, st, t.p, scar);
            if (pipe >= 0f) DrawPipe(dress, st, t.p, pipe, t.crown ? t.top - 0.6f : TowerDress.Floor, t.crown);
            if (FacadeDrift) Drift(dress, w, t.len, doors);
            if (t.crown) TowerCrown(dress, st, plan, r, s, seg, t, true);
            else if (t.level == t.levels - 1) Solid(dress, st.trim, t.p, -0.12f, t.len + 0.12f, t.top - 0.04f, t.top + 0.07f, InnerFlush, 0.09f);
        }

        // ------------------------------------------------------------------ pieces on a plane
        /// <summary>A box on a plane: from x0 to x1 along it, y0 to y1 up, d0 to d1 out.</summary>
        static void Solid(MeshBuilder mb, Material m, in WallPlane p, float x0, float x1, float y0, float y1, float d0, float d1, bool bottom = true)
        {
            if (x1 - x0 < 0.005f || y1 - y0 < 0.005f || d1 - d0 < 0.005f) return;
            float yaw = Mathf.Atan2(-p.u.z, p.u.x) * Mathf.Rad2Deg;
            mb.Box(m, p.P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (d0 + d1) * 0.5f), new Vector3(x1 - x0, y1 - y0, d1 - d0), yaw, true, bottom);
        }

        /// <summary>A flat rectangle at depth d of a plane, looking out of it.</summary>
        static void Panel(MeshBuilder mb, Material m, in WallPlane p, float x0, float x1, float y0, float y1, float d)
        {
            if (x1 - x0 < 0.005f || y1 - y0 < 0.005f) return;
            mb.QuadW(m, p.P(x0, y0, d), p.P(x1, y0, d), p.P(x1, y1, d), p.P(x0, y1, d), p.n);
        }

        /// <summary>The filling of an opening: a rectangle from the sill to the springing and, if it has an arch (rise above 0), the arch over it.</summary>
        static void Filling(MeshBuilder mb, Material m, in WallPlane p, float c, float hw, float sill, float spring, float rise, float d)
        {
            Panel(mb, m, p, c - hw, c + hw, sill, spring, d);
            if (rise <= 0f) return;
            const int n = 8;
            for (int i = 0; i < n; i++)
            {
                float a = -hw + 2f * hw * i / n, b = -hw + 2f * hw * (i + 1) / n;
                float ya = Ashlar.ArchHead(a, hw, spring, rise), yb = Ashlar.ArchHead(b, hw, spring, rise);
                mb.QuadW(m, p.P(c + a, spring, d), p.P(c + b, spring, d), p.P(c + b, yb, d), p.P(c + a, ya, d), p.n);
            }
        }

        /// <summary>The stones of an arch: a band f wide round the opening, standing 'depth' out of the wall, with its soffit and its back.</summary>
        static void ArchBand(MeshBuilder mb, Material m, in WallPlane p, float c, float hw, float spring, float rise, float f, float depth, int n)
        {
            float inner = Ashlar.ArchAngle(hw, rise, 0f), outer = Ashlar.ArchAngle(hw, rise, f);
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < n; i++)
                {
                    float t0 = i / (float)n, t1 = (i + 1) / (float)n;
                    Ashlar.ArchPoint(hw, spring, rise, 0f, inner * t0, side, out float ax, out float ay);
                    Ashlar.ArchPoint(hw, spring, rise, 0f, inner * t1, side, out float bx, out float by);
                    Ashlar.ArchPoint(hw, spring, rise, f, outer * t0, side, out float cx, out float cy);
                    Ashlar.ArchPoint(hw, spring, rise, f, outer * t1, side, out float dx, out float dy);
                    Vector3 i0 = p.P(c + ax, ay, depth), i1 = p.P(c + bx, by, depth), o0 = p.P(c + cx, cy, depth), o1 = p.P(c + dx, dy, depth);
                    mb.QuadW(m, i0, o0, o1, i1, p.n);
                    var radial = (o0 + o1) * 0.5f - (i0 + i1) * 0.5f;
                    mb.QuadW(m, p.P(c + ax, ay), p.P(c + bx, by), i1, i0, -radial);
                    mb.QuadW(m, p.P(c + cx, cy), p.P(c + dx, dy), o1, o0, radial);
                }
        }

        /// <summary>A round window: the filling, a ring of stones and, if 'bars', a cross of lead.</summary>
        static void Oculus(MeshBuilder mb, FacadeStyle st, WallPlane p, float c, float y, float r, float f, float depth, Material fill, float fillDepth, bool bars)
        {
            const int n = 12;
            Vector3 At(float a, float radius, float d) => p.P(c + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius, d);
            for (int i = 0; i < n; i++)
            {
                float a0 = i * 2f * Mathf.PI / n, a1 = (i + 1) * 2f * Mathf.PI / n;
                Tri(mb, fill, p.P(c, y, fillDepth), At(a0, r, fillDepth), At(a1, r, fillDepth), p.n);
                mb.QuadW(st.trim, At(a0, r, depth), At(a0, r + f, depth), At(a1, r + f, depth), At(a1, r, depth), p.n);
                var radial = At((a0 + a1) * 0.5f, 1f, 0f) - p.P(c, y);
                mb.QuadW(st.trim, At(a0, r, 0f), At(a1, r, 0f), At(a1, r, depth), At(a0, r, depth), -radial);
                mb.QuadW(st.trim, At(a0, r + f, 0f), At(a1, r + f, 0f), At(a1, r + f, depth), At(a0, r + f, depth), radial);
            }
            if (!bars) return;
            Solid(mb, st.metal, p, c - r, c + r, y - 0.018f, y + 0.018f, 0.014f, 0.03f);
            Solid(mb, st.metal, p, c - 0.018f, c + 0.018f, y - r, y + r, 0.014f, 0.034f);
        }

        /// <summary>A triangular prism standing on a block (a pointed merlon): front, back, the two slopes and the underside.</summary>
        static void Gable(MeshBuilder mb, Material m, in WallPlane p, float x0, float x1, float y0, float y1, float d0, float d1)
        {
            float mid = (x0 + x1) * 0.5f;
            Tri(mb, m, p.P(x0, y0, d1), p.P(x1, y0, d1), p.P(mid, y1, d1), p.n);
            Tri(mb, m, p.P(x0, y0, d0), p.P(x1, y0, d0), p.P(mid, y1, d0), -p.n);
            mb.QuadW(m, p.P(x0, y0, d0), p.P(x0, y0, d1), p.P(mid, y1, d1), p.P(mid, y1, d0), Vector3.up - p.u);
            mb.QuadW(m, p.P(x1, y0, d0), p.P(x1, y0, d1), p.P(mid, y1, d1), p.P(mid, y1, d0), Vector3.up + p.u);
            mb.QuadW(m, p.P(x0, y0, d0), p.P(x1, y0, d0), p.P(x1, y0, d1), p.P(x0, y0, d1), Vector3.down);
        }

        /// <summary>One horn of a swallow-tailed merlon: a prism highest on its outer side, sloping to the notch.</summary>
        static void Horn(MeshBuilder mb, Material m, in WallPlane p, float outer, float notch, float y0, float y1, float d0, float d1)
        {
            Tri(mb, m, p.P(outer, y0, d1), p.P(notch, y0, d1), p.P(outer, y1, d1), p.n);
            Tri(mb, m, p.P(outer, y0, d0), p.P(notch, y0, d0), p.P(outer, y1, d0), -p.n);
            var away = p.u * Mathf.Sign(outer - notch);
            mb.QuadW(m, p.P(outer, y0, d0), p.P(outer, y0, d1), p.P(outer, y1, d1), p.P(outer, y1, d0), away);
            mb.QuadW(m, p.P(notch, y0, d0), p.P(notch, y0, d1), p.P(outer, y1, d1), p.P(outer, y1, d0), Vector3.up - away);
        }

        // ------------------------------------------------------------------ the foot, the corners
        static Vector2[] TowerPlinth(TowerKind kind)
        {
            switch (kind)
            {
                case TowerKind.Keep: return new[] { new Vector2(0f, 0f), new Vector2(0.30f, 0f), new Vector2(0.30f, 0.30f), new Vector2(0.08f, 1.36f), new Vector2(0.12f, 1.40f), new Vector2(0.12f, 1.50f), new Vector2(0f, 1.56f) };
                case TowerKind.Belfry: return PlinthProfile(0.85f, 0.18f);
                case TowerKind.Palace: return PlinthProfile(0.72f, 0.14f);
                default: return PlinthProfile(0.60f, 0.12f);
            }
        }

        /// <summary>The shape a window cuts out of the stones of the foot (x0: where the stones start).</summary>
        static Ashlar.Hole HoleOf(TowerWindow w, float x0)
        {
            float c = w.c, hw = w.hw, sill = w.sill, head = w.head;
            if (w.pane == PaneKind.Eye)
            {
                float cy = (sill + head) * 0.5f, round = hw + 0.03f;
                float Half(float u) => Mathf.Sqrt(Mathf.Max(0f, round * round - (u + x0 - c) * (u + x0 - c)));
                return new Ashlar.Hole { u0 = c - round - x0, u1 = c + round - x0, lo = u => cy - Half(u), hi = u => cy + Half(u) };
            }
            float side = w.pane == PaneKind.Cross ? 0.41f : hw + 0.02f, low = w.pane == PaneKind.Cross ? sill - 0.08f : sill - 0.02f;
            float spring = SpringOf(w.pane, hw, head, out float rise);
            if (w.pane == PaneKind.Twin) rise = hw;
            var hole = new Ashlar.Hole { u0 = c - side - x0, u1 = c + side - x0, lo = u => low };
            if (rise > 0f) hole.hi = u => Ashlar.ArchHead(u + x0 - c, side, spring, rise + 0.02f);
            else { float high = w.pane == PaneKind.Cross ? head + 0.08f : head + 0.02f; hole.hi = u => high; }
            return hole;
        }

        /// <summary>Runs a moulding along the whole face of a stretch, turning the corners of the building, round what is cut out of it.</summary>
        static void MouldRound(MeshBuilder mb, Material m, Stretch t, float y, Vector2[] profile, List<Vector2> cuts)
        {
            cuts.Sort((a, b) => a.x.CompareTo(b.x));
            float at = t.x0;
            foreach (var c in cuts)
            {
                if (c.x > at + 0.05f) Mould(mb, m, t.p, at, Mathf.Min(c.x, t.x1), y, profile, at <= t.x0 && t.e0 == RunEnd.Convex, c.x >= t.x1 && t.e1 == RunEnd.Convex);
                at = Mathf.Max(at, c.y);
            }
            if (t.x1 > at + 0.05f) Mould(mb, m, t.p, at, t.x1, y, profile, at <= t.x0 && t.e0 == RunEnd.Convex, t.e1 == RunEnd.Convex);
        }

        /// <summary>The foot of a tower: courses of dressed stone cut stone by stone (the climbing joints fall between them), a plinth that spreads on the sand and a string over the stones.</summary>
        static void TowerBase(MeshBuilder mb, FacadeStyle st, Stretch t, List<(float c, float hw, Opening o)> reals, List<TowerWindow> windows)
        {
            float h = t.k.BaseHeight, x0 = t.x0;
            var profile = TowerPlinth(t.k.kind);
            float plinthTop = profile[profile.Length - 1].y;
            var holes = new List<Ashlar.Hole>();
            var low = new List<Vector2>();          // what the plinth runs round
            var over = new List<Vector2>();         // what the string over the stones runs round
            foreach (var (c, hw, o) in reals)
            {
                bool door = o.sill < 0.01f;
                float grow = door ? 0.05f : 0.02f, at = c, half = hw, floor = door ? -0.1f : o.sill - 0.02f;
                var opening = o;
                holes.Add(new Ashlar.Hole { u0 = c - hw - grow - x0, u1 = c + hw + grow - x0, lo = u => floor, hi = u => opening.Head(u + x0 - at, half) + grow });
                if (door) low.Add(new Vector2(c - hw - 0.58f, c + hw + 0.58f));
                else if (o.sill - 0.15f < plinthTop) low.Add(new Vector2(c - hw - 0.22f, c + hw + 0.22f));
                if (door || o.top + 0.4f > h) over.Add(new Vector2(c - hw - (door ? 0.66f : 0.24f), c + hw + (door ? 0.66f : 0.24f)));
            }
            foreach (var w in windows)
            {
                float span = TowerDress.HalfSpan(w);
                TowerDress.Reach(w, out float lo, out float hi);
                if (lo < h) holes.Add(HoleOf(w, x0));
                if (lo < plinthTop) low.Add(new Vector2(w.c - span, w.c + span));
                if (lo < h + 0.13f && hi > h - 0.05f) over.Add(new Vector2(w.c - span, w.c + span));
            }
            Masonry(mb, st.dressed, t.p.Shifted(x0, 0f), t.x1 - x0, u => 0f, u => h, null, holes, t.e0 == RunEnd.Convex, t.e1 == RunEnd.Convex, t.primary);
            MouldRound(mb, st.plinth, t, 0f, profile, low);
            MouldRound(mb, st.trim, t, h + 0.03f, StringProfile, over);
        }

        static void TowerCorners(MeshBuilder mb, FacadeStyle st, Stretch t, List<(float a, float b)> taken, List<TowerWindow> windows)
        {
            var k = t.k;
            bool top = t.level == t.levels - 1;
            bool capital = top || t.level % k.stringEvery == k.stringShift;
            switch (k.kind)
            {
                case TowerKind.Belfry: Buttresses(mb, st, t); break;
                case TowerKind.Palace: CornerPilasters(mb, st, t, capital); break;
                default: Quoins(mb, st.trim, t, t.ground ? k.baseCourses : 0); break;
            }
            if ((k.kind != TowerKind.Palace && k.kind != TowerKind.Ward) || t.len < 6.5f) return;
            // lesene between the columns of windows of the long walls
            bool palace = k.kind == TowerKind.Palace;
            float half = palace ? 0.16f : 0.21f, depth = palace ? 0.065f : 0.075f, from = t.ground ? k.BaseHeight : 0f;
            TowerDress.Columns(k, t.len, columnXs);
            for (int i = 0; i + 1 < columnXs.Count; i++)
            {
                float m = (columnXs[i] + columnXs[i + 1]) * 0.5f;
                bool clear = true;
                foreach (var g in taken) if (m + half > g.a && m - half < g.b) clear = false;
                foreach (var w in windows) if (Mathf.Abs(w.c - m) < TowerDress.HalfSpan(w) + half - 0.05f) clear = false;
                if (!clear) continue;
                Solid(mb, palace ? st.trim : st.wall, t.p, m - half, m + half, from, TowerDress.Floor, 0f, depth, false);
                if (palace && capital) Solid(mb, st.trim, t.p, m - half - 0.05f, m + half + 0.05f, t.top - 0.47f, t.top - 0.33f, 0f, depth + 0.06f);
            }
        }

        /// <summary>The corner stones: long on one face and short on the other, changing course by course (the climbing courses).</summary>
        static void Quoins(MeshBuilder mb, Material m, Stretch t, int from)
        {
            const float depth = 0.055f;
            for (int c = from; c < 10; c++)
            {
                bool longHere = (((t.level * 10 + c) & 1) == 0) == t.primary;
                float l = Mathf.Min(longHere ? 0.74f : 0.40f, t.len * 0.5f + TH), y0 = c * Ashlar.Course + 0.012f, y1 = (c + 1) * Ashlar.Course - 0.012f;
                if (t.e0 == RunEnd.Convex) Solid(mb, m, t.p, -TH - (longHere ? depth : 0f), -TH + l, y0, y1, 0f, depth);
                if (t.e1 == RunEnd.Convex) Solid(mb, m, t.p, t.len + TH - l, t.len + TH + (longHere ? depth : 0f), y0, y1, 0f, depth);
            }
        }

        static float ButtressDepth(int level, int levels)
        {
            int stage = level * 3 / Mathf.Max(1, levels);
            return stage == 0 ? 0.34f : stage == 1 ? 0.24f : 0.14f;
        }

        /// <summary>The stepped buttresses at the corners of a bell tower: deeper at the foot, with a weathered slope where they step back.</summary>
        static void Buttresses(MeshBuilder mb, FacadeStyle st, Stretch t)
        {
            float d = ButtressDepth(t.level, t.levels), next = t.level + 1 < t.levels ? ButtressDepth(t.level + 1, t.levels) : d;
            bool step = next < d - 0.001f;
            float top = step ? TowerDress.Floor - 0.38f : TowerDress.Floor;
            var p = t.p;
            for (int e = 0; e < 2; e++)
            {
                bool start = e == 0;
                if ((start ? t.e0 : t.e1) != RunEnd.Convex) continue;
                float corner = start ? -TH : t.len + TH, wide = Mathf.Min(0.52f, t.len * 0.5f + TH);
                void Span(float depth, out float a, out float b)
                {
                    float past = t.primary ? depth : 0f;
                    a = start ? corner - past : corner - wide;
                    b = start ? corner + wide : corner + past;
                }
                Span(d, out float a0, out float b0);
                Solid(mb, st.wall, p, a0, b0, 0f, top, 0f, d, false);
                if (t.ground)
                {
                    Span(d + 0.1f, out float pa, out float pb);
                    Solid(mb, st.plinth, p, start ? pa : pa - 0.06f, start ? pb + 0.06f : pb, 0f, 0.95f, 0f, d + 0.1f, false);
                }
                if (!step) continue;
                Solid(mb, st.trim, p, a0 - 0.03f, b0 + 0.03f, top - 0.07f, top, 0f, d + 0.03f);
                Span(next, out float a1, out float b1);
                mb.QuadW(st.trim, p.P(a0, top, d), p.P(b0, top, d), p.P(b1, TowerDress.Floor, next), p.P(a1, TowerDress.Floor, next), p.n + Vector3.up);
                mb.QuadW(st.wall, p.P(a0, top), p.P(a0, top, d), p.P(a1, TowerDress.Floor, next), p.P(a1, TowerDress.Floor), -p.u);
                mb.QuadW(st.wall, p.P(b0, top), p.P(b0, top, d), p.P(b1, TowerDress.Floor, next), p.P(b1, TowerDress.Floor), p.u);
            }
        }

        static void CornerPilasters(MeshBuilder mb, FacadeStyle st, Stretch t, bool capital)
        {
            float from = t.ground ? t.k.BaseHeight : 0f;
            for (int e = 0; e < 2; e++)
            {
                bool start = e == 0;
                if ((start ? t.e0 : t.e1) != RunEnd.Convex) continue;
                float corner = start ? -TH : t.len + TH, wide = Mathf.Min(0.46f, t.len * 0.5f + TH), past = t.primary ? 0.09f : 0f;
                float a = start ? corner - past : corner - wide, b = start ? corner + wide : corner + past;
                Solid(mb, st.trim, t.p, a, b, from, TowerDress.Floor, 0f, 0.09f, false);
                if (!capital) continue;
                Solid(mb, st.trim, t.p, a - (start ? 0.04f : 0.05f), b + (start ? 0.05f : 0.04f), t.top - 0.52f, t.top - 0.42f, 0f, 0.13f);
                Solid(mb, st.trim, t.p, a - (start ? 0.07f : 0.08f), b + (start ? 0.08f : 0.07f), t.top - 0.42f, t.top - 0.33f, 0f, 0.16f);
            }
        }

        // ------------------------------------------------------------------ the windows
        /// <summary>Where the arch of a window springs and how high it rises (0: a flat head).</summary>
        static float SpringOf(PaneKind pane, float hw, float head, out float rise)
        {
            switch (pane)
            {
                case PaneKind.Arched: rise = hw; return head - rise;
                case PaneKind.Lancet: rise = hw * 1.7f; return head - rise;
                case PaneKind.Louvre: rise = hw * 1.5f; return head - rise;
                case PaneKind.Twin: rise = 0f; return head - 0.95f;
                default: rise = 0f; return head;
            }
        }

        /// <summary>One drawn window: what fills it behind, the stones round it and what hangs on it.</summary>
        static void DrawWindow(MeshBuilder mb, FacadeStyle st, in WallPlane p, TowerWindow w, TowerLook k, int level)
        {
            float c = w.c, hw = w.hw, sill = w.sill, head = w.head, f = TowerDress.Frame(w.pane), fd = k.kind == TowerKind.Keep ? 0.11f : 0.09f;
            var fill = w.fill == Fill.Lit ? st.glassLit : w.fill == Fill.Walled ? st.infill : w.fill == Fill.Broken || w.fill == Fill.Boarded || w.fill == Fill.Closed ? st.dark : st.glass;
            float depth = w.fill == Fill.Walled ? 0.045f : 0.014f;
            var rng = new Rng(unchecked(k.seed * 31 + w.variant * 977 + Mathf.RoundToInt(c * 100f) + level * 13007));
            switch (w.pane)
            {
                case PaneKind.Cross: CrossLoop(mb, st, p, w, fill, depth); return;
                case PaneKind.Eye:
                    if (PryingEyes.Edition.Pirate) { CrossLoop(mb, st, p, w, fill, depth); return; }
                    Oculus(mb, st, p, c, (sill + head) * 0.5f, hw, f, fd, fill, depth, w.fill == Fill.Glass || w.fill == Fill.Lit);
                    if (w.fill == Fill.Broken) Tri(mb, st.glass, p.P(c - hw * 0.8f, sill + 0.2f, 0.019f), p.P(c + hw * 0.1f, sill + 0.05f, 0.019f), p.P(c - hw * 0.3f, sill + 0.55f, 0.019f), p.n);
                    return;
                case PaneKind.Twin: TwinLights(mb, st, p, w, fill, depth, fd); return;
                case PaneKind.Louvre: LouvreBay(mb, st, p, w, fd, rng); return;
            }
            float spring = SpringOf(w.pane, hw, head, out float rise);
            Filling(mb, fill, p, c, hw, sill, spring, rise, depth);
            Solid(mb, st.trim, p, c - hw - f - 0.04f, c + hw + f + 0.04f, sill - 0.13f, sill, 0f, fd + 0.08f);
            Solid(mb, st.trim, p, c - hw - f, c - hw, sill, spring, 0f, fd, false);
            Solid(mb, st.trim, p, c + hw, c + hw + f, sill, spring, 0f, fd, false);
            if (rise > 0f)
            {
                ArchBand(mb, st.trim, p, c, hw, spring, rise, f, fd, w.pane == PaneKind.Lancet ? 6 : 7);
                Solid(mb, st.trim, p, c - 0.065f, c + 0.065f, spring + rise - 0.03f, spring + rise + f + 0.04f, 0f, fd + 0.025f);
            }
            else Solid(mb, st.trim, p, c - hw - f - 0.05f, c + hw + f + 0.05f, head, head + 0.19f, 0f, fd + 0.025f);
            if (k.kind == TowerKind.Palace)
            {
                if (w.pane == PaneKind.Tall) Pediment(mb, st, p, c, hw + f, head, fd, w.variant);
                if (w.pane != PaneKind.Barred)
                {
                    Solid(mb, st.trim, p, c - hw - 0.04f, c - hw + 0.1f, sill - 0.22f, sill - 0.13f, 0f, fd + 0.04f);
                    Solid(mb, st.trim, p, c + hw - 0.1f, c + hw + 0.04f, sill - 0.22f, sill - 0.13f, 0f, fd + 0.04f);
                }
            }
            if (w.pane == PaneKind.Barred) Grille(mb, st.metal, p, c, hw, sill, head, fd);
            else if (w.pane != PaneKind.Slit && (w.fill == Fill.Glass || w.fill == Fill.Lit || w.fill == Fill.Open || w.fill == Fill.Hanging))
            {
                Solid(mb, st.metal, p, c - 0.022f, c + 0.022f, sill, spring + rise, 0.014f, 0.034f, false);
                float bar = sill + (spring - sill) * 0.64f;
                Solid(mb, st.metal, p, c - hw, c + hw, bar - 0.022f, bar + 0.022f, 0.014f, 0.031f);
            }
            float side = c - hw - f - 0.015f;       // where the left shutter ends when it stands open against the wall
            switch (w.fill)
            {
                case Fill.Walled:
                    for (int i = 0; i < 3; i++)
                    {
                        float bx = c + rng.Range(-hw, hw - 0.2f), by = rng.Range(sill, Mathf.Max(sill + 0.1f, spring - 0.12f));
                        Solid(mb, st.infill, p, Mathf.Max(c - hw, bx), Mathf.Min(c + hw, bx + rng.Range(0.12f, 0.26f)), by, by + 0.09f, depth, depth + 0.02f);
                    }
                    break;
                case Fill.Broken:
                    for (int i = 0; i < 4; i++)
                    {
                        if (!rng.Chance(0.6)) continue;
                        float sx = (i & 1) == 0 ? -1f : 1f; bool low = i < 2;
                        float x = c + sx * hw, y = low ? sill : spring;
                        Tri(mb, st.glass, p.P(x, y, 0.019f), p.P(x - sx * rng.Range(0.3f, 0.9f) * hw, y, 0.019f), p.P(x, y + (low ? 1f : -1f) * rng.Range(0.2f, 0.5f) * (spring - sill), 0.019f), p.n);
                    }
                    if (rng.Chance(0.55))
                        mb.Beam(st.plank, p.P(c - hw * 0.95f, sill + rng.Range(0.1f, 0.9f) * (spring - sill), 0.045f), p.P(c + hw * 0.95f, sill + rng.Range(0.1f, 0.9f) * (spring - sill), 0.045f), 0.08f, 0.03f, p.n);
                    break;
                case Fill.Boarded:
                {
                    int n = 3 + rng.Range(0, 2);
                    for (int i = 0; i < n; i++)
                    {
                        float y = sill + (spring - sill) * (i + 0.5f) / n + rng.Range(-0.05f, 0.05f), tilt = rng.Range(-0.09f, 0.09f);
                        mb.Beam(st.plank, p.P(c - hw - 0.09f, y - tilt, fd + 0.017f), p.P(c + hw + 0.09f, y + tilt, fd + 0.017f), 0.16f, 0.028f, p.n);
                    }
                    break;
                }
                case Fill.Closed:
                    ShutterLeaf(mb, st, p, c - hw + 0.008f, c - 0.006f, sill + 0.008f, spring - 0.006f, fd - 0.048f);
                    ShutterLeaf(mb, st, p, c + 0.006f, c + hw - 0.008f, sill + 0.008f, spring - 0.006f, fd - 0.048f);
                    if (rise > 0f) Filling(mb, st.shutter, p, c, hw, spring, spring, rise, fd - 0.028f);
                    break;
                case Fill.Open:
                    ShutterLeaf(mb, st, p, side - hw, side, sill, spring, 0.012f);
                    ShutterLeaf(mb, st, p, 2f * c - side, 2f * c - side + hw, sill, spring, 0.012f);
                    break;
                case Fill.Ajar:
                {
                    ShutterLeaf(mb, st, p, c - hw + 0.008f, c - 0.006f, sill + 0.008f, spring - 0.006f, fd - 0.048f);
                    // the other leaf swung out on its hinge
                    const float cos = 0.64f, sin = 0.768f;
                    float mx = c + hw - hw * 0.5f * cos, md = fd + hw * 0.5f * sin;
                    mb.Beam(st.shutter, p.P(mx, sill + 0.02f, md), p.P(mx, spring - 0.02f, md), hw - 0.02f, 0.034f, p.u * sin + p.n * cos);
                    break;
                }
                case Fill.Hanging:
                {
                    // one leaf hangs by its top hinge; the other, often, is still open against the wall
                    float angle = rng.Range(0.13f, 0.28f), length = spring - sill - 0.08f;
                    float tx = c + hw + f + hw * 0.5f + 0.02f, ty = spring - 0.04f;
                    mb.Beam(st.shutter, p.P(tx - length * Mathf.Sin(angle), ty - length * Mathf.Cos(angle), 0.045f), p.P(tx, ty, 0.045f), hw - 0.02f, 0.034f, p.n);
                    if ((w.variant & 1) == 0) ShutterLeaf(mb, st, p, side - hw, side, sill, spring, 0.012f);
                    break;
                }
            }
        }

        static void ShutterLeaf(MeshBuilder mb, FacadeStyle st, in WallPlane p, float x0, float x1, float y0, float y1, float d)
        {
            Solid(mb, st.shutter, p, x0, x1, y0, y1, d, d + 0.034f);
            Solid(mb, st.metal, p, x0 + 0.02f, x1 - 0.02f, y0 + 0.2f, y0 + 0.235f, d + 0.034f, d + 0.043f);
            Solid(mb, st.metal, p, x0 + 0.02f, x1 - 0.02f, y1 - 0.235f, y1 - 0.2f, d + 0.034f, d + 0.043f);
        }

        /// <summary>The iron bars of a ground floor window, set in front of its stones.</summary>
        static void Grille(MeshBuilder mb, Material m, in WallPlane p, float c, float hw, float sill, float head, float fd)
        {
            for (int i = 1; i <= 4; i++)
            {
                float x = c - hw + 2f * hw * i / 5f;
                Solid(mb, m, p, x - 0.017f, x + 0.017f, sill, head, fd + 0.008f, fd + 0.042f, false);
            }
            Solid(mb, m, p, c - hw - 0.05f, c + hw + 0.05f, sill + 0.26f, sill + 0.295f, fd + 0.014f, fd + 0.038f);
            Solid(mb, m, p, c - hw - 0.05f, c + hw + 0.05f, head - 0.33f, head - 0.295f, fd + 0.014f, fd + 0.038f);
        }

        /// <summary>An arrow loop in the shape of a cross, cut through a plate of four big stones (vertical fort slit in Pirate edition).</summary>
        static void CrossLoop(MeshBuilder mb, FacadeStyle st, in WallPlane p, TowerWindow w, Material fill, float depth)
        {
            float c = w.c, sill = w.sill, head = w.head, mid = sill + (head - sill) * 0.62f;
            float arm = PryingEyes.Edition.Pirate ? 0.07f : 0.25f;
            const float slit = 0.07f, half = 0.43f, d = 0.065f;
            Panel(mb, fill, p, c - arm - 0.01f, c + arm + 0.01f, sill, head, depth);
            for (int side = -1; side <= 1; side += 2)
            {
                float a = side < 0 ? c - half : c + slit, b = side < 0 ? c - slit : c + half;
                Solid(mb, st.trim, p, a, b, sill - 0.1f, mid - 0.065f, 0f, d);
                Solid(mb, st.trim, p, a, b, mid + 0.065f, head + 0.1f, 0f, d);
                Solid(mb, st.trim, p, side < 0 ? c - half : c + arm, side < 0 ? c - arm : c + half, mid - 0.065f, mid + 0.065f, 0f, d);
            }
            Solid(mb, st.trim, p, c - slit, c + slit, sill - 0.1f, sill, 0f, d);
            Solid(mb, st.trim, p, c - slit, c + slit, head, head + 0.1f, 0f, d);
        }

        /// <summary>Two round headed lights on a little column, under one arch with a round eye between them.</summary>
        static void TwinLights(MeshBuilder mb, FacadeStyle st, in WallPlane p, TowerWindow w, Material fill, float depth, float fd)
        {
            float c = w.c, hw = w.hw, sill = w.sill, head = w.head, f = TowerDress.Frame(w.pane);
            float spring = head - 0.95f, light = (hw - 0.07f) * 0.5f, off = 0.07f + light;
            for (int side = -1; side <= 1; side += 2)
            {
                Filling(mb, fill, p, c + side * off, light, sill, spring, light, depth);
                ArchBand(mb, st.trim, p, c + side * off, light, spring, light, 0.07f, fd * 0.55f, 5);
            }
            float h = spring - sill;
            Lathe(mb, st.trim, p.P(c, sill, 0.055f), new[] { new Vector2(0f, 0.095f), new Vector2(0.07f, 0.095f), new Vector2(0.11f, 0.055f), new Vector2(h - 0.17f, 0.05f), new Vector2(h - 0.1f, 0.075f), new Vector2(h - 0.1f, 0.1f), new Vector2(h, 0.1f), new Vector2(h, 0f) }, 8);
            ArchBand(mb, st.trim, p, c, hw, spring, hw, f, fd, 9);
            Solid(mb, st.trim, p, c - hw - f, c - hw, sill, spring, 0f, fd, false);
            Solid(mb, st.trim, p, c + hw, c + hw + f, sill, spring, 0f, fd, false);
            Solid(mb, st.trim, p, c - hw - f - 0.04f, c + hw + f + 0.04f, sill - 0.13f, sill, 0f, fd + 0.08f);
            Oculus(mb, st, p, c, head - 0.36f, 0.12f, 0.065f, fd * 0.55f, w.fill == Fill.Lit ? st.glassLit : st.glass, 0.014f, false);
        }

        /// <summary>The tall openings of a belfry: a pointed arch, a shaft in the middle and slanted boards that let the voice of the bells out.</summary>
        static void LouvreBay(MeshBuilder mb, FacadeStyle st, in WallPlane p, TowerWindow w, float fd, Rng rng)
        {
            float c = w.c, hw = w.hw, sill = w.sill, head = w.head, f = TowerDress.Frame(w.pane);
            float spring = SpringOf(w.pane, hw, head, out float rise);
            Filling(mb, st.dark, p, c, hw, sill, spring, rise, 0.014f);
            Solid(mb, st.trim, p, c - hw - f - 0.04f, c + hw + f + 0.04f, sill - 0.13f, sill, 0f, fd + 0.12f);
            Solid(mb, st.trim, p, c - hw - f, c - hw, sill, spring, 0f, fd + 0.02f, false);
            Solid(mb, st.trim, p, c + hw, c + hw + f, sill, spring, 0f, fd + 0.02f, false);
            ArchBand(mb, st.trim, p, c, hw, spring, rise, f, fd + 0.02f, 8);
            Solid(mb, st.trim, p, c - 0.055f, c + 0.055f, sill, spring + 0.45f, 0f, 0.17f, false);
            Solid(mb, st.trim, p, c - 0.1f, c + 0.1f, spring + 0.45f, spring + 0.55f, 0f, 0.185f);
            bool broken = w.fill == Fill.Broken;
            float over = (rise * rise - hw * hw) / (2f * hw), radius = hw + over;
            var slant = (Vector3.up * 0.77f + p.n * 0.64f).normalized;
            for (float y = sill + 0.2f; y < spring + rise - 0.32f; y += 0.33f)
            {
                float half = y <= spring ? hw : Mathf.Sqrt(Mathf.Max(0f, radius * radius - (y - spring) * (y - spring))) - over;
                if (half < 0.16f) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    if (broken && rng.Chance(0.4)) continue;
                    mb.Beam(st.plank, p.P(c + side * 0.055f, y, 0.075f), p.P(c + side * (half + 0.01f), y, 0.075f), 0.2f, 0.028f, slant);
                }
            }
            if (broken) mb.Beam(st.plank, p.P(c + 0.1f, sill + 0.2f, 0.12f), p.P(c + hw - 0.1f, sill + 1.25f, 0.12f), 0.16f, 0.03f, p.n);
        }

        /// <summary>The cornice over a tall window of a palace, with a gable on two out of three.</summary>
        static void Pediment(MeshBuilder mb, FacadeStyle st, in WallPlane p, float c, float half, float head, float fd, int variant)
        {
            Solid(mb, st.trim, p, c - half - 0.1f, c + half + 0.1f, head + 0.27f, head + 0.34f, 0f, fd + 0.09f);
            if (variant % 3 == 2) return;
            float e = half + 0.07f, y = head + 0.34f, apex = y + 0.27f;
            Tri(mb, st.trim, p.P(c - e, y, fd + 0.02f), p.P(c + e, y, fd + 0.02f), p.P(c, apex, fd + 0.02f), p.n);
            for (int side = -1; side <= 1; side += 2)
            {
                var normal = (p.u * (side * (apex - y)) + Vector3.up * e).normalized;
                mb.Beam(st.trim, p.P(c + side * (e + 0.03f), y + 0.015f, (fd + 0.07f) * 0.5f), p.P(c, apex + 0.015f, (fd + 0.07f) * 0.5f), fd + 0.07f, 0.055f, normal);
            }
        }

        /// <summary>The stones round a real window of the floor (never over it: it is seen through from inside).</summary>
        static void RealWindow(MeshBuilder mb, FacadeStyle st, in WallPlane p, float c, float hw, Opening o, TowerLook k)
        {
            const float f = 0.17f, fd = 0.11f;
            Solid(mb, st.trim, p, c - hw - f - 0.03f, c + hw + f + 0.03f, o.sill - 0.13f, o.sill + 0.015f, 0f, fd + 0.09f);
            float rise = o.Pointed ? o.RiseFactor * hw : 0f, spring = o.top - rise;
            Solid(mb, st.trim, p, c - hw - f, c - hw + 0.005f, o.sill, spring, 0f, fd, false);
            Solid(mb, st.trim, p, c + hw - 0.005f, c + hw + f, o.sill, spring, 0f, fd, false);
            if (o.Pointed)
            {
                ArchBand(mb, st.trim, p, c, hw, spring, rise, f, fd, 8);
                Solid(mb, st.trim, p, c - 0.075f, c + 0.075f, o.top - 0.01f, o.top + f + 0.06f, 0f, fd + 0.025f);
                return;
            }
            Solid(mb, st.trim, p, c - hw - f - 0.05f, c + hw + f + 0.05f, o.top, o.top + 0.21f, 0f, fd + 0.02f);
            switch (k.kind)
            {
                case TowerKind.Palace: Pediment(mb, st, p, c, hw + f, o.top, fd, Mathf.RoundToInt(c * 10f)); break;
                case TowerKind.Belfry:
                    Solid(mb, st.trim, p, c - hw - f - 0.12f, c + hw + f + 0.12f, o.top + 0.29f, o.top + 0.36f, 0f, fd + 0.07f);
                    Solid(mb, st.trim, p, c - hw - f - 0.12f, c - hw - f - 0.04f, o.top + 0.12f, o.top + 0.29f, 0f, fd + 0.04f);
                    Solid(mb, st.trim, p, c + hw + f + 0.04f, c + hw + f + 0.12f, o.top + 0.12f, o.top + 0.29f, 0f, fd + 0.04f);
                    break;
                case TowerKind.Keep: ArchBand(mb, st.trim, p, c, hw + 0.05f, o.top + 0.25f, hw + 0.05f, 0.11f, 0.05f, 8); break;      // the relieving arch
                default:
                    Solid(mb, st.trim, p, c - 0.09f, c + 0.09f, o.top, o.top + 0.3f, 0f, fd + 0.045f);
                    break;
            }
        }

        static void DoorFrame(MeshBuilder mb, FacadeStyle st, in WallPlane p, float c, float hw, float top)
        {
            Solid(mb, st.trim, p, c - hw - 0.18f, c - hw - 0.005f, 0f, top + 0.02f, 0f, 0.1f, false);
            Solid(mb, st.trim, p, c + hw + 0.005f, c + hw + 0.18f, 0f, top + 0.02f, 0f, 0.1f, false);
            Solid(mb, st.trim, p, c - hw - 0.23f, c + hw + 0.23f, top + 0.02f, top + 0.27f, 0f, 0.14f);
            Solid(mb, st.trim, p, c - hw - 0.34f, c + hw + 0.34f, top + 0.42f, top + 0.5f, 0f, 0.25f);
            Solid(mb, st.trim, p, c - hw - 0.22f, c - hw - 0.1f, top + 0.27f, top + 0.42f, 0f, 0.18f);
            Solid(mb, st.trim, p, c + hw + 0.1f, c + hw + 0.22f, top + 0.27f, top + 0.42f, 0f, 0.18f);
        }

        /// <summary>The way into a tower: two piers with their bases and capitals, a lintel, over it an arch with the eye of the house in its tympanum (the sanatorium: a cross and a round window), two
        /// lanterns and a step. It stands round the door of the floor, which stays as it is.</summary>
        static void TowerPortal(MeshBuilder mb, FacadeStyle st, in WallPlane p, float c, float hw, float top, TowerLook k)
        {
            float h = top + 0.05f;
            for (int side = -1; side <= 1; side += 2)
            {
                float a = side < 0 ? c - hw - 0.5f : c + hw + 0.05f, b = a + 0.45f;
                Solid(mb, st.trim, p, a, b, 0f, h, 0f, 0.3f, false);
                Solid(mb, st.plinth, p, a - 0.05f, b + 0.05f, 0f, 0.44f, 0f, 0.36f, false);
                Solid(mb, st.trim, p, a - 0.05f, b + 0.05f, h - 0.2f, h, 0f, 0.36f);
                // a lantern on each pier
                float x = c + side * (hw + 0.27f);
                Solid(mb, st.metal, p, x - 0.025f, x + 0.025f, 2.14f, 2.18f, 0.3f, 0.47f);
                Solid(mb, st.glassLit, p, x - 0.085f, x + 0.085f, 1.8f, 2.07f, 0.38f, 0.55f);
                Solid(mb, st.metal, p, x - 0.11f, x + 0.11f, 2.07f, 2.14f, 0.36f, 0.57f);
                Solid(mb, st.metal, p, x - 0.065f, x + 0.065f, 1.75f, 1.8f, 0.4f, 0.53f);
            }
            Solid(mb, st.trim, p, c - hw - 0.62f, c + hw + 0.62f, h, h + 0.3f, 0f, 0.34f);
            float spring = h + 0.3f, span = hw + 0.05f;
            if (k.kind == TowerKind.Ward)
            {
                Oculus(mb, st, p, c, spring + 0.62f, 0.34f, 0.13f, 0.12f, st.glassLit, 0.014f, true);
                if (PryingEyes.Edition.Pirate) ShipWheel(mb, st.trim, st.dark, p, c, spring + 1.46f, 0.2f, 0.06f);
                else
                {
                    Solid(mb, st.trim, p, c - 0.065f, c + 0.065f, spring + 1.15f, spring + 1.75f, 0f, 0.1f);
                    Solid(mb, st.trim, p, c - 0.22f, c - 0.065f, spring + 1.42f, spring + 1.55f, 0f, 0.1f);
                    Solid(mb, st.trim, p, c + 0.065f, c + 0.22f, spring + 1.42f, spring + 1.55f, 0f, 0.1f);
                }
            }
            else
            {
                float rise = k.kind == TowerKind.Belfry ? span * 1.35f : span;
                ArchBand(mb, st.trim, p, c, span, spring, rise, 0.4f, 0.27f, 10);
                Solid(mb, st.trim, p, c - 0.11f, c + 0.11f, spring + rise - 0.05f, spring + rise + 0.46f, 0f, 0.31f);
                Filling(mb, st.dressed.stones[0], p, c, span, spring, spring, rise, 0.045f);
                // the eye: its two lids, the ring of the iris and the dark of the pupil
                float y = spring + rise * 0.4f, wide = span * 0.62f;
                if (PryingEyes.Edition.Pirate) ShipWheel(mb, st.trim, st.dark, p, c, y, Mathf.Min(rise * 0.27f, span * 0.4f), 0.085f);
                else
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        mb.Beam(st.trim, p.P(c + side * wide, y, 0.085f), p.P(c + side * wide * 0.5f, y + 0.19f, 0.085f), 0.07f, 0.06f, p.n);
                        mb.Beam(st.trim, p.P(c + side * wide * 0.5f, y + 0.19f, 0.085f), p.P(c, y + 0.26f, 0.085f), 0.07f, 0.06f, p.n);
                        mb.Beam(st.trim, p.P(c + side * wide, y, 0.085f), p.P(c + side * wide * 0.5f, y - 0.19f, 0.085f), 0.07f, 0.06f, p.n);
                        mb.Beam(st.trim, p.P(c + side * wide * 0.5f, y - 0.19f, 0.085f), p.P(c, y - 0.26f, 0.085f), 0.07f, 0.06f, p.n);
                    }
                    Oculus(mb, st, p, c, y, 0.095f, 0.075f, 0.11f, st.dark, 0.075f, false);
                }
            }
            Solid(mb, st.plinth, p, c - hw - 0.58f, c + hw + 0.58f, 0f, 0.12f, 0f, 0.86f, false);
        }

        static void DrawPipe(MeshBuilder mb, FacadeStyle st, in WallPlane p, float x, float top, bool hopper)
        {
            mb.Beam(st.metal, p.P(x, 0f, 0.1f), p.P(x, top, 0.1f), 0.11f, 0.11f, p.n);
            for (float y = 0.9f; y < top - 0.2f; y += 1.8f) Solid(mb, st.metal, p, x - 0.09f, x + 0.09f, y, y + 0.05f, 0f, 0.08f);
            if (hopper) Solid(mb, st.metal, p, x - 0.19f, x + 0.19f, top, top + 0.27f, 0f, 0.27f);
        }

        /// <summary>The weather and the repairs: a patch where the facing fell away, a crack, a scaffold hole, an iron anchor.</summary>
        static void DrawScar(MeshBuilder mb, FacadeStyle st, in WallPlane p, TowerScar s)
        {
            var rng = new Rng(s.seed);
            switch (s.kind)
            {
                case ScarKind.Patch:
                {
                    const int n = 9;
                    var rim = new Vector3[n];
                    for (int i = 0; i < n; i++)
                    {
                        float a = (i + rng.Range(-0.3f, 0.3f)) * 2f * Mathf.PI / n, reach = rng.Range(0.62f, 1f);
                        rim[i] = p.P(s.x + Mathf.Cos(a) * s.w * 0.5f * reach, s.y + Mathf.Sin(a) * s.h * 0.5f * reach, 0.008f);
                    }
                    var mid = p.P(s.x, s.y, 0.008f);
                    for (int i = 0; i < n; i++) Tri(mb, st.patch, mid, rim[i], rim[(i + 1) % n], p.n);
                    for (int i = 0; i < 3; i++)
                    {
                        float x = s.x + rng.Range(-0.28f, 0.28f) * s.w, y = s.y + rng.Range(-0.28f, 0.28f) * s.h, half = rng.Range(0.05f, 0.11f);
                        Solid(mb, st.patch, p, x - half, x + half, y - 0.04f, y + 0.04f, 0.008f, 0.03f);
                    }
                    break;
                }
                case ScarKind.Crack:
                {
                    float x = s.x, y = s.y;
                    int n = Mathf.Max(3, Mathf.RoundToInt(s.h / 0.32f));
                    for (int i = 0; i < n; i++)
                    {
                        float ny = s.y + s.h * (i + 1) / n, nx = Mathf.Clamp(x + rng.Range(-0.14f, 0.14f), s.x - 0.18f, s.x + 0.18f);
                        float w0 = 0.018f * (1f - i / (float)n) + 0.003f, w1 = 0.018f * (1f - (i + 1f) / n) + 0.003f;
                        mb.QuadW(st.dark, p.P(x - w0, y, 0.014f), p.P(x + w0, y, 0.014f), p.P(nx + w1, ny, 0.014f), p.P(nx - w1, ny, 0.014f), p.n);
                        if (rng.Chance(0.3))
                            Tri(mb, st.dark, p.P(nx - 0.012f, ny - 0.03f, 0.014f), p.P(nx + 0.012f, ny, 0.014f), p.P(nx + (rng.Chance(0.5) ? 0.12f : -0.12f), ny + 0.11f, 0.014f), p.n);
                        x = nx; y = ny;
                    }
                    break;
                }
                case ScarKind.Putlog:
                    Panel(mb, st.dark, p, s.x - 0.085f, s.x + 0.085f, s.y - 0.1f, s.y + 0.1f, 0.019f);
                    Solid(mb, st.trim, p, s.x - 0.12f, s.x + 0.12f, s.y - 0.16f, s.y - 0.1f, 0f, 0.075f);
                    break;
                default:
                    mb.Beam(st.metal, p.P(s.x - 0.19f, s.y - 0.19f, 0.025f), p.P(s.x + 0.19f, s.y + 0.19f, 0.025f), 0.055f, 0.032f, p.n);
                    mb.Beam(st.metal, p.P(s.x - 0.19f, s.y + 0.19f, 0.025f), p.P(s.x + 0.19f, s.y - 0.19f, 0.025f), 0.055f, 0.032f, p.n);
                    break;
            }
        }

        // ------------------------------------------------------------------ seen from far
        /// <summary>The skin of a stretch for those who are far: the wall, the foot, the corners, the strings and the same windows, each a quad or two.</summary>
        static void TowerFar(MeshBuilder mb, FacadeStyle st, Stretch t, List<(float c, float hw, Opening o)> reals, List<TowerWindow> windows, int seed)
        {
            var rng = new Rng(seed);
            var p = t.p.Shifted(0f, FarInflate);
            float a = t.e0 == RunEnd.Convex ? -TH - FarInflate : 0f, b = t.len + (t.e1 == RunEnd.Convex ? TH + FarInflate : 0f);
            Panel(mb, st.wall, p, a, b, 0f, t.top, 0f);
            float from = 0f;
            if (t.ground) { from = t.k.BaseHeight; Panel(mb, st.plinth, p, a, b, 0f, from, 0.012f); }
            for (int e = 0; e < 2; e++)
            {
                bool start = e == 0;
                if ((start ? t.e0 : t.e1) != RunEnd.Convex) continue;
                float x0 = start ? a : b - 0.55f, x1 = start ? a + 0.55f : b;
                if (t.k.kind == TowerKind.Belfry) Solid(mb, st.wall, p, x0, x1, 0f, t.top, 0f, ButtressDepth(t.level, t.levels), false);
                else Panel(mb, st.trim, p, x0, x1, from, t.top, 0.024f);
            }
            if (t.level < t.levels - 1 && t.level % t.k.stringEvery == t.k.stringShift) Panel(mb, st.trim, p, a, b, t.top - 0.22f, t.top + 0.07f, 0.03f);
            foreach (var w in windows)
            {
                if (w.fill == Fill.Walled) continue;
                bool arched = w.pane == PaneKind.Arched || w.pane == PaneKind.Lancet || w.pane == PaneKind.Twin || w.pane == PaneKind.Louvre;
                float hw = w.pane == PaneKind.Cross ? 0.2f : w.hw, head = arched ? w.head - 0.2f : w.head;
                var glass = w.fill == Fill.Lit ? st.glassLit : st.glass;
                Panel(mb, glass, p, w.c - hw, w.c + hw, w.sill, head, 0.036f);
                if (arched) Tri(mb, glass, p.P(w.c - hw, head, 0.036f), p.P(w.c + hw, head, 0.036f), p.P(w.c, w.head + 0.05f, 0.036f), p.n);
                Panel(mb, st.trim, p, w.c - hw - 0.12f, w.c + hw + 0.12f, w.sill - 0.18f, w.sill, 0.036f);
            }
            foreach (var (c, hw, o) in reals)
            {
                float head = Mathf.Min(o.top, t.top);
                Panel(mb, rng.Chance(0.16) ? st.glassLit : st.glass, p, c - hw, c + hw, o.sill, head, 0.036f);
                if (o.sill < 0.01f && t.ground)
                {
                    Panel(mb, st.trim, p, c - hw - 0.55f, c - hw, 0f, head, 0.036f);
                    Panel(mb, st.trim, p, c + hw, c + hw + 0.55f, 0f, head, 0.036f);
                    Panel(mb, st.trim, p, c - hw - 0.62f, c + hw + 0.62f, head, head + 0.35f, 0.036f);
                    Tri(mb, st.trim, p.P(c - hw - 0.5f, head + 0.35f, 0.036f), p.P(c + hw + 0.5f, head + 0.35f, 0.036f), p.P(c, head + 2.1f, 0.036f), p.n);
                }
                else Panel(mb, st.trim, p, c - hw - 0.14f, c + hw + 0.14f, head, head + 0.2f, 0.036f);
            }
        }

        // ------------------------------------------------------------------ the crown
        /// <summary>Whether a turret stands on the corner of the room where this stretch starts (or ends), and how wide it is.</summary>
        static bool TurretOnCorner(Plan plan, Room r, Side s, Seg seg, bool atStart, out float side)
        {
            side = 0f;
            bool ax = Plan.AlongX(s);
            int along = atStart ? seg.a0 : seg.a1, line = Plan.Line(r, s);
            int cx = ax ? along : line, cz = ax ? line : along;
            int i = cx == r.x0 ? 0 : cx == r.x1 ? 1 : -1, j = cz == r.z0 ? 0 : cz == r.z1 ? 1 : -1;
            if (i < 0 || j < 0 || !TurretAt(plan, r, i, j, 0f, out var q)) return false;
            side = q.side;
            return true;
        }

        /// <summary>The crown of a tower on a stretch of its top floor. The parapet and the merlons stand where they did (the roof's colliders): a keep carries its parapet out on corbels and notches its
        /// merlons, a belfry has corbels, a cornice, pointed merlons and pinnacles, a palace modillions and balls or urns, a sanatorium stepped brick, brick piers and an iron railing.</summary>
        static void TowerCrown(MeshBuilder mb, FacadeStyle st, Plan plan, Room r, Side s, Seg seg, Stretch t, bool detail)
        {
            var k = t.k;
            var p = t.p;
            float top = t.top, len = t.len;
            float proj = k.kind == TowerKind.Keep ? 0.34f : 0.10f, drop = k.kind == TowerKind.Keep ? 0.15f : 0.06f;
            bool c0 = t.e0 == RunEnd.Convex, c1 = t.e1 == RunEnd.Convex;
            float a = c0 ? -TH - proj : t.e0 == RunEnd.Concave ? TH - 0.02f : -0.02f, b = c1 ? len + TH + proj : t.e1 == RunEnd.Concave ? len - TH + 0.02f : len + 0.02f;
            Solid(mb, st.parapet, p, a, b, top - drop, top + 1.09f, InnerFlush, proj);
            bool turret0 = TurretOnCorner(plan, r, s, seg, true, out float side0), turret1 = TurretOnCorner(plan, r, s, seg, false, out float side1);
            if (detail)
            {
                Solid(mb, st.trim, p, c0 ? a - 0.04f : a, c1 ? b + 0.04f : b, top + 1.09f, top + 1.18f, -0.34f, proj + 0.04f);
                switch (k.kind)
                {
                    case TowerKind.Keep:
                    {
                        float from = t.x0 + (c0 ? 0.17f : 0.05f), to = t.x1 - (c1 ? 0.17f : 0.05f);
                        int n = Mathf.Max(1, Mathf.RoundToInt((to - from) / 0.9f));
                        for (int i = 0; i <= n; i++)
                        {
                            float c = Mathf.Lerp(from, to, i / (float)n);
                            Solid(mb, st.trim, p, c - 0.12f, c + 0.12f, top - 0.84f, top - 0.50f, 0f, 0.16f);
                            Solid(mb, st.trim, p, c - 0.14f, c + 0.14f, top - 0.50f, top - 0.15f, 0f, 0.31f);
                        }
                        Mould(mb, st.trim, p, t.x0, t.x1, top - 0.97f, StringProfile, c0, c1);
                        break;
                    }
                    case TowerKind.Belfry:
                        Corbels(mb, st.trim, p, t.x0 + 0.04f, t.x1 - 0.04f, top - 0.30f);
                        Mould(mb, st.trim, p, t.x0, t.x1, top - 0.02f, CorniceProfile, c0, c1);
                        break;
                    case TowerKind.Palace:
                        for (float x = t.x0 + 0.22f; x < t.x1 - 0.15f; x += 0.42f) Solid(mb, st.trim, p, x - 0.065f, x + 0.065f, top - 0.37f, top - 0.22f, 0f, 0.19f);
                        Mould(mb, st.trim, p, t.x0, t.x1, top - 0.02f, CorniceProfile, c0, c1);
                        break;
                    default:
                        for (int step = 0; step < 3; step++)
                        {
                            float d = 0.055f * (step + 1);
                            Solid(mb, st.wall, p, c0 ? t.x0 - d : t.x0, c1 ? t.x1 + d : t.x1, top - 0.34f + step * 0.11f, top - 0.23f + step * 0.11f, 0f, d);
                        }
                        for (float x = t.x0 + 0.15f; x < t.x1 - 0.1f; x += 0.3f) Solid(mb, st.wall, p, x - 0.055f, x + 0.055f, top - 0.45f, top - 0.34f, 0f, 0.06f);
                        break;
                }
            }

            int merlons = Mathf.Max(1, Mathf.FloorToInt(len / 1.15f));
            float pitch = len / merlons, half = pitch * 0.28f, middle = (InnerFlush + proj) * 0.5f;
            bool Hidden(int i) => i < 0 || i >= merlons || (turret0 && pitch * (i + 0.5f) - half < side0 - 0.36f) || (turret1 && pitch * (i + 0.5f) + half > len - side1 + 0.36f);
            for (int i = 0; i < merlons; i++)
            {
                if (Hidden(i)) continue;
                float c = pitch * (i + 0.5f), x0 = c - half, x1 = c + half;
                if (!detail)
                {
                    Solid(mb, st.parapet, p, x0, x1, top + 1.09f, top + (k.kind == TowerKind.Belfry ? 1.8f : 1.66f), InnerFlush, proj, false);
                    continue;
                }
                switch (k.kind)
                {
                    case TowerKind.Keep:
                        if (k.ornate)
                        {
                            Solid(mb, st.parapet, p, x0, x1, top + 1.18f, top + 1.46f, InnerFlush, proj);
                            Horn(mb, st.parapet, p, x0, c - 0.03f, top + 1.46f, top + 1.84f, InnerFlush, proj);
                            Horn(mb, st.parapet, p, x1, c + 0.03f, top + 1.46f, top + 1.84f, InnerFlush, proj);
                        }
                        else
                        {
                            Solid(mb, st.parapet, p, x0, x1, top + 1.18f, top + 1.64f, InnerFlush, proj);
                            Solid(mb, st.trim, p, x0 - 0.03f, x1 + 0.03f, top + 1.64f, top + 1.72f, InnerFlush - 0.025f, proj + 0.035f);
                            if (i % 3 == 1) Panel(mb, st.dark, p, c - 0.045f, c + 0.045f, top + 1.27f, top + 1.56f, proj + 0.007f);
                        }
                        break;
                    case TowerKind.Belfry:
                        Solid(mb, st.parapet, p, x0, x1, top + 1.18f, top + 1.50f, InnerFlush, proj);
                        Gable(mb, st.trim, p, x0 - 0.035f, x1 + 0.035f, top + 1.50f, top + 1.93f, InnerFlush - 0.02f, proj + 0.025f);
                        break;
                    case TowerKind.Palace:
                        Solid(mb, st.parapet, p, x0 + 0.07f, x1 - 0.07f, top + 1.18f, top + 1.54f, InnerFlush, proj);
                        Solid(mb, st.trim, p, x0 + 0.02f, x1 - 0.02f, top + 1.54f, top + 1.62f, InnerFlush - 0.025f, proj + 0.035f);
                        if (k.ornate && (i & 1) == 0)
                            Lathe(mb, st.trim, p.P(c, top + 1.62f, middle), new[] { new Vector2(0f, 0.11f), new Vector2(0.05f, 0.05f), new Vector2(0.13f, 0.13f), new Vector2(0.22f, 0.15f), new Vector2(0.28f, 0.08f), new Vector2(0.33f, 0.11f), new Vector2(0.36f, 0f) }, 8);
                        else { Solid(mb, st.trim, p, c - 0.045f, c + 0.045f, top + 1.62f, top + 1.69f, middle - 0.045f, middle + 0.045f); Ball(mb, st.trim, p.P(c, top + 1.81f, middle), 0.13f); }
                        if (!Hidden(i + 1)) Solid(mb, st.trim, p, x1 - 0.07f, x0 + pitch + 0.07f, top + 1.38f, top + 1.45f, -0.14f, -0.05f);
                        break;
                    default:
                        Solid(mb, st.wall, p, x0 + 0.1f, x1 - 0.1f, top + 1.18f, top + 1.64f, InnerFlush, proj);
                        Solid(mb, st.trim, p, x0 + 0.05f, x1 - 0.05f, top + 1.64f, top + 1.73f, InnerFlush - 0.025f, proj + 0.035f);
                        if (!Hidden(i + 1))
                        {
                            float from = x1 - 0.1f, to = x0 + pitch + 0.1f;
                            Solid(mb, st.metal, p, from, to, top + 1.47f, top + 1.51f, -0.11f, -0.07f);
                            Solid(mb, st.metal, p, from, to, top + 1.26f, top + 1.29f, -0.11f, -0.07f);
                            for (int bar = 1; bar <= 3; bar++)
                            {
                                float x = Mathf.Lerp(from, to, bar / 4f);
                                Solid(mb, st.metal, p, x - 0.016f, x + 0.016f, top + 1.18f, top + 1.56f, -0.105f, -0.073f);
                            }
                        }
                        break;
                }
            }

            // the corners that have no turret: a bell tower has a pinnacle on each, the others a heavier merlon
            for (int e = 0; e < 2; e++)
            {
                bool start = e == 0;
                if (!t.primary || (start ? !c0 || turret0 : !c1 || turret1)) continue;
                float corner = start ? -TH : len + TH, inward = start ? 1f : -1f;
                if (k.kind == TowerKind.Belfry)
                {
                    var foot = p.P(corner + inward * 0.1f, top + 1.18f, -0.1f);
                    if (detail) Pinnacle(mb, st.dressed, foot, 0.4f, 0.95f, 1.0f);
                    else { mb.Box(st.parapet, foot + Vector3.up * 0.5f, new Vector3(0.4f, 1f, 0.4f), 0f, false, false); Pyramid(mb, st.roofPitch, foot + Vector3.up, 0.24f, 1.0f); }
                    continue;
                }
                float x0 = start ? corner - proj - 0.02f : corner - 0.36f, x1 = start ? corner + 0.36f : corner + proj + 0.02f;
                Solid(mb, st.parapet, p, x0, x1, top + 1.18f, top + 1.74f, -0.36f, proj + 0.02f);
                if (detail) Solid(mb, st.trim, p, x0 - 0.035f, x1 + 0.035f, top + 1.74f, top + 1.83f, -0.395f, proj + 0.055f);
            }
        }

        // ------------------------------------------------------------------ the turrets
        static void TowerTurrets(Plan plan, Room r, float roofY, FacadeStyle st, MeshBuilder mb, bool detail)
        {
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                    if (TurretAt(plan, r, i, j, 0f, out var q)) TowerTurret(mb, st, r, q, roofY, detail);
        }

        /// <summary>A turret on a corner of a tower roof, on the footprint of its collider: a crenellated or spired turret on a keep, a slate spire with pinnacles on a belfry, an eight sided drum with a
        /// copper dome on a palace, a hipped roof and a chimney on a sanatorium. In a ruin some are broken stumps (never the one at the south-west).</summary>
        static void TowerTurret(MeshBuilder mb, FacadeStyle st, Room r, Turret q, float roofY, bool detail)
        {
            var k = FacadeTower;
            float side = q.side, hb = q.hb;
            var foot = new Vector3(q.px, roofY, q.pz);
            Vector3 Up(float y) => foot + Vector3.up * y;
            bool broken = k.ruined && !(q.sx < 0 && q.sz < 0) && Ashlar.Hash(r.seed, q.cx, q.cz) < 0.45f;
            mb.Box(st.wall, Up(hb * 0.5f), new Vector3(side, hb, side), 0f, broken, true);
            if (broken) { BrokenTurret(mb, st, q, foot, detail); return; }
            // a window on each of the two faces that look out
            for (int face = 0; face < 2; face++)
            {
                var n = face == 0 ? new Vector3(q.sx, 0f, 0f) : new Vector3(0f, 0f, q.sz);
                var p = new WallPlane(foot + n * (side * 0.5f), Vector3.Cross(Vector3.up, n), n);
                bool lit = !k.ruined && q.rng.Chance(0.3);
                var w = new TowerWindow { c = 0f, fill = lit ? Fill.Lit : Fill.Glass, variant = face * 41 + q.cx };
                switch (k.kind)
                {
                    case TowerKind.Keep: w.pane = PaneKind.Slit; w.sill = 1.5f; w.head = Mathf.Min(3.0f, hb - 0.45f); break;
                    case TowerKind.Belfry: w.pane = PaneKind.Lancet; w.sill = 1.1f; w.head = Mathf.Min(3.2f, hb - 0.4f); break;
                    case TowerKind.Palace: w.pane = PaneKind.Arched; w.sill = 1.2f; w.head = Mathf.Min(2.9f, hb - 0.45f); break;
                    default: w.pane = PaneKind.Square; w.sill = 1.4f; w.head = Mathf.Min(2.6f, hb - 0.4f); break;
                }
                w.hw = k.kind == TowerKind.Belfry ? 0.3f : k.kind == TowerKind.Palace ? 0.38f : TowerDress.HalfWidth(w.pane);
                if (detail) DrawWindow(mb, st, p, w, k, 100);
                else Panel(mb, lit ? st.glassLit : st.glass, p, -w.hw, w.hw, w.sill, w.head, 0.036f);
            }
            switch (k.kind)
            {
                case TowerKind.Keep:
                {
                    mb.Box(st.wall, Up(hb + 0.9f), new Vector3(side, 1.8f, side), 0f, true, false);
                    mb.Box(st.trim, Up(hb + 0.05f), new Vector3(side + 0.14f, 0.11f, side + 0.14f));
                    if (detail)
                        for (int f = 0; f < 4; f++)
                        {
                            var n = Quaternion.Euler(0f, f * 90f, 0f) * Vector3.forward;
                            var p = new WallPlane(foot + n * (side * 0.5f), Vector3.Cross(Vector3.up, n), n);
                            for (int c = -1; c <= 1; c++) Solid(mb, st.trim, p, c * side * 0.36f - 0.11f, c * side * 0.36f + 0.11f, hb + 1.36f, hb + 1.63f, 0f, 0.15f);
                        }
                    mb.Box(st.trim, Up(hb + 1.71f), new Vector3(side + 0.36f, 0.16f, side + 0.36f));
                    if (k.ornate)
                    {
                        SlateSpire(mb, st, Up(hb + 1.79f), side * 0.58f, q.hr * 0.95f, detail);
                        SpireFloor(mb, st.roofPitch, Up(hb + 1.79f), side * 0.58f);
                        break;
                    }
                    float edge = side * 0.5f + 0.03f;
                    for (int x = -1; x <= 1; x++)
                        for (int z = -1; z <= 1; z++)
                        {
                            if ((x == 0 && z == 0) || (!detail && (x == 0 || z == 0))) continue;
                            var size = new Vector3(x == 0 ? 0.6f : 0.42f, 0.56f, z == 0 ? 0.6f : 0.42f);
                            if (x != 0 && z != 0) size = new Vector3(0.52f, 0.56f, 0.52f);
                            mb.Box(st.wall, Up(hb + 2.07f) + new Vector3(x * (edge - 0.1f), 0f, z * (edge - 0.1f)), size);
                        }
                    break;
                }
                case TowerKind.Belfry:
                {
                    mb.Box(st.trim, Up(hb + 0.12f), new Vector3(side + 0.4f, 0.26f, side + 0.4f));
                    SlateSpire(mb, st, Up(hb + 0.25f), side * 0.52f, q.hr + 1.4f, detail);
                    SpireFloor(mb, st.roofPitch, Up(hb + 0.25f), side * 0.52f);
                    float edge = side * 0.5f - 0.04f;
                    for (int c = 0; c < 4; c++)
                    {
                        var at = Up(hb + 0.25f) + new Vector3(c < 2 ? -edge : edge, 0f, (c & 1) == 0 ? -edge : edge);
                        if (detail) Pinnacle(mb, st.dressed, at, 0.36f, 0.8f, 0.95f);
                        else { mb.Box(st.parapet, at + Vector3.up * 0.45f, new Vector3(0.36f, 0.9f, 0.36f), 0f, false, false); Pyramid(mb, st.roofPitch, at + Vector3.up * 0.9f, 0.22f, 0.9f); }
                    }
                    if (!detail) break;
                    for (int f = 0; f < 4; f++)
                    {
                        var n = Quaternion.Euler(0f, f * 90f, 0f) * Vector3.forward;
                        var p = new WallPlane(foot + n * (side * 0.5f + 0.12f), Vector3.Cross(Vector3.up, n), n);
                        Gable(mb, st.trim, p, -0.62f, 0.62f, hb + 0.25f, hb + 1.45f, -0.42f, 0f);
                        Oculus(mb, st, p.Shifted(0f, 0.001f), 0f, hb + 0.68f, 0.15f, 0.07f, 0.05f, st.dark, 0.012f, false);
                    }
                    break;
                }
                case TowerKind.Palace:
                {
                    mb.Box(st.trim, Up(hb + 0.11f), new Vector3(side + 0.3f, 0.22f, side + 0.3f));
                    float radius = side * 0.46f;
                    for (int f = 0; f < 8; f++)
                    {
                        float a0 = (f + 0.5f) * Mathf.PI / 4f, a1 = (f + 1.5f) * Mathf.PI / 4f;
                        Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius, d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                        mb.QuadW(st.wall, Up(hb + 0.22f) + d0, Up(hb + 0.22f) + d1, Up(hb + 1.24f) + d1, Up(hb + 1.24f) + d0, d0 + d1);
                        if (!detail || (f & 1) == 0) continue;
                        var n = (d0 + d1).normalized;
                        var p = new WallPlane(foot + n * (radius * Mathf.Cos(Mathf.PI / 8f)), Vector3.Cross(Vector3.up, n), n);
                        Filling(mb, st.dark, p, 0f, 0.2f, hb + 0.4f, hb + 0.82f, 0.2f, 0.007f);
                        ArchBand(mb, st.trim, p, 0f, 0.2f, hb + 0.82f, 0.2f, 0.08f, 0.045f, 4);
                    }
                    int faces = detail ? 14 : 8;
                    Lathe(mb, st.trim, Up(hb + 1.24f), new[] { new Vector2(0f, radius * 0.9f), new Vector2(0f, radius + 0.15f), new Vector2(0.14f, radius + 0.15f), new Vector2(0.14f, radius * 0.97f) }, faces);
                    int rings = detail ? 7 : 4;
                    var dome = new Vector2[rings];
                    for (int i = 0; i < rings; i++) { float a = i * 0.5f * Mathf.PI / (rings - 1); dome[i] = new Vector2(Mathf.Sin(a) * radius * 1.12f, Mathf.Cos(a) * radius * 0.98f); }
                    Lathe(mb, st.dome, Up(hb + 1.38f), dome, faces);
                    float apex = hb + 1.38f + radius * 1.12f;
                    mb.Box(st.trim, Up(apex + 0.17f), new Vector3(0.32f, 0.42f, 0.32f));
                    Pyramid(mb, st.dome, Up(apex + 0.38f), 0.22f, 0.34f);
                    if (detail) { mb.Box(st.metal, Up(apex + 0.95f), new Vector3(0.05f, 0.6f, 0.05f)); Ball(mb, st.metal, Up(apex + 1.28f), 0.09f); }
                    break;
                }
                default:
                {
                    mb.Box(st.trim, Up(hb + 0.1f), new Vector3(side + 0.34f, 0.2f, side + 0.34f));
                    float half = (side + 0.34f) * 0.5f + 0.03f, height = q.hr * 0.82f;
                    Pyramid(mb, st.roofPitch, Up(hb + 0.2f), half, height);
                    mb.QuadW(st.roofPitch, Up(hb + 0.2f) + new Vector3(-half, 0f, -half), Up(hb + 0.2f) + new Vector3(half, 0f, -half), Up(hb + 0.2f) + new Vector3(half, 0f, half), Up(hb + 0.2f) + new Vector3(-half, 0f, half), Vector3.down);
                    var chimney = Up(hb + 0.2f) + new Vector3(-q.sx * side * 0.24f, 0f, -q.sz * side * 0.24f);
                    mb.Box(st.wall, chimney + Vector3.up * (height * 0.5f + 0.4f), new Vector3(0.46f, height + 0.8f, 0.46f), 0f, true, false);
                    mb.Box(st.trim, chimney + Vector3.up * (height + 0.84f), new Vector3(0.6f, 0.1f, 0.6f));
                    if (!detail) break;
                    mb.Box(st.metal, chimney + new Vector3(-0.1f, height + 1.07f, 0f), new Vector3(0.13f, 0.36f, 0.13f));
                    mb.Box(st.metal, chimney + new Vector3(0.12f, height + 1.02f, 0f), new Vector3(0.12f, 0.27f, 0.12f));
                    mb.Box(st.metal, Up(hb + 0.2f + height + 0.4f), new Vector3(0.06f, 0.85f, 0.06f));
                    break;
                }
            }
        }

        /// <summary>The underside of an eight sided spire where its flare overhangs.</summary>
        static void SpireFloor(MeshBuilder mb, Material m, Vector3 foot, float radius)
        {
            Vector3 At(int k) { float a = (k + 0.5f) * Mathf.PI / 4f; return foot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius * 1.15f); }
            for (int k = 0; k < 8; k++) Tri(mb, m, foot, At(k), At(k + 1), Vector3.down);
        }

        /// <summary>The stump of a fallen turret: four thick walls ending in teeth over its footprint, and a couple of burnt beams.</summary>
        static void BrokenTurret(MeshBuilder mb, FacadeStyle st, Turret q, Vector3 foot, bool detail)
        {
            float side = q.side, h = q.hb;
            const float thick = 0.26f;
            if (!detail) { mb.Box(st.wall, foot + Vector3.up * (h + 0.35f), new Vector3(side, 0.7f, side), 0f, true, false); return; }
            float Tooth(Vector3 at) => h + 0.12f + 1.35f * Ashlar.Hash(Mathf.RoundToInt(at.x * 7f), Mathf.RoundToInt(at.z * 7f), q.cx + q.cz);
            for (int f = 0; f < 4; f++)
            {
                var n = Quaternion.Euler(0f, f * 90f, 0f) * Vector3.forward;
                var u = Vector3.Cross(Vector3.up, n);
                var p = new WallPlane(foot + n * (side * 0.5f) - u * (side * 0.5f), u, n);
                const int teeth = 5;
                for (int i = 0; i < teeth; i++)
                {
                    float x0 = side * i / teeth, x1 = side * (i + 1) / teeth, y0 = Tooth(p.P(x0, 0f)), y1 = Tooth(p.P(x1, 0f));
                    mb.QuadW(st.wall, p.P(x0, h), p.P(x1, h), p.P(x1, y1), p.P(x0, y0), n);
                    mb.QuadW(st.wall, p.P(x0, h, -thick), p.P(x1, h, -thick), p.P(x1, y1, -thick), p.P(x0, y0, -thick), -n);
                    mb.QuadW(st.rubble, p.P(x0, y0), p.P(x1, y1), p.P(x1, y1, -thick), p.P(x0, y0, -thick), Vector3.up);
                }
            }
            mb.Beam(st.plank, foot + new Vector3(-side * 0.3f, h, -side * 0.2f), foot + new Vector3(side * 0.25f, h + 1.5f, side * 0.12f), 0.16f, 0.16f, Vector3.right);
            mb.Beam(st.plank, foot + new Vector3(side * 0.2f, h, -side * 0.3f), foot + new Vector3(-side * 0.1f, h + 0.9f, side * 0.35f), 0.14f, 0.14f, Vector3.right);
        }

        // ------------------------------------------------------------------ the balcony
        /// <summary>What is seen of the balcony outside a floor of a tower, in the stone of that tower: a landing with its nosing on stepped corbels and a stone balustrade. DesertTowerTraversal
        /// builds the colliders and every piece here stays inside them. 'at' stands on the outer face of the wall: x out of it, z along it.</summary>
        internal static void TowerBalconyDress(Godot.Node3D at, FacadeStyle st)
        {
            var mb = new MeshBuilder();
            mb.Box(st.trim, new Vector3(0.85f, -0.035f, 0f), new Vector3(1.78f, 0.07f, 2.42f));                         // the paving and its nosing
            mb.Box(st.wall, new Vector3(0.83f, -0.165f, 0f), new Vector3(1.70f, 0.19f, 2.34f), 0f, false, true);       // the slab under it
            foreach (float z in new[] { -0.78f, 0.78f })
            {
                mb.Box(st.trim, new Vector3(0.35f, -0.33f, z), new Vector3(0.80f, 0.14f, 0.27f), 0f, false, true);     // the corbel, in three steps
                mb.Box(st.trim, new Vector3(0.225f, -0.46f, z), new Vector3(0.55f, 0.12f, 0.25f), 0f, false, true);
                mb.Box(st.trim, new Vector3(0.11f, -0.57f, z), new Vector3(0.32f, 0.10f, 0.23f), 0f, false, true);
            }
            mb.Box(st.trim, new Vector3(1.65f, 0.07f, 0f), new Vector3(0.20f, 0.14f, 2.38f), 0f, true, false);          // the foot of the balustrade
            foreach (float z in new[] { -1.09f, 0f, 1.09f })
                mb.Box(st.wall, new Vector3(1.65f, 0.515f, z), new Vector3(0.20f, 0.75f, z == 0f ? 0.18f : 0.20f), 0f, false, false);
            foreach (float side in new[] { -1f, 1f })
                for (int i = 0; i < 3; i++)
                {
                    float z = side * (0.31f + 0.23f * i);
                    mb.Box(st.trim, new Vector3(1.65f, 0.18f, z), new Vector3(0.13f, 0.08f, 0.13f), 0f, true, false);      // a baluster: foot, belly, neck, cap
                    mb.Box(st.trim, new Vector3(1.65f, 0.36f, z), new Vector3(0.12f, 0.28f, 0.12f), 0f, true, false);
                    mb.Box(st.trim, new Vector3(1.65f, 0.655f, z), new Vector3(0.075f, 0.31f, 0.075f), 0f, false, false);
                    mb.Box(st.trim, new Vector3(1.65f, 0.85f, z), new Vector3(0.13f, 0.08f, 0.13f), 0f, false, true);
                }
            mb.Box(st.trim, new Vector3(1.65f, 0.94f, 0f), new Vector3(0.27f, 0.10f, 2.48f));                           // the coping
            mb.Flush(at, "Balcony stone");
        }
    }
}
