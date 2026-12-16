#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

using ProcTheme = PryingEyes.Proc.Theme;
using ProcSide = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    /// <summary>
    /// Builds the places of the desert: each floor's shell with its outside (Scripts/Facades), room-by-room FBX furniture
    /// dressing, RareFinds tower relics/chests, free WallBuy weapon panels, and DungeonGate entries.
    /// </summary>
    public static class DesertSiteBuilder
    {
        /// <summary>The floor's own walkable mesh, from its walls and furniture, so whoever keeps it goes round through the
        /// doors (Unity bakes the buildings into its navigation too). On a layer of its own: the sand's mesh runs under the
        /// walls.</summary>
        public static void BakeUnitNavigation(Node3D unit)
        {
            var mesh = new NavigationMesh
            {
                GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders,
                CellSize = 0.25f,
                CellHeight = 0.25f,
                AgentRadius = 0.25f, // more would close the 1.2 m passages on the grid
                AgentHeight = 1.75f,
                AgentMaxClimb = 0.5f
            };
            using var geometry = new NavigationMeshSourceGeometryData3D();
            NavigationServer3D.ParseSourceGeometryData(mesh, geometry, unit);
            NavigationServer3D.BakeFromSourceGeometryData(mesh, geometry);
            unit.AddChild(new NavigationRegion3D { Name = "Navigation", NavigationLayers = DesertEnemyDirector.IndoorNavLayer, NavigationMesh = mesh });
        }

        /// <summary>A plan's doors and windows as the mesh builder wants them: metres, where the plan counts in tenths.</summary>
        public static List<WallOpening> WallOpeningsOf(Plan plan)
        {
            var openings = new List<WallOpening>(plan.openings.Count);
            foreach (var op in plan.openings)
                openings.Add(new WallOpening(op.alongX, op.line * 0.1f, op.Lo * 0.1f, op.Hi * 0.1f, op.sill, op.top, op.Gap, op.Pointed, op.RiseFactor));
            return openings;
        }

        public static Node3D BuildUnitShellGeometry(Site site, Plan plan, int unitIndex, int totalUnits, Node3D unitRoot)
        {
            var st = ShellKit.For(plan.theme, site.church, site.palette);

            // 1. Interior structural floor + walls, and the paving of the terraces (open to the sky: no shell of theirs)
            var roomBoxes = new List<RoomBox>(plan.rooms.Count);
            foreach (var room in plan.rooms)
            {
                if (room.Open) continue;
                roomBoxes.Add(RoomBoxFromPlan(room, DesertInteriors.Of(room, plan.theme, plan.catacombe)));
            }
            var openings = WallOpeningsOf(plan);
            unitRoot.AddChild(RoomPlanMeshBuilder.BuildFloor("Shell", 0f, roomBoxes, openings, st.Wall, st.Floor, st.Ceiling));
            BuildTerraces(plan, unitRoot);

            // 2. What is seen of it from outdoors: of a catacomb, only the floor at its mouth
            if (!site.IsCatacomb || unitIndex == site.entrance)
                BuildOutside(site, plan, unitIndex, unitRoot);

            // 3. Multi-story stairs & tower exterior east balcony
            if (site.IsStack)
            {
                var stairRoom = plan.rooms[0];
                bool hasUpper = unitIndex < totalUnits - 1;
                bool roofExit = site.IsTower && !hasUpper;
                // Every level, as Unity does (DesertStairs.Build): above the ground floor the stair room has no
                // floor, and this is what puts the entry landing back, on the top floor too.
                const float StairWall = Facades.FloorBuilder.TH;
                float ix0 = stairRoom.x0 * 0.1f + StairWall;
                float ix1 = stairRoom.x1 * 0.1f - StairWall;
                float iz0 = stairRoom.z0 * 0.1f + StairWall;
                float iz1 = stairRoom.z1 * 0.1f - StairWall;
                unitRoot.AddChild(StairMeshBuilder.CreateDoubleFlightInRoom(
                    "Stairs", 0f, ix0, ix1, iz0, iz1, StairWall,
                    stairRoom.noFloor, hasUpper, roofExit, PlanGen.LevelHeight, st.Stair));
                if (site.IsTower && unitIndex != site.entrance)
                    BuildTowerBalcony(unitRoot, plan.rooms[PlanGen.StackRooms - 1], Facades.FacadeKit.Tower(TowerLookOf(site)));
            }

            return unitRoot;
        }

        /// <summary>The floor with the roof: a house has only one, a tower's is at the top, a catacomb's at its mouth.</summary>
        public static bool TopFloor(Site site, int unit) =>
            !site.IsStack || (site.IsTower ? unit == site.LevelCount - 1 : unit == site.entrance);

        public static TowerLook TowerLookOf(Site site) =>
            TowerDress.LookFor(site.seed, site.church, site.theme == ProcTheme.Sanatorio, site.state == BuildingState.Ruin);

        /// <summary>Tells the facade drawing which place and floor it draws (Unity's FloorBuilder statics): a tower has its
        /// own stone or brick, and only walls that stand on the ground have sand drifted against them.</summary>
        public static void SetFacadeSite(Site site, int unit, bool drift)
        {
            Facades.FloorBuilder.FacadeTower = site.IsTower ? TowerLookOf(site) : null;
            Facades.FloorBuilder.FacadeLevel = unit;
            Facades.FloorBuilder.FacadeLevels = site.LevelCount;
            Facades.FloorBuilder.FacadeDrift = drift;
        }

        public static void ClearFacadeSite()
        {
            Facades.FloorBuilder.FacadeTower = null;
            Facades.FloorBuilder.FacadeDrift = false;
        }

        /// <summary>What of a floor is seen from outdoors, drawn as Unity draws it (Scripts/Facades): the outer faces of its
        /// walls, the facade (towers and theatres have their own), on the top floor the roofs, merlons and turrets, and what
        /// of all this stops a walker or can be stood on.</summary>
        private static void BuildOutside(Site site, Plan plan, int unit, Node3D unitRoot)
        {
            bool top = TopFloor(site, unit);
            SetFacadeSite(site, unit, !site.IsStack || unit == site.entrance);
            var drawing = new Facades.MeshBuilder();
            var roof = new Facades.MeshBuilder();
            var solids = new List<(Facades.Vector3 centre, Facades.Vector3 size)>();
            Material? tower = site.IsTower ? Facades.FacadeKit.Tower(TowerLookOf(site)).wall : null;
            Facades.FloorBuilder.Skins(plan, drawing, r => tower ?? (plan.theme == ProcTheme.Guardaroba
                ? Facades.FacadeKit.Kit("mur_pietra")
                : Facades.FacadeKit.For(plan.theme, r.church, site.palette).wall), solids);
            Facades.FloorBuilder.FacadeBuild(plan, 0f, site.palette, top, site.IsStack && top, false, true, drawing, null,
                0, int.MaxValue, site.IsTower && top, top ? roof : null);
            ClearFacadeSite();
            Facades.FloorBuilder.Glazing(plan, drawing, site.IsTower);
            drawing.Flush(unitRoot, "Facade");
            AddOutsideSolid(unitRoot, "FacadeSolid", solids, roof);
        }

        /// <summary>The paving of a floor's terraces.</summary>
        private static void BuildTerraces(Plan plan, Node3D unitRoot)
        {
            var slabs = new Facades.MeshBuilder();
            var solids = new List<(Facades.Vector3 centre, Facades.Vector3 size)>();
            foreach (var r in plan.rooms)
            {
                if (!r.Open || r.noFloor || r.IsLift) continue;
                var size = new Vector3(r.W * 0.1f, 0.16f, r.D * 0.1f);
                var centre = new Vector3(r.CenterX, -0.08f, r.CenterZ);
                slabs.Box(Facades.FacadeKit.Kit("pav_lastre"), centre, size);
                solids.Add((centre, size));
            }
            slabs.Flush(unitRoot, "Terraces");
            AddOutsideSolid(unitRoot, "TerracesSolid", solids, null);
        }

        /// <summary>The physics of something drawn outdoors: boxes (parapets, piers) and the roofs one can stand on.</summary>
        public static void AddOutsideSolid(Node3D parent, string name,
            List<(Facades.Vector3 centre, Facades.Vector3 size)> boxes, Facades.MeshBuilder? roof)
        {
            bool roofed = roof != null && !roof.Empty;
            if (boxes.Count == 0 && !roofed) return;
            var body = new StaticBody3D { Name = name };
            parent.AddChild(body);
            foreach (var (centre, size) in boxes)
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = centre });
            if (!roofed) return;
            // held until the end: a mesh nothing else holds can be collected while the engine still reads it
            using var mesh = roof!.ToMesh(name);
            var shape = mesh.CreateTrimeshShape();
            shape.BackfaceCollision = true;
            body.AddChild(new CollisionShape3D { Shape = shape });
        }

        /// <summary>The balcony on the east side of a tower's upper floor, where the grapple and the climbers get in (Unity's
        /// DesertTowerTraversal): the stone as the facade draws it, with its landing, parapet and corbels solid.</summary>
        public static void BuildTowerBalcony(Node3D floorRoot, Room room, Facades.FacadeStyle stone)
        {
            var balcony = new Node3D
            {
                Name = "TowerBalcony",
                Position = new Vector3(room.x1 * 0.1f + Facades.FloorBuilder.TH - 0.04f, 0f, PlanGen.TowerBalconyCenter(room) * 0.1f)
            };
            floorRoot.AddChild(balcony);
            Facades.FloorBuilder.TowerBalconyDress(balcony, stone);
            AddOutsideSolid(balcony, "BalconySolid", new List<(Facades.Vector3 centre, Facades.Vector3 size)>
            {
                (new Vector3(0.85f, -0.13f, 0f), new Vector3(1.78f, 0.26f, 2.42f)),   // the landing
                (new Vector3(1.65f, 0.45f, 0f), new Vector3(0.20f, 0.90f, 2.38f)),    // the outer parapet
                (new Vector3(1.65f, 0.94f, 0f), new Vector3(0.27f, 0.10f, 2.48f)),    // its coping
                (new Vector3(0.35f, -0.43f, -0.78f), new Vector3(0.80f, 0.38f, 0.27f)),
                (new Vector3(0.35f, -0.43f, 0.78f), new Vector3(0.80f, 0.38f, 0.27f))
            }, null);
        }

        public static RoomBox RoomBoxFromPlan(Room r, RoomSurfaces? surfaces = null)
        {
            // Ruined rooms are open to the sky (the cathedral nave until the vaults are built, collapsed halls), and the
            // walls of a crumbled one end in teeth.
            return new RoomBox(r.x0 * 0.1f, r.z0 * 0.1f, r.x1 * 0.1f, r.z1 * 0.1f, r.wallH, !r.noFloor, !r.noCeil && !r.ruined && !r.Open,
                Facades.FloorBuilder.BrokenTops(r), surfaces);
        }

        // what stands out in a room; everything else has its back to a wall
        private static readonly string[] OutInTheRoom = { "arr_tavolo", "arr_tavolo_acciaio", "arr_tavolino" };
        private static readonly ProcSide[] Sides = { ProcSide.S, ProcSide.N, ProcSide.W, ProcSide.E };
        private const float WallFace = Facades.FloorBuilder.TH + 0.02f;

        /// <summary>
        /// Dresses one room. A kind Unity composes gets its furniture, lamps and candles from <see cref="DesertRoomKits"/>;
        /// the others (the wardrobe wing, the cathedral's forecourt) a few pieces with their backs to a wall and tables out
        /// in the room. Nothing in a doorway or through another piece, and every piece is solid, so the floor's walkable
        /// mesh goes round it.
        /// </summary>
        /// <param name="underground">No daylight: the fill stays strong, so that what comes at the player can be seen.</param>
        /// <param name="keepClear">Ground, in the plan's metres, where something else will be put (a gate, an altar).</param>
        public static List<Node3D> DressRoomProps(Node3D roomParent, Plan plan, Room room, float yOffset, bool underground, params Rect2[] keepClear)
        {
            var spawned = new List<Node3D>();
            var inside = new Rect2(room.x0 * 0.1f, room.z0 * 0.1f, room.W * 0.1f, room.D * 0.1f).Grow(0.01f - WallFace);
            bool furnish = !room.noFloor && !room.noCeil && !room.Open && !room.IsLift && inside.Size.X > 1f && inside.Size.Y > 1f;
            DesertRoomLights.Add(roomParent, plan, room, yOffset, spawned, furnish && !underground && DesertRoomKits.Has(room.kind));
            if (!furnish) return spawned;

            // Unity's own seed for the room's furniture, so that a room is composed alike in both
            var rng = new Rng(room.seed != 0 ? room.seed : unchecked(plan.seed * 193 + room.id * 71 + room.variant * 13));
            if (DesertRoomKits.Dress(roomParent, plan, room, yOffset, rng, keepClear, spawned)) return spawned;

            var taken = new List<Rect2>(keepClear);
            foreach (var side in Sides)
                foreach (var o in plan.OpeningsOn(room, side))
                    if (o.sill < 0.5f) taken.Add(BeforeWall(room, side, o.center * 0.1f, o.width * 0.05f + 0.2f, 1.3f));

            string[] pool =
            {
                "res://assets/Models/Arredi/arr_tavolo.fbx",
                "res://assets/Models/Arredi/arr_sedia.fbx",
                "res://assets/Models/Arredi/arr_armadio.fbx",
                "res://assets/Models/Arredi/arr_scaffale.fbx"
            };

            int count = Math.Clamp((int)((room.W * 0.1f - 2f) * (room.D * 0.1f - 2f) / 14f), 1, 5);
            for (int i = 0; i < count; i++)
            {
                string path = pool[rng.Range(0, pool.Length)];
                Node3D prop = Furniture(path);
                Aabb own = AssetLoader.ModelBounds(prop);
                bool free = Array.IndexOf(OutInTheRoom, path.GetFile().GetBaseName()) >= 0;
                bool placed = false;
                for (int attempt = 0; attempt < 16 && !placed; attempt++)
                {
                    Vector3 at;
                    float yaw;
                    if (free)
                    {
                        yaw = rng.Range(0, 4) * (MathF.PI * 0.5f);
                        // a way round it on every side: none in a corridor
                        Rect2 middle = inside.Grow(-(MathF.Max(own.Size.X, own.Size.Z) * 0.5f + 1.1f));
                        if (middle.Size.X < 0f || middle.Size.Y < 0f) break;
                        at = new Vector3(rng.Range(middle.Position.X, middle.End.X), yOffset, rng.Range(middle.Position.Y, middle.End.Y));
                    }
                    else
                    {
                        var side = Sides[rng.Range(0, Sides.Length)];
                        bool alongX = Plan.AlongX(side);
                        float half = Math.Max(-own.Position.X, own.End.X);
                        // a way past it in a narrow room
                        if ((alongX ? room.D : room.W) * 0.1f - own.Size.Z < 1.5f) continue;
                        float corner = MathF.Max(room.cornerRadius, WallFace);
                        float lo = (alongX ? room.x0 : room.z0) * 0.1f + corner + half;
                        float hi = (alongX ? room.x1 : room.z1) * 0.1f - corner - half;
                        if (hi < lo) continue;
                        float c = rng.Range(lo, hi);
                        if (plan.OpeningsOn(room, side).Exists(o => o.sill < own.End.Y && MathF.Abs(c - o.center * 0.1f) < o.width * 0.05f + half))
                            continue;
                        Vector3 inward = side == ProcSide.S ? Vector3.Back : side == ProcSide.N ? Vector3.Forward
                            : side == ProcSide.W ? Vector3.Right : Vector3.Left;
                        float line = Plan.Line(room, side) * 0.1f;
                        // the models face -Z: their backs are at +Z
                        at = (alongX ? new Vector3(c, yOffset, line) : new Vector3(line, yOffset, c)) + inward * (WallFace + own.End.Z);
                        yaw = Mathf.Atan2(-inward.X, -inward.Z);
                    }
                    placed = TryStand(roomParent, prop, $"Prop_{room.id}_{i}", own, at, yaw, inside, 1.1f, taken, spawned);
                }
                if (!placed) prop.Free();
            }
            return spawned;
        }

        private static Node3D Furniture(string path) => DesertPirateProps.For(path) ?? AssetLoader.InstantiateOrFallback(path, () => new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.9f, 0.85f, 0.9f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.25f, 0.16f), Roughness = 0.85f }
        });

        /// <summary>The ground before a stretch of one of the room's walls.</summary>
        private static Rect2 BeforeWall(Room room, ProcSide side, float centre, float half, float depth) => side switch
        {
            ProcSide.S => new Rect2(centre - half, room.z0 * 0.1f, half * 2f, depth),
            ProcSide.N => new Rect2(centre - half, room.z1 * 0.1f - depth, half * 2f, depth),
            ProcSide.W => new Rect2(room.x0 * 0.1f, centre - half, depth, half * 2f),
            _ => new Rect2(room.x1 * 0.1f - depth, centre - half, depth, half * 2f)
        };

        /// <summary>Puts a piece down, solid, if its ground is inside the room and nobody's; false leaves it out. The next
        /// ones stay <paramref name="gap"/> metres from it: closer than that the walkable mesh could not pass between.</summary>
        private static bool TryStand(Node3D parent, Node3D prop, string name, Aabb own, Vector3 at, float yaw,
            Rect2 inside, float gap, List<Rect2> taken, List<Node3D> spawned)
        {
            var stand = new Transform3D(new Basis(Vector3.Up, yaw) * Basis.FromScale(Handedness.Mirror), at);
            Aabb box = stand * own;
            var ground = new Rect2(box.Position.X, box.Position.Z, box.Size.X, box.Size.Z);
            if (!inside.Encloses(ground)) return false;
            foreach (var t in taken)
                if (t.Intersects(ground)) return false;
            taken.Add(ground.Grow(gap));

            prop.Name = name;
            prop.Transform = stand;
            parent.AddChild(prop);
            // a body of its own: a mirrored node cannot carry one. Never so low that the walkable mesh climbs onto it.
            float height = MathF.Max(box.Size.Y, 0.55f);
            var solid = new StaticBody3D
            {
                Name = name + "_Solid",
                Position = new Vector3(ground.GetCenter().X, at.Y + height * 0.5f, ground.GetCenter().Y)
            };
            solid.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(ground.Size.X, height, ground.Size.Y) } });
            solid.SetMeta("ground", ground);
            parent.AddChild(solid);
            spawned.Add(prop);
            spawned.Add(solid);
            return true;
        }
    }
}
