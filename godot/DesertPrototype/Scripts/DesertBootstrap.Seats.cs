using System;
using System.Collections.Generic;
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
    /// The players. One seat each: input, body, arms, vitals, points and screen. Alone there is only player 1; in split
    /// screen two to four share the world, the enemies and the cathedral, and each keeps their own health, weapons,
    /// perks, points, HUD and map. As in Unity, a player felled with others around goes down and can be picked up.
    /// </summary>
    public partial class DesertBootstrap
    {
        private const float BleedOutTime = 30f, ReviveTime = 3f, SelfReviveTime = 5f, ReviveRange = 1.8f, RespawnTime = 2.5f;
        private const float SpeedoLeft = -362f, SpeedoRight = -162f;

        private sealed class Seat
        {
            public Seat(int index) => Index = index;
            public readonly int Index;

            public CharacterRecord Record;   // players 2-4: their own character, null for a guest (player 1 is the local one)
            public string Name = "";
            public string Model = "";
            public bool OnPad;

            public SharedSeatInputSource Input;
            public PlayerRig Player;
            public HitscanShooter Shooter;
            public DesertCombatController Combat;
            public DesertMagicController Magic;
            public DesertCombatBridgeImpl Bridge;
            public VehicleRider Rider;
            public readonly PlayerPerks Perks = new();
            public Flashlight Torch;
            public readonly DesertMedals Medals = new();

            public float Health = 100f, MaxHealth = 100f, Shield = 50f, MaxShield = 50f;
            public float DamageTrail = 100f, DamageTrailHold, Stamina = 100f, SinceHurt = 100f;
            public bool Dead;
            public ulong GraceUntilMs;   // no damage for a moment after getting up
            public float Sedated;        // seconds left of an Infermiere's needle
            public float EyeCooldown;
            public int Kills, Headshots;
            public int Points;           // players 2-4 (player 1's are the cathedral's session points)

            // on the ground, and picking someone up (split screen)
            public bool Downed, SelfReviveUsed;
            public float BleedLeft, SelfHold, HelpedLeft, AloneFor, RisingProgress, ReviveHold, RespawnLeft;
            public Seat Reviving;

            public GameHud Hud;
            public MinimapHud Minimap;
            public BigMapHud BigMap;
            public SpeedometerHud Speedo;
            public DesertHudController HudController;
            public DesertHudDataSourceImpl Data;
            public bool ScoreHeld;

            public DesertSelectHub Register;   // players 2-4: theirs, made the first time it is opened
            public DesertWorkshopPanel Bench;  // a master's bench, while one is open
            public DesertWeatherVfx Weather;   // players 2-4: the dust and devils around them
            public bool CheatFlight, Invulnerable;
        }

        private readonly Seat _p1 = new(0);
        private readonly List<Seat> _seats = new(4);
        private Seat _actor;                  // whose purse and screen a purchase or an interaction belongs to
        private SplitView _split;
        private bool _splitLight = true;

        /// <summary>The lighter picture of a shared screen (Rules/View/SplitLook): two sun cascades, no shadow from the windows' lamps.</summary>
        private void ApplyViewLook()
        {
            bool light = PryingEyes.SplitLook.Light(_seats.Count, _splitLight);
            _atmosphere?.SetLightShadows(light);
            if (_ground != null) _ground.FarShadows = PryingEyes.SplitLook.FarSceneryShadows(light);
            DesertRoomLights.LightPicture = light;
            foreach (Node lamp in GetTree().GetNodesInGroup(DesertRoomLights.ShadowedLamps))
                if (lamp is Light3D window) window.ShadowEnabled = !light;
        }
        private int _selectHubAt;   // where player 1's register sits among the screens
        private JoypadSeats _pads;
        private Func<int, ISeatInputSource> _testSeatInput;

        private bool IsSplitScreen => _seats.Count > 1;
        private Seat Actor => _actor ?? _p1;
        private Seat SeatAt(int index) => index >= 0 && index < _seats.Count ? _seats[index] : _p1;

        // ------------------------------------------------------------------ player 1, as the single-player code knows it
        private PlayerRig _player => _p1.Player;
        private DesertCombatController _combat => _p1.Combat;
        private DesertMagicController _magic => _p1.Magic;
        private PlayerPerks _perks => _p1.Perks;
        private DesertCombatBridgeImpl _combatBridge => _p1.Bridge;
        private SharedSeatInputSource _sharedSeatInput => _p1.Input;
        private float _playerHealth { get => _p1.Health; set => _p1.Health = value; }
        private float _playerMaxHealth => _p1.MaxHealth;
        private float _playerShield { get => _p1.Shield; set => _p1.Shield = value; }
        private float _playerMaxShield => _p1.MaxShield;
        private float _damageTrail { get => _p1.DamageTrail; set => _p1.DamageTrail = value; }
        private bool _playerDead { get => _p1.Dead; set => _p1.Dead = value; }
        private ulong _graceUntilMs { get => _p1.GraceUntilMs; set => _p1.GraceUntilMs = value; }
        private int _kills => _p1.Kills;
        private GameHud _gameHud => _p1.Hud;
        private BigMapHud _bigMap => _p1.BigMap;
        private DesertHudController _hudController => _p1.HudController;
        private DesertHudDataSourceImpl _hudDataSource => _p1.Data;
        private DesertMedals _medals => _p1.Medals;

        private CharacterRecord RecordOf(Seat s) => s.Index == 0 ? _saveController?.LocalCharacter : s.Record;
        private string NameOf(Seat s) => RecordOf(s)?.name ?? (string.IsNullOrEmpty(s.Name) ? $"Giocatore {s.Index + 1}" : s.Name);
        private static string UseKey(Seat s) => s.OnPad ? "X" : "F";

        /// <summary>The hints a player reads follow the device in their hands.</summary>
        private void SetOnPad(Seat s, bool onPad)
        {
            s.OnPad = onPad;
            if (s.HudController != null) s.HudController.OnPad = onPad;
            if (s.BigMap != null) s.BigMap.Controls = onPad ? "Back: chiudi" : BigMapHud.MouseControls;
            RegisterOf(s)?.SetOnPad(onPad);
        }

        /// <summary>The same words for a player on a pad: X (held) in place of F.</summary>
        private static string ForSeat(Seat s, string text) => !s.OnPad || string.IsNullOrEmpty(text)
            ? text
            : text.Replace("F atterra e scendi   ·   tieni F: lanciati", "tieni X: atterra e scendi   ·   tienilo di più: lanciati")
                .Replace("F annulla   ·   tieni F: lanciati", "tieni X: annulla   ·   tienilo di più: lanciati")
                .Replace("(in volo, tienilo premuto per lanciarti)", "(in volo, tienilo di più per lanciarti)")
                .Replace("W/S gas-freno, A/D virata, Spazio sali, F atterra e scendi",
                    "levetta sinistra per gas, freno e virata, A per salire, tieni X per atterrare e scendere")
                .Replace("[F]", "[Tieni X]").Replace("Premi F", "Tieni X").Replace("[G]", "[croce a destra, a lungo]");

        // ------------------------------------------------------------------ points, messages
        private int PointsOf(Seat s) => s.Index == 0 ? _cathedralWorks.RunPoints : s.Points;

        private bool SpendPoints(Seat s, int amount)
        {
            if (s.Index == 0) return _cathedralWorks.TrySpendPoints(amount);
            if (amount <= 0) return true;
            if (s.Points < amount) return false;
            s.Points -= amount;
            return true;
        }

        private void GivePoints(Seat s, int amount)
        {
            if (s.Index == 0) _cathedralWorks.AddPoints(amount);
            else s.Points = Math.Max(0, s.Points + amount);
            if (amount > 0) s.Hud?.ShowScorePopup(amount);
        }

        private static void Toast(Seat s, string msg)
        {
            if (!string.IsNullOrEmpty(msg)) s.Hud?.ShowToast(msg);
        }

        private void ShowToast(string msg) => Toast(Actor, msg);

        private void ToastAll(string msg)
        {
            foreach (Seat s in _seats) Toast(s, msg);
        }

        private void BannerAll(string title, string body)
        {
            foreach (Seat s in _seats) s.Hud?.ShowBanner(title, body);
        }

        // ------------------------------------------------------------------ the register, one per player

        private DesertSelectHub RegisterOf(Seat s) => s.Index == 0 ? _selectHub : s.Register;
        private bool IsRegisterOpen(Seat s) => RegisterOf(s) is { IsOpen: true };

        /// <summary>A player's register: their points, spells, garage, view and cheats.</summary>
        private DesertSelectHub BuildRegister(Seat s) => new()
        {
            Name = s.Index == 0 ? "DesertSelectHub" : $"DesertSelectHub{s.Index + 1}",
            OwnsPadInput = s.Index == 0,
            DrivesMouse = s.Index == 0,
            IsCoopOnline = _coopController != null && _coopController.IsNetworkCoopActive,
            CathedralOnSand = _coopController != null && _coopController.UseCathedralOnSand,
            GetPoints = () => PointsOf(s),
            TrySpendPoints = amount => SpendPoints(s, amount),
            AddPoints = amount => GivePoints(s, amount),
            OwnedVehicles = () => s.Index == 0 ? _saveController.GetOwnedVehicleIds(0) : s.Rider.OwnedIds,
            GrantVehicle = id => s.Index == 0 ? _saveController.GrantVehicle(0, id) : _saveController.GrantVehicleTo(s.Record, id),
            SaveMagic = () => { if (RecordOf(s) is { } record) _saveController.SaveMagicState(record, s.Magic.State); },
            OnSelectWeapon = index => s.Combat.Equip(index, full: true),
            OnSelectBike = (name, modelPath, maxSpeed, boostSpeed) =>
            {
                if (s.Rider.Bike is { } bike)
                {
                    bike.DisplayName = name;
                    bike.MaxSpeed = maxSpeed;
                    bike.BoostSpeed = boostSpeed;
                    bike.SwapModel(modelPath);
                }
                s.HudController.ActiveVehicleName = name;
                s.HudController.ActiveVehicleTopSpeedMps = maxSpeed;
                s.HudController.ActiveVehicleBoostSpeedMps = boostSpeed;
                Toast(s, $"Bozzo Store: {name} pronta!");
            },
            OnPurchaseVehicleConfirmed = entry =>
            {
                _vehicles.UnlockAndSpawnVehicle(s.Rider, entry.Id);
                return true;
            },
            OnCameraSettingsChanged = camera =>
            {
                s.Player.BaseFovDeg = camera.VerticalFov;
                s.Player.ThirdPersonOffset = new Vector3(camera.ThirdShoulder, camera.ThirdHeight, camera.ThirdDistance);
                s.Player.SetThirdPerson(camera.ThirdPerson);
                s.Combat.MotionIntensity = camera.MotionIntensity;
                s.Player.MotionIntensity = camera.MotionIntensity;
                if (s.Index == 0)
                {
                    _rawSeatInput.MouseSensitivity = 0.0022f * camera.MouseSensitivity;
                    _rawSeatInput.InvertY = camera.InvertMouseY;
                }
                SetPadLook(s.Input.Inner, camera.PadSensitivity, camera.InvertPadY);
            },
            OnCheatMaterials = amount =>
            {
                GivePoints(s, Math.Max(5000, amount));
                foreach (var r in PryingEyes.Cattedrale.Risorse.Tutte)
                    if (PryingEyes.Cattedrale.Risorse.IsMaterial(r.id)) _cathedralWorks.DepositResource(r.id, amount);
                _worldRouter.DepositOboli(250);
                _saveController.SaveNow();
            },
            OnCheatToggleFlight = () =>
            {
                s.CheatFlight = !s.CheatFlight;
                s.Player.Flying = s.CheatFlight;
                return s.CheatFlight;
            },
            OnCheatToggleInvulnerable = () =>
            {
                s.Invulnerable = !s.Invulnerable;
                if (s.Invulnerable)
                {
                    s.Health = s.MaxHealth;
                    s.Shield = s.MaxShield;
                }
                return s.Invulnerable;
            },
            OnCheatFullHeal = () =>
            {
                s.Health = s.MaxHealth;
                s.Shield = s.MaxShield;
                s.Stamina = 100f;
            },
            OnCheatMaxAmmo = () => s.Combat.MaxAmmo()
        };

        /// <summary>Opens or closes a player's register. Alone it covers the screen; shared, only their own cell.</summary>
        private void ToggleRegister(Seat s)
        {
            if (!IsRegisterOpen(s) && s.BigMap != null && s.BigMap.Visible) s.BigMap.Toggle();
            if (s.Index > 0 && s.Register == null)
            {
                s.Register = BuildRegister(s);
                s.Register.CameraSettings.CopyFrom(_pauseMenuHud.Settings);
                _split.DesignCanvas(s.Index).AddChild(s.Register);
                s.Register.BindSystems(s.Magic.State, s.Register.CameraSettings, s.Data, _hudController.TileStreamer);
                s.Register.Hud = s.HudController;
            }
            DesertSelectHub register = RegisterOf(s);
            if (IsSplitScreen) register.FitInto(_split.DesignCanvas(s.Index).Size);
            register.SetOnPad(s.OnPad);
            register.Toggle();
            ApplyPausedUiState(_menuController != null && _menuController.IsPaused);
        }

        private Seat SeatOfDevice(int device)
        {
            foreach (Seat s in _seats)
                if (s.Input.Inner is JoypadSeatInputSource pad && pad.DeviceId == device) return s;
            return null;
        }

        /// <summary>Split screen: a pad's events go to its own player's register, never to another's.</summary>
        private bool RouteSeatPad(InputEvent @event)
        {
            if (@event is not (InputEventJoypadButton or InputEventJoypadMotion) || _menuController is { IsPaused: true }) return false;
            Seat s = SeatOfDevice(@event.Device);
            if (s?.Bench != null) return @event is InputEventJoypadButton && s.Bench.Handle(@event);
            if (s == null || !IsRegisterOpen(s)) return false;
            if (@event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B or JoyButton.Start }) ToggleRegister(s);
            else RegisterOf(s).PadInput(@event);
            return true;
        }

        // ------------------------------------------------------------------ building a player

        /// <summary>What a seat listens to from the start: hits, hurts, medals, perks and the rules on the ground.</summary>
        private void WireSeat(Seat s)
        {
            s.Bridge.OnHitConfirmed += hit => _audioDirector?.PlayHitConfirm(hit.IsKill);
            s.Bridge.OnPlayerDamaged += _ => _audioDirector?.PlayPlayerHurt();
            s.Medals.Awarded = (name, points) =>
            {
                GivePoints(s, points);
                s.Hud?.ShowMedal(name, points);
                if (s.HudController != null) s.HudController.MedalsCount = s.Medals.Count;
                _audioDirector?.PlayEvent("bell", s.Player.GlobalPosition, 0.45f, 1.7f);
            };
            s.Perks.Changed += full => OnPerksChanged(s, full);
            s.Input.Filter = state => s.Downed ? OnTheGround(state) : state;
        }

        /// <summary>Downed one crawls and shoots: no jump, run, knife, spells or gadgets.</summary>
        private static SeatInputState OnTheGround(SeatInputState state)
        {
            state.JumpHeld = state.JumpPressed = state.SprintHeld = state.CrouchHeld = state.CrouchPressed = false;
            state.MeleePressed = state.MagicPressed = state.InfusionPressed = false;
            state.CycleSpellPressed = state.CycleSealPressed = false;
            state.EquipmentIndex = -1;
            return state;
        }

        private void BuildSeatBody(Seat s)
        {
            s.Player = new PlayerRig
            {
                // Unity's horde pace: slow on purpose (PlayerController); wading slower still
                WalkSpeed = 3.9f,
                SprintSpeed = 5.9f,
                CrouchSpeed = 2.2f,
                JumpVelocity = 4.6f,
                Gravity = 17.5f,
                WadeSpeedMultiplier = 0.72f,
                Name = s.Index == 0 ? "Player" : $"Player{s.Index + 1}",
                InputSource = s.Input,
                BodyModelPath = s.Model,
                BodyFallbackMaterial = _woodMat,
                GetWaterSurfaceY = p => _worldRouter.GetWaterSurfaceY(p),
                SwimArm = SwimmerArm,
                Traction = () => TractionAt(s.Player.GlobalPosition),
                SprintBlocked = () => s.Combat != null && s.Combat.ActiveDef.zoom >= 3.9f && s.Combat.AdsBlend > 0.5f,   // the eye to a strong scope
                GetGroundHeight = (x, z) => _worldRouter.GetGroundHeight(x, z),
                IsBelowGroundPlace = DesertSiteManager.InCatacomb,
                IsExternalOverrideActive = () => s.Rider != null && s.Rider.IsInAnyVehicle,
                OnFootstep = (pos, sprinting) => _motionEvents.EmitFootstep(pos, _worldRouter.GetSurfaceAt(pos), sprinting, s.Player.Parkour.IsCrouching),
                OnLanded = (pos, impact) => _motionEvents.EmitLanded(pos, _worldRouter.GetSurfaceAt(pos), impact),
                OnSwimStroke = (pos, underwater) =>
                {
                    _motionEvents.EmitSwimStroke(pos, underwater);
                    if (!underwater) _lakeController.AddImpact(pos, 0.45f);
                },
                // the glide's wind and the cable's hum are one voice each: player 1's
                OnGlideChanged = (gliding, airspeed) => { if (s.Index == 0) _motionEvents.EmitGlideStateChanged(gliding, airspeed); },
                OnGrappleChanged = attached => { if (s.Index == 0) _motionEvents.EmitGrappleChanged(attached); },
                OnGrappleShot = () => _audioDirector?.PlayHookShot(s.Player.GlobalPosition + Vector3.Up * 1.3f),
                OnGrappleBit = point => _audioDirector?.PlayHookBite(point),
                OnSlideDust = (pos, _) => _motionEvents.EmitFootstep(pos, DesertSurfaceKind.Sand, true),
                OnBoundaryNotice = (title, body) =>
                {
                    Toast(s, body);
                    s.Hud?.ShowBanner(title, body);
                }
            };
            AddChild(s.Player);
            _playerList.Add(s.Player);
        }

        /// <summary>The first-person swimmer's arm from Rules/Desert/SwimStroke: sculling at rest, the crawl as the effort
        /// grows, the breaststroke under the water.</summary>
        private static (Vector3 wrist, Vector3 palm, Vector3 elbow) SwimmerArm(int arm, float phase, float effort, float under)
        {
            float armPhase = SwimStroke.ArmPhase(phase, arm);
            SwimArm top = PryingEyes.SwimArm.Lerp(SwimStroke.Tread(armPhase), SwimStroke.Crawl(armPhase), SwimStroke.Stroking(effort));
            SwimArm pose = PryingEyes.SwimArm.Lerp(top, SwimStroke.Pull(phase), Mathf.SmoothStep(0.35f, 0.75f, under));
            static Vector3 Of(SwimVec v) => new(v.Out, v.Up, v.Forward);
            return (Of(pose.Wrist), Of(pose.Palm), Of(pose.Elbow));
        }

        private void BuildSeatArms(Seat s)
        {
            string suffix = s.Index == 0 ? "" : (s.Index + 1).ToString();
            s.Shooter = new HitscanShooter
            {
                Name = "HitscanShooter" + suffix,
                Attacker = s.Index,
                ExternalControlled = true,
                GetCamera = () => s.Rider.IsInAnyVehicle ? null : s.Player.Camera
            };
            AddChild(s.Shooter);

            s.Magic = new DesertMagicController
            {
                Name = "DesertMagicController" + suffix,
                Attacker = s.Index,
                InputSource = s.Input,
                GetCamera = () => s.Player.Camera,
                GetPlayerPosition = () => s.Player.GlobalPosition,
                GetPlayerBody = () => s.Player,
                IsPlayerStill = () => s.Player.Velocity.LengthSquared() < 0.35f,
                CanUseOffHand = () => s.Combat == null || s.Combat.CanUseOffHand(),
                GetActiveWeaponSlot = () => s.Combat != null ? s.Combat.ActiveSlot : 0,
                GetPlayerHealth = () => s.Health,
                ApplyPlayerHealOrCost = delta =>
                {
                    if (s.Dead || s.Downed) return;
                    if (delta >= 0f) s.Health = MathF.Min(s.MaxHealth, s.Health + delta);
                    else s.Health = MathF.Max(1f, s.Health + delta);
                },
                RequestPlayerTeleport = target => s.Player.Teleport(target),
                RequestViewKick = (up, right, recover) => s.Combat?.KickView(up, right, recover),
                FindEnemiesInRadius = FindEnemiesNear,
                GetSnipers = () => _enemies != null ? _enemies.Snipers : Array.Empty<SniperRig>(),
                OnSpellHit = (at, dmg, killed) => s.Bridge?.ReportHitConfirmed(new DesertHitEvent(at, dmg, false, killed)),
                OnScreenFlash = (color, seconds, alpha) => s.Hud?.Flash(color, seconds, alpha),
                OnPlaySound = (id, pos, vol) => _audioDirector?.PlayEvent(id, pos, vol, 1f),
                OnToast = msg => Toast(s, msg),
                OnBanner = (title, body) => s.Hud?.ShowBanner(title, body),
                OnCastRecorded = _ => _saveController?.SaveMagicState(RecordOf(s), s.Magic.State)
            };
            AddChild(s.Magic);
            _saveController.RestoreMagicState(RecordOf(s), s.Magic.State);

            s.Combat = new DesertCombatController
            {
                Name = "DesertCombatController" + suffix,
                Attacker = s.Index,
                OnShotFired = () => s.HudController?.RecordShotFired(),
                OnBlastNearPlayers = (from, radius, self) => BlastPlayers(s, from, radius, self),
                InputSource = s.Input,
                Shooter = s.Shooter,
                Magic = s.Magic,
                Perks = s.Perks,
                OnHealPlayer = amt => s.Health = MathF.Min(s.MaxHealth, s.Health + amt),
                CombatBridge = s.Bridge,
                GetCamera = () => s.Rider.IsRidingBike ? s.Rider.Camera : s.Player.Camera,
                GetBike = () => s.Rider.IsRidingBike ? s.Rider.Bike : null,
                OnViewField = (aimed, scoped, aiming) => { s.Player.AdsFovDeg = aimed; s.Player.ScopedFovDeg = scoped; s.Player.AimOverride = aiming; },
                OnWeaponShown = id => s.Player.HoldInHands(id),
                IsThirdPerson = () => s.Rider.IsRidingBike ? s.Rider.Bike.IsThirdPerson : s.Player.IsThirdPerson,
                GetPlayerPosition = () => s.Player.GlobalPosition,
                GetPlayerVelocity = () => s.Player.Velocity,
                GetStepPhase = () => s.Player.BobPhase,
                IsPlayerAlive = () => !s.Dead,
                IsCrouching = () => s.Input.LastSample.CrouchHeld,
                IsGrounded = () => s.Player.IsOnFloor(),
                IsSprinting = () => !s.Rider.IsInAnyVehicle && s.Player.IsSprinting,
                IsRidingOrBusy = () => s.Rider.IsInAnyVehicle || IsSeatBusy(s),
                HandsBusy = () => s.Player.HandsBusy,
                GetEnemies = () => _enemies != null ? _enemies.Enemies : Array.Empty<EnemyRig>(),
                GetSnipers = () => _enemies != null ? _enemies.Snipers : Array.Empty<SniperRig>(),
                OnPlaySound = (id, pos, vol, pitch) => _audioDirector?.PlayEvent(id, pos, vol, pitch),
                OnToast = msg => Toast(s, msg)
            };
            AddChild(s.Combat);
            s.Player.ViewKick = () => (s.Combat.RecoilPitchDeg, s.Combat.RecoilYawDeg);
            s.Player.AimBlend = () => s.Combat.AdsBlend;
            s.Combat.Equip(0, full: true);
            OwnHandsLayer(s);
            BuildSeatTorch(s);
        }

        /// <summary>Unity's glacier: where the ice lies bare underfoot the feet hold less (never indoors or up on a floor).</summary>
        private float TractionAt(Vector3 p)
        {
            if (_dungeonController.InDungeon) return 1f;
            BiomeMix biome = DesertBiomes.At(p.X, p.Z, DesertWorld.Seed);
            if (biome.Ice < 0.42f || MathF.Abs(p.Y - DesertWorld.Height(p.X, p.Z)) > 0.6f) return 1f;
            float slick = DesertBiomes.IceSheet(p.X, p.Z, DesertWorld.Seed, biome);
            return slick > 0.38f ? Mathf.Lerp(1f, 0.29f, Mathf.Clamp((slick - 0.38f) / 0.52f, 0f, 1f)) : 1f;
        }

        private float WorksDamage(EnemyRig e) =>
            (Stands("forgia") ? 1.15f : 1f) * (e.IsBoss && Stands("vetrata_cardinale") ? 1.25f : 1f) * _cathedralWorks.BoonDamage;

        private DesertTarget TargetFor(Seat s) => new()
        {
            Seat = s.Index,
            Position = () => s.Rider.Position,
            Forward = () => -s.Player.GlobalTransform.Basis.Z,
            Velocity = () => s.Player.Velocity,
            Standing = () => !s.Dead && !s.Downed,
            Hurt = (dmg, from, _) => ApplyDamage(s, dmg, from, "Nemico"),
            Sedate = seconds => SedateSeat(s, seconds),
            Yank = (velocity, seconds) =>
            {
                if (s.Dead || s.Downed || s.Invulnerable || s.Rider.IsInAnyVehicle || Time.GetTicksMsec() < s.GraceUntilMs) return;
                s.Player.Yank(velocity, seconds);
            },
            Height = () => s.Player.BodyHeight,
            Body = h => s.Rider.IsInAnyVehicle ? s.Rider.Position + Vector3.Up * h : s.Player.LeanedPoint(h),
            ShowsLight = () => s.Torch?.On == true || s.Rider.IsInAnyVehicle || s.Combat?.ShotShows == true,
            Combat = () => s.Combat
        };

        private void SedateSeat(Seat s, float seconds)
        {
            if (s.Dead || s.Downed || s.Invulnerable || Time.GetTicksMsec() < s.GraceUntilMs) return;
            if (s.Sedated <= 0f) s.Hud?.ShowToast("Il sedativo ti appesantisce le gambe.");
            s.Sedated = MathF.Max(s.Sedated, seconds);
        }

        // ------------------------------------------------------------------ split screen on and off

        /// <summary>Two to four players on one screen, from a fresh expedition. Players 2-4 play on pads; player 1 on
        /// keyboard and mouse, or on a pad too.</summary>
        private void StartSplitScreen(int count, bool p1Pad)
        {
            if (_dungeonController.InDungeon) _dungeonController.ExitDungeon(won: false);
            EndSplitScreen();
            count = Math.Clamp(count, 2, 4);
            SyncCharacterProgress();
            _selectHub?.SetOpen(false);
            if (_bigMap != null && _bigMap.Visible) _bigMap.Toggle();
            _selectHubAt = _selectHub.GetIndex();

            var wantsPad = new bool[count];
            for (int i = 0; i < count; i++) wantsPad[i] = i > 0 || p1Pad;
            _pads = new JoypadSeats(wantsPad);
            _p1.OnPad = p1Pad;
            _p1.Input.Inner = SeatDevice(0, p1Pad);
            _p1.Player.KeyboardExtras = !p1Pad;

            var cast = SplitCast(count);
            for (int i = 1; i < count; i++) JoinSeat(i, cast[i]);

            StartViews();
            StartSeatHuds();
            StartSeatAir();
            _selectHub.Reparent(_split.DesignCanvas(0), keepGlobalTransform: false);
            _selectHub.OwnsPadInput = false;
            EjectAll();
            RebuildCathedralOrIslandLayout();
            NewRun();
            ApplySettings(_pauseMenuHud.Settings);   // last: it also reaches the bikes just parked
        }

        private ISeatInputSource SeatDevice(int seat, bool pad) =>
            _testSeatInput != null ? _testSeatInput(seat)
            : pad ? new JoypadSeatInputSource(seat, () => _pads.DeviceOf(seat))
            : _rawSeatInput;

        /// <summary>Player 1 is the local character; the others take the other characters on file, then guests.</summary>
        private (CharacterRecord record, string name, string model)[] SplitCast(int count)
        {
            var cast = new (CharacterRecord record, string name, string model)[count];
            CharacterRecord local = _saveController.LocalCharacter;
            cast[0] = (local, local?.name ?? "Giocatore 1", SurvivorModelOf(local));
            var used = new HashSet<string> { cast[0].model };
            List<CharacterRecord> others = _saveController.Characters.Where(c => c != local).ToList();
            for (int i = 1; i < count; i++)
            {
                if (i - 1 < others.Count)
                    cast[i] = (others[i - 1], others[i - 1].name, SurvivorModelOf(others[i - 1]));
                else
                    cast[i] = (null, $"Giocatore {i + 1}",
                        DesertCatalog.Survivors.Select(x => x.ModelPath).FirstOrDefault(m => !used.Contains(m))
                        ?? DesertCatalog.Survivors[i % DesertCatalog.Survivors.Length].ModelPath);
                used.Add(cast[i].model);
            }
            return cast;
        }

        private void JoinSeat(int index, (CharacterRecord record, string name, string model) who)
        {
            var s = new Seat(index) { Record = who.record, Name = who.name, Model = who.model, OnPad = true, Bridge = new DesertCombatBridgeImpl() };
            s.Input = new SharedSeatInputSource(SeatDevice(index, pad: true));
            _seats.Add(s);
            WireSeat(s);
            BuildSeatBody(s);
            s.Player.KeyboardExtras = false;
            s.Rider = _vehicles.AddRider(s.Player, s.Record != null ? DesertSaveController.OwnedVehiclesOf(s.Record) : Array.Empty<string>());
            s.Rider.Hurt = (dmg, from) => ApplyDamage(s, dmg, from, "Impatto veicolo");
            s.Rider.Notice = msg => Toast(s, ForSeat(s, msg));
            s.Rider.BoundaryNotice = s.Player.OnBoundaryNotice;
            BuildSeatArms(s);
            s.Combat.OnKnifeBlow = _enemies.MarkKnifeKill;
            s.Combat.WorksDamage = WorksDamage;
            _enemies.Party.Add(TargetFor(s));
        }

        /// <summary>A cell per player, each drawing its own hands and the others' bodies.</summary>
        private void StartViews()
        {
            var sources = new List<Func<Camera3D>>(_seats.Count);
            foreach (Seat seat in _seats)
            {
                Seat s = seat;
                sources.Add(() => s.Rider.Camera);
            }
            _split.CullMaskOf = i => RenderLayers.CullMask(i, _seats.Count, SeenFromOutside(_seats[i]));
            _split.Start(sources);
            ApplyViewLook();
            foreach (Seat seat in _seats)
            {
                Seat s = seat;
                s.Player.ViewAspect = () =>
                {
                    Rect2 cell = _split.CellRect(s.Index);
                    return cell.Size.Y > 1f ? cell.Size.X / cell.Size.Y : 16f / 9f;
                };
                s.Player.SetRenderLayers(RenderLayers.View(s.Index), RenderLayers.Body(s.Index));
                s.Rider.ViewLayers = RenderLayers.View(s.Index);
                s.Rider.BodyLayers = RenderLayers.Body(s.Index);
                s.Combat.ViewLayers = RenderLayers.View(s.Index);
                s.Magic.ViewLayers = RenderLayers.View(s.Index);
                s.Combat.ScopeHost = _split.Overlay(s.Index);
            }
        }

        /// <summary>Each player has their own dust, snow, plumes and dust devils, seen by their camera alone.</summary>
        private void StartSeatAir()
        {
            _weatherVfx.ShowAirTo(RenderLayers.View(0));
            foreach (Seat seat in _seats)
            {
                Seat s = seat;
                if (s.Index == 0) continue;
                s.Weather = new DesertWeatherVfx
                {
                    Name = $"DesertWeatherVfx{s.Index + 1}",
                    AirOnly = true,
                    Seed = 20261119 + s.Index,
                    Atmosphere = _atmosphere,
                    World = _worldRouter,
                    GetFocusPosition = () => s.Rider.Position,
                    GetFocusForward = () => -s.Player.GlobalTransform.Basis.Z,
                    IsIndoor = () => _atmosphere.CheckRoofOver(s.Rider.Position + Vector3.Up * 1.6f)
                };
                _worldRoot.AddChild(s.Weather);
                s.Weather.ShowAirTo(RenderLayers.View(s.Index));
            }
        }

        private bool SeenFromOutside(Seat s) =>
            s.Rider.IsFlyingPlane ? _vehicles.Plane.IsThirdPerson
            : s.Rider.IsRidingBike ? s.Rider.Bike.IsThirdPerson
            : s.Player.IsThirdPerson;

        private static Control[] HudNodes(Seat s) => new Control[] { s.Hud, s.Minimap, s.BigMap, s.Speedo };

        /// <summary>Player 1's HUD moves into the first cell; the others get their own, each with their map.</summary>
        private void StartSeatHuds()
        {
            foreach (Control c in HudNodes(_p1)) c.Reparent(_split.DesignCanvas(0), keepGlobalTransform: false);
            for (int i = 1; i < _seats.Count; i++) BuildSeatHud(_seats[i], _split.DesignCanvas(i));
            foreach (Seat s in _seats)
            {
                s.Hud.FrameAspect = float.MaxValue;   // a wide cell is not an ultrawide monitor: corners are corners
                SetOnPad(s, s.OnPad);
                // centred at the bottom of the cell, where the dial does not cover the vitals
                s.Speedo.OffsetLeft = -100f;
                s.Speedo.OffsetRight = 100f;
            }
        }

        private void BuildSeatHud(Seat s, Control canvas)
        {
            s.Hud = new GameHud { Name = $"GameHud{s.Index + 1}" };
            canvas.AddChild(s.Hud);
            s.Minimap = new MinimapHud { Name = $"Minimap{s.Index + 1}", MouseFilter = Control.MouseFilterEnum.Ignore };
            canvas.AddChild(s.Minimap);
            s.BigMap = new BigMapHud { Name = $"BigMap{s.Index + 1}" };
            canvas.AddChild(s.BigMap);
            s.BigMap.MouseFilter = Control.MouseFilterEnum.Ignore;   // the mouse is player 1's
            s.Speedo = new SpeedometerHud { Name = $"Speedometer{s.Index + 1}" };
            canvas.AddChild(s.Speedo);

            s.Data = new DesertHudDataSourceImpl(this, s);
            s.HudController = new DesertHudController
            {
                Name = $"DesertHudController{s.Index + 1}",
                CathedralOnSand = _coopController != null && _coopController.UseCathedralOnSand,
                RenewsAllowances = false
            };
            AddChild(s.HudController);
            s.HudController.Initialize(s.Hud, s.Minimap, s.BigMap, s.Speedo, s.Data, s.Bridge, _atmosphere, _worldRouter);
            s.HudController.Dungeon = _dungeonController;
            s.HudController.Project = _cathedralWorks.ProjectText;
            s.HudController.Timers = _enemies.PowerUpText;
            s.HudController.GetTreasurePos = () => _treasures != null && _treasures.HasActiveSite ? _treasures.ActivePos : null;
        }

        private void EndSplitScreen()
        {
            if (!IsSplitScreen) return;
            SyncCharacterProgress();
            _cathedralWorks.CloseRegister();
            foreach (Seat s in _seats) s.Bench?.Leave();
            _cathedralWorks.Reader = null;
            _cathedralWorks.ReaderCell = null;
            _selectHub?.SetOpen(false);
            foreach (Seat s in _seats)
            {
                if (s.BigMap != null && s.BigMap.Visible) s.BigMap.Toggle();
                s.HudController?.SetScoreboardOpen(false);
                s.ScoreHeld = false;
            }
            EjectAll();
            _vehicles.RemoveExtraRiders();
            _enemies.ClearAll();   // the expedition ends with the split: nobody is left hunting a player who has gone

            // player 1's HUD goes back under the menus before the cells are freed
            int at = 0;
            foreach (Control c in HudNodes(_p1))
            {
                c.Reparent(_hudLayer, keepGlobalTransform: false);
                _hudLayer.MoveChild(c, at++);
            }
            _p1.Hud.FrameAspect = GameHud.UltrawideAspect;
            _selectHub.Reparent(_hudLayer, keepGlobalTransform: false);
            _hudLayer.MoveChild(_selectHub, _selectHubAt);
            _selectHub.FillScreen();
            _selectHub.OwnsPadInput = true;
            _p1.Speedo.OffsetLeft = SpeedoLeft;
            _p1.Speedo.OffsetRight = SpeedoRight;
            _p1.Combat.ScopeHost = null;
            _split.Stop();

            for (int i = _seats.Count - 1; i >= 1; i--)
            {
                Seat s = _seats[i];
                _seats.RemoveAt(i);
                s.Combat.ResetRun();   // nothing of theirs left flying or lying about
                s.Combat.QueueFree();
                s.Magic.QueueFree();
                s.Shooter.QueueFree();
                s.HudController.QueueFree();
                s.Register?.QueueFree();
                s.Weather?.QueueFree();
                s.Torch.Gaze = null;
                s.Torch.QueueFree();
                _playerList.Remove(s.Player);
                s.Player.SetActive(false);   // no last step in a world without their cell
                s.Player.QueueFree();
            }
            _enemies.Party.RemoveRange(1, _enemies.Party.Count - 1);

            _rawSeatInput.NotifyFrameConsumed();   // the mouse moved while a pad played is not a turn now
            _p1.Input.Inner = _soloInput;
            SetOnPad(_p1, _soloInput.OnPad);
            _p1.Player.KeyboardExtras = true;
            _p1.Player.ViewAspect = null;
            OwnHandsLayer(_p1);
            bool wasOut = _p1.Dead || _p1.Downed;
            _p1.Downed = false;
            _p1.Player.SetDowned(false);
            _streamer.AdditionalViewers.Clear();
            _siteManager.AdditionalViewers.Clear();
            _facades.AdditionalViewers.Clear();
            _atmosphere.OtherEyes.Clear();
            _lakeController.Others.Clear();
            _weatherVfx.Others.Clear();
            _weatherVfx.ShowAirTo(1u);
            if (_p1.Player.Camera != null) _p1.Player.Camera.Current = true;
            RebuildCathedralOrIslandLayout();
            ApplyViewLook();
            if (wasOut) Respawn(_p1);
        }

        /// <summary>The world is kept around everyone, and the main camera (sky, weather, sounds) is player 1's.</summary>
        private void ShareWorldWithOthers()
        {
            if (!IsSplitScreen) return;
            Camera3D first = _p1.Rider.Camera;
            if (first != null && !first.Current) first.Current = true;
            _streamer.AdditionalViewers.Clear();
            _siteManager.AdditionalViewers.Clear();
            _facades.AdditionalViewers.Clear();
            _atmosphere.OtherEyes.Clear();
            _lakeController.Others.Clear();
            _weatherVfx.Others.Clear();
            for (int i = 1; i < _seats.Count; i++)
            {
                Vector3 at = _seats[i].Rider.Position;
                _lakeController.Others.Add(_seats[i].Player);
                _weatherVfx.Others.Add((at, -_seats[i].Player.GlobalTransform.Basis.Z));
                _streamer.AdditionalViewers.Add(at);
                _siteManager.AdditionalViewers.Add(at);
                _facades.AdditionalViewers.Add(at);
                _atmosphere.OtherEyes.Add(_split.Eye(i).GlobalPosition);
            }
        }

        private void EjectAll()
        {
            foreach (VehicleRider r in _vehicles.Riders) _vehicles.Eject(r);
        }

        private void RenewSeats()
        {
            foreach (Seat s in _seats)
            {
                s.Perks.NewFloor();        // Rinascita is ready again each day
                s.SelfReviveUsed = false;
            }
        }

        private Vector3 SpawnPoint(int seat)
        {
            float side = seat == 0 ? 0f : seat == 1 ? 1.3f : seat == 2 ? -1.3f : 2.6f;
            var local = new Vector3(DesertIsland.SpawnX + side, 0.35f, DesertIsland.SpawnZ);
            if (_coopController != null && _coopController.UseCathedralOnSand) return local;
            return _island != null ? _island.WorldOf(local) : new Vector3(18f + side, DesertWorld.Height(18f + side, -6f) + 1.5f, -6f);
        }

        // ------------------------------------------------------------------ the others, on each player's screen

        private readonly List<CompanionState> _mates = new(3);

        private void UpdateCompanions()
        {
            foreach (Seat s in _seats)
            {
                if (s.Hud == null) continue;
                _mates.Clear();
                if (IsSplitScreen)
                    foreach (Seat o in _seats)
                    {
                        if (o == s) continue;
                        Vector3 to = o.Rider.Position - s.Rider.Position;
                        _mates.Add(new CompanionState
                        {
                            Name = NameOf(o), Index = o.Index, Alive = !o.Dead, Downed = o.Downed,
                            Health = o.Health / Mathf.Max(1f, o.MaxHealth), BleedLeft = o.BleedLeft, BleedFull = BleedOutTime,
                            Distance = to.Length(),
                            Bearing = -(Mathf.Atan2(to.X, -to.Z) + s.Rider.Yaw)   // clockwise on screen (the camera is mirrored)
                        });
                    }
                s.Hud.CompanionScale = _pauseMenuHud?.Settings.CompanionScale ?? 1f;
                s.Hud.SetCompanions(IsSplitScreen ? "COMPAGNI" : "", _mates);
            }
        }

        // ------------------------------------------------------------------ every frame, for each player

        private bool IsSeatBusy(Seat s) =>
            s.Bench != null ||
            _menuActive ||
            (_menuController != null && _menuController.IsPaused) ||
            IsRegisterOpen(s) ||
            (s.BigMap != null && s.BigMap.Visible);

        private void TickSeat(Seat s, float dt)
        {
            s.Perks.Tick(dt);   // timed perks (the Tower's Eye)
            if (s.Rider.IsRidingBike) s.Rider.Bike.ShowRightArm(!(s.Combat?.RideGunUp ?? false));
            UpdateTowerEye(s, dt);
            TickSeatButtons(s);
            TickTorch(s);
            if (IsSplitScreen && s.Rider.IsRidingBike && s.Index > 0 && s.HudController != null)
            {
                s.HudController.ActiveVehicleName = s.Rider.Bike.DisplayName;
                s.HudController.ActiveVehicleTopSpeedMps = s.Rider.Bike.MaxSpeed;
                s.HudController.ActiveVehicleBoostSpeedMps = s.Rider.Bike.BoostSpeed;
            }

            if ((s.Dead || s.Downed) && IsRegisterOpen(s)) ToggleRegister(s);
            if (s.Dead || s.Downed) s.Bench?.Leave();
            if (s.Dead)
            {
                s.Hud?.SetPrompt("");
                s.RespawnLeft -= dt;
                if (s.RespawnLeft <= 0f) Respawn(s);
                return;
            }

            TickVitals(s, dt);
            if (s.Downed)
            {
                TickDowned(s, dt);
                return;
            }
            if (s.Dead || IsSeatBusy(s))
            {
                s.Hud?.SetPrompt("");
                return;
            }
            if (IsSplitScreen && TickReviveOthers(s, dt)) return;

            _actor = s;
            try
            {
                SeatInputState use = s.Input.LastSample;
                // in a plane in the air Use is a tap (land) or a hold (jump out)
                if (_vehicles.TickPlaneUse(s.Rider, use.InteractPressed, use.InteractHeld, dt, out string flying))
                    s.Hud?.SetPrompt(ForSeat(s, flying));
                else
                {
                    string prompt = BuildNearestPrompt(s, out Action interact);
                    s.Hud?.SetPrompt(ForSeat(s, prompt));
                    if (use.InteractPressed) interact?.Invoke();
                }
            }
            finally
            {
                _actor = null;
            }
        }

        /// <summary>Pad buttons with a screen of their own: map, ping and (held) the scores. Start is the menu's.</summary>
        private void TickSeatButtons(Seat s)
        {
            SeatInputState input = s.Input.LastSample;
            if (input.MapPressed && !_menuActive) PressBack(s);
            if (!s.Dead && !_menuActive && !IsRegisterOpen(s))
            {
                if (input.TorchPressed) s.Torch.Toggle();
                if (input.BatteryPressed) s.Torch.SwapBattery();
            }
            if (input.PingPressed && !IsSeatBusy(s) && !s.Dead && !s.Downed) TryTowerEye(s);
            if (input.ScoreHeld != s.ScoreHeld)
            {
                s.ScoreHeld = input.ScoreHeld;
                s.HudController?.SetScoreboardOpen(s.ScoreHeld);
            }
        }

        /// <summary>Unity's pace: the weight of the weapon in hand, aiming, reloading and a nurse's sedative.</summary>
        private static float PaceOf(Seat s)
        {
            WeaponDef d = s.Combat.ActiveDef;
            float pace = d.moveMult * Mathf.Lerp(1f, d.adsMoveMult, s.Combat.AdsBlend);
            if (s.Combat.IsReloading && d.style != ReloadStyle.Tube) pace *= 0.92f;
            return s.Sedated > 0f ? pace * 0.55f : pace;
        }

        private void TickVitals(Seat s, float dt)
        {
            if (s.Sedated > 0f) s.Sedated -= dt;
            s.Player.SpeedMultiplier = PaceOf(s);

            if (s.DamageTrailHold > 0f) s.DamageTrailHold = MathF.Max(0f, s.DamageTrailHold - dt);
            else if (s.DamageTrail > s.Health) s.DamageTrail = MathF.Max(s.Health, s.DamageTrail - dt * 25f);

            var trait = PirateTraits.Of(Facades.FacadeKit.SailKind);
            if (s.Input.LastSample.SprintHeld && s.Player.Velocity.LengthSquared() > 2f && !s.Rider.IsInAnyVehicle)
                s.Stamina = MathF.Max(0f, s.Stamina - dt * 16f);
            else
                s.Stamina = MathF.Min(100f, s.Stamina + dt * 22f * trait.StaminaRegenMult);

            // Unity's recovery: the shield after six quiet seconds (faster on Coral island), the health after ten
            s.SinceHurt += dt;
            if (s.Downed || s.Dead) return;
            if (s.SinceHurt > 6f * trait.ShieldDelayMult && s.Shield < s.MaxShield)
                s.Shield = MathF.Min(s.MaxShield, s.Shield + dt * 8f);
            if (s.SinceHurt > 10f && s.Health < s.MaxHealth)
                s.Health = MathF.Min(s.MaxHealth, s.Health + dt * 3f * s.Perks.MaxHpMult);
        }

        /// <summary>The pad's Back: closes what is open; else the register on the sand (as in Unity, its first page is
        /// the map) and the plan underground.</summary>
        private void PressBack(Seat s)
        {
            if (s.Bench != null) s.Bench.Back();
            else if (s.BigMap != null && s.BigMap.Visible) s.BigMap.Toggle();
            else if (IsRegisterOpen(s)) ToggleRegister(s);
            else if (_dungeonController.InDungeon) s.BigMap?.Toggle();
            else if (!s.Dead && !s.Downed) ToggleRegister(s);
        }

        /// <summary>The Tower's Eye (Unity's guide ping): for a few seconds the enemies show through walls.</summary>
        private bool TryTowerEye(Seat s = null)
        {
            s ??= _p1;
            if (!s.Perks.Has(PerkId.Occhio) || s.EyeCooldown > 0f) return false;
            s.Perks.OnPing();
            s.EyeCooldown = 9f;   // Unity's ping cooldown
            _audioDirector?.PlayEvent("scope_tone", Vector3.Zero, 0.6f, 0.8f);
            return true;
        }

        private void UpdateTowerEye(Seat s, float dt)
        {
            s.EyeCooldown = MathF.Max(0f, s.EyeCooldown - dt);
            if (s.Hud == null) return;
            s.Hud.EyeMarks.Clear();
            Camera3D cam = IsSplitScreen ? _split.Eye(s.Index) : GetViewport().GetCamera3D();
            float scale = IsSplitScreen ? MathF.Max(0.01f, _split.DesignCanvas(s.Index).Scale.X) : 1f;
            if (!s.Perks.EyeOn || cam == null) return;

            void Mark(Node3D enemy)
            {
                Vector3 head = enemy.GlobalPosition + Vector3.Up * 1.7f;
                if (cam.GlobalPosition.DistanceTo(head) <= 70f && !cam.IsPositionBehind(head))
                    s.Hud.EyeMarks.Add(cam.UnprojectPosition(head) / scale);
            }
            foreach (var e in _enemies.Enemies)
                if (IsInstanceValid(e) && !e.IsDead) Mark(e);
            foreach (var sniper in _enemies.Snipers)
                if (IsInstanceValid(sniper) && !sniper.IsDead) Mark(sniper);
        }

        // ------------------------------------------------------------------ hurt, down, up again

        private void ApplyDamageToPlayer(float dmg, Vector3 attackerPos, string source) => ApplyDamage(_p1, dmg, attackerPos, source);

        private void ApplyDamage(Seat s, float dmg, Vector3 attackerPos, string source)
        {
            if (dmg > 0.5f && !s.Invulnerable && IsRegisterOpen(s)) ToggleRegister(s);   // a blow shuts the book (Unity)
            if (dmg > 0.5f && !s.Invulnerable) s.Bench?.Leave();
            if (s.Dead || s.Downed || s.Invulnerable || dmg <= 0f || Time.GetTicksMsec() < s.GraceUntilMs) return;
            s.Medals.OnHurt();

            s.DamageTrail = MathF.Max(s.DamageTrail, s.Health);
            s.DamageTrailHold = 0.65f;

            s.SinceHurt = 0f;

            // as Unity: a blow weighs half again (the rune's skin softens it) and the shield takes three fifths of it
            dmg *= 1.5f * s.Magic.State.DamageTakenMult;
            if (s.Combat != null && s.Combat.IsBlockingCutlass)
            {
                dmg = CutlassRules.DamageThroughBlock(dmg, s.Stamina, out float used);
                if (used > 0f)
                {
                    s.Stamina = MathF.Max(0f, s.Stamina - used);
                    _audioDirector?.PlayEvent("impact_metal", s.Player.GlobalPosition, 0.85f, 1.15f);
                }
            }
            float absorbed = MathF.Min(s.Shield, dmg * 0.6f);
            s.Shield -= absorbed;
            s.Health = MathF.Max(0f, s.Health - (dmg - absorbed));
            s.Bridge?.ReportPlayerDamaged(new DesertDamageEvent(attackerPos, dmg));
            // the blow jolts the view (Unity's Hurt: 1.2 degrees up and up to 1.2 aside), more for a heavier one:
            // a third of that for a scratch, twice it from 24 points up
            float jolt = Math.Clamp(dmg / 12f, 0.35f, 2f);
            s.Combat?.KickView(1.2f * jolt, (float)GD.RandRange(-1.0, 1.0) * 1.2f * jolt, 10f);
            if (s.Health > 0f) return;

            if (s.Perks.TakeRevive())
            {
                // Rinascita, as in Unity: up on the spot with half health, a shield and three seconds' grace
                s.Health = s.MaxHealth * 0.5f;
                s.Shield = MathF.Min(s.MaxShield, 50f);
                s.GraceUntilMs = Time.GetTicksMsec() + 3000;
                s.Hud?.ShowBanner(Edition.T("Rinascita"), Edition.T("Il libro ti rialza: una volta al giorno."));
                return;
            }

            // not dead yet: down, and a companion (or oneself, once a day) gets them up
            GoDown(s);
        }

        /// <summary>Someone can still get them up: themselves (once a day) or a player still standing.</summary>
        private bool AnyoneCanHelp(Seat s)
        {
            if (!s.SelfReviveUsed) return true;
            foreach (Seat other in _seats)
                if (other != s && !other.Dead && !other.Downed) return true;
            return false;
        }

        /// <summary>Down or dead, the cheats are off (Unity).</summary>
        private static void ResetCheats(Seat s)
        {
            s.CheatFlight = s.Invulnerable = false;
            s.Player.Flying = false;
        }

        /// <summary>One's own device going off near hurts the thrower, and on a shared screen whoever is close (a mine,
        /// <paramref name="self"/> 0, hurts nobody). Everyone within 12 m feels it in the view (Unity's Shake: 2.4 degrees
        /// up and up to 1.6 aside at the centre, falling with the square of the distance, scaled by the motion setting).</summary>
        private void BlastPlayers(Seat thrower, Vector3 from, float radius, float self)
        {
            const float ShakeReach = 12f, ShakeStrength = 1.2f;
            foreach (Seat s in _seats)
            {
                Vector3 body = s.Rider.Position + Vector3.Up;
                float d = body.DistanceTo(from);
                if (d < ShakeReach && s.Combat != null && !s.Dead)
                {
                    float k = 1f - d / ShakeReach;
                    k *= k * ShakeStrength * s.Combat.MotionIntensity;
                    s.Combat.KickView(2.4f * k, (float)GD.RandRange(-1.0, 1.0) * 1.6f * k, 8f);
                }
                if (self <= 0f || (s != thrower && !IsSplitScreen)) continue;
                if (d < radius && DesertMagicController.ClearLine(GetWorld3D().DirectSpaceState, from, body))
                    ApplyDamage(s, Mathf.Lerp(self, 4f, d / radius), from, "Esplosione");
            }
        }

        private void GoDown(Seat s)
        {
            ResetCheats(s);
            if (!AnyoneCanHelp(s))
            {
                Die(s);
                return;
            }
            s.Downed = true;
            s.Health = 0f;
            s.Shield = 0f;
            s.BleedLeft = BleedOutTime;
            s.SelfHold = s.HelpedLeft = s.AloneFor = s.RisingProgress = s.ReviveHold = 0f;
            s.Reviving = null;
            if (s.Rider.IsInAnyVehicle) _vehicles.Eject(s.Rider);
            s.Magic?.Cancel();
            s.Player.SetDowned(true);
            CloseMap(s);
            foreach (Seat o in _seats)
                if (o != s) Toast(o, $"{NameOf(s)} è a terra: avvicinati e tieni {UseKey(o)} per dare una mano.");
            s.Hud?.ShowBanner("A terra", !s.SelfReviveUsed
                ? $"Strisci. Tieni {UseKey(s)} per rialzarti da solo, o aspetta un compagno."
                : "Strisci. Solo un compagno ti può rialzare.");
        }

        private void CloseMap(Seat s)
        {
            if (s.BigMap == null || !s.BigMap.Visible) return;
            s.BigMap.Toggle();
            if (s.Index == 0) ApplyPausedUiState(false);
        }

        private static string Bar(float k)
        {
            int n = Math.Clamp(Mathf.RoundToInt(k * 10f), 0, 10);
            return new string('▮', n) + new string('▯', 10 - n);
        }

        /// <summary>On the ground: bleeding out, and getting up alone by holding Use.</summary>
        private void TickDowned(Seat s, float dt)
        {
            s.BleedLeft -= dt;
            s.HelpedLeft -= dt;
            s.AloneFor = AnyoneCanHelp(s) ? 0f : s.AloneFor + dt;
            if (s.AloneFor > 1.5f)
            {
                Die(s);
                return;
            }

            bool held = !IsSeatBusy(s) && s.Input.LastSample.InteractHeld;
            if (!s.SelfReviveUsed && held && s.HelpedLeft <= 0f)
            {
                s.SelfHold += dt;
                s.RisingProgress = Mathf.Clamp(s.SelfHold / SelfReviveTime, 0f, 1f);
                if (s.SelfHold >= SelfReviveTime)
                {
                    s.SelfReviveUsed = true;
                    StandUp(s, "Ti sei rialzato da solo. Non succederà di nuovo oggi.");
                    return;
                }
            }
            else if (s.HelpedLeft <= 0f)
            {
                s.SelfHold = MathF.Max(0f, s.SelfHold - dt * 2f);
                s.RisingProgress = Mathf.Clamp(s.SelfHold / SelfReviveTime, 0f, 1f);
            }

            if (s.BleedLeft <= 0f)
            {
                Die(s);
                return;
            }
            string state = s.HelpedLeft > 0f ? "TI STANNO RIALZANDO " + Bar(s.RisingProgress)
                : s.SelfReviveUsed ? "ASPETTA UN COMPAGNO"
                : s.SelfHold > 0.01f ? "TI RIALZI " + Bar(s.RisingProgress)
                : $"TIENI {UseKey(s)} PER RIALZARTI DA SOLO";
            s.Hud?.SetPrompt($"A TERRA  {Mathf.CeilToInt(s.BleedLeft)} s  ·  {state}");
        }

        /// <summary>Standing next to a downed player, holding Use picks them up. True while there is one to help.</summary>
        private bool TickReviveOthers(Seat s, float dt)
        {
            Seat target = null;
            if (!s.Rider.IsInAnyVehicle)
            {
                float best = ReviveRange * ReviveRange;
                foreach (Seat other in _seats)
                {
                    if (other == s || !other.Downed || other.Dead) continue;
                    float d = other.Player.GlobalPosition.DistanceSquaredTo(s.Player.GlobalPosition);
                    if (d < best)
                    {
                        best = d;
                        target = other;
                    }
                }
            }
            if (target != s.Reviving)
            {
                s.Reviving = target;
                s.ReviveHold = 0f;
            }
            if (target == null) return false;

            bool held = s.Input.LastSample.InteractHeld;
            s.ReviveHold = held ? s.ReviveHold + dt : MathF.Max(0f, s.ReviveHold - dt * 2f);
            float progress = Mathf.Clamp(s.ReviveHold / ReviveTime, 0f, 1f);
            if (s.ReviveHold > 0f)
            {
                target.HelpedLeft = 0.2f;
                target.RisingProgress = progress;
            }
            if (s.ReviveHold >= ReviveTime)
            {
                StandUp(target, $"{NameOf(s)} ti ha rialzato.");
                Toast(s, $"Hai rialzato {NameOf(target)}.");
                s.Reviving = null;
                s.ReviveHold = 0f;
                return true;
            }
            string who = NameOf(target).ToUpperInvariant();
            s.Hud?.SetPrompt(s.ReviveHold > 0.01f ? $"RIALZI {who} {Bar(progress)}" : $"{who} È A TERRA  ·  TIENI {UseKey(s)} PER RIALZARLO");
            return true;
        }

        private void StandUp(Seat s, string line)
        {
            if (!s.Downed || s.Dead) return;
            s.Downed = false;
            s.Player.SetDowned(false);
            s.Health = s.MaxHealth * 0.5f;
            s.Shield = 0f;
            s.DamageTrail = s.Health;
            s.GraceUntilMs = Time.GetTicksMsec() + 2500;
            s.SelfHold = s.HelpedLeft = s.AloneFor = s.RisingProgress = 0f;
            s.Hud?.SetPrompt("");
            s.Hud?.ShowBanner("In piedi", line);
            _audioDirector?.PlayEvent("bell", s.Player.GlobalPosition, 0.35f, 1.35f);
        }

        /// <summary>Dead for good: half the points, the last perk and the essence, then back at the cathedral.</summary>
        private void Die(Seat s)
        {
            ResetCheats(s);
            s.Downed = false;
            s.Player.SetDowned(false);
            s.Dead = true;
            s.Health = 0f;
            s.RespawnLeft = RespawnTime;
            s.HudController?.RecordDeath();
            s.Magic?.Cancel();
            s.Magic?.State.OnDeath();
            // alone in a dungeon: out of it, and the dungeon stays to be done
            if (!IsSplitScreen && _dungeonController.InDungeon) _dungeonController.ExitDungeon(won: false);
            int penalty = Math.Max(0, PointsOf(s) / 2);
            if (penalty > 0) SpendPoints(s, penalty);
            string lost = s.Perks.LoseLast(out PerkId perk) ? BibliotecaNode.NameOf(perk) : "";
            if (s.Rider.IsInAnyVehicle) _vehicles.Eject(s.Rider);
            s.Player.SetActive(false);
            if (s.Player.Camera != null) s.Player.Camera.Current = true;   // the dead still look from where they fell
            CloseMap(s);
            _saveController.SaveNow();
            string cost = penalty > 0 && lost.Length > 0 ? $"Perdi {penalty} punti e {lost}. "
                : penalty > 0 ? $"Perdi {penalty} punti. "
                : lost.Length > 0 ? $"Perdi {lost}. " : "";
            s.Hud?.SetPrompt("");
            s.Hud?.ShowBanner("Sei morto", cost + Edition.T("Rinasci alla cattedrale."));
        }

        private void Respawn(Seat s)
        {
            s.Dead = false;
            s.Health = s.MaxHealth;
            s.Shield = s.MaxShield;
            s.DamageTrail = s.Health;
            s.Stamina = 100f;
            s.GraceUntilMs = Time.GetTicksMsec() + 2500;
            s.Torch.Recharge();
            s.Player.Teleport(SpawnPoint(s.Index));
            s.Player.SetActive(true);
            s.Combat?.RespawnAmmo();
            if (!IsSplitScreen) _vehicles.RecallStrayedVehicles();   // a bike left far away goes back to its bay
        }
    }
}
