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
        private const int TakenSlot = 0, CaptainSlot = 1, ChestSlot = 2, HoldSlot = 10;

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

        public void Build(int seed, int growth, Material rock)
        {
            foreach (Isle plan in DesertSkyIslands.Place(seed, growth))
            {
                var isle = new SkyIsle { Name = $"SkyIsle{plan.kind}", Plan = plan, Position = new Vector3(plan.x, plan.floor, plan.z) };
                AddChild(isle);
                Raise(isle, rock);
                _isles.Add(isle);
                _lines.Add(isle);
            }
        }

        public void Tick(float dt, float night)
        {
            Camera3D eye = GetViewport()?.GetCamera3D();
            foreach (SkyIsle isle in _isles) isle.Animate(dt, night, eye);
            if (Enemies == null) return;
            Announce(dt);
            _look -= dt;
            if (_look > 0f) return;
            _look = 0.25f;
            foreach (SkyIsle isle in _isles) Keep(isle);
        }

        /// <summary>Once a run, a little after it begins, the captain is told that there is more in the sky than their own
        /// island: nobody looks for what they do not know is there.</summary>
        private void Announce(float dt)
        {
            if (_announceIn <= 0f || _isles.Count == 0) return;
            _announceIn -= dt;
            if (_announceIn > 0f) return;
            Isle wreck = _isles[0].Plan;
            foreach (DesertTarget who in Enemies.Party)
            {
                string way = DesertHudController.SectorDirection(who.Position(), wreck.x, wreck.z);
                OnBanner?.Invoke(who.Seat, "ALTRE ISOLE IN CIELO",
                    $"Sulla carta sono i rombi azzurri. Il relitto, a {way}, si raggiunge con la tuta alare.");
            }
        }

        /// <summary>The enemies were swept away (a new run, a fall): the crews come out again when someone is near.</summary>
        public void Unman()
        {
            foreach (SkyIsle isle in _isles) isle.Manned = false;
        }

        /// <summary>A new run: nothing is taken yet, the chests are shut.</summary>
        public void Reset()
        {
            _announceIn = AnnounceAfter;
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
                var min = new Vector2(origin.X - plan.HalfX + 2f, origin.Z - plan.HalfZ + 2f);
                var max = new Vector2(origin.X + plan.HalfX - 2f, origin.Z + plan.HalfZ - 2f);
                var ground = new Rect2(origin.X - plan.HalfX, origin.Z - plan.HalfZ, plan.HalfX * 2f, plan.HalfZ * 2f);
                var crew = new List<SiteGuard>();
                foreach (DesertSkyIslands.Hand hand in DesertSkyIslands.Crew(plan))
                {
                    bool captain = hand.title != null;
                    if (captain && DesertMode.BossesDown.Contains(Memory(plan, CaptainSlot))) continue;
                    crew.Add(new SiteGuard(hand.kind, origin + new Vector3(hand.x, 0.1f, hand.z), min, max, ground, hand.health, 1f,
                        hand.title, Memory: captain ? Memory(plan, CaptainSlot) : 0, LordHealth: captain ? 900f : 0f));
                }
                isle.Left = crew.Count;
                Enemies.Garrison(Unit(plan), crew);
            }

            // what lies about stays until it is carried off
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
            foreach (DesertTarget who in Enemies.Party)
                if (who.Position().DistanceTo(isle.GlobalPosition) < 90f)
                    OnBanner?.Invoke(who.Seat, $"{plan.name.ToUpperInvariant()} È TUA", $"La ciurma non c'è più: {coins} dobloni nella stiva.");
        }

        private void Greet(SkyIsle isle, int seat)
        {
            Isle plan = isle.Plan;
            string line = IsTaken(plan) ? "È già tua."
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

        /// <summary>The second line of the objective for someone aboard one of them, or null.</summary>
        public string ObjectiveText(Vector3 p)
        {
            SkyIsle isle = Under(p);
            if (isle == null) return null;
            string way = "per scendere: la corda, o salta e tieni premuto salto (tuta alare)";
            string crew = IsTaken(isle.Plan) ? "è tua" : !isle.Manned ? "la ciurma ti aspetta"
                : isle.Left == 1 ? "della ciurma ne resta uno" : $"ciurma rimasta: {isle.Left}";
            return $"{isle.Plan.name}: {crew}  ·  {way}";
        }

        /// <summary>The rope an eye is on within reach, with what the key would do with it.</summary>
        public SkyIsle RopeAt(Vector3 eye, Vector3 look, out string prompt)
        {
            prompt = null;
            foreach (SkyIsle isle in _isles)
                if (isle.TryAimRope(eye, look, DesertIsland.GrabReach, out _, out _))
                {
                    prompt = isle.IsOnDeck(eye) ? "AGGANCIATI ALLA CORDA E SCENDI" : $"AGGANCIATI ALLA CORDA E SALI: {isle.Plan.name.ToUpperInvariant()}";
                    return isle;
                }
            return null;
        }

        /// <summary>One of the islands, with its rope.</summary>
        public sealed partial class SkyIsle : Node3D, IRopeHost
        {
            private const int Segments = 24;

            public Isle Plan;
            /// <summary>Its crew is out, and how many of it are left.</summary>
            public bool Manned;
            public int Left;
            public readonly HashSet<int> Greeted = new();
            public Node3D Chest;

            private readonly List<MeshInstance3D> _rope = new(Segments);
            private readonly List<(OmniLight3D light, float day, float night)> _lamps = new();
            private Node3D _beam;
            private float _clock;

            public void Lamp(Vector3 at, Color colour, float range, float day, float night)
            {
                var light = new OmniLight3D
                {
                    Position = at, LightColor = colour, OmniRange = range, LightEnergy = day, ShadowEnabled = false,
                    DistanceFadeEnabled = true, DistanceFadeBegin = 240f, DistanceFadeLength = 80f
                };
                AddChild(light);
                _lamps.Add((light, day, night));
            }

            public void Beam(Node3D beam) => _beam = beam;

            public void Rope(Material material)
            {
                var mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 1f, RadialSegments = 8, Rings = 0 };
                for (int i = 0; i < Segments; i++)
                {
                    var seg = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                    AddChild(seg);
                    _rope.Add(seg);
                }
            }

            public void Animate(float dt, float night, Camera3D eye)
            {
                _clock += Mathf.Min(dt, 0.1f);
                foreach (var (light, day, dark) in _lamps) light.LightEnergy = Mathf.Lerp(day, dark, night);
                if (_beam != null)
                {
                    _beam.Visible = night > 0.2f;
                    _beam.RotateY(dt * 0.55f);
                }
                if (eye == null) return;
                float top = RopeLength;
                for (int i = 0; i < _rope.Count; i++)
                {
                    Vector3 a = RopePointAt(top * i / Segments), b = RopePointAt(top * (i + 1) / Segments);
                    float length = Mathf.Max(0.001f, a.DistanceTo(b));
                    Vector3 mid = (a + b) * 0.5f, dir = (b - a) / length, axis = Vector3.Up.Cross(dir);
                    // thicker the farther it is, or from the sand it would not be there at all
                    float width = Mathf.Clamp(eye.GlobalPosition.DistanceTo(mid) * 0.0032f, 0.05f, 1.1f);
                    Basis turn = axis.LengthSquared() > 1e-6f
                        ? new Basis(axis.Normalized(), Mathf.Acos(Mathf.Clamp(Vector3.Up.Dot(dir), -1f, 1f)))
                        : Basis.Identity;
                    _rope[i].GlobalTransform = new Transform3D(turn * Basis.FromScale(new Vector3(width / 0.12f, length, width / 0.12f)), mid);
                }
            }

            public Vector3 WorldOf(Vector3 local) => GlobalPosition + local;
            public Vector3 LocalOf(Vector3 world) => world - GlobalPosition;

            public bool IsOnDeck(Vector3 world)
            {
                Vector3 local = LocalOf(world);
                return local.Y > -1.5f && local.Y < 30f && DesertSkyIslands.Inside(Plan, local.X, local.Z) > -1.5f;
            }

            public Vector3 RopeTop => WorldOf(new Vector3(Plan.outX * (Plan.edge + DesertSkyIslands.RopeOut),
                DesertSkyIslands.RopeTopHeight, Plan.outZ * (Plan.edge + DesertSkyIslands.RopeOut)));

            public float RopeLength => Plan.RopeLength;
            public float HandsAboveFeet => 1.85f;
            public float RopeLowestHands => Mathf.Max(0.6f, RopeLength - (HandsAboveFeet - 0.12f));
            public float RopeDeckHands => DesertSkyIslands.RopeTopHeight - HandsAboveFeet - DesertIsland.DeckY;

            public Vector3 LandingWorldPos
            {
                get
                {
                    DesertSkyIslands.Landing(Plan, out float x, out float z);
                    return WorldOf(new Vector3(x, DesertIsland.DeckY + 0.05f, z));
                }
            }

            public Vector3 RopePointAt(float depth)
            {
                float d = Mathf.Clamp(depth, 0f, RopeLength);
                DesertIsland.RopeSway(d / RopeLength, _clock + Plan.index * 3.7f, 0f, out float dx, out float dz);
                Vector3 top = RopeTop;
                return new Vector3(top.X + dx, top.Y - d, top.Z + dz);
            }

            public bool TryAimRope(Vector3 origin, Vector3 dir, float range, out float depth, out Vector3 point)
            {
                Vector3 top = RopeTop;
                float most = Mathf.Max(0.6f, RopeLength - 0.2f);
                depth = Mathf.Clamp(top.Y - origin.Y, 0.6f, most);
                point = default;
                if (new Vector2(top.X - origin.X, top.Z - origin.Z).Length() > range + 2f) return false;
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
                return (to - dir * ahead).Length() <= Mathf.Max(0.55f, to.Length() * 0.028f);
            }

            /// <summary>Takes hold of the rope, if the player is looking at it.</summary>
            public void Climb(PlayerRig player)
            {
                if (TryAimRope(player.GlobalPosition + Vector3.Up * 1.4f, -player.GlobalTransform.Basis.Z, DesertIsland.GrabReach + 1.5f, out float depth, out _))
                    player.BeginRopeClimb(this, depth);
            }
        }
    }
}
