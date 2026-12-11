using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>The hangar and the runway of the flying island: a tin roof on steel posts east of the cathedral with the
    /// bikes side by side under it (one shelter for every row, that is for every seat of a split screen), a strip of
    /// translucent sheet in every span that lets the day in, the name boards and the night lamps, the strip of hard earth
    /// marked with whitewashed stones and the windsock, and the bell that calls the vehicles home. The translation of
    /// Unity's DesertIslandBody.Hangar.cs: same pieces, same numbers.</summary>
    public partial class DesertIslandSystem
    {
        private static readonly Color HangarSteel = new(0.11f, 0.11f, 0.12f), HangarRust = new(0.34f, 0.17f, 0.10f),
            HangarBoard = new(0.07f, 0.06f, 0.055f), HangarTin = new(0.30f, 0.29f, 0.275f), HangarTinUnder = new(0.33f, 0.31f, 0.28f),
            SignGold = new(0.95f, 0.78f, 0.38f), SkylightTop = new(0.52f, 0.50f, 0.41f), SkylightGlow = new(1f, 0.93f, 0.77f);
        /// <summary>The roof of a shelter is high at the front, where the bikes come out and the sign is, and falls towards
        /// the back (the heights of the posts).</summary>
        private const float ShelterFrontHigh = 3.45f, ShelterBackHigh = 2.75f;
        /// <summary>The height of the middle of the name boards over the deck.</summary>
        private const float NameBoardHeight = 2.45f;
        private const float SkylightFill = 4.2f;

        private StandardMaterial3D _skylightMat, _bulbMat;
        private static ImageTexture _skylightSheet;
        private readonly List<SpotLight3D> _hangarSkylights = new();
        private float _skylightDay = -1f;

        private void BuildHangarAndRunway()
        {
            BuildHangar();
            BuildRunway();
        }

        /// <summary>Everything of the shelters, built again when the number of rows changes (<see cref="SetHangarRows"/>).</summary>
        private void BuildHangar()
        {
            var hangar = new StaticBody3D { Name = "Hangar10Bay" };
            AddChild(hangar);
            _hangar = hangar;
            _hangarSkylights.Clear();
            _skylightDay = -1f;

            var steel = new StandardMaterial3D { AlbedoColor = HangarSteel, Metallic = 0.55f, Roughness = 0.55f };
            var board = new StandardMaterial3D { AlbedoColor = HangarBoard, Metallic = 0.2f, Roughness = 0.6f };
            _bulbMat = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.05f, 0.05f), EmissionEnabled = true, Emission = new Color(1f, 0.86f, 0.55f), EmissionEnergyMultiplier = 0.15f };
            _skylightSheet ??= SkylightSheet();
            _skylightMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.50f, 0.47f, 0.38f),
                AlbedoTexture = _skylightSheet,
                Roughness = 0.65f,
                EmissionEnabled = true,
                Emission = SkylightGlow,
                EmissionTexture = _skylightSheet,
                EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };

            for (int row = 0; row < _hangarRows; row++) BuildShelter(hangar, row, steel);

            // ---- the sign on the front fascia of the first shelter, facing south (where the bikes come out and where one
            // arrives from the cathedral)
            float top = DesertIsland.FloorY + DesertIsland.DeckY;
            DesertIslandYard.ShelterRect(0, out float x0, out float z0, out float x1, out _);
            hangar.AddChild(new Label3D
            {
                Text = "HANGAR  ·  BOZZO MOTO",
                Modulate = SignGold,
                FontSize = 96,
                OutlineSize = 0,
                PixelSize = 0.004f,
                Position = new Vector3((x0 + x1) * 0.5f, top + ShelterFrontHigh - 0.2f, z0 - 0.56f),
                Rotation = new Vector3(0f, Mathf.Pi, 0f),
                Scale = Handedness.Mirror
            });

            // ---- the name board of every bay of the first row, hung on two thin rods over the nose of its bike
            _hangarBoardLabels.Clear();
            for (int k = 0; k < DesertIslandYard.Bays; k++)
            {
                DesertIslandYard.Bay(0, k, out float bx, out float bz);
                float tz = bz - 1.05f, hung = top + NameBoardHeight, under = top - DesertIsland.DeckY + ShelterUnderside(0, tz);
                for (int s = -1; s <= 1; s += 2)
                    Part(hangar, new BoxMesh { Size = new Vector3(0.018f, under - hung - 0.22f, 0.018f) }, steel, new Vector3(bx + s * 0.5f, (under + hung + 0.22f) * 0.5f, tz));
                Part(hangar, new BoxMesh { Size = new Vector3(1.3f, 0.44f, 0.04f) }, board, new Vector3(bx, hung, tz));
                var label = new Label3D
                {
                    Text = k == 0 ? "RUGGINE" : "libera",
                    Modulate = k == 0 ? SignGold : new Color(SignGold, 0.22f),
                    FontSize = 64,
                    OutlineSize = 0,
                    Position = new Vector3(bx, hung, tz - 0.025f),
                    Rotation = new Vector3(0f, Mathf.Pi, 0f),
                    Scale = Handedness.Mirror
                };
                FitNameBoard(label);
                hangar.AddChild(label);
                _hangarBoardLabels.Add(label);
            }
        }

        /// <summary>A bike's name fits its board (1.24 m): letters up to 22 cm tall, smaller for a long name.</summary>
        private static void FitNameBoard(Label3D label)
        {
            float wide = ThemeDB.FallbackFont.GetStringSize(label.Text, HorizontalAlignment.Left, -1f, label.FontSize).X;
            label.PixelSize = Mathf.Min(0.0035f, 1.18f / Mathf.Max(1f, wide));
        }

        /// <summary>The height of the underside of the roof of the shelter of a row over the point z (island frame).</summary>
        private static float ShelterUnderside(int row, float z)
        {
            DesertIslandYard.ShelterRect(row, out _, out float z0, out _, out float z1);
            return DesertIsland.DeckY + 0.045f + Mathf.Lerp(ShelterFrontHigh, ShelterBackHigh, Mathf.Clamp(Mathf.InverseLerp(z0 - 0.45f, z1 + 0.45f, z), 0f, 1f));
        }

        /// <summary>The x of the line k between the bays (0 is west of the first bay).</summary>
        private static float LineX(int k) => DesertIslandYard.HangarX0 + DesertIslandYard.BayPitch * (k - 0.5f);

        /// <summary>One shelter: the iron strips between the bays, the posts between the bays (never in front of a muzzle),
        /// the corrugated roof that falls to the back with its front fascia, the translucent strips and the lamps.</summary>
        private void BuildShelter(StaticBody3D hangar, int row, Material steel)
        {
            DesertIslandYard.ShelterRect(row, out float x0, out float z0, out float x1, out float z1);
            DesertIslandYard.Bay(row, 0, out _, out float bz);
            float cx = (x0 + x1) * 0.5f, w = x1 - x0, top = DesertIsland.DeckY, floor = DesertIsland.FloorY;
            var m = new IslandMesh { Surf = IslandMesh.Rust };

            // the floor is the old paving of the deck; the bays are marked by strips of iron set into it
            for (int k = 0; k <= DesertIslandYard.Bays; k++)
                m.Box(new Vector3(LineX(k), top + 0.008f, bz), new Vector3(0.07f, 0.016f, 2.7f), HangarRust, true, false);

            // the posts, on one line in two between the bays (the outer ones too), at the front and at the back
            m.Surf = IslandMesh.Smooth;
            for (int k = 0; k <= DesertIslandYard.Bays; k += 2)
            {
                float px = LineX(k);
                var front = new Vector3(px, top + ShelterFrontHigh * 0.5f, z0 + 0.12f);
                var back = new Vector3(px, top + ShelterBackHigh * 0.5f, z1 - 0.12f);
                m.Box(front, new Vector3(0.16f, ShelterFrontHigh, 0.16f), HangarSteel);
                m.Box(back, new Vector3(0.16f, ShelterBackHigh, 0.16f), HangarSteel);
                Solid(hangar, front + Vector3.Up * floor, new Vector3(0.16f, ShelterFrontHigh, 0.16f));
                Solid(hangar, back + Vector3.Up * floor, new Vector3(0.16f, ShelterBackHigh, 0.16f));
            }

            // the roof: old corrugated tin that falls to the back, its ridges seen from above and from below, on rafters
            // over the posts and three purlins across them; and the fascia at its high front edge
            m.Surf = IslandMesh.Rust;
            var roofS = new Vector3(cx, top + ShelterFrontHigh + 0.08f, z0 - 0.45f);
            var roofN = new Vector3(cx, top + ShelterBackHigh + 0.08f, z1 + 0.45f);
            m.Beam(roofS, roofN, w + 0.9f, 0.07f, HangarTin);
            void Along(float rx, float rise, float wide, float high, Color col) =>
                m.Beam(new Vector3(rx, roofS.Y + rise, roofS.Z), new Vector3(rx, roofN.Y + rise, roofN.Z), wide, high, col);
            for (float rx = x0 - 0.35f; rx <= x1 + 0.35f; rx += 0.42f)
            {
                Along(rx, 0.05f, 0.12f, 0.04f, HangarTin * 1.12f);
                Along(rx + 0.21f, -0.048f, 0.12f, 0.03f, HangarTinUnder);
            }
            for (int k = 0; k <= DesertIslandYard.Bays; k += 2) Along(LineX(k), -0.12f, 0.1f, 0.12f, HangarRust * 0.8f);
            foreach (float pz in new[] { z0 + 0.12f, bz, z1 - 0.12f })
                m.Box(new Vector3(cx, ShelterUnderside(row, pz) - 0.085f, pz), new Vector3(w + 0.5f, 0.07f, 0.08f), HangarRust * 0.7f);

            // a strip of translucent corrugated sheet in every span between two rafters: pale from above, and from below
            // the day coming through it
            m.Surf = IslandMesh.Smooth;
            float za = z0 + 0.35f, zb = z1 - 0.45f;
            float RoofAt(float z) => Mathf.Lerp(roofS.Y, roofN.Y, Mathf.Clamp(Mathf.InverseLerp(roofS.Z, roofN.Z, z), 0f, 1f));
            for (int k = 0; k + 2 <= DesertIslandYard.Bays; k += 2)
            {
                float sx = (LineX(k) + LineX(k + 2)) * 0.5f;
                m.Beam(new Vector3(sx, RoofAt(za) + 0.072f, za), new Vector3(sx, RoofAt(zb) + 0.072f, zb), 0.86f, 0.012f, SkylightTop);
                Skylight(hangar, new Vector3(sx, floor + RoofAt(za) - 0.074f, za), new Vector3(sx, floor + RoofAt(zb) - 0.074f, zb), 0.84f);
            }
            m.Box(new Vector3(cx, top + ShelterFrontHigh - 0.2f, z0 - 0.5f), new Vector3(w + 0.9f, 0.52f, 0.1f), HangarBoard);
            var shelter = AttachIslandMesh(hangar, m);
            shelter.Name = "Shelter";
            shelter.Position = new Vector3(0f, floor - IslandMesh.Lift, 0f);

            // the lamps under the sheet: lit at night (three over the first row, two over the others)
            int lamps = row == 0 ? 3 : 2;
            for (int i = 0; i < lamps; i++)
            {
                float lx = Mathf.Lerp(x0 + 3f, x1 - 3f, i / (float)(lamps - 1));
                float lz = bz + 0.5f;
                float ly = floor + ShelterUnderside(row, lz) - 0.6f;
                Part(hangar, new BoxMesh { Size = new Vector3(0.025f, 0.55f, 0.025f) }, steel, new Vector3(lx, ly + 0.34f, lz));
                Part(hangar, new SphereMesh { Radius = 0.07f, Height = 0.14f }, _bulbMat, new Vector3(lx, ly - 0.04f, lz))
                    .CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                var light = new OmniLight3D
                {
                    LightColor = new Color(1f, 0.82f, 0.55f),
                    LightEnergy = 2.6f,
                    OmniRange = 11f,
                    OmniAttenuation = 2f,
                    Position = new Vector3(lx, ly - 0.25f, lz),
                    Visible = false
                };
                AddChild(light);
                _hangarLamps.Add(light);
            }
        }

        private static MeshInstance3D Part(Node3D parent, Mesh mesh, Material material, Vector3 at)
        {
            var part = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = at };
            parent.AddChild(part);
            return part;
        }

        /// <summary>One strip of translucent sheet seen from below, from 'a' to 'b' along the slope of the roof, and the light
        /// that comes down from it by day.</summary>
        private void Skylight(Node3D hangar, Vector3 a, Vector3 b, float wide)
        {
            var half = new Vector3(wide * 0.5f, 0f, 0f);
            float laps = (b - a).Length() / 1.15f;
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            Vector3 down = (b - a).Cross(half).Normalized();
            if (down.Y > 0f) down = -down;
            void Corner(Vector3 p, float u, float v) { st.SetNormal(down); st.SetUV(new Vector2(u, v)); st.AddVertex(p); }
            Corner(a - half, 0f, 0f); Corner(a + half, 1f, 0f); Corner(b + half, 1f, laps);
            Corner(a - half, 0f, 0f); Corner(b + half, 1f, laps); Corner(b - half, 0f, laps);
            var sheet = Part(hangar, st.Commit(), _skylightMat, Vector3.Zero);
            sheet.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            var light = new SpotLight3D
            {
                LightColor = new Color(1f, 0.94f, 0.83f),
                SpotAngle = 76f,
                SpotRange = 8f,
                SpotAttenuation = 2f,
                Position = (a + b) * 0.5f + new Vector3(0f, -0.16f, 0f),
                Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f),
                Visible = false
            };
            hangar.AddChild(light);
            _hangarSkylights.Add(light);
        }

        /// <summary>The translucent sheet: eight corrugations across, yellowed unevenly, with the grime of years in the
        /// troughs and the dark lap where one length lies over the next.</summary>
        private static ImageTexture SkylightSheet()
        {
            const int W = 128, H = 128;
            var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin, Frequency = 1f, Seed = 11, FractalType = FastNoiseLite.FractalTypeEnum.None };
            var image = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float wave = 0.5f + 0.5f * Mathf.Cos(x / (float)W * 16f * Mathf.Pi);
                    float stain = (noise.GetNoise2D(x * 0.045f + 3.1f, y * 0.032f + 7.7f) * 0.5f + 0.5f) * 0.65f
                        + (noise.GetNoise2D(x * 0.23f, y * 0.17f) * 0.5f + 0.5f) * 0.35f;
                    float k = Mathf.Lerp(0.66f, 1f, wave) * Mathf.Lerp(0.62f, 1.08f, stain);
                    if (y < 4) k *= 0.45f;
                    k = Mathf.Clamp(k, 0f, 1f);
                    image.SetPixel(x, y, new Color(k, k * Mathf.Lerp(0.88f, 0.98f, stain), k * Mathf.Lerp(0.66f, 0.90f, stain)));
                }
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }

        /// <summary>The strips glow, and light what is under them, as much as the day outside.</summary>
        private void LightSkylights(float night01)
        {
            float day = Mathf.Clamp(1f - night01, 0f, 1f);
            if (Mathf.Abs(day - _skylightDay) < 0.01f) return;
            _skylightDay = day;
            foreach (SpotLight3D light in _hangarSkylights)
            {
                light.LightEnergy = SkylightFill * day;
                light.Visible = day > 0.02f;
            }
            if (_skylightMat != null) _skylightMat.EmissionEnergyMultiplier = 0.02f + 1.05f * day;
        }

        /// <summary>The strip of hard earth along the east edge, from which the planes take off (its ruts are drawn by the
        /// ground): whitewashed stones mark its sides and its north end, and a windsock stands there.</summary>
        private void BuildRunway()
        {
            float top = DesertIsland.FloorY + DesertIsland.DeckY, rx = DesertIslandYard.RunwayX, hw = DesertIslandYard.RunwayHalfWidth;
            float zN = DesertIslandYard.RunwayNorthZ, zS = DesertIslandYard.PlateauEdgeSouth(rx) + DesertIslandYard.RunwayPaintStop;
            var marks = new List<Vector3>();
            for (float z = zN; z > zS; z -= 3.3f) { marks.Add(new Vector3(rx - hw - 0.15f, top, z)); marks.Add(new Vector3(rx + hw + 0.15f, top, z)); }
            for (float x = rx - hw + 0.7f; x < rx + hw - 0.4f; x += 0.95f) marks.Add(new Vector3(x, top, zN + 0.25f));
            ShaderMaterial white = ProceduralMaterials.CreateProp(fixedBrightness: true, fogMul: IslandFogMul, windSway: false);
            ArrayMesh stone = BiomePropMeshes.Get(BiomePropKind.RockWhite);
            var rng = new System.Random(601);
            float R() => (float)rng.NextDouble();
            foreach (Vector3 at in marks)
            {
                float scale = 0.24f + 0.13f * R();
                var place = at + new Vector3((R() - 0.5f) * 0.16f, -0.05f, (R() - 0.5f) * 0.45f);
                AddChild(new MeshInstance3D
                {
                    Mesh = stone,
                    MaterialOverride = white,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Transform = new Transform3D(new Basis(Vector3.Up, R() * Mathf.Tau) * Basis.FromScale(new Vector3(scale, scale * 0.85f, scale)), place)
                });
            }

            // the windsock: a pole and a cone of red and white
            var m = new IslandMesh { Surf = IslandMesh.Smooth };
            float sx = rx + hw + 1.6f, sz = zN - 6f, deck = DesertIsland.DeckY;
            m.Frustum(new Vector3(sx, deck, sz), new Vector3(sx, deck + 5.4f, sz), 0.07f, 0.045f, 8, HangarSteel);
            m.Frustum(new Vector3(sx, deck + 5.3f, sz), new Vector3(sx, deck + 5.3f, sz - 2.1f), 0.42f, 0.2f, 10, new Color(0.62f, 0.12f, 0.08f), true, false);
            m.Frustum(new Vector3(sx, deck + 5.3f, sz - 0.7f), new Vector3(sx, deck + 5.3f, sz - 1.4f), 0.34f, 0.27f, 10, new Color(0.85f, 0.83f, 0.78f), false, false);
            var sock = AttachIslandMesh(this, m);
            sock.Name = "Windsock";
            sock.Position = new Vector3(0f, DesertIsland.FloorY - IslandMesh.Lift, 0f);
        }

        // ------------------------------------------------------------------ the bell that calls the vehicles home
        /// <summary>A stone post with a big brass counter bell and a lantern on a rod behind it: it brings home every vehicle
        /// of the player that was left away from its place.</summary>
        private void BuildRecallBell()
        {
            var post = new StaticBody3D
            {
                Name = "RecallBellPost",
                Position = new Vector3(RecallPosition.X, DesertIsland.FloorY + DesertIsland.DeckY, RecallPosition.Z)
            };
            AddChild(post);
            var m = new IslandMesh { Surf = IslandMesh.Stone };
            m.Box(new Vector3(0f, 0.45f, 0f), new Vector3(0.56f, 0.9f, 0.56f), PierStone);
            m.Box(new Vector3(0f, 0.94f, 0f), new Vector3(0.7f, 0.08f, 0.7f), PierDark);
            m.Surf = IslandMesh.Smooth;
            m.Frustum(new Vector3(0f, 0.98f, 0f), new Vector3(0f, 1.02f, 0f), 0.24f, 0.24f, 20, PierIron);          // the plate
            m.Frustum(new Vector3(0f, 1.02f, 0f), new Vector3(0f, 1.09f, 0f), 0.21f, 0.195f, 20, BellBronze, false, false);          // the dome, in rings
            m.Frustum(new Vector3(0f, 1.09f, 0f), new Vector3(0f, 1.15f, 0f), 0.195f, 0.145f, 20, BellBronze, false, false);
            m.Frustum(new Vector3(0f, 1.15f, 0f), new Vector3(0f, 1.185f, 0f), 0.145f, 0.05f, 20, BellBronze, false, true);
            m.Frustum(new Vector3(0f, 1.185f, 0f), new Vector3(0f, 1.23f, 0f), 0.016f, 0.016f, 8, PierIron);          // the button
            m.Frustum(new Vector3(0f, 1.23f, 0f), new Vector3(0f, 1.255f, 0f), 0.042f, 0.03f, 10, BellBronze);
            m.Beam(new Vector3(0.24f, 0.98f, 0.24f), new Vector3(0.24f, 1.72f, 0.24f), 0.04f, 0.04f, PierIron);          // the rod of the lantern, behind
            m.Lantern(new Vector3(0.24f, 1.72f, 0.24f), 0.18f, 0.22f, PierIron, PierLamp);
            AttachIslandMesh(post, m);
            Solid(post, new Vector3(0f, 0.5f, 0f), new Vector3(0.56f, 1.0f, 0.56f));

            // what it is for, on the two faces one comes upon: the west one (from the cathedral) and the south one
            foreach (var (at, yaw) in new[] { (new Vector3(-0.285f, 0.52f, 0f), -Mathf.Pi * 0.5f), (new Vector3(0f, 0.52f, -0.285f), Mathf.Pi) })
                post.AddChild(new Label3D
                {
                    Text = "RICHIAMA\nI MEZZI",
                    Modulate = SignGold,
                    FontSize = 48,
                    OutlineSize = 0,
                    PixelSize = 0.002f,
                    Position = at,
                    Rotation = new Vector3(0f, yaw, 0f),
                    Scale = Handedness.Mirror
                });

            var lantern = new OmniLight3D
            {
                LightColor = new Color(1f, 0.82f, 0.55f),
                LightEnergy = 3f,
                OmniRange = 8f,
                OmniAttenuation = 2f,
                Position = new Vector3(0.24f, 1.84f, 0.07f),
                Visible = false
            };
            post.AddChild(lantern);
            _nightLanterns.Add(lantern);
        }
    }
}
