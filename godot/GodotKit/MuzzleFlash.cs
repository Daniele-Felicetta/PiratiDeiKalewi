using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// The flash at a muzzle: two crossed additive quads of a four-pointed star, one across the bore with a random roll and
    /// scale, one along it (2.1 by 0.9 of the size, rolled up to 8 degrees), shown for two frames. The bore is the node's -Z.
    /// The star texture, the quad and one material per tint are built once and shared by every flash; a flash made with a
    /// light range carries its own light 40 cm ahead of the muzzle for as long as it is asked to.
    /// </summary>
    public partial class MuzzleFlash : Node3D
    {
        private static ImageTexture s_star;
        private static QuadMesh s_quad;
        private static readonly Dictionary<Color, StandardMaterial3D> s_materials = new();

        private MeshInstance3D _across, _along;
        private OmniLight3D _light;
        private int _shown = -1;            // frames processed since the flash, -1 when it is out
        private float _lightLeft;
        private Color _tint = new(-1f, -1f, -1f);

        /// <summary>How many frames the stars stay on.</summary>
        public int Frames { get; set; } = 2;

        /// <summary>A flash ready to fire; with a light range above zero it brings its own light (no shadows).</summary>
        public static MuzzleFlash Create(float lightRange = 0f)
        {
            var flash = new MuzzleFlash { Name = "MuzzleFlash" };
            flash._across = Quad("Across");
            flash._along = Quad("Along");
            flash.AddChild(flash._across);
            flash.AddChild(flash._along);
            if (lightRange > 0f)
            {
                flash._light = new OmniLight3D
                {
                    Name = "FlashLight",
                    OmniRange = lightRange,
                    ShadowEnabled = false,
                    LightEnergy = 0f,
                    Visible = false,
                    Position = new Vector3(0f, 0f, -0.4f)
                };
                flash.AddChild(flash._light);
            }
            flash.SetProcess(false);
            return flash;
        }

        private static MeshInstance3D Quad(string name) => new()
        {
            Name = name,
            Mesh = s_quad ??= new QuadMesh { Size = Vector2.One },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            Visible = false
        };

        /// <summary>Shows the stars: <paramref name="size"/> metres (Unity's s), the cross star scaled again at random between
        /// <paramref name="jitterMin"/> and <paramref name="jitterMax"/>, tinted (Unity: white towards the flash colour by 0.7).
        /// A flash with a light also lights for <paramref name="lightSeconds"/>.</summary>
        public void Fire(float size, Color tint, float jitterMin = 1f, float jitterMax = 1f,
                         float lightEnergy = 0f, float lightSeconds = 0f, Color lightColor = default, float lightRange = 0f)
        {
            if (_across == null || !IsInstanceValid(_across) || size <= 0f) return;
            if (tint != _tint)
            {
                _tint = tint;
                StandardMaterial3D mat = MaterialFor(tint);
                _across.MaterialOverride = mat;
                _along.MaterialOverride = mat;
            }
            float s = size * (jitterMax > jitterMin ? (float)GD.RandRange(jitterMin, jitterMax) : jitterMin);
            var roll = new Basis(Vector3.Back, GD.Randf() * Mathf.Tau);
            _across.Transform = new Transform3D(new Basis(roll.X * s, roll.Y * s, roll.Z * s), Vector3.Zero);
            // the side flame: turned to lie along the barrel, stretched along it
            Basis side = new Basis(Vector3.Up, Mathf.Pi * 0.5f) * new Basis(Vector3.Back, Mathf.DegToRad((float)GD.RandRange(-8.0, 8.0)));
            _along.Transform = new Transform3D(new Basis(side.X * (size * 2.1f), side.Y * (size * 0.9f), side.Z), Vector3.Zero);
            _across.Visible = true;
            _along.Visible = true;
            _shown = 0;
            if (_light != null && lightSeconds > 0f)
            {
                _light.LightColor = lightColor;
                _light.LightEnergy = lightEnergy;
                if (lightRange > 0f) _light.OmniRange = lightRange;
                _light.Visible = true;
                _lightLeft = lightSeconds;
            }
            SetProcess(true);
        }

        public override void _Process(double delta)
        {
            if (_shown >= 0 && ++_shown > Frames)
            {
                _across.Visible = false;
                _along.Visible = false;
                _shown = -1;
            }
            if (_lightLeft > 0f && (_lightLeft -= (float)delta) <= 0f && _light != null) _light.Visible = false;
            if (_shown < 0 && _lightLeft <= 0f) SetProcess(false);
        }

        /// <summary>Additive, unlit, both faces (a mirrored camera would cull one), no fog; one per tint, shared.</summary>
        public static StandardMaterial3D MaterialFor(Color tint)
        {
            if (s_materials.TryGetValue(tint, out StandardMaterial3D mat)) return mat;
            mat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
                AlbedoTexture = Star,
                AlbedoColor = tint,
                DisableReceiveShadows = true,
                DisableFog = true
            };
            s_materials[tint] = mat;
            return mat;
        }

        /// <summary>Unity's flash star (Weapon.BuildFlashStar), 64 px: a hot core going from near white to orange, and four
        /// thin spikes.</summary>
        public static ImageTexture Star
        {
            get
            {
                if (s_star != null) return s_star;
                const int n = 64;
                var data = new byte[n * n * 4];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float nx = (x + 0.5f) / n * 2f - 1f, ny = (y + 0.5f) / n * 2f - 1f;
                        float r = MathF.Sqrt(nx * nx + ny * ny);
                        float core = Math.Clamp(1f - r * 1.7f, 0f, 1f);
                        float ang = MathF.Atan2(ny, nx);
                        float spike = MathF.Pow(MathF.Abs(MathF.Cos(2f * ang)), 10f) * Math.Clamp(1.15f - r * 1.15f, 0f, 1f);
                        float a = Math.Clamp(core * 1.25f + spike * 0.9f, 0f, 1f);
                        int i = (y * n + x) * 4;
                        data[i] = 255;
                        data[i + 1] = (byte)MathF.Round((0.42f + (0.98f - 0.42f) * core) * 255f);
                        data[i + 2] = (byte)MathF.Round((0.08f + (0.85f - 0.08f) * core) * 255f);
                        data[i + 3] = (byte)MathF.Round(a * 255f);
                    }
                Image image = Image.CreateFromData(n, n, false, Image.Format.Rgba8, data);
                image.GenerateMipmaps();
                return s_star = ImageTexture.CreateFromImage(image);
            }
        }
    }
}
