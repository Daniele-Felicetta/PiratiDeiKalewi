using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;
using GodotKit;
using Production.Saves;
using PryingEyes;
using PryingEyes.Characters;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// M6 Menu, Settings, Roster &amp; Death/Respawn Flow Controller:
    /// - Binds PauseMenuHud (Main Menu, Esc Pause, Character Roster, Co-op Host/Join,
    ///   2-4 Player Split-Screen, 5-Tab Settings, Guide, Leave Warning, Death/Respawn)
    /// - Persists 5-tab settings safely (disabled/in-memory when SaveController.IsTest is true)
    /// - Executes Death/Respawn penalty (half points + last perk lost, return to cathedral steps,
    ///   return strayed bikes to garage bays).
    /// </summary>
    public partial class DesertMenuController : Node
    {
        public const string SettingsFileName = "desert_settings.json";

        public PauseMenuHud MenuHud { get; private set; }
        public DesertSaveController SaveController { get; private set; }
        public DesertCoopController CoopController { get; private set; }
        public DesertSelectHub SelectHub { get; private set; }
        /// <summary>Split screen: whether an event is player 1's (the register on screen is theirs).</summary>
        public Func<InputEvent, bool> IsFirstPlayers { get; set; }
        public IDesertWorldServices WorldServices { get; set; }

        public bool IsPaused => MenuHud != null && MenuHud.Visible && MenuHud.CurrentScreen != MenuScreen.Hidden;
        public Action<bool> OnPauseStateChanged { get; set; }
        public Action OnStartNewExpedition { get; set; }
        public Action OnRestartExpedition { get; set; }
        public Action OnReturnToMainMenu { get; set; }
        /// <summary>(players 2-4, whether player 1 plays on a pad)</summary>
        public Action<int, bool> OnStartSplitScreen { get; set; }
        public Action OnTeleportPlayerToSteps { get; set; }
        /// <summary>Esc closes what lies over the game (the big map) before opening the pause.</summary>
        public Func<bool> CloseOverlay { get; set; }
        /// <summary>Called every frame while the tree is paused (the world keeps streaming behind the menu).</summary>
        public Action OnPausedFrame { get; set; }
        public Action OnReturnStrayedBikesToGarage { get; set; }
        public Func<(string stats, string net)> GetPauseTelemetry { get; set; }
        public Action<MenuSettingsSnapshot> OnApplySettings { get; set; }

        private string _settingsPath = "";

        public void Initialize(
            PauseMenuHud menuHud,
            DesertSaveController saveController,
            DesertCoopController coopController,
            DesertSelectHub selectHub = null,
            bool showMainMenuOnStart = false)
        {
            ProcessMode = ProcessModeEnum.Always;
            MenuHud = menuHud;
            SaveController = saveController;
            CoopController = coopController;
            SelectHub = selectHub;

            if (SaveController != null)
            {
                _settingsPath = SaveController.IsTest
                    ? ""
                    : DesertSaveController.ResolveContainedPath(ProjectSettings.GlobalizePath("user://"), SettingsFileName);
                SaveController.RosterChanged += RefreshRosterUi;
            }

            if (MenuHud == null) return;

            MenuHud.SetLookCatalog(CharacterLooks.Names, CharacterLooks.Blurbs);
            if (PryingEyes.Edition.Pirate)
            {
                MenuHud.SetIslandCatalog(PryingEyes.PirateIslands.Names, PryingEyes.PirateIslands.Blurbs);
                MenuHud.OnCycleIsland = id =>
                {
                    CharacterRecord rec = SaveController?.FindById(id);
                    if (rec != null)
                        SaveController.SetPirateIsland(rec, (PryingEyes.PirateIslands.Of(rec) + 1) % PryingEyes.PirateIslands.Ids.Length);
                };
            }
            LoadSettingsIntoMenu();

            MenuHud.OnResume = () => SetPaused(false);
            MenuHud.OnNewExpedition = () =>
            {
                SetPaused(false);
                OnStartNewExpedition?.Invoke();
            };
            MenuHud.OnRestartExpedition = () =>
            {
                SetPaused(false);
                OnRestartExpedition?.Invoke();
            };
            MenuHud.OnReturnToMainMenu = () =>
            {
                SaveController?.SaveNow();
                OnReturnToMainMenu?.Invoke();
            };

            MenuHud.OnSelectCharacter = id =>
            {
                CharacterRecord rec = SaveController?.FindById(id);
                if (rec != null) SaveController.SetLocalCharacter(rec);
            };
            MenuHud.OnCreateCharacter = (rawName, lookIdx) =>
            {
                if (SaveController == null) return "SaveController non pronto";
                string look = CharacterLooks.Ids[Math.Clamp(lookIdx, 0, CharacterLooks.Ids.Length - 1)];
                CharacterRecord created = SaveController.CreateCharacter(rawName, look, out NameProblem problem,
                    PryingEyes.Edition.Pirate ? MenuHud.CreateIslandIndex : -1);
                if (created != null)
                {
                    SaveController.SetLocalCharacter(created);          // whoever is made is who plays, as in Unity
                    return "";
                }
                return problem switch
                {
                    NameProblem.Empty => "Inserisci un nome.",
                    NameProblem.TooLong => $"Massimo {CharacterNames.MaxLength} caratteri.",
                    NameProblem.NoLetters => "Usa almeno una lettera o cifra.",
                    NameProblem.Taken => "Questo nome è già usato.",
                    _ => "Nome non valido."
                };
            };
            MenuHud.OnDeleteCharacter = id =>
            {
                CharacterRecord rec = SaveController?.FindById(id);
                if (rec != null) SaveController.DeleteCharacter(rec);
            };

            MenuHud.OnHostWithOptions = (port, bindIp, allowLan) =>
            {
                if (CoopController == null) return;
                Error err = CoopController.StartHost(port, 3, bindIp, allowLan);
                MenuHud.SetCoopStatus(CoopController.Session?.Status ?? err.ToString());
                if (err == Error.Ok)
                {
                    SetPaused(false);
                    OnStartNewExpedition?.Invoke();
                }
            };
            MenuHud.OnJoinWithOptions = (addr, port) =>
            {
                if (CoopController == null) return;
                Error err = CoopController.JoinHost(addr, port);
                MenuHud.SetCoopStatus(CoopController.Session?.Status ?? err.ToString());
            };
            MenuHud.OnStartSplitScreen = (count, p1Pad) =>
            {
                SetPaused(false);
                OnStartSplitScreen?.Invoke(count, p1Pad);
            };

            MenuHud.OnSettingsChanged = s =>
            {
                ApplySettingsToRuntime(s);
                SaveSettingsFromMenu(s);
            };

            MenuHud.OnRespawnAtSteps = ExecuteRespawnAtSteps;
            MenuHud.OnQuit = () =>
            {
                SaveController?.Flush();
                GetTree().Quit();
            };

            if (SelectHub != null)
            {
                // the register's camera tab edits the same settings as the menu
                SelectHub.OnCameraSettingsChanged = c =>
                {
                    MenuSettingsSnapshot s = MenuHud.Settings;
                    s.VerticalFov = c.VerticalFov;
                    s.ThirdPerson = c.ThirdPerson;
                    s.ThirdDistance = c.ThirdDistance;
                    s.ThirdHeight = c.ThirdHeight;
                    s.ThirdShoulder = c.ThirdShoulder;
                    s.MotionIntensity = c.MotionIntensity;
                    s.MouseSensitivity = c.MouseSensitivity;
                    s.PadSensitivity = c.PadSensitivity;
                    s.InvertMouseY = c.InvertMouseY;
                    s.InvertPadY = c.InvertPadY;
                    MenuHud.RefreshSettingsUi();
                    OnApplySettings?.Invoke(s);
                    SaveSettingsFromMenu(s);
                };
            }

            RefreshRosterUi();
            MenuHud.RefreshSettingsUi();
            ApplySettingsToRuntime(MenuHud.Settings);
            if (showMainMenuOnStart)
                MenuHud.ShowScreen(MenuScreen.Main);
        }

        public override void _Process(double delta)
        {
            if (GetTree().Paused) OnPausedFrame?.Invoke();
        }

        public override void _Notification(int what)
        {
            if (what == NotificationApplicationFocusOut && MenuHud != null && MenuHud.Settings.PauseOnFocusLoss &&
                !IsPaused && !(SaveController?.IsTest ?? false))
                SetPaused(true);
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (MenuHud == null) return;
            bool escape = @event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape;
            // on a pad, Start is the pause and B only closes (or goes back a screen)
            var pad = @event is InputEventJoypadButton j && j.Pressed ? j.ButtonIndex : JoyButton.Invalid;
            bool hubOpen = SelectHub != null && SelectHub.IsOpen && (IsFirstPlayers?.Invoke(@event) ?? true);
            if (!escape && pad != JoyButton.Start && pad != JoyButton.B)
                return;

            if (hubOpen)
            {
                CloseSelectHub();
                GetViewport().SetInputAsHandled();
                return;
            }

            // inside Settings and the other sub-screens it goes back there, not into the world
            if (MenuHud.Back())
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            // B only closes: in the world it crouches
            if (pad == JoyButton.B && MenuHud.CurrentScreen != MenuScreen.Pause)
                return;

            if (MenuHud.CurrentScreen == MenuScreen.Main || MenuHud.CurrentScreen == MenuScreen.Death)
                return;

            if (escape && !IsPaused && CloseOverlay != null && CloseOverlay())
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            SetPaused(!IsPaused);
            GetViewport().SetInputAsHandled();
        }

        private void CloseSelectHub()
        {
            SelectHub.SetOpen(false);
            OnPauseStateChanged?.Invoke(IsPaused);
        }

        public void SetPaused(bool paused)
        {
            if (MenuHud == null) return;
            if (paused)
            {
                var tel = GetPauseTelemetry != null ? GetPauseTelemetry() : ("Spedizione nel Deserto", CoopController?.Session?.Status ?? "Offline");
                MenuHud.SetPauseStats(tel.Item1, tel.Item2);
                MenuHud.ShowScreen(MenuScreen.Pause);
            }
            else
            {
                MenuHud.ShowScreen(MenuScreen.Hidden);
            }
            OnPauseStateChanged?.Invoke(paused);
        }

        /// <summary>Triggers Death/Respawn flow: half points lost + last perk lost, shows Death overlay.</summary>
        public void ExecuteRespawnAtSteps()
        {
            OnReturnStrayedBikesToGarage?.Invoke();
            OnTeleportPlayerToSteps?.Invoke();
            SetPaused(false);
        }

        // the character's own diary, as Unity writes it
        private static string DiaryOf(CharacterRecord c)
        {
            string[] months = { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
            var s = c.stats;
            string born = System.DateTime.TryParse(c.createdAt, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out var d)
                ? $"\nCreato {(d.Day is 8 or 11 ? "l'" : "il ")}{(d.Day == 1 ? "1°" : d.Day.ToString())} {months[d.Month - 1]} {d.Year}" : "";
            long minutes = s.playSeconds / 60;
            string played = minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
            long next = Leveling.ToNext(c.xp);
            return $"{c.xp:N0} xp{(next > 0 ? $"  ·  ne mancano {next:N0}" : "")}\n\nUccisioni {s.kills}  ·  alla testa {s.headshots}\n"
                + $"Partite {s.games}  ·  in rete {s.coopGames}  ·  schermo condiviso {s.splitGames}\nTempo di gioco {played}{born}";
        }

        private void RefreshRosterUi()
        {
            if (MenuHud == null || SaveController == null) return;

            var list = new List<MenuCharacterSummary>(SaveController.Characters.Count);
            CharacterRecord local = SaveController.LocalCharacter;
            for (int i = 0; i < SaveController.Characters.Count; i++)
            {
                CharacterRecord c = SaveController.Characters[i];
                list.Add(new MenuCharacterSummary
                {
                    Id = c.id,
                    Name = c.name,
                    Level = c.Level,
                    LevelProgress = Leveling.Progress(c.xp),
                    LookName = c.LookName,
                    Details = DiaryOf(c) + (PryingEyes.Edition.Pirate ? $"\n{PryingEyes.PirateIslands.Names[PryingEyes.PirateIslands.Of(c)]}" : ""),
                    IsLocal = c == local
                });
            }

            MenuHud.SetCharacterRoster(list, SaveController.Problems);
            if (local != null)
            {
                MenuHud.SetSurvivorName($"{local.name} (Liv. {local.Level})");
                // no suspended expedition in the desert: it is born anew each time (as in Unity)
                MenuHud.SetMainMenuState(false, $"{local.name} · liv. {local.Level}");
            }
        }

        private void ApplySettingsToRuntime(MenuSettingsSnapshot s)
        {
            SelectHub?.CameraSettings.CopyFrom(s);
            OnApplySettings?.Invoke(s);
        }

        private void LoadSettingsIntoMenu()
        {
            if (MenuHud == null) return;
            if (string.IsNullOrEmpty(_settingsPath) || !File.Exists(_settingsPath))
            {
                if (DesertBootstrap.IsLowRamMachine())
                {
                    MenuHud.Settings.ShadowQuality = 1;
                    MenuHud.Settings.AntiAlias = 2;   // SMAA instead of MSAA 4x on 8 GB laptops
                }
                return;
            }
            try
            {
                string raw = File.ReadAllText(_settingsPath, Encoding.UTF8);
                JsonItem doc = JsonItem.Parse(raw);
                if (doc == null || !doc.IsObject) return;
                MenuSettingsSnapshot s = MenuHud.Settings;
                s.WindowMode = doc.Int("windowMode", s.WindowMode);
                s.VSync = doc.Bool("vsync", s.VSync);
                s.Brightness = (float)doc.Num("brightness", s.Brightness);
                s.VerticalFov = Mathf.Clamp((float)doc.Num("fov", s.VerticalFov), 45f, 75f);
                s.ShadowQuality = doc.Int("shadows", s.ShadowQuality);
                s.RenderScalePercent = Math.Clamp(doc.Int("renderScale", s.RenderScalePercent), 50, 100);
                s.AntiAlias = Math.Clamp(doc.Int("antiAlias", s.AntiAlias), 0, 3);
                // SMAA was the best the edges had before MSAA came (version 3): keep the best
                if (doc.Int("version", 1) < 3 && s.AntiAlias == 2) s.AntiAlias = 3;
                s.SplitLight = doc.Bool("splitLight", s.SplitLight);
                s.CrouchToggle = doc.Bool("crouchToggle", s.CrouchToggle);
                if (doc.Int("version", 1) >= 2)   // older files held different grain/vignette/bloom meanings
                {
                    s.GrainAmount = (float)doc.Num("grain", s.GrainAmount);
                    s.VignetteAmount = (float)doc.Num("vignette", s.VignetteAmount);
                    s.BloomAmount = (float)doc.Num("bloom", s.BloomAmount);
                }
                s.MasterVolume = (float)doc.Num("master", s.MasterVolume);
                s.EffectsVolume = (float)doc.Num("effects", s.EffectsVolume);
                s.MusicVolume = (float)doc.Num("music", s.MusicVolume);
                s.AmbienceVolume = (float)doc.Num("ambience", s.AmbienceVolume);
                s.MenuMusicVolume = (float)doc.Num("menuMusic", s.MenuMusicVolume);
                s.CompanionScale = Mathf.Clamp((float)doc.Num("companionScale", s.CompanionScale), 0.6f, 1.8f);
                s.UiSounds = doc.Bool("uiSounds", s.UiSounds);
                s.MouseSensitivity = Mathf.Clamp((float)doc.Num("mouseSens", s.MouseSensitivity), 0.25f, 3f);
                s.PadSensitivity = Mathf.Clamp((float)doc.Num("padSens", s.PadSensitivity), 0.25f, 3f);
                s.InvertMouseY = doc.Bool("invertMouseY", s.InvertMouseY);
                s.InvertPadY = doc.Bool("invertPadY", s.InvertPadY);
                s.AimToggle = doc.Bool("aimToggle", s.AimToggle);
                s.SprintToggle = doc.Bool("sprintToggle", s.SprintToggle);
                s.ThirdPerson = doc.Bool("thirdPerson", s.ThirdPerson);
                s.ThirdDistance = Mathf.Clamp((float)doc.Num("thirdDist", s.ThirdDistance), 1.8f, 4.5f);
                s.ThirdHeight = Mathf.Clamp((float)doc.Num("thirdHeight", s.ThirdHeight), -0.35f, 0.9f);
                s.ThirdShoulder = Mathf.Clamp((float)doc.Num("thirdShoulder", s.ThirdShoulder), -0.9f, 0.9f);
                s.CrosshairStyle = Math.Clamp(doc.Int("crosshair", s.CrosshairStyle), 0, 2);
                s.MotionIntensity = Mathf.Clamp((float)doc.Num("motion", s.MotionIntensity), 0f, 1f);
                s.ShowFps = doc.Bool("showFps", s.ShowFps);
                s.PauseOnFocusLoss = doc.Bool("pauseFocus", s.PauseOnFocusLoss);
                MenuHud.RefreshSettingsUi();
                ApplySettingsToRuntime(s);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[DesertMenuController] Could not load settings: {ex.Message}");
            }
        }

        private void SaveSettingsFromMenu(MenuSettingsSnapshot s)
        {
            if (s == null || string.IsNullOrEmpty(_settingsPath) || (SaveController != null && SaveController.IsTest))
                return;

            try
            {
                JsonItem doc = JsonItem.Object()
                    .Set("version", 3)
                    .Set("windowMode", s.WindowMode)
                    .Set("vsync", s.VSync)
                    .Set("brightness", s.Brightness)
                    .Set("fov", s.VerticalFov)
                    .Set("shadows", s.ShadowQuality)
                    .Set("renderScale", s.RenderScalePercent)
                    .Set("antiAlias", s.AntiAlias)
                    .Set("splitLight", s.SplitLight)
                    .Set("crouchToggle", s.CrouchToggle)
                    .Set("grain", s.GrainAmount)
                    .Set("vignette", s.VignetteAmount)
                    .Set("bloom", s.BloomAmount)
                    .Set("master", s.MasterVolume)
                    .Set("effects", s.EffectsVolume)
                    .Set("music", s.MusicVolume)
                    .Set("ambience", s.AmbienceVolume)
                    .Set("menuMusic", s.MenuMusicVolume)
                    .Set("companionScale", s.CompanionScale)
                    .Set("uiSounds", s.UiSounds)
                    .Set("mouseSens", s.MouseSensitivity)
                    .Set("padSens", s.PadSensitivity)
                    .Set("invertMouseY", s.InvertMouseY)
                    .Set("invertPadY", s.InvertPadY)
                    .Set("aimToggle", s.AimToggle)
                    .Set("sprintToggle", s.SprintToggle)
                    .Set("thirdPerson", s.ThirdPerson)
                    .Set("thirdDist", s.ThirdDistance)
                    .Set("thirdHeight", s.ThirdHeight)
                    .Set("thirdShoulder", s.ThirdShoulder)
                    .Set("crosshair", s.CrosshairStyle)
                    .Set("motion", s.MotionIntensity)
                    .Set("showFps", s.ShowFps)
                    .Set("pauseFocus", s.PauseOnFocusLoss);

                File.WriteAllText(_settingsPath, doc.ToJson(true), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[DesertMenuController] Could not save settings: {ex.Message}");
            }
        }
    }
}
