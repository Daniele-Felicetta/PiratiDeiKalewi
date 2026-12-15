using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    // Photographs of the first-person arms where the hands are busy (-armshots FOLDER, with a window): gliding, swimming at
    // the surface and under it, catching a wall and climbing it, and looking away from the wall while hanging on it. Each
    // is a PNG in the folder; the run then quits. It is looked at, not checked: what it shows is a matter of the eye.
    public partial class DesertBootstrap
    {
        private string _armShotsDir;

        private async void RunArmShotsAndQuit()
        {
            var pad = new SyntheticSeatInputSource(0);
            _p1.Input.Inner = pad;
            _p1.Invulnerable = true;
            PlayerRig player = _p1.Player;
            int perSecond = Engine.PhysicsTicksPerSecond;
            async Task Wait(float seconds)
            {
                for (int f = 0; f < Math.Max(1, (int)(seconds * perSecond)); f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            async Task Settle()
            {
                for (int f = 0; f < 600 && _streamer.PendingChunkCount > 0; f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            async Task Shot(string name)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                string path = Path.Combine(_armShotsDir, name + ".png");
                if (_hasHeadlessFlag) path = "(headless: no picture) " + name;   // nothing is drawn without a window
                else
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage()?.SavePng(path);
                }
                GD.Print($"ARMSHOT {path} gliding={player.IsGliding} swimming={player.IsSwimming} wall={player.IsWallClimbing}");
            }
            try
            {
                Directory.CreateDirectory(_armShotsDir);
                player.SetThirdPerson(false);

                // 1. The wingsuit, high over the sand
                bool hasLake = DesertWorld.Lakes.Count > 0;
                DesertLake lake = hasLake ? DesertWorld.Lakes[0] : default;
                Vector3 over = hasLake ? new Vector3(lake.X + 40f, 0f, lake.Z + 40f) : new Vector3(200f, 0f, 200f);
                over.Y = DesertWorld.Height(over.X, over.Z) + 70f;
                player.Teleport(over);
                await Settle();
                player.Teleport(over);   // the world was loading while the body fell: from the top again
                var glide = SeatInputState.Empty(0);
                glide.JumpHeld = true;
                pad.SetState(glide);
                await Wait(1.2f);
                await Shot("01_glide");
                glide.LookRate = new Vector2(1.2f, 0f);
                pad.SetState(glide);
                await Wait(0.5f);
                await Shot("02_glide_turning");
                pad.SetState(SeatInputState.Empty(0));

                // 2. Swimming: the crawl at the surface, then under the water
                if (hasLake)
                {
                    player.Teleport(new Vector3(lake.X, lake.Surface - 1.4f, lake.Z));
                    await Settle();
                    var swim = SeatInputState.Empty(0);
                    swim.Move = new Vector2(0f, 1f);
                    pad.SetState(swim);
                    await Wait(1.5f);
                    for (int i = 0; i < 4; i++)
                    {
                        await Shot($"03_swim_{i}");
                        await Wait(0.33f);
                    }
                    pad.SetState(SeatInputState.Empty(0));
                    await Wait(1.2f);
                    await Shot("04_swim_tread");
                    swim.CrouchHeld = true;
                    pad.SetState(swim);
                    await Wait(1.6f);
                    swim.CrouchHeld = false;
                    pad.SetState(swim);
                    for (int i = 0; i < 2; i++)
                    {
                        await Shot($"05_swim_under_{i}");
                        await Wait(0.5f);
                    }
                    pad.SetState(SeatInputState.Empty(0));
                }

                // 3. A wall: the nearest one round where the player is born, caught with a jump and climbed
                Vector3 home = SpawnPoint(0);
                player.Teleport(home);
                await Settle();
                await Wait(0.5f);
                if (FindWall(player, out Vector3 at, out Vector3 normal))
                {
                    player.Teleport(at);
                    player.Rotation = new Vector3(0f, Mathf.Atan2(normal.X, normal.Z), 0f);
                    await Wait(0.4f);
                    var climb = SeatInputState.Empty(0);
                    climb.Move = new Vector2(0f, 1f);
                    climb.JumpPressed = true;
                    climb.JumpHeld = true;
                    pad.SetState(climb);
                    await Wait(0.1f);
                    climb.JumpHeld = false;
                    pad.SetState(climb);
                    await Wait(0.35f);
                    await Shot("06_wall_caught");
                    await Wait(0.45f);
                    await Shot("07_wall_climbing");
                    climb.Move = Vector2.Zero;
                    climb.LookRate = new Vector2(2.6f, 0f);
                    pad.SetState(climb);
                    await Wait(0.5f);
                    await Shot("08_wall_looking_away");
                    climb.LookRate = new Vector2(0f, -1.4f);
                    pad.SetState(climb);
                    await Wait(0.5f);
                    await Shot("09_wall_looking_down");
                }
                else GD.Print("ARMSHOT no wall found near the spawn");
                GetTree().Quit(0);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"ARMSHOT FAIL - {ex.Message}\n{ex.StackTrace}");
                GetTree().Quit(1);
            }
        }

        private string _menuShotsDir;

        // Photographs of the menus (-menushots FOLDER, with a window): the main page, the pause, the settings, the guide,
        // the characters, leaving and death, each a PNG; then the run quits.
        private async void RunMenuShotsAndQuit()
        {
            try
            {
                Directory.CreateDirectory(_menuShotsDir);
                for (int f = 0; f < 600 && _streamer.PendingChunkCount > 0; f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var screens = new (MenuScreen screen, string name)[]
                {
                    (MenuScreen.Main, "01_main"), (MenuScreen.Pause, "02_pause"), (MenuScreen.Settings, "03_settings"),
                    (MenuScreen.Guide, "04_guide"), (MenuScreen.Characters, "05_characters"), (MenuScreen.CharacterCreate, "06_create"),
                    (MenuScreen.SplitScreen, "07_split"), (MenuScreen.LeaveConfirm, "08_leave"), (MenuScreen.Death, "09_death")
                };
                foreach (var (screen, name) in screens)
                {
                    _pauseMenuHud.ShowScreen(screen);
                    for (int f = 0; f < 20; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    string path = Path.Combine(_menuShotsDir, name + ".png");
                    if (!_hasHeadlessFlag) GetViewport().GetTexture().GetImage()?.SavePng(path);
                    GD.Print($"MENUSHOT {path}");
                }
                GetTree().Quit(0);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"MENUSHOT FAIL - {ex.Message}\n{ex.StackTrace}");
                GetTree().Quit(1);
            }
        }

        private string _enemyShotsDir;

        // Photographs of Pirati dei Kalewi's own enemies (-enemyshots FOLDER, with a window): each in turn comes for the
        // player (who cannot be hurt) on open sand, three pictures a few moments apart; then the run quits.
        private async void RunEnemyShotsAndQuit()
        {
            int perSecond = Engine.PhysicsTicksPerSecond;
            async Task Wait(float seconds)
            {
                for (int f = 0; f < Math.Max(1, (int)(seconds * perSecond)); f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            try
            {
                Directory.CreateDirectory(_enemyShotsDir);
                _p1.Input.Inner = new SyntheticSeatInputSource(0);
                _p1.Invulnerable = true;
                PlayerRig player = _p1.Player;
                player.SetThirdPerson(false);
                var spot = new Vector3(420f, 0f, 380f);
                spot.Y = DesertWorld.Height(spot.X, spot.Z) + 0.1f;
                player.Teleport(spot);
                for (int f = 0; f < 600 && _streamer.PendingChunkCount > 0; f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                player.Teleport(spot);
                player.Rotation = Vector3.Zero;
                await Wait(0.5f);
                Vector3 ahead = -player.GlobalTransform.Basis.Z;
                foreach (string kind in PryingEyes.Combat.Corsairs.Kinds)
                {
                    _enemies.ClearAll();
                    float far = kind is "Arpioniere" or "Granatiere" ? 9f : kind == "Pappagallo" ? 7f : 5f;
                    Vector3 at = spot + ahead * far;
                    at.Y = DesertWorld.Height(at.X, at.Z) + (kind == "Pappagallo" ? 2.5f : 0.05f);
                    EnemyRig rig = _enemies.SpawnEnemy(kind, at, dormant: false);
                    bool shark = kind == "Squalo";   // it circles behind as often as in front: seen from behind the player
                    player.SetThirdPerson(shark);
                    for (int n = 0; n < (shark ? 10 : 4); n++)
                    {
                        await Wait(n == 0 ? 0.4f : shark ? 0.35f : 0.8f);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        string path = Path.Combine(_enemyShotsDir, $"{kind}_{n}.png");
                        if (!_hasHeadlessFlag) GetViewport().GetTexture().GetImage()?.SavePng(path);
                        GD.Print($"ENEMYSHOT {path} alive={IsInstanceValid(rig) && !rig.IsDead}");
                        player.Teleport(spot);   // a harpoon's haul or a shove would move the camera off
                        player.Rotation = Vector3.Zero;
                    }
                    player.SetThirdPerson(false);
                }
                // and a portrait of each person and of the bird: up close, stopped where it stands, facing the camera
                foreach (string kind in PryingEyes.Combat.Corsairs.Kinds)
                {
                    if (kind == "Squalo") continue;
                    _enemies.ClearAll();
                    Vector3 at = spot + ahead * 6f;
                    at.Y = DesertWorld.Height(at.X, at.Z) + (kind == "Pappagallo" ? 1.2f : 0.05f);
                    EnemyRig rig = _enemies.SpawnEnemy(kind, at, dormant: false);
                    await Wait(kind == "Naufrago" ? 1.6f : 0.3f);
                    rig.SetPhysicsProcess(false);
                    Vector3 near = spot + ahead * 2.6f;
                    rig.GlobalPosition = new Vector3(near.X, DesertWorld.Height(near.X, near.Z) + (kind == "Pappagallo" ? 1.1f : 0f), near.Z);
                    rig.LookAt(new Vector3(spot.X, rig.GlobalPosition.Y, spot.Z), Vector3.Up);
                    player.Teleport(spot);
                    player.Rotation = new Vector3(0f, 0f, 0f);
                    await Wait(0.3f);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    string path = Path.Combine(_enemyShotsDir, $"ritratto_{kind}.png");
                    if (!_hasHeadlessFlag) GetViewport().GetTexture().GetImage()?.SavePng(path);
                    GD.Print($"ENEMYSHOT {path}");
                }
                GetTree().Quit(0);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"ENEMYSHOT FAIL - {ex.Message}\n{ex.StackTrace}");
                GetTree().Quit(1);
            }
        }

        // a standing wall within 25 m of the player's eye, and a place on the ground 0.7 m before it
        private static bool FindWall(PlayerRig player, out Vector3 at, out Vector3 normal)
        {
            at = normal = Vector3.Zero;
            var space = player.GetWorld3D().DirectSpaceState;
            Vector3 eye = player.GlobalPosition + Vector3.Up * 1.6f;
            float best = float.MaxValue;
            for (int i = 0; i < 32; i++)
            {
                float a = i * Mathf.Tau / 32f;
                using var ray = PhysicsRayQueryParameters3D.Create(eye, eye + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 25f);
                ray.Exclude = new Godot.Collections.Array<Rid> { player.GetRid() };
                var hit = space.IntersectRay(ray);
                if (hit.Count == 0 || hit["collider"].AsGodotObject() is CharacterBody3D) continue;
                Vector3 n = hit["normal"].AsVector3();
                if (Mathf.Abs(n.Y) > 0.2f) continue;
                Vector3 p = hit["position"].AsVector3();
                float d = p.DistanceTo(eye);
                if (d >= best) continue;
                n = new Vector3(n.X, 0f, n.Z).Normalized();
                Vector3 stand = p + n * 0.7f;
                using var down = PhysicsRayQueryParameters3D.Create(stand, stand + Vector3.Down * 4f);
                down.Exclude = ray.Exclude;
                var floor = space.IntersectRay(down);
                if (floor.Count == 0) continue;
                best = d;
                at = floor["position"].AsVector3() + Vector3.Up * 0.05f;
                normal = n;
            }
            return best < float.MaxValue;
        }
    }
}
