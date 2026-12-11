// The materials of the outside of the desert's buildings: the translation of Unity's FacadeKit.cs. The same textures,
// tints and generated tiles, slates, lead, shutters, glass and playbills.
using System;
using System.Collections.Generic;
using GodotKit;
using PryingEyes.Proc;
using Color = Godot.Color;
using Material = Godot.Material;
using Deserto = PryingEyes.Deserto;

namespace DesertPrototype.Facades
{
    /// <summary>What a building's walls are made of, seen from outside.</summary>
    public sealed class FacadeStyle
    {
        public string name;
        public Material wall, trim, plinth, roofFlat, roofPitch, parapet, shutter, glass, glassLit, metal, rubble;
        public bool shutters, pilasters, buttresses, blind;
        public float plinthH = 0.55f;
        /// <summary>Only the cathedral's: the stone cut block by block, one material per tone; 'wall' is then the mortar.</summary>
        public Material[] stones;
        /// <summary>Only the towers': the rubble walled into a window, the dark of an empty opening, the copper of a dome,
        /// bare boards, the repairs of the facing.</summary>
        public Material infill, dark, dome, plank, patch;
        /// <summary>The towers' and the theatres': the dressed stones of their foot and pinnacles.</summary>
        public FacadeStyle dressed;
        /// <summary>Only the theatres': column stone, gilt, the sign's letters (which glow at night), velvet, playbills.</summary>
        public Material column, gold, sign, velvet;
        public Material[] posters;
    }

    public static class FacadeKit
    {
        private static readonly Dictionary<int, FacadeStyle> cache = new();
        private static readonly Dictionary<int, FacadeStyle> towers = new();
        private static Godot.Shader _shader;

        private const float PlasterGain = 2.3f, StoneGain = 2.05f, ColdGain = 2.3f;

        private static Color Wash(float r, float g, float b)
        {
            float m = (r + g + b) / 3f;
            return new Color(Mathf.Lerp(r, m, 0.35f) * PlasterGain, Mathf.Lerp(g, m, 0.35f) * PlasterGain, Mathf.Lerp(b, m, 0.35f) * PlasterGain);
        }

        private static readonly Color[] Plaster =
        {
            Wash(1.00f, 0.88f, 0.70f), Wash(0.96f, 0.78f, 0.52f), Wash(0.94f, 0.66f, 0.56f),
            Wash(1.05f, 1.02f, 0.97f), Wash(0.72f, 0.82f, 0.92f), Wash(0.82f, 0.84f, 0.62f),
        };
        private static readonly Color[] Stone =
        {
            new(1.10f * StoneGain, 1.00f * StoneGain, 0.88f * StoneGain), new(0.90f * StoneGain, 0.95f * StoneGain, 1.00f * StoneGain),
            new(0.68f * StoneGain, 0.68f * StoneGain, 0.72f * StoneGain), new(1.20f * StoneGain, 1.02f * StoneGain, 0.78f * StoneGain),
        };
        private static readonly Color[] Cold =
        {
            new(1.00f * ColdGain, 1.00f * ColdGain, 1.00f * ColdGain), new(1.10f * ColdGain, 1.06f * ColdGain, 0.82f * ColdGain),
            new(0.86f * ColdGain, 0.96f * ColdGain, 1.08f * ColdGain),
        };
        private static readonly Color[] TheatreWash = { Wash(0.98f, 0.60f, 0.48f), Wash(1.02f, 0.78f, 0.42f), Wash(0.60f, 0.80f, 0.72f) };

        // ------------------------------------------------------------------ the kit's materials (Unity: TorreBuilder)
        private static (string set, Color tint, float tile) Recipe(string name) => name switch
        {
            "mur_intonaco" => ("intonaco", new Color(0.72f, 0.70f, 0.66f), 2.0f),
            "mur_pietra" => ("pietra_muro", new Color(1f, 1f, 1f), 4.2f),
            "colonna_pietra" => ("pietra_colonna", new Color(1f, 1f, 1f), 2.4f),
            "mur_velluto" => ("velluto", new Color(0.42f, 0.10f, 0.11f), 0.45f),
            "mur_intonaco_freddo" => ("intonaco", new Color(0.62f, 0.72f, 0.67f), 2.0f),
            "sof_volta" => ("mattoni_volta", new Color(1f, 1f, 1f), 1.6f),
            "cornice_pietra" => ("pietra_massello", new Color(1f, 1f, 1f), 1.55f),
            "quercia_portale" => ("quercia_portale", new Color(1f, 1f, 1f), 1.35f),
            "pav_lastre" => ("pietra_lastre", new Color(1f, 1f, 1f), 4.8f),
            "legno_scafo" => ("noce", new Color(1f, 1f, 1f), 1.4f),
            "legno_ponte" => ("parquet", new Color(1f, 1f, 1f), 2.4f),
            // the insides of the rooms (DesertInteriors)
            "pav_marmo" => ("marmo_pavimento", new Color(1f, 1f, 1f), 1.2f),
            "pav_marmo_venato" => ("marmo_pavimento_venato", new Color(1f, 1f, 1f), 2.4f),
            "pav_moquette" => ("moquette", new Color(1f, 1f, 1f), 1.0f),
            "pav_moquetta" => ("moquette", new Color(1.9f, 1.4f, 1.4f), 1.0f),
            "pav_parquet" => ("parquet", new Color(1.4f, 1.3f, 1.2f), 1.2f),
            "pav_piastrelle" => ("piastrelle_pav", new Color(1f, 1f, 1f), 1.2f),
            "pav_cripta" => ("pietra_cripta", new Color(0.85f, 0.85f, 0.85f), 2.0f),
            "pav_servizio" => ("cemento", new Color(1f, 1f, 1f), 2.0f),
            "pav_linoleo" => ("linoleo", new Color(1f, 1f, 1f), 1.0f),
            "pav_palco" => ("noce", new Color(1.5f, 1.38f, 1.28f), 1.2f),
            "mur_damasco" => ("damasco", new Color(1f, 1f, 1f), 0.64f),
            "mur_damasco_verde" => ("damasco", new Color(0.55f, 0.85f, 0.62f), 0.64f),
            "mur_damasco_ocra" => ("damasco", new Color(1.0f, 0.82f, 0.45f), 0.64f),
            "mur_cripta" => ("pietra_cripta", new Color(0.8f, 0.8f, 0.8f), 2.0f),
            "mur_piastrelle" => ("piastrelle", new Color(1f, 1f, 1f), 1.2f),
            "mur_boiserie" => ("noce", new Color(2.0f, 1.8f, 1.65f), 1.0f),
            "mur_vernice_verde" => ("vernice_verde", new Color(1f, 1f, 1f), 2.0f),
            "mur_intonaco_nero" => ("intonaco", new Color(0.44f, 0.43f, 0.42f), 2.0f),
            "sof_scuro" => ("intonaco", new Color(0.22f, 0.21f, 0.20f), 2.0f),
            "sof_intonaco" => ("intonaco", new Color(0.74f, 0.73f, 0.72f), 2.0f),
            "sof_legno" => ("noce", new Color(0.55f, 0.55f, 0.55f), 1.0f),
            "cornice_legno" => ("noce", new Color(2.4f, 2.1f, 1.9f), 1.0f),
            _ => ("pietra_muro", new Color(1f, 1f, 1f), 4.2f),
        };

        private static readonly Dictionary<string, Material> _kit = new();
        /// <summary>A material of the kit with its own colour, for meshes with UV in metres.</summary>
        public static Material Kit(string name) => _kit.TryGetValue(name, out var m) ? m : _kit[name] = Tinted(name, new Color(1f, 1f, 1f), "kit");

        /// <summary>Unity's conversion of a colour of a material to the light the shader sees (above 1 it is a power).</summary>
        private static float Lin(float v) => v <= 0.04045f ? v / 12.92f : v < 1f ? MathF.Pow((v + 0.055f) / 1.055f, 2.4f) : MathF.Pow(v, 2.2f);
        private static Godot.Vector3 Lin(Color c) => new(Lin(c.R), Lin(c.G), Lin(c.B));
        private static Color Times(Color a, Color b) => new(a.R * b.R, a.G * b.G, a.B * b.B);
        private static Color Times(Color c, float k) => new(c.R * k, c.G * k, c.B * k);

        private static Godot.ShaderMaterial New(string name, Color tint, float smooth, float metal)
        {
            _shader ??= Godot.GD.Load<Godot.Shader>("res://Shaders/facade_pbr.gdshader");
            var m = new Godot.ShaderMaterial { Shader = _shader, ResourceName = name };
            m.SetShaderParameter("_Tint", Lin(tint));
            m.SetShaderParameter("_Smooth", smooth);
            m.SetShaderParameter("_Metallic", metal);
            return m;
        }

        private static Godot.Texture2D Photo(string file) => AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/" + file + ".png");

        internal static Material Tinted(string kitName, Color tint, string suffix)
        {
            var (set, own, tile) = Recipe(kitName);
            var m = New(kitName + "_" + suffix, Times(own, tint), 0.2f, 0f);
            var basis = Photo(set + "_base");
            if (basis != null) m.SetShaderParameter("_Base", basis);
            var normal = Photo(set + "_normal");
            if (normal != null) { m.SetShaderParameter("_Normal", normal); m.SetShaderParameter("_UseNormal", true); }
            var mask = Photo(set + "_mask");
            if (mask != null) { m.SetShaderParameter("_Mask", mask); m.SetShaderParameter("_UseMask", true); }
            m.SetShaderParameter("_Tile", tile);
            return m;
        }

        // ------------------------------------------------------------------ the styles
        public static FacadeStyle For(Theme theme, bool church, int palette)
        {
            palette = palette < 0 ? -palette : palette;
            int key = ((int)theme * 2 + (church ? 1 : 0)) * 64 + (palette & 63);
            if (cache.TryGetValue(key, out var st)) return st;
            st = new FacadeStyle { name = $"{theme}{(church ? "/chiesa" : "")}/{palette}" };
            string sfx = "f" + key;
            if (church)
            {
                var t = Stone[palette % Stone.Length];
                st.wall = Tinted("mur_pietra", t, sfx);
                st.trim = Tinted("cornice_pietra", Times(t, 1.08f), sfx);
                st.plinth = Tinted("mur_pietra", Times(t, 0.62f), sfx + "z");
                st.parapet = st.trim;
                st.roofPitch = Slate(new Color(0.34f, 0.37f, 0.40f), palette);
                st.roofFlat = Lead();
                st.shutters = false; st.pilasters = false; st.buttresses = true; st.blind = true;
                st.plinthH = 0.8f;
            }
            else if (theme == Theme.Teatro)
            {
                var t = TheatreWash[Deserto.TheatreDress.Wash(palette)];
                st.wall = Tinted("mur_intonaco", t, sfx);
                st.trim = Tinted("cornice_pietra", new Color(1.14f * StoneGain, 1.12f * StoneGain, 1.07f * StoneGain), sfx);
                st.plinth = Tinted("mur_pietra", new Color(0.72f * StoneGain, 0.66f * StoneGain, 0.58f * StoneGain), sfx + "z");
                st.parapet = Tinted("mur_intonaco", Times(t, 0.9f), sfx + "p");
                st.roofPitch = Tiles(new Color(0.60f, 0.29f, 0.19f), palette);
                st.roofFlat = Tar();
                st.shutters = false; st.pilasters = true; st.buttresses = false; st.blind = true;
                st.plinthH = 0.7f;
                st.column = Tinted("colonna_pietra", new Color(2.35f, 2.28f, 2.12f), sfx + "k");
                st.velvet = Tinted("mur_velluto", new Color(1.5f, 1.3f, 1.3f), sfx + "v");
                st.gold = Plain("ottone_teatro_" + sfx, new Color(0.88f, 0.66f, 0.24f), 0.55f, 0.85f);
                st.sign = Sign("insegna_teatro_" + sfx, new Color(0.88f, 0.66f, 0.24f), 0.55f, 0.85f);
                st.dome = Plain("rame_cupola_" + sfx, new Color(0.23f, 0.42f, 0.36f), 0.45f, 0.55f);
                st.plank = Tinted("quercia_portale", new Color(1.5f, 1.35f, 1.25f), sfx + "q");
                st.dark = Dim();
                st.posters = Playbills();
                var stones = new[]
                {
                    Tinted("cornice_pietra", new Color(2.08f, 2.00f, 1.84f), sfx + "c0"),
                    Tinted("cornice_pietra", new Color(2.28f, 2.20f, 2.03f), sfx + "c1"),
                    Tinted("cornice_pietra", new Color(1.86f, 1.78f, 1.64f), sfx + "c2")
                };
                var lime = Tinted("mur_intonaco", new Color(1.78f, 1.72f, 1.60f), sfx + "m");
                lime.ResourceName = "pietra_malta_teatro_" + sfx;
                st.dressed = new FacadeStyle { name = st.name + "/conci", stones = new[] { stones[0], stones[1], stones[0], stones[2], stones[1] }, wall = lime, trim = st.trim, roofPitch = st.roofPitch, roofFlat = st.roofFlat };
            }
            else if (theme == Theme.Sanatorio)
            {
                var t = Cold[palette % Cold.Length];
                st.wall = Tinted("mur_intonaco_freddo", t, sfx);
                st.trim = Tinted("cornice_pietra", new Color(1.1f * StoneGain, 1.1f * StoneGain, 1.08f * StoneGain), sfx);
                st.plinth = Tinted("mur_pietra", new Color(0.55f * StoneGain, 0.58f * StoneGain, 0.58f * StoneGain), sfx + "z");
                st.parapet = st.trim;
                st.roofPitch = Tiles(new Color(0.55f, 0.30f, 0.24f), palette);
                st.roofFlat = Tar();
                st.shutters = false; st.pilasters = true; st.buttresses = false; st.blind = true;
            }
            else
            {
                var t = Plaster[palette % Plaster.Length];
                st.wall = Tinted("mur_intonaco", t, sfx);
                st.trim = Tinted("cornice_pietra", new Color(1.1f * StoneGain, 1.04f * StoneGain, 0.92f * StoneGain), sfx);
                st.plinth = Tinted("mur_pietra", new Color(0.62f * StoneGain, 0.55f * StoneGain, 0.48f * StoneGain), sfx + "z");
                st.parapet = Tinted("mur_intonaco", Times(t, 0.94f), sfx + "p");
                st.roofPitch = Tiles(new Color(0.72f, 0.36f, 0.24f), palette);
                st.roofFlat = Tar();
                st.shutters = (palette % 3) != 2; st.pilasters = true; st.buttresses = false; st.blind = true;
            }
            st.shutter = Shutter(palette);
            st.glass = Glass();
            st.glassLit = !church && theme == Theme.Teatro ? WarmGlass() : LitGlass();
            st.metal = Plain("metallo", new Color(0.18f, 0.17f, 0.16f), 0.45f, 0.7f);
            st.rubble = Tinted("mur_pietra", Times(new Color(0.7f, 0.64f, 0.56f), 1.7f), sfx + "r");
            cache[key] = st;
            return st;
        }

        // ------------------------------------------------------------------ the towers
        private static readonly Color[] KeepTint = { new(1.16f, 1.00f, 0.80f), new(1.02f, 0.90f, 0.74f), new(0.92f, 0.92f, 0.90f) };
        private static readonly Color[] BelfryTint = { new(1.14f, 1.14f, 1.16f), new(1.22f, 1.14f, 0.98f), new(1.06f, 1.10f, 1.14f) };
        private static readonly Color[] PalaceTint = { new(1.22f, 1.00f, 0.87f), new(1.19f, 1.08f, 0.87f), new(1.18f, 1.15f, 1.05f) };
        private static readonly Color[] WardTint = { new(1.75f, 1.62f, 1.55f), new(1.55f, 1.58f, 1.60f), new(2.00f, 1.70f, 1.45f) };

        private static Material _dark;
        /// <summary>The dark of an opening with nothing behind it.</summary>
        private static Material Dim() => _dark ??= Plain("buio_finestra", new Color(0.014f, 0.012f, 0.011f), 0.05f, 0f);

        public static FacadeStyle Tower(Deserto.TowerLook k)
        {
            int t = k.tint % Deserto.TowerDress.Tints, key = (int)k.kind * 8 + t;
            if (towers.TryGetValue(key, out var st)) return st;
            st = new FacadeStyle { name = $"torre/{k.kind}/{t}", plinthH = 0.8f };
            string sfx = "f" + (2000 + key);
            Color stone;                    // the tint of the dressed stones of the foot
            Color a, b, c, mortar;          // their three tones and the mortar between them
            switch (k.kind)
            {
                case Deserto.TowerKind.Keep:
                    stone = KeepTint[t];
                    st.wall = Tinted("mur_pietra", Times(stone, 2.10f), sfx);
                    st.trim = Tinted("cornice_pietra", Times(stone, 2.22f), sfx);
                    st.plinth = Tinted("mur_pietra", Times(stone, 1.50f), sfx + "z");
                    st.infill = Tinted("mur_pietra", Times(stone, 1.66f), sfx + "i");
                    st.patch = Tinted("sof_volta", new Color(1.90f, 1.70f, 1.50f), sfx + "v");
                    st.roofPitch = Slate(new Color(0.24f, 0.24f, 0.26f), 2);
                    st.roofFlat = Tar();
                    st.shutter = Shutter(3); st.plank = st.shutter;
                    st.metal = Plain("metallo_torre", new Color(0.10f, 0.09f, 0.085f), 0.40f, 0.70f);
                    a = Times(stone, 2.00f); b = Times(stone, 2.16f); c = Times(stone, 1.78f); mortar = Times(stone, 1.72f);
                    break;
                case Deserto.TowerKind.Belfry:
                    stone = BelfryTint[t];
                    st.wall = Tinted("mur_pietra", Times(stone, 2.10f), sfx);
                    st.trim = Tinted("cornice_pietra", Times(stone, 2.35f), sfx);
                    st.plinth = Tinted("mur_pietra", Times(stone, 1.68f), sfx + "z");
                    st.infill = Tinted("mur_pietra", Times(stone, 1.72f), sfx + "i");
                    st.patch = Tinted("sof_volta", new Color(1.80f, 1.65f, 1.50f), sfx + "v");
                    st.roofPitch = Slate(new Color(0.27f, 0.30f, 0.34f), 1);
                    st.roofFlat = Lead();
                    st.shutter = Shutter(3); st.plank = st.shutter;
                    st.metal = Plain("metallo_torre", new Color(0.10f, 0.09f, 0.085f), 0.40f, 0.70f);
                    a = Times(stone, 2.05f); b = Times(stone, 2.22f); c = Times(stone, 1.84f); mortar = Times(stone, 1.80f);
                    break;
                case Deserto.TowerKind.Palace:
                    stone = PalaceTint[t];
                    st.wall = Tinted("mur_pietra", Times(stone, 2.10f), sfx);
                    st.trim = Tinted("cornice_pietra", new Color(2.50f, 2.42f, 2.25f), sfx);
                    st.plinth = Tinted("mur_pietra", Times(stone, 1.55f), sfx + "z");
                    st.infill = Tinted("mur_pietra", Times(stone, 1.78f), sfx + "i");
                    st.patch = Tinted("sof_volta", new Color(1.90f, 1.70f, 1.50f), sfx + "v");
                    st.roofPitch = Tiles(new Color(0.66f, 0.34f, 0.22f), 0);
                    st.roofFlat = Tar();
                    st.dome = Plain("rame_cupola", new Color(0.24f, 0.42f, 0.36f), 0.45f, 0.35f);
                    st.shutter = Shutter(t == 0 ? 0 : t == 1 ? 2 : 1); st.plank = Shutter(3);
                    st.metal = Plain("metallo_torre", new Color(0.10f, 0.09f, 0.085f), 0.40f, 0.70f);
                    a = Times(stone, 2.12f); b = Times(stone, 2.30f); c = Times(stone, 1.92f); mortar = Times(stone, 1.90f);
                    break;
                default:
                    stone = new Color(1.00f, 0.99f, 0.97f);
                    st.wall = EvenBricks(Tinted("sof_volta", WardTint[t], sfx));
                    st.trim = Tinted("cornice_pietra", new Color(2.25f, 2.22f, 2.15f), sfx);
                    st.plinth = Tinted("mur_pietra", new Color(1.35f, 1.36f, 1.38f), sfx + "z");
                    st.infill = Tinted("mur_intonaco_freddo", new Color(2.0f, 2.0f, 2.0f), sfx + "i");
                    st.patch = Tinted("mur_intonaco", new Color(1.42f, 1.30f, 1.16f), sfx + "v");
                    st.roofPitch = Slate(new Color(0.22f, 0.23f, 0.26f), 3);
                    st.roofFlat = Tar();
                    st.shutter = Shutter(4); st.plank = st.shutter;
                    st.metal = Plain("metallo_torre_ruggine", new Color(0.16f, 0.10f, 0.075f), 0.30f, 0.60f);
                    a = Times(stone, 2.10f); b = Times(stone, 2.30f); c = Times(stone, 1.86f); mortar = Times(stone, 1.74f);
                    break;
            }
            st.parapet = st.wall;
            st.rubble = st.infill;
            st.glass = Glass();
            st.glassLit = WarmGlass();
            st.dark = Dim();
            var s0 = Tinted("cornice_pietra", a, sfx + "c0");
            var s1 = Tinted("cornice_pietra", b, sfx + "c1");
            var s2 = Tinted("cornice_pietra", c, sfx + "c2");
            var lime = Tinted("mur_intonaco", mortar, sfx + "m");
            lime.ResourceName = "pietra_malta_torre_" + sfx;
            st.dressed = new FacadeStyle { name = st.name + "/conci", stones = new[] { s0, s1, s0, s2, s1 }, wall = lime, trim = st.trim, roofPitch = st.roofPitch, roofFlat = st.roofFlat, metal = st.metal };
            towers[key] = st;
            return st;
        }

        // ------------------------------------------------------------------ the cathedral
        private static FacadeStyle _cathedral;
        private static readonly Color[] Limestone =
        {
            new(1.50f, 1.53f, 1.62f), new(1.68f, 1.74f, 1.88f), new(1.62f, 1.55f, 1.52f), new(1.32f, 1.40f, 1.56f), new(1.12f, 1.15f, 1.24f),
        };

        /// <summary>The stone of the desert cathedral, built block by block.</summary>
        public static FacadeStyle Cathedral()
        {
            if (_cathedral != null) return _cathedral;
            if (PryingEyes.Edition.Pirate) return _cathedral = Ship();
            var st = new FacadeStyle { name = "cattedrale" };
            st.stones = new Material[Deserto.Ashlar.Tones];
            for (int i = 0; i < st.stones.Length; i++) st.stones[i] = Tinted("cornice_pietra", Limestone[i], "concio" + i);
            st.wall = Tinted("mur_intonaco", new Color(1.62f, 1.56f, 1.46f), "malta");
            st.wall.ResourceName = "pietra_malta_cattedrale";
            st.trim = Tinted("cornice_pietra", new Color(1.70f, 1.74f, 1.86f), "cattedrale");
            st.parapet = st.trim;
            st.plinth = Tinted("cornice_pietra", new Color(1.20f, 1.22f, 1.30f), "zoccolo_cattedrale");
            st.rubble = st.stones[4];
            st.roofPitch = Slate(new Color(0.27f, 0.30f, 0.34f), 1);
            st.roofFlat = LeadRoof();
            st.shutter = Shutter(3);
            st.glass = LeadedGlass();
            st.glassLit = LitGlass();
            st.metal = Plain("metallo_pietra_cattedrale", new Color(0.12f, 0.11f, 0.10f), 0.42f, 0.75f);
            st.shutters = false; st.pilasters = false; st.buttresses = true; st.blind = true;
            st.plinthH = 0.8f;
            return _cathedral = st;
        }

        /// <summary>Pirati dei Kalewi: the same building planked as the upperworks of a ship (FloorBuilder.Pirates.cs lays
        /// the courses as long boards): walnut planks over caulked seams, tarred below, red wales and rails, decks for roofs.</summary>
        private static FacadeStyle Ship()
        {
            var st = new FacadeStyle { name = "nave" };
            var planks = new[]
            {
                new Color(2.15f, 1.80f, 1.45f), new Color(2.55f, 2.10f, 1.65f), new Color(2.30f, 1.65f, 1.25f),
                new Color(1.65f, 1.35f, 1.10f), new Color(1.05f, 0.90f, 0.75f)
            };
            st.stones = new Material[Deserto.Ashlar.Tones];
            for (int i = 0; i < st.stones.Length; i++) st.stones[i] = Tinted("legno_scafo", planks[i % planks.Length], "tavola" + i);
            st.wall = Plain("legno_pece", new Color(0.045f, 0.032f, 0.022f), 0.25f, 0f);
            st.trim = Tinted("legno_scafo", new Color(2.90f, 0.95f, 0.65f), "banda_rossa");
            st.parapet = st.trim;
            st.plinth = Tinted("legno_scafo", new Color(0.80f, 0.68f, 0.55f), "carena");
            st.rubble = st.stones[4];
            st.roofPitch = Tinted("legno_scafo", new Color(1.50f, 1.20f, 0.95f), "scandole");
            st.roofFlat = Tinted("legno_ponte", new Color(1.90f, 1.60f, 1.30f), "ponte");
            st.shutter = Shutter(3);
            st.glass = LeadedGlass();
            st.glassLit = LitGlass();
            st.metal = Plain("metallo_nave", new Color(0.10f, 0.095f, 0.09f), 0.45f, 0.75f);
            st.gold = Plain("ottone_nave", new Color(0.86f, 0.64f, 0.26f), 0.55f, 0.85f);
            st.dark = Dim();
            st.shutters = false; st.pilasters = false; st.buttresses = true; st.blind = true;
            st.plinthH = 0.8f;
            return st;
        }

        private static Godot.ShaderMaterial _lamp;
        private static readonly Godot.ShaderMaterial[] _sails = new Godot.ShaderMaterial[3];

        /// <summary>The colour of the sails of the island chosen: pale, red or black (PryingEyes.PirateIslands).</summary>
        public static int SailKind;

        /// <summary>The lit glass of a ship's lantern.</summary>
        internal static Material LanternGlass()
        {
            if (_lamp != null) return _lamp;
            _lamp = Plain("vetro_lanterna", new Color(0.9f, 0.62f, 0.28f), 0.7f, 0f);
            _lamp.SetShaderParameter("_Emission", Lin(new Color(0.95f, 0.55f, 0.18f)) * 2.2f);
            return _lamp;
        }

        /// <summary>The canvas of the island's sails, a skull and crossed bones painted on it; its UV are 0..1 over a sail
        /// 1.6 times as wide as it is high.</summary>
        internal static Material SailCloth()
        {
            int kind = Mathf.Clamp(SailKind, 0, _sails.Length - 1);
            if (_sails[kind] != null) return _sails[kind];
            // the canvas, its stains, and the paint of the skull on it
            var (plain, worn, paint) = kind switch
            {
                1 => (new Color(0.60f, 0.12f, 0.08f), new Color(0.42f, 0.08f, 0.06f), new Color(0.90f, 0.83f, 0.64f)),
                2 => (new Color(0.075f, 0.068f, 0.07f), new Color(0.16f, 0.13f, 0.11f), new Color(0.86f, 0.81f, 0.68f)),
                _ => (new Color(0.80f, 0.72f, 0.54f), new Color(0.60f, 0.50f, 0.33f), new Color(0.07f, 0.055f, 0.05f))
            };
            static float Segment(float px, float py, float ax, float ay, float bx, float by)
            {
                float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy));
                return Mathf.Sqrt((px - ax - dx * t) * (px - ax - dx * t) + (py - ay - dy * t) * (py - ay - dy * t));
            }
            var tex = Gen(384, (u, v) =>
            {
                float x = (u - 0.5f) * 1.6f, y = v - 0.5f;
                float weave = 0.9f + 0.1f * Hash(Mathf.FloorToInt(u * 384f), Mathf.FloorToInt(v * 384f), 5);
                float stain = Mathf.PerlinNoise(u * 5f + 2f, v * 5f + 7f);
                var cloth = plain.Lerp(worn, Mathf.Clamp01((stain - 0.45f) * 2.2f));
                if ((u * 9f) % 1f < 0.035f || v < 0.025f || v > 0.975f) cloth = Times(cloth, 0.72f);
                if (u > 0.12f && u < 0.22f && v > 0.18f && v < 0.31f) cloth = Times(cloth, 0.84f);         // patches
                if (u > 0.74f && u < 0.86f && v > 0.66f && v < 0.80f) cloth = Times(cloth, 0.88f);
                cloth = Times(cloth, weave);

                var canvas = cloth;
                var ink = paint;
                // the bones, thick at their ends
                foreach (float sx in new[] { -1f, 1f })
                {
                    float d = Segment(x, y, -sx * 0.33f, -0.29f, sx * 0.33f, -0.02f);
                    float knob = Mathf.Min(Segment(x, y, -sx * 0.33f, -0.29f, -sx * 0.33f, -0.2899f), Segment(x, y, sx * 0.33f, -0.02f, sx * 0.33f, -0.0199f));
                    if (d < 0.032f || knob < 0.056f) cloth = Times(ink, weave);
                }
                bool head = (x * x) / (0.185f * 0.185f) + (y - 0.14f) * (y - 0.14f) / (0.175f * 0.175f) < 1f;
                bool jaw = Mathf.Abs(x) < 0.105f && y > -0.09f && y < 0.03f;
                if (head || jaw)
                {
                    cloth = Times(ink, weave);
                    bool eye = Segment(x, y, 0.072f, 0.125f, 0.0721f, 0.125f) < 0.047f || Segment(x, y, -0.072f, 0.125f, -0.0721f, 0.125f) < 0.047f;
                    bool nose = y > 0.03f && y < 0.09f && Mathf.Abs(x) < (0.09f - y) * 0.42f;
                    bool teeth = jaw && !head && y < -0.02f && Mathf.Abs((x + 0.105f) % 0.042f - 0.021f) < 0.0045f;
                    if (eye || nose || teeth) cloth = canvas;
                }
                return cloth;
            });
            _sails[kind] = Textured("tela_vela" + kind, tex, new Color(1f, 1f, 1f), 0.08f, 0f);
            return _sails[kind];
        }

        private static Material LeadRoof()
        {
            var tex = Gen(256, (u, v) =>
            {
                int col = Mathf.FloorToInt(u * 3f), row = Mathf.FloorToInt(v * 2f + col * 0.37f);
                float sheet = 0.88f + 0.22f * Hash(col, row, 71);
                float patch = Mathf.PerlinNoise(u * 7f + 3f, v * 7f + 1f);
                float streak = Mathf.PerlinNoise(u * 46f, v * 3.5f + 5f);
                float oxide = Mathf.Clamp01((Mathf.PerlinNoise(u * 4f + 9f, v * 4f + 2f) - 0.55f) * 3f);
                float g = 0.42f * sheet * (0.86f + 0.24f * patch) * (0.90f + 0.18f * streak);
                var lead = new Color(g * 0.93f, g * 0.97f, g * 1.04f);
                return lead.Lerp(new Color(0.60f, 0.62f, 0.60f), oxide * 0.5f);
            });
            return Textured("PiomboCattedrale", tex, new Color(1f, 1f, 1f), 0.36f, 0.35f);
        }

        /// <summary>Diamond panes in their lead cames.</summary>
        private static Material LeadedGlass()
        {
            var tex = Gen(128, (u, v) =>
            {
                float a = (u * 8f + v * 8f) % 1f, b = (u * 8f - v * 8f + 8f) % 1f;
                if (a < 0.085f || b < 0.085f) return new Color(0.16f, 0.15f, 0.14f);
                float h = Hash(Mathf.FloorToInt(u * 8f + v * 8f), Mathf.FloorToInt(u * 8f - v * 8f + 8f), 53);
                var c = new Color(0.07f, 0.09f, 0.11f).Lerp(new Color(0.12f, 0.09f, 0.06f), h * h);
                return Times(c, 0.8f + 0.45f * Hash(Mathf.FloorToInt(u * 8f + v * 8f), Mathf.FloorToInt(u * 8f - v * 8f + 8f), 59));
            });
            var m = Textured("VetroPiombato", tex, new Color(1f, 1f, 1f), 0.86f, 0.05f);
            m.SetShaderParameter("_Tile", 1f / 0.9f);
            return m;
        }

        private static Material _sand;
        /// <summary>The sand heaped against the walls: the ground's own shader, with the region's tint in the vertex colours.</summary>
        public static Material Sand()
        {
            if (_sand != null) return _sand;
            var shader = AssetLoader.LoadShaderOrNull("res://Shaders/desert_sand.gdshader");
            if (shader == null) return null;
            var m = new Godot.ShaderMaterial { Shader = shader, ResourceName = "SabbiaAlMuro" };
            var grain = AssetLoader.LoadTextureOrNull("res://assets/Deserto/SandGrain.png");
            if (grain != null) m.SetShaderParameter("sand_grain", grain);
            ProceduralMaterials.RegisterAtmosphereMaterial(m, AtmosphereMaterialRole.Terrain);
            return _sand = m;
        }

        // ------------------------------------------------------------------ night
        private static Godot.ShaderMaterial _litGlass, _warmGlass;
        private static readonly List<Godot.ShaderMaterial> _signs = new();
        private static float _night = -1f;

        /// <summary>Lit windows and signs: 0 by day, 1 at night.</summary>
        public static void SetNight(float k)
        {
            k = Mathf.Clamp01(k);
            if (Mathf.Abs(k - _night) < 0.004f) return;
            _night = k;
            Glow(_litGlass, new Godot.Vector3(1.55f, 1.0f, 0.5f) * (k * 1.1f));
            Glow(_warmGlass, new Godot.Vector3(1.05f, 0.2f, 0.025f) * k);
            foreach (var m in _signs) Glow(m, new Godot.Vector3(0.8f, 0.26f, 0.035f) * k);
        }

        private static void Glow(Godot.ShaderMaterial m, Godot.Vector3 light) => m?.SetShaderParameter("_Emission", light);

        // ------------------------------------------------------------------ made here
        public static Godot.ShaderMaterial Plain(string name, Color c, float smooth, float metal) => New(name, c, smooth, metal);

        private static Godot.ShaderMaterial Textured(string name, Godot.Texture2D tex, Color tint, float smooth, float metal = 0f)
        {
            var m = New(name, tint, smooth, metal);
            m.SetShaderParameter("_Base", tex);
            return m;
        }

        private static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
            }
        }

        /// <summary>A picture made point by point; (u, v) with v going up, as Unity writes it.</summary>
        private static Godot.ImageTexture Gen(int size, Func<float, float, Color> f) => Picture(size, size, (x, y) => f((x + 0.5f) / size, (y + 0.5f) / size));

        private static Godot.ImageTexture Picture(int w, int h, Func<int, int, Color> pixel)
        {
            var image = Godot.Image.CreateEmpty(w, h, false, Godot.Image.Format.Rgba8);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    image.SetPixel(x, h - 1 - y, pixel(x, y).Clamp());
            image.GenerateMipmaps();
            return Godot.ImageTexture.CreateFromImage(image);
        }

        private static readonly Dictionary<int, Material> _tiles = new(), _slates = new(), _shutters = new();
        private static Material _glass, _lead, _tar;

        private static Material Tiles(Color baseColor, int palette)
        {
            int k = (palette % 4) * 1000 + Mathf.RoundToInt(baseColor.R * 100f);
            if (_tiles.TryGetValue(k, out var have)) return have;
            var tex = Gen(128, (u, v) =>
            {
                float rows = 4f, cols = 4f;
                float ry = v * rows; int row = Mathf.FloorToInt(ry); float fy = ry - row;
                float cx = u * cols + (row % 2) * 0.5f; int col = Mathf.FloorToInt(cx); float fx = cx - col;
                float h = Hash(col, row, 11 + palette);
                float shade = 0.82f + 0.30f * h;
                float edge = Mathf.Clamp01(1.0f - fy * fy * 0.55f);
                float round = fx < 0.07f || fx > 0.93f ? 0.55f : 1f;
                float g = shade * (0.55f + 0.45f * edge) * round;
                float n = 0.94f + 0.06f * Mathf.PerlinNoise(u * 23f + palette, v * 23f);
                return new Color(g * n, g * n * 0.97f, g * n * 0.95f);
            });
            return _tiles[k] = Textured("TegoleDeserto", tex, baseColor, 0.18f);
        }

        private static Material Slate(Color baseColor, int palette)
        {
            int k = (palette % 4) * 1000 + Mathf.RoundToInt(baseColor.G * 100f);
            if (_slates.TryGetValue(k, out var have)) return have;
            var tex = Gen(128, (u, v) =>
            {
                float rows = 8f, cols = 5f;
                float ry = v * rows; int row = Mathf.FloorToInt(ry); float fy = ry - row;
                float cx = u * cols + (row % 2) * 0.5f; int col = Mathf.FloorToInt(cx); float fx = cx - col;
                float h = Hash(col, row, 31 + palette);
                float shade = 0.78f + 0.34f * h;
                float joint = (fx < 0.05f || fy < 0.07f) ? 0.45f : 1f;
                float rim = fy > 0.86f ? 1.12f : 1f;
                float n = 0.92f + 0.08f * Mathf.PerlinNoise(u * 40f, v * 40f + palette);
                float g = shade * joint * rim * n;
                return new Color(g * 0.96f, g, g * 1.04f);
            });
            return _slates[k] = Textured("ArdesiaDeserto", tex, Times(baseColor, 1.8f), 0.25f);
        }

        private static Material Lead()
        {
            if (_lead != null) return _lead;
            var tex = Gen(128, (u, v) =>
            {
                float s = (u * 4f) % 1f;
                float seam = s < 0.04f || s > 0.96f ? 1.22f : 1f;
                float n = 0.84f + 0.16f * Mathf.PerlinNoise(u * 9f, v * 3f);
                float g = 0.50f * seam * n;
                return new Color(g * 0.82f, g * 1.0f, g * 0.92f);
            });
            return _lead = Textured("PiomboDeserto", tex, new Color(1f, 1f, 1f), 0.32f);
        }

        private static Material Tar()
        {
            if (_tar != null) return _tar;
            var tex = Gen(128, (u, v) =>
            {
                float n = 0.55f + 0.30f * Mathf.PerlinNoise(u * 12f, v * 12f) + 0.15f * Hash(Mathf.FloorToInt(u * 128f), Mathf.FloorToInt(v * 128f), 5);
                float stain = Mathf.PerlinNoise(u * 3f + 4f, v * 3f + 9f);
                float g = 0.26f * n * (0.8f + 0.4f * stain);
                return new Color(g, g * 0.97f, g * 0.93f);
            });
            return _tar = Textured("CatramaDeserto", tex, new Color(1f, 1f, 1f), 0.08f);
        }

        private static Material Shutter(int palette)
        {
            int k = palette % 5;
            if (_shutters.TryGetValue(k, out var have)) return have;
            Color[] cols = { new(0.22f, 0.34f, 0.24f), new(0.42f, 0.16f, 0.14f), new(0.24f, 0.30f, 0.38f), new(0.34f, 0.24f, 0.15f), new(0.16f, 0.22f, 0.18f) };
            var tex = Gen(64, (u, v) =>
            {
                float s = (u * 6f) % 1f;
                float slat = s < 0.07f ? 0.55f : 1f;
                float n = 0.86f + 0.14f * Mathf.PerlinNoise(u * 30f, v * 4f);
                float g = slat * n;
                return new Color(g, g, g);
            });
            return _shutters[k] = Textured("PersianaDeserto", tex, Times(cols[k], 1.5f), 0.15f);
        }

        // ------------------------------------------------------------------ the panes of the real windows (Unity: TorreBuilder's kit)
        private static readonly Dictionary<int, Material> _stained = new();
        private static Material _slitGlass, _clearGlass;

        /// <summary>The glass of a window that gives onto the open, as Unity glazes it: coloured in the lancets ('clear' is
        /// the pale one of a narthex), black in the slits, a faint pane elsewhere.</summary>
        internal static Material Window(PryingEyes.Proc.OpenStyle style, int variant, bool clear)
        {
            if (style == PryingEyes.Proc.OpenStyle.Lancetta)
            {
                int k = clear ? 4 : variant & 3;
                if (_stained.TryGetValue(k, out var have)) return have;
                string picture = clear ? "vetrata_chiara" : "vetrata" + k;
                var m = New(picture, new Color(1f, 1f, 1f), 0.75f, 0f);
                // Pirati dei Kalewi: the wheel, the skull and the ship where the quatrefoils and the eye were
                var tex = !clear && PryingEyes.Edition.Pirate ? AssetLoader.LoadPngBytesOrNull($"res://PirateArt/Vetrate/{picture}.bytes") : Photo(picture);
                if (tex != null) m.SetShaderParameter("_Base", tex);
                // Unity's emission colours are HDR, taken as they are (no conversion)
                var glow = clear ? new Color(0.81f, 0.95f, 1.13f) : Times(new Color(0.83f, 0.91f, 1f), 0.58f);
                m.SetShaderParameter("_EmissionByBase", new Godot.Vector3(glow.R, glow.G, glow.B));
                return _stained[k] = m;
            }
            if (style == PryingEyes.Proc.OpenStyle.Feritoia)
            {
                if (_slitGlass == null)
                {
                    var m = New("vetro_buio", new Color(0.01f, 0.012f, 0.02f), 0.3f, 0f);
                    m.SetShaderParameter("_Emission", new Godot.Vector3(0.02f, 0.03f, 0.05f));
                    _slitGlass = m;
                }
                return _slitGlass;
            }
            return _clearGlass ??= new Godot.StandardMaterial3D
            {
                ResourceName = "vetro_albergo",
                AlbedoColor = new Color(0.85f, 0.93f, 0.89f, 0.12f),
                Transparency = Godot.BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.06f,
            };
        }

        private static Material Glass() => _glass ??= Plain("VetroSpento", new Color(0.035f, 0.042f, 0.05f), 0.92f, 0.1f);

        private static Material LitGlass() => _litGlass ??= Plain("VetroAcceso", new Color(0.05f, 0.045f, 0.03f), 0.8f, 0.05f);

        private static Material WarmGlass() => _warmGlass ??= Plain("VetroCaldo", new Color(0.06f, 0.045f, 0.025f), 0.8f, 0.05f);

        private static Material Sign(string name, Color c, float smooth, float metal)
        {
            var m = Plain(name, c, smooth, metal);
            _signs.Add(m);
            return m;
        }

        private static Material[] _playbills;
        /// <summary>The playbills of the theatres, painted from their maps of colours, faded and stained by the sun.</summary>
        private static Material[] Playbills()
        {
            if (_playbills != null) return _playbills;
            Color[] inks = { new(0.76f, 0.69f, 0.53f), new(0.11f, 0.09f, 0.08f), new(0.48f, 0.10f, 0.07f), new(0.66f, 0.49f, 0.18f), new(0.50f, 0.44f, 0.33f) };
            int W = Deserto.TheatreDress.PosterW, H = Deserto.TheatreDress.PosterH;
            var made = new Material[Deserto.TheatreDress.Posters];
            for (int k = 0; k < made.Length; k++)
            {
                var map = Deserto.TheatreDress.Poster(k);
                int which = k;
                var tex = Picture(W, H, (x, y) =>
                {
                    var c = inks[map[(H - 1 - y) * W + x]];
                    float stain = Mathf.PerlinNoise(x * 0.045f + which * 7f, y * 0.045f + 3f), grain = Hash(x, y, 17 + which);
                    c = c.Lerp(inks[0], 0.12f + 0.45f * Mathf.Clamp01((stain - 0.55f) * 3f));
                    return Times(c, 0.86f + 0.12f * grain + 0.18f * Mathf.PerlinNoise(x * 0.11f, y * 0.02f + which));
                });
                made[k] = Textured("manifesto_teatro_f" + (9000 + k), tex, new Color(1f, 1f, 1f), 0.1f);
            }
            return _playbills = made;
        }

        private static Godot.Texture2D _evenBricks;
        /// <summary>The brick of the vaults carries a great patch of soot, which on a tower came back every few metres: its
        /// slow changes of brightness are evened out (divided by a blur of its brightness that wraps round the edges).</summary>
        private static Material EvenBricks(Material material)
        {
            var m = (Godot.ShaderMaterial)material;
            var src = Photo("mattoni_volta_base");
            if (src == null) return m;
            _evenBricks ??= Even(src);
            if (_evenBricks != null) m.SetShaderParameter("_Base", _evenBricks);
            return m;
        }

        private static Godot.Texture2D Even(Godot.Texture2D src)
        {
            using var image = src.GetImage();
            if (image == null) return null;
            if (image.IsCompressed() && image.Decompress() != Godot.Error.Ok) return null;
            image.Convert(Godot.Image.Format.Rgba8);
            if (image.HasMipmaps()) image.ClearMipmaps();
            int w = image.GetWidth(), h = image.GetHeight();
            byte[] px = image.GetData();
            var low = new float[w * h];
            double sum = 0;
            for (int i = 0; i < low.Length; i++) { low[i] = 0.299f * px[i * 4] + 0.587f * px[i * 4 + 1] + 0.114f * px[i * 4 + 2]; sum += low[i]; }
            float mean = (float)(sum / low.Length);
            int radius = Mathf.Max(8, w / 11);
            Blur(low, w, h, radius);
            Blur(low, w, h, radius);
            for (int i = 0; i < low.Length; i++)
            {
                float k = Mathf.Clamp(mean / Mathf.Max(1f, low[i]), 0.65f, 1.8f);
                for (int j = 0; j < 3; j++) px[i * 4 + j] = (byte)Mathf.Min(255f, px[i * 4 + j] * k);
            }
            var even = Godot.Image.CreateFromData(w, h, false, Godot.Image.Format.Rgba8, px);
            even.GenerateMipmaps();
            return Godot.ImageTexture.CreateFromImage(even);
        }

        /// <summary>A box blur of radius r that wraps round the edges, rows then columns, with running sums.</summary>
        private static void Blur(float[] v, int w, int h, int r)
        {
            var line = new float[Mathf.Max(w, h)];
            void Pass(int n, int start, int step)
            {
                for (int i = 0; i < n; i++) line[i] = v[start + i * step];
                float s = 0f;
                for (int i = -r; i <= r; i++) s += line[(i % n + n) % n];
                for (int i = 0; i < n; i++)
                {
                    v[start + i * step] = s / (2 * r + 1);
                    s += line[(i + r + 1) % n] - line[((i - r) % n + n) % n];
                }
            }
            for (int y = 0; y < h; y++) Pass(w, y * w, 1);
            for (int x = 0; x < w; x++) Pass(h, x, w);
        }
    }
}
