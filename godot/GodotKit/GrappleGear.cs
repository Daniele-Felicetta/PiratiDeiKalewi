using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// The grapple as it is seen: a winch strapped to the harness, a three-pronged hook that flies out and the cable
    /// between them, slack while it flies and nearly straight under load. On a hanging rope the winch is clamped to the
    /// rope instead and a strap goes to it. It lives in the world, not on the body that carries it.
    /// </summary>
    public partial class GrappleGear : Node3D
    {
        private const int Segments = 10;
        private const float WinchScale = 0.72f, ClampScale = 0.48f;
        private static StandardMaterial3D _steel, _brass, _cord;
        private readonly MeshInstance3D[] _cable = new MeshInstance3D[Segments];
        private Node3D _winch, _hook;

        public override void _Ready()
        {
            TopLevel = true;
            _steel ??= new StandardMaterial3D { AlbedoColor = new Color(0.27f, 0.30f, 0.33f), Metallic = 0.74f, Roughness = 0.36f };
            _brass ??= new StandardMaterial3D { AlbedoColor = new Color(0.67f, 0.43f, 0.19f), Metallic = 0.59f, Roughness = 0.36f };
            _cord ??= new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.49f, 0.33f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };

            _winch = new Node3D();
            AddChild(_winch);
            Rod(_winch, Vector3.Forward * 0.12f, Vector3.Back * 0.14f, 0.117f, _steel);
            Rod(_winch, new Vector3(0f, 0f, -0.13f), new Vector3(0f, 0f, -0.102f), 0.107f, _brass);
            Rod(_winch, new Vector3(0f, 0f, -0.137f), new Vector3(0f, 0f, -0.126f), 0.078f, _steel);
            Rod(_winch, new Vector3(0.03f, -0.10f, -0.15f), new Vector3(0f, -0.06f, 0.07f), 0.07f, _steel);
            Rod(_winch, new Vector3(0f, 0f, 0.10f), new Vector3(0f, 0f, 0.23f), 0.078f, _brass);
            Rod(_winch, new Vector3(-0.073f, 0f, 0f), new Vector3(0.073f, 0f, 0f), 0.14f, _brass);
            Rod(_winch, new Vector3(-0.083f, 0f, 0f), new Vector3(0.083f, 0f, 0f), 0.095f, _steel);

            // the head points down +Z, its tail 0.3 m behind the tip
            _hook = new Node3D();
            AddChild(_hook);
            Rod(_hook, new Vector3(0f, 0f, -0.30f), new Vector3(0f, 0f, -0.045f), 0.055f, _steel);
            Rod(_hook, new Vector3(0f, 0f, -0.29f), new Vector3(0f, 0f, -0.23f), 0.079f, _brass);
            Rod(_hook, new Vector3(0f, 0f, -0.12f), new Vector3(0f, 0f, -0.065f), 0.09f, _brass);
            for (int i = 0; i < 3; i++)
            {
                Vector3 radial = Vector3.Up.Rotated(Vector3.Back, i * Mathf.Tau / 3f);
                Vector3 elbow = radial * 0.135f + new Vector3(0f, 0f, -0.075f);
                Rod(_hook, new Vector3(0f, 0f, -0.21f), elbow, 0.037f, _steel);
                Rod(_hook, elbow, radial * 0.095f, 0.028f, _steel);
            }

            var strand = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 6, Rings = 0 };
            for (int i = 0; i < Segments; i++)
            {
                _cable[i] = new MeshInstance3D { Mesh = strand, MaterialOverride = _cord, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                AddChild(_cable[i]);
            }
            Visible = false;
        }

        /// <summary>Where the hook leaves the winch when it is fired towards a point.</summary>
        public static Vector3 Muzzle(Vector3 mount, Vector3 forward, Vector3 toward) =>
            mount + Turned(forward, toward - mount) * (0.23f * WinchScale);

        public void Draw(Vector3 mount, Vector3 forward, Vector3 tip, bool attached)
        {
            Visible = true;
            Vector3 aim = Turned(forward, tip - mount);
            _winch.GlobalTransform = new Transform3D(Facing(aim) * Basis.FromScale(Vector3.One * WinchScale), mount);
            Vector3 from = mount + aim * (0.23f * WinchScale);
            Vector3 line = tip - from;
            bool out_ = line.LengthSquared() >= 0.025f;
            _hook.Visible = out_;
            foreach (var s in _cable) s.Visible = out_;
            if (!out_) return;
            Vector3 along = line.Normalized();
            _hook.GlobalTransform = new Transform3D(Facing(along), tip);
            float length = line.Length();
            float sag = MathF.Min(length * (attached ? 0.014f : 0.052f), attached ? 0.23f : 0.9f);
            Hang(from, tip - along * 0.3f, sag, 0.022f);
        }

        /// <summary>Riding a rope: the winch clamped along it, no hook, a strap from the harness to the clamp.</summary>
        public void DrawClamped(Vector3 harness, Vector3 onRope)
        {
            Visible = true;
            _hook.Visible = false;
            Vector3 back = harness - onRope;
            back.Y = 0f;
            back = back.LengthSquared() > 1e-4f ? back.Normalized() : Vector3.Forward;
            _winch.GlobalTransform = new Transform3D(new Basis(Vector3.Up.Cross(back).Normalized(), back, Vector3.Up) * Basis.FromScale(Vector3.One * ClampScale), onRope);
            foreach (var s in _cable) s.Visible = true;
            Hang(harness, onRope, 0f, 0.012f);
        }

        private void Hang(Vector3 from, Vector3 to, float sag, float width)
        {
            Vector3 last = from;
            for (int i = 0; i < Segments; i++)
            {
                float t = (i + 1f) / Segments;
                Vector3 next = from.Lerp(to, t) + Vector3.Down * (4f * t * (1f - t) * sag);
                Between(_cable[i], last, next, width);
                last = next;
            }
        }

        // the forward of the body, turned towards the target by 65 degrees at most (a wrist only goes so far)
        private static Vector3 Turned(Vector3 forward, Vector3 toward)
        {
            if (toward.LengthSquared() < 1e-6f) return forward.Normalized();
            Vector3 t = toward.Normalized(), f = forward.Normalized();
            float angle = f.AngleTo(t), most = Mathf.DegToRad(65f);
            if (angle <= most) return t;
            Vector3 axis = f.Cross(t);
            return axis.LengthSquared() < 1e-6f ? f : f.Rotated(axis.Normalized(), most);
        }

        private static Basis Facing(Vector3 z)
        {
            Vector3 x = Vector3.Up.Cross(z);
            x = x.LengthSquared() > 1e-6f ? x.Normalized() : Vector3.Right;
            return new Basis(x, z.Cross(x), z);
        }

        private static void Between(MeshInstance3D rod, Vector3 a, Vector3 b, float width)
        {
            Vector3 d = b - a;
            float length = d.Length();
            if (length < 1e-4f) { rod.Visible = false; return; }
            var basis = new Basis(new Quaternion(Vector3.Up, d / length)) * Basis.FromScale(new Vector3(width, length, width));
            rod.GlobalTransform = new Transform3D(basis, (a + b) * 0.5f);
        }

        private static void Rod(Node3D parent, Vector3 a, Vector3 b, float width, Material finish)
        {
            Vector3 d = b - a;
            float length = d.Length();
            parent.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = width * 0.5f, BottomRadius = width * 0.5f, Height = length, RadialSegments = 10, Rings = 0 },
                Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, d / length)), (a + b) * 0.5f),
                MaterialOverride = finish,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }
}
