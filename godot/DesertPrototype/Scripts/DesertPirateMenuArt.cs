using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>The picture of Pirati dei Kalewi's menus, where Prying Eyes has its eye: a ship's wheel in a compass ring,
    /// engraved in brass and patina over the swell. The wheel turns towards what the player points at or has chosen. It
    /// keeps still when the player turns movement off.</summary>
    public sealed partial class HelmWheel : Control
    {
        public PauseMenuHud Menu;

        private static readonly Color Gold = new(0.69f, 0.53f, 0.30f, 0.75f);
        private static readonly Color Patina = new(0.19f, 0.36f, 0.33f, 0.55f);
        private static readonly Vector2 Centre = new(918f, 318f);          // on the page
        private Vector2 _mouse;
        private float _time, _turn, _stirred = -10f;

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            if (Menu.Settings.MotionIntensity <= 0.01f)
            {
                if (_turn == 0f && _time == 0f) return;
                _turn = _time = 0f;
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
            // with the mouse still, it follows the entry under the keys or the pad
            if (_time - _stirred > 2f && GetViewport().GuiGetFocusOwner() is Control chosen)
                at = (chosen.GetGlobalRect().GetCenter() - GlobalPosition) / k;
            float towards = Mathf.Clamp((at.Y - Centre.Y) / 300f, -1f, 1f) * 0.55f;
            _turn = Mathf.Lerp(_turn, towards, 1f - Mathf.Exp(-3f * dt));
            QueueRedraw();
        }

        public override void _Draw()
        {
            float k = Size.X / 1280f, line = Mathf.Max(1f, k);
            Vector2 centre = Centre * k;
            Vector2 U(float x, float y) => centre + new Vector2(x, y) * k;

            // the compass round it: two rings, a tick every eighth of a quarter, a longer one every point
            DrawArc(centre, 214f * k, 0f, Mathf.Tau, 128, Patina, line, true);
            DrawArc(centre, 203f * k, 0f, Mathf.Tau, 128, new Color(Patina, 0.35f), line, true);
            for (int i = 0; i < 64; i++)
            {
                var direction = Vector2.FromAngle(i * Mathf.Tau / 64f);
                float from = i % 8 == 0 ? 190f : 203f;
                DrawLine(centre + direction * from * k, centre + direction * 214f * k, i % 8 == 0 ? Gold : Patina, line);
            }
            DrawLine(U(0f, -232f), U(-8f, -216f), Gold, line);
            DrawLine(U(0f, -232f), U(8f, -216f), Gold, line);
            DrawLine(U(-8f, -216f), U(8f, -216f), Gold, line);

            // the wheel: spokes that run out into handles, two rims and the hub
            float swing = _turn + (Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(_time * 0.37f) * 0.045f : 0f);
            DrawSetTransform(centre, swing, Vector2.One);
            for (int i = 0; i < 8; i++)
            {
                var along = Vector2.FromAngle(i * Mathf.Tau / 8f - Mathf.Pi * 0.5f);
                var side = new Vector2(-along.Y, along.X);
                foreach (float s in new[] { -1f, 1f })
                {
                    DrawLine(along * 30f * k + side * s * 7f * k, along * 98f * k + side * s * 4f * k, Gold, line, true);
                    DrawLine(along * 136f * k + side * s * 4f * k, along * 148f * k + side * s * 8f * k, Gold, line, true);
                    DrawLine(along * 148f * k + side * s * 8f * k, along * 168f * k + side * s * 5f * k, Gold, line, true);
                }
                DrawLine(along * 36f * k, along * 94f * k, new Color(Patina, 0.8f), line);
                DrawArc(along * 172f * k, 7f * k, 0f, Mathf.Tau, 24, Gold, line, true);
            }
            foreach (var (radius, colour, width) in new[]
                { (98f, Gold, 1f), (106f, Patina, 1f), (128f, Patina, 1f), (136f, Gold, 2f) })
                DrawArc(Vector2.Zero, radius * k, 0f, Mathf.Tau, 128, colour, width * line, true);
            for (int i = 0; i < 24; i++)
                DrawArc(Vector2.FromAngle(i * Mathf.Tau / 24f) * 117f * k, 2.2f * k, 0f, Mathf.Tau, 10, Gold, line, true);
            DrawArc(Vector2.Zero, 30f * k, 0f, Mathf.Tau, 64, Gold, 2f * line, true);
            DrawArc(Vector2.Zero, 20f * k, 0f, Mathf.Tau, 48, Patina, line, true);
            for (int i = 0; i < 4; i++)
            {
                var point = Vector2.FromAngle(i * Mathf.Pi * 0.5f - Mathf.Pi * 0.5f);
                var side = new Vector2(-point.Y, point.X);
                DrawPolyline(new[] { side * 4f * k, point * 17f * k, side * -4f * k }, Gold, line, true);
            }
            DrawSetTransform(Vector2.Zero);

            // the swell under it
            var wave = new Vector2[81];
            for (int row = 0; row < 4; row++)
            {
                float half = 150f + 34f * row, y = 238f + 13f * row;
                if (Centre.Y + y > 545f) break;
                float roll = Menu.Settings.MotionIntensity > 0.01f ? _time * (0.8f + 0.2f * row) : 0f;
                for (int j = 0; j <= 80; j++)
                {
                    float x = -half + half * j / 40f;
                    wave[j] = U(x, y + Mathf.Sin(x * 0.07f + roll + row * 1.7f) * 3.2f);
                }
                DrawPolyline(wave, row == 0 ? Gold : Patina, line, true);
            }
        }
    }
}
