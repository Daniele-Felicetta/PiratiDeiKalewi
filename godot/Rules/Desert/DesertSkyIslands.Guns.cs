using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    // The swivel guns on the coasts of the other islands of the sky, each with its gunner, and how they shoot: a ball that
    // falls as it flies and bursts where it lands. No engine; checked by tools/desertlab (IslandChecks).
    public static partial class DesertSkyIslands
    {
        /// <summary>A swivel gun on an island's coast: where it stands (the island's frame), the way it looks out (a unit), and
        /// the height of the floor under it (the deck, or a ship's gun deck).</summary>
        public readonly struct Gun
        {
            public readonly float x, z, outX, outZ, y;
            public Gun(float x, float z, float outX, float outZ, float y = DesertIsland.DeckY)
            {
                this.x = x; this.z = z; this.outX = outX; this.outZ = outZ; this.y = y;
            }
            /// <summary>Where its gunner stands: behind it, inside.</summary>
            public float GunnerX => x - outX * 1.5f;
            public float GunnerZ => z - outZ * 1.5f;
        }

        /// <summary>How far inside the coast a gun stands, how high its barrel turns over the deck (m).</summary>
        public const float GunIn = 2.2f, GunHeight = 1.15f;
        /// <summary>Its reach: nobody nearer than the first is shot at (the crew sees to them) nor farther than the second (m).</summary>
        public const float GunNear = 22f, GunFar = 125f;
        /// <summary>How fast its ball leaves the muzzle and how fast it falls (m/s, m/s²): a little gentler than a stone's
        /// fall, so that it is seen coming.</summary>
        public const float BallSpeed = 52f, BallFall = 7.5f;
        /// <summary>The lit fuse before the shot, and the time to load again (s).</summary>
        public const float GunFuse = 1.8f, GunReload = 7.5f;
        /// <summary>What a ball does: to whom it strikes, and to whoever is within <see cref="BurstRadius"/> where it bursts,
        /// less with the distance.</summary>
        public const float BallDamage = 24f, BurstDamage = 16f, BurstRadius = 4.2f;
        /// <summary>The most the barrel can look down from level, and up (degrees).</summary>
        public const float GunDown = 50f, GunUp = 45f;

        public static int GunCount(Kind kind) => kind is Kind.Skull or Kind.Lighthouse ? 2 : 1;

        /// <summary>The guns of an island: the first looking towards where the captain starts (the way he comes from), the
        /// others spread round; all on the deck near the coast, clear of what stands there.</summary>
        public static Gun[] Guns(Isle i, Line[] lines)
        {
            var guns = new List<Gun>(2);
            int want = GunCount(i.kind);
            List<(float x, float z)> trees = Trees(i, lines);
            Landing(i, out float landX, out float landZ);
            Chest(i, out float chestX, out float chestZ);
            Camp(i, out float campX, out float campZ);
            Landmark(i, out float markX, out float markZ);
            float davitX = i.outX * i.edge, davitZ = i.outZ * i.edge;
            float home = (float)Math.Atan2(i.outZ, i.outX);
            for (int k = 0; k < 24 && guns.Count < want; k++)
            {
                // 35, -35, 50, -50, ... degrees from the side of the rope, then round to the far side
                float turn = (35f + 15f * (k / 2)) * (k % 2 == 0 ? 1f : -1f);
                float a = home + turn * (float)Math.PI / 180f, c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                float r = CoastAlong(i, c, s, GunIn);
                float x = c * r, z = s * r;
                var gun = new Gun(x, z, c, s);
                if (Dist(x, z, davitX, davitZ) < 8f || Dist(x, z, landX, landZ) < 6f || Dist(x, z, chestX, chestZ) < 5f
                    || Dist(x, z, campX, campZ) < 6f || Dist(x, z, markX, markZ) < 10f || NearAnchor(i, lines, x, z, 5f)
                    || Inside(i, gun.GunnerX, gun.GunnerZ) < 3f)
                    continue;
                bool clear = true;
                foreach (var (tx, tz) in trees) clear &= Dist(x, z, tx, tz) >= 3.5f && Dist(gun.GunnerX, gun.GunnerZ, tx, tz) >= 2.5f;
                foreach (Gun g in guns) clear &= Dist(x, z, g.x, g.z) >= 14f;
                if (clear) guns.Add(gun);
            }
            return guns.ToArray();
        }

        /// <summary>The gunners: one beside each gun, of the crew's own gunmen.</summary>
        public static Hand[] Gunners(Isle i, Gun[] guns)
        {
            var (_, health, _) = Company(i.kind);
            var hands = new Hand[guns.Length];
            for (int k = 0; k < guns.Length; k++)
                hands[k] = new Hand(i.kind == Kind.Lighthouse ? "Soldato" : "Predone", guns[k].GunnerX, guns[k].GunnerZ, health, null);
            return hands;
        }

        /// <summary>How far a hand of the crew wanders from its spot while nobody is about, and a gunner from his post (m).</summary>
        public const float CrewBeat = 6f, GunnerBeat = 1.2f;
        /// <summary>How far inside the coast a wandering hand always stays (m).</summary>
        public const float BeatInside = 2f;

        /// <summary>The square a hand wanders in while nobody is about: round its own spot, at most <paramref name="most"/> out,
        /// all of it on the deck (the island's frame).</summary>
        public static void Beat(Isle i, float x, float z, float most, out float minX, out float minZ, out float maxX, out float maxZ)
        {
            float r = most;
            for (; r > 0.3f; r -= 0.3f)
            {
                bool inside = true;
                for (int a = -2; a <= 2 && inside; a++)
                    for (int b = -2; b <= 2 && inside; b++)
                        inside = Inside(i, x + r * a * 0.5f, z + r * b * 0.5f) >= BeatInside;
                if (inside) break;
            }
            r = Math.Max(r, 0f);
            minX = x - r;
            minZ = z - r;
            maxX = x + r;
            maxZ = z + r;
        }

        /// <summary>Where to aim to strike something at a point moving at a speed, from a muzzle: the way to point the barrel
        /// (a unit) and how long the ball flies. False when it cannot be reached.</summary>
        public static bool Lead(float mx, float my, float mz, float tx, float ty, float tz, float vx, float vy, float vz,
            out float dx, out float dy, out float dz, out float time)
        {
            dx = dy = dz = time = 0f;
            float ax = tx, ay = ty, az = tz;
            for (int n = 0; n < 4; n++)
            {
                float flat = (float)Math.Sqrt((ax - mx) * (ax - mx) + (az - mz) * (az - mz));
                if (!Elevation(flat, ay - my, out float pitch)) return false;
                time = flat / (BallSpeed * (float)Math.Cos(pitch));
                ax = tx + vx * time;
                ay = ty + vy * time;
                az = tz + vz * time;
            }
            float fx = ax - mx, fz = az - mz, f = (float)Math.Sqrt(fx * fx + fz * fz);
            if (f < 0.01f || !Elevation(f, ay - my, out float p)) return false;
            dx = fx / f * (float)Math.Cos(p);
            dz = fz / f * (float)Math.Cos(p);
            dy = (float)Math.Sin(p);
            return true;
        }

        /// <summary>The lower of the two pitches that put a ball <paramref name="flat"/> metres out and <paramref name="rise"/>
        /// up (radians), within what the barrel can do.</summary>
        public static bool Elevation(float flat, float rise, out float pitch)
        {
            float v2 = BallSpeed * BallSpeed, g = BallFall;
            float under = v2 * v2 - g * (g * flat * flat + 2f * rise * v2);
            pitch = 0f;
            if (under < 0f || flat < 0.01f) return false;
            pitch = (float)Math.Atan((v2 - (float)Math.Sqrt(under)) / (g * flat));
            return pitch >= -GunDown * (float)Math.PI / 180f && pitch <= GunUp * (float)Math.PI / 180f;
        }

        /// <summary>What a burst does to someone at a distance from it.</summary>
        public static float BurstAt(float distance) =>
            distance >= BurstRadius ? 0f : BurstDamage * (1f - 0.7f * DesertNoise.Smooth(0f, BurstRadius, distance));
    }
}
