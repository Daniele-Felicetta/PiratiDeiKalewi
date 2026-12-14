using System;
using Godot;

namespace GodotKit
{
    /// <summary>What a <see cref="Flashlight"/> reports, so the game can make a sound or say something.</summary>
    public enum FlashlightEvent { On, Off, Empty, Swapping, Swapped, Died, Low, Sputter }

    /// <summary>
    /// A hand torch: a shadowed beam that trails the gaze a little, a weak wide halo and a battery that runs down.
    /// Dimmed when a surface is close (a wall at arm's length would burn white); orange, narrow and flickering as the
    /// battery dies; at zero it takes a spare after a moment of dark. The game decides when it is switched, where it is
    /// held (<see cref="Gaze"/>) and what to say (<see cref="OnEvent"/>).
    /// </summary>
    public partial class Flashlight : Node3D
    {
        /// <summary>Seconds of light in a fresh battery.</summary>
        public const float FullSeconds = 210f;
        public const float SwapSeconds = 1.5f;
        public const int MaxSpares = 5;

        private const float BeamEnergy = 118f, SpillEnergy = 2.6f;
        private const float BeamRange = 42f, BeamHalfAngle = 39f;
        /// <summary>Surfaces closer than this are lit as if they stood this far.</summary>
        private const float NearDistance = 8f;

        public bool On { get; private set; }
        public float Charge { get; private set; } = 1f;
        public int Spares { get; private set; } = 1;
        public bool Swapping => _swap > 0f;
        public float SwapProgress => _swap > 0f ? 1f - _swap / SwapSeconds : 0f;
        public bool Lit => On && Charge > 0f && _swap <= 0f;

        /// <summary>The eye the torch follows.</summary>
        public Func<Transform3D> Gaze { get; set; }
        public Action<FlashlightEvent> OnEvent { get; set; }
        /// <summary>Bodies the beam's range finder looks through: the holder and what they ride.</summary>
        public Godot.Collections.Array<Rid> Ignore { get; } = new();

        private readonly SpotLight3D _beam, _spill;
        private Quaternion _aim = Quaternion.Identity;
        private bool _aimed, _resumeOn;
        private float _swap, _stutter, _stutterCool, _lowWarn, _near = 1f;
        private static ImageTexture _cookie;

        public Flashlight()
        {
            ProcessPriority = 100;   // after the camera has moved
            _beam = new SpotLight3D
            {
                SpotRange = BeamRange,
                SpotAngle = BeamHalfAngle,
                SpotAttenuation = 2f,
                SpotAngleAttenuation = 2f,
                ShadowEnabled = true,
                Visible = false
            };
            // a wide, weak halo: the light that bounces around the beam, without which everything outside it is pitch black
            _spill = new SpotLight3D { SpotRange = 9f, SpotAngle = 62.5f, SpotAttenuation = 2f, Visible = false };
            AddChild(_beam);
            AddChild(_spill);
        }

        public override void _Ready() => _beam.LightProjector = Cookie();

        /// <summary>Layers the torch neither lights nor casts shadows from (the holder's hands and body).</summary>
        public void HideFrom(uint unlit, uint unshadowed)
        {
            _beam.LightCullMask = _spill.LightCullMask = 0xFFFFF & ~unlit;
            _beam.ShadowCasterMask = 0xFFFFF & ~unshadowed;
        }

        public void Toggle()
        {
            if (_swap > 0f) return;
            if (!On)
            {
                if (Charge <= 0f)
                {
                    OnEvent?.Invoke(FlashlightEvent.Off);
                    if (Spares > 0) StartSwap(true);
                    else OnEvent?.Invoke(FlashlightEvent.Empty);
                    return;
                }
                On = true;
                OnEvent?.Invoke(FlashlightEvent.On);
            }
            else
            {
                On = false;
                OnEvent?.Invoke(FlashlightEvent.Off);
            }
        }

        public void SwapBattery()
        {
            if (_swap > 0f || Spares <= 0 || Charge > 0.8f) return;
            StartSwap(On);
        }

        public void AddSpare() => Spares = Mathf.Min(MaxSpares, Spares + 1);

        public void SwitchOff() => On = false;

        /// <summary>A fresh battery, switched off; the spares are kept.</summary>
        public void Recharge()
        {
            On = false;
            Charge = 1f;
            _swap = _stutter = 0f;
        }

        /// <summary>As at the start of a game: full, off, one spare.</summary>
        public void Reset()
        {
            Recharge();
            Spares = 1;
        }

        private void StartSwap(bool resume)
        {
            if (Spares <= 0) return;
            Spares--;
            _resumeOn = resume;
            On = false;
            _swap = SwapSeconds;
            OnEvent?.Invoke(FlashlightEvent.Swapping);
        }

        /// <summary>The battery's part of a frame (drain, swap, warnings).</summary>
        public void Advance(float dt)
        {
            if (_swap > 0f)
            {
                _swap -= dt;
                if (_swap > 0f) return;
                _swap = 0f;
                Charge = 1f;
                On = _resumeOn;
                _lowWarn = 0f;
                OnEvent?.Invoke(FlashlightEvent.Swapped);
                return;
            }
            if (!On) return;
            Charge = Mathf.Max(0f, Charge - dt / FullSeconds);
            if (Charge <= 0f)
            {
                On = false;
                if (Spares > 0) StartSwap(true);
                else OnEvent?.Invoke(FlashlightEvent.Died);
            }
            else if (Charge < 0.2f)
            {
                _lowWarn -= dt;
                if (_lowWarn <= 0f)
                {
                    _lowWarn = 20f;
                    OnEvent?.Invoke(FlashlightEvent.Low);
                }
            }
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            Advance(dt);
            if (Gaze == null) return;

            Transform3D view = Gaze();
            Vector3 forward = -view.Basis.Z.Normalized(), right = view.Basis.X.Normalized(), up = view.Basis.Y.Normalized();
            Quaternion want = Basis.LookingAt(forward, up).GetRotationQuaternion(); // from the axes: the view is mirrored
            _aim = _aimed ? _aim.Normalized().Slerp(want, 1f - Mathf.Exp(-26f * dt)) : want;   // a hand, not glued to the head (kept unit: a debug build refuses a drifted one)
            _aimed = true;

            float power = Power(dt);
            _beam.Visible = _spill.Visible = power > 0.004f;
            if (!_beam.Visible)
            {
                _near = 1f;
                return;
            }

            // not through a wall right ahead
            float ahead = 0.25f;
            if (Ray(view.Origin, forward, 0.5f, out float wall, out _)) ahead = Mathf.Clamp(wall - 0.12f, 0.04f, 0.25f);
            GlobalTransform = new Transform3D(new Basis(_aim), view.Origin + right * 0.08f - up * 0.05f + forward * ahead);

            float wanted = Proximity();
            _near = wanted < _near ? wanted : Mathf.Lerp(_near, wanted, 1f - Mathf.Exp(-5f * dt));
            float full = Mathf.Clamp(Charge / 0.4f, 0f, 1f);
            _beam.LightColor = _spill.LightColor = new Color(1f, 0.58f, 0.26f).Lerp(new Color(1f, 0.93f, 0.80f), Mathf.Clamp(Charge / 0.45f, 0f, 1f));
            _beam.SpotRange = Mathf.Lerp(20f, BeamRange, full);
            _beam.SpotAngle = Mathf.Lerp(30f, BeamHalfAngle, full) * Mathf.Lerp(1.32f, 1f, Mathf.SmoothStep(0.06f, 0.3f, _near));
            _beam.LightEnergy = BeamEnergy * power * _near;
            _spill.LightEnergy = SpillEnergy * power * _near;
        }

        /// <summary>Brightness 0..1 as the battery sags: weaker below 30%, sputtering near the end.</summary>
        private float Power(float dt)
        {
            if (!Lit) return 0f;
            float k = Charge >= 0.30f ? 1f : Mathf.Lerp(0.36f, 1f, Mathf.Clamp(Charge / 0.30f, 0f, 1f));
            _stutterCool -= dt;
            float low = Charge < 0.22f ? 1f - Charge / 0.22f : 0f;
            if (_stutter > 0f) _stutter -= dt;
            else if (_stutterCool <= 0f && GD.Randf() < 1.5f * low * low * dt)
            {
                _stutter = (float)GD.RandRange(0.04, 0.10 + 0.25 * low);
                _stutterCool = 0.12f;
                if (GD.Randf() < 0.45f) OnEvent?.Invoke(FlashlightEvent.Sputter);
            }
            return _stutter > 0f ? k * (float)GD.RandRange(0.02, 0.22) : k;
        }

        /// <summary>The nearest surface facing the beam, sampled on its centre and on a ring around it.</summary>
        private float Proximity()
        {
            Basis b = _beam.GlobalTransform.Basis;
            Vector3 origin = _beam.GlobalPosition, forward = -b.Z.Normalized(), right = b.X.Normalized(), up = b.Y.Normalized();
            float distance = NearDistance;
            for (int i = 0; i < 9; i++)
            {
                Vector3 dir = forward;
                if (i > 0)
                {
                    float a = (i - 1) * Mathf.Pi / 4f;
                    dir = forward * 0.9063078f + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * 0.4226183f;
                }
                // a floor grazed by the low rays must not halve the beam in an open corridor
                if (Ray(origin, dir, NearDistance, out float d, out Vector3 normal) && normal.Dot(-dir) > 0.5f)
                    distance = Mathf.Min(distance, d);
            }
            float scale = distance * distance / (NearDistance * NearDistance);
            return Mathf.Clamp(scale * Mathf.Lerp(0.6f, 1f, Mathf.SmoothStep(0.08f, 0.5f, scale)), 0.0001f, 1f);
        }

        private bool Ray(Vector3 from, Vector3 dir, float length, out float distance, out Vector3 normal)
        {
            using var query = PhysicsRayQueryParameters3D.Create(from, from + dir * length, 0xFFFFFFFF, Ignore);
            using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0)
            {
                distance = length;
                normal = Vector3.Zero;
                return false;
            }
            distance = from.DistanceTo(hit["position"].AsVector3());
            normal = hit["normal"].AsVector3();
            return true;
        }

        /// <summary>A hot centre, a soft rim and the faint ring of a reflector: a real torch beam is not a flat disc.</summary>
        private static ImageTexture Cookie()
        {
            if (_cookie != null) return _cookie;
            const int size = 128;
            using var image = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float core = Mathf.Lerp(1f, 0.55f, Mathf.SmoothStep(0f, 0.85f, r));
                    float edge = 1f - Mathf.SmoothStep(0.70f, 1.0f, r);
                    float ring = (r - 0.62f) / 0.06f, dip = (r - 0.44f) / 0.05f;
                    float a = Mathf.Clamp(core * edge * (1f + 0.10f * Mathf.Exp(-ring * ring) - 0.12f * Mathf.Exp(-dip * dip)), 0f, 1f);
                    image.SetPixel(x, y, new Color(a, a, a));
                }
            return _cookie = ImageTexture.CreateFromImage(image);
        }
    }
}
