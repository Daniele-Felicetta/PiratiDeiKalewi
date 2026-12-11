using System;
using System.Collections.Generic;
using Godot;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// Ground/material surface categories shared across terrain, sites, footsteps, and tire tracks.
    /// </summary>
    public enum DesertSurfaceKind
    {
        Sand = 0,
        Stone = 1,
        Wood = 2,
        Metal = 3,
        Water = 4,
        Ice = 5,
        Meadow = 6,
        Forest = 7,
        Carpet = 8
    }

    /// <summary>
    /// Shared atmospheric &amp; time-of-day read-only state driven by M2 (DesertAtmosphere / SkyRig)
    /// and consumed by terrain/prop shaders, M3 sites, M4 player/vehicles, M5 audio/VFX, and M6 HUD.
    /// </summary>
    public interface IDesertAtmosphereState
    {
        float Hour { get; }
        int Day { get; }
        float Daylight { get; }
        float Twilight { get; }
        float Night { get; }
        float WindIntensity { get; }
        float GustIntensity { get; }
        float StormIntensity { get; }
        Vector2 WindDirection { get; }
        float CloudShadow { get; }
        Vector3 SunDirection { get; }
        bool Indoor { get; }
        bool Underwater { get; }

        /// <summary>What the sun, the sky and the night do to anything pale hanging in the air (dust, smoke, spray).</summary>
        Color LightTint { get; }

        /// <summary>Raised when the clock crosses midnight into a new day (1-based display day).</summary>
        event Action<int> OnDayRollover;
    }

    /// <summary>
    /// World queries, sanctuary checks, scatter clearing, economy/bank mutations, and dungeon state
    /// exposed by M3 (Terrain/Sites/CathedralWorks/Dungeon) and consumed by M4/M5/M6.
    /// </summary>
    public interface IDesertWorldServices
    {
        float GetGroundHeight(float x, float z);
        float? GetWaterSurfaceY(Vector3 worldPos);
        Biome GetBiomeAt(float x, float z);
        DesertSurfaceKind GetSurfaceAt(Vector3 worldPos);
        void KeepSandClear(Vector3 worldPos, float radius);
        bool IsInSanctuary(Vector3 worldPos);

        int BankOboli { get; }
        int RunPoints { get; }
        bool TrySpendPoints(int amount);
        void AddPoints(int amount);
        void DepositOboli(int amount);
        void DepositResource(string resourceId, int amount);
        void RenewFloorAllowances();

        void RecordBossDown(string bossId);
        bool IsBossDown(string bossId);
    }

    /// <summary>
    /// Motion/island event bus emitted by M4 (PlayerRig, ParkourMotor, SwimMotor, VehicleBikeRig,
    /// PlaneRig, DesertIslandSystem) and consumed by M5 (audio/footprints/VFX) and M6 (HUD/camera).
    /// </summary>
    public sealed class DesertMotionEvents
    {
        public event Action<Vector3, DesertSurfaceKind, bool, bool> OnFootstep;   // where, on what, running, crouched
        public event Action<Vector3, DesertSurfaceKind, float> OnLanded;
        public event Action<Vector3, bool> OnSwimStroke;
        public event Action<bool, float> OnGlideStateChanged;
        public event Action<bool> OnGrappleChanged;
        public event Action<float, bool, bool> OnVehicleTick;
        public event Action<Vector3, float> OnVehicleImpact;
        public event Action OnIslandRecallRequested;

        public Node3D IslandCarrierNode { get; set; }
        public bool IsPlayerInIslandBay { get; set; }

        public void EmitFootstep(Vector3 worldPos, DesertSurfaceKind surface, bool sprinting, bool crouched = false) =>
            OnFootstep?.Invoke(worldPos, surface, sprinting, crouched);

        public void EmitLanded(Vector3 worldPos, DesertSurfaceKind surface, float impactSpeed) =>
            OnLanded?.Invoke(worldPos, surface, impactSpeed);

        public void EmitSwimStroke(Vector3 worldPos, bool underwater) =>
            OnSwimStroke?.Invoke(worldPos, underwater);

        public void EmitGlideStateChanged(bool gliding, float airspeed) =>
            OnGlideStateChanged?.Invoke(gliding, airspeed);

        public void EmitGrappleChanged(bool attached) =>
            OnGrappleChanged?.Invoke(attached);

        public void EmitVehicleTick(float speedMps, bool boosting, bool crashing) =>
            OnVehicleTick?.Invoke(speedMps, boosting, crashing);

        public void EmitVehicleImpact(Vector3 worldPos, float speedMps) =>
            OnVehicleImpact?.Invoke(worldPos, speedMps);

        public void RequestIslandRecall() =>
            OnIslandRecallRequested?.Invoke();
    }

    public readonly struct DesertHudVitals
    {
        public readonly float Health;
        public readonly float MaxHealth;
        public readonly float Shield;
        public readonly float DamageTrail;
        public readonly float Stamina;
        public readonly bool IsDead;
        public readonly float MaxShield;

        public DesertHudVitals(
            float health, float maxHealth, float shield, float damageTrail,
            float stamina, bool isDead, float maxShield = 50f)
        {
            MaxShield = maxShield;
            Health = health;
            MaxHealth = maxHealth;
            Shield = shield;
            DamageTrail = damageTrail;
            Stamina = stamina;
            IsDead = isDead;
        }
    }

    public readonly struct DesertHudWeapon
    {
        public readonly int Slot;
        public readonly string WeaponId;
        public readonly string WeaponName;
        public readonly int Grade;
        public readonly int Mag;
        public readonly int MagSize;
        public readonly int Reserve;
        public readonly bool IsReloading;
        public readonly float ReloadProgress;
        public readonly float CrosshairGap;
        public readonly bool IsAds;
        public readonly string FireModeLabel;
        public readonly bool Consecrated;
        public readonly int ActiveInfusionNode;
        public readonly float ActiveInfusionRemaining;
        public readonly string ActiveEquipmentName;
        public readonly int EquipmentCount;
        public readonly int HolyWater, Lures, Mines;

        public DesertHudWeapon(
            int slot, string weaponId, string weaponName, int grade,
            int mag, int magSize, int reserve, bool isReloading, float reloadProgress,
            float crosshairGap, bool isAds, string fireModeLabel, bool consecrated,
            int activeInfusionNode, float activeInfusionRemaining,
            string activeEquipmentName, int equipmentCount, int holyWater = 0, int lures = 0, int mines = 0)
        {
            Slot = slot;
            WeaponId = weaponId;
            WeaponName = weaponName;
            Grade = grade;
            Mag = mag;
            MagSize = magSize;
            Reserve = reserve;
            IsReloading = isReloading;
            ReloadProgress = reloadProgress;
            CrosshairGap = crosshairGap;
            IsAds = isAds;
            FireModeLabel = fireModeLabel;
            Consecrated = consecrated;
            ActiveInfusionNode = activeInfusionNode;
            ActiveInfusionRemaining = activeInfusionRemaining;
            ActiveEquipmentName = activeEquipmentName;
            EquipmentCount = equipmentCount;
            HolyWater = holyWater;
            Lures = lures;
            Mines = mines;
        }
    }

    public readonly struct DesertHudMagic
    {
        public readonly float Essence;
        public readonly float EssenceMax;
        public readonly int SelectedSpellNode;
        public readonly string SpellName;
        public readonly float SpellCooldownFrac;
        public readonly int SelectedInfusionNode;
        public readonly string InfusionName;
        public readonly float InfusionCooldownFrac;
        public readonly float EssenzaLeft;
        public readonly float CursedLeft;

        public DesertHudMagic(
            float essence, float essenceMax,
            int selectedSpellNode, string spellName, float spellCooldownFrac,
            int selectedInfusionNode, string infusionName, float infusionCooldownFrac,
            float essenzaLeft, float cursedLeft)
        {
            Essence = essence;
            EssenceMax = essenceMax;
            SelectedSpellNode = selectedSpellNode;
            SpellName = spellName;
            SpellCooldownFrac = spellCooldownFrac;
            SelectedInfusionNode = selectedInfusionNode;
            InfusionName = infusionName;
            InfusionCooldownFrac = infusionCooldownFrac;
            EssenzaLeft = essenzaLeft;
            CursedLeft = cursedLeft;
        }
    }

    public readonly struct DesertHudBoss
    {
        public readonly bool Visible;
        public readonly string Name;
        public readonly float Health;
        public readonly float MaxHealth;

        public DesertHudBoss(bool visible, string name, float health, float maxHealth)
        {
            Visible = visible;
            Name = name;
            Health = health;
            MaxHealth = maxHealth;
        }
    }

    public readonly struct DesertHudObjective
    {
        public readonly string Line1;
        public readonly string Line2;
        public readonly int DayNumber;
        public readonly float Hour;
        public readonly string BiomeLabel;
        public readonly bool ShowHomeArrow;
        public readonly float HomeAngleRad;
        public readonly float HomeDistanceM;
        public readonly int Points;
        public readonly int Oboli;
        public readonly int Kills;

        public DesertHudObjective(
            string line1, string line2, int dayNumber, float hour, string biomeLabel,
            bool showHomeArrow, float homeAngleRad, float homeDistanceM,
            int points, int oboli, int kills)
        {
            Line1 = line1;
            Line2 = line2;
            DayNumber = dayNumber;
            Hour = hour;
            BiomeLabel = biomeLabel;
            ShowHomeArrow = showHomeArrow;
            HomeAngleRad = homeAngleRad;
            HomeDistanceM = homeDistanceM;
            Points = points;
            Oboli = oboli;
            Kills = kills;
        }
    }

    /// <summary>
    /// Telemetry feed read by M6 (DesertHudController, GameHud, SpeedometerHud, MinimapHud, BigMapHud).
    /// </summary>
    public interface IDesertHudDataSource
    {
        DesertHudVitals Vitals { get; }
        DesertHudWeapon Weapon { get; }
        DesertHudMagic Magic { get; }
        DesertHudBoss Boss { get; }
        DesertHudObjective Objective { get; }

        Vector3 PlayerPosition { get; }
        float PlayerYawRad { get; }
        bool IsRidingBike { get; }
        bool IsFlyingPlane { get; }
        float VehicleSpeedMps { get; }
        float VehicleMaxSpeedMps { get; }
        bool VehicleBoosting { get; }
        bool VehicleReversing { get; }
        float AltitudeMeters { get; }

        Vector3 IslandPosition { get; }
        float IslandYawRad { get; }
        /// <summary>Pirati dei Kalewi: the other islands of the sky, where each is and whether it has been taken.</summary>
        IReadOnlyList<(Vector2 xz, bool taken)> SkyIslands { get; }
        IReadOnlyList<Vector3> ParkedBikePositions { get; }
        IReadOnlyList<Vector3> AwakeEnemyPositions { get; }
        IReadOnlyList<Vector3> CompanionPositions { get; }
    }

    public readonly struct DesertHitEvent
    {
        public readonly Vector3 WorldPos;
        public readonly float Damage;
        public readonly bool IsHeadshot;
        public readonly bool IsKill;

        public DesertHitEvent(Vector3 worldPos, float damage, bool isHeadshot, bool isKill)
        {
            WorldPos = worldPos;
            Damage = damage;
            IsHeadshot = isHeadshot;
            IsKill = isKill;
        }
    }

    public readonly struct DesertDamageEvent
    {
        public readonly Vector3 AttackerWorldPos;
        public readonly float Damage;

        public DesertDamageEvent(Vector3 attackerWorldPos, float damage)
        {
            AttackerWorldPos = attackerWorldPos;
            Damage = damage;
        }
    }

    /// <summary>
    /// Combat/HUD/Co-op event bridge decoupling M5 (weapons/enemies) from M6 (HUD/coop).
    /// </summary>
    public interface IDesertCombatBridge
    {
        event Action<DesertHitEvent> OnHitConfirmed;
        event Action<DesertDamageEvent> OnPlayerDamaged;
        event Action<string, Vector3, bool> OnRemoteEnemySync;

        void ReportHitConfirmed(DesertHitEvent hit);
        void ReportPlayerDamaged(DesertDamageEvent dmg);
        void ReportEnemyState(string enemyId, Vector3 pos, bool dead);
    }
}
