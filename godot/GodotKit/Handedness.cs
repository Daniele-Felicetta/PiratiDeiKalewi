using Godot;

namespace GodotKit
{
    /// <summary>
    /// The world is laid out in the left-handed coordinates of the engine it comes from, used as they are, while Godot is
    /// right-handed: so every camera that looks at the world is mirrored (<c>Scale = Handedness.Mirror</c>). The renderer,
    /// UnprojectPosition and the 3D audio follow the camera. What follows for code:
    /// <list type="bullet">
    /// <item>on the screen, the right-hand side of a body that looks along -Z is its -X, and a positive yaw turns it to
    /// its right;</item>
    /// <item>a model or a line of text standing in the world is mirrored back (<c>Scale = Handedness.Mirror</c>), or it
    /// comes out backwards; what a camera carries needs nothing;</item>
    /// <item>a billboard takes the camera's own axes, so its material must draw both sides;</item>
    /// <item>a rotation cannot be read off a camera's basis: use its axes.</item>
    /// </list>
    /// </summary>
    public static class Handedness
    {
        public static readonly Vector3 Mirror = new(-1f, 1f, 1f);
    }
}
