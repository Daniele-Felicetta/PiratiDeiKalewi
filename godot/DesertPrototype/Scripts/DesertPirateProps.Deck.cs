using System;
using Godot;
using Sculpt = DesertPrototype.DesertCreatureModels.MeshSculpt;

namespace DesertPrototype
{
    // Pirati dei Kalewi: what stands on the island's deck where the church had its graveyard (the island's stores), and
    // the wheel on the wall where the hotel had its eye.
    public static partial class DesertPirateProps
    {
        /// <summary>A barrel (0), two crates (1) or a mooring post with its rope (2).</summary>
        public static Node3D Stores(int kind)
        {
            Materials();
            var root = new Node3D();
            switch (kind)
            {
                case 0:
                    Put(root, Barrel(0.29f, 0.92f), Vector3.Zero);
                    break;
                case 1:
                    Put(root, Crate(0.62f), Vector3.Zero, 8f);
                    Put(root, Crate(0.36f), new Vector3(0.04f, 0.62f, -0.03f), -19f);
                    break;
                default:
                    var rope = Plain(new Color(0.56f, 0.44f, 0.28f), 0.95f);
                    var m = new Sculpt();
                    m.Turn(_oak, Vector3.Zero, 14, new Vector2(0.001f, 0f), new Vector2(0.15f, 0f), new Vector2(0.125f, 0.82f),
                        new Vector2(0.17f, 0.86f), new Vector2(0.16f, 0.97f), new Vector2(0.001f, 1.0f));
                    for (int i = 0; i < 4; i++)         // wound round it
                        m.Turn(rope, new Vector3(0f, 0.44f + i * 0.05f, 0f), 18, new Vector2(0.135f, -0.026f), new Vector2(0.168f, 0f), new Vector2(0.135f, 0.026f));
                    for (int i = 0; i < 3; i++)         // and the rest coiled at its foot
                        m.Turn(rope, new Vector3(0.02f, 0.03f + i * 0.045f, -0.01f), 22,
                            new Vector2(0.24f - i * 0.02f, -0.028f), new Vector2(0.285f - i * 0.02f, 0f), new Vector2(0.24f - i * 0.02f, 0.028f));
                    Put(root, m.Build(), Vector3.Zero);
                    break;
            }
            return root;
        }

        /// <summary>A spare anchor left standing on its crown, without its stock: shank, ring, two arms and their flukes.</summary>
        public static Node3D SpareAnchor()
        {
            Materials();
            var m = new Sculpt();
            m.Beam(_iron, new Vector3(0f, 0.04f, 0f), new Vector3(0f, 1.18f, 0f), 0.09f, 0.075f);
            m.Ring(_iron, new Vector3(0f, 1.29f, 0f), 0.105f, 0.024f);
            m.Box(_iron, new Vector3(0f, 1.17f, 0f), new Vector3(0.13f, 0.06f, 0.1f));
            m.Box(_iron, new Vector3(0f, 0.08f, 0f), new Vector3(0.15f, 0.11f, 0.11f));
            const int cuts = 7;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 At(int i)
                {
                    float a = 1.30f * i / cuts;
                    return new Vector3(side * MathF.Sin(a) * 0.46f, 0.06f + (1f - MathF.Cos(a)) * 0.46f, 0f);
                }
                for (int i = 0; i < cuts; i++) m.Beam(_iron, At(i), At(i + 1), 0.085f - i * 0.004f, 0.07f - i * 0.003f);
                // the fluke: a flat spade at the end of the arm
                Vector3 end = At(cuts), along = (end - At(cuts - 1)).Normalized(), across = new Vector3(-along.Y, along.X, 0f);
                Vector3 tip = end + along * 0.2f, left = end - along * 0.03f + across * 0.1f, right = end - along * 0.03f - across * 0.1f;
                foreach (float z in new[] { -0.018f, 0.018f })
                {
                    var off = new Vector3(0f, 0f, z);
                    m.Quad(_iron, left + off, tip + off, right + off, left + off, new Vector3(0f, 0f, MathF.Sign(z)));
                }
            }
            var root = new Node3D();
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        /// <summary>The stump of a broken mast with its iron bands, and the length that fell beside it.</summary>
        public static Node3D MastStump()
        {
            Materials();
            var root = new Node3D();
            var m = new Sculpt();
            m.Turn(_oak, Vector3.Zero, 16, new Vector2(0.001f, 0f), new Vector2(0.28f, 0f), new Vector2(0.235f, 0.14f), new Vector2(0.215f, 1.24f),
                new Vector2(0.17f, 1.3f), new Vector2(0.001f, 1.28f));
            foreach (float y in new[] { 0.34f, 1.02f })
                m.Turn(_iron, new Vector3(0f, y, 0f), 16, new Vector2(0.225f, -0.03f), new Vector2(0.24f, 0f), new Vector2(0.225f, 0.03f));
            for (int i = 0; i < 7; i++)         // where it snapped
            {
                float a = i * MathF.Tau / 7f + 0.4f, high = 0.12f + 0.3f * ((i * 3) % 7) / 6f;
                var foot = new Vector3(MathF.Cos(a) * 0.13f, 1.24f, MathF.Sin(a) * 0.13f);
                m.Beam(_oak, foot, foot + new Vector3(MathF.Cos(a) * 0.03f, high, MathF.Sin(a) * 0.03f), 0.06f, 0.035f);
            }
            Put(root, m.Build(), Vector3.Zero);
            var spar = new Sculpt();
            spar.Turn(_oak, new Vector3(0f, -0.6f, 0f), 14, new Vector2(0.001f, 0f), new Vector2(0.17f, 0f), new Vector2(0.2f, 1.2f), new Vector2(0.001f, 1.2f));
            spar.Turn(_iron, new Vector3(0f, 0.1f, 0f), 14, new Vector2(0.19f, -0.03f), new Vector2(0.205f, 0f), new Vector2(0.19f, 0.03f));
            Put(root, spar.Build(), new Vector3(1.25f, 0.19f, 0.32f), 12f, 90f);
            return root;
        }

        /// <summary>A ship's wheel hung on a wall, 1.2 m across, standing on y = 0 like the eye it replaces.</summary>
        private static Node3D WallWheel()
        {
            Materials();
            var m = new Sculpt();
            Wheel(m, new Vector3(0f, 0.6f, 0f), 0.44f);
            var root = new Node3D();
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        /// <summary>The box that holds every mesh of a piece, in the piece's own space.</summary>
        public static Aabb Bounds(Node3D piece)
        {
            var box = new Aabb();
            bool any = false;
            Grow(piece, Transform3D.Identity);
            return box;

            void Grow(Node node, Transform3D at)
            {
                if (node is MeshInstance3D { Mesh: not null } mi)
                {
                    Aabb own = at * mi.Mesh.GetAabb();
                    box = any ? box.Merge(own) : own;
                    any = true;
                }
                foreach (Node child in node.GetChildren())
                    Grow(child, child is Node3D n ? at * n.Transform : at);
            }
        }
    }
}
