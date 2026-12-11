using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Characters;
using PryingEyes.Deserto;
using PryingEyes.Multiplayer;

namespace DesertPrototype
{
    public sealed class CoopTrackedEnemy
    {
        public int EnemyId { get; init; }
        public int ArchetypeIndex { get; init; }
        public Vector3 Position { get; set; }
        public float YawRad { get; set; }
        public float Health { get; set; }
        public bool Dormant { get; set; }
        public bool Dead { get; set; }
    }

    public sealed class CoopTrackedPickup
    {
        public int PickupId { get; init; }
        public Vector3 Position { get; set; }
        public int Kind { get; init; }
        public int Amount { get; init; }
        public bool Taken { get; set; }
    }

    /// <summary>
    /// M6 Desert network co-op controller (local split screen is DesertBootstrap's own seats):
    /// - Enforces Rules/Admission (AdmissionGate + SessionAdmission + SessionRoster)
    /// - Replicates DesertClock (2s), weather, DesertBossDown, host-authoritative enemies (190m/230m interest),
    ///   gunman/sniper shots, pickups, mounted bike/Libeccio puppet poses, HitClaim, and late-join snapshots
    /// - Enforces -noisola network cathedral-on-sand rule when network co-op is active
    /// - Enforces §1b.4 network security (127.0.0.1 loopback in tests/default, peer auth, IsFinite/bounds checks).
    /// </summary>
    public partial class DesertCoopController : Node
    {
        public const string ContentRevision = "desert-0.10";
        public const double AdmissionTimeoutSeconds = 12.0;
        public const float InterestInMeters = 190f;
        public const float InterestOutMeters = 230f;
        public const float HitClaimReach = 8f;   // metres between the claimed hit and the host's enemy: lag and a big body

        public CoopSession Session { get; private set; }
        public AdmissionGate Gate { get; private set; }
        public IDesertCombatBridge CombatBridge { get; set; }
        public IDesertAtmosphereState Atmosphere { get; set; }
        public IDesertWorldServices WorldServices { get; set; }

        public bool IsNetworkCoopActive => Session != null && Session.IsOnline;
        public bool IsHost => Session != null && Session.IsHost;
        public bool IsClient => Session != null && Session.IsClient;
        public bool HasNoIsolaFlag { get; private set; } = DetectNoIsolaFlag();
        public bool UseCathedralOnSand => IsNetworkCoopActive || HasNoIsolaFlag;

        // World state accessors/callbacks wired by M7 or tests
        public Func<(float hour, int day, float wind, float storm)> GetClockWeather { get; set; }
        public Action<float, int, float, float> ApplyRemoteClockWeather { get; set; }
        public Action<int, int> OnRemoteBossDownApplied { get; set; }
        public Func<long, Vector3?> GetPeerPosition { get; set; }

        private readonly Dictionary<int, CoopTrackedEnemy> _hostEnemies = new();
        private readonly Dictionary<long, HashSet<int>> _knownEnemiesByPeer = new();
        private readonly Dictionary<int, CoopTrackedPickup> _hostPickups = new();
        private readonly List<(int cx, int cz)> _bossLog = new();
        private readonly Dictionary<long, (Vector3 pos, float yaw)> _peerPoses = new();

        private float _clockSyncTimer = 0f;
        private float _interestTimer = 0f;
        private float _enemyStateTimer = 0f;
        private double _monotonicTime = 0.0;

        public static bool DetectNoIsolaFlag()
        {
            foreach (string a in OS.GetCmdlineArgs())
                if (a == "-noisola") return true;
            foreach (string a in System.Environment.GetCommandLineArgs())
                if (a == "-noisola") return true;
            return false;
        }

        public void Initialize(CoopSession session, IDesertCombatBridge combatBridge = null)
        {
            Session = session;
            CombatBridge = combatBridge;
            Gate = new AdmissionGate(SessionRoster.MaxLocalPlayers, ContentRevision, AdmissionTimeoutSeconds);

            if (Session == null) return;
            Session.OnBuildAdmissionTokenForHost = _ => SessionAdmission.Create(1, ContentRevision);
            Session.OnPeerConnectedForAdmission = peerId =>
            {
                int p = SafePeerInt(peerId);
                if (p > 0) Gate.Begin(p, _monotonicTime);
            };
            Session.OnValidateAdmissionToken = (peerId, token) =>
            {
                int p = SafePeerInt(peerId);
                if (p <= 0) return false;
                return Gate.TryAdmit(p, token, _monotonicTime);
            };
            Session.OnPeerAdmitted = SendLateJoinSnapshot;
            Session.OnPeerDisconnectedClean = peerId =>
            {
                int p = SafePeerInt(peerId);
                if (p > 0) Gate.Leave(p);
                _knownEnemiesByPeer.Remove(peerId);
                _peerPoses.Remove(peerId);
            };
            Session.OnClockWeatherReceived = (h, d, w, s) => ApplyRemoteClockWeather?.Invoke(h, d, w, s);
            Session.OnBossDownReceived = (cx, cz) =>
            {
                Site site = DesertWorld.SiteOf(cx, cz);
                if (site != null) _bossLog.Add((cx, cz));
                OnRemoteBossDownApplied?.Invoke(cx, cz);
            };
            Session.OnHitClaimReceived = HandleHostHitClaim;
            Session.OnWorldSnapshotReceived = (h, d, w, s, bossCx, bossCz) =>
            {
                ApplyRemoteClockWeather?.Invoke(h, d, w, s);
                // bosses that fell before we joined only go in the log: their trophies are not ours
                int count = Math.Min(bossCx.Length, bossCz.Length);
                for (int i = 0; i < count; i++)
                    _bossLog.Add((bossCx[i], bossCz[i]));
            };
        }

        public Error StartHost(int port = CoopSession.DefaultPort, int maxClients = 3, string bindAddress = CoopSession.LoopbackAddress, bool allowLanOptIn = false)
        {
            if (Session == null) return Error.Unconfigured;
            Gate = new AdmissionGate(Math.Clamp(maxClients + 1, 1, SessionRoster.MaxLocalPlayers), ContentRevision, AdmissionTimeoutSeconds);
            Gate.Roster.TryJoin(1, 1); // Host peer 1 owns seat 0
            return Session.Host(port, maxClients, bindAddress, allowLanOptIn);
        }

        public Error JoinHost(string address = CoopSession.LoopbackAddress, int port = CoopSession.DefaultPort)
        {
            if (Session == null) return Error.Unconfigured;
            return Session.Join(address, port);
        }

        public void Disconnect()
        {
            Session?.Disconnect();
            _knownEnemiesByPeer.Clear();
            _peerPoses.Clear();
        }

        /// <summary>Validates an AdmissionGate handshake directly (also testable headlessly).</summary>
        public bool ValidatePeerAdmission(int peerId, byte[] token)
        {
            if (Gate == null || peerId <= 0) return false;
            Gate.Begin(peerId, _monotonicTime);
            return Gate.TryAdmit(peerId, token, _monotonicTime);
        }

        /// <summary>Validates a HitClaim payload on the host against SessionRoster, finite bounds, and damage limits.</summary>
        public bool TryValidateHitClaim(int senderPeerId, int enemyId, float damage, Vector3 hitPos, bool headshot, out float validatedDamage)
        {
            validatedDamage = 0f;
            if (Gate == null || !Gate.Roster.Owns(senderPeerId, new PlayerSeat(senderPeerId, 0))) return false;
            if (!CoopSession.IsFinite(damage) || !CoopSession.IsFinite(hitPos)) return false;
            if (damage < 0f || new Vector2(hitPos.X, hitPos.Z).Length() > DesertWorld.WorldRadius) return false;
            if (!_hostEnemies.TryGetValue(enemyId, out CoopTrackedEnemy enemy) || enemy.Dead) return false;
            if (hitPos.DistanceTo(enemy.Position) > HitClaimReach) return false;   // the claim has to be on the enemy it names

            validatedDamage = Mathf.Clamp(damage, 0f, CoopSession.MaxDamageClaim);
            enemy.Health = Mathf.Max(0f, enemy.Health - validatedDamage);
            if (enemy.Health <= 0f) enemy.Dead = true;
            CombatBridge?.ReportHitConfirmed(new DesertHitEvent(hitPos, validatedDamage, headshot, enemy.Dead));
            if (enemy.Dead) CombatBridge?.ReportEnemyState(enemyId.ToString(), enemy.Position, true);
            return true;
        }

        public void RegisterHostEnemy(CoopTrackedEnemy enemy)
        {
            if (enemy == null) return;
            _hostEnemies[enemy.EnemyId] = enemy;
        }

        public void RemoveHostEnemy(int enemyId, bool killed)
        {
            if (_hostEnemies.TryGetValue(enemyId, out CoopTrackedEnemy enemy))
            {
                enemy.Dead = killed;
                _hostEnemies.Remove(enemyId);
            }
            if (IsHost)
            {
                foreach (long peerId in Session.AdmittedPeers)
                {
                    if (peerId <= 1) continue;
                    if (_knownEnemiesByPeer.TryGetValue(peerId, out var set) && set.Remove(enemyId))
                        Session.SendEnemyRemoved(peerId, enemyId, killed);
                }
            }
        }

        public void RecordBossDown(int cx, int cz)
        {
            _bossLog.Add((cx, cz));
            if (IsHost) Session?.BroadcastBossDown(cx, cz);
        }

        public void SyncPickup(CoopTrackedPickup pickup)
        {
            if (pickup == null) return;
            _hostPickups[pickup.PickupId] = pickup;
            if (IsHost) Session?.BroadcastPickupSync(pickup.PickupId, pickup.Position, pickup.Kind, pickup.Amount, pickup.Taken);
        }

        public override void _Process(double delta)
        {
            float dt = Math.Max(0f, (float)delta);
            _monotonicTime += dt;
            Gate?.Expire(_monotonicTime);

            if (!IsHost) return;

            _clockSyncTimer += dt;
            if (_clockSyncTimer >= 2.0f)
            {
                _clockSyncTimer = 0f;
                var cw = GetClockWeather != null
                    ? GetClockWeather()
                    : (Atmosphere?.Hour ?? DesertClock.StartHour, Atmosphere?.Day ?? 0, Atmosphere?.WindIntensity ?? 0f, Atmosphere?.StormIntensity ?? 0f);
                Session.BroadcastClockWeather(cw.Item1, cw.Item2, cw.Item3, cw.Item4);
            }

            _interestTimer += dt;
            if (_interestTimer >= 0.3f)
            {
                _interestTimer = 0f;
                UpdateEnemyInterest();
            }

            _enemyStateTimer += dt;
            if (_enemyStateTimer >= 0.1f)
            {
                _enemyStateTimer = 0f;
                SendEnemyStateBatches();
            }
        }

        private void HandleHostHitClaim(long senderId, int enemyId, float damage, Vector3 hitPos, bool headshot)
        {
            int p = SafePeerInt(senderId);
            if (p <= 0) return;
            if (TryValidateHitClaim(p, enemyId, damage, hitPos, headshot, out _))
            {
                if (_hostEnemies.TryGetValue(enemyId, out var e) && e.Dead)
                    RemoveHostEnemy(enemyId, killed: true);
            }
        }

        private void SendLateJoinSnapshot(long peerId)
        {
            if (!IsHost || peerId <= 1) return;
            var cw = GetClockWeather != null
                ? GetClockWeather()
                : (Atmosphere?.Hour ?? DesertClock.StartHour, Atmosphere?.Day ?? 0, Atmosphere?.WindIntensity ?? 0f, Atmosphere?.StormIntensity ?? 0f);

            int[] cx = new int[_bossLog.Count];
            int[] cz = new int[_bossLog.Count];
            for (int i = 0; i < _bossLog.Count; i++) { cx[i] = _bossLog[i].cx; cz[i] = _bossLog[i].cz; }
            Session.SendWorldSnapshot(peerId, cw.Item1, cw.Item2, cw.Item3, cw.Item4, cx, cz);

            foreach (CoopTrackedPickup pk in _hostPickups.Values)
            {
                if (!pk.Taken)
                    Session.BroadcastPickupSync(pk.PickupId, pk.Position, pk.Kind, pk.Amount, false);
            }

            UpdateEnemyInterestForPeer(peerId);
        }

        private void UpdateEnemyInterest()
        {
            foreach (long peerId in Session.AdmittedPeers)
            {
                if (peerId <= 1) continue;
                UpdateEnemyInterestForPeer(peerId);
            }
        }

        private void UpdateEnemyInterestForPeer(long peerId)
        {
            Vector3? peerPos = GetPeerPosition?.Invoke(peerId);
            if (!peerPos.HasValue) return;
            Vector3 p = peerPos.Value;

            if (!_knownEnemiesByPeer.TryGetValue(peerId, out var set))
            {
                set = new HashSet<int>();
                _knownEnemiesByPeer[peerId] = set;
            }

            foreach (CoopTrackedEnemy e in _hostEnemies.Values)
            {
                if (e.Dead) continue;
                float dx = e.Position.X - p.X;
                float dz = e.Position.Z - p.Z;
                float distSq = dx * dx + dz * dz;
                bool has = set.Contains(e.EnemyId);
                float limit = has ? InterestOutMeters : InterestInMeters;
                bool want = distSq <= limit * limit;

                if (want && !has)
                {
                    set.Add(e.EnemyId);
                    Session.SendEnemySpawn(peerId, e.EnemyId, e.ArchetypeIndex, e.Position, e.YawRad, e.Health, e.Dormant);
                }
                else if (!want && has)
                {
                    set.Remove(e.EnemyId);
                    Session.SendEnemyRemoved(peerId, e.EnemyId, killed: false);
                }
            }
        }

        private void SendEnemyStateBatches()
        {
            foreach (long peerId in Session.AdmittedPeers)
            {
                if (peerId <= 1 || !_knownEnemiesByPeer.TryGetValue(peerId, out var set) || set.Count == 0) continue;

                var ids = new List<int>(set.Count);
                var pos = new List<Vector3>(set.Count);
                var yaw = new List<float>(set.Count);
                var hp = new List<float>(set.Count);

                foreach (int eid in set)
                {
                    if (!_hostEnemies.TryGetValue(eid, out var e) || e.Dead) continue;
                    ids.Add(e.EnemyId);
                    pos.Add(e.Position);
                    yaw.Add(e.YawRad);
                    hp.Add(e.Health);
                }
                if (ids.Count > 0)
                    Session.SendEnemyBatch(peerId, ids.ToArray(), pos.ToArray(), yaw.ToArray(), hp.ToArray());
            }
        }

        private static int SafePeerInt(long peerId) =>
            peerId > 0 && peerId <= int.MaxValue ? (int)peerId : -1;
    }
}
