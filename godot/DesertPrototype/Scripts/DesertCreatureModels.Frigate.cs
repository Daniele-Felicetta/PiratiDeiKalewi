using System;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>Pirati dei Kalewi's frigatebird, the man-o'-war bird that flies in place of the eye: a black body, a hooked
    /// bill, the red pouch of its throat (blown up while it hunts), long wings bent like an M that beat, glide and fold back
    /// for the dive, and the forked tail that opens and shuts like shears. Built round its own origin, y up, z to the
    /// front.</summary>
    public static partial class DesertCreatureModels
    {
        public static Node3D Frigate(EnemyRig rig) => new FrigateBody(rig);

        private partial class FrigateBody : CreatureBody
        {
            // where the inner wing ends and the outer begins (the wrist), in the inner wing's own frame
            private static readonly Vector3 Wrist = new(0.56f, 0f, 0.02f);
            private const float Dihedral = 14f, Droop = -20f, Beat = 34f;

            private static ArrayMesh _trunk, _head, _pouch, _arm, _hand, _streamer;
            private static StandardMaterial3D _plume, _bill, _sac, _eyeLit;

            private readonly Node3D _body, _neck, _pouchNode;
            private readonly Node3D[] _arms = new Node3D[2], _hands = new Node3D[2], _tails = new Node3D[2];
            private float _beat, _beating;

            public FrigateBody(EnemyRig rig) : base(rig)
            {
                Sculpt();
                rig.DeathTopple = 0.12f;   // it falls level and lies on its belly (Animate), not on its side
                _body = new Node3D { Position = new Vector3(0f, 0.5f, 0f) };
                AddChild(_body);
                // the trunk is turned round its length: laid along z, a little flatter than it is wide
                _body.AddChild(new MeshInstance3D { Mesh = _trunk, Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f), Scale = new Vector3(1.05f, 1f, 0.82f) });
                _neck = new Node3D { Position = new Vector3(0f, 0.05f, 0.36f) };
                _body.AddChild(_neck);
                _neck.AddChild(new MeshInstance3D { Mesh = _head });
                _pouchNode = new MeshInstance3D { Mesh = _pouch, Position = new Vector3(0f, -0.1f, -0.02f) };
                _neck.AddChild(_pouchNode);
                for (int s = 0; s < 2; s++)
                {
                    // the left side is the right one in a mirror
                    var side = new Node3D { Name = s == 0 ? "Right" : "Left", Scale = new Vector3(s == 0 ? 1f : -1f, 1f, 1f) };
                    _body.AddChild(side);
                    // a span of about 2.3 m: a frigatebird's, and narrow enough for the catacombs
                    _arms[s] = new Node3D { Position = new Vector3(0.09f, 0.05f, 0.1f), Scale = Vector3.One * 0.85f };
                    side.AddChild(_arms[s]);
                    _arms[s].AddChild(new MeshInstance3D { Mesh = _arm });
                    _hands[s] = new Node3D { Position = Wrist };
                    _arms[s].AddChild(_hands[s]);
                    _hands[s].AddChild(new MeshInstance3D { Mesh = _hand });
                    _tails[s] = new Node3D { Position = new Vector3(0.015f, -0.01f, -0.4f) };
                    side.AddChild(_tails[s]);
                    _tails[s].AddChild(new MeshInstance3D { Mesh = _streamer });
                }
            }

            protected override void Animate(float dt)
            {
                if (Rig.IsDead)
                {
                    // limp: it tips forward as it drops, and lies on its belly on the sand, the wings spread out and drooping
                    // onto it, the head down, the shears shut, the pouch gone slack
                    float k = Smooth(DeadFor / 0.5f);
                    _body.Basis = Euler(Mathf.Lerp(-25f, 6f, k), 0f, 8f * k);
                    _body.Position = new Vector3(0f, Mathf.Lerp(0.5f, 0.13f, k), 0f);
                    _neck.Basis = Euler(Mathf.Lerp(-10f, 24f, k), 30f * k, 0f);
                    for (int s = 0; s < 2; s++)
                    {
                        _arms[s].Basis = Euler(0f, Mathf.Lerp(20f, 4f, k), Mathf.Lerp(45f, -9f, k));
                        _hands[s].Basis = Euler(0f, 12f, Mathf.Lerp(-30f, -6f, k));
                        _tails[s].Basis = Euler(0f, -3f, 0f);
                    }
                    _pouchNode.Scale = Vector3.One * 0.45f;
                    return;
                }

                bool hunting = Rig.IsAwake;
                float lunge = Rig.LungeTime;
                float dive = lunge >= 0f ? Tension(lunge) : 0f;
                // it soars more than it flaps: a few strong beats, then a long glide; hunting, it beats on
                float want = hunting ? 1f : Smooth((MathF.Sin(Clock * 0.55f + Rig.Phase) - 0.3f) * 2.2f);
                _beating = Mathf.MoveToward(_beating, want * (1f - dive), dt * 1.6f);
                _beat += dt * (hunting ? 2.3f : 1.6f);
                float stroke = MathF.Sin(_beat * Mathf.Tau), lag = MathF.Sin(_beat * Mathf.Tau - 1.0f);
                float t = Clock + Rig.Phase;

                float pitch = (lunge >= 0f ? Pitch(lunge) : 0f) + MathF.Sin(t * 0.45f) * 3f;
                _body.Basis = Euler(pitch, 0f, MathF.Sin(t * 0.6f) * 7f * (1f - dive));
                _body.Position = new Vector3(0f, 0.5f + 0.035f * MathF.Cos(_beat * Mathf.Tau) * _beating, 0f);
                // the head looks about, and reaches forward into the dive
                _neck.Basis = Euler(-6f * dive + MathF.Sin(t * 0.8f) * 4f, MathF.Sin(t * 0.37f) * 14f * (1f - dive), 0f);
                _neck.Position = new Vector3(0f, 0.05f, 0.36f + 0.06f * dive);
                // the pouch is blown up red while it hunts, and throbs
                float pouch = hunting ? 1f + 0.12f * MathF.Sin(Clock * 3.1f) : 0.55f;
                _pouchNode.Scale = _pouchNode.Scale.Lerp(new Vector3(pouch, pouch * 1.1f, pouch), 1f - MathF.Exp(-4f * dt));
                for (int s = 0; s < 2; s++)
                {
                    // the inner wing beats and sweeps back into the dive; the outer droops (the M), lags the beat and folds
                    _arms[s].Basis = Euler(0f, 6f + 48f * dive, Dihedral + Beat * stroke * _beating + 18f * dive);
                    _hands[s].Basis = Euler(0f, 14f + 42f * dive, Droop + 0.55f * Beat * lag * _beating - 8f * dive);
                    // the shears: open and shut, open wide as it turns into the dive
                    float open = 7f + 6f * MathF.Sin(t * 0.9f) + 16f * dive;
                    _tails[s].Basis = Euler(-4f + 3f * MathF.Sin(t * 1.3f), -open, 0f);
                }
            }

            private static void Sculpt()
            {
                if (_trunk != null) return;
                _plume = Matte(new Color(0.035f, 0.035f, 0.045f), 0.55f, 0.25f);
                _bill = Matte(new Color(0.50f, 0.52f, 0.56f), 0.4f);
                _sac = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.80f, 0.07f, 0.05f), Roughness = 0.28f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    EmissionEnabled = true, Emission = new Color(0.55f, 0.03f, 0.02f), EmissionEnergyMultiplier = 0.35f
                };
                _eyeLit = Glow(new Color(1f, 0.5f, 0.15f), 2.2f);

                // the trunk, from the root of the tail to the neck (turned round y, laid along z by its node)
                var trunk = new MeshSculpt();
                trunk.Turn(_plume, Vector3.Zero, 16, new Vector2(0.001f, -0.44f), new Vector2(0.05f, -0.40f), new Vector2(0.10f, -0.28f),
                    new Vector2(0.145f, -0.12f), new Vector2(0.155f, 0.02f), new Vector2(0.14f, 0.16f), new Vector2(0.11f, 0.26f),
                    new Vector2(0.075f, 0.34f), new Vector2(0.001f, 0.39f));
                _trunk = trunk.Build();

                // the head, the long hooked bill and the eyes
                var head = new MeshSculpt();
                head.Turn(_plume, Vector3.Zero, 14, new Vector2(0.001f, -0.065f), new Vector2(0.055f, -0.045f), new Vector2(0.07f, 0f),
                    new Vector2(0.056f, 0.05f), new Vector2(0.001f, 0.07f));
                head.Beam(_bill, new Vector3(0f, 0f, 0.05f), new Vector3(0f, -0.018f, 0.36f), 0.036f, 0.032f);
                head.Beam(_bill, new Vector3(0f, -0.018f, 0.35f), new Vector3(0f, -0.058f, 0.385f), 0.026f, 0.022f);
                foreach (float x in new[] { -0.047f, 0.047f })
                    head.Turn(_eyeLit, new Vector3(x, 0.012f, 0.03f), 8, new Vector2(0.001f, -0.013f), new Vector2(0.013f, 0f), new Vector2(0.001f, 0.013f));
                _head = head.Build();

                // the throat's pouch, a red balloon
                var pouch = new MeshSculpt();
                pouch.Turn(_sac, Vector3.Zero, 14, new Vector2(0.001f, -0.09f), new Vector2(0.07f, -0.07f), new Vector2(0.095f, -0.02f),
                    new Vector2(0.08f, 0.03f), new Vector2(0.04f, 0.06f), new Vector2(0.001f, 0.07f));
                _pouch = pouch.Build();

                // the inner wing, from the shoulder to the wrist: a covered bone along its front, a thin web of feathers behind
                var arm = new MeshSculpt();
                arm.Beam(_plume, new Vector3(0f, 0f, 0.06f), Wrist + new Vector3(0f, 0f, 0.04f), 0.05f, 0.035f);
                Vector3 a0 = new(0f, 0.012f, 0.08f), a1 = Wrist + new Vector3(0f, 0.01f, 0.05f), b1 = Wrist + new Vector3(0f, 0f, -0.13f), b0 = new(0f, 0f, -0.25f);
                Vector3 mid = (a0 + a1) * 0.5f + new Vector3(0f, 0.025f, 0f), midBack = (b0 + b1) * 0.5f + new Vector3(0f, 0.012f, 0f);
                arm.Quad(_plume, a0, mid, midBack, b0, Vector3.Up);
                arm.Quad(_plume, mid, a1, b1, midBack, Vector3.Up);
                _arm = arm.Build();

                // the outer wing, from the wrist to the long swept tip
                var hand = new MeshSculpt();
                Vector3 le0 = new(0f, 0.01f, 0.05f), le1 = new(0.40f, 0.015f, -0.05f), tip = new(0.74f, -0.01f, -0.31f),
                    te1 = new(0.44f, 0f, -0.25f), te0 = new(0f, 0f, -0.13f);
                hand.Beam(_plume, new Vector3(0f, 0f, 0.035f), le1 + new Vector3(0f, -0.005f, -0.01f), 0.04f, 0.028f);
                hand.Quad(_plume, le0, le1, te1, te0, Vector3.Up);
                hand.Quad(_plume, le1, tip, tip, te1, Vector3.Up);
                // the ragged trailing edge of the long feathers
                for (int i = 0; i < 4; i++)
                {
                    float u = 0.15f + i * 0.2f;
                    Vector3 root = te0.Lerp(te1, u), end = root + new Vector3(0.05f, -0.005f, -0.07f);
                    hand.Quad(_plume, root + new Vector3(-0.03f, 0f, 0f), root + new Vector3(0.03f, 0f, 0f), end + new Vector3(0.012f, 0f, 0f), end, Vector3.Up);
                }
                _hand = hand.Build();

                // one blade of the forked tail
                var streamer = new MeshSculpt();
                streamer.Quad(_plume, new Vector3(-0.035f, 0f, 0f), new Vector3(0.04f, 0f, 0f), new Vector3(0.115f, -0.02f, -0.64f),
                    new Vector3(0.095f, -0.02f, -0.64f), Vector3.Up);
                _streamer = streamer.Build();
            }
        }
    }
}
