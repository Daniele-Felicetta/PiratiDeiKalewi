using System;
using Godot;

namespace GodotKit
{
    public partial class ImpactFx
    {
        /// <summary>What each family throws (Unity's Armi/Fx recipes; earth and water are new): dust puffs (count, final size
        /// in metres, life in seconds, opacity, colour), chips (count, size, speed, stretch, life, gravity, drag, two colours),
        /// sparks (count, speed, life, colour), the hole's size range in metres, the sound's volume and the ricochet chance.</summary>
        private struct SurfaceRecipe
        {
            public int Puffs; public float PuffSize, PuffLife, PuffAlpha; public Color Dust;
            public int Chips; public float ChipSize, ChipSpeed, ChipStretch, ChipLife, ChipGravity, ChipDrag; public Color Chip0, Chip1;
            public int Sparks; public float SparkSpeed, SparkLife; public Color Spark;
            public float Hole0, Hole1, Volume, Ricochet;
        }

        private static readonly SurfaceRecipe[] s_recipes =
        {
            // plaster
            new() { Puffs = 5, PuffSize = 0.42f, PuffLife = 1.25f, PuffAlpha = 0.40f, Dust = new Color(0.80f, 0.78f, 0.74f),
                    Chips = 6, ChipSize = 0.012f, ChipSpeed = 2.6f, ChipStretch = 1f, ChipLife = 1.3f, ChipGravity = 9.8f,
                    Chip0 = new Color(0.88f, 0.86f, 0.82f), Chip1 = new Color(0.66f, 0.64f, 0.60f), Hole0 = 0.085f, Hole1 = 0.12f, Volume = 0.34f },
            // stone
            new() { Puffs = 3, PuffSize = 0.26f, PuffLife = 0.9f, PuffAlpha = 0.32f, Dust = new Color(0.62f, 0.60f, 0.56f),
                    Chips = 8, ChipSize = 0.010f, ChipSpeed = 3.6f, ChipStretch = 1f, ChipLife = 1.2f, ChipGravity = 9.8f,
                    Chip0 = new Color(0.74f, 0.72f, 0.68f), Chip1 = new Color(0.44f, 0.43f, 0.41f),
                    Sparks = 2, SparkSpeed = 3f, SparkLife = 0.12f, Spark = new Color(1f, 0.86f, 0.6f),
                    Hole0 = 0.07f, Hole1 = 0.09f, Volume = 0.40f, Ricochet = 0.06f },
            // tile
            new() { Puffs = 2, PuffSize = 0.2f, PuffLife = 0.7f, PuffAlpha = 0.28f, Dust = new Color(0.86f, 0.86f, 0.84f),
                    Chips = 9, ChipSize = 0.011f, ChipSpeed = 4.2f, ChipStretch = 1.2f, ChipLife = 1.2f, ChipGravity = 9.8f,
                    Chip0 = new Color(0.96f, 0.96f, 0.94f), Chip1 = new Color(0.74f, 0.76f, 0.74f), Hole0 = 0.08f, Hole1 = 0.10f, Volume = 0.40f },
            // wood
            new() { Puffs = 2, PuffSize = 0.18f, PuffLife = 0.8f, PuffAlpha = 0.24f, Dust = new Color(0.52f, 0.42f, 0.30f),
                    Chips = 8, ChipSize = 0.009f, ChipSpeed = 3.0f, ChipStretch = 3.5f, ChipLife = 1.5f, ChipGravity = 9.8f,
                    Chip0 = new Color(0.80f, 0.66f, 0.47f), Chip1 = new Color(0.36f, 0.25f, 0.15f), Hole0 = 0.06f, Hole1 = 0.08f, Volume = 0.40f },
            // metal
            new() { Puffs = 1, PuffSize = 0.12f, PuffLife = 0.5f, PuffAlpha = 0.18f, Dust = new Color(0.26f, 0.26f, 0.27f),
                    Sparks = 13, SparkSpeed = 4.6f, SparkLife = 0.32f, Spark = new Color(1f, 0.74f, 0.35f),
                    Hole0 = 0.045f, Hole1 = 0.06f, Volume = 0.45f, Ricochet = 0.25f },
            // fabric
            new() { Puffs = 3, PuffSize = 0.16f, PuffLife = 0.8f, PuffAlpha = 0.30f, Dust = new Color(0.36f, 0.31f, 0.28f),
                    Chips = 5, ChipSize = 0.006f, ChipSpeed = 1.0f, ChipStretch = 2.2f, ChipLife = 1.6f, ChipGravity = 1.4f, ChipDrag = 2.5f,
                    Chip0 = new Color(0.42f, 0.36f, 0.32f), Chip1 = new Color(0.20f, 0.17f, 0.15f), Hole0 = 0.035f, Hole1 = 0.05f, Volume = 0.22f },
            // glass (and ice)
            new() { Chips = 10, ChipSize = 0.012f, ChipSpeed = 3.5f, ChipStretch = 1.6f, ChipLife = 1.1f, ChipGravity = 9.8f,
                    Chip0 = new Color(0.86f, 0.90f, 0.95f), Chip1 = new Color(0.52f, 0.58f, 0.64f),
                    Sparks = 5, SparkSpeed = 2.6f, SparkLife = 0.16f, Spark = new Color(0.85f, 0.92f, 1f),
                    Hole0 = 0.13f, Hole1 = 0.18f, Volume = 0.45f },
            // sand
            new() { Puffs = 5, PuffSize = 0.62f, PuffLife = 1.5f, PuffAlpha = 0.42f, Dust = new Color(0.72f, 0.57f, 0.38f),
                    Chips = 12, ChipSize = 0.006f, ChipSpeed = 2.4f, ChipStretch = 1f, ChipLife = 0.9f, ChipGravity = 9.8f,
                    Chip0 = new Color(0.84f, 0.68f, 0.46f), Chip1 = new Color(0.58f, 0.43f, 0.27f), Hole0 = 0.07f, Hole1 = 0.10f, Volume = 0.30f },
            // earth: the sand's cloud, darker and smaller, clods instead of grains
            new() { Puffs = 4, PuffSize = 0.45f, PuffLife = 1.2f, PuffAlpha = 0.36f, Dust = new Color(0.45f, 0.37f, 0.27f),
                    Chips = 10, ChipSize = 0.008f, ChipSpeed = 2.2f, ChipStretch = 1f, ChipLife = 0.9f, ChipGravity = 9.8f,
                    Chip0 = new Color(0.42f, 0.33f, 0.22f), Chip1 = new Color(0.24f, 0.18f, 0.11f), Hole0 = 0.06f, Hole1 = 0.09f, Volume = 0.30f },
            // water: a spout of drops and a little spray, no hole
            new() { Puffs = 3, PuffSize = 0.35f, PuffLife = 0.6f, PuffAlpha = 0.30f, Dust = new Color(0.85f, 0.88f, 0.90f), Volume = 0.40f },
        };

        private static readonly string[] s_soundIds =
        {
            "impact_plaster", "impact_stone", "impact_tile", "impact_wood", "impact_metal",
            "impact_fabric", "impact_glass", "impact_sand", "impact_earth", "impact_water"
        };

        public const int SurfaceCount = 10;

        /// <summary>The sound event of a family (for the game's audio: three variants each).</summary>
        public static string SoundOf(ImpactSurface surface) => s_soundIds[Math.Clamp((int)surface, 0, SurfaceCount - 1)];

        /// <summary>A bullet striking the world: dust, chips that bounce on the floor under the point, sparks, the hole
        /// (when <paramref name="hole"/>, i.e. on something that does not move) and a ricochet now and then.
        /// <paramref name="scale"/> is 0.6 for a shotgun's pellets. Gives back the sound's volume and whether it ricocheted
        /// (the ricochet's streak is drawn here).</summary>
        public void Surface(ImpactSurface surface, Vector3 p, Vector3 n, Vector3 incoming, float scale, bool hole, out float volume, out bool ricochet)
        {
            SurfaceRecipe rc = s_recipes[Math.Clamp((int)surface, 0, SurfaceCount - 1)];
            volume = rc.Volume;
            ricochet = false;
            if (n.LengthSquared() < 0.5f) n = Vector3.Up;

            // dust: puffs that swell and drift slowly off the wall
            for (int i = 0; i < rc.Puffs; i++)
            {
                Vector3 v = n * Rand(0.2f, 0.75f) + InBall() * 0.3f + Vector3.Up * 0.12f;
                AddDust(p + n * 0.02f + InBall() * 0.02f, v, 0.05f * scale, rc.PuffSize * Rand(0.75f, 1.25f) * scale,
                        rc.PuffLife * Rand(0.8f, 1.2f), rc.PuffAlpha, rc.Dust, 2.2f);
            }

            // chips: off the wall, down, a bounce or two on the floor, at rest until they go
            int chips = (int)MathF.Round(rc.Chips * Mathf.Lerp(0.6f, 1f, Math.Clamp(scale, 0f, 1f)));
            if (chips > 0)
            {
                float floor = FloorUnder(p + n * 0.05f);
                for (int i = 0; i < chips; i++)
                {
                    Vector3 v = (n * Rand(0.5f, 1.1f) + InBall() * 0.8f + Vector3.Up * 0.2f).Normalized() * rc.ChipSpeed * Rand(0.5f, 1.2f);
                    float size = rc.ChipSize * Rand(0.6f, 1.45f) * MathF.Sqrt(MathF.Max(0.3f, scale));
                    var shape = new Vector3(1f, rc.ChipStretch * Rand(0.7f, 1.3f), 0.6f);
                    AddChip(p + n * 0.012f, v, size, shape, rc.ChipLife * Rand(0.75f, 1.25f),
                            rc.Chip0.Lerp(rc.Chip1, Rand(0f, 1f)), rc.ChipGravity, rc.ChipDrag, floor);
                }
            }

            // sparks: thin additive streaks (metal; one now and then off stone; glints off glass)
            for (int i = 0; i < rc.Sparks; i++)
            {
                Vector3 v = n * Rand(0.4f, 1f) * rc.SparkSpeed + InBall() * rc.SparkSpeed * 0.55f;
                AddSpark(p + n * 0.01f, v, (surface == ImpactSurface.Glass ? 0.010f : 0.016f) * scale, 0.003f, rc.SparkLife * Rand(0.5f, 1.1f), rc.Spark);
            }
            if (surface == ImpactSurface.Metal)
                AddGlow(p + n * 0.03f, Vector3.Zero, 0.05f * scale, 0.12f * scale, 0.05f, 0.9f, new Color(1f, 0.86f, 0.62f), Flare);

            if (surface == ImpactSurface.Water)
            {
                // a spout: drops thrown up and falling back, white with the light of the sky
                for (int i = 0; i < 10; i++)
                {
                    Vector3 v = n * Rand(2.2f, 4.2f) + InBall() * 1.2f + Vector3.Up * 1.2f;
                    AddDust(p + n * 0.02f, v, Rand(0.012f, 0.022f) * scale, 0.008f * scale, Rand(0.45f, 0.8f), 0.75f,
                            new Color(0.80f, 0.86f, 0.90f), 0f, 9.8f, Drop, p.Y - 0.05f);
                }
            }

            // a ricochet: a short streak that leaves reflected
            if (rc.Ricochet > 0f && incoming.LengthSquared() > 0.01f && _rng.NextDouble() < rc.Ricochet)
            {
                Vector3 r = incoming.Normalized().Bounce(n);
                r = (r + InBall() * 0.35f + n * 0.15f).Normalized();
                Tracer(p + n * 0.02f, p + r * Rand(4f, 9f), new Color(1f, 0.78f, 0.45f), 0.006f, 0.06f);
                ricochet = true;
            }

            if (hole && rc.Hole1 > 0f) Hole(surface, p, n, Rand(rc.Hole0, rc.Hole1) * scale);
        }

        /// <summary>A bullet striking a creature: what comes out of it along the bullet's way. Gives back the sound event of
        /// the stuff it is made of when it rings or knocks (brass, wood), else null.</summary>
        public string Flesh(EnemyImpact kind, Vector3 p, Vector3 n, Vector3 dir, bool head, float scale)
        {
            if (n.LengthSquared() < 0.5f) n = -dir;
            float many = Mathf.Lerp(0.6f, 1f, Math.Clamp(scale, 0f, 1f));
            switch (kind)
            {
                case EnemyImpact.Splinters:
                {
                    // a wooden body: long pale splinters and a puff of sawdust
                    float floor = FloorUnder(p);
                    int count = (int)MathF.Round((head ? 14 : 10) * many);
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 v = (dir * Rand(0.3f, 1f) + n * 0.6f + InBall() * 0.8f + Vector3.Up * 0.3f).Normalized() * 3.2f * Rand(0.5f, 1.2f);
                        AddChip(p, v, 0.012f * Rand(0.6f, 1.45f), new Vector3(1f, 3.5f * Rand(0.7f, 1.3f), 0.6f), 1.5f * Rand(0.75f, 1.25f),
                                new Color(0.80f, 0.66f, 0.47f).Lerp(new Color(0.36f, 0.25f, 0.15f), Rand(0f, 1f)), 9.8f, 0f, floor);
                    }
                    for (int i = 0; i < 2; i++)
                        AddDust(p + InBall() * 0.03f, dir * Rand(0.3f, 0.8f) + InBall() * 0.3f, 0.05f, 0.22f * Rand(0.75f, 1.25f),
                                Rand(0.7f, 1f), 0.3f, new Color(0.52f, 0.42f, 0.30f), 2.2f);
                    return SoundOf(ImpactSurface.Wood);
                }
                case EnemyImpact.Sparks:
                {
                    // brass: a shower of sparks, a flash and a wisp of dark smoke
                    int count = (int)MathF.Round((head ? 18 : 14) * many);
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 v = (n * Rand(0.4f, 1f) + dir * 0.3f) * 4.6f + InBall() * 4.6f * 0.55f;
                        AddSpark(p + n * 0.01f, v, 0.016f, 0.003f, 0.32f * Rand(0.5f, 1.1f), new Color(1f, 0.74f, 0.35f));
                    }
                    AddGlow(p + n * 0.03f, Vector3.Zero, 0.06f, 0.14f, 0.05f, 0.9f, new Color(1f, 0.86f, 0.62f), Flare);
                    AddDust(p + n * 0.03f, n * 0.4f + Vector3.Up * 0.25f, 0.05f, 0.2f, 0.7f, 0.22f, new Color(0.20f, 0.19f, 0.18f), 2.2f);
                    return SoundOf(ImpactSurface.Metal);
                }
                case EnemyImpact.Feathers:
                {
                    // black feathers that tumble out and float down slowly, and a puff of down
                    float floor = FloorUnder(p);
                    int count = (int)MathF.Round((head ? 9 : 6) * many);
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 v = (dir * Rand(0.2f, 0.8f) + n * 0.5f + InBall() + Vector3.Up * 0.6f) * Rand(1f, 2f);
                        AddChip(p + InBall() * 0.04f, v, Rand(0.016f, 0.024f), new Vector3(1f, 2.6f * Rand(0.8f, 1.2f), 0.12f), Rand(1.4f, 2.2f),
                                new Color(0.06f, 0.06f, 0.07f).Lerp(new Color(0.13f, 0.13f, 0.15f), Rand(0f, 1f)), 1.0f, 2.8f, floor);
                    }
                    AddDust(p, dir * 0.4f + InBall() * 0.3f, 0.05f, 0.2f, 0.6f, 0.25f, new Color(0.15f, 0.15f, 0.16f), 2.2f);
                    return null;
                }
                case EnemyImpact.Ichor:
                    Spray(p, dir, head, many, new Color(0.10f, 0.55f, 0.50f), 0.45f, 1.25f);
                    return null;
                default:
                    Spray(p, dir, head, many, new Color(0.30f, 0.012f, 0.010f), 0.55f, 1f);
                    return null;
            }
        }

        private static ImageTexture s_bloodTex;

        private static ImageTexture BloodTexture()
        {
            if (s_bloodTex != null) return s_bloodTex;
            const int S = 64;
            Image img = Image.CreateEmpty(S, S, false, Image.Format.Rgba8);
            var rng = new Random(9012);
            var blobs = new (float x, float y, float r)[10];
            blobs[0] = (0.5f, 0.5f, 0.24f);
            for (int i = 1; i < blobs.Length; i++)
            {
                double a = rng.NextDouble() * Math.Tau;
                float dist = 0.14f + (float)rng.NextDouble() * 0.26f;
                blobs[i] = (0.5f + MathF.Cos((float)a) * dist, 0.5f + MathF.Sin((float)a) * dist, 0.04f + (float)rng.NextDouble() * 0.10f);
            }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S, a = 0f;
                    foreach (var b in blobs)
                    {
                        float d = MathF.Sqrt((u - b.x) * (u - b.x) + (v - b.y) * (v - b.y)) / b.r;
                        if (d < 1f) a = MathF.Max(a, 1f - d * d);
                    }
                    img.SetPixel(x, y, new Color(0.28f, 0.015f, 0.012f, MathF.Min(0.88f, a * 1.15f)));
                }
            img.GenerateMipmaps();
            return s_bloodTex = ImageTexture.CreateFromImage(img);
        }

        /// <summary>Flamethrower plume: billowing additive fire core + dark smoke curl along the jet.</summary>
        public void FlameJet(Vector3 muzzle, Vector3 dir)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 v = dir * Rand(12f, 20f) + InBall() * 1.4f + Vector3.Up * Rand(0.4f, 1.3f);
                Color c = i == 0 ? new Color(1f, 0.85f, 0.35f) : new Color(1f, 0.36f, 0.06f);
                AddGlow(muzzle + dir * (0.15f * i), v, Rand(0.14f, 0.24f), Rand(0.45f, 0.82f), Rand(0.22f, 0.38f), 0.92f, c, Flare);
            }
            AddDust(muzzle + dir * 0.5f, dir * 10f + Vector3.Up * 1.2f + InBall() * 0.8f, 0.22f, 0.65f, 0.45f, 0.28f, new Color(0.14f, 0.11f, 0.09f), 2.4f);
        }

        /// <summary>Additive crescent of streaks and glints along a melee swing arc.</summary>
        public void SlashArc(Vector3 center, Vector3 forward, Vector3 right, Color tint, float radius = 1.6f, bool heavy = false)
        {
            Vector3 fwd = forward.LengthSquared() > 1e-4f ? forward.Normalized() : Vector3.Forward;
            Vector3 side = right.LengthSquared() > 1e-4f ? right.Normalized() : Vector3.Right;
            Vector3 up = side.Cross(fwd);
            if (up.LengthSquared() < 1e-4f) up = Vector3.Up;
            else up = up.Normalized();

            int steps = heavy ? 10 : 7;
            float span = heavy ? 1.95f : 1.55f;
            float tilt = heavy ? 0.18f : 0.32f;
            Color core = tint.Lerp(Colors.White, 0.45f);
            for (int i = 0; i < steps; i++)
            {
                float u = steps > 1 ? (float)i / (steps - 1) : 0.5f;
                float a = (u - 0.5f) * span;
                float cs = MathF.Cos(a), sn = MathF.Sin(a);
                Vector3 radial = fwd * cs + side * sn + up * ((u - 0.5f) * tilt);
                Vector3 tangent = (-fwd * sn + side * cs).Normalized();
                Vector3 p = center + radial * radius;
                float thickness = heavy ? 0.055f : 0.036f;
                AddSpark(p, tangent * (heavy ? 5.2f : 3.8f) + radial * 1.1f, thickness, 0.006f, heavy ? 0.22f : 0.16f, i % 2 == 0 ? core : tint, 0f);
                if (i % 2 == 1)
                    AddGlow(p, tangent * 1.6f, heavy ? 0.18f : 0.12f, heavy ? 0.38f : 0.24f, heavy ? 0.18f : 0.13f, 0.75f, tint, Flare);
            }
        }

        /// <summary>Explosive sand column with bouncing grains and a ground ring (shark breach, heavy touchdown).</summary>
        public void SandGeyser(Vector3 pos, float scale = 1f)
        {
            float s = Math.Clamp(scale, 0.4f, 2.5f);
            float floor = FloorUnder(pos + Vector3.Up * 0.4f);
            var sand = new Color(0.76f, 0.61f, 0.40f);
            var grain0 = new Color(0.86f, 0.70f, 0.48f);
            var grain1 = new Color(0.56f, 0.42f, 0.26f);

            int puffs = (int)MathF.Round(7 * s);
            for (int i = 0; i < puffs; i++)
            {
                Vector3 v = new Vector3(Rand(-1.6f, 1.6f), Rand(1.8f, 4.4f), Rand(-1.6f, 1.6f)) * s;
                AddDust(pos + new Vector3(Rand(-0.35f, 0.35f), 0.12f, Rand(-0.35f, 0.35f)) * s, v,
                    0.22f * s, Rand(0.95f, 1.55f) * s, Rand(0.85f, 1.45f), 0.48f, sand, 1.9f);
            }
            int chips = (int)MathF.Round(16 * s);
            for (int i = 0; i < chips; i++)
            {
                Vector3 v = new Vector3(Rand(-2.4f, 2.4f), Rand(2.8f, 6.2f), Rand(-2.4f, 2.4f)) * s;
                AddChip(pos + Vector3.Up * 0.08f, v, Rand(0.010f, 0.024f) * s,
                    new Vector3(1f, Rand(0.8f, 1.4f), 0.8f), Rand(0.9f, 1.5f),
                    grain0.Lerp(grain1, Rand(0f, 1f)), 9.8f, 0.4f, floor);
            }
            Ring(pos + Vector3.Up * 0.08f, 2.1f * s, new Color(0.84f, 0.66f, 0.42f));
        }

        /// <summary>Hot directional sparks with gravity (burning fuses, keg flames, harpoon stone hits).</summary>
        public void FuseSparks(Vector3 pos, int count, Color tint)
        {
            int n = Math.Clamp(count, 1, 24);
            Color hot = tint.Lerp(Colors.White, 0.4f);
            for (int i = 0; i < n; i++)
            {
                Vector3 v = InBall() * Rand(1.4f, 3.8f) + Vector3.Up * Rand(0.8f, 2.6f);
                AddSpark(pos + InBall() * 0.04f, v, Rand(0.014f, 0.024f), 0.003f, Rand(0.16f, 0.36f), i == 0 ? hot : tint, 7.5f);
            }
            AddGlow(pos, Vector3.Up * 0.3f, 0.08f, 0.18f, 0.08f, 0.8f, hot, Flare);
        }

        /// <summary>Expanding aerial ring + halo wave (parrot alarm cry, boss roar/enrage).</summary>
        public void AlarmWave(Vector3 pos, Color tint, float radius = 2.4f)
        {
            Ring(pos, radius, tint);
            AddGlow(pos, Vector3.Zero, 0.28f, radius * 0.65f, 0.32f, 0.72f, tint, Flare);
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.Tau;
                Vector3 dir = new Vector3(MathF.Cos(a), Rand(-0.2f, 0.35f), MathF.Sin(a)).Normalized();
                AddSpark(pos + dir * 0.15f, dir * (radius * 2.2f), 0.022f, 0.004f, 0.22f, tint.Lerp(Colors.White, 0.35f), 0f);
            }
        }

        /// <summary>Subtle gunsmoke curl at a shooter's muzzle.</summary>
        public void MuzzleSmoke(Vector3 muzzle, Vector3 dir)
        {
            Vector3 fwd = dir.LengthSquared() > 1e-4f ? dir.Normalized() : Vector3.Forward;
            AddGlow(muzzle, fwd * 1.5f, 0.09f, 0.18f, 0.06f, 0.9f, new Color(1f, 0.84f, 0.48f), Flare);
            for (int i = 0; i < 2; i++)
                AddDust(muzzle + fwd * (0.06f * i), fwd * Rand(0.6f, 1.4f) + Vector3.Up * Rand(0.3f, 0.7f) + InBall() * 0.25f,
                    0.07f, Rand(0.28f, 0.44f), Rand(0.45f, 0.75f), 0.32f, new Color(0.68f, 0.65f, 0.60f), 2.5f);
        }

        /// <summary>Unity's blood (Fx.Blood): drops flung along the bullet that fall, and a mist that hangs a moment.
        /// <paramref name="body"/> makes the drops bigger and slower (jelly).</summary>
        private void Spray(Vector3 p, Vector3 dir, bool head, float many, Color tint, float mistAlpha, float body)
        {
            float floor = FloorUnder(p);
            Color drop = new(tint.R * 0.8f, tint.G * 0.8f, tint.B * 0.8f);
            int drops = (int)MathF.Round((head ? 12 : 7) * many);
            for (int i = 0; i < drops; i++)
            {
                Vector3 v = dir * Rand(1.5f, 4.5f) / body + InBall() * 1.6f + Vector3.Up * 0.6f;
                float size = Rand(0.015f, 0.03f) * body;
                AddDust(p, v, size, size * 0.7f, Rand(0.25f, 0.5f) * body, 1f, drop, 0f, 9.8f, Drop, floor);
            }
            int mist = head ? 3 : 2;
            for (int i = 0; i < mist; i++)
                AddDust(p + dir * 0.05f, dir * Rand(0.4f, 1f) + InBall() * 0.3f, 0.06f, head ? 0.42f : 0.28f, Rand(0.3f, 0.55f), mistAlpha, tint, 2.2f);
            // wall splatter behind the target or floor pool underneath
            var space = GetWorld3D()?.DirectSpaceState;
            if (space != null && many >= 0.5f)
            {
                Color stain = new(MathF.Min(1f, tint.R * 3f), MathF.Min(1f, tint.G * 3f), MathF.Min(1f, tint.B * 3f), 0.9f);
                var q = PhysicsRayQueryParameters3D.Create(p, p + dir * 2.8f, 1u);
                q.CollideWithAreas = false;
                var hit = space.IntersectRay(q);
                if (hit.Count > 0)
                    PlaceDecal(BloodTexture(), stain, (Vector3)hit["position"], ((Vector3)hit["normal"]).Normalized(), head ? 0.58f : 0.42f);
                else if (p.Y - floor < 2.2f)
                    PlaceDecal(BloodTexture(), stain, new Vector3(p.X + dir.X * 0.35f, floor + 0.01f, p.Z + dir.Z * 0.35f), Vector3.Up, head ? 0.62f : 0.46f);
            }
        }

        /// <summary>The old small burst, for callers without a surface: blood, or a little sand.</summary>
        public void Burst(Vector3 p, bool flesh)
        {
            if (flesh) Flesh(EnemyImpact.Blood, p, Vector3.Up, Vector3.Down, false, 1f);
            else Surface(ImpactSurface.Sand, p, Vector3.Up, Vector3.Zero, 1f, false, out _, out _);
        }

        // ------------------------------------------------------------------ the holes (Unity's Fx.HoleTex, 96 px with mipmaps)
        private static readonly ImageTexture[] s_holeTextures = new ImageTexture[SurfaceCount];

        /// <summary>The hole of each family: dark where the bullet went in, the colour of the chipped surface around it
        /// (lit by the scene with the wall).</summary>
        private static ImageTexture HoleTexture(ImpactSurface surface)
        {
            int idx = Math.Clamp((int)surface, 0, SurfaceCount - 1);
            if (s_holeTextures[idx] != null) return s_holeTextures[idx];
            const int size = 96;
            var data = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    Color c = HolePixel(surface, u, v);
                    int i = (y * size + x) * 4;
                    data[i] = Byte(c.R);
                    data[i + 1] = Byte(c.G);
                    data[i + 2] = Byte(c.B);
                    data[i + 3] = Byte(c.A);
                }
            Image image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, data);
            image.GenerateMipmaps();
            return s_holeTextures[idx] = ImageTexture.CreateFromImage(image);
        }

        private static byte Byte(float f) => (byte)MathF.Round(Math.Clamp(f, 0f, 1f) * 255f);

        private static Color HolePixel(ImpactSurface surface, float u, float v)
        {
            switch (surface)
            {
                case ImpactSurface.Stone:
                    return Crater(u, v, 0.17f, 0.46f, 0f, new Color(0.84f, 0.82f, 0.78f), 9.5f);
                case ImpactSurface.Tile:
                {
                    Color c = Crater(u, v, 0.16f, 0.36f, 0f, new Color(0.94f, 0.94f, 0.92f), 12f);
                    float crack = Cracks(u, v, 6, 0.2f, 0.9f, 0.030f, 7.1f);
                    return Over(c, new Color(0.10f, 0.10f, 0.10f, crack * 0.85f));
                }
                case ImpactSurface.Wood:
                {
                    // fibres torn along the grain (u): a pale striped ellipse, the dark hole in the middle
                    float r = MathF.Sqrt(u * u * 0.6f + v * v * 3.0f);
                    float streak = Perlin(u * 2.2f + 5f, v * 18f + 3f);
                    float edge = Clamp01((1f - MathF.Abs(u)) * 5f) * Clamp01((1f - MathF.Abs(v)) * 5f);
                    float fib = Clamp01((0.62f + 0.25f * streak - r) * 6f) * (0.55f + 0.45f * streak) * edge;
                    float rc = MathF.Sqrt(u * u + v * v);
                    float core = Clamp01((0.19f + 0.05f * Perlin(u * 5f + 1f, v * 5f) - rc) * 14f);
                    Color col = new Color(0.76f, 0.62f, 0.45f).Lerp(new Color(0.06f, 0.04f, 0.03f), core);
                    return new Color(col.R, col.G, col.B, Clamp01(MathF.Max(core, fib * 0.9f)));
                }
                case ImpactSurface.Metal:
                {
                    float r = MathF.Sqrt(u * u + v * v);
                    float n = Perlin(u * 6f + 2f, v * 6f + 9f);
                    float core = Clamp01((0.20f + 0.03f * n - r) * 16f);
                    float ring = Clamp01((0.40f + 0.05f * n - r) * 12f) * (1f - core);
                    float scorch = Clamp01((0.78f - r) * 3f) * (1f - ring - core) * 0.55f * (0.6f + 0.4f * n);
                    Color col = core > 0.5f ? new Color(0.10f, 0.10f, 0.11f) : ring > 0.2f ? new Color(0.82f, 0.82f, 0.84f) : new Color(0.10f, 0.09f, 0.08f);
                    return new Color(col.R, col.G, col.B, Clamp01(core + ring + scorch));
                }
                case ImpactSurface.Fabric:
                {
                    float ang = MathF.Atan2(v, u);
                    float r = MathF.Sqrt(u * u + v * v);
                    float edge = 0.34f + 0.12f * Perlin(MathF.Cos(ang) * 4f + 3f, MathF.Sin(ang) * 4f + 5f);
                    return new Color(0.03f, 0.025f, 0.02f, Clamp01((edge - r) * 7f) * 0.95f);
                }
                case ImpactSurface.Glass:
                {
                    float r = MathF.Sqrt(u * u + v * v);
                    float radial = Cracks(u, v, 10, 0.07f, 0.92f, 0.022f, 3.3f);
                    float ang = MathF.Atan2(v, u);
                    float arcs = 0f;
                    for (int k = 0; k < 2; k++)
                    {
                        float rr = k == 0 ? 0.34f : 0.62f;
                        float on = Perlin(MathF.Cos(ang) * 2.5f + rr * 9f, MathF.Sin(ang) * 2.5f) > 0.48f ? 1f : 0f;
                        arcs = MathF.Max(arcs, on * Clamp01(1f - MathF.Abs(r - rr) / 0.018f));
                    }
                    float core = Clamp01((0.07f - r) * 30f);
                    float a = Clamp01(MathF.Max(MathF.Max(radial, arcs) * 0.8f, core));
                    Color col = core > 0.5f ? new Color(0.05f, 0.05f, 0.06f) : new Color(0.92f, 0.96f, 1f);
                    return new Color(col.R, col.G, col.B, a);
                }
                case ImpactSurface.Sand:
                case ImpactSurface.Earth:
                {
                    // a soft dimple (a dark middle that fades) with a light ring of loosened grains; never out to the edge
                    bool earth = surface == ImpactSurface.Earth;
                    float r = MathF.Sqrt(u * u + v * v);
                    float n = Perlin(u * 4f + 7f, v * 4f + 1f);
                    float pit = Clamp01((0.28f + 0.05f * n - r) * 4.5f) * 0.55f;
                    float ring = Clamp01(1f - MathF.Abs(r - 0.45f - 0.07f * n) / 0.15f) * 0.30f * (1f - pit);
                    Color col = pit > ring
                        ? (earth ? new Color(0.16f, 0.11f, 0.07f) : new Color(0.36f, 0.25f, 0.15f))
                        : (earth ? new Color(0.50f, 0.40f, 0.28f) : new Color(0.90f, 0.76f, 0.54f));
                    return new Color(col.R, col.G, col.B, MathF.Max(pit, ring) * Clamp01((1f - r) * 4f));
                }
                default:   // plaster
                    return Crater(u, v, 0.23f, 0.56f, 0.95f, new Color(0.80f, 0.78f, 0.74f), 7f);
            }
        }

        /// <summary>A crater: the dark hole, a chipped rim the colour of the surface, a halo of dust out to <paramref name="halo"/>
        /// (0: none).</summary>
        private static Color Crater(float u, float v, float core, float rim, float halo, Color rimColor, float sharp)
        {
            float r = MathF.Sqrt(u * u + v * v);
            float ang = MathF.Atan2(v, u);
            float n = Perlin(MathF.Cos(ang) * 2.2f + 4f, MathF.Sin(ang) * 2.2f + 1f);
            float m = Perlin(u * 7f + 3f, v * 7f + 6f);
            float c = Clamp01((core + 0.05f * m - r) * 16f);
            float ring = Clamp01((rim * (0.8f + 0.4f * n) - r) * sharp) * (0.75f + 0.25f * m);
            float dust = halo > 0f ? Clamp01(1f - r / halo) * 0.28f * (0.5f + m) : 0f;
            float shade = 0.85f + 0.15f * m;
            Color col = new Color(rimColor.R * shade, rimColor.G * shade, rimColor.B * shade).Lerp(new Color(0.05f, 0.05f, 0.05f), c);
            return new Color(col.R, col.G, col.B, Clamp01(MathF.Max(c, MathF.Max(ring * 0.92f, dust))));
        }

        /// <summary>Straight cracks out of the middle: <paramref name="count"/> rays from r0 to r1, <paramref name="w"/> wide and
        /// thinner towards their tips.</summary>
        private static float Cracks(float u, float v, int count, float r0, float r1, float w, float seed)
        {
            float r = MathF.Sqrt(u * u + v * v);
            if (r < r0 || r > r1) return 0f;
            float a = 0f;
            for (int k = 0; k < count; k++)
            {
                float ang = (k + 0.35f * MathF.Sin(k * 12.9898f + seed)) / count * MathF.PI * 2f;
                float len = Mathf.Lerp(r0 + 0.25f, r1, 0.5f + 0.5f * MathF.Sin(k * 78.233f + seed));
                if (r > len) continue;
                float wob = 0.025f * MathF.Sin(r * 31f + k * 2.1f);
                float d = MathF.Abs(-MathF.Sin(ang + wob) * u + MathF.Cos(ang + wob) * v);
                if (MathF.Cos(ang) * u + MathF.Sin(ang) * v < 0f) continue;
                float width = w * (1f - (r - r0) / MathF.Max(0.01f, len - r0) * 0.7f);
                a = MathF.Max(a, Clamp01(1f - d / width));
            }
            return a;
        }

        private static Color Over(Color under, Color over)
        {
            float a = over.A + under.A * (1f - over.A);
            if (a < 1e-4f) return new Color(0f, 0f, 0f, 0f);
            float k0 = over.A / a, k1 = under.A * (1f - over.A) / a;
            return new Color(over.R * k0 + under.R * k1, over.G * k0 + under.G * k1, over.B * k0 + under.B * k1, a);
        }

        private static float Clamp01(float f) => Math.Clamp(f, 0f, 1f);

        // gradient noise in 0..1 (as Unity's Mathf.PerlinNoise), only for building the holes
        private static int[] s_perm;

        private static float Perlin(float x, float y)
        {
            if (s_perm == null)
            {
                var rng = new Random(1234);
                var p = new int[256];
                for (int i = 0; i < 256; i++) p[i] = i;
                for (int i = 255; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (p[i], p[j]) = (p[j], p[i]);
                }
                s_perm = new int[512];
                for (int i = 0; i < 512; i++) s_perm[i] = p[i & 255];
            }
            float fx = MathF.Floor(x), fy = MathF.Floor(y);
            int xi = (int)fx & 255, yi = (int)fy & 255;
            float xf = x - fx, yf = y - fy;
            float su = xf * xf * xf * (xf * (xf * 6f - 15f) + 10f), sv = yf * yf * yf * (yf * (yf * 6f - 15f) + 10f);
            int[] P = s_perm;
            float a = Grad(P[P[xi] + yi], xf, yf), b = Grad(P[P[xi + 1] + yi], xf - 1f, yf);
            float c = Grad(P[P[xi] + yi + 1], xf, yf - 1f), d = Grad(P[P[xi + 1] + yi + 1], xf - 1f, yf - 1f);
            float x1 = a + (b - a) * su, x2 = c + (d - c) * su;
            return Clamp01((x1 + (x2 - x1) * sv + 1f) * 0.5f);
        }

        private static float Grad(int h, float x, float y) => (h & 3) switch
        {
            0 => x + y,
            1 => -x + y,
            2 => x - y,
            _ => -x - y
        };
    }
}
