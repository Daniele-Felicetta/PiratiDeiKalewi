using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    // The rock of an island-ship: the player's island's shrunk to the ship's size, then worked so that it holds its floors.
    // Under the hold the rock is let down into a keel, so the hold never comes out of it; over the hull it is cut flat (a
    // sole), so the hull hangs clear of it and its guns look out over nothing; and the stairwell goes through it, a hole in
    // the deck and one in the underside. No engine; checked by tools/desertlab.
    public static partial class DesertSkyShips
    {
        /// <summary>The player's island's rock at an island's size: in plan about its own middle, with this island's own coast,
        /// in depth a little more, and with no paving anywhere.</summary>
        public static DesertIslandGen.Body Shrink(DesertIslandGen.Body b, DesertSkyIslands.Isle p)
        {
            float scale = p.scale, deep = scale * DesertSkyIslands.Deeper;
            (float[] x, float[] z) Across(float[] vx, float[] vz)
            {
                var ox = new float[vx.Length];
                var oz = new float[vz.Length];
                for (int i = 0; i < vx.Length; i++)
                {
                    float x = (vx[i] - DesertIsland.PlateauCentreX) * scale, z = (vz[i] - DesertIsland.PlateauCentreZ) * scale;
                    float coast = DesertSkyIslands.Coast(p, x, z);
                    ox[i] = x * coast;
                    oz[i] = z * coast;
                }
                return (ox, oz);
            }
            float[] Down(float[] v)
            {
                var o = new float[v.Length];
                for (int i = 0; i < v.Length; i++) o[i] = DesertIsland.DeckY + (v[i] - DesertIsland.DeckY) * deep;
                return o;
            }
            var (px, pz) = Across(b.x, b.z);
            var (tx, tz) = Across(b.tipX, b.tipZ);
            return new DesertIslandGen.Body
            {
                x = px, y = Down(b.y), z = pz,
                r = b.r, g = b.g, b = b.b, a = new float[b.x.Length], tris = b.tris,
                lipFirst = b.lipFirst, underFirst = b.underFirst, cragFirst = b.cragFirst,
                tipX = tx, tipY = Down(b.tipY), tipZ = tz
            };
        }

        /// <summary>How the rock is worked: the keel under the hold reaches this far beyond it at full depth and fades out over
        /// the next metres; the sole over the hull likewise; the knee is how softly either one bends into the rock (m).</summary>
        public const float KeelFull = 1.5f, KeelFade = 3f, SoleFull = 8.5f, SoleFade = 5f, Knee = 1.5f;
        /// <summary>The highest the underside may be under the hold (y).</summary>
        public static float KeelLine => HoldFloor - Slab - Keel;

        /// <summary>The ship's rock from its shrunk island: keel, sole and the stairwell's two holes.</summary>
        public static DesertIslandGen.Body Carve(DesertIslandGen.Body b)
        {
            var y = (float[])b.y.Clone();
            var under = new bool[b.x.Length];
            for (int t = b.underFirst * 3; t < b.tris.Length; t++) under[b.tris[t]] = true;
            for (int i = 0; i < y.Length; i++)
            {
                if (!under[i]) continue;
                float x = b.x[i], z = b.z[i];
                // the keel: nothing over the line under the hold
                float wk = 1f - DesertNoise.Smooth(KeelFull, KeelFull + KeelFade, OffRect(x, z, -HoldHalfX, HoldZ0, HoldHalfX, WellZ1));
                float k0 = KeelLine - Knee;
                if (wk > 0f && y[i] > k0)
                {
                    float s = y[i] - k0;
                    float to = k0 + Knee * (1f - (float)Math.Exp(-s / Knee));
                    y[i] += (to - y[i]) * wk;
                }
                // the sole: nothing under it over the hull
                float ws = 1f - DesertNoise.Smooth(SoleFull, SoleFull + SoleFade, OffRect(x, z, -HullHalfX, HullZ0 - Prow, HullHalfX, HullZ1));
                float s0 = Sole + Knee;
                if (ws > 0f && y[i] < s0)
                {
                    float s = s0 - y[i];
                    float to = s0 - Knee * (1f - (float)Math.Exp(-s / Knee));
                    y[i] += (to - y[i]) * ws;
                }
            }
            var worked = new DesertIslandGen.Body
            {
                x = b.x, y = y, z = b.z, r = b.r, g = b.g, b = b.b, a = b.a, tris = b.tris,
                lipFirst = b.lipFirst, underFirst = b.underFirst, cragFirst = b.cragFirst, tipX = b.tipX, tipY = b.tipY, tipZ = b.tipZ
            };
            return Pierce(worked, -WellHalfX, WellZ0, WellHalfX, WellZ1);
        }

        /// <summary>How far a point is outside a rectangle on the flat (0 inside).</summary>
        public static float OffRect(float x, float z, float x0, float z0, float x1, float z1)
        {
            float dx = Math.Max(Math.Max(x0 - x, x - x1), 0f), dz = Math.Max(Math.Max(z0 - z, z - z1), 0f);
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The body with a hole through it over a rectangle (seen from above): every triangle of the deck and of the
        /// underside cut back to the edge of it, its colours carried along. The lip is left alone. The order of the parts
        /// (deck, lip, underside, spurs) is kept.</summary>
        public static DesertIslandGen.Body Pierce(DesertIslandGen.Body b, float x0, float z0, float x1, float z1)
        {
            var v = new List<float[]>(b.x.Length + 256);
            for (int i = 0; i < b.x.Length; i++) v.Add(new[] { b.x[i], b.y[i], b.z[i], b.r[i], b.g[i], b.b[i], b.a[i] });
            var tris = new List<int>(b.tris.Length + 512);
            int lip = 0, underFirst = 0, cragFirst = 0;
            int count = b.tris.Length / 3;
            var poly = new List<float[]>(8);
            var next = new List<float[]>(8);
            for (int t = 0; t < count; t++)
            {
                if (t == b.lipFirst) lip = tris.Count / 3;
                if (t == b.underFirst) underFirst = tris.Count / 3;
                if (t == b.cragFirst) cragFirst = tris.Count / 3;
                int p = b.tris[t * 3], q = b.tris[t * 3 + 1], s = b.tris[t * 3 + 2];
                bool cut = t < b.lipFirst || t >= b.underFirst;
                float lx = Math.Min(b.x[p], Math.Min(b.x[q], b.x[s])), hx = Math.Max(b.x[p], Math.Max(b.x[q], b.x[s]));
                float lz = Math.Min(b.z[p], Math.Min(b.z[q], b.z[s])), hz = Math.Max(b.z[p], Math.Max(b.z[q], b.z[s]));
                if (!cut || hx <= x0 || lx >= x1 || hz <= z0 || lz >= z1)
                {
                    tris.Add(p); tris.Add(q); tris.Add(s);
                    continue;
                }
                // what is outside the rectangle, as four pieces that do not overlap: west, east, and north and south between them
                for (int piece = 0; piece < 4; piece++)
                {
                    poly.Clear();
                    poly.Add(v[p]); poly.Add(v[q]); poly.Add(v[s]);
                    switch (piece)
                    {
                        case 0: Clip(poly, next, 0, x0, true); break;
                        case 1: Clip(poly, next, 0, x1, false); break;
                        case 2: Clip(poly, next, 0, x0, false); Clip(poly, next, 0, x1, true); Clip(poly, next, 2, z0, true); break;
                        default: Clip(poly, next, 0, x0, false); Clip(poly, next, 0, x1, true); Clip(poly, next, 2, z1, false); break;
                    }
                    if (poly.Count < 3) continue;
                    int first = v.Count;
                    foreach (float[] c in poly) v.Add(c);
                    for (int k = 1; k + 1 < poly.Count; k++)
                    {
                        if (Area(poly[0], poly[k], poly[k + 1]) < 1e-6f) continue;
                        tris.Add(first); tris.Add(first + k); tris.Add(first + k + 1);
                    }
                }
            }
            var o = new DesertIslandGen.Body
            {
                x = new float[v.Count], y = new float[v.Count], z = new float[v.Count], r = new float[v.Count], g = new float[v.Count],
                b = new float[v.Count], a = new float[v.Count], tris = tris.ToArray(),
                lipFirst = lip, underFirst = underFirst, cragFirst = cragFirst, tipX = b.tipX, tipY = b.tipY, tipZ = b.tipZ
            };
            for (int i = 0; i < v.Count; i++)
            {
                float[] c = v[i];
                o.x[i] = c[0]; o.y[i] = c[1]; o.z[i] = c[2]; o.r[i] = c[3]; o.g[i] = c[4]; o.b[i] = c[5]; o.a[i] = c[6];
            }
            return o;
        }

        /// <summary>Keeps the part of a polygon on one side of the line where coordinate <paramref name="axis"/> (0 x, 2 z) is
        /// <paramref name="at"/>: below it if <paramref name="keepBelow"/>, above it if not.</summary>
        static void Clip(List<float[]> poly, List<float[]> scratch, int axis, float at, bool keepBelow)
        {
            scratch.Clear();
            for (int i = 0; i < poly.Count; i++)
            {
                float[] a = poly[i], c = poly[(i + 1) % poly.Count];
                bool ina = keepBelow ? a[axis] <= at : a[axis] >= at;
                bool inc = keepBelow ? c[axis] <= at : c[axis] >= at;
                if (ina) scratch.Add(a);
                if (ina != inc)
                {
                    float t = (at - a[axis]) / (c[axis] - a[axis]);
                    var m = new float[a.Length];
                    for (int k = 0; k < a.Length; k++) m[k] = a[k] + (c[k] - a[k]) * t;
                    m[axis] = at;
                    scratch.Add(m);
                }
            }
            poly.Clear();
            poly.AddRange(scratch);
        }

        static float Area(float[] a, float[] b, float[] c)
        {
            float ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], wx = c[0] - a[0], wy = c[1] - a[1], wz = c[2] - a[2];
            float cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
            return 0.5f * (float)Math.Sqrt(cx * cx + cy * cy + cz * cz);
        }

        // ------------------------------------------------------------------ what the lab asks of a rock

        /// <summary>Over a point of the plan, the highest and the lowest of the body's faces among the triangles
        /// [<paramref name="from"/>, <paramref name="to"/>) (y), or false if none is over it.</summary>
        public static bool Over(DesertIslandGen.Body b, int from, int to, float x, float z, out float highest, out float lowest)
        {
            highest = float.NegativeInfinity;
            lowest = float.PositiveInfinity;
            for (int t = from; t < to; t++)
            {
                int p = b.tris[t * 3], q = b.tris[t * 3 + 1], s = b.tris[t * 3 + 2];
                float ax = b.x[p], az = b.z[p], bx = b.x[q], bz = b.z[q], cx = b.x[s], cz = b.z[s];
                float d = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
                if (Math.Abs(d) < 1e-9f) continue;
                float u = ((bz - cz) * (x - cx) + (cx - bx) * (z - cz)) / d;
                float w = ((cz - az) * (x - cx) + (ax - cx) * (z - cz)) / d;
                float e = 1f - u - w;
                if (u < -1e-5f || w < -1e-5f || e < -1e-5f) continue;
                float y = u * b.y[p] + w * b.y[q] + e * b.y[s];
                highest = Math.Max(highest, y);
                lowest = Math.Min(lowest, y);
            }
            return highest > float.NegativeInfinity;
        }

        /// <summary>The underside of the rock (spurs included) over a point: its highest face and its lowest.</summary>
        public static bool Underside(DesertIslandGen.Body b, float x, float z, out float highest, out float lowest) =>
            Over(b, b.underFirst, b.TriangleCount, x, z, out highest, out lowest);
    }
}
