using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    /// <summary>The body of the flying island (no Unity, checked by <c>tools/desertlab</c>): a flat deck with the outline of <see cref="DesertIsland.RoundedBox"/>, a broken lip of rock under its
    /// edge and an underside like a mountain turned upside down: thin near the edge, with a few great masses hanging from it down to the tip <see cref="DesertIsland.Thickness"/> metres under the
    /// deck, rough with the noise of the world's seed, broken into the ledges of its layers (<see cref="Layer"/>) and hung with spurs and teeth of rock. The hollows are shaded darker in the colours
    /// of the vertices, since the light under the island comes from everywhere and would not show them. Everything is in the island frame (metres, the church floor at y = 0, the deck at
    /// <see cref="DesertIsland.DeckY"/>).
    ///
    /// The mesh is built in rings round the middle of the plateau, from the outline to the tip: the deck (flat, with a few rings to hold the colours of the moss and the paving), the lip (a wall
    /// with hard edges) and the underside; after them the spurs, each a closed solid sunk into the rock. The same arrays are the visible rock and its collider, so that what the eye takes for
    /// ground is ground (and a plane that flies under the island hits what it sees).</summary>
    public static class DesertIslandGen
    {
        /// <summary>The number of segments round the plateau.</summary>
        public const int Around = 256;
        /// <summary>The height of the wall under the edge of the deck where it is lowest (m); in places it comes down to <see cref="LipDeepest"/>.</summary>
        public const float Lip = 5f;
        public const float LipDeepest = 11f;
        /// <summary>How far the lip tapers in under the deck at the least (a fraction of the outline): the rock does not hang straight down but gathers at once.</summary>
        const float LipTuck = 0.012f;
        /// <summary>How deep the middle of the island would be without its hanging masses (m): the masses stand out of this shallow body.</summary>
        const float BodyDeep = 20f;
        /// <summary>The height of one layer of the rock (m): under each hard layer a ledge, under each soft one a steep face.</summary>
        public const float Layer = 3.6f;

        /// <summary>The fractions of the way from the middle to the outline at which the deck has a ring of vertices (the middle itself is one more vertex).</summary>
        static readonly float[] DeckU = { 0.38f, 0.62f, 0.80f, 0.91f, 0.965f, 1f };
        /// <summary>The same for the underside, from the outline in to the tip (the tip is one more vertex): close enough to each other (about a metre of depth) to hold the ledges.</summary>
        static readonly float[] UnderU = Rings(1f, 0.03f, 60);

        static float[] Rings(float from, float to, int count)
        {
            var u = new float[count];
            for (int i = 0; i < count; i++) u[i] = from + (to - from) * i / (count - 1);
            return u;
        }

        public static int DeckRings => DeckU.Length;
        public static int UnderRings => UnderU.Length;

        // ------------------------------------------------------------------ the shape as a function of the plan
        /// <summary>The distance from the middle of the plateau to its outline along the angle theta (m).</summary>
        public static float EdgeRadius(float theta)
        {
            float dx = (float)Math.Cos(theta), dz = (float)Math.Sin(theta);
            float cx = DesertIsland.PlateauCentreX, cz = DesertIsland.PlateauCentreZ;
            float lo = 0f, hi = 400f;
            for (int i = 0; i < 34; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (DesertIsland.RoundedBox(cx + dx * mid, cz + dz * mid) <= 0f) lo = mid; else hi = mid;
            }
            return lo;
        }

        /// <summary>How far under the deck the rock reaches at the point (x, z) of the plateau (m, positive): the lip at the outline, the full thickness at the tip, between them a bowl
        /// that is rough with noise and broken into ledges (and smooth at both ends, so that the tip is exactly the lowest point and the lip is clean).</summary>
        public static float Depth(float x, float z, int seed)
        {
            float cx = DesertIsland.PlateauCentreX, cz = DesertIsland.PlateauCentreZ;
            float dx = x - cx, dz = z - cz;
            float r = (float)Math.Sqrt(dx * dx + dz * dz);
            if (r < 0.001f) return DesertIsland.Thickness;
            float edge = EdgeRadius((float)Math.Atan2(dz, dx));
            return Depth(x, z, Math.Min(1f, r / edge), seed);
        }

        /// <summary>The same for a point given by its fraction u of the way to the outline (0 the tip, 1 the outline).</summary>
        public static float Depth(float x, float z, float u, int seed)
        {
            float d = Bowl(x, z, u, seed, out float window);
            d = Ledges(x, z, d, window, seed);
            return Math.Max(Lip, Math.Min(DesertIsland.Thickness, d));
        }

        /// <summary>The rock before its ledges are cut, and how far from both ends of it the point is (0 at the lip and at the tip, 1 half way).</summary>
        static float Bowl(float x, float z, float u, int seed, out float window)
        {
            float t = 1f - Math.Max(0f, Math.Min(1f, u));
            float theta = (float)Math.Atan2(z - DesertIsland.PlateauCentreZ, x - DesertIsland.PlateauCentreX);
            float lip = DesertNoise.Lerp(Lip, LipAt(theta, seed), DesertNoise.Smooth(0.55f, 1f, u));
            float body = Keels(x, z, u, lip + (BodyDeep - lip) * (float)Math.Pow(t, 0.85), seed);
            float rough = (DesertNoise.Fbm(x * 0.055f + 11f, z * 0.055f - 7f, seed + 5, 4) - 0.5f) * 2f;      // -1..1
            float ridges = (DesertNoise.Fbm(x * 0.17f - 3f, z * 0.17f + 19f, seed + 9, 2) - 0.5f) * 2f;
            // sharp ribs of rock a few metres wide: along them the surface hangs lower, between them it is hollow
            float rib = 1f - Math.Min(1f, Math.Abs(DesertNoise.Fbm(x * 0.11f - 8f, z * 0.11f + 5f, seed + 69, 2) - 0.5f) * 5f);
            window = 4f * t * (1f - t);
            // nothing reaches further than 60% of what is left between the rock and the full thickness: the tip stays the one lowest point of the rock, and the rock beside it keeps
            // its distance from whatever stands under the island (the same margin that ISLAND_FLIES_OVER_EVERYTHING measures)
            float extra = Math.Min(window * (rough * 7.5f + ridges * 3.4f + (rib * rib - 0.4f) * 4.2f), 0.6f * (DesertIsland.Thickness - body));
            return body + extra;
        }

        /// <summary>How deep the wall under the edge comes at the angle theta (m, <see cref="Lip"/>..<see cref="LipDeepest"/>): buttresses and notches, so that the outline seen from the sand is
        /// ragged and not a pill.</summary>
        static float LipAt(float theta, int seed)
        {
            float c = (float)Math.Cos(theta), s = (float)Math.Sin(theta);
            float wide = DesertNoise.Fbm(c * 6.1f + 41f, s * 6.1f - 12f, seed + 63, 3), narrow = DesertNoise.Fbm(c * 19f - 5f, s * 19f + 9f, seed + 67, 2);
            return Math.Max(Lip, Math.Min(LipDeepest, Lip + (wide - 0.40f) * 17f + (narrow - 0.5f) * 5f));
        }

        // the great masses that hang under the island: where (metres from the middle of the plateau), how deep at their point and how wide they are. The first is the tip itself; the others are round
        // it, nearer the south and the sides, where one sees them from the sand on the way to the rope
        static readonly float[] KeelX = { 0f, -4f, 29f, -31f, 5f, 26f, -28f };
        static readonly float[] KeelZ = { 0f, -35f, 10f, 16f, 40f, -27f, -22f };
        static readonly float[] KeelDeep = { DesertIsland.Thickness, 37f, 39f, 35f, 32f, 30f, 27f };
        static readonly float[] KeelWide = { 33f, 20f, 22f, 19f, 18f, 14f, 13f };

        /// <summary>The depth at a point where the body of the island would be <paramref name="below"/> m deep, with the hanging masses: each a cone of rock with ridges and gullies that run down to its
        /// point (its reach changes with the direction round it) and its flanks bent by noise. They fade out towards the outline (<paramref name="u"/> near 1), where the lip is.</summary>
        static float Keels(float x, float z, float u, float below, int seed)
        {
            float inner = 1f - DesertNoise.Smooth(0.80f, 0.97f, u);
            if (inner <= 0f) return below;
            float dx = x - DesertIsland.PlateauCentreX, dz = z - DesertIsland.PlateauCentreZ;
            float bent = (DesertNoise.Fbm(x * 0.085f + 15f, z * 0.085f - 23f, seed + 59, 3) - 0.5f) * 9f;
            float best = below;
            for (int k = 0; k < KeelX.Length; k++)
            {
                float jx = k == 0 ? 0f : (DesertNoise.Hash01(k, 1, seed + 77) - 0.5f) * 8f, jz = k == 0 ? 0f : (DesertNoise.Hash01(k, 2, seed + 77) - 0.5f) * 8f;
                float ox = dx - KeelX[k] - jx, oz = dz - KeelZ[k] - jz;
                float d = (float)Math.Sqrt(ox * ox + oz * oz);
                if (d >= KeelWide[k] * 2f) continue;
                float c = d > 1e-3f ? ox / d : 1f, s = d > 1e-3f ? oz / d : 0f;
                if (k == 0)
                {
                    // the tip is seen from straight under it: gullies that all ran straight into it drew a star. What direction there is turns from place to place
                    float turn = (DesertNoise.Fbm(x * 0.09f + 7f, z * 0.09f - 3f, seed + 83, 2) - 0.5f) * 4f;
                    float ct = (float)Math.Cos(turn), st = (float)Math.Sin(turn);
                    (c, s) = (c * ct - s * st, s * ct + c * st);
                }
                float lobes = (DesertNoise.Fbm(c * 2.3f + k * 9.1f, s * 2.3f - k * 4.7f, seed + 81, 2) - 0.5f) * (k == 0 ? 0.7f : 1.5f);
                if (k == 0) lobes += (DesertNoise.Fbm(x * 0.13f - 19f, z * 0.13f + 27f, seed + 87, 2) - 0.5f) * 0.6f;          // and the reach changes with the place as much as with the direction
                d = Math.Max(0f, d * (1f + Math.Max(-0.42f, Math.Min(0.6f, lobes))) + bent * Math.Min(1f, d / 8f));          // nothing moves at the point itself: the tip is exactly the lowest point
                float p = 1f - d / KeelWide[k];
                if (p <= 0f) continue;
                float deep = DesertNoise.Lerp(below, KeelDeep[k], (float)Math.Pow(p, 1.15) * inner);
                if (deep > best) best = deep;
            }
            return best;
        }

        /// <summary>Which layer a depth belongs to at a point of the plan, and where in it (the whole part and the fraction): the layers are bent by noise, so that they wander round the island.</summary>
        static float LayerPhase(float x, float z, float depth, int seed) => (depth + (DesertNoise.Fbm(x * 0.045f - 21f, z * 0.045f + 8f, seed + 51, 3) - 0.5f) * 7f) / Layer;

        /// <summary>The bowl eroded into ledges: flat shelves under the hard layers and steep faces between them (from 0.55 to 0.92 of each layer), sharper in some places than in others. It never
        /// goes more than a few tenths of a metre below the bowl and leaves the lip and the tip as they were.</summary>
        static float Ledges(float x, float z, float depth, float window, int seed)
        {
            float amount = 0.88f * DesertNoise.Smooth(0.30f, 0.60f, DesertNoise.Fbm(x * 0.028f + 40f, z * 0.028f + 3f, seed + 53, 2)) * Math.Min(1f, window * 2.4f);          // (all the way, the shelves drew rings from below)
            if (amount <= 0f) return depth;
            float phase = LayerPhase(x, z, depth, seed), f = phase - (float)Math.Floor(phase);
            float stepped = depth + (DesertNoise.Smooth(0.55f, 0.92f, f) - f) * Layer;
            return DesertNoise.Lerp(depth, stepped, amount);
        }

        /// <summary>How much the rock is drawn in at the angle theta and the fraction u of the way to the outline (1: not at all; never less than 0.88). It changes slowly round the island and from one ring
        /// to the next (so that the rings never cross), and it is 1 at the lip and at the tip: the outline of the island is a rounded rectangle, the rock under it is lumpy.</summary>
        static float Tuck(float theta, float u, int seed)
        {
            float t = 1f - Math.Max(0f, Math.Min(1f, u));
            float window = 4f * t * (1f - t);
            float n = DesertNoise.Fbm((float)Math.Cos(theta) * 1.7f + u * 2.9f + 7f, (float)Math.Sin(theta) * 1.7f - u * 2.1f - 3f, seed + 41, 3);
            return 1f - 0.12f * window * Math.Max(0f, Math.Min(1f, (n - 0.25f) * 1.8f));
        }

        /// <summary>The y of the underside of the island at a point of the plan (island frame, m): the deck minus <see cref="Depth(float, float, int)"/>. The top of the rock at the point of the
        /// outline is the deck itself.</summary>
        public static float UndersideY(float x, float z, int seed) => DesertIsland.DeckY - Depth(x, z, seed);

        /// <summary>A point of the surface of the underside, given by the angle round the middle and the fraction of the way to the outline: where the mesh has it (drawn in by the tuck).</summary>
        public static void UnderPoint(float theta, float u, int seed, out float x, out float depth, out float z)
        {
            float k = EdgeRadius(theta) * u * (u >= 1f ? 1f : Tuck(theta, u, seed));
            x = DesertIsland.PlateauCentreX + (float)Math.Cos(theta) * k;
            z = DesertIsland.PlateauCentreZ + (float)Math.Sin(theta) * k;
            depth = Depth(x, z, u, seed);
        }

        /// <summary>How far under the deck the surface of the mesh is at a point of the plan (<see cref="Depth(float, float, int)"/> as the mesh has it, drawn in by the tuck: never deeper than it).</summary>
        public static float SurfaceDepth(float x, float z, int seed)
        {
            float dx = x - DesertIsland.PlateauCentreX, dz = z - DesertIsland.PlateauCentreZ;
            float r = (float)Math.Sqrt(dx * dx + dz * dz);
            if (r < 0.001f) return DesertIsland.Thickness;
            float theta = (float)Math.Atan2(dz, dx), want = r / EdgeRadius(theta);
            if (want >= 1f) return LipAt(theta, seed);
            float u = want;
            for (int i = 0; i < 6; i++) u = Math.Min(1f, want / Tuck(theta, u, seed));
            return Depth(x, z, u, seed);
        }

        // ------------------------------------------------------------------ the mesh
        /// <summary>The body as flat arrays (so that this file needs no Unity): positions in metres, a colour for every vertex, and the triangles (front faces are clockwise, as in Unity).</summary>
        public sealed class Body
        {
            public float[] x, y, z;
            public float[] r, g, b;
            /// <summary>The amount of paving at every vertex (0 bare rock or turf, 1 paving): the shader draws slabs where it is above one half and the face looks up.</summary>
            public float[] a;
            public int[] tris;
            /// <summary>The first triangle of the lip, of the underside (the deck comes first) and of the spurs.</summary>
            public int lipFirst, underFirst, cragFirst;
            /// <summary>The lowest point of each spur (island frame).</summary>
            public float[] tipX, tipY, tipZ;
            public int VertexCount => x.Length;
            public int TriangleCount => tris.Length / 3;
            /// <summary>The lowest point of the body (m, island frame).</summary>
            public float LowestY { get { float m = float.MaxValue; for (int i = 0; i < y.Length; i++) m = Math.Min(m, y[i]); return m; } }
        }

        /// <summary>The arrays of a body while it is made.</summary>
        sealed class Make
        {
            public readonly List<float> x = new List<float>(), y = new List<float>(), z = new List<float>(), r = new List<float>(), g = new List<float>(), b = new List<float>(), a = new List<float>();
            public readonly List<int> t = new List<int>();
            public int Vert(float px, float py, float pz, float cr, float cg, float cb, float pave = 0f) { x.Add(px); y.Add(py); z.Add(pz); r.Add(cr); g.Add(cg); b.Add(cb); a.Add(pave); return x.Count - 1; }
            public void Tri(int p, int q, int s) { t.Add(p); t.Add(q); t.Add(s); }
        }

        public static Body Build(int seed)
        {
            int A = Around, nd = DeckU.Length, nu = UnderU.Length;
            // vertices: deck middle, deck rings, lip top, middle and bottom rings, underside rings, tip, then the spurs
            int vDeckMid = 0, vDeck = 1, vLipTop = vDeck + nd * A, vLipMid = vLipTop + A, vLipBot = vLipMid + A, vUnder = vLipBot + A, vTip = vUnder + nu * A;
            var m = new Make();
            float cx = DesertIsland.PlateauCentreX, cz = DesertIsland.PlateauCentreZ;
            var edge = new float[A];
            for (int i = 0; i < A; i++) edge[i] = EdgeRadius(i * 2f * (float)Math.PI / A);
            float deckY = DesertIsland.DeckY;

            // the deck: paving round the cathedral, dry earth and turf towards the edge
            m.Vert(cx, deckY, cz, 0.36f, 0.33f, 0.28f, 1f);
            for (int j = 0; j < nd; j++)
                for (int i = 0; i < A; i++)
                {
                    float th = i * 2f * (float)Math.PI / A, u = DeckU[j];
                    float x = cx + (float)Math.Cos(th) * edge[i] * u, z = cz + (float)Math.Sin(th) * edge[i] * u;
                    DeckColour(x, z, u, seed, out float cr, out float cg, out float cb, out float pv);
                    m.Vert(x, deckY, z, cr, cg, cb, pv);
                }
            // the lip: a wall that tucks in as it goes down, jagged: its bottom comes lower and further in here than there (the top ring first, then the middle one and the bottom one)
            var lipX = new float[A]; var lipZ = new float[A]; var lipD = new float[A];
            for (int i = 0; i < A; i++)
            {
                float th = i * 2f * (float)Math.PI / A, c = (float)Math.Cos(th), sn = (float)Math.Sin(th);
                float xo = cx + c * edge[i], zo = cz + sn * edge[i];
                float tuckIn = LipTuck + 0.045f * Math.Max(0f, DesertNoise.Fbm(c * 13f + 3f, sn * 13f - 8f, seed + 73, 2) - 0.35f);
                lipX[i] = cx + c * edge[i] * (1f - tuckIn); lipZ[i] = cz + sn * edge[i] * (1f - tuckIn);
                lipD[i] = LipAt(th, seed);
                RockColour(xo, zo, 1f, 0.2f, seed, out float cr, out float cg, out float cb);
                m.Vert(xo, deckY, zo, cr * 1.08f, cg * 1.08f, cb * 1.08f);
            }
            for (int i = 0; i < A; i++)
            {
                float th = i * 2f * (float)Math.PI / A, c = (float)Math.Cos(th), sn = (float)Math.Sin(th);
                float rough = DesertNoise.Fbm(c * 23f - 17f, sn * 23f + 2f, seed + 79, 2);
                float k = 1f - LipTuck * 0.5f - 0.035f * Math.Max(0f, rough - 0.38f);
                float x = cx + c * edge[i] * k, z = cz + sn * edge[i] * k, d = lipD[i] * (0.38f + 0.3f * rough);
                RockColour(x, z, 1f, d, seed, out float cr, out float cg, out float cb);
                float shade = 0.80f + 0.45f * rough;          // what sticks out catches the light, what goes in does not
                m.Vert(x, deckY - d, z, cr * shade, cg * shade, cb * shade);
            }
            for (int i = 0; i < A; i++)
            {
                RockColour(lipX[i], lipZ[i], 1f, lipD[i], seed, out float cr, out float cg, out float cb);
                m.Vert(lipX[i], deckY - lipD[i], lipZ[i], cr, cg, cb);
            }
            // the underside: the rings of rock down to the tip. The depths first, all of them: the colour of a point depends on how far in it is from the rock round it
            var ux = new float[nu, A]; var uz = new float[nu, A]; var ud = new float[nu, A]; var uraw = new float[nu, A];
            for (int j = 0; j < nu; j++)
                for (int i = 0; i < A; i++)
                {
                    float th = i * 2f * (float)Math.PI / A, u = UnderU[j], tuck = j == 0 ? 1f : Tuck(th, u, seed);
                    float x = cx + (float)Math.Cos(th) * edge[i] * u * tuck, z = cz + (float)Math.Sin(th) * edge[i] * u * tuck;
                    float depth = lipD[i], raw = lipD[i];
                    if (j == 0) { x = lipX[i]; z = lipZ[i]; }
                    else { depth = Depth(x, z, u, seed); raw = Bowl(x, z, u, seed, out _); }
                    ux[j, i] = x; uz[j, i] = z; ud[j, i] = depth; uraw[j, i] = raw;
                }
            for (int j = 0; j < nu; j++)
                for (int i = 0; i < A; i++)
                {
                    float flat = Flatness(ud, ux, uz, j, i);
                    RockColour(ux[j, i], uz[j, i], UnderU[j], uraw[j, i], seed, out float cr, out float cg, out float cb, 0.62f - 0.5f * flat);
                    float shade = Cavity(ud, j, i) * (1f - 0.12f * flat);
                    m.Vert(ux[j, i], deckY - ud[j, i], uz[j, i], cr * shade, cg * shade, cb * shade);
                }
            RockColour(cx, cz, 0f, DesertIsland.Thickness, seed, out float tr, out float tg, out float tb);
            m.Vert(cx, deckY - DesertIsland.Thickness, cz, tr, tg, tb);

            // the triangles
            // deck, seen from above: inner_i, inner_i+1, outer_i+1 and inner_i, outer_i+1, outer_i
            for (int i = 0; i < A; i++)
            {
                int n = (i + 1) % A;
                m.Tri(vDeckMid, vDeck + n, vDeck + i);                       // the middle fan
            }
            for (int j = 0; j + 1 < nd; j++)
                for (int i = 0; i < A; i++)
                {
                    int n = (i + 1) % A, a = vDeck + j * A + i, bb = vDeck + j * A + n, c = vDeck + (j + 1) * A + n, d = vDeck + (j + 1) * A + i;
                    m.Tri(a, bb, c); m.Tri(a, c, d);
                }
            int lipFirst = m.t.Count / 3;
            // the lip, seen from outside; its top ring is a separate set of vertices from the last ring of the deck, so that the edge between them is hard
            for (int i = 0; i < A; i++)
            {
                int n = (i + 1) % A;
                m.Tri(vLipTop + i, vLipTop + n, vLipMid + n); m.Tri(vLipTop + i, vLipMid + n, vLipMid + i);
                m.Tri(vLipMid + i, vLipMid + n, vLipBot + n); m.Tri(vLipMid + i, vLipBot + n, vLipBot + i);
            }
            int underFirst = m.t.Count / 3;
            // the underside, seen from below: here the first ring of a quad is the outer one (the opposite of the deck), so the same order faces down
            for (int j = 0; j + 1 < nu; j++)
                for (int i = 0; i < A; i++)
                {
                    int n = (i + 1) % A, a = vUnder + j * A + i, bb = vUnder + j * A + n, c = vUnder + (j + 1) * A + n, d = vUnder + (j + 1) * A + i;
                    m.Tri(a, bb, c); m.Tri(a, c, d);
                }
            for (int i = 0; i < A; i++)
            {
                int n = (i + 1) % A;
                m.Tri(vUnder + (nu - 1) * A + i, vUnder + (nu - 1) * A + n, vTip);   // the fan round the tip
            }
            int cragFirst = m.t.Count / 3;
            var tips = AddCrags(m, seed);

            var body = new Body { x = m.x.ToArray(), y = m.y.ToArray(), z = m.z.ToArray(), r = m.r.ToArray(), g = m.g.ToArray(), b = m.b.ToArray(), a = m.a.ToArray(), tris = m.t.ToArray(),
                lipFirst = lipFirst, underFirst = underFirst, cragFirst = cragFirst, tipX = new float[tips.Count], tipY = new float[tips.Count], tipZ = new float[tips.Count] };
            for (int i = 0; i < tips.Count; i++) { body.tipX[i] = tips[i].x; body.tipY[i] = tips[i].y; body.tipZ[i] = tips[i].z; }
            return body;
        }

        // ------------------------------------------------------------------ the hollows
        /// <summary>The shade of a point of the underside for how far in it is from the rock round it (1 level with it; down to 0.38 in a hollow, up to 1.3 on what sticks out), measured three times on
        /// the grid of the underside: over the metre or two round it (cracks and little hollows), over six or seven (gullies) and over eighteen (the valleys between the hanging masses and the
        /// points of the masses themselves). The light under the island comes from the sand and the sky all round, so without this the shape of the rock does not show.</summary>
        static float Cavity(float[,] depth, int j, int i)
        {
            float near = Hollow(depth, j, i, 2), far = Hollow(depth, j, i, 7), wide = Hollow(depth, j, i, 18);
            float s = 1f - 0.28f * Math.Min(1f, Math.Max(0f, near) / 0.7f) - 0.28f * Math.Min(1f, Math.Max(0f, far) / 2.4f) - 0.34f * Math.Min(1f, Math.Max(0f, wide) / 5f)
                + 0.09f * Math.Min(1f, Math.Max(0f, -near) / 0.7f) + 0.10f * Math.Min(1f, Math.Max(0f, -far) / 2.4f) + 0.22f * Math.Min(1f, Math.Max(0f, -wide) / 6f);
            return Math.Max(0.30f, Math.Min(1.3f, s));
        }

        /// <summary>How level the underside is at a point of its grid (1 flat as a ceiling, 0 a steep face): on a level face the layers of the rock, which go with the depth, would spread into rings
        /// and smears, like a painted map, so there they fade into the colour of the rock.</summary>
        static float Flatness(float[,] depth, float[,] x, float[,] z, int j, int i)
        {
            int rings = depth.GetLength(0), around = depth.GetLength(1), jn = Math.Max(0, j - 1), jf = Math.Min(rings - 1, j + 1), il = (i - 1 + around) % around, ir = (i + 1) % around;
            float Slope(int j0, int i0, int j1, int i1)
            {
                float dx = x[j1, i1] - x[j0, i0], dz = z[j1, i1] - z[j0, i0], run = (float)Math.Sqrt(dx * dx + dz * dz);
                return Math.Abs(depth[j1, i1] - depth[j0, i0]) / Math.Max(0.35f, run);
            }
            float down = Slope(jn, i, jf, i), round = Slope(j, il, j, ir);
            return 1f - DesertNoise.Smooth(0.6f, 1.7f, (float)Math.Sqrt(down * down + round * round));
        }

        /// <summary>How much less deep a point of the grid hangs than the average of the points within <paramref name="span"/> rings and segments of it (m; positive in a hollow). Near the outline
        /// and the tip the rings are counted only as far as there are as many on both sides.</summary>
        static float Hollow(float[,] depth, int j, int i, int span)
        {
            int rings = depth.GetLength(0), around = depth.GetLength(1), spanJ = Math.Min(span, Math.Min(j, rings - 1 - j));
            float sum = 0f; int n = 0;
            for (int dj = -spanJ; dj <= spanJ; dj++)
                for (int di = -span; di <= span; di++) { sum += depth[j + dj, (i + di + around) % around]; n++; }
            return sum / n - depth[j, i];
        }

        // ------------------------------------------------------------------ the spurs
        /// <summary>The spurs of rock that hang under the rock: a few big ones and many small teeth. Their points hang no deeper than <see cref="CragDeepest"/> m under the deck: the spurs are off the middle,
        /// where a tall tower may pass, and the island keeps its clearance over everything (ISLAND_FLIES_OVER_EVERYTHING measures their points too).</summary>
        public const int BigCrags = 20, SmallCrags = 84;
        public const float CragDeepest = 37f;

        static List<(float x, float y, float z)> AddCrags(Make m, int seed)
        {
            var tips = new List<(float x, float y, float z)>();
            var placed = new List<(float x, float z, float r)>();
            var lanterns = Lanterns(seed);
            int bigs = 0, smalls = 0, s = seed + 61;
            for (int i = 0; i < 3000 && (bigs < BigCrags || smalls < SmallCrags); i++)
            {
                bool big = bigs < BigCrags;
                float theta = DesertNoise.Hash01(i, 1, s) * 2f * (float)Math.PI;
                float u = big ? 0.17f + DesertNoise.Hash01(i, 2, s) * 0.60f : 0.15f + DesertNoise.Hash01(i, 2, s) * 0.75f;
                float h3 = DesertNoise.Hash01(i, 3, s), h4 = DesertNoise.Hash01(i, 4, s);
                float length = big ? 6f + h3 * 10f : 1.4f + h3 * 3.6f, radius = big ? 2.0f + h4 * 3.0f : 0.45f + h4 * 1.0f;
                UnderPoint(theta, u, seed, out float x, out float depth, out float z);
                length = Math.Min(length, CragDeepest - depth);
                if (length < (big ? 4f : 1.2f) || !DesertIsland.OverPlate(x, z, -(radius * 2.1f + 0.5f))) continue;
                bool crowded = false;
                foreach (var p in placed)
                {
                    float apart = (radius + p.r) * (big ? 0.85f : 0.55f);
                    if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < apart * apart) { crowded = true; break; }
                }
                foreach (var l in lanterns) { float apart = radius * 2.1f + length * 0.2f + 1.4f; crowded |= (l.x - x) * (l.x - x) + (l.z - z) * (l.z - z) < apart * apart; }          // nothing hangs through a lantern (a spur leans)
                if (crowded) continue;
                placed.Add((x, z, radius));
                tips.Add(Crag(m, seed, s + i * 7, x, z, u, depth, length, radius, big ? 11 : 7, big ? 11 : 6));
                if (big) bigs++; else smalls++;
            }
            return tips;
        }

        /// <summary>One spur: rings of rough rock from a wide foot sunk into the underside down to a point that leans to one side, with a knuckle here and there; closed at the top inside the rock.
        /// Returns its lowest point.</summary>
        static (float x, float y, float z) Crag(Make m, int seed, int s, float x, float z, float u, float depth, float length, float radius, int sides, int rings)
        {
            float deckY = DesertIsland.DeckY;
            // the foot is sunk into the rock all round (the underside slopes: it is looked at on a circle round the spur)
            float top = depth - (1.0f + radius * 0.95f);
            for (int q = 0; q < 8; q++) { float aq = q * (float)Math.PI / 4f; top = Math.Min(top, SurfaceDepth(x + (float)Math.Cos(aq) * radius * 1.6f, z + (float)Math.Sin(aq) * radius * 1.6f, seed) - 0.6f); }
            top = Math.Max(0.8f, top);
            float bottom = depth + length, height = bottom - top;
            float lean = DesertNoise.Hash01(1, 0, s) * 2f * (float)Math.PI, leanBy = length * (0.04f + 0.16f * DesertNoise.Hash01(2, 0, s));
            float twist = (DesertNoise.Hash01(3, 0, s) - 0.5f) * 1.2f;
            int first = m.x.Count;
            for (int j = 0; j < rings; j++)
            {
                float t = j / (float)rings;
                float flare = t < 0.12f ? 1.16f : 1f, knuckle = DesertNoise.Hash01(j, 1, s) > 0.72f ? 1.22f : 1f;
                float rr = radius * (float)Math.Pow(1f - t, 0.72) * flare * knuckle * (0.86f + 0.28f * DesertNoise.Hash01(j, 2, s));
                float ox = x + (float)Math.Cos(lean) * leanBy * t * t, oz = z + (float)Math.Sin(lean) * leanBy * t * t;
                float d = top + height * t;
                for (int i = 0; i < sides; i++)
                {
                    float ang = i * 2f * (float)Math.PI / sides + twist * t;
                    float rv = rr * (0.70f + 0.58f * DesertNoise.Hash01(i, 10 + j, s));
                    float dv = j == 0 ? d : d + (DesertNoise.Hash01(i, 40 + j, s) - 0.5f) * height / rings * 0.7f;
                    float vx = ox + (float)Math.Cos(ang) * rv, vz = oz + (float)Math.Sin(ang) * rv;
                    RockColour(vx, vz, u, dv, seed, out float cr, out float cg, out float cb);
                    float shade = 1.04f - 0.24f * t;
                    m.Vert(vx, deckY - dv, vz, cr * shade, cg * shade, cb * shade);
                }
            }
            float tx = x + (float)Math.Cos(lean) * leanBy, tz = z + (float)Math.Sin(lean) * leanBy;
            RockColour(tx, tz, u, bottom, seed, out float er, out float eg, out float eb);
            int tip = m.Vert(tx, deckY - bottom, tz, er * 0.8f, eg * 0.8f, eb * 0.8f);
            RockColour(x, z, u, top, seed, out float mr, out float mg, out float mb);
            int middle = m.Vert(x, deckY - top, z, mr, mg, mb);
            for (int j = 0; j + 1 < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    int n = (i + 1) % sides, a = first + j * sides + i, bb = first + j * sides + n, c = first + (j + 1) * sides + n, d = first + (j + 1) * sides + i;
                    m.Tri(a, bb, c); m.Tri(a, c, d);          // the same way round as the underside: a ring over the next one
                }
            for (int i = 0; i < sides; i++)
            {
                int n = (i + 1) % sides;
                m.Tri(first + (rings - 1) * sides + i, first + (rings - 1) * sides + n, tip);
                m.Tri(middle, first + n, first + i);          // the foot, closed, looks up inside the rock
            }
            return (tx, deckY - bottom, tz);
        }

        // ------------------------------------------------------------------ the torn rim
        /// <summary>Rock that juts out of the lip, so that the outline of the island is torn and not ruled: at the very lip slabs of the deck's own ground that go on past it (their tops, the triangles
        /// before <see cref="Body.lipFirst"/>, are drawn as the ground is), under them ledges a metre or so out (on both one can stand, and jump back up, and the island carries one there), and lower
        /// and further out the bulges, which are only seen. Where nothing may jut (the ropes, the lift, the slide, the planes) the ground is only chipped (<see cref="LipChips"/>).</summary>
        public sealed class Rimwork { public Body slabs, ledges, bulges, chips; }

        public const int RimSlabs = 130, RimLedges = 70, RimBulges = 40;
        /// <summary>How far past the edge a slab of the lip, a ledge and a bulge reach at most (m).</summary>
        public const float SlabOut = 1.1f, LedgeOut = 1.4f, BulgeOut = 9f;
        /// <summary>The top of a ledge is this far under the deck at least (m), that of a bulge at least <see cref="BulgeTop"/>; a slab of the lip comes up to <see cref="SlabRise"/> over the deck.</summary>
        public const float LedgeTop = 0.3f, BulgeTop = 2.8f, SlabRise = 0.04f;
        /// <summary>How far past the edge a chip of the paving reaches at most (m): less than the gap the platform of the lift leaves (<see cref="DesertLift.PlatformX0"/>).</summary>
        public const float ChipOut = 0.27f;

        public static Rimwork Rim(int seed)
        {
            var ledges = Buttresses(seed, seed + 91, RimLedges, LedgeTop, 0.55f, 1.3f, 2.6f, 2.2f, 4.2f, 0.45f, LedgeOut, 10, 5);
            var bulges = Buttresses(seed, seed + 97, RimBulges, BulgeTop, 5.5f, 2.4f, 7.2f, 6f, 11f, 1.6f, BulgeOut, 13, 7);          // big and uneven: from below they break the rounded rectangle of the deck
            return new Rimwork { slabs = LipSlabs(seed), ledges = ledges, bulges = bulges, chips = LipChips(seed) };
        }

        /// <summary>The length of the edge of the plateau walked round (m).</summary>
        public static float EdgeLength => 2f * (DesertIsland.PlateauX1 - DesertIsland.PlateauX0 + DesertIsland.PlateauZ1 - DesertIsland.PlateauZ0 - 4f * DesertIsland.CornerRadius) + 2f * (float)Math.PI * DesertIsland.CornerRadius;

        /// <summary>The point of the edge <paramref name="s"/> m round it (from the west end of the south side, going east and on counter-clockwise) and the way out there.</summary>
        public static void EdgeAt(float s, out float x, out float z, out float outX, out float outZ)
        {
            float round = DesertIsland.CornerRadius, x0 = DesertIsland.PlateauX0 + round, x1 = DesertIsland.PlateauX1 - round, z0 = DesertIsland.PlateauZ0 + round, z1 = DesertIsland.PlateauZ1 - round;
            float wide = x1 - x0, deep = z1 - z0, bend = round * (float)Math.PI * 0.5f, whole = EdgeLength;
            s -= (float)Math.Floor(s / whole) * whole;
            for (int side = 0; side < 4; side++)
            {
                float straight = (side & 1) == 0 ? wide : deep, turn = (side - 1) * (float)Math.PI * 0.5f;          // the way out of this side
                outX = (float)Math.Round(Math.Cos(turn)); outZ = (float)Math.Round(Math.Sin(turn));
                float cx = side == 0 || side == 3 ? x0 : x1, cz = side < 2 ? z0 : z1;                              // the centre of the corner this side begins at
                if (s < straight) { x = cx + outX * round - outZ * s; z = cz + outZ * round + outX * s; return; }
                s -= straight;
                cx = side < 2 ? x1 : x0; cz = side == 0 || side == 3 ? z0 : z1;                                     // and of the one it ends at
                if (s < bend || side == 3)
                {
                    float angle = turn + s / round;
                    outX = (float)Math.Cos(angle); outZ = (float)Math.Sin(angle);
                    x = cx + outX * round; z = cz + outZ * round; return;
                }
                s -= bend;
            }
            x = z = outX = outZ = 0f;          // not reached: the fourth side ends the walk
        }

        /// <summary>May the paving be chipped round this point of the edge, a piece <paramref name="half"/> m to each side of it? Only where the slabs of the lip keep away, and not where the chute of the slide, the
        /// jetty, a rope of the men or a lantern's chain goes over.</summary>
        static bool ChipsHere(float x, float z, float half, List<Lantern> lanterns)
        {
            if (!DesertIslandScenery.RimTaken(x, z, 3f)) return false;
            if (x > DesertIsland.PlateauX1 - 1f && Math.Abs(z - DesertSlide.MountZ) < DesertSlide.Width * 0.5f + DesertSlide.Thickness + 0.5f + half) return false;
            if (z < DesertIsland.PlateauZ0 + 1f)
            {
                if (Math.Abs(x - DesertIsland.JettyX) < DesertIsland.JettyHalfWidth + 0.4f + half) return false;
                for (int k = 0; k < DesertIsland.MaxMen; k++) if (Math.Abs(x - DesertIsland.AnchorX(k)) < 0.35f + half) return false;
            }
            foreach (var l in lanterns) { float apart = half + 0.8f; if ((l.x - x) * (l.x - x) + (l.z - z) * (l.z - z) < apart * apart) return false; }
            return true;
        }

        /// <summary>The paving where nothing may jut, chipped: short broken pieces of the deck's own ground that go a few centimetres past the edge, a hair under it, so that no stretch of the edge is a ruled
        /// line. Their inner half lies under the deck. Closed.</summary>
        static Body LipChips(int seed)
        {
            const int Points = 9;
            int s = seed + 93;
            var m = new Make();
            var tops = new List<int>();
            var lanterns = Lanterns(seed);
            float deckY = DesertIsland.DeckY, whole = EdgeLength, at = 0f;
            for (int i = 0; at < whole - 0.4f; i++)
            {
                float H(int k) => DesertNoise.Hash01(i, k, s);
                float length = Math.Min(0.45f + 1.15f * H(1) * H(1), whole - at - 0.02f), from = at;
                at += length + (H(2) < 0.12f ? 0.03f + 0.09f * H(3) : -0.015f);          // most lie one against the next; here and there a notch
                EdgeAt(from + length * 0.5f, out float mx, out float mz, out _, out _);
                if (!ChipsHere(mx, mz, length * 0.5f, lanterns)) continue;
                float out0 = H(4) < 0.22f ? 0.035f : 0.09f + 0.14f * H(5);           // some are broken off almost at the edge
                // thin, with an upright face of an even height: thick and cut deep from point to point, from the platform of the lift they hung under the lip like a row of dark tiles
                float top = 0.008f + 0.01f * H(6) + (i & 1) * 0.004f, thick = 0.07f + 0.06f * H(7);
                var ring = new int[5][];
                for (int k = 0; k < ring.Length; k++) ring[k] = new int[Points];
                for (int j = 0; j < Points; j++)
                {
                    bool end = j == 0 || j == Points - 1;
                    float along = from + length * (j + (end ? 0f : (H(10 + j) - 0.5f) * 0.7f)) / (Points - 1);
                    float past = out0 + (H(30 + j) - 0.5f) * 0.11f;
                    if (end) past *= 0.3f + 0.6f * H(50 + j);                           // the corners are knocked off
                    past = Math.Max(0.015f, Math.Min(ChipOut, past));
                    float droop = 0.004f + 0.016f * H(70 + j) * H(70 + j), tall = thick * (0.85f + 0.3f * H(90 + j));
                    EdgeAt(along, out float ex, out float ez, out float ox, out float oz);
                    int Put(float outward, float depth, float shade)
                    {
                        float px = ex + ox * outward, pz = ez + oz * outward;
                        RockColour(px, pz, 1f, Math.Max(0.2f, depth), seed, out float cr, out float cg, out float cb);
                        return m.Vert(px, deckY - depth, pz, cr * shade, cg * shade, cb * shade);
                    }
                    ring[0][j] = Put(-0.5f, top, 1.05f);                                   // under the deck
                    ring[1][j] = Put(0f, top, 1.05f);                                      // at its edge
                    ring[2][j] = Put(past, top + droop, 1.05f);                            // the broken lip
                    ring[3][j] = Put(past * 0.8f - 0.02f, top + droop + tall, 0.95f + 0.12f * H(110 + j));
                    ring[4][j] = Put(-0.3f, top + thick + 0.12f, 0.9f);                    // and back into the rock
                }
                for (int j = 0; j + 1 < Points; j++)
                    for (int k = 0; k < ring.Length; k++)
                    {
                        int[] a = ring[k], b = ring[(k + 1) % ring.Length];
                        if (k < 2) { tops.Add(a[j]); tops.Add(a[j + 1]); tops.Add(b[j + 1]); tops.Add(a[j]); tops.Add(b[j + 1]); tops.Add(b[j]); }          // seen from above, as the deck
                        else { m.Tri(a[j], a[j + 1], b[j + 1]); m.Tri(a[j], b[j + 1], b[j]); }
                    }
                const int last = Points - 1;
                for (int k = 1; k + 1 < ring.Length; k++)
                {
                    m.Tri(ring[0][0], ring[k][0], ring[k + 1][0]);
                    m.Tri(ring[0][last], ring[k + 1][last], ring[k][last]);
                }
            }
            int lipFirst = tops.Count / 3;
            tops.AddRange(m.t);
            return new Body { x = m.x.ToArray(), y = m.y.ToArray(), z = m.z.ToArray(), r = m.r.ToArray(), g = m.g.ToArray(), b = m.b.ToArray(), a = m.a.ToArray(), tris = tops.ToArray(),
                lipFirst = lipFirst, tipX = new float[0], tipY = new float[0], tipZ = new float[0] };
        }

        /// <summary>The slabs of the lip: from the deck the ledges are hidden by the edge itself, which stayed a ruled line. Each is a ragged plate that comes out from under the deck, a hair over it
        /// where it crosses the edge (so that the line is covered) and up to <see cref="SlabOut"/> m past it, with a broken face of rock under it. Closed.</summary>
        static Body LipSlabs(int seed)
        {
            const int Sides = 28;
            int s = seed + 89;
            var m = new Make();
            var tops = new List<int>();
            var placed = new List<(float x, float z, float r)>();
            var lanterns = Lanterns(seed);
            float cx = DesertIsland.PlateauCentreX, cz = DesertIsland.PlateauCentreZ, deckY = DesertIsland.DeckY;
            float H(int i, int k) => DesertNoise.Hash01(i, k, s);
            for (int i = 0, made = 0; i < 3000 && made < RimSlabs; i++)
            {
                float theta = H(i, 1) * 2f * (float)Math.PI, c = (float)Math.Cos(theta), sn = (float)Math.Sin(theta);
                float radius = 0.9f + H(i, 2) * H(i, 2), reach = 0.25f + (SlabOut - 0.25f) * H(i, 3);
                float k = EdgeRadius(theta) + reach - radius, x = cx + c * k, z = cz + sn * k;
                if (DesertIslandScenery.RimTaken(x, z, radius * 1.35f) || DesertIslandScenery.InAFall(x, z, radius * 1.2f, seed)) continue;
                bool crowded = false;
                foreach (var p in placed) { float apart = (radius + p.r) * 0.55f; if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < apart * apart) { crowded = true; break; } }
                foreach (var l in lanterns) { float apart = radius * 1.2f + 1.4f; crowded |= (l.x - x) * (l.x - x) + (l.z - z) * (l.z - z) < apart * apart; }
                if (crowded) continue;
                placed.Add((x, z, radius));
                made++;
                int q = s + 7919 + i * 17;
                float Q(int a, int b) => DesertNoise.Hash01(a, b, q);
                float own = (Q(0, 9) - 0.5f) * 0.012f, tall = 0.7f + 0.9f * Q(0, 11), spin = Q(0, 5) * 6.2832f;
                var ox = new float[Sides]; var oz = new float[Sides]; var od = new float[Sides];
                // how far under the deck the top lies at a point: sunk well under it inward, just over it from the edge on (each slab a hair higher or lower, so that two that cross do not flicker)
                float Top(float px, float pz, int v) => Math.Max(-SlabRise, DesertNoise.Lerp(0.07f, -0.024f, DesertNoise.Smooth(-0.55f, 0.05f, DesertIsland.RoundedBox(px, pz))) + (Q(v, 3) - 0.5f) * 0.016f + own);
                int Put(float px, float pz, float d, float shade)
                {
                    RockColour(px, pz, 1f, Math.Max(0.2f, d), seed, out float cr, out float cg, out float cb);
                    return m.Vert(px, deckY - d, pz, cr * shade, cg * shade, cb * shade);
                }
                for (int v = 0; v < Sides; v++)
                {
                    float ang = spin + (v + (Q(v, 4) - 0.5f) * 0.7f) * 2f * (float)Math.PI / Sides;
                    float rv = radius * (0.66f + 0.34f * Q(v / 4, 6) + 0.18f * Q(v / 2, 14) + 0.13f * Q(v, 7));          // broken at three scales: a few great pieces, notches in them, chips
                    float px = x + (float)Math.Cos(ang) * rv, pz = z + (float)Math.Sin(ang) * rv;
                    InsideBy(ref px, ref pz, SlabOut);
                    ox[v] = px; oz[v] = pz; od[v] = Top(px, pz, v);
                }
                float mx = x, mz = z;
                InsideBy(ref mx, ref mz, SlabOut - 0.2f);
                int middle = Put(mx, mz, Top(mx, mz, 97), 1.05f);
                var inner = new int[Sides]; var outer = new int[Sides]; var waist = new int[Sides]; var foot = new int[Sides];
                for (int v = 0; v < Sides; v++)
                {
                    float ix = mx + (ox[v] - mx) * 0.55f, iz = mz + (oz[v] - mz) * 0.55f;
                    inner[v] = Put(ix, iz, Top(ix, iz, v + 31), 1.05f);
                    outer[v] = Put(ox[v], oz[v], od[v], 1.02f);
                    float at = 0.82f + 0.16f * Q(v, 15), wx = mx + (ox[v] - mx) * at, wz = mz + (oz[v] - mz) * at;
                    waist[v] = Put(wx, wz, od[v] + 0.15f + 0.25f * Q(v, 8), 0.8f + 0.3f * Q(v, 12));
                    float fx = mx - c * radius * 0.35f + (ox[v] - mx) * 0.6f, fz = mz - sn * radius * 0.35f + (oz[v] - mz) * 0.6f;
                    InsideBy(ref fx, ref fz, SlabOut);
                    foot[v] = Put(fx, fz, od[v] + tall * (0.45f + 0.25f * Q(v, 10)), 0.72f + 0.3f * Q(v, 13));
                }
                float tx = mx - c * radius * 0.85f, tz = mz - sn * radius * 0.85f;
                int tip = Put(tx, tz, tall + 0.15f, 0.8f);
                for (int v = 0; v < Sides; v++)
                {
                    int n = (v + 1) % Sides;
                    tops.Add(middle); tops.Add(inner[n]); tops.Add(inner[v]);          // as the deck: seen from above
                    tops.Add(inner[v]); tops.Add(inner[n]); tops.Add(outer[n]);
                    tops.Add(inner[v]); tops.Add(outer[n]); tops.Add(outer[v]);
                    m.Tri(outer[v], outer[n], waist[n]); m.Tri(outer[v], waist[n], waist[v]);          // a ring over the next one
                    m.Tri(waist[v], waist[n], foot[n]); m.Tri(waist[v], foot[n], foot[v]);
                    m.Tri(foot[v], foot[n], tip);
                }
            }
            int lipFirst = tops.Count / 3;
            tops.AddRange(m.t);
            return new Body { x = m.x.ToArray(), y = m.y.ToArray(), z = m.z.ToArray(), r = m.r.ToArray(), g = m.g.ToArray(), b = m.b.ToArray(), a = m.a.ToArray(), tris = tops.ToArray(),
                lipFirst = lipFirst, tipX = new float[0], tipY = new float[0], tipZ = new float[0] };
        }

        /// <summary>So many solids of rock round the rim: their tops <paramref name="topMin"/> to topMin + <paramref name="topSpread"/> m under the deck, radius <paramref name="radiusMin"/> to
        /// <paramref name="radiusMax"/>, height <paramref name="tallMin"/> to tallMin + <paramref name="tallSpread"/>, reaching past the edge between <paramref name="outMin"/> and <paramref name="outMax"/>.
        /// Each narrows downwards and leans in, so that its foot is lost in the lip.</summary>
        static Body Buttresses(int seed, int s, int count, float topMin, float topSpread, float radiusMin, float radiusMax, float tallMin, float tallSpread, float outMin, float outMax, int sides, int rings)
        {
            var m = new Make();
            var placed = new List<(float x, float z, float r)>();
            var lanterns = Lanterns(seed);
            float cx = DesertIsland.PlateauCentreX, cz = DesertIsland.PlateauCentreZ, deckY = DesertIsland.DeckY;
            for (int i = 0, made = 0; i < 2000 && made < count; i++)
            {
                float theta = DesertNoise.Hash01(i, 1, s) * 2f * (float)Math.PI, c = (float)Math.Cos(theta), sn = (float)Math.Sin(theta);
                float h2 = DesertNoise.Hash01(i, 2, s);
                float radius = radiusMin + (radiusMax - radiusMin) * h2 * h2;
                float reach = outMin + (outMax - outMin) * DesertNoise.Hash01(i, 3, s);
                float k = EdgeRadius(theta) + reach - radius;
                float x = cx + c * k, z = cz + sn * k;
                if (DesertIslandScenery.RimTaken(x, z, radius * 1.35f) || DesertIslandScenery.InAFall(x, z, radius * 1.2f, seed)) continue;
                bool crowded = false;
                foreach (var p in placed) { float apart = (radius + p.r) * 0.55f; if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < apart * apart) { crowded = true; break; } }
                foreach (var l in lanterns) { float apart = radius * 1.2f + 1.4f; crowded |= (l.x - x) * (l.x - x) + (l.z - z) * (l.z - z) < apart * apart; }          // nothing round a lantern's chain
                if (crowded) continue;
                placed.Add((x, z, radius));
                made++;
                float top = topMin + topSpread * DesertNoise.Hash01(i, 4, s), tall = tallMin + tallSpread * DesertNoise.Hash01(i, 5, s), twist = (DesertNoise.Hash01(i, 6, s) - 0.5f) * 1.4f;
                int first = m.x.Count;
                int q = s + i * 13;
                for (int j = 0; j < rings; j++)
                {
                    float t = j / (float)rings;
                    float rr = radius * (j == 0 ? 0.86f : (1f - (float)Math.Pow(t, 1.5)) * (DesertNoise.Hash01(j, 7, q) > 0.7f ? 1.15f : 1f));
                    float back = t * t * radius * 0.95f;          // the foot leans back into the lip
                    float ox = x - c * back, oz = z - sn * back, d = top + tall * t;
                    for (int v = 0; v < sides; v++)
                    {
                        float ang = v * 2f * (float)Math.PI / sides + twist * t;
                        float rv = rr * (0.72f + 0.55f * DesertNoise.Hash01(v, 20 + j, q));
                        float dv = j == 0 ? d + 0.35f * DesertNoise.Hash01(v, 41, q) : d + (DesertNoise.Hash01(v, 50 + j, q) - 0.5f) * tall / rings * 0.65f;
                        float vx = ox + (float)Math.Cos(ang) * rv, vz = oz + (float)Math.Sin(ang) * rv;
                        InsideBy(ref vx, ref vz, outMax);
                        RockColour(vx, vz, 1f, dv, seed, out float cr, out float cg, out float cb);
                        float shade = (1.06f - 0.2f * t) * (0.86f + 0.28f * DesertNoise.Hash01(v, 70 + j, q));
                        m.Vert(vx, deckY - dv, vz, cr * shade, cg * shade, cb * shade);
                    }
                }
                float bx = x - c * radius * 0.95f, bz = z - sn * radius * 0.95f;
                RockColour(bx, bz, 1f, top + tall, seed, out float er, out float eg, out float eb);
                int tip = m.Vert(bx, deckY - top - tall, bz, er * 0.8f, eg * 0.8f, eb * 0.8f);
                float mx = x, mz = z;
                InsideBy(ref mx, ref mz, outMax);
                RockColour(mx, mz, 1f, top, seed, out float mr, out float mg, out float mb);
                int middle = m.Vert(mx, deckY - top - 0.05f, mz, mr * 1.1f, mg * 1.1f, mb * 1.1f);
                for (int j = 0; j + 1 < rings; j++)
                    for (int v = 0; v < sides; v++)
                    {
                        int n = (v + 1) % sides, a = first + j * sides + v, bb = first + j * sides + n, cc = first + (j + 1) * sides + n, dd = first + (j + 1) * sides + v;
                        m.Tri(a, bb, cc); m.Tri(a, cc, dd);          // as the spurs: a ring over the next one
                    }
                for (int v = 0; v < sides; v++)
                {
                    int n = (v + 1) % sides;
                    m.Tri(first + (rings - 1) * sides + v, first + (rings - 1) * sides + n, tip);
                    m.Tri(middle, first + n, first + v);          // the top, closed, looks up
                }
            }
            return new Body { x = m.x.ToArray(), y = m.y.ToArray(), z = m.z.ToArray(), r = m.r.ToArray(), g = m.g.ToArray(), b = m.b.ToArray(), a = m.a.ToArray(), tris = m.t.ToArray(),
                tipX = new float[0], tipY = new float[0], tipZ = new float[0] };
        }

        /// <summary>Draws a point of the plan towards the middle of the island until it is no more than <paramref name="reach"/> m past the edge.</summary>
        static void InsideBy(ref float x, ref float z, float reach)
        {
            for (int i = 0; i < 400 && DesertIsland.RoundedBox(x, z) > reach; i++)
            {
                x = DesertIsland.PlateauCentreX + (x - DesertIsland.PlateauCentreX) * 0.996f;
                z = DesertIsland.PlateauCentreZ + (z - DesertIsland.PlateauCentreZ) * 0.996f;
            }
        }

        // ------------------------------------------------------------------ what floats beside it
        /// <summary>How many shapes the lumps of rock that float beside the island come in, and how far one reaches from its middle at scale 1 (m).</summary>
        public const int ShardShapes = 4;
        public const float ShardReach = 1.9f;

        /// <summary>A lump of rock torn off the island, in its own frame (scale 1: about 1.5 m to each side of the middle, a broken crown of dry earth just over y = 0.3 and a jagged point down to about -2.4), closed.
        /// <paramref name="shape"/> (0 to <see cref="ShardShapes"/> - 1) picks which.</summary>
        public static Body Shard(int seed, int shape)
        {
            var m = new Make();
            int s = seed + 131 + shape * 29;
            const int Sides = 20, Rings = 11;
            float[] profileY = { 0.26f, 0.02f, -0.42f, -0.98f, -1.55f, -2.02f };
            float[] profileR = { 0.92f, 1.40f, 1.20f, 0.84f, 0.55f, 0.26f };
            float leanX = (DesertNoise.Hash01(shape, 1, s) - 0.5f) * 0.9f, leanZ = (DesertNoise.Hash01(shape, 2, s) - 0.5f) * 0.9f, twist = (DesertNoise.Hash01(shape, 3, s) - 0.5f) * 1.1f;
            float shiftX = shape * 23f - 31f, shiftZ = 17f - shape * 19f, deep = 5f + shape * 4f;          // where its colours are taken from in the layers of the rock
            for (int j = 0; j < Rings; j++)
            {
                float at = j * (profileY.Length - 1f) / (Rings - 1);
                int k = Math.Min((int)at, profileY.Length - 2);
                float u = at - k, ringY = DesertNoise.Lerp(profileY[k], profileY[k + 1], u), ringR = DesertNoise.Lerp(profileR[k], profileR[k + 1], u);
                float t = -Math.Min(0f, ringY) / 2f, shelf = DesertNoise.Hash01(j, 4, s) > 0.72f ? 1.14f : 1f;
                for (int i = 0; i < Sides; i++)
                {
                    float ang = i * 2f * (float)Math.PI / Sides + twist * t, c = (float)Math.Cos(ang), sn = (float)Math.Sin(ang);
                    // ribs that run down the whole lump, bigger breaks that come and go, and chips
                    float rib = 0.70f + 0.62f * DesertNoise.Fbm(c * 1.7f + shape * 7f, sn * 1.7f - ringY * 0.35f, s + 1, 3);
                    float rv = ringR * rib * shelf * (0.88f + 0.24f * DesertNoise.Hash01(i, 10 + j, s));
                    float y = ringY + (DesertNoise.Hash01(i, 30 + j, s) - 0.5f) * 0.17f;
                    float x = c * rv + leanX * t, z = sn * rv + leanZ * t;
                    RockColour(shiftX + x * 3f, shiftZ + z * 3f, 0.8f, deep - y * 4f, seed, out float cr, out float cg, out float cb);
                    float shade = (1.05f - 0.22f * t) * (0.88f + 0.22f * DesertNoise.Hash01(i, 50 + j, s)) * (0.80f + 0.30f * rib);          // what sticks out catches the light
                    if (j == 0) { cr = 0.27f; cg = 0.215f; cb = 0.13f; shade = 0.86f + 0.28f * DesertNoise.Hash01(i, 60, s); }          // the earth that came away with it
                    m.Vert(x, y, z, cr * shade, cg * shade, cb * shade);
                }
            }
            int tip = m.Vert(leanX * 1.15f, -2.42f, leanZ * 1.15f, 0.18f, 0.12f, 0.08f);
            int crown = m.Vert(0f, 0.38f, 0f, 0.30f, 0.235f, 0.14f);
            for (int j = 0; j + 1 < Rings; j++)
                for (int i = 0; i < Sides; i++)
                {
                    int n = (i + 1) % Sides, a = j * Sides + i, bb = j * Sides + n, c = (j + 1) * Sides + n, d = (j + 1) * Sides + i;
                    m.Tri(a, bb, c); m.Tri(a, c, d);          // as the spurs: a ring over the next one
                }
            for (int i = 0; i < Sides; i++)
            {
                int n = (i + 1) % Sides;
                m.Tri((Rings - 1) * Sides + i, (Rings - 1) * Sides + n, tip);
                m.Tri(crown, n, i);          // the crown, closed, looks up
            }
            return new Body { x = m.x.ToArray(), y = m.y.ToArray(), z = m.z.ToArray(), r = m.r.ToArray(), g = m.g.ToArray(), b = m.b.ToArray(), a = m.a.ToArray(), tris = m.t.ToArray(),
                tipX = new float[0], tipY = new float[0], tipZ = new float[0] };
        }

        // ------------------------------------------------------------------ what hangs from it
        /// <summary>A root torn out of the turf of the edge: a line of points from inside the rock downwards, thinner towards its end.</summary>
        public sealed class Root { public float[] x, y, z; public float thick, thin; }

        public const int RootCount = 96;

        /// <summary>The roots that hang under the edge of the island: they come out of the rock near the rim and hang, wandering a little outwards, into the air under it. None near the mouth of the slide,
        /// and none south of the edge where the ropes of the men go out.</summary>
        public static List<Root> Roots(int seed)
        {
            var roots = new List<Root>();
            int s = seed + 71;
            float deckY = DesertIsland.DeckY;
            const int Points = 9;
            for (int i = 0; i < 600 && roots.Count < RootCount; i++)
            {
                float theta = DesertNoise.Hash01(i, 1, s) * 2f * (float)Math.PI, u = 0.84f + 0.14f * DesertNoise.Hash01(i, 2, s);
                UnderPoint(theta, u, seed, out float x, out float depth, out float z);
                if (x > DesertIsland.PlateauX1 - 9f && Math.Abs(z - DesertSlide.MountZ) < 6f) continue;
                float h = DesertNoise.Hash01(i, 3, s), length = Math.Min(2.5f + h * h * 13f, DesertIsland.Thickness - 3f - depth);
                if (length < 2f) continue;
                float outX = (float)Math.Cos(theta), outZ = (float)Math.Sin(theta);
                float drift = (DesertNoise.Hash01(i, 4, s) - 0.3f) * 0.32f, wander = 0.18f + 0.35f * DesertNoise.Hash01(i, 5, s), phase = DesertNoise.Hash01(i, 6, s) * 6.28f;
                var px = new float[Points]; var py = new float[Points]; var pz = new float[Points];
                int n = 0;
                float cx = x, cy = DesertIsland.DeckY - depth + 0.45f, cz = z, step = (length + 0.45f) / (Points - 1);
                for (int k = 0; k < Points; k++)
                {
                    if (!DesertIsland.OverPlate(cx, cz, 0.4f) || cz < DesertIsland.PlateauZ0 + 1.2f) break;
                    px[n] = cx; py[n] = cy; pz[n] = cz; n++;
                    float side = (float)Math.Sin(phase + k * 1.35f) * wander, fall = step * (0.82f + 0.3f * DesertNoise.Hash01(i, 20 + k, s));
                    cx += outX * drift * step - outZ * side; cz += outZ * drift * step + outX * side; cy -= fall;
                    // a root hangs in the air: where the rock under it comes lower than it, it is pushed out, and if that is not enough it drops under it
                    for (int push = 0; push < 4 && cy > deckY - SurfaceDepth(cx, cz, seed) - 0.15f; push++) { cx += outX * 0.5f; cz += outZ * 0.5f; }
                    cy = Math.Min(cy, deckY - SurfaceDepth(cx, cz, seed) - 0.15f);
                }
                if (n < 4) continue;
                Array.Resize(ref px, n); Array.Resize(ref py, n); Array.Resize(ref pz, n);
                roots.Add(new Root { x = px, y = py, z = pz, thick = 0.09f + 0.2f * DesertNoise.Hash01(i, 7, s) * (0.4f + h), thin = 0.018f });
            }
            return roots;
        }

        /// <summary>An iron lantern that hangs on a chain from the underside: where the chain is fixed (island frame) and how long it is, down to the top of the lantern.</summary>
        public struct Lantern { public float x, y, z, chain; }

        /// <summary>The height of a lantern under its chain (m).</summary>
        public const float LanternHeight = 1.6f;

        /// <summary>The lanterns: round the island, more of them on the south side, which is the side one sees when one comes to the climbing rope.</summary>
        public static List<Lantern> Lanterns(int seed)
        {
            var at = new (float degrees, float u, float chain)[] { (270f, 0.66f, 11f), (232f, 0.80f, 8f), (308f, 0.78f, 9f), (182f, 0.72f, 10f), (356f, 0.58f, 12f), (96f, 0.76f, 9f), (44f, 0.54f, 13f) };
            var list = new List<Lantern>();
            foreach (var (degrees, u, chain) in at)
            {
                // from a place where the rock round the chain does not come much lower than where it is fixed (not at the top of a steep face)
                float theta = degrees * (float)Math.PI / 180f, x = 0f, depth = 0f, z = 0f;
                for (int attempt = 0; attempt < 24; attempt++)
                {
                    float at_u = u + (attempt % 2 == 0 ? 1f : -1f) * 0.012f * ((attempt + 1) / 2);
                    UnderPoint(theta + 0.03f * (attempt / 8), at_u, seed, out x, out depth, out z);
                    float lowest = 0f;
                    for (int q = 0; q < 12; q++) { float aq = q * (float)Math.PI / 6f; lowest = Math.Max(lowest, SurfaceDepth(x + (float)Math.Cos(aq) * 1.3f, z + (float)Math.Sin(aq) * 1.3f, seed)); }
                    if (lowest <= depth + 1.0f) break;
                }
                float length = Math.Max(2f, Math.Min(chain, DesertIsland.Thickness - 2f - LanternHeight - depth));
                list.Add(new Lantern { x = x, y = DesertIsland.DeckY - depth, z = z, chain = length });
            }
            return list;
        }

        /// <summary>The colour of the deck at a point (a fraction u of the way to the edge): old paving round the cathedral and the churchyard, and towards the edge dry turf with patches of bare earth.
        /// (Linear colours, like those of the stones of the desert: a sandstone is 0.27 to 0.52 here.)</summary>
        static void DeckColour(float x, float z, float u, int seed, out float r, out float g, out float b, out float pave)
        {
            float n = DesertNoise.Fbm(x * 0.09f + 3f, z * 0.09f - 5f, seed + 21, 3);
            float patch = DesertNoise.Fbm(x * 0.035f - 9f, z * 0.035f + 4f, seed + 25, 3);
            float turfAt = DesertNoise.Smooth(0.80f, 1.0f, u + (n - 0.5f) * 0.30f);
            float turf = DesertNoise.Smooth(0.46f, 0.70f, patch);
            float paving = 0.80f + 0.34f * n;
            // dry earth with some dead turf: the green of the first island read from the hangar as a painted band
            float er = DesertNoise.Lerp(0.31f, 0.20f, turf), eg = DesertNoise.Lerp(0.23f, 0.20f, turf), eb = DesertNoise.Lerp(0.135f, 0.085f, turf);
            float grit = 0.86f + 0.28f * DesertNoise.Fbm(x * 0.55f - 2f, z * 0.55f + 13f, seed + 27, 2);
            r = DesertNoise.Lerp(0.36f * paving, er * grit, turfAt);
            g = DesertNoise.Lerp(0.33f * paving, eg * grit, turfAt);
            b = DesertNoise.Lerp(0.28f * paving, eb * grit, turfAt);
            pave = 1f - turfAt;          // slabs where the deck is paved, none on the turf and the bare earth of the edge
        }

        /// <summary>How much the rock hangs lower here than the bowl round it (-1 a hollow, 1 a bulge): the same noise that moves the underside (<see cref="Bowl"/>), so that
        /// the colour can darken the hollows (where the light does not reach) and let the bulges catch it.</summary>
        static float Relief(float x, float z, float u, int seed)
        {
            float t = 1f - Math.Max(0f, Math.Min(1f, u));
            float window = 4f * t * (1f - t);
            float rough = (DesertNoise.Fbm(x * 0.055f + 11f, z * 0.055f - 7f, seed + 5, 4) - 0.5f) * 2f;
            float ridges = (DesertNoise.Fbm(x * 0.17f - 3f, z * 0.17f + 19f, seed + 9, 2) - 0.5f) * 2f;
            float spur = Math.Max(0f, DesertNoise.Fbm(x * 0.038f + 31f, z * 0.038f - 17f, seed + 13, 3) - 0.54f);
            return window * Math.Max(-1f, Math.Min(1f, rough * 0.6f + ridges * 0.25f + spur * 4f));
        }

        // the colours of the layers: pale sandstone, rust red, brown, ochre, dark shale, a cream band (linear)
        static readonly float[] LayerR = { 0.50f, 0.37f, 0.25f, 0.44f, 0.15f, 0.58f };
        static readonly float[] LayerG = { 0.35f, 0.16f, 0.15f, 0.26f, 0.095f, 0.44f };
        static readonly float[] LayerB = { 0.20f, 0.085f, 0.095f, 0.11f, 0.07f, 0.29f };

        /// <summary>The colour of the rock at a depth (that of the bowl before its ledges): layers of different stone, each with a dark crevice where its steep face begins and a pale edge where it ends,
        /// darker towards the tip; thin beds inside them, patches, streaks that run down the rock (they depend on the place on the plan and not on the depth), darker hollows and lighter bulges, and
        /// dry earth with a little dead moss under the edge of the deck. <paramref name="strata"/> below 1 weakens the layers (on the level faces of the underside, <see cref="Flatness"/>).</summary>
        static void RockColour(float x, float z, float u, float depth, int seed, out float r, out float g, out float b, float strata = 1f)
        {
            float n = DesertNoise.Fbm(x * 0.07f + 5f, z * 0.07f + depth * 0.05f, seed + 33, 3);
            float streak = DesertNoise.Fbm(x * 0.30f + 9f, z * 0.30f - 4f, seed + 37, 2);
            float k = DesertNoise.Smooth(0f, DesertIsland.Thickness, depth);
            float phase = LayerPhase(x, z, depth, seed);
            int layer = (int)Math.Floor(phase);
            float f = phase - layer;
            int pick = Math.Min(LayerR.Length - 1, (int)(DesertNoise.Hash01(layer, 17, seed + 57) * LayerR.Length));
            float crevice = (f - 0.55f) / 0.085f, lipOfLedge = (f - 0.93f) / 0.07f;
            float light = 1f + ((1f - 0.46f * (float)Math.Exp(-crevice * crevice)) * (1f + 0.22f * (float)Math.Exp(-lipOfLedge * lipOfLedge)) - 1f) * strata;
            float fine = 0.5f + 0.5f * (float)Math.Sin(depth * 4.4f + streak * 7f + n * 3f);
            float hollow = 0.90f + 0.18f * Relief(x, z, u, seed);
            float s = (0.89f + 0.20f * n + 0.14f * (fine - 0.5f) * strata + 0.20f * (streak - 0.5f)) * hollow * light;          // (more of this and the shape of the rock drowns in blotches)
            float deep = DesertNoise.Lerp(1.08f, 0.62f, k);
            // each layer is a shade of the same rock: with the six colours at full strength, from straight under it the island looked like a painted map
            const float meanR = 0.38f, meanG = 0.245f, meanB = 0.142f;
            float own = 0.15f + 0.51f * strata;
            float r0 = DesertNoise.Lerp(meanR, LayerR[pick], own) * deep, g0 = DesertNoise.Lerp(meanG, LayerG[pick], own) * deep, b0 = DesertNoise.Lerp(meanB, LayerB[pick], own) * deep;
            float earth = (1f - DesertNoise.Smooth(0.4f, 5.5f, depth)) * DesertNoise.Smooth(0.28f, 0.60f, streak + (n - 0.5f) * 0.4f);
            r = DesertNoise.Lerp(r0 * s, 0.17f, earth * 0.82f);
            g = DesertNoise.Lerp(g0 * s, 0.15f, earth * 0.82f);
            b = DesertNoise.Lerp(b0 * s, 0.075f, earth * 0.82f);
        }
    }
}
