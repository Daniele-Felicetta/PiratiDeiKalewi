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
        private DesertTreasureSystem _treasures;
        private List<PirateBounties.Bounty> _bounties = new();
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
        private DesertGround _ground;

        private readonly List<Vector3> _awakeEnemiesScratch = new(32);

        // Session & Vitals state
        private bool _hasDesertoFlag;
        private bool _hasMultiplayerFlag;
        private bool _hasNoIsolaFlag;
        private bool _hasAutotestFlag;
        private bool _hasDesertShotsFlag;
        private bool _hasHeadlessFlag;
        private bool _lowRamMode;
        private bool _isAutomated;
        private int _splitFlag;
        private bool _returnBellUsed;
        private bool _f3PressedPrev;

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
            // What moves on the physics step and nothing else (the enemies, the bolts) is drawn between its last two
            // steps, so it glides at any frame rate; the rest (players, rides, cameras) moves every frame and asks
            // for none: each such node turns it on for itself.
            GetTree().PhysicsInterpolation = true;
            GetTree().Root.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        }

        public override void _Ready()
        {
            AssetLoader.ModelDresser = DesertModelMaterials.Dress;
            ParseCommandLine();
            AssetLoader.PreferLowerDetail = _lowRamMode;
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
            _atmosphere.RegisterMaterial(_ground.RockMaterial, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_ground.FloraMaterial, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_ground.GlowMaterial, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_ground.LeafMaterial, AtmosphereMaterialRole.Prop);
            _atmosphere.RegisterMaterial(_ground.FrostLeafMaterial, AtmosphereMaterialRole.Prop);
            if (_islandMat is ShaderMaterial islandSh)
                _atmosphere.RegisterMaterial(islandSh, AtmosphereMaterialRole.Prop);

            // 6. M3 Terrain ChunkStreamer + LakeController + SiteManager + CathedralWorks + DungeonController
            float scatterReach = DesertScatterGen.TierRadius[DesertScatterGen.TierRadius.Length - 1] + DesertTerrainGen.ChunkSize;
            _streamer = new ChunkStreamer
            {
                Name = "TerrainStreamer",
                ChunkSize = DesertTerrainGen.ChunkSize,
                Lod0Radius = _lowRamMode ? 130f : 150f,
                Lod1Radius = _lowRamMode ? 280f : 380f,
                Lod2Radius = _lowRamMode ? 500f : 740f,
                ScatterRadius = _lowRamMode ? 380f : scatterReach,
                Lod0Step = 2f,
                Lod1Step = 4f,
                Lod2Step = 8f,
                MaxSpawnsPerFrame = _hasDesertShotsFlag ? 6 : 3,
                FlipWinding = true,
                ChunkMaterial = _terrainMat,
                BuildChunkData = DesertGround.BuildChunk,
                OnChunkScatter = _ground.SpawnScatter,
                OnChunkGone = _ground.RemoveScatter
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
            _cathedralWorks.GetMarketDiscount = () => CaptainDiscount;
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
                AssetLoader.ReleasePackedScenes();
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
            if (_perfSeats > 0) StartPerfProbe();

            if (_armShotsDir != null)
            {
                RunArmShotsAndQuit();
                return;
            }
            if (_menuShotsDir != null)
            {
                RunMenuShotsAndQuit();
                return;
            }
            if (_enemyShotsDir != null)
            {
                RunEnemyShotsAndQuit();
                return;
            }
            if (_shipShotsDir != null)
            {
                RunShipShotsAndQuit();
                return;
            }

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
                else if (a == "-armshots" && i + 1 < args.Count)
                    _armShotsDir = args[i + 1];
                else if (a == "-menushots" && i + 1 < args.Count)
                    _menuShotsDir = args[i + 1];
                else if (a == "-enemyshots" && i + 1 < args.Count)
                    _enemyShotsDir = args[i + 1];
                else if (a == "-shipshots" && i + 1 < args.Count)
                    _shipShotsDir = args[i + 1];
                else if (a == "--headless")
                    _hasHeadlessFlag = true;
                else if (a == "-lowram")
                    _lowRamMode = true;
                else ParsePerfArgument(args, i);
            }

            if (!_lowRamMode)
                _lowRamMode = IsLowRamMachine();

            if (DisplayServer.GetName() == "headless")
                _hasHeadlessFlag = true;

            _isAutomated = _hasAutotestFlag || _hasDesertShotsFlag || _hasHeadlessFlag || _perfSeats > 0 || _armShotsDir != null || _menuShotsDir != null
                || _enemyShotsDir != null || _shipShotsDir != null;
        }

        internal static bool IsLowRamMachine()
        {
            const long TenGiB = 10L * 1024 * 1024 * 1024;
            Godot.Collections.Dictionary mem = OS.GetMemoryInfo();
            if (mem.TryGetValue("physical", out Variant phys))
            {
                long bytes = phys.AsInt64();
                if (bytes > 0 && bytes <= TenGiB) return true;
            }
            return false;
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

            _ground = new DesertGround(_scatterRoot);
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
            _returnBellUsed = false;
            _enemies.OnEnemyArchetypeKilled = (kind, blast) =>
            {
                if (kind == Corsairs.Hauler) AdvanceBounty(PirateBounties.BountyKind.KillHaulers);
                else if (kind == Corsairs.Shark) AdvanceBounty(PirateBounties.BountyKind.KillSharks);
                else if (kind == Corsairs.Parrot || kind == "Cecchino") AdvanceBounty(PirateBounties.BountyKind.KillLookoutsOrSnipers);
                if (blast && kind != Corsairs.Keg) AdvanceBounty(PirateBounties.BountyKind.KegCollateral);
            };
            if (Edition.Pirate)
            {
                _bounties = PirateBounties.PickForRun(Seed, 3);
                if (_treasures == null || !IsInstanceValid(_treasures))
                {
                    _treasures = new DesertTreasureSystem
                    {
                        Name = "DesertTreasureSystem",
                        Enemies = _enemies,
                        OnTreasureDug = (doubloons, notoriety) =>
                        {
                            _cathedralWorks?.Bank.Deposit(Risorse.Oboli, doubloons);
                            GrantNotoriety(notoriety);
                            AdvanceBounty(PirateBounties.BountyKind.DigTreasure);
                        },
                        OnNotice = msg => ShowToast(msg)
                    };
                    _worldRoot.AddChild(_treasures);
                }
                _treasures.SpawnNear(SpawnPoint(0), Seed);
            }

            foreach (Seat s in _seats) s.Perks.ResetRun();
            _cathedralWorks.Library?.RenewNow();
            _cathedralWorks.CathedralMarket.Restock();
            ApplyCathedralBonuses();
            StartSession();
            foreach (Seat s in _seats)
            {
                s.Dead = s.Downed = s.SelfReviveUsed = false;
                s.Player.SetDowned(false);
                float traitShield = PirateTraits.Of(Facades.FacadeKit.SailKind).BonusShield;
                s.MaxShield = _playerMaxShield + traitShield;
                s.Health = s.MaxHealth;
                s.Shield = s.MaxShield;
                s.Player.Parkour.GrappleReachMult = PirateTraits.Of(Facades.FacadeKit.SailKind).GrappleReachMult;
                s.Combat.AllowKeyboardShortcuts = s.Index == 0;
                s.Combat.OnCutlassKillSustain = (hp, stam) =>
                {
                    s.Health = MathF.Min(s.MaxHealth, s.Health + hp);
                    s.Stamina = MathF.Min(100f, s.Stamina + stam);
                };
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
                        GetSkyIslands = () => _skyIslands,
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
        private readonly Godot.Collections.Array<Vector4> _casters = new()
        {
            default, default, default, default, default, default, default, default, default, default
        };
        private readonly Godot.Collections.Array<Vector2> _casterHalves = new()
        {
            default, default, default, default, default, default, default, default, default, default
        };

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
            {
                foreach (var isle in _skyIslands.Isles)
                {
                    if (isle is DesertSkyIslandSystem.SkyShip) continue;
                    if (n >= _casters.Count) break;
                    var plan = isle.Plan;
                    _casters[n] = new Vector4(plan.x, plan.floor, plan.z, DesertIsland.CornerRadius * plan.scale);
                    _casterHalves[n++] = new Vector2(plan.HalfX, plan.HalfZ);
                }
                Vector3 focus = GetCurrentFocusPosition();
                foreach (var ship in _skyIslands.Ships.OrderBy(s => s.GlobalPosition.DistanceSquaredTo(focus)))
                {
                    if (n >= _casters.Count) break;
                    if (!IsInstanceValid(ship)) continue;
                    Vector3 at = ship.GlobalPosition;
                    var plan = ship.Plan;
                    _casters[n] = new Vector4(at.X, ship.Deck, at.Z, DesertIsland.CornerRadius * plan.scale);
                    _casterHalves[n++] = new Vector2(plan.HalfX, plan.HalfZ);
                }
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
                    OnBanner = (seat, title, line) => SeatAt(seat).Hud?.ShowBanner(title, line),
                    GetPlayers = () => _playerList,
                    GetVehicles = () =>
                    {
                        var list = new List<Node3D>(_vehicles.AllBikes.Count + 1);
                        foreach (var b in _vehicles.AllBikes) if (IsInstanceValid(b)) list.Add(b);
                        if (_vehicles.Plane != null && IsInstanceValid(_vehicles.Plane)) list.Add(_vehicles.Plane);
                        return list;
                    },
                    HomeIsland = () => _island != null && IsInstanceValid(_island)
                        ? _island.GlobalPosition + new Vector3(DesertIsland.PlateauCentreX, DesertIsland.FloorY, DesertIsland.PlateauCentreZ)
                        : null,
                    GetSkyWeather = () => (_atmosphere?.Night ?? 0f, _atmosphere?.StormIntensity ?? 0f),
                    OnShipWon = ship =>
                    {
                        AdvanceBounty(PirateBounties.BountyKind.ConquerShip);
                        if (ship.IsFlagship && _saveController?.LocalCharacter != null)
                        {
                            PirateBounties.AddTrophy(_saveController.LocalCharacter);
                            GrantNotoriety(PirateEvents.FlagshipNotoriety);
                            _p1.Hud?.ShowBanner("AMMIRAGLIA ABBATTUTA!", $"Trofeo navale sbloccato! +{PirateEvents.FlagshipNotoriety} Notorietà.");
                        }
                    },
                    ShipsSail = !_isAutomated
                };
                _worldRoot.AddChild(_skyIslands);
                _skyIslands.Build(Seed, growth, _islandMat);
            }
            DesertSkyIslandSystem sky = _skyIslands;
            foreach (Seat s in _seats)
            {
                s.Player.OtherRopes = sky.Lines;
                // the columns of warm air beside the islands lift a wingsuit; underground there is no sky
                s.Player.Parkour.Updraft = p => _dungeonController?.InDungeon == true || !IsInstanceValid(sky) ? 0f : sky.Updraft(p);
                s.Player.Parkour.AllowDesertMoves = () => _dungeonController?.InDungeon != true;
            }
        }

        private float CaptainDiscount => Edition.Pirate && _saveController?.LocalCharacter != null
            ? PirateBounties.RankFor(PirateBounties.GetNotoriety(_saveController.LocalCharacter)).MarketDiscount
            : 0f;

        private string GrantNotoriety(int amount)
        {
            if (_saveController?.LocalCharacter == null) return "Capitano";
            int before = PirateBounties.GetNotoriety(_saveController.LocalCharacter);
            var oldRank = PirateBounties.RankFor(before);
            int after = PirateBounties.AddNotoriety(_saveController.LocalCharacter, amount);
            var newRank = PirateBounties.RankFor(after);
            _saveController.SaveNow();
            if (newRank.MinNotoriety > oldRank.MinNotoriety)
            {
                int pct = (int)MathF.Round(newRank.MarketDiscount * 100f);
                _p1.Hud?.ShowBanner($"NUOVO RANGO: {newRank.Title.ToUpperInvariant()}",
                    pct > 0 ? $"Sconto armeria e mercato sbloccato: -{pct}%!" : "La tua fama cresce tra le dune.");
            }
            return newRank.Title;
        }

        private void AdvanceBounty(PirateBounties.BountyKind kind, int delta = 1)
        {
            if (!Edition.Pirate || _bounties == null) return;
            for (int i = 0; i < _bounties.Count; i++)
            {
                PirateBounties.Bounty b = _bounties[i];
                if (b.Kind != kind || !b.Advance(delta)) continue;
                _cathedralWorks?.Bank.Deposit(Risorse.Oboli, b.Doubloons);
                string rank = GrantNotoriety(b.Notoriety);
                _p1.Hud?.ShowBanner($"TAGLIA COMPLETATA: {b.Title.ToUpperInvariant()}", $"+{b.Doubloons} dobloni · +{b.Notoriety} notorietà ({rank})");
            }
        }

        private void SpawnPlayerAtCathedralSteps()
        {
            _player.Teleport(SpawnPoint(0));
            _player.SetActive(true);
            if (_player.Camera != null) _player.Camera.Current = true;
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
            using var frameZone = FrameZones.Zone("DesertBootstrap.PhysicsProcess");
            if (_sharedSeatInput == null) return;
            float dt = (float)delta;
            PerfPads(beforePhysics: true);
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
                _treasures?.Tick(dt, GetCurrentFocusPosition());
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
            using var frameZone = FrameZones.Zone("DesertBootstrap");
            if (_sharedSeatInput == null) return;
            float dt = (float)delta;
            foreach (Seat s in _seats)
            {
                s.Input.Muted = IsSeatBusy(s) || s.Dead;
                s.Input.BeginRenderStep(dt);
            }

            TickPerfProbe(dt);
            if (!_isAutomated && !(_menuController != null && _menuController.IsPaused))
                HandleHotkeys();
            using (FrameZones.Zone("Bootstrap.ShareWorld")) ShareWorldWithOthers();

            Vector3 focusPos = GetCurrentFocusPosition();

            // Update streaming, atmosphere, island, lakes, wildlife & audio
            if (!_dungeonController.InDungeon)
            {
                using (FrameZones.Zone("Bootstrap.Streamer")) _streamer.UpdateAround(focusPos);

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

                using (FrameZones.Zone("Bootstrap.Wildlife")) _wildlife?.UpdateAround(focusPos, _atmosphere.Daylight, dt);

                _ground.TurnWindmills(_atmosphere.WindIntensity, dt);
            }
            else
            {
                _audioDirector?.SetIslandPosition(Vector3.Zero, 0f);
            }

            using (FrameZones.Zone("Bootstrap.Atmosphere")) _atmosphere.UpdateAround(focusPos, dt);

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
            using (FrameZones.Zone("Bootstrap.TickSeats")) foreach (Seat s in _seats) TickSeat(s, dt);
            using (FrameZones.Zone("Bootstrap.Companions")) UpdateCompanions();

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

            bool f3Down = Input.IsKeyPressed(Key.F3);
            if (f3Down && !_f3PressedPrev && _p1.Hud != null)
                _p1.Hud.ShowFps = !_p1.Hud.ShowFps;
            _f3PressedPrev = f3Down;

            // N hides and shows the corner map, as in Unity
            bool nDown = Input.IsKeyPressed(Key.N);
            if (nDown && !_nPressedPrev && _p1.Minimap != null)
                _p1.Minimap.Modulate = _p1.Minimap.Modulate.A > 0.5f ? Colors.Transparent : Colors.White;
            _nPressedPrev = nDown;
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
    }
}
