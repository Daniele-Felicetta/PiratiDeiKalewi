using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GodotKit;
using PryingEyes;
using PryingEyes.Combat;

namespace DesertPrototype
{
    // The self-check of Pirati dei Kalewi's own enemies (Rules/Combat/Corsairs.cs): the old kinds come as them, each has a
    // body whose head can be hit, and each trick works in the world.
    public partial class DesertBootstrap
    {
        private async Task CheckCorsairs()
        {
            if (!Edition.Pirate) return;
            async Task Physics(int frames)
            {
                for (int f = 0; f < frames; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            async Task<bool> Until(Func<bool> done, float seconds)
            {
                for (int f = 0; f < seconds * Engine.PhysicsTicksPerSecond && !done(); f++) await Physics(1);
                return done();
            }
            Vector3 Ahead(float metres, float above, float aside = 0f)
            {
                Vector3 p = _player.GlobalPosition + new Vector3(aside, 0f, metres);
                p.Y = _worldRouter.GetGroundHeight(p.X, p.Z) + above;
                return p;
            }

            _enemies.ClearAll();
            _enemies.Recasting = true;
            _p1.Invulnerable = true;   // the tricks are watched, not suffered

            // the old kinds come as corsairs; the boss stays
            EnemyRig asked = _enemies.SpawnEnemy("Monaco", Ahead(20f, 0.05f), dormant: true);
            EnemyRig boss = _enemies.SpawnEnemy("Cardinale", Ahead(30f, 0.05f), dormant: true);
            Require(Corsairs.IsCorsair(asked.ArchetypeName), $"A monk asked for on the sand came as {asked.ArchetypeName}");
            Require(boss.ArchetypeName == "Cardinale", "The Cardinal was recast");
            _enemies.ClearAll();

            // every body can be seen and its head hit
            var shooter = new HitscanShooter();
            AddChild(shooter);
            bool head = false;
            shooter.OnHitDetailed = shot => head = shot.IsHeadshot;
            int Fire(Vector3 from, Vector3 at)
            {
                head = false;
                return shooter.ExecuteVolley(from, (at - from).Normalized(), from, Vector3.Right, Vector3.Up, 1, 0f, 0f, 20f,
                    1f, 2f, 20f, 20f, 1f, 0, 1f, Colors.White, 0.01f, 0, false, "none", _player.GetRid());
            }
            foreach (string kind in Corsairs.Kinds)
            {
                if (kind == Corsairs.Shark) continue;   // under the sand; below
                bool flies = Corsairs.Flies(kind);
                EnemyRig rig = _enemies.SpawnEnemy(kind, Ahead(14f, flies ? 3f : 0.05f), dormant: kind != Corsairs.Drowned);
                await Physics(kind == Corsairs.Drowned ? 100 : 4);   // the drowned come up out of the sand first
                int meshes = rig.FindChildren("*", "MeshInstance3D", true, false).Count;
                Require(meshes > 5, $"{kind} has no body to see ({meshes} meshes)");
                Vector3 skull = rig.HeadPoint, front = new(0f, 0f, -2.5f);
                Require(Fire(skull + front, skull) == 1 && head, $"A shot at the head of {kind} is not a headshot");
                if (!flies)
                {
                    Vector3 shin = rig.GlobalPosition + Vector3.Up * 0.35f;
                    Require(Fire(shin + front, shin) == 1 && !head, $"A shot at the legs of {kind} is a headshot or a miss");
                }
                _enemies.Despawn(rig);
            }

            // the shark: no bullet finds it under the sand; it breaches, bites, and lies open to every shot
            EnemyRig shark = _enemies.SpawnEnemy(Corsairs.Shark, Ahead(9f, 0.05f), dormant: false);
            int bites = 0;
            var bite = shark.OnAttackHit;
            shark.OnAttackHit = d => { bites++; bite?.Invoke(d); };
            await Physics(10);
            Require(shark.Buried, "The shark is not under the sand");
            Require(Fire(shark.AimPoint + new Vector3(0f, 0f, -2.5f), shark.AimPoint) == 0, "A bullet found the shark under the sand");
            bool exposed = await Until(() => shark.Exposed, 12f);
            Require(exposed && bites > 0, $"The shark never breached at its quarry ({bites} bites, out {exposed})");
            Require(Fire(shark.AimPoint + new Vector3(0f, 1.5f, -2.5f), shark.AimPoint) == 1, "The shark out on the sand cannot be shot");
            _enemies.Despawn(shark);

            // the drowned get up after a shot to the body, not after one to the skull
            EnemyRig bones = _enemies.SpawnEnemy(Corsairs.Drowned, Ahead(12f, 0.05f), dormant: false);
            await Physics(100);
            bones.TakeDamage(99999f, false, bones.AimPoint, Vector3.Forward);
            Require(!bones.IsDead, "Bones shot in the body died for good");
            bool up = await Until(() => bones.Fallen <= 0.01f && bones.Health > 1f, Corsairs.ReviveDelay + 3f);
            Require(up && bones.Health <= bones.MaxHealth * Corsairs.ReviveHealth + 0.1f, $"The bones did not get up weaker ({bones.Health:F0}/{bones.MaxHealth:F0})");
            bones.TakeDamage(99999f, true, bones.HeadPoint, Vector3.Forward);
            Require(bones.IsDead, "A shot to the skull did not finish the bones");
            EnemyRig heap = _enemies.SpawnEnemy(Corsairs.Drowned, Ahead(12f, 0.05f, 2f), dormant: false);
            await Physics(100);
            heap.TakeDamage(99999f, false, heap.AimPoint, Vector3.Forward);
            heap.TakeDamage(1f, false, heap.AimPoint, Vector3.Forward);
            Require(heap.IsDead, "A blow on the heap of bones did not finish it");
            _enemies.ClearAll();

            // the keg: shot, it blows up its mates; left alone it runs in and goes off by itself
            EnemyRig keg = _enemies.SpawnEnemy(Corsairs.Keg, Ahead(16f, 0.05f), dormant: true);
            EnemyRig mate = _enemies.SpawnEnemy(Corsairs.Boarder, Ahead(16f, 0.05f, 1.5f), dormant: true);
            await Physics(4);
            float before = mate.Health;
            keg.TakeDamage(99999f);
            Require(mate.IsDead || mate.Health < before, "The keg's blast hurt nobody");
            _enemies.ClearAll();
            EnemyRig runner = _enemies.SpawnEnemy(Corsairs.Keg, Ahead(7f, 0.05f), dormant: false);
            bool lit = await Until(() => !IsInstanceValid(runner) || runner.IsDead, 8f);
            Require(lit && (!IsInstanceValid(runner) || runner.BurstOnItsOwn), "The powder monkey never set his keg off by himself");
            _enemies.ClearAll();

            // the harpoon flies and its line comes back
            EnemyRig harpooner = _enemies.SpawnEnemy(Corsairs.Harpooner, Ahead(10f, 0.05f), dormant: false);
            bool thrown = await Until(() => _enemies.GetChildren().OfType<DesertHarpoon>().Any(), 8f);
            Require(thrown, "The harpooner never threw");
            bool back = await Until(() => !harpooner.LineOut && !_enemies.GetChildren().OfType<DesertHarpoon>().Any(), 4f);
            Require(back, "The harpoon's line never came back in");
            _enemies.ClearAll();
            Vector3 was = _player.GlobalPosition;
            _player.Yank(new Vector3(0f, 1f, 10f), 0.3f);
            await Physics(30);
            float hauled = new Vector2(_player.GlobalPosition.X - was.X, _player.GlobalPosition.Z - was.Z).Length();
            Require(hauled > 1.2f, $"A haul moved the player {hauled:F2} m");
            _player.Teleport(was);

            // the grenadier lobs a bomb that goes off
            EnemyRig grenadier = _enemies.SpawnEnemy(Corsairs.Grenadier, Ahead(13f, 0.05f), dormant: false);
            bool lobbed = await Until(() => _enemies.GetChildren().OfType<DesertBomb>().Any(), 8f);
            Require(lobbed, "The grenadier never threw a bomb");
            bool burst = await Until(() => !_enemies.GetChildren().OfType<DesertBomb>().Any(), Corsairs.BombFuse + 1f);
            Require(burst, "The bomb never went off");
            _enemies.ClearAll();

            // the boarder comes down his rope and stands; the parrot cries out its quarry
            EnemyRig boarder = _enemies.SpawnEnemy(Corsairs.Boarder, Ahead(9f, 16f), dormant: false);
            boarder.DropIn();
            bool down = await Until(() => !boarder.Dropping, 5f);
            Require(down && boarder.IsOnFloor() && boarder.Strikes == 2, "The boarder did not come down his rope onto his feet");
            EnemyRig parrot = _enemies.SpawnEnemy(Corsairs.Parrot, Ahead(8f, 3f), dormant: false);
            int cries = 0;
            var cry = parrot.OnSpotted;
            parrot.OnSpotted = r => { cries++; cry?.Invoke(r); };
            bool cried = await Until(() => cries > 0, 6f);
            Require(cried, "The lookout never cried out");
            GD.Print($"AUTOTEST: corsairs: the shark bit {bites} times and lay open, the bones got up at {bones.MaxHealth * Corsairs.ReviveHealth:F0}, " +
                     $"the keg went off, the harpoon flew and came back (a haul moves {hauled:F1} m), a bomb burst, a boarder came down, the parrot cried");

            shooter.QueueFree();
            _enemies.ClearAll();
            await Physics(2);
            Require(!_enemies.GetChildren().OfType<DesertBomb>().Any() && !_enemies.GetChildren().OfType<DesertHarpoon>().Any(),
                "Bombs or harpoons survived the clearing");
            _p1.Invulnerable = false;
        }
    }
}
