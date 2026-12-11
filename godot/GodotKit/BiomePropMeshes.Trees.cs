using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Broadleaf trees and firs: a trunk with bent limbs (surface 0, in the matter of bark) and cards of leaves cut out by a
    /// texture (surface 1: the left half of the atlas for broad leaves, the right one for fir fronds). A card takes the
    /// normals of the crown and not its own, so that a tree is lit like a ball of leaves, and the alpha of its colour says
    /// how much it sways. Whoever draws them gives each surface its material.
    /// </summary>
    public static partial class BiomePropMeshes
    {
        private static readonly Dictionary<(BiomePropKind, bool), ArrayMesh> TreeMeshes = new();

        public static bool IsTree(BiomePropKind kind) => kind is BiomePropKind.Broadleaf or BiomePropKind.Fir or BiomePropKind.FrostFir;

        /// <summary>A tree of that kind, in one of its two shapes.</summary>
        public static ArrayMesh Tree(BiomePropKind kind, bool alternate)
        {
            lock (LockObj)
            {
                if (!TreeMeshes.TryGetValue((kind, alternate), out ArrayMesh mesh))
                    TreeMeshes[(kind, alternate)] = mesh = BuildTree(kind != BiomePropKind.Broadleaf, kind == BiomePropKind.FrostFir, alternate);
                return mesh;
            }
        }

        private static ArrayMesh BuildTree(bool fir, bool frozen, bool alternate)
        {
            var wood = new PropMeshBuilder(Surf.Bark);
            var leaves = new Cards();
            var rng = new Random((frozen ? 6821 : fir ? 2207 : 4519) + (alternate ? 129 : 0));
            Color bark = frozen ? C(119 / 255f, 116 / 255f, 105 / 255f) : C(100 / 255f, 72 / 255f, 53 / 255f);
            if (fir) Fir(wood, leaves, rng, bark, alternate);
            else Broadleaf(wood, leaves, rng, bark, alternate);
            ArrayMesh mesh = wood.Done();
            leaves.AddTo(mesh);
            return mesh;
        }

        private static float Rf(Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        private static void Broadleaf(PropMeshBuilder wood, Cards leaves, Random rng, Color bark, bool spreading)
        {
            var knee = new Vector3(0.12f, spreading ? 2.25f : 3.0f, -0.11f);
            Vector3 fork = spreading ? new Vector3(-0.48f, 4.25f, 0.13f) : new Vector3(0.45f, 5.3f, 0.02f);
            BentLimb(wood, Vector3.Down * 0.25f, knee, fork, 0.38f, 0.25f, 0.13f, 9, bark);
            for (int branch = 0; branch < 7; branch++)
            {
                float angle = branch * 2.399963f + Rf(rng, -0.35f, 0.35f);
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float level = branch / 6f;
                Vector3 root = knee.Lerp(fork, 0.34f + 0.62f * level);
                float width = spreading ? 1.37f : 1f;
                Vector3 elbow = root + dir * ((1.4f - 0.6f * level) * width) + Vector3.Up * 0.92f;
                Vector3 tip = elbow + dir * (Mathf.Lerp(2.2f, 0.76f, level) * width) + Vector3.Up * (1.0f + level * 1.1f);
                BentLimb(wood, root, elbow, tip, 0.14f - level * 0.055f, 0.080f, 0.018f, 6, bark);

                for (int card = 0; card < 7; card++)
                {
                    float yaw = Rf(rng, 0f, 6.2832f);
                    var wing = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                    Vector3 side = wing.Cross(Vector3.Up);
                    float radius = Mathf.Lerp(1.4f, 0.94f, level) * Rf(rng, 0.78f, 1.22f);
                    Vector3 middle = elbow.Lerp(tip, Rf(rng, 0.46f, 1.16f)) + wing * Rf(rng, 0.08f, 0.97f) + Vector3.Up * Rf(rng, -0.37f, 1.15f);
                    float light = Rf(rng, 0.82f, 1f);
                    var color = new Color(light * Rf(rng, 0.88f, 1f), light * (spreading ? 0.92f : 1f), light * (spreading ? 0.80f : 0.91f), 0.48f + level * 0.46f);
                    Vector3 up = (Vector3.Up * Rf(rng, 0.52f, 0.88f) + wing * 0.75f) * radius;
                    CrownCard(leaves, middle, side * radius, up, tip, 0.9f, color);
                }
            }
        }

        private static void Fir(PropMeshBuilder wood, Cards leaves, Random rng, Color bark, bool slender)
        {
            float h = Rf(rng, 9f, 17f) * (slender ? 1.13f : 1f);
            float rBase = h * Rf(rng, 0.17f, 0.23f) * (slender ? 0.74f : 1f);
            Limb(wood, Vector3.Down * 0.3f, Vector3.Up * (h * 0.90f), 0.17f + h * 0.010f, 0.05f, 6, bark);
            float tone = Rf(rng, 0.80f, 1.0f), hue = Rf(rng, 0f, 1f);
            float tr = Mathf.Lerp(0.75f, 0.95f, hue) * tone, tg = Mathf.Lerp(0.95f, 1.0f, hue) * tone, tb = Mathf.Lerp(0.95f, 0.75f, hue) * tone;
            const int tiers = 9;
            float yaw0 = Rf(rng, 0f, 6.2832f);
            for (int t = 0; t < tiers; t++)
            {
                float f = t / (float)(tiers - 1);                                       // 0 low .. 1 at the top
                float y = h * ((slender ? 0.19f : 0.10f) + (slender ? 0.63f : 0.72f) * f);
                float reach = rBase * Mathf.Pow(1f - f, 0.9f) + 0.6f;
                int n = 10 - t / 2;
                float ao = Mathf.Lerp(0.74f, 1.0f, f);
                for (int k = 0; k < n; k++)
                {
                    float yaw = yaw0 + t * 0.9f + k * 6.2832f / n + Rf(rng, -0.2f, 0.2f);
                    var dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                    var side = new Vector3(-dir.Z, 0f, dir.X);
                    float len = reach * Rf(rng, 1.05f, 1.3f), wid = Mathf.Max(0.5f, reach * 0.58f);
                    Vector3 inner = Vector3.Up * (y + Rf(rng, -0.36f, 0.36f)) + dir * 0.15f;
                    Vector3 tip = inner + dir * len + Vector3.Down * (len * Rf(rng, 0.16f, 0.49f));
                    Vector3 nrm = (dir + Vector3.Up * 0.55f).Normalized();
                    var cIn = new Color(tr * ao, tg * ao, tb * ao, 0.05f);
                    var cTip = new Color(tr * ao, tg * ao, tb * ao, 0.55f * (0.4f + 0.6f * f));
                    Vector3 sag = Vector3.Down * (wid * 0.54f);                          // a trough: it has a body seen from the side
                    int i = leaves.Add(inner - side * wid, nrm, 0f, 1f, cIn, fronds: true);
                    leaves.Add(inner + sag, nrm, 0.5f, 1f, cIn, true);
                    leaves.Add(inner + side * wid, nrm, 1f, 1f, cIn, true);
                    leaves.Add(tip - side * (wid * 0.9f), nrm, 0f, 0f, cTip, true);
                    leaves.Add(tip + sag, nrm, 0.5f, 0f, cTip, true);
                    leaves.Add(tip + side * (wid * 0.9f), nrm, 1f, 0f, cTip, true);
                    leaves.Quad(i, i + 1, i + 4, i + 3);
                    leaves.Quad(i + 1, i + 2, i + 5, i + 4);
                }
            }
            // the leader: three upright cards that end the tree in a point
            for (int k = 0; k < 3; k++)
            {
                float yaw = yaw0 + k * 2.0944f;
                var dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var side = new Vector3(-dir.Z, 0f, dir.X);
                Vector3 inner = Vector3.Up * (h * 0.86f), tip = Vector3.Up * h;
                const float wid = 0.42f;
                Vector3 nrm = (dir * 0.9f + Vector3.Up * 0.5f).Normalized();
                var cIn = new Color(tr * 0.9f, tg * 0.9f, tb * 0.9f, 0.05f);
                var cTip = new Color(tr * 0.9f, tg * 0.9f, tb * 0.9f, 0.30f);
                int i = leaves.Add(inner - side * wid, nrm, 0f, 1f, cIn, true);
                leaves.Add(inner + side * wid, nrm, 1f, 1f, cIn, true);
                leaves.Add(tip + side * (wid * 0.25f), nrm, 1f, 0f, cTip, true);
                leaves.Add(tip - side * (wid * 0.25f), nrm, 0f, 0f, cTip, true);
                leaves.Quad(i, i + 1, i + 2, i + 3);
            }
        }

        // a card of leaves about 'c' with half sides 'r' and 'u'
        private static void CrownCard(Cards b, Vector3 c, Vector3 r, Vector3 u, Vector3 crown, float yScale, Color col)
        {
            Vector3 p0 = c - r - u, p1 = c + r - u, p2 = c + r + u, p3 = c - r + u;
            int i = b.Add(p0, CrownNormal(p0, crown, yScale), 0f, 0f, col, false);
            b.Add(p1, CrownNormal(p1, crown, yScale), 1f, 0f, col, false);
            b.Add(p2, CrownNormal(p2, crown, yScale), 1f, 1f, col, false);
            b.Add(p3, CrownNormal(p3, crown, yScale), 0f, 1f, col, false);
            b.Quad(i, i + 1, i + 2, i + 3);
        }

        // away from the middle of the crown, a little towards the sky
        private static Vector3 CrownNormal(Vector3 p, Vector3 crown, float yScale)
        {
            Vector3 d = p - crown;
            d.Y *= yScale;
            return (d.Normalized() + Vector3.Up * 0.15f).Normalized();
        }

        // a bent, tapering branch of three rings
        private static void BentLimb(PropMeshBuilder b, Vector3 start, Vector3 bend, Vector3 tip, float r0, float r1, float r2, int sides, Color col)
        {
            Vector3 first = (bend - start).Normalized(), last = (tip - bend).Normalized();
            Vector3 seam = first.Cross(last).Normalized();
            if (seam.LengthSquared() < 0.5f) seam = first.Cross(Mathf.Abs(first.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized();
            int bottom = b.Count;
            void Ring(Vector3 centre, Vector3 axis, float radius)
            {
                Vector3 around = axis.Cross(seam);
                for (int side = 0; side < sides; side++)
                {
                    float a = side * (Mathf.Tau / sides);
                    Vector3 normal = seam * Mathf.Cos(a) + around * Mathf.Sin(a);
                    b.Vn(centre + normal * radius, normal, col);
                }
            }
            Ring(start, first, r0);
            Ring(bend, (first + last).Normalized(), r1);
            Ring(tip, last, r2);
            for (int ring = 0; ring < 2; ring++)
                for (int side = 0; side < sides; side++)
                {
                    int row = bottom + ring * sides, next = (side + 1) % sides;
                    float a = (side + 0.5f) * (Mathf.Tau / sides);
                    Vector3 outward = seam * Mathf.Cos(a) + (ring == 0 ? first : last).Cross(seam) * Mathf.Sin(a);
                    b.TriOutward(row + side, row + next, row + sides + next, outward);
                    b.TriOutward(row + side, row + sides + next, row + sides + side, outward);
                }
        }

        // a tapering cylinder from a to c
        private static void Limb(PropMeshBuilder b, Vector3 a, Vector3 c, float r0, float r1, int seg, Color col)
        {
            Vector3 axis = c - a;
            float len = axis.Length();
            if (len < 1e-4f) return;
            axis /= len;
            Vector3 u = axis.Cross(Mathf.Abs(axis.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized(), v = axis.Cross(u);
            int i0 = b.Count;
            for (int j = 0; j <= seg; j++)
            {
                float ang = j * Mathf.Tau / seg;
                Vector3 radial = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
                b.Vn(a + radial * r0, radial, col);
                b.Vn(c + radial * r1, radial, col);
            }
            for (int j = 0; j < seg; j++)
            {
                int k = i0 + j * 2;
                float ang = (j + 0.5f) * Mathf.Tau / seg;
                Vector3 outward = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
                b.TriOutward(k, k + 1, k + 3, outward);
                b.TriOutward(k, k + 3, k + 2, outward);
            }
        }

        /// <summary>The cards of leaves: both sides are drawn, so their winding does not matter.</summary>
        private sealed class Cards
        {
            private readonly List<Vector3> _v = new();
            private readonly List<Vector3> _n = new();
            private readonly List<Color> _c = new();
            private readonly List<Vector2> _uv = new();
            private readonly List<int> _t = new();

            // u across and v up within the card's own half of the atlas
            public int Add(Vector3 p, Vector3 normal, float u, float v, Color col, bool fronds)
            {
                _v.Add(p);
                _n.Add(normal);
                _c.Add(col);
                _uv.Add(new Vector2((fronds ? 0.502f : 0.002f) + u * 0.496f, 1f - v));
                return _v.Count - 1;
            }

            public void Quad(int a, int b, int c, int d)
            {
                _t.Add(a); _t.Add(b); _t.Add(c);
                _t.Add(a); _t.Add(c); _t.Add(d);
            }

            public void AddTo(ArrayMesh mesh)
            {
                using var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
                arrays[(int)Mesh.ArrayType.Normal] = _n.ToArray();
                arrays[(int)Mesh.ArrayType.Color] = _c.ToArray();
                arrays[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
                arrays[(int)Mesh.ArrayType.Index] = _t.ToArray();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            }
        }
    }
}
