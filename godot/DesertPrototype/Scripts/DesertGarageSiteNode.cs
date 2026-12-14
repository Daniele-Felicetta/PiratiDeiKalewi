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
    /// <summary>
    /// Open-air corrugated-tin shed beside the Cathedral stairs ("Garage di Bozzo Moto"):
    /// 10 bike bays per seat row, concrete slab, 5 under-roof night lamps + totem sign lamp,
    /// workbench props, and bay name boards.
    /// </summary>
    public partial class DesertGarageSiteNode : Node3D
    {
        private const float X0 = 30f;
        private const float Pitch = 2.0f;
        private const float RowZ0 = -9.0f;
        private const float RowPitch = 3.4f;
        private const int Bays = 10;
        private static readonly Color SignGold = new Color(0.95f, 0.78f, 0.38f);

        private readonly List<OmniLight3D> _lamps = new();
        private readonly List<MeshInstance3D> _bulbs = new();
        private readonly List<Label3D> _nameBoards = new();
        private Material _bulbOn = null!;
        private Material _bulbOff = null!;
        private IDesertAtmosphereState? _atmosphere;
        private int _rows = 1;
        private bool _lit;
        private float _tickTimer;

        public IReadOnlyList<Label3D> NameBoards => _nameBoards;
        public bool LampsOn => _lit;

        public static DesertGarageSiteNode Build(Node3D parent, int rows, IDesertAtmosphereState? atmosphere)
        {
            var node = new DesertGarageSiteNode
            {
                Name = "DesertGarageSite",
                _rows = Math.Clamp(rows, 1, 4),
                _atmosphere = atmosphere
            };
            parent.AddChild(node);
            node.BuildGeometry();
            node.RefreshNames(null);
            return node;
        }

        private void BuildGeometry()
        {
            float gy = DesertWorld.GroundY;
            float xa = X0 - 1.6f, xb = X0 + Pitch * (Bays - 1) + 1.6f;
            float zN = RowZ0 + 2.7f, zS = RowZ0 - RowPitch * (_rows - 1) - 2.7f;
            float cx = (xa + xb) * 0.5f, w = xb - xa, cz = (zN + zS) * 0.5f, d = zN - zS;

            var concrete = Lit(new Color(0.34f, 0.33f, 0.31f), 0f, 0.78f);
            var line = Lit(new Color(0.78f, 0.76f, 0.68f), 0f, 0.80f);
            var steel = Lit(new Color(0.11f, 0.11f, 0.12f), 0.55f, 0.55f);
            var rust = Lit(new Color(0.34f, 0.17f, 0.10f), 0.35f, 0.68f);
            var rustLight = Lit(new Color(0.42f, 0.24f, 0.14f), 0.30f, 0.70f);
            var wood = Lit(new Color(0.20f, 0.13f, 0.08f), 0f, 0.82f);
            var board = Lit(new Color(0.07f, 0.06f, 0.055f), 0.2f, 0.60f);
            var rubber = Lit(new Color(0.03f, 0.03f, 0.032f), 0f, 0.88f);
            _bulbOn = Glow(new Color(1f, 0.86f, 0.55f), 2.4f);
            _bulbOff = Glow(new Color(1f, 0.86f, 0.55f), 0.15f);

            var solid = new StaticBody3D { Name = "GarageSolid" };
            AddChild(solid);

            Box("Slab", new Vector3(cx, gy + 0.012f, cz), new Vector3(w, 0.05f, d), concrete);
            Box("NorthCurb", new Vector3(cx, gy + 0.03f, zN - 0.05f), new Vector3(w, 0.07f, 0.1f), line);
            for (int r = 0; r < _rows; r++)
            {
                float zr = RowZ0 - RowPitch * r;
                for (int k = 0; k <= Bays; k++)
                {
                    float x = X0 + Pitch * (k - 0.5f);
                    Box($"BayLine_{r}_{k}", new Vector3(x, gy + 0.04f, zr), new Vector3(0.07f, 0.012f, 2.9f), line);
                }
            }

            const float hN = 3.4f, hS = 2.65f;
            for (int k = 0; k <= Bays; k += 2)
            {
                float x = X0 + Pitch * (k - 0.5f);
                Box($"PostN_{k}", new Vector3(x, gy + hN * 0.5f, zN - 0.12f), new Vector3(0.16f, hN, 0.16f), steel, solid);
                Box($"PostS_{k}", new Vector3(x, gy + hS * 0.5f, zS + 0.12f), new Vector3(0.16f, hS, 0.16f), steel, solid);
            }

            float slope = Mathf.Atan2(hN - hS, d);
            float len = MathF.Sqrt(d * d + (hN - hS) * (hN - hS)) + 0.9f;
            var tilt = Basis.FromEuler(new Vector3(-slope, 0f, 0f));
            var roofC = new Vector3(cx, gy + (hN + hS) * 0.5f + 0.08f, cz);
            BoxRot("TinRoof", roofC, new Vector3(w + 0.9f, 0.07f, len), tilt, rust);
            for (int i = 0; i < (int)(w / 0.55f); i++)
            {
                float x = xa - 0.35f + i * 0.55f;
                BoxRot($"RoofRib_{i}", roofC + new Vector3(x - cx, 0.06f, 0f), new Vector3(0.09f, 0.05f, len), tilt, rustLight);
            }

            Box("Fascia", new Vector3(cx, gy + hN - 0.22f, zN + 0.34f), new Vector3(w + 0.9f, 0.55f, 0.1f), board);
            AddChild(new Label3D
            {
                Name = "GarageSign",
                Text = "GARAGE  ·  BOZZO MOTO",
                Position = new Vector3(cx, gy + hN - 0.22f, zN + 0.405f),
                FontSize = 64,
                PixelSize = 0.0055f,
                Modulate = SignGold,
                Scale = Handedness.Mirror
            });

            // 5 under-roof night lamps
            for (int i = 0; i < 5; i++)
            {
                float x = Mathf.Lerp(xa + 2f, xb - 2f, i / 4f);
                float y = gy + Mathf.Lerp(hN, hS, 0.5f) - 0.5f;
                Box($"LampStem_{i}", new Vector3(x, y + 0.34f, cz), new Vector3(0.025f, 0.55f, 0.025f), steel);
                Cyl($"LampShade_{i}", new Vector3(x, y + 0.04f, cz), 0.17f, 0.12f, steel);
                var bulb = new MeshInstance3D
                {
                    Name = $"Bulb_{i}",
                    Mesh = new SphereMesh { Radius = 0.065f, Height = 0.13f },
                    Position = new Vector3(x, y - 0.04f, cz),
                    MaterialOverride = _bulbOff
                };
                AddChild(bulb);
                _bulbs.Add(bulb);

                var light = new OmniLight3D
                {
                    Name = $"LampLight_{i}",
                    Position = new Vector3(x, y - 0.25f, cz),
                    LightColor = new Color(1f, 0.82f, 0.55f),
                    LightEnergy = 2.6f,
                    OmniRange = 13f,
                    OmniAttenuation = 2f,
                    Visible = false
                };
                AddChild(light);
                _lamps.Add(light);
            }

            // West totem sign + 1 night lamp
            float tx = xa - 1.2f, tz = RowZ0 + 1.4f;
            Box("TotemPost", new Vector3(tx, gy + 2.2f, tz), new Vector3(0.22f, 4.4f, 0.22f), steel, solid);
            Box("TotemSign", new Vector3(tx, gy + 3.45f, tz), new Vector3(0.30f, 1.7f, 1.45f), board);
            AddChild(new Label3D { Text = "GARAGE\nBozzo\nMoto", Position = new Vector3(tx - 0.16f, gy + 3.45f, tz), Rotation = new Vector3(0f, -Mathf.Pi * 0.5f, 0f), FontSize = 48, PixelSize = 0.005f, Modulate = SignGold, Scale = Handedness.Mirror });
            AddChild(new Label3D { Text = "GARAGE\nBozzo\nMoto", Position = new Vector3(tx + 0.16f, gy + 3.45f, tz), Rotation = new Vector3(0f, Mathf.Pi * 0.5f, 0f), FontSize = 48, PixelSize = 0.005f, Modulate = SignGold, Scale = Handedness.Mirror });

            var tBulb = new MeshInstance3D { Name = "TotemBulb", Mesh = new SphereMesh { Radius = 0.10f, Height = 0.20f }, Position = new Vector3(tx, gy + 4.5f, tz), MaterialOverride = _bulbOff };
            AddChild(tBulb);
            _bulbs.Add(tBulb);
            var tLight = new OmniLight3D { Name = "TotemLight", Position = new Vector3(tx, gy + 4.3f, tz), LightColor = new Color(1f, 0.82f, 0.55f), LightEnergy = 2.2f, OmniRange = 11f, OmniAttenuation = 2f, Visible = false };
            AddChild(tLight);
            _lamps.Add(tLight);

            // 10 bay name boards facing south
            for (int k = 0; k < Bays; k++)
            {
                float x = X0 + Pitch * k;
                float z = RowZ0 + 1.85f;
                Box($"BayPost_{k}", new Vector3(x, gy + 0.805f, z), new Vector3(0.06f, 1.61f, 0.06f), steel);
                Box($"BayBoard_{k}", new Vector3(x, gy + 1.78f, z), new Vector3(0.92f, 0.34f, 0.04f), board);
                var lbl = new Label3D
                {
                    Name = $"BayName_{k + 1}",
                    Text = "libera",
                    Position = new Vector3(x, gy + 1.78f, z - 0.03f),
                    Rotation = new Vector3(0f, Mathf.Pi, 0f),
                    FontSize = 36,
                    PixelSize = 0.0045f,
                    Modulate = new Color(SignGold.R, SignGold.G, SignGold.B, 0.28f),
                    Scale = Handedness.Mirror
                };
                AddChild(lbl);
                _nameBoards.Add(lbl);
            }

            // Workbench + vise + toolbox + barrels + tire stack + jerrycans
            float bx = xb + 1.5f, bz = RowZ0 + 0.4f;
            Box("Workbench", new Vector3(bx, gy + 0.46f, bz), new Vector3(2.4f, 0.1f, 0.9f), wood, solid);
            foreach (float lx in new[] { -1.05f, 1.05f })
                foreach (float lz in new[] { -0.35f, 0.35f })
                    Box("BenchLeg", new Vector3(bx + lx, gy + 0.22f, bz + lz), new Vector3(0.07f, 0.44f, 0.07f), steel);
            Box("Vise", new Vector3(bx - 0.8f, gy + 0.6f, bz), new Vector3(0.18f, 0.18f, 0.22f), steel);
            Box("Toolbox", new Vector3(bx + 0.5f, gy + 0.62f, bz + 0.12f), new Vector3(0.5f, 0.2f, 0.24f), Lit(new Color(0.5f, 0.07f, 0.05f), 0.2f, 0.6f));
            Box("Shelf", new Vector3(bx, gy + 1.5f, bz + 0.4f), new Vector3(2.4f, 0.05f, 0.3f), wood);
            Box("BackWall", new Vector3(bx, gy + 1.1f, bz + 0.58f), new Vector3(2.5f, 2.2f, 0.06f), wood, solid);

            var barrelMats = new[] { Lit(new Color(0.5f, 0.07f, 0.05f), 0.3f, 0.6f), Lit(new Color(0.10f, 0.20f, 0.38f), 0.3f, 0.6f), rust };
            for (int i = 0; i < 3; i++)
                Cyl($"Barrel_{i}", new Vector3(bx + 2.1f, gy + 0.46f, bz - 0.5f + i * 0.62f), 0.28f, 0.92f, barrelMats[i], solid);
            for (int i = 0; i < 4; i++)
                Cyl($"Tire_{i}", new Vector3(xa - 0.4f, gy + 0.09f + i * 0.17f, RowZ0 + 0.9f), 0.31f, 0.17f, rubber);
            var jerry = Lit(new Color(0.18f, 0.28f, 0.12f), 0.15f, 0.65f);
            Box("Jerrycan1", new Vector3(bx - 1.0f, gy + 0.14f, bz - 0.7f), new Vector3(0.32f, 0.5f, 0.17f), jerry);
            Box("Jerrycan2", new Vector3(bx - 0.6f, gy + 0.14f, bz - 0.74f), new Vector3(0.32f, 0.5f, 0.17f), jerry);
        }

        public void RefreshNames(IReadOnlyList<string>? ownedBikeNames)
        {
            for (int k = 0; k < _nameBoards.Count; k++)
            {
                bool has = ownedBikeNames != null && k < ownedBikeNames.Count;
                _nameBoards[k].Text = has ? ownedBikeNames![k].ToUpperInvariant() : (k == 0 ? "RUGGINE" : "libera");
                bool litName = has || k == 0;
                _nameBoards[k].Modulate = litName ? SignGold : new Color(SignGold.R, SignGold.G, SignGold.B, 0.22f);
            }
        }

        public override void _Process(double delta)
        {
            _tickTimer -= (float)delta;
            if (_tickTimer > 0f) return;
            _tickTimer = 0.5f;

            bool dark = _atmosphere != null && _atmosphere.Night > 0.28f;
            if (dark == _lit) return;
            _lit = dark;
            for (int i = 0; i < _lamps.Count; i++)
                _lamps[i].Visible = dark;
            for (int i = 0; i < _bulbs.Count; i++)
                _bulbs[i].MaterialOverride = dark ? _bulbOn : _bulbOff;
        }

        private static Material Lit(Color c, float metallic, float roughness) => new StandardMaterial3D { AlbedoColor = c, Metallic = metallic, Roughness = roughness };
        private static Material Glow(Color c, float k) => new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.05f, 0.05f), EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = k };

        private void Box(string name, Vector3 pos, Vector3 size, Material mat, StaticBody3D? solid = null)
        {
            AddChild(new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = mat });
            solid?.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = pos });
        }

        private void BoxRot(string name, Vector3 pos, Vector3 size, Basis rot, Material mat)
        {
            AddChild(new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size }, Transform = new Transform3D(rot, pos), MaterialOverride = mat });
        }

        private void Cyl(string name, Vector3 pos, float r, float h, Material mat, StaticBody3D? solid = null)
        {
            AddChild(new MeshInstance3D { Name = name, Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = h, RadialSegments = 12 }, Position = pos, MaterialOverride = mat });
            solid?.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = r, Height = h }, Position = pos });
        }
    }
}
