using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Camera-friendly volumetric window light shaft + gentle drifting dust motes (Unity's LightShafts.cs).
    /// Uses crossed additive quads with soft Fresnel/distance fade so interiors carry atmospheric sun/moon shafts.
    /// </summary>
    public partial class LightShaftRig : Node3D
    {
        public const int MaxPerFloor = 24;

        private static StandardMaterial3D s_moteMat;
        private static QuadMesh s_quad;

        public static LightShaftRig Attach(Node3D parent, Vector3 origin, Vector3 direction, Color colour, float length, float width, bool lightPicture = false)
        {
            if (parent == null || lightPicture || length < 1f) return null;
            Vector3 dir = direction.LengthSquared() > 1e-4f ? direction.Normalized() : Vector3.Down;
            var rig = new LightShaftRig
            {
                Name = "LightShaft",
                Position = origin,
                Basis = Basis.LookingAt(dir, MathF.Abs(dir.Y) > 0.95f ? Vector3.Forward : Vector3.Up)
            };

            var mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(colour.R, colour.G, colour.B, 0.11f),
                EmissionEnabled = true,
                Emission = colour,
                EmissionEnergyMultiplier = 0.65f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                NoDepthTest = false,
                DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha,
                DistanceFadeMinDistance = 1.4f,
                DistanceFadeMaxDistance = 3.2f
            };
            s_quad ??= new QuadMesh { Size = Vector2.One };
            for (int i = 0; i < 2; i++)
            {
                var plane = new MeshInstance3D
                {
                    Mesh = s_quad,
                    MaterialOverride = mat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(0f, 0f, -length * 0.5f),
                    Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, i * Mathf.Pi * 0.5f),
                    Scale = new Vector3(width, length, 1f)
                };
                rig.AddChild(plane);
            }

            s_moteMat ??= new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.95f, 0.85f, 0.45f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles
            };
            var motes = new CpuParticles3D
            {
                Amount = 8,
                Lifetime = 4.2f,
                Preprocess = 2.0f,
                LocalCoords = true,
                Position = new Vector3(0f, 0f, -length * 0.45f),
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(width * 0.4f, width * 0.4f, length * 0.4f),
                Gravity = new Vector3(0f, -0.05f, 0f),
                InitialVelocityMin = 0.04f,
                InitialVelocityMax = 0.14f,
                ScaleAmountMin = 0.02f,
                ScaleAmountMax = 0.045f,
                Mesh = s_quad,
                MaterialOverride = s_moteMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            rig.AddChild(motes);

            parent.AddChild(rig);
            return rig;
        }
    }
}
