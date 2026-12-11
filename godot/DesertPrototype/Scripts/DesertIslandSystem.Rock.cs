using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>The rock of the flying island and what is fixed on it: the deck with its edge and the long tapering body under
    /// it (<see cref="DesertIslandGen"/> makes the shape), the torn rim, the stone jetty with its davit, and the twelve cleats
    /// where the men's ropes are tied. The translation of Unity's DesertIslandBody.Rock.cs: same pieces, same numbers.</summary>
    public partial class DesertIslandSystem
    {
        /// <summary>Two faces of the rock that meet at more than this angle (degrees) have a sharp edge between them (the
        /// ledges, the spurs, the lip); under it their normals are averaged.</summary>
        private const float CreaseDegrees = 30f;
        /// <summary>What is left of the low fog for what hangs 200 m up.</summary>
        private const float IslandFogMul = 0.4f;

        private static readonly Color PierPaving = new(0.38f, 0.34f, 0.29f), PierStone = new(0.44f, 0.39f, 0.32f),
            PierDark = new(0.33f, 0.29f, 0.25f), PierTimber = new(0.30f, 0.20f, 0.12f), PierIron = new(0.16f, 0.16f, 0.17f),
            PierIronLight = new(0.30f, 0.29f, 0.28f), PierLamp = new(1f, 0.74f, 0.32f);

        private void BuildRock(int seed, Material rock)
        {
            if (rock is ShaderMaterial shaded) LayRockPhoto(shaded, 0.7f, 6.5f);
            Material ground = GroundMaterial(seed) ?? rock;

            // the deck is what the eye takes for ground, and it is ground
            RockPiece("FlyingIslandRock", RockMesh(DesertIslandGen.Build(seed), rock, ground), true);
            // the torn rim: chips of the paving where nothing may jut (only seen), the slabs of the lip and the ledges just
            // under it (one can drop onto them and jump back), and lower down the rock that is only seen
            DesertIslandGen.Rimwork rim = DesertIslandGen.Rim(seed);
            RockPiece("RimChips", RockMesh(rim.chips, rock, ground), false);
            RockPiece("RimSlabs", RockMesh(rim.slabs, rock, ground), true);
            RockPiece("RimLedges", RockMesh(rim.ledges, rock, null), true);
            RockPiece("RimBulges", RockMesh(rim.bulges, rock, null), false);
        }

        /// <summary>The material of the deck (island_ground.gdshader): the map of the ground from the seed, the flagstones of
        /// the churchyard, the desert's ground atlas. Null if the shader is not there: the deck then keeps the rock's.</summary>
        private static Material GroundMaterial(int seed) => DeckMaterial(DesertIslandScenery.Map(seed), DesertIslandScenery.MapWidth,
            DesertIslandScenery.MapHeight, new Vector4(DesertIslandScenery.MapX0, DesertIslandScenery.MapZ0,
                1f / (DesertIslandScenery.MapX1 - DesertIslandScenery.MapX0), 1f / (DesertIslandScenery.MapZ1 - DesertIslandScenery.MapZ0)),
            new Vector4(DesertIslandYard.RunwayX, DesertIslandYard.RunwayHalfWidth, DesertIslandYard.RunwayNorthZ, 0f));

        /// <summary>The same for any deck: its map of the ground (width by height texels over 'rect': x0, z0, one over its
        /// width and depth) and its runway.</summary>
        internal static Material DeckMaterial(byte[] zone, int width, int height, Vector4 rect, Vector4 runway)
        {
            Shader shader = AssetLoader.LoadShaderOrNull("res://Shaders/island_ground.gdshader");
            if (shader == null)
            {
                GD.PushWarning("Island: the ground shader is missing");
                return null;
            }
            var material = new ShaderMaterial { Shader = shader };
            var map = Image.CreateFromData(width, height, false, Image.Format.Rgba8, zone);
            map.GenerateMipmaps();
            material.SetShaderParameter("_Zone", ImageTexture.CreateFromImage(map));
            material.SetShaderParameter("_ZoneRect", rect);

            Texture2D slabs = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_lastre_base.png");
            Texture2D normal = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_lastre_normal.png");
            Texture2D mask = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_lastre_mask.png");
            if (slabs != null && normal != null && mask != null)
            {
                material.SetShaderParameter("_SlabBase", slabs);
                material.SetShaderParameter("_SlabNormal", normal);
                material.SetShaderParameter("_SlabMask", mask);
                material.SetShaderParameter("_Slabs", 1f);
            }
            else GD.PushWarning("Island: the flagstones of the churchyard are missing (python tools/godot_kit.py sync-assets)");

            Texture2D atlas = AssetLoader.LoadTextureOrNull("res://assets/Deserto/BiomeGround.png");
            Texture2D sand = AssetLoader.LoadTextureOrNull("res://assets/Deserto/SandGrain.png");
            if (atlas != null) material.SetShaderParameter("_BiomeGround", atlas);
            if (sand != null) material.SetShaderParameter("_SandGrain", sand);
            material.SetShaderParameter("_SlabTile", 4.8f);
            material.SetShaderParameter("_Runway", runway);
            material.SetShaderParameter("_FogMul", IslandFogMul);
            ProceduralMaterials.RegisterAtmosphereMaterial(material, AtmosphereMaterialRole.Prop);
            return material;
        }

        /// <summary>A photograph of solid stone (the cathedral's) on the rock: from near, it is stone and not a flat colour.</summary>
        internal static void LayRockPhoto(ShaderMaterial material, float amount, float tile)
        {
            Texture2D photo = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_massello_base.png");
            Texture2D relief = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_massello_normal.png");
            if (photo == null || relief == null)
            {
                GD.PushWarning("Island: the stone photograph is missing (python tools/godot_kit.py sync-assets)");
                return;
            }
            material.SetShaderParameter("_RockBase", photo);
            material.SetShaderParameter("_RockNormal", relief);
            material.SetShaderParameter("_RockPhoto", amount);
            material.SetShaderParameter("_RockTile", tile);
        }

        private void RockPiece(string name, ArrayMesh mesh, bool solid)
        {
            Node3D node = solid ? new StaticBody3D() : new Node3D();
            node.Name = name;
            node.Position = new Vector3(0f, DesertIsland.FloorY - IslandMesh.Lift, 0f);
            node.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh });
            if (solid) node.AddChild(new CollisionShape3D { Name = "Collider", Shape = mesh.CreateTrimeshShape() });
            AddChild(node);
        }

        /// <summary>The body as a mesh: the colours of the shape, and normals that are smooth where the rock bends and sharp
        /// where it breaks (<see cref="CreaseDegrees"/>): a vertex is copied for each side of a sharp edge. Vertices at the same
        /// place count as one. With a 'ground' the deck (the triangles before the lip) is a second surface.</summary>
        internal static ArrayMesh RockMesh(DesertIslandGen.Body b, Material rock, Material ground)
        {
            int nv = b.VertexCount, nt = b.TriangleCount;
            int[] tri = b.tris;
            var at = new Vector3[nv];
            var places = new Dictionary<Vector3I, int>(nv);
            var place = new int[nv];
            for (int i = 0; i < nv; i++)
            {
                at[i] = new Vector3(b.x[i], b.y[i] + IslandMesh.Lift, b.z[i]);
                var key = new Vector3I(Mathf.RoundToInt(at[i].X * 1000f), Mathf.RoundToInt(at[i].Y * 1000f), Mathf.RoundToInt(at[i].Z * 1000f));
                if (!places.TryGetValue(key, out int p)) { p = places.Count; places.Add(key, p); }
                place[i] = p;
            }
            // the faces and, for every place, the corners of the faces round it (a list per place)
            var area = new Vector3[nt];
            var face = new Vector3[nt];
            var first = new int[places.Count];
            for (int p = 0; p < first.Length; p++) first[p] = -1;
            var next = new int[nt * 3];
            for (int t = 0; t < nt; t++)
            {
                area[t] = (at[tri[t * 3 + 1]] - at[tri[t * 3]]).Cross(at[tri[t * 3 + 2]] - at[tri[t * 3]]);
                face[t] = area[t].Normalized();
                for (int c = 0; c < 3; c++) { int corner = t * 3 + c, p = place[tri[corner]]; next[corner] = first[p]; first[p] = corner; }
            }
            float sharp = Mathf.Cos(Mathf.DegToRad(CreaseDegrees));
            var pos = new List<Vector3>(nv * 2);
            var nrm = new List<Vector3>(nv * 2);
            var col = new List<Color>(nv * 2);
            var uv = new List<Vector2>(nv * 2);
            var made = new Dictionary<(int, Vector3I), int>(nv * 2);
            var idx = new int[nt * 3];
            for (int corner = 0; corner < idx.Length; corner++)
            {
                int t = corner / 3, v = tri[corner];
                Vector3 sum = Vector3.Zero;
                for (int o = first[place[v]]; o >= 0; o = next[o])
                    if (face[o / 3].Dot(face[t]) >= sharp) sum += area[o / 3];
                Vector3 n = sum.LengthSquared() > 1e-12f ? sum.Normalized() : face[t].LengthSquared() > 0.5f ? face[t] : Vector3.Up;
                var key = (v, new Vector3I(Mathf.RoundToInt(n.X * 512f), Mathf.RoundToInt(n.Y * 512f), Mathf.RoundToInt(n.Z * 512f)));
                if (!made.TryGetValue(key, out int i))
                {
                    i = pos.Count;
                    made.Add(key, i);
                    pos.Add(at[v]);
                    nrm.Add(n);
                    col.Add(new Color(b.r[v], b.g[v], b.b[v], b.a[v]));   // linear colours; alpha is the amount of paving
                    uv.Add(new Vector2(0f, IslandMesh.Stone));
                }
                idx[corner] = i;
            }
            var mesh = new ArrayMesh();
            int deck = ground != null ? b.lipFirst * 3 : 0;
            IslandMesh.AddSurface(mesh, pos, nrm, col, uv, idx, deck, idx.Length - deck, rock);
            IslandMesh.AddSurface(mesh, pos, nrm, col, uv, idx, 0, deck, ground);
            return mesh;
        }

        private ShaderMaterial _fixtureMaterial;

        /// <summary>The same shader as the rock, with the grain of a stone (the top of the jetty is paved like the deck).</summary>
        private ShaderMaterial FixtureMaterial() => _fixtureMaterial ??= ProceduralMaterials.CreateProp(
            smooth: 0.12f, fixedBrightness: true, paving: 1f, fogMul: IslandFogMul, bounce: 0.4f, windSway: false);

        private void BuildJetty()
        {
            var m = new IslandMesh();
            float top = DesertIsland.DeckY, x0 = DesertIsland.JettyX, hw = DesertIsland.JettyHalfWidth;
            float z0 = DesertIsland.PlateauZ0, z1 = DesertIsland.JettyEndZ, len = DesertIsland.JettyLength, zc = (z0 + z1) * 0.5f;

            // the pier: three steps that taper under the deck, so that it reads as rock cut into a pier and not as a plank
            m.Surf = IslandMesh.Stone;
            m.Pave = 1f;
            m.Box(new Vector3(x0, top - 1.5f, zc), new Vector3(hw * 2f, 3.0f, len), PierPaving);
            m.Pave = 0f;
            m.Box(new Vector3(x0, top - 3.7f, zc - 0.4f), new Vector3(hw * 2f - 1.0f, 1.5f, len - 2.6f), PierStone);
            m.Box(new Vector3(x0, top - 5.1f, zc - 0.8f), new Vector3(hw * 2f - 2.0f, 1.4f, len - 5.4f), PierDark);
            // the low walls on both sides, and the two pillars at the end
            float wallZ = zc - 0.2f, wallLen = len - 1.2f;
            m.Box(new Vector3(x0 - (hw - 0.2f), top + 0.45f, wallZ), new Vector3(0.4f, 0.9f, wallLen), PierStone);
            m.Box(new Vector3(x0 + (hw - 0.2f), top + 0.45f, wallZ), new Vector3(0.4f, 0.9f, wallLen), PierStone);
            float pz = z1 + 0.5f, pillarX = hw - 0.35f;
            for (int s = -1; s <= 1; s += 2)
            {
                m.Box(new Vector3(x0 + s * pillarX, top + 2.6f, pz), new Vector3(0.6f, 5.2f, 0.6f), PierStone);
                m.Box(new Vector3(x0 + s * pillarX, top + 5.3f, pz), new Vector3(0.82f, 0.22f, 0.82f), PierDark);
            }

            // the davit: a timber across the pillars, an arm that reaches past the end, and the pulley (its wheel's lowest
            // point is where the climbing rope hangs from)
            m.Surf = IslandMesh.Organic;
            float beamY = top + 5.5f, ropeZ = DesertIsland.RopeZ, wheelY = DesertIsland.RopeTopHeight + 0.25f;
            m.Beam(new Vector3(x0 - pillarX - 0.3f, beamY, pz), new Vector3(x0 + pillarX + 0.3f, beamY, pz), 0.3f, 0.34f, PierTimber);
            m.Beam(new Vector3(x0, beamY, pz), new Vector3(x0, beamY, ropeZ - 0.25f), 0.24f, 0.28f, PierTimber);
            m.Beam(new Vector3(x0, beamY - 0.1f, pz + 0.55f), new Vector3(x0, beamY - 0.1f, ropeZ + 0.1f), 0.16f, 0.16f, PierTimber);
            m.Surf = IslandMesh.Smooth;
            m.Frustum(new Vector3(x0 - 0.1f, wheelY, ropeZ), new Vector3(x0 + 0.1f, wheelY, ropeZ), 0.25f, 0.25f, 16, PierIronLight);
            m.Frustum(new Vector3(x0 - 0.26f, wheelY, ropeZ), new Vector3(x0 + 0.26f, wheelY, ropeZ), 0.04f, 0.04f, 8, PierIron);
            m.Box(new Vector3(x0 - 0.17f, (beamY + wheelY) * 0.5f, ropeZ), new Vector3(0.04f, beamY - wheelY + 0.1f, 0.14f), PierIron);
            m.Box(new Vector3(x0 + 0.17f, (beamY + wheelY) * 0.5f, ropeZ), new Vector3(0.04f, beamY - wheelY + 0.1f, 0.14f), PierIron);
            // a lantern on each pillar, on top of the timber: it is what one finds at night from far down
            for (int s = -1; s <= 1; s += 2) m.Lantern(new Vector3(x0 + s * pillarX, beamY + 0.17f, pz), 0.34f, 0.42f, PierIron, PierLamp);

            // the twelve cleats on the south edge and the post of each, where its rope turns over the edge
            for (int k = 0; k < DesertIsland.MaxMen; k++)
            {
                float x = DesertIsland.AnchorX(k), cz = DesertIsland.AnchorZ, fz = DesertIsland.PlateauZ0 + 0.02f;
                // a mooring cleat: a stone foot, an iron collar, a slim post and a bar across its top that runs the way the rope goes
                m.Surf = IslandMesh.Stone;
                m.Frustum(new Vector3(x, top, cz), new Vector3(x, 0.42f, cz), 0.38f, 0.30f, 10, PierStone, false, true);
                m.Surf = IslandMesh.Smooth;
                m.Frustum(new Vector3(x, 0.42f, cz), new Vector3(x, 0.52f, cz), 0.35f, 0.35f, 10, PierIronLight);
                m.Frustum(new Vector3(x, 0.52f, cz), new Vector3(x, 1.02f, cz), 0.15f, 0.11f, 8, PierIron);
                m.Box(new Vector3(x, 1.08f, cz), new Vector3(0.16f, 0.14f, 0.84f), PierIronLight);
                m.Box(new Vector3(x, 1.12f, cz - 0.4f), new Vector3(0.2f, 0.2f, 0.12f), PierIron);
                m.Box(new Vector3(x, 1.12f, cz + 0.4f), new Vector3(0.2f, 0.2f, 0.12f), PierIron);
                m.Box(new Vector3(x, 0.42f, fz), new Vector3(0.16f, 0.88f, 0.16f), PierIron);
                m.Frustum(new Vector3(x - 0.22f, 0.91f, fz), new Vector3(x + 0.22f, 0.91f, fz), 0.07f, 0.07f, 8, PierIronLight);
            }

            AddChild(new MeshInstance3D
            {
                Name = "JettyAndFixtures",
                Mesh = m.ToMesh(FixtureMaterial()),
                Position = new Vector3(0f, DesertIsland.FloorY - IslandMesh.Lift, 0f)
            });

            // what is touched: the pier, its walls, the pillars and the cleats (no more than boxes)
            var solid = new StaticBody3D { Name = "Jetty", Position = new Vector3(0f, DesertIsland.FloorY, 0f) };
            void Block(Vector3 centre, Vector3 size) =>
                solid.AddChild(new CollisionShape3D { Position = centre, Shape = new BoxShape3D { Size = size } });
            Block(new Vector3(x0, top - 1.5f, zc), new Vector3(hw * 2f, 3.0f, len));
            Block(new Vector3(x0 - (hw - 0.2f), top + 0.45f, wallZ), new Vector3(0.4f, 0.9f, wallLen));
            Block(new Vector3(x0 + (hw - 0.2f), top + 0.45f, wallZ), new Vector3(0.4f, 0.9f, wallLen));
            for (int s = -1; s <= 1; s += 2) Block(new Vector3(x0 + s * pillarX, top + 2.6f, pz), new Vector3(0.6f, 5.2f, 0.6f));
            for (int k = 0; k < DesertIsland.MaxMen; k++)
                Block(new Vector3(DesertIsland.AnchorX(k), 0.58f, DesertIsland.AnchorZ), new Vector3(0.6f, 1.2f, 0.6f));
            AddChild(solid);
        }
    }
}
