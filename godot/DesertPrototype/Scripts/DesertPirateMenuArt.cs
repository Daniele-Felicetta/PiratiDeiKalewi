using System;
using System.Collections.Generic;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// How Pirati dei Kalewi's menus look: the desert at dusk, with island-ships hanging in the sky on the ropes of their
    /// crews, and the pages written on patches of sailcloth (stitched seams, brass grommets at the corners) in tar-black
    /// ink with a signal-flag red. The main page has the game's own picture: the player's island-ship, sails set, its haul
    /// ropes running down to the men on the dunes. Everything keeps still when the player turns movement off.
    /// </summary>
    internal static class PirateMenuLook
    {
        public static readonly Color SkyTop = new(0.11f, 0.094f, 0.19f);
        public static readonly Color SkyMid = new(0.40f, 0.19f, 0.19f);
        public static readonly Color Ember = new(0.80f, 0.40f, 0.20f);
        public static readonly Color Horizon = new(0.96f, 0.68f, 0.36f);
        public static readonly Color Sailcloth = new(0.85f, 0.785f, 0.635f);
        public static readonly Color Tar = new(0.17f, 0.10f, 0.06f);
        public static readonly Color Signal = new(0.61f, 0.165f, 0.09f);
        public static readonly Color Rope = new(0.62f, 0.47f, 0.28f);
        public static readonly Color Grommet = new(0.72f, 0.56f, 0.30f);

        public static MenuPalette Palette() => new()
        {
            Accent = Signal,
            Ink = Tar,
            Dim = new Color(0.37f, 0.27f, 0.17f),
            Warn = new Color(0.66f, 0.11f, 0.07f),
            Plate = new Color(0.48f, 0.37f, 0.22f, 0.13f),
            Chosen = new Color(0.20f, 0.115f, 0.07f, 0.95f),
            ChosenInk = new Color(0.95f, 0.89f, 0.74f),
            Edge = new Color(0.30f, 0.19f, 0.10f, 0.50f),
            FrameAccent = new Color(1f, 0.82f, 0.55f),
            FrameDim = new Color(0.95f, 0.87f, 0.75f, 0.85f),
            Note = new Color(0.68f, 0.42f, 0.16f),
            Well = new Color(0.30f, 0.20f, 0.11f, 0.30f),
            SerifFonts = new[] { "Palatino Linotype", "Book Antiqua", "Palatino", "Georgia", "serif" },
            UtilityFonts = new[] { "Palatino Linotype", "Book Antiqua", "Palatino", "Georgia", "serif" }
        };

        // a repeatable number in -1..1
        public static float Noise(float i, float seed) => Mathf.PosMod(Mathf.Sin(i * 12.9898f + seed * 78.233f) * 43758.547f, 1f) * 2f - 1f;
    }

    /// <summary>Behind every page: the sky at dusk, the low sun, streaks of cloud, far island-ships bobbing on their ropes,
    /// three ranks of dunes; and on it the sailcloth of the page open (a tall patch at the left of the main page and a
    /// note pinned under its picture; one large patch, under a shade of the dusk, for the others).</summary>
    public sealed partial class PirateBackdrop : Control
    {
        public PauseMenuHud Menu;
        private float _time;
        private MenuScreen _drawnFor = MenuScreen.Hidden;

        private bool Moving => Menu.Settings.MotionIntensity > 0.01f;

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            bool screenChanged = Menu.CurrentScreen != _drawnFor;
            if (Moving) _time += (float)delta;
            if (!screenChanged && !Moving) return;
            QueueRedraw();
        }

        public override void _Draw()
        {
            _drawnFor = Menu.CurrentScreen;
            Vector2 size = Size;
            if (size.X < 1f || size.Y < 1f) return;
            float k = Mathf.Max(0.25f, Mathf.Min(size.X / 1280f, size.Y / 720f));
            Vector2 origin = ((size - new Vector2(1280f, 720f) * k) * 0.5f).Round();
            Vector2 P(float x, float y) => origin + new Vector2(x, y) * k;
            float t = Moving ? _time : 0f;

            // the sky, darker up high and burning at the horizon
            float horizonY = P(0f, 520f).Y;
            (float at, Color c)[] stops = { (0f, PirateMenuLook.SkyTop), (0.42f, PirateMenuLook.SkyMid), (0.78f, PirateMenuLook.Ember), (1f, PirateMenuLook.Horizon) };
            for (int i = 0; i + 1 < stops.Length; i++)
            {
                float y0 = stops[i].at * horizonY, y1 = stops[i + 1].at * horizonY;
                DrawPolygon(new[] { new Vector2(0f, y0), new Vector2(size.X, y0), new Vector2(size.X, y1), new Vector2(0f, y1) },
                    new[] { stops[i].c, stops[i].c, stops[i + 1].c, stops[i + 1].c });
            }
            DrawRect(new Rect2(0f, horizonY, size.X, size.Y - horizonY), PirateMenuLook.Horizon);

            // the sun going down behind the island-ship, its god rays and its glow
            // subtle dusk stars in the upper sky
            for (int i = 0; i < 32; i++)
            {
                float sx = (0.5f + 0.49f * PirateMenuLook.Noise(i, 51f)) * 1280f;
                float sy = (0.04f + 0.28f * Mathf.Abs(PirateMenuLook.Noise(i, 63f))) * 720f;
                float twinkle = 0.45f + 0.55f * Mathf.Sin(t * (1.2f + (i % 5) * 0.4f) + i * 2.1f);
                float alpha = (1f - sy / 250f) * 0.55f * twinkle;
                if (alpha > 0.04f)
                    DrawCircle(P(sx, sy), (0.9f + (i % 3) * 0.35f) * k, new Color(1f, 0.94f, 0.80f, alpha));
            }
            Vector2 sun = P(1060f, 488f);
            for (int i = 0; i < 7; i++)
            {
                float a = -Mathf.Pi * 0.95f + i * 0.27f + Mathf.Sin(t * 0.12f + i) * 0.025f;
                float spread = 0.045f + (i % 2) * 0.02f;
                float reach = (360f + (i % 3) * 110f) * k;
                DrawColoredPolygon(new[]
                {
                    sun,
                    sun + Vector2.FromAngle(a - spread) * reach,
                    sun + Vector2.FromAngle(a + spread) * reach
                }, new Color(1f, 0.82f, 0.48f, 0.026f));
            }
            for (int i = 8; i >= 1; i--)
                DrawCircle(sun, (34f + i * 26f) * k, new Color(1f, 0.78f, 0.45f, 0.038f));
            DrawCircle(sun, 34f * k, new Color(1f, 0.92f, 0.70f));

            // long streaks of cloud, lit from below
            for (int i = 0; i < 9; i++)
            {
                float y = 90f + i * 41f + PirateMenuLook.Noise(i, 3f) * 12f;
                float w = 260f + 180f * Mathf.Abs(PirateMenuLook.Noise(i, 7f));
                float x = Mathf.PosMod(PirateMenuLook.Noise(i, 11f) * 900f + 640f + t * (3f + i * 0.6f), 1280f + w) - w * 0.5f;
                var glow = new Color(1f, 0.66f, 0.50f, 0.05f + 0.035f * i / 8f);
                Cloud(P(x, y), w * k, (5f + i * 0.6f) * k, glow);
            }

            // far island-ships, each held by its ropes over the dunes
            FarIsland(P(170f, 232f + Bob(t, 0.4f) * 3f), 0.55f * k, t, 1f);
            FarIsland(P(640f, 150f + Bob(t, 1.7f) * 2f), 0.32f * k, t, 2f);
            FarIsland(P(1215f, 268f + Bob(t, 2.6f) * 2.5f), 0.42f * k, t, 3f);

            // three ranks of dunes with warm dusk rim light along their crests
            Dunes(size, origin, k, 520f, 16f, 0.012f, 1f, new Color(0.67f, 0.36f, 0.22f), new Color(1f, 0.76f, 0.44f, 0.28f));
            Dunes(size, origin, k, 572f, 22f, 0.009f, 2f, new Color(0.45f, 0.22f, 0.15f), new Color(0.95f, 0.60f, 0.32f, 0.22f));
            Dunes(size, origin, k, 640f, 26f, 0.006f, 3f, new Color(0.24f, 0.12f, 0.085f), new Color(0.75f, 0.42f, 0.24f, 0.16f));

            // wind-borne desert sand motes and warm embers drifting obliquely
            for (int i = 0; i < 42; i++)
            {
                float speed = 18f + (i % 5) * 9f;
                float u = Mathf.PosMod(PirateMenuLook.Noise(i, 81f) * 640f + 640f + t * speed, 1340f) - 30f;
                float v = Mathf.PosMod(PirateMenuLook.Noise(i, 92f) * 360f + 360f - t * (speed * 0.22f) + Mathf.Sin(t * 1.1f + i) * 10f, 740f) - 10f;
                bool ember = i % 5 == 0;
                float a = (ember ? 0.42f : 0.22f) * (0.6f + 0.4f * Mathf.Sin(t * 2.4f + i));
                Color c = ember ? new Color(1f, 0.68f, 0.30f, a) : new Color(0.98f, 0.86f, 0.64f, a);
                DrawCircle(P(u, v), (ember ? 1.8f : 1.1f) * k, c);
            }

            // the sailcloth of the page
            switch (Menu.CurrentScreen)
            {
                case MenuScreen.Hidden:
                    break;
                case MenuScreen.Main:
                    Sailcloth(P, k, new Rect2(56f, 84f, 494f, 560f), 1f, seal: true);
                    Sailcloth(P, k, new Rect2(626f, 536f, 584f, 116f), 4f, seal: false);
                    break;
                case MenuScreen.Pause:
                    // a narrow patch for a short list; leaving and falling a wide low one: no empty cloth round them
                    DrawRect(new Rect2(Vector2.Zero, size), new Color(0.07f, 0.04f, 0.06f, 0.42f));
                    Sailcloth(P, k, new Rect2(330f, 74f, 620f, 580f), 5f, seal: false);
                    break;
                case MenuScreen.LeaveConfirm:
                case MenuScreen.Death:
                    DrawRect(new Rect2(Vector2.Zero, size), new Color(0.07f, 0.04f, 0.06f, 0.42f));
                    Sailcloth(P, k, new Rect2(160f, 104f, 960f, 420f), 6f, seal: false);
                    break;
                default:
                    DrawRect(new Rect2(Vector2.Zero, size), new Color(0.07f, 0.04f, 0.06f, 0.42f));
                    Sailcloth(P, k, new Rect2(64f, 66f, 1152f, 600f), 2f, seal: false);
                    break;
            }
        }

        private static float Bob(float t, float phase) => Mathf.Sin(t * 0.45f + phase);

        private void Cloud(Vector2 centre, float width, float height, Color colour)
        {
            var points = new Vector2[24];
            for (int i = 0; i < points.Length; i++)
            {
                float a = i * Mathf.Tau / points.Length;
                points[i] = centre + new Vector2(Mathf.Cos(a) * width * 0.5f, Mathf.Sin(a) * height * (Mathf.Sin(a) > 0f ? 0.5f : 1f));
            }
            DrawColoredPolygon(points, colour);
        }

        // a small island-ship seen far off: its rock, its deck, a mast and a sail, and two ropes down to the sand
        private void FarIsland(Vector2 at, float s, float t, float seed)
        {
            var dusk = new Color(0.27f, 0.14f, 0.17f, 0.92f);
            var rope = new Color(0.27f, 0.14f, 0.17f, 0.55f);
            DrawLine(at + new Vector2(-120f, 40f) * s, at + new Vector2(-250f, 520f) * s, rope, Mathf.Max(1f, s * 2f), true);
            DrawLine(at + new Vector2(110f, 40f) * s, at + new Vector2(200f, 540f) * s, rope, Mathf.Max(1f, s * 2f), true);
            var rock = new List<Vector2>();
            for (int i = 0; i <= 10; i++) rock.Add(at + new Vector2(-150f + i * 30f, PirateMenuLook.Noise(i, seed) * 4f) * s);
            for (int i = 9; i >= 1; i--)
            {
                float x = -150f + i * 30f, depth = 150f * (1f - Mathf.Pow(Mathf.Abs(x) / 150f, 1.6f));
                rock.Add(at + new Vector2(x + PirateMenuLook.Noise(i, seed + 5f) * 8f, 20f + depth + PirateMenuLook.Noise(i, seed + 9f) * 18f) * s);
            }
            DrawColoredPolygon(rock.ToArray(), dusk);
            DrawRect(new Rect2(at + new Vector2(-90f, -28f) * s, new Vector2(150f, 28f) * s), dusk);
            DrawLine(at + new Vector2(-10f, -28f) * s, at + new Vector2(-10f, -170f) * s, dusk, Mathf.Max(1f, 4f * s), true);
            float fill = Mathf.Sin(t * 0.7f + seed) * 6f;
            DrawColoredPolygon(new[]
            {
                at + new Vector2(-60f, -150f) * s, at + new Vector2(40f, -150f) * s,
                at + new Vector2(46f + fill, -95f) * s, at + new Vector2(-66f + fill, -95f) * s
            }, new Color(0.45f, 0.26f, 0.24f, 0.9f));
            // warm tiny lantern glows along the far deck
            float glow = 0.7f + 0.3f * Mathf.Sin(t * 4.2f + seed * 3f);
            DrawCircle(at + new Vector2(-68f, -14f) * s, 5.5f * s, new Color(1f, 0.72f, 0.32f, 0.22f * glow));
            DrawCircle(at + new Vector2(-68f, -14f) * s, 2.2f * s, new Color(1f, 0.88f, 0.55f, 0.85f * glow));
            DrawCircle(at + new Vector2(48f, -14f) * s, 4.5f * s, new Color(1f, 0.72f, 0.32f, 0.18f * glow));
        }

        private void Dunes(Vector2 size, Vector2 origin, float k, float baseY, float amplitude, float frequency, float seed, Color colour, Color rim)
        {
            var points = new List<Vector2> { new(0f, size.Y) };
            var crest = new List<Vector2>();
            for (float x = 0f; x <= size.X + 8f; x += 8f)
            {
                float u = (x - origin.X) / k;
                float y = baseY + Mathf.Sin(u * frequency + seed * 2.1f) * amplitude + Mathf.Sin(u * frequency * 2.7f + seed) * amplitude * 0.35f;
                var pt = new Vector2(x, origin.Y + y * k);
                points.Add(pt);
                crest.Add(pt);
            }
            points.Add(size);
            DrawColoredPolygon(points.ToArray(), colour);
            if (crest.Count >= 2) DrawPolyline(crest.ToArray(), rim, Mathf.Max(1.2f, 2f * k), true);
        }

        // a patch of sailcloth: a shadow, frayed edges, the weave, the seams of its panels, a stitched hem and a brass
        // grommet at each corner with a short tail of rope; the main page's carries the red wax seal of the crew
        private void Sailcloth(Func<float, float, Vector2> P, float k, Rect2 r, float seed, bool seal)
        {
            Vector2[] Edge(float inset, float amp)
            {
                var points = new List<Vector2>();
                void Side(Vector2 a, Vector2 b, float s)
                {
                    Vector2 along = b - a;
                    int n = Mathf.Max(2, (int)(along.Length() / 14f));
                    var normal = new Vector2(along.Y, -along.X).Normalized();
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 p = a + along * (i / (float)n);
                        points.Add(P(p.X, p.Y) + normal * PirateMenuLook.Noise(i, seed * 13f + s) * amp * k);
                    }
                }
                Vector2 tl = r.Position + new Vector2(inset, inset), br = r.End - new Vector2(inset, inset);
                Vector2 tr = new(br.X, tl.Y), bl = new(tl.X, br.Y);
                Side(tl, tr, 1f);
                Side(tr, br, 2f);
                Side(br, bl, 3f);
                Side(bl, tl, 4f);
                return points.ToArray();
            }

            Vector2[] outline = Edge(0f, 1.6f);
            var shadow = new Vector2[outline.Length];
            for (int i = 0; i < outline.Length; i++) shadow[i] = outline[i] + new Vector2(7f, 9f) * k;
            DrawColoredPolygon(shadow, new Color(0.08f, 0.04f, 0.03f, 0.40f));
            DrawColoredPolygon(outline, PirateMenuLook.Sailcloth.Darkened(0.12f));
            DrawColoredPolygon(Edge(3f, 1.2f), PirateMenuLook.Sailcloth);

            // the weave and a few weathered stains
            var thread = new Color(0.35f, 0.25f, 0.14f, 0.045f);
            for (float y = r.Position.Y + 8f; y < r.End.Y - 6f; y += 4f)
                DrawLine(P(r.Position.X + 6f, y), P(r.End.X - 6f, y), thread, 1f);
            for (int i = 0; i < 5; i++)
            {
                var at = new Vector2(r.Position.X + r.Size.X * (0.5f + 0.42f * PirateMenuLook.Noise(i, seed + 20f)),
                    r.Position.Y + r.Size.Y * (0.5f + 0.42f * PirateMenuLook.Noise(i, seed + 30f)));
                DrawCircle(P(at.X, at.Y), (18f + 30f * Mathf.Abs(PirateMenuLook.Noise(i, seed + 40f))) * k, new Color(0.50f, 0.33f, 0.14f, 0.012f));
            }

            // the seams between the panels of cloth, sewn with a running stitch
            var seam = new Color(0.30f, 0.20f, 0.11f, 0.13f);
            float panel = r.Size.X > 700f ? 382f : 250f;
            for (float x = r.Position.X + panel; x < r.End.X - 40f; x += panel)
            {
                DrawLine(P(x, r.Position.Y + 6f), P(x, r.End.Y - 6f), seam, Mathf.Max(1f, k));
                for (float y = r.Position.Y + 14f; y < r.End.Y - 14f; y += 12f)
                    DrawLine(P(x + 4f, y), P(x + 4f, y + 6f), seam, Mathf.Max(1f, k));
            }

            // the hem: a stitched line round the patch
            var stitch = new Color(0.22f, 0.13f, 0.07f, 0.55f);
            Rect2 hem = r.Grow(-11f);
            void Stitches(Vector2 a, Vector2 b)
            {
                float length = a.DistanceTo(b);
                Vector2 dir = (b - a) / length;
                for (float d = 0f; d < length - 5f; d += 11f)
                    DrawLine(P((a + dir * d).X, (a + dir * d).Y), P((a + dir * (d + 6f)).X, (a + dir * (d + 6f)).Y), stitch, Mathf.Max(1f, 1.2f * k));
            }
            Vector2 h0 = hem.Position, h2 = hem.End, h1 = new(h2.X, h0.Y), h3 = new(h0.X, h2.Y);
            Stitches(h0, h1);
            Stitches(h1, h2);
            Stitches(h2, h3);
            Stitches(h3, h0);

            // grommets with their rope
            foreach (Vector2 corner in new[] { h0, h1, h2, h3 })
            {
                Vector2 c = P(corner.X, corner.Y);
                var outward = new Vector2(Mathf.Sign(corner.X - r.GetCenter().X), Mathf.Sign(corner.Y - r.GetCenter().Y));
                DrawLine(c, c + new Vector2(outward.X * 16f, outward.Y * 12f) * k, PirateMenuLook.Rope, 3f * k, true);
                DrawLine(c + new Vector2(outward.X * 16f, outward.Y * 12f) * k, c + new Vector2(outward.X * 19f, outward.Y * 22f) * k, PirateMenuLook.Rope, 2f * k, true);
                DrawCircle(c, 6.5f * k, PirateMenuLook.Grommet);
                DrawArc(c, 5.2f * k, -2.4f, -0.5f, 10, new Color(1f, 0.90f, 0.65f, 0.65f), 1.4f * k, true);
                DrawCircle(c, 3.4f * k, PirateMenuLook.Tar);
            }

            if (!seal) return;
            // subtle nautical compass rose watermark etched onto the main sailcloth
            Vector2 rose = P(r.Position.X + r.Size.X * 0.78f, r.Position.Y + r.Size.Y * 0.34f);
            var inkFaint = new Color(0.28f, 0.18f, 0.09f, 0.09f);
            DrawArc(rose, 54f * k, 0f, Mathf.Tau, 48, inkFaint, 1.3f * k, true);
            DrawArc(rose, 42f * k, 0f, Mathf.Tau, 36, inkFaint, 1f * k, true);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.Pi * 0.25f;
                float len = i % 2 == 0 ? 64f : 38f;
                Vector2 tip = rose + Vector2.FromAngle(a) * len * k;
                Vector2 sideL = rose + Vector2.FromAngle(a - 0.22f) * 11f * k;
                Vector2 sideR = rose + Vector2.FromAngle(a + 0.22f) * 11f * k;
                DrawColoredPolygon(new[] { rose, sideL, tip, sideR }, inkFaint);
            }
            // the crew's seal in red wax, a K pressed into it, over the top right corner
            Vector2 s = P(r.End.X - 34f, r.Position.Y + 44f);
            var blob = new Vector2[28];
            for (int i = 0; i < blob.Length; i++)
                blob[i] = s + Vector2.FromAngle(i * Mathf.Tau / blob.Length) * (27f + 3f * PirateMenuLook.Noise(i, 77f)) * k;
            DrawColoredPolygon(blob, PirateMenuLook.Signal);
            DrawArc(s, 19f * k, 0f, Mathf.Tau, 40, PirateMenuLook.Signal.Darkened(0.35f), 2f * k, true);
            DrawArc(s, 23f * k, 0.3f, 1.4f, 12, new Color(1f, 0.6f, 0.5f, 0.35f), 2f * k, true);
            Font serif = MenuLook.Serif;
            int fs = Mathf.RoundToInt(26f * k);
            DrawString(serif, s + new Vector2(-30f * k, 9f * k), "K", HorizontalAlignment.Center, 60f * k, fs, PirateMenuLook.Signal.Darkened(0.45f));
        }
    }

    /// <summary>The picture of the main page: the player's island-ship in the dusk, sails set and a red pennant flying,
    /// lamps lit in the stern windows, its haul ropes slanting down to the crew on the dunes. It rides the air with a slow
    /// bob and leans a little towards what the player points at or has chosen.</summary>
    public sealed partial class IslandShipPicture : Control
    {
        public PauseMenuHud Menu;

        private static readonly Vector2 Centre = new(935f, 262f);   // on the page
        private new const float Scale = 0.82f;                        // of the drawing below, so it clears the note and the header
        private Vector2 _mouse;
        private float _time, _lean, _stirred = -10f;

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            if (Menu.Settings.MotionIntensity <= 0.01f)
            {
                if (_time == 0f && _lean == 0f) return;
                _time = _lean = 0f;
                QueueRedraw();
                return;
            }
            float dt = (float)delta;
            _time += dt;
            float k = Mathf.Max(0.01f, Size.X / 1280f);
            Vector2 mouse = GetLocalMousePosition() / k;
            if (mouse.DistanceSquaredTo(_mouse) > 4f) _stirred = _time;
            _mouse = mouse;
            Vector2 at = mouse;
            if (_time - _stirred > 2f && GetViewport().GuiGetFocusOwner() is Control chosen)
                at = (chosen.GetGlobalRect().GetCenter() - GlobalPosition) / k;
            _lean = Mathf.Lerp(_lean, Mathf.Clamp((at.Y - Centre.Y) / 400f, -1f, 1f) * 0.03f, 1f - Mathf.Exp(-2f * dt));
            QueueRedraw();
        }

        public override void _Draw()
        {
            float k = Size.X / 1280f, line = Mathf.Max(1f, k);
            float t = _time;
            Vector2 centre = (Centre + new Vector2(0f, Mathf.Sin(t * 0.5f) * 5f)) * k;

            // the haul ropes and the men on them, drawn before the island turns: they stay on the ground
            DrawHaul(centre + new Vector2(-170f, 70f) * Scale * k, new Vector2(642f, 506f) * k, k, t, 0f);
            DrawHaul(centre + new Vector2(178f, 64f) * Scale * k, new Vector2(1150f, 504f) * k, k, t, 1.3f);

            DrawSetTransform(centre, _lean + Mathf.Sin(t * 0.31f) * 0.012f, Vector2.One * Scale);
            Vector2 U(float x, float y) => new Vector2(x, y) * k;

            // the rock: a broad top, a heavy underside narrowing to a point, strata, the sunlit right flank
            var rock = new List<Vector2>();
            for (int i = 0; i <= 14; i++) rock.Add(U(-230f + i * 33f, 52f + PirateMenuLook.Noise(i, 1f) * 4f));
            for (int i = 13; i >= 1; i--)
            {
                float x = -230f + i * 33f, depth = 200f * (1f - Mathf.Pow(Mathf.Abs(x + 10f) / 240f, 1.5f));
                rock.Add(U(x + PirateMenuLook.Noise(i, 2f) * 10f, 62f + depth + PirateMenuLook.Noise(i, 3f) * 24f));
            }
            Vector2[] body = rock.ToArray();
            DrawColoredPolygon(body, new Color(0.31f, 0.17f, 0.14f));
            var lit = new List<Vector2>();   // the part of the outline right of the sun's terminator, in its order
            foreach (Vector2 p in body)
                if (p.X >= U(40f, 0f).X) lit.Add(p);
            if (lit.Count >= 3) DrawColoredPolygon(lit.ToArray(), new Color(0.63f, 0.33f, 0.20f, 0.6f));
            for (int i = 0; i < 6; i++)
            {
                float y = 82f + i * 26f, half = 200f * (1f - Mathf.Pow(i / 7f, 1.3f));
                DrawLine(U(-half, y + PirateMenuLook.Noise(i, 4f) * 4f), U(half * 0.9f, y + PirateMenuLook.Noise(i, 5f) * 4f), new Color(0.20f, 0.10f, 0.08f, 0.55f), line, true);
            }
            DrawRect(new Rect2(U(-228f, 42f), U(456f, 14f)), new Color(0.74f, 0.52f, 0.30f));   // the sand of its top

            // the upperworks: a long deckhouse, the raised stern with lit windows, a railing
            var wood = new Color(0.35f, 0.20f, 0.11f);
            DrawRect(new Rect2(U(-150f, 4f), U(250f, 40f)), wood);
            DrawRect(new Rect2(U(-210f, -42f), U(84f, 86f)), wood.Darkened(0.15f));
            for (int i = 0; i < 5; i++) DrawLine(U(-150f, 12f + i * 8f), U(100f, 12f + i * 8f), new Color(0.22f, 0.12f, 0.07f), line);
            float flicker = Menu.Settings.MotionIntensity > 0.01f ? 0.85f + 0.15f * Mathf.Sin(t * 7f) * Mathf.Sin(t * 3.1f) : 1f;
            for (int i = 0; i < 3; i++)
            {
                Vector2 win = U(-192f + i * 26f, -17f);
                DrawCircle(win, 18f * k, new Color(1f, 0.74f, 0.34f, 0.14f * flicker));
                DrawRect(new Rect2(U(-200f + i * 26f, -26f), U(16f, 18f)), new Color(1f, 0.78f, 0.40f, flicker));
                DrawRect(new Rect2(U(-200f + i * 26f, -26f), U(16f, 18f)), new Color(0.22f, 0.12f, 0.07f), false, line);
            }
            // gentle cookhouse smoke curls drifting from the stern
            for (int i = 0; i < 5; i++)
            {
                float age = Mathf.PosMod(t * 0.45f + i * 0.2f, 1f);
                Vector2 puff = U(-168f + age * 52f + Mathf.Sin(t * 2f + i) * 6f, -50f - age * 54f);
                DrawCircle(puff, (4f + age * 11f) * k, new Color(0.88f, 0.78f, 0.68f, (1f - age) * 0.16f));
            }
            // swinging bow and stern brass lanterns
            foreach (float lx in new[] { -214f, 108f })
            {
                float swing = Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(t * 2.2f + lx * 0.05f) * 4f : 0f;
                Vector2 hook = U(lx, lx < 0f ? -46f : -6f);
                Vector2 lamp = hook + U(swing, 14f);
                DrawLine(hook, lamp, new Color(0.18f, 0.10f, 0.06f), 1.4f * line, true);
                DrawCircle(lamp, 16f * k, new Color(1f, 0.72f, 0.30f, 0.20f * flicker));
                DrawCircle(lamp, 4.2f * k, new Color(1f, 0.88f, 0.56f, 0.95f * flicker));
            }
            DrawLine(U(-214f, -46f), U(-122f, -46f), new Color(0.22f, 0.12f, 0.07f), 2f * line);
            for (int i = 0; i <= 8; i++) DrawLine(U(-150f + i * 31f, 4f), U(-150f + i * 31f, -8f), new Color(0.22f, 0.12f, 0.07f), line);
            DrawLine(U(-150f, -8f), U(100f, -8f), new Color(0.22f, 0.12f, 0.07f), line);

            // three masts with their yards and sails, bellied by the wind (coloured by the captain's chosen island)
            int growth = Facades.FacadeKit.SailKind;
            var mast = new Color(0.20f, 0.11f, 0.06f);
            var sail = growth == 1 ? new Color(0.76f, 0.22f, 0.16f)
                : growth == 2 ? new Color(0.16f, 0.14f, 0.15f)
                : new Color(0.92f, 0.84f, 0.68f);
            var shade = growth == 1 ? new Color(0.52f, 0.13f, 0.10f)
                : growth == 2 ? new Color(0.08f, 0.07f, 0.09f)
                : new Color(0.72f, 0.57f, 0.42f);

            // deck flora matching the chosen island (palms, coral, glowing mushrooms)
            if (growth == 0)
            {
                foreach (float px in new[] { 132f, 176f })
                {
                    DrawLine(U(px, 42f), U(px + 8f, -14f), new Color(0.38f, 0.23f, 0.12f), 3.5f * line, true);
                    for (int f = -2; f <= 2; f++)
                        DrawLine(U(px + 8f, -14f), U(px + 8f + f * 12f, -18f + MathF.Abs(f) * 5f), new Color(0.16f, 0.38f, 0.16f), 2.2f * line, true);
                }
            }
            else if (growth == 1)
            {
                foreach (float px in new[] { 130f, 174f })
                {
                    var coral = new Color(0.84f, 0.24f, 0.18f);
                    DrawLine(U(px, 42f), U(px, 4f), coral, 3.5f * line, true);
                    DrawLine(U(px, 24f), U(px - 14f, 8f), coral, 2.5f * line, true);
                    DrawLine(U(px, 18f), U(px + 15f, 4f), coral, 2.5f * line, true);
                }
            }
            else
            {
                foreach (float px in new[] { 132f, 176f })
                {
                    DrawLine(U(px, 42f), U(px, 8f), new Color(0.72f, 0.68f, 0.58f), 3.2f * line, true);
                    DrawCircle(U(px, 6f), 13f * k, new Color(0.32f, 0.78f, 0.66f, 0.88f));
                }
            }
            float wind = Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(t * 0.9f) * 3f : 0f;
            foreach (var (x, top, sails) in new[] { (-118f, -176f, 2), (-20f, -262f, 3), (78f, -212f, 2) })
            {
                DrawLine(U(x, 4f), U(x, top), mast, 4f * line, true);
                for (int sIndex = 0; sIndex < sails; sIndex++)
                {
                    float y0 = top + 26f + sIndex * 62f, y1 = y0 + 52f, half = 52f - sIndex * 0f + (sails - sIndex) * 3f;
                    DrawLine(U(x - half - 6f, y0), U(x + half + 6f, y0), mast, 2.5f * line, true);
                    var cloth = new List<Vector2>();
                    for (int j = 0; j <= 8; j++) cloth.Add(U(x - half + 2f * half * j / 8f, y0 + 2f));
                    for (int j = 8; j >= 0; j--)
                    {
                        float u = j / 8f - 0.5f;
                        cloth.Add(U(x - half + 2f * half * j / 8f + (12f + wind) * (1f - 4f * u * u) * 0.3f, y1 + (10f + wind) * (1f - 4f * u * u)));
                    }
                    DrawColoredPolygon(cloth.ToArray(), sail);
                    // subtle lower belly shading + stitched vertical sail panels
                    DrawLine(U(x - half + 2f, y1 + 4f), U(x + half - 2f, y1 + 4f), new Color(shade, 0.45f), 2.4f * line, true);
                    DrawLine(U(x + half * 0.35f, y0 + 4f), U(x + half * 0.45f, y1 + 6f), shade, line, true);
                    DrawLine(U(x - half * 0.4f, y0 + 4f), U(x - half * 0.35f, y1 + 6f), shade, line, true);
                    // Kalewi compass emblem on the mainmast middle sail
                    if (sails == 3 && sIndex == 1)
                    {
                        Vector2 emb = U(x + 2f, (y0 + y1) * 0.52f);
                        var mark = growth == 2 ? new Color(0.86f, 0.72f, 0.42f, 0.82f) : new Color(PirateMenuLook.Signal, 0.78f);
                        DrawArc(emb, 13f * k, 0f, Mathf.Tau, 24, mark, 1.8f * line, true);
                        for (int p = 0; p < 4; p++)
                        {
                            float a = p * Mathf.Pi * 0.5f;
                            DrawLine(emb + Vector2.FromAngle(a) * 18f * k, emb - Vector2.FromAngle(a) * 18f * k, mark, 2f * line, true);
                        }
                    }
                }
                // the rigging down to the rails
                DrawLine(U(x, top + 8f), U(x - 64f, 2f), new Color(mast, 0.6f), line, true);
                DrawLine(U(x, top + 8f), U(x + 64f, 2f), new Color(mast, 0.6f), line, true);
            }
            // the pennant on the mainmast
            var pennant = new List<Vector2> { U(-20f, -262f) };
            for (int j = 1; j <= 8; j++)
            {
                float u = j / 8f;
                float wave = Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(t * 4f - u * 5f) * 6f * u : 3f * u;
                pennant.Add(U(-20f + 70f * u, -262f + 3f * u + wave));
            }
            for (int j = 7; j >= 1; j--)
            {
                float u = j / 8f;
                float wave = Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(t * 4f - u * 5f) * 6f * u : 3f * u;
                pennant.Add(U(-20f + 70f * u, -262f + 14f * (1f - u) + 3f * u + wave));
            }
            pennant.Add(U(-20f, -248f));
            DrawColoredPolygon(pennant.ToArray(), PirateMenuLook.Signal);
            DrawSetTransform(Vector2.Zero);

            // two gulls
            for (int i = 0; i < 2; i++)
            {
                float flap = Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(t * 5f + i * 2f) * 4f : 0f;
                Vector2 g = new Vector2(760f + i * 64f + Mathf.Sin(t * 0.2f + i) * 20f, 118f + i * 22f) * k;
                DrawPolyline(new[] { g + new Vector2(-9f, -2f + flap) * k, g, g + new Vector2(9f, -2f + flap) * k },
                    new Color(0.15f, 0.08f, 0.10f, 0.8f), 1.6f * line, true);
            }
        }

        // a rope from the island down to the sand, and the men leaning on it, hauling
        private void DrawHaul(Vector2 from, Vector2 to, float k, float t, float phase)
        {
            var rope = new Color(0.20f, 0.10f, 0.08f, 0.85f);
            var points = new Vector2[17];
            for (int i = 0; i <= 16; i++)
            {
                float u = i / 16f;
                points[i] = from.Lerp(to, u) + new Vector2(0f, 18f * k * u * (1f - u) * 4f);
            }
            DrawPolyline(points, rope, Mathf.Max(1f, 1.6f * k), true);
            // each man leans back from the island, heels dug in, both hands on the rope
            var man = new Color(0.12f, 0.06f, 0.05f);
            Vector2 dir = (from - to).Normalized();
            float back = dir.X > 0f ? -1f : 1f;   // away from the island
            DrawLine(to, to + new Vector2(back * 62f * k, 2f * k), rope, Mathf.Max(1f, 1.6f * k), true);
            for (int i = 0; i < 3; i++)
            {
                float pull = Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(t * 1.6f + phase + i * 0.8f) * 1.2f : 0f;
                // the rope comes down to the men's chests and runs on along the line of them
                var hands = new Vector2(to.X + back * (6f + i * 17f) * k, to.Y);
                float ground = to.Y + 15f * k;
                var hip = new Vector2(hands.X + back * (7f + pull) * k, ground - 11f * k);
                Vector2 shoulder = hip + new Vector2(-back * 3f, -9f) * k;
                var footA = new Vector2(hip.X + back * 6f * k, ground);
                var footB = new Vector2(hip.X - back * 3f * k, ground);
                DrawLine(hip, shoulder, man, 3.6f * k, true);
                DrawLine(hip, footA, man, 2f * k, true);
                DrawLine(hip, footB, man, 2f * k, true);
                DrawLine(shoulder, hands, man, 1.6f * k, true);
                DrawCircle(shoulder + new Vector2(back * 1.5f, -3.5f) * k, 2.8f * k, man);
            }
        }
    }
}
