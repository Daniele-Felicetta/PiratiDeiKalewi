using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using S = PryingEyes.Deserto.DesertSkyShips;

namespace DesertPrototype
{
    // Photographs of a pirates' island-ship (-shipshots FOLDER, with a window): from afar, from the side, from under it, from
    // among its haulers, on its deck, down its hatch and stairwell, in its hold and on its gun deck, and up its rope. A
    // camera of its own goes round the ship as it sails; the player (who cannot be hurt) stands on the sand nearby so the
    // crew comes out. Each picture is a PNG in the folder; then the run quits.
    public partial class DesertBootstrap
    {
        private string _shipShotsDir;

        private async void RunShipShotsAndQuit()
        {
            int perSecond = Engine.PhysicsTicksPerSecond;
            async Task Wait(float seconds)
            {
                for (int f = 0; f < Math.Max(1, (int)(seconds * perSecond)); f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            try
            {
                Directory.CreateDirectory(_shipShotsDir);
                _p1.Input.Inner = new SyntheticSeatInputSource(0);
                _p1.Invulnerable = true;
                PlayerRig player = _p1.Player;
                var spot = new Vector3(420f, 0f, 380f);
                spot.Y = DesertWorld.Height(spot.X, spot.Z) + 0.1f;
                player.Teleport(spot);
                for (int f = 0; f < 600 && _streamer.PendingChunkCount > 0; f++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                player.Teleport(spot);

                DesertSkyIslandSystem.SkyShip ship = _skyIslands.LaunchShip(spot + new Vector3(-70f, 0f, 30f), 0f, 0);
                var cam = new Camera3D { Name = "ShipShotCamera", Fov = 68f, Far = 4000f };
                AddChild(cam);
                cam.MakeCurrent();
                await Wait(1.5f);
                GD.Print($"SHIPSHOT deck {ship.Deck:F1} over {DesertWorld.Height(ship.GlobalPosition.X, ship.GlobalPosition.Z):F1}, speed {ship.Speed:F2}, "
                         + $"hauling {ship.Hauling}, manned {ship.Manned}, crew {ship.Left}");

                async Task Shot(string name, Vector3 local, Vector3 lookAt, bool sand = false)
                {
                    for (int f = 0; f < 3; f++)
                    {
                        Vector3 at = ship.WorldOf(local), look = ship.WorldOf(lookAt);
                        if (sand) at.Y = DesertWorld.Height(at.X, at.Z) + local.Y;
                        cam.GlobalPosition = at;
                        cam.LookAt(look, MathF.Abs((look - at).Normalized().Y) > 0.97f ? Vector3.Forward : Vector3.Up);
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    string path = Path.Combine(_shipShotsDir, name + ".png");
                    if (!_hasHeadlessFlag) GetViewport().GetTexture().GetImage()?.SavePng(path);
                    GD.Print($"SHIPSHOT {path}");
                }

                await Shot("01_far", new Vector3(150f, 20f, 90f), new Vector3(0f, -8f, -10f), sand: true);
                await Shot("02_side", new Vector3(55f, -8f, 10f), new Vector3(0f, -6f, 0f));
                await Shot("03_bow", new Vector3(-20f, 4f, -70f), new Vector3(0f, -6f, 0f));
                await Shot("04_under", new Vector3(8f, 1.7f, 22f), new Vector3(0f, S.GunDeck, 0f), sand: true);
                await Shot("05_haulers", new Vector3(14f, 1.7f, -95f), new Vector3(0f, 0f, -40f), sand: true);
                player.Teleport(ship.WorldOf(new Vector3(0f, 0.2f, -14f)));
                await Wait(1.2f);
                await Shot("06_deck", new Vector3(3f, 2.2f, 16f), new Vector3(0f, 1.2f, -10f));
                await Shot("07_hatch", new Vector3(0f, 2.6f, 0.8f), new Vector3(0f, -3f, 6.5f));
                await Shot("08_stairs", new Vector3(1.2f, S.LevelY(1) + 1.7f, S.WellZ1 - 0.6f), new Vector3(-0.8f, S.LevelY(2), S.WellZ0 + 0.5f));
                await Shot("09_hold", new Vector3(0f, S.HoldFloor + 1.7f, S.WellZ0 - 1.0f), new Vector3(0f, S.HoldFloor + 0.6f, S.HoldZ0));
                await Shot("10_gundeck", new Vector3(-2.2f, S.GunDeck + 1.7f, S.HullZ1 - 1.5f), new Vector3(1f, S.GunDeck + 0.8f, S.HullZ0));
                await Shot("11_rope", new Vector3(3f, 1.6f, S.RopeZ + 6f), new Vector3(0f, S.GunDeck, S.RopeZ), sand: true);
                await Shot("12_from_gundeck", new Vector3(2.5f, S.GunDeck + 1.7f, -8f), new Vector3(30f, S.GunDeck - 25f, -12f));
                GD.Print($"SHIPSHOT after: speed {ship.Speed:F2}, hauling {ship.Hauling}, crew {ship.Left}, aboard {ship.IsOnDeck(player.GlobalPosition)}");
                GetTree().Quit(0);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"SHIPSHOT FAIL - {ex.Message}\n{ex.StackTrace}");
                GetTree().Quit(1);
            }
        }
    }
}
