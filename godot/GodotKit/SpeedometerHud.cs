using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable bottom-left-of-center circular vehicle speedometer + boost / reverse / altitude gauge
    /// (270-degree dial with brass bezel, cream/amber/red zone arc, ticks every 10 km/h, damped needle,
    /// TURBO indicator for bikes, and QUOTA X m indicator for planes). Engine-free and game-agnostic.
    /// </summary>
    public partial class SpeedometerHud : Control
    {
        private const float DialSize = 200f;
        private const float BaseFullKmh = 120f;
        private const float SweepDeg = 270f;
        private const float StartDeg = 135f;

        private static readonly Color Ink = new Color(0.93f, 0.89f, 0.80f, 1f);
        private static readonly Color Amber = new Color(1.0f, 0.62f, 0.16f, 1f);
        private static readonly Color NeedleRed = new Color(1.0f, 0.40f, 0.14f, 1f);
        private static readonly Color Brass = new Color(0.76f, 0.60f, 0.30f, 0.95f);

        private float _kmhTarget = 0f;
        private float _kmhNeedle = -1f;
        private float _topKmh = 85f;
        private float _boostKmh = 115f;
        private float _fullScaleKmh = BaseFullKmh;
        private bool _boosting = false;
        private bool _reversing = false;
        private bool _isPlane = false;
        private float _altitudeMeters = 0f;
        private string _vehicleName = "";

        public int DisplayedKmh => Mathf.RoundToInt(_kmhTarget);
        public bool IsTurboLit => !_isPlane && _boosting;
        public bool IsReverseShown => _reversing;

        public override void _Ready()
        {
            Visible = false;
            MouseFilter = MouseFilterEnum.Ignore;
            AnchorLeft = 0.5f;
            AnchorRight = 0.5f;
            AnchorTop = 1f;
            AnchorBottom = 1f;
            OffsetLeft = -362f;
            OffsetRight = -362f + DialSize;
            OffsetTop = -22f - DialSize;
            OffsetBottom = -22f;
            CustomMinimumSize = new Vector2(DialSize, DialSize);
            Size = new Vector2(DialSize, DialSize);
        }

        public override void _Process(double delta)
        {
            if (!Visible) return;
            float dt = Mathf.Max(0f, (float)delta);
            if (_kmhNeedle < 0f)
                _kmhNeedle = _kmhTarget;
            else
                _kmhNeedle = Mathf.Lerp(_kmhNeedle, _kmhTarget, 1f - Mathf.Exp(-16f * dt));
            QueueRedraw();
        }

        /// <summary>Backwards-compatible speedometer update signature used by DesertBootstrap until M7.</summary>
        public void UpdateSpeed(bool active, float kmh, float maxKmh, string vehicleName)
        {
            float top = Mathf.Max(40f, maxKmh * 0.78f);
            float boost = Mathf.Max(top + 10f, maxKmh);
            UpdateVehicle(active, kmh, top, boost, kmh > top + 1f, false, false, 0f, vehicleName);
        }

        public void UpdateVehicle(
            bool active,
            float kmh,
            float topKmh,
            float boostKmh,
            bool boosting,
            bool reversing,
            bool isPlane,
            float altitudeMeters,
            string vehicleName)
        {
            Visible = active;
            if (!active)
            {
                _kmhNeedle = -1f;
                return;
            }
            _kmhTarget = Mathf.Max(0f, kmh);
            _topKmh = Mathf.Max(20f, topKmh);
            _boostKmh = Mathf.Max(_topKmh + 4f, boostKmh);
            _fullScaleKmh = _boostKmh > BaseFullKmh - 2f ? 160f : BaseFullKmh;
            _boosting = boosting;
            _reversing = reversing;
            _isPlane = isPlane;
            _altitudeMeters = altitudeMeters;
            _vehicleName = vehicleName ?? "";
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (!Visible) return;

            Vector2 center = Size * 0.5f;
            float radius = Mathf.Min(Size.X, Size.Y) * 0.5f - 2f;

            // Dark circular dial & brass bezel
            this.DrawDisc(center, radius - 2f, new Color(0.06f, 0.05f, 0.045f, 0.78f));
            this.DrawArcBand(center, radius - 1f, 0f, Mathf.Tau, Brass, 3.0f);

            // 3-zone arc (-135 to +135 deg from top)
            float topFrac = Mathf.Clamp(_topKmh / _fullScaleKmh, 0f, 1f);
            float boostFrac = Mathf.Clamp(_boostKmh / _fullScaleKmh, topFrac, 1f);
            DrawZoneArc(center, radius - 9f, 0f, topFrac, new Color(0.84f, 0.85f, 0.82f, 0.92f));
            if (boostFrac > topFrac)
                DrawZoneArc(center, radius - 9f, topFrac, boostFrac, new Color(Amber.R, Amber.G, Amber.B, 0.95f));
            if (boostFrac < 1f)
                DrawZoneArc(center, radius - 9f, boostFrac, 1f, new Color(0.95f, 0.20f, 0.12f, 0.95f));

            // Ticks every 10 km/h, major every 20 km/h with labels
            int maxVal = (int)_fullScaleKmh;
            for (int v = 0; v <= maxVal; v += 10)
            {
                bool major = (v % 20) == 0;
                float frac = v / _fullScaleKmh;
                float phiRad = (-StartDeg + SweepDeg * frac) * Mathf.Pi / 180f;
                Vector2 dir = new Vector2(Mathf.Sin(phiRad), -Mathf.Cos(phiRad));
                float rIn = major ? radius - 23f : radius - 17f;
                float rOut = radius - 12f;
                Color tCol = v <= _topKmh + 1f ? Ink : Amber;
                DrawLine(center + dir * rIn, center + dir * rOut, tCol, major ? 2.2f : 1.2f);

                if (major)
                {
                    Vector2 labelPos = center + dir * (radius - 35f);
                    DrawString(ThemeDB.FallbackFont, labelPos + new Vector2(-15f, 4f), v.ToString(),
                        HorizontalAlignment.Center, 30f, 11, tCol);
                }
            }

            // TURBO / QUOTA indicator
            string topBadge = _isPlane ? $"QUOTA {Mathf.RoundToInt(_altitudeMeters)} m" : "TURBO";
            Color badgeCol = _isPlane ? Amber : new Color(Amber.R, Amber.G, Amber.B, _boosting ? 1.0f : 0.18f);
            DrawString(ThemeDB.FallbackFont, center + new Vector2(-46f, -30f), topBadge,
                HorizontalAlignment.Center, 92f, 11, badgeCol);

            // Digital km/h readout + unit / reverse R
            Color numCol = _kmhTarget > _topKmh + 1f ? Amber : Ink;
            DrawString(ThemeDB.FallbackFont, center + new Vector2(-45f, 62f), $"{Mathf.RoundToInt(_kmhTarget)}",
                HorizontalAlignment.Center, 90f, 30, numCol);
            DrawString(ThemeDB.FallbackFont, center + new Vector2(-40f, 79f), _reversing ? "km/h  R" : "km/h",
                HorizontalAlignment.Center, 80f, 11, new Color(Ink.R, Ink.G, Ink.B, 0.78f));

            // Needle
            float shownKmh = _kmhNeedle < 0f ? _kmhTarget : _kmhNeedle;
            float needleDeg = -StartDeg + SweepDeg * Mathf.Clamp(shownKmh / _fullScaleKmh, 0f, 1f);
            float nRad = needleDeg * Mathf.Pi / 180f;
            Vector2 nDir = new Vector2(Mathf.Sin(nRad), -Mathf.Cos(nRad));
            Vector2 nSide = new Vector2(nDir.Y, -nDir.X);
            Vector2[] needlePoly =
            {
                center + nDir * (radius - 16f),
                center + nSide * 3.5f - nDir * 14f,
                center - nSide * 3.5f - nDir * 14f
            };
            this.DrawSmallPolygon(needlePoly, NeedleRed);
            this.DrawDisc(center, 7.5f, new Color(0.05f, 0.04f, 0.035f, 0.96f));
            this.DrawDisc(center, 4.5f, NeedleRed);
        }

        private void DrawZoneArc(Vector2 center, float radius, float f0, float f1, Color col)
        {
            float a0 = (-StartDeg + SweepDeg * f0 - 90f) * Mathf.Pi / 180f;
            float a1 = (-StartDeg + SweepDeg * f1 - 90f) * Mathf.Pi / 180f;
            this.DrawArcBand(center, radius, a0, a1, col, 4.5f);
        }
    }
}
