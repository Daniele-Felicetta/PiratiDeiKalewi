using System;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>Pirati dei Kalewi's pieces: what turns the monk's body into a pirate (hats, bandana, cutlass, whip, sash,
    /// epaulettes, feather) and the ship's lantern that flies in place of the vigil. Built round their own origin, y up, z
    /// to the front; DesertEnemyLooks puts them on the bones.</summary>
    public static partial class DesertCreatureModels
    {
        private static StandardMaterial3D _felt, _goldBraid, _steel, _bone, _leather, _brassPlate;
        private static ArrayMesh _tricorn, _tricornBraided, _bicorn, _cutlass, _whip, _epaulette;

        private static StandardMaterial3D Matte(Color color, float roughness, float metallic = 0f) => new()
        {
            AlbedoColor = color, Roughness = roughness, Metallic = metallic, CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        private static void PirateMaterials()
        {
            if (_felt != null) return;
            _felt = Matte(new Color(0.045f, 0.035f, 0.03f), 0.9f);
            _goldBraid = Matte(new Color(0.86f, 0.62f, 0.20f), 0.42f, 0.85f);
            _steel = Matte(new Color(0.66f, 0.68f, 0.70f), 0.32f, 0.9f);
            _bone = Matte(new Color(0.88f, 0.84f, 0.72f), 0.7f);
            _leather = Matte(new Color(0.16f, 0.08f, 0.035f), 0.62f);
            _brassPlate = Matte(new Color(0.55f, 0.40f, 0.14f), 0.45f, 0.8f);
        }

        /// <summary>A three-cornered hat, the point to the front, the sides turned up; a braided one for the captain.</summary>
        public static MeshInstance3D Tricorn(bool braid)
        {
            PirateMaterials();
            ArrayMesh mesh = braid ? _tricornBraided : _tricorn;
            if (mesh == null)
            {
                var m = new MeshSculpt();
                m.Turn(_felt, Vector3.Zero, 28, new Vector2(0.150f, 0f), new Vector2(0.146f, 0.065f), new Vector2(0.118f, 0.115f),
                    new Vector2(0.062f, 0.142f), new Vector2(0.001f, 0.148f));
                m.Turn(braid ? _goldBraid : _leather, Vector3.Zero, 28, new Vector2(0.153f, 0.004f), new Vector2(0.153f, 0.03f));
                const int around = 60;
                // the angle from the front; c is 1 at the three corners and 0 in the middle of the sides, which fold up
                static Vector3 Brim(float a, float k)
                {
                    float c = (1f + MathF.Cos(3f * a)) * 0.5f;
                    float r = Mathf.Lerp(0.140f, 0.215f + 0.115f * c * c * c, k);
                    float y = 0.004f + MathF.Pow(1f - c, 1.3f) * 0.125f * k * k - 0.012f * c * k;
                    return new Vector3(MathF.Sin(a) * r, y, MathF.Cos(a) * r);
                }
                for (int i = 0; i < around; i++)
                {
                    float a = i * MathF.Tau / around, b = (i + 1) * MathF.Tau / around;
                    foreach (var (from, to, mat) in new[] { (0f, 0.55f, _felt), (0.55f, 0.92f, _felt), (0.92f, 1f, braid ? _goldBraid : _felt) })
                        m.Quad(mat, Brim(a, from), Brim(b, from), Brim(b, to), Brim(a, to), Vector3.Up);
                }
                Skull(m, new Vector3(0f, 0.068f, 0.152f), 1f);
                mesh = m.Build();
                if (braid) _tricornBraided = mesh; else _tricorn = mesh;
            }
            return new MeshInstance3D { Mesh = mesh };
        }

        /// <summary>The skull over two crossed bones of the pirates' flag.</summary>
        private static void Skull(MeshSculpt m, Vector3 at, float size)
        {
            Vector3 P(float x, float y, float z = 0f) => at + new Vector3(x, y, z) * size;
            m.Beam(_bone, P(-0.040f, -0.034f), P(0.040f, 0.010f), 0.010f * size, 0.008f * size);
            m.Beam(_bone, P(0.040f, -0.034f), P(-0.040f, 0.010f), 0.010f * size, 0.008f * size);
            m.Turn(_bone, P(0f, -0.004f, 0.006f), 12, new Vector2(0.012f * size, 0f), new Vector2(0.025f * size, 0.016f * size),
                new Vector2(0.022f * size, 0.034f * size), new Vector2(0.001f, 0.044f * size));
            foreach (float side in new[] { -1f, 1f })
                m.Box(_felt, P(side * 0.009f, 0.016f, 0.030f), new Vector3(0.008f, 0.008f, 0.004f) * size);
        }

        /// <summary>The commodore's two-cornered hat, worn across, with its gold edge and cockade.</summary>
        public static MeshInstance3D Bicorn()
        {
            PirateMaterials();
            if (_bicorn == null)
            {
                var m = new MeshSculpt();
                m.Turn(_felt, Vector3.Zero, 24, new Vector2(0.148f, 0f), new Vector2(0.13f, 0.07f), new Vector2(0.001f, 0.10f));
                const int along = 28;
                static float Height(float u) => 0.205f * MathF.Sqrt(MathF.Max(0f, 1f - u * u * 0.94f));
                foreach (float face in new[] { 1f, -1f })
                    for (int i = 0; i < along; i++)
                    {
                        float u = -1f + 2f * i / along, v = -1f + 2f * (i + 1) / along;
                        Vector3 Low(float t) => new(t * 0.34f, -0.012f * (1f - t * t), face * 0.135f * (1f - t * t * 0.82f));
                        Vector3 Top(float t) => new(t * 0.34f, Height(t), face * 0.030f * (1f - t * t));
                        Vector3 Under(float t) => Low(t).Lerp(Top(t), 0.84f);
                        m.Quad(_felt, Low(u), Low(v), Under(v), Under(u), new Vector3(0f, 0.3f, face));
                        m.Quad(_goldBraid, Under(u), Under(v), Top(v), Top(u), new Vector3(0f, 0.3f, face));
                    }
                m.Turn(_goldBraid, new Vector3(0f, 0.075f, 0.128f), 12, new Vector2(0.034f, 0f), new Vector2(0.001f, 0.012f));
                Skull(m, new Vector3(0f, 0.082f, 0.135f), 0.85f);
                _bicorn = m.Build();
            }
            return new MeshInstance3D { Mesh = _bicorn };
        }

        /// <summary>A kerchief tied round the head, with its knot and two ends behind one ear.</summary>
        public static MeshInstance3D Bandana(Color color)
        {
            PirateMaterials();
            var cloth = Matte(color, 0.85f);
            var m = new MeshSculpt();
            m.Turn(cloth, Vector3.Zero, 28, new Vector2(0.158f, -0.035f), new Vector2(0.160f, 0.03f), new Vector2(0.138f, 0.095f),
                new Vector2(0.080f, 0.140f), new Vector2(0.001f, 0.155f));
            var knot = new Vector3(0.135f, -0.01f, -0.095f);
            m.Turn(cloth, knot - new Vector3(0f, 0.03f, 0f), 10, new Vector2(0.001f, 0f), new Vector2(0.034f, 0.022f), new Vector2(0.001f, 0.055f));
            foreach (var (dx, dz, long_) in new[] { (0.055f, -0.03f, 0.17f), (0.02f, -0.06f, 0.13f) })
            {
                Vector3 tip = knot + new Vector3(dx, -long_, dz);
                m.Quad(cloth, knot + new Vector3(-0.012f, 0f, 0f), knot + new Vector3(0.016f, 0f, 0f), tip + new Vector3(0.034f, 0f, 0f), tip, Vector3.Back);
            }
            return new MeshInstance3D { Mesh = m.Build() };
        }

        /// <summary>A cutlass held at the grip, the curved blade upwards.</summary>
        public static MeshInstance3D Cutlass()
        {
            PirateMaterials();
            if (_cutlass == null)
            {
                var m = new MeshSculpt();
                m.Turn(_leather, new Vector3(0f, -0.075f, 0f), 12, new Vector2(0.019f, 0f), new Vector2(0.021f, 0.07f), new Vector2(0.018f, 0.135f));
                m.Turn(_brassPlate, new Vector3(0f, -0.105f, 0f), 12, new Vector2(0.001f, 0f), new Vector2(0.026f, 0.016f), new Vector2(0.018f, 0.032f));
                m.Turn(_brassPlate, new Vector3(0f, 0.062f, 0f), 16, new Vector2(0.001f, 0f), new Vector2(0.058f, 0.004f), new Vector2(0.058f, 0.016f), new Vector2(0.001f, 0.02f));
                // the knuckle bow
                Vector3[] bow = { new(0f, 0.068f, 0.052f), new(0f, 0.02f, 0.066f), new(0f, -0.045f, 0.056f), new(0f, -0.092f, 0.014f) };
                for (int i = 0; i < bow.Length - 1; i++) m.Beam(_brassPlate, bow[i], bow[i + 1], 0.016f, 0.008f);
                const int cuts = 14;
                static (Vector3 back, Vector3 edge) Blade(float t)
                {
                    float width = t < 0.80f ? 0.052f + 0.026f * t : 0.0728f * MathF.Max(0f, 1f - (t - 0.80f) / 0.20f);
                    var back = new Vector3(0f, 0.082f + t * 0.66f, 0.018f - 0.13f * t * t);
                    return (back, back + new Vector3(0f, 0f, width));
                }
                for (int i = 0; i < cuts; i++)
                {
                    var (b0, e0) = Blade((float)i / cuts);
                    var (b1, e1) = Blade((i + 1f) / cuts);
                    foreach (float side in new[] { 1f, -1f })
                    {
                        var out_ = new Vector3(side * 0.005f, 0f, 0f);
                        m.Quad(_steel, b0 + out_, b1 + out_, e1, e0, new Vector3(side, 0f, 0f));
                    }
                    m.Quad(_steel, b0 + new Vector3(0.005f, 0f, 0f), b1 + new Vector3(0.005f, 0f, 0f), b1 - new Vector3(0.005f, 0f, 0f), b0 - new Vector3(0.005f, 0f, 0f), new Vector3(0f, 0f, -1f));
                }
                _cutlass = m.Build();
            }
            return new MeshInstance3D { Mesh = _cutlass };
        }

        /// <summary>The cat of nine tails of the Frustatore.</summary>
        public static MeshInstance3D Whip()
        {
            PirateMaterials();
            if (_whip == null)
            {
                var m = new MeshSculpt();
                m.Turn(_leather, new Vector3(0f, -0.12f, 0f), 12, new Vector2(0.001f, 0f), new Vector2(0.027f, 0.02f), new Vector2(0.021f, 0.08f), new Vector2(0.024f, 0.20f));
                for (int tail = 0; tail < 9; tail++)
                {
                    float a = tail * MathF.Tau / 9f, reach = 0.20f + 0.07f * (tail % 3);
                    Vector3 last = new(0f, 0.08f, 0f);
                    for (int k = 1; k <= 8; k++)
                    {
                        float t = k / 8f;
                        // up out of the grip, then falling under its own weight
                        var next = new Vector3(MathF.Cos(a) * reach * t, 0.08f + 0.26f * t - 0.82f * t * t, MathF.Sin(a) * reach * t + 0.05f * t);
                        m.Beam(_leather, last, next, 0.009f, 0.009f);
                        last = next;
                    }
                    m.Turn(_leather, last - new Vector3(0f, 0.012f, 0f), 8, new Vector2(0.001f, 0f), new Vector2(0.014f, 0.012f), new Vector2(0.001f, 0.024f));
                }
                _whip = m.Build();
            }
            return new MeshInstance3D { Mesh = _whip };
        }

        /// <summary>A broad sash round the waist with a big brass buckle; x and z are the waist's half widths.</summary>
        public static MeshInstance3D Sash(Color color, float x, float z)
        {
            PirateMaterials();
            var cloth = Matte(color, 0.8f);
            var m = new MeshSculpt();
            const int around = 40;
            for (int i = 0; i < around; i++)
            {
                float a = i * MathF.Tau / around, b = (i + 1) * MathF.Tau / around;
                Vector3 At(float angle, float y, float grow) => new(MathF.Sin(angle) * (x + grow), y, MathF.Cos(angle) * (z + grow));
                var out_ = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
                m.Quad(cloth, At(a, -0.055f, 0f), At(b, -0.055f, 0f), At(b, 0f, 0.012f), At(a, 0f, 0.012f), out_);
                m.Quad(cloth, At(a, 0f, 0.012f), At(b, 0f, 0.012f), At(b, 0.055f, 0f), At(a, 0.055f, 0f), out_);
            }
            var buckle = new Vector3(0f, 0f, z + 0.018f);
            m.Box(_brassPlate, buckle, new Vector3(0.095f, 0.085f, 0.012f));
            m.Box(cloth, buckle + new Vector3(0f, 0f, 0.008f), new Vector3(0.05f, 0.042f, 0.004f));
            return new MeshInstance3D { Mesh = m.Build() };
        }

        public static MeshInstance3D Epaulette()
        {
            PirateMaterials();
            if (_epaulette == null)
            {
                var m = new MeshSculpt();
                m.Turn(_goldBraid, Vector3.Zero, 20, new Vector2(0.092f, 0f), new Vector2(0.078f, 0.022f), new Vector2(0.001f, 0.032f));
                for (int i = 0; i < 20; i++)
                {
                    float a = i * MathF.Tau / 20f;
                    var rim = new Vector3(MathF.Cos(a) * 0.087f, 0.004f, MathF.Sin(a) * 0.087f);
                    m.Beam(_goldBraid, rim, rim * 1.12f + new Vector3(0f, -0.062f, 0f), 0.010f, 0.010f);
                }
                _epaulette = m.Build();
            }
            return new MeshInstance3D { Mesh = _epaulette };
        }

        /// <summary>A long feather sweeping back from a hat.</summary>
        public static MeshInstance3D Feather(Color color)
        {
            PirateMaterials();
            var plume = Matte(color, 0.9f);
            var m = new MeshSculpt();
            const int cuts = 14;
            static (Vector3 spine, float half) At(float t) =>
                (new Vector3(0.05f * t, 0.19f * MathF.Sin(t * MathF.PI * 0.72f), -0.36f * t), 0.010f + 0.055f * MathF.Sin(t * MathF.PI * 0.92f));
            for (int i = 0; i < cuts; i++)
            {
                var (a, ha) = At((float)i / cuts);
                var (b, hb) = At((i + 1f) / cuts);
                m.Quad(plume, a + Vector3.Up * ha, b + Vector3.Up * hb, b - Vector3.Up * hb * 0.5f, a - Vector3.Up * ha * 0.5f, Vector3.Right);
            }
            return new MeshInstance3D { Mesh = m.Build() };
        }

        /// <summary>The ship's lantern that flies in place of the vigil: the same size, the same eye to shoot at.</summary>
        private partial class LanternBody : CreatureBody
        {
            private static ArrayMesh _frame, _glass, _flame, _iris, _rope;
            private static StandardMaterial3D _pane, _fire, _heart, _eye, _hemp;

            private readonly Node3D _body, _flameNode, _irisNode;
            private readonly Node3D[] _ropes = new Node3D[3];
            private readonly MeshInstance3D[] _lit = new MeshInstance3D[3];
            private readonly OmniLight3D _light;
            private float _beat;

            public LanternBody(EnemyRig rig) : base(rig)
            {
                Sculpt();
                _body = new Node3D { Position = new Vector3(0f, 0.45f, 0f) };
                AddChild(_body);
                _body.AddChild(new MeshInstance3D { Mesh = _frame });
                _body.AddChild(new MeshInstance3D { Mesh = _glass });
                _flameNode = _lit[0] = new MeshInstance3D { Mesh = _flame, Position = new Vector3(0f, -0.11f, 0f) };
                _irisNode = _lit[1] = new MeshInstance3D { Mesh = _iris, Position = new Vector3(0f, 0.025f, 0.123f) };
                _body.AddChild(_flameNode);
                _body.AddChild(_irisNode);
                for (int i = 0; i < 3; i++)
                {
                    float a = i * MathF.Tau / 3f + 1.2f;
                    _ropes[i] = new MeshInstance3D { Mesh = _rope, Position = new Vector3(MathF.Sin(a) * 0.09f, -0.21f, MathF.Cos(a) * 0.09f) };
                    _body.AddChild(_ropes[i]);
                }
                _light = new OmniLight3D { LightColor = new Color(1f, 0.62f, 0.24f), LightEnergy = 0.9f, OmniRange = 3.2f };
                _body.AddChild(_light);
            }

            protected override void Animate(float dt)
            {
                _beat += dt * (Rig.IsAwake ? 5.5f : 2.5f);
                float t = _beat + Rig.Phase;
                if (Rig.IsDead)
                {
                    _lit[0].MaterialOverride = _lit[1].MaterialOverride = Dark;
                    _light.LightEnergy = 0f;
                    _body.Basis = Euler(0f, 0f, 55f) * Basis.FromScale(new Vector3(1f, 0.8f, 1f));
                    return;
                }
                float lunge = Rig.LungeTime;
                float attack = lunge >= 0f ? Tension(lunge) : 0f;
                _body.Basis = Euler((lunge >= 0f ? Pitch(lunge) : 0f) + MathF.Sin(t * 0.5f) * 4f, 0f, MathF.Sin(t * 0.7f) * 6f);
                float flutter = 1f + 0.12f * MathF.Sin(Clock * 17f) + attack * 0.8f;
                _flameNode.Basis = Euler(MathF.Sin(t) * 4f, 0f, MathF.Sin(Clock * 11f) * 5f) * Basis.FromScale(new Vector3(1f + attack * 0.4f, flutter, 1f + attack * 0.4f));
                _irisNode.Scale = Vector3.One * (1f + attack * 0.45f);
                _light.LightEnergy = 0.9f + attack * 1.6f + 0.08f * MathF.Sin(Clock * 13f);
                for (int i = 0; i < 3; i++)
                    _ropes[i].Basis = Euler(MathF.Sin(t * 0.8f + i * 2f) * 11f, 0f, MathF.Cos(t * 0.6f + i) * 9f);
            }

            private static void Sculpt()
            {
                if (_frame != null) return;
                PirateMaterials();
                _pane = new StandardMaterial3D
                {
                    AlbedoColor = new Color(1f, 0.72f, 0.32f, 0.16f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.08f,
                    EmissionEnabled = true, Emission = new Color(1f, 0.55f, 0.16f), EmissionEnergyMultiplier = 0.25f
                };
                _fire = Glow(new Color(1f, 0.42f, 0.06f), 2.4f);
                _heart = Glow(new Color(1f, 0.84f, 0.46f), 4f);
                _eye = Glow(new Color(1f, 0.64f, 0.24f), 1.6f);
                _hemp = Matte(new Color(0.46f, 0.36f, 0.20f), 0.95f);

                var frame = new MeshSculpt();
                frame.Turn(_brassPlate, Vector3.Zero, 24, new Vector2(0.001f, 0.285f), new Vector2(0.050f, 0.275f), new Vector2(0.062f, 0.235f),
                    new Vector2(0.176f, 0.196f), new Vector2(0.176f, 0.168f), new Vector2(0.150f, 0.162f));
                frame.Turn(_brassPlate, Vector3.Zero, 24, new Vector2(0.150f, -0.162f), new Vector2(0.170f, -0.172f), new Vector2(0.170f, -0.196f),
                    new Vector2(0.070f, -0.218f), new Vector2(0.001f, -0.222f));
                frame.Turn(_brassPlate, Vector3.Zero, 24, new Vector2(0.151f, -0.012f - 0.105f), new Vector2(0.162f, -0.105f), new Vector2(0.151f, 0.012f - 0.105f));
                for (int i = 0; i < 6; i++)
                {
                    float a = i * MathF.Tau / 6f + MathF.PI / 6f;
                    var post = new Vector3(MathF.Sin(a) * 0.153f, 0f, MathF.Cos(a) * 0.153f);
                    frame.Beam(_brassPlate, post + new Vector3(0f, -0.17f, 0f), post + new Vector3(0f, 0.17f, 0f), 0.017f, 0.017f);
                }
                frame.Ring(_brassPlate, new Vector3(0f, 0.325f, 0f), 0.052f, 0.010f);
                frame.Turn(_brassPlate, new Vector3(0f, -0.14f, 0f), 12, new Vector2(0.05f, -0.022f), new Vector2(0.03f, 0.0f), new Vector2(0.022f, 0.028f));
                _frame = frame.Build();

                var glass = new MeshSculpt();
                glass.Turn(_pane, Vector3.Zero, 24, new Vector2(0.142f, -0.165f), new Vector2(0.142f, 0.165f));
                _glass = glass.Build();

                var flame = new MeshSculpt();
                flame.Turn(_fire, Vector3.Zero, 16, new Vector2(0.006f, 0f), new Vector2(0.034f, 0.03f), new Vector2(0.042f, 0.075f),
                    new Vector2(0.030f, 0.13f), new Vector2(0.013f, 0.185f), new Vector2(0.001f, 0.225f));
                flame.Turn(_heart, new Vector3(0f, 0.008f, 0f), 12, new Vector2(0.004f, 0f), new Vector2(0.020f, 0.034f), new Vector2(0.011f, 0.085f), new Vector2(0.001f, 0.125f));
                _flame = flame.Build();

                var iris = new MeshSculpt();
                iris.Ring(_eye, Vector3.Zero, 0.040f, 0.010f);
                iris.Ring(_eye, Vector3.Zero, 0.012f, 0.009f);
                _iris = iris.Build();

                var rope = new MeshSculpt();
                Vector3 last = Vector3.Zero;
                for (int k = 1; k <= 7; k++)
                {
                    var next = new Vector3(0.016f * MathF.Sin(k * 1.4f), -0.062f * k, 0.012f * MathF.Cos(k * 1.1f));
                    rope.Beam(_hemp, last, next, 0.016f, 0.016f);
                    last = next;
                }
                rope.Turn(_hemp, last - new Vector3(0f, 0.045f, 0f), 8, new Vector2(0.001f, 0f), new Vector2(0.024f, 0.012f), new Vector2(0.012f, 0.045f));
                _rope = rope.Build();
            }
        }
    }
}
