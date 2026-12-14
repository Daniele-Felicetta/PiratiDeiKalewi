using System;
using System.Collections.Generic;
using Godot;

namespace DesertPrototype
{
    /// <summary>
    /// The organs' glow: acid green in time with the beat, brighter as it hunts, turning yellow while the blow charges, dying
    /// out with the jellyfish. Unity set the emission of each renderer; here the organs, the inside and the gel wear one of
    /// a few shared copies of their own material (the glow in tenths, the charge in quarters), so no jellyfish makes
    /// materials of its own. The enemy's white hit flash puts its own material on the same surfaces and then gives back the
    /// one it found: while the flash is on the glow keeps its hands off, and it dresses them again once it is over.
    /// One light without shadows, as in Unity, fading out with distance.
    /// </summary>
    public partial class DesertJellyRig
    {
        private const int GlowSteps = 29, ChargeSteps = 4;   // the glow from 0 to 2.8 in tenths; the charge 0, 1/3, 2/3, 1
        private static readonly Dictionary<Material, Material[]> GlowLevels = new();
        private static readonly Color OrganHot = new(1f, 0.95f, 0.45f), GelHot = new(1f, 0.95f, 0.60f);
        private static readonly Color LightCalm = new(0.55f, 1f, 0.2f), LightHot = new(1f, 0.95f, 0.5f);

        private MeshInstance3D _organs, _inner, _gel;
        private StandardMaterial3D _organBase, _innerBase, _gelBase;
        private Material[] _organLevels, _innerLevels, _gelLevels;
        private Material _organShown;
        private bool _glowBound, _lightOn = true;
        private int _glowKey = -1;
        private float _glow = 1f;
        private OmniLight3D _light;

        private void MakeLight(Vector3 at)
        {
            _light = new OmniLight3D
            {
                Name = "OrganLight",
                Position = at,
                LightColor = LightCalm,
                LightEnergy = 0.9f,
                OmniRange = 4.6f,
                ShadowEnabled = false,
                DistanceFadeEnabled = true,
                DistanceFadeBegin = 28f,
                DistanceFadeLength = 10f
            };
            AddChild(_light);
        }

        /// <summary>On the first step, once the enemy has tinted and remembered the materials it flashes.</summary>
        private void BindGlow()
        {
            _glowBound = true;
            _organs = _skeleton.GetNodeOrNull<MeshInstance3D>("m_luce");
            _inner = _skeleton.GetNodeOrNull<MeshInstance3D>("m_interno");
            _gel = _skeleton.GetNodeOrNull<MeshInstance3D>("m_gel");
            _organBase = BaseOf(_organs);
            _innerBase = BaseOf(_inner);
            _gelBase = BaseOf(_gel);
            _organLevels = LevelsOf(_organBase);
            _innerLevels = LevelsOf(_innerBase);
            _gelLevels = LevelsOf(_gelBase);
            if (_organBase == null) _organs = null;   // the organs are what tells whether the flash is on
        }

        private static StandardMaterial3D BaseOf(MeshInstance3D mesh) =>
            mesh?.Mesh != null && mesh.Mesh.GetSurfaceCount() > 0 && mesh.GetActiveMaterial(0) is StandardMaterial3D m && m.EmissionEnabled ? m : null;

        private static Material[] LevelsOf(StandardMaterial3D basis)
        {
            if (basis == null) return null;
            if (!GlowLevels.TryGetValue(basis, out Material[] levels)) GlowLevels[basis] = levels = new Material[GlowSteps * ChargeSteps];
            return levels;
        }

        private void Glow(float dt, float gather, float thrust, float contract, bool hunting, float phase)
        {
            float target = _dead ? 0.04f : 1f + 0.3f * contract + 2.6f * gather + 3.2f * thrust + 1.6f * _spasm + (hunting ? 0.35f : 0f);
            if (!_dead) target *= (hunting ? 1.4f : 0.85f) * (1f + 0.10f * MathF.Sin(_clock * 3.1f + phase));
            _glow = Mathf.Lerp(_glow, target, 1f - MathF.Exp(-(target > _glow ? 14f : _dead ? 1.1f : 5f) * dt));
            float charge = _dead ? 0f : Math.Clamp(gather * 0.7f + thrust * 0.9f + _spasm * 0.5f, 0f, 1f);   // dead, it stays green

            // not while a flash is on, or its white would be taken for the organs' own material
            if (!_glowBound && (_rig == null || _rig.IsDead || _rig.HitPulse <= 0f)) BindGlow();
            if (_organs != null)
            {
                Material shown = _organs.GetSurfaceOverrideMaterial(0);
                if (shown != null && shown != _organBase && shown != _organShown) _glowKey = -1;   // the hit flash: wait for it
                else
                {
                    if (shown != _organShown) _glowKey = -1;   // given back after a flash, or at death
                    int key = (int)MathF.Round(MathF.Min(_glow, 2.8f) * 10f) * ChargeSteps + (int)MathF.Round(charge * (ChargeSteps - 1));
                    if (key != _glowKey)
                    {
                        _glowKey = key;
                        _organShown = Show(_organs, _organBase, _organLevels, key, OrganHot, 2.8f);
                        Show(_inner, _innerBase, _innerLevels, key, OrganHot, 2.8f);
                        Show(_gel, _gelBase, _gelLevels, key, GelHot, 2.2f);
                    }
                }
            }

            if (_light == null) return;
            bool on = _glow > 0.06f;
            if (on != _lightOn)
            {
                _lightOn = on;
                _light.Visible = on;
            }
            if (!on) return;
            _light.LightColor = LightCalm.Lerp(LightHot, Math.Clamp(gather + thrust, 0f, 1f));
            _light.LightEnergy = 0.9f * (0.35f + 0.65f * MathF.Min(_glow, 3.5f));
        }

        /// <summary>Puts on the surface the shared copy of its material for that glow and charge, made the first time.</summary>
        private static Material Show(MeshInstance3D mesh, StandardMaterial3D basis, Material[] levels, int key, Color hot, float cap)
        {
            if (mesh == null || basis == null) return null;
            Material m = levels[key];
            if (m == null)
            {
                var copy = (StandardMaterial3D)basis.Duplicate();
                copy.EmissionEnergyMultiplier = basis.EmissionEnergyMultiplier * MathF.Min(key / ChargeSteps * 0.1f, cap);
                copy.Emission = basis.Emission.SrgbToLinear().Lerp(hot, key % ChargeSteps / (float)(ChargeSteps - 1)).LinearToSrgb();
                levels[key] = m = copy;
            }
            mesh.SetSurfaceOverrideMaterial(0, m);
            return m;
        }
    }
}
