using System;
using PryingEyes;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GodotKit;
using Production.Economy;
using PryingEyes.Cattedrale;
using PryingEyes.Combat;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>One player as the enemies see them.</summary>
    public sealed class DesertTarget
    {
        public int Seat;
        public Func<Vector3> Position = () => Vector3.Zero;
        public Func<Vector3> Forward = () => Vector3.Forward;
        public Func<Vector3> Velocity = () => Vector3.Zero;
        /// <summary>Alive and on their feet: only then are they hunted, hurt, and a reason to spawn.</summary>
        public Func<bool> Standing = () => true;
        public Action<float, Vector3, string> Hurt;
        /// <summary>Their legs go heavy for so many seconds.</summary>
        public Action<float> Sedate;
        /// <summary>Hauled along at this velocity for so many seconds (a harpoon's line).</summary>
        public Action<Vector3, float> Yank;
        public Func<float> Height = () => 1.75f;
        /// <summary>Where their body is at that height above the feet (a lean takes the head out of cover).</summary>
        public Func<float, Vector3> Body;
        public Vector3 At(float height) => Body?.Invoke(height) ?? Position() + Vector3.Up * height;
        /// <summary>A torch, a headlight or a shot just fired: by night, what lets a shooter make them out from afar.</summary>
        public Func<bool> ShowsLight = () => true;
        /// <summary>Their weapons, for the music boxes they throw.</summary>
        public Func<DesertCombatController> Combat = () => null;

        public bool IsStanding => Standing();
    }

    /// <summary>
    /// Full Desert enemy, gunman patrol, tower sniper, branch boss, chunked navmesh,
    /// loot/powerup drop, and combat-rules director.
    /// Parity port of Unity Enemy.Desert, Enemy.Gunman, Enemy.Sniper, DesertSnipers, DesertNav, Drops &amp; DesertPickup.
    /// </summary>
    public partial class DesertEnemyDirector : Node3D
    {
        public const float SafeRadius = 42f;
        public const float WakeDay = 30f;
        public const float WakeNight = 48f;
        public const float WakePatrolDay = 55f;
        public const float WakePatrolNight = 45f;
        public const float LeashDist = 130f;
        public const float LeashBoss = 220f;
        public const float LeashSeconds = 7f;
        public const float VerticalWeight = 2.2f;
        public const float PackWakeRadius = 16f;
        /// <summary>The walkable meshes of the buildings; the sand's is on the first layer.</summary>
        public const uint IndoorNavLayer = 2;

        private const float NavTileSize = 64f;
        private const float NavWantRadius = 110f;
        private const float NavKeepRadius = 380f;
        private const float NavGridStep = 4f;

        private sealed class TrackedEnemy
        {
            public EnemyRig Rig;
            public string KindName;
            public int Branch;
            public bool IsGunman;
            public Arm GunArm;
            public AimTrack Aim = new AimTrack(Marksmanship.FollowDelay, Marksmanship.FollowLead);
            /// <summary>How long the target has been in sight, how long out of it, and the height of what is seen.</summary>
            public float AimedTime, Blind = 9f, LookIn, SeenHeight = 1.25f;
            public bool Sees;
            /// <summary>One of those about on the sand: gone once far from everybody.</summary>
            public bool Roaming;
            public bool WasShaken;
            public float ShakenTimer;
            public bool KilledByKnife;
            /// <summary>The bike's or the bell's blow is on it: a death meanwhile is theirs.</summary>
            public bool RunOver, Belled;
            /// <summary>The frame and the seat last paid for a hit.</summary>
            public ulong PaidFrame;
            public int PaidSeat = -1;
            /// <summary>Keeps a floor of a place: not one of those about on the sand.</summary>
            public bool Guard;
            /// <summary>Its house, seen from above.</summary>
            public Rect2 House;
            /// <summary>The mark that keeps it down once fallen: a lord's in DesertMode.BossesDown, any other's in
            /// DesertMode.Taken.</summary>
            public long LordMemory;
            public int Id;
            public DesertTarget Quarry;
            /// <summary>After a music box, not after a player.</summary>
            public bool Lured;
            /// <summary>Where its bombs leave from instead of its hand (a ship's rail), given the hand and the quarry's feet.</summary>
            public Func<Vector3, Vector3, Vector3> ThrowFrom;
        }

        private sealed class TrackedSniper
        {
            public SniperRig Rig;
            public long SiteKey;
            public GunmanKind Kind;
            public string WeaponId;
            public float SidearmCooldown;
            public int Id;
            public DesertTarget Quarry;
            public ulong PaidFrame;
            public int PaidSeat = -1;
            /// <summary>Remembers this one as fallen (DesertMode.Taken).</summary>
            public long Memory;
            public bool Belled;
        }

        private const int TowerMemoryLevel = 200;     // DesertMode.Pack(site, 200, n), as Unity's DesertSnipers
        private const float RoofStep = 0.55f;         // the stone a roof sniper stands on to see over the parapet
        private static readonly float[] AlongParapet = { 0f, 0.35f, -0.35f, 0.7f, -0.7f, 1.05f, -1.05f };
        // the outward side of each of TowerSnipers.RoofSpots: east, north, south and two on the west
        private static readonly Vector3[] RoofOutward = { Vector3.Right, Vector3.Back, Vector3.Forward, Vector3.Left, Vector3.Left };
        private readonly Dictionary<long, (Node3D Node, Vector3 Centre)> _towerSteps = new();
        private StandardMaterial3D _stepStone;

        private sealed class NavTile
        {
            public int Cx;
            public int Cz;
            public NavigationRegion3D Region;
        }

        public IDesertAtmosphereState Atmosphere { get; set; }
        public IDesertWorldServices World { get; set; }
        public IDesertCombatBridge CombatBridge { get; set; }
        /// <summary>The players, as the enemies see them: one alone, or several sharing the screen.</summary>
        public List<DesertTarget> Party { get; } = new();

        /// <summary>(who, points)</summary>
        public Action<int, int> OnAwardPoints { get; set; }
        /// <summary>(who, essence)</summary>
        public Action<int, float> OnGrantEssence { get; set; }
        /// <summary>The power-up fills everybody's guns.</summary>
        public Action OnMaxAmmoGranted { get; set; }
        /// <summary>(who, health)</summary>
        public Action<int, int> OnHealPlayer { get; set; }
        public Action<string, Vector3, float, float> OnPlaySound { get; set; }
        /// <summary>(for whom, or -1 for everybody; what)</summary>
        public Action<int, string> OnToast { get; set; }
        /// <summary>A kill of a player's: whose, what did it, whether in the head, and whether it was a boss.</summary>
        public Action<int, PryingEyes.DamageSource, bool, bool> OnKillCredited { get; set; }
        /// <summary>(archetype name, killedByBlast) — used by Pirati dei Kalewi bounties.</summary>
        public Action<string, bool> OnEnemyArchetypeKilled { get; set; }
        /// <summary>(how many, towards where) More of the floor's own come; only the catacombs have them to spare.</summary>
        public Action<int, Vector3> Reinforcements { get; set; }
        /// <summary>(the nearest player, title) The lord of a place has heard them coming.</summary>
        public Action<int, string> OnPlaceLord { get; set; }
        /// <summary>Everyone and everything has just been removed.</summary>
        public Action OnCleared { get; set; }

        public bool InstaKillActive => _instaKillTimer > 0f;
        public bool DoublePointsActive => _doublePointsTimer > 0f;
        /// <summary>What the altar's candle and the tempers give right now: loot, power-up chance, points per kill.</summary>
        public Func<float> LootMul { get; set; }
        public Func<float> DropChanceMul { get; set; }
        public Func<float> KillPointsMul { get; set; }
        /// <summary>Whether the cathedral stands on the sand (with the flying island it does not): then no one is born round it.</summary>
        public Func<bool> CathedralOnSand { get; set; } = () => true;
        /// <summary>A shot, heard far off: id, where, volume, pitch, reach (m), delay (s).</summary>
        public Action<string, Vector3, float, float, float, float> OnGunshot { get; set; }
        private bool IsNight => Atmosphere != null && Atmosphere.Night > 0.35f;

        // Unity's power-ups (Proc/Drops): rare, at most four a day or a catacomb, from a shuffled bag of the four
        private const float PowerUpChance = 0.045f, PowerUpSeconds = 30f, BellRadius = 22f, BellHeard = 55f;
        private const int PowerUpsPerDay = 4;
        private int _powerUpsToday;
        private readonly List<int> _powerUpBag = new();
        private readonly Dictionary<int, float> _gunHitAt = new();     // by seat: when a gunman's bullet last hit them
        private HitscanShooter _fx;
        private bool _wasSuspended;
        private bool _sniperWarned;
        private const float GunEye = 1.52f;

        /// <summary>A new day: four more power-ups may fall.</summary>
        public void Dawn() => _powerUpsToday = 0;
        public int TotalKills { get; private set; }
        public int AwakeEnemyCount { get; private set; }
        public DesertHudBoss CurrentHudBoss { get; private set; } = new DesertHudBoss(false, "", 0f, 1f);

        public IReadOnlyList<EnemyRig> Enemies => _enemyRigs;
        public IReadOnlyList<SniperRig> Snipers => _sniperRigs;
        public IReadOnlyList<PickupRig> Pickups => _pickups;

        private readonly List<TrackedEnemy> _enemies = new();
        private readonly List<EnemyRig> _enemyRigs = new();
        private readonly List<TrackedSniper> _snipers = new();
        private readonly List<SniperRig> _sniperRigs = new();
        private readonly List<PickupRig> _pickups = new();
        private readonly Dictionary<long, NavTile> _navTiles = new();
        private readonly HashSet<long> _populatedTowerKeys = new();
        private readonly List<Site> _siteScratch = new(16);
        private readonly List<long> _keysScratch = new();

        private readonly FireTurns _fireTurns = new();
        private readonly Random _rng = new(20261120);

        private int _nextEntityId = 100;
        private float _timeSec = 0f;
        private float _spawnTimer = 1.5f;
        private float _wakeTimer = 0.25f;
        private float _towerTimer = 0.6f;
        private float _navTimer = 0.4f;
        private float _instaKillTimer = 0f;
        private float _doublePointsTimer = 0f;
        private Vector3 _lastPlayerPos;
        private int _spawnTurn;

        // ------------------------------------------------------------------ the party
        private DesertTarget Nearest(Vector3 from, bool standingOnly = true)
        {
            DesertTarget best = null;
            float bestD2 = float.MaxValue;
            foreach (DesertTarget t in Party)
            {
                if (standingOnly && !t.IsStanding) continue;
                float d2 = t.Position().DistanceSquaredTo(from);
                if (d2 < bestD2) { bestD2 = d2; best = t; }
            }
            return best;
        }

        /// <summary>The one a hunter goes after: the nearest standing, but it does not turn from the one it has
        /// for another only a little closer. With nobody standing, the nearest of all.</summary>
        private DesertTarget Quarry(ref DesertTarget held, Vector3 from)
        {
            DesertTarget near = Nearest(from);
            if (near == null) return held = Nearest(from, standingOnly: false);
            if (held == null || !held.IsStanding || !Party.Contains(held) ||
                near.Position().DistanceTo(from) < held.Position().DistanceTo(from) * 0.75f)
                held = near;
            return held;
        }

        private Vector3 NearestPosition(Vector3 from) => Nearest(from, standingOnly: false)?.Position() ?? _lastPlayerPos;

        /// <summary>The next player in turn who is still up: spawns are shared out among them.</summary>
        private DesertTarget NextInTurn()
        {
            for (int i = 0; i < Party.Count; i++)
            {
                DesertTarget t = Party[(_spawnTurn + i) % Party.Count];
                if (!t.IsStanding) continue;
                _spawnTurn = (_spawnTurn + i + 1) % Party.Count;
                return t;
            }
            return null;
        }

        private void HurtWithin(Vector3 center, float radius, float height, float damage, string source)
        {
            foreach (DesertTarget t in Party)
            {
                if (!t.IsStanding) continue;
                Vector3 p = t.Position();
                if (new Vector2(p.X - center.X, p.Z - center.Z).Length() <= radius && MathF.Abs(p.Y - center.Y) < height)
                    t.Hurt?.Invoke(damage, center, source);
            }
        }

        private int CollectorNear(Vector3 pos, float radius)
        {
            DesertTarget t = Nearest(pos);
            return t != null && t.Position().DistanceTo(pos) <= radius ? t.Seat : -1;
        }

        private bool WatchedByAnyone(EnemyRig rig)
        {
            foreach (DesertTarget t in Party)
                if (t.IsStanding && rig.IsSeenFrom(t.At(1.6f), t.Forward())) return true;
            return false;
        }

        /// <summary>Whose kill it was: whoever struck last, or else the nearest.</summary>
        private int CreditedSeat(int lastHitBy, Vector3 at) => lastHitBy >= 0 ? lastHitBy : Nearest(at, standingOnly: false)?.Seat ?? 0;

        // ------------------------------------------------------------------ DesertMode formulas
        public static float Danger(float x, float z) => 1f + MathF.Min(3f, MathF.Sqrt(x * x + z * z) / 1500f);

        public static int BranchOf(Site s) => (int)((uint)DesertNoise.Hash(s.cx, s.cz, DesertWorld.Seed + 91) % 4u);

        public int DropBranch(Vector3 pos)
        {
            DesertWorld.SitesNearKnown(pos.X, pos.Z, 90f, _siteScratch);
            Site best = null;
            float bestD2 = float.MaxValue;
            for (int i = 0; i < _siteScratch.Count; i++)
            {
                Site s = _siteScratch[i];
                float dx = s.x - pos.X, dz = s.z - pos.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    best = s;
                }
            }
            if (best != null) return BranchOf(best);
            return Math.Clamp((int)((Danger(pos.X, pos.Z) - 1f) / 0.75f), 0, 3);
        }

        // ------------------------------------------------------------------ Public controls / queries
        /// <summary>The knife is in (or out of) this one: a death meanwhile is a knife kill, which doubles the common loot.</summary>
        public void MarkKnifeKill(EnemyRig rig, bool knife)
        {
            for (int i = 0; i < _enemies.Count; i++)
            {
                if (_enemies[i].Rig == rig)
                {
                    _enemies[i].KilledByKnife = knife;
                    return;
                }
            }
        }

        /// <summary>The bike is going through (or has gone through) this one.</summary>
        public void MarkRunOver(EnemyRig rig, bool on)
        {
            if (GodotObject.IsInstanceValid(rig)) rig.FinalBlow = on;
            for (int i = 0; i < _enemies.Count; i++)
            {
                if (_enemies[i].Rig == rig)
                {
                    _enemies[i].RunOver = on;
                    return;
                }
            }
        }

        public int GetAwakePositions(List<Vector3> into)
        {
            into.Clear();
            for (int i = 0; i < _enemies.Count; i++)
            {
                EnemyRig r = _enemies[i].Rig;
                if (!GodotObject.IsInstanceValid(r) || r.IsDead || !r.IsAwake) continue;
                into.Add(r.GlobalPosition);
            }
            return into.Count;
        }

        /// <summary>Takes one enemy off the field without a kill (no points, no loot).</summary>
        public void Despawn(EnemyRig rig)
        {
            int i = _enemies.FindIndex(t => t.Rig == rig);
            if (i < 0) return;
            _fireTurns.Release(_enemies[i].Id);
            _enemies.RemoveAt(i);
            _enemyRigs.Remove(rig);
            if (GodotObject.IsInstanceValid(rig)) rig.QueueFree();
        }

        public void ClearAll()
        {
            _sniperWarned = false;
            for (int i = _enemies.Count - 1; i >= 0; i--)
                if (GodotObject.IsInstanceValid(_enemies[i].Rig)) _enemies[i].Rig.QueueFree();
            _enemies.Clear();
            _enemyRigs.Clear();

            for (int i = _snipers.Count - 1; i >= 0; i--)
                if (GodotObject.IsInstanceValid(_snipers[i].Rig)) _snipers[i].Rig.QueueFree();
            _snipers.Clear();
            _sniperRigs.Clear();
            foreach (var steps in _towerSteps.Values)
                if (GodotObject.IsInstanceValid(steps.Node)) steps.Node.QueueFree();
            _towerSteps.Clear();

            for (int i = _pickups.Count - 1; i >= 0; i--)
                if (GodotObject.IsInstanceValid(_pickups[i])) _pickups[i].QueueFree();
            _pickups.Clear();

            // what they threw or left behind goes with them
            foreach (Node child in GetChildren())
                if (child is DesertBolt or DesertToxicCloud or DesertBomb or DesertHarpoon) child.QueueFree();

            _arriving.Clear();
            _holdings.Clear();

            _populatedTowerKeys.Clear();
            _fireTurns.Clear();
            _powerUpsToday = 0;
            _powerUpBag.Clear();
            _gunHitAt.Clear();
            OnCleared?.Invoke();
            AwakeEnemyCount = 0;
            CurrentHudBoss = new DesertHudBoss(false, "", 0f, 1f);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            if (dt <= 0f || Party.Count == 0) return;
            Tick(dt);
        }

        public void Tick(float dt)
        {
            _timeSec += dt;
            _lastPlayerPos = Party[0].Position();

            if (_instaKillTimer > 0f) _instaKillTimer = Math.Max(0f, _instaKillTimer - dt);
            if (_doublePointsTimer > 0f) _doublePointsTimer = Math.Max(0f, _doublePointsTimer - dt);
            if (DesertMode.Suspended != _wasSuspended)
            {
                _wasSuspended = DesertMode.Suspended;
                _powerUpsToday = 0;     // a catacomb has its own four, and so has the sand on coming out
            }

            _navTimer -= dt;
            if (DesertMode.Suspended)
                ClearNavTiles(); // underground: the sand's walkable mesh would lie right across the level's
            else if (_navTimer <= 0f)
            {
                _navTimer = 0.65f;
                UpdateNavTiles();
            }

            _spawnTimer -= dt;
            if (_spawnTimer <= 0f && !DesertMode.Suspended)
            {
                DesertTarget around = NextInTurn();
                if (around != null) TryPopulateAround(around);
                else _spawnTimer = 2.6f;
            }

            _towerTimer -= dt;
            if (_towerTimer <= 0f && !DesertMode.Suspended)
            {
                _towerTimer = 1.0f;
                UpdateTowerSnipers();
            }

            _wakeTimer -= dt;
            if (_wakeTimer <= 0f)
            {
                _wakeTimer = 0.25f;
                WakeAndLeashTick(dt);
            }

            if (!DesertMode.Suspended) TickGarrisons();
            TickEnemies(dt);
            TickSnipers(dt);
            CleanupPickups();
        }

        // ------------------------------------------------------------------ Chunked NavigationRegion3D
        private void UpdateNavTiles()
        {
            int r = Mathf.CeilToInt(NavWantRadius / NavTileSize);
            foreach (DesertTarget player in Party)
            {
                Vector3 playerPos = player.Position();
                int pcx = Mathf.FloorToInt(playerPos.X / NavTileSize);
                int pcz = Mathf.FloorToInt(playerPos.Z / NavTileSize);

                int builtThisTick = 0;
                for (int dx = -r; dx <= r && builtThisTick < 2; dx++)
                {
                    for (int dz = -r; dz <= r && builtThisTick < 2; dz++)
                    {
                        int cx = pcx + dx;
                        int cz = pcz + dz;
                        float midX = (cx + 0.5f) * NavTileSize;
                        float midZ = (cz + 0.5f) * NavTileSize;
                        float d2 = (midX - playerPos.X) * (midX - playerPos.X) + (midZ - playerPos.Z) * (midZ - playerPos.Z);
                        if (d2 > NavWantRadius * NavWantRadius) continue;

                        long key = Key(cx, cz);
                        if (_navTiles.ContainsKey(key)) continue;

                        NavigationRegion3D region = BuildNavTile(cx, cz);
                        if (region != null)
                        {
                            AddChild(region);
                            _navTiles[key] = new NavTile { Cx = cx, Cz = cz, Region = region };
                            builtThisTick++;
                        }
                    }
                }
            }

            _keysScratch.Clear();
            float keep2 = NavKeepRadius * NavKeepRadius;
            foreach (var kv in _navTiles)
            {
                var mid = new Vector3((kv.Value.Cx + 0.5f) * NavTileSize, 0f, (kv.Value.Cz + 0.5f) * NavTileSize);
                Vector3 near = NearestPosition(mid);
                if ((mid.X - near.X) * (mid.X - near.X) + (mid.Z - near.Z) * (mid.Z - near.Z) > keep2)
                    _keysScratch.Add(kv.Key);
            }
            for (int i = 0; i < _keysScratch.Count; i++)
            {
                long k = _keysScratch[i];
                if (_navTiles.TryGetValue(k, out NavTile tile))
                {
                    if (GodotObject.IsInstanceValid(tile.Region)) tile.Region.QueueFree();
                    _navTiles.Remove(k);
                }
            }
        }

        private void ClearNavTiles()
        {
            if (_navTiles.Count == 0) return;
            foreach (var tile in _navTiles.Values)
                if (GodotObject.IsInstanceValid(tile.Region)) tile.Region.QueueFree();
            _navTiles.Clear();
        }

        private NavigationRegion3D BuildNavTile(int cx, int cz)
        {
            int steps = Mathf.RoundToInt(NavTileSize / NavGridStep);
            float originX = cx * NavTileSize;
            float originZ = cz * NavTileSize;

            var verts = new Vector3[(steps + 1) * (steps + 1)];
            for (int iz = 0; iz <= steps; iz++)
            {
                for (int ix = 0; ix <= steps; ix++)
                {
                    float wx = originX + ix * NavGridStep;
                    float wz = originZ + iz * NavGridStep;
                    float wy = SampleGround(wx, wz);
                    verts[iz * (steps + 1) + ix] = new Vector3(wx - originX, wy, wz - originZ);
                }
            }

            var tris = new List<Vector3>(steps * steps * 6);
            for (int iz = 0; iz < steps; iz++)
            {
                for (int ix = 0; ix < steps; ix++)
                {
                    int i00 = iz * (steps + 1) + ix;
                    int i10 = i00 + 1;
                    int i01 = i00 + (steps + 1);
                    int i11 = i01 + 1;

                    TryAppendWalkableTri(originX, originZ, verts[i00], verts[i10], verts[i11], tris);
                    TryAppendWalkableTri(originX, originZ, verts[i00], verts[i11], verts[i01], tris);
                }
            }

            if (tris.Count < 3) return null;

            var arrMesh = new ArrayMesh();
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = tris.ToArray();
            var indices = new int[tris.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            arrays[(int)Mesh.ArrayType.Index] = indices; // CreateFromMesh skips a surface without them: the tile came out empty
            arrMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            var navMesh = new NavigationMesh
            {
                AgentRadius = 0.45f,
                AgentHeight = 1.9f,
                AgentMaxSlope = 46f,
                AgentMaxClimb = 0.55f,
                CellSize = 0.25f, // the navigation map's own
                CellHeight = 0.25f
            };
            navMesh.CreateFromMesh(arrMesh);

            return new NavigationRegion3D
            {
                Name = $"NavTile_{cx}_{cz}",
                Position = new Vector3(originX, 0f, originZ),
                NavigationMesh = navMesh
            };
        }

        private void TryAppendWalkableTri(float ox, float oz, Vector3 a, Vector3 b, Vector3 c, List<Vector3> into)
        {
            Vector3 center = new Vector3(ox + (a.X + b.X + c.X) / 3f, (a.Y + b.Y + c.Y) / 3f, oz + (a.Z + b.Z + c.Z) / 3f);
            if (World != null)
            {
                if (World.IsInSanctuary(center)) return;
                float? waterY = World.GetWaterSurfaceY(center);
                if (waterY.HasValue && center.Y < waterY.Value - 0.65f) return;
            }
            else if (DesertWorld.DistToCathedral(center.X, center.Z) < SafeRadius)
            {
                return;
            }

            into.Add(a);
            into.Add(b);
            into.Add(c);
        }

        // ------------------------------------------------------------------ Spawning & Roster
        /// <summary>Unity's TickWanderers: round each player in turn, now and then an armed patrol, otherwise one creature at
        /// a time, resting by day and often already hunting from behind by night. Bosses wait underground.</summary>
        private void TryPopulateAround(DesertTarget around)
        {
            Vector3 playerPos = around.Position();
            int total = 0, wanderers = 0, gunmanCount = 0;

            for (int i = 0; i < _enemies.Count; i++)
            {
                EnemyRig r = _enemies[i].Rig;
                if (!GodotObject.IsInstanceValid(r) || r.IsDead) continue;
                total++;
                if (!_enemies[i].Roaming) continue;
                wanderers++;
                if (_enemies[i].IsGunman) gunmanCount++;
            }

            bool night = IsNight;
            int players = Math.Max(1, Party.Count);
            _spawnTimer = (night ? 3f : 5f) / players;

            // up on the flying island or on its rope nobody is hunted from the sand
            if (playerPos.Y > SampleGround(playerPos.X, playerPos.Z) + 45f) return;
            float danger = Danger(playerPos.X, playerPos.Z);

            // as many about as Unity keeps: a few by day, more by night, more still for more players
            int target = Math.Min(night ? 14 : 8, night ? 5 + (int)MathF.Round(2f * danger) : 2 + (int)MathF.Round(danger));
            target = (int)MathF.Round(target * (1f + 0.7f * (players - 1)));
            if (wanderers >= target || total >= 28 + 12 * (players - 1)) return;

            Vector3 back = -around.Forward();
            back.Y = 0f;
            back = back.LengthSquared() > 0.01f ? back.Normalized() : Vector3.Back;

            // now and then, instead of one creature, an armed patrol
            int gunCap = GunmanMix.PatrolCap(players);
            if (gunmanCount < gunCap && _rng.NextDouble() < GunmanMix.PatrolChance(danger, night))
            {
                SpawnPatrol(playerPos, back, danger, night, players, gunCap - gunmanCount);
                return;
            }

            // one creature: dozing anywhere about, or by night mostly awake and coming up behind
            for (int attempt = 0; attempt < 8; attempt++)
            {
                bool awake = night && _rng.NextDouble() < 0.6;
                Vector3 dir = awake ? back.Rotated(Vector3.Up, Mathf.DegToRad((float)_rng.NextDouble() * 230f - 115f))
                    : Vector3.Forward.Rotated(Vector3.Up, (float)_rng.NextDouble() * MathF.Tau);
                Vector3 c = playerPos + dir * (awake ? 46f + (float)_rng.NextDouble() * 18f : 40f + (float)_rng.NextDouble() * 32f);
                if (players > 1 && Party.Exists(t => t.IsStanding && new Vector2(t.Position().X - c.X, t.Position().Z - c.Z).Length() < 36f))
                    continue;   // not under another player's nose
                if (CathedralOnSand() && DesertWorld.DistToCathedral(c.X, c.Z) < SafeRadius) continue;
                if (InSiteFootprint(c.X, c.Z, 7f)) continue;
                c.Y = SampleGround(c.X, c.Z);
                if (!IsSpawnClear(c)) continue;

                string kind = DesertBestiary.PickDesert(new PryingEyes.Proc.Rng(_rng.Next(1, 1 << 28)), PryingEyes.Proc.Theme.Albergo, danger);
                if (DesertBestiary.IsFlying(kind) && !night && !Edition.Pirate) kind = "Monaco";   // the eyes come out at night; pirate parrots fly by day too
                bool armed = kind is "Soldato" or "Predone";
                if (!armed) kind = Recast(kind, c);
                // Pirati dei Kalewi: boarders come down from the sky, by night when awake and now and then by day
                if (kind == Corsairs.Boarder && (awake || _rng.NextDouble() < 0.35) && TryBoarding(around)) return;
                EnemyRig rig = armed
                    ? SpawnGunman(kind == "Soldato" ? GunmanKind.Soldato : GunmanKind.Predone, c, dormant: !awake)
                    : SpawnEnemy(kind, DesertBestiary.IsFlying(kind) ? c + Vector3.Up * 1.8f : c, dormant: !awake);
                Roam(rig);
                if (rig != null && !awake && !rig.IsFlying) rig.SetHomeBounds(new Vector2(c.X - 11f, c.Z - 11f), new Vector2(c.X + 11f, c.Z + 11f));
                if (kind == Corsairs.Drowned) MoreDrowned(rig, c, awake);
                return;
            }
        }

        private void Roam(EnemyRig rig)
        {
            TrackedEnemy te = rig == null ? null : _enemies.Find(t => t.Rig == rig);
            if (te != null) te.Roaming = true;
        }

        /// <summary>Unity's patrols: one to three of a kind, further out than the unarmed; by day standing guard over their
        /// stretch, by night sometimes already hunting from behind or the side.</summary>
        private void SpawnPatrol(Vector3 centre, Vector3 back, float danger, bool night, int players, int room)
        {
            int size = Math.Min(GunmanMix.PatrolSize(danger, (float)_rng.NextDouble()), room);
            for (int attempt = 0; attempt < 8; attempt++)
            {
                bool awake = night && _rng.NextDouble() < GunmanMix.NightHunting;
                Vector3 dir = awake ? back.Rotated(Vector3.Up, Mathf.DegToRad((float)_rng.NextDouble() * 230f - 115f))
                    : Vector3.Forward.Rotated(Vector3.Up, (float)_rng.NextDouble() * MathF.Tau);
                if (!PatrolSpot(centre + dir * (62f + (float)_rng.NextDouble() * 33f), players, out Vector3 first)) continue;
                GunmanKind kind = GunmanMix.PatrolKind(DetermineLand(first), danger, (float)_rng.NextDouble());
                for (int i = 0; i < size; i++)
                {
                    Vector3 spot = first;
                    if (i > 0)
                    {
                        float a = Mathf.DegToRad(i * 137f + (float)_rng.NextDouble() * 60f - 30f);
                        if (!PatrolSpot(first + Vector3.Forward.Rotated(Vector3.Up, a) * (2.2f + (float)_rng.NextDouble() * 1.8f), players, out spot)) continue;
                    }
                    EnemyRig g = SpawnGunman(kind, spot, dormant: !awake);
                    if (g == null) return;
                    Roam(g);
                    if (!awake) g.SetHomeBounds(new Vector2(first.X - 14f, first.Z - 14f), new Vector2(first.X + 14f, first.Z + 14f));
                }
                return;
            }
        }

        /// <summary>Sand where a patrol may stand: well away from the cathedral (their rifles reach far), outside the places,
        /// not under another player's nose and not inside a rock.</summary>
        private bool PatrolSpot(Vector3 c, int players, out Vector3 at)
        {
            at = Vector3.Zero;
            if (players > 1 && Party.Exists(t => t.IsStanding && new Vector2(t.Position().X - c.X, t.Position().Z - c.Z).Length() < 50f)) return false;
            if (CathedralOnSand() && DesertWorld.DistToCathedral(c.X, c.Z) < SafeRadius + 40f) return false;
            if (InSiteFootprint(c.X, c.Z, 7f)) return false;
            c.Y = SampleGround(c.X, c.Z);
            if (!IsSpawnClear(c) || !RoomToStand(c + Vector3.Up * 0.15f, 1.4f)) return false;
            at = c;
            return true;
        }

        private static bool InSiteFootprint(float x, float z, float margin)
        {
            int cx = DesertWorld.CellOf(x), cz = DesertWorld.CellOf(z);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    Site s = DesertWorld.SiteOf(cx + dx, cz + dz);
                    if (s != null && x > s.fx0 - margin && x < s.fx1 + margin && z > s.fz0 - margin && z < s.fz1 + margin) return true;
                }
            return false;
        }

        // ------------------------------------------------------------------ what a place holds
        private sealed class Holding
        {
            public readonly List<EnemyRig> Guards = new();
            public readonly List<PickupRig> Finds = new();
        }

        private readonly Dictionary<(long, int), Holding> _holdings = new();
        private readonly List<((long, int) Unit, SiteGuard Guard)> _arriving = new();

        /// <summary>How many guards are on their feet at a place, and how many things still lie about there.</summary>
        public (int Guards, int Finds) KeptAt(long place)
        {
            int guards = 0, finds = 0;
            foreach (var (unit, held) in _holdings)
            {
                if (unit.Item1 != place) continue;
                guards += held.Guards.Count(r => GodotObject.IsInstanceValid(r) && !r.IsQueuedForDeletion() && !r.IsDead);
                finds += held.Finds.Count(f => GodotObject.IsInstanceValid(f) && !f.IsQueuedForDeletion());
            }
            return (guards, finds);
        }

        private Holding HoldingOf((long, int) unit) => _holdings.TryGetValue(unit, out Holding h) ? h : _holdings[unit] = new Holding();

        public void Garrison((long, int) unit, List<SiteGuard> guards)
        {
            foreach (SiteGuard g in guards) _arriving.Add((unit, g));
        }

        /// <summary>How many of a floor's guards are still about, those on their way included; one that has fallen under
        /// 'lowest' is gone (nobody's kill), and remembered as gone if it was remembered.</summary>
        public int GuardsLeft((long, int) unit, float lowest)
        {
            int left = 0;
            foreach (var coming in _arriving)
                if (coming.Unit == unit) left++;
            if (!_holdings.TryGetValue(unit, out Holding held)) return left;
            foreach (EnemyRig r in held.Guards)
            {
                if (!GodotObject.IsInstanceValid(r) || r.IsQueuedForDeletion() || r.IsDead) continue;
                if (r.GlobalPosition.Y >= lowest)
                {
                    left++;
                    continue;
                }
                long memory = _enemies.Find(t => t.Rig == r)?.LordMemory ?? 0;
                if (memory != 0) (r.IsBoss ? DesertMode.BossesDown : DesertMode.Taken).Add(memory);
                Despawn(r);
            }
            return left;
        }

        /// <summary>The floor is emptied: its guards and what lay there go.</summary>
        public void Withdraw((long, int) unit)
        {
            _arriving.RemoveAll(a => a.Unit == unit);
            if (!_holdings.Remove(unit, out Holding held)) return;
            foreach (EnemyRig r in held.Guards)
                if (GodotObject.IsInstanceValid(r) && !r.IsDead) Despawn(r);
            foreach (PickupRig p in held.Finds)
                if (GodotObject.IsInstanceValid(p)) p.QueueFree();
        }

        /// <summary>A pickup that belongs to a floor and stays until the floor is emptied.</summary>
        public void Keep((long, int) unit, PickupRig pickup) => HoldingOf(unit).Finds.Add(pickup);

        /// <summary>Something lying about in a place; once taken it stays taken.</summary>
        public void Furnish((long, int) unit, PickupVisualKind kind, Vector3 pos, int amount, long memory)
        {
            if (DesertMode.Taken.Contains(memory)) return;
            (string label, Color glow) = kind switch
            {
                PickupVisualKind.Points => ($"{amount} punti", new Color(1f, 0.78f, 0.24f)),
                PickupVisualKind.Ammo => ("Munizioni", new Color(1f, 0.55f, 0.18f)),
                PickupVisualKind.Medikit => ("Medikit", new Color(1f, 0.20f, 0.22f)),
                _ => (Edition.T("Essenza"), new Color(0.45f, 0.78f, 1f))
            };
            Keep(unit, SpawnPickup(pos, label, kind, glow, lifeSec: 0f, who =>
            {
                DesertMode.Taken.Add(memory);
                switch (kind)
                {
                    case PickupVisualKind.Points:
                        OnAwardPoints?.Invoke(who, amount);
                        OnToast?.Invoke(who, $"+{amount} punti");
                        break;
                    case PickupVisualKind.Ammo:
                        Party.Find(t => t.Seat == who)?.Combat()?.AddAmmoFraction(0.5f);
                        OnToast?.Invoke(who, "Munizioni");
                        break;
                    case PickupVisualKind.Medikit:
                        OnHealPlayer?.Invoke(who, amount);
                        OnToast?.Invoke(who, $"Medikit: +{amount} vita");
                        break;
                    default:
                        OnGrantEssence?.Invoke(who, amount);
                        OnToast?.Invoke(who, Edition.F($"Essenza +{amount}"));
                        break;
                }
                OnPlaySound?.Invoke(kind == PickupVisualKind.Medikit ? "pickup_med" : kind == PickupVisualKind.Essence ? "pickup_essence" : "pickup_relic",
                    pos, 0.75f, 1f);
            }));
        }

        /// <summary>One guard a frame takes its place, never on top of a player.</summary>
        private void TickGarrisons()
        {
            for (int i = 0; i < _arriving.Count; i++)
            {
                var (unit, g) = _arriving[i];
                if (Party.Exists(t => t.IsStanding && t.Position().DistanceTo(g.Position) < 5f)) continue;
                _arriving.RemoveAt(i);
                SpawnGuard(unit, g);
                return;
            }
        }

        private EnemyRig SpawnGuard((long, int) unit, SiteGuard g, bool quiet = false)
        {
            EnemyRig rig;
            Func<float, float> tougher = hp => hp * g.HpMul;
            if (g.LordTitle != null)
                rig = SpawnEnemy(g.Kind, g.Position, dormant: true, branchOverride: g.Branch, customBossTitle: g.LordTitle,
                    health: own => MathF.Max(own * g.HpMul, g.LordHealth), boss: true, tint: BossTint(g.Branch));
            else if (g.Kind is "Soldato" or "Predone")
                rig = SpawnGunman(g.Kind == "Soldato" ? GunmanKind.Soldato : GunmanKind.Predone, g.Position, dormant: true, health: tougher);
            else
                rig = SpawnEnemy(g.Kind, DesertBestiary.IsFlying(g.Kind) ? g.Position + Vector3.Up * 1.6f : g.Position, dormant: true,
                    health: tougher);
            if (rig == null) return null;

            rig.MoveSpeed *= g.SpeedMul;
            if (!rig.IsFlying) rig.SetHomeBounds(g.HomeMin, g.HomeMax);
            TrackedEnemy tracked = _enemies.Find(t => t.Rig == rig);
            if (tracked != null)
            {
                tracked.Guard = true;
                tracked.House = g.House;
                tracked.LordMemory = g.Memory;
            }
            rig.NavigationLayers = IndoorNavLayer;
            HoldingOf(unit).Guards.Add(rig);

            if (g.LordTitle == null || quiet) return rig;
            OnPlaceLord?.Invoke(Nearest(g.Position)?.Seat ?? 0, g.LordTitle);
            OnPlaySound?.Invoke("boss_roar", g.Position, 0.8f, 0.85f);
            return rig;
        }

        /// <summary>The Conte (the fourth branch) wears a darker purple than the Cardinal.</summary>
        private static Color? BossTint(int branch) => branch == 3 ? new Color(0.75f, 0.32f, 0.36f) : null;

        public EnemyRig SpawnBranchBoss(int branch, Vector3 pos, Func<float, float> health = null, int round = 0)
        {
            int idx = Math.Clamp(branch, 0, Rami.Tutti.Length - 1);
            RamoDef ramo = Rami.Tutti[idx];
            string bossType = ramo.bossTipo ?? "Cardinale";
            pos.Y = SampleGround(pos.X, pos.Z);
            EnemyRig boss = SpawnEnemy(bossType, pos, dormant: false, branchOverride: idx, customBossTitle: ramo.bossTitolo, health: health,
                round: round, boss: true, tint: BossTint(idx));
            if (boss != null)
            {
                OnToast?.Invoke(-1, DesertMode.Suspended ? $"{ramo.bossTitolo} è sceso in campo!" : $"{ramo.bossTitolo} è apparso nel deserto!");
                OnPlaySound?.Invoke("boss_roar", pos, 1.0f, 1.0f);
            }
            return boss;
        }

        /// <param name="health">The kind's health in, the one to give out (the catacombs' waves have their own curve
        /// instead of the sand's distance from home); null for the desert's.</param>
        /// <param name="round">The catacombs' wave, 0 on the sand: it sets the horde's pace and the Cardinal's health.</param>
        public EnemyRig SpawnEnemy(string kindName, Vector3 pos, bool dormant = true, int branchOverride = -1, string customBossTitle = null,
            Func<float, float> health = null, int round = 0, bool boss = false, Color? tint = null)
        {
            if (!boss) kindName = Recast(kindName, pos);
            Species kind = DesertBestiary.Of(kindName);
            float danger = Danger(pos.X, pos.Z);
            int branch = branchOverride >= 0 ? branchOverride : DropBranch(pos);
            boss |= kind.Boss;

            float baseHp = kindName == "Cardinale"
                ? kind.Health + 1300f * (Math.Max(1, Party.Count) - 1) + 120f * Math.Max(1, round)
                : kind.Health;
            float speed = kind.Speed((float)_rng.NextDouble());
            if (health == null) speed *= 1f + 0.06f * (danger - 1f);
            // the horde's pace, growing up to the tenth wave (Unity's survival mode, the sand too)
            speed *= kind.Flying ? 1.15f : Mathf.Lerp(1.6f, 2.2f, Math.Clamp((round - 1) / 9f, 0f, 1f));

            var rig = new EnemyRig
            {
                Name = $"Enemy_{kindName}_{_nextEntityId}",
                EnemyId = $"{kindName}_{_nextEntityId}",
                ArchetypeName = kindName,
                ModelPath = kind.Model,
                VisualFactory = kind.Build,
                DressVisual = DesertEnemyLooks.For(kindName),
                MeleeClipPath = "res://assets/Models/Monaco/mischia.fbx",
                ClipPace = kind.Model.Contains("/Abate/") ? 0.85f : 1f,
                MaxHealth = health?.Invoke(baseHp) ?? baseHp * (0.85f + 0.30f * danger),
                MoveSpeed = speed,
                Behavior = kind.Behavior,
                ModelScale = kind.Scale,
                Impact = kind.Impact,
                IsBoss = boss,
                BossTitle = customBossTitle ?? (kindName == "Cardinale" ? Edition.T("Il Cardinale") : ""),
                IsFlying = kind.Flying,
                MeleeDamage = kind.Damage,
                MeleeSpread = kind.Spread,
                MeleeCooldown = kind.Cooldown,
                MeleeReach = kind.Reach,
                AttackRange = kind.Stop,
                EnrageDamage = kind.EnrageDamage,
                EnrageSpeed = kind.EnrageSpeed,
                DamageResistance = kind.Resist,
                MeleeResistance = kind.MeleeResist,
                BodyRadius = kind.BodyRadius,
                BodyHeight = kind.BodyHeight,
                HeadAt = kind.HeadAt,
                HeadRadius = kind.HeadRadius,
                VolleyCount = kind.Volley,
                EnragedVolley = kind.EnragedVolley,
                CastWindup = kind.CastWindup,
                CastCooldown = kind.CastCooldown,
                ShootRange = 18f,
                SpottedEvery = kind.SpottedEvery,
                Strikes = kind.Strikes,
                VisualTintR = tint?.R ?? 1f,
                VisualTintG = tint?.G ?? 1f,
                VisualTintB = tint?.B ?? 1f,
                GlowColor = kind.Glow,
                AggroRange = 0f      // the director wakes them (Unity's WakeTick), not each by itself
            };

            var tracked = new TrackedEnemy
            {
                Rig = rig,
                KindName = kindName,
                Branch = branch,
                IsGunman = false,
                Id = _nextEntityId++
            };

            WireRigCallbacks(tracked, pos);
            rig.Position = pos;     // before _Ready, which remembers it as home (the director sits at the origin)
            AddChild(rig);
            rig.SetDormant(dormant);

            _enemies.Add(tracked);
            _enemyRigs.Add(rig);
            CombatBridge?.ReportEnemyState(rig.EnemyId, pos, false);
            return rig;
        }

        public EnemyRig SpawnGunman(GunmanKind kind, Vector3 pos, bool dormant = true, int branchOverride = -1, Func<float, float> health = null)
        {
            int variant = _nextEntityId;
            string weaponId = Gunmen.Weapon(kind, sniper: false, variant);
            Arm arm = Gunmen.ArmOf(weaponId);
            float danger = Danger(pos.X, pos.Z);

            float baseHp = Gunmen.Health(kind, sniper: false);
            float baseSpeed = Gunmen.Speed(kind, (float)_rng.NextDouble());
            string kindName = kind == GunmanKind.Predone ? "Predone" : "Soldato";
            string modelPath = kind == GunmanKind.Predone
                ? "res://assets/Models/Gunmen/predone.fbx"
                : "res://assets/Models/Gunmen/soldato.fbx";

            var rig = new EnemyRig
            {
                Name = $"Gunman_{kindName}_{_nextEntityId}",
                EnemyId = $"{kindName}_{_nextEntityId}",
                ArchetypeName = kindName,
                ModelPath = modelPath,
                MaxHealth = health?.Invoke(baseHp) ?? baseHp * (0.85f + 0.30f * danger),
                MoveSpeed = health != null ? baseSpeed : baseSpeed * (1f + 0.06f * (danger - 1f)),
                WeaponId = weaponId,
                Behavior = EnemyBehaviorKind.Gunman,
                CanShoot = true,
                ShootRange = arm.Range,
                GunNearDist = arm.Near,
                GunFarDist = arm.Far,
                GunWindup = arm.Windup,
                GunRest = arm.Rest + arm.RestSpread * (float)_rng.NextDouble(),
                GunDamage = arm.Damage,
                GunBurstCount = arm.Burst,
                GunBurstGap = arm.Gap,
                GunMagazine = Math.Clamp(GunDef(weaponId)?.mag ?? 8, 5, 30),
                AggroRange = 0f,
                VisualTintR = 1f,
                VisualTintG = 1f,
                VisualTintB = 1f,
                GlowColor = kind == GunmanKind.Soldato ? new Color(0.95f, 0.38f, 0.16f) : new Color(0.88f, 0.62f, 0.25f)
            };

            var tracked = new TrackedEnemy
            {
                Rig = rig,
                KindName = kindName,
                Branch = branchOverride >= 0 ? branchOverride : DropBranch(pos),
                IsGunman = true,
                GunArm = arm,
                Id = _nextEntityId++
            };

            WireRigCallbacks(tracked, pos);
            rig.Position = pos;     // before _Ready, which remembers it as home (the director sits at the origin)
            AddChild(rig);
            rig.SetDormant(dormant);

            _enemies.Add(tracked);
            _enemyRigs.Add(rig);
            CombatBridge?.ReportEnemyState(rig.EnemyId, pos, false);
            return rig;
        }

        private void WireRigCallbacks(TrackedEnemy tracked, Vector3 spawnPos)
        {
            EnemyRig rig = tracked.Rig;

            rig.GetTargetPosition = () =>
            {
                // Lure music box overrides target for non-boss enemies
                tracked.Lured = false;
                if (!rig.IsBoss)
                {
                    Vector3 bestLure = Vector3.Zero;
                    float bestD2 = 36f * 36f;
                    foreach (DesertTarget player in Party)
                    {
                        var lures = player.Combat()?.ActiveLures;
                        if (lures == null) continue;
                        for (int i = 0; i < lures.Count; i++)
                        {
                            if (lures[i].until <= _timeSec) continue;
                            float d2 = lures[i].pos.DistanceSquaredTo(rig.GlobalPosition);
                            if (d2 < bestD2) { bestD2 = d2; bestLure = lures[i].pos; tracked.Lured = true; }
                        }
                    }
                    if (tracked.Lured) return bestLure;
                }
                return Quarry(ref tracked.Quarry, rig.GlobalPosition)?.Position() ?? _lastPlayerPos;
            };

            rig.WatchedByAnyone = WatchedByAnyone;
            rig.CheckLineOfSight = HasLineOfSight;

            rig.CanTakeFireTurn = _ => _fireTurns.Take(tracked.Id, tracked.Quarry?.Seat ?? 0, sniper: false, _timeSec,
                tracked.GunArm != null ? tracked.GunArm.Windup + tracked.GunArm.Burst * tracked.GunArm.Gap + 0.6f : 1.5f,
                FireTurns.AtOnce(Party.Count, IsNight));
            rig.ReleaseFireTurn = _ => _fireTurns.Release(tracked.Id);
            if (tracked.IsGunman)
            {
                rig.GunSeenFor = () => tracked.Blind <= 0.35f && tracked.AimedTime > 0f && !tracked.Lured && !Sheltered(tracked.Quarry) ? tracked.AimedTime : -1f;
                // the bolt going home as the rifle comes up: the warning for whoever is not looking
                rig.OnGunAim = r => OnPlaySound?.Invoke("boltfwd", r.GlobalPosition + Vector3.Up * GunEye, 0.75f, 0.92f + (float)_rng.NextDouble() * 0.13f);
                rig.OnGunReload = r => OnPlaySound?.Invoke("magout", r.GlobalPosition + Vector3.Up * 1.2f, 0.5f, 1f);
            }

            rig.OnWoken = r =>
            {
                WakeNearbyPack(r.GlobalPosition, PackWakeRadius);
            };

            rig.OnDamaged = (r, dmg, head, hitPos) =>
            {
                tracked.WasShaken = true;
                tracked.ShakenTimer = 1.1f;
                WakeNearbyPack(r.GlobalPosition, PackWakeRadius);
                if (r.Health > 0f && !r.DamageOverTime) PayHit(ref tracked.PaidFrame, ref tracked.PaidSeat, r.LastHitBy, r.GlobalPosition);
            };

            rig.OnAttackHit = dmg =>
            {
                // a blow at a music box hurts nobody
                if (tracked.Lured) return;
                DesertTarget t = tracked.Quarry ?? Nearest(rig.GlobalPosition);
                if (t == null || !t.IsStanding) return;
                t.Hurt?.Invoke(dmg, rig.GlobalPosition, tracked.KindName);
                if (tracked.KindName == "Infermiere") t.Sedate?.Invoke(2.8f);
            };

            rig.OnMeleeBegin = r =>
            {
                if (tracked.KindName == "Portachiavi") OnPlaySound?.Invoke("bell", r.GlobalPosition + Vector3.Up * 1.4f, 0.65f, 1.6f);
                else if (r.IsFlying) OnPlaySound?.Invoke("whizz", r.AimPoint, 0.55f, 0.7f);
                else OnPlaySound?.Invoke("knife_swish", r.GlobalPosition + Vector3.Up * 1.2f, 0.8f, r.ModelScale > 1.2f ? 0.58f : 0.72f);
                if (!r.IsFlying)
                {
                    Color arcTint = r.IsBoss ? new Color(1f, 0.45f, 0.14f)
                        : tracked.KindName == Corsairs.Drowned ? new Color(0.58f, 0.90f, 0.84f)
                        : new Color(0.92f, 0.90f, 0.84f);
                    float arcRad = r.IsBoss ? 2.15f : 1.35f * Math.Clamp(r.ModelScale, 0.85f, 1.4f);
                    ImpactFx.Of(this)?.SlashArc(r.GlobalPosition + Vector3.Up * (1.15f * r.ModelScale),
                        -r.GlobalBasis.Z, r.GlobalBasis.X, arcTint, arcRad, heavy: r.IsBoss || r.IsEnraged);
                }
            };

            rig.OnShotCharge = r => OnPlaySound?.Invoke("scope_tone", r.AimPoint, 0.6f, 0.45f);
            Species species = DesertBestiary.Of(tracked.KindName);
            // its voice as it wakes (and as it dies: HandleEnemyKilled); the leaper's spring; a body coming down raises dust
            if (species.Cry != null)
            {
                Action<EnemyRig> woke = rig.OnWoken;
                rig.OnWoken = r =>
                {
                    woke?.Invoke(r);
                    OnPlaySound?.Invoke(species.Cry, r.AimPoint, 0.85f, 0.92f + (float)_rng.NextDouble() * 0.16f);
                };
            }
            rig.OnLeap = r => OnPlaySound?.Invoke("knife_swish", r.GlobalPosition + Vector3.Up, 0.75f, 0.48f);
            rig.OnBodyLanded = (r, at, speed) => BodyDown(at, speed, r.ModelScale);
            rig.OnBolts = (r, origin, aim, count) => LaunchBolts(tracked, species, origin, aim, count);

            rig.OnSpotted = r =>
            {
                if (tracked.KindName == "Maschera")
                {
                    // the usher's whistle: whoever is near comes running
                    OnPlaySound?.Invoke("whistle", r.GlobalPosition + Vector3.Up * 1.6f, 1f, 0.96f + (float)_rng.NextDouble() * 0.1f);
                    WakeNearbyPack(r.GlobalPosition, 46f);
                }
                else if (tracked.KindName == "Primario" && Reinforcements != null)
                {
                    OnPlaySound?.Invoke("bell", r.GlobalPosition + Vector3.Up * 2f, 0.9f, 0.62f);
                    Reinforcements(2, r.GlobalPosition);
                }
            };

            rig.OnRangedShot = (r, origin, dir, dmg) =>
            {
                FireGunmanShot(tracked, origin);
            };

            rig.OnPlagueBurst = (r, center) => PlagueBurst(r, center);

            rig.OnBossRingStart = (r, center) =>
            {
                OnPlaySound?.Invoke("boss_roar", center + Vector3.Up * 2f, 0.9f, 1.08f);
                ImpactFx.Of(this)?.AlarmWave(center + Vector3.Up * 0.4f, new Color(1f, 0.42f, 0.12f), 3.6f);
            };

            rig.OnBossEnrage = r =>
            {
                OnPlaySound?.Invoke("boss_roar", r.GlobalPosition + Vector3.Up * 2f, 1.0f, 0.92f);
                ImpactFx.Of(this)?.AlarmWave(r.GlobalPosition + Vector3.Up * 1.4f, new Color(1f, 0.26f, 0.08f), 4.2f);
                if (!string.IsNullOrEmpty(r.BossTitle))
                    OnToast?.Invoke(-1, $"{Edition.T(r.BossTitle)} è furioso!");
            };

            rig.OnBossRingWave = (r, center, radius) =>
            {
                OnPlaySound?.Invoke("blast", center, 0.95f, 0.72f);
                ImpactFx.Of(this)?.Blast(center + Vector3.Up * 0.4f, radius, new Color(1f, 0.35f, 0.1f));
                BodyDown(center, 12f, radius * 0.55f);
                float damage = r.IsEnraged ? 28f : 22f;
                foreach (DesertTarget t in Party)
                {
                    if (!t.IsStanding) continue;
                    Vector3 p = t.Position();
                    if (new Vector2(p.X - center.X, p.Z - center.Z).Length() > radius || MathF.Abs(p.Y - center.Y) > 2.2f) continue;
                    if (HasLineOfSight(center + Vector3.Up, p + Vector3.Up)) t.Hurt?.Invoke(damage, center, tracked.KindName);
                }
            };

            rig.OnBossSummon = (r, around) =>
            {
                OnPlaySound?.Invoke("bell", around + Vector3.Up * 3f, 0.9f, 0.7f);
                OnToast?.Invoke(-1, Edition.F($"{r.BossTitle} chiama i suoi monaci"));
                int count = r.IsEnraged ? 4 : 3;
                if (Reinforcements != null)
                {
                    Reinforcements(count, around);
                    return;
                }
                for (int i = 0; i < count; i++)
                {
                    float a = (float)_rng.NextDouble() * MathF.Tau;
                    Vector3 sp = around + new Vector3(MathF.Cos(a) * 3.8f, 0f, MathF.Sin(a) * 3.8f);
                    sp.Y = SampleGround(sp.X, sp.Z);
                    if (IsSpawnClear(sp))
                        SpawnEnemy("Monaco", sp, dormant: false);
                }
            };

            rig.CanBeginMelee = _ => CountMeleeSwinging() < 3;
            rig.OneShot = () => InstaKillActive;
            rig.OnKilled = r => HandleEnemyKilled(tracked);
            WireCorsair(tracked);
        }

        private int CountMeleeSwinging()
        {
            int n = 0;
            for (int i = 0; i < _enemies.Count; i++)
                if (GodotObject.IsInstanceValid(_enemies[i].Rig) && !_enemies[i].Rig.IsDead && _enemies[i].Rig.IsSwinging) n++;
            return n;
        }

        // ------------------------------------------------------------------ Bolts & the plague
        /// <summary>One bolt, or a fan centred on the aim.</summary>
        private void LaunchBolts(TrackedEnemy tracked, Species kind, Vector3 origin, Vector3 aim, int count)
        {
            bool marksman = kind.Behavior == EnemyBehaviorKind.Marksman;
            OnPlaySound?.Invoke(marksman ? "magia_fuoco" : "magia_gelo", origin, marksman ? 0.8f : 0.6f, marksman ? 0.83f : 0.7f);
            Vector3 to = aim - origin;
            for (int i = 0; i < count; i++)
            {
                float yaw = count == 1 ? 0f : Mathf.DegToRad((i - (count - 1) * 0.5f) * 13f);
                // the marksman's bolt is always the same; the casters' vary a little
                float damage = kind.BoltDamage + (marksman ? 0f : (float)_rng.NextDouble() * 5f);
                DesertBolt bolt = DesertBolt.Launch(this, Party, origin, origin + to.Rotated(Vector3.Up, yaw), damage, marksman);
                bolt.OnImpact = at => OnPlaySound?.Invoke("knife_stab", at, 0.35f, 1.3f);
            }
        }

        /// <summary>The Appestato bursts: it hurts whoever is near, other creatures most of all, and leaves its cloud.</summary>
        private void PlagueBurst(EnemyRig bursting, Vector3 centre)
        {
            const float radius = 3.6f;
            OnPlaySound?.Invoke("blast", centre, 0.9f, 1.1f);
            foreach (DesertTarget t in Party)
            {
                if (!t.IsStanding) continue;
                float d = centre.DistanceTo(t.Position() + Vector3.Up);
                if (d <= radius && HasLineOfSight(centre, t.Position() + Vector3.Up))
                    t.Hurt?.Invoke(Mathf.Lerp(34f, 10f, d / radius), centre, "Appestato");
            }
            foreach (TrackedEnemy te in _enemies.ToArray())
            {
                EnemyRig r = te.Rig;
                if (r == bursting || !GodotObject.IsInstanceValid(r) || r.IsDead) continue;
                float d = centre.DistanceTo(r.AimPoint);
                if (d <= radius && HasLineOfSight(centre, r.AimPoint)) r.TakeDamage(Mathf.Lerp(320f, 90f, d / radius), false, r.AimPoint, r.AimPoint - centre, true);
            }

            DesertToxicCloud cloud = DesertToxicCloud.Spawn(this, bursting.GlobalPosition);
            cloud.OnTick = at =>
            {
                HurtWithin(at, DesertToxicCloud.Radius, 2.2f, 4f, "Appestato");
                foreach (TrackedEnemy te in _enemies.ToArray())
                {
                    EnemyRig r = te.Rig;
                    if (!GodotObject.IsInstanceValid(r) || r.IsDead || r.IsFlying) continue;
                    Vector3 p = r.GlobalPosition;
                    if (MathF.Abs(p.Y - at.Y) <= 2.2f && new Vector2(p.X - at.X, p.Z - at.Z).Length() <= DesertToxicCloud.Radius)
                        r.TakeDamage(30f, false, r.AimPoint, Vector3.Up, true);
                }
            };
        }

        // ------------------------------------------------------------------ Gunman Marksmanship
        private void FireGunmanShot(TrackedEnemy tracked, Vector3 muzzle)
        {
            Arm arm = tracked.GunArm;
            if (arm == null) return;

            HearShot(arm.Id, muzzle, 0.9f, 0.94f + (float)_rng.NextDouble() * 0.11f, longRifle: false);
            var ends = new List<Vector3>(3);

            DesertTarget quarry = tracked.Quarry ?? Nearest(muzzle);
            if (quarry == null) return;
            Vector3 pPos = quarry.Position();
            Vector3 pEye = quarry.At(1.35f);
            Vector3 pVel = quarry.Velocity();

            tracked.Aim.Point(out float ax, out float ay, out float az);
            Vector3 aimTarget = new Vector3(ax, ay, az);
            Vector3 baseDir = (aimTarget - muzzle);
            if (baseDir.LengthSquared() < 0.0001f) baseDir = Vector3.Forward;
            baseDir = baseDir.Normalized();

            float dist = muzzle.DistanceTo(pEye);
            float lateral = (pVel - baseDir * pVel.Dot(baseDir)).Length();
            bool moving = tracked.Rig.Velocity.LengthSquared() > 0.2f;
            // a hit is not followed by the whole volley, and a runner is harder to find than one standing still
            float sinceHit = _gunHitAt.TryGetValue(quarry.Seat, out float was) ? _timeSec - was : 99f;
            float cone = Marksmanship.Cone(arm.Spread, tracked.AimedTime, lateral, dist, moving, IsNight, tracked.WasShaken, pVel.Length(), sinceHit);
            Marksmanship.InCone(baseDir.X, baseDir.Y, baseDir.Z, cone, (float)_rng.NextDouble(), (float)_rng.NextDouble(),
                out float bx, out float by, out float bz);
            Vector3 shotBase = new Vector3(bx, by, bz);

            int pellets = Math.Max(1, arm.Pellets);
            var totalDamage = new float[Party.Count];
            bool heardWhizz = false;

            for (int p = 0; p < pellets; p++)
            {
                Vector3 dir = shotBase;
                if (arm.PelletSpread > 0f)
                {
                    Marksmanship.InCone(shotBase.X, shotBase.Y, shotBase.Z, arm.PelletSpread,
                        (float)_rng.NextDouble(), (float)_rng.NextDouble(), out float px, out float py, out float pz);
                    dir = new Vector3(px, py, pz);
                }

                // Check world obstruction first
                float maxRange = arm.Range * 1.15f;
                if (RaycastWorldObstruction(muzzle, dir, maxRange, out float hitDist))
                    maxRange = hitDist;

                int hit = -1;
                float nearest = float.MaxValue;
                for (int i = 0; i < Party.Count; i++)
                {
                    if (!Party[i].IsStanding) continue;
                    Vector3 foot = Party[i].At(0.35f);
                    Vector3 head = Party[i].At(1.55f);
                    if (Marksmanship.Meets(muzzle.X, muzzle.Y, muzzle.Z, dir.X, dir.Y, dir.Z, maxRange,
                        foot.X, foot.Y, foot.Z, head.X, head.Y, head.Z, Marksmanship.BodyRadius, out float along) && along < nearest)
                    {
                        nearest = along;
                        hit = i;
                    }
                }
                if (p < 3) ends.Add(muzzle + dir * (hit >= 0 ? nearest : maxRange));
                if (hit >= 0)
                {
                    totalDamage[hit] += arm.Damage;
                }
                else if (!heardWhizz)
                {
                    float pass = Marksmanship.PassingDistance(muzzle.X, muzzle.Y, muzzle.Z, dir.X, dir.Y, dir.Z,
                        maxRange, pEye.X, pEye.Y, pEye.Z);
                    if (pass <= Marksmanship.WhizzRadius)
                    {
                        heardWhizz = true;
                        OnPlaySound?.Invoke("whizz", pEye + dir * 0.4f, 0.72f, 0.95f + (float)_rng.NextDouble() * 0.14f);
                    }
                }
            }

            ShotEffects(arm.Id, muzzle, ends, longRifle: false);
            for (int i = 0; i < Party.Count; i++)
            {
                if (totalDamage[i] <= 0f) continue;
                Party[i].Hurt?.Invoke(totalDamage[i], muzzle, tracked.KindName);
                _gunHitAt[Party[i].Seat] = _timeSec;
            }
        }

        private static Production.Weapons.WeaponDef GunDef(string id) => Array.Find(DesertCatalog.WeaponDefinitions, w => w.id == id);

        /// <summary>A gun is heard far off, and late from far (Unity).</summary>
        private void HearShot(string weaponId, Vector3 at, float volume, float pitch, bool longRifle)
        {
            if (OnGunshot == null)
            {
                OnPlaySound?.Invoke(weaponId, at, volume, pitch);
                return;
            }
            var def = GunDef(weaponId);
            bool quiet = def != null && def.suppressed;
            float dist = at.DistanceTo(NearestPosition(at));
            OnGunshot(quiet ? def.snd + "_sup" : weaponId, at, quiet ? 0.4f : volume, pitch, longRifle ? 420f : 170f, dist > 30f ? dist / 343f : 0f);
        }

        /// <summary>The flash at the muzzle and the streaks of the bullets, so that a shot shows where it came from.</summary>
        private void ShotEffects(string weaponId, Vector3 muzzle, List<Vector3> ends, bool longRifle)
        {
            var def = GunDef(weaponId);
            if (def == null || !IsInsideTree()) return;
            if (_fx == null)
            {
                _fx = new HitscanShooter { Name = "GunmenFx", ExternalControlled = true, ProcessMode = ProcessModeEnum.Disabled };
                AddChild(_fx);
            }
            var streak = new Color(def.tracerColor.r, def.tracerColor.g, def.tracerColor.b, def.tracerColor.a);
            foreach (Vector3 end in ends) _fx.SpawnTracer(muzzle, end, streak, MathF.Max(0.014f, def.tracerWidth * 1.6f), 0.07f);
            if (def.suppressed) return;
            // Unity's gunman flash: the two crossed stars along the shot (17 cm times the weapon's flash, 0.85-1.15 of it)
            // and a light 40 cm ahead for 0.06 s; eight flashes made once and passed round
            MuzzleFlash flash = _gunFlashes[_gunFlashNext];
            if (flash == null || !IsInstanceValid(flash))
            {
                flash = _gunFlashes[_gunFlashNext] = MuzzleFlash.Create(lightRange: 7f);
                flash.TopLevel = true;
                AddChild(flash);
            }
            _gunFlashNext = (_gunFlashNext + 1) % _gunFlashes.Length;
            Vector3 ahead = ends.Count > 0 && ends[0].DistanceSquaredTo(muzzle) > 0.01f ? (ends[0] - muzzle).Normalized() : Vector3.Forward;
            flash.GlobalTransform = new Transform3D(Basis.LookingAt(ahead, MathF.Abs(ahead.Y) > 0.98f ? Vector3.Right : Vector3.Up), muzzle);
            var tint = new Color(def.flashColor.r, def.flashColor.g, def.flashColor.b);
            flash.Fire(0.17f * def.flash * (float)GD.RandRange(0.85, 1.15), Colors.White.Lerp(tint, 0.7f),
                       lightEnergy: (longRifle ? 3f : 1.6f) * def.flash, lightSeconds: 0.06f, lightColor: tint, lightRange: longRifle ? 7f : 4.5f);
            ImpactFx.Of(this)?.MuzzleSmoke(muzzle, ahead);
        }

        private readonly MuzzleFlash[] _gunFlashes = new MuzzleFlash[8];
        private int _gunFlashNext;

        // ------------------------------------------------------------------ Tower Snipers (DesertSnipers + TowerSnipers)
        private void UpdateTowerSnipers()
        {
            foreach (DesertTarget player in Party)
                PopulateTowers(player.Position());

            // Despawn snipers whose tower is beyond Vanish from everybody
            float vanish2 = TowerSnipers.Vanish * TowerSnipers.Vanish;
            for (int i = _snipers.Count - 1; i >= 0; i--)
            {
                TrackedSniper ts = _snipers[i];
                if (!GodotObject.IsInstanceValid(ts.Rig))
                {
                    _snipers.RemoveAt(i);
                    _sniperRigs.Remove(ts.Rig);
                    continue;
                }
                Vector3 near = NearestPosition(ts.Rig.GlobalPosition);
                float dx = ts.Rig.GlobalPosition.X - near.X;
                float dz = ts.Rig.GlobalPosition.Z - near.Z;
                if (dx * dx + dz * dz > vanish2)
                {
                    _populatedTowerKeys.Remove(ts.SiteKey);
                    _fireTurns.Release(ts.Id);
                    ts.Rig.QueueFree();
                    _snipers.RemoveAt(i);
                    _sniperRigs.Remove(ts.Rig);
                }
            }

            // the stone steps of the towers left behind go too (their snipers may be long dead)
            foreach (long key in _towerSteps.Keys.ToList())
            {
                (Node3D node, Vector3 centre) = _towerSteps[key];
                Vector3 near = NearestPosition(centre);
                if (new Vector2(near.X - centre.X, near.Z - centre.Z).LengthSquared() <= vanish2) continue;
                node.QueueFree();
                _towerSteps.Remove(key);
                _populatedTowerKeys.Remove(key);
            }
        }

        private void PopulateTowers(Vector3 playerPos)
        {
            DesertWorld.SitesNearKnown(playerPos.X, playerPos.Z, TowerSnipers.Appear + 35f, _siteScratch);
            for (int i = 0; i < _siteScratch.Count; i++)
            {
                Site s = _siteScratch[i];
                if (!s.IsTower || s.levels == null || s.levels.Length == 0) continue;

                float flatDist = new Vector2(s.x - playerPos.X, s.z - playerPos.Z).Length();
                if (flatDist > TowerSnipers.Appear) continue;

                long siteKey = Key(s.cx, s.cz);
                if (_populatedTowerKeys.Contains(siteKey)) continue;

                float danger = Danger(s.x, s.z);
                int count = TowerSnipers.Count(s.seed, s.forced, danger);
                if (count > 0 && !TowerStands(s)) continue;     // its walls are not there yet: another time
                _populatedTowerKeys.Add(siteKey);
                if (count <= 0) continue;

                var roofPosts = FindRoofPosts(s, siteKey);
                var occupied = new List<Vector3>();
                for (int n = 0; n < count; n++)
                {
                    long memory = DesertMode.Pack(s, TowerMemoryLevel, n);
                    if (DesertMode.Taken.Contains(memory)) continue;
                    TowerSnipers.Post post = TowerSnipers.PostOf(s.seed, n, s.LevelCount);
                    var altPosts = new List<Vector3>();
                    Vector3 spawnPos = PostFor(s, post, roofPosts, occupied, altPosts, out Vector3 outward);
                    occupied.Add(spawnPos);

                    GunmanKind gk = (uint)DesertNoise.Hash(s.cx, s.cz, n + 7) % 100u < 45u ? GunmanKind.Soldato : GunmanKind.Predone;
                    string weapId = Gunmen.Weapon(gk, sniper: true, s.seed + n);
                    string modelPath = gk == GunmanKind.Soldato
                        ? "res://assets/Models/Gunmen/soldato.fbx"
                        : "res://assets/Models/Gunmen/predone.fbx";

                    int sniperId = _nextEntityId++;
                    var ts = new TrackedSniper
                    {
                        SiteKey = siteKey,
                        Kind = gk,
                        WeaponId = weapId,
                        Id = sniperId,
                        Memory = memory
                    };
                    var rig = new SniperRig
                    {
                        Name = $"TowerSniper_{s.cx}_{s.cz}_{n}",
                        ModelPath = modelPath,
                        WeaponId = weapId,
                        MaxHealth = Gunmen.Health(gk, sniper: true) * (0.85f + 0.30f * danger),
                        Range = TowerSnipers.Furthest,
                        NightRange = TowerSnipers.FurthestAtNight,
                        MinRange = TowerSnipers.Closest,
                        Damage = Gunmen.SniperDamage,
                        OtherPosts = altPosts,
                        GetTargetPos = () => Quarry(ref ts.Quarry, spawnPos)?.Position() ?? _lastPlayerPos,   // the feet
                        // the chest, wherever a lean puts it
                        GetAimPoint = () => Quarry(ref ts.Quarry, spawnPos)?.At(1.15f) ?? _lastPlayerPos + Vector3.Up * 1.15f,
                        CanSee = () => ts.Rig != null && Sights(ts.Quarry, ts.Rig.GlobalPosition + Vector3.Up * 1.46f, out _),
                        NightExtra = SniperAim.NightExtra,
                        LockFreezeWindow = SniperAim.LockTime,
                        IsNight = () => IsNight,
                        CanTakeFireTurn = () => _fireTurns.Take(sniperId, ts.Quarry?.Seat ?? 0, sniper: true, _timeSec, SniperAim.FirstAim + 0.5f),
                        ReleaseFireTurn = () => _fireTurns.Release(sniperId),
                        OnAimStarted = pos =>
                        {
                            OnPlaySound?.Invoke("scope_glint", pos, 0.35f, 1.0f);
                            if (!_sniperWarned)
                            {
                                _sniperWarned = true;
                                OnToast?.Invoke(-1, "Un cecchino ti ha preso di mira: guarda il raggio rosso e trova riparo!");
                            }
                        },
                        OnAimLocked = pos => OnPlaySound?.Invoke("sniper_lock", pos, 0.85f, 1.0f),
                        OnShotFired = (origin, aimedAt, hitPlayer) =>
                        {
                            HearShot(weapId, origin, 0.95f, 0.94f, longRifle: true);
                            ShotEffects(weapId, origin, new List<Vector3> { aimedAt }, longRifle: true);
                            if (!hitPlayer)
                            {
                                Vector3 dir = (aimedAt - origin).Normalized();
                                Vector3 eye = (ts.Quarry ?? Nearest(origin))?.At(1.5f) ?? _lastPlayerPos;
                                if (Marksmanship.PassingDistance(origin.X, origin.Y, origin.Z, dir.X, dir.Y, dir.Z, TowerSnipers.Furthest, eye.X, eye.Y, eye.Z) <= Marksmanship.WhizzRadius)
                                    OnPlaySound?.Invoke("whizz", eye, 0.88f, 0.92f);
                            }
                        },
                        OnShotHit = dmg =>
                        {
                            DesertTarget t = ts.Quarry ?? Nearest(spawnPos);
                            if (t == null || !t.IsStanding || Sheltered(t)) return;
                            t.Hurt?.Invoke(dmg, spawnPos, "Cecchino");
                            _gunHitAt[t.Seat] = _timeSec;
                        }
                    };

                    ts.Rig = rig;
                    rig.OneShot = () => InstaKillActive;
                    rig.OnKilled = r => HandleSniperKilled(ts);
                    rig.OnDamaged = (r, dmg, head) =>
                    {
                        if (r.Health > 0f) PayHit(ref ts.PaidFrame, ref ts.PaidSeat, r.LastHitBy, r.GlobalPosition);
                    };
                    rig.Position = spawnPos;    // before _Ready, which remembers it as the post
                    rig.Basis = Basis.LookingAt(outward, Vector3.Up);
                    AddChild(rig);
                    _snipers.Add(ts);
                    _sniperRigs.Add(rig);
                }
            }

        }

        private bool RayDown(Vector3 from, float length, out Vector3 hit)
        {
            using var query = PhysicsRayQueryParameters3D.Create(from, from + Vector3.Down * length);
            var found = GetWorld3D().DirectSpaceState.IntersectRay(query);
            hit = found.Count > 0 ? found["position"].AsVector3() : Vector3.Zero;
            return found.Count > 0;
        }

        private bool TowerStands(Site s)
        {
            int top = s.LevelCount - 1;
            foreach (var room in s.levels[top].rooms)
                if (RayDown(new Vector3(room.CenterX, s.LevelY(top) + 12f, room.CenterZ), 11.9f, out _)) return true;
            return false;
        }

        private bool RoomToStand(Vector3 feet, float height)
        {
            using var capsule = new CapsuleShape3D { Radius = 0.2f, Height = height };
            using var query = new PhysicsShapeQueryParameters3D { Shape = capsule };
            query.Transform = new Transform3D(Basis.Identity, feet + Vector3.Up * (0.08f + height * 0.5f));
            return GetWorld3D().DirectSpaceState.IntersectShape(query, 1).Count == 0;
        }

        /// <summary>Unity's DesertSnipers roof: behind each face of the parapet, a spot with roof under it, room to stand and
        /// a look down at the sand, with a stone step to stand on.</summary>
        private List<(Vector3 Feet, Vector3 Outward)> FindRoofPosts(Site s, long siteKey)
        {
            var posts = new List<(Vector3, Vector3)>();
            int top = s.LevelCount - 1;
            var rooms = s.levels[top].rooms;
            if (rooms.Count < PryingEyes.Proc.PlanGen.StackRooms) return posts;
            float roofY = s.LevelY(top) + rooms[2].wallH + 0.14f;
            int[] Rect(PryingEyes.Proc.Room r) => new[] { r.x0, r.z0, r.x1, r.z1 };
            var spots = TowerSnipers.RoofSpots(Rect(rooms[2]), Rect(rooms[4]), Rect(rooms[6]));
            var steps = new Node3D { Name = $"SniperSteps_{s.cx}_{s.cz}" };
            var space = GetWorld3D().DirectSpaceState;
            var found = new List<Vector3>();
            for (int i = 0; i < spots.Length && i < RoofOutward.Length; i++)
            {
                Vector3 outward = RoofOutward[i], along = Vector3.Up.Cross(outward);
                Vector3 at = new Vector3(spots[i].x * 0.1f, roofY, spots[i].z * 0.1f) + outward * 0.28f;
                foreach (float t in AlongParapet)
                {
                    Vector3 feet = at + along * t + Vector3.Up * RoofStep;
                    if (!RayDown(feet + Vector3.Up * 0.1f, RoofStep + 0.3f, out Vector3 under) || Mathf.Abs(under.Y - roofY) > 0.06f || !RoomToStand(feet, 1.47f)) continue;
                    Vector3 eye = feet + Vector3.Up * 1.52f, ground = feet + outward * 65f;
                    ground.Y = DesertWorld.Height(ground.X, ground.Z) + 1.2f;
                    using var look = PhysicsRayQueryParameters3D.Create(eye, eye + (ground - eye).Normalized() * 3.5f);
                    if (space.IntersectRay(look).Count > 0) continue;
                    posts.Add((feet, outward));
                    found.Add(feet);
                    break;
                }
            }
            _stepStone ??= new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.29f, 0.23f), Roughness = 0.95f };
            foreach (var (feet, outward) in posts)
            {
                var size = new Vector3(0.95f, RoofStep, 0.5f);
                var block = new StaticBody3D { Position = feet - Vector3.Up * (RoofStep * 0.5f), Rotation = new Vector3(0f, Mathf.Abs(outward.X) > 0.5f ? Mathf.Pi * 0.5f : 0f, 0f) };
                block.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = _stepStone });
                block.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
                steps.AddChild(block);
            }
            if (_towerSteps.Remove(siteKey, out var old) && GodotObject.IsInstanceValid(old.Node)) old.Node.QueueFree();
            AddChild(steps);
            _towerSteps[siteKey] = (steps, new Vector3(s.x, 0f, s.z));
            return posts;
        }

        /// <summary>Where the sniper of a post stands and the other places it may step to: a roof step, or a balcony.</summary>
        private static Vector3 PostFor(Site s, TowerSnipers.Post post, List<(Vector3 Feet, Vector3 Outward)> roof,
            List<Vector3> occupied, List<Vector3> others, out Vector3 outward)
        {
            bool Occupied(Vector3 at) => occupied.Any(o => o.DistanceSquaredTo(at) < 1f);
            if (post.Roof && roof.Count > 0)
            {
                int i = Math.Abs(post.Corner) % roof.Count;
                for (int tries = 1; tries < roof.Count && Occupied(roof[i].Feet); tries++) i = (i + 1) % roof.Count;
                outward = roof[i].Outward;
                // only along the same face: a straight walk to another side would cross turrets and the stairwell
                for (int j = 0; j < roof.Count; j++)
                    if (j != i && roof[j].Outward == outward) others.Add(roof[j].Feet);
                return roof[i].Feet;
            }
            int level = Math.Clamp(post.Roof ? 1 + (s.seed & 3) : post.Level, 1, Math.Max(1, s.LevelCount - 1));
            var rooms = s.levels[level].rooms;
            var room = rooms[Math.Min(rooms.Count, PryingEyes.Proc.PlanGen.StackRooms) - 1];
            // the tower's balcony (BuildTowerBalcony): its landing starts at the wall, the parapet stands 1.65 m out
            float x = room.x1 * 0.1f + Facades.FloorBuilder.TH - 0.04f + 1.2f, z = PryingEyes.Proc.PlanGen.TowerBalconyCenter(room) * 0.1f;
            float y = s.LevelY(level) + 0.01f;
            float side = post.Side;
            if (Occupied(new Vector3(x, y, z + side * 0.62f))) side = -side;
            others.Add(new Vector3(x, y, z - side * 0.62f));
            others.Add(new Vector3(x, y, z));
            outward = Vector3.Right;
            return new Vector3(x, y, z + side * 0.62f);
        }

        // ------------------------------------------------------------------ Wake / Leash / Ticks
        private float HuntDistance(EnemyRig r, Vector3 p)
        {
            float dx = r.GlobalPosition.X - p.X;
            float dy = (r.GlobalPosition.Y - p.Y) * VerticalWeight;
            float dz = r.GlobalPosition.Z - p.Z;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private void WakeAndLeashTick(float dt)
        {
            bool night = Atmosphere != null && Atmosphere.Night > 0.35f;
            float wakeCreature = night ? WakeNight : WakeDay;
            float wakePatrol = night ? WakePatrolNight : WakePatrolDay;

            int awakeCount = 0;
            EnemyRig activeBoss = null;

            for (int i = _enemies.Count - 1; i >= 0; i--)
            {
                TrackedEnemy te = _enemies[i];
                EnemyRig r = te.Rig;
                if (!GodotObject.IsInstanceValid(r))
                {
                    _enemies.RemoveAt(i);
                    _enemyRigs.Remove(r);
                    continue;
                }
                if (r.IsDead) continue;

                // Sanctuary protection for flying & ground enemies
                if (!DesertMode.Suspended && r.IsFlying && ((World != null && World.IsInSanctuary(r.GlobalPosition)) || DesertWorld.DistToCathedral(r.GlobalPosition.X, r.GlobalPosition.Z) < SafeRadius))
                {
                    Despawn(r);     // the holy ground sends them away: nobody's kill, no points, no loot
                    continue;
                }

                // those about on the sand are gone once far from everybody, and never stay on holy ground
                if (te.Roaming && !DesertMode.Suspended)
                {
                    Vector3 near = NearestPosition(r.GlobalPosition);
                    float flat = new Vector2(near.X - r.GlobalPosition.X, near.Z - r.GlobalPosition.Z).Length();
                    if (flat > (r.IsDormant ? 150f : 115f) || (World != null && World.IsInSanctuary(r.GlobalPosition)))
                    {
                        Despawn(r);
                        continue;
                    }
                }

                DesertTarget up = Nearest(r.GlobalPosition);
                float dist = HuntDistance(r, NearestPosition(r.GlobalPosition));

                // a patrol sees far; the others by their kind (Unity's WakeTick)
                float wakeDist = te.IsGunman && !te.Guard ? wakePatrol
                    : wakeCreature * (r.IsFlying ? 1.25f : 1f) * (r.IsBoss ? 0.85f : 1f);
                if (te.Guard)
                {
                    // through the doors while the quarry is in the house, straight across the sand once it is out
                    Vector3 quarry = NearestPosition(r.GlobalPosition);
                    r.NavigationLayers = te.House.HasPoint(new Vector2(quarry.X, quarry.Z)) ? IndoorNavLayer : 1u;
                }
                // a music box playing nearby wakes them too
                if (r.IsDormant && (te.Lured || (up != null && HuntDistance(r, up.Position()) <= wakeDist)))
                {
                    r.WakeUp();
                    WakeNearbyPack(r.GlobalPosition, PackWakeRadius);
                }

                // lost for a while: they go back to rest where they are (Unity's WakeTick)
                float leash = r.IsBoss ? LeashBoss : LeashDist;
                if (r.Behavior == EnemyBehaviorKind.Hauler)
                    r.FarTime = 0f;     // a hauler goes where its ship goes: the ship sends it away
                else if (r.IsAwake && dist > leash && !DesertMode.Suspended)
                {
                    r.FarTime += 0.25f;
                    if (r.FarTime >= LeashSeconds) r.Doze();
                }
                else
                {
                    r.FarTime = 0f;
                }

                if (r.IsAwake) awakeCount++;
                if (r.IsBoss && r.IsAwake && dist < 60f) activeBoss = r;   // a boss left behind takes its bar with it
            }

            AwakeEnemyCount = awakeCount;
            CurrentHudBoss = activeBoss != null
                ? new DesertHudBoss(true, string.IsNullOrEmpty(activeBoss.BossTitle) ? Edition.T(activeBoss.ArchetypeName) : activeBoss.BossTitle, activeBoss.Health, activeBoss.MaxHealth)
                : new DesertHudBoss(false, "", 0f, 1f);
        }

        private void WakeNearbyPack(Vector3 center, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < _enemies.Count; i++)
            {
                EnemyRig rig = _enemies[i].Rig;
                if (!GodotObject.IsInstanceValid(rig) || rig.IsDead || !rig.IsDormant) continue;
                if (rig.GlobalPosition.DistanceSquaredTo(center) <= r2)
                    rig.WakeUp();
            }
        }

        /// <summary>Nothing shoots into holy ground, bullets included (Unity).</summary>
        private bool Sheltered(DesertTarget t) => t != null && !DesertMode.Suspended && World != null && World.IsInSanctuary(t.Position());

        /// <summary>Unity's SeeTarget: a clear line from the shooter's eyes to the chest or the head; by night someone who
        /// shows no light must be close (NightSight).</summary>
        private bool Sights(DesertTarget t, Vector3 eye, out float height)
        {
            height = 1.25f;
            if (t == null || !t.IsStanding || Sheltered(t)) return false;
            Vector3 feet = t.Position();
            if (feet.DistanceSquaredTo(eye) > 185f * 185f) return false;
            float h = MathF.Max(0.3f, t.Height());
            if (IsNight && !DesertMode.Suspended
                && !NightSight.Sees(new Vector2(feet.X - eye.X, feet.Z - eye.Z).Length(), t.ShowsLight(), h < 1.4f)) return false;
            height = h * 0.72f;
            if (HasLineOfSight(eye, t.At(height))) return true;
            height = h * 0.92f;
            return HasLineOfSight(eye, t.At(height));
        }

        private void TickEnemies(float dt)
        {
            for (int i = 0; i < _enemies.Count; i++)
            {
                TrackedEnemy te = _enemies[i];
                if (!GodotObject.IsInstanceValid(te.Rig) || te.Rig.IsDead) continue;

                if (te.ShakenTimer > 0f)
                {
                    te.ShakenTimer -= dt;
                    if (te.ShakenTimer <= 0f) te.WasShaken = false;
                }

                if (!te.IsGunman) continue;
                DesertTarget t = te.Quarry;
                te.LookIn -= dt;
                if (te.LookIn <= 0f)
                {
                    te.LookIn = 0.1f + (float)_rng.NextDouble() * 0.05f;
                    te.Sees = te.Rig.IsAwake && !te.Lured && Sights(t, te.Rig.GlobalPosition + Vector3.Up * GunEye, out te.SeenHeight);
                }
                if (te.Sees && t != null)
                {
                    te.AimedTime = Math.Min(10f, te.AimedTime + dt);
                    te.Blind = 0f;
                    Vector3 seen = t.At(te.SeenHeight);
                    te.Aim.Follow(seen.X, seen.Y, seen.Z, dt);   // the aim runs late behind what the eyes see
                    continue;
                }
                te.Blind += dt;
                if (te.Blind > 0.35f) te.AimedTime = 0f;
                if (te.Blind > 1.5f) te.Aim.Reset();
            }
        }

        private void TickSnipers(float dt)
        {
            for (int i = 0; i < _snipers.Count; i++)
            {
                TrackedSniper ts = _snipers[i];
                if (!GodotObject.IsInstanceValid(ts.Rig) || ts.Rig.IsDead) continue;

                if (ts.SidearmCooldown > 0f) ts.SidearmCooldown -= dt;

                DesertTarget t = Nearest(ts.Rig.GlobalPosition);
                if (t == null) continue;
                Vector3 playerPos = t.Position();

                // Sidearm fallback when player climbs under tower (< 18m flat): real cone spread + fire turn instead of coin flip
                float flat = new Vector2(playerPos.X - ts.Rig.GlobalPosition.X, playerPos.Z - ts.Rig.GlobalPosition.Z).Length();
                if (flat < Gunmen.SidearmUnder && flat > 1.5f && ts.SidearmCooldown <= 0f)
                {
                    Arm sidearm = Gunmen.ArmOf(Gunmen.Sidearm);
                    Vector3 eye = ts.Rig.GlobalPosition + Vector3.Up * 1.4f;
                    if (Sights(t, eye, out float seen) && _fireTurns.Take(ts.Id, t.Seat, sniper: false, _timeSec, 0.55f))
                    {
                        ts.SidearmCooldown = sidearm.Rest + (float)_rng.NextDouble() * sidearm.RestSpread;
                        Vector3 aimTarget = t.At(seen);
                        Vector3 to = aimTarget - eye;
                        float dist = MathF.Max(0.5f, to.Length());
                        Vector3 dir = to / dist;
                        float pSpeed = t.Velocity().Length();
                        float coneDeg = Marksmanship.Cone(sidearm.Spread, 0.4f, 0f, dist, false, IsNight, false, pSpeed, 10f);
                        float spread = Mathf.DegToRad(coneDeg);
                        float yawOff = ((float)_rng.NextDouble() * 2f - 1f) * spread;
                        float pitchOff = ((float)_rng.NextDouble() * 2f - 1f) * spread;
                        Vector3 right = dir.Cross(Vector3.Up);
                        if (right.LengthSquared() < 1e-4f) right = Vector3.Right;
                        else right = right.Normalized();
                        Vector3 up = right.Cross(dir).Normalized();
                        Vector3 shotDir = (dir + right * yawOff + up * pitchOff).Normalized();
                        Vector3 end = eye + shotDir * (dist + 6f);
                        HearShot(Gunmen.Sidearm, eye, 0.85f, 1f, longRifle: false);
                        ShotEffects(Gunmen.Sidearm, eye, new List<Vector3> { end }, longRifle: false);
                        // hit check: closest approach of the spread ray to target chest within player radius
                        Vector3 rel = aimTarget - eye;
                        float along = Math.Clamp(rel.Dot(shotDir), 0f, dist + 2f);
                        if ((eye + shotDir * along).DistanceTo(aimTarget) <= 0.48f)
                            t.Hurt?.Invoke(sidearm.Damage, eye, "Cecchino");
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Kills, Loot & Powerups
        private void HandleEnemyKilled(TrackedEnemy te)
        {
            TotalKills++;
            Species kind = DesertBestiary.Of(te.KindName);
            if (kind.Cry != null) OnPlaySound?.Invoke(kind.Cry, te.Rig.AimPoint, 1f, 0.78f + (float)_rng.NextDouble() * 0.1f);
            if (kind.Breaks != null) OnPlaySound?.Invoke(kind.Breaks, te.Rig.AimPoint, 1f, 0.62f + (float)_rng.NextDouble() * 0.12f);
            _fireTurns.Release(te.Id);
            CombatBridge?.ReportEnemyState(te.Rig.EnemyId, te.Rig.GlobalPosition, true);
            int who = CreditedSeat(te.Rig.LastHitBy, te.Rig.GlobalPosition);
            var source = te.Belled ? PryingEyes.DamageSource.Nuke
                : te.Rig.BurstOnItsOwn ? PryingEyes.DamageSource.Scoppio
                : te.KilledByKnife ? PryingEyes.DamageSource.Knife
                : te.RunOver ? PryingEyes.DamageSource.Moto
                : te.Rig.KilledByMagic ? PryingEyes.DamageSource.Magia
                : te.Rig.KilledByBlast ? PryingEyes.DamageSource.Esplosione
                : PryingEyes.DamageSource.Gun;
            OnKillCredited?.Invoke(who, source, te.Rig.KilledByHeadshot, te.Rig.IsBoss);
            OnEnemyArchetypeKilled?.Invoke(te.KindName, te.Rig.KilledByBlast);

            // Unity's table (Punti); the Cardinal carries a prize on top
            int pts = PryingEyes.Punti.PerUccisione(source, te.Rig.KilledByHeadshot);
            pts = KillPoints(pts);
            if (te.KindName == "Cardinale") pts += 1000;
            if (pts > 0) OnAwardPoints?.Invoke(who, DoublePointsActive ? pts * 2 : pts);

            Vector3 dropPos = te.Rig.GlobalPosition;
            SpawnLoot(te.KindName, te.Branch, source, dropPos);
            if (te.IsGunman) DropAmmoBox(dropPos, always: false);
            if (te.KindName == "Cardinale") SpawnAmmoGift(dropPos);

            if (te.Rig.IsBoss)
            {
                string bossId = string.IsNullOrEmpty(te.Rig.BossTitle) ? te.KindName : te.Rig.BossTitle;
                if (te.LordMemory != 0) DesertMode.BossesDown.Add(te.LordMemory);   // the place does not bring it back
                World?.RecordBossDown(bossId);
                OnToast?.Invoke(-1, $"{Edition.T(bossId)} abbattuto!");
            }
            else if (te.LordMemory != 0) DesertMode.Taken.Add(te.LordMemory);   // a remembered hand stays fallen too
        }

        private int KillPoints(int points) => (int)MathF.Round(points * (KillPointsMul?.Invoke() ?? 1f));

        /// <summary>Ten points for a hit that does not kill, once per target and shot (a shotgun's pellets share a frame).</summary>
        private void PayHit(ref ulong frame, ref int seat, int attacker, Vector3 at)
        {
            ulong now = Engine.GetProcessFrames();
            if (frame == now && seat == attacker) return;
            frame = now;
            seat = attacker;
            OnAwardPoints?.Invoke(CreditedSeat(attacker, at), DoublePointsActive ? PryingEyes.Punti.Colpo * 2 : PryingEyes.Punti.Colpo);
        }

        private void HandleSniperKilled(TrackedSniper ts)
        {
            TotalKills++;
            _fireTurns.Release(ts.Id);
            DesertMode.Taken.Add(ts.Memory);     // a fallen sniper does not come back to its tower
            int who = CreditedSeat(ts.Rig.LastHitBy, ts.Rig.GlobalPosition);
            var source = ts.Belled ? PryingEyes.DamageSource.Nuke
                : ts.Rig.MeleeBlow ? PryingEyes.DamageSource.Knife
                : ts.Rig.KilledByMagic ? PryingEyes.DamageSource.Magia
                : PryingEyes.DamageSource.Gun;
            OnKillCredited?.Invoke(who, source, ts.Rig.KilledByHeadshot, false);
            OnEnemyArchetypeKilled?.Invoke("Cecchino", false);
            int pts = KillPoints(PryingEyes.Punti.PerUccisione(source, ts.Rig.KilledByHeadshot));
            OnAwardPoints?.Invoke(who, DoublePointsActive ? pts * 2 : pts);

            string tipo = ts.Kind == GunmanKind.Soldato ? "SoldatoCecchino" : "PredoneCecchino";
            SpawnLoot(tipo, DropBranch(ts.Rig.GlobalPosition), source, ts.Rig.GlobalPosition);
            DropAmmoBox(ts.Rig.GlobalPosition, always: true);     // up where they stood
        }

        private void SpawnLoot(string tipo, int branch, PryingEyes.DamageSource source, Vector3 pos)
        {
            // on whatever floor they fell (a gallery, a roof), not through it onto the sand
            Vector3 groundPos = RayDown(pos + Vector3.Up * 0.15f, 20f, out Vector3 floor)
                ? floor + Vector3.Up * 0.1f
                : new Vector3(pos.X, SampleGround(pos.X, pos.Z) + 0.1f, pos.Z);
            bool knife = source == PryingEyes.DamageSource.Knife;

            // resources (Cattedrale/Catacombe in Unity): one that bursts by itself leaves none
            double mul = Math.Max(0.5, LootMul?.Invoke() ?? 1f);
            Bundle bundle = source == PryingEyes.DamageSource.Scoppio ? null : Bottino.Uccisione(tipo, branch, knife, mul, () => _rng.NextDouble());
            if (bundle != null && !bundle.IsEmpty)
            {
                int slot = 0;
                foreach (var kv in bundle)
                {
                    string resId = kv.Key;
                    int qty = kv.Value;
                    if (qty <= 0) continue;

                    RisorsaDef def = Risorse.Of(resId);
                    Color glow = def != null ? new Color(def.r, def.g, def.b) : new Color(0.95f, 0.80f, 0.32f);
                    float a = slot * 1.4f;
                    Vector3 offset = new Vector3(MathF.Cos(a) * 0.7f, 0f, MathF.Sin(a) * 0.7f);
                    SpawnPickup(groundPos + offset, def != null ? $"{qty} {def.nome}" : resId, PickupVisualKind.Relic, glow, lifeSec: 45f,
                        who =>
                        {
                            World?.DepositResource(resId, qty);   // in the desert the loot is safe at once
                            OnToast?.Invoke(who, $"+{qty} {(def != null ? def.nome : resId)}");
                            OnPlaySound?.Invoke("pickup_relic", groundPos, 0.8f, 1.0f);
                        });
                    slot++;
                }
            }

            if (source == PryingEyes.DamageSource.Nuke || _powerUpsToday >= PowerUpsPerDay) return;
            if (_rng.NextDouble() >= PowerUpChance * (knife ? 2f : 1f) * (DropChanceMul?.Invoke() ?? 1f)) return;
            _powerUpsToday++;
            SpawnPowerUp(NextPowerUp(), groundPos);
        }

        /// <summary>The four in a shuffled order, then shuffled again: nobody waits an hour for one of them.</summary>
        private int NextPowerUp()
        {
            if (_powerUpBag.Count == 0)
            {
                for (int i = 0; i < 4; i++) _powerUpBag.Add(i);
                for (int i = 3; i > 0; i--)
                {
                    int j = _rng.Next(0, i + 1);
                    (_powerUpBag[i], _powerUpBag[j]) = (_powerUpBag[j], _powerUpBag[i]);
                }
            }
            int kind = _powerUpBag[^1];
            _powerUpBag.RemoveAt(_powerUpBag.Count - 1);
            return kind;
        }

        /// <summary>Unity's four: Reliquiario, Sguardo, Offerta, Campana.</summary>
        internal void SpawnPowerUp(int kind, Vector3 pos)
        {
            switch (kind)
            {
                case 0:
                    SpawnPickup(pos, Edition.T("Reliquiario"), PickupVisualKind.PowerupAmmo, new Color(0.98f, 0.82f, 0.25f), PowerUpSeconds, _ =>
                    {
                        OnMaxAmmoGranted?.Invoke();     // announced by whoever fills the magazines
                        OnPlaySound?.Invoke("powerup", pos, 0.9f, 1.0f);
                    });
                    break;
                case 1:
                    SpawnPickup(pos, Edition.T("Sguardo"), PickupVisualKind.PowerupInsta, new Color(0.95f, 0.25f, 0.25f), PowerUpSeconds, _ =>
                    {
                        _instaKillTimer = PowerUpSeconds;
                        OnToast?.Invoke(-1, Edition.T("Sguardo: ogni colpo uccide."));
                        OnPlaySound?.Invoke("powerup", pos, 0.9f, 0.9f);
                    });
                    break;
                case 2:
                    SpawnPickup(pos, Edition.T("Offerta"), PickupVisualKind.PowerupDouble, new Color(0.35f, 0.75f, 1f), PowerUpSeconds, _ =>
                    {
                        _doublePointsTimer = PowerUpSeconds;
                        OnToast?.Invoke(-1, Edition.T("Offerta: i punti valgono il doppio."));
                        OnPlaySound?.Invoke("powerup", pos, 0.9f, 1.1f);
                    });
                    break;
                default:
                    SpawnPickup(pos, "Campana", PickupVisualKind.PowerupNuke, new Color(1f, 0.56f, 0.16f), PowerUpSeconds, who =>
                    {
                        TriggerNuke(Party.Find(t => t.Seat == who)?.Position() ?? pos, who);
                        OnToast?.Invoke(-1, Edition.T("Campana: le presenze vicine cadono."));
                        OnPlaySound?.Invoke("bell", pos + Vector3.Up * 2f, 1.0f, 0.55f);
                    });
                    break;
            }
        }

        /// <summary>The bell: whoever is within 22 m of the one who rang it falls, for 400 points in all; the sound carries further.</summary>
        private void TriggerNuke(Vector3 center, int who)
        {
            float reach = BellRadius * BellRadius;
            for (int i = 0; i < _enemies.Count; i++)
            {
                EnemyRig r = _enemies[i].Rig;
                if (!GodotObject.IsInstanceValid(r) || r.IsDead || r.GlobalPosition.DistanceSquaredTo(center) > reach) continue;
                r.LastHitBy = who;
                _enemies[i].Belled = true;      // the bell pays its own prize, not the kills
                r.TakeDamage(r.Health + 9999f, false, r.GlobalPosition, Vector3.Down, true);
                _enemies[i].Belled = r.IsDead;
            }
            foreach (TrackedSniper ts in _snipers.ToArray())
            {
                if (!GodotObject.IsInstanceValid(ts.Rig) || ts.Rig.IsDead || ts.Rig.GlobalPosition.DistanceSquaredTo(center) > reach) continue;
                ts.Rig.LastHitBy = who;
                ts.Belled = true;
                ts.Rig.TakeDamage(ts.Rig.Health + 9999f);
                ts.Belled = ts.Rig.IsDead;
            }
            WakeNearbyPack(center, BellHeard);
            OnAwardPoints?.Invoke(who, DoublePointsActive ? 800 : 400);
        }

        /// <summary>A gunman may leave a box of ammunition (a sniper always does).</summary>
        private void DropAmmoBox(Vector3 at, bool always)
        {
            if (!always && _rng.NextDouble() > 0.35) return;
            Vector3 pos = at + new Vector3((float)_rng.NextDouble() - 0.5f, 0.05f, (float)_rng.NextDouble() - 0.5f);
            SpawnPickup(pos, "Munizioni", PickupVisualKind.Ammo, new Color(1f, 0.55f, 0.18f), 150f, who =>
            {
                Party.Find(t => t.Seat == who)?.Combat()?.AddAmmoFraction(0.5f);
                OnToast?.Invoke(who, "Munizioni");
                OnPlaySound?.Invoke("pickup_relic", pos, 0.6f, 0.9f);
            });
        }

        /// <summary>What is left of the timed power-ups, for the screen.</summary>
        public string PowerUpText()
        {
            string insta = _instaKillTimer > 0f ? Edition.F($"SGUARDO {MathF.Ceiling(_instaKillTimer):F0} s") : "";
            string twice = _doublePointsTimer > 0f ? Edition.F($"OFFERTA {MathF.Ceiling(_doublePointsTimer):F0} s") : "";
            return insta.Length > 0 && twice.Length > 0 ? insta + "  ·  " + twice : insta + twice;
        }

        /// <summary>The candle procession's present: full ammunition where its last moth fell.</summary>
        public void SpawnAmmoGift(Vector3 pos) => SpawnPowerUp(0, pos);

        public PickupRig SpawnPickup(Vector3 pos, string label, PickupVisualKind kind, Color glow, float lifeSec, Action<int> onCollect)
        {
            var rig = new PickupRig
            {
                Name = $"Pickup_{kind}_{_nextEntityId++}",
                Label = label,
                VisualKind = kind,
                GlowColor = glow,
                LifeSeconds = lifeSec,
                CollectorNear = CollectorNear,
                OnCollected = onCollect
            };
            AddChild(rig);
            rig.GlobalPosition = pos;
            _pickups.Add(rig);
            return rig;
        }

        private void CleanupPickups()
        {
            for (int i = _pickups.Count - 1; i >= 0; i--)
            {
                if (!GodotObject.IsInstanceValid(_pickups[i]))
                    _pickups.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------ Helpers & Spatial queries
        private GunmanMix.Land DetermineLand(Vector3 pos)
        {
            Region reg = DesertWorld.RegionAt(pos.X, pos.Z);
            if (reg == Region.DeadTown) return GunmanMix.Land.Town;
            if (reg == Region.Hamlets || reg == Region.Holy) return GunmanMix.Land.Village;
            return GunmanMix.Land.Wild;
        }

        private bool IsSpawnClear(Vector3 pos)
        {
            if (World != null)
            {
                if (World.IsInSanctuary(pos)) return false;
                float? waterY = World.GetWaterSurfaceY(pos);
                if (waterY.HasValue && pos.Y < waterY.Value + 0.15f) return false;
            }
            else if (DesertWorld.DistToCathedral(pos.X, pos.Z) < SafeRadius)
            {
                return false;
            }
            return true;
        }

        // in a dungeon the floor is flat at zero: the desert terrain overhead does not apply
        private float SampleGround(float x, float z) =>
            DesertMode.Suspended ? 0f : World != null ? World.GetGroundHeight(x, z) : DesertWorld.Height(x, z);

        private bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            World3D w3d = GetWorld3D();
            if (w3d == null) return true;
            Vector3 diff = to - from;
            float len = diff.Length();
            if (len < 0.2f) return true;

            using var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.CollideWithBodies = true;
            query.CollideWithAreas = false;
            var hit = w3d.DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0) return true;
            if (hit.TryGetValue("position", out Variant posVar))
            {
                Vector3 hp = posVar.AsVector3();
                return hp.DistanceTo(from) >= len - 0.65f;
            }
            return true;
        }

        private bool RaycastWorldObstruction(Vector3 from, Vector3 dir, float range, out float dist)
        {
            dist = range;
            World3D w3d = GetWorld3D();
            if (w3d == null) return false;
            using var query = PhysicsRayQueryParameters3D.Create(from, from + dir * range);
            query.CollideWithBodies = true;
            query.CollideWithAreas = false;
            var hit = w3d.DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0) return false;
            if (hit.TryGetValue("collider", out Variant colVar))
            {
                GodotObject colObj = colVar.AsGodotObject();
                if (colObj is EnemyRig || colObj is SniperRig) return false;
            }
            if (hit.TryGetValue("position", out Variant posVar))
            {
                dist = posVar.AsVector3().DistanceTo(from);
                return true;
            }
            return false;
        }

        private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
    }
}
