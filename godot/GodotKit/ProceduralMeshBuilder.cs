using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable converter from engine-free flat mesh buffers (pos, nrm, colors, tris)
    /// into Godot ArrayMesh + StaticBody3D collision (ConcavePolygonShape3D / HeightMapShape3D).
    /// </summary>
    public static class ProceduralMeshBuilder
    {
        public static ArrayMesh BuildArrayMesh(
            float[] pos,
            float[] nrm,
            Color[] colors,
            int[] tris,
            int vertexCount,
            bool flipWinding = true,
            byte[] custom0Rgba = null,
            Vector2[] uv0 = null,
            Vector2[] uv1 = null)
        {
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                int k = i * 3;
                vertices[i] = new Vector3(pos[k], pos[k + 1], pos[k + 2]);
                normals[i] = new Vector3(nrm[k], nrm[k + 1], nrm[k + 2]);
            }

            var indices = new int[tris.Length];
            if (flipWinding)
            {
                for (int i = 0; i < tris.Length; i += 3)
                {
                    indices[i] = tris[i];
                    indices[i + 1] = tris[i + 2];
                    indices[i + 2] = tris[i + 1];
                }
            }
            else
            {
                Array.Copy(tris, indices, tris.Length);
            }

            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            if (uv0 != null && uv0.Length == vertexCount)
                arrays[(int)Mesh.ArrayType.TexUV] = uv0;
            if (uv1 != null && uv1.Length == vertexCount)
                arrays[(int)Mesh.ArrayType.TexUV2] = uv1;
            if (colors != null && colors.Length == vertexCount)
                arrays[(int)Mesh.ArrayType.Color] = colors;
            if (custom0Rgba != null && custom0Rgba.Length == vertexCount * 4)
                arrays[(int)Mesh.ArrayType.Custom0] = custom0Rgba;
            arrays[(int)Mesh.ArrayType.Index] = indices;

            var mesh = new ArrayMesh();
            Mesh.ArrayFormat flags = custom0Rgba != null && custom0Rgba.Length == vertexCount * 4
                ? (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Mesh.ArrayFormat.FormatCustom0Shift)
                : 0;
            if (vertices.Length > 0 && indices.Length > 0)
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, flags);
            return mesh;
        }

        /// <summary>
        /// Encodes biome weights (forest, ice, meadow, desert residual), rock slope/exposed ice,
        /// and region tint + salt/wetness alpha into Godot COLOR + CUSTOM0 streams.
        /// </summary>
        public static void EncodeTerrainStreams(
            int vertexCount,
            float[] tintR, float[] tintG, float[] tintB, float[] wetnessAlpha,
            float[] forestWeight, float[] iceWeight, float[] meadowWeight, float[] exposedIceOrSlope,
            out Color[] colors,
            out byte[] custom0Rgba)
        {
            colors = new Color[vertexCount];
            custom0Rgba = new byte[vertexCount * 4];
            for (int i = 0; i < vertexCount; i++)
            {
                colors[i] = new Color(
                    Mathf.Clamp(tintR[i], 0f, 1f),
                    Mathf.Clamp(tintG[i], 0f, 1f),
                    Mathf.Clamp(tintB[i], 0f, 1f),
                    Mathf.Clamp(wetnessAlpha[i], 0f, 1f));

                int k = i * 4;
                custom0Rgba[k] = (byte)Mathf.Clamp(Mathf.RoundToInt(forestWeight[i] * 255f), 0, 255);
                custom0Rgba[k + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(iceWeight[i] * 255f), 0, 255);
                custom0Rgba[k + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(meadowWeight[i] * 255f), 0, 255);
                custom0Rgba[k + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(exposedIceOrSlope[i] * 255f), 0, 255);
            }
        }

        public static HeightMapShape3D CreateHeightMapShape(float[] heights, int width, int depth)
        {
            var shape = new HeightMapShape3D
            {
                MapWidth = width,
                MapDepth = depth,
                MapData = heights
            };
            return shape;
        }

        public static ArrayMesh BuildFromSoA(
            float[] x, float[] y, float[] z,
            float[] r, float[] g, float[] b,
            int[] tris,
            bool flipWinding = true)
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);

            for (int i = 0; i < tris.Length; i += 3)
            {
                int i0 = tris[i];
                int i1 = flipWinding ? tris[i + 2] : tris[i + 1];
                int i2 = flipWinding ? tris[i + 1] : tris[i + 2];

                st.SetColor(new Color(r[i0], g[i0], b[i0]));
                st.AddVertex(new Vector3(x[i0], y[i0], z[i0]));

                st.SetColor(new Color(r[i1], g[i1], b[i1]));
                st.AddVertex(new Vector3(x[i1], y[i1], z[i1]));

                st.SetColor(new Color(r[i2], g[i2], b[i2]));
                st.AddVertex(new Vector3(x[i2], y[i2], z[i2]));
            }

            st.GenerateNormals();
            return st.Commit();
        }

        public static StaticBody3D CreateChunkNode(
            string name,
            Vector3 worldOrigin,
            ArrayMesh mesh,
            Material material,
            bool withCollision,
            bool castShadow = true,
            Shape3D overrideCollisionShape = null)
        {
            var body = new StaticBody3D
            {
                Name = name,
                Position = worldOrigin
            };

            var meshInstance = new MeshInstance3D
            {
                Name = "Mesh",
                Mesh = mesh,
                MaterialOverride = material,
                CastShadow = castShadow
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off
            };
            body.AddChild(meshInstance);

            if (withCollision && mesh != null && mesh.GetSurfaceCount() > 0)
            {
                Shape3D shape = overrideCollisionShape ?? mesh.CreateTrimeshShape();
                var collider = new CollisionShape3D
                {
                    Name = "Collider",
                    Shape = shape
                };
                body.AddChild(collider);
            }

            return body;
        }
    }
}
