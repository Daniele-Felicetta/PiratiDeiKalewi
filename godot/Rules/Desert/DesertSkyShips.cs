using System;
using System.Collections.Generic;

namespace PryingEyes.Deserto
{
    /// <summary>The island-ships of Pirati dei Kalewi's pirates (no engine, checked by <c>tools/desertlab</c>). Nobody knows
    /// what holds the islands up, and none of them moves by itself: a pirate crew sails one by hauling it from the sand with
    /// ropes, the way the player's own men haul theirs. They come from beyond the haze, follow a course across the desert,
    /// turn on a captain they sight and leave the course for a while to hunt them, and sail on.
    /// <para>An island-ship has three floors: the deck on top of the rock; the hold, dug into the rock under the deck; and a
    /// timber hull hung under the rock, the gun deck, where the rope down to the sand hangs from. A stairwell joins them, from
    /// a hatch in the deck down through the rock to the hull.</para>
    /// <para>The ship's frame: metres from the middle of its deck, y up from the deck, -z the bow (the way it sails), +z the
    /// stern. Its rock is a player's island shrunk (<see cref="DesertSkyIslands"/>); the rock work is in DesertSkyShips.Rock.cs.</para></summary>
    public static partial class DesertSkyShips
    {
        // ------------------------------------------------------------------ the floors and the stairwell

        /// <summary>How much smaller than the player's island the rock is.</summary>
        public const float Scale = 0.34f;
        /// <summary>How many rocks there are to choose from (each made once and kept).</summary>
        public const int Designs = 4;

        /// <summary>The stairwell: across it from -WellHalfX to WellHalfX, along it from WellZ0 to WellZ1, with a landing this
        /// long at each end; the flights go down along it side by side, one on each half, turning at the landings.</summary>
        public const float WellHalfX = 1.8f, WellZ0 = 2.6f, WellZ1 = 9.8f, Landing = 1.6f;
        /// <summary>The flights from the deck to the gun deck; the hold opens off the landing at the end of the second.</summary>
        public const int Flights = 6, HoldLevel = 2;
        /// <summary>The cut bottom of the rock over the hull, and the gun deck (y).</summary>
        public const float Sole = -10.5f, GunDeck = -13.6f;
        /// <summary>The height of one flight (m).</summary>
        public static float Rise => -GunDeck / Flights;
        /// <summary>The height of a level of the stairwell (y): 0 the deck, <see cref="Flights"/> the gun deck.</summary>
        public static float LevelY(int level) => -Rise * level;
        /// <summary>The end of the well a level's landing is at: the bow end (WellZ0) for even levels, the stern end for odd ones.</summary>
        public static bool BowEnd(int level) => level % 2 == 0;
        /// <summary>The half of the well a flight goes down on (from <paramref name="level"/> to the next): -1 port, +1 starboard.</summary>
        public static float FlightSide(int level) => level % 2 == 0 ? -1f : 1f;
        /// <summary>How long a flight runs on the flat (m), and how steep it is (degrees).</summary>
        public static float Run => WellZ1 - WellZ0 - 2f * Landing;
        public static float Slope => (float)(Math.Atan2(Rise, Run) * 180.0 / Math.PI);
        /// <summary>The thickness of a flight, a landing or a floor (m).</summary>
        public const float Slab = 0.3f;
        /// <summary>The doorways out of the well: how wide and how high (m).</summary>
        public const float DoorHalf = 1.15f, DoorHigh = 2.4f;

        /// <summary>The hold: across from -HoldHalfX to HoldHalfX, along from HoldZ0 to the well; its floor is the hold
        /// level's, its ceiling this high over it; the rock is at least <see cref="Keel"/> thick under its floor.</summary>
        public const float HoldHalfX = 6f, HoldZ0 = -6.6f, HoldHigh = 3.3f, Keel = 1.2f;
        public static float HoldFloor => LevelY(HoldLevel);
        public static float HoldCeiling => HoldFloor + HoldHigh;

        /// <summary>The hull under the rock: its deck (the gun deck) across from -HullHalfX to HullHalfX and along from
        /// HullZ0 to HullZ1, with a bow that comes to a point <see cref="Prow"/> beyond, bulwarks this high and a belly this deep
        /// under the deck.</summary>
        public const float HullHalfX = 3.8f, HullZ0 = -11f, HullZ1 = 13.5f, Prow = 3.5f, Bulwark = 1.0f, Belly = 2.6f;
        /// <summary>The least room between the gun deck and the rock over it (m).</summary>
        public static float Headroom => Sole - GunDeck;

        /// <summary>The broadside guns of the hull: where each stands (ship frame, on the gun deck) and which way it looks.</summary>
        public static DesertSkyIslands.Gun[] Guns()
        {
            var guns = new List<DesertSkyIslands.Gun>(4);
            foreach (float z in new[] { -7.5f, -2f })
                foreach (float side in new[] { -1f, 1f })
                    guns.Add(new DesertSkyIslands.Gun(side * (HullHalfX - 0.8f), z, side, 0f, GunDeck));
            return guns.ToArray();
        }

        /// <summary>The rope to the sand hangs from a davit over the stern of the hull: where, and how high over the gun deck.</summary>
        public const float RopeZ = HullZ1 + 1.3f, RopeTop = 4.4f;
        /// <summary>Where a climber is put down: on the gun deck, between the stairwell and the stern.</summary>
        public const float LandingZ = HullZ1 - 1.6f;

        /// <summary>Is a point of the ship's frame aboard: on the deck (or over it), in the well, the hold or on the gun deck?</summary>
        public static bool Aboard(DesertSkyIslands.Isle plan, float x, float y, float z, float grow = 0f)
        {
            if (y > -1.5f && y < 30f && DesertSkyIslands.Inside(plan, x, z) > -1.5f - grow) return true;
            if (y <= 0.5f && y >= GunDeck - 1f && Math.Abs(x) <= WellHalfX + 0.3f + grow && z >= WellZ0 - 0.3f - grow && z <= WellZ1 + 0.3f + grow) return true;
            if (y <= HoldCeiling + 0.3f && y >= HoldFloor - 1f && Math.Abs(x) <= HoldHalfX + grow && z >= HoldZ0 - grow && z <= WellZ0 + grow) return true;
            return y >= GunDeck - 1.5f && y <= Sole + 0.5f && Math.Abs(x) <= HullHalfX + 0.5f + grow && z >= HullZ0 - Prow - grow && z <= HullZ1 + 0.5f + grow;
        }

        /// <summary>The rock and the deck of a ship's design: its seed.</summary>
        public static int DesignSeed(int worldSeed, int design) => worldSeed * 53 + 7919 * (design + 1);

        /// <summary>The plan of a design: the rock of the player's island at <see cref="Scale"/>, with its rope side (the
        /// coast left as it is) at the stern.</summary>
        public static DesertSkyIslands.Isle Plan(int worldSeed, int design)
        {
            var isle = new DesertSkyIslands.Isle
            {
                index = design, kind = DesertSkyIslands.Kind.Wreck, name = "", scale = Scale, seed = DesignSeed(worldSeed, design), outX = 0f, outZ = 1f
            };
            isle.edge = DesertSkyIslands.CoastAlong(isle, 0f, 1f);
            return isle;
        }

        // ------------------------------------------------------------------ who sails it

        /// <summary>How many haul it, and how fast each of them makes it go (m/s): six together go slower than a run, so a
        /// captain on foot always outruns a ship.</summary>
        public const int Haulers = 6;
        public const float PerHauler = 0.48f;
        public static float Speed(int hauling) => Math.Max(0, Math.Min(Haulers, hauling)) * PerHauler;
        /// <summary>How fast its speed changes (m/s²).</summary>
        public const float Speeding = 0.25f;

        /// <summary>Where hauler <paramref name="k"/> walks, in the ship's frame on the flat (x across, z along: ahead is
        /// negative), when the deck is <paramref name="high"/> metres over the sand: so far ahead of the bow that his rope
        /// rises at about forty-five degrees, in two files either side of the course.</summary>
        public static void HaulerPlace(int k, float high, out float x, out float z)
        {
            int rank = k >> 1;
            float side = (k & 1) == 0 ? -1f : 1f;
            x = side * (2.2f + 2.9f * rank);
            z = -(BowReach + Math.Max(14f, high * 0.95f) + 2.6f * rank);
        }

        /// <summary>The bow edge of the deck, where the haulers' ropes are made fast (from the middle, m).</summary>
        public const float BowReach = 21f;
        /// <summary>The cleat of hauler k's rope on the deck (ship frame, x and z): side by side across the bow, each a little
        /// inside its own bit of coast.</summary>
        public static void Cleat(DesertSkyIslands.Isle plan, int k, out float x, out float z)
        {
            int rank = k >> 1;
            x = ((k & 1) == 0 ? -1f : 1f) * (1.6f + 1.7f * rank);
            float lo = 0f, hi = plan.HalfZ * 1.4f;
            for (int n = 0; n < 24; n++)
            {
                float mid = (lo + hi) * 0.5f;
                if (DesertSkyIslands.Inside(plan, x, -mid) >= CleatIn) lo = mid; else hi = mid;
            }
            z = -lo;
        }

        public const float CleatIn = 1.3f;

        /// <summary>The crew of a ship and where each stands (ship frame): the captain and grenadiers on the deck, boarders and
        /// a powder monkey in the hold, the gunners and a harpooner on the gun deck. The first is the captain.</summary>
        public static Hand[] Crew()
        {
            var crew = new List<Hand>
            {
                new Hand("Arrembatore", 0f, 1.0f, -12f, Floor.Deck, true),
                new Hand("Granatiere", -6.5f, 0f, -9f, Floor.Deck, false),
                new Hand("Granatiere", 6.5f, 0f, -9f, Floor.Deck, false),
                new Hand("Arrembatore", -3.5f, HoldFloor, -4.5f, Floor.Hold, false),
                new Hand("Arrembatore", 3.5f, HoldFloor, -2.5f, Floor.Hold, false),
                new Hand("Barilotto", -1.5f, HoldFloor, -0.8f, Floor.Hold, false),
                new Hand("Arpioniere", 0f, GunDeck, -9f, Floor.Hull, false)
            };
            DesertSkyIslands.Gun[] guns = Guns();
            foreach (DesertSkyIslands.Gun g in guns)
                crew.Add(new Hand("Predone", g.GunnerX, GunDeck, g.GunnerZ, Floor.Hull, false));
            return crew.ToArray();
        }

        public enum Floor { Deck, Hold, Hull }

        public readonly struct Hand
        {
            public readonly string kind;
            public readonly float x, y, z;
            public readonly Floor floor;
            public readonly bool captain;
            public Hand(string kind, float x, float y, float z, Floor floor, bool captain)
            {
                this.kind = kind; this.x = x; this.y = y; this.z = z; this.floor = floor; this.captain = captain;
            }
        }

        /// <summary>The square a hand walks while nobody is about (ship frame): round its spot on its own floor.</summary>
        public static void Beat(Hand h, out float minX, out float minZ, out float maxX, out float maxZ)
        {
            float r = h.floor == Floor.Deck ? 4f : 1.2f;
            minX = h.x - r; maxX = h.x + r; minZ = h.z - r; maxZ = h.z + r;
            if (h.floor == Floor.Hold)
            {
                minX = Math.Max(minX, -HoldHalfX + 0.8f); maxX = Math.Min(maxX, HoldHalfX - 0.8f);
                minZ = Math.Max(minZ, HoldZ0 + 0.8f); maxZ = Math.Min(maxZ, WellZ0 - 0.8f);
            }
            else if (h.floor == Floor.Hull)
            {
                minX = Math.Max(minX, -HullHalfX + 0.8f); maxX = Math.Min(maxX, HullHalfX - 0.8f);
            }
        }

        static readonly string[] Names =
        {
            "La Duna Nera", "Il Corvo di Sale", "La Furia del Miraggio", "Il Becco di Ferro", "La Vipera Rossa", "Il Vento Storto",
            "La Sposa del Simun", "Il Rovo di Ponente"
        };
        static readonly string[] Captains =
        {
            "Capitan Malavela", "Capitan Sabbiarossa", "La Vedova del Vento", "Capitan Tre Dita", "Capitan Mezzaluna", "Capitan Ossobuco",
            "La Baronessa delle Dune", "Capitan Senzarotta"
        };
        public static string Name(int n) => Names[((n % Names.Length) + Names.Length) % Names.Length];
        public static string Captain(int n) => Captains[((n * 3 + 1) % Captains.Length + Captains.Length) % Captains.Length];

        /// <summary>The captain's health, and the crew's health against their kind's own.</summary>
        public const float CaptainHealth = 650f, CrewHealth = 1.1f;

        /// <summary>What a taken ship gives: coins to the stores, a chest that gives a weapon of at least this grade, and what
        /// lies in the hold to be carried off (the resources' ids).</summary>
        public const int Coins = 90, ChestGrade = 3;
        public static (string id, int amount)[] Hold(int n) => (n % 3) switch
        {
            0 => new[] { ("legno", 9), ("acciaio", 7), ("brace", 2) },
            1 => new[] { ("acciaio", 8), ("sangue", 2), ("cuori", 1) },
            _ => new[] { ("legno", 8), ("brace", 2), ("gemme", 1) }
        };
        /// <summary>The chest stands in the hold, against its bow wall.</summary>
        public static void Chest(out float x, out float y, out float z) { x = 0f; y = HoldFloor; z = HoldZ0 + 1.1f; }
    }
}
