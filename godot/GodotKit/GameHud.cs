using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public enum HudChipKind
    {
        Flame = 0,
        Sun = 1,
        Dawn = 2,
        Moon = 3
    }

    public readonly struct HudSlotPip
    {
        public readonly bool Occupied;
        public readonly bool Active;
        public readonly bool Upgraded;

        public HudSlotPip(bool occupied, bool active, bool upgraded)
        {
            Occupied = occupied;
            Active = active;
            Upgraded = upgraded;
        }
    }

    public readonly struct HudResourceEntry
    {
        public readonly string Name;
        public readonly int Count;
        public readonly Color Color;

        public HudResourceEntry(string name, int count, Color color)
        {
            Name = name ?? "";
            Count = count;
            Color = color;
        }
    }

    public readonly struct HudPerkBadge
    {
        public readonly string Label;
        public readonly Color Color;

        public HudPerkBadge(string label, Color color)
        {
            Label = label ?? "";
            Color = color;
        }
    }

    public readonly struct HudScoreboardRow
    {
        public readonly string Label;
        public readonly string Value;

        public HudScoreboardRow(string label, string value)
        {
            Label = label ?? "";
            Value = value ?? "";
        }
    }

    /// <summary>
    /// Reusable full-featured FPS / expedition HUD rendered cleanly via Control._Draw() and Label nodes:
    /// brass health medallion + delayed damage trail + shield arc, directional damage arcs + low-HP vignette,
    /// 4-tick hitmarkers, spread crosshair (hidden on ADS), golden home guide arrow, 2-line dynamic objective
    /// with 14s fade, midnight banner + toast + prompt, weapon/mag pips/equipment/magic/perks/resources strips,
    /// boss bar, medal popup, floating score popup, and Tab/F8 scoreboard overlay.
    /// Engine-free and game-agnostic.
    /// </summary>
    public partial class GameHud : Control
    {
        public static readonly Color Brass = new Color(0.80f, 0.63f, 0.33f, 1f);
        public static readonly Color Ink = new Color(0.93f, 0.89f, 0.80f, 1f);
        public static readonly Color Dim = new Color(0.80f, 0.81f, 0.80f, 0.96f);
        public static readonly Color ShieldBlue = new Color(0.50f, 0.74f, 0.96f, 1f);
        public static readonly Color HotRed = new Color(0.93f, 0.16f, 0.12f, 1f);
        public static readonly Color Gold = new Color(1.0f, 0.80f, 0.42f, 1f);

        public const float UltrawideAspect = 2.0f;
        /// <summary>Wider than this, the corners of the HUD stay in the middle of the screen (ultrawide monitors).</summary>
        public float FrameAspect { get; set; } = UltrawideAspect;
        private const float ObjectiveHoldSeconds = 14.0f;
        private const float ObjectiveFadeSeconds = 1.5f;
        private const float BannerDuration = 4.5f;
        private const float ToastDuration = 4.5f;
        private const float MedalDuration = 1.9f;
        private const float DamageArcDuration = 0.85f;
        private const float ScorePopDuration = 0.95f;

        // Vitals & trail
        private float _hp = 100f;
        private float _maxHp = 100f;
        private float _shield = 0f;
        private float _maxShield = 50f;
        private float _hpFrac = 1f;
        private float _trailFrac = 1f;
        private float _trailHold = 0f;
        private bool _vitalsInit = false;

        // Weapon & ammo
        private string _weaponName = "";
        private string _fireMode = "";
        private Color _weaponColor = Ink;
        private bool _weaponConsecrated = false;
        private int _mag = 0;
        private int _magSize = 15;
        private int _reserve = 0;
        private bool _reloading = false;
        private float _reloadProgress = 0f;
        private HudSlotPip _slot0 = new HudSlotPip(true, true, false);
        private HudSlotPip _slot1 = new HudSlotPip(false, false, false);
        private string _ammoOverrideText = "";

        // Points & kills
        private int _points = 0;
        private string _pointsLabel = "PUNTI";
        private int _oboli = 0;
        private int _kills = 0;

        // Chip & Objective
        private HudChipKind _chipKind = HudChipKind.Flame;
        private string _chipTopLabel = "ONDATA";
        private string _chipNumeral = "I";
        private string _objectiveLine1 = "";
        private string _objectiveLine2 = "";
        private string _objectiveKey = "";
        private float _objectiveAge = 99f;
        private float _glare = 0f;

        // Home arrow
        private bool _showHomeArrow = false;
        private float _homeAngleRad = 0f;
        private string _homeText = "";

        // Crosshair & Hitmarkers
        public bool PirateMarks { get; set; }
        private float _crosshairGap = 8f;
        private float _crosshairGapTarget = 8f;
        private float _adsFrac = 0f;
        private bool _isShotgun = false;
        private int _crosshairStyle = 0; // 0 = classic, 1 = dot, 2 = none

        private float _hitTimer = 0f;
        private float _hitDuration = 0.25f;
        private float _hitPopScale = 1.4f;
        private float _hitSizeScale = 1.0f;
        private Color _hitColor = Colors.White;

        // Directional damage arcs + vignette
        private readonly float[] _dmgTimers = new float[4];
        private readonly float[] _dmgAngles = new float[4];
        private int _dmgCursor = 0;
        private float _vignetteTimer = 0f;

        // Banners, toasts, prompts
        private string _bannerTitle = "";
        private string _bannerSub = "";
        private float _bannerTimer = 0f;
        private string _toastText = "";
        private float _toastTimer = 0f;
        private string _promptText = "";

        // Boss bar
        private bool _bossVisible = false;
        private string _bossName = "";
        private float _bossAlpha = 0f;
        private float _bossFrac = 1f;
        private float _bossLagFrac = 1f;

        // Equipment, Magic, Perks, Resources
        private int _equipHoly = 0;
        private int _equipLure = 0;
        private int _equipMine = 0;
        private bool _magicVisible = false;
        private float _essence = 0f;
        private float _essenceMax = 100f;
        private string _spellName = "";
        private float _spellCdFrac = 0f;
        private string _infusionName = "";
        private float _infusionCdFrac = 0f;
        private float _infusionActiveFrac = 0f;
        private string _infusionActiveLabel = "";
        private readonly List<HudPerkBadge> _perks = new();
        private bool _resourcesVisible = false;
        private string _resourcesTitle = "MAGAZZINO";
        private readonly List<HudResourceEntry> _resources = new();
        private string _resourceFeed = "";
        private Color _resourceFeedColor = Ink;
        private float _resourceFeedTimer = 0f;

        // Medal & Score popups
        private string _medalTitle = "";
        private string _medalSub = "";
        private float _medalTimer = 0f;
        private string _scorePopText = "";
        private int _scorePopValue;
        private float _scorePopTimer = 0f;

        // Scoreboard
        private bool _scoreboardOpen = false;
        private float _scoreboardAlpha = 0f;
        private string _scoreboardTitle = "";
        private readonly List<HudScoreboardRow> _scoreboardRows = new();

        private float _clockSec = 0f;
        private bool _useControllerMode = false;

        // Public inspection properties (useful for automated checks & controllers)
        public bool ScoreboardOpen => _scoreboardAlpha > 0.5f;
        public string CurrentObjective => string.IsNullOrEmpty(_objectiveLine2) ? _objectiveLine1 : $"{_objectiveLine1}\n{_objectiveLine2}";
        public string CurrentBanner => _bannerTimer > 0f ? _bannerTitle : "";
        public string CurrentMedal => _medalTimer > 0f ? _medalTitle : "";
        public int ActiveDamageArcs
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _dmgTimers.Length; i++) if (_dmgTimers[i] > 0f) count++;
                return count;
            }
        }

        public override void _Ready()
        {
            AnchorLeft = 0f;
            AnchorTop = 0f;
            AnchorRight = 1f;
            AnchorBottom = 1f;
            OffsetLeft = 0f;
            OffsetTop = 0f;
            OffsetRight = 0f;
            OffsetBottom = 0f;
            MouseFilter = MouseFilterEnum.Ignore;
            ProcessPriority = 1000;   // after whoever sets it this frame: what they set is drawn the same frame
        }

        public override void _Process(double delta)
        {
            float dt = Mathf.Max(0f, (float)delta);
            _clockSec += dt;

            // Vitals delayed damage trail
            if (_trailHold > 0f) _trailHold = Mathf.Max(0f, _trailHold - dt);
            else if (_trailFrac > _hpFrac) _trailFrac = Mathf.Max(_hpFrac, _trailFrac - dt * 0.45f);

            // Crosshair smooth interpolation
            _crosshairGap += (_crosshairGapTarget - _crosshairGap) * Mathf.Min(1f, 20f * dt);

            // Timers
            _objectiveAge += dt;
            if (_hitTimer > 0f) _hitTimer = Mathf.Max(0f, _hitTimer - dt);
            if (_vignetteTimer > 0f) _vignetteTimer = Mathf.Max(0f, _vignetteTimer - dt);
            if (_tintLeft > 0f) _tintLeft = Mathf.Max(0f, _tintLeft - dt);
            if (_bannerTimer > 0f) _bannerTimer = Mathf.Max(0f, _bannerTimer - dt);
            if (_toastTimer > 0f) _toastTimer = Mathf.Max(0f, _toastTimer - dt);
            if (_medalTimer > 0f) _medalTimer = Mathf.Max(0f, _medalTimer - dt);
            if (_scorePopTimer > 0f) _scorePopTimer = Mathf.Max(0f, _scorePopTimer - dt);
            if (_resourceFeedTimer > 0f) _resourceFeedTimer = Mathf.Max(0f, _resourceFeedTimer - dt);

            for (int i = 0; i < _dmgTimers.Length; i++)
                if (_dmgTimers[i] > 0f) _dmgTimers[i] = Mathf.Max(0f, _dmgTimers[i] - dt);

            // Boss bar fade & lag
            _bossAlpha = Mathf.MoveToward(_bossAlpha, _bossVisible ? 1f : 0f, dt * (_bossVisible ? 1.5f : 0.8f));
            if (_bossLagFrac < _bossFrac) _bossLagFrac = _bossFrac;
            else _bossLagFrac = Mathf.MoveToward(_bossLagFrac, _bossFrac, dt * 0.45f);

            // Scoreboard alpha
            _scoreboardAlpha = Mathf.MoveToward(_scoreboardAlpha, _scoreboardOpen ? 1f : 0f, dt * 8f);

            // drawn again only when what it shows has changed, and while something on it moves by itself (one frame
            // more when that stops, to draw where it ended)
            bool moving = Moving();
            int shown = Signature();
            if (moving || _wasMoving || shown != _shown) QueueRedraw();
            _wasMoving = moving;
            _shown = shown;
        }

        private bool _wasMoving = true;
        private int _shown;

        /// <summary>Something on the HUD changes from frame to frame by itself: a fade, a pulse, a trail, a figure.</summary>
        private bool Moving()
        {
            if (ShowFps || EyeMarks.Count > 0) return true;
            if (_trailHold > 0f || _trailFrac > _hpFrac + 0.0005f) return true;
            if (Mathf.Abs(_crosshairGapTarget - _crosshairGap) > 0.02f) return true;
            if (_hitTimer > 0f || _vignetteTimer > 0f || _tintLeft > 0f || _bannerTimer > 0f || _toastTimer > 0f
                || _medalTimer > 0f || _scorePopTimer > 0f || _resourceFeedTimer > 0f) return true;
            for (int i = 0; i < _dmgTimers.Length; i++)
                if (_dmgTimers[i] > 0f) return true;
            if (_bossAlpha != (_bossVisible ? 1f : 0f) || (_bossAlpha > 0f && _bossLagFrac != _bossFrac)) return true;
            if (_scoreboardAlpha != (_scoreboardOpen ? 1f : 0f)) return true;
            if (_objectiveAge >= ObjectiveHoldSeconds && _objectiveAge < ObjectiveHoldSeconds + ObjectiveFadeSeconds) return true;
            if (_hp < _maxHp * 0.35f) return true;                        // the medallion breathes
            if (_torchCharge > 0f && _torchCharge < 0.15f) return true;   // the battery blinks
            foreach (CompanionState m in _companions)
                if (m.Downed && m.Alive && !m.Waiting) return true;      // the card beats red
            return false;
        }

        /// <summary>A fingerprint of everything the HUD shows that others set, rounded to what the eye can tell apart.</summary>
        private int Signature()
        {
            var h = new HashCode();
            h.Add(Size);
            h.Add(FrameAspect);
            h.Add(_useControllerMode);
            h.Add(Mathf.RoundToInt(_hp * 4f));
            h.Add(_maxHp);
            h.Add(Mathf.RoundToInt(_shield * 4f));
            h.Add(_maxShield);
            h.Add(_weaponName);
            h.Add(_fireMode);
            h.Add(_weaponColor);
            h.Add(_weaponConsecrated);
            h.Add(_mag);
            h.Add(_magSize);
            h.Add(_reserve);
            h.Add(_reloading);
            h.Add((int)(_reloadProgress * 100f));
            h.Add(_slot0.Occupied);
            h.Add(_slot0.Active);
            h.Add(_slot0.Upgraded);
            h.Add(_slot1.Occupied);
            h.Add(_slot1.Active);
            h.Add(_slot1.Upgraded);
            h.Add(_ammoOverrideText);
            h.Add(_points);
            h.Add(_pointsLabel);
            h.Add(_oboli);
            h.Add(_kills);
            h.Add(_chipKind);
            h.Add(_chipTopLabel);
            h.Add(_chipNumeral);
            h.Add(_objectiveLine1);
            h.Add(_objectiveLine2);
            h.Add(Mathf.RoundToInt(_glare * 255f));
            h.Add(_showHomeArrow);
            h.Add(Mathf.RoundToInt(Mathf.RadToDeg(_homeAngleRad)));
            h.Add(_homeText);
            h.Add(Mathf.RoundToInt(_crosshairGapTarget * 4f));
            h.Add(Mathf.RoundToInt(_adsFrac * 255f));
            h.Add(_isShotgun);
            h.Add(_crosshairStyle);
            h.Add(_promptText);
            h.Add(ToastLift);
            h.Add(_bossVisible);
            h.Add(_bossName);
            h.Add(Mathf.RoundToInt(_bossFrac * 1040f));
            h.Add(_equipHoly);
            h.Add(_equipLure);
            h.Add(_equipMine);
            h.Add(_magicVisible);
            h.Add(Mathf.FloorToInt(_essence));
            h.Add(Mathf.RoundToInt(_essence / _essenceMax * 440f));
            h.Add(_spellName);
            h.Add(Mathf.RoundToInt(_spellCdFrac * 120f));
            h.Add(_infusionName);
            h.Add(Mathf.RoundToInt(_infusionCdFrac * 120f));
            h.Add(Mathf.RoundToInt(_infusionActiveFrac * 76f));
            h.Add(_infusionActiveLabel);
            h.Add(_perks.Count);
            foreach (HudPerkBadge p in _perks)
            {
                h.Add(p.Label);
                h.Add(p.Color);
            }
            h.Add(_resourcesVisible);
            h.Add(_resourcesTitle);
            h.Add(_resources.Count);
            foreach (HudResourceEntry r in _resources)
            {
                h.Add(r.Name);
                h.Add(r.Count);
                h.Add(r.Color);
            }
            h.Add(_scoreboardOpen);
            h.Add(_scoreboardTitle);
            h.Add(_scoreboardRows.Count);
            foreach (HudScoreboardRow r in _scoreboardRows)
            {
                h.Add(r.Label);
                h.Add(r.Value);
            }
            h.Add(_torchOn);
            h.Add(_torchSwapping);
            h.Add(_torchSpares);
            h.Add(Mathf.CeilToInt(_torchCharge * 5f - 0.001f));
            h.Add(_torchCharge < 0.15f);
            h.Add(_torchCharge < 0.4f);
            h.Add(Mathf.FloorToInt(_torchSwapProgress * 5f));
            h.Add(_companionHeading);
            h.Add(CompanionScale);
            h.Add(_companions.Count);
            foreach (CompanionState m in _companions)
            {
                h.Add(m.Name);
                h.Add(m.Index);
                h.Add(m.Waiting);
                h.Add(m.Alive);
                h.Add(m.Downed);
                h.Add(Mathf.RoundToInt(m.Health * 344f));
                h.Add(Mathf.CeilToInt(m.BleedLeft));
                h.Add(Mathf.RoundToInt(m.Distance));
                h.Add(m.Distance <= 2f);
                h.Add(Mathf.RoundToInt(Mathf.RadToDeg(m.Bearing) * 0.5f));   // two degrees: the arrow is 7 px long
            }
            return h.ToHashCode();
        }

        /// <summary>Backwards-compatible state update signature used by DesertBootstrap until M7.</summary>
        public void UpdateState(
            float hp,
            float maxHp,
            string locationLine,
            string weaponLine,
            string ammoAndPointsLine,
            string notice)
        {
            SetVitals(hp, maxHp, _shield, _maxShield);
            if (!string.IsNullOrEmpty(locationLine))
                SetObjective(locationLine, _objectiveLine2);
            _weaponName = weaponLine ?? "";
            _ammoOverrideText = ammoAndPointsLine ?? "";
            if (!string.IsNullOrEmpty(notice))
                ShowToast(notice, 0.25f);
            QueueRedraw();
        }

        public void SetVitals(float hp, float maxHp, float shield, float maxShield = 50f)
        {
            _maxHp = Mathf.Max(1f, maxHp);
            _hp = Mathf.Clamp(hp, 0f, _maxHp);
            _maxShield = Mathf.Max(1f, maxShield);
            _shield = Mathf.Clamp(shield, 0f, _maxShield);
            float frac = Mathf.Clamp(_hp / _maxHp, 0f, 1f);
            if (!_vitalsInit)
            {
                _vitalsInit = true;
                _trailFrac = frac;
            }
            else if (frac < _hpFrac - 0.001f)
            {
                _trailHold = 0.5f;
                _trailFrac = Mathf.Max(_trailFrac, _hpFrac);
            }
            _hpFrac = frac;
        }

        public void SetWeaponState(
            string weaponName,
            Color weaponColor,
            bool consecrated,
            string fireMode,
            int mag,
            int magSize,
            int reserve,
            bool reloading,
            float reloadProgress,
            HudSlotPip slot0,
            HudSlotPip slot1)
        {
            _ammoOverrideText = "";
            _weaponName = weaponName ?? "";
            _weaponColor = weaponColor;
            _weaponConsecrated = consecrated;
            _fireMode = fireMode ?? "";
            _mag = Mathf.Max(0, mag);
            _magSize = Mathf.Max(1, magSize);
            _reserve = Mathf.Max(0, reserve);
            _reloading = reloading;
            _reloadProgress = Mathf.Clamp(reloadProgress, 0f, 1f);
            _slot0 = slot0;
            _slot1 = slot1;
        }

        public void SetPointsAndKills(int points, int oboli, int kills, string pointsLabel = "PUNTI")
        {
            _points = Mathf.Max(0, points);
            _oboli = Mathf.Max(0, oboli);
            _kills = Mathf.Max(0, kills);
            _pointsLabel = string.IsNullOrEmpty(pointsLabel) ? "PUNTI" : pointsLabel;
        }

        public void SetChip(HudChipKind kind, string topLabel, string numeral, float daylightGlare)
        {
            _chipKind = kind;
            _chipTopLabel = topLabel ?? "";
            _chipNumeral = numeral ?? "";
            _glare = Mathf.Clamp(daylightGlare, 0f, 1f);
        }

        public void SetObjective(string line1, string line2)
        {
            string l1 = line1 ?? "";
            string l2 = line2 ?? "";
            string key = l2.Length > 0 ? l2 : l1;
            if (!string.Equals(key, _objectiveKey, StringComparison.Ordinal))
            {
                _objectiveKey = key;
                _objectiveAge = 0f;
            }
            _objectiveLine1 = l1;
            _objectiveLine2 = l2;
        }

        public void SetHomeGuide(bool visible, float angleRad, string label)
        {
            _showHomeArrow = visible;
            _homeAngleRad = angleRad;
            _homeText = label ?? "";
        }

        public void SetCrosshair(float gapPx, float adsFrac, bool isShotgun, int style = 0)
        {
            _crosshairGapTarget = Mathf.Clamp(gapPx, 4f, 90f);
            _adsFrac = Mathf.Clamp(adsFrac, 0f, 1f);
            _isShotgun = isShotgun;
            _crosshairStyle = Math.Clamp(style, 0, 2);
        }

        public void TriggerHitmarker(bool isKill, bool isHeadshot = false)
        {
            _hitColor = isKill ? new Color(1f, 0.18f, 0.14f, 1f) : Colors.White;
            _hitSizeScale = (isKill ? 1.2f : 1f) * (isHeadshot ? 1.2f : 1f);
            _hitPopScale = isKill ? 1.6f : 1.4f;
            _hitDuration = isKill ? 0.5f : 0.25f;
            _hitTimer = _hitDuration;
        }

        private Color _tint;
        private float _tintTime, _tintLeft;

        /// <summary>Washes the screen with a colour that fades out.</summary>
        public void Flash(Color color, float seconds, float strength)
        {
            _tint = new Color(color.R, color.G, color.B, Mathf.Clamp(strength, 0f, 1f));
            _tintTime = _tintLeft = MathF.Max(0.01f, seconds);
        }

        public void TriggerDamageFlash(float relativeAngleRad, bool directional = true)
        {
            _vignetteTimer = 0.6f;
            if (directional && float.IsFinite(relativeAngleRad))
            {
                int slot = _dmgCursor++ % _dmgTimers.Length;
                _dmgTimers[slot] = DamageArcDuration;
                _dmgAngles[slot] = relativeAngleRad;
            }
        }

        public void ShowBanner(string title, string subtitle)
        {
            _bannerTitle = title ?? "";
            _bannerSub = subtitle ?? "";
            _bannerTimer = BannerDuration;
        }

        /// <summary>Raises the toast above whatever sits at the bottom (the speedometer while riding).</summary>
        public float ToastLift { get; set; }
        public bool ShowFps { get; set; }
        /// <summary>Screen points marked by the Tower's Eye (enemies seen through walls).</summary>
        public System.Collections.Generic.List<Vector2> EyeMarks { get; } = new();

        public void ShowToast(string text, float duration = ToastDuration)
        {
            _toastText = text ?? "";
            _toastTimer = Mathf.Max(0.1f, duration);
        }

        public void SetPrompt(string prompt)
        {
            _promptText = prompt ?? "";
        }

        public void SetBoss(bool visible, string name, float hp, float maxHp)
        {
            _bossVisible = visible && maxHp > 0f;
            if (_bossVisible)
            {
                _bossName = name ?? "";
                _bossFrac = Mathf.Clamp(hp / Mathf.Max(1f, maxHp), 0f, 1f);
            }
        }

        /// <summary>The battery shows while the torch is on, being changed or running out.</summary>
        public void SetTorch(bool on, float charge, int spares, bool swapping, float swapProgress)
        {
            _torchOn = on;
            _torchCharge = charge;
            _torchSpares = spares;
            _torchSwapping = swapping;
            _torchSwapProgress = swapProgress;
        }

        private bool _torchOn, _torchSwapping;
        private float _torchCharge = 1f, _torchSwapProgress;
        private int _torchSpares;

        private void DrawTorch(float leftX, float bottomY)
        {
            if (!_torchOn && !_torchSwapping && _torchCharge >= 0.4f) return;
            float x = leftX + 164f, y = bottomY - 116f;
            int full = _torchCharge > 0f ? Mathf.Clamp(Mathf.CeilToInt(_torchCharge * 5f - 0.001f), 1, 5) : 0;
            bool blink = _torchCharge < 0.15f && _clockSec % 0.8f < 0.4f;
            for (int i = 0; i < 5; i++)
            {
                bool filled = i < full;
                Color c;
                if (_torchSwapping)
                {
                    filled = i <= Mathf.FloorToInt(_torchSwapProgress * 5f);
                    c = new Color(1f, 0.72f, 0.28f, filled ? 0.9f : 0.15f);
                }
                else if (!filled) c = new Color(0.4f, 0.37f, 0.33f, 0.28f);
                else if (_torchCharge < 0.15f) c = blink ? new Color(1f, 0.22f, 0.16f, 0.95f) : new Color(0.55f, 0.10f, 0.08f, 0.8f);
                else if (_torchCharge < 0.4f) c = new Color(1f, 0.70f, 0.25f, 0.95f);
                else c = new Color(0.93f, 0.89f, 0.80f, 0.95f);
                if (!_torchOn && !_torchSwapping && filled) c.A *= 0.5f;
                DrawRect(new Rect2(x + i * 13f, y, 11f, 10f), c);
            }
            DrawRect(new Rect2(x + 65f, y + 3f, 3f, 4f), _torchOn ? new Color(1f, 0.86f, 0.5f) : new Color(0.45f, 0.42f, 0.38f, 0.5f));
            if (_torchSpares > 0) DrawShadowText(new Vector2(x + 76f, y + 10f), $"× {_torchSpares}", HorizontalAlignment.Left, 60f, 12, Ink);
        }

        public void SetEquipment(int holyWater, int lures, int mines, bool controllerMode = false)
        {
            _equipHoly = Math.Max(0, holyWater);
            _equipLure = Math.Max(0, lures);
            _equipMine = Math.Max(0, mines);
            _useControllerMode = controllerMode;
        }

        public void SetMagic(
            bool visible,
            float essence,
            float essenceMax,
            string spellName,
            float spellCdFrac,
            string infusionName,
            float infusionCdFrac,
            float activeInfusionFrac,
            string activeInfusionLabel)
        {
            _magicVisible = visible;
            _essence = Mathf.Max(0f, essence);
            _essenceMax = Mathf.Max(1f, essenceMax);
            _spellName = spellName ?? "";
            _spellCdFrac = Mathf.Clamp(spellCdFrac, 0f, 1f);
            _infusionName = infusionName ?? "";
            _infusionCdFrac = Mathf.Clamp(infusionCdFrac, 0f, 1f);
            _infusionActiveFrac = Mathf.Clamp(activeInfusionFrac, 0f, 1f);
            _infusionActiveLabel = activeInfusionLabel ?? "";
        }

        public void SetPerks(IReadOnlyList<HudPerkBadge> perks)
        {
            _perks.Clear();
            if (perks == null) return;
            int max = Math.Min(4, perks.Count);
            for (int i = 0; i < max; i++) _perks.Add(perks[i]);
        }

        public void SetResources(bool visible, string title, IReadOnlyList<HudResourceEntry> entries)
        {
            _resourcesVisible = visible;
            _resourcesTitle = title ?? "MAGAZZINO";
            _resources.Clear();
            if (entries == null) return;
            int max = Math.Min(11, entries.Count);
            for (int i = 0; i < max; i++) _resources.Add(entries[i]);
        }

        public void ShowResourceFeed(string text, Color color)
        {
            _resourceFeed = text ?? "";
            _resourceFeedColor = color;
            _resourceFeedTimer = 2.6f;
        }

        public void ShowMedal(string name, int points)
        {
            _medalTitle = (name ?? "").ToUpperInvariant();
            _medalSub = $"MEDAGLIA   +{points}";
            _medalTimer = MedalDuration;
        }

        public void ShowScorePopup(int points)
        {
            if (points == 0) return;
            // payments landing together (a kill and its medal) read as one sum
            _scorePopValue = _scorePopTimer > ScorePopDuration - 0.15f ? _scorePopValue + points : points;
            _scorePopText = _scorePopValue > 0 ? $"+{_scorePopValue}" : _scorePopValue.ToString();
            _scorePopTimer = ScorePopDuration;
        }

        public void SetScoreboard(bool open, string title, IReadOnlyList<HudScoreboardRow> rows)
        {
            _scoreboardOpen = open;
            _scoreboardTitle = title ?? "";
            _scoreboardRows.Clear();
            if (rows != null) _scoreboardRows.AddRange(rows);
        }

        public override void _Draw()
        {
            Vector2 sz = Size;
            if (sz.X < 64f || sz.Y < 64f) return;

            float frameInset = sz.Y > 1f ? Mathf.Clamp((sz.X - FrameAspect * sz.Y) * 0.5f, 0f, sz.X * 0.3f) : 0f;
            float leftX = frameInset;
            float rightX = sz.X - frameInset;
            Vector2 center = sz * 0.5f;

            DrawVignette(sz);
            DrawCornerShades(sz, leftX, rightX);
            DrawEyeMarks();
            DrawDamageDirections(center);
            DrawCrosshair(center);
            DrawHitmarker(center);
            DrawScorePopup(center);

            DrawTopLeftChipAndObjective(leftX);
            DrawCompanions(leftX);
            DrawHealthMedallionAndPoints(leftX, sz.Y);
            DrawPerksStrip(leftX, sz.Y);
            DrawTorch(leftX, sz.Y);
            DrawWeaponAndEquipAndMagic(rightX, sz.Y);
            DrawResourcesPanel(rightX);

            DrawHomeGuide(center.X);
            DrawBossBar(center.X);
            DrawBanner(center.X);
            DrawMedalPopup(center.X);
            DrawPromptAndToast(center.X, center.Y, sz.Y);
            if (ShowFps)
            {
                double fps = Engine.GetFramesPerSecond();
                double ms = fps > 0.1 ? 1000.0 / fps : 0.0;
                DrawShadowText(new Vector2(leftX + 18f, 16f), $"{fps:0} FPS · {ms:0.0} ms", HorizontalAlignment.Left, 180f, 13, Dim);
            }
            DrawScoreboard(center);
        }

        private void DrawVignette(Vector2 sz)
        {
            if (_tintLeft > 0f) DrawRect(new Rect2(Vector2.Zero, sz), new Color(_tint.R, _tint.G, _tint.B, _tint.A * (_tintLeft / _tintTime)));
            float threshold = _maxHp * 0.35f;
            float lowAlpha = _hp < threshold ? Mathf.Clamp((threshold - _hp) / Mathf.Max(1f, threshold), 0f, 1f) * 0.42f : 0f;
            float hitAlpha = _vignetteTimer > 0f ? (_vignetteTimer / 0.6f) * 0.52f : 0f;
            float alpha = Mathf.Max(lowAlpha, hitAlpha);
            if (alpha <= 0.01f) return;

            DrawTextureRect(EdgeTexture(), new Rect2(Vector2.Zero, sz), false, new Color(0.58f, 0.04f, 0.03f, Mathf.Min(1f, alpha * 1.35f)));
        }

        private static ImageTexture _edgeTexture;

        /// <summary>Clear in the middle, soft towards the edges, densest in the corners.</summary>
        private static ImageTexture EdgeTexture()
        {
            if (_edgeTexture != null) return _edgeTexture;
            var img = Image.CreateEmpty(128, 72, false, Image.Format.Rgba8);
            for (int y = 0; y < 72; y++)
                for (int x = 0; x < 128; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / 64f - 1f), v = Mathf.Abs((y + 0.5f) / 36f - 1f);
                    float d = Mathf.Pow(u * u * u * u + v * v * v * v, 0.25f);
                    img.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0.62f, 1.12f, d)));
                }
            return _edgeTexture = ImageTexture.CreateFromImage(img);
        }

        private void DrawCornerShades(Vector2 sz, float leftX, float rightX)
        {
            // Sizes are in the 720-line reference; the shades grow with the frame inset on ultra-wide screens.
            float k = sz.Y / 720f;
            var bottomSize = new Vector2(700f * k + leftX, 330f * k);
            var topSize = new Vector2(820f * k + leftX, 330f * k);
            float bottom = SrgbAlpha(Mathf.Lerp(0.55f, 0.72f, _glare));
            DrawShade(new Vector2(0f, sz.Y), bottomSize, 1f, 1f, bottom);
            DrawShade(new Vector2(sz.X, sz.Y), bottomSize, -1f, 1f, bottom);
            DrawShade(Vector2.Zero, topSize, 1f, -1f, SrgbAlpha(Mathf.Lerp(0.20f, 0.74f, _glare)));
        }

        /// <summary>The alphas above are meant for blending in linear light; Godot's 2D blends in sRGB.</summary>
        private static float SrgbAlpha(float linear) => 1f - Mathf.Pow(1f - linear, 1f / 2.2f);

        private void DrawShade(Vector2 corner, Vector2 size, float flipX, float flipY, float alpha)
        {
            DrawSetTransform(corner, 0f, new Vector2(flipX, flipY));
            DrawTextureRect(ShadeTexture(), new Rect2(0f, -size.Y, size.X, size.Y), false, new Color(1f, 1f, 1f, alpha));
            DrawSetTransform(Vector2.Zero);
        }

        private static ImageTexture _shadeTexture;

        /// <summary>A soft dark corner: densest at the bottom left of the picture, gone along an ellipse.</summary>
        private static ImageTexture ShadeTexture()
        {
            if (_shadeTexture != null) return _shadeTexture;
            var img = Image.CreateEmpty(128, 64, false, Image.Format.Rgba8);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 128; x++)
                {
                    float u = (x + 0.5f) / 128f, v = 1f - (y + 0.5f) / 64f;
                    float a = Mathf.Pow(1f - Mathf.SmoothStep(0.30f, 1f, Mathf.Sqrt(u * u + v * v)), 1.1f);
                    img.SetPixel(x, y, new Color(0.02f, 0.016f, 0.014f, a));
                }
            return _shadeTexture = ImageTexture.CreateFromImage(img);
        }

        private void DrawEyeMarks()
        {
            var red = new Color(1f, 0.30f, 0.22f, 0.92f);
            foreach (Vector2 p in EyeMarks)
            {
                if (PirateMarks)
                {
                    Vector2[] diamond =
                    {
                        p + new Vector2(0f, -9f), p + new Vector2(9f, 0f),
                        p + new Vector2(0f, 9f), p + new Vector2(-9f, 0f), p + new Vector2(0f, -9f)
                    };
                    DrawPolyline(diamond, red, 1.8f, true);
                    this.DrawDisc(p, 2.2f, red);
                    continue;
                }
                // an open eye: two lids and a pupil
                this.DrawArcBand(p + new Vector2(0f, 6f), 12f, Mathf.DegToRad(210f), Mathf.DegToRad(330f), red, 2f);
                this.DrawArcBand(p - new Vector2(0f, 6f), 12f, Mathf.DegToRad(30f), Mathf.DegToRad(150f), red, 2f);
                this.DrawDisc(p, 3f, red);
            }
        }

        private void DrawDamageDirections(Vector2 center)
        {
            for (int i = 0; i < _dmgTimers.Length; i++)
            {
                if (_dmgTimers[i] <= 0f) continue;
                float a = Mathf.Clamp(_dmgTimers[i] / 0.35f, 0f, 1f);
                float ang = _dmgAngles[i] - Mathf.Pi * 0.5f;
                Color col = new Color(HotRed.R, HotRed.G, HotRed.B, a);
                this.DrawArcBand(center, 96f, ang - 0.24f, ang + 0.24f, col, 7.5f);
                Vector2 tip = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 107f;
                Vector2 side = new Vector2(-Mathf.Sin(ang), Mathf.Cos(ang)) * 6f;
                Vector2 back = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 96f;
                this.DrawSmallPolygon(new[] { tip, back + side, back - side }, col);
            }
        }

        private void DrawCrosshair(Vector2 center)
        {
            if (_crosshairStyle == 2) return;
            float a = 0.85f * Mathf.Clamp(1f - _adsFrac * 1.6f, 0f, 1f);
            if (a <= 0.02f) return;

            Color c = new Color(1f, 0.97f, 0.90f, a);
            Color sh = new Color(0f, 0f, 0f, a * 0.6f);

            if (_crosshairStyle == 0)
            {
                float len = _isShotgun ? 10f : 6f;
                float d = _crosshairGap;
                DrawLine(center + new Vector2(0f, -d - len), center + new Vector2(0f, -d), sh, 3.5f);
                DrawLine(center + new Vector2(0f, d), center + new Vector2(0f, d + len), sh, 3.5f);
                DrawLine(center + new Vector2(-d - len, 0f), center + new Vector2(-d, 0f), sh, 3.5f);
                DrawLine(center + new Vector2(d, 0f), center + new Vector2(d + len, 0f), sh, 3.5f);

                DrawLine(center + new Vector2(0f, -d - len), center + new Vector2(0f, -d), c, 2f);
                DrawLine(center + new Vector2(0f, d), center + new Vector2(0f, d + len), c, 2f);
                DrawLine(center + new Vector2(-d - len, 0f), center + new Vector2(-d, 0f), c, 2f);
                DrawLine(center + new Vector2(d, 0f), center + new Vector2(d + len, 0f), c, 2f);
            }

            float dotR = _crosshairStyle == 1 ? 2.2f : 1.5f;
            float dotA = _crosshairStyle == 1 ? a : 0.7f * a;
            this.DrawDisc(center, dotR, new Color(c.R, c.G, c.B, dotA));
        }

        private void DrawHitmarker(Vector2 center)
        {
            if (_hitTimer <= 0f) return;
            float p = Mathf.Clamp((_hitDuration - _hitTimer) / 0.08f, 0f, 1f);
            float scale = Mathf.Lerp(_hitPopScale, 1f, 1f - (1f - p) * (1f - p)) * _hitSizeScale;
            float alpha = Mathf.Clamp(_hitTimer / (_hitDuration * 0.55f), 0f, 1f);
            Color c = new Color(_hitColor.R, _hitColor.G, _hitColor.B, alpha);
            Color halo = new Color(0f, 0f, 0f, alpha * 0.6f);

            float rIn = 6f * scale;
            float rOut = 15f * scale;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? 1f : -1f;
                float sy = (i & 2) == 0 ? 1f : -1f;
                Vector2 dir = new Vector2(sx, sy).Normalized();
                DrawLine(center + dir * rIn, center + dir * rOut, halo, 4.2f);
                DrawLine(center + dir * rIn, center + dir * rOut, c, 2.2f);
            }
        }

        private void DrawScorePopup(Vector2 center)
        {
            if (_scorePopTimer <= 0f || string.IsNullOrEmpty(_scorePopText)) return;
            float age = ScorePopDuration - _scorePopTimer;
            float a = Mathf.Clamp(_scorePopTimer / 0.35f, 0f, 1f);
            float rise = age * 26f;
            DrawShadowText(center + new Vector2(22f, -12f - rise), _scorePopText, HorizontalAlignment.Left, 120f, 17, new Color(Gold.R, Gold.G, Gold.B, a));
        }

        private void DrawTopLeftChipAndObjective(float leftX)
        {
            Vector2 chipPos = new Vector2(leftX + 38f, 36f);
            DrawChipGlyph(chipPos, _chipKind);

            DrawShadowText(new Vector2(leftX + 66f, 32f), _chipTopLabel.ToUpperInvariant(), HorizontalAlignment.Left, 240f, 12, Dim);
            DrawShadowText(new Vector2(leftX + 66f, 56f), _chipNumeral, HorizontalAlignment.Left, 140f, 24, Ink);
            DrawLine(new Vector2(leftX + 26f, 64f), new Vector2(leftX + 276f, 64f), new Color(Brass.R, Brass.G, Brass.B, 0.55f), 2f);

            float fresh = _objectiveAge < ObjectiveHoldSeconds ? 1f : 1f - Mathf.Clamp((_objectiveAge - ObjectiveHoldSeconds) / ObjectiveFadeSeconds, 0f, 1f);
            float l1Alpha = Mathf.Lerp(Mathf.Lerp(0.55f, 0.85f, _glare), 1f, fresh);
            float bannerCover = _bannerTimer > 0f ? FadeAlpha(_bannerTimer, BannerDuration) : 0f;
            float l2Alpha = fresh * (1f - bannerCover * 0.7f);

            if (!string.IsNullOrEmpty(_objectiveLine1))
            {
                if (_glare > 0.05f)
                {
                    float longest = Mathf.Max(_objectiveLine1.Length * 7.6f, (_objectiveLine2?.Length ?? 0) * 6.6f);
                    float bandW = Mathf.Clamp(longest + 40f, 220f, 660f);
                    DrawRect(new Rect2(leftX + 18f, 70f, bandW, string.IsNullOrEmpty(_objectiveLine2) ? 24f : 44f),
                        new Color(0.03f, 0.025f, 0.02f, 0.42f * _glare * Mathf.Max(l1Alpha, l2Alpha)));
                }
                DrawShadowText(new Vector2(leftX + 28f, 88f), _objectiveLine1, HorizontalAlignment.Left, 560f, 14, new Color(Dim.R, Dim.G, Dim.B, l1Alpha));
            }
            if (!string.IsNullOrEmpty(_objectiveLine2) && l2Alpha > 0.02f)
            {
                Color c2 = new Color(0.84f, 0.80f, 0.72f).Lerp(Ink, _glare);
                DrawShadowText(new Vector2(leftX + 28f, 108f), _objectiveLine2, HorizontalAlignment.Left, 640f, 13, new Color(c2.R, c2.G, c2.B, l2Alpha));
            }
        }

        private void DrawChipGlyph(Vector2 center, HudChipKind kind)
        {
            if (kind == HudChipKind.Sun)
            {
                this.DrawDisc(center, 6.5f, Brass);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.Tau / 8f;
                    DrawLine(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 9f,
                             center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 13f, Brass, 1.8f);
                }
            }
            else if (kind == HudChipKind.Dawn)
            {
                this.DrawArcBand(center + new Vector2(0f, 3f), 8f, Mathf.Pi, Mathf.Tau, Brass, 3f);
                DrawLine(center + new Vector2(-12f, 4f), center + new Vector2(12f, 4f), Brass, 2f);
            }
            else if (kind == HudChipKind.Moon)
            {
                this.DrawArcBand(center, 9f, -0.8f, 3.9f, Brass, 3.2f);
            }
            else
            {
                Vector2[] flame =
                {
                    center + new Vector2(0f, -12f),
                    center + new Vector2(7f, 2f),
                    center + new Vector2(0f, 11f),
                    center + new Vector2(-7f, 2f)
                };
                this.DrawSmallPolygon(flame, Brass);
            }
        }

        private void DrawHealthMedallionAndPoints(float leftX, float bottomY)
        {
            Vector2 center = new Vector2(leftX + 86f, bottomY - 86f);
            float outerR = 56f;

            // Medallion backing & brass rings
            this.DrawDisc(center, outerR + 4f, new Color(0.06f, 0.045f, 0.035f, 0.88f));
            this.DrawArcBand(center, outerR + 1f, 0f, Mathf.Tau, new Color(Brass.R, Brass.G, Brass.B, 0.92f), 2.5f);
            this.DrawArcBand(center, outerR - 14f, 0f, Mathf.Tau, new Color(Brass.R, Brass.G, Brass.B, 0.45f), 1.2f);
            this.DrawDisc(center, outerR - 15f, new Color(0.11f, 0.05f, 0.05f, 0.90f));

            // Damage trail arc
            float trail = Mathf.Max(_trailFrac, _hpFrac);
            if (trail > 0.001f)
            {
                this.DrawArcBand(center, outerR - 7.5f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * trail,
                    new Color(0.86f, 0.30f, 0.20f, 0.85f), 9f);
            }

            // Active health arc
            bool low = _hp < _maxHp * 0.35f;
            float breath = low ? 0.68f + 0.32f * (0.5f + 0.5f * Mathf.Sin(_clockSec * 6.5f)) : 1f;
            Color hpCol = low ? new Color(HotRed.R, HotRed.G, HotRed.B, breath) : Ink;
            if (_hpFrac > 0.001f)
            {
                this.DrawArcBand(center, outerR - 7.5f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * _hpFrac, hpCol, 9f);
            }

            // Outer blue shield arc
            float shieldFrac = Mathf.Clamp(_shield / _maxShield, 0f, 1f);
            if (shieldFrac > 0.001f)
            {
                this.DrawArcBand(center, outerR + 5f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * shieldFrac, ShieldBlue, 3.2f);
            }

            // Cross glyph & HP text
            Vector2 crossPos = center + new Vector2(0f, 22f);
            Color crossCol = new Color(Brass.R, Brass.G, Brass.B, 0.78f);
            DrawLine(crossPos + new Vector2(-4f, 0f), crossPos + new Vector2(4f, 0f), crossCol, 2f);
            DrawLine(crossPos + new Vector2(0f, -4f), crossPos + new Vector2(0f, 4f), crossCol, 2f);
            DrawShadowText(center + new Vector2(-46f, 8f), $"{Mathf.CeilToInt(_hp)}", HorizontalAlignment.Center, 92f, 34, low ? HotRed : Ink);

            // Points & Oboli to the right of the medallion
            float px = leftX + 164f;
            DrawShadowText(new Vector2(px, bottomY - 82f), _pointsLabel, HorizontalAlignment.Left, 140f, 11, Dim);
            DrawShadowText(new Vector2(px, bottomY - 48f), $"{_points:N0}", HorizontalAlignment.Left, 240f, 26, Ink);
            if (_oboli > 0 || _kills > 0)
            {
                DrawShadowText(new Vector2(px, bottomY - 24f), Wording.F($"Oboli {_oboli}  ·  Uccisioni {_kills}"), HorizontalAlignment.Left, 260f, 12, Gold);
            }
        }

        private void DrawPerksStrip(float leftX, float bottomY)
        {
            if (_perks.Count == 0) return;
            float y = bottomY - 178f;
            for (int i = 0; i < _perks.Count; i++)
            {
                float x = leftX + 32f + i * 38f;
                var pk = _perks[i];
                this.DrawDisc(new Vector2(x + 14f, y), 14f, new Color(0.07f, 0.055f, 0.045f, 0.9f));
                this.DrawArcBand(new Vector2(x + 14f, y), 14f, 0f, Mathf.Tau, Brass, 1.8f);
                this.DrawDisc(new Vector2(x + 14f, y), 9f, pk.Color);
                string shortCode = pk.Label.Length > 2 ? pk.Label[..2].ToUpperInvariant() : pk.Label.ToUpperInvariant();
                DrawShadowText(new Vector2(x + 2f, y + 4f), shortCode, HorizontalAlignment.Center, 24f, 10, Ink);
            }
        }

        private void DrawWeaponAndEquipAndMagic(float rightX, float bottomY)
        {
            float panelRight = rightX - 26f;

            // 1. Magic UI (Essence bar, spell slot, seal slot) above Equipment
            if (_magicVisible)
            {
                float magicY = bottomY - 210f;
                float barW = 220f;
                DrawRect(new Rect2(panelRight - barW, magicY, barW, 5f), new Color(0f, 0f, 0f, 0.52f));
                DrawRect(new Rect2(panelRight - barW, magicY, barW * Mathf.Clamp(_essence / _essenceMax, 0f, 1f), 5f), new Color(0.78f, 0.16f, 0.30f, 0.95f));
                DrawShadowText(new Vector2(panelRight - barW - 130f, magicY + 4f), Wording.F($"ESSENZA {Mathf.FloorToInt(_essence)}"), HorizontalAlignment.Right, 122f, 11, Dim);

                float slotY = magicY - 46f;
                string spellKey = _useControllerMode ? "LB" : "Q";
                string sealKey = _useControllerMode ? "LB ▮" : "X";
                DrawMagicDisc(new Vector2(panelRight - 20f, slotY + 19f), spellKey, _spellCdFrac, !string.IsNullOrEmpty(_spellName));
                DrawMagicDisc(new Vector2(panelRight - 72f, slotY + 19f), sealKey, _infusionCdFrac, !string.IsNullOrEmpty(_infusionName));

                if (_infusionActiveFrac > 0f)
                {
                    DrawRect(new Rect2(panelRight - 91f, slotY + 40f, 38f, 3f), new Color(0f, 0f, 0f, 0.55f));
                    DrawRect(new Rect2(panelRight - 91f, slotY + 40f, 38f * _infusionActiveFrac, 3f), Gold);
                }
                string label = !string.IsNullOrEmpty(_infusionActiveLabel) ? _infusionActiveLabel : _spellName;
                if (!string.IsNullOrEmpty(label))
                    DrawShadowText(new Vector2(panelRight - 360f, slotY + 24f), label, HorizontalAlignment.Right, 260f, 12, Ink);
            }

            // 2. Equipment chips above weapon name
            float equipY = bottomY - 186f;
            float eqX = panelRight;
            int[] counts = { _equipMine, _equipLure, _equipHoly };
            string[] keys = _useControllerMode ? new[] { "▼…", "▼", "RB" } : new[] { "5", "4", "Z" };
            string[] names = { "Mina", "Car.", Wording.T("Acq.") };
            for (int i = 0; i < 3; i++)
            {
                if (counts[i] <= 0) continue;
                float chipW = 82f;
                float cx = eqX - chipW;
                DrawRect(new Rect2(cx, equipY, chipW, 26f), new Color(0.03f, 0.025f, 0.02f, 0.62f));
                DrawRect(new Rect2(cx, equipY, chipW, 26f), new Color(Brass.R, Brass.G, Brass.B, 0.48f), filled: false, width: 1.5f);
                DrawShadowText(new Vector2(cx + 4f, equipY + 17f), keys[i], HorizontalAlignment.Left, 24f, 11, Dim);
                DrawShadowText(new Vector2(cx + 26f, equipY + 17f), $"{names[i]} x{counts[i]}", HorizontalAlignment.Left, 54f, 12, Ink);
                eqX -= chipW + 6f;
            }

            // 3. Weapon slot pips (2 diamonds) + Weapon Name
            float nameY = bottomY - 116f;
            DrawDiamondPip(new Vector2(panelRight - 8f, nameY - 22f), _slot1);
            DrawDiamondPip(new Vector2(panelRight - 27f, nameY - 22f), _slot0);

            string title = _weaponConsecrated ? Wording.F($"{_weaponName}  [CONSACRATA]") : _weaponName;
            Color wCol = _weaponConsecrated ? Gold : _weaponColor;
            DrawShadowText(new Vector2(panelRight - 420f, nameY), title, HorizontalAlignment.Right, 420f, 19, wCol);

            // 4. Ammo / Reserve / Backwards-compat text / Mag segments
            if (!string.IsNullOrEmpty(_ammoOverrideText))
            {
                DrawShadowText(new Vector2(panelRight - 460f, bottomY - 56f), _ammoOverrideText, HorizontalAlignment.Right, 460f, 16, Gold);
            }
            else
            {
                bool low = _mag <= Mathf.Max(1, Mathf.CeilToInt(_magSize * 0.2f));
                Color magCol = low ? HotRed : Ink;
                DrawShadowText(new Vector2(panelRight - 220f, bottomY - 46f), _mag.ToString(), HorizontalAlignment.Right, 130f, 52, magCol);
                DrawShadowText(new Vector2(panelRight - 86f, bottomY - 46f), $"/ {_reserve}", HorizontalAlignment.Right, 86f, 20, Dim);
                if (!string.IsNullOrEmpty(_fireMode))
                    DrawShadowText(new Vector2(panelRight - 260f, bottomY - 94f), _fireMode, HorizontalAlignment.Right, 160f, 11, Dim);

                // Segmented magazine bar (up to 40 pips; solid bar above 40)
                float barW = 176f;
                float barX = panelRight - barW;
                float barY = bottomY - 26f;
                if (_magSize <= 40 && _magSize > 1)
                {
                    float gap = 2f;
                    float segW = Mathf.Max(2f, (barW - gap * (_magSize - 1)) / _magSize);
                    for (int i = 0; i < _magSize; i++)
                    {
                        float sx = panelRight - (i + 1) * segW - i * gap;
                        bool filled = i < _mag;
                        DrawRect(new Rect2(sx, barY, segW, 4f), filled ? new Color(magCol.R, magCol.G, magCol.B, 0.9f) : new Color(1f, 1f, 1f, 0.16f));
                    }
                }
                else
                {
                    DrawRect(new Rect2(barX, barY, barW, 4f), new Color(1f, 1f, 1f, 0.16f));
                    float frac = Mathf.Clamp(_mag / (float)_magSize, 0f, 1f);
                    DrawRect(new Rect2(panelRight - barW * frac, barY, barW * frac, 4f), new Color(magCol.R, magCol.G, magCol.B, 0.9f));
                }

                if (_reloading)
                {
                    DrawShadowText(new Vector2(panelRight - 260f, bottomY - 14f), $"RICARICA {(int)(_reloadProgress * 100f)}%", HorizontalAlignment.Right, 260f, 12, Gold);
                }
                else if (_mag == 0)
                {
                    string warn = _reserve > 0 ? "CARICATORE VUOTO · RICARICA" : "MUNIZIONI ESAURITE";
                    DrawShadowText(new Vector2(panelRight - 300f, bottomY - 14f), warn, HorizontalAlignment.Right, 300f, 12, _reserve > 0 ? Ink : HotRed);
                }
            }
        }

        private void DrawMagicDisc(Vector2 center, string key, float cdFrac, bool ready)
        {
            this.DrawDisc(center, 18f, new Color(0.05f, 0.02f, 0.02f, 0.82f));
            this.DrawArcBand(center, 18f, 0f, Mathf.Tau, ready ? Brass : new Color(Brass.R, Brass.G, Brass.B, 0.35f), 2f);
            if (cdFrac > 0.005f)
            {
                this.DrawArcBand(center, 15f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * cdFrac, new Color(0f, 0f, 0f, 0.72f), 8f);
            }
            DrawShadowText(center + new Vector2(-18f, 26f), key, HorizontalAlignment.Center, 36f, 10, Dim);
        }

        private void DrawDiamondPip(Vector2 center, HudSlotPip pip)
        {
            if (!pip.Occupied) return;
            Color c = pip.Upgraded ? Gold : Ink;
            c.A = pip.Active ? 1f : 0.38f;
            float r = pip.Active ? 7.5f : 6.0f;
            Vector2[] pts =
            {
                center + new Vector2(0f, -r),
                center + new Vector2(r * 0.8f, 0f),
                center + new Vector2(0f, r),
                center + new Vector2(-r * 0.8f, 0f)
            };
            this.DrawSmallPolygon(pts, c);
        }

        private void DrawResourcesPanel(float rightX)
        {
            if (_resourceFeedTimer > 0f && !string.IsNullOrEmpty(_resourceFeed))
            {
                float a = Mathf.Clamp(_resourceFeedTimer / 0.6f, 0f, 1f);
                DrawShadowText(new Vector2(rightX - 420f, 226f), _resourceFeed, HorizontalAlignment.Right, 392f, 14,
                    new Color(_resourceFeedColor.R, _resourceFeedColor.G, _resourceFeedColor.B, a));
            }
            if (!_resourcesVisible) return;

            float topY = 236f;
            float plateW = 220f;
            int rows = Math.Max(1, _resources.Count);
            float plateH = 30f + rows * 17f;
            DrawRect(new Rect2(rightX - plateW - 20f, topY - 4f, plateW, plateH), new Color(0.03f, 0.025f, 0.02f, Mathf.Lerp(0.50f, 0.82f, _glare)));
            DrawShadowText(new Vector2(rightX - 250f, topY + 12f), _resourcesTitle, HorizontalAlignment.Right, 222f, 11, Dim);

            if (_resources.Count == 0)
            {
                DrawShadowText(new Vector2(rightX - 240f, topY + 32f), "vuoto", HorizontalAlignment.Right, 212f, 13, Dim);
                return;
            }
            for (int i = 0; i < _resources.Count; i++)
            {
                var r = _resources[i];
                float ry = topY + 32f + i * 17f;
                DrawRect(new Rect2(rightX - 38f, ry - 9f, 9f, 9f), r.Color);
                DrawShadowText(new Vector2(rightX - 260f, ry), $"{r.Name}  {r.Count}", HorizontalAlignment.Right, 214f, 13, Ink);
            }
        }

        private void DrawHomeGuide(float centerX)
        {
            if (!_showHomeArrow) return;
            float pillAlpha = Mathf.Lerp(0.42f, 0.78f, _glare);
            DrawRect(new Rect2(centerX - 118f, 14f, 236f, 52f), new Color(0.03f, 0.025f, 0.02f, pillAlpha));
            Vector2 arrowCenter = new Vector2(centerX, 34f);
            Vector2 dir = new Vector2(Mathf.Sin(_homeAngleRad), -Mathf.Cos(_homeAngleRad));
            Vector2 side = new Vector2(-dir.Y, dir.X);
            Vector2[] tri =
            {
                arrowCenter + dir * 13f,
                arrowCenter - dir * 8f + side * 9f,
                arrowCenter - dir * 3f,
                arrowCenter - dir * 8f - side * 9f
            };
            this.DrawSmallPolygon(tri, Gold);
            if (!string.IsNullOrEmpty(_homeText))
                DrawShadowText(new Vector2(centerX - 180f, 64f), _homeText, HorizontalAlignment.Center, 360f, 13, Gold);
        }

        private void DrawBossBar(float centerX)
        {
            float bannerCover = _bannerTimer > 0f ? FadeAlpha(_bannerTimer, BannerDuration) : 0f;
            float a = _bossAlpha * (1f - bannerCover);
            if (a <= 0.01f) return;

            const float w = 520f;
            DrawShadowText(new Vector2(centerX - 300f, 128f), _bossName, HorizontalAlignment.Center, 600f, 20, new Color(Ink.R, Ink.G, Ink.B, a));
            DrawRect(new Rect2(centerX - w * 0.5f - 3f, 142f, w + 6f, 13f), new Color(0f, 0f, 0f, 0.58f * a));
            DrawRect(new Rect2(centerX - w * 0.5f, 145f, w * _bossLagFrac, 7f), new Color(1f, 0.86f, 0.70f, 0.85f * a));
            DrawRect(new Rect2(centerX - w * 0.5f, 145f, w * _bossFrac, 7f), new Color(0.72f, 0.07f, 0.06f, a));
        }

        private void DrawBanner(float centerX)
        {
            if (_bannerTimer <= 0f || string.IsNullOrEmpty(_bannerTitle)) return;
            float a = FadeAlpha(_bannerTimer, BannerDuration) * (1f - _scoreboardAlpha);
            if (a <= 0.01f) return;

            string line1 = _bannerSub, line2 = "";
            if (!string.IsNullOrEmpty(_bannerSub) && _bannerSub.Length > 72)
            {
                int mid = _bannerSub.Length / 2;
                int split = _bannerSub.LastIndexOf(' ', Math.Min(_bannerSub.Length - 1, mid + 14));
                if (split < 20) split = _bannerSub.IndexOf(' ', Math.Max(0, mid - 14));
                if (split > 0 && split < _bannerSub.Length - 1)
                {
                    line1 = _bannerSub.Substring(0, split).TrimEnd();
                    line2 = _bannerSub.Substring(split + 1).TrimStart();
                }
            }
            bool twoLines = !string.IsNullOrEmpty(line2);
            float bandAlpha = a * Mathf.Lerp(0.32f, 0.78f, _glare);
            DrawRect(new Rect2(centerX - 430f, 92f, 860f, twoLines ? 132f : 112f), new Color(0.03f, 0.025f, 0.02f, bandAlpha));
            DrawShadowText(new Vector2(centerX - 420f, 142f), _bannerTitle, HorizontalAlignment.Center, 840f, 42, new Color(Ink.R, Ink.G, Ink.B, a));
            if (!string.IsNullOrEmpty(line1))
            {
                Color subC = Dim.Lerp(Ink, _glare);
                DrawShadowText(new Vector2(centerX - 410f, 178f), line1, HorizontalAlignment.Center, 820f, 17, new Color(subC.R, subC.G, subC.B, a));
                if (twoLines)
                    DrawShadowText(new Vector2(centerX - 410f, 200f), line2, HorizontalAlignment.Center, 820f, 17, new Color(subC.R, subC.G, subC.B, a));
            }
        }

        private void DrawMedalPopup(float centerX)
        {
            if (_medalTimer <= 0f || string.IsNullOrEmpty(_medalTitle)) return;
            float age = MedalDuration - _medalTimer;
            float a = Mathf.Clamp(age / 0.08f, 0f, 1f) * Mathf.Clamp(_medalTimer / 0.45f, 0f, 1f) * (1f - _scoreboardAlpha);
            if (a <= 0.01f) return;

            float lineW = 60f + 60f * Mathf.Clamp(age / 0.25f, 0f, 1f);
            Color gc = new Color(Gold.R, Gold.G, Gold.B, a);
            DrawLine(new Vector2(centerX - 250f - lineW * 0.5f, 214f), new Vector2(centerX - 250f + lineW * 0.5f, 214f), gc, 2f);
            DrawLine(new Vector2(centerX + 250f - lineW * 0.5f, 214f), new Vector2(centerX + 250f + lineW * 0.5f, 214f), gc, 2f);
            DrawShadowText(new Vector2(centerX - 320f, 226f), _medalTitle, HorizontalAlignment.Center, 640f, 26, gc);
            DrawShadowText(new Vector2(centerX - 320f, 250f), _medalSub, HorizontalAlignment.Center, 640f, 14, new Color(Gold.R, Gold.G, Gold.B, a * 0.9f));
        }

        private void DrawPromptAndToast(float centerX, float centerY, float bottomY)
        {
            float hide = 1f - _scoreboardAlpha;
            if (!string.IsNullOrEmpty(_promptText) && hide > 0.05f)
            {
                // a prompt may be long or hold more than one line: it wraps instead of being cut off
                var at = new Vector2(centerX - 420f, centerY + 172f);   // below what is being looked at, not over it
                DrawMultilineString(ThemeDB.FallbackFont, at + new Vector2(1.5f, 1.5f), _promptText, HorizontalAlignment.Center, 840f, 17,
                    modulate: new Color(0f, 0f, 0f, hide * 0.85f));
                DrawMultilineString(ThemeDB.FallbackFont, at, _promptText, HorizontalAlignment.Center, 840f, 17,
                    modulate: new Color(Ink.R, Ink.G, Ink.B, hide));
            }
            if (_toastTimer > 0f && !string.IsNullOrEmpty(_toastText))
            {
                float a = FadeAlpha(_toastTimer, ToastDuration);
                // a long message wraps, growing upwards so that it stays clear of what sits at the bottom
                Font font = ThemeDB.FallbackFont;
                const float width = 640f;
                float extra = Mathf.Max(0f, font.GetMultilineStringSize(_toastText, HorizontalAlignment.Center, width, 15).Y - font.GetHeight(15));
                var at = new Vector2(centerX - width * 0.5f, bottomY - 76f - ToastLift - extra);
                DrawMultilineString(font, at + new Vector2(1.5f, 1.5f), _toastText, HorizontalAlignment.Center, width, 15, modulate: new Color(0f, 0f, 0f, a * 0.85f));
                DrawMultilineString(font, at, _toastText, HorizontalAlignment.Center, width, 15, modulate: new Color(Gold.R, Gold.G, Gold.B, a));
            }
        }

        private void DrawScoreboard(Vector2 center)
        {
            if (_scoreboardAlpha <= 0.02f) return;
            float a = _scoreboardAlpha;
            const float w = 620f;
            const float h = 340f;
            var rect = new Rect2(center - new Vector2(w * 0.5f, h * 0.5f), new Vector2(w, h));
            DrawRect(rect, new Color(0.03f, 0.025f, 0.02f, 0.90f * a));
            DrawRect(rect, new Color(Brass.R, Brass.G, Brass.B, 0.72f * a), filled: false, width: 2f);
            DrawShadowText(new Vector2(rect.Position.X + 20f, rect.Position.Y + 34f), _scoreboardTitle, HorizontalAlignment.Center, w - 40f, 22, new Color(Ink.R, Ink.G, Ink.B, a));
            DrawLine(new Vector2(rect.Position.X + 24f, rect.Position.Y + 46f), new Vector2(rect.Position.X + w - 24f, rect.Position.Y + 46f), new Color(Brass.R, Brass.G, Brass.B, 0.45f * a), 1.5f);

            for (int i = 0; i < _scoreboardRows.Count && i < 11; i++)
            {
                float ry = rect.Position.Y + 74f + i * 22f;
                var row = _scoreboardRows[i];
                DrawShadowText(new Vector2(rect.Position.X + 36f, ry), row.Label, HorizontalAlignment.Right, 230f, 14, new Color(Dim.R, Dim.G, Dim.B, a));
                DrawShadowText(new Vector2(rect.Position.X + 296f, ry), row.Value, HorizontalAlignment.Left, 290f, 14, new Color(Ink.R, Ink.G, Ink.B, a));
            }
        }

        private static float FadeAlpha(float left, float total) =>
            Mathf.Clamp((total - left) / 0.4f, 0f, 1f) * Mathf.Clamp(left / 1.0f, 0f, 1f);

        private void DrawShadowText(Vector2 pos, string text, HorizontalAlignment align, float width, int fontSize, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            Color sh = new Color(0f, 0f, 0f, color.A * 0.85f);
            DrawString(ThemeDB.FallbackFont, pos + new Vector2(1.5f, 1.5f), text, align, width, fontSize, sh);
            DrawString(ThemeDB.FallbackFont, pos, text, align, width, fontSize, color);
        }
    }
}
