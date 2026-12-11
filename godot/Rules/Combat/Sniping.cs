using System;

namespace PryingEyes.Combat
{
    /// <summary>The rifle of a sniper from the moment it comes up to the shot, in time: a visible aim, then a short lock on the point where the bullet will go (a
    /// player who moves during the lock is missed), then the shot and a long rest. Losing sight for a moment, or being hit, breaks the aim.</summary>
    public sealed class SniperAim
    {
        /// <summary>The first aim on a target, and every one after it: the warning the player gets (the laser and the glint of the scope).</summary>
        public const float FirstAim = 2.2f, NextAim = 1.7f;
        /// <summary>At night every aim takes this much longer (set by whoever runs the rifle, <see cref="Slower"/>).</summary>
        public const float NightExtra = 0.8f;
        public float Slower { get; set; }
        /// <summary>The last stretch of the aim, when the point no longer follows.</summary>
        public const float LockTime = 0.5f;
        public const float RestMin = 2.8f, RestMax = 4.0f;
        /// <summary>Out of sight this long, the aim is lost.</summary>
        public const float Blind = 0.4f;
        /// <summary>The rest after being hit while aiming.</summary>
        public const float Shaken = 1.1f;

        public enum Phase { Watching, Aiming, Locked, Resting }
        public enum Step { None, Raised, Locked, Fired, Lost }

        public Phase State { get; private set; }
        /// <summary>Seconds to the shot while aiming or locked.</summary>
        public float Left { get; private set; }
        /// <summary>The length of the aim in progress.</summary>
        public float Length { get; private set; }
        float blind, rest;
        bool found;             // has already fired at this target without losing it: the next aim is quicker

        /// <summary>One step. 'can' says whether a shot is possible now (in range, in sight, the rifle's turn); 'roll' 0..1 spreads the rest.</summary>
        public Step Tick(float dt, bool can, float roll)
        {
            switch (State)
            {
                case Phase.Watching:
                    if (!can) { blind += dt; if (blind > 3f) found = false; return Step.None; }
                    blind = 0f; State = Phase.Aiming; Left = Length = (found ? NextAim : FirstAim) + Slower;
                    return Step.Raised;
                case Phase.Aiming:
                    if (!can)
                    {
                        blind += dt;
                        if (blind > Blind) { State = Phase.Watching; blind = 0f; found = false; return Step.Lost; }
                        return Step.None;
                    }
                    blind = 0f;
                    Left -= dt;
                    if (Left <= LockTime) { Left = LockTime; State = Phase.Locked; return Step.Locked; }
                    return Step.None;
                case Phase.Locked:
                    Left -= dt;
                    if (Left > 0f) return Step.None;
                    Left = 0f; State = Phase.Resting; found = true; blind = 0f;
                    rest = RestMin + (RestMax - RestMin) * Gunmen.Clamp01(roll);
                    return Step.Fired;
                default:
                    rest -= dt;
                    if (rest <= 0f) State = Phase.Watching;
                    return Step.None;
            }
        }

        /// <summary>A hit while aiming: the rifle comes down for a moment. True if there was an aim to break.</summary>
        public bool Disturb()
        {
            if (State != Phase.Aiming && State != Phase.Locked) return false;
            State = Phase.Resting; rest = Shaken; Left = 0f; found = false; blind = 0f;
            return true;
        }
    }

    /// <summary>Which towers of the desert have snipers, how many and where they stand.</summary>
    public static class TowerSnipers
    {
        /// <summary>The range a sniper shoots in, flat distance (m): never at someone under the tower, never at someone too far to see it coming.</summary>
        public const float Closest = 18f, Furthest = 150f, FurthestAtNight = 90f;
        /// <summary>A tower's snipers appear when a player is this close and disappear beyond the second distance (m).</summary>
        public const float Appear = 190f, Vanish = 225f;
        /// <summary>The share of the towers (other than the one on the horizon) that have anyone up there, percent.</summary>
        public const int Share = 65;
        /// <summary>The highest floor with a balcony a sniper uses.</summary>
        public const int HighestBalcony = 5;

        public static bool InRange(float flatDistance, bool night) => flatDistance >= Closest && flatDistance <= (night ? FurthestAtNight : Furthest);

        /// <summary>How many snipers a tower has: none on some, one, two in the dangerous lands. The tower on the horizon always has someone.</summary>
        public static int Count(int seed, bool landmark, float danger)
        {
            if (!landmark && Hash(seed, 1) % 100u >= Share) return 0;
            return danger >= 1.6f ? 2 : 1;
        }

        public struct Post
        {
            public bool Roof;
            public int Level;           // the floor of a balcony; the top floor under the roof
            public int Corner;          // which of the roof posts (0..RoofPosts-1)
            public int Side;            // on a balcony: -1 or 1, left or right of the opening
        }

        public const int RoofPosts = 5;

        /// <summary>The post of the n-th sniper (0 or 1) of a tower of 'levels' floors: the first mostly on the roof, the second somewhere else.</summary>
        public static Post PostOf(int seed, int index, int levels)
        {
            uint h = Hash(seed, 7);
            bool balconies = levels >= 2;
            bool firstRoof = !balconies || h % 100u < 70u;
            bool roof = index == 0 ? firstRoof : !firstRoof || !balconies || (h >> 8) % 100u < 25u;
            int corner = (int)((h >> 12) % RoofPosts);
            if (index > 0) corner = (corner + 2 + (int)((h >> 20) % 2u)) % RoofPosts;
            int top = Math.Max(0, levels - 1);
            int balconyFloors = Math.Max(1, Math.Min(levels - 1, HighestBalcony));
            int level = roof ? top : 1 + (int)((Hash(seed, 11 + index) >> 4) % (uint)balconyFloors);
            return new Post { Roof = roof, Level = level, Corner = corner, Side = (Hash(seed, 23 + index) & 1u) == 0 ? -1 : 1 };
        }

        /// <summary>The roof posts in the plan of the tower's top floor (dm), each 0.7 m inside the outer walls. The rooms are the plan's north-west, south-west and east ones,
        /// given as x0, z0, x1, z1.</summary>
        public static (int x, int z)[] RoofSpots(int[] northWest, int[] southWest, int[] east) => new[]
        {
            (east[2] - Inset, (east[1] + east[3]) / 2),
            (northWest[2], northWest[3] - Inset),
            (southWest[2], southWest[1] + Inset),
            (northWest[0] + Inset, northWest[1] + 35),
            (southWest[0] + Inset, southWest[1] + 65),
        };

        const int Inset = 7;

        static uint Hash(int seed, int salt)
        {
            unchecked
            {
                uint h = (uint)seed * 2654435761u ^ (uint)salt * 374761393u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return h ^ (h >> 16);
            }
        }
    }
}
