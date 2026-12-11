using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public enum BiomePropKind
    {
        Tuft = 0,
        Pebbles = 1,
        RockTan = 2,
        RockDark = 3,
        RockRed = 4,
        RockWhite = 5,
        BoulderTan = 6,
        BoulderDark = 7,
        BoulderRed = 8,
        Slab = 9,
        Cactus = 10,
        Barrel = 11,
        Bush = 12,
        DeadTree = 13,
        Bones = 14,
        Column = 15,
        Stele = 16,
        Cairn = 17,
        Tent = 18,
        FirePit = 19,
        Crate = 20,
        Well = 21,
        Obelisk = 22,
        Windmill = 23,
        Wagon = 24,
        Broadleaf = 25,
        Fir = 26,
        FrostFir = 27,
        MeadowGrass = 28,
        Wildflowers = 29,
        GlacierShard = 30,
        ForestFern = 31,
        OasisPalm = 32,
        RuinedArch = 33,
        Count = 34
    }

    /// <summary>
    /// Procedural stylized meshes for multi-biome scatter and landmarks:
    /// faceted rocks/boulders, stratified slabs, ribbed cacti, bleached ribs &amp; skulls,
    /// ruined arches, broken columns, obelisks, oasis palms, tents/campfires, glacial ice spires,
    /// pine clusters, ferns, wildflowers, and windmills.
    /// </summary>
    public static partial class BiomePropMeshes
    {
        private static readonly ArrayMesh[] Meshes = new ArrayMesh[(int)BiomePropKind.Count];
        private static readonly ArrayMesh[] LowMeshes = new ArrayMesh[(int)BiomePropKind.Count];
        private static ArrayMesh _rotorMesh;
        private static ArrayMesh _lakeCobbleMesh;
        private static readonly object LockObj = new();

        public static ArrayMesh CreateFacetedRock() => Get(BiomePropKind.RockTan, low: false);
        public static ArrayMesh CreateBranchedCactus() => Get(BiomePropKind.Cactus, low: false);

        public static bool HasLow(BiomePropKind kind) => kind switch
        {
            BiomePropKind.RockTan or BiomePropKind.RockDark or BiomePropKind.RockRed or BiomePropKind.RockWhite or
            BiomePropKind.BoulderTan or BiomePropKind.BoulderDark or BiomePropKind.BoulderRed or
            BiomePropKind.Cactus or BiomePropKind.Bush => true,
            _ => false
        };

        public static ArrayMesh Get(BiomePropKind kind, bool low = false)
        {
            int idx = (int)kind;
            if (idx < 0 || idx >= (int)BiomePropKind.Count) idx = 0;
            bool useLow = low && HasLow(kind);
            lock (LockObj)
            {
                ArrayMesh[] cache = useLow ? LowMeshes : Meshes;
                return cache[idx] ??= BuildMesh((BiomePropKind)idx, useLow);
            }
        }

        /// <summary>Where the rotor sits on the tower, in the windmill's own frame: the end of the shaft, ahead of the wall.</summary>
        public static readonly Vector3 WindmillHub = new(0f, 7.6f, 2.35f);

        public static ArrayMesh WindmillRotor()
        {
            lock (LockObj) { return _rotorMesh ??= BuildRotor(); }
        }

        public static ArrayMesh LakeCobble()
        {
            lock (LockObj) { return _lakeCobbleMesh ??= BuildRock(2327, Colors.White, Colors.White, true); }
        }

        public static void ClearCache()
        {
            lock (LockObj)
            {
                Array.Clear(Meshes, 0, Meshes.Length);
                Array.Clear(LowMeshes, 0, LowMeshes.Length);
                _rotorMesh = null;
                _lakeCobbleMesh = null;
                TreeMeshes.Clear();
                Array.Clear(LifeMeshes, 0, LifeMeshes.Length);
            }
        }

        private enum Surf { Stone = 0, Organic = 1, Plain = 2, Bark = 3, GlacialIce = 4 }

        private sealed class PropMeshBuilder
        {
            private readonly List<Vector3> _v = new();
            private readonly List<Vector3> _n = new();
            private readonly List<Color> _c = new();
            private readonly List<bool> _auto = new();
            private readonly List<Vector2> _uv = new();
            private readonly List<int> _t = new();
            private readonly float _surf;
            public float Emit;

            public int Count => _v.Count;

            public PropMeshBuilder(Surf surf = Surf.Plain) => _surf = (float)surf;

            public int V(Vector3 p, Color col, float sway = 0f)
            {
                col.A = sway;
                _v.Add(p); _n.Add(Vector3.Zero); _c.Add(col); _auto.Add(true);
                _uv.Add(new Vector2(Emit, _surf));
                return _v.Count - 1;
            }

            public int Vn(Vector3 p, Vector3 nrm, Color col, float sway = 0f)
            {
                col.A = sway;
                _v.Add(p); _n.Add(nrm.LengthSquared() > 1e-8f ? nrm.Normalized() : Vector3.Up);
                _c.Add(col); _auto.Add(false);
                _uv.Add(new Vector2(Emit, _surf));
                return _v.Count - 1;
            }

            // Godot front-face winding: (b-a) x (c-a) points opposite to outward normal
            public void TriOutward(int a, int b, int c, Vector3 outward)
            {
                Vector3 cross = (_v[b] - _v[a]).Cross(_v[c] - _v[a]);
                if (cross.Dot(outward) <= 0f) { _t.Add(a); _t.Add(b); _t.Add(c); }
                else { _t.Add(a); _t.Add(c); _t.Add(b); }
            }

            public void TriRaw(int a, int b, int c) { _t.Add(a); _t.Add(b); _t.Add(c); }

            public void Grid(int rings, int segs, Func<int, int, Vector3> pos, Func<int, int, Color> col, Func<int, Vector3> axis, Func<int, int, float> sway = null)
            {
                int b0 = _v.Count;
                for (int i = 0; i < rings; i++)
                    for (int j = 0; j < segs; j++)
                        V(pos(i, j), col(i, j), sway != null ? sway(i, j) : 0f);

                for (int i = 0; i < rings - 1; i++)
                    for (int j = 0; j < segs; j++)
                    {
                        int a = b0 + i * segs + j;
                        int b = b0 + (i + 1) * segs + j;
                        int c = b0 + (i + 1) * segs + (j + 1) % segs;
                        int d = b0 + i * segs + (j + 1) % segs;
                        Vector3 outward = (_v[a] + _v[c]) * 0.5f - axis(i);
                        TriOutward(a, b, c, outward);
                        TriOutward(a, c, d, outward);
                    }
            }

            public void Cap(int ringStart, int segs, Vector3 center, Vector3 outward, Color col, float sway = 0f)
            {
                int cc = V(center, col, sway);
                for (int j = 0; j < segs; j++)
                {
                    int a = ringStart + j;
                    int b = ringStart + (j + 1) % segs;
                    TriOutward(cc, a, b, outward);
                }
            }

            public ArrayMesh Done()
            {
                var acc = new Vector3[_v.Count];
                for (int i = 0; i < _t.Count; i += 3)
                {
                    Vector3 fn = (_v[_t[i + 2]] - _v[_t[i]]).Cross(_v[_t[i + 1]] - _v[_t[i]]);
                    acc[_t[i]] += fn;
                    acc[_t[i + 1]] += fn;
                    acc[_t[i + 2]] += fn;
                }
                for (int i = 0; i < _v.Count; i++)
                {
                    if (_auto[i])
                        _n[i] = acc[i].LengthSquared() > 1e-12f ? acc[i].Normalized() : Vector3.Up;
                }

                using var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
                arrays[(int)Mesh.ArrayType.Normal] = _n.ToArray();
                arrays[(int)Mesh.ArrayType.Color] = _c.ToArray();
                arrays[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
                arrays[(int)Mesh.ArrayType.Index] = _t.ToArray();

                var mesh = new ArrayMesh();
                if (_v.Count > 0 && _t.Count > 0)
                    mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                return mesh;
            }
        }

        private static Color C(float r, float g, float b) => new Color(r, g, b, 0f);
        private static Color Shade(Color c, float k) => new Color(c.R * k, c.G * k, c.B * k, c.A);

        private static float Hash2D(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
            }
        }

        private static float Noise2D(float x, float y, int seed)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash2D(ix, iy, seed), b = Hash2D(ix + 1, iy, seed);
            float c = Hash2D(ix, iy + 1, seed), d = Hash2D(ix + 1, iy + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Nz(Vector3 p, int seed) => Noise2D(p.X * 3.1f + p.Y * 1.7f + seed * 13.7f, p.Z * 3.1f - p.Y * 2.3f - seed * 7.1f, seed);

        private static Vector4[] RockPlanes(int seed, int n)
        {
            var rng = new Random(seed * 7919 + 13);
            var pl = new Vector4[n + 6];
            for (int i = 0; i < n; i++)
            {
                float y = (float)rng.NextDouble() * 2f - 1f;
                float a = (float)rng.NextDouble() * Mathf.Pi * 2f;
                float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                pl[i] = new Vector4(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r, 0.74f + (float)rng.NextDouble() * 0.30f);
            }
            pl[n] = new Vector4(1, 0, 0, 1.02f);
            pl[n + 1] = new Vector4(-1, 0, 0, 1.02f);
            pl[n + 2] = new Vector4(0, 1, 0, 0.96f + (float)rng.NextDouble() * 0.06f);
            pl[n + 3] = new Vector4(0, -1, 0, 1.02f);
            pl[n + 4] = new Vector4(0, 0, 1, 1.02f);
            pl[n + 5] = new Vector4(0, 0, -1, 1.02f);
            return pl;
        }

        private static float RockRadius(Vector3 dir, Vector4[] pl, out int which)
        {
            float sum = 0f, best = 99f;
            which = 0;
            const float s = 20f;
            for (int i = 0; i < pl.Length; i++)
            {
                float d = pl[i].X * dir.X + pl[i].Y * dir.Y + pl[i].Z * dir.Z;
                float r = d > 0.05f ? Mathf.Min(pl[i].W / d, 20f) : 20f;
                sum += Mathf.Exp(-s * r);
                if (r < best) { best = r; which = i; }
            }
            return Mathf.Min(-Mathf.Log(Mathf.Max(sum, 1e-30f)) / s, 1.25f);
        }

        private static void Blob(PropMeshBuilder m, Vector3 c, Vector3 r, int seed, float rough, Color dark, Color light,
            int segs = 9, int rings = 6, float flat = 0.4f, float sway = 0f, int facets = 0)
        {
            Vector4[] planes = facets > 0 ? RockPlanes(seed, facets) : null;
            Vector3 Pos(int i, int j)
            {
                float phi = Mathf.Pi * (i / (float)(rings - 1) - 0.5f);
                float th = j * Mathf.Pi * 2f / segs;
                float y = Mathf.Max(Mathf.Sin(phi), -flat);
                float rr = Mathf.Cos(phi);
                var dir = new Vector3(Mathf.Cos(th) * rr, y, Mathf.Sin(th) * rr);
                float k = planes != null
                    ? RockRadius(dir.Normalized(), planes, out _) * (1f + rough * ((Nz(dir, seed) - 0.5f) + 0.55f * (Nz(dir * 2.7f, seed + 31) - 0.5f)))
                    : 1f + rough * (Nz(dir, seed) - 0.5f) * 2f;
                return c + dir * k * r;
            }
            Color Col(int i, int j)
            {
                Vector3 p = Pos(i, j);
                float h = Mathf.Clamp(((p.Y - c.Y) / Mathf.Max(0.01f, r.Y) + 1f) * 0.5f + (Nz(p, seed + 5) - 0.5f) * 0.35f, 0f, 1f);
                Color colr = dark.Lerp(light, h);
                if (planes != null)
                {
                    float phi = Mathf.Pi * (i / (float)(rings - 1) - 0.5f);
                    float th = j * Mathf.Pi * 2f / segs;
                    float rr = Mathf.Cos(phi);
                    var dir = new Vector3(Mathf.Cos(th) * rr, Mathf.Max(Mathf.Sin(phi), -flat), Mathf.Sin(th) * rr).Normalized();
                    RockRadius(dir, planes, out int which);
                    float tint = 0.90f + 0.20f * ((which * 37 + seed * 11) % 17) / 16f;
                    colr = new Color(colr.R * tint, colr.G * tint, colr.B * tint);
                }
                float band = Mathf.Sin(p.Y * 9.5f + (Nz(p, seed + 9) - 0.5f) * 5f) * 0.5f + 0.5f;
                float shade = 0.90f + 0.20f * band;
                return new Color(colr.R * shade, colr.G * shade, colr.B * shade);
            }
            m.Grid(rings, segs, Pos, Col, _ => c, sway > 0f ? (_, _) => sway : null);
        }

        private static void Tube(PropMeshBuilder m, Vector3[] path, float[] radius, int sides, Func<int, int, Color> col,
            float swayBase = 0f, float swayTip = 0f, bool capTop = false, Func<float, float> rib = null)
        {
            int rings = path.Length;
            var sVec = new Vector3[rings];
            var uVec = new Vector3[rings];
            for (int i = 0; i < rings; i++)
            {
                Vector3 tg = (path[Mathf.Min(i + 1, rings - 1)] - path[Mathf.Max(i - 1, 0)]).Normalized();
                Vector3 up = Mathf.Abs(tg.Y) < 0.9f ? Vector3.Up : Vector3.Right;
                sVec[i] = up.Cross(tg).Normalized();
                uVec[i] = tg.Cross(sVec[i]).Normalized();
            }
            int startIdx = m.Count;
            m.Grid(rings, sides,
                (i, j) =>
                {
                    float a = j * Mathf.Pi * 2f / sides;
                    float rMul = rib != null ? rib(a) : 1f;
                    return path[i] + (sVec[i] * Mathf.Cos(a) + uVec[i] * Mathf.Sin(a)) * (radius[i] * rMul);
                },
                col,
                i => path[i],
                (i, _) => Mathf.Lerp(swayBase, swayTip, i / (float)Mathf.Max(1, rings - 1)));

            if (capTop && rings >= 2)
                m.Cap(startIdx + (rings - 1) * sides, sides, path[rings - 1], path[rings - 1] - path[rings - 2], col(rings - 1, 0), swayTip);
        }

        private static void Poly(PropMeshBuilder m, Vector3 nrm, Color col, params Vector3[] pts)
        {
            var idx = new int[pts.Length];
            for (int i = 0; i < pts.Length; i++) idx[i] = m.Vn(pts[i], nrm, col);
            for (int i = 1; i < pts.Length - 1; i++)
                m.TriOutward(idx[0], idx[i], idx[i + 1], nrm);
        }

        private static void Poly2(PropMeshBuilder m, Vector3 nrm, Color top, Color under, params Vector3[] pts)
        {
            Poly(m, nrm, top, pts);
            Poly(m, -nrm, under, pts);
        }

        private static void Box(PropMeshBuilder m, Vector3 foot, Vector3 size, float yawDeg, Color side, Color top, float tiltXDeg = 0f, float tiltZDeg = 0f)
        {
            Basis q = Basis.FromEuler(new Vector3(Mathf.DegToRad(tiltXDeg), Mathf.DegToRad(yawDeg), Mathf.DegToRad(tiltZDeg)));
            Vector3 P(float x, float y, float z) => foot + q * new Vector3(x, y, z);
            float hx = size.X * 0.5f, hz = size.Z * 0.5f, h = size.Y;
            Vector3 a = P(-hx, 0, -hz), b = P(hx, 0, -hz), c = P(hx, 0, hz), d = P(-hx, 0, hz);
            Vector3 e = P(-hx, h, -hz), f = P(hx, h, -hz), g = P(hx, h, hz), i = P(-hx, h, hz);
            Poly(m, q * Vector3.Forward, Shade(side, 1f), a, b, f, e);
            Poly(m, q * Vector3.Right, Shade(side, 0.9f), b, c, g, f);
            Poly(m, q * Vector3.Back, Shade(side, 0.97f), c, d, i, g);
            Poly(m, q * Vector3.Left, Shade(side, 0.84f), d, a, e, i);
            Poly(m, q * Vector3.Up, top, e, f, g, i);
        }

        private static void Slab(PropMeshBuilder m, Vector3 foot, Vector3 size, float yawDeg, float tiltXDeg, float tiltZDeg, Func<float, Color> colAtY, int bands)
        {
            Basis q = Basis.FromEuler(new Vector3(Mathf.DegToRad(tiltXDeg), Mathf.DegToRad(yawDeg), Mathf.DegToRad(tiltZDeg)));
            Vector3 P(float x, float y, float z) => foot + q * new Vector3(x, y, z);
            float hx = size.X * 0.5f, hz = size.Z * 0.5f;
            var corners = new[] { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(hx, hz), new Vector2(-hx, hz) };
            for (int f = 0; f < 4; f++)
            {
                Vector2 a = corners[f], b = corners[(f + 1) % 4];
                Vector3 nrm = (q * new Vector3(a.Y - b.Y, 0f, b.X - a.X)).Normalized();
                for (int k = 0; k < bands; k++)
                {
                    float y0 = size.Y * k / bands, y1 = size.Y * (k + 1) / bands;
                    Color col = colAtY((k + 0.5f) / bands);
                    int i0 = m.Vn(P(a.X, y0, a.Y), nrm, col);
                    int i1 = m.Vn(P(b.X, y0, b.Y), nrm, col);
                    int i2 = m.Vn(P(b.X, y1, b.Y), nrm, col);
                    int i3 = m.Vn(P(a.X, y1, a.Y), nrm, col);
                    m.TriOutward(i0, i1, i2, nrm);
                    m.TriOutward(i0, i2, i3, nrm);
                }
            }
            Vector3 topN = q * Vector3.Up;
            Color topC = colAtY(1f);
            int t0 = m.Vn(P(-hx, size.Y, -hz), topN, topC), t1 = m.Vn(P(hx, size.Y, -hz), topN, topC);
            int t2 = m.Vn(P(hx, size.Y, hz), topN, topC), t3 = m.Vn(P(-hx, size.Y, hz), topN, topC);
            m.TriOutward(t0, t1, t2, topN);
            m.TriOutward(t0, t2, t3, topN);
        }

        private static void Frustum(PropMeshBuilder m, Vector3 foot, float h, float w0, float w1, float yawDeg, int bands, Func<float, Color> colAtY, float tip = 0f)
        {
            Basis q = Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(yawDeg), 0f));
            Vector3 P(float x, float y, float z) => foot + q * new Vector3(x, y, z);
            var cs = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
            float slope = (w0 - w1) * 0.5f / h;
            for (int f = 0; f < 4; f++)
            {
                Vector2 ca = cs[f], cb = cs[(f + 1) % 4];
                Vector2 od = (ca + cb).Normalized();
                Vector3 nrm = (q * new Vector3(od.X, slope, od.Y)).Normalized();
                for (int k = 0; k < bands; k++)
                {
                    float y0 = h * k / bands, y1 = h * (k + 1) / bands;
                    float h0 = Mathf.Lerp(w0, w1, y0 / h) * 0.5f, h1 = Mathf.Lerp(w0, w1, y1 / h) * 0.5f;
                    Poly(m, nrm, colAtY((k + 0.5f) / bands),
                        P(ca.X * h0, y0, ca.Y * h0), P(cb.X * h0, y0, cb.Y * h0),
                        P(cb.X * h1, y1, cb.Y * h1), P(ca.X * h1, y1, ca.Y * h1));
                }
            }
            if (tip > 0f)
            {
                float hw = w1 * 0.5f;
                Vector3 apex = P(0f, h + tip, 0f);
                for (int f = 0; f < 4; f++)
                {
                    Vector2 ca = cs[f], cb = cs[(f + 1) % 4];
                    Vector2 od = (ca + cb).Normalized();
                    Vector3 nrm = (q * new Vector3(od.X * tip, hw, od.Y * tip)).Normalized();
                    Poly(m, nrm, colAtY(1f), P(ca.X * hw, h, ca.Y * hw), P(cb.X * hw, h, cb.Y * hw), apex);
                }
            }
        }

        private static void Blade(PropMeshBuilder m, Vector3 b, Vector3 lean, float width, float height, Color baseCol, Color tipCol)
        {
            Vector3 side = Vector3.Up.Cross(lean.LengthSquared() > 1e-6f ? lean : Vector3.Back).Normalized() * (width * 0.5f);
            Vector3 mid = b + lean * 0.45f + Vector3.Up * (height * 0.55f);
            Vector3 tip = b + lean + Vector3.Up * height;
            Vector3 nrm = (Vector3.Up + lean.Normalized() * 0.4f).Normalized();
            Color cm = baseCol.Lerp(tipCol, 0.5f);
            int bl = m.Vn(b - side, nrm, baseCol, 0f);
            int br = m.Vn(b + side, nrm, baseCol, 0f);
            int ml = m.Vn(mid - side * 0.6f, nrm, cm, 0.5f);
            int mr = m.Vn(mid + side * 0.6f, nrm, cm, 0.5f);
            int tp = m.Vn(tip, nrm, tipCol, 1f);
            m.TriRaw(bl, ml, br); m.TriRaw(br, ml, mr); m.TriRaw(ml, tp, mr);
            m.TriRaw(bl, br, ml); m.TriRaw(br, mr, ml); m.TriRaw(ml, mr, tp);
        }

        private static ArrayMesh BuildMesh(BiomePropKind kind, bool low) => kind switch
        {
            BiomePropKind.Tuft => BuildTuft(),
            BiomePropKind.Pebbles => BuildPebbles(),
            BiomePropKind.RockTan => BuildRock(1, C(0.27f, 0.20f, 0.13f), C(0.52f, 0.41f, 0.28f), low),
            BiomePropKind.RockDark => BuildRock(2, C(0.12f, 0.115f, 0.115f), C(0.32f, 0.295f, 0.27f), low),
            BiomePropKind.RockRed => BuildRock(3, C(0.31f, 0.14f, 0.095f), C(0.58f, 0.32f, 0.20f), low),
            BiomePropKind.RockWhite => BuildRock(4, C(0.30f, 0.285f, 0.255f), C(0.56f, 0.53f, 0.47f), low),
            BiomePropKind.BoulderTan => BuildBoulder(5, C(0.24f, 0.18f, 0.115f), C(0.50f, 0.39f, 0.26f), low),
            BiomePropKind.BoulderDark => BuildBoulder(6, C(0.105f, 0.10f, 0.10f), C(0.30f, 0.275f, 0.25f), low),
            BiomePropKind.BoulderRed => BuildBoulder(7, C(0.28f, 0.125f, 0.085f), C(0.56f, 0.30f, 0.19f), low),
            BiomePropKind.Slab => BuildSlabs(),
            BiomePropKind.Cactus => BuildCactus(low),
            BiomePropKind.Barrel => BuildBarrelCactus(),
            BiomePropKind.Bush => BuildBush(low),
            BiomePropKind.DeadTree => BuildDeadTree(),
            BiomePropKind.Bones => BuildBones(),
            BiomePropKind.Column => BuildColumn(),
            BiomePropKind.Stele => BuildStele(),
            BiomePropKind.Cairn => BuildCairn(),
            BiomePropKind.Tent => BuildTent(),
            BiomePropKind.FirePit => BuildFirePit(),
            BiomePropKind.Crate => BuildCrate(),
            BiomePropKind.Well => BuildWell(),
            BiomePropKind.Obelisk => BuildObelisk(),
            BiomePropKind.Windmill => BuildWindmill(),
            BiomePropKind.Wagon => BuildWagon(),
            BiomePropKind.Broadleaf or BiomePropKind.Fir or BiomePropKind.FrostFir => Tree(kind, alternate: false),
            BiomePropKind.MeadowGrass => BuildMeadowGrass(flowers: false),
            BiomePropKind.Wildflowers => BuildMeadowGrass(flowers: true),
            BiomePropKind.GlacierShard => BuildGlacierShard(),
            BiomePropKind.ForestFern => BuildForestFern(),
            BiomePropKind.OasisPalm => BuildOasisPalm(),
            BiomePropKind.RuinedArch => BuildRuinedArch(),
            _ => BuildTuft()
        };

        private static ArrayMesh BuildTuft()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            var rng = new Random(11);
            for (int i = 0; i < 9; i++)
            {
                float a = (float)rng.NextDouble() * 6.283f, d = 0.03f + (float)rng.NextDouble() * 0.12f;
                var b = new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                var lean = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.10f + (float)rng.NextDouble() * 0.22f);
                Blade(m, b, lean, 0.05f, 0.30f + (float)rng.NextDouble() * 0.28f, C(0.36f, 0.30f, 0.14f), C(0.80f, 0.70f, 0.38f));
            }
            return m.Done();
        }

        private static ArrayMesh BuildPebbles()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            var rng = new Random(12);
            for (int i = 0; i < 6; i++)
            {
                float a = (float)rng.NextDouble() * 6.283f, d = (float)rng.NextDouble() * 0.5f, r = 0.05f + (float)rng.NextDouble() * 0.09f;
                float tone = 0.36f + (float)rng.NextDouble() * 0.26f;
                Blob(m, new Vector3(Mathf.Cos(a) * d, r * 0.3f, Mathf.Sin(a) * d), new Vector3(r * 1.3f, r * 0.8f, r),
                    20 + i, 0.18f, C(tone * 0.6f, tone * 0.52f, tone * 0.42f), C(tone * 1.1f, tone, tone * 0.82f), 7, 4, 0.3f, 0f, 7);
            }
            return m.Done();
        }

        private static ArrayMesh BuildRock(int seed, Color dark, Color light, bool low)
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Blob(m, new Vector3(0f, 0.30f, 0f), new Vector3(0.62f, 0.46f, 0.55f), seed, 0.20f, dark, light, low ? 14 : 24, low ? 9 : 16, 0.4f, 0f, 12);
            Blob(m, new Vector3(0.50f, 0.13f, 0.16f), new Vector3(0.28f, 0.20f, 0.26f), seed + 1, 0.20f, dark, light, low ? 9 : 16, low ? 6 : 10, 0.4f, 0f, 9);
            Blob(m, new Vector3(-0.36f, 0.10f, -0.34f), new Vector3(0.22f, 0.16f, 0.20f), seed + 2, 0.20f, dark, light, low ? 8 : 14, low ? 6 : 10, 0.4f, 0f, 9);
            return m.Done();
        }

        private static ArrayMesh BuildBoulder(int seed, Color dark, Color light, bool low)
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Blob(m, new Vector3(0f, 0.85f, 0f), new Vector3(1.25f, 1.0f, 1.1f), seed, 0.22f, dark, light, low ? 16 : 28, low ? 11 : 18, 0.5f, 0f, 15);
            Blob(m, new Vector3(0.95f, 0.38f, 0.45f), new Vector3(0.6f, 0.5f, 0.55f), seed + 1, 0.22f, dark, light, low ? 11 : 18, low ? 7 : 12, 0.5f, 0f, 11);
            Blob(m, new Vector3(-0.7f, 0.42f, -0.65f), new Vector3(0.62f, 0.55f, 0.5f), seed + 2, 0.22f, dark, light, low ? 11 : 18, low ? 7 : 12, 0.5f, 0f, 11);
            Blob(m, new Vector3(0.2f, 1.62f, -0.1f), new Vector3(0.5f, 0.38f, 0.46f), seed + 3, 0.24f, dark, light, low ? 10 : 16, low ? 6 : 10, 0.5f, 0f, 11);
            return m.Done();
        }

        private static ArrayMesh BuildSlabs()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Color[] layers = { C(0.34f, 0.17f, 0.12f), C(0.52f, 0.33f, 0.20f), C(0.40f, 0.22f, 0.15f), C(0.62f, 0.48f, 0.33f), C(0.45f, 0.25f, 0.16f) };
            Slab(m, new Vector3(0f, -0.1f, 0f), new Vector3(1.4f, 2.5f, 0.55f), 15f, 4f, -3f, y => layers[Mathf.Clamp((int)(y * layers.Length), 0, layers.Length - 1)], 8);
            Slab(m, new Vector3(1.0f, -0.1f, 0.6f), new Vector3(1.0f, 1.7f, 0.5f), -28f, -6f, 5f, y => layers[Mathf.Clamp((int)(y * layers.Length), 0, layers.Length - 1)], 6);
            Slab(m, new Vector3(-0.9f, -0.1f, 0.5f), new Vector3(0.9f, 1.2f, 0.6f), 40f, 3f, 8f, y => layers[Mathf.Clamp((int)(y * layers.Length), 0, layers.Length - 1)], 5);
            Blob(m, new Vector3(0.1f, 0.2f, 0.4f), new Vector3(1.5f, 0.45f, 1.0f), 31, 0.2f, C(0.30f, 0.17f, 0.115f), C(0.50f, 0.32f, 0.21f), 12, 7, 0.5f, 0f, 9);
            return m.Done();
        }

        private static ArrayMesh BuildCactus(bool low)
        {
            var m = new PropMeshBuilder(Surf.Organic);
            int rings = low ? 5 : 10, sides = low ? 12 : 24, armSides = low ? 10 : 18;
            float TrunkRib(float a) => 1f + 0.12f * Mathf.Cos(a * 8f);
            float ArmRib(float a) => 1f + 0.13f * Mathf.Cos(a * 6f);
            void Limb(Vector3[] ctrl, float[] rad, int s, int flutes, Func<float, float> rib)
            {
                int total = rings + 3;
                var path = new Vector3[total];
                var r = new float[total];
                for (int i = 0; i < rings; i++)
                {
                    float t = i / (float)(rings - 1) * (ctrl.Length - 1);
                    int k = Mathf.Min((int)t, ctrl.Length - 2);
                    float u = t - k;
                    Vector3 p0 = ctrl[Mathf.Max(k - 1, 0)], p1 = ctrl[k], p2 = ctrl[k + 1], p3 = ctrl[Mathf.Min(k + 2, ctrl.Length - 1)];
                    path[i] = 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u * u + (3f * p1 - p0 - 3f * p2 + p3) * u * u * u);
                    r[i] = Mathf.Lerp(rad[k], rad[k + 1], u);
                }
                Vector3 up = (path[rings - 1] - path[rings - 2]).Normalized();
                float rTop = r[rings - 1];
                float[] dome = { 30f, 60f, 85f };
                for (int d = 0; d < 3; d++)
                {
                    float a = Mathf.DegToRad(dome[d]);
                    path[rings + d] = path[rings - 1] + up * (rTop * Mathf.Sin(a));
                    r[rings + d] = rTop * Mathf.Cos(a);
                }
                Tube(m, path, r, s, (i, j) =>
                {
                    float a = j * Mathf.Pi * 2f / s;
                    float ridge = 0.5f + 0.5f * Mathf.Cos(a * flutes);
                    float v = i / (float)(total - 1);
                    Color c = C(0.13f, 0.24f, 0.11f).Lerp(C(0.30f, 0.43f, 0.22f), ridge);
                    float tip = Mathf.Clamp((v - 0.78f) / 0.22f, 0f, 1f);
                    return c.Lerp(C(0.46f, 0.52f, 0.27f), tip * tip * (3f - 2f * tip) * 0.55f);
                }, 0f, 0f, true, rib);
            }
            Limb(new[] { new Vector3(0, 0, 0), new Vector3(0.02f, 0.7f, 0), new Vector3(0, 1.5f, 0.02f), new Vector3(-0.02f, 2.25f, 0) },
                new[] { 0.25f, 0.23f, 0.22f, 0.19f }, sides, 8, TrunkRib);
            Limb(new[] { new Vector3(0.1f, 1.0f, 0), new Vector3(0.55f, 1.05f, 0), new Vector3(0.78f, 1.35f, 0), new Vector3(0.8f, 2.0f, 0) },
                new[] { 0.13f, 0.12f, 0.12f, 0.11f }, armSides, 6, ArmRib);
            Limb(new[] { new Vector3(-0.1f, 1.45f, 0.02f), new Vector3(-0.5f, 1.5f, 0.1f), new Vector3(-0.68f, 1.75f, 0.12f), new Vector3(-0.7f, 2.2f, 0.12f) },
                new[] { 0.12f, 0.11f, 0.11f, 0.1f }, armSides, 6, ArmRib);
            return m.Done();
        }

        private static ArrayMesh BuildBarrelCactus()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            const int segs = 12, rings = 6;
            m.Grid(rings, segs,
                (i, j) =>
                {
                    float phi = Mathf.Pi * (i / (float)(rings - 1) - 0.5f);
                    float th = j * Mathf.Pi * 2f / segs;
                    float y = Mathf.Max(Mathf.Sin(phi), -0.3f);
                    float rr = Mathf.Cos(phi) * (1f + 0.09f * Mathf.Cos(th * 6f));
                    return new Vector3(Mathf.Cos(th) * rr * 0.34f, 0.2f + y * 0.24f, Mathf.Sin(th) * rr * 0.34f);
                },
                (_, j) => (j % 2 == 0) ? C(0.22f, 0.36f, 0.18f) : C(0.32f, 0.48f, 0.25f),
                _ => new Vector3(0f, 0.2f, 0f));
            Blob(m, new Vector3(0f, 0.46f, 0f), new Vector3(0.1f, 0.05f, 0.1f), 41, 0.1f, C(0.8f, 0.45f, 0.5f), C(0.95f, 0.75f, 0.3f), 6, 4, 0.5f);
            return m.Done();
        }

        // A desert shrub: thin woody stems from one foot and, on their upper halves, a crown of small leaves.
        private static ArrayMesh BuildBush(bool low)
        {
            var m = new PropMeshBuilder(Surf.Organic);
            var rng = new Random(21);
            float R(float from, float to) => from + (float)rng.NextDouble() * (to - from);
            Color wood = C(0.30f, 0.22f, 0.13f), bark = C(0.46f, 0.38f, 0.22f);
            // albedos are linear light: a sage green, with some leaves gone dry
            Color shade = C(0.085f, 0.13f, 0.045f), sun = C(0.25f, 0.33f, 0.115f), dry = C(0.36f, 0.27f, 0.11f);
            var core = new Vector3(0f, 0.34f, 0f);
            int stems = low ? 8 : 14, leaves = low ? 14 : 36;
            for (int i = 0; i < stems; i++)
            {
                float a = i * 2.39996f + R(-0.35f, 0.35f);          // the golden angle: stems all round, never in rows
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float lean = i < 3 ? R(0.04f, 0.16f) : R(0.22f, 0.56f);
                float high = i < 3 ? R(0.68f, 0.92f) : R(0.36f, 0.72f);
                Vector3 p0 = dir * R(0f, 0.07f), p1 = dir * (lean * 0.40f) + Vector3.Up * (high * 0.58f), p2 = dir * lean + Vector3.Up * high;
                Tube(m, new[] { p0, p1, p2 }, new[] { 0.021f, 0.013f, 0.005f }, low ? 3 : 4, (k, _) => wood.Lerp(bark, k * 0.5f), 0f, 0.5f);
                for (int k = 0; k < leaves; k++)
                {
                    float up = R(0f, 1f);
                    Vector3 at = (k % 4 == 0 ? p0.Lerp(p1, 0.5f + up * 0.5f) : p1.Lerp(p2, up))
                        + new Vector3(R(-0.13f, 0.13f), R(-0.07f, 0.08f), R(-0.13f, 0.13f));
                    at.Y = Mathf.Max(at.Y, 0.05f);
                    float outer = Mathf.Clamp((at - core).Length() / 0.52f, 0f, 1f);
                    Color col = R(0f, 1f) < 0.07f ? dry : shade.Lerp(sun, Mathf.Clamp(outer * 0.75f + R(-0.15f, 0.35f), 0f, 1f));
                    float len = R(0.085f, 0.14f) * (low ? 1.7f : 1f);
                    Leaf(m, rng, at, core, len, len * R(0.46f, 0.62f), col, 0.45f + 0.45f * outer);
                }
            }
            return m.Done();
        }

        // A leaf: a pointed blade seen from both sides, lit as a part of the crown it belongs to (its normal looks out from
        // the middle of the plant, so the whole reads as one rounded thing and not as a heap of cards).
        private static void Leaf(PropMeshBuilder m, Random rng, Vector3 at, Vector3 core, float len, float wide, Color col, float sway)
        {
            float R(float from, float to) => from + (float)rng.NextDouble() * (to - from);
            Vector3 outward = at - core;
            outward = outward.LengthSquared() > 1e-4f ? outward.Normalized() : Vector3.Up;
            Vector3 along = (outward + new Vector3(R(-0.9f, 0.9f), R(-0.2f, 0.8f), R(-0.9f, 0.9f))).Normalized();
            Vector3 side = along.Cross(Mathf.Abs(along.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized().Rotated(along, R(0f, Mathf.Pi));
            Vector3 nrm = (outward * 0.75f + Vector3.Up * 0.55f).Normalized();
            Vector3 waist = at + along * (len * 0.45f);
            int foot = m.Vn(at, nrm, Shade(col, 0.80f), sway);
            int left = m.Vn(waist - side * (wide * 0.5f), nrm, col, sway);
            int tip = m.Vn(at + along * len, nrm, Shade(col, 1.15f), sway);
            int right = m.Vn(waist + side * (wide * 0.5f), nrm, col, sway);
            m.TriRaw(foot, left, tip); m.TriRaw(foot, tip, right);
            m.TriRaw(foot, tip, left); m.TriRaw(foot, right, tip);
        }

        private static void Branch(PropMeshBuilder m, Random rng, Vector3 p0, Vector3 dir, float len, float r0, int depth, Func<int, int, Color> bark, float rise)
        {
            const int N = 5;
            var pts = new Vector3[N];
            var rad = new float[N];
            Vector3 d = dir.Normalized(), p = p0;
            float R(float a) => ((float)rng.NextDouble() * 2f - 1f) * a;
            for (int i = 0; i < N; i++)
            {
                pts[i] = p;
                rad[i] = Mathf.Lerp(r0, r0 * 0.28f, i / (float)(N - 1));
                d = (d + new Vector3(R(0.34f), R(0.14f) + rise, R(0.34f))).Normalized();
                p += d * (len / (N - 1));
            }
            Tube(m, pts, rad, 5, bark, 0f, 0f, true);
            if (depth <= 0) return;
            int kids = depth >= 2 ? 3 : 2;
            for (int k = 0; k < kids; k++)
            {
                int at = k == kids - 1 ? N - 1 : 1 + k;
                Vector3 side = Basis.FromEuler(new Vector3(0f, (float)rng.NextDouble() * Mathf.Pi * 2f, 0f)) * Vector3.Right;
                Vector3 dd = (d * 0.8f + side * (0.7f + (float)rng.NextDouble() * 0.5f) + Vector3.Up * 0.25f).Normalized();
                Branch(m, rng, pts[at], dd, len * (0.50f + (float)rng.NextDouble() * 0.2f), rad[at] * 0.72f, depth - 1, bark, rise * 0.7f);
            }
        }

        private static ArrayMesh BuildDeadTree()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            var rng = new Random(31);
            Color Bark(int _, int j) => (j % 3 == 0) ? C(0.20f, 0.17f, 0.145f) : (j % 3 == 1) ? C(0.34f, 0.30f, 0.25f) : C(0.27f, 0.235f, 0.20f);
            var trunk = new[]
            {
                new Vector3(0f, -0.2f, 0f), new Vector3(0.03f, 0.25f, 0.02f), new Vector3(0.10f, 0.9f, 0.04f),
                new Vector3(-0.02f, 1.7f, 0.10f), new Vector3(-0.10f, 2.5f, 0.02f), new Vector3(0f, 3.2f, -0.06f), new Vector3(0.10f, 3.5f, -0.02f)
            };
            Tube(m, trunk, new[] { 0.52f, 0.34f, 0.27f, 0.22f, 0.17f, 0.12f, 0.06f }, 9, Bark, 0f, 0f, true);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.6f + 0.4f + (float)rng.NextDouble() * 0.5f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Tube(m, new[] { dir * 0.18f + Vector3.Up * 0.30f, dir * 0.55f + Vector3.Up * 0.10f, dir * 1.0f - Vector3.Up * 0.04f },
                    new[] { 0.14f, 0.09f, 0.03f }, 5, Bark, 0f, 0f, true);
            }
            for (int i = 0; i < 5; i++)
            {
                float h = 1.2f + i * 0.55f + (float)rng.NextDouble() * 0.3f;
                float a = i * 2.4f + (float)rng.NextDouble() * 0.8f;
                var dir = new Vector3(Mathf.Cos(a), 0.55f, Mathf.Sin(a));
                Branch(m, rng, new Vector3(Mathf.Cos(a) * 0.10f, h, Mathf.Sin(a) * 0.10f), dir, 1.15f - 0.08f * i, 0.115f - 0.012f * i, 2, Bark, 0.10f);
            }
            return m.Done();
        }

        private static ArrayMesh BuildBones()
        {
            var m = new PropMeshBuilder(Surf.Plain);
            Color Bone(int _, int j) => C(0.62f, 0.58f, 0.48f).Lerp(C(0.88f, 0.84f, 0.74f), (j % 4) / 3f);
            Tube(m, new[] { new Vector3(-0.55f, 0.04f, 0f), new Vector3(0f, 0.07f, 0f), new Vector3(0.55f, 0.04f, 0f) },
                new[] { 0.026f, 0.03f, 0.026f }, 5, Bone, 0f, 0f, true);
            for (int i = 0; i < 7; i++)
            {
                float x = -0.42f + i * 0.14f, s = 1f - Mathf.Abs(i - 3) * 0.1f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Tube(m, new[]
                    {
                        new Vector3(x, 0.05f, side * 0.02f),
                        new Vector3(x + 0.01f, 0.16f * s, side * 0.12f * s),
                        new Vector3(x + 0.02f, 0.27f * s, side * 0.25f * s),
                        new Vector3(x + 0.04f, 0.20f * s, side * 0.40f * s),
                        new Vector3(x + 0.05f, 0.05f, side * 0.46f * s)
                    }, new[] { 0.02f, 0.019f, 0.017f, 0.014f, 0.009f }, 4, Bone, 0f, 0f, true);
                }
            }
            Blob(m, new Vector3(0.70f, 0.10f, 0f), new Vector3(0.14f, 0.10f, 0.10f), 61, 0.1f, C(0.60f, 0.56f, 0.46f), C(0.90f, 0.86f, 0.76f), 8, 5, 0.4f);
            Blob(m, new Vector3(0.82f, 0.05f, 0f), new Vector3(0.09f, 0.04f, 0.07f), 62, 0.1f, C(0.60f, 0.56f, 0.46f), C(0.90f, 0.86f, 0.76f), 6, 4, 0.4f);
            return m.Done();
        }

        private static ArrayMesh BuildColumn()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            const int segs = 10;
            Color Flute(int _, int j) => (j % 2 == 0) ? C(0.45f, 0.42f, 0.36f) : C(0.63f, 0.59f, 0.51f);
            float[] ys = { 0f, 0.5f, 1.0f, 1.6f, 2.1f };
            int b0 = m.Count;
            m.Grid(ys.Length, segs,
                (i, j) =>
                {
                    float a = j * Mathf.Pi * 2f / segs, r = 0.46f - 0.025f * i;
                    float jag = i == ys.Length - 1 ? -0.22f * (0.3f + 0.7f * ((j * 7 + 3) % 5) / 4f) : 0f;
                    return new Vector3(Mathf.Cos(a) * r, ys[i] + jag, Mathf.Sin(a) * r);
                },
                Flute, i => new Vector3(0f, ys[i], 0f));
            m.Cap(b0 + (ys.Length - 1) * segs, segs, new Vector3(0f, 1.95f, 0f), Vector3.Up, C(0.55f, 0.51f, 0.44f));
            Slab(m, new Vector3(0f, -0.05f, 0f), new Vector3(1.1f, 0.3f, 1.1f), 8f, 0f, 0f, _ => C(0.40f, 0.37f, 0.32f), 1);
            var drum = new[] { new Vector3(0.9f, 0.4f, 0.3f), new Vector3(1.3f, 0.4f, 0.32f), new Vector3(1.7f, 0.41f, 0.34f) };
            Tube(m, drum, new[] { 0.4f, 0.4f, 0.4f }, 10, Flute, 0f, 0f, true);
            return m.Done();
        }

        private static ArrayMesh BuildStele()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Color Carved(float y) => (y > 0.35f && y < 0.85f && ((int)(y * 26f)) % 2 == 0) ? C(0.37f, 0.34f, 0.29f) : C(0.62f, 0.58f, 0.50f);
            Slab(m, new Vector3(0f, -0.05f, 0f), new Vector3(0.8f, 2.2f, 0.24f), 0f, 0f, 2f, Carved, 20);
            Slab(m, new Vector3(0f, -0.05f, 0f), new Vector3(1.1f, 0.18f, 0.5f), 0f, 0f, 0f, _ => C(0.47f, 0.44f, 0.38f), 1);
            Vector3 top = new(0f, 2.45f, 0f);
            Poly(m, Vector3.Forward, C(0.62f, 0.58f, 0.50f), new(-0.4f, 2.15f, -0.12f), new(0.4f, 2.15f, -0.12f), top + Vector3.Forward * 0.03f);
            Poly(m, Vector3.Back, C(0.62f, 0.58f, 0.50f), new(-0.4f, 2.15f, 0.12f), new(0.4f, 2.15f, 0.12f), top + Vector3.Back * 0.03f);
            return m.Done();
        }

        private static ArrayMesh BuildCairn()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Color dark = C(0.24f, 0.22f, 0.20f), light = C(0.50f, 0.46f, 0.41f);
            Blob(m, new Vector3(0f, 0.12f, 0f), new Vector3(0.50f, 0.16f, 0.46f), 71, 0.15f, dark, light, 10, 5, 0.5f, 0f, 8);
            Blob(m, new Vector3(0.03f, 0.34f, 0f), new Vector3(0.37f, 0.13f, 0.34f), 72, 0.15f, dark, light, 9, 5, 0.5f, 0f, 8);
            Blob(m, new Vector3(-0.02f, 0.52f, 0.02f), new Vector3(0.26f, 0.12f, 0.24f), 73, 0.15f, dark, light, 8, 5, 0.5f, 0f, 7);
            Blob(m, new Vector3(0f, 0.68f, 0f), new Vector3(0.17f, 0.10f, 0.16f), 74, 0.15f, dark, light, 8, 4, 0.5f, 0f, 7);
            return m.Done();
        }

        private static ArrayMesh BuildTent()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            Color canvas = C(0.66f, 0.60f, 0.47f), canvasB = C(0.58f, 0.52f, 0.40f), door = C(0.10f, 0.08f, 0.06f);
            Color wood = C(0.30f, 0.22f, 0.14f), rope = C(0.40f, 0.34f, 0.24f);
            const float L = 1.6f, W = 1.15f, H = 1.55f;
            Poly2(m, new Vector3(0, W, -H).Normalized(), canvas, Shade(canvas, 0.72f), new(-L, 0, -W), new(L, 0, -W), new(L, H, 0), new(-L, H, 0));
            Poly2(m, new Vector3(0, W, H).Normalized(), canvasB, Shade(canvasB, 0.72f), new(-L, 0, W), new(L, 0, W), new(L, H, 0), new(-L, H, 0));
            Poly(m, Vector3.Right, canvasB, new(L, 0, -W), new(L, 0, W), new(L, H, 0));
            Poly(m, Vector3.Left, canvas, new(-L, 0, -W), new(-L, 0, W), new(-L, H, 0));
            Poly(m, Vector3.Left, door, new(-L - 0.02f, 0, -0.62f), new(-L - 0.02f, 0, 0.62f), new(-L - 0.02f, 1.12f, 0));
            Tube(m, new[] { new Vector3(-L - 0.06f, 0, 0), new Vector3(-L - 0.06f, H + 0.28f, 0) }, new[] { 0.035f, 0.025f }, 5, (_, _) => wood, 0, 0, true);
            Tube(m, new[] { new Vector3(L + 0.06f, 0, 0), new Vector3(L + 0.06f, H + 0.28f, 0) }, new[] { 0.035f, 0.025f }, 5, (_, _) => wood, 0, 0, true);
            Tube(m, new[] { new Vector3(-L - 0.06f, H + 0.22f, 0), new Vector3(L + 0.06f, H + 0.22f, 0) }, new[] { 0.012f, 0.012f }, 4, (_, _) => rope);
            Blob(m, new Vector3(-L - 0.5f, 0.12f, 0.9f), new Vector3(0.45f, 0.11f, 0.13f), 111, 0.1f, C(0.30f, 0.14f, 0.12f), C(0.52f, 0.26f, 0.20f), 8, 4, 0.5f);
            return m.Done();
        }

        private static ArrayMesh BuildFirePit()
        {
            var m = new PropMeshBuilder(Surf.Plain);
            Color dark = C(0.26f, 0.24f, 0.22f), light = C(0.58f, 0.54f, 0.48f);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.Pi * 2f / 9f + 0.2f;
                Blob(m, new Vector3(Mathf.Cos(a) * 0.68f, 0.10f, Mathf.Sin(a) * 0.68f), new Vector3(0.21f, 0.15f, 0.18f), 80 + i, 0.2f, dark, light, 6, 4, 0.5f);
            }
            Blob(m, new Vector3(0, 0.04f, 0), new Vector3(0.58f, 0.06f, 0.58f), 90, 0.05f, C(0.08f, 0.07f, 0.07f), C(0.17f, 0.15f, 0.14f), 10, 3, 0.5f);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.571f + 0.5f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Tube(m, new[] { d * 0.55f + Vector3.Up * 0.07f, d * 0.22f + Vector3.Up * 0.26f, -d * 0.05f + Vector3.Up * 0.34f },
                    new[] { 0.07f, 0.066f, 0.055f }, 5, (_, j) => (j % 2 == 0) ? C(0.20f, 0.14f, 0.10f) : C(0.34f, 0.25f, 0.17f), 0, 0, true);
            }
            m.Emit = 0.45f;
            Blob(m, new Vector3(0, 0.17f, 0), new Vector3(0.30f, 0.12f, 0.30f), 91, 0.3f, C(0.80f, 0.20f, 0.03f), C(1.0f, 0.46f, 0.10f), 8, 4, 0.5f);
            m.Emit = 0.90f;
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.571f + 0.9f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.13f;
                float hh = 0.62f + 0.28f * ((i * 7) % 3) / 2f;
                Tube(m, new[] { d + Vector3.Up * 0.16f, d * 0.7f + Vector3.Up * (0.16f + hh * 0.4f), d * 0.3f + Vector3.Up * (0.16f + hh * 0.75f), Vector3.Up * (0.16f + hh) },
                    new[] { 0.19f, 0.15f, 0.08f, 0.01f }, 6, (k, _) => C(1.0f, 0.28f, 0.03f).Lerp(C(1.0f, 0.80f, 0.28f), k / 3f));
            }
            m.Emit = 0f;
            return m.Done();
        }

        private static ArrayMesh BuildCrate()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            Color wood = C(0.42f, 0.30f, 0.18f), woodTop = C(0.52f, 0.38f, 0.23f), woodB = C(0.34f, 0.24f, 0.15f), woodTopB = C(0.44f, 0.32f, 0.20f);
            Box(m, new Vector3(0f, -0.04f, 0f), new Vector3(0.95f, 0.84f, 0.95f), 12f, wood, woodTop);
            Box(m, new Vector3(0.08f, 0.8f, 0.04f), new Vector3(0.8f, 0.66f, 0.8f), -22f, woodB, woodTopB);
            Box(m, new Vector3(1.0f, -0.04f, 0.55f), new Vector3(0.72f, 0.56f, 0.72f), 41f, wood, woodTop);
            Blob(m, new Vector3(-0.95f, 0.26f, -0.25f), new Vector3(0.40f, 0.30f, 0.33f), 120, 0.15f, C(0.45f, 0.38f, 0.26f), C(0.68f, 0.60f, 0.42f), 8, 5, 0.3f);
            Blob(m, new Vector3(-0.7f, 0.2f, 0.55f), new Vector3(0.34f, 0.22f, 0.3f), 121, 0.15f, C(0.42f, 0.35f, 0.24f), C(0.64f, 0.56f, 0.40f), 8, 5, 0.3f);
            return m.Done();
        }

        private static ArrayMesh BuildWell()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Color Stone(int i, int j) => ((i + j) % 2 == 0) ? C(0.40f, 0.37f, 0.32f) : C(0.54f, 0.50f, 0.44f);
            Tube(m, new[] { new Vector3(0, -0.1f, 0), new Vector3(0, 0.3f, 0), new Vector3(0, 0.6f, 0), new Vector3(0, 0.95f, 0) },
                new[] { 1.0f, 1.0f, 0.98f, 0.96f }, 14, Stone);
            const int segs = 14;
            Vector3 Pp(float a, float r, float y) => new(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
            var disc = new Vector3[segs];
            for (int j = 0; j < segs; j++)
            {
                float a0 = j * Mathf.Pi * 2f / segs, a1 = (j + 1) * Mathf.Pi * 2f / segs, am = (a0 + a1) * 0.5f;
                Poly(m, Vector3.Up, C(0.56f, 0.52f, 0.46f), Pp(a0, 0.96f, 0.95f), Pp(a1, 0.96f, 0.95f), Pp(a1, 0.62f, 0.95f), Pp(a0, 0.62f, 0.95f));
                Poly(m, new Vector3(-Mathf.Sin(am), 0f, -Mathf.Cos(am)), C(0.22f, 0.20f, 0.18f), Pp(a0, 0.62f, 0.95f), Pp(a1, 0.62f, 0.95f), Pp(a1, 0.62f, 0.5f), Pp(a0, 0.62f, 0.5f));
                disc[j] = Pp(a0, 0.62f, 0.5f);
            }
            Poly(m, Vector3.Up, C(0.02f, 0.02f, 0.03f), disc);
            Color wood = C(0.30f, 0.22f, 0.14f);
            Tube(m, new[] { new Vector3(-0.85f, 0.9f, 0), new Vector3(-0.85f, 2.0f, 0) }, new[] { 0.07f, 0.06f }, 5, (_, _) => wood, 0, 0, true);
            Tube(m, new[] { new Vector3(0.85f, 0.9f, 0), new Vector3(0.85f, 2.0f, 0) }, new[] { 0.07f, 0.06f }, 5, (_, _) => wood, 0, 0, true);
            Tube(m, new[] { new Vector3(-0.98f, 1.95f, 0), new Vector3(0.98f, 1.95f, 0) }, new[] { 0.06f, 0.06f }, 5, (_, _) => wood, 0, 0, true);
            Tube(m, new[] { new Vector3(0, 1.9f, 0), new Vector3(0, 1.1f, 0) }, new[] { 0.012f, 0.012f }, 3, (_, _) => C(0.42f, 0.36f, 0.26f));
            Blob(m, new Vector3(0f, 1.0f, 0f), new Vector3(0.17f, 0.14f, 0.17f), 131, 0.1f, C(0.20f, 0.15f, 0.10f), C(0.36f, 0.27f, 0.18f), 8, 4, 0.2f);
            return m.Done();
        }

        private static ArrayMesh BuildObelisk()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Frustum(m, new Vector3(0f, -0.2f, 0f), 0.75f, 2.4f, 1.9f, 6f, 1, _ => C(0.42f, 0.39f, 0.34f));
            Frustum(m, new Vector3(0f, 0.5f, 0f), 0.5f, 1.8f, 1.5f, 6f, 1, _ => C(0.42f, 0.39f, 0.34f));
            Frustum(m, new Vector3(0f, 0.95f, 0f), 7.6f, 1.2f, 0.62f, 6f, 24,
                y => (((int)(y * 40f)) % 3 == 0 && y > 0.12f && y < 0.9f) ? C(0.38f, 0.34f, 0.28f) : C(0.60f, 0.56f, 0.47f), 0.9f);
            return m.Done();
        }

        private static ArrayMesh BuildWindmill()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            float[] ys = { -0.15f, 1.6f, 3.4f, 5.2f, 7.0f, 8.4f };
            float[] rs = { 2.7f, 2.52f, 2.3f, 2.08f, 1.86f, 1.74f };
            var path = new Vector3[ys.Length];
            for (int i = 0; i < ys.Length; i++) path[i] = new Vector3(0f, ys[i], 0f);
            Tube(m, path, rs, 14, (i, j) => (((i % 2) + (j % 2)) % 2 == 0) ? C(0.46f, 0.42f, 0.35f) : C(0.57f, 0.53f, 0.45f));
            Tube(m, new[] { new Vector3(0, 8.35f, 0), new Vector3(0, 9.0f, 0), new Vector3(0, 9.9f, 0), new Vector3(0.25f, 10.5f, 0.1f) },
                new[] { 1.95f, 1.55f, 0.8f, 0.05f }, 14, (_, j) => (j % 2 == 0) ? C(0.30f, 0.15f, 0.11f) : C(0.40f, 0.21f, 0.15f), 0, 0, true);
            Tube(m, new[] { new Vector3(0f, 7.6f, 0.3f), new Vector3(0f, 7.6f, 2.45f) }, new[] { 0.16f, 0.14f }, 6, (_, _) => C(0.28f, 0.20f, 0.13f), 0, 0, true);
            return m.Done();
        }

        private static ArrayMesh BuildRotor()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            Color wood = C(0.30f, 0.22f, 0.15f), cloth = C(0.64f, 0.57f, 0.44f), clothB = C(0.52f, 0.45f, 0.34f);
            Blob(m, Vector3.Zero, new Vector3(0.34f, 0.34f, 0.3f), 130, 0.1f, C(0.20f, 0.15f, 0.10f), wood, 8, 5, 1f);
            float[] len = { 6.2f, 6.2f, 3.6f, 5.4f };
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.Pi * 0.5f + 0.35f;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                var side = new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0f);
                Tube(m, new[] { d * 0.25f, d * (len[i] * 0.5f), d * len[i] }, new[] { 0.07f, 0.06f, 0.04f }, 4, (_, _) => wood);
                for (int k = 0; k < 4; k++)
                {
                    float r0 = 1.0f + k * 1.25f, r1 = r0 + 1.05f;
                    if (r1 > len[i] - 0.1f) break;
                    if (i == 3 && k == 2) continue;
                    Color col = (k % 2 == 0) ? cloth : clothB;
                    Poly2(m, Vector3.Back, col, Shade(col, 0.85f),
                        d * r0 + side * 0.06f, d * r1 + side * 0.06f, d * r1 + side * 1.31f, d * r0 + side * 1.31f);
                }
            }
            return m.Done();
        }

        private static ArrayMesh BuildWagon()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            Color wood = C(0.34f, 0.25f, 0.16f), woodB = C(0.26f, 0.19f, 0.12f), iron = C(0.22f, 0.20f, 0.18f);
            Box(m, new Vector3(0f, 0.5f, 0f), new Vector3(3.0f, 0.14f, 1.3f), 0f, woodB, wood);
            Box(m, new Vector3(0f, 0.64f, -0.62f), new Vector3(3.0f, 0.5f, 0.08f), 0f, wood, wood);
            Box(m, new Vector3(0f, 0.64f, 0.62f), new Vector3(3.0f, 0.36f, 0.08f), 0f, wood, wood);
            Box(m, new Vector3(1.46f, 0.64f, 0f), new Vector3(0.08f, 0.5f, 1.3f), 0f, wood, wood);
            void Wheel(Vector3 c, float r, bool flat)
            {
                const int n = 12;
                var rim = new Vector3[n + 1];
                var radii = new float[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float a = i * Mathf.Pi * 2f / n;
                    rim[i] = c + (flat ? new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r) : new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
                    radii[i] = 0.05f;
                }
                Tube(m, rim, radii, 5, (_, j) => (j % 2 == 0) ? iron : wood);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.Pi / 3f + 0.3f;
                    var dir = flat ? new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) : new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    Tube(m, new[] { c, c + dir * r }, new[] { 0.032f, 0.026f }, 4, (_, _) => wood);
                }
            }
            Wheel(new Vector3(-0.9f, 0.5f, -0.72f), 0.52f, false);
            Wheel(new Vector3(0.95f, 0.5f, -0.72f), 0.52f, false);
            Wheel(new Vector3(-0.9f, 0.5f, 0.72f), 0.52f, false);
            Wheel(new Vector3(1.9f, 0.07f, 1.6f), 0.5f, true);
            return m.Done();
        }

        private static ArrayMesh BuildMeadowGrass(bool flowers)
        {
            var m = new PropMeshBuilder(Surf.Organic);
            var rng = new Random(flowers ? 6791 : 5077);
            int blades = flowers ? 18 : 28;
            for (int i = 0; i < blades; i++)
            {
                float angle = (float)rng.NextDouble() * 2f * Mathf.Pi;
                float radius = Mathf.Sqrt((float)rng.NextDouble()) * (flowers ? 1.15f : 1.45f);
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 root = outward * radius;
                float length = Mathf.Lerp(0.16f, 0.52f, (float)rng.NextDouble());
                Blade(m, root, outward * (0.06f + 0.55f * length), Mathf.Lerp(0.018f, 0.042f, (float)rng.NextDouble()),
                    length, C(0.13f, 0.23f, 0.065f), i % 4 == 0 ? C(0.57f, 0.51f, 0.19f) : C(0.37f, 0.52f, 0.19f));
                if (!flowers || i % 3 != 0) continue;
                Vector3 bloom = root + outward * (length * 0.22f) + Vector3.Up * (length + 0.16f);
                Color petals = i % 9 == 0 ? C(0.91f, 0.71f, 0.18f) : i % 9 == 3 ? C(0.71f, 0.42f, 0.81f) : C(0.87f, 0.86f, 0.73f);
                int heart = m.Vn(bloom, Vector3.Up, C(0.82f, 0.63f, 0.30f), 0.95f);
                for (int j = 0; j < 5; j++)
                {
                    float phi = j * Mathf.Pi * 0.4f;
                    var ray = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                    Vector3 side = ray.Cross(Vector3.Up);
                    int a = m.Vn(bloom + ray * 0.049f + side * 0.030f, Vector3.Up, petals, 1f);
                    int b = m.Vn(bloom + ray * 0.117f + Vector3.Up * 0.034f, Vector3.Up, petals, 1f);
                    int c = m.Vn(bloom + ray * 0.049f - side * 0.030f, Vector3.Up, petals, 1f);
                    m.TriRaw(heart, a, b); m.TriRaw(heart, b, c);
                    m.TriRaw(heart, b, a); m.TriRaw(heart, c, b);
                }
            }
            return m.Done();
        }

        private static ArrayMesh BuildForestFern()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            var rng = new Random(14921);
            for (int frond = 0; frond < 6; frond++)
            {
                float angle = frond * Mathf.Pi / 3f + (float)rng.NextDouble() * 0.47f;
                var outwards = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 side = outwards.Cross(Vector3.Up);
                float scale = Mathf.Lerp(0.65f, 1.15f, (float)rng.NextDouble());
                Color dark = C(0.11f, 0.24f, 0.065f), tip = C(0.34f, 0.49f, 0.16f);
                Vector3 Point(float t) => outwards * (t * 0.92f * scale) + Vector3.Up * ((0.60f * Mathf.Sin(t * 2.2f) + 0.1f * t) * scale);
                for (int pair = 1; pair <= 6; pair++)
                {
                    float t = pair / 7f;
                    Vector3 root = Point(t);
                    float reach = scale * (0.07f + 0.24f * Mathf.Sin(Mathf.Pi * Mathf.Pow(t, 0.62f)));
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Vector3 centre = root + side * (sign * 0.52f * reach) + outwards * 0.046f + Vector3.Up * 0.016f;
                        Vector3 end = root + side * (sign * reach) + outwards * (reach * 0.48f) - Vector3.Up * (reach * 0.25f);
                        Vector3 normal = (Vector3.Up + side * (sign * 0.29f)).Normalized();
                        int s0 = m.Vn(root, normal, dark, t);
                        int s1 = m.Vn(centre - outwards * 0.04f, normal, dark.Lerp(tip, 0.56f), t);
                        int s2 = m.Vn(end, normal, tip, t);
                        int s3 = m.Vn(centre + outwards * 0.032f, normal, tip, t);
                        m.TriRaw(s0, s1, s2); m.TriRaw(s0, s2, s3);
                        m.TriRaw(s0, s2, s1); m.TriRaw(s0, s3, s2);
                    }
                }
            }
            return m.Done();
        }

        private static ArrayMesh BuildGlacierShard()
        {
            var m = new PropMeshBuilder(Surf.GlacialIce);
            var rng = new Random(9017);
            for (int shard = 0; shard < 5; shard++)
            {
                float angle = shard * 2.399963f;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float size = shard == 0 ? 1f : Mathf.Lerp(0.37f, 0.84f, (float)rng.NextDouble());
                Vector3 centre = outward * (shard == 0 ? 0f : 0.45f + size * 0.24f);
                Vector3 crest = centre + Vector3.Up * ((1.13f + size * 1.09f) * size) + outward * (size * 0.56f);
                for (int side = 0; side < 6; side++)
                {
                    float a = side * Mathf.Pi / 3f, b = (side + 1) * Mathf.Pi / 3f;
                    Vector3 left = centre + new Vector3(Mathf.Sin(a) * 0.70f, -0.18f, Mathf.Cos(a) * 0.54f) * size;
                    Vector3 right = centre + new Vector3(Mathf.Sin(b) * 0.70f, -0.18f, Mathf.Cos(b) * 0.54f) * size;
                    Vector3 normal = (crest - left).Cross(right - left).Normalized();
                    Color cool = C(0.26f, 0.51f, 0.66f).Lerp(C(0.55f, 0.76f, 0.84f), (float)rng.NextDouble());
                    int i0 = m.Vn(left, normal, Shade(cool, 0.80f));
                    int i1 = m.Vn(right, normal, Shade(cool, 0.94f));
                    int i2 = m.Vn(crest, normal, C(0.75f, 0.86f, 0.89f));
                    m.TriOutward(i0, i1, i2, normal);
                }
            }
            return m.Done();
        }

        private static ArrayMesh BuildOasisPalm()
        {
            var m = new PropMeshBuilder(Surf.Organic);
            Color trunkDark = C(0.28f, 0.20f, 0.13f), trunkLight = C(0.42f, 0.31f, 0.21f);
            var path = new[]
            {
                new Vector3(0f, -0.1f, 0f), new Vector3(0.18f, 1.1f, 0.06f),
                new Vector3(0.45f, 2.3f, 0.14f), new Vector3(0.62f, 3.6f, 0.22f),
                new Vector3(0.55f, 4.7f, 0.26f)
            };
            Tube(m, path, new[] { 0.26f, 0.20f, 0.16f, 0.13f, 0.09f }, 8,
                (i, _) => (i % 2 == 0) ? trunkDark : trunkLight, 0f, 0.25f, true);
            Vector3 crown = path[4];
            for (int f = 0; f < 9; f++)
            {
                float a = f * Mathf.Pi * 2f / 9f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 tip = crown + dir * 2.2f + Vector3.Up * (f % 2 == 0 ? 0.25f : -0.35f);
                Vector3 mid = crown + dir * 1.15f + Vector3.Up * 0.55f;
                Vector3 side = dir.Cross(Vector3.Up) * 0.28f;
                Color c0 = C(0.15f, 0.34f, 0.12f), c1 = C(0.32f, 0.52f, 0.18f);
                int b = m.Vn(crown, Vector3.Up, c0, 0.25f);
                int ml = m.Vn(mid - side, Vector3.Up, c0.Lerp(c1, 0.5f), 0.6f);
                int mr = m.Vn(mid + side, Vector3.Up, c0.Lerp(c1, 0.5f), 0.6f);
                int tp = m.Vn(tip, Vector3.Up, c1, 1f);
                m.TriRaw(b, ml, mr); m.TriRaw(ml, tp, mr);
                m.TriRaw(b, mr, ml); m.TriRaw(ml, mr, tp);
            }
            return m.Done();
        }

        private static ArrayMesh BuildRuinedArch()
        {
            var m = new PropMeshBuilder(Surf.Stone);
            Color stone = C(0.52f, 0.45f, 0.34f), dark = C(0.36f, 0.31f, 0.24f);
            Box(m, new Vector3(-1.55f, -0.1f, 0f), new Vector3(0.70f, 2.5f, 0.70f), 0f, stone, dark);
            Box(m, new Vector3(1.55f, -0.1f, 0f), new Vector3(0.70f, 2.3f, 0.70f), 0f, stone, dark);
            for (int i = 0; i < 7; i++)
            {
                float th = i * Mathf.Pi / 6f;
                Vector3 p = new(Mathf.Cos(th) * 1.55f, 2.35f + Mathf.Sin(th) * 1.55f, 0f);
                Box(m, p - Vector3.Up * 0.22f, new Vector3(0.46f, 0.46f, 0.72f), 0f, i == 3 ? dark : stone, stone, 0f, Mathf.RadToDeg(th) - 90f);
            }
            return m.Done();
        }
    }

    [Obsolete("Use BiomePropMeshes instead.")]
    public static class DesertPropMeshes
    {
        public static ArrayMesh CreateFacetedRock() => BiomePropMeshes.CreateFacetedRock();
        public static ArrayMesh CreateBranchedCactus() => BiomePropMeshes.CreateBranchedCactus();
    }
}
