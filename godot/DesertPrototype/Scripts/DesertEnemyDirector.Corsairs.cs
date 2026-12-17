using System;
using Godot;
using GodotKit;
using PryingEyes;
using PryingEyes.Combat;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// Pirati dei Kalewi's own enemies (Rules/Combat/Corsairs.cs): every old kind the game asks for comes as one of them,
    /// and here are what their tricks do in the world: the harpoon's line and its haul, the grenadier's bombs, the powder
    /// keg's blast, the swimmer breaking the sand, the bones falling and getting up, the boarders sliding down from the sky
    /// and the parrot's cry.
    /// </summary>
    public partial class DesertEnemyDirector
    {
        private const float BombGravity = 18f;

        /// <summary>Whether the old kinds are recast (only in the pirate edition; the self-check turns it off to try the old ones).</summary>
        public bool Recasting { get; set; } = true;

        /// <summary>The kind that really comes when <paramref name="kind"/> is asked for at <paramref name="pos"/>.</summary>
        public string Recast(string kind, Vector3 pos)
        {
            if (!Edition.Pirate || !Recasting || Corsairs.IsCorsair(kind)) return kind;
            bool sand = !DesertMode.Suspended && MathF.Abs(pos.Y - SampleGround(pos.X, pos.Z)) < 1.2f && !InSiteFootprint(pos.X, pos.Z, 3f);
            return Corsairs.Recast(kind, sand, _rng.NextDouble());
        }

        private void WireCorsair(TrackedEnemy tracked)
        {
            EnemyRig rig = tracked.Rig;
            string who = tracked.KindName;
            switch (rig.Behavior)
            {
                case EnemyBehaviorKind.Harpooner:
                    rig.HarpoonRange = Corsairs.HarpoonRange;
                    rig.HarpoonWindup = Corsairs.HarpoonWindup;
                    rig.HarpoonCooldown = Corsairs.HarpoonCooldown;
                    // the ratchet of the reel as the arm goes back: the warning
                    rig.OnHarpoonAim = r => OnPlaySound?.Invoke("corsair_ratchet", r.HandPoint, 0.85f, 1f);
                    rig.OnHarpoon = (r, from, dir) => LaunchHarpoon(tracked, from, dir);
                    break;
                case EnemyBehaviorKind.Lobber:
                    rig.OnLobAim = r => OnPlaySound?.Invoke("corsair_fuse", r.HandPoint, 0.64f, 1f);
                    rig.OnLob = (r, from, feet) => LobBomb(tracked, tracked.ThrowFrom?.Invoke(from, feet) ?? from, feet);
                    break;
                case EnemyBehaviorKind.Hauler:
                    // the rope dropped with a shout, and taken up again
                    rig.OnLetGo = r => OnPlaySound?.Invoke("corsair_haul_release", r.AimPoint, 0.7f, 0.92f + (float)_rng.NextDouble() * 0.16f);
                    rig.OnTakeUp = r => OnPlaySound?.Invoke("corsair_haul_grab", r.HandPoint, 0.62f, 1f);
                    break;
                case EnemyBehaviorKind.Bomber:
                    rig.FuseSeconds = Corsairs.KegFuse;
                    rig.LightRange = Corsairs.KegLight;
                    rig.OnFuse = r => OnPlaySound?.Invoke("corsair_fuse", r.AimPoint + Vector3.Up * 0.6f, 1f, 0.9f);
                    rig.OnBlast = (r, at) => Blast(r, at, Corsairs.KegRadius, Corsairs.KegNear, Corsairs.KegFar, Corsairs.KegOnCrew, Corsairs.KegOnCrewFar, who);
                    rig.DressVisual = vis => vis.AddChild(new CorsairGlbFx { Rig = rig, TargetVisual = vis, IsKeg = true });
                    break;
                case EnemyBehaviorKind.Burrower:
                    rig.OnBreach = r =>
                    {
                        OnPlaySound?.Invoke("corsair_sand_breach", r.GlobalPosition + Vector3.Up * 0.5f, 1f, 1f);
                        ImpactFx.Of(this)?.SandGeyser(r.GlobalPosition, 1.1f);
                        BodyDown(r.GlobalPosition, 7f, 1.4f);
                    };
                    rig.DressVisual = vis => vis.AddChild(new CorsairGlbFx { Rig = rig, TargetVisual = vis, IsShark = true });
                    break;
                case EnemyBehaviorKind.Reviver:
                    rig.GetsUp = Corsairs.GetsUp;
                    rig.Revives = Corsairs.MostRevives;
                    rig.ReviveDelay = Corsairs.ReviveDelay;
                    rig.ReviveShare = Corsairs.ReviveHealth;
                    rig.OnFallApart = r => OnPlaySound?.Invoke("corsair_bones_down", r.GlobalPosition + Vector3.Up * 0.8f, 0.9f, 1f);
                    rig.OnGetUp = r => OnPlaySound?.Invoke("corsair_bones_up", r.GlobalPosition + Vector3.Up * 0.8f, 0.85f, 1f);
                    break;
                case EnemyBehaviorKind.Boarder:
                    rig.OnMeleeBegin = r =>
                    {
                        OnPlaySound?.Invoke("corsair_axe", r.AimPoint, 0.9f, r.SwingCount % 2 == 0 ? 1.13f : 0.94f);
                        ImpactFx.Of(this)?.SlashArc(r.GlobalPosition + Vector3.Up * 1.15f, -r.GlobalBasis.Z, r.GlobalBasis.X,
                            new Color(0.95f, 0.90f, 0.78f), 1.45f, heavy: r.SwingCount % 2 == 1);
                    };
                    rig.OnTouchDown = r =>
                    {
                        ImpactFx.Of(this)?.SandGeyser(r.GlobalPosition, 0.85f);
                        BodyDown(r.GlobalPosition, 7f, 1f);
                        OnPlaySound?.Invoke("corsair_land", r.GlobalPosition + Vector3.Up * 0.15f, 0.9f, 1f);
                    };
                    break;
                case EnemyBehaviorKind.Lookout:
                    // the cry: everyone near comes running
                    rig.OnSpotted = r =>
                    {
                        OnPlaySound?.Invoke("corsair_macaw", r.AimPoint, 1f, 0.94f + (float)_rng.NextDouble() * 0.12f);
                        ImpactFx.Of(this)?.AlarmWave(r.AimPoint, new Color(0.96f, 0.22f, 0.14f), 2.6f);
                        WakeNearbyPack(r.GlobalPosition, 50f);
                    };
                    break;
            }
        }

        // ------------------------------------------------------------------ blasts
        /// <summary>A bomb or a keg goes off: whoever is near and in the open is hurt, the crew worst of all.</summary>
        private void Blast(EnemyRig source, Vector3 centre, float radius, float near, float far, float crewNear, float crewFar, string cause)
        {
            OnPlaySound?.Invoke(cause == Corsairs.Keg ? "corsair_keg_blast" : "corsair_bomb_blast",
                centre, 1f, 0.95f + (float)_rng.NextDouble() * 0.1f);
            ImpactFx.Of(this)?.Blast(centre, radius, new Color(1f, 0.62f, 0.3f));
            BodyDown(centre, 9f, radius * 0.4f);
            foreach (DesertTarget t in Party)
            {
                if (!t.IsStanding) continue;
                Vector3 body = t.At(1f);
                float damage = Corsairs.Falloff(near, far, centre.DistanceTo(body), radius);
                if (damage > 0f && HasLineOfSight(centre, body)) t.Hurt?.Invoke(damage, centre, cause);
            }
            foreach (TrackedEnemy te in _enemies.ToArray())
            {
                EnemyRig r = te.Rig;
                if (r == source || !GodotObject.IsInstanceValid(r) || r.IsDead) continue;
                float damage = Corsairs.Falloff(crewNear, crewFar, centre.DistanceTo(r.AimPoint), radius);
                if (damage > 0f && HasLineOfSight(centre, r.AimPoint))
                {
                    if (source != null)
                    {
                        if (source.BurstOnItsOwn) r.BurstOnItsOwn = true;
                        else if (source.LastHitBy >= 0) r.LastHitBy = source.LastHitBy;
                    }
                    r.TakeDamage(damage, false, r.AimPoint, r.AimPoint - centre, true);
                }
            }
        }

        // ------------------------------------------------------------------ the harpoon
        private void LaunchHarpoon(TrackedEnemy tracked, Vector3 from, Vector3 dir)
        {
            EnemyRig rig = tracked.Rig;
            OnPlaySound?.Invoke("corsair_harpoon", from, 1f, 1f);
            DesertHarpoon line = DesertHarpoon.Launch(this, Party, rig, from, dir);
            line.OnStrike = t =>
            {
                if (!GodotObject.IsInstanceValid(rig) || rig.IsDead) return;
                Vector3 hitAt = t.At(1.1f);
                OnPlaySound?.Invoke("corsair_impact", hitAt, 1f, 0.88f);
                ImpactFx.Of(this)?.FuseSparks(hitAt, 7, new Color(1f, 0.74f, 0.32f));
                t.Hurt?.Invoke(Corsairs.HarpoonDamage, rig.GlobalPosition, tracked.KindName);
                Vector3 to = rig.GlobalPosition - t.Position();
                to.Y = 0f;
                float d = to.Length();
                float secs = Corsairs.HaulFor(d);
                if (secs > 0f && d > 0.01f) t.Yank?.Invoke(to / d * Corsairs.HaulSpeed + Vector3.Up * 2f, secs);
            };
            line.OnWall = at =>
            {
                OnPlaySound?.Invoke("corsair_impact", at, 0.7f, 1.18f);
                ImpactFx.Of(this)?.FuseSparks(at, 9, new Color(1f, 0.78f, 0.40f));
            };
        }

        // ------------------------------------------------------------------ the bombs
        private void LobBomb(TrackedEnemy tracked, Vector3 from, Vector3 feet)
        {
            EnemyRig rig = tracked.Rig;
            // where the quarry will be when it lands, a little short of the whole way
            float flat = new Vector2(feet.X - from.X, feet.Z - from.Z).Length();
            float time = Corsairs.LobTime(flat, from.Y - feet.Y, BombGravity);
            Vector3 run = tracked.Quarry?.Velocity() ?? Vector3.Zero;
            Vector3 aim = feet + new Vector3(run.X, 0f, run.Z) * (time * Corsairs.LobLead);
            Corsairs.LobVelocity(aim.X - from.X, aim.Y + 0.15f - from.Y, aim.Z - from.Z, time, BombGravity, out float vx, out float vy, out float vz);
            OnPlaySound?.Invoke("corsair_bomb_throw", from, 0.88f, 1f);
            DesertBomb bomb = DesertBomb.Launch(this, from, new Vector3(vx, vy, vz), BombGravity, Corsairs.FuseFor(time));
            bomb.OnBurst = at => Blast(null, at, Corsairs.BombRadius, Corsairs.BombNear, Corsairs.BombFar, Corsairs.BombOnCrew, Corsairs.BombOnCrewFar, tracked.KindName);
            bomb.OnLand = at => OnPlaySound?.Invoke("corsair_bomb_bounce", at, 0.64f, 1f);
        }

        // ------------------------------------------------------------------ how they arrive
        /// <summary>A boarding party: two or three slide down ropes from the sky round a player on the open sand, ahead and to
        /// the sides, so that they are seen coming. False when there is no open sky or sand for it.</summary>
        private bool TryBoarding(DesertTarget around)
        {
            if (!Edition.Pirate || DesertMode.Suspended) return false;
            Vector3 p = around.Position();
            if (MathF.Abs(p.Y - SampleGround(p.X, p.Z)) > 2f) return false;
            Vector3 ahead = around.Forward();
            ahead.Y = 0f;
            ahead = ahead.LengthSquared() > 0.01f ? ahead.Normalized() : Vector3.Forward;
            int want = _rng.NextDouble() < 0.4 ? 3 : 2, made = 0;
            for (int attempt = 0; attempt < want * 4 && made < want; attempt++)
            {
                Vector3 c = p + ahead.Rotated(Vector3.Up, Mathf.DegToRad(-75f + (float)_rng.NextDouble() * 150f)) * (9f + (float)_rng.NextDouble() * 6f);
                if (CathedralOnSand() && DesertWorld.DistToCathedral(c.X, c.Z) < SafeRadius) continue;
                if (InSiteFootprint(c.X, c.Z, 7f)) continue;
                c.Y = SampleGround(c.X, c.Z);
                if (!IsSpawnClear(c) || !SkyClear(c)) continue;
                EnemyRig rig = SpawnEnemy(Corsairs.Boarder, c + Vector3.Up * 16f, dormant: false);
                if (rig == null) continue;
                rig.DropIn();
                Roam(rig);
                made++;
            }
            if (made > 0) OnPlaySound?.Invoke("corsair_board", p + ahead * 12f + Vector3.Up * 14f, 0.9f, 1f);
            return made > 0;
        }

        private bool SkyClear(Vector3 at)
        {
            using var up = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 1f, at + Vector3.Up * 40f);
            return GetWorld3D().DirectSpaceState.IntersectRay(up).Count == 0;
        }

        /// <summary>The drowned come up in twos and threes.</summary>
        private void MoreDrowned(EnemyRig first, Vector3 at, bool awake)
        {
            if (first == null) return;
            int more = _rng.NextDouble() < 0.5 ? 1 : 2;
            for (int attempt = 0; attempt < more * 3 && more > 0; attempt++)
            {
                Vector3 c = at + Vector3.Forward.Rotated(Vector3.Up, (float)_rng.NextDouble() * MathF.Tau) * (1.6f + (float)_rng.NextDouble() * 1.8f);
                c.Y = SampleGround(c.X, c.Z);
                if (!IsSpawnClear(c)) continue;
                EnemyRig rig = SpawnEnemy(Corsairs.Drowned, c, dormant: !awake);
                Roam(rig);
                if (rig != null && !awake) rig.SetHomeBounds(new Vector2(at.X - 11f, at.Z - 11f), new Vector2(at.X + 11f, at.Z + 11f));
                more--;
            }
        }
    }

    /// <summary>Lightweight runtime FX companion for Blender-rigged corsair GLBs (keg fuse sparks/light, shark sand submerge & wake).</summary>
    internal sealed partial class CorsairGlbFx : Node3D
    {
        public EnemyRig Rig;
        public Node3D TargetVisual;
        public bool IsKeg, IsShark;
        private OmniLight3D _fuseLight;
        private float _fxTimer, _surfaced = 1f;
        private bool _wasFlying;

        public override void _PhysicsProcess(double delta)
        {
            if (Rig == null || !IsInstanceValid(Rig) || TargetVisual == null || !IsInstanceValid(TargetVisual)) return;
            float dt = (float)delta;
            if (IsKeg && !Rig.IsDead)
            {
                float fuse = Rig.FuseLeft;
                bool lit = fuse >= 0f;
                if (lit && _fuseLight == null)
                {
                    _fuseLight = new OmniLight3D { LightColor = new Color(1f, 0.52f, 0.14f), OmniRange = 3.2f, Position = new Vector3(0f, 1.85f, 0f) };
                    AddChild(_fuseLight);
                }
                if (_fuseLight != null)
                {
                    float urgency = lit ? 1f - fuse / MathF.Max(0.01f, Rig.FuseSeconds) : 0f;
                    _fuseLight.LightEnergy = lit ? (1.2f + 1.8f * urgency) : 0f;
                    if (lit && (_fxTimer -= dt) <= 0f)
                    {
                        _fxTimer = Mathf.Lerp(0.08f, 0.04f, urgency);
                        ImpactFx.Of(this)?.FuseSparks(Rig.GlobalPosition + Vector3.Up * 1.82f, 2 + (int)(urgency * 3f), new Color(1f, 0.58f, 0.14f));
                    }
                }
            }
            if (IsShark && !Rig.IsDead)
            {
                bool under = Rig.Buried || Rig.Diving;
                _surfaced = Mathf.MoveToward(_surfaced, under ? 0f : 1f, dt * (under ? 2.5f : 5.5f));
                TargetVisual.Position = new Vector3(0f, Mathf.Lerp(-0.42f, 0f, _surfaced), 0f);
                float speed = new Vector2(Rig.Velocity.X, Rig.Velocity.Z).Length();
                if (Rig.Buried && speed > 1f && (_fxTimer -= dt) <= 0f)
                {
                    _fxTimer = 0.22f;
                    ImpactFx.Of(this)?.Surface(ImpactSurface.Sand, Rig.GlobalPosition + Vector3.Up * 0.06f, Vector3.Up, Vector3.Zero, 0.45f, false, out _, out _);
                }
                bool flying = !Rig.Buried && !Rig.Exposed && !Rig.Diving && !Rig.IsOnFloor();
                if (_wasFlying && !flying)
                    ImpactFx.Of(this)?.SandGeyser(Rig.GlobalPosition, 0.72f);
                _wasFlying = flying;
            }
        }
    }
}
