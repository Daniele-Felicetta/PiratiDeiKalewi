using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable box-projected room ReflectionProbe factory (Unity's RoomProbes.cs):
    /// gives marble, brass, glass and metallic weapons local interior reflections instead of reflecting the outdoor sky.
    /// </summary>
    public static class RoomProbeKit
    {
        public const string Group = "RoomProbes";

        public static ReflectionProbe SpawnRoomProbe(Node3D parent, Vector3 center, Vector3 size, bool interior = true, bool lightPicture = false)
        {
            if (parent == null || lightPicture) return null;
            var probe = new ReflectionProbe
            {
                Name = "RoomProbe",
                Position = center,
                Size = new Vector3(MathF.Max(3f, size.X + 0.6f), MathF.Max(2.6f, size.Y + 0.6f), MathF.Max(3f, size.Z + 0.6f)),
                BoxProjection = true,
                Interior = interior,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
                MaxDistance = 42f,
                Intensity = interior ? 0.85f : 0.7f,
                AmbientMode = ReflectionProbe.AmbientModeEnum.Disabled
            };
            probe.AddToGroup(Group);
            parent.AddChild(probe);
            return probe;
        }

        public static void RebakeAll(SceneTree tree)
        {
            if (tree == null) return;
            foreach (Node n in tree.GetNodesInGroup(Group))
                if (n is ReflectionProbe rp && GodotObject.IsInstanceValid(rp))
                    rp.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;
        }
    }
}
