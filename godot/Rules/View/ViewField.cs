using System;

namespace PryingEyes
{
    /// <summary>How wide the picture may be, as numbers (PlayerController.cs, PlayerController.Ride.cs and Pista/PistaCamera.cs do the rest). A camera is given the angle from the
    /// top of the picture to the bottom, but what the eye notices is the angle from the left edge to the right one, and that depends on the shape of the screen: the same 75 degrees
    /// are 107 across on a 16:9 monitor and 123 on a 3440x1440 one. A flat picture of a wide view stretches whatever is at its edges (a thing at the edge is drawn 1 / cos squared
    /// times longer, along the radius, than the same thing in the middle: 2.9 times at 107 degrees, 4.4 times at 123), and the run, the slide and the bike open the view even more.
    /// <list type="bullet">
    /// <item>The player's choice stays an angle from top to bottom (<see cref="MinVertical"/> to <see cref="MaxVertical"/>, <see cref="DefaultVertical"/>), and is shortened only where it
    /// would be wider than <see cref="MaxAcross"/> degrees across (<see cref="Standing"/>): on 16:9 the default is untouched, on 3440x1440 it is 115 across instead of 123.</item>
    /// <item>What opens the view for a moment (a sprint, a slide, a landing, the bike) is added on top and held under <see cref="MaxAcrossMoving"/> (<see cref="Moving"/>).</item>
    /// <item>The ceiling never cuts the picture below <see cref="MinVertical"/> degrees from top to bottom, so a window much wider than tall (a third of a screen shared by three) keeps
    /// a usable height and goes over the ceiling instead.</item>
    /// <item>Aiming keeps its zoom: the weapon's own angle is narrowed by the same share as the standing view was, and aiming never opens the view (<see cref="Aimed"/>).</item>
    /// </list></summary>
    public static class ViewField
    {
        /// <summary>The setting, in degrees from the top of the picture to the bottom (what Camera.fieldOfView takes). It used to run from 60 to 105 with 75 as the default.</summary>
        public const float MinVertical = 45f, MaxVertical = 75f, DefaultVertical = 70f;
        /// <summary>The widest the view may be across the picture (degrees) standing still or walking, and the widest while it opens (a sprint, a slide, a landing, the bike). The first ceiling was 105,
        /// which left 57 degrees from top to bottom on 3440x1440 (it was 75): the maintainer found the view too narrow, and 115 leaves 66.6 (the edges are stretched 3.5 times, against 4.4 at 123).</summary>
        public const float MaxAcross = 115f, MaxAcrossMoving = 120f;
        /// <summary>How many degrees the view opens on a bike at its top speed (it was 17: 136 degrees across on a 3440x1440 monitor).</summary>
        public const float RideOpening = 10f;

        const double Rad = Math.PI / 180.0;

        /// <summary>The angle across a picture <paramref name="aspect"/> times wider than tall (degrees) when the camera is given <paramref name="vertical"/> from top to bottom.</summary>
        public static float Across(float vertical, float aspect) => (float)(2.0 * Math.Atan(Math.Tan(vertical * 0.5 * Rad) * aspect) / Rad);

        /// <summary>The angle from top to bottom that gives <paramref name="across"/> degrees across a picture <paramref name="aspect"/> times wider than tall.</summary>
        public static float FromAcross(float across, float aspect) => (float)(2.0 * Math.Atan(Math.Tan(across * 0.5 * Rad) / aspect) / Rad);

        /// <summary>The angle <paramref name="vertical"/> from top to bottom, shortened if it would be wider than <paramref name="maxAcross"/> degrees across (never below
        /// <see cref="MinVertical"/>). A picture of no known shape (an aspect that is zero, infinite or not a number) is left as it is.</summary>
        public static float Held(float vertical, float aspect, float maxAcross)
        {
            if (!(aspect > 0.01f) || float.IsInfinity(aspect) || float.IsNaN(vertical)) return vertical;
            return Math.Min(vertical, Math.Max(MinVertical, FromAcross(maxAcross, aspect)));
        }

        /// <summary>The picture of a body that stands or walks: what the player chose, held under <see cref="MaxAcross"/>.</summary>
        public static float Standing(float chosen, float aspect) => Held(chosen, aspect, MaxAcross);

        /// <summary>The widest setting that still changes the picture on a screen of this shape: a wider choice is held at the ceiling and looks the same. The sliders end here, so that all
        /// of their travel does something (at 66.6 of <see cref="MaxVertical"/> on 3440x1440, at <see cref="MaxVertical"/> on 16:9 and narrower).</summary>
        public static float SliderMax(float aspect) => Standing(MaxVertical, aspect);

        /// <summary>The picture while the view opens or closes: the standing one plus <paramref name="opening"/> degrees (negative when it closes), held under <see cref="MaxAcrossMoving"/>.</summary>
        public static float Moving(float standing, float opening, float aspect) => Held(standing + opening, aspect, MaxAcrossMoving);

        /// <summary>The picture when a weapon is aimed in full: the weapon's own angle, narrowed by the same share as the standing picture was narrowed from what the player chose (so the
        /// aimed view is as much closer than the standing one as the weapon was designed to make it), and never wider than the standing picture (aiming does not open the view).</summary>
        public static float Aimed(float weaponAngle, float chosen, float standing)
        {
            double chosenHalf = Math.Tan(chosen * 0.5 * Rad), standingHalf = Math.Tan(standing * 0.5 * Rad);
            double share = chosenHalf > 1e-6 && standingHalf < chosenHalf ? standingHalf / chosenHalf : 1.0;       // 1 when nothing was cut
            float angle = (float)(2.0 * Math.Atan(share * Math.Tan(weaponAngle * 0.5 * Rad)) / Rad);
            return Math.Min(angle, standing);
        }
    }
}
