using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>A companion as the panel shows them.</summary>
    public struct CompanionState
    {
        public string Name;
        public int Index;               // 0 to 3: the number on the card and its colour
        public bool Waiting, Alive, Downed;
        public float Health;            // 0 to 1
        public float BleedLeft;         // seconds left to be raised, while down
        public float BleedFull;         // the seconds one has
        public float Distance;          // metres
        public float Bearing;           // radians from where this player looks, positive to their right
    }

    /// <summary>
    /// The companions' panel, on the left under the objective: one card each, with the number in its colour, the name, the
    /// health in figures and as a bar (the colour is never the only sign), how far they are and which way. Down: the card
    /// beats red and the bar is the time left to raise them. The player chooses its size.
    /// </summary>
    public partial class GameHud
    {
        private static readonly Color[] CompanionColors =
        {
            new(0.62f, 0.74f, 0.42f), new(0.47f, 0.64f, 0.96f), new(0.93f, 0.47f, 0.45f), new(0.95f, 0.78f, 0.38f)
        };
        private const float CardW = 224f, CardH = 50f, CardGap = 6f;

        private readonly List<CompanionState> _companions = new(3);
        private string _companionHeading = "";

        /// <summary>The size of the cards: 1 is the normal one.</summary>
        public float CompanionScale { get; set; } = 1f;

        /// <summary>The other players, up to three. No heading and nobody: no panel.</summary>
        public void SetCompanions(string heading, IReadOnlyList<CompanionState> mates)
        {
            _companionHeading = heading ?? "";
            _companions.Clear();
            for (int i = 0; mates != null && i < mates.Count && i < 3; i++) _companions.Add(mates[i]);
            QueueRedraw();
        }

        private void DrawCompanions(float leftX)
        {
            if (_companionHeading.Length == 0 && _companions.Count == 0) return;
            float k = Mathf.Clamp(CompanionScale, 0.6f, 1.8f);
            DrawSetTransform(new Vector2(leftX + 18f, 132f), 0f, new Vector2(k, k));
            DrawShadowText(new Vector2(2f, 11f), _companionHeading, HorizontalAlignment.Left, CardW, 11, Dim);
            for (int i = 0; i < _companions.Count; i++) DrawCompanion(_companions[i], 18f + i * (CardH + CardGap));
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }

        private void DrawCompanion(CompanionState m, float y)
        {
            Color colour = CompanionColors[Mathf.Clamp(m.Index, 0, CompanionColors.Length - 1)];
            bool down = m.Downed && m.Alive && !m.Waiting, dead = !m.Alive && !m.Waiting;
            var back = new Color(0.07f, 0.065f, 0.06f, 0.86f);
            if (down) back = back.Lerp(new Color(0.46f, 0.04f, 0.04f, 0.90f), 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(_clockSec * 6f)));
            if (dead) back = new Color(0.10f, 0.10f, 0.10f, 0.70f);
            DrawRect(new Rect2(0f, y, CardW, CardH), new Color(0.86f, 0.76f, 0.55f, 0.42f));
            DrawRect(new Rect2(1f, y + 1f, CardW - 2f, CardH - 2f), back);
            DrawRect(new Rect2(0f, y, 4f, CardH), colour);
            DrawCircle(new Vector2(23f, y + 25f), 14f, dead ? colour.Lerp(new Color(0.3f, 0.3f, 0.3f), 0.7f) : colour);
            DrawString(ThemeDB.FallbackFont, new Vector2(9f, y + 31f), (m.Index + 1).ToString(), HorizontalAlignment.Center, 28f, 17, new Color(0.06f, 0.05f, 0.04f));
            DrawShadowText(new Vector2(46f, y + 17f), m.Name ?? "", HorizontalAlignment.Left, 118f, 13, Ink);

            float bar = 0f;
            Color barColour = new(0.55f, 0.82f, 0.50f);
            string figure = "", note = "";
            if (m.Waiting) note = "In arrivo…";
            else if (dead) { figure = "MORTO"; note = "Torna all'ingresso…"; }
            else if (down)
            {
                figure = "A TERRA";
                note = $"Rialzalo: {Mathf.CeilToInt(m.BleedLeft)} s";
                bar = Mathf.Clamp(m.BleedLeft / Mathf.Max(1f, m.BleedFull), 0f, 1f);
                barColour = new Color(1f, 0.30f, 0.24f);
            }
            else
            {
                bar = Mathf.Clamp(m.Health, 0f, 1f);
                figure = $"{Mathf.RoundToInt(bar * 100f)}%";
                note = bar <= 0.3f ? "Ferito" : "";
                if (bar <= 0.6f) barColour = bar > 0.3f ? new Color(0.96f, 0.74f, 0.27f) : new Color(0.94f, 0.28f, 0.22f);
            }
            DrawShadowText(new Vector2(158f, y + 17f), figure, HorizontalAlignment.Right, 60f, 12, dead ? Dim : Ink);
            DrawRect(new Rect2(46f, y + 23f, 172f, 7f), new Color(0f, 0f, 0f, 0.65f));
            if (bar > 0f) DrawRect(new Rect2(46f, y + 23f, 172f * bar, 7f), barColour);
            DrawShadowText(new Vector2(46f, y + 43f), note, HorizontalAlignment.Left, 118f, 10, Dim);

            if (m.Waiting || !m.Alive) return;
            DrawShadowText(new Vector2(142f, y + 43f), $"{Mathf.RoundToInt(m.Distance)} m", HorizontalAlignment.Right, 54f, 11, Ink);
            if (m.Distance <= 2f) return;
            var at = new Vector2(209f, y + 39f);
            Vector2 Turned(float x, float z) => at + new Vector2(x, z).Rotated(m.Bearing);
            DrawColoredPolygon(new[] { Turned(0f, -7f), Turned(5f, 5f), Turned(0f, 2f), Turned(-5f, 5f) }, down ? new Color(1f, 0.30f, 0.24f) : Ink);
        }
    }
}
