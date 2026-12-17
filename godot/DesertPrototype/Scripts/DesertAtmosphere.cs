using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// Full atmospheric, time-of-day, weather, indoor ceiling, underwater volume,
    /// color grading, and shader-uniform controller implementing <see cref="IDesertAtmosphereState"/>.
    /// </summary>
    public partial class DesertAtmosphere : Node3D, IDesertAtmosphereState
    {
        public const float SunMax = 1.5f;
        public const float DayLightScale = 0.58f;
        public const float DaySkyGain = 1.45f;
        public const float DayZenithGain = 1.0f;
        public const float DayCloudGain = 1.35f;
        public const float CloudShadowStrength = 0.30f;
        public const float SunGlow = 1.0f;
        public const float FogScale = 1.0f;
        public const float SunAdaptEV = 0.9f;
        public const float OutdoorShadowRange = 220f;
        public const float IndoorShadowRange = 85f;

        private static readonly Grade IndoorLook = new Grade
        {
            saturation = -26f,
            contrast = -5f,
            filter = new Rgb(0.96f, 0.97f, 1.0f),
            shadows = new Rgb(0.38f, 0.44f, 0.62f),
            highlights = new Rgb(0.48f, 0.50f, 0.55f),
            balance = 0f,
            bloom = 0.35f,
            bloomThreshold = 1.0f,
            vignette = 0.30f,
            grain = 0.16f
        };

        private static readonly Color InFog = new Color(0.095f, 0.08f, 0.085f);
        // the rooms' ambient light from above, from the sides and from below (DesertSky.cs)
        private static readonly Color InSky = new Color(0.065f, 0.075f, 0.105f);
        private static readonly Color InEquator = new Color(0.047f, 0.047f, 0.055f);
        private static readonly Color InGround = new Color(0.025f, 0.023f, 0.025f);
        private const float InFogDensity = 0.030f;
        // Unity's post exposure under the desert's own: 1.0 in the volume profile plus 0.7 (GameSettings.ProcExposure)
        private const float PostExposureBase = 1.7f;
        private const float VignetteSmoothness = 0.42f;

        public DesertClock Clock { get; } = new DesertClock();
        /// <summary>In the catacombs: nothing behind the windows, no sun, and the desert's clock waits.</summary>
        public bool Underground { get; set; }
        // the player's image settings
        public float BrightnessEv { get; set; }
        public float GrainScale { get; set; } = 1f;
        public float VignetteScale { get; set; } = 1f;
        public float BloomScale { get; set; } = 1f;
        public float ShadowRangeScale { get; set; } = 1f;
        private float _shadowReach = 1f;   // the shared screen's share (SetLightShadows)
        public SkyState SkyState { get; private set; }
        public WeatherState Weather { get; private set; }
        public Grade CurrentGrade { get; private set; }
        public float IndoorBlend { get; private set; }
        public bool Frozen { get; set; }
        public int? SeedOverride { get; set; }

        public float Hour => _skyRig != null && _skyRig.DrivenExternally ? _inferredHour : Clock.hour;
        public int Day => Clock.day + 1;
        public float Daylight => SkyState.daylight;
        public float Twilight => SkyState.twilight;
        public float Night => _nightFactor;
        public float WindIntensity => Weather.wind;
        public float GustIntensity => Weather.gust;
        public float StormIntensity { get; private set; }
        public Vector2 WindDirection => new Vector2(Weather.dirX, Weather.dirZ);
        /// <summary>The colour of the light that is up, the sun's or the moon's.</summary>
        public Color LightTint => ToColor(SkyState.sunY > 0f ? SkyState.sunColor : SkyState.moonColor);
        public float CloudShadow => _cloudShadowOut;
        public Vector3 SunDirection => new Vector3(SkyState.sunX, SkyState.sunY, SkyState.sunZ);
        public bool Indoor => _covered;
        public bool Underwater { get; private set; }

        public event Action<int> OnDayRollover;

        private SkyRig _skyRig;

        private MeshInstance3D _underwaterQuad;
        private ShaderMaterial _underwaterMat;
        private CanvasLayer _gradeLayer;
        private ColorRect _gradeRect;
        private ShaderMaterial _gradeMat;
        private FilmicGradeEffect _develop;

        private float _stormOverride = -1f;
        private float _cloudOverride = -1f;
        private float _coveredTimer;
        private bool _covered;
        private bool _shadowIndoor;
        private float _sunAdapt;
        private float _nightFactor;
        private float _cloudShadowOut;
        private float _inferredHour = DesertClock.StartHour;
        private int _lastClockDay;
        private bool _discoveredSceneMaterials;
        private bool _updatedThisFrame;
        private Vector3 _lastFocusPos;

        public void SetSkyRig(SkyRig skyRig) => _skyRig = skyRig;

        public override void _ExitTree()
        {
            _develop?.Release();
            _develop = null;
        }

        public void ForceStorm(float amount) => _stormOverride = amount;

        public void ForceCloud(float amount) => _cloudOverride = amount;

        /// <summary>Back to the first morning.</summary>
        public void RestartClock()
        {
            Clock.day = 0;
            _lastClockDay = 0;
            SetHour(DesertClock.StartHour);
        }

        /// <summary>A shared screen draws the sun's casters twice instead of four times, and not as far (SplitLook).</summary>
        public void SetLightShadows(bool light)
        {
            _shadowReach = PryingEyes.SplitLook.ShadowReach(light);
            if (_skyRig?.SunLight != null)
                _skyRig.SunLight.DirectionalShadowMode = light ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Parallel4Splits;
        }

        public void SetHour(float hour, bool freeze = false)
        {
            float wrapped = ((hour % 24f) + 24f) % 24f;
            Clock.hour = wrapped;
            _inferredHour = wrapped;
            Frozen = freeze;
            _skyRig?.ClearExternalDrive();
            StepAtmosphere(_lastFocusPos, 0f, immediate: true);
        }

        public void RegisterMaterial(ShaderMaterial mat, AtmosphereMaterialRole role = AtmosphereMaterialRole.All)
        {
            ProceduralMaterials.RegisterAtmosphereMaterial(mat, role);
        }

        public override void _Ready()
        {
            _lastClockDay = Clock.day;
            BuildViewportOverlays();
            DiscoverSceneDependencies();
            StepAtmosphere(Vector3.Zero, 0f, immediate: true);
        }

        public override void _Process(double delta)
        {
            if (!_updatedThisFrame)
            {
                Camera3D cam = GetViewport()?.GetCamera3D();
                Vector3 focus = cam != null ? cam.GlobalPosition : _lastFocusPos;
                StepAtmosphere(focus, (float)delta, immediate: false);
            }
            _updatedThisFrame = false;
        }

        /// <summary>The other players' eyes in split screen (the first one is the viewport's camera).</summary>
        public List<Vector3> OtherEyes { get; } = new();

        public void UpdateAround(Vector3 playerPos, float dt)
        {
            _updatedThisFrame = true;
            _lastFocusPos = playerPos;
            StepAtmosphere(playerPos, dt, immediate: false);
        }

        private void BuildViewportOverlays()
        {
            _underwaterMat = ProceduralMaterials.CreateUnderwaterOverlay();
            if (_underwaterMat != null)
            {
                _underwaterQuad = new MeshInstance3D
                {
                    Name = "LakeUnderwaterOverlay",
                    Mesh = new QuadMesh { Size = new Vector2(2f, 2f) },
                    MaterialOverride = _underwaterMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    ExtraCullMargin = 16384f,
                    Visible = false
                };
                AddChild(_underwaterQuad);
            }

            _gradeMat = ProceduralMaterials.CreateGradeOverlay();
            if (_gradeMat != null)
            {
                _gradeLayer = new CanvasLayer
                {
                    Name = "DesertGradeLayer",
                    Layer = 0
                };
                _gradeRect = new ColorRect
                {
                    Name = "DesertGradeRect",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Material = _gradeMat,
                    Color = Colors.White
                };
                _gradeRect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                _gradeLayer.AddChild(_gradeRect);
                AddChild(_gradeLayer);
            }
        }

        private void DiscoverSceneDependencies()
        {
            Node parent = GetParent();
            if (parent == null) return;

            _skyRig ??= parent.GetNodeOrNull<SkyRig>("SkyRig");

            if (!_discoveredSceneMaterials)
            {
                bool foundTerrain = false;
                if (parent.GetNodeOrNull<ChunkStreamer>("TerrainStreamer")?.ChunkMaterial is ShaderMaterial terrainMat)
                {
                    ProceduralMaterials.RegisterAtmosphereMaterial(terrainMat, AtmosphereMaterialRole.Terrain);
                    foundTerrain = true;
                }

                if (parent.GetNodeOrNull<Node3D>("Sites") is Node3D sites)
                {
                    foreach (Node child in sites.GetChildren())
                    {
                        if (child is MeshInstance3D mi && mi.MaterialOverride is ShaderMaterial lakeMat && child.Name.ToString().StartsWith("Lake_"))
                            ProceduralMaterials.RegisterAtmosphereMaterial(lakeMat, AtmosphereMaterialRole.Lake);
                    }
                }

                _discoveredSceneMaterials = foundTerrain;
            }
        }

        private void StepAtmosphere(Vector3 focusPos, float dt, bool immediate)
        {
            DiscoverSceneDependencies();

            Camera3D cam = GetViewport()?.GetCamera3D();
            Vector3 eyePos = cam != null ? cam.GlobalPosition : focusPos + Vector3.Up * 1.6f;

            int seed = SeedOverride ?? DesertWorld.Seed;
            bool externalDrive = _skyRig != null && _skyRig.DrivenExternally;

            if (!externalDrive && !Frozen && !Underground && dt > 0f)
            {
                int prevDay = Clock.day;
                Clock.Advance(dt);
                if (Clock.day > prevDay)
                {
                    _lastClockDay = Clock.day;
                    OnDayRollover?.Invoke(Day);
                }
            }

            SkyState s;
            if (externalDrive)
            {
                s = BuildStateFromSkyRig(_skyRig);
            }
            else
            {
                s = DesertClock.Evaluate(Clock.hour);
                _inferredHour = Clock.hour;
            }
            SkyState = s;

            // Underwater check at camera eye position
            DesertLake activeLake = default;
            float lakeDepth = 0f;
            bool underwater = DesertWorld.LakeAt(eyePos.X, eyePos.Z, out activeLake, out lakeDepth) &&
                eyePos.Y < activeLake.Surface &&
                eyePos.Y >= activeLake.Surface - lakeDepth - 0.35f;
            Underwater = underwater;

            // split screen: the veil shows in any view whose eye is under (the shader drops it for the others)
            bool veil = underwater;
            for (int i = 0; i < OtherEyes.Count && !veil; i++)
            {
                Vector3 other = OtherEyes[i];
                veil = DesertWorld.LakeAt(other.X, other.Z, out activeLake, out lakeDepth) &&
                    other.Y < activeLake.Surface && other.Y >= activeLake.Surface - lakeDepth - 0.35f;
            }

            if (_underwaterQuad != null && _underwaterMat != null)
            {
                _underwaterQuad.Visible = veil;
                if (veil)
                {
                    _underwaterMat.SetShaderParameter("_LakeVolume", new Vector4(activeLake.X, activeLake.Surface, activeLake.Z, activeLake.ShoreTurn));
                    _underwaterMat.SetShaderParameter("_LakeRadii", new Vector4(1f / activeLake.RadiusX, 1f / activeLake.RadiusZ, 0f, 0f));
                }
            }

            // 12 m overhead ceiling raycast every 0.12 s
            _coveredTimer -= dt;
            if (immediate || _coveredTimer <= 0f)
            {
                _coveredTimer = 0.12f;
                _covered = !underwater && CheckRoofOver(eyePos);
            }

            float targetIndoor = _covered || Underground ? 1f : 0f;
            IndoorBlend = immediate || Underground ? targetIndoor : Mathf.MoveToward(IndoorBlend, targetIndoor, dt / 0.75f);
            float k = IndoorBlend * IndoorBlend * (3f - 2f * IndoorBlend);

            // Evaluate DesertWeather modulated by desert biome weight
            float evalHour = externalDrive ? _inferredHour : Clock.hour;
            WeatherState wx = DesertWeather.Evaluate(seed, Clock.day, evalHour, s.daylight);
            BiomeMix biome = DesertBiomes.At(eyePos.X, eyePos.Z, seed);
            if (_stormOverride >= 0f)
                wx = DesertWeather.WithStorm(wx, _stormOverride, s.daylight);
            else if (wx.storm > 0f)
                wx = DesertWeather.WithStorm(wx, wx.storm * biome.Desert, s.daylight);

            Weather = wx;
            StormIntensity = wx.storm;
            _nightFactor = 1f - SmoothStep(0.05f, 0.45f, s.daylight);
            Facades.FacadeKit.SetNight(_nightFactor);          // the windows of the buildings light up

            // Sun-facing EV adaptation (eye darkens slightly when looking directly toward sun in clear air)
            float facing = 0f;
            if (cam != null && k < 0.5f)
            {
                Vector3 fwd = -cam.GlobalTransform.Basis.Z;
                float toward = fwd.X * s.sunX + fwd.Y * s.sunY + fwd.Z * s.sunZ;
                facing = SmoothStep(0.70f, 0.995f, toward) *
                    Mathf.Clamp(s.sunHeight * 6f + 0.35f, 0f, 1f) *
                    (1f - wx.sand) *
                    Mathf.Clamp(s.sunIntensity * 3f, 0f, 1f);
            }
            _sunAdapt = (immediate || Frozen) ? facing : Mathf.MoveToward(_sunAdapt, facing, dt * (facing > _sunAdapt ? 1.6f : 0.55f));

            // Grade calculation (DesertGrade blended with indoor grade)
            Grade g = Grade.Lerp(DesertGrade.Outdoors(s, wx), IndoorLook, k);
            CurrentGrade = g;

            // Shadow distance hysteresis: 220m outdoors vs 85m indoors
            if (k > 0.9f) _shadowIndoor = true;
            else if (k < 0.5f) _shadowIndoor = false;
            float targetShadowDist = (_shadowIndoor ? IndoorShadowRange : OutdoorShadowRange) * ShadowRangeScale * _shadowReach;

            // Atmosphere palette + storm dust tint + ice biome mist
            float gain = Mathf.Lerp(1f, DaySkyGain, s.daylight);
            float zenithGain = Mathf.Lerp(1f, DayZenithGain, s.daylight);
            float cloudGain = Mathf.Lerp(1f, DayCloudGain, s.daylight);
            float dustMul = 0.12f + 0.88f * s.daylight;
            Rgb dust = new Rgb(0.80f * dustMul, 0.58f * dustMul, 0.36f * dustMul);
            Rgb horizonRgb = Rgb.Lerp(s.horizon, dust, wx.sand * 0.8f);
            Rgb fogRgb = Rgb.Lerp(s.fog, dust * 0.92f, wx.sand * 0.8f);
            Rgb zenithRgb = Rgb.Lerp(s.zenith, dust * 0.8f, wx.sand * 0.55f);

            float tintK = s.daylight * (1f - s.twilight);
            if (biome.Ice > 0.001f)
            {
                float mistScale = 0.16f + s.daylight * 0.84f;
                Rgb coldMist = new Rgb(0.43f * mistScale, 0.57f * mistScale, 0.74f * mistScale);
                fogRgb = Rgb.Lerp(fogRgb, coldMist, biome.Ice * 0.56f);
                horizonRgb = Rgb.Lerp(horizonRgb, coldMist, biome.Ice * 0.37f);
                zenithRgb = Rgb.Lerp(zenithRgb, new Rgb(0.12f * s.daylight, 0.30f * s.daylight, 0.60f * s.daylight), biome.Ice * tintK * 0.32f);
            }

            Color horizonCol = ToScaledColor(horizonRgb, gain);
            Color zenithCol = ToScaledColor(zenithRgb, zenithGain);
            Color hazeCol = ToScaledColor(fogRgb, gain);          // the haze on the sky's horizon
            Color fogCol = hazeCol.Lerp(InFog, k);                 // the fog on things
            if (cam != null) fogCol = TintFog(fogCol, -cam.GlobalTransform.Basis.Z, s, wx.sand, k);
            float fogDensity = Mathf.Lerp(s.fogDensity * wx.fogMul * FogScale, InFogDensity, k);

            float cloudy = _cloudOverride >= 0f
                ? _cloudOverride
                : 0.27f + 0.08f * Mathf.Sin(Clock.day * 1.7f + 0.6f);
            Rgb cloudRgb = Rgb.Lerp(new Rgb(0.10f, 0.11f, 0.16f), new Rgb(0.95f, 0.93f, 0.90f), s.daylight);
            cloudRgb = Rgb.Lerp(cloudRgb, new Rgb(1.0f, 0.62f, 0.45f), s.twilight * 0.7f);

            _cloudShadowOut = CloudShadowStrength * s.daylight * (1f - wx.sand) * (1f - k);
            float timeSec = Time.GetTicksMsec() * 0.001f;

            var u = new AtmosphereUniformState
            {
                Horizon = new Vector4(horizonCol.R, horizonCol.G, horizonCol.B, 1f),
                Zenith = new Vector4(zenithCol.R, zenithCol.G, zenithCol.B, 1f),
                Fog = new Vector4(hazeCol.R, hazeCol.G, hazeCol.B, 1f),
                SceneFog = Linear(fogCol),
                SunDir = new Vector4(s.sunX, s.sunY, s.sunZ, Mathf.Clamp(s.sunHeight * 6f + 0.35f, 0f, 1f)),
                SunColor = new Vector4(s.sunColor.r, s.sunColor.g, s.sunColor.b, 1f),
                MoonDir = new Vector4(s.moonX, s.moonY, s.moonZ, Mathf.Clamp(-s.sunHeight * 6f + 0.35f, 0f, 1f)),
                Cloud = new Vector4(cloudRgb.r * cloudGain, cloudRgb.g * cloudGain, cloudRgb.b * cloudGain, cloudy),
                CloudShadow = new Vector4(0f, 0f, _cloudShadowOut, cloudy),
                Params = new Vector4(s.stars * (1f - wx.sand), timeSec, s.twilight, 1f - wx.sand),
                SunGlow = SunGlow,
                Night = _nightFactor,
                Wind = wx.wind,
                FogDensity = fogDensity,
                LakeRefraction = 1f
            };

            var lakes = DesertWorld.Lakes;
            u.LakeCount = Math.Min(lakes.Count, 2);
            if (u.LakeCount > 0)
            {
                DesertLake l0 = lakes[0];
                u.Lake0 = new Vector4(l0.X, l0.Z, 1f / l0.RadiusX, 1f / l0.RadiusZ);
                u.LakeLevels.X = l0.Surface;
                u.LakeLevels.Z = l0.ShoreTurn;
            }
            if (u.LakeCount > 1)
            {
                DesertLake l1 = lakes[1];
                u.Lake1 = new Vector4(l1.X, l1.Z, 1f / l1.RadiusX, 1f / l1.RadiusZ);
                u.LakeLevels.Y = l1.Surface;
                u.LakeLevels.W = l1.ShoreTurn;
            }

            if (_skyRig != null)
            {
                if (externalDrive)
                {
                    _skyRig.BroadcastUniformsOnly(u);
                    if (_skyRig.SunLight != null)
                    {
                        float easeSpeed = 40f;
                        _skyRig.SunLight.DirectionalShadowMaxDistance = immediate
                            ? targetShadowDist
                            : Mathf.MoveToward(_skyRig.SunLight.DirectionalShadowMaxDistance, targetShadowDist, easeSpeed * Mathf.Max(0.001f, dt));
                    }
                    if (_skyRig.WorldEnvironment?.Environment is Godot.Environment env)
                    {
                        env.GlowEnabled = true;
                        env.GlowHdrThreshold = g.bloomThreshold;
                        env.GlowIntensity = g.bloom * (1f - wx.storm * 0.55f) * 0.45f * BloomScale;
                    }
                }
                else
                {
                    bool sunUp = s.sunIntensity >= s.moonIntensity;
                    float dayLight = Mathf.Lerp(1f, DayLightScale, SmoothStep(0.30f, 0.85f, s.sunHeight) * s.daylight);
                    float inten = sunUp
                        ? s.sunIntensity * SunMax * wx.sunMul * dayLight
                        : s.moonIntensity * 3.2f * (0.5f + 0.5f * wx.sunMul);
                    Color activeCol = ToColor(sunUp ? s.sunColor : s.moonColor);
                    Vector3 activeDir = sunUp ? new Vector3(s.sunX, s.sunY, s.sunZ) : new Vector3(s.moonX, s.moonY, s.moonZ);

                    float bloomInt = g.bloom * (1f - wx.storm * 0.55f) * 0.45f * BloomScale;

                    _skyRig.ApplyAtmosphere(
                        activeDir,
                        activeCol,
                        inten,
                        sunUp ? 0.95f : 0.60f,
                        targetShadowDist,
                        45f,
                        zenithCol,
                        horizonCol,
                        fogCol,
                        fogDensity,
                        Colors.Black,               // the ambient light is the hemisphere below
                        0f,
                        0f,
                        bloomInt,
                        g.bloomThreshold,
                        u,
                        focusPos,
                        dt,
                        immediate);
                    // Unity's trilight: the clock's three colours, dimmed with the high sun, the rooms' own indoors
                    _skyRig.ApplyHemisphereAmbient(
                        Ambient(s.ambientSky, dayLight, InSky, k),
                        Ambient(s.ambientEquator, dayLight, InEquator, k),
                        Ambient(s.ambientGround, dayLight, InGround, k));
                }
            }
            else
            {
                ProceduralMaterials.ApplyAtmosphereToAll(u);
            }

            // Exposure, grading and the filmic curve are one develop pass over the HDR scene, as in Unity's post
            // processing (filmic_grade.glsl); the environment passes its result through
            float ev = Mathf.Lerp(s.exposure - SunAdaptEV * _sunAdapt - 0.24f * biome.Ice * tintK, -0.1f, k);
            float stops = PostExposureBase + ev + BrightnessEv;
            var toneEnv = _skyRig?.WorldEnvironment?.Environment;
            if (toneEnv != null)
            {
                if (FilmicGradeEffect.IsSupported)
                {
                    if (_develop == null)
                    {
                        _develop = new FilmicGradeEffect();
                        _skyRig.WorldEnvironment.Compositor = new Compositor
                        {
                            CompositorEffects = new Godot.Collections.Array<CompositorEffect> { _develop }
                        };
                    }
                    _develop.Set(stops, g.contrast, g.saturation, g.balance,
                        new Color(g.filter.r, g.filter.g, g.filter.b).SrgbToLinear(),
                        new Color(g.shadows.r, g.shadows.g, g.shadows.b),
                        new Color(g.highlights.r, g.highlights.g, g.highlights.b),
                        Mathf.Clamp(g.vignette * VignetteScale, 0f, 1f), VignetteSmoothness);
                    toneEnv.TonemapMode = Godot.Environment.ToneMapper.Linear;
                    toneEnv.TonemapExposure = 1f;
                    toneEnv.GlowBloom = 0f;
                    float over = Mathf.Pow(2f, stops) * new Color(g.bloomThreshold, 0f, 0f).SrgbToLinear().R;
                    toneEnv.GlowHdrThreshold = Mathf.Clamp(Filmic(over), 0.6f, 0.99f);
                }
                else
                {
                    toneEnv.TonemapMode = Godot.Environment.ToneMapper.Aces;
                    toneEnv.TonemapExposure = Mathf.Clamp(Mathf.Pow(2f, stops), 0.2f, 4f);
                    toneEnv.AdjustmentEnabled = true;
                    toneEnv.AdjustmentContrast = Mathf.Clamp(1f + g.contrast / 100f, 0.5f, 1.8f);
                    toneEnv.AdjustmentSaturation = Mathf.Clamp(1f + g.saturation / 100f, 0.2f, 1.8f);
                    toneEnv.GlowBloom = 0.08f;
                    toneEnv.GlowHdrThreshold = Mathf.Clamp(g.bloomThreshold, 0.8f, 2.0f);
                }
                toneEnv.FogSkyAffect = 0f;                       // the sky draws its own haze
                toneEnv.BackgroundMode = Underground ? Godot.Environment.BGMode.Color : Godot.Environment.BGMode.Sky;
                toneEnv.BackgroundColor = new Color(0.012f, 0.010f, 0.009f);
            }
            if (Underground && _skyRig?.SunLight != null) _skyRig.SunLight.Visible = false;

            // film grain over the finished frame
            if (_gradeMat != null)
            {
                _gradeMat.SetShaderParameter("_Grain", g.grain * GrainScale);
                _gradeMat.SetShaderParameter("_TimeSec", timeSec);
            }
        }

        public bool CheckRoofOver(Vector3 eyePos)
        {
            World3D world = GetWorld3D();
            PhysicsDirectSpaceState3D space = world?.DirectSpaceState;
            if (space == null) return false;

            Vector3 from = eyePos + Vector3.Up * 0.35f;
            Vector3 to = from + Vector3.Up * 12.0f;
            using var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.HitFromInside = false;
            var hit = space.IntersectRay(query);
            return hit != null && hit.Count > 0;
        }

        private SkyState BuildStateFromSkyRig(SkyRig rig)
        {
            Vector3 sDir = rig.LastSunDirection;
            float sinEl = Mathf.Clamp(sDir.Y, -1f, 1f);
            float daylight = SmoothStep(-0.06f, 0.30f, sinEl);
            float twilight = Mathf.Clamp(1f - Mathf.Abs(sinEl - 0.02f) / 0.26f, 0f, 1f);
            float night = Mathf.Clamp(1f - SmoothStep(-0.20f, 0.06f, sinEl), 0f, 1f);
            float sunIntensity = SmoothStep(-0.03f, 0.22f, sinEl) * Mathf.Lerp(0.55f, 1f, SmoothStep(0.05f, 0.6f, sinEl));
            float moonIntensity = SmoothStep(0.02f, 0.30f, -sinEl) * 0.16f;

            // Approximate hour from sun elevation/x for weather determinism when externally driven
            float approxSin = Mathf.Clamp(sinEl / 0.94f, -1f, 1f);
            float ph = sDir.X >= 0f ? Mathf.Asin(approxSin) : Mathf.Pi - Mathf.Asin(approxSin);
            _inferredHour = ((DesertClock.Sunrise + ph / Mathf.Tau * 24f) % 24f + 24f) % 24f;

            return new SkyState
            {
                hour = _inferredHour,
                sunHeight = sinEl,
                daylight = daylight,
                twilight = twilight,
                night = night,
                sunX = sDir.X,
                sunY = sDir.Y,
                sunZ = sDir.Z,
                moonX = -sDir.X,
                moonY = -sDir.Y,
                moonZ = -sDir.Z,
                sunIntensity = sunIntensity,
                moonIntensity = moonIntensity,
                stars = rig.LastStarIntensity,
                fogDensity = rig.LastFogDensity,
                exposure = Mathf.Lerp(0.15f, -0.90f, daylight),
                sunColor = FromColor(rig.LastSunColor),
                moonColor = new Rgb(0.55f, 0.66f, 1f),
                horizon = FromColor(rig.LastHorizon),
                zenith = FromColor(rig.LastZenith),
                fog = FromColor(rig.LastFogColor),
                ambientSky = Rgb.Lerp(new Rgb(0.05f, 0.066f, 0.12f), new Rgb(0.46f, 0.58f, 0.82f), daylight),
                ambientEquator = Rgb.Lerp(new Rgb(0.038f, 0.048f, 0.088f), new Rgb(0.60f, 0.54f, 0.43f), daylight),
                ambientGround = Rgb.Lerp(new Rgb(0.020f, 0.022f, 0.038f), new Rgb(0.34f, 0.27f, 0.19f), daylight)
            };
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp((x - a) / (b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static Rgb FromColor(Color c) => new Rgb(c.R, c.G, c.B);
        private static Color Ambient(Rgb outdoors, float dayLight, Color indoors, float k) =>
            new Color(outdoors.r * dayLight, outdoors.g * dayLight, outdoors.b * dayLight).Lerp(indoors, k).SrgbToLinear();

        private static Vector3 Linear(Color c)
        {
            Color l = c.SrgbToLinear();
            return new Vector3(l.R, l.G, l.B);
        }

        // the filmic curve's tone fit, for thresholds
        private static float Filmic(float x) =>
            (x * (x + 0.0245786f) - 0.000090537f) / (x * (0.983729f * x + 0.4329510f) + 0.238081f);

        // DesertSky.TintFog: towards the sun the fog takes the same glow as the sky's horizon, so the far sand stays
        // joined to it
        private static Color TintFog(Color fog, Vector3 fwd, in SkyState s, float sand, float k)
        {
            float hl = Mathf.Sqrt(fwd.X * fwd.X + fwd.Z * fwd.Z);
            if (hl <= 0.05f) return fog;
            float sd = Mathf.Clamp((fwd.X * s.sunX + fwd.Z * s.sunZ) / hl, 0f, 1f), clear = 1f - sand;
            float hiSun = Mathf.Clamp(s.sunHeight * 2.2f, 0f, 1f);
            float haloW = Mathf.Clamp((Mathf.Pow(sd, Mathf.Lerp(5f, 9f, hiSun)) * 0.50f + Mathf.Pow(sd, 36f) * 0.40f)
                * Mathf.Clamp(s.sunHeight * 6f + 0.35f, 0f, 1f) * (0.35f + 0.65f * clear) * (1f - k) * SunGlow, 0f, 1f);
            float rim = sd * sd * s.twilight * 0.45f * clear * (1f - k) * SunGlow;
            return new Color(
                Mathf.Lerp(fog.R, s.sunColor.r, haloW) + s.sunColor.r * rim,
                Mathf.Lerp(fog.G, s.sunColor.g, haloW) + s.sunColor.g * rim,
                Mathf.Lerp(fog.B, s.sunColor.b, haloW) + s.sunColor.b * rim);
        }

        private static Color ToColor(Rgb c) => new Color(Mathf.Clamp(c.r, 0f, 1f), Mathf.Clamp(c.g, 0f, 1f), Mathf.Clamp(c.b, 0f, 1f));
        private static Color ToScaledColor(Rgb c, float g) => new Color(c.r * g, c.g * g, c.b * g);
    }
}
