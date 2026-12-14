using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>The sand of the open desert: the meshes of its chunks, and what lies on them (with the materials that
    /// draws it) and turns there.</summary>
    public sealed class DesertGround
    {
        public ShaderMaterial RockMaterial { get; }
        public ShaderMaterial FloraMaterial { get; }
        public ShaderMaterial GlowMaterial { get; }
        public ShaderMaterial LeafMaterial { get; private set; }
        public ShaderMaterial FrostLeafMaterial { get; private set; }

        private readonly Node3D _root;
        private readonly HashSet<(int cx, int cz)> _spawned = new();
        private readonly List<PropItem> _props = new(256);
        private readonly Dictionary<(BiomePropKind kind, bool alternate), List<ScatterInstance>> _buckets = new();
        private readonly List<Node3D> _windmillRotors = new();
        private readonly Dictionary<(int cx, int cz), List<Node>> _squareNodes = new();
        private readonly List<GeometryInstance3D> _farCopies = new();
        private bool _farShadows = true;

        /// <summary>A square's props are judged by the square's centre (a visibility range measures to the middle of what it
        /// hides), and they lie up to half a square around it.</summary>
        private const float HalfSquare = DesertScatterGen.Chunk * 0.5f;
        /// <summary>Where a square's rocks, boulders, cacti and bushes change to their simpler copy, from the square's
        /// centre: Unity judged each prop at LodNear; a whole square changes a little further, so that no simpler copy
        /// stands much nearer than that.</summary>
        private const float LodSwitch = DesertScatterGen.LodNear + 15f;
        /// <summary>A square at the edge of a range changes only this far past it, so it does not blink there.</summary>
        private const float RangeMargin = 8f;

        /// <summary>Do the simpler copies (past the near ring) cast a shadow? Not in the light picture of a shared screen
        /// (SplitLook.FarSceneryShadows), as in Unity.</summary>
        public bool FarShadows
        {
            get => _farShadows;
            set
            {
                if (_farShadows == value) return;
                _farShadows = value;
                _farCopies.RemoveAll(g => !GodotObject.IsInstanceValid(g));
                foreach (GeometryInstance3D g in _farCopies)
                    g.CastShadow = value ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }

        /// <summary>What lies on the sand is put under 'root'.</summary>
        public DesertGround(Node3D root)
        {
            _root = root;
            RockMaterial = ProceduralMaterials.CreateProp(smooth: 0f, fixedBrightness: true, detailScale: 0.45f, windSway: false);
            FloraMaterial = ProceduralMaterials.CreateProp(smooth: 0.14f, fixedBrightness: false, detailScale: 1.0f, windSway: true);
            GlowMaterial = ProceduralMaterials.CreateProp(smooth: 0.10f, fixedBrightness: true, detailScale: 0.6f, nightGlow: 1.0f, windSway: false);
            CreateLeafMaterials();
        }

        private void CreateLeafMaterials()
        {
            Shader shader = AssetLoader.LoadShaderOrNull("res://Shaders/desert_foliage.gdshader");
            Texture2D leaves = AssetLoader.LoadTextureOrNull("res://assets/Deserto/BiomeCanopy.png");
            if (shader == null || leaves == null) return;      // the trees are then drawn like the bushes
            LeafMaterial = new ShaderMaterial { Shader = shader };
            LeafMaterial.SetShaderParameter("_LeafMap", leaves);
            FrostLeafMaterial = new ShaderMaterial { Shader = shader };
            FrostLeafMaterial.SetShaderParameter("_LeafMap", leaves);
            FrostLeafMaterial.SetShaderParameter("_Frost", 0.97f);
        }

        // the trunk and limbs in the matter of bark, the cards of leaves in their own
        private ArrayMesh TreeMesh(BiomePropKind kind, bool alternate)
        {
            ArrayMesh mesh = BiomePropMeshes.Tree(kind, alternate);
            mesh.SurfaceSetMaterial(0, RockMaterial);
            mesh.SurfaceSetMaterial(1, (kind == BiomePropKind.FrostFir ? FrostLeafMaterial : LeafMaterial) ?? FloraMaterial);
            return mesh;
        }

        public static ChunkMeshPayload BuildChunk(int cx, int cz, float step)
        {
            float x0 = cx * DesertTerrainGen.ChunkSize, z0 = cz * DesertTerrainGen.ChunkSize;
            float x1 = x0 + DesertTerrainGen.ChunkSize, z1 = z0 + DesertTerrainGen.ChunkSize;
            List<HoleRect> holes = null;
            int scx0 = DesertWorld.CellOf(x0 - 20f), scx1 = DesertWorld.CellOf(x1 + 20f);
            int scz0 = DesertWorld.CellOf(z0 - 20f), scz1 = DesertWorld.CellOf(z1 + 20f);
            for (int sx = scx0; sx <= scx1; sx++)
                for (int sz = scz0; sz <= scz1; sz++)
                {
                    Site s = DesertWorld.SiteOf(sx, sz);
                    if (s != null && s.WellRect(out HoleRect h))
                    {
                        holes ??= new List<HoleRect>(2);
                        holes.Add(h);
                    }
                }

            ChunkData data = DesertTerrainGen.Build(cx, cz, step, holes);
            var tintColors = new Color[data.vertexCount];
            for (int i = 0; i < data.vertexCount; i++)
            {
                int t = i * 4;
                tintColors[i] = new Color(
                    data.tint[t] / 255f,
                    data.tint[t + 1] / 255f,
                    data.tint[t + 2] / 255f,
                    data.tint[t + 3] / 255f);
            }
            return new ChunkMeshPayload(
                data.pos,
                data.nrm,
                tintColors,
                data.tris,
                data.vertexCount,
                data.biome,
                hasHoles: holes != null && holes.Count > 0);
        }

        public void SpawnScatter(int cx, int cz)
        {
            if (!_spawned.Add((cx, cz))) return;

            DesertScatterGen.Build(cx, cz, _props);
            if (_props.Count == 0) return;
            var nodes = new List<Node>(16);
            _squareNodes[(cx, cz)] = nodes;

            _buckets.Clear();
            for (int i = 0; i < _props.Count; i++)
            {
                PropItem item = _props[i];
                BiomePropKind kind = (BiomePropKind)Math.Clamp((int)item.kind, 0, (int)BiomePropKind.Count - 1);
                float s = Mathf.Max(0.25f, item.scale);
                float yaw = Mathf.DegToRad(item.yaw);   // the shared rules count in degrees (a camp's tents face the fire)
                var basis = Basis.FromEuler(new Vector3(0f, yaw, 0f)).Scaled(new Vector3(s, s, s));
                var pos = new Vector3(item.x, item.y, item.z);

                if (kind == BiomePropKind.Windmill)
                {
                    var rotor = new MeshInstance3D
                    {
                        Name = $"WindmillRotor_{cx}_{cz}_{i}",
                        Mesh = BiomePropMeshes.WindmillRotor(),
                        MaterialOverride = RockMaterial,
                        Position = pos + basis * BiomePropMeshes.WindmillHub,
                        Rotation = new Vector3(0f, yaw, Mathf.DegToRad(i * 37f)),   // each mill at its own point of the turn
                        Scale = new Vector3(s, s, s)
                    };
                    DrawOut(rotor, 0f, DesertScatterGen.TierRadius[DesertScatterGen.Tier(Prop.Windmill)] + HalfSquare);
                    _root.AddChild(rotor);
                    _windmillRotors.Add(rotor);
                    nodes.Add(rotor);
                }

                // each tree has two shapes, and which one it is depends on the way it faces
                var key = (kind, BiomePropMeshes.IsTree(kind) && ((int)(item.yaw * 10f) & 1) != 0);
                if (!_buckets.TryGetValue(key, out List<ScatterInstance> list))
                {
                    list = new List<ScatterInstance>(8);
                    _buckets[key] = list;
                }
                list.Add(new ScatterInstance(new Transform3D(basis, pos), Colors.White));   // each mesh has its own colours
            }

            foreach (var kv in _buckets)
            {
                (BiomePropKind kind, bool alternate) = kv.Key;
                var prop = (Prop)kind;
                bool tree = BiomePropMeshes.IsTree(kind);
                ArrayMesh mesh = tree ? TreeMesh(kind, alternate) : BiomePropMeshes.Get(kind, low: false);
                // (a tree has its materials on its surfaces)
                Material mat = tree ? null : IsFloraOrSway(kind) ? FloraMaterial : IsGlowProp(kind) ? GlowMaterial : RockMaterial;
                // what stops a walker or a bike is the shared rule: boulders, trunks, the mill's tower; not the pebbles
                DesertScatterGen.Solid(prop, out float solidRadius, out float solidHeight);
                // Unity's drawing (DesertScatter): each tier out to its own radius, the simpler copy past the near ring,
                // and no shadow from the small things
                bool lod = !tree && BiomePropMeshes.HasLow(kind);
                float reach = DesertScatterGen.TierRadius[DesertScatterGen.Tier(prop)] + HalfSquare;
                bool casts = DesertScatterGen.CastsShadow(prop);

                ScatterBatchHandle handle = ScatterBatch.CreateTracked(
                    $"Scatter_{kind}{(alternate ? "B" : "")}_{cx}_{cz}",
                    mesh,
                    mat,
                    kv.Value,
                    _root,
                    solidRadius: solidRadius,
                    solidHeight: solidHeight,
                    registerKeepClear: true,
                    farMesh: lod ? BiomePropMeshes.Get(kind, low: true) : null);
                MultiMeshInstance3D near = handle.MeshInstance;
                near.CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
                DrawOut(near, 0f, lod ? LodSwitch : reach);
                _root.AddChild(near);
                nodes.Add(near);
                if (handle.SolidBody != null) nodes.Add(handle.SolidBody);
                if (handle.FarInstance is MultiMeshInstance3D far)
                {
                    far.CastShadow = casts && _farShadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
                    DrawOut(far, LodSwitch, reach);
                    _root.AddChild(far);
                    nodes.Add(far);
                    if (casts) _farCopies.Add(far);
                }
            }
        }

        /// <summary>The square is out of everyone's reach: its props, their colliders and its mills go (they come back
        /// the same, from the seed, if it is reached again).</summary>
        public void RemoveScatter(int cx, int cz)
        {
            if (!_spawned.Remove((cx, cz)) || !_squareNodes.Remove((cx, cz), out List<Node> nodes)) return;
            foreach (Node n in nodes)
                if (GodotObject.IsInstanceValid(n)) n.QueueFree();
            _farCopies.RemoveAll(g => !GodotObject.IsInstanceValid(g) || g.IsQueuedForDeletion());
        }

        /// <summary>Drawn between 'begin' and 'end' metres from the camera (to the middle of what it draws).</summary>
        private static void DrawOut(GeometryInstance3D g, float begin, float end)
        {
            g.VisibilityRangeBegin = begin;
            g.VisibilityRangeBeginMargin = begin > 0f ? RangeMargin : 0f;
            g.VisibilityRangeEnd = end;
            g.VisibilityRangeEndMargin = RangeMargin;
        }

        private static bool IsFloraOrSway(BiomePropKind k) => k switch
        {
            BiomePropKind.Tuft or BiomePropKind.Bush or BiomePropKind.MeadowGrass or
            BiomePropKind.Wildflowers or BiomePropKind.ForestFern or BiomePropKind.OasisPalm or
            BiomePropKind.Broadleaf or BiomePropKind.Fir or BiomePropKind.FrostFir => true,
            _ => false
        };

        private static bool IsGlowProp(BiomePropKind k) => k switch
        {
            BiomePropKind.GlacierShard or BiomePropKind.FirePit => true,
            _ => false
        };

        /// <summary>The sails turn with the wind.</summary>
        public void TurnWindmills(float wind, float dt)
        {
            for (int i = _windmillRotors.Count - 1; i >= 0; i--)
            {
                Node3D rotor = _windmillRotors[i];
                if (!GodotObject.IsInstanceValid(rotor))
                {
                    _windmillRotors.RemoveAt(i);
                    continue;
                }
                // the sails turn in their own plane (Node3D turns Z first, then yaw)
                float turned = rotor.Rotation.Z + Mathf.DegToRad(14f + 80f * wind) * dt;
                rotor.Rotation = new Vector3(0f, rotor.Rotation.Y, Mathf.PosMod(turned, Mathf.Tau));
            }
        }
    }
}
