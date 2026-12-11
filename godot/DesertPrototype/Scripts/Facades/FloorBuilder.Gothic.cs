// Translated for the Godot port from the Unity edition's Scripts/Proc/FloorBuilder.Gothic.cs:
// the same drawing, with the few Unity maths types it uses replaced by UnityMath.cs.
using System;
using System.Collections.Generic;
using PryingEyes.Proc;
using Color = Godot.Color;
using Material = Godot.Material;
using Ashlar = PryingEyes.Deserto.Ashlar;

namespace DesertPrototype.Facades
{
    /// <summary>The cathedral of the desert dressed stone by stone, on the walls its plan builds (the courses are drawn by Masonry): the runs of wall with their windows, buttresses, cornices and parapets, the walls above the lower roofs, the
    /// lead vaults and the spire, the churchyard with the front of the church and its portal under the gable, the sculpted eye, the corner turrets and the crown of the churchyard wall. Only the cathedral of the desert (on the flying
    /// island, or on the sand with -noisola): the towers and houses of the desert and the cathedral of the normal game keep their facades.</summary>
    public static partial class FloorBuilder
    {
        /// <summary>What a walker must not cross among the stone of the churchyard (its piers, the jambs of the portal): Build gives them colliders.</summary>
        static readonly List<(Vector3 centre, Vector3 size)> cathedralSolids = new List<(Vector3, Vector3)>();
        static Material cathedralPupil;

        /// <summary>The great eye on the gable of the portal: the height of its middle, its half width, and how far its lids reach above and below.</summary>
        const float EyeAt = 6.15f, EyeWide = 1.15f, EyeHigh = 0.62f, EyeLow = 0.52f;

        static readonly Vector2[] ParapetCoping =
        {
            new Vector2(-0.34f, 0f), new Vector2(0.15f, 0f), new Vector2(0.15f, 0.05f), new Vector2(-0.095f, 0.115f), new Vector2(-0.34f, 0.05f), new Vector2(-0.34f, 0f),
        };
        static readonly Vector2[] GableSection = { new Vector2(-0.22f, -0.02f), new Vector2(0.24f, -0.02f), new Vector2(0.24f, 0.07f), new Vector2(0f, 0.13f), new Vector2(-0.22f, 0.07f) };
        static readonly Vector2[] ScreenSection = { new Vector2(-0.24f, -0.02f), new Vector2(0.24f, -0.02f), new Vector2(0.24f, 0.05f), new Vector2(0f, 0.12f), new Vector2(-0.24f, 0.05f) };
        static readonly Vector2[] CrownSection = { new Vector2(0.19f, 0f), new Vector2(0.19f, 0.07f), new Vector2(0.05f, 0.16f), new Vector2(-0.05f, 0.16f), new Vector2(-0.19f, 0.07f), new Vector2(-0.19f, 0f) };
        static readonly Vector2[] HoodSection = { new Vector2(0f, -0.03f), new Vector2(0.075f, -0.03f), new Vector2(0.10f, 0f), new Vector2(0.075f, 0.03f), new Vector2(0f, 0.03f) };

        // ------------------------------------------------------------------ pieces
        /// <summary>A block of carved stone on a plane, its face 'depth' out of it.</summary>
        static void Block(MeshBuilder mb, Material m, in WallPlane w, float x0, float x1, float y0, float y1, float depth, float bevel = 0.012f)
        {
            if (x1 - x0 < 0.03f || y1 - y0 < 0.03f) return;
            CarvedStone(mb, m, w.P(x0, y0), w.P(x1, y0), w.P(x1, y1), w.P(x0, y1), w.n, depth, bevel);
        }

        /// <summary>A plain box against a plane: x0 to x1 along it, y0 to y1 up, d0 to d1 out of it.</summary>
        static void Chunk(MeshBuilder mb, Material m, in WallPlane w, float x0, float x1, float y0, float y1, float d0, float d1)
        {
            if (x1 - x0 < 0.005f || y1 - y0 < 0.005f || d1 - d0 < 0.005f) return;
            float yaw = Mathf.Atan2(-w.u.z, w.u.x) * Mathf.Rad2Deg;
            mb.Box(m, w.P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (d0 + d1) * 0.5f), new Vector3(x1 - x0, y1 - y0, d1 - d0), yaw);
        }

        /// <summary>A bar of one section along the two halves of a pointed arch (grown outward by 'grow'), d out of the plane.</summary>
        static void ArchBar(MeshBuilder mb, Material m, in WallPlane w, float c, float hw, float spring, float rise, float grow, float d, Vector2[] section, int steps = 9)
        {
            float all = Ashlar.ArchAngle(hw, rise, grow);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 prev = default;
                for (int i = 0; i <= steps; i++)
                {
                    Ashlar.ArchPoint(hw, spring, rise, grow, all * i / steps, side, out float dx, out float y);
                    var p = w.P(c + dx, y, d);
                    if (i > 0) Bar(mb, m, prev, p, w.n, section, i == 1 || i == steps);
                    prev = p;
                }
            }
        }

        /// <summary>The hole an opening leaves in the courses, wider than it by a margin for its surround (riseFactor 0: a flat head under a lintel).</summary>
        static Ashlar.Hole Around(float c, float hw, float sill, float top, float riseFactor, float margin = 0.2f)
        {
            float rise = riseFactor * hw, spring = top - rise;
            Func<float, float> head;
            if (riseFactor > 0f) head = x => Ashlar.ArchHead(x - c, hw, spring, rise, margin);
            else head = x => top + 0.27f;
            return new Ashlar.Hole { u0 = c - hw - margin, u1 = c + hw + margin, lo = x => sill < 0.01f ? -1f : sill - 0.14f, hi = head };
        }

        /// <summary>The dressed stone round an opening: long and short stones up the jambs, voussoirs round the arch under a hood mould with its two stops (or a lintel and a string course over a flat head), and the sill.</summary>
        static void Surround(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float hw, float sill, float top, float riseFactor, float depth)
        {
            bool pointed = riseFactor > 0f;
            if (!pointed && PryingEyes.Edition.Pirate) { TimberFrame(mb, st, w, c, hw, sill, top, depth); return; }
            float rise = riseFactor * hw, spring = pointed ? top - rise : top;
            const float Ring = 0.21f;
            foreach (int side in new[] { -1, 1 })
            {
                float at = Mathf.Max(0f, sill);
                for (int i = side < 0 ? 0 : 1; at < spring - 0.02f; i++)
                {
                    bool longer = i % 2 == 0;
                    float next = at + (longer ? 0.30f : 0.25f);
                    if (spring - next < 0.15f) next = spring;
                    float near = c + side * hw, far = c + side * (hw + (longer ? 0.27f : 0.19f));
                    Block(mb, st.stones[longer ? 1 : 0], w, Mathf.Min(near, far), Mathf.Max(near, far), at + 0.006f, next - 0.006f, depth);
                    at = next;
                }
            }
            if (!pointed)
            {
                Block(mb, st.trim, w, c - hw - 0.24f, c + hw + 0.24f, top + 0.004f, top + 0.23f, depth + 0.015f);
                Mould(mb, st.trim, w, c - hw - 0.3f, c + hw + 0.3f, top + 0.3f, StringProfile);
            }
            else
            {
                const int Voussoirs = 5;
                float inner = Ashlar.ArchAngle(hw, rise, 0f), outer = Ashlar.ArchAngle(hw, rise, Ring);
                var plane = w;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 P(float grow, float a) { Ashlar.ArchPoint(hw, spring, rise, grow, a, side, out float dx, out float y); return plane.P(c + dx, y); }
                    for (int i = 0; i < Voussoirs; i++)
                    {
                        float t0 = i / (float)Voussoirs + 0.007f, t1 = (i + 1f) / Voussoirs - 0.007f;
                        CarvedStone(mb, st.stones[i % 2 == 0 ? 1 : 0], P(0f, t0 * inner), P(0f, t1 * inner), P(Ring, t1 * outer), P(Ring, t0 * outer), plane.n, depth, 0.012f);
                    }
                    float stop = c + side * (hw + Ring + 0.035f);
                    Block(mb, st.trim, w, stop - 0.06f, stop + 0.06f, spring - 0.12f, spring + 0.02f, depth + 0.07f);
                }
                ArchBar(mb, st.trim, w, c, hw, spring, rise, Ring + 0.035f, 0f, HoodSection);
            }
            if (sill > 0.01f) Mould(mb, st.trim, w, c - hw - 0.23f, c + hw + 0.23f, sill, SillProfile);
        }

        /// <summary>The stone bars of a wide pointed window, just inside its reveal: mullions, a pointed head to every light, a round eye above them and a transom or two.</summary>
        static void Tracery(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float hw, float sill, float top, float riseFactor)
        {
            const float d = -0.045f;
            float rise = riseFactor * hw, spring = top - rise;
            int lights = hw >= 1.2f ? 3 : 2;
            float light = 2f * hw / lights, half = light * 0.5f, subRise = half * 1.45f, subSpring = spring - 0.05f;
            var bar = Section(-0.03f, 0.035f, -0.028f, 0.028f);
            for (int i = 1; i < lights; i++) Bar(mb, st.trim, w.P(c - hw + light * i, sill, d), w.P(c - hw + light * i, subSpring + 0.04f, d), w.n, bar);
            for (int i = 0; i < lights; i++) ArchBar(mb, st.trim, w, c - hw + light * (i + 0.5f), half, subSpring, subRise, 0f, d, bar, 7);
            float radius = hw * 0.3f, high = spring + rise * 0.56f;
            var ring = new Vector3[18];
            for (int i = 0; i < ring.Length; i++) { float a = i * 2f * Mathf.PI / ring.Length; ring[i] = w.P(c + radius * Mathf.Cos(a), high + radius * Mathf.Sin(a), d); }
            Tube(mb, st.trim, ring, i => 0.03f, 6, w.n, true);
            for (float y = sill + 1.45f; y < subSpring - 0.6f; y += 1.45f) Bar(mb, st.trim, w.P(c - hw, y, d), w.P(c + hw, y, d), w.n, Section(-0.02f, 0.025f, -0.025f, 0.025f));
        }

        static float BlindRise(float hw, float sill, float top) => Mathf.Min(2.3f * hw, Mathf.Max(1.1f * hw, top - sill - 0.5f));

        static Ashlar.Hole AroundBlind(float c, float hw, float sill, float top) => Around(c, hw, sill, top, BlindRise(hw, sill, top) / hw);

        /// <summary>A blind window: dark leaded glass set in the wall, dressed like the real ones, with a mullion down it.</summary>
        static void BlindLancet(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float hw, float sill, float top)
        {
            float rise = BlindRise(hw, sill, top), spring = top - rise;
            Sheet(mb, st.glass, w, 0.008f, c - hw, c + hw, x => sill, x => Ashlar.ArchHead(x - c, hw, spring, rise));
            Surround(mb, st, w, c, hw, sill, top, rise / hw, 0.095f);
            if (hw >= 0.34f) Bar(mb, st.trim, w.P(c, sill, 0.025f), w.P(c, spring + rise * 0.62f, 0.025f), w.n, Section(-0.02f, 0.035f, -0.025f, 0.025f));
        }

        /// <summary>The little gable that crowns a buttress: a pointed face of stone with its two slopes, a roll along the rakes and a ball on the point.</summary>
        static void Gablet(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float y, float half, float depth, float height)
        {
            // a ship's timbers end in a flat cap
            if (PryingEyes.Edition.Pirate) { Block(mb, st.trim, w, c - half - 0.04f, c + half + 0.04f, y, y + 0.12f, depth + 0.04f); return; }
            Vector3 a = w.P(c - half, y, depth), b = w.P(c + half, y, depth), t = w.P(c, y + height, depth);
            Vector3 a0 = w.P(c - half, y), b0 = w.P(c + half, y), t0 = w.P(c, y + height);
            Tri(mb, st.stones[1], a, b, t, w.n);
            mb.QuadW(st.trim, a, t, t0, a0, Vector3.up - w.u);
            mb.QuadW(st.trim, b, t, t0, b0, Vector3.up + w.u);
            var roll = Section(-0.04f, 0.045f, -0.03f, 0.03f);
            Bar(mb, st.trim, a, t, w.n, roll);
            Bar(mb, st.trim, t, b, w.n, roll);
            Ball(mb, st.trim, t + Vector3.up * 0.08f, 0.07f);
        }

        /// <summary>One stage of a buttress or of a strip against a wall: a core of mortar faced on three sides with courses, quoined at its two corners, with the plinth at the foot when it stands on the ground.</summary>
        static void Stage(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float wide, float deep, float y0, float y1, float plinth)
        {
            float x0 = c - wide * 0.5f, x1 = c + wide * 0.5f;
            Chunk(mb, st.wall, w, x0, x1, y0, y1, 0f, deep);
            float from = y0 < 0.01f ? plinth + 0.02f : y0;
            var front = new WallPlane(w.P(x0, 0f, deep), w.u, w.n);
            var left = new WallPlane(w.P(x0, 0f), w.n, -w.u);
            var right = new WallPlane(w.P(x1, 0f, deep), -w.n, w.u);
            Masonry(mb, st, front, wide, x => from, x => y1, null, null, true, true, true);
            Masonry(mb, st, left, deep, x => from, x => y1, null, null, false, true, false);
            Masonry(mb, st, right, deep, x => from, x => y1, null, null, true, false, false);
            if (y0 >= 0.01f) return;
            var profile = PlinthProfile(plinth, 0.1f);
            Mould(mb, st.plinth, front, 0f, wide, 0f, profile, true, true);
            Mould(mb, st.plinth, left, 0f, deep, 0f, profile, false, true);
            Mould(mb, st.plinth, right, 0f, deep, 0f, profile, true, false);
        }

        /// <summary>The sloped stone where a buttress steps back, from the depth below to the depth above.</summary>
        static void Weathering(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float wide, float y, float below, float above)
        {
            float lip = 0.07f, rise = lip + (below - above) * 1.15f;
            Mould(mb, st.trim, w, c - wide * 0.5f - 0.03f, c + wide * 0.5f + 0.03f, y,
                  new[] { new Vector2(0f, 0f), new Vector2(below + 0.035f, 0f), new Vector2(below + 0.035f, lip), new Vector2(above, rise), new Vector2(0f, rise) });
        }

        /// <summary>A buttress in two stages, with a weathered set-off between them and a little gable on top.</summary>
        static void Buttress(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float ph)
        {
            float h = Mathf.Max(1.2f, ph - 0.7f);
            float low = h > 4.5f ? 0.52f * h : 0.62f * h, high = Mathf.Max(low + 0.4f, h - 0.45f);
            Stage(mb, st, w, c, 0.56f, 0.50f, 0f, low, st.plinthH);
            Stage(mb, st, w, c, 0.46f, 0.31f, low, high, st.plinthH);
            Weathering(mb, st, w, c, 0.56f, low, 0.50f, 0.31f);
            Gablet(mb, st, w, c, high, 0.26f, 0.34f, 0.36f);
        }

        static IEnumerable<(WallPlane plane, float len, bool primary)> Faces(float x0, float x1, float z0, float z1)
        {
            yield return (new WallPlane(new Vector3(x0, 0f, z0), Vector3.right, Vector3.back), x1 - x0, true);
            yield return (new WallPlane(new Vector3(x1, 0f, z1), Vector3.left, Vector3.forward), x1 - x0, true);
            yield return (new WallPlane(new Vector3(x0, 0f, z1), Vector3.back, Vector3.left), z1 - z0, false);
            yield return (new WallPlane(new Vector3(x1, 0f, z0), Vector3.forward, Vector3.right), z1 - z0, false);
        }

        /// <summary>A free-standing pier of masonry (x0..x1, z0..z1) from y0 to y1, with its base, a necking under the top and a pinnacle if asked.</summary>
        static void Pier(MeshBuilder mb, FacadeStyle st, float x0, float x1, float z0, float z1, float y0, float y1, float pinnacle, List<(Vector3, Vector3)> solids)
        {
            if (y1 - y0 < 0.3f) return;
            var centre = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            var size = new Vector3(x1 - x0, y1 - y0, z1 - z0);
            bool based = y0 < 0.01f;
            mb.Box(st.wall, centre, size, 0f, true, !based);
            float from = based ? 0.34f : y0;
            foreach (var (plane, len, primary) in Faces(x0, x1, z0, z1))
            {
                Masonry(mb, st, plane, len, u => from, u => y1, null, null, true, true, primary);
                if (based) Mould(mb, st.plinth, plane, 0f, len, 0f, PlinthProfile(0.32f, 0.07f), true, true);
                Mould(mb, st.trim, plane, 0f, len, y1, StringProfile, true, true);
            }
            float lid = y1 + 0.09f;
            mb.QuadW(st.trim, new Vector3(x0, lid, z0), new Vector3(x0, lid, z1), new Vector3(x1, lid, z1), new Vector3(x1, lid, z0), Vector3.up);
            if (pinnacle > 0f) Pinnacle(mb, st, new Vector3(centre.x, lid, centre.z), Mathf.Min(size.x, size.z) * 0.7f, pinnacle * 0.38f, pinnacle * 0.62f);
            solids?.Add((centre, size));
        }

        /// <summary>The parapet of a flat edge: a wall of mortar faced with courses above the cornice, and its coping.</summary>
        static void ParapetWall(MeshBuilder mb, FacadeStyle st, in WallPlane w, float len, float y, bool corner0, bool corner1, bool primary)
        {
            if (PryingEyes.Edition.Pirate) { Railing(mb, st, w.Shifted(0f, -0.04f), corner0 ? -0.04f : 0f, len + (corner1 ? 0.04f : 0f), y + 0.04f, 0.66f); return; }
            const float Out = 0.07f;
            float x0 = corner0 ? -Out : 0f, x1 = len + (corner1 ? Out : 0f);
            Chunk(mb, st.wall, w, x0, x1, y - 0.04f, y + 0.69f, InnerFlush, Out);
            var over = w.Shifted(x0, Out);
            Masonry(mb, st, over, x1 - x0, x => y + 0.08f, x => y + 0.69f, null, null, corner0, corner1, primary);
            Mould(mb, st.trim, w, 0f, len, y + 0.69f, ParapetCoping, corner0, corner1);
        }

        /// <summary>The broken top of a ruined wall: stacks of loose stones of different heights.</summary>
        static void RaggedTop(MeshBuilder mb, FacadeStyle st, in WallPlane w, float x0, float x1, float topY, Rng rng)
        {
            for (float x = x0; x < x1 - 0.12f;)
            {
                float next = x + rng.Range(0.45f, 0.95f);
                if (x1 - next < 0.3f) next = x1;
                int courses = rng.Range(0, 5);
                float a = x, b = next;
                for (int j = 0; j < courses && b - a > 0.2f; j++)
                {
                    Chunk(mb, st.stones[rng.Range(0, Ashlar.Tones)], w, a + 0.006f, b - 0.006f, topY + 0.27f * j + (j == 0 ? 0f : 0.006f), topY + 0.27f * (j + 1) - 0.006f, InnerFlush, 0.045f);
                    a += rng.Range(0f, 0.14f); b -= rng.Range(0f, 0.18f);
                }
                x = next;
            }
        }

        /// <summary>One piece of the broken top of the ruined nave (RoomKits.HubNave): loose stones piled 'h' above 'y' on the thickness of the wall whose inner face passes through 'start' and looks towards 'into'.</summary>
        internal static void CathedralCrestPiece(MeshBuilder mb, Vector3 start, Vector3 along, Vector3 into, float len, float y, float h)
        {
            var st = FacadeKit.Cathedral();
            var w = new WallPlane(start - into * (2f * TH), along, -into);      // the plane of the wall's outer face
            var rng = new Rng(unchecked(Mathf.RoundToInt((start.x + start.z * 57f) * 100f) * 31 + 5));
            float a = 0f, b = len, at = y;
            while (h > 0.08f && b - a > 0.2f)
            {
                float high = Mathf.Min(0.27f, h);
                for (float x = a; x < b - 0.1f;)
                {
                    float next = x + rng.Range(0.45f, 0.8f);
                    if (b - next < 0.25f) next = b;
                    Chunk(mb, st.stones[rng.Range(0, Ashlar.Tones)], w, x + 0.006f, next - 0.006f, at, at + high - 0.006f, InnerFlush, 0.045f);
                    x = next;
                }
                at += high; h -= high;
                a += rng.Range(0.05f, 0.35f); b -= rng.Range(0.05f, 0.35f);
            }
        }

        internal static void CathedralCrest(Godot.Node3D room, MeshBuilder mb) => mb.Flush(room, "Coronamento");

        /// <summary>The coping along the top of a gable or of the end of a vault, with a pinnacle on its point.</summary>
        static void GableCoping(MeshBuilder mb, FacadeStyle st, in WallPlane w, float len, Func<float, float> top, float[] breaks)
        {
            var xs = new List<float> { 0f };
            if (breaks != null) xs.AddRange(breaks);
            xs.Add(len);
            int high = 0;
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                Bar(mb, st.trim, w.P(xs[i], top(xs[i]) + 0.02f, -0.1f), w.P(xs[i + 1], top(xs[i + 1]) + 0.02f, -0.1f), w.n, GableSection, i == 0 || i + 2 == xs.Count);
                if (top(xs[i + 1]) > top(xs[high]) + 0.001f) high = i + 1;
            }
            if (high > 0 && high < xs.Count - 1) Pinnacle(mb, st, w.P(xs[high], top(xs[high]) + 0.08f, -0.1f), 0.26f, 0.35f, 0.55f);
        }

        // ------------------------------------------------------------------ the walls
        /// <summary>A run of wall of the cathedral onto the open: plinth, courses with their quoins, the windows dressed and traceried, buttresses with blind lancets between them, and on top the cornice on its corbels and the parapet, or
        /// the coping of a gable, or the broken stones of a ruin.</summary>
        static void CathedralRun(Plan plan, Room r, Side s, Seg seg, in Run w, FacadeStyle st, bool roofed, bool crumble, MeshBuilder mb)
        {
            var rng = new Rng(unchecked(r.seed * 131 + (int)s * 977 + seg.a0 * 3 + 11));
            var run = w;
            float len = w.len, topY = w.top(0f);
            bool flat = w.breaks == null && Mathf.Abs(topY - w.top(len)) < 0.01f && !crumble;
            Plan.Span(r, s, out int lo, out int hi);
            bool corner0 = seg.a0 == lo && ConvexCorner(plan, r, s, true), corner1 = seg.a1 == hi && ConvexCorner(plan, r, s, false);
            float e0 = corner0 ? TH : 0f, total = len + e0 + (corner1 ? TH : 0f);
            var skin = new WallPlane(w.o, w.u, w.n);                    // x as in the run of the plan
            var face = new WallPlane(w.o - w.u * e0, w.u, w.n);         // the same wall from its true corner: x + e0
            Func<float, float> top = x => run.top(Mathf.Clamp(x - e0, 0f, run.len));

            var holes = new List<Ashlar.Hole>(); var cuts = new List<Vector2>(); var doors = new List<Vector2>(); var openings = new List<Opening>();
            foreach (var o in plan.OpeningsOn(r, s))
            {
                if (o.b >= 0 || o.oneSided) continue;
                float c = M(o.center) - w.sa, hw = o.width * 0.05f;
                if (c - hw < -0.001f || c + hw > len + 0.001f) continue;
                cuts.Add(new Vector2(c - hw - 0.3f, c + hw + 0.3f));
                holes.Add(Around(c + e0, hw, o.sill, o.top, o.Pointed ? o.RiseFactor : 0f));
                openings.Add(o);
                if (o.sill < 0.01f) doors.Add(new Vector2(c - hw + e0, c + hw + e0));
            }
            doors.Sort((p, q) => p.x.CompareTo(q.x));

            // where the buttresses stand (x, height), and the blind windows in the bays between them
            var piers = new List<Vector2>();
            if (st.buttresses && r.church && topY > 3f)
            {
                float most = flat ? topY - 0.02f : topY;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 4.5f));
                for (int i = 0; i <= n; i++)
                {
                    float c = Mathf.Clamp(len * i / n, 0.35f, len - 0.35f);
                    if (Overlaps(cuts, c, 0.5f)) continue;
                    float ph = PillarTop(w, crumble, most, c - 0.6f, c + 0.6f);
                    if (ph >= 1.3f) piers.Add(new Vector2(c, ph));
                }
            }
            var blinds = new List<(float c, float sill, float head)>();
            void Tier(float c, float sill, float head)
            {
                if (head - sill < 1.6f) return;
                blinds.Add((c, sill, head));
                if (!PryingEyes.Edition.Pirate) holes.Add(AroundBlind(c + e0, 0.42f, sill, head));
            }
            if (st.blind && !crumble)
            {
                float from = 0f;
                for (int i = 0; i <= piers.Count; i++)
                {
                    float wide = (i < piers.Count ? piers[i].x - 0.36f : len) - from;
                    if (wide >= 1.5f)
                    {
                        int count = wide < 5f ? 1 : 2;
                        for (int k = 1; k <= count; k++)
                        {
                            float c = from + wide * k / (count + 1f);
                            if (Overlaps(cuts, c, 0.72f)) continue;
                            float under = MinTop(w, c - 0.7f, c + 0.7f);
                            Tier(c, 1.9f, Mathf.Min(4.8f, under - 1.0f));
                            if (under >= 11.5f) Tier(c, 6.4f, 10.2f);
                            if (under >= 16.5f) Tier(c, 12.2f, 15.4f);
                        }
                    }
                    if (i < piers.Count) from = piers[i].x + 0.36f;
                }
            }

            float[] breaks = ShiftBreaks(w.breaks, -e0, total);
            float foot = st.plinthH + 0.02f;
            Masonry(mb, st, face, total, x => foot, top, breaks, holes, corner0, corner1, Plan.AlongX(s));

            var plinth = PlinthProfile(st.plinthH);
            float at = 0f;
            foreach (var d in doors)
            {
                if (d.x - 0.2f > at + 0.05f) MouldRun(mb, st.plinth, face, at, d.x - 0.2f, 0f, plinth, corner0 && at == 0f, false, rng);
                Chunk(mb, st.trim, face, d.x - 0.25f, d.y + 0.25f, 0f, 0.12f, 0f, 0.85f);       // the threshold
                at = d.y + 0.2f;
            }
            if (total > at + 0.05f) MouldRun(mb, st.plinth, face, at, total, 0f, plinth, corner0 && at == 0f, corner1, rng);

            var skip = new List<Vector2>();         // no corbels where the arch of a window reaches up to the cornice
            foreach (var o in openings)
            {
                float c = M(o.center) - w.sa + e0, hw = o.width * 0.05f, factor = o.Pointed ? o.RiseFactor : 0f;
                Surround(mb, st, face, c, hw, o.sill, o.top, factor, 0.085f);
                if (o.Pointed && hw >= 0.55f && o.sill > 0.01f && !PryingEyes.Edition.Pirate) Tracery(mb, st, face, c, hw, o.sill, o.top, factor);
                if (o.top + 0.35f > topY - 0.5f) skip.Add(new Vector2(c - hw - 0.3f, c + hw + 0.3f));
            }
            foreach (var b in blinds)
                if (PryingEyes.Edition.Pirate) GunPort(mb, st, face, b.c + e0, b.sill + 0.55f);
                else BlindLancet(mb, st, face, b.c + e0, 0.42f, b.sill, b.head);
            foreach (var p in piers) Buttress(mb, st, skin, p.x, p.y);

            if (flat && roofed)
            {
                MouldRun(mb, st.trim, face, 0f, total, topY + 0.02f, CorniceProfile, corner0, corner1, rng);
                Corbels(mb, st.stones[1], face, 0.02f, total - 0.02f, topY - 0.28f, skip);
                if (r.kind != RoomKind.Campanile) ParapetWall(mb, st, face, total, topY, corner0, corner1, Plan.AlongX(s));        // the tower has its spire on the cornice
            }
            else if (flat) RaggedTop(mb, st, face, 0f, total, topY, rng);
            else if (!crumble) GableCoping(mb, st, face, total, top, breaks);
        }

        /// <summary>Above a lower roof, the end of a wall is a corner of the building if the side that meets it there gives onto the open, or onto a roof lower than its own room.</summary>
        static bool UpperCorner(Plan plan, Room r, Side s, bool atStart, out bool open)
        {
            bool alongX = s == Side.S || s == Side.N;
            Side perp = alongX ? (atStart ? Side.W : Side.E) : (atStart ? Side.S : Side.N);
            open = false;
            var segs = plan.Segments(r, perp);
            if (segs.Count == 0) return false;
            var edge = s == Side.S || s == Side.W ? segs[0] : segs[segs.Count - 1];
            if (edge.other < 0) { open = true; return true; }
            var nb = plan.rooms[edge.other];
            return nb.Open || nb.wallH < r.wallH - 0.25f;
        }

        /// <summary>A wall of a taller room above the roof of a lower one: courses with the windows of the clerestory dressed in them, the strips of the nave, cornice or coping. Where it reaches a corner of the building above that roof it
        /// turns with its quoins, and fills the strip of the side that stops short of the corner below.</summary>
        static void CathedralStep(Plan plan, Room r, Side s, Seg seg, in Run w, FacadeStyle st, List<WallHole> windows, Func<float, float> low, float[] lowBreaks, float yMin, MeshBuilder mb)
        {
            var rng = new Rng(unchecked(r.seed * 61 + (int)s * 331 + seg.a0 * 5 + 7));
            var run = w;
            Plan.Span(r, s, out int lo, out int hi);
            bool open0 = false, open1 = false;
            bool corner0 = seg.a0 == lo && UpperCorner(plan, r, s, true, out open0), corner1 = seg.a1 == hi && UpperCorner(plan, r, s, false, out open1);
            float e0 = corner0 ? TH : 0f, total = w.len + e0 + (corner1 ? TH : 0f);
            var face = new WallPlane(w.o - w.u * e0, w.u, w.n);
            Func<float, float> top = x => run.top(Mathf.Clamp(x - e0, 0f, run.len));
            Func<float, float> bottom;
            if (low == null) bottom = x => yMin; else bottom = x => Mathf.Max(yMin, low(Mathf.Clamp(x - e0, 0f, run.len)));
            var all = new List<float>();
            var above = ShiftBreaks(w.breaks, -e0, total); if (above != null) all.AddRange(above);
            var below = ShiftBreaks(lowBreaks, -e0, total); if (below != null) all.AddRange(below);
            float[] breaks = all.Count > 0 ? all.ToArray() : null;
            if (corner0) Sheet(mb, st.wall, face, 0f, 0f, TH, bottom, top);
            if (corner1) Sheet(mb, st.wall, face, 0f, total - TH, total, bottom, top);

            var holes = new List<Ashlar.Hole>();
            var openings = new List<(float c, float hw, float sill, float head, float factor)>();
            foreach (var h in windows)
            {
                float factor = h.o.Pointed ? h.o.RiseFactor : 0f, head = Mathf.Min(h.o.top, w.top(h.c));
                holes.Add(Around(h.c + e0, h.hw, h.o.sill, head, factor));
                openings.Add((h.c + e0, h.hw, h.o.sill, head, factor));
            }
            var blinds = new List<float>(); var strips = new List<float>();
            if (r.id == HubPlan.Navata && s == Side.S)          // a blind lancet on either side of the rose window, above the roof of the narthex
                foreach (float x in new[] { 14.3f, 21.7f })
                {
                    float c = x - w.sa + e0;
                    blinds.Add(c);
                    if (!PryingEyes.Edition.Pirate) holes.Add(AroundBlind(c, 0.42f, 9.0f, 11.9f));
                }
            if (r.id == HubPlan.Navata && (s == Side.W || s == Side.E))     // the strips between the windows of the clerestory, the same on both sides
                for (int i = 0; i <= HubPlan.VetrateZ.Length; i++)
                {
                    float z = i == 0 ? M(HubPlan.VetrateZ[0]) - 3.75f : i == HubPlan.VetrateZ.Length ? M(HubPlan.VetrateZ[i - 1]) + 3.0f : M(HubPlan.VetrateZ[i - 1] + HubPlan.VetrateZ[i]) * 0.5f;
                    float c = z - w.sa + e0;
                    if (c > 0.35f && c < total - 0.35f) strips.Add(c);
                }

            Masonry(mb, st, face, total, bottom, top, breaks, holes, corner0, corner1, Plan.AlongX(s));
            foreach (var o in openings)
            {
                Surround(mb, st, face, o.c, o.hw, o.sill, o.head, o.factor, 0.085f);
                if (o.factor > 0f && o.hw >= 0.55f && !PryingEyes.Edition.Pirate) Tracery(mb, st, face, o.c, o.hw, o.sill, o.head, o.factor);
                // a ship's upper windows are leaded in diamonds, with a post down the middle (the pane stands 6 cm back)
                if (PryingEyes.Edition.Pirate && o.sill > 0.01f)
                {
                    Leading(mb, st, face, o.c, (o.sill + o.head) * 0.5f, o.hw, (o.head - o.sill) * 0.5f, -0.045f);
                    mb.Beam(st.trim, face.P(o.c, o.sill, -0.02f), face.P(o.c, o.head, -0.02f), 0.08f, 0.06f, face.n);
                }
            }
            foreach (float c in blinds)
                if (PryingEyes.Edition.Pirate) GunPort(mb, st, face, c, 10.8f);
                else BlindLancet(mb, st, face, c, 0.42f, 9.0f, 11.9f);
            foreach (float c in strips)
            {
                float y0 = bottom(c), y1 = top(c) - 0.45f;
                if (y1 - y0 < 1.2f) continue;
                Stage(mb, st, face, c, 0.55f, 0.2f, y0, y1, st.plinthH);
                Gablet(mb, st, face, c, y1, 0.275f, 0.23f, 0.34f);
            }

            bool flatTop = w.breaks == null && Mathf.Abs(w.top(0f) - w.top(w.len)) < 0.01f;
            if (flatTop && HasRoof(r))
            {
                float y = w.top(0f);
                MouldRun(mb, st.trim, face, 0f, total, y + 0.02f, CorniceProfile, corner0, corner1, rng);
                Corbels(mb, st.stones[1], face, 0.02f, total - 0.02f, y - 0.28f);
                // the rail of a deck, also where it stands over the lower ones
                if (PryingEyes.Edition.Pirate && r.kind != RoomKind.Campanile)
                    Railing(mb, st, face.Shifted(0f, -0.04f), corner0 ? -0.04f : 0f, total + (corner1 ? 0.04f : 0f), y + 0.04f, 0.66f);
            }
            else if (!flatTop) GableCoping(mb, st, face, total, top, ShiftBreaks(w.breaks, -e0, total));
            // a side that gives onto the open and stops short of the corner: its strip from this roof up
            if (corner0 && open0) CornerStrip(mb, st, r, new WallPlane(face.P(0f, 0f, -TH), face.n, -face.u), bottom(0f), top(0f), false, !Plan.AlongX(s), flatTop);
            if (corner1 && open1) CornerStrip(mb, st, r, new WallPlane(face.P(total, 0f), -face.n, face.u), bottom(total), top(total), true, !Plan.AlongX(s), flatTop);
        }

        static void CornerStrip(MeshBuilder mb, FacadeStyle st, Room r, WallPlane w, float y0, float y1, bool cornerAtStart, bool primary, bool flatTop)
        {
            if (y1 - y0 < 0.3f) return;
            Sheet(mb, st.wall, w, 0f, 0f, TH, x => y0, x => y1);
            Masonry(mb, st, w, TH, x => y0, x => y1, null, null, cornerAtStart, !cornerAtStart, primary);
            if (!flatTop || !HasRoof(r)) return;
            Mould(mb, st.trim, w, 0f, TH, y1 + 0.02f, CorniceProfile, cornerAtStart, !cornerAtStart);
            Chunk(mb, st.wall, w, 0f, TH, y1 - 0.04f, y1 + 0.69f, InnerFlush, 0.07f);
            Mould(mb, st.trim, w, 0f, TH, y1 + 0.69f, ParapetCoping, cornerAtStart, !cornerAtStart);
        }

        // ------------------------------------------------------------------ the roofs
        static void CathedralRoof(Room r, float y0, FacadeStyle st, bool detail, MeshBuilder mb)
        {
            if (r.kind == RoomKind.Campanile) { CathedralSpire(mb, st, r, y0, detail); return; }
            if ((r.ceil == CeilKind.BarrelRound || r.ceil == CeilKind.BarrelPointed) && r.ridgeH - r.wallH > 0.3f)
            {
                VaultRoof(mb, st, r, y0);
                if (detail) LeadRolls(mb, st, r, y0);
                return;
            }
            float x0 = M(r.x0), x1 = M(r.x1), z0 = M(r.z0), z1 = M(r.z1), y = y0 + r.wallH + 0.14f;
            mb.Quad(st.roofFlat, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                    new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0), Vector3.up);
            if (!detail) return;
            for (float x = x0 + 0.9f; x < x1 - 0.4f; x += 0.9f) mb.Beam(st.roofFlat, new Vector3(x, y + 0.015f, z0 + 0.1f), new Vector3(x, y + 0.015f, z1 - 0.1f), 0.05f, 0.035f, Vector3.up);
        }

        /// <summary>The rolls of lead where the sheets of a vault meet, every 62 cm, and the thicker one along the ridge.</summary>
        static void LeadRolls(MeshBuilder mb, FacadeStyle st, Room r, float y0)
        {
            float x0 = M(r.x0), x1 = M(r.x1), z0 = M(r.z0), z1 = M(r.z1);
            bool ax = r.ridgeAlongX, pointed = r.ceil == CeilKind.BarrelPointed;
            float aLo = ax ? x0 : z0, aHi = ax ? x1 : z1, cLo = ax ? z0 : x0, cHi = ax ? z1 : x1;
            float cm = (cLo + cHi) * 0.5f, half = (cHi - cLo) * 0.5f, rise = r.ridgeH - r.wallH, yb = y0 + r.wallH + 0.14f;
            Vector3 P(float a, float c, float y) => ax ? new Vector3(a, y, c) : new Vector3(c, y, a);
            const int Steps = 10;
            for (float a = aLo + 0.31f; a < aHi - 0.2f; a += 0.62f)
                for (int i = 0; i < Steps; i++)
                {
                    float d0 = -half + 2f * half * i / Steps, d1 = -half + 2f * half * (i + 1) / Steps;
                    var nrm = (Slope(d0, half, rise, pointed, ax) + Slope(d1, half, rise, pointed, ax)).normalized;
                    mb.Beam(st.roofFlat, P(a, cm + d0, yb + Arch.Y(d0, half, rise, pointed) + 0.012f), P(a, cm + d1, yb + Arch.Y(d1, half, rise, pointed) + 0.012f), 0.05f, 0.04f, nrm);
                }
            float ridge = yb + Arch.Y(0f, half, rise, pointed) + 0.03f;
            mb.Beam(st.roofFlat, P(aLo, cm, ridge), P(aHi, cm, ridge), 0.14f, 0.1f, Vector3.up);
        }

        /// <summary>The spire of the tower: eight sides of slate between four tall pinnacles.</summary>
        static void CathedralSpire(MeshBuilder mb, FacadeStyle st, Room r, float y0, bool detail)
        {
            float x0 = M(r.x0), x1 = M(r.x1), z0 = M(r.z0), z1 = M(r.z1), y = y0 + r.wallH + 0.1f;
            mb.Quad(st.roofFlat, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                    new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0), Vector3.up);
            var middle = new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f);
            if (PryingEyes.Edition.Pirate) ShipMast(mb, st, middle, 11.5f, 6.4f, Vector3.back);
            else SlateSpire(mb, st, middle, Mathf.Min(x1 - x0, z1 - z0) * 0.5f, 8.5f, detail);
            if (!detail) return;
            foreach (float x in new[] { x0 + 0.05f, x1 - 0.05f })
                foreach (float z in new[] { z0 + 0.05f, z1 - 0.05f })
                    Pinnacle(mb, st, new Vector3(x, y, z), 0.5f, 1.2f, 1.6f);
        }

        // ------------------------------------------------------------------ the churchyard
        static float Rake(float dx) => 8.4f - Mathf.Abs(dx) * 4.85f / 2.9f;

        /// <summary>The stretches of a face of the churchyard that a doorway takes out of its courses.</summary>
        static void Doorways(Plan plan, Room r, Side side, in WallPlane w, float len, List<Ashlar.Hole> holes, List<Vector2> doors)
        {
            float origin = Vector3.Dot(w.o, w.u);
            foreach (var o in plan.OpeningsOn(r, side))
            {
                if (o.b >= 0 || o.sill > 0.01f) continue;
                float c = M(o.center) - origin, hw = o.width * 0.05f;
                if (c + hw < 0f || c - hw > len) continue;
                doors.Add(new Vector2(c - hw, c + hw));
                holes.Add(new Ashlar.Hole { u0 = c - hw - 0.02f, u1 = c + hw + 0.02f, lo = x => -1f, hi = x => 20f });
            }
        }

        static void ChurchyardInside(MeshBuilder mb, FacadeStyle st, Plan plan, Room r, Side side, WallPlane w, float len)
        {
            var holes = new List<Ashlar.Hole>();
            Doorways(plan, r, side, w, len, holes, new List<Vector2>());
            Masonry(mb, st, w, len, x => 0f, x => Parapet, null, holes);
        }

        /// <summary>The outside of a stretch of the churchyard wall. The skin of an open room stops at the corner lines: where the stretch turns a corner, mortar closes the sliver behind the corner stones.</summary>
        static void ChurchyardOutside(MeshBuilder mb, FacadeStyle st, Plan plan, Room r, Side side, WallPlane w, float len, bool corner0, bool corner1, bool primary, Rng rng)
        {
            if (corner0) Sheet(mb, st.wall, w, -0.001f, 0f, TH, x => 0f, x => Parapet);
            if (corner1) Sheet(mb, st.wall, w, -0.001f, len - TH, len, x => 0f, x => Parapet);
            var holes = new List<Ashlar.Hole>(); var doors = new List<Vector2>();
            Doorways(plan, r, side, w, len, holes, doors);
            Masonry(mb, st, w, len, x => 0.47f, x => Parapet, null, holes, corner0, corner1, primary);
            var plinth = PlinthProfile(0.45f, 0.12f);
            doors.Sort((p, q) => p.x.CompareTo(q.x));
            float at = 0f;
            foreach (var d in doors)
            {
                if (d.x > at + 0.05f) MouldRun(mb, st.plinth, w, at, d.x, 0f, plinth, corner0 && at == 0f, false, rng);
                at = d.y;
            }
            if (len > at + 0.05f) MouldRun(mb, st.plinth, w, at, len, 0f, plinth, corner0 && at == 0f, corner1, rng);
        }

        /// <summary>The churchyard: its low wall dressed inside and out, and on the north the front of the church: the screens that rise before the lower roofs with their blind windows and arcades, buttresses, string courses and cornices,
        /// and the portal under its gable.</summary>
        static void CathedralSagrato(Plan plan, MeshBuilder mb)
        {
            var st = FacadeKit.Cathedral();
            var r = plan.rooms[HubPlan.Sagrato];
            Room chapel = plan.rooms[HubPlan.Battistero], narthex = plan.rooms[HubPlan.Nartece], tower = plan.rooms[HubPlan.Campanile];
            float x0 = M(r.x0), x1 = M(r.x1), z0 = M(r.z0), z1 = M(r.z1);
            var rng = new Rng(unchecked(r.seed * 17 + 3));
            ChurchyardInside(mb, st, plan, r, Side.S, new WallPlane(new Vector3(x0 + TH, 0f, z0 + TH), Vector3.right, Vector3.forward), x1 - x0 - 2f * TH);
            ChurchyardInside(mb, st, plan, r, Side.W, new WallPlane(new Vector3(x0 + TH, 0f, z0 + TH), Vector3.forward, Vector3.right), z1 - z0 - 2f * TH);
            ChurchyardInside(mb, st, plan, r, Side.E, new WallPlane(new Vector3(x1 - TH, 0f, z0 + TH), Vector3.forward, Vector3.left), z1 - z0 - 2f * TH);
            ChurchyardOutside(mb, st, plan, r, Side.S, new WallPlane(new Vector3(x0 - TH, 0f, z0 - TH), Vector3.right, Vector3.back), x1 - x0 + 2f * TH, true, true, true, rng);
            ChurchyardOutside(mb, st, plan, r, Side.W, new WallPlane(new Vector3(x0 - TH, 0f, z0 - TH), Vector3.forward, Vector3.left), z1 - z0 + 2f * TH, true, true, false, rng);
            ChurchyardOutside(mb, st, plan, r, Side.E, new WallPlane(new Vector3(x1 + TH, 0f, z0 - TH), Vector3.forward, Vector3.right), z1 - z0 + 2f * TH, true, true, false, rng);
            ChurchyardOutside(mb, st, plan, r, Side.N, new WallPlane(new Vector3(x0 - TH, 0f, z1 + TH), Vector3.right, Vector3.forward), M(chapel.x0) - x0 + TH, true, false, true, rng);
            ChurchyardOutside(mb, st, plan, r, Side.N, new WallPlane(new Vector3(M(tower.x1), 0f, z1 + TH), Vector3.right, Vector3.forward), x1 - M(tower.x1) + TH, false, true, true, rng);

            Opening portal = null;
            foreach (var o in plan.OpeningsOn(r, Side.N)) if (o.b == HubPlan.Nartece) portal = o;
            if (portal == null) return;

            // ---- the front of the church, seen from the churchyard
            float start = x0 + TH, len = x1 - x0 - 2f * TH, wall = z1 - TH;
            var front = new WallPlane(new Vector3(start, 0f, wall), Vector3.right, Vector3.back);
            OpenTop(plan, r, Side.N, start, out var top, out var breaks);
            float axis = M(portal.center), half = portal.width * 0.05f, rise = portal.RiseFactor * half, spring = portal.top - rise;
            float U(float x) => x - start;
            float chapelTop = top(U((M(chapel.x0) + M(chapel.x1)) * 0.5f)), narthexTop = top(U(axis)), towerTop = top(U((M(tower.x0) + M(tower.x1)) * 0.5f));
            bool bell = towerTop > 12f;
            float chapelMid = (M(chapel.x0) + M(chapel.x1)) * 0.5f, towerMid = (M(tower.x0) + M(tower.x1)) * 0.5f;

            bool ship = PryingEyes.Edition.Pirate;
            float jamb = ship ? 0.45f : 0.68f;          // how far the dressing of the door reaches beside it
            float doorTop = portal.top;
            var holes = ship
                ? new List<Ashlar.Hole> { new Ashlar.Hole { u0 = U(axis) - half - 0.02f, u1 = U(axis) + half + 0.02f, lo = u => -1f, hi = u => doorTop + 0.02f } }
                : new List<Ashlar.Hole>
                {
                    new Ashlar.Hole { u0 = U(axis) - half - 0.68f, u1 = U(axis) + half + 0.68f, lo = u => -1f, hi = u => Ashlar.ArchHead(u + start - axis, half, spring, rise, 0.68f) },
                    new Ashlar.Hole { u0 = U(axis) - 2.9f, u1 = U(axis) + 2.9f, lo = u => Mathf.Max(3.55f, Ashlar.ArchHead(u + start - axis, half, spring, rise, 0.68f)), hi = u => Rake(u + start - axis) },
                };
            var blinds = new List<(float x, float sill, float head)> { (chapelMid, 1.6f, 4.8f) };
            if (bell) { blinds.Add((towerMid - 1f, 12.2f, 15.6f)); blinds.Add((towerMid + 1f, 12.2f, 15.6f)); blinds.Add((towerMid, 1.9f, 4.8f)); }
            else blinds.Add((towerMid, 1.6f, 3.6f));
            if (!ship) foreach (var b in blinds) holes.Add(AroundBlind(U(b.x), 0.42f, b.sill, b.head));
            float[] arcades = { axis - 5.15f, axis + 3.65f };
            if (!ship) foreach (float a in arcades) ArcadeHoles(holes, U(a), 3, 0.75f, 0.27f, 4.1f, 5.9f);
            Masonry(mb, st, front, len, u => 0.47f, top, breaks, holes);

            foreach (var b in blinds)
                if (!ship) BlindLancet(mb, st, front, U(b.x), 0.42f, b.sill, b.head);
                else if (b.sill < 3f) GunPort(mb, st, front, U(b.x), b.sill + 0.55f);
            // the windows of the stern cabin: one where the tower had its pair, one for each row of arcades
            if (ship && bell) SternWindow(mb, st, front, U(towerMid), 13.9f, 2.4f, 1.6f);
            foreach (float a in arcades)
                if (!ship) Arcade(mb, st, front, U(a), 3, 0.75f, 0.27f, 4.1f, 5.9f);
                else SternWindow(mb, st, front, U(a) + 0.75f, 4.95f, 2.0f, 1.2f);
            var plinth = PlinthProfile(0.45f, 0.1f);
            MouldRun(mb, st.plinth, front, 0f, U(axis) - half - jamb, 0f, plinth, false, false, rng);
            MouldRun(mb, st.plinth, front, U(axis) + half + jamb, len, 0f, plinth, false, false, rng);
            // the string course at 3,55 m (not across the blind windows), the corbel table under the arcades' roofline and the cornices of the screens
            void Course(float a, float b, float y, Vector2[] profile) { if (b - a > 0.1f) MouldRun(mb, st.trim, front, U(a), U(b), y, profile, false, false, rng); }
            float beside = ship ? half + 0.7f : 2.9f;       // it stops at the ship's lintel, or at the gable
            Course(M(chapel.x0) + 0.3f, chapelMid - 0.74f, 3.55f, StringProfile); Course(chapelMid + 0.74f, axis - beside, 3.55f, StringProfile);
            Course(axis + beside, towerMid - 0.74f, 3.55f, StringProfile); Course(towerMid + 0.74f, M(tower.x1) - 0.3f, 3.55f, StringProfile);
            Corbels(mb, st.stones[1], front, U(M(chapel.x0) + 0.35f), U(M(narthex.x1)), 6.5f, new List<Vector2> { new Vector2(U(axis) - 1.4f, U(axis) + 1.4f) });
            Course(M(chapel.x0) + 0.3f, axis - 1.4f, 6.57f, StringProfile); Course(axis + 1.4f, M(narthex.x1), 6.57f, StringProfile);
            Course(M(chapel.x0) + 0.3f, M(narthex.x0) - 0.3f, chapelTop - 0.08f, CorniceProfile);
            Course(M(narthex.x0), M(narthex.x1), narthexTop - 0.08f, CorniceProfile);
            Corbels(mb, st.stones[1], front, U(M(narthex.x0) + 0.4f), U(M(narthex.x1) - 0.4f), narthexTop - 0.38f, new List<Vector2> { new Vector2(U(axis) - 0.7f, U(axis) + 0.7f) });
            if (bell)
            {
                // the west corner of the tower above the roof of the narthex: the strip the front is short of
                var strip = new WallPlane(new Vector3(M(tower.x0) - TH, 0f, wall), Vector3.right, Vector3.back);
                Sheet(mb, st.wall, strip, 0f, 0f, TH, x => narthexTop, x => towerTop);
                Masonry(mb, st, strip, TH, x => narthexTop, x => towerTop, null, null, true, false, true);
                Course(M(tower.x0) + 0.35f, M(tower.x1) - 0.3f, 11.3f, StringProfile);
                MouldRun(mb, st.trim, strip, 0f, M(tower.x1) - 0.3f - (M(tower.x0) - TH), tower.wallH + 0.02f, CorniceProfile, true, false, rng);
                Corbels(mb, st.stones[1], front, U(M(tower.x0)), U(M(tower.x1) - 0.35f), tower.wallH - 0.28f);
            }
            else RaggedTop(mb, st, front, U(M(tower.x0) + 0.2f), U(M(tower.x1) - 0.3f), towerTop, rng);

            // the copings of the screens, and their backs above the lower roofs
            void Coping(float a, float b, float y)
            {
                if (ship)
                {
                    mb.Beam(st.trim, new Vector3(a, y + 0.02f, z1), new Vector3(b, y + 0.02f, z1), 0.44f, 0.08f, Vector3.up);
                    Railing(mb, st, new WallPlane(new Vector3(a, 0f, z1), Vector3.right, Vector3.back), 0f, b - a, y + 0.06f, 0.6f);
                    return;
                }
                for (float x = a; x < b - 0.05f;)
                {
                    float next = x + rng.Range(1.0f, 1.6f);
                    if (b - next < 0.5f) next = b;
                    Bar(mb, st.trim, new Vector3(x + 0.004f, y, z1), new Vector3(next - 0.004f, y, z1), Vector3.back, ScreenSection);
                    x = next;
                }
            }
            void Back(Room under, float a, float b, float high)
            {
                float from = under.wallH + 0.1f;
                var back = new WallPlane(new Vector3(a, 0f, z1 + TH), Vector3.right, Vector3.forward);
                Sheet(mb, st.wall, back, -0.01f, 0f, b - a, x => from, x => high);
                Masonry(mb, st, back, b - a, x => from, x => high);
            }
            Coping(M(chapel.x0) + 0.3f, M(chapel.x1), chapelTop);
            Coping(M(narthex.x0), M(narthex.x1), narthexTop);
            if (bell) Coping(M(tower.x0) - TH, M(tower.x1) - 0.28f, towerTop);
            Back(chapel, M(chapel.x0), M(chapel.x1), chapelTop);
            Back(narthex, M(narthex.x0), M(narthex.x1), narthexTop);

            // two buttresses in three stages on either side of the portal
            foreach (float x in new[] { M(narthex.x0), M(narthex.x1) })
            {
                float u = U(x);
                Stage(mb, st, front, u, 0.7f, 0.55f, 0f, 3.55f, 0.45f);
                Stage(mb, st, front, u, 0.62f, 0.40f, 3.55f, 6.45f, 0.45f);
                Stage(mb, st, front, u, 0.54f, 0.28f, 6.45f, narthexTop, 0.45f);
                Weathering(mb, st, front, u, 0.7f, 3.55f, 0.55f, 0.40f);
                Weathering(mb, st, front, u, 0.62f, 6.45f, 0.40f, 0.28f);
                Gablet(mb, st, front, u, narthexTop, 0.27f, 0.3f, 0.38f);
                Pinnacle(mb, st, new Vector3(x, narthexTop + 0.12f, z1), 0.3f, 0.55f, 0.85f);
                cathedralSolids.Add((new Vector3(x, 1.8f, wall - 0.275f), new Vector3(0.7f, 3.6f, 0.55f)));
            }
            // the piers at the two ends of the screens, and the end of the narthex's one over the tower's stump or against it
            Pier(mb, st, M(chapel.x0) - 0.2f, M(chapel.x0) + 0.32f, z1 - 0.32f, z1 + 0.12f, 0f, chapelTop, 1.5f, cathedralSolids);
            Pier(mb, st, M(tower.x1) - 0.3f, M(tower.x1) + 0.22f, z1 - 0.32f, z1 + 0.12f, 0f, towerTop, bell ? 1.9f : 0.9f, cathedralSolids);
            Pier(mb, st, M(tower.x0) - TH, M(tower.x0) + TH, z1 - TH, z1 + TH, towerTop > narthexTop ? narthexTop - 0.4f : towerTop - 0.1f, narthexTop, 0f, null);

            if (ship) ShipPortal(mb, st, front, U(axis), half, doorTop, axis, wall);
            else Portal(mb, st, front, U(axis), half, spring, rise, axis, wall);
        }

        static void ArcadeHoles(List<Ashlar.Hole> holes, float first, int count, float pitch, float hw, float sill, float head)
        {
            float spring = head - 1.6f * hw;
            holes.Add(new Ashlar.Hole { u0 = first - pitch * 0.5f - 0.12f, u1 = first + pitch * (count - 0.5f) + 0.12f, lo = u => sill - 0.16f, hi = u => spring + 0.09f });
            for (int i = 0; i < count; i++) holes.Add(Around(first + pitch * i, hw, sill, head, 1.6f, 0.12f));
        }

        /// <summary>A row of small blind lancets under pointed hoods, with colonnettes between them and one sill under them all.</summary>
        static void Arcade(MeshBuilder mb, FacadeStyle st, in WallPlane w, float first, int count, float pitch, float hw, float sill, float head)
        {
            float rise = 1.6f * hw, spring = head - rise;
            var hood = Section(0f, 0.11f, -0.035f, 0.035f);
            for (int i = 0; i < count; i++)
            {
                float c = first + pitch * i;
                Sheet(mb, st.glass, w, 0.008f, c - hw, c + hw, x => sill, x => Ashlar.ArchHead(x - c, hw, spring, rise));
                ArchBar(mb, st.trim, w, c, hw, spring, rise, 0.045f, 0f, hood, 7);
            }
            var shaft = new[] { new Vector2(sill, 0.09f), new Vector2(sill + 0.1f, 0.062f), new Vector2(spring - 0.12f, 0.058f), new Vector2(spring - 0.05f, 0.085f), new Vector2(spring, 0.095f) };
            for (int i = 0; i <= count; i++)
            {
                float x = first + pitch * (i - 0.5f);
                Lathe(mb, st.stones[1], w.P(x, 0f, 0.07f), shaft, 10);
                Block(mb, st.trim, w, x - 0.11f, x + 0.11f, spring - 0.005f, spring + 0.08f, 0.17f);
            }
            Mould(mb, st.trim, w, first - pitch * 0.5f - 0.14f, first + pitch * (count - 0.5f) + 0.14f, sill - 0.02f, SillProfile);
        }

        /// <summary>The portal: four orders of stones stepping out round the arch on stepped jambs with their capitals and bases, two shafts in the nooks; over it the gable whose tympanum carries the great eye, its raking copings with
        /// crockets and a finial, and a pier with a pinnacle on either side.</summary>
        static void Portal(MeshBuilder mb, FacadeStyle st, in WallPlane w, float c, float hw, float spring, float rise, float axis, float wall)
        {
            var orders = new (float g0, float g1, float deep, Material m)[]
            {
                (0.015f, 0.20f, 0.15f, st.stones[1]), (0.215f, 0.40f, 0.29f, st.stones[0]), (0.415f, 0.60f, 0.41f, st.stones[1]), (0.60f, 0.68f, 0.48f, st.trim),
            };
            var plane = w;
            foreach (var o in orders)
            {
                float inner = Ashlar.ArchAngle(hw, rise, o.g0), outer = Ashlar.ArchAngle(hw, rise, o.g1);
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 P(float grow, float a) { Ashlar.ArchPoint(hw, spring, rise, grow, a, side, out float dx, out float y); return plane.P(c + dx, y); }
                    for (int i = 0; i < 9; i++)
                    {
                        float t0 = i / 9f + 0.004f, t1 = (i + 1) / 9f - 0.004f;
                        CarvedStone(mb, o.m, P(o.g0, t0 * inner), P(o.g0, t1 * inner), P(o.g1, t1 * outer), P(o.g1, t0 * outer), plane.n, o.deep, 0.015f);
                    }
                    float p = c + side * (hw + o.g0), q = c + side * (hw + o.g1), left = Mathf.Min(p, q), right = Mathf.Max(p, q);
                    for (float at = 0.43f; at < spring - 0.16f;)
                    {
                        float next = at + 0.42f;
                        if (spring - 0.14f - next < 0.18f) next = spring - 0.14f;
                        Block(mb, o.m, w, left, right, at + 0.005f, next - 0.005f, o.deep, 0.015f);
                        at = next;
                    }
                    Block(mb, st.trim, w, left, right, spring - 0.135f, spring + 0.015f, o.deep + 0.05f);
                    Mould(mb, st.plinth, w, left, right, 0f, new[] { new Vector2(0f, 0f), new Vector2(o.deep + 0.07f, 0f), new Vector2(o.deep + 0.07f, 0.28f), new Vector2(o.deep, 0.43f), new Vector2(0f, 0.43f) });
                }
            }
            var shaft = new[] { new Vector2(0.43f, 0.11f), new Vector2(0.50f, 0.08f), new Vector2(spring - 0.24f, 0.077f), new Vector2(spring - 0.18f, 0.10f), new Vector2(spring - 0.14f, 0.105f) };
            foreach (int side in new[] { -1, 1 })
            {
                Lathe(mb, st.stones[3], w.P(c + side * (hw + 0.164f), 0f, 0.227f), shaft, 12);
                Lathe(mb, st.stones[3], w.P(c + side * (hw + 0.364f), 0f, 0.367f), shaft, 12);
                cathedralSolids.Add((new Vector3(axis + side * (hw + 0.36f), spring * 0.5f, wall - 0.25f), new Vector3(0.72f, spring, 0.5f)));
            }

            // the gable: its tympanum with the opening of the eye, the underside beside the arch, the rakes with their crockets, the finial and the two piers
            Sheet(mb, st.wall, w, 0.215f, c - 2.9f, c + 2.9f, u => Mathf.Max(3.55f, Ashlar.ArchHead(u - c, hw, spring, rise, 0.68f)), u => Rake(u - c));
            var tympanum = w.Shifted(c - 2.9f, 0.22f);
            var eye = new Ashlar.Hole
            {
                u0 = 2.9f - EyeWide, u1 = 2.9f + EyeWide,
                lo = u => EyeAt - EyeLow * Almond((u - 2.9f + EyeWide) / (2f * EyeWide)), hi = u => EyeAt + EyeHigh * Almond((u - 2.9f + EyeWide) / (2f * EyeWide)),
            };
            Masonry(mb, st, tympanum, 5.8f, u => Mathf.Max(3.55f, Ashlar.ArchHead(u - 2.9f, hw, spring, rise, 0.68f)), u => Rake(u - 2.9f), new[] { 2.9f }, new List<Ashlar.Hole> { eye });
            var rake = new[] { new Vector2(-0.18f, -0.09f), new Vector2(0.18f, -0.09f), new Vector2(0.18f, 0.06f), new Vector2(0.08f, 0.10f), new Vector2(-0.18f, 0.10f) };
            foreach (int side in new[] { -1, 1 })
            {
                mb.QuadW(st.trim, w.P(c + side * 2.08f, 3.55f), w.P(c + side * 2.9f, 3.55f), w.P(c + side * 2.9f, 3.55f, 0.22f), w.P(c + side * 2.08f, 3.55f, 0.22f), Vector3.down);
                Vector3 foot = w.P(c + side * 2.98f, 3.42f, 0.18f), apex = w.P(c, 8.47f, 0.18f);
                Bar(mb, st.trim, foot, apex, w.n, rake);
                var along = (apex - foot).normalized;
                var outward = (w.u * (side * 0.861f) + Vector3.up * 0.508f).normalized;
                float run = (apex - foot).magnitude;
                for (float t = 0.3f; t < run - 0.25f; t += 0.42f) Ball(mb, st.stones[1], foot + along * t + outward * 0.16f + w.n * 0.12f, 0.075f);
                Pier(mb, st, axis + side * 3.05f - 0.17f, axis + side * 3.05f + 0.17f, wall - 0.36f, wall, 0f, 4.6f, 1.4f, cathedralSolids);
            }
            Chunk(mb, st.trim, w, c - 0.05f, c + 0.05f, 8.45f, 8.9f, 0.25f, 0.35f);
            Ball(mb, st.trim, w.P(c, 8.94f, 0.30f), 0.12f);
            Ball(mb, st.trim, w.P(c, 9.12f, 0.30f), 0.07f);
        }

        /// <summary>The outline of an almond from one corner (t = 0) to the other: the lids of the eye and the hole it sits in.</summary>
        static float Almond(float t) => Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), 0.85f);

        /// <summary>The great eye of the facade in relief: an almond frame cut in steps, a swelling eyeball, an iris of verdigris cut in grooves round a hollow pupil, a ring of bronze, heavy lids and five bronze rays above.
        /// 'centre' is its middle on the face of the frame; it looks towards -z.</summary>
        static void SculptedEye(MeshBuilder mb, Vector3 centre)
        {
            var st = FacadeKit.Cathedral();
            if (cathedralPatina == null) cathedralPatina = ShrineKit.Lit("Cathedral verdigris", new Color(0.21f, 0.47f, 0.42f), 0.18f, 0.44f);
            if (cathedralPupil == null) cathedralPupil = ShrineKit.Lit("Cathedral pupil", new Color(0.014f, 0.012f, 0.011f), 0.05f, 0.86f);
            Vector3 P(float x, float y, float d) => centre + new Vector3(x, y, -d);
            // the frame: (half width, reach above, reach below, how far out)
            var rings = new[]
            {
                new Vector4(EyeWide, EyeHigh, EyeLow, -0.05f), new Vector4(EyeWide, EyeHigh, EyeLow, 0f), new Vector4(1.11f, 0.58f, 0.48f, 0.13f), new Vector4(1.03f, 0.50f, 0.41f, 0.14f), new Vector4(0.98f, 0.45f, 0.36f, 0.05f),
            };
            Vector3 On(Vector4 q, float t, bool upper) => P(-q.x + 2f * q.x * t, (upper ? q.y : -q.z) * Almond(t), q.w);
            const int Segments = 32;
            for (int k = 0; k + 1 < rings.Length; k++)
                for (int i = 0; i < Segments; i++)
                    foreach (bool upper in new[] { true, false })
                    {
                        float t0 = i / (float)Segments, t1 = (i + 1f) / Segments;
                        var radial = new Vector3(((t0 + t1) * 0.5f - 0.5f) * 1.2f, upper ? 0.8f : -0.8f, 0f);
                        var facing = k < 2 ? Vector3.back * 0.5f + radial : k == 3 ? Vector3.back * 0.5f - radial : Vector3.back;
                        mb.QuadW(k < 3 ? st.trim : st.stones[4], On(rings[k], t0, upper), On(rings[k], t1, upper), On(rings[k + 1], t1, upper), On(rings[k + 1], t0, upper), facing);
                    }
            // the ball
            float Dome(float x, float y) => 0.04f + 0.12f * Mathf.Sqrt(Mathf.Max(0f, 1f - x * x / 1.1025f - y * y / 0.5625f));
            Vector3 Normal(Vector2 p)
            {
                const float h = 0.01f;
                return new Vector3(-(Dome(p.x + h, p.y) - Dome(p.x - h, p.y)) / (2f * h), -(Dome(p.x, p.y + h) - Dome(p.x, p.y - h)) / (2f * h), -1f).normalized;
            }
            Vector2 White(int i, int j) { float t = i / 48f; return new Vector2(-0.98f + 1.96f * t, Mathf.Lerp(-0.36f, 0.45f, j / 10f) * Almond(t)); }
            Vector3 OnBall(Vector2 p) => P(p.x, p.y, Dome(p.x, p.y));
            for (int i = 0; i < 48; i++)
                for (int j = 0; j < 10; j++)
                {
                    Vector2 a = White(i, j), b = White(i + 1, j), c = White(i + 1, j + 1), d = White(i, j + 1);
                    mb.QuadSmooth(st.stones[1], OnBall(a), OnBall(b), OnBall(c), OnBall(d), Normal(a), Normal(b), Normal(c), Normal(d), a, b, c, d);
                }
            // the iris, cut in grooves, its bronze ring and the hollow of the pupil
            Vector3 Iris(float a, float radius, float lift) { float x = radius * Mathf.Cos(a), y = 0.03f + radius * Mathf.Sin(a); return P(x, y, Dome(x, y) + lift); }
            float[] radii = { 0.12f, 0.17f, 0.24f, 0.30f };
            for (int i = 0; i < 40; i++)
            {
                float a0 = i * Mathf.PI / 20f, a1 = (i + 1) * Mathf.PI / 20f, l0 = i % 2 == 0 ? 0.015f : 0.006f, l1 = i % 2 == 0 ? 0.006f : 0.015f;
                for (int k = 0; k + 1 < radii.Length; k++) mb.QuadW(cathedralPatina, Iris(a0, radii[k], l0), Iris(a1, radii[k], l1), Iris(a1, radii[k + 1], l1), Iris(a0, radii[k + 1], l0), Vector3.back);
            }
            float[] pupil = { 0f, 0.045f, 0.085f, 0.122f };
            float Hollow(float radius) => 0.004f + 0.012f * radius * radius / 0.0149f;
            for (int i = 0; i < 24; i++)
            {
                float a0 = i * Mathf.PI / 12f, a1 = (i + 1) * Mathf.PI / 12f;
                for (int k = 0; k + 1 < pupil.Length; k++)
                    mb.QuadW(cathedralPupil, Iris(a0, pupil[k], Hollow(pupil[k])), Iris(a1, pupil[k], Hollow(pupil[k])), Iris(a1, pupil[k + 1], Hollow(pupil[k + 1])), Iris(a0, pupil[k + 1], Hollow(pupil[k + 1])), Vector3.back);
            }
            var limbus = new Vector3[40];
            for (int i = 0; i < limbus.Length; i++) limbus[i] = Iris(i * Mathf.PI / 20f, 0.305f, 0.018f);
            Tube(mb, cathedralBronze, limbus, i => 0.026f, 8, Vector3.back, true);
            // the lids
            Vector3[] Lid(float wide, float reach, float out_)
            {
                var path = new Vector3[25];
                for (int i = 0; i < path.Length; i++) { float t = 0.015f + 0.97f * i / 24f; path[i] = P(-wide + 2f * wide * t, reach * Almond(t), out_); }
                return path;
            }
            float Swell(int i) => Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * (0.015f + 0.97f * i / 24f))), 0.3f);
            Tube(mb, st.stones[1], Lid(0.98f, 0.45f, 0.12f), i => 0.015f + 0.05f * Swell(i), 8, Vector3.back);
            Tube(mb, st.stones[0], Lid(1.03f, 0.53f, 0.15f), i => 0.012f + 0.014f * Swell(i), 6, Vector3.back);
            Tube(mb, st.stones[1], Lid(0.98f, -0.36f, 0.09f), i => 0.012f + 0.033f * Swell(i), 8, Vector3.back);
            // the rays
            foreach (var (deg, length) in new[] { (62f, 0.18f), (76f, 0.28f), (90f, 0.2f), (104f, 0.28f), (118f, 0.18f) })
            {
                var dir = new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
                float inside = 0f, outside = 2f;
                for (int k = 0; k < 20; k++)
                {
                    float mid = (inside + outside) * 0.5f;
                    if (Mathf.Abs(dir.x * mid) < EyeWide && dir.y * mid < EyeHigh * Almond((dir.x * mid + EyeWide) / (2f * EyeWide))) inside = mid; else outside = mid;
                }
                Vector2 from = dir * (inside + 0.08f), to = dir * (inside + 0.08f + length);
                Bar(mb, cathedralBronze, P(from.x, from.y, 0.03f), P(to.x, to.y, 0.03f), Vector3.back, Section(0f, 0.04f, -0.018f, 0.018f));
            }
        }

        // ------------------------------------------------------------------ the turrets and the crown
        /// <summary>The turrets at the corners of the churchyard: a drum of masonry with a plinth, a string course, a blind lancet on each face, a cornice on corbels and a parapet, four pinnacles and a spire of slate.</summary>
        internal static void CathedralTurrets(Plan plan, MeshBuilder mb, List<(Vector3 centre, Vector3 size)> solids)
        {
            var st = FacadeKit.Cathedral();
            var r = plan.rooms[HubPlan.Sagrato];
            int[] xs = { r.x0, r.x1 }, zs = { r.z0, r.z1 };
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                {
                    int cx = xs[i], cz = zs[j], sx = i == 0 ? -1 : 1, sz = j == 0 ? -1 : 1;
                    if (Covered(plan, cx + sx, cz + sz) || Covered(plan, cx + sx, cz - sz) || Covered(plan, cx - sx, cz + sz)) continue;
                    const float Wide = 2.6f, Half = 1.3f;
                    float px = M(cx) - sx * 0.9f, pz = M(cz) - sz * 0.9f;       // its outer faces 40 cm beyond the line of the wall
                    solids?.Add((new Vector3(px, 2.225f, pz), new Vector3(Wide, 4.45f, Wide)));
                    mb.Box(st.wall, new Vector3(px, 2.0f, pz), new Vector3(Wide, 4.0f, Wide), 0f, false, false);
                    foreach (var (plane, len, primary) in Faces(px - Half, px + Half, pz - Half, pz + Half))
                    {
                        var slot = PryingEyes.Edition.Pirate ? null : new List<Ashlar.Hole> { AroundBlind(Half, 0.2f, 2.15f, 3.35f) };
                        Masonry(mb, st, plane, len, x => 0.7f, x => 4.0f, null, slot, true, true, primary);
                        Mould(mb, st.plinth, plane, 0f, len, 0f, PlinthProfile(0.68f), true, true);
                        Mould(mb, st.trim, plane, 0f, len, 1.62f, StringProfile, true, true);
                        if (PryingEyes.Edition.Pirate) GunPort(mb, st, plane, Half, 2.65f);
                        else BlindLancet(mb, st, plane, Half, 0.2f, 2.15f, 3.35f);
                        Mould(mb, st.trim, plane, 0f, len, 4.02f, CorniceProfile, true, true);
                        Corbels(mb, st.stones[1], plane, 0.02f, len - 0.02f, 3.72f);
                        Chunk(mb, st.stones[0], plane, 0f, len, 4.06f, 4.45f, -0.2f, 0.02f);
                        Mould(mb, st.trim, plane, 0f, len, 4.45f, ParapetCoping, true, true);
                    }
                    mb.QuadW(st.roofFlat, new Vector3(px - Half, 4.09f, pz - Half), new Vector3(px - Half, 4.09f, pz + Half), new Vector3(px + Half, 4.09f, pz + Half), new Vector3(px + Half, 4.09f, pz - Half), Vector3.up);
                    foreach (float ox in new[] { -1.18f, 1.18f })
                        foreach (float oz in new[] { -1.18f, 1.18f })
                            Pinnacle(mb, st, new Vector3(px + ox, 4.5f, pz + oz), 0.24f, 0.6f, 0.55f);
                    if (PryingEyes.Edition.Pirate) ShipMast(mb, st, new Vector3(px, 4.1f, pz), 5.6f, 2.8f, Vector3.back);
                    else SlateSpire(mb, st, new Vector3(px, 4.1f, pz), 1.21f, 3.9f, true);
                }
        }

        /// <summary>The top of the churchyard wall (OpenCrown draws it stretch by stretch): a coping of pointed stones, merlons with gabled caps, some of them broken, piers with pyramids at a stride and taller ones by the gate.</summary>
        static void CathedralCrown(MeshBuilder mb, Room r, bool alongX, float line, float a, float b)
        {
            var st = FacadeKit.Cathedral();
            Vector3 u = alongX ? Vector3.right : Vector3.forward, n = alongX ? Vector3.forward : Vector3.right;
            Vector3 At(float s, float y) => alongX ? new Vector3(s, y, line) : new Vector3(line, y, s);
            var rng = new Rng(unchecked(Mathf.RoundToInt(line * 100f) * 7919 + Mathf.RoundToInt(a * 100f) * 31 + (alongX ? 1 : 2)));
            for (float s = a; s < b - 0.05f;)
            {
                float next = s + rng.Range(0.95f, 1.45f);
                if (b - next < 0.5f) next = b;
                Bar(mb, st.trim, At(s + 0.003f, Parapet), At(next - 0.003f, Parapet), n, CrownSection);
                s = next;
            }
            float lo = (alongX ? M(r.x0) : M(r.z0)) + 2.35f, hi = (alongX ? M(r.x1) : M(r.z1)) - 2.35f;      // nothing inside the corner turrets
            var piers = new List<(float s, float side, float high, float point)>();
            if (alongX && line < M(r.z0) + 0.1f)
            {
                if (Mathf.Abs(b - HubPlan.StairX0) < 0.2f) piers.Add((b - 0.31f, 0.62f, 2.6f, 1.2f));
                if (Mathf.Abs(a - HubPlan.StairX1) < 0.2f) piers.Add((a + 0.31f, 0.62f, 2.6f, 1.2f));
            }
            int stride = Mathf.FloorToInt((b - a) / 5.4f);
            for (int i = 1; i <= stride; i++)
            {
                float s = a + (b - a) * i / (stride + 1f);
                if (s > lo && s < hi) piers.Add((s, 0.44f, 2.3f, 0.7f));
            }
            foreach (var p in piers)
            {
                float h = p.side * 0.5f;
                if (alongX) Pier(mb, st, p.s - h, p.s + h, line - h, line + h, 0f, p.high, p.point, null);
                else Pier(mb, st, line - h, line + h, p.s - h, p.s + h, 0f, p.high, p.point, null);
            }
            if (PryingEyes.Edition.Pirate)
            {
                var rail = new WallPlane(At(0f, 0f), u, n);
                Railing(mb, st, rail, a, b, Parapet + 0.08f, 0.5f);
                return;
            }
            int count = Mathf.Max(1, Mathf.FloorToInt((b - a) / 1.35f));
            float pitch = (b - a) / count;
            for (int i = 0; i < count; i++)
            {
                float c = a + pitch * (i + 0.5f) + rng.Range(-0.08f, 0.08f);
                float wide = 0.52f + rng.Range(-0.08f, 0.08f), high = 0.36f + rng.Range(-0.07f, 0.07f), worn = rng.Range(0.35f, 0.6f);
                bool broken = rng.Chance(0.12);
                var m = st.stones[rng.Weighted(new[] { 0.44, 0.2, 0.18, 0.12, 0.06 })];
                if (c < lo || c > hi) continue;
                bool taken = false;
                foreach (var p in piers) taken |= Mathf.Abs(c - p.s) < (p.side + wide) * 0.5f + 0.12f;
                if (taken) continue;
                if (broken) high *= worn;
                mb.Box(m, At(c, Parapet + 0.08f + high * 0.5f), alongX ? new Vector3(wide, high, 0.33f) : new Vector3(0.33f, high, wide), 0f, broken, false);
                if (!broken) GabledCap(mb, st.trim, At(c, Parapet + 0.08f + high), u, n, wide + 0.07f, 0.4f, 0.11f);
            }
        }

        static void GabledCap(MeshBuilder mb, Material m, Vector3 at, Vector3 along, Vector3 across, float wide, float deep, float high)
        {
            Vector3 a = at - along * (wide * 0.5f), b = at + along * (wide * 0.5f), side = across * (deep * 0.5f), up = Vector3.up * high;
            mb.QuadW(m, a + side, b + side, b + up, a + up, across + Vector3.up);
            mb.QuadW(m, a - side, b - side, b + up, a + up, Vector3.up - across);
            Tri(mb, m, a - side, a + side, a + up, -along);
            Tri(mb, m, b - side, b + side, b + up, along);
            mb.QuadW(m, a - side, b - side, b + side, a + side, Vector3.down);
        }
    }
}
