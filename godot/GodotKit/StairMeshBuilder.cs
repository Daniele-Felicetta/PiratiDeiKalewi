using Godot;

namespace GodotKit
{
    /// <summary>
    /// Double-flight staircase builder (Rise = 0.193 m, Tread = 0.271 m, Width = 1.40 m,
    /// Platform = 1.20 m, 14 risers per flight) placed inside stair room bounds [ix0..ix1] x [iz0..iz1],
    /// plus reusable exterior stepped flights.
    /// </summary>
    public static class StairMeshBuilder
    {
        public const float Rise = 0.193f;
        public const float Tread = 0.271f;
        public const float Width = 1.40f;
        public const float Platform = 1.20f;
        private const float Thick = 0.30f;
        public const int Risers = 14;

        public static StaticBody3D CreateDoubleFlightInRoom(
            string name,
            float baseY,
            float ix0, float ix1,
            float iz0, float iz1,
            float wallThickness,
            bool noFloor,
            bool hasUpperFlights,
            bool roofExit,
            float levelHeight,
            Material material)
        {
            var body = new StaticBody3D { Name = name, Position = new Vector3(0f, baseY, 0f) };
            var mb = new MeshBatchBuilder();

            void AddBox(float x0, float x1, float y0, float y1, float z0, float z1)
            {
                float sx = x1 - x0, sy = y1 - y0, sz = z1 - z0;
                if (sx <= 0.01f || sy <= 0.01f || sz <= 0.01f) return;
                var pos = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
                var size = new Vector3(sx, sy, sz);
                mb.Box(material, pos, size, 0f, true, true, 0.35f);
                body.AddChild(new CollisionShape3D
                {
                    Shape = new BoxShape3D { Size = size },
                    Position = pos
                });
            }

            float uPlat = ix1 - Platform;
            if (noFloor)
                AddBox(uPlat, ix1 + wallThickness, -Thick, 0f, iz0, iz1);

            if (hasUpperFlights || roofExit)
            {
                float uTop = uPlat - Tread * (Risers - 1);
                // South flight: landing -> mid platform (going west)
                for (int i = 1; i < Risers; i++)
                {
                    float xb = uPlat - Tread * (i - 1);
                    float xa = xb - Tread;
                    AddBox(xa, xb, Rise * i - Thick, Rise * i, iz0, iz0 + Width);
                }
                // Mid platform
                AddBox(ix0, uTop, Rise * Risers - Thick, Rise * Risers, iz0, iz1);
                // North flight: mid platform -> upper landing (going east)
                for (int j = 1; j < Risers; j++)
                {
                    float xa = uTop + Tread * (j - 1);
                    float xb = xa + Tread;
                    AddBox(xa, xb, Rise * (Risers + j) - Thick, Rise * (Risers + j), iz1 - Width, iz1);
                }

                if (roofExit)
                {
                    float roof = levelHeight + 0.14f;
                    AddBox(uPlat, uPlat + 0.28f, roof - 0.14f - Thick, roof - 0.14f, iz1 - Width, iz1);
                    AddBox(uPlat + 0.28f, ix1 + wallThickness + 0.03f, roof - Thick, roof, iz0 - wallThickness, iz1 + wallThickness);
                    AddBox(uPlat + 0.28f, uPlat + 0.42f, roof, roof + 0.94f, iz0, iz1 - Width - 0.05f);
                    AddBox(uPlat + 0.28f, ix1 + wallThickness, roof, roof + 0.94f, iz0 - 0.14f, iz0);
                    AddBox(uPlat + 0.28f, ix1 + wallThickness, roof, roof + 0.94f, iz1, iz1 + 0.14f);
                }

                body.AddChild(new OmniLight3D
                {
                    Name = "StairLantern",
                    LightColor = new Color(1f, 0.70f, 0.38f),
                    LightEnergy = 2.2f,
                    OmniRange = 11f,
                    Position = new Vector3((ix0 + ix1) * 0.5f, 3.3f, (iz0 + iz1) * 0.5f)
                }.Pooled());
            }

            if (!mb.IsEmpty)
            {
                ArrayMesh mesh = mb.ToMesh(out _);
                body.AddChild(new MeshInstance3D { Name = "StairMesh", Mesh = mesh });
            }
            return body;
        }
    }
}
