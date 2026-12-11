// Pirati dei Kalewi: what the desert's buildings carry where Prying Eyes has its crosses and its watching eyes, and the
// shipwright's work that turns the cathedral of the island into the upperworks of a ship.
using System.Collections.Generic;
using Material = Godot.Material;
using Ashlar = PryingEyes.Deserto.Ashlar;

namespace DesertPrototype.Facades
{
    public static partial class FloorBuilder
    {
        static Material _flagCloth, _flagBone;

        /// <summary>The black and the bone of the jack.</summary>
        static void JackInks()
        {
            _flagCloth ??= FacadeKit.Plain("bandiera_nera", new Godot.Color(0.025f, 0.025f, 0.028f), 0.08f, 0f);
            _flagBone ??= FacadeKit.Plain("bandiera_ossa", new Godot.Color(0.80f, 0.76f, 0.64f), 0.08f, 0f);
        }

        /// <summary>The skull over its two crossed bones, carved on a wall: 'size' across, its middle at (c, y), 'd' out.</summary>
        static void CarvedJack(MeshBuilder mb, in WallPlane w, float c, float y, float size, float d)
        {
            JackInks();
            var plane = w;
            float s = size / 0.68f;                        // the flag's jack is 0.68 across
            Vector3 At(float x, float up, float proud = 0f) => plane.P(c + x * s, y + up * s, d + proud);
            Vector3 Round(int i) => At(Mathf.Cos((i * 45f + 22.5f) * Mathf.Deg2Rad) * 0.19f, 0.15f + Mathf.Sin((i * 45f + 22.5f) * Mathf.Deg2Rad) * 0.19f);
            mb.QuadW(_flagBone, Round(0), Round(1), Round(2), Round(3), plane.n);
            mb.QuadW(_flagBone, Round(0), Round(3), Round(4), Round(7), plane.n);
            mb.QuadW(_flagBone, Round(4), Round(5), Round(6), Round(7), plane.n);
            mb.QuadW(_flagBone, At(-0.09f, -0.10f), At(0.09f, -0.10f), At(0.10f, 0.01f), At(-0.10f, 0.01f), plane.n);
            foreach (float eye in new[] { -0.07f, 0.07f })
                mb.QuadW(_flagCloth, At(eye - 0.045f, 0.095f, 0.004f), At(eye + 0.045f, 0.095f, 0.004f),
                         At(eye + 0.045f, 0.185f, 0.004f), At(eye - 0.045f, 0.185f, 0.004f), plane.n);
            mb.Beam(_flagBone, At(-0.34f, -0.34f), At(0.34f, -0.12f), 0.065f * s, 0.012f, plane.n);
            mb.Beam(_flagBone, At(-0.34f, -0.12f), At(0.34f, -0.34f), 0.065f * s, 0.012f, plane.n);
        }

        /// <summary>The frame of a square opening: two posts and a lintel of timber where a church has dressed stones; a window has a
        /// gilded board over it and a sill.</summary>
        static void TimberFrame(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float hw, float sill, float top, float depth)
        {
            bool window = sill > 0.01f;
            var timber = window ? st.trim : st.stones[3];
            float foot = window ? sill : 0f;
            Block(mb, timber, w, c - hw - 0.2f, c - hw, foot, top, depth);
            Block(mb, timber, w, c + hw, c + hw + 0.2f, foot, top, depth);
            Block(mb, timber, w, c - hw - 0.24f, c + hw + 0.24f, top, top + 0.24f, depth + 0.015f);
            if (!window) return;
            Block(mb, st.gold, w, c - hw - 0.28f, c + hw + 0.28f, top + 0.255f, top + 0.33f, depth + 0.02f, 0.004f);
            Block(mb, st.stones[3], w, c - hw - 0.26f, c + hw + 0.26f, sill - 0.14f, sill, depth + 0.08f);
        }

        /// <summary>The door of the great cabin, where the portal stood under its pointed gable: square, between two iron-bound posts
        /// under a heavy lintel, a board with the jack over it (the helm of CathedralDetails stands above that) and a lantern post at
        /// each side. 'axis' and 'wall' place what stops a walker.</summary>
        static void ShipPortal(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float hw, float top, float axis, float wall)
        {
            const float Post = 0.45f;
            foreach (int side in new[] { -1, 1 })
            {
                float near = c + side * hw, far = c + side * (hw + Post), left = Mathf.Min(near, far), right = Mathf.Max(near, far);
                Block(mb, st.trim, w, left, right, 0f, top, 0.3f, 0.03f);
                foreach (float y in new[] { 0.4f, top * 0.52f, top - 0.35f })
                {
                    Block(mb, st.metal, w, left - 0.015f, right + 0.015f, y - 0.07f, y + 0.07f, 0.325f, 0.004f);
                    foreach (float x in new[] { left + 0.1f, right - 0.1f }) Ball(mb, st.metal, w.P(x, y, 0.335f), 0.03f);
                }
                cathedralSolids.Add((new Vector3(axis + side * (hw + Post * 0.5f), top * 0.5f, wall - 0.15f), new Vector3(Post, top, 0.3f)));
                Pier(mb, st, axis + side * 3.05f - 0.17f, axis + side * 3.05f + 0.17f, wall - 0.36f, wall, 0f, 4.6f, 1.4f, cathedralSolids);
            }
            float half = hw + Post + 0.25f;
            Block(mb, st.trim, w, c - half, c + half, top, top + 0.42f, 0.38f, 0.03f);
            Block(mb, st.gold, w, c - half, c + half, top + 0.42f, top + 0.49f, 0.4f, 0.004f);
            for (float x = -half + 0.3f; x < half - 0.1f; x += 0.55f) Ball(mb, st.gold, w.P(c + x, top + 0.2f, 0.39f), 0.035f);
            // the black board with the jack
            JackInks();
            Block(mb, _flagCloth, w, c - 1.3f, c + 1.3f, top + 0.49f, top + 1.25f, 0.14f);
            Block(mb, st.gold, w, c - 1.36f, c + 1.36f, top + 1.25f, top + 1.31f, 0.17f, 0.004f);
            foreach (float s in new[] { -1f, 1f })
                Block(mb, st.gold, w, c + s * 1.33f - 0.04f, c + s * 1.33f + 0.04f, top + 0.49f, top + 1.25f, 0.17f, 0.004f);
            CarvedJack(mb, w, c, top + 0.89f, 0.72f, 0.152f);
        }

        /// <summary>Diamond leading over a pane (middle c, y; half sides hw, hh), cut off at its edges, 'd' out of the plane.</summary>
        static void Leading(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float y, float hw, float hh, float d)
        {
            foreach (float way in new[] { -1f, 1f })
                for (float at = -hw - hh; at < hw + hh; at += 0.26f)
                {
                    float p = (-hw - at) * way, q = (hw - at) * way;
                    float t0 = Mathf.Max(-hh, Mathf.Min(p, q)), t1 = Mathf.Min(hh, Mathf.Max(p, q));
                    if (t1 - t0 > 0.05f)
                        mb.Beam(st.metal, w.P(c + at + way * t0, y + t0, d), w.P(c + at + way * t1, y + t1, d), 0.022f, 0.012f, w.n);
                }
        }

        /// <summary>Where a spire had its cross: a pole with the black flag, its skull and crossed bones on both sides.</summary>
        static void Flag(MeshBuilder mb, FacadeStyle st, Vector3 apex)
        {
            JackInks();
            mb.Box(st.metal, apex + Vector3.up * 1.2f, new Vector3(0.08f, 2.4f, 0.08f));
            foreach (float side in new[] { -1f, 1f })
            {
                var face = new Vector3(0f, 0f, side);
                mb.QuadW(_flagCloth, apex + new Vector3(0.04f, 1.30f, 0f), apex + new Vector3(1.60f, 1.40f, 0f),
                         apex + new Vector3(1.52f, 2.30f, 0f), apex + new Vector3(0.04f, 2.38f, 0f), face);
                Vector3 head = apex + new Vector3(0.80f, 1.99f, side * 0.006f);
                Vector3 Round(int i) => head + new Vector3(Mathf.Cos((i * 45f + 22.5f) * Mathf.Deg2Rad), Mathf.Sin((i * 45f + 22.5f) * Mathf.Deg2Rad), 0f) * 0.19f;
                mb.QuadW(_flagBone, Round(0), Round(1), Round(2), Round(3), face);
                mb.QuadW(_flagBone, Round(0), Round(3), Round(4), Round(7), face);
                mb.QuadW(_flagBone, Round(4), Round(5), Round(6), Round(7), face);
                mb.QuadW(_flagBone, head + new Vector3(-0.09f, -0.25f, 0f), head + new Vector3(0.09f, -0.25f, 0f),
                         head + new Vector3(0.10f, -0.14f, 0f), head + new Vector3(-0.10f, -0.14f, 0f), face);
                foreach (float eye in new[] { -0.07f, 0.07f })
                {
                    Vector3 at = head + new Vector3(eye, -0.01f, side * 0.003f);
                    mb.QuadW(_flagCloth, at + new Vector3(-0.045f, -0.045f, 0f), at + new Vector3(0.045f, -0.045f, 0f),
                             at + new Vector3(0.045f, 0.045f, 0f), at + new Vector3(-0.045f, 0.045f, 0f), face);
                }
                Vector3 low = head + new Vector3(0f, -0.38f, 0f);
                mb.Beam(_flagBone, low + new Vector3(-0.34f, -0.11f, 0f), low + new Vector3(0.34f, 0.11f, 0f), 0.065f, 0.006f, face);
                mb.Beam(_flagBone, low + new Vector3(-0.34f, 0.11f, 0f), low + new Vector3(0.34f, -0.11f, 0f), 0.065f, 0.006f, face);
            }
        }

        static Material _wheelOak;

        /// <summary>The pale oak of the great helm on the front, light enough to stand out on the walnut.</summary>
        static Material WheelOak() => _wheelOak ??= FacadeKit.Tinted("legno_scafo", new Godot.Color(4.6f, 3.4f, 2.1f), "timone");

        /// <summary>A ship's wheel in relief on a wall, its handles reaching 1.42 r from the middle: the rim banded and eight
        /// spokes (none upright or level, so that it never reads as a cross), the hub and the knob of each handle.</summary>
        static void ShipWheel(MeshBuilder mb, Material wheel, Material hub, in WallPlane p, float c, float y, float r, float d)
        {
            const int Sides = 16;
            for (int i = 0; i < Sides; i++)
            {
                float a = i * 2f * Mathf.PI / Sides, b = (i + 1) * 2f * Mathf.PI / Sides;
                Vector3 from = p.P(c + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r, d), to = p.P(c + Mathf.Cos(b) * r, y + Mathf.Sin(b) * r, d);
                mb.Beam(wheel, from, to, r * 0.17f, 0.05f, p.n);
                mb.Beam(hub, from + p.n * 0.03f, to + p.n * 0.03f, r * 0.04f, 0.012f, p.n);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = (i + 0.5f) * Mathf.PI / 4f, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                mb.Beam(wheel, p.P(c, y, d), p.P(c + cos * r * 1.18f, y + sin * r * 1.18f, d), r * 0.09f, 0.04f, p.n);
                mb.Beam(wheel, p.P(c + cos * r * 1.16f, y + sin * r * 1.16f, d), p.P(c + cos * r * 1.42f, y + sin * r * 1.42f, d), r * 0.17f, 0.055f, p.n);
                Disc(mb, hub, p, c + cos * r * 1.42f, y + sin * r * 1.42f, r * 0.085f, d + 0.03f, 8);
            }
            Disc(mb, hub, p, c, y, r * 0.22f, d + 0.04f, 12);
        }

        /// <summary>The carpentry inside the island-ship: posts and a lintel round every doorway and window, and the beams of the deck
        /// overhead, across each room. The walls are the shell's, 0.24 thick on the lines of the plan (RoomPlanMeshBuilder).</summary>
        internal static void ShipInterior(PryingEyes.Proc.Plan plan, MeshBuilder mb)
        {
            var st = FacadeKit.Cathedral();
            var timber = st.stones[1];
            const float Skin = 0.12f;
            foreach (var o in plan.openings)
            {
                float line = M(o.line), c = M(o.center), hw = o.width * 0.05f;
                foreach (int id in new[] { o.a, o.b })
                {
                    if (id < 0 || o.oneSided && id != o.a) continue;
                    var r = plan.rooms[id];
                    if (r.Open) continue;
                    float side = Mathf.Sign(M(o.alongX ? r.z0 + r.z1 : r.x0 + r.x1) * 0.5f - line);
                    var n = o.alongX ? new Vector3(0f, 0f, side) : new Vector3(side, 0f, 0f);
                    var face = o.alongX ? new Vector3(0f, 0f, line + side * Skin) : new Vector3(line + side * Skin, 0f, 0f);
                    var w = new WallPlane(face, o.alongX ? Vector3.right : Vector3.forward, n);
                    float top = Mathf.Min(o.top, r.wallH - 0.35f), foot = o.sill > 0.01f ? o.sill : 0f;
                    Block(mb, timber, w, c - hw - 0.22f, c - hw, foot, top, 0.07f);
                    Block(mb, timber, w, c + hw, c + hw + 0.22f, foot, top, 0.07f);
                    Block(mb, timber, w, c - hw - 0.3f, c + hw + 0.3f, top, top + 0.3f, 0.1f);
                    if (foot > 0f) Block(mb, timber, w, c - hw - 0.28f, c + hw + 0.28f, foot - 0.14f, foot, 0.15f);
                }
            }
            foreach (var r in plan.rooms)
            {
                if (r.Open || r.ruined || r.noCeil) continue;
                float x0 = M(r.x0) + Skin, x1 = M(r.x1) - Skin, z0 = M(r.z0) + Skin, z1 = M(r.z1) - Skin;
                bool deep = z1 - z0 > x1 - x0;            // the beams cross the longer way
                float from = deep ? z0 : x0, to = deep ? z1 : x1, y = r.wallH - 0.15f;
                int bays = Mathf.Max(2, Mathf.RoundToInt((to - from) / 3f));
                for (int i = 1; i < bays; i++)
                {
                    float at = Mathf.Lerp(from, to, i / (float)bays);
                    Vector3 a = deep ? new Vector3(x0, y, at) : new Vector3(at, y, z0), b = deep ? new Vector3(x1, y, at) : new Vector3(at, y, z1);
                    mb.Beam(st.stones[3], a, b, 0.24f, 0.3f, Vector3.up);
                }
            }
        }

        /// <summary>The courses laid for stone become boards: the stones of a course that meet end to end are joined into
        /// one of two to four metres, flush with its neighbours. The corner stones stay long and short, like dovetails.</summary>
        static void Planks(List<Ashlar.Stone> stones)
        {
            int kept = 0;
            bool open = false;      // the last board kept can still grow
            for (int i = 0; i < stones.Count; i++)
            {
                var s = stones[i];
                bool quoin = s.depth >= Ashlar.QuoinDepth - 1e-4f;
                if (open && !quoin)
                {
                    var p = stones[kept - 1];
                    var end = p.columns[p.columns.Count - 1];
                    var start = s.columns[0];
                    float most = 1.7f + 2.4f * Ashlar.Hash(p.course, Mathf.RoundToInt(p.U0 * 10f), 41);
                    if (p.course == s.course && !p.arrisEnd && !s.arrisStart && Mathf.Abs(end.u - start.u) < 0.003f
                        && Mathf.Abs(end.lo - start.lo) < 0.004f && Mathf.Abs(end.hi - start.hi) < 0.004f && p.U1 - p.U0 < most)
                    {
                        for (int k = 1; k < s.columns.Count; k++) p.columns.Add(s.columns[k]);
                        p.gapEnd = s.gapEnd;
                        p.arrisEnd = s.arrisEnd;
                        continue;
                    }
                }
                // the corner stones stand just proud of the filling behind their joints (CornerPost), not like blocks
                s.depth = quoin ? Ashlar.QuoinDepth - 0.005f : 0.022f + 0.008f * Ashlar.Hash(s.course, 3, 9);
                s.tilt = 0f;
                s.bevel = 0.005f;
                stones[kept++] = s;
                open = !quoin;
            }
            stones.RemoveRange(kept, stones.Count - kept);
        }

        /// <summary>A gun port where a blind window was: the dark of the port in its red frame, the lid swung up and out,
        /// the muzzle run out.</summary>
        static void GunPort(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float y)
        {
            const float hw = 0.34f, hh = 0.30f;
            mb.QuadW(st.dark, w.P(c - hw, y - hh, 0.045f), w.P(c + hw, y - hh, 0.045f), w.P(c + hw, y + hh, 0.045f), w.P(c - hw, y + hh, 0.045f), w.n);
            foreach (float s in new[] { -1f, 1f })
            {
                mb.Beam(st.trim, w.P(c + s * (hw + 0.05f), y - hh - 0.1f, 0.05f), w.P(c + s * (hw + 0.05f), y + hh + 0.1f, 0.05f), 0.1f, 0.1f, w.n);
                mb.Beam(st.trim, w.P(c - hw, y + s * (hh + 0.05f), 0.05f), w.P(c + hw, y + s * (hh + 0.05f), 0.05f), 0.1f, 0.1f, w.n);
            }
            var bore = w.P(c, y - 0.03f);
            Vector3 along = w.u, out_ = w.n;
            const int Faces = 10;
            Vector3 Rim(int i, float r, float d)
            {
                float a = i * 2f * Mathf.PI / Faces;
                return bore + (along * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * r + out_ * d;
            }
            void Band(float r0, float d0, float r1, float d1)
            {
                for (int i = 0; i < Faces; i++)
                    mb.QuadW(st.metal, Rim(i, r0, d0), Rim(i + 1, r0, d0), Rim(i + 1, r1, d1), Rim(i, r1, d1), Rim(i, 1f, 0f) + Rim(i + 1, 1f, 0f) - bore * 2f + out_ * 0.2f);
            }
            Band(0.125f, 0.04f, 0.1f, 0.34f);
            Band(0.1f, 0.34f, 0.13f, 0.37f);
            Band(0.13f, 0.37f, 0.13f, 0.43f);
            for (int i = 0; i < Faces; i++)
            {
                mb.QuadW(st.metal, Rim(i, 0.13f, 0.43f), Rim(i + 1, 0.13f, 0.43f), Rim(i + 1, 0.065f, 0.43f), Rim(i, 0.065f, 0.43f), out_);
                Tri(mb, st.dark, bore + out_ * 0.425f, Rim(i, 0.065f, 0.425f), Rim(i + 1, 0.065f, 0.425f), out_);
            }
            Vector3 hinge = w.P(c, y + hh + 0.09f, 0.1f), swing = (out_ * 0.82f + Vector3.up * 0.57f).normalized;
            Vector3 under = Vector3.Cross(along, swing).normalized;
            if (under.y > 0f) under = -under;
            mb.Beam(st.stones[3], hinge, hinge + swing * 0.62f, hw * 2f + 0.14f, 0.05f, under);
            mb.Beam(st.trim, hinge + swing * 0.04f + under * 0.032f, hinge + swing * 0.58f + under * 0.032f, hw * 2f + 0.04f, 0.015f, under);
            foreach (float s in new[] { -0.22f, 0.22f })
                mb.Beam(st.metal, hinge + along * s - under * 0.03f, hinge + along * s + swing * 0.5f - under * 0.03f, 0.05f, 0.012f, under);
        }

        /// <summary>A window of the stern cabin: three lights of diamond panes in a red frame, a gilded board over it and a
        /// sill on brackets under it. (Round ports in twos and threes looked like eyes.)</summary>
        static void SternWindow(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float y, float wide, float high)
        {
            float hw = wide * 0.5f, hh = high * 0.5f;
            mb.QuadW(st.glass, w.P(c - hw, y - hh, 0.04f), w.P(c + hw, y - hh, 0.04f), w.P(c + hw, y + hh, 0.04f), w.P(c - hw, y + hh, 0.04f), w.n);
            Leading(mb, st, w, c, y, hw, hh, 0.05f);
            foreach (float x in new[] { -hw - 0.06f, -hw / 3f, hw / 3f, hw + 0.06f })
                mb.Beam(st.trim, w.P(c + x, y - hh - 0.1f, 0.07f), w.P(c + x, y + hh + 0.1f, 0.07f), 0.12f, 0.1f, w.n);
            foreach (float s in new[] { -1f, 1f })
                mb.Beam(st.trim, w.P(c - hw, y + s * (hh + 0.05f), 0.072f), w.P(c + hw, y + s * (hh + 0.05f), 0.072f), 0.1f, 0.1f, w.n);
            mb.Beam(st.gold, w.P(c - hw - 0.14f, y + hh + 0.17f, 0.09f), w.P(c + hw + 0.14f, y + hh + 0.17f, 0.09f), 0.09f, 0.08f, w.n);
            mb.Beam(st.stones[3], w.P(c - hw - 0.18f, y - hh - 0.14f, 0.13f), w.P(c + hw + 0.18f, y - hh - 0.14f, 0.13f), 0.09f, 0.26f, w.n);
            foreach (float s in new[] { -1f, 1f })
                mb.Beam(st.stones[3], w.P(c + s * hw * 0.8f, y - hh - 0.18f, 0.19f), w.P(c + s * hw * 0.8f, y - hh - 0.42f, 0.03f), 0.08f, 0.07f, w.n);
        }

        /// <summary>A lantern on its post, where a pinnacle stood. 'foot' is the middle of its base.</summary>
        static void LanternPost(MeshBuilder mb, FacadeStyle st, Vector3 foot, float side, float shaft, float spire)
        {
            float post = shaft + spire * 0.3f, lamp = Mathf.Clamp(side * 0.85f, 0.2f, 0.44f), half = lamp * 0.34f;
            mb.Box(st.stones[3], foot + Vector3.up * (post * 0.5f), new Vector3(side * 0.42f, post, side * 0.42f), 0f, false, true);
            mb.Box(st.trim, foot + Vector3.up * post, new Vector3(side * 0.66f, 0.07f, side * 0.66f));
            var at = foot + Vector3.up * (post + 0.035f);
            mb.Box(st.gold, at + Vector3.up * 0.02f, new Vector3(lamp * 0.92f, 0.04f, lamp * 0.92f));
            mb.Box(FacadeKit.LanternGlass(), at + Vector3.up * (lamp * 0.52f), new Vector3(half * 1.9f, lamp * 0.96f, half * 1.9f), 0f, false, false);
            foreach (float x in new[] { -half, half })
                foreach (float z in new[] { -half, half })
                    mb.Box(st.metal, at + new Vector3(x, lamp * 0.52f, z), new Vector3(0.028f, lamp * 1.04f, 0.028f));
            Pyramid(mb, st.gold, at + Vector3.up * (lamp * 1.02f), lamp * 0.55f, lamp * 0.5f);
            Ball(mb, st.gold, at + Vector3.up * (lamp * 1.56f), 0.045f);
        }

        /// <summary>A ship's rail from u0 to u1 of a plane: turned balusters under a red handrail.</summary>
        static void Railing(MeshBuilder mb, FacadeStyle st, in WallPlane w, float u0, float u1, float y, float high)
        {
            if (u1 - u0 < 0.1f) return;
            var turned = new[]
            {
                new Vector2(0f, 0.038f), new Vector2(high * 0.14f, 0.028f), new Vector2(high * 0.38f, 0.055f),
                new Vector2(high * 0.76f, 0.024f), new Vector2(high, 0.036f)
            };
            int n = Mathf.Max(1, Mathf.RoundToInt((u1 - u0) / 0.34f));
            for (int i = 0; i <= n; i++) Lathe(mb, st.stones[1], w.P(Mathf.Lerp(u0 + 0.05f, u1 - 0.05f, i / (float)n), y, 0f), turned, 8);
            mb.Beam(st.stones[3], w.P(u0, y + 0.03f), w.P(u1, y + 0.03f), 0.11f, 0.06f, Vector3.up);
            mb.Beam(st.trim, w.P(u0, y + high + 0.04f), w.P(u1, y + high + 0.04f), 0.16f, 0.08f, Vector3.up);
        }

        /// <summary>A square sail hung from its yard's middle 'top', 'across' along the yard, bellying towards 'wind'.</summary>
        internal static void Sail(MeshBuilder mb, Vector3 top, Vector3 across, Vector3 wind, float width, float height, float belly)
        {
            const int N = 12, M2 = 10;
            Vector3 P(int i, int j)
            {
                float s = i / (float)N, t = j / (float)M2;
                float bulge = belly * Mathf.Sin(Mathf.PI * s) * Mathf.Sin(Mathf.PI * (0.1f + t * 0.82f));
                return top + across * (width * (s - 0.5f) * (1f + 0.06f * t)) - Vector3.up * (height * t - 0.12f * t * Mathf.Sin(Mathf.PI * s)) + wind * bulge;
            }
            var cloth = FacadeKit.SailCloth();
            for (int i = 0; i < N; i++)
                for (int j = 0; j < M2; j++)
                {
                    Vector2 U(int a, int b) => new Vector2(a / (float)N, 1f - b / (float)M2);
                    mb.Quad(cloth, P(i, j + 1), P(i + 1, j + 1), P(i + 1, j), P(i, j), U(i, j + 1), U(i + 1, j + 1), U(i + 1, j), U(i, j), wind);
                    Vector3 back = wind * -0.012f;
                    mb.Quad(cloth, P(i, j + 1) + back, P(i + 1, j + 1) + back, P(i + 1, j) + back, P(i, j) + back,
                        U(N - i, j + 1), U(N - i - 1, j + 1), U(N - i - 1, j), U(N - i, j), -wind);
                }
        }

        /// <summary>A mast with its iron bands, a crow's nest, one sail on its yard and the black flag at the head.</summary>
        internal static void ShipMast(MeshBuilder mb, FacadeStyle st, Vector3 foot, float height, float spread, Vector3 wind)
        {
            float Radius(float y) => Mathf.Lerp(0.26f, 0.11f, y / height);
            Lathe(mb, st.stones[3], foot, new[] { new Vector2(0f, Radius(0f)), new Vector2(height * 0.5f, Radius(height * 0.5f)), new Vector2(height, Radius(height)) }, 10);
            for (float y = 1.0f; y < height - 0.6f; y += 1.6f)
                Lathe(mb, st.metal, foot + Vector3.up * y, new[] { new Vector2(0f, Radius(y) + 0.014f), new Vector2(0.08f, Radius(y) + 0.014f) }, 10);
            float nest = height * 0.68f;
            Lathe(mb, st.stones[1], foot + Vector3.up * nest, new[]
            {
                new Vector2(0f, 0.2f), new Vector2(0.02f, 0.62f), new Vector2(0.78f, 0.72f), new Vector2(0.78f, 0.64f), new Vector2(0.1f, 0.56f), new Vector2(0.1f, 0.14f)
            }, 14);
            foreach (float y in new[] { 0.05f, 0.72f })
                Lathe(mb, st.trim, foot + Vector3.up * (nest + y), new[] { new Vector2(0f, 0.65f + y * 0.11f), new Vector2(0.09f, 0.66f + y * 0.11f) }, 14);
            var across = Vector3.Cross(Vector3.up, wind).normalized;
            var yard = foot + Vector3.up * (nest - 0.25f) + wind * 0.28f;
            mb.Beam(st.stones[3], yard - across * (spread * 0.56f), yard + across * (spread * 0.56f), 0.14f, 0.14f, Vector3.up);
            float drop = Mathf.Min(spread / 1.6f, nest - 1.0f);
            Sail(mb, yard + wind * 0.06f - Vector3.up * 0.06f, across, wind, spread, drop, spread * 0.09f);
            foreach (float s in new[] { -1f, 1f })
                mb.Beam(st.metal, foot + Vector3.up * (height * 0.92f), yard + across * (s * spread * 0.55f), 0.025f, 0.025f, wind);
            Flag(mb, st, foot + Vector3.up * (height - 0.2f));
        }
    }
}
