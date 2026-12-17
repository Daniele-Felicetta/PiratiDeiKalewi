using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using Production.Weapons;
using PryingEyes;
using PryingEyes.Combat;

namespace DesertPrototype
{
    /// <summary>
    /// M5: Full combat adapter wiring Production.Weapons (WeaponState, WeaponRecoil,
    /// WeaponBallistics, ViewRecoil), all 28 FBX weapon rigs + 1st-person hands/sleeves
    /// (Models/Mani/mani.fbx + presa_{destra,sinistra}.json), ADS alignment &amp; reticles,
    /// 2-slot swap, consecration, Knife melee/takedowns, and Equipment (holy water, music box, mine).
    /// </summary>
    public partial class DesertCombatController : Node3D
    {
        public const float UpgMag = 1.5f;
        public const float UpgDamage = 1.7f;
        public const float KnifeStabReach = 1.75f;
        public const float KnifeTakedownReach = 2.35f;
        public const float KnifeStabDamage = 120f;

        private sealed class WeaponSlot
        {
            public int WeaponIndex = -1;
            public int ModeIndex = 0;
            public bool Upgraded = false;
            public readonly WeaponState State = new WeaponState();
        }

        private sealed class ActiveThrown
        {
            public int Kind; // 0 = holy water, 1 = music box
            public RigidBody3D Body;
            public float Age;
            public float PlayTime = -1f;
            public bool LureActive;
        }

        private sealed class ActiveMine
        {
            public Node3D Node;
            public StandardMaterial3D DomeMat;
            public float Age;
            public float Fuse = -1f;
        }

        public ISeatInputSource InputSource { get; set; }
        public HitscanShooter Shooter { get; set; }
        public DesertMagicController Magic { get; set; }
        public PryingEyes.PlayerPerks Perks { get; set; } = new();
        public Action<float> OnHealPlayer { get; set; }
        public IDesertCombatBridge CombatBridge { get; set; }
        public Func<Camera3D> GetCamera { get; set; }
        public Func<Vector3> GetPlayerPosition { get; set; }
        /// <summary>The seat these weapons belong to: kills are credited to it.</summary>
        public int Attacker { get; set; }
        public Func<Vector3> GetPlayerVelocity { get; set; }
        /// <summary>Where the player's stride is (a foot lands at every half turn): the weapon sways with it.</summary>
        public Func<float> GetStepPhase { get; set; }
        // the weapon's own life: breath, and the spring that lets it lag a little behind the look
        private float _breath, _swayX, _swayY, _swayVx, _swayVy, _lastLookYaw, _lastLookPitch;
        private bool _lookKnown;
        public Func<bool> IsPlayerAlive { get; set; }
        public Func<bool> IsCrouching { get; set; }
        public Func<bool> IsGrounded { get; set; }
        public Func<bool> IsSprinting { get; set; }
        public Func<bool> IsRidingOrBusy { get; set; }
        /// <summary>The bike under this player (not the plane), or null on foot: from the saddle one still shoots.</summary>
        public Func<VehicleBikeRig> GetBike { get; set; }
        /// <summary>Hands taken (swimming, climbing, gliding): the weapon is stowed, as in Unity.</summary>
        public Func<bool> HandsBusy { get; set; }
        private float _stow;
        public Func<IEnumerable<EnemyRig>> GetEnemies { get; set; }
        public Action<string, Vector3, float, float> OnPlaySound { get; set; }
        public Action<string> OnToast { get; set; }
        public Action OnShotFired { get; set; }
        /// <summary>How much the weapon sways with the steps (the settings' "Oscillazione visuale").</summary>
        public float MotionIntensity { get; set; } = 1f;
        public Action<EnemyRig, bool> OnKnifeBlow { get; set; }
        public Func<IReadOnlyList<SniperRig>> GetSnipers { get; set; }
        /// <summary>The cathedral's forge and windows on bullet damage (Unity's Fabbrica.DannoMul).</summary>
        public Func<EnemyRig, float> WorksDamage { get; set; }

        public int ActiveSlot => _curSlot;
        public int ActiveWeaponIndex => Math.Max(0, _slots[_curSlot].WeaponIndex);
        public WeaponDef ActiveDef => DesertCatalog.WeaponDefinitions[ActiveWeaponIndex];
        public bool IsAds => _adsBlend > 0.35f;
        public float AdsBlend => _adsBlend;
        public bool IsReloading => _slots[_curSlot].State.IsReloading;
        /// <summary>The crosshair's opening for the spread of this moment, in pixels of a 720-line screen (Unity's).</summary>
        public float CrosshairGap()
        {
            VehicleBikeRig bike = _riding ? GetBike?.Invoke() : null;
            Vector3 vel = GetPlayerVelocity?.Invoke() ?? Vector3.Zero;
            var stance = bike != null
                ? new AimStance(0f, bike.IsGrounded, false)
                : new AimStance(new Vector2(vel.X, vel.Z).Length(), IsGrounded?.Invoke() ?? true, IsCrouching?.Invoke() ?? false);
            float ride = bike != null ? 1f + 0.9f * Math.Clamp(MathF.Abs(bike.CurrentSpeed) / MathF.Max(1f, bike.BoostSpeed), 0f, 1f) : 1f;
            float spread = WeaponSpread.Degrees(ActiveDef, stance, _adsBlend, _bloom, Magic != null ? Magic.State.SpreadMult : 1f, ride);
            Camera3D cam = GetCamera?.Invoke();
            float fov = cam != null && IsInstanceValid(cam) ? cam.Fov : 75f;
            return MathF.Tan(Mathf.DegToRad(spread)) / MathF.Tan(Mathf.DegToRad(fov * 0.5f)) * 360f;
        }
        public bool IsKnifeBusy => _knifePlaying;
        public bool IsConsecrated => _slots[_curSlot].WeaponIndex >= 0 && _slots[_curSlot].Upgraded;
        public float RecoilPitchDeg => _viewRecoil.Pitch;
        public float RecoilYawDeg => _viewRecoil.Yaw;
        /// <summary>Anything else that jolts the view (a spell) goes through the same recoil.</summary>
        public void KickView(float up, float right, float recover) => _viewRecoil.Kick(up, right, recover);

        public const int MaxGrenades = 4, MaxLures = 2, MaxMines = 2;
        public int Grenades { get; private set; } = 2;
        public int Lures { get; private set; } = 1;
        public int Mines { get; private set; } = 1;
        public int ActiveEquipmentIndex { get; private set; } = 0;

        private readonly WeaponSlot[] _slots = { new WeaponSlot(), new WeaponSlot() };
        private int _curSlot = 0;
        private ShaderMaterial _sealOverlayMat;
        private int _appliedSealKey = int.MinValue;
        private float _inspectTimer = 0f;
        private bool _inspectKeyPrev = false;
        private DesertCutlassView _cutlassView;
        private bool _cutlassActive = false;
        private bool _cutlassKeyPrev = false;
        private int _cutlassCombo = 0;
        private float _cutlassSwingCd = 0f;
        private float _cutlassSinceLast = 9f;
        public bool AllowKeyboardShortcuts { get; set; } = true;
        public bool IsCutlassActive => _cutlassActive;
        public bool IsBlockingCutlass { get; private set; }
        public Action<float, float> OnCutlassKillSustain { get; set; }
        private readonly ViewRecoil _viewRecoil = new ViewRecoil();
        private readonly Random _rng = new(4242);

        private Dictionary<string, HandGripPose> _rightGrips = new();
        private Dictionary<string, HandGripPose> _leftGrips = new();
        private Node3D _viewRoot;
        private Node3D _weaponModel;
        private Node3D _handsModel;
        private Node3D _rightHand;               // hidden while aiming when it would fill the screen
        private Vector3 _hipPos, _adsPos;
        private float _hipYaw, _stance;
        private bool _hideRightHandAds;
        // the arms behind the gun: gloves posed on its grip, sleeves bent from the body's shoulders
        private ViewArm _armRight, _armLeft;
        private float _triggerFinger;
        private bool _triggerHeld;
        private const string NeutralGlove = "res://assets/Models/Mani/libera/mano_libera.fbx";
        // Unity's support grip: its "Grip" hand closed an eighth of the way to a fist
        private static readonly HandCurl SupportCurl = new(59.4f, 75.4f, 42.3f, 1.12f, 0.19f, 21f, 32.6f, 23.4f, 18.6f);

        /// <summary>Sight point of the model in view space, and where it must sit when aiming.</summary>
        public Vector3 SightLocal { get; private set; }

        /// <summary>(field of view when aiming, field of view through a magnifying sight or 0, aiming), every frame.</summary>
        public Action<float, float, bool> OnViewField { get; set; }
        /// <summary>The weapon now in hand, for the body seen in third person.</summary>
        public Action<string> OnWeaponShown { get; set; }
        /// <summary>The camera is behind the body: no first-person weapon, no scope.</summary>
        public Func<bool> IsThirdPerson { get; set; }
        private bool _aiming;
        public bool Scoped { get; private set; }
        public Node3D ViewModel => _viewRoot;
        private CanvasLayer _scope;
        private ColorRect _scopeRect;
        private Control _scopeHost;
        private uint _viewLayers;

        /// <summary>Split screen: the scope frames this player's cell instead of the whole screen.</summary>
        public Control ScopeHost
        {
            get => _scopeHost;
            set
            {
                if (_scopeHost == value) return;
                _scopeHost = value;
                if (_scopeRect != null && IsInstanceValid(_scopeRect)) _scopeRect.QueueFree();
                _scope?.QueueFree();
                _scopeRect = null;
                _scope = null;
                Scoped = false;
            }
        }

        /// <summary>Split screen: the first-person weapon, hands and knife are drawn only for this player's camera.</summary>
        public uint ViewLayers
        {
            get => _viewLayers;
            set { _viewLayers = value; ApplyViewLayers(); }
        }

        private void ApplyViewLayers()
        {
            uint layers = _viewLayers != 0 ? _viewLayers : 1u;
            RenderLayers.Set(_viewRoot, layers);
            RenderLayers.Set(_knifeRoot, layers);
            RenderLayers.Set(_cutlassView, layers);
        }
        private Node3D _knifeRoot;
        private MeshInstance3D _reticleMesh;
        private OmniLight3D _muzzleLight;
        private MuzzleFlash _flash;   // the two crossed stars at the weapon's muzzle

        private float _adsBlend = 0f;
        private float _sprintBlend;   // 1: the weapon is carried low, running (Unity)
        /// <summary>A thrown device went off: where, how far it reaches and what it does to a player at its centre (0 for a
        /// mine, which hurts no player; the blast still shakes the view of those near).</summary>
        public Action<Vector3, float, float> OnBlastNearPlayers { get; set; }
        private ulong _loudShotMs;
        /// <summary>A shot not silenced gives its shooter away in the dark for a moment (Unity's NightSight).</summary>
        public bool ShotShows => _loudShotMs != 0 && Time.GetTicksMsec() - _loudShotMs < (ulong)(PryingEyes.Combat.NightSight.ShotShows * 1000f);
        private float _bloom = 0f;
        private int _burstLeft = 0;
        private float _burstGapTimer = 0f;
        private int _shotStreak = 0;
        private float _lastShotAge = 99f;
        private float _kickBack = 0f;
        private float _muzzleTimer = 0f;
        private float _bobPhase = 0f;
        private float _swapTimer = 0f;
        private int _pendingSwapSlot = -1;
        private float _equipTimer = 0f;
        private bool _dryPlayed = false;
        private int _shotCounter = 0;

        // Knife state
        private bool _knifePlaying = false;
        private float _knifeTimer = 0f;
        private bool _knifeHitDone = false;
        private int _knifeCombo = 0;
        private float _knifeCooldown = 0f;

        // Equipment state
        private float _equipCooldown = 0f;
        private readonly List<ActiveThrown> _thrown = new();
        private readonly List<ActiveMine> _mines = new();
        private readonly List<(Vector3 pos, float until)> _activeLures = new();

        public IReadOnlyList<(Vector3 pos, float until)> ActiveLures => _activeLures;

        public override void _Ready()
        {
            _rightGrips = AssetLoader.LoadHandGripLibrary("res://assets/Data/presa_destra.json");
            _leftGrips = AssetLoader.LoadHandGripLibrary("res://assets/Data/presa_sinistra.json");

            if (_slots[0].WeaponIndex < 0)
            {
                int startIdx = FindWeaponIndex("p9_pieta");
                EquipSlot(0, Math.Max(0, startIdx), full: true);
            }

            if (Shooter != null)
            {
                Shooter.ExternalControlled = true;
                // what the bullets strike is the world's to say; their sounds and the brass's go out with the others
                for (Node up = GetParent(); up != null; up = up.GetParent())
                    if (up is IDesertShotSurfaces world)
                    {
                        Shooter.SurfaceAt = world.ShotSurfaceAt;
                        break;
                    }
                Shooter.OnSound = (id, pos, vol, pitch) => OnPlaySound?.Invoke(id, pos, vol, pitch);
            }

            BuildKnifeModel();
        }

        private int FindWeaponIndex(string id)
        {
            var defs = DesertCatalog.WeaponDefinitions;
            for (int i = 0; i < defs.Length; i++)
                if (string.Equals(defs[i].id, id, StringComparison.Ordinal))
                    return i;
            return 0;
        }

        /// <summary>A new run: the pistol alone, the starting equipment, nothing left flying or lying about.</summary>
        /// <summary>Back from the dead: the weapons are kept, with a full magazine and at least the starting reserve.</summary>
        public void RespawnAmmo()
        {
            foreach (WeaponSlot slot in _slots)
            {
                if (slot.WeaponIndex < 0) continue;
                WeaponDef d = DesertCatalog.WeaponDefinitions[slot.WeaponIndex];
                slot.State.ResetActions();
                slot.State.SetAmmunition(MagSizeFor(d, slot.Upgraded),
                    Math.Min(ReserveMaxFor(d, slot.Upgraded), Math.Max(slot.State.Reserve, d.reserve)));
            }
            _pendingSwapSlot = -1;
            _swapTimer = 0f;
            _burstLeft = 0;
            _adsBlend = 0f;
            _viewRecoil.Clear();
        }

        public void ResetRun()
        {
            foreach (WeaponSlot slot in _slots)
            {
                slot.WeaponIndex = -1;
                slot.Upgraded = false;
                slot.State.ResetActions();
            }
            _curSlot = 0;
            _pendingSwapSlot = -1;
            _burstLeft = 0;
            _knifePlaying = false;
            _viewRecoil.Clear();
            EquipSlot(0, FindWeaponIndex("p9_pieta"), full: true);
            RebuildViewmodel();

            Grenades = 2;
            Lures = 1;
            Mines = 1;
            ActiveEquipmentIndex = 0;
            foreach (var t in _thrown)
                if (IsInstanceValid(t.Body)) t.Body.QueueFree();
            _thrown.Clear();
            foreach (var m in _mines)
                if (IsInstanceValid(m.Node)) m.Node.QueueFree();
            _mines.Clear();
            _activeLures.Clear();
        }

        public bool Owns(int weaponIndex) => _slots[0].WeaponIndex == weaponIndex || _slots[1].WeaponIndex == weaponIndex;

        public void Equip(int weaponIndex, bool full = true)
        {
            var defs = DesertCatalog.WeaponDefinitions;
            if (defs.Length == 0) return;
            weaponIndex = Math.Clamp(weaponIndex, 0, defs.Length - 1);

            int target = -1;
            for (int s = 0; s < 2; s++)
                if (_slots[s].WeaponIndex == weaponIndex) target = s;
            if (target < 0)
                target = _slots[0].WeaponIndex < 0 ? 0 : _slots[1].WeaponIndex < 0 ? 1 : _curSlot;

            EquipSlot(target, weaponIndex, full);
            _curSlot = target;
            RebuildViewmodel();
            _equipTimer = ActiveDef.drawTime;
            OnPlaySound?.Invoke("draw", Vector3.Zero, 1f, 1f);
        }

        private void EquipSlot(int slot, int weaponIndex, bool full)
        {
            WeaponDef d = DesertCatalog.WeaponDefinitions[weaponIndex];
            bool keepUpg = _slots[slot].WeaponIndex == weaponIndex && _slots[slot].Upgraded;
            _slots[slot].WeaponIndex = weaponIndex;
            _slots[slot].ModeIndex = 0;
            _slots[slot].Upgraded = keepUpg;
            _slots[slot].State.ResetActions();
            int magCap = MagSizeFor(d, keepUpg);
            int res = keepUpg ? (int)MathF.Ceiling(d.reserve * UpgMag) : d.reserve;
            _slots[slot].State.SetAmmunition(full ? magCap : Math.Min(magCap, Math.Max(1, _slots[slot].State.Magazine)), res);
        }

        public bool ConsecrateActiveWeapon()
        {
            WeaponSlot s = _slots[_curSlot];
            if (s.WeaponIndex < 0 || s.Upgraded) return false;
            s.Upgraded = true;
            WeaponDef d = ActiveDef;
            s.State.SetAmmunition(MagSizeFor(d, true), ReserveMaxFor(d, true));
            OnToast?.Invoke(Edition.F($"{d.name} consacrata!"));
            return true;
        }

        public void MaxAmmo()
        {
            for (int i = 0; i < 2; i++)
            {
                if (_slots[i].WeaponIndex < 0) continue;
                WeaponDef d = DesertCatalog.WeaponDefinitions[_slots[i].WeaponIndex];
                _slots[i].State.CancelReload();
                _slots[i].State.SetAmmunition(MagSizeFor(d, _slots[i].Upgraded), ReserveMaxFor(d, _slots[i].Upgraded));
            }
        }

        public void AddAmmoFraction(float frac)
        {
            for (int i = 0; i < 2; i++)
            {
                if (_slots[i].WeaponIndex < 0) continue;
                WeaponDef d = DesertCatalog.WeaponDefinitions[_slots[i].WeaponIndex];
                int rm = ReserveMaxFor(d, _slots[i].Upgraded);
                int add = (int)MathF.Ceiling(rm * frac);
                _slots[i].State.SetAmmunition(_slots[i].State.Magazine, Math.Min(rm, _slots[i].State.Reserve + add));
            }
        }

        public void AddEquipment(int grenades, int lures, int mines)
        {
            Grenades = Math.Clamp(Grenades + grenades, 0, MaxGrenades);
            Lures = Math.Clamp(Lures + lures, 0, MaxLures);
            Mines = Math.Clamp(Mines + mines, 0, MaxMines);
        }

        private int MagSizeFor(WeaponDef d, bool upg)
        {
            float m = Magic != null ? Magic.State.MagMult : 1f;
            int baseMag = upg ? (int)MathF.Ceiling(d.mag * UpgMag) : d.mag;
            return m > 1.001f ? (int)MathF.Ceiling(baseMag * m) : baseMag;
        }

        private static int ReserveMaxFor(WeaponDef d, bool upg) =>
            upg ? (int)MathF.Ceiling(d.reserveMax * UpgMag) : d.reserveMax;

        private FireMode CurrentMode()
        {
            WeaponDef d = ActiveDef;
            if (d.modes == null || d.modes.Length == 0) return FireMode.Auto;
            return d.modes[_slots[_curSlot].ModeIndex % d.modes.Length];
        }

        public bool CanUseOffHand()
        {
            if (_knifePlaying || _swapTimer > 0f || _pendingSwapSlot >= 0) return false;
            if (_slots[_curSlot].State.IsReloading) return false;
            if (IsRidingOrBusy != null && IsRidingOrBusy()) return false;
            if (HandsBusy != null && HandsBusy()) return false;
            return true;
        }

        // riding: the gun stays down until it is used and is held in the right hand (Unity's Weapon.Ride)
        private bool _riding;
        private float _rideStow = 1f, _rideIdle = 10f, _ridePress;
        /// <summary>In the saddle with the gun raised: the right hand has left the bars.</summary>
        public bool RideGunUp => _riding && _rideStow < 0.5f;

        private void SetRiding(bool on)
        {
            if (_riding == on) return;
            _riding = on;
            _ridePress = 0f;
            _rideIdle = 10f;
            _rideStow = on ? 1f : 0f;
            if (on)
            {
                _slots[_curSlot].State.CancelReload();
                _burstLeft = 0;
                _adsBlend = 0f;
                SetScoped(false);
            }
            ShowLeftHand(!on);
        }

        private bool _leftHandShown = true, _oneHanded;
        private Node3D _leftHandNode, _magazine;
        private Vector3 _leftRest;   // the left hand's place on the gun, in the view's frame
        private Vector3 _magRest;    // the magazine in its well, in its parent's frame

        private void ShowLeftHand(bool show)
        {
            _leftHandShown = show;
            if (_handsModel != null && IsInstanceValid(_handsModel) && _handsModel.FindChild("mano_s", true, false) is Node3D left)
                left.Visible = show && !_oneHanded;
        }

        private static float Band(float v, float a, float b) => Mathf.Clamp((v - a) / (b - a), 0f, 1f);

        /// <summary>Unity's reload: the magazine drops out, goes down to the belt and comes back. The left hand goes with
        /// it (or to the loading port) and back; a pistol is held in one hand, and the other only comes up from below.</summary>
        private void AnimateReload(WeaponDef d, float reload)
        {
            if (_magazine != null && IsInstanceValid(_magazine))
            {
                Vector3 off = Vector3.Zero;
                if (reload >= 0f && d.style is ReloadStyle.Mag or ReloadStyle.Pistol or ReloadStyle.Belt)
                {
                    float down = Mathf.Clamp(Band(reload, 0.12f, 0.28f) - Band(reload, 0.52f, 0.68f), 0f, 1f);
                    float belt = Mathf.Clamp(Band(reload, 0.28f, 0.36f) - Band(reload, 0.40f, 0.50f), 0f, 1f);
                    off = (d.magUp ? Vector3.Up : Vector3.Down) * (0.24f * down + 0.22f * belt) + new Vector3(-0.05f * belt, 0f, 0.07f * belt);
                }
                _magazine.Position = _magRest + ((Node3D)_magazine.GetParent()).GlobalTransform.AffineInverse().Basis * (_viewRoot.GlobalTransform.Basis * off);
            }
            if (_leftHandNode == null || !IsInstanceValid(_leftHandNode)) return;
            _leftHandNode.Visible = _leftHandShown && (!_oneHanded || (reload > 0.04f && reload < 0.96f));
            Vector3 grab = _magazine != null && IsInstanceValid(_magazine) ? _viewRoot.ToLocal(_magazine.GlobalPosition) + new Vector3(0f, -0.07f, -0.02f) : _leftRest;
            Vector3 at = _leftRest;
            if (reload >= 0f && _oneHanded)
                at = (_leftRest + new Vector3(-0.06f, -0.12f, 0.05f)).Lerp(grab, Band(reload, 0.04f, 0.16f) - Band(reload, 0.62f, 0.78f));
            else if (reload >= 0f && (d.style == ReloadStyle.Tube || d.style == ReloadStyle.Break || d.style == ReloadStyle.Revolver))
            {
                // one round after another: down and forward, working
                float k = (Band(reload, 0.04f, 0.14f) - Band(reload, 0.84f, 0.96f)) * (0.8f + 0.3f * MathF.Sin(reload * d.reload * 9f));
                at = _leftRest.Lerp(_leftRest + new Vector3(-0.02f, -0.10f, 0.12f), Mathf.Clamp(k, 0f, 1f));
            }
            else if (reload >= 0f && _magazine != null)
                at = _leftRest.Lerp(grab, Band(reload, 0.04f, 0.14f) - Band(reload, 0.56f, 0.72f));
            _leftHandNode.GlobalPosition = _viewRoot.GlobalTransform * at;
        }

        /// <summary>The gun comes up when it is used and goes down a second and a half after; a click made while it is still
        /// down waits for it. No knife, no equipment and no aiming from the saddle.</summary>
        private void RideTick(ref SeatInputState inp, float dt)
        {
            bool use = inp.FireHeld || inp.FirePressed || inp.AimHeld || inp.ReloadPressed || inp.CycleWeaponPressed
                       || inp.RequestedWeaponSlot >= 0 || inp.FireModePressed || _slots[_curSlot].State.IsReloading;
            _rideIdle = use ? 0f : _rideIdle + dt;
            bool up = _rideIdle < 1.5f;
            _rideStow = Mathf.MoveToward(_rideStow, up ? 0f : 1f, dt / (up ? 0.12f : 0.22f));
            _ridePress = inp.FirePressed ? 0.4f : MathF.Max(0f, _ridePress - dt);
            if (_rideStow > 0.35f) { inp.FireHeld = false; inp.FirePressed = false; }
            else if (_ridePress > 0f) { inp.FirePressed = true; _ridePress = 0f; }
            inp.AimHeld = false;
            inp.MeleePressed = false;
            inp.EquipmentIndex = -1;
        }

        public void RebuildViewmodel()
        {
            if (_viewRoot != null && IsInstanceValid(_viewRoot))
            {
                _viewRoot.QueueFree();
                _viewRoot = null;
            }
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null) return;

            WeaponDef d = ActiveDef;
            OnWeaponShown?.Invoke(d.id);
            _viewRoot = new Node3D { Name = "WeaponViewRoot" };
            _appliedSealKey = int.MinValue;
            cam.AddChild(_viewRoot);

            string weaponPath = $"res://assets/Models/Armi/{d.id}.fbx";
            _weaponModel = AssetLoader.InstantiateOrFallback(weaponPath, () => new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.10f, 0.44f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.20f, 0.22f), Metallic = 0.7f, Roughness = 0.4f }
            });
            // the imported models already point down -Z, which is where the camera looks: turning them
            // put the muzzle towards the player and the sleeves out in front
            _weaponModel.Name = "WeaponFbx";
            _viewRoot.AddChild(_weaponModel);

            // 1st-person hands/sleeves: prefer per-weapon rigged hands, fallback to mani.fbx + grip offsets
            string armHandsPath = $"res://assets/Models/Mani/armi/{d.id}.fbx";
            if (ResourceLoader.Exists(armHandsPath))
            {
                _handsModel = AssetLoader.InstantiateOrFallback(armHandsPath, () => null);
            }
            else
            {
                _handsModel = AssetLoader.InstantiateOrFallback("res://assets/Models/Mani/mani.fbx", () => null);
                if (_handsModel != null && _rightGrips.TryGetValue(d.id, out HandGripPose grip))
                {
                    _handsModel.Position = new Vector3(grip.Wrist.X, grip.Wrist.Y - d.handDrop, grip.Wrist.Z);
                }
            }
            if (_handsModel != null)
            {
                _handsModel.Name = "FirstPersonHands";
                _viewRoot.AddChild(_handsModel);
            }
            ShowLeftHand(_leftHandShown);

            SetScoped(false);
            float slide;
            (_hipPos, _hipYaw, _stance, slide) = HoldOf(d);
            DressArms(d, slide);
            _oneHanded = d.hand <= 0.5f;
            _magazine = _weaponModel.FindChild("caricatore", true, false) as Node3D;
            if (_magazine != null) _magRest = _magazine.Position;
            _leftHandNode = _handsModel?.FindChild("mano_s", true, false) as Node3D;
            if (_leftHandNode != null) _leftRest = _viewRoot.ToLocal(_leftHandNode.GlobalPosition);
            ShowLeftHand(_leftHandShown);
            var sight = _weaponModel.FindChild("ads", true, false) as Node3D;
            SightLocal = sight != null ? _viewRoot.ToLocal(sight.GlobalPosition) : new Vector3(0f, 0.07f, -0.15f);
            _adsPos = new Vector3(0f, 0f, -d.adsDist) - SightLocal;
            _rightHand = _handsModel?.FindChild("mano_d", true, false) as Node3D;
            _hideRightHandAds = _rightHand != null && -(_adsPos.Z + _viewRoot.ToLocal(_rightHand.GlobalPosition).Z) < 0.17f;

            // Collimated reticle dot/ring for reflex/holo/acog/scope sights
            if (d.sight != "iron" && d.sight != "peep")
            {
                Color rc = d.reticle.HasValue
                    ? new Color(d.reticle.Value.r, d.reticle.Value.g, d.reticle.Value.b, d.reticle.Value.a)
                    : new Color(1f, 0.18f, 0.12f, 0.9f);
                _reticleMesh = new MeshInstance3D
                {
                    Name = "CollimatedReticle",
                    Mesh = new SphereMesh { Radius = 0.0012f * MathF.Max(0.5f, d.dotSize), Height = 0.0024f * MathF.Max(0.5f, d.dotSize) },
                    MaterialOverride = new StandardMaterial3D
                    {
                        AlbedoColor = rc,
                        EmissionEnabled = true,
                        Emission = rc,
                        EmissionEnergyMultiplier = 3.0f,
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                        NoDepthTest = true
                    },
                    Position = SightLocal + new Vector3(0f, 0f, -0.1f),
                    Visible = false
                };
                _viewRoot.AddChild(_reticleMesh);
            }
            else
            {
                _reticleMesh = null;
            }

            if (_muzzleLight == null || !IsInstanceValid(_muzzleLight))
            {
                _muzzleLight = new OmniLight3D
                {
                    Name = "MuzzleFlashLight",
                    LightColor = new Color(d.flashColor.r, d.flashColor.g, d.flashColor.b),
                    LightEnergy = 4.2f * d.flash,
                    OmniRange = 6.5f,
                    Position = new Vector3(0.22f, -0.14f, -0.9f),
                    Visible = false
                };
                cam.AddChild(_muzzleLight);
            }
            else
            {
                _muzzleLight.LightColor = new Color(d.flashColor.r, d.flashColor.g, d.flashColor.b);
            }

            // Unity's flash: two crossed stars at the muzzle, held by the view root so that they keep the bore's axes
            // (the models point down -Z) whatever the axes of the muzzle node; drawn for this player's camera only
            var muzzleNode = _weaponModel.FindChild("muzzle", true, false) as Node3D;
            _flash = MuzzleFlash.Create();
            _flash.Position = muzzleNode != null ? _viewRoot.ToLocal(muzzleNode.GlobalPosition) : new Vector3(0f, 0f, -0.24f);
            _viewRoot.AddChild(_flash);
            ApplyViewLayers();
        }

        /// <summary>Unity's real arms. On a two-handed gun the left hand also comes back along it and lies under it, as
        /// a shooter holds it: the modelled glove wanted a forearm arriving from the side.</summary>
        private void DressArms(WeaponDef d, float slide)
        {
            _armRight = _armLeft = null;
            if (_handsModel == null) return;
            if (_handsModel.FindChild("mano_d", true, false) is Node3D right && _rightGrips.TryGetValue(d.id, out HandGripPose onGrip))
                _armRight = ViewArm.Dress(right, ThumbUnder(right, onGrip), true, NeutralGlove);
            if (_handsModel.FindChild("mano_s", true, false) is not Node3D left || !_leftGrips.TryGetValue(d.id, out HandGripPose onFore)) return;
            // long guns: no further out than 28 cm, where a bent arm still reaches
            if (slide < 0f) slide = MathF.Max(0f, -_viewRoot.ToLocal(left.GlobalPosition).Z - 0.28f);
            left.Position += (((Node3D)left.GetParent()).GlobalTransform.AffineInverse() * _viewRoot.GlobalTransform).Basis * new Vector3(0f, 0f, slide);
            _armLeft = ViewArm.Dress(left, onFore, false, NeutralGlove);
            if (_armLeft == null || d.hand <= 0.5f || left.FindChild("polso_s", false, false) is not Node3D wrist) return;
            Vector3 at = _viewRoot.ToLocal(wrist.GlobalPosition);
            var muzzle = _weaponModel.FindChild("muzzle", true, false) as Node3D;
            float bore = muzzle != null ? _viewRoot.ToLocal(muzzle.GlobalPosition).Y : at.Y + 0.05f;
            float radius = Mathf.Clamp(new Vector2(at.X, at.Y - bore).Length(), 0.02f, 0.06f);
            // palm under the fore-end, fingers up its right side, thumb along its left, wrist behind and below
            _armLeft.Cradle(_viewRoot, new Vector3(0.004f, bore - radius + 0.004f, at.Z),
                            new Vector3(0.62f, 0.18f, -0.76f), new Vector3(-0.55f, -0.83f, 0f), SupportCurl);
        }

        // On a handgun the authored thumb goes through the slide (or the cylinder): it runs under it, against the frame
        private HandGripPose ThumbUnder(Node3D hand, HandGripPose grip)
        {
            if ((_weaponModel.FindChild("slide", true, false) ?? _weaponModel.FindChild("cyl", true, false)) is not MeshInstance3D top) return grip;
            Transform3D view = _viewRoot.GlobalTransform.AffineInverse();
            Aabb box = view * top.GlobalTransform * top.GetAabb();
            Transform3D toView = view * hand.GlobalTransform;
            var thumb = (Vector3[])grip.Thumb.Clone();
            for (int i = 1; i < thumb.Length; i++)   // the base stays in the palm
            {
                Vector3 p = toView * thumb[i];
                p.Y = MathF.Min(p.Y, box.Position.Y - 0.010f);
                p.X = MathF.Max(p.X, box.Position.X - 0.017f);
                thumb[i] = toView.AffineInverse() * p;
            }
            return new HandGripPose
            {
                Id = grip.Id, Wrist = grip.Wrist, Elbow = grip.Elbow, Shoulder = grip.Shoulder, Palm = grip.Palm, Back = grip.Back,
                Fingers = grip.Fingers, Thumb = thumb, Trigger = grip.Trigger
            };
        }

        private void BuildKnifeModel()
        {
            _knifeRoot = new Node3D { Name = "KnifeViewRoot", Visible = false };
            Node3D blade = AssetLoader.InstantiateOrFallback("res://assets/Models/Armi/kn_coltello.fbx", () => new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.025f, 0.014f, 0.28f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.78f, 0.82f), Metallic = 0.9f, Roughness = 0.25f }
            });
            _knifeRoot.AddChild(blade);
            Node3D hand = AssetLoader.InstantiateOrFallback("res://assets/Models/Mani/armi/kn_coltello.fbx", () => null);
            if (hand != null)
            {
                // a knife is held in one hand: Unity hides the left one too
                if (hand.FindChild("mano_s", true, false) is Node3D left) left.Visible = false;
                _knifeRoot.AddChild(hand);
            }
            AddChild(_knifeRoot);
            ApplyViewLayers();
        }

        /// <summary>Unity draws magnifying sights with a second camera inside the lens; here the view itself zooms and this frames it.</summary>
        private void SetScoped(bool scoped)
        {
            Scoped = scoped;
            if (scoped && (_scopeRect == null || !IsInstanceValid(_scopeRect)))
            {
                // the aspect comes from the rect itself, so the same circle fits the screen or one player's cell
                var shader = new Shader
                {
                    Code = "shader_type canvas_item;\n"
                         + "void fragment() {\n"
                         + "    float aspect = fwidth(UV.y) / max(fwidth(UV.x), 0.000001);\n"
                         + "    vec2 p = (UV - 0.5) * vec2(aspect, 1.0) / min(aspect, 1.0);\n"
                         + "    float r = length(p);\n"
                         + "    float dark = max(smoothstep(0.455, 0.465, r), smoothstep(0.36, 0.455, r) * 0.6);\n"
                         + "    float hair = (1.0 - step(0.0011, min(abs(p.x), abs(p.y)))) * step(0.014, r) * step(r, 0.455);\n"
                         + "    float dot_ = 1.0 - smoothstep(0.0028, 0.0038, r);\n"
                         + "    COLOR = vec4(vec3(dot_ * 0.95, 0.0, 0.0), max(max(dark, hair * 0.85), dot_));\n"
                         + "}\n"
                };
                _scopeRect = new ColorRect { Material = new ShaderMaterial { Shader = shader }, MouseFilter = Control.MouseFilterEnum.Ignore };
                _scopeRect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                if (_scopeHost != null && IsInstanceValid(_scopeHost))
                {
                    _scopeHost.AddChild(_scopeRect);
                    _scopeHost.MoveChild(_scopeRect, 0);   // under the HUD
                }
                else
                {
                    _scope = new CanvasLayer { Name = "ScopeView", Layer = 1 };
                    _scope.AddChild(_scopeRect);
                    AddChild(_scope);
                }
            }
            if (_scopeRect != null && IsInstanceValid(_scopeRect)) _scopeRect.Visible = scoped;
            if (_scope != null) _scope.Visible = scoped;
        }

        /// <summary>Unity's hold table: where the weapon sits at the hip, its turn towards the centre, how far the body
        /// turns behind it (the left shoulder forward, degrees) and how far back the left hand slides on it (below zero:
        /// as far as the arm asks).</summary>
        private static (Vector3 pos, float yaw, float stance, float slide) HoldOf(WeaponDef d)
        {
            string cls = d.cls ?? "";
            if (cls == "PISTOLA MITRAGLIATRICE" || cls == "MICRO-MITRA") return (new Vector3(0.11f, -0.175f, -0.30f), Mathf.DegToRad(6f), 25f, -1f);
            if (cls.StartsWith("PISTOLA") || cls == "REVOLVER") return (new Vector3(0.095f, -0.15f, -0.33f), Mathf.DegToRad(3.5f), 10f, 0f);
            if (StraightStock(d)) return (new Vector3(0.13f, -0.25f, -0.29f), Mathf.DegToRad(13f), 35f, -1f);
            return (new Vector3(0.12f, -0.19f, -0.29f), Mathf.DegToRad(8f), 35f, d.id == "ar9_malleus" ? 0.09f : -1f);
        }

        // no pistol grip: the right hand is on the neck of the stock, and its elbow stands further out
        private static bool StraightStock(WeaponDef d) =>
            d.cls != null && (d.cls.Contains("LEVA") || d.cls.Contains("OTTURATORE") || d.cls == "DOPPIETTA" || d.cls.Contains("POMPA"));

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _lastShotAge += dt;
            if (_muzzleTimer > 0f)
            {
                _muzzleTimer -= dt;
                if (_muzzleTimer <= 0f && _muzzleLight != null && IsInstanceValid(_muzzleLight))
                    _muzzleLight.Visible = false;
            }
            if (_knifeCooldown > 0f) _knifeCooldown -= dt;
            if (_equipCooldown > 0f) _equipCooldown -= dt;

            TickThrown(dt);
            TickMines(dt);

            if (IsPlayerAlive != null && !IsPlayerAlive())
            {
                SetScoped(false);
                OnViewField?.Invoke(Math.Clamp(ActiveDef.adsFov, 20f, 70f), 0f, false);
                return;
            }

            WeaponSlot slot = _slots[_curSlot];
            WeaponDef d = ActiveDef;
            float handlingMult = Magic != null ? Magic.State.HandlingMult : 1f;
            UpdateSealAura();

            // 3rd melee slot: Pirate Boarding Cutlass (key 3 on keyboard, or cycling past slot 2 on gamepad/split-screen)
            SeatInputState seatInp = InputSource != null ? InputSource.Sample(dt) : default;
            bool handsBusy = HandsBusy != null && HandsBusy();
            SetRiding(GetBike?.Invoke() != null);
            bool consumedCycleForCutlass = false;
            if (Edition.Pirate)
            {
                bool k3 = AllowKeyboardShortcuts && Input.IsKeyPressed(Key.Key3);
                bool cycleToCutlass = !_cutlassActive && seatInp.CycleWeaponPressed && _curSlot == 1 && !handsBusy && !_riding;
                if (((k3 && !_cutlassKeyPrev) || cycleToCutlass) && !_riding && !handsBusy)
                {
                    _cutlassActive = !_cutlassActive;
                    consumedCycleForCutlass = cycleToCutlass;
                    if (_cutlassActive)
                    {
                        EnsureCutlassView();
                        SetScoped(false);
                        OnToast?.Invoke("Sciabola d'abbordaggio impugnata (Spara: combo · Mira: parata)");
                    }
                    if (_viewRoot != null && IsInstanceValid(_viewRoot)) _viewRoot.Visible = !_cutlassActive;
                    if (_cutlassView != null && IsInstanceValid(_cutlassView)) _cutlassView.Visible = _cutlassActive;
                }
                _cutlassKeyPrev = k3;
                if (_cutlassActive && (_riding || handsBusy || seatInp.RequestedWeaponSlot >= 0 || (seatInp.CycleWeaponPressed && !consumedCycleForCutlass)))
                {
                    _cutlassActive = false;
                    IsBlockingCutlass = false;
                    if (_viewRoot != null && IsInstanceValid(_viewRoot)) _viewRoot.Visible = true;
                    if (_cutlassView != null && IsInstanceValid(_cutlassView)) _cutlassView.Visible = false;
                }
            }
            if (_cutlassSwingCd > 0f) _cutlassSwingCd = MathF.Max(0f, _cutlassSwingCd - dt);
            _cutlassSinceLast += dt;
            if (_cutlassActive)
            {
                _viewRecoil.Advance(dt);
                _bloom = Mathf.MoveToward(_bloom, 0f, d.bloomRecover * dt);
                bool triggerSwing = (seatInp.FirePressed || seatInp.FireHeld) && _cutlassSwingCd <= 0f;
                if (triggerSwing)
                    PerformCutlassSwing(heavy: seatInp.SprintHeld);
                IsBlockingCutlass = seatInp.AimHeld && _cutlassSwingCd <= 0.14f;
                _cutlassView?.SetBlocking(IsBlockingCutlass);
                return;
            }
            IsBlockingCutlass = false;

            // Weapon inspection (I key on seat 0): 2.6 s smooth pose, cancelled by fire/ADS/reload/sprint
            bool iDown = AllowKeyboardShortcuts && Input.IsKeyPressed(Key.I);
            if (iDown && !_inspectKeyPrev && _inspectTimer <= 0f && !slot.State.IsReloading && !_aiming && !_knifePlaying && _sprintBlend < 0.2f)
                _inspectTimer = 2.6f;
            _inspectKeyPrev = iDown;
            if (_inspectTimer > 0f)
            {
                if (slot.State.IsReloading || _aiming || _triggerHeld || _knifePlaying || _sprintBlend > 0.25f) _inspectTimer = 0f;
                else _inspectTimer = MathF.Max(0f, _inspectTimer - dt);
            }

            // Advance cadence & reload on active weapon state
            slot.State.AdvanceCadence(dt);
            if (slot.State.IsReloading)
            {
                ReloadStep step = slot.State.AdvanceReload(dt * handlingMult / Perks.ReloadTime);
                if ((step.Events & ReloadEvents.MagazineInserted) != 0)
                    OnPlaySound?.Invoke("magin", Vector3.Zero, 0.8f, 1f);
                if ((step.Events & ReloadEvents.ActionClosed) != 0)
                    OnPlaySound?.Invoke("boltfwd", Vector3.Zero, 0.8f, 1f);
                if (step.RoundsInserted > 0 && d.style == ReloadStyle.Tube)
                    OnPlaySound?.Invoke("shellin", Vector3.Zero, 0.8f, 1f);
            }

            // Arcana AutoReload on holstered slot
            if (Magic != null && Magic.State.AutoReload)
            {
                int other = 1 - _curSlot;
                if (_slots[other].WeaponIndex >= 0 && _lastShotAge > 2.2f)
                {
                    WeaponDef od = DesertCatalog.WeaponDefinitions[_slots[other].WeaponIndex];
                    int cap = MagSizeFor(od, _slots[other].Upgraded);
                    if (_slots[other].State.Magazine < cap && _slots[other].State.Reserve > 0)
                        _slots[other].State.SetAmmunition(cap, Math.Max(0, _slots[other].State.Reserve - (cap - _slots[other].State.Magazine)));
                }
            }

            // Swap timer
            if (_swapTimer > 0f)
            {
                _swapTimer -= dt;
                if (_swapTimer <= 0f && _pendingSwapSlot >= 0)
                {
                    _curSlot = _pendingSwapSlot;
                    _pendingSwapSlot = -1;
                    RebuildViewmodel();
                    _equipTimer = ActiveDef.drawTime;
                    OnPlaySound?.Invoke("draw", Vector3.Zero, 0.8f, 1f);
                }
            }
            if (_equipTimer > 0f) _equipTimer = MathF.Max(0f, _equipTimer - dt);

            _viewRecoil.Advance(dt);
            _bloom = Mathf.MoveToward(_bloom, 0f, d.bloomRecover * dt);
            _kickBack = Mathf.MoveToward(_kickBack, 0f, dt * 7.5f);

            // Process seat input
            _aiming = false;
            _triggerHeld = false;
            _stow = Mathf.MoveToward(_stow, handsBusy ? 1f : 0f, dt / (handsBusy ? 0.12f : 0.2f));
            // the left hand leaves the gun for a spell or a seal, as it does for the handlebar
            bool leftOnGun = !_riding && (Magic == null || Magic.GesturePhase == MagicGesturePhase.Idle);
            if (leftOnGun != _leftHandShown) ShowLeftHand(leftOnGun);
            if (InputSource != null && (_riding || IsRidingOrBusy == null || !IsRidingOrBusy()) && _stow <= 0.3f)
            {
                SeatInputState inp = seatInp;
                if (_riding) RideTick(ref inp, dt);
                HandleInput(inp, dt);
            }
            else
            {
                // hands busy (swimming, climbing, gliding, riding): the sights come down by themselves,
                // or the scope picture and its zoom stay on the screen
                _adsBlend = Mathf.MoveToward(_adsBlend, 0f, dt / MathF.Max(0.05f, d.adsTime));
                _burstLeft = 0;
            }

            TickKnife(dt);
            UpdateViewmodelPose(dt);
        }

        private void HandleInput(SeatInputState inp, float dt)
        {
            WeaponSlot slot = _slots[_curSlot];
            WeaponDef d = ActiveDef;
            bool offBusy = Magic != null && Magic.GesturePhase != MagicGesturePhase.Idle;

            // Knife melee
            if (inp.MeleePressed && !_knifePlaying && _knifeCooldown <= 0f && _swapTimer <= 0f)
            {
                BeginKnife();
                return;
            }

            // Equipment throw / place
            if (inp.EquipmentIndex >= 0 && _equipCooldown <= 0f && !_knifePlaying)
            {
                ActiveEquipmentIndex = inp.EquipmentIndex;
                UseEquipment(inp.EquipmentIndex);
            }

            // Weapon slot switch
            int wantSlot = -1;
            if (inp.RequestedWeaponSlot == 0 || inp.RequestedWeaponSlot == 1)
                wantSlot = inp.RequestedWeaponSlot;
            else if (inp.CycleWeaponPressed)
                wantSlot = 1 - _curSlot;

            if (wantSlot >= 0 && wantSlot != _curSlot && _slots[wantSlot].WeaponIndex >= 0 && _swapTimer <= 0f && !_knifePlaying)
            {
                slot.State.CancelReload();
                _burstLeft = 0;
                _pendingSwapSlot = wantSlot;
                _swapTimer = 0.22f;
                OnPlaySound?.Invoke("holster", Vector3.Zero, 0.7f, 1f);
                return;
            }

            // Fire mode cycle
            if (inp.FireModePressed && d.modes != null && d.modes.Length > 1)
            {
                slot.ModeIndex = (slot.ModeIndex + 1) % d.modes.Length;
                OnPlaySound?.Invoke("click", Vector3.Zero, 0.7f, 1.1f);
                OnToast?.Invoke($"Modalità: {d.ModeLabel(CurrentMode())}");
            }

            // Tube-loaded weapons (shotguns / lever actions) can interrupt reload by firing or aiming once a round is loaded
            if (slot.State.IsReloading && d.style == ReloadStyle.Tube && slot.State.Magazine > 0 && (inp.FirePressed || inp.AimHeld))
                slot.State.CancelReload();

            // ADS blend
            bool running = IsSprinting?.Invoke() ?? false;
            _sprintBlend = Mathf.MoveToward(_sprintBlend, running ? 1f : 0f, dt / (running ? 0.20f : 0.18f));
            bool wantsAds = inp.AimHeld && !running && !slot.State.IsReloading && !_knifePlaying && _swapTimer <= 0f;
            _aiming = wantsAds;
            _triggerHeld = inp.FireHeld;
            float adsRate = 1f / MathF.Max(0.05f, d.adsTime / (Magic != null ? Magic.State.HandlingMult : 1f));
            _adsBlend = Mathf.MoveToward(_adsBlend, wantsAds ? 1f : 0f, adsRate * dt);

            // Reload
            if (inp.ReloadPressed && !slot.State.IsReloading && !_knifePlaying && !offBusy)
                BeginReload();

            // Burst continuation
            if (_burstLeft > 0 && _sprintBlend > 0.35f) _burstLeft = 0;
            if (_burstLeft > 0)
            {
                _burstGapTimer -= dt;
                if (_burstGapTimer <= 0f && slot.State.Magazine > 0)
                {
                    FireRound();
                    _burstLeft--;
                    _burstGapTimer = MathF.Max(0.03f, 60f / MathF.Max(1f, d.rpm));
                }
                else if (slot.State.Magazine <= 0)
                {
                    _burstLeft = 0;
                }
                return;
            }

            if (_knifePlaying || _swapTimer > 0f || _equipTimer > d.drawTime * 0.6f || offBusy || _sprintBlend > 0.35f)
                return;

            FireMode mode = CurrentMode();
            bool trigger = mode == FireMode.Auto ? inp.FireHeld : inp.FirePressed;
            if (!inp.FireHeld) { _dryPlayed = false; _shotStreak = 0; }

            if (trigger && slot.State.Ready)
            {
                bool infiniteAmmo = Magic != null && Magic.State.CursedOn(_curSlot);
                if (slot.State.Magazine <= 0 && !infiniteAmmo)
                {
                    if (!_dryPlayed)
                    {
                        _dryPlayed = true;
                        OnPlaySound?.Invoke("dry", Vector3.Zero, 0.8f, 1f);
                    }
                    if (slot.State.Reserve > 0) BeginReload();
                    return;
                }

                FireRound();
                if (mode == FireMode.Burst && d.burst > 1)
                {
                    _burstLeft = d.burst - 1;
                    _burstGapTimer = MathF.Max(0.03f, 60f / MathF.Max(1f, d.rpm));
                }
            }
        }

        private void EnsureCutlassView()
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null) return;
            if (_cutlassView == null || !IsInstanceValid(_cutlassView))
            {
                _cutlassView = new DesertCutlassView { Name = "BoardingCutlass" };
                cam.AddChild(_cutlassView);
                ApplyViewLayers();
            }
            else if (_cutlassView.GetParent() != cam)
            {
                _cutlassView.Reparent(cam, false);
                ApplyViewLayers();
            }
        }

        private void PerformCutlassSwing(bool heavy)
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null) return;
            _cutlassCombo = CutlassRules.NextComboStep(_cutlassCombo, _cutlassSinceLast);
            _cutlassSinceLast = 0f;
            _cutlassSwingCd = heavy ? 0.55f : 0.34f;
            _cutlassView?.TriggerSwing(_cutlassCombo, heavy);
            OnPlaySound?.Invoke("corsair_axe", cam.GlobalPosition, 0.85f, heavy ? 0.82f : 1.05f + _cutlassCombo * 0.06f);

            float reach = heavy ? CutlassRules.HeavyReach : CutlassRules.LightReach;
            float minDot = MathF.Cos(Mathf.DegToRad((heavy ? CutlassRules.HeavyArcDeg : CutlassRules.LightArcDeg) * 0.5f));
            int maxTargets = heavy ? CutlassRules.HeavyMaxTargets : CutlassRules.LightMaxTargets;
            float dmg = CutlassRules.StepDamage(_cutlassCombo, heavy) * PirateTraits.Of(Facades.FacadeKit.SailKind).MeleeDamageMult;
            Vector3 eye = cam.GlobalPosition;
            Vector3 fwd = -cam.GlobalTransform.Basis.Z;
            int hits = 0;
            if (GetEnemies?.Invoke() is { } enemies)
            {
                foreach (EnemyRig e in enemies)
                {
                    if (hits >= maxTargets) break;
                    if (!IsInstanceValid(e) || e.IsDead) continue;
                    Vector3 to = e.AimPoint - eye;
                    float dist = to.Length();
                    if (dist > reach || dist < 0.05f || fwd.Dot(to / dist) < minDot) continue;
                    e.TakeDamage(dmg, false, e.AimPoint, to / dist, heavy);
                    if (e.IsDead) OnCutlassKillSustain?.Invoke(CutlassRules.KillHealthSustain, CutlassRules.KillStaminaSustain);
                    OnKnifeBlow?.Invoke(e, e.IsDead);
                    hits++;
                }
            }
            if (hits < maxTargets && GetSnipers?.Invoke() is { } snipers)
            {
                foreach (var s in snipers)
                {
                    if (hits >= maxTargets) break;
                    if (!IsInstanceValid(s) || s.IsDead) continue;
                    Vector3 to = s.AimPoint - eye;
                    float dist = to.Length();
                    if (dist > reach || dist < 0.05f || fwd.Dot(to / dist) < minDot) continue;
                    s.TakeDamage(dmg);
                    if (s.IsDead) OnCutlassKillSustain?.Invoke(CutlassRules.KillHealthSustain, CutlassRules.KillStaminaSustain);
                    hits++;
                }
            }
            World3D world = GetWorld3D();
            if (world != null)
            {
                using var q = PhysicsRayQueryParameters3D.Create(eye, eye + fwd * reach);
                var hit = world.DirectSpaceState.IntersectRay(q);
                if (hit.Count > 0 && hit["collider"].AsGodotObject() is IShootable shootable)
                    shootable.OnShot(hit["position"].AsVector3(), dmg);
            }
        }

        private void UpdateSealAura()
        {
            if (_viewRoot == null || !IsInstanceValid(_viewRoot)) return;
            bool cursed = Magic != null && Magic.State.CursedOn(_curSlot);
            int infusion = Magic != null ? Magic.State.InfusionOn(_curSlot) : -1;
            int key = cursed ? 999 : infusion;
            if (key == _appliedSealKey) return;
            _appliedSealKey = key;
            Color? col = SealColor(infusion, cursed);
            Material overlay = null;
            if (col is { } c)
            {
                if (_sealOverlayMat == null)
                {
                    Shader sh = ResourceLoader.Load<Shader>("res://Shaders/weapon_seal.gdshader");
                    if (sh != null) _sealOverlayMat = new ShaderMaterial { Shader = sh };
                }
                if (_sealOverlayMat != null)
                {
                    _sealOverlayMat.SetShaderParameter("seal_color", new Color(c.R, c.G, c.B, 1f));
                    _sealOverlayMat.SetShaderParameter("intensity", cursed ? 1.0f : 0.72f);
                    overlay = _sealOverlayMat;
                }
            }
            ApplyOverlayRecursive(_viewRoot, overlay);
        }

        private static void ApplyOverlayRecursive(Node root, Material overlay)
        {
            if (root is MeshInstance3D mi && mi.Name != "MuzzleFlash") mi.MaterialOverlay = overlay;
            foreach (Node child in root.GetChildren()) ApplyOverlayRecursive(child, overlay);
        }

        private static Color? SealColor(int infusion, bool cursed) => cursed ? new Color(1f, 0.18f, 0.22f) : infusion switch
        {
            12 => new Color(1f, 0.85f, 0.25f),   // Crit
            13 => new Color(0.85f, 0.08f, 0.10f), // Bleed
            14 => new Color(1f, 0.42f, 0.08f),   // Fire
            15 => new Color(0.32f, 0.95f, 0.22f), // Acid
            16 => new Color(0.35f, 0.82f, 1f),   // Lightning
            17 => new Color(0.55f, 0.92f, 1f),   // Frost
            _ => null
        };

        private void BeginReload()
        {
            WeaponSlot slot = _slots[_curSlot];
            WeaponDef d = ActiveDef;
            int cap = MagSizeFor(d, slot.Upgraded);
            ReloadTiming timing = d.style == ReloadStyle.Tube
                ? ReloadTiming.PerRound(d.shellTime, 0.25f, 0.25f, 0.65f)
                : ReloadTiming.Magazine(d.reload, d.reloadEmpty);

            bool wasEmpty = slot.State.Magazine == 0;
            if (slot.State.BeginReload(cap, timing))
            {
                _burstLeft = 0;
                OnPlaySound?.Invoke("magout", Vector3.Zero, 0.7f, 1f);
                if (wasEmpty && d.style != ReloadStyle.Tube)
                {
                    Camera3D cam = GetCamera?.Invoke();
                    if (cam != null && Shooter != null)
                    {
                        Mesh magMesh = (_magazine as MeshInstance3D)?.Mesh ?? FindFirstMesh(_magazine);
                        Material magMat = (_magazine as MeshInstance3D)?.GetActiveMaterial(0);
                        Shooter.SpawnDroppedMagazine(cam.GlobalPosition - cam.GlobalTransform.Basis.Y * 0.25f + cam.GlobalTransform.Basis.X * 0.12f,
                            cam.GlobalTransform.Basis.X * 0.8f - Vector3.Up * 1.4f, d.magUp, magMesh, magMat);
                    }
                }
            }
        }

        private static Mesh FindFirstMesh(Node root)
        {
            if (root == null || !IsInstanceValid(root)) return null;
            if (root is MeshInstance3D mi && mi.Mesh != null) return mi.Mesh;
            foreach (Node child in root.GetChildren())
                if (FindFirstMesh(child) is { } found) return found;
            return null;
        }

        private void FireRound()
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null) return;

            WeaponSlot slot = _slots[_curSlot];
            WeaponDef d = ActiveDef;
            bool cursed = Magic != null && Magic.State.CursedOn(_curSlot);
            bool ghost = Magic != null && Magic.State.GhostAmmo && (_rng.NextDouble() < 0.125);

            if (!cursed && !ghost)
            {
                if (!slot.State.ConsumeRound()) return;
            }

            float rateMult = (Magic != null ? Magic.State.RateMult : 1f) * Perks.RateMult;
            float interval = (60f / MathF.Max(1f, d.rpm)) / MathF.Max(0.2f, rateMult);
            slot.State.RecordShot(interval);
            if (d.cycle > 0f) slot.State.StartCycle(d.cycle);
            if (CurrentMode() == FireMode.Burst && _burstLeft <= 1)
                slot.State.DelayAfterBurst(interval + d.burstGap);

            OnShotFired?.Invoke();
            float sinceShot = _lastShotAge;
            _lastShotAge = 0f;
            _shotCounter++;
            _shotStreak++;
            _kickBack = MathF.Min(1.4f, 0.85f * d.kick);

            if (!d.suppressed) _loudShotMs = Time.GetTicksMsec();
            if (_muzzleLight != null && !d.suppressed)
            {
                _muzzleLight.Visible = true;
                _muzzleTimer = 0.055f;
            }
            // the stars: 13 cm times the weapon's flash, the cross one 0.82-1.15 of that, tinted white towards its colour (or active seal)
            int activeSeal = Magic != null ? Magic.State.InfusionOn(_curSlot) : -1;
            Color? sealTint = SealColor(activeSeal, cursed);
            Color flashCol = sealTint ?? new Color(d.flashColor.r, d.flashColor.g, d.flashColor.b);
            if (!d.suppressed && _flash != null && IsInstanceValid(_flash))
                _flash.Fire(0.13f * d.flash, Colors.White.Lerp(flashCol, 0.7f), 0.82f, 1.15f);

            // View recoil via Production.Weapons
            VehicleBikeRig bike = _riding ? GetBike?.Invoke() : null;
            float crouch = bike == null && IsCrouching != null && IsCrouching() ? 1f : 0f;
            float magicRecoil = Magic != null ? Magic.State.RecoilMult : 1f;
            bool breathHold = _adsBlend > 0.8f && d.zoom >= 3.9f && (IsSprinting?.Invoke() ?? false);
            float damping = WeaponRecoil.Damping(_adsBlend, crouch, magicRecoil) * (breathHold ? 0.65f : 1f);
            float rv = WeaponRecoil.Vertical(d, _shotStreak, damping);
            float rh = WeaponRecoil.Horizontal(d, _shotStreak, (float)(_rng.NextDouble() * 2.0 - 1.0), damping);
            _viewRecoil.Kick(rv, rh, d.recRecover);

            // Spread & bloom: the shared rule (wider when moving or in the air, tighter crouched; the first aimed shot
            // standing still is the tightest)
            Vector3 vel = GetPlayerVelocity != null ? GetPlayerVelocity() : Vector3.Zero;
            var stance = bike != null
                ? new AimStance(0f, bike.IsGrounded, false)
                : new AimStance(new Vector2(vel.X, vel.Z).Length(), IsGrounded?.Invoke() ?? true, crouch > 0f);
            float spreadMult = Magic != null ? Magic.State.SpreadMult : 1f;
            // from the saddle the cone widens with the speed, up to 1.9 times at full boost
            float rideMult = bike != null ? 1f + 0.9f * Math.Clamp(MathF.Abs(bike.CurrentSpeed) / MathF.Max(1f, bike.BoostSpeed), 0f, 1f) : 1f;
            float totalSpread = WeaponSpread.FirstShot(WeaponSpread.Degrees(d, stance, _adsBlend, _bloom, spreadMult, rideMult), sinceShot, _adsBlend, stance.Move);
            _bloom = MathF.Min(d.bloomMax, _bloom + d.bloomShot);

            // Audio
            if (d.soundEvery <= 1 || (_shotCounter % d.soundEvery) == 0)
                OnPlaySound?.Invoke(d.suppressed ? $"{d.snd}_sup" : d.snd, cam.GlobalPosition, 1f, 0.96f + (float)_rng.NextDouble() * 0.08f);

            // Volley execution via HitscanShooter
            if (Shooter != null)
            {
                Vector3 from = cam.GlobalPosition;
                Vector3 fwd = -cam.GlobalTransform.Basis.Z;
                Vector3 right = cam.GlobalTransform.Basis.X;
                Vector3 up = cam.GlobalTransform.Basis.Y;
                Vector3 muzzle = from + right * Mathf.Lerp(0.18f, 0.02f, _adsBlend) - up * 0.14f + fwd * 0.65f;
                bool isFlame = string.Equals(d.fx, "flame", StringComparison.OrdinalIgnoreCase);
                if (isFlame) ImpactFx.Of(this)?.FlameJet(muzzle, fwd);

                float upgDmg = slot.Upgraded ? UpgDamage : 1f;
                float cursedDmg = cursed ? 2.0f : 1f;
                float impactMult = Magic != null ? Magic.State.ImpactMult : 1f;
                int extraPierce = Magic != null ? Magic.State.ExtraPierce : 0;
                int activeInfusion = Magic != null ? Magic.State.InfusionOn(_curSlot) : -1;
                bool CritRoll() => (activeInfusion == 12 || cursed) && _rng.NextDouble() < 0.25;
                bool detonateRoll = Magic != null && Magic.State.Detonation && _rng.NextDouble() < 0.0625;
                Color tracerCol = isFlame ? new Color(1f, 0.48f, 0.10f, 0.28f)
                    : sealTint is { } st ? new Color(st.R, st.G, st.B, 0.92f)
                    : new Color(d.tracerColor.r, d.tracerColor.g, d.tracerColor.b, d.tracerColor.a);

                Shooter.ExecuteVolley(
                    from, fwd, muzzle, right, up,
                    Math.Max(1, d.pellets),
                    totalSpread,
                    d.cone,
                    d.rangeFar,
                    d.damage,
                    d.headMult * (Perks?.HeadMult ?? 1f),
                    d.rangeNear,
                    d.rangeFar,
                    d.farMult,
                    d.pierce + extraPierce,
                    d.pierceMult,
                    tracerCol,
                    d.tracerWidth,
                    d.tracerPellets,
                    d.beam,
                    d.casing,
                    excludeRid: bike?.GetRid(),
                    damageOverride: (enemy, rawDmg, isHead) =>
                    {
                        float hpFrac = enemy.MaxHealth > 0f ? enemy.Health / enemy.MaxHealth : 1f;
                        float exec = Magic != null ? Magic.State.ExecuteMult(hpFrac) : 1f;
                        float works = WorksDamage != null ? WorksDamage(enemy) : 1f;
                        float finalDmg = rawDmg * upgDmg * cursedDmg * impactMult * exec * works * (CritRoll() ? 2.5f : 1f);

                        bool willKill = (enemy.Health - finalDmg * enemy.DamageResistance * (enemy.IsCorroded ? 1.3f : 1f)) <= 0f;
                        CombatBridge?.ReportHitConfirmed(new DesertHitEvent(enemy.AimPoint, finalDmg, isHead, willKill));
                        return finalDmg;
                    },
                    sniperOverride: (sniper, rawDmg, isHead) =>
                    {
                        // the tower snipers take the same upgrades, and the same hit mark answers
                        float exec = Magic != null ? Magic.State.ExecuteMult(sniper.MaxHealth > 0f ? sniper.Health / sniper.MaxHealth : 1f) : 1f;
                        float finalDmg = rawDmg * upgDmg * cursedDmg * impactMult * exec * (CritRoll() ? 2.5f : 1f);
                        CombatBridge?.ReportHitConfirmed(new DesertHitEvent(sniper.AimPoint, finalDmg, isHead, sniper.Health - finalDmg <= 0f));
                        return finalDmg;
                    },
                    // the drawn seal marks whoever the bullet struck; one bullet in sixteen bursts where it arrives
                    afterHit: (struck, dmg) => Magic?.SealHit(struck, dmg, Math.Max(1, d.pellets), activeInfusion, cursed),
                    pelletEnd: end =>
                    {
                        if (!detonateRoll || from.DistanceSquaredTo(end) >= 150f * 150f) return;
                        detonateRoll = false;
                        Magic.SealBlast(end, d.damage);
                    });
            }
        }

        private void UpdateViewmodelPose(float dt)
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null) return;
            if (_viewRoot == null || !IsInstanceValid(_viewRoot)) { RebuildViewmodel(); return; }
            // on foot and in the saddle the eye is another camera: the gun goes with it
            if (_viewRoot.GetParent() != cam) _viewRoot.Reparent(cam, false);
            if (_muzzleLight != null && IsInstanceValid(_muzzleLight) && _muzzleLight.GetParent() != cam) _muzzleLight.Reparent(cam, false);

            WeaponSlot slot = _slots[_curSlot];
            WeaponDef d = ActiveDef;

            Vector3 vel = GetPlayerVelocity != null ? GetPlayerVelocity() : Vector3.Zero;
            float moveSpeed = new Vector2(vel.X, vel.Z).Length();

            // Unity's weapon: it breathes, trails the head on every step and drags behind a turn of the eye
            _breath += dt;
            float calm = (1f - 0.7f * _adsBlend) * MotionIntensity;
            float step = GetStepPhase?.Invoke() ?? (_bobPhase += dt * (4f + moveSpeed * 1.35f));
            float stride = Mathf.Clamp(moveSpeed / 5.5f, 0f, 1f) * (1f - 0.82f * _adsBlend) * MotionIntensity;
            Vector3 ahead = -cam.GlobalTransform.Basis.Z.Normalized();
            float lookYaw = Mathf.RadToDeg(Mathf.Atan2(ahead.X, ahead.Z)), lookPitch = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(ahead.Y, -1f, 1f)));
            // degrees turned to the right and up since the last frame
            Vector2 looked = _lookKnown ? new Vector2(Mathf.Wrap(lookYaw - _lastLookYaw, -180f, 180f), lookPitch - _lastLookPitch) : Vector2.Zero;
            (_lastLookYaw, _lastLookPitch, _lookKnown) = (lookYaw, lookPitch, true);
            _swayVx = (_swayVx + (-looked.X * 0.045f - _swayX) * 90f * dt) * MathF.Max(0f, 1f - 11f * dt);
            _swayVy = (_swayVy + (-looked.Y * 0.045f - _swayY) * 90f * dt) * MathF.Max(0f, 1f - 11f * dt);
            _swayX = Mathf.Clamp(_swayX + _swayVx * dt, -2.6f, 2.6f);
            _swayY = Mathf.Clamp(_swayY + _swayVy * dt, -2.6f, 2.6f);
            // reloading, the gun comes up a little and rolls to show the well (Unity's tilt)
            float reload = slot.State.IsReloading ? slot.State.ReloadProgress : -1f;
            var (tiltPos, tiltDegrees) = d.style switch
            {
                ReloadStyle.Tube => (new Vector3(-0.06f, -0.03f, 0.02f), new Vector3(8f, -30f, 38f)),
                ReloadStyle.Break => (new Vector3(-0.02f, -0.05f, 0f), new Vector3(6f, -8f, 18f)),
                _ => (new Vector3(-0.035f, -0.055f, 0.02f), new Vector3(15f, -10f, 22f)),
            };
            float tilt = reload < 0f ? 0f : d.style == ReloadStyle.Tube ? Band(reload, 0f, 0.12f) - Band(reload, 0.88f, 1f)
                : MathF.Sin(Mathf.Clamp(reload / 0.92f, 0f, 1f) * Mathf.Pi);
            float swapDip = _swapTimer > 0f ? 0.22f : (_equipTimer / MathF.Max(0.05f, d.drawTime)) * 0.18f;
            float knifeDip = _knifePlaying ? 0.28f : 0f;

            Vector3 pos = _hipPos.Lerp(_adsPos, _adsBlend);
            if (_inspectTimer > 0f)
            {
                float u = 1f - _inspectTimer / 2.6f;
                float k = MathF.Sin(Math.Clamp(u, 0f, 1f) * Mathf.Pi);
                pos += new Vector3(-0.07f * k, 0.04f * k, -0.05f * k);
                tiltDegrees += new Vector3(14f * k, -42f * k, 28f * k);
                tilt = MathF.Max(tilt, k);
            }
            float held = 1f - 0.7f * _adsBlend;
            pos.X += MathF.Sin(_breath * 1.7f) * 0.003f * calm + MathF.Sin(step) * 0.0065f * stride + _swayX * 0.0035f * held;
            pos.Y += MathF.Sin(_breath * 2.3f) * 0.0024f * calm - MathF.Cos(2f * step) * 0.0075f * stride + _swayY * 0.0035f * held;
            pos += tiltPos * tilt;
            pos.Y -= swapDip + knifeDip - _kickBack * 0.02f;
            pos.Z += _kickBack * 0.065f;
            pos.Y -= _stow * 0.5f;

            var turn = new Vector3(_kickBack * 0.12f, _hipYaw * (1f - _adsBlend), 0f) + tiltDegrees * (tilt * Mathf.Pi / 180f);
            turn += new Vector3(Mathf.DegToRad(-_swayY * (1f - 0.6f * _adsBlend)), Mathf.DegToRad(-_swayX * (1f - 0.6f * _adsBlend)),
                                Mathf.DegToRad(_swayX * 0.4f * (1f - _adsBlend)));
            if (_riding)
            {
                // held in one hand a little lower and to the right; put away it points down at the flank
                float k = _rideStow * _rideStow * (3f - 2f * _rideStow);
                pos += new Vector3(0.045f, -0.03f, 0.03f) + new Vector3(0.03f, -0.20f, 0.06f) * k;
                turn += new Vector3(Mathf.DegToRad(-32f * k), 0f, Mathf.DegToRad(11f * k));
            }

            if (_sprintBlend > 0.001f && !_riding)
            {
                // running: the weapon is lowered and turned across (Unity's numbers)
                float k = _sprintBlend * _sprintBlend * (3f - 2f * _sprintBlend);
                pos += new Vector3(0.045f, -0.065f, 0.03f) * k;
                turn += new Vector3(Mathf.DegToRad(10f), Mathf.DegToRad(-20f), Mathf.DegToRad(13f)) * k;
            }

            bool outside = IsThirdPerson?.Invoke() ?? false;
            SetScoped(d.zoom > 1.4f && _adsBlend > 0.92f && !outside && !(IsRidingOrBusy?.Invoke() ?? false));
            _viewRoot.Visible = _stow < 0.95f && !Scoped && !outside && !(_riding && _rideStow > 0.999f);
            _viewRoot.Position = pos;
            _viewRoot.Rotation = turn;
            if (_hideRightHandAds) _rightHand.Visible = _adsBlend < 0.55f;
            AnimateReload(d, reload);

            // the arms come from the body wherever the gun goes; the shoulders breathe, swing with the stride and take the kick
            float swing = MathF.Sin(step) * 0.007f * stride, kick = _kickBack * d.kick;
            var chest = new Vector3(0f, MathF.Sin(_breath * 2.3f) * 0.0022f * calm - MathF.Abs(MathF.Cos(step)) * 0.0045f * stride,
                                    MathF.Sin(_breath * 2.3f) * 0.001f * calm);
            _armRight?.Solve(cam, _stance, StraightStock(d) ? new Vector3(0.74f, -0.62f, 0.20f) : ViewArm.RightElbow,
                             chest + new Vector3(0f, 0.004f * kick, 0.022f * kick * (1f - 0.5f * _adsBlend) - swing));
            _armLeft?.Solve(cam, _stance, ViewArm.LeftElbow, chest + new Vector3(0f, 0.003f * kick, swing + 0.008f * kick));
            // the index goes to the trigger to fire or to aim, and back along the frame after
            bool squeezing = (_triggerHeld || _lastShotAge < 0.3f || _adsBlend > 0.35f) && !slot.State.IsReloading && _swapTimer <= 0f;
            _triggerFinger = Mathf.MoveToward(_triggerFinger, squeezing ? 1f : 0f, dt * (squeezing ? 10f : 3.5f));
            if (_armRight != null) _armRight.Trigger = _triggerFinger;

            if (_reticleMesh != null)
                _reticleMesh.Visible = _adsBlend > 0.45f;

            // the player rig owns the camera's field of view (it holds the chosen one): say what aiming needs
            float aimed = Math.Clamp(d.adsFov, 20f, 70f);
            float zoomed = Scoped ? Mathf.RadToDeg(2f * MathF.Atan(MathF.Tan(Mathf.DegToRad(aimed) * 0.5f) / d.zoom)) : 0f;
            OnViewField?.Invoke(aimed, zoomed, _aiming);
        }

        // ------------------------------------------------------------------ Knife Melee & Takedown
        private void BeginKnife()
        {
            _slots[_curSlot].State.CancelReload();
            _burstLeft = 0;
            _knifePlaying = true;
            _knifeTimer = 0f;
            _knifeHitDone = false;
            _knifeCombo++;
            OnPlaySound?.Invoke("knife_swish", Vector3.Zero, 0.7f, 1f);
            if (_knifeRoot != null) _knifeRoot.Visible = true;
        }

        private void TickKnife(float dt)
        {
            if (!_knifePlaying) return;
            _knifeTimer += dt;
            Camera3D cam = GetCamera?.Invoke();
            if (cam != null && _knifeRoot != null)
            {
                if (_knifeRoot.GetParent() != cam) _knifeRoot.Reparent(cam, false);
                float u = Math.Clamp(_knifeTimer / 0.46f, 0f, 1f);
                float thrust = MathF.Sin(u * Mathf.Pi);
                _knifeRoot.Position = new Vector3(0.24f - thrust * 0.16f, -(0.24f - thrust * 0.10f), -(0.28f + thrust * 0.42f));
                _knifeRoot.Rotation = new Vector3(-0.35f * thrust, (_knifeCombo & 1) == 0 ? 0.5f * thrust : 0f, 0f);
            }

            if (!_knifeHitDone && _knifeTimer >= 0.18f)
            {
                _knifeHitDone = true;
                ExecuteKnifeStrike();
            }

            if (_knifeTimer >= 0.46f)
            {
                _knifePlaying = false;
                _knifeCooldown = 0.08f;
                if (_knifeRoot != null) _knifeRoot.Visible = false;
            }
        }

        private void ExecuteKnifeStrike()
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null || GetEnemies == null) return;

            Vector3 eye = cam.GlobalPosition;
            Vector3 fwd = -cam.GlobalTransform.Basis.Z;
            EnemyRig best = null;
            float bestScore = float.MaxValue;
            bool bestSilent = false;

            foreach (EnemyRig e in GetEnemies())
            {
                if (e == null || e.IsDead) continue;
                Vector3 to = e.AimPoint - eye;
                float d = to.Length();
                bool behind = e.IsDormant && (-e.GlobalTransform.Basis.Z).Dot(fwd) > 0.25f;
                float reach = behind ? KnifeTakedownReach : KnifeStabReach;
                if (d > reach) continue;
                float ang = MathF.Acos(Math.Clamp(fwd.Dot(to / MathF.Max(0.01f, d)), -1f, 1f));
                if (ang > (behind ? 1.05f : 0.80f)) continue;
                float score = d + ang * 0.4f - (behind ? 0.6f : 0f);
                if (score < bestScore) { bestScore = score; best = e; bestSilent = behind; }
            }

            if (best == null)
            {
                KnifeSniper(eye, fwd);
                return;
            }

            OnPlaySound?.Invoke("knife_stab", best.AimPoint, bestSilent ? 0.6f : 1f, bestSilent ? 0.88f : 1f);
            float dmg = bestSilent ? best.Health + 50f : KnifeStabDamage;
            OnKnifeBlow?.Invoke(best, true);
            best.LastHitBy = Attacker;
            best.TakeMelee(dmg, best.AimPoint, fwd);
            OnKnifeBlow?.Invoke(best, false);
            float heal = best.IsDead ? Perks.BloodHeal(bestSilent ? PryingEyes.DamageSource.Takedown : PryingEyes.DamageSource.Knife) : 0f;
            if (heal > 0f) OnHealPlayer?.Invoke(heal);
            // the kill itself pays (Punti.Coltello), through the director
            if (bestSilent) OnToast?.Invoke("PRESA ALLE SPALLE");
            CombatBridge?.ReportHitConfirmed(new DesertHitEvent(best.AimPoint, dmg, false, best.IsDead));
        }

        /// <summary>A tower sniper within reach (one climbed up to).</summary>
        private void KnifeSniper(Vector3 eye, Vector3 fwd)
        {
            foreach (SniperRig s in GetSnipers?.Invoke() ?? Array.Empty<SniperRig>())
            {
                if (s == null || !IsInstanceValid(s) || s.IsDead) continue;
                Vector3 to = s.AimPoint - eye;
                float d = to.Length();
                if (d > KnifeStabReach || fwd.Dot(to / MathF.Max(0.01f, d)) < 0.7f) continue;
                OnPlaySound?.Invoke("knife_stab", s.AimPoint, 1f, 1f);
                s.LastHitBy = Attacker;
                s.MeleeBlow = true;
                s.TakeDamage(KnifeStabDamage);
                s.MeleeBlow = false;
                CombatBridge?.ReportHitConfirmed(new DesertHitEvent(s.AimPoint, KnifeStabDamage, false, s.IsDead));
                return;
            }
        }

        // ------------------------------------------------------------------ Equipment (Holy Water, Music Box, Mine)
        public void UseEquipment(int kind)
        {
            if (kind == 0 && Grenades > 0) { Grenades--; ThrowProjectile(0); }
            else if (kind == 1 && Lures > 0) { Lures--; ThrowProjectile(1); }
            else if (kind == 2 && Mines > 0) { Mines--; PlaceReliquaryMine(); }
            _equipCooldown = 0.65f;
        }

        private void ThrowProjectile(int kind)
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null || !IsInsideTree()) return;

            Vector3 origin = cam.GlobalPosition + cam.GlobalTransform.Basis.X * 0.16f - cam.GlobalTransform.Basis.Y * 0.10f - cam.GlobalTransform.Basis.Z * 0.45f;
            Vector3 pVel = GetPlayerVelocity != null ? GetPlayerVelocity() : Vector3.Zero;
            Vector3 vel = (-cam.GlobalTransform.Basis.Z) * 13f + Vector3.Up * 3.2f + pVel * 0.55f;

            var rb = new RigidBody3D
            {
                Name = kind == 0 ? Edition.T("Acquasanta") : "Carillon",
                Mass = 0.4f,
                LinearVelocity = vel,
                AngularVelocity = new Vector3(4f, 7f, -5f)
            };
            rb.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.08f } });
            rb.AddChild(new MeshInstance3D
            {
                Mesh = kind == 0 ? (Mesh)new SphereMesh { Radius = 0.09f, Height = 0.18f } : new BoxMesh { Size = new Vector3(0.14f, 0.09f, 0.11f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = kind == 0 ? new Color(0.55f, 0.80f, 1.0f) : new Color(0.75f, 0.52f, 0.22f),
                    EmissionEnabled = true,
                    Emission = kind == 0 ? new Color(0.35f, 0.72f, 1f) : new Color(1f, 0.75f, 0.4f),
                    EmissionEnergyMultiplier = 1.6f
                }
            });
            GetTree().Root.AddChild(rb);
            rb.GlobalPosition = origin;
            _thrown.Add(new ActiveThrown { Kind = kind, Body = rb });
            OnPlaySound?.Invoke("knife_swish", origin, 0.7f, 0.85f);
        }

        private void PlaceReliquaryMine()
        {
            if (!IsInsideTree()) return;
            Vector3 pos = GetPlayerPosition != null ? GetPlayerPosition() : GlobalPosition;
            Camera3D cam = GetCamera?.Invoke();
            Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : Vector3.Forward;
            fwd.Y = 0f;
            if (fwd.LengthSquared() > 0.001f) pos += fwd.Normalized() * 1.0f;

            while (_mines.Count >= 3)
            {
                DetonateMine(_mines[0]);
                _mines.RemoveAt(0);
            }

            var root = new Node3D { Name = "MinaReliquiario", Position = pos + Vector3.Up * 0.02f };
            var brass = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.56f, 0.22f), Metallic = 0.85f, Roughness = 0.35f };
            var dome = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.05f, 0.04f), EmissionEnabled = true, Emission = new Color(1f, 0.1f, 0.05f), EmissionEnergyMultiplier = 0f };
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.13f, Height = 0.03f }, MaterialOverride = brass });
            root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.03f, Height = 0.05f }, MaterialOverride = dome, Position = new Vector3(0f, 0.03f, 0f) });
            GetTree().Root.AddChild(root);
            _mines.Add(new ActiveMine { Node = root, DomeMat = dome });
            OnPlaySound?.Invoke("click", pos, 0.8f, 0.8f);
        }

        private void TickThrown(float dt)
        {
            float now = (float)Time.GetTicksMsec() / 1000f;
            _activeLures.RemoveAll(l => now > l.until);

            for (int i = _thrown.Count - 1; i >= 0; i--)
            {
                ActiveThrown t = _thrown[i];
                if (!IsInstanceValid(t.Body)) { _thrown.RemoveAt(i); continue; }
                t.Age += dt;

                if (t.Kind == 0)
                {
                    if (t.Age >= 2.0f)
                    {
                        ExplodeDevice(t.Body.GlobalPosition, HolyWaterTint, 5.0f, 420f, 90f, 30f);
                        t.Body.QueueFree();
                        _thrown.RemoveAt(i);
                    }
                }
                else
                {
                    if (t.PlayTime < 0f && (t.Age > 2.4f || (t.Age > 0.25f && t.Body.LinearVelocity.Length() < 0.35f)))
                    {
                        t.PlayTime = 0f;
                        t.LureActive = true;
                        _activeLures.Add((t.Body.GlobalPosition, now + 7.0f));
                        OnPlaySound?.Invoke("bell", t.Body.GlobalPosition, 0.8f, 1.35f);
                    }
                    if (t.PlayTime >= 0f)
                    {
                        t.PlayTime += dt;
                        if (t.PlayTime >= 7.0f)
                        {
                            ExplodeDevice(t.Body.GlobalPosition, MusicBoxTint, 5.0f, 650f, 150f, 30f);
                            t.Body.QueueFree();
                            _thrown.RemoveAt(i);
                        }
                    }
                }
            }
        }

        private void TickMines(float dt)
        {
            for (int i = _mines.Count - 1; i >= 0; i--)
            {
                ActiveMine m = _mines[i];
                if (!IsInstanceValid(m.Node)) { _mines.RemoveAt(i); continue; }
                m.Age += dt;

                if (m.Fuse >= 0f)
                {
                    m.Fuse += dt;
                    m.DomeMat.EmissionEnergyMultiplier = ((int)(m.Fuse * 30f) & 1) == 0 ? 3.5f : 0f;
                    if (m.Fuse >= 0.25f)
                    {
                        DetonateMine(m);
                        _mines.RemoveAt(i);
                    }
                    continue;
                }

                bool armed = m.Age >= 1.2f;
                m.DomeMat.EmissionEnergyMultiplier = armed
                    ? ((m.Age % 1.4f) < 0.08f ? 2.6f : 0f)
                    : ((m.Age % 0.5f) < 0.08f ? 1.2f : 0f);

                if (armed && GetEnemies != null)
                {
                    Vector3 mp = m.Node.GlobalPosition;
                    foreach (EnemyRig e in GetEnemies())
                    {
                        if (e == null || e.IsDead || e.IsFlying) continue;
                        if (mp.DistanceTo(e.GlobalPosition) <= 1.7f)
                        {
                            m.Fuse = 0f;
                            OnPlaySound?.Invoke("scope_tone", mp, 0.9f, 1.5f);
                            break;
                        }
                    }
                }
            }
        }

        private void DetonateMine(ActiveMine m)
        {
            if (IsInstanceValid(m.Node))
            {
                ExplodeDevice(m.Node.GlobalPosition, MineTint, 4.5f, 520f, 110f);
                m.Node.QueueFree();
            }
        }

        // the colour of each device's flash (Unity's HolyBurst)
        private static readonly Color HolyWaterTint = new(0.6f, 0.85f, 1f), MusicBoxTint = new(1f, 0.75f, 0.4f), MineTint = new(1f, 0.55f, 0.3f);

        private void ExplodeDevice(Vector3 pos, Color tint, float radius, float centerDmg, float edgeDmg, float selfDmg = 0f)
        {
            OnPlaySound?.Invoke("blast", pos, 1f, 0.95f);
            // a flash of the device's colour, sparks, a ring out to the radius, dust and grit
            if (IsInsideTree()) ImpactFx.Of(this)?.Blast(pos, radius, tint);
            // as in Unity: walls stop a blast; the mine never hurts a player, but everyone near feels it
            var space = GetWorld3D().DirectSpaceState;
            Vector3 from = pos + Vector3.Up * 0.3f;
            OnBlastNearPlayers?.Invoke(from, radius, selfDmg);

            if (GetEnemies == null) return;
            foreach (EnemyRig e in GetEnemies())
            {
                if (e == null || e.IsDead) continue;
                float d = pos.DistanceTo(e.AimPoint);
                if (d > radius || !DesertMagicController.ClearLine(space, from, e.AimPoint)) continue;
                float dmg = Mathf.Lerp(centerDmg, edgeDmg, d / radius);
                e.LastHitBy = Attacker;
                e.TakeDamage(dmg, false, e.AimPoint, e.AimPoint - pos, isBlast: true);
                CombatBridge?.ReportHitConfirmed(new DesertHitEvent(e.AimPoint, dmg, false, e.IsDead));
            }
            foreach (SniperRig s in GetSnipers?.Invoke() ?? Array.Empty<SniperRig>())
            {
                if (s == null || !IsInstanceValid(s) || s.IsDead) continue;
                float d = pos.DistanceTo(s.AimPoint);
                if (d > radius || !DesertMagicController.ClearLine(space, from, s.AimPoint)) continue;
                float dmg = Mathf.Lerp(centerDmg, edgeDmg, d / radius);
                s.LastHitBy = Attacker;
                s.TakeDamage(dmg);
                CombatBridge?.ReportHitConfirmed(new DesertHitEvent(s.AimPoint, dmg, false, s.IsDead));
            }
        }

        public DesertHudWeapon BuildHudWeapon()
        {
            WeaponSlot slot = _slots[_curSlot];
            WeaponDef d = ActiveDef;
            int activeInf = Magic != null ? Magic.State.InfusionOn(_curSlot) : -1;
            float infLeft = (Magic != null && activeInf >= 0) ? Magic.State.SlotInfusionLeft[_curSlot] : 0f;
            string eqName = ActiveEquipmentIndex switch
            {
                1 => "Carillon",
                2 => "Mina",
                _ => Edition.T("Acquasanta")
            };
            int eqCount = ActiveEquipmentIndex switch
            {
                1 => Lures,
                2 => Mines,
                _ => Grenades
            };

            if (_cutlassActive)
                return new DesertHudWeapon(
                    2,
                    "cutlass",
                    "Sciabola d'abbordaggio",
                    3,
                    0,
                    0,
                    0,
                    false,
                    0f,
                    10f,
                    false,
                    IsBlockingCutlass ? "PARATA" : "LAMA",
                    false,
                    -1,
                    0f,
                    eqName,
                    eqCount,
                    Grenades, Lures, Mines);

            return new DesertHudWeapon(
                _curSlot,
                d.id,
                d.name,
                d.grade,
                slot.State.Magazine,
                MagSizeFor(d, slot.Upgraded),
                slot.State.Reserve,
                slot.State.IsReloading,
                slot.State.ReloadProgress,
                CrosshairGap(),
                IsAds || (_riding ? _rideStow > 0.5f : IsRidingOrBusy?.Invoke() ?? false),   // no crosshair with the gun away
                d.ModeLabel(CurrentMode()),
                slot.Upgraded,
                activeInf,
                infLeft,
                eqName,
                eqCount,
                Grenades, Lures, Mines);
        }
    }
}
