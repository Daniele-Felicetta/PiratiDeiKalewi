using System;
using System.Collections.Generic;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// The theme monks (Unity's NemiciTemiImport): a painted costume over the monk, his wooden staff replaced by
    /// rigid accessories on the 'bastone', 'testa' and 'petto' bones, and a light where one of them glows.
    /// </summary>
    public static partial class DesertEnemyLooks
    {
        private sealed record Look(string Costume, (string Piece, string Bone)[] Accessories,
            string Lamp = null, Color LampColor = default, float LampRange = 0f, float LampEnergy = 0f);

        private static readonly Dictionary<string, Look> Looks = new(StringComparer.Ordinal)
        {
            ["Maschera"] = new("maschera", new[] { ("acc_lanterna", "bastone"), ("acc_maschera", "testa") },
                "acc_lanterna_luce_calda", new Color(1f, 0.60f, 0.25f), 6f, 1.1f),
            ["Direttore"] = new("direttore", new[] { ("acc_diapason", "bastone"), ("acc_cilindro", "testa"), ("acc_farfallino", "petto") }),
            ["Infermiere"] = new("infermiere", new[] { ("acc_flebo", "bastone") },
                "acc_flebo_luce_verde", new Color(0.45f, 1f, 0.35f), 4f, 0.5f),
            ["Primario"] = new("primario", new[] { ("acc_scialitica", "testa"), ("acc_specchio", "testa"), ("acc_uncino", "bastone") },
                "acc_scialitica_luce_fredda", new Color(0.85f, 0.95f, 1f), 9f, 2.4f),
        };

        private static readonly Dictionary<string, StandardMaterial3D> Cloths = new(StringComparer.Ordinal);
        private static readonly Dictionary<(Material, Color), StandardMaterial3D> Dyed = new();
        private static StandardMaterial3D _stone, _plagueSkin, _pus, _mitreCloth, _gold;
        private static SphereMesh _lump;
        private static BoxMesh _blade;
        private static CylinderMesh _band;

        // the monk's cloth is wine red: the variants' dyes are thought over a pale one (Unity's PaleCloth)
        private static readonly Color Pale = new(5.20f / 2.20f, 4.88f / 1.15f, 4.30f / 1.45f);

        /// <summary>What to do to the body of this kind once it is in the tree, or null for a plain one.</summary>
        public static Action<Node3D> For(string kind) => PryingEyes.Edition.Pirate ? PirateFor(kind) : kind switch
        {
            "Appestato" => Plague,
            "Flagellante" => Flagellant,
            "Statua" => Petrify,
            "Cardinale" => Cardinal,
            "Medusa" => DesertJellyRig.Attach,
            _ => Looks.TryGetValue(kind, out Look look) ? visual => Dress(visual, look) : null
        };

        private static void Plague(Node3D visual)
        {
            Color cloth = new(Pale.R * 0.55f, Pale.G * 0.62f, Pale.B * 0.38f);
            Dye(visual, "stoffa", cloth);
            Dye(visual, "fibre", Pale);
            Dye(visual, "pelle", new Color(0.72f, 0.86f, 0.62f));
            Dye(visual, "volto", new Color(0.70f, 0.84f, 0.60f));

            _lump ??= new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 5 };
            _plagueSkin ??= new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.40f, 0.26f), Roughness = 0.55f };
            _pus ??= new StandardMaterial3D
            {
                AlbedoColor = new Color(0.30f, 0.45f, 0.10f),
                Roughness = 0.75f,
                EmissionEnabled = true,
                Emission = new Color(0.45f, 1f, 0.18f),
                EmissionEnergyMultiplier = 1.4f
            };
            // a swollen belly of three lumps, with sores on it and between the shoulders
            var belly = new Vector3(0f, 1.02f, 0.15f);
            Stick(visual, "spina", Lump(_plagueSkin), belly, new Vector3(0.40f, 0.44f, 0.34f));
            Stick(visual, "spina", Lump(_plagueSkin), belly + new Vector3(0.13f, 0.10f, -0.03f), new Vector3(0.26f, 0.30f, 0.24f));
            Stick(visual, "spina", Lump(_plagueSkin), belly + new Vector3(-0.15f, -0.08f, -0.02f), new Vector3(0.24f, 0.26f, 0.22f));
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.39996f;
                Vector3 p = belly + new Vector3(MathF.Cos(a) * 0.18f, MathF.Sin(a * 1.3f) * 0.20f, 0.14f + 0.05f * (i % 2));
                Stick(visual, "spina", Lump(_pus), p, Vector3.One * (0.06f + 0.05f * (i * 0.37f % 1f)));
            }
            for (int i = 0; i < 4; i++)
                Stick(visual, "petto", Lump(_pus), new Vector3(i % 2 == 0 ? -0.12f : 0.13f, 1.25f + 0.07f * i, -0.16f),
                    Vector3.One * (0.07f + 0.05f * (i * 0.61f % 1f)));
            visual.Scale *= new Vector3(1.16f, 1f, 1.16f);

            static MeshInstance3D Lump(Material m) => new() { Mesh = _lump, MaterialOverride = m };
        }

        private static void Flagellant(Node3D visual)
        {
            var red = new Color(Pale.R * 0.62f, Pale.G * 0.13f, Pale.B * 0.10f);
            Dye(visual, "stoffa", red);
            Dye(visual, "fibre", red);
            Dye(visual, "pelle", new Color(1f, 0.86f, 0.82f));
            visual.Scale *= new Vector3(0.94f, 1.03f, 0.94f);
        }

        /// <summary>All stone, a dark mossy grey so it is not taken for a monk.</summary>
        private static void Petrify(Node3D visual)
        {
            _stone ??= new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.30f, 0.26f), Roughness = 0.9f };
            Cover(visual, _stone);
            visual.AddChild(DesertCreatureModels.StatueEyes());
        }

        /// <summary>The abbot in purple, with the mitre.</summary>
        private static void Cardinal(Node3D visual)
        {
            // the abbot's habit is nearly black: the purple needs a strong factor
            Dye(visual, "stoffa", new Color(4.6f, 0.34f, 0.30f));
            Dye(visual, "sottoveste", new Color(0.95f, 0.92f, 0.86f));
            if (visual.FindChild("Skeleton3D", true, false) is not Skeleton3D skeleton) return;
            int head = skeleton.FindBone("testa");
            if (head < 0) return;
            Vector3 top = visual.GlobalTransform.AffineInverse() * (skeleton.GlobalTransform * skeleton.GetBoneGlobalRest(head).Origin)
                + new Vector3(0f, 0.30f, 0f);
            _mitreCloth ??= new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.82f, 0.74f), Roughness = 0.4f };
            _gold ??= new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.56f, 0.18f), Metallic = 0.9f, Roughness = 0.65f };
            _blade ??= new BoxMesh { Size = new Vector3(0.22f, 0.22f, 0.025f) };
            _band ??= new CylinderMesh { TopRadius = 0.105f, BottomRadius = 0.105f, Height = 0.05f, RadialSegments = 16 };
            for (int i = 0; i < 2; i++)
            {
                var blade = new MeshInstance3D { Mesh = _blade, MaterialOverride = _mitreCloth };
                var turn = Basis.FromEuler(new Vector3(Mathf.DegToRad(i == 0 ? -12f : 12f), 0f, Mathf.DegToRad(45f)));
                Stick(visual, "testa", blade, top + new Vector3(0f, 0.06f, i == 0 ? 0.035f : -0.035f), Vector3.One, turn);
            }
            Stick(visual, "testa", new MeshInstance3D { Mesh = _band, MaterialOverride = _gold }, top - new Vector3(0f, 0.05f, 0f), Vector3.One);
        }

        /// <summary>Puts a piece on a bone, at a place given around the model in its rest pose.</summary>
        private static void Stick(Node3D visual, string bone, Node3D piece, Vector3 at, Vector3 size, Basis? turn = null)
        {
            if (visual.FindChild("Skeleton3D", true, false) is not Skeleton3D skeleton) return;
            int index = skeleton.FindBone(bone);
            if (index < 0) return;
            var inModel = new Transform3D((turn ?? Basis.Identity) * Basis.FromScale(size), at);
            var ride = new BoneAttachment3D();
            skeleton.AddChild(ride);
            ride.BoneName = bone;
            ride.AddChild(piece);
            piece.Transform = skeleton.GetBoneGlobalRest(index).AffineInverse() * (skeleton.GlobalTransform.AffineInverse() * visual.GlobalTransform) * inModel;
        }

        /// <summary>Multiplies the colour of the surfaces whose material name holds <paramref name="part"/>.</summary>
        private static void Dye(Node node, string part, Color factor)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    string name = mi.Mesh.SurfaceGetMaterial(s)?.ResourceName ?? "";
                    if (!name.Contains(part, StringComparison.OrdinalIgnoreCase) || mi.GetActiveMaterial(s) is not StandardMaterial3D m) continue;
                    if (!Dyed.TryGetValue((m, factor), out StandardMaterial3D dyed))
                    {
                        dyed = (StandardMaterial3D)m.Duplicate();
                        dyed.AlbedoColor = new Color(m.AlbedoColor.R * factor.R, m.AlbedoColor.G * factor.G, m.AlbedoColor.B * factor.B, m.AlbedoColor.A);
                        Dyed[(m, factor)] = dyed;
                    }
                    mi.SetSurfaceOverrideMaterial(s, dyed);
                }
            foreach (Node child in node.GetChildren()) Dye(child, part, factor);
        }

        private static void Cover(Node node, Material with)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++) mi.SetSurfaceOverrideMaterial(s, with);
            foreach (Node child in node.GetChildren()) Cover(child, with);
        }

        private static void Dress(Node3D visual, Look look)
        {
            if (visual.FindChild("Skeleton3D", true, false) is not Skeleton3D skeleton) return;
            if (visual.FindChild("legno", true, false) is MeshInstance3D staff) staff.Visible = false;
            Costume(visual, look.Costume);

            Node3D kit = AssetLoader.InstantiateOrFallback("res://assets/Models/Temi/accessori_temi.fbx", () => null);
            if (kit == null) return;
            visual.AddChild(kit);
            foreach (var (name, bone) in look.Accessories)
            {
                int index = skeleton.FindBone(bone);
                if (index < 0 || kit.FindChild(name, true, false) is not Node3D piece) continue;
                // modelled around the monk in his rest pose: keep that place, then ride the bone
                Transform3D inSkeleton = skeleton.GlobalTransform.AffineInverse() * piece.GlobalTransform;
                var ride = new BoneAttachment3D { Name = $"{name}_su_{bone}" };
                skeleton.AddChild(ride);
                ride.BoneName = bone;
                piece.GetParent().RemoveChild(piece);
                ride.AddChild(piece);
                piece.Transform = skeleton.GetBoneGlobalRest(index).AffineInverse() * inSkeleton;
                if (look.Lamp != null && piece.FindChild(look.Lamp, true, false) is MeshInstance3D lamp)
                    lamp.AddChild(new OmniLight3D
                    {
                        LightColor = look.LampColor,
                        LightEnergy = look.LampEnergy,
                        OmniRange = look.LampRange,
                        Position = lamp.GetAabb().GetCenter()
                    });
            }
            kit.QueueFree();
        }

        private static void Costume(Node node, string costume)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
            {
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    string name = mi.Mesh.SurfaceGetMaterial(s)?.ResourceName;
                    if (name is "M_stoffa" or "M_fibre") mi.SetSurfaceOverrideMaterial(s, Cloth(costume, 1f));
                    else if (name == "M_stoffa_interno") mi.SetSurfaceOverrideMaterial(s, Cloth(costume, 0.5f));
                }
            }
            foreach (Node child in node.GetChildren()) Costume(child, costume);
        }

        private static StandardMaterial3D Cloth(string costume, float shade)
        {
            string key = costume + shade;
            if (Cloths.TryGetValue(key, out StandardMaterial3D m)) return m;
            m = new StandardMaterial3D
            {
                AlbedoTexture = AssetLoader.LoadTextureOrNull($"res://assets/Models/Temi/Textures/{costume}_stoffa_base.png"),
                AlbedoColor = new Color(shade, shade, shade),
                Roughness = 0.67f
            };
            var weave = AssetLoader.LoadTextureOrNull("res://assets/Models/Monaco/Textures/monaco_stoffa_normal.png");
            if (weave != null) { m.NormalEnabled = true; m.NormalTexture = weave; }
            return Cloths[key] = m;
        }
    }
}
