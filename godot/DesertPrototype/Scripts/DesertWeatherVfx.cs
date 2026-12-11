using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// M5: Atmospheric desert VFX — wind sand streaks, storm dust clouds, ice snow flurries,
    /// spindrift dune-crest plumes, swirling sand dust devils, dynamic night campfires (4 nearest
    /// lights + smoke + embers), boot footprints (desert_print.gdshader w/ fallback), and
    /// footstep/landing sand puffs subscribing to DesertMotionEvents.
    /// </summary>
    public partial class DesertWeatherVfx : Node3D
    {
        private const int MaxPrints = 96;
        private const float PrintLife = 80f;
        private const int MaxCrests = 7;
        private const int FiresPerPlayer = 4, MaxFireSlots = 16;

        private struct CrestPlume
        {
            public Vector3 Pos;
            public Vector2 Perp;
            public float Life;
            public float Len;
        }

        private sealed class FireSlot
        {
            public bool Used;
            public Vector3 Pos;
            public OmniLight3D Light;
            public CpuParticles3D Smoke;
            public CpuParticles3D Sparks;
        }

        private struct PrintEntry
        {
            public MeshInstance3D Mesh;
            public StandardMaterial3D FallbackMat;
            public ShaderMaterial ShaderMat;
            public float BornSec;
            public bool Alive;
        }

        public IDesertAtmosphereState Atmosphere { get; set; }
        public IDesertWorldServices World { get; set; }
        public Func<Vector3> GetFocusPosition { get; set; }
        public Func<Vector3> GetFocusForward { get; set; }
        /// <summary>Split screen, players 2-4: an extra copy with only what hangs in the air around them.</summary>
        public bool AirOnly { get; init; }
        public int Seed { get; init; } = 20261119;
        public Func<bool> IsIndoor { get; set; }
        /// <summary>The other players: campfires burn near them too, and their boots print their own way.</summary>
        public List<(Vector3 At, Vector3 Forward)> Others { get; } = new();
        private bool Indoor => IsIndoor?.Invoke() ?? (Atmosphere != null && Atmosphere.Indoor);

        public bool DustDevilActive => _devilActive;
        public Vector3 DustDevilPosition => _devilPos;
        public int BurningFiresCount { get; private set; }
        public int AlivePrintsCount { get; private set; }

        public bool NearestBurningFire(Vector3 from, out Vector3 firePos, out float nightIntensity)
        {
            firePos = Vector3.Zero;
            nightIntensity = Atmosphere != null ? Atmosphere.Night : 0f;
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < MaxFireSlots; i++)
            {
                if (!_fireSlots[i].Used) continue;
                float d2 = _fireSlots[i].Pos.DistanceSquaredTo(from);
                if (d2 < best)
                {
                    best = d2;
                    firePos = _fireSlots[i].Pos;
                    found = true;
                }
            }
            return found;
        }

        private DesertMotionEvents _motionEvents;
        private CpuParticles3D _streaks;
        private CpuParticles3D _clouds;
        private CpuParticles3D _snow;
        private readonly CpuParticles3D[] _veils = new CpuParticles3D[MaxCrests];
        private ShaderMaterial _veilMat;
        private StandardMaterial3D _devilMat;
        private CpuParticles3D _devilPs;
        private StandardMaterial3D _streakMat;
        private StandardMaterial3D _cloudMat;
        private StandardMaterial3D _puffMat;
        private Shader _printShader;

        private readonly List<CrestPlume> _crests = new();
        private float _crestSearchTimer = 0.5f;

        private bool _devilActive = false;
        private Vector3 _devilPos;
        private float _devilHeading = 0f;
        private float _devilSpeed = 3f;
        private float _devilAge = 0f;
        private float _devilLife = 80f;
        private float _devilNextTimer = 25f;

        private readonly FireSlot[] _fireSlots = new FireSlot[MaxFireSlots];
        private readonly List<Vector3> _discoveredFires = new();
        private readonly List<PropItem> _scatterScratch = new(128);
        private readonly HashSet<(int cx, int cz)> _scannedFireChunks = new();

        private readonly PrintEntry[] _prints = new PrintEntry[MaxPrints];
        private int _printCursor = 0;
        private bool _printRight = false;
        private float _timeSec = 0f;
        private Random _rng;

        public override void _Ready()
        {
            _streakMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.84f, 0.66f, 0.44f, 0.2f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };
            _cloudMat = SoftSprites.Material(new Color(0.85f, 0.68f, 0.45f, 0.16f));
            _puffMat = SoftSprites.Material(new Color(0.94f, 0.83f, 0.66f, 0.55f));

            _printShader = AssetLoader.LoadShaderOrNull("res://Shaders/desert_print.gdshader");

            _rng = new Random(Seed);
            BuildDustSystems();
            BuildDevilSystem();
            if (AirOnly) return;
            BuildFireSlots();
            BuildPrintPool();
        }

        /// <summary>Which cameras see what is in the air around this player (render layers).</summary>
        public void ShowAirTo(uint layers)
        {
            foreach (CpuParticles3D air in new[] { _streaks, _clouds, _snow, _devilPs })
                if (air != null) air.Layers = layers;
            foreach (CpuParticles3D veil in _veils)
                if (veil != null) veil.Layers = layers;
        }

        public void BindMotionEvents(DesertMotionEvents events)
        {
            if (_motionEvents != null)
            {
                _motionEvents.OnFootstep -= HandleFootstep;
                _motionEvents.OnLanded -= HandleLanded;
            }
            _motionEvents = events;
            if (_motionEvents != null)
            {
                _motionEvents.OnFootstep += HandleFootstep;
                _motionEvents.OnLanded += HandleLanded;
            }
        }

        public override void _ExitTree()
        {
            BindMotionEvents(null);
        }

        private void BuildDustSystems()
        {
            _streaks = new CpuParticles3D
            {
                Name = "DustStreaks",
                Amount = 600,
                Lifetime = 1.6f,
                Emitting = false,
                LocalCoords = false,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(16f, 4.5f, 6f),
                // a grain drawn as a short thread along its flight (Y is turned to the velocity)
                Mesh = new BoxMesh { Size = new Vector3(0.012f, 0.24f, 0.012f) },
                MaterialOverride = _streakMat,
                ParticleFlagAlignY = true,
                Spread = 5f,
                Gravity = Vector3.Zero,
                InitialVelocityMin = 8f,
                InitialVelocityMax = 18f
            };
            AddChild(_streaks);

            _clouds = new CpuParticles3D
            {
                Name = "DustClouds",
                Amount = 90,
                Lifetime = 3.5f,
                Emitting = false,
                LocalCoords = false,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(26f, 1.8f, 10f),
                Gravity = Vector3.Zero,
                InitialVelocityMin = 4f,
                InitialVelocityMax = 9f
            };
            SoftSprites.Dress(_clouds, _cloudMat, new Vector2(7.5f, 4.4f), 0.7f, 1.4f, turned: false);
            AddChild(_clouds);

            _snow = new CpuParticles3D
            {
                Name = "SnowFlurries",
                Amount = 140,
                Lifetime = 3.6f,
                Emitting = false,
                LocalCoords = false,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(14f, 5f, 14f),
                Gravity = new Vector3(0f, -1.6f, 0f),
                InitialVelocityMin = 0.5f,
                InitialVelocityMax = 1.8f
            };
            SoftSprites.Dress(_snow, SoftSprites.Material(new Color(0.90f, 0.95f, 1f, 0.85f)), new Vector2(0.11f, 0.11f), 1f, 1f);
            AddChild(_snow);

            // the veils that blow off the dune crests: one for each crest followed, long soft streaks along the wind
            _veilMat = SoftSprites.Streak(new Color(0.95f, 0.74f, 0.46f, 0.16f), SoftSprites.Veil);
            for (int i = 0; i < MaxCrests; i++)
            {
                var veil = new CpuParticles3D
                {
                    Name = $"SandVeil_{i}",
                    Amount = 80,
                    Lifetime = 3.2f,
                    LifetimeRandomness = 0.25f,
                    Emitting = false,
                    LocalCoords = false,
                    EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                    ParticleFlagAlignY = true,
                    Direction = new Vector3(0f, 0.12f, -1f),
                    Spread = 7f,
                    Gravity = new Vector3(0f, -0.15f, 0f),
                    InitialVelocityMin = 3f,
                    InitialVelocityMax = 6f
                };
                SoftSprites.Dress(veil, _veilMat, new Vector2(1.1f, 3.4f), 0.7f, 1.6f, turned: false);
                AddChild(veil);
                _veils[i] = veil;
            }
        }

        private void BuildDevilSystem()
        {
            // a column of puffs that widens as it climbs; the whole of it is spun (particles in its own space)
            _devilMat = SoftSprites.Material(new Color(0.82f, 0.64f, 0.42f, 0.34f));
            _devilPs = new CpuParticles3D
            {
                Name = "DustDevil",
                Amount = 170,
                Lifetime = 4.2f,
                Emitting = false,
                LocalCoords = true,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring,
                EmissionRingAxis = Vector3.Up,
                EmissionRingRadius = 1.7f,
                EmissionRingInnerRadius = 0.5f,
                EmissionRingHeight = 0.6f,
                Direction = Vector3.Up,
                Spread = 11f,
                InitialVelocityMin = 4.5f,
                InitialVelocityMax = 7.5f,
                Gravity = Vector3.Zero
            };
            SoftSprites.Dress(_devilPs, _devilMat, new Vector2(2.4f, 2.4f), 0.55f, 2.3f);
            AddChild(_devilPs);
        }

        private void BuildFireSlots()
        {
            var smokeMat = SoftSprites.Material(new Color(0.34f, 0.31f, 0.29f, 0.45f));
            var sparkMat = SoftSprites.Material(new Color(1f, 0.46f, 0.1f, 1f), additive: true);

            for (int i = 0; i < MaxFireSlots; i++)
            {
                var light = new OmniLight3D
                {
                    Name = $"CampfireLight_{i}",
                    LightColor = new Color(1f, 0.55f, 0.22f),
                    LightEnergy = 0f,
                    OmniRange = 26f,
                    OmniAttenuation = 2f,
                    Visible = false
                };
                AddChild(light);

                var smoke = new CpuParticles3D
                {
                    Name = $"CampfireSmoke_{i}",
                    Amount = 26,
                    Lifetime = 4.5f,
                    Emitting = false,
                    LocalCoords = false,
                    Direction = Vector3.Up,
                    Spread = 12f,
                    InitialVelocityMin = 0.4f,
                    InitialVelocityMax = 0.8f,
                    Gravity = Vector3.Zero
                };
                SoftSprites.Dress(smoke, smokeMat, new Vector2(0.75f, 0.75f), 0.7f, 3.2f);
                AddChild(smoke);

                var sparks = new CpuParticles3D
                {
                    Name = $"CampfireSparks_{i}",
                    Amount = 18,
                    Lifetime = 1.2f,
                    LifetimeRandomness = 0.4f,
                    Emitting = false,
                    LocalCoords = false,
                    EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
                    EmissionSphereRadius = 0.18f,
                    Direction = Vector3.Up,
                    Spread = 24f,
                    InitialVelocityMin = 0.8f,
                    InitialVelocityMax = 2.2f,
                    Gravity = new Vector3(0f, 0.25f, 0f)
                };
                SoftSprites.Dress(sparks, sparkMat, new Vector2(0.09f, 0.09f), 1f, 0.5f);
                AddChild(sparks);

                _fireSlots[i] = new FireSlot { Light = light, Smoke = smoke, Sparks = sparks };
            }
        }

        private void BuildPrintPool()
        {
            var quad = new QuadMesh { Size = new Vector2(0.28f, 0.44f), Orientation = QuadMesh.OrientationEnum.Y };
            for (int i = 0; i < MaxPrints; i++)
            {
                Material mat;
                ShaderMaterial sm = null;
                StandardMaterial3D fm = null;
                if (_printShader != null)
                {
                    sm = ProceduralMaterials.CreatePrint(_printShader);   // one each (own age), lit by the sun
                    mat = sm;
                }
                else
                {
                    fm = new StandardMaterial3D
                    {
                        AlbedoColor = new Color(0.45f, 0.34f, 0.22f, 0.45f),
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                        Roughness = 0.98f
                    };
                    mat = fm;
                }

                var mi = new MeshInstance3D
                {
                    Name = $"Print_{i}",
                    Mesh = quad,
                    MaterialOverride = mat,
                    Visible = false
                };
                AddChild(mi);
                _prints[i] = new PrintEntry { Mesh = mi, FallbackMat = fm, ShaderMat = sm };
            }
        }

        public bool NearestBurningFire(Vector3 from, out Vector3 pos)
        {
            pos = Vector3.Zero;
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < MaxFireSlots; i++)
            {
                FireSlot f = _fireSlots[i];
                if (!f.Used || !f.Light.Visible) continue;
                float d2 = f.Pos.DistanceSquaredTo(from);
                if (d2 < best)
                {
                    best = d2;
                    pos = f.Pos;
                    found = true;
                }
            }
            return found;
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _timeSec += dt;
            Vector3 p = GetFocusPosition != null ? GetFocusPosition() : GlobalPosition;
            Vector3 fwd = GetFocusForward != null ? GetFocusForward() : Vector3.Forward;

            UpdateWeatherDust(p, dt);
            UpdateSpindrift(p, fwd, dt);
            UpdateDustDevil(p, fwd, dt);
            if (AirOnly) return;
            UpdateNightCampfires(p);
            UpdatePrints();
        }

        private void UpdateWeatherDust(Vector3 p, float dt)
        {
            float wind = Atmosphere != null ? Atmosphere.WindIntensity : 0.2f;
            float storm = Atmosphere != null ? Atmosphere.StormIntensity : 0f;
            float daylight = Atmosphere != null ? Atmosphere.Daylight : 1f;
            bool indoor = Indoor;
            Vector2 w2 = Atmosphere != null && Atmosphere.WindDirection.LengthSquared() > 0.001f
                ? Atmosphere.WindDirection.Normalized()
                : new Vector2(0.85f, 0.52f);
            Vector3 wd = new Vector3(w2.X, 0f, w2.Y);

            var climate = DesertBiomes.At(p.X, p.Z, DesertWorld.Seed);
            float lit = Math.Clamp(daylight * 0.85f + 0.15f, 0.08f, 1f);
            // they come up with the wind, as in Unity's, instead of being there at once at full strength
            _streakMat.AlbedoColor = new Color(0.84f * lit, 0.66f * lit, 0.44f * lit, Math.Clamp((wind - 0.35f) * 0.45f + storm * 0.26f, 0f, 0.26f));
            _cloudMat.AlbedoColor = new Color(0.85f * lit, 0.68f * lit, 0.45f * lit, Math.Clamp(0.10f + storm * 0.22f, 0f, 0.36f));
            _puffMat.AlbedoColor = new Color(0.94f * lit, 0.83f * lit, 0.66f * lit, 0.55f);
            _devilMat.AlbedoColor = new Color(0.82f * lit, 0.64f * lit, 0.42f * lit, 0.34f);

            bool showStreaks = !indoor && climate.Desert > 0.25f && (wind > 0.35f || storm > 0.05f);
            _streaks.Emitting = showStreaks;
            if (showStreaks)
            {
                _streaks.GlobalPosition = p + new Vector3(-wd.X * 14f, 1.8f, -wd.Z * 14f);
                _streaks.Direction = wd;
                float spd = 4f + 24f * wind;
                _streaks.InitialVelocityMin = spd * 0.7f;
                _streaks.InitialVelocityMax = spd * 1.2f;
            }

            bool showClouds = !indoor && climate.Desert > 0.25f && (storm > 0.1f || wind > 0.65f);
            _clouds.Emitting = showClouds;
            if (showClouds)
            {
                _clouds.GlobalPosition = p + new Vector3(-wd.X * 22f, 0.8f, -wd.Z * 22f);
                _clouds.Direction = wd;
            }

            bool showSnow = !indoor && climate.Ice > 0.47f;
            _snow.Emitting = showSnow;
            if (showSnow)
            {
                _snow.GlobalPosition = p + Vector3.Up * 5.6f - wd * 3f;
                _snow.Direction = wd * 0.6f + Vector3.Down;
            }
        }

        private void UpdateSpindrift(Vector3 p, Vector3 fwd, float dt)
        {
            float wind = Atmosphere != null ? Atmosphere.WindIntensity : 0.2f;
            float storm = Atmosphere != null ? Atmosphere.StormIntensity : 0f;
            bool indoor = Indoor;
            Vector2 w2 = Atmosphere != null && Atmosphere.WindDirection.LengthSquared() > 0.001f
                ? Atmosphere.WindDirection.Normalized()
                : new Vector2(0.85f, 0.52f);
            Vector3 wd = new Vector3(w2.X, 0f, w2.Y);

            bool active = !indoor && wind > 0.12f && storm < 0.5f &&
                          DesertBiomes.At(p.X, p.Z, DesertWorld.Seed).Desert > 0.55f;

            for (int i = _crests.Count - 1; i >= 0; i--)
            {
                CrestPlume c = _crests[i];
                c.Life -= dt;
                if (c.Life <= 0f || !active) _crests.RemoveAt(i);
                else _crests[i] = c;
            }

            // sand in the air is lit sand: the colour of the sand in the light there is, gold at noon and orange at dusk
            Color sun = Atmosphere != null ? Atmosphere.LightTint : Colors.White;
            float lit = Math.Clamp((Atmosphere != null ? Atmosphere.Daylight : 1f) * 0.9f + 0.1f, 0.06f, 1f);
            _veilMat.SetShaderParameter("tint", new Color(0.98f * sun.R * lit, 0.74f * sun.G * lit, 0.44f * sun.B * lit,
                Math.Clamp(0.17f + wind * 0.16f, 0f, 0.3f)));
            float speed = 2.5f + 8f * wind;
            var across = new Vector3(-w2.Y, 0f, w2.X);
            for (int i = 0; i < _veils.Length; i++)
            {
                CpuParticles3D veil = _veils[i];
                if (i >= _crests.Count)
                {
                    veil.Emitting = false;
                    continue;
                }
                CrestPlume c = _crests[i];
                veil.GlobalTransform = new Transform3D(new Basis(across, Vector3.Up, -wd), c.Pos + Vector3.Up * 0.25f);
                veil.EmissionBoxExtents = new Vector3(c.Len * 0.5f, 0.2f, 0.4f);
                veil.InitialVelocityMin = speed * 0.75f;
                veil.InitialVelocityMax = speed * 1.25f;
                veil.Emitting = true;
            }

            _crestSearchTimer -= dt;
            if (active && _crests.Count < MaxCrests && _crestSearchTimer <= 0f)
            {
                _crestSearchTimer = 1.5f;
                TryFindCrest(p, fwd, w2);
            }
        }

        private void TryFindCrest(Vector3 p, Vector3 fwd, Vector2 wd)
        {
            Vector3 flatFwd = new Vector3(fwd.X, 0f, fwd.Z);
            if (flatFwd.LengthSquared() < 0.01f) flatFwd = Vector3.Forward;
            flatFwd = flatFwd.Normalized();
            Vector2 perp = new Vector2(-wd.Y, wd.X);

            for (int k = 0; k < 6; k++)
            {
                float a = Mathf.DegToRad((float)(_rng.NextDouble() * 130.0 - 65.0));
                float dist = 45f + (float)_rng.NextDouble() * 165f;
                float ca = MathF.Cos(a), sa = MathF.Sin(a);
                float x = p.X + (flatFwd.X * ca - flatFwd.Z * sa) * dist;
                float z = p.Z + (flatFwd.X * sa + flatFwd.Z * ca) * dist;

                float best = float.MinValue;
                int bi = 0;
                for (int i = -12; i <= 12; i++)
                {
                    float h = DesertWorld.Height(x + wd.X * i * 2f, z + wd.Y * i * 2f);
                    if (h > best) { best = h; bi = i; }
                }
                if (bi < -10 || bi > 10) continue;

                float cx = x + wd.X * bi * 2f, cz = z + wd.Y * bi * 2f;
                float hu = DesertWorld.Height(cx - wd.X * 28f, cz - wd.Y * 28f);
                float hd = DesertWorld.Height(cx + wd.X * 28f, cz + wd.Y * 28f);
                if (!(best > hu + 0.5f && best > hd + 0.8f)) continue;

                _crests.Add(new CrestPlume
                {
                    Pos = new Vector3(cx, best, cz),
                    Perp = perp,
                    Life = 8f + (float)_rng.NextDouble() * 5f,
                    Len = 14f + (float)_rng.NextDouble() * 10f
                });
                return;
            }
        }

        private void UpdateDustDevil(Vector3 p, Vector3 fwd, float dt)
        {
            float daylight = Atmosphere != null ? Atmosphere.Daylight : 1f;
            float wind = Atmosphere != null ? Atmosphere.WindIntensity : 0.2f;
            float storm = Atmosphere != null ? Atmosphere.StormIntensity : 0f;
            bool indoor = Indoor;

            bool hot = daylight > 0.45f && storm < 0.25f && wind < 0.75f && !indoor;

            if (!_devilActive)
            {
                _devilPs.Emitting = false;
                _devilNextTimer -= dt;
                if (hot && _devilNextTimer <= 0f)
                {
                    _devilNextTimer = 4f;
                    Vector3 flatFwd = new Vector3(fwd.X, 0f, fwd.Z).Normalized();
                    float a0 = MathF.Atan2(flatFwd.Z, flatFwd.X);
                    float a = a0 + (float)(_rng.NextDouble() - 0.5) * 2.2f;
                    float dist = 160f + (float)_rng.NextDouble() * 220f;
                    float x = p.X + MathF.Cos(a) * dist;
                    float z = p.Z + MathF.Sin(a) * dist;
                    if (DesertWorld.DistToCathedral(x, z) > 150f)
                    {
                        _devilActive = true;
                        _devilPos = new Vector3(x, DesertWorld.Height(x, z), z);
                        _devilHeading = (float)(_rng.NextDouble() * Mathf.Tau);
                        _devilSpeed = 2.4f + (float)_rng.NextDouble() * 2.0f;
                        _devilAge = 0f;
                        _devilLife = 65f + (float)_rng.NextDouble() * 35f;
                    }
                }
                return;
            }

            _devilAge += dt;
            _devilHeading += MathF.Sin(_devilAge * 0.25f) * 0.45f * dt;
            _devilPos += new Vector3(MathF.Cos(_devilHeading), 0f, MathF.Sin(_devilHeading)) * (_devilSpeed * dt);
            _devilPos.Y = DesertWorld.Height(_devilPos.X, _devilPos.Z);
            _devilPs.GlobalPosition = _devilPos;
            _devilPs.Rotation = new Vector3(0f, _devilAge * 2.6f, 0f);
            _devilPs.Emitting = hot;

            if (!hot || _devilAge > _devilLife || _devilPos.DistanceSquaredTo(p) > 760f * 760f)
            {
                _devilActive = false;
                _devilPs.Emitting = false;
                _devilNextTimer = 30f + (float)_rng.NextDouble() * 55f;
            }
        }

        private void UpdateNightCampfires(Vector3 p)
        {
            DiscoverFires(p);
            foreach ((Vector3 at, _) in Others) DiscoverFires(at);

            float night = Atmosphere != null ? Atmosphere.Night : 0f;
            BurningFiresCount = 0;

            if (_discoveredFires.Count == 0 || night <= 0.03f)
            {
                for (int i = 0; i < MaxFireSlots; i++)
                {
                    _fireSlots[i].Used = false;
                    _fireSlots[i].Light.Visible = false;
                    _fireSlots[i].Smoke.Emitting = false;
                    _fireSlots[i].Sparks.Emitting = false;
                }
                return;
            }

            _discoveredFires.Sort((a, b) => PlayerDistanceSquared(a, p).CompareTo(PlayerDistanceSquared(b, p)));
            int count = Math.Min(Math.Min(FiresPerPlayer * (1 + Others.Count), MaxFireSlots), _discoveredFires.Count);
            for (int i = 0; i < MaxFireSlots; i++)
            {
                FireSlot slot = _fireSlots[i];
                if (i >= count || PlayerDistanceSquared(_discoveredFires[i], p) > 130f * 130f)
                {
                    slot.Used = false;
                    slot.Light.Visible = false;
                    slot.Smoke.Emitting = false;
                    slot.Sparks.Emitting = false;
                    continue;
                }

                slot.Used = true;
                slot.Pos = _discoveredFires[i];
                float flick = 0.80f + 0.14f * MathF.Sin(_timeSec * 14f + i * 7f) + 0.08f * MathF.Sin(_timeSec * 27f + i);
                slot.Light.Visible = true;
                slot.Light.GlobalPosition = slot.Pos + new Vector3(0f, 0.8f + 0.04f * MathF.Sin(_timeSec * 11f + i), 0f);
                slot.Light.LightEnergy = 3.4f * night * flick;

                slot.Smoke.GlobalPosition = slot.Pos + new Vector3(0f, 0.9f, 0f);
                Vector2 blow = Atmosphere != null ? Atmosphere.WindDirection * (0.15f + 0.6f * Atmosphere.WindIntensity) : Vector2.Zero;
                slot.Smoke.Gravity = new Vector3(blow.X, 0.04f, blow.Y);   // the smoke leans with the wind
                slot.Smoke.Emitting = true;
                slot.Sparks.GlobalPosition = slot.Pos + new Vector3(0f, 0.5f, 0f);
                slot.Sparks.Emitting = true;
                BurningFiresCount++;
            }
        }

        private void DiscoverFires(Vector3 p)
        {
            int pcx = Mathf.FloorToInt(p.X / DesertTerrainGen.ChunkSize);
            int pcz = Mathf.FloorToInt(p.Z / DesertTerrainGen.ChunkSize);
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    if (!_scannedFireChunks.Add((pcx + dx, pcz + dz))) continue;
                    DesertScatterGen.Build(pcx + dx, pcz + dz, _scatterScratch);
                    for (int i = 0; i < _scatterScratch.Count; i++)
                    {
                        if ((Prop)_scatterScratch[i].kind == Prop.FirePit)
                            _discoveredFires.Add(new Vector3(_scatterScratch[i].x, _scatterScratch[i].y, _scatterScratch[i].z));
                    }
                }
            }
        }

        // from a fire to the nearest player
        private float PlayerDistanceSquared(Vector3 fire, Vector3 first)
        {
            float best = fire.DistanceSquaredTo(first);
            foreach ((Vector3 at, _) in Others) best = MathF.Min(best, fire.DistanceSquaredTo(at));
            return best;
        }

        private void HandleFootstep(Vector3 pos, DesertSurfaceKind surface, bool sprinting, bool crouched)
        {
            if (surface != DesertSurfaceKind.Sand) return;
            if (DesertWorld.Brine(pos.X, pos.Z) > 0.5f) return;

            SpawnSandPuffs(pos, sprinting ? 3 : 2, sprinting ? 1.4f : 0.9f);
            // the print points the way its owner faces: whoever stands closest to it
            Vector3 fwd = GetFocusForward != null ? GetFocusForward() : Vector3.Forward;
            float near = GetFocusPosition != null ? pos.DistanceSquaredTo(GetFocusPosition()) : float.MaxValue;
            foreach ((Vector3 at, Vector3 forward) in Others)
                if (pos.DistanceSquaredTo(at) < near)
                {
                    near = pos.DistanceSquaredTo(at);
                    fwd = forward;
                }
            StampBootPrint(pos, fwd);
        }

        private void HandleLanded(Vector3 pos, DesertSurfaceKind surface, float impactSpeed)
        {
            if (surface != DesertSurfaceKind.Sand) return;
            float strength = Math.Clamp(impactSpeed / 14f, 0.25f, 1f);
            int n = 6 + Mathf.RoundToInt(8f * strength);
            SpawnSandPuffs(pos, n, 1.2f + strength * 1.4f);
        }

        private void SpawnSandPuffs(Vector3 pos, int count, float velScale)
        {
            if (!IsInsideTree()) return;
            var ps = new CpuParticles3D
            {
                Amount = count,
                OneShot = true,
                Explosiveness = 0.9f,
                Lifetime = 0.9f,
                Direction = Vector3.Up,
                Spread = 70f,
                InitialVelocityMin = 0.5f * velScale,
                InitialVelocityMax = 1.3f * velScale,
                Gravity = new Vector3(0f, -1.4f, 0f)
            };
            SoftSprites.Dress(ps, _puffMat, new Vector2(0.34f, 0.34f), 0.6f, 1.9f);
            GetTree().Root.AddChild(ps);
            ps.GlobalPosition = pos + Vector3.Up * 0.08f;
            ps.Emitting = true;
            GetTree().CreateTimer(1.2).Timeout += () =>
            {
                if (IsInstanceValid(ps)) ps.QueueFree();
            };
        }

        public void StampBootPrint(Vector3 feet, Vector3 forward)
        {
            forward.Y = 0f;
            if (forward.LengthSquared() < 0.0001f) return;
            forward = forward.Normalized();
            _printRight = !_printRight;
            Vector3 side = new Vector3(forward.Z, 0f, -forward.X);
            Vector3 pos = feet + side * (_printRight ? 0.11f : -0.11f);
            float gy = DesertWorld.Height(pos.X, pos.Z);
            if (MathF.Abs(feet.Y - gy) > 1.4f) return;

            ref PrintEntry entry = ref _prints[_printCursor];
            _printCursor = (_printCursor + 1) % MaxPrints;

            entry.Alive = true;
            entry.BornSec = _timeSec;
            entry.Mesh.Visible = true;
            entry.ShaderMat?.SetShaderParameter("_Age", 0f);
            entry.Mesh.GlobalPosition = new Vector3(pos.X, gy + 0.025f, pos.Z);
            // laid along the slope of the dune, as the sand lies there
            const float e = 0.3f;
            Vector3 up = new Vector3(
                DesertWorld.Height(pos.X - e, pos.Z) - DesertWorld.Height(pos.X + e, pos.Z),
                2f * e,
                DesertWorld.Height(pos.X, pos.Z - e) - DesertWorld.Height(pos.X, pos.Z + e)).Normalized();
            float yaw = MathF.Atan2(forward.X, forward.Z) + (_printRight ? 0.10f : -0.10f);
            Vector3 ahead = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            ahead = (ahead - up * ahead.Dot(up)).Normalized();
            entry.Mesh.Basis = new Basis(up.Cross(ahead), up, ahead);
        }

        private void UpdatePrints()
        {
            int alive = 0;
            for (int i = 0; i < MaxPrints; i++)
            {
                ref PrintEntry entry = ref _prints[i];
                if (!entry.Alive) continue;
                float ageFrac = (_timeSec - entry.BornSec) / PrintLife;
                if (ageFrac >= 1f)
                {
                    entry.Alive = false;
                    entry.Mesh.Visible = false;
                    continue;
                }
                alive++;
                if (entry.FallbackMat != null)
                {
                    Color c = entry.FallbackMat.AlbedoColor;
                    c.A = 0.45f * (1f - ageFrac);
                    entry.FallbackMat.AlbedoColor = c;
                }
                else if (entry.ShaderMat != null)
                {
                    entry.ShaderMat.SetShaderParameter("_Age", ageFrac);
                }
            }
            AlivePrintsCount = alive;
        }
    }
}
