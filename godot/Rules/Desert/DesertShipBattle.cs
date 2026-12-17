using System;

namespace PryingEyes.Deserto
{
    /// <summary>
    /// Naval gunnery and hull integrity rules for ship-to-ship battles in Pirati dei Kalewi:
    /// round shot (hull damage), chain shot (slows enemy ships and shreds rigging), burning threshold and sinking.
    /// Pure engine-free rules, checked by tools/desertlab.
    /// </summary>
    public static class DesertShipBattle
    {
        public enum ShotKind { RoundShot = 0, ChainShot = 1 }

        public const float StandardHullMax = 420f;
        public const float FlagshipHullMax = 850f;
        public const float BurningThreshold = 0.35f;

        public const float CannonReload = 2.6f;
        public const float RoundShotSpeed = 110f;
        public const float ChainShotSpeed = 95f;
        public const float CannonGravity = 7.5f;

        public const float RoundShotHullDamage = 95f;
        public const float ChainShotHullDamage = 35f;
        public const float ChainSlowFactor = 0.55f;      // ship speed multiplied by 0.55 while chained
        public const float ChainSlowDuration = 15f;
        public const float BarrelHoldHullDamage = 140f;

        public static float HullDamageOf(ShotKind kind)
            => kind == ShotKind.ChainShot ? ChainShotHullDamage : RoundShotHullDamage;

        public static float SpeedOf(ShotKind kind)
            => kind == ShotKind.ChainShot ? ChainShotSpeed : RoundShotSpeed;

        public static bool IsBurning(float hull, float maxHull)
            => maxHull > 0f && hull > 0f && (hull / maxHull) <= BurningThreshold;

        public static bool IsSunk(float hull) => hull <= 0f;

        public static float EffectiveShipSpeed(float baseSpeed, float chainTimer)
            => chainTimer > 0f ? baseSpeed * ChainSlowFactor : baseSpeed;
    }
}
