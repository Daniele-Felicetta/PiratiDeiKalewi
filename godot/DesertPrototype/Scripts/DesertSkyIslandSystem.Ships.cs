using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Combat;
using PryingEyes.Deserto;
using Isle = PryingEyes.Deserto.DesertSkyIslands.Isle;
using S = PryingEyes.Deserto.DesertSkyShips;

namespace DesertPrototype
{
    // The pirates' island-ships (DesertSkyShips): they come out of the haze, a few at a time and without end, each hauled
    // over the sand by its men, and follow their course. One that sights a captain turns to hunt them for a while: its
    // broadside guns fire from the hull, its grenadiers throw bombs over the rail, boarders slide down ropes; then it goes
    // back to its course. Shooting its haulers slows it and stops it; the rope at its stern takes a captain aboard, where its
    // crew waits on its three floors; with the crew gone it is taken, as the anchored islands were.
    public partial class DesertSkyIslandSystem
    {
        /// <summary>The players' bodies, to carry those aboard a ship as it sails.</summary>
        public Func<IReadOnlyList<Node3D>> GetPlayers { get; set; }
        /// <summary>Bikes and plane parked on a ship's deck, carried as it sails.</summary>
        public Func<IReadOnlyList<Node3D>> GetVehicles { get; set; }
        /// <summary>The middle of the player's own island (world), if there is one: the ships keep off it.</summary>
        public Func<Vector3?> HomeIsland { get; set; }
        /// <summary>Current sky night (0..1) and storm intensity (0..1) for Ghost Galleon spawns.</summary>
        public Func<(float night, float storm)> GetSkyWeather { get; set; }
        /// <summary>Fired when a ship is conquered or sunk by the player.</summary>
        public Action<SkyShip> OnShipWon { get; set; }
        private int _shipsWonInRun;
        private bool _flagshipActive, _flagshipDefeated;
        /// <summary>Whether ships come by themselves (the self-check calls its own).</summary>
        public bool ShipsSail { get; set; } = true;
        public IReadOnlyList<SkyShip> Ships => _ships;

        private const float ShipNear = 170f, ShipStay = 260f, ShipBelow = 95f, HaulerNear = 125f, HaulerFar = 165f;
        private const float ShipPassingClearance = 82f, HomeClearance = S.FromIsland + 25f;
        private readonly List<SkyShip> _ships = new();
        private readonly List<Node3D> _wreckSalvage = new();
        private readonly List<(Vector2 xz, ScrignoChestNode chest, CpuParticles3D smoke)> _wreckBeacons = new();
        public IEnumerable<Vector2> ActiveWrecks
        {
            get
            {
                for (int i = _wreckBeacons.Count - 1; i >= 0; i--)
                {
                    if (!IsInstanceValid(_wreckBeacons[i].chest)) _wreckBeacons.RemoveAt(i);
                    else yield return _wreckBeacons[i].xz;
                }
            }
        }
        private readonly List<Site> _shipSites = new(16);
        private readonly HashSet<int> _toldOfShips = new();
        private readonly Random _shipRng = new();
        private int _worldSeed, _shipSerial;
        private Material _rockMat;
        private float _shipIn = S.FirstAfter;
        private static ArrayMesh _farHauler;

        /// <summary>One of the men on a ship's ropes: a figure while nobody is near, a body to fight when somebody is.</summary>
        public sealed class ShipHauler
        {
            public bool Alive = true;
            public float Health = -1f;
            public EnemyRig Rig;
            public MeshInstance3D Figure;
            public readonly MeshInstance3D[] Rope = new MeshInstance3D[RopeBits];
            public Vector3 Place;
            public int DrawnRopeBits;
        }

        private const int RopeBits = 8;

        /// <summary>An island that sails, hauled by its men.</summary>
        public sealed partial class SkyShip : SkyIsle
        {
            public int Serial, Design;
            public string Captain;
            public float Yaw, Speed, HaulSpeed, Deck, WantDeck, Turning;
            public float CourseX, CourseZ, CourseYaw;
            public float ChaseFor, RestFor, BoardIn = 10f, Life, CreakIn = 4f;
            public float HullHealth = DesertShipBattle.StandardHullMax;
            public float MaxHullHealth = DesertShipBattle.StandardHullMax;
            public float HullScale = 1f;
            public float ChainSlowTimer = 0f;
            public bool IsGhost, IsFlagship, Sinking, BurningFxActive;
            public bool DetailedRopes;
            public int Boarded;
            public DesertTarget Hunted;
            public float RopeLen = 30f;
            public readonly ShipHauler[] Men = new ShipHauler[S.Haulers];
            public readonly Dictionary<EnemyRig, float> Throws = new();

            public int Hauling
            {
                get
                {
                    int n = 0;
                    foreach (ShipHauler m in Men)
                        if (m.Alive && (m.Rig == null || m.Rig.Hauling)) n++;
                    return n;
                }
            }

            public int HaulersAlive
            {
                get
                {
                    int n = 0;
                    foreach (ShipHauler m in Men) if (m.Alive) n++;
                    return n;
                }
            }

            public override bool IsOnDeck(Vector3 world)
            {
                Vector3 l = LocalOf(world);
                return S.Aboard(Plan, l.X, l.Y, l.Z);
            }

            public override Vector3 RopeTop => WorldOf(new Vector3(0f, S.GunDeck + S.RopeTop, S.RopeZ));
            public override float RopeLength => RopeLen;
            public override float RopeDeckHands => S.RopeTop - HandsAboveFeet;
            public override Vector3 LandingWorldPos => WorldOf(new Vector3(0f, S.GunDeck + 0.05f, S.LandingZ));
            protected override float RopeDrag => Speed * 3.2f;
            protected override float RopeAimRadius => 1.25f;
            protected override float RopeAimSlope => 0.055f;
            public CpuParticles3D WakeFx;
        }

        // ------------------------------------------------------------------ coming and going

        /// <summary>A ship at a point of the sand, sailing along <paramref name="yaw"/>; its design by chance, if not given.</summary>
        public SkyShip LaunchShip(Vector3 at, float yaw, int design = -1)
        {
            int serial = ++_shipSerial;
            if (design < 0) design = _shipRng.Next(S.Designs);
            ShipDesign look = Design(design);
            Isle d = look.Plan;
            var plan = new Isle
            {
                index = 100 + serial, kind = d.kind, name = S.Name(serial + _worldSeed), scale = d.scale, seed = d.seed,
                outX = d.outX, outZ = d.outZ, edge = d.edge, x = at.X, z = at.Z
            };
            var ship = new SkyShip
            {
                Name = $"SkyShip{serial}", Plan = plan, Serial = serial, Design = design, Captain = S.Captain(serial * 7 + _worldSeed),
                Yaw = yaw, CourseX = at.X, CourseZ = at.Z, CourseYaw = yaw
            };
            for (int k = 0; k < S.Haulers; k++) ship.Men[k] = new ShipHauler();
            ship.Position = new Vector3(at.X, 0f, at.Z);
            ship.Rotation = new Vector3(0f, yaw, 0f);
            ship.WantDeck = ship.Deck = WantDeckOf(ship);
            ship.Position = new Vector3(at.X, ship.Deck - DesertIsland.DeckY, at.Z);
            AddChild(ship);
            Raise(ship, look);
            ShipChest(ship);
            HaulerFigures(ship);
            ship.Speed = ship.HaulSpeed = S.Speed(S.Haulers);
            _isles.Add(ship);
            _lines.Add(ship);
            _ships.Add(ship);
            return ship;
        }

        /// <summary>A ship's crew still standing (the self-check).</summary>
        public IEnumerable<EnemyRig> CrewOf(SkyShip ship) => Enemies.GuardsOf(Unit(ship.Plan));

        private void SinkShip(SkyShip ship)
        {
            if (ship.IsFlagship && !_flagshipDefeated) _flagshipActive = false;
            if (ship.Manned) Enemies?.Withdraw(Unit(ship.Plan));
            foreach (ShipHauler m in ship.Men)
                if (m.Rig != null && IsInstanceValid(m.Rig) && !m.Rig.IsDead) Enemies?.Despawn(m.Rig);
            _isles.Remove(ship);
            _lines.Remove(ship);
            _ships.Remove(ship);
            ship.QueueFree();
        }

        /// <summary>A new run: every ship is gone, the first comes again after a while.</summary>
        private void ResetShips()
        {
            foreach (SkyShip ship in _ships.ToArray()) SinkShip(ship);
            foreach (Node3D salvage in _wreckSalvage)
                if (IsInstanceValid(salvage)) salvage.QueueFree();
            _wreckSalvage.Clear();
            _wreckBeacons.Clear();
            _shipIn = S.FirstAfter;
            _toldOfShips.Clear();
            _shipsWonInRun = 0;
            _flagshipActive = false;
            _flagshipDefeated = false;
        }

        /// <summary>The enemies were swept away: the crews and the haulers come out again when someone is near.</summary>
        private void UnmanShips()
        {
            foreach (SkyShip ship in _ships)
            {
                ship.Throws.Clear();
                foreach (ShipHauler m in ship.Men)
                {
                    m.Rig = null;
                    if (m.Figure != null) m.Figure.Visible = m.Alive;
                }
            }
        }

        internal bool TrySpawnShip()
        {
            if (Enemies == null || _ships.Count >= S.MostAtOnce) return false;
            DesertTarget[] party = Enemies.Party.Where(target => target.IsStanding).ToArray();
            if (party.Length == 0) return false;
            Vector3? home = HomeIsland?.Invoke();
            int first = _shipRng.Next(party.Length);
            for (int attempt = 0; attempt < 18; attempt++)
            {
                DesertTarget who = party[(first + attempt) % party.Length];
                Vector3 p = who.Position(), look = who.Forward();
                S.Course(p.X, p.Z, look.X, look.Z, _shipRng.NextDouble(), _shipRng.NextDouble(), _shipRng.NextDouble(), out float sx, out float sz, out float yaw);
                var start = new Vector2(sx, sz);
                static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
                if (party.Any(target => start.DistanceSquaredTo(Flat(target.Position())) < S.SpawnClear * S.SpawnClear)) continue;
                if (_ships.Any(other => start.DistanceSquaredTo(Flat(other.GlobalPosition)) < S.Apart * S.Apart)) continue;
                if (home is { } h)
                {
                    if (start.DistanceSquaredTo(Flat(h)) < HomeClearance * HomeClearance) continue;
                    yaw = S.Skirt(sx, sz, yaw, h.X, h.Z, HomeClearance);
                }
                SkyShip spawned = LaunchShip(new Vector3(sx, 0f, sz), yaw);
                if (spawned != null)
                {
                    if (PirateEvents.ShouldSpawnFlagship(_shipsWonInRun, _flagshipActive, _flagshipDefeated))
                    {
                        _flagshipActive = true;
                        spawned.IsFlagship = true;
                        spawned.MaxHullHealth = DesertShipBattle.FlagshipHullMax;
                        spawned.HullHealth = DesertShipBattle.FlagshipHullMax;
                        spawned.HullScale = PirateEvents.FlagshipScale;
                        spawned.Scale = Vector3.One * spawned.HullScale;
                        spawned.Plan.name = "L'Ammiraglia del Commodoro";
                        spawned.TintLamps(new Color(1f, 0.24f, 0.14f));
                        OnBanner?.Invoke(0, "L'AMMIRAGLIA DEL COMMODORO", "Un colosso corazzato solca le dune: abbattilo o conquistalo per il trofeo!");
                    }
                    else if (GetSkyWeather?.Invoke() is { } w && PirateEvents.CanSpawnGhostGalleon(w.night, w.storm))
                    {
                        spawned.IsGhost = true;
                        spawned.Plan.name = "Galea della Tempesta";
                        spawned.TintLamps(new Color(0.24f, 0.96f, 0.82f));
                        OnBanner?.Invoke(0, "GALEA DELLA TEMPESTA", "Bottino doppio se la conquisti prima dell'alba!");
                    }
                }
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ sailing

        /// <summary>Every physics step: the ships sail, carrying whoever is aboard, and their men walk ahead of them.</summary>
        private void TickShips(float dt)
        {
            if (ShipsSail && _worldSeed != 0)
            {
                _shipIn -= dt;
                if (_shipIn <= 0f)
                {
                    _shipIn = TrySpawnShip()
                        ? S.EveryMin + (float)_shipRng.NextDouble() * (S.EveryMax - S.EveryMin)
                        : 4f;
                }
            }
            foreach (SkyShip ship in _ships) Sail(ship, dt);
        }

        private void Sail(SkyShip ship, float dt)
        {
            ship.Life += dt;
            ship.ChaseFor = Mathf.Max(0f, ship.ChaseFor - dt);
            ship.RestFor = Mathf.Max(0f, ship.RestFor - dt);
            Transform3D was = ship.GlobalTransform;
            Vector3 at = was.Origin;
            bool taken = IsTaken(ship.Plan);

            if (ship.Sinking)
            {
                float drop = -6.5f * dt;
                ship.Deck += drop;
                ship.Plan.floor = ship.Deck;
                ship.Rotation = new Vector3(ship.Rotation.X, ship.Yaw, ship.Rotation.Z + 0.38f * dt);
                ship.Scale = Vector3.One * ship.HullScale;
                ship.GlobalPosition = new Vector3(at.X, ship.Deck - DesertIsland.DeckY, at.Z);
                if (GetPlayers?.Invoke() is { } sinkPlayers)
                    foreach (Node3D body in sinkPlayers)
                        if (body is PlayerRig pr && pr.IsPlayerActive && !pr.IsClimbing)
                        {
                            Vector3 local = was.AffineInverse() * pr.GlobalPosition;
                            if (S.Aboard(ship.Plan, local.X, local.Y, local.Z, 1.5f)) pr.CarryBy(new Vector3(0f, drop, 0f));
                        }
                float groundY = DesertWorld.Height(at.X, at.Z);
                if (ship.Deck <= groundY + 4f)
                {
                    Vector3 crashAt = new(at.X, groundY, at.Z);
                    ImpactFx.Of(this)?.Blast(crashAt + Vector3.Up * 2f, 14f, new Color(1f, 0.45f, 0.12f));
                    Enemies?.OnPlaySound?.Invoke("blast", crashAt, 1f, 0.55f);
                    DropWreckSalvage(ship, crashAt);
                    SinkShip(ship);
                }
                return;
            }

            // where it wants to go: after its quarry while it hunts, back to its course otherwise, round what stands ahead,
            // and never over the player's own island
            float want = ship.Yaw;
            if (!taken && ship.HaulersAlive > 0)
            {
                if (ship.ChaseFor > 0f && ship.Hunted != null && ship.Hunted.IsStanding)
                {
                    Vector3 q = ship.Hunted.Position() + ship.Hunted.Velocity() * 6f;
                    want = S.Yaw(q.X - at.X, q.Z - at.Z);
                }
                else
                {
                    float hx = S.AheadX(ship.CourseYaw), hz = S.AheadZ(ship.CourseYaw);
                    float along = (at.X - ship.CourseX) * hx + (at.Z - ship.CourseZ) * hz + 150f;
                    want = S.Yaw(ship.CourseX + hx * along - at.X, ship.CourseZ + hz * along - at.Z);
                }
                want = S.Wrap(want + ship.Turning);
                // Give way only to the first hull in the ship's forward corridor.
                Vector3 ahead = new(S.AheadX(ship.Yaw), 0f, S.AheadZ(ship.Yaw));
                SkyShip obstacle = null;
                float nearest = 155f;
                foreach (SkyShip other in _ships)
                {
                    if (other == ship) continue;
                    Vector3 delta = other.GlobalPosition - at;
                    delta.Y = 0f;
                    float along = delta.Dot(ahead);
                    if (along <= 0f || along >= nearest || MathF.Abs(delta.Cross(ahead).Y) >= ShipPassingClearance) continue;
                    nearest = along;
                    obstacle = other;
                }
                if (obstacle != null)
                {
                    Vector3 crossing = obstacle.GlobalPosition + obstacle.Speed * 5f *
                        new Vector3(S.AheadX(obstacle.Yaw), 0f, S.AheadZ(obstacle.Yaw));
                    want = S.Skirt(at.X, at.Z, want, crossing.X, crossing.Z, ShipPassingClearance);
                }
                if (HomeIsland?.Invoke() is { } home)
                    want = S.Skirt(at.X, at.Z, want, home.X, home.Z, HomeClearance);
            }
            ship.Yaw = S.Turn(ship.Yaw, want, dt);
            if (ship.ChainSlowTimer > 0f) ship.ChainSlowTimer = MathF.Max(0f, ship.ChainSlowTimer - dt);
            int hauling = taken ? 0 : ship.Hauling;
            ship.HaulSpeed = S.Pace(ship.HaulSpeed, hauling, dt);
            DesertWind.Sample(_worldSeed, ship.Life * 0.02f, 0f, out float windYaw, out float windStr);
            float windBoost = hauling == 0 ? 0f : MathF.Max(0f, DesertWind.SailBoost(ship.Yaw, windYaw, windStr) * 0.5f);
            ship.Speed = DesertShipBattle.EffectiveShipSpeed(ship.HaulSpeed + windBoost, ship.ChainSlowTimer);
            ship.Deck = S.Settle(ship.Deck, ship.WantDeck, dt);
            var now = new Vector3(at.X + S.AheadX(ship.Yaw) * ship.Speed * dt, ship.Deck - DesertIsland.DeckY, at.Z + S.AheadZ(ship.Yaw) * ship.Speed * dt);
            var basis = new Basis(Vector3.Up, ship.Yaw).Scaled(Vector3.One * ship.HullScale);
            var moved = new Transform3D(basis, now);
            ship.GlobalTransform = moved;
            Transform3D move = moved * was.AffineInverse();

            // whoever stands on it, or in it, goes with it
            if (GetPlayers?.Invoke() is { } players)
                foreach (Node3D body in players)
                {
                    if (body is not PlayerRig pr || !pr.IsPlayerActive || pr.IsClimbing) continue;
                    Vector3 local = was.AffineInverse() * pr.GlobalPosition;
                    if (S.Aboard(ship.Plan, local.X, local.Y, local.Z, 0.5f)) pr.CarryBy(move * pr.GlobalPosition - pr.GlobalPosition);
                }
            if (GetVehicles?.Invoke() is { } vehicles)
                foreach (Node3D v in vehicles)
                {
                    if (!IsInstanceValid(v)) continue;
                    Vector3 local = was.AffineInverse() * v.GlobalPosition;
                    if (S.Aboard(ship.Plan, local.X, local.Y, local.Z, 1.5f))
                        v.GlobalPosition += move * v.GlobalPosition - v.GlobalPosition;
                }
            if (ship.Manned) Enemies?.CarryHolding(Unit(ship.Plan), move);
            // distant timber creak while sailing near a player
            if (ship.Speed > 0.3f && (ship.CreakIn -= dt) <= 0f)
            {
                ship.CreakIn = 6.5f + (float)_shipRng.NextDouble() * 5.5f;
                if (ship.Manned) Enemies?.OnPlaySound?.Invoke("corsair_haul_grab", now + Vector3.Up * 2f, 0.35f, 0.62f + (float)_shipRng.NextDouble() * 0.14f);
            }
            ship.Plan.x = now.X;
            ship.Plan.z = now.Z;
            ship.Plan.floor = ship.Deck;

            // the rope down to the sand follows the sand
            Vector3 top = ship.RopeTop;
            float ground = DesertIsland.RopeGround(top.X, top.Z);
            ship.RopeLen = Mathf.MoveToward(ship.RopeLen, Mathf.Max(2f, top.Y - DesertIsland.RopeBottom(ground)), 18f * dt);
            Haul(ship, dt);
        }

        /// <summary>How high the deck should be (world): its belly clear of the sand, the rocks and the buildings under it
        /// and a little ahead.</summary>
        private float WantDeckOf(SkyShip ship)
        {
            float top = float.NegativeInfinity;
            var frame = new Transform3D(new Basis(Vector3.Up, ship.Yaw), new Vector3(ship.Plan.x, 0f, ship.Plan.z));
            foreach (float dx in new[] { -20f, 0f, 20f })
                foreach (float dz in new[] { -60f, -24f, 0f, 24f })
                {
                    Vector3 p = frame * new Vector3(dx, 0f, dz);
                    top = Mathf.Max(top, DesertSkyIslands.TopUnder(p.X, p.Z, _shipSites));
                }
            return S.DeckOver(top);
        }

        // ------------------------------------------------------------------ the haulers

        private static ArrayMesh FarHauler()
        {
            if (_farHauler != null) return _farHauler;
            var skin = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.26f, 0.17f), Roughness = 0.8f };
            var linen = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.72f, 0.6f), Roughness = 0.9f };
            var red = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.2f, 0.13f), Roughness = 0.9f };
            var m = new DesertCreatureModels.MeshSculpt();
            // a man leaning into a rope, seen from afar: built facing -z (the way he pulls)
            m.Beam(linen, new Vector3(-0.1f, 0f, 0.25f), new Vector3(-0.1f, 0.92f, 0.02f), 0.14f, 0.14f);
            m.Beam(linen, new Vector3(0.1f, 0f, -0.2f), new Vector3(0.1f, 0.92f, 0.02f), 0.14f, 0.14f);
            m.Beam(skin, new Vector3(0f, 0.9f, 0.02f), new Vector3(0f, 1.42f, -0.26f), 0.34f, 0.22f);
            m.Beam(skin, new Vector3(0.18f, 1.36f, -0.22f), new Vector3(0.12f, 1.2f, -0.5f), 0.09f, 0.09f);
            m.Beam(skin, new Vector3(-0.18f, 1.36f, -0.22f), new Vector3(-0.05f, 1.18f, -0.48f), 0.09f, 0.09f);
            m.Turn(red, new Vector3(0f, 1.56f, -0.34f), 10, new Vector2(0.001f, -0.11f), new Vector2(0.09f, -0.06f), new Vector2(0.1f, 0.03f), new Vector2(0.001f, 0.12f));
            return _farHauler = m.Build();
        }

        private void HaulerFigures(SkyShip ship)
        {
            ArrayMesh body = FarHauler();
            Material rope = LineLook();
            var piece = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 1f, RadialSegments = 6, Rings = 0 };
            foreach (ShipHauler man in ship.Men)
            {
                man.Figure = new MeshInstance3D { Mesh = body, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                ship.AddChild(man.Figure);
                for (int i = 0; i < RopeBits; i++)
                {
                    man.Rope[i] = new MeshInstance3D
                    {
                        Mesh = piece, MaterialOverride = rope, TopLevel = true, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                        CustomAabb = new Aabb(new Vector3(-0.6f, -0.5f, -0.6f), new Vector3(1.2f, 1f, 1.2f))
                    };
                    ship.AddChild(man.Rope[i]);
                }
            }
            Haul(ship, 0f);
        }

        /// <summary>The men walk ahead of the bow, each on his rope; near a captain each is a body that can be fought.</summary>
        private void Haul(SkyShip ship, float dt)
        {
            Vector3 bow = ship.WorldOf(new Vector3(0f, 0f, -S.BowReach));
            float high = ship.Deck - DesertWorld.Height(bow.X, bow.Z);
            Vector3 ahead = new(S.AheadX(ship.Yaw), 0f, S.AheadZ(ship.Yaw));
            float pace = MathF.Sin(ship.Life * 2.2f);
            for (int k = 0; k < S.Haulers; k++)
            {
                ShipHauler man = ship.Men[k];
                S.HaulerPlace(k, high, out float px, out float pz);
                Vector3 place = ship.WorldOf(new Vector3(px, 0f, pz));
                float groundY = DesertWorld.Height(place.X, place.Z);
                if (DesertWorld.LakeAt(place.X, place.Z, out DesertLake lake, out _))
                    groundY = MathF.Max(groundY, lake.Surface - 1f);
                place.Y = groundY;
                man.Place = place;
                if (man.Rig != null && (!IsInstanceValid(man.Rig) || man.Rig.IsDead))
                {
                    man.Rig = null;
                    man.Alive = false;
                }
                S.Cleat(ship.Plan, k, out float cx, out float cz);
                Vector3 cleat = ship.WorldOf(new Vector3(cx, DesertIsland.DeckY + 0.62f, cz));
                Vector3 grip;
                float sag;
                if (!man.Alive)
                {
                    man.Figure.Visible = false;
                    for (int i = 0; i < man.DrawnRopeBits; i++) man.Rope[i].Visible = false;
                    man.DrawnRopeBits = 0;
                    continue;
                }
                if (man.Rig != null)
                {
                    man.Figure.Visible = false;
                    man.Rig.HaulPlace = place;
                    man.Rig.HaulAhead = ahead;
                    grip = man.Rig.Hauling ? DesertCreatureModels.HaulerGrip(man.Rig) : place + Vector3.Up * 0.05f;
                    sag = man.Rig.Hauling ? 0.025f : 0.12f;
                }
                else
                {
                    man.Figure.Visible = true;
                    man.Figure.GlobalTransform = new Transform3D(new Basis(Vector3.Up, ship.Yaw), place + Vector3.Up * (0.03f * pace * ((k & 1) == 0 ? 1f : -1f)));
                    grip = place + Vector3.Up * 1.36f + ship.GlobalBasis.Z * 0.1f;
                    sag = 0.025f;
                }
                // the rope from the cleat down to his shoulder, a little slack in the middle
                int segments = ship.DetailedRopes || man.Rig != null ? RopeBits : 2;
                for (int i = segments; i < man.DrawnRopeBits; i++) man.Rope[i].Visible = false;
                for (int i = man.DrawnRopeBits; i < segments; i++) man.Rope[i].Visible = true;
                man.DrawnRopeBits = segments;
                float length = cleat.DistanceTo(grip);
                Vector3 prev = cleat;
                for (int i = 0; i < segments; i++)
                {
                    float t = (i + 1f) / segments;
                    Vector3 next = cleat.Lerp(grip, t) + Vector3.Down * (length * sag * 4f * t * (1f - t));
                    man.Rope[i].GlobalTransform = SkyLine.Piece(prev, next);
                    prev = next;
                }
            }
        }

        /// <summary>A few times a second: the haulers become bodies near a captain and figures again far from all of them.</summary>
        private void MusterHaulers(SkyShip ship)
        {
            if (Enemies == null) return;
            Vector3 ahead = new(S.AheadX(ship.Yaw), 0f, S.AheadZ(ship.Yaw));
            foreach (ShipHauler man in ship.Men)
            {
                if (!man.Alive) continue;
                float nearest = float.MaxValue;
                foreach (DesertTarget who in Enemies.Party)
                {
                    Vector3 p = who.Position();
                    nearest = Mathf.Min(nearest, new Vector2(p.X - man.Place.X, p.Z - man.Place.Z).Length());
                }
                if (man.Rig == null && nearest < HaulerNear)
                {
                    // a wounded man comes back as he went
                    man.Rig = Enemies.SpawnHauler(man.Place + Vector3.Up * 0.1f, ahead, man.Health > 0f ? man.Health : DesertBestiary.Of(Corsairs.Hauler).Health);
                }
                else if (man.Rig != null && man.Rig.Hauling && nearest > HaulerFar)
                {
                    man.Health = man.Rig.Health;
                    Enemies.Despawn(man.Rig);
                    man.Rig = null;
                }
            }
        }

        // ------------------------------------------------------------------ the crew, the hunt and the raids

        private void KeepShip(SkyShip ship)
        {
            Vector3 at = ship.GlobalPosition;
            float nearest = float.MaxValue;
            bool near = false, stay = false, aboard = false;
            DesertTarget quarry = null;
            float quarryFar = S.ChaseFrom;
            foreach (DesertTarget who in Enemies.Party)
            {
                Vector3 p = who.Position();
                float flat = new Vector2(p.X - at.X, p.Z - at.Z).Length();
                nearest = Mathf.Min(nearest, flat);
                bool on = ship.IsOnDeck(p);
                aboard |= on;
                near |= flat < ShipNear && ship.Deck - p.Y < ShipBelow;
                stay |= flat < ShipStay;
                if (who.Standing() && on && ship.Greeted.Add(who.Seat))
                    OnBanner?.Invoke(who.Seat, ship.Plan.name.ToUpperInvariant(), IsTaken(ship.Plan) ? "È già tua."
                        : $"La nave di {ship.Captain}. Falli fuori tutti, dal ponte giù fino ai cannoni, e la nave è tua.");
                if (who.IsStanding && !on && flat < quarryFar && p.Y - ship.Deck <= 60f)
                {
                    quarryFar = flat;
                    quarry = who;
                }
            }
            if (nearest > S.GoneFar && !aboard)
            {
                SinkShip(ship);
                return;
            }
            if (ship.IsGhost && !IsTaken(ship.Plan) && !aboard && GetSkyWeather?.Invoke() is { } w && w.night < 0.25f)
            {
                OnBanner?.Invoke(0, "LA GALEA SVANISCE ALL'ALBA", "La tempesta è passata e la nave è tornata nella foschia.");
                SinkShip(ship);
                return;
            }

            ship.DetailedRopes = nearest < ShipStay || aboard;
            if (ship.WakeFx != null && IsInstanceValid(ship.WakeFx))
            {
                bool showWake = ship.DetailedRopes && !ship.Sinking;
                ship.WakeFx.Emitting = showWake;
                ship.WakeFx.Visible = showWake;
            }
            DesertWorld.SitesNear(at.X + S.AheadX(ship.Yaw) * 90f, at.Z + S.AheadZ(ship.Yaw) * 90f, S.DetourReach, _shipSites);
            ship.Turning = S.Detour(at.X, at.Z, ship.Yaw, _shipSites);
            ship.WantDeck = WantDeckOf(ship);
            MusterHaulers(ship);

            Isle plan = ship.Plan;
            bool taken = IsTaken(plan);
            if (!taken && quarry != null && ship.ChaseFor <= 0f && ship.RestFor <= 0f && ship.HaulersAlive > 0)
            {
                ship.Hunted = quarry;
                ship.ChaseFor = S.ChaseFor;
                ship.RestFor = S.ChaseFor + S.ChaseRest;
                if (_toldOfShips.Add(quarry.Seat))
                    OnBanner?.Invoke(quarry.Seat, "NAVE PIRATA!",
                        $"{plan.name}, di {ship.Captain}, ti ha avvistato. Abbatti i suoi alatori sulla sabbia e si ferma; la cima a poppa ti porta a bordo.");
            }

            if (!ship.Manned)
            {
                if (near) ManShip(ship);
            }
            else if (!stay && !aboard)
            {
                Enemies.Withdraw(Unit(plan));
                ship.Manned = false;
                ship.Throws.Clear();
                foreach (SkyGun gun in ship.Cannons) gun.Quench();
            }
            else if (!taken)
            {
                ship.Left = Enemies.GuardsLeft(Unit(plan), ship.Deck + S.GunDeck - 8f);
                foreach (EnemyRig rig in Enemies.GuardsOf(Unit(plan)))
                    if (rig.Behavior == EnemyBehaviorKind.Lobber)
                        rig.LobRange = aboard ? 24f : 0f;
                if (ship.Left == 0) ConquerShip(ship);
                else Raid(ship);
            }
        }

        private static readonly Rect2 Anywhere = new(-1e6f, -1e6f, 2e6f, 2e6f);

        /// <summary>Applies cannon or hold-barrel damage to a ship's hull. Returns true if the ship is sunk.</summary>
        public bool HitShipHull(SkyShip ship, float damage, bool chainShot)
        {
            if (ship == null || !IsInstanceValid(ship) || ship.Sinking || damage <= 0f) return false;
            if (chainShot) ship.ChainSlowTimer = MathF.Max(ship.ChainSlowTimer, DesertShipBattle.ChainSlowDuration);
            ship.HullHealth = MathF.Max(0f, ship.HullHealth - damage);
            if (!ship.BurningFxActive && DesertShipBattle.IsBurning(ship.HullHealth, ship.MaxHullHealth))
                StartBurningFx(ship);
            if (!DesertShipBattle.IsSunk(ship.HullHealth)) return false;
            // sunk: award doubloons and mark taken, then sink into the dunes where wreck salvage drops
            if (!IsTaken(ship.Plan)) ConquerShip(ship, dropInHold: false);
            ship.Sinking = true;
            if (Enemies != null)
                foreach (DesertTarget who in Enemies.Party)
                    if (who.Position().DistanceTo(ship.GlobalPosition) < 320f)
                        OnBanner?.Invoke(who.Seat, $"{ship.Plan.name.ToUpperInvariant()} AFFONDA!",
                            "Lo scafo cede! Il carico e lo scrigno cadranno sulla sabbia tra i rottami.");
            return true;
        }

        private void StartBurningFx(SkyShip ship)
        {
            ship.BurningFxActive = true;
            LoadGunLooks();
            Vector3 at = new(0f, S.GunDeck + 1.4f, -2f);
            CpuParticles3D smoke = Puffs("HullSmoke", _smokeMat, 28, 3.2f, 2.2f, 4.8f, oneShot: false);
            smoke.Position = at;
            smoke.LocalCoords = false;
            smoke.InitialVelocityMin = 1.6f;
            smoke.InitialVelocityMax = 3.6f;
            smoke.Emitting = true;
            ship.AddChild(smoke);

            CpuParticles3D fire = Puffs("HullFire", _sparkMat, 24, 1.1f, 1.4f, 2.2f, oneShot: false);
            fire.Position = at;
            fire.LocalCoords = false;
            fire.InitialVelocityMin = 2.0f;
            fire.InitialVelocityMax = 4.5f;
            fire.Emitting = true;
            ship.AddChild(fire);

            ship.Lamp(at + Vector3.Up * 1.2f, new Color(1f, 0.42f, 0.12f), 26f, 2.8f, 4.2f, 0.35f);
        }

        /// <summary>Spawns salvageable chest, hold cargo, and a visible smoke beacon on the sand where a sunk ship crashed.</summary>
        private void DropWreckSalvage(SkyShip ship, Vector3 crashAt)
        {
            Isle plan = ship.Plan;
            long chestMem = Memory(plan, ChestSlot);
            if (!DesertMode.Taken.Contains(chestMem))
            {
                Vector3 chestAt = new(crashAt.X, DesertWorld.Height(crashAt.X, crashAt.Z), crashAt.Z);
                ScrignoChestNode chest = ScrignoChestNode.Build(this, chestAt, ship.Yaw * 180f / Mathf.Pi, 0, S.ChestGrade, true);
                chest.Depth = S.ChestGrade;
                LoadGunLooks();
                CpuParticles3D smoke = Puffs("WreckSmoke", _smokeMat, 26, 6.5f, 2.8f, 6.5f, oneShot: false);
                smoke.GlobalPosition = chestAt + Vector3.Up * 0.8f;
                smoke.LocalCoords = false;
                smoke.Gravity = new Vector3(0f, 1.8f, 0f);
                smoke.InitialVelocityMin = 2.4f;
                smoke.InitialVelocityMax = 4.6f;
                smoke.Emitting = true;
                AddChild(smoke);
                _wreckSalvage.Add(smoke);
                var beacon = (new Vector2(chestAt.X, chestAt.Z), chest, smoke);
                _wreckBeacons.Add(beacon);
                chest.OnSpent = () =>
                {
                    DesertMode.Taken.Add(chestMem);
                    if (IsInstanceValid(smoke)) smoke.Emitting = false;
                    _wreckBeacons.Remove(beacon);
                };
                _wreckSalvage.Add(chest);
            }
            var hold = S.Hold(ship.Serial);
            for (int i = 0; i < hold.Length; i++)
            {
                var (id, amount) = hold[i];
                long memory = Memory(plan, HoldSlot + i);
                if (DesertMode.Taken.Contains(memory)) continue;
                float ang = i * Mathf.Tau / hold.Length + 0.5f;
                float rx = crashAt.X + MathF.Cos(ang) * 3.2f, rz = crashAt.Z + MathF.Sin(ang) * 3.2f;
                Vector3 at = new(rx, DesertWorld.Height(rx, rz) + 0.55f, rz);
                RisorsaDef def = Risorse.Of(id);
                string label = def != null ? $"{amount} {def.nome}" : id;
                Color glow = def != null ? new Color(def.r, def.g, def.b) : new Color(0.95f, 0.8f, 0.32f);
                PickupRig pickup = Enemies?.SpawnPickup(at, label, PickupVisualKind.Relic, glow, 0f, who =>
                {
                    DesertMode.Taken.Add(memory);
                    WorldServices?.DepositResource(id, amount);
                    Enemies.OnToast?.Invoke(who, $"+{label}: recuperato dal relitto");
                    Enemies.OnPlaySound?.Invoke("pickup_relic", at, 0.8f, 1f);
                });
                if (pickup != null) _wreckSalvage.Add(pickup);
            }
        }

        private void ManShip(SkyShip ship)
        {
            Isle plan = ship.Plan;
            ship.Manned = true;
            ship.Left = 0;
            if (IsTaken(plan))
            {
                ShipLoot(ship);
                return;
            }
            S.Hand[] crew = S.Crew();
            for (int n = 0; n < crew.Length; n++)
            {
                S.Hand hand = crew[n];
                long memory = Memory(plan, hand.captain ? CaptainSlot : CrewSlot + n);
                if (hand.captain ? DesertMode.BossesDown.Contains(memory) : DesertMode.Taken.Contains(memory)) continue;
                S.Beat(hand, out float x0, out float z0, out float x1, out float z1);
                Vector3 a = ship.WorldOf(new Vector3(x0, hand.y, z0)), b = ship.WorldOf(new Vector3(x1, hand.y, z1));
                Vector3 c = ship.WorldOf(new Vector3(x0, hand.y, z1)), e = ship.WorldOf(new Vector3(x1, hand.y, z0));
                var min = new Vector2(Mathf.Min(Mathf.Min(a.X, b.X), Mathf.Min(c.X, e.X)), Mathf.Min(Mathf.Min(a.Z, b.Z), Mathf.Min(c.Z, e.Z)));
                var max = new Vector2(Mathf.Max(Mathf.Max(a.X, b.X), Mathf.Max(c.X, e.X)), Mathf.Max(Mathf.Max(a.Z, b.Z), Mathf.Max(c.Z, e.Z)));
                // a hand's room turns with the ship: the square it walks is kept small enough to stay on its floor
                Vector2 middle = (min + max) * 0.5f, half = new Vector2(x1 - x0, z1 - z0) * 0.5f;
                min = middle - half;
                max = middle + half;
                bool fixedGunner = hand.floor == S.Floor.Hull && hand.kind is "Predone" or "Soldato";
                var guard = new SiteGuard(hand.kind, ship.WorldOf(new Vector3(hand.x, hand.y + 0.1f, hand.z)), min, max, Anywhere, S.CrewHealth, fixedGunner ? 0f : 1f,
                    hand.captain ? ship.Captain : null, Memory: memory, LordHealth: hand.captain ? S.CaptainHealth : 0f);
                EnemyRig rig = Enemies.SpawnGuardNow(Unit(plan), guard);
                if (rig == null) continue;
                ship.Left++;
                if (hand.kind == Corsairs.Grenadier)
                {
                    rig.LobRange = 0f;   // it throws over the rail when the ship says so, not by itself
                    Enemies.ThrowFrom(rig, (hand, feet) => RailPoint(ship, hand, feet));
                }
            }
        }

        /// <summary>Where a bomb thrown from the deck at someone below leaves from: over the rail on their side.</summary>
        private static Vector3 RailPoint(SkyShip ship, Vector3 hand, Vector3 feet)
        {
            if (ship.IsOnDeck(feet)) return hand;
            Vector3 local = ship.LocalOf(hand), to = ship.LocalOf(feet) - local;
            to.Y = 0f;
            if (to.LengthSquared() < 4f || local.Y < -1f) return hand;
            to = to.Normalized();
            float lo = 0f, hi = 60f;
            for (int n = 0; n < 20; n++)
            {
                float mid = (lo + hi) * 0.5f;
                if (DesertSkyIslands.Inside(ship.Plan, local.X + to.X * mid, local.Z + to.Z * mid) > 0f) lo = mid; else hi = mid;
            }
            Vector3 rail = local + to * (lo + 1f);
            rail.Y = DesertIsland.DeckY + 1.5f;
            return ship.WorldOf(rail);
        }

        /// <summary>A ship whose crew is out goes for whoever it can: its grenadiers throw over the rail at a captain below,
        /// and boarders slide down ropes round one under the hull.</summary>
        private void Raid(SkyShip ship)
        {
            DesertTarget under = null;
            float best = float.MaxValue;
            Vector3 hull = ship.WorldOf(new Vector3(0f, S.GunDeck, 0f));
            foreach (DesertTarget who in Enemies.Party)
            {
                if (!who.IsStanding || ship.IsOnDeck(who.Position())) continue;
                Vector3 p = who.Position();
                float flat = new Vector2(p.X - hull.X, p.Z - hull.Z).Length();
                if (flat < best && hull.Y - p.Y > 5f)
                {
                    best = flat;
                    under = who;
                }
            }
            if (under == null) return;
            Vector3 feet = under.Position();

            foreach (EnemyRig rig in Enemies.GuardsOf(Unit(ship.Plan)))
            {
                if (rig.Behavior != EnemyBehaviorKind.Lobber || ship.LocalOf(rig.GlobalPosition).Y < -1f) continue;
                float wait = ship.Throws.TryGetValue(rig, out float w) ? w - 0.25f : 1.5f + (float)_shipRng.NextDouble() * 2f;
                Vector3 r = rig.GlobalPosition;
                if (wait <= 0f && new Vector2(feet.X - r.X, feet.Z - r.Z).Length() < 45f && r.Y - feet.Y > 5f)
                {
                    rig.WakeUp();
                    if (rig.Throw()) wait = 6.5f + (float)_shipRng.NextDouble() * 3.0f;
                }
                ship.Throws[rig] = wait;
            }

            ship.BoardIn -= 0.25f;
            int fightingHaulers = ship.HaulersAlive - ship.Hauling;
            if (ship.BoardIn > 0f || ship.Boarded >= 4 || best > 30f || fightingHaulers >= 3) return;
            ship.BoardIn = 28f + (float)_shipRng.NextDouble() * 12f;
            int count = ship.Boarded == 3 ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                float side = (i + ship.Boarded) % 2 == 0 ? -1f : 1f;
                Vector3 top = ship.WorldOf(new Vector3(side * (S.HullHalfX + 0.7f), S.GunDeck - 0.4f, -4f + 8f * i));
                if (Enemies.DropBoarder(top) != null) ship.Boarded++;
            }
            Enemies.OnPlaySound?.Invoke("whistle", hull, 1f, 0.8f);
        }

        private void ConquerShip(SkyShip ship, bool dropInHold = true)
        {
            Isle plan = ship.Plan;
            DesertMode.Taken.Add(Memory(plan, TakenSlot));
            _shipsWonInRun++;
            if (ship.IsFlagship) { _flagshipActive = false; _flagshipDefeated = true; }
            int coins = ship.IsFlagship ? PirateEvents.FlagshipDoubloons : ship.IsGhost ? (int)(S.Coins * PirateEvents.GhostLootMultiplier) : S.Coins;
            WorldServices?.DepositOboli(coins);
            if (dropInHold) ShipLoot(ship);
            OnShipWon?.Invoke(ship);
            if (dropInHold)
                foreach (DesertTarget who in Enemies.Party)
                    if (who.Position().DistanceTo(ship.GlobalPosition) < 90f)
                        OnBanner?.Invoke(who.Seat, $"{plan.name.ToUpperInvariant()} È TUA",
                            $"La ciurma di {ship.Captain} non c'è più: {coins} dobloni nella stiva. Lo scrigno e il carico nella stiva ora sono tuoi.");
        }

        /// <summary>The chest in the hold, shut until the ship is taken.</summary>
        private static void ShipChest(SkyShip ship)
        {
            Isle p = ship.Plan;
            long memory = Memory(p, ChestSlot);
            if (DesertMode.Taken.Contains(memory)) return;
            S.Chest(out float x, out float y, out float z);
            ScrignoChestNode chest = ScrignoChestNode.Build(ship, new Vector3(x, y, z), 180f, 0, S.ChestGrade, true);
            chest.Depth = S.ChestGrade;
            chest.OnSpent = () => DesertMode.Taken.Add(memory);
            chest.Shut = () => IsTaken(p) ? null : "SCRIGNO DELLA CIURMA — si apre quando la nave è tua";
            ship.Chest = chest;
        }

        /// <summary>What lies in the hold of a taken ship, to be carried off to the stores.</summary>
        private void ShipLoot(SkyShip ship)
        {
            Isle plan = ship.Plan;
            S.Chest(out float chestX, out float chestY, out float chestZ);
            var hold = S.Hold(ship.Serial);
            for (int i = 0; i < hold.Length; i++)
            {
                var (id, amount) = hold[i];
                long memory = Memory(plan, HoldSlot + i);
                if (DesertMode.Taken.Contains(memory)) continue;
                Vector3 at = ship.WorldOf(new Vector3(chestX - 1.6f + 1.6f * i, chestY + 0.4f, chestZ + 1.6f));
                RisorsaDef def = Risorse.Of(id);
                string label = def != null ? $"{amount} {def.nome}" : id;
                Color glow = def != null ? new Color(def.r, def.g, def.b) : new Color(0.95f, 0.8f, 0.32f);
                Enemies.Keep(Unit(plan), Enemies.SpawnPickup(at, label, PickupVisualKind.Relic, glow, 0f, who =>
                {
                    DesertMode.Taken.Add(memory);
                    WorldServices?.DepositResource(id, amount);
                    Enemies.OnToast?.Invoke(who, $"+{label}: nella stiva");
                    Enemies.OnPlaySound?.Invoke("pickup_relic", at, 0.8f, 1f);
                }));
            }
        }
    }
}
