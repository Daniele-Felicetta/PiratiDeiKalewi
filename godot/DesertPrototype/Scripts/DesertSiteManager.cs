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
    /// <summary>Someone who keeps a floor of a place (Unity's Guard): where they rest, the room they keep to, the house
    /// itself, how tough they are; a lord also has a title, a branch and the mark that remembers its fall.</summary>
    public readonly record struct SiteGuard(string Kind, Vector3 Position, Vector2 HomeMin, Vector2 HomeMax, Rect2 House,
        float HpMul, float SpeedMul, string? LordTitle = null, int Branch = -1, long Memory = 0, float LordHealth = 0f);

    public sealed class SiteRuntime
    {
        public readonly Site Site;
        public Node3D? Root;
        public readonly Node3D?[] UnitRoots;
        public readonly bool[] Want;
        private readonly Dictionary<int, List<Node3D>>[] _roomProps;
        private readonly List<Node3D>[] _loot;
        private readonly bool[] _populated;   // the fixtures: a weapon on a wall, a chest, the gate
        private readonly bool[] _inhabited;   // who and what is about: guards and things to pick up
        private readonly ulong[] _furnishedAt;
        private DesertSiteManager? _host;

        public float Dist { get; set; }
        public float HorizonDist { get; set; }
        public bool DressedAny { get; private set; }
        public int Units => Site.IsStack ? Site.LevelCount : 1;

        public bool ShellComplete
        {
            get
            {
                if (Site.IsCatacomb) return UnitRoots[Site.entrance] != null;
                for (int u = 0; u < Units; u++)
                    if (UnitRoots[u] == null) return false;
                return true;
            }
        }

        public Plan PlanOf(int u) => Site.IsStack ? Site.levels[u] : Site.plan;
        public float YOf(int u) => Site.IsStack ? Site.LevelY(u) : Site.padY;

        public SiteRuntime(Site site)
        {
            Site = site;
            int n = Units;
            UnitRoots = new Node3D?[n];
            Want = new bool[n];
            _roomProps = new Dictionary<int, List<Node3D>>[n];
            _loot = new List<Node3D>[n];
            _populated = new bool[n];
            _inhabited = new bool[n];
            _furnishedAt = new ulong[n];
            for (int i = 0; i < n; i++)
            {
                _roomProps[i] = new Dictionary<int, List<Node3D>>();
                _loot[i] = new List<Node3D>();
            }
        }

        public void UpdateWant(Vector3 primary, IReadOnlyList<Vector3>? others, float dressIn, float dressOut)
        {
            for (int u = 0; u < Units; u++) Want[u] = false;
            float limit = DressedAny ? dressOut : dressIn;
            WantFor(primary, FootDist(Site, primary), limit);
            if (others != null)
            {
                for (int i = 0; i < others.Count; i++)
                    WantFor(others[i], FootDist(Site, others[i]), limit);
            }
        }

        public bool Step(Vector3 primary, DesertSiteManager host)
        {
            _host = host;
            int prefer = PreferredUnit(primary, FootDist(Site, primary));
            int best = -1;
            for (int u = 0; u < Units; u++)
            {
                if (UnitRoots[u] == null && (best < 0 || Math.Abs(u - prefer) < Math.Abs(best - prefer)))
                    best = u;
            }

            if (best >= 0)
            {
                BuildShell(best, host);
                return true;
            }

            for (int k = 0; k < Units; k++)
            {
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    int u = prefer + sgn * k;
                    if (k == 0 && sgn == 1) continue;
                    if (u < 0 || u >= Units) continue;

                    if (Want[u])
                    {
                        if (DressNext(u)) return true;
                        if (!_populated[u]) { Populate(u); return true; }
                        // the furniture has to be in the physics space before anyone is placed among it
                        if (!_inhabited[u] && Engine.GetPhysicsFrames() > _furnishedAt[u] + 1) { Inhabit(u); return true; }
                    }
                    else if (_roomProps[u].Count > 0 || _populated[u])
                    {
                        Undress(u);
                        return true;
                    }
                }
            }
            return false;
        }

        private void BuildShell(int u, Node3D host)
        {
            if (Root == null)
            {
                Root = new Node3D { Name = $"Luogo_{Site.cx}_{Site.cz}_{Site.kind}" };
                host.AddChild(Root);
            }
            var plan = PlanOf(u);
            var unit = new Node3D
            {
                Name = $"Unit_{u}",
                Position = new Vector3(0f, YOf(u), 0f)
            };
            Root.AddChild(unit);
            DesertSiteBuilder.BuildUnitShellGeometry(Site, plan, u, Units, unit);
            UnitRoots[u] = unit;
        }

        private bool DressNext(int u)
        {
            var unitRoot = UnitRoots[u];
            if (unitRoot == null) return false;
            var plan = PlanOf(u);
            Room? next = null;
            foreach (var r in plan.rooms)
            {
                if (!r.noFloor && !r.noCeil && !r.Open && !r.IsLift && !_roomProps[u].ContainsKey(r.id))
                {
                    next = r;
                    break;
                }
            }
            if (next == null) return false;

            // the way down goes in the middle of its hall's south wall (PlaceGate), after the furniture
            var gate = Site.IsDungeon && u == Site.entrance && GateRoom(plan) == next
                ? new[] { new Rect2(next.CenterX - 2.2f, next.z0 * 0.1f, 4.4f, 2.4f) }
                : Array.Empty<Rect2>();
            _roomProps[u][next.id] = DesertSiteBuilder.DressRoomProps(unitRoot, plan, next, 0f, Site.IsCatacomb, gate);
            DressedAny = true;
            return true;
        }

        private List<Room> RoomsOf(Plan plan)
        {
            var rooms = new List<Room>();
            foreach (var r in plan.rooms)
                if (!r.noFloor && !r.noCeil && !r.Open && !r.IsLift) rooms.Add(r);
            return rooms;
        }

        private Room? HallOf(Plan plan) => Site.IsStack && plan.rooms.Count > 1 ? plan.rooms[1] : null;

        /// <summary>The first half of Unity's PlaceLoot, once per dressing: the floor's walkable mesh, a weapon on a wall,
        /// the great chests and the way down.</summary>
        private void Populate(int u)
        {
            _populated[u] = true;
            _furnishedAt[u] = Engine.GetPhysicsFrames();
            var unitRoot = UnitRoots[u];
            if (unitRoot == null) return;
            if (!unitRoot.HasNode("Navigation")) DesertSiteBuilder.BakeUnitNavigation(unitRoot);
            var plan = PlanOf(u);
            var rng = new Rng(Site.seed * 31 + u * 131 + 17);
            var rooms = RoomsOf(plan);
            if (rooms.Count == 0) return;
            bool bossUnit = Site.IsStack && u == Site.boss;

            double wChance = Site.IsStack ? (bossUnit ? 1.0 : Site.IsCatacomb ? 0.22 : 0.16) : 0.45;
            if (rng.Chance(wChance))
            {
                int grade = bossUnit ? 2 : 1;
                var pool = new List<Production.Weapons.WeaponDef>();
                foreach (var w in DesertCatalog.WeaponDefinitions)
                {
                    if (w.id != "p9_pieta" && !w.cityOnly && w.grade <= grade) pool.Add(w);
                }
                if (pool.Count > 0)
                {
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        var room = rooms[rng.Range(0, rooms.Count)];
                        if (!TryWallSpot(plan, room, rng, out Vector3 localPos, out Basis rot)) continue;
                        // not behind a piece of furniture
                        if (_roomProps[u].TryGetValue(room.id, out var pieces) && pieces.Exists(n => n.HasMeta("ground")
                            && n.GetMeta("ground").AsRect2().Grow(0.6f).HasPoint(new Vector2(localPos.X, localPos.Z)))) continue;
                        var def = pool[rng.Range(0, pool.Count)];
                        var wb = WallBuyPanelNode.Place(unitRoot, def.id, 0, localPos, rot, GradeColor(def.grade), true);
                        _loot[u].Add(wb);
                        break;
                    }
                }
            }

            if (Site.IsTower)
                RareChest(u, unitRoot, HallOf(plan));

            if (Site.IsDungeon && u == Site.entrance)
                PlaceGate(u, unitRoot, plan, rng);
        }

        /// <summary>The second half, on every visit: things lying about, the guards and, on one floor of the great places,
        /// their lord.</summary>
        private void Inhabit(int u)
        {
            _inhabited[u] = true;
            if (UnitRoots[u] == null) return;
            var plan = PlanOf(u);
            var rooms = RoomsOf(plan);
            if (rooms.Count == 0) return;
            float danger = DesertMode.Danger(Site.x, Site.z);
            Room? lordHall = Site.IsStack && u == Site.boss ? HallOf(plan) : null;
            var unit = (DesertSiteManager.Key(Site), u);

            Supplies(unit, rooms, lordHall, u, danger);
            if (Site.IsTower)
                RareRelic(u, plan, danger);
            _host?.OnGuards?.Invoke(unit, Guards(u, plan, rooms, lordHall, danger));
        }

        public void Reinhabit() => Array.Clear(_inhabited);

        // points, ammunition, medikits and essence (Unity's KindWeights)
        private static readonly double[] SupplyWeights = { 36, 26, 16, 22 };

        /// <summary>Not inside the furniture or a wall.</summary>
        private bool Free(int u, Vector3 at)
        {
            var space = UnitRoots[u]!.GetWorld3D()?.DirectSpaceState;
            if (space == null) return true;
            using var ball = new SphereShape3D { Radius = 0.4f };
            using var query = new PhysicsShapeQueryParameters3D { Shape = ball, Transform = new Transform3D(Basis.Identity, at) };
            return space.IntersectShape(query, 1).Count == 0;
        }

        private void Supplies((long, int) unit, List<Room> rooms, Room? lordHall, int u, float danger)
        {
            var rng = new Rng(Site.seed * 61 + u * 307 + 11);
            int n = Site.IsStack ? 3 + (lordHall != null ? 3 : 0) : Math.Clamp((int)MathF.Round(rooms.Count * 0.55f), 2, 9);
            for (int i = 0; i < n; i++)
            {
                var room = lordHall != null && i < 3 ? lordHall : rooms[rng.Range(0, rooms.Count)];
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    var at = new Vector3(rng.Range(room.x0 * 0.1f + 1.2f, room.x1 * 0.1f - 1.2f), YOf(u) + 0.05f,
                        rng.Range(room.z0 * 0.1f + 1.2f, room.z1 * 0.1f - 1.2f));
                    if (!Free(u, at + Vector3.Up * 0.55f)) continue;
                    var kind = rng.Weighted(SupplyWeights) switch
                    {
                        0 => PickupVisualKind.Points, 1 => PickupVisualKind.Ammo, 2 => PickupVisualKind.Medikit, _ => PickupVisualKind.Essence
                    };
                    int amount = kind == PickupVisualKind.Points ? (int)MathF.Round(rng.Range(40f, 110f) * danger / 10f) * 10
                        : kind == PickupVisualKind.Medikit ? 50 : kind == PickupVisualKind.Essence ? 30 : 0;
                    _host?.OnSupply?.Invoke(unit, kind, at, amount, DesertMode.Pack(Site, u, i));
                    break;
                }
            }
        }

        private List<SiteGuard> Guards(int u, Plan plan, List<Room> rooms, Room? lordHall, float danger)
        {
            // a new watch on every visit, as in Unity
            var rng = new Rng(Site.seed * 17 + u * 7919 + (int)(Time.GetTicksMsec() / 100));
            int n = Site.IsStack ? 3 + (int)MathF.Round(danger) + (lordHall != null ? 1 : 0)
                : Math.Clamp((int)MathF.Round(rooms.Count * 0.4f * MathF.Sqrt(danger)), 1, 9);
            if (Site.IsDungeon) n = Math.Max(1, n / 2);   // the fight is behind the gate: the house over it keeps half the watch
            float hp = 0.85f + 0.30f * danger, speed = 1f + 0.06f * (danger - 1f);

            Rect2 house = default;
            foreach (var r in plan.rooms)
            {
                var rect = new Rect2(r.x0 * 0.1f, r.z0 * 0.1f, r.W * 0.1f, r.D * 0.1f);
                house = house.HasArea() ? house.Merge(rect) : rect;
            }

            SiteGuard Post(Room room, bool middle, string kind)
            {
                float x0 = room.x0 * 0.1f + 1f, x1 = room.x1 * 0.1f - 1f, z0 = room.z0 * 0.1f + 1f, z1 = room.z1 * 0.1f - 1f;
                var at = new Vector3((x0 + x1) * 0.5f, YOf(u) + 0.1f, (z0 + z1) * 0.5f);
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    var spot = middle && attempt == 0 ? at : new Vector3(rng.Range(x0, x1), at.Y, rng.Range(z0, z1));
                    if (!Free(u, spot + Vector3.Up * 0.8f)) continue;
                    at = spot;
                    break;
                }
                return new SiteGuard(kind, at, new Vector2(x0, z0), new Vector2(x1, z1), house, hp, speed);
            }

            var list = new List<SiteGuard>(n + 1);
            for (int i = 0; i < n; i++)
            {
                var room = rooms[rng.Range(0, rooms.Count)];
                list.Add(Post(room, false, DesertBestiary.PickDesert(rng, Site.theme, danger)));
            }

            long mark = DesertMode.Pack(Site, u, 0);
            if (lordHall != null && !DesertMode.BossesDown.Contains(mark))
            {
                int branch = DesertEnemyDirector.BranchOf(Site);
                var def = Rami.Tutti[branch];
                list.Add(Post(lordHall, true, def.bossTipo ?? "Cardinale") with
                {
                    LordTitle = def.bossTitolo, Branch = branch, Memory = mark,
                    LordHealth = (3200f + 700f * (danger - 1f)) * (1f + 0.25f * branch)
                });
            }
            return list;
        }

        private void RareRelic(int u, Plan plan, float danger)
        {
            int n = Site.LevelCount;
            var rng = new Rng(Site.seed * 53 + u * 977 + 29);
            float y = YOf(u);

            if (u >= 2 && u < n - 1 && (u - 2) % 3 == 0)
            {
                long mem = DesertMode.Pack(Site, u, 100);
                if (!DesertMode.Taken.Contains(mem))
                {
                    var rooms = new List<Room>();
                    foreach (var r in plan.rooms)
                        if (!r.noFloor && !r.noCeil && r != plan.rooms[0]) rooms.Add(r);
                    if (rooms.Count > 0)
                    {
                        string[] rare = { Risorse.Brace, Risorse.Cuori, Risorse.Sangue };
                        string what = rare[rng.Range(0, rare.Length)];
                        int amount = 1 + (rng.Chance(0.5) ? 1 : 0) + (danger >= 2.5f ? 1 : 0);
                        var room = rooms[rng.Range(0, rooms.Count)];
                        Vector3 worldPos = new Vector3(
                            rng.Range(room.x0 * 0.1f + 1.4f, room.x1 * 0.1f - 1.4f),
                            y + 0.35f,
                            rng.Range(room.z0 * 0.1f + 1.4f, room.z1 * 0.1f - 1.4f));
                        _host?.OnRelicSpawn?.Invoke((DesertSiteManager.Key(Site), u), what, worldPos, amount, mem);
                    }
                }
            }
        }

        private void RareChest(int u, Node3D unitRoot, Room? hall)
        {
            int n = Site.LevelCount;
            var rng = new Rng(Site.seed * 53 + u * 977 + 31);

            int grade = u == n - 1 ? 4 : (n >= 9 && u == n / 2) ? 3 : 0;
            if (grade > 0 && hall != null)
            {
                long mem = DesertMode.Pack(Site, u, 300);
                if (!DesertMode.Taken.Contains(mem))
                {
                    float x0 = hall.x0 * 0.1f + 3f, x1 = hall.x1 * 0.1f - 3f;
                    float z0 = hall.z0 * 0.1f + 3f, z1 = hall.z1 * 0.1f - 3f;
                    if (x1 > x0 && z1 > z0)
                    {
                        Vector3 localPos = new Vector3(rng.Range(x0, x1), 0.02f, rng.Range(z0, z1));
                        var chest = ScrignoChestNode.Build(unitRoot, localPos, rng.Range(0, 4) * 90f, 0, grade, true);
                        chest.OnSpent = () => DesertMode.Taken.Add(mem);
                        _loot[u].Add(chest);
                    }
                }
            }
        }

        /// <summary>The floor's biggest hall: the way down is against its south wall.</summary>
        private static Room? GateRoom(Plan plan)
        {
            var cands = new List<Room>();
            foreach (var r in plan.rooms)
                if (!r.noFloor && !r.noCeil && !r.IsLift && r.kind != RoomKind.Corridoio && r.wallH >= 2.8f) cands.Add(r);
            cands.Sort((a, b) => ((b.x1 - b.x0) * (b.z1 - b.z0)).CompareTo((a.x1 - a.x0) * (a.z1 - a.z0)));
            return cands.Count > 0 ? cands[0] : null;
        }

        private void PlaceGate(int u, Node3D unitRoot, Plan plan, Rng rng)
        {
            var big = GateRoom(plan);
            if (big == null) return;
            Vector3 localPos = new Vector3(big.CenterX, 0f, big.z0 * 0.1f + 0.30f);
            float wallH = big.wallH;
            var gate = DungeonGateNode.Build(unitRoot, Site, localPos, Vector3.Back, wallH, YOf(u));
            gate.AddToGroup(DungeonGateNode.Group);
            _loot[u].Add(gate);
        }

        private void Empty(int u)
        {
            if (_inhabited[u]) _host?.OnEmptied?.Invoke((DesertSiteManager.Key(Site), u));
            _inhabited[u] = false;
        }

        private void Undress(int u)
        {
            Empty(u);
            foreach (var list in _roomProps[u].Values)
                foreach (var n in list)
                    if (GodotObject.IsInstanceValid(n)) n.QueueFree();
            _roomProps[u].Clear();

            foreach (var l in _loot[u])
                if (GodotObject.IsInstanceValid(l)) l.QueueFree();
            _loot[u].Clear();
            _populated[u] = false;

            bool any = false;
            for (int i = 0; i < Units; i++)
                if (_roomProps[i].Count > 0) any = true;
            DressedAny = any;
        }

        public void Unload()
        {
            for (int u = 0; u < Units; u++) Empty(u);
            if (Root != null && GodotObject.IsInstanceValid(Root))
                Root.QueueFree();
            Root = null;
        }

        private int PreferredUnit(Vector3 p, float h)
        {
            if (!Site.IsStack) return 0;
            if (h >= 6f) return Site.entrance;
            return Math.Clamp(Mathf.RoundToInt((p.Y - Site.LevelY(0)) / PlanGen.LevelHeight), 0, Units - 1);
        }

        private void WantFor(Vector3 q, float h, float limit)
        {
            if (h > limit) return;
            if (!Site.IsStack) { Want[0] = true; return; }
            int pu = PreferredUnit(q, h);
            if (h < 6f)
            {
                for (int u = pu - 1; u <= pu + 1; u++)
                    if (u >= 0 && u < Units) Want[u] = true;
            }
            else
            {
                Want[Site.entrance] = true;
                int adj = Site.IsTower ? 1 : Site.entrance - 1;
                if (adj >= 0 && adj < Units) Want[adj] = true;
            }
        }

        internal static bool TryWallSpot(Plan plan, Room r, Rng rng, out Vector3 pos, out Basis rot)
        {
            pos = Vector3.Zero;
            rot = Basis.Identity;
            if (r.kind == RoomKind.Corridoio || r.wallH < 2.2f) return false;
            const float T = 0.25f;
            var sides = new List<ProcSide> { ProcSide.S, ProcSide.N, ProcSide.W, ProcSide.E };
            for (int i = sides.Count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                (sides[i], sides[j]) = (sides[j], sides[i]);
            }

            foreach (var s in sides)
            {
                bool ax = Plan.AlongX(s);
                float inset = MathF.Max(T + 1.2f, r.cornerRadius > 0f ? r.cornerRadius + 0.85f : 0f);
                float lo = (ax ? r.x0 : r.z0) * 0.1f + inset;
                float hi = (ax ? r.x1 : r.z1) * 0.1f - inset;
                if (hi - lo < 0.5f) continue;
                Vector3 inward = s == ProcSide.S ? Vector3.Back : s == ProcSide.N ? Vector3.Forward : s == ProcSide.W ? Vector3.Right : Vector3.Left;
                float face = s == ProcSide.S ? r.z0 * 0.1f + T : s == ProcSide.N ? r.z1 * 0.1f - T : s == ProcSide.W ? r.x0 * 0.1f + T : r.x1 * 0.1f - T;
                var ops = plan.OpeningsOn(r, s);
                for (int tries = 0; tries < 24; tries++)
                {
                    float c = rng.Range(lo, hi);
                    bool blocked = false;
                    foreach (var o in ops)
                        if (MathF.Abs(c - o.center * 0.1f) < o.width * 0.05f + 1.05f) { blocked = true; break; }
                    if (blocked) continue;
                    pos = (ax ? new Vector3(c, 1.55f, face) : new Vector3(face, 1.55f, c)) + inward * 0.04f;
                    rot = Basis.LookingAt(-inward, Vector3.Up);
                    return true;
                }
            }
            return false;
        }

        internal static Color GradeColor(int grade) => grade switch
        {
            >= 4 => new Color(0.95f, 0.78f, 0.28f),
            3 => new Color(0.74f, 0.42f, 0.92f),
            2 => new Color(0.32f, 0.68f, 0.95f),
            _ => new Color(0.78f, 0.84f, 0.88f)
        };

        public static float FootDist(Site s, Vector3 p)
        {
            float dx = MathF.Max(MathF.Max(s.fx0 - p.X, p.X - s.fx1), 0f);
            float dz = MathF.Max(MathF.Max(s.fz0 - p.Z, p.Z - s.fz1), 0f);
            return MathF.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>
    /// Amortized runtime streaming manager coordinating SiteRt shells/interiors and SiteFacade far skins.
    /// </summary>
    public partial class DesertSiteManager : Node3D
    {
        public const float LoadBuilding = 280f;
        public const float LoadTower = 340f;
        public const float Unhook = 90f;
        public const float DressInBuilding = 85f;
        public const float DressOutBuilding = 135f;
        public const float DressInStack = 75f;
        public const float DressOutStack = 120f;

        public Node3D? Viewer { get; set; }
        public List<Vector3> AdditionalViewers { get; } = new();
        // what lives on a floor (the key is the place and the floor) while it is furnished
        public Action<(long, int), string, Vector3, int, long>? OnRelicSpawn { get; set; }
        public Action<(long, int), PickupVisualKind, Vector3, int, long>? OnSupply { get; set; }
        public Action<(long, int), List<SiteGuard>>? OnGuards { get; set; }
        public Action<(long, int)>? OnEmptied { get; set; }

        private readonly Dictionary<long, SiteRuntime> _rts = new();
        private readonly List<Site> _nearSites = new();
        private readonly List<Site> _otherSites = new();
        private readonly List<SiteRuntime> _order = new();
        private readonly List<long> _goneKeys = new();
        private readonly Stopwatch _watch = new();
        private float _planTimer;

        public int LoadedSites => _rts.Count;

        /// <summary>Drops every loaded site, to be rebuilt around the viewer (a new run brings loot back).</summary>
        public void Clear()
        {
            foreach (var rt in _rts.Values) rt.Unload();
            _rts.Clear();
            _order.Clear();
            _planTimer = 0f;
        }

        /// <summary>The enemies were swept away: the places still furnished get their guards and finds back.</summary>
        public void Reinhabit()
        {
            foreach (var rt in _rts.Values) rt.Reinhabit();
        }

        /// <summary>Down among the floors of a catacomb, under the sand.</summary>
        public static bool InCatacomb(Vector3 p)
        {
            Site s = DesertWorld.SiteOf(DesertWorld.CellOf(p.X), DesertWorld.CellOf(p.Z));
            if (s == null || !s.IsCatacomb || p.Y < s.LevelY(0) - 2f) return false;
            foreach (var level in s.levels)
                if (p.X > level.minX * 0.1f - 3f && p.X < level.maxX * 0.1f + 3f && p.Z > level.minZ * 0.1f - 3f && p.Z < level.maxZ * 0.1f + 3f)
                    return true;
            return false;
        }

        public bool IsShellBuilt(Site s) => s != null && _rts.TryGetValue(Key(s), out var rt) && rt.ShellComplete;

        public override void _Process(double delta)
        {
            Vector3 primary = Viewer != null && IsInstanceValid(Viewer) ? Viewer.GlobalPosition : Vector3.Zero;
            _planTimer -= (float)delta;
            if (_planTimer <= 0f)
            {
                _planTimer = 0.25f;
                PlanNearSites(primary);
            }
            WorkBudget(primary);
        }

        /// <summary>From the site to the nearest player (the viewer, or another in split screen).</summary>
        private float NearestFoot(Site s, Vector3 primary)
        {
            float d = SiteRuntime.FootDist(s, primary);
            for (int i = 0; i < AdditionalViewers.Count; i++)
                d = MathF.Min(d, SiteRuntime.FootDist(s, AdditionalViewers[i]));
            return d;
        }

        private void PlanNearSites(Vector3 primary)
        {
            _nearSites.Clear();
            DesertWorld.SitesNear(primary.X, primary.Z, LoadTower, _nearSites);
            for (int i = 0; i < AdditionalViewers.Count; i++)
            {
                _otherSites.Clear();
                DesertWorld.SitesNear(AdditionalViewers[i].X, AdditionalViewers[i].Z, LoadTower, _otherSites);
                _nearSites.AddRange(_otherSites);
            }
            var keep = new HashSet<long>();

            for (int i = 0; i < _nearSites.Count; i++)
            {
                var s = _nearSites[i];
                float dist = NearestFoot(s, primary);
                float radius = s.IsTower ? LoadTower : LoadBuilding;
                if (dist > radius) continue;

                long k = Key(s);
                keep.Add(k);
                if (!_rts.ContainsKey(k))
                    _rts[k] = new SiteRuntime(s);
            }

            _goneKeys.Clear();
            foreach (var kv in _rts)
            {
                float dist = NearestFoot(kv.Value.Site, primary);
                float radius = (kv.Value.Site.IsTower ? LoadTower : LoadBuilding) + Unhook;
                if (dist > radius && !keep.Contains(kv.Key))
                    _goneKeys.Add(kv.Key);
            }
            for (int i = 0; i < _goneKeys.Count; i++)
            {
                long k = _goneKeys[i];
                _rts[k].Unload();
                _rts.Remove(k);
            }

            _order.Clear();
            foreach (var rt in _rts.Values)
            {
                rt.HorizonDist = NearestFoot(rt.Site, primary);
                rt.Dist = rt.HorizonDist;
                float dressIn = rt.Site.IsStack ? DressInStack : DressInBuilding;
                float dressOut = rt.Site.IsStack ? DressOutStack : DressOutBuilding;
                rt.UpdateWant(primary, AdditionalViewers, dressIn, dressOut);
                _order.Add(rt);
            }
            _order.Sort((a, b) => a.HorizonDist.CompareTo(b.HorizonDist));
        }

        private void WorkBudget(Vector3 primary)
        {
            _watch.Restart();
            const double budgetMs = 4.5;
            for (int i = 0; i < _order.Count; i++)
            {
                if (_order[i].Step(primary, this))
                {
                    if (_watch.Elapsed.TotalMilliseconds >= budgetMs) break;
                }
            }
        }

        public static long Key(Site s) => ((long)(s.cx + 4096) << 20) ^ (long)(uint)(s.cz + 4096);
    }
}
