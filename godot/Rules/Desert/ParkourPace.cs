using System;

namespace PryingEyes.Deserto
{
    /// <summary>The pace and the reach of the desert parkour (PlayerController.Parkour.cs), as numbers.
    /// <list type="bullet">
    /// <item><b>Hurry.</b> A climb move (a step up the courses of stone, round a corner, over the edge, through a window) takes its own time; with the run key held it takes <see cref="HurryScale"/> of it
    /// (a third less): 2.25 m/s of climbing become 3.3. The catch itself, the first grip, is never hurried. Nothing changes for anyone who does not hold the key.</item>
    /// <item><b>Reach.</b> How far from the hands a grip is looked for during a leap: <see cref="Near"/> for a plain jump, <see cref="Long"/> when the jump key was just pressed, a glide is on or a wall leap is
    /// going on (<see cref="Transfer"/>). A body that moves fast crosses that distance between two frames (20 m/s is 33 cm a frame at 60 fps and a metre a frame at 20), so the reach grows with the speed
    /// above <see cref="FastFrom"/>, by <see cref="PerSpeed"/> m for every m/s, up to <see cref="Max"/>: the leap off a bike or the end of a wingsuit dive catches the wall it flies at.</item>
    /// </list></summary>
    public static class ParkourPace
    {
        /// <summary>A hurried move lasts this share of its time.</summary>
        public const float HurryScale = 0.68f;
        /// <summary>The grip search distances (metres): plain jump, just pressed or gliding, wall leap; and the most it ever grows to.</summary>
        public const float Near = 0.96f, Long = 1.38f, Transfer = 1.62f, Max = 2.05f;
        /// <summary>Speed (m/s) above which the reach grows, and how much for every m/s more.</summary>
        public const float FastFrom = 5.5f, PerSpeed = 0.045f;

        /// <summary>The time of a climb move: the plain one, or the hurried one.</summary>
        public static float Seconds(float seconds, bool hurry) => hurry ? seconds * HurryScale : seconds;

        /// <summary>The grip search distance for a body that moves at <paramref name="speed"/> m/s (horizontal), starting from one of the three base distances.</summary>
        public static float Reach(float baseReach, float speed) => Math.Max(baseReach, Math.Min(Max, baseReach + PerSpeed * Math.Max(0f, speed - FastFrom)));

        const float CarryStart = 0.71f;

        /// <summary>Reserve part of the horizontal travel for the landing, where the player regains control.</summary>
        public static float MantleCarry(float exitSpeed, float seconds, float distance) =>
            Math.Min(0.20f, exitSpeed * seconds * (1f - CarryStart) / (2f * distance));

        public static float MantleAcross(float progress, float carry)
        {
            float step = Math.Min(1f, Math.Max(0f, (progress - 0.29f) / 0.50f));
            float tail = Math.Max(0f, (progress - CarryStart) / (1f - CarryStart));
            return (1f - carry) * step * step * (3f - 2f * step) + carry * tail * tail;
        }

        public static float SlideSpeed(float speed, float progress, float traction, float slope, float gravity,
            float sprint, float dt)
        {
            float drag = (1.4f + 3.7f * progress) * traction;
            return Math.Max(0f, Math.Min(Math.Max(speed, sprint * 1.45f), speed + (gravity * slope - drag) * dt));
        }

        public static float MantleTuck(float phase) => Ease(phase / 0.30f) * Ease((1f - phase) / 0.23f);

        public static float MantlePlant(float phase, bool vault, bool lead)
        {
            if (vault && !lead) return 0f;
            float start = lead ? 0.03f : 0.12f;
            float release = vault ? 0.47f : 0.53f;
            return Ease((phase - start) / (0.31f - start)) * Ease((0.82f - phase) / (0.82f - release));
        }

        static float Ease(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }
    }
}
