using Godot;

namespace GodotKit
{
    /// <summary>A character model sitting down: what the other players see of a rider in split screen.</summary>
    public static class SeatedFigure
    {
        /// <summary>Height of the model's eyes above its origin.</summary>
        public const float EyeHeight = 1.58f;

        public static Node3D Attach(Node3D parent, string modelPath, Material fallback, uint layers, Vector3 at)
        {
            var root = new Node3D { Name = "SeatedFigure", Position = at };
            Node3D body = AssetLoader.InstantiateOrFallback(modelPath, () => new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.3f },
                Position = new Vector3(0f, 1.05f, 0f)
            }, fallback);
            body.Scale = Handedness.Mirror;
            // the models face +Z, the vehicles drive along -Z
            if (ResourceLoader.Exists(modelPath)) body.RotateY(Mathf.Pi);
            root.AddChild(body);
            parent.AddChild(root);
            HumanPose.For(body)?.Step(0f, false, 0f, 1f);
            RenderLayers.Set(root, layers);
            return root;
        }
    }
}
