using Godot;

namespace GodotKit
{
    /// <summary>
    /// What dust, smoke, spray and snow are drawn with: a soft round puff turned to the camera that fades in and out and
    /// changes size over its life. (A bare quad shows its square corners, a box is a box.)
    /// </summary>
    public static class SoftSprites
    {
        private static GradientTexture2D _puff;
        private static Gradient _fade;
        private static Shader _streak;
        private static ImageTexture _veil;

        public static GradientTexture2D Puff => _puff ??= new GradientTexture2D
        {
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0f),
            Gradient = new Gradient
            {
                Offsets = new[] { 0f, 0.35f, 0.7f, 1f },
                Colors = new[] { new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 0.7f), new Color(1f, 1f, 1f, 0.2f), new Color(1f, 1f, 1f, 0f) }
            }
        };

        /// <summary>In quickly, out slowly.</summary>
        public static Gradient Fade => _fade ??= new Gradient
        {
            Offsets = new[] { 0f, 0.14f, 0.6f, 1f },
            Colors = new[] { new Color(1f, 1f, 1f, 0f), new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 0.65f), new Color(1f, 1f, 1f, 0f) }
        };

        public static StandardMaterial3D Material(Color tint, bool additive = false) => new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            ParticlesAnimHFrames = 1,
            ParticlesAnimVFrames = 1,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            AlbedoColor = tint,
            AlbedoTexture = Puff
        };

        /// <summary>A wisp: soft across and at both ends, with a little grain so that two are not alike. Its long side is v.</summary>
        public static ImageTexture Veil
        {
            get
            {
                if (_veil != null) return _veil;
                const int n = 64;
                var image = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
                var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin, Seed = 5, Frequency = 0.06f };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                        float across = Mathf.Max(0f, 1f - Mathf.Abs(u)), along = Mathf.Max(0f, 1f - Mathf.Abs(v));
                        float grain = 0.85f + 0.3f * noise.GetNoise2D(x, y);
                        image.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp(across * across * along * Mathf.Sqrt(along) * grain, 0f, 1f)));
                    }
                return _veil = ImageTexture.CreateFromImage(image);
            }
        }

        /// <summary>A soft streak drawn along the flight of each particle (the particles' Y must follow their velocity),
        /// turned about it to face the camera: sand off a crest, spray.</summary>
        public static ShaderMaterial Streak(Color tint, Texture2D shape = null)
        {
            _streak ??= new Shader
            {
                Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_draw_never, shadows_disabled;
uniform sampler2D puff : source_color, filter_linear, repeat_disable;
uniform vec4 tint : source_color;
void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	vec3 along = MODEL_MATRIX[1].xyz;
	float size = length(MODEL_MATRIX[0].xyz);
	along = length(along) > 0.0001 ? normalize(along) : vec3(0.0, 1.0, 0.0);
	vec3 side = cross(along, INV_VIEW_MATRIX[3].xyz - origin);
	side = length(side) > 0.0001 ? normalize(side) : vec3(1.0, 0.0, 0.0);
	vec3 world = origin + side * (VERTEX.x * size) + along * (VERTEX.y * size);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
}
void fragment() {
	ALBEDO = tint.rgb * COLOR.rgb;
	ALPHA = tint.a * COLOR.a * texture(puff, UV).a;
}"
            };
            var m = new ShaderMaterial { Shader = _streak };
            m.SetShaderParameter("puff", shape ?? Puff);
            m.SetShaderParameter("tint", tint);
            return m;
        }

        /// <summary>The size over a life, from one multiple of the particle's own size to another.</summary>
        public static Curve Grow(float from, float to)
        {
            var c = new Curve { MaxValue = Mathf.Max(1f, Mathf.Max(from, to)) };
            c.AddPoint(new Vector2(0f, from));
            c.AddPoint(new Vector2(1f, to));
            return c;
        }

        /// <summary>Makes a particle system a cloud of puffs of that material and size.</summary>
        public static void Dress(CpuParticles3D p, Material material, Vector2 size, float growFrom, float growTo, bool turned = true)
        {
            p.Mesh = new QuadMesh { Size = size, Material = material };
            p.MaterialOverride = null;
            p.ColorRamp = Fade;
            p.ScaleAmountCurve = Grow(growFrom, growTo);
            p.ScaleAmountMin = 0.7f;
            p.ScaleAmountMax = 1.3f;
            if (turned)
            {
                p.AngleMin = 0f;
                p.AngleMax = 360f;
            }
            p.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }
}
