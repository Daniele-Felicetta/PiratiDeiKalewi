using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable Libeccio reconnaissance monoplane rig (CharacterBody3D) consuming ISeatInputSource,
    /// implementing DesertFlight takeoff/cruise/stall/ceiling/island-return/landing-brake physics,
    /// detailed airframe + spinning propeller + landing gear, 1st-person cockpit &amp; 3rd-person
    /// chase camera toggle, and motion/impact callbacks. Engine-free &amp; self-contained.
    /// </summary>
    public partial class PlaneRig : CharacterBody3D
    {
        [Export] public float CruiseSpeed { get; set; } = 38f;
        [Export] public float BoostSpeed { get; set; } = 38f;
        [Export] public float TakeoffSpeed { get; set; } = 18f;
        [Export] public float StallSpeed { get; set; } = 14f;
        [Export] public float ClimbSpeed { get; set; } = 7f;
        [Export] public float DefaultCeilingOverSand { get; set; } = 110f;
        [Export] public float PitchSpeed { get; set; } = 1.4f;
        [Export] public float TurnSpeed { get; set; } = 0.65f;
        [Export] public float BaseFovDeg { get; set; } = 70f;

        public bool IsPiloted { get; private set; }
        public bool IsGrounded { get; private set; } = true;
        public bool IsThirdPerson { get; private set; } = true;
        public bool IsBraking { get; private set; }
        public float AirSpeed => _speed;
        public float AltitudeMeters { get; private set; }
        public Vector3 HomePosition { get; set; }
        public float HomeHeadingRad { get; set; }
        public SeatInputState LastInputState { get; private set; }
        public ISeatInputSource InputSource { get; set; }
        public Camera3D Camera => _cam;
        private static readonly Vector3 FirstPersonEye = new(0f, 1.84f, 0.32f);
        private Node3D _pilotDoll;
        private bool _pilotOnOwnLayers;

        /// <summary>The pilot in the cockpit: the character model, sitting. With layers of its own (split screen) the cameras
        /// decide who sees it; without, it is seen only from the chase camera, never from the pilot's own eyes.</summary>
        public void ShowRider(string modelPath, Material fallback, uint layers)
        {
            HideRider();
            _pilotOnOwnLayers = layers != 0;
            _pilotDoll = SeatedFigure.Attach(_airframe ?? (Node3D)this, modelPath, fallback, _pilotOnOwnLayers ? layers : 1u,
                FirstPersonEye + new Vector3(0f, -SeatedFigure.EyeHeight, 0.08f));
            ApplyCameraMode();
        }

        public void HideRider()
        {
            if (_pilotDoll != null && IsInstanceValid(_pilotDoll)) _pilotDoll.QueueFree();
            _pilotDoll = null;
        }
        /// <summary>Width over height of what the pilot looks through, when it is not the whole viewport.</summary>
        public Func<float> ViewAspect { get; set; }

        // World/controller integration delegates
        public Func<float, float, float> GetGroundHeight { get; set; }
        public Func<Vector3, bool, float> GetCeilingWorldY { get; set; }
        public Action<float, bool, bool> OnVehicleTick { get; set; }
        /// <summary>0 idle .. 1 redline: what the engine is heard doing.</summary>
        public float Revs { get; private set; }
        public float Throttle { get; private set; }
        public Action<Vector3, float> OnImpact { get; set; }

        /// <summary>A plane nobody flies any more, in the air (<see cref="BeginFall"/>): how it falls, the downward speed at
        /// which it stays where it comes down, and how it slows down on the ground when it lands softly.</summary>
        public float FallGravity { get; set; } = 17.5f;
        public float FallTerminal { get; set; } = 40f;
        public float FallStops { get; set; } = 20f;
        public Func<float, float> CoastDeceleration { get; set; } = speed => 6f + 0.2f * speed;
        public bool IsFalling { get; private set; }
        public Action OnFallEnded { get; set; }
        private float _fallTime;

        private CollisionShape3D _collider;
        private Node3D _airframe;
        private MeshInstance3D _windscreen;
        private Node3D _propeller;
        private Camera3D _cam;

        private float _speed;
        private float _propSpinDeg;
        private float _rollRad;
        private float _pitchVisRad;
        private float _headYaw;
        private float _headPitch;
        private bool _wasGrounded = true;
        private float _prevVy;

        /// <summary>The Libeccio's model, nose towards -Z (also shown on the shop's turntable).</summary>
        public static Node3D BuildAirframe()
        {
            var airframe = new Node3D { Name = "Airframe" };

            var paintMat = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.53f, 0.49f), Roughness = 0.42f, Metallic = 0.28f };
            var ivoryMat = new StandardMaterial3D { AlbedoColor = new Color(0.91f, 0.83f, 0.61f), Roughness = 0.38f, Metallic = 0.05f };
            var darkMat = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.10f, 0.10f), Roughness = 0.68f, Metallic = 0.35f };
            var glassMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.13f, 0.27f, 0.32f, 0.78f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.14f,
                Metallic = 0.45f
            };

            // Fuselage, nose & tail
            airframe.AddChild(new MeshInstance3D
            {
                Name = "Fuselage",
                Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.48f, Height = 3.85f, RadialSegments = 14 },
                MaterialOverride = paintMat,
                Position = new Vector3(0f, 0.96f, 0.2f),
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f)
            });
            airframe.AddChild(new MeshInstance3D
            {
                Name = "NoseCone",
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.40f, Height = 0.85f, RadialSegments = 14 },
                MaterialOverride = paintMat,
                Position = new Vector3(0f, 0.98f, -2.05f),
                Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f)
            });
            // Parasol main wing + wing tip markings + struts
            airframe.AddChild(new MeshInstance3D
            {
                Name = "MainWing",
                Mesh = new BoxMesh { Size = new Vector3(7.5f, 0.13f, 1.38f) },
                MaterialOverride = ivoryMat,
                Position = new Vector3(0f, 2.38f, -0.22f)
            });
            for (int side = -1; side <= 1; side += 2)
            {
                airframe.AddChild(new MeshInstance3D
                {
                    Name = side < 0 ? "WingTipL" : "WingTipR",
                    Mesh = new BoxMesh { Size = new Vector3(0.45f, 0.15f, 1.40f) },
                    MaterialOverride = paintMat,
                    Position = new Vector3(side * 3.55f, 2.38f, -0.22f)
                });
                airframe.AddChild(new MeshInstance3D
                {
                    Name = side < 0 ? "WingStrutL" : "WingStrutR",
                    Mesh = new BoxMesh { Size = new Vector3(0.08f, 1.65f, 0.08f) },
                    MaterialOverride = darkMat,
                    Position = new Vector3(side * 1.45f, 1.62f, -0.35f),
                    Rotation = new Vector3(0f, 0f, side * -0.62f)
                });
                airframe.AddChild(new MeshInstance3D
                {
                    Name = side < 0 ? "GearLegL" : "GearLegR",
                    Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.65f, 0.09f) },
                    MaterialOverride = darkMat,
                    Position = new Vector3(side * 0.56f, 0.55f, -0.65f),
                    Rotation = new Vector3(0f, 0f, side * -0.45f)
                });
                airframe.AddChild(new MeshInstance3D
                {
                    Name = side < 0 ? "WheelL" : "WheelR",
                    Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.28f, Height = 0.13f, RadialSegments = 14 },
                    MaterialOverride = darkMat,
                    Position = new Vector3(side * 0.78f, 0.28f, -0.66f),
                    Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f)
                });
            }

            // Tailplane, fin, tailwheel, cockpit coaming & windscreen
            airframe.AddChild(new MeshInstance3D
            {
                Name = "Tailplane",
                Mesh = new BoxMesh { Size = new Vector3(2.35f, 0.09f, 0.68f) },
                MaterialOverride = ivoryMat,
                Position = new Vector3(0f, 0.86f, 2.15f)
            });
            airframe.AddChild(new MeshInstance3D
            {
                Name = "VerticalFin",
                Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.96f, 0.78f) },
                MaterialOverride = paintMat,
                Position = new Vector3(0f, 1.28f, 2.12f)
            });
            airframe.AddChild(new MeshInstance3D
            {
                Name = "TailWheel",
                Mesh = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.14f, Height = 0.08f, RadialSegments = 10 },
                MaterialOverride = darkMat,
                Position = new Vector3(0f, 0.16f, 2.25f),
                Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f)
            });
            var windscreen = new MeshInstance3D
            {
                Name = "Windscreen",
                Mesh = new BoxMesh { Size = new Vector3(0.62f, 0.35f, 0.03f) },
                MaterialOverride = glassMat,
                Position = new Vector3(0f, 1.62f, -0.20f),
                Rotation = new Vector3(Mathf.DegToRad(22f), 0f, 0f)
            };
            airframe.AddChild(windscreen);

            // Propeller spinner + blades
            var propeller = new Node3D { Name = "Propeller", Position = new Vector3(0f, 0.98f, -2.50f) };
            propeller.AddChild(new MeshInstance3D
            {
                Name = "Spinner",
                Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.16f, Height = 0.24f, RadialSegments = 12 },
                MaterialOverride = ivoryMat,
                Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f)
            });
            propeller.AddChild(new MeshInstance3D
            {
                Name = "Blades",
                Mesh = new BoxMesh { Size = new Vector3(1.88f, 0.13f, 0.04f) },
                MaterialOverride = darkMat
            });
            airframe.AddChild(propeller);
            return airframe;
        }

        public override void _Ready()
        {
            InputSource ??= new KeyboardMouseSeatInputSource(0);
            FloorMaxAngle = Mathf.DegToRad(50f);
            FloorSnapLength = 0.35f;

            _collider = new CollisionShape3D
            {
                Name = "Collider",
                Shape = new BoxShape3D { Size = new Vector3(1.1f, 1.55f, 3.7f) },
                Position = new Vector3(0f, 0.85f, 0f)
            };
            AddChild(_collider);

            _airframe = BuildAirframe();
            AddChild(_airframe);
            _windscreen = _airframe.GetNode<MeshInstance3D>("Windscreen");
            _propeller = _airframe.GetNode<Node3D>("Propeller");

            _cam = new Camera3D
            {
                Name = "PlaneCamera",
                Current = false,
                Far = 2200f,
                Fov = BaseFovDeg,
                Scale = Handedness.Mirror
            };
            _airframe.AddChild(_cam);
            ApplyCameraMode();
        }

        public void SetRiderCamera(bool thirdPerson)
        {
            IsThirdPerson = thirdPerson;
            ApplyCameraMode();
        }

        private void ApplyCameraMode()
        {
            if (_cam != null)
            {
                if (IsThirdPerson)
                {
                    _cam.Position = new Vector3(0f, 3.0f, 8.6f);
                    _cam.Rotation = new Vector3(Mathf.DegToRad(-11f), 0f, 0f);
                }
                else
                {
                    _cam.Position = FirstPersonEye;
                    _cam.Rotation = new Vector3(_headPitch, _headYaw, 0f);
                }
            }
            if (_windscreen != null)
                _windscreen.Visible = !IsPiloted || IsThirdPerson;
            if (_pilotDoll != null && IsInstanceValid(_pilotDoll))
                _pilotDoll.Visible = _pilotOnOwnLayers || IsThirdPerson;
        }

        public void IgnoreBody(Node3D body, bool ignore)
        {
            if (body == null) return;
            if (ignore) AddCollisionExceptionWith(body);
            else RemoveCollisionExceptionWith(body);
        }

        public void SetPiloted(bool piloted)
        {
            IsPiloted = piloted;
            if (_collider != null) _collider.Disabled = false;
            if (_cam != null) _cam.Current = piloted;
            if (!piloted)
            {
                _speed = 0f;
                Velocity = Vector3.Zero;
            }
            else
            {
                IsGrounded = IsOnFloor() || ProbeGroundNear();
            }
            ApplyCameraMode();
        }

        private bool ProbeGroundNear()
        {
            var space = GetWorld3D()?.DirectSpaceState;
            if (space == null) return _wasGrounded;
            using var q = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.45f, GlobalPosition + Vector3.Down * 0.45f);
            q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            return space.IntersectRay(q).Count > 0;
        }

        /// <summary>The pilot is gone: it goes on the way it had and falls.</summary>
        public void BeginFall(Vector3 velocity)
        {
            IsPiloted = false;
            IsGrounded = false;
            IsFalling = true;
            _fallTime = 0f;
            _speed = new Vector2(velocity.X, velocity.Z).Length();
            Velocity = velocity;
            Throttle = 0f;
            if (_collider != null) _collider.Disabled = false;
            if (_cam != null) _cam.Current = false;
            ApplyCameraMode();
        }

        private void EndFall()
        {
            if (!IsFalling) return;
            IsFalling = false;
            OnFallEnded?.Invoke();
        }

        private void TickFall(float dt)
        {
            _fallTime += dt;
            Vector3 v = Velocity;
            var flat = new Vector2(v.X, v.Z);
            float speed = flat.Length();
            bool down = IsOnFloor();
            float fall = Mathf.Max(0f, -v.Y);
            if (down)
            {
                float left = Mathf.Max(0f, speed - CoastDeceleration(speed) * dt);
                flat = speed > 0.01f ? flat * (left / speed) : Vector2.Zero;
                speed = left;
                v.Y = -2f;
            }
            else v.Y = Mathf.Max(v.Y - FallGravity * dt, -FallTerminal);
            Velocity = new Vector3(flat.X, v.Y, flat.Y);
            MoveAndSlide();
            if (GetGroundHeight != null)
            {
                float ground = GetGroundHeight(GlobalPosition.X, GlobalPosition.Z);
                if (GlobalPosition.Y < ground) GlobalPosition = new Vector3(GlobalPosition.X, ground, GlobalPosition.Z);
            }

            if (!down && IsOnFloor())
            {
                // it comes down: with a thud, and from a high fall it stays there
                if (fall > 6f) OnImpact?.Invoke(GlobalPosition, Mathf.Clamp((fall - 6f) / (FallStops - 6f), 0f, 1f));
                if (fall >= FallStops) Velocity = Vector3.Zero;
            }

            // nose down while it falls, level once it lies on the ground
            float pitch = IsOnFloor() ? 0f : -0.5f;
            _pitchVisRad = Mathf.Lerp(_pitchVisRad, pitch, Mathf.Clamp(dt * 1.6f, 0f, 1f));
            _rollRad = IsOnFloor() ? Mathf.Lerp(_rollRad, 0f, Mathf.Clamp(dt * 4f, 0f, 1f)) : _rollRad + 0.5f * dt;
            if (_airframe != null) _airframe.Rotation = new Vector3(_pitchVisRad, 0f, _rollRad);
            _speed = speed;

            // 20 s: wedged somewhere without a floor, it can still be got on again
            if ((IsOnFloor() && (speed < 0.6f || Velocity.LengthSquared() < 0.01f)) || _fallTime >= 20f)
            {
                _speed = 0f;
                Velocity = Vector3.Zero;
                _rollRad = _pitchVisRad = 0f;
                if (_airframe != null) _airframe.Rotation = Vector3.Zero;
                IsGrounded = true;
                EndFall();
            }
        }

        public void Park(Vector3 pos, float headingRad)
        {
            EndFall();
            IsPiloted = false;
            IsGrounded = true;
            _speed = 0f;
            Velocity = Vector3.Zero;
            GlobalPosition = pos;
            Rotation = new Vector3(0f, headingRad, 0f);
            _rollRad = 0f;
            _pitchVisRad = 0f;
            if (_airframe != null) _airframe.Rotation = Vector3.Zero;
            if (_collider != null) _collider.Disabled = false;
            if (_cam != null) _cam.Current = false;
            ApplyCameraMode();
        }

        public void CarryBy(Vector3 delta)
        {
            if (!IsFalling && (!IsPiloted || IsGrounded))
                GlobalPosition += delta;
        }

        public override void _Input(InputEvent @event)
        {
            if (!IsPiloted) return;
            if (InputSource is KeyboardMouseSeatInputSource km)
                km.HandleInput(@event);
        }

        // per frame, like the rider on foot: the camera rides on it
        public override void _Process(double delta)
        {
            float dt = Mathf.Min((float)delta, 0.05f);
            if (!IsPiloted)
            {
                if (IsFalling)
                {
                    TickFall(dt);
                    _propSpinDeg = Mathf.PosMod(_propSpinDeg + 400f * dt, 360f);
                    if (_propeller != null) _propeller.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(_propSpinDeg));
                    return;
                }
                if (!IsOnFloor())
                {
                    Vector3 v = Velocity;
                    v.Y = Mathf.Max(v.Y - 18f * dt, -25f);
                    Velocity = v;
                    MoveAndSlide();
                }
                _propSpinDeg = Mathf.PosMod(_propSpinDeg + 90f * dt, 360f);
                if (_propeller != null) _propeller.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(_propSpinDeg));
                return;
            }

            InputSource ??= new KeyboardMouseSeatInputSource(0);
            SeatInputState input = InputSource.Sample(dt);
            LastInputState = input;
            InputSource.NotifyFrameConsumed();

            if (input.CameraTogglePressed)
                SetRiderCamera(!IsThirdPerson);

            Vector2 look = input.Look(dt);
            if (look.LengthSquared() > 0f)
            {
                _headYaw = Mathf.Clamp(_headYaw + look.X, -1.6f, 1.6f);
                _headPitch = Mathf.Clamp(_headPitch + look.Y, -0.8f, 0.8f);
            }

            float throttle = Mathf.Clamp(input.Move.Y, -1f, 1f);
            float steerIn = Mathf.Clamp(input.Move.X, -1f, 1f); // a positive turn is to the right: Handedness
            bool climb = input.JumpHeld || input.BikeBrakeHeld;
            bool descend = throttle < -0.05f;
            IsBraking = descend;

            // DesertFlight.ForwardSpeed
            float top = Mathf.Max(CruiseSpeed, BoostSpeed);
            if (throttle > 0.05f)
            {
                _speed = Mathf.Min(top, _speed + 9f * throttle * (1f - _speed / Mathf.Max(1f, top)) * dt);
            }
            else
            {
                float drag = throttle < -0.05f
                    ? -throttle * (IsGrounded ? 14f : 4f)
                    : (IsGrounded ? 2.2f : 0.65f);
                _speed = Mathf.Max(0f, _speed - drag * dt);
            }

            // Yaw rate scales with speed
            float spFrac = Mathf.Clamp(_speed / 1.8f, 0f, 1f);
            float yawRate = steerIn * TurnSpeed * spFrac * (IsGrounded ? 1.0f : 0.84f);
            RotateY(yawRate * dt);

            float sandY = GetGroundHeight != null ? GetGroundHeight(GlobalPosition.X, GlobalPosition.Z) : 0f;
            AltitudeMeters = Mathf.Max(0f, GlobalPosition.Y - sandY);
            float ceilingY = GetCeilingWorldY != null
                ? GetCeilingWorldY(GlobalPosition, IsGrounded)
                : sandY + DefaultCeilingOverSand;
            float headroom = ceilingY - GlobalPosition.Y;

            // DesertFlight.VerticalSpeed
            float targetVy;
            if (IsGrounded && (!climb || descend || _speed < TakeoffSpeed || headroom <= 0f))
                targetVy = -4f;
            else if (descend || _speed < StallSpeed)
                targetVy = -5f;
            else if (climb && _speed >= TakeoffSpeed)
                targetVy = Mathf.Clamp(headroom * 2f, 0f, ClimbSpeed);
            else
                targetVy = 0f;

            _prevVy = Velocity.Y;
            float nextVy = IsGrounded && targetVy <= 0f
                ? -4f
                : Mathf.MoveToward(IsGrounded ? Mathf.Max(0f, Velocity.Y) : Velocity.Y, targetVy, 15f * dt);

            Vector3 fwd = -Transform.Basis.Z;
            fwd.Y = 0f;
            fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Forward;

            Velocity = new Vector3(fwd.X * _speed, nextVy, fwd.Z * _speed);
            MoveAndSlide();

            IsGrounded = IsOnFloor();
            if (IsGrounded && !_wasGrounded && _prevVy < -6.5f)
                OnImpact?.Invoke(GlobalPosition, Mathf.Clamp((-_prevVy - 6.5f) / 14f, 0f, 1f));
            _wasGrounded = IsGrounded;

            // Visual banking & pitch
            float targetRoll = IsGrounded ? 0f : steerIn * Mathf.DegToRad(34f) * Mathf.Clamp(_speed / 14f, 0f, 1f);
            _rollRad = Mathf.Lerp(_rollRad, targetRoll, Mathf.Clamp(dt * 5.5f, 0f, 1f));
            float targetPitch = IsGrounded ? 0f : Mathf.Clamp(Mathf.Atan2(Velocity.Y, Mathf.Max(_speed, 4f)), -0.48f, 0.48f);
            _pitchVisRad = Mathf.Lerp(_pitchVisRad, targetPitch, Mathf.Clamp(dt * 4.5f, 0f, 1f));

            if (_airframe != null)
                _airframe.Rotation = new Vector3(_pitchVisRad, 0f, _rollRad);

            Throttle = Mathf.Clamp(throttle, 0f, 1f);
            float revsTarget = Mathf.Lerp(0.16f, 0.95f, Throttle);
            Revs = Mathf.MoveToward(Revs, revsTarget, (revsTarget > Revs ? 2.6f : 1.7f) * dt);

            float propRate = Mathf.Lerp(210f, 1320f, Mathf.Clamp(throttle, 0.15f, 1f));
            _propSpinDeg = Mathf.PosMod(_propSpinDeg + propRate * dt, 360f);
            if (_propeller != null)
                _propeller.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(_propSpinDeg));

            if (_cam != null)
            {
                float open = Mathf.Clamp(_speed / Mathf.Max(1f, top), 0f, 1f) * 8f;
                float wide = BaseFovDeg + open;
                if (ViewAspect != null) wide = PlayerRig.ViewFieldMoving(PlayerRig.ViewFieldStanding(BaseFovDeg, ViewAspect()), open, ViewAspect());
                _cam.Fov = Mathf.Lerp(_cam.Fov, wide, Mathf.Clamp(dt * 8f, 0f, 1f));
                if (!IsThirdPerson)
                    _cam.Rotation = new Vector3(_headPitch, _headYaw, 0f);
            }

            OnVehicleTick?.Invoke(_speed, false, IsBraking);
        }
    }
}
