using Godot;

namespace GodotKit
{
    /// <summary>
    /// Procedural pose for the 52-bone people (gunmen, haulers, survivors), which ship with no animation clips:
    /// walking or sitting legs, and arms that hang, pull a rope or hold a weapon ready or aimed.
    /// The models face +Z, with their right side towards -X.
    /// </summary>
    public sealed class HumanPose
    {
        private readonly Node3D _model;
        private readonly Skeleton3D _skeleton;
        private readonly Transform3D _toSkeleton;
        private readonly int _upperL, _lowerL, _handL, _upperR, _lowerR, _handR, _thighL, _shinL, _thighR, _shinR;
        private Node3D _weapon;
        private Vector3 _wristR, _wristL, _muzzle;
        private bool _short;
        private float _phase, _aim, _strideBlend, _recoil;

        /// <summary>The hands hold a rope over the chest instead of hanging.</summary>
        public bool Hauling { get; set; }
        /// <summary>The arms open wide, as in a wingsuit (0..1); the weapon is put away meanwhile.</summary>
        public float Spread { get; set; }
        /// <summary>Swimming: the phase of the stroke (0..1), the arms turning one after the other and the legs kicking; below
        /// zero, not swimming. The weapon is put away meanwhile.</summary>
        public float SwimPhase { get; set; } = -1f;

        public static HumanPose For(Node3D model)
        {
            return model?.FindChild("Skeleton3D", true, false) is Skeleton3D skeleton && skeleton.FindBone("UpperArm_R") >= 0
                ? new HumanPose(model, skeleton)
                : null;
        }

        private HumanPose(Node3D model, Skeleton3D skeleton)
        {
            _model = model;
            _skeleton = skeleton;
            _toSkeleton = Relative(model, skeleton).AffineInverse();
            _upperL = skeleton.FindBone("UpperArm_L"); _lowerL = skeleton.FindBone("LowerArm_L"); _handL = skeleton.FindBone("Hand_L");
            _upperR = skeleton.FindBone("UpperArm_R"); _lowerR = skeleton.FindBone("LowerArm_R"); _handR = skeleton.FindBone("Hand_R");
            _thighL = skeleton.FindBone("Thigh_L"); _shinL = skeleton.FindBone("Shin_L");
            _thighR = skeleton.FindBone("Thigh_R"); _shinR = skeleton.FindBone("Shin_R");
        }

        /// <summary>Applies a brief weapon recoil kick when firing.</summary>
        public void KickRecoil() => _recoil = 1f;

        /// <summary>World position of the muzzle, or null with empty hands.</summary>
        public Vector3? Muzzle => _weapon != null && _weapon.IsInsideTree() ? _weapon.ToGlobal(_muzzle) : null;

        public void Carry(string weaponId)
        {
            _weapon?.QueueFree();
            _weapon = null;
            if (string.IsNullOrEmpty(weaponId)) return;
            Node3D gun = AssetLoader.InstantiateOrFallback($"res://assets/Models/Armi/{weaponId}.fbx", () => null);
            if (gun == null) return;
            // the first-person hands of the same weapon mark where the wrists go
            Node3D hands = AssetLoader.InstantiateOrFallback($"res://assets/Models/Mani/armi/{weaponId}.fbx", () => null);
            _wristR = Marker(hands, "polso_d", new Vector3(0.037f, -0.048f, -0.011f));
            _wristL = Marker(hands, "polso_s", new Vector3(-0.06f, -0.06f, -0.25f));
            hands?.Free();
            _muzzle = Marker(gun, "muzzle", new Vector3(0f, 0f, -0.5f));
            _short = _muzzle.Z > -0.3f;
            _weapon = gun;
            _model.AddChild(gun);
        }

        public void Step(float speed, bool aiming, float dt, float sit = 0f)
        {
            float targetWalk = Mathf.Clamp(speed / 2.2f, 0f, 1f);
            _strideBlend = Mathf.Lerp(_strideBlend, targetWalk, 1f - Mathf.Exp(-10f * dt));
            float walk = _strideBlend;
            if (speed > 0.15f) _phase = Mathf.PosMod(_phase + dt * speed * 4f, Mathf.Tau);
            _aim = Mathf.MoveToward(_aim, aiming ? 1f : 0f, dt * 6.5f);
            if (_recoil > 0f) _recoil = Mathf.MoveToward(_recoil, 0f, dt * 7.5f);

            bool swimming = SwimPhase >= 0f, gliding = Spread > 0.01f;
            if (_weapon != null) _weapon.Visible = !swimming && !gliding;
            if (swimming)
            {
                // a flutter kick, and the arms over in turn: up past the head, down under the chest, back past the hip and
                // over the back (the body itself is laid forward by whoever shows it)
                float kick = Mathf.Sin(SwimPhase * Mathf.Tau * 3f) * 0.24f;
                Turn(_thighL, kick);
                Turn(_shinL, 0.25f + 0.12f * Mathf.Sin(SwimPhase * Mathf.Tau * 3f + 1.2f));
                Turn(_thighR, -kick);
                Turn(_shinR, 0.25f - 0.12f * Mathf.Sin(SwimPhase * Mathf.Tau * 3f + 1.2f));
                for (int arm = 0; arm < 2; arm++)
                {
                    float side = arm == 0 ? 1f : -1f;   // the left is +X
                    float a = (SwimPhase + arm * 0.5f) * Mathf.Tau;
                    var wrist = new Vector3(side * 0.21f, 1.40f + 0.55f * Mathf.Cos(a), 0.06f + 0.48f * Mathf.Sin(a));
                    if (arm == 0) Reach(_upperL, _lowerL, _handL, wrist, new Vector3(1f, 0.2f, -0.6f));
                    else Reach(_upperR, _lowerR, _handR, wrist, new Vector3(-1f, 0.2f, -0.6f));
                }
                return;
            }

            float swing = Mathf.Sin(_phase) * 0.5f * walk * (1f - Spread);
            float stretched = 0.12f * Spread;   // a glider's legs trail a little behind
            Turn(_thighL, -swing - 1.5f * sit + stretched);   // a negative turn brings the thigh forward (sitting)
            Turn(_shinL, Mathf.Max(0f, Mathf.Cos(_phase)) * 0.85f * walk * (1f - Spread) + 1.5f * sit);
            Turn(_thighR, swing - 1.5f * sit + stretched);
            Turn(_shinR, Mathf.Max(0f, -Mathf.Cos(_phase)) * 0.85f * walk * (1f - Spread) + 1.5f * sit);

            Vector3 right, left;
            if (gliding)
            {
                // arms out to the sides, a little back and down: the cloth stretched between them and the legs
                right = new Vector3(-0.23f, 0.88f, 0.03f).Lerp(new Vector3(-0.78f, 1.30f, -0.12f), Spread);
                left = new Vector3(0.23f, 0.88f, 0.03f).Lerp(new Vector3(0.78f, 1.30f, -0.12f), Spread);
            }
            else if (_weapon != null)
            {
                Transform3D ready = _short
                    ? Stance(new Vector3(-0.14f, 1.08f, 0.26f), new Vector3(0f, -0.55f, 0.83f))
                    : Stance(new Vector3(-0.10f, 1.20f, 0.12f), new Vector3(0.38f, -0.28f, 0.88f));
                Transform3D aimed = _short
                    ? Stance(new Vector3(0f, 1.58f, 0.44f), Vector3.Back)
                    : Stance(new Vector3(-0.07f, 1.49f, 0.12f), Vector3.Back);
                Transform3D weaponXf = ready.InterpolateWith(aimed, _aim * _aim * (3f - 2f * _aim));
                if (_recoil > 0.001f)
                {
                    float rk = _recoil * _recoil;
                    weaponXf.Origin += new Vector3(0f, 0.025f * rk, -0.055f * rk);
                    weaponXf.Basis = weaponXf.Basis * new Basis(Vector3.Right, 0.16f * rk);
                }
                _weapon.Transform = weaponXf;
                right = _weapon.Transform * _wristR;
                left = _weapon.Transform * _wristL;
            }
            else if (Hauling && sit < 0.5f)
            {
                right = new Vector3(-0.13f, 1.30f, 0.17f);
                left = new Vector3(-0.02f, 1.14f, 0.23f);
            }
            else
            {
                right = new Vector3(-0.23f, 0.88f, 0.03f - swing * 0.25f).Lerp(new Vector3(-0.16f, 0.98f, 0.30f), sit);
                left = new Vector3(0.23f, 0.88f, 0.03f + swing * 0.25f).Lerp(new Vector3(0.16f, 0.98f, 0.30f), sit);
            }
            Reach(_upperR, _lowerR, _handR, right, new Vector3(-0.6f, -1f, -0.35f));
            Reach(_upperL, _lowerL, _handL, left, new Vector3(0.6f, -1f, -0.35f));
        }

        /// <summary>A weapon's place in the model: its muzzle axis (-Z) along 'forward'.</summary>
        private static Transform3D Stance(Vector3 at, Vector3 forward) => new(Basis.LookingAt(forward.Normalized(), Vector3.Up), at);

        /// <summary>Swings a leg bone about the body's side axis, on top of its parent's pose.</summary>
        private void Turn(int bone, float angle)
        {
            if (bone < 0) return;
            Basis parent = ParentBasis(bone);
            Basis rest = parent * _skeleton.GetBoneRest(bone).Basis.Orthonormalized();
            Vector3 side = (_toSkeleton.Basis * Vector3.Right).Normalized();
            _skeleton.SetBonePoseRotation(bone, (parent.Inverse() * new Basis(side, angle) * rest).GetRotationQuaternion());
        }

        /// <summary>Two-bone reach: puts the wrist on 'target' with the elbow towards 'pole' (model space).</summary>
        private void Reach(int upper, int lower, int hand, Vector3 target, Vector3 pole)
        {
            if (upper < 0 || lower < 0 || hand < 0) return;
            int clavicle = _skeleton.GetBoneParent(upper);
            Vector3 shoulder = (_skeleton.GetBoneGlobalPose(clavicle) * _skeleton.GetBoneRest(upper)).Origin;
            float a = _skeleton.GetBoneRest(lower).Origin.Length();
            float b = _skeleton.GetBoneRest(hand).Origin.Length();
            Vector3 to = _toSkeleton * target - shoulder;
            float reach = Mathf.Clamp(to.Length(), Mathf.Abs(a - b) + 0.01f, a + b - 0.01f);
            Vector3 along = to.Normalized();
            Vector3 bend = _toSkeleton.Basis * pole;
            bend = (bend - along * bend.Dot(along)).Normalized();
            float angle = Mathf.Acos(Mathf.Clamp((a * a + reach * reach - b * b) / (2f * a * reach), -1f, 1f));
            Vector3 elbow = shoulder + (along * Mathf.Cos(angle) + bend * Mathf.Sin(angle)) * a;
            Point(upper, lower, elbow - shoulder);
            Point(lower, hand, shoulder + along * reach - elbow);
        }

        /// <summary>Turns a bone from its rest so that its child lies along 'direction' (skeleton space).</summary>
        private void Point(int bone, int child, Vector3 direction)
        {
            Basis parent = ParentBasis(bone);
            Basis rest = parent * _skeleton.GetBoneRest(bone).Basis.Orthonormalized();
            Vector3 from = (rest * _skeleton.GetBoneRest(child).Origin).Normalized();
            Basis turned = new Basis(new Quaternion(from, direction.Normalized())) * rest;
            _skeleton.SetBonePoseRotation(bone, (parent.Inverse() * turned).GetRotationQuaternion());
        }

        private Basis ParentBasis(int bone)
        {
            int parent = _skeleton.GetBoneParent(bone);
            return parent >= 0 ? _skeleton.GetBoneGlobalPose(parent).Basis.Orthonormalized() : Basis.Identity;
        }

        private static Vector3 Marker(Node3D root, string name, Vector3 fallback) =>
            root?.FindChild(name, true, false) is Node3D found ? Relative(root, found).Origin : fallback;

        /// <summary>The transform of 'node' as seen from 'root', also outside the tree.</summary>
        private static Transform3D Relative(Node3D root, Node3D node)
        {
            Transform3D t = Transform3D.Identity;
            for (Node at = node; at != null && at != root; at = at.GetParent())
                if (at is Node3D spatial) t = spatial.Transform * t;
            return t;
        }
    }
}
