using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using GodotKit;
using Production.Economy;
using Production.Saves;
using Production.Weapons;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Characters;
using PryingEyes.Combat;
using PryingEyes.Deserto;
using PryingEyes.Multiplayer;
using PryingEyes.Proc;

namespace DesertPrototype
{
    // The parts of the self-check about the players: one with a pad, and four in split screen.
    public partial class DesertBootstrap
    {
        /// <summary>Alone, a pad is picked up at any moment: the hints turn to its buttons, the register is walked with
        /// it, the button that closes it is not also a crouch, and the keyboard takes over again.</summary>
        private async System.Threading.Tasks.Task CheckSoloPad()
        {
            async System.Threading.Tasks.Task Steps(int n)
            {
                for (int f = 0; f < n; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            void Send(InputEvent e)
            {
                Input.ParseInputEvent(e);
                Input.FlushBufferedEvents();
            }
            void Pad(JoyButton b, bool down) => Send(new InputEventJoypadButton { Device = 7, ButtonIndex = b, Pressed = down });
            void Tap(JoyButton b)
            {
                Pad(b, true);
                Pad(b, false);
            }

            Tap(JoyButton.Guide);
            await Steps(3);
            Require(_soloInput.OnPad && _p1.OnPad && _hudController.OnPad && _selectHub.OnPad, "A pad picked up does not turn the hints to its buttons");

            ToggleRegister(_p1);
            _selectHub.SelectTab(0);
            Tap(JoyButton.RightShoulder);
            Require(_selectHub.IsOpen && _selectHub.ActiveTabIndex == 1, "RB does not turn the register's page");
            _selectHub.SelectTab(5);
            await Steps(3);
            int points = PointsOf(_p1);
            Tap(JoyButton.A);
            Require(PointsOf(_p1) == points + 10000, "A does not press the button under the pad's cursor");
            Pad(JoyButton.B, true);
            await Steps(5);
            Require(!_selectHub.IsOpen, "B does not close the register");
            Require(!_player.LastInputState.CrouchHeld, "The B that closed the register also crouched");
            Pad(JoyButton.B, false);

            ulong held = 0;
            async System.Threading.Tasks.Task Click(JoyButton b)   // held a moment, as a thumb does: the game polls it
            {
                // whatever is still loading loads first: a stall while held would make a long press of it
                for (int f = 0; f < 5; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                ulong from = Time.GetTicksMsec();
                Pad(b, true);
                await Steps(2);
                Pad(b, false);
                held = Time.GetTicksMsec() - from;
                await Steps(5);
            }
            await Click(JoyButton.Back);   // a tap of Back opens the register on the sand, and closes it
            Require(_selectHub.IsOpen && !_bigMap.Visible, "Back does not open the register");
            _selectHub.SelectTab(0);
            await Steps(3);
            await Click(JoyButton.Back);
            Require(!_selectHub.IsOpen, $"Back does not close the register (held {held} ms)");

            Send(new InputEventKey { Keycode = Key.Shift, Pressed = true });
            Send(new InputEventKey { Keycode = Key.Shift, Pressed = false });
            await Steps(3);
            Require(!_soloInput.OnPad && !_p1.OnPad && !_hudController.OnPad, "The keyboard does not take the hints back");
        }

        /// <summary>Split screen with synthetic pads: each moves, shoots, rides and pays on their own; one falls and is
        /// picked up, gets up alone, dies and comes back; leaving puts player 1's screen back as it was.</summary>
        private async System.Threading.Tasks.Task CheckSplitScreen()
        {
            var pads = new[] { new SyntheticSeatInputSource(0), new SyntheticSeatInputSource(1), new SyntheticSeatInputSource(2), new SyntheticSeatInputSource(3) };
            _testSeatInput = i => pads[i];
            // resumes at the start of a physics step, so a press set here is read exactly once
            async System.Threading.Tasks.Task Steps(int n)
            {
                for (int f = 0; f < n; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            async System.Threading.Tasks.Task<int> Until(Func<bool> done, int limit)
            {
                int f = 0;
                for (; f < limit && !done(); f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                return f;
            }
            void Press(int seat, SeatInputState state) => pads[seat].SetState(state);
            SeatInputState With(Action<System.Runtime.CompilerServices.StrongBox<SeatInputState>> set)
            {
                var box = new System.Runtime.CompilerServices.StrongBox<SeatInputState>(SeatInputState.Empty(0));
                set(box);
                return box.Value;
            }

            // The pad's own mapping, fed with the events a controller sends (device 7: no real one is touched)
            var mapped = new JoypadSeatInputSource(1, () => 7);
            void Button(JoyButton b, bool down)
            {
                Input.ParseInputEvent(new InputEventJoypadButton { Device = 7, ButtonIndex = b, Pressed = down });
                Input.FlushBufferedEvents();
            }
            async System.Threading.Tasks.Task PastTheHold()
            {
                ulong until = Time.GetTicksMsec() + 360;   // past the 300 ms that make a hold
                while (Time.GetTicksMsec() < until) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Button(JoyButton.RightStick, true);
            SeatInputState pressed = mapped.Sample(0.016f);
            Button(JoyButton.RightStick, false);
            SeatInputState let = mapped.Sample(0.016f);
            Require(!pressed.MeleePressed && !pressed.GrapplePressed && let.MeleePressed && !let.GrapplePressed, "A tap on R3 is not the knife");
            Button(JoyButton.RightStick, true);
            Button(JoyButton.X, true);
            mapped.Sample(0.016f);
            await PastTheHold();
            SeatInputState held = mapped.Sample(0.016f);
            Button(JoyButton.RightStick, false);
            Button(JoyButton.X, false);
            let = mapped.Sample(0.016f);
            Require(held.GrapplePressed && held.InteractPressed && held.InteractHeld, "R3 and X held are not the grapple and use");
            Require(!let.MeleePressed && !let.ReloadPressed, "Letting go after a hold also did the tap");
            Input.ParseInputEvent(new InputEventJoypadMotion { Device = 7, Axis = JoyAxis.TriggerRight, AxisValue = 1f });
            Input.FlushBufferedEvents();
            Require(mapped.Sample(0.016f).FireHeld, "RT does not fire");
            Input.ParseInputEvent(new InputEventJoypadMotion { Device = 7, Axis = JoyAxis.TriggerRight, AxisValue = 0f });
            Input.FlushBufferedEvents();
            // the right stick is a turning speed with Unity's curve: all the way 3.2 rad/s across, under half of it at
            // half way (fine aim); a frame that had a physics step turns by its own time, not by the step's
            void Turn(float x)
            {
                Input.ParseInputEvent(new InputEventJoypadMotion { Device = 7, Axis = JoyAxis.RightX, AxisValue = x });
                Input.FlushBufferedEvents();
            }
            Turn(1f);
            Vector2 fullTurn = mapped.Sample(0.016f).LookRate;
            Turn(0.6f);
            Vector2 halfTurn = mapped.Sample(0.016f).LookRate;
            Turn(0f);
            Require(Mathf.Abs(fullTurn.X - JoypadSeatInputSource.YawRate) < 0.01f && fullTurn.Y == 0f && halfTurn.X > 0.2f
                && halfTurn.X < JoypadSeatInputSource.YawRate * 0.5f, $"The right stick does not turn as in Unity ({fullTurn}, {halfTurn})");
            var stick = new SyntheticSeatInputSource(3);
            var stickState = SeatInputState.Empty(3);
            stickState.LookRate = new Vector2(2f, 0f);
            stick.SetState(stickState);
            var sharedStick = new SharedSeatInputSource(stick);
            sharedStick.BeginPhysicsStep(1f / 60f);
            sharedStick.BeginRenderStep(1f / 144f);
            float turned = sharedStick.Sample(1f / 144f).Look(1f / 144f).X;
            Require(Mathf.Abs(turned - 2f / 144f) < 1e-5f, $"A frame with a physics step turns by the step's time ({turned} rad)");
            // aiming, L3 leans left and a tap of R3 leans right; letting go of the aim straightens
            void Aim(float v)
            {
                Input.ParseInputEvent(new InputEventJoypadMotion { Device = 7, Axis = JoyAxis.TriggerLeft, AxisValue = v });
                Input.FlushBufferedEvents();
            }
            Aim(1f);
            mapped.Sample(0.016f);
            Button(JoyButton.LeftStick, true);
            SeatInputState left = mapped.Sample(0.016f);
            Button(JoyButton.LeftStick, false);
            mapped.Sample(0.016f);
            Button(JoyButton.RightStick, true);
            mapped.Sample(0.016f);
            Button(JoyButton.RightStick, false);
            SeatInputState right = mapped.Sample(0.016f);
            Aim(0f);
            SeatInputState straight = mapped.Sample(0.016f);
            Require(left.Lean < 0f && !left.SprintHeld && right.Lean > 0f && !right.MeleePressed && straight.Lean == 0f, "Aiming, L3 and R3 do not lean");

            _pauseMenuHud.OnStartSplitScreen?.Invoke(2, true);
            await Steps(30);
            Seat two = _seats.Count == 2 ? _seats[1] : null;
            Require(two != null && _split.Seats == 2 && GetTree().Root.Disable3D, "Split screen did not start with two cells");
            Require(_gameHud.GetParent() == _split.DesignCanvas(0) && two.Hud.GetParent() == _split.DesignCanvas(1), "Each player's HUD is not in their own cell");
            Require(_vehicles.Riders.Count == 2 && _enemies.Party.Count == 2 && two.Rider.Bike != null, "The second player has no bike, or the enemies do not see them");
            Require(_split.Eye(1).GlobalPosition.DistanceTo(two.Player.Camera.GlobalPosition) < 0.5f, "The second cell does not look through the second player");

            Vector3 Place(Seat s) => _island != null && !_coopController.UseCathedralOnSand ? _island.ToLocal(s.Player.GlobalPosition) : s.Player.GlobalPosition;
            float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
            Vector3 oneAt = Place(_p1), twoAt = Place(two);
            Press(1, With(b => b.Value.Move = new Vector2(0f, -1f)));
            await Steps(40);
            pads[1].Clear();
            await Steps(10);
            Require(Flat(Place(two), twoAt) > 0.8f && Flat(Place(_p1), oneAt) < 0.2f,
                $"Only the second player should have moved ({Flat(Place(two), twoAt):0.00} m, {Flat(Place(_p1), oneAt):0.00} m)");

            // The sand is there for a player far from the first one too
            var far = new Vector3(620f, _worldRouter.GetGroundHeight(620f, -540f) + 1.5f, -540f);
            two.Player.Teleport(far);
            ulong patience = Time.GetTicksMsec() + 30000;
            while (!_streamer.GroundReady(far - new Vector3(12f, 0f, 12f), far + new Vector3(12f, 0f, 12f)) && Time.GetTicksMsec() < patience)
            {
                two.Player.Teleport(far);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            two.Player.Teleport(far);
            await Steps(90);
            Require(two.Player.IsOnFloor() && two.Player.GlobalPosition.Y > _worldRouter.GetGroundHeight(far.X, far.Z) - 0.5f,
                $"Far from the first player the second one has no ground ({two.Player.GlobalPosition})");
            two.Player.Teleport(SpawnPoint(1));
            await Steps(60);
            Require(two.Player.IsOnFloor() && _p1.Player.IsOnFloor(), "Back at the cathedral the players are not on their feet");

            int oneRounds = _combat.BuildHudWeapon().Mag, twoRounds = two.Combat.BuildHudWeapon().Mag;
            Press(1, With(b => { b.Value.FireHeld = true; b.Value.FirePressed = true; }));
            await Steps(8);
            pads[1].Clear();
            Require(two.Combat.BuildHudWeapon().Mag < twoRounds && _combat.BuildHudWeapon().Mag == oneRounds, "The second player's shot did not come out of their own gun");

            int oneHas = PointsOf(_p1), twoHas = PointsOf(two);
            _actor = two;
            bool paid = _worldRouter.TrySpendPoints(100);
            _actor = null;
            Require(paid && PointsOf(two) == twoHas - 100 && PointsOf(_p1) == oneHas, "A purchase was not paid by the one buying");

            _vehicles.MountBike(two.Rider, two.Rider.Bike);
            await Steps(5);
            Require(two.Rider.IsRidingBike && !_p1.Rider.IsInAnyVehicle, "Only the second player should be on a bike");
            Require(_audioDirector.OtherEnginesRunning == 1, "The second player's engine is not heard");
            _vehicles.Eject(two.Rider);
            await Steps(30);
            Require(!two.Rider.IsInAnyVehicle && two.Player.Visible, "The second player did not get off");
            Require(_audioDirector.OtherEnginesRunning == 0, "The second player's engine goes on after getting off");
            Require(two.Weather != null && two.Weather.AirOnly && _lakeController.Others.Contains(two.Player) && _weatherVfx.Others.Count == 1,
                "The second player has no weather, lakes or campfires of their own");
            Vector3 books = two.Rider.Position;
            Require(_cathedralWorks.SomeoneAtTheBooks(books) && !_cathedralWorks.SomeoneAtTheBooks(books + new Vector3(0f, 60f, 0f)),
                "Books do not wait for the second player standing by them");

            Press(1, With(b => b.Value.MapPressed = true));
            await Steps(5);
            Require(two.Register is { IsOpen: true } && !_selectHub.IsOpen && !two.BigMap.Visible, "The second player's Back did not open their register alone");
            Press(1, With(b => b.Value.MapPressed = true));
            await Steps(5);
            Require(!two.Register.IsOpen, "The second player's Back did not close their register");

            // each player has their own register, in their own cell, and the others play on
            ToggleRegister(two);
            await Steps(3);
            Require(two.Register is { IsOpen: true } && two.Register.GetParent() == _split.DesignCanvas(1) && !_selectHub.IsOpen && !GetTree().Paused,
                "The second player's register did not open in their cell with the game going on");
            Vector3 stood = Place(_p1);
            Press(0, With(b => b.Value.Move = new Vector2(0f, 1f)));
            await Steps(30);
            pads[0].Clear();
            Require(Flat(Place(_p1), stood) > 0.5f, "With the second player's register open the first one cannot walk");
            two.Register.SelectTab(5);
            await Steps(3);
            int mine = PointsOf(two), theirs = PointsOf(_p1);
            two.Register.PadInput(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true });
            Require(PointsOf(two) == mine + 10000 && PointsOf(_p1) == theirs, "The second player's register does not deal in their own points");

            ISeatInputSource synthetic = two.Input.Inner;
            two.Input.Inner = new JoypadSeatInputSource(1, () => 8);
            ToggleRegister(_p1);
            var closeTwo = new InputEventJoypadButton { Device = 8, ButtonIndex = JoyButton.B, Pressed = true };
            Require(RouteSeatPad(closeTwo) && !two.Register.IsOpen && _selectHub.IsOpen, "B on the second pad did not close the second player's register alone");
            _menuController._UnhandledInput(closeTwo);
            Require(_selectHub.IsOpen, "The second player's B closed the first player's register");
            _menuController._UnhandledInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            Require(!_selectHub.IsOpen && !GetTree().Paused, "Esc did not close the first player's register");

            // and their own bench, in their own cell, shut by their own pad
            _actor = two;
            OpenBench(Listino.Banchi[1]);
            _actor = null;
            Require(two.Bench != null && two.Bench.GetParent() == _split.Overlay(1) && IsSeatBusy(two) && !IsSeatBusy(_p1),
                "The second player's bench did not open in their cell");
            two.Input.Inner = new JoypadSeatInputSource(1, () => 8);
            Require(RouteSeatPad(closeTwo) && two.Bench == null, "B on the second pad did not close their bench");
            two.Input.Inner = synthetic;

            // leaning moves the head out and the enemies aim at it; running forward takes the aim and the trigger away
            Press(1, With(b => { b.Value.AimHeld = true; b.Value.Lean = 1f; }));
            await Steps(40);
            Vector3 aside = two.Player.LeanedPoint(1.6f) - (two.Player.GlobalPosition + Vector3.Up * 1.6f);
            Require(two.Player.Lean > 0.3f && aside.Dot(-two.Player.GlobalTransform.Basis.X) > 0.1f, $"The second player did not lean right ({two.Player.Lean:F2})");
            Press(1, With(b => { b.Value.AimHeld = true; b.Value.SprintHeld = true; b.Value.Move = new Vector2(0f, 1f); }));
            await Steps(30);
            Require(two.Player.IsSprinting && MathF.Abs(two.Player.Lean) < 0.05f && two.Combat.AdsBlend < 0.05f,
                $"Running did not take the aim away (run {two.Player.IsSprinting}, lean {two.Player.Lean:F3}, aim {two.Combat.AdsBlend:F2})");
            pads[1].Clear();
            await Steps(20);

            _enemies.ClearAll();
            _p1.Player.Teleport(two.Player.GlobalPosition + new Vector3(0.9f, 0.05f, 0f));
            await Steps(10);
            ApplyDamage(two, 9999f, Vector3.Zero, "autotest");
            Require(two.Downed && !two.Dead && !_enemies.Party[1].IsStanding, "The second player should be down, and left alone by the enemies");
            Press(0, With(b => b.Value.InteractHeld = true));
            int took = await Until(() => !two.Downed, 600);
            pads[0].Clear();
            Require(!two.Downed && !two.Dead && took > 150 && Mathf.IsEqualApprox(two.Health, two.MaxHealth * 0.5f),
                $"Picking up the second player did not work ({took} steps, health {two.Health})");

            two.GraceUntilMs = 0;
            ApplyDamage(two, 9999f, Vector3.Zero, "autotest");
            _p1.Player.Teleport(two.Player.GlobalPosition + new Vector3(4f, 0.05f, 0f));
            Press(1, With(b => b.Value.InteractHeld = true));
            await Steps(20);
            two.SelfHold = MathF.Max(two.SelfHold, SelfReviveTime - 0.3f);   // no need to wait the whole five seconds
            await Until(() => !two.Downed, 120);
            pads[1].Clear();
            Require(!two.Downed && !two.Dead && two.SelfReviveUsed, "The second player did not get up alone");

            two.GraceUntilMs = 0;
            ApplyDamage(two, 9999f, Vector3.Zero, "autotest");
            _graceUntilMs = 0;
            ApplyDamage(_p1, 9999f, Vector3.Zero, "autotest");
            Require(_p1.Downed && two.Downed, "Both players should be down");
            int owned = PointsOf(two);
            await Until(() => two.Dead, 300);
            Require(two.Dead && _p1.Downed && PointsOf(two) == owned - owned / 2, "With nobody left to help, the second player should die and lose half the points");
            await Until(() => !two.Dead, 400);
            Require(!two.Dead && two.Health == two.MaxHealth && two.Player.Visible && Flat(two.Player.GlobalPosition, SpawnPoint(1)) < 2.5f,
                "The second player did not come back at the cathedral");

            _menuController._UnhandledInput(new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true });
            Require(_menuController.IsPaused && GetTree().Paused, "Start on a pad does not pause");
            _menuController._UnhandledInput(new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true });
            Require(!_menuController.IsPaused && !GetTree().Paused, "Start on a pad does not resume");

            _pauseMenuHud.OnReturnToMainMenu?.Invoke();
            _menuController.SetPaused(false);
            await Steps(10);
            Require(_seats.Count == 1 && _split.Seats == 0 && !GetTree().Root.Disable3D && _gameHud.GetParent() == _hudLayer
                && _selectHub.GetParent() == _hudLayer && _selectHub.OwnsPadInput,
                "Leaving split screen did not give the screen back to player 1");
            Require(_vehicles.Riders.Count == 1 && _enemies.Party.Count == 1 && _player.Camera.Current && !_p1.Downed && !_playerDead,
                "Leaving split screen left something of the others behind, or player 1 on the ground");

            _testSeatInput = i => pads[i];
            StartSplitScreen(4, p1Pad: false);
            ApplyPausedUiState(false);
            await Steps(30);
            Require(_seats.Count == 4 && _split.Seats == 4 && _vehicles.Riders.Count == 4 && _enemies.Party.Count == 4, "Four players did not get four cells, bikes and targets");
            Require(_seats.Select(s => s.Rider.Bike).Distinct().Count() == 4 && _seats.All(s => s.Player.Visible && !s.Dead), "Four players are not all up with a bike each");
            EndSplitScreen();
            await Steps(10);
            Require(_seats.Count == 1 && _split.Seats == 0 && _vehicles.Riders.Count == 1, "Four players did not leave cleanly");
            Require(_lakeController.Others.Count == 0 && _weatherVfx.Others.Count == 0 && _worldRoot.GetChildren().OfType<DesertWeatherVfx>().Count() == 1,
                "Weather of the players gone was left behind");
            _testSeatInput = null;
            _p1.Input.Inner = _soloInput;
        }
    }
}
