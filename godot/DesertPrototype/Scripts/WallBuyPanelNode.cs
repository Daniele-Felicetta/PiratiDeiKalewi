#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

using ProcTheme = PryingEyes.Proc.Theme;
using ProcSide = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    /// <summary>A weapon on the wall: bought for points (free if found in a house), and ammunition for it from the
    /// same board when it is already carried.</summary>
    public partial class WallBuyPanelNode : Node3D
    {
        public string WeaponId = "smg_vesper9";
        public string DisplayName = "";
        public int Price;
        public bool FreeFind;
        public int AmmoPrice => Price <= 0 ? 150 : Math.Max(150, Price / 2);

        public static WallBuyPanelNode Place(Node3D parent, string weaponId, int price, Vector3 pos, Basis rot, Color tint, bool freeFind)
        {
            var def = DesertCatalog.FindWeaponDef(weaponId);
            string displayName = def?.name ?? weaponId;
            var node = new WallBuyPanelNode
            {
                Name = $"WallBuy_{weaponId}",
                Transform = new Transform3D(rot, pos),
                WeaponId = weaponId,
                DisplayName = displayName,
                Price = freeFind ? 0 : price,
                FreeFind = freeFind
            };
            parent.AddChild(node);

            var metal = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.22f, 0.26f), Metallic = 0.50f, Roughness = 0.28f };
            var trim = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.18f, 0.09f), Metallic = 0.95f, Roughness = 0.65f };
            var dark = new StandardMaterial3D { AlbedoColor = new Color(0.051f, 0.067f, 0.086f), Roughness = 0.9f };
            var chalk = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.76f, 0.82f), Roughness = 1f };
            var strip = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.02f, 0.03f, 0.04f), Roughness = 0.6f,
                EmissionEnabled = true, Emission = tint, EmissionEnergyMultiplier = 1.4f
            };

            void Box(Vector3 size, Vector3 at, Material m) => node.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = m
            });
            Box(new Vector3(1.32f, 0.86f, 0.06f), Vector3.Zero, metal);
            Box(new Vector3(1.38f, 0.92f, 0.02f), new Vector3(0f, 0f, -0.02f), trim);
            Box(new Vector3(1.26f, 0.80f, 0.012f), new Vector3(0f, 0f, 0.035f), dark);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                {
                    Box(new Vector3(0.133f, 0.006f, 0.002f), new Vector3(sx * 0.524f, sy * 0.36f, 0.042f), chalk);
                    Box(new Vector3(0.006f, 0.133f, 0.002f), new Vector3(sx * 0.59f, sy * 0.294f, 0.042f), chalk);
                }
            Box(new Vector3(0.035f, 0.80f, 0.02f), new Vector3(-0.70f, 0f, 0.04f), strip);

            node.HangWeapon(weaponId);

            node._glow = new OmniLight3D
            {
                Position = new Vector3(0f, 0.2f, 1.15f), LightColor = new Color(1f, 0.93f, 0.82f),
                LightEnergy = 1.1f, OmniRange = 4.2f
            };
            node.AddChild(node._glow);

            // the name, then what it costs and how good it is
            void Line(string words, float y, float size, Color colour) => node.AddChild(new Label3D
            {
                Text = words,
                Position = new Vector3(0f, y, 0.055f),
                FontSize = 48,
                PixelSize = size,
                Modulate = colour,
                OutlineSize = 6,
                Scale = Handedness.Mirror
            });
            int grade = Math.Clamp(def?.grade ?? 1, 1, 5);
            string cost = price > 0 && !freeFind ? $"{price} PUNTI" : freeFind ? "DA PRENDERE" : "MUNIZIONI";
            Line(displayName, -0.30f, 0.0018f, new Color(0.93f, 0.89f, 0.80f).Lerp(tint, 0.55f));
            Line($"{cost}  ·  GRADO {new[] { "I", "II", "III", "IV", "V" }[grade - 1]}", -0.385f, 0.0013f, tint);

            return node;
        }

        private OmniLight3D? _glow;
        private double _noticedUntil;

        /// <summary>Somebody is looking at the board from close by: its light beats for as long as they do.</summary>
        public void Notice() => _noticedUntil = Time.GetTicksMsec() / 1000.0 + 0.2;

        public override void _Process(double delta)
        {
            if (_glow == null) return;
            double now = Time.GetTicksMsec() / 1000.0;
            _glow.LightEnergy = now < _noticedUntil ? 2.4f + MathF.Sin((float)now * 3.2f) * 0.5f : 1.1f;
        }

        // the gun itself, flat against the board with the muzzle to its +X, fitted into 1.12 x 0.64 m (Unity's wall gun);
        // a small one is drawn up to twice its size, so a pistol can be told from across a room
        private void HangWeapon(string weaponId)
        {
            Node3D? gun = AssetLoader.InstantiateOrFallback($"res://assets/Models/Armi/{weaponId}.fbx", () => new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.1f, 0.7f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.2f, 0.22f), Metallic = 0.7f, Roughness = 0.4f }
            });
            if (gun == null) return;
            var hold = new Node3D { Name = "HungGun" };
            AddChild(hold);
            hold.AddChild(gun);

            var turn = new Basis(Vector3.Up, -Mathf.Pi / 2f);   // the imported models point down -Z
            hold.Basis = turn * Basis.FromScale(Handedness.Mirror);
            Aabb box = BoundsWithin(this, hold);
            float k = MathF.Min(2f, MathF.Min(1.12f / MathF.Max(0.05f, box.Size.X), 0.5f / MathF.Max(0.05f, box.Size.Y)));
            hold.Basis = turn * Basis.FromScale(Handedness.Mirror * k);
            hold.Position = new Vector3(0f, -0.01f, 0.13f) - BoundsWithin(this, hold).GetCenter();
            foreach (Node n in hold.FindChildren("*", "GeometryInstance3D", true, false))
                ((GeometryInstance3D)n).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        private static Aabb BoundsWithin(Node3D frame, Node3D what)
        {
            Aabb? all = null;
            var nodes = new List<Node> { what };
            nodes.AddRange(what.FindChildren("*", "MeshInstance3D", true, false));
            foreach (Node n in nodes)
            {
                if (n is not MeshInstance3D { Mesh: not null } m) continue;
                Transform3D t = m.Transform;
                for (Node p = m.GetParent(); p != frame && p is Node3D above; p = p.GetParent()) t = above.Transform * t;
                Aabb part = t * m.Mesh.GetAabb();
                all = all == null ? part : all.Value.Merge(part);
            }
            return all ?? new Aabb();
        }

        public string GetPrompt(bool playerOwnsWeapon, int playerScore)
        {
            if (playerOwnsWeapon)
            {
                int ammo = AmmoPrice;
                return playerScore >= ammo
                    ? $"{DisplayName.ToUpperInvariant()} — MUNIZIONI — {ammo} punti"
                    : $"{DisplayName.ToUpperInvariant()} — MUNIZIONI — {ammo} punti (ti mancano {ammo - playerScore})";
            }
            if (FreeFind) return $"{DisplayName.ToUpperInvariant()} — DA PRENDERE";
            return playerScore >= Price
                ? $"{DisplayName.ToUpperInvariant()} — {Price} punti"
                : $"{DisplayName.ToUpperInvariant()} — {Price} punti (ti mancano {Price - playerScore})";
        }

        public bool TryBuy(IDesertWorldServices? world, bool playerOwnsWeapon, out bool isAmmoRefill)
        {
            isAmmoRefill = playerOwnsWeapon;
            if (playerOwnsWeapon)
            {
                return world != null && world.TrySpendPoints(AmmoPrice);
            }
            if (FreeFind) return true;
            return world != null && world.TrySpendPoints(Price);
        }
    }
}
