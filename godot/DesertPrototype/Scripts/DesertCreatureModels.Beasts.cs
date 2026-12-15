using System;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// Pirati dei Kalewi's beasts. The dune shark: a sand-coloured hide darker along the back, a tall dorsal fin that is all
    /// one sees of it while it swims under the sand throwing up a spray, a jaw full of teeth that gapes as it breaches, a
    /// body that flexes as it swims and lies on its side thrashing once out. The lookout parrot: a scarlet macaw with yellow
    /// and blue on its wings, a white face and a hooked beak, its long tail streaming. Built facing +Z, y up.
    /// </summary>
    public static partial class DesertCreatureModels
    {
        public static Node3D Shark(EnemyRig rig) => new SharkBody(rig);
        public static Node3D Parrot(EnemyRig rig) => new ParrotBody(rig);

        // ------------------------------------------------------------------ the dune shark
        private partial class SharkBody : CreatureBody
        {
            private const float Up = 0.4f, Under = -0.42f;
            private readonly Node3D _body, _rear, _caudal, _jaw;
            private readonly CpuParticles3D _spray;
            private float _surfaced, _wiggle;

            public SharkBody(EnemyRig rig) : base(rig)
            {
                rig.DeathTopple = 0.1f;   // it rolls over on the sand itself (Animate)
                Material hide = Cloth("shark_hide", new Color(0.74f, 0.6f, 0.4f), 0.7f);
                Material back = Cloth("shark_back", new Color(0.42f, 0.31f, 0.19f), 0.7f);
                Material belly = Cloth("shark_belly", new Color(0.9f, 0.84f, 0.7f), 0.7f);
                Material tooth = Cloth("tooth", new Color(0.95f, 0.93f, 0.86f), 0.4f);
                Material mouth = Cloth("mouth", new Color(0.35f, 0.08f, 0.07f), 0.6f);

                _body = new Node3D { Position = new Vector3(0f, Under, 0f) };
                AddChild(_body);
                // the trunk and the head, laid along z by turning round x, a little flatter than wide
                Put(_body, Part("shark_front", m =>
                {
                    m.Turn(hide, Vector3.Zero, 16, new Vector2(0.27f, -0.2f), new Vector2(0.3f, 0.1f), new Vector2(0.28f, 0.5f), new Vector2(0.22f, 0.85f),
                        new Vector2(0.13f, 1.1f), new Vector2(0.05f, 1.27f), new Vector2(0.001f, 1.32f));
                    return m;
                }), degrees: new Vector3(90f, 0f, 0f), scale: new Vector3(1f, 1f, 0.82f));
                Put(_body, Part("shark_marks", m =>
                {
                    m.Beam(back, new Vector3(0f, 0.235f, -0.2f), new Vector3(0f, 0.2f, 0.9f), 0.2f, 0.03f);
                    m.Beam(belly, new Vector3(0f, -0.23f, -0.1f), new Vector3(0f, -0.17f, 0.95f), 0.24f, 0.03f);
                    // the gill slits and the eyes
                    foreach (float x in new[] { -1f, 1f })
                    {
                        for (int i = 0; i < 4; i++) m.Box(back, new Vector3(x * 0.255f, 0f, 0.55f - i * 0.06f), new Vector3(0.02f, 0.15f, 0.012f));
                        m.Turn(Dark, new Vector3(x * 0.14f, 0.07f, 0.98f), 8, new Vector2(0.001f, -0.022f), new Vector2(0.022f, 0f), new Vector2(0.001f, 0.022f));
                    }
                    // the upper teeth along the front of the mouth
                    for (int i = 0; i < 9; i++)
                    {
                        float u = i / 8f;
                        foreach (float x in new[] { -1f, 1f })
                            m.Box(tooth, new Vector3(x * Mathf.Lerp(0.1f, 0.03f, u), -0.155f, 0.65f + u * 0.34f), new Vector3(0.016f, 0.035f, 0.014f));
                    }
                    m.Quad(mouth, new Vector3(-0.11f, -0.14f, 0.62f), new Vector3(0.11f, -0.14f, 0.62f), new Vector3(0.035f, -0.14f, 1.0f), new Vector3(-0.035f, -0.14f, 1.0f), Vector3.Down);
                    // the dorsal fin, all of it that shows above the sand
                    Vector3 f0 = new(0f, 0.2f, 0.45f), f1 = new(0f, 0.2f, -0.2f), top = new(0f, 0.95f, -0.24f), bend = new(0f, 0.62f, 0.02f);
                    foreach (float x in new[] { 0.025f, -0.025f })
                    {
                        Vector3 side = Vector3.Right * x;
                        m.Quad(back, f0 + side, bend + side * 0.6f, top, top, side);
                        m.Quad(back, f0 + side, top, f1 + side, f1 + side, side);
                    }
                    // the pectoral fins
                    foreach (float x in new[] { -1f, 1f })
                        m.Quad(hide, new Vector3(x * 0.22f, -0.1f, 0.45f), new Vector3(x * 0.24f, -0.1f, 0.18f), new Vector3(x * 0.64f, -0.26f, 0.12f),
                            new Vector3(x * 0.5f, -0.22f, 0.36f), Vector3.Up);
                    return m;
                }));
                _rear = new Node3D { Position = new Vector3(0f, 0f, -0.15f) };
                _body.AddChild(_rear);
                Put(_rear, Part("shark_back_half", m =>
                {
                    m.Turn(hide, Vector3.Zero, 14, new Vector2(0.001f, -1.3f), new Vector2(0.05f, -1.25f), new Vector2(0.1f, -1.0f), new Vector2(0.18f, -0.6f),
                        new Vector2(0.25f, -0.2f), new Vector2(0.27f, 0.05f));
                    return m;
                }), degrees: new Vector3(90f, 0f, 0f), scale: new Vector3(1f, 1f, 0.82f));
                Put(_rear, Part("shark_back_marks", m =>
                {
                    m.Beam(back, new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0.04f, -1.15f), 0.16f, 0.03f);
                    // the little second dorsal and the anal fin
                    m.Quad(back, new Vector3(0f, 0.12f, -0.75f), new Vector3(0f, 0.08f, -0.95f), new Vector3(0f, 0.28f, -0.98f), new Vector3(0f, 0.28f, -0.98f), Vector3.Right);
                    m.Quad(hide, new Vector3(0f, -0.1f, -0.8f), new Vector3(0f, -0.08f, -0.98f), new Vector3(0f, -0.24f, -1f), new Vector3(0f, -0.24f, -1f), Vector3.Right);
                    return m;
                }));
                _caudal = new Node3D { Position = new Vector3(0f, 0f, -1.25f) };
                _rear.AddChild(_caudal);
                Put(_caudal, Part("shark_tail", m =>
                {
                    m.Quad(back, new Vector3(0f, 0.06f, 0.08f), new Vector3(0f, -0.04f, 0.02f), new Vector3(0f, 0.6f, -0.38f), new Vector3(0f, 0.6f, -0.38f), Vector3.Right);
                    m.Quad(back, new Vector3(0f, 0.02f, 0.06f), new Vector3(0f, -0.05f, -0.02f), new Vector3(0f, -0.38f, -0.28f), new Vector3(0f, -0.38f, -0.28f), Vector3.Right);
                    return m;
                }));
                _jaw = new Node3D { Position = new Vector3(0f, -0.14f, 0.62f) };
                _body.AddChild(_jaw);
                Put(_jaw, Part("shark_jaw", m =>
                {
                    m.Turn(belly, new Vector3(0f, -0.03f, 0f), 10, new Vector2(0.12f, -0.03f), new Vector2(0.12f, 0.03f));
                    m.Quad(belly, new Vector3(-0.12f, -0.04f, 0f), new Vector3(0.12f, -0.04f, 0f), new Vector3(0.04f, -0.04f, 0.4f), new Vector3(-0.04f, -0.04f, 0.4f), Vector3.Down);
                    m.Quad(mouth, new Vector3(-0.11f, 0f, 0f), new Vector3(0.11f, 0f, 0f), new Vector3(0.035f, 0f, 0.38f), new Vector3(-0.035f, 0f, 0.38f), Vector3.Up);
                    for (int i = 0; i < 9; i++)
                    {
                        float u = i / 8f;
                        foreach (float x in new[] { -1f, 1f })
                            m.Box(tooth, new Vector3(x * Mathf.Lerp(0.1f, 0.03f, u), 0.02f, 0.03f + u * 0.34f), new Vector3(0.016f, 0.035f, 0.014f));
                    }
                    return m;
                }));

                _spray = new CpuParticles3D
                {
                    Amount = 28, Lifetime = 0.7f, Position = new Vector3(0f, 0.05f, 0.25f), Direction = Vector3.Up, Spread = 55f,
                    InitialVelocityMin = 1.2f, InitialVelocityMax = 2.6f, Gravity = new Vector3(0f, -9f, 0f), ScaleAmountMin = 0.6f, ScaleAmountMax = 1.4f,
                    Mesh = new BoxMesh { Size = Vector3.One * 0.05f, Material = Cloth("sand", new Color(0.86f, 0.72f, 0.48f)) },
                    LocalCoords = false, Emitting = false
                };
                AddChild(_spray);
            }

            protected override void Animate(float dt)
            {
                if (Rig.IsDead)
                {
                    // belly up on the sand, the jaw open
                    float k = Smooth(DeadFor / 0.6f);
                    _body.Position = new Vector3(0f, Mathf.Lerp(_body.Position.Y, 0.3f, k), 0f);
                    _body.Basis = Euler(0f, 0f, 160f * k);
                    _jaw.Basis = Euler(30f * k, 0f, 0f);
                    _rear.Basis = Euler(0f, 10f, 0f);
                    _spray.Emitting = false;
                    return;
                }
                float speed = new Vector2(Rig.Velocity.X, Rig.Velocity.Z).Length();
                bool under = Rig.Buried || Rig.Diving;
                _surfaced = Mathf.MoveToward(_surfaced, under ? 0f : 1f, dt * (under ? 2f : 5f));
                bool flying = !Rig.Buried && !Rig.Exposed && !Rig.Diving && !Rig.IsOnFloor();
                _wiggle += dt * (4f + speed * 2.5f + (Rig.Exposed ? 6f : 0f));
                float swing = Rig.Exposed ? 1.8f : Math.Clamp(speed / 3f, 0.25f, 1f);

                float pitch = flying ? -Math.Clamp(Rig.Velocity.Y * 5f, -35f, 35f) : 0f;
                float roll = Rig.Exposed ? 70f + 15f * MathF.Sin(Clock * 9f) : 0f;
                _body.Position = new Vector3(0f, Mathf.Lerp(Under, Up, Smooth(_surfaced)), 0f);
                _body.Basis = Euler(pitch, 0f, roll);
                _rear.Basis = Euler(0f, 14f * swing * MathF.Sin(_wiggle), 0f);
                _caudal.Basis = Euler(0f, 22f * swing * MathF.Sin(_wiggle - 1.1f), 0f);
                float gape = flying ? 38f : Rig.Exposed ? 15f + 15f * MathF.Sin(Clock * 6f) : 4f + 3f * MathF.Sin(Clock * 1.3f);
                _jaw.Basis = Euler(gape, 0f, 0f);
                _spray.Emitting = Rig.Buried && speed > 1f;
            }
        }

        // ------------------------------------------------------------------ the lookout parrot
        private partial class ParrotBody : CreatureBody
        {
            private static readonly Vector3 Wrist = new(0.26f, 0f, 0.01f);
            private readonly Node3D _body, _head;
            private readonly Node3D[] _arms = new Node3D[2], _hands = new Node3D[2];
            private readonly Node3D _tail;
            private float _beat;

            public ParrotBody(EnemyRig rig) : base(rig)
            {
                rig.DeathTopple = 0.12f;
                Material scarlet = Cloth("scarlet", new Color(0.8f, 0.08f, 0.06f), 0.55f);
                Material yellow = Cloth("macaw_yellow", new Color(0.95f, 0.75f, 0.12f), 0.55f);
                Material blue = Cloth("macaw_blue", new Color(0.1f, 0.3f, 0.75f), 0.55f);
                Material face = Cloth("macaw_face", new Color(0.95f, 0.93f, 0.9f), 0.7f);
                Material beak = Cloth("beak", new Color(0.88f, 0.84f, 0.74f), 0.4f);

                _body = new Node3D { Position = new Vector3(0f, 0.42f, 0f) };
                AddChild(_body);
                Put(_body, Part("parrot_trunk", m =>
                {
                    m.Turn(scarlet, Vector3.Zero, 14, new Vector2(0.001f, -0.25f), new Vector2(0.06f, -0.2f), new Vector2(0.1f, -0.08f), new Vector2(0.11f, 0.05f),
                        new Vector2(0.09f, 0.16f), new Vector2(0.001f, 0.22f));
                    return m;
                }), degrees: new Vector3(90f, 0f, 0f));
                _head = new Node3D { Position = new Vector3(0f, 0.07f, 0.22f) };
                _body.AddChild(_head);
                Put(_head, Part("parrot_head", m =>
                {
                    m.Turn(scarlet, Vector3.Zero, 12, new Vector2(0.001f, -0.08f), new Vector2(0.07f, -0.06f), new Vector2(0.085f, 0f), new Vector2(0.07f, 0.06f), new Vector2(0.001f, 0.085f));
                    foreach (float x in new[] { -1f, 1f })
                    {
                        m.Box(face, new Vector3(x * 0.07f, 0f, 0.035f), new Vector3(0.02f, 0.07f, 0.07f));
                        m.Box(Dark, new Vector3(x * 0.081f, 0.012f, 0.04f), new Vector3(0.006f, 0.018f, 0.018f));
                    }
                    // the hooked beak
                    m.Beam(beak, new Vector3(0f, 0.01f, 0.06f), new Vector3(0f, -0.005f, 0.13f), 0.05f, 0.05f);
                    m.Beam(beak, new Vector3(0f, -0.005f, 0.13f), new Vector3(0f, -0.06f, 0.14f), 0.03f, 0.03f);
                    m.Box(Dark, new Vector3(0f, -0.04f, 0.085f), new Vector3(0.035f, 0.03f, 0.045f));
                    return m;
                }));
                for (int s = 0; s < 2; s++)
                {
                    var side = new Node3D { Scale = new Vector3(s == 0 ? 1f : -1f, 1f, 1f) };
                    _body.AddChild(side);
                    _arms[s] = new Node3D { Position = new Vector3(0.07f, 0.04f, 0.06f) };
                    side.AddChild(_arms[s]);
                    Put(_arms[s], Part("parrot_arm", m =>
                    {
                        m.Beam(scarlet, new Vector3(0f, 0f, 0.03f), Wrist + new Vector3(0f, 0f, 0.02f), 0.04f, 0.03f);
                        m.Quad(scarlet, new Vector3(0f, 0.005f, 0.05f), Wrist + new Vector3(0f, 0.005f, 0.03f), Wrist + new Vector3(0f, 0f, -0.07f), new Vector3(0f, 0f, -0.12f), Vector3.Up);
                        m.Quad(yellow, new Vector3(0.02f, 0.008f, -0.06f), Wrist + new Vector3(-0.01f, 0.008f, -0.03f), Wrist + new Vector3(-0.01f, 0.006f, -0.1f), new Vector3(0.02f, 0.006f, -0.16f), Vector3.Up);
                        return m;
                    }));
                    _hands[s] = new Node3D { Position = Wrist };
                    _arms[s].AddChild(_hands[s]);
                    Put(_hands[s], Part("parrot_hand", m =>
                    {
                        Vector3 le = new(0.3f, 0.005f, -0.08f), tip = new(0.38f, 0f, -0.2f);
                        m.Quad(blue, new Vector3(0f, 0.005f, 0.03f), le, tip, new Vector3(0f, 0f, -0.1f), Vector3.Up);
                        for (int i = 0; i < 4; i++)
                        {
                            Vector3 root = new Vector3(0f, 0f, -0.09f).Lerp(tip, 0.2f + i * 0.2f), end = root + new Vector3(0.03f, -0.004f, -0.08f);
                            m.Quad(blue, root + new Vector3(-0.02f, 0f, 0f), root + new Vector3(0.02f, 0f, 0f), end + new Vector3(0.008f, 0f, 0f), end, Vector3.Up);
                        }
                        return m;
                    }));
                }
                _tail = new Node3D { Position = new Vector3(0f, 0f, -0.2f) };
                _body.AddChild(_tail);
                Put(_tail, Part("parrot_tail", m =>
                {
                    foreach (float x in new[] { -0.025f, 0.025f })
                    {
                        m.Quad(scarlet, new Vector3(x - 0.025f, 0f, 0f), new Vector3(x + 0.025f, 0f, 0f), new Vector3(x * 2f + 0.02f, -0.03f, -0.4f), new Vector3(x * 2f - 0.02f, -0.03f, -0.4f), Vector3.Up);
                        m.Quad(blue, new Vector3(x * 2f - 0.02f, -0.03f, -0.4f), new Vector3(x * 2f + 0.02f, -0.03f, -0.4f), new Vector3(x * 2.4f + 0.01f, -0.045f, -0.58f), new Vector3(x * 2.4f - 0.01f, -0.045f, -0.58f), Vector3.Up);
                    }
                    return m;
                }));
            }

            protected override void Animate(float dt)
            {
                if (Rig.IsDead)
                {
                    float k = Smooth(DeadFor / 0.5f);
                    _body.Basis = Euler(Mathf.Lerp(-20f, 6f, k), 0f, 10f * k);
                    _body.Position = new Vector3(0f, Mathf.Lerp(0.42f, 0.1f, k), 0f);
                    _head.Basis = Euler(25f * k, 35f * k, 0f);
                    for (int s = 0; s < 2; s++)
                    {
                        _arms[s].Basis = Euler(0f, 6f, Mathf.Lerp(40f, -8f, k));
                        _hands[s].Basis = Euler(0f, 10f, -10f);
                    }
                    return;
                }
                float lunge = Rig.LungeTime;
                float dive = lunge >= 0f ? Tension(lunge) : 0f;
                _beat += dt * (Rig.IsAwake ? 4.2f : 3f) * (1f + dive);
                float stroke = MathF.Sin(_beat * Mathf.Tau), lag = MathF.Sin(_beat * Mathf.Tau - 0.9f);
                float t = Clock + Rig.Phase;
                _body.Basis = Euler((lunge >= 0f ? Pitch(lunge) : 0f) - 10f + 3f * MathF.Sin(t), 0f, 9f * MathF.Sin(t * 0.7f) * (1f - dive));
                _body.Position = new Vector3(0f, 0.42f + 0.03f * MathF.Cos(_beat * Mathf.Tau), 0f);
                // it looks about from up there; it cocks its head to watch
                _head.Basis = Euler(8f - 10f * dive, 35f * MathF.Sin(t * 0.6f) * (1f - dive), 20f * MathF.Sin(t * 0.4f) * (1f - dive));
                for (int s = 0; s < 2; s++)
                {
                    _arms[s].Basis = Euler(0f, 8f + 40f * dive, 10f + 48f * stroke + 15f * dive);
                    _hands[s].Basis = Euler(0f, 10f + 35f * dive, -10f + 30f * lag - 10f * dive);
                }
                _tail.Basis = Euler(-6f + 5f * MathF.Sin(t * 1.7f), 6f * MathF.Sin(t * 1.1f), 0f);
            }
        }
    }
}
