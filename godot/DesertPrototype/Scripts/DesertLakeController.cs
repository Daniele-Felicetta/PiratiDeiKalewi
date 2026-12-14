#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// Populates procedural desert oasis lakes with water surfaces, sunken ruins (arcade/courtyard),
    /// shoreline reeds and cobbles, swaying eelgrass and pondweed beds, 4 animated evading fish schools,
    /// and rising underwater bubbles.
    /// </summary>
    public partial class DesertLakeController : Node3D
    {
        private static readonly Color GrassShadow = new Color(0.065f, 0.21f, 0.12f);
        private static readonly Color GrassTip = new Color(0.38f, 0.56f, 0.19f);
        private static readonly Color ReedShadow = new Color(0.12f, 0.24f, 0.09f);
        private static readonly Color ReedTip = new Color(0.51f, 0.58f, 0.22f);

        private static readonly Color[] SchoolColors =
        {
            new Color(0.91f, 0.82f, 0.51f),
            new Color(0.54f, 0.91f, 0.94f),
            new Color(0.96f, 0.57f, 0.31f),
            new Color(0.74f, 0.89f, 0.56f)
        };

        private sealed class FishAgent
        {
            public MeshInstance3D Body = null!;
            public int School;
            public float Angle;
            public float Lane;
            public float Depth;
            public Vector3 Position;
            public Basis Orientation = Basis.Identity;
        }

        private sealed class BubbleParticle
        {
            public MeshInstance3D Mesh = null!;
            public Vector3 Origin;
            public float Phase;
            public float Speed;
            public float Radius;
        }

        private sealed class LakeSite
        {
            public long Key;
            public DesertLake Lake;
            public Node3D Root = null!;
            public int Variant;
            public int ReefPatches;
            public readonly List<FishAgent> Fish = new();
            public readonly List<BubbleParticle> Bubbles = new();
        }

        public static DesertLakeController? Instance { get; private set; }

        public Node3D? Viewer { get; set; }
        /// <summary>Split screen: the other players. Lakes live around them too.</summary>
        public List<PlayerRig> Others { get; } = new();
        public IDesertAtmosphereState? Atmosphere { get; set; }
        public int ActiveLakeCount => _lakes.Count;
        public int TotalFishCount
        {
            get
            {
                int n = 0;
                foreach (var l in _lakes.Values) n += l.Fish.Count;
                return n;
            }
        }

        private readonly Dictionary<long, LakeSite> _lakes = new();
        private readonly List<DesertLake> _tmpLakes = new();
        private readonly List<long> _removeKeys = new();

        private Mesh? _sharedFishMesh;
        private Mesh? _sharedBubbleMesh;
        private Material? _stoneMat;
        private Material? _waterMat;
        private Material? _bubbleMat;
        private float _scanTimer;
        private float _elapsed;
        private readonly Vector4[] _swimmers = new Vector4[4];
        private readonly Vector4[] _impacts = new Vector4[12];
        private int _impactCursor, _impactCount;
        private readonly HashSet<PlayerRig> _swimming = new();

        /// <summary>A hand or a body breaking the surface: a ring of ripples.</summary>
        public void AddImpact(Vector3 at, float strength)
        {
            _impacts[_impactCursor] = new Vector4(at.X, at.Z, _elapsed, Mathf.Clamp(strength, 0f, 1f));
            _impactCursor = (_impactCursor + 1) % _impacts.Length;
            _impactCount = Math.Min(_impactCount + 1, _impacts.Length);
        }

        public override void _EnterTree()
        {
            Instance = this;
        }

        public override void _ExitTree()
        {
            if (Instance == this) Instance = null;
        }

        public override void _Ready()
        {
            EnsureSharedAssets();
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _elapsed += dt;

            Vector3 viewerPos = Viewer != null && IsInstanceValid(Viewer) ? Viewer.GlobalPosition : Vector3.Zero;
            _scanTimer -= dt;
            if (_scanTimer <= 0f)
            {
                _scanTimer = 0.6f;
                SyncLakesAround(viewerPos);
            }

            UpdateWaterUniforms();
            AnimateLife(viewerPos, dt);
        }

        public void SyncLakesAround(Vector3 viewerPos, float loadRadius = 520f, float unloadRadius = 640f)
        {
            EnsureSharedAssets();

            _tmpLakes.Clear();
            var allLakes = DesertWorld.Lakes;
            for (int i = 0; i < allLakes.Count; i++)
            {
                var lk = allLakes[i];
                if (NearestFlatSquared(lk.X, lk.Z, viewerPos) <= loadRadius * loadRadius)
                    _tmpLakes.Add(lk);
            }

            for (int i = 0; i < _tmpLakes.Count; i++)
            {
                var lake = _tmpLakes[i];
                long key = LakeKey(lake);
                if (_lakes.ContainsKey(key)) continue;
                _lakes[key] = BuildLake(lake, key);
            }

            _removeKeys.Clear();
            foreach (var kv in _lakes)
            {
                if (NearestFlatSquared(kv.Value.Lake.X, kv.Value.Lake.Z, viewerPos) > unloadRadius * unloadRadius)
                    _removeKeys.Add(kv.Key);
            }

            for (int i = 0; i < _removeKeys.Count; i++)
            {
                long key = _removeKeys[i];
                if (_lakes.TryGetValue(key, out var site))
                {
                    if (IsInstanceValid(site.Root))
                        site.Root.QueueFree();
                    _lakes.Remove(key);
                }
            }
        }

        /// <summary>The player closest to a point on the map: the given one, or another in split screen.</summary>
        private Vector3 NearestViewer(float x, float z, Vector3 first)
        {
            Vector3 best = first;
            float bestSq = (first.X - x) * (first.X - x) + (first.Z - z) * (first.Z - z);
            foreach (PlayerRig other in Others)
            {
                if (!IsInstanceValid(other)) continue;
                Vector3 at = other.GlobalPosition;
                float sq = (at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z);
                if (sq < bestSq) { bestSq = sq; best = at; }
            }
            return best;
        }

        private float NearestFlatSquared(float x, float z, Vector3 first)
        {
            Vector3 at = NearestViewer(x, z, first);
            return (at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z);
        }

        public static long LakeKey(DesertLake lake)
        {
            int qx = Mathf.RoundToInt(lake.X);
            int qz = Mathf.RoundToInt(lake.Z);
            return ((long)(qx + 131072) << 24) ^ (uint)(qz + 131072);
        }

        private void EnsureSharedAssets()
        {
            _sharedFishMesh ??= BuildFishMesh();
            if (_sharedBubbleMesh == null)
            {
                _sharedBubbleMesh = new SphereMesh
                {
                    Radius = 0.055f,
                    Height = 0.11f,
                    RadialSegments = 8,
                    Rings = 4
                };
            }

            _stoneMat ??= new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f
            };

            // registered with the atmosphere: sky, sun and night come from there
            _waterMat ??= ProceduralMaterials.CreateLakeWater(AssetLoader.LoadShaderOrNull("res://Shaders/desert_lake.gdshader"));

            _bubbleMat ??= new StandardMaterial3D
            {
                AlbedoColor = new Color(0.84f, 0.96f, 1.0f, 0.42f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.08f,
                Metallic = 0.05f,
                EmissionEnabled = true,
                Emission = new Color(0.45f, 0.78f, 0.90f),
                EmissionEnergyMultiplier = 0.28f
            };
        }

        /// <summary>Wakes behind the swimmer and the ripples (Unity's DesertLakeSurface).</summary>
        private void UpdateWaterUniforms()
        {
            if (_waterMat is not ShaderMaterial sm) return;
            int swimmers = 0;
            if (Viewer is PlayerRig first) Wake(first, ref swimmers);
            foreach (PlayerRig other in Others) Wake(other, ref swimmers);

            sm.SetShaderParameter("_Now", _elapsed);
            sm.SetShaderParameter("_SwimmerCount", swimmers);
            sm.SetShaderParameter("_Swimmers", _swimmers);
            sm.SetShaderParameter("_ImpactCount", _impactCount);
            sm.SetShaderParameter("_Impacts", _impacts);
        }

        private void Wake(PlayerRig rig, ref int swimmers)
        {
            if (!IsInstanceValid(rig) || !rig.IsSwimming || swimmers >= _swimmers.Length)
            {
                _swimming.Remove(rig);
                return;
            }
            var flat = new Vector2(rig.Velocity.X, rig.Velocity.Z);
            Vector3 facing = -rig.GlobalTransform.Basis.Z;
            Vector2 dir = flat.Length() > 0.2f ? flat.Normalized() : new Vector2(facing.X, facing.Z).Normalized();
            float strength = 0.18f + 0.82f * Mathf.Clamp(flat.Length() / SwimMotor.DefaultSwimSpeed, 0f, 1f);
            _swimmers[swimmers++] = new Vector4(rig.GlobalPosition.X, rig.GlobalPosition.Z, dir.X * strength, dir.Y * strength);
            if (_swimming.Add(rig)) AddImpact(rig.GlobalPosition, 0.9f);   // the splash going in
        }

        private LakeSite BuildLake(DesertLake lake, long key)
        {
            int variant = Math.Abs(unchecked(DesertWorld.Seed * 31 + Mathf.RoundToInt(lake.X) * 7 + Mathf.RoundToInt(lake.Z) * 13)) % 2;
            var root = new Node3D
            {
                Name = $"Lake_{Mathf.RoundToInt(lake.X)}_{Mathf.RoundToInt(lake.Z)}",
                Position = new Vector3(lake.X, 0f, lake.Z)
            };
            AddChild(root);

            var rng = new Random(unchecked(DesertWorld.Seed * 17119 + variant * 197 + Mathf.RoundToInt(lake.X) * 29));
            var site = new LakeSite
            {
                Key = key,
                Lake = lake,
                Root = root,
                Variant = variant
            };

            BuildWaterSurface(site);
            BuildLandmark(site, rng);
            BuildGardenAndShore(site, rng);
            BuildSchools(site, rng);
            BuildBubbles(site, rng);
            return site;
        }

        private void BuildWaterSurface(LakeSite site)
        {
            var lake = site.Lake;
            const int rings = 12;
            const int segs = 36;
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            verts.Add(new Vector3(0f, lake.Surface, 0f));
            // UV.x is how far out a point is, 0 in the middle and 1 on the shore: the shader reads depth and foam from it
            uvs.Add(Vector2.Zero);

            for (int r = 1; r <= rings; r++)
            {
                float frac = r / (float)rings;
                for (int s = 0; s < segs; s++)
                {
                    float a = s * (Mathf.Tau / segs);
                    var (px, pz) = lake.PointAt(a, frac * 1.04f);
                    float localX = px - lake.X;
                    float localZ = pz - lake.Z;
                    verts.Add(new Vector3(localX, lake.Surface, localZ));
                    uvs.Add(new Vector2(frac * 1.04f, 0f));
                }
            }

            void EmitTri(int i0, int i1, int i2)
            {
                st.SetNormal(Vector3.Up);
                st.SetUV(uvs[i0]);
                st.AddVertex(verts[i0]);
                st.SetNormal(Vector3.Up);
                st.SetUV(uvs[i1]);
                st.AddVertex(verts[i1]);
                st.SetNormal(Vector3.Up);
                st.SetUV(uvs[i2]);
                st.AddVertex(verts[i2]);
            }

            // Inner ring: clockwise from above in Godot 4 front face
            for (int s = 0; s < segs; s++)
            {
                int next = (s + 1) % segs;
                EmitTri(0, 1 + s, 1 + next);
            }
            for (int r = 1; r < rings; r++)
            {
                int r0 = 1 + (r - 1) * segs;
                int r1 = 1 + r * segs;
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    EmitTri(r0 + s, r1 + s, r1 + next);
                    EmitTri(r0 + s, r1 + next, r0 + next);
                }
            }

            var mesh = st.Commit();
            var surfaceNode = new MeshInstance3D
            {
                Name = "WaterSurface",
                Mesh = mesh,
                MaterialOverride = _waterMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            site.Root.AddChild(surfaceNode);
        }

        private void BuildLandmark(LakeSite site, Random rng)
        {
            var landmark = new Node3D { Name = site.Variant == 0 ? "SunkenArcade" : "DrownedCourtyard" };
            site.Root.AddChild(landmark);

            Color stone = new Color(0.53f, 0.45f, 0.31f);
            Color trim = new Color(0.37f, 0.43f, 0.35f);
            var profile = new[]
            {
                new Vector2(0f, 0f), new Vector2(0.49f, 0f), new Vector2(0.49f, 0.12f), new Vector2(0.38f, 0.19f),
                new Vector2(0.29f, 0.29f), new Vector2(0.29f, 2.21f), new Vector2(0.37f, 2.38f),
                new Vector2(0.45f, 2.43f), new Vector2(0.45f, 2.56f), new Vector2(0f, 2.56f)
            };
            Mesh columnMesh = LatheMesh(profile, 14);
            var stoneBody = new StaticBody3D { Name = "RuinColliders" };
            landmark.AddChild(stoneBody);

            float lane = site.Variant == 0 ? 2.4f : 1.4f;
            float bed = BedLocal(site.Lake, 0f, lane, -0.13f).Y;

            if (site.Variant == 0)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    PlaceColumn(landmark, stoneBody, columnMesh, new Vector3(side * 1.64f, bed, lane), 1f, stone);
                    PlaceColumn(landmark, stoneBody, columnMesh, BedLocal(site.Lake, side * 4.1f, lane, -0.20f), side == -1 ? 0.63f : 0.79f, trim);
                }
                for (int i = 0; i < 11; i++)
                {
                    float theta = i * Mathf.Pi / 10f;
                    var pos = new Vector3(Mathf.Cos(theta) * 1.64f, bed + 2.48f + Mathf.Sin(theta) * 1.64f, lane);
                    PlaceStoneBox(landmark, pos, new Vector3(0.42f, 0.49f, 0.72f), Basis.FromEuler(new Vector3(0f, 0f, theta - Mathf.Pi * 0.5f)), i == 5 ? trim : stone);
                }
            }
            else
            {
                for (int i = 0; i < 7; i++)
                {
                    float theta = i * Mathf.Tau / 7f;
                    float x = Mathf.Cos(theta) * 3.8f;
                    float z = lane + Mathf.Sin(theta) * 3.8f;
                    PlaceColumn(landmark, stoneBody, columnMesh, BedLocal(site.Lake, x, z, -0.20f), 0.44f + (i % 3) * 0.24f, i % 2 == 0 ? stone : trim);
                }
                PlaceStoneBox(landmark, new Vector3(0f, bed + 0.16f, lane), new Vector3(3.5f, 0.38f, 2.8f), Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(22f), 0f)), stone);
                PlaceStoneBox(landmark, new Vector3(0f, bed + 1.18f, lane), new Vector3(1.36f, 2.05f, 0.43f), Basis.FromEuler(new Vector3(Mathf.DegToRad(4f), Mathf.DegToRad(22f), Mathf.DegToRad(-12f))), trim);
                PlaceStoneBox(landmark, new Vector3(0.7f, bed + 0.6f, lane - 1.7f), new Vector3(1.4f, 0.58f, 0.48f), Basis.FromEuler(new Vector3(Mathf.DegToRad(15f), Mathf.DegToRad(40f), Mathf.DegToRad(-28f))), stone);
            }

            for (int i = 0; i < 12; i++)
            {
                float x = NextRange(rng, -1.7f, 1.7f);
                float z = lane - 2.2f - i * 0.57f;
                Vector3 sz = new Vector3(NextRange(rng, 0.48f, 1.06f), 0.27f, NextRange(rng, 0.52f, 0.94f));
                Basis rot = Basis.FromEuler(new Vector3(
                    Mathf.DegToRad(NextRange(rng, -8f, 8f)),
                    Mathf.DegToRad(NextRange(rng, -20f, 20f)),
                    Mathf.DegToRad(NextRange(rng, -10f, 10f))));
                PlaceStoneBox(landmark, BedLocal(site.Lake, x, z, -0.07f), sz, rot, i % 3 == 0 ? trim : stone);
            }
        }

        private void PlaceColumn(Node3D parent, StaticBody3D body, Mesh columnMesh, Vector3 localPos, float heightScale, Color tint)
        {
            var mi = new MeshInstance3D
            {
                Name = "ErodedColumn",
                Mesh = columnMesh,
                MaterialOverride = _stoneMat,
                Position = localPos,
                Scale = new Vector3(1f, heightScale, 1f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            mi.SetInstanceShaderParameter("u_tint", tint);
            // Vertex colors carry the stone color fallback cleanly via mesh or modulate material:
            var mat = new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.86f };
            mi.MaterialOverride = mat;
            parent.AddChild(mi);

            var col = new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = new Vector3(0.73f, 2.55f * heightScale, 0.73f) },
                Position = localPos + new Vector3(0f, 1.27f * heightScale, 0f)
            };
            body.AddChild(col);
        }

        private void PlaceStoneBox(Node3D parent, Vector3 localPos, Vector3 size, Basis rot, Color tint)
        {
            var mesh = new BoxMesh { Size = size };
            var mi = new MeshInstance3D
            {
                Name = "RuinStone",
                Mesh = mesh,
                MaterialOverride = new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.88f },
                Transform = new Transform3D(rot, localPos),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            parent.AddChild(mi);
        }

        /// <summary>The lake plants have their own shader: the prop shader reads UV.x as a campfire flame.</summary>
        private static Material CreatePlantMaterial(float waterLevel)
        {
            var shader = AssetLoader.LoadShaderOrNull("res://Shaders/lake_plants.gdshader");
            if (shader == null)
                return new StandardMaterial3D { VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.68f };
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("_WaterLevel", waterLevel);
            ProceduralMaterials.RegisterAtmosphereMaterial(mat, AtmosphereMaterialRole.Prop);
            return mat;
        }

        private void BuildGardenAndShore(LakeSite site, Random rng)
        {
            var lake = site.Lake;
            var garden = new Node3D { Name = "AquaticGarden" };
            site.Root.AddChild(garden);
            Material plantMat = CreatePlantMaterial(lake.Surface);

            Mesh cobbleMesh = BiomePropMeshes.LakeCobble();
            var cobbleInstances = new List<ScatterInstance>();
            var blades = new PlantMeshBuilder();

            for (int i = 0; i < 78; i++)
            {
                float angle = i * 2.399963f + site.Variant * 0.75f;
                float radius = i < 44 ? NextRange(rng, 0.64f, 0.90f) : i < 66 ? NextRange(rng, 0.31f, 0.64f) : NextRange(rng, 0.16f, 0.30f);
                var (wx, wz) = lake.PointAt(angle, radius);
                Vector3 bedLocal = BedLocal(lake, wx - lake.X, wz - lake.Z, -0.09f);

                if (i % 3 == 0)
                {
                    Vector3 scale = new Vector3(NextRange(rng, 0.49f, 1.60f), NextRange(rng, 0.26f, 0.62f), NextRange(rng, 0.50f, 1.25f));
                    Basis rot = Basis.FromEuler(new Vector3(Mathf.DegToRad(NextRange(rng, -12f, 12f)), angle, 0f)).Scaled(scale);
                    Color c = new Color(NextRange(rng, 0.26f, 0.40f), NextRange(rng, 0.27f, 0.38f), NextRange(rng, 0.18f, 0.29f));
                    cobbleInstances.Add(new ScatterInstance(new Transform3D(rot, bedLocal), c));
                }

                bool pondweed = i % 3 == site.Variant;
                for (int j = 0; j < 20; j++)
                {
                    float offset = j < 10 ? 0.75f : 1.55f;
                    float px = wx + NextRange(rng, -offset, offset);
                    float pz = wz + NextRange(rng, -offset, offset);
                    float height = DesertLake.BedDepth(lake.RadiusAt(px, pz)) - 0.22f;
                    if (height > 0.36f)
                        AddBlade(blades, BedLocal(lake, px - lake.X, pz - lake.Z, -0.065f), pondweed, height, rng);
                }
                site.ReefPatches++;
            }

            if (blades.VertexCount > 0)
            {
                var plantsNode = new MeshInstance3D
                {
                    Name = "AquaticPlantBeds",
                    Mesh = blades.Finish(),
                    MaterialOverride = plantMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                garden.AddChild(plantsNode);
            }

            var reeds = new PlantMeshBuilder();
            for (int patch = 0; patch < 9; patch++)
            {
                float heading = patch * 2.399963f + site.Variant * 0.65f + NextRange(rng, -0.10f, 0.10f);
                for (int stem = 0; stem < 38; stem++)
                {
                    var (sx, sz) = lake.PointAt(heading + NextRange(rng, -0.13f, 0.13f), NextRange(rng, 0.95f, 1.065f));
                    Vector3 reedRoot = new Vector3(sx - lake.X, DesertWorld.Height(sx, sz) - 0.07f, sz - lake.Z);
                    AddReed(reeds, reedRoot, rng);
                }

                var (px, pz) = lake.PointAt(heading, NextRange(rng, 0.961f, 1.018f));
                Vector3 cobblePos = new Vector3(px - lake.X, DesertWorld.Height(px, pz) - 0.08f, pz - lake.Z);
                Vector3 cobbleScale = new Vector3(NextRange(rng, 0.76f, 1.5f), NextRange(rng, 0.30f, 0.65f), NextRange(rng, 0.68f, 1.28f));
                Basis cobbleRot = Basis.FromEuler(new Vector3(Mathf.DegToRad(NextRange(rng, -13f, 13f)), heading, Mathf.DegToRad(NextRange(rng, -15f, 15f)))).Scaled(cobbleScale);
                cobbleInstances.Add(new ScatterInstance(new Transform3D(cobbleRot, cobblePos), new Color(0.38f, 0.31f, 0.21f)));

                float nx = px + Mathf.Cos(heading) * 0.85f;
                float nz = pz + Mathf.Sin(heading) * 0.85f;
                Vector3 pebblePos = new Vector3(nx - lake.X, DesertWorld.Height(nx, nz) - 0.043f, nz - lake.Z);
                Basis pebbleRot = Basis.FromEuler(new Vector3(0f, heading + Mathf.DegToRad(32f), 0f)).Scaled(new Vector3(0.54f, 0.24f, 0.69f));
                cobbleInstances.Add(new ScatterInstance(new Transform3D(pebbleRot, pebblePos), new Color(0.31f, 0.29f, 0.23f)));
            }

            if (reeds.VertexCount > 0)
            {
                var reedsNode = new MeshInstance3D
                {
                    Name = "ShoreSedges",
                    Mesh = reeds.Finish(),
                    MaterialOverride = plantMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                garden.AddChild(reedsNode);
            }

            if (cobbleInstances.Count > 0)
            {
                var cobbleBatch = ScatterBatch.Create("LakeCobbles", cobbleMesh, _stoneMat!, cobbleInstances);
                cobbleBatch.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                garden.AddChild(cobbleBatch);
            }
        }

        private void BuildSchools(LakeSite site, Random rng)
        {
            var schoolsRoot = new Node3D { Name = "FishSchools" };
            site.Root.AddChild(schoolsRoot);

            for (int group = 0; group < SchoolColors.Length; group++)
            {
                var mat = new StandardMaterial3D
                {
                    AlbedoColor = SchoolColors[group],
                    VertexColorUseAsAlbedo = true,
                    Roughness = 0.35f,
                    Metallic = 0.15f
                };
                int count = group == 3 ? 8 : 12;
                for (int i = 0; i < count; i++)
                {
                    float scale = group == 3 ? NextRange(rng, 0.55f, 0.75f) : NextRange(rng, 0.32f, 0.52f);
                    var mi = new MeshInstance3D
                    {
                        Name = $"Fish_{group}_{i}",
                        Mesh = _sharedFishMesh,
                        MaterialOverride = mat,
                        Scale = Vector3.One * scale,
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    };
                    schoolsRoot.AddChild(mi);

                    var fish = new FishAgent
                    {
                        Body = mi,
                        School = group,
                        Angle = NextRange(rng, -0.22f, 0.22f),
                        Lane = NextRange(rng, -1.65f, 1.65f),
                        Depth = NextRange(rng, -0.37f, 0.37f)
                    };
                    MoveFish(site, fish, _elapsed, 0f, Vector3.Zero, false);
                    site.Fish.Add(fish);
                }
            }
        }

        private void BuildBubbles(LakeSite site, Random rng)
        {
            var bubblesRoot = new Node3D { Name = "SurfaceBubbles" };
            site.Root.AddChild(bubblesRoot);

            for (int i = 0; i < 24; i++)
            {
                float a = NextRange(rng, 0f, Mathf.Tau);
                float r = NextRange(rng, 0.12f, 0.72f);
                var (wx, wz) = site.Lake.PointAt(a, r);
                Vector3 bed = BedLocal(site.Lake, wx - site.Lake.X, wz - site.Lake.Z, 0.25f);
                var mi = new MeshInstance3D
                {
                    Name = $"Bubble_{i}",
                    Mesh = _sharedBubbleMesh,
                    MaterialOverride = _bubbleMat,
                    Position = bed,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                bubblesRoot.AddChild(mi);
                site.Bubbles.Add(new BubbleParticle
                {
                    Mesh = mi,
                    Origin = bed,
                    Phase = NextRange(rng, 0f, 1f),
                    Speed = NextRange(rng, 0.38f, 0.78f),
                    Radius = NextRange(rng, 0.45f, 1.15f)
                });
            }
        }

        private void AnimateLife(Vector3 viewerPos, float dt)
        {
            bool hasPlayer = Viewer != null && IsInstanceValid(Viewer);
            foreach (var site in _lakes.Values)
            {
                Vector3 near = NearestViewer(site.Lake.X, site.Lake.Z, viewerPos);
                float dx = site.Lake.X - near.X;
                float dz = site.Lake.Z - near.Z;
                float maxDist = MathF.Max(site.Lake.RadiusX, site.Lake.RadiusZ) + 75f;
                if (dx * dx + dz * dz > maxDist * maxDist) continue;

                for (int i = 0; i < site.Fish.Count; i++)
                    MoveFish(site, site.Fish[i], _elapsed, dt, near, hasPlayer);

                for (int i = 0; i < site.Bubbles.Count; i++)
                {
                    var b = site.Bubbles[i];
                    float p = (b.Phase + _elapsed * b.Speed * 0.22f) % 1f;
                    float y = Mathf.Lerp(b.Origin.Y, site.Lake.Surface - 0.04f, p);
                    float swayX = Mathf.Sin(_elapsed * 2.4f + b.Phase * 12f) * 0.16f;
                    float swayZ = Mathf.Cos(_elapsed * 2.1f + b.Phase * 9f) * 0.16f;
                    b.Mesh.Position = new Vector3(b.Origin.X + swayX, y, b.Origin.Z + swayZ);
                    b.Mesh.Scale = Vector3.One * b.Radius * (0.65f + 0.55f * p);
                }
            }
        }

        private static void MoveFish(LakeSite site, FishAgent f, float time, float dt, Vector3 viewerWorldPos, bool evade)
        {
            bool bottom = f.School == 3;
            float speed = f.School % 2 == 1 ? -0.17f : 0.19f + f.School * 0.035f;
            float a = time * speed + f.Angle + f.School * 2.08f + site.Variant;
            float rx = (bottom ? 6.0f : 4.6f + f.School * 2.4f) + f.Lane;
            float rz = (bottom ? 7.8f : 4.3f + f.School * 1.6f) + f.Lane * 0.7f;
            float depth = (bottom ? 4.9f : 1.10f + f.School * 1.20f) + f.Depth;

            Vector3 targetLocal = new Vector3(
                Mathf.Cos(a) * rx,
                site.Lake.Surface - depth + Mathf.Sin(a * 1.6f + f.Lane) * 0.38f,
                Mathf.Sin(a) * rz);

            if (dt > 0f && evade)
            {
                Vector3 viewerLocal = viewerWorldPos - new Vector3(site.Lake.X, 0f, site.Lake.Z);
                Vector3 away = targetLocal - viewerLocal;
                float dist = away.Length();
                if (dist > 0.001f && dist < 2.35f)
                {
                    float t = 1f - Mathf.InverseLerp(0.4f, 2.35f, dist);
                    targetLocal += (away / dist) * (t * 1.6f);
                }
            }

            float minY = site.Lake.Surface - DesertLake.BedDepth(site.Lake.RadiusAt(site.Lake.X + targetLocal.X, site.Lake.Z + targetLocal.Z)) + 0.45f;
            float maxY = site.Lake.Surface - 0.36f;
            targetLocal.Y = Mathf.Clamp(targetLocal.Y, Math.Min(minY, maxY), maxY);

            Vector3 prior = f.Position;
            Vector3 heading = new Vector3(-Mathf.Sin(a) * rx * speed, 0.15f * Mathf.Cos(a * 1.6f + f.Lane), Mathf.Cos(a) * rz * speed);
            float blend = dt > 0f ? 1f - Mathf.Exp(-5f * dt) : 1f;
            f.Position = dt > 0f ? prior.Lerp(targetLocal, blend) : targetLocal;

            Vector3 motion = f.Position - prior;
            Vector3 forward = dt > 0f && motion.LengthSquared() > 1e-5f ? motion.Normalized() : heading.Normalized();
            if (forward.LengthSquared() > 1e-4f)
            {
                Basis targetRot = Basis.LookingAt(forward, Vector3.Up);
                f.Orientation = dt > 0f ? f.Orientation.Orthonormalized().Slerp(targetRot, blend) : targetRot;   // kept true: a debug build refuses a drifted basis
            }

            f.Body.Position = f.Position;
            Vector3 currentScale = f.Body.Scale;
            f.Body.Basis = f.Orientation.Scaled(currentScale);
        }

        private static Vector3 BedLocal(DesertLake lake, float lx, float lz, float lift)
        {
            float wx = lake.X + lx;
            float wz = lake.Z + lz;
            return new Vector3(lx, lake.Surface - DesertLake.BedDepth(lake.RadiusAt(wx, wz)) + lift, lz);
        }

        private static float NextRange(Random rng, float a, float b) => a + (b - a) * (float)rng.NextDouble();

        private static void AddReed(PlantMeshBuilder mesh, Vector3 root, Random rng)
        {
            float angle = NextRange(rng, 0f, Mathf.Tau);
            float height = NextRange(rng, 0.66f, 1.60f);
            Vector3 edge = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Vector3 bend = Vector3.Up.Cross(edge) * NextRange(rng, 0.09f, 0.37f);
            Color green = new Color(0.12f, 0.19f, 0.061f).Lerp(new Color(0.54f, 0.50f, 0.23f), (float)rng.NextDouble());
            bool head = rng.NextDouble() > 0.66;
            int first = mesh.Count;
            for (int step = 0; step <= 6; step++)
            {
                float t = step / 6f;
                Vector3 centre = root + Vector3.Up * (t * height) + bend * (t * t);
                bool seedHead = head && step >= 5;
                Color tint = seedHead ? new Color(0.34f, 0.23f, 0.12f) : green * (0.65f + t * 0.43f);
                float radius = seedHead && step == 5 ? 0.039f : Mathf.Lerp(0.023f, 0.003f, t);
                mesh.Vertex(centre - edge * radius, tint, new Vector2(t, 1f));
                mesh.Vertex(centre + edge * radius, tint, new Vector2(t, 1f));
                if (step > 0)
                {
                    int a = first + step * 2 - 2;
                    int b = first + step * 2 - 1;
                    int c = first + step * 2 + 1;
                    int d = first + step * 2;
                    mesh.QuadDouble(a, b, c, d);
                }
            }
        }

        private static void AddBlade(PlantMeshBuilder blades, Vector3 root, bool pondweed, float maxHeight, Random rng)
        {
            float angle = NextRange(rng, 0f, Mathf.Tau);
            float height = MathF.Min(maxHeight, NextRange(rng, 0.40f, pondweed ? 2.1f : 1.54f));
            Vector3 direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Vector3 across = direction.Cross(Vector3.Up) * NextRange(rng, 0.047f, 0.114f);
            Color color = (pondweed ? ReedShadow : GrassShadow).Lerp(pondweed ? ReedTip : GrassTip, (float)rng.NextDouble());
            int first = blades.Count;
            for (int k = 0; k <= 5; k++)
            {
                float t = k / 5f;
                Vector3 p = root + Vector3.Up * (height * t) + direction * (t * t * height * 0.47f);
                float leafWidth = pondweed
                    ? 0.14f + Mathf.Sin(t * Mathf.Pi) * (1.43f + 0.36f * Mathf.Sin(k * 1.8f + angle))
                    : Mathf.Lerp(1f, 0.06f, t);
                Vector3 width = across * leafWidth;
                Color leaf = color * Mathf.Lerp(0.54f, 1.10f, t);
                blades.Vertex(p - width, leaf * 0.91f, new Vector2(t, 1f));
                blades.Vertex(p + direction * (width.Length() * 0.22f), leaf * 1.13f, new Vector2(t, 1f));
                blades.Vertex(p + width, leaf * 0.86f, new Vector2(t, 1f));
                if (k > 0)
                {
                    int next = first + k * 3;
                    blades.QuadDouble(next - 3, next - 2, next + 1, next);
                    blades.QuadDouble(next - 2, next - 1, next + 2, next + 1);
                }
            }
        }

        private static Mesh BuildFishMesh()
        {
            var body = new PlantMeshBuilder();
            float[] z = { -0.37f, -0.23f, 0.04f, 0.25f, 0.39f, 0.45f };
            float[] width = { 0.023f, 0.052f, 0.116f, 0.108f, 0.073f, 0.012f };
            for (int ring = 0; ring < z.Length; ring++)
            {
                for (int i = 0; i < 10; i++)
                {
                    float a = i * (Mathf.Tau / 10f);
                    float y = Mathf.Sin(a);
                    Color color = new Color(0.21f, 0.33f, 0.36f).Lerp(new Color(0.95f, 0.93f, 0.75f), (1f - y) * 0.5f);
                    body.Vertex(new Vector3(Mathf.Cos(a) * width[ring], y * width[ring] * 1.42f, -z[ring]), color,
                        new Vector2(Mathf.InverseLerp(0.10f, -0.65f, z[ring]), 2f));
                    if (ring == 0) continue;
                    int next = (i + 1) % 10;
                    int start = (ring - 1) * 10;
                    body.QuadSingle(start + i, start + next, start + next + 10, start + i + 10);
                }
            }

            Color fin = new Color(0.54f, 0.51f, 0.35f);
            body.TriDouble(new Vector3(0f, 0f, 0.30f), new Vector3(0f, 0.22f, 0.65f), new Vector3(0f, 0.015f, 0.53f), fin);
            body.TriDouble(new Vector3(0f, 0f, 0.30f), new Vector3(0f, 0.015f, 0.53f), new Vector3(0f, -0.18f, 0.65f), fin);
            body.TriDouble(new Vector3(0f, 0.08f, 0.17f), new Vector3(0f, 0.25f, -0.04f), new Vector3(0f, 0.11f, -0.18f), fin);
            for (int side = -1; side <= 1; side += 2)
            {
                body.TriDouble(new Vector3(side * 0.07f, -0.03f, -0.12f), new Vector3(side * 0.21f, -0.11f, 0.11f), new Vector3(side * 0.08f, -0.08f, 0.04f), fin);
                Vector3 eye = new Vector3(side * 0.105f, 0.031f, -0.27f);
                Color pupil = new Color(0.025f, 0.068f, 0.065f);
                body.TriDouble(eye + Vector3.Up * 0.025f, eye - Vector3.Up * 0.022f + Vector3.Back * 0.020f, eye - Vector3.Back * 0.028f, pupil);
            }
            return body.Finish();
        }

        private static Mesh LatheMesh(Vector2[] profile, int slices)
        {
            var pts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var idx = new List<int>();
            int ringLen = profile.Length;

            for (int s = 0; s <= slices; s++)
            {
                float a = s * (Mathf.Tau / slices);
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                float u = s / (float)slices;
                for (int p = 0; p < ringLen; p++)
                {
                    pts.Add(new Vector3(ca * profile[p].X, profile[p].Y, sa * profile[p].X));
                    uvs.Add(new Vector2(u, profile[p].Y));
                }
            }

            for (int s = 0; s < slices; s++)
            {
                int a0 = s * ringLen;
                int b0 = (s + 1) * ringLen;
                for (int p = 0; p < ringLen - 1; p++)
                {
                    idx.Add(a0 + p);
                    idx.Add(b0 + p + 1);
                    idx.Add(b0 + p);

                    idx.Add(a0 + p);
                    idx.Add(a0 + p + 1);
                    idx.Add(b0 + p + 1);
                }
            }

            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = 0; i < idx.Count; i++)
            {
                int k = idx[i];
                st.SetUV(uvs[k]);
                st.AddVertex(pts[k]);
            }
            st.GenerateNormals();
            return st.Commit();
        }

        private sealed class PlantMeshBuilder
        {
            private readonly List<Vector3> _verts = new();
            private readonly List<Color> _cols = new();
            private readonly List<Vector2> _uvs = new();
            private readonly List<int> _tris = new();

            public int Count => _verts.Count;
            public int VertexCount => _verts.Count;

            public void Vertex(Vector3 p, Color color, Vector2 uv)
            {
                _verts.Add(p);
                _cols.Add(color);
                _uvs.Add(uv);
            }

            public void QuadSingle(int a, int b, int c, int d)
            {
                _tris.Add(a); _tris.Add(b); _tris.Add(c);
                _tris.Add(a); _tris.Add(c); _tris.Add(d);
            }

            public void QuadDouble(int a, int b, int c, int d)
            {
                _tris.Add(a); _tris.Add(b); _tris.Add(c);
                _tris.Add(a); _tris.Add(c); _tris.Add(d);
                _tris.Add(a); _tris.Add(c); _tris.Add(b);
                _tris.Add(a); _tris.Add(d); _tris.Add(c);
            }

            public void TriDouble(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                int s = Count;
                Vertex(a, color, Vector2.Zero);
                Vertex(b, color, Vector2.Zero);
                Vertex(c, color, Vector2.Zero);
                _tris.Add(s); _tris.Add(s + 1); _tris.Add(s + 2);
                _tris.Add(s); _tris.Add(s + 2); _tris.Add(s + 1);
            }

            public Mesh Finish()
            {
                var st = new SurfaceTool();
                st.Begin(Mesh.PrimitiveType.Triangles);
                for (int i = 0; i < _tris.Count; i++)
                {
                    int k = _tris[i];
                    st.SetColor(_cols[k]);
                    st.SetUV(_uvs[k]);
                    st.AddVertex(_verts[k]);
                }
                st.GenerateNormals();
                return st.Commit();
            }
        }
    }
}
