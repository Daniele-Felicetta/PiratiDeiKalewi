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
    }
}
