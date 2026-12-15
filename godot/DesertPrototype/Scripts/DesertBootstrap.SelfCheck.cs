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
    // The self-check the game runs on itself (-autotest): the parts, in the order they run.
    public partial class DesertBootstrap
    {
        // ------------------------------------------------------------------ Self-check (-autotest)

        private async void RunSelfCheckAndQuit()
        {
            try
            {
                CheckCatalog();
                CheckSaves();
                CheckCathedralEconomy();
                CheckCoopIslandAndParkour();
                await CheckVehicles();
                _enemies.Recasting = false;   // the old kinds, each as itself (Pirati dei Kalewi recasts them: CheckCorsairs)
                CheckWeaponsMagicAndEnemies();
                _enemies.Recasting = true;
                await CheckDungeonRun();
                _enemies.Recasting = false;
                await CheckSandAndEnemies();
                _enemies.Recasting = true;
                await CheckCorsairs();
                await CheckWorldAndCharacters();
                await CheckSkyAir();
                await CheckSkyGuns();
                await CheckSkyShips();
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

        private void CheckCatalog()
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
        }

        private void CheckSaves()
        {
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
        }

        private void CheckCathedralEconomy()
        {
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
        }

        private void CheckCoopIslandAndParkour()
        {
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
        }

        private async System.Threading.Tasks.Task CheckVehicles()
        {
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
        }

        private void CheckWeaponsMagicAndEnemies()
        {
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
        }

        private async System.Threading.Tasks.Task CheckDungeonRun()
        {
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

                    // each counted once: the drowned bones of the pirate edition take a second blow to stay down
                    var born = new HashSet<EnemyRig>();
                    int cleared = _dungeonController.CurrentRun.WavesCleared;
                    for (int guard = 0; guard < 200 && _dungeonController.CurrentRun.WavesCleared == cleared; guard++)
                    {
                        var alive = new List<EnemyRig>(_dungeonController.Wave);
                        Require(alive.Count <= _dungeonController.WaveCap, $"Level {level} wave {w}: more alive than the cap");
                        born.UnionWith(alive);
                        foreach (var e in alive) e.TakeDamage(99999f);
                        _dungeonController.TickWaves(1f);
                    }
                    Require(born.Count == target, $"Level {level} wave {w}: {born.Count} enemies in all, expected {target}");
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
        }

        private async System.Threading.Tasks.Task CheckSandAndEnemies()
        {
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
        }

        private async System.Threading.Tasks.Task CheckWorldAndCharacters()
        {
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
        }

        private static void Require(bool cond, string message)
        {
            if (!cond) throw new InvalidOperationException(message);
        }
    }
}
