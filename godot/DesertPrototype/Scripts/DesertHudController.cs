using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using GodotKit;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>
    /// M6 Desert HUD & Map orchestrator: bridges IDesertHudDataSource, IDesertCombatBridge,
    /// IDesertAtmosphereState, and IDesertWorldServices to GameHud, SpeedometerHud, MinimapHud,
    /// BigMapHud, and DesertTileStreamer.
    /// </summary>
    public partial class DesertHudController : Node
    {
        private const float HomeShowFromMeters = 90f;
        private static readonly Color[] CompanionColors =
        {
            new Color(0.28f, 0.82f, 0.42f, 1f),
            new Color(0.26f, 0.72f, 0.94f, 1f),
            new Color(0.95f, 0.56f, 0.34f, 1f),
            new Color(0.96f, 0.80f, 0.30f, 1f)
        };

        private static readonly Color BikeCyan = new Color(0.30f, 0.80f, 0.82f, 1f);
        private static readonly Color HomeGold = new Color(1.0f, 0.80f, 0.42f, 1f);
        private static readonly Color EnemyRed = new Color(0.93f, 0.16f, 0.12f, 1f);

        public GameHud GameHud { get; private set; }
        public MinimapHud Minimap { get; private set; }
        public BigMapHud BigMap { get; private set; }
        public SpeedometerHud Speedometer { get; private set; }
        public DesertTileStreamer TileStreamer { get; private set; }

        public IDesertHudDataSource DataSource { get; private set; }
        public IDesertCombatBridge CombatBridge { get; private set; }
        public IDesertAtmosphereState Atmosphere { get; private set; }
        public IDesertWorldServices WorldServices { get; private set; }

        /// <summary>Split screen has one HUD per player: only the first renews the day's allowances.</summary>
        public bool RenewsAllowances { get; set; } = true;
        /// <summary>This player holds a pad: the HUD names the pad's buttons.</summary>
        public bool OnPad { get; set; }
        public bool CathedralOnSand { get; set; } = false;
        public bool IsInsideDungeon { get; set; } = false;
        public int DungeonsWonCount { get; set; } = 0;
        public int BossesDownCount { get; set; } = 0;
        public int MedalsCount { get; set; } = 0;
        public int CrosshairStyle { get; set; } = 0;
        public string ActiveVehicleName { get; set; } = "Ruggine";
        public float ActiveVehicleTopSpeedMps { get; set; } = 23f;
        public float ActiveVehicleBoostSpeedMps { get; set; } = 31f;

        private readonly List<MapMarker> _markers = new();
        private readonly List<Site> _siteScratch = new();
        private readonly List<HudScoreboardRow> _scoreRows = new();
        private readonly List<HudResourceEntry> _resourceEntries = new();
        private readonly List<HudPerkBadge> _perkBadges = new();

        private float _sessionSeconds = 0f;
        private int _shotsFired = 0;
        private int _shotsHit = 0;
        private int _headshots = 0;
        private int _deaths = 0;
        private int _lastKnownDay = -1;

        public void Initialize(
            GameHud gameHud,
            MinimapHud minimap,
            BigMapHud bigMap,
            SpeedometerHud speedo,
            IDesertHudDataSource dataSource,
            IDesertCombatBridge combatBridge,
            IDesertAtmosphereState atmosphere,
            IDesertWorldServices worldServices = null)
        {
            Unsubscribe();

            GameHud = gameHud;
            Minimap = minimap;
            BigMap = bigMap;
            Speedometer = speedo;
            DataSource = dataSource;
            CombatBridge = combatBridge;
            Atmosphere = atmosphere;
            WorldServices = worldServices;

            TileStreamer ??= new DesertTileStreamer(CathedralOnSand);

            if (Atmosphere != null)
            {
                _lastKnownDay = Atmosphere.Day;
            }
            if (CombatBridge != null)
            {
                CombatBridge.OnHitConfirmed += HandleHitConfirmed;
                CombatBridge.OnPlayerDamaged += HandlePlayerDamaged;
            }
        }

        public void RecordShotFired() => _shotsFired++;
        public void RecordDeath() => _deaths++;

        public (int fired, int hit) Accuracy => (_shotsFired, _shotsHit);

        /// <summary>A new session starts the Tab board from nothing.</summary>
        public void ResetStats()
        {
            _shotsFired = _shotsHit = _headshots = _deaths = 0;
            _sessionSeconds = 0f;
            BossesDownCount = MedalsCount = 0;
            _lastKnownDay = -1;   // the clock may start over: no midnight banner for that
        }

        public void SetPerks(IReadOnlyList<PerkId> perks)
        {
            _perkBadges.Clear();
            if (perks == null) return;
            for (int i = 0; i < perks.Count; i++)
            {
                PerkId p = perks[i];
                Color c = p switch
                {
                    PerkId.PelleDiPietra => new Color(0.55f, 0.58f, 0.62f),
                    PerkId.ManiSvelte => new Color(0.28f, 0.72f, 0.45f),
                    PerkId.DoppioColpo => new Color(0.86f, 0.54f, 0.18f),
                    PerkId.Rinascita => new Color(0.95f, 0.80f, 0.30f),
                    PerkId.PassiDiCenere => new Color(0.45f, 0.40f, 0.52f),
                    PerkId.Velo => new Color(0.34f, 0.62f, 0.88f),
                    PerkId.Occhio => new Color(0.30f, 0.90f, 0.78f),
                    _ => new Color(0.82f, 0.18f, 0.18f)
                };
                _perkBadges.Add(new HudPerkBadge(p.ToString(), c));
            }
            GameHud?.SetPerks(_perkBadges);
        }

        public void SetScoreboardOpen(bool open)
        {
            if (GameHud == null) return;
            if (!open)
            {
                GameHud.SetScoreboard(false, "", _scoreRows);
                return;
            }

            _scoreRows.Clear();
            DesertHudObjective obj = DataSource != null ? DataSource.Objective : default;
            float acc = _shotsFired > 0 ? 100f * _shotsHit / _shotsFired : 0f;
            int secs = Mathf.FloorToInt(_sessionSeconds);
            int hh = (int)obj.Hour % 24;
            int mm = (int)((obj.Hour - MathF.Floor(obj.Hour)) * 60f) % 60;
            string title = $"Il deserto · Giorno {Math.Max(1, obj.DayNumber)} · {hh:00}:{mm:00}";

            _scoreRows.Add(new HudScoreboardRow("Punti", obj.Points.ToString("N0", CultureInfo.InvariantCulture)));
            _scoreRows.Add(new HudScoreboardRow("Uccisioni", obj.Kills.ToString()));
            _scoreRows.Add(new HudScoreboardRow("Alla testa", $"{_headshots} ({(obj.Kills > 0 ? 100 * _headshots / obj.Kills : 0)}%)"));
            _scoreRows.Add(new HudScoreboardRow("Precisione", $"{acc:F0}% ({_shotsHit}/{_shotsFired})"));
            _scoreRows.Add(new HudScoreboardRow("Dungeon vinti", DungeonsWonCount.ToString()));
            _scoreRows.Add(new HudScoreboardRow("Boss abbattuti", BossesDownCount.ToString()));
            _scoreRows.Add(new HudScoreboardRow("Medaglie", MedalsCount.ToString()));
            _scoreRows.Add(new HudScoreboardRow("Morti", _deaths.ToString()));
            _scoreRows.Add(new HudScoreboardRow("Tempo", $"{secs / 60}:{secs % 60:00}"));
            GameHud.SetScoreboard(true, title, _scoreRows);
        }

        /// <summary>The followed cathedral work and what it still lacks ("" none).</summary>
        public System.Func<string> Project;
        /// <summary>The seconds left of the timed power-ups.</summary>
        public System.Func<string> Timers;

        public void SetResources(bool visible, string title, IReadOnlyList<(string name, int count, Color color)> rows)
        {
            _resourceEntries.Clear();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                    _resourceEntries.Add(new HudResourceEntry(rows[i].name, rows[i].count, rows[i].color));
            }
            GameHud?.SetResources(visible, title, _resourceEntries);
        }

        public override void _Process(double delta)
        {
            float dt = Mathf.Max(0f, (float)delta);
            _sessionSeconds += dt;
            Tick(dt);
        }

        public void Tick(float dt)
        {
            if (DataSource == null) return;

            DesertHudVitals vitals = DataSource.Vitals;
            DesertHudWeapon weapon = DataSource.Weapon;
            DesertHudMagic magic = DataSource.Magic;
            DesertHudBoss boss = DataSource.Boss;
            DesertHudObjective obj = DataSource.Objective;
            Vector3 playerPos = DataSource.PlayerPosition;
            float playerYaw = DataSource.PlayerYawRad;

            if (Atmosphere != null && Atmosphere.Day != _lastKnownDay)
            {
                bool first = _lastKnownDay < 0;
                _lastKnownDay = Atmosphere.Day;
                if (!first) HandleDayRollover(_lastKnownDay);
            }

            if (GameHud != null)
            {
                GameHud.SetVitals(vitals.Health, vitals.MaxHealth, vitals.Shield, vitals.MaxShield);
                GameHud.SetPointsAndKills(obj.Points, obj.Oboli, obj.Kills);

                Color wCol = GetGradeColor(weapon.Grade);
                GameHud.SetWeaponState(
                    weapon.WeaponName,
                    wCol,
                    weapon.Consecrated,
                    weapon.FireModeLabel,
                    weapon.Mag,
                    weapon.MagSize,
                    weapon.Reserve,
                    weapon.IsReloading,
                    weapon.ReloadProgress,
                    new HudSlotPip(true, weapon.Slot == 0, weapon.Consecrated && weapon.Slot == 0),
                    new HudSlotPip(true, weapon.Slot == 1, weapon.Consecrated && weapon.Slot == 1));

                float gapPx = Mathf.Clamp(weapon.CrosshairGap, 4f, 90f);
                bool shotgun = weapon.WeaponName != null && weapon.WeaponName.Contains("Pompa", StringComparison.OrdinalIgnoreCase);
                GameHud.SetCrosshair(gapPx, weapon.IsAds ? 1f : 0f, shotgun, CrosshairStyle);
                GameHud.SetEquipment(weapon.HolyWater, weapon.Lures, weapon.Mines, OnPad);

                float daylight = Atmosphere != null ? Atmosphere.Daylight : DesertClock.Evaluate(obj.Hour).daylight;
                HudChipKind chip = IsInsideDungeon
                    ? HudChipKind.Flame
                    : daylight >= 0.65f ? HudChipKind.Sun : daylight >= 0.20f ? HudChipKind.Dawn : HudChipKind.Moon;
                GameHud.SetChip(chip, IsInsideDungeon ? Edition.T("CATACOMBE") : "GIORNO", RomanNumeral(Math.Max(1, obj.DayNumber)), daylight);

                string line1 = string.IsNullOrEmpty(obj.Line1) ? BuildWhereLine1(playerPos, playerYaw, obj.Hour, obj.BiomeLabel) : obj.Line1;
                string line2 = obj.Line2 ?? "";
                string project = IsInsideDungeon ? "" : Project?.Invoke() ?? "";
                if (project.Length > 0) line2 = line2.Length > 0 ? line2 + "  ·  " + project : project;
                string timers = Timers?.Invoke() ?? "";
                // outdoors the key reminder gives way to them: the line has no room for both
                if (timers.Length > 0) line2 = IsInsideDungeon && line2.Length > 0 ? timers + "  ·  " + line2 : project.Length > 0 ? timers + "  ·  " + project : timers;
                GameHud.SetObjective(line1, line2);

                bool showHome = !vitals.IsDead && (obj.ShowHomeArrow || obj.HomeDistanceM >= HomeShowFromMeters);
                string homeLabel = BuildHomeLabel(playerPos, out float homeDist, out float homeAngle);
                if (obj.ShowHomeArrow)
                {
                    homeDist = obj.HomeDistanceM;
                    homeAngle = obj.HomeAngleRad;
                    homeLabel = $"{HomeName(playerPos)} · {FormatDistance(homeDist)}";
                }
                GameHud.SetHomeGuide(showHome && homeDist >= HomeShowFromMeters, homeAngle, homeLabel);

                GameHud.SetBoss(boss.Visible, boss.Name, boss.Health, boss.MaxHealth);

                bool showMagic = magic.SelectedSpellNode >= 0 || magic.SelectedInfusionNode >= 0 || magic.EssenceMax > 100f;
                string activeInfLabel = magic.CursedLeft > 0f
                    ? Edition.F($"ARMA MALEDETTA  {Mathf.CeilToInt(magic.CursedLeft)} s")
                    : magic.EssenzaLeft > 0f
                        ? Edition.F($"ESSENZA MALEDETTA  {Mathf.CeilToInt(magic.EssenzaLeft)} s")
                        : weapon.ActiveInfusionRemaining > 0f && weapon.ActiveInfusionNode >= Grimoire.FirstInner
                            ? $"{Grimoire.Arsenal[weapon.ActiveInfusionNode].name.ToUpperInvariant()}  {Mathf.CeilToInt(weapon.ActiveInfusionRemaining)} s"
                            : "";
                float activeInfFrac = magic.CursedLeft > 0f
                    ? Mathf.Clamp(magic.CursedLeft / MagicState.CursedTime, 0f, 1f)
                    : Mathf.Clamp(weapon.ActiveInfusionRemaining / MagicState.InfusionTime, 0f, 1f);
                GameHud.SetMagic(
                    showMagic,
                    magic.Essence,
                    magic.EssenceMax,
                    magic.SpellName,
                    magic.SpellCooldownFrac,
                    magic.InfusionName,
                    magic.InfusionCooldownFrac,
                    activeInfFrac,
                    activeInfLabel);
            }

            if (Speedometer != null)
            {
                bool riding = DataSource.IsRidingBike || DataSource.IsFlyingPlane;
                float kmh = Mathf.Abs(DataSource.VehicleSpeedMps) * 3.6f;
                float topKmh = (DataSource.IsFlyingPlane ? DesertFlight.TopSpeed : ActiveVehicleTopSpeedMps) * 3.6f;
                float boostKmh = Mathf.Max(topKmh + 8f, (DataSource.IsFlyingPlane ? DesertFlight.TopSpeed : MathF.Max(ActiveVehicleBoostSpeedMps, DataSource.VehicleMaxSpeedMps)) * 3.6f);
                string vName = DataSource.IsFlyingPlane ? "Libeccio" : ActiveVehicleName;
                if (GameHud != null) GameHud.ToastLift = riding && !vitals.IsDead ? 170f : 0f;   // clear of the dial
                Speedometer.UpdateVehicle(
                    riding && !vitals.IsDead,
                    kmh,
                    topKmh,
                    boostKmh,
                    DataSource.VehicleBoosting,
                    DataSource.VehicleReversing,
                    DataSource.IsFlyingPlane,
                    DataSource.AltitudeMeters,
                    vName);
            }

            UpdateMaps(playerPos, playerYaw, obj.Hour);
        }

        public DesertDungeonController Dungeon { get; set; }

        // what the maps show this frame, also for the register's map tab
        private Texture2D _mapTiles, _cardTex, _planTex;
        private Vector2 _mapSrc, _cardCentre, _cardSize, _planCentre, _planSize;
        private float _mapWindowPx = 256f, _mapRange = DesertMapGen.WindowSize, _cardAlpha, _mapYaw;
        private Color _mapTint = Colors.White;
        private Vector3 _mapPos;
        private (PryingEyes.Proc.Plan plan, int open) _planKey;
        private bool _wasUnderground;

        private static readonly Color SkyIsleBlue = new(0.56f, 0.66f, 1f), SkyIsleTaken = new(0.62f, 0.63f, 0.66f);
        private static readonly (Color, string)[] SandKey = KeyOfTheSand();

        private static (Color, string)[] KeyOfTheSand()
        {
            var key = new System.Collections.Generic.List<(Color, string)>
            {
                (new Color(0.85f, 0.14f, 0.10f), "Tu / Nemici"), (new Color(1.0f, 0.80f, 0.42f), Edition.T("Cattedrale / Corda")),
                (new Color(0.30f, 0.80f, 0.82f), "Moto / Garage"), (new Color(0.42f, 0.86f, 0.46f), "Compagni"),
                (new Color(0.62f, 0.07f, 0.06f), "Dungeon"), (new Color(0.97f, 0.93f, 0.80f), "Torre")
            };
            if (Edition.Pirate) key.Add((SkyIsleBlue, "Isole in cielo"));
            return key.ToArray();
        }
        private static readonly (Color, string)[] CatacombKey =
        {
            (new Color(0.85f, 0.14f, 0.10f), "Tu / Nemici"), (new Color(0.72f, 0.12f, 0.08f), "Porta chiusa"),
            (new Color(0.30f, 0.55f, 0.28f), "Via avanti")
        };

        private void UpdateMaps(Vector3 playerPos, float playerYaw, float hour)
        {
            bool underground = Dungeon != null && Dungeon.InDungeon && Dungeon.FloorPlan != null;
            if (underground != _wasUnderground)
            {
                _wasUnderground = underground;
                BigMap?.ResetView();
            }
            if (!underground && TileStreamer == null) return;

            _mapPos = playerPos;
            _mapYaw = playerYaw;
            _markers.Clear();
            if (underground) MapCatacombs(playerPos);
            else MapSand(playerPos, hour);

            if (Minimap != null) ApplyMapTo(Minimap);
            if (BigMap != null)
            {
                BigMap.WorldRange = underground ? MathF.Max(_planSize.X, _planSize.Y) * 1.08f : DesertMapGen.WindowSize;
                BigMap.CentreXZ = underground ? _planCentre : null;
                BigMap.Title = underground ? Edition.T("PIANTA DELLE CATACOMBE") : "CARTA DEL DESERTO";
                BigMap.Legend = underground ? CatacombKey : SandKey;
                BigMap.SetTileSource(_mapTiles, _mapSrc, _mapWindowPx, DesertTileStreamer.TexSize, _mapTint);
                BigMap.SetIslandCard(_cardTex, _cardCentre, _cardSize, _cardAlpha);
                if (!underground) HoldSkyIslandsAtTheEdge(playerPos, all: true);
                BigMap.UpdateData(playerPos, playerYaw, _markers);
            }
        }

        /// <summary>The same sheet as the corner minimap, on another view.</summary>
        public void ApplyMapTo(MinimapHud view)
        {
            view.WorldRange = _mapRange;
            view.SetTileSource(_mapTiles, _mapSrc, _mapWindowPx, DesertTileStreamer.TexSize, _mapTint);
            view.SetIslandCard(_cardTex, _cardCentre, _cardSize, _cardAlpha);
            view.SetMarkers(_markers);
            view.UpdatePlayer(_mapPos, _mapYaw);
        }

        private void MapCatacombs(Vector3 playerPos)
        {
            var plan = Dungeon.FloorPlan;
            int open = 0;
            foreach (var door in Dungeon.LockedDoors)
                if (door.Opened) open++;
            if (_planTex == null || _planKey != (plan, open))
            {
                _planKey = (plan, open);
                _planTex = DungeonMapPainter.Paint(plan, Dungeon.LockedDoors, out _planCentre, out _planSize);
            }
            _mapRange = 36f;
            _mapTiles = null;
            _mapTint = new Color(0.84f, 0.78f, 0.68f, 1f);
            (_cardTex, _cardCentre, _cardSize, _cardAlpha) = (_planTex, _planCentre, _planSize, 1f);

            AddEnemyMarkers(playerPos);
            if (Dungeon.ExitUnlocked)
            {
                Vector3 way = Dungeon.ExitDoorPosition;
                _markers.Add(new MapMarker(new Vector2(way.X, way.Z), HomeGold, 4.5f, MapMarkerShape.Diamond, 0f, clampToEdge: true));
            }
        }

        private void AddEnemyMarkers(Vector3 playerPos)
        {
            if (DataSource.AwakeEnemyPositions == null) return;
            const float enemyRangeSq = 90f * 90f;
            int shown = 0;
            for (int i = 0; i < DataSource.AwakeEnemyPositions.Count && shown < 48; i++)
            {
                Vector3 ep = DataSource.AwakeEnemyPositions[i];
                float dx = ep.X - playerPos.X;
                float dz = ep.Z - playerPos.Z;
                if (dx * dx + dz * dz > enemyRangeSq) continue;
                _markers.Add(new MapMarker(new Vector2(ep.X, ep.Z), EnemyRed, 3.0f, MapMarkerShape.Dot, 0f, clampToEdge: false));
                shown++;
            }
        }

        private void MapSand(Vector3 playerPos, float hour)
        {
            TileStreamer.Update(playerPos.X, playerPos.Z, CathedralOnSand);

            float daylight = Atmosphere != null ? Atmosphere.Daylight : DesertClock.Evaluate(hour).daylight;
            float daySmooth = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(daylight * 1.25f, 0f, 1f));
            Color paperTint = new Color(0.46f, 0.55f, 0.85f, 1f).Lerp(Colors.White, daySmooth);
            float groundY = WorldServices != null ? WorldServices.GetGroundHeight(playerPos.X, playerPos.Z) : DesertWorld.Height(playerPos.X, playerPos.Z);
            if (playerPos.Y < groundY - 3f) paperTint = new Color(paperTint.R * 0.55f, paperTint.G * 0.55f, paperTint.B * 0.55f, 1f);

            _mapRange = DesertMapGen.WindowSize;
            _mapTiles = TileStreamer.Texture;
            _mapSrc = DesertTileStreamer.WindowTopLeftPx(playerPos.X, playerPos.Z);
            _mapWindowPx = DesertMapGen.WindowSize / DesertMapGen.Mpp;
            _mapTint = paperTint;

            // Live island card
            (_cardTex, _cardCentre, _cardSize, _cardAlpha) = (null, Vector2.Zero, Vector2.Zero, 0f);
            if (!CathedralOnSand)
            {
                _cardTex = DesertMapPainter.GetOrBuildIslandCardTexture();
                Vector3 islOrigin = DataSource.IslandPosition;
                float cxLocal = (DesertMapGen.CardX0 + DesertMapGen.CardX1) * 0.5f;
                float czLocal = (DesertMapGen.CardZ0 + DesertMapGen.CardZ1) * 0.5f;
                _cardCentre = new Vector2(islOrigin.X + cxLocal, islOrigin.Z + czLocal);
                _cardSize = new Vector2(DesertMapGen.CardX1 - DesertMapGen.CardX0, DesertMapGen.CardZ1 - DesertMapGen.CardZ0);
                _cardAlpha = playerPos.Y >= DesertIsland.FloorY - 8f ? 1.0f : 0.72f;
            }

            // Markers
            Vector2 homeXZ = GetHomeXZ(playerPos);
            float homeDist = new Vector2(homeXZ.X - playerPos.X, homeXZ.Y - playerPos.Z).Length();
            if (homeDist > DesertMapGen.WindowSize * 0.5f - 14f)
            {
                float ang = Mathf.Atan2(playerPos.X - homeXZ.X, playerPos.Z - homeXZ.Y);
                _markers.Add(new MapMarker(homeXZ, HomeGold, 6.5f, MapMarkerShape.Arrow, ang, clampToEdge: true));
            }
            else if (!CathedralOnSand && playerPos.Y < DesertIsland.FloorY - 8f)
            {
                _markers.Add(new MapMarker(homeXZ, HomeGold, 4.5f, MapMarkerShape.Dot, 0f, clampToEdge: false));
            }

            if (DataSource.ParkedBikePositions != null)
            {
                for (int i = 0; i < DataSource.ParkedBikePositions.Count; i++)
                {
                    Vector3 bp = DataSource.ParkedBikePositions[i];
                    _markers.Add(new MapMarker(new Vector2(bp.X, bp.Z), BikeCyan, 4.2f, MapMarkerShape.Dot, 0f, clampToEdge: true));
                }
            }

            if (DataSource.CompanionPositions != null)
            {
                for (int i = 0; i < DataSource.CompanionPositions.Count; i++)
                {
                    Vector3 cp = DataSource.CompanionPositions[i];
                    Color cc = CompanionColors[i % CompanionColors.Length];
                    _markers.Add(new MapMarker(new Vector2(cp.X, cp.Z), cc, 4.0f, MapMarkerShape.Companion, 0f, clampToEdge: false));
                }
            }

            // the other islands of the sky
            _skyMarkers = _markers.Count;
            var sky = DataSource.SkyIslands;
            for (int i = 0; i < sky.Count; i++)
                _markers.Add(new MapMarker(sky[i].xz, sky[i].taken ? SkyIsleTaken : SkyIsleBlue, 5.2f, MapMarkerShape.Diamond, 0f, clampToEdge: false));
            HoldSkyIslandsAtTheEdge(playerPos, all: false);

            // buried treasure map X (Pirati dei Kalewi)
            if (GetTreasurePos?.Invoke() is { } tp)
                _markers.Add(new MapMarker(new Vector2(tp.X, tp.Z), new Color(1f, 0.25f, 0.16f), 6.2f, MapMarkerShape.Diamond, 0f, clampToEdge: true));

            AddEnemyMarkers(playerPos);
            // keep corner minimap aligned with ultrawide HUD frame inset
            Vector2 vp = GetViewport().GetVisibleRect().Size;
            float aspect = vp.Y > 1f ? vp.X / vp.Y : 16f / 9f;
            float inset = aspect > 1.85f ? MathF.Min((vp.X - vp.Y * (16f / 9f)) * 0.35f, 220f) : 0f;
            Minimap?.SetFrameInset(inset);
        }

        public Func<Vector3?> GetTreasurePos { get; set; }
        private int _skyMarkers;

        /// <summary>A sky island still to take is shown even from off the paper, held at its edge: on the corner map only
        /// the nearest, on the big sheet all of them.</summary>
        private void HoldSkyIslandsAtTheEdge(Vector3 from, bool all)
        {
            var sky = DataSource.SkyIslands;
            if (_skyMarkers + sky.Count > _markers.Count) return;
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < sky.Count; i++)
            {
                float d = sky[i].xz.DistanceSquaredTo(new Vector2(from.X, from.Z));
                if (!sky[i].taken && d < best) (best, nearest) = (d, i);
            }
            for (int i = 0; i < sky.Count; i++)
            {
                MapMarker m = _markers[_skyMarkers + i];
                _markers[_skyMarkers + i] = new MapMarker(m.WorldXZ, m.Color, m.Radius, m.Shape, 0f, clampToEdge: !sky[i].taken && (all || i == nearest));
            }
        }

        private void HandleDayRollover(int displayDay)
        {
            if (RenewsAllowances) WorldServices?.RenewFloorAllowances();
            GameHud?.ShowBanner($"GIORNO {displayDay}", Edition.T("Passata la mezzanotte: potenziamenti e rinascite tornano."));
        }

        private void HandleHitConfirmed(DesertHitEvent hit)
        {
            _shotsHit++;
            if (hit.IsHeadshot && hit.IsKill) _headshots++;
            GameHud?.TriggerHitmarker(hit.IsKill, hit.IsHeadshot);   // the score popup comes from the payment itself
        }

        private void HandlePlayerDamaged(DesertDamageEvent dmg)
        {
            if (DataSource == null)
            {
                GameHud?.TriggerDamageFlash(0f, directional: false);
                return;
            }
            Vector3 p = DataSource.PlayerPosition;
            Vector3 delta = dmg.AttackerWorldPos - p;
            delta.Y = 0f;
            if (delta.LengthSquared() < 0.01f)
            {
                GameHud?.TriggerDamageFlash(0f, directional: false);
                return;
            }
            float worldAngle = Mathf.Atan2(delta.X, -delta.Z);
            float relAngle = -(worldAngle + DataSource.PlayerYawRad); // clockwise on screen (the camera is mirrored)
            GameHud?.TriggerDamageFlash(relAngle, directional: true);
        }

        private string BuildWhereLine1(Vector3 p, float yawRad, float hour, string biomeLabel)
        {
            int hh = (int)hour % 24;
            int mm = (int)((hour - MathF.Floor(hour)) * 60f) % 60;
            string biome = string.IsNullOrEmpty(biomeLabel) ? BiomeName(DesertBiomes.At(p.X, p.Z, DesertWorld.Seed).Dominant) : biomeLabel;

            string land = biome == "Deserto" ? "" : $"  ·  {biome}"; // as in Unity: the biome only outside the sand
            SkyState sky = DesertClock.Evaluate(hour);
            string phase = sky.night > 0.5f ? "notte" : sky.twilight > 0.45f ? (hour < 12f ? "alba" : "tramonto") : "giorno";
            return $"{hh:00}:{mm:00}  ·  {phase}{land}{WhereText(p, yawRad, MaxWhere - land.Length)}";
        }

        /// <summary>How long the places part of the first line may be.</summary>
        private const int MaxWhere = 70;
        private static readonly string[] Where8 =
        {
            "davanti", "davanti a destra", "a destra", "dietro a destra", "dietro", "dietro a sinistra", "a sinistra", "davanti a sinistra"
        };

        /// <summary>The nearest place, the nearest dungeon still to be won (its gate once inside) and the way home, each with
        /// the side it is on for who is looking (Unity's WhereText).</summary>
        private string WhereText(Vector3 p, float yawRad, int room)
        {
            float lookX = -MathF.Sin(yawRad), lookZ = -MathF.Cos(yawRad);
            string Side(float x, float z)
            {
                int s = DesertWorld.Sector(x - p.X, z - p.Z, lookX, lookZ);
                return s < 0 ? "" : ", " + Where8[s];
            }
            static int Rounded(float m) => m < 300f ? Mathf.RoundToInt(m / 10f) * 10 : Mathf.RoundToInt(m / 50f) * 50;

            DesertWorld.SitesNearKnown(p.X, p.Z, 500f, _siteScratch);
            Site best = null, dungeon = null;
            float bestDist = float.MaxValue, dungeonDist = float.MaxValue;
            foreach (Site s in _siteScratch)
            {
                float dx = MathF.Max(MathF.Max(s.fx0 - p.X, p.X - s.fx1), 0f);
                float dz = MathF.Max(MathF.Max(s.fz0 - p.Z, p.Z - s.fz1), 0f);
                float d = MathF.Sqrt(dx * dx + dz * dz);
                if (d < bestDist) { bestDist = d; best = s; }
                if (s.IsDungeon && !DesertMode.IsWon(s) && d < dungeonDist) { dungeonDist = d; dungeon = s; }
            }
            string place = best == null ? ""
                : bestDist < 1f ? $"  ·  dentro {SiteKindName(best)}"
                : $"  ·  {SiteKindName(best)} a {Rounded(bestDist)} m{Side(best.CentreX, best.CentreZ)}";

            string other = "", gate = "";
            if (dungeon != null)
            {
                if (dungeon != best) other = $"  ·  dungeon a {Rounded(dungeonDist)} m{Side(dungeon.CentreX, dungeon.CentreZ)}";
                if (dungeonDist < 0.5f)
                {
                    Node3D near = null;
                    float nearDist = float.MaxValue;
                    foreach (Node n in GetTree().GetNodesInGroup(DungeonGateNode.Group))
                    {
                        if (n is not DungeonGateNode g || g.Site.CentreX != dungeon.CentreX || g.Site.CentreZ != dungeon.CentreZ) continue;
                        float d = new Vector2(g.GlobalPosition.X - p.X, g.GlobalPosition.Z - p.Z).Length();
                        if (d < nearDist) { nearDist = d; near = g; }
                    }
                    gate = near == null ? "  ·  il cancello è nella sala più grande"
                        : $"  ·  il cancello è {(nearDist < 6f ? "qui" : $"a {Rounded(nearDist)} m")}{Side(near.GlobalPosition.X, near.GlobalPosition.Z)}";
                }
            }

            string home = "";
            if (gate.Length == 0)
            {
                if (CathedralOnSand)
                {
                    float dc = DesertWorld.DistToCathedral(p.X, p.Z);
                    if (dc > 60f)
                    {
                        DesertWorld.CathedralCentre(out float cx, out float cz);
                        home = Edition.F($"  ·  cattedrale a {Rounded(dc)} m{Side(cx, cz)}");
                    }
                }
                else if (p.Y < DesertIsland.FloorY - 8f)
                {
                    // the way home is the rope that hangs from the island; far off, the golden arrow says it
                    Vector2 foot = GetHomeXZ(p);
                    float df = foot.DistanceTo(new Vector2(p.X, p.Z));
                    if (df < HomeShowFromMeters) home = df < 6f ? "  ·  la corda dell'isola è qui" : $"  ·  la corda dell'isola a {Rounded(df)} m{Side(foot.X, foot.Y)}";
                }
            }

            string all = place + other + gate + home;
            return other.Length > 0 && all.Length > room ? other + gate + home : all;
        }

        private string BuildHomeLabel(Vector3 p, out float distance, out float relAngleRad)
        {
            Vector2 home = GetHomeXZ(p);
            float dx = home.X - p.X;
            float dz = home.Y - p.Z;
            distance = CathedralOnSand ? DesertWorld.DistToCathedral(p.X, p.Z) : MathF.Sqrt(dx * dx + dz * dz);
            float targetAngle = Mathf.Atan2(dx, -dz);
            relAngleRad = -(targetAngle + (DataSource != null ? DataSource.PlayerYawRad : 0f));
            return $"{HomeName(p)}  ·  {FormatDistance(distance)}";
        }

        /// <summary>What the golden arrow leads to: from up high the island itself, from the sand the rope that hangs from it.</summary>
        private string HomeName(Vector3 p) =>
            CathedralOnSand ? Edition.T("cattedrale") : p.Y >= DesertIsland.FloorY - 8f ? "la tua isola" : "corda dell'isola";

        private Vector2 GetHomeXZ(Vector3 playerPos)
        {
            if (CathedralOnSand)
            {
                DesertWorld.CathedralCentre(out float cx, out float cz);
                return new Vector2(cx, cz);
            }
            Vector3 isl = DataSource != null ? DataSource.IslandPosition : Vector3.Zero;
            bool aboard = playerPos.Y >= DesertIsland.FloorY - 8f;
            return aboard
                ? new Vector2(isl.X + DesertIsland.PlateauCentreX, isl.Z + DesertIsland.PlateauCentreZ)
                : new Vector2(isl.X + DesertIsland.RopeX, isl.Z + DesertIsland.RopeZ);
        }

        /// <summary>The compass point of a place (the map has north at the top).</summary>
        public static string SectorDirection(Vector3 from, float toX, float toZ)
        {
            string[] points = { "nord", "nord-est", "est", "sud-est", "sud", "sud-ovest", "ovest", "nord-ovest" };
            float deg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toX - from.X, toZ - from.Z)), 360f);
            return points[Mathf.RoundToInt(deg / 45f) % 8];
        }

        public static string FormatDistance(float m)
        {
            if (m >= 1000f)
                return (MathF.Round(m / 100f) / 10f).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " km";
            int rounded = m < 300f ? Mathf.RoundToInt(m / 10f) * 10 : Mathf.RoundToInt(m / 50f) * 50;
            return $"{rounded} m";
        }


        public static string BiomeName(Biome b) => b switch
        {
            Biome.Forest => "Foresta",
            Biome.Ice => "Altopiano ghiacciato",
            Biome.Meadow => "Praterie collinari",
            _ => "Deserto"
        };

        private string SiteKindName(Site s) => s.kind switch
        {
            SiteKind.Casa => "una casa",
            SiteKind.Cappella => Edition.T("una cappella"),
            SiteKind.Locanda => "una locanda",
            SiteKind.Chiesa => Edition.T("una chiesa"),
            SiteKind.Albergo => "un albergo",
            SiteKind.Teatro => "un teatro",
            SiteKind.Sanatorio => "un sanatorio",
            SiteKind.Complesso => "un complesso",
            SiteKind.Torre => "una torre",
            SiteKind.Dungeon => DesertMode.IsWon(s) ? "un dungeon conquistato" : "un dungeon",
            _ => Edition.T("un mausoleo")
        };

        private static Color GetGradeColor(int grade) => grade switch
        {
            >= 4 => new Color(0.95f, 0.78f, 0.28f),
            3 => new Color(0.74f, 0.42f, 0.92f),
            2 => new Color(0.32f, 0.68f, 0.95f),
            _ => GameHud.Ink
        };

        private static string RomanNumeral(int n)
        {
            if (n <= 0) return "I";
            int[] v = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
            string[] s = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < v.Length; i++)
            {
                while (n >= v[i]) { sb.Append(s[i]); n -= v[i]; }
            }
            return sb.ToString();
        }

        private void Unsubscribe()
        {
            if (CombatBridge != null)
            {
                CombatBridge.OnHitConfirmed -= HandleHitConfirmed;
                CombatBridge.OnPlayerDamaged -= HandlePlayerDamaged;
            }
        }

        public override void _ExitTree()
        {
            Unsubscribe();
            TileStreamer?.Dispose();
            TileStreamer = null;
        }
    }
}
