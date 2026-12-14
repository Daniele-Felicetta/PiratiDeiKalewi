using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable desert motorbike rig (CharacterBody3D) consuming ISeatInputSource,
    /// with parameterized Pista/Starter bike stats, spinning wheels, steering forks/handlebars (the model's own, when it
    /// has them), 1st-person rider sleeves &amp; gloves + 3rd-person chase camera toggle, night headlight +
    /// brake taillight, coast-after-leap physics, crash impact window, edge-limiter hook,
    /// roadkill plowing hook, and twin-wheel SurfaceTrailRibbon output.
    /// Engine-free &amp; self-contained.
    /// </summary>
    public partial class VehicleBikeRig : CharacterBody3D
    {
        [Export] public float MaxSpeed { get; set; } = 28.0f;
        [Export] public float BoostSpeed { get; set; } = 42.0f;
        [Export] public float ReverseSpeed { get; set; } = 5.0f;
        [Export] public float Acceleration { get; set; } = 12.0f;
        [Export] public float BrakeDecel { get; set; } = 17.0f;
        [Export] public float TurnSpeed { get; set; } = 1.9f;
        [Export] public float AccelMult { get; set; } = 1.0f;
        [Export] public float BrakeMult { get; set; } = 1.0f;
        [Export] public float TurnMult { get; set; } = 1.0f;
        [Export] public float IdleRpm { get; set; } = 1300f;
        [Export] public float RedlineRpm { get; set; } = 12000f;
        [Export] public float JumpVelocity { get; set; } = 8.5f;
        [Export] public float Gravity { get; set; } = 20.0f;
        [Export] public float ModelScale { get; set; } = 1.0f;
        [Export] public float BaseFovDeg { get; set; } = 70.0f;

        public string BikeId { get; set; } = "ruggine";
        public string DisplayName { get; set; } = "Ruggine";
        public int Style { get; set; } = 2;
        public int LiverySkin { get; set; } = 0;
        public Color LiveryPrimary { get; set; } = new Color(0.68f, 0.16f, 0.12f);
        public Color LiverySecondary { get; set; } = new Color(0.18f, 0.18f, 0.20f);
        public string ModelPath { get; set; } = "";
        public Material FallbackMaterial { get; set; }
        public SurfaceTrailRibbon TrackTrail { get; set; }
        public ISeatInputSource InputSource { get; set; }
        public Camera3D Camera => _camera;
        /// <summary>Width over height of what the rider looks through, when it is not the whole viewport.</summary>
        public Func<float> ViewAspect { get; set; }
        private uint _riderViewLayers;

        private Node3D _riderDoll;
        private bool _riderOnOwnLayers;

        /// <summary>The rider in the saddle: the character model, sitting. With layers of its own (split screen) the cameras
        /// decide who sees it; without, it is seen only from the chase camera, never from the rider's own eyes.</summary>
        public void ShowRider(string modelPath, Material fallback, uint layers)
        {
            HideRider();
            _riderOnOwnLayers = layers != 0;
            // the eyes of the sitting figure where the first-person camera is
            _riderDoll = SeatedFigure.Attach(_bodyNode ?? (Node3D)this, modelPath, fallback, _riderOnOwnLayers ? layers : 1u,
                new Vector3(0f, Eye.Y - SeatedFigure.EyeHeight, 0.22f));
            ApplyCameraMode();
        }

        /// <summary>The rider's eyes, in the bike's space.</summary>
        private Vector3 Eye => new(0f, Style < 2 ? 1.34f : 1.44f, 0.14f);

        /// <summary>Where the chase camera hangs from the rider's eyes: right (over the shoulder), up, back.</summary>
        public Vector3 ChaseOffset { get; set; } = new(0.6f, 0.45f, 3.25f);

        public void HideRider()
        {
            if (_riderDoll != null && IsInstanceValid(_riderDoll)) _riderDoll.QueueFree();
            _riderDoll = null;
        }

        /// <summary>Split screen: the first-person arms are only for this rider's camera.</summary>
        public void SetRiderLayers(uint view)
        {
            _riderViewLayers = view;
            RenderLayers.Set(_firstPersonArms, view != 0 ? view : 1u);
        }

        public bool IsMounted { get; private set; }
        public bool IsCoasting { get; private set; }
        public bool IsBoosting { get; private set; }
        public bool IsBraking { get; private set; }
        public bool IsThirdPerson { get; private set; } = true;
        public bool IsNightOrIndoor { get; set; }
        public bool IsGrounded => IsOnFloor() || ProbeGroundNear();
        public float CurrentSpeed => _forwardSpeed;
        public float CurrentRpm { get; private set; }
        /// <summary>0 idle .. 1 redline, through four gears: what the engine is heard doing.</summary>
        public float Revs { get; private set; }
        public float Throttle { get; private set; }
        public float PitchVisualDeg { get; private set; }
        public float RollVisualDeg { get; private set; }
        public Vector3 HomePosition { get; set; }
        public float HomeHeadingRad { get; set; }
        public SeatInputState LastInputState { get; private set; }

        // World/controller integration delegates
        public Func<Vector3, Vector3, float, Vector3> EdgeVelocityLimiter { get; set; }
        public Func<Vector3, Vector3, float, float, float> OnCheckPlow { get; set; }
        public Func<float, float, float> GetGroundHeight { get; set; }
        public Func<Vector3, bool> IsSandAt { get; set; }
        public Action<float, bool, bool> OnVehicleTick { get; set; }
        public Action<Vector3, float> OnImpact { get; set; }
        public Action<Vector3, float, float> OnCrashDamage { get; set; }

        private CollisionShape3D _collider;
        private Node3D _visualRoot;
        private Node3D _bodyNode;
        private Node3D _steerPivot;
        private Node3D _frontWheel;
        private Node3D _rearWheel;
        private Transform3D _frontRest;
        private Transform3D _rearRest;
        private Basis _steerRest = Basis.Identity;   // the steering axis, raked as the forks are
        private Node3D _firstPersonArms;
        private Node3D _rightArmNode;
        private SpotLight3D _headlight;
        private readonly List<BaseMaterial3D> _lensMats = new();
        private readonly List<BaseMaterial3D> _tailMats = new();
        private Camera3D _camera;
        private CpuParticles3D _dustTrail;
        private StandardMaterial3D _dustMat;

        private float _forwardSpeed;
        private float _topCurrent;
        private float _steerSmooth;
        private float _wheelSpinDeg;
        private float _leanAngle;
        private float _slopePitch;
        private float _headLookYaw;
        private float _headLookPitch;
        private float _headLookIdle;
        private float _rideDip;
        private float _crashCooldown;
        private float _landCooldown;
        private float _prevVy;
        private bool _wasGrounded = true;
        private float _coastTimer;
        private Vector3 _coastVel;

        // RideHitWindow crash detection ring buffer
        private const int HistLen = 64;
        private const float RideHitWindow = 0.14f;
        private const float RideHitDrop = 8.0f;
        private readonly float[] _histT = new float[HistLen];
        private readonly float[] _histV = new float[HistLen];
        private int _histCount;
        private int _histHead;
        private float _simTime;

        private const float WheelBase = 1.44f;
        private const float WheelRadius = 0.34f;

        public override void _Ready()
        {
            InputSource ??= new KeyboardMouseSeatInputSource(0);
            _topCurrent = MaxSpeed;
            CurrentRpm = IdleRpm;
            FloorMaxAngle = Mathf.DegToRad(55f);
            FloorSnapLength = 0.45f;

            _collider = new CollisionShape3D
            {
                Name = "Collider",
                Shape = new BoxShape3D { Size = new Vector3(0.82f, 1.15f, 2.15f) },
                Position = new Vector3(0f, 0.58f, 0f)
            };
            AddChild(_collider);

            _visualRoot = new Node3D { Name = "Visual", Scale = Vector3.One * ModelScale };
            AddChild(_visualRoot);

            _bodyNode = new Node3D { Name = "Body" };
            _visualRoot.AddChild(_bodyNode);

            RebuildVisualMeshes();

            // what the rear wheel throws up on the sand: puffs that billow out and thin away behind
            _dustMat = SoftSprites.Material(new Color(0.94f, 0.83f, 0.66f, 0.36f));   // paler than the sand, or it does not show
            _dustTrail = new CpuParticles3D
            {
                Name = "SandDust",
                Emitting = false,
                Amount = 120,                    // close enough together to read as one cloud at full speed
                Lifetime = 1.3f,
                LifetimeRandomness = 0.3f,
                Position = new Vector3(0f, 0.2f, 0.9f),
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.2f,
                Direction = new Vector3(0f, 0.55f, 1f),
                Spread = 36f,
                InitialVelocityMin = 0.6f,
                InitialVelocityMax = 2.8f,
                Gravity = new Vector3(0f, -0.6f, 0f)
            };
            SoftSprites.Dress(_dustTrail, _dustMat, new Vector2(1.0f, 1.0f), 0.5f, 1.9f);
            // thick from the wheel itself: a slow fade-in would leave a gap of some metres at speed
            _dustTrail.ColorRamp = new Gradient
            {
                Offsets = new[] { 0f, 0.07f, 0.5f, 1f },
                Colors = new[] { new Color(1f, 1f, 1f, 0.75f), new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 0.5f), new Color(1f, 1f, 1f, 0f) }
            };
            _visualRoot.AddChild(_dustTrail);

            _camera = new Camera3D
            {
                Name = "BikeCamera",
                Current = false,
                Far = 1600f,
                Fov = BaseFovDeg,
                Scale = Handedness.Mirror
            };
            _visualRoot.AddChild(_camera);
            ApplyCameraMode();
        }

        private void RebuildVisualMeshes()
        {
            if (_bodyNode == null) return;
            foreach (Node child in _bodyNode.GetChildren())
                child.QueueFree();
            _lensMats.Clear();
            _tailMats.Clear();
            _frontWheel = _rearWheel = _steerPivot = null;
            _steerRest = Basis.Identity;

            var frameMat = new StandardMaterial3D
            {
                AlbedoColor = LiveryPrimary,
                Roughness = 0.34f,
                Metallic = 0.48f
            };

            // the models face -Z, the way the bike drives
            Node3D fbxBike = AssetLoader.InstantiateOrFallback(ModelPath, () => null, FallbackMaterial ?? frameMat);
            Vector3 leftGrip, rightGrip;
            if (fbxBike != null)
            {
                fbxBike.Name = "BikeModel";
                fbxBike.Scale = Handedness.Mirror;
                _bodyNode.AddChild(fbxBike);
                LightLamps(fbxBike);
                RigModel(fbxBike, out leftGrip, out rightGrip);
            }
            else BuildPlainBike(frameMat, out leftGrip, out rightGrip);

            BuildArms(leftGrip, rightGrip);

            _headlight = new SpotLight3D
            {
                Name = "Headlight",
                LightColor = new Color(1f, 0.93f, 0.80f),
                LightEnergy = 4.2f,
                SpotRange = 55f,
                SpotAngle = 34f,
                Position = new Vector3(0f, 0.94f, -0.88f),
                Visible = false
            };
            _bodyNode.AddChild(_headlight);
        }

        /// <summary>Steering and wheels of a model with parts named "steer", "forklow", "front", "rear" (and "needle"),
        /// each with its origin at its own pivot. The hands go on the "handgrip" surfaces of the bars.</summary>
        private void RigModel(Node3D model, out Vector3 leftGrip, out Vector3 rightGrip)
        {
            leftGrip = new Vector3(0.32f, 1.0f, -0.42f);     // the rider's left is +X (Handedness)
            rightGrip = new Vector3(-0.32f, 1.0f, -0.42f);
            var bars = model.GetNodeOrNull<MeshInstance3D>("steer");
            var front = model.GetNodeOrNull<Node3D>("front");
            var rear = model.GetNodeOrNull<Node3D>("rear");
            Transform3D toBody = model.Transform;
            if (rear != null)
            {
                _rearRest = toBody * rear.Transform;
                Hang(rear, _bodyNode, _rearRest);
                _rearWheel = rear;
            }
            if (bars == null || front == null) return;

            // the steering axis runs from the front hub up to the head of the bars
            Vector3 head = toBody * bars.Position, hub = toBody * front.Position;
            Vector3 axis = head - hub;
            _steerRest = new Basis(Vector3.Right, Mathf.Atan2(axis.Z, axis.Y));
            _steerPivot = new Node3D { Name = "SteerPivot", Transform = new Transform3D(_steerRest, head) };
            _bodyNode.AddChild(_steerPivot);
            Transform3D toPivot = _steerPivot.Transform.AffineInverse();

            GripCentres(bars, toBody * bars.Transform, ref leftGrip, ref rightGrip);
            bool gaugeOnBars = HasSurface(bars, "tachface");
            foreach (string name in new[] { "steer", "forklow", "front", "needle" })
            {
                var part = model.GetNodeOrNull<Node3D>(name);
                if (part == null || (name == "needle" && !gaugeOnBars)) continue;
                Transform3D local = toPivot * (toBody * part.Transform);
                Hang(part, _steerPivot, local);
                if (name == "front") { _frontWheel = part; _frontRest = local; }
            }
        }

        private static void Hang(Node3D part, Node3D under, Transform3D at)
        {
            part.GetParent().RemoveChild(part);
            under.AddChild(part);
            part.Transform = at;
        }

        private static bool HasSurface(MeshInstance3D mi, string material)
        {
            for (int s = 0; s < (mi.Mesh?.GetSurfaceCount() ?? 0); s++)
                if (mi.Mesh.SurfaceGetMaterial(s)?.ResourceName == material) return true;
            return false;
        }

        private static void GripCentres(MeshInstance3D bars, Transform3D toBody, ref Vector3 left, ref Vector3 right)
        {
            Vector3 lo0 = Vector3.One * 1e9f, hi0 = -lo0, lo1 = lo0, hi1 = hi0;
            for (int s = 0; s < (bars.Mesh?.GetSurfaceCount() ?? 0); s++)
            {
                if (bars.Mesh.SurfaceGetMaterial(s)?.ResourceName != "handgrip") continue;
                foreach (Vector3 v in bars.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                {
                    Vector3 p = toBody * v;
                    if (p.X > 0f) { lo0 = lo0.Min(p); hi0 = hi0.Max(p); }
                    else { lo1 = lo1.Min(p); hi1 = hi1.Max(p); }
                }
            }
            if (hi0.X > lo0.X) left = (lo0 + hi0) * 0.5f;
            if (hi1.X > lo1.X) right = (lo1 + hi1) * 0.5f;
        }

        /// <summary>The model's lamps get materials of their own, so that one bike's lights are not every bike's.</summary>
        private void LightLamps(Node node)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    string name = mi.Mesh.SurfaceGetMaterial(s)?.ResourceName;
                    bool lens = name == "lens", tail = name == "taillight";
                    if ((!lens && !tail) || mi.GetActiveMaterial(s) is not BaseMaterial3D shared) continue;
                    var own = (BaseMaterial3D)shared.Duplicate();
                    own.EmissionEnabled = true;
                    own.Emission = lens ? new Color(1f, 0.92f, 0.76f) : new Color(1f, 0.10f, 0.04f);
                    mi.SetSurfaceOverrideMaterial(s, own);
                    (lens ? _lensMats : _tailMats).Add(own);
                }
            foreach (Node child in node.GetChildren()) LightLamps(child);
        }

        /// <summary>Boxes and cylinders for a bike without a model.</summary>
        private void BuildPlainBike(StandardMaterial3D frameMat, out Vector3 leftGrip, out Vector3 rightGrip)
        {
            var secMat = new StandardMaterial3D { AlbedoColor = LiverySecondary, Roughness = 0.50f, Metallic = 0.35f };
            var darkMat = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.14f), Roughness = 0.75f };
            var lensMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.94f, 0.78f), EmissionEnabled = true, Emission = new Color(1f, 0.92f, 0.76f), EmissionEnergyMultiplier = 0.5f
            };
            var tailMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.82f, 0.08f, 0.05f), EmissionEnabled = true, Emission = new Color(1f, 0.10f, 0.04f), EmissionEnergyMultiplier = 0.2f
            };
            _lensMats.Add(lensMat);
            _tailMats.Add(tailMat);

            _bodyNode.AddChild(new MeshInstance3D
            {
                Name = "Chassis",
                Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.40f, 1.55f) },
                MaterialOverride = frameMat,
                Position = new Vector3(0f, 0.68f, 0f)
            });
            if (Style < 2)
            {
                _bodyNode.AddChild(new MeshInstance3D
                {
                    Name = "Fairing",
                    Mesh = new BoxMesh { Size = new Vector3(0.46f, 0.42f, 0.72f) },
                    MaterialOverride = secMat,
                    Position = new Vector3(0f, 0.85f, -0.45f)
                });
            }

            var wheelMesh = new CylinderMesh { TopRadius = WheelRadius, BottomRadius = WheelRadius, Height = 0.20f, RadialSegments = 16 };
            var rear = new Node3D { Name = "RearWheelPivot", Position = new Vector3(0f, WheelRadius, WheelBase * 0.5f) };
            rear.AddChild(new MeshInstance3D { Mesh = wheelMesh, MaterialOverride = darkMat, Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f) });
            _bodyNode.AddChild(rear);
            _rearWheel = rear;
            _rearRest = rear.Transform;

            _steerPivot = new Node3D { Name = "SteerPivot", Position = new Vector3(0f, 0.78f, -WheelBase * 0.44f) };
            _bodyNode.AddChild(_steerPivot);

            var front = new Node3D { Name = "FrontWheelPivot", Position = new Vector3(0f, WheelRadius - 0.78f, -WheelBase * 0.06f) };
            front.AddChild(new MeshInstance3D { Mesh = wheelMesh, MaterialOverride = darkMat, Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f) });
            _steerPivot.AddChild(front);
            _frontWheel = front;
            _frontRest = front.Transform;

            float barY = Style < 2 ? 0.14f : 0.24f;
            _steerPivot.AddChild(new MeshInstance3D
            {
                Name = "Handlebar",
                Mesh = new BoxMesh { Size = new Vector3(0.76f, 0.055f, 0.055f) },
                MaterialOverride = darkMat,
                Position = new Vector3(0f, barY, 0.02f)
            });
            leftGrip = _steerPivot.Transform * new Vector3(0.30f, barY, 0.02f);
            rightGrip = _steerPivot.Transform * new Vector3(-0.30f, barY, 0.02f);

            _bodyNode.AddChild(new MeshInstance3D
            {
                Name = "HeadlightLens",
                Mesh = new SphereMesh { Radius = 0.085f, Height = 0.12f },
                MaterialOverride = lensMat,
                Position = new Vector3(0f, 0.92f, -0.84f)
            });
            _bodyNode.AddChild(new MeshInstance3D
            {
                Name = "Taillight",
                Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.06f, 0.05f) },
                MaterialOverride = tailMat,
                Position = new Vector3(0f, 0.78f, 0.92f)
            });
        }

        /// <summary>1st-person sleeves and gloves: they turn with the bars, from the grips back to the shoulders.</summary>
        private void BuildArms(Vector3 leftGrip, Vector3 rightGrip)
        {
            _firstPersonArms = new Node3D { Name = "RiderArms", Visible = false };
            Node3D bars = _steerPivot ?? _bodyNode;
            bars.AddChild(_firstPersonArms);
            Transform3D toBars = (_steerPivot?.Transform ?? Transform3D.Identity).AffineInverse();
            var gloveMat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.13f, 0.11f), Roughness = 0.72f };
            var sleeveMat = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.22f, 0.20f), Roughness = 0.84f };
            for (int i = 0; i < 2; i++)
            {
                Vector3 grip = i == 0 ? leftGrip : rightGrip;
                // the shoulder on this side, a little below and behind the eyes
                Vector3 shoulder = new((i == 0 ? 0.2f : -0.2f), Eye.Y - 0.3f, Eye.Z + 0.14f);
                Vector3 back = shoulder - grip;
                float length = back.Length() * 0.8f;
                Vector3 along = back.Normalized();
                var arm = new Node3D { Name = i == 0 ? "LeftArm" : "RightArm", Transform = toBars * new Transform3D(Basis.Identity, grip) };
                arm.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.055f, Height = 0.09f }, MaterialOverride = gloveMat });
                arm.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.058f, BottomRadius = 0.038f, Height = length, RadialSegments = 10 },
                    MaterialOverride = sleeveMat,
                    Position = along * (length * 0.5f + 0.02f),
                    Quaternion = new Quaternion(Vector3.Up, along)
                });
                _firstPersonArms.AddChild(arm);
                if (i == 1) _rightArmNode = arm;
            }
            RenderLayers.Set(_firstPersonArms, _riderViewLayers != 0 ? _riderViewLayers : 1u);
        }

        public void SwapModel(string fbxPath)
        {
            ModelPath = fbxPath;
            RebuildVisualMeshes();
        }

        /// <summary>Degrees (up, right) added to the rider's view, e.g. by a gun's recoil.</summary>
        public Func<(float Up, float Right)> ViewKick { get; set; }

        public void SetRiderCamera(bool thirdPerson)
        {
            IsThirdPerson = thirdPerson;
            ApplyCameraMode();
        }

        public void ShowRightArm(bool show)
        {
            if (_rightArmNode != null)
                _rightArmNode.Visible = show;
        }

        private void ApplyCameraMode()
        {
            if (_camera != null)
            {
                if (IsThirdPerson) PoseChase();
                else PoseEye();
            }
            if (_firstPersonArms != null)
                _firstPersonArms.Visible = IsMounted && !IsThirdPerson;
            if (_riderDoll != null && IsInstanceValid(_riderDoll))
                _riderDoll.Visible = _riderOnOwnLayers || IsThirdPerson;
        }

        public void IgnoreBody(Node3D body, bool ignore)
        {
            if (body == null) return;
            if (ignore) AddCollisionExceptionWith(body);
            else RemoveCollisionExceptionWith(body);
        }

        /// <summary>A parked bike never sinks under the ground: its collision may not be streamed in yet.</summary>
        private void KeepAboveGround()
        {
            if (GetGroundHeight == null) return;
            Vector3 p = GlobalPosition;
            float ground = GetGroundHeight(p.X, p.Z);
            if (p.Y >= ground - 0.3f) return;
            GlobalPosition = new Vector3(p.X, ground + 0.05f, p.Z);
            Velocity = Vector3.Zero;
        }

        private bool ProbeGroundNear()
        {
            var space = GetWorld3D()?.DirectSpaceState;
            if (space == null) return _wasGrounded;
            using var q = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.45f, GlobalPosition + Vector3.Down * 0.45f);
            q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            return space.IntersectRay(q).Count > 0;
        }

        public void SetMounted(bool mounted)
        {
            IsMounted = mounted;
            IsCoasting = false;
            _histCount = 0;
            _histHead = 0;
            _crashCooldown = 0.25f;
            _headLookYaw = 0f;
            _headLookPitch = 0f;
            if (_collider != null) _collider.Disabled = false;
            if (_camera != null) _camera.Current = mounted;
            if (_firstPersonArms != null) _firstPersonArms.Visible = mounted && !IsThirdPerson;
            if (!mounted)
            {
                TrackTrail?.LiftChannel(0);
                TrackTrail?.LiftChannel(1);
            }
        }

        public void Park(Vector3 pos, float headingRad)
        {
            IsMounted = false;
            IsCoasting = false;
            _forwardSpeed = 0f;
            Velocity = Vector3.Zero;
            GlobalPosition = pos;
            Rotation = new Vector3(0f, headingRad, 0f);
            PitchVisualDeg = 0f;
            _slopePitch = _leanAngle = 0f;
            RollVisualDeg = -7f;   // on its stand, tipped to its left (positive tips it right: Handedness)
            if (_bodyNode != null) _bodyNode.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(RollVisualDeg));
            if (_steerPivot != null) _steerPivot.Basis = _steerRest * new Basis(Vector3.Up, Mathf.DegToRad(-12f));
            if (_collider != null) _collider.Disabled = false;
            if (_camera != null) _camera.Current = false;
            if (_firstPersonArms != null) _firstPersonArms.Visible = false;
            TrackTrail?.LiftChannel(0);
            TrackTrail?.LiftChannel(1);
        }

        public void BeginCoast(Vector3 pos, float headingRad, Vector3 velocity)
        {
            IsMounted = false;
            IsCoasting = true;
            _coastTimer = 0f;
            _coastVel = new Vector3(velocity.X, 0f, velocity.Z);
            _forwardSpeed = _coastVel.Length();
            GlobalPosition = pos;
            Rotation = new Vector3(0f, headingRad, 0f);
            if (_collider != null) _collider.Disabled = false;
            if (_camera != null) _camera.Current = false;
            if (_firstPersonArms != null) _firstPersonArms.Visible = false;
        }

        public void CarryBy(Vector3 delta)
        {
            if (IsMounted || IsCoasting) return;
            GlobalPosition += delta;
        }

        public override void _Input(InputEvent @event)
        {
            if (!IsMounted) return;
            if (InputSource is KeyboardMouseSeatInputSource km)
                km.HandleInput(@event);
        }

        // per frame, like the rider on foot: the camera rides on it
        public override void _Process(double delta)
        {
            float dt = Mathf.Min((float)delta, 0.05f);
            if (_crashCooldown > 0f) _crashCooldown -= dt;
            if (_landCooldown > 0f) _landCooldown -= dt;

            if (IsCoasting && !IsMounted)
            {
                TickCoast(dt);
                UpdateLights(false, false);
                return;
            }

            if (!IsMounted)
            {
                if (_forwardSpeed > 0.01f)
                    _forwardSpeed = Mathf.MoveToward(_forwardSpeed, 0f, 18f * dt);
                if (!IsOnFloor())
                {
                    Vector3 v = Velocity;
                    v.Y = Mathf.Max(v.Y - Gravity * dt, -30f);
                    Velocity = v;
                    MoveAndSlide();
                    KeepAboveGround();
                }
                UpdateLights(false, false);
                return;
            }

            InputSource ??= new KeyboardMouseSeatInputSource(0);
            SeatInputState input = InputSource.Sample(dt);
            LastInputState = input;
            InputSource.NotifyFrameConsumed();

            if (input.CameraTogglePressed)
                SetRiderCamera(!IsThirdPerson);

            // Head look
            Vector2 look = input.Look(dt);
            if (look.LengthSquared() > 0f)
            {
                _headLookYaw = Mathf.Clamp(_headLookYaw + look.X, -1.75f, 1.75f);
                _headLookPitch = Mathf.Clamp(_headLookPitch + look.Y, -0.85f, 0.85f);
                _headLookIdle = 0f;
            }
            else
            {
                _headLookIdle += dt;
                if (_headLookIdle > 1.2f && Mathf.Abs(_forwardSpeed) > 3f)
                    _headLookYaw = Mathf.MoveToward(_headLookYaw, 0f, 1.6f * dt);
            }

            float throttle = Mathf.Clamp(input.Move.Y, -1f, 1f);
            float steerIn = Mathf.Clamp(input.Move.X, -1f, 1f); // a positive turn is to the right: Handedness
            bool boostKey = input.BikeBoostHeld || input.SprintHeld;
            bool handbrake = input.BikeBrakeHeld || input.JumpHeld;

            bool grounded = IsOnFloor();
            Vector3 vel = Velocity;
            Vector3 fwd = -Transform.Basis.Z;
            fwd.Y = 0f;
            fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Forward;
            Vector3 right = new Vector3(-fwd.Z, 0f, fwd.X);

            float along = new Vector3(vel.X, 0f, vel.Z).Dot(fwd);
            float lat = new Vector3(vel.X, 0f, vel.Z).Dot(right);

            float topGoal = boostKey && throttle > 0.1f ? BoostSpeed : MaxSpeed;
            _topCurrent = Mathf.MoveToward(_topCurrent, topGoal, (topGoal > _topCurrent ? 5f : 9f) * dt);

            bool braking = false;
            if (grounded)
            {
                if (throttle > 0.05f)
                {
                    if (along < -0.3f) { along = Mathf.MoveToward(along, 0f, 16f * BrakeMult * dt); braking = true; }
                    else along += Acceleration * AccelMult * throttle * Mathf.Clamp(1f - along / Mathf.Max(1f, _topCurrent), 0f, 1f) * dt;
                }
                else if (throttle < -0.05f)
                {
                    if (along > 0.6f) { along = Mathf.MoveToward(along, 0f, BrakeDecel * BrakeMult * -throttle * dt); braking = true; }
                    else along = Mathf.MoveToward(along, -ReverseSpeed, 4.5f * -throttle * dt);
                }
                else
                {
                    along = Mathf.MoveToward(along, 0f, (1.4f + 0.006f * along * along) * dt);
                }

                if (handbrake)
                {
                    along = Mathf.MoveToward(along, 0f, 20f * BrakeMult * dt);
                    braking = braking || along > 1f;
                }
                if (along > _topCurrent)
                    along = Mathf.MoveToward(along, _topCurrent, 6f * dt);
            }

            float rate = Mathf.Abs(steerIn) > Mathf.Abs(_steerSmooth) ? 4.2f : 7f;
            _steerSmooth = Mathf.MoveToward(_steerSmooth, steerIn, rate * dt);
            float sp = Mathf.Abs(along);
            float turn = Mathf.Lerp(2.3f, 0.55f, Mathf.Pow(Mathf.Clamp(sp / Mathf.Max(1f, MaxSpeed), 0f, 1f), 0.8f)) * TurnMult;
            float omega = _steerSmooth * turn * Mathf.Clamp(sp / 1.8f, 0f, 1f) * (along < 0f ? -1f : 1f) * (grounded ? 1f : 0.15f);
            if (handbrake && grounded && sp > 4f) omega *= 1.4f;

            Vector3 hv = fwd * along + right * lat;
            RotateY(omega * dt);
            fwd = -Transform.Basis.Z;
            fwd.Y = 0f;
            fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Forward;
            right = new Vector3(-fwd.Z, 0f, fwd.X);

            along = hv.Dot(fwd);
            lat = hv.Dot(right) * Mathf.Exp(-(grounded ? (handbrake ? 1.2f : 9f) : 0.15f) * dt);
            hv = fwd * along + right * lat;

            if (grounded && EdgeVelocityLimiter != null)
            {
                Vector3 limited = EdgeVelocityLimiter(GlobalPosition, hv, dt);
                hv = new Vector3(limited.X, 0f, limited.Z);
                along = hv.Dot(fwd);
            }

            if (OnCheckPlow != null && sp >= 5.5f && along >= -0.5f)
            {
                float lossFrac = OnCheckPlow(GlobalPosition, hv.Normalized(), sp, dt);
                if (lossFrac > 0f)
                {
                    hv *= Mathf.Clamp(1f - lossFrac, 0.4f, 1f);
                    along = hv.Dot(fwd);
                    _rideDip = Mathf.Max(_rideDip, 0.05f);
                }
            }

            _prevVy = vel.Y;
            vel.X = hv.X;
            vel.Z = hv.Z;
            vel.Y = grounded ? -4f : Mathf.Max(vel.Y - Gravity * dt, -30f);

            Vector3 pBefore = GlobalPosition;
            Velocity = vel;
            MoveAndSlide();

            Vector3 av = (GlobalPosition - pBefore) / Mathf.Max(dt, 1e-4f);
            av.Y = 0f;
            bool nowGrounded = IsOnFloor();

            // Crash impact window detection (RideHitWindow = 0.14s, RideHitDrop = 8 m/s)
            float afterAlong = av.Dot(fwd);
            _simTime += dt;
            float vTop = afterAlong;
            for (int i = 1; i <= _histCount; i++)
            {
                int hk = (_histHead - i + HistLen) % HistLen;
                if (_simTime - _histT[hk] > RideHitWindow) break;
                if (_histV[hk] > vTop) vTop = _histV[hk];
            }
            _histT[_histHead] = _simTime;
            _histV[_histHead] = afterAlong;
            _histHead = (_histHead + 1) % HistLen;
            if (_histCount < HistLen) _histCount++;

            float speedDrop = vTop - afterAlong;
            if (vTop > RideHitDrop && speedDrop > RideHitDrop && _crashCooldown <= 0f)
            {
                _histCount = 0;
                _crashCooldown = 0.8f;
                float dmg = Mathf.Min(45f, (speedDrop - 8f) * 2.4f);
                _rideDip = Mathf.Max(_rideDip, 0.14f);
                ImpactDust(Mathf.Clamp((speedDrop - 8f) / 14f, 0f, 1f));
                OnImpact?.Invoke(GlobalPosition, Mathf.Clamp((speedDrop - 8f) / 14f, 0f, 1f));
                if (dmg > 3f) OnCrashDamage?.Invoke(GlobalPosition - fwd * 2f, dmg, speedDrop);
            }

            if (nowGrounded && !_wasGrounded && _prevVy < -6.5f && _landCooldown <= 0f)
            {
                _landCooldown = 0.4f;
                float hard = Mathf.Clamp((-_prevVy - 6.5f) / 14f, 0f, 1f);
                _rideDip = Mathf.Max(_rideDip, 0.04f + 0.2f * hard);
                ImpactDust(hard);
                OnImpact?.Invoke(GlobalPosition, hard * 0.8f);
                if (_prevVy < -15f)
                    OnCrashDamage?.Invoke(GlobalPosition + Vector3.Up, (-_prevVy - 15f) * 4f, -_prevVy);
            }
            _wasGrounded = nowGrounded;

            _forwardSpeed = new Vector3(Velocity.X, 0f, Velocity.Z).Dot(fwd);
            IsBoosting = boostKey && throttle > 0.1f && _topCurrent > MaxSpeed + 0.5f;
            IsBraking = braking;

            Throttle = Mathf.Clamp(throttle, 0f, 1f);
            // the gears are counted against each machine's own top speed (23 m/s is the reference)
            float revsTarget = TargetRevs(Mathf.Abs(_forwardSpeed) * 23f / Mathf.Max(1f, MaxSpeed), Throttle, nowGrounded);
            Revs = Mathf.MoveToward(Revs, revsTarget, (revsTarget > Revs ? 2.6f : 1.7f) * dt);
            CurrentRpm = Mathf.Lerp(IdleRpm, RedlineRpm * 0.95f, Revs);

            UpdateVisualPose(fwd, nowGrounded, _steerSmooth, handbrake, dt);
            UpdateCameraEffects(dt, Mathf.Abs(_forwardSpeed));
            UpdateLights(true, braking);
            UpdateTrailAndDust(fwd, nowGrounded, handbrake, IsBoosting);

            OnVehicleTick?.Invoke(Mathf.Abs(_forwardSpeed), IsBoosting, IsBraking);
        }

        /// <summary>Four gears: the revs climb in the gear and drop at the change; they race when the wheels are off the ground.</summary>
        private static float TargetRevs(float speed, float throttle, bool grounded)
        {
            float low, high;
            if (speed < 5.5f) { low = 0f; high = 5.5f; }
            else if (speed < 11f) { low = 5.5f; high = 11f; }
            else if (speed < 17f) { low = 11f; high = 17f; }
            else { low = 17f; high = 31f; }
            float revs = Mathf.Lerp(0.22f, 0.92f, Mathf.Clamp((speed - low) / (high - low), 0f, 1f));
            if (throttle < 0.05f) revs -= 0.12f;
            if (speed < 0.4f) revs = 0.12f + 0.55f * throttle;
            if (!grounded) revs = Mathf.Max(revs, 0.85f);
            return revs;
        }

        private void TickCoast(float dt)
        {
            _coastTimer += dt;
            float speed = _coastVel.Length();
            Vector3 fwd = -Transform.Basis.Z;
            fwd.Y = 0f;
            fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Forward;
            Vector3 dir = speed > 0.01f ? _coastVel / speed : fwd;

            if (IsOnFloor()) speed = Mathf.Max(0f, speed - (6f + 0.20f * speed) * dt);
            _coastVel = dir * speed;
            _forwardSpeed = speed;

            float vy = IsOnFloor() ? -2f : Mathf.Max(Velocity.Y - Gravity * dt, -30f);
            Velocity = new Vector3(_coastVel.X, vy, _coastVel.Z);
            MoveAndSlide();

            if (IsOnWall() && speed > 5f)
            {
                ImpactDust(Mathf.Clamp((speed - 4f) / 16f, 0f, 1f));
                OnImpact?.Invoke(GlobalPosition, Mathf.Clamp((speed - 4f) / 16f, 0f, 1f));
                speed = 0f;
                _coastVel = Vector3.Zero;
            }
            UpdateVisualPose(fwd, IsOnFloor(), 0f, false, dt);
            UpdateTrailAndDust(fwd, IsOnFloor(), false, false);

            // 12 s: wedged somewhere without a floor, it can still be got on again
            if ((IsOnFloor() && (speed < 0.6f || _coastTimer >= 4.5f)) || _coastTimer >= 12f)
                Park(GlobalPosition, Rotation.Y);
            else
                KeepAboveGround();
        }

        private void UpdateVisualPose(Vector3 fwd, bool grounded, float steer, bool handbrake, float dt)
        {
            float targetLean = steer * Mathf.Clamp(Mathf.Abs(_forwardSpeed) / 11f, 0f, 1f) * (handbrake ? 0.52f : 0.36f) * (grounded ? 1f : 0.3f);
            _leanAngle = Mathf.Lerp(_leanAngle, targetLean, Mathf.Clamp(dt * 8f, 0f, 1f));

            float targetPitch = 0f;
            if (grounded)
            {
                Vector3 n = GetFloorNormal();
                float fwdSlope = n.Dot(fwd);
                targetPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(-fwdSlope, -0.7f, 0.7f)), -0.55f, 0.55f);
            }
            else
            {
                float hs = new Vector2(Velocity.X, Velocity.Z).Length();
                targetPitch = Mathf.Clamp(Mathf.Atan2(Velocity.Y, Mathf.Max(hs, 2f)), -0.60f, 0.60f);
            }
            _slopePitch = Mathf.Lerp(_slopePitch, targetPitch, Mathf.Clamp(dt * 10f, 0f, 1f));

            PitchVisualDeg = Mathf.RadToDeg(_slopePitch);
            RollVisualDeg = Mathf.RadToDeg(_leanAngle);

            if (_bodyNode != null)
                _bodyNode.Rotation = new Vector3(_slopePitch, 0f, _leanAngle);

            if (_steerPivot != null)
                _steerPivot.Basis = _steerRest * new Basis(Vector3.Up, steer * Mathf.DegToRad(28f));

            _wheelSpinDeg = Mathf.PosMod(_wheelSpinDeg - (_forwardSpeed / WheelRadius) * Mathf.RadToDeg(dt), 360f);
            var spin = new Basis(Vector3.Right, Mathf.DegToRad(_wheelSpinDeg));   // about the axle
            if (_frontWheel != null) _frontWheel.Transform = new Transform3D(spin * _frontRest.Basis, _frontRest.Origin);
            if (_rearWheel != null) _rearWheel.Transform = new Transform3D(spin * _rearRest.Basis, _rearRest.Origin);
        }

        private void UpdateCameraEffects(float dt, float horizSpeed)
        {
            if (_camera == null) return;
            _rideDip = Mathf.MoveToward(_rideDip, 0f, 0.7f * dt);
            float open = Mathf.Clamp(horizSpeed / Mathf.Max(1f, BoostSpeed), 0f, 1f) * 10f;
            float targetFov = Mathf.Min(BaseFovDeg + open, 86f);
            if (ViewAspect != null) targetFov = PlayerRig.ViewFieldMoving(PlayerRig.ViewFieldStanding(BaseFovDeg, ViewAspect()), open, ViewAspect());
            _camera.Fov = Mathf.Lerp(_camera.Fov, targetFov, Mathf.Clamp(dt * 8f, 0f, 1f));

            if (IsThirdPerson) PoseChase();
            else PoseEye();
        }

        /// <summary>Third person: the camera swings round the rider's eyes with the look, so one can look about and aim,
        /// and it is pulled in short of walls and ground.</summary>
        private void PoseChase()
        {
            (float up, float right) = ViewKick?.Invoke() ?? (0f, 0f);
            float yaw = _headLookYaw + Mathf.DegToRad(right), pitch = _headLookPitch + Mathf.DegToRad(up);
            Vector3 at = Eye + Basis.FromEuler(new Vector3(pitch, yaw, 0f)) * (ChaseOffset * Handedness.Mirror);
            if (IsInsideTree() && _camera.IsInsideTree() && _camera.GetParent() is Node3D mount)
            {
                Vector3 from = mount.ToGlobal(Eye);
                using var ray = PhysicsRayQueryParameters3D.Create(from, mount.ToGlobal(at));
                var through = new Godot.Collections.Array<Rid> { GetRid() };
                for (int tries = 0; tries < 4; tries++)
                {
                    ray.Exclude = through;
                    var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
                    if (hit.Count == 0) break;
                    if (hit["collider"].AsGodotObject() is CharacterBody3D passerby) { through.Add(passerby.GetRid()); continue; }
                    at = mount.ToLocal(hit["position"].AsVector3().MoveToward(from, 0.25f));
                    break;
                }
            }
            _camera.Position = at;
            _camera.Rotation = new Vector3(Mathf.DegToRad(-8f) + pitch, yaw, 0f);
        }

        /// <summary>First person: the eye goes where the machine takes it, so the bars stay under the rider in a lean and on
        /// a slope; the head follows only half of the pitch and the roll, and looks round on top of that.</summary>
        private void PoseEye()
        {
            Basis body = _bodyNode?.Basis ?? Basis.Identity;
            _camera.Position = body * Eye + Vector3.Down * _rideDip;
            Basis half = Basis.FromEuler(new Vector3(_slopePitch * 0.5f, 0f, _leanAngle * 0.5f));
            (float up, float right) = ViewKick?.Invoke() ?? (0f, 0f);
            var head = new Vector3(_headLookPitch + Mathf.DegToRad(up), _headLookYaw + Mathf.DegToRad(right), 0f);
            _camera.Rotation = (half * Basis.FromEuler(head)).GetEuler();
        }

        private void UpdateLights(bool mounted, bool braking)
        {
            bool headOn = mounted && IsNightOrIndoor;
            if (_headlight != null && _headlight.Visible != headOn)
                _headlight.Visible = headOn;
            foreach (BaseMaterial3D lens in _lensMats)
                lens.EmissionEnergyMultiplier = headOn ? 2.4f : 0.4f;
            foreach (BaseMaterial3D tail in _tailMats)
                tail.EmissionEnergyMultiplier = mounted ? (braking ? 2.6f : (IsNightOrIndoor ? 1.3f : 0.7f)) : 0.12f;
        }

        // a hard knock on the sand lifts a cloud
        private void ImpactDust(float strength)
        {
            if (!IsInsideTree() || (IsSandAt != null && !IsSandAt(GlobalPosition))) return;
            var cloud = new CpuParticles3D
            {
                OneShot = true,
                Explosiveness = 0.95f,
                Amount = 6 + Mathf.RoundToInt(14f * strength),
                Lifetime = 1.0f + 0.6f * strength,
                Direction = Vector3.Up,
                Spread = 75f,
                InitialVelocityMin = 1.2f + 1.2f * strength,
                InitialVelocityMax = 2.4f + 3.2f * strength,
                Gravity = new Vector3(0f, -1.6f, 0f),
                TopLevel = true
            };
            SoftSprites.Dress(cloud, _dustMat, new Vector2(1.1f, 1.1f), 0.3f, 1.4f);
            AddChild(cloud);
            cloud.GlobalPosition = GlobalPosition + Vector3.Up * 0.12f;
            cloud.Emitting = true;
            GetTree().CreateTimer(cloud.Lifetime + 0.3).Timeout += () => { if (IsInstanceValid(cloud)) cloud.QueueFree(); };
        }

        /// <summary>The ground under a wheel, <paramref name="reach"/> along the flat from the middle: on a slope it is not
        /// at the height of the middle.</summary>
        private Vector3 WheelContact(Vector3 reach, Vector3 normal)
        {
            if (normal.Y > 0.2f) reach.Y = -(normal.X * reach.X + normal.Z * reach.Z) / normal.Y;
            return GlobalPosition + reach;
        }

        private void UpdateTrailAndDust(Vector3 fwd, bool grounded, bool handbrake, bool boosting)
        {
            float hs = new Vector2(Velocity.X, Velocity.Z).Length();
            bool onSand = grounded && (IsSandAt == null || IsSandAt(GlobalPosition));
            bool movingOnSand = onSand && hs > 1.2f;

            if (_dustTrail != null)
            {
                _dustTrail.Emitting = onSand && hs > 3.2f;
                float lit = IsNightOrIndoor ? 0.45f : 1f;
                _dustMat.AlbedoColor = new Color(0.94f * lit, 0.83f * lit, 0.66f * lit, 0.36f);
            }

            if (TrackTrail != null)
            {
                if (movingOnSand)
                {
                    Vector3 n = grounded ? GetFloorNormal() : Vector3.Up;
                    float depth = Mathf.Clamp(0.35f + 0.35f * (hs / Mathf.Max(1f, MaxSpeed)) + (handbrake ? 0.35f : 0f) + (boosting ? 0.15f : 0f), 0f, 1f);
                    Vector3 halfBase = fwd * (WheelBase * 0.5f);
                    TrackTrail.RecordWheel(0, WheelContact(-halfBase, n), n, depth, 0.15f);
                    TrackTrail.RecordWheel(1, WheelContact(halfBase, n), n, depth * 0.8f, 0.12f);
                }
                else
                {
                    TrackTrail.LiftChannel(0);
                    TrackTrail.LiftChannel(1);
                }
            }
        }
    }
}
