using System;
using PryingEyes;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>One player and what they ride. Player 1 is the first rider; split screen adds the others.</summary>
    public sealed class VehicleRider
    {
        internal VehicleRider(DesertVehicleController fleet, int seat)
        {
            _fleet = fleet;
            Seat = seat;
        }

        private readonly DesertVehicleController _fleet;
        internal bool Riding, Flying, DismountPending;
        /// <summary>Use in a plane in the air, being held: for how long (BikeJump.BailHold and they jump).</summary>
        internal bool BailArmed;
        internal float Bail;
        internal float EdgeWarnLeft;
        internal SurfaceTrailRibbon Trail;
        internal readonly List<string> Owned = new();
        public IReadOnlyList<string> OwnedIds => Owned;

        public int Seat { get; }
        public PlayerRig Player { get; set; }
        /// <summary>The bike under them, or else the last one they had (the first of their row to begin with).</summary>
        public VehicleBikeRig Bike { get; internal set; }
        /// <summary>Split screen: what only their camera sees, and what the others see of them (0: one player alone).</summary>
        public uint ViewLayers { get; set; }
        public uint BodyLayers { get; set; }
        public Action<float, Vector3> Hurt { get; set; }
        public Action<string> Notice { get; set; }
        public Action<string, string> BoundaryNotice { get; set; }

        public bool IsRidingBike => Riding && Bike != null;
        public bool IsFlyingPlane => Flying && _fleet.Plane != null;
        public bool IsInAnyVehicle => IsRidingBike || IsFlyingPlane;
        /// <summary>The machine they are on, or null on foot.</summary>
        public CharacterBody3D Vehicle => IsFlyingPlane ? _fleet.Plane : IsRidingBike ? Bike : null;
        public Camera3D Camera => IsFlyingPlane ? _fleet.Plane.Camera : IsRidingBike ? Bike.Camera : Player?.Camera;
        public Vector3 Position => Vehicle?.GlobalPosition ?? Player?.GlobalPosition ?? Vector3.Zero;
        public float Yaw => Vehicle?.Rotation.Y ?? Player?.Rotation.Y ?? 0f;
        public float SpeedMps => IsFlyingPlane ? _fleet.Plane.AirSpeed : IsRidingBike ? Mathf.Abs(Bike.CurrentSpeed) : 0f;
        public float MaxSpeedMps => IsFlyingPlane ? DesertFlight.TopSpeed : Bike != null ? Bike.BoostSpeed : 31f;
        public bool IsBoosting => IsRidingBike && Bike.IsBoosting;
        public bool IsReversing => IsRidingBike && Bike.CurrentSpeed < -0.2f;
        public float AltitudeMeters => IsFlyingPlane ? _fleet.Plane.AltitudeMeters : 0f;
        public string VehicleName => IsFlyingPlane ? "Libeccio" : Bike != null ? Bike.DisplayName : "Ruggine";
        public string VehicleId => IsFlyingPlane ? DesertCatalog.PlaneBikeId : Bike != null ? Bike.BikeId : DesertCatalog.StarterBikeId;
        public float Revs => IsFlyingPlane ? _fleet.Plane.Revs : Bike != null ? Bike.Revs : 0f;
        public float Throttle => IsFlyingPlane ? _fleet.Plane.Throttle : Bike != null ? Bike.Throttle : 0f;
    }

    /// <summary>
    /// Orchestrates all Desert vehicles (starter Ruggine + 9 Pista bikes + Libeccio plane)
    /// derived from DesertCatalog.BikesCatalog (Rules/Track Bikes + BikeJump + DesertFlight):
    /// - Spawns owned bikes in 10 Hangar bays &amp; Libeccio on the Runway
    /// - Handles mount/dismount, BikeJump mid-air leap + coasting
    /// - Wires roadkill plowing against EnemyRigs, RideHitWindow crash damage,
    ///   island/lift/slide edge limiters, night headlight state, SurfaceTrailRibbon tracks,
    ///   and DesertMotionEvents emissions.
    /// </summary>
    public partial class DesertVehicleController : Node3D
    {
        public const float PlowMinSpeed = 5.5f;
        private const float PlowLossPerHit = 0.05f;
        private const float PlowCooldownSec = 0.8f;

        private readonly List<VehicleBikeRig> _bikes = new();
        private readonly List<VehicleRider> _riders = new();
        private readonly Dictionary<VehicleBikeRig, (int row, int bay)> _homes = new();
        private readonly Dictionary<VehicleBikeRig, VehicleRider> _lastRider = new();
        private readonly Dictionary<EnemyRig, float> _plowedCooldowns = new();
        // run over and still standing: the bike goes through them until they are clear of it
        private readonly List<(VehicleBikeRig bike, EnemyRig enemy)> _goingThrough = new();
        private const float PlowClear = 2.6f;
        private readonly List<Vector3> _parkedPositionsCache = new();

        private PlaneRig _plane;

        public DesertVehicleController() => _riders.Add(new VehicleRider(this, 0));

        private VehicleRider First => _riders[0];

        public IDesertWorldServices WorldServices { get; set; }
        public IDesertAtmosphereState Atmosphere { get; set; }
        public DesertIslandSystem Island { get; set; }
        public DesertMotionEvents MotionEvents { get; set; }
        public Node3D EnemiesRoot { get; set; }
        /// <summary>The bike's blow on one of them: true as it lands, false right after.</summary>
        public Action<EnemyRig, bool> OnRunOverBlow { get; set; }
        public Material FallbackMetalMaterial { get; set; }

        // Player 1, the only rider of a single game
        public PlayerRig Player { get => First.Player; set => First.Player = value; }
        public Action<float, Vector3> OnRiderDamaged { get => First.Hurt; set => First.Hurt = value; }
        public Action<string> OnNotice { get => First.Notice; set => First.Notice = value; }
        public Action<string, string> OnBoundaryNotice { get => First.BoundaryNotice; set => First.BoundaryNotice = value; }

        public bool IsRidingBike => First.IsRidingBike;
        public bool IsFlyingPlane => First.IsFlyingPlane;
        public bool IsInAnyVehicle => First.IsInAnyVehicle;
        public VehicleBikeRig ActiveBike => First.Bike;
        public PlaneRig Plane => _plane;
        public IReadOnlyList<VehicleBikeRig> AllBikes => _bikes;
        public IReadOnlyList<VehicleRider> Riders => _riders;

        public float CurrentSpeedMps => First.SpeedMps;
        public float CurrentMaxSpeedMps => First.MaxSpeedMps;
        public bool IsBoosting => First.IsBoosting;
        public bool IsReversing => First.IsReversing;
        public float AltitudeMeters => First.AltitudeMeters;
        public string ActiveVehicleName => First.VehicleName;
        public string ActiveVehicleId => First.VehicleId;
        public float ActiveRevs => First.Revs;
        public float ActiveThrottle => First.Throttle;

        public IReadOnlyList<Vector3> ParkedBikePositions
        {
            get
            {
                _parkedPositionsCache.Clear();
                for (int i = 0; i < _bikes.Count; i++)
                {
                    VehicleBikeRig b = _bikes[i];
                    if (b != null && !b.IsMounted)
                        _parkedPositionsCache.Add(b.GlobalPosition);
                }
                if (_plane != null && !_plane.IsPiloted)
                    _parkedPositionsCache.Add(_plane.GlobalPosition);
                return _parkedPositionsCache;
            }
        }

        private static readonly (Color Primary, Color Secondary)[] LiveryColors =
        {
            (new Color(0.68f, 0.16f, 0.12f), new Color(0.16f, 0.16f, 0.18f)),
            (new Color(0.14f, 0.36f, 0.68f), new Color(0.88f, 0.86f, 0.80f)),
            (new Color(0.18f, 0.48f, 0.24f), new Color(0.14f, 0.14f, 0.14f)),
            (new Color(0.84f, 0.56f, 0.12f), new Color(0.14f, 0.14f, 0.16f)),
            (new Color(0.24f, 0.24f, 0.28f), new Color(0.76f, 0.18f, 0.14f)),
            (new Color(0.82f, 0.78f, 0.70f), new Color(0.64f, 0.16f, 0.14f)),
        };

        public override void _Ready()
        {
            foreach (VehicleRider r in _riders) GiveTrail(r);
        }

        private void GiveTrail(VehicleRider r)
        {
            if (r.Trail != null) return;
            r.Trail = new SurfaceTrailRibbon { Name = $"DesertTireTracks{r.Seat}" };
            AddChild(r.Trail);
        }

        /// <summary>The garage's name boards, wherever it stands (the sand garage is not the island's).</summary>
        public Action<IReadOnlyList<string>> HangarNamesChanged { get; set; }

        /// <summary>Empties the garage and fills it again: player 1's row from 'ownedIds', the others' from their own.</summary>
        public void SpawnGarageVehicles(IReadOnlyList<string> ownedIds = null, bool onFlyingIsland = true)
        {
            ClearVehicles();
            Own(First, ownedIds);
            foreach (VehicleRider r in _riders) SpawnRow(r);
        }

        /// <summary>Another player (split screen): a row of the garage with the vehicles they own.</summary>
        public VehicleRider AddRider(PlayerRig player, IReadOnlyList<string> ownedIds)
        {
            var r = new VehicleRider(this, _riders.Count) { Player = player };
            _riders.Add(r);
            GiveTrail(r);
            Own(r, ownedIds);
            SpawnRow(r);
            return r;
        }

        /// <summary>Back to one player: the others get off, and their rows and tracks go.</summary>
        public void RemoveExtraRiders()
        {
            while (_riders.Count > 1)
            {
                VehicleRider r = _riders[_riders.Count - 1];
                Eject(r);
                for (int i = _bikes.Count - 1; i >= 0; i--)
                {
                    VehicleBikeRig b = _bikes[i];
                    if (!_homes.TryGetValue(b, out var home) || home.row != r.Seat) continue;
                    VehicleRider using_ = RiderOn(b);
                    if (using_ != null) Eject(using_);
                    _homes.Remove(b);
                    _lastRider.Remove(b);
                    _bikes.RemoveAt(i);
                    b.QueueFree();
                }
                r.Trail?.QueueFree();
                _riders.RemoveAt(_riders.Count - 1);
            }
            // the others' last rider may have gone with them
            foreach (VehicleBikeRig b in _bikes)
                if (_lastRider.TryGetValue(b, out VehicleRider last) && !_riders.Contains(last)) _lastRider.Remove(b);
        }

        private static void Own(VehicleRider r, IReadOnlyList<string> ownedIds)
        {
            r.Owned.Clear();
            if (ownedIds != null)
                for (int i = 0; i < ownedIds.Count; i++)
                    if (!string.IsNullOrEmpty(ownedIds[i]) && !r.Owned.Contains(ownedIds[i]))
                        r.Owned.Add(ownedIds[i]);
            if (!r.Owned.Contains(DesertCatalog.StarterBikeId))
                r.Owned.Insert(0, DesertCatalog.StarterBikeId);
        }

        private void SpawnRow(VehicleRider r)
        {
            int bay = 0;
            r.Bike = null;
            foreach (string id in r.Owned)
            {
                DesertBikeEntry entry = DesertCatalog.FindBike(id);
                if (entry.IsPlane)
                {
                    if (_plane == null) SpawnPlane();
                }
                else if (bay < DesertIslandYard.Bays)
                {
                    VehicleBikeRig bike = SpawnBikeInBay(entry, r, bay++);
                    r.Bike ??= bike;
                }
            }
            if (r == First) ShowHangarNames();
        }

        private void ShowHangarNames()
        {
            var names = new List<string>();
            foreach (VehicleBikeRig b in _bikes)
                if (_homes.TryGetValue(b, out var home) && home.row == 0) names.Add(b.DisplayName);
            Island?.RefreshHangarNames(names);
            HangarNamesChanged?.Invoke(names);
        }

        public void UnlockAndSpawnVehicle(string bikeId, bool onFlyingIsland = true) => UnlockAndSpawnVehicle(First, bikeId);

        /// <summary>A vehicle just bought: it goes into that player's row of the garage (the plane on the runway).</summary>
        public void UnlockAndSpawnVehicle(VehicleRider r, string bikeId)
        {
            if (string.IsNullOrEmpty(bikeId) || r.Owned.Contains(bikeId)) return;
            r.Owned.Add(bikeId);
            DesertBikeEntry entry = DesertCatalog.FindBike(bikeId);

            if (entry.IsPlane)
            {
                if (_plane == null) SpawnPlane();
                return;
            }

            int bayIdx = 0;
            foreach (var home in _homes.Values)
                if (home.row == r.Seat) bayIdx++;
            if (bayIdx < DesertIslandYard.Bays)
            {
                VehicleBikeRig bike = SpawnBikeInBay(entry, r, bayIdx);
                if (!r.Riding) r.Bike = bike;
                if (r == First) ShowHangarNames();
            }
        }

        private VehicleRider RiderOn(VehicleBikeRig bike)
        {
            foreach (VehicleRider r in _riders)
                if (r.Riding && r.Bike == bike) return r;
            return null;
        }

        private VehicleBikeRig SpawnBikeInBay(DesertBikeEntry entry, VehicleRider owner, int bayIdx)
        {
            Vector3 pos = GetBayWorldPosition(owner.Seat, bayIdx, out float heading);

            (Color pri, Color sec) = LiveryColors[Math.Abs(entry.Skin) % LiveryColors.Length];
            VehicleBikeRig bike = null;
            bike = new VehicleBikeRig
            {
                Name = $"Bike_{entry.Id}_{owner.Seat}_{bayIdx}",
                BikeId = entry.Id,
                DisplayName = entry.Name,
                Style = entry.Style,
                LiverySkin = entry.Skin,
                LiveryPrimary = pri,
                LiverySecondary = sec,
                ModelScale = entry.Scale,
                MaxSpeed = entry.TopSpeed,
                BoostSpeed = entry.BoostSpeed,
                ReverseSpeed = entry.ReverseSpeed,
                AccelMult = entry.AccelMult,
                BrakeMult = entry.BrakeMult,
                TurnMult = entry.TurnMult,
                IdleRpm = entry.IdleRpm,
                RedlineRpm = entry.RedlineRpm,
                ModelPath = entry.ModelPath,
                FallbackMaterial = FallbackMetalMaterial,
                TrackTrail = owner.Trail,
                InputSource = owner.Player?.InputSource,
                HomePosition = pos,
                HomeHeadingRad = heading,
                GetGroundHeight = GetGroundY,
                IsSandAt = p => WorldServices == null || WorldServices.GetSurfaceAt(p) == DesertSurfaceKind.Sand,
                // at walking pace and in reverse the rim of the island stops the bike; from 14 km/h up it goes over
                EdgeVelocityLimiter = (world, vel, dt) => Island != null
                    ? Island.RideEdgeLimited(world, vel, entry.BoostSpeed, dt, DesertIslandYard.GoesOffEdge(vel.Dot(-bike.GlobalTransform.Basis.Z)))
                    : vel,
                OnCheckPlow = (bikePos, dir, speed, dt) =>
                    CheckRoadkillPlow(bike, _lastRider.TryGetValue(bike, out VehicleRider last) ? last.Seat : -1, bikePos, dir, speed, dt),
                // the engine one hears is player 1's
                OnVehicleTick = (spd, boost, brake) => { if (RiderOn(bike) is null or { Seat: 0 }) MotionEvents?.EmitVehicleTick(spd, boost, brake); },
                OnImpact = (at, str) => MotionEvents?.EmitVehicleImpact(at, str * 20f),
                OnCrashDamage = (fromPos, dmg, lost) =>
                {
                    MotionEvents?.EmitVehicleImpact(fromPos, lost);
                    RiderOn(bike)?.Hurt?.Invoke(dmg, fromPos);
                }
            };
            AddChild(bike);
            bike.Park(pos, heading);
            _bikes.Add(bike);
            _homes[bike] = (owner.Seat, bayIdx);
            return bike;
        }

        private void SpawnPlane()
        {
            if (_plane != null && GodotObject.IsInstanceValid(_plane))
                _plane.QueueFree();

            DesertBikeEntry def = DesertCatalog.FindBike(DesertCatalog.PlaneBikeId);
            Vector3 pos = GetPlaneHomeWorldPosition();

            _plane = new PlaneRig
            {
                Name = "LibeccioPlane",
                CruiseSpeed = def.TopSpeed,
                BoostSpeed = def.BoostSpeed,
                InputSource = Player?.InputSource,
                HomePosition = pos,
                HomeHeadingRad = ParkedHeading,
                GetGroundHeight = GetGroundY,
                GetCeilingWorldY = (worldPos, grounded) =>
                {
                    float sandY = GetGroundY(worldPos.X, worldPos.Z);
                    return Island != null ? Island.FlightCeiling(worldPos, sandY, grounded) : sandY + DesertFlight.Ceiling;
                },
                OnVehicleTick = (spd, boost, brake) => { if (_plane == null || !_plane.IsPiloted || First.Flying) MotionEvents?.EmitVehicleTick(spd, boost, brake); },
                OnImpact = (at, str) => MotionEvents?.EmitVehicleImpact(at, str * 20f),
                FallGravity = BikeJump.FallGravity,
                FallTerminal = BikeJump.FallTerminal,
                FallStops = BikeJump.FallStops,
                CoastDeceleration = BikeJump.CoastDeceleration
            };
            AddChild(_plane);
            _plane.Park(pos, ParkedHeading);
        }

        public void ClearVehicles()
        {
            foreach (VehicleRider r in _riders)
            {
                r.Riding = r.Flying = r.DismountPending = false;
                r.Bike = null;
            }
            for (int i = 0; i < _bikes.Count; i++)
            {
                if (_bikes[i] != null && GodotObject.IsInstanceValid(_bikes[i]))
                    _bikes[i].QueueFree();
            }
            _bikes.Clear();
            _homes.Clear();
            _lastRider.Clear();
            if (_plane != null && GodotObject.IsInstanceValid(_plane))
                _plane.QueueFree();
            _plane = null;
        }

        public bool TryMountNearest(float maxRange = 4.2f) => TryMountNearest(First, maxRange);

        public bool TryMountNearest(VehicleRider r, float maxRange = 4.2f)
        {
            if (r.Player == null || r.IsInAnyVehicle) return false;

            Vector3 pPos = r.Player.GlobalPosition;
            if (_plane != null && !_plane.IsPiloted && _plane.GlobalPosition.DistanceTo(pPos) <= maxRange + 1.5f)
            {
                MountPlane(r);
                return true;
            }

            VehicleBikeRig nearest = null;
            float best = maxRange;
            for (int i = 0; i < _bikes.Count; i++)
            {
                VehicleBikeRig b = _bikes[i];
                if (b == null || b.IsMounted || b.IsCoasting) continue;
                float d = b.GlobalPosition.DistanceTo(pPos);
                if (d < best)
                {
                    best = d;
                    nearest = b;
                }
            }
            if (nearest != null)
            {
                MountBike(r, nearest);
                return true;
            }
            return false;
        }

        public void MountBike(VehicleBikeRig bike) => MountBike(First, bike);

        public void MountBike(VehicleRider r, VehicleBikeRig bike)
        {
            if (bike == null || r.Player == null || bike.IsCoasting || bike.IsMounted) return;
            if (r.Flying) DismountPlane(r, force: true);
            r.Bike = bike;
            r.Riding = true;
            r.DismountPending = false;
            _lastRider[bike] = r;
            bike.InputSource = r.Player.InputSource;
            bike.TrackTrail = r.Trail;
            bike.ViewAspect = r.Player.ViewAspect;
            bike.ViewKick = r.Player.ViewKick;   // the gun kicks the view in the saddle too
            bike.SetRiderLayers(r.ViewLayers);
            bike.IgnoreBody(r.Player, true);
            r.Player.SetActive(false);
            bike.SetMounted(true);
            // ridden as it is walked: from the eyes, or from behind in third person (the chase camera a little higher and farther)
            bike.ChaseOffset = r.Player.ThirdPersonOffset + new Vector3(0f, 0.52f, 0.7f);
            bike.SetRiderCamera(r.Player.IsThirdPerson);
            bike.ShowRider(r.Player.BodyModelPath, r.Player.BodyFallbackMaterial, r.BodyLayers);
            r.Notice?.Invoke($"In sella: {bike.DisplayName}");
        }

        public void DismountOrLeapBike() => DismountOrLeapBike(First);

        public void DismountOrLeapBike(VehicleRider r)
        {
            if (!r.IsRidingBike || r.Player == null) return;
            VehicleBikeRig b = r.Bike;
            PlayerRig player = r.Player;
            float speed = Mathf.Abs(b.CurrentSpeed);
            bool grounded = b.IsGrounded;

            // everywhere, on the island, on the lift and on the slide too (as Unity)
            if (BikeJump.Leaps(speed, grounded))
            {
                // BikeJump mid-air leap + bike coasting
                Vector3 fwd = -b.GlobalTransform.Basis.Z;
                fwd.Y = 0f;
                fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Forward;
                Vector3 vel = new(b.Velocity.X, 0f, b.Velocity.Z);
                float carried = BikeJump.CarriedSpeed(speed);
                // in the air there is no ground to push off: the body keeps the bike's climb or fall and adds a little
                float upVel = grounded ? BikeJump.TakeoffVelocity(speed, player.Gravity) : BikeJump.AirLaunch(b.Velocity.Y);

                Vector3 launchOrigin = b.GlobalPosition + Vector3.Up * 0.45f;
                float heading = b.Rotation.Y;
                b.IgnoreBody(player, true);
                b.HideRider();
                b.BeginCoast(b.GlobalPosition, heading, vel);
                r.Riding = false;
                r.DismountPending = false;

                player.GlobalPosition = launchOrigin;
                player.Rotation = new Vector3(0f, heading, 0f);
                player.Velocity = fwd * carried + Vector3.Up * upVel;
                player.Parkour.ArmBikeJumpRoll(BikeJump.RollWindow);
                player.SetThirdPerson(b.IsThirdPerson);   // the view may have been switched in the saddle
                player.SetActive(true);
                r.Notice?.Invoke("Salto dalla moto!");
                return;
            }

            StepOff(r);
        }

        private void StepOff(VehicleRider r)
        {
            VehicleBikeRig b = r.Bike;
            Vector3 right = b.GlobalTransform.Basis.X;
            Vector3 exitPos = b.GlobalPosition + right * 1.45f + Vector3.Up * 0.15f;
            float gy = GetGroundY(exitPos.X, exitPos.Z);
            if (exitPos.Y < gy) exitPos.Y = gy + 0.1f;

            b.IgnoreBody(r.Player, false);
            b.HideRider();
            b.Park(b.GlobalPosition, b.Rotation.Y);
            r.Riding = false;
            r.DismountPending = false;
            r.Player.GlobalPosition = exitPos;
            r.Player.Rotation = new Vector3(0f, b.Rotation.Y, 0f);
            r.Player.Velocity = Vector3.Zero;
            r.Player.SetThirdPerson(b.IsThirdPerson);
            r.Player.SetActive(true);
        }

        /// <summary>Off whatever they are on, at once (felled, or leaving the game): a plane left in the air goes home.</summary>
        public void Eject(VehicleRider r)
        {
            if (r.IsRidingBike)
            {
                StepOff(r);
                return;
            }
            if (!r.IsFlyingPlane) return;
            bool airborne = !_plane.IsGrounded;
            DismountPlane(r, force: true);
            if (airborne) _plane.Park(GetPlaneHomeWorldPosition(), ParkedHeading);
        }

        public void MountPlane() => MountPlane(First);

        public void MountPlane(VehicleRider r)
        {
            if (_plane == null || r.Player == null || _plane.IsPiloted) return;
            if (r.IsRidingBike) DismountOrLeapBike(r);
            if (r.IsRidingBike) return;   // they would not let go of the handlebars
            r.Flying = true;
            r.DismountPending = false;
            r.BailArmed = false;
            _plane.InputSource = r.Player.InputSource;
            _plane.ViewAspect = r.Player.ViewAspect;
            _plane.IgnoreBody(r.Player, true);
            r.Player.SetActive(false);
            _plane.SetPiloted(true);
            _plane.SetRiderCamera(r.Player.IsThirdPerson);
            _plane.ShowRider(r.Player.BodyModelPath, r.Player.BodyFallbackMaterial, r.BodyLayers);
            r.Notice?.Invoke("Libeccio: W/S gas-freno, A/D virata, Spazio sali, F atterra e scendi (in volo, tienilo premuto per lanciarti).");
        }

        /// <summary>Use, in a plane that is in the air: a tap lands it as always, held for BikeJump.BailHold the pilot jumps out
        /// of it. Which of the two it is, is known only when the key is let go or the time is up. False on the ground (there
        /// Use is the ordinary one); the prompt to show otherwise.</summary>
        public bool TickPlaneUse(VehicleRider r, bool pressed, bool held, float dt, out string prompt)
        {
            prompt = null;
            if (!r.IsFlyingPlane || _plane == null || _plane.IsGrounded)
            {
                r.BailArmed = false;
                return false;
            }
            if (pressed) { r.BailArmed = true; r.Bail = 0f; }
            if (r.BailArmed)
            {
                r.Bail += dt;
                if (!held)
                {
                    r.BailArmed = false;
                    DismountPlane(r);
                }
                else if (r.Bail >= BikeJump.BailHold) BailOut(r);
            }
            int blocks = Math.Clamp((int)(r.Bail / BikeJump.BailHold * 10f), 0, 10);
            prompt = r.BailArmed ? "TI LANCI " + new string('█', blocks) + new string('░', 10 - blocks)
                : r.DismountPending ? "Atterraggio in corso   F annulla   ·   tieni F: lanciati"
                : "F atterra e scendi   ·   tieni F: lanciati";
            return true;
        }

        /// <summary>Out of the plane in the air, like off a bike in the air: the body goes on with the way of the plane and
        /// falls (hold jump for the wingsuit), the plane falls too and stays where it comes down.</summary>
        private void BailOut(VehicleRider r)
        {
            PlayerRig player = r.Player;
            Vector3 was = _plane.Velocity;
            var flat = new Vector3(was.X, 0f, was.Z);
            float speed = flat.Length();
            Vector3 fwd = -_plane.GlobalTransform.Basis.Z;
            fwd.Y = 0f;
            fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Forward;
            Vector3 dir = speed > 0.01f ? flat / speed : fwd;
            float heading = _plane.Rotation.Y;

            _plane.IgnoreBody(player, true);
            _plane.HideRider();
            _plane.OnFallEnded = () => { if (GodotObject.IsInstanceValid(player)) _plane.IgnoreBody(player, false); };
            _plane.BeginFall(was);
            r.Flying = false;
            r.BailArmed = false;
            r.DismountPending = false;

            player.GlobalPosition = _plane.GlobalPosition + Vector3.Up * 1.6f;
            player.Rotation = new Vector3(0f, heading, 0f);
            player.Velocity = dir * BikeJump.CarriedSpeed(speed) + Vector3.Up * BikeJump.AirLaunch(was.Y);
            player.Parkour.ArmBikeJumpRoll(BikeJump.RollWindow);
            player.SetThirdPerson(_plane.IsThirdPerson);
            player.SetActive(true);
            r.Notice?.Invoke("Ti sei lanciato: tieni premuto salto per la tuta alare.");
        }

        public void DismountPlane(bool force = false) => DismountPlane(First, force);

        public void DismountPlane(VehicleRider r, bool force = false)
        {
            if (!r.IsFlyingPlane || r.Player == null) return;
            if (!force && (!_plane.IsGrounded || _plane.AirSpeed > 4.0f))
            {
                r.DismountPending = !r.DismountPending;
                r.Notice?.Invoke(r.DismountPending
                    ? "Atterra e rallenta sotto i 14 km/h per scendere."
                    : "Resti a bordo.");
                return;
            }

            Vector3 exitPos = _plane.GlobalPosition + _plane.GlobalTransform.Basis.X * 1.85f + Vector3.Up * 0.25f;
            _plane.IgnoreBody(r.Player, false);
            _plane.HideRider();
            _plane.Park(_plane.GlobalPosition, _plane.Rotation.Y);
            r.Flying = false;
            r.DismountPending = false;
            r.Player.GlobalPosition = exitPos;
            r.Player.Rotation = new Vector3(0f, _plane.Rotation.Y, 0f);
            r.Player.Velocity = Vector3.Zero;
            r.Player.SetThirdPerson(_plane.IsThirdPerson);
            r.Player.SetActive(true);
        }

        public string RecallStrayedVehicles()
        {
            int count = 0;
            for (int i = 0; i < _bikes.Count; i++)
            {
                VehicleBikeRig b = _bikes[i];
                if (b == null || b.IsMounted || !_homes.TryGetValue(b, out var home)) continue;
                Vector3 homePos = GetBayWorldPosition(home.row, home.bay, out float heading);
                Vector2 flat = new(b.GlobalPosition.X - homePos.X, b.GlobalPosition.Z - homePos.Z);
                if (flat.LengthSquared() > 1f)
                {
                    b.Park(homePos, heading);
                    count++;
                }
            }
            if (_plane != null && !_plane.IsPiloted)
            {
                Vector3 pHome = GetPlaneHomeWorldPosition();
                Vector2 flat = new(_plane.GlobalPosition.X - pHome.X, _plane.GlobalPosition.Z - pHome.Z);
                if (flat.LengthSquared() > 1f)
                {
                    _plane.Park(pHome, Mathf.Pi);
                    count++;
                }
            }
            return count == 0
                ? "I tuoi mezzi sono già tutti al loro posto."
                : count == 1 ? "Un mezzo è tornato al suo posto." : $"{count} mezzi sono tornati al loro posto.";
        }

        /// <summary>Parked machines face south. Unity counts headings from +z, Godot's forward is -z: hence the half turn.</summary>
        private const float ParkedHeading = DesertIslandYard.BayHeading + Mathf.Pi;

        private Vector3 GetBayWorldPosition(int row, int bayIdx, out float heading)
        {
            heading = ParkedHeading;
            bayIdx = Math.Clamp(bayIdx, 0, DesertIslandYard.Bays - 1);
            row = Math.Clamp(row, 0, DesertIslandYard.MaxRows - 1);
            if (Island != null)
            {
                DesertIslandYard.Bay(row, bayIdx, out float bx, out float bz);
                return Island.WorldOf(new Vector3(bx, DesertIsland.DeckY + 0.05f, bz));
            }
            // on the sand: the bays of the open-air garage beside the steps (DesertGarageSiteNode)
            float gx = 30f + 2f * bayIdx;
            float gz = -9f - DesertIslandYard.RowPitch * row;
            return new Vector3(gx, GetGroundY(gx, gz) + 0.05f, gz);
        }

        private Vector3 GetPlaneHomeWorldPosition()
        {
            if (Island != null)
            {
                DesertIslandYard.PlaneSpot(0, out float px, out float pz);
                return Island.WorldOf(new Vector3(px, DesertIsland.DeckY + 0.05f, pz));
            }
            return new Vector3(56f, GetGroundY(56f, -10f) + 0.05f, -10f);
        }

        private float CheckRoadkillPlow(VehicleBikeRig bike, int seat, Vector3 bikePos, Vector3 dir, float speed, float dt)
        {
            if (EnemiesRoot == null || speed < PlowMinSpeed) return 0f;

            Vector3 a = bikePos - dir * 0.45f;
            Vector3 ab = dir * (0.45f + 0.95f + speed * dt * 1.5f);
            float abLen2 = Math.Max(0.01f, ab.LengthSquared());
            const float reach = 0.92f;
            float totalLoss = 0f;

            foreach (Node child in EnemiesRoot.GetChildren())
            {
                if (child is not EnemyRig enemy || enemy.IsDead) continue;
                // flyers, the stone statue and the bosses are not run over: they stay in the way
                if (enemy.IsFlying || enemy.IsBoss || enemy.Behavior == EnemyBehaviorKind.Statue || enemy.MaxHealth >= 1000f) continue;
                if (_plowedCooldowns.TryGetValue(enemy, out float cool) && cool > 0f) continue;

                Vector3 ep = enemy.GlobalPosition;
                if (Mathf.Abs(ep.Y - bikePos.Y) > 1.35f) continue;

                Vector3 rel = ep - a;
                rel.Y = 0f;
                float t = Mathf.Clamp(rel.Dot(ab) / abLen2, 0f, 1f);
                Vector3 off = rel - ab * t;
                if (off.LengthSquared() > reach * reach) continue;

                _plowedCooldowns[enemy] = PlowCooldownSec;
                // before the blow and the move: a survivor is not a wall
                bike.AddCollisionExceptionWith(enemy);
                enemy.AddCollisionExceptionWith(bike);
                _goingThrough.Add((bike, enemy));
                enemy.LastHitBy = seat;
                OnRunOverBlow?.Invoke(enemy, true);
                enemy.TakeDamage(10f * speed);
                OnRunOverBlow?.Invoke(enemy, false);
                totalLoss += PlowLossPerHit;
                MotionEvents?.EmitVehicleImpact(ep, speed);
            }
            return Mathf.Min(totalLoss, 0.5f);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            if (_plowedCooldowns.Count > 0)
            {
                var expired = new List<EnemyRig>();
                var keys = new List<EnemyRig>(_plowedCooldowns.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    EnemyRig e = keys[i];
                    float rem = _plowedCooldowns[e] - dt;
                    if (rem <= 0f || !GodotObject.IsInstanceValid(e)) expired.Add(e);
                    else _plowedCooldowns[e] = rem;
                }
                for (int i = 0; i < expired.Count; i++)
                    _plowedCooldowns.Remove(expired[i]);
            }

            for (int i = _goingThrough.Count - 1; i >= 0; i--)
            {
                (VehicleBikeRig bike, EnemyRig enemy) = _goingThrough[i];
                bool gone = !GodotObject.IsInstanceValid(bike) || !GodotObject.IsInstanceValid(enemy);
                if (!gone && !enemy.IsDead)
                {
                    Vector3 apart = enemy.GlobalPosition - bike.GlobalPosition;
                    if (new Vector2(apart.X, apart.Z).LengthSquared() <= PlowClear * PlowClear) continue;
                    bike.RemoveCollisionExceptionWith(enemy);
                    enemy.RemoveCollisionExceptionWith(bike);
                }
                _goingThrough.RemoveAt(i);
            }

            bool nightOrIndoor = Atmosphere != null && (Atmosphere.Night > 0.28f || Atmosphere.Indoor);
            for (int i = 0; i < _bikes.Count; i++)
            {
                if (_bikes[i] != null)
                    _bikes[i].IsNightOrIndoor = nightOrIndoor;
            }

            foreach (VehicleRider r in _riders)
            {
                if (r.DismountPending && r.IsFlyingPlane && _plane.IsGrounded && _plane.AirSpeed < 3.5f)
                    DismountPlane(r, force: true);
            }
        }

        /// <summary>The same two safety nets as on foot, for whatever is ridden or flown: the world's edge and the ground underneath.</summary>
        public override void _PhysicsProcess(double delta)
        {
            foreach (VehicleRider r in _riders) KeepInTheWorld(r, (float)delta);
        }

        private void KeepInTheWorld(VehicleRider rider, float dt)
        {
            if (rider.EdgeWarnLeft > 0f) rider.EdgeWarnLeft -= dt;
            CharacterBody3D ride = rider.Vehicle;
            if (ride == null) return;

            Vector3 p = ride.GlobalPosition;
            float r = Mathf.Sqrt(p.X * p.X + p.Z * p.Z);
            if (r >= DesertWorld.WorldRadius)
            {
                float k = (DesertWorld.WorldRadius - 100f) / r;
                float x = p.X * k, z = p.Z * k;
                float above = Mathf.Max(0.5f, p.Y - GetGroundY(p.X, p.Z));
                ride.GlobalPosition = new Vector3(x, GetGroundY(x, z) + above, z);
                ride.Rotation = new Vector3(0f, Mathf.Atan2(x, z), 0f);   // nose towards home
                ride.Velocity = Vector3.Zero;
                rider.BoundaryNotice?.Invoke("IL DESERTO FINISCE QUI", Edition.T("L'orizzonte si chiude: torna verso la cattedrale."));
                return;
            }
            if (r >= DesertWorld.WorldRadius - 500f && rider.EdgeWarnLeft <= 0f)
            {
                rider.EdgeWarnLeft = 30f;
                rider.BoundaryNotice?.Invoke("", "Più avanti il deserto finisce.");
            }

            float ground = GetGroundY(p.X, p.Z);
            if (p.Y < ground - 6f && !DesertSiteManager.InCatacomb(p))
            {
                ride.GlobalPosition = new Vector3(p.X, ground + 1.5f, p.Z);
                ride.Velocity = new Vector3(ride.Velocity.X * 0.5f, 0f, ride.Velocity.Z * 0.5f);
            }
        }

        private float GetGroundY(float x, float z) =>
            WorldServices != null ? WorldServices.GetGroundHeight(x, z) : DesertWorld.Height(x, z);
    }
}
