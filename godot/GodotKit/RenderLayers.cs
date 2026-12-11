using Godot;

namespace GodotKit
{
    /// <summary>
    /// Render layers for split screen: what only one player's camera may see (first-person hands and weapons)
    /// and what every camera but their own sees (their body). Lights are left alone, so a muzzle flash
    /// still lights the walls for everyone.
    /// </summary>
    public static class RenderLayers
    {
        /// <summary>The hands, weapon and arms of seat 0..3: layers 11 to 14.</summary>
        public static uint View(int seat) => 1u << (10 + seat);

        /// <summary>The body of seat 0..3 as the others see it: layers 15 to 18.</summary>
        public static uint Body(int seat) => 1u << (14 + seat);

        public static void Set(Node root, uint layers)
        {
            if (root == null || !GodotObject.IsInstanceValid(root)) return;
            if (root is GeometryInstance3D geometry) geometry.Layers = layers;
            int count = root.GetChildCount();
            for (int i = 0; i < count; i++) Set(root.GetChild(i), layers);
        }

        /// <summary>Everything, but not the other seats' hands and not this seat's own body unless seen from outside.</summary>
        public static uint CullMask(int seat, int seats, bool outside)
        {
            uint mask = 0xFFFFF;
            for (int other = 0; other < seats; other++)
                if (other != seat) mask &= ~View(other);
            if (!outside) mask &= ~Body(seat);
            return mask;
        }
    }
}
