using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>What lies on the deck besides the cathedral and the machines: stones and boulders (some jutting over the
    /// rim), broken stones along the lip, bushes, dry tufts, pebbles, dead trees and the old graveyard west of the church
    /// (in Pirati dei Kalewi the island's stores).
    /// Where each thing is comes from Rules (DesertIslandScenery.Scatter); the translation of that part of Unity's
    /// DesertIslandBody.Scenery.cs.</summary>
    public partial class DesertIslandSystem
    {
        private static readonly Color GraveStone = new(0.33f, 0.31f, 0.275f), GraveDark = new(0.15f, 0.14f, 0.125f),
            ColumnStone = new(0.42f, 0.38f, 0.31f);
        private const float StoneSolidFrom = 0.34f;          // smaller stones are walked over
        private const float SmallThingsSeen = 260f;          // from farther off the tufts and the pebbles are not there

        private void BuildDeckThings(int seed)
        {
            var root = new Node3D { Name = "DeckThings", Position = new Vector3(0f, DesertIsland.FloorY, 0f) };
            AddChild(root);
            var solid = new StaticBody3D { Name = "DeckSolid" };
            root.AddChild(solid);

            ShaderMaterial still = ProceduralMaterials.CreateProp(fixedBrightness: true, fogMul: IslandFogMul, bounce: 0.4f, windSway: false);
            ShaderMaterial blown = ProceduralMaterials.CreateProp(fixedBrightness: true, fogMul: IslandFogMul, bounce: 0.4f);

            // one batch of copies for each shape
            var batches = new Dictionary<(Mesh mesh, Material material, bool small), List<(Transform3D at, float tone)>>();
            void Put(Mesh mesh, Material material, Transform3D at, float tone, bool small = false)
            {
                var key = (mesh, material, small);
                if (!batches.TryGetValue(key, out var list)) batches.Add(key, list = new List<(Transform3D, float)>());
                list.Add((at, tone));
            }
            var carved = new ArrayMesh[5];          // three shapes of headstone, the cross and the broken column
            ArrayMesh Carved(int shape) => carved[shape] ??= shape < 3 ? Headstone(shape, still) : shape == 3 ? GraveCross(still) : GraveColumn(still);

            void Ball(Vector3 centre, float radius) => solid.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = radius }, Position = centre });
            void Post(Vector3 foot, float radius, float height) => solid.AddChild(new CollisionShape3D
            {
                Shape = new CapsuleShape3D { Radius = radius, Height = Mathf.Max(height, radius * 2f) },
                Position = foot + Vector3.Up * (height * 0.5f)
            });
            void Slab(Vector3 foot, Basis turn, Vector3 centre, Vector3 size) => solid.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = size },
                Transform = new Transform3D(turn, foot + turn * centre)
            });

            foreach (DesertIslandScenery.Piece p in DesertIslandScenery.Scatter(seed))
            {
                var at = new Vector3(p.x, p.y, p.z);
                Basis turn = Degrees(p.tilt, p.yaw, 0f);
                float s = p.scale;
                var place = new Transform3D(turn * Basis.FromScale(Vector3.One * s), at);
                switch (p.kind)
                {
                    case DesertIslandScenery.Kind.Tuft: Put(BiomePropMeshes.Get(BiomePropKind.Tuft), blown, place, p.tone, true); break;
                    case DesertIslandScenery.Kind.Pebbles: Put(BiomePropMeshes.Get(BiomePropKind.Pebbles), still, place, p.tone, true); break;
                    case DesertIslandScenery.Kind.Stone:
                    case DesertIslandScenery.Kind.StoneDark:
                        Put(BiomePropMeshes.Get(p.kind == DesertIslandScenery.Kind.Stone ? BiomePropKind.RockTan : BiomePropKind.RockDark, true), still, place, p.tone);
                        if (s >= StoneSolidFrom) Ball(at + Vector3.Up * (0.22f * s), 0.52f * s);
                        break;
                    case DesertIslandScenery.Kind.Boulder:
                    case DesertIslandScenery.Kind.BoulderRed:
                        Put(BiomePropMeshes.Get(p.kind == DesertIslandScenery.Kind.Boulder ? BiomePropKind.BoulderTan : BiomePropKind.BoulderRed), still, place, p.tone);
                        Ball(at + Vector3.Up * (0.8f * s), 1.05f * s);
                        break;
                    case DesertIslandScenery.Kind.Bush: Put(BiomePropMeshes.Get(BiomePropKind.Bush), blown, place, p.tone); break;
                    case DesertIslandScenery.Kind.DeadTree:
                        Put(BiomePropMeshes.Get(BiomePropKind.DeadTree), still, place, p.tone);
                        Post(at, 0.3f * s, 3.2f * s);
                        break;
                    // Pirati dei Kalewi keeps its stores where the graveyard was, clear of its masts and trees
                    case DesertIslandScenery.Kind.Headstone when PryingEyes.Edition.Pirate:
                    case DesertIslandScenery.Kind.Cross when PryingEyes.Edition.Pirate:
                    case DesertIslandScenery.Kind.BrokenColumn when PryingEyes.Edition.Pirate:
                        if (!DesertPirateIsland.Taken(p.x, p.z)) Stow(root, solid, p, at, s);
                        break;
                    case DesertIslandScenery.Kind.Headstone:
                    {
                        int shape = Mathf.Abs(Mathf.RoundToInt(p.x * 7.3f + p.z * 3.1f)) % 3;
                        Put(Carved(shape), still, place * new Transform3D(Basis.Identity, Vector3.Down * IslandMesh.Lift), p.tone);
                        Slab(at, turn, new Vector3(0f, 0.52f * s, 0f), new Vector3(0.66f, 1.04f, 0.2f) * s);
                        break;
                    }
                    case DesertIslandScenery.Kind.Cross:
                        Put(Carved(3), still, place * new Transform3D(Basis.Identity, Vector3.Down * IslandMesh.Lift), p.tone);
                        Slab(at, turn, new Vector3(0f, 0.68f * s, 0f), new Vector3(0.72f, 1.36f, 0.18f) * s);
                        break;
                    case DesertIslandScenery.Kind.BrokenColumn:
                        Put(Carved(4), still, place * new Transform3D(Basis.Identity, Vector3.Down * IslandMesh.Lift), p.tone);
                        Post(at, 0.48f * s, 2f * s);
                        Slab(at, turn, new Vector3(1.3f, 0.4f, 0.32f) * s, new Vector3(0.84f, 0.8f, 0.8f) * s);          // the fallen drum beside it
                        break;
                    case DesertIslandScenery.Kind.Cairn:
                        Put(BiomePropMeshes.Get(BiomePropKind.Cairn), still, place, p.tone);
                        Ball(at + Vector3.Up * (0.3f * s), 0.42f * s);
                        break;
                    case DesertIslandScenery.Kind.Sarcophagus: Furnish(root, solid, "chi_sarcofago", at, p.yaw, s, new Vector3(2.3f, 1f, 1f)); break;
                    case DesertIslandScenery.Kind.Statue: Furnish(root, solid, "chi_statua", at, p.yaw, s, new Vector3(0.8f, 2.5f, 0.8f)); break;
                }
            }

            foreach (var pair in batches)
            {
                var mm = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors = true,
                    Mesh = pair.Key.mesh,
                    InstanceCount = pair.Value.Count
                };
                for (int i = 0; i < pair.Value.Count; i++)
                {
                    (Transform3D at, float tone) = pair.Value[i];
                    mm.SetInstanceTransform(i, at);
                    mm.SetInstanceColor(i, new Color(tone, tone, tone));
                }
                var copies = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = pair.Key.material };
                if (pair.Key.small)
                {
                    copies.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    copies.VisibilityRangeEnd = SmallThingsSeen;
                }
                root.AddChild(copies);
            }
        }

        // a barrel, crates or a mooring post for a headstone, a spare anchor for a cross, a broken mast for a column
        private static void Stow(Node3D parent, StaticBody3D solid, DesertIslandScenery.Piece p, Vector3 at, float scale)
        {
            int shape = Mathf.Abs(Mathf.RoundToInt(p.x * 7.3f + p.z * 3.1f)) % 3;
            Node3D thing = p.kind == DesertIslandScenery.Kind.Cross ? DesertPirateProps.SpareAnchor()
                : p.kind == DesertIslandScenery.Kind.BrokenColumn ? DesertPirateProps.MastStump()
                : DesertPirateProps.Stores(shape);
            // only the anchor leans, as the stones did: barrels and crates stand
            Basis turn = Degrees(p.kind == DesertIslandScenery.Kind.Cross ? p.tilt : 0f, p.yaw, 0f);
            thing.Transform = new Transform3D(turn * Basis.FromScale(Vector3.One * scale), at);
            parent.AddChild(thing);
            foreach (Node child in thing.GetChildren())
            {
                if (child is not MeshInstance3D part) continue;
                Aabb box = part.Transform * part.Mesh.GetAabb();
                solid.AddChild(new CollisionShape3D
                {
                    Shape = new BoxShape3D { Size = box.Size * scale },
                    Transform = new Transform3D(turn, at + turn * (box.GetCenter() * scale))
                });
            }
        }

        /// <summary>A piece of the cathedral's kit that stands in the open: the statues and the tombs of the graveyard. The
        /// imported models look down -Z where Unity's looked down +Z.</summary>
        private void Furnish(Node3D parent, StaticBody3D solid, string name, Vector3 at, float yawDeg, float scale, Vector3 size)
        {
            string path = $"res://assets/Models/Chiesa/{name}.fbx";
            Node3D model = DesertPirateProps.For(path) ?? AssetLoader.InstantiateOrFallback(path, () => null, _woodMat);
            if (model == null) return;
            var holder = new Node3D { Name = name, Position = at, Rotation = new Vector3(0f, Mathf.DegToRad(yawDeg + 180f), 0f), Scale = Vector3.One * scale };
            model.Scale = Handedness.Mirror;
            holder.AddChild(model);
            parent.AddChild(holder, forceReadableName: true);
            if (PryingEyes.Edition.Pirate)      // a gun or a strongbox: solid as big as it is seen
            {
                Aabb box = model.Transform * DesertPirateProps.Bounds(model);
                solid.AddChild(new CollisionShape3D
                {
                    Shape = new BoxShape3D { Size = box.Size * scale },
                    Transform = new Transform3D(holder.Basis.Orthonormalized(), holder.Transform * box.GetCenter())
                });
                return;
            }
            solid.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = size * scale },
                Transform = new Transform3D(Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(yawDeg), 0f)), at + Vector3.Up * (size.Y * scale * 0.5f))
            });
        }

        /// <summary>A broken column of the old graveyard: a square plinth in two steps and a ring, the fluted shaft broken off
        /// unevenly, and a drum of it that lies in the dust beside it.</summary>
        private static ArrayMesh GraveColumn(Material material)
        {
            var m = new IslandMesh { Surf = IslandMesh.Stone };
            m.Box(new Vector3(0f, 0.08f, 0f), new Vector3(1.02f, 0.2f, 1.02f), ColumnStone * 0.74f);
            m.Box(new Vector3(0f, 0.23f, 0f), new Vector3(0.86f, 0.12f, 0.86f), ColumnStone * 0.86f);
            m.Frustum(new Vector3(0f, 0.29f, 0f), new Vector3(0f, 0.37f, 0f), 0.44f, 0.40f, 20, ColumnStone * 0.95f);
            var top = new float[20];          // broken on a slant, with a bite out of it
            for (int k = 0; k < top.Length; k++) top[k] = 1.22f + 0.2f * Mathf.Sin(k * Mathf.Pi / 10f + 0.8f) + 0.025f * Mathf.Sin(k * 2.7f) - (k == 13 || k == 14 ? 0.16f : 0f);
            Fluted(m, new Vector3(0f, 0.37f, 0f), Vector3.Up, new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), top, 0.37f, 0.05f, false);
            var lie = new Vector3(1f, -0.05f, 0.12f).Normalized();
            var across = new Vector3(0f, 1f, 0f).Cross(lie).Normalized();
            var drum = new Vector3(1.3f, 0.34f, 0.32f);
            var even = new float[20];
            for (int k = 0; k < even.Length; k++) even[k] = 0.8f;
            Fluted(m, drum - lie * 0.4f, lie, across, lie.Cross(across), even, 0.37f, 0f, true);
            return m.ToMesh(material);
        }

        /// <summary>A drum of a fluted column from 'from' along 'axis' ('u' and 'w' span the section): its section a ridge and
        /// a hollow in turn, each end at its own distance along the axis (one length for each edge of the section: uneven, a
        /// broken end), the far end closed with a surface hollowed by 'hollow' metres and the near one with a flat one when
        /// 'both'.</summary>
        private static void Fluted(IslandMesh m, Vector3 from, Vector3 axis, Vector3 u, Vector3 w, float[] lengths, float radius, float hollow, bool both)
        {
            int faces = lengths.Length;
            Vector3 Rim(int k) { float a = k * 2f * Mathf.Pi / faces; return (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * (radius * (k % 2 == 0 ? 1f : 0.88f)); }
            float mean = 0f;
            foreach (float l in lengths) mean += l / faces;
            Vector3 far = from + axis * (mean - hollow);
            for (int k = 0; k < faces; k++)
            {
                int j = (k + 1) % faces;
                Vector3 a = from + Rim(k), b = from + Rim(j), c = b + axis * lengths[j], d = a + axis * lengths[k];
                m.Quad(a, d, c, b, Rim(k) + Rim(j), ColumnStone * (k % 2 == 0 ? 1f : 0.9f));
                m.Quad(far, d, c, c, axis, ColumnStone * 0.86f);
                if (both) m.Quad(from, a, b, b, -axis, ColumnStone * 0.8f);
            }
        }

        /// <summary>An old headstone that faces +z: a slab with a rounded (0), a pointed (1) or a broken (2) top, on its
        /// plinth, with a cross cut proud of its face.</summary>
        private static ArrayMesh Headstone(int shape, Material material)
        {
            const float half = 0.31f, shoulder = 0.7f, thick = 0.075f;
            var top = new List<Vector2>();          // the line of its top, from left to right
            if (shape == 0)
                for (int i = 0; i <= 10; i++)
                {
                    float a = Mathf.Pi * (1f - i / 10f);
                    top.Add(new Vector2(Mathf.Cos(a) * half, shoulder + Mathf.Sin(a) * half));
                }
            else if (shape == 1)
            {
                top.Add(new Vector2(-half, shoulder + 0.02f)); top.Add(new Vector2(-half * 0.72f, shoulder + 0.22f)); top.Add(new Vector2(-half * 0.36f, shoulder + 0.34f));
                top.Add(new Vector2(0f, shoulder + 0.44f)); top.Add(new Vector2(half * 0.36f, shoulder + 0.34f)); top.Add(new Vector2(half * 0.72f, shoulder + 0.22f)); top.Add(new Vector2(half, shoulder + 0.02f));
            }
            else
            {
                top.Add(new Vector2(-half, shoulder + 0.2f)); top.Add(new Vector2(-half * 0.55f, shoulder + 0.28f)); top.Add(new Vector2(-half * 0.18f, shoulder + 0.18f));
                top.Add(new Vector2(half * 0.2f, shoulder + 0.2f)); top.Add(new Vector2(half * 0.45f, shoulder - 0.02f)); top.Add(new Vector2(half, shoulder - 0.13f));
            }
            var m = new IslandMesh { Surf = IslandMesh.Stone };
            for (int i = 0; i + 1 < top.Count; i++)
            {
                Vector2 a = top[i], b = top[i + 1];
                m.Quad(new Vector3(a.X, 0f, thick), new Vector3(a.X, a.Y, thick), new Vector3(b.X, b.Y, thick), new Vector3(b.X, 0f, thick), new Vector3(0f, 0f, 1f), GraveStone);
                m.Quad(new Vector3(a.X, 0f, -thick), new Vector3(a.X, a.Y, -thick), new Vector3(b.X, b.Y, -thick), new Vector3(b.X, 0f, -thick), new Vector3(0f, 0f, -1f), GraveStone);
                m.Quad(new Vector3(a.X, a.Y, -thick), new Vector3(a.X, a.Y, thick), new Vector3(b.X, b.Y, thick), new Vector3(b.X, b.Y, -thick), new Vector3(a.Y - b.Y, b.X - a.X, 0f), GraveStone * 1.08f);
            }
            Vector2 l = top[0], r = top[^1];
            m.Quad(new Vector3(-half, 0f, -thick), new Vector3(-half, l.Y, -thick), new Vector3(-half, l.Y, thick), new Vector3(-half, 0f, thick), new Vector3(-1f, 0f, 0f), GraveStone * 0.92f);
            m.Quad(new Vector3(half, 0f, -thick), new Vector3(half, r.Y, -thick), new Vector3(half, r.Y, thick), new Vector3(half, 0f, thick), new Vector3(1f, 0f, 0f), GraveStone * 0.92f);
            m.Box(new Vector3(0f, 0.05f, 0f), new Vector3(half * 2f + 0.14f, 0.14f, thick * 2f + 0.12f), GraveStone * 0.82f);
            // the cross on its face, and three lines of what is no longer read
            m.Box(new Vector3(0f, shoulder - 0.02f, thick + 0.008f), new Vector3(0.05f, 0.3f, 0.016f), GraveDark);
            m.Box(new Vector3(0f, shoulder + 0.04f, thick + 0.008f), new Vector3(0.2f, 0.05f, 0.018f), GraveDark);
            for (int k = 0; k < 3; k++) m.Box(new Vector3(0f, 0.42f - k * 0.085f, thick + 0.004f), new Vector3(0.38f - k * 0.07f, 0.022f, 0.008f), GraveDark * 1.4f);
            return m.ToMesh(material);
        }

        /// <summary>A stone cross on its foot, facing +z.</summary>
        private static ArrayMesh GraveCross(Material material)
        {
            var m = new IslandMesh { Surf = IslandMesh.Stone };
            m.Box(new Vector3(0f, 0.07f, 0f), new Vector3(0.42f, 0.18f, 0.34f), GraveStone * 0.82f);
            m.Box(new Vector3(0f, 0.2f, 0f), new Vector3(0.28f, 0.14f, 0.22f), GraveStone * 0.9f);
            m.Beam(new Vector3(0f, 0.24f, 0f), new Vector3(0f, 1.34f, 0f), 0.15f, 0.12f, GraveStone);
            m.Box(new Vector3(0f, 1.0f, 0f), new Vector3(0.72f, 0.15f, 0.128f), GraveStone * 1.04f);
            m.Frustum(new Vector3(0f, 1.0f, -0.05f), new Vector3(0f, 1.0f, 0.075f), 0.15f, 0.15f, 14, GraveStone * 0.96f);          // the disc where the arms cross
            return m.ToMesh(material);
        }
    }
}
