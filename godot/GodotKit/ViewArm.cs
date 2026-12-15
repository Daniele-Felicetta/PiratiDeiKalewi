using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>A hand shape by joint angles, in degrees: the index finger's knuckle, middle and last joints (each next
    /// finger bends a little more), how far the fingers fan out (1 = a relaxed hand), and the thumb's abduction,
    /// opposition and two bends.</summary>
    public readonly record struct HandCurl(float Knuckle, float Middle, float Last, float LastStep, float Fan,
                                           float ThumbOut, float ThumbAcross, float ThumbBend, float ThumbTip);

    /// <summary>
    /// One arm of a first-person view around a held thing. The hand's node (with its markers polso_/gomito_/spalla_ and
    /// its sleeve mesh *_manica) stays as authored. Its modelled glove gives way to the neutral one (a left hand with a
    /// marker at every joint, mirrored for the right), skinned to a palm, three bones a finger and a cuff and wrapped on
    /// the grip from its joint positions. Each frame <see cref="Solve"/> finds the elbow from the body's own shoulder
    /// (two bones), skins the sleeve along the two and turns the cuff with the forearm, so that the arm comes from the
    /// body wherever the held thing goes. Everything is worked out in the hand's own frame.
    /// </summary>
    public sealed partial class ViewArm : Node3D
    {
        public const float UpperArm = 0.30f;
        private const float ShoulderSide = 0.19f, ShoulderDown = 0.24f, ShoulderBack = 0.03f, ShoulderReach = 0.12f;
        /// <summary>Which way each elbow likes to bend, in the eye's frame (-Z forward): down, and a little out.</summary>
        public static readonly Vector3 RightElbow = new(0.58f, -0.78f, 0.20f), LeftElbow = new(-0.35f, -0.92f, 0.15f);

        private const int BoneCount = 17, CuffBone = 16;   // the palm, three a finger (the thumb last), the cuff
        private static readonly string[] FingerNames = { "indice", "medio", "anulare", "mignolo" };
        // radii of the glove at its joints (m), index to little finger, then the thumb
        private static readonly float[,] Radii =
        {
            { 0.0110f, 0.0101f, 0.0087f, 0.0074f },
            { 0.0113f, 0.0103f, 0.0089f, 0.0076f },
            { 0.0107f, 0.0098f, 0.0084f, 0.0070f },
            { 0.0095f, 0.0086f, 0.0074f, 0.0063f },
            { 0.0149f, 0.0127f, 0.0111f, 0.0092f },
        };

        private sealed class Glove
        {
            public ArrayMesh Mesh;
            public Skin Skin;
            public Vector3 Wrist, PalmPoint;
            public Basis Palm;              // +Z to the fingers, +Y out of the back of the hand
            public Vector3[][] Joints;      // five chains of four

            // for shapes given as angles, all in the palm frame: each finger's bend at rest and the axis it bends about,
            // and the thumb's axes. Their senses are tried, not assumed: bending goes into the palm
            private readonly float[] _spread = new float[4], _knuckle = new float[4], _middle = new float[4], _last = new float[4];
            private readonly Vector3[] _flex = new Vector3[4];
            private float _spreadSign = 1f, _thumbSign = 1f;
            private Vector3 _thumbRoll, _thumbBend, _thumbOut, _thumbAcross;
            private static readonly float[] Fan = { 7f, 1.5f, -5f, -12f };   // a relaxed hand, towards the thumb

            private static Quaternion Turn(float degrees, Vector3 axis) => new(axis.Normalized(), Mathf.DegToRad(degrees));
            private static float Angle(Vector3 from, Vector3 to, Vector3 axis) =>
                Mathf.RadToDeg(from.AngleTo(to)) * (axis.Dot(from.Cross(to)) < 0f ? -1f : 1f);

            public void Measure(Vector3[][] j, float thumbSign, Vector3 palmPoint)
            {
                _thumbSign = thumbSign;
                _spreadSign = (Turn(5f, Vector3.Up) * Vector3.Back).X * thumbSign > 0f ? 1f : -1f;
                for (int f = 0; f < 4; f++)
                {
                    Vector3 d0 = (j[f][1] - j[f][0]).Normalized(), d1 = (j[f][2] - j[f][1]).Normalized(), d2 = (j[f][3] - j[f][2]).Normalized();
                    var flat = new Vector3(d0.X, 0f, d0.Z).Normalized();
                    Vector3 axis = Vector3.Up.Cross(flat).Normalized();
                    if ((Turn(10f, axis) * flat).Y > 0f) axis = -axis;
                    _flex[f] = axis;
                    _spread[f] = Mathf.RadToDeg(Mathf.Atan2(flat.X * thumbSign, flat.Z));
                    _knuckle[f] = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(-d0.Y, -1f, 1f)));
                    _middle[f] = Angle(d0, d1, axis);
                    _last[f] = Angle(d1, d2, axis);
                }
                Vector3 t0 = (j[4][1] - j[4][0]).Normalized(), t1 = (j[4][2] - j[4][1]).Normalized();
                _thumbRoll = t0;
                Vector3 inwards = palmPoint - new Vector3(0f, 0.02f, 0f) - j[4][1];
                inwards = (inwards - t1 * inwards.Dot(t1)).Normalized();
                _thumbBend = t1.Cross(inwards).Normalized();
                if ((Turn(10f, _thumbBend) * t1).Dot(inwards) < 0f) _thumbBend = -_thumbBend;
                _thumbOut = t0.Cross(Vector3.Down).Normalized();
                if ((Turn(10f, _thumbOut) * t0).Y > t0.Y) _thumbOut = -_thumbOut;
                _thumbAcross = Vector3.Up;
                if ((Turn(10f, _thumbAcross) * t0).X * thumbSign > t0.X * thumbSign) _thumbAcross = -_thumbAcross;
            }

            // the three turns of a finger's bones from rest, in the palm frame
            public Quaternion[] Curl(int f, HandCurl c)
            {
                var q = new Quaternion[3];
                if (f == 4)
                {
                    q[0] = Turn(c.ThumbAcross, _thumbAcross) * Turn(c.ThumbOut, _thumbOut) * Turn(0.45f * c.ThumbAcross * _thumbSign, _thumbRoll);
                    q[1] = q[0] * Turn(c.ThumbBend, _thumbBend);
                    q[2] = q[1] * Turn(c.ThumbTip, _thumbBend);
                    return q;
                }
                float knuckle = c.Knuckle + f * 2.5f;
                // fingers closed into a fist no longer fan out
                float spread = Mathf.Lerp(Fan[f] * c.Fan, _spread[f] * 0.2f, Mathf.Clamp((knuckle - 45f) / 40f, 0f, 1f) * 0.6f);
                q[0] = Turn((spread - _spread[f]) * _spreadSign, Vector3.Up) * Turn(knuckle - _knuckle[f], _flex[f]);
                q[1] = q[0] * Turn(c.Middle + f * 2f - _middle[f], _flex[f]);
                q[2] = q[1] * Turn(c.Last + f * c.LastStep - _last[f], _flex[f]);
                return q;
            }
        }

        private static readonly Dictionary<(string, bool), Glove> Gloves = new();
        private static readonly Dictionary<(ulong, Vector3), (ArrayMesh mesh, Skin skin)> Sleeves = new();

        private bool _right;
        private float _trigger01;
        private Vector3 _bindWrist, _elbow, _shoulder;   // as authored
        private Vector3 _wrist;                          // where the wrist is now (as authored, or moved by Cradle)
        private float _fore, _upperScale = 1f;
        private Glove _glove;
        private Basis _wrap = Basis.Identity;        // from the neutral palm to the palm on the grip
        private Transform3D[] _grip, _trigger;
        private Skeleton3D _fingers, _arm;

        /// <summary>The index finger from the grip (0, along the frame) to the trigger (1).</summary>
        public float Trigger
        {
            set
            {
                float to = Mathf.Clamp(value, 0f, 1f);
                if (_fingers == null || Mathf.Abs(to - _trigger01) < 0.004f) return;
                _trigger01 = to;
                for (int i = 1; i <= 3; i++) Place(_fingers, i, _grip[i].InterpolateWith(_trigger[i], to));
            }
        }

        /// <summary>Dresses a hand with a posed glove and a sleeve that can bend. Null (and the model left as it is) when
        /// the hand has no markers, the grip data is not of this model or the neutral glove cannot be read.</summary>
        public static ViewArm Dress(Node3D hand, HandGripPose grip, bool right, string neutralGlovePath)
        {
            if (hand == null || grip == null || grip.Fingers.Length < 16 || grip.Thumb.Length < 4) return null;
            string s = right ? "d" : "s";
            if (hand.FindChild("polso_" + s, false, false) is not Node3D wrist
                || hand.FindChild("gomito_" + s, false, false) is not Node3D elbow
                || hand.FindChild("spalla_" + s, false, false) is not Node3D shoulder) return null;
            if (wrist.Position.DistanceTo(grip.Wrist) > 0.01f) return null;   // another version of the model
            Glove glove = GloveOf(neutralGlovePath, right);
            if (glove == null) return null;

            var arm = new ViewArm
            {
                Name = "ViewArm", _right = right, _glove = glove,
                _bindWrist = wrist.Position, _wrist = wrist.Position, _elbow = elbow.Position, _shoulder = shoulder.Position
            };
            arm._fore = arm._wrist.DistanceTo(arm._elbow);
            if (arm._fore < 0.05f || arm._elbow.DistanceTo(arm._shoulder) < 0.05f) { arm.Free(); return null; }
            arm._upperScale = UpperArm / arm._elbow.DistanceTo(arm._shoulder);

            MeshInstance3D sleeve = null;
            foreach (Node n in hand.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mi = (MeshInstance3D)n;
                string name = mi.Name.ToString();
                if (name.EndsWith("_manica", StringComparison.Ordinal) && mi.GetParent() == hand) sleeve = mi;
                else if (name.Contains("_guanto") || name.Contains("_rinforzo") || name.Contains("_indice")) mi.Visible = false;
            }

            arm._grip = arm.Wrapped(grip, trigger: false);
            arm._trigger = arm.Wrapped(grip, trigger: true);
            arm._fingers = Skeleton(BoneCount);
            for (int i = 0; i < CuffBone; i++) Place(arm._fingers, i, arm._grip[i]);
            arm.TurnCuff(arm._elbow);
            arm.AddChild(arm._fingers);
            arm._fingers.AddChild(Skinned("Glove", glove.Mesh, glove.Skin, null));

            if (sleeve?.Mesh != null)
            {
                (ArrayMesh mesh, Skin skin) = SkinSleeve(sleeve, sleeve.Transform, arm._bindWrist, arm._elbow, arm._shoulder);
                arm._arm = Skeleton(2);
                arm.PoseSleeve(arm._shoulder, arm._elbow);
                arm.AddChild(arm._arm);
                arm._arm.AddChild(Skinned("Sleeve", mesh, skin, sleeve.GetActiveMaterial(0)));
                sleeve.Visible = false;
            }
            hand.AddChild(arm);
            return arm;
        }

        /// <summary>The hand leaves its grip and lies under a thing instead: the middle of its palm on
        /// <paramref name="at"/>, its fingers along <paramref name="fingers"/>, the back of the hand towards
        /// <paramref name="back"/> (all in the frame of <paramref name="frame"/>), curled by <paramref name="curl"/>.</summary>
        public void Cradle(Node3D frame, Vector3 at, Vector3 fingers, Vector3 back, HandCurl curl)
        {
            if (_fingers == null || frame == null || !IsInsideTree()) return;
            Transform3D into = GlobalTransform.AffineInverse() * frame.GlobalTransform;
            Basis palm = FrameOf(into.Basis * fingers, into.Basis * back);
            Basis toPalm = _glove.Palm.Transposed();
            Vector3 hollow = toPalm * (_glove.PalmPoint - _glove.Wrist) - new Vector3(0f, 0.012f, 0f);
            _wrist = into * at - palm * hollow;
            _wrap = palm * toPalm;
            var pose = new Transform3D[BoneCount];
            pose[0] = new Transform3D(_wrap, _wrist - _wrap * _glove.Wrist);
            for (int f = 0; f < 5; f++)
            {
                Vector3[] rest = _glove.Joints[f];
                Quaternion[] turns = _glove.Curl(f, curl);
                Vector3 joint = pose[0] * rest[0];
                for (int i = 0; i < 3; i++)
                {
                    Basis turned = palm * new Basis(turns[i]) * toPalm;
                    pose[1 + f * 3 + i] = new Transform3D(turned, joint - turned * rest[i]);
                    joint += turned * (rest[i + 1] - rest[i]);
                }
            }
            _grip = _trigger = pose;
            for (int i = 0; i < CuffBone; i++) Place(_fingers, i, pose[i]);
            Vector3 along = (_elbow - _bindWrist).Normalized();
            TurnCuff(_wrist + along * _fore);
            PoseSleeve(_shoulder + _wrist - _bindWrist, _wrist + along * _fore);
        }

        /// <summary>The arm as seen from this eye: the shoulder of a body turned by <paramref name="stanceDegrees"/> (the
        /// left one forward) and moved by <paramref name="shift"/> (breath, stride), the elbow towards
        /// <paramref name="pole"/> (eye frame).</summary>
        public void Solve(Node3D eye, float stanceDegrees, Vector3 pole, Vector3 shift = default)
        {
            if (eye == null || !IsInsideTree() || !IsVisibleInTree()) return;
            Transform3D fromEye = GlobalTransform.AffineInverse() * eye.GlobalTransform;
            float side = _right ? 1f : -1f, turn = Mathf.DegToRad(stanceDegrees);
            Vector3 shoulder = fromEye * (shift + new Vector3(side * ShoulderSide * Mathf.Cos(turn), -ShoulderDown,
                                                              ShoulderBack + side * ShoulderSide * Mathf.Sin(turn)));
            Vector3 elbow = Elbow(ref shoulder, _wrist, (fromEye.Basis * pole).Normalized(), UpperArm, _fore);
            TurnCuff(elbow);
            PoseSleeve(shoulder, elbow);
        }

        internal static Vector3 Elbow(ref Vector3 shoulder, Vector3 wrist, Vector3 pole, float upper, float fore)
        {
            Vector3 to = wrist - shoulder;
            float d = to.Length();
            if (d < 1e-5f) return shoulder + pole * upper;
            Vector3 dir = to / d;
            float reach = (upper + fore) * 0.985f;
            if (d > reach)   // the shoulder blade slides forward a little
            {
                shoulder += dir * Mathf.Min(d - reach, ShoulderReach);
                d = shoulder.DistanceTo(wrist);
            }
            float Chord(float degrees) => Mathf.Sqrt(upper * upper + fore * fore - 2f * upper * fore * Mathf.Cos(Mathf.DegToRad(degrees)));
            float held = Mathf.Clamp(d, Chord(28f), Chord(176f));   // what an elbow can do; past it the shoulder moves
            if (!Mathf.IsEqualApprox(held, d)) shoulder = wrist - dir * held;
            float along = (upper * upper - fore * fore + held * held) / (2f * held);
            float height = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            Vector3 bend = pole - dir * pole.Dot(dir);
            bend = bend.LengthSquared() > 1e-8f ? bend.Normalized() : dir.Cross(Vector3.Right).Normalized();
            return shoulder + dir * along + bend * height;
        }

        private void TurnCuff(Vector3 elbow)
        {
            Vector3 back = (_wrap * -_glove.Palm.Z).Normalized(), to = (elbow - _wrist).Normalized();
            Basis turned = new Basis(new Quaternion(back, to)) * _wrap;
            Place(_fingers, CuffBone, new Transform3D(turned, _wrist - turned * _glove.Wrist));
        }

        private void PoseSleeve(Vector3 shoulder, Vector3 elbow)
        {
            if (_arm != null) PoseSleeve(_arm, shoulder, elbow, _wrist, _upperScale);
        }

        internal static void PoseSleeve(Skeleton3D arm, Vector3 shoulder, Vector3 elbow, Vector3 wrist, float upperScale)
        {
            Vector3 plane = (elbow - shoulder).Cross(wrist - elbow);
            Place(arm, 0, new Transform3D(FrameOf(wrist - elbow, plane), wrist));
            Place(arm, 1, new Transform3D(FrameOf(elbow - shoulder, plane) * Basis.FromScale(new Vector3(1f, 1f, upperScale)), elbow));
        }

        // ------------------------------------------------------------------ the glove on the grip

        // each finger bone turns the shortest way from where its parent leaves it to the grip's own segment
        private Transform3D[] Wrapped(HandGripPose g, bool trigger)
        {
            var pose = new Transform3D[BoneCount];
            Vector3 Joint(int f, int i)
            {
                if (f == 4) return g.Thumb[i];
                if (trigger && f == 0 && i > 0 && g.Trigger.Length >= 3) return g.Trigger[i - 1];
                return g.Fingers[f * 4 + i];
            }
            _wrap = FrameOf(Joint(1, 0) - g.Wrist, g.Back - g.Palm) * _glove.Palm.Transposed();
            pose[0] = new Transform3D(_wrap, g.Wrist - _wrap * _glove.Wrist);
            for (int f = 0; f < 5; f++)
            {
                Basis turned = _wrap;
                Vector3[] rest = _glove.Joints[f];
                Vector3 joint = pose[0] * rest[0];
                for (int i = 0; i < 3; i++)
                {
                    Vector3 bone = rest[i + 1] - rest[i], aim = Joint(f, i + 1) - Joint(f, i);
                    turned = new Basis(new Quaternion((turned * bone).Normalized(), aim.Normalized())) * turned;
                    pose[1 + f * 3 + i] = new Transform3D(turned, joint - turned * rest[i]);
                    joint += turned * bone;
                }
            }
            pose[CuffBone] = pose[0];
            return pose;
        }

        private static Glove GloveOf(string path, bool right)
        {
            if (Gloves.TryGetValue((path, right), out Glove cached)) return cached;
            Node3D model = AssetLoader.InstantiateOrFallback(path, () => null);
            Glove made = model == null ? null : BuildGlove(model, right);
            model?.Free();
            Gloves[(path, right)] = made;
            return made;
        }

        // the mirror image across the fingers and the back of the hand turns the thumb to the other side
        private static Glove BuildGlove(Node3D model, bool right)
        {
            if (model.FindChild("L_polso", true, false) is not Node3D wrist || wrist.GetParent() is not Node3D author) return null;
            var flip = new Vector3(1f, right ? -1f : 1f, 1f);
            Vector3? Mark(string name) => author.FindChild(name, false, false) is Node3D n ? n.Position * flip : null;
            var glove = new Glove { Wrist = wrist.Position * flip, Joints = new Vector3[5][] };
            for (int f = 0; f < 5; f++)
            {
                glove.Joints[f] = new Vector3[4];
                for (int i = 0; i < 4; i++)
                {
                    Vector3? at = Mark(f < 4 ? $"L_{FingerNames[f]}_{i + 1}" : $"L_pollice_{i}");
                    if (at == null) return null;
                    glove.Joints[f][i] = at.Value;
                }
            }
            Vector3? palm = Mark("L_palmo"), back = Mark("L_dorso");
            if (palm == null || back == null) return null;
            glove.PalmPoint = palm.Value;
            glove.Palm = FrameOf(glove.Joints[1][0] - glove.Wrist, back.Value - palm.Value);

            Basis toPalm = glove.Palm.Transposed();
            var joints = new Vector3[5][];
            for (int f = 0; f < 5; f++)
            {
                joints[f] = new Vector3[4];
                for (int i = 0; i < 4; i++) joints[f][i] = toPalm * (glove.Joints[f][i] - glove.Wrist);
            }
            float thumbSign = joints[4][3].X >= 0f ? 1f : -1f;
            glove.Measure(joints, thumbSign, toPalm * (glove.PalmPoint - glove.Wrist));

            glove.Mesh = new ArrayMesh();
            foreach (Node n in author.FindChildren("*", "MeshInstance3D", false, false))
            {
                var part = (MeshInstance3D)n;
                bool guard = part.Name.ToString().Contains("rinforzo");
                for (int surface = 0; part.Mesh != null && surface < part.Mesh.GetSurfaceCount(); surface++)
                {
                    Surface data = Surface.Read(part.Mesh, surface, part.Transform);
                    if (right) data.Mirror();
                    var bones = new int[data.Vertices.Length * 4];
                    var weights = new float[data.Vertices.Length * 4];
                    for (int v = 0; v < data.Vertices.Length; v++)
                        Weigh(toPalm * (data.Vertices[v] - glove.Wrist), joints, thumbSign, guard, bones, weights, v * 4);
                    data.AddTo(glove.Mesh, bones, weights, part.GetActiveMaterial(surface));
                }
            }
            if (glove.Mesh.GetSurfaceCount() == 0) return null;
            glove.Skin = new Skin();
            for (int i = 0; i < BoneCount; i++) glove.Skin.AddBind(i, Transform3D.Identity);
            return glove;
        }

        // a vertex goes with the nearest part (the palm or a finger), blending between neighbours, and along a finger
        // with its phalanges around the joints; behind the wrist the palm's share passes to the cuff
        private static void Weigh(Vector3 p, Vector3[][] j, float thumbSign, bool guard, int[] bones, float[] weights, int at)
        {
            Span<float> w = stackalloc float[BoneCount];
            w.Clear();
            float zMax = Mathf.Max(j[0][0].Z, j[1][0].Z) - 0.004f;
            var centre = new Vector3(0.002f * thumbSign, -0.002f, (zMax - 0.075f) * 0.5f);
            var half = new Vector3(0.040f, 0.012f, (zMax + 0.075f) * 0.5f);
            Vector3 q = (p - centre).Abs() - half;
            float palm = q.Max(Vector3.Zero).Length() + Mathf.Min(Mathf.Max(q.X, Mathf.Max(q.Y, q.Z)), 0f) - 0.008f;

            int first = -1, second = -1;
            float d1 = float.MaxValue, d2 = float.MaxValue;
            Span<int> nearest = stackalloc int[5];
            Span<float> along = stackalloc float[5];
            for (int f = 0; !guard && f < 5; f++)
            {
                float best = float.MaxValue;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 a = j[f][i], ab = j[f][i + 1] - a;
                    float t = Mathf.Clamp((p - a).Dot(ab) / Mathf.Max(1e-10f, ab.LengthSquared()), 0f, 1f);
                    float d = p.DistanceTo(a + ab * t) - Mathf.Lerp(Radii[f, i], Radii[f, i + 1], t);
                    if (d < best) { best = d; nearest[f] = i; along[f] = t; }
                }
                if (best < d1) { d2 = d1; second = first; d1 = best; first = f; }
                else if (best < d2) { d2 = best; second = f; }
            }

            float onPalm = 1f, one = 0f, two = 0f;
            if (first >= 0 && d1 <= palm + 0.003f)
            {
                const float Tau = 0.0022f;
                float e2 = second >= 0 ? Mathf.Exp(-(d2 - d1) / Tau) : 0f, ep = Mathf.Exp(-(palm - d1) / Tau) * 0.6f;
                float sum = 1f + e2 + ep;
                one = 1f / sum;
                two = e2 / sum;
                onPalm = ep / sum;
            }
            for (int k = 0; k < 2; k++)
            {
                int f = k == 0 ? first : second;
                float share = k == 0 ? one : two;
                if (f < 0 || share <= 0f) continue;
                Vector3 a0 = j[f][0], a1 = j[f][1];
                float s = (p - a0).Dot((a1 - a0) / Mathf.Max(1e-6f, a0.DistanceTo(a1)));
                float toFinger = Smooth(-0.55f * Radii[f, 0], 0.45f * Radii[f, 0], s);
                w[0] += share * (1f - toFinger);
                float rest = share * toFinger;
                int i = nearest[f], bone = 1 + f * 3 + i;
                float length = j[f][i].DistanceTo(j[f][i + 1]), inside = along[f] * length;
                float prev = i > 0 ? 0.5f * (1f - Smooth(0f, 0.75f * Radii[f, i], inside)) : 0f;
                float next = i < 2 ? 0.5f * Smooth(length - 0.75f * Radii[f, i + 1], length, inside) : 0f;
                w[bone] += rest * (1f - prev - next);
                if (prev > 0f) w[bone - 1] += rest * prev;
                if (next > 0f) w[bone + 1] += rest * next;
            }
            w[0] += onPalm;
            float cuff = 1f - Smooth(-0.020f, 0.008f, p.Z);
            if (cuff > 1e-4f)
            {
                w[CuffBone] += w[0] * cuff;
                w[0] *= 1f - cuff;
            }

            float total = 0f;
            for (int k = 0; k < 4; k++)
            {
                int best = 0;
                for (int b = 1; b < BoneCount; b++) if (w[b] > w[best]) best = b;
                bones[at + k] = best;
                weights[at + k] = w[best];
                total += w[best];
                w[best] = -1f;
                if (weights[at + k] < 0f) weights[at + k] = 0f;
            }
            if (total <= 1e-6f) { bones[at] = 0; weights[at] = 1f; return; }
            for (int k = 0; k < 4; k++) weights[at + k] /= total;
        }

        // ------------------------------------------------------------------ the sleeve

        // two bones, each in the frame of its own segment as authored; shared by every hand of the same model. The sleeve's
        // mesh is taken into the markers' frame by `into`
        internal static (ArrayMesh, Skin) SkinSleeve(MeshInstance3D sleeve, Transform3D into, Vector3 wrist, Vector3 elbow, Vector3 shoulder)
        {
            var key = (sleeve.Mesh.GetInstanceId(), wrist);
            if (Sleeves.TryGetValue(key, out var made)) return made;
            var mesh = new ArrayMesh();
            float fore = wrist.DistanceTo(elbow), upper = elbow.DistanceTo(shoulder);
            for (int surface = 0; surface < sleeve.Mesh.GetSurfaceCount(); surface++)
            {
                Surface data = Surface.Read(sleeve.Mesh, surface, into);
                var bones = new int[data.Vertices.Length * 4];
                var weights = new float[data.Vertices.Length * 4];
                for (int v = 0; v < data.Vertices.Length; v++)
                {
                    Vector3 p = data.Vertices[v];
                    float t1 = Mathf.Clamp((p - wrist).Dot(elbow - wrist) / (fore * fore), 0f, 1f);
                    float t2 = Mathf.Clamp((p - elbow).Dot(shoulder - elbow) / (upper * upper), 0f, 1f);
                    float along = p.DistanceSquaredTo(wrist.Lerp(elbow, t1)) <= p.DistanceSquaredTo(elbow.Lerp(shoulder, t2))
                        ? t1 * fore : fore + t2 * upper;
                    float high = Smooth(fore - 0.055f, fore + 0.055f, along);
                    bones[v * 4 + 1] = 1;
                    weights[v * 4] = 1f - high;
                    weights[v * 4 + 1] = high;
                }
                data.AddTo(mesh, bones, weights, sleeve.GetActiveMaterial(surface));
            }
            Vector3 plane = (elbow - shoulder).Cross(wrist - elbow);
            var skin = new Skin();
            skin.AddBind(0, new Transform3D(FrameOf(wrist - elbow, plane), wrist).AffineInverse());
            skin.AddBind(1, new Transform3D(FrameOf(elbow - shoulder, plane), elbow).AffineInverse());
            return Sleeves[key] = (mesh, skin);
        }

        // ------------------------------------------------------------------ small things

        private sealed class Surface
        {
            public Vector3[] Vertices, Normals;
            public float[] Tangents;
            public Vector2[] Uv;
            public int[] Indices;

            public static Surface Read(Mesh mesh, int surface, Transform3D into)
            {
                Godot.Collections.Array a = mesh.SurfaceGetArrays(surface);
                var s = new Surface
                {
                    Vertices = a[(int)Mesh.ArrayType.Vertex].AsVector3Array(),
                    Normals = a[(int)Mesh.ArrayType.Normal].AsVector3Array(),
                    Tangents = a[(int)Mesh.ArrayType.Tangent].AsFloat32Array(),
                    Uv = a[(int)Mesh.ArrayType.TexUV].AsVector2Array(),
                    Indices = a[(int)Mesh.ArrayType.Index].AsInt32Array()
                };
                Basis turn = into.Basis.Orthonormalized();
                for (int i = 0; i < s.Vertices.Length; i++) s.Vertices[i] = into * s.Vertices[i];
                for (int i = 0; i < s.Normals.Length; i++) s.Normals[i] = turn * s.Normals[i];
                for (int i = 0; i + 3 < s.Tangents.Length; i += 4)
                {
                    Vector3 t = turn * new Vector3(s.Tangents[i], s.Tangents[i + 1], s.Tangents[i + 2]);
                    s.Tangents[i] = t.X;
                    s.Tangents[i + 1] = t.Y;
                    s.Tangents[i + 2] = t.Z;
                }
                if (s.Indices.Length == 0)
                {
                    s.Indices = new int[s.Vertices.Length];
                    for (int i = 0; i < s.Indices.Length; i++) s.Indices[i] = i;
                }
                return s;
            }

            // across the XZ plane
            public void Mirror()
            {
                for (int i = 0; i < Vertices.Length; i++) Vertices[i].Y = -Vertices[i].Y;
                for (int i = 0; i < Normals.Length; i++) Normals[i].Y = -Normals[i].Y;
                for (int i = 0; i + 3 < Tangents.Length; i += 4)
                {
                    Tangents[i + 1] = -Tangents[i + 1];
                    Tangents[i + 3] = -Tangents[i + 3];
                }
                for (int i = 0; i + 2 < Indices.Length; i += 3) (Indices[i + 1], Indices[i + 2]) = (Indices[i + 2], Indices[i + 1]);
            }

            public void AddTo(ArrayMesh mesh, int[] bones, float[] weights, Material material)
            {
                var a = new Godot.Collections.Array();
                a.Resize((int)Mesh.ArrayType.Max);
                a[(int)Mesh.ArrayType.Vertex] = Vertices;
                if (Normals.Length == Vertices.Length) a[(int)Mesh.ArrayType.Normal] = Normals;
                if (Tangents.Length == Vertices.Length * 4) a[(int)Mesh.ArrayType.Tangent] = Tangents;
                if (Uv.Length == Vertices.Length) a[(int)Mesh.ArrayType.TexUV] = Uv;
                a[(int)Mesh.ArrayType.Bones] = bones;
                a[(int)Mesh.ArrayType.Weights] = weights;
                a[(int)Mesh.ArrayType.Index] = Indices;
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
                if (material != null) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            }
        }

        internal static Skeleton3D Skeleton(int bones)
        {
            var skeleton = new Skeleton3D { Name = "Bones" };
            for (int i = 0; i < bones; i++) skeleton.AddBone("b" + i);
            return skeleton;
        }

        internal static MeshInstance3D Skinned(string name, ArrayMesh mesh, Skin skin, Material material) => new()
        {
            Name = name, Mesh = mesh, Skin = skin, Skeleton = new NodePath(".."), MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 2f   // the bones carry it well outside the box of the mesh at rest
        };

        private static void Place(Skeleton3D skeleton, int bone, Transform3D at)
        {
            skeleton.SetBonePosePosition(bone, at.Origin);
            skeleton.SetBonePoseRotation(bone, at.Basis.GetRotationQuaternion());
            skeleton.SetBonePoseScale(bone, at.Basis.Scale);
        }

        private static Basis FrameOf(Vector3 along, Vector3 up)
        {
            Vector3 z = along.Normalized();
            Vector3 y = up - z * up.Dot(z);
            if (y.LengthSquared() < 1e-10f) y = z.Cross(Mathf.Abs(z.X) < 0.9f ? Vector3.Right : Vector3.Up);
            y = y.Normalized();
            return new Basis(y.Cross(z), y, z);
        }

        private static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp((x - from) / (to - from), 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}
