#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using Production.Economy;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    public partial class AltareNode : Node3D
    {
        public const int Price = 3000;
        public int Uses { get; private set; }
        private OmniLight3D _glow = null!;
        private float _flare;

        public static AltareNode Place(Node3D parent, Vector3 pos)
        {
            var altar = new AltareNode { Name = "Altare", Position = pos };
            parent.AddChild(altar);

            var stoneDark = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.23f, 0.25f), Roughness = 0.88f };
            var gold = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.74f, 0.26f), EmissionEnabled = true, Emission = new Color(1f, 0.74f, 0.26f), EmissionEnergyMultiplier = 2.6f };
            var iron = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.22f, 0.24f), Metallic = 0.8f, Roughness = 0.45f };

            if (Edition.Pirate) altar.AddChild(DesertPirateProps.Anvil());
            else
            {
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.5f, 0.18f, 0.9f) }, Position = new Vector3(0f, 0.09f, 0f), MaterialOverride = stoneDark });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.26f, 0.62f, 0.68f) }, Position = new Vector3(0f, 0.49f, 0f), MaterialOverride = stoneDark });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.5f, 0.12f, 0.9f) }, Position = new Vector3(0f, 0.86f, 0f), MaterialOverride = stoneDark });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.008f, 0.66f) }, Position = new Vector3(0f, 0.924f, 0f), MaterialOverride = gold });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.40f, 0.008f, 0.06f) }, Position = new Vector3(0f, 0.924f, 0.12f), MaterialOverride = gold });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.10f, 0.10f) }, Position = new Vector3(0.44f, 0.97f, 0f), MaterialOverride = iron });
            }

            var sb = new StaticBody3D();
            sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.5f, 0.95f, 0.9f) }, Position = new Vector3(0f, 0.475f, 0f) });
            altar.AddChild(sb);

            altar._glow = new OmniLight3D { Position = new Vector3(0f, 2.1f, 0f), LightColor = new Color(1f, 0.82f, 0.40f), LightEnergy = 1.5f, OmniRange = 7.5f, OmniAttenuation = 2f }.Pooled();
            altar.AddChild(altar._glow);
            return altar;
        }

        public string GetPrompt(string weaponName, bool alreadyUpgraded, int playerScore)
        {
            if (alreadyUpgraded) return Edition.T("L'ARMA IN MANO È GIÀ CONSACRATA");
            return playerScore >= Price
                ? Edition.F($"CONSACRAZIONE — {weaponName}: danno x1.7, caricatore x1.5 — {Price} punti")
                : Edition.F($"CONSACRAZIONE — {weaponName} — {Price} punti (ti mancano {Price - playerScore})");
        }

        public bool TryConsecrate(IDesertWorldServices world, bool alreadyUpgraded)
        {
            if (alreadyUpgraded || !world.TrySpendPoints(Price)) return false;
            Uses++;
            _flare = 1f;
            return true;
        }

        public override void _Process(double delta)
        {
            if (_flare > 0f)
            {
                _flare = MathF.Max(0f, _flare - (float)delta / 2.2f);
                _glow.LightEnergy = Mathf.Lerp(1.5f, 5.0f, _flare);
            }
        }
    }
}
