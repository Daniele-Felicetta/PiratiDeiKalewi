using System;

namespace PryingEyes
{
    /// <summary>A point or a direction in the frame of a swimmer, seen from one arm: <see cref="Out"/> points away from the midline of the body (so the same numbers serve
    /// the left arm and the right one), <see cref="Up"/> and <see cref="Forward"/> are the way the swimmer faces. Metres for a point, a unit vector for a normal.</summary>
    public readonly struct SwimVec
    {
        public readonly float Out, Up, Forward;
        public SwimVec(float outward, float up, float forward) { Out = outward; Up = up; Forward = forward; }
        public float Length => (float)Math.Sqrt(Out * Out + Up * Up + Forward * Forward);
        public SwimVec Unit { get { float l = Length; return l > 1e-6f ? new SwimVec(Out / l, Up / l, Forward / l) : this; } }
        public static SwimVec operator +(SwimVec a, SwimVec b) => new SwimVec(a.Out + b.Out, a.Up + b.Up, a.Forward + b.Forward);
        public static SwimVec operator -(SwimVec a, SwimVec b) => new SwimVec(a.Out - b.Out, a.Up - b.Up, a.Forward - b.Forward);
        public static SwimVec operator *(SwimVec a, float s) => new SwimVec(a.Out * s, a.Up * s, a.Forward * s);
        public static SwimVec operator *(float s, SwimVec a) => a * s;
        public static SwimVec Lerp(SwimVec a, SwimVec b, float t) => a + (b - a) * Math.Max(0f, Math.Min(1f, t));
    }

    /// <summary>One arm at one moment of a stroke: where the wrist is, which way the palm faces and which way the elbow points.</summary>
    public readonly struct SwimArm
    {
        /// <summary>Where the wrist is, from the shoulder. <c>Up</c> is measured from the water surface for <see cref="SwimStroke.Crawl"/> and <see cref="SwimStroke.Tread"/>
        /// (the shoulder rides at the surface), from the shoulder for <see cref="SwimStroke.Pull"/>.</summary>
        public readonly SwimVec Wrist;
        /// <summary>The unit normal of the palm, the face that pushes the water.</summary>
        public readonly SwimVec Palm;
        /// <summary>The way the elbow points, away from the line from the shoulder to the wrist (not a unit vector).</summary>
        public readonly SwimVec Elbow;
        /// <summary>0 while the hand is in the water, 1 when it is clear of it: the hand relaxes and the elbow lifts.</summary>
        public readonly float Air;
        public SwimArm(SwimVec wrist, SwimVec palm, SwimVec elbow, float air) { Wrist = wrist; Palm = palm; Elbow = elbow; Air = air; }
        public static SwimArm Lerp(SwimArm a, SwimArm b, float t) => new SwimArm(SwimVec.Lerp(a.Wrist, b.Wrist, t),
            SwimVec.Lerp(a.Palm, b.Palm, t).Unit, SwimVec.Lerp(a.Elbow, b.Elbow, t), a.Air + (b.Air - a.Air) * Math.Max(0f, Math.Min(1f, t)));
    }

    /// <summary>The arms of a swimmer, as numbers (the first-person hands and the third-person body read the same ones, and the splashes are timed from them).
    /// <list type="bullet">
    /// <item><b>Crawl</b>, at the surface: eight keys round one arm's cycle, the other arm half a cycle behind. The hand enters ahead of the shoulder, drops into the catch with the forearm
    /// turning down, pulls under the chest with the palm to the back, pushes past the hip, leaves the water at the hip and comes forward with the elbow leading and the hand hanging
    /// relaxed just over the water. Every key is within 93% of the length of the arm (95% in the breaststroke), so the elbow is never locked straight (the desert lab checks it).</item>
    /// <item><b>Pull</b>, underwater: a breaststroke in seven keys (both arms alike): streamline, a sweep out, the catch with a high elbow, the sweep in, the hands under the chin, the thrust forward.</item>
    /// <item><b>Tread</b>, floating still: the hands scull beside the body.</item>
    /// </list></summary>
    public static class SwimStroke
    {
        /// <summary>The arm phase at which a hand coming from the air meets the water (the splash).</summary>
        public const float Catch = 0.035f;

        // Crawl: the wrist (out from the shoulder, up from the water, forward of the shoulder), the palm normal and the elbow direction, at phase i/8.
        static readonly SwimVec[] crawlWrist =
        {
            new SwimVec(0.10f, 0.05f, 0.50f),
            new SwimVec(0.12f, -0.20f, 0.44f),
            new SwimVec(0.16f, -0.31f, 0.26f),
            new SwimVec(0.16f, -0.31f, 0.00f),
            new SwimVec(0.19f, -0.20f, -0.24f),
            new SwimVec(0.27f, -0.02f, -0.36f),
            new SwimVec(0.33f, 0.13f, -0.03f),
            new SwimVec(0.20f, 0.15f, 0.40f)
        };

        static readonly SwimVec[] crawlPalm =
        {
            new SwimVec(0.55f, -0.80f, 0.20f),
            new SwimVec(0.35f, -0.55f, -0.55f),
            new SwimVec(0.15f, -0.25f, -0.95f),
            new SwimVec(-0.10f, -0.15f, -1.00f),
            new SwimVec(-0.15f, 0.25f, -0.95f),
            new SwimVec(-0.65f, 0.35f, -0.65f),
            new SwimVec(-0.60f, -0.20f, -0.65f),
            new SwimVec(0.15f, -0.90f, 0.15f)
        };

        static readonly SwimVec[] crawlElbow =
        {
            new SwimVec(0.50f, 0.20f, -0.20f),
            new SwimVec(0.55f, 0.45f, -0.35f),
            new SwimVec(0.60f, 0.55f, -0.50f),
            new SwimVec(0.55f, 0.30f, -0.60f),
            new SwimVec(0.45f, 0.35f, -0.30f),
            new SwimVec(0.45f, 0.65f, -0.55f),
            new SwimVec(0.55f, 1.00f, -0.45f),
            new SwimVec(0.55f, 0.70f, -0.20f)
        };

        // Pull: from the shoulder, at phase i/7.
        static readonly SwimVec[] pullWrist =
        {
            new SwimVec(-0.04f, -0.03f, 0.52f),
            new SwimVec(0.10f, -0.07f, 0.48f),
            new SwimVec(0.26f, -0.13f, 0.34f),
            new SwimVec(0.27f, -0.26f, 0.15f),
            new SwimVec(0.15f, -0.29f, 0.02f),
            new SwimVec(0.06f, -0.28f, 0.24f),
            new SwimVec(-0.02f, -0.15f, 0.40f)
        };

        static readonly SwimVec[] pullPalm =
        {
            new SwimVec(0.10f, -1.00f, 0.00f),
            new SwimVec(0.55f, -0.80f, -0.15f),
            new SwimVec(0.85f, -0.30f, -0.35f),
            new SwimVec(0.45f, -0.30f, -0.85f),
            new SwimVec(-0.20f, -0.20f, -0.95f),
            new SwimVec(-0.95f, -0.10f, -0.20f),
            new SwimVec(-0.35f, -0.90f, 0.00f)
        };

        static readonly SwimVec[] pullElbow =
        {
            new SwimVec(0.45f, 0.35f, -0.35f),
            new SwimVec(0.55f, 0.30f, -0.40f),
            new SwimVec(0.60f, 0.20f, -0.55f),
            new SwimVec(0.45f, 0.60f, -0.55f),
            new SwimVec(0.20f, 0.30f, -0.85f),
            new SwimVec(0.10f, 0.15f, -0.95f),
            new SwimVec(0.30f, 0.25f, -0.70f)
        };

        /// <summary>Strokes a second: faster with the effort.</summary>
        public static float Rate(float effort) => 0.46f + (0.88f - 0.46f) * Clamp01(effort);

        /// <summary>How much of the crawl a swimmer makes at an effort: 0 sculls in place, 1 strokes (smooth in between, so that a light push on the stick does not draw half a stroke).</summary>
        public static float Stroking(float effort) => Smooth(Clamp01((effort - 0.08f) / 0.62f));

        /// <summary>The phase of one arm (0 is the left, 1 the right): the arms are half a cycle apart.</summary>
        public static float ArmPhase(float phase, int arm) => Repeat(phase + arm * 0.5f);

        /// <summary>True when the stroke went through <paramref name="key"/> (an arm phase) between two overall phases.</summary>
        public static bool Crossed(float before, float after, int arm, float key)
        {
            float from = ArmPhase(before, arm);
            return Repeat(key - from) < Repeat(after - before);
        }

        /// <summary>The front crawl for the arm at <paramref name="armPhase"/>.</summary>
        public static SwimArm Crawl(float armPhase)
        {
            SwimVec wrist = Curve(crawlWrist, armPhase);
            float air = Smooth(Clamp01(wrist.Up / 0.14f));
            return new SwimArm(wrist, Curve(crawlPalm, armPhase).Unit, Curve(crawlElbow, armPhase), air);
        }

        /// <summary>The underwater breaststroke at <paramref name="phase"/> (the same for both arms).</summary>
        public static SwimArm Pull(float phase) =>
            new SwimArm(Curve(pullWrist, phase), Curve(pullPalm, phase).Unit, Curve(pullElbow, phase), 0f);

        /// <summary>Floating still: the hand sculls in a small ellipse beside the body, a hand's width under the water.</summary>
        public static SwimArm Tread(float armPhase)
        {
            float a = armPhase * 2f * (float)Math.PI, c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            return new SwimArm(new SwimVec(0.26f + 0.11f * c, -0.13f - 0.025f * s, 0.17f - 0.08f * c + 0.03f * s),
                new SwimVec(0.30f * c, -1f, 0.15f * s).Unit, new SwimVec(0.60f, -0.70f, -0.50f), 0f);
        }

        static float Clamp01(float x) => Math.Max(0f, Math.Min(1f, x));
        static float Repeat(float x) => x - (float)Math.Floor(x);
        static float Smooth(float t) => t * t * (3f - 2f * t);

        // A closed Catmull-Rom curve through the keys, one key per 1/n of the phase.
        static SwimVec Curve(SwimVec[] keys, float phase)
        {
            int n = keys.Length;
            float sample = Repeat(phase) * n;
            int i = (int)Math.Floor(sample);
            float t = sample - i, t2 = t * t, t3 = t2 * t;
            SwimVec a = keys[(i + n - 1) % n], b = keys[i % n], c = keys[(i + 1) % n], d = keys[(i + 2) % n];
            return 0.5f * ((2f * b) + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3);
        }
    }
}
