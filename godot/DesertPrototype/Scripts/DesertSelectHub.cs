using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using GodotKit;
using Production.Economy;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    public sealed class DesertCameraSettings
    {
        public float VerticalFov { get; set; } = ViewField.DefaultVertical;
        public bool ThirdPerson { get; set; } = false;
        public float ThirdDistance { get; set; } = 2.55f;
        public float ThirdHeight { get; set; } = -0.08f;
        public float ThirdShoulder { get; set; } = 0.60f;
        public float MotionIntensity { get; set; } = 1.0f;
        public float MouseSensitivity { get; set; } = 1.0f;
        public float PadSensitivity { get; set; } = 1.0f;
        public bool InvertMouseY { get; set; } = false;
        public bool InvertPadY { get; set; } = false;

        public void CopyFrom(MenuSettingsSnapshot s)
        {
            VerticalFov = s.VerticalFov;
            ThirdPerson = s.ThirdPerson;
            ThirdDistance = s.ThirdDistance;
            ThirdHeight = s.ThirdHeight;
            ThirdShoulder = s.ThirdShoulder;
            MotionIntensity = s.MotionIntensity;
            MouseSensitivity = s.MouseSensitivity;
            PadSensitivity = s.PadSensitivity;
            InvertMouseY = s.InvertMouseY;
            InvertPadY = s.InvertPadY;
        }

        public void ResetDefaults()
        {
            VerticalFov = ViewField.DefaultVertical;
            ThirdPerson = false;
            ThirdDistance = 2.55f;
            ThirdHeight = -0.08f;
            ThirdShoulder = 0.60f;
            MotionIntensity = 1.0f;
            MouseSensitivity = 1.0f;
            PadSensitivity = 1.0f;
            InvertMouseY = false;
            InvertPadY = false;
        }
    }

    /// <summary>
    /// 6-tab Desert Select Hub (Tab / M):
    /// 1. Mappa  2. Libri (dual 19-node Grimoire)  3. Magie (spells/seals + essence)
    /// 4. Bozzo Moto Store (3D SubViewport turntable + 4 stat bars + confirm + DesertGarage persistence)
    /// 5. Telecamera (FOV fan + 3rd person + sens + invert)  6. Cheat.
    /// </summary>
    public partial class DesertSelectHub : Control
    {
        private static readonly Color HubBoard = new Color(0.075f, 0.058f, 0.045f, 0.975f);
        private static readonly Color HubCard = new Color(0.135f, 0.105f, 0.080f, 1.0f);
        private static readonly Color HubBrass = new Color(0.76f, 0.60f, 0.30f, 1.0f);
        private static readonly Color HubInk = new Color(0.93f, 0.86f, 0.70f, 1.0f);
        private static readonly Color HubDim = new Color(0.93f, 0.86f, 0.70f, 0.58f);
        private static readonly Color HubOwned = new Color(0.36f, 0.075f, 0.06f, 1.0f);
        private static readonly Color HubBuyable = new Color(0.30f, 0.205f, 0.075f, 1.0f);
        private static readonly Color HubLocked = new Color(0.105f, 0.088f, 0.078f, 1.0f);
        private static readonly Color HubGreen = new Color(0.52f, 0.82f, 0.42f, 1.0f);
        private static readonly Color HubRed = new Color(0.90f, 0.30f, 0.22f, 1.0f);
        private static readonly Color SiteOrange = new Color(0.95f, 0.43f, 0.10f, 1.0f);
        private static readonly Color SitePaper = new Color(0.945f, 0.925f, 0.88f, 1.0f);
        private static readonly Color SiteInk = new Color(0.13f, 0.11f, 0.09f, 1.0f);

        // Backwards-compatible callbacks (used by DesertBootstrap until M7)
        public Action<int> OnSelectWeapon { get; set; }
        public Action<string, string, float, float> OnSelectBike { get; set; }
        public Action<string> OnBuyPerk { get; set; }
        public Action OnCycleSurvivor { get; set; }
        public Action OnSave { get; set; }
        public Action OnLoad { get; set; }
        public Action OnHost { get; set; }
        public Action OnJoin { get; set; }
        public Action OnQuit { get; set; }

        // Extended M6 callbacks & bindings
        public Func<int> GetPoints { get; set; }
        public Func<int, bool> TrySpendPoints { get; set; }
        public Action<int> AddPoints { get; set; }
        public Action<int> OnCheatMaterials { get; set; }
        public Func<bool> OnCheatToggleFlight { get; set; }
        public Func<bool> OnCheatToggleInvulnerable { get; set; }
        public Action OnCheatFullHeal { get; set; }
        public Action OnCheatMaxAmmo { get; set; }
        public Action<DesertCameraSettings> OnCameraSettingsChanged { get; set; }
        public Func<DesertBikeEntry, bool> OnPurchaseVehicleConfirmed { get; set; }

        public bool IsOpen => Visible;
        public bool IsCoopOnline { get; set; } = false;
        public int CurrentPoints { get; private set; } = 0;
        public int ActiveTabIndex => _tabs != null ? _tabs.CurrentTab : 0;
        public int TabCount => _tabs != null ? _tabs.GetTabCount() : 0;

        public MagicState Magic { get; private set; } = new();
        public DesertCameraSettings CameraSettings { get; private set; } = new();
        public IDesertHudDataSource HudDataSource { get; set; }
        public DesertTileStreamer TileStreamer { get; set; }
        public bool CathedralOnSand { get; set; } = false;
        public DesertHudController Hud { get; set; }

        private TabContainer _tabs;
        private Label _titleLabel, _spellHeader, _sealHeader;
        private Label _headerPts;

        /// <summary>The hints name the keys or the pad's buttons; a pad always has a control under its cursor.</summary>
        public bool OnPad { get; private set; }
        /// <summary>Alone, the register listens to any pad itself; shared screens hand each its player's events.</summary>
        public bool OwnsPadInput { get; set; } = true;
        /// <summary>Opening and closing it moves the mouse between pointing and looking (player 1's only).</summary>
        public bool DrivesMouse { get; set; } = true;
        private PadCursor _cursor;

        // whose garage and spells these are
        public Func<IReadOnlyList<string>> OwnedVehicles { get; set; }
        public Func<string, bool> GrantVehicle { get; set; }
        public Action SaveMagic { get; set; }

        private bool Owns(string vehicleId)
        {
            if (vehicleId == DesertCatalog.StarterBikeId) return true;
            IReadOnlyList<string> owned = OwnedVehicles?.Invoke();
            if (owned == null) return false;
            for (int i = 0; i < owned.Count; i++)
                if (owned[i] == vehicleId) return true;
            return false;
        }
        private Label _toastLabel;
        private float _toastTimer = 0f;

        // Tab 1: Mappa
        private MinimapHud _hubMapView;
        private Label _mapClockLabel;
        private Label _mapWhereLabel;
        private Label _mapBikesLabel;
        private Label _mapGoalLabel;

        // Tab 2: Libri (dual 19-node Grimoire)
        private Grimoire.Book _activeBook = Grimoire.Book.Stregoneria;
        private int _selectedNode = Grimoire.FirstInner;
        private Button _witchBookBtn;
        private Button _arsenalBookBtn;
        private DesertGrimoireView _plateView;
        private Label _cardName;
        private Label _cardTier;
        private Label _cardEffect;
        private Label _cardLore;
        private Label _cardStatus;
        private Button _cardActionBtn;

        // Tab 3: Magie
        private readonly Button[] _spellRowBtns = new Button[7];
        private readonly Button[] _sealRowBtns = new Button[7];
        private ProgressBar _essenceBar;
        private Label _essenceLabel;

        // Tab 4: Bozzo Moto Store
        private readonly List<DesertBikeEntry> _storeVehicles = new();
        private readonly List<Button> _storeRowBtns = new();
        private int _storeSelectedIdx = 0;
        private int _storeOrderCounter = 2400;
        private Label _storeUrlLabel;
        private Label _storeNameLabel;
        private Label _storeClassLabel;
        private Label _storePriceLabel;
        private Label _storeBlurbLabel;
        private Label _storeSpecsLabel;
        private Label _storeOwnedCountLabel;
        private readonly Label[] _storeBarNames = new Label[4];
        private readonly Label[] _storeBarVals = new Label[4];
        private readonly ProgressBar[] _storeBars = new ProgressBar[4];
        private Button _storeBuyBtn;
        private SubViewport _turntableViewport;
        private Node3D _turntableSpinPivot;
        private string _turntableVehicleId = "";
        private float _turntableYaw = 0.6f;
        private PanelContainer _storeDialog;
        private Label _storeDlgTitle;
        private Label _storeDlgBody;
        private Button _storeConfirmBtn;
        private Button _storeCancelBtn;
        private int _storePhase = 0; // 0 = catalog, 1 = confirm, 2 = receipt

        // Tab 5: Telecamera
        private FovFanControl _fovFan;
        private HSlider _fovSlider;
        private Label _fovVal;
        private CheckButton _thirdToggle;
        private HSlider _thirdDistSlider;
        private Label _thirdDistVal;
        private HSlider _thirdHeightSlider;
        private Label _thirdHeightVal;
        private HSlider _thirdShoulderSlider;
        private Label _thirdShoulderVal;
        private HSlider _motionSlider;
        private Label _motionVal;
        private HSlider _mouseSensSlider;
        private Label _mouseSensVal;
        private HSlider _padSensSlider;
        private Label _padSensVal;
        private CheckButton _invertMouseCheck;
        private CheckButton _invertPadCheck;
        private bool _syncingCameraUi = false;

        // Tab 6: Cheat
        private readonly Button[] _cheatBtns = new Button[6];
        private Label _cheatAvailabilityLabel;
        private bool _cheatFlightOn = false;
        private bool _cheatInvulnOn = false;

        public void BindSystems(
            MagicState magic,
            DesertCameraSettings cameraSettings,
            IDesertHudDataSource hudDataSource,
            DesertTileStreamer tileStreamer)
        {
            if (magic != null) Magic = magic;
            if (cameraSettings != null) CameraSettings = cameraSettings;
            HudDataSource = hudDataSource;
            TileStreamer = tileStreamer;
            RefreshAllTabs();
        }

        public override void _Ready()
        {
            Visible = false;
            AnchorLeft = 0f;
            AnchorTop = 0f;
            AnchorRight = 1f;
            AnchorBottom = 1f;
            OffsetLeft = 0f;
            OffsetTop = 0f;
            OffsetRight = 0f;
            OffsetBottom = 0f;

            var bg = new ColorRect { Color = new Color(0.03f, 0.025f, 0.02f, 0.72f) };
            bg.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(bg);

            var center = new CenterContainer();
            center.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(center);

            var panel = new PanelContainer { CustomMinimumSize = new Vector2(1060f, 610f) };
            panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = HubBoard,
                BorderColor = HubBrass,
                BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
                CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
                ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12
            });
            center.AddChild(panel);

            var rootVbox = new VBoxContainer();
            rootVbox.AddThemeConstantOverride("separation", 8);
            panel.AddChild(rootVbox);

            // Top bar
            var topBar = new HBoxContainer();
            var title = _titleLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            title.AddThemeColorOverride("font_color", HubInk);
            _headerPts = new Label { Text = "PUNTI: 0" };
            _headerPts.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.36f));
            topBar.AddChild(title);
            topBar.AddChild(_headerPts);
            rootVbox.AddChild(topBar);

            // 6 Tabs
            _tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            _tabs.TabChanged += _ => RefreshAllTabs();
            rootVbox.AddChild(_tabs);

            BuildMapTab();
            BuildBooksTab();
            BuildSpellsTab();
            BuildBozzoStoreTab();
            BuildCameraTab();
            BuildCheatTab();

            // Footer toast
            _toastLabel = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Right };
            _toastLabel.AddThemeColorOverride("font_color", HubBrass);
            rootVbox.AddChild(_toastLabel);

            // the pad has its own cursor, and the arrows do not walk the mouse's buttons
            foreach (Node node in FindChildren("*", "Control", true, false)) ((Control)node).FocusMode = FocusModeEnum.None;
            _cursor = new PadCursor { Name = "Cursor", Visible = false };
            _cursor.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(_cursor);

            SetOnPad(OnPad);
            RefreshAllTabs();
        }

        public void SetOnPad(bool onPad)
        {
            OnPad = onPad;
            if (_titleLabel != null)
                _titleLabel.Text = Edition.T("REGISTRO DEL DESERTO   ") + (onPad ? "(B o Back chiude · LB/RB cambiano pagina)" : "(Tab / Esc chiude)");
            if (_spellHeader != null) _spellHeader.Text = Edition.F($"MAGIE DELLA MANO SINISTRA ({(onPad ? "LB" : "Q")})");
            if (_sealHeader != null) _sealHeader.Text = Edition.F($"SIGILLI SULL'ARMA ({(onPad ? "LB tenuto" : "X")})");
            FollowCursor();
        }

        private void FollowCursor()
        {
            if (_cursor == null) return;
            _cursor.Visible = OnPad;
            _cursor.Area = _storeDialog is { Visible: true } ? _storeDialog : _tabs.GetCurrentTabControl();
            if (OnPad && Visible) _cursor.Settle();
        }

        /// <summary>This player's pad on their register. True when the event was used.</summary>
        public bool PadInput(InputEvent @event)
        {
            if (!Visible) return false;
            FollowCursor();
            if (@event is InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder or JoyButton.RightShoulder } shoulder)
            {
                if (shoulder.Pressed && _storeDialog is not { Visible: true })   // not while an order is on the table
                {
                    int count = _tabs.GetTabCount();
                    _tabs.CurrentTab = (_tabs.CurrentTab + (shoulder.ButtonIndex == JoyButton.RightShoulder ? 1 : count - 1)) % count;
                    FollowCursor();
                }
                return true;
            }
            bool used = _cursor.Handle(@event);
            if (used) FollowCursor();
            return used;
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (OwnsPadInput && PadInput(@event)) GetViewport().SetInputAsHandled();
        }

        /// <summary>In a split-screen cell: the whole register, scaled to fit it.</summary>
        public void FitInto(Vector2 room)
        {
            var design = new Vector2(1100f, 660f);
            float scale = Mathf.Min(1f, Mathf.Min(room.X / design.X, room.Y / design.Y));
            SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
            Size = design;
            Scale = new Vector2(scale, scale);
            Position = (room - design * scale) * 0.5f;
        }

        public void FillScreen()
        {
            Scale = Vector2.One;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }

        public override void _Process(double delta)
        {
            if (!Visible) return;
            float dt = (float)delta;

            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (_toastTimer <= 0f && _toastLabel != null) _toastLabel.Text = "";
            }

            if (GetPoints != null) CurrentPoints = GetPoints();
            if (_headerPts != null) _headerPts.Text = $"PUNTI: {FormatNumber(CurrentPoints)}";

            if (_turntableSpinPivot != null && _tabs != null && _tabs.CurrentTab == 3)
            {
                _turntableYaw += dt * 0.55f;
                _turntableSpinPivot.Rotation = new Vector3(0f, _turntableYaw, 0f);
            }

            if (_tabs != null && _tabs.CurrentTab == 0)
                TickMapTab();
            if (OnPad) FollowCursor();
        }

        public void SetPoints(int pts)
        {
            CurrentPoints = Math.Max(0, pts);
            if (_headerPts != null) _headerPts.Text = $"PUNTI: {FormatNumber(CurrentPoints)}";
        }

        public void SelectTab(int index)
        {
            if (_tabs == null) return;
            _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
            RefreshAllTabs();
        }

        public void SetOpen(bool open)
        {
            Visible = open;
            if (DrivesMouse)
                Input.MouseMode = open || CoopSession.DetectAutomatedRun() ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
            if (open)
            {
                _storePhase = 0;
                if (_storeDialog != null) _storeDialog.Visible = false;
                RefreshAllTabs();
                FollowCursor();
            }
        }

        public void Toggle() => SetOpen(!Visible);

        public void Say(string msg, bool bad = false)
        {
            if (_toastLabel == null) return;
            _toastLabel.Text = msg ?? "";
            _toastLabel.AddThemeColorOverride("font_color", bad ? HubRed : HubBrass);
            _toastTimer = 3.4f;
        }

        public void RefreshAllTabs()
        {
            if (GetPoints != null) CurrentPoints = GetPoints();
            if (_headerPts != null) _headerPts.Text = $"PUNTI: {FormatNumber(CurrentPoints)}";
            RefreshBooksTab();
            RefreshSpellsTab();
            RefreshBozzoStoreTab();
            SyncCameraSliders();
            RefreshCheatTab();
        }

        // ===================================================================== TAB 1: MAPPA
        private void BuildMapTab()
        {
            var hbox = new HBoxContainer { Name = "Mappa" };
            hbox.AddThemeConstantOverride("separation", 20);
            _tabs.AddChild(hbox);

            var mapHost = new Control { CustomMinimumSize = new Vector2(480f, 480f) };
            _hubMapView = new MinimapHud
            {
                Name = "HubMapView",
                Corner = false,
                WorldRange = DesertMapGen.WindowSize,
                CustomMinimumSize = new Vector2(480f, 480f)
            };
            _hubMapView.SetAnchorsPreset(LayoutPreset.FullRect);
            mapHost.AddChild(_hubMapView);
            hbox.AddChild(mapHost);

            var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 10);
            hbox.AddChild(col);

            var title = new Label { Text = "Le terre esterne" };
            title.AddThemeColorOverride("font_color", HubInk);
            col.AddChild(title);

            _mapClockLabel = new Label { Text = "ore 09:00, giorno" };
            _mapClockLabel.AddThemeColorOverride("font_color", HubDim);
            col.AddChild(_mapClockLabel);

            col.AddChild(SectionHeader("DOVE SEI"));
            _mapWhereLabel = new Label { Text = "Deserto\nx 0   z 0", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _mapWhereLabel.AddThemeColorOverride("font_color", HubInk);
            col.AddChild(_mapWhereLabel);

            col.AddChild(SectionHeader("LE TUE MOTO"));
            _mapBikesLabel = new Label { Text = "Ruggine · nel garage", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _mapBikesLabel.AddThemeColorOverride("font_color", HubInk);
            col.AddChild(_mapBikesLabel);

            col.AddChild(SectionHeader("OBIETTIVO"));
            _mapGoalLabel = new Label { Text = "Niente di preciso: il deserto è tuo.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _mapGoalLabel.AddThemeColorOverride("font_color", HubInk);
            col.AddChild(_mapGoalLabel);

            col.AddChild(SectionHeader("LEGENDA"));
            var legend = new Label
            {
                Text = Edition.T("Rosso: Tu / Nemici (<90m)  ·  Oro: Cattedrale / Corda\nTurchese: Garage / Moto  ·  Verde: Compagni"),
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            legend.AddThemeColorOverride("font_color", HubDim);
            col.AddChild(legend);
        }

        private void TickMapTab()
        {
            Vector3 p = HudDataSource != null ? HudDataSource.PlayerPosition : Vector3.Zero;
            float yaw = HudDataSource != null ? HudDataSource.PlayerYawRad : 0f;
            float hour = HudDataSource != null ? HudDataSource.Objective.Hour : DesertClock.StartHour;

            if (_hubMapView != null) Hud?.ApplyMapTo(_hubMapView); // the corner map's sheet and marks, bigger

            if (_mapClockLabel != null)
            {
                int hh = (int)hour % 24;
                int mm = (int)((hour - MathF.Floor(hour)) * 60f) % 60;
                SkyState sky = DesertClock.Evaluate(hour);
                string phase = sky.night > 0.5f ? "notte" : sky.twilight > 0.5f ? "alba o tramonto" : "giorno";
                _mapClockLabel.Text = $"ore {hh:00}:{mm:00}, {phase}";
            }

            if (_mapWhereLabel != null && Hud?.Dungeon is { InDungeon: true })
            {
                _mapWhereLabel.Text = HudDataSource != null ? HudDataSource.Objective.Line1 : Edition.T("Catacombe");
            }
            else if (_mapWhereLabel != null)
            {
                string biome = HudDataSource != null && !string.IsNullOrEmpty(HudDataSource.Objective.BiomeLabel)
                    ? HudDataSource.Objective.BiomeLabel
                    : DesertBiomes.At(p.X, p.Z, DesertWorld.Seed).Dominant.ToString();
                // home is the cathedral on the sand, else the rope that hangs from the island
                float homeX, homeZ;
                if (CathedralOnSand) DesertWorld.CathedralCentre(out homeX, out homeZ);
                else
                {
                    Vector3 island = HudDataSource?.IslandPosition ?? Vector3.Zero;
                    (homeX, homeZ) = (island.X + DesertIsland.RopeX, island.Z + DesertIsland.RopeZ);
                }
                float homeDist = CathedralOnSand
                    ? DesertWorld.DistToCathedral(p.X, p.Z)
                    : new Vector2(homeX - p.X, homeZ - p.Z).Length();
                string dir = DesertHudController.SectorDirection(p, homeX, homeZ);
                _mapWhereLabel.Text = $"{biome}\nx {Mathf.RoundToInt(p.X)}   z {Mathf.RoundToInt(p.Z)}\n{(CathedralOnSand ? Edition.T("Cattedrale") : "Corda")}: {DesertHudController.FormatDistance(homeDist)} a {dir}";
            }

            if (_mapBikesLabel != null && OwnedVehicles != null)
            {
                IReadOnlyList<string> owned = OwnedVehicles();
                _mapBikesLabel.Text = owned.Count == 0
                    ? "Ruggine (nel garage)"
                    : $"Ruggine + {owned.Count} veicoli acquistati";
            }

            if (_mapGoalLabel != null && HudDataSource != null)
            {
                string g = HudDataSource.Objective.Line2;
                _mapGoalLabel.Text = string.IsNullOrEmpty(g) ? "Niente di preciso: il deserto è tuo." : g;
            }
        }

        // ===================================================================== TAB 2: LIBRI (19-node Grimoires)
        private void BuildBooksTab()
        {
            var root = new HBoxContainer { Name = Edition.T("Libri") };
            root.AddThemeConstantOverride("separation", 16);
            _tabs.AddChild(root);

            var left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            left.AddThemeConstantOverride("separation", 8);
            root.AddChild(left);

            var bookBar = new HBoxContainer();
            bookBar.AddThemeConstantOverride("separation", 8);
            _witchBookBtn = new Button { Text = Edition.T("Libro della Stregoneria"), SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 38f) };
            _witchBookBtn.Pressed += () => { _activeBook = Grimoire.Book.Stregoneria; _selectedNode = FirstPreferredNode(_activeBook); RefreshBooksTab(); };
            _arsenalBookBtn = new Button { Text = Edition.T("Libro dell'Arsenale"), SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 38f) };
            _arsenalBookBtn.Pressed += () => { _activeBook = Grimoire.Book.Arsenale; _selectedNode = FirstPreferredNode(_activeBook); RefreshBooksTab(); };
            bookBar.AddChild(_witchBookBtn);
            bookBar.AddChild(_arsenalBookBtn);
            left.AddChild(bookBar);

            _plateView = new DesertGrimoireView
            {
                Name = "Tavola",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(420f, 316f),
                Picked = node => { _selectedNode = node; RefreshBooksTab(); },
                Activated = ActivateSelectedGrimoireNode
            };
            left.AddChild(_plateView);

            // Right detail card
            var card = new PanelContainer { CustomMinimumSize = new Vector2(340f, 0f) };
            card.AddThemeStyleboxOverride("panel", MakeCardStyle(HubCard, HubBrass));
            root.AddChild(card);

            var cardVbox = new VBoxContainer();
            cardVbox.AddThemeConstantOverride("separation", 10);
            card.AddChild(cardVbox);

            _cardName = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _cardName.AddThemeColorOverride("font_color", HubInk);
            _cardTier = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _cardTier.AddThemeColorOverride("font_color", HubDim);
            _cardEffect = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _cardEffect.AddThemeColorOverride("font_color", HubInk);
            _cardLore = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _cardLore.AddThemeColorOverride("font_color", HubDim);
            _cardStatus = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _cardStatus.AddThemeColorOverride("font_color", HubBrass);

            _cardActionBtn = new Button { Text = "COMPRA", CustomMinimumSize = new Vector2(0f, 42f) };
            _cardActionBtn.Pressed += ActivateSelectedGrimoireNode;

            cardVbox.AddChild(_cardName);
            cardVbox.AddChild(_cardTier);
            cardVbox.AddChild(_cardEffect);
            cardVbox.AddChild(_cardLore);
            cardVbox.AddChild(_cardStatus);
            cardVbox.AddChild(_cardActionBtn);
        }

        private int FirstPreferredNode(Grimoire.Book b)
        {
            int active = b == Grimoire.Book.Stregoneria ? Magic.SelectedSpell : Magic.SelectedInfusion;
            if (active >= 0) return active;
            for (int i = 0; i < Grimoire.Count; i++)
                if (Magic.Status(b, i) == Grimoire.Lock.Libero) return i;
            return 0;
        }

        private void ActivateSelectedGrimoireNode()
        {
            Grimoire.Node node = Grimoire.Of(_activeBook)[_selectedNode];
            Grimoire.Lock lockState = Magic.Status(_activeBook, _selectedNode);

            if (lockState == Grimoire.Lock.Posseduto)
            {
                if (_selectedNode >= Grimoire.FirstInner && Magic.Select(_activeBook, _selectedNode))
                {
                    Say(_activeBook == Grimoire.Book.Stregoneria
                        ? $"La mano sinistra prepara: {node.name}"
                        : Edition.F($"Sigillo pronto: {node.name}"));
                    SaveMagic?.Invoke();
                    RefreshAllTabs();
                }
                else
                {
                    Say($"«{node.name}» è già tuo.");
                }
                return;
            }

            if (lockState != Grimoire.Lock.Libero)
            {
                Say(Grimoire.LockText(_activeBook, Magic.Mask(_activeBook), _selectedNode, lockState), bad: true);
                return;
            }

            int price = Magic.Price(_activeBook, _selectedNode);
            if (!SpendPointsChecked(price))
            {
                Say($"Servono {FormatNumber(price)} punti: ti mancano {FormatNumber(price - CurrentPoints)}.", bad: true);
                return;
            }

            Magic.Buy(_activeBook, _selectedNode);
            SaveMagic?.Invoke();
            Say($"{node.name}: {node.effect}");
            RefreshAllTabs();
        }

        private void RefreshBooksTab()
        {
            if (_witchBookBtn == null) return;

            int witchOwned = CountOwned(Magic.Witch);
            int arsenalOwned = CountOwned(Magic.Arsenal);
            _witchBookBtn.Text = Edition.F($"Stregoneria ({witchOwned}/{Grimoire.Count})");
            _arsenalBookBtn.Text = $"Arsenale ({arsenalOwned}/{Grimoire.Count})";

            Grimoire.Node[] nodes = Grimoire.Of(_activeBook);
            int active = _activeBook == Grimoire.Book.Stregoneria ? Magic.SelectedSpell : Magic.SelectedInfusion;

            _plateView.Present(_activeBook, _selectedNode, active, i => Magic.Status(_activeBook, i));

            Grimoire.Node sel = nodes[_selectedNode];
            Grimoire.Lock selLock = Magic.Status(_activeBook, _selectedNode);
            int selPrice = Magic.Price(_activeBook, _selectedNode);
            _cardName.Text = sel.name;
            _cardTier.Text = Grimoire.TierName(_activeBook, sel.tier);
            _cardEffect.Text = sel.effect;
            _cardLore.Text = $"«{sel.lore}»";

            if (selLock == Grimoire.Lock.Posseduto)
            {
                _cardStatus.Text = _selectedNode >= Grimoire.FirstInner && _selectedNode == active ? "GIÀ TUO · ATTIVA" : "GIÀ TUO";
                bool canEquip = _selectedNode >= Grimoire.FirstInner && _selectedNode != active;
                _cardActionBtn.Disabled = !canEquip;
                _cardActionBtn.Text = canEquip
                    ? (_activeBook == Grimoire.Book.Stregoneria ? Edition.T("PREPARA MAGIA") : Edition.T("PREPARA SIGILLO"))
                    : "GIÀ PREPARATA";
            }
            else if (selLock == Grimoire.Lock.Libero)
            {
                bool canBuy = CurrentPoints >= selPrice;
                _cardStatus.Text = canBuy
                    ? $"IN VENDITA · {FormatNumber(selPrice)} punti"
                    : $"IN VENDITA · mancano {FormatNumber(selPrice - CurrentPoints)} punti";
                _cardActionBtn.Disabled = !canBuy;
                _cardActionBtn.Text = $"COMPRA ({FormatNumber(selPrice)} pts)";
            }
            else
            {
                _cardStatus.Text = $"BLOCCATO\n{Grimoire.LockText(_activeBook, Magic.Mask(_activeBook), _selectedNode, selLock)}";
                _cardActionBtn.Disabled = true;
                _cardActionBtn.Text = "BLOCCATO";
            }
        }

        private static int CountOwned(uint mask)
        {
            int n = 0;
            for (int i = 0; i < Grimoire.Count; i++)
                if (Grimoire.Has(mask, i)) n++;
            return n;
        }

        // ===================================================================== TAB 3: MAGIE
        private void BuildSpellsTab()
        {
            var root = new VBoxContainer { Name = Edition.T("Magie") };
            root.AddThemeConstantOverride("separation", 10);
            _tabs.AddChild(root);

            var cols = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            cols.AddThemeConstantOverride("separation", 18);
            root.AddChild(cols);

            var colLeft = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            colLeft.AddThemeConstantOverride("separation", 5);
            colLeft.AddChild(_spellHeader = SectionHeader(""));
            cols.AddChild(colLeft);

            var colRight = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            colRight.AddThemeConstantOverride("separation", 5);
            colRight.AddChild(_sealHeader = SectionHeader(""));
            cols.AddChild(colRight);

            for (int r = 0; r < 7; r++)
            {
                int rowIdx = r;
                var sb = new Button { CustomMinimumSize = new Vector2(0f, 44f), Alignment = HorizontalAlignment.Left };
                sb.Pressed += () => ActivateSpellRow(Grimoire.Book.Stregoneria, rowIdx);
                _spellRowBtns[r] = sb;
                colLeft.AddChild(sb);

                var ib = new Button { CustomMinimumSize = new Vector2(0f, 44f), Alignment = HorizontalAlignment.Left };
                ib.Pressed += () => ActivateSpellRow(Grimoire.Book.Arsenale, rowIdx);
                _sealRowBtns[r] = ib;
                colRight.AddChild(ib);
            }

            var essRow = new HBoxContainer();
            essRow.AddThemeConstantOverride("separation", 12);
            var essName = new Label { Text = Edition.T("ESSENZA") };
            essName.AddThemeColorOverride("font_color", HubBrass);
            _essenceBar = new ProgressBar { CustomMinimumSize = new Vector2(360f, 16f), MaxValue = 100f, Value = 60f, ShowPercentage = false };
            _essenceLabel = new Label { Text = "60 / 100" };
            _essenceLabel.AddThemeColorOverride("font_color", HubInk);
            essRow.AddChild(essName);
            essRow.AddChild(_essenceBar);
            essRow.AddChild(_essenceLabel);
            root.AddChild(essRow);
        }

        private void ActivateSpellRow(Grimoire.Book book, int row)
        {
            int nodeIdx = row < 6 ? Grimoire.FirstInner + row : Grimoire.Supreme;
            Grimoire.Lock st = Magic.Status(book, nodeIdx);
            Grimoire.Node nd = Grimoire.Of(book)[nodeIdx];

            if (st == Grimoire.Lock.Posseduto)
            {
                if (Magic.Select(book, nodeIdx))
                {
                    Say(book == Grimoire.Book.Stregoneria ? Edition.F($"Magia preparata: {nd.name}") : Edition.F($"Sigillo pronto: {nd.name}"));
                    SaveMagic?.Invoke();
                    RefreshAllTabs();
                }
                return;
            }

            _activeBook = book;
            _selectedNode = nodeIdx;
            SelectTab(1); // Jump to Libri tab so player can buy it
            Say(st == Grimoire.Lock.Libero ? Edition.F($"«{nd.name}» si acquista in Libri.") : Grimoire.LockText(book, Magic.Mask(book), nodeIdx, st), st != Grimoire.Lock.Libero);
        }

        private void RefreshSpellsTab()
        {
            if (_essenceBar == null) return;

            for (int r = 0; r < 7; r++)
            {
                int nodeIdx = r < 6 ? Grimoire.FirstInner + r : Grimoire.Supreme;
                UpdateSpellButton(_spellRowBtns[r], Grimoire.Book.Stregoneria, nodeIdx);
                UpdateSpellButton(_sealRowBtns[r], Grimoire.Book.Arsenale, nodeIdx);
            }

            _essenceBar.MaxValue = Magic.EssenceMax;
            _essenceBar.Value = Magic.Essence;
            _essenceLabel.Text = $"{Mathf.RoundToInt(Magic.Essence)} / {Mathf.RoundToInt(Magic.EssenceMax)} (+{Magic.Regen(false):0.0}/s, +{Magic.KillGain:0}/kill)";
        }

        private void UpdateSpellButton(Button btn, Grimoire.Book book, int nodeIdx)
        {
            if (btn == null) return;
            Grimoire.Node nd = Grimoire.Of(book)[nodeIdx];
            Grimoire.Lock st = Magic.Status(book, nodeIdx);
            int active = book == Grimoire.Book.Stregoneria ? Magic.SelectedSpell : Magic.SelectedInfusion;
            float cost = book == Grimoire.Book.Stregoneria ? MagicState.SpellCost(nodeIdx) : MagicState.InfusionCost(nodeIdx);
            string tag = st == Grimoire.Lock.Posseduto
                ? (nodeIdx == active ? "ATTIVA" : "PRONTA")
                : st == Grimoire.Lock.Libero ? "IN VENDITA" : "BLOCCATA";
            btn.Text = Edition.F($"{nd.name}  [{cost:0} ess]  —  {tag}");
            Color bg = st == Grimoire.Lock.Posseduto ? (nodeIdx == active ? HubOwned : HubCard)
                : st == Grimoire.Lock.Libero ? HubBuyable : HubLocked;
            btn.AddThemeStyleboxOverride("normal", MakeCardStyle(bg, nodeIdx == active ? HubGreen : HubBrass));
        }

        // ===================================================================== TAB 4: BOZZO MOTO STORE
        private void BuildBozzoStoreTab()
        {
            _storeVehicles.Clear();
            foreach (DesertBikeEntry b in DesertCatalog.BikesCatalog)
            {
                if (!b.IsStarter) _storeVehicles.Add(b);
            }

            var outer = new Control { Name = "Bozzo Moto Store" };
            _tabs.AddChild(outer);

            var mainVbox = new VBoxContainer();
            mainVbox.SetAnchorsPreset(LayoutPreset.FullRect);
            mainVbox.AddThemeConstantOverride("separation", 6);
            outer.AddChild(mainVbox);

            // Browser URL bar
            var chrome = new PanelContainer();
            chrome.AddThemeStyleboxOverride("panel", MakeCardStyle(new Color(0.15f, 0.145f, 0.14f), SiteOrange, 1));
            var chromeH = new HBoxContainer();
            chrome.AddChild(chromeH);
            _storeUrlLabel = new Label { Text = "https://www.bozzomoto.store/negozio/", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _storeUrlLabel.AddThemeColorOverride("font_color", new Color(0.85f, 0.82f, 0.74f));
            _storeOwnedCountLabel = new Label { Text = "0 nel garage" };
            _storeOwnedCountLabel.AddThemeColorOverride("font_color", SiteOrange);
            chromeH.AddChild(_storeUrlLabel);
            chromeH.AddChild(_storeOwnedCountLabel);
            mainVbox.AddChild(chrome);

            // Store body
            var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            body.AddThemeConstantOverride("separation", 12);
            mainVbox.AddChild(body);

            // Left catalog list
            var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(270f, 0f) };
            var listVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            listVbox.AddThemeConstantOverride("separation", 4);
            scroll.AddChild(listVbox);
            body.AddChild(scroll);

            _storeRowBtns.Clear();
            for (int i = 0; i < _storeVehicles.Count; i++)
            {
                int idx = i;
                DesertBikeEntry b = _storeVehicles[i];
                var btn = new Button
                {
                    Text = $"{b.Name} — {FormatNumber(b.Price)} pts\n{b.Klass}",
                    CustomMinimumSize = new Vector2(250f, 50f),
                    Alignment = HorizontalAlignment.Left
                };
                btn.Pressed += () => { _storeSelectedIdx = idx; RefreshBozzoStoreTab(); };
                _storeRowBtns.Add(btn);
                listVbox.AddChild(btn);
            }

            // Center 3D SubViewport turntable + blurb
            var centerCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            centerCol.AddThemeConstantOverride("separation", 6);
            body.AddChild(centerCol);

            var vpContainer = new SubViewportContainer
            {
                CustomMinimumSize = new Vector2(360f, 250f),
                Stretch = true
            };
            _turntableViewport = new SubViewport
            {
                Size = new Vector2I(360, 250),
                OwnWorld3D = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
            };
            BuildTurntableScene(_turntableViewport);
            vpContainer.AddChild(_turntableViewport);
            centerCol.AddChild(vpContainer);

            var spinBar = new HBoxContainer();
            var spinL = new Button { Text = "< Ruota", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            spinL.Pressed += () => _turntableYaw -= 0.45f;
            var spinR = new Button { Text = "Ruota >", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            spinR.Pressed += () => _turntableYaw += 0.45f;
            spinBar.AddChild(spinL);
            spinBar.AddChild(spinR);
            centerCol.AddChild(spinBar);

            _storeBlurbLabel = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _storeBlurbLabel.AddThemeColorOverride("font_color", HubInk);
            centerCol.AddChild(_storeBlurbLabel);

            // Right specs & buy panel
            var rightCol = new PanelContainer { CustomMinimumSize = new Vector2(280f, 0f) };
            rightCol.AddThemeStyleboxOverride("panel", MakeCardStyle(SitePaper, SiteOrange, 2));
            body.AddChild(rightCol);

            var infoVbox = new VBoxContainer();
            infoVbox.AddThemeConstantOverride("separation", 6);
            rightCol.AddChild(infoVbox);

            _storeNameLabel = new Label { Text = "" };
            _storeNameLabel.AddThemeColorOverride("font_color", SiteInk);
            _storeClassLabel = new Label { Text = "" };
            _storeClassLabel.AddThemeColorOverride("font_color", SiteOrange);
            _storePriceLabel = new Label { Text = "" };
            _storePriceLabel.AddThemeColorOverride("font_color", SiteInk);
            infoVbox.AddChild(_storeNameLabel);
            infoVbox.AddChild(_storeClassLabel);
            infoVbox.AddChild(_storePriceLabel);

            string[] defaultBars = { "VELOCITÀ", "ACCELERAZIONE", "CURVA", "FRENATA" };
            for (int i = 0; i < 4; i++)
            {
                var row = new HBoxContainer();
                _storeBarNames[i] = new Label { Text = defaultBars[i], SizeFlagsHorizontal = SizeFlags.ExpandFill };
                _storeBarNames[i].AddThemeColorOverride("font_color", SiteInk);
                _storeBarVals[i] = new Label { Text = "0", HorizontalAlignment = HorizontalAlignment.Right };
                _storeBarVals[i].AddThemeColorOverride("font_color", SiteInk);
                row.AddChild(_storeBarNames[i]);
                row.AddChild(_storeBarVals[i]);
                infoVbox.AddChild(row);

                _storeBars[i] = new ProgressBar { MaxValue = 1f, Value = 0.5f, CustomMinimumSize = new Vector2(0f, 10f), ShowPercentage = false };
                infoVbox.AddChild(_storeBars[i]);
            }

            _storeSpecsLabel = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _storeSpecsLabel.AddThemeColorOverride("font_color", new Color(0.35f, 0.31f, 0.27f));
            infoVbox.AddChild(_storeSpecsLabel);

            _storeBuyBtn = new Button { Text = "COMPRA", CustomMinimumSize = new Vector2(0f, 44f) };
            _storeBuyBtn.Pressed += OnStoreBuyClicked;
            infoVbox.AddChild(_storeBuyBtn);

            // Confirmation / Receipt Modal Overlay
            _storeDialog = new PanelContainer
            {
                Visible = false,
                CustomMinimumSize = new Vector2(460f, 200f)
            };
            _storeDialog.SetAnchorsPreset(LayoutPreset.Center);
            _storeDialog.AddThemeStyleboxOverride("panel", MakeCardStyle(SitePaper, SiteOrange, 3));
            outer.AddChild(_storeDialog);

            var dlgVbox = new VBoxContainer();
            dlgVbox.AddThemeConstantOverride("separation", 12);
            _storeDialog.AddChild(dlgVbox);

            _storeDlgTitle = new Label { Text = "Confermi l'ordine?" };
            _storeDlgTitle.AddThemeColorOverride("font_color", SiteInk);
            _storeDlgBody = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _storeDlgBody.AddThemeColorOverride("font_color", SiteInk);
            dlgVbox.AddChild(_storeDlgTitle);
            dlgVbox.AddChild(_storeDlgBody);

            var dlgBtns = new HBoxContainer();
            dlgBtns.AddThemeConstantOverride("separation", 12);
            _storeConfirmBtn = new Button { Text = "CONFERMA", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 38f) };
            _storeConfirmBtn.Pressed += OnStoreDialogConfirm;
            _storeCancelBtn = new Button { Text = "ANNULLA", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 38f) };
            _storeCancelBtn.Pressed += () => { _storePhase = 0; _storeDialog.Visible = false; Say("Ordine annullato."); };
            dlgBtns.AddChild(_storeConfirmBtn);
            dlgBtns.AddChild(_storeCancelBtn);
            dlgVbox.AddChild(dlgBtns);
        }

        private void BuildTurntableScene(SubViewport vp)
        {
            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.14f, 0.12f, 0.10f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.88f, 0.84f, 0.78f),
                AmbientLightEnergy = 0.75f
            };
            vp.AddChild(new WorldEnvironment { Environment = env });

            var sun = new DirectionalLight3D
            {
                LightColor = new Color(1.0f, 0.94f, 0.82f),
                LightEnergy = 1.6f,
                Rotation = new Vector3(-0.7f, 0.6f, 0f)
            };
            vp.AddChild(sun);

            var cam = new Camera3D
            {
                Position = new Vector3(0f, 1.35f, 3.6f),
                Fov = 42f
            };
            cam.LookAtFromPosition(cam.Position, new Vector3(0f, 0.55f, 0f), Vector3.Up);
            vp.AddChild(cam);

            var plinth = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 1.5f, BottomRadius = 1.65f, Height = 0.14f, RadialSegments = 32 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.20f, 0.16f), Roughness = 0.55f }
            };
            vp.AddChild(plinth);

            _turntableSpinPivot = new Node3D { Name = "TurntableSpinPivot", Position = new Vector3(0f, 0.10f, 0f) };
            vp.AddChild(_turntableSpinPivot);
        }

        private void UpdateTurntableModel(DesertBikeEntry b)
        {
            if (_turntableSpinPivot == null || b == null || _turntableVehicleId == b.Id) return;
            _turntableVehicleId = b.Id;

            foreach (Node child in _turntableSpinPivot.GetChildren())
                child.QueueFree();

            Node3D model = b.IsPlane ? PlaneRig.BuildAirframe() : AssetLoader.InstantiateOrFallback(b.ModelPath, () =>
            {
                var root = new Node3D();
                var frame = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.45f, 0.55f, 1.9f) },
                    Position = new Vector3(0f, 0.55f, 0f),
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = SiteOrange, Roughness = 0.35f, Metallic = 0.5f }
                };
                root.AddChild(frame);
                return root;
            });
            model.Scale = Vector3.One * (b.IsPlane ? 0.45f : Mathf.Clamp(b.Scale, 0.85f, 1.25f));
            _turntableSpinPivot.AddChild(model);
        }

        private void OnStoreBuyClicked()
        {
            if (_storeSelectedIdx < 0 || _storeSelectedIdx >= _storeVehicles.Count) return;
            DesertBikeEntry b = _storeVehicles[_storeSelectedIdx];
            bool owned = Owns(b.Id);

            if (owned)
            {
                OnSelectBike?.Invoke(b.Name, b.ModelPath, b.TopSpeed, b.BoostSpeed);
                Say($"{b.Name} selezionata dal tuo garage!");
                return;
            }

            if (CurrentPoints < b.Price)
            {
                Say($"Per {b.Name} servono ancora {FormatNumber(b.Price - CurrentPoints)} punti.", bad: true);
                return;
            }

            _storePhase = 1;
            _storeDlgTitle.Text = "Confermi l'ordine?";
            _storeDlgBody.Text = $"Bozzo Moto Store ti consegna {b.Name}.\nCosto: {FormatNumber(b.Price)} punti. Te ne restano {FormatNumber(CurrentPoints - b.Price)}.";
            _storeConfirmBtn.Text = "CONFERMA";
            _storeCancelBtn.Visible = true;
            _storeDialog.Visible = true;
        }

        private void OnStoreDialogConfirm()
        {
            if (_storePhase == 2)
            {
                _storePhase = 0;
                _storeDialog.Visible = false;
                return;
            }

            if (_storeSelectedIdx < 0 || _storeSelectedIdx >= _storeVehicles.Count) return;
            DesertBikeEntry b = _storeVehicles[_storeSelectedIdx];

            bool paid = SpendPointsChecked(b.Price);
            if (!paid)
            {
                _storePhase = 0;
                _storeDialog.Visible = false;
                Say("Punti insufficienti.", bad: true);
                return;
            }

            if (GrantVehicle != null && !GrantVehicle(b.Id))
            {
                AddPoints?.Invoke(b.Price);
                if (GetPoints != null) CurrentPoints = GetPoints();
                _storePhase = 0;
                _storeDialog.Visible = false;
                Say("Non riesco a salvare l'acquisto: punti restituiti.", bad: true);
                return;
            }
            bool spawned = OnPurchaseVehicleConfirmed?.Invoke(b) ?? false;
            OnSelectBike?.Invoke(b.Name, b.ModelPath, b.TopSpeed, b.BoostSpeed);

            _storeOrderCounter += 17;
            _storePhase = 2;
            _storeDlgTitle.Text = "Ordine confermato!";
            _storeDlgBody.Text = $"{b.Name} è tua per sempre e ti aspetta {(b.IsPlane ? "sul piazzale" : "nel garage")}!\nOrdine BM-{_storeOrderCounter} · {FormatNumber(b.Price)} pts" + (spawned ? " · Pronta" : "");
            _storeConfirmBtn.Text = "CONTINUA";
            _storeCancelBtn.Visible = false;
            Say($"{b.Name} acquistata!");
            RefreshAllTabs();
        }

        private void RefreshBozzoStoreTab()
        {
            if (_storeVehicles.Count == 0 || _storeNameLabel == null) return;
            _storeSelectedIdx = Math.Clamp(_storeSelectedIdx, 0, _storeVehicles.Count - 1);
            DesertBikeEntry d = _storeVehicles[_storeSelectedIdx];

            UpdateTurntableModel(d);

            int ownedCount = 0;
            for (int i = 0; i < _storeRowBtns.Count; i++)
            {
                DesertBikeEntry item = _storeVehicles[i];
                bool itemOwned = Owns(item.Id);
                if (itemOwned) ownedCount++;
                _storeRowBtns[i].Text = itemOwned
                    ? $"{item.Name} — [NEL GARAGE]\n{item.Klass}"
                    : $"{item.Name} — {FormatNumber(item.Price)} pts\n{item.Klass}";
                _storeRowBtns[i].AddThemeStyleboxOverride("normal", MakeCardStyle(
                    i == _storeSelectedIdx ? new Color(0.28f, 0.16f, 0.08f) : HubCard,
                    i == _storeSelectedIdx ? SiteOrange : HubBrass,
                    i == _storeSelectedIdx ? 2 : 1));
            }

            bool owned = Owns(d.Id);
            _storeUrlLabel.Text = $"https://www.bozzomoto.store/negozio/{d.Id}";
            _storeOwnedCountLabel.Text = $"{ownedCount} su {_storeVehicles.Count} nel garage";
            _storeNameLabel.Text = d.Name;
            _storeClassLabel.Text = d.Klass.ToUpperInvariant();
            _storePriceLabel.Text = $"{FormatNumber(d.Price)} punti";
            _storeBlurbLabel.Text = d.Tagline;

            _storeBarNames[0].Text = "VELOCITÀ";
            _storeBarNames[1].Text = d.IsPlane ? "DECOLLO DA" : "ACCELERAZIONE";
            _storeBarNames[2].Text = d.IsPlane ? "SALITA" : "CURVA";
            _storeBarNames[3].Text = d.IsPlane ? "QUOTA MAX" : "FRENATA";

            _storeBarVals[0].Text = $"{Mathf.RoundToInt(d.TopSpeed * 3.6f)} km/h";
            _storeBarVals[1].Text = d.IsPlane ? $"{Mathf.RoundToInt(DesertFlight.TakeoffSpeed * 3.6f)} km/h" : $"x{d.AccelMult:0.00}";
            _storeBarVals[2].Text = d.IsPlane ? $"{DesertFlight.ClimbSpeed:0} m/s" : $"x{d.TurnMult:0.00}";
            _storeBarVals[3].Text = d.IsPlane ? $"{DesertFlight.Ceiling:0} m" : $"x{d.BrakeMult:0.00}";

            _storeBars[0].Value = Mathf.Clamp((d.TopSpeed - 20f) / 22f, 0.05f, 1f);
            _storeBars[1].Value = d.IsPlane ? 0.65f : Mathf.Clamp((d.AccelMult - 0.8f) / 0.8f, 0.05f, 1f);
            _storeBars[2].Value = d.IsPlane ? 0.70f : Mathf.Clamp((d.TurnMult - 0.7f) / 0.6f, 0.05f, 1f);
            _storeBars[3].Value = d.IsPlane ? 0.85f : Mathf.Clamp((d.BrakeMult - 0.8f) / 0.6f, 0.05f, 1f);

            _storeSpecsLabel.Text = d.IsPlane
                ? Edition.T("Consegna all'aperto sul sagrato.")
                : $"{Mathf.RoundToInt(d.Horsepower)} CV · {Mathf.RoundToInt(d.MassKg)} kg · turbo {Mathf.RoundToInt(d.BoostSpeed * 3.6f)} km/h";

            _storeBuyBtn.Text = owned
                ? "USA DAL GARAGE"
                : CurrentPoints >= d.Price
                    ? $"COMPRA ({FormatNumber(d.Price)} pts)"
                    : $"MANCANO {FormatNumber(d.Price - CurrentPoints)} PUNTI";
        }

        // ===================================================================== TAB 5: TELECAMERA
        private void BuildCameraTab()
        {
            var root = new HBoxContainer { Name = "Telecamera" };
            root.AddThemeConstantOverride("separation", 18);
            _tabs.AddChild(root);

            var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 6);
            root.AddChild(col);

            (_fovSlider, _fovVal) = AddSliderRow(col, "Campo visivo", ViewField.MinVertical, ViewField.MaxVertical, 1f, v =>
            {
                CameraSettings.VerticalFov = v;
                NotifyCameraChanged();
            });
            _thirdToggle = AddToggleRow(col, "Terza persona", v => { CameraSettings.ThirdPerson = v; NotifyCameraChanged(); });
            (_thirdDistSlider, _thirdDistVal) = AddSliderRow(col, "Distanza 3ª persona", 1.8f, 4.5f, 0.05f, v => { CameraSettings.ThirdDistance = v; NotifyCameraChanged(); });
            (_thirdHeightSlider, _thirdHeightVal) = AddSliderRow(col, "Altezza 3ª persona", -0.35f, 0.9f, 0.05f, v => { CameraSettings.ThirdHeight = v; NotifyCameraChanged(); });
            (_thirdShoulderSlider, _thirdShoulderVal) = AddSliderRow(col, "Spalla 3ª persona", -0.9f, 0.9f, 0.05f, v => { CameraSettings.ThirdShoulder = v; NotifyCameraChanged(); });
            (_motionSlider, _motionVal) = AddSliderRow(col, "Intensità movimenti", 0f, 1f, 0.05f, v => { CameraSettings.MotionIntensity = v; NotifyCameraChanged(); });
            (_mouseSensSlider, _mouseSensVal) = AddSliderRow(col, "Sensibilità mouse", 0.25f, 3.0f, 0.05f, v => { CameraSettings.MouseSensitivity = v; NotifyCameraChanged(); });
            (_padSensSlider, _padSensVal) = AddSliderRow(col, "Sensibilità controller", 0.25f, 3.0f, 0.05f, v => { CameraSettings.PadSensitivity = v; NotifyCameraChanged(); });
            _invertMouseCheck = AddToggleRow(col, "Asse Y mouse invertito", v => { CameraSettings.InvertMouseY = v; NotifyCameraChanged(); });
            _invertPadCheck = AddToggleRow(col, "Asse Y controller invertito", v => { CameraSettings.InvertPadY = v; NotifyCameraChanged(); });

            var resetBtn = new Button { Text = "RIPRISTINA VALORI DI PARTENZA", CustomMinimumSize = new Vector2(0f, 36f) };
            resetBtn.Pressed += () =>
            {
                CameraSettings.ResetDefaults();
                SyncCameraSliders();
                NotifyCameraChanged();
                Say("Impostazioni telecamera ripristinate.");
            };
            col.AddChild(resetBtn);

            // Right FOV Fan visualizer
            _fovFan = new FovFanControl { CustomMinimumSize = new Vector2(310f, 320f) };
            root.AddChild(_fovFan);
        }

        private (HSlider slider, Label valLabel) AddSliderRow(VBoxContainer parent, string title, float min, float max, float step, Action<float> onChanged)
        {
            var row = new HBoxContainer();
            var lbl = new Label { Text = title, CustomMinimumSize = new Vector2(210f, 0f) };
            lbl.AddThemeColorOverride("font_color", HubInk);
            var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var valLbl = new Label { Text = "", CustomMinimumSize = new Vector2(72f, 0f), HorizontalAlignment = HorizontalAlignment.Right };
            valLbl.AddThemeColorOverride("font_color", HubBrass);
            slider.ValueChanged += v =>
            {
                if (_syncingCameraUi) return;
                onChanged?.Invoke((float)v);
                SyncCameraSliders();
            };
            row.AddChild(lbl);
            row.AddChild(slider);
            row.AddChild(valLbl);
            parent.AddChild(row);
            return (slider, valLbl);
        }

        private CheckButton AddToggleRow(VBoxContainer parent, string title, Action<bool> onChanged)
        {
            var chk = new CheckButton { Text = title };
            chk.AddThemeColorOverride("font_color", HubInk);
            chk.Toggled += on =>
            {
                if (_syncingCameraUi) return;
                onChanged?.Invoke(on);
            };
            parent.AddChild(chk);
            return chk;
        }

        private void SyncCameraSliders()
        {
            if (_fovSlider == null) return;
            _syncingCameraUi = true;
            _fovSlider.Value = CameraSettings.VerticalFov;
            float across = ViewField.Across(ViewField.Standing(CameraSettings.VerticalFov, 16f / 9f), 16f / 9f);
            _fovVal.Text = $"{Mathf.RoundToInt(across)}°";
            _fovFan?.SetFovDegrees(across);

            _thirdToggle.ButtonPressed = CameraSettings.ThirdPerson;
            _thirdDistSlider.Value = CameraSettings.ThirdDistance;
            _thirdDistVal.Text = $"{CameraSettings.ThirdDistance:0.00} m";
            _thirdHeightSlider.Value = CameraSettings.ThirdHeight;
            _thirdHeightVal.Text = $"{Mathf.RoundToInt(CameraSettings.ThirdHeight * 100f):+0;-0;0} cm";
            _thirdShoulderSlider.Value = CameraSettings.ThirdShoulder;
            _thirdShoulderVal.Text = $"{Mathf.RoundToInt(CameraSettings.ThirdShoulder * 100f):+0;-0;0} cm";
            _motionSlider.Value = CameraSettings.MotionIntensity;
            _motionVal.Text = $"{Mathf.RoundToInt(CameraSettings.MotionIntensity * 100f)}%";
            _mouseSensSlider.Value = CameraSettings.MouseSensitivity;
            _mouseSensVal.Text = $"{CameraSettings.MouseSensitivity:0.00}";
            _padSensSlider.Value = CameraSettings.PadSensitivity;
            _padSensVal.Text = $"{CameraSettings.PadSensitivity:0.00}";
            _invertMouseCheck.ButtonPressed = CameraSettings.InvertMouseY;
            _invertPadCheck.ButtonPressed = CameraSettings.InvertPadY;
            _syncingCameraUi = false;
        }

        private void NotifyCameraChanged() => OnCameraSettingsChanged?.Invoke(CameraSettings);

        // ===================================================================== TAB 6: CHEAT
        private void BuildCheatTab()
        {
            var root = new VBoxContainer { Name = "Cheat" };
            root.AddThemeConstantOverride("separation", 10);
            _tabs.AddChild(root);

            string[] labels =
            {
                "Punti (+10.000) — Aggiungi punti da spendere in partita",
                Edition.T("Materiali (+100 per tipo) — Aggiungi ogni materiale al magazzino della Cattedrale"),
                "Volo — Muoviti liberamente nell'aria",
                "Invulnerabilità — Proteggiti da danni e sedativi",
                "Cura completa — Ripristina salute e scudo",
                "Munizioni al massimo — Riempi caricatori e riserve"
            };

            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var btn = new Button { Text = labels[i], CustomMinimumSize = new Vector2(0f, 48f), Alignment = HorizontalAlignment.Left };
                btn.Pressed += () => ApplyCheat(idx);
                _cheatBtns[i] = btn;
                root.AddChild(btn);
            }

            _cheatAvailabilityLabel = new Label { Text = "" };
            _cheatAvailabilityLabel.AddThemeColorOverride("font_color", HubDim);
            root.AddChild(_cheatAvailabilityLabel);
        }

        private void ApplyCheat(int action)
        {
            if (IsCoopOnline)
            {
                Say("I cheat sono disabilitati nella cooperativa online.", bad: true);
                return;
            }

            switch (action)
            {
                case 0:
                    CurrentPoints += 10000;
                    AddPoints?.Invoke(10000);
                    Say("+10.000 punti");
                    break;
                case 1:
                    OnCheatMaterials?.Invoke(100);
                    Say(Edition.T("+100 materiali aggiunti al magazzino della Cattedrale."));
                    break;
                case 2:
                    _cheatFlightOn = OnCheatToggleFlight?.Invoke() ?? !_cheatFlightOn;
                    Say(_cheatFlightOn ? "Volo attivo." : "Volo disattivato.");
                    break;
                case 3:
                    _cheatInvulnOn = OnCheatToggleInvulnerable?.Invoke() ?? !_cheatInvulnOn;
                    Say(_cheatInvulnOn ? "Invulnerabilità attiva." : "Invulnerabilità disattivata.");
                    break;
                case 4:
                    OnCheatFullHeal?.Invoke();
                    Say("Salute e scudo ripristinati.");
                    break;
                case 5:
                    OnCheatMaxAmmo?.Invoke();
                    Say("Munizioni ripristinate.");
                    break;
            }
            RefreshAllTabs();
        }

        private void RefreshCheatTab()
        {
            if (_cheatAvailabilityLabel == null) return;
            foreach (Button b in _cheatBtns)
                if (b != null) b.Disabled = IsCoopOnline;

            _cheatBtns[2].Text = $"Volo — [{(_cheatFlightOn ? "ATTIVO" : "DISATTIVO")}]";
            _cheatBtns[3].Text = $"Invulnerabilità — [{(_cheatInvulnOn ? "ATTIVA" : "DISATTIVA")}]";
            _cheatAvailabilityLabel.Text = IsCoopOnline
                ? "I cheat sono disponibili solo nelle partite locali."
                : "I materiali vengono salvati nel personaggio.";
        }

        private bool SpendPointsChecked(int price)
        {
            if (TrySpendPoints != null)
            {
                bool ok = TrySpendPoints(price);
                if (ok && GetPoints != null) CurrentPoints = GetPoints();
                return ok;
            }
            if (CurrentPoints < price) return false;
            CurrentPoints -= price;
            AddPoints?.Invoke(-price);
            return true;
        }

        private static Label SectionHeader(string text)
        {
            var lbl = new Label { Text = text };
            lbl.AddThemeColorOverride("font_color", HubBrass);
            return lbl;
        }

        private static StyleBoxFlat MakeCardStyle(Color bg, Color border, int borderW = 1) => new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderW, BorderWidthRight = borderW, BorderWidthTop = borderW, BorderWidthBottom = borderW,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
        };

        private static string FormatNumber(int n) =>
            n.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');

        private sealed partial class FovFanControl : Control
        {
            private float _acrossDeg = 95f;

            public void SetFovDegrees(float deg)
            {
                _acrossDeg = Mathf.Clamp(deg, 45f, 140f);
                QueueRedraw();
            }

            public override void _Draw()
            {
                Rect2 r = new Rect2(Vector2.Zero, Size);
                DrawRect(r, HubCard);
                DrawRect(r, HubBrass, filled: false, width: 2f);
                DrawString(ThemeDB.FallbackFont, new Vector2(14f, 24f), "CAMPO VISIVO", HorizontalAlignment.Left, Size.X - 28f, 12, HubBrass);
                DrawString(ThemeDB.FallbackFont, new Vector2(0f, 64f), $"{Mathf.RoundToInt(_acrossDeg)}°", HorizontalAlignment.Center, Size.X, 30, HubInk);

                Vector2 eye = new Vector2(Size.X * 0.5f, Size.Y - 34f);
                float halfRad = Mathf.DegToRad(_acrossDeg * 0.5f);
                float rayLen = 190f;
                const int slivers = 32;
                for (int i = 0; i < slivers; i++)
                {
                    float a0 = -Mathf.Pi * 0.5f + Mathf.Lerp(-halfRad, halfRad, i / (float)slivers);
                    float a1 = -Mathf.Pi * 0.5f + Mathf.Lerp(-halfRad, halfRad, (i + 1) / (float)slivers);
                    Vector2 p0 = eye + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * rayLen;
                    Vector2 p1 = eye + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * rayLen;
                    DrawColoredPolygon(new[] { eye, p0, p1 }, new Color(0.98f, 0.80f, 0.40f, 0.14f));
                }

                Vector2 leftEdge = eye + new Vector2(Mathf.Cos(-Mathf.Pi * 0.5f - halfRad), Mathf.Sin(-Mathf.Pi * 0.5f - halfRad)) * rayLen;
                Vector2 rightEdge = eye + new Vector2(Mathf.Cos(-Mathf.Pi * 0.5f + halfRad), Mathf.Sin(-Mathf.Pi * 0.5f + halfRad)) * rayLen;
                DrawLine(eye, leftEdge, new Color(0.98f, 0.80f, 0.40f, 0.88f), 2.5f);
                DrawLine(eye, rightEdge, new Color(0.98f, 0.80f, 0.40f, 0.88f), 2.5f);
                DrawCircle(eye, 9f, HubInk);
                DrawCircle(eye, 4f, HubBoard);
            }
        }
    }
}
