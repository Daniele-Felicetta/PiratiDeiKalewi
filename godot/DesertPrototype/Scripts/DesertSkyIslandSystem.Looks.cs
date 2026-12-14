using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using Isle = PryingEyes.Deserto.DesertSkyIslands.Isle;
using Kind = PryingEyes.Deserto.DesertSkyIslands.Kind;
using Mesh3 = DesertPrototype.Facades.Vector3;

namespace DesertPrototype
{
    // What the sky islands look like: their rock (the player's island's, shrunk), the davit with its rope and the anchor
    // on the sand, the camp, the thing each one is known by, what grows on it, and where the crew can walk.
    public partial class DesertSkyIslandSystem
    {
        private static readonly Color Timber = new(0.44f, 0.30f, 0.18f), Plank = new(0.58f, 0.43f, 0.27f), Rot = new(0.34f, 0.25f, 0.17f),
            Iron = new(0.16f, 0.16f, 0.17f), Stone = new(0.44f, 0.39f, 0.32f), Soot = new(0.035f, 0.03f, 0.028f),
            Bone = new(0.76f, 0.70f, 0.57f), BoneShade = new(0.55f, 0.50f, 0.40f), White = new(0.78f, 0.75f, 0.68f),
            Red = new(0.48f, 0.10f, 0.07f), Glass = new(1f, 0.78f, 0.38f), Canvas = new(0.62f, 0.55f, 0.42f), Pennant = new(0.05f, 0.045f, 0.05f);

        private sealed class Build3D
        {
            public readonly IslandMesh Mesh = new();
            public readonly List<(Shape3D shape, Transform3D at)> Solid = new();

            public void Block(Vector3 centre, Vector3 size, float yaw = 0f) =>
                Solid.Add((new BoxShape3D { Size = size }, new Transform3D(new Basis(Vector3.Up, yaw), centre)));

            public void Post(Vector3 foot, float radius, float high) =>
                Solid.Add((new CylinderShape3D { Radius = radius, Height = high }, new Transform3D(Basis.Identity, foot + Vector3.Up * (high * 0.5f))));

            /// <summary>A round spar from one point to another, at any slant.</summary>
            public void Spar(Vector3 a, Vector3 b, float radius)
            {
                Vector3 d = b - a;
                float length = d.Length();
                if (length < 0.01f) return;
                Vector3 y = d / length;
                Vector3 x = (Mathf.Abs(y.Y) < 0.95f ? y.Cross(Vector3.Up) : y.Cross(Vector3.Right)).Normalized();
                Solid.Add((new CylinderShape3D { Radius = radius, Height = length }, new Transform3D(new Basis(x, y, x.Cross(y)), (a + b) * 0.5f)));
            }

            /// <summary>A stem that leans as the square of its height (a palm's, a mushroom's), turned and scaled as its mesh
            /// is, in three spars.</summary>
            public void Stem(Vector3 foot, Basis turn, float lean, float tall, float bottom, float top)
            {
                Vector3 At(float t) => foot + turn * new Vector3(lean * t * t, tall * t, 0f);
                float scale = turn.Scale.Y;
                for (int i = 0; i < 3; i++)
                    Spar(At(i / 3f), At((i + 1) / 3f), Mathf.Lerp(bottom, top, (i + 0.5f) / 3f) * scale);
            }
        }

        private void Raise(SkyIsle isle, Material rock)
        {
            Rock(isle, rock);
            Hanging(isle);
            var made = new Build3D();
            Davit(isle, made);
            Anchors(isle, made);
            Guns(isle, made);
            Camp(isle, made);
            Landmark(isle, made);
            Growth(isle, made);
            Foot(isle);

            ShaderMaterial prop = ProceduralMaterials.CreateProp(smooth: 0.12f, fixedBrightness: true, paving: 0f, fogMul: 0.4f, bounce: 0.4f, windSway: false);
            isle.AddChild(new MeshInstance3D { Name = "Works", Mesh = made.Mesh.ToMesh(prop), Position = new Vector3(0f, -IslandMesh.Lift, 0f) });
            var solid = new StaticBody3D { Name = "Solid" };
            foreach (var (shape, at) in made.Solid) solid.AddChild(new CollisionShape3D { Shape = shape, Transform = at });
            isle.AddChild(solid);

            Walkable(isle, made);
            Hoard(isle);
        }

        // ------------------------------------------------------------------ the rock

        private void Rock(SkyIsle isle, Material rock)
        {
            Isle p = isle.Plan;
            if (rock is ShaderMaterial shaded) DesertIslandSystem.LayRockPhoto(shaded, 0.7f, 6.5f);
            Material ground = DesertIslandSystem.DeckMaterial(DesertSkyIslands.Zone(p), DesertSkyIslands.ZoneWidth(p), DesertSkyIslands.ZoneHeight(p),
                new Vector4(-p.ReachX, -p.ReachZ, DesertSkyIslands.TexelsPerMetre / DesertSkyIslands.ZoneWidth(p),
                    DesertSkyIslands.TexelsPerMetre / DesertSkyIslands.ZoneHeight(p)),
                new Vector4(0f, -10f, -1e6f, 0f)) ?? rock;

            void Piece(string name, DesertIslandGen.Body body, Material deck, bool solid)
            {
                ArrayMesh mesh = DesertIslandSystem.RockMesh(Shrunk(body, p), rock, deck);
                Node3D node = solid ? new StaticBody3D() : new Node3D();
                node.Name = name;
                node.Position = new Vector3(0f, -IslandMesh.Lift, 0f);
                node.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh });
                if (solid) node.AddChild(new CollisionShape3D { Name = "Collider", Shape = mesh.CreateTrimeshShape() });
                isle.AddChild(node);
            }

            Piece("Rock", DesertIslandGen.Build(p.seed), ground, true);
            DesertIslandGen.Rimwork rim = DesertIslandGen.Rim(p.seed);
            Piece("Chips", rim.chips, ground, false);
            Piece("Slabs", rim.slabs, ground, true);
            Piece("Ledges", rim.ledges, null, true);
            Piece("Bulges", rim.bulges, null, false);
        }

        /// <summary>The player's island's rock at this island's size: in plan about its own middle, with this island's own
        /// coast, in depth a little more, and with no paving anywhere.</summary>
        private static DesertIslandGen.Body Shrunk(DesertIslandGen.Body b, Isle p)
        {
            float scale = p.scale, deep = scale * DesertSkyIslands.Deeper;
            (float[] x, float[] z) Across(float[] vx, float[] vz)
            {
                var ox = new float[vx.Length];
                var oz = new float[vz.Length];
                for (int i = 0; i < vx.Length; i++)
                {
                    float x = (vx[i] - DesertIsland.PlateauCentreX) * scale, z = (vz[i] - DesertIsland.PlateauCentreZ) * scale;
                    float coast = DesertSkyIslands.Coast(p, x, z);
                    (ox[i], oz[i]) = (x * coast, z * coast);
                }
                return (ox, oz);
            }
            float[] Down(float[] v)
            {
                var o = new float[v.Length];
                for (int i = 0; i < v.Length; i++) o[i] = DesertIsland.DeckY + (v[i] - DesertIsland.DeckY) * deep;
                return o;
            }
            var (px, pz) = Across(b.x, b.z);
            var (tx, tz) = Across(b.tipX, b.tipZ);
            return new DesertIslandGen.Body
            {
                x = px, y = Down(b.y), z = pz,
                r = b.r, g = b.g, b = b.b, a = new float[b.x.Length], tris = b.tris,
                lipFirst = b.lipFirst, underFirst = b.underFirst, cragFirst = b.cragFirst,
                tipX = tx, tipY = Down(b.tipY), tipZ = tz
            };
        }

        /// <summary>What hangs under the rock, as under the player's island: roots torn out of the edge and lanterns on
        /// chains that come on at night, so that from the sand an island is a place and not a lump.</summary>
        private void Hanging(SkyIsle isle)
        {
            Isle p = isle.Plan;
            float deep = p.scale * DesertSkyIslands.Deeper;
            (float x, float z) Across(float x, float z)
            {
                x = (x - DesertIsland.PlateauCentreX) * p.scale;
                z = (z - DesertIsland.PlateauCentreZ) * p.scale;
                float coast = DesertSkyIslands.Coast(p, x, z);
                return (x * coast, z * coast);
            }
            float Down(float y) => DesertIsland.DeckY + (y - DesertIsland.DeckY) * deep;
            void Hung(string name, IslandMesh made, Material material) => isle.AddChild(new MeshInstance3D
            {
                Name = name, Mesh = made.ToMesh(material), Position = new Vector3(0f, -IslandMesh.Lift, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });

            var roots = new IslandMesh { Surf = IslandMesh.Organic };
            List<DesertIslandGen.Root> all = DesertIslandGen.Roots(p.seed);
            for (int i = 0; i < all.Count; i += 2)
            {
                DesertIslandGen.Root r = all[i];
                var small = new DesertIslandGen.Root { x = new float[r.x.Length], y = new float[r.x.Length], z = new float[r.x.Length], thick = r.thick * 0.7f, thin = r.thin * 0.7f };
                for (int k = 0; k < r.x.Length; k++)
                {
                    (small.x[k], small.z[k]) = Across(r.x[k], r.z[k]);
                    small.y[k] = Down(r.y[k]);
                }
                DesertIslandSystem.HangRoot(roots, small, i, p.seed + 73);
            }
            Hung("Roots", roots, ProceduralMaterials.CreateProp(smooth: 0.12f, fixedBrightness: true, fogMul: 0.4f, bounce: 0.45f));

            var iron = new IslandMesh { Surf = IslandMesh.Smooth };
            var glass = new IslandMesh { Surf = IslandMesh.Smooth, Emit = 0.46f };
            List<DesertIslandGen.Lantern> lanterns = DesertIslandGen.Lanterns(p.seed);
            for (int i = 0; i < lanterns.Count; i += 2)
            {
                DesertIslandGen.Lantern l = lanterns[i];
                var (x, z) = Across(l.x, l.z);
                Vector3 under = DesertIslandSystem.LanternOnChain(iron, glass, new DesertIslandGen.Lantern { x = x, y = Down(l.y), z = z, chain = l.chain * 0.5f });
                isle.Lamp(under, new Color(1f, 0.64f, 0.30f), 22f, 0f, 5f);
            }
            Hung("Chains", iron, ProceduralMaterials.CreateProp(smooth: 0.4f, fixedBrightness: true, fogMul: 0.4f, windSway: false));
            Hung("LanternGlass", glass, ProceduralMaterials.CreateProp(smooth: 0.55f, fixedBrightness: true, fogMul: 0.4f, nightGlow: 6f, windSway: false));
        }

        // ------------------------------------------------------------------ the rope, from the davit to the anchor

        private void Davit(SkyIsle isle, Build3D made)
        {
            Isle p = isle.Plan;
            IslandMesh m = made.Mesh;
            var outwards = new Vector3(p.outX, 0f, p.outZ);
            var side = new Vector3(-p.outZ, 0f, p.outX);
            Vector3 foot = outwards * (p.edge - 0.7f), end = outwards * (p.edge + DesertSkyIslands.RopeOut);
            float top = DesertSkyIslands.RopeTopHeight + 0.5f, yaw = Mathf.Atan2(p.outX, p.outZ);

            m.Surf = IslandMesh.Organic;
            foreach (float s in new[] { -1.15f, 1.15f })
            {
                m.Beam(foot + side * s, foot + side * s + Vector3.Up * top, 0.26f, 0.26f, Timber);
                made.Block(foot + side * s + Vector3.Up * (top * 0.5f), new Vector3(0.3f, top, 0.3f), yaw);
            }
            m.Beam(foot - side * 1.4f + Vector3.Up * top, foot + side * 1.4f + Vector3.Up * top, 0.28f, 0.3f, Timber);
            m.Beam(foot + Vector3.Up * top, end + outwards * 0.3f + Vector3.Up * top, 0.22f, 0.26f, Timber);
            m.Beam(foot + Vector3.Up * (top - 1.7f), end - outwards * 0.5f + Vector3.Up * (top - 0.1f), 0.14f, 0.14f, Timber);
            m.Surf = IslandMesh.Smooth;
            m.Frustum(end - side * 0.1f + Vector3.Up * (DesertSkyIslands.RopeTopHeight + 0.22f), end + side * 0.1f + Vector3.Up * (DesertSkyIslands.RopeTopHeight + 0.22f), 0.24f, 0.24f, 14, Iron);
            foreach (float s in new[] { -1.15f, 1.15f }) m.Lantern(foot + side * s + Vector3.Up * (top + 0.16f), 0.3f, 0.38f, Iron, Glass);
            isle.Lamp(foot + Vector3.Up * (top - 0.4f), new Color(1f, 0.7f, 0.35f), 16f, 0f, 1.6f);

            // a mast with a black pennant, the landing's mark from far away
            Vector3 mast = foot + side * 2.6f - outwards * 0.6f;
            m.Surf = IslandMesh.Organic;
            m.Frustum(mast, mast + Vector3.Up * 11f, 0.17f, 0.09f, 10, Timber);
            made.Post(mast, 0.17f, 11f);
            m.Quad(mast + Vector3.Up * 10.9f, mast + side * 3.4f + Vector3.Up * 10.2f, mast + side * 3.4f + Vector3.Up * 10.2f, mast + Vector3.Up * 9.2f, outwards, Pennant);
            m.Quad(mast + Vector3.Up * 10.9f, mast + side * 3.4f + Vector3.Up * 10.2f, mast + side * 3.4f + Vector3.Up * 10.2f, mast + Vector3.Up * 9.2f, -outwards, Pennant);

            isle.Rope(LineLook());
        }

        /// <summary>The anchor that holds the island, bitten into the sand at the foot of the rope, with a lamp.</summary>
        private void Foot(SkyIsle isle)
        {
            Isle p = isle.Plan;
            float sand = p.ground - p.floor;
            var rope = new Vector3(p.outX * (p.edge + DesertSkyIslands.RopeOut), sand, p.outZ * (p.edge + DesertSkyIslands.RopeOut));
            var side = new Vector3(-p.outZ, 0f, p.outX);
            Node3D anchor = DesertPirateProps.SpareAnchor();
            anchor.Position = rope + side * 1.9f + Vector3.Down * 0.25f;
            anchor.Scale = Vector3.One * 2.3f;
            anchor.Rotation = new Vector3(0f, Mathf.Atan2(p.outX, p.outZ), Mathf.DegToRad(16f));
            isle.AddChild(anchor);
            Node3D lamp = DesertPirateProps.LanternBarrel();
            lamp.Position = rope - side * 1.7f;
            isle.AddChild(lamp);
            isle.Lamp(rope - side * 1.7f + Vector3.Up * 1.4f, new Color(1f, 0.66f, 0.3f), 12f, 0.2f, 1.5f);
        }

        // ------------------------------------------------------------------ the camp

        private void Camp(SkyIsle isle, Build3D made)
        {
            Isle p = isle.Plan;
            IslandMesh m = made.Mesh;
            DesertSkyIslands.Camp(p, out float cx, out float cz);
            var camp = new Vector3(cx, DesertIsland.DeckY, cz);
            var outwards = new Vector3(p.outX, 0f, p.outZ);
            var side = new Vector3(-p.outZ, 0f, p.outX);

            // the fire: stones in a ring, three logs and the flame
            m.Surf = IslandMesh.Stone;
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.Tau / 9f;
                Vector3 at = camp + new Vector3(MathF.Cos(a) * 0.62f, 0f, MathF.Sin(a) * 0.62f);
                m.Frustum(at, at + Vector3.Up * 0.2f, 0.17f, 0.11f, 7, Stone);
            }
            m.Surf = IslandMesh.Organic;
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.Tau / 3f + 0.4f;
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                m.Beam(camp + dir * 0.5f + Vector3.Up * 0.06f, camp - dir * 0.12f + Vector3.Up * 0.34f, 0.11f, 0.11f, Rot);
            }
            m.Emit = 0.6f;
            m.Surf = IslandMesh.Smooth;
            m.Frustum(camp + Vector3.Up * 0.1f, camp + Vector3.Up * 0.72f, 0.24f, 0.01f, 8, new Color(1f, 0.52f, 0.12f), false, false);
            m.Emit = 0f;
            isle.Lamp(camp + Vector3.Up * 0.9f, new Color(1f, 0.55f, 0.2f), 11f, 0.45f, 2.2f, flicker: 0.3f);
            made.Post(camp, 0.7f, 0.4f);

            // the stores about it
            void Prop(Node3D prop, float along, float across, float turn, Vector3 box)
            {
                DesertSkyIslands.At(p, along, across, out float x, out float z);
                prop.Position = new Vector3(x, DesertIsland.DeckY, z);
                prop.Rotation = new Vector3(0f, turn, 0f);
                isle.AddChild(prop);
                made.Block(prop.Position + Vector3.Up * (box.Y * 0.5f), box, turn);
            }
            float yaw = Mathf.Atan2(p.outX, p.outZ);
            Prop(DesertPirateProps.Cargo(), 0.10f, -p.HalfX * 0.46f, yaw + 0.5f, new Vector3(2.5f, 1f, 0.8f));
            Prop(DesertPirateProps.LanternBarrel(), 0.02f, p.HalfX * 0.30f, 0f, new Vector3(0.55f, 0.9f, 0.55f));
            Prop(DesertPirateProps.SeaChest(), -0.30f, -p.HalfX * 0.28f, yaw - 0.4f, new Vector3(0.9f, 0.55f, 0.5f));
            if (p.kind is Kind.Wreck or Kind.Lighthouse or Kind.Skull)
            {
                // guns that look out over the rim, towards whoever comes up
                float outYaw = Mathf.Atan2(-p.outX, -p.outZ);
                foreach (float s in new[] { -1f, 1f })
                    Prop(DesertPirateProps.Cannon(), 0.50f, s * p.HalfX * 0.48f, outYaw - s * 0.35f, new Vector3(0.7f, 0.7f, 1.5f));
            }
            else
            {
                // a shelter of sailcloth where the growth is
                Vector3 tent = camp - outwards * 3.6f - side * 3.2f;
                m.Surf = IslandMesh.Organic;
                Vector3 A(float s, float f, float h) => tent + side * s + outwards * f + Vector3.Up * h;
                foreach (float f in new[] { -1.2f, 1.2f }) m.Beam(A(0f, f, 0f), A(0f, f, 1.9f), 0.09f, 0.09f, Timber);
                m.Beam(A(0f, -1.45f, 1.9f), A(0f, 1.45f, 1.9f), 0.08f, 0.08f, Timber);
                foreach (float s in new[] { -1f, 1f })
                {
                    m.Quad(A(0f, -1.3f, 1.94f), A(0f, 1.3f, 1.94f), A(s * 1.5f, 1.3f, 0.05f), A(s * 1.5f, -1.3f, 0.05f), side * s + Vector3.Up, Canvas);
                    m.Quad(A(0f, -1.3f, 1.9f), A(0f, 1.3f, 1.9f), A(s * 1.46f, 1.3f, 0.05f), A(s * 1.46f, -1.3f, 0.05f), -side * s - Vector3.Up, Canvas);
                }
                made.Block(A(0f, 0f, 0.8f), new Vector3(2.4f, 1.6f, 2.4f), yaw);
            }
        }

        // ------------------------------------------------------------------ what each one is known by

        private void Landmark(SkyIsle isle, Build3D made)
        {
            Isle p = isle.Plan;
            DesertSkyIslands.Landmark(p, out float lx, out float lz);
            var at = new Vector3(lx, DesertIsland.DeckY, lz);
            switch (p.kind)
            {
                case Kind.Wreck: Wreck(isle, made, at); break;
                case Kind.Lighthouse: Lighthouse(isle, made, at); break;
                case Kind.Skull: Skull(isle, made, at); break;
                default: Giant(isle, made, at); break;
            }
        }

        /// <summary>A hull broken on the rock: keel, ribs, what is left of the planking, a leaning mast with a rag of sail.</summary>
        private void Wreck(SkyIsle isle, Build3D made, Vector3 at)
        {
            Isle p = isle.Plan;
            IslandMesh m = made.Mesh;
            var back = new Vector3(-p.outX, 0f, -p.outZ);
            var along = new Vector3(-p.outZ, 0f, p.outX);
            float yaw = Mathf.Atan2(along.X, along.Z), length = Mathf.Min(13f, p.HalfX * 1.15f);
            // a rib's curve: from the keel out and up, 't' from 0 to 1; the far side stands, the near one is broken off
            Vector3 Rib(float u, float t, float side)
            {
                float belly = 1f - 0.45f * u * u, a = t * Mathf.Pi * 0.5f;
                return at + along * (u * length * 0.5f) + back * (side * Mathf.Sin(a) * 2.5f * belly) + Vector3.Up * (0.25f + (1f - Mathf.Cos(a)) * 3.2f * belly + u * u * 0.9f);
            }
            m.Surf = IslandMesh.Organic;
            m.Beam(at + along * (-length * 0.55f) + Vector3.Up * 0.9f, at + along * (-length * 0.3f) + Vector3.Up * 0.22f, 0.3f, 0.36f, Rot);
            m.Beam(at + along * (-length * 0.3f) + Vector3.Up * 0.22f, at + along * (length * 0.34f) + Vector3.Up * 0.22f, 0.34f, 0.4f, Rot);
            m.Beam(at + along * (length * 0.34f) + Vector3.Up * 0.22f, at + along * (length * 0.56f) + Vector3.Up * 2.6f, 0.3f, 0.34f, Rot);
            for (int i = 0; i < 9; i++)
            {
                float u = -0.92f + i * 0.23f;
                for (int k = 0; k < 6; k++) m.Beam(Rib(u, k / 6f, 1f), Rib(u, (k + 1) / 6f, 1f), 0.17f, 0.2f, Timber);
                int broken = 1 + (i * 5 + 2) % 3;
                for (int k = 0; k < broken; k++) m.Beam(Rib(u, k / 6f, -1f), Rib(u, (k + 1) / 6f, -1f), 0.16f, 0.18f, Timber);
            }
            // the planking, with its gaps
            for (int k = 0; k < 6; k++)
                for (int i = 0; i < 8; i++)
                {
                    if ((i * 7 + k * 3) % 11 == 0 || (k == 5 && i % 3 == 1)) continue;
                    float u0 = -0.92f + i * 0.23f, u1 = u0 + 0.23f, t0 = (k + 0.06f) / 6f, t1 = (k + 0.9f) / 6f;
                    var colour = (i + k) % 3 == 0 ? Rot : Plank;
                    m.Quad(Rib(u0, t0, 1f), Rib(u1, t0, 1f), Rib(u1, t1, 1f), Rib(u0, t1, 1f), back, colour);
                    m.Quad(Rib(u0, t0, 1f) - back * 0.08f, Rib(u1, t0, 1f) - back * 0.08f, Rib(u1, t1, 1f) - back * 0.08f, Rib(u0, t1, 1f) - back * 0.08f, -back, colour);
                }
            // the near side torn open: only its lowest strakes are left, and not all along
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < 8; i++)
                {
                    if (i is 3 or 4 || (k == 1 && i is 1 or 6)) continue;
                    float u0 = -0.92f + i * 0.23f, u1 = u0 + 0.23f, t0 = (k + 0.06f) / 6f, t1 = (k + 0.9f) / 6f;
                    m.Quad(Rib(u0, t0, -1f), Rib(u1, t0, -1f), Rib(u1, t1, -1f), Rib(u0, t1, -1f), -back, k == 0 ? Rot : Plank);
                    m.Quad(Rib(u0, t0, -1f) + back * 0.08f, Rib(u1, t0, -1f) + back * 0.08f, Rib(u1, t1, -1f) + back * 0.08f, Rib(u0, t1, -1f) + back * 0.08f, back, Rot);
                }
            // the stern still standing: its boards, two windows where a lamp burns, the rail and the great lantern
            const float stern = 0.92f;
            for (int k = 0; k < 6; k++)
                foreach (Vector3 face in new[] { along, -along })
                    m.Quad(Rib(stern, k / 6f, 1f), Rib(stern, k / 6f, -1f), Rib(stern, (k + 0.94f) / 6f, -1f), Rib(stern, (k + 0.94f) / 6f, 1f), face, k % 2 == 0 ? Plank : Rot);
            Vector3 aft = at + along * (stern * length * 0.5f), top = Rib(stern, 1f, 1f);
            float wide = (Rib(stern, 1f, 1f) - Rib(stern, 1f, -1f)).Length() * 0.5f;
            foreach (float s in new[] { -0.9f, 0.9f })
                foreach (float face in new[] { -0.05f, 0.05f })
                {
                    Vector3 window = aft + along * face + back * s + Vector3.Up * 2.25f;
                    m.Quad(window - back * 0.34f, window + back * 0.34f, window + back * 0.34f + Vector3.Up * 0.62f, window - back * 0.34f + Vector3.Up * 0.62f,
                        along * Mathf.Sign(face), Soot);
                    m.Emit = 0.4f;
                    Vector3 pane = window + along * (Mathf.Sign(face) * 0.012f) + Vector3.Up * 0.07f;
                    m.Quad(pane - back * 0.25f, pane + back * 0.25f, pane + back * 0.25f + Vector3.Up * 0.46f, pane - back * 0.25f + Vector3.Up * 0.46f,
                        along * Mathf.Sign(face), Glass);
                    m.Emit = 0f;
                }
            Vector3 railFrom = aft + back * wide + Vector3.Up * (top.Y - at.Y), railTo = aft - back * wide + Vector3.Up * (top.Y - at.Y);
            m.Beam(railFrom, railTo, 0.2f, 0.24f, Timber);
            for (int i = 0; i <= 6; i++)
            {
                Vector3 baluster = railFrom.Lerp(railTo, i / 6f);
                m.Beam(baluster, baluster + Vector3.Up * 0.55f, 0.1f, 0.1f, Timber);
            }
            m.Beam(railFrom + Vector3.Up * 0.55f, railTo + Vector3.Up * 0.55f, 0.14f, 0.12f, Timber);
            m.Surf = IslandMesh.Smooth;
            m.Lantern(aft + Vector3.Up * (top.Y - at.Y + 0.75f), 0.42f, 0.55f, Iron, Glass);
            isle.Lamp(aft - along * 0.6f + Vector3.Up * 2.6f, new Color(1f, 0.68f, 0.32f), 10f, 0.25f, 1.6f);
            made.Block(aft + Vector3.Up * 1.7f, new Vector3(wide * 2f, 3.4f, 0.3f), yaw);
            m.Surf = IslandMesh.Organic;
            // the bowsprit, still pointing at the sky
            m.Frustum(at + along * (-length * 0.52f) + Vector3.Up * 0.9f, at + along * (-length * 0.82f) + Vector3.Up * 2.9f, 0.14f, 0.07f, 8, Timber);
            // a broken deck beam or two, and the mast leaning out with a rag
            m.Beam(Rib(-0.46f, 0.62f, 1f), Rib(-0.46f, 0.62f, 1f) - back * 2.2f, 0.18f, 0.16f, Timber);
            m.Beam(Rib(0.46f, 0.62f, 1f), Rib(0.46f, 0.62f, 1f) - back * 1.4f, 0.18f, 0.16f, Timber);
            Vector3 heel = at + Vector3.Up * 0.3f, head = at + Vector3.Up * 9.6f + along * 3.4f - back * 0.8f;
            m.Frustum(heel, head, 0.24f, 0.12f, 10, Timber);
            Vector3 yard = heel.Lerp(head, 0.74f);
            m.Beam(yard - along * 0.5f + back * 2.4f, yard + along * 0.2f - back * 2.2f, 0.12f, 0.12f, Timber);
            foreach (Vector3 face in new[] { along, -along })
            {
                m.Quad(yard + back * 2.1f, yard - back * 0.2f, yard - back * 0.4f + Vector3.Down * 2.9f, yard + back * 1.5f + Vector3.Down * 1.5f, face, Canvas);
                m.Quad(yard - back * 0.4f, yard - back * 2f, yard - back * 1.6f + Vector3.Down * 1.1f, yard - back * 0.6f + Vector3.Down * 2f, face, Canvas);
            }
            // solid: what is left of the near side, the standing side in lengths, and the mast
            foreach (float u in new[] { -0.58f, 0.58f })
                made.Block(Rib(u, 0.18f, -1f) * new Vector3(1f, 0f, 1f) + Vector3.Up * 0.45f, new Vector3(0.35f, 0.7f, length * 0.3f), yaw);
            for (int i = 0; i < 4; i++)
            {
                float u = -0.69f + i * 0.46f;
                made.Block(Rib(u, 0.66f, 1f) * new Vector3(1f, 0f, 1f) + Vector3.Up * 1.1f, new Vector3(0.6f, 2.4f, length * 0.23f), yaw);
            }
            made.Spar(heel, head, 0.22f);
            Node3D stock = DesertPirateProps.SpareAnchor();
            stock.Position = at + along * (length * 0.5f) - back * 1.9f;
            stock.Rotation = new Vector3(0f, yaw + 0.7f, Mathf.DegToRad(-24f));
            stock.Scale = Vector3.One * 1.4f;
            isle.AddChild(stock);
        }

        /// <summary>A lighthouse of banded stone, its lantern and the two shafts of light that turn at night.</summary>
        private void Lighthouse(SkyIsle isle, Build3D made, Vector3 at)
        {
            Isle p = isle.Plan;
            IslandMesh m = made.Mesh;
            var outwards = new Vector3(p.outX, 0f, p.outZ);
            var side = new Vector3(-p.outZ, 0f, p.outX);
            const int bands = 5;
            const float high = 12.5f, low = 2.9f, narrow = 1.85f;
            m.Surf = IslandMesh.Stone;
            for (int i = 0; i < bands; i++)
            {
                float t0 = i / (float)bands, t1 = (i + 1f) / bands;
                m.Frustum(at + Vector3.Up * (high * t0), at + Vector3.Up * (high * t1), Mathf.Lerp(low, narrow, t0), Mathf.Lerp(low, narrow, t1), 24,
                    i % 2 == 0 ? White : Red, i == 0, false);
            }
            // the door and two slits of windows, towards the camp
            m.Quad(at + outwards * (low + 0.02f) - side * 0.55f, at + outwards * (low + 0.02f) + side * 0.55f,
                at + outwards * (low - 0.18f) + side * 0.55f + Vector3.Up * 2.1f, at + outwards * (low - 0.18f) - side * 0.55f + Vector3.Up * 2.1f, outwards, Soot);
            foreach (float y in new[] { 5.4f, 9.2f })
            {
                float r = Mathf.Lerp(low, narrow, y / high) + 0.03f;
                m.Quad(at + outwards * r - side * 0.2f + Vector3.Up * y, at + outwards * r + side * 0.2f + Vector3.Up * y,
                    at + outwards * (r - 0.06f) + side * 0.2f + Vector3.Up * (y + 0.8f), at + outwards * (r - 0.06f) - side * 0.2f + Vector3.Up * (y + 0.8f), outwards, Soot);
            }
            // the gallery, its rail, the lantern room and its roof
            m.Frustum(at + Vector3.Up * high, at + Vector3.Up * (high + 0.3f), narrow + 0.8f, narrow + 0.8f, 24, Stone);
            m.Surf = IslandMesh.Smooth;
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.Tau / 16f, b = (i + 1) * Mathf.Tau / 16f;
                Vector3 R(float angle) => at + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (narrow + 0.68f);
                m.Beam(R(a) + Vector3.Up * (high + 0.3f), R(a) + Vector3.Up * (high + 1.25f), 0.07f, 0.07f, Iron);
                m.Beam(R(a) + Vector3.Up * (high + 1.25f), R(b) + Vector3.Up * (high + 1.25f), 0.07f, 0.07f, Iron);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.Tau / 8f;
                Vector3 post = at + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * 1.3f;
                m.Beam(post + Vector3.Up * (high + 0.3f), post + Vector3.Up * (high + 2.5f), 0.1f, 0.1f, Iron);
            }
            m.Emit = 0.46f;
            m.Frustum(at + Vector3.Up * (high + 0.5f), at + Vector3.Up * (high + 2.3f), 0.62f, 0.62f, 16, Glass);
            m.Emit = 0f;
            m.Frustum(at + Vector3.Up * (high + 2.5f), at + Vector3.Up * (high + 4.1f), 1.7f, 0.12f, 16, Red);
            m.Frustum(at + Vector3.Up * (high + 4.1f), at + Vector3.Up * (high + 5.2f), 0.06f, 0.02f, 8, Iron);
            made.Post(at, low, 6f);
            made.Post(at + Vector3.Up * 6f, Mathf.Lerp(low, narrow, 6f / high), high - 6f);
            made.Post(at + Vector3.Up * high, narrow + 0.8f, 0.3f);
            made.Post(at + Vector3.Up * (high + 0.3f), 1.35f, 2.2f);
            made.Post(at + Vector3.Up * (high + 2.5f), 1.05f, 1.2f);
            isle.Lamp(at + Vector3.Up * (high + 1.4f), new Color(1f, 0.82f, 0.5f), 40f, 0.3f, 3.5f);

            var beam = new Node3D { Position = at + Vector3.Up * (high + 1.4f), Visible = false };
            Shader light = AssetLoader.LoadShaderOrNull("res://Shaders/light_shaft.gdshader");
            if (light != null)
            {
                var shaft = new ShaderMaterial { Shader = light };
                foreach (float s in new[] { -1f, 1f })
                    beam.AddChild(new MeshInstance3D { Mesh = Shaft(s * 70f, 0.4f, 5.5f), MaterialOverride = shaft, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
            isle.AddChild(beam);
            isle.Beam(beam);
        }

        /// <summary>A cone along x, open at both ends, for light_shaft.gdshader (UV.x: from the lamp to the far end).</summary>
        private static ArrayMesh Shaft(float reach, float narrow, float wide)
        {
            const int round = 24, rings = 8;
            var points = new Vector3[(rings + 1) * (round + 1)];
            var normals = new Vector3[points.Length];
            var uvs = new Vector2[points.Length];
            var tris = new List<int>(rings * round * 6);
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings, radius = Mathf.Lerp(narrow, wide, t);
                for (int i = 0; i <= round; i++)
                {
                    float a = i * Mathf.Tau / round;
                    int at = r * (round + 1) + i;
                    points[at] = new Vector3(reach * t, MathF.Cos(a) * radius, MathF.Sin(a) * radius);
                    normals[at] = new Vector3(0f, MathF.Cos(a), MathF.Sin(a));
                    uvs[at] = new Vector2(t, i / (float)round);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < round; i++)
                {
                    int a = r * (round + 1) + i, b = a + round + 1;
                    tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = points;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Index] = tris.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }

        /// <summary>A great skull of weathered stone looking at whoever climbs up, crossed bones behind it and the black
        /// colours beside.</summary>
        private void Skull(SkyIsle isle, Build3D made, Vector3 at)
        {
            Isle p = isle.Plan;
            IslandMesh m = made.Mesh;
            var face = new Vector3(p.outX, 0f, p.outZ);
            var side = new Vector3(-p.outZ, 0f, p.outX);
            float yaw = Mathf.Atan2(p.outX, p.outZ);
            Vector3 A(float s, float f, float h) => at + side * s + face * f + Vector3.Up * h;

            // the crossed bones, behind
            m.Surf = IslandMesh.Stone;
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 low = A(-s * 5.4f, -2.2f, 0.6f), high = A(s * 5.4f, -2.2f, 8.4f);
                m.Frustum(low, high, 0.42f, 0.42f, 12, BoneShade);
                Vector3 across = (high - low).Normalized().Cross(face).Normalized();
                foreach (Vector3 end in new[] { low, high })
                    foreach (float k in new[] { -0.45f, 0.45f })
                        m.Frustum(end + across * k - face * 0.45f, end + across * k + face * 0.45f, 0.52f, 0.52f, 12, BoneShade);
            }
            // the cranium: rings one on another
            (float y, float r)[] dome = { (2.0f, 2.5f), (2.7f, 3.1f), (3.9f, 3.45f), (5.0f, 3.35f), (6.0f, 2.75f), (6.8f, 1.8f), (7.2f, 0.5f) };
            for (int i = 0; i + 1 < dome.Length; i++)
                m.Frustum(A(0f, 0f, dome[i].y), A(0f, 0f, dome[i + 1].y), dome[i].r, dome[i + 1].r, 28, Bone, i == 0, i + 2 == dome.Length);
            // cheeks, upper jaw and the lower one, with their teeth
            m.Frustum(A(0f, 0.7f, 0.9f), A(0f, 0.35f, 2.2f), 2.0f, 2.35f, 24, Bone, true, false);
            m.Frustum(A(0f, 0.9f, 0f), A(0f, 0.9f, 0.45f), 1.75f, 1.65f, 24, BoneShade);
            for (int i = -3; i <= 3; i++)
            {
                float s = i * 0.46f, f = 0.7f + Mathf.Sqrt(Mathf.Max(0f, 4f - s * s));
                m.Box(A(s, f - 0.14f, 0.74f), new Vector3(0.3f, 0.34f, 0.3f), White);
                float g = 0.9f + Mathf.Sqrt(Mathf.Max(0f, 2.9f - s * s));
                m.Box(A(s, g - 0.14f, 0.56f), new Vector3(0.28f, 0.26f, 0.28f), White);
            }
            m.Quad(A(-1.5f, 2.2f, 0.42f), A(1.5f, 2.2f, 0.42f), A(1.5f, 2.2f, 0.92f), A(-1.5f, 2.2f, 0.92f), face, Soot);
            // the eyes, sunk and dark with a red point deep in them, and the nose
            m.Surf = IslandMesh.Smooth;
            foreach (float s in new[] { -1.3f, 1.3f })
            {
                m.Frustum(A(s, 2.9f, 3.9f), A(s, 3.38f, 3.9f), 0.92f, 1.0f, 20, BoneShade, false, false);
                m.Frustum(A(s, 3.0f, 3.9f), A(s, 3.3f, 3.9f), 0.8f, 0.82f, 20, Soot);
                m.Emit = 0.46f;
                m.Frustum(A(s * 0.9f, 3.3f, 3.8f), A(s * 0.9f, 3.36f, 3.8f), 0.16f, 0.16f, 12, new Color(0.9f, 0.12f, 0.06f));
                m.Emit = 0f;
            }
            m.Quad(A(0f, 3.42f, 3.1f), A(-0.5f, 3.36f, 2.15f), A(-0.12f, 3.4f, 2.3f), A(0f, 3.42f, 2.2f), face, Soot);
            m.Quad(A(0f, 3.42f, 3.1f), A(0.5f, 3.36f, 2.15f), A(0.12f, 3.4f, 2.3f), A(0f, 3.42f, 2.2f), face, Soot);
            made.Block(A(0f, 0.2f, 3f), new Vector3(6f, 6f, 5.4f), yaw);
            isle.Lamp(A(0f, 4.4f, 3.8f), new Color(1f, 0.2f, 0.1f), 9f, 0.1f, 1.4f);

            // the black colours on their own mast
            int sails = Facades.FacadeKit.SailKind;
            Facades.FacadeKit.SailKind = 2;
            var mb = new Facades.MeshBuilder();
            Vector3 mast = A(-p.HalfX * 0.46f, 1.6f, 0f);
            Facades.FloorBuilder.ShipMast(mb, Facades.FacadeKit.Cathedral(), new Mesh3(mast.X, mast.Y, mast.Z), 16f, 7.5f, new Mesh3(p.outX, 0f, p.outZ));
            mb.Flush(isle, "BlackColours");
            Facades.FacadeKit.SailKind = sails;
            made.Post(mast, 0.3f, 16f);
        }

        /// <summary>The growth of the island at its greatest: one that is seen from far away.</summary>
        private void Giant(SkyIsle isle, Build3D made, Vector3 at)
        {
            var (mesh, size, trunk) = isle.Plan.kind switch
            {
                Kind.Coral => (DesertPirateIsland.Coral(1), 2.3f, 0.7f),
                Kind.Mushrooms => (DesertPirateIsland.Mushroom(2), 2.4f, 0.9f),
                _ => (DesertPirateIsland.Palm(1.3f), 2.1f, 0.6f)
            };
            isle.AddChild(new MeshInstance3D { Name = "Giant", Mesh = mesh, Position = at, Scale = Vector3.One * size });
            if (isle.Plan.kind == Kind.Coral) made.Post(at, trunk, mesh.GetAabb().End.Y * size * 0.75f);
            else Solid(made, at, Basis.Identity.Scaled(Vector3.One * size), isle.Plan.kind == Kind.Mushrooms, isle.Plan.kind == Kind.Mushrooms ? 2 : 0, 1.3f);
            Color glow = isle.Plan.kind == Kind.Coral ? new Color(1f, 0.45f, 0.25f) : isle.Plan.kind == Kind.Mushrooms ? new Color(0.45f, 0.45f, 1f) : new Color(0.35f, 0.9f, 0.7f);
            isle.Lamp(at + Vector3.Up * 4.5f, glow, 16f, 0f, 1.6f);
        }

        // ------------------------------------------------------------------ what grows

        /// <summary>The solid of a palm or a mushroom as its mesh stands (DesertPirateIsland): the stem all the way up, and a
        /// mushroom's cap, wide enough to land on.</summary>
        private static void Solid(Build3D made, Vector3 foot, Basis turn, bool mushroom, int variant, float palmLean)
        {
            if (!mushroom)
            {
                made.Stem(foot, turn, palmLean, DesertPirateIsland.PalmTall, 0.27f, 0.14f);
                return;
            }
            var (tall, lean, k) = DesertPirateIsland.MushroomStem(variant);
            made.Stem(foot, turn, lean, tall, 0.36f * k, 0.2f * k);
            Vector3 cap = foot + turn * new Vector3(lean, tall, 0f);
            float s = k * turn.Scale.Y;
            made.Post(cap + Vector3.Down * (0.36f * s), 1.5f * s, 0.66f * s);
            made.Post(cap + Vector3.Up * (0.3f * s), 0.9f * s, 0.38f * s);
        }

        private void Growth(SkyIsle isle, Build3D made)
        {
            Isle p = isle.Plan;
            var rng = new Random(p.seed);
            int growth = p.kind == Kind.Coral ? 1 : p.kind == Kind.Mushrooms ? 2 : 0;

            List<(float x, float z)> trees = DesertSkyIslands.Trees(p, _linePlans);
            if (trees.Count > 0)
            {
                ArrayMesh[] kinds = growth == 1 ? new[] { DesertPirateIsland.Coral(0), DesertPirateIsland.Coral(2) }
                    : growth == 2 ? new[] { DesertPirateIsland.Mushroom(0), DesertPirateIsland.Mushroom(1) }
                    : new[] { DesertPirateIsland.Palm(0.7f), DesertPirateIsland.Palm(1.5f) };
                for (int i = 0; i < trees.Count; i++)
                {
                    var (x, z) = trees[i];
                    float size = 0.8f + (float)rng.NextDouble() * 0.4f;
                    Basis turn = new Basis(Vector3.Up, (float)rng.NextDouble() * Mathf.Tau).Scaled(Vector3.One * size);
                    var foot = new Vector3(x, DesertIsland.DeckY - 0.05f, z);
                    isle.AddChild(new MeshInstance3D { Name = "Tree", Mesh = kinds[i % kinds.Length], VisibilityRangeEnd = 700f, Transform = new Transform3D(turn, foot) });
                    if (growth == 1) made.Post(foot, 0.26f * size, kinds[i % kinds.Length].GetAabb().End.Y * size * 0.7f);
                    else Solid(made, foot, turn, growth == 2, i % kinds.Length, i % kinds.Length == 0 ? 0.7f : 1.5f);
                }
            }

            // grass where the ground's map says grass, and a few of the lights that open at night
            byte[] zone = DesertSkyIslands.Zone(p);
            int width = DesertSkyIslands.ZoneWidth(p), height = DesertSkyIslands.ZoneHeight(p);
            var tufts = new List<Transform3D>();
            var lights = new List<Transform3D>();
            int wanted = trees.Count > 0 ? 420 : 160;
            for (int tries = 0; tries < wanted * 6 && tufts.Count < wanted; tries++)
            {
                int col = rng.Next(width), row = rng.Next(height);
                if (zone[(row * width + col) * 4 + 3] < 128) continue;
                float x = -p.ReachX + (col + (float)rng.NextDouble()) / DesertSkyIslands.TexelsPerMetre;
                float z = -p.ReachZ + (row + (float)rng.NextDouble()) / DesertSkyIslands.TexelsPerMetre;
                if (DesertSkyIslands.Inside(p, x, z) < 1.2f) continue;
                var place = new Transform3D(new Basis(Vector3.Up, (float)rng.NextDouble() * Mathf.Tau).Scaled(Vector3.One * (0.7f + (float)rng.NextDouble() * 0.7f)),
                    new Vector3(x, DesertIsland.DeckY, z));
                if (trees.Count > 0 && rng.Next(9) == 0) lights.Add(place);
                else tufts.Add(place);
            }
            Scatter(isle, "Grass", DesertPirateIsland.Tuft(growth), tufts);
            Scatter(isle, "Glimmers", DesertPirateIsland.Flower(growth), lights);
        }

        private static void Scatter(Node3D isle, string name, Mesh mesh, List<Transform3D> places)
        {
            if (places.Count == 0) return;
            var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = places.Count };
            for (int i = 0; i < places.Count; i++) many.SetInstanceTransform(i, places[i]);
            isle.AddChild(new MultiMeshInstance3D { Name = name, Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 220f });
        }

        // ------------------------------------------------------------------ where the crew walks, and the chest

        /// <summary>The deck, with what stands on it, as a walkable mesh for the crew.</summary>
        private static void Walkable(SkyIsle isle, Build3D made)
        {
            Isle p = isle.Plan;
            const int round = 48;
            var rim = new Vector3[round];
            for (int i = 0; i < round; i++)
            {
                float a = i * Mathf.Tau / round, c = MathF.Cos(a), s = MathF.Sin(a);
                float lo = 0f, hi = p.HalfX + p.HalfZ;
                for (int k = 0; k < 24; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (DesertSkyIslands.Inside(p, c * mid, s * mid) >= 0.5f) lo = mid; else hi = mid;
                }
                rim[i] = new Vector3(c * lo, DesertIsland.DeckY, s * lo);
            }
            var faces = new Vector3[round * 3];
            for (int i = 0; i < round; i++)
            {
                faces[i * 3] = new Vector3(0f, DesertIsland.DeckY, 0f);
                faces[i * 3 + 1] = rim[i];
                faces[i * 3 + 2] = rim[(i + 1) % round];
            }
            var walk = new Node3D { Name = "Walk" };
            var floor = new StaticBody3D { Name = "Floor" };
            floor.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces } });
            foreach (var (shape, at) in made.Solid) floor.AddChild(new CollisionShape3D { Shape = shape, Transform = at });
            walk.AddChild(floor);
            isle.AddChild(walk);
            DesertSiteBuilder.BakeUnitNavigation(walk);
        }

        /// <summary>The weapon chest, if it has not been emptied yet.</summary>
        private static void Hoard(SkyIsle isle)
        {
            Isle p = isle.Plan;
            if (isle.Chest != null && IsInstanceValid(isle.Chest))
            {
                isle.RemoveChild(isle.Chest);
                isle.Chest.QueueFree();
                isle.Chest = null;
            }
            long memory = Memory(p, ChestSlot);
            if (DesertMode.Taken.Contains(memory)) return;
            DesertSkyIslands.Chest(p, out float x, out float z);
            ScrignoChestNode chest = ScrignoChestNode.Build(isle, new Vector3(x, DesertIsland.DeckY, z), Mathf.RadToDeg(Mathf.Atan2(p.outX, p.outZ)),
                0, DesertSkyIslands.ChestGrade(p.kind), true);
            chest.Depth = DesertSkyIslands.ChestGrade(p.kind);
            chest.OnSpent = () => DesertMode.Taken.Add(memory);
            chest.Shut = () => IsTaken(p) ? null : "SCRIGNO DELLA CIURMA — si apre quando l'isola è tua";
            isle.Chest = chest;
        }
    }
}
