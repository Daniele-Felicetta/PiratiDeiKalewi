using System;
using System.Collections.Generic;
using Godot;

namespace DesertPrototype
{
    /// <summary>
    /// The FBX files carry material names but no textures: in Unity the importers assign them by name (ArmiImport,
    /// SurvivorImport, MonacoImport, AbateImport, MedusaImport, OcchioImport, ManiImport and TorreBuilder's furniture
    /// table). This is the same table, applied to every model <c>AssetLoader</c> instantiates.
    /// Unity's masks (red metal, green occlusion, alpha smoothness) feed metal and occlusion; roughness is one value
    /// per set, close to the average of its mask.
    /// </summary>
    public static class DesertModelMaterials
    {
        private const string Models = "res://assets/Models/";
        private const string Hotel = "res://assets/Textures/Hotel/";
        private static readonly Dictionary<string, Material> Cache = new(StringComparer.Ordinal);

        public static void Dress(string resPath, Node node)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
            {
                if (PryingEyes.Edition.Pirate && mi.Name == "corpo" && resPath.EndsWith("/tu_turibolo.fbx", StringComparison.Ordinal))
                    DesertPirateProps.TrimCross(mi);
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    string name = mi.Mesh.SurfaceGetMaterial(s)?.ResourceName;
                    if (string.IsNullOrEmpty(name)) continue;
                    // Blender names a second copy of a material "name.001"
                    int dot = name.LastIndexOf('.');
                    if (dot > 0 && int.TryParse(name.AsSpan(dot + 1), out _)) name = name.Substring(0, dot);

                    string key = resPath + "|" + name;
                    if (!Cache.TryGetValue(key, out Material mat)) Cache[key] = mat = Make(resPath, name);
                    if (mat != null) mi.SetSurfaceOverrideMaterial(s, mat);
                }
            }
            foreach (Node child in node.GetChildren()) Dress(resPath, child);
        }

        private static Material Make(string path, string name)
        {
            bool In(string folder) => path.StartsWith(Models + folder + "/", StringComparison.Ordinal);
            if (In("Armi")) return Weapon(path.GetFile().GetBaseName(), name);
            if (In("Mani")) return Glove(name);
            if (In("Survivors") || In("Gunmen") || In("Haulers")) return Person(path.GetBaseDir(), name);
            if (In("Monaco") || In("Abate")) return Cultist(In("Abate"), name);
            if (In("Medusa")) return Jellyfish(name);
            if (In("Occhio")) return Eyeball(name);
            if (In("Temi")) return Accessory(name);
            return name.StartsWith("A_", StringComparison.Ordinal) ? Furniture(name) : null;
        }

        // ------------------------------------------------------------------ building blocks
        private static Texture2D Find(string stem)
        {
            foreach (var ext in new[] { ".png", ".jpg" })
                if (ResourceLoader.Exists(stem + ext)) return GodotKit.AssetLoader.Load<Texture2D>(stem + ext);
            return null;
        }

        private static readonly Dictionary<string, Texture2D> RoughnessCache = new(StringComparer.Ordinal);

        private const int MaxRoughnessDim = 512;

        /// <summary>Unity packs Smoothness in mask.a; Godot wants Roughness = 1 - mask.a. Inverted once per mask texture.</summary>
        private static Texture2D RoughnessFromMask(Texture2D mask)
        {
            string key = mask?.ResourcePath ?? "";
            if (string.IsNullOrEmpty(key)) return null;
            if (RoughnessCache.TryGetValue(key, out Texture2D cached)) return cached;
            using Image src = mask.GetImage();
            if (src == null) return null;
            if (src.IsCompressed()) src.Decompress();
            int w = src.GetWidth(), h = src.GetHeight();
            if (w <= 0 || h <= 0) return null;
            if (w > MaxRoughnessDim || h > MaxRoughnessDim)
            {
                float scale = (float)MaxRoughnessDim / Math.Max(w, h);
                w = Math.Max(1, (int)MathF.Round(w * scale));
                h = Math.Max(1, (int)MathF.Round(h * scale));
                src.Resize(w, h, Image.Interpolation.Bilinear);
            }
            if (src.GetFormat() != Image.Format.Rgba8)
                src.Convert(Image.Format.Rgba8);
            byte[] rgba = src.GetData();
            int count = w * h;
            byte[] rough = new byte[count];
            for (int i = 0; i < count; i++)
                rough[i] = (byte)(255 - rgba[i * 4 + 3]);
            using Image dst = Image.CreateFromData(w, h, false, Image.Format.L8, rough);
            dst.GenerateMipmaps();
            Texture2D tex = ImageTexture.CreateFromImage(dst);
            RoughnessCache[key] = tex;
            return tex;
        }

        /// <summary>Textured material from stem_{base,normal,mask}; null (keep the FBX one) without the base texture.</summary>
        private static StandardMaterial3D Pbr(string stem, Color tint, float roughness, bool metalMask = true, bool occlusion = false, string albedoStem = null)
        {
            Texture2D albedo = Find((albedoStem ?? stem) + "_base");
            if (albedo == null) return null;
            var m = new StandardMaterial3D { AlbedoTexture = albedo, AlbedoColor = tint, Roughness = roughness };
            Texture2D normal = Find(stem + "_normal");
            if (normal != null) { m.NormalEnabled = true; m.NormalTexture = normal; }
            Texture2D mask = metalMask ? Find(stem + "_mask_unity") ?? Find(stem + "_mask") : null;
            if (mask != null)
            {
                m.Metallic = 1f;
                m.MetallicTexture = mask;
                m.MetallicTextureChannel = BaseMaterial3D.TextureChannel.Red;
                Texture2D roughTex = RoughnessFromMask(mask);
                if (roughTex != null)
                {
                    m.Roughness = 1f;
                    m.RoughnessTexture = roughTex;
                    m.RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Red;
                }
                if (occlusion)
                {
                    m.AOEnabled = true;
                    m.AOTexture = mask;
                    m.AOTextureChannel = BaseMaterial3D.TextureChannel.Green;
                }
            }
            return m;
        }

        private static StandardMaterial3D Flat(Color color, float roughness, float metallic = 0f)
            => new() { AlbedoColor = color, Roughness = roughness, Metallic = metallic };

        // a leaf seen from under the lamp it hides is lit through, not a black cut-out
        private static StandardMaterial3D LetsLightThrough(StandardMaterial3D m, Color through)
        {
            m.BacklightEnabled = true;
            m.Backlight = through;
            return m;
        }

        private static StandardMaterial3D Glass(Color color)
            => new() { AlbedoColor = color, Roughness = 0.04f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };

        /// <summary>Unity's emission colours are linear HDR: Godot wants the same colour in sRGB plus an energy.</summary>
        private static StandardMaterial3D Glow(StandardMaterial3D m, Color linear, float energy, string texture = null)
        {
            if (m == null) return null;
            m.EmissionEnabled = true;
            m.Emission = linear.LinearToSrgb();
            m.EmissionEnergyMultiplier = energy;
            Texture2D map = texture != null ? Find(texture) : null;
            if (map != null)
            {
                m.EmissionTexture = map;
                m.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply;
            }
            return m;
        }

        private static StandardMaterial3D Translucent(StandardMaterial3D m, bool twoSided)
        {
            if (m == null) return null;
            m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            if (twoSided) m.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            return m;
        }

        // ------------------------------------------------------------------ families
        private static Material Weapon(string id, string name) => name switch
        {
            "W_vetro" => Glass(new Color(0.55f, 0.72f, 0.80f, 0.09f)),
            "W_emit" => Glow(Flat(Colors.Black, 0.7f), new Color(0.05f, 1f, 0.10f), 1.3f),
            "W_emit_ambra" => Glow(Flat(Colors.Black, 0.7f), new Color(1f, 0.24f, 0.01f), 1.3f),
            "W_retino" => Glass(new Color(1f, 0f, 0f, 0f)),   // the combat controller draws its own aiming dot
            _ when name.StartsWith("A_", StringComparison.Ordinal) => Pbr(Models + "Armi/" + id, Colors.White, 0.48f, occlusion: true),
            _ => null
        };

        private static Material Glove(string name) => name switch
        {
            "G_guanto" => Pbr(Hotel + "guanto", new Color(0.31f, 0.275f, 0.25f), 0.90f, metalMask: false),
            "G_manica" => Pbr(Hotel + "giacca", new Color(0.58f, 0.555f, 0.515f), 0.91f, metalMask: false),
            "G_rinforzo" => Pbr(Hotel + "rinforzo", new Color(0.16f, 0.16f, 0.17f), 0.95f, metalMask: false),
            _ => null
        };

        private static Material Person(string dir, string name)
        {
            string group = name.Substring(name.LastIndexOf('_') + 1);
            float roughness = group switch
            {
                "eyes" => 0.10f, "hair" => 0.45f, "outfit" => 0.72f, "skin" => 0.55f, "armor" => 0.45f, _ => 0.35f
            };
            StandardMaterial3D m = Pbr($"{dir}/Textures/{name}", Colors.White, roughness);
            return group == "glow" ? Glow(m, Colors.White, 2f, $"{dir}/Textures/{name}_base") : m;
        }

        private static Material Cultist(bool abbot, string name)
        {
            const string monk = Models + "Monaco/Textures/monaco_";
            const string abate = Models + "Abate/Textures/abate_";
            return name switch
            {
                "M_stoffa" => abbot ? Pbr(abate + "stoffa", Colors.White, 0.62f) : Pbr(monk + "stoffa", new Color(2.20f, 1.15f, 1.45f), 0.75f),
                "M_stoffa_interno" => abbot ? Pbr(abate + "stoffa", new Color(0.5f, 0.5f, 0.5f), 0.62f) : Pbr(monk + "stoffa", new Color(0.677f, 0.363f, 0.479f), 0.75f),
                "M_fibre" => Pbr(monk + "stoffa", new Color(2.708f, 1.339f, 1.581f), 0.75f),
                "M_pelle" => Pbr(monk + "pelle", Colors.White, 0.45f),
                "M_volto" => Pbr(monk + "volto", Colors.White, 0.47f),
                "M_legno" => Pbr(monk + "legno", Colors.White, 0.30f),
                "M_sottoveste" => Pbr(monk + "sottoveste", Colors.White, 0.69f),
                "M_metallo" => Pbr(monk + "metallo", Colors.White, 0.62f),
                "M_occhio" => abbot ? Pbr(monk + "occhio", new Color(1.0f, 0.52f, 0.46f), 0.10f)
                                    : Pbr(monk + "occhio", Colors.White, 0.21f, albedoStem: monk + "iride"),
                "M_occhietto" => abbot ? Glow(Flat(new Color(0.5f, 0.2f, 0.04f), 0.1f), new Color(1f, 0.52f, 0.12f), 3f)
                                       : Glow(Flat(new Color(0.08f, 0.25f, 0.55f), 0.1f), new Color(0.075f, 0.39f, 1f), 5.2f),
                "M_oro" => Glow(Pbr(abate + "oro", Colors.White, 0.46f), new Color(0.05f, 0.032f, 0.008f), 1f),
                _ => null
            };
        }

        private static Material Jellyfish(string name)
        {
            const string t = "res://assets/Textures/Medusa/";
            return name switch
            {
                "M_gel" => Glow(Translucent(Pbr(t + "gel", Colors.White, 0.05f), false), new Color(0.60f, 1f, 0.45f), 0.55f, t + "gel_emiss"),
                "M_cappa" => Translucent(Pbr(t + "cappa", Colors.White, 0.20f), true),
                "M_velo" => Translucent(Pbr(t + "velo", Colors.White, 0.15f), true),
                "M_carne" => Glow(Pbr(t + "carne", Colors.White, 0.30f), new Color(0.04f, 0.02f, 0.02f), 1f),
                "M_interno" => Glow(Translucent(Pbr(t + "interno", Colors.White, 0.10f), true), new Color(0.55f, 1f, 0.18f), 1.1f, t + "interno_emiss"),
                "M_denti" => Pbr(t + "dente", Colors.White, 0.15f),
                "M_luce" => Glow(Pbr(t + "luce", Colors.White, 0.30f), new Color(0.62f, 1f, 0.16f), 1.8f, t + "luce_emiss"),
                _ => null
            };
        }

        private static Material Eyeball(string name)
        {
            const string t = "res://assets/Textures/Occhio/";
            return name switch
            {
                "M_occhio" => Glow(Pbr(t + "occhio", Colors.White, 0.15f, occlusion: true), Colors.White, 0.7f, t + "occhio_emiss"),
                "M_carne" => Glow(Pbr(t + "carne", Colors.White, 0.35f, occlusion: true), new Color(0.035f, 0.035f, 0.04f), 1f),
                "M_bordo" => Flat(new Color(0.36f, 0.05f, 0.06f), 0.18f),
                "M_cornea" => Glass(new Color(0.05f, 0.05f, 0.06f, 0.07f)),
                _ => null
            };
        }

        /// <summary>The theme monks' accessories: flat colours (Unity's smoothness turned into roughness).</summary>
        private static Material Accessory(string name) => name switch
        {
            "A_acciaio" => Flat(new Color(0.62f, 0.64f, 0.66f), 0.28f, 1f),
            "A_legno_scuro" => Flat(new Color(0.075f, 0.045f, 0.03f), 0.48f),
            "A_ottone" => Flat(new Color(0.72f, 0.52f, 0.17f), 0.32f, 1f),
            "A_oro" => Flat(new Color(0.80f, 0.60f, 0.22f), 0.22f, 1f),
            "A_gomma" => Flat(new Color(0.03f, 0.03f, 0.035f), 0.65f),
            "A_seta_nera" => Flat(new Color(0.02f, 0.02f, 0.026f), 0.22f),
            "A_nastro" => Flat(new Color(0.30f, 0.03f, 0.045f), 0.38f),
            "A_porcellana" => Flat(new Color(0.82f, 0.80f, 0.74f), 0.12f),
            "A_stoffa_bianca" => Flat(new Color(0.80f, 0.80f, 0.76f), 0.85f),
            "A_plastica" => Flat(new Color(0.78f, 0.84f, 0.78f), 0.28f),
            "A_specchio" => Flat(new Color(0.55f, 0.58f, 0.60f), 0.05f, 1f),
            "A_cuoio" => Flat(new Color(0.30f, 0.15f, 0.07f), 0.58f),
            "A_luce_calda" => Glow(Flat(new Color(0.5f, 0.3f, 0.1f), 0.6f), new Color(1f, 0.55f, 0.18f), 2.2f),
            "A_luce_fredda" => Glow(Flat(new Color(0.8f, 0.9f, 0.95f), 0.6f), new Color(0.8f, 0.95f, 1f), 3f),
            "A_luce_verde" => Glow(Flat(new Color(0.06f, 0.22f, 0.05f), 0.5f), new Color(0.35f, 1f, 0.2f), 1.1f),
            _ => null
        };

        /// <summary>The furniture material of that name, for what is drawn by hand: lamps, curtains, signs.</summary>
        internal static Material Role(string name)
        {
            string key = "|" + name;
            if (!Cache.TryGetValue(key, out Material mat))
                Cache[key] = mat = Furniture(name) ?? Flat(new Color(0.30f, 0.24f, 0.18f), 0.8f);
            return mat;
        }

        private static Material Furniture(string name)
        {
            Material Set(string set, Color tint, float roughness, float metallic = 0f)
            {
                StandardMaterial3D m = Pbr(Hotel + set, tint, roughness, metalMask: false);
                if (m != null) m.Metallic = metallic;
                return m;
            }
            Material Light(Color dark, Color emission) => Glow(Flat(dark, 0.8f), emission, 1f);

            return name switch
            {
                "A_velluto_v" => Set("velluto", new Color(0.20f, 0.37f, 0.34f), 0.90f),
                "A_velluto" => Set("velluto", new Color(0.46f, 0.15f, 0.20f), 0.90f),
                "A_tessuto" => Set("velluto", new Color(0.34f, 0.08f, 0.10f), 0.90f),
                "A_lenzuolo" => Set("velluto", new Color(0.62f, 0.60f, 0.54f), 0.85f),
                "A_seta" => Set("velluto", new Color(0.24f, 0.05f, 0.32f), 0.60f),
                "A_panno" => Set("velluto", new Color(0.055f, 0.048f, 0.055f), 0.90f),
                "A_noce" => Set("noce", Colors.White, 0.45f),
                "A_legno" => Set("noce", new Color(0.55f, 0.52f, 0.50f), 0.55f),
                "A_ottone" or "A_oro" => Set("ottone", Colors.White, 0.35f, 1f),
                "A_canne" => Set("ottone", new Color(0.80f, 0.78f, 0.70f), 0.45f, 1f),
                "A_acciaio" => Set("acciaio", Colors.White, 0.40f, 1f),
                "A_marmo" => Set("marmo_bianco", Colors.White, 0.28f),
                "A_cuoio" => Set("cuoio", Colors.White, 0.60f),
                "A_pietra" => Set("pietra_massello", new Color(1.10f, 1.05f, 0.98f), 0.90f),
                "A_basalto" => Set("pietra_massello", new Color(0.46f, 0.48f, 0.55f), 0.90f),
                "A_ruggine" => Set("ruggine", Colors.White, 0.80f),
                "A_ferro" => Flat(new Color(0.07f, 0.07f, 0.08f), 0.65f, 0.85f),
                "A_cera" => Flat(new Color(0.78f, 0.72f, 0.58f), 0.65f),
                "A_porcellana" => Flat(new Color(0.78f, 0.78f, 0.75f), 0.20f),
                "A_osso" => Flat(new Color(0.62f, 0.58f, 0.48f), 0.70f),
                "A_lacca" => Flat(new Color(0.02f, 0.02f, 0.025f), 0.15f, 0.1f),
                "A_gomma" => Flat(new Color(0.03f, 0.03f, 0.035f), 0.65f),
                "A_specchio" => Flat(new Color(0.30f, 0.34f, 0.36f), 0.10f, 1f),
                "A_cartone" => Flat(new Color(0.58f, 0.44f, 0.28f), 0.90f),
                "A_carta" => Flat(new Color(0.74f, 0.71f, 0.62f), 0.92f),
                "A_vetro" => Glass(new Color(0.55f, 0.72f, 0.80f, 0.12f)),
                "A_fiamma" => Light(new Color(0.05f, 0.03f, 0.01f), new Color(5.5f, 2.6f, 0.55f)),
                "A_fuoco" => Light(new Color(0.06f, 0.02f, 0.005f), new Color(2.4f, 0.5f, 0.05f)),
                "A_brace" => Light(new Color(0.06f, 0.02f, 0.01f), new Color(2.6f, 0.62f, 0.08f)),
                "A_neon" => Light(new Color(0.78f, 0.86f, 0.82f), new Color(2.1f, 2.5f, 2.3f)),
                "A_neon_spento" => Flat(new Color(0.52f, 0.56f, 0.53f), 0.55f),
                "A_lampadina" => Glow(Flat(new Color(0.07f, 0.06f, 0.05f), 0.4f), new Color(4f, 3.16f, 2.16f), 1f),
                "A_lampadina_spenta" => Flat(new Color(0.06f, 0.06f, 0.07f), 0.1f),
                "A_paralume" => Glow(Flat(new Color(0.30f, 0.22f, 0.14f), 0.9f), new Color(1.2f, 0.76f, 0.4f), 1f,
                    "res://assets/Textures/Lampade/paralume_luce"),
                "A_paralume_spento" => Flat(new Color(0.20f, 0.16f, 0.11f), 0.9f),
                "A_uscita" => Light(new Color(0.04f, 0.16f, 0.07f), new Color(0.25f, 2.4f, 0.55f)),
                "A_tenda" => Set("velluto", new Color(0.36f, 0.05f, 0.07f), 0.70f),
                "A_tenda_nera" => Set("velluto", new Color(0.045f, 0.045f, 0.05f), 0.70f),
                "A_scuro" => Flat(new Color(0.09f, 0.11f, 0.15f), 0.50f, 0.8f),
                "A_vaso" => Set("intonaco", new Color(0.62f, 0.34f, 0.22f), 0.90f),
                "A_terra" => Flat(new Color(0.05f, 0.04f, 0.03f), 0.95f),
                "A_foglia" => LetsLightThrough(Flat(new Color(0.12f, 0.30f, 0.08f), 0.70f), new Color(0.22f, 0.34f, 0.10f)),
                "A_fondo" => Flat(new Color(0.035f, 0.075f, 0.05f), 0.80f),
                "A_quadrante" => Flat(new Color(0.78f, 0.74f, 0.62f), 0.50f),
                "A_intarsio" => Set("intarsio_banco", Colors.White, 0.57f),
                // nothing at all: the flames of what is not lit
                "A_niente" => new StandardMaterial3D
                {
                    AlbedoColor = new Color(0f, 0f, 0f, 0f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
                },
                _ => null
            };
        }
    }
}
