using System;
using Godot;
using GodotKit;
using Sculpt = DesertPrototype.DesertCreatureModels.MeshSculpt;

namespace DesertPrototype
{
    /// <summary>The island-ship's own pieces where the cathedral had its liturgical ones: the captain's table for the altar,
    /// a painting of a galleon for the altarpiece, candles in bottles, a butt of rum for the font, the ship's chest for the
    /// confessional, a wheel hung with lanterns for the chandelier, the crew's accordion for the organ, the helm for the
    /// pulpit and the strong room's chest for the sarcophagus. Each keeps within the box of the piece it replaces.</summary>
    public static partial class DesertPirateProps
    {
        private static StandardMaterial3D _gold, _red, _black, _wax, _pewter, _white;
        private static Texture2D _painting, _chart;

        private static StandardMaterial3D Plain(Color colour, float roughness, float metallic = 0f) =>
            new() { AlbedoColor = colour, Roughness = roughness, Metallic = metallic };

        private static void MoreMaterials()
        {
            Materials();
            if (_gold != null) return;
            _gold = Plain(new Color(1f, 0.74f, 0.24f), 0.28f, 0.95f);
            _gold.EmissionEnabled = true;
            _gold.Emission = new Color(0.5f, 0.32f, 0.06f);
            _gold.EmissionEnergyMultiplier = 0.35f;
            _red = Plain(new Color(0.42f, 0.07f, 0.05f), 0.75f);
            _black = Plain(new Color(0.05f, 0.045f, 0.04f), 0.8f);
            _wax = Plain(new Color(0.9f, 0.83f, 0.62f), 0.6f);
            _pewter = Plain(new Color(0.52f, 0.53f, 0.55f), 0.42f, 0.85f);
            _white = Plain(new Color(0.9f, 0.87f, 0.78f), 0.5f);
        }

        private static StandardMaterial3D Picture(ref Texture2D have, string name, float glow)
        {
            have ??= AssetLoader.LoadPngBytesOrNull($"res://PirateArt/Quadri/{name}.bytes");
            var m = new StandardMaterial3D { AlbedoTexture = have, Roughness = 0.8f };
            if (have == null) { m.AlbedoColor = new Color(0.6f, 0.45f, 0.28f); return m; }
            // a little light of its own: the hall is dim and the picture has to be read
            m.EmissionEnabled = true;
            m.EmissionTexture = have;
            m.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply;
            m.Emission = Colors.White;
            m.EmissionEnergyMultiplier = glow;
            return m;
        }

        /// <summary>A keg of powder small enough for a market counter.</summary>
        public static Node3D Keg()
        {
            Materials();
            var root = new Node3D();
            Put(root, Barrel(0.09f, 0.18f), Vector3.Zero);
            return root;
        }

        /// <summary>A ship's lantern: brass foot and cap, four posts, warm glass and its flame; 0.37 m tall at scale 1.</summary>
        private static void Lantern(Sculpt m, Vector3 foot, float scale)
        {
            Vector2 P(float r, float y) => new(r * scale, y * scale);
            m.Turn(_brass, foot, 14, P(0.001f, 0f), P(0.105f, 0f), P(0.115f, 0.03f), P(0.085f, 0.05f));
            m.Turn(_glass, foot, 14, P(0.078f, 0.05f), P(0.09f, 0.16f), P(0.078f, 0.27f));
            m.Turn(_flame, foot, 8, P(0.004f, 0.07f), P(0.026f, 0.11f), P(0.001f, 0.20f));
            m.Turn(_brass, foot, 14, P(0.085f, 0.27f), P(0.12f, 0.29f), P(0.04f, 0.35f), P(0.001f, 0.37f));
            for (int i = 0; i < 4; i++)
            {
                float a = i * MathF.Tau / 4f + 0.5f;
                var post = new Vector3(MathF.Sin(a) * 0.098f, 0f, MathF.Cos(a) * 0.098f) * scale;
                m.Beam(_brass, foot + post + new Vector3(0f, 0.04f * scale, 0f), foot + post + new Vector3(0f, 0.28f * scale, 0f), 0.014f * scale, 0.014f * scale);
            }
        }

        /// <summary>A candle stuck in an empty bottle, the wax run down its neck.</summary>
        private static void BottleCandle(Sculpt m, Vector3 foot, StandardMaterial3D glass)
        {
            m.Turn(glass, foot, 12, new Vector2(0.001f, 0f), new Vector2(0.052f, 0f), new Vector2(0.056f, 0.12f), new Vector2(0.02f, 0.175f), new Vector2(0.018f, 0.23f));
            m.Turn(_wax, foot, 10, new Vector2(0.019f, 0.225f), new Vector2(0.027f, 0.232f), new Vector2(0.016f, 0.25f), new Vector2(0.014f, 0.34f), new Vector2(0.001f, 0.342f));
            m.Turn(_flame, foot, 8, new Vector2(0.001f, 0.348f), new Vector2(0.012f, 0.368f), new Vector2(0.001f, 0.408f));
        }

        private static void Mug(Sculpt m, Vector3 foot)
        {
            m.Turn(_pewter, foot, 14, new Vector2(0.001f, 0f), new Vector2(0.052f, 0f), new Vector2(0.046f, 0.11f), new Vector2(0.052f, 0.118f),
                new Vector2(0.040f, 0.118f), new Vector2(0.038f, 0.03f), new Vector2(0.001f, 0.028f));
            m.Ring(_pewter, foot + new Vector3(0.062f, 0.062f, 0f), 0.028f, 0.008f);
        }

        /// <summary>A ship's wheel in the XY plane about 'c': rim, eight spokes with their handles, the hub.</summary>
        private static void Wheel(Sculpt m, Vector3 c, float r)
        {
            const int around = 24;
            Vector3 At(float a, float d, float z) => c + new Vector3(MathF.Cos(a) * d, MathF.Sin(a) * d, z);
            for (int i = 0; i < around; i++)
            {
                float a = i * MathF.Tau / around, b = (i + 1) * MathF.Tau / around;
                m.Beam(_walnut, At(a, r, 0f), At(b, r, 0f), r * 0.13f, r * 0.13f);
                m.Beam(_brass, At(a, r * 0.72f, 0f), At(b, r * 0.72f, 0f), r * 0.045f, r * 0.045f);
            }
            for (int k = 0; k < 8; k++)
            {
                float a = (k + 0.5f) * MathF.Tau / 8f;
                m.Beam(_walnut, At(a, r * 0.12f, 0f), At(a, r, 0f), r * 0.07f, r * 0.07f);
                m.Beam(_oak, At(a, r, 0f), At(a, r * 1.2f, 0f), r * 0.065f, r * 0.065f);
                m.Beam(_oak, At(a, r * 1.2f, 0f), At(a, r * 1.34f, 0f), r * 0.095f, r * 0.095f);
            }
            for (int i = 0; i < 12; i++)
            {
                float a = i * MathF.Tau / 12f, b = (i + 1) * MathF.Tau / 12f;
                m.Beam(_brass, At(a, r * 0.14f, 0f), At(b, r * 0.14f, 0f), r * 0.07f, r * 0.12f);
            }
            m.Box(_brass, c, new Vector3(r * 0.16f, r * 0.16f, r * 0.16f));
        }

        /// <summary>The captain's table where the altar stood: chart, compass, spyglass, bottles, a lantern.</summary>
        private static Node3D CaptainsTable()
        {
            MoreMaterials();
            var root = new Node3D();
            var m = new Sculpt();
            m.Box(_walnut, new Vector3(0f, 0.88f, 0f), new Vector3(2.4f, 0.08f, 0.96f));
            m.Box(_brass, new Vector3(0f, 0.834f, 0f), new Vector3(2.42f, 0.016f, 0.98f));
            m.Box(_red, new Vector3(0f, 0.72f, -0.462f), new Vector3(2.2f, 0.2f, 0.016f));
            foreach (float x in new[] { -1.05f, 1.05f })
                foreach (float z in new[] { -0.36f, 0.36f })
                    m.Turn(_walnut, new Vector3(x, 0f, z), 12, new Vector2(0.001f, 0f), new Vector2(0.075f, 0f), new Vector2(0.05f, 0.07f),
                        new Vector2(0.095f, 0.24f), new Vector2(0.045f, 0.52f), new Vector2(0.07f, 0.74f), new Vector2(0.07f, 0.83f));
            m.Beam(_walnut, new Vector3(-1.05f, 0.17f, 0f), new Vector3(1.05f, 0.17f, 0f), 0.08f, 0.08f);
            // the chart, held down by a brass weight at two corners
            var paper = Picture(ref _chart, "carta", 0.25f);
            m.Quad(paper, new Vector3(-0.56f, 0.9215f, 0.36f), new Vector3(0.56f, 0.9215f, 0.36f), new Vector3(0.56f, 0.9215f, -0.34f), new Vector3(-0.56f, 0.9215f, -0.34f),
                Vector3.Up, Vector3.Up, Vector3.Up, Vector3.Up, new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f));
            foreach (var at in new[] { new Vector3(-0.50f, 0.921f, -0.29f), new Vector3(0.50f, 0.921f, 0.30f) })
                m.Turn(_brass, at, 12, new Vector2(0.001f, 0f), new Vector2(0.035f, 0f), new Vector2(0.02f, 0.03f), new Vector2(0.026f, 0.045f), new Vector2(0.001f, 0.05f));
            // compass
            var compass = new Vector3(0.74f, 0.92f, -0.16f);
            m.Turn(_brass, compass, 18, new Vector2(0.001f, 0f), new Vector2(0.11f, 0f), new Vector2(0.115f, 0.035f), new Vector2(0.095f, 0.035f), new Vector2(0.09f, 0.012f), new Vector2(0.001f, 0.012f));
            m.Turn(_white, compass, 18, new Vector2(0.001f, 0.014f), new Vector2(0.09f, 0.014f));
            m.Beam(_red, compass + new Vector3(0f, 0.024f, 0f), compass + new Vector3(0.05f, 0.024f, -0.06f), 0.016f, 0.006f);
            m.Beam(_black, compass + new Vector3(0f, 0.024f, 0f), compass + new Vector3(-0.05f, 0.024f, 0.06f), 0.016f, 0.006f);
            // spyglass lying along the table
            for (int i = 0; i < 3; i++)
            {
                float x0 = -1.06f + i * 0.17f, wide = 0.055f - i * 0.01f;
                m.Beam(i == 1 ? _walnut : _brass, new Vector3(x0, 0.95f, 0.2f), new Vector3(x0 + 0.17f, 0.95f, 0.2f), wide, wide);
                m.Beam(_brass, new Vector3(x0 + 0.155f, 0.95f, 0.2f), new Vector3(x0 + 0.18f, 0.95f, 0.2f), wide + 0.012f, wide + 0.012f);
            }
            var green = Plain(new Color(0.07f, 0.2f, 0.09f), 0.12f, 0.2f);
            BottleCandle(m, new Vector3(-0.86f, 0.92f, -0.22f), green);
            Mug(m, new Vector3(0.84f, 0.92f, 0.2f));
            Lantern(m, new Vector3(1.04f, 0.92f, 0.28f), 0.9f);
            Put(root, m.Build(), Vector3.Zero);
            var rum = Bottle(new Color(0.75f, 0.36f, 0.08f));
            rum.Position = new Vector3(0.66f, 0.956f, 0.26f);
            root.AddChild(rum);
            return root;
        }

        /// <summary>The galleon in its heavy frame, on two posts, where the altarpiece stood.</summary>
        private static Node3D GalleonPainting()
        {
            MoreMaterials();
            var root = new Node3D();
            var m = new Sculpt();
            const float w = 3.0f, h = 1.875f, low = 1.3f;
            foreach (float x in new[] { -w * 0.5f - 0.1f, w * 0.5f + 0.1f })
            {
                m.Box(_walnut, new Vector3(x, 1.65f, 0.05f), new Vector3(0.16f, 3.3f, 0.16f));
                Lantern(m, new Vector3(x, 3.3f, 0.05f), 1f);
            }
            foreach (float y in new[] { low - 0.08f, low + h + 0.08f })
            {
                m.Box(_walnut, new Vector3(0f, y, 0.02f), new Vector3(w + 0.2f, 0.17f, 0.14f));
                m.Box(_gold, new Vector3(0f, y + (y < 2f ? 0.07f : -0.07f), -0.055f), new Vector3(w, 0.03f, 0.02f));
            }
            foreach (float x in new[] { -w * 0.5f, w * 0.5f })
                m.Box(_gold, new Vector3(x, low + h * 0.5f, -0.055f), new Vector3(0.035f, h, 0.02f));
            var canvas = Picture(ref _painting, "galeone", 0.4f);
            m.Quad(canvas, new Vector3(-w * 0.5f, low, -0.04f), new Vector3(w * 0.5f, low, -0.04f), new Vector3(w * 0.5f, low + h, -0.04f), new Vector3(-w * 0.5f, low + h, -0.04f),
                Vector3.Forward, Vector3.Forward, Vector3.Forward, Vector3.Forward, new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f));
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        /// <summary>Candles in bottles on the head of a barrel.</summary>
        private static Node3D BottleCandles()
        {
            MoreMaterials();
            var root = new Node3D();
            Put(root, Barrel(0.26f, 0.9f), Vector3.Zero);
            var m = new Sculpt();
            var green = Plain(new Color(0.07f, 0.2f, 0.09f), 0.12f, 0.2f);
            var brown = Plain(new Color(0.24f, 0.11f, 0.04f), 0.12f, 0.2f);
            BottleCandle(m, new Vector3(-0.08f, 0.88f, -0.06f), green);
            BottleCandle(m, new Vector3(0.1f, 0.88f, 0.02f), brown);
            BottleCandle(m, new Vector3(-0.02f, 0.88f, 0.11f), green);
            Mug(m, new Vector3(0.09f, 0.88f, -0.12f));
            Put(root, m.Build(), Vector3.Zero);
            Put(root, Crate(0.34f), new Vector3(0.4f, 0f, 0.02f), 18f);
            return root;
        }

        /// <summary>The butt of rum where the font stood, a smaller keg on its head, the tap and a mug under it.</summary>
        private static Node3D RumButt()
        {
            MoreMaterials();
            var root = new Node3D();
            Put(root, Barrel(0.43f, 1.1f), Vector3.Zero);
            Put(root, Barrel(0.19f, 0.34f), new Vector3(0.06f, 1.08f, 0.02f), 25f);
            var m = new Sculpt();
            m.Beam(_brass, new Vector3(0f, 0.5f, -0.4f), new Vector3(0f, 0.5f, -0.54f), 0.05f, 0.05f);
            m.Beam(_brass, new Vector3(0f, 0.5f, -0.52f), new Vector3(0f, 0.43f, -0.52f), 0.035f, 0.035f);
            m.Beam(_brass, new Vector3(-0.05f, 0.56f, -0.49f), new Vector3(0.05f, 0.56f, -0.49f), 0.022f, 0.022f);
            m.Box(_walnut, new Vector3(0f, 0.15f, -0.55f), new Vector3(0.3f, 0.3f, 0.2f));
            Mug(m, new Vector3(0f, 0.3f, -0.53f));
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        private static void Coins(Sculpt m, Vector3 centre, float radius, int count, int seed)
        {
            var rng = new Random(seed);
            for (int i = 0; i < count; i++)
            {
                float a = (float)rng.NextDouble() * MathF.Tau, d = MathF.Sqrt((float)rng.NextDouble()) * radius;
                var at = centre + new Vector3(MathF.Cos(a) * d, (1f - d / radius) * radius * 0.35f + (float)rng.NextDouble() * 0.015f, MathF.Sin(a) * d * 0.7f);
                m.Turn(_gold, at, 8, new Vector2(0.001f, 0f), new Vector2(0.032f, 0f), new Vector2(0.032f, 0.008f), new Vector2(0.001f, 0.008f));
            }
        }

        /// <summary>The ship's chest where the confessional stood: open on its dais, full of doubloons, sacks beside it.</summary>
        private static Node3D CommonChest()
        {
            MoreMaterials();
            var root = new Node3D();
            var m = new Sculpt();
            m.Box(_oak, new Vector3(0f, 0.09f, 0f), new Vector3(2.4f, 0.18f, 1.15f));
            const float w = 1.5f, h = 0.62f, depth = 0.72f, y = 0.18f;
            foreach (float z in new[] { -depth * 0.5f, depth * 0.5f })
                m.Box(_walnut, new Vector3(0f, y + h * 0.5f, z), new Vector3(w, h, 0.07f));
            foreach (float x in new[] { -w * 0.5f, w * 0.5f })
                m.Box(_walnut, new Vector3(x, y + h * 0.5f, 0f), new Vector3(0.07f, h, depth));
            m.Box(_walnut, new Vector3(0f, y + h * 0.62f, 0f), new Vector3(w - 0.06f, 0.04f, depth - 0.06f));
            foreach (float x in new[] { -0.55f, 0f, 0.55f })
                m.Box(_iron, new Vector3(x, y + h * 0.5f, -depth * 0.5f - 0.04f), new Vector3(0.09f, h + 0.02f, 0.016f));
            m.Box(_brass, new Vector3(0f, y + h - 0.12f, -depth * 0.5f - 0.055f), new Vector3(0.2f, 0.22f, 0.02f));
            m.Box(_black, new Vector3(0f, y + h - 0.14f, -depth * 0.5f - 0.067f), new Vector3(0.036f, 0.08f, 0.006f));
            // the lid thrown back
            var hinge = new Vector3(0f, y + h, depth * 0.5f);
            var back = new Vector3(0f, 0.9f, 0.43f).Normalized();
            m.Beam(_walnut, hinge, hinge + back * 0.7f, 0.06f, w);
            foreach (float x in new[] { -0.55f, 0f, 0.55f })
                m.Beam(_iron, hinge + new Vector3(x, 0f, -0.036f), hinge + back * 0.7f + new Vector3(x, 0f, -0.036f), 0.016f, 0.09f);
            Coins(m, new Vector3(0f, y + h * 0.66f, -0.02f), 0.62f, 150, 3);
            Coins(m, new Vector3(0.86f, y, -0.36f), 0.22f, 26, 4);
            Coins(m, new Vector3(-0.98f, y, -0.42f), 0.14f, 12, 5);
            var sack = Plain(new Color(0.5f, 0.38f, 0.2f), 0.95f);
            foreach (var at in new[] { new Vector3(-1.0f, y, 0.2f), new Vector3(1.0f, y, 0.16f) })
            {
                m.Turn(sack, at, 12, new Vector2(0.001f, 0f), new Vector2(0.17f, 0.01f), new Vector2(0.2f, 0.16f), new Vector2(0.13f, 0.34f), new Vector2(0.05f, 0.42f), new Vector2(0.09f, 0.5f), new Vector2(0.001f, 0.49f));
                m.Turn(_red, at, 10, new Vector2(0.06f, 0.405f), new Vector2(0.066f, 0.43f), new Vector2(0.055f, 0.445f));
            }
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        /// <summary>A ship's wheel laid flat with four lanterns on it, hung on four chains; where the chandelier hung.</summary>
        private static Node3D WheelChandelier()
        {
            MoreMaterials();
            var root = new Node3D();
            var wheel = new Sculpt();
            Wheel(wheel, Vector3.Zero, 0.48f);
            Put(root, wheel.Build(), Vector3.Zero, 0f, 0f, 90f);
            var m = new Sculpt();
            for (int i = 0; i < 4; i++)
            {
                float a = i * MathF.Tau / 4f + MathF.PI / 4f;
                var rim = new Vector3(MathF.Cos(a) * 0.48f, 0.03f, MathF.Sin(a) * 0.48f);
                Lantern(m, rim, 0.8f);
                m.Beam(_iron, rim, new Vector3(0f, 0.82f, 0f), 0.014f, 0.014f);
            }
            m.Beam(_iron, new Vector3(0f, -0.02f, 0f), new Vector3(0f, -0.24f, 0f), 0.04f, 0.04f);
            Lantern(m, new Vector3(0f, -0.28f, 0f), 0.7f);
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        /// <summary>The crew's music where the organ stood: a great accordion on a stage, a drum, a fiddle, two lantern posts.</summary>
        private static Node3D ShantyStage()
        {
            MoreMaterials();
            var root = new Node3D();
            var m = new Sculpt();
            m.Box(_oak, new Vector3(0f, 0.16f, 0f), new Vector3(3.5f, 0.32f, 1.35f));
            m.Box(_walnut, new Vector3(0f, 0.3f, -0.69f), new Vector3(3.54f, 0.07f, 0.05f));
            const float y = 0.32f;
            m.Box(_walnut, new Vector3(0f, y + 0.3f, 0f), new Vector3(1.0f, 0.6f, 0.5f));   // the trestle
            const float floor = y + 0.62f, tall = 0.82f;
            for (int i = 0; i < 16; i++)
            {
                bool ridge = i % 2 == 0;
                float x = -0.45f + i * 0.06f;
                m.Box(ridge ? _red : _black, new Vector3(x, floor + tall * 0.5f, 0f), new Vector3(0.06f, ridge ? tall : tall - 0.09f, ridge ? 0.46f : 0.38f));
            }
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 0.62f;
                m.Box(_walnut, new Vector3(x, floor + tall * 0.5f, 0f), new Vector3(0.28f, tall + 0.06f, 0.52f));
                m.Box(_gold, new Vector3(side * 0.485f, floor + tall * 0.5f, 0f), new Vector3(0.016f, tall + 0.07f, 0.53f));
                for (int k = 0; k < 7; k++)
                {
                    float ky = floor + 0.14f + k * 0.095f;
                    if (side < 0f) m.Box(k % 3 == 1 ? _black : _white, new Vector3(x, ky, -0.275f), new Vector3(0.18f, 0.08f, 0.03f));
                    else
                        foreach (float dx in new[] { -0.05f, 0.05f })
                            m.Turn(_pewter, new Vector3(x + dx, ky, -0.268f), 8, new Vector2(0.001f, -0.02f), new Vector2(0.026f, -0.02f), new Vector2(0.02f, 0.02f), new Vector2(0.001f, 0.024f));
                }
            }
            // drum
            var drum = new Vector3(-1.3f, y, -0.05f);
            m.Turn(_red, drum, 18, new Vector2(0.001f, 0f), new Vector2(0.3f, 0f), new Vector2(0.31f, 0.42f), new Vector2(0.001f, 0.42f));
            m.Turn(_wax, drum, 18, new Vector2(0.001f, 0.43f), new Vector2(0.29f, 0.43f));
            foreach (float at in new[] { 0.02f, 0.4f })
                m.Turn(_brass, drum + new Vector3(0f, at, 0f), 18, new Vector2(0.305f, -0.02f), new Vector2(0.33f, 0f), new Vector2(0.305f, 0.02f));
            for (int i = 0; i < 10; i++)
            {
                float a = i * MathF.Tau / 10f, b = (i + 0.5f) * MathF.Tau / 10f, c = (i + 1) * MathF.Tau / 10f;
                Vector3 Rim(float t, float h) => drum + new Vector3(MathF.Cos(t) * 0.325f, h, MathF.Sin(t) * 0.325f);
                m.Beam(_white, Rim(a, 0.4f), Rim(b, 0.02f), 0.012f, 0.012f);
                m.Beam(_white, Rim(b, 0.02f), Rim(c, 0.4f), 0.012f, 0.012f);
            }
            // fiddle against a barrel
            var neck = new Vector3(1.22f, y + 0.12f, -0.36f);
            m.Beam(_oak, neck, neck + new Vector3(0.1f, 0.22f, 0.06f), 0.27f, 0.07f);
            m.Beam(_oak, neck + new Vector3(0.09f, 0.2f, 0.055f), neck + new Vector3(0.14f, 0.31f, 0.085f), 0.15f, 0.07f);
            m.Beam(_oak, neck + new Vector3(0.13f, 0.29f, 0.08f), neck + new Vector3(0.2f, 0.44f, 0.12f), 0.22f, 0.07f);
            m.Beam(_black, neck + new Vector3(0.15f, 0.34f, 0.05f), neck + new Vector3(0.33f, 0.73f, 0.16f), 0.045f, 0.03f);
            m.Beam(_walnut, neck + new Vector3(0.32f, 0.71f, 0.155f), neck + new Vector3(0.37f, 0.82f, 0.18f), 0.07f, 0.05f);
            foreach (float x in new[] { -1.66f, 1.66f })
            {
                m.Box(_walnut, new Vector3(x, y + 1.15f, 0.5f), new Vector3(0.12f, 2.3f, 0.12f));
                Lantern(m, new Vector3(x, y + 2.3f, 0.5f), 1.1f);
            }
            m.Beam(_walnut, new Vector3(-1.66f, y + 2.2f, 0.5f), new Vector3(1.66f, y + 2.2f, 0.5f), 0.08f, 0.1f);
            Put(root, m.Build(), Vector3.Zero);
            Put(root, Barrel(0.25f, 0.76f), new Vector3(1.4f, y, -0.05f), 40f);
            return root;
        }

        /// <summary>The helm where the pulpit stood: a step up, the wheel on its stand, the compass box and a lantern.</summary>
        private static Node3D Helm()
        {
            MoreMaterials();
            var root = new Node3D();
            var m = new Sculpt();
            m.Box(_oak, new Vector3(0f, 0.15f, 0.1f), new Vector3(1.3f, 0.3f, 1.25f));
            m.Box(_oak, new Vector3(0f, 0.07f, -0.65f), new Vector3(1.0f, 0.14f, 0.25f));
            m.Box(_walnut, new Vector3(0f, 0.75f, 0f), new Vector3(0.18f, 0.9f, 0.24f));
            m.Beam(_brass, new Vector3(0f, 1.2f, 0f), new Vector3(0f, 1.2f, -0.28f), 0.07f, 0.07f);
            // binnacle
            m.Turn(_walnut, new Vector3(0.45f, 0.3f, 0.36f), 12, new Vector2(0.001f, 0f), new Vector2(0.13f, 0f), new Vector2(0.09f, 0.1f), new Vector2(0.09f, 0.62f), new Vector2(0.14f, 0.72f), new Vector2(0.001f, 0.72f));
            m.Turn(_brass, new Vector3(0.45f, 1.02f, 0.36f), 14, new Vector2(0.14f, 0f), new Vector2(0.12f, 0.06f), new Vector2(0.05f, 0.12f), new Vector2(0.001f, 0.13f));
            m.Box(_walnut, new Vector3(-0.54f, 1.55f, 0.58f), new Vector3(0.11f, 2.5f, 0.11f));
            m.Beam(_iron, new Vector3(-0.54f, 2.74f, 0.58f), new Vector3(-0.54f, 2.74f, 0.2f), 0.035f, 0.035f);
            Lantern(m, new Vector3(-0.54f, 2.3f, 0.22f), 1.1f);
            Put(root, m.Build(), Vector3.Zero);
            var wheel = new Sculpt();
            Wheel(wheel, Vector3.Zero, 0.46f);
            Put(root, wheel.Build(), new Vector3(0f, 1.2f, -0.28f));
            return root;
        }

        /// <summary>The strong room's chest where the sarcophagus stood: iron-bound and padlocked, a keg and a crate by it.</summary>
        private static Node3D StrongRoom()
        {
            MoreMaterials();
            var root = new Node3D();
            var m = new Sculpt();
            const float w = 1.45f, h = 0.8f, depth = 0.82f;
            m.Box(_walnut, new Vector3(-0.2f, h * 0.5f, 0f), new Vector3(w, h, depth));
            foreach (float y in new[] { 0.05f, h - 0.05f })
                m.Box(_iron, new Vector3(-0.2f, y, 0f), new Vector3(w + 0.04f, 0.09f, depth + 0.04f));
            foreach (float x in new[] { -0.84f, -0.52f, 0.12f, 0.44f })
                m.Box(_iron, new Vector3(x, h * 0.5f, 0f), new Vector3(0.08f, h + 0.03f, depth + 0.03f));
            m.Box(_brass, new Vector3(-0.2f, 0.52f, -depth * 0.5f - 0.04f), new Vector3(0.2f, 0.18f, 0.05f));
            m.Ring(_iron, new Vector3(-0.2f, 0.64f, -depth * 0.5f - 0.05f), 0.06f, 0.016f);
            m.Box(_black, new Vector3(-0.2f, 0.5f, -depth * 0.5f - 0.067f), new Vector3(0.03f, 0.06f, 0.006f));
            Put(root, m.Build(), Vector3.Zero);
            Put(root, Barrel(0.24f, 0.7f), new Vector3(0.82f, 0f, -0.1f), 30f);
            Put(root, Crate(0.34f), new Vector3(-0.5f, h, 0.08f), 14f);
            return root;
        }
    }
}
