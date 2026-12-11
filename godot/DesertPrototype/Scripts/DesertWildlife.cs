using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>
    /// M5: Procedural desert wildlife — downwind rolling tumbleweeds, fleeing lizards/scorpions/scarab beetles,
    /// and circling vulture/bat flocks over ruin &amp; tower sites with wing-flap animations and spatial flock queries.
    /// </summary>
    public partial class DesertWildlife : Node3D
    {
        private const int MaxWeeds = 10;
        private const int MaxCritters = 18;
        private const int MaxFlocks = 5;
        private const int MaxPerFlock = 8;

        private enum CritterKind : byte { Lizard, Scorpion, Beetle }
        private enum CritterAct : byte { Idle, Walk, Flee }

        private struct WeedState
        {
            public bool On;
            public Vector3 Pos;
            public float Speed;
            public float Size;
            public float Phase;
            public float Check;
            public Basis Rot;
            public MeshInstance3D Mesh;
        }

        private struct CritterState
        {
            public bool On;
            public CritterKind Kind;
            public CritterAct Act;
            public Vector3 Pos;
            public float Yaw;
            public float Speed;
            public float Timer;
            public float Scale;
            public float Phase;
            public Node3D Root;
            public MeshInstance3D Body;
            public MeshInstance3D Tail;
        }

        private sealed class FlockState
        {
            public long Key;
            public bool Bats;
            public Vector3 Centre;
            public int Count;
            public float Radius;
            public float Alt;
            public float Dir;
            public float Phase;
            public float Omega;
            public float Fade;
            public float Target;
            public readonly Node3D[] Birds = new Node3D[MaxPerFlock];
            public readonly Node3D[] WingL = new Node3D[MaxPerFlock];
            public readonly Node3D[] WingR = new Node3D[MaxPerFlock];
            public readonly float[] Off = new float[MaxPerFlock];
            public readonly float[] RadJitter = new float[MaxPerFlock];
            public readonly float[] AltJitter = new float[MaxPerFlock];
            public readonly float[] SpeedMul = new float[MaxPerFlock];
            public readonly float[] Size = new float[MaxPerFlock];
        }

        public IDesertAtmosphereState Atmosphere { get; set; }
        public int FledCount { get; private set; }

        private readonly WeedState[] _weeds = new WeedState[MaxWeeds];
        private readonly CritterState[] _critters = new CritterState[MaxCritters];
        private readonly List<FlockState> _flocks = new();
        private readonly List<Site> _siteScratch = new();
        private readonly HashSet<long> _wantedFlocks = new();
        private readonly Random _rng = new(20261118);

        private Material _lifeMat;

        private float _t = 0f;
        private float _flockPlanTimer = 0f;
        private int _spawnCursor = 0;

        public override void _Ready()
        {
            // the props' material with its brightness fixed: what moves must not change shade from where it stands
            _lifeMat = ProceduralMaterials.CreateProp(smooth: 0.12f, fixedBrightness: true, windSway: false);

            for (int i = 0; i < MaxWeeds; i++)
            {
                var tw = Part(this, LifeMeshKind.Tumbleweed);
                tw.Name = $"Tumbleweed_{i}";
                tw.Visible = false;
                _weeds[i] = new WeedState
                {
                    On = false,
                    Mesh = tw,
                    Size = R(0.85f, 1.5f),
                    Phase = R(0f, Mathf.Tau),
                    Speed = R(0.7f, 1.2f)
                };
            }

            for (int i = 0; i < MaxCritters; i++)
            {
                var root = new Node3D { Name = $"Critter_{i}", Visible = false };
                AddChild(root);
                var tail = Part(root, LifeMeshKind.LizardTail);
                tail.Position = new Vector3(0f, 0.05f, -0.13f);
                _critters[i] = new CritterState { Root = root, Body = Part(root, LifeMeshKind.LizardBody), Tail = tail };
            }
        }

        private MeshInstance3D Part(Node3D parent, LifeMeshKind kind, bool shadows = true)
        {
            var part = new MeshInstance3D
            {
                Mesh = BiomePropMeshes.Life(kind),
                MaterialOverride = _lifeMat,
                CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
            };
            parent.AddChild(part);
            return part;
        }

        private float R(float a, float b) => a + (b - a) * (float)_rng.NextDouble();

        public bool NearestFlock(Vector3 from, bool bats, out Vector3 centre, out float alt)
        {
            centre = Vector3.Zero;
            alt = 0f;
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < _flocks.Count; i++)
            {
                FlockState f = _flocks[i];
                if (f.Bats != bats || f.Fade <= 0.5f) continue;
                float dx = f.Centre.X - from.X;
                float dz = f.Centre.Z - from.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < best)
                {
                    best = d2;
                    centre = f.Centre;
                    alt = f.Alt;
                    found = true;
                }
            }
            return found;
        }

        public void UpdateAround(Vector3 playerPos, float daylight, float dt)
        {
            _t += dt;
            float wind = Atmosphere != null ? Atmosphere.WindIntensity : 0.25f;
            float storm = Atmosphere != null ? Atmosphere.StormIntensity : 0f;
            bool indoor = Atmosphere != null && Atmosphere.Indoor;
            Vector2 wind2 = Atmosphere != null && Atmosphere.WindDirection.LengthSquared() > 0.001f
                ? Atmosphere.WindDirection.Normalized()
                : new Vector2(0.82f, 0.57f);
            Vector3 wd = new Vector3(wind2.X, 0f, wind2.Y);

            Visible = !indoor;
            UpdateTumbleweeds(playerPos, wd, wind, dt);
            UpdateCritters(playerPos, daylight, storm, dt);
            UpdateFlocks(playerPos, daylight, storm, dt);
        }

        private bool OnSite(float x, float z, float margin)
        {
            DesertWorld.SitesNearKnown(x, z, margin + 2f, _siteScratch);
            for (int i = 0; i < _siteScratch.Count; i++)
            {
                Site s = _siteScratch[i];
                if (x > s.fx0 - margin && x < s.fx1 + margin && z > s.fz0 - margin && z < s.fz1 + margin)
                    return true;
            }
            return false;
        }

        private void UpdateTumbleweeds(Vector3 p, Vector3 wd, float wind, float dt)
        {
            int want = Mathf.RoundToInt(MaxWeeds * Math.Clamp(0.25f + wind * 1.3f, 0f, 1f));
            Vector3 side = new Vector3(-wd.Z, 0f, wd.X);

            for (int i = 0; i < MaxWeeds; i++)
            {
                ref WeedState w = ref _weeds[i];
                if (!w.On)
                {
                    if (i < want)
                    {
                        float up = R(DesertWeeds.BornUpMin, DesertWeeds.BornUpMax), sd = R(-DesertWeeds.BornAside, DesertWeeds.BornAside);
                        float x = p.X - wd.X * up + side.X * sd;
                        float z = p.Z - wd.Z * up + side.Z * sd;
                        if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert >= 0.70f &&
                            !OnSite(x, z, 3f) &&
                            DesertWorld.DistToCathedral(x, z) >= 12f)
                        {
                            w.On = true;
                            w.Pos = new Vector3(x, DesertWorld.Height(x, z), z);
                            w.Rot = Basis.FromEuler(new Vector3(R(0f, Mathf.Tau), R(0f, Mathf.Tau), R(0f, Mathf.Tau)));
                            w.Check = R(0f, 0.3f);
                        }
                    }
                    continue;
                }

                float v = (1.1f + 9.5f * wind) * w.Speed;
                Vector3 step = (wd + side * (0.12f * MathF.Sin(_t * 0.7f + w.Phase))).Normalized() * (v * dt);
                Vector3 pos = w.Pos + step;
                float dx = pos.X - p.X, dz = pos.Z - p.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < 2.2f * 2.2f && d2 > 0.0001f)
                {
                    float d = MathF.Sqrt(d2);
                    pos.X += dx / d * (2.2f - d) * 0.6f;
                    pos.Z += dz / d * (2.2f - d) * 0.6f;
                }

                float y = DesertWorld.Height(pos.X, pos.Z);
                float hop = MathF.Abs(MathF.Sin(_t * 2.4f + w.Phase)) * 0.30f * Math.Clamp(wind * 1.6f, 0f, 1f);
                w.Pos = new Vector3(pos.X, y, pos.Z);
                // it rolls the way it goes
                w.Rot = (new Basis(Vector3.Up.Cross(wd).Normalized(), v / (0.5f * w.Size) * dt) * w.Rot).Orthonormalized();
                w.Mesh.GlobalTransform = new Transform3D(w.Rot * Basis.FromScale(Vector3.One * w.Size), new Vector3(pos.X, y + w.Size * 0.45f + hop, pos.Z));
                w.Mesh.Visible = true;

                w.Check -= dt;
                if (w.Check > 0f) continue;
                w.Check = 0.3f;
                if (DesertWeeds.TooFar(pos.X - p.X, pos.Z - p.Z) || OnSite(pos.X, pos.Z, 1.5f)
                    || DesertBiomes.At(pos.X, pos.Z, DesertWorld.Seed).Dominant != Biome.Desert)
                {
                    w.On = false;
                    w.Mesh.Visible = false;
                }
            }
        }

        private void UpdateCritters(Vector3 p, float daylight, float storm, float dt)
        {
            bool shelter = storm > 0.4f;
            int slot = _spawnCursor;
            _spawnCursor = (_spawnCursor + 1) % MaxCritters;

            for (int i = 0; i < MaxCritters; i++)
            {
                ref CritterState c = ref _critters[i];
                if (!c.On)
                {
                    if (!shelter && i == slot) TrySpawnCritter(ref c, p, daylight);
                    continue;
                }

                float dx = c.Pos.X - p.X, dz = c.Pos.Z - p.Z;
                float d = MathF.Sqrt(dx * dx + dz * dz);
                if (d > 75f || shelter || (c.Kind == CritterKind.Lizard && daylight < 0.12f && d > 20f))
                {
                    c.On = false;
                    c.Root.Visible = false;
                    continue;
                }

                float scare = c.Kind == CritterKind.Scorpion ? 3.8f : 6.5f;
                if (c.Act != CritterAct.Flee && d < scare)
                {
                    c.Act = CritterAct.Flee;
                    c.Timer = R(1.4f, 2.6f);
                    FledCount++;
                    c.Yaw = MathF.Atan2(dx, dz) + Mathf.DegToRad(R(-35f, 35f));
                    c.Speed = c.Kind == CritterKind.Lizard ? R(3.2f, 4.2f) : c.Kind == CritterKind.Scorpion ? R(1.4f, 2.0f) : R(0.9f, 1.4f);
                }

                c.Timer -= dt;
                if (c.Timer <= 0f)
                {
                    if (c.Act == CritterAct.Idle)
                    {
                        c.Act = CritterAct.Walk;
                        c.Yaw += Mathf.DegToRad(R(-70f, 70f));
                        c.Speed = c.Kind == CritterKind.Lizard ? R(0.5f, 0.9f) : R(0.25f, 0.5f);
                        c.Timer = R(0.8f, 2.2f);
                    }
                    else
                    {
                        c.Act = CritterAct.Idle;
                        c.Speed = 0f;
                        c.Timer = R(1.2f, 5.0f);
                    }
                }

                if (c.Act != CritterAct.Idle && c.Speed > 0f)
                {
                    Vector3 next = c.Pos + new Vector3(MathF.Sin(c.Yaw), 0f, MathF.Cos(c.Yaw)) * (c.Speed * dt);
                    var biome = DesertBiomes.At(next.X, next.Z, DesertWorld.Seed).Dominant;
                    if (biome == Biome.Ice || (biome != Biome.Desert && c.Kind != CritterKind.Beetle) ||
                        DesertWorld.LakeAt(next.X, next.Z, out _, out _) || OnSite(next.X, next.Z, 1.2f))
                    {
                        c.Yaw += 2.6f;
                    }
                    else
                    {
                        c.Pos = next;
                    }
                }

                float yy = DesertWorld.Height(c.Pos.X, c.Pos.Z);
                float ahead = DesertWorld.Height(c.Pos.X + MathF.Sin(c.Yaw) * 0.2f, c.Pos.Z + MathF.Cos(c.Yaw) * 0.2f);
                float pitch = -MathF.Atan2(ahead - yy, 0.2f);
                c.Pos.Y = yy;
                c.Root.GlobalPosition = c.Pos;
                c.Root.Rotation = new Vector3(pitch, c.Yaw, 0f);

                if (c.Kind == CritterKind.Lizard)
                {
                    float moving = c.Act == CritterAct.Idle ? 0.15f : Math.Clamp(c.Speed / 3f, 0f, 1f) + 0.25f;
                    float wig = MathF.Sin(_t * (4f + c.Speed * 4f) + c.Phase) * (10f + 28f * moving);
                    c.Tail.Rotation = new Vector3(0f, Mathf.DegToRad(wig), 0f);
                }
            }
        }

        private void TrySpawnCritter(ref CritterState c, Vector3 p, float daylight)
        {
            for (int tries = 0; tries < 4; tries++)
            {
                float a = R(0f, Mathf.Tau);
                float r = R(12f, 54f);
                float x = p.X + MathF.Cos(a) * r;
                float z = p.Z + MathF.Sin(a) * r;
                var biome = DesertBiomes.At(x, z, DesertWorld.Seed).Dominant;
                if (biome == Biome.Ice || DesertWorld.LakeAt(x, z, out _, out _) ||
                    OnSite(x, z, 3f) || DesertWorld.DistToCathedral(x, z) < 16f) continue;

                CritterKind kind = biome == Biome.Desert
                    ? PickKind(DesertWorld.RegionAt(x, z), (float)_rng.NextDouble())
                    : CritterKind.Beetle;
                if (kind == CritterKind.Lizard && daylight < 0.15f)
                    kind = _rng.NextDouble() < 0.5 ? CritterKind.Scorpion : CritterKind.Beetle;

                c.Body.Mesh = BiomePropMeshes.Life(kind == CritterKind.Lizard ? LifeMeshKind.LizardBody
                    : kind == CritterKind.Scorpion ? LifeMeshKind.Scorpion : LifeMeshKind.Beetle);
                c.Body.CastShadow = kind == CritterKind.Beetle ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
                c.Tail.Visible = kind == CritterKind.Lizard;
                c.On = true;
                c.Kind = kind;
                c.Act = CritterAct.Idle;
                c.Pos = new Vector3(x, DesertWorld.Height(x, z), z);
                c.Yaw = R(0f, Mathf.Tau);
                c.Timer = R(0.5f, 4f);
                c.Scale = kind == CritterKind.Lizard ? R(0.9f, 1.4f) : kind == CritterKind.Scorpion ? R(0.9f, 1.35f) : R(1f, 1.6f);
                c.Phase = R(0f, Mathf.Tau);
                c.Root.Scale = Vector3.One * c.Scale;
                c.Root.Visible = true;
                return;
            }
        }

        private static CritterKind PickKind(Region region, float u) => region switch
        {
            Region.Salt => u < 0.75f ? CritterKind.Beetle : CritterKind.Scorpion,
            Region.Badlands => u < 0.45f ? CritterKind.Lizard : u < 0.8f ? CritterKind.Scorpion : CritterKind.Beetle,
            Region.DeadTown => u < 0.4f ? CritterKind.Beetle : u < 0.7f ? CritterKind.Scorpion : CritterKind.Lizard,
            _ => u < 0.6f ? CritterKind.Lizard : u < 0.8f ? CritterKind.Beetle : CritterKind.Scorpion
        };

        private void UpdateFlocks(Vector3 p, float daylight, float storm, float dt)
        {
            _flockPlanTimer -= dt;
            if (_flockPlanTimer <= 0f)
            {
                _flockPlanTimer = 1.5f;
                PlanFlocks(p, daylight, storm);
            }

            for (int fi = _flocks.Count - 1; fi >= 0; fi--)
            {
                FlockState f = _flocks[fi];
                f.Fade = Mathf.MoveToward(f.Fade, f.Target, dt / (f.Target > 0f ? 4f : 5f));
                if (f.Target <= 0f && f.Fade <= 0f)
                {
                    for (int i = 0; i < f.Count; i++)
                        if (IsInstanceValid(f.Birds[i])) f.Birds[i].QueueFree();
                    _flocks.RemoveAt(fi);
                    continue;
                }

                float k0 = f.Fade * f.Fade * (3f - 2f * f.Fade);
                for (int i = 0; i < f.Count; i++)
                {
                    Node3D bird = f.Birds[i];
                    if (bird == null) continue;
                    bird.Visible = k0 > 0.02f;
                    if (!bird.Visible) continue;

                    float seed = (f.Key % 100) * 0.37f + i * 1.7f;
                    float th = f.Phase + f.Dir * (_t * f.Omega * f.SpeedMul[i]) + f.Off[i];
                    float r = f.Radius + f.RadJitter[i] + (f.Bats ? 3.5f * MathF.Sin(_t * 0.9f + seed) : 0f);
                    float y = f.Alt + f.AltJitter[i] + (f.Bats ? 4f * MathF.Sin(_t * 1.7f + seed) : 2.5f * MathF.Sin(_t * 0.21f + seed));
                    Vector3 pos = f.Centre + new Vector3(MathF.Cos(th) * r, y, MathF.Sin(th) * r);
                    float climb = f.Bats ? 0.15f * MathF.Cos(_t * 1.7f + seed) : 0.04f * MathF.Cos(_t * 0.21f + seed);
                    Vector3 tan = new Vector3(-MathF.Sin(th) * f.Dir, climb, MathF.Cos(th) * f.Dir).Normalized();
                    // head first (+Z), leaning into the turn
                    Basis rot = Basis.LookingAt(tan, Vector3.Up, true) * new Basis(Vector3.Back, Mathf.DegToRad(f.Dir * (f.Bats ? 26f : 14f)));
                    bird.GlobalTransform = new Transform3D(rot * Basis.FromScale(Vector3.One * (f.Size[i] * k0)), pos);

                    // positive: wings up. A vulture holds them slightly raised and now and then beats them
                    float burst = Math.Clamp((MathF.Sin(_t * 0.35f + seed * 1.7f) - 0.5f) * 2.2f, 0f, 1f);
                    float flap = f.Bats
                        ? 0.15f + 0.75f * MathF.Sin(_t * 17f + seed)
                        : 0.17f + 0.55f * burst * burst * (3f - 2f * burst) * MathF.Sin(_t * 6.2f + seed);
                    f.WingR[i].Rotation = new Vector3(0f, 0f, flap);
                    f.WingL[i].Rotation = new Vector3(0f, 0f, -flap);
                }
            }
        }

        private void PlanFlocks(Vector3 p, float daylight, float storm)
        {
            bool birds = daylight > 0.18f && storm < 0.35f;
            bool bats = daylight < 0.22f;
            DesertWorld.SitesNearKnown(p.X, p.Z, 700f, _siteScratch);
            _siteScratch.Sort((a, b) =>
            {
                float da = (a.CentreX - p.X) * (a.CentreX - p.X) + (a.CentreZ - p.Z) * (a.CentreZ - p.Z);
                float db = (b.CentreX - p.X) * (b.CentreX - p.X) + (b.CentreZ - p.Z) * (b.CentreZ - p.Z);
                return da.CompareTo(db);
            });

            _wantedFlocks.Clear();
            int count = 0;
            foreach (Site s in _siteScratch)
            {
                bool ruin = s.IsTower || s.IsCatacomb || s.state != BuildingState.Intact;
                if (!ruin) continue;
                if (count >= MaxFlocks) break;

                for (int pass = 0; pass < 2; pass++)
                {
                    bool bat = pass == 1;
                    if (bat ? !bats : !birds) continue;
                    long key = (((long)s.cx << 32) ^ (uint)s.cz) * 2 + pass;
                    _wantedFlocks.Add(key);
                    bool exists = false;
                    foreach (var fl in _flocks) if (fl.Key == key) { exists = true; break; }
                    if (!exists) _flocks.Add(CreateFlock(s, bat, key));
                }
                count++;
            }

            foreach (var fl in _flocks)
                fl.Target = _wantedFlocks.Contains(fl.Key) ? 1f : 0f;
        }

        private FlockState CreateFlock(Site s, bool bat, long key)
        {
            var h = new Random(unchecked((int)DesertNoise.Hash(s.cx, s.cz, bat ? 91 : 90)));
            float H() => (float)h.NextDouble();
            var f = new FlockState
            {
                Key = key,
                Bats = bat,
                Centre = new Vector3(s.CentreX, s.padY, s.CentreZ),
                Count = bat ? 5 + h.Next(0, 4) : 3 + h.Next(0, 4),
                Radius = bat ? 11f + H() * 9f : 24f + H() * 24f,
                Alt = bat ? 5f + H() * 12f + (s.IsTower ? s.Height * 0.6f : 0f) : (s.IsTower ? s.Height + 14f + H() * 20f : 38f + H() * 32f),
                Dir = H() < 0.5f ? 1f : -1f,
                Phase = H() * Mathf.Tau,
                Target = 1f
            };
            f.Omega = (bat ? 8f : 9f) / f.Radius;
            Vector3 shoulder = bat ? new Vector3(0.05f, 0.01f, 0.02f) : new Vector3(0.12f, 0.03f, 0.05f);

            for (int i = 0; i < f.Count; i++)
            {
                f.Off[i] = (float)i / Math.Max(1, f.Count) * Mathf.Tau * 0.55f + H() * 0.5f;
                f.RadJitter[i] = (H() - 0.5f) * (bat ? 5f : 12f);
                f.AltJitter[i] = (H() - 0.5f) * (bat ? 6f : 10f);
                f.SpeedMul[i] = 0.9f + H() * 0.2f;
                f.Size[i] = bat ? 0.8f + H() * 0.35f : 0.9f + H() * 0.3f;

                var bird = new Node3D { Name = (bat ? "Bat_" : "Vulture_") + i, Visible = false };
                AddChild(bird);
                Part(bird, bat ? LifeMeshKind.BatBody : LifeMeshKind.BirdBody, !bat);
                f.WingR[i] = Part(bird, bat ? LifeMeshKind.BatWingR : LifeMeshKind.BirdWingR, !bat);
                f.WingR[i].Position = shoulder;
                f.WingL[i] = Part(bird, bat ? LifeMeshKind.BatWingL : LifeMeshKind.BirdWingL, !bat);
                f.WingL[i].Position = new Vector3(-shoulder.X, shoulder.Y, shoulder.Z);
                f.Birds[i] = bird;
            }
            return f;
        }
    }
}
