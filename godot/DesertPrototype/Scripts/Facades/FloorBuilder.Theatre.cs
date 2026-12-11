// Translated for the Godot port from the Unity edition's Scripts/Proc/FloorBuilder.Theatre.cs:
// the same drawing, with the few Unity maths types it uses replaced by UnityMath.cs.
using System.Collections.Generic;
using PryingEyes.Proc;
using Material = Godot.Material;
using Ashlar = PryingEyes.Deserto.Ashlar;
using TheatreDress = PryingEyes.Deserto.TheatreDress;
using TheatreFront = PryingEyes.Deserto.TheatreFront;
using TheatreRoofKind = PryingEyes.Deserto.TheatreRoofKind;

namespace DesertPrototype.Facades
{
    /// <summary>The theatres of the desert seen from outside. A theatre was a flat grey box with a door and two windows: nothing said what it was. Here the front of the house, and every side of the foyer or
    /// of the hall with a door onto the sand, has a foot of rusticated stone, columns on pedestals under an entablature that breaks forward over them, a pediment with the eye of the house, the word TEATRO in
    /// gilt on red cloth, lanterns, a row of bulbs, playbills and round windows; the tall walls of the hall and of the stage house have giant pilasters, arched windows and a cornice with dentils; the hall has
    /// a hipped tiled roof with a copper cupola, the stage house a gable, the boxes and the bar roofs that lean on the taller rooms. Rules/Desert/TheatreDress.cs decides where everything goes
    /// (tools/desertlab checks it). Only what is seen, but for the pitched roofs, which have colliders of their own: the walls, their climbing grooves, the openings and the parapets stay as they were.</summary>
    public static partial class FloorBuilder
    {
        static bool Theatrical(Plan plan) => !LegacyWalls && TheatreDress.Is(plan);
        static bool TheatreWall(Plan plan, Room r) => Theatrical(plan) && !r.church && (r.kind == RoomKind.Foyer || r.kind == RoomKind.Platea || r.kind == RoomKind.Palcoscenico);

        const float TheatreString = 2.8f;           // the string under the windows of the tall walls

        // profiles of mouldings (d out of the wall, h above their foot) and of turned pieces (height, radius)
        static readonly Vector2[] EntablatureProfile =
        {
            new Vector2(0f, 0f), new Vector2(0.12f, 0f), new Vector2(0.12f, 0.2f), new Vector2(0.15f, 0.23f), new Vector2(0.095f, 0.24f), new Vector2(0.095f, 0.8f),
            new Vector2(0.14f, 0.82f), new Vector2(0.16f, 0.91f), new Vector2(0.25f, 0.93f), new Vector2(0.25f, 1.0f), new Vector2(0f, 1.0f),
        };
        static readonly Vector2[] TheatrePlinth = { new Vector2(0f, 0f), new Vector2(0.1f, 0f), new Vector2(0.1f, 0.26f), new Vector2(0.045f, 0.39f), new Vector2(0.045f, 0.44f), new Vector2(0f, 0.47f) };
        static readonly Vector2[] UrnProfile =
        {
            new Vector2(0f, 0.12f), new Vector2(0.05f, 0.12f), new Vector2(0.07f, 0.065f), new Vector2(0.13f, 0.06f), new Vector2(0.2f, 0.15f), new Vector2(0.33f, 0.18f),
            new Vector2(0.4f, 0.13f), new Vector2(0.43f, 0.07f), new Vector2(0.5f, 0.085f), new Vector2(0.55f, 0.035f), new Vector2(0.62f, 0f),
        };
        static readonly Vector2[] BalusterProfile =
        {
            new Vector2(0f, 0.07f), new Vector2(0.035f, 0.07f), new Vector2(0.06f, 0.045f), new Vector2(0.17f, 0.082f), new Vector2(0.31f, 0.052f), new Vector2(0.42f, 0.038f),
            new Vector2(0.47f, 0.058f), new Vector2(0.53f, 0.058f),
        };

        static readonly List<float> bayPilasters = new List<float>(), bayWindows = new List<float>(), standing = new List<float>();

        /// <summary>How far from its middle a composition reaches along the wall (m).</summary>
        static float Reach(TheatreFront f)
        {
            float reach = Mathf.Max(f.pediment, f.hw + 0.5f);
            foreach (var x in f.columns) reach = Mathf.Max(reach, Mathf.Abs(x - f.c) + TheatreDress.ColumnHalf + 0.1f);
            return reach;
        }

        static float PedimentRise(float half) => Mathf.Clamp(0.52f * half, 0.9f, 1.7f);

        /// <summary>Whether the window at 'x' of a theatre wall is lit at night: the same for the facade and for the skin seen from far.</summary>
        static bool Glows(Room r, Side s, float x, double chance) => new Rng(unchecked(r.seed * 31 + r.id * 7919 + (int)s * 131 + Mathf.RoundToInt(x * 10f))).Chance(chance);

        static void TheatreRun(Plan plan, Room r, Side s, Seg seg, in Run w, FacadeStyle st, bool roofed, bool crumble, bool farSkin, bool detail, MeshBuilder dress, MeshBuilder skin)
        {
            var t = StretchOf(plan, r, s, seg, w);
            float len = t.len, topY = t.top;
            bool flat = !crumble && w.breaks == null && Mathf.Abs(w.top(0f) - w.top(len)) < 0.01f;
            var reals = new List<(float c, float hw, Opening o)>();
            var doors = new List<Vector2>();
            foreach (var o in plan.OpeningsOn(r, s))
            {
                if (o.b >= 0 || o.oneSided) continue;
                float c = M(o.center) - w.sa, hw = o.width * 0.05f;
                if (c - hw < -0.001f || c + hw > len + 0.001f) continue;
                reals.Add((c, hw, o));
                if (o.sill < 0.01f) doors.Add(new Vector2(c - hw, c + hw));
            }
            var comp = TheatreDress.Composition(plan, r, s, seg);
            bool foyer = r.kind == RoomKind.Foyer;
            bool house = comp != null && foyer && TheatreDress.Front(plan, out var front, out var side) && front == r && side == s && TheatreDress.FrontStretch(plan, front, side).a0 == seg.a0;
            var rng = new Rng(unchecked(r.seed * 131 + (int)s * 977 + seg.a0 * 3 + 29));

            if (!detail)
            {
                if (farSkin && skin != null) TheatreFar(skin, st, r, s, w, t, comp, reals, crumble);
                if (flat && roofed) FlatEdge(dress, st, w, topY, false, false);
                return;
            }

            TheatreFoot(dress, st, t, reals, comp);
            if (FacadeDrift) Drift(dress, w, len, doors);
            TheatreCorners(dress, st, t, w, TheatreDress.Rustic, foyer ? TheatreDress.ColumnTop : topY - 0.76f, crumble);

            int n = 0;
            foreach (var q in reals)
            {
                if (comp != null && comp.opening && Mathf.Abs(q.c - comp.c) < 0.01f) continue;
                if (q.o.sill < 0.01f) TheatreDoor(dress, st, w, t.p, q.c, q.hw, q.o, crumble);
                else TheatreWindow(dress, st, t.p, q.c, q.hw, q.o, n++);
            }

            if (foyer)
            {
                // the entablature runs round the whole foyer; round windows over the windows of its plain sides
                if (!crumble && topY >= TheatreDress.EntablatureTop + 0.1f) TheatreEntablature(dress, st, t, t.x0, t.x1, t.e0 == RunEnd.Convex, t.e1 == RunEnd.Convex, comp);
                if (comp == null)
                    foreach (var q in reals)
                        if (q.o.sill >= 0.01f && q.o.top + 0.55f <= TheatreDress.OculusY - TheatreDress.OculusRadius && (!crumble || MinTop(w, q.c - 0.5f, q.c + 0.5f) > 4.2f))
                            Oculus(dress, st, t.p, q.c, TheatreDress.OculusY, TheatreDress.OculusRadius, 0.11f, 0.1f, Glows(r, s, q.c, 0.35) ? st.glassLit : st.glass, 0.014f, true);
            }
            else
            {
                // a string under the windows of the tall walls, their giant order and the cornice with its dentils
                var cuts = new List<Vector2>();
                foreach (var q in reals) if (q.o.top + 0.4f > TheatreString) cuts.Add(new Vector2(q.c - q.hw - 0.25f, q.c + q.hw + 0.25f));
                if (comp != null) cuts.Add(new Vector2(comp.c - Reach(comp), comp.c + Reach(comp)));
                MouldRound(dress, st.trim, t, TheatreString, StringProfile, cuts);
                if (flat)
                {
                    float y = topY - 0.46f;
                    Mould(dress, st.trim, t.p, t.x0, t.x1, y, CorniceProfile, t.e0 == RunEnd.Convex, t.e1 == RunEnd.Convex);
                    Dentils(dress, st.trim, t.p, t.x0 + 0.12f, t.x1 - 0.12f, y - 0.38f, y - 0.3f, 0f, 0.09f, null, 0f);
                }
                TheatreBays(dress, st, r, s, w, t, comp, reals, crumble);
            }

            if (comp != null) TheatrePortico(dress, st, r, s, w, t, comp, crumble, reals, rng);

            if (flat && roofed)
            {
                if (house) TheatreBalustrade(dress, st, t, topY, comp);
                else FlatEdge(dress, st, w, topY, false, true);
            }
            else if (flat) Blk(dress, st.trim, w, -0.12f, len + 0.12f, topY - 0.04f, topY + 0.07f, InnerFlush, 0.09f);
            else if (!crumble && w.breaks != null && w.breaks.Length < 6)
            {
                var xs = new List<float> { 0f }; xs.AddRange(w.breaks); xs.Add(len);
                for (int i = 0; i + 1 < xs.Count; i++)
                    dress.Beam(st.trim, w.P(xs[i], w.top(xs[i]) + 0.03f, 0.05f), w.P(xs[i + 1], w.top(xs[i + 1]) + 0.03f, 0.05f), 0.14f, 0.2f, w.n);
            }
            if (crumble)
            {
                int stones = Mathf.Clamp(Mathf.RoundToInt(len / 1.1f), 1, 14);
                for (int i = 0; i < stones; i++)
                {
                    float c = rng.Range(0.2f, Mathf.Max(0.3f, len - 0.2f)), sz = rng.Range(0.25f, 0.85f), d = rng.Range(0.6f, 1.9f);
                    Blk(dress, rng.Chance(0.5) ? st.dressed.stones[0] : st.rubble, w, c - sz * 0.5f, c + sz * 0.5f, -0.05f, sz * rng.Range(0.5f, 1.0f), d, d + sz * rng.Range(0.7f, 1.3f), false);
                }
            }
        }

        // ------------------------------------------------------------------ the foot, the corners, the openings
        /// <summary>The foot of the tall walls: courses of dressed stone cut round the openings and the walled doorway, a plinth on the sand and a string over the stones.</summary>
        static void TheatreFoot(MeshBuilder mb, FacadeStyle st, Stretch t, List<(float c, float hw, Opening o)> reals, TheatreFront comp)
        {
            const float foot = TheatreDress.Rustic;
            float x0 = t.x0;
            var holes = new List<Ashlar.Hole>();
            var low = new List<Vector2>();          // what the plinth runs round
            var over = new List<Vector2>();         // what the string over the stones runs round
            foreach (var (c, hw, o) in reals)
            {
                bool door = o.sill < 0.01f;
                if (!door && o.sill - 0.14f > foot + 0.12f) continue;
                float grow = door ? 0.05f : 0.02f, at = c, half = hw, floor = door ? -0.1f : o.sill - 0.02f;
                var opening = o;
                holes.Add(new Ashlar.Hole { u0 = c - hw - grow - x0, u1 = c + hw + grow - x0, lo = u => floor, hi = u => opening.Head(u + x0 - at, half) + grow });
                if (door) low.Add(new Vector2(c - hw - 0.24f, c + hw + 0.24f));
                over.Add(new Vector2(c - hw - 0.22f, c + hw + 0.22f));
            }
            if (comp != null && !comp.opening)
            {
                float c = comp.c, hw = comp.hw;
                holes.Add(new Ashlar.Hole { u0 = c - hw - 0.04f - x0, u1 = c + hw + 0.04f - x0, lo = u => -0.1f, hi = u => 3f });
                low.Add(new Vector2(c - hw - 0.24f, c + hw + 0.24f));
                over.Add(new Vector2(c - hw - 0.24f, c + hw + 0.24f));
            }
            Masonry(mb, st.dressed, t.p.Shifted(x0, 0f), t.x1 - x0, u => 0f, u => foot, null, holes, t.e0 == RunEnd.Convex, t.e1 == RunEnd.Convex, t.primary);
            MouldRound(mb, st.plinth, t, 0f, TheatrePlinth, low);
            MouldRound(mb, st.trim, t, foot + 0.02f, StringProfile, over);
        }

        /// <summary>The pilasters of the corners, with their capitals where the wall stands whole.</summary>
        static void TheatreCorners(MeshBuilder mb, FacadeStyle st, Stretch t, in Run w, float from, float to, bool crumble)
        {
            const float d = 0.09f;
            for (int e = 0; e < 2; e++)
            {
                bool start = e == 0;
                if ((start ? t.e0 : t.e1) != RunEnd.Convex) continue;
                float corner = start ? -TH : t.len + TH, wide = Mathf.Min(0.52f, t.len * 0.5f + TH), past = t.primary ? d : 0f;
                float a = start ? corner - past : corner - wide, b = start ? corner + wide : corner + past;
                float top = crumble ? Mathf.Min(to, MinTop(w, a, b) - 0.05f) : to;
                if (top - from < 0.8f) continue;
                Solid(mb, st.trim, t.p, a, b, from, top, 0f, d, false);
                Solid(mb, st.trim, t.p, a - 0.03f, b + 0.03f, from, from + 0.2f, 0f, d + 0.035f);
                if (top >= to - 0.001f) Capital(mb, st.trim, t.p, a, b, to, d);
            }
        }

        static void Capital(MeshBuilder mb, Material m, in WallPlane p, float a, float b, float top, float d)
        {
            Solid(mb, m, p, a - 0.035f, b + 0.035f, top - 0.2f, top - 0.12f, 0f, d + 0.035f);
            Solid(mb, m, p, a - 0.065f, b + 0.065f, top - 0.12f, top - 0.002f, 0f, d + 0.065f);
        }

        /// <summary>The frame of a door of the theatre that is not the middle of a portico. An arched one (the great arches where a theatre split) keeps its arch, as far as the wall still stands.</summary>
        static void TheatreDoor(MeshBuilder mb, FacadeStyle st, in Run w, in WallPlane p, float c, float hw, Opening o, bool crumble)
        {
            float stands = crumble ? MinTop(w, c - hw - 0.3f, c + hw + 0.3f) : w.top(c);
            float h = Mathf.Min(o.top, stands - 0.2f);
            Solid(mb, st.plinth, p, c - hw - 0.35f, c + hw + 0.35f, 0f, 0.12f, 0f, 0.85f, false);
            if (h < 0.5f) return;
            bool arched = o.Pointed && !o.Gap;
            float rise = arched ? o.RiseFactor * hw : 0f;
            if (arched) h = Mathf.Min(h, o.top - rise);
            Solid(mb, st.trim, p, c - hw - 0.2f, c - hw - 0.004f, 0f, h + 0.02f, 0f, 0.12f, false);
            Solid(mb, st.trim, p, c + hw + 0.004f, c + hw + 0.2f, 0f, h + 0.02f, 0f, 0.12f, false);
            if (arched)
            {
                if (stands < o.top + 0.3f) return;          // the wall over the arch fell: only the jambs are left
                ArchBand(mb, st.trim, p, c, hw, o.top - rise, rise, 0.2f, 0.12f, 14);
                Solid(mb, st.trim, p, c - 0.1f, c + 0.1f, o.top - 0.02f, o.top + 0.3f, 0f, 0.15f);
                return;
            }
            if (o.Gap) return;
            Solid(mb, st.trim, p, c - hw - 0.25f, c + hw + 0.25f, h + 0.02f, h + 0.28f, 0f, 0.15f);
            Solid(mb, st.trim, p, c - hw - 0.36f, c + hw + 0.36f, h + 0.4f, h + 0.48f, 0f, 0.26f);
            for (int side = -1; side <= 1; side += 2) Solid(mb, st.trim, p, c + side * (hw + 0.1f) - 0.06f, c + side * (hw + 0.1f) + 0.06f, h + 0.28f, h + 0.4f, 0f, 0.2f);
        }

        /// <summary>The stones round a window of the theatre, with a gable over one window in two.</summary>
        static void TheatreWindow(MeshBuilder mb, FacadeStyle st, in WallPlane p, float c, float hw, Opening o, int n)
        {
            const float f = 0.15f;
            float sill = o.sill, rise = o.Pointed ? o.RiseFactor * hw : 0f, spring = o.top - rise;
            Solid(mb, st.trim, p, c - hw - f - 0.04f, c + hw + f + 0.04f, sill - 0.12f, sill + 0.015f, 0f, 0.2f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = c + side * (hw + 0.05f);
                Solid(mb, st.trim, p, x - 0.065f, x + 0.065f, sill - 0.29f, sill - 0.12f, 0f, 0.13f);          // a bracket under the sill
                Solid(mb, st.trim, p, side < 0 ? c - hw - f : c + hw - 0.005f, side < 0 ? c - hw + 0.005f : c + hw + f, sill, spring, 0f, 0.1f, false);
            }
            if (o.Pointed)
            {
                ArchBand(mb, st.trim, p, c, hw, spring, rise, f, 0.1f, 8);
                Solid(mb, st.trim, p, c - 0.08f, c + 0.08f, o.top - 0.02f, o.top + f + 0.1f, 0f, 0.13f);
                return;
            }
            Solid(mb, st.trim, p, c - hw - f - 0.05f, c + hw + f + 0.05f, o.top, o.top + 0.18f, 0f, 0.12f);
            Solid(mb, st.trim, p, c - hw - f - 0.12f, c + hw + f + 0.12f, o.top + 0.26f, o.top + 0.33f, 0f, 0.2f);
            if ((n & 1) == 0) Gable(mb, st.trim, p, c - hw - f - 0.08f, c + hw + f + 0.08f, o.top + 0.33f, o.top + 0.66f, 0f, 0.14f);
            else Solid(mb, st.trim, p, c - 0.1f, c + 0.1f, o.top + 0.18f, o.top + 0.26f, 0f, 0.16f);
        }

        // ------------------------------------------------------------------ the entablature and the tall walls
        static void TheatreEntablature(MeshBuilder mb, FacadeStyle st, Stretch t, float x0, float x1, bool mitreStart, bool mitreEnd, TheatreFront comp)
        {
            const float y = TheatreDress.ColumnTop;
            Mould(mb, st.trim, t.p, x0, x1, y, EntablatureProfile, mitreStart, mitreEnd);
            Dentils(mb, st.trim, t.p, x0 + 0.1f, x1 - 0.1f, y + 0.84f, y + 0.9f, 0.095f, 0.2f, comp?.columns, 0.36f);
        }

        /// <summary>The little blocks under a cornice, one every 17 cm, none within 'skipHalf' of the places in 'skip'.</summary>
        static void Dentils(MeshBuilder mb, Material m, in WallPlane p, float x0, float x1, float y0, float y1, float d0, float d1, List<float> skip, float skipHalf)
        {
            for (float x = x0; x + 0.08f <= x1; x += 0.17f)
            {
                if (skip != null)
                {
                    bool hit = false;
                    foreach (var q in skip) hit |= Mathf.Abs(x + 0.04f - q) < skipHalf;
                    if (hit) continue;
                }
                float b = x + 0.08f;
                mb.QuadW(m, p.P(x, y0, d1), p.P(b, y0, d1), p.P(b, y1, d1), p.P(x, y1, d1), p.n);
                mb.QuadW(m, p.P(x, y0, d0), p.P(b, y0, d0), p.P(b, y0, d1), p.P(x, y0, d1), Vector3.down);
                mb.QuadW(m, p.P(x, y0, d0), p.P(x, y0, d1), p.P(x, y1, d1), p.P(x, y1, d0), -p.u);
                mb.QuadW(m, p.P(b, y0, d0), p.P(b, y0, d1), p.P(b, y1, d1), p.P(b, y1, d0), p.u);
            }
        }

        /// <summary>The walls of the hall and of the stage house: giant pilasters between the bays, tall arched windows on the hall, framed panels and round windows high up on the stage house.</summary>
        static void TheatreBays(MeshBuilder mb, FacadeStyle st, Room r, Side s, in Run w, Stretch t, TheatreFront comp, List<(float c, float hw, Opening o)> reals, bool crumble)
        {
            var taken = new List<(float a, float b)> { (-9f, 0.65f), (t.len - 0.65f, t.len + 9f) };
            foreach (var q in reals) taken.Add((q.c - q.hw - 0.35f, q.c + q.hw + 0.35f));
            if (comp != null) taken.Add((comp.c - Reach(comp) - 0.15f, comp.c + Reach(comp) + 0.15f));
            TheatreDress.Bays(t.len, taken, bayPilasters, bayWindows);
            float cornice = t.top - 0.76f;
            foreach (var x in bayPilasters)
            {
                float top = crumble ? Mathf.Min(cornice, MinTop(w, x - 0.3f, x + 0.3f) - 0.05f) : cornice;
                if (top < TheatreDress.Rustic + 1f) continue;
                Solid(mb, st.trim, t.p, x - 0.23f, x + 0.23f, TheatreDress.Rustic, top, 0f, 0.075f, false);
                Solid(mb, st.trim, t.p, x - 0.26f, x + 0.26f, TheatreDress.Rustic, TheatreDress.Rustic + 0.2f, 0f, 0.11f);
                if (top >= cornice - 0.001f) Capital(mb, st.trim, t.p, x - 0.23f, x + 0.23f, top, 0.075f);
            }
            bool stage = r.kind == RoomKind.Palcoscenico;
            foreach (var x in bayWindows)
            {
                float top = crumble ? MinTop(w, x - 0.9f, x + 0.9f) : t.top;
                bool lit = Glows(r, s, w.sa + x, 0.18);
                if (!stage)
                {
                    float spring = Mathf.Min(6.3f, top - 2.2f);
                    if (spring - 3.1f > 1.2f) TallWindow(mb, st, t.p, x, 3.1f, spring, 0.62f, lit);
                    if (!crumble && cornice - (spring + 0.9f) > 1.0f) Oculus(mb, st, t.p, x, (spring + 0.86f + cornice) * 0.5f, 0.27f, 0.1f, 0.09f, st.glass, 0.014f, true);
                    var rng = new Rng(unchecked(r.seed * 17 + (int)s * 53 + Mathf.RoundToInt((w.sa + x) * 10f)));
                    if (rng.Chance(0.4) && top > 3f) Playbill(mb, st, t.p, x, 1.95f, 0.72f, rng.Range(0, TheatreDress.Posters));
                }
                else
                {
                    float high = top - 2.4f;
                    if (high < 5f) continue;
                    Framed(mb, st.trim, t.p, x, 0.7f, 3.35f, high - 1.15f);
                    Oculus(mb, st, t.p, x, high, 0.52f, 0.15f, 0.1f, lit ? st.glassLit : st.glass, 0.014f, true);
                }
            }
        }

        /// <summary>A tall round headed window of the hall: its glass and glazing bars, jambs, imposts, the arch and its keystone.</summary>
        static void TallWindow(MeshBuilder mb, FacadeStyle st, in WallPlane p, float c, float sill, float spring, float r, bool lit)
        {
            Filling(mb, lit ? st.glassLit : st.glass, p, c, r, sill, spring, r, 0.014f);
            Solid(mb, st.trim, p, c - r - 0.2f, c + r + 0.2f, sill - 0.14f, sill, 0f, 0.2f);
            for (int side = -1; side <= 1; side += 2)
            {
                Solid(mb, st.trim, p, side < 0 ? c - r - 0.13f : c + r, side < 0 ? c - r : c + r + 0.13f, sill, spring, 0f, 0.09f, false);
                Solid(mb, st.trim, p, side < 0 ? c - r - 0.18f : c + r, side < 0 ? c - r : c + r + 0.18f, spring - 0.09f, spring + 0.01f, 0f, 0.12f);
                Solid(mb, st.trim, p, c + side * (r + 0.06f) - 0.06f, c + side * (r + 0.06f) + 0.06f, sill - 0.3f, sill - 0.14f, 0f, 0.13f);
            }
            ArchBand(mb, st.trim, p, c, r, spring, r, 0.14f, 0.09f, 9);
            Solid(mb, st.trim, p, c - 0.08f, c + 0.08f, spring + r - 0.02f, spring + r + 0.24f, 0f, 0.13f);
            Solid(mb, st.metal, p, c - 0.02f, c + 0.02f, sill, spring, 0.014f, 0.036f, false);
            for (float y = sill + 0.62f; y < spring - 0.25f; y += 0.62f) Solid(mb, st.metal, p, c - r, c + r, y - 0.015f, y + 0.015f, 0.014f, 0.03f);
            Solid(mb, st.metal, p, c - r, c + r, spring - 0.025f, spring + 0.025f, 0.014f, 0.034f);
            for (int i = 1; i <= 3; i++)
            {
                float a = Mathf.PI * i / 4f;
                mb.Beam(st.metal, p.P(c, spring, 0.022f), p.P(c + Mathf.Cos(a) * r, spring + Mathf.Sin(a) * r, 0.022f), 0.03f, 0.014f, p.n);
            }
        }

        /// <summary>A frame of mouldings on the wall: the panels of the stage house.</summary>
        static void Framed(MeshBuilder mb, Material m, in WallPlane p, float c, float hw, float y0, float y1)
        {
            if (y1 - y0 < 0.6f) return;
            Solid(mb, m, p, c - hw - 0.09f, c + hw + 0.09f, y0, y0 + 0.09f, 0f, 0.05f);
            Solid(mb, m, p, c - hw - 0.09f, c + hw + 0.09f, y1 - 0.09f, y1, 0f, 0.05f);
            Solid(mb, m, p, c - hw - 0.09f, c - hw, y0 + 0.09f, y1 - 0.09f, 0f, 0.046f, false);
            Solid(mb, m, p, c + hw, c + hw + 0.09f, y0 + 0.09f, y1 - 0.09f, 0f, 0.046f, false);
        }

        /// <summary>A playbill pasted on the wall in a frame of old oak, read the right way round whichever way the wall looks.</summary>
        static void Playbill(MeshBuilder mb, FacadeStyle st, in WallPlane p, float c, float y, float wide, int kind)
        {
            if (st.posters == null || wide < 0.3f) return;
            float tall = wide * 1.5f, hw = wide * 0.5f, y0 = y - tall * 0.5f, y1 = y + tall * 0.5f;
            int dir = Vector3.Dot(p.u, Vector3.Cross(Vector3.up, -p.n)) >= 0f ? 1 : -1;
            mb.Quad(st.posters[((kind % st.posters.Length) + st.posters.Length) % st.posters.Length],
                    p.P(c - dir * hw, y0, 0.014f), p.P(c + dir * hw, y0, 0.014f), p.P(c + dir * hw, y1, 0.014f), p.P(c - dir * hw, y1, 0.014f),
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), p.n);
            Solid(mb, st.plank, p, c - hw - 0.045f, c + hw + 0.045f, y0 - 0.045f, y0, 0f, 0.035f);
            Solid(mb, st.plank, p, c - hw - 0.045f, c + hw + 0.045f, y1, y1 + 0.045f, 0f, 0.035f);
            Solid(mb, st.plank, p, c - hw - 0.045f, c - hw, y0, y1, 0f, 0.032f, false);
            Solid(mb, st.plank, p, c + hw, c + hw + 0.045f, y0, y1, 0f, 0.032f, false);
        }

        // ------------------------------------------------------------------ the portico
        static void TheatrePortico(MeshBuilder mb, FacadeStyle st, Room r, Side s, in Run w, Stretch t, TheatreFront f, bool crumble, List<(float c, float hw, Opening o)> reals, Rng rng)
        {
            var p = t.p;
            float c = f.c, reach = Reach(f);
            Opening opening = null;
            if (f.opening) foreach (var q in reals) if (Mathf.Abs(q.c - c) < 0.01f) opening = q.o;
            float low = crumble ? MinTop(w, c - reach, c + reach) : t.top;     // how high the wall still stands here

            TheatreDoorway(mb, st, p, f, opening, low, Glows(r, s, w.sa + c, 0.6));

            // the columns on their pedestals, broken where the wall fell
            standing.Clear();
            foreach (var x in f.columns)
            {
                float top = crumble ? Mathf.Min(TheatreDress.ColumnTop, MinTop(w, x - 0.35f, x + 0.35f) - 0.1f) : TheatreDress.ColumnTop;
                if (top < TheatreDress.Rustic + 0.6f) continue;
                bool broken = top < TheatreDress.ColumnTop - 0.01f;
                TheatreColumn(mb, st, p, x, top, broken, rng);
                if (broken)
                {
                    var from = p.P(x + rng.Range(-0.9f, 0.5f), 0.14f, rng.Range(1.1f, 1.7f));
                    Drum(mb, st.column, from, from + p.u * rng.Range(0.45f, 0.75f) + p.n * rng.Range(-0.35f, 0.35f), TheatreDress.ColumnRadius * 0.92f);
                }
                else standing.Add(x);
            }
            Lanterns(mb, st, p, f, standing, low);
            for (int i = 0; i < f.posters.Count; i++)
            {
                var (x, wide) = f.posters[i];
                if (!crumble || MinTop(w, x - wide, x + wide) > 2.1f + wide) Playbill(mb, st, p, x, 1.95f, wide, r.id + i);
            }
            foreach (var x in f.oculi)
                if (!crumble || MinTop(w, x - 0.5f, x + 0.5f) > TheatreDress.OculusY + 0.6f)
                    Oculus(mb, st, p, x, TheatreDress.OculusY, TheatreDress.OculusRadius, 0.11f, 0.1f, Glows(r, s, w.sa + x, 0.4) ? st.glassLit : st.glass, 0.014f, true);

            if (low < TheatreDress.EntablatureTop + 0.1f) return;          // fallen: the columns stand alone
            if (r.kind != RoomKind.Foyer || crumble) TheatreEntablature(mb, st, t, Mathf.Max(t.x0, c - reach), Mathf.Min(t.x1, c + reach), false, false, f);
            // the entablature breaks forward over every column
            foreach (var x in standing)
            {
                const float y = TheatreDress.ColumnTop;
                float h = TheatreDress.ColumnHalf + 0.012f;
                Solid(mb, st.trim, p, x - h, x + h, y, y + 0.22f, 0.11f, 0.5f);
                Solid(mb, st.trim, p, x - h + 0.005f, x + h - 0.005f, y + 0.22f, y + 0.82f, 0.09f, 0.47f);
                Solid(mb, st.trim, p, x - h - 0.07f, x + h + 0.07f, y + 0.82f, TheatreDress.EntablatureTop + 0.004f, 0f, 0.57f);
            }
            Marquee(mb, st, p, Mathf.Max(t.x0 + 0.2f, c - reach + 0.15f), Mathf.Min(t.x1 - 0.2f, c + reach - 0.15f), standing);
            if (f.letters > 0f) TheatreSign(mb, st, p, f);
            if (f.pediment <= 0f) return;
            float apex = TheatreDress.EntablatureTop + PedimentRise(f.pediment);
            if (crumble && low < apex + 0.1f) return;
            TheatrePediment(mb, st, t, f);
            // a tall wall goes on over the pediment: a round window between the urn on its point and the cornice, where one fits
            float urn = apex + 0.82f, cornice = t.top - 0.76f;
            if (r.kind != RoomKind.Foyer && !crumble && cornice - urn > 0.96f)
                Oculus(mb, st, p, c, (urn + cornice) * 0.5f, 0.34f, 0.12f, 0.1f, Glows(r, s, w.sa + c + 3f, 0.3) ? st.glassLit : st.glass, 0.014f, true);
        }

        /// <summary>The middle of a portico: the door with its transom and a lit fanlight, a window made into a loggia, or a walled up double door of old oak.</summary>
        static void TheatreDoorway(MeshBuilder mb, FacadeStyle st, in WallPlane p, TheatreFront f, Opening o, float low, bool lit)
        {
            float c = f.c, hw = f.hw, head = Mathf.Min(f.top, low - 0.25f);
            bool door = !f.opening || f.door;
            if (door) Solid(mb, st.plinth, p, c - hw - 0.45f, c + hw + 0.45f, 0f, 0.12f, 0f, 0.95f, false);      // the step
            if (head < 0.5f) return;
            float sill = door || o == null ? 0f : o.sill;
            for (int side = -1; side <= 1; side += 2)
                Solid(mb, st.trim, p, side < 0 ? c - hw - 0.2f : c + hw + 0.004f, side < 0 ? c - hw - 0.004f : c + hw + 0.2f, sill, head + 0.02f, 0f, 0.16f, false);
            if (!door)
            {
                Solid(mb, st.trim, p, c - hw - 0.27f, c + hw + 0.27f, sill - 0.13f, sill + 0.015f, 0f, 0.24f);
                for (int side = -1; side <= 1; side += 2) Solid(mb, st.trim, p, c + side * (hw + 0.08f) - 0.07f, c + side * (hw + 0.08f) + 0.07f, sill - 0.32f, sill - 0.13f, 0f, 0.16f);
            }
            if (!f.opening)
            {
                // two leaves of old oak, shut, with their panels and brass handles
                for (int side = -1; side <= 1; side += 2)
                {
                    float a = side < 0 ? c - hw + 0.005f : c + 0.006f, b = side < 0 ? c - 0.006f : c + hw - 0.005f;
                    Solid(mb, st.plank, p, a, b, 0.121f, head - 0.005f, 0f, 0.05f, false);
                    Framed(mb, st.plank, p.Shifted(0f, 0.05f), (a + b) * 0.5f, (b - a) * 0.5f - 0.17f, 0.34f, 1.12f);
                    Framed(mb, st.plank, p.Shifted(0f, 0.05f), (a + b) * 0.5f, (b - a) * 0.5f - 0.17f, 1.32f, head - 0.2f);
                    Solid(mb, st.gold, p, c + side * 0.085f - 0.022f, c + side * 0.085f + 0.022f, 1.02f, 1.2f, 0.05f, 0.085f);
                }
            }
            if (o != null && o.Gap) return;                 // a breach has no lintel and nothing over it
            // the transom, and over it the lunette
            Solid(mb, st.trim, p, c - hw - 0.26f, c + hw + 0.26f, head + 0.02f, head + 0.22f, 0f, 0.2f);
            float y = head + 0.22f, fan = Mathf.Min(hw, TheatreDress.ColumnTop - 0.5f - y);
            if (fan < 0.35f || low < y + fan + 0.4f) return;
            var glow = f.opening && f.door ? st.glassLit : !f.opening ? st.dark : lit ? st.glassLit : st.glass;
            Filling(mb, glow, p, c, fan, y, y, fan, 0.018f);
            ArchBand(mb, st.trim, p, c, fan, y, fan, 0.2f, 0.14f, 12);
            Solid(mb, st.trim, p, c - 0.09f, c + 0.09f, y + fan - 0.03f, y + fan + 0.24f, 0f, 0.18f);
            for (int i = 1; i <= 3; i++)
            {
                float a = Mathf.PI * i / 4f;
                mb.Beam(st.metal, p.P(c, y + 0.02f, 0.032f), p.P(c + Mathf.Cos(a) * fan, y + Mathf.Sin(a) * fan, 0.032f), 0.035f, 0.02f, p.n);
            }
        }

        /// <summary>An engaged column on its pedestal: base, a shaft that thins towards the top, capital and abacus; broken, a jagged stump.</summary>
        static void TheatreColumn(MeshBuilder mb, FacadeStyle st, in WallPlane p, float x, float top, bool broken, Rng rng)
        {
            const float foot = TheatreDress.Rustic, d = 0.25f, r = TheatreDress.ColumnRadius, half = TheatreDress.ColumnHalf;
            Solid(mb, st.trim, p, x - half, x + half, 0.14f, foot - 0.1f, 0f, 0.51f, false);
            Solid(mb, st.plinth, p, x - half - 0.045f, x + half + 0.045f, 0f, 0.14f, 0f, 0.555f, false);
            Solid(mb, st.trim, p, x - half - 0.05f, x + half + 0.05f, foot - 0.1f, foot, 0f, 0.56f);
            var at = p.P(x, foot, d);
            float h = TheatreDress.ColumnTop - foot;
            if (!broken)
            {
                Lathe(mb, st.column, at, new[]
                {
                    new Vector2(0f, r + 0.07f), new Vector2(0.07f, r + 0.07f), new Vector2(0.1f, r + 0.02f), new Vector2(0.15f, r + 0.045f), new Vector2(0.19f, r),
                    new Vector2(h * 0.36f, r), new Vector2(h - 0.34f, r * 0.84f), new Vector2(h - 0.31f, r * 0.84f + 0.03f), new Vector2(h - 0.28f, r * 0.84f),
                    new Vector2(h - 0.2f, r * 0.84f), new Vector2(h - 0.1f, r + 0.045f), new Vector2(h - 0.08f, r + 0.045f),
                }, 14);
                Solid(mb, st.column, p, x - half, x + half, foot + h - 0.085f, foot + h - 0.003f, 0f, d + r + 0.075f);
                return;
            }
            float cut = Mathf.Max(0.3f, top - foot), rr = cut < h * 0.36f ? r : Mathf.Lerp(r, r * 0.84f, (cut - h * 0.36f) / (h * 0.64f - 0.34f));
            Lathe(mb, st.column, at, new[] { new Vector2(0f, r + 0.07f), new Vector2(0.07f, r + 0.07f), new Vector2(0.1f, r + 0.02f), new Vector2(0.15f, r + 0.045f), new Vector2(0.19f, r), new Vector2(cut, rr) }, 14);
            const int n = 10;
            var rim = new Vector3[n]; var jag = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * 2f * Mathf.PI / n;
                var ring = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rr;
                rim[i] = at + ring + Vector3.up * cut;
                jag[i] = at + ring * 0.97f + Vector3.up * (cut + rng.Range(0.01f, 0.24f));
            }
            var middle = at + Vector3.up * (cut + 0.08f);
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                var outward = (rim[i] + rim[k]) * 0.5f - (at + Vector3.up * cut);
                mb.QuadW(st.column, rim[i], rim[k], jag[k], jag[i], outward);
                Tri(mb, st.column, middle, jag[i], jag[k], Vector3.up);
            }
        }

        /// <summary>A drum of a fallen column lying on the sand: eight sides and both ends.</summary>
        static void Drum(MeshBuilder mb, Material m, Vector3 a, Vector3 b, float radius)
        {
            var axis = (b - a).normalized;
            var side = Vector3.Cross(Vector3.up, axis).normalized;
            var up = Vector3.Cross(axis, side);
            if (up.y < 0f) up = -up;
            Vector3 R(int i) { float t = i * Mathf.PI / 4f; return (side * Mathf.Cos(t) + up * Mathf.Sin(t)) * radius; }
            for (int i = 0; i < 8; i++)
            {
                mb.QuadW(m, a + R(i), b + R(i), b + R(i + 1), a + R(i + 1), R(i) + R(i + 1));
                Tri(mb, m, a, a + R(i), a + R(i + 1), -axis);
                Tri(mb, m, b, b + R(i), b + R(i + 1), axis);
            }
        }

        /// <summary>The lanterns of a portico: hung between the two columns of a pair, or on a bracket beside the door.</summary>
        static void Lanterns(MeshBuilder mb, FacadeStyle st, in WallPlane p, TheatreFront f, List<float> columns, float low)
        {
            bool Has(float x) { foreach (var q in columns) if (Mathf.Abs(q - x) < 0.01f) return true; return false; }
            for (int side = -1; side <= 1; side += 2)
            {
                float inner = f.c + side * (f.hw + 0.55f), outer = inner + side * 1.0f;
                bool a = Has(inner), b = Has(outer);
                if (a && b && low >= TheatreDress.ColumnTop)
                {
                    float x = (inner + outer) * 0.5f;
                    Solid(mb, st.metal, p, x - 0.012f, x + 0.012f, 3.86f, TheatreDress.ColumnTop, 0.29f, 0.31f, false);
                    Lantern(mb, st, p, x, 3.52f, 0.3f);
                    continue;
                }
                if (low < 3.2f) continue;
                float wx = a ? inner : f.c + side * (f.hw + 0.4f), d = a ? 0.6f : 0.26f;
                Solid(mb, st.metal, p, wx - 0.018f, wx + 0.018f, 3.02f, 3.06f, a ? 0.44f : 0f, d);
                Lantern(mb, st, p, wx, 2.66f, d);
            }
        }

        static void Lantern(MeshBuilder mb, FacadeStyle st, in WallPlane p, float x, float y, float d)
        {
            Solid(mb, st.metal, p, x - 0.065f, x + 0.065f, y, y + 0.04f, d - 0.065f, d + 0.065f);
            Solid(mb, st.glassLit, p, x - 0.09f, x + 0.09f, y + 0.04f, y + 0.3f, d - 0.09f, d + 0.09f);
            Solid(mb, st.metal, p, x - 0.125f, x + 0.125f, y + 0.3f, y + 0.35f, d - 0.125f, d + 0.125f);
            Solid(mb, st.gold, p, x - 0.03f, x + 0.03f, y + 0.35f, y + 0.42f, d - 0.03f, d + 0.03f);
        }

        /// <summary>A rail of brass under the architrave with a row of bulbs, which light up at night.</summary>
        static void Marquee(MeshBuilder mb, FacadeStyle st, in WallPlane p, float a, float b, List<float> columns)
        {
            for (float x = a; x <= b; x += 0.27f)
            {
                bool hit = false;
                foreach (var q in columns) hit |= Mathf.Abs(q - x) < 0.35f;
                if (hit) continue;
                Solid(mb, st.gold, p, x - 0.055f, x + 0.055f, 4.305f, TheatreDress.ColumnTop - 0.002f, 0.035f, 0.14f);
                Solid(mb, st.glassLit, p, x - 0.042f, x + 0.042f, 4.222f, 4.305f, 0.046f, 0.13f);
            }
        }

        /// <summary>The word over the door: gilt letters on red cloth in the frieze.</summary>
        static void TheatreSign(MeshBuilder mb, FacadeStyle st, in WallPlane p, TheatreFront f)
        {
            float h = f.letters, wide = TheatreDress.WordWidth(TheatreDress.Sign) * h, c = f.c;
            const float y0 = 4.565f, y1 = 5.175f, back = 0.47f, face = 0.497f;
            float a = c - wide * 0.5f - 0.14f, b = c + wide * 0.5f + 0.14f;
            // the entablature breaks forward under the whole word, as it does over the columns: the cloth hangs on stone, not in the air
            const float y = TheatreDress.ColumnTop;
            Solid(mb, st.trim, p, a - 0.1f, b + 0.1f, y + 0.002f, y + 0.215f, 0.09f, 0.46f);
            Solid(mb, st.trim, p, a - 0.1f, b + 0.1f, y + 0.215f, y + 0.82f, 0.09f, back);
            Solid(mb, st.trim, p, a - 0.16f, b + 0.16f, y + 0.82f, TheatreDress.EntablatureTop + 0.002f, 0f, 0.562f);
            Solid(mb, st.velvet, p, a, b, y0, y1, back, face);
            Solid(mb, st.gold, p, a - 0.045f, b + 0.045f, y0 - 0.03f, y0, back, face + 0.025f);
            Solid(mb, st.gold, p, a - 0.045f, b + 0.045f, y1, y1 + 0.03f, back, face + 0.025f);
            Solid(mb, st.gold, p, a - 0.045f, a, y0, y1, back, face + 0.022f, false);
            Solid(mb, st.gold, p, b, b + 0.045f, y0, y1, back, face + 0.022f, false);
            Letters(mb, st.sign ?? st.gold, p, TheatreDress.Sign, c, (y0 + y1) * 0.5f - h * 0.5f, h, face + 0.022f, false);
            // bulbs round the sign: under it and up its two sides (the cornice sits right over it)
            for (float x = a - 0.06f; x <= b + 0.061f; x += 0.19f) Bulb(mb, st, p, x, y0 - 0.1f, 0.46f);
            for (float up = y0 + 0.06f; up <= y1 - 0.06f; up += 0.19f) { Bulb(mb, st, p, a - 0.076f, up, back); Bulb(mb, st, p, b + 0.076f, up, back); }
        }

        /// <summary>A bulb in its socket of brass on the stone, at depth 'on'.</summary>
        static void Bulb(MeshBuilder mb, FacadeStyle st, in WallPlane p, float x, float y, float on)
        {
            Solid(mb, st.gold, p, x - 0.03f, x + 0.03f, y - 0.03f, y + 0.03f, on, on + 0.016f);
            Solid(mb, st.glassLit, p, x - 0.023f, x + 0.023f, y - 0.023f, y + 0.023f, on + 0.016f, on + 0.058f);
        }

        /// <summary>A word in the strokes of TheatreDress, centred at 'c' with its foot at 'y', read from left to right whichever way the wall looks: bars of metal standing at depth d, or flat strips
        /// (seen from far).</summary>
        static void Letters(MeshBuilder mb, Material m, in WallPlane p, string word, float c, float y, float h, float d, bool flat)
        {
            var plane = p;
            int dir = Vector3.Dot(plane.u, Vector3.Cross(Vector3.up, -plane.n)) >= 0f ? 1 : -1;
            float q = -TheatreDress.WordWidth(word) * h * 0.5f;
            foreach (var ch in word)
            {
                if (!TheatreDress.Letter(ch, out float lw, out var strokes)) continue;
                foreach (var k in strokes)
                {
                    var a = new Vector2(q + k.x0 * h, y + k.y0 * h); var b = new Vector2(q + k.x1 * h, y + k.y1 * h);
                    float width = h * (k.thin ? 0.075f : 0.15f);
                    var along = (b - a).normalized;
                    a -= along * (width * 0.3f); b += along * (width * 0.3f);
                    Vector3 At(Vector2 v) => plane.P(c + dir * v.x, v.y, d);
                    if (flat)
                    {
                        var side = new Vector2(-along.y, along.x) * (width * 0.5f);
                        mb.QuadW(m, At(a - side), At(b - side), At(b + side), At(a + side), plane.n);
                    }
                    else mb.Beam(m, At(a), At(b), width, 0.045f, plane.n);
                }
                q += (lw + TheatreDress.LetterGap) * h;
            }
        }

        static void Disc(MeshBuilder mb, Material m, in WallPlane p, float c, float y, float r, float d, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float a = i * 2f * Mathf.PI / n, b = (i + 1) * 2f * Mathf.PI / n;
                Tri(mb, m, p.P(c, y, d), p.P(c + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r, d), p.P(c + Mathf.Cos(b) * r, y + Mathf.Sin(b) * r, d), p.n);
            }
        }

        /// <summary>The pediment: a tympanum with the eye of the house in gilt, raking cornices and urns on its three points. One that stands against the sky is closed behind.</summary>
        static void TheatrePediment(MeshBuilder mb, FacadeStyle st, Stretch t, TheatreFront f)
        {
            var p = t.p;
            float c = f.c, half = f.pediment, y = TheatreDress.EntablatureTop, rise = PedimentRise(half);
            bool free = y + rise + 0.6f > t.top;
            float back = free ? -0.28f : 0f, middle = (back + 0.16f) * 0.5f;
            const float face = 0.235f;          // in front of the cornice of the parapet behind it (22 cm), which would otherwise cross the tympanum
            Tri(mb, st.parapet, p.P(c - half, y, face), p.P(c + half, y, face), p.P(c, y + rise, face), p.n);
            if (free)
            {
                Tri(mb, st.parapet, p.P(c - half, y, back), p.P(c + half, y, back), p.P(c, y + rise, back), -p.n);
                mb.QuadW(st.trim, p.P(c - half, y, back), p.P(c - half, y, face), p.P(c, y + rise, face), p.P(c, y + rise, back), Vector3.up - p.u);
                mb.QuadW(st.trim, p.P(c + half, y, back), p.P(c + half, y, face), p.P(c, y + rise, face), p.P(c, y + rise, back), Vector3.up + p.u);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                // the raking cornices
                var normal = (p.u * (side * rise) + Vector3.up * half).normalized;
                var down = (p.u * (side * half) - Vector3.up * rise).normalized;
                var corner = p.P(c + side * half, y, (back + 0.31f) * 0.5f) + normal * 0.06f;
                var apexAt = p.P(c, y + rise, (back + 0.31f) * 0.5f) + normal * 0.06f;
                mb.Beam(st.trim, corner + down * 0.12f, apexAt - down * 0.03f, 0.31f - back, 0.14f, normal);
                // a pedestal and an urn at the corner
                float x = c + side * (half - 0.04f);
                Solid(mb, st.trim, p, x - 0.15f, x + 0.15f, y, y + 0.36f, back, 0.26f);
                Lathe(mb, st.trim, p.P(x, y + 0.36f, middle), UrnProfile, 10);
            }
            Solid(mb, st.trim, p, c - 0.14f, c + 0.14f, y + rise - 0.01f, y + rise + 0.2f, back, face + 0.03f);
            Lathe(mb, st.trim, p.P(c, y + rise + 0.2f, middle), UrnProfile, 10);

            // the eye of the house: two lids, the iris, the pupil and the rays over it
            float ey = y + rise * 0.38f, wide = Mathf.Min(half * 0.4f, rise * 0.62f);
            if (PryingEyes.Edition.Pirate) { ShipWheel(mb, st.gold, st.dark, p, c, ey, wide * 0.42f, face + 0.016f); return; }
            for (int side = -1; side <= 1; side += 2)
                for (int lid = -1; lid <= 1; lid += 2)
                {
                    mb.Beam(st.gold, p.P(c + side * wide, ey, face + 0.016f), p.P(c + side * wide * 0.52f, ey + lid * wide * 0.27f, face + 0.016f), 0.05f, 0.032f, p.n);
                    mb.Beam(st.gold, p.P(c + side * wide * 0.52f, ey + lid * wide * 0.27f, face + 0.016f), p.P(c, ey + lid * wide * 0.36f, face + 0.016f), 0.05f, 0.032f, p.n);
                }
            Disc(mb, st.gold, p, c, ey, wide * 0.27f, face + 0.012f, 16);
            Disc(mb, st.dark, p, c, ey, wide * 0.12f, face + 0.022f, 12);
            for (int i = -2; i <= 2; i++)
            {
                float a = Mathf.PI * 0.5f + i * 0.34f;
                float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                mb.Beam(st.gold, p.P(c + cos * wide * 0.5f, ey + sin * wide * 0.5f, face + 0.014f), p.P(c + cos * wide * 0.72f, ey + sin * wide * 0.72f, face + 0.014f), 0.035f, 0.024f, p.n);
            }
        }

        /// <summary>The balustrade on the front of the house, in the place of the plain parapet (the roof's collider stays the parapet's).</summary>
        static void TheatreBalustrade(MeshBuilder mb, FacadeStyle st, Stretch t, float topY, TheatreFront f)
        {
            var p = t.p;
            float c = f.c, half = f.pediment;
            if (half > 0f)
            {
                Mould(mb, st.trim, p, t.x0, c - half - 0.05f, topY - 0.08f, CorniceProfile, t.e0 == RunEnd.Convex, false);
                Mould(mb, st.trim, p, c + half + 0.05f, t.x1, topY - 0.08f, CorniceProfile, false, t.e1 == RunEnd.Convex);
            }
            else Mould(mb, st.trim, p, t.x0, t.x1, topY - 0.08f, CorniceProfile, t.e0 == RunEnd.Convex, t.e1 == RunEnd.Convex);
            Solid(mb, st.parapet, p, t.x0 - 0.02f, t.x1 + 0.02f, topY - 0.06f, topY + 0.16f, InnerFlush, 0.1f);
            Solid(mb, st.trim, p, t.x0 - 0.05f, t.x1 + 0.05f, topY + 0.69f, topY + 0.79f, -0.34f, 0.14f);
            float x0 = t.x0 + 0.12f, x1 = t.x1 - 0.12f;
            int bays = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 2.1f));
            float pitch = (x1 - x0) / bays;
            for (int i = 0; i <= bays; i++)
            {
                float x = x0 + pitch * i;
                Solid(mb, st.parapet, p, x - 0.14f, x + 0.14f, topY + 0.16f, topY + 0.69f, InnerFlush, 0.105f, false);
                if ((i == 0 && t.e0 == RunEnd.Convex) || (i == bays && t.e1 == RunEnd.Convex)) Lathe(mb, st.trim, p.P(x, topY + 0.79f, -0.09f), UrnProfile, 10);
            }
            for (int i = 0; i < bays; i++)
            {
                float a = x0 + pitch * i + 0.14f, room = pitch - 0.28f;
                int n = Mathf.FloorToInt(room / 0.25f);
                for (int k = 0; k < n; k++) Lathe(mb, st.trim, p.P(a + room * (k + 0.5f) / n, topY + 0.16f, -0.09f), BalusterProfile, 6);
            }
        }

        // ------------------------------------------------------------------ seen from far
        /// <summary>The skin of a stretch for those who are far: the painted wall, the stone foot, the corners, the bands, the same windows and the portico with a handful of boxes.</summary>
        static void TheatreFar(MeshBuilder mb, FacadeStyle st, Room r, Side s, in Run w, Stretch t, TheatreFront f, List<(float c, float hw, Opening o)> reals, bool crumble)
        {
            mb.WallFace(st.wall, w.o + w.n * FarInflate, w.u, w.n, w.len, 0f, w.top, null, w.sa, w.breaks);
            var p = t.p.Shifted(0f, FarInflate);
            float a = t.e0 == RunEnd.Convex ? -TH - FarInflate : 0f, b = t.len + (t.e1 == RunEnd.Convex ? TH + FarInflate : 0f);
            Panel(mb, st.dressed.stones[0], p, a, b, 0f, TheatreDress.Rustic, 0.012f);
            foreach (var (c, hw, o) in reals)
                Panel(mb, Glows(r, s, w.sa + c, 0.3) ? st.glassLit : st.glass, p, c - hw, c + hw, o.sill, Mathf.Min(o.top, w.top(c)), 0.024f);
            bool foyer = r.kind == RoomKind.Foyer;
            if (!crumble)
            {
                float high = foyer ? TheatreDress.ColumnTop : t.top - 0.76f;
                if (t.e0 == RunEnd.Convex) Panel(mb, st.trim, p, a, a + 0.55f, TheatreDress.Rustic, high, 0.016f);
                if (t.e1 == RunEnd.Convex) Panel(mb, st.trim, p, b - 0.55f, b, TheatreDress.Rustic, high, 0.016f);
                if (foyer) Solid(mb, st.trim, p, a, b, TheatreDress.ColumnTop, TheatreDress.EntablatureTop, 0f, 0.14f);
                else
                {
                    Panel(mb, st.trim, p, a, b, TheatreString - 0.07f, TheatreString + 0.09f, 0.02f);
                    Solid(mb, st.trim, p, a, b, t.top - 0.76f, t.top - 0.4f, 0f, 0.16f);
                }
            }
            if (!foyer)
            {
                var taken = new List<(float a, float b)> { (-9f, 0.65f), (t.len - 0.65f, t.len + 9f) };
                foreach (var q in reals) taken.Add((q.c - q.hw - 0.35f, q.c + q.hw + 0.35f));
                if (f != null) taken.Add((f.c - Reach(f) - 0.15f, f.c + Reach(f) + 0.15f));
                TheatreDress.Bays(t.len, taken, bayPilasters, bayWindows);
                foreach (var x in bayPilasters)
                {
                    float top = crumble ? MinTop(w, x - 0.3f, x + 0.3f) - 0.05f : t.top - 0.76f;
                    Panel(mb, st.trim, p, x - 0.23f, x + 0.23f, TheatreDress.Rustic, top, 0.018f);
                }
                foreach (var x in bayWindows)
                {
                    float top = crumble ? MinTop(w, x - 0.9f, x + 0.9f) : t.top;
                    var glass = Glows(r, s, w.sa + x, 0.18) ? st.glassLit : st.glass;
                    if (r.kind == RoomKind.Palcoscenico)
                    {
                        float y = top - 2.4f;
                        if (y < 5f) continue;
                        mb.QuadW(glass, p.P(x - 0.56f, y, 0.028f), p.P(x, y - 0.56f, 0.028f), p.P(x + 0.56f, y, 0.028f), p.P(x, y + 0.56f, 0.028f), p.n);
                        continue;
                    }
                    float spring = Mathf.Min(6.3f, top - 2.2f);
                    if (spring - 3.1f <= 1.2f) continue;
                    Panel(mb, glass, p, x - 0.62f, x + 0.62f, 3.1f, spring, 0.028f);
                    Tri(mb, glass, p.P(x - 0.62f, spring, 0.028f), p.P(x + 0.62f, spring, 0.028f), p.P(x, spring + 0.66f, 0.028f), p.n);
                    Panel(mb, st.trim, p, x - 0.82f, x + 0.82f, 2.96f, 3.1f, 0.03f);
                }
            }
            if (f == null) return;
            float low = crumble ? MinTop(w, f.c - Reach(f), f.c + Reach(f)) : t.top;
            foreach (var x in f.columns)
                Solid(mb, st.trim, p, x - 0.2f, x + 0.2f, 0f, crumble ? Mathf.Min(TheatreDress.ColumnTop, MinTop(w, x - 0.35f, x + 0.35f) - 0.1f) : TheatreDress.ColumnTop, 0f, 0.4f, false);
            if (low < TheatreDress.EntablatureTop + 0.1f) return;
            if (!foyer || crumble) Solid(mb, st.trim, p, Mathf.Max(a, f.c - Reach(f)), Mathf.Min(b, f.c + Reach(f)), TheatreDress.ColumnTop, TheatreDress.EntablatureTop, 0f, 0.14f);
            if (f.letters > 0f)
            {
                float wide = TheatreDress.WordWidth(TheatreDress.Sign) * f.letters;
                Panel(mb, st.velvet, p, f.c - wide * 0.5f - 0.14f, f.c + wide * 0.5f + 0.14f, 4.565f, 5.175f, 0.2f);
                Letters(mb, st.sign ?? st.gold, p, TheatreDress.Sign, f.c, 4.87f - f.letters * 0.5f, f.letters, 0.215f, true);
            }
            if (f.pediment <= 0f) return;
            float rise = PedimentRise(f.pediment), y0 = TheatreDress.EntablatureTop;
            if (crumble && low < y0 + rise + 0.1f) return;
            Gable(mb, st.trim, p, f.c - f.pediment - 0.12f, f.c + f.pediment + 0.12f, y0, y0 + rise + 0.14f, y0 + rise + 0.6f > t.top ? InnerFlush - FarInflate : 0f, 0.2f);
            Tri(mb, st.parapet, p.P(f.c - f.pediment + 0.14f, y0 + 0.05f, 0.212f), p.P(f.c + f.pediment - 0.14f, y0 + 0.05f, 0.212f), p.P(f.c, y0 + rise - 0.06f, 0.212f), p.n);
            float eye = Mathf.Min(f.pediment * 0.4f, rise * 0.62f);
            Disc(mb, st.gold, p, f.c, y0 + rise * 0.38f, eye * 0.34f, 0.222f, 8);
        }

        // ------------------------------------------------------------------ over the lower roofs
        /// <summary>The walls of the hall and of the stage house that stand over lower roofs: pilasters and arched windows above the neighbour's roof.</summary>
        static void TheatreStep(Plan plan, Room r, Side s, in Run w, FacadeStyle st, Room nb, List<WallHole> holes, MeshBuilder mb, bool detail)
        {
            if (nb.Open || r.ruined || w.breaks != null) return;
            var roof = TheatreDress.Roof(plan, nb);
            float lean = roof.kind == TheatreRoofKind.LeanTo ? roof.rise : 0f;
            float floor = (nb.crumble ? nb.wallH - Mathf.Min(1.7f, nb.wallH * 0.5f) : nb.wallH) + 0.14f + lean + 0.3f;
            float y1 = w.top(0f) - 0.28f;              // under the cornice
            if (y1 - floor < 1.9f) return;
            var taken = new List<(float a, float b)> { (-9f, 0.45f), (w.len - 0.45f, w.len + 9f) };
            foreach (var h in holes) taken.Add((h.c - h.hw - 0.3f, h.c + h.hw + 0.3f));
            TheatreDress.Bays(w.len, taken, bayPilasters, bayWindows);
            var p = new WallPlane(w.o, w.u, w.n);
            foreach (var x in bayPilasters)
            {
                if (detail) Solid(mb, st.trim, p, x - 0.22f, x + 0.22f, floor - 0.3f, y1, 0f, 0.07f, false);
                else Panel(mb, st.trim, p, x - 0.22f, x + 0.22f, floor - 0.3f, y1, 0.02f);
            }
            foreach (var x in bayWindows)
            {
                const float rad = 0.45f;
                float sill = floor + 0.35f, spring = Mathf.Min(sill + 2.1f, y1 - rad - 0.35f);
                var glass = Glows(r, s, w.sa + x, 0.2) ? st.glassLit : st.glass;
                if (spring - sill < 0.45f)
                {
                    float y = (floor + y1) * 0.5f;
                    if (detail) Oculus(mb, st, p, x, y, 0.34f, 0.11f, 0.09f, glass, 0.014f, true);
                    else mb.QuadW(glass, p.P(x - 0.36f, y, 0.02f), p.P(x, y - 0.36f, 0.02f), p.P(x + 0.36f, y, 0.02f), p.P(x, y + 0.36f, 0.02f), p.n);
                }
                else if (detail) TallWindow(mb, st, p, x, sill, spring, rad, glass == st.glassLit);
                else
                {
                    Panel(mb, glass, p, x - rad, x + rad, sill, spring, 0.02f);
                    Tri(mb, glass, p.P(x - rad, spring, 0.02f), p.P(x + rad, spring, 0.02f), p.P(x, spring + rad, 0.02f), p.n);
                }
            }
        }

        // ------------------------------------------------------------------ the roofs
        /// <summary>A slope of tiles from the eave a-b up to d (over a) and c (over b): the courses run along the eave.</summary>
        static void TileSlope(MeshBuilder mb, Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
        {
            var e = (b - a).normalized;
            var up = Vector3.ProjectOnPlane(d - a, e).normalized;
            Vector2 T(Vector3 q) => new Vector2(Vector3.Dot(q - a, e), Vector3.Dot(q - a, up));
            mb.Quad(m, a, b, c, d, T(a), T(b), T(c), T(d), facing);
        }

        /// <summary>The pitched roof of a room of the theatre over its flat roof at height y (false: it keeps the flat one). 'physics': the plain shapes, which are the roof's collider.</summary>
        static bool TheatreRoofs(Plan plan, Room r, float y, FacadeStyle st, MeshBuilder mb, bool detail, bool physics)
        {
            var roof = TheatreDress.Roof(plan, r);
            if (roof.kind == TheatreRoofKind.Flat) return false;
            float x0 = M(r.x0), x1 = M(r.x1), z0 = M(r.z0), z1 = M(r.z1);
            Side side = roof.side;
            bool alongZ = Plan.AlongX(side);
            float depth = alongZ ? z1 - z0 : x1 - x0, half = (alongZ ? x1 - x0 : z1 - z0) * 0.5f, rise = roof.rise;
            // along: 0 on the side 'side' of the room, towards the opposite one; across: from the middle line; up: over the flat roof
            Vector3 At(float along, float across, float up)
            {
                float a = side == Side.S ? z0 + along : side == Side.N ? z1 - along : side == Side.W ? x0 + along : x1 - along;
                return alongZ ? new Vector3((x0 + x1) * 0.5f + across, y + up, a) : new Vector3(a, y + up, (z0 + z1) * 0.5f + across);
            }
            Vector3 dirAlong = At(1f, 0f, 0f) - At(0f, 0f, 0f), dirAcross = At(0f, 1f, 0f) - At(0f, 0f, 0f);
            Side low = alongZ ? Side.W : Side.S, high = alongZ ? Side.E : Side.N;            // the sides across = -half and +half

            switch (roof.kind)
            {
                case TheatreRoofKind.HipGable:
                {
                    float e = half - TheatreDress.Inset, end = depth - TheatreDress.Inset, ridge = end - TheatreDress.HipRun(r, side), front = -TH;
                    for (int k = -1; k <= 1; k += 2)
                        TileSlope(mb, st.roofPitch, At(front, k * e, 0f), At(end, k * e, 0f), At(ridge, 0f, rise), At(front, 0f, rise), Vector3.up * e + dirAcross * (k * rise));
                    TileSlope(mb, st.roofPitch, At(end, e, 0f), At(end, -e, 0f), At(ridge, 0f, rise), At(ridge, 0f, rise), Vector3.up * (end - ridge) + dirAlong * rise);
                    // the gable over the foyer
                    mb.QuadW(st.wall, At(front, -half - TH, -0.14f), At(front, half + TH, -0.14f), At(front, half + TH, 0f), At(front, -half - TH, 0f), -dirAlong);
                    Tri(mb, st.wall, At(front, -e, 0f), At(front, e, 0f), At(front, 0f, rise), -dirAlong);
                    float radius = Mathf.Clamp(half * 0.136f, 1f, 1.6f);
                    var drum = At(depth * 0.28f, 0f, 0f);
                    if (physics) { mb.Box(st.wall, drum + Vector3.up * (rise + 0.4f), new Vector3(radius * 1.75f, 1.9f, radius * 1.75f)); return true; }
                    if (detail)
                    {
                        for (int k = -1; k <= 1; k += 2)
                        {
                            var normal = (Vector3.up * e + dirAcross * (k * rise)).normalized;
                            mb.Beam(st.trim, At(front - 0.06f, k * (e + 0.12f), -0.02f), At(front - 0.06f, 0f, rise + 0.07f), 0.2f, 0.15f, normal);
                            mb.Beam(st.trim, At(ridge, 0f, rise + 0.02f), At(end, k * e, 0.05f), 0.22f, 0.12f, Vector3.up);
                        }
                        mb.Beam(st.trim, At(front - 0.1f, 0f, rise + 0.06f), At(ridge + 0.08f, 0f, rise + 0.06f), 0.26f, 0.15f, Vector3.up);
                        var gable = new WallPlane(At(front, 0f, 0f), dirAcross, -dirAlong);
                        Oculus(mb, st, gable, 0f, rise * 0.4f, Mathf.Min(0.55f, rise * 0.22f), 0.14f, 0.09f, st.glass, 0.014f, true);
                    }
                    Cupola(mb, st, drum, rise, radius, detail);
                    return true;
                }
                case TheatreRoofKind.Gable:
                {
                    // the end gables stand on the outer face of the walls under them (the outer half of a wall over a lower roof has no top of its own)
                    float i = TheatreDress.Inset, m = depth * 0.5f, a0 = -(half + TH), a1 = half + TH;
                    TileSlope(mb, st.roofPitch, At(i, a0, 0f), At(i, a1, 0f), At(m, a1, rise), At(m, a0, rise), Vector3.up * (m - i) - dirAlong * rise);
                    TileSlope(mb, st.roofPitch, At(depth - i, a0, 0f), At(depth - i, a1, 0f), At(m, a1, rise), At(m, a0, rise), Vector3.up * (m - i) + dirAlong * rise);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float a = k < 0 ? a0 : a1;
                        Tri(mb, st.wall, At(i, a, 0f), At(depth - i, a, 0f), At(m, a, rise), dirAcross * k);
                        mb.QuadW(st.wall, At(i, a, -0.14f), At(depth - i, a, -0.14f), At(depth - i, a, 0f), At(i, a, 0f), dirAcross * k);
                    }
                    // the top of the wall towards the hall
                    mb.QuadW(st.roofFlat, At(-TH, a0, -0.002f), At(i, a0, -0.002f), At(i, a1, -0.002f), At(-TH, a1, -0.002f), Vector3.up);
                    if (physics || !detail) return true;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float a = k < 0 ? a0 : a1;
                        foreach (float from in new[] { i, depth - i })
                        {
                            var normal = (Vector3.up * (m - i) + dirAlong * ((from < m ? -1f : 1f) * rise)).normalized;
                            mb.Beam(st.trim, At(from + (from < m ? -0.1f : 0.1f), a + k * 0.05f, -0.01f), At(m, a + k * 0.05f, rise + 0.07f), 0.18f, 0.14f, normal);
                        }
                        var gable = new WallPlane(At(m, a, 0f), dirAlong, dirAcross * k);
                        Oculus(mb, st, gable, 0f, rise * 0.4f, Mathf.Min(0.45f, rise * 0.2f), 0.12f, 0.09f, st.dark, 0.014f, true);
                    }
                    mb.Beam(st.trim, At(m, a0 - 0.1f, rise + 0.06f), At(m, a1 + 0.1f, rise + 0.06f), 0.26f, 0.15f, Vector3.up);
                    return true;
                }
                default:
                {
                    // where the roof goes on into the next room the two slopes meet over the middle of their wall; a free end stands on the outer face of its own
                    bool onLow = Continues(plan, r, low, side), onHigh = Continues(plan, r, high, side);
                    float top = TH, eave = depth - TheatreDress.Inset, a0 = -(half + (onLow ? 0f : TH)), a1 = half + (onHigh ? 0f : TH);
                    TileSlope(mb, st.roofPitch, At(eave, a0, 0f), At(eave, a1, 0f), At(top, a1, rise), At(top, a0, rise), Vector3.up * (eave - top) + dirAlong * rise);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float a = k < 0 ? a0 : a1;
                        if (k < 0 ? onLow : onHigh) continue;
                        Tri(mb, st.wall, At(top, a, 0f), At(eave, a, 0f), At(top, a, rise), dirAcross * k);
                        mb.QuadW(st.wall, At(top, a, -0.14f), At(eave, a, -0.14f), At(eave, a, 0f), At(top, a, 0f), dirAcross * k);
                        if (!physics && detail) mb.Beam(st.trim, At(eave + 0.08f, a + k * 0.04f, -0.01f), At(top, a + k * 0.04f, rise + 0.05f), 0.14f, 0.12f, Vector3.up);
                    }
                    if (physics || !detail) return true;
                    mb.Beam(st.trim, At(eave + 0.06f, a0, 0.02f), At(eave + 0.06f, a1, 0.02f), 0.14f, 0.1f, Vector3.up);
                    mb.Beam(st.trim, At(top + 0.05f, a0, rise + 0.03f), At(top + 0.05f, a1, rise + 0.03f), 0.1f, 0.1f, Vector3.up);
                    return true;
                }
            }
        }

        /// <summary>The lean-to roof of 'r' goes on into a neighbour across its side 'end'.</summary>
        static bool Continues(Plan plan, Room r, Side end, Side side)
        {
            foreach (var g in plan.Segments(r, end))
            {
                if (g.other < 0) continue;
                var q = TheatreDress.Roof(plan, plan.rooms[g.other]);
                if (q.kind == TheatreRoofKind.LeanTo && q.side == side) return true;
            }
            return false;
        }

        /// <summary>The cupola on the roof of the hall: an eight sided drum with arched openings, a cornice, a copper dome with its ribs, a little lantern and a gilt ball. 'foot' is on the flat roof,
        /// the ridge of the roof stands 'rise' over it.</summary>
        static void Cupola(MeshBuilder mb, FacadeStyle st, Vector3 foot, float rise, float r, bool detail)
        {
            float y0 = rise - 0.55f, y1 = rise + 0.95f;
            Vector3 Corner(int k, float radius, float y) { float a = (k + 0.5f) * Mathf.PI / 4f; return foot + new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius); }
            for (int k = 0; k < 8; k++)
            {
                Vector3 a = Corner(k, r, y0), b = Corner(k + 1, r, y0), c = Corner(k + 1, r, y1), d = Corner(k, r, y1);
                var radial = (a + b) * 0.5f - foot; radial.y = 0f; radial.Normalize();
                mb.QuadW(st.wall, a, b, c, d, radial);
                if (!detail) continue;
                float wide = Vector3.Distance(a, b);
                var face = new WallPlane(a, (b - a) / wide, radial);
                float mid = wide * 0.5f, hw = wide * 0.23f, sill = 0.66f, spring = 1.04f;
                Filling(mb, st.dark, face, mid, hw, sill, spring, hw, 0.012f);
                ArchBand(mb, st.trim, face, mid, hw, spring, hw, 0.08f, 0.05f, 5);
                Solid(mb, st.trim, face, mid - hw - 0.08f, mid + hw + 0.08f, sill - 0.08f, sill, 0f, 0.07f);
                Solid(mb, st.trim, face, -0.035f, 0.085f, 0.4f, y1 - y0, 0f, 0.05f, false);
            }
            Lathe(mb, st.trim, foot + Vector3.up * y1, new[] { new Vector2(0f, r - 0.02f), new Vector2(0.03f, r + 0.1f), new Vector2(0.13f, r + 0.13f), new Vector2(0.15f, r + 0.02f), new Vector2(0.2f, r - 0.03f) }, 16);
            // the dome of copper
            const float neck = 0.3f;
            float dr = r - 0.03f, up = dr * 0.95f, dy = y1 + 0.19f, most = Mathf.Acos(neck / dr);
            var dome = new Vector2[10];
            for (int i = 0; i <= 9; i++) { float a = most * i / 9f; dome[i] = new Vector2(Mathf.Sin(a) * up, Mathf.Cos(a) * dr); }
            Lathe(mb, st.dome, foot + Vector3.up * dy, dome, detail ? 20 : 12);
            float crown = dy + Mathf.Sin(most) * up;
            Lathe(mb, st.trim, foot + Vector3.up * crown, new[] { new Vector2(0f, neck + 0.02f), new Vector2(0.05f, neck + 0.06f), new Vector2(0.09f, neck - 0.05f), new Vector2(0.45f, neck - 0.05f), new Vector2(0.49f, neck + 0.06f), new Vector2(0.53f, neck + 0.05f) }, 8);
            Lathe(mb, st.dome, foot + Vector3.up * (crown + 0.53f), new[] { new Vector2(0f, neck + 0.05f), new Vector2(0.14f, neck * 0.82f), new Vector2(0.25f, neck * 0.45f), new Vector2(0.31f, 0.05f), new Vector2(0.34f, 0f) }, 8);
            var tip = foot + Vector3.up * (crown + 0.87f);
            Ball(mb, st.gold, tip + Vector3.up * 0.14f, 0.14f);
            mb.Beam(st.gold, tip, tip + Vector3.up * 0.62f, 0.035f, 0.035f, Vector3.forward);
            if (!detail) return;
            Ball(mb, st.gold, tip + Vector3.up * 0.46f, 0.065f);
            for (int k = 0; k < 4; k++)
            {
                var turn = Quaternion.Euler(0f, k * 90f + 45f, 0f);
                mb.Beam(st.dark, foot + turn * Vector3.forward * (neck - 0.045f) + Vector3.up * (crown + 0.17f), foot + turn * Vector3.forward * (neck - 0.045f) + Vector3.up * (crown + 0.39f), 0.11f, 0.02f, turn * Vector3.forward);
            }
            for (int k = 0; k < 8; k++)
            {
                var turn = Quaternion.Euler(0f, k * 45f, 0f);
                var path = new Vector3[10];
                for (int i = 0; i <= 9; i++) path[i] = foot + turn * Vector3.forward * (dome[i].y + 0.01f) + Vector3.up * (dy + dome[i].x);
                Tube(mb, st.dome, path, i => 0.035f, 5, turn * Vector3.right);
            }
        }
    }
}
