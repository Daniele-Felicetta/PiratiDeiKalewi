using System;

namespace PryingEyes.Combat
{
    /// <summary>
    /// Pirati dei Kalewi's own enemies, in place of the monks and abbots of Prying Eyes: who comes instead of which old
    /// kind, and the numbers of their tricks that need no engine (the bombs' arc, how a blast falls off, the harpoon's
    /// haul, when a drowned sailor gets up again). Their bodies and the way they move are the game's.
    /// </summary>
    public static class Corsairs
    {
        public const string Shark = "Squalo", Harpooner = "Arpioniere", Grenadier = "Granatiere", Keg = "Barilotto",
            Boarder = "Arrembatore", Drowned = "Naufrago", Parrot = "Pappagallo";

        public static readonly string[] Kinds = { Shark, Harpooner, Grenadier, Keg, Boarder, Drowned, Parrot };
        /// <summary>The men who haul a pirate island-ship over the sand (Rules/Desert/DesertSkyShips): they come only with a
        /// ship, never in place of an old kind.</summary>
        public const string Hauler = "Alatore";

        /// <summary>The old kinds the game may still ask for; all but the boss are recast.</summary>
        public static readonly string[] OldKinds =
        {
            "Monaco", "Abate", "Portachiavi", "Primario", "Infermiere", "Statua", "Direttore", "Sentinella", "Appestato",
            "Flagellante", "Maschera", "Occhio", "Veglia", "Medusa"
        };

        public static bool IsCorsair(string kind) => Array.IndexOf(Kinds, kind) >= 0 || kind == Hauler;
        public static bool Flies(string kind) => kind == Parrot;

        /// <summary>Who comes in place of <paramref name="kind"/>. <paramref name="onSand"/>: open sand underfoot, the only
        /// place the shark swims (not a deck, a floor or a cave). <paramref name="roll"/> in [0, 1). The boss, the gunmen and
        /// the corsairs themselves stay what they are.</summary>
        public static string Recast(string kind, bool onSand, double roll)
        {
            switch (kind)
            {
                case "Monaco":
                    if (onSand) return roll < 0.45 ? Drowned : roll < 0.80 ? Boarder : Shark;
                    return roll < 0.55 ? Drowned : Boarder;
                case "Abate":
                case "Portachiavi":
                case "Primario":
                    return roll < 0.6 ? Boarder : Harpooner;
                case "Infermiere":
                case "Statua":
                    return Harpooner;
                case "Direttore":
                case "Sentinella":
                    return Grenadier;
                case "Appestato":
                    return Keg;
                case "Flagellante":
                    return onSand ? Shark : Boarder;
                case "Maschera":
                case "Occhio":
                case "Veglia":
                case "Medusa":
                    return Parrot;
                default:
                    return kind;
            }
        }

        // ------------------------------------------------------------------ the grenadier's bombs
        /// <summary>The fuse from the throw to the bang (s): it outlasts the longest flight by enough to run.</summary>
        public const float BombFuse = 2.1f;
        public const float BombRadius = 3.8f, BombNear = 40f, BombFar = 10f, BombOnCrew = 220f, BombOnCrewFar = 60f;
        /// <summary>The share of the quarry's run the throw leads it by.</summary>
        public const float LobLead = 0.6f;

        /// <summary>How long a bomb is in the air over a flat distance (s): a high lob close in, a long one far out.</summary>
        public static float LobTime(float distance) => Math.Clamp(0.55f + distance * 0.045f, 0.65f, 1.4f);

        /// <summary>How long a bomb thrown from <paramref name="drop"/> metres over where it lands is in the air (s): over the
        /// flat as <see cref="LobTime(float)"/>; from a ship's rail long enough that it is tossed out, not hurled down.</summary>
        public static float LobTime(float distance, float drop, float gravity) =>
            Math.Max(LobTime(distance), drop > 0f ? 0.85f * (float)Math.Sqrt(2f * drop / gravity) : 0f);

        /// <summary>The fuse of a bomb that flies so long: never less than <see cref="BombFuse"/>, and always enough to run
        /// once it has landed.</summary>
        public static float FuseFor(float flight) => Math.Max(BombFuse, flight + BombGrace);
        public const float BombGrace = 0.8f;

        /// <summary>The throw that lands (dx, dy, dz) from the hand after <paramref name="time"/> seconds under
        /// <paramref name="gravity"/> (m/s², positive).</summary>
        public static void LobVelocity(float dx, float dy, float dz, float time, float gravity, out float vx, out float vy, out float vz)
        {
            float t = Math.Max(0.05f, time);
            vx = dx / t;
            vz = dz / t;
            vy = dy / t + 0.5f * gravity * t;
        }

        // ------------------------------------------------------------------ the powder keg
        public const float KegFuse = 0.85f, KegLight = 3f;
        public const float KegRadius = 4.5f, KegNear = 58f, KegFar = 14f, KegOnCrew = 400f, KegOnCrewFar = 100f;

        /// <summary>What a blast does at <paramref name="distance"/>: <paramref name="near"/> at its heart down to
        /// <paramref name="far"/> at its edge, nothing beyond.</summary>
        public static float Falloff(float near, float far, float distance, float radius)
        {
            if (distance > radius || radius <= 0f) return 0f;
            float k = Math.Max(0f, distance) / radius;
            return near + (far - near) * k;
        }

        // ------------------------------------------------------------------ the harpoon
        public const float HarpoonSpeed = 30f, HarpoonRange = 20f, HarpoonDamage = 12f, HarpoonWindup = 0.9f, HarpoonCooldown = 6.5f;
        /// <summary>The haul: so fast, for at most so long, and never closer than <see cref="HaulStop"/> to the harpooner.</summary>
        public const float HaulSpeed = 11f, HaulTime = 0.42f, HaulStop = 2f;

        /// <summary>How long the haul lasts for a quarry <paramref name="distance"/> metres from the harpooner.</summary>
        public static float HaulFor(float distance) => Math.Clamp((distance - HaulStop) / HaulSpeed, 0f, HaulTime);

        // ------------------------------------------------------------------ the drowned sailor
        public const float ReviveDelay = 5f, ReviveHealth = 0.5f;
        public const int MostRevives = 2;

        /// <summary>Whether bones brought down get up again: not after a shot to the skull, a blast, a blade or a spell, nor
        /// once they have got up <see cref="MostRevives"/> times.</summary>
        public static bool GetsUp(bool headshot, bool blast, bool blade, bool magic, int revivesSoFar) =>
            !headshot && !blast && !blade && !magic && revivesSoFar < MostRevives;
    }
}
