using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Proc;
using Side = PryingEyes.Proc.Side;
using Theme = PryingEyes.Proc.Theme;

namespace DesertPrototype
{
    /// <summary>Unity's furnishing of a room (Scripts/Proc/RoomKits*.cs), kind by kind: what stands where, which lamps
    /// it has and which of them are out. Positions are in the plan's metres; the imported models face -Z where Unity's
    /// faced +Z. A piece goes only where its ground is free: doorways, the ways between them and what the caller keeps
    /// clear are taken first.</summary>
    internal static partial class DesertRoomKits
    {
        private static readonly Side[] Sides = { Side.S, Side.N, Side.W, Side.E };
        private static readonly Vector3 PlusX = new(1f, 0f, 0f), MinusX = new(-1f, 0f, 0f);
        private static readonly Vector3 PlusZ = new(0f, 0f, 1f), MinusZ = new(0f, 0f, -1f);
        private const float TH = Facades.FloorBuilder.TH;

        private sealed class Ctx
        {
            public Node3D Parent;
            public Plan Plan;
            public Room R;
            public Rng Rng;
            public float Floor, Ix0, Ix1, Iz0, Iz1;
            public Rect2[] Kept;                          // asked by the caller: nothing at all there
            public readonly List<Rect2> Taken = new();    // kept, doorways, ways and furniture
            public List<Node3D> Spawned;
            public int Shadows = ShadowedPerRoom;         // how many lamps of the room may still cast one
            public int Shafts = 0;                        // window light shafts placed on this floor
            public float W => Ix1 - Ix0;
            public float D => Iz1 - Iz0;
            public Vector3 Center => new((Ix0 + Ix1) * 0.5f, Floor, (Iz0 + Iz1) * 0.5f);
            public float Ceiling => Floor + R.wallH;
        }

        // a room seen from one of its walls: F runs away from it, R to the side
        private readonly struct Frame
        {
            public readonly Vector3 O, F, R;
            public readonly float Lf, Lr;
            public Frame(Vector3 o, Vector3 f, float lf, float lr) { O = o; F = f; R = Vector3.Up.Cross(f); Lf = lf; Lr = lr; }
            public Vector3 P(float f, float r, float y = 0f) => O + F * f + R * r + new Vector3(0f, y, 0f);
        }

        /// <summary>Furnishes the room as its kind asks, adding what it makes to <paramref name="spawned"/>; false for a
        /// kind that has no recipe here.</summary>
        public static bool Dress(Node3D parent, Plan plan, Room room, float floorY, Rng rng, Rect2[] keepClear, List<Node3D> spawned)
        {
            Action<Ctx> recipe = RecipeFor(room.kind);
            if (recipe == null) return false;
            var c = new Ctx
            {
                Parent = parent, Plan = plan, R = room, Rng = rng, Spawned = spawned, Floor = floorY, Kept = keepClear,
                Ix0 = room.x0 * 0.1f + TH, Ix1 = room.x1 * 0.1f - TH, Iz0 = room.z0 * 0.1f + TH, Iz1 = room.z1 * 0.1f - TH
            };
            c.Taken.AddRange(keepClear);
            ReserveOpenings(c);
            // (a corridor and a nave keep their own lane)
            if (room.kind is not (RoomKind.Corridoio or RoomKind.Navata)) ReserveWays(c);
            recipe(c);
            if (room.church) PortalCandles(c);
            return true;
        }

        /// <summary>Whether a room of this kind is furnished here, with lamps of its own.</summary>
        public static bool Has(RoomKind kind) => RecipeFor(kind) != null;

        private static Action<Ctx> RecipeFor(RoomKind kind) => kind switch
        {
            RoomKind.Atrio => Atrio,
            RoomKind.Rotonda => Rotonda,
            RoomKind.Galleria or RoomKind.Corridoio => Corridoio,
            RoomKind.GiardinoInverno => GiardinoInverno,
            RoomKind.Camera => c => Camera(c, false),
            RoomKind.Suite => c => Camera(c, true),
            RoomKind.Servizio => Servizio,
            RoomKind.Ristorante => Ristorante,
            RoomKind.Cucina => Cucina,
            RoomKind.SalaBallo => SalaBallo,
            RoomKind.Nartece => Nartece,
            RoomKind.Navata => Navata,
            RoomKind.Navatella => Navatella,
            RoomKind.Cappella => Cappella,
            RoomKind.Presbiterio => Presbiterio,
            RoomKind.Sacrestia => Sacrestia,
            RoomKind.Cripta => Cripta,
            RoomKind.Campanile => Campanile,
            RoomKind.Platea => Platea,
            RoomKind.Palco => Palco,
            RoomKind.Foyer => Foyer,
            RoomKind.Palcoscenico => Palcoscenico,
            RoomKind.Camerino => Camerino,
            RoomKind.Deposito => Deposito,
            RoomKind.Ridotto => Ridotto,
            RoomKind.Accettazione => Accettazione,
            RoomKind.Degenza => c => Degenza(c, false),
            RoomKind.Corsia => c => Degenza(c, true),
            RoomKind.Cella => Cella,
            RoomKind.Refettorio => Refettorio,
            RoomKind.SalaOperatoria => SalaOperatoria,
            RoomKind.Lavanderia => Lavanderia,
            RoomKind.Archivio => Archivio,
            RoomKind.Obitorio => Obitorio,
            RoomKind.SalaMedici => SalaMedici,
            _ => null
        };

        // ------------------------------------------------------------------ the room's walls and axes
        private static Vector3 Inward(Side s) => s == Side.S ? PlusZ : s == Side.N ? MinusZ : s == Side.W ? PlusX : MinusX;
        private static Side Ahead(Vector3 f) => f.Z > 0.5f ? Side.N : f.Z < -0.5f ? Side.S : f.X > 0.5f ? Side.E : Side.W;

        private static Frame MakeFrame(Ctx c, Vector3 fwd)
        {
            Vector3 o = fwd == PlusZ ? new Vector3(c.Ix0, c.Floor, c.Iz0)
                : fwd == PlusX ? new Vector3(c.Ix0, c.Floor, c.Iz1)
                : fwd == MinusZ ? new Vector3(c.Ix1, c.Floor, c.Iz1)
                : new Vector3(c.Ix1, c.Floor, c.Iz0);
            bool alongX = MathF.Abs(fwd.X) > 0.5f;
            return new Frame(o, fwd, alongX ? c.W : c.D, alongX ? c.D : c.W);
        }

        private static Vector3 LongAxis(Ctx c) => c.W >= c.D ? PlusX : PlusZ;

        private static IEnumerable<(Side side, Opening o)> Doors(Ctx c)
        {
            foreach (Side s in Sides)
                foreach (var o in c.Plan.OpeningsOn(c.R, s))
                    if (o.b >= 0 && !o.oneSided) yield return (s, o);
        }

        private static Room Other(Ctx c, Opening o) => c.Plan.rooms[o.a == c.R.id ? o.b : o.a];

        // the side with the main way in: the widest opening to another room, first those of the kinds asked
        private static Side MainSide(Ctx c, params RoomKind[] prefer)
        {
            Side best = Side.S;
            float widest = -1f;
            foreach (var (s, o) in Doors(c))
            {
                var other = Other(c, o);
                float w = o.width - (other.IsLift ? 100f : 0f);
                foreach (var kind in prefer) if (other.kind == kind) w += 1000f;
                if (w > widest) { widest = w; best = s; }
            }
            return best;
        }

        private static bool FarWallBlind(Ctx c, Vector3 fwd)
        {
            foreach (var o in c.Plan.OpeningsOn(c.R, Ahead(fwd))) if (o.b >= 0 && !o.oneSided) return false;
            return true;
        }

        // the way in of a room with an altar against the far wall: in a grid plan, one whose opposite wall has no door
        private static Side AltarEntrance(Ctx c)
        {
            Side main = MainSide(c);
            if (!c.Plan.grid) return main;
            Side best = main;
            float score = float.MinValue;
            foreach (Side s in Sides)
            {
                if (!FarWallBlind(c, Inward(s))) continue;
                float widest = 0f;
                foreach (var o in c.Plan.OpeningsOn(c.R, s)) if (o.b >= 0 && !o.oneSided) widest = MathF.Max(widest, o.width);
                float v = (s == main ? 2000f : 0f) + (widest > 0f ? 1000f + widest : 0f);
                if (v > score) { score = v; best = s; }
            }
            return best;
        }

        // from the door of the church towards its altar
        private static Vector3 ChurchAxis(Ctx c)
        {
            var r = c.R;
            if (c.Plan.grid)
            {
                if (r.kind == RoomKind.Presbiterio) return Inward(AltarEntrance(c));
                Room altar = null;
                float nearest = float.MaxValue;
                foreach (var q in c.Plan.rooms)
                {
                    if (q.kind != RoomKind.Presbiterio || q == r) continue;
                    float d = new Vector2(q.CenterX - r.CenterX, q.CenterZ - r.CenterZ).LengthSquared();
                    if (d < nearest) { nearest = d; altar = q; }
                }
                Vector3 to = altar != null ? new Vector3(altar.CenterX - r.CenterX, 0f, altar.CenterZ - r.CenterZ) : PlusX;
                bool longX = r.W > r.D + 25 || (Math.Abs(r.W - r.D) <= 25 && MathF.Abs(to.X) >= MathF.Abs(to.Z));
                if (r.D > r.W + 25) longX = false;
                return longX ? (to.X >= 0f ? PlusX : MinusX) : (to.Z >= 0f ? PlusZ : MinusZ);
            }
            var pres = c.Plan.FindIn(RoomKind.Presbiterio, r.unit);
            var nar = c.Plan.FindIn(RoomKind.Nartece, r.unit);
            if (pres == null || nar == null) return PlusX;
            var way = new Vector3(pres.CenterX - nar.CenterX, 0f, pres.CenterZ - nar.CenterZ);
            if (MathF.Abs(way.X) >= MathF.Abs(way.Z)) return way.X >= 0f ? PlusX : MinusX;
            return way.Z >= 0f ? PlusZ : MinusZ;
        }

        // ------------------------------------------------------------------ who stands where
        private static Vector3 WallPoint(Ctx c, Side s, float t) => s switch
        {
            Side.S => new Vector3(t, c.Floor, c.Iz0),
            Side.N => new Vector3(t, c.Floor, c.Iz1),
            Side.W => new Vector3(c.Ix0, c.Floor, t),
            _ => new Vector3(c.Ix1, c.Floor, t)
        };

        private static Rect2 Between(Vector3 p, Vector3 q) =>
            new(MathF.Min(p.X, q.X), MathF.Min(p.Z, q.Z), MathF.Abs(p.X - q.X), MathF.Abs(p.Z - q.Z));

        private static Rect2 Around(Vector3 at, float w, float d) => new(at.X - w * 0.5f, at.Z - d * 0.5f, w, d);

        private static void ReserveOpenings(Ctx c)
        {
            foreach (Side s in Sides)
                foreach (var o in c.Plan.OpeningsOn(c.R, s))
                {
                    if (o.b < 0 && o.sill > 0.5f) continue;     // a window takes no ground
                    float w = o.width * 0.1f + 0.7f, depth = o.style == OpenStyle.Arcata ? 1.1f : 1.7f;
                    Vector3 inward = Inward(s);
                    Vector3 mid = WallPoint(c, s, o.center * 0.1f) + inward * (depth * 0.5f);
                    c.Taken.Add(MathF.Abs(inward.Z) > 0.5f ? Around(mid, w, depth) : Around(mid, depth, w));
                }
        }

        // with more than one door, a way from each to the middle, so that nothing closes a pocket round a door
        private static void ReserveWays(Ctx c)
        {
            var fronts = new List<Vector3>();
            foreach (var (s, o) in Doors(c)) fronts.Add(WallPoint(c, s, o.center * 0.1f) + Inward(s));
            if (fronts.Count < 2) return;
            Vector3 mid = c.Center;
            const float w = 1.6f;
            c.Taken.Add(Around(mid, w, w));
            foreach (var f in fronts)
            {
                c.Taken.Add(new Rect2(MathF.Min(f.X, mid.X) - w * 0.5f, f.Z - w * 0.5f, MathF.Abs(f.X - mid.X) + w, w));
                c.Taken.Add(new Rect2(mid.X - w * 0.5f, MathF.Min(f.Z, mid.Z) - w * 0.5f, w, MathF.Abs(f.Z - mid.Z) + w));
            }
        }

        // the ground under a piece of w by d whose front looks along 'face', turned by 'jitter' degrees more
        private static Rect2 Footprint(Vector3 pos, float w, float d, Vector3 face, float jitter)
        {
            float yaw = MathF.Atan2(face.X, face.Z) + Mathf.DegToRad(jitter);
            float s = MathF.Abs(MathF.Sin(yaw)), co = MathF.Abs(MathF.Cos(yaw));
            return Around(pos, w * co + d * s, w * s + d * co);
        }

        private static bool Fits(Ctx c, Rect2 ground, float margin = 0.04f)
        {
            if (ground.Position.X - margin < c.Ix0 - 0.02f || ground.End.X + margin > c.Ix1 + 0.02f
                || ground.Position.Y - margin < c.Iz0 - 0.02f || ground.End.Y + margin > c.Iz1 + 0.02f) return false;
            var grown = ground.Grow(margin);
            foreach (var t in c.Taken)
                if (t.Intersects(grown)) return false;
            return true;
        }

        private static bool FitsShape(Room room, Rect2 g) =>
            room.Contains(g.Position.X, g.Position.Y, TH) && room.Contains(g.End.X, g.Position.Y, TH)
            && room.Contains(g.Position.X, g.End.Y, TH) && room.Contains(g.End.X, g.End.Y, TH);

        // ------------------------------------------------------------------ furniture
        // PropDefs of Unity: width, height, depth, and whether it stops a walker
        private static (float w, float h, float d, bool solid) Size(string name) => name switch
        {
            "arr_divano" => (2.48f, 0.9f, 1.02f, true),
            "arr_poltrona" => (1.08f, 0.88f, 0.95f, true),
            "arr_tavolino" => (1.4f, 0.48f, 0.72f, true),
            "arr_banco" => (4.04f, 1.2f, 1.48f, true),
            "arr_chiavi" => (5.1f, 2.8f, 0.5f, true),
            "arr_carrello" => (1.1f, 1.6f, 0.7f, true),
            "arr_lampada" => (0.42f, 1.45f, 0.42f, true),
            "arr_orologio" => (0.6f, 2.6f, 0.38f, true),
            "arr_palma" => (0.66f, 0.55f, 0.66f, true),
            "arr_letto" => (1.75f, 1.05f, 2.15f, true),
            "arr_comodino" => (0.5f, 0.55f, 0.42f, true),
            "arr_armadio" => (1.3f, 2.2f, 0.62f, true),
            "arr_scrivania" => (1.25f, 0.76f, 0.62f, true),
            "arr_sedia" => (0.5f, 0.92f, 0.5f, true),
            "arr_tavolo" => (0.95f, 0.76f, 0.95f, true),
            "arr_pianoforte" => (1.6f, 1.05f, 2.2f, true),
            "arr_vasca" => (0.8f, 0.62f, 1.75f, true),
            "arr_fornello" => (1.7f, 2.2f, 0.85f, true),
            "arr_tavolo_acciaio" => (1.9f, 0.9f, 0.8f, true),
            "arr_scaffale" => (1.2f, 1.9f, 0.45f, true),
            "chi_panca" => (2.6f, 0.95f, 0.9f, true),
            "chi_altare" => (2.4f, 1.05f, 1.0f, true),
            "chi_pala" => (3.4f, 3.4f, 0.45f, true),
            "chi_candelabro" => (0.6f, 1.9f, 0.6f, true),
            "chi_ceri" => (0.9f, 1.25f, 0.45f, true),
            "chi_confessionale" => (2.5f, 2.7f, 1.15f, true),
            "chi_pulpito" => (1.3f, 3.4f, 1.3f, true),
            "chi_fonte" => (0.9f, 1.1f, 0.9f, true),
            "chi_statua" => (0.8f, 2.5f, 0.8f, true),
            "chi_organo" => (3.6f, 5.5f, 1.3f, true),
            "chi_sarcofago" => (2.3f, 1.0f, 1.0f, true),
            "chi_lampadario" => (1.5f, 1.6f, 1.5f, false),
            "chi_stallo" => (2.8f, 2.3f, 0.9f, true),
            "chi_inginocchiatoio" => (0.6f, 0.95f, 0.5f, true),
            "chi_occhio" => (1.2f, 1.2f, 0.12f, false),
            "tea_fila" or "tea_fila_b" or "tea_fila_c" => (2.4f, 0.95f, 0.75f, true),
            "tea_toeletta" => (1.25f, 1.8f, 0.5f, true),
            "tea_manichino" => (0.55f, 1.75f, 0.55f, true),
            "tea_faro" => (0.9f, 1.95f, 0.9f, true),
            "san_letto" => (1.0f, 1.07f, 2.05f, true),
            "san_carrello" => (0.8f, 0.95f, 0.55f, true),
            "san_flebo" => (0.5f, 2.05f, 0.5f, true),
            "san_sedia_ruote" => (0.72f, 0.95f, 1.0f, true),
            "san_scialitica" => (0.8f, 1.1f, 0.8f, false),
            "san_paravento" => (1.3f, 1.7f, 0.45f, true),
            _ => (1f, 1f, 1f, true)
        };

        private static bool IsKept(Ctx c, Rect2 ground)
        {
            foreach (var k in c.Kept)
                if (k.Intersects(ground)) return true;
            return false;
        }

        private static Node3D Model(string name)
        {
            string folder = name.StartsWith("chi_", StringComparison.Ordinal) ? "Chiesa" : "Arredi";
            string path = $"res://assets/Models/{folder}/{name}.fbx";
            var (w, h, d, _) = Size(name);
            return DesertPirateProps.For(path) ?? AssetLoader.InstantiateOrFallback(path, () =>
            {
                var root = new Node3D();
                root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(w, h, d) }, Position = new Vector3(0f, h * 0.5f, 0f), MaterialOverride = Wood });
                return root;
            });
        }

        /// <summary>A piece with its front towards <paramref name="face"/>, solid as its kind is; null when there is no
        /// room for it. <paramref name="sx"/> narrows it to what a space allows; without <paramref name="check"/> it is
        /// put there whatever is already there.</summary>
        private static Node3D Prop(Ctx c, string name, Vector3 pos, Vector3 face, float sx = 1f, bool check = true, float lift = 0f, float jitter = 0f)
        {
            var (w, h, d, solid) = Size(name);
            Rect2 ground = Footprint(pos, w * sx, d, face, jitter);
            if (c.R.cornerRadius > 0f && !FitsShape(c.R, ground)) return null;
            if (check && !Fits(c, ground)) return null;
            // what the caller keeps clear stays clear, whatever the recipe says
            if (!check && solid && IsKept(c, ground)) return null;

            float yaw = MathF.Atan2(-face.X, -face.Z) + Mathf.DegToRad(jitter);
            var model = Model(name);
            model.Name = name;
            model.Transform = new Transform3D(new Basis(Vector3.Up, yaw) * Basis.FromScale(new Vector3(-sx, 1f, 1f)), pos + new Vector3(0f, lift, 0f));
            Add(c, model);
            if (solid)
            {
                // a body of its own: a mirrored node cannot carry one. Never so low that the walkable mesh climbs onto it.
                float height = MathF.Max(h, 0.55f);
                // a pirate piece may stand much lower than the church's it replaces: its solid is as high as what is seen
                if (PryingEyes.Edition.Pirate && name.StartsWith("chi_", StringComparison.Ordinal))
                    height = MathF.Max(DesertPirateProps.Bounds(model).End.Y, 0.55f);
                var body = new StaticBody3D { Name = name + "_Solid", Position = pos + new Vector3(0f, lift + height * 0.5f, 0f), Rotation = new Vector3(0f, yaw, 0f) };
                if (name == "arr_banco") body.Position += face * 0.08f;
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(w * sx, height, d) } });
                body.SetMeta("ground", ground);
                Add(c, body);
            }
            if (check) c.Taken.Add(ground);
            return model;
        }

        private static void Add(Ctx c, Node3D node)
        {
            c.Parent.AddChild(node, true);
            c.Spawned.Add(node);
        }

        // a row of pieces from 'start' in steps of 'step'
        private static void Row(Ctx c, string name, Vector3 start, Vector3 step, int n, Vector3 face, double skip = 0.0)
        {
            for (int i = 0; i < n; i++)
            {
                if (skip > 0.0 && c.Rng.Chance(skip)) continue;
                Prop(c, name, start + step * i, face);
            }
        }

        // against a long wall of a corridor, in the band between the wall and its lane
        private static bool HugWallAny(Ctx c, Frame fr, string name, float jitter = 0f, int tries = 8)
        {
            var (w, _, d, _) = Size(name);
            for (int i = 0; i < tries; i++)
            {
                float f = fr.Lf * c.Rng.Range(0.1f, 0.9f);
                bool far = c.Rng.Chance(0.5);
                float j = jitter > 0f ? c.Rng.Range(-jitter, jitter) : 0f;
                float half = (w * MathF.Abs(MathF.Sin(Mathf.DegToRad(j))) + d * MathF.Cos(Mathf.DegToRad(j))) * 0.5f + 0.045f;
                if (Prop(c, name, fr.P(f, far ? fr.Lr - half : half), far ? -fr.R : fr.R, 1f, true, 0f, j) != null) return true;
            }
            return false;
        }

        private static Vector3 Turned(Vector3 dir, float degrees) => dir.Rotated(Vector3.Up, Mathf.DegToRad(degrees));
    }
}
