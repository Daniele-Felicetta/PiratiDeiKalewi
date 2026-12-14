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
    // The parts of the self-check about the world: benches, the catacombs' wares and ways, garrisons, the bestiary.
    public partial class DesertBootstrap
    {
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

        /// <summary>Self-check: a level of the catacombs has its weapon boards and its chest, and both can be bought from.</summary>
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

        /// <summary>Every kind has a body whose head can be hit; the stone one barely chips; the plague bursts into a
        /// cloud; the Sentinel shoots; the Maschera whistles once.</summary>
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

            // the jellyfish is alive: its bell pulses (the rim comes and goes), no bone runs off, and its front leads
            EnemyRig jelly = _enemies.SpawnEnemy("Medusa", Ahead(8f, 3f), dormant: true);
            await Physics(2);
            DesertJellyRig medusa = DesertJellyRig.Of(jelly);
            Require(medusa != null && medusa.Bound, "The jellyfish has no rig on its bones");
            float rimLow = float.MaxValue, rimHigh = 0f;
            for (double waited = 0; waited < 1.0; waited += GetProcessDeltaTime())
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                rimLow = MathF.Min(rimLow, medusa.RimRadius());
                rimHigh = MathF.Max(rimHigh, medusa.RimRadius());
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 60; i++) medusa.Tick(1f / 60f);
            double stepMs = watch.Elapsed.TotalMilliseconds / 60.0;
            Require(rimHigh - rimLow > 0.02f && medusa.AllFinite(),
                $"The jellyfish's bell is still or its bones ran off: rim {rimLow:F3}..{rimHigh:F3} m, finite {medusa.AllFinite()}");
            Require(medusa.FacesItsFlight(), "The jellyfish flies with its back in front");
            GD.Print($"AUTOTEST: the jellyfish pulses, rim {rimLow:F3}..{rimHigh:F3} m in a second, {medusa.BoneCount} bones finite, a step {stepMs:F2} ms");
            _enemies.Despawn(jelly);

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

            // the feel of a blow and of a fall: a hit lays a light over the body that is gone within a third of a second;
            // the leaper springs off the ground at its quarry; a flyer killed in the air comes down hard and raises dust
            EnemyRig lit = _enemies.SpawnEnemy("Monaco", Ahead(12f, 0.05f), dormant: true);
            await Physics(2);
            int Overlaid() => lit.FindChildren("*", "GeometryInstance3D", true, false).OfType<GeometryInstance3D>().Count(g => g.MaterialOverlay != null);
            lit.TakeDamage(1f, false, lit.AimPoint, Vector3.Forward);
            int lightOn = Overlaid();
            await Physics(20);
            int lightAfter = Overlaid();
            Require(lightOn > 0 && lightAfter == 0, $"A hit's light lay on {lightOn} meshes, and on {lightAfter} a third of a second later");
            _enemies.Despawn(lit);

            EnemyRig leaper = _enemies.SpawnEnemy("Flagellante", Ahead(6f, 0.05f), dormant: false);
            int leaps = 0, since = -1;
            var spring = leaper.OnLeap;
            leaper.OnLeap = r => { leaps++; spring?.Invoke(r); };
            await Physics(3);
            float floor = leaper.GlobalPosition.Y, rose = 0f;
            for (int f = 0; f < 420 && since < 50; f++)
            {
                await Physics(1);
                if (leaps == 0) continue;
                since++;
                rose = MathF.Max(rose, leaper.GlobalPosition.Y - floor);
            }
            Require(leaps > 0 && rose > 0.25f, $"The leaper never sprang ({leaps} leaps, {rose:F2} m off the ground)");
            Require(leaper.IsOnFloor(), "The leaper did not come down from its leap");
            _enemies.Despawn(leaper);

            EnemyRig bird = _enemies.SpawnEnemy("Occhio", Ahead(10f, 4f), dormant: true);
            float landed = -1f;
            var down = bird.OnBodyLanded;
            bird.OnBodyLanded = (r, at, speed) => { landed = speed; down?.Invoke(r, at, speed); };
            await Physics(2);
            bird.TakeDamage(99999f, false, bird.AimPoint, Vector3.Forward);
            for (int f = 0; f < 150 && landed < 0f; f++) await Physics(1);
            Require(landed > 3f, $"A flyer killed 4 m up did not come down hard ({landed:F1} m/s)");
            GD.Print($"AUTOTEST: a hit lights {lightOn} meshes and fades, the leaper sprang {rose:F2} m, a {Edition.T("Occhio")} shot down fell at {landed:F1} m/s");

            _enemies.ClearAll();
            await Physics(2);
            Require(!_enemies.GetChildren().OfType<DesertBolt>().Any() && !_enemies.GetChildren().OfType<DesertToxicCloud>().Any(),
                "Bolts or clouds survived the clearing");
        }
    }
}
