using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public readonly struct ScatterInstance
    {
        public readonly Transform3D Transform;
        public readonly Color Color;

        public ScatterInstance(Transform3D transform, Color color)
        {
            Transform = transform;
            Color = color;
        }
    }

    public readonly struct ScatterKeepClearDisk
    {
        public readonly Vector3 Center;
        public readonly float Radius;

        public ScatterKeepClearDisk(Vector3 center, float radius)
        {
            Center = center;
            Radius = MathF.Max(0.1f, radius);
        }
    }

    public readonly struct ScatterKeepClearStrip
    {
        public readonly string Key;
        public readonly Vector2 From;
        public readonly Vector2 To;
        public readonly float HalfWidth;

        public ScatterKeepClearStrip(string key, Vector3 from, Vector3 to, float halfWidth)
        {
            Key = key ?? string.Empty;
            From = new Vector2(from.X, from.Z);
            To = new Vector2(to.X, to.Z);
            HalfWidth = MathF.Max(0.1f, halfWidth);
        }
    }

    public sealed class ScatterBatchHandle
    {
        public MultiMeshInstance3D MeshInstance { get; }
        /// <summary>The same copies drawn with a simpler mesh (for far away), or null; cleared together with MeshInstance.</summary>
        public MultiMeshInstance3D FarInstance { get; }
        public StaticBody3D SolidBody { get; }
        public IReadOnlyList<Vector3> Positions => _positions;
        public IReadOnlyList<CollisionShape3D> Colliders => _colliders;

        private readonly Vector3[] _positions;
        private readonly CollisionShape3D[] _colliders;
        private readonly bool[] _cleared;

        internal ScatterBatchHandle(
            MultiMeshInstance3D meshInstance,
            MultiMeshInstance3D farInstance,
            StaticBody3D solidBody,
            Vector3[] positions,
            CollisionShape3D[] colliders)
        {
            MeshInstance = meshInstance;
            FarInstance = farInstance;
            SolidBody = solidBody;
            _positions = positions;
            _colliders = colliders;
            _cleared = new bool[positions.Length];
        }

        public int ClearInDisk(Vector3 center, float radius)
        {
            var mm = MeshInstance?.Multimesh;
            if (mm == null && SolidBody == null) return 0;

            float r2 = radius * radius;
            int removed = 0;
            for (int i = 0; i < _positions.Length; i++)
            {
                if (_cleared[i]) continue;
                float dx = _positions[i].X - center.X;
                float dz = _positions[i].Z - center.Z;
                if (dx * dx + dz * dz > r2) continue;

                HideInstance(mm, i);
                removed++;
            }
            return removed;
        }

        public int ClearInStrip(Vector2 from, Vector2 to, float halfWidth)
        {
            var mm = MeshInstance?.Multimesh;
            if (mm == null && SolidBody == null) return 0;

            float hw2 = halfWidth * halfWidth;
            int removed = 0;
            for (int i = 0; i < _positions.Length; i++)
            {
                if (_cleared[i]) continue;
                var p = new Vector2(_positions[i].X, _positions[i].Z);
                if (ScatterBatch.DistanceSqPointToSegment(p, from, to) > hw2) continue;

                HideInstance(mm, i);
                removed++;
            }
            return removed;
        }

        private void HideInstance(MultiMesh mm, int index)
        {
            _cleared[index] = true;
            if (mm != null)
            {
                var hidden = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), _positions[index]);
                mm.SetInstanceTransform(index, hidden);
                if (FarInstance != null && GodotObject.IsInstanceValid(FarInstance))
                    FarInstance.Multimesh?.SetInstanceTransform(index, hidden);
            }
            var col = _colliders[index];
            if (col != null && GodotObject.IsInstanceValid(col))
                col.Disabled = true;
        }
    }

    /// <summary>
    /// Reusable GPU-instanced prop batch built on Godot MultiMeshInstance3D (1 draw call per batch),
    /// with global keep-clear zones for roads, sites, camp clearings, and cathedral yards.
    /// </summary>
    public static class ScatterBatch
    {
        private static readonly List<ScatterKeepClearDisk> ClearDisks = new();
        private static readonly Dictionary<string, ScatterKeepClearStrip> ClearStrips = new(StringComparer.Ordinal);
        private static readonly List<ScatterBatchHandle> ActiveBatches = new();

        public static MultiMeshInstance3D Create(
            string name,
            Mesh mesh,
            Material material,
            IReadOnlyList<ScatterInstance> instances)
        {
            return CreateTracked(name, mesh, material, instances, null, 0f).MeshInstance;
        }

        public static ScatterBatchHandle CreateTracked(
            string name,
            Mesh mesh,
            Material material,
            IReadOnlyList<ScatterInstance> instances,
            Node3D colliderParent = null,
            float solidRadius = 0f,
            float solidHeight = 2.4f,
            bool registerKeepClear = true,
            Mesh farMesh = null)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = mesh,
                InstanceCount = instances.Count
            };
            // a simpler drawing of the same copies, which the caller shows far away (visibility ranges)
            MultiMesh far = farMesh == null ? null : new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = farMesh,
                InstanceCount = instances.Count
            };

            var positions = new Vector3[instances.Count];
            var colliders = new CollisionShape3D[instances.Count];
            StaticBody3D solidBody = null;
            CylinderShape3D sharedShape = null;

            if (colliderParent != null && solidRadius > 0.05f && instances.Count > 0)
            {
                solidBody = new StaticBody3D { Name = $"{name}_Colliders" };
                sharedShape = new CylinderShape3D
                {
                    Radius = solidRadius,
                    Height = MathF.Max(0.4f, solidHeight)
                };
                colliderParent.AddChild(solidBody);
            }

            for (int i = 0; i < instances.Count; i++)
            {
                Vector3 pos = instances[i].Transform.Origin;
                positions[i] = pos;

                bool cleared = IsKeptClear(pos);
                if (cleared)
                {
                    mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), pos));
                    far?.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), pos));
                }
                else
                {
                    mm.SetInstanceTransform(i, instances[i].Transform);
                    far?.SetInstanceTransform(i, instances[i].Transform);
                    if (solidBody != null && sharedShape != null)
                    {
                        float sx = instances[i].Transform.Basis.Scale.X;
                        if (MathF.Abs(sx - 1f) <= 0.05f) sx = 1f;
                        var cs = new CollisionShape3D
                        {
                            Shape = sharedShape,
                            Position = pos + new Vector3(0f, sharedShape.Height * 0.5f * sx, 0f),
                            Scale = new Vector3(sx, sx, sx)   // a bigger rock is also a taller one
                        };
                        solidBody.AddChild(cs);
                        colliders[i] = cs;
                    }
                }

                mm.SetInstanceColor(i, instances[i].Color);
                far?.SetInstanceColor(i, instances[i].Color);
            }

            var instance = new MultiMeshInstance3D
            {
                Name = name,
                Multimesh = mm,
                MaterialOverride = material
            };
            MultiMeshInstance3D farInstance = far == null ? null : new MultiMeshInstance3D
            {
                Name = name + "_Far",
                Multimesh = far,
                MaterialOverride = material
            };

            var handle = new ScatterBatchHandle(instance, farInstance, solidBody, positions, colliders);
            if (registerKeepClear)
            {
                PruneDeadBatches();
                ActiveBatches.Add(handle);
            }
            return handle;
        }

        public static ScatterBatchHandle CreateColliderBatch(
            string name,
            IReadOnlyList<ScatterInstance> instances,
            Node3D colliderParent,
            float solidRadius,
            float solidHeight = 2.4f,
            bool registerKeepClear = true)
        {
            if (colliderParent == null || solidRadius <= 0.05f || instances.Count == 0)
                return null;

            var positions = new Vector3[instances.Count];
            var colliders = new CollisionShape3D[instances.Count];
            var solidBody = new StaticBody3D { Name = $"{name}_Colliders" };
            var sharedShape = new CylinderShape3D
            {
                Radius = solidRadius,
                Height = MathF.Max(0.4f, solidHeight)
            };
            colliderParent.AddChild(solidBody);

            for (int i = 0; i < instances.Count; i++)
            {
                Vector3 pos = instances[i].Transform.Origin;
                positions[i] = pos;
                if (IsKeptClear(pos)) continue;
                float sx = instances[i].Transform.Basis.Scale.X;
                if (MathF.Abs(sx - 1f) <= 0.05f) sx = 1f;
                var cs = new CollisionShape3D
                {
                    Shape = sharedShape,
                    Position = pos + new Vector3(0f, sharedShape.Height * 0.5f * sx, 0f),
                    Scale = new Vector3(sx, sx, sx)
                };
                solidBody.AddChild(cs);
                colliders[i] = cs;
            }

            var handle = new ScatterBatchHandle(null, null, solidBody, positions, colliders);
            if (registerKeepClear)
            {
                PruneDeadBatches();
                ActiveBatches.Add(handle);
            }
            return handle;
        }

        public static void KeepSandClear(Vector3 worldPos, float radius)
        {
            if (radius <= 0.05f) return;
            var disk = new ScatterKeepClearDisk(worldPos, radius);
            ClearDisks.Add(disk);

            PruneDeadBatches();
            for (int i = 0; i < ActiveBatches.Count; i++)
                ActiveBatches[i].ClearInDisk(worldPos, disk.Radius);
        }

        public static void ClearStrip(string key, Vector3 from, Vector3 to, float halfWidth)
        {
            if (string.IsNullOrEmpty(key) || halfWidth <= 0.05f) return;
            var strip = new ScatterKeepClearStrip(key, from, to, halfWidth);
            ClearStrips[key] = strip;

            PruneDeadBatches();
            for (int i = 0; i < ActiveBatches.Count; i++)
                ActiveBatches[i].ClearInStrip(strip.From, strip.To, strip.HalfWidth);
        }

        public static void UnclearStrip(string key)
        {
            if (!string.IsNullOrEmpty(key))
                ClearStrips.Remove(key);
        }

        public static bool IsKeptClear(Vector3 worldPos, float reach = 0f)
        {
            for (int i = 0; i < ClearDisks.Count; i++)
            {
                var d = ClearDisks[i];
                float r = d.Radius + reach;
                float dx = worldPos.X - d.Center.X;
                float dz = worldPos.Z - d.Center.Z;
                if (dx * dx + dz * dz <= r * r)
                    return true;
            }

            var p = new Vector2(worldPos.X, worldPos.Z);
            foreach (var strip in ClearStrips.Values)
            {
                float hw = strip.HalfWidth + reach;
                if (DistanceSqPointToSegment(p, strip.From, strip.To) <= hw * hw)
                    return true;
            }

            return false;
        }

        public static void ClearAllKeepClearZones()
        {
            ClearDisks.Clear();
            ClearStrips.Clear();
            ActiveBatches.Clear();
        }

        internal static float DistanceSqPointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.LengthSquared();
            if (len2 < 1e-6f)
                return p.DistanceSquaredTo(a);
            float t = Math.Clamp((p - a).Dot(ab) / len2, 0f, 1f);
            Vector2 proj = a + ab * t;
            return p.DistanceSquaredTo(proj);
        }

        private static void PruneDeadBatches()
        {
            for (int i = ActiveBatches.Count - 1; i >= 0; i--)
            {
                var b = ActiveBatches[i];
                bool alive = b.MeshInstance != null
                    ? GodotObject.IsInstanceValid(b.MeshInstance)
                    : b.SolidBody != null && GodotObject.IsInstanceValid(b.SolidBody);
                if (!alive)
                    ActiveBatches.RemoveAt(i);
            }
        }
    }
}
