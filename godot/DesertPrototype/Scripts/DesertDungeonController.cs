#nullable enable
using System;
using PryingEyes;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Combat;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>
    /// Shared Desert mode session state (active/suspended state, world seed, clock day/hour,
    /// persistent Taken items, BossesDown, and DungeonsWon registry).
    /// </summary>
    public static class DesertMode
    {
        public static bool Active { get; private set; } = true;
        public static bool Suspended { get; private set; }
        public static bool Alive => Active || Suspended;
        public static int Seed { get; private set; } = 1;
        public static float ClockHour { get; set; } = 8.5f;
        public static int ClockDay { get; set; }

        public static readonly HashSet<long> DungeonsWon = new();
        public static readonly HashSet<long> Taken = new();
        public static readonly HashSet<long> BossesDown = new();

        public static long DungeonKey(Site s) => Pack(s, 0, 900);
        public static bool IsWon(Site s) => s != null && DungeonsWon.Contains(DungeonKey(s));

        public static long Pack(Site s, int level, int index) =>
            ((long)(s.cx + 4096) << 40) ^ ((long)(s.cz + 4096) << 24) ^ ((long)(level & 0xff) << 16) ^ (uint)(index & 0xffff);

        public static void Begin(int seed)
        {
            Active = true;
            Suspended = false;
            Seed = seed;
            DesertWorld.Reset(seed);
            ClockHour = 8.5f;
            ClockDay = 0;
            Taken.Clear();
            BossesDown.Clear();
            DungeonsWon.Clear();
            Opere.IncludeDesert = true;
        }

        public static void End()
        {
            Active = false;
            Suspended = false;
            Opere.IncludeDesert = false;
        }

        public static void Suspend()
        {
            if (!Active) return;
            Active = false;
            Suspended = true;
        }

        public static void Resume()
        {
            if (!Suspended) return;
            Suspended = false;
            Active = true;
        }

        public static float Danger(float x, float z)
        {
            float d = MathF.Sqrt(x * x + z * z);
            return 1f + MathF.Min(3f, d / 1500f);
        }

        public static int BranchOf(Site s) =>
            (int)((uint)DesertNoise.Hash(s.cx, s.cz, Seed + 91) % 4u);

        public static int DungeonBranch(Site s) =>
            Math.Clamp((int)((Danger(s.x, s.z) - 1f) / 0.75f), 0, 3);
    }

    public readonly struct VehicleCheckpoint
    {
        public readonly string BikeId;
        public readonly Vector3 Position;
        public readonly float Yaw;

        public VehicleCheckpoint(string bikeId, Vector3 position, float yaw)
        {
            BikeId = bikeId;
            Position = position;
            Yaw = yaw;
        }
    }

    /// <summary>
    /// Interactive stone archway & iron gate placed inside Dungeon sites: two-step arming
    /// interaction warning that there is no exit until the floor-3 boss falls.
    /// </summary>
    public partial class DungeonGateNode : Node3D
    {
        public const float OpeningW = 3.6f;
        public const float ClearW = 5.4f;
        public const float ClearDepth = 3.2f;
        private const float ArmedForSeconds = 6f;

        /// <summary>Every standing gate, so that the objective can point at one.</summary>
        public const string Group = "dungeon_gates";

        public Site Site { get; private set; } = null!;
        public Vector3 OutPosition { get; private set; }
        public float OutYaw { get; private set; }

        private double _armedAt = -100.0;
        private Node3D? _barsGroup;
        private OmniLight3D? _gateLight;

        private bool Armed => (Time.GetTicksMsec() * 0.001) - _armedAt < ArmedForSeconds;

        public static DungeonGateNode Build(
            Node3D parent,
            Site site,
            Vector3 localPos,
            Vector3 inward,
            float wallH,
            float unitWorldY)
        {
            bool won = DesertMode.IsWon(site);
            float h = Math.Clamp(wallH - 0.2f, 2.8f, 4.2f);
            float w = OpeningW;

            var gate = new DungeonGateNode
            {
                Name = "CancelloDungeon",
                Position = localPos,
                Site = site
            };
            Vector3 look = new Vector3(-inward.X, 0f, -inward.Z);
            if (look.LengthSquared() < 1e-4f) look = Vector3.Forward;
            gate.Basis = Basis.LookingAt(look.Normalized(), Vector3.Up);
            parent.AddChild(gate);

            var stone = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.34f, 0.32f), Roughness = 0.88f };
            var stoneDark = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.21f, 0.22f), Roughness = 0.90f };
            var iron = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.18f), Metallic = 0.85f, Roughness = 0.42f };
            var darkVoid = new StandardMaterial3D { AlbedoColor = new Color(0.02f, 0.02f, 0.03f), Roughness = 0.95f };
            var sigilRed = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.95f, 0.22f, 0.12f),
                EmissionEnabled = true,
                Emission = new Color(0.95f, 0.22f, 0.12f),
                EmissionEnergyMultiplier = 1.6f
            };

            var body = new StaticBody3D { Name = "GateSolid" };
            gate.AddChild(body);

            void Part(Node3D host, string name, Vector3 pos, Vector3 sz, Material mat, bool solid)
            {
                host.AddChild(new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = sz }, Position = pos, MaterialOverride = mat });
                if (solid) body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz }, Position = pos });
            }

            float side = w * 0.5f + 0.35f;
            Part(gate, "JambL", new Vector3(-side, h * 0.5f, 0.45f), new Vector3(0.7f, h, 0.85f), stone, true);
            Part(gate, "JambR", new Vector3(side, h * 0.5f, 0.45f), new Vector3(0.7f, h, 0.85f), stone, true);
            Part(gate, "Lintel", new Vector3(0f, h - 0.3f, 0.47f), new Vector3(w + 1.5f, 0.6f, 0.9f), stone, true);
            Part(gate, "Sill", new Vector3(0f, 0.07f, 0.62f), new Vector3(w + 1.7f, 0.14f, 1.2f), stoneDark, true);

            if (!won)
            {
                float open = h - 0.6f;
                gate._barsGroup = new Node3D { Name = "GateBars" };
                gate.AddChild(gate._barsGroup);
                Part(gate._barsGroup, "Void", new Vector3(0f, open * 0.5f + 0.14f, 0.07f), new Vector3(w, open, 0.04f), darkVoid, false);
                for (int i = 0; i < 9; i++)
                {
                    float x = -w * 0.5f + (i + 0.5f) * w / 9f;
                    gate._barsGroup.AddChild(new MeshInstance3D
                    {
                        Name = $"Bar_{i}",
                        Mesh = new CylinderMesh { TopRadius = 0.038f, BottomRadius = 0.038f, Height = open, RadialSegments = 8 },
                        Position = new Vector3(x, open * 0.5f + 0.14f, 0.45f),
                        MaterialOverride = iron
                    });
                }
                Part(gate._barsGroup, "CrossTop", new Vector3(0f, open * 0.72f, 0.45f), new Vector3(w, 0.09f, 0.11f), iron, false);
                Part(gate._barsGroup, "CrossBot", new Vector3(0f, open * 0.28f, 0.45f), new Vector3(w, 0.09f, 0.11f), iron, false);
                Part(gate._barsGroup, "Sigil", new Vector3(0f, h - 0.3f, 0.945f), new Vector3(w * 0.8f, 0.07f, 0.03f), sigilRed, false);

                gate._gateLight = new OmniLight3D
                {
                    Name = "GateLight",
                    Position = new Vector3(0f, h * 0.55f, 1.0f),
                    LightColor = new Color(1f, 0.34f, 0.16f),
                    LightEnergy = 2.0f,
                    OmniRange = 9f
                }.Pooled();
                gate.AddChild(gate._gateLight);
            }

            Vector3 worldGate = new Vector3(localPos.X, unitWorldY, localPos.Z);
            gate.OutPosition = worldGate + inward.Normalized() * 2.4f + new Vector3(0f, 0.15f, 0f);
            gate.OutYaw = Mathf.Atan2(inward.X, inward.Z);
            return gate;
        }

        public string GetPrompt(DesertDungeonController? ctrl, bool isCoop, bool playerDeadOrDowned, bool playerRiding)
        {
            if (DesertMode.IsWon(Site))
                return "IL DUNGEON È STATO CONQUISTATO — il cancello è aperto e vuoto";
            if (ctrl != null && !ctrl.CanEnterDungeon(isCoop, playerDeadOrDowned, playerRiding, out string why))
                return "IL CANCELLO DEL DUNGEON — " + why;

            int branch = DesertMode.DungeonBranch(Site);
            var def = Rami.Tutti[branch];
            return Armed
                ? $"PREMI ANCORA PER ENTRARE — non si esce finché {def.bossTitolo} non è caduto"
                : $"IL CANCELLO DEL DUNGEON — {def.nome}: tre livelli, poi {def.bossTitolo}";
        }

        public bool TryUse(
            DesertDungeonController ctrl,
            bool isCoop,
            bool playerDeadOrDowned,
            bool playerRiding,
            IReadOnlyList<VehicleCheckpoint>? vehicles,
            out string feedbackToast)
        {
            feedbackToast = string.Empty;
            if (DesertMode.IsWon(Site))
            {
                feedbackToast = "Questo dungeon è già stato conquistato.";
                return false;
            }
            if (!ctrl.CanEnterDungeon(isCoop, playerDeadOrDowned, playerRiding, out string why))
            {
                feedbackToast = why;
                return false;
            }
            if (!Armed)
            {
                _armedAt = Time.GetTicksMsec() * 0.001;
                feedbackToast = "Una volta dentro non si esce finché il boss non è caduto. Premi ancora per entrare.";
                return false;
            }

            _armedAt = -100.0;
            return ctrl.EnterDungeon(Site, OutPosition, OutYaw, vehicles);
        }
    }

    public partial class LockedDoorNode : Node3D
    {
        public int Price { get; private set; }
        public bool Opened { get; private set; }
        public Opening? Opening { get; set; }
        private StaticBody3D _blocker = null!;
        private MeshInstance3D _doorLeaf = null!;
        /// <summary>The way through is open now.</summary>
        public event Action? Unlocked;

        public static LockedDoorNode Create(Node3D parent, Vector3 pos, Vector3 size, int price)
        {
            var node = new LockedDoorNode { Name = "LockedDungeonDoor", Position = pos, Price = price };
            parent.AddChild(node);

            node._doorLeaf = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.16f, 0.11f), Roughness = 0.80f }
            };
            node.AddChild(node._doorLeaf);

            node._blocker = new StaticBody3D();
            node._blocker.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            node.AddChild(node._blocker);
            return node;
        }

        public bool TryUnlock(IDesertWorldServices world)
        {
            if (Opened || !world.TrySpendPoints(Price)) return false;
            Opened = true;
            _doorLeaf.Visible = false;
            _blocker.CollisionLayer = 0;
            _blocker.CollisionMask = 0;
            Unlocked?.Invoke();
            return true;
        }
    }

    /// <summary>
    /// Coordinates entering 3-level procedural PlanGen catacomb dungeons from DungeonGate nodes:
    /// suspends desert world/terrain/clock/vehicles, runs 3 floors with locked rooms, enemy waves,
    /// shrines and floor-3 boss, and restores the desert cleanly at the exact gate position on win
    /// (or cathedral Sagrato on defeat).
    /// </summary>
    public partial class DesertDungeonController : Node3D
    {
        public sealed class DungeonRunState
        {
            public Site Site = null!;
            public Vector3 OutPos;
            public float OutYaw;
            public int Branch;
            public int CurrentFloor = 1; // 1..3
            public int WavesCleared;     // on the current level
            public int Round;            // waves sent down since the way in (Unity's RoundDirector.Round)
            public bool BossDefeated;
            public List<VehicleCheckpoint> Vehicles = new();
        }

        public const int WavesForExit = 3; // as in Unity (RoundDirector)
        private const float FirstWaveDelay = 8f, WaveBreak = 10f, StallLimit = 120f;

        public static DesertDungeonController? Instance { get; private set; }

        public DungeonRunState? CurrentRun { get; private set; }
        public bool InDungeon => CurrentRun != null;
        public Site? DungeonSite => CurrentRun?.Site;
        public int DungeonBranchNow => CurrentRun?.Branch ?? -1;

        public IDesertWorldServices? WorldServices { get; set; }
        public Node3D? DesertWorldRoot { get; set; }
        public Node3D? PlayerNode { get; set; }
        public PryingEyes.PlayerPerks Perks { get; set; } = new();
        public DesertEnemyDirector? Enemies { get; set; }
        public Action<string>? Announce { get; set; }
        /// <summary>The Direttore's window makes the doors cheaper (Unity's RoomAccessState.PriceMul).</summary>
        public float DoorPriceMul { get; set; } = 1f;
        public event Action? OnWaveCleared;

        public event Action<DungeonRunState>? OnDungeonEntered;
        public event Action<int, Plan>? OnFloorBuilt;
        public event Action<Site, bool, int>? OnDungeonExited;

        /// <summary>Who is still alive of the current wave.</summary>
        public IReadOnlyList<EnemyRig> Wave => _wave;
        public Plan? FloorPlan { get; private set; }
        public Vector3 SpawnPosition { get; private set; }
        public BibliotecaNode? Library { get; private set; }
        public AltareNode? Altar { get; private set; }

        private Node3D? _floorRoot;
        private readonly List<LockedDoorNode> _lockedDoors = new();
        private readonly List<EnemyRig> _wave = new();
        private Vector3 _exitDoorPos, _exitMouth;
        private bool _exitUnlocked;
        private bool _waveRunning, _bossWave, _moths, _bossPending, _cardinalPending;
        private float _waveTimer, _stallTimer, _birthTimer;
        private int _lastAlive, _born;
        private Vector3 _lastFall;
        /// <summary>How many this wave sends in all, and how many of them at once at most.</summary>
        public int WaveTarget { get; private set; }
        public int WaveCap { get; private set; }

        public override void _EnterTree()
        {
            Instance = this;
        }

        public override void _ExitTree()
        {
            if (Instance == this) Instance = null;
        }

        public bool CanEnterDungeon(bool isCoopOrSplit, bool playerDeadOrDowned, bool playerRiding, out string why)
        {
            why = string.Empty;
            if (CurrentRun != null || !DesertMode.Active) { why = "Sei già in un dungeon."; return false; }
            if (isCoopOrSplit) { why = "I dungeon si affrontano da soli: non in cooperativa e non a schermo condiviso."; return false; }
            if (playerDeadOrDowned) { why = "Non da terra."; return false; }
            if (playerRiding) { why = "Scendi dalla moto: dentro non entra."; return false; }
            return true;
        }

        public bool EnterDungeon(
            Site site,
            Vector3 outPos,
            float outYaw,
            IReadOnlyList<VehicleCheckpoint>? vehicles = null)
        {
            if (site == null || CurrentRun != null || !DesertMode.Active || DesertMode.IsWon(site))
                return false;

            var run = new DungeonRunState
            {
                Site = site,
                OutPos = outPos,
                OutYaw = outYaw,
                Branch = DesertMode.DungeonBranch(site),
                CurrentFloor = 1
            };
            if (vehicles != null)
                run.Vehicles.AddRange(vehicles);

            CurrentRun = run;
            DesertMode.Suspend();
            if (DesertWorldRoot != null && IsInstanceValid(DesertWorldRoot))
                DesertWorldRoot.Visible = false;

            BuildDungeonFloor(1);
            OnDungeonEntered?.Invoke(run);
            return true;
        }

        public bool AdvanceFloor()
        {
            if (CurrentRun == null || !_exitUnlocked) return false;
            if (CurrentRun.CurrentFloor >= 3)
                return ExitDungeon(CurrentRun.BossDefeated);

            CurrentRun.CurrentFloor++;
            BuildDungeonFloor(CurrentRun.CurrentFloor);
            return true;
        }

        public override void _Process(double delta) => TickWaves((float)delta);

        // Unity's survival waves (RoundDirector.Survival), one player
        private static int SurvivalTarget(int round) => Math.Clamp(16 + round * 4, 20, 100);
        private static int SurvivalCap(int round) => Math.Clamp(12 + round, 14, 28);
        private static float HpMul(int round) => round <= 16 ? 1f + 0.06f * (round - 1) : 1.9f * MathF.Pow(1.035f, round - 16);
        private static bool IsMothWave(int round) => round > 0 && round % 5 == 0;

        /// <summary>
        /// Unity's rule for a level: three waves open the way on; on the last level the boss then comes down with
        /// one more, and only its fall opens the gate. Waves keep coming afterwards, for the points.
        /// </summary>
        public void TickWaves(float dt)
        {
            var run = CurrentRun;
            if (run == null || Enemies == null) return;
            TickSummons(run, dt);

            for (int i = _wave.Count - 1; i >= 0; i--)
            {
                var e = _wave[i];
                if (IsInstanceValid(e) && !e.IsDead) continue;
                if (IsInstanceValid(e)) _lastFall = e.GlobalPosition;
                _wave.RemoveAt(i);
            }

            if (!_waveRunning)
            {
                if ((_waveTimer -= dt) > 0f) return;
                StartWave(run);
                if (!_waveRunning) return;
            }

            // they are born in small groups, never more than the cap at once
            if (_born < WaveTarget && _wave.Count < WaveCap && (_birthTimer -= dt) <= 0f)
                Birth(run);

            if (_born < WaveTarget) return;
            if (_wave.Count == 0)
            {
                CompleteWave(run, reward: true);
            }
            else if (_wave.Count != _lastAlive)
            {
                _lastAlive = _wave.Count;
                _stallTimer = 0f;
            }
            else if ((_stallTimer += dt) > StallLimit)
            {
                // someone is stuck out of reach: the wave dissolves and does not count
                foreach (var e in _wave) Enemies.Despawn(e);
                _wave.Clear();
                CompleteWave(run, reward: false);
            }
        }

        private void StartWave(DungeonRunState run)
        {
            _waveTimer = WaveBreak;
            if (SpawnRooms().Count == 0) return;
            Enemies!.Reinforcements = Reinforce;

            run.Round++;
            _bossWave = run.CurrentFloor == 3 && run.WavesCleared >= WavesForExit && !run.BossDefeated;
            _moths = !_bossWave && IsMothWave(run.Round);                      // every fifth: the candle procession
            _cardinalPending = !_bossWave && !_moths && run.Round % 8 == 0;    // every eighth: the Cardinal
            _bossPending = _bossWave;
            WaveTarget = SurvivalTarget(run.Round);
            if (_moths) WaveTarget = Math.Min(100, (int)MathF.Round(WaveTarget * 1.6f));
            if (_bossWave) WaveTarget = Math.Max(10, WaveTarget / 2);
            WaveCap = SurvivalCap(run.Round) + (_moths ? 4 : 0);
            _born = _lastAlive = 0;
            _birthTimer = _stallTimer = 0f;
            _waveRunning = true;

            Announce?.Invoke(_bossWave ? $"{Rami.Tutti[run.Branch].bossTitolo}: il signore di questo ramo è sceso a cercarti."
                : _moths ? Edition.F($"PROCESSIONE DEI LUMI {run.Round}")
                : _cardinalPending ? Edition.F($"ONDATA {run.Round}  ·  IL CARDINALE")
                : $"ONDATA {run.Round}");
        }

        private void Birth(DungeonRunState run)
        {
            _birthTimer = MathF.Max(0.28f, 0.65f - run.Round * 0.018f);
            var rooms = SpawnRooms();
            if (rooms.Count == 0) return;
            int batch = Math.Min(_wave.Count < WaveCap / 2 ? 4 : 2, Math.Min(WaveTarget - _born, WaveCap - _wave.Count));
            for (int i = 0; i < batch; i++, _born++)
                _wave.Add(SpawnOne(run, PickRoom(rooms)));
        }

        private EnemyRig SpawnOne(DungeonRunState run, Room room)
        {
            Vector3 pos = SpawnPoint(room);
            float mul = HpMul(run.Round);
            Func<float, float> tougher = hp => hp * mul;
            if (_bossPending)
            {
                _bossPending = false;
                float health = (3200f + 120f * run.Round) * (1f + 0.25f * run.Branch);
                return Enemies!.SpawnBranchBoss(run.Branch, pos, own => MathF.Max(own, health), run.Round);
            }
            string kind = "Cardinale";
            if (_cardinalPending) _cardinalPending = false;
            else kind = PickKind(run, room);
            if (kind is "Soldato" or "Predone")
                return Enemies!.SpawnGunman(kind == "Soldato" ? GunmanKind.Soldato : GunmanKind.Predone, pos, dormant: false, run.Branch, tougher);
            return Enemies!.SpawnEnemy(kind, pos, dormant: false, branchOverride: run.Branch, health: tougher, round: run.Round);
        }

        /// <summary>Unity's PickSurvivalType: the variants arrive as the waves go, armed people from the third; otherwise the
        /// level's own mix.</summary>
        private string PickKind(DungeonRunState run, Room room)
        {
            if (_moths) return "Veglia";
            int round = run.Round;
            if (round >= 6 && GD.Randf() < 0.05f && CountAlive("Statua") == 0) return "Statua";
            if (GD.Randf() < GunmanMix.WaveChance(round) && CountAlive("Soldato") + CountAlive("Predone") < GunmanMix.WaveAlive(round))
                return GunmanMix.WaveKind(GD.Randf()) == GunmanKind.Soldato ? "Soldato" : "Predone";

            float r = GD.Randf();
            float scourge = round >= 3 ? MathF.Min(0.20f, 0.08f + 0.012f * round) : 0f;
            float plague = round >= 4 ? MathF.Min(0.14f, 0.05f + 0.010f * round) : 0f;
            if (r < scourge) return "Flagellante";
            if (r < scourge + plague) return "Appestato";
            if (round >= 4 && r < scourge + plague + 0.13f && CountAlive("Sentinella") < 2) return "Sentinella";
            return Retheme(FloorKind(run), room);
        }

        /// <summary>The level's mix: flyers, heavies from the second, monks.</summary>
        private static string FloorKind(DungeonRunState run)
        {
            int floor = Rami.Piano(run.Branch, run.CurrentFloor);
            float fly = MathF.Min(0.38f, 0.14f + floor * 0.025f);
            float heavy = floor >= 2 ? MathF.Min(0.22f, 0.04f + floor * 0.025f) : 0f;
            float r = GD.Randf();
            if (r < fly) return r < fly * 0.38f ? "Veglia" : floor >= 2 && r < fly * 0.70f ? "Medusa" : "Occhio";
            if (r < fly + heavy) return r < fly + heavy * 0.55f ? "Portachiavi" : "Abate";
            return "Monaco";
        }

        /// <summary>Outside the churches the walkers dress for the theme: in the theatre the monk becomes a Maschera and
        /// the abbot the Direttore, in the sanatorium an Infermiere and the Primario.</summary>
        private string Retheme(string kind, Room room)
        {
            var theme = FloorPlan!.theme;
            if (kind is not ("Monaco" or "Abate") || theme == PryingEyes.Proc.Theme.Albergo || room.church) return kind;
            bool heavy = kind == "Abate";
            if (theme == PryingEyes.Proc.Theme.Teatro) return heavy ? "Direttore" : "Maschera";
            return heavy ? "Primario" : "Infermiere";
        }

        // ------------------------------------------------------------------ called for help
        private readonly List<float> _summons = new();

        /// <summary>The Primario and the Cardinal call: a few more of the floor's own arrive out of the way, one by one.</summary>
        public void Reinforce(int count, Vector3 where)
        {
            float delay = (float)GD.RandRange(2.0, 5.0);
            for (int i = 0; i < count; i++, delay += (float)GD.RandRange(1.5, 4.0))
                _summons.Add(delay);
        }

        private void TickSummons(DungeonRunState run, float dt)
        {
            for (int i = _summons.Count - 1; i >= 0; i--)
            {
                if ((_summons[i] -= dt) > 0f) continue;
                _summons.RemoveAt(i);
                int alive = 0;
                foreach (var e in Enemies!.Enemies)
                    if (IsInstanceValid(e) && !e.IsDead) alive++;
                var rooms = SpawnRooms();
                if (rooms.Count == 0 || alive >= WaveCap + 4) continue;
                Room room = PickRoom(rooms);
                string kind = Retheme(FloorKind(run), room);
                Enemies.SpawnEnemy(kind, SpawnPoint(room), dormant: false, branchOverride: run.Branch, health: own => own, round: run.Round);
            }
        }

        private int CountAlive(string kind)
        {
            int n = 0;
            foreach (var e in _wave)
                if (e.ArchetypeName == kind) n++;
            return n;
        }

        /// <summary>An open room, the bigger the likelier.</summary>
        private static Room PickRoom(List<Room> rooms)
        {
            float total = 0f;
            foreach (var r in rooms) total += r.W * r.D;
            float pick = GD.Randf() * total;
            foreach (var r in rooms)
                if ((pick -= r.W * r.D) <= 0f) return r;
            return rooms[^1];
        }

        private void CompleteWave(DungeonRunState run, bool reward)
        {
            _waveRunning = false;
            _waveTimer = WaveBreak;
            bool boss = _bossWave;
            _bossWave = _bossPending = false;
            if (!reward)
            {
                Announce?.Invoke(Edition.T("Le presenze si sono dissolte."));
                return;
            }

            run.WavesCleared++;
            if (boss) run.BossDefeated = true;
            int points = 100 + 20 * run.Round;
            WorldServices?.AddPoints(points);
            OnWaveCleared?.Invoke();
            if (_moths) Enemies?.SpawnAmmoGift(_lastFall);

            bool enough = run.WavesCleared >= WavesForExit;
            bool done = enough && (run.CurrentFloor < 3 || run.BossDefeated);
            if (done && !_exitUnlocked)
                OpenExit(run);
            else if (enough && !done)
                Announce?.Invoke($"Il pavimento trema: {Rami.Tutti[run.Branch].bossTitolo} scenderà con la prossima ondata.");
            else
                Announce?.Invoke($"Ondata {run.Round} superata  +{points} punti");
        }

        private void OpenExit(DungeonRunState run)
        {
            _exitUnlocked = true;
            _floorRoot?.AddChild(new OmniLight3D
            {
                Name = "FaroUscita",
                Position = _exitMouth + Vector3.Up * 2.1f, // on the doorway: inside the small cabin it blinds
                LightColor = new Color(0.45f, 1f, 0.6f),
                LightEnergy = 0.7f,
                OmniRange = 7f
            }.Pooled());
            Announce?.Invoke(run.CurrentFloor < 3
                ? "Tre ondate superate: il cancello si apre. Resta a combattere o scendi."
                : $"{Rami.Tutti[run.Branch].bossTitolo} è caduto: il portone si apre, sei libero.");
        }

        /// <summary>Where a walking enemy can be born and still reach the player: through doors and arches, not through
        /// windows, secret passages or doors still locked.</summary>
        private List<Room> SpawnRooms()
        {
            var rooms = new List<Room>();
            var plan = FloorPlan;
            if (plan == null) return rooms;

            var seen = new HashSet<int> { Math.Max(0, plan.start) };
            var todo = new Queue<int>(seen);
            while (todo.Count > 0)
            {
                int u = todo.Dequeue();
                foreach (var o in plan.openings)
                {
                    if (o.b < 0 || o.oneSided || o.sill > 0.05f || o.style == OpenStyle.Passaggio) continue;
                    int v = o.a == u ? o.b : o.b == u ? o.a : -1;
                    if (v < 0 || seen.Contains(v) || _lockedDoors.Exists(d => !d.Opened && d.Opening == o)) continue;
                    seen.Add(v);
                    todo.Enqueue(v);
                    var room = plan.rooms[v];
                    if (!room.IsLift && !room.Open && !room.noFloor) rooms.Add(room);
                }
            }

            // not on top of the player
            Vector3 p = PlayerNode != null && IsInstanceValid(PlayerNode) ? PlayerNode.GlobalPosition : SpawnPosition;
            var away = rooms.FindAll(r => new Vector2(r.CenterX - p.X, r.CenterZ - p.Z).Length() > 7f);
            return away.Count > 0 ? away : rooms;
        }

        /// <summary>The doorway of a lift cabin and the room it opens on.</summary>
        private static bool LiftDoor(Plan plan, int lift, out Vector3 mouth, out Room beside)
        {
            var o = plan.openings.Find(q => q.style == OpenStyle.Ascensore && q.b >= 0 && (q.a == lift || q.b == lift));
            mouth = default;
            beside = plan.rooms[Math.Max(0, lift)];
            if (o == null) return false;
            mouth = o.alongX
                ? new Vector3(o.center * 0.1f, 0f, o.line * 0.1f)
                : new Vector3(o.line * 0.1f, 0f, o.center * 0.1f);
            beside = plan.rooms[o.a == lift ? o.b : o.a];
            return true;
        }

        private Vector3 SpawnPoint(Room r)
        {
            float x0 = r.x0 * 0.1f + 0.9f, x1 = r.x1 * 0.1f - 0.9f;
            float z0 = r.z0 * 0.1f + 0.9f, z1 = r.z1 * 0.1f - 0.9f;
            var space = _floorRoot?.GetWorld3D()?.DirectSpaceState;
            using var ball = new SphereShape3D { Radius = 0.4f };
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var at = new Vector3(
                    x1 > x0 ? (float)GD.RandRange(x0, x1) : r.CenterX,
                    0.35f,
                    z1 > z0 ? (float)GD.RandRange(z0, z1) : r.CenterZ);
                if (space == null) return at;
                // not inside the furniture
                using var query = new PhysicsShapeQueryParameters3D { Shape = ball, Transform = new Transform3D(Basis.Identity, at + Vector3.Up * 0.55f) };
                if (space.IntersectShape(query, 1).Count == 0) return at;
            }
            return new Vector3(r.CenterX, 0.35f, r.CenterZ);
        }

        public bool ExitDungeon(bool won)
        {
            if (CurrentRun == null) return false;
            var run = CurrentRun;
            int bonus = 0;

            if (won)
            {
                DesertMode.DungeonsWon.Add(DesertMode.DungeonKey(run.Site));
                bonus = 100 + 50 * run.CurrentFloor;
                WorldServices?.AddPoints(bonus);
            }

            ClearFloorGeometry();
            CurrentRun = null;
            _exitUnlocked = false;

            DesertMode.Resume();
            WorldServices?.RenewFloorAllowances();

            if (DesertWorldRoot != null && IsInstanceValid(DesertWorldRoot))
                DesertWorldRoot.Visible = true;

            if (PlayerNode != null && IsInstanceValid(PlayerNode))
            {
                Vector3 targetPos = won ? run.OutPos : new Vector3(HubPlan.SpawnX, 0.25f, HubPlan.SpawnZ);
                PlayerNode.GlobalPosition = targetPos;
                if (won)
                    PlayerNode.Rotation = new Vector3(0f, run.OutYaw, 0f);
            }

            OnDungeonExited?.Invoke(run.Site, won, bonus);
            return true;
        }

        public IReadOnlyList<LockedDoorNode> LockedDoors => _lockedDoors;
        public bool ExitUnlocked => _exitUnlocked;
        public string ObjectiveText => CurrentRun is not { } run ? ""
            : _exitUnlocked ? (run.CurrentFloor < 3 ? "Cancello aperto: scendi" : "Portone aperto: esci")
            : run.WavesCleared < WavesForExit ? $"Ondate superate {run.WavesCleared}/{WavesForExit}"
            : $"Abbatti {Rami.Tutti[run.Branch].bossTitolo}";
        public Vector3 ExitDoorPosition => _exitDoorPos;

        /// <summary>The floor of the room under these feet, down here (null: none of this floor's rooms).</summary>
        public DesertSurfaceKind? StepOn(Vector3 feet) =>
            _floorRoot != null && IsInstanceValid(_floorRoot) ? DesertInteriors.StepIn(FloorPlan, 0f, _floorRoot.ToLocal(feet)) : null;

        private void BuildDungeonFloor(int floorNumber)
        {
            ClearFloorGeometry();
            if (CurrentRun == null) return;

            int branchFloor = Rami.Piano(CurrentRun.Branch, floorNumber);
            int seed = unchecked(CurrentRun.Site.seed * 7919 + floorNumber * 131 + CurrentRun.Branch * 17);
            var plan = PlanGen.Generate(seed, branchFloor);
            FloorPlan = plan;
            // one shell for the whole floor, that of most of its rooms: the stone of the church wing or the theme's own
            int churchRooms = 0;
            foreach (var r in plan.rooms)
                if (r.church) churchRooms++;
            var st = ShellKit.For(plan.theme, churchRooms * 2 > plan.rooms.Count, CurrentRun.Site.palette);

            _floorRoot = new Node3D { Name = $"DungeonFloor_{CurrentRun.Branch}_{floorNumber}" };
            AddChild(_floorRoot);

            var roomBoxes = new List<RoomBox>(plan.rooms.Count);
            foreach (var room in plan.rooms)
            {
                if (room.Open) continue;
                roomBoxes.Add(DesertSiteBuilder.RoomBoxFromPlan(room, DesertInteriors.Of(room, plan.theme, plan.catacombe)));
            }
            var openings = new List<WallOpening>(plan.openings.Count);
            foreach (var op in plan.openings)
            {
                openings.Add(new WallOpening(
                    op.alongX,
                    op.line * 0.1f,
                    op.Lo * 0.1f,
                    op.Hi * 0.1f,
                    op.sill,
                    op.top,
                    op.Gap,
                    op.Pointed,
                    op.RiseFactor));
            }
            _floorRoot.AddChild(RoomPlanMeshBuilder.BuildFloor("DungeonShell", 0f, roomBoxes, openings, st.Wall, st.Floor, st.Ceiling));
            var glass = new Facades.MeshBuilder();
            Facades.FloorBuilder.Glazing(plan, glass, false);
            glass.Flush(_floorRoot, "Glazing");

            // the guns on the walls, chosen before the furniture so that it keeps clear of them
            var guns = WallGuns(plan, branchFloor);
            foreach (var room in plan.rooms)
            {
                if (room.Open) continue;
                // the middle stays free: the arrival, the books, the altar, the chest
                var clear = new List<Rect2> { new(room.CenterX - 1.3f, room.CenterZ - 1.3f, 2.6f, 2.6f) };
                foreach (var gun in guns)
                    if (gun.Room == room) clear.Add(BeforePanel(gun.Position, gun.Facing));
                DesertSiteBuilder.DressRoomProps(_floorRoot, plan, room, 0f, true, clear.ToArray());
                LightRoom(room);
            }
            foreach (var gun in guns)
            {
                var d = DesertCatalog.WeaponDefinitions[gun.Weapon];
                WallBuyPanelNode.Place(_floorRoot, d.id, d.price, gun.Position, gun.Facing, SiteRuntime.GradeColor(d.grade), false);
            }

            // Locked branch progression doors guarding Negozio / Segreta / Boss rooms
            foreach (var op in plan.openings)
            {
                if (op.b < 0 || op.a < 0 || op.a >= plan.rooms.Count || op.b >= plan.rooms.Count) continue;
                var rtA = plan.rooms[op.a].type;
                var rtB = plan.rooms[op.b].type;
                bool needsLock = rtA == RoomType.Boss || rtB == RoomType.Boss ||
                                 rtA == RoomType.Negozio || rtB == RoomType.Negozio ||
                                 rtA == RoomType.Segreta || rtB == RoomType.Segreta;
                if (!needsLock || op.style == OpenStyle.Ascensore) continue; // the lifts are the way in and out
                bool ax = op.alongX;
                float c = op.center * 0.1f;
                float l = op.line * 0.1f;
                float w = op.width * 0.1f;
                Vector3 pos = ax ? new Vector3(c, 1.25f, l) : new Vector3(l, 1.25f, c);
                Vector3 sz = ax ? new Vector3(w, 2.5f, 0.22f) : new Vector3(0.22f, 2.5f, w);
                int doorPrice = (int)Math.Round((750 + floorNumber * 250) * DoorPriceMul / 10f) * 10;
                var door = LockedDoorNode.Create(_floorRoot, pos, sz, doorPrice);
                door.Opening = op;
                door.Unlocked += BakeNavigation;
                _lockedDoors.Add(door);
            }

            // the player steps out of the arrival lift facing the floor; the way on is the other lift
            var startRoom = plan.rooms[plan.start >= 0 ? plan.start : 0];
            var exitRoom = plan.rooms[plan.exit >= 0 ? plan.exit : plan.rooms.Count - 1];
            SpawnPosition = new Vector3(startRoom.CenterX, 0.25f, startRoom.CenterZ);
            bool hasPlayer = PlayerNode != null && IsInstanceValid(PlayerNode);
            if (hasPlayer)
                PlayerNode!.GlobalPosition = SpawnPosition;
            if (LiftDoor(plan, plan.start, out Vector3 mouth, out Room host) && hasPlayer)
                PlayerNode!.Rotation = new Vector3(0f, Mathf.Atan2(SpawnPosition.X - mouth.X, SpawnPosition.Z - mouth.Z), 0f);

            _exitDoorPos = new Vector3(exitRoom.CenterX, 0f, exitRoom.CenterZ);
            _exitMouth = LiftDoor(plan, plan.exit, out Vector3 wayOut, out _) ? wayOut : _exitDoorPos;
            _exitUnlocked = false;
            CurrentRun.WavesCleared = 0;
            CurrentRun.BossDefeated = false;
            _waveTimer = FirstWaveDelay;

            // Unity's three shrines on every level: the books in the library, the chest in the shop, the altar in the secret room
            var shelves = plan.rooms.Find(r => r.type == RoomType.Biblioteca) ?? host;
            bool wide = shelves.x1 - shelves.x0 >= shelves.z1 - shelves.z0;
            Library = BibliotecaNode.Place(_floorRoot, new Vector3(shelves.CenterX, 0f, shelves.CenterZ), wide, PlayerNode, Perks);
            var secret = plan.rooms.Find(r => r.type == RoomType.Segreta) ?? (floorNumber == 3 ? host : null);
            if (secret != null)
                Altar = AltareNode.Place(_floorRoot, new Vector3(secret.CenterX, 0f, secret.CenterZ));
            var shop = plan.rooms.Find(r => r.type == RoomType.Negozio);
            if (shop != null) PlaceChest(plan, shop, branchFloor);

            OnFloorBuilt?.Invoke(floorNumber, plan);
            BakeNavigation();
        }

        private readonly record struct WallGun(Room Room, int Weapon, Vector3 Position, Basis Facing);

        /// <summary>Unity's PlaceGridWallBuys: a modest gun by the way in and the two good ones in the shop; the little
        /// submachine gun, a cheap source of ammunition, by the way in and in every arena.</summary>
        private static List<WallGun> WallGuns(Plan plan, int floor)
        {
            var guns = new List<WallGun>();
            var rng = new Rng(unchecked(plan.seed + 5));
            bool Hang(int weapon, Room? room)
            {
                if (room == null) return false;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    if (!SiteRuntime.TryWallSpot(plan, room, rng, out Vector3 pos, out Basis rot)) return false;
                    if (guns.Exists(g => g.Position.DistanceSquaredTo(pos) < 16f)) continue;
                    guns.Add(new WallGun(room, weapon, pos, rot));
                    return true;
                }
                return false;
            }

            int[] picks = PickWeapons(plan.seed, floor);
            int supply = Array.FindIndex(DesertCatalog.WeaponDefinitions, d => d.id == "smg_tarantola");
            Room? start = plan.rooms.Find(r => r.type == RoomType.Partenza), shop = plan.rooms.Find(r => r.type == RoomType.Negozio);
            var guards = plan.rooms.FindAll(r => r.type == RoomType.Guardia);
            if (supply >= 0) Hang(supply, start);
            for (int k = 0; k < 3; k++)
                if (!Hang(picks[k], k == 0 ? start : shop))
                    foreach (Room r in guards)
                        if (Hang(picks[k], r)) break;
            foreach (Room arena in plan.rooms.FindAll(r => r.type == RoomType.Candela))
                if (supply >= 0) Hang(supply, arena);
            return guns;
        }

        /// <summary>Unity's three weapons of a floor, one grade up the deeper: a modest one, one of the floor's grade and
        /// one a grade above it. Never the starting pistol, rarely two of a class.</summary>
        private static int[] PickWeapons(int seed, int floor)
        {
            var r = new System.Random(unchecked(seed * 31 + floor * 7 + 5));
            var all = DesertCatalog.WeaponDefinitions;
            int top = Math.Min(5, 2 + floor / 2);
            (int Low, int High)[] bands = { (1, Math.Min(2, top)), (Math.Max(1, top - 1), top), (top, Math.Min(5, top + 1)) };
            var picks = new[] { -1, -1, -1 };
            var classes = new HashSet<string>();
            for (int k = 0; k < 3; k++)
            {
                var pool = new List<int>();
                for (int i = 0; i < all.Length; i++)
                {
                    var d = all[i];
                    if (d.id == "p9_pieta" || d.cityOnly || d.grade < bands[k].Low || d.grade > bands[k].High) continue;
                    if (Array.IndexOf(picks, i) >= 0 || (classes.Contains(d.cls) && r.Next(3) != 0)) continue;
                    pool.Add(i);
                }
                if (pool.Count == 0)
                    for (int i = 0; i < all.Length; i++)
                        if (all[i].id != "p9_pieta" && !all[i].cityOnly && all[i].grade <= top + 1 && Array.IndexOf(picks, i) < 0) pool.Add(i);
                picks[k] = pool[r.Next(pool.Count)];
                classes.Add(all[picks[k]].cls);
            }
            return picks;
        }

        /// <summary>The floor in front of a weapon board, to keep the furniture off it.</summary>
        private static Rect2 BeforePanel(Vector3 at, Basis facing)
        {
            Vector3 mid = at + facing.Z * 0.55f;
            float hx = MathF.Abs(facing.Z.X) > 0.5f ? 0.55f : 0.85f, hz = MathF.Abs(facing.Z.X) > 0.5f ? 0.85f : 0.55f;
            return new Rect2(mid.X - hx, mid.Z - hz, hx * 2f, hz * 2f);
        }

        /// <summary>The mystery chest in the middle of the shop, its eye towards the door.</summary>
        private void PlaceChest(Plan plan, Room shop, int floor)
        {
            var at = new Vector3(shop.CenterX, 0f, shop.CenterZ);
            Vector3 to = Vector3.Back;
            foreach (var op in plan.openings)
            {
                if ((op.a < 0 || plan.rooms[op.a] != shop) && (op.b < 0 || plan.rooms[op.b] != shop)) continue;
                float c = op.center * 0.1f, l = op.line * 0.1f;
                to = (op.alongX ? new Vector3(c, 0f, l) : new Vector3(l, 0f, c)) - at;
                break;
            }
            ScrignoChestNode chest = ScrignoChestNode.Build(_floorRoot!, at, Mathf.RadToDeg(Mathf.Atan2(to.X, to.Z)), ScrignoChestNode.ShopPrice, 1, false);
            chest.Depth = floor;
        }

        /// <summary>The level being played, with everything that stands on it.</summary>
        public Node3D? FloorRoot => _floorRoot;

        /// <summary>A warm candle light in every room, over the cool ones of <see cref="DesertRoomLights"/>: two lamps in
        /// the long halls, falling off with the square of the distance as Unity's, no shadows.</summary>
        private void LightRoom(Room room)
        {
            bool alongX = room.W >= room.D;
            float reach = Math.Max(room.W, room.D) * 0.1f, narrow = Math.Min(room.W, room.D) * 0.1f;
            int lamps = reach > 12f ? 2 : 1;
            for (int i = 0; i < lamps; i++)
            {
                float t = (i + 0.5f) / lamps;
                _floorRoot!.AddChild(new OmniLight3D
                {
                    Position = new Vector3(
                        alongX ? (room.x0 + room.W * t) * 0.1f : room.CenterX,
                        Math.Min(room.wallH - 0.6f, 2.6f),
                        alongX ? room.CenterZ : (room.z0 + room.D * t) * 0.1f),
                    LightColor = new Color(1.0f, 0.72f, 0.46f),
                    LightEnergy = Math.Clamp(0.25f + narrow * 0.1f, 0.45f, 1.1f), // softer where the walls are close
                    OmniRange = reach / lamps * 0.9f + 4f,
                    OmniAttenuation = 2f
                }.Pooled());
            }
        }

        /// <summary>The level's walkable mesh, from its walls and the doors still shut, so enemies go round through the
        /// doorways. Baked again when a door is bought.</summary>
        private void BakeNavigation()
        {
            if (_floorRoot == null) return;
            var mesh = new NavigationMesh
            {
                GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders,
                CellSize = 0.25f,
                CellHeight = 0.25f,
                AgentRadius = 0.25f, // more would close the 1.2 m passages on the grid
                AgentHeight = 1.75f,
                AgentMaxClimb = 0.5f
            };
            using var geometry = new NavigationMeshSourceGeometryData3D();
            NavigationServer3D.ParseSourceGeometryData(mesh, geometry, _floorRoot);
            NavigationServer3D.BakeFromSourceGeometryData(mesh, geometry);

            var region = _floorRoot.GetNodeOrNull<NavigationRegion3D>("Navigation");
            if (region == null)
            {
                region = new NavigationRegion3D { Name = "Navigation" };
                _floorRoot.AddChild(region);
            }
            region.NavigationMesh = mesh;
        }

        private void ClearFloorGeometry()
        {
            _lockedDoors.Clear();
            _wave.Clear();
            _summons.Clear();
            if (Enemies != null) Enemies.Reinforcements = null;
            _waveRunning = _bossWave = _bossPending = _cardinalPending = _moths = false;
            Library = null;
            Altar = null;
            FloorPlan = null;
            Enemies?.ClearAll(); // nobody from the floor (or from the desert) follows
            if (_floorRoot != null && IsInstanceValid(_floorRoot))
                _floorRoot.QueueFree();
            _floorRoot = null;
        }
    }
}
