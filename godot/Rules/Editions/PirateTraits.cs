using System;

namespace PryingEyes
{
    /// <summary>
    /// Gameplay traits for the three captain islands of Pirati dei Kalewi (Palme, Corallo, Funghi).
    /// Pure engine-free rules; zero impact on Prying Eyes (default neutral multipliers when not Pirate).
    /// </summary>
    public static class PirateTraits
    {
        public readonly struct Trait
        {
            public readonly string Title;
            public readonly string Summary;
            public readonly float HaulSpeedMult;
            public readonly float StaminaRegenMult;
            public readonly float GrappleReachMult;
            public readonly float BonusShield;
            public readonly float ShieldDelayMult;
            public readonly float MeleeDamageMult;
            public readonly float EssenceRegenMult;
            public readonly float SealDurationMult;

            public Trait(string title, string summary,
                float haulSpeedMult = 1f, float staminaRegenMult = 1f, float grappleReachMult = 1f,
                float bonusShield = 0f, float shieldDelayMult = 1f, float meleeDamageMult = 1f,
                float essenceRegenMult = 1f, float sealDurationMult = 1f)
            {
                Title = title;
                Summary = summary;
                HaulSpeedMult = haulSpeedMult;
                StaminaRegenMult = staminaRegenMult;
                GrappleReachMult = grappleReachMult;
                BonusShield = bonusShield;
                ShieldDelayMult = shieldDelayMult;
                MeleeDamageMult = meleeDamageMult;
                EssenceRegenMult = essenceRegenMult;
                SealDurationMult = sealDurationMult;
            }
        }

        public static readonly Trait Neutral = new("Neutro", "");

        public static readonly Trait[] All =
        {
            new(
                "Vento in Poppa",
                "Traino +18%, stamina +20%, rampino +15%.",
                haulSpeedMult: 1.18f, staminaRegenMult: 1.20f, grappleReachMult: 1.15f),
            new(
                "Scafo di Corallo",
                "Scudo +25, ricarica scudo più rapida, mischia e sciabola +12%.",
                bonusShield: 25f, shieldDelayMult: 0.80f, meleeDamageMult: 1.12f),
            new(
                "Spore Notturne",
                "Polvere +20%, durata cariche +25%.",
                essenceRegenMult: 1.20f, sealDurationMult: 1.25f)
        };

        public static Trait Of(int islandIndex)
            => !Edition.Pirate ? Neutral : All[Math.Clamp(islandIndex, 0, All.Length - 1)];

        public static Trait ForIsland(int islandIndex)
            => All[Math.Clamp(islandIndex, 0, All.Length - 1)];
    }
}
