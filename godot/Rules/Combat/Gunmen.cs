using System;

namespace PryingEyes.Combat
{
    /// <summary>The people who shoot back: desert raiders (<see cref="GunmanKind.Predone"/>) and the soldiers in powered suits (<see cref="GunmanKind.Soldato"/>).
    /// Everything about their use of a weapon is here as numbers. The weapon itself is one of the player's, named by its id; its look and its sound come from the game.
    /// Damage is what the shot carries before the player's own multiplier (PlayerController.Hurt), per bullet or pellet.</summary>
    public enum GunmanKind { Predone, Soldato }

    /// <summary>How a gunman uses one weapon.</summary>
    public sealed class Arm
    {
        public readonly string Id;
        public readonly float Damage;
        public readonly int Pellets;            // 1, or the shot of a shotgun
        public readonly int Burst;              // shots in a volley
        public readonly float Gap;              // seconds between the shots of a volley
        public readonly float Rest, RestSpread; // pause after a volley: Rest + a random share of RestSpread
        public readonly float Windup;           // from taking aim to the first shot: the warning the player gets
        public readonly float Spread;           // degrees, half angle of the cone for a settled shooter and a still target
        public readonly float PelletSpread;     // degrees, the extra cone of each pellet
        public readonly float Near, Far;        // keeps between these (m)
        public readonly float Range;            // never shoots further (m)

        internal Arm(string id, float damage, int pellets, int burst, float gap, float rest, float restSpread, float windup, float spread, float pelletSpread, float near, float far, float range)
        {
            Id = id; Damage = damage; Pellets = pellets; Burst = burst; Gap = gap; Rest = rest; RestSpread = restSpread; Windup = windup;
            Spread = spread; PelletSpread = pelletSpread; Near = near; Far = far; Range = range;
        }

        /// <summary>What a whole volley carries if every bullet and pellet lands.</summary>
        public float Volley => Damage * Pellets * Burst;
    }

    public static class Gunmen
    {
        public static readonly Arm[] Arms =
        {
            //       id               damage pel burst  gap    rest spread windup cone  pellet near far  range
            new Arm("bolt_rosario",    15f,   1,  1,   0f,    2.2f, 0.8f, 0.80f, 1.9f, 0f,    16f, 45f, 70f),
            new Arm("lv_predicatore",  11f,   1,  1,   0f,    1.2f, 0.7f, 0.60f, 2.6f, 0f,    11f, 32f, 60f),
            new Arm("sg_cappellano",    3f,   8,  1,   0f,    1.6f, 0.6f, 0.55f, 2.0f, 3.4f,   4f, 10f, 16f),
            new Arm("ar9_malleus",      5f,   1,  3,   0.12f, 1.8f, 0.6f, 0.65f, 3.0f, 0f,    10f, 28f, 55f),
            new Arm("smg_vesper9",      3.5f, 1,  5,   0.075f,1.4f, 0.5f, 0.55f, 4.5f, 0f,     6f, 18f, 35f),
            new Arm("bp_orifiamma",     6f,   1,  3,   0.10f, 2.0f, 0.6f, 0.65f, 2.8f, 0f,    10f, 28f, 55f),
            new Arm("p9_pieta",         6f,   1,  2,   0.25f, 1.1f, 0.5f, 0.45f, 4.0f, 0f,     5f, 14f, 30f),
            // the long rifles of the snipers: one slow shot (the timing is SniperAim's, not the rest and windup here)
            new Arm("snp_sentinella",  28f,   1,  1,   0f,    3.0f, 1.0f, 0.35f, 0.16f, 0f,   18f, 150f, 150f),
            new Arm("dmr_lance7",      28f,   1,  1,   0f,    3.0f, 1.0f, 0.35f, 0.22f, 0f,   18f, 150f, 150f),
        };

        /// <summary>The weapons the rank and file draw from, by kind.</summary>
        public static readonly string[] RaiderArms = { "bolt_rosario", "lv_predicatore", "sg_cappellano" };
        public static readonly string[] SoldierArms = { "ar9_malleus", "smg_vesper9", "bp_orifiamma" };
        /// <summary>The long weapons of the snipers.</summary>
        public static readonly string[] RaiderSniperArms = { "bolt_rosario", "snp_sentinella" };
        public static readonly string[] SoldierSniperArms = { "snp_sentinella", "dmr_lance7" };
        /// <summary>What a sniper pulls out when someone gets closer than <see cref="SidearmUnder"/> metres.</summary>
        public const string Sidearm = "p9_pieta";
        public const float SidearmUnder = 18f;
        /// <summary>The damage of a sniper's shot, whichever long weapon they hold.</summary>
        public const float SniperDamage = 28f;
        /// <summary>The cone (degrees, half angle) of a sniper's aimed shot.</summary>
        public const float SniperSpread = 0.16f;

        public static Arm ArmOf(string id)
        {
            foreach (var a in Arms) if (a.Id == id) return a;
            throw new ArgumentException("No gunman arm for weapon " + id);
        }

        /// <summary>The weapon of one gunman: 'variant' is any number the whole team agrees on (the network id), so every machine puts the same gun in their hands.</summary>
        public static string Weapon(GunmanKind kind, bool sniper, int variant)
        {
            var list = kind == GunmanKind.Predone ? (sniper ? RaiderSniperArms : RaiderArms) : (sniper ? SoldierSniperArms : SoldierArms);
            return list[(int)((uint)variant % (uint)list.Length)];
        }

        public static float Health(GunmanKind kind, bool sniper) =>
            kind == GunmanKind.Predone ? (sniper ? 120f : 150f) : (sniper ? 160f : 220f);

        /// <summary>Walking speed (m/s); 'roll' 0..1 spreads the pace of a group.</summary>
        public static float Speed(GunmanKind kind, float roll) => (kind == GunmanKind.Predone ? 2.05f : 2.25f) + 0.3f * Clamp01(roll);

        internal static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }

    /// <summary>Who sends gunmen, and how many.</summary>
    public static class GunmanMix
    {
        // ---- the standard game's waves
        public const int FirstWave = 3;
        public const float SoldierShare = 0.65f;

        /// <summary>The share of a wave's spawns that are gunmen: none before the third wave, then a few, never more than 22%.</summary>
        public static float WaveChance(int round) => round < FirstWave ? 0f : Math.Min(0.22f, 0.06f + 0.015f * (round - FirstWave));

        /// <summary>The most gunmen a wave keeps alive at once.</summary>
        public static int WaveAlive(int round) => round < FirstWave ? 0 : round < 6 ? 2 : round < 10 ? 3 : 4;

        public static GunmanKind WaveKind(float roll) => roll < SoldierShare ? GunmanKind.Soldato : GunmanKind.Predone;

        // ---- the desert
        /// <summary>The kind of land: open desert (raiders' country), villages and holy places (mixed), dead towns (soldiers' country).</summary>
        public enum Land { Wild, Village, Town }

        /// <summary>The chance that the next group of the open sand is a patrol of gunmen. Near the cathedral (danger below 1.1) only the odd lone scavenger; fewer of them at night.</summary>
        public static float PatrolChance(float danger, bool night = false) => (danger < 1.1f ? 0.15f : Math.Min(0.45f, 0.30f + 0.05f * danger)) * (night ? 0.7f : 1f);

        /// <summary>The share of the night patrols that come hunting, from behind or the side, rather than standing guard.</summary>
        public const float NightHunting = 0.25f;

        /// <summary>How many walk together: one near the cathedral, up to two a little further, up to three far out.</summary>
        public static int PatrolSize(float danger, float roll) => danger < 1.1f ? 1 : 1 + (int)(Gunmen.Clamp01(roll) * 0.999f * (danger >= 1.5f ? 3 : 2));

        /// <summary>The most gunmen walking the sand at once (the snipers on the towers are counted apart): four alone, one more for every companion.</summary>
        public static int PatrolCap(int players) => 4 + Math.Max(0, players - 1);

        public static float SoldierChance(Land land, float danger) =>
            danger < 1.1f ? 0f : land == Land.Town ? 0.85f : land == Land.Village ? 0.30f : 0.10f;

        public static GunmanKind PatrolKind(Land land, float danger, float roll) => roll < SoldierChance(land, danger) ? GunmanKind.Soldato : GunmanKind.Predone;
    }
}
