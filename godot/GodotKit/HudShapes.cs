using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Discs, arcs and small polygons for 2D that is drawn again every frame, such as a HUD, at a fraction of the cost of
    /// Godot's own. CanvasItem.DrawCircle, DrawArc and DrawColoredPolygon each make a polygon: a vertex buffer created on
    /// the GPU, freed again at the next redraw, and a draw call of its own. These draw textured rects and primitives
    /// instead, which the canvas renderer batches and which allocate nothing. The round edges are antialiased in small
    /// textures, one for each size, made the first time it is drawn.
    /// </summary>
    public static class HudShapes
    {
        private static readonly Dictionary<long, (ImageTexture texture, float half)> Bands = new();
        private static readonly Vector2[] Tri = new Vector2[3], TriUv = new Vector2[3];
        private static readonly Color[] OneColour = new Color[1];

        /// <summary>A filled circle, as DrawCircle draws it, with a smooth edge.</summary>
        public static void DrawDisc(this CanvasItem item, Vector2 center, float radius, Color color)
        {
            if (radius <= 0f) return;
            var (texture, half) = Band(radius, 0f);
            item.DrawTextureRect(texture, new Rect2(center - new Vector2(half, half), new Vector2(2f * half, 2f * half)), false, color);
        }

        /// <summary>
        /// A stretch of a ring <paramref name="width"/> wide centred on <paramref name="radius"/>, from one angle to the other
        /// (radians from +X towards +Y), as DrawArc draws it with antialiasing; a whole turn is the whole ring.
        /// </summary>
        public static void DrawArcBand(this CanvasItem item, Vector2 center, float radius, float from, float to, Color color, float width)
        {
            float span = Mathf.Min(Mathf.Abs(to - from), Mathf.Tau);
            if (span <= 1e-4f || radius <= 0f) return;
            from = Mathf.Min(from, to);
            var (texture, half) = Band(radius, Mathf.Max(width, 1f));
            if (span >= Mathf.Tau - 1e-3f)
            {
                item.DrawTextureRect(texture, new Rect2(center - new Vector2(half, half), new Vector2(2f * half, 2f * half)), false, color);
                return;
            }

            // slices of pie from the centre, at most a quarter turn each, over the ring's texture: the texture draws the round
            // edges, the slices' straight sides cut the ends. The far side of a slice lies outside the ring, and so does
            // the hole in the middle, both clear in the texture.
            int slices = Mathf.CeilToInt(span / (Mathf.Pi * 0.5f));
            float step = span / slices;
            float reach = half / Mathf.Cos(step * 0.5f);
            float toUv = 0.5f / half;
            var mid = new Vector2(0.5f, 0.5f);
            OneColour[0] = color;
            Tri[0] = center;
            TriUv[0] = mid;
            for (int i = 0; i < slices; i++)
            {
                float a0 = from + i * step, a1 = a0 + step;
                Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * reach, p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * reach;
                Tri[1] = center + p0;
                Tri[2] = center + p1;
                TriUv[1] = mid + p0 * toUv;
                TriUv[2] = mid + p1 * toUv;
                item.DrawPrimitive(Tri, OneColour, TriUv, texture);
            }
        }

        /// <summary>A filled triangle or convex (or fan-shaped, seen from the first point) quad; more points fall back to DrawColoredPolygon.</summary>
        public static void DrawSmallPolygon(this CanvasItem item, Vector2[] points, Color color)
        {
            if (points.Length < 3 || points.Length > 4)
            {
                item.DrawColoredPolygon(points, color);
                return;
            }
            OneColour[0] = color;
            item.DrawPrimitive(points, OneColour, Array.Empty<Vector2>());
        }

        /// <summary>The texture of a ring (or, with no width, a disc) drawn at one texel a unit, and half its side.</summary>
        private static (ImageTexture texture, float half) Band(float radius, float width)
        {
            int r4 = Mathf.RoundToInt(radius * 4f), w4 = Mathf.RoundToInt(width * 4f);
            long key = ((long)r4 << 24) | (uint)w4;
            if (Bands.TryGetValue(key, out var made)) return made;

            float r = r4 / 4f, w = w4 / 4f;
            float outer = w > 0f ? r + w * 0.5f : r, inner = w > 0f ? r - w * 0.5f : float.NegativeInfinity;
            int half = Mathf.CeilToInt(outer + 1.5f);
            int side = 2 * half;
            var pixels = new byte[side * side * 4];
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                {
                    float dx = x + 0.5f - half, dy = y + 0.5f - half;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    float cover = Math.Clamp(outer - d + 0.5f, 0f, 1f) * Math.Clamp(d - inner + 0.5f, 0f, 1f);
                    int at = (y * side + x) * 4;
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = 255;
                    pixels[at + 3] = (byte)MathF.Round(cover * 255f);
                }
            var texture = ImageTexture.CreateFromImage(Image.CreateFromData(side, side, false, Image.Format.Rgba8, pixels));
            made = (texture, half);
            Bands[key] = made;
            return made;
        }
    }
}
