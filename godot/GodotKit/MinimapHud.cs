using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public enum MapMarkerShape
    {
        Dot = 0,
        BossRing = 1,
        Diamond = 2,
        Square = 3,
        Arrow = 4,
        Companion = 5
    }

    public readonly struct MapMarker
    {
        public readonly Vector2 WorldXZ;
        public readonly Color Color;
        public readonly float Radius;
        public readonly MapMarkerShape Shape;
        public readonly float AngleRad;
        public readonly bool ClampToEdge;
        public readonly string Label;

        public MapMarker(Vector2 worldXZ, Color color, float radius = 3.0f)
            : this(worldXZ, color, radius, MapMarkerShape.Dot, 0f, true, "")
        {
        }

        public MapMarker(
            Vector2 worldXZ,
            Color color,
            float radius,
            MapMarkerShape shape,
            float angleRad = 0f,
            bool clampToEdge = false,
            string label = "")
        {
            WorldXZ = worldXZ;
            Color = color;
            Radius = radius;
            Shape = shape;
            AngleRad = angleRad;
            ClampToEdge = clampToEdge;
            Label = label ?? "";
        }
    }

    /// <summary>
    /// Reusable top-right 512m brass-framed topographic minimap Control with ring-buffer tile
    /// rendering, live floating island card overlay, night blue paper tint, edge home/rope/bike
    /// markers, awake enemy dots, companion dots, and 100m scale bar. Engine-free.
    /// </summary>
    public partial class MinimapHud : Control
    {
        private static readonly Color Brass = new Color(0.76f, 0.60f, 0.30f, 0.95f);
        private static readonly Color Board = new Color(0.082f, 0.064f, 0.050f, 0.96f);
        private static readonly Color Ink = new Color(0.20f, 0.13f, 0.08f, 1f);
        private static readonly Color Rim = new Color(0.07f, 0.05f, 0.04f, 0.92f);
        private static readonly Color PlayerRed = new Color(0.93f, 0.16f, 0.12f, 1f);

        public float WorldRange { get; set; } = 512f;
        /// <summary>Pinned in the top-right corner; false when a container lays it out.</summary>
        public bool Corner { get; set; } = true;

        private Vector2 _playerXZ;
        private float _playerYaw;
        private readonly List<MapMarker> _markers = new();

        // Ring-buffered tile source
        private Texture2D _tileTexture;
        private Vector2 _tileSrcOriginPx;
        private float _tileWindowPx = 256f;
        private float _tileTexSizePx = 320f;
        private Color _paperTint = Colors.White;

        // Live island card overlay
        private Texture2D _islandTexture;
        private Vector2 _islandCenterXZ;
        private Vector2 _islandSizeWorld;
        private float _islandAlpha = 0f;

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            ProcessPriority = 1000;   // after whoever updates it this frame
            if (!Corner) return;
            CustomMinimumSize = new Vector2(208f, 208f);
            AnchorLeft = 1f;
            AnchorRight = 1f;
            AnchorTop = 0f;
            AnchorBottom = 0f;
            OffsetLeft = -226f;
            OffsetRight = -18f;
            OffsetTop = 18f;
            OffsetBottom = 226f;
        }

        public void SetFrameInset(float inset)
        {
            if (!Corner) return;
            OffsetLeft = -226f - inset;
            OffsetRight = -18f - inset;
        }

        public void SetMarkers(IEnumerable<MapMarker> markers)
        {
            _markers.Clear();
            if (markers != null) _markers.AddRange(markers);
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

        public void UpdatePlayer(Vector3 worldPos, float yawRad)
        {
            _playerXZ = new Vector2(worldPos.X, worldPos.Z);
            _playerYaw = yawRad;
        }

        private int _drawn;

        /// <summary>Drawn again only when it would look different: the paper or a marker moves half a pixel, an arrow turns a degree.</summary>
        public override void _Process(double delta)
        {
            int now = Signature();
            if (now == _drawn) return;
            _drawn = now;
            QueueRedraw();
        }

        private int Signature()
        {
            const float Steps = 2f;   // to the half pixel
            float scale = (Size.X - 16f) / Mathf.Max(1f, WorldRange) * Steps;
            float texel = (Size.X - 16f) / Mathf.Max(1f, _tileWindowPx) * Steps;
            var h = new HashCode();
            h.Add(Size);
            h.Add(WorldRange);
            h.Add(Mathf.RoundToInt(_playerXZ.X * scale));
            h.Add(Mathf.RoundToInt(_playerXZ.Y * scale));
            h.Add(Mathf.RoundToInt(Mathf.RadToDeg(_playerYaw)));
            h.Add(_tileTexture);
            h.Add(Mathf.RoundToInt(_tileSrcOriginPx.X * texel));
            h.Add(Mathf.RoundToInt(_tileSrcOriginPx.Y * texel));
            h.Add(_tileWindowPx);
            h.Add(_tileTexSizePx);
            h.Add(_paperTint.ToRgba32());
            h.Add(_islandTexture);
            h.Add(Mathf.RoundToInt(_islandCenterXZ.X * scale));
            h.Add(Mathf.RoundToInt(_islandCenterXZ.Y * scale));
            h.Add(_islandSizeWorld);
            h.Add(Mathf.RoundToInt(_islandAlpha * 255f));
            h.Add(_markers.Count);
            foreach (MapMarker m in _markers)
            {
                h.Add(Mathf.RoundToInt(m.WorldXZ.X * scale));
                h.Add(Mathf.RoundToInt(m.WorldXZ.Y * scale));
                h.Add(m.Color.ToRgba32());
                h.Add(m.Radius);
                h.Add(m.Shape);
                h.Add(Mathf.RoundToInt(Mathf.RadToDeg(m.AngleRad)));
                h.Add(m.ClampToEdge);
            }
            return h.ToHashCode();
        }

        public override void _Draw()
        {
            const float pad = 8f;
            Rect2 outer = new Rect2(Vector2.Zero, Size);
            Rect2 win = new Rect2(pad, pad, Size.X - 2f * pad, Size.Y - 2f * pad);
            Vector2 center = win.Position + win.Size * 0.5f;
            float scale = win.Size.X / Mathf.Max(1f, WorldRange);

            // Brass-framed board with 4 corner rivets
            DrawRect(outer, Board);
            DrawRect(new Rect2(4f, 4f, Size.X - 8f, Size.Y - 8f), Brass, filled: false, width: 2f);
            this.DrawDisc(new Vector2(4.5f, 4.5f), 3.5f, Brass);
            this.DrawDisc(new Vector2(Size.X - 4.5f, 4.5f), 3.5f, Brass);
            this.DrawDisc(new Vector2(4.5f, Size.Y - 4.5f), 3.5f, Brass);
            this.DrawDisc(new Vector2(Size.X - 4.5f, Size.Y - 4.5f), 3.5f, Brass);

            // Paper / streamed topographic tiles
            if (_tileTexture != null)
            {
                DrawWrappedRingTexture(this, _tileTexture, win, _tileSrcOriginPx, _tileWindowPx, _tileTexSizePx, _paperTint);
            }
            else
            {
                DrawRect(win, new Color(0.87f, 0.81f, 0.69f, 0.92f) * _paperTint);
            }

            // Live island card (north = +Z -> -Y on screen)
            if (_islandTexture != null && _islandAlpha > 0.01f && _islandSizeWorld.X > 1f && _islandSizeWorld.Y > 1f)
            {
                Vector2 rel = WorldToScreenOffset(_islandCenterXZ, _playerXZ, scale);
                Vector2 cardSz = _islandSizeWorld * scale;
                Rect2 cardRect = new Rect2(center + rel - cardSz * 0.5f, cardSz);
                if (win.Intersects(cardRect))
                {
                    Rect2 clipped = win.Intersection(cardRect);
                    Vector2 texSz = _islandTexture.GetSize();
                    Vector2 uv0 = (clipped.Position - cardRect.Position) / cardRect.Size * texSz;
                    Vector2 uvSz = clipped.Size / cardRect.Size * texSz;
                    Color cardTint = new Color(_paperTint.R, _paperTint.G, _paperTint.B, _islandAlpha);
                    DrawTextureRectRegion(_islandTexture, clipped, new Rect2(uv0, uvSz), cardTint);
                }
            }

            // Soft border vignette inside window
            DrawRect(win, new Color(0.08f, 0.06f, 0.04f, 0.35f), filled: false, width: 2f);

            // North badge
            Vector2 northPos = new Vector2(center.X, win.Position.Y + 10f);
            this.DrawDisc(northPos, 8f, Board);
            DrawString(ThemeDB.FallbackFont, northPos + new Vector2(-6f, 4f), "N", HorizontalAlignment.Center, 12f, 11, new Color(0.93f, 0.85f, 0.66f));

            // scale bar: 100 m on the open ground, 10 m on a floor plan
            float barM = WorldRange >= 200f ? 100f : 10f;
            float barPx = barM * scale;
            float barY = win.End.Y - 11f;
            float barX = win.Position.X + 9f;
            DrawLine(new Vector2(barX, barY), new Vector2(barX + barPx, barY), Ink, 2f);
            DrawLine(new Vector2(barX, barY - 4f), new Vector2(barX, barY + 4f), Ink, 2f);
            DrawLine(new Vector2(barX + barPx, barY - 4f), new Vector2(barX + barPx, barY + 4f), Ink, 2f);
            DrawString(ThemeDB.FallbackFont, new Vector2(barX, barY - 6f), $"{barM:0} m", HorizontalAlignment.Left, 64f, 10, Ink);

            // Overlay markers
            float halfW = win.Size.X * 0.5f - 8f;
            float halfH = win.Size.Y * 0.5f - 8f;
            for (int i = 0; i < _markers.Count; i++)
            {
                MapMarker m = _markers[i];
                Vector2 rel = WorldToScreenOffset(m.WorldXZ, _playerXZ, scale);
                bool inside = Mathf.Abs(rel.X) <= halfW && Mathf.Abs(rel.Y) <= halfH;
                if (!inside && !m.ClampToEdge) continue;

                Vector2 drawPos = inside
                    ? center + rel
                    : center + rel * (Mathf.Min(halfW / Mathf.Max(0.01f, Mathf.Abs(rel.X)), halfH / Mathf.Max(0.01f, Mathf.Abs(rel.Y))));
                DrawMarkerGlyph(drawPos, m);
            }

            // Player red arrow
            DrawRotatedArrow(center, _playerYaw, 8.5f, PlayerRed, Rim);
        }

        private void DrawMarkerGlyph(Vector2 pos, MapMarker m)
        {
            switch (m.Shape)
            {
                case MapMarkerShape.BossRing:
                    this.DrawDisc(pos, m.Radius + 2.5f, Rim);
                    this.DrawDisc(pos, m.Radius, m.Color);
                    break;
                case MapMarkerShape.Diamond:
                {
                    float r = m.Radius + 2f;
                    this.DrawSmallPolygon(new[]
                    {
                        pos + new Vector2(0f, -r - 1.5f),
                        pos + new Vector2(r + 1.5f, 0f),
                        pos + new Vector2(0f, r + 1.5f),
                        pos + new Vector2(-r - 1.5f, 0f)
                    }, Rim);
                    this.DrawSmallPolygon(new[]
                    {
                        pos + new Vector2(0f, -r),
                        pos + new Vector2(r, 0f),
                        pos + new Vector2(0f, r),
                        pos + new Vector2(-r, 0f)
                    }, m.Color);
                    break;
                }
                case MapMarkerShape.Square:
                {
                    float r = m.Radius;
                    DrawRect(new Rect2(pos - Vector2.One * (r + 1.5f), Vector2.One * (2f * (r + 1.5f))), Rim);
                    DrawRect(new Rect2(pos - Vector2.One * r, Vector2.One * (2f * r)), m.Color);
                    break;
                }
                case MapMarkerShape.Arrow:
                    DrawRotatedArrow(pos, m.AngleRad, m.Radius + 2.5f, m.Color, Rim);
                    break;
                case MapMarkerShape.Companion:
                    this.DrawDisc(pos, m.Radius + 2f, Rim);
                    this.DrawDisc(pos, m.Radius, m.Color);
                    break;
                default:
                    this.DrawDisc(pos, m.Radius + 1.5f, Rim);
                    this.DrawDisc(pos, m.Radius, m.Color);
                    break;
            }
        }

        /// <summary>Which way a yaw looks on this paper: the body faces (-sin, -cos) in XZ and +Z is up.</summary>
        public static Vector2 Heading(float yawRad) => new Vector2(-Mathf.Sin(yawRad), Mathf.Cos(yawRad));

        private void DrawRotatedArrow(Vector2 pos, float yawRad, float size, Color fill, Color rim)
        {
            Vector2 fwd = Heading(yawRad);
            Vector2 right = new Vector2(-fwd.Y, fwd.X);
            float rimScale = size + 2.2f;
            this.DrawSmallPolygon(new[]
            {
                pos + fwd * rimScale,
                pos - fwd * (rimScale * 0.6f) + right * (rimScale * 0.6f),
                pos - fwd * (rimScale * 0.6f) - right * (rimScale * 0.6f)
            }, rim);
            this.DrawSmallPolygon(new[]
            {
                pos + fwd * size,
                pos - fwd * (size * 0.6f) + right * (size * 0.6f),
                pos - fwd * (size * 0.6f) - right * (size * 0.6f)
            }, fill);
        }

        public static Vector2 WorldToScreenOffset(Vector2 worldXZ, Vector2 centerXZ, float scale)
        {
            return new Vector2((worldXZ.X - centerXZ.X) * scale, -(worldXZ.Y - centerXZ.Y) * scale);
        }

        /// <summary>Draws a wrapped square region [srcOriginPx, srcOriginPx + windowPx] from a toroidal ring texture onto destRect.</summary>
        public static void DrawWrappedRingTexture(
            CanvasItem canvas,
            Texture2D tex,
            Rect2 destRect,
            Vector2 srcOriginPx,
            float windowPx,
            float texSizePx,
            Color tint) =>
            DrawWrappedRingTexture(canvas, tex, destRect, srcOriginPx, new Vector2(windowPx, windowPx), texSizePx, tint);

        /// <summary>The same for a window that is not square.</summary>
        public static void DrawWrappedRingTexture(
            CanvasItem canvas,
            Texture2D tex,
            Rect2 destRect,
            Vector2 srcOriginPx,
            Vector2 windowPx,
            float texSizePx,
            Color tint)
        {
            if (tex == null || windowPx.X <= 0f || windowPx.Y <= 0f || texSizePx <= 0f) return;

            float sx0 = Mathf.PosMod(srcOriginPx.X, texSizePx);
            float sy0 = Mathf.PosMod(srcOriginPx.Y, texSizePx);
            float remX = windowPx.X;
            float dstX = destRect.Position.X;
            float scaleX = destRect.Size.X / windowPx.X;
            float scaleY = destRect.Size.Y / windowPx.Y;

            float curSx = sx0;
            while (remX > 0.01f)
            {
                float sliceW = Mathf.Min(remX, texSizePx - curSx);
                float dstW = sliceW * scaleX;

                float remY = windowPx.Y;
                float dstY = destRect.Position.Y;
                float curSy = sy0;
                while (remY > 0.01f)
                {
                    float sliceH = Mathf.Min(remY, texSizePx - curSy);
                    float dstH = sliceH * scaleY;

                    canvas.DrawTextureRectRegion(
                        tex,
                        new Rect2(dstX, dstY, dstW, dstH),
                        new Rect2(curSx, curSy, sliceW, sliceH),
                        tint);

                    remY -= sliceH;
                    dstY += dstH;
                    curSy = 0f;
                }

                remX -= sliceW;
                dstX += dstW;
                curSx = 0f;
            }
        }
    }
}
