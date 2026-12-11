using System;
using System.Collections.Generic;
using Godot;

namespace DesertPrototype
{
    /// <summary>A small mesh builder for what stands on the flying island (the jetty, the davit, the cleats): boxes, beams and
    /// cones with a colour in every vertex, for desert_prop.gdshader (rgb the colour, alpha the paving, uv.x the light of its
    /// own, uv.y the matter). The translation of Unity's IslandMesh.cs: same shapes, same numbers.
    ///
    /// Every position is moved up by <see cref="Lift"/>, and the node that holds the mesh is put that much lower: the shader
    /// darkens what is near the bottom of an object, and the whole island hangs far from any ground.
    ///
    /// Triangles are collected in Unity's order, with Unity's normals, and turned round when the mesh is made
    /// (<see cref="AddSurface"/>): the port keeps Unity's numbers in a world of the other handedness, so what faces out there
    /// needs the other winding here.</summary>
    internal sealed class IslandMesh
    {
        public const float Lift = 80f;
        /// <summary>The matters of desert_prop.gdshader (uv.y of the vertices). Rust is the old iron of the island's works.</summary>
        public const float Stone = 0f, Organic = 1f, Smooth = 2f, Rust = 5f;

        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Color> _c = new();
        private readonly List<Vector2> _uv = new();
        private readonly List<int> _t = new();

        /// <summary>The matter (uv.y) and the light of its own (uv.x: up to 0.48 a steady glow; from 0.5 a flame) of the
        /// vertices that are added from now on.</summary>
        public float Surf = Stone, Emit;
        /// <summary>The amount of paving (the alpha of the vertices, when the material has _Paving on) of the vertices that are
        /// added from now on: 1 where the top of a box is a paved floor.</summary>
        public float Pave;

        public int Vert(Vector3 p, Vector3 normal, Color col)
        {
            col.A = Pave;
            _v.Add(new Vector3(p.X, p.Y + Lift, p.Z));
            _n.Add(normal);
            _c.Add(col);
            _uv.Add(new Vector2(Emit, Surf));
            return _v.Count - 1;
        }

        public void Tri(int a, int b, int d) { _t.Add(a); _t.Add(b); _t.Add(d); }

        /// <summary>A flat quad, whichever way round its corners are given, with its front towards 'facing'.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 facing, Color col)
        {
            Vector3 nrm = (b - a).Cross(cc - a);
            if (nrm.LengthSquared() < 1e-12f) nrm = (cc - a).Cross(d - a);
            if (nrm.LengthSquared() < 1e-12f) return;
            if (nrm.Dot(facing) < 0f) { (b, d) = (d, b); nrm = -nrm; }
            nrm = nrm.Normalized();
            int i = Vert(a, nrm, col);
            Vert(b, nrm, col); Vert(cc, nrm, col); Vert(d, nrm, col);
            Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
        }

        /// <summary>A quad with a normal for every corner (the side of a cone).</summary>
        private void QuadSmooth(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Color col)
        {
            Vector3 flat = (b - a).Cross(cc - a);
            if (flat.LengthSquared() < 1e-12f) flat = (cc - a).Cross(d - a);
            if (flat.LengthSquared() < 1e-12f) return;
            if (flat.Dot(na + nb + nc + nd) < 0f) { (b, d) = (d, b); (nb, nd) = (nd, nb); }
            int i = Vert(a, na, col);
            Vert(b, nb, col); Vert(cc, nc, col); Vert(d, nd, col);
            Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
        }

        /// <summary>A box with its sides along the axes.</summary>
        public void Box(Vector3 centre, Vector3 size, Color col, bool top = true, bool bottom = true)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float sx, float sy, float sz) => centre + new Vector3(sx * h.X, sy * h.Y, sz * h.Z);
            Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), new Vector3(1f, 0f, 0f), col);
            Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), new Vector3(-1f, 0f, 0f), col);
            if (top) Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), new Vector3(0f, 1f, 0f), col);
            if (bottom) Quad(P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), new Vector3(0f, -1f, 0f), col);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), new Vector3(0f, 0f, 1f), col);
            Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), new Vector3(0f, 0f, -1f), col);
        }

        /// <summary>A square-section beam from a to b ('wide' across the horizontal, 'high' across the other).</summary>
        public void Beam(Vector3 a, Vector3 b, float wide, float high, Color col)
        {
            Vector3 d = b - a;
            float len = d.Length();
            if (len < 1e-4f) return;
            d /= len;
            Vector3 side = new Vector3(0f, 1f, 0f).Cross(d);
            if (side.LengthSquared() < 1e-6f) side = new Vector3(1f, 0f, 0f).Cross(d);
            side = side.Normalized();
            Vector3 up = d.Cross(side).Normalized();
            Vector3 sw = side * (wide * 0.5f), uh = up * (high * 0.5f);
            Vector3 a0 = a - sw - uh, a1 = a + sw - uh, a2 = a + sw + uh, a3 = a - sw + uh;
            Vector3 b0 = b - sw - uh, b1 = b + sw - uh, b2 = b + sw + uh, b3 = b - sw + uh;
            Quad(a0, a1, b1, b0, -up, col);
            Quad(a3, a2, b2, b3, up, col);
            Quad(a0, a3, b3, b0, -side, col);
            Quad(a1, a2, b2, b1, side, col);
            Quad(a0, a1, a2, a3, -d, col);
            Quad(b0, b1, b2, b3, d, col);
        }

        /// <summary>A cone with its ends cut (a cylinder when the radii are equal) from the centre of one end to the centre of
        /// the other, round and smooth. 'inward': the wall of a hollow shape, seen from inside (culling hides the inside of
        /// an outward wall).</summary>
        public void Frustum(Vector3 a, Vector3 b, float ra, float rb, int segs, Color col, bool capA = true, bool capB = true, bool inward = false)
        {
            Vector3 axis = b - a;
            float len = axis.Length();
            if (len < 1e-4f || segs < 3) return;
            axis /= len;
            Vector3 u = Mathf.Abs(axis.Y) < 0.9f
                ? axis.Cross(new Vector3(0f, 1f, 0f)).Normalized()
                : axis.Cross(new Vector3(1f, 0f, 0f)).Normalized();
            Vector3 w = axis.Cross(u);
            float slope = (ra - rb) / len;
            Vector3 Radial(int k) { float th = k * 2f * Mathf.Pi / segs; return u * Mathf.Cos(th) + w * Mathf.Sin(th); }
            for (int k = 0; k < segs; k++)
            {
                Vector3 r0 = Radial(k), r1 = Radial(k + 1);
                Vector3 n0 = (r0 + axis * slope).Normalized(), n1 = (r1 + axis * slope).Normalized();
                if (inward) { n0 = -n0; n1 = -n1; }
                QuadSmooth(a + r0 * ra, b + r0 * rb, b + r1 * rb, a + r1 * ra, n0, n0, n1, n1, col);
            }
            if (capA && ra > 0f) Cap(a, -axis, ra, u, w, segs, col);
            if (capB && rb > 0f) Cap(b, axis, rb, u, w, segs, col);
        }

        private void Cap(Vector3 centre, Vector3 outward, float r, Vector3 u, Vector3 w, int segs, Color col)
        {
            int cc = Vert(centre, outward, col);
            int first = _v.Count;
            for (int k = 0; k < segs; k++)
            {
                float th = k * 2f * Mathf.Pi / segs;
                Vert(centre + (u * Mathf.Cos(th) + w * Mathf.Sin(th)) * r, outward, col);
            }
            for (int k = 0; k < segs; k++)
            {
                int p = first + k, q = first + (k + 1) % segs;
                Vector3 flat = (_v[p] - _v[cc]).Cross(_v[q] - _v[cc]);
                if (flat.Dot(outward) > 0f) Tri(cc, p, q); else Tri(cc, q, p);
            }
        }

        /// <summary>The round grip at the end of a lever, with its middle at 'at' and a radius 'r' (a cylinder with its edges
        /// taken off).</summary>
        public void Knob(Vector3 at, float r, Color col)
        {
            float wasSurf = Surf;
            Surf = Smooth;
            Vector3 up = new(0f, 1f, 0f), low = at - up * (r * 0.45f), high = at + up * (r * 0.45f);
            Frustum(at - up * r, low, r * 0.5f, r, 10, col, true, false);
            Frustum(low, high, r, r, 10, col, false, false);
            Frustum(high, at + up * r, r, r * 0.5f, 10, col, false, true);
            Surf = wasSurf;
        }

        /// <summary>A lantern that stands with its floor at 'at': an iron floor and four corner bars, the glass between them that
        /// shines with its own light, a hipped iron roof and a knob on top. 'w' is the width of the floor and 'h' the height
        /// of the box under the roof's top.</summary>
        public void Lantern(Vector3 at, float w, float h, Color iron, Color glass)
        {
            float wasEmit = Emit, wasSurf = Surf;
            Surf = Smooth;
            Emit = 0f;
            Box(at + new Vector3(0f, h * 0.05f, 0f), new Vector3(w, h * 0.1f, w), iron);
            float bar = w * 0.11f, off = (w - bar) * 0.5f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    Box(at + new Vector3(sx * off, h * 0.41f, sz * off), new Vector3(bar, h * 0.62f, bar), iron);
            Emit = 0.46f;
            float pane = w - bar * 1.3f;
            Box(at + new Vector3(0f, h * 0.41f, 0f), new Vector3(pane, h * 0.62f, pane), glass, false, false);
            Emit = 0f;
            Box(at + new Vector3(0f, h * 0.745f, 0f), new Vector3(w, h * 0.05f, w), iron);
            Frustum(at + new Vector3(0f, h * 0.77f, 0f), at + new Vector3(0f, h * 0.97f, 0f), w * 0.70f, w * 0.17f, 8, iron);
            Box(at + new Vector3(0f, h * 1.01f, 0f), new Vector3(w * 0.15f, h * 0.12f, w * 0.15f), iron);
            Emit = wasEmit; Surf = wasSurf;
        }

        public ArrayMesh ToMesh(Material material)
        {
            var mesh = new ArrayMesh();
            AddSurface(mesh, _v, _n, _c, _uv, _t.ToArray(), 0, _t.Count, material);
            return mesh;
        }

        /// <summary>Adds to the mesh one surface with the triangles tris[from .. from + count), given in Unity's order: only the
        /// vertices they use, and each triangle turned round.</summary>
        public static void AddSurface(ArrayMesh mesh, List<Vector3> pos, List<Vector3> nrm, List<Color> col, List<Vector2> uv,
            int[] tris, int from, int count, Material material)
        {
            if (count <= 0) return;
            var map = new int[pos.Count];
            Array.Fill(map, -1);
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color>();
            var t = new List<Vector2>();
            var index = new int[count];
            for (int k = 0; k < count; k++)
            {
                int i = tris[from + k];
                if (map[i] < 0) { map[i] = v.Count; v.Add(pos[i]); n.Add(nrm[i]); c.Add(col[i]); t.Add(uv[i]); }
                index[k] = map[i];
            }
            for (int k = 0; k + 2 < count; k += 3) (index[k + 1], index[k + 2]) = (index[k + 2], index[k + 1]);

            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = v.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = n.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = c.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = t.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = index;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }
    }
}
