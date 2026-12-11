using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes;

namespace DesertPrototype
{
    public enum MagicGesturePhase
    {
        Idle = 0,
        Charging = 1,
        Casting = 2,
        Recovering = 3
    }

    /// <summary>
    /// M5: Left-hand Witch Grimoire spells (6+1) &amp; Arsenal elemental weapon seals (6+1),
    /// wired to Rules/Magic (Grimoire, MagicState) and res://assets/Grimori/tavole.json.
    /// </summary>
    public partial class DesertMagicController : Node3D
    {
        public MagicState State { get; } = new MagicState();
        public IReadOnlyList<GrimoirePlateData> GrimoirePlates => _plates;

        public ISeatInputSource InputSource { get; set; }
        public Func<Camera3D> GetCamera { get; set; }
        public Func<Vector3> GetPlayerPosition { get; set; }
        /// <summary>The caster's body, origin at the feet.</summary>
        public Func<CollisionObject3D> GetPlayerBody { get; set; }
        /// <summary>The seat casting: kills are credited to it.</summary>
        public int Attacker { get; set; }
        public Func<bool> IsPlayerStill { get; set; }
        public Func<bool> CanUseOffHand { get; set; }
        public Func<int> GetActiveWeaponSlot { get; set; }
        public Func<float> GetPlayerHealth { get; set; }
        public Action<float> ApplyPlayerHealOrCost { get; set; }
        public Action<Vector3> RequestPlayerTeleport { get; set; }
        public Action<float, float, float> RequestViewKick { get; set; }
        public Func<Vector3, float, IEnumerable<EnemyRig>> FindEnemiesInRadius { get; set; }
        public Func<IReadOnlyList<SniperRig>> GetSnipers { get; set; }
        /// <summary>A spell struck: where, how hard, and whether it killed (the hit mark).</summary>
        public Action<Vector3, float, bool> OnSpellHit { get; set; }
        public Action<string, Vector3, float> OnPlaySound { get; set; }
        public Action<string> OnToast { get; set; }
        public Action<string, string> OnBanner { get; set; }
        public Action<Color, float, float> OnScreenFlash { get; set; }
        public Action<int> OnCastRecorded { get; set; }

        public MagicGesturePhase GesturePhase { get; private set; } = MagicGesturePhase.Idle;
        public string LastCastName { get; private set; } = "";
        public int StatCasts { get; private set; }
        public int StatInfusions { get; private set; }

        private List<GrimoirePlateData> _plates = new();
        private Node3D _offHandVisual;
        private MeshInstance3D _offHandSleeve;
        private Vector3 _offHandScale = Vector3.One;
        private uint _viewLayers;

        /// <summary>Split screen: the casting hand is drawn only for this player's camera.</summary>
        public uint ViewLayers
        {
            get => _viewLayers;
            set { _viewLayers = value; RenderLayers.Set(_offHandVisual, value != 0 ? value : 1u); RenderLayers.Set(_offHandSleeve, value != 0 ? value : 1u); }
        }
        private OmniLight3D _handGlow;
        private StandardMaterial3D _handGlowMat;
        private float _gestureTimer = 0f;
        private float _gestureDuration = 0.45f;
        private float _gestureCast = 0.2f;
        private Foe? _drain;
        private float _drainLeft, _drainTick, _auraTick;
        private bool _gestureCastFired = false;
        private int _pendingNode = -1;
        private bool _pendingInfusion = false;
        private readonly List<FireballProjectile> _fireballs = new();

        private sealed class FireballProjectile
        {
            public Node3D Node;
            public Vector3 Dir;
            public float Damage;
            public float Radius;
            public float Life;
        }

        public override void _Ready()
        {
            _plates = AssetLoader.LoadGrimoirePlates(DesertGrimoireView.Plates + "tavole.json");
            BuildOffHandVisual();
        }

        private void BuildOffHandVisual()
        {
            _offHandVisual = AssetLoader.InstantiateOrFallback("res://assets/Models/Mani/libera/mano_libera.fbx", () =>
            {
                var root = new Node3D { Name = "OffHandFallback" };
                root.AddChild(new MeshInstance3D
                {
                    Position = new Vector3(0.07f, 0f, 0f),
                    Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.045f, 0.065f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.15f, 0.13f), Roughness = 0.8f }
                });
                return root;
            });
            _offHandVisual.Name = "OffHandVisual";
            _offHandScale = _offHandVisual.Scale;
            _offHandVisual.Visible = false;
            AddChild(_offHandVisual);
            _offHandSleeve = PlayerRig.MakeSleeve("OffHandSleeve");
            _offHandSleeve.Visible = false;
            AddChild(_offHandSleeve);

            // a flicker of motes over the palm, not a solid ball
            CpuParticles3D motes = AfflictionLook.Puffs(new Color(1f, 0.55f, 0.2f), BaseMaterial3D.BlendModeEnum.Add, 18, 0.35f, 0.045f, new Vector3(0f, 0.25f, 0f), 0.08f);
            motes.Name = "PalmGlow";
            motes.LocalCoords = true;
            motes.EmissionSphereRadius = 0.022f;
            motes.Position = new Vector3(0.075f, 0.035f, 0f);   // the model's fingers run along +X, its palm faces +Y
            _handGlowMat = (StandardMaterial3D)motes.MaterialOverride;
            _offHandVisual.AddChild(motes);

            _handGlow = new OmniLight3D
            {
                Name = "HandLight",
                LightColor = new Color(1f, 0.55f, 0.2f),
                LightEnergy = 2.4f,
                OmniRange = 4.5f,
                Visible = false
            };
            _offHandVisual.AddChild(_handGlow);
            ViewLayers = _viewLayers;
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            bool still = IsPlayerStill != null && IsPlayerStill();
            State.Tick(dt, still);

            TickFireballs(dt);
            TickDrain(dt);
            TickEssenza(dt);
            TickGesture(dt);

            if (InputSource != null)
            {
                SeatInputState inp = InputSource.Sample(dt);
                if (inp.MagicPressed) TryCast();
                if (inp.InfusionPressed) TryInfusion();
                if (inp.CycleSpellPressed) CycleSpell();
                if (inp.CycleSealPressed) CycleInfusion();
            }
        }

        public bool BuyNode(Grimoire.Book book, int nodeIndex, Func<int, bool> trySpendPoints)
        {
            if (State.Status(book, nodeIndex) != Grimoire.Lock.Libero) return false;
            int price = State.Price(book, nodeIndex);
            if (trySpendPoints != null && !trySpendPoints(price)) return false;
            return State.Buy(book, nodeIndex);
        }

        public bool SelectSpell(int node) => State.Select(Grimoire.Book.Stregoneria, node);
        public bool SelectInfusion(int node) => State.Select(Grimoire.Book.Arsenale, node);

        public bool CycleSpell()
        {
            bool changed = State.Cycle(Grimoire.Book.Stregoneria);
            if (State.SelectedSpell >= 0)
                OnToast?.Invoke(Edition.F($"Magia: {Grimoire.Witch[State.SelectedSpell].name}"));
            return changed;
        }

        public bool CycleInfusion()
        {
            bool changed = State.Cycle(Grimoire.Book.Arsenale);
            if (State.SelectedInfusion >= 0)
                OnToast?.Invoke(Edition.F($"Sigillo: {Grimoire.Arsenal[State.SelectedInfusion].name}"));
            return changed;
        }

        public bool TryCast() => TryCast(State.SelectedSpell);

        public bool TryCast(int node)
        {
            if (node < Grimoire.FirstInner)
            {
                OnToast?.Invoke(Edition.T("Non conosci ancora nessuna magia."));
                return false;
            }
            float hp = GetPlayerHealth != null ? GetPlayerHealth() : 100f;
            if (!State.CanCast(node, false, hp, out string why))
            {
                if (!string.IsNullOrEmpty(why)) OnToast?.Invoke(why);
                OnPlaySound?.Invoke("book_no", Vector3.Zero, 1f);
                return false;
            }
            if (CanUseOffHand != null && !CanUseOffHand())
                return false;
            if (GesturePhase != MagicGesturePhase.Idle)
                return false;

            State.Pay(node, false, out float hpCost);
            if (hpCost > 0f)
            {
                ApplyPlayerHealOrCost?.Invoke(-hpCost);
                OnScreenFlash?.Invoke(new Color(0.85f, 0.08f, 0.08f), 0.35f, 0.25f);
            }

            StatCasts++;
            LastCastName = Grimoire.Witch[node].name;
            BeginGesture(node, false, State.CastSpeed, ColorOfSpell(node));
            return true;
        }

        public bool TryInfusion() => TryInfusion(State.SelectedInfusion);

        public bool TryInfusion(int node)
        {
            if (node < Grimoire.FirstInner)
            {
                OnToast?.Invoke(Edition.T("Non conosci ancora nessun sigillo."));
                return false;
            }
            float hp = GetPlayerHealth != null ? GetPlayerHealth() : 100f;
            if (!State.CanCast(node, true, hp, out string why))
            {
                if (!string.IsNullOrEmpty(why)) OnToast?.Invoke(why);
                OnPlaySound?.Invoke("book_no", Vector3.Zero, 1f);
                return false;
            }
            if (CanUseOffHand != null && !CanUseOffHand())
                return false;
            if (GesturePhase != MagicGesturePhase.Idle)
                return false;

            State.Pay(node, true, out _);
            StatInfusions++;
            LastCastName = Grimoire.Arsenal[node].name;
            BeginGesture(node, true, State.HandlingMult, ColorOfInfusion(node));
            return true;
        }

        /// <summary>Unity's gestures: how long each lasts and when the magic leaves the hand, in seconds.</summary>
        private static (float Duration, float Cast) Timing(int node, bool infusion) => infusion
            ? node switch { 12 => (1.62f, 1.10f), 13 => (1.74f, 1.26f), 14 => (1.70f, 1.10f), 15 => (1.72f, 1.14f), 16 => (1.52f, 0.97f), 17 => (1.74f, 1.14f), _ => (2.22f, 1.48f) }
            : node switch { 12 => (0.98f, 0.62f), 13 => (0.88f, 0.49f), 14 => (1.02f, 0.56f), 15 => (2.22f, 0.46f), 16 => (0.64f, 0.33f), 17 => (0.92f, 0.50f), _ => (1.74f, 1.18f) };

        /// <summary>The hand drops whatever it was doing (knocked down, dead).</summary>
        public void Cancel()
        {
            GesturePhase = MagicGesturePhase.Idle;
            _pendingNode = -1;
            _drain = null;
            if (_offHandVisual != null) _offHandVisual.Visible = _offHandSleeve.Visible = false;
            if (_handGlow != null) _handGlow.Visible = false;
        }

        private void BeginGesture(int node, bool infusion, float speed, Color color)
        {
            (float duration, float cast) = Timing(node, infusion);
            _pendingNode = node;
            _pendingInfusion = infusion;
            _gestureDuration = duration / speed;
            _gestureCast = cast / speed;
            _gestureTimer = 0f;
            _gestureCastFired = false;
            GesturePhase = MagicGesturePhase.Charging;

            if (_handGlowMat != null) _handGlowMat.AlbedoColor = color;
            if (_handGlow != null)
            {
                _handGlow.LightColor = color;
                _handGlow.Visible = true;
            }
            if (_offHandVisual != null)
                _offHandVisual.Visible = _offHandSleeve.Visible = true;

            Camera3D cam = GetCamera?.Invoke();
            if (cam != null)
                OnPlaySound?.Invoke("magia_gesto", cam.GlobalPosition, 1f);
        }

        private void TickGesture(float dt)
        {
            if (GesturePhase == MagicGesturePhase.Idle) return;

            _gestureTimer += dt;
            float u = Math.Clamp(_gestureTimer / _gestureDuration, 0f, 1f);

            Camera3D cam = GetCamera?.Invoke();
            if (cam != null && _offHandVisual != null)
            {
                // the hand comes up, holds, pushes as the magic leaves it and goes back down
                float raise = Mathf.SmoothStep(0f, 0.2f, _gestureTimer) * (1f - Mathf.SmoothStep(_gestureDuration - 0.22f, _gestureDuration, _gestureTimer));
                float push = MathF.Max(0f, 1f - MathF.Abs(_gestureTimer - _gestureCast) / 0.16f);
                // in the camera's own space, as if it hung from it (a rotation cannot be read off a mirrored camera)
                var at = new Vector3(-(0.26f - raise * 0.13f), -(0.34f - raise * 0.21f), -(0.34f + raise * 0.06f + push * 0.12f));
                // fingers toward the target, the palm up and a little inward, the forearm coming from below
                Vector3 fingers = new Vector3(0.22f, 0.2f + raise * 0.35f - push * 0.2f, -0.9f).Normalized();
                Vector3 palm = new Vector3(0.35f, 0.85f, 0.3f);
                palm = (palm - fingers * palm.Dot(fingers)).Normalized();
                Basis turn = new Basis(fingers, palm, fingers.Cross(palm)) * Basis.FromScale(_offHandScale);
                _offHandVisual.GlobalTransform = cam.GlobalTransform * new Transform3D(turn, at);
                _offHandSleeve.GlobalTransform = cam.GlobalTransform * PlayerRig.SleevePose(at, fingers, left: true);
            }

            if (!_gestureCastFired && _gestureTimer >= _gestureCast)
            {
                _gestureCastFired = true;
                GesturePhase = MagicGesturePhase.Casting;
                if (_pendingInfusion)
                    ExecuteInfusion(_pendingNode);
                else
                    ExecuteSpell(_pendingNode);
                OnCastRecorded?.Invoke(_pendingNode);
            }

            if (u >= 1f)
            {
                GesturePhase = MagicGesturePhase.Idle;
                _pendingNode = -1;
                if (_offHandVisual != null) _offHandVisual.Visible = _offHandSleeve.Visible = false;
                if (_handGlow != null) _handGlow.Visible = false;
            }
        }

        private void ExecuteInfusion(int node)
        {
            int slot = GetActiveWeaponSlot != null ? GetActiveWeaponSlot() : 0;
            State.ApplyInfusion(node, slot);
            Camera3D cam = GetCamera?.Invoke();
            Vector3 at = cam != null ? cam.GlobalPosition : GlobalPosition;
            OnPlaySound?.Invoke(node == Grimoire.Supreme ? "magia_essenza" : "magia_scintille", at, 1f);

            if (node == Grimoire.Supreme)
            {
                OnBanner?.Invoke(Edition.T("Arma Maledetta"), "Per quindici secondi danno doppio e munizioni infinite.");
                OnScreenFlash?.Invoke(ColorOfInfusion(node), 0.45f, 0.25f);
            }
            else
            {
                OnToast?.Invoke(Edition.F($"Sigillo: {Grimoire.Arsenal[node].name}"));
            }
        }

        private void ExecuteSpell(int node)
        {
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null) return;

            Vector3 eye = cam.GlobalPosition;
            Vector3 fwd = -cam.GlobalTransform.Basis.Z;
            Vector3 palm = Palm(cam);
            float dmgK = State.SpellDamage;
            float rangeK = State.SpellRange;

            switch (node)
            {
                case 12: // Fiamma Sacrilega: from the hand to what the crosshair rests on
                {
                    RequestViewKick?.Invoke(1.4f, -0.4f, 9f);
                    Vector3 aim = AimedAt(eye, fwd);
                    Vector3 from = palm + (aim - palm).Normalized() * 0.12f;
                    SpawnFireball(from, aim - from, 140f * dmgK, 3.5f * rangeK);
                    Glow(palm, ColorOfSpell(12), 3.2f, 6f, 0.18f);
                    OnPlaySound?.Invoke("magia_fuoco", palm, 1f);
                    break;
                }
                case 13: // Catena del Fulmine
                {
                    RequestViewKick?.Invoke(1.0f, (float)GD.RandRange(-0.7, 0.7), 14f);
                    CastChainLightning(palm, eye, fwd, 90f * dmgK, rangeK);
                    OnScreenFlash?.Invoke(ColorOfSpell(13), 0.1f, 0.05f);
                    OnPlaySound?.Invoke("magia_fulmine", palm, 1f);
                    break;
                }
                case 14: // Morsa di Gelo
                {
                    RequestViewKick?.Invoke(0.5f, 0f, 8f);
                    CastFrostCone(palm, eye, fwd, 60f * dmgK, 7f * rangeK);
                    OnPlaySound?.Invoke("magia_gelo", palm, 1f);
                    break;
                }
                case 15: // Sigillo di Sangue: a thread that drains for a second and a half
                {
                    RequestViewKick?.Invoke(0.4f, 0f, 6f);
                    StartDrain(eye, fwd, 12f * rangeK);
                    OnPlaySound?.Invoke("magia_sangue", palm, 1f);
                    break;
                }
                case 16: // Passo d'Ombra
                {
                    CastShadowBlink(fwd, 8f * rangeK);
                    OnPlaySound?.Invoke("magia_essenza", palm, 1.25f);
                    break;
                }
                case 17: // Onda del Dodecaedro
                {
                    RequestViewKick?.Invoke(1.8f, 0f, 7f);
                    CastDodecaWave(palm, fwd, 70f * dmgK, 6f * rangeK);
                    OnPlaySound?.Invoke("blast", palm, 1f);
                    break;
                }
                default: // Essenza Maledetta
                {
                    RequestViewKick?.Invoke(1.2f, 0f, 6f);
                    State.StartEssenza();
                    OnBanner?.Invoke(Edition.T("Essenza Maledetta"), Edition.T("Per dodici secondi la magia non conosce prezzo."));
                    OnScreenFlash?.Invoke(ColorOfSpell(18), 0.6f, 0.28f);
                    OnPlaySound?.Invoke("magia_essenza", palm, 0.85f);
                    break;
                }
            }
        }

        private Vector3 Palm(Camera3D cam) => _offHandVisual != null && _offHandVisual.Visible
            ? _offHandVisual.GlobalPosition
            : cam.GlobalTransform * new Vector3(-0.14f, -0.1f, -0.4f);

        // ------------------------------------------------------------------ what a spell can reach
        /// <summary>A walker, a flyer or a sniper on a tower.</summary>
        private readonly struct Foe
        {
            private readonly EnemyRig _rig;
            private readonly SniperRig _sniper;
            public Foe(EnemyRig rig) { _rig = rig; _sniper = null; }
            public Foe(SniperRig sniper) { _rig = null; _sniper = sniper; }

            public Node3D Node => _rig != null ? _rig : _sniper;
            public bool Alive => Node != null && IsInstanceValid(Node) && !(_rig != null ? _rig.IsDead : _sniper.IsDead);
            public Vector3 Aim => _rig != null ? _rig.AimPoint : _sniper.AimPoint;
            public Vector3 Feet => Node.GlobalPosition;
            public float Health => _rig != null ? _rig.Health : _sniper.Health;
            public Afflictions Ill => _rig != null ? _rig.Ill : _sniper.Ill;

            public void Body(out Vector3 bottom, out Vector3 top, out float radius)
            {
                if (_rig != null) { _rig.BodySegment(out bottom, out top, out radius); return; }
                bottom = Feet + Vector3.Up * 0.3f;
                top = Feet + Vector3.Up * 1.45f;
                radius = 0.34f;
            }

            public void Hurt(float damage, Vector3 from, int attacker, bool quiet, bool magic = true, bool blast = false)
            {
                if (_rig != null)
                {
                    _rig.LastHitBy = attacker;
                    _rig.MagicBlow = magic;
                    if (quiet) _rig.TakeQuiet(damage);
                    else _rig.TakeDamage(damage, false, _rig.AimPoint, _rig.AimPoint - from, blast);
                    _rig.MagicBlow = false;
                    return;
                }
                _sniper.LastHitBy = attacker;
                _sniper.MagicBlow = magic;
                if (quiet) _sniper.TakeQuiet(damage);
                else _sniper.TakeDamage(damage);
                _sniper.MagicBlow = false;
            }

            public void Burn(float dps, float seconds) { if (_rig != null) _rig.ApplyBurn(dps, seconds); else _sniper.ApplyBurn(dps, seconds); }
            public void Bleed(float dps, float seconds) { if (_rig != null) _rig.ApplyBleed(dps, seconds); else _sniper.ApplyBleed(dps, seconds); }
            public void Corrode(float seconds) { if (_rig != null) _rig.ApplyCorrosion(seconds); else _sniper.ApplyCorrosion(seconds); }
            public void Stun(float seconds) { if (_rig != null) _rig.ApplyStun(seconds); else _sniper.ApplyStun(seconds); }
            public void Chill(float amount, float slowFor, float freeze) { if (_rig != null) _rig.ApplyChill(amount, slowFor, freeze); else _sniper.ApplyChill(amount, slowFor, freeze); }
            public void Slow(float amount, float seconds) => _rig?.ApplySlow(amount, seconds);   // a sniper stands still anyway
            public void Push(Vector3 velocity) => _rig?.Push(velocity);
        }

        private List<Foe> Foes(Vector3 around, float radius)
        {
            var list = new List<Foe>();
            if (FindEnemiesInRadius != null)
                foreach (EnemyRig e in FindEnemiesInRadius(around, radius + 3f))
                    if (e != null && !e.IsDead) list.Add(new Foe(e));
            foreach (SniperRig s in GetSnipers?.Invoke() ?? Array.Empty<SniperRig>())
                if (s != null && IsInstanceValid(s) && !s.IsDead && s.AimPoint.DistanceTo(around) <= radius + 3f) list.Add(new Foe(s));
            return list;
        }

        /// <summary>The first piece of the world along a line. Bodies (enemies, players, bikes) do not stop a spell.</summary>
        private bool WorldHit(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal) =>
            WorldHit(GetWorld3D().DirectSpaceState, from, to, out at, out normal);

        /// <summary>Nothing of the world between the two points (bodies do not count).</summary>
        internal static bool ClearLine(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 to) => !WorldHit(space, from, to, out _, out _);

        private static bool WorldHit(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal)
        {
            var skip = new Godot.Collections.Array<Rid>();
            for (int i = 0; i < 12; i++)
            {
                using var ray = PhysicsRayQueryParameters3D.Create(from, to);
                ray.Exclude = skip;
                var hit = space.IntersectRay(ray);
                if (hit.Count == 0) break;
                if (hit["collider"].AsGodotObject() is CharacterBody3D body)
                {
                    skip.Add(body.GetRid());
                    continue;
                }
                at = hit["position"].AsVector3();
                normal = hit["normal"].AsVector3();
                return true;
            }
            at = to;
            normal = Vector3.Up;
            return false;
        }

        private bool ClearLine(Vector3 from, Vector3 to) => !WorldHit(from, to, out _, out _);

        /// <summary>Where the crosshair rests: the first enemy under it, or the wall behind (60 m).</summary>
        private Vector3 AimedAt(Vector3 eye, Vector3 fwd)
        {
            float far = WorldHit(eye, eye + fwd * 60f, out Vector3 wall, out _) ? eye.DistanceTo(wall) : 60f;
            float best = far;
            Vector3 end = eye + fwd * far;
            foreach (Foe f in Foes(eye + fwd * (far * 0.5f), far * 0.5f))
            {
                f.Body(out Vector3 a, out Vector3 b, out float r);
                Vector3[] near = Geometry3D.GetClosestPointsBetweenSegments(eye, end, a, b);
                if (near[0].DistanceSquaredTo(near[1]) < r * r) best = MathF.Min(best, eye.DistanceTo(near[0]));
            }
            return eye + fwd * best;
        }

        /// <summary>The enemy closest to the line of sight, within so many degrees and metres, in plain view.</summary>
        private Foe? Seek(Vector3 eye, Vector3 fwd, float range, float degrees)
        {
            Foe? best = null;
            float bestScore = float.MaxValue, cos = MathF.Cos(Mathf.DegToRad(degrees));
            foreach (Foe f in Foes(eye, range))
            {
                Vector3 to = f.Aim - eye;
                float d = to.Length();
                if (d > range || d < 0.01f) continue;
                float c = (to / d).Dot(fwd);
                if (c < cos || !ClearLine(eye, f.Aim)) continue;
                float score = (1f - c) * 40f + d * 0.05f;
                if (score >= bestScore) continue;
                bestScore = score;
                best = f;
            }
            return best;
        }

        private Foe? Nearest(Vector3 from, float range, HashSet<Node3D> skip)
        {
            Foe? best = null;
            float bestD = range * range;
            foreach (Foe f in Foes(from, range))
            {
                if (skip.Contains(f.Node)) continue;
                float d = f.Aim.DistanceSquaredTo(from);
                if (d > bestD || !ClearLine(from, f.Aim)) continue;
                bestD = d;
                best = f;
            }
            return best;
        }

        /// <summary>A spell's damage: it marks the crosshair and pays like a gun unless quiet; Luna Calante slows the struck.</summary>
        private void Strike(Foe foe, float damage, Vector3 from, bool quiet = false)
        {
            if (!foe.Alive || damage <= 0f) return;
            Vector3 at = foe.Aim;
            foe.Hurt(damage, from, Attacker, quiet);
            bool alive = foe.Alive;
            if (alive && State.SpellSlows) foe.Slow(0.3f, 2f);
            if (!quiet || !alive) OnSpellHit?.Invoke(at, damage, !alive);
        }

        // ------------------------------------------------------------------ the fireball
        private void SpawnFireball(Vector3 origin, Vector3 dir, float damage, float radius)
        {
            var node = new Node3D { Name = "Fireball", TopLevel = true };
            node.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.065f, Height = 0.13f },
                MaterialOverride = Glowing(new Color(1f, 0.78f, 0.42f), 3.2f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            CpuParticles3D trail = AfflictionLook.Puffs(new Color(1f, 0.45f, 0.1f), BaseMaterial3D.BlendModeEnum.Add, 48, 0.3f, 0.24f, new Vector3(0f, 1.2f, 0f), 0.5f);
            trail.EmissionSphereRadius = 0.05f;
            node.AddChild(trail);
            node.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.2f), LightEnergy = 2.6f, OmniRange = 6f });
            AddChild(node);
            node.GlobalPosition = origin;
            _fireballs.Add(new FireballProjectile { Node = node, Dir = dir.Normalized(), Damage = damage, Radius = radius, Life = 2.2f });
        }

        private void TickFireballs(float dt)
        {
            for (int i = _fireballs.Count - 1; i >= 0; i--)
            {
                FireballProjectile fb = _fireballs[i];
                Vector3 p = fb.Node.GlobalPosition, q = p + fb.Dir * (22f * dt);
                Vector3? blast = null;
                if (WorldHit(p, q, out Vector3 wall, out Vector3 normal)) blast = wall + normal * 0.1f;
                // this frame's stretch against every body, not only against its middle
                foreach (Foe f in Foes(p, p.DistanceTo(q) + 1f))
                {
                    f.Body(out Vector3 a, out Vector3 b, out float r);
                    r += 0.065f;
                    Vector3[] near = Geometry3D.GetClosestPointsBetweenSegments(p, q, a, b);
                    if (near[0].DistanceSquaredTo(near[1]) >= r * r) continue;
                    if (blast == null || p.DistanceSquaredTo(near[0]) < p.DistanceSquaredTo(blast.Value)) blast = near[0];
                }
                fb.Life -= dt;
                if (blast == null && fb.Life > 0f)
                {
                    fb.Node.GlobalPosition = q;
                    continue;
                }
                Explode(blast ?? q, fb.Radius, fb.Damage);
                fb.Node.QueueFree();
                _fireballs.RemoveAt(i);
            }
        }

        private void Explode(Vector3 at, float radius, float damage)
        {
            Sparks(at, ColorOfSpell(12), 70, 7f, 0.5f);
            Glow(at, ColorOfSpell(12), 7f, 9f, 0.45f);
            OnPlaySound?.Invoke("blast", at, 1f);
            foreach (Foe f in Foes(at, radius))
            {
                if (!f.Alive) continue;
                float d = f.Aim.DistanceTo(at);
                if (d > radius || !ClearLine(at, f.Aim)) continue;
                Strike(f, damage * Mathf.Lerp(1f, 0.36f, d / radius), at);
                if (f.Alive) f.Burn(12f * State.SpellDamage, 4f);
            }
        }

        // ------------------------------------------------------------------ lightning, frost, blood
        private void CastChainLightning(Vector3 palm, Vector3 eye, Vector3 fwd, float damage, float rangeK)
        {
            Color col = ColorOfSpell(13);
            Glow(palm, col, 5f, 6f, 0.25f);
            Foe? next = Seek(eye, fwd, 25f * rangeK, 10f);
            if (next == null)
            {
                Vector3 end = palm + (AimedAt(eye, fwd) - palm).LimitLength(14f);
                Arc(palm, end, col, 0.28f);
                Sparks(end, col, 14, 4f, 0.3f);
                return;
            }

            var struck = new HashSet<Node3D>();
            Vector3 prev = palm;
            for (int hop = 0; hop < 5 && next is Foe f; hop++)
            {
                Vector3 p = f.Aim;
                Arc(prev, p, col, 0.3f);
                Sparks(p, col, 12, 3.8f, 0.25f);
                struck.Add(f.Node);
                Strike(f, damage, prev);
                if (f.Alive) f.Stun(0.6f);
                prev = p;
                damage *= 0.7f;
                next = Nearest(p, 6f * rangeK, struck);
            }
        }

        private void CastFrostCone(Vector3 palm, Vector3 eye, Vector3 fwd, float damage, float range)
        {
            Spray(palm, fwd, ColorOfSpell(14), range);
            Glow(palm + fwd * 0.5f, ColorOfSpell(14), 3f, 7f, 0.4f);
            float cos = MathF.Cos(Mathf.DegToRad(28f));
            foreach (Foe f in Foes(eye, range))
            {
                if (!f.Alive) continue;
                Vector3 to = f.Aim - eye;
                float d = to.Length();
                if (d > range || (to / MathF.Max(0.01f, d)).Dot(fwd) < cos || !ClearLine(eye, f.Aim)) continue;
                bool wasCold = f.Ill.Cold;
                Strike(f, damage, eye);
                if (f.Alive) f.Chill(wasCold ? 1.2f : 0.6f, 4f, 2.5f);
            }
        }

        private void StartDrain(Vector3 eye, Vector3 fwd, float range)
        {
            _drain = Seek(eye, fwd, range, 12f);
            _drainLeft = 1.5f;
            _drainTick = 0f;
            if (_drain == null) OnToast?.Invoke(Edition.T("Nessuno da prosciugare."));
        }

        private void TickDrain(float dt)
        {
            if (_drain is not Foe f) return;
            Camera3D cam = GetCamera?.Invoke();
            if (cam == null || !f.Alive || _drainLeft <= 0f || !ClearLine(cam.GlobalPosition, f.Aim))
            {
                _drain = null;
                return;
            }
            _drainLeft -= dt;
            if ((_drainTick -= dt) > 0f) return;
            _drainTick = 0.1f;

            Vector3 palm = Palm(cam);
            Arc(f.Aim, palm, ColorOfSpell(15), 0.11f);   // the thread of blood
            float before = f.Health;
            Strike(f, 4f * State.SpellDamage, palm, quiet: true);
            ApplyPlayerHealOrCost?.Invoke(MathF.Max(0f, before - f.Health) * 0.5f);
            if (f.Alive) return;
            State.Essence = MathF.Min(State.EssenceMax, State.Essence + 20f);
            OnScreenFlash?.Invoke(ColorOfSpell(15), 0.4f, 0.3f);
            _drain = null;
        }

        /// <summary>While the Essenza Maledetta lasts: it heals, and burns whoever comes close.</summary>
        private void TickEssenza(float dt)
        {
            if (State.EssenzaLeft <= 0f) return;
            ApplyPlayerHealOrCost?.Invoke(6f * dt);
            if ((_auraTick -= dt) > 0f) return;
            _auraTick = 0.5f;
            CollisionObject3D body = GetPlayerBody?.Invoke();
            if (body == null) return;
            Vector3 me = body.GlobalPosition;
            foreach (Foe f in Foes(me, 3f))
            {
                if (!f.Alive || f.Feet.DistanceSquaredTo(me) > 9f) continue;
                Strike(f, 10f, me + Vector3.Up, quiet: true);
                if (f.Alive) f.Burn(8f, 1.2f);
            }
        }

        // ------------------------------------------------------------------ the seals on a weapon's bullets
        /// <summary>What the drawn seal leaves on an enemy a bullet struck; a shotgun's pellets share the odds.</summary>
        public void SealHit(Node3D struck, float damage, int pellets, int seal, bool cursed)
        {
            if (seal < 0 && !cursed) return;
            Foe f = struck is EnemyRig rig ? new Foe(rig) : struck is SniperRig sniper ? new Foe(sniper) : default;
            if (!f.Alive) return;
            float pk = 1f / Math.Max(1, pellets);
            if ((seal == 13 || cursed) && GD.Randf() < MathF.Max(0.12f, pk)) f.Bleed(8f, 6f);
            if (seal == 14 || cursed) f.Burn(10f, 4f);
            if (seal == 15 || cursed) f.Corrode(5f);
            if (seal == 17 || cursed) f.Chill(0.25f * MathF.Max(0.3f, pk), 3f, 2f);
            if (!(seal == 16 || cursed) || GD.Randf() >= (cursed ? 0.2f : 0.35f) * MathF.Max(0.25f, pk)) return;

            f.Stun(0.4f);
            // the arc leaps to two neighbours with two fifths of the blow
            var skip = new HashSet<Node3D> { f.Node };
            Vector3 from = f.Aim;
            for (int k = 0; k < 2; k++)
            {
                if (Nearest(from, 5f, skip) is not Foe n) break;
                skip.Add(n.Node);
                Vector3 to = n.Aim;
                Arc(from, to, ColorOfSpell(13), 0.2f);
                n.Hurt(damage * 0.4f, from, Attacker, quiet: false);
                OnSpellHit?.Invoke(to, damage * 0.4f, !n.Alive);
                if (n.Alive) n.Stun(0.3f);
                from = to;
            }
        }

        /// <summary>Detonazione: the bullet bursts where it arrives (2.5 m, three fifths of the weapon's damage, less at the rim).</summary>
        public void SealBlast(Vector3 at, float weaponDamage)
        {
            Sparks(at, ColorOfSpell(12), 28, 5f, 0.35f);
            Glow(at, ColorOfSpell(12), 4f, 5f, 0.3f);
            OnPlaySound?.Invoke("blast", at, 0.6f);
            foreach (Foe f in Foes(at, 2.5f))
            {
                if (!f.Alive) continue;
                Vector3 aim = f.Aim;
                float d = aim.DistanceTo(at);
                if (d > 2.5f || !ClearLine(at + Vector3.Up * 0.1f, aim)) continue;
                float damage = weaponDamage * 0.6f * Mathf.Lerp(1f, 0.4f, d / 2.5f);
                f.Hurt(damage, at, Attacker, quiet: false, magic: false, blast: true);
                OnSpellHit?.Invoke(aim, damage, !f.Alive);
            }
        }

        /// <summary>Unity's Blink: flat along the look, stopped by walls (not by enemies), to the farthest spot with floor near
        /// your own height and room to stand. Never under the sand or up in the air.</summary>
        private void CastShadowBlink(Vector3 fwd, float maxDist)
        {
            CollisionObject3D body = GetPlayerBody?.Invoke();
            Vector3 dir = new(fwd.X, 0f, fwd.Z);
            if (body == null || dir.LengthSquared() < 1e-4f) return;
            dir = dir.Normalized();
            Vector3 feet = body.GlobalPosition;

            var passThrough = new Godot.Collections.Array<Rid> { body.GetRid() };
            if (FindEnemiesInRadius != null)
                foreach (EnemyRig e in FindEnemiesInRadius(feet, maxDist + 2f))
                    passThrough.Add(e.GetRid());

            const float radius = 0.35f, height = 1.63f;
            Vector3 middle = Vector3.Up * (height * 0.5f + 0.12f);
            var space = GetWorld3D().DirectSpaceState;
            using var capsule = new CapsuleShape3D { Radius = radius, Height = height };
            using var query = new PhysicsShapeQueryParameters3D { Shape = capsule, Exclude = passThrough };
            query.Transform = new Transform3D(Basis.Identity, feet + middle);
            query.Motion = dir * maxDist;
            float[] free = space.CastMotion(query);
            float dist = free.Length > 0 && free[0] < 1f ? Mathf.Max(0f, free[0] * maxDist - 0.25f) : maxDist;
            query.Motion = Vector3.Zero;

            for (float d = dist; d >= 0.5f; d -= 0.5f)
            {
                Vector3 c = feet + dir * d;
                using var down = PhysicsRayQueryParameters3D.Create(c + Vector3.Up * 1.2f, c + Vector3.Down * 2.3f);
                down.Exclude = passThrough;
                var ground = space.IntersectRay(down);
                if (ground.Count == 0) continue;
                Vector3 spot = ground["position"].AsVector3() + Vector3.Up * 0.02f;
                if (Mathf.Abs(spot.Y - feet.Y) > 1.2f) continue;
                query.Transform = new Transform3D(Basis.Identity, spot + middle);
                if (space.IntersectShape(query, 1).Count > 0) continue;
                RequestPlayerTeleport?.Invoke(spot);
                OnScreenFlash?.Invoke(ColorOfSpell(16), 0.25f, 0.18f);
                return;
            }
            OnToast?.Invoke(Edition.T("L'ombra non trova spazio."));
        }

        private void CastDodecaWave(Vector3 palm, Vector3 fwd, float damage, float range)
        {
            CollisionObject3D body = GetPlayerBody?.Invoke();
            Vector3 ahead = new(fwd.X, 0f, fwd.Z);
            if (body == null || ahead.LengthSquared() < 1e-4f) return;
            ahead = ahead.Normalized();
            Vector3 feet = body.GlobalPosition, origin = feet + Vector3.Up;
            var col = new Color(0.85f, 0.55f, 1f);
            Ring(origin + ahead * 0.4f, range, col);
            Glow(palm, col, 5f, 8f, 0.35f);
            foreach (Foe f in Foes(feet, range))
            {
                if (!f.Alive) continue;
                Vector3 to = f.Feet - feet;
                to.Y = 0f;
                float d = to.Length();
                if (d > range || (d > 0.5f && (to / d).Dot(ahead) < -0.17f) || !ClearLine(origin, f.Aim)) continue;
                float k = Mathf.Lerp(1f, 0.5f, d / range);
                Strike(f, damage * k, origin);
                if (!f.Alive) continue;
                f.Push((d > 0.1f ? to / d : ahead) * (9f * k));
                f.Stun(0.5f);
            }
        }

        // ------------------------------------------------------------------ what the eye sees of a spell
        private static StandardMaterial3D Glowing(Color col, float energy) => new()
        {
            AlbedoColor = col,
            EmissionEnabled = true,
            Emission = col,
            EmissionEnergyMultiplier = energy,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = col.A < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled
        };

        private void Vanish(Node node, double seconds)
        {
            GetTree().CreateTimer(seconds).Timeout += () =>
            {
                if (IsInstanceValid(node)) node.QueueFree();
            };
        }

        /// <summary>Two jagged strands between two points.</summary>
        private void Arc(Vector3 a, Vector3 b, Color col, float life)
        {
            float len = a.DistanceTo(b);
            if (len < 0.1f || !IsInsideTree()) return;
            Vector3 along = (b - a) / len;
            Vector3 side = along.Cross(Mathf.Abs(along.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized();
            Vector3 up = side.Cross(along);
            var root = new Node3D { TopLevel = true };
            AddChild(root);
            int steps = Math.Clamp((int)(len * 3f), 4, 24);
            Vector3 eye = GetCamera?.Invoke()?.GlobalPosition ?? a;
            for (int strand = 0; strand < 2; strand++)
            {
                float thickest = strand == 0 ? 0.03f : 0.012f;
                StandardMaterial3D mat = Glowing(col, strand == 0 ? 3.5f : 2f);
                Vector3 prev = a;
                for (int i = 1; i <= steps; i++)
                {
                    Vector3 next = a.Lerp(b, i / (float)steps);
                    // thinner and straighter near the eye, where the same wobble would fill the screen
                    float near = next.DistanceTo(eye);
                    float jitter = Mathf.Clamp(near * 0.028f, 0.006f, 0.14f), width = Mathf.Clamp(near * 0.004f, 0.0025f, thickest);
                    if (i < steps) next += side * ((float)GD.RandRange(-1.0, 1.0) * jitter) + up * ((float)GD.RandRange(-1.0, 1.0) * jitter);
                    float d = prev.DistanceTo(next);
                    if (d > 0.01f)
                    {
                        var piece = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(width, width, d) }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                        root.AddChild(piece);
                        piece.LookAtFromPosition((prev + next) * 0.5f, next, Mathf.Abs((next - prev).Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up);
                    }
                    prev = next;
                }
            }
            Vanish(root, life);
        }

        private void Sparks(Vector3 at, Color col, int amount, float speed, float life)
        {
            if (!IsInsideTree()) return;
            CpuParticles3D p = AfflictionLook.Puffs(col, BaseMaterial3D.BlendModeEnum.Add, amount, life, 0.16f, new Vector3(0f, -4f, 0f), speed);
            p.TopLevel = true;
            p.OneShot = true;
            p.Explosiveness = 0.95f;
            p.Spread = 180f;
            p.EmissionSphereRadius = 0.15f;
            AddChild(p);
            p.GlobalPosition = at;
            p.Emitting = true;
            Vanish(p, life + 0.3f);
        }

        /// <summary>A cone of frost out of the palm.</summary>
        private void Spray(Vector3 from, Vector3 dir, Color col, float range)
        {
            if (!IsInsideTree()) return;
            CpuParticles3D p = AfflictionLook.Puffs(new Color(col, 0.6f), BaseMaterial3D.BlendModeEnum.Add, 90, 0.5f, 0.3f, Vector3.Zero, range / 0.45f);
            p.TopLevel = true;
            p.OneShot = true;
            p.Explosiveness = 0.75f;
            p.Direction = dir;
            p.Spread = 24f;
            p.EmissionSphereRadius = 0.08f;
            AddChild(p);
            p.GlobalPosition = from + dir * 0.2f;
            p.Emitting = true;
            Vanish(p, 1.1);
        }

        private void Glow(Vector3 at, Color col, float energy, float range, float seconds)
        {
            if (!IsInsideTree()) return;
            var light = new OmniLight3D { TopLevel = true, LightColor = col, LightEnergy = energy, OmniRange = range };
            AddChild(light);
            light.GlobalPosition = at;
            light.CreateTween().TweenProperty(light, "light_energy", 0f, seconds);
            Vanish(light, seconds + 0.05f);
        }

        /// <summary>A ring that runs outward across the ground.</summary>
        private void Ring(Vector3 at, float radius, Color col)
        {
            if (!IsInsideTree()) return;
            var ring = new MeshInstance3D
            {
                TopLevel = true,
                Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f },
                MaterialOverride = Glowing(new Color(col, 0.55f), 2.4f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(ring);
            ring.GlobalPosition = at;
            ring.Scale = new Vector3(0.4f, 0.4f, 0.4f);
            ring.CreateTween().TweenProperty(ring, "scale", new Vector3(radius, radius * 0.25f, radius), 0.35).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            Vanish(ring, 0.38);
        }

        public DesertHudMagic BuildHudMagic()
        {
            int sn = State.SelectedSpell;
            int inf = State.SelectedInfusion;
            string sName = sn >= 0 && sn < Grimoire.Witch.Length ? Grimoire.Witch[sn].name : "";
            string iName = inf >= 0 && inf < Grimoire.Arsenal.Length ? Grimoire.Arsenal[inf].name : "";
            return new DesertHudMagic(
                State.Essence,
                State.EssenceMax,
                sn,
                sName,
                sn >= 0 ? State.CooldownFrac(sn, false) : 0f,
                inf,
                iName,
                inf >= 0 ? State.CooldownFrac(inf, true) : 0f,
                State.EssenzaLeft,
                State.CursedLeft);
        }

        public static Color ColorOfSpell(int node) => node switch
        {
            12 => new Color(1.0f, 0.42f, 0.12f),
            13 => new Color(0.45f, 0.78f, 1.0f),
            14 => new Color(0.55f, 0.92f, 1.0f),
            15 => new Color(0.92f, 0.14f, 0.18f),
            16 => new Color(0.52f, 0.24f, 0.92f),
            17 => new Color(0.96f, 0.80f, 0.30f),
            _ => new Color(0.95f, 0.25f, 0.65f)
        };

        public static Color ColorOfInfusion(int node) => node switch
        {
            12 => new Color(1.0f, 0.78f, 0.20f),
            13 => new Color(0.88f, 0.14f, 0.14f),
            14 => new Color(1.0f, 0.44f, 0.10f),
            15 => new Color(0.32f, 0.95f, 0.30f),
            16 => new Color(0.40f, 0.78f, 1.0f),
            17 => new Color(0.55f, 0.92f, 1.0f),
            _ => new Color(0.88f, 0.18f, 0.48f)
        };
    }
}
