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
    /// <summary>
    /// M7 Integration Entrypoint for Prying Eyes: Desert Prototype.
    /// Wires all M1-M6 subsystems behind DesertContracts (IDesertAtmosphereState,
    /// IDesertWorldServices, DesertMotionEvents, IDesertHudDataSource, IDesertCombatBridge,
    /// ISeatInputSource) while keeping GodotKit 100% engine-free.
    /// </summary>
    public partial class DesertBootstrap : Node3D
    {
        [Export] public int Seed { get; set; } = 1337;
        [Export] public int ViewRadiusChunks { get; set; } = 4;
        [Export] public int CollisionRadiusChunks { get; set; } = 2;

        // Core scene containers
        private Node3D _worldRoot;
        private Node3D _sitesRoot;
        private Node3D _scatterRoot;
        private CanvasLayer _hudLayer;

        // M1 / M2 Atmosphere & Terrain
        private SkyRig _skyRig;
        private DesertAtmosphere _atmosphere;
        private ChunkStreamer _streamer;
        private DesertLakeController _lakeController;
        private DesertSiteManager _siteManager;
        private DesertFacadeBuilder _facades;
        private DesertCathedralWorks _cathedralWorks;
        private DesertDungeonController _dungeonController;

        // M4 Island, Vehicles & Player
        private DesertIslandSystem _island;
        /// <summary>Pirati dei Kalewi: the other islands of the sky, and the captain's growth they were made for.</summary>
        private DesertSkyIslandSystem _skyIslands;
        private int _skyGrowth = -1;
        private DesertVehicleController _vehicles;
        private readonly List<Node3D> _playerList = new(4);

        // M5 Combat, Magic, Enemies, Wildlife, VFX & Audio (each player's own are in their Seat)
        private DesertEnemyDirector _enemies;
        private DesertWildlife _wildlife;
        private DesertWeatherVfx _weatherVfx;
        private AudioSynth _audioSynth;
        private DesertAudioDirector _audioDirector;

        // M6 Saves, Co-op, HUD, SelectHub & Menus
        private DesertSaveController _saveController;
        private CoopSession _coop;
        private DesertCoopController _coopController;
        private PauseMenuHud _pauseMenuHud;
        private DesertSelectHub _selectHub;
        private DesertMenuController _menuController;

        // Contracts & Input routing
        private readonly DesertMotionEvents _motionEvents = new();
        private DesertWorldServicesRouter _worldRouter;
        private KeyboardMouseSeatInputSource _rawSeatInput;
        private KeyboardPadSeatInputSource _soloInput;   // alone, whichever of the two is in hand

        // Shared materials & scatter state
        private Material _wallMat;
        private Material _floorMat;
        private Material _ceilMat;
        private Material _islandMat;
        private Material _metalMat;
        private Material _woodMat;
        private ShaderMaterial _terrainMat;
        private ShaderMaterial _propRockMat;
        private ShaderMaterial _propFloraMat;
        private ShaderMaterial _leafMat, _frostLeafMat;
        private ShaderMaterial _propGlowMat;

        private readonly HashSet<(int cx, int cz)> _spawnedScatter = new();
        private readonly List<PropItem> _propScratch = new(256);
        private readonly List<Vector3> _awakeEnemiesScratch = new(32);
        private readonly Dictionary<(BiomePropKind kind, bool alternate), List<ScatterInstance>> _scatterBuckets = new();
        private readonly List<Node3D> _windmillRotors = new();

        // Session & Vitals state
        private bool _hasDesertoFlag;
        private bool _hasMultiplayerFlag;
        private bool _hasNoIsolaFlag;
        private bool _hasAutotestFlag;
        private bool _hasDesertShotsFlag;
        private bool _hasHeadlessFlag;
        private bool _isAutomated;
        private int _splitFlag;

        private int _autotestWaitFrames = -1;
        private bool _uiSounds = true;
        private bool _gPressedPrev;
        private bool _scoreboardOpen = false;
        private bool _tabPressedPrev = false;
        private bool _mPressedPrev = false;
        private bool _f8PressedPrev = false;
        private bool _nPressedPrev = false;
        private bool _menuActive = false;
        private float _saveSyncTimer = 0f;

        public override void _EnterTree()
        {
            ProcessPriority = -100;
            ProcessPhysicsPriority = -100;
        }

        public override void _Ready()
        {
            AssetLoader.ModelDresser = DesertModelMaterials.Dress;
            ParseCommandLine();
            DesertMode.Begin(Seed);

            // 1. M6 Saves first (enforces Roster.IsTest on automated runs; never touches real player saves).
            // Initialize BEFORE AddChild so DesertSaveController._Ready() does not touch user:// when automated/sandboxed.
            _saveController = new DesertSaveController { Name = "DesertSaveController" };
            string saveBaseDir = _isAutomated
                ? Path.Combine(Path.GetTempPath(), "DesertPrototype_TestSaves")
                : null;
            try
            {
                _saveController.Initialize(customBaseDir: saveBaseDir, forceTestMode: _isAutomated ? true : (bool?)null);
            }
            catch (UnauthorizedAccessException)
            {
                string fallbackDir = Path.Combine(Path.GetTempPath(), "DesertPrototype_FallbackSaves");
                _saveController.Initialize(customBaseDir: fallbackDir, forceTestMode: _isAutomated ? true : (bool?)null);
            }
            AddChild(_saveController);

            // 2. Shared input source (single sample per physics/render tick shared across M4 & M5)
            _rawSeatInput = new KeyboardMouseSeatInputSource(0);
            _soloInput = new KeyboardPadSeatInputSource(_rawSeatInput);
            _p1.Input = new SharedSeatInputSource(_soloInput);
            _seats.Add(_p1);

            // 3. World root (hidden & paused when inside a 3-floor PlanGen dungeon)
            _worldRoot = new Node3D { Name = "DesertWorldRoot" };
            AddChild(_worldRoot);

            _sitesRoot = new Node3D { Name = "Sites" };
            _worldRoot.AddChild(_sitesRoot);

            _scatterRoot = new Node3D { Name = "Scatter" };
            _worldRoot.AddChild(_scatterRoot);

            // 4. Shared materials & desert shaders
            BuildMaterials();

            // 5. M2 Sky + DesertAtmosphere (drives sun/moon/stars/clouds/fog/grade/underwater)
            _skyRig = new SkyRig
            {
                Name = "SkyRig",
                CustomSkyShaderPath = "res://Shaders/desert_sky.gdshader"
            };
            AddChild(_skyRig);

            _atmosphere = new DesertAtmosphere
            {
                Name = "DesertAtmosphere",
                SeedOverride = Seed
            };
            _atmosphere.SetSkyRig(_skyRig);
            AddChild(_atmosphere);
            _atmosphere.RegisterMaterial(_terrainMat, AtmosphereMaterialRole.Terrain);
            _atmosphere.RegisterMaterial(_propRockMat, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_propFloraMat, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_propGlowMat, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_leafMat, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_frostLeafMat, AtmosphereMaterialRole.Prop);
            if (_islandMat is ShaderMaterial islandSh)
                _atmosphere.RegisterMaterial(islandSh, AtmosphereMaterialRole.Prop);

            // 6. M3 Terrain ChunkStreamer + LakeController + SiteManager + CathedralWorks + DungeonController
            _streamer = new ChunkStreamer
            {
                Name = "TerrainStreamer",
                ChunkSize = DesertTerrainGen.ChunkSize,
                Lod0Radius = 150f,
                Lod1Radius = 380f,
                Lod2Radius = 740f,
                Lod0Step = 2f,
                Lod1Step = 4f,
                Lod2Step = 8f,
                MaxSpawnsPerFrame = _hasDesertShotsFlag ? 6 : 3,
                FlipWinding = true,
                ChunkMaterial = _terrainMat,
                BuildChunkData = BuildDesertChunk,
                OnChunkVisible = OnChunkVisible
            };
            _worldRoot.AddChild(_streamer);

            _cathedralWorks = new DesertCathedralWorks
            {
                Name = "DesertCathedralWorks",
                Atmosphere = _atmosphere,
                ForceGroundCathedral = _hasNoIsolaFlag
            };
            _worldRoot.AddChild(_cathedralWorks);
            _cathedralWorks.EnsureEconomyInitialized();
            BindCathedralToSaves();
            _cathedralWorks.Perks = _perks;
            _cathedralWorks.SomeoneAtTheBooks = at => _seats.Exists(s => s.Rider != null && s.Rider.Position.DistanceTo(at) < BibliotecaNode.HoldRange);
            _cathedralWorks.EveryoneHasPerk = id => _seats.TrueForAll(s => s.Perks.Has(id));
            _cathedralWorks.OnAllowancesRenewed += RenewSeats;   // Rinascita and the self-revive, once a day
            _cathedralWorks.RebuildRequested = RebuildCathedralOrIslandLayout;
            _cathedralWorks.OnWorkBuilt += OnCathedralWorkBuilt;
            _cathedralWorks.OnTrophy += (branch, trophy) =>
            {
                BannerAll($"{Rami.Tutti[branch].bossTitolo} è caduto", Edition.T("Al sicuro nella cattedrale: ") + Risorse.Testo(trophy));
                AwardXp(_p1, RecordOf(_p1), Leveling.BossXp);
            };
            _cathedralWorks.CanUseSupply = CanUseSupply;
            _cathedralWorks.UseSupply = UseSupply;
            _cathedralWorks.BenchRequested = OpenBench;
            _cathedralWorks.OnBoonsChanged += OnBoonsChanged;
            _atmosphere.OnDayRollover += _ => OnDawn();

            _worldRouter = new DesertWorldServicesRouter(
                _cathedralWorks,
                () => _island,
                () => _dungeonController != null && _dungeonController.InDungeon,
                () => _coopController == null || !_coopController.UseCathedralOnSand,
                () => PointsOf(Actor),
                amount => SpendPoints(Actor, amount),
                amount => GivePoints(Actor, amount));
            _worldRouter.OnSkyIsle = at => _skyIslands?.Under(at) != null;
            _worldRouter.DungeonStep = at => _dungeonController?.StepOn(at);

            _lakeController = new DesertLakeController
            {
                Name = "DesertLakeController",
                Atmosphere = _atmosphere
            };
            _sitesRoot.AddChild(_lakeController);

            _siteManager = new DesertSiteManager
            {
                Name = "DesertSiteManager"
            };
            _sitesRoot.AddChild(_siteManager);
            // far skins and banners beyond the built shells (towers stand on the horizon)
            _facades = new DesertFacadeBuilder { Name = "DesertFacades", SiteManager = _siteManager, Atmosphere = _atmosphere };
            _sitesRoot.AddChild(_facades);

            // 7. M6 Co-op & Combat Bridge
            _p1.Bridge = new DesertCombatBridgeImpl();
            WireSeat(_p1);
            _coop = new CoopSession
            {
                Name = "CoopSession",
                ForceLoopbackOnly = _isAutomated || CoopSession.DetectAutomatedRun(),
                GetLocalPose = GetCurrentPlayerPose,
                OnRemoteShot = (_, pos, _) => _audioDirector?.PlayEvent("rifle", pos, 0.7f, 1f)
            };
            AddChild(_coop);

            _coopController = new DesertCoopController
            {
                Name = "DesertCoopController",
                Atmosphere = _atmosphere,
                WorldServices = _worldRouter,
                GetClockWeather = () => (
                    _atmosphere.Clock.hour,
                    _atmosphere.Clock.day,
                    _atmosphere.Weather.wind,
                    _atmosphere.Weather.storm),
                ApplyRemoteClockWeather = (hour, day, wind, storm) =>
                {
                    _atmosphere.Clock.day = day;
                    _atmosphere.SetHour(hour, freeze: false);
                    _atmosphere.ForceStorm(storm > 0.02f ? storm : -1f);
                },
                OnRemoteBossDownApplied = (cx, cz) =>
                {
                    Site site = DesertWorld.SiteOf(cx, cz);
                    if (site != null) _worldRouter.RecordBossDown(Rami.Tutti[DesertMode.DungeonBranch(site)].bossTitolo);
                    ShowToast($"Boss abbattuto nel settore ({cx}, {cz})!");
                }
            };
            AddChild(_coopController);
            _coopController.Initialize(_coop, _combatBridge);

            // 8. M4 PlayerRig + DesertVehicleController + (Island OR Sand Cathedral)
            _p1.Model = SurvivorModelOf(_saveController.LocalCharacter);
            BuildSeatBody(_p1);

            _vehicles = new DesertVehicleController
            {
                Name = "DesertVehicleController",
                OnBoundaryNotice = _player.OnBoundaryNotice,
                WorldServices = _worldRouter,
                Atmosphere = _atmosphere,
                MotionEvents = _motionEvents,
                Player = _player,
                FallbackMetalMaterial = _metalMat,
                OnNotice = msg => Toast(_p1, ForSeat(_p1, msg)),
                OnRiderDamaged = (dmg, srcPos) => ApplyDamageToPlayer(dmg, srcPos, "Impatto veicolo")
            };
            _worldRoot.AddChild(_vehicles);
            _p1.Rider = _vehicles.Riders[0];
            _vehicles.HangarNamesChanged = names => _cathedralWorks.SandGarage?.RefreshNames(names);

            // Build either Flying Island + docked Cathedral OR Ground Sand Cathedral + Sand Garage
            RebuildCathedralOrIslandLayout();

            // 9. M3 Dungeon Controller
            _dungeonController = new DesertDungeonController
            {
                Name = "DesertDungeonController",
                WorldServices = _worldRouter,
                DesertWorldRoot = _worldRoot,
                PlayerNode = _player,
                Perks = _perks
            };
            AddChild(_dungeonController);
            _dungeonController.OnDungeonEntered += run =>
            {
                _worldRoot.ProcessMode = ProcessModeEnum.Disabled;
                _atmosphere.Underground = true;
                if (_hudController != null) _hudController.IsInsideDungeon = true;
                ShowToast(Edition.F($"Catacombe — Piano {run.CurrentFloor}/3"));
                _gameHud?.ShowBanner(Edition.T("CATACOMBE DEL DESERTO"), $"Ramo {run.Branch + 1} · Piano {run.CurrentFloor}");
            };
            _dungeonController.OnWaveCleared += OnDungeonWaveCleared;
            _dungeonController.OnFloorBuilt += (_, _) =>
            {
                _perks.NewFloor();
                if (Stands("fonte")) _combat.AddEquipment(Math.Max(0, 3 - _combat.Grenades), 0, 0);   // never fewer than three holy waters below
                _player.Teleport(_dungeonController.SpawnPosition);
            };
            _dungeonController.OnDungeonExited += (_, won, bonus) =>
            {
                _worldRoot.ProcessMode = ProcessModeEnum.Inherit;
                _atmosphere.Underground = false;
                _perks.NewFloor();
                if (_hudController != null)
                {
                    _hudController.IsInsideDungeon = false;
                    _hudController.DungeonsWonCount = DesertMode.DungeonsWon.Count;
                }
                if (!won && !_coopController.UseCathedralOnSand && _island != null)
                {
                    _player.Teleport(_island.WorldOf(new Vector3(DesertIsland.SpawnX, 1.2f, DesertIsland.SpawnZ)));
                }
                else
                {
                    _player.Teleport(_player.GlobalPosition + Vector3.Up * 0.4f);
                }
                ShowToast(won ? $"Dungeon conquistato! +{bonus} punti" : Edition.T("Espulso dalle catacombe."));
            };

            // 10. M5 Combat, Magic, Enemies, Wildlife, VFX & Audio
            BuildSeatArms(_p1);

            _enemies = new DesertEnemyDirector
            {
                Name = "DesertEnemyDirector",
                Atmosphere = _atmosphere,
                World = _worldRouter,
                CombatBridge = _combatBridge,
                OnAwardPoints = (who, pts) => GivePoints(SeatAt(who), pts),
                // the altar's candle and the tempers (Decima and Provvidenza count below, as in Unity)
                KillPointsMul = () => _dungeonController.InDungeon ? _cathedralWorks.BoonKillPoints : 1f,
                DropChanceMul = () => _dungeonController.InDungeon ? _cathedralWorks.BoonDrops : 1f,
                LootMul = () => _cathedralWorks.BoonLoot,
                OnKillCredited = (who, src, headshot, boss) =>
                {
                    Seat s = SeatAt(who);
                    CreditKill(s, src, headshot);
                    s.Medals.OnKill(src, headshot, s.Health / MathF.Max(1f, s.MaxHealth),
                        Time.GetTicksMsec() / 1000.0, Engine.GetProcessFrames());
                    if (!boss) return;
                    foreach (Seat each in _seats)
                        if (each.HudController != null) each.HudController.BossesDownCount++;
                },
                OnGrantEssence = (who, ess) =>
                {
                    var magic = SeatAt(who).Magic.State;
                    magic.Essence = MathF.Min(magic.EssenceMax, magic.Essence + ess);
                },
                OnMaxAmmoGranted = () =>
                {
                    foreach (Seat s in _seats) s.Combat.MaxAmmo();
                    ToastAll(Edition.T("Reliquiario: munizioni al massimo."));
                },
                OnHealPlayer = (who, amt) =>
                {
                    Seat s = SeatAt(who);
                    if (!s.Dead && !s.Downed) s.Health = MathF.Min(s.MaxHealth, s.Health + amt);
                },
                OnPlaySound = (id, pos, vol, pitch) => _audioDirector?.PlayEvent(id, pos, vol, pitch),
                OnGunshot = (id, pos, vol, pitch, reach, delay) => _audioDirector?.PlayDistant(id, pos, vol, pitch, reach, delay),
                CathedralOnSand = () => _island == null || !IsInstanceValid(_island) || _coopController.UseCathedralOnSand,
                OnToast = (who, msg) =>
                {
                    if (who < 0) ToastAll(msg);
                    else Toast(SeatAt(who), msg);
                }
            };
            AddChild(_enemies);
            _enemies.Party.Add(TargetFor(_p1));
            _vehicles.EnemiesRoot = _enemies;   // the enemies are the director's children: what a bike runs over
            _vehicles.OnRunOverBlow = _enemies.MarkRunOver;
            _dungeonController.Enemies = _enemies;
            _dungeonController.Announce = ShowToast;
            _siteManager.OnRelicSpawn = (unit, what, pos, amount, mem) =>
            {
                var def = Risorse.Of(what);
                var glow = def != null ? new Color(def.r, def.g, def.b) : new Color(0.95f, 0.72f, 0.28f);
                _enemies.Keep(unit, _enemies.SpawnPickup(pos, def?.nome ?? what, PickupVisualKind.Relic, glow, 0f, who =>
                {
                    int qty = Math.Max(1, amount);
                    _worldRouter.DepositResource(what, qty);
                    DesertMode.Taken.Add(mem);
                    Toast(SeatAt(who), Edition.F($"Cimelio: {Risorse.Testo(Bundle.One(what, qty))}, al sicuro nella cattedrale."));
                }));
            };
            _siteManager.OnSupply = _enemies.Furnish;
            _siteManager.OnGuards = _enemies.Garrison;
            _siteManager.OnEmptied = _enemies.Withdraw;
            _enemies.OnCleared = () =>
            {
                _siteManager.Reinhabit();
                _skyIslands?.Unman();
            };
            RebuildSkyIslands();
            _enemies.OnPlaceLord = (seat, title) =>
                SeatAt(seat).Hud?.ShowBanner(title.ToUpperInvariant(), "Il signore di questo luogo ti ha sentito arrivare.");

            _wildlife = new DesertWildlife
            {
                Name = "DesertWildlife",
                Atmosphere = _atmosphere
            };
            _worldRoot.AddChild(_wildlife);

            _weatherVfx = new DesertWeatherVfx
            {
                Name = "DesertWeatherVfx",
                Atmosphere = _atmosphere,
                World = _worldRouter,
                GetFocusPosition = GetCurrentFocusPosition,
                GetFocusForward = () => -_player.GlobalTransform.Basis.Z
            };
            _worldRoot.AddChild(_weatherVfx);
            _weatherVfx.BindMotionEvents(_motionEvents);

            _audioSynth = new AudioSynth { Name = "AudioSynth" };
            AddChild(_audioSynth);
            _audioDirector = new DesertAudioDirector
            {
                Name = "DesertAudioDirector",
                Synth = _audioSynth,
                Atmosphere = _atmosphere,
                Wildlife = _wildlife,
                WeatherVfx = _weatherVfx,
                Enemies = _enemies,
                GetListenerPosition = GetCurrentFocusPosition
            };
            AddChild(_audioDirector);
            _audioDirector.BindMotionEvents(_motionEvents);

            // 11. M6 HUD, SelectHub & Pause/Main Menu
            BuildHudAndMenus();

            // Place player cleanly on Sagrato (sand or flying island)
            SpawnPlayerAtCathedralSteps();

            // Force initial chunk, lake & atmosphere refresh around spawn
            Vector3 spawnPos = _player.GlobalPosition;
            _streamer.UpdateAround(spawnPos, force: true);
            _lakeController.Viewer = _player;
            _siteManager.Viewer = _player;
            _facades.Viewer = _player;
            _cathedralWorks.Viewer = _player;
            _atmosphere.UpdateAround(spawnPos, 0f);

            _combat.OnKnifeBlow = _enemies.MarkKnifeKill;
            _combat.WorksDamage = WorksDamage;
            ApplyCathedralBonuses();
            StartSession();
            if (_splitFlag > 1) StartSplitScreen(_splitFlag, p1Pad: false);

            if (_hasAutotestFlag)
            {
                _autotestWaitFrames = 3;
                return;
            }

            if (_hasDesertShotsFlag)
            {
                StartAuditShots();
            }
        }

        private void ParseCommandLine()
        {
            var args = new List<string>();
            args.AddRange(OS.GetCmdlineArgs());
            args.AddRange(System.Environment.GetCommandLineArgs());

            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (a == "-seed" && i + 1 < args.Count && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int s))
                    Seed = s;
                else if (a.StartsWith("-seed=", StringComparison.Ordinal) && int.TryParse(a.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s2))
                    Seed = s2;
                else if (a == "-deserto")
                    _hasDesertoFlag = true;
                else if (a == "-noisola")
                    _hasNoIsolaFlag = true;
                else if (a == "-multiplayer")
                    _hasMultiplayerFlag = true;   // network co-op is unfinished: only on request
                else if (a == "-splitscreen" && i + 1 < args.Count && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int players))
                    _splitFlag = Math.Clamp(players, 1, 4);   // straight into split screen, player 1 on the keyboard
                else if (a == "-autotest")
                    _hasAutotestFlag = true;
                else if (a == "--desertshots")
                    _hasDesertShotsFlag = true;
                else if (a == "--headless")
                    _hasHeadlessFlag = true;
            }

            if (DisplayServer.GetName() == "headless")
                _hasHeadlessFlag = true;

            _isAutomated = _hasAutotestFlag || _hasDesertShotsFlag || _hasHeadlessFlag;
        }

        private void BuildMaterials()
        {
            _terrainMat = ProceduralMaterials.CreateDesertSand();
            if (ResourceLoader.Exists("res://assets/Deserto/BiomeGround.png"))
                _terrainMat.SetShaderParameter("biome_ground", AssetLoader.Load<Texture2D>("res://assets/Deserto/BiomeGround.png"));
            if (ResourceLoader.Exists("res://assets/Deserto/SandGrain.png"))
                _terrainMat.SetShaderParameter("sand_grain", AssetLoader.Load<Texture2D>("res://assets/Deserto/SandGrain.png"));

            _wallMat = ProceduralMaterials.CreateTriplanarPbr(
                "res://assets/Textures/Hotel/pietra_muro_base.png",
                "res://assets/Textures/Hotel/pietra_muro_normal.png",
                uvScale: 0.32f, roughness: 0.86f, multiplyVertexColor: false);
            _floorMat = ProceduralMaterials.CreateTriplanarPbr(
                "res://assets/Textures/Hotel/marmo_pavimento_base.png",
                "res://assets/Textures/Hotel/marmo_pavimento_normal.png",
                uvScale: 0.35f, roughness: 0.55f, multiplyVertexColor: false);
            _ceilMat = ProceduralMaterials.CreateTriplanarPbr(
                "res://assets/Textures/Hotel/mattoni_volta_base.png",
                "res://assets/Textures/Hotel/mattoni_volta_normal.png",
                uvScale: 0.35f, roughness: 0.90f, multiplyVertexColor: false);
            _islandMat = ProceduralMaterials.CreateIslandRock();
            _metalMat = ProceduralMaterials.CreateTriplanarPbr(
                "res://assets/Textures/Hotel/acciaio_base.png",
                "res://assets/Textures/Hotel/acciaio_normal.png",
                uvScale: 1.5f, roughness: 0.42f, multiplyVertexColor: false);
            _woodMat = ProceduralMaterials.CreateTriplanarPbr(
                "res://assets/Textures/Hotel/noce_base.png",
                "res://assets/Textures/Hotel/noce_normal.png",
                uvScale: 0.8f, roughness: 0.72f, multiplyVertexColor: false);

            _propRockMat = ProceduralMaterials.CreateProp(smooth: 0f, fixedBrightness: true, detailScale: 0.45f, windSway: false);
            _propFloraMat = ProceduralMaterials.CreateProp(smooth: 0.14f, fixedBrightness: false, detailScale: 1.0f, windSway: true);
            _propGlowMat = ProceduralMaterials.CreateProp(smooth: 0.10f, fixedBrightness: true, detailScale: 0.6f, nightGlow: 1.0f, windSway: false);
            CreateLeafMaterials();
        }

        private void CreateLeafMaterials()
        {
            Shader shader = AssetLoader.LoadShaderOrNull("res://Shaders/desert_foliage.gdshader");
            Texture2D leaves = AssetLoader.LoadTextureOrNull("res://assets/Deserto/BiomeCanopy.png");
            if (shader == null || leaves == null) return;      // the trees are then drawn like the bushes
            _leafMat = new ShaderMaterial { Shader = shader };
            _leafMat.SetShaderParameter("_LeafMap", leaves);
            _frostLeafMat = new ShaderMaterial { Shader = shader };
            _frostLeafMat.SetShaderParameter("_LeafMap", leaves);
            _frostLeafMat.SetShaderParameter("_Frost", 0.97f);
        }

        // the trunk and limbs in the matter of bark, the cards of leaves in their own
        private ArrayMesh TreeMesh(BiomePropKind kind, bool alternate)
        {
            ArrayMesh mesh = BiomePropMeshes.Tree(kind, alternate);
            mesh.SurfaceSetMaterial(0, _propRockMat);
            mesh.SurfaceSetMaterial(1, (kind == BiomePropKind.FrostFir ? _frostLeafMat : _leafMat) ?? _propFloraMat);
            return mesh;
        }

        /// <summary>The cathedral (bank, works, market) belongs to the local character and lives in their file.</summary>
        private void BindCathedralToSaves()
        {
            string owner = _saveController.LocalCharacter?.id;
            _cathedralWorks.Restore(_saveController.LocalCathedral);
            _cathedralWorks.OnStateChanged += () =>
            {
                // straight into the record: switching or creating a character reads it again from there
                _saveController.WriteCathedralIntoRecord(_saveController.LocalCharacter, _saveController.LocalCathedral);
                _saveController.MarkDirty();
            };
            _saveController.RosterChanged += () =>
            {
                _cathedralWorks.Restore(_saveController.LocalCathedral);
                if (owner == _saveController.LocalCharacter?.id)
                {
                    ApplyCathedralBonuses();
                    // Pirati dei Kalewi: the same captain has chosen another island
                    if (Edition.Pirate && Facades.FacadeKit.SailKind != PirateIslands.Of(_saveController.LocalCharacter))
                        RebuildCathedralOrIslandLayout();
                    return;
                }
                owner = _saveController.LocalCharacter?.id;
                EndSplitScreen();   // the others were cast around the character that has just gone
                // another character: their body, their magic, their cathedral and garage, a run of their own
                _player.SetBody(SurvivorModelOf(_saveController.LocalCharacter));
                _magic.State.ResetRun();
                _saveController.RestoreMagicState(_saveController.LocalCharacter, _magic.State);
                RebuildCathedralOrIslandLayout();
                NewRun();
            };
        }

        private static string SurvivorModelOf(CharacterRecord rec) =>
            DesertCatalog.Survivors[Math.Max(0, CharacterLooks.IndexOf(rec?.look))].ModelPath;

        /// <summary>A fresh run, as Unity's scene reload gives: on foot above ground, the starting loadout and points,
        /// no enemies, the loot back in its places, the first morning.</summary>
        private void NewRun()
        {
            EjectAll();
            if (_dungeonController.InDungeon) _dungeonController.ExitDungeon(won: false);
            _vehicles.RecallStrayedVehicles();
            _enemies.ClearAll();
            foreach (Seat s in _seats) s.Combat.ResetRun();
            DesertMode.DungeonsWon.Clear();
            DesertMode.Taken.Clear();
            DesertMode.BossesDown.Clear();
            if (_hudController != null) _hudController.DungeonsWonCount = 0;
            _siteManager.Clear();
            _skyIslands?.Reset();
            _atmosphere.RestartClock();

            foreach (Seat s in _seats) s.Perks.ResetRun();
            _cathedralWorks.Library?.RenewNow();
            _cathedralWorks.CathedralMarket.Restock();
            ApplyCathedralBonuses();
            StartSession();
            foreach (Seat s in _seats)
            {
                s.Dead = s.Downed = s.SelfReviveUsed = false;
                s.Player.SetDowned(false);
                s.Health = s.MaxHealth;
                s.Shield = s.MaxShield;
                s.DamageTrail = s.Health;
                s.Stamina = 100f;
                s.Torch.Reset();
                s.Kills = s.Headshots = 0;
                if (s.Index == 0) continue;
                s.Player.Teleport(SpawnPoint(s.Index));
                s.Player.SetActive(true);
            }
            SpawnPlayerAtCathedralSteps();
        }

        private void RebuildCathedralOrIslandLayout()
        {
            bool useSand = _coopController != null && _coopController.UseCathedralOnSand;
            _streamer.Pins.Clear();
            // the sails of the local captain's island, on the building too (PirateIslands; always the first one otherwise)
            if (Edition.Pirate) Facades.FacadeKit.SailKind = PirateIslands.Of(_saveController?.LocalCharacter);

            if (useSand)
            {
                if (_island != null && IsInstanceValid(_island))
                {
                    _island.QueueFree();
                    _island = null;
                }
                if (_cathedralWorks.GetParent() != _worldRoot)
                    _cathedralWorks.Reparent(_worldRoot);
                _cathedralWorks.Position = Vector3.Zero;
                _cathedralWorks.CoopRows = Math.Max(_seats.Count, _coopController != null && _coopController.IsNetworkCoopActive ? 2 : 1);
                _cathedralWorks.RebuildCathedral(onSandGround: true);

                _streamer.Pins["Cath_0_-1"] = new Vector3(0f, 0f, -DesertTerrainGen.ChunkSize * 0.5f);
                _streamer.Pins["Cath_0_0"] = new Vector3(0f, 0f, DesertTerrainGen.ChunkSize * 0.5f);
                _streamer.Pins["Cath_0_1"] = new Vector3(0f, 0f, DesertTerrainGen.ChunkSize * 1.5f);
                _vehicles.Island = null;
                _vehicles.SpawnGarageVehicles(_saveController.GetOwnedVehicleIds(0), onFlyingIsland: false);
                _motionEvents.IslandCarrierNode = null;
                foreach (Seat s in _seats) s.Player.RopeHost = null;
            }
            else
            {
                if (_island == null || !IsInstanceValid(_island))
                {
                    _island = new DesertIslandSystem
                    {
                        Name = "FlyingIslandSystem",
                        WorldServices = _worldRouter,
                        ResourceBank = _cathedralWorks.Bank,
                        MotionEvents = _motionEvents,
                        GetPlayers = () => _playerList,
                        GetBikes = () => _vehicles.AllBikes,
                        GetPlane = () => _vehicles.Plane,
                        GetAudio = () => _audioDirector,
                        OnNotice = msg => ShowToast(msg),
                        OnRecallVehicles = () =>
                        {
                            _vehicles.RecallStrayedVehicles();
                            return "Richiamo mezzi attivato.";
                        }
                    };
                    _worldRoot.AddChild(_island);
                    _island.Build(Seed, _islandMat, _wallMat, _floorMat, _ceilMat, _woodMat);
                }
                _island.SetHangarRows(_seats.Count);   // a row of bikes for each player
                if (Edition.Pirate) DesertPirateIsland.Rig(_island, Seed, Facades.FacadeKit.SailKind);   // masts and what grows

                if (_cathedralWorks.GetParent() != _island)
                    _cathedralWorks.Reparent(_island);
                _cathedralWorks.Position = new Vector3(0f, DesertIsland.FloorY, 0f);
                using (_island.WithHubAtOrigin(_cathedralWorks))
                {
                    _cathedralWorks.RebuildCathedral(onSandGround: false);
                }

                _vehicles.Island = _island;
                _vehicles.SpawnGarageVehicles(_saveController.GetOwnedVehicleIds(0), onFlyingIsland: true);
                _motionEvents.IslandCarrierNode = _island;
                foreach (Seat s in _seats) s.Player.RopeHost = _island;
            }

            if (_hudController != null)
                _hudController.CathedralOnSand = useSand;
            RebuildSkyIslands();
        }

        // what casts the far shadows (desert_sand.gdshader): the player's island, then the others of the sky
        private readonly Godot.Collections.Array<Vector4> _casters = new() { default, default, default, default, default, default };
        private readonly Godot.Collections.Array<Vector2> _casterHalves = new() { default, default, default, default, default, default };

        /// <summary>The shadows of the flying islands on the sand beyond the reach of the shadow map: without them an island
        /// seen from afar hangs over the desert like a picture stuck on the sky.</summary>
        private void CastFarShadows()
        {
            if (_terrainMat == null || _skyRig?.SunLight == null) return;
            int n = 0;
            if (_island != null && IsInstanceValid(_island))
            {
                Vector3 at = _island.GlobalPosition;
                _casters[n] = new Vector4(at.X + DesertIsland.PlateauCentreX, at.Y + DesertIsland.FloorY + DesertIsland.DeckY,
                    at.Z + DesertIsland.PlateauCentreZ, DesertIsland.CornerRadius);
                _casterHalves[n++] = new Vector2(DesertIsland.PlateauX1 - DesertIsland.PlateauX0, DesertIsland.PlateauZ1 - DesertIsland.PlateauZ0) * 0.5f;
            }
            if (_skyIslands != null && IsInstanceValid(_skyIslands))
                foreach (var isle in _skyIslands.Isles)
                {
                    if (n >= _casters.Count) break;
                    var plan = isle.Plan;
                    _casters[n] = new Vector4(plan.x, plan.floor, plan.z, DesertIsland.CornerRadius * plan.scale);
                    _casterHalves[n++] = new Vector2(plan.HalfX, plan.HalfZ);
                }
            _terrainMat.SetShaderParameter("_DSCasters", _casters);
            _terrainMat.SetShaderParameter("_DSCasterHalves", _casterHalves);
            _terrainMat.SetShaderParameter("_DSCasterCount", n);
            _terrainMat.SetShaderParameter("_DSCasterFrom", _skyRig.SunLight.DirectionalShadowMaxDistance);
        }

        /// <summary>Pirati dei Kalewi: the other islands of the sky, for this world and the island the captain chose. They
        /// come once the enemies are there to man them.</summary>
        private void RebuildSkyIslands()
        {
            if (!Edition.Pirate || _enemies == null) return;
            int growth = Facades.FacadeKit.SailKind;
            if (_skyIslands == null || !IsInstanceValid(_skyIslands) || _skyGrowth != growth)
            {
                if (_skyIslands != null && IsInstanceValid(_skyIslands))
                {
                    _skyIslands.Reset();
                    _skyIslands.QueueFree();
                }
                _skyGrowth = growth;
                _skyIslands = new DesertSkyIslandSystem
                {
                    Name = "SkyIslands",
                    Enemies = _enemies,
                    WorldServices = _worldRouter,
                    OnBanner = (seat, title, line) => SeatAt(seat).Hud?.ShowBanner(title, line)
                };
                _worldRoot.AddChild(_skyIslands);
                _skyIslands.Build(Seed, growth, _islandMat);
            }
            foreach (Seat s in _seats) s.Player.OtherRopes = _skyIslands.Lines;
        }

        private void SpawnPlayerAtCathedralSteps()
        {
            _player.Teleport(SpawnPoint(0));
            _player.SetActive(true);
            if (_player.Camera != null) _player.Camera.Current = true;
        }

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
            // screen-space: the film grade cannot write an MSAA buffer
            picture.ScreenSpaceAA = s.AntiAlias >= 2 ? Viewport.ScreenSpaceAAEnum.Smaa : s.AntiAlias == 1 ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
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
            pad.LookSpeedRadPerSec = 2.9f * sensitivity;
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

        private bool IsGameplayPausedOrInHub() => IsSeatBusy(_p1);

        public override void _Input(InputEvent @event)
        {
            _soloInput?.Note(@event);
            // an open bench takes its keys before anything else: the keyboard is the first player's, a pad its own player's
            if (_p1?.Bench != null && (@event is InputEventKey || (!IsSplitScreen && @event is InputEventJoypadButton)) && _p1.Bench.Handle(@event))
                GetViewport().SetInputAsHandled();
            else if (IsSplitScreen && RouteSeatPad(@event)) GetViewport().SetInputAsHandled();
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            _rawSeatInput?.HandleInput(@event);

            if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                if (!IsGameplayPausedOrInHub() && !_isAutomated && Input.MouseMode != Input.MouseModeEnum.Captured)
                    Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_sharedSeatInput == null) return;
            float dt = (float)delta;
            foreach (Seat s in _seats)
            {
                s.Input.Muted = IsSeatBusy(s) || s.Dead;
                s.Input.BeginPhysicsStep(dt);
            }

            // The island carries the bodies standing on it, so it moves on the physics step.
            if (_island != null && GodotObject.IsInstanceValid(_island) && _dungeonController?.InDungeon != true)
                _island.Tick(dt, _atmosphere.Night);
            if (_skyIslands != null && _dungeonController?.InDungeon != true)
                _skyIslands.Tick(dt, _atmosphere.Night);
            CastFarShadows();

            if (_vehicles != null && _vehicles.IsRidingBike && _vehicles.ActiveBike != null &&
                _vehicles.ActiveBike.TrackTrail != null && _atmosphere != null)
            {
                _hudController.ActiveVehicleName = _vehicles.ActiveVehicleName;
            }

            if (_autotestWaitFrames > 0)
            {
                _autotestWaitFrames--;
                if (_autotestWaitFrames == 0)
                {
                    _autotestWaitFrames = -1;
                    RunSelfCheckAndQuit();
                }
            }
        }

        public override void _Process(double delta)
        {
            if (_sharedSeatInput == null) return;
            float dt = (float)delta;
            foreach (Seat s in _seats)
            {
                s.Input.Muted = IsSeatBusy(s) || s.Dead;
                s.Input.BeginRenderStep(dt);
            }

            if (!_isAutomated && !(_menuController != null && _menuController.IsPaused))
                HandleHotkeys();
            ShareWorldWithOthers();

            Vector3 focusPos = GetCurrentFocusPosition();

            // Update streaming, atmosphere, island, lakes, wildlife & audio
            if (!_dungeonController.InDungeon)
            {
                _streamer.UpdateAround(focusPos);

                if (_island != null && GodotObject.IsInstanceValid(_island))
                {
                    _audioDirector?.SetIslandPosition(_island.HeartWorld, _island.MarchBlend);
                    if (_audioDirector != null) _audioDirector.CathedralOrigin = _island.WorldOf(Vector3.Zero);
                }
                else
                {
                    _audioDirector?.SetIslandPosition(Vector3.Zero, 0f);
                    if (_audioDirector != null) _audioDirector.CathedralOrigin = Vector3.Zero;
                }

                _wildlife?.UpdateAround(focusPos, _atmosphere.Daylight, dt);

                // Animate any windmill rotors placed by scatter
                for (int i = _windmillRotors.Count - 1; i >= 0; i--)
                {
                    Node3D rotor = _windmillRotors[i];
                    if (!GodotObject.IsInstanceValid(rotor))
                    {
                        _windmillRotors.RemoveAt(i);
                        continue;
                    }
                    // the sails turn in their own plane (Node3D turns Z first, then yaw)
                    float turned = rotor.Rotation.Z + Mathf.DegToRad(14f + 80f * _atmosphere.WindIntensity) * dt;
                    rotor.Rotation = new Vector3(0f, rotor.Rotation.Y, Mathf.PosMod(turned, Mathf.Tau));
                }
            }
            else
            {
                _audioDirector?.SetIslandPosition(Vector3.Zero, 0f);
            }

            _atmosphere.UpdateAround(focusPos, dt);

            // Audio sync for vehicle / rope
            if (_audioDirector != null)
            {
                _audioDirector.SetRopeWinchActive(_player.IsClimbing);
                _audioDirector.SetVehicle(DesertCatalog.FindBike(_vehicles.ActiveVehicleId), _vehicles.ActiveRevs, _vehicles.ActiveThrottle);
                for (int i = 1; i < _seats.Count; i++)
                    if (_seats[i].Rider is { IsInAnyVehicle: true } ride)
                        _audioDirector.SetOtherEngine(ride.Vehicle, DesertCatalog.FindBike(ride.VehicleId), ride.Revs, ride.Throttle);
            }

            // each player's vitals, pings, maps, prompts and Use
            if (!IsSplitScreen && _p1.OnPad != _soloInput.OnPad) SetOnPad(_p1, _soloInput.OnPad);
            foreach (Seat s in _seats) TickSeat(s, dt);
            UpdateCompanions();

            // Periodic save flush for kills/points/XP
            _saveSyncTimer += dt;
            if (_saveSyncTimer >= 2.0f)
            {
                _saveSyncTimer = 0f;
                SyncCharacterProgress();
            }
        }

        private void HandleHotkeys()
        {
            bool gDown = Input.IsKeyPressed(Key.G);
            if (gDown && !_gPressedPrev && !IsGameplayPausedOrInHub() && !_p1.Dead && !_p1.Downed) TryTowerEye();
            _gPressedPrev = gDown;

            bool tabDown = Input.IsKeyPressed(Key.Tab);
            if (tabDown && !_tabPressedPrev && _selectHub != null) ToggleRegister(_p1);
            _tabPressedPrev = tabDown;

            bool mDown = Input.IsKeyPressed(Key.M);
            if (mDown && !_mPressedPrev && _bigMap != null)
            {
                if (_selectHub != null && _selectHub.IsOpen) _selectHub.SetOpen(false);
                _bigMap.Toggle();
                ApplyPausedUiState(_menuController != null && _menuController.IsPaused);
            }
            _mPressedPrev = mDown;

            bool f8Down = Input.IsKeyPressed(Key.F8);
            if (f8Down && !_f8PressedPrev)
            {
                _scoreboardOpen = !_scoreboardOpen;
                _hudController?.SetScoreboardOpen(_scoreboardOpen);
            }
            _f8PressedPrev = f8Down;

            // N hides and shows the corner map, as in Unity
            bool nDown = Input.IsKeyPressed(Key.N);
            if (nDown && !_nPressedPrev && _p1.Minimap != null)
                _p1.Minimap.Modulate = _p1.Minimap.Modulate.A > 0.5f ? Colors.Transparent : Colors.White;
            _nPressedPrev = nDown;
        }

        // ------------------------------------------------------------------ the cathedral's works and market

        private bool Stands(string work) => _cathedralWorks.CathedralWorks.Stands(work);

        private int LocalLevel => LevelOf(_p1);
        private int LevelOf(Seat s) => Leveling.LevelFor(RecordOf(s)?.xp ?? 0);

        /// <summary>A new run: the starting points (Unity's Fabbrica.PuntiIniziali) and the chapels' books.</summary>
        private void StartSession()
        {
            _cathedralWorks.ResetSession(StartPoints(_p1));
            foreach (Seat s in _seats)
            {
                s.Medals.Reset();
                s.HudController?.ResetStats();
                if (s.Index > 0) s.Points = StartPoints(s);
                if (Stands("cappella_pietra")) s.Perks.Add(PerkId.PelleDiPietra);
                if (Stands("cappella_mani")) s.Perks.Add(PerkId.ManiSvelte);
                if (s.Perks.Has(PerkId.PelleDiPietra)) s.Health = s.MaxHealth;
            }
        }

        private int StartPoints(Seat s) => 500 + (Stands("volte") ? 250 : 0) + Leveling.StartPointsBonus(LevelOf(s));

        /// <summary>What the standing works give while they stand (Unity's Fabbrica multipliers).</summary>
        private void ApplyCathedralBonuses()
        {
            PlayerPerks.BonusHp = (Stands("vetrata_primario") ? 25f : 0f) + _cathedralWorks.BoonHealth + Leveling.HpBonus(LocalLevel);
            BookStandNode.PriceMul = Stands("vetrata_conte") ? 0.6f : 1f;
            if (_dungeonController != null) _dungeonController.DoorPriceMul = (Stands("vetrata_direttore") ? 0.75f : 1f) * _cathedralWorks.BoonDoorPrice;
            foreach (Seat s in _seats) OnPerksChanged(s, s.Health >= s.MaxHealth);
        }

        /// <summary>A candle lit or out, a temper struck: what they give applies at once, and added health arrives full.</summary>
        private void OnBoonsChanged()
        {
            float before = PlayerPerks.BonusHp;
            ApplyCathedralBonuses();
            float more = PlayerPerks.BonusHp - before;
            if (more <= 0f) return;
            foreach (Seat s in _seats)
                if (!s.Dead && !s.Downed) s.Health = MathF.Min(s.MaxHealth, s.Health + more * s.Perks.MaxHpMult);
        }

        /// <summary>Unity's dawn on the sand: a new market round, three new candles, the font's holy water and the bought supplies.</summary>
        private void OnDawn()
        {
            foreach (Seat s in _seats) s.Bench?.Leave();
            _cathedralWorks.Dawn();
            _enemies.Dawn();
            foreach (Seat s in _seats)
            {
                _actor = s;
                try
                {
                    if (Stands("fonte")) s.Combat.AddEquipment(Math.Max(0, 3 - s.Combat.Grenades), 0, 0);
                    _cathedralWorks.TakeSupplies();
                    Toast(s, Edition.T("L'alba: il mercato fa un giro nuovo e sull'altare ci sono tre ceri nuovi."));
                }
                finally
                {
                    _actor = null;
                }
            }
        }

        /// <summary>A master's bench, in the part of the screen of whoever asked for it.</summary>
        private void OpenBench(BancoDef banco)
        {
            Seat s = Actor;
            s.Bench?.Leave();
            var panel = new DesertWorkshopPanel { Name = "Bottega", Keyboard = s.Index == 0 };
            panel.RunAs = what =>
            {
                Seat before = _actor;
                _actor = s;
                try { what(); }
                finally { _actor = before; }
            };
            Node home;
            if (IsSplitScreen) home = _split.Overlay(s.Index);
            else AddChild(home = new CanvasLayer { Name = "Bottega", Layer = 20 });
            home.AddChild(panel);
            panel.Closed = () =>
            {
                if (s.Bench != panel) return;
                s.Bench = null;
                if (!IsSplitScreen) home.QueueFree();
                ApplyPausedUiState(_menuController != null && _menuController.IsPaused);
            };
            s.Bench = panel;
            panel.Open(banco, () => _cathedralWorks.BenchRows(banco),
                () => $"Magazzino: {Risorse.Testo(_cathedralWorks.Bank.Snapshot(), "vuoto")}");
            if (s.Index == 0 && !_isAutomated) Input.MouseMode = Input.MouseModeEnum.Visible;
        }

        private void OnCathedralWorkBuilt(string id)
        {
            var work = Opere.Of(id);
            BannerAll(work?.nome ?? id, work?.effetto ?? "");
            ApplyCathedralBonuses();
            foreach (Seat s in _seats)
            {
                if (id == "cappella_pietra") s.Perks.Add(PerkId.PelleDiPietra);
                if (id == "cappella_mani") s.Perks.Add(PerkId.ManiSvelte);
            }
        }

        private bool CanUseSupply(string supply) => supply switch
        {
            Rifornimenti.Acquasanta => Actor.Combat.Grenades < DesertCombatController.MaxGrenades,
            Rifornimenti.Carillon => Actor.Combat.Lures < DesertCombatController.MaxLures,
            Rifornimenti.Mina => Actor.Combat.Mines < DesertCombatController.MaxMines,
            Rifornimenti.Cero => !Actor.Perks.Full && !Actor.Perks.Has(PerkId.Rinascita),
            _ => true
        };

        private void UseSupply(string supply)
        {
            if (supply == Rifornimenti.Acquasanta) Actor.Combat.AddEquipment(1, 0, 0);
            else if (supply == Rifornimenti.Carillon) Actor.Combat.AddEquipment(0, 1, 0);
            else if (supply == Rifornimenti.Mina) Actor.Combat.AddEquipment(0, 0, 1);
            else if (supply == Rifornimenti.Lettera) _worldRouter.AddPoints(500);
            else if (supply == Rifornimenti.Cero) Actor.Perks.Add(PerkId.Rinascita);
        }

        /// <summary>Unity's survival floors: the shield comes back after each wave, and the organ doubles it and heals.</summary>
        private void OnDungeonWaveCleared()
        {
            bool organ = Stands("organo");
            _playerShield = organ ? 100f : _playerMaxShield;
            if (organ) _playerHealth = _playerMaxHealth;
            _combat.AddAmmoFraction(0.25f);
        }

        private void OnPerksChanged(Seat s, bool healToFull)
        {
            // the works' bonus is everyone's, the level's is each character's own
            s.MaxHealth = s.Index == 0 ? s.Perks.MaxHp
                : (100f + (Stands("vetrata_primario") ? 25f : 0f) + _cathedralWorks.BoonHealth + Leveling.HpBonus(LevelOf(s))) * s.Perks.MaxHpMult;
            if (!s.Dead && !s.Downed) s.Health = healToFull ? s.MaxHealth : MathF.Min(s.Health, s.MaxHealth);
            var owned = new List<PerkId>(s.Perks.Count);
            for (int i = 0; i < s.Perks.Count; i++) owned.Add(s.Perks.At(i));
            s.HudController?.SetPerks(owned);
        }

        private string BuildNearestPrompt(out Action action) => BuildNearestPrompt(_p1, out action);

        private string BuildNearestPrompt(Seat s, out Action action)
        {
            action = null;
            VehicleRider rider = s.Rider;

            if (rider.IsInAnyVehicle)
            {
                action = () =>
                {
                    if (rider.IsFlyingPlane) _vehicles.DismountPlane(rider);
                    else _vehicles.DismountOrLeapBike(rider);
                };
                if (rider.IsFlyingPlane) return "Premi F per atterrare/scendere dal Libeccio";
                bool overTheRim = _island != null && rider.Vehicle is VehicleBikeRig ridden && ridden.CurrentSpeed >= DesertIslandYard.EdgeCrawl
                    && _island.RimAhead(ridden.GlobalPosition, ridden.Velocity, 45f);
                return overTheRim ? "Premi F per scendere dalla moto\noltre il bordo si vola giù" : "Premi F per scendere dalla moto";
            }

            PlayerRig player = s.Player;
            Vector3 pPos = player.GlobalPosition;
            Vector3 eyePos = player.Camera != null ? player.Camera.GlobalPosition : pPos + Vector3.Up * 1.6f;
            Vector3 lookDir = player.Camera != null ? -player.Camera.GlobalTransform.Basis.Z : -player.GlobalTransform.Basis.Z;

            // 1. Flying island interactables (lift, slide, haulers, halt, recall, climbing rope)
            if (_island != null && !_dungeonController.InDungeon &&
                _island.FindNearestInteractable(eyePos, lookDir, rider.IsRidingBike || player.Parkour.OnRope, out IslandPostKind postKind, out string postPrompt))
            {
                action = () => _island.UseInteractable(postKind, player);
                return $"[F] {postPrompt}";
            }

            // 1b. The ropes of the other islands of the sky
            if (_skyIslands != null && !_dungeonController.InDungeon && !rider.IsRidingBike && !player.Parkour.OnRope
                && _skyIslands.RopeAt(eyePos, lookDir, out string linePrompt) is { } line)
            {
                action = () => line.Climb(player);
                return $"[F] {linePrompt}";
            }

            // 2. Biblioteca, Altare and Armoury: the cathedral's outside, the floor's own books and altar underground
            bool below = _dungeonController.InDungeon;
            var library = below ? _dungeonController.Library : _cathedralWorks?.Library;
            var altar = below ? _dungeonController.Altar : _cathedralWorks?.Altar;
            if (library != null)
            {
                BookStandNode bestStand = null;
                float bestD = 3.0f;
                foreach (BookStandNode st in library.Stands)
                {
                    float d = st.GlobalPosition.DistanceTo(pPos);
                    if (d < bestD && !st.Taken)
                    {
                        bestD = d;
                        bestStand = st;
                    }
                }
                if (bestStand != null)
                {
                    action = () => Toast(s, bestStand.TryBuy(_worldRouter, s.Perks)
                        ? Edition.F($"Benedizione acquisita: {bestStand.Perk.Name}")
                        : bestStand.GetPrompt(s.Perks, _worldRouter.RunPoints));
                    return $"[F] {bestStand.GetPrompt(s.Perks, _worldRouter.RunPoints)}";
                }
            }

            if (altar != null && altar.GlobalPosition.DistanceTo(pPos) <= 3.0f)
            {
                bool already = s.Combat.IsConsecrated;
                string wName = s.Combat.ActiveDef.name;
                action = () =>
                {
                    if (altar.TryConsecrate(_worldRouter, already))
                        s.Combat.ConsecrateActiveWeapon();
                    else
                        Toast(s, altar.GetPrompt(wName, already, _worldRouter.RunPoints));
                };
                return $"[F] {altar.GetPrompt(wName, already, _worldRouter.RunPoints)}";
            }

            if (!below && _cathedralWorks != null)
            {
                WallBuyPanelNode nearest = null;
                float best = 0f;
                foreach (WallBuyPanelNode wb in _cathedralWorks.ArmouryPanels)
                    if (LooksAt(player.Camera, wb, out float aim) && aim > best) { best = aim; nearest = wb; }
                if (nearest != null)
                {
                    nearest.Notice();
                    action = () => BuyOrAmmoFromWallPanel(s, nearest);
                    return $"[F] {nearest.GetPrompt(s.Combat.Owns(FindWeaponIndex(nearest.WeaponId)), _worldRouter.RunPoints)}";
                }

                if (_cathedralWorks.FindHubThing(eyePos) is { } thing)
                {
                    action = () =>
                    {
                        // a register opened from here is theirs, in their part of the screen
                        _cathedralWorks.Reader = player;
                        _cathedralWorks.ReaderCell = IsSplitScreen ? _split.Overlay(s.Index) : null;
                        string told = thing.Act();
                        if (!string.IsNullOrEmpty(told)) Toast(s, told);
                    };
                    return $"[F] {thing.Describe()}";
                }
            }

            // 3. Dungeon guns, chest, doors & exit when inside dungeon
            if (_dungeonController.InDungeon)
            {
                bool wares = TryFindNearestInteractable(s, pPos, _dungeonController.FloorRoot, eyePos, out Node ware, out string warePrompt);
                float wareAway = wares ? ((Node3D)ware).GlobalPosition.DistanceTo(pPos) : float.MaxValue;
                foreach (LockedDoorNode door in _dungeonController.LockedDoors)
                {
                    if (!door.Opened && door.GlobalPosition.DistanceTo(pPos) <= MathF.Min(3.2f, wareAway))
                    {
                        action = () =>
                        {
                            if (door.TryUnlock(_worldRouter)) Toast(s, "Porta sbloccata!");
                            else Toast(s, $"Servono {door.Price} punti.");
                        };
                        return $"[F] Sblocca porta ({door.Price} pts)";
                    }
                }
                if (wares)
                {
                    action = () => ExecuteSiteInteractable(s, ware);
                    return warePrompt;
                }
                if (_dungeonController.ExitDoorPosition.DistanceTo(pPos) <= 3.4f)
                {
                    action = () =>
                    {
                        if (_dungeonController.ExitUnlocked)
                            _dungeonController.AdvanceFloor();
                        else
                            ShowToast("Sconfiggi l'ondata / boss per avanzare.");
                    };
                    return _dungeonController.ExitUnlocked ? Edition.T("[F] Scendi / Esci dalle catacombe") : Edition.T("Porta sigillata: elimina i nemici");
                }
            }
            else
            {
                // 4. The chest of the sky island one stands on
                if (_skyIslands?.Under(pPos) is { } aloft && TryFindNearestInteractable(s, pPos, aloft, null, out Node skyTarget, out string skyPrompt))
                {
                    action = () => ExecuteSiteInteractable(s, skyTarget);
                    return skyPrompt;
                }

                // 4b. Site loot / wallbuy / dungeon gates
                if (TryFindNearestInteractable(s, pPos, _siteManager, null, out Node siteTarget, out string sitePrompt))
                {
                    action = () => ExecuteSiteInteractable(s, siteTarget);
                    return sitePrompt;
                }
            }

            // 5. Nearby parked bike or Libeccio plane
            if (!_dungeonController.InDungeon && FindNearestVehiclePrompt(pPos, out string vehPrompt))
            {
                action = () => _vehicles.TryMountNearest(rider);
                return $"[F] {vehPrompt}";
            }

            return "";
        }

        /// <summary>The gate, chest or weapon board within reach under 'root'; with an eye given, only what it can see
        /// (no buying through a wall).</summary>
        private bool TryFindNearestInteractable(Seat s, Vector3 pPos, Node root, Vector3? eye, out Node bestNode, out string prompt)
        {
            bestNode = null;
            prompt = "";
            if (root == null) return false;

            float bestD2 = 3.2f * 3.2f;
            WallBuyPanelNode board = null;
            float boardAim = 0f;
            var stack = new Stack<Node>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                Node n = stack.Pop();
                if (n is DungeonGateNode gate)
                {
                    float d2 = gate.GlobalPosition.DistanceSquaredTo(pPos);
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        bestNode = gate;
                        bool isCoopOrSplit = IsSplitScreen || (_coopController?.IsNetworkCoopActive ?? false);
                        prompt = $"[F] {gate.GetPrompt(_dungeonController, isCoopOrSplit, s.Dead, s.Rider.IsInAnyVehicle)}";
                    }
                }
                else if (n is ScrignoChestNode chest && chest.GetPrompt(_worldRouter.RunPoints) is { Length: > 0 } told)
                {
                    float d2 = chest.GlobalPosition.DistanceSquaredTo(pPos);
                    if (d2 < bestD2 && (eye == null || Reaches(eye.Value, chest.GlobalPosition + Vector3.Up * 0.5f, chest)))
                    {
                        bestD2 = d2;
                        bestNode = chest;
                        prompt = $"[F] {told}";
                    }
                }
                else if (n is WallBuyPanelNode wb && LooksAt(s.Player.Camera, wb, out float aim) && aim > boardAim)
                {
                    board = wb;
                    boardAim = aim;
                }

                int count = n.GetChildCount();
                for (int i = 0; i < count; i++)
                    stack.Push(n.GetChild(i));
            }
            // the board being looked at wins over whatever else is farther than it
            if (board != null && board.GlobalPosition.DistanceSquaredTo(pPos) < MathF.Max(bestD2, 3.4f * 3.4f))
            {
                board.Notice();
                bestNode = board;
                prompt = $"[F] {board.GetPrompt(s.Combat.Owns(FindWeaponIndex(board.WeaponId)), _worldRouter.RunPoints)}";
            }
            return bestNode != null;
        }

        private void ExecuteSiteInteractable(Seat s, Node target)
        {
            if (target is DungeonGateNode gate)
            {
                bool isCoopOrSplit = IsSplitScreen || (_coopController?.IsNetworkCoopActive ?? false);
                var ckpts = new List<VehicleCheckpoint>();
                foreach (VehicleBikeRig b in _vehicles.AllBikes)
                    ckpts.Add(new VehicleCheckpoint(b.BikeId, b.GlobalPosition, b.Rotation.Y));
                gate.TryUse(_dungeonController, isCoopOrSplit, s.Dead, s.Rider.IsInAnyVehicle, ckpts, out string toast);
                if (!string.IsNullOrEmpty(toast)) Toast(s, toast);
            }
            else if (target is ScrignoChestNode chest)
            {
                bool shut = !chest.IsOffering;
                if (shut && _worldRouter.RunPoints < chest.Price)
                    Toast(s, $"Servono {chest.Price} punti.");
                else if (chest.TryInteract(_worldRouter, id => s.Combat.Owns(FindWeaponIndex(id)), out string weaponId) && !string.IsNullOrEmpty(weaponId))
                {
                    int idx = FindWeaponIndex(weaponId);
                    s.Combat.Equip(idx, full: true);
                    Toast(s, $"{DesertCatalog.WeaponDefinitions[idx].name} acquisita");
                }
            }
            else if (target is WallBuyPanelNode wb)
            {
                BuyOrAmmoFromWallPanel(s, wb);
            }
        }

        /// <summary>Self-check: a level of the catacombs has its weapon boards and its chest, and both can be bought from.</summary>
        /// <summary>The masters' benches, the candles, the dawn and what the save keeps of them.</summary>
        private void CheckWorkshop(Func<string, HubThingNode> hub)
        {
            DesertCathedralWorks works = _cathedralWorks;
            BancoDef smith = Listino.Banchi[1];
            foreach (var r in Risorse.Tutte) works.DepositResource(r.id, 200);
            hub("maestro_armaiolo").Act();
            Require(_p1.Bench != null && IsSeatBusy(_p1) && _p1.Bench.Rows.Count >= 4, "The armourer's bench did not open");
            var ask = PryingEyes.Cattedrale.Giro.Richiesta(works.Round, smith);
            int obols = works.BankOboli, had = works.Bank.Get(ask.risorsa);
            _p1.Bench.Choose();   // the first line is the commission
            Require(works.BankOboli == obols + ask.oboli && works.Bank.Get(ask.risorsa) == had - ask.quanti, "The commission did not pay");
            _p1.Bench.Move(1);
            var before = works.Bank.Snapshot().ToString();
            _p1.Bench.Choose();
            Require(_p1.Bench.Striking, "A master's work did not start with the blow");
            for (int i = 0; i < PryingEyes.Cattedrale.Colpo.Colpi; i++) _p1.Bench.Choose();
            Require(!_p1.Bench.Striking && works.Bank.Snapshot().ToString() != before, "The work was not made");
            _p1.Bench.Back();
            Require(_p1.Bench == null && !IsSeatBusy(_p1), "The bench did not close");

            works.Temper(PryingEyes.Cattedrale.Tempre.Lame, 3);
            Require(works.TemperGrade(PryingEyes.Cattedrale.Tempre.Lame) == 1 && works.BoonDamage > 1.04f, "The temper gave nothing");
            var three = works.AltarBlessings();
            Require(three.Count == 3 && three[0] != three[1] && three[1] != three[2] && three[0] != three[2], "The altar has no three candles");
            float health = _p1.MaxHealth;
            works.Bless("grazia");
            Require(works.Blessing == "grazia" && _p1.MaxHealth > health + 29f, "The candle of Grace gave no health");
            int round = works.Round;
            OnDawn();
            Require(works.Round == round + 1 && works.Blessing == "" && MathF.Abs(_p1.MaxHealth - health) < 0.5f, "The dawn did not renew");

            ask = PryingEyes.Cattedrale.Giro.Richiesta(works.Round, smith);
            works.DepositResource(ask.risorsa, ask.quanti);
            Require(works.TryBuyMarketOffer(ask.id) == Production.Economy.Market.Check.Ok, "The new round's commission was not open");
            works.Follow("vetrata_cardinale");
            Require(works.ProjectText().Length > 0, "A followed work says nothing");
            DesertCathedralData saved = DesertCathedralData.FromJson(_saveController.LocalCathedral.ToJson());
            Require(saved.Giro == works.Round && saved.Progetto == "vetrata_cardinale" &&
                    saved.Tempre.TryGetValue(PryingEyes.Cattedrale.Tempre.Lame, out int grade) && grade == 1 &&
                    saved.Scorte.TryGetValue(ask.id, out int left) && left == 0, "The round, the project or a sold-out stock are not saved");
            works.Follow("vetrata_cardinale");
        }

        private void CheckDungeonWares()
        {
            WallBuyPanelNode board = null;
            ScrignoChestNode chest = null;
            int boards = 0, chests = 0;
            foreach (Node n in _dungeonController.FloorRoot.GetChildren())
            {
                if (n is WallBuyPanelNode b) { boards++; board ??= b; }
                if (n is ScrignoChestNode c) { chests++; chest = c; }
            }
            Require(boards >= 3 && chests == 1, $"Dungeon wares: {boards} weapon boards, {chests} chests");

            _worldRouter.AddPoints(10000);
            Vector3 front = board.GlobalPosition + board.GlobalBasis.Z * 1.1f;
            _player.Teleport(new Vector3(front.X, 0.25f, front.Z));
            _player.Rotation = new Vector3(0f, Mathf.Atan2(board.GlobalBasis.Z.X, board.GlobalBasis.Z.Z), 0f);   // facing it
            Require(BuildNearestPrompt(out Action buy).Contains(board.DisplayName.ToUpperInvariant()) && buy != null, "A weapon board cannot be used");
            buy();
            Require(_combat.Owns(FindWeaponIndex(board.WeaponId)), $"Buying {board.WeaponId} did not hand it over");

            front = chest.GlobalPosition + chest.GlobalBasis.Z * 1.2f;
            _player.Teleport(new Vector3(front.X, 0.25f, front.Z));
            int before = _worldRouter.RunPoints;
            Require(BuildNearestPrompt(out Action open).Contains("SCRIGNO") && open != null, "The chest cannot be opened");
            open();
            Require(before - _worldRouter.RunPoints == ScrignoChestNode.ShopPrice, "The chest did not take its price");
            string offered = chest.OfferedWeaponId;
            Require(offered != null && offered != "p9_pieta" && !_combat.Owns(FindWeaponIndex(offered)), $"The chest offers {offered}");
            chest._Process(10.0);
            Require(BuildNearestPrompt(out Action take).Contains("PRENDI") && take != null, "The chest's weapon cannot be taken");
            take();
            Require(_combat.Owns(FindWeaponIndex(offered)), $"The chest did not hand over {offered}");
            chest._Process(1.0);
            _player.Teleport(_dungeonController.SpawnPosition);
        }

        /// <summary>Unity's WallBuy.Find: a board is used by looking at it, from its front and from close by.</summary>
        private bool LooksAt(Camera3D camera, WallBuyPanelNode board, out float aim)
        {
            aim = 0f;
            if (camera == null || !board.IsVisibleInTree()) return false;
            Vector3 to = board.GlobalPosition - camera.GlobalPosition;
            float distance = to.Length();
            if (distance > 3.4f || board.GlobalBasis.Z.Dot(to) >= 0f) return false;
            aim = (-camera.GlobalBasis.Z).Normalized().Dot(to / MathF.Max(distance, 0.01f));
            return aim >= 0.55f && Reaches(camera.GlobalPosition, board.GlobalPosition + board.GlobalBasis.Z * 0.1f, board);
        }

        /// <summary>Whether nothing but the thing itself lies between the eye and a point of it.</summary>
        private bool Reaches(Vector3 eye, Vector3 point, Node thing)
        {
            var query = PhysicsRayQueryParameters3D.Create(eye, point);
            for (int i = 0; i < 4; i++)
            {
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                if (hit.Count == 0) return true;
                var collider = hit["collider"].AsGodotObject() as Node;
                if (collider != null && thing.IsAncestorOf(collider)) return true;
                if (collider is not CharacterBody3D body) return false;
                query.Exclude = new Godot.Collections.Array<Rid>(query.Exclude) { body.GetRid() };
            }
            return false;
        }

        private void BuyOrAmmoFromWallPanel(Seat s, WallBuyPanelNode wb)
        {
            int idx = FindWeaponIndex(wb.WeaponId);
            if (!wb.TryBuy(_worldRouter, s.Combat.Owns(idx), out bool ammo))
            {
                Toast(s, ammo ? $"Servono {wb.AmmoPrice} punti per le munizioni." : $"Servono {wb.Price} punti.");
                return;
            }
            s.Combat.Equip(idx, full: true);   // a gun you already carry is simply refilled
            Toast(s, ammo ? $"Munizioni per {wb.DisplayName}!" : $"Equipaggiata: {wb.DisplayName}");
        }

        private static int FindWeaponIndex(string id)
        {
            var defs = DesertCatalog.WeaponDefinitions;
            for (int i = 0; i < defs.Length; i++)
                if (string.Equals(defs[i].id, id, StringComparison.Ordinal)) return i;
            return 0;
        }

        /// <summary>Unity's CreditKill: essence for every kill; the character's count and experience for those that pay.</summary>
        private void CreditKill(Seat s, DamageSource src, bool headshot)
        {
            s.Kills++;
            if (headshot) s.Headshots++;
            s.Magic?.State.OnKill();
            CharacterRecord rec = RecordOf(s);
            if (rec == null || Punti.PerUccisione(src, headshot) <= 0) return;
            rec.stats.kills++;
            if (headshot) rec.stats.headshots++;
            AwardXp(s, rec, Leveling.KillAward(headshot, src is DamageSource.Knife or DamageSource.Takedown));
        }

        private void AwardXp(Seat s, CharacterRecord rec, long xp)
        {
            if (rec == null) return;
            if (rec.AddXp(xp) > 0) s.Hud?.ShowBanner($"{rec.name}: livello {rec.Level}", "");
            _saveController.MarkDirty(rec);
        }

        private void SyncCharacterProgress()
        {
            foreach (Seat s in _seats)
            {
                CharacterRecord rec = RecordOf(s);
                if (rec != null) _saveController.MarkDirty(rec);
            }
        }

        private Vector3 GetCurrentFocusPosition()
        {
            if (_vehicles != null)
            {
                if (_vehicles.IsFlyingPlane && _vehicles.Plane != null) return _vehicles.Plane.GlobalPosition;
                if (_vehicles.IsRidingBike && _vehicles.ActiveBike != null) return _vehicles.ActiveBike.GlobalPosition;
            }
            return _player != null ? _player.GlobalPosition : Vector3.Zero;
        }

        private (Vector3 pos, float yaw) GetCurrentPlayerPose()
        {
            if (_vehicles != null)
            {
                if (_vehicles.IsFlyingPlane && _vehicles.Plane != null)
                    return (_vehicles.Plane.GlobalPosition, _vehicles.Plane.Rotation.Y);
                if (_vehicles.IsRidingBike && _vehicles.ActiveBike != null)
                    return (_vehicles.ActiveBike.GlobalPosition, _vehicles.ActiveBike.Rotation.Y);
            }
            return _player != null ? (_player.GlobalPosition, _player.Rotation.Y) : (Vector3.Zero, 0f);
        }

        private IEnumerable<EnemyRig> FindEnemiesNear(Vector3 center, float radius)
        {
            if (_enemies == null) yield break;
            float r2 = radius * radius;
            foreach (EnemyRig e in _enemies.Enemies)
            {
                if (e != null && !e.IsDead && e.GlobalPosition.DistanceSquaredTo(center) <= r2)
                    yield return e;
            }
        }

        // ------------------------------------------------------------------ Terrain & BiomePropMeshes Scatter
        private static ChunkMeshPayload BuildDesertChunk(int cx, int cz, float step)
        {
            float x0 = cx * DesertTerrainGen.ChunkSize, z0 = cz * DesertTerrainGen.ChunkSize;
            float x1 = x0 + DesertTerrainGen.ChunkSize, z1 = z0 + DesertTerrainGen.ChunkSize;
            List<HoleRect> holes = null;
            int scx0 = DesertWorld.CellOf(x0 - 20f), scx1 = DesertWorld.CellOf(x1 + 20f);
            int scz0 = DesertWorld.CellOf(z0 - 20f), scz1 = DesertWorld.CellOf(z1 + 20f);
            for (int sx = scx0; sx <= scx1; sx++)
                for (int sz = scz0; sz <= scz1; sz++)
                {
                    Site s = DesertWorld.SiteOf(sx, sz);
                    if (s != null && s.WellRect(out HoleRect h))
                    {
                        holes ??= new List<HoleRect>(2);
                        holes.Add(h);
                    }
                }

            ChunkData data = DesertTerrainGen.Build(cx, cz, step, holes);
            var tintColors = new Color[data.vertexCount];
            for (int i = 0; i < data.vertexCount; i++)
            {
                int t = i * 4;
                tintColors[i] = new Color(
                    data.tint[t] / 255f,
                    data.tint[t + 1] / 255f,
                    data.tint[t + 2] / 255f,
                    data.tint[t + 3] / 255f);
            }
            return new ChunkMeshPayload(
                data.pos,
                data.nrm,
                tintColors,
                data.tris,
                data.vertexCount,
                data.biome,
                hasHoles: holes != null && holes.Count > 0);
        }

        private void OnChunkVisible(int chunkX, int chunkZ)
        {
            TrySpawnScatterForChunk(chunkX, chunkZ);
        }

        private void TrySpawnScatterForChunk(int cx, int cz)
        {
            if (!_spawnedScatter.Add((cx, cz))) return;

            DesertScatterGen.Build(cx, cz, _propScratch);
            if (_propScratch.Count == 0) return;

            _scatterBuckets.Clear();
            for (int i = 0; i < _propScratch.Count; i++)
            {
                PropItem item = _propScratch[i];
                BiomePropKind kind = (BiomePropKind)Math.Clamp((int)item.kind, 0, (int)BiomePropKind.Count - 1);
                float s = Mathf.Max(0.25f, item.scale);
                float yaw = Mathf.DegToRad(item.yaw);   // the shared rules count in degrees (a camp's tents face the fire)
                var basis = Basis.FromEuler(new Vector3(0f, yaw, 0f)).Scaled(new Vector3(s, s, s));
                var pos = new Vector3(item.x, item.y, item.z);

                if (kind == BiomePropKind.Windmill)
                {
                    var rotor = new MeshInstance3D
                    {
                        Name = $"WindmillRotor_{cx}_{cz}_{i}",
                        Mesh = BiomePropMeshes.WindmillRotor(),
                        MaterialOverride = _propRockMat,
                        Position = pos + basis * BiomePropMeshes.WindmillHub,
                        Rotation = new Vector3(0f, yaw, Mathf.DegToRad(i * 37f)),   // each mill at its own point of the turn
                        Scale = new Vector3(s, s, s)
                    };
                    _scatterRoot.AddChild(rotor);
                    _windmillRotors.Add(rotor);
                }

                // each tree has two shapes, and which one it is depends on the way it faces
                var key = (kind, BiomePropMeshes.IsTree(kind) && ((int)(item.yaw * 10f) & 1) != 0);
                if (!_scatterBuckets.TryGetValue(key, out List<ScatterInstance> list))
                {
                    list = new List<ScatterInstance>(8);
                    _scatterBuckets[key] = list;
                }
                list.Add(new ScatterInstance(new Transform3D(basis, pos), Colors.White));   // each mesh has its own colours
            }

            foreach (var kv in _scatterBuckets)
            {
                (BiomePropKind kind, bool alternate) = kv.Key;
                bool tree = BiomePropMeshes.IsTree(kind);
                ArrayMesh mesh = tree ? TreeMesh(kind, alternate) : BiomePropMeshes.Get(kind, low: false);
                // (a tree has its materials on its surfaces)
                Material mat = tree ? null : IsFloraOrSway(kind) ? _propFloraMat : IsGlowProp(kind) ? _propGlowMat : _propRockMat;
                // what stops a walker or a bike is the shared rule: boulders, trunks, the mill's tower; not the pebbles
                DesertScatterGen.Solid((Prop)kind, out float solidRadius, out float solidHeight);

                ScatterBatchHandle handle = ScatterBatch.CreateTracked(
                    $"Scatter_{kind}{(alternate ? "B" : "")}_{cx}_{cz}",
                    mesh,
                    mat,
                    kv.Value,
                    _scatterRoot,
                    solidRadius: solidRadius,
                    solidHeight: solidHeight,
                    registerKeepClear: true);
                _scatterRoot.AddChild(handle.MeshInstance);
            }
        }

        private static bool IsFloraOrSway(BiomePropKind k) => k switch
        {
            BiomePropKind.Tuft or BiomePropKind.Bush or BiomePropKind.MeadowGrass or
            BiomePropKind.Wildflowers or BiomePropKind.ForestFern or BiomePropKind.OasisPalm or
            BiomePropKind.Broadleaf or BiomePropKind.Fir or BiomePropKind.FrostFir => true,
            _ => false
        };

        private static bool IsGlowProp(BiomePropKind k) => k switch
        {
            BiomePropKind.GlacierShard or BiomePropKind.FirePit => true,
            _ => false
        };

        private bool FindNearestVehiclePrompt(Vector3 pPos, out string prompt)
        {
            prompt = "";
            if (_vehicles == null) return false;
            if (_vehicles.Plane != null && !_vehicles.Plane.IsPiloted && _vehicles.Plane.GlobalPosition.DistanceTo(pPos) <= 5.7f)
            {
                prompt = "Pilota Libeccio";
                return true;
            }
            float best = 4.2f;
            VehicleBikeRig nearest = null;
            foreach (VehicleBikeRig b in _vehicles.AllBikes)
            {
                if (b == null || b.IsMounted || b.IsCoasting) continue;
                float d = b.GlobalPosition.DistanceTo(pPos);
                if (d < best) { best = d; nearest = b; }
            }
            if (nearest != null)
            {
                prompt = $"Sali su {nearest.DisplayName}";
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ 10 Parity Audit Screenshots (--desertshots)
        private void StartAuditShots()
        {
            if (_menuController != null && _menuController.IsPaused)
                _menuController.SetPaused(false);
            _selectHub?.SetOpen(false);
            if (_bigMap != null && _bigMap.Visible) _bigMap.Toggle();

            var harness = new ScreenshotHarness
            {
                Name = "ScreenshotHarness",
                OnMoveFocus = pos =>
                {
                    _streamer.UpdateAround(pos, force: true);
                    _lakeController.SyncLakesAround(pos, 180f, 220f);
                    _atmosphere.UpdateAround(pos, 0.016f);
                },
                OnSetHour = h =>
                {
                    _atmosphere.SetHour(h, freeze: true);
                },
                IsWorldReady = () => _streamer.PendingChunkCount == 0 && AuditSiteReady(),
                OnAllFinished = () =>
                {
                    _atmosphere.ForceStorm(-1f);
                    _selectHub?.SetOpen(false);
                }
            };
            AddChild(harness);

            float g0 = DesertWorld.Height(0f, 0f);
            Vector3 islandCenter = _island != null
                ? _island.WorldOf(new Vector3(DesertIsland.PlateauCentreX, DesertIsland.DeckY, DesertIsland.PlateauCentreZ))
                : new Vector3(18f, 12f, 24f);

            // Lake position for underwater Snell's window shot
            Vector3 lakeCam = new Vector3(80f, g0 + 2f, 80f);
            Vector3 lakeLook = new Vector3(88f, g0 + 6f, 70f);
            if (DesertWorld.Lakes.Count > 0)
            {
                DesertLake lk = DesertWorld.Lakes[0];
                lakeCam = new Vector3(lk.X, lk.Surface - 2.2f, lk.Z);
                lakeLook = new Vector3(lk.X + 8f, lk.Surface + 2.8f, lk.Z - 10f);
            }

            Vector3 cathCenter = _island != null
                ? _island.WorldOf(new Vector3(18f, 2.8f, 14f))
                : new Vector3(18f, 2.8f, 14f);
            Vector3 cathSagratoCam = _island != null
                ? _island.WorldOf(new Vector3(44f, 9f, -18f))
                : new Vector3(44f, 9f, -18f);
            Vector3 cathLook = _island != null
                ? _island.WorldOf(new Vector3(18f, 3.2f, 34f))
                : new Vector3(18f, 3.2f, 34f);

            var shots = new List<AuditShot>
            {
                new("01_desert_vista.png",
                    new Vector3(0f, g0 + 7f, 0f),
                    new Vector3(45f, g0 + 3f, -65f),
                    9.5f,
                    () =>
                    {
                        _atmosphere.ForceStorm(-1f);
                        _selectHub?.SetOpen(false);
                        _hudLayer.Visible = true;
                    }),
                new("02_sunset_island.png",
                    new Vector3(islandCenter.X - 45f, g0 + 18f, islandCenter.Z - 125f),
                    islandCenter + new Vector3(15f, -4f, 0f),
                    17.6f,
                    () =>
                    {
                        _atmosphere.ForceStorm(-1f);
                        if (_island != null)
                        {
                            _island.SetHalted(true);
                            _island.Slide?.RequestDeploy();
                            for (int i = 0; i < 40; i++) _island.Tick(0.05f, _atmosphere.Night);
                        }
                    }),
                new("03_night_stars.png",
                    new Vector3(-25f, DesertWorld.Height(-25f, -35f) + 3.2f, -35f),
                    new Vector3(15f, DesertWorld.Height(-25f, -35f) + 22f, -95f),
                    23.2f,
                    () =>
                    {
                        _atmosphere.ForceStorm(-1f);
                        float fy = DesertWorld.Height(-16f, -46f);
                        _scatterRoot.AddChild(new OmniLight3D
                        {
                            Name = "AuditCampfireGlow",
                            LightColor = new Color(1f, 0.56f, 0.20f),
                            LightEnergy = 4.0f,
                            OmniRange = 22f,
                            Position = new Vector3(-16f, fy + 1.0f, -46f)
                        });
                    }),
                new("04_storm_vfx.png",
                    new Vector3(120f, DesertWorld.Height(120f, -90f) + 8f, -90f),
                    new Vector3(165f, DesertWorld.Height(120f, -90f) + 3f, -145f),
                    14.0f,
                    () =>
                    {
                        _atmosphere.ForceStorm(0.88f);
                    }),
                new("05_lake_underwater.png",
                    lakeCam,
                    lakeLook,
                    13.0f,
                    () =>
                    {
                        _atmosphere.ForceStorm(-1f);
                    }),
                new("06_cathedral_works.png",
                    cathSagratoCam,
                    cathLook,
                    10.5f),
                new("07_cathedral_interior.png",
                    cathCenter + new Vector3(0f, 0f, 13f),   // 3 m inside the nave (HubPlan: z 24 to 54 m)
                    cathCenter + new Vector3(0f, 2.5f, 40f), // tilted up: vaults, or sky until they are built
                    12.0f),
                new("08_vehicles_flight.png",
                    new Vector3(-72f, DesertWorld.Height(-72f, 45f) + 14f, 45f),
                    new Vector3(-55f, DesertWorld.Height(-72f, 45f) + 12f, 20f),
                    15.5f,
                    () =>
                    {
                        if (_vehicles.Plane == null)
                            _vehicles.UnlockAndSpawnVehicle(DesertCatalog.PlaneBikeId, _coopController == null || !_coopController.UseCathedralOnSand);
                        if (_vehicles.Plane != null)
                        {
                            Vector3 pPos = new Vector3(-55f, DesertWorld.Height(-55f, 20f) + 12f, 20f);
                            _vehicles.Plane.GlobalPosition = pPos;
                            _vehicles.MountPlane();
                        }
                    }),
                new("09_combat_sniper.png",
                    new Vector3(210f, DesertWorld.Height(210f, 95f) + 3.0f, 95f),
                    new Vector3(225f, DesertWorld.Height(225f, 70f) + 2.5f, 70f),
                    11.0f,
                    () =>
                    {
                        if (_vehicles.IsFlyingPlane) _vehicles.DismountPlane(force: true);
                        Vector3 pPos = new Vector3(210f, DesertWorld.Height(210f, 95f) + 1.5f, 95f);
                        _player.Teleport(pPos);
                        _enemies.SpawnBranchBoss(0, new Vector3(224f, DesertWorld.Height(224f, 72f) + 1.2f, 72f));
                        _enemies.SpawnGunman(GunmanKind.Soldato, new Vector3(219f, DesertWorld.Height(219f, 76f) + 1.2f, 76f), dormant: false);
                        _gameHud.SetBoss(true, "Guardiano delle Dune", 420f, 600f);
                        _gameHud.TriggerHitmarker(isKill: false, isHeadshot: true);
                    }),
                new("10_select_hub_store.png",
                    new Vector3(0f, g0 + 6f, 0f),
                    new Vector3(45f, g0 + 3f, -65f),
                    10.0f,
                    () =>
                    {
                        _gameHud.SetBoss(false, "", 0f, 1f);
                        _selectHub.SetOpen(true);
                        _selectHub.SelectTab(3); // Bozzo Moto Store 3D turntable
                    })
            };

            shots.InsertRange(0, IslandShots());
            shots.AddRange(BuildingShots());
            harness.MaxWaitFrames = 600;          // a tower of many floors is built a floor a frame
            harness.Begin(shots, "audit");
        }

        /// <summary>The level's walkable mesh leads the walkers round the walls to the player, and a bought door opens a way.</summary>
        private async System.Threading.Tasks.Task CheckDungeonPaths(List<EnemyRig> walkers)
        {
            Rid map = _player.GetWorld3D().NavigationMap;
            float Walk(Vector3 from, Vector3 to, float within = 1.5f) // infinite when the path stops short
            {
                var path = NavigationServer3D.MapGetPath(map, from, to, true);
                if (path.Length == 0 || new Vector2(path[^1].X - to.X, path[^1].Z - to.Z).Length() > within) return float.PositiveInfinity;
                float length = 0f;
                for (int i = 1; i < path.Length; i++) length += path[i - 1].DistanceTo(path[i]);
                return length;
            }

            foreach (var e in walkers)
                Require(e.IsFlying || Walk(e.GlobalPosition, _player.GlobalPosition) < 300f, $"No way from the enemy at {e.GlobalPosition} to the player");
            if (_dungeonController.LockedDoors.Count == 0) return;

            var door = _dungeonController.LockedDoors[0];
            Vector3 across = door.Opening!.alongX ? new Vector3(0f, 0f, 0.8f) : new Vector3(0.8f, 0f, 0f);
            Vector3 mid = new Vector3(door.GlobalPosition.X, 0.25f, door.GlobalPosition.Z);
            Require(Walk(mid - across, mid + across, 0.5f) > 3f, "The shut door does not close the way");
            _worldRouter.AddPoints(door.Price);
            Require(door.TryUnlock(_worldRouter), "The door could not be bought");
            float open = float.PositiveInfinity;
            for (int f = 0; f < 90 && open >= 3f; f++) // the navigation map is refreshed in the background
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                open = Walk(mid - across, mid + across, 0.5f);
            }
            Require(open < 3f, $"No way through the bought door ({open:0.0} m)");
        }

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

        // ------------------------------------------------------------------ Self-check (-autotest)
        private async void RunSelfCheckAndQuit()
        {
            try
            {
                // 1. DesertCatalog data parity (28+ weapons from weapons.json + Ruggine + 9 Pista bikes + Libeccio)
                Require(DesertCatalog.WeaponDefinitions.Length >= 28, $"Expected >=28 weapon definitions, got {DesertCatalog.WeaponDefinitions.Length}");
                Require(DesertCatalog.Weapons.Length == DesertCatalog.WeaponDefinitions.Length,
                    $"Weapons/WeaponDefinitions length mismatch: {DesertCatalog.Weapons.Length} vs {DesertCatalog.WeaponDefinitions.Length}");
                Require(DesertCatalog.BikesCatalog.Length >= 10, $"Expected >=10 vehicles in BikesCatalog, got {DesertCatalog.BikesCatalog.Length}");
                Require(DesertCatalog.FindBike(DesertCatalog.StarterBikeId) != null, "Missing starter bike ruggine");
                Require(DesertCatalog.FindBike(DesertCatalog.PlaneBikeId) != null, "Missing plane libeccio");
                Require(DesertCatalog.Survivors.Length >= 4, "Expected >=4 survivors");
                Require(DesertCatalog.Enemies.Length >= 4, "Expected >=4 enemy archetypes");

                // 2. SaveController IsTest, path containment & DesertGarage round-trip
                Require(_saveController.IsTest, "DesertSaveController.IsTest must be true in -autotest");
                Require(_saveController.SaveFolder.EndsWith("characters-prova", StringComparison.OrdinalIgnoreCase),
                    $"Test saves must use characters-prova, got {_saveController.SaveFolder}");

                bool threwTraversal = false;
                try
                {
                    DesertSaveController.ResolveContainedPath(_saveController.SaveFolder, "../escape");
                }
                catch (ArgumentException)
                {
                    threwTraversal = true;
                }
                Require(threwTraversal, "ResolveContainedPath did not reject parent traversal");

                string charId = _saveController.LocalCharacter.id;
                string testBikeId = DesertCatalog.BikesCatalog[1].Id;
                _saveController.ClearGarage(0);
                _saveController.GrantVehicle(0, testBikeId);
                _saveController.SaveNow();
                _saveController.LoadAll(force: true);
                Require(_saveController.OwnsVehicle(0, testBikeId), $"DesertGarage round-trip lost {testBikeId}");
                _saveController.ClearGarage(0);

                // Pirati dei Kalewi: every island is rigged when the captain chooses it, and the choice is saved
                if (Edition.Pirate && _island != null && IsInstanceValid(_island))
                {
                    int was = PirateIslands.Of(_saveController.LocalCharacter);
                    for (int k = 1; k <= PirateIslands.Ids.Length; k++)
                    {
                        int kind = (was + k) % PirateIslands.Ids.Length;
                        _saveController.SetPirateIsland(_saveController.LocalCharacter, kind);
                        var rig = _island.GetNodeOrNull<Node3D>("PirateRigging");
                        Require(rig != null && (int)rig.GetMeta("kind") == kind, $"The island '{PirateIslands.Ids[kind]}' was not rigged");
                    }
                    _saveController.SetPirateIsland(_saveController.LocalCharacter, 2);
                    _saveController.LoadAll(force: true);
                    Require(PirateIslands.Of(_saveController.LocalCharacter) == 2, "The chosen island was lost");
                    _saveController.SetPirateIsland(_saveController.LocalCharacter, was);
                    GD.Print("AUTOTEST: three islands rigged and the choice kept");
                }

                var testRun = new RunRecord
                {
                    seed = Seed,
                    branch = 1,
                    floor = 2,
                    score = 1450
                };
                Require(_saveController.SaveSuspendedRun(charId, testRun), "SaveSuspendedRun failed");
                RunRecord loadedRun = _saveController.LoadSuspendedRun(charId);
                Require(loadedRun != null && loadedRun.score == 1450 && loadedRun.floor == 2, "LoadSuspendedRun mismatch");
                _saveController.ClearSuspendedRun(charId);

                // Cathedral round-trip through the character file, then the test character goes back as it was
                var cathedralBefore = _saveController.LocalCharacter.cathedral?.DeepClone();
                void UseCathedral(Production.Saves.JsonItem saved)
                {
                    _saveController.LocalCharacter.cathedral = saved;
                    _saveController.SetLocalCharacter(_saveController.LocalCharacter);
                    _saveController.SaveNow();
                }
                UseCathedral(Production.Saves.JsonItem.Object());
                _cathedralWorks.DepositOboli(7);
                foreach (var cost in PryingEyes.Cattedrale.Opere.Of("fonte").costo)
                    _cathedralWorks.DepositResource(cost.Key, cost.Value);
                Require(_cathedralWorks.TryBuildWork("fonte") == Production.Economy.WorkTree.Check.Ok, "Could not build 'fonte'");
                int obolsLeft = _cathedralWorks.Bank.Get(PryingEyes.Cattedrale.Risorse.Oboli);
                _saveController.Flush();
                _saveController.LoadAll(force: true);
                Require(_cathedralWorks.CathedralWorks.IsBuilt("fonte"), "Cathedral work lost after reload");
                Require(obolsLeft > 0 && _cathedralWorks.Bank.Get(PryingEyes.Cattedrale.Risorse.Oboli) == obolsLeft,
                    "Cathedral bank lost after reload");
                // Cathedral economy on an empty cathedral: sites, building with F, market, register, trophy
                UseCathedral(Production.Saves.JsonItem.Object());
                RebuildCathedralOrIslandLayout();
                HubThingNode Hub(string id)
                {
                    foreach (HubThingNode t in _cathedralWorks.HubThings)
                        if (t.Id == id) return t;
                    return null;
                }
                Require(_cathedralWorks.Library == null && _cathedralWorks.Altar == null, "Library or altar standing before their works");
                foreach (string id in new[] { "volte", "fonte", "sacrestia", "ossario", "altare", "confessionale", "campanile",
                             "cappella_pietra", "cappella_mani", "biblioteca_voti", "registro", "rif_mina", "vendi_ossa" })
                    Require(Hub(id) != null, $"Nothing to use for '{id}'");
                Require(Hub("consacrazione") == null && Hub("rif_mappa") == null, "Offering what cannot be offered");
                _player.Teleport(Hub("fonte").GlobalPosition + Vector3.Down * 1.25f);
                string asked = BuildNearestPrompt(out Action use);
                Require(asked.Contains(Opere.Of("fonte").nome.ToUpperInvariant()) && use != null, $"The font's site offers nothing: '{asked}'");
                use();
                Require(!_cathedralWorks.CathedralWorks.Stands("fonte"), "The font was built for nothing");
                foreach (var cost in Opere.Of("fonte").costo)
                    _cathedralWorks.DepositResource(cost.Key, cost.Value);
                BuildNearestPrompt(out use);
                use();
                Require(_cathedralWorks.CathedralWorks.Stands("fonte") && Hub("fonte") == null, "The site did not raise the font");

                _cathedralWorks.DepositOboli(100);
                int mines = _combat.Mines, obols = _cathedralWorks.BankOboli;
                _cathedralWorks.UseOffer(Rifornimenti.Mina);
                Require(_combat.Mines == mines + 1 && _cathedralWorks.BankOboli == obols - 45, "Buying a mine did not add it");

                Hub("registro").Act();
                Require(_cathedralWorks.RegisterOpen, "The register did not open");
                _cathedralWorks.CloseRegister();
                int Stored()
                {
                    int total = 0;
                    foreach (var r in Risorse.Tutte) total += _cathedralWorks.Bank.Get(r.id);
                    return total;
                }
                int stored = Stored();
                _worldRouter.RecordBossDown(Rami.Tutti[0].bossTitolo);
                Require(Stored() > stored, "The boss left no trophy");
                CheckWorkshop(Hub);

                // A book bought at the library must really change the player
                foreach (var cost in Opere.Of("biblioteca_voti").costo)
                    _cathedralWorks.DepositResource(cost.Key, cost.Value);
                Require(_cathedralWorks.TryBuildWork("biblioteca_voti") == Production.Economy.WorkTree.Check.Ok, "Could not build the library");
                int pointsBefore = _worldRouter.RunPoints;
                _perks.ResetRun();
                Require(_cathedralWorks.Library != null && _cathedralWorks.Library.Stands.Count > 0, "Library has no stands");
                _worldRouter.AddPoints(10000);
                BookStandNode book = _cathedralWorks.Library.Stands[0];
                Require(book.TryBuy(_worldRouter, _perks) && _perks.Has(book.Perk.Id) &&
                        _worldRouter.RunPoints == pointsBefore + 10000 - PlayerPerks.Prices[0], "Buying a book did not grant its perk");
                _perks.ResetRun();
                _perks.Add(PerkId.PelleDiPietra);
                Require(_playerMaxHealth == _perks.MaxHp && _perks.MaxHp >= 150f && _playerHealth == _playerMaxHealth, "Pelle di pietra did not raise health");
                _perks.Add(PerkId.Rinascita);
                _playerShield = 0f;
                ApplyDamageToPlayer(9999f, _player.GlobalPosition, "autotest");
                Require(!_playerDead && _playerHealth == _playerMaxHealth * 0.5f, "Rinascita did not save the player");
                // a blow weighs half again and the shield takes three fifths of it; calm brings both back
                _p1.GraceUntilMs = 0;
                _playerHealth = _playerMaxHealth;
                _playerShield = _playerMaxShield;
                ApplyDamageToPlayer(20f, _player.GlobalPosition, "autotest");
                Require(MathF.Abs(_playerShield - (_playerMaxShield - 18f)) < 0.01f && MathF.Abs(_playerHealth - (_playerMaxHealth - 12f)) < 0.01f,
                    $"A blow of 20 left {_playerHealth:F1}/{_playerMaxHealth} health and {_playerShield:F1} shield");
                _p1.SinceHurt = 11f;
                TickVitals(_p1, 1f);
                Require(_playerShield > _playerMaxShield - 17f && _playerHealth > _playerMaxHealth - 11f, "Neither shield nor health came back after the calm");
                _perks.ResetRun();
                _graceUntilMs = 0;
                _playerHealth = _playerMaxHealth;
                _playerShield = _playerMaxShield;
                _worldRouter.TrySpendPoints(_worldRouter.RunPoints - pointsBefore);
                UseCathedral(cathedralBefore ?? Production.Saves.JsonItem.Object());
                RebuildCathedralOrIslandLayout();
                SpawnPlayerAtCathedralSteps();

                // 3. DesertCoopController loopback & validation
                Require(_coopController.Session.ForceLoopbackOnly, "CoopSession.ForceLoopbackOnly must be true in -autotest");
                var gate = new AdmissionGate(4, DesertCoopController.ContentRevision, DesertCoopController.AdmissionTimeoutSeconds);
                Require(gate.Begin(1, 0.1) && gate.TryAdmit(1, SessionAdmission.Create(1, DesertCoopController.ContentRevision), 0.2),
                    "AdmissionGate rejected valid local revision");
                Require(gate.Begin(2, 0.3) && !gate.TryAdmit(2, SessionAdmission.Create(1, "wrong-rev"), 0.4),
                    "AdmissionGate accepted mismatched revision");
                _coopController.RegisterHostEnemy(new CoopTrackedEnemy { EnemyId = 9001, ArchetypeIndex = 0, Position = Vector3.Zero, Health = 100f });
                Require(!_coopController.TryValidateHitClaim(1, 9001, 50f, new Vector3(float.NaN, 0f, 0f), false, out _),
                    "DesertCoopController failed to reject NaN hit claim");
                Require(!_coopController.TryValidateHitClaim(1, 9001, 50f, new Vector3(29000f, 0f, 0f), false, out _),
                    "DesertCoopController failed to reject out-of-bounds (>18km) hit claim");
                _coopController.RemoveHostEnemy(9001, killed: false);

                // 4. DesertIslandLift / DesertIslandSlide
                if (_island != null)
                {
                    Require(_island.Lift != null && _island.Slide != null, "Island lift/slide missing");
                    _island.Slide.RequestDeploy();
                    _island.Tick(0.05f, 0f);
                    Require(_island.Slide.IsActive, "DesertIslandSlide did not activate on RequestDeploy");
                }

                // 5. ParkourMotor & 18km clamp
                Require(_player.Parkour != null && _player.Swim != null, "PlayerRig Parkour/Swim missing");
                Require(Mathf.IsEqualApprox(_player.WorldRadius, 18000f), $"Expected 18000m WorldRadius, got {_player.WorldRadius}");
                var synth = new SyntheticSeatInputSource(0);
                synth.SetState(new SeatInputState { SeatIndex = 0, Move = new Vector2(0f, 1f), SprintHeld = true, JumpPressed = true, RequestedWeaponSlot = -1, EquipmentIndex = -1 });
                SeatInputState sampled = synth.Sample(0.016f);
                Require(sampled.Move.Y > 0.5f && sampled.JumpPressed, "SyntheticSeatInputSource failed");

                // 6. VehicleBikeRig / PlaneRig
                Require(_vehicles.AllBikes.Count >= 1, "Starter bike Ruggine not spawned");
                if (_vehicles.Plane == null)
                    _vehicles.UnlockAndSpawnVehicle(DesertCatalog.PlaneBikeId, _coopController == null || !_coopController.UseCathedralOnSand);
                Require(_vehicles.Plane != null, "Libeccio PlaneRig failed to spawn on unlock");
                _vehicles.MountPlane();
                Require(_vehicles.IsFlyingPlane, "IsFlyingPlane false after MountPlane");
                _vehicles.DismountPlane(force: true);
                Require(!_vehicles.IsFlyingPlane, "DismountPlane failed");

                // on the sand the ground under the garage streams in on worker threads: wait for it
                Vector3 bay = _vehicles.AllBikes[0].GlobalPosition;
                for (int f = 0; f < 600 && _island == null && !_streamer.GroundReady(bay - new Vector3(8f, 0f, 8f), bay + new Vector3(8f, 0f, 8f)); f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                for (int f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

                _vehicles.MountBike(_vehicles.AllBikes[0]);
                Require(_vehicles.IsRidingBike, "IsRidingBike false after MountBike");
                _vehicles.AllBikes[0].MoveAndSlide();
                var ruggine = _vehicles.AllBikes[0];
                Require(ruggine.IsGrounded, $"Starter bike Ruggine IsGrounded false on deck (at {ruggine.GlobalPosition}, ground {_worldRouter.GetGroundHeight(ruggine.GlobalPosition.X, ruggine.GlobalPosition.Z):0.00}, " +
                    $"ready {_streamer.GroundReady(bay - new Vector3(8f, 0f, 8f), bay + new Vector3(8f, 0f, 8f))}, bay {bay}, vel {ruggine.Velocity})");
                _vehicles.DismountOrLeapBike();
                Require(!_vehicles.IsRidingBike && !_vehicles.IsInAnyVehicle, "DismountOrLeapBike failed");

                // 7. WeaponState / MagicState / SniperRig / EnemyRig
                _combat.Equip(0, full: true);
                Require(_combat.ConsecrateActiveWeapon(), "ConsecrateActiveWeapon failed");
                Require(_combat.IsConsecrated, "IsConsecrated false after consecration");
                _magic.State.Essence = MathF.Min(_magic.State.EssenceMax, _magic.State.Essence + 80f);
                bool boughtOuter = _magic.BuyNode(Grimoire.Book.Stregoneria, 0, _ => true);
                bool boughtSpell = boughtOuter && _magic.BuyNode(Grimoire.Book.Stregoneria, Grimoire.FirstInner, _ => true);
                Require(boughtSpell && _magic.SelectSpell(Grimoire.FirstInner), "MagicState buy/select failed");
                EnemyRig testEnemy = _enemies.SpawnEnemy("Monaco", new Vector3(50f, DesertWorld.Height(50f, 50f) + 1.5f, 50f), dormant: true);
                Require(testEnemy != null, "Failed to spawn test EnemyRig");
                testEnemy.TakeDamage(9999f, true, testEnemy.AimPoint, Vector3.Forward);
                Require(testEnemy.IsDead, "EnemyRig did not die from lethal damage");
                _enemies.ClearAll();

                // 8. DesertMode.Suspend / Resume via DesertDungeonController
                var dungeonSite = new Site
                {
                    cx = 2,
                    cz = 2,
                    x = 320f,
                    z = 320f,
                    padY = DesertWorld.Height(320f, 320f),
                    kind = SiteKind.Catacomba,
                    seed = 777
                };
                Require(DesertMode.Active && !DesertMode.Suspended, "DesertMode initial state invalid");
                bool entered = _dungeonController.EnterDungeon(dungeonSite, new Vector3(320f, dungeonSite.padY + 1f, 320f), 0f);
                Require(entered && _dungeonController.InDungeon && DesertMode.Suspended && !DesertMode.Active,
                    "DesertDungeonController.EnterDungeon did not suspend DesertMode");
                Require(!_worldRoot.Visible, "DesertWorldRoot was not hidden on EnterDungeon");
                for (int f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_skyRig.WorldEnvironment.Environment.BackgroundMode == Godot.Environment.BGMode.Color, "The sky shows in the catacombs");
                var below = _hudDataSource.Objective;
                Require(!below.ShowHomeArrow && below.HomeDistanceM == 0f, "A way home is shown in the catacombs");
                Vector2 screen = GetViewport().GetVisibleRect().Size;
                Require((_bigMap.Size - screen).Length() < 1f && (_pauseMenuHud.Size - screen).Length() < 1f,
                    $"Big map {_bigMap.Size} and pause menu {_pauseMenuHud.Size} do not cover the screen {screen}");

                // 9. The three levels: each opens after three waves, the last only when the boss has fallen
                int round = 0;
                for (int level = 1; level <= 3; level++)
                {
                    int waves = level < 3 ? 3 : 4;
                    if (level == 1) CheckDungeonWares();
                    if (level == 2)
                    {
                        Require(_dungeonController.Library != null, "No library on the second level");
                        _player.Teleport(_dungeonController.Library.Stands[0].GlobalPosition + new Vector3(0f, 0.25f, 0.5f));
                        Require(BuildNearestPrompt(out Action read).StartsWith("[F]") && read != null, "Dungeon books cannot be used");
                        _player.Teleport(_dungeonController.SpawnPosition);
                    }
                    for (int w = 1; w <= waves; w++)
                    {
                        Require(!_dungeonController.ExitUnlocked && !_dungeonController.AdvanceFloor(),
                            $"Level {level}: way on open before wave {w}");
                        _dungeonController.TickWaves(20f);
                        // Unity's counts: 16 + 4 a wave (20 at least), the procession 1.6 times that, the boss' escort half
                        int target = Math.Clamp(16 + ++round * 4, 20, 100);
                        if (w == 4) target = Math.Max(10, target / 2);
                        else if (round % 5 == 0) target = (int)MathF.Round(target * 1.6f);
                        var first = new List<EnemyRig>(_dungeonController.Wave);
                        Require(first.Count == 4 && _dungeonController.WaveTarget == target,
                            $"Level {level} wave {w}: {first.Count} born of {_dungeonController.WaveTarget}, expected 4 of {target}");
                        Require(first.Exists(e => e.IsBoss) == (w == 4 || round % 8 == 0), // the eighth wave brings the Cardinal
                            $"Level {level} wave {w}: boss on the wrong wave");
                        for (int f = 0; f < 30; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                        Require(first.TrueForAll(e => e.IsFlying || (e.GlobalPosition.Y > -0.5f && e.GlobalPosition.Y < 1.8f)),
                            $"Level {level} wave {w}: an enemy is not on the floor");
                        if (level == 1 && w == 1) await CheckDungeonPaths(first);

                        int born = 0, cleared = _dungeonController.CurrentRun.WavesCleared;
                        for (int guard = 0; guard < 200 && _dungeonController.CurrentRun.WavesCleared == cleared; guard++)
                        {
                            var alive = new List<EnemyRig>(_dungeonController.Wave);
                            Require(alive.Count <= _dungeonController.WaveCap, $"Level {level} wave {w}: more alive than the cap");
                            born += alive.Count;
                            foreach (var e in alive) e.TakeDamage(99999f);
                            _dungeonController.TickWaves(1f);
                        }
                        Require(born == target, $"Level {level} wave {w}: {born} enemies in all, expected {target}");
                        _playerHealth = _playerMaxHealth;
                    }
                    Require(_dungeonController.ExitUnlocked, $"Level {level}: way on still sealed after its waves");
                    Require(_dungeonController.AdvanceFloor(), $"Level {level}: could not leave");

                }
                Require(!_dungeonController.InDungeon && DesertMode.Active && !DesertMode.Suspended,
                    "Winning the dungeon did not resume DesertMode");
                Require(DesertMode.IsWon(dungeonSite), "The dungeon was not marked as won");
                Require(_worldRoot.Visible, "DesertWorldRoot was not restored on ExitDungeon");
                Require(_enemies.Enemies.Count == 0, "Dungeon enemies followed the player out");

                // Two kills at once are a Doppietta; equipment counts reach the HUD
                for (int f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _medals.Reset(); // the waves above left a chain of kills open
                var pair = new[] { 1.5f, 3f }.Select(x => _enemies.SpawnEnemy("Monaco", _player.GlobalPosition + new Vector3(x, 0f, 6f))).ToArray();
                foreach (var e in pair) e.TakeDamage(99999f);
                Require(_medals.Count == 1 && _gameHud.CurrentMedal == "DOPPIETTA", $"Two kills at once gave '{_gameHud.CurrentMedal}'");

                // Midnight: one announcement, with the new day's number
                _atmosphere.Clock.day++;
                for (int f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_gameHud.CurrentBanner == $"GIORNO {_atmosphere.Day}", $"Midnight announced '{_gameHud.CurrentBanner}' on day {_atmosphere.Day}");

                // The dungeon above was left onto ground never streamed: stand on loaded sand for the checks that follow
                var sand = new Vector3(230f, _worldRouter.GetGroundHeight(230f, -170f) + 0.3f, -170f);
                _player.Teleport(sand);
                for (int f = 0; f < 600 && !_streamer.GroundReady(sand - new Vector3(30f, 0f, 30f), sand + new Vector3(30f, 0f, 30f)); f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _player.Teleport(sand);
                for (int f = 0; f < 20; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Require(_player.IsOnFloor(), $"The player is not standing on the sand ({_player.GlobalPosition})");

                // The pause stops the world; it offers no expedition saving in the desert
                var walker = _enemies.SpawnEnemy("Monaco", _player.GlobalPosition + new Vector3(0f, 0f, 14f), dormant: false);
                for (int f = 0; f < 5; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                _menuController.SetPaused(true);
                Vector3 stoodAt = walker.GlobalPosition;
                float hourAt = _atmosphere.Clock.hour;
                for (int f = 0; f < 30; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Require(GetTree().Paused && walker.GlobalPosition.IsEqualApprox(stoodAt) && _atmosphere.Clock.hour == hourAt,
                    $"The pause did not stop the world ({stoodAt} -> {walker.GlobalPosition})");
                Require(_pauseMenuHud.FindChildren("*", "Button", true, false)
                        .Cast<Button>().Where(b => b.Text.Contains("spedizione") && b.IsVisibleInTree()).All(b => b.Text.StartsWith("Riprendi")),
                    "The pause still offers saving or loading the expedition");
                _menuController.SetPaused(false);
                for (int f = 0; f < 30; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Require(!GetTree().Paused && !walker.GlobalPosition.IsEqualApprox(stoodAt), "The world did not resume after the pause");

                // Enemies face the one they chase, walk with their clips, and the blow lands when the staff comes down
                var skeleton = (Skeleton3D)walker.FindChild("Skeleton3D", true, false);
                Vector3 eyeAt = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(skeleton.FindBone("occhio")).Origin;
                Vector3 chase = _player.GlobalPosition - walker.GlobalPosition;
                Require((eyeAt - walker.GlobalPosition).Dot(new Vector3(chase.X, 0f, chase.Z)) > 0f, "The monk turns its back on the one it chases");
                Require(((AnimationPlayer)walker.FindChild("AnimationPlayer", true, false)).CurrentAnimation.ToString().EndsWith("cammina"), "The walking monk is not animated");
                walker.TakeDamage(99999f);
                var striker = _enemies.SpawnEnemy("Monaco", _player.GlobalPosition + new Vector3(0f, 0f, 1.6f), dormant: false);
                int blows = 0;
                striker.OnAttackHit = _ => blows++;
                for (int f = 0; f < 10; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                int early = blows;
                for (int f = 0; f < 60; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Require(early == 0 && blows >= 1, $"The monk's blow should land after its windup (early {early}, later {blows})");
                striker.TakeDamage(99999f);
                var armed = _enemies.SpawnGunman(GunmanKind.Soldato, _player.GlobalPosition + new Vector3(0f, 0f, 45f), dormant: true);
                Require(armed.FindChild("muzzle", true, false) != null, "The gunman has no weapon in hand");
                armed.TakeDamage(99999f);
                // the bell takes whoever is within 22 m of the one who rang it, and no one further
                var within = _enemies.SpawnEnemy("Monaco", _player.GlobalPosition + new Vector3(0f, 0f, 15f), dormant: true);
                var beyond = _enemies.SpawnEnemy("Monaco", _player.GlobalPosition + new Vector3(0f, 0f, 34f), dormant: true);
                _enemies.SpawnPowerUp(3, _player.GlobalPosition);
                for (int f = 0; f < 40; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Require(within.IsDead && !beyond.IsDead, $"The bell did not stop at 22 m (15 m dead {within.IsDead}, 34 m dead {beyond.IsDead})");
                beyond.TakeDamage(99999f);
                await CheckBestiary();
                await CheckGarrisons();
                await CheckTorch();

                // Esc closes the big map instead of opening the pause
                _bigMap.Toggle();
                _menuController._UnhandledInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
                Require(!_bigMap.Visible && !_menuController.IsPaused, "Esc over the big map did not just close it");

                // Respawn puts the player back on the cathedral steps, wherever the island is
                _player.Teleport(_player.GlobalPosition + new Vector3(40f, 2f, 40f));
                _menuController.ExecuteRespawnAtSteps();
                Vector3 steps = _island != null && !_coopController.UseCathedralOnSand
                    ? _island.WorldOf(new Vector3(DesertIsland.SpawnX, 0.35f, DesertIsland.SpawnZ))
                    : _player.GlobalPosition;
                Require(_player.GlobalPosition.DistanceTo(steps) < 1f, $"Respawned at {_player.GlobalPosition}, steps at {steps}");

                // Settings reach the game
                var settings = _pauseMenuHud.Settings;
                settings.MasterVolume = 0.5f;
                settings.VerticalFov = 60f;
                _pauseMenuHud.OnSettingsChanged?.Invoke(settings);
                Require(Mathf.IsEqualApprox(AudioServer.GetBusVolumeDb(0), Mathf.LinearToDb(0.5f)) && _player.BaseFovDeg == 60f,
                    "Volume or field of view not applied");
                settings.MasterVolume = 1f;
                settings.VerticalFov = 70f;
                _pauseMenuHud.OnSettingsChanged?.Invoke(settings);

                // The Tower's Eye shows an enemy in front of the player
                _perks.ResetRun();
                Require(!TryTowerEye(), "The Eye opened without the perk");
                _perks.Add(PerkId.Occhio);
                var watched = _enemies.SpawnEnemy("Monaco", _player.GlobalPosition - _player.GlobalTransform.Basis.Z * 12f, dormant: true);
                Require(TryTowerEye() && !TryTowerEye(), "The Eye does not open once, then recharge");
                for (int f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_gameHud.EyeMarks.Count > 0, "The Eye marked no enemy");
                watched.TakeDamage(99999f);

                // Another character brings their own body, garage and a fresh run
                CharacterRecord original = _saveController.LocalCharacter;
                CharacterRecord second = _saveController.Characters.FirstOrDefault(c => c.name == "Prova Due")
                    ?? _saveController.CreateCharacter("Prova Due", "dottoressa", out _);
                Require(second != null, "Could not create a second test character");
                _combat.Equip(DesertCatalog.WeaponDefinitions.Length - 1);
                var bystander = _enemies.SpawnEnemy("Monaco", _player.GlobalPosition + new Vector3(0f, 0f, 12f), dormant: true);
                _atmosphere.Clock.day = 3;
                _saveController.SetLocalCharacter(second);
                for (int f = 0; f < 5; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Require(_player.BodyModelPath.EndsWith("dottoressa.fbx"), $"Body not changed: {_player.BodyModelPath}");
                Require(!IsInstanceValid(bystander) && _combat.Owns(Array.FindIndex(DesertCatalog.WeaponDefinitions, d => d.id == "p9_pieta")) &&
                        !_combat.Owns(DesertCatalog.WeaponDefinitions.Length - 1) && _atmosphere.Day == 1,
                    "The other character did not start a fresh run");
                _saveController.SetLocalCharacter(original);
                _saveController.DeleteCharacter(second);

                for (int f = 0; f < 30; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_facades.FarSkins > 0 && _facades.FarSkinsDone > 0, $"No far skins around the player ({_facades.FarSkinsDone}/{_facades.FarSkins})");

                var muzzle = _combat.ViewModel?.FindChild("muzzle", true, false) as Node3D;
                Require(muzzle != null && _player.Camera.ToLocal(muzzle.GlobalPosition).Z < -0.3f, "The weapon in hand does not point away from the player");
                bool textured = false;
                foreach (var node in _combat.ViewModel.FindChildren("*", "MeshInstance3D", true, false))
                    if (node is MeshInstance3D mi && mi.Mesh != null && mi.GetActiveMaterial(0) is StandardMaterial3D { AlbedoTexture: not null })
                        textured = true;
                Require(textured, "The weapon in hand has no texture");

                await CheckSoloPad();
                await CheckSplitScreen();

                GD.Print("AUTOTEST: PASS");
                GetTree().Quit(0);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"AUTOTEST: FAIL - {ex.Message}\n{ex.StackTrace}");
                GetTree().Quit(1);
            }
        }

        /// <summary>Every kind has a body whose head can be hit; the stone one barely chips; the plague bursts into a
        /// cloud; the Sentinel shoots; the Maschera whistles once.</summary>
        /// <summary>A catacomb near home: its floors are guarded and strewn with finds, whoever keeps them can go through the
        /// doors, its lord leaves a trophy once, and when the player leaves the guards go too.</summary>
        private async System.Threading.Tasks.Task CheckGarrisons()
        {
            Site place = null;
            for (int ring = 1; ring <= 40 && place == null; ring++)
                for (int cx = -ring; cx <= ring && place == null; cx++)
                    for (int cz = -ring; cz <= ring && place == null; cz++)
                    {
                        Site s = Math.Max(Math.Abs(cx), Math.Abs(cz)) == ring ? DesertWorld.SiteOf(cx, cz) : null;
                        if (s != null && s.IsStack && s.boss >= 0) place = s;
                    }
            Require(place != null, "No place with a lord within forty cells of home");

            long key = DesertSiteManager.Key(place);
            int beside = Math.Clamp(place.boss + (place.entrance > place.boss ? 1 : -1), 0, place.LevelCount - 1);
            Plan lair = place.levels[place.boss];
            Room hall = lair.rooms[1];
            var heart = new Vector2(hall.CenterX, hall.CenterZ);
            // the floor next to the lord's, in the room farthest from it
            Room far = place.levels[beside].rooms.OrderByDescending(r => new Vector2(r.CenterX, r.CenterZ).DistanceTo(heart)).First();
            var stand = new Vector3(far.CenterX, place.LevelY(beside) + 0.1f, far.CenterZ);
            Vector3 home = _player.GlobalPosition;
            string title = Rami.Tutti[DesertEnemyDirector.BranchOf(place)].bossTitolo;

            EnemyRig Lord() => _enemies.Enemies.FirstOrDefault(e => GodotObject.IsInstanceValid(e) && !e.IsDead && e.IsBoss && e.BossTitle == title);

            async System.Threading.Tasks.Task Hold(Vector3 at, Func<bool> until, int frames)
            {
                for (int f = 0; f < frames && !until(); f++)
                {
                    _player.Teleport(at);
                    _p1.Health = _p1.MaxHealth;
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                }
            }

            int trophies = 0;
            Action<int, Bundle> count = (_, _) => trophies++;
            _cathedralWorks.OnTrophy += count;
            _enemies.ClearAll();

            await Hold(stand, () => Lord() != null && _enemies.KeptAt(key).Guards >= 4, 900);
            var (guards, finds) = _enemies.KeptAt(key);
            Require(Lord() != null && guards >= 4 && finds >= 3, $"The place is not kept: lord {Lord() != null}, {guards} guards, {finds} finds");
            await Hold(stand, () => false, 20);

            var from = new Vector3(hall.CenterX, place.LevelY(place.boss) + 0.1f, hall.CenterZ);
            int rooms = 0, reached = 0;
            foreach (Room r in lair.rooms)
            {
                if (r == hall || r.noFloor || r.noCeil || r.IsLift || r.Open) continue;
                var to = new Vector3(r.CenterX, from.Y, r.CenterZ);
                Vector3[] path = NavigationServer3D.MapGetPath(_player.GetWorld3D().NavigationMap, from, to, true, DesertEnemyDirector.IndoorNavLayer);
                rooms++;
                if (path.Length > 1 && new Vector2(path[^1].X - to.X, path[^1].Z - to.Z).Length() < 2.5f && MathF.Abs(path[^1].Y - to.Y) < 1.5f) reached++;
            }
            Require(rooms > 0 && reached * 3 >= rooms * 2, $"The guards cannot go through the doors: {reached} rooms of {rooms} reached");

            Lord().TakeDamage(1e9f);
            await Hold(stand, () => trophies > 0, 60);
            Require(trophies == 1 && DesertMode.BossesDown.Contains(DesertMode.Pack(place, place.boss, 0)),
                $"The fallen lord left {trophies} trophies or was not remembered");

            _enemies.ClearAll();
            await Hold(stand, () => _enemies.KeptAt(key).Guards >= 4, 600);
            await Hold(stand, () => false, 20);
            Require(_enemies.KeptAt(key).Guards >= 4 && Lord() == null, $"After a sweep: {_enemies.KeptAt(key).Guards} guards, lord back {Lord() != null}");

            _player.Teleport(home);
            for (int f = 0; f < 900 && _enemies.KeptAt(key) != (0, 0); f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Require(_enemies.KeptAt(key) == (0, 0), $"Guards or finds linger after leaving: {_enemies.KeptAt(key)}");

            _cathedralWorks.OnTrophy -= count;
            DesertMode.BossesDown.Clear();
            DesertMode.Taken.Clear();
            _enemies.ClearAll();
            _p1.Health = _p1.MaxHealth;
            GD.Print($"AUTOTEST: a catacomb {Vector2.Zero.DistanceTo(new Vector2(place.x, place.z)):F0} m out: {guards} guards, {finds} finds, {reached}/{rooms} rooms reached, {title} fell once");
        }

        private async System.Threading.Tasks.Task CheckBestiary()
        {
            async System.Threading.Tasks.Task Physics(int frames)
            {
                for (int f = 0; f < frames; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            Vector3 Ahead(float metres, float above, float aside = 0f)
            {
                Vector3 p = _player.GlobalPosition + new Vector3(aside, 0f, metres);
                p.Y = _worldRouter.GetGroundHeight(p.X, p.Z) + above;
                return p;
            }

            _enemies.ClearAll();
            var shooter = new HitscanShooter();
            AddChild(shooter);
            bool head = false;
            shooter.OnHitDetailed = shot => head = shot.IsHeadshot;
            bool Shot(Vector3 from, Vector3 at)
            {
                head = false;
                int hits = shooter.ExecuteVolley(from, (at - from).Normalized(), from, Vector3.Right, Vector3.Up, 1, 0f, 0f, 20f,
                    1f, 2f, 20f, 20f, 1f, 0, 1f, Colors.White, 0.01f, 0, false, "none", _player.GetRid());
                Require(hits == 1, $"A test shot hit {hits} enemies");
                return head;
            }

            foreach (string name in new[] { "Monaco", "Abate", "Occhio", "Veglia", "Medusa", "Sentinella", "Portachiavi", "Flagellante",
                         "Appestato", "Statua", "Maschera", "Direttore", "Infermiere", "Primario", "Cardinale" })
            {
                bool flying = DesertBestiary.IsFlying(name);
                EnemyRig rig = _enemies.SpawnEnemy(name, Ahead(14f, flying ? 3f : 0.05f), dormant: true);
                await Physics(4);
                int meshes = rig.FindChildren("*", "MeshInstance3D", true, false).Count;
                Require(meshes > (DesertBestiary.Of(name).Build != null ? 4 : 0), $"{name} has no body to see ({meshes} meshes)");
                Vector3 skull = rig.HeadPoint;
                Vector3 front = new Vector3(0f, 0f, -2.5f);   // from the player's side
                Require(Shot(skull + front, skull), $"A shot at the head of {name} is not a headshot");
                if (!flying)
                {
                    Vector3 shin = rig.GlobalPosition + Vector3.Up * 0.35f;
                    Require(!Shot(shin + front, shin), $"A shot at the legs of {name} is a headshot");
                }
                _enemies.Despawn(rig);
            }
            shooter.QueueFree();

            EnemyRig statue = _enemies.SpawnEnemy("Statua", Ahead(14f, 0.05f), dormant: true);
            float health = statue.Health;
            statue.TakeDamage(100f, false, statue.AimPoint, Vector3.Forward);
            float shotTook = health - statue.Health;
            health = statue.Health;
            statue.TakeMelee(100f, statue.AimPoint, Vector3.Forward);
            Require(Mathf.IsEqualApprox(shotTook, 40f) && Mathf.IsEqualApprox(health - statue.Health, 15f),
                $"The statue took {shotTook} from a shot and {health - statue.Health} from a blade");
            _enemies.Despawn(statue);

            EnemyRig sick = _enemies.SpawnEnemy("Appestato", Ahead(14f, 0.05f), dormant: true);
            EnemyRig beside = _enemies.SpawnEnemy("Monaco", Ahead(14f, 0.05f, 1.5f), dormant: true);
            await Physics(4);
            health = beside.Health;
            sick.TakeDamage(99999f);
            Require(beside.IsDead || beside.Health < health, "The plague burst hurt nobody");
            Require(_enemies.GetChildren().OfType<DesertToxicCloud>().Any(), "The plague left no cloud");
            _enemies.ClearAll();

            EnemyRig sentinel = _enemies.SpawnEnemy("Sentinella", Ahead(10f, 2.5f), dormant: false);
            int volleys = 0;
            var launch = sentinel.OnBolts;
            sentinel.OnBolts = (r, from, at, count) => { volleys++; launch?.Invoke(r, from, at, count); };
            for (int f = 0; f < 480 && volleys == 0; f++) await Physics(1);
            Require(volleys > 0, "The Sentinel never fired");
            Require(_enemies.GetChildren().OfType<DesertBolt>().Any(), "The Sentinel's volley left no bolt");
            _enemies.ClearAll();

            EnemyRig usher = _enemies.SpawnEnemy("Maschera", Ahead(9f, 0.05f), dormant: false);
            int whistles = 0;
            var spotted = usher.OnSpotted;
            usher.OnSpotted = r => { whistles++; spotted?.Invoke(r); };
            // there may be a stone in the way (a standing slab hides you): it whistles once it has walked round it
            for (int f = 0; f < 360 && whistles == 0; f++) await Physics(1);
            await Physics(60);
            Require(whistles == 1, $"The Maschera whistled {whistles} times on catching sight of you");
            _enemies.ClearAll();
            await Physics(2);
            Require(!_enemies.GetChildren().OfType<DesertBolt>().Any() && !_enemies.GetChildren().OfType<DesertToxicCloud>().Any(),
                "Bolts or clouds survived the clearing");
        }

        private static void Require(bool cond, string message)
        {
            if (!cond) throw new InvalidOperationException(message);
        }

        // ------------------------------------------------------------------ Contract Bridges
        private sealed class DesertWorldServicesRouter : IDesertWorldServices
        {
            private readonly DesertCathedralWorks _cathedral;
            private readonly Func<DesertIslandSystem> _getIsland;
            private readonly Func<bool> _inDungeon;
            private readonly Func<bool> _hasIsland;
            private readonly Func<int> _points;
            private readonly Func<int, bool> _spend;
            private readonly Action<int> _give;
            /// <summary>Is the point on one of the other islands of the sky? Their ground is grass.</summary>
            public Func<Vector3, bool> OnSkyIsle;
            /// <summary>The floor under a point down in a dungeon.</summary>
            public Func<Vector3, DesertSurfaceKind?> DungeonStep;

            public DesertWorldServicesRouter(
                DesertCathedralWorks cathedral,
                Func<DesertIslandSystem> getIsland,
                Func<bool> inDungeon,
                Func<bool> hasIsland,
                Func<int> points,
                Func<int, bool> spend,
                Action<int> give)
            {
                _cathedral = cathedral;
                _getIsland = getIsland;
                _inDungeon = inDungeon;
                _hasIsland = hasIsland;
                _points = points;
                _spend = spend;
                _give = give;
            }

            public float GetGroundHeight(float x, float z) =>
                _inDungeon() ? 0f : _cathedral.GetGroundHeight(x, z);

            public float? GetWaterSurfaceY(Vector3 worldPos) =>
                _inDungeon() ? null : _cathedral.GetWaterSurfaceY(worldPos);

            public Biome GetBiomeAt(float x, float z) => _cathedral.GetBiomeAt(x, z);

            public DesertSurfaceKind GetSurfaceAt(Vector3 worldPos)
            {
                if (!_inDungeon() && OnSkyIsle?.Invoke(worldPos) == true) return DesertSurfaceKind.Meadow;
                if (_inDungeon()) return DungeonStep?.Invoke(worldPos) ?? DesertSurfaceKind.Stone;
                DesertIslandSystem isl = _getIsland();
                if (_hasIsland() && isl != null && isl.Carries(worldPos))
                    return isl.InSanctuary(worldPos) ? DesertSurfaceKind.Stone : DesertSurfaceKind.Wood;
                // indoors the floor of the room, not the sand the house stands on
                return DesertInteriors.StepInSite(worldPos) ?? _cathedral.GetSurfaceAt(worldPos);
            }

            public void KeepSandClear(Vector3 worldPos, float radius) => _cathedral.KeepSandClear(worldPos, radius);

            public bool IsInSanctuary(Vector3 worldPos)
            {
                if (_inDungeon()) return false;
                DesertIslandSystem isl = _getIsland();
                if (_hasIsland() && isl != null)
                    return isl.InSanctuary(worldPos);
                return _cathedral.IsInSanctuary(worldPos);
            }

            public int BankOboli => _cathedral.BankOboli;
            // the points of whoever is acting (player 1 when nobody in particular is)
            public int RunPoints => _points();
            public bool TrySpendPoints(int amount) => _spend(amount);
            public void AddPoints(int amount) => _give(amount);
            public void DepositOboli(int amount) => _cathedral.DepositOboli(amount);
            public void DepositResource(string resourceId, int amount) => _cathedral.DepositResource(resourceId, amount);
            public void RenewFloorAllowances() => _cathedral.RenewFloorAllowances();
            public void RecordBossDown(string bossId) => _cathedral.RecordBossDown(bossId);
            public bool IsBossDown(string bossId) => _cathedral.IsBossDown(bossId);
        }

        private sealed class DesertCombatBridgeImpl : IDesertCombatBridge
        {
            public event Action<DesertHitEvent> OnHitConfirmed;
            public event Action<DesertDamageEvent> OnPlayerDamaged;
            public event Action<string, Vector3, bool> OnRemoteEnemySync;

            public void ReportHitConfirmed(DesertHitEvent hit) => OnHitConfirmed?.Invoke(hit);
            public void ReportPlayerDamaged(DesertDamageEvent dmg) => OnPlayerDamaged?.Invoke(dmg);
            public void ReportEnemyState(string enemyId, Vector3 pos, bool dead) =>
                OnRemoteEnemySync?.Invoke(enemyId, pos, dead);
        }

        private sealed class DesertHudDataSourceImpl : IDesertHudDataSource
        {
            private readonly DesertBootstrap _b;
            private readonly Seat _s;
            private readonly List<Vector3> _companions = new(3);

            public DesertHudDataSourceImpl(DesertBootstrap b, Seat s)
            {
                _b = b;
                _s = s;
            }

            public DesertHudVitals Vitals => new(
                _s.Health,
                _s.MaxHealth,
                _s.Shield,
                _s.DamageTrail,
                _s.Stamina,
                _s.Dead,
                _b.Stands("organo") ? 100f : 50f);

            public DesertHudWeapon Weapon => _s.Combat != null
                ? _s.Combat.BuildHudWeapon()
                : new DesertHudWeapon(0, "p9_pieta", Edition.T("P9 Pieta"), 0, 15, 15, 60, false, 0f, 12f, false, "SEMI", false, -1, 0f, Edition.T("Acquasanta"), 2);

            public DesertHudMagic Magic => _s.Magic != null
                ? _s.Magic.BuildHudMagic()
                : new DesertHudMagic(100f, 100f, -1, "", 0f, -1, "", 0f, 0f, 0f);

            public DesertHudBoss Boss => _b._enemies != null
                ? _b._enemies.CurrentHudBoss
                : new DesertHudBoss(false, "", 0f, 1f);

            public DesertHudObjective Objective
            {
                get
                {
                    Vector3 p = _s.Rider.Position;
                    Biome biome = DesertBiomes.At(p.X, p.Z, _b.Seed).Dominant;
                    Vector3 homePos = _b._island != null && (_b._coopController == null || !_b._coopController.UseCathedralOnSand)
                        ? _b._island.WorldOf(new Vector3(DesertIsland.SpawnX, 0f, DesertIsland.SpawnZ))
                        : new Vector3(DesertIsland.SpawnX, 0f, DesertIsland.SpawnZ);

                    Vector2 toHome = new Vector2(homePos.X - p.X, homePos.Z - p.Z);
                    float dist = toHome.Length();
                    float yaw = _s.Rider.Yaw;
                    float homeAngle = -(Mathf.Atan2(toHome.X, -toHome.Y) + yaw); // clockwise on screen (the camera is mirrored)
                    bool below = _b._dungeonController != null && _b._dungeonController.InDungeon;
                    if (below) dist = 0f; // no way home to point at down there

                    string l1 = _b._dungeonController != null && _b._dungeonController.InDungeon
                        ? Edition.F($"Catacombe · Piano {_b._dungeonController.CurrentRun?.CurrentFloor ?? 1}/3")
                        : "";
                    string l2 = _b._dungeonController != null && _b._dungeonController.InDungeon
                        ? _b._dungeonController.ObjectiveText
                        : _s.Rider.IsFlyingPlane ? "Volo sul Libeccio" : _b.RouteText(_s.Rider.Position);

                    return new DesertHudObjective(
                        l1, l2,
                        _b._atmosphere != null ? _b._atmosphere.Day : 1,
                        _b._atmosphere != null ? _b._atmosphere.Hour : 8.5f,
                        DesertHudController.BiomeName(biome),
                        showHomeArrow: dist >= 90f,
                        homeAngleRad: homeAngle,
                        homeDistanceM: dist,
                        points: _b.PointsOf(_s),
                        oboli: _b._worldRouter != null ? _b._worldRouter.BankOboli : 0,
                        kills: _s.Kills);
                }
            }

            public Vector3 PlayerPosition => _s.Rider.Position;
            public float PlayerYawRad => _s.Rider.Yaw;
            public bool IsRidingBike => _s.Rider.IsRidingBike;
            public bool IsFlyingPlane => _s.Rider.IsFlyingPlane;
            public float VehicleSpeedMps => _s.Rider.SpeedMps;
            public float VehicleMaxSpeedMps => _s.Rider.MaxSpeedMps;
            public bool VehicleBoosting => _s.Rider.IsBoosting;
            public bool VehicleReversing => _s.Rider.IsReversing;
            public float AltitudeMeters => _s.Rider.AltitudeMeters;

            // the island's origin: the map card and the way home are laid out from it
            public Vector3 IslandPosition => _b._island != null
                ? _b._island.WorldOf(Vector3.Zero)
                : new Vector3(18f, 0f, 24f);

            public float IslandYawRad => _b._island != null ? _b._island.Rotation.Y : 0f;

            private readonly List<(Vector2, bool)> _sky = new();
            public IReadOnlyList<(Vector2 xz, bool taken)> SkyIslands
            {
                get
                {
                    _sky.Clear();
                    if (_b._skyIslands != null)
                        foreach (var isle in _b._skyIslands.Isles)
                            _sky.Add((new Vector2(isle.Plan.x, isle.Plan.z), DesertSkyIslandSystem.IsTaken(isle.Plan)));
                    return _sky;
                }
            }
            public IReadOnlyList<Vector3> ParkedBikePositions => _b._vehicles != null
                ? _b._vehicles.ParkedBikePositions
                : Array.Empty<Vector3>();

            public IReadOnlyList<Vector3> AwakeEnemyPositions
            {
                get
                {
                    _b._enemies?.GetAwakePositions(_b._awakeEnemiesScratch);
                    return _b._awakeEnemiesScratch;
                }
            }

            /// <summary>The other players, for the minimap and the map.</summary>
            public IReadOnlyList<Vector3> CompanionPositions
            {
                get
                {
                    _companions.Clear();
                    foreach (Seat other in _b._seats)
                        if (other != _s && !other.Dead) _companions.Add(other.Rider.Position);
                    return _companions;
                }
            }
        }
    }
}
