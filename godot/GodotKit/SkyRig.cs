using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable procedural day/night sky, directional sun/moon, shadow range scaling,
    /// and atmosphere shader-parameter broadcaster. Engine-free (Godot + System only).
    /// </summary>
    public partial class SkyRig : Node3D
    {
        private WorldEnvironment _worldEnv;
        private ProceduralSkyMaterial _skyMat;
        private ShaderMaterial _customSkyMat;
        private DirectionalLight3D _sun;
        private MultiMeshInstance3D _stars;
        private MeshInstance3D _sunDisc;
        private MeshInstance3D _moonDisc;

        public string CustomSkyShaderPath { get; set; } = "";
        public float OutdoorShadowDistance { get; set; } = 220f;
        public float IndoorShadowDistance { get; set; } = 85f;

        public ShaderMaterial SkyMaterial => _customSkyMat;
        public DirectionalLight3D SunLight => _sun;
        public WorldEnvironment WorldEnvironment => _worldEnv;
        public float CurrentShadowDistance => _sun?.DirectionalShadowMaxDistance ?? OutdoorShadowDistance;

        /// <summary>
        /// True when legacy Apply() was invoked externally in the current frame;
        /// cleared when ApplyAtmosphere() runs. Allows smooth transition while keeping
        /// backwards compatibility with callers driving SkyRig.Apply() directly.
        /// </summary>
        public bool DrivenExternally { get; private set; }
        public Vector3 LastSunDirection { get; private set; } = new Vector3(0.4f, 0.7f, -0.5f).Normalized();
        public Vector3 LastMoonDirection { get; private set; } = new Vector3(-0.4f, -0.7f, 0.5f).Normalized();
        public Color LastSunColor { get; private set; } = new Color(1f, 0.94f, 0.80f);
        public Color LastZenith { get; private set; } = new Color(0.13f, 0.34f, 0.84f);
        public Color LastHorizon { get; private set; } = new Color(0.76f, 0.73f, 0.64f);
        public Color LastFogColor { get; private set; } = new Color(0.70f, 0.67f, 0.59f);
        public float LastFogDensity { get; private set; } = 0.0016f;
        public float LastStarIntensity { get; private set; }

        public override void _Ready()
        {
            Material skyMaterial;
            if (!string.IsNullOrEmpty(CustomSkyShaderPath) && ResourceLoader.Exists(CustomSkyShaderPath))
            {
                _customSkyMat = new ShaderMaterial { Shader = AssetLoader.Load<Shader>(CustomSkyShaderPath) };
                ProceduralMaterials.RegisterAtmosphereMaterial(_customSkyMat, AtmosphereMaterialRole.Sky);
                skyMaterial = _customSkyMat;
            }
            else
            {
                _skyMat = new ProceduralSkyMaterial
                {
                    SkyTopColor = new Color(0.24f, 0.45f, 0.78f),
                    SkyHorizonColor = new Color(0.85f, 0.72f, 0.56f),
                    GroundBottomColor = new Color(0.35f, 0.28f, 0.20f),
                    GroundHorizonColor = new Color(0.75f, 0.64f, 0.48f),
                    SunAngleMax = 28f
                };
                skyMaterial = _skyMat;
            }

            var sky = new Sky { SkyMaterial = skyMaterial };
            bool ssaoSupported = !string.Equals(RenderingServer.GetCurrentRenderingMethod(), "mobile", System.StringComparison.OrdinalIgnoreCase);
            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = sky,
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightSkyContribution = 0.68f,
                TonemapMode = Godot.Environment.ToneMapper.Aces,
                GlowEnabled = true,
                GlowIntensity = 0.45f,
                GlowBloom = 0.12f,
                GlowHdrThreshold = 1.8f,
                FogEnabled = true,
                FogMode = Godot.Environment.FogModeEnum.Exponential,
                FogDensity = 0.0016f,
                FogSkyAffect = 0.18f,
                // soft shade where surfaces meet (ambient occlusion): without it walls, floors and rocks look pasted together;
                // close and light as in Unity (wider and stronger, it smudged the foot of every wall and the folds of clothes)
                SsaoEnabled = ssaoSupported,
                SsaoRadius = 0.6f,
                SsaoIntensity = 1.4f,
                SsaoPower = 1.5f,
                SsaoLightAffect = 0.1f
            };

            _worldEnv = new WorldEnvironment { Name = "WorldEnvironment", Environment = env };
            AddChild(_worldEnv);

            _sun = new DirectionalLight3D
            {
                Name = "SunLight",
                ShadowEnabled = true,
                ShadowOpacity = 0.88f,
                ShadowBlur = 1.6f,
                DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
                DirectionalShadowMaxDistance = OutdoorShadowDistance,
                DirectionalShadowFadeStart = 0.85f
            };
            AddChild(_sun);

            // Fallback starfield MultiMesh when using built-in ProceduralSkyMaterial
            var rng = new System.Random(77);
            var starInstances = new System.Collections.Generic.List<ScatterInstance>(220);
            for (int i = 0; i < 220; i++)
            {
                float theta = (float)(rng.NextDouble() * Mathf.Tau);
                float phi = (float)(rng.NextDouble() * Mathf.Pi * 0.44 + 0.06);
                float r = 900f;
                Vector3 pos = new Vector3(
                    Mathf.Cos(theta) * Mathf.Cos(phi) * r,
                    Mathf.Sin(phi) * r,
                    Mathf.Sin(theta) * Mathf.Cos(phi) * r);
                starInstances.Add(new ScatterInstance(new Transform3D(Basis.Identity, pos), new Color(1f, 0.96f, 0.88f)));
            }
            var starMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };
            _stars = ScatterBatch.Create("Starfield", new BoxMesh { Size = new Vector3(2.4f, 2.4f, 2.4f) }, starMat, starInstances);
            _stars.Visible = false;
            AddChild(_stars);

            // Fallback celestials only visible when custom shader is absent
            bool hasCustomSky = _customSkyMat != null;
            _sunDisc = new MeshInstance3D
            {
                Name = "SunDisc",
                Mesh = new SphereMesh { Radius = 24f, Height = 48f, RadialSegments = 16, Rings = 8 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.94f, 0.78f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
                Visible = !hasCustomSky
            };
            AddChild(_sunDisc);

            _moonDisc = new MeshInstance3D
            {
                Name = "MoonDisc",
                Mesh = new SphereMesh { Radius = 16f, Height = 32f, RadialSegments = 16, Rings = 8 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.88f, 0.96f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
                Visible = !hasCustomSky
            };
            AddChild(_moonDisc);
        }

        public void UpdateCelestials(Vector3 centerPos, Vector3 sunDir, Vector3 moonDir, float starIntensity)
        {
            Vector3 sDir = sunDir.LengthSquared() > 1e-4f ? sunDir.Normalized() : Vector3.Up;
            Vector3 mDir = moonDir.LengthSquared() > 1e-4f ? moonDir.Normalized() : Vector3.Down;
            LastSunDirection = sDir;
            LastMoonDirection = mDir;
            LastStarIntensity = starIntensity;

            if (_customSkyMat != null)
            {
                float sunVis = Mathf.Clamp(sDir.Y * 6f + 0.35f, 0f, 1f);
                float moonVis = Mathf.Clamp(-sDir.Y * 6f + 0.35f, 0f, 1f);
                _customSkyMat.SetShaderParameter("_DSSunDir", new Vector4(sDir.X, sDir.Y, sDir.Z, sunVis));
                _customSkyMat.SetShaderParameter("_DSMoonDir", new Vector4(mDir.X, mDir.Y, mDir.Z, moonVis));
                float tSec = Time.GetTicksMsec() * 0.001f;
                float twilight = Mathf.Clamp(1f - Mathf.Abs(sDir.Y - 0.02f) / 0.26f, 0f, 1f);
                _customSkyMat.SetShaderParameter("_DSParams", new Vector4(starIntensity, tSec, twilight, 1f));
            }

            if (_stars != null)
            {
                _stars.Visible = _customSkyMat == null && starIntensity > 0.15f;
                _stars.GlobalPosition = centerPos;
            }
            if (_sunDisc != null)
            {
                _sunDisc.Visible = _customSkyMat == null && sDir.Y > -0.08f;
                _sunDisc.GlobalPosition = centerPos + sDir * 820f;
            }
            if (_moonDisc != null)
            {
                _moonDisc.Visible = _customSkyMat == null && mDir.Y > -0.08f;
                _moonDisc.GlobalPosition = centerPos + mDir * 820f;
            }
        }

        public void SetStarsVisible(float starIntensity, Vector3 centerPos)
        {
            LastStarIntensity = starIntensity;
            if (_stars == null) return;
            _stars.Visible = _customSkyMat == null && starIntensity > 0.15f;
            _stars.GlobalPosition = centerPos;
        }

        public void ClearExternalDrive() => DrivenExternally = false;

        /// <summary>
        /// Backwards-compatible legacy sky update method.
        /// </summary>
        public void Apply(
            Vector3 sunDirection,
            Color sunColor,
            float sunEnergy,
            Color zenith,
            Color horizon,
            Color ground,
            Color fogColor,
            float fogDensity)
        {
            if (_sun == null || _worldEnv?.Environment == null) return;

            DrivenExternally = true;
            LastSunColor = sunColor;
            LastZenith = zenith;
            LastHorizon = horizon;
            LastFogColor = fogColor;
            LastFogDensity = Mathf.Clamp(fogDensity, 0.0002f, 0.04f);

            if (sunDirection.LengthSquared() > 0.0001f)
            {
                Vector3 dir = sunDirection.Normalized();
                LastSunDirection = dir;
                Vector3 up = Mathf.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up;
                _sun.LookAtFromPosition(Vector3.Zero, -dir, up);
            }

            _sun.LightColor = sunColor;
            _sun.LightEnergy = Mathf.Max(0.02f, sunEnergy);

            if (_customSkyMat != null)
            {
                _customSkyMat.SetShaderParameter("_DSZenith", new Vector4(zenith.R, zenith.G, zenith.B, 1f));
                _customSkyMat.SetShaderParameter("_DSHorizon", new Vector4(horizon.R, horizon.G, horizon.B, 1f));
                _customSkyMat.SetShaderParameter("_DSFog", new Vector4(fogColor.R, fogColor.G, fogColor.B, 1f));
                _customSkyMat.SetShaderParameter("_DSSunColor", new Vector4(sunColor.R, sunColor.G, sunColor.B, 1f));
            }
            else if (_skyMat != null)
            {
                _skyMat.SkyTopColor = zenith;
                _skyMat.SkyHorizonColor = horizon;
                _skyMat.GroundHorizonColor = horizon.Lerp(ground, 0.5f);
                _skyMat.GroundBottomColor = ground;
            }

            var env = _worldEnv.Environment;
            env.FogLightColor = fogColor;
            env.FogDensity = LastFogDensity;
        }

        /// <summary>
        /// Full atmospheric, celestial, directional light, shadow range, and bloom update.
        /// </summary>
        public void ApplyAtmosphere(
            Vector3 activeLightDir,
            Color activeLightColor,
            float activeLightEnergy,
            float shadowOpacity,
            float targetShadowDistance,
            float shadowEaseSpeed,
            Color zenith,
            Color horizon,
            Color fogColor,
            float fogDensity,
            Color ambientColor,
            float ambientEnergy,
            float ambientSkyContribution,
            float bloomIntensity,
            float bloomThreshold,
            in AtmosphereUniformState uniforms,
            Vector3 centerPos,
            float dt,
            bool immediate)
        {
            if (_sun == null || _worldEnv?.Environment == null) return;
            DrivenExternally = false;

            Vector3 dir = activeLightDir.LengthSquared() > 1e-4f ? activeLightDir.Normalized() : Vector3.Up;
            Vector3 up = Mathf.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up;
            _sun.LookAtFromPosition(Vector3.Zero, -dir, up);
            _sun.LightColor = activeLightColor;
            _sun.LightEnergy = Mathf.Max(0.005f, activeLightEnergy);
            _sun.Visible = activeLightEnergy > 0.002f;
            _sun.ShadowOpacity = Mathf.Clamp(shadowOpacity, 0.1f, 1.0f);

            float clampedTargetShadow = Mathf.Clamp(targetShadowDistance, 40f, 300f);
            _sun.DirectionalShadowMaxDistance = immediate
                ? clampedTargetShadow
                : Mathf.MoveToward(_sun.DirectionalShadowMaxDistance, clampedTargetShadow, shadowEaseSpeed * Mathf.Max(0.001f, dt));

            LastSunDirection = new Vector3(uniforms.SunDir.X, uniforms.SunDir.Y, uniforms.SunDir.Z);
            LastMoonDirection = new Vector3(uniforms.MoonDir.X, uniforms.MoonDir.Y, uniforms.MoonDir.Z);
            LastSunColor = new Color(uniforms.SunColor.X, uniforms.SunColor.Y, uniforms.SunColor.Z);
            LastZenith = zenith;
            LastHorizon = horizon;
            LastFogColor = fogColor;
            LastFogDensity = Mathf.Clamp(fogDensity, 0.0002f, 0.04f);
            LastStarIntensity = uniforms.Params.X;

            var env = _worldEnv.Environment;
            env.FogLightColor = fogColor;
            env.FogDensity = LastFogDensity;
            env.AmbientLightColor = ambientColor;
            env.AmbientLightEnergy = Mathf.Max(0f, ambientEnergy);
            env.AmbientLightSkyContribution = Mathf.Clamp(ambientSkyContribution, 0f, 1f);
            env.GlowEnabled = true;
            env.GlowIntensity = Mathf.Max(0f, bloomIntensity);
            env.GlowHdrThreshold = Mathf.Max(0.2f, bloomThreshold);

            if (_skyMat != null)
            {
                _skyMat.SkyTopColor = zenith;
                _skyMat.SkyHorizonColor = horizon;
                _skyMat.GroundHorizonColor = fogColor;
                _skyMat.GroundBottomColor = fogColor * 0.65f;
            }

            if (_stars != null)
            {
                _stars.Visible = _customSkyMat == null && uniforms.Params.X > 0.15f;
                _stars.GlobalPosition = centerPos;
            }
            if (_sunDisc != null)
            {
                _sunDisc.Visible = _customSkyMat == null && LastSunDirection.Y > -0.08f;
                _sunDisc.GlobalPosition = centerPos + LastSunDirection * 820f;
            }
            if (_moonDisc != null)
            {
                _moonDisc.Visible = _customSkyMat == null && LastMoonDirection.Y > -0.08f;
                _moonDisc.GlobalPosition = centerPos + LastMoonDirection * 820f;
            }

            ProceduralMaterials.ApplyAtmosphereToAll(uniforms);
        }

        /// <summary>
        /// Broadcasts atmospheric uniforms to all registered materials without overriding
        /// SkyRig's directional light/sky colors (used when SkyRig is externally driven).
        /// </summary>
        public void BroadcastUniformsOnly(in AtmosphereUniformState uniforms)
        {
            ProceduralMaterials.ApplyAtmosphereToAll(uniforms);
        }

        private DirectionalLight3D _fillAbove, _fillBelow;

        /// <summary>
        /// Ambient light that depends on how a surface faces: <paramref name="sky"/> on what looks up,
        /// <paramref name="equator"/> on what looks sideways, <paramref name="ground"/> on what looks down, blended by
        /// the normal's height. Linear values, as the surface receives them. The environment holds the equator; two
        /// shadowless lights without highlights add (or take away) the difference from above and from below.
        /// </summary>
        public void ApplyHemisphereAmbient(Color sky, Color equator, Color ground)
        {
            var env = _worldEnv?.Environment;
            if (env == null) return;
            env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            env.AmbientLightSkyContribution = 0f;
            env.AmbientLightColor = Encoded(equator);
            env.AmbientLightEnergy = 1f;

            _fillAbove ??= MakeFill("AmbientFromAbove", -Mathf.Pi * 0.5f);
            _fillBelow ??= MakeFill("AmbientFromBelow", Mathf.Pi * 0.5f);
            _fillAbove.LightColor = Encoded(sky - equator);
            _fillBelow.LightColor = Encoded(ground - equator);
        }

        private DirectionalLight3D MakeFill(string name, float pitch)
        {
            var light = new DirectionalLight3D
            {
                Name = name,
                ShadowEnabled = false,
                LightEnergy = 1f,
                LightSpecular = 0f,
                SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
                Rotation = new Vector3(pitch, 0f, 0f)          // a directional light shines along its -Z
            };
            AddChild(light);
            return light;
        }

        // Godot linearises light and environment colours as sRGB; below zero that is the straight segment, so a
        // negative value comes through and takes light away
        private static Color Encoded(Color linear) => new Color(Encoded(linear.R), Encoded(linear.G), Encoded(linear.B));

        private static float Encoded(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * Mathf.Pow(v, 1f / 2.4f) - 0.055f;
    }
}
