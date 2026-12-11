namespace PryingEyes.Deserto
{
    /// <summary>Where the rolling bushes of the desert are born round a player, and when they go (DesertLife draws and moves them).</summary>
    public static class DesertWeeds
    {
        /// <summary>A bush is born this far upwind (m), and up to <see cref="BornAside"/> to either side.</summary>
        public const float BornUpMin = 70f, BornUpMax = 130f, BornAside = 90f;
        /// <summary>Beyond this it is taken away (m). More than the farthest birth.</summary>
        public const float Keep = 170f;

        /// <summary>Too far from whoever they live around, on the flat only. With the height counted too, from the flying island (170 m up) every bush was born already
        /// too far, went at once and was born again elsewhere: it looked like one bush jumping about at great speed.</summary>
        public static bool TooFar(float dx, float dz) => dx * dx + dz * dz > Keep * Keep;
    }
}
