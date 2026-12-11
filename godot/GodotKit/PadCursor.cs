using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>A control that gives a pad's cursor places of its own (a drawn board with spots).</summary>
    public interface IPadTarget
    {
        /// <summary>Moves inside the control; false where it ends, so the cursor goes on to another one.</summary>
        bool PadMove(Vector2 way);
        void PadAccept();
    }

    /// <summary>
    /// A pad's own cursor over a screen of controls. Godot has one focus per viewport, so players who share a screen
    /// need one each: the D-pad (or the left stick) goes to the nearest control that way, A presses it, sliders move
    /// left and right. The control under the cursor is framed. Nothing takes Godot's focus.
    /// Cover the screen it serves with it, and hand it that player's joypad events.
    /// </summary>
    public partial class PadCursor : Control
    {
        private const float StickOn = 0.6f, StickOff = 0.3f;
        private const float RepeatAfter = 0.38f, RepeatEvery = 0.07f;
        private static readonly Color Edge = new(1f, 0.86f, 0.45f);

        private Control _area, _held;
        private Vector2 _pushed;
        private float _repeatLeft;

        /// <summary>The cursor goes over the controls shown under this node.</summary>
        public Control Area
        {
            get => _area;
            set
            {
                if (_area == value) return;
                _area = value;
                _held = null;
            }
        }

        public Control Held => Usable(_held) ? _held : null;

        public PadCursor() => MouseFilter = MouseFilterEnum.Ignore;

        /// <summary>D-pad, left stick and A. True when the event was one of them.</summary>
        public bool Handle(InputEvent @event)
        {
            Vector2 way = Vector2.Zero;
            switch (@event)
            {
                case InputEventJoypadButton button:
                    way = button.ButtonIndex switch
                    {
                        JoyButton.DpadUp => Vector2.Up,
                        JoyButton.DpadDown => Vector2.Down,
                        JoyButton.DpadLeft => Vector2.Left,
                        JoyButton.DpadRight => Vector2.Right,
                        _ => Vector2.Zero
                    };
                    if (button.ButtonIndex == JoyButton.A)
                    {
                        if (button.Pressed) Accept();
                        return true;
                    }
                    if (way == Vector2.Zero) return false;
                    if (button.Pressed) Push(way);
                    else if (_pushed == way) _pushed = Vector2.Zero;
                    return true;
                case InputEventJoypadMotion axis when axis.Axis is JoyAxis.LeftX or JoyAxis.LeftY:
                    bool across = axis.Axis == JoyAxis.LeftX;
                    if (Mathf.Abs(axis.AxisValue) >= StickOn)
                    {
                        way = across ? new Vector2(Mathf.Sign(axis.AxisValue), 0f) : new Vector2(0f, Mathf.Sign(axis.AxisValue));
                        if (way != _pushed) Push(way);
                    }
                    else if (Mathf.Abs(axis.AxisValue) < StickOff && (across ? _pushed.X : _pushed.Y) != 0f) _pushed = Vector2.Zero;
                    return true;
                default:
                    return false;
            }
        }

        private void Push(Vector2 way)
        {
            Move(way);
            _pushed = way;
            _repeatLeft = RepeatAfter;
        }

        /// <summary>Puts the cursor on the first control, if it has none.</summary>
        public void Settle()
        {
            if (Held == null) Take(First());
        }

        public void Move(Vector2 way)
        {
            if (Held == null) { Settle(); return; }
            if (_held is IPadTarget board && board.PadMove(way)) return;
            if (_held is Slider slider && way.X != 0f)
            {
                slider.Value += way.X * (slider.Step > 0 ? slider.Step : (slider.MaxValue - slider.MinValue) / 20.0);
                return;
            }
            Control next = Nearest(way);
            if (next != null) Take(next);
        }

        public void Accept()
        {
            if (Held == null) { Settle(); return; }
            if (_held is IPadTarget board) board.PadAccept();
            else if (_held is BaseButton button)
            {
                if (button.ToggleMode) button.ButtonPressed = !button.ButtonPressed;
                else button.EmitSignal(BaseButton.SignalName.Pressed);
            }
        }

        private bool Usable(Control c) =>
            c != null && IsInstanceValid(c) && c.IsVisibleInTree() && _area != null && (c == _area || _area.IsAncestorOf(c))
            && c is not BaseButton { Disabled: true };

        private IEnumerable<Control> Targets()
        {
            if (_area == null) yield break;
            foreach (Node node in _area.FindChildren("*", "Control", true, false))
                if (node is Control c && (c is BaseButton || c is Slider || c is IPadTarget) && Usable(c))
                    yield return c;
        }

        // the first in the screen's own order (the layout may not be sorted yet when it opens)
        private Control First()
        {
            foreach (Control c in Targets()) return c;
            return null;
        }

        private Control Nearest(Vector2 way)
        {
            Vector2 from = Centre(_held);
            Control best = null;
            float bestScore = float.MaxValue;
            foreach (Control c in Targets())
            {
                if (c == _held) continue;
                Vector2 step = Centre(c) - from;
                float along = step.Dot(way);
                if (along < 2f) continue;
                float score = along + (step - way * along).Length() * 2.5f;   // straight ahead before far aside
                if (score < bestScore) { bestScore = score; best = c; }
            }
            return best;
        }

        private static Vector2 Centre(Control c) => c.GetGlobalTransform() * (c.Size * 0.5f);

        private void Take(Control c)
        {
            _held = c;
            for (Node up = c?.GetParent(); up != null; up = up.GetParent())
                if (up is ScrollContainer scroll) scroll.EnsureControlVisible(c);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree())
            {
                _pushed = Vector2.Zero;
                return;
            }
            QueueRedraw();   // the layout may move under the cursor
            if (_pushed == Vector2.Zero) return;
            _repeatLeft -= (float)delta;
            if (_repeatLeft > 0f) return;
            _repeatLeft = RepeatEvery;
            Move(_pushed);
        }

        public override void _Draw()
        {
            if (Held == null) return;
            Transform2D here = GetGlobalTransform().AffineInverse() * _held.GetGlobalTransform();
            Rect2 frame = (here * new Rect2(Vector2.Zero, _held.Size)).Grow(3f);
            DrawRect(frame, new Color(Edge, 0.12f));
            DrawRect(frame, Edge, false, 2.5f);
        }
    }
}
