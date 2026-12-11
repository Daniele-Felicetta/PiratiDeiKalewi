#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>
    /// The paper plan of a catacomb level for the minimap and the big map: rooms inked on the paper, the doorways left
    /// open, shut doors in red and the way on in green. North (+Z) is up, like the desert's paper.
    /// </summary>
    public static class DungeonMapPainter
    {
        private const float PxPerMetre = 6f;
        private static readonly Color Floor = new(0.74f, 0.66f, 0.52f, 1f);
        private static readonly Color Wall = new(0.20f, 0.13f, 0.08f, 1f);
        private static readonly Color Shut = new(0.72f, 0.12f, 0.08f, 1f);
        private static readonly Color Way = new(0.30f, 0.55f, 0.28f, 1f);

        /// <param name="centre">World XZ of the picture's middle.</param>
        /// <param name="size">How many metres of the world the picture covers.</param>
        public static Texture2D Paint(Plan plan, IReadOnlyList<LockedDoorNode> doors, out Vector2 centre, out Vector2 size)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var r in plan.rooms)
            {
                if (r.Open) continue;
                x0 = MathF.Min(x0, r.x0 * 0.1f);
                z0 = MathF.Min(z0, r.z0 * 0.1f);
                x1 = MathF.Max(x1, r.x1 * 0.1f);
                z1 = MathF.Max(z1, r.z1 * 0.1f);
            }
            x0 -= 1f; z0 -= 1f; x1 += 1f; z1 += 1f;
            centre = new Vector2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
            size = new Vector2(x1 - x0, z1 - z0);

            var image = Image.CreateEmpty((int)MathF.Ceiling(size.X * PxPerMetre), (int)MathF.Ceiling(size.Y * PxPerMetre), false, Image.Format.Rgba8);
            float left = x0, top = z1;
            void Fill(float ax0, float az0, float ax1, float az1, Color c)
            {
                int px = (int)MathF.Round((ax0 - left) * PxPerMetre), py = (int)MathF.Round((top - az1) * PxPerMetre);
                int w = Math.Max(1, (int)MathF.Round((ax1 - ax0) * PxPerMetre)), h = Math.Max(1, (int)MathF.Round((az1 - az0) * PxPerMetre));
                image.FillRect(new Rect2I(px, py, w, h), c);
            }
            // a stretch of wall line (metres along it), 0.4 m thick
            void Along(bool alongX, float line, float from, float to, Color c)
            {
                if (alongX) Fill(from, line - 0.2f, to, line + 0.2f, c);
                else Fill(line - 0.2f, from, line + 0.2f, to, c);
            }

            foreach (var r in plan.rooms)
            {
                if (r.Open) continue;
                float rx0 = r.x0 * 0.1f, rz0 = r.z0 * 0.1f, rx1 = r.x1 * 0.1f, rz1 = r.z1 * 0.1f;
                Fill(rx0, rz0, rx1, rz1, Floor);
                Along(true, rz0, rx0, rx1, Wall);
                Along(true, rz1, rx0, rx1, Wall);
                Along(false, rx0, rz0, rz1, Wall);
                Along(false, rx1, rz0, rz1, Wall);
            }
            foreach (var o in plan.openings)
            {
                if (o.b < 0 || o.sill > 0.05f) continue; // windows are not a way through
                Along(o.alongX, o.line * 0.1f, o.Lo * 0.1f, o.Hi * 0.1f, Floor);
            }
            foreach (var door in doors)
                if (!door.Opened && door.Opening is { } o)
                    Along(o.alongX, o.line * 0.1f, o.Lo * 0.1f, o.Hi * 0.1f, Shut);
            if (plan.exit >= 0 && plan.exit < plan.rooms.Count)
            {
                var r = plan.rooms[plan.exit];
                Fill(r.x0 * 0.1f + 0.4f, r.z0 * 0.1f + 0.4f, r.x1 * 0.1f - 0.4f, r.z1 * 0.1f - 0.4f, Way);
            }
            return ImageTexture.CreateFromImage(image);
        }
    }
}
