using System;
using System.Collections.Generic;
using PryingEyes.Proc;

namespace PryingEyes.Deserto
{
    /// <summary>The ground of the flying island and what lies on it besides the cathedral and the machines (no Unity, checked by <c>tools/desertlab</c>): where the deck is paved with old
    /// flagstones, where feet, tyres and wheels have trodden the earth into ways (the runway among them), where the bare rock shows near the edge and where dry grass grows; and the places
    /// of the stones, the tufts, the bushes, the dead trees and the old graveyard west of the church. The island used to be one regular grid of slabs from edge to edge, empty and with a ruled
    /// outline: it read as a model on a table. Everything is in the island frame (metres, x east, z north, the church floor at y = 0) and comes from the seed of the world.</summary>
    public static class DesertIslandScenery
    {
        // ------------------------------------------------------------------ the map of the ground
        /// <summary>The rectangle of the island frame that the map of the ground covers (the plateau with a margin) and how fine it is.</summary>
        public const float MapX0 = -36f, MapZ0 = -36f, MapX1 = 84f, MapZ1 = 106f, TexelsPerMetre = 2f;
        public static int MapWidth => (int)Math.Round((MapX1 - MapX0) * TexelsPerMetre);
        public static int MapHeight => (int)Math.Round((MapZ1 - MapZ0) * TexelsPerMetre);

        /// <summary>What the deck is made of at a point, each 0..1: old flagstones, earth trodden hard (a way, an apron, the runway), bare rock, dry grass. What is none of them is dry earth with gravel.</summary>
        public struct Ground { public float paving, trod, rock, grass; }

        /// <summary>The ways trodden over the deck, as segments with half their width: from the forecourt to the hangar, to the graveyard west of the church, round its north to the lift, and along the
        /// east strip from the hangar to the lift and to the slide. (The runway is a way too, and wider: <see cref="TrodDistance"/>.)</summary>
        public static readonly (float ax, float az, float bx, float bz, float half)[] Ways =
        {
            (38f, -13f, 46f, -6f, 1.7f), (46f, -6f, 55f, -1f, 1.8f), (55f, -1f, 59f, 5f, 2.0f),
            (1f, 8f, -8f, 11f, 1.3f), (-8f, 11f, -15.5f, 21f, 1.3f), (-15.5f, 21f, -16f, 46f, 1.2f), (-16f, 46f, -15f, 61f, 1.0f),
            (-3f, -17f, -13f, -9f, 1.2f), (-13f, -9f, -15.5f, 7f, 1.2f), (-15.5f, 7f, -15.5f, 21f, 1.2f),
            (7f, 65f, 4f, 73f, 1.1f), (4f, 73f, -8f, 79f, 1.1f), (-8f, 79f, -15f, 61f, 0.9f),
            (4f, 73f, 22f, 82f, 1.2f), (22f, 82f, 40f, 79f, 1.2f), (40f, 79f, 53f, 74f, 1.3f), (53f, 74f, 76f, 75.5f, 1.7f),
            (61f, 14f, 63.5f, 36f, 1.9f), (63.5f, 36f, 65f, 62f, 1.6f), (65f, 62f, 71f, 74.5f, 1.6f),
            (65f, 53f, 76.5f, 59.5f, 1.5f),
        };

        static float[] church;          // x0, z0, x1, z1 of every room of the cathedral (m)
        static float[] Church()
        {
            if (church != null) return church;
            var plan = HubPlan.Build(null, true);
            var c = new float[plan.rooms.Count * 4];
            for (int i = 0; i < plan.rooms.Count; i++)
            {
                var r = plan.rooms[i];
                c[i * 4] = r.x0 * 0.1f; c[i * 4 + 1] = r.z0 * 0.1f; c[i * 4 + 2] = r.x1 * 0.1f; c[i * 4 + 3] = r.z1 * 0.1f;
            }
            return church = c;
        }

        /// <summary>The signed distance (m, negative inside) from a rectangle with rounded corners of radius <paramref name="round"/>.</summary>
        public static float Box(float x, float z, float x0, float z0, float x1, float z1, float round = 0f)
        {
            float hx = (x1 - x0) * 0.5f - round, hz = (z1 - z0) * 0.5f - round;
            float qx = Math.Abs(x - (x0 + x1) * 0.5f) - hx, qz = Math.Abs(z - (z0 + z1) * 0.5f) - hz;
            float ox = Math.Max(qx, 0f), oz = Math.Max(qz, 0f);
            return (float)Math.Sqrt(ox * ox + oz * oz) + Math.Min(Math.Max(qx, qz), 0f) - round;
        }

        /// <summary>The distance from the walls of the cathedral and of its churchyard (m, negative inside a room).</summary>
        public static float ChurchDistance(float x, float z)
        {
            var c = Church();
            float d = float.MaxValue;
            for (int i = 0; i < c.Length; i += 4) d = Math.Min(d, Box(x, z, c[i], c[i + 1], c[i + 2], c[i + 3]));
            return d;
        }

        /// <summary>The distance from the old paving (m, negative on it): a terrace round the cathedral, the forecourt with the bell, the quay along the cleats of the men's ropes and the mouth of the
        /// jetty, the floor of the shelters of the hangar, the strip along the rail of the lift, and the heads of the lift and of the slide.</summary>
        public static float PavedDistance(float x, float z)
        {
            float d = ChurchDistance(x, z) - 2.4f;
            d = Math.Min(d, Box(x, z, -3.5f, -29.5f, 39f, 0.5f, 4f));          // the forecourt
            d = Math.Min(d, Box(x, z, -11.5f, -34.8f, 47.5f, -29f, 1.5f));     // the quay of the cleats, to its chipped lip
            d = Math.Min(d, Box(x, z, 15.2f, -35.5f, 20.8f, -28f, 0.5f));       // the mouth of the jetty
            d = Math.Min(d, Box(x, z, 48.2f, 6f, 68.1f, 13.8f, 1.2f));          // the floor of the hangar
            d = Math.Min(d, Box(x, z, 48.2f, 13f, 68.1f, 34.4f, 1.5f));         // and of its other shelters (split screen)
            d = Math.Min(d, Box(x, z, DesertLift.ApronX0, DesertLift.RailZ0 - 4.5f, DesertIsland.PlateauX1 + 1f, DesertLift.RailZ1 + 4.5f, 0.6f));          // along the rail of the lift
            d = Math.Min(d, Box(x, z, 75f, 69f, 82f, 81.5f, 1.5f));             // the head of the lift
            d = Math.Min(d, Box(x, z, 75.5f, 53.5f, 82f, 66.5f, 1.5f));         // the head of the slide
            return d;
        }

        static float Segment(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float t = DesertNoise.Clamp01(((x - ax) * dx + (z - az) * dz) / Math.Max(1e-4f, dx * dx + dz * dz));
            float px = x - ax - dx * t, pz = z - az - dz * t;
            return (float)Math.Sqrt(px * px + pz * pz);
        }

        /// <summary>The distance from the trodden earth (m, negative on it): the ways, the apron south of the hangar and its other rows, and the runway.</summary>
        public static float TrodDistance(float x, float z)
        {
            float d = float.MaxValue;
            foreach (var w in Ways) d = Math.Min(d, Segment(x, z, w.ax, w.az, w.bx, w.bz) - w.half);
            d = Math.Min(d, Box(x, z, 47.8f, -4f, 67.6f, 8f, 3f));              // where the bikes come out of the hangar
            d = Math.Min(d, Box(x, z, 48.4f, 13f, 67.8f, 34.6f, 2.5f));          // the other shelters (split screen) and their lanes
            d = Math.Min(d, Box(x, z, DesertIslandYard.RunwayX - DesertIslandYard.RunwayHalfWidth, -40f, DesertIslandYard.RunwayX + DesertIslandYard.RunwayHalfWidth, DesertIslandYard.RunwayNorthZ + 1.5f, 3f));
            return d;
        }

        /// <summary>The ground of the deck at a point.</summary>
        public static Ground At(float x, float z, int seed)
        {
            float wear = DesertNoise.Fbm(x * 0.45f + 3f, z * 0.45f - 11f, seed + 401, 3) - 0.5f;          // chips and holes a metre or two across
            float big = DesertNoise.Fbm(x * 0.12f - 7f, z * 0.12f + 5f, seed + 403, 3) - 0.5f;           // the ragged line of a border
            float pd = PavedDistance(x, z);
            float paving = DesertNoise.Smooth(0.7f, -0.7f, pd + wear * 2.6f + big * 2.8f);
            float trod = DesertNoise.Smooth(0.9f, -0.5f, TrodDistance(x, z) + wear * 1.4f + big * 1.2f) * (1f - paving);
            float depth = DesertIslandYard.EdgeDepth(x, z);
            float rock = DesertNoise.Smooth(7.5f, 2.2f, depth + big * 9f + wear * 2f) * (1f - paving) * (1f - 0.75f * trod);
            float west = x < -2f || z > 68f ? 0.05f : 0f;          // the old graveyard and the north of the church were gardens once
            float grass = DesertNoise.Smooth(0.50f, 0.66f, DesertNoise.Fbm(x * 0.105f + 21f, z * 0.105f + 8f, seed + 407, 4) + west + wear * 0.08f)
                * (1f - paving) * (1f - trod) * (1f - 0.8f * rock);
            return new Ground { paving = paving, trod = trod, rock = rock, grass = grass };
        }

        /// <summary>The map of the ground as bytes, four to a texel (paving, trodden, rock, grass), row by row from (<see cref="MapX0"/>, <see cref="MapZ0"/>): the texture of the deck's shader.</summary>
        public static byte[] Map(int seed)
        {
            int w = MapWidth, h = MapHeight;
            var bytes = new byte[w * h * 4];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    var g = At(MapX0 + (i + 0.5f) / TexelsPerMetre, MapZ0 + (j + 0.5f) / TexelsPerMetre, seed);
                    int o = (j * w + i) * 4;
                    bytes[o] = (byte)(g.paving * 255f + 0.5f); bytes[o + 1] = (byte)(g.trod * 255f + 0.5f); bytes[o + 2] = (byte)(g.rock * 255f + 0.5f); bytes[o + 3] = (byte)(g.grass * 255f + 0.5f);
                }
            return bytes;
        }

        // ------------------------------------------------------------------ what lies on it
        public enum Kind { Tuft, Pebbles, Stone, StoneDark, Boulder, BoulderRed, Bush, DeadTree, Headstone, Cross, BrokenColumn, Sarcophagus, Statue, Cairn }

        /// <summary>One thing on the deck: what, where (island frame, y of its foot), turned how (degrees), how big, leaning how far (degrees) and how light (0.8..1.2 of its colour).</summary>
        public struct Piece { public Kind kind; public float x, y, z, yaw, scale, tilt, tone; }

        /// <summary>A kind with a collider: one walks round it.</summary>
        public static bool Solid(Kind k) => k >= Kind.Stone && k != Kind.Bush;

        /// <summary>How far a piece reaches from its middle, at scale 1 (m): the size of the meshes of the game (PropMeshes) and of the props of the church.</summary>
        public static float Reach(Kind k)
        {
            switch (k)
            {
                case Kind.Tuft: return 0.35f;
                case Kind.Pebbles: return 0.65f;
                case Kind.Stone: case Kind.StoneDark: return 0.8f;
                case Kind.Boulder: case Kind.BoulderRed: return 1.55f;
                case Kind.Bush: return 0.7f;
                case Kind.DeadTree: return 0.6f;          // the trunk and the roots; the branches are up in the air
                case Kind.Headstone: case Kind.Cross: return 0.45f;
                case Kind.BrokenColumn: return 0.5f;
                case Kind.Sarcophagus: return 1.25f;
                case Kind.Statue: return 0.6f;
                default: return 0.5f;
            }
        }

        /// <summary>Is the point on something that must stay clear: the cathedral, the forecourt with the bell and the lever, the quay of the cleats and the mouth of the jetty, the hangar with the lanes of
        /// its bikes, the runway, the heads of the lift and of the slide, a way, or the place where one is born? 'margin' m round each of them.</summary>
        public static bool KeepClear(float x, float z, float margin)
        {
            if (ChurchDistance(x, z) < margin) return true;
            if (Box(x, z, -4f, -30f, 40f, 1f) < margin) return true;
            if (Box(x, z, -12.5f, -34.5f, 48.5f, -28.5f) < margin) return true;
            if (Box(x, z, 47.5f, -5f, 68.5f, 35f) < margin) return true;
            if (Box(x, z, DesertIslandYard.RunwayX - 5f, -36f, DesertIslandYard.RunwayX + 5f, DesertIslandYard.RunwayNorthZ + 4f) < margin) return true;
            if (Box(x, z, 70f, 50f, 82f, 86f) < margin) return true;
            float dx = x - DesertIsland.SpawnX, dz = z - DesertIsland.SpawnZ;
            if (dx * dx + dz * dz < (4f + margin) * (4f + margin)) return true;
            foreach (var w in Ways) if (Segment(x, z, w.ax, w.az, w.bx, w.bz) - w.half < margin) return true;
            return false;
        }

        /// <summary>The old graveyard: its rows run north and south beside the way that passes west of the church.</summary>
        static readonly float[] GraveRows = { -8.5f, -12f, -19.5f, -23f, -26.5f };
        public const float GraveZ0 = 24f, GraveZ1 = 58f;

        /// <summary>Everything that lies on the deck.</summary>
        public static List<Piece> Scatter(int seed)
        {
            var list = new List<Piece>(1600);
            var solid = new List<(float x, float z, float r)>();
            int s = seed + 421;
            float H(int a, int b) => DesertNoise.Hash01(a, b, s);
            void Add(Kind kind, float x, float z, float y, float yaw, float scale, float tilt, float tone)
            {
                list.Add(new Piece { kind = kind, x = x, y = y, z = z, yaw = yaw, scale = scale, tilt = tilt, tone = tone });
                if (Solid(kind)) solid.Add((x, z, Reach(kind) * scale));
            }
            bool Free(float x, float z, float r)
            {
                foreach (var p in solid) if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < (p.r + r) * (p.r + r)) return false;
                return true;
            }
            bool Fits(float x, float z, float r) => DesertIslandYard.EdgeDepth(x, z) >= r * 0.5f && !KeepClear(x, z, r + 0.3f) && Free(x, z, r + 0.15f);
            float deck = DesertIsland.DeckY;

            // ---- the graveyard: headstones that lean, crosses, a few tombs and broken columns, two statues
            Add(Kind.Statue, -11f, 20.5f, deck, 90f, 1f, 0f, 1f);
            Add(Kind.Statue, -23f, 62.5f, deck, 140f, 0.92f, 0f, 0.9f);
            int n = 0;
            for (int row = 0; row < GraveRows.Length; row++)
                for (float z = GraveZ0 + (row % 2) * 1.4f; z <= GraveZ1; z += 3.3f, n++)
                {
                    float h = H(n, 11), x = GraveRows[row] + (H(n, 12) - 0.5f) * 0.7f, gz = z + (H(n, 13) - 0.5f) * 0.9f;
                    if (h < 0.16f) continue;                                     // a grave that is gone
                    Kind kind = h < 0.66f ? Kind.Headstone : h < 0.84f ? Kind.Cross : h < 0.93f ? Kind.BrokenColumn : Kind.Sarcophagus;
                    float yaw = 90f + (H(n, 14) - 0.5f) * 16f, tilt = (H(n, 15) - 0.5f) * (H(n, 16) < 0.2f ? 34f : 11f);
                    float scale = kind == Kind.Sarcophagus ? 0.78f : 0.82f + 0.4f * H(n, 17);
                    if (kind == Kind.Sarcophagus) { yaw = (H(n, 14) - 0.5f) * 10f; tilt = 0f; }
                    if (!Fits(x, gz, Reach(kind) * scale)) continue;
                    Add(kind, x, gz, deck, yaw, scale, tilt, 0.82f + 0.3f * H(n, 18));
                }

            // ---- the dead trees
            var trees = new (float x, float z, float k)[] { (-27f, 29f, 1.05f), (-24f, 55f, 0.85f), (-6.5f, 67f, 0.9f), (-28f, 9f, 0.8f), (9f, 91f, 1.15f), (31f, 93f, 0.8f), (-18f, 86f, 1.0f), (51f, 87f, 0.9f), (56f, 49f, 0.75f), (-22f, -20f, 0.9f), (43f, 12f, 0.7f) };
            for (int i = 0; i < trees.Length; i++)
            {
                var (x, z, k) = trees[i];
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    float ax = x + (attempt == 0 ? 0f : (H(i, 30 + attempt) - 0.5f) * 6f), az = z + (attempt == 0 ? 0f : (H(i, 50 + attempt) - 0.5f) * 6f);
                    if (!Fits(ax, az, 0.8f * k)) continue;
                    Add(Kind.DeadTree, ax, az, deck - 0.05f, H(i, 3) * 360f, k, (H(i, 4) - 0.5f) * 6f, 0.9f + 0.2f * H(i, 5));
                    break;
                }
            }

            // ---- the boulders of the rim: they sit over the edge and some jut out beyond it, so that the outline of the island is not a ruled line; their inner side stays within the margin where the bikes stop
            for (int i = 0, made = 0; i < 700 && made < 56; i++)
            {
                float theta = H(i, 61) * 2f * (float)Math.PI;
                float edge = DesertIslandGen.EdgeRadius(theta), depth = -0.15f + 0.6f * H(i, 62);
                float x = DesertIsland.PlateauCentreX + (float)Math.Cos(theta) * (edge - depth), z = DesertIsland.PlateauCentreZ + (float)Math.Sin(theta) * (edge - depth);
                float scale = Math.Min(0.32f + 0.55f * H(i, 63) * H(i, 63), (1.32f - depth) / Reach(Kind.Boulder));
                float r = Reach(Kind.Boulder) * scale;
                if (RimTaken(x, z, r) || KeepClear(x, z, r * 0.4f) || !Free(x, z, r * 0.7f)) continue;
                Add(H(i, 64) < 0.75f ? Kind.Boulder : Kind.BoulderRed, x, z, deck - (0.18f + 0.35f * H(i, 65)) * scale, H(i, 66) * 360f, scale, (H(i, 67) - 0.5f) * 20f, 0.8f + 0.25f * H(i, 68));
                made++;
            }
            // a few great stones inland, in the north and the west
            var great = new (float x, float z, float k)[] { (-28f, 76f, 0.75f), (-21f, 94f, 0.6f), (44f, 96f, 0.7f), (62f, 90f, 0.55f), (-29f, -6f, 0.6f), (2f, 96f, 0.45f), (-11f, 73f, 0.4f) };
            for (int i = 0; i < great.Length; i++)
                if (Fits(great[i].x, great[i].z, Reach(Kind.Boulder) * great[i].k))
                    Add(Kind.Boulder, great[i].x, great[i].z, deck - 0.3f * great[i].k, H(i, 71) * 360f, great[i].k, (H(i, 72) - 0.5f) * 14f, 0.9f);
            Add(Kind.Cairn, -29.5f, 44f, deck, 20f, 0.9f, 0f, 1f);

            // ---- broken stones wedged along the very lip, some half over it, in clumps with bare stretches between: seen from anywhere on the deck the edge is torn, not ruled
            const int Lip = 460;
            for (int i = 0; i < Lip; i++)
            {
                float theta = (i + 0.8f * H(i, 101)) / Lip * 2f * (float)Math.PI, c = (float)Math.Cos(theta), sn = (float)Math.Sin(theta);
                if (H(i, 102) > (DesertNoise.Fbm(c * 17f + 3f, sn * 17f - 9f, s + 5, 2) - 0.36f) * 3.4f) continue;
                float edge = DesertIslandGen.EdgeRadius(theta), depth = -0.12f + 0.55f * H(i, 103);
                float x = DesertIsland.PlateauCentreX + c * (edge - depth), z = DesertIsland.PlateauCentreZ + sn * (edge - depth);
                float scale = 0.18f + 0.42f * H(i, 104) * H(i, 104), r = Reach(Kind.Stone) * scale;
                if (RimTaken(x, z, r) || KeepClear(x, z, r) || InAFall(x, z, r, seed) || !Free(x, z, r * 0.4f)) continue;
                Add(H(i, 105) < 0.55f ? Kind.Stone : Kind.StoneDark, x, z, deck - (0.1f + 0.2f * H(i, 106)) * scale - Math.Max(0f, -depth), H(i, 107) * 360f, scale, (H(i, 108) - 0.5f) * 30f, 0.75f + 0.35f * H(i, 109));
            }

            // ---- stones on the bare rock and here and there on the earth
            for (int i = 0; i < 2600; i++)
            {
                float x = DesertIsland.PlateauX0 + H(i, 81) * (DesertIsland.PlateauX1 - DesertIsland.PlateauX0), z = DesertIsland.PlateauZ0 + H(i, 82) * (DesertIsland.PlateauZ1 - DesertIsland.PlateauZ0);
                var g = At(x, z, seed);
                float want = g.rock > 0.5f ? 0.34f : g.paving + g.trod < 0.2f ? 0.05f : 0f;
                if (H(i, 83) >= want) continue;
                float scale = 0.14f + 0.46f * H(i, 84) * H(i, 84);
                if (!Fits(x, z, Reach(Kind.Stone) * scale)) continue;
                Add(H(i, 85) < 0.6f ? Kind.Stone : Kind.StoneDark, x, z, deck - 0.12f * scale, H(i, 86) * 360f, scale, (H(i, 87) - 0.5f) * 18f, 0.8f + 0.35f * H(i, 88));
            }

            // ---- bushes where the grass is
            for (int i = 0, made = 0; i < 900 && made < 46; i++)
            {
                float x = DesertIsland.PlateauX0 + H(i, 91) * (DesertIsland.PlateauX1 - DesertIsland.PlateauX0), z = DesertIsland.PlateauZ0 + H(i, 92) * (DesertIsland.PlateauZ1 - DesertIsland.PlateauZ0);
                if (At(x, z, seed).grass < 0.45f) continue;
                float scale = 0.5f + 0.55f * H(i, 93);
                if (!Fits(x, z, Reach(Kind.Bush) * scale)) continue;
                Add(Kind.Bush, x, z, deck - 0.04f, H(i, 94) * 360f, scale, 0f, 0.8f + 0.3f * H(i, 95));
                solid.Add((x, z, Reach(Kind.Bush) * scale * 0.6f));          // not solid, but nothing grows through it
                made++;
            }

            // ---- dry tufts and pebbles on a jittered grid: thick where the grass is, a few in the cracks of the paving and along the borders of the ways
            const float step = 1.15f;
            int cols = (int)((DesertIsland.PlateauX1 - DesertIsland.PlateauX0) / step), rows = (int)((DesertIsland.PlateauZ1 - DesertIsland.PlateauZ0) / step);
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    float x = DesertIsland.PlateauX0 + (i + H(i, 1000 + j)) * step, z = DesertIsland.PlateauZ0 + (j + H(i, 2000 + j)) * step;
                    if (DesertIslandYard.EdgeDepth(x, z) < 0.12f) continue;
                    if (ChurchDistance(x, z) < 0.25f || Box(x, z, 48f, -3f, 68f, 35f) < 0f || Math.Abs(x - DesertIslandYard.RunwayX) < DesertIslandYard.RunwayHalfWidth - 0.4f && z < DesertIslandYard.RunwayNorthZ) continue;
                    if (Box(x, z, 74f, 52f, 82f, 83f) < 0f || Box(x, z, -12f, -34.5f, 48f, -29f) < 0f) continue;
                    var g = At(x, z, seed);
                    float h = H(i, 3000 + j);
                    float grass = g.grass > 0.35f ? 0.72f * g.grass : g.paving > 0.08f && g.paving < 0.6f ? 0.22f : g.trod > 0.12f && g.trod < 0.55f ? 0.12f : g.rock > 0.4f ? 0.07f : g.paving + g.trod < 0.3f ? 0.07f : 0f;
                    if (h < grass)
                    {
                        float scale = (g.grass > 0.35f ? 0.62f : 0.4f) + 0.5f * H(i, 4000 + j);
                        Add(Kind.Tuft, x, z, deck - 0.03f, H(i, 5000 + j) * 360f, scale, 0f, 0.74f + 0.4f * H(i, 6000 + j));
                        continue;
                    }
                    float pebbles = g.rock > 0.4f ? 0.12f : g.trod > 0.2f && g.trod < 0.7f ? 0.14f : g.paving + g.trod < 0.2f ? 0.035f : 0f;
                    if (h < grass + pebbles)
                        Add(Kind.Pebbles, x, z, deck - 0.02f, H(i, 5000 + j) * 360f, 0.35f + 0.55f * H(i, 4000 + j), 0f, 0.75f + 0.4f * H(i, 6000 + j));
                }
            return list;
        }

        /// <summary>The parts of the rim where nothing may stand or jut: the south edge where the ropes of the men go out (and the jetty), the whole of the straight east edge, where the platform of the lift
        /// runs and the slide leaves the rock, and the corner over which the planes leave the island.</summary>
        public static bool RimTaken(float x, float z, float r)
        {
            if (z - r < DesertIsland.PlateauZ0 + 3.5f && x + r > -13f && x - r < 49f) return true;
            if (x + r > DesertIsland.PlateauX1 - 5f && z + r > DesertLift.RailZ0 - DesertLift.Width - 3f && z - r < DesertLift.RailZ1 + DesertLift.Width + 3f) return true;
            return x + r > DesertIslandYard.RunwayX - 8f && x - r < DesertIslandYard.RunwayX + 8f && z - r < -8f;
        }

        // ------------------------------------------------------------------ what floats round it
        /// <summary>A piece of rock torn off the island that still hangs beside it: where (island frame), how big, turned how, and how it bobs (its phase and how far up and down).</summary>
        public struct Loose { public float x, y, z, scale, yaw, pitch, phase, bob; }

        public const int FloatingRocks = 34;

        /// <summary>The loose rocks round the island: off the lip and under the level of the deck, none where the ropes of the men, the climbing rope, the lift or the slide go, nor over the corner where the
        /// planes leave.</summary>
        public static List<Loose> Floating(int seed)
        {
            var list = new List<Loose>(FloatingRocks);
            int s = seed + 433;
            float H(int a, int b) => DesertNoise.Hash01(a, b, s);
            for (int i = 0; i < 600 && list.Count < FloatingRocks; i++)
            {
                float theta = H(i, 1) * 2f * (float)Math.PI, edge = DesertIslandGen.EdgeRadius(theta);
                bool far = H(i, 2) < 0.25f;
                float off = far ? 18f + 26f * H(i, 3) : DesertIslandGen.BulgeOut - 1.5f + 9f * H(i, 3);          // out past the rock of the rim
                float x = DesertIsland.PlateauCentreX + (float)Math.Cos(theta) * (edge + off), z = DesertIsland.PlateauCentreZ + (float)Math.Sin(theta) * (edge + off);
                float scale = far ? 0.9f + 1.6f * H(i, 4) * H(i, 4) : 0.25f + 1.1f * H(i, 4) * H(i, 4);
                float y = DesertIsland.DeckY - 3f - (far ? 28f : 20f) * H(i, 5) - scale * 1.5f;
                float r = scale * Reach(Kind.Boulder);
                if (RopeSide(x, z, r + 8f) || LiftSide(x, z, r + 10f)) continue;
                bool crowded = false;
                foreach (var f in list) if ((f.x - x) * (f.x - x) + (f.z - z) * (f.z - z) + (f.y - y) * (f.y - y) < Math.Pow((f.scale + scale) * 1.8f + 1f, 2)) { crowded = true; break; }
                if (crowded) continue;
                list.Add(new Loose { x = x, y = y, z = z, scale = scale, yaw = H(i, 6) * 360f, pitch = (H(i, 7) - 0.5f) * 70f, phase = H(i, 8) * 6.2832f, bob = 0.15f + 0.45f * H(i, 9) });
            }
            return list;
        }

        /// <summary>South of the island, where the ropes of the men go out and down and the climbing rope hangs.</summary>
        static bool RopeSide(float x, float z, float r) => z - r < DesertIsland.PlateauZ0 + 2f && x + r > -13f && x - r < 49f;
        /// <summary>East, where the lift runs and the slide goes down, and south east, where the planes fly out.</summary>
        static bool LiftSide(float x, float z, float r) => x + r > DesertIsland.PlateauX1 - 12f && z < DesertLift.RailZ1 + 14f;

        // ------------------------------------------------------------------ the sand that pours off
        /// <summary>Where sand pours off the island: a place on the edge (island frame), the direction outwards, the width of the stream and how far down one sees it (m).</summary>
        public struct Fall { public float x, z, outX, outZ, width, length; }

        /// <summary>How far out from the edge a grain that has fallen <paramref name="down"/> m has gone (m): it leaves the edge sideways and then drops.</summary>
        public static float FallOut(float down) => 0.1f + 1.05f * (float)Math.Sqrt(Math.Max(0f, down) / 4.9f);

        /// <summary>Would a solid of the rim of this radius at this point of the plan stand in a stream of sand?</summary>
        public static bool InAFall(float x, float z, float radius, int seed)
        {
            foreach (var f in Falls(seed))
            {
                float along = Math.Max(0f, Math.Min(FallOut(f.length), (x - f.x) * f.outX + (z - f.z) * f.outZ));
                float dx = x - f.x - f.outX * along, dz = z - f.z - f.outZ * along;
                float reach = radius + f.width * 0.8f;
                if (dx * dx + dz * dz < reach * reach) return true;
            }
            return false;
        }

        public static List<Fall> Falls(int seed)
        {
            var list = new List<Fall>();
            var degrees = new[] { 163f, 202f, 118f, 72f, 227f };
            for (int i = 0; i < degrees.Length; i++)
            {
                float theta = (degrees[i] + (DesertNoise.Hash01(i, 1, seed + 449) - 0.5f) * 14f) * (float)Math.PI / 180f;
                float edge = DesertIslandGen.EdgeRadius(theta), c = (float)Math.Cos(theta), sn = (float)Math.Sin(theta);
                list.Add(new Fall { x = DesertIsland.PlateauCentreX + c * (edge + 0.15f), z = DesertIsland.PlateauCentreZ + sn * (edge + 0.15f), outX = c, outZ = sn,
                    width = 0.7f + 1.5f * DesertNoise.Hash01(i, 2, seed + 449), length = 38f + 40f * DesertNoise.Hash01(i, 3, seed + 449) });
            }
            return list;
        }
    }
}
