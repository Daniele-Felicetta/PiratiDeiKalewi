using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;
using Production.Saves;
using PryingEyes;
using PryingEyes.Characters;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    public sealed class DesertCathedralData
    {
        public int Versione { get; set; } = 1;
        public Dictionary<string, int> Banca { get; } = new(StringComparer.Ordinal);
        public List<string> Opere { get; } = new();
        public Dictionary<string, int> Scorte { get; } = new(StringComparer.Ordinal);
        public int BossVinti { get; set; }
        public int SpoglieRamo { get; set; } = -1;
        public Dictionary<string, int> Spoglie { get; } = new(StringComparer.Ordinal);
        public string Benedizione { get; set; } = "";
        public List<string> Ceri { get; } = new();
        public int Giro { get; set; }                       // the market's round
        public Dictionary<string, int> Tempre { get; } = new(StringComparer.Ordinal);
        public string Progetto { get; set; } = "";          // the followed work
        public int Spedizioni { get; set; }
        public int Estrazioni { get; set; }
        public int Morti { get; set; }
        public int BossUccisi { get; set; }
        public int LivelliScesi { get; set; }
        public int RamoMassimo { get; set; }

        public JsonItem ToJson()
        {
            var root = JsonItem.Object()
                .Set("versione", Versione)
                .Set("banca", AmountsToJson(Banca))
                .Set("opere", NamesToJson(Opere))
                .Set("scorte", AmountsToJson(Scorte, keepZeros: true))   // sold out stays sold out
                .Set("giro", Math.Max(0, Giro))
                .Set("tempre", AmountsToJson(Tempre))
                .Set("progetto", Progetto ?? "")
                .Set("bossVinti", Math.Max(0, BossVinti))
                .Set("spoglieRamo", Math.Max(-1, SpoglieRamo))
                .Set("spoglie", AmountsToJson(Spoglie))
                .Set("benedizione", Benedizione ?? "")
                .Set("ceri", NamesToJson(Ceri))
                .Set("spedizioni", Math.Max(0, Spedizioni))
                .Set("estrazioni", Math.Max(0, Estrazioni))
                .Set("morti", Math.Max(0, Morti))
                .Set("bossUccisi", Math.Max(0, BossUccisi))
                .Set("livelliScesi", Math.Max(0, LivelliScesi))
                .Set("ramoMassimo", Math.Max(0, RamoMassimo));
            return root;
        }

        public static DesertCathedralData FromJson(JsonItem doc)
        {
            var d = new DesertCathedralData();
            if (doc == null || !doc.IsObject) return d;

            d.Versione = Math.Max(1, doc.Int("versione", 1));
            ReadAmounts(doc.Get("banca"), d.Banca);
            ReadNames(doc.Get("opere"), d.Opere);
            ReadAmounts(doc.Get("scorte"), d.Scorte, keepZeros: true);
            d.Giro = Math.Max(0, doc.Int("giro"));
            ReadAmounts(doc.Get("tempre"), d.Tempre);
            d.Progetto = doc.Str("progetto");
            d.BossVinti = Math.Max(0, doc.Int("bossVinti"));
            d.SpoglieRamo = Math.Max(-1, doc.Int("spoglieRamo", -1));
            ReadAmounts(doc.Get("spoglie"), d.Spoglie);
            d.Benedizione = doc.Str("benedizione");
            ReadNames(doc.Get("ceri"), d.Ceri);
            d.Spedizioni = Math.Max(0, doc.Int("spedizioni"));
            d.Estrazioni = Math.Max(0, doc.Int("estrazioni"));
            d.Morti = Math.Max(0, doc.Int("morti"));
            d.BossUccisi = Math.Max(0, doc.Int("bossUccisi"));
            d.LivelliScesi = Math.Max(0, doc.Int("livelliScesi"));
            d.RamoMassimo = Math.Max(0, doc.Int("ramoMassimo"));
            return d;
        }

        private static JsonItem AmountsToJson(Dictionary<string, int> dict, bool keepZeros = false)
        {
            var arr = JsonItem.Array();
            foreach (var kv in dict)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value < (keepZeros ? 0 : 1)) continue;
                arr.Add(JsonItem.Object().Set("id", kv.Key.Trim()).Set("n", kv.Value));
            }
            return arr;
        }

        private static JsonItem NamesToJson(List<string> list)
        {
            var arr = JsonItem.Array();
            for (int i = 0; i < list.Count; i++)
            {
                string s = (list[i] ?? "").Trim();
                if (s.Length > 0) arr.Add(s);
            }
            return arr;
        }

        private static void ReadAmounts(JsonItem arr, Dictionary<string, int> into, bool keepZeros = false)
        {
            into.Clear();
            if (arr == null || !arr.IsArray) return;
            foreach (JsonItem item in arr.Items)
            {
                if (item == null || !item.IsObject) continue;
                string id = item.Str("id").Trim();
                int n = item.Int("n");
                if (id.Length > 0 && n >= (keepZeros ? 0 : 1)) into[id] = n;
            }
        }

        private static void ReadNames(JsonItem arr, List<string> into)
        {
            into.Clear();
            if (arr == null || !arr.IsArray) return;
            foreach (JsonItem item in arr.Items)
            {
                if (item != null && item.IsString)
                {
                    string s = item.AsString().Trim();
                    if (s.Length > 0 && !into.Contains(s)) into.Add(s);
                }
            }
        }
    }

    public enum DesertGarageBuyResult
    {
        Bought = 0,
        AlreadyOwned = 1,
        NotEnoughPoints = 2,
        InvalidVehicle = 3,
        SaveFailed = 4
    }

    /// <summary>
    /// M6 Save & Roster Persistence Controller:
    /// - Wraps Production.Saves.SaveStore (atomic .tmp -> .bak, quarantine, backup-before-upgrade)
    /// - Persists CharacterRecord + full Fabbrica.Dati-compatible cathedral tree via JsonItem + CathedralJson.Overlay/Tidy
    /// - Persists DesertGarage owned bikes under CharacterRecord.extras["desertGarage"]
    /// - Surfaces LoadStatus.TooNew read-only warnings in Problems and never overwrites TooNew files
    /// - Enforces Roster.IsTest = true (characters-prova/) for --desertshots / -autotest / --headless / tests
    /// - Enforces strict path containment (rejecting .., rooted paths, and non-SaveStore IDs)
    /// </summary>
    public partial class DesertSaveController : Node
    {
        public const string GarageExtrasKey = "desertGarage";
        public const string MagicExtrasKey = "magic";
        public const string LastCharacterFile = "last_character.txt";
        public const float AutosaveIntervalSeconds = 2.0f;

        private SaveStore _characterStore;
        private SaveStore _runStore;
        private readonly List<CharacterRecord> _characters = new();
        private readonly List<string> _problems = new();
        private readonly HashSet<string> _tooNewIds = new(StringComparer.Ordinal);
        private readonly HashSet<string> _dirtyIds = new(StringComparer.Ordinal);
        private readonly Dictionary<int, List<string>> _garageOwnedBySeat = new();

        private string _rootBaseDir = "";
        private string _activeFolder = "";
        private float _autosaveTimer = 0f;
        private bool _loaded = false;

        public bool IsTest { get; private set; }
        public string SaveFolder => _activeFolder;
        public IReadOnlyList<CharacterRecord> Characters => _characters;
        public IReadOnlyList<string> Problems => _problems;
        public CharacterRecord LocalCharacter { get; private set; }
        public DesertCathedralData LocalCathedral { get; private set; } = new();

        public event Action RosterChanged;
        public event Action<int, DesertBikeEntry> GarageVehicleBought;

        public static bool DetectAutomatedTestArgs()
        {
            string[] args = OS.GetCmdlineArgs();
            string[] procArgs = System.Environment.GetCommandLineArgs();
            return HasTestFlag(args) || HasTestFlag(procArgs) || DisplayServer.GetName() == "headless";
        }

        private static bool HasTestFlag(string[] args)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--desertshots" || a == "-autotest" || a == "--headless" || a == "-guntest" || a == "-uitest")
                    return true;
            }
            return false;
        }

        public void Initialize(string customBaseDir = null, bool? forceTestMode = null)
        {
            IsTest = forceTestMode ?? DetectAutomatedTestArgs();
            string defaultBase = ProjectSettings.GlobalizePath("user://");
            string rawBase = string.IsNullOrWhiteSpace(customBaseDir) ? defaultBase : customBaseDir;
            _rootBaseDir = Path.GetFullPath(rawBase);

            string folderName = IsTest ? "characters-prova" : "characters";
            _activeFolder = ResolveContainedPath(_rootBaseDir, folderName);
            Directory.CreateDirectory(_activeFolder);

            _characterStore = new SaveStore(_activeFolder, CharacterSchema.Format)
            {
                Log = msg => GD.Print($"[DesertSaveController] {msg}")
            };

            string runsFolder = ResolveContainedPath(_activeFolder, "runs");
            _runStore = new SaveStore(runsFolder, RunSchema.Format)
            {
                Log = msg => GD.Print($"[DesertSaveController] runs: {msg}")
            };

            LoadAll(force: true);
        }

        public override void _Ready()
        {
            if (!_loaded) Initialize();
        }

        public override void _Process(double delta)
        {
            if (!_loaded) return;
            _autosaveTimer += (float)delta;
            if (_autosaveTimer >= AutosaveIntervalSeconds)
            {
                _autosaveTimer = 0f;
                Flush();
            }
        }

        public override void _Notification(int what)
        {
            if (what == NotificationApplicationPaused ||
                what == NotificationApplicationFocusOut ||
                what == NotificationWMCloseRequest)
            {
                Flush();
            }
        }

        public override void _ExitTree()
        {
            Flush();
        }

        /// <summary>Canonicalizes candidate path and verifies strict containment inside baseRoot.</summary>
        public static string ResolveContainedPath(string baseRoot, string relativeChild)
        {
            if (string.IsNullOrWhiteSpace(baseRoot))
                throw new ArgumentException("Base root must not be empty.", nameof(baseRoot));
            if (string.IsNullOrWhiteSpace(relativeChild))
                throw new ArgumentException("Relative child path must not be empty.", nameof(relativeChild));
            if (Path.IsPathRooted(relativeChild))
                throw new ArgumentException($"PATH_TRAVERSAL_REJECTED: rooted path not allowed ({relativeChild})");
            if (relativeChild.Contains("..", StringComparison.Ordinal))
                throw new ArgumentException($"PATH_TRAVERSAL_REJECTED: parent traversal not allowed ({relativeChild})");

            string fullRoot = Path.GetFullPath(baseRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string combined = Path.GetFullPath(Path.Combine(fullRoot, relativeChild));
            string rootPrefix = fullRoot + Path.DirectorySeparatorChar;
            if (!combined.Equals(fullRoot, StringComparison.OrdinalIgnoreCase) &&
                !combined.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"PATH_TRAVERSAL_REJECTED: {combined} escapes {fullRoot}");
            }
            return combined;
        }

        public static string ValidateAndResolveCharacterPath(string folder, string characterId)
        {
            if (!SaveStore.ValidId(characterId))
                throw new ArgumentException($"SAVES_BAD_ID: invalid character id '{characterId}'");
            return ResolveContainedPath(folder, characterId + ".json");
        }

        public void LoadAll(bool force = false)
        {
            if (_loaded && !force) return;
            if (_characterStore == null) Initialize();

            _loaded = true;
            _characters.Clear();
            _problems.Clear();
            _tooNewIds.Clear();
            _garageOwnedBySeat.Clear();

            try
            {
                foreach (StoreLoad item in _characterStore.LoadAll())
                {
                    if (item.Loadable)
                    {
                        CharacterRecord rec = CharacterRecord.FromJson(item.Document);
                        rec.id = item.Id;
                        _characters.Add(rec);
                        continue;
                    }

                    if (item.Result != null && item.Result.Status == LoadStatus.TooNew)
                    {
                        _tooNewIds.Add(item.Id);
                        string msg = $"{item.Id}: è di una versione più nuova del gioco (sola lettura, non lo tocco)";
                        _problems.Add(msg);
                        GD.PushWarning($"[DesertSaveController] {msg}");
                    }
                    else
                    {
                        string msg = $"{item.Id}: {(item.Result != null ? item.Result.ToString() : "illeggibile")}";
                        _problems.Add(msg);
                        GD.PushWarning($"[DesertSaveController] {msg}");
                    }
                }
            }
            catch (Exception ex)
            {
                _problems.Add($"Cartella salvataggi illeggibile: {ex.Message}");
                GD.PushWarning($"[DesertSaveController] {ex.Message}");
            }

            _characters.Sort((a, b) => string.CompareOrdinal(a.createdAt + a.id, b.createdAt + b.id));
            ChooseLocalCharacter();
            SyncLocalCathedralAndGarage();
            RosterChanged?.Invoke();
        }

        private void ChooseLocalCharacter()
        {
            if (IsTest)
            {
                LocalCharacter = EnsureTestCharacter();
                return;
            }

            string lastId = "";
            try
            {
                string lastPath = ResolveContainedPath(_activeFolder, LastCharacterFile);
                if (File.Exists(lastPath)) lastId = File.ReadAllText(lastPath, Encoding.UTF8).Trim();
            }
            catch { /* non-fatal */ }

            LocalCharacter = null;
            for (int i = 0; i < _characters.Count; i++)
            {
                if (_characters[i].id == lastId) { LocalCharacter = _characters[i]; break; }
            }
            if (LocalCharacter == null)
            {
                for (int i = 0; i < _characters.Count; i++)
                {
                    if (LocalCharacter == null || string.CompareOrdinal(_characters[i].savedAt, LocalCharacter.savedAt) > 0)
                        LocalCharacter = _characters[i];
                }
            }
            if (LocalCharacter == null)
            {
                LocalCharacter = CreateCharacter(CharacterLooks.Names[0], CharacterLooks.Ids[0], out _);
            }
        }

        private CharacterRecord EnsureTestCharacter()
        {
            const string testId = "prova";
            for (int i = 0; i < _characters.Count; i++)
            {
                if (_characters[i].id == testId) return _characters[i];
            }
            var rec = CharacterRecord.Create(testId, "Prova", CharacterLooks.Fallback, NowIso(), "godot-0.10");
            rec.origin = CharacterOrigin.Test;
            WriteRecord(rec);
            _characters.Add(rec);
            return rec;
        }

        public void SetLocalCharacter(CharacterRecord rec)
        {
            if (rec == null || !_characters.Contains(rec)) return;
            LocalCharacter = rec;
            if (!IsTest)
            {
                try
                {
                    string lastPath = ResolveContainedPath(_activeFolder, LastCharacterFile);
                    File.WriteAllText(lastPath, rec.id, new UTF8Encoding(false));
                }
                catch { /* ignore */ }
            }
            SyncLocalCathedralAndGarage();
            RosterChanged?.Invoke();
        }

        /// <summary>The island of Pirati dei Kalewi the character sails (PirateIslands).</summary>
        public void SetPirateIsland(CharacterRecord rec, int island)
        {
            if (rec == null || !_characters.Contains(rec) || _tooNewIds.Contains(rec.id)) return;
            PirateIslands.Choose(rec, island);
            if (WriteRecord(rec)) RosterChanged?.Invoke();
        }

        public CharacterRecord CreateCharacter(string rawName, string look, out NameProblem problem, int pirateIsland = -1)
        {
            if (!_loaded) LoadAll();
            var taken = new List<string>(_characters.Count);
            for (int i = 0; i < _characters.Count; i++) taken.Add(_characters[i].name);

            problem = CharacterNames.Check(rawName, taken, out string clean);
            if (problem != NameProblem.None) return null;

            string id;
            do
            {
                id = CharacterSchema.NewId();
            }
            while (_characterStore.Exists(id) || _tooNewIds.Contains(id));

            var rec = CharacterRecord.Create(id, clean, look, NowIso(), "godot-0.10");
            if (pirateIsland >= 0) PirateIslands.Choose(rec, pirateIsland);
            if (IsTest) rec.origin = CharacterOrigin.Test;
            if (!WriteRecord(rec)) return null;

            _characters.Add(rec);
            if (LocalCharacter == null) LocalCharacter = rec;
            SyncLocalCathedralAndGarage();
            RosterChanged?.Invoke();
            return rec;
        }

        public bool DeleteCharacter(CharacterRecord rec)
        {
            if (rec == null || !_characters.Contains(rec)) return false;
            if (_tooNewIds.Contains(rec.id)) return false;

            _dirtyIds.Remove(rec.id);
            ClearSuspendedRun(rec.id);
            try
            {
                if (!_characterStore.Delete(rec.id)) return false;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[DesertSaveController] Delete failed for {rec.id}: {ex.Message}");
                return false;
            }

            _characters.Remove(rec);
            if (LocalCharacter == rec) ChooseLocalCharacter();
            SyncLocalCathedralAndGarage();
            RosterChanged?.Invoke();
            return true;
        }

        public void MarkDirty(CharacterRecord rec = null)
        {
            CharacterRecord target = rec ?? LocalCharacter;
            if (target == null || _tooNewIds.Contains(target.id)) return;
            _dirtyIds.Add(target.id);
        }

        public bool SaveNow(CharacterRecord rec = null)
        {
            CharacterRecord target = rec ?? LocalCharacter;
            if (target == null || _tooNewIds.Contains(target.id)) return false;

            if (target == LocalCharacter) WriteCathedralIntoRecord(target, LocalCathedral);
            bool ok = WriteRecord(target);
            if (ok) _dirtyIds.Remove(target.id);
            else _dirtyIds.Add(target.id);
            return ok;
        }

        public void Flush()
        {
            if (_dirtyIds.Count == 0) return;
            var snapshot = new List<string>(_dirtyIds);
            for (int i = 0; i < snapshot.Count; i++)
            {
                string id = snapshot[i];
                CharacterRecord rec = FindById(id);
                if (rec == null)
                {
                    _dirtyIds.Remove(id);
                    continue;
                }
                if (rec == LocalCharacter) WriteCathedralIntoRecord(rec, LocalCathedral);
                if (WriteRecord(rec)) _dirtyIds.Remove(id);
            }
        }

        public CharacterRecord FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _characters.Count; i++)
                if (_characters[i].id == id) return _characters[i];
            return null;
        }

        public void WriteCathedralIntoRecord(CharacterRecord rec, DesertCathedralData data)
        {
            if (rec == null || data == null) return;
            if (rec.cathedral == null || !rec.cathedral.IsObject) rec.cathedral = JsonItem.Object();
            CathedralJson.Overlay(rec.cathedral, data.ToJson());
            CathedralJson.Tidy(rec.cathedral);
        }

        public void SaveMagicState(CharacterRecord rec, MagicState magic)
        {
            if (rec == null || magic == null) return;
            if (rec.extras == null || !rec.extras.IsObject) rec.extras = JsonItem.Object();
            rec.extras.Set(MagicExtrasKey, magic.Capture());
            MarkDirty(rec);
        }

        public void RestoreMagicState(CharacterRecord rec, MagicState magic)
        {
            if (rec == null || magic == null || rec.extras == null) return;
            JsonItem saved = rec.extras.Get(MagicExtrasKey);
            if (saved != null && saved.IsObject) magic.RestoreFrom(saved);
        }

        // ------------------------------------------------------------ DesertGarage persistence
        public IReadOnlyList<string> GetOwnedVehicleIds(int seat = 0, CharacterRecord seatRecord = null)
        {
            if (!_garageOwnedBySeat.TryGetValue(seat, out List<string> owned))
            {
                owned = LoadGarageFromRecord(seatRecord ?? LocalCharacter);
                _garageOwnedBySeat[seat] = owned;
            }
            return owned;
        }

        public bool OwnsVehicle(int seat, string vehicleId, CharacterRecord seatRecord = null)
        {
            if (string.IsNullOrEmpty(vehicleId)) return false;
            if (string.Equals(vehicleId, DesertCatalog.StarterBikeId, StringComparison.Ordinal)) return true;
            IReadOnlyList<string> owned = GetOwnedVehicleIds(seat, seatRecord);
            for (int i = 0; i < owned.Count; i++)
                if (string.Equals(owned[i], vehicleId, StringComparison.Ordinal)) return true;
            return false;
        }

        public DesertGarageBuyResult TryBuyVehicle(
            int seat,
            string vehicleId,
            int availablePoints,
            out int missingPoints,
            out int costPoints,
            CharacterRecord seatRecord = null)
        {
            missingPoints = 0;
            costPoints = 0;
            DesertBikeEntry entry = null;
            foreach (DesertBikeEntry b in DesertCatalog.BikesCatalog)
            {
                if (string.Equals(b.Id, vehicleId, StringComparison.Ordinal)) { entry = b; break; }
            }
            if (entry == null) return DesertGarageBuyResult.InvalidVehicle;
            if (OwnsVehicle(seat, entry.Id, seatRecord)) return DesertGarageBuyResult.AlreadyOwned;

            costPoints = entry.Price;
            if (availablePoints < entry.Price)
            {
                missingPoints = entry.Price - availablePoints;
                return DesertGarageBuyResult.NotEnoughPoints;
            }

            if (!GrantVehicle(seat, entry.Id, seatRecord)) return DesertGarageBuyResult.SaveFailed;
            GarageVehicleBought?.Invoke(seat, entry);
            return DesertGarageBuyResult.Bought;
        }

        /// <summary>Puts a vehicle in the garage and saves it; false (and nothing kept) if it could not be written.</summary>
        public bool GrantVehicle(int seat, string vehicleId, CharacterRecord seatRecord = null)
        {
            if (string.IsNullOrEmpty(vehicleId) || vehicleId == DesertCatalog.StarterBikeId) return true;
            List<string> list = EnsureGarageList(seat, seatRecord);
            if (list.Contains(vehicleId)) return true;
            list.Add(vehicleId);
            CharacterRecord rec = seatRecord ?? LocalCharacter;
            SaveGarageIntoRecord(rec, list);
            if (SaveNow(rec)) return true;
            list.Remove(vehicleId);
            SaveGarageIntoRecord(rec, list);
            return false;
        }

        /// <summary>Adds a vehicle to another character's garage and writes it (a split-screen player 2-4).</summary>
        public bool GrantVehicleTo(CharacterRecord rec, string vehicleId)
        {
            if (rec == null || string.IsNullOrEmpty(vehicleId) || vehicleId == DesertCatalog.StarterBikeId) return true;
            List<string> list = LoadGarageFromRecord(rec);
            if (list.Contains(vehicleId)) return true;
            list.Add(vehicleId);
            SaveGarageIntoRecord(rec, list);
            if (SaveNow(rec)) return true;
            list.Remove(vehicleId);
            SaveGarageIntoRecord(rec, list);
            return false;
        }

        public void ClearGarage(int seat, CharacterRecord seatRecord = null)
        {
            List<string> list = EnsureGarageList(seat, seatRecord);
            list.Clear();
            CharacterRecord rec = seatRecord ?? LocalCharacter;
            SaveGarageIntoRecord(rec, list);
            SaveNow(rec);
        }

        // ------------------------------------------------------------ Suspended Run persistence
        public bool SaveSuspendedRun(string characterId, RunRecord run)
        {
            if (_runStore == null || run == null || !SaveStore.ValidId(characterId)) return false;
            run.characterId = characterId;
            run.savedAt = NowIso();
            run.savedBy = "godot-0.10";
            try
            {
                _runStore.Save(characterId, run.ToJson());
                return true;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[DesertSaveController] SaveSuspendedRun failed: {ex.Message}");
                return false;
            }
        }

        public RunRecord LoadSuspendedRun(string characterId)
        {
            if (_runStore == null || !SaveStore.ValidId(characterId) || !_runStore.Exists(characterId)) return null;
            StoreLoad load = _runStore.Load(characterId);
            if (!load.Loadable) return null;
            RunRecord run = RunRecord.FromJson(load.Document);
            return run.Playable ? run : null;
        }

        public void ClearSuspendedRun(string characterId)
        {
            if (_runStore == null || !SaveStore.ValidId(characterId)) return;
            try { _runStore.Delete(characterId); }
            catch { /* ignore */ }
        }

        private List<string> EnsureGarageList(int seat, CharacterRecord seatRecord)
        {
            if (!_garageOwnedBySeat.TryGetValue(seat, out List<string> list))
            {
                list = LoadGarageFromRecord(seatRecord ?? LocalCharacter);
                _garageOwnedBySeat[seat] = list;
            }
            return list;
        }

        /// <summary>What a character's garage holds, read from their file (players 2-4 in split screen).</summary>
        public static IReadOnlyList<string> OwnedVehiclesOf(CharacterRecord rec) => LoadGarageFromRecord(rec);

        private static List<string> LoadGarageFromRecord(CharacterRecord rec)
        {
            var list = new List<string>();
            if (rec?.extras == null) return list;
            JsonItem g = rec.extras.Get(GarageExtrasKey);
            JsonItem arr = g != null && g.IsObject ? g.Get("owned") : null;
            if (arr == null || !arr.IsArray) return list;

            foreach (JsonItem item in arr.Items)
            {
                string id = item?.AsString("") ?? "";
                if (string.IsNullOrEmpty(id) || id == DesertCatalog.StarterBikeId) continue;
                bool known = false;
                foreach (DesertBikeEntry b in DesertCatalog.BikesCatalog)
                {
                    if (string.Equals(b.Id, id, StringComparison.Ordinal)) { known = true; break; }
                }
                if (known && !list.Contains(id)) list.Add(id);
            }
            return list;
        }

        private static void SaveGarageIntoRecord(CharacterRecord rec, List<string> owned)
        {
            if (rec == null) return;
            if (rec.extras == null || !rec.extras.IsObject) rec.extras = JsonItem.Object();
            var arr = JsonItem.Array();
            for (int i = 0; i < owned.Count; i++) arr.Add(owned[i]);
            rec.extras.Set(GarageExtrasKey, JsonItem.Object().Set("owned", arr));
        }

        private void SyncLocalCathedralAndGarage()
        {
            LocalCathedral = LocalCharacter != null
                ? DesertCathedralData.FromJson(LocalCharacter.cathedral)
                : new DesertCathedralData();
            _garageOwnedBySeat.Clear();
            if (LocalCharacter != null)
                _garageOwnedBySeat[0] = LoadGarageFromRecord(LocalCharacter);
        }

        private bool WriteRecord(CharacterRecord rec)
        {
            if (rec == null || !SaveStore.ValidId(rec.id)) return false;
            if (_tooNewIds.Contains(rec.id)) return false;

            // Validate path containment explicitly before writing
            ValidateAndResolveCharacterPath(_activeFolder, rec.id);

            rec.savedAt = NowIso();
            rec.savedBy = "godot-0.10";
            try
            {
                _characterStore.Save(rec.id, rec.ToJson());
                return true;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[DesertSaveController] Write failed for {rec.id}: {ex.Message}");
                return false;
            }
        }

        private static string NowIso() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
