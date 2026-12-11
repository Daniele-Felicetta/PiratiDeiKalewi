using System;
using Godot;

namespace GodotKit
{
    public enum PickupVisualKind
    {
        Generic = 0,
        Points = 1,
        Ammo = 2,
        Medikit = 3,
        Essence = 4,
        Relic = 5,
        PowerupAmmo = 6,
        PowerupInsta = 7,
        PowerupDouble = 8,
        PowerupNuke = 9
    }

    /// <summary>
    /// Reusable glowing, bobbing world pickup with multi-part procedural silhouettes
    /// (coins, ammo crate, medikit cross, essence crystal, relic chest, powerups)
    /// and optional light column + lifetime expiration blink.
    /// </summary>
    public partial class PickupRig : Node3D
    {
        public string Label { get; set; } = "Supply";
        public float PickupRadius { get; set; } = 2.0f;
        public Color GlowColor { get; set; } = new Color(1f, 0.84f, 0.30f);
        public PickupVisualKind VisualKind { get; set; } = PickupVisualKind.Generic;
        public float LifeSeconds { get; set; } = 0f;
        public bool ShowLightBeam { get; set; } = true;
        /// <summary>Who is within reach of a point (position, radius): their id, or -1 when nobody is.</summary>
        public Func<Vector3, float, int> CollectorNear { get; set; }
        public Action<int> OnCollected { get; set; }
        public Action OnExpired { get; set; }

        private Node3D _body;
        private float _t = 0f;
        private float _age = 0f;
        private bool _collected = false;

        public override void _Ready()
        {
            _body = new Node3D { Name = "Body", Position = new Vector3(0f, 0.45f, 0f) };
            AddChild(_body);

            BuildVisual();

            if (ShowLightBeam) BuildBeam();
        }

        private const float BeamWidth = 0.22f, BeamHeight = 2.8f;
        private static ImageTexture _beamTexture;

        /// <summary>A column of soft light over what can be picked up, to find it from afar: two crossed planes that add light,
        /// brightest down the middle and fading upwards.</summary>
        private void BuildBeam()
        {
            var light = new StandardMaterial3D
            {
                AlbedoColor = new Color(GlowColor.R * 0.6f, GlowColor.G * 0.6f, GlowColor.B * 0.6f, 0.34f),
                AlbedoTexture = BeamTexture(),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                TextureRepeat = false,
                DisableFog = true
            };
            var plane = new QuadMesh { Size = new Vector2(BeamWidth, BeamHeight) };
            for (int i = 0; i < 2; i++)
                AddChild(new MeshInstance3D
                {
                    Name = "Beam" + i, Mesh = plane, MaterialOverride = light, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(0f, BeamHeight * 0.5f, 0f), Rotation = new Vector3(0f, i * Mathf.Pi * 0.5f, 0f)
                });
        }

        private static ImageTexture BeamTexture()
        {
            if (_beamTexture != null) return _beamTexture;
            const int w = 32, h = 64;
            using var image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w * 2f - 1f, v = 1f - (y + 0.5f) / h;   // v: from the ground up
                    float foot = Mathf.Clamp(v / 0.06f, 0f, 1f);
                    float a = Mathf.Exp(-u * u * 3.2f) * Mathf.Pow(1f - v, 1.6f) * (foot * foot * (3f - 2f * foot));
                    image.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            return _beamTexture = ImageTexture.CreateFromImage(image);
        }

        private void BuildVisual()
        {
            switch (VisualKind)
            {
                case PickupVisualKind.Points:
                {
                    var gold = MakeMat(new Color(1f, 0.80f, 0.24f), metallic: 0.9f, roughness: 0.22f, emit: 0.45f);
                    for (int i = 0; i < 3; i++)
                    {
                        AddPart(new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.11f, Height = 0.025f, RadialSegments = 14 },
                            gold, new Vector3(0.025f * (i - 1), 0.04f * i - 0.04f, 0.02f * (1 - i)),
                            new Vector3(0.14f * i, 0.7f * i, 0.07f * i));
                    }
                    break;
                }
                case PickupVisualKind.Ammo:
                case PickupVisualKind.PowerupAmmo:
                {
                    var box = MakeMat(new Color(0.20f, 0.23f, 0.12f), metallic: 0.1f, roughness: 0.65f, emit: 0f);
                    var brass = MakeMat(new Color(0.78f, 0.56f, 0.18f), metallic: 0.85f, roughness: 0.30f, emit: 0f);
                    var amber = MakeMat(GlowColor, metallic: 0f, roughness: 0.4f, emit: 1.8f);
                    AddPart(new BoxMesh { Size = new Vector3(0.34f, 0.18f, 0.20f) }, box, Vector3.Zero, Vector3.Zero);
                    AddPart(new BoxMesh { Size = new Vector3(0.36f, 0.025f, 0.22f) }, brass, new Vector3(0f, 0.095f, 0f), Vector3.Zero);
                    AddPart(new BoxMesh { Size = new Vector3(0.12f, 0.05f, 0.21f) }, amber, new Vector3(0f, 0.01f, 0f), Vector3.Zero);
                    break;
                }
                case PickupVisualKind.Medikit:
                {
                    var white = MakeMat(new Color(0.90f, 0.90f, 0.86f), metallic: 0f, roughness: 0.48f, emit: 0f);
                    var red = MakeMat(new Color(0.95f, 0.18f, 0.18f), metallic: 0f, roughness: 0.3f, emit: 1.6f);
                    AddPart(new BoxMesh { Size = new Vector3(0.30f, 0.20f, 0.20f) }, white, Vector3.Zero, Vector3.Zero);
                    AddPart(new BoxMesh { Size = new Vector3(0.14f, 0.045f, 0.21f) }, red, Vector3.Zero, Vector3.Zero);
                    AddPart(new BoxMesh { Size = new Vector3(0.045f, 0.14f, 0.21f) }, red, Vector3.Zero, Vector3.Zero);
                    break;
                }
                case PickupVisualKind.Essence:
                {
                    var crystal = MakeMat(GlowColor, metallic: 0.1f, roughness: 0.15f, emit: 2.2f);
                    AddPart(new BoxMesh { Size = new Vector3(0.09f, 0.26f, 0.09f) }, crystal, Vector3.Zero, new Vector3(0f, 0.78f, 0.24f));
                    AddPart(new BoxMesh { Size = new Vector3(0.06f, 0.17f, 0.06f) }, crystal, new Vector3(0.06f, -0.04f, 0.02f), new Vector3(0f, 0.35f, -0.52f));
                    AddPart(new BoxMesh { Size = new Vector3(0.05f, 0.14f, 0.05f) }, crystal, new Vector3(-0.05f, -0.05f, -0.03f), new Vector3(0.35f, 1.22f, 0.42f));
                    break;
                }
                case PickupVisualKind.Relic:
                {
                    var bronze = MakeMat(new Color(0.62f, 0.46f, 0.16f), metallic: 0.92f, roughness: 0.35f, emit: 0f);
                    var gem = MakeMat(GlowColor, metallic: 0f, roughness: 0.10f, emit: 2.4f);
                    AddPart(new BoxMesh { Size = new Vector3(0.34f, 0.17f, 0.20f) }, bronze, Vector3.Zero, Vector3.Zero);
                    AddPart(new BoxMesh { Size = new Vector3(0.36f, 0.06f, 0.14f) }, bronze, new Vector3(0f, 0.115f, 0f), Vector3.Zero);
                    AddPart(new SphereMesh { Radius = 0.075f, Height = 0.15f }, gem, new Vector3(0f, 0.22f, 0f), Vector3.Zero);
                    break;
                }
                case PickupVisualKind.PowerupInsta:
                {
                    var eye = MakeMat(new Color(0.95f, 0.12f, 0.08f), metallic: 0.2f, roughness: 0.2f, emit: 2.4f);
                    AddPart(new SphereMesh { Radius = 0.16f, Height = 0.32f }, eye, Vector3.Zero, Vector3.Zero);
                    break;
                }
                case PickupVisualKind.PowerupDouble:
                {
                    var coin = MakeMat(new Color(1f, 0.84f, 0.22f), metallic: 0.95f, roughness: 0.18f, emit: 1.6f);
                    AddPart(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.04f, RadialSegments = 16 },
                        coin, Vector3.Zero, new Vector3(Mathf.Pi * 0.5f, 0f, 0f));
                    break;
                }
                case PickupVisualKind.PowerupNuke:
                {
                    var bell = MakeMat(new Color(0.92f, 0.86f, 0.72f), metallic: 0.85f, roughness: 0.25f, emit: 1.4f);
                    AddPart(new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.20f, Height = 0.28f, RadialSegments = 14 },
                        bell, Vector3.Zero, Vector3.Zero);
                    break;
                }
                default:
                {
                    var mat = MakeMat(GlowColor, metallic: 0.3f, roughness: 0.35f, emit: 1.4f);
                    AddPart(new BoxMesh { Size = new Vector3(0.36f, 0.36f, 0.36f) }, mat, Vector3.Zero, Vector3.Zero);
                    break;
                }
            }
        }

        private void AddPart(Mesh mesh, Material mat, Vector3 pos, Vector3 rotRad)
        {
            var mi = new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = mat,
                Position = pos,
                Rotation = rotRad
            };
            _body.AddChild(mi);
        }

        private static StandardMaterial3D MakeMat(Color c, float metallic, float roughness, float emit)
        {
            return new StandardMaterial3D
            {
                AlbedoColor = emit > 0.5f ? c * 0.35f : c,
                Metallic = metallic,
                Roughness = roughness,
                EmissionEnabled = emit > 0f,
                Emission = c,
                EmissionEnergyMultiplier = emit
            };
        }

        public override void _Process(double delta)
        {
            if (_collected) return;
            float dt = (float)delta;
            _t += dt;
            _age += dt;

            if (LifeSeconds > 0f)
            {
                if (_age >= LifeSeconds)
                {
                    OnExpired?.Invoke();
                    QueueFree();
                    return;
                }
                float left = LifeSeconds - _age;
                if (left < 8f)
                    _body.Visible = (Mathf.FloorToInt(left * 8f) & 1) == 0;
            }

            if (_body != null)
            {
                _body.RotateY(dt * 1.45f);
                _body.Position = new Vector3(0f, 0.45f + Mathf.Sin(_t * 2.6f) * 0.09f, 0f);
            }

            int who = CollectorNear?.Invoke(GlobalPosition, PickupRadius) ?? -1;
            if (who >= 0)
            {
                _collected = true;
                OnCollected?.Invoke(who);
                QueueFree();
            }
        }
    }
}
