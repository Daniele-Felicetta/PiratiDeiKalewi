using System;
using Godot;

namespace GodotKit
{
    /// <summary>The moving parts of the small life: a vulture and a bat (a body and two wings that whoever draws them
    /// beats), a lizard and its tail, a scorpion, a beetle, a tumbleweed. All look along +Z; the wings lie along X, from
    /// the shoulder. They take the flat matter of the props' material with its brightness fixed: what moves must not
    /// change shade from where it stands.</summary>
    public enum LifeMeshKind { BirdBody, BirdWingL, BirdWingR, BatBody, BatWingL, BatWingR, LizardBody, LizardTail, Scorpion, Beetle, Tumbleweed, Count }

    public static partial class BiomePropMeshes
    {
        private static readonly ArrayMesh[] LifeMeshes = new ArrayMesh[(int)LifeMeshKind.Count];

        public static ArrayMesh Life(LifeMeshKind kind)
        {
            lock (LockObj) { return LifeMeshes[(int)kind] ??= BuildLife(kind); }
        }

        private static ArrayMesh BuildLife(LifeMeshKind kind) => kind switch
        {
            LifeMeshKind.BirdBody => BirdBody(),
            LifeMeshKind.BirdWingL => BirdWing(-1f),
            LifeMeshKind.BirdWingR => BirdWing(1f),
            LifeMeshKind.BatBody => BatBody(),
            LifeMeshKind.BatWingL => BatWing(-1f),
            LifeMeshKind.BatWingR => BatWing(1f),
            LifeMeshKind.LizardBody => LizardBody(),
            LifeMeshKind.LizardTail => LizardTail(),
            LifeMeshKind.Scorpion => ScorpionMesh(),
            LifeMeshKind.Beetle => BeetleMesh(),
            _ => TumbleweedMesh()
        };

        private static ArrayMesh BirdBody()
        {
            var m = new PropMeshBuilder();
            Color dark = C(0.10f, 0.08f, 0.06f), mid = C(0.22f, 0.17f, 0.12f);
            Blob(m, Vector3.Zero, new Vector3(0.16f, 0.13f, 0.50f), 150, 0.06f, dark, mid, 9, 6, 1f);
            Blob(m, new Vector3(0f, 0.01f, 0.40f), new Vector3(0.14f, 0.12f, 0.12f), 151, 0.05f, C(0.50f, 0.46f, 0.38f), C(0.74f, 0.70f, 0.60f), 8, 5, 1f);   // the pale ruff
            Blob(m, new Vector3(0f, 0.05f, 0.57f), new Vector3(0.075f, 0.075f, 0.11f), 152, 0.05f, C(0.50f, 0.34f, 0.30f), C(0.70f, 0.52f, 0.46f), 8, 5, 1f);    // the bald head
            Tube(m, new[] { new Vector3(0f, 0.045f, 0.66f), new Vector3(0f, 0.02f, 0.78f) }, new[] { 0.035f, 0.006f }, 4, (_, _) => C(0.62f, 0.56f, 0.40f));
            Poly2(m, Vector3.Up, dark, mid, new Vector3(-0.10f, 0f, -0.40f), new Vector3(0.10f, 0f, -0.40f), new Vector3(0.22f, 0f, -0.98f), new Vector3(-0.22f, 0f, -0.98f));
            return m.Done();
        }

        private static ArrayMesh BirdWing(float side)
        {
            var m = new PropMeshBuilder();
            var p = new[]
            {
                new Vector3(0.10f, 0f, 0.30f), new Vector3(0.70f, 0.02f, 0.34f), new Vector3(1.20f, 0.03f, 0.22f), new Vector3(1.48f, 0.03f, 0.04f),
                new Vector3(1.32f, 0.02f, -0.20f), new Vector3(1.05f, 0.01f, -0.40f), new Vector3(0.70f, 0f, -0.44f), new Vector3(0.10f, 0f, -0.38f)
            };
            for (int i = 0; i < p.Length; i++) p[i].X *= side;
            Poly2(m, Vector3.Up, C(0.12f, 0.09f, 0.07f), C(0.34f, 0.28f, 0.22f), p);
            return m.Done();
        }

        private static ArrayMesh BatBody()
        {
            var m = new PropMeshBuilder();
            Color dark = C(0.05f, 0.045f, 0.045f), mid = C(0.12f, 0.10f, 0.10f);
            Blob(m, Vector3.Zero, new Vector3(0.07f, 0.06f, 0.13f), 160, 0.05f, dark, mid, 8, 5, 1f);
            Blob(m, new Vector3(0f, 0.02f, 0.15f), new Vector3(0.05f, 0.045f, 0.055f), 161, 0.05f, dark, mid, 7, 4, 1f);
            Poly2(m, Vector3.Forward, mid, mid, new Vector3(-0.035f, 0.06f, 0.15f), new Vector3(-0.02f, 0.13f, 0.14f), new Vector3(-0.005f, 0.06f, 0.15f));   // the ears
            Poly2(m, Vector3.Forward, mid, mid, new Vector3(0.005f, 0.06f, 0.15f), new Vector3(0.02f, 0.13f, 0.14f), new Vector3(0.035f, 0.06f, 0.15f));
            return m.Done();
        }

        private static ArrayMesh BatWing(float side)
        {
            var m = new PropMeshBuilder();
            var p = new[]
            {
                new Vector3(0.04f, 0f, 0.08f), new Vector3(0.30f, 0.02f, 0.16f), new Vector3(0.56f, 0.04f, 0.30f), new Vector3(0.66f, 0.03f, 0.10f),
                new Vector3(0.50f, 0.02f, -0.03f), new Vector3(0.42f, 0.01f, -0.16f), new Vector3(0.30f, 0f, -0.05f), new Vector3(0.20f, 0f, -0.18f), new Vector3(0.05f, 0f, -0.14f)
            };
            for (int i = 0; i < p.Length; i++) p[i].X *= side;
            Poly2(m, Vector3.Up, C(0.08f, 0.065f, 0.065f), C(0.16f, 0.12f, 0.12f), p);
            return m.Done();
        }

        private static ArrayMesh LizardBody()
        {
            var m = new PropMeshBuilder();
            Color dark = C(0.12f, 0.10f, 0.06f), light = C(0.36f, 0.30f, 0.18f);
            Blob(m, new Vector3(0f, 0.05f, 0f), new Vector3(0.07f, 0.04f, 0.15f), 170, 0.08f, dark, light, 8, 5, 0.4f);
            Blob(m, new Vector3(0f, 0.05f, 0.2f), new Vector3(0.05f, 0.035f, 0.07f), 171, 0.05f, dark, light, 8, 5, 0.4f);
            foreach (float z in new[] { 0.10f, -0.08f })
                foreach (float s in new[] { -1f, 1f })
                    Tube(m, new[] { new Vector3(s * 0.06f, 0.04f, z), new Vector3(s * 0.13f, 0.025f, z + 0.03f), new Vector3(s * 0.16f, 0f, z + 0.08f) },
                        new[] { 0.014f, 0.011f, 0.008f }, 4, (_, _) => C(0.22f, 0.18f, 0.10f));
            return m.Done();
        }

        // from the origin towards -Z: whoever draws the lizard hangs it behind the body and swings it
        private static ArrayMesh LizardTail()
        {
            var m = new PropMeshBuilder();
            Tube(m, new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, -0.004f, -0.12f), new Vector3(0f, -0.01f, -0.26f), new Vector3(0f, -0.014f, -0.42f) },
                new[] { 0.035f, 0.025f, 0.014f, 0.003f }, 5, (i, _) => i % 2 == 0 ? C(0.14f, 0.12f, 0.07f) : C(0.34f, 0.28f, 0.16f), 0f, 0f, true);
            return m.Done();
        }

        private static ArrayMesh ScorpionMesh()
        {
            var m = new PropMeshBuilder();
            Color dark = C(0.10f, 0.06f, 0.03f), light = C(0.28f, 0.17f, 0.07f);
            Color Seg(int i, int j) => dark.Lerp(light, 0.35f + 0.5f * (i % 2));
            Blob(m, new Vector3(0f, 0.035f, 0f), new Vector3(0.07f, 0.03f, 0.11f), 180, 0.08f, dark, light, 8, 5, 0.4f);
            Tube(m, new[] { new Vector3(0f, 0.04f, -0.09f), new Vector3(0f, 0.05f, -0.2f), new Vector3(0f, 0.14f, -0.27f), new Vector3(0f, 0.24f, -0.24f), new Vector3(0f, 0.30f, -0.14f), new Vector3(0f, 0.29f, -0.06f) },
                new[] { 0.024f, 0.021f, 0.019f, 0.017f, 0.014f, 0.004f }, 5, Seg, 0f, 0f, true);
            Blob(m, new Vector3(0f, 0.27f, -0.04f), new Vector3(0.018f, 0.02f, 0.03f), 181, 0.05f, C(0.1f, 0.05f, 0.03f), C(0.2f, 0.1f, 0.05f), 6, 4, 1f);
            foreach (float s in new[] { -1f, 1f })
            {
                Tube(m, new[] { new Vector3(s * 0.05f, 0.03f, 0.09f), new Vector3(s * 0.11f, 0.03f, 0.19f), new Vector3(s * 0.08f, 0.03f, 0.27f) }, new[] { 0.013f, 0.012f, 0.01f }, 4, Seg);
                Blob(m, new Vector3(s * 0.075f, 0.03f, 0.31f), new Vector3(0.035f, 0.016f, 0.05f), 182 + (int)s, 0.06f, dark, light, 6, 4, 1f);
                for (int k = 0; k < 4; k++)
                {
                    float z = 0.04f - k * 0.04f;
                    Tube(m, new[] { new Vector3(s * 0.05f, 0.03f, z), new Vector3(s * 0.12f, 0.05f, z + 0.02f), new Vector3(s * 0.17f, 0f, z + 0.05f) }, new[] { 0.007f, 0.006f, 0.004f }, 3, Seg);
                }
            }
            return m.Done();
        }

        private static ArrayMesh BeetleMesh()
        {
            var m = new PropMeshBuilder();
            Color dark = C(0.03f, 0.04f, 0.035f), light = C(0.14f, 0.19f, 0.15f);
            Blob(m, new Vector3(0f, 0.03f, -0.01f), new Vector3(0.05f, 0.035f, 0.065f), 190, 0.04f, dark, light, 8, 5, 0.4f);
            Blob(m, new Vector3(0f, 0.025f, 0.065f), new Vector3(0.03f, 0.022f, 0.025f), 191, 0.04f, dark, light, 6, 4, 0.4f);
            foreach (float s in new[] { -1f, 1f })
                for (int k = 0; k < 3; k++)
                {
                    float z = 0.03f - k * 0.035f;
                    Tube(m, new[] { new Vector3(s * 0.04f, 0.02f, z), new Vector3(s * 0.08f, 0.03f, z + 0.01f), new Vector3(s * 0.1f, 0f, z + 0.03f) }, new[] { 0.005f, 0.004f, 0.003f }, 3, (_, _) => dark);
                }
            return m.Done();
        }

        // a ball of dry stems round a dark core, with many small tufts of straw and tips that stick out: pale, so that it
        // stands out on the sand by tone, and ragged against the sky
        private static ArrayMesh TumbleweedMesh()
        {
            var m = new PropMeshBuilder();
            var rng = new Random(200);
            float R() => (float)rng.NextDouble();
            Vector3 Any() => new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f).Normalized();
            Color Stem(int i, int j) => C(0.42f, 0.35f, 0.22f).Lerp(C(0.80f, 0.72f, 0.54f), ((i * 7 + j * 3) % 5) / 4f);
            Blob(m, Vector3.Zero, new Vector3(0.20f, 0.20f, 0.20f), 210, 0.15f, C(0.27f, 0.21f, 0.13f), C(0.40f, 0.32f, 0.20f), 9, 6, 1f);
            for (int k = 0; k < 32; k++)
            {
                Vector3 d = Any();
                float rr = 0.05f + R() * 0.045f, t = R();
                Blob(m, d * (0.22f + R() * 0.12f), new Vector3(rr * (1f + R() * 0.5f), rr, rr * (1f + R() * 0.5f)), 220 + k, 0.5f,
                    C(0.50f, 0.42f, 0.27f).Lerp(C(0.64f, 0.56f, 0.38f), t), C(0.78f, 0.69f, 0.50f).Lerp(C(0.88f, 0.80f, 0.60f), t), 6, 4, 1f);
            }
            for (int k = 0; k < 40; k++)
            {
                Vector3 axis = Any();
                Vector3 u = axis.Cross(Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized(), v = axis.Cross(u);
                float r = 0.28f + R() * 0.14f, a0 = R() * Mathf.Tau, sweep = Mathf.Pi * (0.8f + R());
                const int n = 8;
                var path = new Vector3[n + 1];
                var rad = new float[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float a = a0 + sweep * i / n;
                    path[i] = (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r * (0.9f + 0.2f * R()) + axis * ((R() - 0.5f) * 0.05f);
                    rad[i] = 0.017f + 0.010f * Mathf.Sin(Mathf.Pi * i / n);
                }
                Tube(m, path, rad, 3, Stem);
            }
            for (int k = 0; k < 70; k++)
            {
                Vector3 d = Any(), bend = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * 0.12f;
                Tube(m, new[] { d * 0.25f, d * (0.35f + R() * 0.06f) + bend, d * (0.42f + R() * 0.06f) + bend * 1.5f }, new[] { 0.014f, 0.008f, 0.003f }, 3, Stem);
            }
            return m.Done();
        }
    }
}
