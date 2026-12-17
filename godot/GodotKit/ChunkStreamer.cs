using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace GodotKit
{
    public readonly struct ChunkMeshPayload
    {
        public readonly float[] Pos;
        public readonly float[] Nrm;
        public readonly Color[] Colors;
        public readonly byte[] Custom0Rgba;
        public readonly int[] Tris;
        public readonly int VertexCount;
        public readonly bool HasHoles;
        public readonly float[] HeightMap;
        public readonly int MapWidth;
        public readonly int MapDepth;

        public ChunkMeshPayload(
            float[] pos, float[] nrm, Color[] colors, int[] tris, int vertexCount, byte[] custom0Rgba = null,
            bool hasHoles = false, float[] heightMap = null, int mapWidth = 0, int mapDepth = 0)
        {
            Pos = pos;
            Nrm = nrm;
            Colors = colors;
            Custom0Rgba = custom0Rgba;
            Tris = tris;
            VertexCount = vertexCount;
            HasHoles = hasHoles;
            HeightMap = heightMap;
            MapWidth = mapWidth;
            MapDepth = mapDepth;
        }
    }

    /// <summary>
    /// Reusable asynchronous 3-ring LOD terrain chunk streamer (Lod0/Lod1/Lod2) with
    /// background worker threads, per-frame spawn budget, LOD hysteresis, hole-aware
    /// ConcavePolygonShape3D / HeightMapShape3D collision, and pinned LOD0 coordinates.
    /// </summary>
    public partial class ChunkStreamer : Node3D
    {
        public float ChunkSize { get; set; } = 64f;
        public float Lod0Radius { get; set; } = 150f;
        public float Lod1Radius { get; set; } = 380f;
        public float Lod2Radius { get; set; } = 740f;
        public float ScatterRadius { get; set; } = float.MaxValue;
        public float Hysteresis { get; set; } = 70f;
        public float Lod0Step { get; set; } = 2f;
        public float Lod1Step { get; set; } = 4f;
        public float Lod2Step { get; set; } = 8f;
        public int MaxSpawnsPerFrame { get; set; } = 3;
        public bool FlipWinding { get; set; } = true;
        public Material ChunkMaterial { get; set; }

        public Dictionary<object, Vector3> Pins { get; } = new();
        public List<Vector3> AdditionalViewers { get; } = new();
        public List<Vector3> OtherAnchors { get; } = new();

        public Func<int, int, float, ChunkMeshPayload> BuildChunkData { get; set; }
        public Action<int, int> OnChunkVisible { get; set; }
        /// <summary>Like OnChunkVisible, bounded by ScatterRadius and told whether the square is within collision range (LOD0).</summary>
        public Action<int, int, bool> OnChunkScatter { get; set; }
        /// <summary>A square that was wanted is no longer (out of every viewer's reach): what was put on it can go.</summary>
        public Action<int, int> OnChunkGone { get; set; }

        public int ActiveChunkCount => _active.Count;
        public int PendingChunkCount => _inFlight.Count;

        private readonly Dictionary<(int cx, int cz), (StaticBody3D node, float step, bool hasCol, int lod)> _active = new();
        private readonly HashSet<(int cx, int cz, float step, bool hasCol)> _inFlight = new();
        private readonly ConcurrentQueue<CompletedChunk> _completed = new();
        private HashSet<(int cx, int cz)> _wanted = new();
        private HashSet<(int cx, int cz)> _scatterWanted = new();
        private (int cx, int cz) _lastCenter = (int.MinValue, int.MinValue);
        private long _lastViewers;

        private readonly struct CompletedChunk
        {
            public readonly int Cx, Cz;
            public readonly float Step;
            public readonly bool HasCol;
            public readonly int Lod;
            public readonly ChunkMeshPayload Payload;

            public CompletedChunk(int cx, int cz, float step, bool hasCol, int lod, ChunkMeshPayload payload)
            {
                Cx = cx; Cz = cz; Step = step; HasCol = hasCol; Lod = lod; Payload = payload;
            }
        }

        public bool IsSandNode(Node node) => node != null && node.GetParent() == this;

        public bool IsReadyAround(Vector3 worldPos, float radius)
        {
            int r = Mathf.CeilToInt(radius / ChunkSize);
            int pcx = Mathf.FloorToInt(worldPos.X / ChunkSize);
            int pcz = Mathf.FloorToInt(worldPos.Z / ChunkSize);
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (DistToChunk(worldPos, pcx + dx, pcz + dz) > radius) continue;
                    if (!_active.TryGetValue((pcx + dx, pcz + dz), out var c) || !c.hasCol)
                        return false;
                }
            return true;
        }

        public bool GroundReady(Vector3 min, Vector3 max)
        {
            int x0 = Mathf.FloorToInt(min.X / ChunkSize);
            int x1 = Mathf.FloorToInt((max.X - 0.01f) / ChunkSize);
            int z0 = Mathf.FloorToInt(min.Z / ChunkSize);
            int z1 = Mathf.FloorToInt((max.Z - 0.01f) / ChunkSize);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    if (!_active.TryGetValue((cx, cz), out var c) || !c.hasCol)
                        return false;
                }
            return true;
        }

        public void Clear()
        {
            foreach (var kv in _active)
                kv.Value.node?.QueueFree();
            _active.Clear();
            _inFlight.Clear();
            while (_completed.TryDequeue(out _)) { }
            foreach (var (cx, cz) in _wanted) OnChunkGone?.Invoke(cx, cz);
            _wanted.Clear();
            _lastCenter = (int.MinValue, int.MinValue);
        }

        public void UpdateAround(Vector3 worldPos, bool force = false)
        {
            if (BuildChunkData == null) return;

            int pcx = Mathf.FloorToInt(worldPos.X / ChunkSize);
            int pcz = Mathf.FloorToInt(worldPos.Z / ChunkSize);

            long viewers = AdditionalViewers.Count;
            for (int i = 0; i < AdditionalViewers.Count; i++)
                viewers = viewers * 1000003L + Mathf.FloorToInt(AdditionalViewers[i].X / ChunkSize) * 8191L + Mathf.FloorToInt(AdditionalViewers[i].Z / ChunkSize);

            if (force || (pcx, pcz) != _lastCenter || viewers != _lastViewers)
            {
                _lastViewers = viewers;
                _lastCenter = (pcx, pcz);
                RefreshWantedSet(worldPos);
            }

            DrainCompletedQueue();
        }

        private float DistToChunk(Vector3 p, int cx, int cz)
        {
            float x0 = cx * ChunkSize, z0 = cz * ChunkSize;
            float dx = Mathf.Max(Mathf.Max(x0 - p.X, p.X - (x0 + ChunkSize)), 0f);
            float dz = Mathf.Max(Mathf.Max(z0 - p.Z, p.Z - (z0 + ChunkSize)), 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private int LodForDist(float d) => d <= Lod0Radius ? 0 : d <= Lod1Radius ? 1 : d <= Lod2Radius ? 2 : -1;

        private float StepForLod(int lod) => lod == 0 ? Lod0Step : lod == 1 ? Lod1Step : Lod2Step;

        private void RefreshWantedSet(Vector3 worldPos)
        {
            int maxR = Mathf.CeilToInt((Lod2Radius + Hysteresis) / ChunkSize);
            var nextWanted = new HashSet<(int cx, int cz)>();
            var nextScatter = new HashSet<(int cx, int cz)>();
            var requests = new List<(float dist, int cx, int cz, float step, bool hasCol, int lod)>();

            void NotifyScatter(int cx, int cz, float dView, float dOther, bool wantSolid)
            {
                if (OnChunkScatter != null)
                {
                    bool inRange = dView <= ScatterRadius || dOther <= Lod0Radius + Hysteresis
                        || (_scatterWanted.Contains((cx, cz)) && dView <= ScatterRadius + Hysteresis);
                    if (inRange && nextScatter.Add((cx, cz)))
                        OnChunkScatter(cx, cz, wantSolid);
                }
                else
                {
                    OnChunkVisible?.Invoke(cx, cz);
                }
            }

            void Consider(int cx, int cz, float dView, float dOther)
            {
                bool need0 = dOther <= Lod0Radius;
                int wantLod = need0 ? 0 : LodForDist(dView);
                bool hasActive = _active.TryGetValue((cx, cz), out var existing);

                if (hasActive)
                {
                    bool keep = need0
                        ? existing.lod == 0
                        : wantLod == existing.lod
                          || LodForDist(dView - Hysteresis) == existing.lod
                          || (existing.lod == 0 && dOther <= Lod0Radius + Hysteresis)
                          || (wantLod == -1 && (dView <= Lod2Radius + Hysteresis || dOther <= Lod0Radius + Hysteresis));
                    if (keep)
                    {
                        nextWanted.Add((cx, cz));
                        NotifyScatter(cx, cz, dView, dOther, existing.lod == 0);
                        return;
                    }
                }

                if (wantLod == -1) return;
                if (!nextWanted.Add((cx, cz))) return;

                NotifyScatter(cx, cz, dView, dOther, wantLod == 0);

                float step = StepForLod(wantLod);
                bool needCol = wantLod == 0;

                if (hasActive && Mathf.IsEqualApprox(existing.step, step) && existing.hasCol == needCol)
                    return;

                if (_inFlight.Add((cx, cz, step, needCol)))
                    requests.Add((Mathf.Min(dView, dOther), cx, cz, step, needCol, wantLod));
            }

            float MinViewDist(int cx, int cz)
            {
                float best = DistToChunk(worldPos, cx, cz);
                for (int i = 0; i < AdditionalViewers.Count; i++)
                    best = Mathf.Min(best, DistToChunk(AdditionalViewers[i], cx, cz));
                return best;
            }

            float MinOtherDist(int cx, int cz)
            {
                float best = float.MaxValue;
                for (int i = 0; i < OtherAnchors.Count; i++)
                    best = Mathf.Min(best, DistToChunk(OtherAnchors[i], cx, cz));
                return best;
            }

            void ScanAnchor(Vector3 anchor, float reach)
            {
                int acx = Mathf.FloorToInt(anchor.X / ChunkSize);
                int acz = Mathf.FloorToInt(anchor.Z / ChunkSize);
                int ar = Mathf.CeilToInt(reach / ChunkSize) + 1;
                for (int dz = -ar; dz <= ar; dz++)
                    for (int dx = -ar; dx <= ar; dx++)
                    {
                        int cx = acx + dx, cz = acz + dz;
                        Consider(cx, cz, MinViewDist(cx, cz), MinOtherDist(cx, cz));
                    }
            }

            ScanAnchor(worldPos, Lod2Radius + Hysteresis);
            for (int i = 0; i < AdditionalViewers.Count; i++)
                ScanAnchor(AdditionalViewers[i], Lod2Radius + Hysteresis);
            for (int i = 0; i < OtherAnchors.Count; i++)
                ScanAnchor(OtherAnchors[i], Lod0Radius + Hysteresis);

            // Force LOD0 chunks around pinned locations (lift landing, slide foot)
            foreach (Vector3 pin in Pins.Values)
            {
                int px = Mathf.FloorToInt(pin.X / ChunkSize);
                int pz = Mathf.FloorToInt(pin.Z / ChunkSize);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        Consider(px + dx, pz + dz, 0f, 0f);
            }

            if (OnChunkGone != null)
            {
                if (OnChunkScatter != null)
                {
                    foreach (var (cx, cz) in _scatterWanted)
                        if (!nextScatter.Contains((cx, cz))) OnChunkGone(cx, cz);
                }
                else
                {
                    foreach (var (cx, cz) in _wanted)
                        if (!nextWanted.Contains((cx, cz))) OnChunkGone(cx, cz);
                }
            }
            _wanted = nextWanted;
            _scatterWanted = nextScatter;

            var toRemove = new List<(int cx, int cz)>();
            foreach (var kv in _active)
            {
                if (!_wanted.Contains(kv.Key))
                {
                    kv.Value.node.QueueFree();
                    toRemove.Add(kv.Key);
                }
            }
            foreach (var key in toRemove) _active.Remove(key);

            requests.Sort((a, b) => a.dist.CompareTo(b.dist));
            var builder = BuildChunkData;
            foreach (var req in requests)
            {
                var r = req;
                Task.Run(() =>
                {
                    ChunkMeshPayload payload = builder(r.cx, r.cz, r.step);
                    _completed.Enqueue(new CompletedChunk(r.cx, r.cz, r.step, r.hasCol, r.lod, payload));
                });
            }
        }

        private void DrainCompletedQueue()
        {
            int spawned = 0;
            while (spawned < MaxSpawnsPerFrame && _completed.TryDequeue(out var done))
            {
                _inFlight.Remove((done.Cx, done.Cz, done.Step, done.HasCol));
                if (!_wanted.Contains((done.Cx, done.Cz))) continue;

                if (_active.TryGetValue((done.Cx, done.Cz), out var existing))
                {
                    existing.node.QueueFree();
                    _active.Remove((done.Cx, done.Cz));
                }

                ArrayMesh mesh = ProceduralMeshBuilder.BuildArrayMesh(
                    done.Payload.Pos,
                    done.Payload.Nrm,
                    done.Payload.Colors,
                    done.Payload.Tris,
                    done.Payload.VertexCount,
                    FlipWinding,
                    done.Payload.Custom0Rgba);

                Shape3D overrideShape = null;
                if (done.HasCol && !done.Payload.HasHoles && done.Payload.HeightMap != null &&
                    done.Payload.MapWidth > 1 && done.Payload.MapDepth > 1)
                {
                    overrideShape = ProceduralMeshBuilder.CreateHeightMapShape(
                        done.Payload.HeightMap, done.Payload.MapWidth, done.Payload.MapDepth);
                }

                var origin = new Vector3(done.Cx * ChunkSize, 0f, done.Cz * ChunkSize);
                StaticBody3D node = ProceduralMeshBuilder.CreateChunkNode(
                    $"Chunk_{done.Cx}_{done.Cz}",
                    origin,
                    mesh,
                    ChunkMaterial,
                    done.HasCol,
                    castShadow: done.Lod <= 1,
                    overrideCollisionShape: overrideShape);
                AddChild(node);
                _active[(done.Cx, done.Cz)] = (node, done.Step, done.HasCol, done.Lod);
                spawned++;
            }
        }
    }
}
