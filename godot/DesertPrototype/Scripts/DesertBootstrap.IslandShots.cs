using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    public partial class DesertBootstrap
    {
        /// <summary>The flying island from the viewpoints of Unity's photographs (DesertTest.Island.cs), to compare the two:
        /// from far by day and at sunset, from below, from the jetty; then its south edge and the ground of the deck.</summary>
        private List<AuditShot> IslandShots()
        {
            var shots = new List<AuditShot>();
            if (_island == null) return shots;
            // hold it still, so that the viewpoints stay where they are computed
            _island.SetHalted(true);
            for (int i = 0; i < 100; i++) _island.Tick(0.05f, _atmosphere.Night);

            Vector3 rope = _island.WorldOf(new Vector3(DesertIsland.RopeX, 0f, DesertIsland.RopeZ));
            Vector3 middle = _island.WorldOf(new Vector3(DesertIsland.PlateauCentreX, -25f, DesertIsland.PlateauCentreZ));
            Vector3 Sand(float dx, float dz) => new(rope.X + dx, DesertWorld.Height(rope.X + dx, rope.Z + dz) + 1.7f, rope.Z + dz);
            void Clean()
            {
                _atmosphere.ForceStorm(-1f);
                _selectHub?.SetOpen(false);
                _hudLayer.Visible = false;
            }

            shots.Add(new AuditShot("11_island_far_day.png", Sand(45f, -330f), middle, 9.0f, Clean));
            shots.Add(new AuditShot("12_island_far_sunset.png", Sand(45f, -330f), middle, 17.6f, Clean));
            shots.Add(new AuditShot("13_island_from_below.png", Sand(10f, -110f), _island.WorldOf(new Vector3(18f, -20f, -10f)), 11.0f, Clean));
            shots.Add(new AuditShot("14_island_jetty.png",
                _island.WorldOf(new Vector3(DesertIsland.RopeX, DesertIsland.DeckY + 1.7f, DesertIsland.LandingZ)),
                _island.WorldOf(new Vector3(18f, 11f, 22f)), 9.5f, Clean));
            shots.Add(new AuditShot("15_island_edge.png",
                _island.WorldOf(new Vector3(DesertIsland.RopeX - 14f, 3f, DesertIsland.PlateauZ0 + 7f)),
                _island.WorldOf(new Vector3(DesertIsland.RopeX + 2f, 0f, DesertIsland.PlateauZ0 - 3f)), 10.0f, Clean));
            shots.Add(new AuditShot("16_island_deck.png",
                _island.WorldOf(new Vector3(34f, 1.7f, 2f)), _island.WorldOf(new Vector3(56f, 0f, 30f)), 10.0f, Clean));
            // what a climber sees from the rope, under the edge: roots and lanterns, which light up at night
            Vector3 climber = _island.WorldOf(new Vector3(DesertIsland.RopeX + 0.8f, -14f, DesertIsland.RopeZ - 1f));
            Vector3 under = _island.WorldOf(new Vector3(DesertIsland.RopeX - 12f, -9f, DesertIsland.PlateauZ0 + 12f));
            shots.Add(new AuditShot("17_island_under_rim.png", climber, under, 10.0f, Clean));
            shots.Add(new AuditShot("18_island_under_rim_night.png", climber, under, 22.5f, Clean));
            // the cathedral from where a player stands: before the gate by day and night, in the churchyard, along a side
            Vector3 gate = _island.WorldOf(new Vector3(18f, 1.7f, -8f)), front = _island.WorldOf(new Vector3(18f, 5f, 18f));
            shots.Add(new AuditShot("19_cathedral_gate.png", gate, front, 10.0f, Clean));
            shots.Add(new AuditShot("20_cathedral_gate_night.png", gate, front, 22.0f, Clean));
            shots.Add(new AuditShot("21_cathedral_churchyard.png",
                _island.WorldOf(new Vector3(11f, 1.7f, 6f)), _island.WorldOf(new Vector3(21f, 6f, 19f)), 15.0f, Clean));
            shots.Add(new AuditShot("22_cathedral_side.png",
                _island.WorldOf(new Vector3(48f, 1.7f, 22f)), _island.WorldOf(new Vector3(24f, 6f, 40f)), 9.0f, Clean));
            // what the player uses: the bell and the lever, the board of the bell, the hangar and the bell that calls home
            Vector3 hire = DesertIslandSystem.HirePosition;
            AuditShot Shot(string name, Vector3 eye, Vector3 at, float hour) => new(name, _island.WorldOf(eye), _island.WorldOf(at), hour, Clean);
            shots.Add(Shot("23_bell_and_lever.png", new Vector3(16f, 1.7f, hire.Z - 6.5f), new Vector3(18f, 1.8f, hire.Z), 10.0f));
            shots.Add(Shot("24_bell_board.png", new Vector3(hire.X - 3.9f, 1.7f, hire.Z + 4.2f), new Vector3(hire.X - 3.9f, 1.9f, hire.Z), 10.0f));
            shots.Add(Shot("25_hangar.png", new Vector3(58.3f, 1.7f, -3f), new Vector3(58.3f, 1.9f, 10f), 9.5f));
            shots.Add(Shot("26_hangar_night.png", new Vector3(58.3f, 1.7f, -3f), new Vector3(58.3f, 1.9f, 10f), 22.5f));
            shots.Add(Shot("27_recall_bell.png", new Vector3(46.4f, 1.6f, 3.9f), new Vector3(48.8f, 1.0f, 6.6f), 10.0f));
            return shots;
        }
    }
}
