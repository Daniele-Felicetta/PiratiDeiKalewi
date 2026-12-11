using System;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>A lit brazier by the cathedral's gate, translated from Unity's DesertCathedral: a wide low bowl of rusty
    /// iron on three curved legs with a ring, embers, a warm light, and a fire of soft sprites (flame, hot core, smoke,
    /// sparks) that moves with whatever carries it.</summary>
    public static partial class DesertYardProps
    {
        private static ArrayMesh _bowl;
        private static StandardMaterial3D _iron, _embers;

        public static Node3D Brazier(Node3D parent, Vector3 at)
        {
            var root = new Node3D { Name = "Brazier", Position = at };
            parent.AddChild(root);

            _iron ??= new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.17f, 0.14f), Metallic = 0.30f, Roughness = 0.62f };
            root.AddChild(new MeshInstance3D { Name = "Bowl", Mesh = _bowl ??= BowlMesh(), MaterialOverride = _iron });
            var body = new StaticBody3D { Name = "BrazierSolid" };
            body.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.52f, Height = 1.1f }, Position = new Vector3(0f, 0.55f, 0f) });
            root.AddChild(body);

            _embers ??= new StandardMaterial3D
            {
                AlbedoColor = new Color(0.06f, 0.02f, 0.01f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.43f, 0.07f),
                EmissionEnergyMultiplier = 2.6f
            };
            root.AddChild(new MeshInstance3D
            {
                Name = "Embers",
                Mesh = new CylinderMesh { TopRadius = 0.39f, BottomRadius = 0.39f, Height = 0.04f, RadialSegments = 24 },
                Position = new Vector3(0f, 0.80f, 0f),
                MaterialOverride = _embers,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            root.AddChild(new OmniLight3D
            {
                Name = "Fire",
                Position = new Vector3(0f, 1.4f, 0f),
                LightColor = new Color(1f, 0.52f, 0.2f),
                LightEnergy = 5.5f,
                OmniRange = 14f,
                OmniAttenuation = 2f,
                ShadowEnabled = false
            }.Pooled());

            // the wide flame and the narrower, paler core inside it
            root.AddChild(Sprites("Flame", 44, 1.05f, 0.45f, 0.88f, 0.30f, 11f, 0.6f, 1.4f, 0.50f, 0.80f, 1.4f, true,
                new Color(1f, 0.46f, 0.12f, 0.55f),
                new[] { 0f, 0.12f, 0.45f, 0.5f, 1f },
                new[] { new Color(1f, 0.93f, 0.58f, 0f), new Color(1f, 0.80f, 0.42f, 0.95f), new Color(1f, 0.50f, 0.12f, 0.70f), new Color(0.96f, 0.46f, 0.11f, 0.65f), new Color(0.45f, 0.08f, 0.02f, 0f) },
                0.55f, 1f, 0.12f));
            root.AddChild(Sprites("Core", 20, 0.72f, 0.40f, 0.86f, 0.16f, 11f, 0.35f, 0.85f, 0.26f, 0.44f, 1.0f, true,
                new Color(1f, 0.78f, 0.38f, 0.70f),
                new[] { 0f, 0.15f, 1f },
                new[] { new Color(1f, 0.98f, 0.80f, 0f), new Color(1f, 0.94f, 0.72f, 1f), new Color(1f, 0.72f, 0.28f, 0f) },
                0.55f, 1f, 0.12f));
            root.AddChild(Sprites("Smoke", 26, 4.5f, 0.33f, 1.55f, 0.20f, 8f, 0.35f, 0.7f, 0.55f, 0.90f, 0.4f, false,
                new Color(0.26f, 0.24f, 0.22f, 0.30f),
                new[] { 0f, 0.2f, 1f },
                new[] { new Color(1f, 1f, 1f, 0f), new Color(1f, 1f, 1f, 0.9f), new Color(1f, 1f, 1f, 0f) },
                0.5f, 1.4f, 3.0f));
            root.AddChild(Sprites("Sparks", 16, 2.2f, 0.65f, 0.95f, 0.30f, 14f, 0.8f, 1.9f, 0.03f, 0.07f, 0.5f, true,
                new Color(1f, 0.62f, 0.22f, 1f),
                new[] { 0f, 0.5f, 1f },
                new[] { new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 0f) },
                1f, 1f, 1f));
            return root;
        }

        private static CpuParticles3D Sprites(string name, int amount, float life, float lifeRandom, float y, float radius, float spread,
            float speedMin, float speedMax, float sizeMin, float sizeMax, float rise, bool additive, Color tint,
            float[] offsets, Color[] colours, float scaleStart, float scaleMiddle, float scaleEnd)
        {
            var material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                BillboardKeepScale = true,
                ParticlesAnimHFrames = 1,
                ParticlesAnimVFrames = 1,
                VertexColorUseAsAlbedo = true,
                AlbedoTexture = SoftSprites.Puff
            };
            var size = new Curve { MaxValue = Math.Max(1f, Math.Max(scaleStart, Math.Max(scaleMiddle, scaleEnd))) };
            size.AddPoint(new Vector2(0f, scaleStart));
            size.AddPoint(new Vector2(0.25f, scaleMiddle));
            size.AddPoint(new Vector2(1f, scaleEnd));
            return new CpuParticles3D
            {
                Name = name,
                Position = new Vector3(0f, y, 0f),
                Amount = amount,
                Lifetime = life,
                LifetimeRandomness = lifeRandom,
                Preprocess = life,
                LocalCoords = true,
                Mesh = new QuadMesh { Size = Vector2.One, Material = material },
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = radius * 0.8f,
                Direction = Vector3.Up,
                Spread = spread,
                InitialVelocityMin = speedMin,
                InitialVelocityMax = speedMax,
                Gravity = new Vector3(0f, rise, 0f),
                ScaleAmountMin = sizeMin,
                ScaleAmountMax = sizeMax,
                ScaleAmountCurve = size,
                AngleMin = 0f,
                AngleMax = 360f,
                Color = tint,
                ColorRamp = new Gradient { Offsets = offsets, Colors = colours },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
        }

        // ------------------------------------------------------------------ the iron
        private static ArrayMesh BowlMesh()
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            // outside, over the rim and down inside: (radius, height)
            Turn(st, new[]
            {
                new Vector2(0.00f, 0.58f), new Vector2(0.15f, 0.585f), new Vector2(0.31f, 0.62f), new Vector2(0.45f, 0.72f), new Vector2(0.54f, 0.86f), new Vector2(0.58f, 0.97f),
                new Vector2(0.595f, 1.00f), new Vector2(0.57f, 1.015f), new Vector2(0.55f, 0.995f),
                new Vector2(0.51f, 0.90f), new Vector2(0.40f, 0.81f), new Vector2(0.25f, 0.75f), new Vector2(0.00f, 0.73f),
            }, 28, Vector3.Zero);
            var leg = new[] { new Vector3(0.60f, 0.015f, 0f), new Vector3(0.52f, 0.22f, 0f), new Vector3(0.40f, 0.42f, 0f), new Vector3(0.27f, 0.60f, 0f) };
            var thick = new[] { 0.050f, 0.043f, 0.038f, 0.034f };
            for (int k = 0; k < 3; k++)
            {
                var turn = new Basis(Vector3.Up, Mathf.DegToRad(90f + k * 120f));
                var path = new Vector3[leg.Length];
                for (int i = 0; i < leg.Length; i++) path[i] = turn * leg[i];
                Pipe(st, path, thick, 7, false);
                Turn(st, new[] { new Vector2(0f, 0f), new Vector2(0.085f, 0f), new Vector2(0.085f, 0.03f), new Vector2(0.055f, 0.045f), new Vector2(0f, 0.045f) },
                    12, turn * new Vector3(0.60f, 0f, 0f));
            }
            var ring = new Vector3[32];
            var radii = new float[32];
            for (int i = 0; i < ring.Length; i++)
            {
                float a = i * Mathf.Tau / ring.Length;
                ring[i] = new Vector3(Mathf.Cos(a) * 0.50f, 0.25f, Mathf.Sin(a) * 0.50f);
                radii[i] = 0.022f;
            }
            Pipe(st, ring, radii, 6, true);
            return st.Commit();
        }

        /// <summary>A triangle that faces 'out', whichever way its corners were given.</summary>
        private static void Triangle(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            Vector3 cross = (b - a).Cross(c - a);
            if (cross.LengthSquared() < 1e-12f) return;
            if (cross.Dot(na + nb + nc) > 0f) { (b, c) = (c, b); (nb, nc) = (nc, nb); }          // Godot's front is clockwise
            st.SetNormal(na); st.AddVertex(a);
            st.SetNormal(nb); st.AddVertex(b);
            st.SetNormal(nc); st.AddVertex(c);
        }

        /// <summary>A profile of (radius, height) turned round the vertical through 'centre'; the faces look to the right of
        /// the way the profile goes (out on the way up, in on the way down).</summary>
        private static void Turn(SurfaceTool st, Vector2[] profile, int around, Vector3 centre)
        {
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                Vector2 p = profile[i], q = profile[i + 1], along = q - p;
                var n = new Vector2(along.Y, -along.X).Normalized();
                for (int k = 0; k < around; k++)
                {
                    float a0 = k * Mathf.Tau / around, a1 = (k + 1) * Mathf.Tau / around;
                    Vector3 R(float a) => new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 P(Vector2 v, float a) => centre + R(a) * v.X + Vector3.Up * v.Y;
                    Vector3 N(float a) => R(a) * n.X + Vector3.Up * n.Y;
                    Triangle(st, P(p, a0), P(q, a0), P(q, a1), N(a0), N(a0), N(a1));
                    Triangle(st, P(p, a0), P(q, a1), P(p, a1), N(a0), N(a1), N(a1));
                }
            }
        }

        /// <summary>A tube along a path, as thick at each point as 'radius' says.</summary>
        private static void Pipe(SurfaceTool st, Vector3[] path, float[] radius, int sides, bool closed)
        {
            int n = path.Length;
            var rings = new Vector3[n, sides];
            var normals = new Vector3[n, sides];
            for (int i = 0; i < n; i++)
            {
                Vector3 ahead = path[closed ? (i + 1) % n : Math.Min(n - 1, i + 1)];
                Vector3 behind = path[closed ? (i + n - 1) % n : Math.Max(0, i - 1)];
                Vector3 t = (ahead - behind).Normalized();
                Vector3 side = t.Cross(Math.Abs(t.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
                Vector3 other = t.Cross(side);
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.Tau / sides;
                    normals[i, k] = side * Mathf.Cos(a) + other * Mathf.Sin(a);
                    rings[i, k] = path[i] + normals[i, k] * radius[i];
                }
            }
            for (int i = 0; i < (closed ? n : n - 1); i++)
            {
                int j = (i + 1) % n;
                for (int k = 0; k < sides; k++)
                {
                    int m = (k + 1) % sides;
                    Triangle(st, rings[i, k], rings[j, k], rings[j, m], normals[i, k], normals[j, k], normals[j, m]);
                    Triangle(st, rings[i, k], rings[j, m], rings[i, m], normals[i, k], normals[j, m], normals[i, m]);
                }
            }
        }
    }
}
