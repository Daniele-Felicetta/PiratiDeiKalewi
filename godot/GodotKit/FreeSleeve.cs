using Godot;

namespace GodotKit
{
    /// <summary>
    /// The sleeve of a free hand, from a model that holds the sleeve's mesh (named *_manica) and the markers polso_s,
    /// gomito_s and spalla_s: skinned to a forearm and an upper arm like the sleeves of <see cref="ViewArm"/>, it bends at
    /// an elbow found from a shoulder (<see cref="Pose"/>). Its end at the wrist marker meets the cuff of the glove. A
    /// straight tube from the wrist to a fixed shoulder went where no arm goes and was seen from inside near the eye.
    /// </summary>
    public sealed partial class FreeSleeve : Node3D
    {
        private Skeleton3D _bones;
        private float _fore, _upperScale = 1f;

        /// <summary>Null when the model cannot be read or lacks the mesh or a marker.</summary>
        public static FreeSleeve Make(string path, string name)
        {
            Node3D model = AssetLoader.InstantiateOrFallback(path, () => null);
            if (model == null) return null;
            try
            {
                Vector3? Mark(string marker) => model.FindChild(marker, true, false) is Node3D n ? Within(model, n).Origin : null;
                Vector3? wrist = Mark("polso_s"), elbow = Mark("gomito_s"), shoulder = Mark("spalla_s");
                MeshInstance3D mesh = null;
                foreach (Node n in model.FindChildren("*_manica", "MeshInstance3D", true, false))
                {
                    mesh = (MeshInstance3D)n;
                    break;
                }
                if (wrist == null || elbow == null || shoulder == null || mesh?.Mesh == null) return null;
                float fore = wrist.Value.DistanceTo(elbow.Value), upper = elbow.Value.DistanceTo(shoulder.Value);
                if (fore < 0.05f || upper < 0.05f) return null;

                (ArrayMesh skinned, Skin skin) = ViewArm.SkinSleeve(mesh, Within(model, mesh), wrist.Value, elbow.Value, shoulder.Value);
                var sleeve = new FreeSleeve { Name = name, _fore = fore, _upperScale = ViewArm.UpperArm / upper, _bones = ViewArm.Skeleton(2) };
                sleeve.AddChild(sleeve._bones);
                sleeve._bones.AddChild(ViewArm.Skinned("Sleeve", skinned, skin, mesh.GetActiveMaterial(0)));
                return sleeve;
            }
            finally
            {
                model.Free();
            }
        }

        /// <summary>The arm from <paramref name="shoulder"/> to the glove's wrist at <paramref name="wrist"/> (both in the frame
        /// of this node's parent, which this node must not move), the elbow towards <paramref name="pole"/>. Past what an
        /// arm reaches the shoulder comes forward, as a shoulder blade does. Returns the elbow.</summary>
        public Vector3 Pose(Vector3 shoulder, Vector3 wrist, Vector3 pole)
        {
            Vector3 elbow = ViewArm.Elbow(ref shoulder, wrist, pole.Normalized(), ViewArm.UpperArm, _fore);
            ViewArm.PoseSleeve(_bones, shoulder, elbow, wrist, _upperScale);
            return elbow;
        }

        internal float Fore => _fore;

        /// <summary>How far the wrist can be from the shoulder with the elbow still a little bent.</summary>
        public float Reach => (ViewArm.UpperArm + _fore) * 0.97f;

        // the transform of a node as seen from the model's root, outside the tree
        private static Transform3D Within(Node3D root, Node3D node)
        {
            Transform3D t = Transform3D.Identity;
            for (Node at = node; at != null && at != root; at = at.GetParent())
                if (at is Node3D spatial) t = spatial.Transform * t;
            return t;
        }
    }
}
