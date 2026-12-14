using System;
using Godot;
using PryingEyes.Deserto;
using Mesh3 = DesertPrototype.Facades.Vector3;
using Sculpt = DesertPrototype.DesertCreatureModels.MeshSculpt;

namespace DesertPrototype
{
    /// <summary>
    /// What makes the floating island of Pirati dei Kalewi a ship that lives: three masts with their sails bellied the
    /// way the island goes (south, where the men pull), a bowsprit with its jib over the bow, and what grows on it.
    /// Everything is a child of the island, in its frame. The three islands a captain can choose (PirateIslands) differ in
    /// their trees, undergrowth and sails; the solid places are the same, so players with different islands agree.
    /// </summary>
    public static class DesertPirateIsland
    {
        private const float Deck = DesertIsland.FloorY + DesertIsland.DeckY;
        private const string Root = "PirateRigging";

        // x, z, height of the mast, width of its sail
        private static readonly (float x, float z, float high, float sail)[] Masts =
        {
            (-17f, 34f, 30f, 18f), (-15f, -10f, 22f, 12f), (38f, 82f, 24f, 13f)
        };

        private static readonly (float x, float z)[] Trees =
        {
            (-27f, 6f), (-28.5f, 20f), (-24f, 50f), (-29f, 62f), (-22f, 76f), (-11f, 87f), (1f, 93f), (15f, 97f), (29f, 99f),
            (50f, 94f), (57f, 80f), (61f, 62f), (53f, 51f), (-6f, 71f), (9f, 79f), (-24f, -15f), (35f, -23f), (46f, -17f), (-3f, -24f),
            // a second tree by some, so that they stand in groves
            (-25.5f, 9f), (-26.5f, 53f), (-9f, 90f), (13f, 94f), (55f, 76f), (-3.5f, 68.5f), (-27f, -12f)
        };

        /// <summary>Is a mast or a tree standing there? What lies on the deck keeps off them, whichever island it is.</summary>
        public static bool Taken(float x, float z)
        {
            foreach (var (mx, mz, _, _) in Masts) if ((x - mx) * (x - mx) + (z - mz) * (z - mz) < 1.4f * 1.4f) return true;
            foreach (var (tx, tz) in Trees) if ((x - tx) * (x - tx) + (z - tz) * (z - tz) < 0.9f * 0.9f) return true;
            return false;
        }

        /// <summary>Rigs the island as the captain's choice says; nothing to do if it is already so.</summary>
        public static void Rig(Node3D island, int seed, int kind)
        {
            var old = island.GetNodeOrNull<Node3D>(Root);
            if (old != null)
            {
                if ((int)old.GetMeta("kind") == kind) return;
                island.RemoveChild(old);
                old.QueueFree();
            }
            var root = new Node3D { Name = Root };
            root.SetMeta("kind", kind);
            island.AddChild(root);
            var solid = new StaticBody3D { Name = "PirateRiggingSolid" };
            root.AddChild(solid);

            Facades.FacadeKit.SailKind = kind;
            Rigging(root, solid);
            var rng = new Random(seed ^ 0x6b616c);
            Grow(root, solid, rng, kind);
            Undergrowth(root, rng, kind);
        }

        private static Mesh3 At(float x, float y, float z) => new(x, y, z);

        private static void Rigging(Node3D root, StaticBody3D solid)
        {
            var st = Facades.FacadeKit.Cathedral();
            var mb = new Facades.MeshBuilder();
            var wind = new Mesh3(0f, 0f, -1f);
            foreach (var (x, z, high, sail) in Masts)
            {
                Facades.FloorBuilder.ShipMast(mb, st, At(x, Deck, z), high, sail, wind);
                // stays down to the deck on either side
                foreach (float side in new[] { -1f, 1f })
                    foreach (float back in new[] { 1.5f, 3.5f })
                        mb.Beam(st.metal, At(x, Deck + high * 0.9f, z), At(x + side * high * 0.17f, Deck + 0.05f, z + back), 0.05f, 0.05f, At(0f, 0f, 1f));
                solid.AddChild(new CollisionShape3D
                {
                    Shape = new CylinderShape3D { Radius = 0.3f, Height = high },
                    Position = new Vector3(x, Deck + high * 0.5f, z)
                });
            }
            // the bowsprit out over the south edge, and the jib from its end to the fore mast
            var heel = At(-8f, Deck + 0.6f, -28f);
            var tip = At(-8f, Deck + 6.5f, -47f);
            var head = At(Masts[1].x, Deck + Masts[1].high * 0.86f, Masts[1].z);
            mb.Beam(st.stones[3], heel, tip, 0.42f, 0.42f, At(0f, 1f, 0f));
            mb.Box(st.stones[3], At(-8f, Deck + 0.4f, -28f), At(1.1f, 0.9f, 1.4f));
            solid.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.1f, 0.9f, 1.4f) }, Position = new Vector3(-8f, Deck + 0.45f, -28f) });
            mb.Beam(st.metal, tip, head, 0.05f, 0.05f, At(1f, 0f, 0f));
            Jib(mb, st, tip + (heel - tip) * 0.12f, head + (tip - head) * 0.1f, At(-8.4f, Deck + 3.4f, -24f));
            mb.Flush(root, "PirateMasts");
        }

        /// <summary>A triangular sail between three points, bellying to the west.</summary>
        private static void Jib(Facades.MeshBuilder mb, Facades.FacadeStyle st, Mesh3 tack, Mesh3 head, Mesh3 clew)
        {
            const int n = 10;
            var cloth = Facades.FacadeKit.SailCloth();
            Mesh3 P(int i, int j)
            {
                float a = i / (float)n, b = j / (float)n, c = 1f - a - b;
                var p = tack * c + head * a + clew * b;
                return p + new Mesh3(-1f, 0f, 0f) * (27f * Math.Max(0f, a * b * c) * 1.1f);
            }
            // the plain canvas of a corner of the picture: the jib carries no skull
            Facades.Vector2 U(int i, int j) => new(0.03f + 0.17f * i / n, 0.72f + 0.25f * j / n);
            void Triangle(int i0, int j0, int i1, int j1, int i2, int j2)
            {
                var west = new Mesh3(-1f, 0f, 0f);
                mb.Quad(cloth, P(i0, j0), P(i1, j1), P(i2, j2), P(i2, j2), U(i0, j0), U(i1, j1), U(i2, j2), U(i2, j2), west);
                var off = new Mesh3(0.012f, 0f, 0f);
                mb.Quad(cloth, P(i0, j0) + off, P(i1, j1) + off, P(i2, j2) + off, P(i2, j2) + off, U(i0, j0), U(i1, j1), U(i2, j2), U(i2, j2), -west);
            }
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n - i; j++)
                {
                    Triangle(i, j, i + 1, j, i, j + 1);
                    if (i + j < n - 1) Triangle(i + 1, j, i + 1, j + 1, i, j + 1);
                }
            mb.Beam(st.metal, clew, new Mesh3(-8f, Deck + 0.7f, -26f), 0.04f, 0.04f, new Mesh3(1f, 0f, 0f));
        }

        // ------------------------------------------------------------------ what grows

        private static StandardMaterial3D Matte(Color colour, bool both = false) =>
            new() { AlbedoColor = colour, Roughness = 0.9f, CullMode = both ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back };

        private static StandardMaterial3D Glowing(Color colour, Color light, float energy) => new()
        {
            AlbedoColor = colour, Roughness = 0.55f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            EmissionEnabled = true, Emission = light, EmissionEnergyMultiplier = energy
        };

        /// <summary>A round tapered limb from one point to another, smooth.</summary>
        private static void Limb(Sculpt m, Material mat, Vector3 from, Vector3 to, float r0, float r1, int sides = 9)
        {
            Vector3 axis = (to - from).Normalized();
            Vector3 side = axis.Cross(MathF.Abs(axis.Y) < 0.95f ? Vector3.Up : Vector3.Right).Normalized();
            Vector3 front = axis.Cross(side);
            Vector3 Out(int k) => side * MathF.Cos(k * MathF.Tau / sides) + front * MathF.Sin(k * MathF.Tau / sides);
            for (int k = 0; k < sides; k++)
            {
                Vector3 a = Out(k), b = Out(k + 1);
                m.Quad(mat, from + a * r0, from + b * r0, to + b * r1, to + a * r1, a, b, b, a);
            }
        }

        private static void Knob(Sculpt m, Material mat, Vector3 at, float r) =>
            m.Turn(mat, at, 9, new Vector2(0.001f, -r), new Vector2(r * 0.75f, -r * 0.65f), new Vector2(r, 0f), new Vector2(r * 0.75f, r * 0.65f), new Vector2(0.001f, r));

        /// <summary>How tall a palm's trunk stands before its crown (it leans along +x, as the square of the height).</summary>
        internal const float PalmTall = 6.2f;

        /// <summary>The tallest stem of a growth of mushrooms: how tall, how far it leans along +x (as the square of the
        /// height), and the scale of its cap (its rim is 1.76 of it out, its crown 0.82 of it up).</summary>
        internal static (float tall, float lean, float k) MushroomStem(int variant)
        {
            float tall = 4.8f + 0.5f * variant;
            return (tall, 0.3f + 0.25f * variant, tall / 4.8f);
        }

        internal static ArrayMesh Palm(float lean)
        {
            var bark = Matte(new Color(0.34f, 0.23f, 0.13f));
            var ridge = Matte(new Color(0.46f, 0.33f, 0.19f));
            var leaf = Matte(new Color(0.16f, 0.39f, 0.12f), true);
            var young = Matte(new Color(0.34f, 0.55f, 0.16f), true);
            var nut = Matte(new Color(0.24f, 0.15f, 0.07f));
            var m = new Sculpt();

            const int rings = 12;
            const float tall = PalmTall;
            Vector3 Spine(float t) => new(lean * t * t, tall * t, 0f);
            for (int i = 0; i < rings; i++)
            {
                float t0 = i / (float)rings, t1 = (i + 1f) / rings, r = 0.27f - 0.13f * t0;
                Limb(m, i % 2 == 0 ? bark : ridge, Spine(t0), Spine(t1), r, r * 0.84f);
                // the ledge each ring of the trunk leaves
                Limb(m, bark, Spine(t1), Spine(t1) + new Vector3(0f, 0.025f, 0f), r * 0.84f, r * 0.99f);
            }
            Vector3 crown = Spine(1f);
            for (int f = 0; f < 11; f++)
            {
                float a = f * MathF.Tau / 11f + (f % 2) * 0.21f;
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                var across = new Vector3(-dir.Z, 0f, dir.X);
                float length = 2.7f + 0.5f * (f % 3), lift = f % 2 == 0 ? 1.25f : 0.75f;
                Vector3 Frond(float t) => crown + dir * (length * t) + Vector3.Up * (lift * length * 0.55f * t - length * 0.62f * t * t);
                const int parts = 14;
                for (int i = 0; i < parts; i++)
                {
                    float t0 = i / (float)parts, t1 = (i + 1f) / parts;
                    m.Beam(young, Frond(t0), Frond(t1), 0.035f, 0.035f);
                    float wide = 0.72f * MathF.Sin(MathF.PI * (0.08f + 0.9f * t0));
                    var droop = Vector3.Down * (wide * 0.42f) + dir * (wide * 0.35f);
                    foreach (float s in new[] { -1f, 1f })
                        m.Quad(f % 3 == 0 ? young : leaf, Frond(t0), Frond(t1), Frond(t1) + across * (s * wide) + droop, Frond(t0) + across * (s * wide * 0.8f) + droop * 1.25f, Vector3.Up);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                float a = i * MathF.Tau / 4f + 0.7f;
                Knob(m, nut, crown + new Vector3(MathF.Cos(a) * 0.19f, -0.3f, MathF.Sin(a) * 0.19f), 0.14f);
            }
            return m.Build();
        }

        internal static ArrayMesh Coral(int variant)
        {
            var red = Matte(new Color(0.55f, 0.09f, 0.08f));
            var orange = Matte(new Color(0.84f, 0.27f, 0.11f));
            var tip = Glowing(new Color(0.98f, 0.62f, 0.52f), new Color(0.95f, 0.35f, 0.22f), 0.5f);
            var m = new Sculpt();
            var rng = new Random(71 + variant * 13);
            float Roll() => (float)rng.NextDouble() - 0.5f;

            void Branch(Vector3 from, Vector3 dir, float length, float r, int depth)
            {
                // each branch bends once on its way
                Vector3 bend = from + dir * (length * 0.55f) + new Vector3(Roll(), 0f, Roll()) * (length * 0.22f);
                Vector3 to = from + dir * length;
                var mat = depth >= 2 ? red : orange;
                Limb(m, mat, from, bend, r, r * 0.85f);
                Limb(m, mat, bend, to, r * 0.85f, r * 0.7f);
                Knob(m, mat, bend, r * 0.86f);
                if (depth == 0)
                {
                    Knob(m, tip, to, r * 1.35f);
                    return;
                }
                Knob(m, mat, to, r * 0.74f);
                int children = depth >= 3 ? 3 : 2;
                float turn = (float)rng.NextDouble() * MathF.Tau;
                for (int i = 0; i < children; i++)
                {
                    float a = turn + i * MathF.Tau / children;
                    var next = (dir * 0.75f + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * (0.7f + Roll() * 0.4f) + Vector3.Up * 0.45f).Normalized();
                    Branch(to, next, length * (0.76f + Roll() * 0.14f), r * 0.68f, depth - 1);
                }
            }
            Branch(Vector3.Zero, new Vector3(Roll() * 0.2f, 1f, Roll() * 0.2f).Normalized(), 1.9f, 0.27f, 3);
            return m.Build();
        }

        internal static ArrayMesh Mushroom(int variant)
        {
            var stem = Matte(new Color(0.72f, 0.66f, 0.56f));
            var cap = Matte(variant == 1 ? new Color(0.10f, 0.28f, 0.34f) : variant == 2 ? new Color(0.36f, 0.09f, 0.22f) : new Color(0.24f, 0.12f, 0.38f), true);
            var gills = Glowing(new Color(0.55f, 0.72f, 1f), new Color(0.35f, 0.45f, 1f), 1.3f);
            var spot = Glowing(new Color(0.80f, 0.92f, 1f), new Color(0.45f, 0.70f, 1f), 0.8f);
            var m = new Sculpt();

            void One(Vector3 foot, float tall, float lean, int spots)
            {
                float k = tall / 4.8f;
                Vector3 Spine(float t) => foot + new Vector3(lean * t * t, tall * t, 0f);
                float R(float t) => k * (0.20f + 0.16f * MathF.Pow(1f - t, 3f));
                const int parts = 8;
                for (int i = 0; i < parts; i++)
                {
                    float t0 = i / (float)parts, t1 = (i + 1f) / parts;
                    Limb(m, stem, Spine(t0), Spine(t1), R(t0), R(t1), 12);
                }
                Vector3 top = Spine(1f);
                m.Turn(cap, top, 26, new Vector2(1.72f * k, -0.36f * k), new Vector2(1.76f * k, -0.24f * k), new Vector2(1.52f * k, 0.12f * k),
                    new Vector2(1.10f * k, 0.50f * k), new Vector2(0.58f * k, 0.74f * k), new Vector2(0.001f, 0.82f * k));
                m.Turn(gills, top, 26, new Vector2(0.20f * k, -0.04f * k), new Vector2(0.9f * k, -0.14f * k), new Vector2(1.72f * k, -0.36f * k));
                for (int i = 0; i < spots; i++)
                {
                    float a = i * 2.4f, d = 0.35f + 0.9f * (i / (float)spots);
                    float y = 0.80f - 0.30f * d * d;
                    Knob(m, spot, top + new Vector3(MathF.Cos(a) * d, y, MathF.Sin(a) * d) * k, 0.085f * k);
                }
            }
            var (stemTall, stemLean, _) = MushroomStem(variant);
            One(Vector3.Zero, stemTall, stemLean, 14);
            One(new Vector3(0.55f, 0f, 0.35f), 1.25f, 0.35f, 5);
            One(new Vector3(-0.42f, 0f, 0.48f), 0.7f, -0.15f, 0);
            return m.Build();
        }

        private static void Grow(Node3D root, StaticBody3D solid, Random rng, int kind)
        {
            ArrayMesh[] kinds = kind switch
            {
                1 => new[] { Coral(0), Coral(1), Coral(2) },
                2 => new[] { Mushroom(0), Mushroom(1), Mushroom(2) },
                _ => new[] { Palm(0.6f), Palm(1.5f), Palm(1.0f) }
            };
            for (int i = 0; i < Trees.Length; i++)
            {
                var (x, z) = Trees[i];
                float size = 0.85f + (float)rng.NextDouble() * 0.45f, yaw = (float)rng.NextDouble() * MathF.Tau;
                var basis = new Basis(Vector3.Up, yaw).Scaled(Vector3.One * size);
                root.AddChild(new MeshInstance3D { Name = "Tree", Mesh = kinds[i % kinds.Length], Transform = new Transform3D(basis, new Vector3(x, Deck - 0.05f, z)) });
                solid.AddChild(new CollisionShape3D
                {
                    Shape = new CylinderShape3D { Radius = 0.26f * size, Height = 3.2f },
                    Position = new Vector3(x, Deck + 1.6f, z)
                });
            }
        }

        /// <summary>Is the ground at (x, z) bare and clear of the building, the yard and the ways in and out?</summary>
        private static bool Fertile(float x, float z)
        {
            if (DesertIsland.RoundedBox(x, z) > -2.5f) return false;
            if (x > -2f && x < 49f && z > -2f && z < 68f) return false;          // the building and its courtyard
            if (x > 48f && x < 70f && z > 2f && z < 40f) return false;           // the hangar
            if (x > 66f) return false;                                           // the runway, the lift and the slide
            return !(x > 6f && x < 30f && z < 0f);                               // the way down to the jetty
        }

        /// <summary>Grass lets the sun through: without that the blades are black from the side away from it.</summary>
        private static StandardMaterial3D Blade(Color colour)
        {
            var m = Matte(colour, true);
            m.BacklightEnabled = true;
            m.Backlight = colour * 0.8f;
            return m;
        }

        internal static ArrayMesh Tuft(int kind)
        {
            var (young, old) = kind switch
            {
                1 => (new Color(0.62f, 0.31f, 0.23f), new Color(0.74f, 0.55f, 0.33f)),
                2 => (new Color(0.22f, 0.42f, 0.41f), new Color(0.37f, 0.42f, 0.60f)),
                _ => (new Color(0.31f, 0.47f, 0.18f), new Color(0.56f, 0.53f, 0.27f))
            };
            var blade = Blade(young);
            var dry = Blade(old);
            var m = new Sculpt();
            for (int i = 0; i < 11; i++)
            {
                float a = i * 2.4f, lean = 0.12f + 0.05f * (i % 3), high = 0.24f + 0.06f * (i % 4);
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                var across = new Vector3(-dir.Z, 0f, dir.X) * 0.03f;
                var foot = dir * (0.03f + 0.012f * (i % 5));
                var knee = foot + dir * (lean * 0.45f) + Vector3.Up * high * 0.7f;
                var end = foot + dir * (lean * 1.3f) + Vector3.Up * high;
                var mat = i % 4 == 0 ? dry : blade;
                m.Quad(mat, foot - across, foot + across, knee + across * 0.7f, knee - across * 0.7f, dir);
                m.Quad(mat, knee - across * 0.7f, knee + across * 0.7f, end, end, dir);
            }
            return m.Build();
        }

        /// <summary>The small thing that gives light: a flower, or on the island of mushrooms a few little caps.</summary>
        internal static ArrayMesh Flower(int kind)
        {
            var stem = Matte(new Color(0.2f, 0.34f, 0.16f), true);
            var petal = kind switch
            {
                1 => Glowing(new Color(1f, 0.74f, 0.42f), new Color(1f, 0.45f, 0.15f), 1.3f),
                2 => Glowing(new Color(0.72f, 0.62f, 1f), new Color(0.45f, 0.30f, 1f), 1.5f),
                _ => Glowing(new Color(0.55f, 0.95f, 0.9f), new Color(0.2f, 0.85f, 0.8f), 1.4f)
            };
            var m = new Sculpt();
            if (kind == 2)
            {
                foreach (var (at, high) in new[] { (Vector3.Zero, 0.22f), (new Vector3(0.09f, 0f, 0.04f), 0.14f), (new Vector3(-0.05f, 0f, 0.08f), 0.10f) })
                {
                    Limb(m, stem, at, at + new Vector3(0f, high, 0f), 0.014f, 0.01f, 6);
                    m.Turn(petal, at + new Vector3(0f, high, 0f), 10, new Vector2(high * 0.34f, -0.01f), new Vector2(high * 0.27f, high * 0.16f), new Vector2(0.001f, high * 0.24f));
                }
                return m.Build();
            }
            m.Beam(stem, Vector3.Zero, new Vector3(0.02f, 0.3f, 0f), 0.012f, 0.012f);
            var top = new Vector3(0.02f, 0.3f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float a = i * MathF.Tau / 6f;
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                var across = new Vector3(-dir.Z, 0f, dir.X) * 0.028f;
                var tip = top + dir * 0.085f + Vector3.Up * 0.04f;
                m.Quad(petal, top, top + dir * 0.045f + across + Vector3.Up * 0.012f, tip, top + dir * 0.045f - across + Vector3.Up * 0.012f, Vector3.Up);
            }
            return m.Build();
        }

        private static void Undergrowth(Node3D root, Random rng, int kind)
        {
            var tufts = new System.Collections.Generic.List<Transform3D>(1100);
            for (int tries = 0; tufts.Count < 1100 && tries < 7000; tries++)
            {
                float x = Mathf.Lerp(DesertIsland.PlateauX0, DesertIsland.PlateauX1, (float)rng.NextDouble());
                float z = Mathf.Lerp(DesertIsland.PlateauZ0, DesertIsland.PlateauZ1, (float)rng.NextDouble());
                if (Fertile(x, z)) tufts.Add(Placed(rng, x, z, 0.7f, 0.8f));
            }
            Instances(root, "Grass", Tuft(kind), tufts);

            // the lights in little clumps, mostly round the trees
            var lights = new System.Collections.Generic.List<Transform3D>();
            foreach (var (px, pz) in Trees)
                for (int i = 0; i < 6; i++)
                {
                    float a = (float)rng.NextDouble() * MathF.Tau, d = 0.9f + (float)rng.NextDouble() * 1.8f;
                    float x = px + MathF.Cos(a) * d, z = pz + MathF.Sin(a) * d;
                    if (Fertile(x, z)) lights.Add(Placed(rng, x, z, 0.8f, 0.6f));
                }
            Instances(root, "Lights", Flower(kind), lights);
        }

        private static Transform3D Placed(Random rng, float x, float z, float least, float more)
        {
            var basis = new Basis(Vector3.Up, (float)rng.NextDouble() * MathF.Tau).Scaled(Vector3.One * (least + (float)rng.NextDouble() * more));
            return new Transform3D(basis, new Vector3(x, Deck, z));
        }

        private static void Instances(Node3D root, string name, Mesh mesh, System.Collections.Generic.List<Transform3D> places)
        {
            var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = places.Count };
            for (int i = 0; i < places.Count; i++) many.SetInstanceTransform(i, places[i]);
            root.AddChild(new MultiMeshInstance3D { Name = name, Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }
}
