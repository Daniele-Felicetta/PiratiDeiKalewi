using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public enum MenuScreen
    {
        Hidden = 0,
        Main = 1,
        Pause = 2,
        Characters = 3,
        CharacterCreate = 4,
        Coop = 5,
        SplitScreen = 6,
        Settings = 7,
        Guide = 8,
        LeaveConfirm = 9,
        Death = 10
    }

    public sealed class MenuCharacterSummary
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public int Level { get; init; } = 1;
        public float LevelProgress { get; init; } = 0f;
        public string LookName { get; init; } = "";
        public string Details { get; init; } = "";
        public bool IsLocal { get; init; }
    }

    public sealed class MenuSettingsSnapshot
    {
        // Display
        public int WindowMode { get; set; } = 0; // 0 = Windowed, 1 = Fullscreen
        public int ResolutionPreset { get; set; } = 0; // 0 = Native, 1 = 1280x720, 2 = 1600x900, 3 = 1920x1080, 4 = 2560x1440
        public bool VSync { get; set; } = true;
        public int MaxFps { get; set; } = 0; // 0 = unlimited, or 30/60/90/120/144/240
        // Image
        public float Brightness { get; set; } = 0.5f;
        public float VerticalFov { get; set; } = 70f;
        public int ShadowQuality { get; set; } = 2;
        public int RenderScalePercent { get; set; } = 100;
        public int AntiAlias { get; set; } = 3;          // 0 off, 1 FXAA, 2 SMAA, 3 MSAA 4x
        public bool SplitLight { get; set; } = true;     // a shared screen draws fewer shadows
        public float GrainAmount { get; set; } = 1f;      // multipliers of the grade's own values, as in Unity
        public float VignetteAmount { get; set; } = 1f;
        public float BloomAmount { get; set; } = 1f;
        // Audio
        public float MasterVolume { get; set; } = 1.0f;
        public float EffectsVolume { get; set; } = 1.0f;
        public float MusicVolume { get; set; } = 1.0f;
        public float AmbienceVolume { get; set; } = 1.0f;
        public float MenuMusicVolume { get; set; } = 1.0f;
        public bool UiSounds { get; set; } = true;
        // Controls
        public float MouseSensitivity { get; set; } = 1.0f;
        public float PadSensitivity { get; set; } = 1.0f;
        public bool InvertMouseY { get; set; } = false;
        public bool InvertPadY { get; set; } = false;
        public bool AimToggle { get; set; } = false;
        public bool CrouchToggle { get; set; } = false;
        public bool SprintToggle { get; set; } = false;
        // Game
        public bool ThirdPerson { get; set; } = false;
        public float ThirdDistance { get; set; } = 2.55f;
        public float ThirdHeight { get; set; } = -0.08f;
        public float ThirdShoulder { get; set; } = 0.60f;
        public int CrosshairStyle { get; set; } = 0;
        public float MotionIntensity { get; set; } = 1.0f;
        public float CompanionScale { get; set; } = 1f;          // the cards of the others in split screen
        public bool ShowFps { get; set; } = false;
        public bool PauseOnFocusLoss { get; set; } = true;
    }

    /// <summary>
    /// The menus of a game, laid out as a register on a 1280 by 720 page drawn as large as the screen allows: main page,
    /// pause, characters, co-op, split screen, five pages of settings, a guide, the leaving warning and the death page.
    /// The words around them and the picture come from <see cref="Branding"/>; what they do is the callbacks'. Mouse,
    /// keys (arrows or WASD) and pad all drive the same highlighted entry.
    /// </summary>
    public partial class PauseMenuHud : Control
    {
        private const float PageWidth = 1280f, PageHeight = 720f;

        // Backwards-compatible callbacks
        public Action OnResume { get; set; }
        public Func<bool> CanRingReturnBell { get; set; }
        public Action OnRingReturnBell { get; set; }
        public Action OnCycleSurvivor { get; set; }
        public Action OnSave { get; set; }
        public Action OnLoad { get; set; }
        public Action OnUiClick { get; set; }
        public Action OnUiHover { get; set; }
        public Action OnHost { get; set; }
        public Action OnJoin { get; set; }
        public Action OnQuit { get; set; }

        // Extended M6 callbacks
        public Action OnNewExpedition { get; set; }
        public Action OnResumeSuspended { get; set; }
        public Action OnRestartExpedition { get; set; }
        public Action OnReturnToMainMenu { get; set; }
        public Action<string> OnSelectCharacter { get; set; }
        public Func<string, int, string> OnCreateCharacter { get; set; } // returns error or ""
        public Action<string> OnDeleteCharacter { get; set; }
        /// <summary>The character takes the next island (only where a catalog of islands was given).</summary>
        public Action<string> OnCycleIsland { get; set; }
        public int CreateIslandIndex => _createIslandIndex;
        public Action<int, string, bool> OnHostWithOptions { get; set; } // port, bindIp, allowLan
        public Action<string, int> OnJoinWithOptions { get; set; } // addr, port
        public Action<int, bool> OnStartSplitScreen { get; set; } // players 2..4, p1Pad
        /// <summary>Whether the main menu offers network co-op. Set before the node enters the tree.</summary>
        public bool ShowMultiplayer { get; set; }
        /// <summary>Whether the main menu offers local split screen. Set before the node enters the tree.</summary>
        public bool ShowSplitScreen { get; set; }
        public Action<MenuSettingsSnapshot> OnSettingsChanged { get; set; }
        public Action OnRespawnAtSteps { get; set; }
        /// <summary>The words and the picture. Set before the node enters the tree.</summary>
        public MenuBranding Branding { get; set; } = new();

        public bool IsOpen => Visible;
        public MenuScreen CurrentScreen { get; private set; } = MenuScreen.Hidden;
        public MenuSettingsSnapshot Settings { get; } = new();

        private readonly Dictionary<MenuScreen, Control> _screens = new();
        private readonly Dictionary<MenuScreen, Control> _firstFocus = new();
        private MenuScreen _returnScreen = MenuScreen.Main;
        private Control _cameFrom;      // the entry that opened a sub-screen: going back returns to it
        private float _k = 1f;          // how many screen pixels a unit of the page takes
        private Control _page;
        private Label _footerLabel;
        private Control _activeScreenNode;
        private float _screenFade = 1f;
        private bool _suppressHoverSound;

        // what the game has said, kept to build the page again at another size
        private string _who = "", _stats = "", _net = "", _coopStatus = "Offline", _survivor = "", _deathText = "";
        private bool _suspended;

        // main page
        private readonly List<Button> _mainEntries = new();
        private Button _mainResumeBtn;
        private Label _mainWhoLabel, _tipLabel;
        private int _tip;
        private float _tipClock;

        // pause
        private readonly List<Button> _pauseEntries = new();
        private Button _returnBellBtn, _survivorBtn, _saveBtn, _loadBtn, _restartBtn;
        private Label _pauseStatsLabel, _pauseNetLabel;
        private bool _restartArmed;
        private bool _footerOnPad;

        // death
        private Label _deathSummaryLabel;

        public override void _Ready()
        {
            Visible = false;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); // the preset alone would keep today's size
            PrepareInputs();

            MenuLook.Use(Branding.Palette);
            Control backdrop = Branding.Backdrop?.Invoke(this) ?? new MenuBackdrop { Animated = () => Settings.MotionIntensity > 0.01f };
            backdrop.Name = "Backdrop";
            backdrop.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(backdrop);
            backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

            Resized += Fit;
            Fit();
            ShowScreen(MenuScreen.Hidden);
        }

        // Godot's menus follow the D-pad on their own, but not the A button nor WASD
        private static void PrepareInputs()
        {
            void Also(string action, InputEvent input)
            {
                if (!InputMap.ActionHasEvent(action, input)) InputMap.ActionAddEvent(action, input);
            }
            Also("ui_accept", new InputEventJoypadButton { ButtonIndex = JoyButton.A, Device = -1 });
            Also("ui_up", new InputEventKey { PhysicalKeycode = Key.W });
            Also("ui_down", new InputEventKey { PhysicalKeycode = Key.S });
            Also("ui_left", new InputEventKey { PhysicalKeycode = Key.A });
            Also("ui_right", new InputEventKey { PhysicalKeycode = Key.D });
        }

        // the page keeps its shape and is built again when its scale changes, so that text stays sharp
        private void Fit()
        {
            Vector2 size = Size;
            if (size.X < 1f || size.Y < 1f) size = GetViewportRect().Size;
            float k = Mathf.Max(0.25f, Mathf.Min(size.X / PageWidth, size.Y / PageHeight));
            if (_page == null || !Mathf.IsEqualApprox(k, _k))
            {
                _k = k;
                Build();
            }
            _page.Position = ((size - new Vector2(PageWidth, PageHeight) * _k) * 0.5f).Round();
        }

        private void Build()
        {
            if (_page != null)
            {
                RemoveChild(_page);
                _page.QueueFree();
            }
            _screens.Clear();
            _firstFocus.Clear();
            _mainEntries.Clear();
            _pauseEntries.Clear();
            ForgetPages();

            Theme = MenuLook.Build(_k);
            _page = new Control { Name = "Page", MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(PageWidth, PageHeight) * _k };
            AddChild(_page);

            BuildFrame();
            BuildMainScreen();
            BuildPauseScreen();
            BuildCharactersScreen();
            BuildCharacterCreateScreen();
            BuildCoopScreen();
            BuildSplitScreen();
            BuildSettingsScreen();
            BuildGuideScreen();
            BuildLeaveScreen();
            BuildDeathScreen();

            ApplyWho();
            ApplyPauseStats();
            ApplyCoopStatus();
            ApplyRoster();
            RefreshCreateLook();
            RefreshCreateIsland();
            RefreshSettingsUi();
            _deathSummaryLabel.Text = _deathText;
            ShowOnly(CurrentScreen);
        }

        public void ShowScreen(MenuScreen screen)
        {
            CurrentScreen = screen;
            bool open = screen != MenuScreen.Hidden;
            Visible = open;
            Input.MouseMode = open || CoopSession.DetectAutomatedRun() ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
            ShowOnly(screen);
        }

        private void ShowOnly(MenuScreen screen)
        {
            foreach (var kv in _screens)
                kv.Value.Visible = kv.Key == screen;
            if (screen == MenuScreen.Hidden || !_screens.ContainsKey(screen)) return;

            if (screen == MenuScreen.Main) LayoutMain();
            if (screen == MenuScreen.Pause) LayoutPause();
            if (screen == MenuScreen.SplitScreen) RefreshPadCount();
            if (screen == MenuScreen.Settings) SelectSettingsPage(_settingsPage);
            if (screen == MenuScreen.Guide) SelectGuidePage(_guidePage);
            if (screen == MenuScreen.Characters) DisarmDelete();
            UpdateFooterText();
            _suppressHoverSound = true;
            FocusFirst(screen);
            _suppressHoverSound = false;
            _activeScreenNode = _screens[screen];
            if (Settings.MotionIntensity > 0.01f)
            {
                _screenFade = 0f;
                _activeScreenNode.Modulate = new Color(1f, 1f, 1f, 0f);
                _activeScreenNode.Position = new Vector2(0f, 10f * _k);
            }
            else
            {
                _screenFade = 1f;
                _activeScreenNode.Modulate = Colors.White;
                _activeScreenNode.Position = Vector2.Zero;
            }
        }

        private void UpdateFooterText()
        {
            if (_footerLabel == null) return;
            _footerLabel.Text = _footerOnPad
                ? "CROCE / LEVETTA   NAVIGA        ·        A   SCEGLI        ·        B   INDIETRO"
                : "WASD / FRECCE   NAVIGA        ·        INVIO   SCEGLI        ·        ESC   INDIETRO";
        }

        // keys and pad always have an entry under them
        private void FocusFirst(MenuScreen screen)
        {
            if (!IsInsideTree()) return;
            if (IsInstanceValid(_cameFrom) && _screens[screen].IsAncestorOf(_cameFrom) && _cameFrom.IsVisibleInTree())
            {
                _cameFrom.GrabFocus();
                _cameFrom = null;
                return;
            }
            if (_firstFocus.TryGetValue(screen, out Control first) && first.IsVisibleInTree() && first is not BaseButton { Disabled: true })
            {
                first.GrabFocus();
                if (first is LineEdit edit) edit.Edit();
                return;
            }
            foreach (Node node in _screens[screen].FindChildren("*", "Button", true, false))
            {
                var button = (Button)node;
                if (!button.IsVisibleInTree() || button.Disabled) continue;
                button.GrabFocus();
                return;
            }
        }

        public override void _Process(double delta)
        {
            if (!Visible) return;
            float dt = (float)delta;
            if (_screenFade < 1f && _activeScreenNode != null && IsInstanceValid(_activeScreenNode))
            {
                _screenFade = Mathf.Min(1f, _screenFade + dt / 0.16f);
                float ease = 1f - (1f - _screenFade) * (1f - _screenFade);
                _activeScreenNode.Modulate = new Color(1f, 1f, 1f, ease);
                _activeScreenNode.Position = new Vector2(0f, (1f - ease) * 10f * _k);
            }
            if (CurrentScreen == MenuScreen.SplitScreen) RefreshPadCount();
            if (CurrentScreen == MenuScreen.Main) TurnTips(dt);
        }

        public void SetOpen(bool open) => ShowScreen(open ? MenuScreen.Pause : MenuScreen.Hidden);
        public void Toggle() => SetOpen(!Visible);

        /// <summary>One screen back from a sub-screen, as its own "Indietro" button does; false on the screens that have none.</summary>
        public bool Back()
        {
            switch (CurrentScreen)
            {
                case MenuScreen.Characters:
                case MenuScreen.Coop:
                case MenuScreen.SplitScreen:
                case MenuScreen.Settings:
                case MenuScreen.Guide:
                    ShowScreen(_returnScreen);
                    return true;
                case MenuScreen.CharacterCreate:
                    ShowScreen(MenuScreen.Characters);
                    return true;
                case MenuScreen.LeaveConfirm:
                    ShowScreen(MenuScreen.Pause);
                    return true;
                default:
                    return false;
            }
        }

        public void SetSurvivorName(string name)
        {
            _survivor = name ?? "";
            _who = _survivor;
            ApplyWho();
        }

        public void SetMainMenuState(bool hasSuspendedRun, string characterSummary)
        {
            _suspended = hasSuspendedRun;
            _who = characterSummary ?? "";
            ApplyWho();
            if (CurrentScreen == MenuScreen.Main) LayoutMain();
        }

        private void ApplyWho()
        {
            if (_survivorBtn != null) _survivorBtn.Text = Wording.F($"Sopravvissuto: {_survivor}");
            if (_mainWhoLabel != null) _mainWhoLabel.Text = string.IsNullOrEmpty(_who) ? "" : $"◆  {_who}";
        }

        public void SetPauseStats(string statsLine, string netInfoLine)
        {
            _stats = statsLine ?? "";
            _net = netInfoLine ?? "";
            ApplyPauseStats();
        }

        private void ApplyPauseStats()
        {
            if (_pauseStatsLabel == null) return;
            _pauseStatsLabel.Text = _stats.ToUpperInvariant();
            _pauseNetLabel.Text = _net == "Offline" ? "" : _net;          // nothing to say when alone
        }

        public void ShowDeathOverlay(int lostPoints, string lostPerkName)
        {
            string perkText = string.IsNullOrEmpty(lostPerkName) ? "Nessun perk perso." : $"Ultimo perk perso: {lostPerkName}.";
            _deathText = $"Hai perso metà dei punti (-{lostPoints:N0}).\n{perkText}\n{Branding.DeathNote}";
            if (_deathSummaryLabel != null) _deathSummaryLabel.Text = _deathText;
            ShowScreen(MenuScreen.Death);
        }

        // -- the frame round every page --------------------------------------------------------------

        private void BuildFrame()
        {
            var frame = Full(_page, "Frame");
            Text(frame, Branding.House, 40, 29, 620, 20, 13, MenuLook.FrameAccent, MenuLook.Spaced);
            Text(frame, Branding.Motto, 620, 29, 620, 20, 13, MenuLook.FrameDim, null, HorizontalAlignment.Right);
            Rule(frame, 55, 62, 1170, 1, 0.4f, MenuLook.FrameAccent);
            Rule(frame, 55, 658, 1170, 1, 0.4f, MenuLook.FrameAccent);
            _footerLabel = Text(frame, "", 240, 675, 800, 20, 12, MenuLook.FrameDim, null, HorizontalAlignment.Center);
            Text(frame, Branding.Version, 1005, 675, 220, 20, 12, MenuLook.FrameDim, null, HorizontalAlignment.Right);
        }

        // -- main page -------------------------------------------------------------------------------

        private void BuildMainScreen()
        {
            var s = Screen(MenuScreen.Main);
            if (Branding.Picture != null)
            {
                Control picture = Branding.Picture(this);
                picture.MouseFilter = MouseFilterEnum.Ignore;
                Put(s, picture, 0, 0, PageWidth, PageHeight);
            }
            Rule(s, 570, 102, 1, 520, 0.3f);
            Text(s, Branding.Kicker, 90, 103, 470, 20, 13, MenuLook.Brass);
            var title = Text(s, string.Join("\n", Branding.TitleLines), 82, 130, 480, 186, Branding.TitleSize, MenuLook.Ink, MenuLook.Serif);
            title.AddThemeConstantOverride("line_spacing", -Fs(2));
            Text(s, Branding.Subtitle, 90, 314, 470, 26, 19, MenuLook.Dim, MenuLook.Italic);
            _mainWhoLabel = Text(s, "", 90, 342, 420, 24, 14, MenuLook.Brass, MenuLook.Spaced);

            _mainResumeBtn = Entry(s, Wording.T("Riprendi la spedizione sospesa"), () => { ShowScreen(MenuScreen.Hidden); OnResumeSuspended?.Invoke(); });
            var play = Entry(s, Branding.PlayText, () => { ShowScreen(MenuScreen.Hidden); OnNewExpedition?.Invoke(); });
            if (ShowMultiplayer) Entry(s, "Cooperativa", () => Open(MenuScreen.Coop, MenuScreen.Main));
            if (ShowSplitScreen) Entry(s, "Schermo condiviso", () => Open(MenuScreen.SplitScreen, MenuScreen.Main));
            Entry(s, Wording.T("Personaggi"), () => Open(MenuScreen.Characters, MenuScreen.Main));
            Entry(s, "Come si gioca", () => Open(MenuScreen.Guide, MenuScreen.Main));
            Entry(s, "Impostazioni", () => Open(MenuScreen.Settings, MenuScreen.Main));
            Entry(s, "Esci", () => OnQuit?.Invoke());
            _firstFocus[MenuScreen.Main] = play;

            Text(s, Branding.Tagline, 658, 553, 520, 36, 25, MenuLook.Ink, MenuLook.Italic, HorizontalAlignment.Center);
            Rule(s, 858, 591, 120, 1, 0.6f);
            Text(s, Branding.Tips.Length > 0 ? Branding.TipTitle : "", 758, 594, 320, 18, 12, MenuLook.Brass, null, HorizontalAlignment.Center);
            _tipLabel = Para(s, Branding.Tips.Length > 0 ? Branding.Tips[_tip % Branding.Tips.Length] : "", 640, 613, 556, 42, 15,
                MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);
        }

        // an entry of the main column: its words at the left, an arrow at the right
        private Button Entry(Control parent, string text, Action click)
        {
            var button = Btn(parent, text, 90, 369, 420, 38, 21, click);
            button.Alignment = HorizontalAlignment.Left;
            var normal = MenuLook.Box(MenuLook.Plate, MenuLook.Edge, MenuLook.Line(_k), -1, 26f * _k);
            var chosen = MenuLook.ChosenBox(_k, 26f);
            button.AddThemeStyleboxOverride("normal", normal);
            foreach (var state in new[] { "hover", "focus", "pressed", "hover_pressed" })
                button.AddThemeStyleboxOverride(state, chosen);
            Text(button, "›", 376, 3, 28, 30, 22, MenuLook.Note, null, HorizontalAlignment.Center);
            _mainEntries.Add(button);
            return button;
        }

        private void LayoutMain()
        {
            if (_mainResumeBtn == null) return;
            _mainResumeBtn.Visible = _suspended;
            int count = 0;
            foreach (var entry in _mainEntries)
                if (entry.Visible) count++;
            float pitch = count > 7 ? 34f : 38f, y = 374f;
            foreach (var entry in _mainEntries)
            {
                if (!entry.Visible) continue;
                entry.Position = new Vector2(90f, y) * _k;
                entry.Size = new Vector2(420f, pitch - 2f) * _k;
                y += pitch;
            }
        }

        private void TurnTips(float dt)
        {
            if (_tipLabel == null || Branding.Tips.Length == 0 || Settings.MotionIntensity <= 0.01f) return;
            _tipClock += dt;
            if (_tipClock >= 8f)
            {
                _tipClock = 0f;
                _tip = (_tip + 1) % Branding.Tips.Length;
                _tipLabel.Text = Branding.Tips[_tip];
            }
            _tipLabel.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(Mathf.Min(_tipClock, 8f - _tipClock) / 0.5f, 0f, 1f));
        }

        // -- pause, leaving, death -------------------------------------------------------------------

        private void BuildPauseScreen()
        {
            var s = Screen(MenuScreen.Pause);
            Title(s, "In pausa", 136);
            _pauseStatsLabel = Text(s, "", 90, 178, 1100, 22, 14, MenuLook.Brass, null, HorizontalAlignment.Center);
            _pauseNetLabel = Text(s, "", 190, 202, 900, 24, 16, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);

            Button PauseEntry(string text, Action click)
            {
                var button = Centred(s, text, 248, 340, 44, 22, click);
                _pauseEntries.Add(button);
                return button;
            }

            _firstFocus[MenuScreen.Pause] = PauseEntry("Riprendi", () => { ShowScreen(MenuScreen.Hidden); OnResume?.Invoke(); });
            _returnBellBtn = PauseEntry(Wording.T("Suona la campana del ritorno"), () =>
            {
                ShowScreen(MenuScreen.Hidden);
                OnRingReturnBell?.Invoke();
            });
            _survivorBtn = PauseEntry(Wording.T("Sopravvissuto"), () => OnCycleSurvivor?.Invoke());
            _saveBtn = PauseEntry("Salva la spedizione", () => OnSave?.Invoke());
            _loadBtn = PauseEntry("Carica la spedizione", () => OnLoad?.Invoke());
            // starting over throws the expedition away: asked twice
            _restartBtn = PauseEntry(Branding.RestartText, () =>
            {
                if (!_restartArmed)
                {
                    _restartArmed = true;
                    _restartBtn.Text = "Premi ancora per ricominciare";
                    return;
                }
                DisarmRestart();
                ShowScreen(MenuScreen.Hidden);
                OnRestartExpedition?.Invoke();
            });
            _restartBtn.FocusExited += DisarmRestart;
            PauseEntry("Impostazioni", () => Open(MenuScreen.Settings, MenuScreen.Pause));
            PauseEntry("Come si gioca", () => Open(MenuScreen.Guide, MenuScreen.Pause));
            PauseEntry("Torna al menu", () => ShowScreen(MenuScreen.LeaveConfirm));
            PauseEntry("Esci dal gioco", () => OnQuit?.Invoke());
        }

        private void DisarmRestart()
        {
            _restartArmed = false;
            if (_restartBtn != null) _restartBtn.Text = Branding.RestartText;
        }

        private void LayoutPause()
        {
            // only what the game offers: a desert expedition, for one, cannot be saved
            _returnBellBtn.Visible = OnRingReturnBell != null && (CanRingReturnBell?.Invoke() ?? false);
            _survivorBtn.Visible = OnCycleSurvivor != null;
            _saveBtn.Visible = OnSave != null;
            _loadBtn.Visible = OnLoad != null;
            DisarmRestart();
            int count = 0;
            foreach (var entry in _pauseEntries)
                if (entry.Visible) count++;
            float pitch = count > 7 ? 45f : 52f, y = 240f;
            foreach (var entry in _pauseEntries)
            {
                if (!entry.Visible) continue;
                entry.Position = new Vector2(640f - 170f, y) * _k;
                entry.Size = new Vector2(340f, pitch - 8f) * _k;
                y += pitch;
            }
        }

        private void BuildLeaveScreen()
        {
            var s = Screen(MenuScreen.LeaveConfirm);
            Title(s, "Lasciare la spedizione?", 190);
            Para(s, Branding.LeaveNote, 240, 244, 800, 90, 18, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);
            // the safe choice comes first and is the one under the pad
            Centred(s, Branding.StayText, 372, 440, 52, 22, () => ShowScreen(MenuScreen.Pause));
            Centred(s, "Torna al menu principale", 434, 440, 52, 22, () => { ShowScreen(MenuScreen.Main); OnReturnToMainMenu?.Invoke(); });
        }

        private void BuildDeathScreen()
        {
            var s = Screen(MenuScreen.Death);
            Title(s, "Sei caduto", 180, 56);
            _deathSummaryLabel = Para(s, "", 190, 236, 900, 110, 19, MenuLook.Warn, null, HorizontalAlignment.Center);
            Centred(s, Branding.RespawnText, 372, 440, 52, 22, () => { ShowScreen(MenuScreen.Hidden); OnRespawnAtSteps?.Invoke(); });
            Centred(s, "Torna al menu principale", 434, 440, 52, 22, () => { ShowScreen(MenuScreen.Main); OnReturnToMainMenu?.Invoke(); });
        }

        // -- building blocks -------------------------------------------------------------------------

        private void Open(MenuScreen screen, MenuScreen from)
        {
            _returnScreen = from;
            _cameFrom = IsInsideTree() ? GetViewport().GuiGetFocusOwner() : null;
            if (screen == MenuScreen.Settings) RefreshSettingsUi();
            ShowScreen(screen);
        }

        private Control Screen(MenuScreen id)
        {
            var node = Full(_page, id.ToString());
            node.Visible = false;
            _screens[id] = node;
            return node;
        }

        private static Control Full(Control parent, string name)
        {
            var node = new Control { Name = name, MouseFilter = MouseFilterEnum.Ignore, Size = parent.Size };
            parent.AddChild(node);
            return node;
        }

        // everything is placed in the units of the page
        private T Put<T>(Control parent, T node, float x, float y, float w, float h) where T : Control
        {
            node.Position = new Vector2(x, y) * _k;
            node.Size = new Vector2(w, h) * _k;
            parent.AddChild(node);
            return node;
        }

        private int Fs(int size) => Math.Max(7, Mathf.RoundToInt(size * _k));

        private void Rule(Control parent, float x, float y, float w, float h, float alpha, Color? colour = null)
        {
            var rule = Put(parent, new ColorRect { Color = new Color(colour ?? MenuLook.Brass, alpha), MouseFilter = MouseFilterEnum.Ignore }, x, y, w, h);
            rule.Size = new Vector2(Mathf.Max(1f, rule.Size.X), Mathf.Max(1f, rule.Size.Y));
        }

        private Label Text(Control parent, string text, float x, float y, float w, float h, int size, Color colour, Font font = null,
            HorizontalAlignment align = HorizontalAlignment.Left)
        {
            var label = new Label { Text = text, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", Fs(size));
            label.AddThemeColorOverride("font_color", colour);
            if (font != null) label.AddThemeFontOverride("font", font);
            return Put(parent, label, x, y, w, h);
        }

        private Label Para(Control parent, string text, float x, float y, float w, float h, int size, Color colour, Font font = null,
            HorizontalAlignment align = HorizontalAlignment.Left)
        {
            var label = new Label
            {
                Text = text, HorizontalAlignment = align, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore
            };
            label.AddThemeFontSizeOverride("font_size", Fs(size));
            label.AddThemeColorOverride("font_color", colour);
            if (font != null) label.AddThemeFontOverride("font", font);
            return Put(parent, label, x, y, w, h);
        }

        private Label Title(Control parent, string text, float centreY, int size = 48)
            => Text(parent, text, 90, centreY - 38, 1100, 76, size, MenuLook.Ink, MenuLook.Serif, HorizontalAlignment.Center);

        private Button Btn(Control parent, string text, float x, float y, float w, float h, int size, Action click)
        {
            var button = new Button { Text = text, ClipText = true };
            button.AddThemeFontSizeOverride("font_size", Fs(size));
            Hover(button);
            button.Pressed += () => OnUiClick?.Invoke();
            button.Pressed += () => click?.Invoke();
            return Put(parent, button, x, y, w, h);
        }

        private Button Centred(Control parent, string text, float y, float w, float h, int size, Action click)
            => Btn(parent, text, 640f - w * 0.5f, y, w, h, size, click);

        // the pointer and the pad share one highlighted entry
        private void Hover(Control control)
        {
            control.MouseEntered += () =>
            {
                if (control.IsVisibleInTree() && control is not BaseButton { Disabled: true } && !control.HasFocus())
                    control.GrabFocus();
            };
            control.FocusEntered += () =>
            {
                if (!_suppressHoverSound && IsVisibleInTree()) OnUiHover?.Invoke();
            };
        }
    }
}
