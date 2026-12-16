using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public partial class PauseMenuHud
    {
        // characters
        private IReadOnlyList<MenuCharacterSummary> _roster;
        private IReadOnlyList<string> _problems;
        private VBoxContainer _charListBox;
        private Label _charName, _charLevel, _charLook, _charDetails, _charProblemsLabel;
        private ProgressBar _charXpBar;
        private Button _charDeleteBtn;
        private string _selectedCharId = "";
        private bool _deleteArmed;
        // new character
        private LineEdit _createNameEdit;
        private MenuSelector _createLook;
        private Label _createBlurbLabel, _createErrorLabel;
        private int _createLookIndex;
        private string[] _lookNames = { Wording.T("Il Custode"), Wording.T("La Dottoressa"), Wording.T("Il Reporter"), Wording.T("La Cacciatrice") };
        private string[] _lookBlurbs = { "", "", "", "" };
        // islands: only where the game gives a catalog
        private string[] _islandNames, _islandBlurbs;
        private int _createIslandIndex;
        private MenuSelector _createIsland;
        private Label _createIslandBlurb;
        private bool HasIslands => _islandNames is { Length: > 0 };
        // co-op and split screen
        private LineEdit _coopAddressEdit, _coopPortEdit;
        private int _coopLan;
        private Label _coopLanNote, _coopStatusLabel, _padCountLabel, _splitStatusLabel;
        private Button _splitP1Btn;
        private bool _splitP1Pad;
        // settings and guide
        private readonly List<Control> _settingsPages = new(), _guidePages = new();
        private readonly List<Button> _settingsTabs = new(), _guideTabs = new();
        private readonly List<Control> _settingsFirst = new();
        private readonly List<Action> _settingsRefreshers = new();
        private int _settingsPage, _guidePage;
        private Label _hintLabel;
        private bool _syncingSettings;

        private void ForgetPages()
        {
            _settingsPages.Clear();
            _settingsTabs.Clear();
            _settingsFirst.Clear();
            _settingsRefreshers.Clear();
            _guidePages.Clear();
            _guideTabs.Clear();
        }

        // -- characters ------------------------------------------------------------------------------

        private void BuildCharactersScreen()
        {
            var s = Screen(MenuScreen.Characters);
            Title(s, Wording.T("Personaggi"), 124);
            Text(s, Branding.CharactersNote, 90, 163, 1100, 28, 19, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);

            var scroll = Put(s, new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true }, 100, 206, 497, 306);
            _charListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _charListBox.AddThemeConstantOverride("separation", Fs(5));
            scroll.AddChild(_charListBox);

            _charName = Text(s, "", 650, 212, 560, 50, 36, MenuLook.Ink, MenuLook.Serif);
            _charXpBar = Put(s, new ProgressBar { MaxValue = 1.0, ShowPercentage = false, MouseFilter = MouseFilterEnum.Ignore }, 652, 264, 458, 6);
            _charLevel = Text(s, "", 650, 280, 540, 22, 15, MenuLook.Brass);
            _charLook = Para(s, "", 650, 304, 540, 46, 16, MenuLook.Ink);
            _charDetails = Para(s, "", 650, 366, 540, 140, 16, MenuLook.Dim);
            _charProblemsLabel = Para(s, "", 90, 510, 1100, 20, 13, MenuLook.Warn, null, HorizontalAlignment.Center);

            // with islands to choose there are three buttons in the row
            Btn(s, Wording.T("Nuovo personaggio"), HasIslands ? 165 : 280, 532, HasIslands ? 300 : 341, 50, 22, () =>
            {
                _createNameEdit.Text = "";
                _createErrorLabel.Text = "";
                RefreshCreateLook();
                RefreshCreateIsland();
                ShowScreen(MenuScreen.CharacterCreate);
            });
            if (HasIslands)
                Btn(s, "Cambia isola", 490, 532, 300, 50, 22, () =>
                {
                    if (!string.IsNullOrEmpty(_selectedCharId)) OnCycleIsland?.Invoke(_selectedCharId);
                });
            // a character is gone for good: asked twice
            _charDeleteBtn = Btn(s, "Elimina", HasIslands ? 815 : 660, 532, HasIslands ? 300 : 341, 50, 22, () =>
            {
                if (string.IsNullOrEmpty(_selectedCharId)) return;
                if (!_deleteArmed)
                {
                    _deleteArmed = true;
                    _charDeleteBtn.Text = "Premi ancora per eliminare";
                    return;
                }
                DisarmDelete();
                OnDeleteCharacter?.Invoke(_selectedCharId);
            });
            _charDeleteBtn.FocusExited += DisarmDelete;
            Centred(s, "Indietro", 596, 340, 48, 22, () => ShowScreen(_returnScreen));
        }

        private void DisarmDelete()
        {
            _deleteArmed = false;
            if (_charDeleteBtn != null) _charDeleteBtn.Text = "Elimina";
        }

        public void SetCharacterRoster(IReadOnlyList<MenuCharacterSummary> list, IReadOnlyList<string> problems)
        {
            _roster = list;
            _problems = problems;
            ApplyRoster();
        }

        private void ApplyRoster()
        {
            if (_charListBox == null) return;
            bool hadFocus = IsInsideTree() && GetViewport().GuiGetFocusOwner() is Control owner && _charListBox.IsAncestorOf(owner);
            foreach (Node child in _charListBox.GetChildren())
            {
                _charListBox.RemoveChild(child);
                child.QueueFree();
            }

            MenuCharacterSummary selected = null;
            Button selectedButton = null;
            int count = _roster?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                MenuCharacterSummary c = _roster[i];
                var button = new Button
                {
                    Text = $"{(c.IsLocal ? "◆   " : "      ")}{c.Name}   ·   liv. {c.Level}",
                    CustomMinimumSize = new Vector2(481f, 50f) * _k,
                    Alignment = HorizontalAlignment.Left,
                    ClipText = true
                };
                button.AddThemeFontSizeOverride("font_size", Fs(21));
                if (c.IsLocal) MenuLook.MarkChosen(button, _k);
                Hover(button);
                button.Pressed += () =>
                {
                    OnUiClick?.Invoke();
                    _selectedCharId = c.Id;
                    OnSelectCharacter?.Invoke(c.Id);
                };
                _charListBox.AddChild(button);
                if (selected == null || c.IsLocal || (!selected.IsLocal && c.Id == _selectedCharId))
                {
                    selected = c;
                    selectedButton = button;
                }
            }

            _selectedCharId = selected?.Id ?? "";
            _charName.Text = selected?.Name ?? Wording.T("Nessun personaggio");
            _charXpBar.Value = selected?.LevelProgress ?? 0f;
            _charLevel.Text = selected != null ? $"LIVELLO {selected.Level}" : "";
            int look = selected != null ? Array.IndexOf(_lookNames, selected.LookName) : -1;
            _charLook.Text = look >= 0 && look < _lookBlurbs.Length && _lookBlurbs[look].Length > 0
                ? $"{selected.LookName} — {_lookBlurbs[look]}" : selected?.LookName ?? "";
            _charDetails.Text = selected?.Details ?? "";
            _charDeleteBtn.Disabled = count <= 1;
            DisarmDelete();
            _charProblemsLabel.Text = _problems != null && _problems.Count > 0 ? "Avvisi salvataggi: " + string.Join(" | ", _problems) : "";
            if (selectedButton != null) _firstFocus[MenuScreen.Characters] = selectedButton;
            if (hadFocus) selectedButton?.GrabFocus();
        }

        // -- new character ---------------------------------------------------------------------------

        private void BuildCharacterCreateScreen()
        {
            var s = Screen(MenuScreen.CharacterCreate);
            Title(s, Wording.T("Nuovo personaggio"), 134);
            bool islands = HasIslands;      // the choice of island needs room: everything above sits closer
            Text(s, "NOME", 440, islands ? 180 : 194, 400, 20, 13, MenuLook.Brass, MenuLook.Spaced, HorizontalAlignment.Center);
            _createNameEdit = new LineEdit
            {
                PlaceholderText = Wording.T("Il nome del sopravvissuto"), MaxLength = 20, Alignment = HorizontalAlignment.Center
            };
            _createNameEdit.AddThemeFontSizeOverride("font_size", Fs(22));
            Put(s, _createNameEdit, 440, islands ? 202 : 220, 400, islands ? 44 : 46);
            Hover(_createNameEdit);
            _firstFocus[MenuScreen.CharacterCreate] = _createNameEdit;

            Text(s, "ASPETTO", 440, islands ? 258 : 288, 400, 20, 13, MenuLook.Brass, MenuLook.Spaced, HorizontalAlignment.Center);
            _createLook = Selector(s, 440, islands ? 280 : 314, 400, islands ? 42 : 46, 22, _lookNames, () => _createLookIndex, i =>
            {
                _createLookIndex = i;
                RefreshCreateLook();
            });
            _createBlurbLabel = Para(s, "", 340, islands ? 328 : 378, 600, islands ? 44 : 80, islands ? 15 : 17, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);
            _createIsland = null;
            _createIslandBlurb = null;
            if (islands)
            {
                Text(s, "ISOLA", 440, 378, 400, 20, 13, MenuLook.Brass, MenuLook.Spaced, HorizontalAlignment.Center);
                _createIsland = Selector(s, 440, 400, 400, 42, 22, _islandNames, () => _createIslandIndex, i =>
                {
                    _createIslandIndex = i;
                    RefreshCreateIsland();
                });
                _createIslandBlurb = Para(s, "", 340, 448, 600, 44, 15, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);
            }
            _createErrorLabel = Text(s, "", 340, islands ? 498 : 468, 600, 24, 16, MenuLook.Warn, null, HorizontalAlignment.Center);

            Btn(s, "Crea", 280, 532, 341, 50, 22, () =>
            {
                string error = OnCreateCharacter?.Invoke(_createNameEdit.Text, _createLookIndex) ?? "";
                if (!string.IsNullOrEmpty(error))
                {
                    _createErrorLabel.Text = error;
                    return;
                }
                ShowScreen(MenuScreen.Characters);
            });
            Btn(s, "Annulla", 660, 532, 341, 50, 22, () => ShowScreen(MenuScreen.Characters));
        }

        public void SetLookCatalog(string[] names, string[] blurbs)
        {
            if (names != null && names.Length > 0) _lookNames = names;
            if (blurbs != null && blurbs.Length > 0) _lookBlurbs = blurbs;
            RefreshCreateLook();
        }

        private void RefreshCreateLook()
        {
            if (_createLook == null || _lookNames.Length == 0) return;
            _createLookIndex = Math.Clamp(_createLookIndex, 0, _lookNames.Length - 1);
            _createLook.SetOptions(_lookNames);
            _createBlurbLabel.Text = _createLookIndex < _lookBlurbs.Length ? _lookBlurbs[_createLookIndex] : "";
        }

        /// <summary>The islands a character can be given; without them the menus do not speak of islands.</summary>
        public void SetIslandCatalog(string[] names, string[] blurbs)
        {
            _islandNames = names;
            _islandBlurbs = blurbs;
            if (_page != null) Build();
        }

        private void RefreshCreateIsland()
        {
            if (_createIsland == null) return;
            _createIslandIndex = Math.Clamp(_createIslandIndex, 0, _islandNames.Length - 1);
            _createIsland.SetOptions(_islandNames);
            _createIslandBlurb.Text = _islandBlurbs != null && _createIslandIndex < _islandBlurbs.Length ? _islandBlurbs[_createIslandIndex] : "";
        }

        // -- co-op -----------------------------------------------------------------------------------

        private void BuildCoopScreen()
        {
            var s = Screen(MenuScreen.Coop);
            Title(s, "Cooperativa", 124);
            Text(s, "Fino a quattro in rete: uno ospita, gli altri si uniscono al suo indirizzo.", 90, 163, 1100, 28, 19,
                MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);

            Text(s, "Indirizzo di chi ospita", 300, 222, 250, 36, 20, MenuLook.Ink);
            _coopAddressEdit = new LineEdit { Text = CoopSession.LoopbackAddress, MaxLength = 64 };
            Put(s, _coopAddressEdit, 560, 220, 420, 40);
            Hover(_coopAddressEdit);
            Text(s, "Porta UDP", 300, 272, 250, 36, 20, MenuLook.Ink);
            _coopPortEdit = new LineEdit { Text = CoopSession.DefaultPort.ToString(), MaxLength = 5 };
            Put(s, _coopPortEdit, 560, 270, 420, 40);
            Hover(_coopPortEdit);
            Text(s, "Chi può entrare", 300, 322, 250, 36, 20, MenuLook.Ink);
            Selector(s, 560, 320, 420, 40, 20, new[] { "Solo questo PC", "La rete locale" }, () => _coopLan, i =>
            {
                _coopLan = i;
                RefreshLanNote();
            });
            _coopLanNote = Para(s, "", 300, 372, 680, 44, 16, MenuLook.Brass, MenuLook.Italic, HorizontalAlignment.Center);
            _coopStatusLabel = Text(s, "", 240, 422, 800, 28, 18, MenuLook.Ink, null, HorizontalAlignment.Center);
            RefreshLanNote();

            _firstFocus[MenuScreen.Coop] = Btn(s, "Ospita", 280, 480, 341, 50, 22, () =>
            {
                bool lan = _coopLan == 1;
                if (OnHostWithOptions != null) OnHostWithOptions(CoopPort(), lan ? "0.0.0.0" : CoopSession.LoopbackAddress, lan);
                else OnHost?.Invoke();
            });
            Btn(s, "Unisciti", 660, 480, 341, 50, 22, () =>
            {
                if (OnJoinWithOptions != null) OnJoinWithOptions(_coopAddressEdit.Text, CoopPort());
                else OnJoin?.Invoke();
            });
            Centred(s, "Indietro", 596, 340, 48, 22, () => ShowScreen(_returnScreen));
        }

        private int CoopPort()
            => int.TryParse(_coopPortEdit.Text, out int port) && port >= 1024 && port <= 65535 ? port : CoopSession.DefaultPort;

        private void RefreshLanNote()
        {
            if (_coopLanNote == null) return;
            _coopLanNote.Text = _coopLan == 1
                ? "Attenzione: la partita accetta chiunque sia sulla tua rete locale. Usa solo reti fidate."
                : "Al sicuro: la partita è visibile solo da questo PC (127.0.0.1).";
        }

        public void SetCoopStatus(string statusText)
        {
            _coopStatus = statusText ?? "";
            ApplyCoopStatus();
        }

        private void ApplyCoopStatus()
        {
            if (_coopStatusLabel != null) _coopStatusLabel.Text = _coopStatus;
        }

        // -- split screen ----------------------------------------------------------------------------

        private void BuildSplitScreen()
        {
            var s = Screen(MenuScreen.SplitScreen);
            Title(s, "Schermo condiviso", 140);
            Text(s, "Da due a quattro giocatori sullo stesso PC, nello stesso gioco: lo schermo si divide in parti uguali.",
                90, 180, 1100, 28, 19, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);
            _padCountLabel = Text(s, "", 340, 218, 600, 28, 19, MenuLook.Ink, null, HorizontalAlignment.Center);

            for (int n = 2; n <= 4; n++)
            {
                int players = n;
                var button = Centred(s, $"{players} giocatori", 256 + (n - 2) * 62, 340, 54, 22, () =>
                {
                    ShowScreen(MenuScreen.Hidden);
                    OnStartSplitScreen?.Invoke(players, _splitP1Pad);
                });
                if (n == 2) _firstFocus[MenuScreen.SplitScreen] = button;
            }
            _splitP1Btn = Centred(s, "", 442, 340, 54, 22, () =>
            {
                _splitP1Pad = !_splitP1Pad;
                RefreshP1Button();
            });
            RefreshP1Button();
            _splitStatusLabel = Para(s, "", 140, 516, 1000, 48, 18, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);
            Centred(s, "Indietro", 582, 340, 54, 22, () => ShowScreen(_returnScreen));
        }

        private void RefreshP1Button() => _splitP1Btn.Text = _splitP1Pad ? "Giocatore 1: controller" : "Giocatore 1: tastiera e mouse";

        private void RefreshPadCount()
        {
            if (_padCountLabel == null) return;
            int pads = Input.GetConnectedJoypads().Count;
            _padCountLabel.Text = $"Controller collegati: {pads}";
            _splitStatusLabel.Text = pads == 0
                ? "Nessun controller collegato: i giocatori 2-4 ne hanno bisogno."
                : "I giocatori 2-4 usano un controller; il primo sceglie qui sopra.";
        }

        // -- settings --------------------------------------------------------------------------------

        private void BuildSettingsScreen()
        {
            var s = Screen(MenuScreen.Settings);
            Text(s, Branding.SettingsTitle, 90, 80, 620, 66, 43, MenuLook.Ink, MenuLook.Serif);
            Text(s, Branding.SettingsKicker, 640, 100, 550, 38, 17, MenuLook.Dim, null, HorizontalAlignment.Right);
            Tabs(s, new[] { "Schermo", "Immagine", "Audio", "Comandi", "Gioco" }, _settingsTabs, SelectSettingsPage);
            Rule(s, 135, 212, 1010, 1, 0.45f);
            _hintLabel = Para(s, "", 90, 566, 1100, 32, 18, MenuLook.Dim, MenuLook.Italic, HorizontalAlignment.Center);

            var page = SettingsPage(s);
            Choice(page, "Modalità schermo", new[] { "Finestra", "Schermo intero" }, () => Settings.WindowMode, i => Settings.WindowMode = i,
                "A schermo intero il gioco occupa tutto il monitor.");
            Choice(page, "Risoluzione", new[] { "Nativa", "1280 × 720", "1600 × 900", "1920 × 1080", "2560 × 1440" },
                () => Settings.ResolutionPreset, i => Settings.ResolutionPreset = i,
                "Dimensione della finestra (in finestra) o del monitor.");
            Switch(page, "Sincronia verticale", "Spenta", "Attiva", () => Settings.VSync, on => Settings.VSync = on,
                "Allinea i fotogrammi al monitor: niente strappi nell'immagine.");
            int[] fpsCaps = { 0, 30, 60, 90, 120, 144, 240 };
            Choice(page, "Limite fotogrammi", new[] { "Illimitato", "30", "60", "90", "120", "144", "240" },
                () => Math.Max(0, Array.IndexOf(fpsCaps, Settings.MaxFps)),
                i => Settings.MaxFps = fpsCaps[Math.Clamp(i, 0, fpsCaps.Length - 1)],
                "Tetto massimo ai fotogrammi al secondo (ignorato con sincronia verticale attiva).");

            page = SettingsPage(s, 36f);
            Percent(page, "Luminosità", () => Settings.Brightness, v => Settings.Brightness = v, "Quanto è chiara l'immagine.");
            Slide(page, "Campo visivo", 45f, 75f, 1f, () => Settings.VerticalFov, v => Settings.VerticalFov = v, FieldOfView,
                "I gradi visti da un lato all'altro di questo schermo.");
            Choice(page, "Qualità delle ombre", new[] { "Bassa", "Media", "Alta" }, () => Settings.ShadowQuality, i => Settings.ShadowQuality = i,
                "Ombre più nette e lontane costano fotogrammi.");
            Choice(page, "Risoluzione di rendering", new[] { "50%", "60%", "70%", "80%", "90%", "100% (nativa)" },
                () => (Settings.RenderScalePercent - 50) / 10, i => Settings.RenderScalePercent = 50 + i * 10,
                "Sotto il 100% il mondo è disegnato più piccolo e ingrandito: più veloce, meno nitido.");
            Choice(page, "Bordi", new[] { "Come sono", "FXAA", "SMAA", "MSAA 4x" }, () => Settings.AntiAlias, i => Settings.AntiAlias = i,
                "L'antialiasing toglie le scalette dai bordi: MSAA 4x anche dalle cose piccole e lontane, e costa di più.");
            Switch(page, "Con più giocatori", "Grafica piena", "Grafica leggera", () => Settings.SplitLight, on => Settings.SplitLight = on,
                "A schermo condiviso, la grafica leggera disegna meno ombre.");
            Percent(page, "Grana della pellicola", () => Settings.GrainAmount, v => Settings.GrainAmount = v, "La grana sopra l'immagine.");
            Percent(page, "Vignettatura", () => Settings.VignetteAmount, v => Settings.VignetteAmount = v, "L'ombra ai bordi dello schermo.");
            Percent(page, "Bagliore", () => Settings.BloomAmount, v => Settings.BloomAmount = v, "L'alone attorno alle luci.");

            page = SettingsPage(s);
            Percent(page, "Volume generale", () => Settings.MasterVolume, v => Settings.MasterVolume = v, "Tutto il suono del gioco.");
            Percent(page, "Effetti", () => Settings.EffectsVolume, v => Settings.EffectsVolume = v, "Spari, passi, versi e porte.");
            Percent(page, "Musica", () => Settings.MusicVolume, v => Settings.MusicVolume = v, "La musica durante il gioco.");
            Percent(page, "Ambiente", () => Settings.AmbienceVolume, v => Settings.AmbienceVolume = v, "Vento, insetti e rumori dei luoghi.");
            Percent(page, "Tema del menu", () => Settings.MenuMusicVolume, v => Settings.MenuMusicVolume = v, "La musica di queste pagine.");
            Switch(page, "Suoni dei menu", "Spenti", "Attivi", () => Settings.UiSounds, on => Settings.UiSounds = on, "I clic quando si sceglie.");

            page = SettingsPage(s);
            Slide(page, "Sensibilità del mouse", 0.25f, 3f, 0.05f, () => Settings.MouseSensitivity, v => Settings.MouseSensitivity = v,
                v => $"{v:0.00}", "Quanto gira la visuale con il mouse.");
            Slide(page, "Sensibilità del controller", 0.25f, 3f, 0.05f, () => Settings.PadSensitivity, v => Settings.PadSensitivity = v,
                v => $"{v:0.00}", "Quanto gira la visuale con la levetta destra.");
            Switch(page, "Mouse: asse verticale", "Normale", "Invertito", () => Settings.InvertMouseY, on => Settings.InvertMouseY = on,
                "Invertito: spingere in avanti guarda in basso.");
            Switch(page, "Controller: asse verticale", "Normale", "Invertito", () => Settings.InvertPadY, on => Settings.InvertPadY = on,
                "Invertito: spingere in avanti guarda in basso.");
            Switch(page, "Mirare", "Tenendo premuto", "A interruttore", () => Settings.AimToggle, on => Settings.AimToggle = on,
                "A interruttore: un tocco per mirare, un altro per smettere.");
            Switch(page, "Abbassarsi", "Tenendo premuto", "A interruttore", () => Settings.CrouchToggle, on => Settings.CrouchToggle = on,
                "A interruttore: un tocco per abbassarsi, un altro per rialzarsi.");
            Switch(page, "Correre", "Tenendo premuto", "A interruttore", () => Settings.SprintToggle, on => Settings.SprintToggle = on,
                "A interruttore: un tocco per correre, un altro per camminare.");
            Btn(page, "Elenco dei comandi", 240, 268, 360, 42, 18, () =>
            {
                _guidePage = _footerOnPad ? 2 : 1;
                Open(MenuScreen.Guide, MenuScreen.Settings);
            });

            page = SettingsPage(s, 40f);
            Switch(page, "Visuale", "Prima persona", "Terza persona", () => Settings.ThirdPerson, on => Settings.ThirdPerson = on,
                "Da dietro le spalle, o con i propri occhi.");
            Slide(page, "Distanza in terza persona", 1.8f, 4.5f, 0.05f, () => Settings.ThirdDistance, v => Settings.ThirdDistance = v,
                v => $"{v:0.00} m", "Quanto sta indietro la camera.");
            Slide(page, "Altezza in terza persona", -0.2f, 0.6f, 0.02f, () => Settings.ThirdHeight, v => Settings.ThirdHeight = v,
                v => $"{v:+0.00;-0.00;0.00} m", "Quanto sta alta la camera rispetto alle spalle.");
            Slide(page, "Spalla in terza persona", -0.8f, 0.8f, 0.02f, () => Settings.ThirdShoulder, v => Settings.ThirdShoulder = v,
                v => $"{v:+0.00;-0.00;0.00} m", "Lo spostamento laterale della camera dietro la spalla.");
            Choice(page, "Mirino", new[] { "Classico", "Punto", "Nessuno" }, () => Settings.CrosshairStyle, i => Settings.CrosshairStyle = i,
                "Il segno al centro dello schermo.");
            Percent(page, "Movimento della visuale", () => Settings.MotionIntensity, v => Settings.MotionIntensity = v,
                "Il dondolio dei passi e i colpi alla visuale; a 0% anche i menu stanno fermi.");
            Slide(page, "HUD dei compagni", 0.6f, 1.8f, 0.05f, () => Settings.CompanionScale, v => Settings.CompanionScale = v,
                v => $"{Mathf.RoundToInt(v * 100f)}%", "La grandezza delle schede degli altri giocatori a schermo condiviso.");
            Switch(page, "Fotogrammi al secondo", "Nascosti", "Mostrati", () => Settings.ShowFps, on => Settings.ShowFps = on,
                "Il contatore in un angolo dello schermo.");
            Switch(page, "Finestra in secondo piano", "Si continua", "Pausa", () => Settings.PauseOnFocusLoss, on => Settings.PauseOnFocusLoss = on,
                "Mette in pausa quando si passa a un'altra finestra.");

            Btn(s, "Indietro", 280, 604, 340, 44, 22, () => ShowScreen(_returnScreen));
            Btn(s, "Ripristina scheda", 660, 604, 340, 44, 22, ResetActiveSettingsPage);
        }

        // the degrees across this screen for a vertical angle, as the camera holds it
        private string FieldOfView(float vertical)
        {
            Vector2 size = IsInsideTree() ? GetViewportRect().Size : new Vector2(1280f, 720f);
            float aspect = size.Y > 1f ? size.X / size.Y : 16f / 9f;
            float standing = PlayerRig.ViewFieldStanding(vertical, aspect);
            return $"{Mathf.RoundToInt(Mathf.RadToDeg(2f * Mathf.Atan(Mathf.Tan(Mathf.DegToRad(standing) * 0.5f) * aspect)))}°";
        }

        // a settings page and the height of its rows
        private sealed partial class Rows : Control
        {
            public float Step = 42f;
            public int Count;
        }

        private Rows SettingsPage(Control parent, float step = 42f)
        {
            var page = new Rows { Name = $"Page{_settingsPages.Count}", Step = step, MouseFilter = MouseFilterEnum.Ignore, Size = parent.Size };
            parent.AddChild(page);
            _settingsPages.Add(page);
            _settingsFirst.Add(null);
            return page;
        }

        // the name of a row and, around its control, what lights it up and explains it
        private void Row(Rows page, string title, Control control, string hint, float height)
        {
            float y = 248f + page.Count * page.Step;
            var name = Text(page, title, 200, y - 15f, 340, 30, 20, MenuLook.Ink);
            Put(page, control, 550, y - height * 0.5f, control is HSlider ? 380 : 520, height);
            control.FocusEntered += () =>
            {
                name.AddThemeColorOverride("font_color", MenuLook.Brass);
                _hintLabel.Text = hint;
            };
            control.FocusExited += () => name.AddThemeColorOverride("font_color", MenuLook.Ink);
            int index = _settingsPages.IndexOf(page);
            if (page.Count == 0) _settingsFirst[index] = control;
            page.Count++;
        }

        private void Choice(Rows page, string title, string[] options, Func<int> get, Action<int> set, string hint)
        {
            var selector = new MenuSelector().Setup(_k, options, get, i =>
            {
                set(i);
                OnSettingsChanged?.Invoke(Settings);
            });
            selector.AddThemeFontSizeOverride("font_size", Fs(20));
            selector.Changed = () => OnUiClick?.Invoke();
            Hover(selector);
            _settingsRefreshers.Add(selector.Refresh);
            Row(page, title, selector, hint, Mathf.Min(36f, page.Step - 2f));
        }

        private void Switch(Rows page, string title, string off, string on, Func<bool> get, Action<bool> set, string hint)
            => Choice(page, title, new[] { off, on }, () => get() ? 1 : 0, i => set(i == 1), hint);

        private void Percent(Rows page, string title, Func<float> get, Action<float> set, string hint)
            => Slide(page, title, 0f, 1f, 0.05f, get, set, v => $"{Mathf.RoundToInt(v * 100f)}%", hint);

        private void Slide(Rows page, string title, float min, float max, float step, Func<float> get, Action<float> set,
            Func<float, string> format, string hint)
        {
            float y = 248f + page.Count * page.Step;
            var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, FocusMode = FocusModeEnum.All };
            Row(page, title, slider, hint, 30f);
            var value = Text(page, "", 940, y - 15f, 130, 30, 20, MenuLook.Ink, null, HorizontalAlignment.Right);
            slider.ValueChanged += v =>
            {
                if (_syncingSettings) return;
                set((float)v);
                value.Text = format((float)v);
                OnSettingsChanged?.Invoke(Settings);
            };
            Hover(slider);
            _settingsRefreshers.Add(() =>
            {
                float current = get();
                slider.Value = current;
                value.Text = format(current);
            });
        }

        public void RefreshSettingsUi()
        {
            _syncingSettings = true;
            for (int i = 0; i < _settingsRefreshers.Count; i++) _settingsRefreshers[i]?.Invoke();
            _syncingSettings = false;
        }

        private void SelectSettingsPage(int page)
        {
            _settingsPage = Mathf.PosMod(page, Math.Max(1, _settingsPages.Count));
            Mark(_settingsTabs, _settingsPages, _settingsPage);
            _hintLabel.Text = "";
            if (CurrentScreen != MenuScreen.Settings || _settingsPage >= _settingsFirst.Count) return;
            _firstFocus[MenuScreen.Settings] = _settingsFirst[_settingsPage];
            if (!IsInsideTree() || _settingsFirst[_settingsPage] is not { } first || !first.IsVisibleInTree()) return;
            first.ReleaseFocus();          // so that taking it again explains the row even if it already had it
            first.GrabFocus();
        }

        private void ResetActiveSettingsPage()
        {
            var fresh = new MenuSettingsSnapshot();
            MenuSettingsSnapshot s = Settings;
            switch (_settingsPage)
            {
                case 0: s.WindowMode = fresh.WindowMode; s.ResolutionPreset = fresh.ResolutionPreset; s.VSync = fresh.VSync; s.MaxFps = fresh.MaxFps; break;
                case 1:
                    s.Brightness = fresh.Brightness; s.VerticalFov = fresh.VerticalFov; s.ShadowQuality = fresh.ShadowQuality;
                    s.RenderScalePercent = fresh.RenderScalePercent; s.AntiAlias = fresh.AntiAlias; s.SplitLight = fresh.SplitLight;
                    s.GrainAmount = fresh.GrainAmount; s.VignetteAmount = fresh.VignetteAmount; s.BloomAmount = fresh.BloomAmount;
                    break;
                case 2:
                    s.MasterVolume = fresh.MasterVolume; s.EffectsVolume = fresh.EffectsVolume; s.MusicVolume = fresh.MusicVolume;
                    s.AmbienceVolume = fresh.AmbienceVolume; s.MenuMusicVolume = fresh.MenuMusicVolume; s.UiSounds = fresh.UiSounds;
                    break;
                case 3:
                    s.MouseSensitivity = fresh.MouseSensitivity; s.PadSensitivity = fresh.PadSensitivity; s.InvertMouseY = fresh.InvertMouseY;
                    s.InvertPadY = fresh.InvertPadY; s.AimToggle = fresh.AimToggle; s.CrouchToggle = fresh.CrouchToggle; s.SprintToggle = fresh.SprintToggle;
                    break;
                case 4:
                    s.ThirdPerson = fresh.ThirdPerson; s.ThirdDistance = fresh.ThirdDistance; s.ThirdHeight = fresh.ThirdHeight; s.ThirdShoulder = fresh.ThirdShoulder;
                    s.CrosshairStyle = fresh.CrosshairStyle; s.MotionIntensity = fresh.MotionIntensity; s.CompanionScale = fresh.CompanionScale;
                    s.ShowFps = fresh.ShowFps; s.PauseOnFocusLoss = fresh.PauseOnFocusLoss;
                    break;
            }
            RefreshSettingsUi();
            OnSettingsChanged?.Invoke(Settings);
        }

        // -- guide -----------------------------------------------------------------------------------

        private void BuildGuideScreen()
        {
            var s = Screen(MenuScreen.Guide);
            Text(s, Branding.GuideTitle, 90, 80, 620, 66, 43, MenuLook.Ink, MenuLook.Serif);
            Text(s, Branding.GuideKicker, 640, 100, 550, 38, 17, MenuLook.Dim, null, HorizontalAlignment.Right);
            var names = new string[Branding.Guide.Length];
            for (int i = 0; i < names.Length; i++) names[i] = Branding.Guide[i].Title;
            Tabs(s, names, _guideTabs, SelectGuidePage);
            Rule(s, 135, 212, 1010, 1, 0.45f);

            foreach (var chapter in Branding.Guide)
            {
                var page = Full(s, chapter.Title);
                _guidePages.Add(page);
                if (!string.IsNullOrEmpty(chapter.Text))
                    Para(page, chapter.Text, 180, 242, 920, 300, 20, MenuLook.Ink, null, HorizontalAlignment.Center);
                for (int i = 0; i < chapter.Columns.Length; i++) Column(page, 145f + i * 335f, chapter.Columns[i]);
                if (!string.IsNullOrEmpty(chapter.Footnote))
                    Para(page, chapter.Footnote, 145, 550, 990, 48, 15, MenuLook.Dim, MenuLook.Italic);
            }
            var back = Centred(s, "Indietro", 604, 340, 44, 22, () => ShowScreen(_returnScreen));
            _firstFocus[MenuScreen.Guide] = back;
        }

        // "#HEADING", "key|what it does", or an empty line between groups
        private void Column(Control page, float x, string lines)
        {
            float y = 228f;
            foreach (string line in lines.Split('\n'))
            {
                int bar = line.IndexOf('|');
                if (line.StartsWith('#')) Text(page, line[1..], x, y, 320, 22, 16, MenuLook.Brass);
                else if (bar >= 0)
                {
                    Text(page, line[..bar], x, y, 112, 22, 16, MenuLook.Ink);
                    Text(page, line[(bar + 1)..], x + 116, y, 214, 22, 16, MenuLook.Dim);
                }
                y += line.Length == 0 ? 10f : 20f;
            }
        }

        private void SelectGuidePage(int page)
        {
            _guidePage = Mathf.PosMod(page, Math.Max(1, _guidePages.Count));
            Mark(_guideTabs, _guidePages, _guidePage);
        }

        // -- tabs ------------------------------------------------------------------------------------

        private void Tabs(Control parent, string[] names, List<Button> tabs, Action<int> select)
        {
            float left = 640f - (names.Length * 204f - 8f) * 0.5f;
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var tab = Btn(parent, names[i], left + i * 204f, 163, 196, 41, 21, () => select(index));
                var mark = new ColorRect { Name = "Mark", Color = MenuLook.Brass, MouseFilter = MouseFilterEnum.Ignore };
                Put(tab, mark, 10, 35, 176, 3);
                tabs.Add(tab);
            }
        }

        private void Mark(List<Button> tabs, List<Control> pages, int selected)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                bool on = i == selected;
                tabs[i].GetNode<ColorRect>("Mark").Visible = on;
                if (on) MenuLook.MarkChosen(tabs[i], _k);
                else
                {
                    tabs[i].RemoveThemeStyleboxOverride("normal");
                    tabs[i].RemoveThemeColorOverride("font_color");
                }
                if (i < pages.Count) pages[i].Visible = on;
            }
        }

        // the shoulder buttons (or Q and E) turn the pages of the settings and of the guide
        public override void _Input(InputEvent @event)
        {
            if (!Visible) return;
            if (@event is InputEventJoypadButton { Pressed: true } || (@event is InputEventJoypadMotion jm && MathF.Abs(jm.AxisValue) > 0.35f))
            {
                if (!_footerOnPad) { _footerOnPad = true; UpdateFooterText(); }
            }
            else if (@event is InputEventKey { Pressed: true } || @event is InputEventMouseButton { Pressed: true })
            {
                if (_footerOnPad) { _footerOnPad = false; UpdateFooterText(); }
            }
            if (CurrentScreen != MenuScreen.Settings && CurrentScreen != MenuScreen.Guide) return;
            int turn = @event switch
            {
                InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder } => -1,
                InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.RightShoulder } => 1,
                InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Q } => -1,
                InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.E } => 1,
                _ => 0
            };
            if (turn == 0) return;
            if (CurrentScreen == MenuScreen.Settings) SelectSettingsPage(_settingsPage + turn);
            else SelectGuidePage(_guidePage + turn);
            OnUiClick?.Invoke();
            GetViewport().SetInputAsHandled();
        }

        private MenuSelector Selector(Control parent, float x, float y, float w, float h, int size, string[] options, Func<int> get, Action<int> set)
        {
            var selector = new MenuSelector().Setup(_k, options, get, set);
            selector.AddThemeFontSizeOverride("font_size", Fs(size));
            selector.Changed = () => OnUiClick?.Invoke();
            Hover(selector);
            return Put(parent, selector, x, y, w, h);
        }
    }
}
