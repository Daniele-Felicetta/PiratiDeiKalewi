#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

using ProcTheme = PryingEyes.Proc.Theme;
using ProcSide = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    public sealed class ShellStyle
    {
        public Material Wall = null!;
        public Material Floor = null!;
        public Material Ceiling = null!;
        public Material Stair = null!;
    }

    /// <summary>The materials of the port's own room shells by theme: walls, floors, ceilings and stairs. These are the
    /// insides of the cathedral and the stairs; the rooms of the buildings and dungeons are dressed one by one
    /// (DesertInteriors), and what is seen from outdoors is drawn by Scripts/Facades.</summary>
    public static class ShellKit
    {
        private static readonly Dictionary<int, ShellStyle> Cache = new();
        private static Texture2D? _texStone, _texStoneNorm, _texWood, _texPlaster, _texPlasterNorm;

        private const float PlasterGain = 1.35f;
        private const float StoneGain = 1.25f;
        private const float ColdGain = 1.35f;

        private static Color Wash(float r, float g, float b)
        {
            float m = (r + g + b) / 3f;
            return new Color(
                Mathf.Lerp(r, m, 0.35f) * PlasterGain,
                Mathf.Lerp(g, m, 0.35f) * PlasterGain,
                Mathf.Lerp(b, m, 0.35f) * PlasterGain);
        }

        private static readonly Color[] Plaster =
        {
            Wash(0.84f, 0.74f, 0.58f),
            Wash(0.82f, 0.66f, 0.44f),
            Wash(0.80f, 0.56f, 0.47f),
            Wash(0.88f, 0.85f, 0.80f),
            Wash(0.62f, 0.71f, 0.80f),
            Wash(0.70f, 0.72f, 0.52f)
        };

        private static readonly Color[] Stone =
        {
            new Color(0.68f * StoneGain, 0.62f * StoneGain, 0.55f * StoneGain),
            new Color(0.56f * StoneGain, 0.60f * StoneGain, 0.64f * StoneGain),
            new Color(0.45f * StoneGain, 0.45f * StoneGain, 0.48f * StoneGain),
            new Color(0.74f * StoneGain, 0.63f * StoneGain, 0.48f * StoneGain)
        };

        private static readonly Color[] Cold =
        {
            new Color(0.68f * ColdGain, 0.68f * ColdGain, 0.69f * ColdGain),
            new Color(0.72f * ColdGain, 0.70f * ColdGain, 0.56f * ColdGain),
            new Color(0.58f * ColdGain, 0.65f * ColdGain, 0.72f * ColdGain)
        };

        // Unity's theatre walls: its dark plaster (tint 0.44) times the palette, doubled
        private static readonly Color[] Dark =
        {
            new Color(0.88f, 0.86f, 0.84f),
            new Color(1.67f, 0.77f, 0.76f),
            new Color(0.84f, 0.96f, 1.09f)
        };

        private static Material MakePbr(Color color, float roughness, Texture2D? albedo = null, Texture2D? normal = null)
        {
            var m = new StandardMaterial3D { AlbedoColor = color, Roughness = roughness };
            if (albedo != null)
            {
                m.AlbedoTexture = albedo;
                m.Uv1Triplanar = true;
                m.Uv1Scale = new Vector3(0.45f, 0.45f, 0.45f);
            }
            if (normal != null)
            {
                m.NormalEnabled = true;
                m.NormalTexture = normal;
            }
            return m;
        }

        public static ShellStyle For(ProcTheme theme, bool church, int palette)
        {
            palette = palette < 0 ? -palette : palette;
            int key = ((int)theme * 2 + (church ? 1 : 0)) * 64 + (palette & 63);
            if (Cache.TryGetValue(key, out var cached)) return cached;

            _texStone ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_muro_base.png");
            _texStoneNorm ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/pietra_muro_normal.png");
            _texPlaster ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/intonaco_base.png");
            _texPlasterNorm ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/intonaco_normal.png");
            _texWood ??= AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/noce_base.png");

            var st = new ShellStyle();
            if (church && PryingEyes.Edition.Pirate)
            {
                // the island-ship's rooms and the stairs of a tower: planks, a deck underfoot, dark timber overhead
                var plank = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/parquet_base.png");
                var grain = AssetLoader.LoadTextureOrNull("res://assets/Textures/Hotel/parquet_normal.png");
                float warm = palette % 3 == 1 ? 0.84f : palette % 3 == 2 ? 1.14f : 1f;
                st.Wall = MakePbr(new Color(2.1f * warm, 1.75f * warm, 1.4f * warm), 0.72f, plank, grain);
                st.Floor = MakePbr(new Color(1.55f, 1.35f, 1.15f), 0.7f, plank, grain);
                st.Ceiling = MakePbr(new Color(1.7f, 1.45f, 1.2f), 0.8f, _texWood);
                st.Stair = st.Ceiling;
            }
            else if (church)
            {
                Color c = Stone[palette % Stone.Length];
                st.Wall = MakePbr(c, 0.88f, _texStone, _texStoneNorm);
                st.Floor = MakePbr(c * 0.62f, 0.90f, _texStone, _texStoneNorm);
                st.Ceiling = MakePbr(c * 1.12f, 0.82f, _texStone, _texStoneNorm);
                st.Stair = st.Ceiling;
            }
            else
            {
                if (theme == ProcTheme.Teatro)
                {
                    st.Wall = MakePbr(Dark[palette % Dark.Length], 0.86f, _texPlaster, _texPlasterNorm);
                    st.Floor = MakePbr(new Color(0.34f, 0.32f, 0.31f), 0.90f, _texStone);
                    st.Ceiling = MakePbr(new Color(0.78f, 0.64f, 0.42f), 0.78f, _texStone);
                }
                else if (theme == ProcTheme.Sanatorio)
                {
                    st.Wall = MakePbr(Cold[palette % Cold.Length], 0.85f, _texPlaster, _texPlasterNorm);
                    st.Floor = MakePbr(new Color(0.42f, 0.44f, 0.45f), 0.90f, _texStone);
                    st.Ceiling = MakePbr(new Color(0.76f, 0.76f, 0.74f), 0.80f, _texStone);
                }
                else
                {
                    st.Wall = MakePbr(Plaster[palette % Plaster.Length], 0.88f, _texPlaster, _texPlasterNorm);
                    st.Floor = MakePbr(new Color(0.46f, 0.40f, 0.33f), 0.90f, _texStone);
                    st.Ceiling = MakePbr(new Color(0.84f, 0.76f, 0.62f), 0.82f, _texStone);
                }
                st.Stair = MakePbr(new Color(0.24f, 0.31f, 0.22f), 0.72f, _texWood);
            }

            Cache[key] = st;
            return st;
        }
    }
}
