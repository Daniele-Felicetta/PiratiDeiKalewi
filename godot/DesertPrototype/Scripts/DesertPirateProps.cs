using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using Sculpt = DesertPrototype.DesertCreatureModels.MeshSculpt;

namespace DesertPrototype
{
    /// <summary>Pirati dei Kalewi's furniture where the churches had theirs: cargo for the pews, a lantern on a barrel for
    /// the candelabrum, a sea chest for the kneeler, a cannon for the statue; the island's own pieces are in
    /// DesertPirateProps.Island.cs. Like the models they replace they face -Z.</summary>
    public static partial class DesertPirateProps
    {
        private static StandardMaterial3D _oak, _walnut, _iron, _brass, _glass, _flame;
        private static readonly Dictionary<(float, float), ArrayMesh> Barrels = new();
        private static readonly Dictionary<float, ArrayMesh> Crates = new();

        /// <summary>This edition's piece for a church model, or null to keep the model.</summary>
        public static Node3D For(string path) => !PryingEyes.Edition.Pirate ? null : path.GetFile().GetBaseName() switch
        {
            "chi_panca" => Cargo(),
            "chi_candelabro" => LanternBarrel(),
            "chi_inginocchiatoio" => SeaChest(),
            "chi_statua" => Cannon(),
            "chi_altare" => CaptainsTable(),
            "chi_pala" => GalleonPainting(),
            "chi_ceri" => BottleCandles(),
            "chi_fonte" => RumButt(),
            "chi_confessionale" => CommonChest(),
            "chi_lampadario" => WheelChandelier(),
            "chi_organo" => ShantyStage(),
            "chi_pulpito" => Helm(),
            "chi_sarcofago" => StrongRoom(),
            "chi_stallo" => Cargo(),
            "chi_occhio" => WallWheel(),
            _ => null
        };

        private static readonly HashSet<ulong> Trimmed = new();

        /// <summary>The censer flamethrower's stock ends in a cross: its two arms are cut off the loaded mesh, once, which
        /// every copy shares. The arms are the triangles of the crossbar that reach out of the upright (modelli/armi/
        /// armi_speciali.py, tu_turibolo: y is along the gun, the stock behind, z is up).</summary>
        public static void TrimCross(MeshInstance3D body)
        {
            if (body.Mesh is not ArrayMesh mesh || !Trimmed.Add(mesh.GetInstanceId())) return;
            var surfaces = new List<(Godot.Collections.Array Arrays, Material Material)>();
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array arrays = mesh.SurfaceGetArrays(s);
                Vector3[] points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int[] index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                var kept = new List<int>(index.Length);
                for (int i = 0; i + 2 < index.Length; i += 3)
                {
                    bool inBar = true, outside = false;
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 p = points[index[i + k]];
                        inBar &= p.Y < -0.12f && p.Z > 0.095f;
                        outside |= MathF.Abs(p.X) > 0.0135f;
                    }
                    if (inBar && outside) continue;
                    kept.Add(index[i]);
                    kept.Add(index[i + 1]);
                    kept.Add(index[i + 2]);
                }
                arrays[(int)Mesh.ArrayType.Index] = kept.ToArray();
                surfaces.Add((arrays, mesh.SurfaceGetMaterial(s)));
            }
            mesh.ClearSurfaces();
            mesh.ShadowMesh = null;
            foreach (var (arrays, material) in surfaces)
            {
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            }
        }

        private static StandardMaterial3D Surface(string name, Color tint, float roughness, float metallic, float tiles)
        {
            var m = new StandardMaterial3D
            {
                AlbedoColor = tint, Roughness = roughness, Metallic = metallic, Uv1Triplanar = true, Uv1Scale = Vector3.One * tiles,
                AlbedoTexture = AssetLoader.LoadTextureOrNull($"res://assets/Textures/Hotel/{name}_base.png")
            };
            var normal = AssetLoader.LoadTextureOrNull($"res://assets/Textures/Hotel/{name}_normal.png");
            if (normal != null) { m.NormalEnabled = true; m.NormalTexture = normal; }
            return m;
        }

        private static void Materials()
        {
            if (_oak != null) return;
            _oak = Surface("quercia_portale", new Color(1.5f, 1.3f, 1.05f), 0.72f, 0f, 1.1f);
            _walnut = Surface("noce", new Color(1.1f, 0.85f, 0.7f), 0.55f, 0f, 1.2f);
            _iron = Surface("acciaio", new Color(0.24f, 0.23f, 0.23f), 0.46f, 0.82f, 2f);
            _brass = Surface("ottone", Colors.White, 0.38f, 0.9f, 2f);
            _glass = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.74f, 0.36f, 0.35f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f,
                EmissionEnabled = true, Emission = new Color(1f, 0.55f, 0.18f), EmissionEnergyMultiplier = 0.5f
            };
            // named like the models' flames: where the rooms put a lamp out, they find and hide them
            _flame = new StandardMaterial3D
            {
                ResourceName = "A_fiamma",
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.72f, 0.3f),
                EmissionEnabled = true, Emission = new Color(1f, 0.6f, 0.2f), EmissionEnergyMultiplier = 3f
            };
        }

        private static void Put(Node3D parent, Mesh mesh, Vector3 at, float yaw = 0f, float roll = 0f, float pitch = 0f) =>
            parent.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                Transform = new Transform3D(Basis.FromEuler(new Vector3(Mathf.DegToRad(pitch), Mathf.DegToRad(yaw), Mathf.DegToRad(roll))), at)
            });

        /// <summary>A barrel standing on its end, its hoops on.</summary>
        private static ArrayMesh Barrel(float radius, float height)
        {
            if (Barrels.TryGetValue((radius, height), out ArrayMesh have)) return have;
            float At(float t) => radius * (0.82f + 0.18f * MathF.Sin(MathF.PI * t));
            var m = new Sculpt();
            var side = new List<Vector2> { new(0.001f, 0f) };
            for (int i = 0; i <= 10; i++) side.Add(new Vector2(At(i / 10f), height * i / 10f));
            side.Add(new Vector2(At(1f) - 0.025f, height));
            side.Add(new Vector2(At(1f) - 0.025f, height - 0.02f));
            side.Add(new Vector2(0.001f, height - 0.02f));
            m.Turn(_oak, Vector3.Zero, 20, side.ToArray());
            foreach (float t in new[] { 0.07f, 0.28f, 0.72f, 0.93f })
                m.Turn(_iron, Vector3.Zero, 20, new Vector2(At(t - 0.03f) + 0.002f, height * (t - 0.03f)), new Vector2(At(t) + 0.012f, height * t),
                    new Vector2(At(t + 0.03f) + 0.002f, height * (t + 0.03f)));
            return Barrels[(radius, height)] = m.Build();
        }

        /// <summary>A nailed crate, standing on y = 0.</summary>
        private static ArrayMesh Crate(float size)
        {
            if (Crates.TryGetValue(size, out ArrayMesh have)) return have;
            var m = new Sculpt();
            float h = size * 0.5f, beam = size * 0.11f, e = h - beam * 0.42f;
            m.Box(_oak, new Vector3(0f, h, 0f), new Vector3(size - beam * 0.5f, size - beam * 0.5f, size - beam * 0.5f));
            foreach (float a in new[] { -e, e })
                foreach (float b in new[] { -e, e })
                {
                    m.Box(_walnut, new Vector3(0f, h + a, b), new Vector3(size, beam, beam));
                    m.Box(_walnut, new Vector3(a, h, b), new Vector3(beam, size, beam));
                    m.Box(_walnut, new Vector3(a, h + b, 0f), new Vector3(beam, beam, size));
                }
            float face = h - beam * 0.2f;
            foreach (float s in new[] { -1f, 1f })
            {
                m.Beam(_walnut, new Vector3(-e, beam, s * face), new Vector3(e, size - beam, s * face), beam * 0.8f, beam * 0.5f);
                m.Beam(_walnut, new Vector3(s * face, beam, e), new Vector3(s * face, size - beam, -e), beam * 0.5f, beam * 0.8f);
            }
            return Crates[size] = m.Build();
        }

        /// <summary>The barrel the cambusa's bottles are shown on.</summary>
        public static Node3D StandBarrel()
        {
            Materials();
            var root = new Node3D();
            Put(root, Barrel(0.29f, 0.92f), Vector3.Zero);
            return root;
        }

        /// <summary>A corked bottle of rum of the perk's colour, its bottom just under the origin.</summary>
        public static Node3D Bottle(Color tint)
        {
            Materials();
            var glass = new StandardMaterial3D
            {
                AlbedoColor = new Color(tint.R, tint.G, tint.B, 0.55f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.06f,
                Metallic = 0.2f, EmissionEnabled = true, Emission = tint, EmissionEnergyMultiplier = 0.35f
            };
            var liquor = new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.2f, EmissionEnabled = true, Emission = tint, EmissionEnergyMultiplier = 2.2f };
            var paper = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.76f, 0.56f), Roughness = 0.9f };
            var cork = new StandardMaterial3D { AlbedoColor = new Color(0.52f, 0.34f, 0.18f), Roughness = 0.95f };
            var m = new Sculpt();
            var foot = new Vector3(0f, -0.036f, 0f);
            m.Turn(liquor, foot, 18, new Vector2(0.001f, 0.012f), new Vector2(0.056f, 0.012f), new Vector2(0.056f, 0.12f), new Vector2(0.001f, 0.12f));
            m.Turn(glass, foot, 18, new Vector2(0.001f, 0f), new Vector2(0.060f, 0f), new Vector2(0.067f, 0.012f), new Vector2(0.067f, 0.17f),
                new Vector2(0.050f, 0.205f), new Vector2(0.024f, 0.232f), new Vector2(0.022f, 0.30f), new Vector2(0.028f, 0.305f), new Vector2(0.028f, 0.32f));
            m.Turn(paper, foot, 18, new Vector2(0.0685f, 0.055f), new Vector2(0.0685f, 0.125f));
            m.Turn(cork, foot, 12, new Vector2(0.001f, 0.32f), new Vector2(0.021f, 0.315f), new Vector2(0.019f, 0.355f), new Vector2(0.001f, 0.358f));
            var root = new Node3D { Name = "Book" };
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        /// <summary>The ship's anvil where the dungeons' altar stood: an anvil on a block, a blade in the making and the
        /// hammer, within the same 1.5 x 0.9 m.</summary>
        public static Node3D Anvil()
        {
            Materials();
            var hot = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.55f, 0.16f), EmissionEnabled = true, Emission = new Color(1f, 0.42f, 0.08f), EmissionEnergyMultiplier = 2.6f
            };
            var root = new Node3D();
            var m = new Sculpt();
            m.Box(_walnut, new Vector3(0f, 0.06f, 0f), new Vector3(1.5f, 0.12f, 0.9f));
            m.Turn(_oak, new Vector3(-0.12f, 0.12f, 0f), 18, new Vector2(0.001f, 0f), new Vector2(0.33f, 0f), new Vector2(0.30f, 0.40f), new Vector2(0.001f, 0.40f));
            foreach (float y in new[] { 0.19f, 0.43f })
                m.Turn(_iron, new Vector3(-0.12f, y, 0f), 18, new Vector2(0.318f, -0.025f), new Vector2(0.334f, 0f), new Vector2(0.318f, 0.025f));
            m.Box(_iron, new Vector3(-0.12f, 0.56f, 0f), new Vector3(0.42f, 0.08f, 0.28f));
            m.Box(_iron, new Vector3(-0.12f, 0.66f, 0f), new Vector3(0.22f, 0.14f, 0.18f));
            m.Box(_iron, new Vector3(-0.10f, 0.795f, 0f), new Vector3(0.56f, 0.13f, 0.24f));
            for (int i = 0; i < 6; i++)   // the horn
            {
                float t = i / 6f, w = 0.19f * (1f - t * 0.85f), h = 0.12f * (1f - t * 0.8f);
                m.Box(_iron, new Vector3(0.20f + i * 0.05f, 0.86f - h * 0.5f - 0.01f, 0f), new Vector3(0.055f, h, w));
            }
            m.Box(hot, new Vector3(-0.04f, 0.872f, 0.02f), new Vector3(0.62f, 0.018f, 0.05f));
            m.Box(_walnut, new Vector3(-0.44f, 0.875f, 0.02f), new Vector3(0.20f, 0.032f, 0.04f));
            m.Beam(_oak, new Vector3(0.26f, 0.14f, 0.28f), new Vector3(0.48f, 0.62f, 0.16f), 0.045f, 0.045f);
            m.Box(_iron, new Vector3(0.50f, 0.66f, 0.15f), new Vector3(0.18f, 0.10f, 0.10f));
            Put(root, m.Build(), Vector3.Zero);
            Put(root, Barrel(0.17f, 0.50f), new Vector3(0.55f, 0.12f, -0.22f));
            return root;
        }

        internal static Node3D Cargo()
        {
            Materials();
            var root = new Node3D();
            Put(root, Crate(0.74f), new Vector3(-0.90f, 0f, 0.02f), 5f);
            Put(root, Crate(0.62f), new Vector3(-0.16f, 0f, -0.01f), -8f);
            Put(root, Crate(0.38f), new Vector3(-0.20f, 0.62f, 0.03f), 23f);
            Put(root, Barrel(0.29f, 0.92f), new Vector3(0.50f, 0f, -0.02f), 12f);
            Put(root, Barrel(0.25f, 0.76f), new Vector3(1.04f, 0f, 0.08f), 70f);
            return root;
        }

        internal static Node3D LanternBarrel()
        {
            Materials();
            var root = new Node3D();
            Put(root, Barrel(0.27f, 0.90f), Vector3.Zero);
            var m = new Sculpt();
            var foot = new Vector3(0.03f, 0.885f, -0.02f);
            m.Turn(_brass, foot, 16, new Vector2(0.001f, 0f), new Vector2(0.105f, 0f), new Vector2(0.115f, 0.03f), new Vector2(0.085f, 0.05f));
            m.Turn(_glass, foot, 16, new Vector2(0.078f, 0.05f), new Vector2(0.09f, 0.16f), new Vector2(0.078f, 0.27f));
            m.Turn(_flame, foot, 10, new Vector2(0.004f, 0.07f), new Vector2(0.026f, 0.11f), new Vector2(0.001f, 0.20f));
            m.Turn(_brass, foot, 16, new Vector2(0.085f, 0.27f), new Vector2(0.12f, 0.29f), new Vector2(0.04f, 0.35f), new Vector2(0.001f, 0.37f));
            for (int i = 0; i < 4; i++)
            {
                float a = i * MathF.Tau / 4f + 0.5f;
                var post = new Vector3(MathF.Sin(a) * 0.098f, 0f, MathF.Cos(a) * 0.098f);
                m.Beam(_brass, foot + post + new Vector3(0f, 0.04f, 0f), foot + post + new Vector3(0f, 0.28f, 0f), 0.014f, 0.014f);
            }
            m.Ring(_brass, foot + new Vector3(0f, 0.40f, 0f), 0.045f, 0.008f);
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        internal static Node3D SeaChest()
        {
            Materials();
            var m = new Sculpt();
            const float w = 0.86f, body = 0.36f, depth = 0.46f, rise = 0.17f;
            m.Box(_walnut, new Vector3(0f, body * 0.5f, 0f), new Vector3(w, body, depth));
            const int cuts = 10;
            Vector3 Lid(float x, int i, float grow)
            {
                float a = MathF.PI * i / cuts;
                return new Vector3(x, body + MathF.Sin(a) * (rise + grow), -MathF.Cos(a) * (depth * 0.5f + grow));
            }
            void Strap(float x0, float x1, Material mat, float grow)
            {
                for (int i = 0; i < cuts; i++)
                    m.Quad(mat, Lid(x0, i, grow), Lid(x1, i, grow), Lid(x1, i + 1, grow), Lid(x0, i + 1, grow),
                        (Lid(x0, i, grow) + Lid(x0, i + 1, grow)) * 0.5f - new Vector3(x0, body, 0f));
            }
            Strap(-w * 0.5f, w * 0.5f, _walnut, 0f);
            foreach (float end in new[] { -w * 0.5f, w * 0.5f })
                for (int i = 0; i < cuts; i++)
                    m.Quad(_walnut, new Vector3(end, body, 0f), Lid(end, i, 0f), Lid(end, i + 1, 0f), new Vector3(end, body, 0f), new Vector3(MathF.Sign(end), 0f, 0f));
            foreach (float x in new[] { -0.33f, 0f, 0.33f })
            {
                Strap(x - 0.03f, x + 0.03f, _iron, 0.008f);
                m.Box(_iron, new Vector3(x, body * 0.5f, -depth * 0.5f - 0.004f), new Vector3(0.06f, body, 0.008f));
                m.Box(_iron, new Vector3(x, body * 0.5f, depth * 0.5f + 0.004f), new Vector3(0.06f, body, 0.008f));
            }
            m.Box(_iron, new Vector3(0f, body, 0f), new Vector3(w + 0.016f, 0.03f, depth + 0.016f));
            m.Box(_brass, new Vector3(0f, body - 0.06f, -depth * 0.5f - 0.016f), new Vector3(0.10f, 0.12f, 0.016f));
            m.Box(_iron, new Vector3(0f, body - 0.07f, -depth * 0.5f - 0.026f), new Vector3(0.022f, 0.045f, 0.004f));
            foreach (float s in new[] { -1f, 1f })
                m.Ring(_iron, new Vector3(s * (w * 0.5f + 0.01f), body * 0.7f, 0f), 0.001f, 0.03f);
            var root = new Node3D();
            Put(root, m.Build(), Vector3.Zero);
            return root;
        }

        /// <summary>A ship's gun on its carriage, with a few balls by it, the muzzle towards -Z.</summary>
        internal static Node3D Cannon()
        {
            Materials();
            var root = new Node3D();
            var carriage = new Sculpt();
            foreach (float x in new[] { -0.19f, 0.19f })
            {
                carriage.Box(_walnut, new Vector3(x, 0.30f, 0.12f), new Vector3(0.09f, 0.22f, 0.92f));
                carriage.Box(_walnut, new Vector3(x, 0.45f, -0.10f), new Vector3(0.09f, 0.12f, 0.36f));
                carriage.Box(_iron, new Vector3(x * 1.26f, 0.34f, -0.10f), new Vector3(0.012f, 0.30f, 0.05f));
            }
            carriage.Box(_walnut, new Vector3(0f, 0.27f, 0.42f), new Vector3(0.32f, 0.09f, 0.20f));
            foreach (float z in new[] { -0.18f, 0.42f })
                carriage.Box(_iron, new Vector3(0f, 0.17f, z), new Vector3(0.62f, 0.06f, 0.06f));
            Put(root, carriage.Build(), Vector3.Zero);

            var wheel = new Sculpt();
            wheel.Turn(_walnut, new Vector3(0f, -0.045f, 0f), 18, new Vector2(0.001f, 0f), new Vector2(0.16f, 0f), new Vector2(0.17f, 0.015f),
                new Vector2(0.17f, 0.075f), new Vector2(0.16f, 0.09f), new Vector2(0.001f, 0.09f));
            wheel.Turn(_iron, new Vector3(0f, -0.055f, 0f), 12, new Vector2(0.001f, 0f), new Vector2(0.045f, 0f), new Vector2(0.045f, 0.11f), new Vector2(0.001f, 0.11f));
            ArrayMesh roller = wheel.Build();
            foreach (float x in new[] { -0.29f, 0.29f })
                foreach (float z in new[] { -0.18f, 0.42f })
                    Put(root, roller, new Vector3(x, 0.17f, z), 0f, 90f);

            var tube = new Sculpt();
            tube.Turn(_iron, Vector3.Zero, 20, new Vector2(0.001f, -0.09f), new Vector2(0.05f, -0.065f), new Vector2(0.028f, -0.02f),
                new Vector2(0.15f, 0.0f), new Vector2(0.158f, 0.24f), new Vector2(0.138f, 0.28f), new Vector2(0.132f, 0.68f),
                new Vector2(0.142f, 0.70f), new Vector2(0.122f, 0.73f), new Vector2(0.105f, 1.14f), new Vector2(0.135f, 1.19f),
                new Vector2(0.13f, 1.27f), new Vector2(0.07f, 1.275f), new Vector2(0.066f, 1.10f), new Vector2(0.001f, 1.10f));
            // the turned axis is y: tipped forwards it points to -Z
            Put(root, tube.Build(), new Vector3(0f, 0.56f, 0.52f), 0f, 0f, -90f);

            var ball = new SphereMesh { Radius = 0.075f, Height = 0.15f, RadialSegments = 14, Rings = 7, Material = _iron };
            foreach (var at in new[] { new Vector3(0.43f, 0.075f, 0.18f), new Vector3(0.43f, 0.075f, 0.33f), new Vector3(0.56f, 0.075f, 0.255f), new Vector3(0.473f, 0.19f, 0.255f) })
                Put(root, ball, at);
            return root;
        }
    }
}
