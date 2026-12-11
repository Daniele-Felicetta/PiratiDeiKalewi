using Godot;

namespace GodotKit
{
    /// <summary>
    /// A lamp without shadows shines through walls and floors: a stair lantern lights the outside of its tower.
    /// <see cref="Pooled"/> puts it out for each camera farther than its reach plus a margin, and its shadow farther
    /// than a few metres, which is what a light pool does by hand, with the engine's own distance fade.
    /// </summary>
    public static class Lamps
    {
        /// <summary>Metres past its reach at which a lamp is gone.</summary>
        public const float Margin = 14f;
        /// <summary>Metres past which a lamp casts no shadow.</summary>
        public const float ShadowReach = 11f;
        private const float Fade = 4f;

        /// <summary>For omni and spot lamps; call after the range is set.</summary>
        public static T Pooled<T>(this T lamp) where T : Light3D
        {
            float range = lamp is OmniLight3D omni ? omni.OmniRange : lamp is SpotLight3D spot ? spot.SpotRange : 0f;
            lamp.DistanceFadeEnabled = true;
            lamp.DistanceFadeBegin = range + Margin - Fade;
            lamp.DistanceFadeLength = Fade;
            lamp.DistanceFadeShadow = ShadowReach;
            return lamp;
        }
    }
}
