using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>How a body answers a blow and how it goes: the flash of a hit that fades out instead of blinking off, the
    /// flinch the way the blow went, the leaper's jump (a crouch, an arc onto its quarry, a landing that turns into the
    /// blow), and the moment a dead body meets the ground.</summary>
    public partial class EnemyRig
    {
        /// <summary>A leaper springs (after its crouch).</summary>
        public Action<EnemyRig> OnLeap { get; set; }
        /// <summary>A dead body met the ground: where, and how fast it came down (m/s).</summary>
        public Action<EnemyRig, Vector3, float> OnBodyLanded { get; set; }
        /// <summary>How far a body thrown by its death topples over, the way it was thrown (radians): an upright one nearly
        /// lies down; one that flies level (a bird) set this low and lays itself out.</summary>
        public float DeathTopple { get; set; } = Mathf.Pi * 0.48f;

        // ------------------------------------------------------------------ the flash of a hit
        private const float FlashSeconds = 0.16f;
        private static readonly float[] FlashLevels = { 0.85f, 0.5f, 0.27f, 0.1f };
        private static StandardMaterial3D[] s_flashFade;
        private readonly List<GeometryInstance3D> _flashMeshes = new();
        private int _flashLevel = -1;

        private static int FlashLevelAt(float left) =>
            Math.Clamp((int)((1f - left / FlashSeconds) * FlashLevels.Length), 0, FlashLevels.Length - 1);

        /// <summary>Light added over the body, bright at the blow and fading in a few steps (-1: none). Drawn as an overlay, so
        /// what the body is made of shows through; a body already coated (ice) takes the old white swap instead.</summary>
        private void ShowFlash(int level)
        {
            if (level == _flashLevel) return;
            _flashLevel = level;
            if (s_flashFade == null)
            {
                s_flashFade = new StandardMaterial3D[FlashLevels.Length];
                for (int i = 0; i < FlashLevels.Length; i++)
                {
                    float l = FlashLevels[i];
                    s_flashFade[i] = new StandardMaterial3D
                    {
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                        AlbedoColor = new Color(l, l * 0.94f, l * 0.88f),
                        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                        DisableReceiveShadows = true
                    };
                }
            }
            Material over = level >= 0 ? s_flashFade[level] : null;
            bool coated = false;
            foreach (GeometryInstance3D g in _flashMeshes)
            {
                if (!IsInstanceValid(g)) continue;
                if (g.MaterialOverlay != null && Array.IndexOf(s_flashFade, g.MaterialOverlay) < 0) coated = true;
                else g.MaterialOverlay = over;
            }
            bool white = level is 0 or 1;
            if (_mat != null)
                _mat.AlbedoColor = white ? new Color(1f, 0.85f, 0.85f) : new Color(_baseColor.R * VisualTintR, _baseColor.G * VisualTintG, _baseColor.B * VisualTintB);
            if (!coated && !_swapped) return;
            _swapped = white && coated;
            foreach (var (mesh, surf, orig) in _flashSurfaces)
            {
                if (!IsInstanceValid(mesh) || (mesh.MaterialOverlay != null && Array.IndexOf(s_flashFade, mesh.MaterialOverlay) >= 0)) continue;
                mesh.SetSurfaceOverrideMaterial(surf, _swapped ? _flashMat : orig);
            }
        }

        private bool _swapped;

        private void TickFlash(float dt)
        {
            if (_flashTimer <= 0f) return;
            _flashTimer -= dt;
            ShowFlash(_flashTimer <= 0f ? -1 : FlashLevelAt(_flashTimer));
        }

        // ------------------------------------------------------------------ the flinch
        private Vector3 _flinchAxis = Vector3.Right;

        /// <summary>Direction of the last blow in local rig space (used by procedural bodies for per-bone flinch).</summary>
        public Vector3 HitImpulseLocal { get; private set; } = Vector3.Back;

        /// <summary>Current hit recoil envelope (1 at impact, decaying to 0).</summary>
        public float HitRecoilStrength => _hitRecoil;

        /// <summary>A blow going <paramref name="hitDir"/> pushes the top of the body that way (from the front, back).</summary>
        private void Flinch(Vector3 hitDir)
        {
            Vector3 local = GlobalTransform.Basis.Orthonormalized().Transposed() * hitDir;
            HitImpulseLocal = local.LengthSquared() > 1e-4f ? local.Normalized() : Vector3.Back;
            var flat = new Vector3(local.X, 0f, local.Z);
            _flinchAxis = flat.LengthSquared() > 1e-4f ? Vector3.Up.Cross(flat.Normalized()) : Vector3.Right;
        }

        /// <summary>The tilt of the flinch, as a rotation of the visual: snapped at the blow, easing back with a light spring settle.</summary>
        private Vector3 FlinchTilt(float most)
        {
            float s = _hitRecoil * _hitRecoil * (3f - 2f * _hitRecoil);
            float spring = MathF.Sin((1f - _hitRecoil) * Mathf.Pi * 2.2f) * _hitRecoil * 0.16f;
            return _flinchAxis * ((s + spring) * most);
        }

        // ------------------------------------------------------------------ the leap
        private enum Leap { None, Crouch, Air, Land }
        private const float CrouchSeconds = 0.2f, LandSeconds = 0.22f;
        private Leap _leap;
        private float _leapSpeed, _leapAir, _leapGo;

        /// <summary>The leaper (Unity's dash, made a jump): from 2.6-7.5 m, with its quarry in sight and on its level, it
        /// crouches, springs in an arc that comes down just in reach, and swings as it lands.</summary>
        private bool StepLeaper(float dt, ref Vector3 vel, Vector3 target, Vector3 flatToTarget, float dist)
        {
            _leapCooldown -= dt;
            float reach = MeleeReach > 0f ? MeleeReach : AttackRange;
            switch (_leap)
            {
                case Leap.Crouch:
                    _leapTimer -= dt;
                    vel.X = vel.Z = 0f;
                    if (flatToTarget.LengthSquared() > 0.01f) _leapDir = _leapDir.Slerp(flatToTarget.Normalized(), Math.Clamp(dt * 10f, 0f, 1f)).Normalized();
                    FaceDirection(_leapDir, dt * 14f);
                    if (_leapTimer > 0f) return true;
                    // the arc: long enough to be seen, short enough to be a pounce
                    _leapGo = Math.Clamp(dist - reach * 0.55f, 1.2f, 7f);
                    _leapAir = Math.Clamp(0.3f + 0.045f * _leapGo, 0.36f, 0.62f);
                    _leapSpeed = _leapGo / _leapAir;
                    vel.Y = Gravity * _leapAir * 0.5f;
                    vel.X = _leapDir.X * _leapSpeed;
                    vel.Z = _leapDir.Z * _leapSpeed;
                    _leap = Leap.Air;
                    _leapTimer = 0f;
                    OnLeap?.Invoke(this);
                    return true;
                case Leap.Air:
                    _leapTimer += dt;
                    vel.X = _leapDir.X * _leapSpeed;
                    vel.Z = _leapDir.Z * _leapSpeed;
                    if ((_leapTimer > 0.12f && IsOnFloor()) || _leapTimer > _leapAir + 0.8f)
                    {
                        _leap = Leap.Land;
                        _leapTimer = LandSeconds;
                        if (dist < reach + 0.6f && _attackCooldown <= 0f) BeginMelee(dist);
                    }
                    return true;
                case Leap.Land:
                    _leapTimer -= dt;
                    float slide = MathF.Exp(-14f * dt);
                    vel.X *= slide;
                    vel.Z *= slide;
                    if (_leapTimer <= 0f) _leap = Leap.None;
                    return true;
            }
            if (_leapCooldown <= 0f && _meleeLock <= 0f && dist > 2.6f && dist < 7.5f && MathF.Abs(target.Y - GlobalPosition.Y) < 0.8f
                && IsOnFloor() && Sees(GlobalPosition + Vector3.Up * 1.4f, target + Vector3.Up * 1.1f, dt))
            {
                _leapDir = flatToTarget.Normalized();
                _leap = Leap.Crouch;
                _leapTimer = CrouchSeconds;
                _leapCooldown = 3.5f + GD.Randf() * 2f;
                vel.X = vel.Z = 0f;
                return true;
            }
            return false;
        }

        private void EndLeap() => _leap = Leap.None;

        /// <summary>The body of the leap: it sinks into its knees and leans in, stretches out in the air, and lands heavy.</summary>
        private Vector3 LeapTilt() => _leap switch
        {
            Leap.Crouch => new Vector3(-0.22f * (1f - _leapTimer / CrouchSeconds), 0f, 0f),
            Leap.Air => new Vector3(-0.34f + 0.3f * Math.Clamp(_leapTimer / MathF.Max(0.1f, _leapAir), 0f, 1f), 0f, 0f),
            Leap.Land => new Vector3(-0.16f * (_leapTimer / LandSeconds), 0f, 0f),
            _ => Vector3.Zero
        };

        private Vector3 LeapSquash()
        {
            float h = _leap switch
            {
                Leap.Crouch => 1f - 0.16f * (1f - _leapTimer / CrouchSeconds),
                Leap.Air => 1.07f,
                Leap.Land => 1f - 0.14f * (_leapTimer / LandSeconds),
                _ => 1f
            };
            float w = 1f / MathF.Sqrt(h);
            return new Vector3(w, h, w);
        }

        // ------------------------------------------------------------------ the body comes down
        private bool _bodyLanded;

        private void Landed(float speed)
        {
            if (_bodyLanded) return;
            _bodyLanded = true;
            OnBodyLanded?.Invoke(this, GlobalPosition, speed);
        }
    }
}
