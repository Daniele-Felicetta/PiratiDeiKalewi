using System;
using Godot;

namespace GodotKit
{
    /// <summary>One page of the guide: a paragraph, or up to three columns of "#HEADING" and "key|what it does" lines.</summary>
    public sealed class MenuGuidePage
    {
        public string Title = "";
        public string Text = "";
        public string[] Columns = Array.Empty<string>();
        public string Footnote = "";
    }

    /// <summary>What a game puts on its menus: the words around them and, if it has one, the picture beside the main
    /// page. Set before the menu enters the tree.</summary>
    public sealed class MenuBranding
    {
        public string House = "";          // small capitals at the top left
        public string Motto = "";          // at the top right
        public string Kicker = "";         // over the title
        public string[] TitleLines = { "MENU" };
        public int TitleSize = 79;         // smaller for a long title
        public string SettingsTitle = "Impostazioni";
        public string SettingsKicker = "IMPOSTAZIONI";   // at the right of the settings' title
        public string GuideKicker = "COME SI GIOCA";     // at the right of the guide's title
        public string Subtitle = "";
        public string Tagline = "";        // under the picture
        public string TipTitle = "CONSIGLIO";
        public string[] Tips = Array.Empty<string>();
        public string Version = "";
        public string PlayText = "Gioca";
        public string RestartText = "Ricomincia";
        public string StayText = "Resta";
        public string LeaveNote = "";
        public string RespawnText = "Rinasci";
        public string DeathNote = "";
        public string CharactersNote = "";
        public string GuideTitle = "Come si gioca";
        public MenuGuidePage[] Guide = Array.Empty<MenuGuidePage>();
        /// <summary>The picture, drawn on the menu's 1280 by 720 page; it may read the menu's settings.</summary>
        public Func<PauseMenuHud, Control> Picture;
        /// <summary>The colours and type (null: brass on dark green).</summary>
        public MenuPalette Palette;
        /// <summary>What lies behind every page, over the whole screen; it may read the screen open and the settings. Null: the
        /// kit's dark wall (<see cref="MenuBackdrop"/>).</summary>
        public Func<PauseMenuHud, Control> Backdrop;
    }

    /// <summary>The colours and type of a game's menus (<see cref="MenuBranding.Palette"/>). The default is brass on a very
    /// dark green with a serif for titles.</summary>
    public sealed class MenuPalette
    {
        /// <summary>The accent: kickers, headings, arrows, the bookmark of the chosen entry, rules.</summary>
        public Color Accent = new(0.69f, 0.53f, 0.30f);
        /// <summary>Text, and the text of the entries.</summary>
        public Color Ink = new(0.93f, 0.89f, 0.80f);
        public Color Dim = new(0.60f, 0.70f, 0.67f);
        public Color Warn = new(0.96f, 0.42f, 0.34f);
        public Color Plate = new(0.11f, 0.133f, 0.129f, 0.98f);
        public Color Chosen = new(0.29f, 0.23f, 0.13f);
        /// <summary>The text of an entry that is chosen (on <see cref="Chosen"/>).</summary>
        public Color ChosenInk = new(0.93f, 0.89f, 0.80f);
        public Color Edge = new(0.64f, 0.49f, 0.28f, 0.50f);
        /// <summary>The words round the page (house, motto, the keys, the version) and its two rules: on the backdrop itself.</summary>
        public Color FrameAccent = new(0.69f, 0.53f, 0.30f);
        public Color FrameDim = new(0.60f, 0.70f, 0.67f);
        /// <summary>A note beside an entry (who plays), readable on the entry chosen or not.</summary>
        public Color Note = new(0.69f, 0.53f, 0.30f);
        /// <summary>The well of a text field and the track of a slider.</summary>
        public Color Well = new(0.03f, 0.03f, 0.03f, 0.9f);
        public string[] SerifFonts = { "Georgia", "Cambria", "Times New Roman", "serif" };
        public string[] UtilityFonts = { "Bahnschrift", "Segoe UI", "Arial", "sans-serif" };
    }

    /// <summary>The menus' colours, fonts and styles, from the palette in use (<see cref="Use"/>).</summary>
    public static class MenuLook
    {
        private static MenuPalette _p = new();

        /// <summary>The palette the menus are drawn with from now on (null: the default).</summary>
        public static void Use(MenuPalette palette)
        {
            _p = palette ?? new MenuPalette();
            _utility = _serif = _italic = _spaced = null;
        }

        public static Color Brass => _p.Accent;
        public static Color Ink => _p.Ink;
        public static Color Dim => _p.Dim;
        public static Color Warn => _p.Warn;
        public static Color Plate => _p.Plate;
        public static Color Chosen => _p.Chosen;
        public static Color ChosenInk => _p.ChosenInk;
        public static Color Edge => _p.Edge;
        public static Color FrameAccent => _p.FrameAccent;
        public static Color FrameDim => _p.FrameDim;
        public static Color Note => _p.Note;

        private static Font _utility, _serif, _italic, _spaced;
        public static Font Utility => _utility ??= Installed(false, _p.UtilityFonts);
        public static Font Serif => _serif ??= Installed(false, _p.SerifFonts);
        public static Font Italic => _italic ??= Installed(true, _p.SerifFonts);
        public static Font Spaced => _spaced ??= new FontVariation { BaseFont = Utility, SpacingGlyph = 3 };

        /// <summary>A button drawn as chosen while it is not under the pointer (the open tab, the character in use).</summary>
        public static void MarkChosen(Button button, float k)
        {
            button.AddThemeStyleboxOverride("normal", Box(Chosen, Edge, Line(k), -1, 8f * k));
            button.AddThemeColorOverride("font_color", ChosenInk);
        }

        private static Font Installed(bool italic, params string[] names) => new SystemFont { FontNames = names, FontItalic = italic };

        public static StyleBoxFlat Box(Color fill, Color edge, int width = 1, int left = -1, float padding = 8f)
        {
            var box = new StyleBoxFlat
            {
                BgColor = fill, BorderColor = edge, ContentMarginLeft = padding, ContentMarginRight = padding,
                ContentMarginTop = 2f, ContentMarginBottom = 2f
            };
            box.SetBorderWidthAll(width);
            box.SetCornerRadiusAll(3);
            if (left >= 0) box.BorderWidthLeft = left;
            return box;
        }

        /// <summary>The plate under the pointer or the pad: warmer, with a brass bookmark down its left side.</summary>
        public static StyleBoxFlat ChosenBox(float k, float padding = 8f)
        {
            var box = Box(Chosen, new Color(Brass, 0.90f), Line(k), Mathf.Max(3, Mathf.RoundToInt(4f * k)), padding * k);
            box.ShadowSize = Mathf.Max(1, Mathf.RoundToInt(3f * k));
            box.ShadowColor = new Color(0f, 0f, 0f, 0.20f);
            box.ShadowOffset = new Vector2(0f, Mathf.Max(1f, 2f * k));
            return box;
        }

        public static int Line(float k) => Mathf.Max(1, Mathf.RoundToInt(k));

        private static StyleBoxFlat Bar(Color colour, float k) => new() { BgColor = colour, ContentMarginTop = 2.5f * k, ContentMarginBottom = 2.5f * k };

        private static ImageTexture Knob(Color colour, float width, float height)
        {
            var image = Image.CreateEmpty(Mathf.Max(2, Mathf.RoundToInt(width)), Mathf.Max(2, Mathf.RoundToInt(height)), false, Image.Format.Rgba8);
            image.Fill(colour);
            return ImageTexture.CreateFromImage(image);
        }

        /// <summary>The theme of the menus drawn <paramref name="k"/> times the size of their 1280 by 720 page.</summary>
        public static Theme Build(float k)
        {
            var theme = new Theme { DefaultFont = Utility, DefaultFontSize = Mathf.RoundToInt(20f * k) };
            int line = Line(k);
            float pad = 8f * k;
            var chosen = ChosenBox(k);
            var pressed = Box(Chosen.Darkened(0.25f), Brass, line, Mathf.Max(2, Mathf.RoundToInt(3f * k)), pad);
            theme.SetStylebox("normal", "Button", Box(Plate, Edge, line, -1, pad));
            theme.SetStylebox("hover", "Button", chosen);
            theme.SetStylebox("focus", "Button", chosen);
            theme.SetStylebox("pressed", "Button", pressed);
            theme.SetStylebox("hover_pressed", "Button", pressed);
            theme.SetStylebox("disabled", "Button", Box(Plate.Darkened(0.4f), new Color(Edge, 0.2f), line, -1, pad));
            theme.SetColor("font_color", "Button", Ink);
            foreach (var name in new[] { "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" })
                theme.SetColor(name, "Button", ChosenInk);
            theme.SetColor("font_disabled_color", "Button", new Color(Ink, 0.35f));
            theme.SetColor("font_color", "Label", Ink);

            theme.SetStylebox("slider", "HSlider", Bar(new Color(_p.Well, 0.6f), k));
            theme.SetStylebox("grabber_area", "HSlider", Bar(Brass, k));
            theme.SetStylebox("grabber_area_highlight", "HSlider", Bar(Brass.Lightened(0.3f), k));
            theme.SetIcon("grabber", "HSlider", Knob(Ink, 9f * k, 24f * k));
            theme.SetIcon("grabber_highlight", "HSlider", Knob(Ink.Lightened(0.6f), 11f * k, 28f * k));
            theme.SetIcon("grabber_disabled", "HSlider", Knob(Dim, 9f * k, 24f * k));

            theme.SetStylebox("normal", "LineEdit", Box(_p.Well, Edge, line, -1, pad));
            theme.SetStylebox("focus", "LineEdit", Box(Colors.Transparent, Brass, line * 2, -1, pad));
            theme.SetColor("font_color", "LineEdit", Ink);
            theme.SetColor("font_placeholder_color", "LineEdit", new Color(Dim, 0.6f));

            theme.SetStylebox("background", "ProgressBar", Bar(new Color(Brass, 0.30f), k));
            theme.SetStylebox("fill", "ProgressBar", Bar(Brass, k));

            var scroll = Box(new Color(0f, 0f, 0f, 0.35f), Colors.Transparent, 0, -1, 3f * k);
            theme.SetStylebox("scroll", "VScrollBar", scroll);
            theme.SetStylebox("grabber", "VScrollBar", Box(new Color(Brass, 0.55f), Colors.Transparent, 0, -1, 3f * k));
            theme.SetStylebox("grabber_highlight", "VScrollBar", Box(Brass, Colors.Transparent, 0, -1, 3f * k));
            return theme;
        }
    }

    /// <summary>The wall behind the menus: a dark gradient, an engraved floor running away to a horizon, thin columns
    /// at the sides and a little dust that drifts up. Drawn over the whole screen.</summary>
    public sealed partial class MenuBackdrop : Control
    {
        public Func<bool> Animated;
        private float _time, _next;

        private bool Moving => Animated?.Invoke() ?? false;

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree() || !Moving) return;
            _time += (float)delta;
            if (_time < _next) return;
            _next = _time + 0.08f;
            QueueRedraw();
        }

        public override void _Draw()
        {
            Vector2 size = Size;
            if (size.X < 1f || size.Y < 1f) return;
            float k = Mathf.Min(size.X / 1280f, size.Y / 720f), cx = size.X * 0.5f, cy = size.Y * 0.5f;
            var low = new Color(0.018f, 0.04f, 0.045f);
            var high = new Color(0.045f, 0.10f, 0.105f);
            DrawPolygon(new[] { Vector2.Zero, new Vector2(size.X, 0f), size, new Vector2(0f, size.Y) }, new[] { high, high, low, low });

            var faint = new Color(0.32f, 0.45f, 0.37f, 0.12f);
            for (int i = -12; i <= 12; i++)
                DrawLine(new Vector2(cx + i * 90f * k, size.Y), new Vector2(cx + i * 18f * k, cy + 65f * k), faint, 1f);
            for (int i = 0; i < 9; i++)
            {
                float y = size.Y - Mathf.Pow(i / 8f, 0.6f) * size.Y * 0.30f;
                DrawLine(new Vector2(0f, y), new Vector2(size.X, y), faint, 1f);
            }
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 5; i++)
                {
                    float x = cx + side * (590f + i * 21f) * k;
                    DrawLine(new Vector2(x, 0f), new Vector2(x, size.Y), faint, 1f);
                }

            float t = Moving ? _time : 0f;
            for (int i = 0; i < 100; i++)
            {
                float x = Mathf.Sin(i * 127.1f) * size.X * 0.48f, y = Mathf.Cos(i * 73.3f) * size.Y * 0.45f;
                float alpha = 0.16f;
                if (t > 0f)
                {
                    float rise = 0.006f + 0.006f * Mathf.Abs(Mathf.Sin(i * 3.7f));
                    float v = Mathf.PosMod(y / size.Y + 0.5f + t * rise, 1f);
                    y = (v - 0.5f) * size.Y;
                    x += Mathf.Sin(t * 0.17f + i) * 7f * k;
                    alpha *= 0.55f + 0.45f * Mathf.Sin(t * 0.8f + i * 1.9f);
                }
                DrawRect(new Rect2(cx + x, cy - y, 1.4f * k, 1.4f * k), new Color(0.74f, 0.63f, 0.42f, alpha));
            }
        }
    }

    /// <summary>A choice shown as "‹ value ›": left and right (keys, pad, or a click on that side) go through the
    /// options, accept goes on to the next.</summary>
    public sealed partial class MenuSelector : Button
    {
        private string[] _options = { "" };
        private Func<int> _get;
        private Action<int> _set;
        public Action Changed;

        public MenuSelector Setup(float k, string[] options, Func<int> get, Action<int> set)
        {
            _options = options;
            _get = get;
            _set = set;
            ClipText = true;
            Pressed += () => Step(1);
            Arrow("‹", 0f, k);
            Arrow("›", 1f, k);
            Refresh();
            return this;
        }

        private void Arrow(string glyph, float side, float k)
        {
            var label = new Label { Text = glyph, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(26f * k));
            label.AddThemeColorOverride("font_color", MenuLook.Note);
            label.AnchorLeft = label.AnchorRight = side;
            label.AnchorBottom = 1f;
            label.OffsetLeft = (side > 0f ? -46f : 6f) * k;
            label.OffsetRight = (side > 0f ? -6f : 46f) * k;
            label.OffsetBottom = -3f * k;
            AddChild(label);
        }

        public void Refresh()
        {
            if (_get != null && _options.Length > 0) Text = _options[Math.Clamp(_get(), 0, _options.Length - 1)];
        }

        public void SetOptions(string[] options)
        {
            _options = options;
            Refresh();
        }

        private void Step(int by)
        {
            if (_get == null || Disabled) return;
            _set(Mathf.PosMod(_get() + by, _options.Length));
            Refresh();
            Changed?.Invoke();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event.IsActionPressed("ui_left", true)) Step(-1);
            else if (@event.IsActionPressed("ui_right", true)) Step(1);
            else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mouse)
            {
                GrabFocus();
                Step(mouse.Position.X < Size.X * 0.25f ? -1 : 1);
            }
            else return;
            AcceptEvent();
        }
    }
}
