using System;

namespace PryingEyes.Deserto
{
    /// <summary>Arcade flight speeds in metres per second, and the ceiling above the sand.</summary>
    public static class DesertFlight
    {
        public const float TakeoffSpeed = 18f, TopSpeed = 38f, ClimbSpeed = 7f, Ceiling = 110f;
        const float StallSpeed = 14f;

        public static float ForwardSpeed(float speed, float throttle, bool grounded, float dt)
        {
            speed = Math.Max(0f, speed);
            if (throttle > 0.05f)
                return Math.Min(TopSpeed, speed + 9f * throttle * (1f - speed / TopSpeed) * dt);
            float drag = throttle < -0.05f ? -throttle * (grounded ? 14f : 4f) : grounded ? 2.2f : 0.65f;
            return Math.Max(0f, speed - drag * dt);
        }

        public static float VerticalSpeed(float speed, bool grounded, bool climb, bool descend, float headroom)
        {
            if (grounded && (!climb || descend || speed < TakeoffSpeed || headroom <= 0f)) return -4f;
            if (descend || speed < StallSpeed) return -5f;
            if (climb && speed >= TakeoffSpeed) return Math.Clamp(headroom * 2f, 0f, ClimbSpeed);
            return 0f;
        }

        /// <summary>The ceiling over the sand is far under the flying island: within <see cref="IslandReach"/> of the middle of its plateau (measured on the flat) a plane that is in the air may climb to
        /// <see cref="IslandClearance"/> over its deck, so that it can come back and land on the runway. A plane that rolls on the deck does not lift off it: it flies off the end of the runway.</summary>
        public const float IslandReach = 500f, IslandClearance = 40f;

        /// <summary>How high a plane may climb (a world height): over the sand at <paramref name="sandY"/>, and near the flying island whose deck is at <paramref name="deckY"/>
        /// (<paramref name="fromIsland"/> metres on the flat from the middle of the plateau; a huge number where there is no island).</summary>
        public static float CeilingAt(float sandY, float deckY, float fromIsland, bool grounded)
        {
            float open = sandY + Ceiling;
            return !grounded && fromIsland <= IslandReach ? Math.Max(open, deckY + IslandClearance) : open;
        }
    }
}
