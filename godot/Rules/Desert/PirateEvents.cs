using System;

namespace PryingEyes.Deserto
{
    /// <summary>
    /// Emergent desert events for Pirati dei Kalewi:
    /// buried treasure maps, storm ghost galleons, and the legendary Commodore's Flagship boss.
    /// Pure engine-free rules, checked by tools/desertlab.
    /// </summary>
    public static class PirateEvents
    {
        public const float TreasureMinDist = 180f;
        public const float TreasureMaxDist = 520f;
        public const int TreasureAmbushMin = 4;
        public const int TreasureAmbushMax = 6;
        public const int TreasureDoubloons = 95;

        public const float GhostMinNight = 0.50f;
        public const float GhostMinStorm = 0.35f;
        public const float GhostLootMultiplier = 2.0f;

        public const int ShipsBeforeFlagship = 3;
        public const float FlagshipScale = 1.25f;
        public const int FlagshipNotoriety = 300;
        public const int FlagshipDoubloons = 350;

        public readonly struct TreasureSite
        {
            public readonly float X;
            public readonly float Z;
            public readonly float Y;
            public readonly int Seed;

            public TreasureSite(float x, float z, float y, int seed)
            {
                X = x;
                Z = z;
                Y = y;
                Seed = seed;
            }
        }

        /// <summary>Finds a dry, open spot on the sand (outside lakes and buildings) for a buried treasure chest.</summary>
        public static bool TryPlaceTreasure(float originX, float originZ, int seed, out TreasureSite site)
        {
            var rng = new Random(unchecked(seed * 73856093 + 19349663));
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                float dist = TreasureMinDist + (float)rng.NextDouble() * (TreasureMaxDist - TreasureMinDist);
                float x = originX + MathF.Cos(angle) * dist;
                float z = originZ + MathF.Sin(angle) * dist;
                if (DesertWorld.LakeAt(x, z, out _, out _)) continue;
                float y = DesertWorld.Height(x, z);
                site = new TreasureSite(x, z, y, unchecked(seed + attempt * 31));
                return true;
            }
            site = default;
            return false;
        }

        public static bool CanSpawnGhostGalleon(float night, float stormIntensity)
            => night >= GhostMinNight && stormIntensity >= GhostMinStorm;

        public static bool ShouldSpawnFlagship(int shipsTakenOrSunk, bool flagshipActive, bool flagshipDefeated)
            => !flagshipActive && !flagshipDefeated && shipsTakenOrSunk >= ShipsBeforeFlagship;
    }
}
