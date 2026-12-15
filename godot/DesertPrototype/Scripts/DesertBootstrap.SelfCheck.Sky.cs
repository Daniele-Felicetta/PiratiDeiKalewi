using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    // The self-check of the air round the other islands of the sky (Pirati dei Kalewi only): a wingsuit circling in a column
    // beside an island is carried up, and a line is ridden down from the boom of the higher island onto the deck of the
    // lower, and back up; a gun shoots at whoever hangs in the air before it, and falls silent once its gunner is down.
    public partial class DesertBootstrap
    {
        private async Task CheckSkyAir()
        {
            if (_skyIslands == null || !IsInstanceValid(_skyIslands) || _skyIslands.Thermals.Count == 0) return;
            Require(_skyIslands.SkyLines.Count >= 3, $"The islands of the sky are joined by {_skyIslands.SkyLines.Count} lines");

            var pad = new SyntheticSeatInputSource(0);
            ISeatInputSource before = _p1.Input.Inner;
            bool wasSafe = _p1.Invulnerable;
            _p1.Input.Inner = pad;
            _p1.Invulnerable = true;
            PlayerRig player = _p1.Player;
            async Task<int> Until(Func<bool> done, int limit)
            {
                int f = 0;
                for (; f < limit && !done(); f++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                return f;
            }
            int perSecond = Engine.PhysicsTicksPerSecond;
            try
            {
                // 1. In a column, a wingsuit that circles is carried up
                DesertSkyIslands.Thermal air = _skyIslands.Thermals[0];
                player.Teleport(new Vector3(air.x, air.ground + 55f, air.z));
                var circling = SeatInputState.Empty(0);
                circling.JumpHeld = true;
                circling.LookRate = new Vector2(1.5f, 0f);
                pad.SetState(circling);
                await Until(() => player.Parkour.IsGliding, perSecond * 2);
                Require(player.Parkour.IsGliding, "The wingsuit does not open over a column of rising air");
                float from = player.GlobalPosition.Y;
                await Until(() => !player.Parkour.IsGliding, perSecond * 5);
                float rise = player.GlobalPosition.Y - from;
                Require(player.Parkour.IsGliding && rise > 8f, $"A wingsuit circling in a column rose {rise:F1} m in 5 s");
                pad.SetState(SeatInputState.Empty(0));
                await Until(() => false, 2);

                // 2. From the boom of the higher island the line is taken and ridden down onto the deck of the lower
                DesertSkyIslandSystem.SkyLine line = _skyIslands.SkyLines[0];
                player.Teleport(line.LandingWorldPos + Vector3.Up * 0.2f);
                await Until(() => player.IsOnFloor(), perSecond);
                // from between the legs of the boom, looking out at the line where it leaves the arm
                Vector3 eye = line.Upper.WorldOf(new Vector3(line.Plan.footX, DesertIsland.DeckY + 1.6f, line.Plan.footZ));
                Vector3 hold = line.RopePointAt(line.RopeDeckHands - 0.4f);
                Require(_skyIslands.RopeAt(eye, (hold - eye).Normalized(), out string prompt) == line && prompt != null,
                    $"Looking at the line from its boom offers {prompt ?? "nothing"}");
                Require(player.BeginRopeClimb(line, line.RopeDeckHands + 0.5f), "The line cannot be taken from its boom");
                int frames = await Until(() => !player.Parkour.OnRope, perSecond * (int)(line.RopeLength / 15f + 10f));
                Vector3 down = player.GlobalPosition;
                Require(!player.Parkour.OnRope && line.Lower.IsOnDeck(down) && Mathf.Abs(down.Y - line.Lower.WorldOf(Vector3.Zero).Y - DesertIsland.DeckY) < 1.2f,
                    $"Riding the line down for {frames / (float)perSecond:F1} s ends at {down}, not on the deck of {line.Lower.Plan.name}");

                // 3. And from its post back up, onto the higher island
                await Until(() => player.IsOnFloor(), perSecond);
                Require(player.BeginRopeClimb(line, line.RopeLowestHands - 0.5f), "The line cannot be taken from its post");
                frames = await Until(() => !player.Parkour.OnRope, perSecond * (int)(line.RopeLength / 15f + 10f));
                Vector3 up = player.GlobalPosition;
                Require(!player.Parkour.OnRope && line.Upper.IsOnDeck(up),
                    $"Riding the line up for {frames / (float)perSecond:F1} s ends at {up}, not on the deck of {line.Upper.Plan.name}");
            }
            finally
            {
                pad.SetState(SeatInputState.Empty(0));
                _p1.Input.Inner = before;
                _p1.Invulnerable = wasSafe;
                player.Teleport(SpawnPoint(0));
            }
        }

        private async Task CheckSkyGuns()
        {
            if (_skyIslands == null || !IsInstanceValid(_skyIslands)) return;
            // the anchored islands' guns (built only for the old checks; the ships' broadsides: CheckSkyShips)
            var (isle, gun) = _skyIslands.AllGuns().FirstOrDefault(g => g.isle is not DesertSkyIslandSystem.SkyShip && !DesertSkyIslandSystem.IsTaken(g.isle.Plan));
            if (gun == null) return;

            DesertTarget me = _enemies.Party.Find(t => t.Seat == 0);
            Action<float, Vector3, string> hurt = me.Hurt;
            var struck = new List<float>();
            me.Hurt = (damage, from, what) =>
            {
                if (what == "Spingarda") struck.Add(damage);
                hurt?.Invoke(damage, from, what);
            };
            bool wasSafe = _p1.Invulnerable;
            _p1.Invulnerable = true;
            PlayerRig player = _p1.Player;
            int perSecond = Engine.PhysicsTicksPerSecond;
            // hanging in the air before the gun, as a glider would: held there
            Vector3 spot = gun.Pivot + new Vector3(gun.Plan.outX, 0f, gun.Plan.outZ) * 60f + Vector3.Up * 4f;
            async Task<int> Hover(Func<bool> done, int limit)
            {
                int f = 0;
                for (; f < limit && !done(); f++)
                {
                    player.Teleport(spot);
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                }
                return f;
            }
            try
            {
                int frames = await Hover(() => struck.Count > 0, perSecond * 14);
                Require(struck.Count > 0 && struck[0] >= 10f,
                    $"Hanging in the air 60 m before a gun of {isle.Plan.name}, nothing struck in {frames / (float)perSecond:F1} s: {_skyIslands.GunState(isle, gun, me)}");

                // its gunner down, it follows nobody, and he does not come back
                Vector3 post = isle.WorldOf(new Vector3(gun.Plan.GunnerX, DesertIsland.DeckY, gun.Plan.GunnerZ));
                EnemyRig gunner = _enemies.Enemies.Where(r => IsInstanceValid(r) && !r.IsDead)
                    .OrderBy(r => r.GlobalPosition.DistanceSquaredTo(post)).FirstOrDefault();
                Require(gunner != null && gunner.GlobalPosition.DistanceTo(post) < 3.5f, "The gun has no gunner at its post");
                gunner?.TakeDamage(100000f);
                await Hover(() => gun.Target == null && gun.Fuse <= 0f, perSecond * 4);
                Require(gun.Target == null && gun.Fuse <= 0f, "With its gunner down the gun still follows the player");
                int n = isle.Cannons.IndexOf(gun);
                Require(DesertMode.Taken.Contains(DesertSkyIslandSystem.GunnerMemory(isle.Plan, n)), "A fallen gunner is not remembered");
                GD.Print($"AUTOTEST: a gun of {isle.Plan.name} struck from 60 m after {frames / (float)perSecond:F1} s for {struck[0]:F0}, and fell silent with its gunner");
            }
            finally
            {
                me.Hurt = hurt;
                _p1.Invulnerable = wasSafe;
                player.Teleport(SpawnPoint(0));
            }
        }
    }
}
