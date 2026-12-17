using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using Gun = PryingEyes.Deserto.DesertSkyIslands.Gun;
using Isle = PryingEyes.Deserto.DesertSkyIslands.Isle;

namespace DesertPrototype
{
    // The swivel guns on the coasts of the other islands of the sky (DesertSkyIslands.Guns): while its island is held and its
    // gunner stands by it, a gun follows whoever comes through the air within its reach, lights its fuse (sparks and a hiss:
    // time to get out of the way) and fires a ball that falls as it flies and bursts where it lands.
    public partial class DesertSkyIslandSystem
    {
        private const float Muzzle = 1.22f, TurnRate = 70f, LiftRate = 50f;
        // how each player has been moving lately, for the lead (seat → where, how fast)
        private readonly Dictionary<int, (Vector3 at, Vector3 velocity)> _motion = new();
        private readonly HashSet<int> _toldOfGuns = new();
        private static Material _bronze, _ironMat, _smokeMat, _sparkMat, _dustMat;

        public partial class SkyIsle
        {
            public Gun[] GunPlans = Array.Empty<Gun>();
            public readonly List<SkyGun> Cannons = new();
        }

        /// <summary>The guns of an island: their posts with the island's works, the guns themselves as nodes that turn.</summary>
        private void Guns(SkyIsle isle, Build3D made)
        {
            isle.GunPlans = DesertSkyIslands.Guns(isle.Plan, _linePlans);
            IslandMesh m = made.Mesh;
            foreach (Gun g in isle.GunPlans)
            {
                var foot = new Vector3(g.x, DesertIsland.DeckY, g.z);
                var outwards = new Vector3(g.outX, 0f, g.outZ);
                var side = new Vector3(-g.outZ, 0f, g.outX);
                float top = DesertSkyIslands.GunHeight - 0.16f;
                m.Surf = IslandMesh.Organic;
                m.Frustum(foot, foot + Vector3.Up * top, 0.17f, 0.12f, 10, Timber);
                // its balls in a box beside it, and a tub for the match
                m.Box(foot - outwards * 0.7f + side * 0.8f + Vector3.Up * 0.2f, new Vector3(0.55f, 0.4f, 0.45f), Plank);
                m.Surf = IslandMesh.Smooth;
                foreach (float s in new[] { -0.12f, 0.12f })
                    m.Frustum(foot - outwards * 0.7f + side * (0.8f + s) + Vector3.Up * 0.4f, foot - outwards * 0.7f + side * (0.8f + s) + Vector3.Up * 0.52f,
                        0.11f, 0.11f, 8, Soot);
                m.Frustum(foot - outwards * 0.6f - side * 0.75f, foot - outwards * 0.6f - side * 0.75f + Vector3.Up * 0.42f, 0.22f, 0.25f, 12, Rot);
                made.Post(foot, 0.2f, top);

                var gun = new SkyGun(g) { Name = $"Gun{isle.Cannons.Count}", Position = foot + Vector3.Up * top };
                isle.AddChild(gun);
                isle.Cannons.Add(gun);
            }
        }

        /// <summary>Every gun, with its island (the self-check).</summary>
        public IEnumerable<(SkyIsle isle, SkyGun gun)> AllGuns()
        {
            foreach (SkyIsle isle in _isles)
                foreach (SkyGun gun in isle.Cannons)
                    yield return (isle, gun);
        }

        /// <summary>Why a gun is or is not following someone (the self-check's word on a gun that does not shoot).</summary>
        public string GunState(SkyIsle isle, SkyGun gun, DesertTarget who)
        {
            Vector3 muzzle = gun.Pivot, chest = who.Position() + Vector3.Up * (who.Height() * 0.55f), to = chest - muzzle;
            bool reach = DesertSkyIslands.Elevation(new Vector2(to.X, to.Z).Length(), to.Y, out float pitch);
            Vector3 post = isle.WorldOf(new Vector3(gun.Plan.GunnerX, gun.Plan.y, gun.Plan.GunnerZ));
            EnemyRig nearest = Enemies.NearestGuard(Unit(isle.Plan), post);
            string gunner = nearest == null ? "none" : $"{nearest.GlobalPosition.DistanceTo(post):F1} m off ({(nearest.GlobalPosition - post).Round()}, {(nearest.IsDormant ? "asleep" : "awake")})";
            return $"manned {isle.Manned}, taken {IsTaken(isle.Plan)}, crew {isle.Left}, gunner {GunnerAt(isle, gun)} {gunner}, "
                + $"on its deck {isle.IsOnDeck(who.Position())}, {to.Length():F0} m, arc {new Vector3(to.X, 0f, to.Z).Normalized().Dot(new Vector3(gun.Plan.outX, 0f, gun.Plan.outZ)):F2}, "
                + $"reached {reach} ({Mathf.RadToDeg(pitch):F0}°), clear {Clear(muzzle + to.Normalized() * 1.5f, chest)}, "
                + $"shots {gun.Shots}, last burst {gun.LastBurst}";
        }

        /// <summary>A few times a second: how everybody is moving, and whom each gun follows.</summary>
        private void AimGuns()
        {
            foreach (DesertTarget who in Enemies.Party)
            {
                Vector3 p = who.Position();
                Vector3 v = _motion.TryGetValue(who.Seat, out var seen) ? (p - seen.at) / 0.25f : Vector3.Zero;
                if (v.Length() > 40f) v = Vector3.Zero;   // a teleport, not a flight
                _motion[who.Seat] = (p, seen.velocity.Lerp(v, 0.6f));
            }
            foreach (SkyIsle isle in _isles)
            {
                bool held = isle.Manned && !IsTaken(isle.Plan) && isle.Left > 0;
                foreach (SkyGun gun in isle.Cannons)
                    gun.Target = held && GunnerAt(isle, gun) ? PickTarget(isle, gun) : null;
            }
        }

        /// <summary>Is its gunner (or another of the crew) by the gun?</summary>
        private bool GunnerAt(SkyIsle isle, SkyGun gun) =>
            Enemies.GuardNear(Unit(isle.Plan), isle.WorldOf(new Vector3(gun.Plan.GunnerX, gun.Plan.y, gun.Plan.GunnerZ)), 3.5f);

        /// <summary>The nearest player in the air within the gun's reach, in its arc and in sight.</summary>
        private DesertTarget PickTarget(SkyIsle isle, SkyGun gun)
        {
            Vector3 muzzle = gun.Pivot;
            var outwards = isle.GlobalBasis.Orthonormalized() * new Vector3(gun.Plan.outX, 0f, gun.Plan.outZ);
            DesertTarget best = null;
            float nearest = float.MaxValue;
            foreach (DesertTarget who in Enemies.Party)
            {
                if (!who.IsStanding) continue;
                Vector3 feet = who.Position(), chest = feet + Vector3.Up * (who.Height() * 0.55f);
                if (isle.IsOnDeck(feet)) continue;
                Vector3 to = chest - muzzle;
                float far = to.Length();
                if (far < DesertSkyIslands.GunNear || far > DesertSkyIslands.GunFar || far >= nearest) continue;
                if (new Vector3(to.X, 0f, to.Z).Normalized().Dot(outwards) < 0.17f) continue;   // the arc: 80 degrees either side
                if (!DesertSkyIslands.Elevation(new Vector2(to.X, to.Z).Length(), to.Y, out _)) continue;
                if (!Clear(muzzle + to / far * 1.5f, chest)) continue;
                best = who;
                nearest = far;
            }
            return best;
        }

        /// <summary>Nothing built or grown between two points (what moves does not count).</summary>
        private bool Clear(Vector3 from, Vector3 to)
        {
            World3D world = GetWorld3D();
            if (world == null) return true;
            using var query = PhysicsRayQueryParameters3D.Create(from, to);
            Godot.Collections.Array<Rid> skip = null;
            for (int i = 0; i < 4; i++)
            {
                var hit = world.DirectSpaceState.IntersectRay(query);
                if (hit.Count == 0) return true;
                if (hit["collider"].AsGodotObject() is StaticBody3D) return hit["position"].AsVector3().DistanceTo(to) < 1.2f;
                (skip ??= new Godot.Collections.Array<Rid>()).Add(hit["rid"].AsRid());
                query.Exclude = skip;
            }
            return true;
        }

        /// <summary>The crews are gone: no gun follows anybody or burns its fuse.</summary>
        private void StandDown()
        {
            foreach (SkyIsle isle in _isles)
                foreach (SkyGun gun in isle.Cannons)
                {
                    gun.Target = null;
                    gun.Fuse = 0f;
                    gun.Cooldown = 0f;
                    gun.Quench();
                }
        }

        /// <summary>Each frame: the guns turn, burn their fuses and fire.</summary>
        private void TickGuns(float dt)
        {
            foreach (SkyIsle isle in _isles)
                foreach (SkyGun gun in isle.Cannons)
                {
                    gun.Cooldown = Mathf.Max(0f, gun.Cooldown - dt);
                    DesertTarget target = gun.Target;
                    bool aimed = false;
                    if (target != null && Aim(gun, target, out float yaw, out float pitch))
                        aimed = gun.Turn(yaw, pitch, dt);
                    else if (gun.Fuse <= 0f)
                        gun.Turn(0f, 0f, dt * 0.4f);

                    if (gun.Fuse > 0f)
                    {
                        gun.Fuse -= dt;
                        if (gun.Fuse <= 0f) Fire(gun);
                    }
                    else if (aimed && gun.Cooldown <= 0f && target != null)
                    {
                        // stagger broadside shots on a ship so two swivel guns do not hit on the same frame
                        bool anotherLit = false;
                        if (isle is SkyShip)
                            foreach (SkyGun other in isle.Cannons)
                                if (other != gun && other.Fuse > 0.45f) { anotherLit = true; break; }
                        if (anotherLit) { gun.Animate(dt); continue; }
                        gun.Light();
                        Enemies.OnPlaySound?.Invoke("magia_scintille", gun.Pivot, 0.55f, 0.62f);
                        if (_toldOfGuns.Add(target.Seat))
                            OnBanner?.Invoke(target.Seat, "SPINGARDA!", (isle is SkyShip ? "Una nave" : "Un'isola") +
                                " ti ha nel mirino. Quando vedi la miccia accesa cambia strada; senza il suo artigliere tace.");
                    }
                    gun.Animate(dt);
                }
        }

        /// <summary>The gun's own turn and lift (radians) that lead a target, if it can be reached.</summary>
        private bool Aim(SkyGun gun, DesertTarget target, out float yaw, out float pitch)
        {
            yaw = pitch = 0f;
            Vector3 muzzle = gun.Pivot, chest = target.Position() + Vector3.Up * (target.Height() * 0.55f);
            Vector3 v = _motion.TryGetValue(target.Seat, out var seen) ? seen.velocity : Vector3.Zero;
            if (!DesertSkyIslands.Lead(muzzle.X, muzzle.Y, muzzle.Z, chest.X, chest.Y, chest.Z, v.X, v.Y, v.Z,
                    out float dx, out float dy, out float dz, out _))
                return false;
            Vector3 local = gun.GlobalTransform.Basis.Inverse() * new Vector3(dx, dy, dz);
            yaw = Mathf.Atan2(-local.X, -local.Z);
            pitch = Mathf.Asin(Mathf.Clamp(local.Y, -1f, 1f));
            return Mathf.Abs(yaw) < Mathf.DegToRad(80f);
        }

        private void Fire(SkyGun gun)
        {
            gun.Cooldown = DesertSkyIslands.GunReload;
            Vector3 way = gun.Forward;
            // a gun is not a rifle: a degree or so either way
            way = way.Rotated(Vector3.Up, (GD.Randf() - 0.5f) * 0.032f);
            Vector3 across = way.Cross(Vector3.Up);
            if (across.LengthSquared() > 1e-4f) way = way.Rotated(across.Normalized(), (GD.Randf() - 0.5f) * 0.024f);
            Vector3 muzzle = gun.Pivot + gun.Forward * Muzzle;
            gun.Shoot();
            gun.Shots++;
            Enemies.OnPlaySound?.Invoke("blast", muzzle, 1f, 0.58f);
            var ball = new SkyShot { Name = "Ball" };
            AddChild(ball);
            ball.Launch(muzzle, way * DesertSkyIslands.BallSpeed, Enemies.Party, Enemies.OnPlaySound);
            ball.Burst += (at, struck) => gun.LastBurst = $"{at.DistanceTo(muzzle):F0} m out{(struck ? ", on someone" : "")}";
        }

        private static void LoadGunLooks()
        {
            _bronze ??= new StandardMaterial3D { AlbedoColor = new Color(0.50f, 0.34f, 0.17f), Metallic = 0.75f, Roughness = 0.42f };
            _ironMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.13f, 0.13f, 0.14f), Metallic = 0.55f, Roughness = 0.6f };
            _smokeMat ??= SoftSprites.Material(new Color(0.62f, 0.60f, 0.57f, 0.55f));
            _dustMat ??= SoftSprites.Material(new Color(0.56f, 0.45f, 0.33f, 0.7f));
            _sparkMat ??= SoftSprites.Material(new Color(1f, 0.62f, 0.2f, 1f), additive: true);
        }

        private static CpuParticles3D Puffs(string name, Material material, int amount, float life, float size, float grow, bool oneShot)
        {
            var p = new CpuParticles3D
            {
                Name = name, Amount = amount, Lifetime = life, OneShot = oneShot, Emitting = false, Explosiveness = oneShot ? 0.9f : 0f,
                Direction = Vector3.Up, Spread = 40f, Gravity = new Vector3(0f, 0.6f, 0f), InitialVelocityMin = 0.5f, InitialVelocityMax = 2f
            };
            SoftSprites.Dress(p, material, new Vector2(size, size), 1f, grow);
            return p;
        }

        // ------------------------------------------------------------------ the gun

        /// <summary>A swivel gun: a bronze barrel on an iron fork that turns on its post, a tiller behind it.</summary>
        public sealed partial class SkyGun : Node3D
        {
            public readonly Gun Plan;
            public DesertTarget Target;
            public float Fuse, Cooldown;
            /// <summary>How many times it has fired, and where its last ball burst (the self-check).</summary>
            public int Shots;
            public string LastBurst = "none";
            private Node3D _fork, _barrel;
            private CpuParticles3D _sparks, _smoke;
            private OmniLight3D _glow;
            private MuzzleFlash _flash;
            private float _yaw, _pitch, _recoil, _clock;

            public SkyGun() { }

            public SkyGun(Gun plan)
            {
                Plan = plan;
                LoadGunLooks();
                // its rest: looking out over the coast, level (Godot looks along -z)
                Rotation = new Vector3(0f, Mathf.Atan2(-plan.outX, -plan.outZ), 0f);
                AddChild(_fork = new Node3D { Name = "Fork" });
                var made = new DesertCreatureModels.MeshSculpt();
                made.Box(_ironMat, new Vector3(0f, 0.02f, 0f), new Vector3(0.1f, 0.08f, 0.1f));
                foreach (float s in new[] { -0.13f, 0.13f }) made.Box(_ironMat, new Vector3(s, 0.13f, 0f), new Vector3(0.035f, 0.24f, 0.07f));
                made.Box(_ironMat, new Vector3(0f, 0.05f, 0f), new Vector3(0.3f, 0.04f, 0.07f));
                _fork.AddChild(new MeshInstance3D { Mesh = made.Build(), CastShadow = GeometryInstance3D.ShadowCastingSetting.On });

                _fork.AddChild(_barrel = new Node3D { Name = "Barrel", Position = new Vector3(0f, 0.22f, 0f) });
                var cast = new DesertCreatureModels.MeshSculpt();
                // turned along +y from the breech to the muzzle, then laid along -z
                cast.Turn(_bronze, new Vector3(0f, -0.42f, 0f), 14,
                    new Vector2(0.001f, -0.13f), new Vector2(0.045f, -0.12f), new Vector2(0.055f, -0.085f), new Vector2(0.03f, -0.055f),
                    new Vector2(0.095f, -0.03f), new Vector2(0.112f, 0f), new Vector2(0.11f, 0.07f), new Vector2(0.1f, 0.09f),
                    new Vector2(0.097f, 0.5f), new Vector2(0.106f, 0.52f), new Vector2(0.106f, 0.56f), new Vector2(0.09f, 0.58f),
                    new Vector2(0.082f, 1.36f), new Vector2(0.096f, 1.42f), new Vector2(0.098f, 1.5f), new Vector2(0.085f, 1.53f),
                    new Vector2(0.055f, 1.53f), new Vector2(0.05f, 1.45f), new Vector2(0.001f, 1.45f));
                cast.Box(_ironMat, new Vector3(0f, 0f, 0f), new Vector3(0.3f, 0.05f, 0.05f));
                var tiller = new DesertCreatureModels.MeshSculpt();
                tiller.Beam(_ironMat, new Vector3(0f, -0.5f, 0f), new Vector3(0f, -1.05f, -0.06f), 0.03f, 0.03f);
                tiller.Box(_ironMat, new Vector3(0f, -1.08f, -0.06f), new Vector3(0.05f, 0.07f, 0.05f));
                var body = new Node3D { Name = "Cast", Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f) };
                body.AddChild(new MeshInstance3D { Mesh = cast.Build() });
                body.AddChild(new MeshInstance3D { Mesh = tiller.Build() });
                _barrel.AddChild(body);

                // the fuse at the touch hole, and the flash and smoke at the muzzle
                _barrel.AddChild(_sparks = new CpuParticles3D
                {
                    Name = "Fuse", Amount = 26, Lifetime = 0.35f, Emitting = false, Position = new Vector3(0f, 0.11f, 0.33f),
                    Direction = Vector3.Up, Spread = 55f, InitialVelocityMin = 1.2f, InitialVelocityMax = 2.8f, Gravity = new Vector3(0f, -5f, 0f)
                });
                SoftSprites.Dress(_sparks, _sparkMat, new Vector2(0.08f, 0.08f), 1f, 0.3f);
                _barrel.AddChild(_glow = new OmniLight3D { LightColor = new Color(1f, 0.6f, 0.2f), LightEnergy = 0f, OmniRange = 2.6f, Position = new Vector3(0f, 0.16f, 0.33f) });
                // the star of the guns' own flash (MuzzleFlash), a cannon's size, held a little longer
                _flash = MuzzleFlash.Create(lightRange: 11f);
                _flash.Name = "Flash";
                _flash.Position = new Vector3(0f, 0f, -Muzzle + 0.1f);
                _flash.Frames = 4;
                _barrel.AddChild(_flash);
                AddChild(_smoke = Puffs("Smoke", _smokeMat, 18, 2.4f, 0.9f, 3.2f, oneShot: true));
            }

            /// <summary>Where the barrel turns (world).</summary>
            public Vector3 Pivot => _barrel?.GlobalPosition ?? GlobalPosition;
            /// <summary>The way the barrel points (world).</summary>
            public Vector3 Forward => _barrel != null ? -_barrel.GlobalTransform.Basis.Z.Normalized() : -GlobalTransform.Basis.Z;

            /// <summary>Turns towards a turn and a lift of its own (radians) at its own pace; true once it is on them.</summary>
            public bool Turn(float yaw, float pitch, float dt)
            {
                if (_fork == null) return false;
                pitch = Mathf.Clamp(pitch, -Mathf.DegToRad(DesertSkyIslands.GunDown), Mathf.DegToRad(DesertSkyIslands.GunUp));
                _yaw = Mathf.MoveToward(_yaw, yaw, Mathf.DegToRad(TurnRate) * dt);
                _pitch = Mathf.MoveToward(_pitch, pitch, Mathf.DegToRad(LiftRate) * dt);
                _fork.Rotation = new Vector3(0f, _yaw, 0f);
                return Mathf.Abs(_yaw - yaw) < 0.05f && Mathf.Abs(_pitch - pitch) < 0.05f;
            }

            public void Light()
            {
                Fuse = DesertSkyIslands.GunFuse;
                if (_sparks != null) _sparks.Emitting = true;
            }

            public void Quench()
            {
                if (_sparks != null) _sparks.Emitting = false;
            }

            public void Shoot()
            {
                if (_sparks == null) return;
                _sparks.Emitting = false;
                _glow.LightEnergy = 0f;
                _recoil = 1f;
                _flash.Fire(0.75f, new Color(1f, 0.6f, 0.24f), 0.9f, 1.15f, lightEnergy: 9f, lightSeconds: 0.12f, lightColor: new Color(1f, 0.7f, 0.35f));
                _smoke.GlobalPosition = Pivot + Forward * (Muzzle + 0.4f);
                _smoke.Direction = (GlobalTransform.Basis.Inverse() * Forward).Normalized();
                _smoke.InitialVelocityMin = 2.5f;
                _smoke.InitialVelocityMax = 6f;
                _smoke.Restart();
                _smoke.Emitting = true;
            }

            public void Animate(float dt)
            {
                if (_barrel == null) return;
                _clock += dt;
                _recoil = Mathf.MoveToward(_recoil, 0f, dt * 1.8f);
                _barrel.Position = new Vector3(0f, 0.22f, 0.24f * _recoil * _recoil);
                _barrel.Rotation = new Vector3(_pitch + 0.12f * _recoil, 0f, 0f);
                _glow.LightEnergy = Fuse > 0f ? 0.9f + 0.7f * Mathf.Sin(_clock * 47f) * Mathf.Sin(_clock * 23f) : 0f;
            }
        }

        // ------------------------------------------------------------------ the ball

        /// <summary>A gun's ball: it falls as it flies, trailing smoke, and bursts on the first thing built or grown, or the
        /// first player, it meets, or as it passes close by one (its fuse is cut for that).</summary>
        public sealed partial class SkyShot : Node3D
        {
            private const float Radius = 0.13f, BodyRadius = 0.4f, Life = 7f, CloseBy = 1.6f;
            private Vector3 _velocity, _from;
            private List<DesertTarget> _party;
            private Action<string, Vector3, float, float> _sound;
            private float _age, _burst = -1f;
            private bool _whizzed;
            /// <summary>Where it burst, and whether on someone.</summary>
            public event Action<Vector3, bool> Burst;
            private MeshInstance3D _ball;
            private CpuParticles3D _trail, _dust;
            private OmniLight3D _light;

            public void Launch(Vector3 at, Vector3 velocity, List<DesertTarget> party, Action<string, Vector3, float, float> sound)
            {
                LoadGunLooks();
                GlobalPosition = _from = at;
                _velocity = velocity;
                _party = party;
                _sound = sound;
                PhysicsInterpolationMode = PhysicsInterpolationModeEnum.On;
                AddChild(_ball = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = Radius, Height = Radius * 2f, RadialSegments = 10, Rings = 5 }, MaterialOverride = _ironMat
                });
                _trail = Puffs("Trail", _smokeMat, 64, 0.9f, 0.4f, 2.6f, oneShot: false);
                _trail.LocalCoords = false;
                _trail.InitialVelocityMax = 0.4f;
                AddChild(_trail);
                _trail.Emitting = true;
                ResetPhysicsInterpolation();
            }

            public override void _PhysicsProcess(double delta)
            {
                float dt = (float)delta;
                if (_burst >= 0f)
                {
                    _burst += dt;
                    if (_light != null) _light.LightEnergy = 8f * Mathf.Max(0f, 1f - _burst / 0.3f);
                    if (_burst > 2.6f) QueueFree();
                    return;
                }
                _age += dt;
                Vector3 from = GlobalPosition;
                _velocity += Vector3.Down * DesertSkyIslands.BallFall * dt;
                Vector3 to = from + _velocity * dt;

                DesertTarget struck = null;
                float first = 1f;
                foreach (DesertTarget who in _party)
                {
                    if (!who.IsStanding) continue;
                    float u = Meets(from, to, who.Position(), who.Height());
                    if (u >= 0f && u < first) { first = u; struck = who; }
                    Vector3 chest = who.Position() + Vector3.Up * (who.Height() * 0.55f);
                    float close = Near(from, to, chest, out float at);
                    if (close < CloseBy && at < first)
                    {
                        first = at;
                        struck = null;
                    }
                    if (!_whizzed && close < 6f)
                    {
                        _whizzed = true;
                        _sound?.Invoke("whizz", to, 1f, 0.7f);
                    }
                }
                World3D world = GetWorld3D();
                if (world != null)
                {
                    using var query = PhysicsRayQueryParameters3D.Create(from, to + _velocity.Normalized() * Radius);
                    Godot.Collections.Array<Rid> skip = null;
                    for (int i = 0; i < 4; i++)
                    {
                        var hit = world.DirectSpaceState.IntersectRay(query);
                        if (hit.Count == 0) break;
                        if (hit["collider"].AsGodotObject() is StaticBody3D)
                        {
                            float u = from.DistanceTo(hit["position"].AsVector3()) / Mathf.Max(0.001f, from.DistanceTo(to));
                            if (u < first) { first = u; struck = null; }
                            break;
                        }
                        (skip ??= new Godot.Collections.Array<Rid>()).Add(hit["rid"].AsRid());
                        query.Exclude = skip;
                    }
                }
                if (first < 1f)
                {
                    Explode(from.Lerp(to, Mathf.Clamp(first, 0f, 1f)), struck);
                    return;
                }
                GlobalPosition = to;
                if (_age > Life) QueueFree();
            }

            /// <summary>Where along a step (0..1) the ball meets a standing body, or -1.</summary>
            private static float Meets(Vector3 a, Vector3 b, Vector3 feet, float height)
            {
                Vector3 ab = b - a;
                var flat = new Vector2(ab.X, ab.Z);
                var off = new Vector2(a.X - feet.X, a.Z - feet.Z);
                float u = flat.LengthSquared() > 1e-6f ? Mathf.Clamp(-off.Dot(flat) / flat.LengthSquared(), 0f, 1f) : 0f;
                Vector3 p = a + ab * u;
                float reach = BodyRadius + Radius;
                if (new Vector2(p.X - feet.X, p.Z - feet.Z).Length() > reach) return -1f;
                return p.Y >= feet.Y - Radius && p.Y <= feet.Y + height + Radius ? u : -1f;
            }

            /// <summary>How near a step comes to a point, and where along it (0..1).</summary>
            private static float Near(Vector3 a, Vector3 b, Vector3 p, out float u)
            {
                Vector3 ab = b - a;
                u = ab.LengthSquared() > 1e-6f ? Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f) : 0f;
                return p.DistanceTo(a + ab * u);
            }

            private void Explode(Vector3 at, DesertTarget struck)
            {
                Burst?.Invoke(at, struck != null);
                _burst = 0f;
                GlobalPosition = at;
                _ball.Visible = false;
                _trail.Emitting = false;
                _sound?.Invoke("blast", at, 0.9f, 1.05f);
                foreach (DesertTarget who in _party)
                {
                    if (!who.IsStanding) continue;
                    float damage = who == struck ? DesertSkyIslands.BallDamage
                        : DesertSkyIslands.BurstAt(at.DistanceTo(who.Position() + Vector3.Up * (who.Height() * 0.5f)));
                    if (damage > 0f) who.Hurt?.Invoke(damage, _from, "Spingarda");
                }
                AddChild(_light = new OmniLight3D { LightColor = new Color(1f, 0.66f, 0.32f), LightEnergy = 8f, OmniRange = 10f });
                _dust = Puffs("Burst", _dustMat, 26, 1.8f, 1.5f, 3f, oneShot: true);
                _dust.Spread = 75f;
                _dust.InitialVelocityMin = 2.5f;
                _dust.InitialVelocityMax = 7.5f;
                _dust.Gravity = new Vector3(0f, -2f, 0f);
                AddChild(_dust);
                _dust.Emitting = true;
            }
        }
    }
}
