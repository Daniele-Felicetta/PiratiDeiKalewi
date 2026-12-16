using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;
using Production.Economy;

namespace DesertPrototype
{
    public enum IslandPostKind
    {
        Hire,
        Halt,
        Rope,
        LiftConsole,
        LiftCall,
        LiftBell,
        SlideLever,
        Recall
    }

    /// <summary>
    /// Complete Flying Island controller implementing DesertIsland, DesertIslandGen, DesertIslandYard,
    /// DesertIslandLift, and DesertIslandSlide:
    /// - Moving island carrier frame (CarryBy delta for players/bikes, WithHubAtOrigin)
    /// - Sculpted rock, hanging lanterns, stone jetty, 12 cleats &amp; fairleads, swaying climbing rope (IRopeHost)
    /// - 12 Haulers using Models/Haulers/{anziano,robusto,giovane}.fbx with hiring costs via IDesertWorldServices,
    ///   animated stride/heave/ease/sit/lantern poses, and curved taut/slack ropes
    /// - IslandPost interactables (Hire bell+board+ledger, Halt lever, Rope, LiftConsole x2, LiftCall, LiftBell, SlideLever, Recall bell)
    /// - 10-bay Hangar + name boards + runway + windsock + LimitAtEdge brake + Sanctuary checks.
    /// </summary>
    public partial class DesertIslandSystem : Node3D, IRopeHost
    {
        private const int RopeRenderSegments = 22;
        private const int HaulerRopeSegments = 12;
        private static readonly string[] HaulerFbxPaths =
        {
            "res://assets/Models/Haulers/anziano.fbx",
            "res://assets/Models/Haulers/robusto.fbx",
            "res://assets/Models/Haulers/giovane.fbx"
        };
        private static readonly int[] HaulerLooks = { 1, 2, 0, 2, 1, 0, 2, 0, 1, 0, 1, 2 };

        public static readonly Vector3 HirePosition = new(11.5f, 0f, -27f);
        public static readonly Vector3 HaltPosition = new(24.5f, 0f, -27f);
        public static readonly Vector3 RecallPosition = new(48.6f, 0f, 6.4f);

        private sealed class HaulerRuntime
        {
            public int Index;
            public int Look;
            public Node3D Root;
            public Node3D Visual;
            public HumanPose Pose;
            public Node3D Lantern;
            public OmniLight3D Flame;
            public readonly List<MeshInstance3D> RopeSegments = new(HaulerRopeSegments);
            public Vector3 WorldPos;
            public Vector3 LastPos;
            public Vector3 Vel;
            public float YawRad = Mathf.Pi;
            public float StridePhase;
            public float ArriveRemaining;
            public float Ease;
            public float Sit;
            public float StillTime;
            public float SettleDelay;
            public float SitAfter;
            public bool Sitter;
            public bool WasStill;
            public int Stops;
            public float HeaveLag;
        }

        public int HaulersHired => _haulers.Count;
        public bool Halted { get; private set; }
        public float Path => _path;
        public float SpeedMps => _speed;
        public Vector3 Delta => _delta;
        public bool IsLiftDown => _lift != null && _lift.State != DesertLift.State.Docked;
        public bool IsSlideOut => _slide != null && _slide.IsActive;
        public bool HoldIsland => (_lift != null && _lift.HoldsIsland) || (_slide != null && _slide.IsActive);
        public DesertIslandLift Lift => _lift;
        public DesertIslandSlide Slide => _slide;

        // World/controller services (wired by M7 Bootstrap, safe defaults before wiring)
        public IDesertWorldServices WorldServices { get; set; }
        public Ledger ResourceBank { get; set; }
        public DesertMotionEvents MotionEvents { get; set; }
        public Func<IReadOnlyList<Node3D>> GetPlayers { get; set; }
        public Func<IReadOnlyList<VehicleBikeRig>> GetBikes { get; set; }
        public Func<PlaneRig> GetPlane { get; set; }
        public Action<string> OnNotice { get; set; }
        public Func<string> OnRecallVehicles { get; set; }

        // IRopeHost implementation
        public float RopeLength => _ropeLength;
        public float RopeLowestHands => Mathf.Max(0.6f, _ropeLength - (HandsAboveFeet - 0.12f));
        public float RopeDeckHands => DesertIsland.RopeTopHeight - HandsAboveFeet - DesertIsland.DeckY;
        public float HandsAboveFeet => 1.85f;
        public Vector3 LandingWorldPos => WorldOf(new Vector3(DesertIsland.RopeX, DesertIsland.DeckY + 0.05f, DesertIsland.LandingZ));

        private int _seed;
        private float _clock;
        private float _path;
        private float _speed;
        private Vector3 _delta;
        private float _ropeLength = 175f;
        private float _bellSwing;
        private float _haltLeverAngleDeg = 38f;
        private float _boardTimer;
        private float _heaveTimer = -10f;

        private Material _woodMat;
        private Node3D _haulersRoot;
        private Node3D _bellPivot;
        private Node3D _haltLeverPivot;
        private Label3D _hireBoardLabel;
        private Node3D _ropeRoot;
        private Node3D _ropeFootNode;
        private readonly List<MeshInstance3D> _ropeSegments = new(RopeRenderSegments);
        private readonly List<OmniLight3D> _nightLanterns = new();
        private readonly List<OmniLight3D> _hangarLamps = new();
        private readonly List<Label3D> _hangarBoardLabels = new();
        private readonly List<HaulerRuntime> _haulers = new();
        private readonly List<Site> _avoidScratch = new(16);

        public Func<DesertSkyIslandSystem> GetSkyIslands { get; set; }
        public IReadOnlyList<IslandCannonNode> Cannons => _cannons;
        private readonly List<IslandCannonNode> _cannons = new();
        private DesertIslandLift _lift;
        private DesertIslandSlide _slide;

        public Vector3 WorldOf(Vector3 islandLocal) =>
            GlobalPosition + new Vector3(islandLocal.X, DesertIsland.FloorY + islandLocal.Y, islandLocal.Z);

        public Vector3 LocalOf(Vector3 worldPos) =>
            worldPos - GlobalPosition - new Vector3(0f, DesertIsland.FloorY, 0f);

        public bool IsOnDeck(Vector3 worldPos) => Carries(worldPos) && LocalOf(worldPos).Y > DesertIsland.DeckY - 1.5f;

        public bool Carries(Vector3 worldPos)
        {
            Vector3 l = LocalOf(worldPos);
            return DesertIsland.Carries(l.X, l.Y, l.Z) || (_lift != null && _lift.OnDeck(worldPos, 0.35f));
        }

        public bool InSanctuary(Vector3 worldPos)
        {
            Vector3 l = LocalOf(worldPos);
            return DesertIsland.Sanctuary(l.X, l.Y, l.Z);
        }

        public Node3D CarrierAt(Vector3 worldPos)
        {
            if (_lift != null && _lift.OnDeck(worldPos, 0.35f)) return _lift.PlatformBody;
            return Carries(worldPos) ? this : null;
        }

        public float FlightCeiling(Vector3 worldPos, float sandY, bool grounded)
        {
            Vector3 l = LocalOf(worldPos);
            float fromMid = new Vector2(l.X - DesertIsland.PlateauCentreX, l.Z - DesertIsland.PlateauCentreZ).Length();
            return DesertFlight.CeilingAt(sandY, DesertIsland.FloorY + DesertIsland.DeckY, fromMid, grounded);
        }

        public bool InFlightReach(Vector3 worldPos)
        {
            Vector3 l = LocalOf(worldPos);
            float fromMid = new Vector2(l.X - DesertIsland.PlateauCentreX, l.Z - DesertIsland.PlateauCentreZ).Length();
            return fromMid <= DesertFlight.IslandReach;
        }

        public Vector3 RideEdgeLimited(Vector3 worldPos, Vector3 velocity, float topSpeed, float dt, bool goesOff = false)
        {
            if (_lift != null && _lift.OnDeck(worldPos, 0.15f, 2.4f))
                return _lift.LimitBikeVelocityOnDeck(worldPos, velocity, topSpeed, dt);

            if (_slide != null && _slide.State == IslandSlideState.Out)
                velocity = _slide.LimitBikeVelocity(worldPos, velocity, dt);

            Vector3 l = LocalOf(worldPos);
            if (!DesertIsland.Carries(l.X, l.Y, l.Z)) return velocity;
            // headed for the lift it is braked at any speed, or it comes onto the deck too fast to stop before the far gate
            if (goesOff && !(_lift != null && _lift.WestOpen && DesertLift.HeadsForDock(l.X, l.Z, velocity.X, velocity.Z, _lift.RailZ)))
                return velocity;

            float vx = velocity.X;
            float vz = velocity.Z;
            DesertIslandYard.LimitAtEdge(l.X, l.Z, ref vx, ref vz, topSpeed, dt, EdgeOpenAt);
            return new Vector3(vx, velocity.Y, vz);
        }

        /// <summary>Whether a rider going this way has the rim of the island close ahead: for the hint that says what happens there.</summary>
        public bool RimAhead(Vector3 worldPos, Vector3 velocity, float within)
        {
            Vector3 l = LocalOf(worldPos);
            return DesertIsland.Carries(l.X, l.Y, l.Z) && DesertIslandYard.RimAhead(l.X, l.Z, velocity.X, velocity.Z, within);
        }

        private bool EdgeOpenAt(float localX, float localZ)
        {
            bool liftOpen = _lift != null && _lift.WestOpen && DesertLift.DockOpen(localX, localZ, _lift.RailZ);
            bool slideOpen = _slide != null && _slide.SlideOpenAtLocal(localX, localZ);
            return liftOpen || slideOpen;
        }

        /// <summary>
        /// Temporarily places a docked hub node at world origin (0, 0, 0) for plan-coordinate placement,
        /// restoring it onto the moving island frame upon Dispose().
        /// </summary>
        public HubOriginScope WithHubAtOrigin(Node3D hubRoot) => new(this, hubRoot);

        public readonly struct HubOriginScope : IDisposable
        {
            private readonly DesertIslandSystem _island;
            private readonly Node3D _hub;
            private readonly Vector3 _savedPos;

            public HubOriginScope(DesertIslandSystem island, Node3D hub)
            {
                _island = island;
                _hub = hub;
                _savedPos = hub != null ? hub.Position : Vector3.Zero;
                if (_hub != null && _island != null && _hub.GetParent() == _island)
                {
                    _island.RemoveChild(_hub);
                    _island.GetParent()?.AddChild(_hub);
                    _hub.Position = new Vector3(0f, DesertIsland.FloorY, 0f);
                }
            }

            public void Dispose()
            {
                if (_hub == null || _island == null) return;
                if (_hub.GetParent() != _island)
                {
                    _hub.GetParent()?.RemoveChild(_hub);
                    _island.AddChild(_hub);
                }
                _hub.Position = _savedPos;
            }
        }

        public void Build(int seed, Material islandMat, Material wallMat, Material floorMat, Material ceilMat, Material woodMat)
        {
            _seed = seed;
            _woodMat = woodMat;

            // 1. The rock and its torn rim (DesertIslandSystem.Rock.cs)
            BuildRock(seed, islandMat);

            // 2. Roots and chained lanterns under the rock, loose rocks beside it, sand pouring off its edge
            BuildUnder(seed);
            BuildLooseRocks(seed);
            BuildSandFalls(seed);
            BuildDeckThings(seed);

            // 3. Stone Jetty, Davit Pulley & 12 Mooring Cleats
            BuildJetty();

            // 4. Cathedral Sanctuary Hall + Real FBX Furniture
            BuildCathedralDressing();

            // 5. 10-Bay Hangar + Name Boards + Runway + Recall Bell
            BuildHangarAndRunway();
            BuildRecallBell();

            // 6. Hire Bell + Board + Ledger & Halt Lever
            BuildHireAndHaltPosts();
            if (PryingEyes.Edition.Pirate) BuildDeckCannons();

            // 7. Physical Lift & Slide Subsystems
            _lift = new DesertIslandLift { Name = "IslandLift" };
            AddChild(_lift);
            _lift.Initialize(
                () => _path,
                () => _speed,
                () => _slide != null && _slide.IsActive,
                WorldOf,
                GetGroundY,
                WorldServices,
                EmitNotice,
                GetPlayers,
                GetBikes,
                GetPlane);

            _slide = new DesertIslandSlide { Name = "IslandSlide" };
            AddChild(_slide);
            _slide.Initialize(
                () => _lift != null && (_lift.Asked || _lift.State != DesertLift.State.Docked || _lift.RailBusy),
                () => _speed,
                WorldOf,
                GetGroundY,
                WorldServices,
                EmitNotice,
                GetPlayers,
                GetBikes);

            // 8. Swaying Hanging Climbing Rope
            BuildClimbingRope();

            // 9. Haulers Root (in world space sibling so haulers walk on terrain cleanly)
            _haulersRoot = new Node3D { Name = "IslandHaulers" };
            AddChild(_haulersRoot);

            if (MotionEvents != null)
                MotionEvents.IslandCarrierNode = this;
        }

        private void BuildDeckCannons()
        {
            _cannons.Clear();
            float y = DesertIsland.FloorY + DesertIsland.DeckY;
            (float x, float z, float yaw)[] mounts =
            {
                (DesertIsland.PlateauX0 + 4.5f, 12f, Mathf.Pi * 0.5f),
                (DesertIsland.PlateauX0 + 4.5f, 44f, Mathf.Pi * 0.5f),
                (DesertIsland.PlateauX1 - 4.5f, 12f, -Mathf.Pi * 0.5f),
                (DesertIsland.PlateauX1 - 4.5f, 44f, -Mathf.Pi * 0.5f)
            };
            for (int i = 0; i < mounts.Length; i++)
            {
                var c = new IslandCannonNode
                {
                    Name = $"IslandCannon_{i}",
                    Position = new Vector3(mounts[i].x, y, mounts[i].z),
                    Rotation = new Vector3(0f, mounts[i].yaw, 0f),
                    GetSkyIslands = () => GetSkyIslands?.Invoke(),
                    OnPlaySound = (id, pos, vol, pitch) => GetAudio?.Invoke()?.PlayEvent(id, pos, vol, pitch),
                    OnNotice = EmitNotice
                };
                AddChild(c);
                _cannons.Add(c);
            }
        }

        private float GetGroundY(float x, float z) =>
            WorldServices != null ? WorldServices.GetGroundHeight(x, z) : DesertWorld.Height(x, z);

        private void EmitNotice(string msg)
        {
            if (!string.IsNullOrEmpty(msg))
                OnNotice?.Invoke(msg);
        }

        /// <summary>What the island adds around the cathedral. The building itself is DesertCathedralWorks',
        /// from HubPlan: a second, simplified one used to stand on the same spot, roofing the ruined nave. The braziers
        /// by the gate are DesertCathedralWorks' too.</summary>
        private void BuildCathedralDressing()
        {
            PlaceProp("res://assets/Models/Chiesa/chi_candelabro.fbx", new Vector3(14f, DesertIsland.FloorY, 43f));
            PlaceProp("res://assets/Models/Chiesa/chi_candelabro.fbx", new Vector3(22f, DesertIsland.FloorY, 43f));
        }

        private StaticBody3D _hangar;
        private int _hangarRows = 1;

        /// <summary>One row of bays per player (split screen); the hangar is built again around them.</summary>
        public void SetHangarRows(int rows)
        {
            rows = Math.Clamp(rows, 1, DesertIslandYard.MaxRows);
            if (rows == _hangarRows) return;
            _hangarRows = rows;
            if (_hangar == null) return;   // not built yet: it will be, with these rows
            foreach (OmniLight3D lamp in _hangarLamps)
            {
                RemoveChild(lamp);
                lamp.QueueFree();
            }
            _hangarLamps.Clear();
            RemoveChild(_hangar);
            _hangar.QueueFree();
            BuildHangar();
        }

        private static Material _ropeLook;

        /// <summary>The look of the islands' ropes (Unity's IslandRope.shader): its own colour, twisted strands, darker at night.</summary>
        internal static Material RopeLook()
        {
            if (_ropeLook != null) return _ropeLook;
            Shader shader = AssetLoader.LoadShaderOrNull("res://Shaders/island_rope.gdshader");
            if (shader == null) return _ropeLook = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.42f, 0.26f), Roughness = 0.95f };
            var rope = new ShaderMaterial { Shader = shader };
            rope.SetShaderParameter("_Color", new Color(0.46f, 0.38f, 0.27f));
            ProceduralMaterials.RegisterAtmosphereMaterial(rope, AtmosphereMaterialRole.Prop);
            return _ropeLook = rope;
        }

        private void BuildClimbingRope()
        {
            Material ropeMat = RopeLook();
            var ironMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.18f, 0.20f), Metallic = 0.65f, Roughness = 0.45f };
            var brassMat = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.46f, 0.18f), Metallic = 0.75f, Roughness = 0.38f };

            _ropeRoot = new Node3D { Name = "ClimbingRope" };
            AddChild(_ropeRoot);

            for (int i = 0; i < RopeRenderSegments; i++)
            {
                var seg = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 1f, RadialSegments = 8 },
                    MaterialOverride = ropeMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _ropeRoot.AddChild(seg);
                _ropeSegments.Add(seg);
            }

            // Rope foot weight, lantern, and LiftBell cross-bar handle
            _ropeFootNode = new Node3D { Name = "RopeFootAndBell" };
            var lantern = new IslandMesh();
            lantern.Lantern(new Vector3(0f, -0.2f, 0f), 0.28f, 0.42f, new Color(0.16f, 0.16f, 0.17f), new Color(1f, 0.78f, 0.38f));
            _ropeFootNode.AddChild(new MeshInstance3D
            {
                Name = "Lantern", Position = new Vector3(0f, -IslandMesh.Lift, 0f),
                Mesh = lantern.ToMesh(ProceduralMaterials.CreateProp(fixedBrightness: true, fogMul: IslandFogMul, windSway: false))
            });
            _ropeFootNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.0f, 0.09f, 0.09f) }, MaterialOverride = ironMat, Position = new Vector3(0f, 1.7f, 0f) });
            _ropeFootNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.015f, BottomRadius = 0.015f, Height = 0.85f, RadialSegments = 6 }, MaterialOverride = ironMat, Position = new Vector3(-1.9f, 1.24f, 0f) });
            _ropeFootNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.34f, 0.10f, 0.10f) }, MaterialOverride = brassMat, Position = new Vector3(-1.9f, 0.72f, 0f) });
            _ropeRoot.AddChild(_ropeFootNode);

            UpdateClimbingRope(0f);
        }

        public Vector3 RopeTopWorld => WorldOf(new Vector3(DesertIsland.RopeX, DesertIsland.RopeTopHeight, DesertIsland.RopeZ));

        public Vector3 RopePointAt(float depth)
        {
            float d = Mathf.Clamp(depth, 0f, _ropeLength);
            DesertIsland.RopeSway(_ropeLength > 0.1f ? d / _ropeLength : 0f, _clock, _speed, out float dx, out float dz);
            Vector3 top = RopeTopWorld;
            return new Vector3(top.X + dx, top.Y - d, top.Z + dz);
        }

        public bool TryAimRope(Vector3 origin, Vector3 dir, float range, out float depth, out Vector3 point)
        {
            depth = Mathf.Clamp(RopeTopWorld.Y - origin.Y, 0.6f, Mathf.Max(0.6f, _ropeLength - 0.2f));
            Vector2 flat = new(dir.X, dir.Z);
            if (flat.LengthSquared() >= 1e-4f)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 r = RopePointAt(depth);
                    float t = Mathf.Clamp((new Vector2(r.X - origin.X, r.Z - origin.Z)).Dot(flat) / flat.LengthSquared(), 0f, range);
                    depth = Mathf.Clamp(RopeTopWorld.Y - (origin.Y + dir.Y * t), 0.6f, Mathf.Max(0.6f, _ropeLength - 0.2f));
                }
            }
            point = RopePointAt(depth);
            Vector3 to = point - origin;
            float ahead = to.Dot(dir);
            if (ahead <= 0f || to.Length() > range) return false;
            return (to - dir * ahead).Length() <= Mathf.Max(0.55f, to.Length() * 0.028f);
        }

        public void RefreshHangarNames(IReadOnlyList<string> ownedBikeNames)
        {
            for (int k = 0; k < _hangarBoardLabels.Count; k++)
            {
                Label3D lbl = _hangarBoardLabels[k];
                if (lbl == null) continue;
                bool has = ownedBikeNames != null && k < ownedBikeNames.Count;
                lbl.Text = has ? ownedBikeNames[k].ToUpperInvariant() : "libera";
                lbl.Modulate = has ? SignGold : new Color(SignGold, 0.22f);
                FitNameBoard(lbl);
            }
        }

        public static string RareResourceId(int rareKind) =>
            rareKind == 0 ? Risorse.Brace : rareKind == 1 ? Risorse.Cuori : Risorse.Sangue;

        /// <summary>The objective's second line for someone aboard (Unity's).</summary>
        public string ObjectiveText()
        {
            if (HaulersHired == 0)
            {
                DesertIsland.HireCost next = DesertIsland.Cost(0);
                return $"Isola ferma · campana al molo (a sud): assolda un uomo, {next.points} punti + {Risorse.Testo(MaterialsFor(next))}";
            }
            string crew = HaulersHired == 1 ? "1 uomo alle corde" : $"{HaulersHired} uomini alle corde";
            string go = Halted ? "frenata" : _speed < 0.05f ? "parte" : _speed.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " m/s";
            string bell = HaulersHired >= DesertIsland.MaxMen ? "" : "  ·  campana: un altro uomo";
            return $"{crew} · {go} · {_path:F0} m percorsi{bell}  ·  leva: {(Halted ? "riparte" : "ferma")}";
        }

        public static Bundle MaterialsFor(DesertIsland.HireCost cost) =>
            Bundle.Of((Risorse.Legno, cost.wood), (Risorse.Acciaio, cost.iron), (RareResourceId(cost.rareKind), cost.rare));

        public string TryHireWithCost(out string reason)
        {
            reason = null;
            if (HaulersHired >= DesertIsland.MaxMen)
            {
                reason = "Alle corde non c'è più posto (12/12).";
                return reason;
            }

            if (WorldServices != null)
            {
                DesertIsland.HireCost cost = DesertIsland.Cost(HaulersHired);
                Bundle matBundle = MaterialsFor(cost);
                if (WorldServices.RunPoints < cost.points)
                {
                    reason = $"Servono {cost.points} punti (ne hai {WorldServices.RunPoints}).";
                    return reason;
                }
                if (ResourceBank != null && !ResourceBank.Has(matBundle))
                {
                    reason = $"Mancano {Risorse.Testo(ResourceBank.Missing(matBundle))}.";
                    return reason;
                }
                if (!WorldServices.TrySpendPoints(cost.points))
                {
                    reason = $"Servono {cost.points} punti.";
                    return reason;
                }
                ResourceBank?.TryPay(matBundle);
            }

            return AddHauler(withArrivalRun: true);
        }

        /// <summary>Backwards-compatible public method called by DesertBootstrap.cs (key U).</summary>
        public string HireNextHauler() => AddHauler(withArrivalRun: true);

        public string AddHauler(bool withArrivalRun = false)
        {
            if (HaulersHired >= DesertIsland.MaxMen) return "All 12 Island Haulers already hired";
            int k = HaulersHired;
            int look = HaulerLooks[k % HaulerLooks.Length];

            var root = new Node3D { Name = $"Hauler_{k + 1}" };
            var vis = AssetLoader.InstantiateOrFallback(HaulerFbxPaths[look], () => new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = 0.35f, Height = 1.75f },
                Position = new Vector3(0f, 0.88f, 0f)
            }, _woodMat);
            vis.Scale = Handedness.Mirror;
            root.AddChild(vis);
            HumanPose pose = HumanPose.For(vis);
            if (pose != null) pose.Hauling = true;
            pose?.Step(0f, false, 0f);

            var lanternMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.72f, 0.30f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.66f, 0.28f),
                EmissionEnergyMultiplier = 2.0f
            };
            var lantern = new Node3D { Name = "Lantern", Position = new Vector3(-0.22f, 0.66f, -0.12f), Visible = false };
            lantern.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.22f, 0.14f) }, MaterialOverride = lanternMat });
            var flame = new OmniLight3D { LightColor = new Color(1f, 0.66f, 0.32f), LightEnergy = 2.6f, OmniRange = 6.5f, OmniAttenuation = 2f };
            lantern.AddChild(flame);
            root.AddChild(lantern);
            _haulersRoot.AddChild(root);
            if (PryingEyes.Edition.Pirate) DesertEnemyLooks.DressHauler(vis, look, k);

            Material ropeMat = RopeLook();
            var h = new HaulerRuntime
            {
                Index = k,
                Look = look,
                Root = root,
                Visual = vis,
                Pose = pose,
                Lantern = lantern,
                Flame = flame,
                StridePhase = (k * 0.37f) % 1f,
                ArriveRemaining = withArrivalRun ? 34f : 0f,
                HeaveLag = (k % 5) * 0.03f,
                Sitter = (k % 5) < 2,
                SettleDelay = 0.8f + (k % 4) * 0.45f,
                SitAfter = 8f + (k % 5) * 2.2f
            };

            for (int i = 0; i < HaulerRopeSegments; i++)
            {
                var seg = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 1f, RadialSegments = 6 },
                    MaterialOverride = ropeMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _haulersRoot.AddChild(seg);
                h.RopeSegments.Add(seg);
            }

            DesertIsland.ManAt(k, _path, out float mx, out float mz, generate: true);
            h.WorldPos = new Vector3(mx, GetGroundY(mx, mz), mz);
            h.LastPos = h.WorldPos;
            _haulers.Add(h);

            _bellSwing = 1f;
            _heaveTimer = 0f;
            PlaceHauler(h, 0f, first: true, night01: 0f);
            return $"Hired Island Hauler #{HaulersHired}/12 (Speed {DesertIsland.TargetSpeed(HaulersHired):0.1} m/s)";
        }

        public string SetHalted(bool halted)
        {
            if (HaulersHired <= 0) return "Non c'è nessuno da fermare: assolda un uomo alla campana.";
            Halted = halted;
            return Halted
                ? "Gli uomini si fermano: l'isola rallenta e resta dov'è."
                : "Gli uomini riprendono a tirare.";
        }

        public string TogglePhysicalLift()
        {
            if (_lift == null) return "";
            if (IsSlideOut) return "Cannot use Lift while Slide is deployed";
            return _lift.State == DesertLift.State.Grounded
                ? (_lift.RequestRaise() ?? "Island Lift ascending to deck...")
                : (_lift.RequestDescent() ?? "Island Lift descending to desert...");
        }

        public string TogglePhysicalSlide()
        {
            if (_slide == null) return "";
            if (IsLiftDown) return "Cannot deploy Slide while Lift is down";
            return _slide.State == IslandSlideState.Out
                ? (_slide.RequestRetract() ?? "Island Slide chute retracted")
                : (_slide.RequestDeploy() ?? "Island Slide chute deployed (east edge)");
        }

        public bool FindNearestInteractable(Vector3 eyePos, Vector3 lookDir, bool noRope, out IslandPostKind kind, out string prompt)
        {
            IslandPostKind bestKind = default;
            string bestPrompt = "";
            float bestDist = float.MaxValue;

            void Consider(IslandPostKind k, Vector3 worldPt, float radius, string pr)
            {
                if (noRope && k == IslandPostKind.Rope) return;
                float d = eyePos.DistanceTo(worldPt);
                if (d > radius || d >= bestDist) return;
                Vector3 to = (worldPt - eyePos).Normalized();
                if (to.Dot(lookDir.Normalized()) < 0.35f && d > 1.6f) return;
                bestDist = d;
                bestKind = k;
                bestPrompt = pr;
            }

            Consider(IslandPostKind.Hire, WorldOf(HirePosition + new Vector3(0f, 1.4f, 0.9f)), 3.8f,
                HaulersHired >= DesertIsland.MaxMen ? "TUTTI I 12 UOMINI ALLE CORDE" : $"SUONA LA CAMPANA: ASSOLDA UN UOMO ({HaulersHired} -> {HaulersHired + 1})");
            Consider(IslandPostKind.Halt, WorldOf(HaltPosition + new Vector3(0f, 1.4f, 0f)), 2.8f,
                HaulersHired <= 0 ? "FRENO DEGLI UOMINI (NESSUN UOMO)" : (Halted ? "LASCIA ANDARE GLI UOMINI" : "FERMA GLI UOMINI"));
            Consider(IslandPostKind.Recall, WorldOf(RecallPosition + new Vector3(0f, 1.2f, 0f)), 3.0f,
                "SUONA IL CAMPANELLO: RICHIAMA I MEZZI");

            if (_lift != null)
            {
                Vector3 liftOrigin = _lift.PlatformBody.GlobalPosition;
                Consider(IslandPostKind.LiftConsole, liftOrigin + DesertIslandLift.ConsoleWestLocalOffset, 3.4f, _lift.ConsolePrompt());
                Consider(IslandPostKind.LiftConsole, liftOrigin + DesertIslandLift.ConsoleEastLocalOffset, 3.4f, _lift.ConsolePrompt());
                Consider(IslandPostKind.LiftCall, WorldOf(DesertIslandLift.LiftCallLocal + new Vector3(0f, 1.3f, 0f)), 4.0f, _lift.CallPrompt());
                if (_ropeFootNode != null)
                    Consider(IslandPostKind.LiftBell, _ropeFootNode.GlobalPosition + new Vector3(-1.9f, 0.75f, 0f), 3.4f, _lift.BellPrompt());
            }

            if (_slide != null)
                Consider(IslandPostKind.SlideLever, WorldOf(DesertIslandSlide.SlideLeverLocal + new Vector3(0f, 1.5f, 0f)), 3.4f, _slide.LeverPrompt());

            if (!noRope && TryAimRope(eyePos, lookDir, DesertIsland.GrabReach, out _, out Vector3 ropePt))
            {
                bool onTop = IsOnDeck(eyePos);
                Consider(IslandPostKind.Rope, ropePt, DesertIsland.GrabReach,
                    onTop ? "AGGANCIATI ALLA CORDA E SCENDI" : "AGGANCIATI ALLA CORDA E SALI ALL'ISOLA");
            }

            kind = bestKind;
            prompt = bestPrompt;
            return bestDist < float.MaxValue;
        }

        public string UseInteractable(IslandPostKind kind, PlayerRig player = null)
        {
            switch (kind)
            {
                case IslandPostKind.Hire:
                    string res = TryHireWithCost(out _);
                    EmitNotice(res);
                    return res;
                case IslandPostKind.Halt:
                    string hRes = SetHalted(!Halted);
                    EmitNotice(hRes);
                    return hRes;
                case IslandPostKind.LiftConsole:
                    string lc = _lift?.ConsoleUse() ?? "";
                    EmitNotice(lc);
                    return lc;
                case IslandPostKind.LiftCall:
                    string lcall = _lift?.CallUse() ?? "";
                    EmitNotice(lcall);
                    return lcall;
                case IslandPostKind.LiftBell:
                    string lb = _lift?.RequestDescent() ?? "Tiri la maniglia: l'ascensore scende.";
                    EmitNotice(lb);
                    return lb;
                case IslandPostKind.SlideLever:
                    string sl = _slide?.LeverUse() ?? "";
                    EmitNotice(sl);
                    return sl;
                case IslandPostKind.Recall:
                    MotionEvents?.RequestIslandRecall();
                    string rc = OnRecallVehicles?.Invoke() ?? "Richiamo mezzi attivato.";
                    EmitNotice(rc);
                    return rc;
                case IslandPostKind.Rope:
                    if (player != null && TryAimRope(player.GlobalPosition + Vector3.Up * 1.4f, -player.GlobalTransform.Basis.Z, DesertIsland.GrabReach + 1.5f, out float depth, out _))
                    {
                        player.BeginRopeClimb(this, depth);
                        return "Agganciato alla corda dell'isola";
                    }
                    return "";
                default:
                    return "";
            }
        }

        public void Tick(float dt, float night01)
        {
            TickFloating(dt);
            dt = Mathf.Min(dt, 0.1f);
            _clock += dt;

            // Advance island along -Z (with Pirati dei Kalewi island trait HaulSpeedMult + dynamic DesertWind sail boost)
            Vector3 before = Position;
            float haulMult = PryingEyes.PirateTraits.Of(Facades.FacadeKit.SailKind).HaulSpeedMult;
            DesertIsland.Advance(ref _path, ref _speed, HaulersHired, Halted, dt * haulMult, HoldIsland);
            if (!Halted && HaulersHired > 0 && !HoldIsland && PryingEyes.Edition.Pirate)
            {
                DesertWind.Sample(_seed, _clock * 0.02f, 0f, out float wYaw, out float wStr);
                float windPush = MathF.Max(0f, DesertWind.SailBoost(0f, wYaw, wStr) * 0.45f);
                _path = MathF.Min(DesertIsland.MaxPath, _path + windPush * dt);
            }
            Position = new Vector3(DesertIsland.OffsetX, 0f, DesertIsland.OffsetZ(_path));
            _delta = Position - before;

            if (_delta.LengthSquared() > 1e-8f)
                CarryIslandEntities(_delta);

            // Subsystems
            _lift?.Tick(dt, night01);
            _slide?.Tick(dt);
            UpdateClimbingRope(dt);
            TickHaulers(dt, night01);
            TickPostsAndLights(dt, night01);
            TickSound(dt);
        }

        private void CarryIslandEntities(Vector3 delta)
        {
            IReadOnlyList<Node3D> players = GetPlayers?.Invoke();
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    // the parked lift's deck is part of the island too (Carries): whoever stands on it goes along
                    if (players[i] is PlayerRig pr && pr.IsPlayerActive && !pr.IsClimbing && Carries(pr.GlobalPosition - delta))
                        pr.CarryBy(delta);
                }
            }

            IReadOnlyList<VehicleBikeRig> bikes = GetBikes?.Invoke();
            if (bikes != null)
            {
                for (int i = 0; i < bikes.Count; i++)
                {
                    VehicleBikeRig b = bikes[i];
                    if (b == null || b.IsCoasting) continue;
                    if (Carries(b.GlobalPosition - delta))
                    {
                        if (b.IsMounted && b.IsOnFloor()) b.GlobalPosition += delta;
                        else if (!b.IsMounted) b.CarryBy(delta);
                    }
                }
            }

            PlaneRig plane = GetPlane?.Invoke();
            if (plane != null && (!plane.IsPiloted || plane.IsGrounded) && Carries(plane.GlobalPosition - delta))
                plane.CarryBy(delta);
        }

        private void UpdateClimbingRope(float dt)
        {
            float gx = GlobalPosition.X + DesertIsland.RopeX;
            float gz = GlobalPosition.Z + DesertIsland.RopeZ;
            float groundY = DesertIsland.RopeGround(gx, gz);
            _ropeLength = Mathf.MoveToward(_ropeLength, DesertIsland.RopeLength(groundY), 18f * dt);

            for (int i = 0; i < _ropeSegments.Count; i++)
            {
                float d0 = _ropeLength * i / RopeRenderSegments;
                float d1 = _ropeLength * (i + 1) / RopeRenderSegments;
                Vector3 a = RopePointAt(d0);
                Vector3 b = RopePointAt(d1);
                LayRope(_ropeSegments[i], a, b, 0.06f);
            }

            if (_ropeFootNode != null)
                _ropeFootNode.GlobalPosition = RopePointAt(_ropeLength);
        }

        /// <summary>Lays a one-metre cylinder of radius 'radius' from a to b, drawn as wide as the eye can still make out
        /// (Unity's RopeWidthFor: 0.32 % of the distance to the nearest eye, 5 cm to 1.1 m, times 'far').</summary>
        private void LayRope(MeshInstance3D seg, Vector3 a, Vector3 b, float radius, float far = 1f)
        {
            float len = Mathf.Max(0.001f, a.DistanceTo(b));
            Vector3 mid = (a + b) * 0.5f, dir = (b - a) / len;
            float width = Mathf.Max(0.05f, Mathf.Clamp(EyeDistance(mid) * 0.0032f, 0.05f, 1.1f) * far);
            Vector3 axis = Vector3.Up.Cross(dir);
            Basis turn = axis.LengthSquared() > 1e-6f
                ? new Basis(axis.Normalized(), Mathf.Acos(Mathf.Clamp(Vector3.Up.Dot(dir), -1f, 1f)))
                : Basis.Identity;
            float thick = width / (2f * radius);
            // the length belongs to the basis: setting Scale and then Basis threw it away, and the rope drew as dashes
            seg.GlobalTransform = new Transform3D(turn * Basis.FromScale(new Vector3(thick, len, thick)), mid);
        }

        /// <summary>How far the nearest eye is: the camera's, or with several players the nearest of their heads.</summary>
        private float EyeDistance(Vector3 p)
        {
            IReadOnlyList<Node3D> players = GetPlayers?.Invoke();
            Camera3D cam = GetViewport()?.GetCamera3D();
            if (cam != null && (players == null || players.Count < 2)) return cam.GlobalPosition.DistanceTo(p);
            float best = float.MaxValue;
            if (players != null)
                foreach (Node3D player in players) best = Mathf.Min(best, (player.GlobalPosition + Vector3.Up * 1.6f).DistanceTo(p));
            return best;
        }

        private void TickHaulers(float dt, float night01)
        {
            if (_haulers.Count == 0) return;
            if (_heaveTimer >= 0f)
            {
                _heaveTimer += dt;
                if (_heaveTimer > 1.8f) _heaveTimer = -10f;
            }
            for (int i = 0; i < _haulers.Count; i++)
                PlaceHauler(_haulers[i], dt, first: false, night01);
        }

        private void PlaceHauler(HaulerRuntime h, float dt, bool first, float night01)
        {
            float hx;
            float hz;
            // Local world man position round sites
            hz = DesertIsland.PlateauZ0 - DesertIsland.Ahead(h.Index) + DesertIsland.OffsetZ(_path);
            float mid = (DesertIsland.BandX0 + DesertIsland.BandX1) * 0.5f;
            float reach = DesertIsland.AvoidReach + (DesertIsland.BandX1 - DesertIsland.BandX0) * 0.5f + 60f;
            DesertWorld.SitesNearKnown(mid, hz, reach, _avoidScratch);
            hx = DesertIsland.AnchorX(h.Index) + DesertIsland.OffsetX + DesertIsland.Shift(hz, _avoidScratch);

            Vector3 tie = WorldOf(new Vector3(DesertIsland.AnchorX(h.Index), DesertIsland.AnchorHeight, DesertIsland.AnchorZ));
            Vector3 roller = WorldOf(new Vector3(DesertIsland.AnchorX(h.Index), 0.98f, DesertIsland.PlateauZ0 + 0.02f));

            if (h.ArriveRemaining > 0f && dt > 0f)
                h.ArriveRemaining = Mathf.Max(0f, h.ArriveRemaining - Mathf.Lerp(1.4f, 5.2f, h.ArriveRemaining / 9f) * dt);

            if (h.ArriveRemaining > 0f)
            {
                Vector2 back = new Vector2(tie.X - hx, tie.Z - hz).Normalized();
                hx += back.X * h.ArriveRemaining;
                hz += back.Y * h.ArriveRemaining;
            }

            Vector3 p = h.WorldPos;
            p.Z = hz;
            p.X = first || dt <= 0f ? hx : Mathf.MoveToward(p.X, hx, 7f * dt);
            p.Y = GetGroundY(p.X, p.Z);

            if (!first && dt > 0f)
            {
                Vector3 v = (p - h.LastPos) / dt;
                if (v.Length() > 25f) v = Vector3.Zero;
                v.Y = 0f;
                h.Vel = h.Vel.Lerp(v, 1f - Mathf.Exp(-6f * dt));
            }
            h.LastPos = p;
            h.WorldPos = p;

            float sp = new Vector2(h.Vel.X, h.Vel.Z).Length();
            bool moving = sp > 0.25f;

            // Halted / slack / sit state machine
            bool still = Halted && sp < 0.2f && h.ArriveRemaining <= 0f;
            if (still && !h.WasStill)
            {
                h.StillTime = 0f;
                h.Stops++;
            }
            h.WasStill = still;
            h.StillTime = still ? h.StillTime + dt : 0f;
            bool easy = still && h.StillTime > h.SettleDelay;
            float sitGoal = easy && h.Sitter && h.StillTime > h.SitAfter ? 1f : 0f;
            h.Sit = Mathf.MoveToward(h.Sit, sitGoal, dt * (sitGoal > h.Sit ? 0.75f : 1.1f));
            h.Ease = Mathf.MoveToward(h.Ease, (easy || h.Sit > 0.15f) ? 1f : 0f, dt * (easy ? 0.8f : 1.5f));

            float pullYaw = Mathf.Atan2(-(p.X - tie.X), -(p.Z - tie.Z));
            if (DesertWorld.LakeAt(p.X, p.Z, out DesertLake haulerLake, out _))
                p.Y = Mathf.Max(p.Y, haulerLake.Surface - 1f);
            h.YawRad = first ? pullYaw : Mathf.LerpAngle(h.YawRad, pullYaw, 1f - Mathf.Exp(-6f * dt));
            h.Root.GlobalPosition = p;
            h.Root.Rotation = new Vector3(0f, h.YawRad, 0f);

            // Stride / heave / sit visual pose
            if (moving) h.StridePhase = Mathf.PosMod(h.StridePhase + sp * dt * 1.4f, 1f);
            float heave = _heaveTimer >= 0f && moving ? Mathf.Sin((_heaveTimer - h.HeaveLag) * 4.5f) * 0.12f : 0f;
            float walkBob = moving ? Mathf.Abs(Mathf.Sin(h.StridePhase * Mathf.Tau)) * 0.07f : 0f;
            float leanFwd = moving ? 0.24f + heave : Mathf.Lerp(0.16f, -0.05f, h.Ease);
            h.Visual.Position = new Vector3(0f, walkBob - h.Sit * 0.42f, 0f);
            // the models face +Z: turned about, then leaning into the pull
            h.Visual.Rotation = new Vector3(leanFwd, Mathf.Pi, moving ? Mathf.Sin(h.StridePhase * Mathf.Tau) * 0.05f : 0f);
            if (h.Pose != null)
            {
                h.Pose.Hauling = h.Ease < 0.5f;
                h.Pose.Step(sp, false, dt, h.Sit);
            }

            bool dark = night01 > 0.28f;
            if (h.Lantern != null)
            {
                bool nearLight = false;
                if (dark && GetPlayers?.Invoke() is { } ps)
                    foreach (var pl in ps)
                        if (IsInstanceValid(pl) && pl.GlobalPosition.DistanceSquaredTo(h.Root.GlobalPosition) <= 40f * 40f)
                        {
                            nearLight = true;
                            break;
                        }
                h.Lantern.Visible = dark && nearLight;
                if (h.Lantern.Visible)
                    h.Lantern.Position = new Vector3(-0.22f, 0.66f, -0.12f).Lerp(new Vector3(-0.48f, 0.14f, 0.05f), h.Sit);
            }

            // Curved taut/slack rope segments from roller down to hauler shoulder
            Vector3 shoulder = h.Root.GlobalPosition + new Vector3(0f, Mathf.Lerp(1.38f, 0.12f, h.Sit), 0f);
            float len = roller.DistanceTo(shoulder);
            float tautSlack = Mathf.Min(len * 0.012f, 2.4f);
            float slackDip = Mathf.Lerp(tautSlack, len * 0.08f, h.Ease);

            Vector3 prevPt = roller;
            for (int j = 0; j < h.RopeSegments.Count; j++)
            {
                float t = (j + 1) / (float)h.RopeSegments.Count;
                Vector3 nextPt = roller.Lerp(shoulder, t) + Vector3.Down * (4f * t * (1f - t) * slackDip);
                if (h.Ease > 0.2f && t > 0.65f)
                {
                    float sandY = GetGroundY(nextPt.X, nextPt.Z) + 0.05f;
                    nextPt.Y = Mathf.Lerp(nextPt.Y, Mathf.Min(nextPt.Y, sandY), h.Ease);
                }

                LayRope(h.RopeSegments[j], prevPt, nextPt, 0.035f, 0.72f);   // finer far away: nobody has to find them
                prevPt = nextPt;
            }
        }

        private void TickPostsAndLights(float dt, float night01)
        {
            if (_bellPivot != null)
            {
                _bellSwing = Mathf.MoveToward(_bellSwing, 0f, dt * 0.35f);
                _bellPivot.Rotation = new Vector3(Mathf.DegToRad(Mathf.Sin(_clock * 7.5f) * _bellSwing * 24f), 0f, 0f);
            }
            if (_haltLeverPivot != null)
            {
                _haltLeverAngleDeg = Mathf.MoveToward(_haltLeverAngleDeg, Halted ? -38f : 38f, 160f * dt);
                _haltLeverPivot.Rotation = new Vector3(Mathf.DegToRad(_haltLeverAngleDeg), 0f, 0f);
            }
            if (_hireBoardLabel != null)
            {
                _boardTimer -= dt;
                if (_boardTimer <= 0f)
                {
                    _boardTimer = 0.35f;
                    _hireBoardLabel.Text = HireBoardText();
                }
            }

            bool lit = night01 > 0.25f;
            for (int i = 0; i < _nightLanterns.Count; i++)
                _nightLanterns[i].Visible = lit;
            for (int i = 0; i < _hangarLamps.Count; i++)
                _hangarLamps[i].Visible = lit;
            if (_bulbMat != null) _bulbMat.EmissionEnergyMultiplier = lit ? 2.4f : 0.15f;
            LightSkylights(night01);
        }

        private void PlaceProp(string resPath, Vector3 pos)
        {
            Node3D prop = DesertPirateProps.For(resPath) ?? AssetLoader.InstantiateOrFallback(resPath, () => null, _woodMat);
            if (prop == null) return;
            prop.Position = pos;
            prop.Scale = Handedness.Mirror;
            AddChild(prop);
        }
    }
}
