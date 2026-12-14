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
    public readonly struct VehicleCheckpoint
    {
        public readonly string BikeId;
        public readonly Vector3 Position;
        public readonly float Yaw;

        public VehicleCheckpoint(string bikeId, Vector3 position, float yaw)
        {
            BikeId = bikeId;
            Position = position;
            Yaw = yaw;
        }
    }

    /// <summary>
    /// Interactive stone archway & iron gate placed inside Dungeon sites: two-step arming
    /// interaction warning that there is no exit until the floor-3 boss falls.
    /// </summary>
    public partial class DungeonGateNode : Node3D
    {
        public const float OpeningW = 3.6f;
        public const float ClearW = 5.4f;
        public const float ClearDepth = 3.2f;
        private const float ArmedForSeconds = 6f;

        /// <summary>Every standing gate, so that the objective can point at one.</summary>
        public const string Group = "dungeon_gates";

        public Site Site { get; private set; } = null!;
        public Vector3 OutPosition { get; private set; }
        public float OutYaw { get; private set; }

        private double _armedAt = -100.0;
        private Node3D? _barsGroup;
        private OmniLight3D? _gateLight;

        private bool Armed => (Time.GetTicksMsec() * 0.001) - _armedAt < ArmedForSeconds;

        public static DungeonGateNode Build(
            Node3D parent,
            Site site,
            Vector3 localPos,
            Vector3 inward,
            float wallH,
            float unitWorldY)
        {
            bool won = DesertMode.IsWon(site);
            float h = Math.Clamp(wallH - 0.2f, 2.8f, 4.2f);
            float w = OpeningW;

            var gate = new DungeonGateNode
            {
                Name = "CancelloDungeon",
                Position = localPos,
                Site = site
            };
            Vector3 look = new Vector3(-inward.X, 0f, -inward.Z);
            if (look.LengthSquared() < 1e-4f) look = Vector3.Forward;
            gate.Basis = Basis.LookingAt(look.Normalized(), Vector3.Up);
            parent.AddChild(gate);

            var stone = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.34f, 0.32f), Roughness = 0.88f };
            var stoneDark = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.21f, 0.22f), Roughness = 0.90f };
            var iron = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.18f), Metallic = 0.85f, Roughness = 0.42f };
            var darkVoid = new StandardMaterial3D { AlbedoColor = new Color(0.02f, 0.02f, 0.03f), Roughness = 0.95f };
            var sigilRed = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.95f, 0.22f, 0.12f),
                EmissionEnabled = true,
                Emission = new Color(0.95f, 0.22f, 0.12f),
                EmissionEnergyMultiplier = 1.6f
            };

            var body = new StaticBody3D { Name = "GateSolid" };
            gate.AddChild(body);

            void Part(Node3D host, string name, Vector3 pos, Vector3 sz, Material mat, bool solid)
            {
                host.AddChild(new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = sz }, Position = pos, MaterialOverride = mat });
                if (solid) body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz }, Position = pos });
            }

            float side = w * 0.5f + 0.35f;
            Part(gate, "JambL", new Vector3(-side, h * 0.5f, 0.45f), new Vector3(0.7f, h, 0.85f), stone, true);
            Part(gate, "JambR", new Vector3(side, h * 0.5f, 0.45f), new Vector3(0.7f, h, 0.85f), stone, true);
            Part(gate, "Lintel", new Vector3(0f, h - 0.3f, 0.47f), new Vector3(w + 1.5f, 0.6f, 0.9f), stone, true);
            Part(gate, "Sill", new Vector3(0f, 0.07f, 0.62f), new Vector3(w + 1.7f, 0.14f, 1.2f), stoneDark, true);

            if (!won)
            {
                float open = h - 0.6f;
                gate._barsGroup = new Node3D { Name = "GateBars" };
                gate.AddChild(gate._barsGroup);
                Part(gate._barsGroup, "Void", new Vector3(0f, open * 0.5f + 0.14f, 0.07f), new Vector3(w, open, 0.04f), darkVoid, false);
                for (int i = 0; i < 9; i++)
                {
                    float x = -w * 0.5f + (i + 0.5f) * w / 9f;
                    gate._barsGroup.AddChild(new MeshInstance3D
                    {
                        Name = $"Bar_{i}",
                        Mesh = new CylinderMesh { TopRadius = 0.038f, BottomRadius = 0.038f, Height = open, RadialSegments = 8 },
                        Position = new Vector3(x, open * 0.5f + 0.14f, 0.45f),
                        MaterialOverride = iron
                    });
                }
                Part(gate._barsGroup, "CrossTop", new Vector3(0f, open * 0.72f, 0.45f), new Vector3(w, 0.09f, 0.11f), iron, false);
                Part(gate._barsGroup, "CrossBot", new Vector3(0f, open * 0.28f, 0.45f), new Vector3(w, 0.09f, 0.11f), iron, false);
                Part(gate._barsGroup, "Sigil", new Vector3(0f, h - 0.3f, 0.945f), new Vector3(w * 0.8f, 0.07f, 0.03f), sigilRed, false);

                gate._gateLight = new OmniLight3D
                {
                    Name = "GateLight",
                    Position = new Vector3(0f, h * 0.55f, 1.0f),
                    LightColor = new Color(1f, 0.34f, 0.16f),
                    LightEnergy = 2.0f,
                    OmniRange = 9f
                }.Pooled();
                gate.AddChild(gate._gateLight);
            }

            Vector3 worldGate = new Vector3(localPos.X, unitWorldY, localPos.Z);
            gate.OutPosition = worldGate + inward.Normalized() * 2.4f + new Vector3(0f, 0.15f, 0f);
            gate.OutYaw = Mathf.Atan2(inward.X, inward.Z);
            return gate;
        }

        public string GetPrompt(DesertDungeonController? ctrl, bool isCoop, bool playerDeadOrDowned, bool playerRiding)
        {
            if (DesertMode.IsWon(Site))
                return "IL DUNGEON È STATO CONQUISTATO — il cancello è aperto e vuoto";
            if (ctrl != null && !ctrl.CanEnterDungeon(isCoop, playerDeadOrDowned, playerRiding, out string why))
                return "IL CANCELLO DEL DUNGEON — " + why;

            int branch = DesertMode.DungeonBranch(Site);
            var def = Rami.Tutti[branch];
            return Armed
                ? $"PREMI ANCORA PER ENTRARE — non si esce finché {def.bossTitolo} non è caduto"
                : $"IL CANCELLO DEL DUNGEON — {def.nome}: tre livelli, poi {def.bossTitolo}";
        }

        public bool TryUse(
            DesertDungeonController ctrl,
            bool isCoop,
            bool playerDeadOrDowned,
            bool playerRiding,
            IReadOnlyList<VehicleCheckpoint>? vehicles,
            out string feedbackToast)
        {
            feedbackToast = string.Empty;
            if (DesertMode.IsWon(Site))
            {
                feedbackToast = "Questo dungeon è già stato conquistato.";
                return false;
            }
            if (!ctrl.CanEnterDungeon(isCoop, playerDeadOrDowned, playerRiding, out string why))
            {
                feedbackToast = why;
                return false;
            }
            if (!Armed)
            {
                _armedAt = Time.GetTicksMsec() * 0.001;
                feedbackToast = "Una volta dentro non si esce finché il boss non è caduto. Premi ancora per entrare.";
                return false;
            }

            _armedAt = -100.0;
            return ctrl.EnterDungeon(Site, OutPosition, OutYaw, vehicles);
        }
    }
}
