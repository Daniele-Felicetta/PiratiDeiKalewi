using System;
using Godot;

namespace DesertPrototype
{
    /// <summary>
    /// Procedural first-person pirate boarding cutlass viewmodel (3rd melee slot backed by CutlassRules).
    /// Animates 3-hit cleave combo arcs, heavy charged sweep, parry guard and crowd push.
    /// </summary>
    public partial class DesertCutlassView : Node3D
    {
        private float _swingT = 0f;
        private float _swingDur = 0.28f;
        private int _comboStep = 0;
        private bool _heavy = false;
        private bool _blocking = false;
        private float _blockBlend = 0f;

        public override void _Ready()
        {
            var steel = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.78f, 0.82f), Metallic = 0.88f, Roughness = 0.24f };
            var brass = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.58f, 0.22f), Metallic = 0.82f, Roughness = 0.34f };
            var grip = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.14f, 0.08f), Roughness = 0.86f };

            // grip, basket guard and curved blade
            AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.018f, BottomRadius = 0.020f, Height = 0.15f, RadialSegments = 8 }, MaterialOverride = grip });
            AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.055f, Height = 0.08f }, MaterialOverride = brass, Position = new Vector3(0f, 0.085f, -0.02f), Scale = new Vector3(0.65f, 1f, 1.15f) });
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.014f, 0.56f, 0.055f) }, MaterialOverride = steel, Position = new Vector3(0f, 0.37f, -0.01f) });
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.012f, 0.24f, 0.044f) }, MaterialOverride = steel, Position = new Vector3(0f, 0.73f, -0.04f), Rotation = new Vector3(0.22f, 0f, 0f) });
        }

        public void TriggerSwing(int comboStep, bool heavy)
        {
            _comboStep = comboStep;
            _heavy = heavy;
            _swingDur = heavy ? 0.38f : 0.26f;
            _swingT = _swingDur;
        }

        public void SetBlocking(bool blocking) => _blocking = blocking;

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _blockBlend = Mathf.MoveToward(_blockBlend, _blocking ? 1f : 0f, dt * 8f);
            Vector3 restPos = new(0.26f, -0.26f, -0.42f);
            Vector3 restRot = new(0.22f, -0.18f, 0.12f);
            Vector3 blockPos = new(0.02f, -0.14f, -0.34f);
            Vector3 blockRot = new(0.12f, 0.25f, 1.25f);

            Vector3 pos = restPos.Lerp(blockPos, _blockBlend);
            Vector3 rot = restRot.Lerp(blockRot, _blockBlend);

            if (_swingT > 0f)
            {
                _swingT = MathF.Max(0f, _swingT - dt);
                float u = 1f - _swingT / MathF.Max(0.01f, _swingDur);
                float slash = MathF.Sin(u * Mathf.Pi);
                float dir = (_comboStep % 2 == 0) ? 1f : -1f;
                float amp = _heavy ? 1.45f : 1.0f;
                pos += new Vector3(-0.34f * slash * dir * amp, -0.06f * slash, -0.18f * slash);
                rot += new Vector3(-0.75f * slash * amp, 1.15f * slash * dir * amp, -0.95f * slash * dir);
            }
            Position = pos;
            Rotation = rot;
        }
    }
}
