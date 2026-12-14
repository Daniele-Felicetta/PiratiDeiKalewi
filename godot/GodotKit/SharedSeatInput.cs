using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// One seat's input source read once per tick and shared by everything that asks: the rigs on the physics step,
    /// weapons and spells on the render step. A press seen on one side only (a frame with no physics step, or a
    /// physics step between two frames) is carried over to the other, and no press is lost or counted twice.
    /// </summary>
    public sealed class SharedSeatInputSource : ISeatInputSource
    {
        private ISeatInputSource _inner;
        private SeatInputState _physics, _render;
        private SeatInputState _forRender, _forPhysics;   // presses the other side has not seen yet
        private bool _physicsSinceRender, _wasMuted;
        private ulong _lastSampleFrame = ulong.MaxValue;

        public SharedSeatInputSource(ISeatInputSource inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            Clear();
        }

        /// <summary>The device behind the seat; it may be changed while playing (keyboard or pad).</summary>
        public ISeatInputSource Inner
        {
            get => _inner;
            set
            {
                _inner = value ?? throw new ArgumentNullException(nameof(value));
                Clear();
            }
        }

        public int SeatIndex => _inner.SeatIndex;
        public bool Enabled
        {
            get => _inner.Enabled;
            set => _inner.Enabled = value;
        }

        /// <summary>The seat does not act (a menu, a map, dead): only map, pause and scoreboard come through.</summary>
        public bool Muted { get; set; }
        /// <summary>Applied to every state handed out (a player on the ground cannot do everything).</summary>
        public Func<SeatInputState, SeatInputState> Filter { get; set; }

        /// <summary>The state of the last render step.</summary>
        public SeatInputState LastSample => Deliver(_render);

        public void BeginPhysicsStep(float dt)
        {
            SeatInputState now = Read(dt);
            _physics = now;
            _physics.AddPresses(_forPhysics);
            _forPhysics = SeatInputState.Empty(SeatIndex);
            _forRender.AddPresses(now);
            _physicsSinceRender = true;
        }

        public void BeginRenderStep(float dt)
        {
            if (_physicsSinceRender)
            {
                // what is held now; the presses come only from _forRender (the physics copy also carries presses read
                // here on an earlier frame, which would count twice: a toggle would undo itself)
                _render = _physics;
                ClearPresses(ref _render);
                _physicsSinceRender = false;
            }
            else
            {
                _render = Read(dt);
                _forPhysics.AddPresses(_render);
            }
            _render.AddPresses(_forRender);
            _forRender = SeatInputState.Empty(SeatIndex);
        }

        public SeatInputState Sample(float dt) => Deliver(Engine.IsInPhysicsFrame() ? _physics : _render);

        public void NotifyFrameConsumed()
        {
            _inner.NotifyFrameConsumed();
            _physics.LookDelta = Vector2.Zero;
        }

        private void Clear()
        {
            _physics = _render = _forRender = _forPhysics = SeatInputState.Empty(SeatIndex);
            _physicsSinceRender = false;
        }

        private SeatInputState Read(float dt)
        {
            ulong frame = Engine.GetProcessFrames();
            bool resumed = _lastSampleFrame != ulong.MaxValue && frame > _lastSampleFrame + 1;
            _lastSampleFrame = frame;
            // the button that closed a menu, a map or the register is not a press for the game
            if (resumed || (_wasMuted && !Muted)) (_inner as IHeldState)?.SwallowHeld();
            _wasMuted = Muted;
            SeatInputState s = _inner.Sample(dt);
            // after a gap (the tree was paused) nothing that happened meanwhile is a press
            if (resumed) ClearPresses(ref s);
            if (Muted) _inner.NotifyFrameConsumed();   // no one turns the head with the mouse meanwhile
            return s;
        }

        private SeatInputState Deliver(in SeatInputState raw)
        {
            SeatInputState s = raw;
            if (Muted)
            {
                s = SeatInputState.Empty(SeatIndex);
                s.MapPressed = raw.MapPressed;
                s.PausePressed = raw.PausePressed;
                s.ScoreHeld = raw.ScoreHeld;
                return s;
            }
            return Filter != null ? Filter(s) : s;
        }

        private static void ClearPresses(ref SeatInputState s)
        {
            var held = SeatInputState.Empty(s.SeatIndex);
            held.Move = s.Move;
            held.LookDelta = s.LookDelta;
            held.LookRate = s.LookRate;   // a frame with a physics step turns by the stick for its own time
            held.JumpHeld = s.JumpHeld;
            held.SprintHeld = s.SprintHeld;
            held.CrouchHeld = s.CrouchHeld;
            held.InteractHeld = s.InteractHeld;
            held.FireHeld = s.FireHeld;
            held.AimHeld = s.AimHeld;
            held.Lean = s.Lean;
            held.ScoreHeld = s.ScoreHeld;
            held.BikeBoostHeld = s.BikeBoostHeld;
            held.BikeBrakeHeld = s.BikeBrakeHeld;
            s = held;
        }
    }

    /// <summary>
    /// Which pad each seat holds. A seat keeps its pad while it stays plugged in; free pads go to the seats that
    /// have none, in seat order, so a pad plugged in later reaches the first player still without one.
    /// </summary>
    public sealed class JoypadSeats
    {
        private readonly bool[] _wants;
        private readonly int[] _device;

        public JoypadSeats(IReadOnlyList<bool> seatWantsPad)
        {
            _wants = new bool[seatWantsPad.Count];
            _device = new int[seatWantsPad.Count];
            for (int i = 0; i < _wants.Length; i++)
            {
                _wants[i] = seatWantsPad[i];
                _device[i] = -1;
            }
        }

        /// <summary>The pad's device id, or -1 while the seat has none.</summary>
        public int DeviceOf(int seat)
        {
            Refresh();
            return seat >= 0 && seat < _device.Length ? _device[seat] : -1;
        }

        private void Refresh()
        {
            var connected = Input.GetConnectedJoypads();
            for (int i = 0; i < _device.Length; i++)
                if (_device[i] >= 0 && !connected.Contains(_device[i])) _device[i] = -1;
            for (int i = 0; i < _device.Length; i++)
            {
                if (!_wants[i] || _device[i] >= 0) continue;
                foreach (int d in connected)
                {
                    if (Array.IndexOf(_device, d) >= 0) continue;
                    _device[i] = d;
                    break;
                }
            }
        }
    }
}
