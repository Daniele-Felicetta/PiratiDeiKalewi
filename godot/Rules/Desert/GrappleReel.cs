using System;

namespace PryingEyes
{
    public static class GrappleReel
    {
        public const float StopDistance = 1.12f;
        /// <summary>The fastest the winch pulls (m/s) and how hard it brakes (m/s^2); the rope of the flying island is ridden with the same (<see cref="Deserto.DesertIsland.LineSpeed"/>).</summary>
        public const float TopSpeed = 20f, Brake = 58f;
        const float Pull = 36f;

        public static float Advance(float closingSpeed, float distance, float dt)
        {
            // Allow for this frame's travel as well as the remaining braking distance.
            float step = Brake * dt;
            float remaining = Math.Max(0f, distance - StopDistance);
            float target = Math.Min(TopSpeed, MathF.Sqrt(step * step + 2f * Brake * remaining) - step);
            return closingSpeed < target
                ? Math.Min(target, closingSpeed + Pull * dt)
                : Math.Max(target, closingSpeed - step);
        }
    }
}
