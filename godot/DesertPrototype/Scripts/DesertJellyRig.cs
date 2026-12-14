using System;
using System.Collections.Generic;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// The flying jellyfish brought to life in code, as Unity's JellyRig did it (the model has no clip): the bell pulses by
    /// sectors, a fast contraction and a slow release; the tentacles, the oral arms, the drapes and the threads are Verlet
    /// ropes sprung towards their rest shape, so they trail behind the motion and whip forward in the lunge; the mouth opens
    /// in petals; the organs glow acid green with the beat and turn yellow as the blow charges (<c>.Glow.cs</c>); a hit
    /// shakes it, death leaves it limp; slime and spores in <c>.Fx.cs</c>. Everything is worked out from where the bones
    /// are, never from the FBX's local axes (the skeleton is made by modelli/medusa/genera_medusa.py). The attack follows
    /// <see cref="EnemyRig.LungeTime"/>: it gathers until <see cref="EnemyRig.LungeWindup"/>, thrusts until
    /// <see cref="EnemyRig.LungeContact"/> and recovers until <see cref="EnemyRig.LungeDuration"/>.
    /// A child of the model's Skeleton3D, so its own space is the skeleton's; far from every player it steps less often.
    /// </summary>
    public partial class DesertJellyRig : Node3D
    {
        private enum StrandKind { Tentacle, Arm, Drape, Thread }

        /// <summary>A chain of bones simulated as a rope: n bones, n + 1 points (the last is the tip, past the last bone).</summary>
        private sealed class JellyStrand
        {
            public StrandKind Kind;
            public int[] Bones;
            public Quaternion[] Rest;       // each bone's rotation at rest, in its parent
            public Vector3[] Along;         // towards the next joint, in the bone's own frame
            public float[] Len;             // the segments, in the skeleton's metres
            public Vector3[] P, Prev, Want; // simulated points and those of the step before, and the wanted shape (world)
            public float Phase, Freq, Sway; // its own sway
            public float K0, K1, Damp;      // stiffness at the root and at the tip, drag of the air
            public Vector3 Radial;          // outwards from the mouth (arms) or the bell, skeleton space
            public float FloorY = float.NegativeInfinity;
            public bool Primed;
        }

        /// <summary>A sector of the bell (three bones down a meridian) or a petal of the lips (two).</summary>
        private sealed class JellyPetal
        {
            public int[] Bones;
            public int Frame;               // the bone that carries the axis: the body for the bell, the mouth for the lips
            public Vector3 Axis;            // the tangent it bends about, in the frame bone's own space
            public float Sign;              // +1: a positive angle closes the bell or opens a lip
            public float Lag;               // its delay in the beat
            public float Amount;            // this step's bend
            public Vector3 AxisNow;         // this step's axis, in the skeleton
        }

        private const byte Plain = 0, BodyBone = 1, MouthBone = 2, BellBone = 3, LipBone = 4, StrandRoot = 5, StrandBone = 6;
        private static readonly float[] BellAngles = { 7f, 10f, 14f };   // degrees per bone of a sector at a full contraction

        private Skeleton3D _skeleton;
        private EnemyRig _rig;
        private bool _bound;
        private int _count, _body, _mouth, _rimBone = -1;
        private int[] _parent;
        private byte[] _role, _level;
        private short[] _ref;
        private bool[] _needPos;   // the bones whose place is used: the body, the mouth, the ropes' roots and what carries them
        private Quaternion[] _restRot, _gRot, _lRot;    // in the parent at rest; in the skeleton now; in the parent now
        private Vector3[] _restPos, _gPos;
        private Vector3 _bodyPose;
        private JellyPetal[] _bell, _lips;
        private JellyStrand[] _strands, _tentacles;
        // the creature's own axes in the skeleton's space: up, the way it flies, its right; and the turns made of them
        private Vector3 _up, _fwd, _right, _pitchAxis, _rollAxis, _gatherTent, _thrustDir;
        private RayCast3D _ray;

        // what it is told when there is no enemy above it (a preview)
        private float _drivePhase, _driveSpeed, _driveLunge = -1f;
        private bool _driveHunting, _driveDead;

        private float _clock, _pulse, _lastStep = 1f / 60f;
        private Vector3 _lastPos, _vel;
        private bool _started, _dead, _inFlight, _strikeFired;
        private float _lean, _roll, _spasm, _limp, _deadT, _lastHitPulse;
        private int _frame, _skipOffset, _floorTurn;
        private float _accum, _viewDist;
        private Vector3 _eye;
        private bool _hasEye;
        private uint _seed = 1u;

        // this step's values, shared by the pass over the bones and the ropes
        private Transform3D _sx;
        private Basis _toSkel;
        private float _scale, _gather, _thrust, _stiff, _ratio;
        private Vector3 _skyS, _eastS, _gravity;

        // the nearest player or camera, looked up once a frame for every jellyfish
        private static ulong s_eyesFrame = ulong.MaxValue;
        private static int s_eyeCount;
        private static readonly Vector3[] s_eyes = new Vector3[9];

        /// <summary>The look of the kind (<see cref="DesertEnemyLooks"/>): turns the body so that its front ('fronte') leads
        /// the flight, as Unity's import did, and puts the rig on its skeleton.</summary>
        public static void Attach(Node3D visual)
        {
            if (visual.FindChild("Skeleton3D", true, false) is not Skeleton3D skeleton) return;
            int body = skeleton.FindBone("corpo"), front = skeleton.FindBone("fronte");
            if (body >= 0 && front >= 0)
            {
                Node enemy = visual.GetParent();
                while (enemy != null && enemy is not EnemyRig) enemy = enemy.GetParent();
                Vector3 ahead = BasisUpTo(skeleton, enemy) * (skeleton.GetBoneGlobalRest(front).Origin - skeleton.GetBoneGlobalRest(body).Origin);
                if (ahead.Dot(Vector3.Forward) < 0f) visual.RotateY(Mathf.Pi);   // an enemy flies along its -Z
            }
            skeleton.AddChild(new DesertJellyRig { Name = "JellyRig" });
        }

        /// <summary>The rig of a jellyfish enemy, or null.</summary>
        public static DesertJellyRig Of(Node enemy) => enemy?.FindChild("JellyRig", true, false) as DesertJellyRig;

        /// <summary>It found its bones and moves them.</summary>
        public bool Bound => _bound;

        public int BoneCount => _count;

        /// <summary>For a preview without an enemy: its phase, speed, whether it hunts, the time into the lunge (-1: none) and
        /// whether it is dead (for good).</summary>
        public void Drive(float phase, float speed, bool hunting, float lungeTime, bool dead = false)
        {
            _drivePhase = phase;
            _driveSpeed = speed;
            _driveHunting = hunting;
            _driveLunge = lungeTime;
            _driveDead = dead;
        }

        /// <summary>How far the rim of the first sector is from the body's axis, in the skeleton's metres, read back from the
        /// skeleton: it changes as the bell contracts.</summary>
        public float RimRadius()
        {
            if (!_bound || _rimBone < 0) return 0f;
            return Flat(_skeleton.GetBoneGlobalPose(_rimBone).Origin - _skeleton.GetBoneGlobalPose(_body).Origin).Length();
        }

        /// <summary>Its front ('fronte') is ahead of its body along the way its enemy flies.</summary>
        public bool FacesItsFlight()
        {
            int front = _bound && _rig != null ? _skeleton.FindBone("fronte") : -1;
            if (front < 0) return false;
            Transform3D sx = _skeleton.GlobalTransform;
            Vector3 lead = sx * _skeleton.GetBoneGlobalPose(front).Origin - sx * _skeleton.GetBoneGlobalPose(_body).Origin;
            return lead.Dot(-_rig.GlobalBasis.Z) > 0f;
        }

        /// <summary>No rope point and no bone of the skeleton has run off to infinity or NaN.</summary>
        public bool AllFinite()
        {
            if (!_bound) return false;
            foreach (JellyStrand r in _strands)
                foreach (Vector3 p in r.P)
                    if (!Finite(p)) return false;
            for (int i = 0; i < _count; i++)
            {
                Quaternion q = _skeleton.GetBonePoseRotation(i);
                if (!float.IsFinite(q.X + q.Y + q.Z + q.W) || !Finite(_skeleton.GetBonePosePosition(i))) return false;
            }
            return true;
        }

        public override void _Ready()
        {
            if (!_bound) Bind();
        }

        // ------------------------------------------------------------------ binding
        private void Bind()
        {
            _skeleton = GetParent() as Skeleton3D;
            if (_skeleton == null) return;
            int body = _skeleton.FindBone("corpo"), mouth = _skeleton.FindBone("bocca");
            if (body < 0 || mouth < 0)
            {
                GD.PushWarning("DesertJellyRig: no 'corpo' or 'bocca' bone, the jellyfish stays still");
                return;
            }
            for (Node n = GetParent(); n != null; n = n.GetParent())
                if (n is EnemyRig enemy)
                {
                    _rig = enemy;
                    break;
                }

            int count = _skeleton.GetBoneCount();
            _parent = new int[count];
            _restRot = new Quaternion[count];
            _gRot = new Quaternion[count];
            _lRot = new Quaternion[count];
            _restPos = new Vector3[count];
            _gPos = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int p = _skeleton.GetBoneParent(i);
                if (p >= i)
                {
                    GD.PushWarning("DesertJellyRig: a bone comes before its parent, the jellyfish stays still");
                    return;
                }
                _parent[i] = p;
                _restRot[i] = Norm(_skeleton.GetBonePoseRotation(i));
                _restPos[i] = _skeleton.GetBonePosePosition(i);
                _gRot[i] = p < 0 ? _restRot[i] : Norm(_gRot[p] * _restRot[i]);
                _gPos[i] = p < 0 ? _restPos[i] : _gPos[p] + Rot(_gRot[p], _restPos[i]);
                _lRot[i] = _restRot[i];
            }
            _count = count;
            _body = body;
            _mouth = mouth;

            // the creature's axes as its enemy holds it: up, forward (an enemy flies along its -Z) and right
            Basis fromEnemy = BasisUpTo(_skeleton, _rig).Inverse();
            _up = (fromEnemy * Vector3.Up).Normalized();
            _fwd = (fromEnemy * Vector3.Forward).Normalized();
            _fwd = (_fwd - _up * _fwd.Dot(_up)).Normalized();
            _right = (fromEnemy * Vector3.Right).Normalized();
            _right = (_right - _up * _right.Dot(_up) - _fwd * _right.Dot(_fwd)).Normalized();
            _pitchAxis = (-_up).Cross(_fwd).Normalized();   // a positive pitch swings the mouth (below) forward
            _rollAxis = _up.Cross(_right).Normalized();     // a positive roll tips the top to the right
            _gatherTent = (_up * 0.85f - _fwd * 0.45f).Normalized();
            _thrustDir = (_fwd * 0.95f - _up * 0.25f).Normalized();
            _seed = GD.Randi() | 1u;
            _pulse = Rand();
            _skipOffset = (int)(Rand() * 3.99f);   // the far ones step on different frames from each other

            var bell = new List<JellyPetal>(8);
            for (int i = 0; i < 8; i++)
            {
                JellyPetal pe = MakePetal(Bone($"campana_{i}_0"), Bone($"campana_{i}_1"), Bone($"campana_{i}_2"), body, true);
                if (pe == null) continue;
                pe.Lag = i * 0.011f;
                bell.Add(pe);
            }
            var lips = new List<JellyPetal>(12);
            for (int i = 0; i < 12; i++)
            {
                JellyPetal pe = MakePetal(Bone($"labbro_{i}_0"), Bone($"labbro_{i}_1"), -1, mouth, false);
                if (pe != null) lips.Add(pe);
            }
            _bell = bell.ToArray();
            _lips = lips.ToArray();
            _rimBone = _bell.Length > 0 ? _bell[0].Bones[^1] : -1;

            // the ropes: the bones named head_index, in order of their index
            var groups = new Dictionary<string, SortedList<int, int>>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                string name = _skeleton.GetBoneName(i);
                int us = name.LastIndexOf('_');
                if (us <= 0 || !int.TryParse(name.AsSpan(us + 1), out int index)) continue;
                string head = name[..us];
                if (!(head.StartsWith("tent_", StringComparison.Ordinal) || head.StartsWith("braccio_", StringComparison.Ordinal)
                      || head.StartsWith("drappo_", StringComparison.Ordinal) || head.StartsWith("filo_", StringComparison.Ordinal))) continue;
                if (!groups.TryGetValue(head, out SortedList<int, int> list)) groups[head] = list = new SortedList<int, int>();
                list[index] = i;
            }
            var strands = new List<JellyStrand>(groups.Count);
            var tentacles = new List<JellyStrand>(16);
            foreach (KeyValuePair<string, SortedList<int, int>> group in groups)
            {
                JellyStrand r = MakeStrand(group.Key, group.Value);
                if (r == null) continue;
                strands.Add(r);
                if (r.Kind == StrandKind.Tentacle) tentacles.Add(r);
            }
            _strands = strands.ToArray();
            _tentacles = tentacles.ToArray();

            // what each bone does in the pass, parents first
            _role = new byte[count];
            _level = new byte[count];
            _ref = new short[count];
            _role[body] = BodyBone;
            _role[mouth] = MouthBone;
            for (int s = 0; s < _bell.Length; s++)
                for (int k = 0; k < _bell[s].Bones.Length; k++) Assign(_bell[s].Bones[k], BellBone, s, k);
            for (int s = 0; s < _lips.Length; s++)
                for (int k = 0; k < _lips[s].Bones.Length; k++) Assign(_lips[s].Bones[k], LipBone, s, k);
            for (int s = 0; s < _strands.Length; s++)
                for (int k = 0; k < _strands[s].Bones.Length; k++) Assign(_strands[s].Bones[k], k == 0 ? StrandRoot : StrandBone, s, k);
            _needPos = new bool[count];
            NeedPlace(body);
            NeedPlace(mouth);
            foreach (JellyStrand r in _strands) NeedPlace(r.Bones[0]);

            _ray = new RayCast3D
            {
                Name = "FloorRay",
                TopLevel = true,
                Enabled = false,
                TargetPosition = new Vector3(0f, -4.5f, 0f),
                CollisionMask = 1,
                PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
            };
            AddChild(_ray);
            if (_rig != null) _ray.AddException(_rig);
            MakeLight(_gPos[body] + _up * 0.12f);
            _bound = true;
        }

        private int Bone(string name) => _skeleton.FindBone(name);

        private void NeedPlace(int bone)
        {
            for (int b = bone; b >= 0 && !_needPos[b]; b = _parent[b]) _needPos[b] = true;
        }

        private void Assign(int bone, byte role, int index, int level)
        {
            _role[bone] = role;
            _ref[bone] = (short)index;
            _level[bone] = (byte)level;
        }

        /// <summary>A petal whose tangent axis and opening side come from where its bones are.</summary>
        private JellyPetal MakePetal(int a, int b, int c, int frame, bool closing)
        {
            if (a < 0 || b < 0) return null;
            int[] bones = c >= 0 ? new[] { a, b, c } : new[] { a, b };
            for (int k = 1; k < bones.Length; k++)
                if (_parent[bones[k]] != bones[k - 1]) return null;
            int tip = bones[^1];
            Vector3 center = _gPos[frame];
            Vector3 rel = Flat(_gPos[tip] - center);
            if (rel.LengthSquared() < 1e-6f) return null;
            Vector3 axis = _up.Cross(rel.Normalized()).Normalized();
            // which way bends it in: turn the first bone a little and see whether the tip comes nearer the axis
            Vector3 moved = _gPos[a] + Rot(AxisAngle(axis, Mathf.DegToRad(6f)), _gPos[tip] - _gPos[a]);
            bool inward = Flat(moved - center).Length() < rel.Length();
            return new JellyPetal { Bones = bones, Frame = frame, Axis = Rot(Conj(_gRot[frame]), axis), Sign = inward == closing ? 1f : -1f };
        }

        private JellyStrand MakeStrand(string head, SortedList<int, int> list)
        {
            int n = list.Count;
            if (n < 2) return null;
            var bones = new int[n];
            list.Values.CopyTo(bones, 0);
            for (int j = 1; j < n; j++)
                if (_parent[bones[j]] != bones[j - 1]) return null;
            StrandKind kind = head.StartsWith("tent_", StringComparison.Ordinal) ? StrandKind.Tentacle
                : head.StartsWith("braccio_", StringComparison.Ordinal) ? StrandKind.Arm
                : head.StartsWith("drappo_", StringComparison.Ordinal) ? StrandKind.Drape : StrandKind.Thread;
            var r = new JellyStrand
            {
                Kind = kind, Bones = bones, Rest = new Quaternion[n], Along = new Vector3[n], Len = new float[n],
                P = new Vector3[n + 1], Prev = new Vector3[n + 1], Want = new Vector3[n + 1]
            };
            for (int j = 0; j < n; j++) r.Rest[j] = _restRot[bones[j]];
            for (int j = 0; j < n - 1; j++)
            {
                Vector3 d = _gPos[bones[j + 1]] - _gPos[bones[j]];
                r.Len[j] = d.Length();
                if (r.Len[j] < 1e-5f) return null;
                r.Along[j] = Rot(Conj(_gRot[bones[j]]), d).Normalized();
            }
            r.Len[n - 1] = r.Len[n - 2];
            r.Along[n - 1] = Rot(Conj(r.Rest[n - 1]), r.Along[n - 2]);   // the last bone has no child: it goes on as the one before
            r.Phase = Rand() * 6.28f;
            switch (kind)
            {
                case StrandKind.Tentacle: r.Freq = Range(0.8f, 1.5f); r.Sway = 9f; r.K0 = 15f; r.K1 = 2.4f; r.Damp = 1.1f; break;
                case StrandKind.Arm: r.Freq = Range(1.3f, 2.1f); r.Sway = 8f; r.K0 = 18f; r.K1 = 4.5f; r.Damp = 1.5f; break;
                case StrandKind.Drape: r.Freq = Range(1.0f, 1.9f); r.Sway = 11f; r.K0 = 10f; r.K1 = 3.2f; r.Damp = 1.6f; break;
                default: r.Freq = Range(1.4f, 2.6f); r.Sway = 14f; r.K0 = 6f; r.K1 = 1.6f; r.Damp = 1.8f; break;
            }
            Vector3 rel = Flat(_gPos[bones[0]] - _gPos[kind == StrandKind.Arm ? _mouth : _body]);
            r.Radial = rel.LengthSquared() > 1e-6f ? rel.Normalized() : _fwd;
            return r;
        }

        // ------------------------------------------------------------------ the loop
        public override void _Process(double delta)
        {
            if (!_bound) return;
            float dt = (float)delta;
            if (dt <= 0f) return;
            _frame++;
            _accum += dt;
            _viewDist = NearestEye(_rig != null ? _rig.GlobalPosition : GlobalPosition);
            int every = _viewDist > 80f ? 8 : _viewDist > 40f ? 4 : _viewDist > 24f ? 2 : 1;
            if (every > 1 && (_frame + _skipOffset) % every != 0) return;
            float step = MathF.Min(_accum, 0.08f);
            _accum = 0f;
            Tick(step);
        }

        /// <summary>One step of the animation: <see cref="_Process"/> calls it, a preview or a check may call it by hand.</summary>
        public void Tick(float dt)
        {
            if (!_bound || dt <= 0f) return;
            _clock += dt;
            _sx = _skeleton.GetGlobalTransformInterpolated();
            Basis b = _sx.Basis;
            _toSkel = b.Inverse();
            _scale = b.X.Length();
            _skyS = (_toSkel * Vector3.Up).Normalized();
            _eastS = (_toSkel * Vector3.Right).Normalized();
            Vector3 upW = (b * _up).Normalized(), fwdW = (b * _fwd).Normalized(), rightW = (b * _right).Normalized();

            Vector3 pos = _sx.Origin;
            bool teleported = !_started || (pos - _lastPos).LengthSquared() > 2.5f * 2.5f;
            _vel = teleported ? Vector3.Zero : _vel.Lerp((pos - _lastPos) / dt, 1f - MathF.Exp(-6f * dt));
            _lastPos = pos;
            _started = true;
            _spasm = MathF.Max(0f, _spasm - dt * 3.2f);
            if (_dead)
            {
                _deadT += dt;
                _limp = MathF.Min(1f, _limp + dt * 1.2f);
            }

            float phase = _drivePhase, speed = _driveSpeed, flight = _driveLunge;
            bool hunting = _driveHunting;
            if (_rig != null)
            {
                phase = _rig.Phase;
                speed = _rig.Velocity.Length();
                flight = _rig.LungeTime;
                hunting = _rig.IsAwake;
                float recoil = _rig.HitPulse;   // a blow sets it to 1: the rising edge is a hit
                if (!_dead && recoil > _lastHitPulse + 0.01f) Hit(upW, fwdW);
                _lastHitPulse = recoil;
                if (_rig.IsDead && !_dead) Die(upW);
            }
            else if (_driveDead && !_dead) Die(upW);

            // ---- the lunge: gather, thrust, recover
            float gather = 0f, thrust = 0f;
            bool gathering = false;
            if (!_dead && flight >= 0f)
            {
                const float W = EnemyRig.LungeWindup, C = EnemyRig.LungeContact, D = EnemyRig.LungeDuration;
                float t = flight;
                if (!_inFlight)
                {
                    _inFlight = true;
                    _strikeFired = false;
                }
                gather = t < W ? Ease(t / W) : t < C ? 1f - Ease((t - W) / (C - W)) : 0f;
                thrust = t < W ? 0f : t < C ? Ease((t - W) / (C - W)) : MathF.Pow(1f - Ease(Math.Clamp((t - C) / (D - C), 0f, 1f)), 0.8f);
                if (t < W) gathering = true;
                else if (!_strikeFired)
                {
                    _strikeFired = true;
                    LungeFx(MouthPoint(upW), fwdW);
                    Kick(fwdW * 5.5f - upW * 1.2f, 0.85f);   // the ropes whip forward
                }
            }
            else _inFlight = false;
            Gathering(gathering);

            // ---- the beat
            float rate = 0.5f + (hunting ? 0.3f : 0f) + Math.Clamp(speed / 3f, 0f, 1f) * 0.18f;
            _pulse += dt * rate * (1f + 0.5f * _spasm);
            float idle = PulseCurve(_pulse);
            float attack = -0.5f * gather + 1.25f * MathF.Pow(thrust, 0.8f);
            float blend = MathF.Max(gather, thrust);
            float contract = Mathf.Lerp(idle, attack, blend) + 0.55f * _spasm;
            if (_dead) contract = Mathf.Lerp(contract, 0.55f + 0.2f * _limp, _limp);

            // ---- the attitude: it leans into the hunt, rolls into a sideways drift, rears back to gather, dives to bite
            float leanT = _dead ? 0f : hunting ? 8f + Math.Clamp(speed, 0f, 3f) * 3.5f : 2f + speed * 2f;
            _lean = Mathf.Lerp(_lean, leanT, 1f - MathF.Exp(-3f * dt));
            float pitch = _lean - 26f * gather + 64f * thrust;
            float rollT = Math.Clamp(_vel.Dot(rightW) * 3.5f, -9f, 9f) + 2.2f * MathF.Sin(_clock * 0.7f + phase);
            _roll = Mathf.Lerp(_roll, rollT, 1f - MathF.Exp(-3f * dt));
            float tremble = gather * 1.8f * MathF.Sin(_clock * 47f);
            float bob = _dead ? 0f : 0.055f * idle * (1f - blend);
            Quaternion bodyTurn = AxisAngle(_pitchAxis, Mathf.DegToRad(pitch)) * AxisAngle(_rollAxis, Mathf.DegToRad(_roll + tremble));

            // ---- the mouth and the bell
            float open = _dead ? 0.6f * _limp
                : 0.16f + 0.10f * MathF.Sin(_clock * 1.3f + phase) + 0.35f * gather + 0.5f * thrust + 0.5f * _spasm + 0.12f * contract;
            if (!_dead && hunting) open += 0.12f * (0.5f + 0.5f * MathF.Sin(_clock * 3.3f));
            float wag = _dead ? 0f : 5f * MathF.Sin(_clock * 2.1f + phase) * (hunting ? 1f : 0.4f);
            Quaternion mouthTurn = AxisAngle(_pitchAxis, Mathf.DegToRad(wag));
            foreach (JellyPetal l in _lips) l.Amount = open * 30f * 0.72f;
            foreach (JellyPetal s in _bell)
            {
                float c = contract;
                if (!_dead && blend < 0.2f) c = Mathf.Lerp(PulseCurve(_pulse - s.Lag), c, blend / 0.2f) + 0.55f * _spasm;
                s.Amount = c;
            }

            // ---- the ropes
            if (teleported)
                foreach (JellyStrand r in _strands) r.Primed = false;
            _gather = gather;
            _thrust = thrust;
            _stiff = 1f - _limp * 0.93f;
            _gravity = new Vector3(0f, _dead ? -7f : -1.3f, 0f);
            _ratio = Math.Clamp(dt / MathF.Max(_lastStep, 1e-3f), 0.4f, 2.5f);
            _lastStep = dt;
            FeelFloor();

            // ---- one pass over the bones, parents first: each bone's turn in the skeleton, then in its parent
            for (int i = 0; i < _count; i++)
            {
                int p = _parent[i];
                Quaternion pr = p >= 0 ? _gRot[p] : Quaternion.Identity;
                if (_needPos[i]) _gPos[i] = p >= 0 ? _gPos[p] + Rot(pr, _restPos[i]) : _restPos[i];
                Quaternion g;
                switch (_role[i])
                {
                    case BodyBone:
                        g = Norm(bodyTurn * (pr * _restRot[i]));
                        _gPos[i] += _up * bob;
                        _bodyPose = p >= 0 ? Rot(Conj(pr), _gPos[i] - _gPos[p]) : _gPos[i];
                        break;
                    case MouthBone:
                        g = Norm(mouthTurn * (pr * _restRot[i]));
                        break;
                    case BellBone:
                    case LipBone:
                    {
                        JellyPetal s = _role[i] == BellBone ? _bell[_ref[i]] : _lips[_ref[i]];
                        int k = _level[i];
                        if (k == 0) s.AxisNow = Rot(_gRot[s.Frame], s.Axis);   // the frame bone comes before the petal
                        float deg = _role[i] == BellBone ? BellAngles[Math.Min(k, 2)] * s.Amount : s.Amount * (k == 0 ? 1f : 0.65f);
                        g = Norm(AxisAngle(s.AxisNow, Mathf.DegToRad(deg * s.Sign)) * (pr * _restRot[i]));
                        break;
                    }
                    case StrandRoot:
                        StepStrand(_strands[_ref[i]], dt, pr, _gPos[i]);
                        g = _gRot[i];
                        break;
                    case StrandBone:
                        g = _gRot[i];   // its rope set it
                        break;
                    default:
                        _gRot[i] = Norm(pr * _restRot[i]);   // it keeps its rest turn in its parent
                        continue;
                }
                _gRot[i] = g;
                _lRot[i] = Norm(Conj(pr) * g);
            }
            for (int i = 0; i < _count; i++)
                if (_role[i] != Plain) _skeleton.SetBonePoseRotation(i, _lRot[i]);
            _skeleton.SetBonePosePosition(_body, _bodyPose);

            Glow(dt, gather, thrust, contract, hunting, phase);
            Ambient(upW);
        }

        /// <summary>Gives every rope a push, stronger at the tips: the snap of the lunge, a blow taken.</summary>
        private void Kick(Vector3 v, float tipBias)
        {
            foreach (JellyStrand r in _strands)
            {
                if (!r.Primed) continue;
                int n = r.Bones.Length;
                float w = r.Kind == StrandKind.Arm ? 0.7f : r.Kind == StrandKind.Tentacle ? 1f : 0.55f;
                for (int j = 1; j <= n; j++)
                {
                    float u = (float)j / n;
                    r.Prev[j] -= v * (w * (1f - tipBias + tipBias * u * 2f) * _lastStep);
                }
            }
        }

        /// <summary>Hit: a spasm of the bell, the mouth thrown open, the organs flaring and the ropes knocked away from the blow
        /// (from whoever is nearest: the enemy does not say where the blow came from).</summary>
        private void Hit(Vector3 upW, Vector3 fwdW)
        {
            _spasm = 1f;
            Vector3 center = BellCenter(upW);
            Vector3 away = _hasEye ? center - _eye : -fwdW;
            away = away.LengthSquared() > 1e-4f ? away.Normalized() : -fwdW;
            Kick(away * 2.6f, 0.4f);
            HitFx(center - away * 0.4f, away);
        }

        /// <summary>Dead: the bell goes slack, the ropes heavy, the organs dim; a burst of slime.</summary>
        private void Die(Vector3 upW)
        {
            _dead = true;
            _deadT = 0f;
            _glow = MathF.Min(_glow, 1.5f);   // the last blow's spasm must not swell the inside to white: from here it dims
            Kick(Vector3.Down * 0.8f, 0.5f);
            DeathFx(BellCenter(upW));
        }

        private Vector3 MouthPoint(Vector3 upW) => _sx * _gPos[_mouth] - upW * 0.06f;

        private Vector3 BellCenter(Vector3 upW) => _sx * _gPos[_body] + upW * 0.2f;

        /// <summary>The floor under one tentacle's tip a step, in turn: the ropes do not go through it.</summary>
        private void FeelFloor()
        {
            if (_tentacles.Length == 0) return;
            _floorTurn = (_floorTurn + 1) % _tentacles.Length;
            JellyStrand t = _tentacles[_floorTurn];
            t.FloorY = float.NegativeInfinity;
            if (!t.Primed) return;
            _ray.GlobalPosition = t.P[t.Bones.Length] + Vector3.Up * 0.7f;
            _ray.ForceRaycastUpdate();
            if (_ray.IsColliding() && _ray.GetCollider() is not CharacterBody3D) t.FloorY = _ray.GetCollisionPoint().Y + 0.03f;
        }

        /// <summary>One rope: its wanted shape (the rest pose under its parent, swaying, gathered or thrust), a Verlet step
        /// sprung towards it in the world, the lengths kept, and each bone turned to the next point.</summary>
        private void StepStrand(JellyStrand r, float dt, Quaternion parentRot, Vector3 root)
        {
            int n = r.Bones.Length;
            Vector3 gDir = r.Kind == StrandKind.Tentacle ? _gatherTent
                : r.Kind == StrandKind.Arm ? (r.Radial * 0.75f + _up * 0.45f).Normalized()
                : (_up * 0.6f + r.Radial * 0.4f).Normalized();
            float gK = r.Kind == StrandKind.Tentacle ? 0.85f : r.Kind == StrandKind.Arm ? 0.8f : r.Kind == StrandKind.Drape ? 0.5f : 0.7f;
            float tK = r.Kind == StrandKind.Tentacle ? 0.8f : r.Kind == StrandKind.Arm ? 0.95f : r.Kind == StrandKind.Drape ? 0.35f : 0.5f;
            Vector3 want = root;
            r.Want[0] = _sx * root;
            Quaternion rw = parentRot;
            float swing = r.Sway * (1f - _limp) * (1f + 0.8f * _gather + 0.5f * _spasm), pace = r.Freq * (1f + 0.9f * _gather);
            for (int j = 0; j < n; j++)
            {
                Quaternion restWorld = rw * r.Rest[j];
                Vector3 restDir = Rot(restWorld, r.Along[j]);
                float u = (j + 1f) / n;
                Vector3 d = restDir;
                float amp = swing * (0.25f + u);
                if (amp > 0f)
                {
                    // the sway, two waves out of step along the rope: Unity's turn about s2 and then about s1, written out
                    float a = _clock * pace + r.Phase - j * 0.85f;
                    Vector3 s1 = restDir.Cross(_skyS);
                    if (s1.LengthSquared() < 1e-4f) s1 = restDir.Cross(_eastS);
                    s1 = s1.Normalized();
                    Vector3 s2 = restDir.Cross(s1);
                    (float sin1, float cos1) = MathF.SinCos(Mathf.DegToRad(MathF.Sin(a) * amp));
                    (float sin2, float cos2) = MathF.SinCos(Mathf.DegToRad(MathF.Cos(a * 0.8f + 1.3f) * amp * 0.7f));
                    d = (restDir * cos1 - s2 * sin1) * cos2 + s1 * sin2;
                }
                if (_gather > 0f) d = SlerpDir(d, gDir, Math.Clamp(_gather * (0.12f + 0.88f * u) * gK, 0f, 1f));
                if (_thrust > 0f) d = SlerpDir(d, _thrustDir, Math.Clamp(_thrust * (0.10f + 0.90f * u) * tK, 0f, 1f));
                if (_limp > 0f) d = SlerpDir(d, -_skyS, _limp * (0.3f + 0.7f * u));
                want += d * r.Len[j];
                r.Want[j + 1] = _sx * want;
                rw = Norm(FromTo(restDir, d) * restWorld);
            }
            if (!r.Primed)
            {
                for (int j = 0; j <= n; j++)
                {
                    r.P[j] = r.Want[j];
                    r.Prev[j] = r.Want[j];
                }
                r.Primed = true;
            }

            // Verlet with a spring towards the wanted shape, stronger at the root
            float damp = MathF.Exp(-r.Damp * dt) * MathF.Min(1f, _ratio);
            r.P[0] = r.Want[0];
            r.Prev[0] = r.Want[0];
            for (int j = 1; j <= n; j++)
            {
                float k = Mathf.Lerp(r.K0, r.K1, (float)j / n) * _stiff;
                Vector3 cur = r.P[j];
                Vector3 v = (cur - r.Prev[j]) * damp;
                r.Prev[j] = cur;
                cur += v + _gravity * (dt * dt);
                cur += (r.Want[j] - cur) * (1f - MathF.Exp(-k * dt));
                if (cur.Y < r.FloorY) cur.Y = r.FloorY;
                r.P[j] = cur;
            }
            // the lengths: each point stays as far from the one before as its bone is long
            for (int j = 1; j <= n; j++)
            {
                Vector3 a0 = r.P[j - 1], dir = r.P[j] - a0;
                float l = dir.Length();
                dir = l > 1e-5f ? dir / l : (r.Want[j] - r.Want[j - 1]).Normalized();
                Vector3 np = a0 + dir * (r.Len[j - 1] * _scale);
                if (np.Y < r.FloorY) np.Y = r.FloorY;
                r.P[j] = np;
            }
            // the bones: each looks at the next point
            Quaternion pr = parentRot;
            for (int j = 0; j < n; j++)
            {
                Vector3 d = r.P[j + 1] - r.P[j];
                if (d.LengthSquared() < 1e-10f) d = r.Want[j + 1] - r.Want[j];
                d = (_toSkel * d).Normalized();
                Quaternion restWorld = pr * r.Rest[j];
                Quaternion g = Norm(FromTo(Rot(restWorld, r.Along[j]), d) * restWorld);
                _gRot[r.Bones[j]] = g;
                pr = g;
            }
        }

        /// <summary>How far the nearest player (or the camera) is; every jellyfish shares one look-up a frame.</summary>
        private float NearestEye(Vector3 at)
        {
            ulong frame = Engine.GetProcessFrames();
            if (frame != s_eyesFrame)
            {
                s_eyesFrame = frame;
                s_eyeCount = 0;
                if (_rig?.GetParent() is DesertEnemyDirector director)
                {
                    List<DesertTarget> party = director.Party;
                    for (int i = 0; i < party.Count && s_eyeCount < s_eyes.Length - 1; i++) s_eyes[s_eyeCount++] = party[i].Position();
                }
                if (GetViewport()?.GetCamera3D() is Camera3D camera) s_eyes[s_eyeCount++] = camera.GlobalPosition;
            }
            float best = float.MaxValue;
            for (int i = 0; i < s_eyeCount; i++)
            {
                float d = at.DistanceSquaredTo(s_eyes[i]);
                if (d >= best) continue;
                best = d;
                _eye = s_eyes[i];
            }
            _hasEye = s_eyeCount > 0;
            return _hasEye ? MathF.Sqrt(best) : 0f;
        }

        // ------------------------------------------------------------------ helpers
        private static float Ease(float x)
        {
            x = Math.Clamp(x, 0f, 1f);
            return x * x * (3f - 2f * x);
        }

        /// <summary>A fast contraction (the stroke) and a slow release that slows down.</summary>
        private static float PulseCurve(float x)
        {
            x -= MathF.Floor(x);
            const float a = 0.26f;
            if (x < a)
            {
                float t = x / a;
                return t * t * (3f - 2f * t);
            }
            return MathF.Pow(1f - (x - a) / (1f - a), 1.9f);
        }

        private Vector3 Flat(Vector3 v) => v - _up * v.Dot(_up);

        private static bool Finite(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);

        private float Rand()
        {
            _seed ^= _seed << 13;
            _seed ^= _seed >> 17;
            _seed ^= _seed << 5;
            return (_seed & 0xFFFFFF) / 16777216f;
        }

        private float Range(float min, float max) => min + (max - min) * Rand();

        /// <summary>The basis from <paramref name="from"/>'s space up to <paramref name="stop"/>'s (the top when null).</summary>
        private static Basis BasisUpTo(Node3D from, Node stop)
        {
            Basis b = Basis.Identity;
            for (Node3D n = from; n != null && n != stop; n = n.GetParent() as Node3D) b = n.Basis * b;
            return b;
        }

        // Godot's C# quaternion operators that turn vectors, invert or slerp throw in a debug build when a quaternion is a few
        // millionths off unit length, which chains of turns reach: these do the same without asking.
        private static Quaternion AxisAngle(Vector3 axis, float radians)
        {
            (float s, float c) = MathF.SinCos(radians * 0.5f);
            return new Quaternion(axis.X * s, axis.Y * s, axis.Z * s, c);
        }

        private static Vector3 Rot(Quaternion q, Vector3 v)
        {
            var u = new Vector3(q.X, q.Y, q.Z);
            Vector3 uv = u.Cross(v);
            return v + (uv * q.W + u.Cross(uv)) * 2f;
        }

        private static Quaternion Conj(Quaternion q) => new(-q.X, -q.Y, -q.Z, q.W);

        private static Quaternion Norm(Quaternion q)
        {
            float l = MathF.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
            return l > 1e-12f ? new Quaternion(q.X / l, q.Y / l, q.Z / l, q.W / l) : Quaternion.Identity;
        }

        /// <summary>The shortest turn taking the unit vector <paramref name="a"/> onto the unit vector <paramref name="b"/>.</summary>
        private static Quaternion FromTo(Vector3 a, Vector3 b)
        {
            float d = a.Dot(b);
            if (d < -0.99999f)
            {
                Vector3 axis = a.Cross(MathF.Abs(a.X) < 0.9f ? Vector3.Right : Vector3.Up).Normalized();
                return new Quaternion(axis.X, axis.Y, axis.Z, 0f);
            }
            Vector3 c = a.Cross(b);
            float s = MathF.Sqrt((1f + d) * 2f);
            return new Quaternion(c.X / s, c.Y / s, c.Z / s, s * 0.5f);   // unit when a and b are
        }

        /// <summary>Unity's Vector3.Slerp between two unit vectors.</summary>
        private static Vector3 SlerpDir(Vector3 a, Vector3 b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            float d = Math.Clamp(a.Dot(b), -1f, 1f);
            if (d > 0.9995f) return (a + (b - a) * t).Normalized();
            if (d < -0.9995f)
            {
                Vector3 axis = a.Cross(MathF.Abs(a.X) < 0.9f ? Vector3.Right : Vector3.Up).Normalized();
                return Rot(AxisAngle(axis, MathF.PI * t), a);
            }
            float th = MathF.Acos(d), sin = MathF.Sin(th);
            return a * (MathF.Sin((1f - t) * th) / sin) + b * (MathF.Sin(t * th) / sin);
        }
    }
}
