using System;
using Godot;
using GodotKit;
using PryingEyes;
using PryingEyes.Combat;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// Buried treasure sites for Pirati dei Kalewi (Rules/Desert/PirateEvents):
    /// spawns a sand mound + wooden marker + lantern on dry open sand; digging with F triggers
    /// a Drowned skeleton ambush and rewards doubloons + notoriety.
    /// </summary>
    public partial class DesertTreasureSystem : Node3D
    {
        public DesertEnemyDirector Enemies { get; set; }
        public Action<int, int> OnTreasureDug { get; set; } // doubloons, notoriety
        public Action<string> OnNotice { get; set; }

        public bool HasActiveSite { get; private set; }
        public Vector3 ActivePos { get; private set; }

        private Node3D _mound;
        private bool _dug;
        private float _respawnIn = -1f;
        private int _seed, _serial;
        private const float RespawnDelay = 95f;

        public void SpawnNear(Vector3 origin, int seed)
        {
            Clear();
            _seed = seed;
            if (!Edition.Pirate) return;
            if (!PirateEvents.TryPlaceTreasure(origin.X, origin.Z, unchecked(seed + _serial * 7919), out PirateEvents.TreasureSite site)) return;
            _serial++;
            HasActiveSite = true;
            _dug = false;
            _respawnIn = -1f;
            ActivePos = new Vector3(site.X, site.Y, site.Z);

            _mound = new Node3D { Name = "BuriedTreasure" };
            var sandMat = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.50f, 0.30f), Roughness = 0.94f };
            var woodMat = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.20f, 0.11f), Roughness = 0.86f };
            var goldMat = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.78f, 0.24f), Metallic = 0.75f, Roughness = 0.30f };
            _mound.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 1.15f, Height = 0.65f },
                MaterialOverride = sandMat,
                Position = new Vector3(0f, 0.12f, 0f)
            });
            // wooden X marker planted in the sand
            _mound.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 1.35f, 0.08f) }, MaterialOverride = woodMat, Position = new Vector3(0f, 0.65f, 0f), Rotation = new Vector3(0f, 0f, 0.48f) });
            _mound.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 1.35f, 0.08f) }, MaterialOverride = woodMat, Position = new Vector3(0f, 0.65f, 0f), Rotation = new Vector3(0f, 0f, -0.48f) });
            _mound.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.62f, 0.34f, 0.42f) }, MaterialOverride = goldMat, Position = new Vector3(0f, 0.14f, 0f) });
            _mound.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.78f, 0.32f), LightEnergy = 1.8f, OmniRange = 12f, Position = new Vector3(0f, 1.35f, 0f) });
            AddChild(_mound);
            _mound.GlobalPosition = ActivePos;
        }

        public void Tick(float dt, Vector3 origin)
        {
            if (!Edition.Pirate || HasActiveSite || _respawnIn < 0f) return;
            _respawnIn -= dt;
            if (_respawnIn > 0f) return;
            _respawnIn = -1f;
            SpawnNear(origin, _seed);
            if (HasActiveSite)
                OnNotice?.Invoke("Nuova mappa del tesoro: una X è apparsa sulla carta!");
        }

        public bool IsNear(Vector3 pos) => HasActiveSite && !_dug && pos.DistanceTo(ActivePos) <= 3.6f;

        public void Dig()
        {
            if (!HasActiveSite || _dug) return;
            _dug = true;
            ImpactFx.Of(this)?.Blast(ActivePos + Vector3.Up * 0.4f, 3.2f, new Color(0.95f, 0.75f, 0.32f));
            // ambush of Drowned skeletons emerging from the sand
            if (Enemies != null && IsInstanceValid(Enemies))
            {
                int count = PirateEvents.TreasureAmbushMin + (_serial % Math.Max(1, PirateEvents.TreasureAmbushMax - PirateEvents.TreasureAmbushMin + 1));
                for (int i = 0; i < count; i++)
                {
                    float a = i * (Mathf.Tau / count);
                    Vector3 sp = ActivePos + new Vector3(MathF.Cos(a) * 6.5f, 0f, MathF.Sin(a) * 6.5f);
                    sp.Y = DesertWorld.Height(sp.X, sp.Z);
                    Enemies.SpawnEnemy(Corsairs.Drowned, sp, dormant: false);
                }
            }
            OnTreasureDug?.Invoke(PirateEvents.TreasureDoubloons, 50);
            OnNotice?.Invoke($"Tesoro dissotterrato! +{PirateEvents.TreasureDoubloons} dobloni — attento ai Naufraghi!");
            if (_mound != null && IsInstanceValid(_mound)) { _mound.QueueFree(); _mound = null; }
            HasActiveSite = false;
            _respawnIn = RespawnDelay;
        }

        public void Clear()
        {
            HasActiveSite = false;
            _dug = false;
            _respawnIn = -1f;
            if (_mound != null && IsInstanceValid(_mound)) { _mound.QueueFree(); _mound = null; }
        }
    }
}
