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
                    {
                        foreach (var isle in _b._skyIslands.Isles)
                            _sky.Add((new Vector2(isle.Plan.x, isle.Plan.z), DesertSkyIslandSystem.IsTaken(isle.Plan)));
                        foreach (Vector2 wreck in _b._skyIslands.ActiveWrecks)
                            _sky.Add((wreck, false));
                    }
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
