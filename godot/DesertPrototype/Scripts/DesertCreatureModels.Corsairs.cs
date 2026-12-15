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
            if (!Cloths.TryGetValue(name, out Material m)) Cloths[name] = m = Matte(color, roughness, metallic);
            return m;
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
            protected readonly Node3D Hips, Chest, Head;
            protected readonly Node3D[] Shoulder = new Node3D[2], Elbow = new Node3D[2], Hand = new Node3D[2], Thigh = new Node3D[2], Knee = new Node3D[2];
            protected Vector3 ChestPose, HeadPose;
            protected readonly Vector3[] ArmPose = new Vector3[2], ElbowPose = new Vector3[2], LegPose = new Vector3[2], KneePose = new Vector3[2];
            protected float Lift, Gait, Stride, Sink;
            /// <summary>Seconds since the last strike began, and how long its windup was.</summary>
            protected float SwingT = 9f, SwingFor = 0.6f;
            protected int Swings;
            private int _seen;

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
                }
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
                    Put(Thigh[s], Limb(trousers, 0.44f, 0.085f * girth, 0.062f * girth));
                    Put(Knee[s], Limb(trousers, 0.42f, 0.062f * girth, 0.048f));
                    Put(Knee[s], Part("foot" + boots.GetHashCode(), m => { m.Box(boots, new Vector3(0f, -0.45f, 0.05f), new Vector3(0.1f, 0.07f, 0.24f)); return m; }));
                    Put(Shoulder[s], Limb(sleeves, 0.29f, 0.058f * girth, 0.047f * girth));
                    Put(Elbow[s], Limb(skin, 0.26f, 0.045f * girth, 0.035f));
                    Put(Hand[s], Part("hand" + skin.GetHashCode(), m => { m.Turn(skin, new Vector3(0f, -0.07f, 0f), 8, new Vector2(0.001f, -0.03f), new Vector2(0.04f, -0.01f), new Vector2(0.045f, 0.04f), new Vector2(0.03f, 0.08f)); return m; }));
                }
                Put(Hips, Part("pelvis" + trousers.GetHashCode(), m => { m.Turn(trousers, Vector3.Zero, 14, new Vector2(0.12f, -0.12f), new Vector2(0.17f, -0.04f), new Vector2(0.16f, 0.06f)); return m; }),
                    scale: new Vector3(1.05f * girth, 1f, 0.8f * girth));
                Put(Chest, Part("torso" + shirt.GetHashCode(), m =>
                {
                    m.Turn(shirt, Vector3.Zero, 16, new Vector2(0.15f, 0f), new Vector2(0.17f, 0.18f), new Vector2(0.2f, 0.4f), new Vector2(0.17f, 0.52f), new Vector2(0.06f, 0.58f));
                    return m;
                }), scale: new Vector3(1.12f * girth, 1f, 0.72f * girth));
                Put(Chest, Limb(skin, 0.08f, 0.05f, 0.055f), new Vector3(0f, 0.62f, 0.01f));   // the neck
                Put(Head, Part("head" + skin.GetHashCode(), m =>
                {
                    m.Turn(skin, new Vector3(0f, 0.07f, 0f), 14, new Vector2(0.001f, -0.11f), new Vector2(0.07f, -0.095f), new Vector2(0.095f, -0.02f),
                        new Vector2(0.092f, 0.05f), new Vector2(0.06f, 0.1f), new Vector2(0.001f, 0.118f));
                    m.Box(skin, new Vector3(0f, 0.06f, 0.095f), new Vector3(0.03f, 0.05f, 0.04f));   // the nose
                    m.Box(Dark, new Vector3(0.035f, 0.1f, 0.083f), new Vector3(0.025f, 0.012f, 0.01f));
                    m.Box(Dark, new Vector3(-0.035f, 0.1f, 0.083f), new Vector3(0.025f, 0.012f, 0.01f));
                    return m;
                }));
            }

            protected override void Animate(float dt)
            {
                float speed = Rig.IsDead ? 0f : new Vector2(Rig.Velocity.X, Rig.Velocity.Z).Length();
                Stride = Mathf.MoveToward(Stride, Math.Clamp(speed / 2.6f, 0f, 1f), dt * 4f);
                Gait += dt * speed * 3.2f;
                if (Rig.SwingCount != _seen)
                {
                    SwingFor = SwingT < 0.8f ? Rig.StrikeGap : 0.6f / MathF.Max(0.1f, Rig.ClipPace);
                    _seen = Rig.SwingCount;
                    SwingT = 0f;
                    Swings++;
                }
                SwingT += dt;

                for (int s = 0; s < 2; s++)
                {
                    float swing = MathF.Sin(Gait + s * MathF.PI);
                    LegPose[s] = new Vector3(30f * swing * Stride, 0f, 2f);
                    KneePose[s] = new Vector3(-(5f + 50f * Stride * MathF.Max(0f, MathF.Sin(Gait + s * MathF.PI + 1.3f))), 0f, 0f);
                    ArmPose[s] = new Vector3(-24f * swing * Stride, 0f, 7f);
                    ElbowPose[s] = new Vector3(14f + 16f * Stride, 0f, 0f);
                }
                ChestPose = new Vector3(5f * Stride, 7f * MathF.Sin(Gait) * Stride, 0f);
                HeadPose = new Vector3(-3f * Stride, -5f * MathF.Sin(Gait) * Stride, 0f);
                Lift = MathF.Abs(MathF.Cos(Gait)) * 0.035f * Stride;
                Sink = 0f;
                if (Rig.IsDead)
                {
                    // gone limp: the arms fall out, the knees give
                    float k = Smooth(DeadFor / 0.4f);
                    for (int s = 0; s < 2; s++)
                    {
                        ArmPose[s] = new Vector3(20f * k, 0f, 7f + 40f * k);
                        ElbowPose[s] = new Vector3(10f, 0f, 0f);
                        KneePose[s] = new Vector3(-25f * k, 0f, 0f);
                    }
                }
                else Act(dt);
                Apply();
                Hold();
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
            protected float Windup => SwingT < SwingFor ? Smooth(SwingT / SwingFor) : 0f;
            protected float Follow => SwingT >= SwingFor && SwingT < SwingFor + 0.35f ? 1f - (SwingT - SwingFor) / 0.35f : 0f;

            /// <summary>A chop from overhead with arm <paramref name="s"/>.</summary>
            protected void Chop(int s)
            {
                float up = Windup, down = Follow;
                if (up <= 0f && down <= 0f) return;
                ArmPose[s] = up > 0f ? new Vector3(Mathf.Lerp(ArmPose[s].X, 165f, up), 0f, 10f) : new Vector3(Mathf.Lerp(35f, 165f, down * down), 0f, 10f);
                ElbowPose[s] = new Vector3(up > 0f ? 70f * up : 15f, 0f, 0f);
                ChestPose += new Vector3(up > 0f ? -8f * up : 14f * down, Side(s) * 18f * (up - down), 0f);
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
                }
            }
        }

        // ------------------------------------------------------------------ the boarder
        /// <summary>Bare arms burnt by the sun, an indigo wrap round the head with its veil over the mouth and a tail down the
        /// back, ochre trousers, a red sash, crossed straps, a coil of rope over the shoulder and a boarding axe in each hand.
        /// He strikes with each in turn, and comes down from the sky hand over hand on a rope.</summary>
        private partial class BoarderBody : SailorBody
        {
            private readonly MeshInstance3D _rope;
            private readonly Node3D _wrapTail;
            private float _ropeUp;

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
                Frame(skin, ochre, skin, leather, girth: 1.08f);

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
                    m.Quad(indigo, new Vector3(-0.085f, 0.07f, 0.075f), new Vector3(0.085f, 0.07f, 0.075f), new Vector3(0.07f, -0.04f, 0.085f), new Vector3(-0.07f, -0.04f, 0.085f), Vector3.Forward);
                    return m;
                }));
                _wrapTail = new Node3D { Position = new Vector3(0f, 0.12f, -0.09f) };
                Head.AddChild(_wrapTail);
                Put(_wrapTail, Part("boarder_tail", m =>
                {
                    m.Quad(indigo, new Vector3(-0.05f, 0f, 0f), new Vector3(0.05f, 0f, 0f), new Vector3(0.035f, -0.42f, -0.06f), new Vector3(-0.04f, -0.42f, -0.06f), Vector3.Back);
                    return m;
                }));
                // an axe in each hand, the blade forward
                ArrayMesh axe = Part("boarder_axe", m =>
                {
                    m.Beam(wood, new Vector3(0f, -0.08f, -0.12f), new Vector3(0f, -0.08f, 0.38f), 0.03f, 0.03f);
                    m.Box(steel, new Vector3(0f, -0.15f, 0.33f), new Vector3(0.015f, 0.16f, 0.1f));
                    m.Box(steel, new Vector3(0f, -0.04f, 0.33f), new Vector3(0.012f, 0.05f, 0.03f));
                    return m;
                });
                for (int s = 0; s < 2; s++) Put(Hand[s], axe, degrees: new Vector3(25f, 0f, 0f));

                _rope = Put(this, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 1f, RadialSegments = 6, Material = hemp },
                    new Vector3(0.0f, 1.95f, 0.05f));
                _rope.Visible = false;
            }

            protected override void Act(float dt)
            {
                _wrapTail.Basis = Euler(12f * Stride + 4f * MathF.Sin(Clock * 3f), 0f, 3f * MathF.Sin(Clock * 2.1f));
                if (Rig.Dropping)
                {
                    // hand over hand down the rope, the knees drawn up round it
                    float hand = MathF.Sin(Clock * 9f);
                    ArmPose[0] = new Vector3(172f + 6f * hand, 0f, -6f);
                    ArmPose[1] = new Vector3(172f - 6f * hand, 0f, -6f);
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
            private readonly Node3D _harpoon, _reel;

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
                Put(Hips, Part("harpooner_skirt", m =>
                {
                    for (int i = 0; i < 14; i++)
                    {
                        float a = Mathf.DegToRad(30f + i * 300f / 14f), b = Mathf.DegToRad(30f + (i + 1) * 300f / 14f);
                        Vector3 At(float ang, float r, float y) => new(MathF.Sin(ang) * r, y, MathF.Cos(ang) * r * 0.8f);
                        m.Quad(oilskin, At(a, 0.18f, 0.04f), At(b, 0.18f, 0.04f), At(b, 0.27f, -0.5f), At(a, 0.27f, -0.5f), At((a + b) * 0.5f, 1f, -0.1f));
                    }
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
                    m.Box(Dark, new Vector3(0f, -0.005f, 0.092f), new Vector3(0.1f, 0.03f, 0.01f));   // the stubble round the mouth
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
                    // the throw followed through, braced against the haul
                    ArmPose[0] = new Vector3(80f, 0f, 8f);
                    ElbowPose[0] = new Vector3(15f, 0f, 0f);
                    ArmPose[1] = new Vector3(60f, 0f, -5f);
                    ElbowPose[1] = new Vector3(40f, 0f, 0f);
                    ChestPose += new Vector3(-12f, -15f, 0f);
                    LegPose[0] += new Vector3(-20f, 0f, 0f);
                    LegPose[1] += new Vector3(25f, 0f, 0f);
                    KneePose[1] += new Vector3(-20f, 0f, 0f);
                }
                else
                {
                    // carried at the trail; a jab when close
                    ArmPose[0] += new Vector3(10f, 0f, 0f);
                    ElbowPose[0].X += 40f;
                    float up = Windup, down = Follow;
                    if (up > 0f || down > 0f)
                    {
                        ArmPose[0] = new Vector3(up > 0f ? Mathf.Lerp(30f, -10f, up) : Mathf.Lerp(80f, -10f, 1f - down), 0f, 8f);
                        ElbowPose[0] = new Vector3(up > 0f ? 100f : Mathf.Lerp(10f, 100f, 1f - down), 0f, 0f);
                        _aim = new Vector3(0f, -0.1f, 1f);
                        ArmPose[1] = new Vector3(50f, 0f, -5f);
                        ChestPose += new Vector3(down * 10f, 20f * (up - down), 0f);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ the grenadier
        /// <summary>Thickset, in a red and cream striped shirt and a red stocking cap, a leather apron, a short black beard
        /// and a bandolier of bombs across the chest. He swings a lit bomb back low and lobs it, the other arm out for the aim.</summary>
        private partial class GrenadierBody : SailorBody
        {
            private readonly Node3D _held;
            private readonly OmniLight3D _spark;
            private readonly Node3D _capTip;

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
                Frame(skin, trousers, cream, leather, girth: 1.22f, sleeves: red);

                // the stripes of the shirt, round the torso
                Put(Chest, Part("grenadier_stripes", m =>
                {
                    for (int i = 0; i < 4; i++)
                    {
                        float y = 0.05f + i * 0.12f;
                        float r0 = 0.152f + 0.05f * MathF.Sin(MathF.Min(1f, y / 0.4f) * MathF.PI * 0.5f), r1 = r0 + 0.006f;
                        m.Turn(red, Vector3.Zero, 16, new Vector2(r1 + 0.002f, y), new Vector2(r1 + 0.004f, y + 0.05f));
                    }
                    return m;
                }), scale: new Vector3(1.12f * 1.22f, 1f, 0.72f * 1.22f));
                Put(Hips, Part("grenadier_apron", m =>
                {
                    m.Quad(leather, new Vector3(-0.17f, 0.08f, 0.17f), new Vector3(0.17f, 0.08f, 0.17f), new Vector3(0.15f, -0.42f, 0.2f), new Vector3(-0.15f, -0.42f, 0.2f), Vector3.Forward);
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
                _held.Visible = charge > 0f;
                _spark.LightEnergy = charge > 0f ? 1.2f + 0.8f * GD.Randf() : 0f;
                if (charge > 0f)
                {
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
                else Chop(0);   // a clout with the fist
            }
        }

        // ------------------------------------------------------------------ the powder monkey
        /// <summary>A barefoot boy in a torn shirt with a powder keg on his shoulders, held up with both arms, its fuse on top.
        /// He runs bent under it; once the fuse is lit it spits and flares.</summary>
        private partial class KegBody : SailorBody
        {
            private readonly Node3D _keg, _flame;
            private readonly OmniLight3D _light;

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
                if (lit)
                {
                    float flare = 0.6f + (1f - fuse / MathF.Max(0.01f, Rig.FuseSeconds)) * 0.6f;
                    _flame.Scale = Vector3.One * flare * (0.8f + 0.4f * GD.Randf());
                    _light.LightEnergy = 0.6f * flare;
                    _keg.Position = new Vector3(0.01f * MathF.Sin(Clock * 40f), 0.8f, -0.12f);   // it shakes in his panic
                }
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
                Material eye = Lit("drowned_eye", new Color(0.35f, 1f, 0.85f), 4f);
                for (int s = 0; s < 2; s++)
                {
                    Put(Thigh[s], Limb(bone, 0.44f, 0.03f, 0.025f));
                    Put(Knee[s], Limb(bone, 0.42f, 0.027f, 0.022f));
                    Put(Knee[s], Part("drowned_foot", m => { m.Box(bone, new Vector3(0f, -0.45f, 0.05f), new Vector3(0.07f, 0.03f, 0.2f)); m.Turn(bone, Vector3.Zero, 8, new Vector2(0.001f, -0.03f), new Vector2(0.04f, 0f), new Vector2(0.001f, 0.03f)); return m; }));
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
                        m.Box(Dark, new Vector3(x, 0.085f, 0.082f), new Vector3(0.042f, 0.038f, 0.02f));
                        m.Turn(eye, new Vector3(x, 0.085f, 0.09f), 6, new Vector2(0.001f, -0.008f), new Vector2(0.009f, 0f), new Vector2(0.001f, 0.008f));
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
                float up = Windup, down = Follow;
                if (up > 0f || down > 0f)
                    for (int s = 0; s < 2; s++)
                    {
                        ArmPose[s] = new Vector3(up > 0f ? Mathf.Lerp(55f, 150f, up) : Mathf.Lerp(30f, 150f, down * down), 0f, 18f);
                        ElbowPose[s] = new Vector3(40f * up, 0f, 0f);
                    }

                // up out of the sand it slept in, and down into a heap and back
                float risen = Rig.Risen, fallen = Smooth(Rig.Fallen);
                Sink = (1f - Smooth(risen)) * 1.62f + fallen * 0.8f;
                if (risen < 1f)
                {
                    // clawing its way out
                    float claw = MathF.Sin(Clock * 8f);
                    ArmPose[0] = new Vector3(160f + 15f * claw, 0f, 20f);
                    ArmPose[1] = new Vector3(160f - 15f * claw, 0f, 20f);
                    _sand.Emitting = true;
                }
                if (fallen > 0f)
                {
                    ChestPose = ChestPose.Lerp(new Vector3(75f, 25f, 30f), fallen);
                    HeadPose = HeadPose.Lerp(new Vector3(30f, 60f, 50f), fallen);
                    for (int s = 0; s < 2; s++)
                    {
                        ArmPose[s] = ArmPose[s].Lerp(new Vector3(20f, 0f, 80f), fallen);
                        LegPose[s] = LegPose[s].Lerp(new Vector3(70f, 0f, 35f + 20f * s), fallen);
                        KneePose[s] = KneePose[s].Lerp(new Vector3(-100f, 0f, 0f), fallen);
                    }
                }
                _sand.Emitting = !Rig.IsDead && (risen < 1f || Stride > 0.2f || Clock % 3f < 1f);
            }
        }

        // ------------------------------------------------------------------ the hauler
        /// <summary>One of the men who haul a pirate island-ship over the sand: bare to the waist and burnt dark, a faded red
        /// cloth knotted over the head, wide pale trousers rolled to the shin, a leather pad on the shoulder the rope runs over
        /// and a hooked knife at the belt. On the rope he leans into it, both hands on it, and throws his weight on the pull;
        /// let go of it, he fights with the knife.</summary>
        private partial class HaulerBody : SailorBody
        {
            private readonly Node3D _knife, _sheathed, _rope;
            private float _heave;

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
                    m.Quad(cloth, new Vector3(-0.02f, 0.08f, -0.11f), new Vector3(0.03f, 0.08f, -0.11f), new Vector3(0.05f, -0.1f, -0.15f), new Vector3(0.0f, -0.1f, -0.14f), Vector3.Back);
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
                _knife.Visible = !hauling;
                _sheathed.Visible = hauling;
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
                    Chop(0);
                }
            }
        }
    }
}
