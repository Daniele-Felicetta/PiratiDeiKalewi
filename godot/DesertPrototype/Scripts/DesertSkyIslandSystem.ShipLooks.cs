using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using Isle = PryingEyes.Deserto.DesertSkyIslands.Isle;
using Mesh3 = DesertPrototype.Facades.Vector3;
using S = PryingEyes.Deserto.DesertSkyShips;

namespace DesertPrototype
{
    // What a pirates' island-ship is made of (DesertSkyShips): the rock, worked to hold its floors; the stairwell from a
    // hatch in the deck down through the rock; the hold dug beside it; the timber hull hung under the rock with its guns,
    // and the davit its rope hangs from; the masts, the cleats of the haulers' ropes and the lamps. What is the same for
    // every ship of a design (the meshes, the solid shapes, the walkable mesh of the crew) is made once and kept.
    public partial class DesertSkyIslandSystem
    {
        private sealed class ShipDesign
        {
            public Isle Plan;
            public readonly List<(string name, ArrayMesh mesh, Shape3D solid)> Rock = new();
            public ArrayMesh Works, Roots, Chains, Glass;
            public readonly List<(Shape3D shape, Transform3D at)> Solid = new();
            public readonly List<(Vector3 at, Color colour, float range, float day, float night, float flicker)> Lamps = new();
            public Node3D Masts;
            public NavigationMesh Walk;
        }

        private readonly Dictionary<int, ShipDesign> _designs = new();
        private static ShaderMaterial _worksLook, _rootLook, _chainLook, _glassLook;

        private static readonly Color Deal = new(0.28f, 0.20f, 0.13f), HoldPlank = new(0.22f, 0.15f, 0.10f), Tar = new(0.11f, 0.08f, 0.06f),
            HullPlank = new(0.24f, 0.15f, 0.09f), HullDark = new(0.14f, 0.09f, 0.06f), Ochre = new(0.56f, 0.36f, 0.13f);

        private ShipDesign Design(int design)
        {
            if (_designs.TryGetValue(design, out ShipDesign d)) return d;
            d = new ShipDesign { Plan = S.Plan(_worldSeed, design) };
            Isle p = d.Plan;

            // the rock and its rim
            if (_rockMat is ShaderMaterial shaded) DesertIslandSystem.LayRockPhoto(shaded, 0.7f, 6.5f);
            Material ground = DesertIslandSystem.DeckMaterial(DesertSkyIslands.Zone(p), DesertSkyIslands.ZoneWidth(p), DesertSkyIslands.ZoneHeight(p),
                new Vector4(-p.ReachX, -p.ReachZ, DesertSkyIslands.TexelsPerMetre / DesertSkyIslands.ZoneWidth(p),
                    DesertSkyIslands.TexelsPerMetre / DesertSkyIslands.ZoneHeight(p)),
                new Vector4(0f, -10f, -1e6f, 0f)) ?? _rockMat;
            void Piece(string name, DesertIslandGen.Body body, Material deck, bool solid)
            {
                ArrayMesh mesh = DesertIslandSystem.RockMesh(body, _rockMat, deck);
                d.Rock.Add((name, mesh, solid ? mesh.CreateTrimeshShape() : null));
            }
            Piece("Rock", S.Carve(S.Shrink(DesertIslandGen.Build(p.seed), p)), ground, true);
            DesertIslandGen.Rimwork rim = DesertIslandGen.Rim(p.seed);
            Piece("Chips", S.Shrink(rim.chips, p), ground, false);
            Piece("Slabs", S.Shrink(rim.slabs, p), ground, true);
            Piece("Ledges", S.Shrink(rim.ledges, p), null, true);
            Piece("Bulges", S.Shrink(rim.bulges, p), null, false);

            HangingOf(d);
            var made = new Build3D();
            Stairwell(made, d);
            Hold(made, d);
            Hull(made, d);
            DeckWorks(made, d);
            _worksLook ??= ProceduralMaterials.CreateProp(smooth: 0.20f, fixedBrightness: true, paving: 0.25f, fogMul: 0.4f, bounce: 0.18f, windSway: false);
            d.Works = made.Mesh.ToMesh(_worksLook);
            d.Solid.AddRange(made.Solid);
            _designs[design] = d;
            return d;
        }

        /// <summary>Roots and lanterns under the rock, as under the anchored islands, but none where the rock was worked.</summary>
        private static void HangingOf(ShipDesign d)
        {
            Isle p = d.Plan;
            float deep = p.scale * DesertSkyIslands.Deeper;
            (float x, float z) Across(float x, float z)
            {
                x = (x - DesertIsland.PlateauCentreX) * p.scale;
                z = (z - DesertIsland.PlateauCentreZ) * p.scale;
                float coast = DesertSkyIslands.Coast(p, x, z);
                return (x * coast, z * coast);
            }
            float Down(float y) => DesertIsland.DeckY + (y - DesertIsland.DeckY) * deep;
            bool Clear(float x, float z) =>
                S.OffRect(x, z, -S.HullHalfX, S.HullZ0 - S.Prow, S.HullHalfX, S.HullZ1) > S.SoleFull + S.SoleFade + 1f
                && S.OffRect(x, z, -S.HoldHalfX, S.HoldZ0, S.HoldHalfX, S.WellZ1) > S.KeelFull + S.KeelFade + 1f;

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
                if (Clear(small.x[0], small.z[0])) DesertIslandSystem.HangRoot(roots, small, i, p.seed + 73);
            }
            _rootLook ??= ProceduralMaterials.CreateProp(smooth: 0.12f, fixedBrightness: true, fogMul: 0.4f, bounce: 0.45f);
            d.Roots = roots.ToMesh(_rootLook);

            var iron = new IslandMesh { Surf = IslandMesh.Smooth };
            var glass = new IslandMesh { Surf = IslandMesh.Smooth, Emit = 0.46f };
            List<DesertIslandGen.Lantern> lanterns = DesertIslandGen.Lanterns(p.seed);
            for (int i = 0; i < lanterns.Count; i += 2)
            {
                DesertIslandGen.Lantern l = lanterns[i];
                var (x, z) = Across(l.x, l.z);
                if (!Clear(x, z)) continue;
                Vector3 under = DesertIslandSystem.LanternOnChain(iron, glass, new DesertIslandGen.Lantern { x = x, y = Down(l.y), z = z, chain = l.chain * 0.5f });
                d.Lamps.Add((under, new Color(1f, 0.64f, 0.30f), 22f, 0f, 5f, 0f));
            }
            _chainLook ??= ProceduralMaterials.CreateProp(smooth: 0.4f, fixedBrightness: true, fogMul: 0.4f, windSway: false);
            _glassLook ??= ProceduralMaterials.CreateProp(smooth: 0.55f, fixedBrightness: true, fogMul: 0.4f, nightGlow: 6f, windSway: false);
            d.Chains = iron.ToMesh(_chainLook);
            d.Glass = glass.ToMesh(_glassLook);
        }

        // ------------------------------------------------------------------ the stairwell

        private static float Level(int k) => k == 0 ? DesertIsland.DeckY : S.LevelY(k);
        private static float EndZ(int k) => S.BowEnd(k) ? S.WellZ0 + S.Landing : S.WellZ1 - S.Landing;

        /// <summary>A sloping flat from one edge to another, its top through both (a flight's tread line), as a solid box.</summary>
        private static void Ramp(Build3D made, float x0, float x1, float z0, float y0, float z1, float y1)
        {
            var along = new Vector3(0f, y1 - y0, z1 - z0);
            float length = along.Length();
            Vector3 z = along / length, x = Vector3.Right, y = z.Cross(x);
            var middle = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f) - y * (S.Slab * 0.5f);
            made.Solid.Add((new BoxShape3D { Size = new Vector3(x1 - x0, S.Slab, length) }, new Transform3D(new Basis(x, y, z), middle)));
        }

        /// <summary>A wall across x (a face of constant z from <paramref name="zIn"/> to <paramref name="zOut"/>) or across
        /// z, from <paramref name="lo"/> to <paramref name="hi"/> along it and from <paramref name="bottom"/> to
        /// <paramref name="top"/>, with doorways (centred on 0 along it) at the given floor heights.</summary>
        private static void Wall(Build3D made, bool acrossX, float plane0, float plane1, float lo, float hi, float bottom, float top, Color colour, params float[] doors)
        {
            void Block(float a0, float a1, float y0, float y1)
            {
                if (a1 - a0 < 0.01f || y1 - y0 < 0.01f) return;
                Vector3 centre = acrossX
                    ? new Vector3((a0 + a1) * 0.5f, (y0 + y1) * 0.5f, (plane0 + plane1) * 0.5f)
                    : new Vector3((plane0 + plane1) * 0.5f, (y0 + y1) * 0.5f, (a0 + a1) * 0.5f);
                Vector3 size = acrossX ? new Vector3(a1 - a0, y1 - y0, plane1 - plane0) : new Vector3(plane1 - plane0, y1 - y0, a1 - a0);
                made.Mesh.Box(centre, size, colour);
                made.Block(centre, size);
            }
            if (doors.Length == 0)
            {
                Block(lo, hi, bottom, top);
                return;
            }
            Block(lo, -S.DoorHalf, bottom, top);
            Block(S.DoorHalf, hi, bottom, top);
            float y = bottom;
            var sorted = (float[])doors.Clone();
            Array.Sort(sorted);
            foreach (float floor in sorted)
            {
                Block(-S.DoorHalf, S.DoorHalf, y, floor);
                y = floor + S.DoorHigh;
                // the frame of the doorway: posts and a lintel
                made.Mesh.Surf = IslandMesh.Organic;
                foreach (float s in new[] { -1f, 1f })
                    made.Mesh.Box(acrossX ? new Vector3(s * (S.DoorHalf + 0.06f), floor + S.DoorHigh * 0.5f, (plane0 + plane1) * 0.5f)
                        : new Vector3((plane0 + plane1) * 0.5f, floor + S.DoorHigh * 0.5f, s * (S.DoorHalf + 0.06f)),
                        acrossX ? new Vector3(0.16f, S.DoorHigh, plane1 - plane0 + 0.1f) : new Vector3(plane1 - plane0 + 0.1f, S.DoorHigh, 0.16f), Timber);
                made.Mesh.Box(acrossX ? new Vector3(0f, floor + S.DoorHigh + 0.08f, (plane0 + plane1) * 0.5f) : new Vector3((plane0 + plane1) * 0.5f, floor + S.DoorHigh + 0.08f, 0f),
                    acrossX ? new Vector3(S.DoorHalf * 2f + 0.4f, 0.18f, plane1 - plane0 + 0.12f) : new Vector3(plane1 - plane0 + 0.12f, 0.18f, S.DoorHalf * 2f + 0.4f), Timber);
            }
            Block(-S.DoorHalf, S.DoorHalf, y, top);
        }

        private static void Stairwell(Build3D made, ShipDesign d)
        {
            IslandMesh m = made.Mesh;
            const float t = 0.25f;
            float w = S.WellHalfX, z0 = S.WellZ0, z1 = S.WellZ1, top = DesertIsland.DeckY, bottom = S.GunDeck;
            m.Surf = IslandMesh.Organic;
            // the four walls, planked, just under the deck's face; bow wall opens to hold & gun deck, stern wall opens to gun deck landing
            float under = top - 0.03f;
            Wall(made, true, z0 - t, z0, -w - t, w + t, bottom, under, Deal, S.HoldFloor, S.GunDeck);
            Wall(made, true, z1, z1 + t, -w - t, w + t, bottom, under, Deal, S.GunDeck);
            Wall(made, false, -w - t, -w, z0, z1, bottom, under, Deal);
            Wall(made, false, w, w + t, z0, z1, bottom, under, Deal);
            // where the well comes out under the rock: a tarred skirt round it, so the cut is hidden
            m.Box(new Vector3(0f, S.Sole - 0.35f, (z0 + z1) * 0.5f), new Vector3(w * 2f + t * 2f + 0.5f, 0.7f, z1 - z0 + t * 2f + 0.5f), Tar, false, true);
            // the spine between the flights
            m.Box(new Vector3(0f, (bottom + top) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.16f, top - bottom, z1 - z0 - S.Landing * 2f), Plank);
            made.Block(new Vector3(0f, (bottom + top) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.16f, top - bottom, z1 - z0 - S.Landing * 2f));

            for (int k = 0; k < S.Flights; k++)
            {
                // the landing of this level (the gun deck is the last one's)
                float ly = Level(k);
                bool bow = S.BowEnd(k);
                float la = bow ? z0 : z1 - S.Landing, lb = bow ? z0 + S.Landing : z1;
                m.Box(new Vector3(0f, ly - S.Slab * 0.5f, (la + lb) * 0.5f), new Vector3(w * 2f, S.Slab, lb - la), Deal);
                made.Block(new Vector3(0f, ly - S.Slab * 0.5f, (la + lb) * 0.5f), new Vector3(w * 2f, S.Slab, lb - la));
                // the flight down from it, on its half
                float side = S.FlightSide(k), x0 = side < 0f ? -w : 0.08f, x1 = side < 0f ? -0.08f : w;
                float fz0 = EndZ(k), fz1 = EndZ(k + 1), fy0 = ly, fy1 = Level(k + 1);
                Ramp(made, x0, x1, fz0, fy0, fz1, fy1);
                int steps = Mathf.CeilToInt((fy0 - fy1) / 0.19f);
                float tread = (fz1 - fz0) / steps, riser = (fy0 - fy1) / steps;
                for (int n = 0; n < steps; n++)
                {
                    float za = fz0 + tread * n, zb = za + tread, y = fy0 - riser * (n + 0.5f);
                    m.Box(new Vector3((x0 + x1) * 0.5f, y - 0.06f, (za + zb) * 0.5f), new Vector3(x1 - x0, 0.12f, Mathf.Abs(tread) + 0.03f), n % 2 == 0 ? Plank : Deal);
                }
                // a stringer along the outer side, and a warm lamp over every landing (balanced so daylight never blows out)
                float outer = side < 0f ? -w + 0.05f : w - 0.05f;
                m.Beam(new Vector3(outer, fy0 - 0.25f, fz0), new Vector3(outer, fy1 - 0.25f, fz1), 0.1f, 0.3f, Timber);
                d.Lamps.Add((new Vector3(0f, ly + 2.3f, (la + lb) * 0.5f), new Color(1f, 0.62f, 0.28f), 7.5f, 0.45f, 1.2f, 0.10f));
                m.Lantern(new Vector3(bow ? -w + 0.3f : w - 0.3f, ly + 1.9f, bow ? z0 + 0.15f : z1 - 0.15f), 0.22f, 0.3f, Iron, Glass);
            }
            // at the top: the pit beside the first flight is railed off, and the hatch has a coaming but for the way in
            float railX0 = S.FlightSide(0) < 0f ? 0.08f : -w, railX1 = S.FlightSide(0) < 0f ? w : -0.08f;
            float railZ = z0 + S.Landing;
            m.Beam(new Vector3(railX0, top + 1f, railZ), new Vector3(railX1, top + 1f, railZ), 0.1f, 0.1f, Timber);
            foreach (float x in new[] { railX0 + 0.05f, railX1 - 0.05f, (railX0 + railX1) * 0.5f })
                m.Beam(new Vector3(x, top, railZ), new Vector3(x, top + 1f, railZ), 0.09f, 0.09f, Timber);
            made.Block(new Vector3((railX0 + railX1) * 0.5f, top + 0.55f, railZ), new Vector3(railX1 - railX0, 1.1f, 0.12f));
            float c = 0.7f;
            foreach (var (centre, size) in new[]
            {
                (new Vector3(-w - t * 0.5f, top + c * 0.5f, (z0 + z1) * 0.5f + t * 0.5f), new Vector3(t + 0.1f, c, z1 - z0 + t)),
                (new Vector3(w + t * 0.5f, top + c * 0.5f, (z0 + z1) * 0.5f + t * 0.5f), new Vector3(t + 0.1f, c, z1 - z0 + t)),
                (new Vector3(0f, top + c * 0.5f, z1 + t * 0.5f), new Vector3(w * 2f + t * 2f, c, t + 0.1f))
            })
            {
                m.Box(centre, size, Timber);
                made.Block(centre, size);
            }
            m.Box(new Vector3(0f, top + 0.03f, z0 - t * 0.5f), new Vector3(w * 2f + t * 2f, 0.08f, t + 0.1f), Timber);   // the sill of the way in
        }

        // ------------------------------------------------------------------ the hold

        private static void Hold(Build3D made, ShipDesign d)
        {
            IslandMesh m = made.Mesh;
            const float t = 0.25f;
            float x = S.HoldHalfX, za = S.HoldZ0, zb = S.WellZ0 - t, floor = S.HoldFloor, ceiling = S.HoldCeiling;
            m.Surf = IslandMesh.Organic;
            // a dark weathered plank floor over the rock, ribbed timber walls and a beamed ceiling
            m.Box(new Vector3(0f, floor - S.Slab * 0.5f, (za + zb) * 0.5f), new Vector3(x * 2f + t * 2f, S.Slab, zb - za + t), HoldPlank);
            made.Block(new Vector3(0f, floor - S.Slab * 0.5f, (za + zb) * 0.5f), new Vector3(x * 2f + t * 2f, S.Slab, zb - za + t));
            m.Box(new Vector3(0f, ceiling + 0.12f, (za + zb) * 0.5f), new Vector3(x * 2f + t * 2f, 0.24f, zb - za + t), HullDark);
            made.Block(new Vector3(0f, ceiling + 0.12f, (za + zb) * 0.5f), new Vector3(x * 2f + t * 2f, 0.24f, zb - za + t));
            Wall(made, true, za - t, za, -x - t, x + t, floor, ceiling, HoldPlank);
            Wall(made, false, -x - t, -x, za, zb, floor, ceiling, HoldPlank);
            Wall(made, false, x, x + t, za, zb, floor, ceiling, HoldPlank);
            Wall(made, true, zb, zb + t, -x - t, -S.WellHalfX - t, floor, ceiling, HoldPlank);
            Wall(made, true, zb, zb + t, S.WellHalfX + t, x + t, floor, ceiling, HoldPlank);
            // beams across under the ceiling and vertical ship ribs along the walls
            for (float z = za + 1.4f; z < zb - 0.5f; z += 2.2f)
            {
                m.Beam(new Vector3(-x, ceiling - 0.14f, z), new Vector3(x, ceiling - 0.14f, z), 0.22f, 0.28f, HullDark);
                foreach (float sx in new[] { -x + 0.12f, x - 0.12f })
                    m.Box(new Vector3(sx, (floor + ceiling) * 0.5f, z), new Vector3(0.22f, ceiling - floor, 0.22f), HullDark);
            }
            foreach (float px in new[] { -3.2f, 3.2f })
            {
                var foot = new Vector3(px, floor, (za + zb) * 0.5f);
                m.Box(foot + Vector3.Up * ((ceiling - floor) * 0.5f), new Vector3(0.3f, ceiling - floor, 0.3f), Timber);
                made.Block(foot + Vector3.Up * ((ceiling - floor) * 0.5f), new Vector3(0.3f, ceiling - floor, 0.3f));
            }
            // its stores: casks along the walls, crates; two lamps
            m.Surf = IslandMesh.Organic;
            for (int i = 0; i < 4; i++)
            {
                var cask = new Vector3(-x + 0.55f, floor, za + 1.2f + i * 1.05f);
                m.Frustum(cask, cask + Vector3.Up * 0.95f, 0.42f, 0.42f, 12, i % 2 == 0 ? Deal : Plank);
                m.Frustum(cask + Vector3.Up * 0.2f, cask + Vector3.Up * 0.26f, 0.44f, 0.44f, 12, Iron, false, false);
                m.Frustum(cask + Vector3.Up * 0.7f, cask + Vector3.Up * 0.76f, 0.44f, 0.44f, 12, Iron, false, false);
                made.Post(cask, 0.42f, 0.95f);
            }
            foreach (var (cx, cz, sx, sz) in new[] { (x - 0.7f, za + 1.0f, 1.0f, 1.2f), (x - 0.7f, za + 2.4f, 1.0f, 1.0f), (x - 1.8f, za + 0.9f, 0.9f, 0.9f) })
            {
                m.Box(new Vector3(cx, floor + 0.45f, cz), new Vector3(sx, 0.9f, sz), Plank);
                m.Box(new Vector3(cx, floor + 0.45f, cz), new Vector3(sx + 0.04f, 0.1f, sz + 0.04f), Timber);
                made.Block(new Vector3(cx, floor + 0.45f, cz), new Vector3(sx, 0.9f, sz));
            }
            foreach (float lx in new[] { -2.2f, 2.2f })
            {
                m.Surf = IslandMesh.Smooth;
                m.Lantern(new Vector3(lx, ceiling - 0.75f, (za + zb) * 0.5f), 0.26f, 0.36f, Iron, Glass);
                m.Beam(new Vector3(lx, ceiling - 0.4f, (za + zb) * 0.5f), new Vector3(lx, ceiling - 0.05f, (za + zb) * 0.5f), 0.02f, 0.02f, Iron);
                d.Lamps.Add((new Vector3(lx, ceiling - 0.9f, (za + zb) * 0.5f), new Color(1f, 0.64f, 0.30f), 9.5f, 0.55f, 1.35f, 0.12f));
            }
        }

        // ------------------------------------------------------------------ the hull

        private static void Hull(Build3D made, ShipDesign d)
        {
            IslandMesh m = made.Mesh;
            float hx = S.HullHalfX, za = S.HullZ0, zb = S.HullZ1, deck = S.GunDeck, keel = deck - S.Belly, bow = za - S.Prow;
            m.Surf = IslandMesh.Organic;
            // the deck, with the point of the bow
            m.Box(new Vector3(0f, deck - 0.15f, (za + zb) * 0.5f), new Vector3(hx * 2f, 0.3f, zb - za), Deal);
            made.Block(new Vector3(0f, deck - 0.15f, (za + zb) * 0.5f), new Vector3(hx * 2f, 0.3f, zb - za));
            m.Quad(new Vector3(-hx, deck, za), new Vector3(hx, deck, za), new Vector3(0f, deck, bow), new Vector3(0f, deck, bow), Vector3.Up, Deal);
            made.Solid.Add((new ConvexPolygonShape3D
            {
                Points = new[]
                {
                    new Vector3(-hx, deck, za), new Vector3(hx, deck, za), new Vector3(0f, deck, bow),
                    new Vector3(-hx, deck - 0.3f, za), new Vector3(hx, deck - 0.3f, za), new Vector3(0f, deck - 0.3f, bow)
                }
            }, Transform3D.Identity));
            // planks across the deck, the seams tarred
            for (float z = za + 0.9f; z < zb; z += 0.9f)
                m.Box(new Vector3(0f, deck + 0.005f, z), new Vector3(hx * 2f - 0.1f, 0.012f, 0.05f), HullDark);

            // the belly: curved, tapered ship hull (tapers inward at both stern and bow) with dark timber wales
            float TaperX(float z)
            {
                float u = Mathf.Clamp((z - za) / (zb - za), 0f, 1f);
                float sternTaper = u > 0.78f ? 1f - 0.24f * ((u - 0.78f) / 0.22f) : 1f;
                float bowTaper = u < 0.18f ? 1f - 0.16f * ((0.18f - u) / 0.18f) : 1f;
                return hx * sternTaper * bowTaper;
            }
            Vector3 Side(float s, float z, float k) => new(s * Mathf.Lerp(TaperX(z), 0.38f, k * k), Mathf.Lerp(deck - 0.3f, keel, k), z);
            const int hullSegs = 6;
            for (int s = -1; s <= 1; s += 2)
            {
                for (int seg = 0; seg < hullSegs; seg++)
                {
                    float zA = Mathf.Lerp(za, zb, seg / (float)hullSegs);
                    float zB = Mathf.Lerp(za, zb, (seg + 1f) / hullSegs);
                    for (int band = 0; band < 4; band++)
                    {
                        float k0 = band / 4f, k1 = (band + 1) / 4f;
                        Color plank = band % 2 == 0 ? HullPlank : HullDark;
                        m.Quad(Side(s, zA, k0), Side(s, zB, k0), Side(s, zB, k1), Side(s, zA, k1), new Vector3(s, -0.4f, 0f), plank);
                    }
                }
                for (int band = 0; band < 4; band++)
                {
                    float k0 = band / 4f, k1 = (band + 1) / 4f;
                    Color plank = band % 2 == 0 ? HullPlank : HullDark;
                    Vector3 stem0 = new(0f, Mathf.Lerp(deck - 0.3f, keel, k0), bow + S.Prow * k0 * 0.5f), stem1 = new(0f, Mathf.Lerp(deck - 0.3f, keel, k1), bow + S.Prow * k1 * 0.5f);
                    m.Quad(Side(s, za, k0), stem0, stem1, Side(s, za, k1), new Vector3(s, -0.3f, -1f), plank);
                    m.Quad(Side(s, zb, k0), Side(-s, zb, k0), Side(-s, zb, k1), Side(s, zb, k1), Vector3.Back, HullDark);
                }
            }
            m.Beam(new Vector3(0f, keel, zb), new Vector3(0f, keel, za), 0.34f, 0.36f, Tar);
            m.Beam(new Vector3(0f, keel, za), new Vector3(0f, deck + 1.5f, bow - 0.45f), 0.34f, 0.36f, Tar);   // curved prow stem
            made.Block(new Vector3(0f, deck - S.Belly * 0.55f, (za + zb) * 0.5f), new Vector3(hx * 1.1f, S.Belly * 0.8f, zb - za));
            // a band of warm ochre along the gun ports, framed by dark wales
            foreach (float s in new[] { -1f, 1f })
            {
                m.Quad(new Vector3(s * (hx + 0.02f), deck - 0.04f, za), new Vector3(s * (hx + 0.02f), deck - 0.04f, zb),
                    new Vector3(s * (hx + 0.02f), deck - 0.38f, zb), new Vector3(s * (hx + 0.02f), deck - 0.38f, za), new Vector3(s, 0f, 0f), Ochre);
                m.Beam(new Vector3(s * (hx + 0.04f), deck - 0.44f, za), new Vector3(s * (hx + 0.04f), deck - 0.44f, zb), 0.10f, 0.14f, Tar);
            }

            // the bulwarks, open where the guns look out and at the stern, where the rope comes up
            var gaps = new List<float>();
            foreach (DesertSkyIslands.Gun g in S.Guns()) gaps.Add(g.z);
            void Bulwark(Vector3 a, Vector3 b)
            {
                Vector3 mid = (a + b) * 0.5f + Vector3.Up * (S.Bulwark * 0.5f);
                float len = a.DistanceTo(b), yaw = Mathf.Atan2(b.X - a.X, b.Z - a.Z);
                if (len < 0.05f) return;
                made.Block(mid, new Vector3(0.18f, S.Bulwark, len), yaw);
                m.Beam(a + Vector3.Up * (S.Bulwark - 0.06f), b + Vector3.Up * (S.Bulwark - 0.06f), 0.22f, 0.12f, Timber);
                var outwards = new Vector3(b.Z - a.Z, 0f, a.X - b.X);
                if (outwards.Dot(new Vector3(mid.X, 0f, mid.Z - (za + zb) * 0.5f)) < 0f) outwards = -outwards;
                m.Quad(a, b, b + Vector3.Up * S.Bulwark, a + Vector3.Up * S.Bulwark, outwards, HullPlank);
                m.Quad(a, b, b + Vector3.Up * S.Bulwark, a + Vector3.Up * S.Bulwark, -outwards, Deal);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                float from = za;
                foreach (float gz in gaps)
                {
                    Bulwark(new Vector3(s * hx, deck, from), new Vector3(s * hx, deck, gz - 0.8f));
                    from = gz + 0.8f;
                }
                Bulwark(new Vector3(s * hx, deck, from), new Vector3(s * hx, deck, zb));
                Bulwark(new Vector3(s * hx, deck, za), new Vector3(0f, deck, bow));
                Bulwark(new Vector3(s * hx, deck, zb), new Vector3(s * 0.9f, deck, zb));
            }

            // the hangers: sturdy dark timber posts, angled knees, and chains tucked cleanly under the rock
            foreach (float s in new[] { -1f, 1f })
                foreach (float z in new[] { za + 1.4f, (za + zb) * 0.5f - 2.5f, zb - 1.4f })
                {
                    var foot = new Vector3(s * (hx - 0.35f), deck, z);
                    m.Box(foot + Vector3.Up * ((S.Sole + 0.9f - deck) * 0.5f), new Vector3(0.32f, S.Sole + 0.9f - deck, 0.32f), HullDark);
                    made.Block(foot + Vector3.Up * ((S.Sole + 0.9f - deck) * 0.5f), new Vector3(0.32f, S.Sole + 0.9f - deck, 0.32f));
                    m.Surf = IslandMesh.Smooth;
                    m.Beam(foot + new Vector3(s * 0.14f, S.Bulwark, 0f), new Vector3(s * (hx + 0.65f), S.Sole + 0.35f, z), 0.07f, 0.07f, Iron);
                    m.Surf = IslandMesh.Organic;
                }
            // beams tucked cleanly under the sole inside the hull width (no ends poking into empty air)
            for (float z = za + 1.4f; z <= zb - 1.2f; z += 3.2f)
                m.Beam(new Vector3(-hx + 0.25f, S.Sole - 0.18f, z), new Vector3(hx - 0.25f, S.Sole - 0.18f, z), 0.28f, 0.34f, HullDark);
            m.Beam(new Vector3(-hx + 0.35f, S.Sole - 0.42f, za), new Vector3(-hx + 0.35f, S.Sole - 0.42f, zb), 0.30f, 0.34f, HullDark);
            m.Beam(new Vector3(hx - 0.35f, S.Sole - 0.42f, za), new Vector3(hx - 0.35f, S.Sole - 0.42f, zb), 0.30f, 0.34f, HullDark);

            // the davit over the stern, its pulley where the rope hangs from
            float ropeTop = deck + S.RopeTop;
            var post = new Vector3(1.3f, deck, zb - 0.4f);
            m.Box(post + Vector3.Up * ((S.RopeTop + 0.5f) * 0.5f), new Vector3(0.3f, S.RopeTop + 0.5f, 0.3f), HullDark);
            made.Block(post + Vector3.Up * ((S.RopeTop + 0.5f) * 0.5f), new Vector3(0.3f, S.RopeTop + 0.5f, 0.3f));
            m.Beam(post + Vector3.Up * (S.RopeTop + 0.4f), new Vector3(0f, ropeTop + 0.4f, S.RopeZ + 0.3f), 0.24f, 0.26f, HullDark);
            m.Surf = IslandMesh.Smooth;
            m.Frustum(new Vector3(-0.1f, ropeTop + 0.22f, S.RopeZ), new Vector3(0.1f, ropeTop + 0.22f, S.RopeZ), 0.24f, 0.24f, 14, Iron);
            m.Lantern(post + Vector3.Up * (S.RopeTop + 0.55f), 0.3f, 0.38f, Iron, Glass);
            d.Lamps.Add((post + Vector3.Up * (S.RopeTop + 0.3f), new Color(1f, 0.65f, 0.30f), 12f, 0.35f, 1.6f, 0f));
            d.Lamps.Add((new Vector3(0f, deck + 2.4f, -4.5f), new Color(1f, 0.64f, 0.30f), 10f, 0.55f, 1.4f, 0.10f));
            d.Lamps.Add((new Vector3(0f, deck + 2.4f, 6.5f), new Color(1f, 0.64f, 0.30f), 10f, 0.50f, 1.3f, 0.10f));
            m.Surf = IslandMesh.Organic;

            // the guns' posts, with their balls and the match tubs
            foreach (DesertSkyIslands.Gun g in S.Guns())
            {
                var foot = new Vector3(g.x, deck, g.z);
                var outwards = new Vector3(g.outX, 0f, g.outZ);
                var side = new Vector3(-g.outZ, 0f, g.outX);
                float high = DesertSkyIslands.GunHeight - 0.16f;
                m.Frustum(foot, foot + Vector3.Up * high, 0.17f, 0.12f, 10, Timber);
                made.Post(foot, 0.2f, high);
                m.Box(foot - outwards * 0.7f + side * 0.8f + Vector3.Up * 0.2f, new Vector3(0.55f, 0.4f, 0.45f), Plank);
                m.Frustum(foot - outwards * 0.6f - side * 0.8f, foot - outwards * 0.6f - side * 0.8f + Vector3.Up * 0.42f, 0.22f, 0.25f, 12, Rot);
            }
        }

        // ------------------------------------------------------------------ the deck

        private void DeckWorks(Build3D made, ShipDesign d)
        {
            Isle p = d.Plan;
            IslandMesh m = made.Mesh;
            float top = DesertIsland.DeckY;
            // the cleats of the haulers' ropes, across the bow
            m.Surf = IslandMesh.Smooth;
            for (int k = 0; k < S.Haulers; k++)
            {
                S.Cleat(p, k, out float x, out float z);
                var foot = new Vector3(x, top, z);
                m.Frustum(foot, foot + Vector3.Up * 0.75f, 0.17f, 0.15f, 10, Iron);
                m.Box(foot + Vector3.Up * 0.62f, new Vector3(0.62f, 0.09f, 0.11f), Iron);
                made.Post(foot, 0.18f, 0.75f);
            }
            // raised stern quarterdeck with taffrail, twin stern lanterns, and the ship's wheel
            m.Surf = IslandMesh.Organic;
            DesertSkyIslands.Isle q = p;
            float sternZ = Mathf.Min(S.WellZ1 + 4.2f, q.edge - 3.2f);
            const float qDeckH = 0.55f, qHalfX = 3.6f, qHalfZ = 2.1f;
            m.Box(new Vector3(0f, top + qDeckH * 0.5f, sternZ), new Vector3(qHalfX * 2f, qDeckH, qHalfZ * 2f), HullPlank);
            made.Block(new Vector3(0f, top + qDeckH * 0.5f, sternZ), new Vector3(qHalfX * 2f, qDeckH, qHalfZ * 2f));
            // front step onto quarterdeck
            m.Box(new Vector3(0f, top + qDeckH * 0.25f, sternZ - qHalfZ - 0.35f), new Vector3(3.2f, qDeckH * 0.5f, 0.7f), Deal);
            made.Block(new Vector3(0f, top + qDeckH * 0.25f, sternZ - qHalfZ - 0.35f), new Vector3(3.2f, qDeckH * 0.5f, 0.7f));
            // stern taffrail and side rails on the quarterdeck
            float railTop = top + qDeckH + 1.05f;
            m.Beam(new Vector3(-qHalfX, railTop, sternZ + qHalfZ), new Vector3(qHalfX, railTop, sternZ + qHalfZ), 0.14f, 0.12f, HullDark);
            m.Beam(new Vector3(-qHalfX, railTop - 0.45f, sternZ + qHalfZ), new Vector3(qHalfX, railTop - 0.45f, sternZ + qHalfZ), 0.08f, 0.08f, Deal);
            foreach (float sx in new[] { -qHalfX, qHalfX })
            {
                m.Beam(new Vector3(sx, railTop, sternZ - qHalfZ), new Vector3(sx, railTop, sternZ + qHalfZ), 0.14f, 0.12f, HullDark);
                foreach (float pz in new[] { sternZ - qHalfZ, sternZ, sternZ + qHalfZ })
                    m.Box(new Vector3(sx, top + qDeckH + 0.55f, pz), new Vector3(0.14f, 1.1f, 0.14f), HullDark);
                // twin stern lanterns
                var lp = new Vector3(sx * 0.88f, top + qDeckH, sternZ + qHalfZ - 0.1f);
                m.Box(lp + Vector3.Up * 1.1f, new Vector3(0.14f, 2.2f, 0.14f), HullDark);
                m.Surf = IslandMesh.Smooth;
                m.Lantern(lp + Vector3.Up * 2.25f, 0.28f, 0.36f, Iron, Glass);
                m.Surf = IslandMesh.Organic;
                d.Lamps.Add((lp + Vector3.Up * 2.4f, new Color(1f, 0.65f, 0.28f), 11f, 0.25f, 1.5f, 0.1f));
            }
            made.Block(new Vector3(0f, top + qDeckH + 0.55f, sternZ + qHalfZ), new Vector3(qHalfX * 2f, 1.1f, 0.18f));
            var stand = new Vector3(0f, top + qDeckH, sternZ + 0.5f);
            m.Box(stand + Vector3.Up * 0.55f, new Vector3(0.35f, 1.1f, 0.35f), HullDark);
            made.Block(stand + Vector3.Up * 0.55f, new Vector3(0.35f, 1.1f, 0.35f));
            Vector3 hub = stand + new Vector3(0f, 1.25f, -0.25f);
            m.Frustum(hub + Vector3.Back * 0.08f, hub + Vector3.Forward * 0.08f, 0.12f, 0.12f, 10, Rot);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.Tau / 8f;
                var dir = new Vector3(MathF.Cos(a), MathF.Sin(a), 0f);
                m.Beam(hub, hub + dir * 0.78f, 0.05f, 0.05f, Rot);
                m.Beam(hub + dir * 0.52f, hub + new Vector3(MathF.Cos(a + Mathf.Tau / 8f), MathF.Sin(a + Mathf.Tau / 8f), 0f) * 0.52f, 0.06f, 0.06f, HullDark);
            }

            // perimeter timber gunwale railings along port and starboard flanks (follows each rock's coast)
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3? prevPost = null;
                for (float z = -14f; z <= 12f; z += 4.2f)
                {
                    float lo = 0f, hi = p.HalfX * 1.3f;
                    for (int n = 0; n < 18; n++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        if (DesertSkyIslands.Inside(p, side * mid, z) >= 2.2f) lo = mid; else hi = mid;
                    }
                    if (lo < S.WellHalfX + 2.5f) { prevPost = null; continue; }
                    var cur = new Vector3(side * lo, top, z);
                    m.Box(cur + Vector3.Up * 0.55f, new Vector3(0.16f, 1.1f, 0.16f), HullDark);
                    if (prevPost is { } prev)
                    {
                        m.Beam(prev + Vector3.Up * 1.05f, cur + Vector3.Up * 1.05f, 0.15f, 0.12f, HullDark);
                        m.Beam(prev + Vector3.Up * 0.55f, cur + Vector3.Up * 0.55f, 0.09f, 0.09f, HullPlank);
                    }
                    prevPost = cur;
                }
            }

            // tactical deck cover (crates, cargo barrels, and spare spars) so the deck reads as a ship and plays well in FPS
            foreach (var (cx, cz, sx, sy, sz) in new[]
            {
                (-6.2f, -3.5f, 1.3f, 1.05f, 1.1f), (-5.2f, -2.5f, 0.95f, 0.85f, 0.95f),
                (6.4f, -3.2f, 1.2f, 1.0f, 1.2f), (5.5f, 4.8f, 1.1f, 0.95f, 1.1f),
                (-5.8f, 5.2f, 1.15f, 0.95f, 1.05f)
            })
            {
                if (DesertSkyIslands.Inside(p, cx, cz) < 2.8f) continue;
                m.Box(new Vector3(cx, top + sy * 0.5f, cz), new Vector3(sx, sy, sz), HullPlank);
                m.Box(new Vector3(cx, top + sy * 0.5f, cz), new Vector3(sx + 0.04f, 0.10f, sz + 0.04f), HullDark);
                made.Block(new Vector3(cx, top + sy * 0.5f, cz), new Vector3(sx, sy, sz));
            }
            foreach (var (bx, bz) in new[] { (-6.4f, -1.8f), (6.1f, -1.5f), (-5.4f, 6.4f), (6.2f, 6.0f) })
            {
                if (DesertSkyIslands.Inside(p, bx, bz) < 2.8f) continue;
                var foot = new Vector3(bx, top, bz);
                m.Frustum(foot, foot + Vector3.Up * 0.92f, 0.38f, 0.38f, 10, Deal);
                m.Frustum(foot + Vector3.Up * 0.22f, foot + Vector3.Up * 0.28f, 0.40f, 0.40f, 10, Iron, false, false);
                m.Frustum(foot + Vector3.Up * 0.68f, foot + Vector3.Up * 0.74f, 0.40f, 0.40f, 10, Iron, false, false);
                made.Post(foot, 0.38f, 0.92f);
            }

            // the masts, crow's nests, shrouds, bowsprit, and full black sails bellied towards the bow
            int sails = Facades.FacadeKit.SailKind;
            Facades.FacadeKit.SailKind = 2;
            var mb = new Facades.MeshBuilder();
            var st = Facades.FacadeKit.Cathedral();
            var masts = new Node3D { Name = "Masts" };
            var mastSpecs = new[] { (z: -6.5f, high: 22f, spread: 14f), (z: S.WellZ1 + 1.8f, high: 17f, spread: 10.5f) };
            foreach (var (z, high, spread) in mastSpecs)
            {
                Facades.FloorBuilder.ShipMast(mb, st, new Mesh3(0f, top, z), high, spread, new Mesh3(0f, 0f, -1f));
                made.Post(new Vector3(0f, top, z), 0.32f, high);
                // crow's nest platform
                float nestY = top + high * 0.66f;
                m.Frustum(new Vector3(0f, nestY, z), new Vector3(0f, nestY + 0.9f, z), 0.85f, 1.05f, 10, HullDark);
                // standing rigging shrouds down to port & starboard deck
                foreach (float side in new[] { -1f, 1f })
                    foreach (float dz in new[] { -1.2f, 1.4f })
                        mb.Beam(st.metal, new Mesh3(0f, top + high * 0.88f, z), new Mesh3(side * (spread * 0.42f), top + 0.2f, z + dz), 0.05f, 0.05f, new Mesh3(0f, 0f, 1f));
            }
            // bowsprit projecting forward over the bow with forestay and triangular black jib
            var bsHeel = new Mesh3(0f, top + 0.55f, -14.5f);
            var bsTip = new Mesh3(0f, top + 4.8f, -27.5f);
            var foreHead = new Mesh3(0f, top + mastSpecs[0].high * 0.86f, mastSpecs[0].z);
            mb.Beam(st.stones[3], bsHeel, bsTip, 0.34f, 0.34f, new Mesh3(0f, 1f, 0f));
            mb.Beam(st.metal, bsTip, foreHead, 0.05f, 0.05f, new Mesh3(1f, 0f, 0f));
            var jibCloth = Facades.FacadeKit.SailCloth();
            var jibClew = new Mesh3(0f, top + 2.8f, -14.2f);
            mb.Quad(jibCloth, bsTip, foreHead, jibClew, jibClew, new Facades.Vector2(0.04f, 0.74f), new Facades.Vector2(0.18f, 0.74f), new Facades.Vector2(0.04f, 0.94f), new Facades.Vector2(0.04f, 0.94f), new Mesh3(1f, 0f, 0f));
            mb.Quad(jibCloth, bsTip, jibClew, foreHead, foreHead, new Facades.Vector2(0.04f, 0.74f), new Facades.Vector2(0.04f, 0.94f), new Facades.Vector2(0.18f, 0.74f), new Facades.Vector2(0.18f, 0.74f), new Mesh3(-1f, 0f, 0f));
            mb.Flush(masts, "Rig");
            Facades.FacadeKit.SailKind = sails;
            d.Masts = masts;
            // two lamps on posts by the hatch
            foreach (float s in new[] { -1f, 1f })
            {
                var foot = new Vector3(s * (S.WellHalfX + 1.2f), top, S.WellZ0 - 0.6f);
                m.Box(foot + Vector3.Up * 1.1f, new Vector3(0.18f, 2.2f, 0.18f), HullDark);
                made.Block(foot + Vector3.Up * 1.1f, new Vector3(0.18f, 2.2f, 0.18f));
                m.Lantern(foot + Vector3.Up * 2.2f, 0.3f, 0.38f, Iron, Glass);
                d.Lamps.Add((foot + Vector3.Up * 2.4f, new Color(1f, 0.66f, 0.30f), 11f, 0.25f, 1.5f, 0.1f));
            }
        }

        // ------------------------------------------------------------------ a ship of a design

        /// <summary>Puts on a new ship what its design is made of.</summary>
        private void Raise(SkyShip ship, ShipDesign d)
        {
            foreach (var (name, mesh, solid) in d.Rock)
            {
                Node3D node = solid != null ? new StaticBody3D() : new Node3D();
                node.Name = name;
                node.Position = new Vector3(0f, -IslandMesh.Lift, 0f);
                node.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh });
                if (solid != null) node.AddChild(new CollisionShape3D { Name = "Collider", Shape = solid });
                ship.AddChild(node);
            }
            foreach (var (name, mesh) in new[] { ("Roots", d.Roots), ("Chains", d.Chains), ("LanternGlass", d.Glass) })
                ship.AddChild(new MeshInstance3D { Name = name, Mesh = mesh, Position = new Vector3(0f, -IslandMesh.Lift, 0f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            ship.AddChild(new MeshInstance3D { Name = "Works", Mesh = d.Works, Position = new Vector3(0f, -IslandMesh.Lift, 0f) });
            var solidBody = new StaticBody3D { Name = "Solid" };
            foreach (var (shape, at) in d.Solid) solidBody.AddChild(new CollisionShape3D { Shape = shape, Transform = at });
            ship.AddChild(solidBody);
            ship.AddChild(d.Masts.Duplicate() as Node3D);
            foreach (var (at, colour, range, day, night, flicker) in d.Lamps) ship.Lamp(at, colour, range, day, night, flicker);

            // the guns of the hull
            ship.GunPlans = S.Guns();
            foreach (DesertSkyIslands.Gun g in ship.GunPlans)
            {
                var gun = new SkyGun(g) { Name = $"Gun{ship.Cannons.Count}", Position = new Vector3(g.x, g.y + DesertSkyIslands.GunHeight - 0.16f, g.z) };
                ship.AddChild(gun);
                ship.Cannons.Add(gun);
            }
            ship.Rope(LineLook());

            // visible warm-air updraft wake behind the stern so players can spot it for wingsuit boarding
            Material wakeDust = SoftSprites.Material(new Color(0.84f, 0.67f, 0.44f, 0.55f));
            var wake = new CpuParticles3D
            {
                Name = "UpdraftWake",
                Position = new Vector3(0f, S.GunDeck - 6f, 28f),
                Amount = 48,
                Lifetime = 4.2f,
                Preprocess = 2f,
                LocalCoords = true,
                Emitting = false,
                Visible = false,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring,
                EmissionRingAxis = Vector3.Up,
                EmissionRingRadius = 8.5f,
                EmissionRingInnerRadius = 2.0f,
                EmissionRingHeight = 4.0f,
                Direction = Vector3.Up,
                Spread = 12f,
                InitialVelocityMin = 6.5f,
                InitialVelocityMax = 10.5f,
                Gravity = Vector3.Zero
            };
            SoftSprites.Dress(wake, wakeDust, new Vector2(1.4f, 1.4f), 0.7f, 2.2f);
            ship.AddChild(wake);
            ship.WakeFx = wake;

            // shootable explosive powder casks (two on the gun deck, one in the hold)
            foreach (Vector3 pos in new[] { new Vector3(-2.7f, S.GunDeck, 1.2f), new Vector3(2.7f, S.GunDeck, 1.4f), new Vector3(2.4f, S.HoldFloor, S.HoldZ0 + 3.4f) })
                ship.AddChild(BuildPowderCask(ship, pos));

            // where the crew walks: the deck with the hatch cut out, and every floor below; made once for a design
            if (d.Walk == null)
            {
                var walk = new Node3D { Name = "Walk" };
                var floor = new StaticBody3D { Name = "Floor" };
                floor.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = DeckFaces(d.Plan) } });
                foreach (var (shape, at) in d.Solid) floor.AddChild(new CollisionShape3D { Shape = shape, Transform = at });
                walk.AddChild(floor);
                ship.AddChild(walk);
                var mesh = new NavigationMesh
                {
                    GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders,
                    CellSize = 0.25f, CellHeight = 0.25f, AgentRadius = 0.25f, AgentHeight = 1.75f, AgentMaxClimb = 0.5f, AgentMaxSlope = 40f
                };
                using var geometry = new NavigationMeshSourceGeometryData3D();
                NavigationServer3D.ParseSourceGeometryData(mesh, geometry, walk);
                NavigationServer3D.BakeFromSourceGeometryData(mesh, geometry);
                d.Walk = mesh;
                ship.RemoveChild(walk);
                walk.QueueFree();
            }
            ship.AddChild(new NavigationRegion3D { Name = "Navigation", NavigationLayers = DesertEnemyDirector.IndoorNavLayer, NavigationMesh = d.Walk });
            // the deck, solid where the crew walks (the rock's own deck is the same, but uneven at its edge)
            var deckFloor = new StaticBody3D { Name = "DeckFloor" };
            deckFloor.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = DeckFaces(d.Plan) } });
            ship.AddChild(deckFloor);
        }

        private static readonly Dictionary<Isle, Vector3[]> DeckFaceCache = new();

        /// <summary>The deck as a flat polygon half a metre inside the coast, with the hatch cut out of it.</summary>
        private static Vector3[] DeckFaces(Isle p)
        {
            if (DeckFaceCache.TryGetValue(p, out Vector3[] cached)) return cached;
            const int round = 48;
            var body = new DesertIslandGen.Body
            {
                x = new float[round + 1], y = new float[round + 1], z = new float[round + 1], r = new float[round + 1], g = new float[round + 1],
                b = new float[round + 1], a = new float[round + 1], tris = new int[round * 3], tipX = new float[0], tipY = new float[0], tipZ = new float[0]
            };
            for (int i = 0; i < round; i++)
            {
                float a = i * Mathf.Tau / round, c = MathF.Cos(a), s = MathF.Sin(a);
                float lo = 0f, hi = p.HalfX + p.HalfZ;
                for (int k = 0; k < 24; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (DesertSkyIslands.Inside(p, c * mid, s * mid) >= 0.5f) lo = mid; else hi = mid;
                }
                body.x[i + 1] = c * lo;
                body.z[i + 1] = s * lo;
                body.y[i + 1] = DesertIsland.DeckY;
                body.tris[i * 3] = 0;
                body.tris[i * 3 + 1] = i + 1;
                body.tris[i * 3 + 2] = (i + 1) % round + 1;
            }
            body.y[0] = DesertIsland.DeckY;
            body.lipFirst = body.underFirst = body.cragFirst = round;
            DesertIslandGen.Body cut = S.Pierce(body, -S.WellHalfX, S.WellZ0, S.WellHalfX, S.WellZ1);
            var faces = new Vector3[cut.tris.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                int v = cut.tris[i];
                faces[i] = new Vector3(cut.x[v], cut.y[v], cut.z[v]);
            }
            return DeckFaceCache[p] = faces;
        }

        private static StandardMaterial3D _caskWoodMat, _caskBandMat, _caskStripeMat;

        private ShipPowderCask BuildPowderCask(SkyShip ship, Vector3 localPos)
        {
            _caskWoodMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.14f, 0.09f), Roughness = 0.88f };
            _caskBandMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.14f, 0.16f), Metallic = 0.55f, Roughness = 0.55f };
            _caskStripeMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.54f, 0.11f, 0.07f), Roughness = 0.82f };
            var cask = new ShipPowderCask
            {
                Name = "PowderCask",
                Position = localPos,
                Ship = ship,
                OwnerSystem = this
            };
            cask.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.33f, BottomRadius = 0.35f, Height = 0.88f, RadialSegments = 12 },
                MaterialOverride = _caskWoodMat,
                Position = new Vector3(0f, 0.44f, 0f)
            });
            cask.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.352f, BottomRadius = 0.352f, Height = 0.22f, RadialSegments = 12 },
                MaterialOverride = _caskStripeMat,
                Position = new Vector3(0f, 0.44f, 0f)
            });
            foreach (float hy in new[] { 0.18f, 0.70f })
                cask.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.365f, BottomRadius = 0.365f, Height = 0.06f, RadialSegments = 12 },
                    MaterialOverride = _caskBandMat,
                    Position = new Vector3(0f, hy, 0f)
                });
            cask.AddChild(new CollisionShape3D
            {
                Shape = new CylinderShape3D { Radius = 0.38f, Height = 0.9f },
                Position = new Vector3(0f, 0.45f, 0f)
            });
            return cask;
        }

        /// <summary>Explosive powder cask on a pirate ship's gun deck or hold: shooting it blasts nearby crew and damages the hull.</summary>
        public sealed partial class ShipPowderCask : StaticBody3D, IShootable
        {
            public SkyShip Ship;
            public DesertSkyIslandSystem OwnerSystem;
            private bool _blown;

            public void OnShot(Vector3 at, float damage)
            {
                if (_blown) return;
                _blown = true;
                Vector3 center = GlobalPosition + Vector3.Up * 0.45f;
                ImpactFx.Of(this)?.Blast(center, 6.5f, new Color(1f, 0.48f, 0.14f));
                OwnerSystem?.Enemies?.OnPlaySound?.Invoke("blast", center, 1f, 0.72f);
                if (Ship != null && IsInstanceValid(Ship) && OwnerSystem != null)
                {
                    if (OwnerSystem.Enemies != null)
                    {
                        foreach (EnemyRig rig in OwnerSystem.CrewOf(Ship))
                        {
                            float d = rig.AimPoint.DistanceTo(center);
                            if (d <= 6.5f)
                                rig.TakeDamage(Mathf.Lerp(210f, 65f, d / 6.5f), false, rig.AimPoint, (rig.AimPoint - center).Normalized(), true);
                        }
                    }
                    OwnerSystem.HitShipHull(Ship, DesertShipBattle.BarrelHoldHullDamage, chainShot: false);
                }
                QueueFree();
            }
        }
    }
}
