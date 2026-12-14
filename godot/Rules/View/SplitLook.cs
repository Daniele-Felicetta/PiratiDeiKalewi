using System;
using System.Collections.Generic;

namespace PryingEyes
{
    /// <summary>What the picture gives up when two to four players share one screen (GameSettings.More.cs, LightPool, Enemy.Budget.cs and
    /// DesertScatter apply it). The world is drawn once for each view, shadows included, so the cost grows with the number of players, while
    /// each view is smaller. Only what the frame probe (-perfsplit) found worth it is given up, all of it shadows: smaller shadow maps and
    /// simpler models made no difference, and the resolution is left alone (all the views together have the pixels of one). Nearer sun
    /// shadows made none in Unity and do in Godot, which culls and draws the casters again for each view's cascades. With one player, or
    /// with the setting off, everything is as before.</summary>
    public static class SplitLook
    {
        /// <summary>Is the picture lightened? Only when it is shared and the player wants it.</summary>
        public static bool Light(int views, bool wanted) => wanted && views > 1;

        /// <summary>Cascades of the sun's (and the moon's) shadow: each one draws the casters again.</summary>
        public static int Cascades(int alone, bool light) => light ? Math.Min(alone, 2) : alone;

        /// <summary>How far the sun's shadows reach, as a share of the full picture's reach. The far ones are a few pixels in a quarter of
        /// the screen, and the two cascades left come sharper nearer; Godot's probe found less no cheaper.</summary>
        public static float ShadowReach(bool light) => light ? 0.6f : 1f;

        /// <summary>Do the simpler copies of what the desert scatters about (rocks, plants, columns), drawn beyond 70 m, cast a shadow?</summary>
        public static bool FarSceneryShadows(bool light) => !light;

        /// <summary>The share of the bodies' shadow budget (Enemy.Budget.cs) that is left: about two people cast instead of four.</summary>
        public static float BodyShadows(bool light) => light ? 0.55f : 1f;

        /// <summary>How many lamps may cast a shadow in the full picture: each further player adds one.</summary>
        public static int LampShadows(int alone, int views) => views <= 1 ? alone : alone + views - 1;

        /// <summary>A player who has a casting lamp this near (m) needs no other.</summary>
        public const float LampNear = 6f;
        /// <summary>And at least this many cast in all.</summary>
        public const int LampsAtLeast = 2;

        /// <summary>The lamps that cast in the light picture. <paramref name="distance"/>[lamp * views + view] is how far each lamp that could
        /// cast is from each view (a lamp that casts already counted a little nearer, so that two as far as each other do not swap), and
        /// <paramref name="reach"/> how far a lamp may be to cast for a view. Players side by side share their lamps; one who has none within
        /// <see cref="LampNear"/> gets the nearest in reach; then the nearest to anyone, until there are <see cref="LampsAtLeast"/>.</summary>
        public static void PickLamps(IReadOnlyList<float> distance, int views, float reach, bool[] cast)
        {
            int lamps = views > 0 ? distance.Count / views : 0;
            Array.Clear(cast, 0, cast.Length);
            int picked = 0;
            for (int v = 0; v < views; v++)
            {
                int best = -1;
                bool lit = false;
                for (int l = 0; l < lamps; l++)
                {
                    float d = distance[l * views + v];
                    if (cast[l] && d <= LampNear) { lit = true; break; }
                    if (d <= reach && (best < 0 || d < distance[best * views + v])) best = l;
                }
                if (!lit && best >= 0 && !cast[best]) { cast[best] = true; picked++; }
            }
            while (picked < LampsAtLeast)
            {
                int best = -1;
                float near = float.MaxValue;
                for (int l = 0; l < lamps; l++)
                {
                    if (cast[l]) continue;
                    for (int v = 0; v < views; v++)
                        if (distance[l * views + v] < near) { near = distance[l * views + v]; best = l; }
                }
                if (best < 0 || near > reach) break;
                cast[best] = true;
                picked++;
            }
        }
    }
}
