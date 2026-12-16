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
            private readonly PoseTransition _fall;
            private float _surfaced, _wiggle, _pitch, _roll, _gape, _tailDrive, _swimRate = 4f;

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
                    SharkProfile(m, hide, belly, new Vector2(0.27f, -0.2f), new Vector2(.294f, -.06f),
                        new Vector2(.30f, .15f), new Vector2(.289f, .33f), new Vector2(.265f, .51f), new Vector2(.232f, .69f),
                        new Vector2(.192f, .85f), new Vector2(.138f, 1f), new Vector2(.08f, 1.15f), new Vector2(.001f, 1.22f));
                    return m;
                }), degrees: new Vector3(90f, 0f, 0f), scale: new Vector3(1f, 1f, 0.82f));
                Put(_body, Part("shark_marks", m =>
                {
                    // the gill slits and the eyes
                    foreach (float x in new[] { -1f, 1f })
                    {
                        for (int i = 0; i < 5; i++)
                        {
                            float z = .53f - i * .041f, side = x * (.257f + i * .006f);
                            var topGill = new Vector3(side, .088f - .006f * i, z);
                            var bendGill = new Vector3(side + x * .010f, .005f, z - .026f);
                            var baseGill = new Vector3(side - x * .012f, -.084f + .007f * i, z - .01f);
                            m.Beam(Dark, topGill, bendGill, .009f, .006f);
                            m.Beam(Dark, bendGill, baseGill, .009f, .006f);
                        }
                        m.Turn(Dark, new Vector3(x * 0.152f, 0.07f, 0.99f), 12, new Vector2(0.001f, -0.019f),
                            new Vector2(0.017f, -0.012f), new Vector2(0.021f, 0.003f), new Vector2(.013f, .016f), new Vector2(0.001f, 0.019f));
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
                    SharkProfile(m, hide, belly, new Vector2(0.034f, -1.3f), new Vector2(0.05f, -1.25f), new Vector2(0.1f, -1.0f), new Vector2(0.18f, -0.6f),
                        new Vector2(0.25f, -0.2f), new Vector2(0.27f, 0.05f));
                    return m;
                }), degrees: new Vector3(90f, 0f, 0f), scale: new Vector3(1f, 1f, 0.82f));
                Put(_rear, Part("shark_back_marks", m =>
                {
                    // the little second dorsal and the anal fin
                    m.Quad(back, new Vector3(0f, 0.12f, -0.75f), new Vector3(0f, 0.08f, -0.95f), new Vector3(0f, 0.28f, -0.98f), new Vector3(0f, 0.28f, -0.98f), Vector3.Right);
                    m.Quad(hide, new Vector3(0f, -0.1f, -0.8f), new Vector3(0f, -0.08f, -0.98f), new Vector3(0f, -0.24f, -1f), new Vector3(0f, -0.24f, -1f), Vector3.Right);
                    return m;
                }));
                _caudal = new Node3D { Position = new Vector3(0f, 0f, -1.25f) };
                _rear.AddChild(_caudal);
                Put(_caudal, Part("shark_tail", m =>
                {
                    Vector3 root = new(0f, 0f, .09f), notch = new(0f, .02f, -.13f);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 rib = new(.035f * side, 0f, -.035f);
                        Vector3 apex = new(0f, .58f, -.40f), lower = new(0f, -.34f, -.30f);
                        Vector3 facing = Vector3.Right * side;
                        m.Quad(back, root, apex, new Vector3(0f, .29f, -.24f), rib, facing);
                        m.Quad(back, rib, new Vector3(0f, .29f, -.24f), notch, notch, facing);
                        m.Quad(back, root, rib, notch, lower, facing);
                    }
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
                _fall = new PoseTransition(_body, _jaw, _rear, _caudal);
            }

            private static void SharkProfile(MeshSculpt mesh, Material skin, Material underside, params Vector2[] outline)
            {
                const int sides = 28;
                Vector3 Point(int row, int i)
                {
                    float angle = i * Mathf.Tau / sides;
                    return new Vector3(MathF.Cos(angle) * outline[row].X, outline[row].Y, MathF.Sin(angle) * outline[row].X);
                }
                Vector3 Normal(int row, int i) => (Point(row, i - 1) - Point(row, i + 1))
                    .Cross(Point(Math.Min(row + 1, outline.Length - 1), i) - Point(Math.Max(row - 1, 0), i)).Normalized();
                for (int row = 0; row < outline.Length - 1; row++)
                    for (int i = 0; i < sides; i++)
                    {
                        float u = (float)i / sides, v = (i + 1f) / sides;
                        Material tone = i >= 3 && i < sides / 2 - 3 ? underside : skin;
                        mesh.Quad(tone, Point(row, i), Point(row, i + 1), Point(row + 1, i + 1), Point(row + 1, i),
                            Normal(row, i), Normal(row, i + 1), Normal(row + 1, i + 1), Normal(row + 1, i),
                            new Vector2(u, outline[row].Y), new Vector2(v, outline[row].Y),
                            new Vector2(v, outline[row + 1].Y), new Vector2(u, outline[row + 1].Y));
                    }
            }

            protected override void Animate(float dt)
            {
                if (Rig.IsDead)
                {
                    if (DeadFor <= dt) _fall.Begin(0.6f);
                    _body.Position = new Vector3(0f, 0.3f, 0f);
                    _body.Basis = Euler(0f, 0f, 160f);
                    _jaw.Basis = Euler(30f, 0f, 0f);
                    _rear.Basis = Euler(0f, 10f, 0f);
                    _caudal.Basis = Euler(0f, -14f, 0f);
                    _spray.Emitting = false;
                    _fall.Apply(dt);
                    return;
                }
                float speed = new Vector2(Rig.Velocity.X, Rig.Velocity.Z).Length();
                bool under = Rig.Buried || Rig.Diving;
                _surfaced = Mathf.MoveToward(_surfaced, under ? 0f : 1f, dt * (under ? 2f : 5f));
                bool flying = !Rig.Buried && !Rig.Exposed && !Rig.Diving && !Rig.IsOnFloor();
                float tailBlend = 1f - MathF.Exp(-10f * dt);
                _swimRate = Mathf.Lerp(_swimRate, 4f + speed * 2.5f + (Rig.Exposed ? 6f : 0f), tailBlend);
                _tailDrive = Mathf.Lerp(_tailDrive, Rig.Exposed ? 1.8f : Math.Clamp(speed / 3f, 0.25f, 1f), tailBlend);
                _wiggle = (_wiggle + dt * _swimRate) % (4f * Mathf.Tau);

                float pitch = flying ? -Math.Clamp(Rig.Velocity.Y * 7f, -45f, 45f) : Rig.Diving ? 37f : 0f;
                float roll = Rig.Exposed ? 68f + 22f * MathF.Sin(_wiggle * 0.75f) : 8f * _tailDrive * MathF.Sin(_wiggle);
                bool chomping = flying && Rig.Velocity.Y < 0.7f && Rig.Velocity.Y > -1.8f;
                float gape = chomping ? 4f
                    : flying ? Mathf.Lerp(8f, 56f, Smooth((Rig.Velocity.Y + 1.2f) / 3.8f))
                    : Rig.Exposed ? 13f + 9f * MathF.Sin(_wiggle) : 3f;
                float blend = 1f - MathF.Exp(-17f * dt);
                _pitch = Mathf.Lerp(_pitch, pitch, blend);
                _roll = Mathf.Lerp(_roll, roll, blend);
                _gape = Mathf.Lerp(_gape, gape, chomping ? 1f - MathF.Exp(-28f * dt) : blend);
                _body.Position = new Vector3(0f, Mathf.Lerp(Under, Up, Smooth(_surfaced)), 0f);
                _body.Basis = Euler(_pitch, 0f, _roll);
                _rear.Basis = Euler(-_pitch * 0.35f, 14f * _tailDrive * MathF.Sin(_wiggle), 0f);
                _caudal.Basis = Euler(-_pitch * 0.25f, 28f * _tailDrive * MathF.Sin(_wiggle - 1.1f), 0f);
                _jaw.Basis = Euler(_gape, 0f, 0f);
                _spray.Emitting = (Rig.Buried && speed > 1f) || Rig.Diving || (flying && _surfaced < 0.8f);
                if (Rig.Buried && speed > 1f)
                {
                    _wakeTimer -= dt;
                    if (_wakeTimer <= 0f)
                    {
                        _wakeTimer = 0.22f;
                        ImpactFx.Of(this)?.Surface(ImpactSurface.Sand, Rig.GlobalPosition + Vector3.Up * 0.06f, Vector3.Up, Vector3.Zero, 0.45f, false, out _, out _);
                    }
                }
                if (_wasFlying && !flying && !Rig.IsDead)
                    ImpactFx.Of(this)?.SandGeyser(Rig.GlobalPosition, 0.72f);
                _wasFlying = flying;
            }
            private float _wakeTimer;
            private bool _wasFlying;
        }

        // ------------------------------------------------------------------ the lookout parrot
        private partial class ParrotBody : CreatureBody
        {
            private static readonly Vector3 Wrist = new(0.26f, 0f, 0.01f);
            private readonly Node3D _body, _head;
            private readonly Node3D[] _arms = new Node3D[2], _hands = new Node3D[2];
            private readonly Node3D _tail;
            private readonly PoseTransition _fall;
            private float _beat, _fold, _bank, _glide, _pitch, _diveTrailTimer;
            private Vector3 _lastForward;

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
                        Vector3 cheek = new(x * 0.063f, 0.013f, 0.052f);
                        m.Quad(face, cheek + new Vector3(x * 0.013f, 0.032f, -0.034f),
                            cheek + new Vector3(-x * 0.032f, 0.028f, 0.023f),
                            cheek + new Vector3(-x * 0.024f, -0.029f, 0.024f),
                            cheek + new Vector3(x * 0.014f, -0.025f, -0.024f), new Vector3(x, 0f, 1f));
                        m.Box(Dark, cheek + new Vector3(x * 0.006f, 0.012f, 0.014f), new Vector3(0.014f, 0.016f, 0.014f));
                    }
                    // the hooked beak
                    m.Beam(beak, new Vector3(0f, 0.015f, 0.06f), new Vector3(0f, -0.012f, 0.142f), 0.065f, 0.055f);
                    m.Beam(beak, new Vector3(0f, -0.012f, 0.142f), new Vector3(0f, -0.064f, 0.148f), 0.037f, 0.03f);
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
                        for (int i = 0; i < 6; i++)
                        {
                            float feather = i / 5f;
                            Vector3 root = new Vector3(0.03f, 0f, -0.08f).Lerp(tip, feather);
                            Vector3 end = root + new Vector3(0.018f + feather * 0.065f, -0.01f, -0.075f - feather * 0.05f);
                            m.Quad(blue, root + new Vector3(-0.028f, 0f, 0f), root + new Vector3(0.020f, 0f, 0.016f),
                                end + new Vector3(0.012f, 0f, 0.024f), end, Vector3.Up);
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
                _fall = new PoseTransition(_body, _head, _tail, _arms[0], _arms[1], _hands[0], _hands[1]);
            }

            protected override void Animate(float dt)
            {
                if (Rig.IsDead)
                {
                    if (DeadFor <= dt) _fall.Begin(0.5f);
                    _body.Basis = Euler(6f, 0f, 10f);
                    _body.Position = new Vector3(0f, 0.1f, 0f);
                    _head.Basis = Euler(25f, 35f, 0f);
                    _tail.Basis = Euler(7f, 0f, 0f);
                    for (int s = 0; s < 2; s++)
                    {
                        _arms[s].Basis = Euler(0f, 6f, -8f);
                        _hands[s].Basis = Euler(0f, 10f, -10f);
                    }
                    _fall.Apply(dt);
                    return;
                }
                float lunge = Rig.LungeTime;
                float strike = lunge >= 0f ? Tension(lunge) : 0f;
                _fold = Mathf.Lerp(_fold, Rig.DivingAtTarget ? 1f : 0f, 1f - MathF.Exp(-8f * dt));
                float dive = 1f - (1f - _fold) * (1f - strike);
                _beat = (_beat + dt * Mathf.Lerp(Rig.IsAwake ? 4.2f : 3f, 2.4f, dive)) % 1f;
                float stroke = MathF.Sin(_beat * Mathf.Tau), lag = MathF.Sin(_beat * Mathf.Tau - 0.9f);
                float t = Clock + Rig.Phase;
                Vector3 travel = Rig.GlobalBasis.Orthonormalized().Inverse() * Rig.Velocity;
                Vector3 forward = -Rig.GlobalBasis.Z.Normalized();
                float turn = _lastForward.Cross(forward).Y / MathF.Max(0.005f, dt);
                _lastForward = forward;
                _bank = Mathf.Lerp(_bank, Math.Clamp(-travel.X * 5f - turn * 20f, -39f, 39f) * (1f - dive), 1f - MathF.Exp(-8f * dt));
                float coast = Math.Clamp((-travel.Z - 1f) * .45f, 0f, 1f) * Smooth((MathF.Sin(t * 2.5f) + .1f) * 1.2f);
                _glide = Mathf.MoveToward(_glide, coast, dt * 3f);
                float flap = (1f - _glide * .88f) * (1f - dive);
                _pitch = Mathf.Lerp(_pitch, Math.Clamp(-travel.Y * 7f, -22f, 45f) * _fold, 1f - MathF.Exp(-12f * dt));
                float pitch = lunge >= 0f ? Mathf.Lerp(_pitch, Pitch(lunge), strike) : _pitch;
                _body.Basis = Euler(pitch - 8f, 0f, _bank);
                _body.Position = new Vector3(0f, 0.42f + 0.038f * lag * flap, 0f);
                // it looks about from up there; it cocks its head to watch
                _head.Basis = Euler(8f - 10f * dive, 35f * MathF.Sin(t * 0.6f) * (1f - dive), 20f * MathF.Sin(t * 0.4f) * (1f - dive));
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? 1f : -1f;
                    _arms[s].Basis = Euler(-9f * stroke * flap, 8f + 58f * dive, 10f + 55f * stroke * flap - 18f * dive + side * _bank * 0.26f);
                    _hands[s].Basis = Euler(13f * lag * flap, 10f + 35f * dive, -10f + 37f * lag * flap - 18f * dive + side * _bank * 0.16f);
                }
                _tail.Basis = Euler(-6f + 13f * dive - lag * 6f, -_bank * 0.45f, 0f);
                if (Rig.DivingAtTarget || lunge >= 0f)
                {
                    _diveTrailTimer -= dt;
                    if (_diveTrailTimer <= 0f)
                    {
                        _diveTrailTimer = 0.16f;
                        ImpactFx.Of(this)?.Flesh(EnemyImpact.Feathers, _body.GlobalPosition, Vector3.Up, -forward, false, 0.32f);
                    }
                }
            }
        }
    }
}
