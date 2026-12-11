using System;

namespace PryingEyes.Deserto
{
    /// <summary>What a landing is worth in the desert, as numbers (PlayerController.Landing.cs does the rest). On foot the body used to stop at once whatever it came down from: a leap off a bike at 100 km/h
    /// was braked to a walk in a quarter of a second, with no sound, no dust and no movement of the view. Now a landing from a real drop is felt (the view dips, the ground thuds and rises in dust), the speed
    /// of a fast body is not thrown away in one frame, and the first landing after a leap off a bike is a roll.
    /// <list type="bullet">
    /// <item>The measure is the downward speed at the moment of contact, in m/s. An ordinary jump comes down at 4.6 m/s and a step off a stair at less, and neither is felt (<see cref="FeltFrom"/>); a drop of
    /// 1.7 m is the first that is, and 7.8 m (16.5 m/s) is the hardest (<see cref="FullAt"/>: the fall is capped at 22 m/s and the effects stop growing before it).</item>
    /// <item>For <see cref="CarrySeconds"/> after a felt landing, a roll, or any flight that ends faster than <see cref="CarryMinSpeed"/>, the body slows by <see cref="CarryBrake"/> m/s squared (15, a tenth
    /// of the 118 a walking body brakes with) and by a fifth of the friction when no key is pressed: a leap or a glide goes on as a run instead of ending against the ground.</item>
    /// </list></summary>
    public static class DesertLanding
    {
        /// <summary>Downward speed (m/s) from which a landing is felt, and at which it is the hardest.</summary>
        public const float FeltFrom = 5.5f, FullAt = 16.5f;
        /// <summary>The over-speed brake (m/s squared) while the speed is carried, and the share of the ground friction that is left when no key is pressed.</summary>
        public const float CarryBrake = 15f, CarryFriction = 0.22f;
        /// <summary>The roll: how long the slide lasts (seconds) and the slowest horizontal speed (m/s) at which a landing rolls.</summary>
        public const float RollSeconds = 0.9f, RollMinSpeed = 4f;
        /// <summary>A body that comes down faster than this (m/s: a sprint is 5.9) carries its speed even when the fall is too soft to be felt: a wingsuit that glides in flat, a long leap.</summary>
        public const float CarryMinSpeed = 7f;
        /// <summary>The view comes back from a landing at this rate (per second, exponential).</summary>
        public const float Recovery = 7f;

        public static bool Felt(float fall) => fall > FeltFrom;

        /// <summary>0 at the lightest felt landing, 1 at the hardest.</summary>
        public static float Strength(float fall) => Math.Min(1f, Math.Max(0f, (fall - FeltFrom) / (FullAt - FeltFrom)));

        /// <summary>How far the eye drops (metres): 4 cm to 20 cm.</summary>
        public static float Dip(float strength) => 0.04f + 0.16f * strength;

        /// <summary>How far the view nods (degrees): 1.5 to 6.</summary>
        public static float Nod(float strength) => 1.5f + 4.5f * strength;

        /// <summary>The loudness of the thud (0..1, a footstep at full volume is 0.38).</summary>
        public static float Volume(float strength) => 0.35f + 0.5f * strength;

        /// <summary>Seconds in which the speed is carried after a landing: 0.3 s for the lightest, 0.7 s for the hardest or for a body that runs at more than 8 m/s (the roll lasts longer than that
        /// and sets its own).</summary>
        public static float CarrySeconds(float strength, float speed) => 0.3f + 0.4f * (speed > 8f ? 1f : strength);

        /// <summary>Whether a landing rolls: the leap off a bike arms it, and the body must be going fast enough for a roll to make sense.</summary>
        public static bool Rolls(bool armed, float speed) => armed && speed >= RollMinSpeed;

        /// <summary>Whether the speed of a landing is carried although the fall is not felt (see <see cref="CarryMinSpeed"/>).</summary>
        public static bool Carries(float speed) => speed >= CarryMinSpeed;
    }
}
