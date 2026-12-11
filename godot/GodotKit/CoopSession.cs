using System;
using System.Collections.Generic;
using System.Text;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable ENetMultiplayerPeer co-op session transport (local split screen is SplitView's):
    /// - Defaults strictly to 127.0.0.1 loopback (requiring explicit LAN opt-in with warning;
    ///   automated/headless test runs force 127.0.0.1 only).
    /// - Authenticates Multiplayer.GetRemoteSenderId() on every incoming RPC.
    /// - Validates all strings, rejects NaN/Infinity vectors/floats, clamps world coordinates
    ///   (18 km radius), and rate-limits hit-claims and shots.
    /// Engine-free and game-agnostic.
    /// </summary>
    public partial class CoopSession : Node3D
    {
        public const int DefaultPort = 7777;
        public const string LoopbackAddress = "127.0.0.1";
        public const float MaxWorldCoord = 18_000f;
        public const float MaxDamageClaim = 100_000f;
        public const int MaxStringLength = 64;
        public const int MaxClaimsPerSecond = 60;
        private const float SyncInterval = 0.05f; // 20 Hz

        public string Status { get; private set; } = "Offline";
        public bool IsOnline => Multiplayer?.MultiplayerPeer is ENetMultiplayerPeer;
        public bool IsHost => IsOnline && Multiplayer.IsServer();
        public bool IsClient => IsOnline && !Multiplayer.IsServer();
        public int RemotePeerCount => _remoteAvatars.Count;
        public bool ForceLoopbackOnly { get; set; } = DetectAutomatedRun();
        public bool LanWarningActive { get; private set; } = false;
        public string BoundAddress { get; private set; } = LoopbackAddress;

        // Backwards-compatible delegates (used by DesertBootstrap until M7)
        public Func<(Vector3 pos, float yaw)> GetLocalPose { get; set; }
        public Action<long, Vector3, Vector3> OnRemoteShot { get; set; }

        // Extended M6 co-op & admission callbacks
        public Func<long, byte[]> OnBuildAdmissionTokenForHost { get; set; }
        public Action<long> OnPeerConnectedForAdmission { get; set; }
        public Func<long, byte[], bool> OnValidateAdmissionToken { get; set; }
        public Action<long> OnPeerAdmitted { get; set; }
        public Action<long> OnPeerDisconnectedClean { get; set; }
        public Action<bool, string> OnAdmissionResult { get; set; }

        public Action<float, int, float, float> OnClockWeatherReceived { get; set; }
        public Action<int, int> OnBossDownReceived { get; set; }
        public Action<int, int, Vector3, float, float, bool> OnEnemySpawnReceived { get; set; }
        public Action<int[], Vector3[], float[], float[]> OnEnemyBatchReceived { get; set; }
        public Action<int, bool> OnEnemyRemovedReceived { get; set; }
        public Action<int, Vector3, Vector3, bool> OnEnemyShotReceived { get; set; }
        public Action<int, Vector3, int, int, bool> OnPickupSyncReceived { get; set; }
        public Action<long, bool, string, Vector3, float, float, bool> OnVehiclePoseReceived { get; set; }
        public Action<long, int, float, Vector3, bool> OnHitClaimReceived { get; set; }
        public Action<float, int, float, float, int[], int[]> OnWorldSnapshotReceived { get; set; }

        private readonly Dictionary<long, Node3D> _remoteAvatars = new();
        private readonly HashSet<long> _admittedPeers = new();
        private readonly HashSet<long> _pendingPeers = new();
        private readonly Dictionary<long, (double windowStart, int count)> _claimRates = new();
        private float _syncTimer = 0f;

        public static bool DetectAutomatedRun()
        {
            if (DisplayServer.GetName() == "headless") return true;
            foreach (string arg in OS.GetCmdlineArgs())
            {
                if (arg == "--desertshots" || arg == "-autotest" || arg == "--headless" || arg == "-guntest")
                    return true;
            }
            return false;
        }

        public static bool IsLoopbackAddress(string addr)
        {
            if (string.IsNullOrWhiteSpace(addr)) return false;
            string s = addr.Trim();
            return s == "127.0.0.1" ||
                   s.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                   s == "::1";
        }

        public static bool IsFinite(float v) => float.IsFinite(v);
        public static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

        public static Vector3 ClampWorldPosition(Vector3 p) => new Vector3(
            Mathf.Clamp(p.X, -MaxWorldCoord, MaxWorldCoord),
            Mathf.Clamp(p.Y, -500f, MaxWorldCoord),
            Mathf.Clamp(p.Z, -MaxWorldCoord, MaxWorldCoord));

        public static string SanitizeString(string raw, int maxLen = MaxStringLength)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new StringBuilder(Math.Min(raw.Length, maxLen));
            for (int i = 0; i < raw.Length && sb.Length < maxLen; i++)
            {
                char c = raw[i];
                if (char.IsControl(c)) continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        public static bool IsValidAddress(string addr, out string clean)
        {
            clean = SanitizeString(addr, MaxStringLength);
            if (clean.Length == 0) return false;
            for (int i = 0; i < clean.Length; i++)
            {
                char c = clean[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                          (c >= '0' && c <= '9') || c == '.' || c == ':' || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        public override void _Ready()
        {
            if (Multiplayer != null)
            {
                Multiplayer.PeerConnected += HandlePeerConnected;
                Multiplayer.PeerDisconnected += HandlePeerDisconnected;
                Multiplayer.ConnectedToServer += HandleConnectedToServer;
                Multiplayer.ConnectionFailed += HandleConnectionFailed;
                Multiplayer.ServerDisconnected += HandleServerDisconnected;
            }
        }

        public Error Host(int port = DefaultPort, int maxClients = 3) =>
            Host(port, maxClients, LoopbackAddress, allowLanOptIn: false);

        public Error Host(int port, int maxClients, string bindAddress, bool allowLanOptIn)
        {
            Disconnect();
            int clampedClients = Math.Clamp(maxClients, 1, 3);
            int clampedPort = Math.Clamp(port, 1024, 65535);
            string targetBind = string.IsNullOrWhiteSpace(bindAddress) ? LoopbackAddress : SanitizeString(bindAddress, MaxStringLength);

            if (ForceLoopbackOnly)
            {
                targetBind = LoopbackAddress;
                LanWarningActive = false;
            }
            else if (!IsLoopbackAddress(targetBind))
            {
                if (!allowLanOptIn)
                {
                    Status = "LAN opt-in required (defaulting to 127.0.0.1 rejected non-loopback bind)";
                    return Error.Unauthorized;
                }
                LanWarningActive = true;
                GD.PushWarning($"[CoopSession] LAN OPT-IN ACTIVE: binding server to '{targetBind}:{clampedPort}'. Only play on trusted local networks.");
            }
            else
            {
                LanWarningActive = false;
            }

            var peer = new ENetMultiplayerPeer();
            peer.SetBindIP(targetBind);
            Error err = peer.CreateServer(clampedPort, clampedClients);
            if (err != Error.Ok)
            {
                Status = $"Host failed ({err})";
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            BoundAddress = targetBind;
            _admittedPeers.Add(1);
            Status = LanWarningActive
                ? $"Host LAN {targetBind}:{clampedPort} (ATTENZIONE: rete locale)"
                : $"Host {LoopbackAddress}:{clampedPort}";
            return Error.Ok;
        }

        public Error Join(string address = LoopbackAddress, int port = DefaultPort)
        {
            Disconnect();
            if (!IsValidAddress(address, out string cleanAddr))
            {
                Status = "Invalid server address";
                return Error.InvalidParameter;
            }

            if (ForceLoopbackOnly && !IsLoopbackAddress(cleanAddr))
            {
                Status = "Automated/test mode restricts connections to 127.0.0.1";
                return Error.Unauthorized;
            }

            int clampedPort = Math.Clamp(port, 1024, 65535);
            var peer = new ENetMultiplayerPeer();
            Error err = peer.CreateClient(cleanAddr, clampedPort);
            if (err != Error.Ok)
            {
                Status = $"Join failed ({err})";
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            BoundAddress = cleanAddr;
            LanWarningActive = !IsLoopbackAddress(cleanAddr);
            Status = $"Connecting {cleanAddr}:{clampedPort}...";
            return Error.Ok;
        }

        public void Disconnect()
        {
            foreach (var kv in _remoteAvatars)
                kv.Value.QueueFree();
            _remoteAvatars.Clear();
            _admittedPeers.Clear();
            _pendingPeers.Clear();
            _claimRates.Clear();
            LanWarningActive = false;

            if (Multiplayer?.MultiplayerPeer is ENetMultiplayerPeer peer)
            {
                peer.Close();
                Multiplayer.MultiplayerPeer = null;
            }
            Status = "Offline";
        }

        public bool IsPeerAdmitted(long peerId) => _admittedPeers.Contains(peerId);

        public IReadOnlyCollection<long> AdmittedPeers => _admittedPeers;

        public void BroadcastShot(Vector3 origin, Vector3 direction)
        {
            if (!IsOnline || !IsFinite(origin) || !IsFinite(direction)) return;
            Vector3 clampedOrigin = ClampWorldPosition(origin);
            Vector3 dirNorm = direction.LengthSquared() > 1e-6f ? direction.Normalized() : Vector3.Forward;
            Rpc(MethodName.ReceiveShot, clampedOrigin, dirNorm);
        }

        public void BroadcastClockWeather(float hour, int day, float windIntensity, float stormIntensity)
        {
            if (!IsHost || !IsFinite(hour) || !IsFinite(windIntensity) || !IsFinite(stormIntensity)) return;
            Rpc(MethodName.ReceiveClockWeather, Mathf.PosMod(hour, 24f), Math.Clamp(day, 0, 100000),
                Mathf.Clamp(windIntensity, 0f, 1f), Mathf.Clamp(stormIntensity, 0f, 1f));
        }

        public void BroadcastBossDown(int cx, int cz)
        {
            if (!IsHost) return;
            Rpc(MethodName.ReceiveBossDown, cx, cz);
        }

        public void SendEnemySpawn(long targetPeerId, int enemyId, int archetypeIndex, Vector3 pos, float yaw, float hp, bool dormant)
        {
            if (!IsHost || !_admittedPeers.Contains(targetPeerId) || !IsFinite(pos) || !IsFinite(yaw) || !IsFinite(hp)) return;
            RpcId(targetPeerId, MethodName.ReceiveEnemySpawn, enemyId, archetypeIndex, ClampWorldPosition(pos), yaw, Mathf.Clamp(hp, 0f, MaxDamageClaim), dormant);
        }

        public void SendEnemyBatch(long targetPeerId, int[] ids, Vector3[] positions, float[] yaws, float[] hps)
        {
            if (!IsHost || !_admittedPeers.Contains(targetPeerId)) return;
            if (ids == null || positions == null || yaws == null || hps == null || ids.Length == 0) return;
            RpcId(targetPeerId, MethodName.ReceiveEnemyBatch, ids, positions, yaws, hps);
        }

        public void SendEnemyRemoved(long targetPeerId, int enemyId, bool killed)
        {
            if (!IsHost || !_admittedPeers.Contains(targetPeerId)) return;
            RpcId(targetPeerId, MethodName.ReceiveEnemyRemoved, enemyId, killed);
        }

        public void BroadcastEnemyShot(long targetPeerId, int enemyId, Vector3 origin, Vector3 dir, bool isSniper)
        {
            if (!IsHost || !_admittedPeers.Contains(targetPeerId) || !IsFinite(origin) || !IsFinite(dir)) return;
            RpcId(targetPeerId, MethodName.ReceiveEnemyShot, enemyId, ClampWorldPosition(origin), dir.Normalized(), isSniper);
        }

        public void BroadcastPickupSync(int pickupId, Vector3 pos, int kind, int amount, bool taken)
        {
            if (!IsHost || !IsFinite(pos)) return;
            Rpc(MethodName.ReceivePickupSync, pickupId, ClampWorldPosition(pos), kind, Math.Clamp(amount, 0, 10000), taken);
        }

        public void BroadcastVehiclePose(bool isPlane, string vehicleId, Vector3 pos, float yaw, float speed, bool boosting)
        {
            if (!IsOnline || !IsFinite(pos) || !IsFinite(yaw) || !IsFinite(speed)) return;
            string cleanId = SanitizeString(vehicleId, 32);
            Rpc(MethodName.ReceiveVehiclePose, isPlane, cleanId, ClampWorldPosition(pos), yaw, Mathf.Clamp(speed, -60f, 120f), boosting);
        }

        public void SendHitClaim(int enemyId, float damage, Vector3 hitPos, bool headshot)
        {
            if (!IsClient || !IsFinite(damage) || !IsFinite(hitPos)) return;
            RpcId(1, MethodName.ReceiveHitClaim, enemyId, Mathf.Clamp(damage, 0f, MaxDamageClaim), ClampWorldPosition(hitPos), headshot);
        }

        public void SendWorldSnapshot(long targetPeerId, float hour, int day, float wind, float storm, int[] bossCx, int[] bossCz)
        {
            if (!IsHost || !_admittedPeers.Contains(targetPeerId)) return;
            RpcId(targetPeerId, MethodName.ReceiveWorldSnapshot,
                Mathf.PosMod(hour, 24f), Math.Clamp(day, 0, 100000),
                Mathf.Clamp(wind, 0f, 1f), Mathf.Clamp(storm, 0f, 1f),
                bossCx ?? Array.Empty<int>(), bossCz ?? Array.Empty<int>());
        }

        // ------------------------------------------------------------ Connection & Admission lifecycle
        private void HandlePeerConnected(long id)
        {
            if (IsHost)
            {
                _pendingPeers.Add(id);
                OnPeerConnectedForAdmission?.Invoke(id);
                RpcId(id, MethodName.ReceiveAdmissionChallenge);
            }
        }

        private void HandlePeerDisconnected(long id)
        {
            _pendingPeers.Remove(id);
            _admittedPeers.Remove(id);
            _claimRates.Remove(id);
            if (_remoteAvatars.TryGetValue(id, out Node3D avatar))
            {
                avatar.QueueFree();
                _remoteAvatars.Remove(id);
            }
            OnPeerDisconnectedClean?.Invoke(id);
        }

        private void HandleConnectedToServer()
        {
            Status = $"Connected {BoundAddress} (awaiting admission)";
        }

        private void HandleConnectionFailed()
        {
            Status = "Connection failed";
            Disconnect();
        }

        private void HandleServerDisconnected()
        {
            Status = "Disconnected from host";
            Disconnect();
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveAdmissionChallenge()
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            byte[] token = OnBuildAdmissionTokenForHost != null ? OnBuildAdmissionTokenForHost(1) : Array.Empty<byte>();
            if (token == null || token.Length > 128) token = Array.Empty<byte>();
            RpcId(1, MethodName.ReceiveAdmissionResponse, token);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveAdmissionResponse(byte[] token)
        {
            if (!IsHost) return;
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId <= 1 || !_pendingPeers.Remove(senderId)) return;
            if (token == null || token.Length == 0 || token.Length > 128)
            {
                RpcId(senderId, MethodName.ReceiveAdmissionResult, false, "Token non valido");
                DropRejected(senderId);
                return;
            }

            bool ok = OnValidateAdmissionToken == null || OnValidateAdmissionToken(senderId, token);
            if (!ok)
            {
                RpcId(senderId, MethodName.ReceiveAdmissionResult, false, "Ammissione rifiutata");
                DropRejected(senderId);
                return;
            }

            _admittedPeers.Add(senderId);
            EnsureAvatar(senderId);
            RpcId(senderId, MethodName.ReceiveAdmissionResult, true, "Ammesso");
            OnPeerAdmitted?.Invoke(senderId);
        }

        /// <summary>A refused peer must not keep one of the few server slots: it is disconnected once the answer has left.</summary>
        private void DropRejected(long peerId)
        {
            if (!IsInsideTree()) return;
            GetTree().CreateTimer(0.5).Timeout += () =>
            {
                MultiplayerPeer peer = IsInsideTree() ? Multiplayer.MultiplayerPeer : null;
                if (IsHost && peer != null && Array.IndexOf(Multiplayer.GetPeers(), (int)peerId) >= 0)
                    peer.DisconnectPeer((int)peerId);
            };
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveAdmissionResult(bool admitted, string reason)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            string cleanReason = SanitizeString(reason, MaxStringLength);
            if (admitted)
            {
                _admittedPeers.Add(1);
                Status = $"Client {BoundAddress} (Online)";
            }
            else
            {
                Status = $"Rejected: {cleanReason}";
            }
            OnAdmissionResult?.Invoke(admitted, cleanReason);
        }

        // ------------------------------------------------------------ Gameplay RPCs (with sender auth + finite/bounds checks)
        public override void _Process(double delta)
        {
            if (!IsOnline || GetLocalPose == null) return;
            if (IsClient && !_admittedPeers.Contains(1)) return;

            _syncTimer += (float)delta;
            if (_syncTimer < SyncInterval) return;
            _syncTimer = 0f;

            var (pos, yaw) = GetLocalPose();
            if (!IsFinite(pos) || !IsFinite(yaw)) return;
            Rpc(MethodName.ReceivePose, ClampWorldPosition(pos), yaw);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
        private void ReceivePose(Vector3 pos, float yaw)
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (!_admittedPeers.Contains(senderId) || !IsFinite(pos) || !IsFinite(yaw)) return;
            Node3D avatar = EnsureAvatar(senderId);
            avatar.GlobalPosition = ClampWorldPosition(pos);
            avatar.Rotation = new Vector3(0f, yaw, 0f);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveShot(Vector3 origin, Vector3 direction)
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (!_admittedPeers.Contains(senderId) || !IsFinite(origin) || !IsFinite(direction)) return;
            if (!CheckPeerRate(senderId)) return;
            OnRemoteShot?.Invoke(senderId, ClampWorldPosition(origin), direction.Normalized());
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
        private void ReceiveClockWeather(float hour, int day, float windIntensity, float stormIntensity)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            if (!IsFinite(hour) || !IsFinite(windIntensity) || !IsFinite(stormIntensity)) return;
            OnClockWeatherReceived?.Invoke(Mathf.PosMod(hour, 24f), Math.Clamp(day, 0, 100000),
                Mathf.Clamp(windIntensity, 0f, 1f), Mathf.Clamp(stormIntensity, 0f, 1f));
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveBossDown(int cx, int cz)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            OnBossDownReceived?.Invoke(cx, cz);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveEnemySpawn(int enemyId, int archetypeIndex, Vector3 pos, float yaw, float hp, bool dormant)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            if (!IsFinite(pos) || !IsFinite(yaw) || !IsFinite(hp)) return;
            OnEnemySpawnReceived?.Invoke(enemyId, archetypeIndex, ClampWorldPosition(pos), yaw, Mathf.Clamp(hp, 0f, MaxDamageClaim), dormant);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
        private void ReceiveEnemyBatch(int[] ids, Vector3[] positions, float[] yaws, float[] hps)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            if (ids == null || positions == null || yaws == null || hps == null) return;
            int n = Math.Min(ids.Length, Math.Min(positions.Length, Math.Min(yaws.Length, hps.Length)));
            if (n <= 0 || n > 128) return;
            for (int i = 0; i < n; i++)
            {
                if (!IsFinite(positions[i]) || !IsFinite(yaws[i]) || !IsFinite(hps[i])) return;
                positions[i] = ClampWorldPosition(positions[i]);
            }
            OnEnemyBatchReceived?.Invoke(ids, positions, yaws, hps);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveEnemyRemoved(int enemyId, bool killed)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            OnEnemyRemovedReceived?.Invoke(enemyId, killed);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveEnemyShot(int enemyId, Vector3 origin, Vector3 dir, bool isSniper)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            if (!IsFinite(origin) || !IsFinite(dir)) return;
            OnEnemyShotReceived?.Invoke(enemyId, ClampWorldPosition(origin), dir.Normalized(), isSniper);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceivePickupSync(int pickupId, Vector3 pos, int kind, int amount, bool taken)
        {
            if (Multiplayer.GetRemoteSenderId() != 1 || !IsFinite(pos)) return;
            OnPickupSyncReceived?.Invoke(pickupId, ClampWorldPosition(pos), kind, Math.Clamp(amount, 0, 10000), taken);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
        private void ReceiveVehiclePose(bool isPlane, string vehicleId, Vector3 pos, float yaw, float speed, bool boosting)
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (!_admittedPeers.Contains(senderId) || !IsFinite(pos) || !IsFinite(yaw) || !IsFinite(speed)) return;
            string cleanId = SanitizeString(vehicleId, 32);
            OnVehiclePoseReceived?.Invoke(senderId, isPlane, cleanId, ClampWorldPosition(pos), yaw, Mathf.Clamp(speed, -60f, 120f), boosting);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveHitClaim(int enemyId, float damage, Vector3 hitPos, bool headshot)
        {
            if (!IsHost) return;
            long senderId = Multiplayer.GetRemoteSenderId();
            if (!_admittedPeers.Contains(senderId) || !IsFinite(damage) || !IsFinite(hitPos)) return;
            if (!CheckPeerRate(senderId)) return;

            float clampedDmg = Mathf.Clamp(damage, 0f, MaxDamageClaim);
            OnHitClaimReceived?.Invoke(senderId, enemyId, clampedDmg, ClampWorldPosition(hitPos), headshot);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
        private void ReceiveWorldSnapshot(float hour, int day, float wind, float storm, int[] bossCx, int[] bossCz)
        {
            if (Multiplayer.GetRemoteSenderId() != 1) return;
            if (!IsFinite(hour) || !IsFinite(wind) || !IsFinite(storm)) return;
            OnWorldSnapshotReceived?.Invoke(Mathf.PosMod(hour, 24f), Math.Clamp(day, 0, 100000),
                Mathf.Clamp(wind, 0f, 1f), Mathf.Clamp(storm, 0f, 1f), bossCx ?? Array.Empty<int>(), bossCz ?? Array.Empty<int>());
        }

        private bool CheckPeerRate(long peerId)
        {
            double now = Time.GetTicksMsec() * 0.001;
            if (!_claimRates.TryGetValue(peerId, out var rec) || now - rec.windowStart >= 1.0)
            {
                _claimRates[peerId] = (now, 1);
                return true;
            }
            if (rec.count >= MaxClaimsPerSecond) return false;
            _claimRates[peerId] = (rec.windowStart, rec.count + 1);
            return true;
        }

        private Node3D EnsureAvatar(long peerId)
        {
            if (_remoteAvatars.TryGetValue(peerId, out Node3D existing))
                return existing;

            var root = new Node3D { Name = $"RemotePeer_{peerId}" };
            var mat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.72f, 0.92f), Roughness = 0.65f };
            root.AddChild(new MeshInstance3D
            {
                Name = "Body",
                Mesh = new CapsuleMesh { Radius = 0.36f, Height = 1.72f },
                MaterialOverride = mat,
                Position = new Vector3(0f, 0.86f, 0f)
            });
            AddChild(root);
            _remoteAvatars[peerId] = root;
            return root;
        }
    }
}
