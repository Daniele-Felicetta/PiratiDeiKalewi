using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>The rocks that float beside the island and the sand that pours off its edge: the translation of those parts of
    /// Unity's DesertIslandBody.Scenery.cs.</summary>
    public partial class DesertIslandSystem
    {
        private readonly List<(Node3D pivot, Vector3 at, Basis turn, float scale, float phase, float bob)> _floating = new();
        private float _floatingClock;

        private void BuildLooseRocks(int seed)
        {
            // a lump is a few metres across, not a hundred: a stone's grain, stretched a little
            ShaderMaterial stone = ProceduralMaterials.CreateProp(
                smooth: 0f, fixedBrightness: true, detailScale: 0.6f, fogMul: IslandFogMul, bounce: 0.42f, cliff: 0.7f, windSway: false);
            LayRockPhoto(stone, 0.7f, 2.2f);
            var shapes = new ArrayMesh[DesertIslandGen.ShardShapes];
            for (int k = 0; k < shapes.Length; k++) shapes[k] = RockMesh(DesertIslandGen.Shard(seed, k), stone, null);
            ShaderMaterial grass = ProceduralMaterials.CreateProp(fixedBrightness: true, fogMul: IslandFogMul);
            ArrayMesh tuft = BiomePropMeshes.Get(BiomePropKind.Tuft);

            var root = new Node3D { Name = "FloatingRocks", Position = new Vector3(0f, DesertIsland.FloorY, 0f) };
            AddChild(root);
            var list = DesertIslandScenery.Floating(seed);
            for (int i = 0; i < list.Count; i++)
            {
                DesertIslandScenery.Loose f = list[i];
                var pivot = new Node3D { Name = "FloatingRock" };
                var rest = new Vector3(f.x, f.y, f.z);
                Basis turn = Degrees(f.pitch * 0.45f, f.yaw, f.pitch * 0.2f);
                pivot.Transform = new Transform3D(turn * Basis.FromScale(Vector3.One * f.scale), rest);
                pivot.AddChild(new MeshInstance3D { Mesh = shapes[i % shapes.Length], Position = new Vector3(0f, -IslandMesh.Lift, 0f) });
                if (f.scale > 0.8f)   // the bigger ones took some of the turf with them
                    for (int t = 0; t < 4; t++)
                    {
                        float a = t * 1.9f + f.yaw * 0.1f, d = 0.18f + 0.17f * t;
                        pivot.AddChild(new MeshInstance3D
                        {
                            Mesh = tuft,
                            MaterialOverride = grass,
                            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                            Transform = new Transform3D(
                                Degrees(0f, a * 57f, 0f) * Basis.FromScale(Vector3.One * Mathf.Min(1.1f / f.scale, 1f)),
                                new Vector3(Mathf.Cos(a) * d, 0.27f, Mathf.Sin(a) * d))
                        });
                    }
                root.AddChild(pivot);
                _floating.Add((pivot, rest, turn, f.scale, f.phase, f.bob));
            }
        }

        /// <summary>A rotation given as Unity gives it (degrees; about z, then x, then y).</summary>
        private static Basis Degrees(float x, float y, float z) =>
            Basis.FromEuler(new Vector3(Mathf.DegToRad(x), Mathf.DegToRad(y), Mathf.DegToRad(z)), EulerOrder.Yxz);

        private void TickFloating(float dt)
        {
            _floatingClock += dt;
            foreach (var h in _floating)
            {
                float a = _floatingClock * 0.42f + h.phase;
                Basis sway = Degrees(Mathf.Sin(a * 0.57f) * 2.5f, Mathf.Sin(a * 0.31f) * 4f, 0f);
                h.pivot.Transform = new Transform3D(h.turn * sway * Basis.FromScale(Vector3.One * h.scale),
                    h.at + new Vector3(0f, Mathf.Sin(a) * h.bob, 0f));
            }
        }

        private void BuildSandFalls(int seed)
        {
            Shader shader = AssetLoader.LoadShaderOrNull("res://Shaders/island_sandfall.gdshader");
            if (shader == null)
            {
                GD.PushWarning("Island: the sand fall shader is missing");
                return;
            }
            var sand = new ShaderMaterial { Shader = shader };
            sand.SetShaderParameter("_FogMul", IslandFogMul);
            ProceduralMaterials.RegisterAtmosphereMaterial(sand, AtmosphereMaterialRole.Prop);
            var falls = DesertIslandScenery.Falls(seed);
            for (int i = 0; i < falls.Count; i++)
                AddChild(new MeshInstance3D
                {
                    Name = "SandFall",
                    Mesh = FallMesh(falls[i], i),
                    MaterialOverride = sand,
                    Position = new Vector3(0f, DesertIsland.FloorY, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    ExtraCullMargin = falls[i].width * 3f + 2f   // the shader moves the points sideways
                });
        }

        /// <summary>A stream of sand: pairs of points down its middle line, which the shader draws apart sideways as the camera
        /// sees it. UV: the side (-1 or 1) and the way down (0..1); UV2: the width there (m) and the metres fallen.</summary>
        private static ArrayMesh FallMesh(DesertIslandScenery.Fall f, int k)
        {
            const int Rows = 40;
            var v = new Vector3[(Rows + 1) * 2];
            var uv = new Vector2[v.Length];
            var uv2 = new Vector2[v.Length];
            var t = new int[Rows * 6];
            for (int j = 0; j <= Rows; j++)
            {
                float u = j / (float)Rows, down = f.length * Mathf.Pow(u, 1.5f), away = DesertIslandScenery.FallOut(down);
                var p = new Vector3(f.x + f.outX * away, DesertIsland.DeckY + 0.03f - down, f.z + f.outZ * away);
                float wide = f.width * (0.55f + 2.1f * u);
                for (int side = 0; side < 2; side++)
                {
                    int i = j * 2 + side;
                    v[i] = p;
                    uv[i] = new Vector2(side * 2f - 1f, down / f.length);
                    uv2[i] = new Vector2(wide, down + k * 37f);
                }
                if (j == Rows) continue;
                int a = j * 2, o = j * 6;
                t[o] = a; t[o + 1] = a + 2; t[o + 2] = a + 1; t[o + 3] = a + 1; t[o + 4] = a + 2; t[o + 5] = a + 3;
            }
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = v;
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
            arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
            arrays[(int)Mesh.ArrayType.Index] = t;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
    }
}
