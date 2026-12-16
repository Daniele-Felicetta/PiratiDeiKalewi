using System;

namespace PryingEyes.Deserto
{
    /// <summary>
    /// Dynamic desert wind for Pirati dei Kalewi: rotates smoothly over the day, surges during storms,
    /// and boosts or slows sailing island-ships according to how their heading aligns with the wind.
    /// Pure engine-free rules, checked by tools/desertlab.
    /// </summary>
    public static class DesertWind
    {
        public const float MaxSailBoost = 1.4f;
        public const float MaxHeadwindDrag = 0.55f;

        /// <summary>Wind heading in radians (direction the wind blows toward) and strength in [0.15, 1.0].</summary>
        public static void Sample(int seed, float dayHour, float stormIntensity, out float windYaw, out float strength)
        {
            float baseAngle = ((seed & 0xFFFF) / 65536f) * (float)(Math.PI * 2.0);
            float drift = dayHour * 0.14f + MathF.Sin(dayHour * 0.42f + (seed & 255)) * 0.55f;
            windYaw = baseAngle + drift;
            float baseStrength = 0.35f + 0.25f * (0.5f + 0.5f * MathF.Sin(dayHour * 0.65f + (seed & 63)));
            strength = Math.Clamp(baseStrength + Math.Clamp(stormIntensity, 0f, 1f) * 0.55f, 0.15f, 1f);
        }

        /// <summary>Extra speed (m/s) contributed by the sails of a ship heading along <paramref name="shipYaw"/>.</summary>
        public static float SailBoost(float shipYaw, float windYaw, float strength)
        {
            float align = MathF.Cos(shipYaw - windYaw);
            float s = Math.Clamp(strength, 0f, 1f);
            return align >= 0f ? align * MaxSailBoost * s : align * MaxHeadwindDrag * s;
        }
    }
}
