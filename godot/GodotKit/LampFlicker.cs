using Godot;

namespace GodotKit
{
    /// <summary>What a lamp does while it is lit: a flame trembles, a tired bulb buzzes and dips, a neon tube stutters off
    /// and on. A child of the lamp it moves; a mesh that glows with the lamp can be given, with what it shows while
    /// dark.</summary>
    public partial class LampFlicker : Node
    {
        public enum Habit { Flame, Tired, Neon }

        /// <summary>Sudden dips of a tired lamp per second, the same at any frame rate.</summary>
        public const float DipsPerSecond = 0.18f;

        private Light3D _lamp;
        private Habit _habit;
        private GeometryInstance3D _glow;
        private Material _lit, _dark;
        private float _base, _phase, _wait, _off;
        private int _burst;          // switches left in a neon's stutter: odd is dark, even is lit

        public static LampFlicker On(Light3D lamp, Habit habit, GeometryInstance3D glow = null, Material dark = null)
        {
            var flicker = new LampFlicker
            {
                Name = "Flicker", _lamp = lamp, _habit = habit, _base = lamp.LightEnergy,
                _glow = glow, _lit = glow?.MaterialOverride, _dark = dark,
                _phase = GD.Randf() * 100f, _wait = (float)GD.RandRange(3.0, 30.0)
            };
            lamp.AddChild(flicker);
            return flicker;
        }

        public override void _Process(double delta)
        {
            if (!IsInstanceValid(_lamp) || !_lamp.IsVisibleInTree()) return;
            float dt = (float)delta;
            float t = Time.GetTicksMsec() * 0.001f;
            float level;
            switch (_habit)
            {
                case Habit.Flame:
                    level = 1f + 0.11f * Mathf.Sin(t * 7f + _phase);
                    break;
                case Habit.Tired:
                    if (_off > 0f) { _off -= dt; level = 0.08f; break; }
                    level = 0.82f + 0.3f * Noise(t * 11f + _phase);
                    if (GD.Randf() < DipsPerSecond * dt) _off = (float)GD.RandRange(0.05, 0.35);
                    break;
                default:
                    bool on = true;
                    if (_burst > 0)
                    {
                        _off -= dt;
                        if (_off <= 0f) { _burst--; _off = (float)GD.RandRange(0.03, 0.12); }
                        on = (_burst & 1) == 0;
                    }
                    else
                    {
                        _wait -= dt;
                        if (_wait <= 0f)
                        {
                            _wait = (float)GD.RandRange(8.0, 36.0);
                            _burst = GD.RandRange(2, 4) * 2 - 1;
                            _off = (float)GD.RandRange(0.04, 0.1);
                            on = false;
                        }
                    }
                    level = on ? 0.9f + 0.1f * Noise(t * 17f + _phase) : 0.03f;
                    break;
            }
            _lamp.LightEnergy = _base * level;
            if (_glow == null || _dark == null || !IsInstanceValid(_glow)) return;
            Material wanted = level < 0.5f ? _dark : _lit;
            if (_glow.MaterialOverride != wanted) _glow.MaterialOverride = wanted;
        }

        // value noise in 0..1
        private static float Noise(float x)
        {
            float i = Mathf.Floor(x), f = x - i;
            f = f * f * (3f - 2f * f);
            return Mathf.Lerp(Hash(i), Hash(i + 1f), f);
        }

        private static float Hash(float n) => Mathf.PosMod(Mathf.Sin(n * 12.9898f) * 43758.545f, 1f);
    }
}
