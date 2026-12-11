using System;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>The lamp posts and the well of the cathedral's churchyard, translated from Unity (DesertLamps and
    /// RoomKits' HubWell): a turned iron post on a stone base with a six-sided lantern of glowing glass, and a ring of
    /// stones round black water under an iron arch with its pulley.</summary>
    public static partial class DesertYardProps
    {
        private static ArrayMesh _lampIron, _lampGlass;
        private static StandardMaterial3D _stone, _blackIron, _glass, _water, _wood;
        private static readonly Color Lantern = new(1f, 0.78f, 0.50f);

        private static StandardMaterial3D Stone => _stone ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.40f, 0.37f),
            AlbedoTexture = GodotKit.AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_muro_base.png"),
            Uv1Triplanar = true,
            Uv1Scale = new Vector3(0.45f, 0.45f, 0.45f),
            Roughness = 0.65f
        };

        private static StandardMaterial3D BlackIron => _blackIron ??= new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.10f, 0.11f), Metallic = 0.85f, Roughness = 0.55f };

        public static Node3D LampPost(Node3D parent, Vector3 at)
        {
            var root = new Node3D { Name = "LampPost", Position = at };
            parent.AddChild(root);
            var body = new StaticBody3D { Name = "LampSolid" };
            root.AddChild(body);
            Block(root, body, Stone, new Vector3(0f, 0.2f, 0f), new Vector3(0.42f, 0.4f, 0.42f), 0f);
            Block(root, null, Stone, new Vector3(0f, 0.41f, 0f), new Vector3(0.50f, 0.05f, 0.50f), 0f);
            root.AddChild(new MeshInstance3D { Name = "Iron", Mesh = _lampIron ??= LampIronMesh(), MaterialOverride = BlackIron });
            body.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.09f, Height = 3.0f }, Position = new Vector3(0f, 1.7f, 0f) });
            _glass ??= new StandardMaterial3D { AlbedoColor = Lantern * 0.3f, EmissionEnabled = true, Emission = Lantern, EmissionEnergyMultiplier = 2.4f };
            root.AddChild(new MeshInstance3D
            {
                Name = "Glass",
                Mesh = _lampGlass ??= LampGlassMesh(),
                MaterialOverride = _glass,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            root.AddChild(new OmniLight3D { LightColor = Lantern, LightEnergy = 3.2f, OmniRange = 11f, OmniAttenuation = 2f, Position = new Vector3(0f, 3.2f, 0f) }.Pooled());
            return root;
        }

        public static Node3D Well(Node3D parent, Vector3 at)
        {
            var root = new Node3D { Name = "SagratoWell", Position = at };
            parent.AddChild(root);
            var body = new StaticBody3D { Name = "WellSolid" };
            root.AddChild(body);
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.Tau;
                Block(root, body, Stone, new Vector3(Mathf.Cos(a) * 0.8f, 0.42f, Mathf.Sin(a) * 0.8f), new Vector3(0.5f, 0.84f, 0.26f), -a + Mathf.Pi * 0.5f);
            }
            _water ??= new StandardMaterial3D { AlbedoColor = new Color(0.015f, 0.012f, 0.012f), Roughness = 0.2f };
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.7f, Height = 0.02f }, MaterialOverride = _water, Position = new Vector3(0f, 0.55f, 0f) });
            foreach (float s in new[] { -0.85f, 0.85f }) Block(root, null, BlackIron, new Vector3(s, 1.3f, 0f), new Vector3(0.06f, 1.7f, 0.06f), 0f);
            Block(root, null, BlackIron, new Vector3(0f, 2.15f, 0f), new Vector3(1.76f, 0.06f, 0.06f), 0f);
            _wood ??= new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.085f, 0.045f), Roughness = 0.65f };
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.11f, Height = 0.08f },
                MaterialOverride = _wood,
                Position = new Vector3(0f, 2.0f, 0f),
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f)
            });
            return root;
        }

        private static void Block(Node3D root, StaticBody3D body, Material material, Vector3 centre, Vector3 size, float yaw)
        {
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = material, Position = centre, Rotation = new Vector3(0f, yaw, 0f) });
            body?.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = centre, Rotation = new Vector3(0f, yaw, 0f) });
        }

        private static ArrayMesh LampIronMesh()
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            // the flared foot, two rings and the collar, up to the plate under the lantern
            Turn(st, new[]
            {
                new Vector2(0.000f, 0.42f), new Vector2(0.120f, 0.42f), new Vector2(0.120f, 0.47f), new Vector2(0.095f, 0.50f), new Vector2(0.075f, 0.62f), new Vector2(0.055f, 0.78f),
                new Vector2(0.055f, 1.05f), new Vector2(0.078f, 1.07f), new Vector2(0.078f, 1.11f), new Vector2(0.055f, 1.13f),
                new Vector2(0.050f, 1.50f), new Vector2(0.050f, 2.12f),
                new Vector2(0.072f, 2.14f), new Vector2(0.072f, 2.20f), new Vector2(0.050f, 2.22f),
                new Vector2(0.045f, 2.50f), new Vector2(0.045f, 2.88f),
                new Vector2(0.090f, 2.90f), new Vector2(0.170f, 2.93f), new Vector2(0.190f, 2.95f), new Vector2(0.190f, 2.99f), new Vector2(0.000f, 2.99f),
            }, 12, Vector3.Zero);
            // the cone of the roof with its finial
            Turn(st, new[]
            {
                new Vector2(0.000f, 3.43f), new Vector2(0.210f, 3.43f), new Vector2(0.210f, 3.47f), new Vector2(0.190f, 3.49f), new Vector2(0.170f, 3.50f),
                new Vector2(0.120f, 3.63f), new Vector2(0.065f, 3.76f), new Vector2(0.045f, 3.80f),
                new Vector2(0.060f, 3.83f), new Vector2(0.045f, 3.86f), new Vector2(0.000f, 3.88f),
            }, 12, Vector3.Zero);
            for (int k = 0; k < 6; k++)
            {
                var turn = new Basis(Vector3.Up, Mathf.DegToRad(k * 60f));
                Pipe(st, new[] { turn * new Vector3(0.158f, 2.98f, 0f), turn * new Vector3(0.158f, 3.20f, 0f), turn * new Vector3(0.158f, 3.44f, 0f) },
                    new[] { 0.013f, 0.013f, 0.013f }, 5, false);
            }
            var ring = new Vector3[24];
            var radii = new float[24];
            for (int i = 0; i < ring.Length; i++)
            {
                float a = i * Mathf.Tau / ring.Length;
                ring[i] = new Vector3(Mathf.Cos(a) * 0.162f, 3.21f, Mathf.Sin(a) * 0.162f);
                radii[i] = 0.011f;
            }
            Pipe(st, ring, radii, 5, true);
            return st.Commit();
        }

        private static ArrayMesh LampGlassMesh()
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            Turn(st, new[] { new Vector2(0.000f, 3.00f), new Vector2(0.125f, 3.00f), new Vector2(0.142f, 3.20f), new Vector2(0.128f, 3.42f), new Vector2(0.000f, 3.42f) }, 6, Vector3.Zero);
            return st.Commit();
        }
    }
}
