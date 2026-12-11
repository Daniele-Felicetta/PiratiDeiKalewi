#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using PryingEyes.Cattedrale;

namespace DesertPrototype
{
    /// <summary>A master's bench on screen (Unity's Botteghe and Officina): a list chosen with the arrows, the D-pad or the
    /// mouse, and the master's blow, a mark that runs to and fro and is struck when it lies on the gold.</summary>
    public partial class DesertWorkshopPanel : Control
    {
        private const float BarWidth = 560f;
        private static readonly Vector2 Design = new(780f, 620f);   // shrunk to fit a split-screen cell

        /// <summary>The keyboard and the mouse are only the first player's; a pad's events are routed by the owner.</summary>
        public bool Keyboard = true;
        public Action? Closed;
        /// <summary>Runs what a line does as the player at the bench.</summary>
        public Action<Action> RunAs = what => what();

        private BancoDef _banco = null!;
        private Func<List<WorkshopRow>> _rows = null!;
        private Func<string> _stock = () => "";
        private List<WorkshopRow> _list = new();
        private int _at;
        private VBoxContainer _page = null!;
        private Label _told = null!;
        private WorkshopRow? _striking;
        private int _blow;
        private int _hits;
        private float _time;
        private ColorRect? _mark;

        public bool Striking => _striking != null;
        public IReadOnlyList<WorkshopRow> Rows => _list;

        public void Open(BancoDef banco, Func<List<WorkshopRow>> rows, Func<string> stock)
        {
            _banco = banco;
            _rows = rows;
            _stock = stock;
            Size = Design;
            Fit();

            var back = new ColorRect { Color = new Color(0.05f, 0.035f, 0.025f, 0.93f), Size = Design };
            AddChild(back);
            var margin = new MarginContainer { AnchorRight = 1f, AnchorBottom = 1f };
            foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
                margin.AddThemeConstantOverride(side, 22);
            back.AddChild(margin);
            _page = new VBoxContainer();
            _page.AddThemeConstantOverride("separation", 8);
            margin.AddChild(_page);
            _told = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _told.AddThemeColorOverride("font_color", new Color(1f, 0.83f, 0.42f));
            Show(string.Empty);
        }

        private void Show(string told)
        {
            foreach (Node child in _page.GetChildren())
            {
                _page.RemoveChild(child);
                if (child != _told) child.QueueFree();
            }
            _mark = null;
            _page.AddChild(Text(_banco.nome, 22, new Color(0.95f, 0.88f, 0.68f)));
            _page.AddChild(Text(_stock(), 13, new Color(0.72f, 0.66f, 0.55f)));
            _list = _rows();
            _at = Math.Clamp(_at, 0, _list.Count);   // the last line is "leave"
            for (int i = 0; i <= _list.Count; i++) _page.AddChild(Line(i));
            if (told.Length > 0) _told.Text = told;
            _page.AddChild(_told);
            _page.AddChild(Text("Frecce o croce: scegli  ·  Invio, F o A: conferma  ·  Esc o B: lascia", 12, new Color(0.55f, 0.52f, 0.47f)));
        }

        private static Label Text(string text, int size, Color color)
        {
            var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", color);
            return label;
        }

        private Control Line(int i)
        {
            bool leave = i == _list.Count, open = leave || _list[i].Open;
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
            var style = new StyleBoxFlat
            {
                BgColor = i == _at ? new Color(0.36f, 0.25f, 0.12f, 0.95f) : new Color(0.13f, 0.10f, 0.07f, 0.9f),
                ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6
            };
            box.AddThemeStyleboxOverride("panel", style);
            box.AddChild(Text(leave ? "Lascia il banco" : _list[i].Text, 14, open ? new Color(0.93f, 0.91f, 0.86f) : new Color(0.52f, 0.5f, 0.46f)));
            box.GuiInput += e =>
            {
                if (Keyboard && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    _at = i;
                    Choose();
                }
            };
            return box;
        }

        public void Move(int step)
        {
            if (Striking) return;
            _at = (_at + step + _list.Count + 1) % (_list.Count + 1);
            Show(_told.Text);
        }

        /// <summary>Confirm: the chosen line, or a hit of the blow in course.</summary>
        public void Choose()
        {
            if (Striking) { Hit(); return; }
            if (_at >= _list.Count) { Leave(); return; }
            WorkshopRow row = _list[_at];
            if (!row.Open) return;
            if (row.Strike != null) StartBlow(row);
            else if (row.Act != null)
            {
                string told = "";
                RunAs(() => told = row.Act());
                Show(told);
            }
        }

        /// <summary>Back: leaves the bench; during a blow it lets the master finish with the hits made so far.</summary>
        public void Back()
        {
            if (Striking) Finish();
            else Leave();
        }

        /// <summary>Shuts the bench (a blow, a fall, the dawn): a blow in course is lost, nothing is paid.</summary>
        public void Leave()
        {
            _striking = null;
            Closed?.Invoke();
            QueueFree();
        }

        // ------------------------------------------------------------------ the master's blow

        private void StartBlow(WorkshopRow row)
        {
            _striking = row;
            _blow = _hits = 0;
            ShowBlow("");
        }

        private void ShowBlow(string word)
        {
            foreach (Node child in _page.GetChildren())
            {
                _page.RemoveChild(child);
                if (child != _told) child.QueueFree();
            }
            _time = 0f;
            _page.AddChild(Text("Il colpo del maestro", 22, new Color(0.95f, 0.88f, 0.68f)));
            _page.AddChild(Text(_striking!.Text, 13, new Color(0.72f, 0.66f, 0.55f)));
            _page.AddChild(Text($"Colpo {_blow + 1} di {Colpo.Colpi}  ·  a segno {_hits}  {word}", 16, new Color(0.93f, 0.91f, 0.86f)));

            var bar = new Control { CustomMinimumSize = new Vector2(BarWidth, 30f), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
            bar.AddChild(new ColorRect { Color = new Color(0.16f, 0.13f, 0.1f), Size = new Vector2(BarWidth, 30f) });
            float wide = Colpo.Larghezza(_blow) * BarWidth;
            bar.AddChild(new ColorRect
            {
                Color = new Color(0.85f, 0.66f, 0.2f),
                Position = new Vector2(Colpo.Centro(_striking.Seed, _blow) * BarWidth - wide * 0.5f, 0f),
                Size = new Vector2(wide, 30f)
            });
            _mark = new ColorRect { Color = Colors.White, Size = new Vector2(4f, 38f), Position = new Vector2(-2f, -4f) };
            bar.AddChild(_mark);
            _page.AddChild(bar);
            _page.AddChild(Text("Invio, F o A: colpisci quando il segno è sull'oro  ·  Esc o B: lascia fare al maestro", 12, new Color(0.55f, 0.52f, 0.47f)));
        }

        private void Hit()
        {
            bool good = Colpo.Centrato(Colpo.Segno(_time, _blow), _striking!.Seed, _blow);
            if (good) _hits++;
            if (++_blow >= Colpo.Colpi) Finish();
            else ShowBlow(good ? "·  centrato!" : "·  fuori");
        }

        private void Finish()
        {
            WorkshopRow row = _striking!;
            _striking = null;
            string told = "";
            RunAs(() => told = row.Strike!(_hits));
            Show(told);
        }

        private void Fit()
        {
            Vector2 room = GetParentAreaSize();
            if (room.X <= 0f || room.Y <= 0f) return;
            float k = Mathf.Min(1f, Mathf.Min(room.X / Design.X, room.Y / Design.Y));
            Scale = new Vector2(k, k);
            Position = (room - Design * k) * 0.5f;
        }

        public override void _Process(double delta)
        {
            Fit();
            if (!Striking || _mark == null) return;
            _time += (float)delta;
            _mark.Position = new Vector2(Colpo.Segno(_time, _blow) * BarWidth - 2f, -4f);
        }

        /// <summary>A key or a pad button; true when the bench took it.</summary>
        public bool Handle(InputEvent @event)
        {
            if (@event is InputEventKey { Pressed: true, Echo: false } key)
            {
                if (!Keyboard) return false;
                Key code = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
                if (code is Key.Up or Key.W) Move(-1);
                else if (code is Key.Down or Key.S) Move(1);
                else if (code is Key.Enter or Key.KpEnter or Key.F or Key.Space) Choose();
                else if (code is Key.Escape or Key.Backspace) Back();
                else return false;
                return true;
            }
            if (@event is InputEventJoypadButton { Pressed: true } pad)
            {
                if (pad.ButtonIndex == JoyButton.DpadUp) Move(-1);
                else if (pad.ButtonIndex == JoyButton.DpadDown) Move(1);
                else if (pad.ButtonIndex is JoyButton.A or JoyButton.X) Choose();
                else if (pad.ButtonIndex is JoyButton.B or JoyButton.Start) Back();
                else return false;
                return true;
            }
            return false;
        }
    }
}
