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
}
