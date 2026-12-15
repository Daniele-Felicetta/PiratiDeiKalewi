using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable seat-scoped first/third-person CharacterBody3D explorer with full parkour
    /// (wall climb, corner wrap, window entry, mantle/vault, crouch-slide, wingsuit, grapple reel,
    /// island rope climb), SwimMotor, ParkourHands viewmodel + fabric wings, ViewField FOV curves,
    /// motion event callbacks, 18 km world-boundary clamp, and under-terrain recovery.
    /// Self-contained &amp; engine-free.
    /// </summary>
    public partial class PlayerRig : CharacterBody3D
    {
        [Export] public float WalkSpeed { get; set; } = 7.5f;
        [Export] public float SprintSpeed { get; set; } = 16.0f;
        [Export] public float CrouchSpeed { get; set; } = 4.2f;
        [Export] public float JumpVelocity { get; set; } = 6.2f;
        [Export] public float Gravity { get; set; } = 18.0f;
        /// <summary>The pace in water that reaches the legs but is not deep enough to swim in.</summary>
        [Export] public float WadeSpeedMultiplier { get; set; } = 1f;
        /// <summary>Slows or quickens walking, sprinting and crouching (a heavy gun, aiming, a sedative).</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>How tall the body stands right now (lower when crouched).</summary>
        public float BodyHeight => _capsule?.Height ?? StandHeight;
        [Export] public float MouseSensitivity { get; set; } = 0.0022f;
        /// <summary>On the ground: the speed gained a second, in target speeds (a start takes a twentieth of a second),
        /// how fast one coasts to a stop (a share of the speed a second), the little push left in the air, and the
        /// height of a ledge one just walks up.</summary>
        [Export] public float GroundAccel { get; set; } = 20f;
        [Export] public float GroundFriction { get; set; } = 8.5f;
        [Export] public float AirAccel { get; set; } = 6f;
        [Export] public float StepHeight { get; set; } = 0.3f;
        /// <summary>How fast (m/s a second) a body walking faster than its pace slows down to it.</summary>
        [Export] public float OverspeedBrake { get; set; } = 11f;
        [Export] public float BaseFovDeg { get; set; } = 70f;
        [Export] public float AdsFovDeg { get; set; } = 52f;
        /// <summary>Field of view through a magnifying sight (0 = not looking through one), set by the weapon controller.</summary>
        public float ScopedFovDeg { get; set; }
        /// <summary>Whether the weapon is being aimed; without a weapon controller the aim button decides.</summary>
        public bool? AimOverride { get; set; }
        [Export] public float WorldRadius { get; set; } = 18000f;

        public Camera3D Camera => _camera;
        public Node3D Head => _head;
        public ParkourMotor Parkour { get; } = new ParkourMotor();
        public SwimMotor Swim { get; } = new SwimMotor();

        public bool IsClimbing
        {
            get => _legacyRopeClimbing || Parkour.OnRope;
            set => _legacyRopeClimbing = value;
        }
        public bool IsSwimming => Swim.IsSwimming;
        /// <summary>Both hands taken (swimming, climbing, gliding): no weapon.</summary>
        public bool HandsBusy => Swim.IsSwimming || Parkour.ParkourHandsBusy;
        public bool IsUnderwater => Swim.IsUnderwater;
        public bool IsGliding => Parkour.IsGliding;
        public bool IsWallClimbing => Parkour.OnClimbWall;
        public bool IsMantling => Parkour.Mantling;
        public bool IsSliding => Parkour.IsSliding;
        public bool IsGrappling => Parkour.GrappleLive;
        public bool IsThirdPerson => _thirdPerson;
        public bool IsPlayerActive => _active;
        public SeatInputState LastInputState { get; private set; }

        public ISeatInputSource InputSource { get; set; }
        /// <summary>The keyboard is this rig's: the Alt grapple is read from the keys, not from the seat input.</summary>
        public bool KeyboardExtras { get; set; } = true;
        /// <summary>Width over height of what this player looks through, when it is not the whole viewport.</summary>
        public Func<float> ViewAspect { get; set; }
        public Func<Vector3, float?> GetWaterSurfaceY { get; set; }
        /// <summary>A swimmer's arm for the first-person hands: from the arm (0 left, 1 right), the stroke's phase, the effort
        /// (0..1) and how far under the water the body is (0..1), the wrist from a shoulder at the water, the way the palm
        /// faces and the way the elbow points, each as (out from the middle of the body, up, forward). Null: a plain stroke.</summary>
        public Func<int, float, float, float, (Vector3 wrist, Vector3 palm, Vector3 elbow)> SwimArm { get; set; }
        /// <summary>How well the feet hold the ground here: 1 normal, lower on something slippery.</summary>
        public Func<float> Traction { get; set; }
        /// <summary>Something else keeps the run from starting (an eye held to a strong scope).</summary>
        public Func<bool> SprintBlocked { get; set; }
        /// <summary>Running: forward, standing, out of the water.</summary>
        public bool IsSprinting { get; private set; }
        /// <summary>How far out to the side one leans now: -1 left, +1 right.</summary>
        public float Lean { get; private set; }
        private const float LeanAngleDeg = 26f, LeanSlide = 0.11f, LeanRollDeg = 19f, LeanPivot = 0.88f, LeanSpeed = 9f;
        public Func<float, float, float> GetGroundHeight { get; set; }
        /// <summary>Places that really lie under the ground (cellars, caves): there nobody is lifted back onto it.</summary>
        public Func<Vector3, bool> IsBelowGroundPlace { get; set; }
        public Func<bool> IsExternalOverrideActive { get; set; }
        /// <summary>What the weapon's kick adds to the view right now, in degrees (up, to the right).</summary>
        public Func<(float Up, float Right)> ViewKick { get; set; }
        /// <summary>How much the view sways with the steps (0..1).</summary>
        public float MotionIntensity { get; set; } = 1f;
        /// <summary>0 from the hip, 1 aimed: aiming steadies the view.</summary>
        public Func<float> AimBlend { get; set; }
        private float _bobPhase;
        /// <summary>Where the stride is, for whatever sways with the steps: a foot lands at every half turn.</summary>
        public float BobPhase => _bobPhase;
        private float _coyote, _jumpWanted;   // a jump asked just before landing, or just after the edge, still happens
        private float _stepGlide;             // the eye catching up with a ledge walked up or down
        /// <summary>Free flight: jump goes up, crouch goes down, no gravity.</summary>
        public bool Flying { get; set; }
        public float FlySpeed { get; set; } = 12f;
        public IRopeHost RopeHost { get; set; }
        /// <summary>More ropes the grapple can bite besides <see cref="RopeHost"/>: the one aimed at is taken.</summary>
        public IReadOnlyList<IRopeHost> OtherRopes { get; set; }
        public string BodyModelPath { get; set; } = "";
        public Material BodyFallbackMaterial { get; set; }

        // Engine-free telemetry & VFX/Audio callbacks (wired by DesertPrototype)
        public Action<Vector3, bool> OnFootstep { get; set; }
        public Action<Vector3, float> OnLanded { get; set; }
        public Action<Vector3, bool> OnSwimStroke { get; set; }
        public Action<bool, float> OnGlideChanged { get; set; }
        public Action<bool> OnGrappleChanged { get; set; }
        public Action OnGrappleShot { get; set; }
        public Action<Vector3> OnGrappleBit { get; set; }
        public Action<Vector3, float> OnSlideDust { get; set; }
        public Action<string, string> OnBoundaryNotice { get; set; }

        private Node3D _head;
        private Camera3D _camera;
        private Node3D _bodyVisual;
        private CollisionShape3D _collider;
        private CapsuleShape3D _capsule;

        private Node3D _handsRoot;
        private Node3D _leftHand;
        private Node3D _rightHand;
        private MeshInstance3D _leftSleeve, _rightSleeve;   // the old straight forearms, when the sleeve model is missing
        private FreeSleeve _leftArm, _rightArm;
        private readonly Vector3[] _gloveWrist = new Vector3[2], _elbows = new Vector3[2];
        private const string FreeSleevePath = "res://assets/Models/Mani/libera/manica_libera.fbx";
        private MeshInstance3D _leftWing;
        private MeshInstance3D _rightWing;
        private GrappleGear _gear;
        private StandardMaterial3D _wingMat;

        private bool _thirdPerson;
        private bool _active = true;
        private bool _legacyRopeClimbing;
        private float _pitch;
        private int _lastFoot;
        private float _edgeWarnCooldown;
        private float _cameraKickPitch;
        private float _cameraKickRoll;
        private bool _altGrappleEdge;
        private bool _prevAltDown;
        private float _eyeHeight = 1.62f;

        private const float StandHeight = 1.75f;
        private const float CrouchHeight = 1.08f;
        private const float StandEye = 1.62f;
        private const float CrouchEye = 0.96f;

        /// <summary>Another character: swaps the body seen in third person.</summary>
        public void SetBody(string modelPath)
        {
            if (modelPath == BodyModelPath) return;
            BodyModelPath = modelPath;
            if (_bodyVisual == null) return;   // _Ready builds it
            _bodyVisual.QueueFree();
            BuildBody();
        }

        private void BuildBody()
        {
            _bodyVisual = AssetLoader.InstantiateOrFallback(BodyModelPath, () => new MeshInstance3D
            {
                Name = "BodyMesh",
                Mesh = new CapsuleMesh { Radius = 0.36f, Height = 1.72f },
                Position = new Vector3(0f, 0.86f, 0f)
            }, BodyFallbackMaterial);
            _bodyVisual.Visible = _thirdPerson || BodyShownToOthers;
            _bodyVisual.Scale = Handedness.Mirror;
            // the models face +Z, the player looks along -Z
            if (ResourceLoader.Exists(BodyModelPath)) _bodyVisual.RotateY(Mathf.Pi);
            _standingBody = _bodyVisual.Transform;
            AddChild(_bodyVisual);
            _bodyPose = HumanPose.For(_bodyVisual);
            _bodyPose?.Carry(_heldWeapon);
            _bodyPose?.Step(0f, false, 0f);
            LayBody();
            ApplyRenderLayers();
        }

        private Transform3D _standingBody;
        private uint _viewLayers, _bodyLayers;

        /// <summary>Split screen: the body is always there for the other cameras, and each camera's cull mask hides
        /// its own player's body (in first person) and the other players' hands.</summary>
        public bool BodyShownToOthers => _bodyLayers != 0;

        public void SetRenderLayers(uint view, uint body)
        {
            _viewLayers = view;
            _bodyLayers = body;
            if (_bodyVisual != null) _bodyVisual.Visible = _thirdPerson || BodyShownToOthers;
            ApplyRenderLayers();
        }

        private void ApplyRenderLayers()
        {
            RenderLayers.Set(_bodyVisual, _bodyLayers != 0 ? _bodyLayers : 1u);
            RenderLayers.Set(_handsRoot, _viewLayers != 0 ? _viewLayers : 1u);
        }

        /// <summary>On the ground, out of the fight: crawling, eyes low, the body lying down.</summary>
        public bool Downed { get; private set; }
        public const float CrawlSpeed = 0.85f;
        private const float DownedEye = 0.55f;

        public void SetDowned(bool downed)
        {
            if (Downed == downed) return;
            Downed = downed;
            if (downed) Parkour.ResetAll();
            LayBody();
        }

        private void LayBody()
        {
            if (_bodyVisual == null) return;
            _bodyVisual.Transform = Downed
                ? new Transform3D(new Basis(Vector3.Right, -Mathf.Pi * 0.5f), new Vector3(0f, 0.22f, 0.8f)) * _standingBody
                : _lie != 0f ? Lain(_lie) * _standingBody : _standingBody;
        }

        // how far forward the body seen from outside is laid (radians, negative: the head forward): flat in a wingsuit,
        // forward in the water as the stroke quickens, upright on its feet
        private float _lie;
        private const float LiePivot = 1.3f;

        private static Transform3D Lain(float angle)
        {
            var pivot = new Vector3(0f, LiePivot, 0f);
            var turn = new Basis(Vector3.Right, angle);
            return new Transform3D(turn, pivot - turn * pivot);
        }

        private void LieDown(float dt)
        {
            float want = Swim.IsSwimming ? -Mathf.DegToRad(Mathf.Lerp(28f, 64f, Swim.Effort))
                : -Mathf.DegToRad(78f) * Parkour.WingAmount;
            float was = _lie;
            _lie = Mathf.MoveToward(_lie, Downed ? 0f : want, dt * 3.5f);
            if (!Mathf.IsEqualApprox(was, _lie)) LayBody();
        }

        private HumanPose _bodyPose;
        private string _heldWeapon = "";

        /// <summary>The weapon the third-person body holds.</summary>
        public void HoldInHands(string weaponId)
        {
            if (weaponId == _heldWeapon) return;
            _heldWeapon = weaponId;
            _bodyPose?.Carry(weaponId);
            _bodyPose?.Step(0f, false, 0f);
            ApplyRenderLayers();
        }

        public override void _Ready()
        {
            InputSource ??= new KeyboardMouseSeatInputSource(0);

            _capsule = new CapsuleShape3D { Radius = 0.38f, Height = StandHeight };
            _collider = new CollisionShape3D
            {
                Name = "Collider",
                Shape = _capsule,
                Position = new Vector3(0f, StandHeight * 0.5f, 0f)
            };
            AddChild(_collider);

            BuildBody();
            FloorSnapLength = Mathf.Max(FloorSnapLength, StepHeight + 0.05f);   // walking down stays on the ground

            _head = new Node3D
            {
                Name = "Head",
                Position = new Vector3(0f, StandEye, 0f)
            };
            AddChild(_head);

            _camera = new Camera3D
            {
                Name = "Camera3D",
                Current = true,
                Far = 1600f,
                Fov = BaseFovDeg,
                Scale = Handedness.Mirror
            };
            _head.AddChild(_camera);

            BuildParkourHands();
            BuildGrappleVisual();
            ApplyRenderLayers();

            Parkour.OnStepAudio = (pos, vol) => OnFootstep?.Invoke(pos, vol > 0.4f);
            Parkour.OnLandingEffect = (pos, strength, speed) => OnLanded?.Invoke(pos, speed);
            Parkour.OnGlideChanged = (gliding, airspeed) => OnGlideChanged?.Invoke(gliding, airspeed);
            Parkour.OnGrappleChanged = attached => OnGrappleChanged?.Invoke(attached);
            Parkour.OnHookLaunched = () => OnGrappleShot?.Invoke();
            Parkour.OnHookBit = point => OnGrappleBit?.Invoke(point);
            Parkour.OnSlideDust = (pos, spd) => OnSlideDust?.Invoke(pos, spd);
            Parkour.OnCameraKick = (pDeg, rDeg, _) =>
            {
                _cameraKickPitch += pDeg;
                _cameraKickRoll += rDeg;
            };
            Swim.OnStroke = (pos, under) => OnSwimStroke?.Invoke(pos, under);

            if (InputSource is KeyboardMouseSeatInputSource && !CoopSession.DetectAutomatedRun())
                Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        private void BuildParkourHands()
        {
            _handsRoot = new Node3D { Name = "ParkourHands", Visible = false };
            _camera.AddChild(_handsRoot);

            var gloveMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.14f, 0.11f), Roughness = 0.72f };

            _leftHand = MakeHand("LeftHand", right: false, gloveMat, out _gloveWrist[0]);
            _rightHand = MakeHand("RightHand", right: true, gloveMat, out _gloveWrist[1]);
            _handsRoot.AddChild(_leftHand);
            _handsRoot.AddChild(_rightHand);
            _leftArm = FreeSleeve.Make(FreeSleevePath, "LeftArm");
            _rightArm = FreeSleeve.Make(FreeSleevePath, "RightArm");
            if (_leftArm != null && _rightArm != null)
            {
                _handsRoot.AddChild(_leftArm);
                _handsRoot.AddChild(_rightArm);
            }
            else
            {
                _leftArm?.Free();
                _rightArm?.Free();
                _leftArm = _rightArm = null;
                _leftSleeve = MakeSleeve("LeftSleeve");
                _rightSleeve = MakeSleeve("RightSleeve");
                _handsRoot.AddChild(_leftSleeve);
                _handsRoot.AddChild(_rightSleeve);
            }

            _wingMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.22f, 0.19f, 0.16f, 0.92f),
                Roughness = 0.88f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            _leftWing = new MeshInstance3D { Name = "LeftWing", MaterialOverride = _wingMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _rightWing = new MeshInstance3D { Name = "RightWing", MaterialOverride = _wingMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _handsRoot.AddChild(_leftWing);
            _handsRoot.AddChild(_rightWing);
        }

        // A single free hand (a left one; mirrored, a right one). In its own frame the fingers go along +X and the palm faces +Y;
        // `wrist` is where the glove's cuff ends, for the sleeve to meet it.
        private static Node3D MakeHand(string name, bool right, Material gloveMat, out Vector3 wrist)
        {
            var root = new Node3D { Name = name };
            wrist = new Vector3(-0.05f, 0f, 0f);
            Node3D loaded = AssetLoader.InstantiateOrFallback("res://assets/Models/Mani/libera/mano_libera.fbx", () => null, gloveMat);
            if (loaded != null)
            {
                if (right) loaded.Scale = new Vector3(1f, 1f, -1f);
                root.AddChild(loaded);
                if (loaded.FindChild("L_polso", true, false) is Node3D mark)
                {
                    Transform3D t = Transform3D.Identity;
                    for (Node at = mark; at != null && at != root; at = at.GetParent())
                        if (at is Node3D spatial) t = spatial.Transform * t;
                    if (t.Origin.Length() < 0.25f) wrist = t.Origin;
                }
            }
            else
            {
                root.AddChild(new MeshInstance3D
                {
                    Name = "Glove",
                    Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.045f, 0.085f) },
                    Position = new Vector3(0.07f, 0f, 0f),
                    MaterialOverride = gloveMat
                });
            }
            foreach (Node n in root.FindChildren("*", "GeometryInstance3D", true, false))
                ((GeometryInstance3D)n).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            return root;
        }

        /// <summary>The forearm of a free hand: 0.36 m of sleeve, in the cloth of the paired model.</summary>
        public static MeshInstance3D MakeSleeve(string name) => new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh { TopRadius = 0.052f, BottomRadius = 0.036f, Height = 0.36f, RadialSegments = 10, Rings = 1 },
            MaterialOverride = SleeveOfThePairedModel() ?? new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.24f, 0.20f), Roughness = 0.85f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };

        /// <summary>Where that forearm lies, in the camera's frame: from the cuff behind the wrist back to a shoulder below the picture.</summary>
        public static Transform3D SleevePose(Vector3 wrist, Vector3 fingers, bool left)
        {
            Vector3 cuff = wrist - fingers.Normalized() * 0.05f;
            Vector3 back = (new Vector3(left ? -0.2f : 0.2f, -0.52f, 0.06f) - cuff).Normalized();
            return new Transform3D(new Basis(new Quaternion(Vector3.Up, back)), cuff + back * 0.18f);
        }

        private static Material SleeveOfThePairedModel()
        {
            Node3D both = AssetLoader.InstantiateOrFallback("res://assets/Models/Mani/mani.fbx", () => null);
            Material cloth = (both?.FindChild("mano_d_manica", true, false) as MeshInstance3D)?.GetActiveMaterial(0);
            both?.Free();
            return cloth;
        }

        // The shoulders of the view, in the camera's frame (x to the side): low and a hair behind the eye, so that the upper
        // arm stays under the lower edge of the picture and only the forearm comes into it.
        private static readonly Vector3 Shoulder = new(0.20f, -0.36f, 0.02f);
        private static Vector3 ShoulderOf(float side) => new(side * Shoulder.X, Shoulder.Y, Shoulder.Z);

        // wrist, fingers and palm in the camera's frame; the sleeve goes from the glove's cuff to the shoulder, bending at
        // an elbow towards `pole` (down and out when not given). `followForearm` turns the fingers that share of the way
        // into the line of the forearm, so the hand does not break at the wrist.
        private void PoseHand(int i, Vector3 wrist, Vector3 fingers, Vector3 palm, Vector3? pole = null, float followForearm = 0f,
            Vector3? shoulderAt = null)
        {
            float side = i == 0 ? -1f : 1f;
            Vector3 shoulder = shoulderAt ?? ShoulderOf(side);
            FreeSleeve arm = i == 0 ? _leftArm : _rightArm;
            Vector3 f = fingers.Normalized();
            Vector3 bend = pole ?? (new Vector3(side * 0.55f, -0.8f, 0.25f) - f * 0.6f);
            if (bend.LengthSquared() < 1e-3f) bend = new Vector3(side * 0.55f, -0.8f, 0.25f);
            if (arm != null)
            {
                // nothing further than an arm reaches: the shoulder would have to leave the body to follow
                Vector3 out_ = wrist - shoulder;
                if (out_.Length() > arm.Reach) wrist = shoulder + out_.Normalized() * arm.Reach;
                if (followForearm > 0f)
                {
                    Vector3 s = shoulder;
                    Vector3 elbow = ViewArm.Elbow(ref s, wrist, bend.Normalized(), ViewArm.UpperArm, arm.Fore);
                    Vector3 along = (wrist - elbow).Normalized();
                    f = f.Slerp(along, Mathf.Clamp(followForearm, 0f, 1f)).Normalized();
                }
            }
            Vector3 n = palm - f * palm.Dot(f);
            n = n.LengthSquared() > 1e-4f ? n.Normalized() : f.Cross(Vector3.Right).Normalized();
            Node3D hand = i == 0 ? _leftHand : _rightHand;
            hand.Transform = new Transform3D(new Basis(f, n, f.Cross(n)), wrist);
            if (arm != null) _elbows[i] = arm.Pose(shoulder, hand.Transform * _gloveWrist[i], bend);
            else (i == 0 ? _leftSleeve : _rightSleeve).Transform = SleevePose(wrist, f, left: i == 0);
        }

        private void BuildGrappleVisual()
        {
            _gear = new GrappleGear { Name = "GrappleGear" };
            AddChild(_gear);
        }

        public void SetActive(bool active)
        {
            _active = active;
            Visible = active;
            SetProcess(active);
            SetProcessInput(active);
            if (_collider != null) _collider.Disabled = !active;
            if (_camera != null) _camera.Current = active;
            if (!active && _gear != null) _gear.Visible = false;
        }

        /// <summary>Third-person camera from the eye: right (shoulder), up, back; Unity's defaults.</summary>
        public Vector3 ThirdPersonOffset { get; set; } = new Vector3(0.6f, -0.08f, 2.55f);

        public void SetThirdPerson(bool thirdPerson)
        {
            _thirdPerson = thirdPerson;
            if (_camera != null)
                _camera.Position = _thirdPerson ? ThirdPersonOffset * Handedness.Mirror : Vector3.Zero;
            if (_bodyVisual != null)
                _bodyVisual.Visible = _thirdPerson || BodyShownToOthers;
        }

        public void Teleport(Vector3 worldPos)
        {
            GlobalPosition = worldPos;
            Velocity = Vector3.Zero;
            Parkour.ResetAll();
            Swim.Reset();
        }

        /// <summary>Carry the explorer along with a moving platform (flying island / lift deck): by its whole step, as
        /// everything on it moves together. (A move tested for contacts stopped against the very floor that was carrying
        /// them, and the deck slid away under their feet.)</summary>
        public void CarryBy(Vector3 delta)
        {
            if (!_active || Parkour.OnRope) return;
            GlobalPosition += delta;
            Parkour.Shift(delta);
        }

        private IRopeHost AimedRope()
        {
            if (OtherRopes == null || _camera == null) return RopeHost;
            Vector3 eye = _camera.GlobalPosition, ahead = -_camera.GlobalTransform.Basis.Z;
            if (RopeHost != null && RopeHost.TryAimRope(eye, ahead, ParkourMotor.GrappleRange, out _, out _)) return RopeHost;
            foreach (IRopeHost rope in OtherRopes)
                if (rope.TryAimRope(eye, ahead, ParkourMotor.GrappleRange, out _, out _)) return rope;
            return RopeHost;
        }

        private Vector3 _yankVel;
        private float _yankLeft;

        /// <summary>Hauled along (a harpoon's line): torn off any wall, rope, line or glide and carried at this velocity for
        /// so long, then let go with a little of it. Not in the water.</summary>
        public void Yank(Vector3 velocity, float seconds)
        {
            if (!_active || seconds <= 0f || Swim.IsSwimming) return;
            Parkour.ResetAll();
            _yankVel = velocity;
            _yankLeft = seconds;
        }

        public bool BeginRopeClimb(IRopeHost host, float depth)
        {
            if (!_active || host == null) return false;
            return Parkour.BeginRope(this, host, depth, Rotation.Y);
        }

        public override void _Input(InputEvent @event)
        {
            if (!_active) return;

            if (InputSource is KeyboardMouseSeatInputSource km)
            {
                km.MouseSensitivity = MouseSensitivity;
                km.HandleInput(@event);
            }

            if (@event is InputEventKey key && key.Keycode == Key.Alt && KeyboardExtras)
            {
                bool down = key.Pressed;
                if (down && !_prevAltDown) _altGrappleEdge = true;
                _prevAltDown = down;
            }
            else if (@event is InputEventKey k2 && k2.Pressed && !k2.Echo)
            {
                if (k2.Keycode == Key.Escape && InputSource is KeyboardMouseSeatInputSource)
                {
                    Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                        ? Input.MouseModeEnum.Visible
                        : Input.MouseModeEnum.Captured;
                }
            }
            else if (@event is InputEventMouseButton btn && btn.Pressed && btn.ButtonIndex == MouseButton.Left)
            {
                if (InputSource is KeyboardMouseSeatInputSource && Input.MouseMode != Input.MouseModeEnum.Captured)
                    Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        }

        // Per frame, not per physics step: it carries the camera, and at 60 steps a second the view and the mouse
        // stutter on any faster screen (MoveAndSlide takes the frame's own time when called here).
        public override void _Process(double delta)
        {
            float dt = Mathf.Min((float)delta, 0.05f);
            InputSource ??= new KeyboardMouseSeatInputSource(0);
            SeatInputState input = InputSource.Sample(dt);
            LastInputState = input;
            InputSource.NotifyFrameConsumed();
            IsSprinting = false;   // only the walk below can say otherwise
            _coyote -= dt;         // these two run out whatever the body is doing (a rope, a climb, the water)
            _jumpWanted -= dt;

            if (input.CameraTogglePressed)
                SetThirdPerson(!_thirdPerson);
            if (_thirdPerson || BodyShownToOthers)
            {
                if (_bodyPose != null)
                {
                    _bodyPose.Spread = Parkour.WingAmount;
                    _bodyPose.SwimPhase = Swim.IsSwimming ? Swim.Phase : -1f;
                }
                _bodyPose?.Step(new Vector2(Velocity.X, Velocity.Z).Length(), AimOverride ?? input.AimHeld, dt);
                LieDown(dt);
            }
            if (Downed)
            {
                // on the ground one only crawls and looks around
                input.JumpHeld = input.JumpPressed = input.SprintHeld = false;
                input.CrouchHeld = input.CrouchPressed = false;
            }

            // Apply seat-scoped look: the mouse's delta, the stick's rate over this frame
            Vector2 look = input.Look(dt);
            if (look.LengthSquared() > 0f)
            {
                // a narrower view turns slower, so aiming (and a scope above all) stays controllable
                float fine = _camera != null ? Mathf.Min(1f, Mathf.Tan(Mathf.DegToRad(_camera.Fov) * 0.5f) / Mathf.Tan(Mathf.DegToRad(BaseFovDeg) * 0.5f)) : 1f;
                RotateY(look.X * fine);
                _pitch = Mathf.Clamp(_pitch + look.Y * fine, -1.35f, 1.35f);
            }

            bool grapplePressed = (_altGrappleEdge || input.GrapplePressed) && !Downed;   // Alt, or R3 held on a pad
            _altGrappleEdge = false;

            if (_yankLeft > 0f)
            {
                _yankLeft -= dt;
                _yankVel.Y -= Gravity * 0.5f * dt;
                Velocity = _yankVel;
                MoveAndSlide();
                if (_yankLeft <= 0f) Velocity = new Vector3(Velocity.X * 0.35f, Mathf.Min(Velocity.Y, 2f), Velocity.Z * 0.35f);
                Parkour.LandingTick(this, onFoot: false, dt);
                UpdateCameraAndVisuals(dt, input, onFoot: false);
                return;
            }

            // Legacy rope climbing compatibility (Bootstrap pressing C)
            if (_legacyRopeClimbing && !Parkour.OnRope)
            {
                float climb = input.Move.Y + (input.JumpHeld ? 1f : 0f);
                float climbSpeed = input.SprintHeld ? 24f : 12f;
                Velocity = new Vector3(0f, climb * climbSpeed, 0f);
                MoveAndSlide();
                UpdateCameraAndVisuals(dt, input, onFoot: false);
                return;
            }

            // Island / Grapple Rope Climb
            bool jumpEdge = input.JumpPressed;
            if (Parkour.OnRope)
            {
                Parkour.StepRope(this, input, Rotation.Y, dt, ref jumpEdge, ref grapplePressed);
                UpdateCameraAndVisuals(dt, input, onFoot: false);
                return;
            }

            // SwimMotor
            bool wading = false;
            if (GetWaterSurfaceY != null)
            {
                float? waterY = GetWaterSurfaceY(GlobalPosition);
                wading = waterY.HasValue && GlobalPosition.Y < waterY.Value - 0.06f;
                float groundY = GetGroundHeight != null ? GetGroundHeight(GlobalPosition.X, GlobalPosition.Z) : GlobalPosition.Y - 3f;
                if (Swim.Step(this, waterY, groundY, input, Rotation.Y, _eyeHeight, dt))
                {
                    Parkour.LandingTick(this, onFoot: false, dt);
                    UpdateCameraAndVisuals(dt, input, onFoot: false);
                    return;
                }
            }
            else if (Swim.IsSwimming)
            {
                Swim.Reset();
            }

            // Grapple Reel
            Vector3 wish = (Transform.Basis * new Vector3(-input.Move.X, 0f, -input.Move.Y)); // right is -X: Handedness
            wish.Y = 0f;
            float wishAmount = Mathf.Clamp(wish.Length(), 0f, 1f);
            if (wishAmount > 0.001f) wish = wish.Normalized();

            Parkour.TickGrapple(this, _camera, grapplePressed ? AimedRope() : RopeHost, Rotation.Y, grapplePressed, jumpEdge, dt);
            if (Parkour.MoveGrapple(this, wish, Gravity, dt))
            {
                Parkour.LandingTick(this, onFoot: false, dt);
                UpdateCameraAndVisuals(dt, input, onFoot: false);
                return;
            }
            // at the end of a pull, over the edge it brought us to
            Parkour.TickLedgeWindow(dt);
            if (Parkour.LedgeWindow > 0f && !IsOnFloor() && !Downed
                && Parkour.TryLedgeAfterPull(this, Parkour.LedgeWay, WalkSpeed, SprintSpeed, CrouchSpeed))
                Parkour.CloseLedgeWindow();

            if (Flying && !Downed)
            {
                Vector3 flight = wish * wishAmount + Vector3.Up * ((input.JumpHeld ? 1f : 0f) - (input.CrouchHeld ? 1f : 0f));
                Velocity = flight.LimitLength(1f) * FlySpeed;
                MoveAndSlide();
                Parkour.LandingTick(this, onFoot: false, dt);
                EnforceWorldBoundaryAndSafety(dt);
                UpdateCameraAndVisuals(dt, input, onFoot: false);
                return;
            }

            // Mantle / Vault tick
            if (Parkour.TickMantle(this, dt))
            {
                Parkour.LandingTick(this, onFoot: false, dt);
                UpdateCameraAndVisuals(dt, input, onFoot: false);
                return;
            }

            // Wall climb (snap-to-course, shimmy, corner wrap, window entry, top exit)
            Vector3 facing = -Transform.Basis.Z;
            facing.Y = 0f;
            if (facing.LengthSquared() > 1e-4f) facing = facing.Normalized();
            else facing = Vector3.Forward;

            if (!Downed && Parkour.StepParkourWall(this, input, wish, facing, JumpVelocity, dt))
            {
                Parkour.LandingTick(this, onFoot: false, dt);
                UpdateCameraAndVisuals(dt, input, onFoot: false);
                return;
            }

            // Wingsuit glide
            if (Parkour.StepWingsuit(this, input, facing, _pitch, Gravity, dt))
            {
                Parkour.LandingTick(this, onFoot: true, dt);
                UpdateCameraAndVisuals(dt, input, onFoot: true);
                return;
            }

            // Normal on-foot movement + auto-mantle + double air-jump + slide
            Vector3 vel = Velocity;
            bool grounded = IsOnFloor();
            float horizSpeed = new Vector2(vel.X, vel.Z).Length();

            Parkour.UpdateSlide(this, allowed: true, grounded, input.CrouchHeld, input.SprintHeld, horizSpeed, dt);
            vel.X = Velocity.X;   // a slide that starts throws the body forward
            vel.Z = Velocity.Z;

            if (grounded) _coyote = 0.13f;
            if (input.JumpPressed) _jumpWanted = 0.15f;
            if (!Downed && ((input.JumpPressed && _coyote > 0f) || (grounded && _jumpWanted > 0f)))
            {
                vel.Y = JumpVelocity * (Parkour.IsCrouching ? 0.92f : 1f);
                Parkour.BufferJump();
                _coyote = _jumpWanted = 0f;
            }
            else if (input.JumpPressed)
            {
                _jumpWanted = 0f;
                if (input.Move.Y > 0.15f && Parkour.TryMantle(this, facing, WalkSpeed, SprintSpeed, CrouchSpeed))
                {
                    Velocity = vel;
                    UpdateCameraAndVisuals(dt, input, onFoot: false);
                    return;
                }
                else if (Parkour.TryAirJump(this, wish, WalkSpeed, JumpVelocity))
                {
                    vel = Velocity;
                }
                else _jumpWanted = 0.15f;   // nothing to do with it yet: it waits for the ground
            }
            else if (!grounded && input.JumpHeld && input.Move.Y > 0.25f && vel.Y > -3.5f)
            {
                if (Parkour.TryMantle(this, facing, WalkSpeed, SprintSpeed, CrouchSpeed))
                {
                    UpdateCameraAndVisuals(dt, input, onFoot: false);
                    return;
                }
            }

            if (!grounded)
                vel.Y = Mathf.Max(vel.Y - Gravity * dt, -30f);

            if (Parkour.IsSliding)
            {
                Velocity = vel;
                Parkour.MoveSlide(this, wish, wishAmount, Gravity, SprintSpeed, dt);
            }
            else
            {
                IsSprinting = input.SprintHeld && input.Move.Y > 0.1f && !Parkour.IsCrouching && !wading && !Downed && !(SprintBlocked?.Invoke() ?? false);
                float grip = grounded ? Mathf.Clamp(Traction?.Invoke() ?? 1f, 0.05f, 1f) : 1f;
                float targetSpeed = Downed ? CrawlSpeed
                    : Parkour.IsCrouching ? CrouchSpeed
                    : (IsSprinting ? SprintSpeed : WalkSpeed);
                if (!Downed) targetSpeed *= SpeedMultiplier * (wading ? WadeSpeedMultiplier : 1f);

                // Unity's feet: quick off the mark, a short glide to a stop, the sideways drift dying at once on a turn
                Vector3 horiz = new Vector3(vel.X, 0f, vel.Z);
                float pace = targetSpeed * wishAmount;   // a stick half over walks half as fast
                bool carrying = Parkour.LandCarryRemaining > 0f;   // landed running: it takes a moment to slow down
                if (wishAmount <= 0.001f)
                {
                    float rub = grounded ? GroundFriction * (carrying ? ParkourMotor.LandCarryFriction : 1f) * grip : 0.08f;
                    horiz *= Mathf.Max(0f, 1f - rub * dt);
                    if (grounded && horiz.LengthSquared() < 0.01f) horiz = Vector3.Zero;
                }
                else if (grounded)
                {
                    float more = pace - horiz.Dot(wish);
                    if (more > 0f) horiz += wish * Mathf.Min(GroundAccel * grip * dt * pace, more);
                    // faster than the pace asked for (the end of a slide, a landing, the run let go): the body comes down
                    // to it over a moment instead of at once
                    else horiz -= wish * Mathf.Min(-more, (carrying ? ParkourMotor.LandCarryBrake : Mathf.Min(GroundAccel * pace, OverspeedBrake)) * grip * dt);
                    Vector3 drift = horiz - wish * horiz.Dot(wish);
                    horiz -= drift * Mathf.Min(1f, 10f * grip * dt);
                }
                else
                {
                    float more = pace * 0.9f - horiz.Dot(wish);
                    if (more > 0f) horiz += wish * Mathf.Min(AirAccel * dt * pace, more);
                    horiz *= 1f - 0.08f * dt;
                }
                vel.X = horiz.X;
                vel.Z = horiz.Z;
                Velocity = vel;
                float before = GlobalPosition.Y;
                bool climbed = grounded && vel.Y <= 0.01f && StepUp(horiz * dt);
                if (!climbed) MoveAndSlide();
                float stepped = GlobalPosition.Y - before;
                // a step, not a slope: the eye catches up over a few frames
                if (climbed || (grounded && IsOnFloor() && -stepped > Mathf.Max(0.08f, horiz.Length() * dt)))
                    _stepGlide = Mathf.Clamp(_stepGlide + stepped, -0.4f, 0.4f);
            }

            // Footstep emission
            float postSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
            // one step for each half turn of the head's sway (Unity's stride): about three a second walking, four at a run
            _bobPhase = (_bobPhase + dt * (4f + postSpeed * 1.35f) * (IsOnFloor() ? 1f : 0.15f)) % Mathf.Tau;
            int foot = (int)(_bobPhase / Mathf.Pi);
            if (foot != _lastFoot)
            {
                _lastFoot = foot;
                if (IsOnFloor() && postSpeed > 1.2f && !Parkour.IsSliding) OnFootstep?.Invoke(GlobalPosition, IsSprinting);
            }

            Parkour.LandingTick(this, onFoot: true, dt);
            EnforceWorldBoundaryAndSafety(dt);
            UpdateCameraAndVisuals(dt, input, onFoot: true);
        }

        // a ledge no higher than StepHeight in the way: up and onto it (a capsule alone stops dead at a kerb)
        private bool StepUp(Vector3 motion)
        {
            if (StepHeight <= 0f || motion.LengthSquared() < 1e-8f) return false;
            Transform3D from = GlobalTransform;
            using var hit = new KinematicCollision3D();
            if (!TestMove(from, motion, hit) || hit.GetNormal().Y > Mathf.Cos(FloorMaxAngle)) return false;   // clear, or a slope
            Vector3 rise = Vector3.Up * StepHeight;
            if (TestMove(from, rise, hit)) rise = hit.GetTravel();
            // a little way past the lip, for the round foot of the capsule to find something to stand on
            Vector3 ahead = motion.Normalized() * Mathf.Max(motion.Length(), 0.15f);
            Transform3D raised = from.Translated(rise);
            if (TestMove(raised, ahead)) return false;                                  // still in the way: a wall
            if (!TestMove(raised.Translated(ahead), -rise, hit) || hit.GetNormal().Y < 0.6f) return false;
            Vector3 onto = rise + ahead + hit.GetTravel();
            if (onto.Y < 0.02f) return false;
            GlobalPosition = from.Origin + onto;
            return true;
        }

        private void EnforceWorldBoundaryAndSafety(float dt)
        {
            if (IsExternalOverrideActive != null && IsExternalOverrideActive()) return;
            if (_edgeWarnCooldown > 0f) _edgeWarnCooldown -= dt;

            Vector3 p = GlobalPosition;
            float r = Mathf.Sqrt(p.X * p.X + p.Z * p.Z);
            if (r >= WorldRadius)
            {
                float k = (WorldRadius - 100f) / Mathf.Max(1f, r);
                float nx = p.X * k;
                float nz = p.Z * k;
                float ny = GetGroundHeight != null ? GetGroundHeight(nx, nz) + 1.5f : p.Y;
                Teleport(new Vector3(nx, ny, nz));
                OnBoundaryNotice?.Invoke("IL DESERTO FINISCE QUI", Wording.T("L'orizzonte si chiude: torna verso la cattedrale."));
                return;
            }
            if (r >= WorldRadius - 500f && _edgeWarnCooldown <= 0f)
            {
                _edgeWarnCooldown = 30f;
                OnBoundaryNotice?.Invoke("", "Più avanti il deserto finisce.");
            }

            // Under-terrain safety net recovery
            if (GetGroundHeight != null && !Parkour.OnRope && !Parkour.OnClimbWall && !Swim.IsSwimming)
            {
                float gy = GetGroundHeight(p.X, p.Z);
                if (p.Y < gy - 6.0f && IsBelowGroundPlace?.Invoke(p) != true)
                {
                    GlobalPosition = new Vector3(p.X, gy + 1.5f, p.Z);
                    Velocity = new Vector3(Velocity.X * 0.5f, 0f, Velocity.Z * 0.5f);
                }
            }
        }

        private void UpdateCameraAndVisuals(float dt, SeatInputState input, bool onFoot)
        {
            Parkour.UpdateStow(dt);
            Parkour.TickVisualState(dt);

            // Capsule & eye height
            float targetH = Parkour.IsCrouching ? CrouchHeight : StandHeight;
            if (_capsule != null && !Mathf.IsEqualApprox(_capsule.Height, targetH))
            {
                _capsule.Height = Mathf.MoveToward(_capsule.Height, targetH, dt * 6f);
                _collider.Position = new Vector3(0f, _capsule.Height * 0.5f, 0f);
            }

            float targetEye = Downed ? DownedEye : Parkour.IsCrouching ? CrouchEye : StandEye;
            _eyeHeight = Mathf.Lerp(_eyeHeight, targetEye, Mathf.Clamp(dt * 14f, 0f, 1f));
            _stepGlide *= Mathf.Max(0f, 1f - 12f * dt);
            Vector3 eyeLocal = new Vector3(0f, _eyeHeight - Parkour.LandDrop - _stepGlide, 0f) + Parkour.ClimbEyeOffset;

            // the view sways with the steps (Unity's head bob): less crouched or aiming, not off one's feet
            float walking = new Vector2(Velocity.X, Velocity.Z).Length();
            if (onFoot && !Downed && !Parkour.IsSliding && !_thirdPerson)
            {
                float sway = (Parkour.IsCrouching ? 0.45f : 1f) * (1f - 0.8f * (AimBlend?.Invoke() ?? 0f)) * Mathf.Min(1f, walking / 6f) * MotionIntensity;
                eyeLocal += new Vector3(Mathf.Cos(_bobPhase) * 0.026f, Mathf.Sin(_bobPhase * 2f) * 0.032f, 0f) * sway;
            }

            // leaning: the chest turns on the hips, so the head really goes out to the side (never into a wall)
            float want = onFoot && !Downed && !Parkour.IsSliding && !IsSprinting && !Parkour.IsGliding ? Mathf.Clamp(input.Lean, -1f, 1f) : 0f;
            float lean = want == 0f ? 0f : want * LeanRoom(Mathf.Sign(want));
            Lean += (lean - Lean) * Mathf.Min(1f, (Mathf.Abs(lean) < Mathf.Abs(Lean) ? LeanSpeed * 1.4f : LeanSpeed) * dt);
            if (Mathf.Abs(Lean) < 0.0005f) Lean = 0f;
            float tipped = Lean * Mathf.DegToRad(LeanAngleDeg), arm = Mathf.Max(0.1f, _eyeHeight - LeanPivot);
            eyeLocal += new Vector3(-(arm * Mathf.Sin(tipped) + Lean * LeanSlide), -arm * (1f - Mathf.Cos(tipped)), 0f);   // right is -X: Handedness
            if (_head != null) _head.Position = eyeLocal;

            _cameraKickPitch = Mathf.MoveToward(_cameraKickPitch, 0f, dt * 14f);
            _cameraKickRoll = Mathf.MoveToward(_cameraKickRoll, 0f, dt * 14f);

            var kick = ViewKick?.Invoke() ?? default;
            float pitchDeg = Mathf.RadToDeg(_pitch) + kick.Up + Parkour.MantlePitchDeg - Parkour.LandNodDeg - _cameraKickPitch;
            // a touch of roll into a sidestep (Unity's); right is -X: Handedness
            float sidestep = onFoot ? Mathf.RadToDeg(Mathf.Clamp(Velocity.Dot(Transform.Basis.X) * 0.0035f, -0.035f, 0.035f)) * MotionIntensity : 0f;
            // positive rolls the view left on screen; the mirrored camera shows a roll the other way round, hence the minus
            float rollDeg = -(sidestep + Parkour.SlideBankDeg + Parkour.LandTiltDeg + Parkour.MantleRollDeg + Parkour.WingBankDeg + _cameraKickRoll - Lean * LeanRollDeg);
            if (_head != null)
                _head.Rotation = new Vector3(Mathf.DegToRad(Mathf.Clamp(pitchDeg, -85f, 85f)), Mathf.DegToRad(kick.Right), Mathf.DegToRad(rollDeg));

            // ViewField FOV calculation
            if (_camera != null)
            {
                float aspect;
                if (ViewAspect != null) aspect = ViewAspect();
                else
                {
                    Vector2 vpSize = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280f, 720f);
                    aspect = vpSize.Y > 1f ? vpSize.X / vpSize.Y : 16f / 9f;
                }
                float standing = ViewFieldStanding(BaseFovDeg, aspect);
                float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
                float speedOpen = IsSprinting && horizSpeed > 1f ? 7f : 0f;   // a run opens the view (Unity's 7 degrees)
                if (Parkour.IsSliding) speedOpen += 3.5f;
                if (Parkour.IsGliding) speedOpen += 5.0f;
                float targetFov = (AimOverride ?? input.AimHeld)
                    ? ViewFieldAimed(AdsFovDeg, BaseFovDeg, standing)
                    : ViewFieldMoving(standing, speedOpen + Parkour.FovKickDeg, aspect);
                _camera.Fov = ScopedFovDeg > 0f ? ScopedFovDeg : Mathf.Lerp(_camera.Fov, targetFov, Mathf.Clamp(dt * 10f, 0f, 1f));
            }

            UpdateParkourHandsVisual(dt);
            UpdateGrappleVisual();
        }

        /// <summary>How much of a lean to that side (0..1) there is room for before the head meets something.</summary>
        private float LeanRoom(float side)
        {
            var space = GetWorld3D()?.DirectSpaceState;
            if (space == null) return 1f;
            float reach = (StandEye - LeanPivot) * Mathf.Sin(Mathf.DegToRad(LeanAngleDeg)) + LeanSlide;
            using var head = new SphereShape3D { Radius = 0.17f };
            using var query = new PhysicsShapeQueryParameters3D
            {
                Shape = head,
                Transform = new Transform3D(Basis.Identity, GlobalPosition + Vector3.Up * Mathf.Max(_eyeHeight, 1f)),
                Motion = -GlobalTransform.Basis.X.Normalized() * side * reach,
                Exclude = new Godot.Collections.Array<Rid> { GetRid() }
            };
            float[] cast = space.CastMotion(query);
            return cast.Length > 0 ? Mathf.Clamp(cast[0], 0f, 1f) : 1f;
        }

        /// <summary>Where the body really is at that height above the feet: leaning, the head is out of cover, the hips are not.</summary>
        public Vector3 LeanedPoint(float height)
        {
            Vector3 point = GlobalPosition + Vector3.Up * height;
            if (Lean == 0f) return point;
            float tipped = Lean * Mathf.DegToRad(LeanAngleDeg), arm = Mathf.Max(0f, height - LeanPivot);
            float side = arm * Mathf.Sin(tipped) + Lean * LeanSlide * Mathf.Clamp(arm / Mathf.Max(0.1f, StandEye - LeanPivot), 0f, 1f);
            return point - GlobalTransform.Basis.X.Normalized() * side - Vector3.Up * (arm * (1f - Mathf.Cos(tipped)));
        }

        private void UpdateParkourHandsVisual(float dt)
        {
            if (_handsRoot == null) return;
            bool busy = HandsBusy;
            if (!busy || _thirdPerson)
            {
                _handsRoot.Visible = false;
                if (_leftWing != null) _leftWing.Visible = false;
                if (_rightWing != null) _rightWing.Visible = false;
                return;
            }
            _handsRoot.Visible = true;

            if (Parkour.Mantling)
            {
                if (_leftWing != null) _leftWing.Visible = false;
                if (_rightWing != null) _rightWing.Visible = false;
                // the leading hand (both, climbing up) goes onto the edge and pushes off it
                float pr = Parkour.MantleProgress;
                Vector3 direction = Parkour.MantleDirection;
                Vector3 across = direction.Cross(Vector3.Up);
                Basis view = _camera.GlobalTransform.Basis.Inverse();
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    bool lead = (i == 1) == Parkour.RightHandLeads;
                    float reach = Mathf.SmoothStep(lead ? 0.03f : 0.12f, 0.31f, pr);
                    float release = Mathf.SmoothStep(Parkour.LastMantleVault ? 0.47f : 0.53f, 0.82f, pr);
                    float plant = Parkour.LastMantleVault && !lead ? 0f : reach * (1f - release);
                    Vector3 onEdge = _camera.ToLocal(Parkour.MantleHandPos + across * (side * 0.17f) + Vector3.Up * 0.03f - direction * 0.07f);
                    var rest = new Vector3(side * 0.25f, -0.50f, -0.32f);
                    plant *= InView(onEdge);
                    PoseHand(i, rest.Lerp(onEdge, plant), new Vector3(0f, 0.35f, -1f).Lerp(view * direction, plant), new Vector3(0f, -1f, -0.35f).Lerp(view * Vector3.Down, plant));
                }
                return;
            }

            if (!Parkour.OnClimbWall && Parkour.WingAmount > 0.02f)
            {
                // the arms open wide and a little forward, palms down, the hands at the edges of the picture; the cloth
                // goes from the arm down to the hip
                float amt = Parkour.WingAmount;
                float bank = Parkour.WingBankDeg;
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    Vector3 wrist = new Vector3(side * 0.27f, -0.45f, -0.34f)
                        .Lerp(new Vector3(side * 0.46f, -0.14f - side * bank * 0.004f, -0.47f), amt);
                    PoseHand(i, wrist, new Vector3(side * 0.75f, -0.05f, -0.65f), Vector3.Down, new Vector3(side * 0.35f, -0.9f, 0.3f));
                    UpdateWingMesh(i == 0 ? _leftWing : _rightWing, side, wrist, _elbows[i], amt);
                }
                return;
            }

            if (_leftWing != null) _leftWing.Visible = false;
            if (_rightWing != null) _rightWing.Visible = false;

            if (!Parkour.OnClimbWall && Parkour.TransferTime > 0f)
            {
                // a leap from hold to hold: push off, then both reach up and out
                float t = 1f - Parkour.TransferTime / ParkourMotor.TransferWindow;
                float push = Mathf.Sin(Mathf.Pi * Mathf.Clamp(t / 0.36f, 0f, 1f));
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    bool lead = (i == 1) == Parkour.RightHandLeads;
                    float reach = Mathf.SmoothStep(lead ? 0.12f : 0.30f, lead ? 0.55f : 0.85f, t);
                    Vector3 from = new(side * (0.23f + push * 0.07f), -0.32f - push * 0.10f, -(0.43f - push * 0.05f));
                    Vector3 to = new(side * (lead ? 0.26f : 0.32f), lead ? 0.06f : -0.13f, -0.63f);
                    float up = Mathf.DegToRad(Mathf.Lerp(37f, 65f, reach));
                    PoseHand(i, from.Lerp(to, reach), new Vector3(0f, Mathf.Sin(up), -Mathf.Cos(up)), new Vector3(0f, -Mathf.Cos(up), -Mathf.Sin(up)));
                }
                return;
            }

            if (Swim.IsSwimming)
            {
                float p = Swim.Phase;
                float sub = Swim.Submersion;
                float eff = Swim.Effort;
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    var stroke = SwimArm?.Invoke(i, p, eff, sub);
                    if (stroke.HasValue)
                    {
                        var (w, palm, elbow) = stroke.Value;
                        // the stroke's numbers are from a shoulder at the water: that shoulder is put forward and low, and the
                        // stroke made a little shorter and shallower, so that one hand or the other is nearly always in view
                        // under the water the eye looks along the stroke: the shoulders come up so the breaststroke's
                        // hands are seen reaching out in front of the face
                        float deep = Mathf.SmoothStep(0.35f, 0.75f, sub);
                        var shoulder = new Vector3(side * 0.20f, Mathf.Lerp(-0.32f, -0.17f, deep), -0.06f);
                        Vector3 at = shoulder + new Vector3(side * w.X, w.Y * 0.8f, -w.Z * Mathf.Lerp(0.85f, 1f, deep));
                        // the body's shoulder sits a little lower and further back than the stroke's (under the picture)
                        PoseHand(i, at, at - shoulder, new Vector3(side * palm.X, palm.Y, -palm.Z),
                            new Vector3(side * elbow.X, elbow.Y, -elbow.Z), followForearm: 0.8f, shoulderAt: shoulder + new Vector3(0f, -0.04f, 0.08f));
                        continue;
                    }
                    float armP = sub > 0.5f ? p : Mathf.PosMod(p + i * 0.5f, 1f);
                    float ang = armP * Mathf.Tau;
                    Vector3 target = sub > 0.5f
                        ? new Vector3(side * (0.14f + 0.18f * Mathf.Sin(ang)), -0.26f - 0.12f * Mathf.Cos(ang), -0.42f - 0.16f * Mathf.Cos(ang))
                        : new Vector3(side * (0.22f + 0.08f * Mathf.Sin(ang)), -0.28f + 0.14f * Mathf.Sin(ang) * eff, -0.36f - 0.24f * Mathf.Cos(ang) * eff);
                    PoseHand(i, target, new Vector3(-side * 0.12f, -0.2f, -1f), new Vector3(side * (sub > 0.5f ? 0.5f : 0.1f), -1f, 0f), followForearm: 0.6f);
                }
                return;
            }

            // on the wall: the hands lie on the stone where the grip is, one leading the other (as in Unity)
            Vector3 wall = Parkour.CurrentGripNormal;
            if (wall.LengthSquared() < 0.1f) { _handsRoot.Visible = false; return; }
            float progress = Parkour.ClimbProgress;
            bool stepping = Parkour.IsClimbStepping;
            float held = Parkour.ParkourStow * (Parkour.ClimbMove == ParkourClimbMove.Exit ? 1f - Mathf.SmoothStep(0.12f, 0.56f, progress) : 1f);
            Basis seen = _camera.GlobalTransform.Basis.Inverse();
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                bool lead = (i == 1) == Parkour.RightHandLeads;
                float reach = Mathf.SmoothStep(lead ? 0f : 0.20f, lead ? 0.70f : 0.96f, progress);
                Vector3 normal = stepping && Parkour.PreviousGripNormal.LengthSquared() > 0.1f ? Parkour.PreviousGripNormal.Slerp(wall, reach).Normalized() : wall;
                Vector3 hold = stepping ? Parkour.PreviousGripPoint.Lerp(Parkour.CurrentGripPoint, reach) : Parkour.CurrentGripPoint;
                Vector3 contact = hold + normal.Cross(Vector3.Up) * (side * 0.21f) + normal * 0.05f - Vector3.Up * 0.056f;
                if (stepping) contact += normal * (0.12f * Mathf.Sin(reach * Mathf.Pi));
                Vector3 fingers = (Vector3.Up - normal * 0.42f).Normalized();
                Vector3 onWall = _camera.ToLocal(contact - fingers * 0.07f);
                // a hold behind the eye or right against it (the player looks away from the wall) is let go of, rather
                // than the arm being drawn through the head
                float on = held * (stepping || !Parkour.OnClimbWall ? 1f : reach) * InView(onWall);
                var rest = new Vector3(side * 0.29f, -0.42f, -0.32f);
                PoseHand(i, rest.Lerp(onWall, on),
                    new Vector3(side * 0.2f, 0.6f, -0.8f).Lerp(seen * fingers, on), new Vector3(0f, -0.8f, -0.6f).Lerp(seen * -normal, on));
            }
        }

        /// <summary>1 for a point well in front of the eye (camera frame), 0 for one at it or behind it.</summary>
        private static float InView(Vector3 local) => Mathf.SmoothStep(-0.12f, -0.30f, local.Z);

        // the cloth between the arm (shoulder, elbow, wrist) and the side of the body, folded away as the suit closes
        private void UpdateWingMesh(MeshInstance3D wing, float side, Vector3 wrist, Vector3 elbow, float amount)
        {
            if (wing == null) return;
            wing.Visible = true;
            Vector3 shoulder = ShoulderOf(side);
            if (_leftArm == null) elbow = shoulder.Lerp(wrist, 0.5f) + new Vector3(side * 0.08f, -0.1f, 0.05f);
            Vector3 hip = shoulder + new Vector3(side * 0.10f, -0.65f, 0.15f);
            Vector3 tail = wrist + new Vector3(-side * 0.08f, -0.24f, 0.14f) * amount;   // the cloth hangs just under the forearm, in view

            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            foreach (Vector3 v in new[] { shoulder, elbow, hip, elbow, wrist, tail, elbow, tail, hip })
                st.AddVertex(v);
            st.GenerateNormals();
            wing.Mesh = st.Commit();
        }

        private void UpdateGrappleVisual()
        {
            if (_gear == null) return;
            float yaw = Rotation.Y;
            if (Parkour.RopeClamp(GlobalPosition, out Vector3 harness, out Vector3 onRope))
            {
                _gear.DrawClamped(harness, onRope);
                return;
            }
            if (!Parkour.GrappleVisible)
            {
                _gear.Visible = false;
                return;
            }
            var facing = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            _gear.Draw(ParkourMotor.HarnessMount(this, yaw, Parkour.IsCrouching), facing, Parkour.GrappleTip, Parkour.GrappleAttached);
        }

        // ---- ViewField pure formulas (engine-free mirror of Rules/View/ViewField.cs) ----
        public static float ViewFieldStanding(float chosenDeg, float aspect) => ViewFieldHeld(chosenDeg, aspect, 115f);

        public static float ViewFieldMoving(float standingDeg, float openingDeg, float aspect) =>
            ViewFieldHeld(standingDeg + openingDeg, aspect, 120f);

        public static float ViewFieldAimed(float weaponDeg, float chosenDeg, float standingDeg)
        {
            double chosenHalf = Math.Tan(chosenDeg * 0.5 * Math.PI / 180.0);
            double standHalf = Math.Tan(standingDeg * 0.5 * Math.PI / 180.0);
            double share = chosenHalf > 1e-6 && standHalf < chosenHalf ? standHalf / chosenHalf : 1.0;
            float angle = (float)(2.0 * Math.Atan(share * Math.Tan(weaponDeg * 0.5 * Math.PI / 180.0)) * 180.0 / Math.PI);
            return Mathf.Min(angle, standingDeg);
        }

        private static float ViewFieldHeld(float verticalDeg, float aspect, float maxAcrossDeg)
        {
            if (aspect <= 0.01f || float.IsInfinity(aspect) || float.IsNaN(verticalDeg))
                return verticalDeg;
            float fromAcross = (float)(2.0 * Math.Atan(Math.Tan(maxAcrossDeg * 0.5 * Math.PI / 180.0) / aspect) * 180.0 / Math.PI);
            return Mathf.Min(verticalDeg, Mathf.Max(45f, fromAcross));
        }
    }
}
