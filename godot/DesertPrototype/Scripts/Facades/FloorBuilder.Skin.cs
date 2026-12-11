// What Unity's FloorBuilder (WallSide, WallCap, OpenCrown) draws of a wall seen from outdoors: the outer face along the
// runs that give onto the open (the mortar or plaster the facades are laid on) and, for a room under the sky, its inner
// face and its crown. The port's own shell draws the insides; its walls are 3 cm thinner than Unity's, so these faces
// stand just in front of them.
using System;
using System.Collections.Generic;
using PryingEyes.Proc;
using Material = Godot.Material;

namespace DesertPrototype.Facades
{
    public static partial class FloorBuilder
    {
        /// <summary>The outer faces of every room of a plan, in the material 'outer' gives each, and the whole walls of the
        /// rooms under the sky, whose boxes (for the physics) go into 'parapets'.</summary>
        internal static void Skins(Plan plan, MeshBuilder mb, Func<Room, Material> outer, List<(Vector3 centre, Vector3 size)> parapets = null)
        {
            foreach (var r in plan.rooms)
            {
                if (r.IsLift) continue;
                var m = outer(r);
                foreach (var s in Sides) WallSkin(mb, plan, r, s, m, parapets);
            }
        }

        static void WallSkin(MeshBuilder mb, Plan plan, Room r, Side s, Material m, List<(Vector3 centre, Vector3 size)> parapets)
        {
            bool ax = Plan.AlongX(s);
            float ix0 = M(r.x0) + TH, ix1 = M(r.x1) - TH, iz0 = M(r.z0) + TH, iz1 = M(r.z1) - TH;
            Vector3 origin, u, facing;
            float len;
            switch (s)
            {
                case Side.S: origin = new Vector3(ix0, 0, iz0); u = Vector3.right; facing = Vector3.forward; len = ix1 - ix0; break;
                case Side.N: origin = new Vector3(ix0, 0, iz1); u = Vector3.right; facing = Vector3.back; len = ix1 - ix0; break;
                case Side.W: origin = new Vector3(ix0, 0, iz0); u = Vector3.forward; facing = Vector3.right; len = iz1 - iz0; break;
                default: origin = new Vector3(ix1, 0, iz0); u = Vector3.forward; facing = Vector3.left; len = iz1 - iz0; break;
            }
            float faceStart = ax ? ix0 : iz0;
            TopFunc(r, ax, len, out var top, out var breaks, (int)s);
            if (r.Open) OpenTop(plan, r, s, faceStart, out top, out breaks);

            var holes = new List<WallHole>();
            foreach (var o in plan.OpeningsOn(r, s))
                holes.Add(new WallHole { c = M(o.center) - faceStart, hw = o.width * 0.05f, o = o });
            foreach (var o in plan.annexDoors)
                if (o.a == r.id && o.alongX == ax && o.line == Plan.Line(r, s))
                    holes.Add(new WallHole { c = M(o.center) - faceStart, hw = o.width * 0.05f, o = o });

            // a room under the sky has no shell of the port's: its inner face is drawn here too
            if (r.Open && len >= 0.01f) mb.WallFace(m, origin, u, facing, len, 0f, top, holes, faceStart, breaks, stacked: plan.hub);

            Vector3 outward = -facing;
            foreach (var seg in plan.Segments(r, s))
            {
                if (seg.other >= 0) continue;
                float sa = M(seg.a0), sb = M(seg.a1);
                Vector3 o2 = ax ? new Vector3(sa, 0, Plan.Line(r, s) * 0.1f) : new Vector3(Plan.Line(r, s) * 0.1f, 0, sa);
                o2 += outward * TH;
                var hs = new List<WallHole>();
                foreach (var h in holes)
                {
                    float c = h.c + faceStart - sa;
                    if (h.o.b < 0 && c - h.hw >= -0.001f && c + h.hw <= sb - sa + 0.001f && !h.o.oneSided) hs.Add(new WallHole { c = c, hw = h.hw, o = h.o });
                }
                float shift = sa - faceStart;
                TopFunc(r, ax, len, out var top0, out var br0, (int)s);
                if (r.Open) OpenTop(plan, r, s, faceStart, out top0, out br0);
                Func<float, float> topShifted = x => top0(x + shift);
                float ext0 = 0f, ext1 = 0f;
                if (!r.Open)
                {
                    Plan.Span(r, s, out int lo, out int hi);
                    if (seg.a0 == lo && ConvexCorner(plan, r, s, true)) ext0 = TH;
                    if (seg.a1 == hi && ConvexCorner(plan, r, s, false)) ext1 = TH;
                }
                Vector3 faceO = o2; float faceLen = sb - sa, faceU = sa; Func<float, float> faceTop = topShifted;
                float[] faceBr = ShiftBreaks(br0, shift, sb - sa);
                var faceHoles = hs;
                if (ext0 > 0f || ext1 > 0f)
                {
                    // at an outward corner the two skins are lengthened by half the wall, to meet on its true edge
                    faceHoles = new List<WallHole>();
                    foreach (var h in hs) faceHoles.Add(new WallHole { c = h.c + ext0, hw = h.hw, o = h.o });
                    float shiftX = shift - ext0;
                    faceO = o2 - u * ext0; faceLen = sb - sa + ext0 + ext1; faceU = sa - ext0;
                    faceTop = x => top0(x + shiftX);
                    faceBr = ShiftBreaks(br0, shiftX, faceLen);
                }
                mb.WallFace(m, faceO, u, outward, faceLen, 0f, faceTop, faceHoles, faceU, faceBr, grooves: !r.Open);
                // a crumbled wall has neither roof nor crown: its top is closed
                if (r.crumble && r.ruined && !r.Open) WallCap(mb, m, faceO, u, outward, faceLen, faceTop, faceBr, faceHoles);
                if (!r.Open) continue;

                // the crown of a parapet, and its physics, leave the openings that reach the ground (the stairs of the desert)
                var cuts = new List<Vector2>();
                foreach (var h in hs) if (h.o.sill < 0.01f) cuts.Add(new Vector2(sa + h.c - h.hw, sa + h.c + h.hw));
                cuts.Sort((p, q) => p.x.CompareTo(q.x));
                float at = sa, line = Plan.Line(r, s) * 0.1f;
                void Stretch(float a, float b)
                {
                    if (b - a <= 0.05f) return;
                    OpenCrown(mb, r, m, ax, line, a, b);
                    if (parapets == null) return;
                    var centre = ax ? new Vector3((a + b) * 0.5f, Parapet * 0.5f, line) : new Vector3(line, Parapet * 0.5f, (a + b) * 0.5f);
                    var size = ax ? new Vector3(b - a, Parapet, TH * 2f) : new Vector3(TH * 2f, Parapet, b - a);
                    parapets.Add((centre, size));
                }
                foreach (var cut in cuts)
                {
                    Stretch(at, cut.x);
                    at = Mathf.Max(at, cut.y);
                }
                Stretch(at, sb);
            }
        }

        /// <summary>The glass of the windows that give onto the open (Unity draws it with each opening, a face each way):
        /// without it a window seen from outdoors is a hole into the room.</summary>
        internal static void Glazing(Plan plan, MeshBuilder mb, bool towered)
        {
            foreach (var o in plan.openings)
            {
                if (o.b != -1 || o.noGlass) continue;
                var room = plan.rooms[o.a];
                bool ax = o.alongX;
                Vector3 nOut = ax ? (room.z1 == o.line ? Vector3.forward : Vector3.back) : (room.x1 == o.line ? Vector3.right : Vector3.left);
                float line = M(o.line);
                Vector3 P(float s, float y) => ax ? new Vector3(s, y, line) : new Vector3(line, y, s);
                var inside = FacadeKit.Window(o.style, o.variant, room.kind == RoomKind.Nartece);
                // the pale glass of a tower's narthex shines like a beacon at night: outwards it is coloured like those above
                var outside = towered ? FacadeKit.Window(o.style, o.variant, false) : inside;
                GlassSheet(mb, inside, o, P, -nOut);
                GlassSheet(mb, outside, o, P, nOut);
            }
        }

        static void GlassSheet(MeshBuilder mb, Material m, Opening o, Func<float, float, Vector3> P, Vector3 facing)
        {
            float sLo = M(o.Lo), sHi = M(o.Hi), w = sHi - sLo, hw = w * 0.5f, c = (sLo + sHi) * 0.5f;
            if (!o.Pointed)
            {
                mb.Quad(m, P(sLo, o.sill), P(sHi, o.sill), P(sHi, o.top), P(sLo, o.top),
                    new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), facing);
                return;
            }
            float height = o.top - o.sill;
            int n = Mathf.Max(8, Mathf.CeilToInt(w / 0.1f));
            for (int i = 0; i < n; i++)
            {
                float s0 = sLo + w * i / n, s1 = sLo + w * (i + 1) / n;
                float y0 = o.Head(s0 - c, hw), y1 = o.Head(s1 - c, hw);
                float u0 = (s0 - sLo) / w, u1 = (s1 - sLo) / w;
                mb.Quad(m, P(s0, o.sill), P(s1, o.sill), P(s1, y1), P(s0, y0),
                    new Vector2(u0, 0), new Vector2(u1, 0), new Vector2(u1, (y1 - o.sill) / height), new Vector2(u0, (y0 - o.sill) / height), facing);
            }
        }

        /// <summary>The broken tops of a crumbled room's walls for the port's own shell, in the order of Side (low z, high z,
        /// low x, high x): the same teeth as the outer faces, a finger lower so that their caps cover it. Null if the
        /// room's walls stand whole.</summary>
        internal static GodotKit.WallTop[] BrokenTops(Room r)
        {
            if (!(r.crumble && r.ruined) || r.Open) return null;
            var tops = new GodotKit.WallTop[Sides.Length];
            foreach (var s in Sides)
            {
                bool ax = Plan.AlongX(s);
                float start = M(ax ? r.x0 : r.z0) + TH, len = M(ax ? r.W : r.D) - 2f * TH;
                Jag(r, len, (int)s, out var top, out var breaks);
                var turns = new List<float> { start, start + len };
                if (breaks != null) foreach (var b in breaks) turns.Add(start + b);
                tops[(int)s] = new GodotKit.WallTop(at => top(at - start) - 0.012f, turns.ToArray());
            }
            return tops;
        }

        static void WallCap(MeshBuilder mb, Material m, Vector3 origin, Vector3 u, Vector3 outward, float len, Func<float, float> top, float[] breaks, List<WallHole> holes)
        {
            var xs = new List<float> { 0f, len };
            if (breaks != null) foreach (var b in breaks) if (b > 0.001f && b < len - 0.001f) xs.Add(b);
            if (holes != null) foreach (var h in holes) { xs.Add(Mathf.Max(0f, h.c - h.hw)); xs.Add(Mathf.Min(len, h.c + h.hw)); }
            xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                float xa = xs[i], xb = xs[i + 1];
                if (xb - xa < 0.01f) continue;
                float mid = (xa + xb) * 0.5f, ta = top(xa), tb = top(xb);
                if (holes != null)
                    foreach (var h in holes)
                    {
                        if (!(mid > h.c - h.hw && mid < h.c + h.hw)) continue;
                        bool above = !h.o.Gap && ta >= h.o.Head(xa - h.c, h.hw) - 1e-3f && tb >= h.o.Head(xb - h.c, h.hw) - 1e-3f;
                        bool below = ta <= h.o.sill + 1e-3f && tb <= h.o.sill + 1e-3f;
                        if (!above && !below) { xb = xa; }
                        break;
                    }
                if (xb - xa < 0.01f) continue;
                Vector3 pa = origin + u * xa + Vector3.up * ta, pb = origin + u * xb + Vector3.up * tb;
                Vector3 inward = outward * (-2f * TH);
                mb.QuadW(m, pa, pb, pb + inward, pa + inward, Vector3.up);
            }
        }

        /// <summary>The crown of a stretch of parapet on the void: a kerb of stone over the wall and its merlons; the
        /// cathedral's churchyard has its own.</summary>
        static void OpenCrown(MeshBuilder mb, Room r, Material stone, bool alongX, float line, float a, float b)
        {
            if (cathedralStone && r.kind == RoomKind.Sagrato) { CathedralCrown(mb, r, alongX, line, a, b); return; }
            Vector3 P(float s, float y) => alongX ? new Vector3(s, y, line) : new Vector3(line, y, s);
            mb.Beam(stone, P(a, Parapet + 0.05f), P(b, Parapet + 0.05f), TH * 2f + 0.14f, 0.10f, Vector3.up);
            int n = Mathf.Max(1, Mathf.FloorToInt((b - a) / 1.3f));
            float step = (b - a) / n;
            for (int i = 0; i < n; i++)
            {
                float c = a + step * (i + 0.5f);
                Vector3 size = alongX ? new Vector3(0.55f, 0.45f, TH * 2f + 0.06f) : new Vector3(TH * 2f + 0.06f, 0.45f, 0.55f);
                mb.Box(stone, P(c, Parapet + 0.10f + 0.225f), size);
            }
        }

        // ------------------------------------------------------------------ the desert cathedral
        /// <summary>The cathedral of the desert seen from outside, as Unity builds it: the mortar, the stones laid block by
        /// block, windows, buttresses and roofs, the front on the churchyard, its parapet and the corner turrets. The boxes
        /// that stop a walker go into 'solids' (piers, jambs, parapet, turrets); 'roof' collects the roofs one can stand on.</summary>
        internal static void CathedralOutside(Plan plan, MeshBuilder mb, List<(Vector3 centre, Vector3 size)> solids, MeshBuilder roof)
        {
            cathedralSolids.Clear();
            FacadeTower = null;
            FacadeDrift = false;
            var stone = FacadeKit.Cathedral();
            Skins(plan, mb, _ => stone.wall, solids);
            FacadeBuild(plan, 0f, 0, true, false, false, true, mb, null, 0, int.MaxValue, false, roof);
            CathedralDetails(plan, mb);
            CathedralTurrets(plan, mb, solids);
            solids.AddRange(cathedralSolids);
        }

        // ------------------------------------------------------------------ from Unity's FloorBuilder.Cathedral.cs
        static Material paveDark, paveInside;

        /// <summary>The great sculpted eye in the tympanum of the portal, and the strip of paving that leads from the gate
        /// (forking round the well) to the altar.</summary>
        static void CathedralDetails(Plan plan, MeshBuilder mb)
        {
            paveDark ??= FacadeKit.Tinted("mur_pietra", new Godot.Color(0.18f, 0.18f, 0.18f), "scura");          // ShrineKit.StoneDark
            paveInside ??= PryingEyes.Edition.Pirate ? FacadeKit.Cathedral().roofFlat : FacadeKit.Kit("cornice_pietra");
            foreach (var r in plan.rooms)
            {
                if (r.id != HubPlan.Sagrato && r.id != HubPlan.Nartece && r.id != HubPlan.Navata && r.id != HubPlan.Presbiterio) continue;
                float x = M(r.x0 + r.x1) * 0.5f, start = M(r.z0), end = M(r.z1);
                if (r.id == HubPlan.Sagrato)
                {
                    float[] z = { start + 0.55f, start + 3.6f, start + 5.7f, start + 9.6f, start + 12.3f, end };
                    float[] offset = { 0.78f, 0.78f, 2.35f, 2.35f, 0.78f, 0.78f };
                    for (int i = 1; i < z.Length; i++)
                        foreach (int side in new[] { -1, 1 })
                            CathedralPaving(mb, PryingEyes.Edition.Pirate ? paveInside : FacadeKit.Cathedral().trim, x + side * offset[i - 1], x + side * offset[i], z[i - 1], z[i], 0.76f);
                    if (PryingEyes.Edition.Pirate)
                    {
                        // the helm of the island where the great eye looked down, over the door of the great cabin
                        var ship = FacadeKit.Cathedral();
                        var front = new WallPlane(new Vector3(x, 0f, end - TH), Vector3.right, Vector3.back);
                        mb.Beam(ship.stones[3], front.P(0f, EyeAt), front.P(0f, EyeAt, 0.32f), 0.2f, 0.2f, Vector3.up);     // its axle
                        ShipWheel(mb, WheelOak(), ship.gold, front, 0f, EyeAt, 0.9f, 0.34f);
                        // the mainmast, stepped on the deck of the great hall once that deck is laid
                        var hall = plan.rooms[HubPlan.Navata];
                        if (!hall.ruined) ShipMast(mb, ship, new Vector3(x, hall.wallH + 0.14f, M(hall.z0 + hall.z1) * 0.5f), 13f, 8f, Vector3.back);
                    }
                    else SculptedEye(mb, new Vector3(x, EyeAt, end - TH - 0.262f));
                }
                else
                {
                    if (r.id == HubPlan.Presbiterio) end -= 4.8f;          // the altar and its candles keep the plain stone
                    CathedralPaving(mb, paveInside, x, x, start, end, 1.54f);
                }
            }
        }

        static void CathedralPaving(MeshBuilder mesh, Material stone, float x0, float x1, float z0, float z1, float halfWidth)
        {
            Vector3 P(float offset, float z) => new Vector3(Mathf.Lerp(x0, x1, (z - z0) / (z1 - z0)) + offset, 0.016f, z);
            void Strip(Material material, float left, float right, float from, float to) =>
                mesh.QuadW(material, P(left, from), P(right, from), P(right, to), P(left, to), Vector3.up);
            const float Border = 0.13f, Fillet = 0.027f;
            float edge = halfWidth - Border, field = edge - Fillet;
            Strip(paveDark, -halfWidth, -edge, z0, z1);
            Strip(cathedralBronze, -edge, -field, z0, z1);
            Strip(cathedralBronze, field, edge, z0, z1);
            Strip(paveDark, edge, halfWidth, z0, z1);

            int tiles = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / 2.25f));
            float start = z0;
            for (int i = 0; i < tiles; i++)
            {
                float z = Mathf.Lerp(z0, z1, (i + 0.5f) / tiles);
                float from = z - 0.31f, to = z + 0.31f;
                Strip(stone, -field, field, start, from);
                mesh.QuadW(paveDark, P(0f, from), P(0.28f, z), P(0f, to), P(-0.28f, z), Vector3.up);
                foreach (int side in new[] { -1, 1 })
                {
                    float outside = side * field;
                    mesh.QuadW(stone, P(0f, from), P(outside, from), P(outside, z), P(side * 0.28f, z), Vector3.up);
                    mesh.QuadW(stone, P(side * 0.28f, z), P(outside, z), P(outside, to), P(0f, to), Vector3.up);
                }
                start = to;
            }
            Strip(stone, -field, field, start, z1);
        }
    }
}
