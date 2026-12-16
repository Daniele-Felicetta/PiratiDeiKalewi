using System;

namespace PryingEyes.Combat
{
    /// <summary>
    /// Engine-free rules for the pirate boarding cutlass (adapted from PE's ScytheRules):
    /// 3-hit cleave combo, charged heavy sweep, stamina block, crowd push and kill sustain.
    /// </summary>
    public static class CutlassRules
    {
        public const int ComboSteps = 3;
        public const float ComboResetSeconds = 1.15f;
        public const float LightDamage = 44f;
        public const float HeavyDamage = 92f;
        public const float HeavyChargeSeconds = 0.55f;
        public const float LightReach = 2.4f;
        public const float HeavyReach = 3.0f;
        public const float LightArcDeg = 78f;
        public const float HeavyArcDeg = 135f;
        public const int LightMaxTargets = 3;
        public const int HeavyMaxTargets = 6;
        public const float BlockStaminaCost = 14f;
        public const float BlockDamageReduction = 0.72f;
        public const float PushStaminaCost = 22f;
        public const float PushRadius = 3.2f;
        public const float KillHealthSustain = 4f;
        public const float KillStaminaSustain = 12f;

        public static float StepDamage(int comboStep, bool heavy)
        {
            if (heavy) return HeavyDamage;
            return comboStep switch
            {
                0 => LightDamage,
                1 => LightDamage * 1.12f,
                _ => LightDamage * 1.35f
            };
        }

        public static float DamageThroughBlock(float incoming, float stamina, out float staminaUsed)
        {
            if (incoming <= 0f || stamina < BlockStaminaCost * 0.5f)
            {
                staminaUsed = 0f;
                return MathF.Max(0f, incoming);
            }
            staminaUsed = MathF.Min(stamina, BlockStaminaCost);
            return incoming * (1f - BlockDamageReduction);
        }

        public static int NextComboStep(int current, float elapsedSinceLast)
            => elapsedSinceLast > ComboResetSeconds ? 0 : (current + 1) % ComboSteps;
    }
}
