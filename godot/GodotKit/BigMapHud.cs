using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable full-screen parchment dossier map toggled with M. Supports zoom/pan, live
    /// topographic background or ring-buffered tile texture, live flying island card, night tint,
    /// directional markers, and world legend. Engine-free and game-agnostic.
    /// </summary>
    public partial class BigMapHud : Control
    {
        private static readonly Color Brass = new Color(0.76f, 0.60f, 0.30f, 0.96f);
        private static readonly Color Board = new Color(0.082f, 0.064f, 0.050f, 0.95f);
        private static readonly Color Ink = new Color(0.18f, 0.12f, 0.08f, 1f);
        private static readonly Color Rim = new Color(0.07f, 0.05f, 0.04f, 0.92f);

        public float WorldRange { get; set; } = 900f;
        public float ZoomFactor { get; private set; } = 1.0f;
        public Vector2 PanOffsetMeters { get; private set; } = Vector2.Zero;
        /// <summary>Where the sheet is centred; null follows the player.</summary>
        public Vector2? CentreXZ { get; set; }
        public string Title { get; set; } = "CARTA";
        public const string MouseControls = "Trascina: sposta · Tasto dx: centra · M: chiudi";
        /// <summary>How the open map is worked, written next to its title.</summary>
        public string Controls { get; set; } = MouseControls;
        /// <summary>The key under the sheet.</summary>
        public IReadOnlyList<(Color colour, string label)> Legend { get; set; } = System.Array.Empty<(Color, string)>();

        private Vector2 _playerXZ;
        private float _playerYaw = 0f;
        private readonly List<MapMarker> _markers = new();
        private Texture2D _bgTexture;
        private bool _dragging = false;
        private float _scale = 1f; // screen px per metre, as last drawn

        // Optional ring-buffer tile source & island card
        private Texture2D _tileTexture;
        private Vector2 _tileSrcOriginPx;
        private float _tileWindowPx = 256f;
        private float _tileTexSizePx = 320f;
        private Color _paperTint = Colors.White;

        private Texture2D _islandTexture;
        private Vector2 _islandCenterXZ;
        private Vector2 _islandSizeWorld;
        private float _islandAlpha = 0f;

        public void SetBackgroundTexture(Texture2D tex)
        {
            _bgTexture = tex;
            if (Visible) QueueRedraw();
        }

        public void SetTileSource(
            Texture2D ringTexture,
            Vector2 srcTopLeftPx,
            float windowPx,
            float texSizePx,
            Color paperTint)
        {
            _tileTexture = ringTexture;
            _tileSrcOriginPx = srcTopLeftPx;
            _tileWindowPx = Mathf.Max(1f, windowPx);
            _tileTexSizePx = Mathf.Max(1f, texSizePx);
            _paperTint = paperTint;
        }

        public void SetIslandCard(Texture2D islandTexture, Vector2 centerWorldXZ, Vector2 sizeWorldMeters, float alpha)
        {
            _islandTexture = islandTexture;
            _islandCenterXZ = centerWorldXZ;
            _islandSizeWorld = sizeWorldMeters;
            _islandAlpha = Mathf.Clamp(alpha, 0f, 1f);
        }

        public override void _Ready()
        {
            Visible = false;
            MouseFilter = MouseFilterEnum.Stop;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); // the preset alone would keep today's size
        }

        public void Toggle()
        {
            Visible = !Visible;
            if (Visible) PanOffsetMeters = Vector2.Zero;
            _dragging = false;
            QueueRedraw();
        }

        public void ResetView()
        {
            ZoomFactor = 1.0f;
            PanOffsetMeters = Vector2.Zero;
            QueueRedraw();
        }

        public void UpdateData(Vector3 playerPos, IReadOnlyList<MapMarker> markers)
        {
            UpdateData(playerPos, _playerYaw, markers);
        }

        public void UpdateData(Vector3 playerPos, float yawRad, IReadOnlyList<MapMarker> markers)
        {
            _playerXZ = new Vector2(playerPos.X, playerPos.Z);
            _playerYaw = yawRad;
            _markers.Clear();
            if (markers != null) _markers.AddRange(markers);
            if (Visible) QueueRedraw();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (!Visible) return;

            if (@event is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
                {
                    ZoomFactor = Mathf.Clamp(ZoomFactor * 1.15f, 0.45f, 3.0f);
                    QueueRedraw();
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
                {
                    ZoomFactor = Mathf.Clamp(ZoomFactor / 1.15f, 0.45f, 3.0f);
                    QueueRedraw();
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    _dragging = mb.Pressed;
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
                {
                    ResetView();
                    AcceptEvent();
                }
            }
            else if (@event is InputEventMouseMotion mm && _dragging)
            {
                float metersPerPx = 1f / Mathf.Max(0.001f, _scale);
                PanOffsetMeters += new Vector2(-mm.Relative.X * metersPerPx, mm.Relative.Y * metersPerPx);
                PanOffsetMeters = PanOffsetMeters.LimitLength(2200f);
                QueueRedraw();
                AcceptEvent();
            }
        }

        public override void _Draw()
        {
            if (!Visible) return;

            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.02f, 0.015f, 0.60f));

            Vector2 size = new Vector2(Mathf.Min(Size.X * 0.80f, 700f), Mathf.Min(Size.Y * 0.82f, 700f));
            Vector2 topLeft = (Size - size) * 0.5f;
            Rect2 frame = new Rect2(topLeft, size);
            DrawRect(frame, Board);
            DrawRect(frame, Brass, filled: false, width: 2.5f);

            Rect2 mapRect = new Rect2(topLeft.X + 14f, topLeft.Y + 42f, size.X - 28f, size.Y - 94f);
            Vector2 center = mapRect.Position + mapRect.Size * 0.5f;
            float halfRange = (WorldRange * 0.5f) / ZoomFactor;
            // the streamed paper fills the sheet; a fixed drawing fits inside it whole
            float side = CentreXZ.HasValue ? Mathf.Min(mapRect.Size.X, mapRect.Size.Y) : Mathf.Max(mapRect.Size.X, mapRect.Size.Y);
            float scale = side * 0.5f / Mathf.Max(1f, halfRange);
            _scale = scale;
            Vector2 viewCenterXZ = (CentreXZ ?? _playerXZ) + PanOffsetMeters;

            if (_bgTexture != null)
                DrawTextureRect(_bgTexture, mapRect, false, _paperTint);
            else
                DrawRect(mapRect, new Color(0.89f, 0.83f, 0.71f, 0.94f) * _paperTint);
            DrawTiles(mapRect, center, viewCenterXZ, scale);

            // Island card
            if (_islandTexture != null && _islandAlpha > 0.01f && _islandSizeWorld.X > 1f)
            {
                Vector2 rel = MinimapHud.WorldToScreenOffset(_islandCenterXZ, viewCenterXZ, scale);
                Vector2 cardSz = _islandSizeWorld * scale;
                Rect2 cardRect = new Rect2(center + rel - cardSz * 0.5f, cardSz);
                if (mapRect.Intersects(cardRect))
                {
                    Rect2 clipped = mapRect.Intersection(cardRect);
                    Vector2 texSz = _islandTexture.GetSize();
                    Vector2 uv0 = (clipped.Position - cardRect.Position) / cardRect.Size * texSz;
                    Vector2 uvSz = clipped.Size / cardRect.Size * texSz;
                    DrawTextureRectRegion(_islandTexture, clipped, new Rect2(uv0, uvSz), new Color(_paperTint.R, _paperTint.G, _paperTint.B, _islandAlpha));
                }
            }

            DrawRect(mapRect, Ink, filled: false, width: 2f);

            // Header
            DrawString(ThemeDB.FallbackFont, topLeft + new Vector2(18f, 27f),
                $"{Title}  (Zoom {ZoomFactor:0.0}x · {Controls})",
                HorizontalAlignment.Left, size.X - 36f, 14, new Color(0.95f, 0.88f, 0.70f));

            // Markers
            float halfW = mapRect.Size.X * 0.5f - 8f;
            float halfH = mapRect.Size.Y * 0.5f - 8f;
            for (int i = 0; i < _markers.Count; i++)
            {
                MapMarker m = _markers[i];
                Vector2 rel = MinimapHud.WorldToScreenOffset(m.WorldXZ, viewCenterXZ, scale);
                bool inside = Mathf.Abs(rel.X) <= halfW && Mathf.Abs(rel.Y) <= halfH;
                if (!inside && !m.ClampToEdge) continue;

                Vector2 drawPos = inside
                    ? center + rel
                    : center + rel * Mathf.Min(halfW / Mathf.Max(0.01f, Mathf.Abs(rel.X)), halfH / Mathf.Max(0.01f, Mathf.Abs(rel.Y)));
                DrawCircle(drawPos, m.Radius * 1.35f + 1.5f, Rim);
                DrawCircle(drawPos, m.Radius * 1.35f, m.Color);
                if (!string.IsNullOrEmpty(m.Label) && inside)
                    DrawString(ThemeDB.FallbackFont, drawPos + new Vector2(8f, 4f), m.Label, HorizontalAlignment.Left, 110f, 11, Ink);
            }

            // Player directional arrow
            Vector2 pRel = MinimapHud.WorldToScreenOffset(_playerXZ, viewCenterXZ, scale);
            if (Mathf.Abs(pRel.X) <= halfW && Mathf.Abs(pRel.Y) <= halfH)
            {
                Vector2 pPos = center + pRel;
                Vector2 fwd = MinimapHud.Heading(_playerYaw);
                Vector2 right = new Vector2(-fwd.Y, fwd.X);
                DrawColoredPolygon(new[] { pPos + fwd * 10f, pPos - fwd * 6f + right * 6f, pPos - fwd * 6f - right * 6f },
                    new Color(0.85f, 0.14f, 0.10f));
            }

            // Key footer
            float ly = mapRect.End.Y + 26f;
            float lx = topLeft.X + 20f;
            foreach (var (colour, label) in Legend)
                DrawLegendItem(ref lx, ly, colour, label);
        }

        /// <summary>The streamed paper covers WorldRange metres around the player: draw whatever part of it the view
        /// shows, wherever the zoom and the drag put it.</summary>
        private void DrawTiles(Rect2 mapRect, Vector2 center, Vector2 viewCentreXZ, float scale)
        {
            if (_tileTexture == null || _tileWindowPx <= 0f) return;
            float metresPerPx = WorldRange / _tileWindowPx;
            var loaded = new Rect2(_playerXZ - Vector2.One * (WorldRange * 0.5f), Vector2.One * WorldRange); // x, z
            var view = new Rect2(viewCentreXZ - mapRect.Size * 0.5f / scale, mapRect.Size / scale);
            var part = loaded.Intersection(view);
            if (part.Size.X <= 0f || part.Size.Y <= 0f) return;

            var dest = new Rect2(center + new Vector2(part.Position.X - viewCentreXZ.X, -(part.End.Y - viewCentreXZ.Y)) * scale, part.Size * scale);
            var source = _tileSrcOriginPx + new Vector2(part.Position.X - loaded.Position.X, loaded.End.Y - part.End.Y) / metresPerPx;
            MinimapHud.DrawWrappedRingTexture(this, _tileTexture, dest, source, part.Size / metresPerPx, _tileTexSizePx, _paperTint);
        }

        private void DrawLegendItem(ref float x, float y, Color c, string label)
        {
            DrawCircle(new Vector2(x + 5f, y - 4f), 5f, c);
            DrawString(ThemeDB.FallbackFont, new Vector2(x + 14f, y), label, HorizontalAlignment.Left, 120f, 12, new Color(0.90f, 0.84f, 0.70f));
            x += 24f + label.Length * 6.5f;
        }
    }
}
