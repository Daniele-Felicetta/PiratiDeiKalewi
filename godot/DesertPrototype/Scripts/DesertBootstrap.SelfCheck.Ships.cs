using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GodotKit;
using PryingEyes;
using PryingEyes.Deserto;
using S = PryingEyes.Deserto.DesertSkyShips;

namespace DesertPrototype
{
    // The self-check of the pirates' island-ships (Pirati dei Kalewi only): one sails while its men haul it and keeps its
    // air under the hull; its crew comes out on its three floors, which are joined for the crew's feet; its broadside fires
    // at a captain on the sand; it carries whoever stands on it; without its haulers it stops; with its crew gone it is
    // taken; far from everybody it goes.
    public partial class DesertBootstrap
    {
        private async Task CheckSkyShips()
        {
            if (!Edition.Pirate || _skyIslands == null || !IsInstanceValid(_skyIslands)) return;
            int perSecond = Engine.PhysicsTicksPerSecond;
            async Task Physics(int frames)
            {
                for (int f = 0; f < frames; f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            PlayerRig player = _p1.Player;
            DesertTarget me = _enemies.Party.Find(t => t.Seat == 0);
            Action<float, Vector3, string> hurt = me.Hurt;
            int balls = 0;
            me.Hurt = (damage, from, what) =>
            {
                if (what == "Spingarda") balls++;
                hurt?.Invoke(damage, from, what);
            };
            bool wasSafe = _p1.Invulnerable;
            _p1.Invulnerable = true;
            _enemies.ClearAll();
            try
            {
                var spot = new Vector3(420f, 0f, 380f);
                spot.Y = DesertWorld.Height(spot.X, spot.Z) + 0.1f;
                player.Teleport(spot);
                for (int f = 0; f < 600 && _streamer.PendingChunkCount > 0; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                DesertSkyIslandSystem.SkyShip ship = _skyIslands.LaunchShip(spot + new Vector3(-55f, 0f, 0f), 0f, 1);
                Vector3 start = ship.GlobalPosition;
                Vector3 Beside()
                {
                    Vector3 p = ship.WorldOf(new Vector3(55f, 0f, 0f));
                    p.Y = DesertWorld.Height(p.X, p.Z) + 0.1f;
                    return p;
                }

                // it sails, high enough, and its crew and haulers come out while a captain is near
                int framesHeld = 0;
                for (; framesHeld < perSecond * 16 && balls == 0; framesHeld++)
                {
                    player.Teleport(Beside());
                    await Physics(1);
                }
                float sailed = new Vector2(ship.GlobalPosition.X - start.X, ship.GlobalPosition.Z - start.Z).Length();
                Require(sailed > 4f, $"The ship sailed {sailed:F1} m in {framesHeld / (float)perSecond:F1} s with {ship.Hauling} hauling");
                float under = ship.Deck + S.HullBottom - DesertSkyIslands.TopUnder(ship.GlobalPosition.X, ship.GlobalPosition.Z, new System.Collections.Generic.List<Site>());
                Require(under > S.Clear - 2f, $"The ship's belly is {under:F1} m over what is under it");
                Require(ship.Manned && ship.Left >= S.Crew().Length - 1, $"The crew did not come out ({ship.Left} of {S.Crew().Length})");
                int bodies = ship.Men.Count(m => m.Rig != null && IsInstanceValid(m.Rig));
                Require(bodies >= 3, $"Only {bodies} haulers are bodies with a captain near");
                Require(balls > 0, $"The broadside never struck a captain 55 m beside the hull: {_skyIslands.GunState(ship, ship.Cannons[1], me)}");

                // its floors are one walk for its crew, and the hatch opens on the stairwell
                Vector3 deck = ship.WorldOf(new Vector3(6f, DesertIsland.DeckY + 0.2f, -12f)), gunDeck = ship.WorldOf(new Vector3(0f, S.GunDeck + 0.2f, -6f));
                Vector3 hold = ship.WorldOf(new Vector3(-3f, S.HoldFloor + 0.2f, -3f));
                Rid map = player.GetWorld3D().NavigationMap;
                foreach (var (name, to) in new[] { ("gun deck", gunDeck), ("hold", hold) })
                {
                    Vector3[] path = NavigationServer3D.MapGetPath(map, deck, to, true, DesertEnemyDirector.IndoorNavLayer);
                    Require(path.Length > 1 && path[^1].DistanceTo(to) < 1.5f, $"No walk from the deck to the {name} ({path.Length} points, ends {(path.Length > 0 ? path[^1].DistanceTo(to) : -1f):F1} m short)");
                }
                var space = player.GetWorld3D().DirectSpaceState;
                float Floor(Vector3 local)
                {
                    using var ray = PhysicsRayQueryParameters3D.Create(ship.WorldOf(local), ship.WorldOf(local) + Vector3.Down * 30f);
                    ray.Exclude = new Godot.Collections.Array<Rid> { player.GetRid() };
                    var hit = space.IntersectRay(ray);
                    return hit.Count == 0 ? float.NegativeInfinity : ship.LocalOf(hit["position"].AsVector3()).Y;
                }
                float inHatch = Floor(new Vector3(-0.9f, 2f, 6f)), onDeck = Floor(new Vector3(-3f, 2f, -3f));
                Require(inHatch < -0.6f && MathF.Abs(onDeck - DesertIsland.DeckY) < 0.3f, $"Down the hatch the floor is at {inHatch:F2}, beside it at {onDeck:F2}");

                // it carries whoever stands on it, and its stern rope can be grabbed from behind while sailing
                Vector3 ropeFoot = ship.RopePointAt(ship.RopeLength - 0.5f);
                Vector3 behind = ropeFoot - new Vector3(S.AheadX(ship.Yaw), 0f, S.AheadZ(ship.Yaw)) * 2.2f + Vector3.Up * 1.4f;
                Vector3 toRope = (ropeFoot + Vector3.Up * 1.4f - behind).Normalized();
                Require(ship.TryAimRope(behind, toRope, DesertIsland.GrabReach, out _, out _),
                    "Could not grab a sailing ship's stern rope from behind");

                Vector3 local = new(8f, DesertIsland.DeckY + 0.3f, 4f);
                player.Teleport(ship.WorldOf(local));
                await Physics(perSecond * 2);
                Vector3 now = ship.LocalOf(player.GlobalPosition);
                Require(new Vector2(now.X - local.X, now.Z - local.Z).Length() < 1.5f && ship.IsOnDeck(player.GlobalPosition),
                    $"Standing on the deck, the player was left {new Vector2(now.X - local.X, now.Z - local.Z).Length():F1} m behind");

                // without its haulers it stops
                foreach (var man in ship.Men)
                    if (man.Rig != null && IsInstanceValid(man.Rig)) man.Rig.TakeDamage(100000f);
                    else man.Alive = false;
                await Physics(perSecond * 14);
                Require(ship.Hauling == 0 && ship.Speed < 0.3f, $"With its haulers down the ship still goes at {ship.Speed:F2} m/s ({ship.Hauling} hauling)");

                // its crew gone, it is taken, and the chest in the hold opens
                foreach (EnemyRig r in _skyIslands.CrewOf(ship).ToArray()) r.TakeDamage(100000f);
                await Physics(perSecond);
                Require(DesertSkyIslandSystem.IsTaken(ship.Plan), $"With its crew gone the ship is not taken ({ship.Left} left)");
                Require(ship.Chest is ScrignoChestNode chest && chest.Shut?.Invoke() == null, "The chest of a taken ship stays shut");

                // far from everybody it goes
                player.Teleport(ship.GlobalPosition + new Vector3(S.GoneFar + 200f, 0f, 0f));
                await Physics(perSecond);
                Require(!_skyIslands.Ships.Contains(ship), "A ship far from everybody did not go");
                GD.Print($"AUTOTEST: ships: one sailed {sailed:F0} m, its belly {under:F0} m up, {S.Crew().Length} crew on three floors joined by the stairwell, "
                         + $"its broadside struck after {framesHeld / (float)perSecond:F1} s, it carried the player, stopped without haulers, was taken and went");

                player.Teleport(spot);
                for (int i = 0; i < 10 && _skyIslands.Ships.Count < S.MostAtOnce; i++) _skyIslands.TrySpawnShip();
                DesertSkyIslandSystem.SkyShip[] fleet = _skyIslands.Ships.ToArray();
                Require(fleet.Length >= S.MostAtOnce, $"Only {fleet.Length} ships found room on the approach ring");
                foreach (var vessel in fleet)
                {
                    Vector3 pos = vessel.GlobalPosition;
                    float radius = new Vector2(spot.X - pos.X, spot.Z - pos.Z).Length();
                    Require(MathF.Abs(radius - S.SpawnFar) < 1f, $"A fleet ship started {radius:F1} m away");
                    foreach (var other in fleet)
                    {
                        if (other.Serial <= vessel.Serial) continue;
                        Vector3 separation = pos - other.GlobalPosition;
                        Require(new Vector2(separation.X, separation.Z).Length() >= S.Apart, "Two fleet ships spawned too close together");
                    }
                }
                GD.Print($"AUTOTEST: {fleet.Length} ships on separate starting points {S.SpawnFar:F0} m from the player");
                player.Teleport(spot + new Vector3(S.GoneFar + S.SpawnFar + 200f, 0f, 0f));
                await Physics(perSecond);
                Require(_skyIslands.Ships.Count == 0, "The fleet did not clear beyond despawn distance");
            }
            finally
            {
                me.Hurt = hurt;
                _p1.Invulnerable = wasSafe;
                _enemies.ClearAll();
                player.Teleport(SpawnPoint(0));
            }
        }
    }
}
