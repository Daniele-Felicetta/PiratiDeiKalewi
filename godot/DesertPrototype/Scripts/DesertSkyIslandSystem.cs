using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using Isle = PryingEyes.Deserto.DesertSkyIslands.Isle;
using Kind = PryingEyes.Deserto.DesertSkyIslands.Kind;

namespace DesertPrototype
{
    /// <summary>The other islands in the sky of Pirati dei Kalewi (where each is and what is on it: DesertSkyIslands). Each is
    /// anchored over the sand with a rope to climb. Its crew comes out when a captain draws near up there, the island is
    /// taken once none of them is left, and what lies on it goes to the cathedral's stores.</summary>
    public partial class DesertSkyIslandSystem : Node3D
    {
        // a crew comes out within Near metres in plan of someone not more than UpFrom under the deck, and goes back in when
        // everybody is farther than Gone or deeper than GoneBelow
        private const float Near = 150f, Gone = 230f, UpFrom = 60f, GoneBelow = 90f;
        // what is remembered about an island (DesertMode.Taken): see Memory
        private const int TakenSlot = 0, CaptainSlot = 1, ChestSlot = 2, HoldSlot = 10, CrewSlot = 20, GunnerSlot = 40;

        public DesertEnemyDirector Enemies { get; set; }
        public IDesertWorldServices WorldServices { get; set; }
        /// <summary>A banner for one player: seat, title, line.</summary>
        public Action<int, string, string> OnBanner { get; set; }

        private readonly List<SkyIsle> _isles = new();
        private readonly List<IRopeHost> _lines = new();
        private float _look;
        private const float AnnounceAfter = 25f;
        private float _announceIn = AnnounceAfter;

        public IReadOnlyList<SkyIsle> Isles => _isles;
        /// <summary>The ropes, for the grapple.</summary>
        public IReadOnlyList<IRopeHost> Lines => _lines;

        public static long Memory(Isle plan, int slot) => -((plan.index + 1) * 1000L + slot);
        private static (long, int) Unit(Isle plan) => (long.MinValue + plan.index, 0);
        public static bool IsTaken(Isle plan) => DesertMode.Taken.Contains(Memory(plan, TakenSlot));
        /// <summary>The mark of an island's n-th gunner, once fallen.</summary>
        public static long GunnerMemory(Isle plan, int n) => Memory(plan, GunnerSlot + n);

        /// <summary>The islands of a world. <paramref name="anchored"/>: the five anchored islands too (the first tries at
        /// islands in the sky, before the ships; nothing builds them any more but the old self-checks).</summary>
        public void Build(int seed, int growth, Material rock, bool anchored = false)
        {
            _worldSeed = seed == 0 ? 1 : seed;
            _rockMat = rock;
            Isle[] plans = anchored ? DesertSkyIslands.Place(seed, growth) : Array.Empty<Isle>();
            _thermals = DesertSkyIslands.Thermals(plans);
            _linePlans = DesertSkyIslands.Lines(plans);
            foreach (Isle plan in plans)
            {
                var isle = new SkyIsle { Name = $"SkyIsle{plan.kind}", Plan = plan, Position = new Vector3(plan.x, plan.floor, plan.z) };
                AddChild(isle);
                Raise(isle, rock);
                _isles.Add(isle);
                _lines.Add(isle);
            }
            BuildAir();
        }

        public void Tick(float dt, float night)
        {
            TickShips(dt);
            foreach (SkyIsle isle in _isles) isle.Animate(dt, night);
            TickAir(dt);
            if (Enemies == null) return;
            TickGuns(dt);
            Announce(dt);
            _look -= dt;
            if (_look > 0f) return;
            _look = 0.25f;
            foreach (SkyIsle isle in _isles.ToArray())
            {
                if (isle is SkyShip ship) KeepShip(ship);
                else Keep(isle);
            }
            AimGuns();
            LookAtAir();
        }

        /// <summary>Once a run, a little after it begins, the captain is told that there is more in the sky than their own
        /// island: nobody looks for what they do not know is there.</summary>
        private void Announce(float dt)
        {
            if (_announceIn <= 0f || _isles.Count == 0 || _isles[0] is SkyShip) return;
            _announceIn -= dt;
            if (_announceIn > 0f) return;
            Isle wreck = _isles[0].Plan;
            foreach (DesertTarget who in Enemies.Party)
            {
                string way = DesertHudController.SectorDirection(who.Position(), wreck.x, wreck.z);
                OnBanner?.Invoke(who.Seat, "ALTRE ISOLE IN CIELO",
                    $"Sulla carta sono i rombi azzurri; il relitto è a {way}. Accanto a ognuna sale un mulinello di sabbia: in tuta alare ti porta fino al ponte.");
            }
        }

        /// <summary>The enemies were swept away (a new run, a fall): the crews come out again when someone is near.</summary>
        public void Unman()
        {
            foreach (SkyIsle isle in _isles) isle.Manned = false;
            UnmanShips();
            StandDown();
        }

        /// <summary>A new run: nothing is taken yet, the chests are shut, no ship is about.</summary>
        public void Reset()
        {
            ResetShips();
            _announceIn = AnnounceAfter;
            _toldOfAir.Clear();
            _toldOfGuns.Clear();
            StandDown();
            foreach (SkyIsle isle in _isles)
            {
                if (isle.Manned) Enemies?.Withdraw(Unit(isle.Plan));
                isle.Manned = false;
                isle.Greeted.Clear();
                Hoard(isle);
            }
        }

        private void Keep(SkyIsle isle)
        {
            bool near = false, stay = false;
            foreach (DesertTarget who in Enemies.Party)
            {
                Vector3 p = who.Position();
                float flat = new Vector2(p.X - isle.GlobalPosition.X, p.Z - isle.GlobalPosition.Z).Length();
                float below = isle.GlobalPosition.Y - p.Y;
                near |= flat < Near && below < UpFrom;
                stay |= flat < Gone && below < GoneBelow;
                if (who.Standing() && below > -6f && isle.IsOnDeck(p) && isle.Greeted.Add(who.Seat)) Greet(isle, who.Seat);
            }

            Isle plan = isle.Plan;
            if (!isle.Manned)
            {
                if (near) Man(isle);
            }
            else if (!stay)
            {
                Enemies.Withdraw(Unit(plan));
                isle.Manned = false;
                foreach (SkyGun gun in isle.Cannons) gun.Quench();
            }
            else if (!IsTaken(plan))
            {
                // one that has gone over the side is gone
                isle.Left = Enemies.GuardsLeft(Unit(plan), isle.GlobalPosition.Y - 12f);
                if (isle.Left == 0) Conquer(isle);
            }
        }

        private void Man(SkyIsle isle)
        {
            Isle plan = isle.Plan;
            Vector3 origin = isle.GlobalPosition;
            isle.Manned = true;
            isle.Left = 0;
            if (!IsTaken(plan))
            {
                var ground = new Rect2(origin.X - plan.HalfX, origin.Z - plan.HalfZ, plan.HalfX * 2f, plan.HalfZ * 2f);
                // while nobody is about each wanders round its spot, never off the deck; a gunner stays by his gun
                (Vector2 min, Vector2 max) Beat(DesertSkyIslands.Hand hand, float most)
                {
                    DesertSkyIslands.Beat(plan, hand.x, hand.z, most, out float x0, out float z0, out float x1, out float z1);
                    return (new Vector2(origin.X + x0, origin.Z + z0), new Vector2(origin.X + x1, origin.Z + z1));
                }
                // each hand is remembered: one that has fallen does not come back with the others
                var crew = new List<SiteGuard>();
                DesertSkyIslands.Hand[] hands = DesertSkyIslands.Crew(plan);
                for (int n = 0; n < hands.Length; n++)
                {
                    DesertSkyIslands.Hand hand = hands[n];
                    bool captain = hand.title != null;
                    long memory = Memory(plan, captain ? CaptainSlot : CrewSlot + n);
                    if (captain ? DesertMode.BossesDown.Contains(memory) : DesertMode.Taken.Contains(memory)) continue;
                    var (min, max) = Beat(hand, DesertSkyIslands.CrewBeat);
                    crew.Add(new SiteGuard(hand.kind, origin + new Vector3(hand.x, 0.1f, hand.z), min, max, ground, hand.health, 1f,
                        hand.title, Memory: memory, LordHealth: captain ? 900f : 0f));
                }
                DesertSkyIslands.Hand[] gunners = DesertSkyIslands.Gunners(plan, isle.GunPlans);
                for (int n = 0; n < gunners.Length; n++)
                {
                    long memory = Memory(plan, GunnerSlot + n);
                    if (DesertMode.Taken.Contains(memory)) continue;
                    // a gunner does not leave his gun: he shoots from where he stands
                    var (min, max) = Beat(gunners[n], DesertSkyIslands.GunnerBeat);
                    crew.Add(new SiteGuard(gunners[n].kind, origin + new Vector3(gunners[n].x, 0.1f, gunners[n].z), min, max, ground,
                        gunners[n].health, 0f, Memory: memory));
                }
                isle.Left = crew.Count;
                Enemies.Garrison(Unit(plan), crew);
            }

            if (IsTaken(plan)) Unload(isle);
        }

        /// <summary>What lies about a taken island, until it is carried off to the stores (while the crew holds it, it is
        /// theirs).</summary>
        private void Unload(SkyIsle isle)
        {
            Isle plan = isle.Plan;
            Vector3 origin = isle.GlobalPosition;
            DesertSkyIslands.Chest(plan, out float chestX, out float chestZ);
            var hold = DesertSkyIslands.Hold(plan.kind);
            for (int i = 0; i < hold.Length; i++)
            {
                var (id, amount) = hold[i];
                long memory = Memory(plan, HoldSlot + i);
                if (DesertMode.Taken.Contains(memory)) continue;
                float a = i * Mathf.Tau / hold.Length + 0.6f;
                Vector3 at = origin + new Vector3(chestX + MathF.Cos(a) * 1.7f, 0.4f, chestZ + MathF.Sin(a) * 1.7f);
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

        private void Conquer(SkyIsle isle)
        {
            Isle plan = isle.Plan;
            DesertMode.Taken.Add(Memory(plan, TakenSlot));
            int coins = DesertSkyIslands.Coins(plan.kind);
            WorldServices?.DepositOboli(coins);
            Unload(isle);
            foreach (DesertTarget who in Enemies.Party)
                if (who.Position().DistanceTo(isle.GlobalPosition) < 90f)
                    OnBanner?.Invoke(who.Seat, $"{plan.name.ToUpperInvariant()} È TUA",
                        $"La ciurma non c'è più: {coins} dobloni nella stiva. Lo scrigno e il carico ora sono tuoi.");
        }

        private void Greet(SkyIsle isle, int seat)
        {
            Isle plan = isle.Plan;
            string line = IsTaken(plan) ? "È già tua."
                : plan.kind == Kind.Skull && DesertMode.BossesDown.Contains(Memory(plan, CaptainSlot))
                    ? "Il capitano è già caduto: restano i suoi. Falli fuori e l'isola è tua."
                : plan.kind == Kind.Skull ? "Il capitano è in casa. Fa' fuori lui e i suoi, e l'isola è tua."
                : "Ha la sua ciurma. Falli fuori tutti e l'isola è tua.";
            OnBanner?.Invoke(seat, plan.name.ToUpperInvariant(), line);
        }

        /// <summary>The island someone at that point stands on, or null.</summary>
        public SkyIsle Under(Vector3 p)
        {
            foreach (SkyIsle isle in _isles)
                if (p.Y - isle.GlobalPosition.Y < 12f && isle.IsOnDeck(p)) return isle;
            return null;
        }

        /// <summary>The second line of the objective for someone aboard one of them, or near an enemy ship, or null.</summary>
        public string ObjectiveText(Vector3 p)
        {
            SkyIsle isle = Under(p);
            if (isle != null)
            {
                string way = isle is SkyShip ? "per scendere: la cima a poppa del ponte dei cannoni, o salta e tieni premuto salto (tuta alare)"
                    : "per scendere: la corda, o salta e tieni premuto salto (tuta alare)";
                string crew;
                if (IsTaken(isle.Plan)) crew = "è tua";
                else if (!isle.Manned) crew = "la ciurma ti aspetta";
                else if (isle is SkyShip aboardShip && Enemies != null)
                {
                    int deck = 0, hold = 0, hull = 0;
                    foreach (EnemyRig rig in Enemies.GuardsOf(Unit(aboardShip.Plan)))
                    {
                        float ly = aboardShip.LocalOf(rig.GlobalPosition).Y;
                        if (ly > -1.5f) deck++;
                        else if (ly > DesertSkyShips.Sole) hold++;
                        else hull++;
                    }
                    int total = deck + hold + hull;
                    var parts = new List<string>(3);
                    if (deck > 0) parts.Add($"{deck} ponte");
                    if (hold > 0) parts.Add($"{hold} stiva");
                    if (hull > 0) parts.Add($"{hull} cannoni");
                    string detail = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : "";
                    crew = total == 1 ? $"della ciurma ne resta uno{detail}" : $"ciurma rimasta: {total}{detail}";
                }
                else crew = isle.Left == 1 ? "della ciurma ne resta uno" : $"ciurma rimasta: {isle.Left}";
                return $"{isle.Plan.name}: {crew}  ·  {way}";
            }

            // near an active enemy ship: show haulers & hull status so the player knows how close it is to stopping or sinking
            SkyShip nearest = null;
            float best = 145f;
            foreach (SkyShip ship in _ships)
            {
                if (!IsInstanceValid(ship) || ship.Sinking || IsTaken(ship.Plan)) continue;
                float flat = new Vector2(p.X - ship.GlobalPosition.X, p.Z - ship.GlobalPosition.Z).Length();
                if (flat < best) { best = flat; nearest = ship; }
            }
            if (nearest == null) return null;
            int hullPct = Mathf.Clamp(Mathf.RoundToInt(100f * nearest.HullHealth / Mathf.Max(1f, nearest.MaxHullHealth)), 0, 100);
            string hullState = DesertShipBattle.IsBurning(nearest.HullHealth, nearest.MaxHullHealth) ? $"scafo {hullPct}% IN FIAMME" : $"scafo {hullPct}%";
            string haulState = nearest.HaulersAlive == 0 ? "FERMA · sali dalla cima a poppa" : $"alatori {nearest.HaulersAlive}/{DesertSkyShips.Haulers}";
            return $"{nearest.Plan.name}: {haulState}  ·  {hullState}";
        }

        /// <summary>One of the islands, with its rope. An island-ship is one that sails (<see cref="SkyShip"/>).</summary>
        public partial class SkyIsle : Node3D, IRopeHost
        {
            protected const int Segments = 24;

            public Isle Plan;
            /// <summary>Its crew is out, and how many of it are left.</summary>
            public bool Manned;
            public int Left;
            public readonly HashSet<int> Greeted = new();
            public Node3D Chest;

            private readonly List<MeshInstance3D> _rope = new(Segments);
            private readonly List<(OmniLight3D light, float day, float night, float flicker)> _lamps = new();
            private Node3D _beam;
            protected float _clock;

            /// <summary>A light of the island, brighter at night; a fire's flickers by as much as 'flicker' of it.</summary>
            public void Lamp(Vector3 at, Color colour, float range, float day, float night, float flicker = 0f)
            {
                var light = new OmniLight3D
                {
                    Position = at, LightColor = colour, OmniRange = range, LightEnergy = day, ShadowEnabled = false,
                    DistanceFadeEnabled = true, DistanceFadeBegin = 240f, DistanceFadeLength = 80f
                };
                AddChild(light);
                _lamps.Add((light, day, night, flicker));
            }

            public void Beam(Node3D beam) => _beam = beam;

            public void TintLamps(Color tint)
            {
                for (int i = 0; i < _lamps.Count; i++)
                    if (IsInstanceValid(_lamps[i].light)) _lamps[i].light.LightColor = tint;
            }

            public void Rope(Material material)
            {
                var mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 1f, RadialSegments = 8, Rings = 0 };
                for (int i = 0; i < Segments; i++)
                {
                    // widened by its look with the distance of each view's eye (LineLook): the box must hold the widest
                    var seg = new MeshInstance3D
                    {
                        Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                        CustomAabb = new Aabb(new Vector3(-0.6f, -0.5f, -0.6f), new Vector3(1.2f, 1f, 1.2f))
                    };
                    AddChild(seg);
                    _rope.Add(seg);
                }
            }

            public virtual void Animate(float dt, float night)
            {
                _clock += Mathf.Min(dt, 0.1f);
                for (int i = 0; i < _lamps.Count; i++)
                {
                    var (light, day, dark, flicker) = _lamps[i];
                    float shake = flicker <= 0f ? 0f
                        : flicker * (0.55f * Mathf.Sin(_clock * 9.7f + i) * Mathf.Sin(_clock * 3.1f + i * 2f) + 0.45f * Mathf.Sin(_clock * 23.3f + i * 3f));
                    light.LightEnergy = Mathf.Lerp(day, dark, night) * (1f + shake);
                }
                if (_beam != null)
                {
                    _beam.Visible = night > 0.2f;
                    _beam.RotateY(dt * 0.55f);
                }
                float top = RopeLength;
                for (int i = 0; i < _rope.Count; i++)
                    _rope[i].GlobalTransform = SkyLine.Piece(RopePointAt(top * i / Segments), RopePointAt(top * (i + 1) / Segments));
            }

            /// <summary>The island's frame: a ship turns as it sails.</summary>
            public Vector3 WorldOf(Vector3 local) => GlobalTransform * local;
            public Vector3 LocalOf(Vector3 world) => GlobalTransform.AffineInverse() * world;

            /// <summary>On it: on the deck or over it (a ship's lower floors too).</summary>
            public virtual bool IsOnDeck(Vector3 world)
            {
                Vector3 local = LocalOf(world);
                return local.Y > -1.5f && local.Y < 30f && DesertSkyIslands.Inside(Plan, local.X, local.Z) > -1.5f;
            }

            public virtual Vector3 RopeTop => WorldOf(new Vector3(Plan.outX * (Plan.edge + DesertSkyIslands.RopeOut),
                DesertSkyIslands.RopeTopHeight, Plan.outZ * (Plan.edge + DesertSkyIslands.RopeOut)));

            public virtual float RopeLength => Plan.RopeLength;
            public float HandsAboveFeet => 1.85f;
            public float RopeLowestHands => Mathf.Max(0.6f, RopeLength - (HandsAboveFeet - 0.12f));
            public virtual float RopeDeckHands => DesertSkyIslands.RopeTopHeight - HandsAboveFeet - DesertIsland.DeckY;

            public virtual Vector3 LandingWorldPos
            {
                get
                {
                    DesertSkyIslands.Landing(Plan, out float x, out float z);
                    return WorldOf(new Vector3(x, DesertIsland.DeckY + 0.05f, z));
                }
            }

            /// <summary>How far the foot of the rope trails behind (m/s of the island's own way, along its +z).</summary>
            protected virtual float RopeDrag => 0f;
            /// <summary>Minimum aim cone radius (m) and angular slope for grabbing this rope.</summary>
            protected virtual float RopeAimRadius => 0.55f;
            protected virtual float RopeAimSlope => 0.028f;

            public Vector3 RopePointAt(float depth)
            {
                float d = Mathf.Clamp(depth, 0f, RopeLength);
                DesertIsland.RopeSway(d / Mathf.Max(1f, RopeLength), _clock + Plan.index * 3.7f, RopeDrag, out float dx, out float dz);
                Vector3 top = RopeTop;
                Vector3 sway = GlobalBasis.Orthonormalized() * new Vector3(dx, 0f, dz);
                return new Vector3(top.X + sway.X, top.Y - d, top.Z + sway.Z);
            }

            public bool TryAimRope(Vector3 origin, Vector3 dir, float range, out float depth, out Vector3 point)
            {
                Vector3 top = RopeTop;
                float most = Mathf.Max(0.6f, RopeLength - 0.2f);
                depth = Mathf.Clamp(top.Y - origin.Y, 0.6f, most);
                point = default;
                if (new Vector2(top.X - origin.X, top.Z - origin.Z).Length() > range + 2f + RopeDrag * 0.45f) return false;
                Vector2 flat = new(dir.X, dir.Z);
                if (flat.LengthSquared() >= 1e-4f)
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 r = RopePointAt(depth);
                        float t = Mathf.Clamp(new Vector2(r.X - origin.X, r.Z - origin.Z).Dot(flat) / flat.LengthSquared(), 0f, range);
                        depth = Mathf.Clamp(top.Y - (origin.Y + dir.Y * t), 0.6f, most);
                    }
                point = RopePointAt(depth);
                Vector3 to = point - origin;
                float ahead = to.Dot(dir);
                if (ahead <= 0f || to.Length() > range) return false;
                return (to - dir * ahead).Length() <= Mathf.Max(RopeAimRadius, to.Length() * RopeAimSlope);
            }

        }
    }
}
