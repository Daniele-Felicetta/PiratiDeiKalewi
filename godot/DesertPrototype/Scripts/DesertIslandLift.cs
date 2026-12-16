using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>
    /// Full physical Flying Island Lift implementing PryingEyes.Deserto.DesertLift:
    /// - Steel gantry &amp; I-beam monorail along the east edge
    /// - Sliding trolley &amp; 4 dynamic steel cables
    /// - Static platform (riders are carried by hand) with hinged west/east leaves, telescopic ramp,
    ///   4 adaptive ground legs, 2 end consoles, call pedestal, and rope-foot bell handle
    /// - Flat-ground scan (DesertLift.Ground), safety hover above players, auto-raise idle timer,
    ///   IDesertWorldServices.KeepSandClear hook, and deck carrying + edge margins.
    /// </summary>
    public partial class DesertIslandLift : Node3D
    {
        private const float LiftRailY = 9.2f;
        private const float GantryPostX = 78.6f;
        private static readonly float[] GantryPostZ = { -12f, 4f, 20f, 36f, 52f, 68f, 82f };
        private const float LeafLength = 1.25f;
        private const float LeafWidth = 4.2f;
        private const float TailWidth = 3.4f;
        private const float LegSize = 0.22f;

        public static readonly Vector3 LiftCallLocal = new(77.9f, 0f, DesertLift.DockZ + 5.4f);
        public static readonly Vector3 ConsoleWestLocalOffset = new(0.7f, 0.55f, -(DesertLift.Width * 0.5f - 0.32f));
        public static readonly Vector3 ConsoleEastLocalOffset = new(DesertLift.Length - 0.7f, 0.55f, -(DesertLift.Width * 0.5f - 0.32f));

        public DesertLift.State State { get; private set; } = DesertLift.State.Docked;
        public float Drop { get; private set; }
        public float Speed { get; private set; }
        public float TargetDrop { get; private set; }
        public float RailZ { get; private set; } = DesertLift.DockZ;
        public float RailTargetZ { get; private set; } = DesertLift.DockZ;
        public bool Asked { get; private set; }
        public bool RaiseAsked { get; private set; }
        public bool RailBusy => Mathf.Abs(RailZ - RailTargetZ) > 0.01f;
        public bool HoldsIsland => Asked || State != DesertLift.State.Docked;
        public bool WestOpen => State == DesertLift.State.Docked && !Asked && !RailBusy && _westT < 0.2f;
        public bool EastOpen => State == DesertLift.State.Grounded && !RaiseAsked && _eastT < 0.2f;
        public DesertLift.Site LandingSite => _site;
        public StaticBody3D PlatformBody => _platform;

        private StaticBody3D _platform;
        private Node3D _trolley;
        private Node3D _westHinge;
        private Node3D _eastHinge;
        private Node3D _tailNode;
        private CollisionShape3D _tailCollider;
        private readonly Node3D[] _legs = new Node3D[4];
        private readonly float[] _legLengths = { 1f, 1f, 1f, 1f };
        private readonly MeshInstance3D[] _cables = new MeshInstance3D[4];
        private readonly List<OmniLight3D> _lamps = new();
        private readonly List<Site> _siteScratch = new(8);

        private float _railSpeed;
        private float _westT;
        private float _eastT = 1f;
        private float _legsT;
        private float _rampTail;
        private float _idleTimer;
        private float _homeIdleTimer;
        private float _hoverAim;
        private float _hoverWarnTimer;
        private bool _hovering;
        private bool _planned;
        private bool _lampsLit;
        private DesertLift.Site _site;

        private Func<float> _getIslandPath;
        private Func<float> _getIslandSpeed;
        private Func<bool> _isSlideActive;
        private Func<Vector3, Vector3> _toWorld;
        private Func<float, float, float> _getGroundHeight;
        private IDesertWorldServices _worldServices;
        private Action<string> _onNotice;
        private Func<IReadOnlyList<Node3D>> _getPlayers;
        private Func<IReadOnlyList<VehicleBikeRig>> _getBikes;
        private Func<PlaneRig> _getPlane;

        public void Initialize(
            Func<float> getIslandPath,
            Func<float> getIslandSpeed,
            Func<bool> isSlideActive,
            Func<Vector3, Vector3> toWorld,
            Func<float, float, float> getGroundHeight,
            IDesertWorldServices worldServices,
            Action<string> onNotice,
            Func<IReadOnlyList<Node3D>> getPlayers,
            Func<IReadOnlyList<VehicleBikeRig>> getBikes,
            Func<PlaneRig> getPlane)
        {
            _getIslandPath = getIslandPath;
            _getIslandSpeed = getIslandSpeed;
            _isSlideActive = isSlideActive;
            _toWorld = toWorld;
            _getGroundHeight = getGroundHeight;
            _worldServices = worldServices;
            _onNotice = onNotice;
            _getPlayers = getPlayers;
            _getBikes = getBikes;
            _getPlane = getPlane;

            BuildGeometry();
            PlacePlatformAndTrolley();
            UpdateCables();
        }

        private void BuildGeometry()
        {
            // weathered iron, old planks and desert stone (matching PE's 3 Dec overhaul and the pirate ship aesthetic)
            var steelMat = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.22f, 0.18f), Metallic = 0.52f, Roughness = 0.68f };
            var steelLightMat = new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.30f, 0.24f), Metallic = 0.46f, Roughness = 0.64f };
            var deckMat = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.25f, 0.16f), Metallic = 0.08f, Roughness = 0.84f };
            var hazardMat = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.38f, 0.20f), Roughness = 0.78f };
            var paintMat = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.70f, 0.58f), Roughness = 0.84f };
            var asphaltMat = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.35f, 0.27f), Roughness = 0.92f };
            var redEmitMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.72f, 0.24f, 0.14f),
                EmissionEnabled = true,
                Emission = new Color(0.85f, 0.34f, 0.12f),
                EmissionEnergyMultiplier = 0.9f
            };
            var stoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.40f, 0.32f), Roughness = 0.88f };

            float top = DesertIsland.FloorY + DesertIsland.DeckY;
            float xc = DesertLift.PlatformX0 + DesertLift.Length * 0.5f;

            // 1. Gantry & Monorail I-beam
            var gantry = new StaticBody3D { Name = "LiftGantry" };
            AddChild(gantry);
            float z0 = DesertLift.RailZ0 - 6f;
            float z1 = DesertLift.RailZ1 + 6f;
            float zc = (z0 + z1) * 0.5f;
            float len = z1 - z0;
            float by = top + LiftRailY;

            gantry.AddChild(MakeBox(new Vector3(xc, by + 0.29f, zc), new Vector3(0.9f, 0.08f, len), steelMat));
            gantry.AddChild(MakeBox(new Vector3(xc, by, zc), new Vector3(0.14f, 0.5f, len), steelMat));
            gantry.AddChild(MakeBox(new Vector3(xc, by - 0.29f, zc), new Vector3(0.9f, 0.08f, len), steelMat));

            foreach (float pz in GantryPostZ)
            {
                gantry.AddChild(MakeBox(new Vector3(GantryPostX, top + 0.05f, pz), new Vector3(0.9f, 0.1f, 0.9f), steelLightMat));
                Vector3 postPos = new(GantryPostX, top + (LiftRailY + 1.1f) * 0.5f, pz);
                Vector3 postSize = new(0.45f, LiftRailY + 1.1f, 0.45f);
                gantry.AddChild(MakeBox(postPos, postSize, steelMat));
                gantry.AddChild(new CollisionShape3D { Position = postPos, Shape = new BoxShape3D { Size = postSize } });
                gantry.AddChild(MakeBox(new Vector3((GantryPostX + xc) * 0.5f, by + 0.95f, pz), new Vector3(Mathf.Abs(xc - GantryPostX) + 0.5f, 0.32f, 0.32f), steelMat));
                gantry.AddChild(MakeBox(new Vector3(xc, by + 0.62f, pz), new Vector3(0.2f, 0.66f, 0.2f), steelLightMat));
            }

            // Apron & runway-to-lift lane
            float ax0 = DesertLift.ApronX0;
            float ax1 = DesertIsland.PlateauX1;
            float az0 = DesertLift.RailZ0 - 4.5f;
            float az1 = DesertLift.RailZ1 + 4.5f;
            gantry.AddChild(MakeBox(new Vector3((ax0 + ax1) * 0.5f, top + 0.008f, (az0 + az1) * 0.5f), new Vector3(ax1 - ax0, 0.016f, az1 - az0), asphaltMat));
            gantry.AddChild(MakeBox(new Vector3(ax0 + 0.12f, top + 0.018f, (az0 + az1) * 0.5f), new Vector3(0.12f, 0.006f, az1 - az0 - 0.4f), hazardMat));

            float lx0 = DesertIslandYard.RunwayX + DesertIslandYard.RunwayHalfWidth;
            float lx1 = ax0;
            float lz = DesertLift.DockZ;
            float lw = DesertLift.Width * 0.5f + 0.4f;
            if (lx1 > lx0)
            {
                gantry.AddChild(MakeBox(new Vector3((lx0 + lx1) * 0.5f, top + 0.008f, lz), new Vector3(lx1 - lx0, 0.016f, lw * 2f), asphaltMat));
                gantry.AddChild(MakeBox(new Vector3((lx0 + lx1) * 0.5f, top + 0.018f, lz - lw + 0.12f), new Vector3(lx1 - lx0, 0.006f, 0.12f), paintMat));
                gantry.AddChild(MakeBox(new Vector3((lx0 + lx1) * 0.5f, top + 0.018f, lz + lw - 0.12f), new Vector3(lx1 - lx0, 0.006f, 0.12f), paintMat));
            }

            // Two lane lamp posts
            foreach (float sz in new[] { lz - lw - 0.5f, lz + lw + 0.5f })
            {
                gantry.AddChild(MakeBox(new Vector3(GantryPostX - 0.9f, top + 2.1f, sz), new Vector3(0.12f, 4.2f, 0.12f), steelMat));
                var light = new OmniLight3D
                {
                    LightColor = new Color(1f, 0.82f, 0.55f),
                    LightEnergy = 7f,
                    OmniRange = 12f,
                    OmniAttenuation = 2f,
                    Position = new Vector3(GantryPostX - 0.22f, top + 3.6f, sz),
                    Visible = false
                };
                gantry.AddChild(light);
                _lamps.Add(light);
            }

            // Call pedestal on apron
            var callPed = new StaticBody3D { Name = "LiftCallPedestal", Position = new Vector3(LiftCallLocal.X, top, LiftCallLocal.Z) };
            callPed.AddChild(MakeBox(new Vector3(0f, 0.5f, 0f), new Vector3(0.7f, 1.0f, 0.7f), stoneMat));
            callPed.AddChild(MakeBox(new Vector3(0f, 1.03f, 0f), new Vector3(0.84f, 0.08f, 0.84f), steelMat));
            callPed.AddChild(MakeBox(new Vector3(-0.08f, 1.40f, 0.08f), new Vector3(0.09f, 0.55f, 0.09f), hazardMat));
            callPed.AddChild(new CollisionShape3D { Position = new Vector3(0f, 0.55f, 0f), Shape = new BoxShape3D { Size = new Vector3(0.7f, 1.1f, 0.7f) } });
            AddChild(callPed);

            // 2. Trolley
            _trolley = new Node3D { Name = "LiftTrolley" };
            _trolley.AddChild(MakeBox(new Vector3(0f, -0.52f, 0f), new Vector3(1.5f, 0.4f, 1.4f), steelLightMat));
            _trolley.AddChild(MakeBox(new Vector3(0f, -1.0f, 0f), new Vector3(DesertLift.Length - 0.2f, 0.22f, 0.3f), steelMat));
            for (int s = -1; s <= 1; s += 2)
            {
                _trolley.AddChild(MakeBox(new Vector3(s * (DesertLift.Length * 0.5f - 0.12f), -1.0f, 0f), new Vector3(0.3f, 0.22f, DesertLift.Width - 0.2f), steelMat));
                _trolley.AddChild(MakeBox(new Vector3(s * (DesertLift.Length * 0.5f - 0.12f), -1.22f, 0f), new Vector3(0.22f, 0.14f, 0.22f), redEmitMat));
            }
            AddChild(_trolley);

            // 3. Platform
            float L = DesertLift.Length;
            float W = DesertLift.Width;
            float hw = W * 0.5f;

            // a plain static body: it goes where the island and the winch put it, and its riders are moved with it by hand
            // (an AnimatableBody3D did not follow the sailing island, and pushed its riders a second time)
            _platform = new StaticBody3D { Name = "LiftPlatform" };
            _platform.AddChild(MakeBox(new Vector3(L * 0.5f, -0.15f, 0f), new Vector3(L, 0.3f, W), deckMat));
            _platform.AddChild(new CollisionShape3D { Position = new Vector3(L * 0.5f, -0.15f, 0f), Shape = new BoxShape3D { Size = new Vector3(L, 0.3f, W) } });

            for (int s = -1; s <= 1; s += 2)
            {
                float rz = s * (hw - 0.08f);
                _platform.AddChild(MakeBox(new Vector3(L * 0.5f, 0.006f, s * (hw - 0.42f)), new Vector3(L - 0.2f, 0.014f, 0.16f), hazardMat));
                _platform.AddChild(MakeBox(new Vector3(L * 0.5f, 1.06f, rz), new Vector3(L, 0.07f, 0.09f), steelMat));
                _platform.AddChild(MakeBox(new Vector3(L * 0.5f, 0.62f, rz), new Vector3(L, 0.05f, 0.06f), steelMat));
                _platform.AddChild(MakeBox(new Vector3(L * 0.5f, 0.14f, rz), new Vector3(L, 0.26f, 0.04f), hazardMat));
                _platform.AddChild(new CollisionShape3D { Position = new Vector3(L * 0.5f, 0.55f, rz), Shape = new BoxShape3D { Size = new Vector3(L, 1.1f, 0.16f) } });
            }

            // Corner lugs & platform night lights
            for (int i = 0; i < 4; i++)
            {
                Vector3 lug = PlatformLug(i);
                _platform.AddChild(MakeBox(new Vector3(lug.X, 0.85f, lug.Z), new Vector3(0.16f, 1.7f, 0.16f), steelMat));
                _platform.AddChild(MakeBox(new Vector3(lug.X, 1.7f, lug.Z), new Vector3(0.24f, 0.07f, 0.24f), steelLightMat));
            }
            for (int s = -1; s <= 1; s += 2)
            {
                var pLight = new OmniLight3D
                {
                    LightColor = new Color(1f, 0.82f, 0.55f),
                    LightEnergy = 9f,
                    OmniRange = 14f,
                    OmniAttenuation = 2f,
                    Position = new Vector3(L * 0.5f + s * 1.6f, 2.4f, 0f),
                    Visible = false
                };
                _platform.AddChild(pLight);
                _lamps.Add(pLight);
            }

            // Two end consoles (West & East)
            BuildConsole(_platform, ConsoleWestLocalOffset, steelMat, hazardMat, redEmitMat);
            BuildConsole(_platform, ConsoleEastLocalOffset, steelMat, hazardMat, redEmitMat);

            // West hinged leaf
            _westHinge = new Node3D { Name = "WestHinge", Position = Vector3.Zero };
            _platform.AddChild(_westHinge);
            BuildLeaf(_westHinge, -1f, deckMat, hazardMat);

            // East hinged leaf + telescopic ramp tail
            _eastHinge = new Node3D { Name = "EastHinge", Position = new Vector3(L, 0f, 0f) };
            _platform.AddChild(_eastHinge);
            BuildLeaf(_eastHinge, 1f, deckMat, hazardMat);

            _tailNode = new Node3D { Name = "RampTail", Position = new Vector3(LeafLength, 0f, 0f) };
            _eastHinge.AddChild(_tailNode);
            var tailBody = new StaticBody3D { Name = "RampTailBody" };
            _tailNode.AddChild(tailBody);
            tailBody.AddChild(MakeBox(new Vector3(0.5f, -0.05f, 0f), new Vector3(1f, 0.1f, TailWidth), deckMat));
            for (int s = -1; s <= 1; s += 2)
                tailBody.AddChild(MakeBox(new Vector3(0.5f, 0.008f, s * 1.2f), new Vector3(1f, 0.014f, 0.14f), hazardMat));
            _tailCollider = new CollisionShape3D
            {
                Position = new Vector3(0.5f, -0.05f, 0f),
                Shape = new BoxShape3D { Size = new Vector3(1f, 0.1f, TailWidth) },
                Disabled = true
            };
            tailBody.AddChild(_tailCollider);

            // 4 Adaptive ground legs
            for (int i = 0; i < 4; i++)
            {
                var leg = new Node3D { Name = $"Leg_{i + 1}", Position = LegAt(i), Scale = new Vector3(1f, 0.001f, 1f) };
                leg.AddChild(MakeBox(new Vector3(0f, -0.5f, 0f), new Vector3(LegSize, 1f, LegSize), steelMat));
                _platform.AddChild(leg);
                _legs[i] = leg;
            }
            AddChild(_platform);

            // 4 Dynamic Steel Cables
            var cableMat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.23f, 0.25f), Metallic = 0.6f, Roughness = 0.45f };
            for (int i = 0; i < 4; i++)
            {
                var cable = new MeshInstance3D
                {
                    Name = $"LiftCable_{i + 1}",
                    Mesh = new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 1f, RadialSegments = 6 },
                    MaterialOverride = cableMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                AddChild(cable);
                _cables[i] = cable;
            }
        }

        private static void BuildConsole(Node3D parent, Vector3 pos, Material steelMat, Material hazardMat, Material redMat)
        {
            var box = new Node3D { Position = pos };
            box.AddChild(MakeBox(Vector3.Zero, new Vector3(0.42f, 1.1f, 0.3f), steelMat));
            box.AddChild(MakeBox(new Vector3(0f, 0.80f, 0.10f), new Vector3(0.07f, 0.45f, 0.07f), hazardMat));
            box.AddChild(MakeBox(new Vector3(0f, 1.04f, 0.16f), new Vector3(0.14f, 0.14f, 0.14f), redMat));
            parent.AddChild(box);
        }

        private static void BuildLeaf(Node3D hinge, float dir, Material deckMat, Material hazardMat)
        {
            var body = new StaticBody3D { Name = dir < 0 ? "WestLeafBody" : "EastLeafBody" };
            hinge.AddChild(body);
            body.AddChild(MakeBox(new Vector3(dir * LeafLength * 0.5f, -0.05f, 0f), new Vector3(LeafLength, 0.1f, LeafWidth), deckMat));
            body.AddChild(MakeBox(new Vector3(dir * (LeafLength - 0.12f), 0.01f, 0f), new Vector3(0.16f, 0.016f, LeafWidth - 0.2f), hazardMat));
            body.AddChild(new CollisionShape3D
            {
                Position = new Vector3(dir * LeafLength * 0.5f, -0.05f, 0f),
                Shape = new BoxShape3D { Size = new Vector3(LeafLength, 0.1f, LeafWidth) }
            });
        }

        private static MeshInstance3D MakeBox(Vector3 pos, Vector3 size, Material mat) => new()
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            Position = pos
        };

        private static Vector3 TrolleyLug(int i) => new(
            (i & 1) == 0 ? -(DesertLift.Length * 0.5f - 0.12f) : DesertLift.Length * 0.5f - 0.12f,
            -1.2f,
            (i & 2) == 0 ? -(DesertLift.Width * 0.5f - 0.12f) : DesertLift.Width * 0.5f - 0.12f);

        private static Vector3 PlatformLug(int i) => new(
            (i & 1) == 0 ? 0.12f : DesertLift.Length - 0.12f,
            1.66f,
            (i & 2) == 0 ? -(DesertLift.Width * 0.5f - 0.12f) : DesertLift.Width * 0.5f - 0.12f);

        private static Vector3 LegAt(int i) => new(
            (i & 1) == 0 ? 0.5f : DesertLift.Length - 0.5f,
            -0.3f,
            (i & 2) == 0 ? -1.8f : 1.8f);

        public Vector3 DeckCenterWorld => _toWorld != null
            ? _toWorld(new Vector3(DesertLift.PlatformX0 + DesertLift.Length * 0.5f, DesertIsland.DeckY - Drop, RailZ))
            : GlobalPosition + new Vector3(DesertLift.PlatformX0 + DesertLift.Length * 0.5f, DesertIsland.FloorY + DesertIsland.DeckY - Drop, RailZ);

        public bool OnDeck(Vector3 world, float grow = 0.35f, float height = 3.2f)
        {
            if (_platform == null || _toWorld == null) return false;
            Vector3 origin = _toWorld(Vector3.Zero);
            Vector3 l = world - origin;
            float u = l.X - DesertLift.PlatformX0;
            float v = l.Z - RailZ;
            float h = l.Y - (DesertIsland.DeckY - Drop);
            return u >= -grow && u <= DesertLift.Length + grow &&
                   Mathf.Abs(v) <= DesertLift.Width * 0.5f + grow &&
                   h >= -0.6f && h <= height;
        }

        public Vector3 LimitBikeVelocityOnDeck(Vector3 world, Vector3 velocity, float topSpeed, float dt)
        {
            if (_toWorld == null) return velocity;
            Vector3 l = world - _toWorld(Vector3.Zero);
            float vu = velocity.X;
            float vv = velocity.Z;
            DesertLift.LimitOnDeck(l.X - DesertLift.PlatformX0, l.Z - RailZ, ref vu, ref vv, topSpeed, dt, WestOpen, EastOpen);
            return new Vector3(vu, velocity.Y, vv);
        }

        public string RequestDescent()
        {
            if (_isSlideActive != null && _isSlideActive()) return "L'ascensore è bloccato: lo scivolo è calato.";
            if (State == DesertLift.State.Grounded) return "L'ascensore è già a terra.";
            if (State != DesertLift.State.Docked) return "L'ascensore è già in moto.";
            if (Asked) return "L'ascensore si sta già preparando: l'isola si ferma.";
            Asked = true;
            _planned = false;
            _homeIdleTimer = 0f;
            return null;
        }

        public string RequestRaise()
        {
            if (State != DesertLift.State.Grounded) return "L'ascensore non è a terra.";
            if (RaiseAsked) return "L'ascensore sta già per salire.";
            if (!RampClear()) return "Libera la rampa: c'è qualcuno (o una moto) sopra.";
            RaiseAsked = true;
            return null;
        }

        public string ConsoleUse()
        {
            string err = State == DesertLift.State.Grounded ? RequestRaise()
                : State == DesertLift.State.Docked ? RequestDescent()
                : "L'ascensore è già in moto.";
            if (err != null) return err;
            return State == DesertLift.State.Docked
                ? "L'isola si ferma, poi la piattaforma scende fino alla sabbia."
                : "La piattaforma sale: resta sopra con la moto.";
        }

        public string CallUse()
        {
            if (State == DesertLift.State.Docked && !Asked && !(_isSlideActive?.Invoke() ?? false) && Mathf.Abs(RailTargetZ - DesertLift.DockZ) > 0.5f)
            {
                RailTargetZ = DesertLift.DockZ;
                _homeIdleTimer = 0f;
                return "Richiami l'ascensore al molo est.";
            }
            if (State != DesertLift.State.Grounded) return ConsolePrompt();
            return RequestRaise() ?? "Richiami l'ascensore: la piattaforma sale.";
        }

        public string ConsolePrompt() => State switch
        {
            DesertLift.State.Docked => (_isSlideActive?.Invoke() ?? false)
                ? "ASCENSORE BLOCCATO: LO SCIVOLO È CALATO"
                : Asked ? "L'ISOLA SI FERMA… L'ASCENSORE SCENDE"
                : "SCENDI CON L'ASCENSORE\nPorta giù piattaforma e mezzi fino alla sabbia",
            DesertLift.State.Lowering => $"ASCENSORE IN DISCESA… {Mathf.RoundToInt(Mathf.Max(0f, TargetDrop - Drop))} m",
            DesertLift.State.Raising => $"ASCENSORE IN SALITA… {Mathf.RoundToInt(Drop)} m",
            _ => RaiseAsked ? "ASCENSORE IN PREPARAZIONE…"
                : !RampClear() ? "LIBERA LA RAMPA PER SALIRE"
                : "SALI CON L'ASCENSORE\nTorna sul ponte dell'isola"
        };

        public string CallPrompt() => State switch
        {
            DesertLift.State.Docked => (_isSlideActive?.Invoke() ?? false)
                ? "ASCENSORE BLOCCATO (SCIVOLO CALATO)"
                : Asked ? "ASCENSORE IN PREPARAZIONE…"
                : Mathf.Abs(RailZ - DesertLift.DockZ) < 0.5f
                    ? "ASCENSORE AL MOLO EST"
                    : "RICHIAMA L'ASCENSORE AL MOLO EST",
            DesertLift.State.Grounded => RaiseAsked
                ? "ASCENSORE STA SALENDO…"
                : RampClear() ? "RICHIAMA L'ASCENSORE DA TERRA" : "ASCENSORE A TERRA (RAMPA OCCUPATA)",
            _ => "ASCENSORE IN MOTO"
        };

        public string BellPrompt() => State switch
        {
            DesertLift.State.Docked => (_isSlideActive?.Invoke() ?? false)
                ? "ASCENSORE BLOCCATO: LO SCIVOLO È CALATO"
                : Asked ? "L'ISOLA SI FERMA… L'ASCENSORE SCENDE"
                : "CHIAMA L'ASCENSORE\nFerma l'isola e fa scendere la piattaforma",
            DesertLift.State.Grounded => "ASCENSORE A TERRA\nSali sulla rampa e usa la console",
            _ => "ASCENSORE IN MOTO"
        };

        public void Tick(float dt, float night01)
        {
            dt = Mathf.Min(dt, 0.1f);
            bool idleDocked = State == DesertLift.State.Docked && !Asked && !RailBusy;
            _westT = Mathf.MoveToward(_westT, idleDocked ? 0f : 1f, dt / 0.7f);
            bool eastShut = State != DesertLift.State.Grounded || RaiseAsked;
            _eastT = Mathf.MoveToward(_eastT, eastShut ? 1f : 0f, dt / 1.4f);
            bool legsWanted = (State == DesertLift.State.Grounded && !RaiseAsked) ||
                              (State == DesertLift.State.Lowering && TargetDrop - Drop < 5f);
            _legsT = Mathf.MoveToward(_legsT, legsWanted ? 1f : 0f, dt / 1.2f);

            switch (State)
            {
                case DesertLift.State.Docked:
                    TickDocked(dt);
                    break;
                case DesertLift.State.Lowering:
                case DesertLift.State.Raising:
                    TickTravel(dt);
                    break;
                default:
                    TickGrounded(dt);
                    break;
            }

            if (State != DesertLift.State.Docked && _worldServices != null)
            {
                Vector3 clearAt = DeckCenterWorld + Vector3.Right * (_site.rampLength * 0.4f);
                _worldServices.KeepSandClear(clearAt, DesertLift.Width + 4f);
            }

            PoseLeavesAndLegs();
            UpdateCables();

            bool dark = night01 > 0.28f;
            if (dark != _lampsLit)
            {
                _lampsLit = dark;
                for (int i = 0; i < _lamps.Count; i++)
                    _lamps[i].Visible = dark;
            }
        }

        private void TickDocked(float dt)
        {
            if (Asked)
            {
                if ((_getIslandSpeed?.Invoke() ?? 0f) > 0.001f) return;
                if (!_planned)
                {
                    if (!PlanLanding(out string why))
                    {
                        Asked = false;
                        _onNotice?.Invoke(why);
                        return;
                    }
                    _planned = true;
                }
                if (_westT < 0.98f) return;
                if (RailBusy) { RunRail(dt); return; }
                State = DesertLift.State.Lowering;
                Speed = 0f;
                Asked = false;
                _planned = false;
                _idleTimer = 0f;
                return;
            }

            if (RailBusy)
            {
                if (_westT >= 0.98f) RunRail(dt);
                return;
            }

            if (Mathf.Abs(RailZ - DesertLift.DockZ) > 0.05f)
            {
                _homeIdleTimer = AnyoneNear(DeckCenterWorld, 9f) ? 0f : _homeIdleTimer + dt;
                if (_homeIdleTimer >= 10f && !(_isSlideActive?.Invoke() ?? false))
                {
                    RailTargetZ = DesertLift.DockZ;
                    _homeIdleTimer = 0f;
                }
            }
            else
            {
                _homeIdleTimer = 0f;
            }
        }

        private void RunRail(float dt)
        {
            float dist = RailTargetZ - RailZ;
            float dir = dist >= 0f ? 1f : -1f;
            float want = dir * Mathf.Max(0.5f, Mathf.Min(DesertLift.RailSpeed, Mathf.Sqrt(2f * 1.6f * 0.9f * Mathf.Abs(dist))));
            _railSpeed = Mathf.MoveToward(_railSpeed, want, 1.6f * dt);
            float next = RailZ + _railSpeed * dt;
            if ((next - RailTargetZ) * dir >= 0f || Mathf.Abs(dist) < 0.02f)
            {
                next = RailTargetZ;
                _railSpeed = 0f;
            }
            MovePlatform(Drop, next);
        }

        private void TickTravel(float dt)
        {
            bool down = State == DesertLift.State.Lowering;
            float aim = down ? TargetDrop : 0f;
            _hoverWarnTimer -= dt;

            if (down && TargetDrop - Drop < 48f && SomeoneUnderPlatform(3f))
            {
                if (!_hovering)
                {
                    _hovering = true;
                    float stopsIn = Speed * Speed / (2f * DesertLift.Accel * 0.8f) + 0.5f;
                    _hoverAim = Mathf.Min(TargetDrop, Mathf.Max(TargetDrop - 10f, Drop + stopsIn));
                }
                aim = Mathf.Min(aim, _hoverAim);
                if (_hoverWarnTimer <= 0f)
                {
                    _hoverWarnTimer = 4f;
                    _onNotice?.Invoke("Spostati: la piattaforma dell'ascensore sta scendendo proprio sopra di te.");
                }
            }
            else
            {
                _hovering = false;
            }

            float d = Drop;
            float sp = Speed;
            DesertLift.Advance(ref d, ref sp, aim, dt);

            if (down && TargetDrop - Drop < 8f && SomeoneUnderPlatform(0.3f, 2.6f, d))
            {
                if (_hoverWarnTimer <= 0f)
                {
                    _hoverWarnTimer = 4f;
                    _onNotice?.Invoke("Spostati: la piattaforma dell'ascensore sta scendendo proprio sopra di te.");
                }
                d = Drop;
                sp = 0f;
            }

            Speed = sp;
            MovePlatform(d, RailZ);

            if (Mathf.IsEqualApprox(Drop, aim) && Mathf.IsZeroApprox(Speed) && Mathf.IsEqualApprox(aim, down ? TargetDrop : 0f))
            {
                if (down)
                {
                    State = DesertLift.State.Grounded;
                    _idleTimer = 0f;
                    RaiseAsked = false;
                    _onNotice?.Invoke("L'ascensore è a terra: rampa pronta.");
                }
                else
                {
                    State = DesertLift.State.Docked;
                    Speed = 0f;
                    Drop = 0f;
                    _onNotice?.Invoke("L'ascensore è su: l'isola riparte.");
                }
            }
        }

        private void TickGrounded(float dt)
        {
            if (RaiseAsked)
            {
                if (_eastT >= 0.98f && _legsT <= 0.02f)
                {
                    State = DesertLift.State.Raising;
                    Speed = 0f;
                }
                return;
            }

            _idleTimer = AnyoneNear(DeckCenterWorld, 45f) ? 0f : _idleTimer + dt;
            if (_idleTimer >= DesertLift.IdleOnTheSand && RampClear())
                RaiseAsked = true;
        }

        private void MovePlatform(float newDrop, float newZ)
        {
            float dy = -(newDrop - Drop);
            float dz = newZ - RailZ;
            if (Mathf.Abs(dy) < 1e-6f && Mathf.Abs(dz) < 1e-6f) return;

            Vector3 delta = new(0f, dy, dz);
            CarryDeckEntities(delta);

            Drop = newDrop;
            RailZ = newZ;
            PlacePlatformAndTrolley();
        }

        private void CarryDeckEntities(Vector3 delta)
        {
            IReadOnlyList<Node3D> players = _getPlayers?.Invoke();
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] is PlayerRig pr && pr.IsPlayerActive && !pr.IsClimbing && OnDeck(pr.GlobalPosition, 0.3f))
                        pr.CarryBy(delta);
                }
            }

            IReadOnlyList<VehicleBikeRig> bikes = _getBikes?.Invoke();
            if (bikes != null)
            {
                for (int i = 0; i < bikes.Count; i++)
                {
                    VehicleBikeRig b = bikes[i];
                    if (b != null && !b.IsCoasting && OnDeck(b.GlobalPosition, 0.35f))
                    {
                        if (b.IsMounted) b.GlobalPosition += delta;
                        else b.CarryBy(delta);
                    }
                }
            }

            PlaneRig plane = _getPlane?.Invoke();
            if (plane != null && OnDeck(plane.GlobalPosition, 0.5f))
            {
                if (!plane.IsPiloted || plane.IsGrounded)
                    plane.CarryBy(delta);
            }
        }

        private void PlacePlatformAndTrolley()
        {
            float top = DesertIsland.FloorY + DesertIsland.DeckY;
            if (_platform != null)
                _platform.Position = new Vector3(DesertLift.PlatformX0, top - Drop, RailZ);
            if (_trolley != null)
                _trolley.Position = new Vector3(DesertLift.PlatformX0 + DesertLift.Length * 0.5f, top + LiftRailY, RailZ);
        }

        private void PoseLeavesAndLegs()
        {
            float we = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_westT, 0f, 1f));
            float ee = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_eastT, 0f, 1f));

            if (_westHinge != null)
                _westHinge.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(-90f * we));
            if (_eastHinge != null)
                _eastHinge.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(Mathf.Lerp(-DesertLift.RampAngleDeg, 90f, ee)));

            float tail = _rampTail * (1f - ee);
            if (_tailNode != null)
                _tailNode.Scale = new Vector3(Mathf.Max(0.001f, tail), 1f, 1f);
            if (_tailCollider != null)
                _tailCollider.Disabled = tail <= 0.05f;

            float lg = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_legsT, 0f, 1f));
            for (int i = 0; i < 4; i++)
            {
                if (_legs[i] != null)
                    _legs[i].Scale = new Vector3(1f, Mathf.Max(0.001f, _legLengths[i] * lg), 1f);
            }
        }

        private void UpdateCables()
        {
            if (_trolley == null || _platform == null) return;
            for (int i = 0; i < 4; i++)
            {
                MeshInstance3D cable = _cables[i];
                if (cable == null) continue;
                Vector3 a = _trolley.Position + TrolleyLug(i);
                Vector3 b = _platform.Position + PlatformLug(i);
                float len = a.DistanceTo(b);
                if (len < 0.05f) { cable.Visible = false; continue; }
                cable.Visible = true;
                cable.Position = (a + b) * 0.5f;
                cable.Scale = new Vector3(1f, len, 1f);
                Vector3 dir = (b - a) / len;
                Vector3 axis = Vector3.Up.Cross(dir);
                cable.Basis = axis.LengthSquared() > 1e-6f
                    ? new Basis(axis.Normalized(), Mathf.Acos(Mathf.Clamp(Vector3.Up.Dot(dir), -1f, 1f)))
                    : Basis.Identity;
            }
        }

        private bool LiftBlocked(float x, float z)
        {
            if (DesertWorld.LakeAt(x, z, out _, out _)) return true;
            DesertWorld.SitesNear(x, z, 3f, _siteScratch);
            return _siteScratch.Count > 0;
        }

        private bool PlanLanding(out string why)
        {
            why = null;
            float path = _getIslandPath?.Invoke() ?? 0f;
            float cx = DesertLift.PlatformX0 + DesertLift.Length * 0.5f;
            DesertLift.Site best = default;
            float bestZ = 0f;
            float bestCost = float.MaxValue;

            Func<float, float, float> groundFn = _getGroundHeight ?? DesertWorld.Height;

            for (float z = DesertLift.RailZ0; z <= DesertLift.RailZ1 + 1e-3f; z += DesertLift.RailStep)
            {
                if (!DesertLift.Parkable(z)) continue;
                DesertIsland.ToWorld(cx, z, path, out float wx, out float wz);
                DesertLift.Site s = DesertLift.Ground(wx, wz, groundFn, LiftBlocked);
                if (!s.ok) continue;
                float cost = Mathf.Abs(z - RailZ);
                if (cost < bestCost)
                {
                    best = s;
                    bestZ = z;
                    bestCost = cost;
                }
            }

            if (!best.ok)
            {
                why = "Qui sotto non c'è un posto piano per la piattaforma (acqua, edifici o pendii): fai avanzare l'isola.";
                return false;
            }

            _site = best;
            RailTargetZ = bestZ;
            TargetDrop = DesertIsland.FloorY + DesertIsland.DeckY - best.plateY;
            _rampTail = Mathf.Max(0f, best.rampLength - LeafLength + 0.25f);

            for (int i = 0; i < 4; i++)
            {
                Vector3 leg = LegAt(i);
                DesertIsland.ToWorld(DesertLift.PlatformX0 + leg.X, bestZ + leg.Z, path, out float lx, out float lz);
                _legLengths[i] = Mathf.Clamp(best.plateY - 0.3f - groundFn(lx, lz) + 0.06f, 0.15f, 3.6f);
            }
            return true;
        }

        private bool SomeoneUnderPlatform(float grow, float within = 220f, float dropOverride = float.NaN)
        {
            IReadOnlyList<Node3D> players = _getPlayers?.Invoke();
            if (players == null || _toWorld == null) return false;
            float useDrop = float.IsNaN(dropOverride) ? Drop : dropOverride;
            Vector3 origin = _toWorld(Vector3.Zero);
            float deckWorldY = origin.Y + DesertIsland.DeckY - useDrop;

            for (int i = 0; i < players.Count; i++)
            {
                Node3D p = players[i];
                if (p == null) continue;
                Vector3 wp = p.GlobalPosition;
                Vector3 l = wp - origin;
                float u = l.X - DesertLift.PlatformX0;
                float v = l.Z - RailZ;
                if (u >= -grow && u <= DesertLift.Length + grow &&
                    Mathf.Abs(v) <= DesertLift.Width * 0.5f + grow &&
                    wp.Y < deckWorldY - 0.4f && wp.Y > deckWorldY - within)
                    return true;
            }
            return false;
        }

        private bool AnyoneNear(Vector3 center, float radius)
        {
            float r2 = radius * radius;
            IReadOnlyList<Node3D> players = _getPlayers?.Invoke();
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] != null && players[i].GlobalPosition.DistanceSquaredTo(center) <= r2)
                        return true;
                }
            }
            return false;
        }

        public bool RampClear()
        {
            if (State != DesertLift.State.Grounded || _toWorld == null) return true;
            Vector3 origin = _toWorld(Vector3.Zero);
            float x0 = DesertLift.PlatformX1 + 0.1f;
            float x1 = DesertLift.PlatformX1 + _site.rampLength * Mathf.Cos(Mathf.DegToRad(DesertLift.RampAngleDeg)) + 1.2f;
            float deckLocalY = DesertIsland.DeckY - Drop;

            bool Inside(Vector3 world)
            {
                Vector3 l = world - origin;
                return l.X >= x0 && l.X <= x1 &&
                       Mathf.Abs(l.Z - RailZ) <= TailWidth * 0.5f + 0.4f &&
                       l.Y <= deckLocalY + 2.8f && l.Y >= deckLocalY - 5f;
            }

            IReadOnlyList<Node3D> players = _getPlayers?.Invoke();
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                    if (players[i] != null && Inside(players[i].GlobalPosition)) return false;
            }

            IReadOnlyList<VehicleBikeRig> bikes = _getBikes?.Invoke();
            if (bikes != null)
            {
                for (int i = 0; i < bikes.Count; i++)
                    if (bikes[i] != null && !bikes[i].IsMounted && Inside(bikes[i].GlobalPosition)) return false;
            }
            return true;
        }
    }
}
