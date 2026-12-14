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
    public partial class DesertBootstrap
    {
        private void BuildHudAndMenus()
        {
            _hudLayer = new CanvasLayer { Name = "HudLayer", Layer = 2 };
            AddChild(_hudLayer);

            _p1.Hud = new GameHud { Name = "GameHud" };
            _hudLayer.AddChild(_p1.Hud);

            _p1.Minimap = new MinimapHud { Name = "Minimap", MouseFilter = Control.MouseFilterEnum.Ignore };
            _hudLayer.AddChild(_p1.Minimap);

            _p1.BigMap = new BigMapHud { Name = "BigMap" };
            _hudLayer.AddChild(_p1.BigMap);

            _p1.Speedo = new SpeedometerHud { Name = "Speedometer" };
            _hudLayer.AddChild(_p1.Speedo);

            _p1.Data = new DesertHudDataSourceImpl(this, _p1);

            _p1.HudController = new DesertHudController
            {
                Name = "DesertHudController",
                CathedralOnSand = _coopController != null && _coopController.UseCathedralOnSand
            };
            AddChild(_p1.HudController);
            _p1.HudController.Initialize(_p1.Hud, _p1.Minimap, _p1.BigMap, _p1.Speedo, _p1.Data, _p1.Bridge, _atmosphere, _worldRouter);
            _p1.HudController.Dungeon = _dungeonController;
            _p1.HudController.Project = _cathedralWorks.ProjectText;
            _p1.HudController.Timers = _enemies.PowerUpText;

            // split screen's cells: above the world, under the menus
            _split = new SplitView { Name = "SplitView", OverlayLayer = 1 };
            AddChild(_split);

            _selectHub = BuildRegister(_p1);
            _hudLayer.AddChild(_selectHub);
            _selectHub.BindSystems(_magic.State, _selectHub.CameraSettings, _hudDataSource, _hudController.TileStreamer);
            _selectHub.Hud = _hudController;

            _pauseMenuHud = new PauseMenuHud { Name = "PauseMenuHud", ShowMultiplayer = _hasMultiplayerFlag, ShowSplitScreen = true, Branding = DesertMenuArt.Branding() };
            _hudLayer.AddChild(_pauseMenuHud);

            bool showMainOnStart = !_hasDesertoFlag && !_isAutomated && _splitFlag < 2;
            _menuController = new DesertMenuController
            {
                Name = "DesertMenuController",
                WorldServices = _worldRouter,
                OnTeleportPlayerToSteps = () =>
                {
                    _playerDead = false;
                    _playerHealth = _playerMaxHealth;
                    _playerShield = _playerMaxShield;
                    _damageTrail = _playerHealth;
                    SpawnPlayerAtCathedralSteps();
                },
                CloseOverlay = () =>
                {
                    if (_bigMap == null || !_bigMap.Visible) return false;
                    _bigMap.Toggle();
                    ApplyPausedUiState(false);
                    return true;
                },
                OnPausedFrame = () =>
                {
                    Vector3 focus = GetCurrentFocusPosition();
                    if (!_dungeonController.InDungeon) _streamer.UpdateAround(focus);
                    _atmosphere.UpdateAround(focus, 0f);
                },
                OnReturnStrayedBikesToGarage = () => _vehicles.RecallStrayedVehicles(),
                OnStartNewExpedition = () =>
                {
                    NewRun();
                    ApplyPausedUiState(false);
                },
                OnRestartExpedition = () =>
                {
                    NewRun();
                    ApplyPausedUiState(false);
                },
                OnReturnToMainMenu = () =>
                {
                    _saveController.SaveNow();
                    EndSplitScreen();
                    ApplyPausedUiState(true);
                },
                OnStartSplitScreen = (count, p1Pad) =>
                {
                    StartSplitScreen(count, p1Pad);
                    ApplyPausedUiState(false);
                },
                OnPauseStateChanged = paused => ApplyPausedUiState(paused),
                GetPauseTelemetry = () => (
                    IsSplitScreen
                        ? $"Schermo condiviso · {_seats.Count} giocatori · Giorno {_atmosphere.Day}"
                        : $"{_saveController.LocalCharacter?.name} · Punti: {_worldRouter.RunPoints} · Uccisioni: {_kills} · Giorno {_atmosphere.Day}",
                    _coop.Status),
                OnApplySettings = ApplySettings
            };
            _pauseMenuHud.OnUiClick = () => { if (_uiSounds) _audioDirector?.PlayUiClick(); };
            // these keep running while the menu pauses the tree
            foreach (Node n in new Node[] { _pauseMenuHud, _selectHub, _audioSynth, _audioDirector, _saveController, _coop, _coopController })
                n.ProcessMode = ProcessModeEnum.Always;
            AddChild(_menuController);
            _menuController.Initialize(_pauseMenuHud, _saveController, _coopController, _selectHub, showMainMenuOnStart: showMainOnStart);
            _menuController.IsFirstPlayers = e => !IsSplitScreen || e is not InputEventJoypadButton || SeatOfDevice(e.Device) == _p1;
            ApplyPausedUiState(showMainOnStart);
        }

        /// <summary>The objective's second line: the way up to the island or home, and where the first dungeon is (Unity's).</summary>
        private string RouteText(Vector3 p)
        {
            if (_skyIslands?.ObjectiveText(p) is { } aloft) return aloft;
            bool onSand = _island == null || !IsInstanceValid(_island) || _coopController.UseCathedralOnSand;
            if (!onSand)
                return _island.Carries(p) ? _island.ObjectiveText()
                    : "La corda dell'isola pende dal molo: agganciati e ti tira su  ·  moto: maniglia dell'ascensore";
            if (DesertWorld.DistToCathedral(p.X, p.Z) >= 125f)
                return Edition.T("Boss nelle catacombe e nei dungeon, tesori rari nelle torri; libri e armi buone alla cattedrale");
            string text = "A est la foresta, a nord i ghiacci, a ovest le praterie";
            Site first = DesertMode.DungeonsWon.Count == 0 ? DesertWorld.FirstDungeon() : null;
            if (first == null || DesertMode.IsWon(first)) return text;
            float bearing = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(first.CentreX - p.X, first.CentreZ - p.Z)), 360f);   // 0 north, 90 east
            string[] rose = { "nord", "nord-nord-est", "nord-est", "est-nord-est", "est", "est-sud-est", "sud-est", "sud-sud-est",
                "sud", "sud-sud-ovest", "sud-ovest", "ovest-sud-ovest", "ovest", "ovest-nord-ovest", "nord-ovest", "nord-nord-ovest" };
            return $"{text}  ·  a {rose[(int)((bearing + 11.25f) / 22.5f) % 16]} un dungeon (mappa: arco rosso)";
        }

        private void ApplySettings(MenuSettingsSnapshot s)
        {
            foreach (var bike in _vehicles.AllBikes) bike.BaseFovDeg = s.VerticalFov;
            if (_vehicles.Plane != null) _vehicles.Plane.BaseFovDeg = s.VerticalFov;
            foreach (Seat seat in _seats)
            {
                seat.Player.BaseFovDeg = s.VerticalFov;
                seat.Player.ThirdPersonOffset = new Vector3(s.ThirdShoulder, s.ThirdHeight, s.ThirdDistance);
                seat.Player.SetThirdPerson(s.ThirdPerson);
                if (seat.Rider.IsRidingBike) seat.Rider.Bike.SetRiderCamera(s.ThirdPerson);
                else if (seat.Rider.IsFlyingPlane) _vehicles.Plane?.SetRiderCamera(s.ThirdPerson);
                seat.Combat.MotionIntensity = s.MotionIntensity;
                seat.Player.MotionIntensity = s.MotionIntensity;
                seat.HudController.CrosshairStyle = s.CrosshairStyle;
                seat.Hud.ShowFps = s.ShowFps && seat.Index == 0;
                SetPadLook(seat.Input.Inner, s.PadSensitivity, s.InvertPadY);
                seat.Register?.CameraSettings.CopyFrom(s);
            }
            SetPadLook(_soloInput, s.PadSensitivity, s.InvertPadY);   // also while split screen has it aside
            _rawSeatInput.MouseSensitivity = 0.0022f * s.MouseSensitivity;
            _rawSeatInput.InvertY = s.InvertMouseY;
            _rawSeatInput.AimToggle = s.AimToggle;
            _rawSeatInput.SprintToggle = s.SprintToggle;
            _rawSeatInput.CrouchToggle = s.CrouchToggle;
            _uiSounds = s.UiSounds;
            _audioDirector?.SetVolumes(s.MasterVolume, s.EffectsVolume, s.MusicVolume, s.AmbienceVolume, s.MenuMusicVolume);

            _atmosphere.BrightnessEv = Mathf.Lerp(-1.3f, 1.3f, s.Brightness);   // Unity's range, 50% is neutral
            _atmosphere.GrainScale = s.GrainAmount;
            _atmosphere.VignetteScale = s.VignetteAmount;
            _atmosphere.BloomScale = s.BloomAmount;
            int shadows = Math.Clamp(s.ShadowQuality, 0, 2);
            _atmosphere.ShadowRangeScale = shadows == 0 ? 0.4f : shadows == 1 ? 0.7f : 1f;
            RenderingServer.DirectionalShadowAtlasSetSize(1024 << shadows, true);
            Window picture = GetTree().Root;
            picture.Scaling3DScale = Math.Clamp(s.RenderScalePercent, 50, 100) / 100f;
            // MSAA, as Unity had it, also smooths the small far things a screen-space filter leaves speckled
            picture.Msaa3D = s.AntiAlias >= 3 ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Disabled;
            picture.ScreenSpaceAA = s.AntiAlias == 2 ? Viewport.ScreenSpaceAAEnum.Smaa : s.AntiAlias == 1 ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
            _splitLight = s.SplitLight;
            ApplyViewLook();

            if (_isAutomated) return;   // tests keep their own window
            bool full = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
            if (full != (s.WindowMode == 1))
                DisplayServer.WindowSetMode(s.WindowMode == 1 ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetVsyncMode(s.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        }

        private static void SetPadLook(ISeatInputSource source, float sensitivity, bool invertY)
        {
            JoypadSeatInputSource pad = source is KeyboardPadSeatInputSource both ? both.Pad : source as JoypadSeatInputSource;
            if (pad == null) return;
            pad.LookSensitivity = sensitivity;
            pad.InvertY = invertY;
        }

        private void ApplyPausedUiState(bool paused)
        {
            _menuActive = paused;
            // the menu stops the world, except online where the others go on (as in Unity)
            GetTree().Paused = paused && !(_coopController?.IsNetworkCoopActive ?? false);
            _audioDirector?.SetMenuMode(paused);
            if (_isAutomated) return;
            bool captureMouse = !paused && (_selectHub == null || !_selectHub.IsOpen) && (_bigMap == null || !_bigMap.Visible) && _p1?.Bench == null;
            Input.MouseMode = captureMouse ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
        }
    }
}
