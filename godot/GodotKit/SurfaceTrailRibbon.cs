using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable surface trail renderer (bike tire tracks / footprints on sand) that draws
    /// multi-channel dynamic quad ribbons aligned to terrain normals with age-based fading,
    /// groove depth vertex attributes, and optional custom shader (desert_track.gdshader)
    /// with safe StandardMaterial3D fallback.
    /// </summary>
    public partial class SurfaceTrailRibbon : Node3D
    {
        [Export] public int MaxMarks { get; set; } = 1024;
        [Export] public float MinStepDistance { get; set; } = 0.80f;
        [Export] public float MarkWidth { get; set; } = 0.26f;
        [Export] public float TrackLifetimeSeconds { get; set; } = 60.0f;
        [Export] public string TrackShaderPath { get; set; } = "res://Shaders/desert_track.gdshader";

        private sealed class PenChannel
        {
            public float HalfWidth;
            public Vector3 LastPos;
            public Vector3 LastNormal = Vector3.Up;
            public bool HasPoint;
            public float VCoord;
        }

        private struct Segment
        {
            public bool Active;
            public float BornTime;
            public Vector3 V0, V1, V2, V3;
            public Vector3 Normal;
            public Vector2 Uv0, Uv1, Uv2, Uv3;
            public float DirX, DirZ;
            public float Depth;
        }

        private readonly Dictionary<int, PenChannel> _channels = new();
        private Segment[] _segments;
        private int _nextIndex;
        private int _aliveCount;
        private float _elapsed;
        private float _refreshTimer;
        private bool _dirty;

        private MeshInstance3D _meshInstance;
        private ArrayMesh _mesh;
        private Material _material;

        private Vector3[] _verts;
        private Vector3[] _normals;
        private Vector2[] _uvs;
        private Color[] _colors;
        private int[] _indices;

        public int StampedCount { get; private set; }
        public int AliveCount => _aliveCount;

        public override void _Ready()
        {
            int max = Math.Max(32, MaxMarks);
            _segments = new Segment[max];
            _verts = new Vector3[max * 4];
            _normals = new Vector3[max * 4];
            _uvs = new Vector2[max * 4];
            _colors = new Color[max * 4];
            _indices = new int[max * 6];

            for (int i = 0; i < max; i++)
            {
                int v = i * 4;
                _indices[i * 6 + 0] = v + 0;
                _indices[i * 6 + 1] = v + 1;
                _indices[i * 6 + 2] = v + 2;
                _indices[i * 6 + 3] = v + 0;
                _indices[i * 6 + 4] = v + 2;
                _indices[i * 6 + 5] = v + 3;
                _normals[v + 0] = Vector3.Up;
                _normals[v + 1] = Vector3.Up;
                _normals[v + 2] = Vector3.Up;
                _normals[v + 3] = Vector3.Up;
            }

            _material = CreateTrackMaterial();
            _mesh = new ArrayMesh();
            _meshInstance = new MeshInstance3D
            {
                Name = "TrackRibbonMesh",
                Mesh = _mesh,
                MaterialOverride = _material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                ExtraCullMargin = 4096f
            };
            AddChild(_meshInstance);
        }

        private Material CreateTrackMaterial()
        {
            if (!string.IsNullOrEmpty(TrackShaderPath) && AssetLoader.ValidateResPath(TrackShaderPath, out string safePath)
                && ResourceLoader.Exists(safePath))
            {
                var shader = AssetLoader.Load<Shader>(safePath);
                if (shader != null)
                    return ProceduralMaterials.CreateTrack(shader);   // registered: the sun's direction follows the day
            }

            return new StandardMaterial3D
            {
                AlbedoColor = new Color(0.32f, 0.24f, 0.16f, 0.62f),
                VertexColorUseAsAlbedo = false,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.98f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
        }

        /// <summary>Backwards-compatible single-channel mark recording.</summary>
        public void Record(Vector3 worldPos, float yawRad)
        {
            RecordWheel(0, worldPos, Vector3.Up, 0.55f, MarkWidth * 0.5f);
        }

        /// <summary>Break a ribbon channel (when airborne, off-sand, or parked).</summary>
        public void LiftChannel(int channel)
        {
            if (_channels.TryGetValue(channel, out PenChannel ch))
                ch.HasPoint = false;
        }

        /// <summary>Record a ground-aligned wheel/footstep ribbon segment on a specific channel.</summary>
        public void RecordWheel(int channel, Vector3 worldContact, Vector3 groundNormal, float depth01, float halfWidth = -1f)
        {
            if (_segments == null) return;
            if (!_channels.TryGetValue(channel, out PenChannel pen))
            {
                pen = new PenChannel { HalfWidth = halfWidth > 0f ? halfWidth : MarkWidth * 0.5f };
                _channels[channel] = pen;
            }
            if (halfWidth > 0f) pen.HalfWidth = halfWidth;

            Vector3 n = groundNormal.LengthSquared() > 0.01f ? groundNormal.Normalized() : Vector3.Up;
            Vector3 p = worldContact + n * 0.018f;

            if (pen.HasPoint)
            {
                Vector3 deltaHoriz = p - pen.LastPos;
                deltaHoriz.Y = 0f;
                float dist = deltaHoriz.Length();
                if (dist < MinStepDistance) return;
                if (dist > 6.5f)
                {
                    pen.HasPoint = false;
                }
            }

            if (!pen.HasPoint)
            {
                pen.HasPoint = true;
                pen.LastPos = p;
                pen.LastNormal = n;
                pen.VCoord = 0f;
                return;
            }

            Vector3 a = pen.LastPos;
            Vector3 d = p - a;
            Vector3 na = (n + pen.LastNormal).Normalized();
            Vector3 f = d - na * d.Dot(na);
            float len = f.Length();
            if (len < 0.05f) return;

            f /= len;
            Vector3 r = na.Cross(f).Normalized();
            float hw = pen.HalfWidth;

            float v0 = pen.VCoord;
            float v1 = v0 + len;
            float off = Mathf.Floor(v0 / 16f) * 16f;
            pen.VCoord = v1;

            int idx = _nextIndex;
            _nextIndex = (_nextIndex + 1) % _segments.Length;

            _segments[idx] = new Segment
            {
                Active = true,
                BornTime = _elapsed,
                V0 = a - r * hw,
                V1 = a + r * hw,
                V2 = p + r * hw,
                V3 = p - r * hw,
                Normal = na,
                Uv0 = new Vector2(-1f, v0 - off),
                Uv1 = new Vector2(1f, v0 - off),
                Uv2 = new Vector2(1f, v1 - off),
                Uv3 = new Vector2(-1f, v1 - off),
                DirX = Mathf.Clamp(f.X * 0.5f + 0.5f, 0f, 1f),
                DirZ = Mathf.Clamp(f.Z * 0.5f + 0.5f, 0f, 1f),
                Depth = Mathf.Clamp(depth01, 0f, 1f)
            };

            pen.LastPos = p;
            pen.LastNormal = n;
            StampedCount++;
            _dirty = true;
        }

        public void AgeAll(float seconds)
        {
            if (_segments == null) return;
            for (int i = 0; i < _segments.Length; i++)
                if (_segments[i].Active) _segments[i].BornTime -= seconds;
            _refreshTimer = 0f;
            _dirty = true;
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _elapsed += dt;
            _refreshTimer -= dt;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = 0.25f;
                RefreshAges();
            }
            if (_dirty)
            {
                _dirty = false;
                RebuildMesh();
            }
        }

        private void RefreshAges()
        {
            if (_segments == null) return;
            int alive = 0;
            float life = Math.Max(1f, TrackLifetimeSeconds);
            for (int i = 0; i < _segments.Length; i++)
            {
                if (!_segments[i].Active) continue;
                float age = (_elapsed - _segments[i].BornTime) / life;
                if (age >= 1f)
                {
                    _segments[i].Active = false;
                    _dirty = true;
                }
                else
                {
                    alive++;
                }
            }
            if (alive > 0) _dirty = true;
            _aliveCount = alive;
        }

        // passed on purpose: Godot's binding makes empty ones itself and the collector can take them mid call
        private static readonly Godot.Collections.Array<Godot.Collections.Array> NoShapes = new();
        private static readonly Godot.Collections.Dictionary NoLods = new();

        private void RebuildMesh()
        {
            if (_mesh == null || _segments == null) return;
            float life = Math.Max(1f, TrackLifetimeSeconds);
            int alive = 0;

            for (int i = 0; i < _segments.Length; i++)
            {
                int v = i * 4;
                ref readonly Segment seg = ref _segments[i];
                if (!seg.Active)
                {
                    _verts[v + 0] = Vector3.Zero;
                    _verts[v + 1] = Vector3.Zero;
                    _verts[v + 2] = Vector3.Zero;
                    _verts[v + 3] = Vector3.Zero;
                    continue;
                }
                alive++;
                float age = Mathf.Clamp((_elapsed - seg.BornTime) / life, 0f, 1f);
                var col = new Color(seg.DirX, seg.DirZ, age, seg.Depth);

                _verts[v + 0] = seg.V0;
                _verts[v + 1] = seg.V1;
                _verts[v + 2] = seg.V2;
                _verts[v + 3] = seg.V3;

                _normals[v + 0] = seg.Normal;
                _normals[v + 1] = seg.Normal;
                _normals[v + 2] = seg.Normal;
                _normals[v + 3] = seg.Normal;

                _uvs[v + 0] = seg.Uv0;
                _uvs[v + 1] = seg.Uv1;
                _uvs[v + 2] = seg.Uv2;
                _uvs[v + 3] = seg.Uv3;

                _colors[v + 0] = col;
                _colors[v + 1] = col;
                _colors[v + 2] = col;
                _colors[v + 3] = col;
            }
            _aliveCount = alive;

            _mesh.ClearSurfaces();
            if (alive == 0) return;

            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _verts;
            arrays[(int)Mesh.ArrayType.Normal] = _normals;
            arrays[(int)Mesh.ArrayType.TexUV] = _uvs;
            arrays[(int)Mesh.ArrayType.Color] = _colors;
            arrays[(int)Mesh.ArrayType.Index] = _indices;
            _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoLods);
        }
    }
}
