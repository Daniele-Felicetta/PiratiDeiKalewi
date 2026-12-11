using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>The top of a wall that is not flat (broken, sloping): its height above the floor at a point along the
    /// wall (x for the walls along X, z for the others), never above the room's own, and the points where that line
    /// turns.</summary>
    public sealed class WallTop
    {
        public readonly Func<float, float> HeightAt;
        public readonly float[] Turns;

        public WallTop(Func<float, float> heightAt, float[] turns)
        {
            HeightAt = heightAt;
            Turns = turns ?? Array.Empty<float>();
        }
    }

    /// <summary>The materials of one room's shell, for meshes whose UV are metres in the world (a null one: the building's).
    /// With a dado the walls wear it up to <see cref="DadoHeight"/>, with a rail of the trim along its top.</summary>
    public sealed class RoomSurfaces
    {
        public Material Wall, Floor, Ceiling, Dado, Trim;
        public float DadoHeight;
    }

    public readonly struct RoomBox
    {
        public readonly float X0, Z0, X1, Z1;
        public readonly float WallH;
        public readonly bool HasFloor;
        public readonly bool HasCeiling;
        /// <summary>The uneven tops of the walls at Z0, Z1, X0 and X1, in this order (null: all flat).</summary>
        public readonly IReadOnlyList<WallTop> Tops;
        /// <summary>The room's own materials (null: the building's).</summary>
        public readonly RoomSurfaces Surfaces;

        public RoomBox(float x0, float z0, float x1, float z1, float wallH, bool hasFloor, bool hasCeiling,
            IReadOnlyList<WallTop> tops = null, RoomSurfaces surfaces = null)
        {
            Surfaces = surfaces;
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            WallH = wallH;
            HasFloor = hasFloor;
            HasCeiling = hasCeiling;
            Tops = tops;
        }
    }

    public readonly struct WallOpening
    {
        public readonly bool AlongX;
        public readonly float Line;
        public readonly float Lo;
        public readonly float Hi;
        public readonly float Sill;
        public readonly float Top;
        public readonly bool IsGap;
        public readonly bool IsPointed;
        public readonly float RiseFactor;

        public WallOpening(bool alongX, float line, float lo, float hi, float sill, float top, bool isGap)
            : this(alongX, line, lo, hi, sill, top, isGap, false, 1.3f)
        {
        }

        public WallOpening(
            bool alongX, float line, float lo, float hi, float sill, float top, bool isGap,
            bool isPointed, float riseFactor = 1.3f)
        {
            AlongX = alongX;
            Line = line;
            Lo = lo;
            Hi = hi;
            Sill = sill;
            Top = top;
            IsGap = isGap;
            IsPointed = isPointed;
            RiseFactor = riseFactor;
        }

        public float HeadAt(float x)
        {
            if (!IsPointed) return Top;
            float center = (Lo + Hi) * 0.5f;
            float halfW = Mathf.Max(0.05f, (Hi - Lo) * 0.5f);
            float dx = Mathf.Min(Mathf.Abs(x - center), halfW);
            float rise = RiseFactor * halfW;
            float spring = Top - rise;
            float d = (rise * rise - halfW * halfW) / (2f * halfW);
            float r = halfW + d;
            float u = dx + d;
            return spring + Mathf.Sqrt(Mathf.Max(0f, r * r - u * u));
        }
    }

    public readonly struct WallFaceHole
    {
        public readonly float Center;
        public readonly float HalfWidth;
        public readonly float Sill;
        public readonly float Top;
        public readonly bool IsGap;
        public readonly bool IsPointed;
        public readonly float RiseFactor;

        public WallFaceHole(
            float center, float halfWidth, float sill, float top,
            bool isGap = false, bool isPointed = false, float riseFactor = 1.3f)
        {
            Center = center;
            HalfWidth = halfWidth;
            Sill = sill;
            Top = top;
            IsGap = isGap;
            IsPointed = isPointed;
            RiseFactor = riseFactor;
        }

        public float HeadAt(float dx)
        {
            if (!IsPointed) return Top;
            float hw = Mathf.Max(0.05f, HalfWidth);
            float adx = Mathf.Min(Mathf.Abs(dx), hw);
            float rise = RiseFactor * hw;
            float spring = Top - rise;
            float d = (rise * rise - hw * hw) / (2f * hw);
            float r = hw + d;
            float u = adx + d;
            return spring + Mathf.Sqrt(Mathf.Max(0f, r * r - u * u));
        }
    }

    /// <summary>
    /// Multi-material procedural mesh accumulator (world-space UVs, beams, sloped/jagged walls,
    /// double-sided quads, and vertex-colored smooth strips) producing an ArrayMesh.
    /// </summary>
    public sealed class MeshBatchBuilder
    {
        private sealed class Bucket
        {
            public readonly Material Material;
            public readonly List<Vector3> Verts = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<Vector2> Uvs = new();
            public readonly List<Color> Colors = new();
            public readonly List<int> Tris = new();
            public bool HasColors;

            public Bucket(Material mat) => Material = mat;
        }

        private readonly Dictionary<Material, int> _bucketMap = new();
        private readonly List<Bucket> _buckets = new();
        private readonly Material _fallbackMaterial = new StandardMaterial3D { AlbedoColor = Colors.Gray, Roughness = 0.85f };

        public bool IsEmpty => _buckets.Count == 0;

        private Bucket GetBucket(Material mat)
        {
            Material key = mat ?? _fallbackMaterial;
            if (_bucketMap.TryGetValue(key, out int idx))
                return _buckets[idx];
            var b = new Bucket(key);
            _bucketMap[key] = _buckets.Count;
            _buckets.Add(b);
            return b;
        }

        public void Quad(
            Material mat,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD,
            Vector3 outwardNormal)
        {
            Bucket bk = GetBucket(mat);
            Vector3 nrm = outwardNormal.LengthSquared() > 1e-8f ? outwardNormal.Normalized() : Vector3.Up;
            int i0 = bk.Verts.Count;
            bk.Verts.Add(a); bk.Verts.Add(b); bk.Verts.Add(c); bk.Verts.Add(d);
            bk.Normals.Add(nrm); bk.Normals.Add(nrm); bk.Normals.Add(nrm); bk.Normals.Add(nrm);
            bk.Uvs.Add(uvA); bk.Uvs.Add(uvB); bk.Uvs.Add(uvC); bk.Uvs.Add(uvD);
            bk.Colors.Add(Colors.White); bk.Colors.Add(Colors.White); bk.Colors.Add(Colors.White); bk.Colors.Add(Colors.White);

            // Godot front-face winding: (b-a) x (c-a) points opposite to outwardNormal
            Vector3 cross = (b - a).Cross(c - a);
            if (cross.LengthSquared() < 1e-10f)
                cross = (c - a).Cross(d - a);
            if (cross.Dot(nrm) <= 0f)
            {
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 1); bk.Tris.Add(i0 + 2);
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 2); bk.Tris.Add(i0 + 3);
            }
            else
            {
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 2); bk.Tris.Add(i0 + 1);
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 3); bk.Tris.Add(i0 + 2);
            }
        }

        public void QuadSmooth(
            Material mat,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 nA, Vector3 nB, Vector3 nC, Vector3 nD,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            Bucket bk = GetBucket(mat);
            int i0 = bk.Verts.Count;
            bk.Verts.Add(a); bk.Verts.Add(b); bk.Verts.Add(c); bk.Verts.Add(d);
            bk.Normals.Add(nA.Normalized()); bk.Normals.Add(nB.Normalized());
            bk.Normals.Add(nC.Normalized()); bk.Normals.Add(nD.Normalized());
            bk.Uvs.Add(uvA); bk.Uvs.Add(uvB); bk.Uvs.Add(uvC); bk.Uvs.Add(uvD);
            bk.Colors.Add(Colors.White); bk.Colors.Add(Colors.White); bk.Colors.Add(Colors.White); bk.Colors.Add(Colors.White);

            Vector3 avgN = nA + nB + nC + nD;
            Vector3 cross = (b - a).Cross(c - a);
            if (cross.Dot(avgN) <= 0f)
            {
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 1); bk.Tris.Add(i0 + 2);
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 2); bk.Tris.Add(i0 + 3);
            }
            else
            {
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 2); bk.Tris.Add(i0 + 1);
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 3); bk.Tris.Add(i0 + 2);
            }
        }

        public void QuadSmoothC(
            Material mat,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 nA, Vector3 nB, Vector3 nC, Vector3 nD,
            Color cA, Color cB, Color cC, Color cD)
        {
            Bucket bk = GetBucket(mat);
            bk.HasColors = true;
            int i0 = bk.Verts.Count;
            bk.Verts.Add(a); bk.Verts.Add(b); bk.Verts.Add(c); bk.Verts.Add(d);
            bk.Normals.Add(nA.Normalized()); bk.Normals.Add(nB.Normalized());
            bk.Normals.Add(nC.Normalized()); bk.Normals.Add(nD.Normalized());
            bk.Uvs.Add(Vector2.Zero); bk.Uvs.Add(Vector2.Right); bk.Uvs.Add(Vector2.One); bk.Uvs.Add(Vector2.Up);
            bk.Colors.Add(cA); bk.Colors.Add(cB); bk.Colors.Add(cC); bk.Colors.Add(cD);

            Vector3 avgN = nA + nB + nC + nD;
            Vector3 cross = (b - a).Cross(c - a);
            if (cross.Dot(avgN) <= 0f)
            {
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 1); bk.Tris.Add(i0 + 2);
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 2); bk.Tris.Add(i0 + 3);
            }
            else
            {
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 2); bk.Tris.Add(i0 + 1);
                bk.Tris.Add(i0); bk.Tris.Add(i0 + 3); bk.Tris.Add(i0 + 2);
            }
        }

        public void Box(
            Material mat,
            Vector3 center,
            Vector3 size,
            float yawDeg = 0f,
            bool top = true,
            bool bottom = true,
            float uvScale = 0.35f)
        {
            float hx = size.X * 0.5f, hy = size.Y * 0.5f, hz = size.Z * 0.5f;
            if (hx <= 0.001f || hy <= 0.001f || hz <= 0.001f) return;
            Basis rot = Mathf.Abs(yawDeg) > 1e-4f
                ? Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(yawDeg), 0f))
                : Basis.Identity;

            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x, y, z);
            Vector3 p000 = P(-hx, -hy, -hz), p100 = P(hx, -hy, -hz), p110 = P(hx, hy, -hz), p010 = P(-hx, hy, -hz);
            Vector3 p001 = P(-hx, -hy, hz), p101 = P(hx, -hy, hz), p111 = P(hx, hy, hz), p011 = P(-hx, hy, hz);

            float ux = size.X * uvScale, uy = size.Y * uvScale, uz = size.Z * uvScale;
            Vector2 z00 = Vector2.Zero;
            if (top)
                Quad(mat, p010, p110, p111, p011, z00, new Vector2(ux, 0), new Vector2(ux, uz), new Vector2(0, uz), rot * Vector3.Up);
            if (bottom)
                Quad(mat, p001, p101, p100, p000, z00, new Vector2(ux, 0), new Vector2(ux, uz), new Vector2(0, uz), rot * Vector3.Down);
            Quad(mat, p011, p111, p101, p001, z00, new Vector2(ux, 0), new Vector2(ux, uy), new Vector2(0, uy), rot * Vector3.Back);
            Quad(mat, p110, p010, p000, p100, z00, new Vector2(ux, 0), new Vector2(ux, uy), new Vector2(0, uy), rot * Vector3.Forward);
            Quad(mat, p111, p110, p100, p101, z00, new Vector2(uz, 0), new Vector2(uz, uy), new Vector2(0, uy), rot * Vector3.Right);
            Quad(mat, p010, p011, p001, p000, z00, new Vector2(uz, 0), new Vector2(uz, uy), new Vector2(0, uy), rot * Vector3.Left);
        }

        public void Beam(Material mat, Vector3 p0, Vector3 p1, float width, float height, Vector3 upHint, float uvScale = 0.35f)
        {
            Vector3 dir = p1 - p0;
            float len = dir.Length();
            if (len < 0.005f) return;
            dir /= len;
            Vector3 right = dir.Cross(upHint);
            if (right.LengthSquared() < 1e-6f) right = dir.Cross(Vector3.Right);
            right = right.Normalized() * (width * 0.5f);
            Vector3 up = right.Cross(dir).Normalized() * (height * 0.5f);

            Vector3 a0 = p0 - right - up, b0 = p0 + right - up, c0 = p0 + right + up, d0 = p0 - right + up;
            Vector3 a1 = p1 - right - up, b1 = p1 + right - up, c1 = p1 + right + up, d1 = p1 - right + up;
            float ul = len * uvScale, uw = width * uvScale, uh = height * uvScale;
            Vector2 o = Vector2.Zero;

            Quad(mat, d0, c0, c1, d1, o, new Vector2(uw, 0), new Vector2(uw, ul), new Vector2(0, ul), up);
            Quad(mat, b0, a0, a1, b1, o, new Vector2(uw, 0), new Vector2(uw, ul), new Vector2(0, ul), -up);
            Quad(mat, c0, b0, b1, c1, o, new Vector2(uh, 0), new Vector2(uh, ul), new Vector2(0, ul), right);
            Quad(mat, a0, d0, d1, a1, o, new Vector2(uh, 0), new Vector2(uh, ul), new Vector2(0, ul), -right);
            Quad(mat, a0, b0, c0, d0, o, new Vector2(uw, 0), new Vector2(uw, uh), new Vector2(0, uh), -dir);
            Quad(mat, b1, a1, d1, c1, o, new Vector2(uw, 0), new Vector2(uw, uh), new Vector2(0, uh), dir);
        }

        public void WallFace(
            Material mat,
            Vector3 origin, Vector3 alongU, Vector3 outwardN,
            float len, float yMin,
            Func<float, float> top,
            IReadOnlyList<WallFaceHole> holes = null,
            float[] topBreaks = null,
            Func<float, float> low = null,
            float[] lowBreaks = null,
            float uvScale = 0.35f)
        {
            if (len <= 0.02f) return;
            var xs = new List<float> { 0f, len };
            if (topBreaks != null)
            {
                for (int i = 0; i < topBreaks.Length; i++)
                    if (topBreaks[i] > 0.01f && topBreaks[i] < len - 0.01f) xs.Add(topBreaks[i]);
            }
            if (lowBreaks != null)
            {
                for (int i = 0; i < lowBreaks.Length; i++)
                    if (lowBreaks[i] > 0.01f && lowBreaks[i] < len - 0.01f) xs.Add(lowBreaks[i]);
            }

            if (holes != null)
            {
                for (int i = 0; i < holes.Count; i++)
                {
                    WallFaceHole h = holes[i];
                    float h0 = Mathf.Clamp(h.Center - h.HalfWidth, 0f, len);
                    float h1 = Mathf.Clamp(h.Center + h.HalfWidth, 0f, len);
                    if (h1 <= h0 + 0.01f) continue;
                    xs.Add(h0);
                    xs.Add(h1);
                    if (h.IsPointed)
                    {
                        const int archSegs = 6;
                        for (int k = 1; k < archSegs; k++)
                            xs.Add(Mathf.Lerp(h0, h1, k / (float)archSegs));
                    }
                }
            }

            xs.Sort();
            var cleanX = new List<float>(xs.Count) { xs[0] };
            for (int i = 1; i < xs.Count; i++)
                if (xs[i] - cleanX[cleanX.Count - 1] > 0.005f) cleanX.Add(xs[i]);

            Vector3 P(float x, float y) => origin + alongU * x + Vector3.Up * y;

            for (int i = 0; i < cleanX.Count - 1; i++)
            {
                float x0 = cleanX[i], x1 = cleanX[i + 1];
                float xm = (x0 + x1) * 0.5f;
                float lo0 = low != null ? low(x0) : yMin;
                float lo1 = low != null ? low(x1) : yMin;
                float hi0 = top(x0);
                float hi1 = top(x1);
                if (hi0 <= lo0 + 0.01f && hi1 <= lo1 + 0.01f) continue;

                WallFaceHole? hit = null;
                if (holes != null)
                {
                    for (int h = 0; h < holes.Count; h++)
                    {
                        if (xm >= holes[h].Center - holes[h].HalfWidth && xm <= holes[h].Center + holes[h].HalfWidth)
                        {
                            hit = holes[h];
                            break;
                        }
                    }
                }

                if (hit == null)
                {
                    EmitWallStrip(mat, P, outwardN, x0, x1, lo0, lo1, hi0, hi1, uvScale);
                }
                else
                {
                    WallFaceHole h = hit.Value;
                    if (h.Sill > lo0 + 0.01f || h.Sill > lo1 + 0.01f)
                        EmitWallStrip(mat, P, outwardN, x0, x1, lo0, lo1, Mathf.Min(hi0, h.Sill), Mathf.Min(hi1, h.Sill), uvScale);

                    if (!h.IsGap)
                    {
                        float head0 = h.HeadAt(x0 - h.Center);
                        float head1 = h.HeadAt(x1 - h.Center);
                        if (hi0 > head0 + 0.01f || hi1 > head1 + 0.01f)
                            EmitWallStrip(mat, P, outwardN, x0, x1, Mathf.Max(lo0, head0), Mathf.Max(lo1, head1), hi0, hi1, uvScale);
                    }
                }
            }
        }

        private void EmitWallStrip(
            Material mat,
            Func<float, float, Vector3> p,
            Vector3 outwardN,
            float x0, float x1,
            float y00, float y10,
            float y01, float y11,
            float uvScale)
        {
            if ((y01 <= y00 + 0.005f) && (y11 <= y10 + 0.005f)) return;
            y01 = Mathf.Max(y00, y01);
            y11 = Mathf.Max(y10, y11);
            Quad(mat,
                p(x0, y00), p(x1, y10), p(x1, y11), p(x0, y01),
                new Vector2(x0 * uvScale, y00 * uvScale),
                new Vector2(x1 * uvScale, y10 * uvScale),
                new Vector2(x1 * uvScale, y11 * uvScale),
                new Vector2(x0 * uvScale, y01 * uvScale),
                outwardN);
        }

        // passed on purpose: Godot's binding makes empty ones itself and the collector can take them mid call
        private static readonly Godot.Collections.Array<Godot.Collections.Array> NoShapes = new();
        private static readonly Godot.Collections.Dictionary NoLods = new();

        public ArrayMesh ToMesh(out Material[] materials)
        {
            var mesh = new ArrayMesh();
            var mats = new List<Material>(_buckets.Count);
            for (int i = 0; i < _buckets.Count; i++)
            {
                Bucket bk = _buckets[i];
                if (bk.Tris.Count == 0 || bk.Verts.Count == 0) continue;

                using var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = bk.Verts.ToArray();
                arrays[(int)Mesh.ArrayType.Normal] = bk.Normals.ToArray();
                arrays[(int)Mesh.ArrayType.TexUV] = bk.Uvs.ToArray();
                if (bk.HasColors)
                    arrays[(int)Mesh.ArrayType.Color] = bk.Colors.ToArray();
                arrays[(int)Mesh.ArrayType.Index] = bk.Tris.ToArray();

                int surfIdx = mesh.GetSurfaceCount();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoLods);
                mesh.SurfaceSetMaterial(surfIdx, bk.Material);
                mats.Add(bk.Material);
            }
            materials = mats.ToArray();
            return mesh;
        }
    }

    /// <summary>
    /// Reusable procedural building mesh builder with world-scaled box UVs and separate
    /// floor, wall, and ceiling surfaces so real PBR materials can be applied to each.
    /// </summary>
    public static class RoomPlanMeshBuilder
    {
        private const float WallThickness = 0.24f;
        private const float SlabThickness = 0.16f;
        private const float LineEps = 0.08f;
        private const float UvTilesPerMetre = 0.35f;

        public static StaticBody3D BuildFloor(
            string name,
            float baseY,
            IReadOnlyList<RoomBox> rooms,
            IReadOnlyList<WallOpening> openings,
            Material wallMaterial,
            Material floorMaterial = null,
            Material ceilingMaterial = null)
        {
            var parts = new Dictionary<(Material, bool), SurfacePart>();
            var order = new List<SurfacePart>();
            SurfacePart Of(Material material, bool metres)
            {
                if (parts.TryGetValue((material, metres), out SurfacePart found)) return found;
                var made = new SurfacePart { Material = material, Metres = metres, Tool = new SurfaceTool() };
                made.Tool.Begin(Mesh.PrimitiveType.Triangles);
                // boxes: flat normals (smoothed across their corners, floors took no light from above and walls shaded in bands)
                made.Tool.SetSmoothGroup(uint.MaxValue);
                parts[(material, metres)] = made;
                order.Add(made);
                return made;
            }
            SurfacePart Mine(Material own, Material of_the_building) => own != null ? Of(own, true) : Of(of_the_building, false);
            var rails = new Dictionary<Material, SurfacePart>();

            // with rooms of different materials, a wall two rooms share is laid in two halves, each on its own side:
            // two walls in the same place would flicker through one another
            bool halves = false;
            for (int i = 0; i < rooms.Count; i++) halves |= rooms[i].Surfaces != null;

            var shared = new List<(float lo, float hi)>();
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomBox r = rooms[i];
                float w = r.X1 - r.X0;
                float d = r.Z1 - r.Z0;
                if (w <= 0.1f || d <= 0.1f) continue;
                RoomSurfaces own = r.Surfaces;

                if (r.HasFloor)
                    AddBox(Mine(own?.Floor, floorMaterial ?? wallMaterial),
                        new Vector3((r.X0 + r.X1) * 0.5f, baseY - SlabThickness * 0.5f, (r.Z0 + r.Z1) * 0.5f),
                        new Vector3(w, SlabThickness, d),
                        Colors.White);

                if (r.HasCeiling)
                    AddBox(Mine(own?.Ceiling, ceilingMaterial ?? wallMaterial),
                        new Vector3((r.X0 + r.X1) * 0.5f, baseY + r.WallH + SlabThickness * 0.5f, (r.Z0 + r.Z1) * 0.5f),
                        new Vector3(w, SlabThickness, d),
                        Colors.White);

                var face = new WallSide
                {
                    Wall = Mine(own?.Wall, wallMaterial),
                    Dado = own?.Dado != null && own.DadoHeight > 0.05f ? Of(own.Dado, true) : null,
                    DadoHeight = own?.DadoHeight ?? 0f
                };
                if (face.Dado != null && own.Trim != null)
                {
                    if (!rails.TryGetValue(own.Trim, out face.Rail))
                    {
                        face.Rail = new SurfacePart { Material = own.Trim, Metres = true, Tool = new SurfaceTool() };
                        face.Rail.Tool.Begin(Mesh.PrimitiveType.Triangles);
                        face.Rail.Tool.SetSmoothGroup(uint.MaxValue);
                        rails[own.Trim] = face.Rail;
                    }
                }

                for (int side = 0; side < 4; side++)
                {
                    bool alongX = side < 2;
                    float line = side == 0 ? r.Z0 : side == 1 ? r.Z1 : side == 2 ? r.X0 : r.X1;
                    float lo = alongX ? r.X0 : r.Z0, hi = alongX ? r.X1 : r.Z1;
                    face.Inward = (side & 1) == 0 ? 1f : -1f;
                    shared.Clear();
                    if (halves) Neighbours(rooms, i, side, line, lo, hi, shared);

                    // the stretches with a room behind are the half on this side, the others the whole wall
                    float at = lo;
                    for (int k = 0; k <= shared.Count; k++)
                    {
                        float from = k < shared.Count ? shared[k].lo : hi, to = k < shared.Count ? shared[k].hi : hi;
                        if (from > at + 0.02f)
                        {
                            face.From = -WallThickness * 0.5f;
                            face.To = WallThickness * 0.5f;
                            AddWallWithOpenings(face, alongX, line, at, from, baseY, r.WallH, openings, Colors.White, r.Tops?[side]);
                        }
                        if (k == shared.Count) break;
                        face.From = face.Inward > 0f ? 0f : -WallThickness * 0.5f;
                        face.To = face.Inward > 0f ? WallThickness * 0.5f : 0f;
                        AddWallWithOpenings(face, alongX, line, Mathf.Max(at, from), to, baseY, r.WallH, openings, Colors.White, r.Tops?[side]);
                        at = to;
                    }
                }
            }

            var mesh = new ArrayMesh();
            foreach (SurfacePart part in order)
            {
                part.Tool.GenerateNormals();
                part.Tool.SetMaterial(part.Material);
                part.Tool.Commit(mesh);
            }

            var body = new StaticBody3D { Name = name };
            body.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh });
            if (mesh.GetSurfaceCount() > 0)
                body.AddChild(new CollisionShape3D { Name = "Collider", Shape = mesh.CreateTrimeshShape() });
            if (rails.Count > 0)
            {
                // the rails are only looked at: nothing catches on them
                var drawn = new ArrayMesh();
                foreach (SurfacePart part in rails.Values)
                {
                    part.Tool.GenerateNormals();
                    part.Tool.SetMaterial(part.Material);
                    part.Tool.Commit(drawn);
                }
                body.AddChild(new MeshInstance3D { Name = "Rails", Mesh = drawn });
            }
            return body;
        }

        // one surface of the mesh: its material, and whether its UV are metres in the world
        private sealed class SurfacePart
        {
            public Material Material;
            public bool Metres;
            public SurfaceTool Tool;
        }

        // what one face of a wall is made of, and how far to each side of its line it goes
        private struct WallSide
        {
            public SurfacePart Wall, Dado, Rail;
            public float DadoHeight, From, To, Inward;
        }

        /// <summary>The stretches of a side of room i that have another room right behind them, in order and not overlapping.</summary>
        private static void Neighbours(IReadOnlyList<RoomBox> rooms, int i, int side, float line, float lo, float hi,
            List<(float lo, float hi)> into)
        {
            for (int j = 0; j < rooms.Count; j++)
            {
                if (j == i) continue;
                RoomBox o = rooms[j];
                float theirs = side == 0 ? o.Z1 : side == 1 ? o.Z0 : side == 2 ? o.X1 : o.X0;
                if (Mathf.Abs(theirs - line) > LineEps) continue;
                float a = Mathf.Max(lo, side < 2 ? o.X0 : o.Z0), b = Mathf.Min(hi, side < 2 ? o.X1 : o.Z1);
                if (b > a + 0.02f) into.Add((a, b));
            }
            into.Sort((a, b) => a.lo.CompareTo(b.lo));
            for (int k = into.Count - 1; k > 0; k--)
                if (into[k].lo <= into[k - 1].hi + 0.02f)
                {
                    into[k - 1] = (into[k - 1].lo, Mathf.Max(into[k - 1].hi, into[k].hi));
                    into.RemoveAt(k);
                }
        }

        private static void AddWallWithOpenings(
            WallSide face,
            bool alongX,
            float line,
            float segLo,
            float segHi,
            float baseY,
            float wallH,
            IReadOnlyList<WallOpening> openings,
            Color color,
            WallTop top)
        {
            // a piece from y0 up to y0 + h, between lo and hi: the dado below its height, the wall above it
            void Piece(SurfacePart part, float lo, float hi, float y0, float ya, float yb)
            {
                if (alongX) AddBox(part, lo, hi, line + face.From, line + face.To, y0, ya, yb, yb, ya, color);
                else AddBox(part, line + face.From, line + face.To, lo, hi, y0, ya, ya, yb, yb, color);
            }
            void Lay(float lo, float hi, float y0, float ya, float yb)
            {
                float rail = baseY + face.DadoHeight;
                if (face.Dado == null || y0 >= rail - 0.02f) { Piece(face.Wall, lo, hi, y0, ya, yb); return; }
                Piece(face.Dado, lo, hi, y0, Mathf.Min(ya, rail), Mathf.Min(yb, rail));
                if (Mathf.Max(ya, yb) <= rail + 0.02f) return;
                Piece(face.Wall, lo, hi, rail, Mathf.Max(ya, rail), Mathf.Max(yb, rail));
                if (face.Rail == null || Mathf.Min(ya, yb) <= rail) return;
                float flat = line + (face.Inward > 0f ? face.To : face.From);
                float out0 = Mathf.Min(flat, flat + face.Inward * 0.035f), out1 = Mathf.Max(flat, flat + face.Inward * 0.035f);
                float low = rail - 0.03f, high = rail + 0.03f;
                if (alongX) AddBox(face.Rail, lo, hi, out0, out1, low, high, high, high, high, color);
                else AddBox(face.Rail, out0, out1, lo, hi, low, high, high, high, high, color);
            }

            // a stretch of this wall, from y0 up to y0 + h, cut down to its uneven top if it has one
            void Segment(float lo, float hi, float y0, float h)
            {
                if (hi - lo <= 0.02f || h <= 0.02f) return;
                if (top == null) { Lay(lo, hi, y0, y0 + h, y0 + h); return; }
                var xs = new List<float> { lo, hi };
                foreach (float t in top.Turns)
                    if (t > lo + 0.01f && t < hi - 0.01f) xs.Add(t);
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k++)
                {
                    float ya = Mathf.Min(y0 + h, baseY + top.HeightAt(xs[k]));
                    float yb = Mathf.Min(y0 + h, baseY + top.HeightAt(xs[k + 1]));
                    if (ya <= y0 + 0.02f && yb <= y0 + 0.02f) continue;
                    if (xs[k + 1] - xs[k] <= 0.02f) continue;
                    Lay(xs[k], xs[k + 1], y0, Mathf.Max(y0, ya), Mathf.Max(y0, yb));
                }
            }

            var cuts = new List<WallOpening>();
            if (openings != null)
            {
                for (int i = 0; i < openings.Count; i++)
                {
                    WallOpening o = openings[i];
                    if (o.AlongX != alongX) continue;
                    if (Mathf.Abs(o.Line - line) > LineEps) continue;
                    if (o.Hi <= segLo + 0.02f || o.Lo >= segHi - 0.02f) continue;
                    cuts.Add(o);
                }
            }

            // Openings may stand one above another (a clerestory over an arcade, a rose window over a door), so the wall is laid span
            // by span between the sides of all of them: in each, what is left between one hole and the next above it. A piece that
            // goes on unchanged into the next span stays one piece.
            var xs = new List<float> { segLo, segHi };
            foreach (var o in cuts)
            {
                float lo = Mathf.Clamp(o.Lo, segLo, segHi), hi = Mathf.Clamp(o.Hi, segLo, segHi);
                xs.Add(lo);
                xs.Add(hi);
                if (o.IsPointed)
                    for (int s = 1; s < 5; s++) xs.Add(Mathf.Lerp(lo, hi, s / 5f));
            }
            xs.Sort();
            cuts.Sort((a, b) => a.Sill.CompareTo(b.Sill));

            var open = new List<(float y0, float y1, float x0, float x1)>();     // the pieces still going on
            var here = new List<(float y0, float y1)>();
            float at = segLo;
            foreach (float next in xs)
            {
                if (next <= at + 0.02f) continue;
                float mid = (at + next) * 0.5f, solid = 0f;
                here.Clear();
                foreach (var o in cuts)
                {
                    float sill = o.Sill > 0.02f ? o.Sill : 0f;
                    if (mid < o.Lo || mid > o.Hi || sill >= wallH) continue;      // beside this span, or above this wall
                    if (sill > solid + 0.02f) here.Add((solid, sill));
                    float head = o.IsGap ? wallH : o.IsPointed ? o.HeadAt(mid) : o.Top;
                    solid = Mathf.Max(solid, head >= wallH - 0.02f ? wallH : head);
                }
                if (wallH - solid > 0.02f) here.Add((solid, wallH));

                for (int i = open.Count - 1; i >= 0; i--)
                {
                    var piece = open[i];
                    int same = here.IndexOf((piece.y0, piece.y1));
                    if (same >= 0)
                    {
                        open[i] = (piece.y0, piece.y1, piece.x0, next);
                        here.RemoveAt(same);
                        continue;
                    }
                    Segment(piece.x0, piece.x1, baseY + piece.y0, piece.y1 - piece.y0);
                    open.RemoveAt(i);
                }
                foreach (var span in here) open.Add((span.y0, span.y1, at, next));
                at = next;
            }
            foreach (var piece in open) Segment(piece.x0, piece.x1, baseY + piece.y0, piece.y1 - piece.y0);
        }

        private static void AddBox(SurfacePart part, Vector3 c, Vector3 s, Color col)
        {
            float top = c.Y + s.Y * 0.5f;
            AddBox(part, c.X - s.X * 0.5f, c.X + s.X * 0.5f, c.Z - s.Z * 0.5f, c.Z + s.Z * 0.5f, c.Y - s.Y * 0.5f, top, top, top, top, col);
        }

        /// <summary>A box whose four top corners may stand at different heights (y at x0z0, x1z0, x1z1, x0z1).</summary>
        private static void AddBox(SurfacePart part, float x0, float x1, float z0, float z1, float y0,
            float y00, float y10, float y11, float y01, Color col)
        {
            SurfaceTool st = part.Tool;
            Vector3 p000 = new(x0, y0, z0);
            Vector3 p100 = new(x1, y0, z0);
            Vector3 p110 = new(x1, y10, z0);
            Vector3 p010 = new(x0, y00, z0);
            Vector3 p001 = new(x0, y0, z1);
            Vector3 p101 = new(x1, y0, z1);
            Vector3 p111 = new(x1, y11, z1);
            Vector3 p011 = new(x0, y01, z1);

            st.SetColor(col);
            if (part.Metres)
            {
                // metres in the world: the pieces round a door or a window are one wall
                AddQuadWorld(st, p010, p110, p111, p011, 0);
                AddQuadWorld(st, p001, p101, p100, p000, 0);
                AddQuadWorld(st, p011, p111, p101, p001, 1);
                AddQuadWorld(st, p110, p010, p000, p100, 1);
                AddQuadWorld(st, p111, p110, p100, p101, 2);
                AddQuadWorld(st, p010, p011, p001, p000, 2);
                return;
            }

            float ux = (x1 - x0) * UvTilesPerMetre;
            float uy = (Mathf.Max(Mathf.Max(y00, y10), Mathf.Max(y11, y01)) - y0) * UvTilesPerMetre;
            float uz = (z1 - z0) * UvTilesPerMetre;

            // the sides' texture hangs from the highest corner, so a lower one only cuts it
            float ymax = y0 + uy / UvTilesPerMetre;
            float Drop(float y) => (ymax - y) * UvTilesPerMetre;

            AddQuadUv(st, p010, p110, p111, p011, ux, uz);
            AddQuadUv(st, p001, p101, p100, p000, ux, uz);
            AddQuadUv(st, p011, p111, p101, p001, ux, uy, Drop(y01), Drop(y11));
            AddQuadUv(st, p110, p010, p000, p100, ux, uy, Drop(y10), Drop(y00));
            AddQuadUv(st, p111, p110, p100, p101, uz, uy, Drop(y11), Drop(y10));
            AddQuadUv(st, p010, p011, p001, p000, uz, uy, Drop(y00), Drop(y01));
        }

        // a face flat (0: UV = x, z) or standing, along x (1: x, y) or along z (2: z, y)
        private static void AddQuadWorld(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int lie)
        {
            Vector2 At(Vector3 p) => lie == 0 ? new Vector2(p.X, p.Z) : lie == 1 ? new Vector2(p.X, p.Y) : new Vector2(p.Z, p.Y);
            foreach (Vector3 p in new[] { a, b, c, a, c, d })
            {
                st.SetUV(At(p));
                st.AddVertex(p);
            }
        }

        private static void AddQuadUv(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u, float v,
            float va = 0f, float vb = 0f)
        {
            st.SetUV(new Vector2(0f, va)); st.AddVertex(a);
            st.SetUV(new Vector2(u, vb)); st.AddVertex(b);
            st.SetUV(new Vector2(u, v)); st.AddVertex(c);

            st.SetUV(new Vector2(0f, va)); st.AddVertex(a);
            st.SetUV(new Vector2(u, v)); st.AddVertex(c);
            st.SetUV(new Vector2(0f, v)); st.AddVertex(d);
        }
    }
}
