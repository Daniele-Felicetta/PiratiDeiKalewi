using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    /// <summary>The other islands in the sky of Pirati dei Kalewi (no engine, checked by <c>tools/desertlab</c>). They are
    /// smaller cousins of the player's own island, with the rock of <see cref="DesertIslandGen"/> shrunk, and they do not
    /// move: each is anchored where the world's seed puts it, high enough over what stands on the sand, off the way the
    /// player's island sails, with a rope down to the sand, a crew that keeps it and things to carry away.
    /// A position on an island is in its own frame: metres from its middle, x and z as the world's. The air round them (the
    /// columns that lift a wingsuit, the lines strung between them) is in DesertSkyIslands.Air.cs.</summary>
    public static partial class DesertSkyIslands
    {
        public enum Kind { Wreck, Lighthouse, Skull, Palms, Coral, Mushrooms }

        public const int Count = 5;
        /// <summary>The rope hangs this far beyond the edge, from a davit this far over the deck.</summary>
        public const float RopeOut = 1.4f, RopeTopHeight = DesertIsland.RopeTopHeight;
        /// <summary>A climber who reaches the top is put down this far inside the edge.</summary>
        public const float LandingIn = 2.4f;
        /// <summary>The least air between an island's rock and what is under it; the room kept on either side of the way of
        /// the player's island; the least distance between two islands (m).</summary>
        public const float Clearance = 12f, PathMargin = 40f, Apart = 130f;
        /// <summary>How much deeper than its plan an island's rock hangs: only shrunk, the great one's would look a slab.</summary>
        public const float Deeper = 1.25f;
        /// <summary>The most a coast bulges out or bites in, as a part of the distance from the middle: shrunk but not
        /// reshaped, from the sand the islands would look square slabs.</summary>
        public const float Ragged = 0.22f;

        public sealed class Isle
        {
            public int index;
            public Kind kind;
            public string name;
            public float x, z, floor;
            /// <summary>The size of the player's island in plan this one is shrunk to.</summary>
            public float scale;
            /// <summary>The seed of its rock.</summary>
            public int seed;
            /// <summary>The height of the sand under the foot of its rope.</summary>
            public float ground;
            /// <summary>From its middle towards the rope (a unit), and from its middle to its edge that way (m).</summary>
            public float outX, outZ, edge;

            public float HalfX => (DesertIsland.PlateauX1 - DesertIsland.PlateauX0) * 0.5f * scale;
            public float HalfZ => (DesertIsland.PlateauZ1 - DesertIsland.PlateauZ0) * 0.5f * scale;
            /// <summary>No part of its deck is farther than this from the middle, east or north.</summary>
            public float ReachX => HalfX * (1f + Ragged) + 1f;
            public float ReachZ => HalfZ * (1f + Ragged) + 1f;
            /// <summary>How far under its deck the rock reaches (m).</summary>
            public float Deep => DesertIsland.Thickness * scale * Deeper;
            public float RopeX => x + outX * (edge + RopeOut);
            public float RopeZ => z + outZ * (edge + RopeOut);
            /// <summary>The length of the rope, from its davit to just over the sand.</summary>
            public float RopeLength => floor + RopeTopHeight - DesertIsland.RopeBottom(ground);
        }

        // what each island is meant to be: the bearing from the start (0 north, 90 east), how far, how high, how big.
        // The wreck is low and near: a captain can glide to it from home. The two growths are the ones he did not choose.
        static readonly (float bearing, float far, float floor, float scale)[] Plans =
        {
            (270f, 188f, 104f, 0.36f),      // the wreck
            (15f, 330f, 172f, 0.30f),       // the lighthouse
            (92f, 300f, 140f, 0.34f),       // a growth
            (226f, 345f, 188f, 0.34f),      // the other
            (320f, 440f, 205f, 0.42f)       // the skull
        };

        static readonly float[] Turns = { 0f, 7f, -7f, 14f, -14f, 21f, -21f, 30f, -30f, 40f, -40f };
        static readonly float[] Farther = { 0f, 30f, -20f, 60f, 100f };
        // the wider search of the last stage: the same bearings first, then well away from the plan
        static readonly float[] WideTurns = { 0f, 7f, -7f, 14f, -14f, 21f, -21f, 30f, -30f, 40f, -40f, 55f, -55f, 70f, -70f, 90f, -90f };
        static readonly float[] WideFarther = { 0f, 30f, -20f, 60f, 100f, 150f, 220f };

        /// <summary>The islands of a world, for a captain whose own island grows <paramref name="growth"/> (0 palms, 1 coral,
        /// 2 mushrooms). The world's seed must already be the one of <see cref="DesertWorld"/>.</summary>
        public static Isle[] Place(int worldSeed, int growth)
        {
            var kinds = new List<Kind> { Kind.Palms, Kind.Coral, Kind.Mushrooms };
            kinds.RemoveAt(Math.Max(0, Math.Min(2, growth)));
            Kind[] order = { Kind.Wreck, Kind.Lighthouse, kinds[0], kinds[1], Kind.Skull };

            var placed = new List<Isle>(Count);
            var near = new List<Site>(16);
            for (int k = 0; k < Count; k++)
            {
                var (bearing, far, floor, scale) = Plans[k];
                var isle = new Isle { index = k, kind = order[k], name = Name(order[k]), scale = scale, seed = worldSeed * 31 + 977 * (k + 1) };
                if (!Settle(isle, bearing, far, floor, placed, near, Turns, Farther))
                {
                    // a world with tall things all round: higher up there is always room above, but the rope's foot and the other
                    // islands do not care about height, so look wider (more bearings, farther out) before giving up
                    if (!Settle(isle, bearing, far, floor + 45f, placed, near, Turns, Farther)
                        && !Settle(isle, bearing, far, floor + 45f, placed, near, WideTurns, WideFarther)
                        && !Settle(isle, bearing, far, floor + 90f, placed, near, WideTurns, WideFarther))
                        Put(isle, bearing, far, floor + 90f);        // the last resort: nothing is checked
                }
                placed.Add(isle);
            }
            return placed.ToArray();
        }

        static bool Settle(Isle isle, float bearing, float far, float floor, List<Isle> placed, List<Site> near, float[] turns, float[] farther)
        {
            foreach (float more in farther)
                foreach (float turn in turns)
                {
                    Put(isle, bearing + turn, far + more, floor);
                    if (Clear(isle, placed, near)) return true;
                }
            return false;
        }

        static void Put(Isle i, float bearing, float far, float floor)
        {
            float a = bearing * (float)Math.PI / 180f;
            i.x = (float)Math.Sin(a) * far;
            i.z = (float)Math.Cos(a) * far;
            i.floor = floor;
            // the rope hangs on the side that looks back to where the captain started
            i.outX = -(float)Math.Sin(a);
            i.outZ = -(float)Math.Cos(a);
            float lo = 0f, hi = i.HalfX + i.HalfZ;
            for (int n = 0; n < 30; n++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Inside(i, i.outX * mid, i.outZ * mid) >= 0f) lo = mid; else hi = mid;
            }
            i.edge = lo;
            i.ground = DesertWorld.Height(i.RopeX, i.RopeZ);
        }

        /// <summary>Is it off the way of the player's island, away from the others, high over the sand and with the foot of
        /// its rope on dry ground that one can walk to?</summary>
        static bool Clear(Isle i, List<Isle> others, List<Site> near)
        {
            if (OnTheWay(i)) return false;
            foreach (Isle o in others)
                if ((o.x - i.x) * (o.x - i.x) + (o.z - i.z) * (o.z - i.z) < Apart * Apart) return false;
            for (float lx = -i.ReachX; lx <= i.ReachX; lx += 6f)
                for (float lz = -i.ReachZ; lz <= i.ReachZ; lz += 6f)
                    if (i.floor - i.Deep - TopUnder(i.x + lx, i.z + lz, near) < Clearance) return false;
            DesertWorld.SitesNear(i.RopeX, i.RopeZ, 7f, near);
            return near.Count == 0 && !DesertWorld.LakeAt(i.RopeX, i.RopeZ, out _, out _);
        }

        /// <summary>The highest thing at a point: the sand, or the top of what stands there.</summary>
        public static float TopUnder(float x, float z, List<Site> near)
        {
            float top = DesertWorld.Height(x, z);
            DesertWorld.SitesNear(x, z, 0f, near);
            foreach (Site s in near) top = Math.Max(top, s.padY + (s.IsTower ? s.Height : 12f) + 5f);
            return top;
        }

        /// <summary>Would the player's island, sailing south from where it starts, come near it?</summary>
        public static bool OnTheWay(Isle i) =>
            i.z - i.ReachZ < DesertIsland.PlateauZ1 + PathMargin
            && i.x + i.ReachX > DesertIsland.PlateauX0 - PathMargin && i.x - i.ReachX < DesertIsland.PlateauX1 + PathMargin;

        public static string Name(Kind kind) => kind switch
        {
            Kind.Wreck => "Isola del Relitto",
            Kind.Lighthouse => "Isola del Faro",
            Kind.Skull => "Isola del Teschio",
            Kind.Palms => "Atollo delle Palme",
            Kind.Coral => "Scogliera di Corallo",
            _ => "Bosco dei Funghi"
        };

        // ------------------------------------------------------------------ the deck

        /// <summary>How the coast bulges or bites in towards a point, as a factor of its distance from the middle. Round the
        /// jetty it stays as it was: the davit needs sound rock.</summary>
        public static float Coast(Isle i, float lx, float lz)
        {
            float far = (float)Math.Sqrt(lx * lx + lz * lz);
            if (far < 0.01f) return 1f;
            float c = lx / far, s = lz / far;
            float broad = DesertNoise.Fbm(c * 1.7f + 11f, s * 1.7f - 5f, i.seed + 21, 3) - 0.5f;
            float fine = DesertNoise.Fbm(c * 4.5f - 3f, s * 4.5f + 17f, i.seed + 22, 2) - 0.5f;
            float bite = Math.Max(-Ragged, Math.Min(Ragged, broad * 0.8f + fine * 0.34f));
            return 1f + bite * (1f - DesertNoise.Smooth(0.88f, 0.975f, c * i.outX + s * i.outZ));
        }

        /// <summary>How far inside the edge of the deck a point of the island is (m; negative outside).</summary>
        public static float Inside(Isle i, float lx, float lz)
        {
            float size = i.scale * Coast(i, lx, lz);
            return -DesertIsland.RoundedBox(DesertIsland.PlateauCentreX + lx / size, DesertIsland.PlateauCentreZ + lz / size) * size;
        }

        /// <summary>A point along the line from the rope's side (+1 its edge) to the far side (-1), and across it (m).</summary>
        public static void At(Isle i, float along, float across, out float lx, out float lz)
        {
            lx = i.outX * i.edge * along - i.outZ * across;
            lz = i.outZ * i.edge * along + i.outX * across;
        }

        /// <summary>Where a climber is put down.</summary>
        public static void Landing(Isle i, out float lx, out float lz)
        {
            lx = i.outX * (i.edge - LandingIn);
            lz = i.outZ * (i.edge - LandingIn);
        }

        /// <summary>The middle of the crew's camp, a little past the middle of the deck.</summary>
        public static void Camp(Isle i, out float lx, out float lz) => At(i, -0.12f, 0f, out lx, out lz);

        /// <summary>The thing the island is known by, on the far side.</summary>
        public static void Landmark(Isle i, out float lx, out float lz) => At(i, -0.56f, 0f, out lx, out lz);

        /// <summary>Where the weapon chest stands: before the landmark, to one side.</summary>
        public static void Chest(Isle i, out float lx, out float lz) => At(i, -0.26f, i.HalfX * 0.34f, out lx, out lz);

        /// <summary>The trees of a growth (and none elsewhere): near the rim, leaving the way from the rope open, and the masts
        /// and posts of the island's <paramref name="lines"/> if they are given.</summary>
        public static List<(float x, float z)> Trees(Isle i, Line[] lines = null)
        {
            var trees = new List<(float, float)>();
            if (i.kind != Kind.Palms && i.kind != Kind.Coral && i.kind != Kind.Mushrooms) return trees;
            Landing(i, out float landX, out float landZ);
            Chest(i, out float chestX, out float chestZ);
            for (int n = 0; n < 22 && trees.Count < 14; n++)
            {
                float a = n * 2.399963f + DesertNoise.Hash01(n, 3, i.seed);
                float inset = 2.6f + DesertNoise.Hash01(n, 5, i.seed) * 2.2f;
                float cx = (float)Math.Cos(a), cz = (float)Math.Sin(a);
                float lo = 0f, hi = i.HalfX + i.HalfZ;
                for (int k = 0; k < 24; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (Inside(i, cx * mid, cz * mid) >= inset) lo = mid; else hi = mid;
                }
                float x = cx * lo, z = cz * lo;
                if (Dist(x, z, landX, landZ) < 6.5f || Dist(x, z, chestX, chestZ) < 3.5f || NearAnchor(i, lines, x, z, 4.5f)) continue;
                if (trees.Exists(t => Dist(x, z, t.Item1, t.Item2) < 3.2f)) continue;
                trees.Add((x, z));
            }
            return trees;
        }

        static float Dist(float x0, float z0, float x1, float z1) => (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));

        // ------------------------------------------------------------------ who keeps it and what is there

        public readonly struct Hand
        {
            public readonly string kind, title;
            public readonly float x, z, health;
            public Hand(string kind, float x, float z, float health, string title) { this.kind = kind; this.x = x; this.z = z; this.health = health; this.title = title; }
        }

        static (string[] crew, float health, string captain) Company(Kind kind) => kind switch
        {
            Kind.Wreck => (new[] { "Appestato", "Monaco", "Appestato", "Monaco" }, 1f, null),
            Kind.Lighthouse => (new[] { "Soldato", "Soldato", "Infermiere", "Soldato" }, 1.1f, null),
            Kind.Skull => (new[] { "Abate", "Predone", "Monaco", "Predone", "Monaco", "Flagellante" }, 1.3f, "Il Capitano senza porto"),
            Kind.Palms => (new[] { "Monaco", "Monaco", "Predone", "Monaco" }, 1.05f, null),
            Kind.Coral => (new[] { "Flagellante", "Predone", "Flagellante", "Monaco" }, 1.1f, null),
            _ => (new[] { "Appestato", "Appestato", "Statua", "Appestato" }, 1.1f, null)
        };

        /// <summary>The crew, standing round the camp, none of them where a climber arrives. The first is the captain, if the
        /// island has one.</summary>
        public static Hand[] Crew(Isle i)
        {
            var (crew, health, captain) = Company(i.kind);
            Camp(i, out float campX, out float campZ);
            Landing(i, out float landX, out float landZ);
            var hands = new Hand[crew.Length];
            for (int n = 0; n < crew.Length; n++)
            {
                float a = n * (float)Math.PI * 2f / crew.Length + DesertNoise.Hash01(n, 11, i.seed);
                float r = 4.6f + DesertNoise.Hash01(n, 13, i.seed) * 2.4f;
                float x = campX, z = campZ;
                for (; r > 0.5f; r -= 0.5f)
                {
                    x = campX + (float)Math.Cos(a) * r;
                    z = campZ + (float)Math.Sin(a) * r;
                    if (Inside(i, x, z) >= 3f && Dist(x, z, landX, landZ) >= 9f) break;
                }
                hands[n] = new Hand(crew[n], x, z, health, n == 0 ? captain : null);
            }
            return hands;
        }

        /// <summary>What lies about the island to be carried to the cathedral's stores (the resources' ids).</summary>
        public static (string id, int amount)[] Hold(Kind kind) => kind switch
        {
            Kind.Wreck => new[] { ("legno", 8), ("acciaio", 6), ("brace", 1) },
            Kind.Lighthouse => new[] { ("brace", 3), ("acciaio", 6) },
            Kind.Skull => new[] { ("brace", 3), ("cuori", 3), ("sangue", 3), ("gemme", 1) },
            Kind.Palms => new[] { ("legno", 10), ("sangue", 2) },
            Kind.Coral => new[] { ("acciaio", 7), ("cuori", 2) },
            _ => new[] { ("legno", 7), ("sangue", 1), ("cuori", 1) }
        };

        /// <summary>The coins of its coffer.</summary>
        public static int Coins(Kind kind) => kind == Kind.Skull ? 150 : kind == Kind.Lighthouse ? 60 : kind == Kind.Wreck ? 40 : 25;

        /// <summary>The least grade of the weapon its chest gives.</summary>
        public static int ChestGrade(Kind kind) => kind == Kind.Skull ? 4 : kind == Kind.Lighthouse ? 3 : 2;

        // ------------------------------------------------------------------ the ground

        public const float TexelsPerMetre = 2f;
        public static int ZoneWidth(Isle i) => (int)Math.Ceiling(i.ReachX * 2f * TexelsPerMetre);
        public static int ZoneHeight(Isle i) => (int)Math.Ceiling(i.ReachZ * 2f * TexelsPerMetre);

        /// <summary>The ground of the deck for the deck's shader, four bytes a texel (paving, trodden earth, bare rock, grass),
        /// row by row from (-ReachX, -ReachZ): rock round the rim, a path from the rope to the camp, grass elsewhere.</summary>
        public static byte[] Zone(Isle i)
        {
            int w = ZoneWidth(i), h = ZoneHeight(i);
            var map = new byte[w * h * 4];
            Camp(i, out float campX, out float campZ);
            Landing(i, out float landX, out float landZ);
            float green = i.kind == Kind.Skull ? 0.25f : i.kind == Kind.Lighthouse ? 0.55f : i.kind == Kind.Wreck ? 0.6f : 0.95f;
            for (int row = 0; row < h; row++)
                for (int col = 0; col < w; col++)
                {
                    float x = -i.ReachX + (col + 0.5f) / TexelsPerMetre, z = -i.ReachZ + (row + 0.5f) / TexelsPerMetre;
                    float inset = Inside(i, x, z);
                    float rock = 1f - DesertNoise.Smooth(0.8f, 2.8f, inset);
                    rock = Math.Max(rock, DesertNoise.Smooth(0.62f, 0.76f, DesertNoise.Fbm(x * 0.16f + 3f, z * 0.16f - 7f, i.seed + 3, 3)));
                    float path = 1f - DesertNoise.Smooth(0.7f, 1.7f, FromSegment(x, z, landX, landZ, campX, campZ));
                    float camp = 1f - DesertNoise.Smooth(3.2f, 5.4f, Dist(x, z, campX, campZ));
                    float trod = Math.Max(path, camp);
                    float grass = green * (1f - trod) * (1f - rock) * DesertNoise.Smooth(0.25f, 0.55f, DesertNoise.Fbm(x * 0.21f - 9f, z * 0.21f + 4f, i.seed + 8, 3) + green * 0.2f);
                    int at = (row * w + col) * 4;
                    map[at + 1] = (byte)(255f * trod * (1f - rock));
                    map[at + 2] = (byte)(255f * rock);
                    map[at + 3] = (byte)(255f * grass);
                }
            return map;
        }

        static float FromSegment(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az, len2 = dx * dx + dz * dz;
            float t = len2 > 1e-6f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / len2)) : 0f;
            return Dist(x, z, ax + dx * t, az + dz * t);
        }
    }
}
