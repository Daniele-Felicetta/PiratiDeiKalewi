using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Snapshot of player controls for a single seat (local single-player, split-screen, or synthetic test).
    /// Engine-free and game-agnostic.
    /// </summary>
    public struct SeatInputState
    {
        public int SeatIndex;
        /// <summary>X: strafe/steer (-1 left, +1 right). Y: throttle/move (-1 back, +1 forward).</summary>
        public Vector2 Move;
        /// <summary>Look angular delta for this frame (radians in yaw X, pitch Y): what the mouse moved.</summary>
        public Vector2 LookDelta;
        /// <summary>Look turning speed (radians per second, yaw X, pitch Y): what a stick holds. Whoever reads it turns
        /// it into an angle with its own step, so a pad turns evenly whatever the frame rate and whichever step read it.</summary>
        public Vector2 LookRate;

        /// <summary>The angle to turn over a step of 'dt' seconds: the mouse's delta and the stick's rate.</summary>
        public readonly Vector2 Look(float dt) => LookDelta + LookRate * dt;

        public bool JumpHeld;
        public bool JumpPressed;
        public bool SprintHeld;
        public bool CrouchHeld;
        public bool CrouchPressed;
        public bool InteractPressed;

        public bool FireHeld;
        public bool FirePressed;
        public bool AimHeld;
        public bool AimPressed;
        public bool ReloadPressed;
        public bool MeleePressed;
        public bool MagicPressed;
        public bool InfusionPressed;

        /// <summary>-1 when unchanged, 0 or 1 to request a direct weapon slot.</summary>
        public int RequestedWeaponSlot;
        public bool CycleWeaponPressed;
        public bool FireModePressed;
        /// <summary>-1 when unused, >= 0 for an equipment index.</summary>
        public int EquipmentIndex;

        public bool BikeBoostHeld;
        public bool BikeBrakeHeld;
        public bool BikeHornPressed;
        public bool CameraTogglePressed;
        public bool TorchPressed;
        public bool BatteryPressed;

        /// <summary>Use held down (reviving a mate), not only pressed.</summary>
        public bool InteractHeld;
        public bool CycleSpellPressed;
        public bool CycleSealPressed;
        public bool PingPressed;
        public bool MapPressed;
        public bool ScoreHeld;
        public bool PausePressed;
        /// <summary>The grapple from a button (the keyboard's Alt is read by the rig itself).</summary>
        public bool GrapplePressed;
        /// <summary>Leaning out while aiming: -1 left, +1 right.</summary>
        public float Lean;

        /// <summary>Two devices in one player's hands: the stronger move, both looks, and a button from either.</summary>
        public static SeatInputState Either(in SeatInputState a, in SeatInputState b)
        {
            SeatInputState s = a;
            if (b.Move.LengthSquared() > a.Move.LengthSquared()) s.Move = b.Move;
            if (s.Lean == 0f) s.Lean = b.Lean;
            s.LookDelta = a.LookDelta + b.LookDelta;
            s.LookRate = a.LookRate + b.LookRate;
            s.JumpHeld |= b.JumpHeld;
            s.SprintHeld |= b.SprintHeld;
            s.CrouchHeld |= b.CrouchHeld;
            s.InteractHeld |= b.InteractHeld;
            s.FireHeld |= b.FireHeld;
            s.AimHeld |= b.AimHeld;
            s.ScoreHeld |= b.ScoreHeld;
            s.BikeBoostHeld |= b.BikeBoostHeld;
            s.BikeBrakeHeld |= b.BikeBrakeHeld;
            s.AddPresses(b);
            return s;
        }

        /// <summary>Adds the other state's presses (a press is an event: it must not be lost between two readers).</summary>
        public void AddPresses(in SeatInputState from)
        {
            JumpPressed |= from.JumpPressed;
            CrouchPressed |= from.CrouchPressed;
            InteractPressed |= from.InteractPressed;
            FirePressed |= from.FirePressed;
            AimPressed |= from.AimPressed;
            ReloadPressed |= from.ReloadPressed;
            MeleePressed |= from.MeleePressed;
            MagicPressed |= from.MagicPressed;
            InfusionPressed |= from.InfusionPressed;
            CycleWeaponPressed |= from.CycleWeaponPressed;
            FireModePressed |= from.FireModePressed;
            BikeHornPressed |= from.BikeHornPressed;
            CameraTogglePressed |= from.CameraTogglePressed;
            TorchPressed |= from.TorchPressed;
            BatteryPressed |= from.BatteryPressed;
            CycleSpellPressed |= from.CycleSpellPressed;
            CycleSealPressed |= from.CycleSealPressed;
            PingPressed |= from.PingPressed;
            MapPressed |= from.MapPressed;
            PausePressed |= from.PausePressed;
            GrapplePressed |= from.GrapplePressed;
            if (from.RequestedWeaponSlot >= 0) RequestedWeaponSlot = from.RequestedWeaponSlot;
            if (from.EquipmentIndex >= 0) EquipmentIndex = from.EquipmentIndex;
        }

        public static SeatInputState Empty(int seatIndex = 0) => new SeatInputState
        {
            SeatIndex = seatIndex,
            RequestedWeaponSlot = -1,
            EquipmentIndex = -1
        };
    }

    /// <summary>
    /// Seat-scoped input provider consumed by PlayerRig, ParkourMotor, SwimMotor,
    /// VehicleBikeRig, PlaneRig, and HitscanShooter so split-screen seats and headless
    /// tests can route input independently without global Input polling.
    /// </summary>
    public interface ISeatInputSource
    {
        int SeatIndex { get; }
        bool Enabled { get; set; }
        SeatInputState Sample(float dt);
        void NotifyFrameConsumed();
    }

    /// <summary>A source that remembers what was down (press edges, toggles, tap or hold).</summary>
    public interface IHeldState
    {
        /// <summary>What is down now counts as already dealt with: no press, toggle or hold comes out of it.</summary>
        void SwallowHeld();
    }

    /// <summary>
    /// Default single-player keyboard + mouse input source for seat 0.
    /// </summary>
    public sealed class KeyboardMouseSeatInputSource : ISeatInputSource
    {
        public int SeatIndex { get; }
        public bool Enabled { get; set; } = true;
        public bool RequireCapturedMouse { get; set; } = true;
        public float MouseSensitivity { get; set; } = 0.0022f;
        public bool InvertY { get; set; } = false;
        /// <summary>Aim / sprint latched by a press instead of held.</summary>
        public bool AimToggle { get; set; }
        public bool SprintToggle { get; set; }
        public bool CrouchToggle { get; set; }
        private bool _aimLatch, _sprintLatch, _crouchLatch, _prevSprint;

        private Vector2 _accumulatedLook;
        private bool _prevJump;
        private bool _prevCrouch;
        private bool _prevInteract, _prevUseKey;
        private bool _prevFire;
        private bool _prevAim;
        private bool _prevReload;
        private bool _prevMelee;
        private bool _prevMagic;
        private bool _prevInfusion;
        private bool _prevCycleWeapon;
        private bool _prevFireMode;
        private bool _prevSlot1;
        private bool _prevSlot2;
        private bool _prevHorn;
        private bool _prevCamToggle;
        private bool _prevTorch, _prevBattery;
        private bool _prevEquip1;
        private bool _prevEquip2;
        private bool _prevEquip3;

        public KeyboardMouseSeatInputSource(int seatIndex = 0)
        {
            SeatIndex = seatIndex;
        }

        /// <summary>Forgets a latched aim or sprint.</summary>
        public void ReleaseToggles() => _aimLatch = _sprintLatch = false;

        public void HandleInput(InputEvent @event)
        {
            if (!Enabled) return;
            if (@event is InputEventMouseMotion motion &&
                (!RequireCapturedMouse || Input.MouseMode == Input.MouseModeEnum.Captured))
            {
                float ySign = InvertY ? -1f : 1f;
                _accumulatedLook.X += motion.Relative.X * MouseSensitivity; // a positive yaw turns right: see Handedness
                _accumulatedLook.Y += -motion.Relative.Y * MouseSensitivity * ySign;
            }
        }

        public void FeedMouseMotion(Vector2 relative)
        {
            if (!Enabled) return;
            float ySign = InvertY ? -1f : 1f;
            _accumulatedLook.X += relative.X * MouseSensitivity;
            _accumulatedLook.Y += -relative.Y * MouseSensitivity * ySign;
        }

        public SeatInputState Sample(float dt)
        {
            var state = SeatInputState.Empty(SeatIndex);
            if (!Enabled) return state;

            float mx = (Input.IsKeyPressed(Key.D) ? 1f : 0f) - (Input.IsKeyPressed(Key.A) ? 1f : 0f);
            float my = (Input.IsKeyPressed(Key.W) ? 1f : 0f) - (Input.IsKeyPressed(Key.S) ? 1f : 0f);
            state.Move = new Vector2(mx, my);
            if (state.Move.LengthSquared() > 1f)
                state.Move = state.Move.Normalized();

            bool capturedOk = !RequireCapturedMouse || Input.MouseMode == Input.MouseModeEnum.Captured;
            state.LookDelta = capturedOk ? _accumulatedLook : Vector2.Zero;

            bool jump = Input.IsKeyPressed(Key.Space);
            bool crouch = Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.C);
            bool useKey = Input.IsKeyPressed(Key.F);
            bool interact = useKey || Input.IsKeyPressed(Key.E);
            bool fire = capturedOk && Input.IsMouseButtonPressed(MouseButton.Left);
            bool aim = capturedOk && Input.IsMouseButtonPressed(MouseButton.Right);
            bool reload = Input.IsKeyPressed(Key.R);
            bool melee = Input.IsKeyPressed(Key.V);
            bool magic = Input.IsKeyPressed(Key.Q);
            bool infusion = Input.IsKeyPressed(Key.X);
            bool cycle = Input.IsKeyPressed(Key.Tab) && false; // wheel or 1/2/3 handled cleanly
            bool fireMode = Input.IsKeyPressed(Key.B);
            bool slot1 = Input.IsKeyPressed(Key.Key1);
            bool slot2 = Input.IsKeyPressed(Key.Key2);
            bool horn = Input.IsKeyPressed(Key.H);
            bool camToggle = Input.IsKeyPressed(Key.F5);
            bool torch = Input.IsKeyPressed(Key.T);
            bool battery = Input.IsKeyPressed(Key.Y);
            bool eq1 = Input.IsKeyPressed(Key.Z) || Input.IsKeyPressed(Key.Key3); // Z as in Unity (the HUD says Z)
            bool eq2 = Input.IsKeyPressed(Key.Key4);
            bool eq3 = Input.IsKeyPressed(Key.Key5);

            state.JumpHeld = jump;
            state.JumpPressed = jump && !_prevJump;
            bool shift = Input.IsKeyPressed(Key.Shift);
            bool runTapped = shift && !_prevSprint;
            if (runTapped) _sprintLatch = !_sprintLatch;
            // a toggled run ends when one stops, aims or fires, so the weapon answers at once
            if (!SprintToggle || my <= 0f || (fire && !_prevFire) || (aim && !_prevAim)) _sprintLatch = false;
            _prevSprint = shift;
            state.SprintHeld = SprintToggle ? _sprintLatch : shift;
            // a toggled crouch: one tap down, one up; jumping or starting a toggled run stands up too
            if (!CrouchToggle) _crouchLatch = false;
            else if (crouch && !_prevCrouch) _crouchLatch = !_crouchLatch;
            if (state.JumpPressed || (runTapped && _sprintLatch)) _crouchLatch = false;
            state.CrouchHeld = CrouchToggle ? _crouchLatch : crouch;
            state.CrouchPressed = crouch && !_prevCrouch;
            state.InteractPressed = interact && !_prevInteract;
            state.InteractHeld = interact;

            state.FireHeld = fire;
            state.FirePressed = fire && !_prevFire;
            if (aim && !_prevAim) _aimLatch = !_aimLatch;
            if (!AimToggle) _aimLatch = false;
            state.AimHeld = AimToggle ? _aimLatch : aim;
            state.AimPressed = aim && !_prevAim;
            state.ReloadPressed = reload && !_prevReload;
            state.MeleePressed = melee && !_prevMelee;
            state.MagicPressed = magic && !_prevMagic;
            state.InfusionPressed = infusion && !_prevInfusion;
            // while aiming Q and E lean out, as in Unity: use stays on F
            if (state.AimHeld)
            {
                state.Lean = (Input.IsKeyPressed(Key.E) ? 1f : 0f) - (Input.IsKeyPressed(Key.Q) ? 1f : 0f);
                state.MagicPressed = false;
                state.InteractHeld = useKey;
                state.InteractPressed = useKey && !_prevUseKey;
            }
            _prevUseKey = useKey;

            if (slot1 && !_prevSlot1) state.RequestedWeaponSlot = 0;
            else if (slot2 && !_prevSlot2) state.RequestedWeaponSlot = 1;
            state.CycleWeaponPressed = cycle && !_prevCycleWeapon;
            state.FireModePressed = fireMode && !_prevFireMode;

            if (eq1 && !_prevEquip1) state.EquipmentIndex = 0;
            else if (eq2 && !_prevEquip2) state.EquipmentIndex = 1;
            else if (eq3 && !_prevEquip3) state.EquipmentIndex = 2;

            state.BikeBoostHeld = state.SprintHeld;
            state.BikeBrakeHeld = jump;
            state.BikeHornPressed = horn && !_prevHorn;
            state.CameraTogglePressed = camToggle && !_prevCamToggle;
            state.TorchPressed = torch && !_prevTorch;
            state.BatteryPressed = battery && !_prevBattery;

            _prevJump = jump;
            _prevCrouch = crouch;
            _prevInteract = interact;
            _prevFire = fire;
            _prevAim = aim;
            _prevReload = reload;
            _prevMelee = melee;
            _prevMagic = magic;
            _prevInfusion = infusion;
            _prevCycleWeapon = cycle;
            _prevFireMode = fireMode;
            _prevSlot1 = slot1;
            _prevSlot2 = slot2;
            _prevHorn = horn;
            _prevCamToggle = camToggle;
            _prevTorch = torch;
            _prevBattery = battery;
            _prevEquip1 = eq1;
            _prevEquip2 = eq2;
            _prevEquip3 = eq3;

            return state;
        }

        public void NotifyFrameConsumed()
        {
            _accumulatedLook = Vector2.Zero;
        }
    }

    /// <summary>A button that does one thing when tapped and another when held.</summary>
    internal struct TapHold
    {
        public const ulong HoldMs = 300;
        private bool _down, _held;
        private ulong _since;

        /// <summary>(tapped: let go before the hold, started: the hold has just begun, holding: past the hold)</summary>
        public (bool tapped, bool started, bool holding) Step(bool down, ulong now)
        {
            bool tapped = false, started = false;
            if (down && !_down) { _since = now; _held = false; }
            else if (down && !_held && now - _since >= HoldMs) { _held = true; started = true; }
            else if (!down && _down && !_held) tapped = true;
            _down = down;
            return (tapped, started, down && _held);
        }

        public void Swallow(bool down) => _down = _held = down;
    }

    /// <summary>
    /// Gamepad input source for one split-screen seat, with Unity's mapping: sticks move and look (L3 runs,
    /// R3 knife, held the grapple), RT fire, LT aim, A jump, B crouch (toggle), X reload / hold to use, Y change weapon / hold
    /// for the fire mode, LB spell / hold for the seal, RB holy water, D-pad down music box / hold mine,
    /// D-pad left next seal / hold camera, D-pad right next spell / hold ping, D-pad up torch / hold change battery,
    /// Back map / hold scores, Start pause.
    /// </summary>
    public sealed class JoypadSeatInputSource : ISeatInputSource, IHeldState
    {
        public int SeatIndex { get; }
        /// <summary>The pad's device id now, or -1 while the seat has none (it may be plugged in later).</summary>
        public Func<int> Device { get; set; }
        public int DeviceId => Device?.Invoke() ?? -1;
        public bool Enabled { get; set; } = true;
        /// <summary>The dead zones XInput advises for the left and the right stick (Unity's).</summary>
        public const float MoveDeadzone = 7849f / 32767f, LookDeadzone = 8689f / 32767f;
        /// <summary>Turning speed with the stick all the way, at sensitivity 1 (rad/s): about 183 degrees a second across.</summary>
        public const float YawRate = 3.2f, PitchRate = 2.2f;
        /// <summary>A trigger fires past half its travel and lets go under a third (no flicker on the edge).</summary>
        public const float TriggerOn = 0.5f, TriggerOff = 0.3f;
        /// <summary>The player's controller sensitivity: a factor on both turning speeds.</summary>
        public float LookSensitivity { get; set; } = 1f;
        public bool InvertY { get; set; } = false;

        /// <summary>How much of the full turn a stick bent by 'k' (0..1 past the dead zone) gives: slow near the middle
        /// for fine aim, full at the end.</summary>
        public static float Curve(float k) => k * (0.45f + 0.55f * k);

        private bool _prevJump, _prevCrouch, _prevFire, _prevAim, _prevMelee, _prevWater, _prevPause;
        private bool _crouchLatch, _sprintLatch, _prevSprint, _stickWhileAiming;
        private float _lean;
        private TapHold _use, _weapon, _spell, _gadget, _cycle, _back, _stick, _lamp, _seal;

        public JoypadSeatInputSource(int seatIndex, int deviceId) : this(seatIndex, () => deviceId) { }

        public JoypadSeatInputSource(int seatIndex, Func<int> device)
        {
            SeatIndex = seatIndex;
            Device = device;
        }

        public SeatInputState Sample(float dt)
        {
            var state = SeatInputState.Empty(SeatIndex);
            int device = DeviceId;
            if (!Enabled || device < 0) return state;

            bool Down(JoyButton b) => Input.IsJoyButtonPressed(device, b);
            Vector2 Stick(JoyAxis x, JoyAxis y, float dead)
            {
                var v = new Vector2(Input.GetJoyAxis(device, x), Input.GetJoyAxis(device, y));
                float len = v.Length();
                if (len < dead) return Vector2.Zero;
                return v / len * Mathf.Min(1f, (len - dead) / (1f - dead));
            }

            Vector2 move = Stick(JoyAxis.LeftX, JoyAxis.LeftY, MoveDeadzone);
            state.Move = new Vector2(move.X, -move.Y);
            // a rate, not an angle: each step turns it by its own time (Unity's curve and speeds)
            Vector2 look = Stick(JoyAxis.RightX, JoyAxis.RightY, LookDeadzone);
            float bent = look.Length();
            if (bent > 0f)
            {
                Vector2 rate = look / bent * (Curve(bent) * LookSensitivity);
                state.LookRate = new Vector2(rate.X * YawRate, -rate.Y * PitchRate * (InvertY ? -1f : 1f));
            }

            ulong now = Time.GetTicksMsec();
            bool jump = Down(JoyButton.A);
            bool crouch = Down(JoyButton.B);
            bool sprint = Down(JoyButton.LeftStick);
            float rt = Input.GetJoyAxis(device, JoyAxis.TriggerRight), lt = Input.GetJoyAxis(device, JoyAxis.TriggerLeft);
            bool fire = rt > (_prevFire ? TriggerOff : TriggerOn);
            bool aim = lt > (_prevAim ? TriggerOff : TriggerOn);
            bool melee = Down(JoyButton.RightStick);
            bool water = Down(JoyButton.RightShoulder);
            bool pause = Down(JoyButton.Start);

            // crouch and run latch; jumping or starting to run stands you up
            if (crouch && !_prevCrouch) _crouchLatch = !_crouchLatch;
            if (sprint && !_prevSprint && !aim) _sprintLatch = !_sprintLatch;
            if (state.Move.Y <= 0.1f || aim || fire) _sprintLatch = false;   // aiming or the trigger end the run
            if ((jump && !_prevJump) || (sprint && !_prevSprint && !aim)) _crouchLatch = false;

            var use = _use.Step(Down(JoyButton.X), now);
            var weapon = _weapon.Step(Down(JoyButton.Y), now);
            var spell = _spell.Step(Down(JoyButton.LeftShoulder), now);
            var gadget = _gadget.Step(Down(JoyButton.DpadDown), now);
            var cycle = _cycle.Step(Down(JoyButton.DpadRight), now);
            var back = _back.Step(Down(JoyButton.Back), now);
            if (melee && !_prevMelee) _stickWhileAiming = aim;
            var stick = _stick.Step(melee, now);
            // aiming, a press of L3 and a tap of R3 lean out and back (Unity); letting go of the aim straightens
            if (!aim) _lean = 0f;
            else if (sprint && !_prevSprint) _lean = _lean < 0f ? 0f : -1f;
            else if (stick.tapped && _stickWhileAiming) _lean = _lean > 0f ? 0f : 1f;
            state.Lean = _lean;
            var lamp = _lamp.Step(Down(JoyButton.DpadUp), now);
            var seal = _seal.Step(Down(JoyButton.DpadLeft), now);

            state.JumpHeld = jump;
            state.JumpPressed = jump && !_prevJump;
            state.SprintHeld = _sprintLatch;
            state.CrouchHeld = _crouchLatch;
            state.CrouchPressed = crouch && !_prevCrouch;
            state.InteractPressed = use.started;
            state.InteractHeld = use.holding;
            state.ReloadPressed = use.tapped;

            state.FireHeld = fire;
            state.FirePressed = fire && !_prevFire;
            state.AimHeld = aim;
            state.AimPressed = aim && !_prevAim;
            state.MeleePressed = stick.tapped && !aim && !_stickWhileAiming;
            state.GrapplePressed = stick.started;
            state.CycleWeaponPressed = weapon.tapped;
            state.FireModePressed = weapon.started;
            state.MagicPressed = spell.tapped;
            state.InfusionPressed = spell.started;
            if (water && !_prevWater) state.EquipmentIndex = 0;
            else if (gadget.tapped) state.EquipmentIndex = 1;
            else if (gadget.started) state.EquipmentIndex = 2;
            state.CycleSealPressed = seal.tapped;
            state.TorchPressed = lamp.tapped;
            state.BatteryPressed = lamp.started;
            state.CycleSpellPressed = cycle.tapped;
            state.PingPressed = cycle.started;
            state.MapPressed = back.tapped;
            state.ScoreHeld = back.holding;
            state.PausePressed = pause && !_prevPause;
            state.CameraTogglePressed = seal.started;

            state.BikeBoostHeld = sprint || water;
            state.BikeBrakeHeld = jump;
            state.BikeHornPressed = melee && !_prevMelee;

            _prevJump = jump;
            _prevCrouch = crouch;
            _prevSprint = sprint;
            _prevFire = fire;
            _prevAim = aim;
            _prevMelee = melee;
            _prevWater = water;
            _prevPause = pause;

            return state;
        }

        /// <summary>Forgets a latched crouch or sprint.</summary>
        public void ReleaseToggles() => _crouchLatch = _sprintLatch = false;

        public void SwallowHeld()
        {
            int device = DeviceId;
            if (device < 0) return;
            bool Down(JoyButton b) => Input.IsJoyButtonPressed(device, b);
            _prevJump = Down(JoyButton.A);
            _prevCrouch = Down(JoyButton.B);
            _prevSprint = Down(JoyButton.LeftStick);
            _prevFire = Input.GetJoyAxis(device, JoyAxis.TriggerRight) > TriggerOn;
            _prevAim = Input.GetJoyAxis(device, JoyAxis.TriggerLeft) > TriggerOn;
            _prevMelee = Down(JoyButton.RightStick);
            _prevWater = Down(JoyButton.RightShoulder);
            _prevPause = Down(JoyButton.Start);
            _use.Swallow(Down(JoyButton.X));
            _weapon.Swallow(Down(JoyButton.Y));
            _spell.Swallow(Down(JoyButton.LeftShoulder));
            _gadget.Swallow(Down(JoyButton.DpadDown));
            _cycle.Swallow(Down(JoyButton.DpadRight));
            _back.Swallow(Down(JoyButton.Back));
            _lamp.Swallow(Down(JoyButton.DpadUp));
            _seal.Swallow(Down(JoyButton.DpadLeft));
            _stick.Swallow(_prevMelee);
        }

        public void NotifyFrameConsumed() { }
    }

    /// <summary>
    /// One player with keyboard, mouse and a pad all at hand: both are read and merged, so either can be picked up
    /// at any moment. OnPad says which was touched last, for the hints on screen. Feed Note with the input events.
    /// </summary>
    public sealed class KeyboardPadSeatInputSource : ISeatInputSource, IHeldState
    {
        public KeyboardMouseSeatInputSource Keyboard { get; }
        public JoypadSeatInputSource Pad { get; }
        public int SeatIndex => Keyboard.SeatIndex;
        public bool Enabled
        {
            get => Keyboard.Enabled;
            set => Keyboard.Enabled = Pad.Enabled = value;
        }
        public bool OnPad { get; private set; }
        private int _device = -1;

        public KeyboardPadSeatInputSource(KeyboardMouseSeatInputSource keyboard)
        {
            Keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
            Pad = new JoypadSeatInputSource(keyboard.SeatIndex, () => _device >= 0 ? _device : FirstPad());
        }

        private static int FirstPad()
        {
            var pads = Input.GetConnectedJoypads();
            return pads.Count > 0 ? pads[0] : -1;
        }

        /// <summary>Which pad is in hand and whether the player is on it. A resting stick that drifts is not a use.</summary>
        public void Note(InputEvent @event)
        {
            switch (@event)
            {
                case InputEventJoypadButton { Pressed: true } button:
                    Take(button.Device);
                    break;
                case InputEventJoypadMotion axis when Mathf.Abs(axis.AxisValue) > 0.5f:
                    Take(axis.Device);
                    break;
                case InputEventKey { Pressed: true }:
                case InputEventMouseButton { Pressed: true }:
                case InputEventMouseMotion motion when motion.Relative.LengthSquared() > 9f:
                    OnPad = false;
                    break;
            }
        }

        private void Take(int device)
        {
            _device = device;
            OnPad = true;
        }

        public SeatInputState Sample(float dt)
        {
            SeatInputState keys = Keyboard.Sample(dt);
            SeatInputState pad = Pad.Sample(dt);
            // what one device left latched is let go when the other takes over the same action
            if (keys.JumpPressed || keys.CrouchPressed) Pad.ReleaseToggles();
            if (pad.AimPressed) Keyboard.ReleaseToggles();
            return SeatInputState.Either(keys, pad);
        }

        public void NotifyFrameConsumed()
        {
            Keyboard.NotifyFrameConsumed();
            Pad.NotifyFrameConsumed();
        }

        public void SwallowHeld() => Pad.SwallowHeld();
    }

    /// <summary>
    /// Deterministic headless/test seat input source allowing synthetic inputs per frame.
    /// </summary>
    public sealed class SyntheticSeatInputSource : ISeatInputSource
    {
        public int SeatIndex { get; }
        public bool Enabled { get; set; } = true;
        private SeatInputState _state;

        public SyntheticSeatInputSource(int seatIndex = 0)
        {
            SeatIndex = seatIndex;
            _state = SeatInputState.Empty(seatIndex);
        }

        public void SetState(SeatInputState state)
        {
            state.SeatIndex = SeatIndex;
            _state = state;
        }

        public void Clear() => _state = SeatInputState.Empty(SeatIndex);

        public SeatInputState Sample(float dt) => Enabled ? _state : SeatInputState.Empty(SeatIndex);

        public void NotifyFrameConsumed()
        {
            _state.LookDelta = Vector2.Zero;
            _state.JumpPressed = false;
            _state.CrouchPressed = false;
            _state.InteractPressed = false;
            _state.FirePressed = false;
            _state.AimPressed = false;
            _state.ReloadPressed = false;
            _state.MeleePressed = false;
            _state.MagicPressed = false;
            _state.InfusionPressed = false;
            _state.CycleWeaponPressed = false;
            _state.FireModePressed = false;
            _state.BikeHornPressed = false;
            _state.CameraTogglePressed = false;
            _state.TorchPressed = false;
            _state.BatteryPressed = false;
            _state.CycleSpellPressed = false;
            _state.CycleSealPressed = false;
            _state.PingPressed = false;
            _state.MapPressed = false;
            _state.PausePressed = false;
            _state.GrapplePressed = false;
            _state.RequestedWeaponSlot = -1;
            _state.EquipmentIndex = -1;
        }
    }
}
