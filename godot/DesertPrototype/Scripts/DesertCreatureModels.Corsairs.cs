using System;
using System.Collections.Generic;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// The people of Pirati dei Kalewi's own crews, built in code on one jointed body (hips, chest, head, two arms and two
    /// legs that walk by the enemy's speed): the boarder with his indigo head-wrap and two axes, the harpooner in oilskins
    /// with his barbed iron and the reel on his back, the grenadier with a bandolier of bombs, the powder monkey under his
    /// keg, and the drowned sailor, bare bones in rags with sand running out of them. Built facing +Z, y up.
    /// </summary>
    public static partial class DesertCreatureModels
    {
        public static Node3D Boarder(EnemyRig rig) => new BoarderBody(rig);
        public static Node3D Harpooner(EnemyRig rig) => new HarpoonerBody(rig);
        public static Node3D Grenadier(EnemyRig rig) => new GrenadierBody(rig);
        public static Node3D Keg(EnemyRig rig) => new KegBody(rig);
        public static Node3D Drowned(EnemyRig rig) => new DrownedBody(rig);
        public static Node3D Hauler(EnemyRig rig) => new HaulerBody(rig);

        /// <summary>Where a hauler's rope runs over his shoulder (world): what the ship's rope is drawn to.</summary>
        public static Vector3 HaulerGrip(EnemyRig rig) =>
            rig.GlobalPosition + Vector3.Up * (1.38f * rig.ModelScale) + rig.GlobalBasis.X * 0.17f + rig.GlobalBasis.Z * 0.12f;

        private static readonly Dictionary<string, Material> Cloths = new();
        private static readonly Dictionary<(Material, float, float, float), ArrayMesh> Limbs = new();
        private static readonly Dictionary<string, ArrayMesh> Parts = new();

        private static Material Cloth(string name, Color color, float roughness = 0.9f, float metallic = 0f)
        {
            if (Cloths.TryGetValue(name, out Material cached)) return cached;
            var material = Matte(color, roughness, metallic);
            string texture = name switch
            {
                "indigo" => "indigo-sailcloth",
                "oilskin" => "scuffed-oilskin",
                "stripe_red" or "faded_red" => "red-quilted-cloth",
                "rag" or "sailrag" or "pale_linen" or "stripe_cream" => "striped-linen",
                "ochre" or "canvas" => "weathered-twill",
                "tan" or "weathered" or "ruddy" or "brown" or "sunburnt" => "weathered-skin",
                "leather" => "harness-leather",
                "axe" or "iron" or "hoops" or "bombiron" => "pitted-iron",
                "bone" => "weathered-bone",
                "shark_hide" or "shark_back" => "shark-skin",
                "scarlet" => "scarlet-feathers",
                "staves" => "barrel-staves",
                _ => null
            };
            if (texture != null)
            {
                material.AlbedoTexture = AssetLoader.LoadTextureOrNull($"res://assets/Models/Corsairs/{texture}.png");
                if (material.AlbedoTexture != null)
                {
                    material.AlbedoColor = name switch
                    {
                        "shark_back" => new Color(0.65f, 0.62f, 0.57f),
                        "weathered" or "tan" or "ruddy" or "brown" or "sunburnt" => color.Lerp(Colors.White, .12f),
                        "canvas" => new Color(0.66f, 0.71f, 0.72f),
                        "bombiron" => new Color(0.58f, 0.61f, 0.64f),
                        _ => Colors.White
                    };
                    material.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                }
            }
            return Cloths[name] = material;
        }

        private static Material Lit(string name, Color color, float energy)
        {
            if (!Cloths.TryGetValue(name, out Material m)) Cloths[name] = m = Glow(color, energy);
            return m;
        }

        /// <summary>A rounded rod hanging down from its joint: <paramref name="length"/> long, from a radius at the top to
        /// one at the bottom.</summary>
        private static ArrayMesh Limb(Material m, float length, float top, float bottom)
        {
            var key = (m, length, top, bottom);
            if (Limbs.TryGetValue(key, out ArrayMesh mesh)) return mesh;
            var s = new MeshSculpt();
            s.Turn(m, Vector3.Zero, 10, new Vector2(0.001f, -length - bottom * 0.6f), new Vector2(bottom, -length), new Vector2(top, 0f), new Vector2(0.001f, top * 0.6f));
            return Limbs[key] = s.Build();
        }

        private static ArrayMesh Part(string key, Func<MeshSculpt, MeshSculpt> make)
        {
            if (Parts.TryGetValue(key, out ArrayMesh mesh)) return mesh;
            return Parts[key] = make(new MeshSculpt()).Build();
        }

        private static MeshInstance3D Put(Node3D at, Mesh mesh, Vector3 position = default, Vector3? scale = null, Vector3? degrees = null)
        {
            var mi = new MeshInstance3D { Mesh = mesh, Position = position };
            if (degrees.HasValue) mi.Basis = Euler(degrees.Value.X, degrees.Value.Y, degrees.Value.Z);
            if (scale.HasValue) mi.Scale = scale.Value;
            at.AddChild(mi);
            return mi;
        }

        // ------------------------------------------------------------------ the jointed body
        /// <summary>A person: the joints, a walk from the enemy's speed, and the swing of its blows; each crew member dresses
        /// it and poses its arms in <see cref="Act"/>. Poses are in degrees: x forward (a leg or an arm swung to the front,
        /// an elbow bent up, a knee bent back is negative), y a twist, z out to the side.</summary>
        private abstract partial class SailorBody : CreatureBody
        {
            protected const float HipY = 0.95f;
            private const float UpperLeg = 0.44f, LowerLeg = 0.43f, Stance = 0.62f;
            protected readonly Node3D Hips, Chest, Head;
            protected readonly Node3D[] Shoulder = new Node3D[2], Elbow = new Node3D[2], Hand = new Node3D[2], Thigh = new Node3D[2], Knee = new Node3D[2];
            protected readonly Node3D[] Foot = new Node3D[2];
            private readonly float[] _footPitch = new float[2];
            protected Vector3 ChestPose, HeadPose;
            protected readonly Vector3[] ArmPose = new Vector3[2], ElbowPose = new Vector3[2], LegPose = new Vector3[2], KneePose = new Vector3[2];
            protected float Lift, Gait, Stride, Sink;
            protected enum Motion { Locomotion, Rope, Aim, Throw, Haul, Dead }
            protected virtual Motion SpecialMotion => Motion.Locomotion;
            private readonly PoseTransition _transition;
            private Vector2 _travel;
            private float _release, _plantFeet;
            private int _seenSwing;
            private Motion _motion;
            private bool _posed;
            protected int Swings => Rig.SwingCount;

            protected SailorBody(EnemyRig rig) : base(rig)
            {
                Hips = Joint(this, new Vector3(0f, HipY, 0f));
                Chest = Joint(Hips, new Vector3(0f, 0.02f, 0f));
                Head = Joint(Chest, new Vector3(0f, 0.6f, 0.02f));
                for (int s = 0; s < 2; s++)
                {
                    float x = Side(s);
                    Shoulder[s] = Joint(Chest, new Vector3(0.2f * x, 0.5f, 0f));
                    Elbow[s] = Joint(Shoulder[s], new Vector3(0f, -0.29f, 0f));
                    Hand[s] = Joint(Elbow[s], new Vector3(0f, -0.27f, 0f));
                    Thigh[s] = Joint(Hips, new Vector3(0.1f * x, -0.02f, 0f));
                    Knee[s] = Joint(Thigh[s], new Vector3(0f, -0.44f, 0f));
                    Foot[s] = Joint(Knee[s], new Vector3(0f, -LowerLeg, 0f));
                }
                _transition = new PoseTransition(Hips, Chest, Head, Shoulder[0], Shoulder[1], Elbow[0], Elbow[1],
                    Thigh[0], Thigh[1], Knee[0], Knee[1], Foot[0], Foot[1]);
            }

            protected static float Side(int s) => s == 0 ? 1f : -1f;

            private static Node3D Joint(Node3D parent, Vector3 at)
            {
                var joint = new Node3D { Position = at };
                parent.AddChild(joint);
                return joint;
            }

            /// <summary>The bare frame of a person in the given clothes: legs, feet, pelvis, torso, arms, hands, a head.</summary>
            protected void Frame(Material skin, Material trousers, Material shirt, Material boots, float girth = 1f, Material sleeves = null)
            {
                sleeves ??= shirt;
                for (int s = 0; s < 2; s++)
                {
                    Put(Thigh[s], Limb(trousers, 0.44f, 0.09f * girth, 0.069f * girth));
                    Put(Knee[s], Limb(trousers, 0.42f, 0.069f * girth, 0.048f));
                    Put(Foot[s], Part("foot" + boots.GetHashCode(), m =>
                    {
                        m.Turn(boots, new Vector3(0f, 0f, 0.037f), 16, new Vector2(0.001f, -0.056f),
                            new Vector2(0.061f, -0.054f), new Vector2(0.061f, -0.025f),
                            new Vector2(0.052f, 0.01f), new Vector2(0.029f, 0.046f), new Vector2(0.001f, 0.065f));
                        return m;
                    }), scale: new Vector3(1f, 1f, 1.65f));
                    if (boots != skin)
                    {
                        Put(Knee[s], Part("boot" + boots.GetHashCode(), m =>
                        {
                            m.Turn(boots, Vector3.Zero, 12, new Vector2(0.054f, -0.43f), new Vector2(0.056f, -0.31f),
                                new Vector2(0.071f, -0.22f), new Vector2(0.077f, -0.18f), new Vector2(0.067f, -0.17f));
                            return m;
                        }));
                    }
                    Put(Shoulder[s], Limb(sleeves, 0.29f, 0.073f * girth, 0.047f * girth));
                    Put(Elbow[s], Limb(skin, 0.26f, 0.045f * girth, 0.035f));
                    Put(Hand[s], Part("hand" + skin.GetHashCode(), m => { m.Turn(skin, new Vector3(0f, -0.07f, 0f), 8, new Vector2(0.001f, -0.03f), new Vector2(0.04f, -0.01f), new Vector2(0.045f, 0.04f), new Vector2(0.03f, 0.08f)); return m; }));
                }
                Put(Hips, Part("pelvis" + trousers.GetHashCode(), m => { m.Turn(trousers, Vector3.Zero, 14, new Vector2(0.12f, -0.12f), new Vector2(0.17f, -0.04f), new Vector2(0.16f, 0.06f)); return m; }),
                    scale: new Vector3(1.05f * girth, 1f, 0.8f * girth));
                Put(Chest, Part("torso" + shirt.GetHashCode(), m =>
                {
                    m.Turn(shirt, Vector3.Zero, 24, new Vector2(0.153f, 0f), new Vector2(0.158f, 0.08f),
                        new Vector2(0.152f, 0.20f), new Vector2(0.177f, 0.31f), new Vector2(0.205f, 0.43f),
                        new Vector2(0.194f, 0.49f), new Vector2(0.155f, 0.54f), new Vector2(0.063f, 0.585f));
                    return m;
                }), scale: new Vector3(1.12f * girth, 1f, 0.72f * girth));
                Put(Chest, Limb(skin, 0.08f, 0.05f, 0.055f), new Vector3(0f, 0.62f, 0.01f));   // the neck
                Put(Head, Part("head" + skin.GetHashCode(), m =>
                {
                    SculptFace(m, (StandardMaterial3D)skin);
                    return m;
                }));
            }

            private static void SculptFace(MeshSculpt mesh, StandardMaterial3D skin)
            {
                var (y, width, depth, centre) = (
                    new[] { -.058f, -.041f, -.015f, .013f, .043f, .067f, .087f, .106f, .131f, .157f, .174f, .182f },
                    new[] { .001f, .040f, .060f, .073f, .083f, .087f, .086f, .087f, .086f, .072f, .048f, .001f },
                    new[] { .001f, .049f, .064f, .074f, .085f, .087f, .081f, .091f, .088f, .075f, .050f, .001f },
                    new[] { .034f, .018f, .012f, .006f, .002f, 0f, 0f, -.002f, -.004f, -.006f, -.009f, -.011f });
                const int sides = 48;
                Vector3 At(int row, int i)
                {
                    float a = (i / (float)sides - .5f) * Mathf.Tau, x = MathF.Sin(a) * width[row], front = MathF.Cos(a);
                    float z = front * depth[row] + centre[row];
                    float nose = row switch { 3 => .008f, 4 => .03f, 5 => .031f, 6 => .02f, 7 => .006f, _ => 0f };
                    if (front > 0f) z += nose * MathF.Exp(-x * x / .00019f);
                    return new Vector3(x, y[row], z);
                }
                Vector3 Normal(int row, int i) => (At(row, i + 1) - At(row, i - 1))
                    .Cross(At(Math.Min(row + 1, y.Length - 1), i) - At(Math.Max(row - 1, 0), i)).Normalized();
                for (int row = 0; row < y.Length - 1; row++)
                    for (int i = 0; i < sides; i++)
                    {
                        float u = (float)i / sides, v = (i + 1f) / sides;
                        float low = (y[^1] - y[row]) * 3.8f, high = (y[^1] - y[row + 1]) * 3.8f;
                        mesh.Quad(skin, At(row, i), At(row, i + 1), At(row + 1, i + 1), At(row + 1, i),
                            Normal(row, i), Normal(row, i + 1), Normal(row + 1, i + 1), Normal(row + 1, i),
                            new Vector2(u, low), new Vector2(v, low), new Vector2(v, high), new Vector2(u, high));
                    }

                Material brow = Cloth("brow" + skin.GetHashCode(), skin.AlbedoColor.Darkened(0.45f));
                foreach (float side in new[] { -1f, 1f })
                {
                    mesh.Turn(skin, new Vector3(side * .081f, .047f, -.003f), 10,
                        new Vector2(.001f, -.022f), new Vector2(.013f, -.015f), new Vector2(.017f, .011f), new Vector2(.001f, .024f));
                    mesh.Beam(brow, new Vector3(side * .016f, .102f, .091f), new Vector3(side * .059f, .098f, .069f), .008f, .006f);
                    mesh.Beam(Dark, new Vector3(side * .021f, .087f, .082f), new Vector3(side * .052f, .087f, .071f), .005f, .004f);
                }
                mesh.Beam(brow, new Vector3(-.022f, .008f, .078f), new Vector3(.022f, .008f, .078f), .0035f, .003f);
            }

            protected override void Animate(float dt)
            {
                Motion motion = Rig.IsDead ? Motion.Dead : SpecialMotion;
                if (_posed && (motion != _motion || Swings != _seenSwing))
                    _transition.Begin(motion == Motion.Dead ? 0.18f : _motion == Motion.Rope ? 0.17f : 0.105f);
                _motion = motion;
                _seenSwing = Swings;

                Vector3 velocity = Rig.GlobalBasis.Orthonormalized().Inverse() * Rig.Velocity;
                Vector2 target = Rig.IsDead ? Vector2.Zero : new Vector2(velocity.X, -velocity.Z);
                _travel = _travel.Lerp(target, 1f - MathF.Exp(-17f * dt));
                float speed = _travel.Length();
                Stride = Mathf.MoveToward(Stride, Math.Clamp(speed / 2.6f, 0f, 1f), dt * 4f);
                float stepReach = Mathf.Lerp(0.13f, 0.30f, Stride) * Math.Clamp(Stride * 3f, 0f, 1f);
                Gait = (Gait + dt * speed * Stance * Mathf.Tau / MathF.Max(0.16f, 2f * stepReach)) % Mathf.Tau;
                if (Rig.StrikeTimeLeft >= 0f) _release = 1f;
                else _release = Mathf.MoveToward(_release, 0f, dt / 0.28f);

                Vector2 heading = speed > 0.12f ? _travel / speed : Vector2.Down;
                float moveBlend = Math.Clamp((speed - 0.12f) / 0.45f, 0f, 1f);
                float forward = Mathf.Lerp(1f, heading.Y, moveBlend);
                float sideStep = Math.Clamp(heading.X * moveBlend, -0.55f, 0.55f);
                float breath = MathF.Sin(Clock * 3f + Rig.Phase);

                float transfer = MathF.Cos(Gait * 2f);
                Lift = -0.024f + 0.019f * transfer * Stride + 0.004f * breath;
                Sink = 0f;
                for (int s = 0; s < 2; s++)
                {
                    float cycle = (Gait / Mathf.Tau + 0.5f * s) % 1f;
                    float move = MathF.Max(0f, (cycle - Stance) / (1f - Stance));
                    // The swing curve matches the velocity of the planted foot at toe-off and at heel strike.
                    float tangent = -2f * (1f - Stance) / Stance;
                    float swing = 2f * Smooth(move) - 1f + tangent * move * (1f - move) * (1f - 2f * move);
                    float step = cycle < Stance ? 1f - 2f * cycle / Stance : swing;
                    float arch = MathF.Sin(Mathf.Pi * move);
                    float raised = arch * arch;
                    float advance = step * stepReach;
                    float anklesDown = HipY + Lift - 0.02f - 0.057f - raised * 0.14f * Stride;
                    StepLeg(s, advance * forward, advance * sideStep, anklesDown);
                    _footPitch[s] = 24f * Stride * raised * (0.6f - move);
                    ArmPose[s] = new Vector3(-23f * step * Stride * forward, 0f, 6f + 5f * MathF.Abs(sideStep));
                    ElbowPose[s] = new Vector3(12f + (14f + 8f * step) * Stride, 0f, 0f);
                }
                float sway = MathF.Sin(Gait) * Stride;
                float idleWeight = (1f - Stride) * MathF.Sin(Clock * 1.35f + Rig.Phase);
                ChestPose = new Vector3(7f * Stride * forward + 1.4f * breath, 7.5f * sway + 2.2f * idleWeight, -8f * sideStep * Stride + 3f * sway + 1.8f * idleWeight);
                HeadPose = new Vector3(-5f * Stride * forward + 0.8f * breath, -6.5f * sway - 4.5f * idleWeight, -2f * sway);
                if (Rig.IsDead)
                {
                    // articulated collapse: knees buckle asymmetrically, chest curls, head lolls, arms splay out
                    float k = Smooth(DeadFor / 0.48f);
                    float sign = Rig.Phase > 0.5f ? 1f : -1f;
                    Sink = 0.54f * k;
                    ChestPose = new Vector3(36f * k, 18f * sign * k, 12f * sign * k);
                    HeadPose = new Vector3(38f * k, -22f * sign * k, 16f * sign * k);
                    ArmPose[0] = new Vector3(32f * k, 0f, 14f + 56f * k);
                    ArmPose[1] = new Vector3(-18f * k, 0f, 10f + 42f * k);
                    ElbowPose[0] = new Vector3(28f * k, 0f, 0f);
                    ElbowPose[1] = new Vector3(44f * k, 0f, 0f);
                    KneePose[0] = new Vector3(-54f * k, 0f, 0f);
                    KneePose[1] = new Vector3(-26f * k, 0f, 0f);
                }
                else
                {
                    Act(dt);
                    // per-bone hit flinch driven by local impact direction (X negated for mirrored visual root)
                    if (Rig.HitRecoilStrength > 0.001f)
                    {
                        float r = Rig.HitRecoilStrength;
                        float rk = r * r * (3f - 2f * r);
                        Vector3 imp = Rig.HitImpulseLocal;
                        float ix = -imp.X;
                        ChestPose += new Vector3(imp.Z * 14f * rk, -ix * 10f * rk, -ix * 9f * rk);
                        HeadPose += new Vector3(imp.Z * 20f * rk, -ix * 14f * rk, ix * 8f * rk);
                        ArmPose[0] += new Vector3(-10f * rk, 0f, 10f * rk);
                        ArmPose[1] += new Vector3(-10f * rk, 0f, 10f * rk);
                    }
                }
                float grounded = !Rig.IsDead && Rig.IsOnFloor() && !Rig.Dropping && Rig.Fallen < 0.05f && Sink < 0.12f ? 1f : 0f;
                _plantFeet = Mathf.MoveToward(_plantFeet, grounded, dt * 9f);
                Apply();
                _transition.Apply(dt);
                Hold();
                if (!_posed) ResetPhysicsInterpolation();
                _posed = true;
            }

            private void StepLeg(int side, float forward, float across, float down)
            {
                float vertical = MathF.Sqrt(down * down + across * across);
                float reach = MathF.Min(UpperLeg + LowerLeg - 0.002f, MathF.Sqrt(forward * forward + vertical * vertical));
                float bend = MathF.Acos(Math.Clamp((reach * reach - UpperLeg * UpperLeg - LowerLeg * LowerLeg)
                    / (2f * UpperLeg * LowerLeg), -1f, 1f));
                float thigh = MathF.Atan2(forward, vertical) + MathF.Atan2(LowerLeg * MathF.Sin(bend), UpperLeg + LowerLeg * MathF.Cos(bend));
                LegPose[side] = new Vector3(Mathf.RadToDeg(thigh), 0f, Mathf.RadToDeg(MathF.Atan2(across, down)) * Side(side));
                KneePose[side] = new Vector3(-Mathf.RadToDeg(bend), 0f, 0f);
            }

            /// <summary>After the pose: what the hands hold may be pointed (<see cref="Point"/>).</summary>
            protected virtual void Hold() { }

            /// <summary>Turns <paramref name="prop"/>, held by <paramref name="hand"/>, so that its +Z points along
            /// <paramref name="along"/> in the body's own frame, whatever the arm is doing.</summary>
            protected void Point(Node3D prop, Node3D hand, Vector3 along, Vector3 up)
            {
                Basis inBody = GlobalBasis.Orthonormalized().Inverse() * hand.GlobalBasis.Orthonormalized();
                prop.Basis = inBody.Inverse() * Basis.LookingAt(-along.Normalized(), up);
            }

            /// <summary>The crew member's own pose, over the walk.</summary>
            protected abstract void Act(float dt);

            /// <summary>How far the arm has gone up for the blow (0..1), and the blow coming down after it (1, fading).</summary>
            private float StrikeProgress => 1f - Rig.StrikeTimeLeft / MathF.Max(0.01f, Rig.StrikeDuration);
            protected float Windup => Rig.StrikeTimeLeft >= 0f ? Smooth(StrikeProgress / 0.72f) : 0f;
            protected float Follow => Rig.StrikeTimeLeft < 0f ? Smooth(_release) : 0f;
            protected float Contact => Rig.StrikeTimeLeft >= 0f ? Smooth((StrikeProgress - 0.72f) / 0.28f) : Follow;

            /// <summary>A chop from overhead with arm <paramref name="s"/>.</summary>
            protected void Chop(int s)
            {
                float up = Windup, down = Follow;
                if (up <= 0f && down <= 0f) return;
                float contact = Contact;
                float pull = up * (1f - contact);
                ArmPose[s] = ArmPose[s].Lerp(new Vector3(155f, 12f, 20f), pull)
                    .Lerp(new Vector3(60f, -23f, 6f), contact);
                ElbowPose[s] = ElbowPose[s].Lerp(new Vector3(65f, 0f, 0f), pull)
                    .Lerp(new Vector3(12f, 0f, 0f), contact);
                ChestPose += new Vector3(-12f * pull + 20f * contact, Side(s) * (27f * pull - 24f * contact), 0f);
                KneePose[s].X -= 22f * contact;
                Sink += 0.075f * contact;
            }

            private void Apply()
            {
                Hips.Position = new Vector3(0f, HipY + Lift - Sink, 0f);
                Chest.Basis = Euler(-ChestPose.X, ChestPose.Y, ChestPose.Z);
                Head.Basis = Euler(-HeadPose.X, HeadPose.Y, HeadPose.Z);
                for (int s = 0; s < 2; s++)
                {
                    float x = Side(s);
                    Shoulder[s].Basis = Euler(-ArmPose[s].X, ArmPose[s].Y * x, ArmPose[s].Z * x);
                    Elbow[s].Basis = Euler(-ElbowPose[s].X, ElbowPose[s].Y * x, 0f);
                    Thigh[s].Basis = Euler(-LegPose[s].X, LegPose[s].Y * x, LegPose[s].Z * x);
                    Knee[s].Basis = Euler(-KneePose[s].X, 0f, 0f);
                    Basis flatFoot = (Thigh[s].Basis * Knee[s].Basis).Inverse() * Euler(_footPitch[s], 3.5f * x, 0f);
                    Foot[s].Basis = Basis.Identity.Slerp(flatFoot, _plantFeet);
                }
            }
        }

        // ------------------------------------------------------------------ the boarder
        /// <summary>Bare arms burnt by the sun, an indigo wrap round the head with its veil over the mouth and a tail down the
        /// back, ochre trousers, a red sash, crossed straps, a coil of rope over the shoulder and a boarding axe in each hand.
        /// He strikes with each in turn, and comes down from the sky hand over hand on a rope.</summary>
        private partial class BoarderBody : SailorBody
        {
            protected override Motion SpecialMotion => Rig.Dropping ? Motion.Rope : Motion.Locomotion;
            private readonly MeshInstance3D _rope;
            private readonly Node3D _wrapTail;
            private float _ropeUp = 2f, _trailingCloth;

            public BoarderBody(EnemyRig rig) : base(rig)
            {
                Material skin = Cloth("tan", new Color(0.55f, 0.36f, 0.24f), 0.75f);
                Material indigo = Cloth("indigo", new Color(0.12f, 0.15f, 0.36f));
                Material ochre = Cloth("ochre", new Color(0.72f, 0.55f, 0.3f));
                Material sash = Cloth("sash", new Color(0.62f, 0.1f, 0.07f));
                Material leather = Cloth("leather", new Color(0.24f, 0.13f, 0.06f), 0.6f);
                Material hemp = Cloth("hemp", new Color(0.62f, 0.5f, 0.32f), 0.95f);
                Material steel = Cloth("axe", new Color(0.55f, 0.56f, 0.58f), 0.35f, 0.85f);
                Material wood = Cloth("haft", new Color(0.33f, 0.2f, 0.1f), 0.7f);
                Frame(skin, ochre, indigo, leather, girth: 1.08f);

                Put(Hips, Part("boarder_sash", m =>
                {
                    m.Turn(sash, Vector3.Zero, 16, new Vector2(0.175f, -0.02f), new Vector2(0.18f, 0.09f));
                    m.Box(sash, new Vector3(0.1f, -0.12f, 0.15f), new Vector3(0.07f, 0.24f, 0.02f));
                    return m;
                }), new Vector3(0f, 0.05f, 0f), new Vector3(1.1f, 1f, 0.85f));
                Put(Chest, Part("boarder_straps", m =>
                {
                    m.Beam(leather, new Vector3(-0.17f, 0.05f, 0.13f), new Vector3(0.15f, 0.5f, 0.11f), 0.05f, 0.015f);
                    m.Beam(leather, new Vector3(0.17f, 0.05f, 0.13f), new Vector3(-0.15f, 0.5f, 0.11f), 0.05f, 0.015f);
                    m.Beam(leather, new Vector3(-0.17f, 0.05f, -0.13f), new Vector3(0.15f, 0.5f, -0.11f), 0.05f, 0.015f);
                    return m;
                }));
                // the rope coiled over the left shoulder and across the chest
                Put(Chest, Part("boarder_coil", m => { m.Ring(hemp, Vector3.Zero, 0.2f, 0.022f); m.Ring(hemp, new Vector3(0f, 0f, 0.03f), 0.19f, 0.022f); return m; }),
                    new Vector3(-0.04f, 0.33f, 0f), new Vector3(1f, 1.1f, 1f), new Vector3(0f, 90f, -35f));
                // the wrap: a turban round the skull, the veil over the mouth, the tail falling behind
                Put(Head, Part("boarder_wrap", m =>
                {
                    m.Turn(indigo, new Vector3(0f, 0.07f, -0.005f), 16, new Vector2(0.1f, 0.03f), new Vector2(0.108f, 0.08f), new Vector2(0.09f, 0.13f), new Vector2(0.03f, 0.16f));
                    m.Ring(indigo, new Vector3(0f, 0.105f, 0f), 0.1f, 0.02f);
                    foreach (float side in new[] { -1f, 1f })
                        m.Quad(indigo, new Vector3(side * .088f, .059f, .042f), new Vector3(0f, .052f, .123f),
                            new Vector3(0f, -.044f, .099f), new Vector3(side * .057f, -.019f, .071f), Vector3.Back);
                    return m;
                }));
                _wrapTail = new Node3D { Position = new Vector3(0f, 0.12f, -0.09f) };
                Head.AddChild(_wrapTail);
                Put(_wrapTail, Part("boarder_tail", m =>
                {
                    Vector3 a = new(-.046f, 0f, 0f), b = new(.046f, 0f, 0f), c = new(.022f, -.36f, -.09f), d = new(-.033f, -.39f, -.07f);
                    m.Quad(indigo, a, b, c, d, Vector3.Forward);
                    m.Quad(indigo, d, c, b, a, Vector3.Back);
                    return m;
                }));
                // an axe in each hand, the blade forward
                ArrayMesh axe = Part("boarder_axe", m =>
                {
                    m.Beam(wood, new Vector3(0f, -0.08f, -0.12f), new Vector3(0f, -0.08f, 0.38f), 0.03f, 0.03f);
                    m.Box(steel, new Vector3(0f, -0.065f, 0.30f), new Vector3(0.055f, 0.05f, 0.09f));
                    Vector3 heel = new(0f, -0.07f, 0.23f), toe = new(0f, -0.16f, 0.44f);
                    Vector3 edge = new(0f, -0.27f, 0.38f), beard = new(0f, -0.21f, 0.19f);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 cheek = new(side * 0.023f, -0.13f, 0.30f);
                        Vector3 facing = Vector3.Right * side;
                        m.Quad(steel, heel, toe, cheek, cheek, facing);
                        m.Quad(steel, toe, edge, cheek, cheek, facing);
                        m.Quad(steel, edge, beard, cheek, cheek, facing);
                        m.Quad(steel, beard, heel, cheek, cheek, facing);
                    }
                    return m;
                });
                for (int s = 0; s < 2; s++) Put(Hand[s], axe, degrees: new Vector3(25f, 24f * Side(s), 0f));

                _rope = Put(this, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 1f, RadialSegments = 6, Material = hemp },
                    new Vector3(0.0f, 1.95f, 0.05f));
                _rope.Visible = false;
            }

            protected override void Hold()
            {
                if (Rig.IsDead) _rope.Visible = false;
            }

            protected override void Act(float dt)
            {
                _trailingCloth = Mathf.Lerp(_trailingCloth, Rig.Dropping ? 38f : 12f * Stride, 1f - MathF.Exp(-9f * dt));
                _wrapTail.Basis = Euler(_trailingCloth + 7f * MathF.Sin(Clock * 5f),
                    0f, 6f * MathF.Sin(Clock * 3f));
                if (Rig.Dropping)
                {
                    // hand over hand down the rope, the knees drawn up round it
                    float hand = MathF.Sin(Clock * 9f);
                    ArmPose[0] = new Vector3(172f + 6f * hand, 0f, -6f);
                    ArmPose[1] = new Vector3(172f - 6f * hand, 0f, -6f);
                    ChestPose += new Vector3(-11f, 10f * hand, 5f * hand);
                    ElbowPose[0] = ElbowPose[1] = new Vector3(10f, 0f, 0f);
                    LegPose[0] = new Vector3(55f, 0f, 4f);
                    LegPose[1] = new Vector3(20f, 0f, 4f);
                    KneePose[0] = new Vector3(-70f, 0f, 0f);
                    KneePose[1] = new Vector3(-30f, 0f, 0f);
                    _ropeUp = 0f;
                }
                else
                {
                    // the axes held low and ready; each strike with the other hand
                    ArmPose[0] += new Vector3(18f, 0f, 6f);
                    ArmPose[1] += new Vector3(18f, 0f, 6f);
                    ElbowPose[0].X += 25f;
                    ElbowPose[1].X += 25f;
                    Chop(Swings % 2);
                    _ropeUp += dt;
                    float landing = _ropeUp < 0.13f ? Smooth(_ropeUp / 0.13f) : 1f - Smooth((_ropeUp - 0.13f) / 0.34f);
                    Sink += 0.24f * landing;
                    ChestPose.X += 28f * landing;
                    for (int s = 0; s < 2; s++)
                    {
                        LegPose[s].X += 27f * landing;
                        KneePose[s].X -= 59f * landing;
                        ArmPose[s].Z += 24f * landing;
                    }
                }
                // the rope, from the hands up into the sky, is drawn back up once he is down
                float length = 40f, rise = _ropeUp * 30f;
                _rope.Visible = rise < length;
                _rope.Position = new Vector3(0f, 1.95f + rise + length * 0.5f, 0.05f);
                _rope.Scale = new Vector3(1f, length, 1f);
            }
        }

        // ------------------------------------------------------------------ the harpooner
        /// <summary>A long oilskin coat, a wide-brimmed leather hat with brass goggles on its band, a reel of line on his back
        /// and the barbed iron on its long shaft. He draws it back over his shoulder and throws; the reel turns as the line runs
        /// out and back; close in he jabs with it.</summary>
        private partial class HarpoonerBody : SailorBody
        {
            protected override Motion SpecialMotion => Rig.LineOut ? Motion.Throw : Rig.HarpoonCharge > 0f ? Motion.Aim : Motion.Locomotion;
            private readonly Node3D _harpoon, _reel;
            private readonly Node3D[] _coatTails = new Node3D[2];

            public HarpoonerBody(EnemyRig rig) : base(rig)
            {
                Material skin = Cloth("weathered", new Color(0.62f, 0.45f, 0.34f), 0.8f);
                Material oilskin = Cloth("oilskin", new Color(0.16f, 0.24f, 0.24f), 0.35f);
                Material trousers = Cloth("canvas", new Color(0.36f, 0.33f, 0.28f));
                Material leather = Cloth("leather", new Color(0.24f, 0.13f, 0.06f), 0.6f);
                Material brass = Cloth("brass", new Color(0.72f, 0.52f, 0.2f), 0.4f, 0.85f);
                Material glass = Cloth("lens", new Color(0.3f, 0.55f, 0.6f), 0.1f, 0.3f);
                Material iron = Cloth("iron", new Color(0.22f, 0.21f, 0.2f), 0.45f, 0.8f);
                Material wood = Cloth("haft", new Color(0.33f, 0.2f, 0.1f), 0.7f);
                Material hemp = Cloth("hemp", new Color(0.62f, 0.5f, 0.32f), 0.95f);
                Frame(skin, trousers, oilskin, leather, girth: 0.98f);

                // the coat's skirts, to the knees, split at the front
                for (int s = 0; s < 2; s++)
                {
                    int side = s;
                    _coatTails[s] = new Node3D();
                    Hips.AddChild(_coatTails[s]);
                    Put(_coatTails[s], Part($"harpooner_tail_{s}", m =>
                    {
                        for (int i = 0; i < 12; i++)
                        {
                            float a = Mathf.DegToRad(24f + side * 160f + i * 152f / 12f);
                            float b = a + Mathf.DegToRad(152f / 12f);
                            Vector3 At(float angle, float radius, float height, float fold) =>
                                new(MathF.Sin(angle) * radius, height + 0.015f * MathF.Sin(3f * angle) * fold,
                                    MathF.Cos(angle) * radius * 0.76f + fold * (0.012f * MathF.Sin(13f * angle) - 0.036f));
                            Vector3 outward = new(MathF.Sin((a + b) * 0.5f), 0.1f, MathF.Cos((a + b) * 0.5f));
                            Vector3 topA = At(a, .18f, .012f, 0f), topB = At(b, .18f, .012f, 0f);
                            Vector3 midA = At(a, .209f, -.19f, .45f), midB = At(b, .209f, -.19f, .45f);
                            Vector3 hemA = At(a, .247f, -.44f, 1f), hemB = At(b, .247f, -.44f, 1f);
                            m.Quad(oilskin, topA, topB, midB, midA, outward);
                            m.Quad(oilskin, midA, midB, hemB, hemA, outward);
                            m.Quad(oilskin, topB, topA, midA, midB, -outward);
                            m.Quad(oilskin, midB, midA, hemA, hemB, -outward);
                        }
                        return m;
                    }));
                }
                Put(Hips, Part("harpooner_belt", m =>
                {
                    m.Turn(leather, Vector3.Zero, 16, new Vector2(0.178f, 0.0f), new Vector2(0.18f, 0.05f));
                    m.Box(brass, new Vector3(0f, 0.025f, 0.15f), new Vector3(0.06f, 0.045f, 0.02f));
                    return m;
                }));
                // the hat and the goggles on its band
                Put(Head, Part("harpooner_hat", m =>
                {
                    m.Turn(leather, new Vector3(0f, 0.14f, 0f), 20, new Vector2(0.001f, -0.005f), new Vector2(0.24f, -0.02f), new Vector2(0.25f, 0f), new Vector2(0.1f, 0.01f),
                        new Vector2(0.1f, 0.1f), new Vector2(0.08f, 0.13f), new Vector2(0.001f, 0.135f));
                    m.Turn(brass, new Vector3(0f, 0.16f, 0f), 20, new Vector2(0.103f, 0f), new Vector2(0.103f, 0.025f));
                    foreach (float x in new[] { -0.045f, 0.045f })
                    {
                        m.Turn(brass, new Vector3(x, 0.17f, 0.098f), 10, new Vector2(0.001f, -0.012f), new Vector2(0.032f, -0.01f), new Vector2(0.032f, 0.012f), new Vector2(0.001f, 0.014f));
                        m.Box(glass, new Vector3(x, 0.17f, 0.113f), new Vector3(0.045f, 0.045f, 0.01f));
                    }
                    return m;
                }));
                // the reel on its frame on his back
                _reel = new Node3D { Position = new Vector3(0f, 0.35f, -0.2f) };
                Chest.AddChild(_reel);
                Put(_reel, Part("harpooner_reel", m =>
                {
                    m.Turn(wood, new Vector3(-0.12f, 0f, 0f), 14, new Vector2(0.001f, -0.01f), new Vector2(0.13f, -0.01f), new Vector2(0.13f, 0.01f), new Vector2(0.001f, 0.01f));
                    m.Turn(wood, new Vector3(0.12f, 0f, 0f), 14, new Vector2(0.001f, -0.01f), new Vector2(0.13f, -0.01f), new Vector2(0.13f, 0.01f), new Vector2(0.001f, 0.01f));
                    m.Turn(hemp, Vector3.Zero, 14, new Vector2(0.09f, -0.11f), new Vector2(0.1f, -0.06f), new Vector2(0.1f, 0.06f), new Vector2(0.09f, 0.11f));
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * MathF.Tau / 4f;
                        m.Beam(iron, new Vector3(-0.12f, 0f, 0f), new Vector3(-0.12f, MathF.Sin(a) * 0.12f, MathF.Cos(a) * 0.12f), 0.015f, 0.015f);
                    }
                    return m;
                }), degrees: new Vector3(0f, 0f, 90f));
                Put(Chest, Part("harpooner_frame", m =>
                {
                    m.Beam(leather, new Vector3(-0.14f, 0.5f, 0.05f), new Vector3(-0.12f, 0.15f, -0.17f), 0.04f, 0.012f);
                    m.Beam(leather, new Vector3(0.14f, 0.5f, 0.05f), new Vector3(0.12f, 0.15f, -0.17f), 0.04f, 0.012f);
                    return m;
                }));
                // the harpoon: shaft along the hand's forward, the barbed iron at the front
                _harpoon = new Node3D { Position = new Vector3(0f, -0.07f, 0f) };
                Hand[0].AddChild(_harpoon);
                Put(_harpoon, Part("harpooner_harpoon", m =>
                {
                    m.Beam(wood, new Vector3(0f, 0f, -0.55f), new Vector3(0f, 0f, 0.95f), 0.032f, 0.032f);
                    m.Beam(iron, new Vector3(0f, 0f, 0.95f), new Vector3(0f, 0f, 1.2f), 0.022f, 0.022f);
                    m.Turn(iron, new Vector3(0f, 0f, 1.2f), 8, new Vector2(0.001f, 0f), new Vector2(0.001f, 0f));
                    m.Beam(iron, new Vector3(0f, 0f, 1.33f), new Vector3(0.05f, 0f, 1.2f), 0.018f, 0.012f);
                    m.Beam(iron, new Vector3(0f, 0f, 1.33f), new Vector3(-0.05f, 0f, 1.2f), 0.018f, 0.012f);
                    m.Beam(iron, new Vector3(0f, 0f, 1.2f), new Vector3(0f, 0f, 1.42f), 0.03f, 0.012f);
                    m.Ring(hemp, new Vector3(0f, 0f, 0.92f), 0.03f, 0.008f);
                    return m;
                }));
            }

            private Vector3 _aim = Vector3.Up;

            protected override void Hold()
            {
                if (_harpoon.Visible) Point(_harpoon, Hand[0], _aim, MathF.Abs(_aim.Normalized().Y) > 0.95f ? Vector3.Back : Vector3.Up);
            }

            protected override void Act(float dt)
            {
                float charge = Rig.HarpoonCharge;
                bool thrown = Rig.LineOut;
                for (int s = 0; s < 2; s++)
                {
                    float drag = (Stride * 11f + 4f * MathF.Sin(Gait - .8f + s * Mathf.Pi) * Stride);
                    _coatTails[s].Basis = Euler(drag + 6f * charge, ChestPose.Y * 0.26f, Side(s) * drag * 0.45f);
                }
                _harpoon.Visible = !thrown;
                _aim = new Vector3(0f, 1f, 0.15f);
                // the reel spins while the line is out
                if (thrown) _reel.Rotate(Vector3.Up, dt * 14f);
                if (charge > 0f)
                {
                    // drawn back over the shoulder, the other arm pointing the way
                    float k = Smooth(charge * 1.4f);
                    ArmPose[0] = new Vector3(Mathf.Lerp(ArmPose[0].X, 150f, k), 0f, Mathf.Lerp(7f, 25f, k));
                    ElbowPose[0] = new Vector3(Mathf.Lerp(20f, 95f, k), 0f, 0f);
                    _aim = new Vector3(0f, 1f, 0.15f).Lerp(new Vector3(0f, 0.12f, 1f), k);
                    ArmPose[1] = new Vector3(85f * k, 0f, 10f);
                    ElbowPose[1] = new Vector3(10f, 0f, 0f);
                    ChestPose += new Vector3(-10f * k, 30f * k, 0f);
                    LegPose[0] += new Vector3(-12f * k, 0f, 0f);
                    LegPose[1] += new Vector3(18f * k, 0f, 0f);
                }
                else if (thrown)
                {
                    float cast = Smooth(Rig.LineTime / 0.09f);
                    float brace = Smooth((Rig.LineTime - 0.10f) / 0.26f);
                    ArmPose[0] = new Vector3(Mathf.Lerp(150f, 92f, cast) - 42f * brace, 0f, 25f - 17f * cast);
                    ElbowPose[0] = new Vector3(95f - 83f * cast + 56f * brace, 0f, 0f);
                    ArmPose[1] = new Vector3(85f - 25f * brace, 0f, 10f - 15f * brace);
                    ElbowPose[1] = new Vector3(10f + 55f * brace, 0f, 0f);
                    ChestPose += new Vector3(-10f + 34f * cast - 40f * brace, 30f - 58f * cast + 15f * brace, 0f);
                    LegPose[0] += new Vector3(-20f, 0f, 0f);
                    LegPose[1] += new Vector3(25f, 0f, 0f);
                    KneePose[1] += new Vector3(-20f, 0f, 0f);
                    Sink += 0.09f * brace;
                }
                else
                {
                    // carried at the trail; a jab when close
                    ArmPose[0] += new Vector3(10f, 0f, 0f);
                    ElbowPose[0].X += 40f;
                    float down = Contact, up = Windup * (1f - down);
                    if (up > 0f || down > 0f)
                    {
                        ArmPose[0] = ArmPose[0].Lerp(new Vector3(-10f, 0f, 8f), up).Lerp(new Vector3(80f, 0f, 8f), down);
                        ElbowPose[0] = ElbowPose[0].Lerp(new Vector3(100f, 0f, 0f), up).Lerp(new Vector3(10f, 0f, 0f), down);
                        _aim = _aim.Lerp(new Vector3(0f, -0.1f, 1f), up + down);
                        ArmPose[1] = ArmPose[1].Lerp(new Vector3(50f, 0f, -5f), up + down);
                        ChestPose += new Vector3(down * 10f, 20f * (up - down), 0f);
                    }
                }
            }

        }

        // ------------------------------------------------------------------ the grenadier
        /// <summary>Thickset, in a quilted red shirt and a stocking cap, a leather apron, a short black beard
        /// and a bandolier of bombs across the chest. He swings a lit bomb back low and lobs it, the other arm out for the aim.</summary>
        private partial class GrenadierBody : SailorBody
        {
            protected override Motion SpecialMotion => Rig.WindingLob ? Motion.Aim : Motion.Locomotion;
            private readonly Node3D _held;
            private readonly OmniLight3D _spark;
            private readonly Node3D _capTip;
            private float _followThrough;

            public GrenadierBody(EnemyRig rig) : base(rig)
            {
                Material skin = Cloth("ruddy", new Color(0.68f, 0.45f, 0.36f), 0.8f);
                Material red = Cloth("stripe_red", new Color(0.62f, 0.12f, 0.08f));
                Material cream = Cloth("stripe_cream", new Color(0.86f, 0.8f, 0.66f));
                Material trousers = Cloth("navy", new Color(0.13f, 0.14f, 0.24f));
                Material leather = Cloth("leather", new Color(0.24f, 0.13f, 0.06f), 0.6f);
                Material iron = Cloth("bombiron", new Color(0.07f, 0.07f, 0.075f), 0.5f, 0.6f);
                Material hair = Cloth("hair", new Color(0.06f, 0.045f, 0.035f));
                Material fire = Lit("fuse", new Color(1f, 0.6f, 0.2f), 4f);
                Frame(skin, trousers, red, leather, girth: 1.22f);
                Put(Hips, Part("grenadier_apron", m =>
                {
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 edge = new(side * .185f, .075f, .11f), middle = new(0f, .075f, .175f);
                        Vector3 hem = new(0f, -.32f, .22f), corner = new(side * .137f, -.32f, .15f);
                        m.Quad(leather, edge, middle, hem, corner, Vector3.Back);
                        m.Quad(leather, corner, hem, middle, edge, Vector3.Forward);
                    }
                    return m;
                }));
                // the bandolier and its bombs
                Put(Chest, Part("grenadier_bandolier", m =>
                {
                    Vector3 a = new(0.2f, 0.5f, 0.12f), b = new(-0.2f, 0.06f, 0.17f);
                    m.Beam(leather, a, b, 0.06f, 0.02f);
                    m.Beam(leather, a + new Vector3(0f, 0f, -0.27f), b + new Vector3(0f, 0f, -0.33f), 0.06f, 0.02f);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 p = a.Lerp(b, 0.15f + i * 0.23f) + new Vector3(0f, 0f, 0.05f);
                        m.Turn(iron, p, 10, new Vector2(0.001f, -0.055f), new Vector2(0.045f, -0.035f), new Vector2(0.055f, 0f), new Vector2(0.045f, 0.035f), new Vector2(0.001f, 0.055f));
                    }
                    return m;
                }), scale: new Vector3(1.1f, 1f, 1f));
                // the beard and the cap
                Put(Head, Part("grenadier_face", m =>
                {
                    m.Turn(hair, new Vector3(0f, -0.005f, 0.03f), 12, new Vector2(0.001f, -0.08f), new Vector2(0.06f, -0.05f), new Vector2(0.085f, 0.02f), new Vector2(0.08f, 0.05f));
                    m.Turn(red, new Vector3(0f, 0.12f, -0.005f), 16, new Vector2(0.1f, 0f), new Vector2(0.1f, 0.05f), new Vector2(0.085f, 0.09f), new Vector2(0.05f, 0.11f));
                    m.Turn(cream, new Vector3(0f, 0.12f, -0.005f), 16, new Vector2(0.104f, -0.005f), new Vector2(0.104f, 0.03f));
                    return m;
                }));
                _capTip = new Node3D { Position = new Vector3(0f, 0.23f, -0.03f) };
                Head.AddChild(_capTip);
                Put(_capTip, Part("grenadier_tip", m =>
                {
                    m.Beam(red, Vector3.Zero, new Vector3(0f, -0.04f, -0.16f), 0.07f, 0.05f);
                    m.Turn(cream, new Vector3(0f, -0.06f, -0.19f), 8, new Vector2(0.001f, -0.03f), new Vector2(0.03f, 0f), new Vector2(0.001f, 0.03f));
                    return m;
                }));
                // the bomb in the throwing hand, its fuse lit
                _held = new Node3D { Position = new Vector3(0f, -0.13f, 0.02f), Visible = false };
                Hand[0].AddChild(_held);
                Put(_held, Part("grenadier_bomb", m =>
                {
                    m.Turn(iron, Vector3.Zero, 12, new Vector2(0.001f, -0.13f), new Vector2(0.1f, -0.08f), new Vector2(0.13f, 0f), new Vector2(0.1f, 0.08f), new Vector2(0.001f, 0.13f));
                    m.Beam(iron, new Vector3(0f, -0.12f, 0f), new Vector3(0f, -0.2f, 0f), 0.025f, 0.025f);
                    return m;
                }));
                Put(_held, Part("grenadier_spark", m => { m.Turn(fire, new Vector3(0f, -0.23f, 0f), 6, new Vector2(0.001f, -0.03f), new Vector2(0.03f, 0f), new Vector2(0.001f, 0.03f)); return m; }));
                _spark = new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.18f), OmniRange = 2.2f, LightEnergy = 0f, Position = new Vector3(0f, -0.25f, 0f) };
                _held.AddChild(_spark);
            }

            protected override void Act(float dt)
            {
                _capTip.Basis = Euler(-10f * Stride + 6f * MathF.Sin(Clock * 4f), 0f, 5f * MathF.Sin(Clock * 2.3f));
                float charge = Rig.LobCharge;
                _held.Visible = Rig.WindingLob;
                _spark.LightEnergy = Rig.WindingLob ? 1.4f + 0.55f * MathF.Sin(Clock * 91f) : 0f;
                if (Rig.WindingLob)
                {
                    _followThrough = 1f;
                    // the bomb swung back low, then forward and up; the other arm out at the target
                    float back = Smooth(MathF.Min(1f, charge / 0.75f)), up = Smooth((charge - 0.75f) / 0.25f);
                    ArmPose[0] = new Vector3(Mathf.Lerp(Mathf.Lerp(0f, -60f, back), 120f, up), 0f, 14f);
                    ElbowPose[0] = new Vector3(Mathf.Lerp(15f, 30f, up), 0f, 0f);
                    ArmPose[1] = new Vector3(80f, 0f, 15f);
                    ElbowPose[1] = new Vector3(8f, 0f, 0f);
                    ChestPose += new Vector3(Mathf.Lerp(12f * back, -6f, up), Mathf.Lerp(25f * back, -15f, up), 0f);
                    KneePose[0] += new Vector3(-25f * back, 0f, 0f);
                    KneePose[1] += new Vector3(-25f * back, 0f, 0f);
                    Sink = 0.08f * back * (1f - up);
                }
                else if (_followThrough > 0f)
                {
                    float follow = Smooth(_followThrough);
                    ArmPose[0] = ArmPose[0].Lerp(new Vector3(115f, -18f, 14f), follow);
                    ArmPose[1] = ArmPose[1].Lerp(new Vector3(70f, 0f, 15f), follow);
                    ChestPose += new Vector3(20f * follow, -22f * follow, 0f);
                    KneePose[0].X -= 23f * follow;
                    _followThrough = Mathf.MoveToward(_followThrough, 0f, dt / 0.38f);
                }
                else Chop(0);
            }

            protected override void Hold()
            {
                if (Rig.IsDead) _held.Visible = false;
            }
        }

        // ------------------------------------------------------------------ the powder monkey
        /// <summary>A barefoot boy in a torn shirt with a powder keg on his shoulders, held up with both arms, its fuse on top.
        /// He runs bent under it; once the fuse is lit it spits and flares.</summary>
        private partial class KegBody : SailorBody
        {
            private readonly Node3D _keg, _flame;
            private readonly OmniLight3D _light;
            private float _sparkTimer;

            public KegBody(EnemyRig rig) : base(rig)
            {
                Material skin = Cloth("brown", new Color(0.45f, 0.29f, 0.19f), 0.8f);
                Material shirt = Cloth("rag", new Color(0.82f, 0.76f, 0.62f));
                Material trousers = Cloth("rust", new Color(0.48f, 0.22f, 0.12f));
                Material staves = Cloth("staves", new Color(0.46f, 0.3f, 0.15f), 0.75f);
                Material hoops = Cloth("hoops", new Color(0.18f, 0.17f, 0.16f), 0.5f, 0.7f);
                Material hair = Cloth("hair", new Color(0.06f, 0.045f, 0.035f));
                Material fire = Lit("fuse", new Color(1f, 0.6f, 0.2f), 4f);
                Frame(skin, trousers, shirt, skin, girth: 0.86f);

                Put(Head, Part("keg_hair", m =>
                {
                    m.Turn(hair, new Vector3(0f, 0.08f, -0.01f), 12, new Vector2(0.097f, 0.0f), new Vector2(0.1f, 0.05f), new Vector2(0.07f, 0.1f), new Vector2(0.001f, 0.12f));
                    m.Box(Cloth("grin", new Color(0.92f, 0.9f, 0.82f)), new Vector3(0f, 0.015f, 0.09f), new Vector3(0.05f, 0.012f, 0.01f));
                    return m;
                }));
                // the rags of his shirt hanging below the hem
                Put(Chest, Part("keg_rags", m =>
                {
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * MathF.Tau / 6f + 0.3f;
                        var p = new Vector3(MathF.Sin(a) * 0.155f, 0f, MathF.Cos(a) * 0.11f);
                        m.Quad(shirt, p + new Vector3(-0.03f, 0.02f, 0f), p + new Vector3(0.03f, 0.02f, 0f), p + new Vector3(0.015f, -0.09f - 0.03f * (i % 2), 0f), p + new Vector3(-0.01f, -0.08f, 0f), p);
                    }
                    return m;
                }), scale: new Vector3(0.96f, 1f, 0.96f));
                // the keg, held across the shoulders behind the head
                _keg = new Node3D { Position = new Vector3(0f, 0.8f, -0.12f), Basis = Euler(0f, 0f, 90f), Scale = Vector3.One * 1.15f };
                Chest.AddChild(_keg);
                Put(_keg, Part("keg_barrel", m =>
                {
                    m.Turn(staves, Vector3.Zero, 16, new Vector2(0.001f, -0.3f), new Vector2(0.17f, -0.3f), new Vector2(0.21f, -0.15f), new Vector2(0.225f, 0f),
                        new Vector2(0.21f, 0.15f), new Vector2(0.17f, 0.3f), new Vector2(0.001f, 0.3f));
                    foreach (float y in new[] { -0.25f, -0.09f, 0.09f, 0.25f })
                    {
                        float r = 0.226f - MathF.Abs(y) * 0.2f;
                        m.Turn(hoops, new Vector3(0f, y - 0.015f, 0f), 16, new Vector2(r + 0.006f, 0f), new Vector2(r + 0.006f, 0.03f));
                    }
                    m.Beam(Dark, new Vector3(0.21f, 0f, 0f), new Vector3(0.3f, 0f, 0f), 0.02f, 0.02f);   // the fuse
                    return m;
                }));
                _flame = new Node3D { Position = new Vector3(0.31f, 0f, 0f), Visible = false };
                _keg.AddChild(_flame);
                Put(_flame, Part("keg_flame", m =>
                {
                    m.Turn(fire, Vector3.Zero, 8, new Vector2(0.001f, -0.03f), new Vector2(0.035f, 0f), new Vector2(0.02f, 0.05f), new Vector2(0.001f, 0.08f));
                    return m;
                }), degrees: new Vector3(0f, 0f, -90f));
                _light = new OmniLight3D { LightColor = new Color(1f, 0.5f, 0.15f), OmniRange = 2.5f, LightEnergy = 0f, Position = new Vector3(0.25f, 0f, 0f) };
                _flame.AddChild(_light);
            }

            protected override void Act(float dt)
            {
                // both hands up on the keg; bent forward under it, more so at a run
                for (int s = 0; s < 2; s++)
                {
                    ArmPose[s] = new Vector3(150f, 0f, 30f);
                    ElbowPose[s] = new Vector3(105f, 0f, 0f);
                }
                ChestPose += new Vector3(10f + 12f * Stride, 0f, 0f);
                HeadPose += new Vector3(-12f - 8f * Stride, 0f, 0f);
                float fuse = Rig.FuseLeft;
                bool lit = fuse >= 0f;
                _flame.Visible = lit;
                float urgency = lit ? 1f - fuse / MathF.Max(0.01f, Rig.FuseSeconds) : 0f;
                float flare = lit ? 0.65f + 0.65f * urgency : 0f;
                _flame.Scale = Vector3.One * MathF.Max(0.1f, flare * (0.85f + 0.15f * MathF.Sin(Clock * 96f)));
                _light.LightEnergy = lit ? (0.85f + 1.4f * urgency) * (0.8f + 0.25f * MathF.Sin(Clock * 78f)) : 0f;
                if (lit)
                {
                    _sparkTimer -= dt;
                    if (_sparkTimer <= 0f)
                    {
                        _sparkTimer = Mathf.Lerp(0.09f, 0.045f, urgency);
                        ImpactFx.Of(this)?.FuseSparks(_flame.GlobalPosition, 2 + (int)(urgency * 3f), new Color(1f, 0.58f, 0.14f));
                    }
                }
                float sway = MathF.Sin(Gait) * 0.015f * Stride + 0.014f * urgency * MathF.Sin(Clock * 42f);
                _keg.Position = new Vector3(sway, 0.8f, -0.12f);
                _keg.Basis = Euler(0f, 0f, 90f - sway * 240f).Scaled(Vector3.One * 1.15f);
                ChestPose.X += 15f * urgency;
                ArmPose[0].X += 8f * urgency;
                ArmPose[1].X += 8f * urgency;
            }

            protected override void Hold()
            {
                if (!Rig.IsDead) return;
                _keg.Visible = false;
                _light.LightEnergy = 0f;
            }
        }

        // ------------------------------------------------------------------ the drowned sailor
        /// <summary>Bleached bones in the rags of a sailcloth shirt, a rusted chain at one ankle, two teal sparks in the
        /// sockets and the jaw hanging loose; sand runs out between the ribs. He comes up out of the sand when woken, shambles,
        /// claws with both hands, falls into a heap and stands up again.</summary>
        private partial class DrownedBody : SailorBody
        {
            private readonly Node3D _jaw;
            private readonly CpuParticles3D _sand;

            public DrownedBody(EnemyRig rig) : base(rig)
            {
                Material bone = Cloth("bone", new Color(0.86f, 0.81f, 0.68f), 0.7f);
                Material rag = Cloth("sailrag", new Color(0.64f, 0.6f, 0.5f));
                Material rust = Cloth("rust_chain", new Color(0.4f, 0.2f, 0.1f), 0.8f, 0.4f);
                Material eye = Lit("drowned_eye", new Color(0.35f, 0.86f, 0.73f), 1.1f);
                for (int s = 0; s < 2; s++)
                {
                    Put(Thigh[s], Limb(bone, 0.44f, 0.03f, 0.025f));
                    Put(Knee[s], Limb(bone, 0.42f, 0.027f, 0.022f));
                    Put(Foot[s], Part("drowned_foot", m =>
                    {
                        m.Turn(bone, Vector3.Zero, 10, new Vector2(.001f, -.041f), new Vector2(.032f, -.035f),
                            new Vector2(.034f, -.012f), new Vector2(.023f, .019f), new Vector2(.001f, .028f));
                        for (int toe = 0; toe < 4; toe++)
                        {
                            float x = -.022f + toe * .015f;
                            m.Beam(bone, new Vector3(x, -.028f, .015f), new Vector3(x * 1.2f, -.04f, .091f - .011f * toe), .012f, .012f);
                        }
                        return m;
                    }));
                    Put(Shoulder[s], Limb(bone, 0.29f, 0.025f, 0.02f));
                    Put(Elbow[s], Limb(bone, 0.26f, 0.02f, 0.017f));
                    Put(Hand[s], Part("drowned_hand", m =>
                    {
                        for (int f = 0; f < 4; f++) m.Beam(bone, new Vector3(-0.03f + f * 0.02f, 0f, 0f), new Vector3(-0.035f + f * 0.023f, -0.11f, 0.02f), 0.01f, 0.01f);
                        return m;
                    }));
                }
                // pelvis, spine, ribs and skull
                Put(Hips, Part("drowned_pelvis", m => { m.Turn(bone, Vector3.Zero, 10, new Vector2(0.05f, -0.08f), new Vector2(0.15f, 0f), new Vector2(0.1f, 0.05f)); return m; }),
                    scale: new Vector3(1f, 1f, 0.6f));
                Put(Chest, Part("drowned_spine", m =>
                {
                    m.Beam(bone, new Vector3(0f, -0.05f, -0.06f), new Vector3(0f, 0.62f, -0.05f), 0.035f, 0.035f);
                    m.Beam(bone, new Vector3(-0.19f, 0.5f, 0.01f), new Vector3(0.19f, 0.5f, 0.01f), 0.03f, 0.03f);   // the collarbones
                    m.Beam(bone, new Vector3(0f, 0.2f, 0.11f), new Vector3(0f, 0.46f, 0.11f), 0.035f, 0.02f);         // the breastbone
                    return m;
                }));
                Put(Chest, Part("drowned_ribs", m =>
                {
                    for (int i = 0; i < 6; i++)
                    {
                        float y = 0.16f + i * 0.055f, r = 0.12f + 0.05f * MathF.Sin((i + 1) / 7f * MathF.PI);
                        m.Turn(bone, new Vector3(0f, y, 0f), 16, new Vector2(r, 0f), new Vector2(r + 0.004f, 0.02f));
                    }
                    return m;
                }), scale: new Vector3(1.15f, 1f, 0.8f));
                Put(Chest, Part("drowned_rags", m =>
                {
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i * MathF.Tau / 7f;
                        var top = new Vector3(MathF.Sin(a) * 0.2f, 0.52f, MathF.Cos(a) * 0.14f);
                        var low = new Vector3(MathF.Sin(a + 0.2f) * 0.19f, 0.12f + 0.08f * (i % 3), MathF.Cos(a + 0.2f) * 0.15f);
                        m.Quad(rag, top + new Vector3(-0.06f, 0f, 0f), top + new Vector3(0.06f, 0f, 0f), low + new Vector3(0.03f, 0f, 0f), low + new Vector3(-0.04f, 0f, 0f), top);
                    }
                    return m;
                }));
                Put(Head, Part("drowned_skull", m =>
                {
                    m.Turn(bone, new Vector3(0f, 0.08f, 0f), 14, new Vector2(0.001f, -0.07f), new Vector2(0.07f, -0.06f), new Vector2(0.095f, 0f), new Vector2(0.09f, 0.06f),
                        new Vector2(0.06f, 0.1f), new Vector2(0.001f, 0.115f));
                    foreach (float x in new[] { -0.038f, 0.038f })
                    {
                        m.Turn(Dark, new Vector3(x, 0.085f, 0.076f), 14, new Vector2(.001f, -.023f),
                            new Vector2(.014f, -.019f), new Vector2(.024f, -.004f), new Vector2(.023f, .013f), new Vector2(.001f, .023f));
                        m.Turn(eye, new Vector3(x, 0.085f, 0.10f), 10, new Vector2(0.001f, -0.004f),
                            new Vector2(0.0045f, 0f), new Vector2(0.001f, 0.004f));
                    }
                    m.Box(Dark, new Vector3(0f, 0.04f, 0.093f), new Vector3(0.02f, 0.03f, 0.01f));
                    return m;
                }));
                _jaw = new Node3D { Position = new Vector3(0f, 0.04f, 0.02f) };
                Head.AddChild(_jaw);
                Put(_jaw, Part("drowned_jaw", m =>
                {
                    m.Box(bone, new Vector3(0f, -0.03f, 0.055f), new Vector3(0.11f, 0.03f, 0.06f));
                    for (int t = 0; t < 5; t++) m.Box(bone, new Vector3(-0.036f + t * 0.018f, -0.008f, 0.08f), new Vector3(0.011f, 0.018f, 0.01f));
                    return m;
                }));
                Put(Knee[1], Part("drowned_chain", m =>
                {
                    for (int i = 0; i < 4; i++) m.Ring(rust, new Vector3(0f, -0.38f - i * 0.05f, 0.07f + i * 0.015f), 0.03f, 0.008f);
                    return m;
                }), degrees: new Vector3(0f, 90f, 0f));
                // the sand running out of the ribs
                _sand = new CpuParticles3D
                {
                    Amount = 12, Lifetime = 0.9f, Position = new Vector3(0f, 0.25f, 0f), Direction = Vector3.Down, Spread = 25f,
                    InitialVelocityMin = 0.1f, InitialVelocityMax = 0.4f, Gravity = new Vector3(0f, -4f, 0f), ScaleAmountMin = 0.6f, ScaleAmountMax = 1f,
                    Mesh = new BoxMesh { Size = Vector3.One * 0.025f, Material = Cloth("sand", new Color(0.86f, 0.72f, 0.48f)) },
                    LocalCoords = false
                };
                Chest.AddChild(_sand);
            }

            protected override void Act(float dt)
            {
                // a shamble: one leg drags, the head lolls, the jaw hangs and works
                LegPose[1].X *= 0.6f;
                HeadPose += new Vector3(8f, 0f, 14f * MathF.Sin(Clock * 0.7f + Rig.Phase));
                ChestPose += new Vector3(12f, 0f, 6f * MathF.Sin(Clock * 1.3f));
                _jaw.Basis = Euler(18f + 10f * MathF.Sin(Clock * 3f + Rig.Phase), 0f, 0f);
                for (int s = 0; s < 2; s++)
                {
                    ArmPose[s] = new Vector3(55f + 10f * MathF.Sin(Clock * 2f + s), 0f, 10f);
                    ElbowPose[s] = new Vector3(20f, 0f, 0f);
                }
                // both hands claw down together
                float down = Contact, up = Windup * (1f - down);
                if (up > 0f || down > 0f)
                    for (int s = 0; s < 2; s++)
                    {
                        ArmPose[s] = ArmPose[s].Lerp(new Vector3(150f, 0f, 18f), up).Lerp(new Vector3(32f, 0f, 18f), down);
                        ElbowPose[s] = ElbowPose[s].Lerp(new Vector3(40f, 0f, 0f), up).Lerp(Vector3.Zero, down);
                    }

                // up out of the sand it slept in, and down into a heap and back
                float risen = Rig.Risen, fallen = Smooth(Rig.Fallen);
                float fold = Smooth(Rig.Fallen * 1.25f), limbs = Smooth((Rig.Fallen - 0.13f) / 0.87f);
                Sink = (1f - Smooth(risen)) * 1.62f + fallen * 0.8f;
                if (risen < 1f)
                {
                    // clawing its way out
                    float claw = MathF.Sin(Clock * 8f);
                    float digging = 1f - Smooth((risen - 0.52f) / 0.48f);
                    ArmPose[0] = ArmPose[0].Lerp(new Vector3(160f + 15f * claw, 0f, 20f), digging);
                    ArmPose[1] = ArmPose[1].Lerp(new Vector3(160f - 15f * claw, 0f, 20f), digging);
                    ChestPose.X += 23f * (1f - risen);
                }
                if (fallen > 0f)
                {
                    ChestPose = ChestPose.Lerp(new Vector3(75f, 25f, 30f), fold);
                    HeadPose = HeadPose.Lerp(new Vector3(30f, 60f, 50f), limbs);
                    for (int s = 0; s < 2; s++)
                    {
                        ArmPose[s] = ArmPose[s].Lerp(new Vector3(20f, 0f, 80f), limbs);
                        LegPose[s] = LegPose[s].Lerp(new Vector3(70f, 0f, 35f + 20f * s), fold);
                        KneePose[s] = KneePose[s].Lerp(new Vector3(-100f, 0f, 0f), fold);
                    }
                }
                _sand.Emitting = !Rig.IsDead && (risen < 1f || Stride > 0.2f || Clock % 3f < 1f);
            }

            protected override void Hold()
            {
                if (Rig.IsDead) _sand.Emitting = false;
            }
        }

        // ------------------------------------------------------------------ the hauler
        /// <summary>One of the men who haul a pirate island-ship over the sand: bare to the waist and burnt dark, a faded red
        /// cloth knotted over the head, wide pale trousers rolled to the shin, a leather pad on the shoulder the rope runs over
        /// and a hooked knife at the belt. On the rope he leans into it, both hands on it, and throws his weight on the pull;
        /// let go of it, he fights with the knife.</summary>
        private partial class HaulerBody : SailorBody
        {
            protected override Motion SpecialMotion => Rig.Hauling ? Motion.Haul : Motion.Locomotion;
            private readonly Node3D _knife, _sheathed, _rope;
            private float _heave, _ropeLoad = 1f;

            public HaulerBody(EnemyRig rig) : base(rig)
            {
                Material skin = Cloth("sunburnt", new Color(0.42f, 0.26f, 0.17f), 0.7f);
                Material cloth = Cloth("faded_red", new Color(0.56f, 0.2f, 0.13f));
                Material trousers = Cloth("pale_linen", new Color(0.78f, 0.72f, 0.6f));
                Material leather = Cloth("leather", new Color(0.24f, 0.13f, 0.06f), 0.6f);
                Material hemp = Cloth("hemp", new Color(0.62f, 0.5f, 0.32f), 0.95f);
                Material steel = Cloth("axe", new Color(0.55f, 0.56f, 0.58f), 0.35f, 0.85f);
                Material hair = Cloth("hair", new Color(0.06f, 0.045f, 0.035f));
                Frame(skin, trousers, skin, skin, girth: 1.04f);

                // the rolled cuffs, the sash and the knife at the belt
                for (int s = 0; s < 2; s++)
                    Put(Knee[s], Part("hauler_cuff", m => { m.Turn(trousers, new Vector3(0f, -0.2f, 0f), 10, new Vector2(0.06f, 0f), new Vector2(0.066f, 0.06f)); return m; }));
                Put(Hips, Part("hauler_sash", m =>
                {
                    m.Turn(cloth, Vector3.Zero, 16, new Vector2(0.172f, -0.02f), new Vector2(0.178f, 0.08f));
                    m.Box(cloth, new Vector3(-0.12f, -0.1f, 0.14f), new Vector3(0.06f, 0.22f, 0.02f));
                    return m;
                }), new Vector3(0f, 0.04f, 0f), new Vector3(1.08f, 1f, 0.84f));
                ArrayMesh knife = Part("hauler_knife", m =>
                {
                    m.Beam(leather, new Vector3(0f, 0f, -0.06f), new Vector3(0f, 0f, 0.06f), 0.03f, 0.03f);
                    m.Beam(steel, new Vector3(0f, 0f, 0.06f), new Vector3(0f, 0.03f, 0.25f), 0.012f, 0.04f);
                    m.Beam(steel, new Vector3(0f, 0.03f, 0.25f), new Vector3(0f, 0.07f, 0.3f), 0.01f, 0.025f);
                    return m;
                });
                _sheathed = new Node3D { Position = new Vector3(0.15f, -0.02f, 0.1f), Basis = Euler(100f, 0f, 10f) };
                Hips.AddChild(_sheathed);
                Put(_sheathed, knife);
                _knife = new Node3D { Position = new Vector3(0f, -0.08f, 0f), Basis = Euler(20f, 0f, 0f), Visible = false };
                Hand[0].AddChild(_knife);
                Put(_knife, knife);
                // the pad of the harness on the shoulder the rope runs over, and its strap across the chest
                Put(Chest, Part("hauler_pad", m =>
                {
                    m.Box(leather, new Vector3(0.17f, 0.53f, -0.01f), new Vector3(0.16f, 0.06f, 0.24f));
                    m.Beam(leather, new Vector3(0.17f, 0.52f, 0.1f), new Vector3(-0.17f, 0.06f, 0.15f), 0.05f, 0.015f);
                    m.Beam(leather, new Vector3(0.17f, 0.52f, -0.11f), new Vector3(-0.17f, 0.06f, -0.15f), 0.05f, 0.015f);
                    return m;
                }), scale: new Vector3(1.04f, 1f, 1f));
                // the head cloth, its knot and tails behind; a short beard
                Put(Head, Part("hauler_cloth", m =>
                {
                    m.Turn(cloth, new Vector3(0f, 0.07f, -0.005f), 16, new Vector2(0.098f, 0.0f), new Vector2(0.103f, 0.06f), new Vector2(0.075f, 0.115f), new Vector2(0.001f, 0.128f));
                    m.Turn(cloth, new Vector3(0f, 0.08f, -0.1f), 8, new Vector2(0.001f, -0.03f), new Vector2(0.035f, 0f), new Vector2(0.001f, 0.03f));
                    m.Quad(cloth, new Vector3(-0.02f, 0.08f, -0.11f), new Vector3(0.03f, 0.08f, -0.11f), new Vector3(0.05f, -0.1f, -0.15f), new Vector3(0.0f, -0.1f, -0.14f), Vector3.Forward);
                    m.Turn(hair, new Vector3(0f, -0.01f, 0.03f), 10, new Vector2(0.001f, -0.07f), new Vector2(0.055f, -0.04f), new Vector2(0.08f, 0.02f));
                    return m;
                }));
                // a hand's length of the rope, from the grip back over the shoulder: the ship's rope is drawn on from there
                _rope = new Node3D { Position = new Vector3(0f, -0.07f, 0f) };
                Hand[1].AddChild(_rope);
                Put(_rope, Part("hauler_rope", m => { m.Beam(hemp, Vector3.Zero, new Vector3(0f, 0f, -0.75f), 0.045f, 0.045f); return m; }));
            }

            protected override void Hold()
            {
                // the rope runs from the leading hand over the shoulder and away behind him, to the ship
                if (_rope.Visible) Point(_rope, Hand[1], new Vector3(0.15f, 0.35f, 1f), Vector3.Up);
            }

            protected override void Act(float dt)
            {
                bool hauling = Rig.Hauling;
                _ropeLoad = Mathf.MoveToward(_ropeLoad, hauling ? 1f : 0f, dt * 4.5f);
                _knife.Visible = _ropeLoad < 0.45f;
                _sheathed.Visible = !_knife.Visible;
                _rope.Visible = hauling;
                if (hauling)
                {
                    // leaning into the rope; every few seconds he gathers himself and throws his weight on it
                    float call = (Clock * 0.45f + Rig.Phase * 0.37f) % 1f;
                    _heave = call < 0.12f ? Smooth(call / 0.12f) : call < 0.3f ? 1f - Smooth((call - 0.12f) / 0.18f) : 0f;
                    ChestPose += new Vector3(20f + 12f * _heave, 0f, 0f);
                    HeadPose += new Vector3(-16f - 6f * _heave, 0f, 0f);
                    ArmPose[0] = new Vector3(62f, 0f, 14f);
                    ElbowPose[0] = new Vector3(118f + 6f * _heave, 0f, 0f);
                    ArmPose[1] = new Vector3(58f - 8f * _heave, 0f, -18f);
                    ElbowPose[1] = new Vector3(72f, 0f, 0f);
                    LegPose[0] += new Vector3(-6f * _heave, 0f, 0f);
                    KneePose[1] += new Vector3(-14f * _heave, 0f, 0f);
                    Sink = 0.04f * _heave;
                }
                else
                {
                    // the knife held low and forward, the other hand out
                    ArmPose[0] += new Vector3(30f, 0f, 8f);
                    ElbowPose[0].X += 40f;
                    ArmPose[1] += new Vector3(35f, 0f, 12f);
                    ChestPose += new Vector3(8f, 0f, 0f);
                    ArmPose[0] = ArmPose[0].Lerp(new Vector3(-22f, -25f, 13f), Smooth(_ropeLoad));
                    ChestPose.X += 15f * _ropeLoad;
                    Sink += 0.05f * _ropeLoad;
                    Chop(0);
                }
            }
        }
    }
}
