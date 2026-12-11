using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using Production.Racing;
using Production.Saves;
using Production.Weapons;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Characters;
using PryingEyes.Deserto;
using PryingEyes.Pista;

namespace DesertPrototype
{
    public readonly struct DesertWeaponEntry
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string ModelPath;
        public readonly float Damage;
        public readonly float FireInterval;
        public readonly int MagSize;
        public readonly float Range;
        public readonly WeaponDef Def;

        public DesertWeaponEntry(string name, string fbxFile, float damage, float fireInterval, int magSize, float range)
            : this(fbxFile.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ? fbxFile[..^4] : fbxFile,
                   name, fbxFile, damage, fireInterval, magSize, range, null)
        {
        }

        public DesertWeaponEntry(
            string id, string name, string fbxFile, float damage, float fireInterval, int magSize, float range, WeaponDef def)
        {
            Id = id;
            Name = name;
            ModelPath = $"res://assets/Models/Armi/{fbxFile}";
            Damage = damage;
            FireInterval = fireInterval;
            MagSize = magSize;
            Range = range;
            Def = def;
        }
    }

    public readonly struct DesertEnemyArchetype
    {
        public readonly string Name;
        public readonly string ModelPath;
        public readonly float MaxHealth;
        public readonly float MoveSpeed;
        public readonly bool IsBoss;

        public DesertEnemyArchetype(string name, string relModelPath, float maxHealth, float moveSpeed, bool isBoss = false)
        {
            Name = name;
            ModelPath = $"res://assets/Models/{relModelPath}";
            MaxHealth = maxHealth;
            MoveSpeed = moveSpeed;
            IsBoss = isBoss;
        }
    }

    /// <summary>
    /// Desert vehicle entry derived from PryingEyes.Pista.Bikes + Economy + BikeJump + DesertFlight.
    /// </summary>
    public sealed class DesertBikeEntry
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Klass { get; init; } = "";
        public string Tagline { get; init; } = "";
        public int PistaIndex { get; init; } = -1;
        public int Style { get; init; }
        public int Skin { get; init; }
        public float Scale { get; init; } = 1f;
        public EngineKind Engine { get; init; } = EngineKind.Inline4;
        public int Price { get; init; }
        public float TopSpeed { get; init; } = 23f;
        public float BoostSpeed { get; init; } = 31f;
        public float ReverseSpeed { get; init; } = 5f;
        public float AccelMult { get; init; } = 1f;
        public float BrakeMult { get; init; } = 1f;
        public float TurnMult { get; init; } = 1f;
        public float IdleRpm { get; init; } = 1300f;
        public float RedlineRpm { get; init; } = 12000f;
        public float Horsepower { get; init; }
        public float MassKg { get; init; }
        public string ModelPath { get; init; } = "res://assets/Moto/moto2.fbx";
        public bool IsPlane => Id == DesertCatalog.PlaneBikeId;
        public bool IsStarter => Id == DesertCatalog.StarterBikeId;
        public float DismountJumpHeight => IsPlane ? 0f : BikeJump.Height(TopSpeed);
    }

    /// <summary>
    /// Canonical Desert catalog binding directly to Production.Weapons (via res://assets/Data/weapons.json),
    /// PryingEyes.Characters.CharacterLooks, PryingEyes.Pista.Bikes, PryingEyes.Cattedrale.Catalogo,
    /// and PryingEyes.Grimoire without duplicating rule data tables.
    /// </summary>
    public static class DesertCatalog
    {
        public const string StarterBikeId = "ruggine";
        public const string PlaneBikeId = "libeccio";
        public const string WeaponsJsonPath = "res://assets/Data/weapons.json";

        private static readonly Lazy<(WeaponDef[] Defs, DesertWeaponEntry[] Entries)> _weaponsLazy =
            new Lazy<(WeaponDef[], DesertWeaponEntry[])>(LoadWeaponsFromCanonicalJson);

        private static readonly Lazy<(string Name, string ModelPath)[]> _survivorsLazy =
            new Lazy<(string Name, string ModelPath)[]>(BuildSurvivorsFromCharacterLooks);

        private static readonly Lazy<DesertBikeEntry[]> _bikesLazy =
            new Lazy<DesertBikeEntry[]>(BuildBikesFromPistaRules);

        private static readonly Lazy<DesertEnemyArchetype[]> _enemiesLazy =
            new Lazy<DesertEnemyArchetype[]>(BuildEnemies);

        public static WeaponDef[] WeaponDefinitions => _weaponsLazy.Value.Defs;
        public static DesertWeaponEntry[] Weapons => _weaponsLazy.Value.Entries;
        public static (string Name, string ModelPath)[] Survivors => _survivorsLazy.Value;
        public static DesertBikeEntry[] BikesCatalog => _bikesLazy.Value;
        public static DesertEnemyArchetype[] Enemies => _enemiesLazy.Value;

        // Canonical Cathedral & Grimoire exposures (Rules/Cathedral & Rules/Magic)
        public static IReadOnlyList<RisorsaDef> Resources => Risorse.Tutte;
        public static IReadOnlyList<RamoDef> Branches => Rami.Tutti;
        public static IEnumerable<OperaDef> CathedralWorks => Opere.Elenco;
        public static IReadOnlyList<BenedizioneDef> Blessings => Benedizioni.Tutte;
        public static IReadOnlyList<RifornimentoDef> Supplies => Rifornimenti.Tutti;
        public static IReadOnlyList<Grimoire.Node> WitchNodes => Grimoire.Witch;
        public static IReadOnlyList<Grimoire.Node> ArsenalNodes => Grimoire.Arsenal;

        public static WeaponDef FindWeaponDef(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (WeaponDef d in WeaponDefinitions)
            {
                if (string.Equals(d.id, id, StringComparison.Ordinal))
                    return d;
            }
            return null;
        }

        public static DesertBikeEntry FindBike(string id)
        {
            if (string.IsNullOrEmpty(id)) return BikesCatalog[0];
            foreach (DesertBikeEntry b in BikesCatalog)
            {
                if (string.Equals(b.Id, id, StringComparison.Ordinal))
                    return b;
            }
            return BikesCatalog[0];
        }

        private static (string Name, string ModelPath)[] BuildSurvivorsFromCharacterLooks()
        {
            int count = CharacterLooks.Count;
            var list = new (string Name, string ModelPath)[count];
            for (int i = 0; i < count; i++)
            {
                string id = CharacterLooks.Ids[i];
                list[i] = (CharacterLooks.Names[i], $"res://assets/Models/Survivors/{id}.fbx");
            }
            return list;
        }

        private static DesertEnemyArchetype[] BuildEnemies()
        {
            return new DesertEnemyArchetype[]
            {
                new("Predone", "Gunmen/predone.fbx", 90f, 4.6f),
                new("Soldato", "Gunmen/soldato.fbx", 150f, 3.9f),
                new("Monaco", "Monaco/monaco.fbx", 110f, 4.2f),
                new("Abate", "Abate/abate.fbx", 240f, 3.4f),
                new("Occhio", "Occhio/occhio.fbx", 75f, 5.2f),
                new("Medusa", "Medusa/medusa.fbx", 130f, 4.0f),
                new(Rami.Tutti[0].bossTipo, "Abate/abate.fbx", 1200f, 3.8f, isBoss: true),
                new(Rami.Tutti[1].bossTipo, "Monaco/monaco.fbx", 1400f, 4.1f, isBoss: true),
                new(Rami.Tutti[2].bossTipo, "Monaco/monaco.fbx", 1600f, 3.9f, isBoss: true),
            };
        }

        private static readonly string[] PistaTaglines =
        {
            "Il modello da cui tutte le altre hanno copiato. Quattro cilindri, tutta la strada davanti.",
            "Leggera, pronta, un po' timida in rettilineo. Si guida con le dita.",
            "Senza carena e senza vergogna: coppia da vendere ai medi e il vento in faccia.",
            "Due tempi da Gran Premio in formato tascabile: pesa come chi la guida e canta come una zanzara arrabbiata.",
            "Tre cilindri, un solo ululato. Agile e perdonante, la preferita di chi sbaglia spesso.",
            "Un bicilindrico a V che batte come un cuore: coppia da subito, impenna se la guardi male.",
            "La più veloce e la più pesante: lunga come un autobus, dritta come un fuso.",
            "Due tempi V4 da Gran Premio: tutta la potenza arriva insieme, e la moto non ti avvisa.",
            "Il motore di una superbike senza vestiti addosso: curve e rabbia, aria in faccia.",
        };

        private static DesertBikeEntry[] BuildBikesFromPistaRules()
        {
            var list = new List<DesertBikeEntry>
            {
                new DesertBikeEntry
                {
                    Id = StarterBikeId,
                    Name = "Ruggine",
                    Klass = "Moto di fortuna",
                    Tagline = "Telaio saldato a mano, due ruote e tanta sabbia nel carburatore: parte sempre. Quasi.",
                    PistaIndex = -1,
                    Price = 0,
                    TopSpeed = 23f,
                    BoostSpeed = 31f,
                    ReverseSpeed = 5f,
                    AccelMult = 1f,
                    BrakeMult = 1f,
                    TurnMult = 1f,
                    IdleRpm = 1500f,
                    RedlineRpm = 8000f,
                    ModelPath = "res://assets/Moto/moto2.fbx"
                }
            };

            var sold = new List<DesertBikeEntry>();
            for (int i = 0; i < Bikes.Count; i++)
            {
                BikeSpec s = Bikes.Get(i);
                float kw = s.PeakPowerKw(out _);
                float vReal = MathF.Pow(2f * kw * 1000f * 0.9f / (1.2f * Math.Max(0.2f, s.cdATuck)), 1f / 3f);
                float t = Mathf.Clamp((vReal - 55f) / (87f - 55f), 0f, 1f);
                float pw = kw / Math.Max(1f, s.Mass);
                float top = Mathf.Round(Mathf.Lerp(24.5f, 33f, t) * 2f) * 0.5f;
                float boost = Mathf.Round(Mathf.Min(top * 1.30f, 38f) * 2f) * 0.5f;
                int price = Mathf.RoundToInt(Economy.Price(i) * 0.25f / 25f) * 25;
                string motoFbx = s.meshStyle switch
                {
                    0 => "res://assets/Moto/moto0.fbx",
                    1 => "res://assets/Moto/moto1.fbx",
                    _ => "res://assets/Moto/moto2.fbx"
                };

                sold.Add(new DesertBikeEntry
                {
                    Id = s.id,
                    Name = s.name,
                    Klass = s.klass,
                    Tagline = PistaTaglines[Math.Clamp(i, 0, PistaTaglines.Length - 1)],
                    PistaIndex = i,
                    Style = s.meshStyle,
                    Skin = s.skin,
                    Scale = s.meshScale,
                    Engine = s.engine,
                    Price = price,
                    TopSpeed = top,
                    BoostSpeed = boost,
                    ReverseSpeed = 5f,
                    AccelMult = Mathf.Lerp(1.0f, 1.45f, Mathf.Clamp((pw - 0.22f) / (0.72f - 0.22f), 0f, 1f)),
                    BrakeMult = Mathf.Lerp(0.95f, 1.25f, Mathf.Clamp((s.brakeFront - 700f) / (1800f - 700f), 0f, 1f)),
                    TurnMult = Mathf.Lerp(1.18f, 0.88f, Mathf.Clamp((s.minTurnRadius - 4.0f) / (5.4f - 4.0f), 0f, 1f)),
                    IdleRpm = s.idleRpm,
                    RedlineRpm = s.redlineRpm,
                    Horsepower = kw * 1.36f,
                    MassKg = s.Mass,
                    ModelPath = motoFbx
                });
            }

            sold.Add(new DesertBikeEntry
            {
                Id = PlaneBikeId,
                Name = "Libeccio",
                Klass = "Aereo leggero",
                Tagline = "Monoplano da ricognizione, riverniciato a Bozzo Moto. Prendi velocità sulla sabbia, poi tieni premuto Salto per decollare.",
                PistaIndex = -1,
                Price = 6000,
                TopSpeed = DesertFlight.TopSpeed,
                BoostSpeed = DesertFlight.TopSpeed,
                ReverseSpeed = 0f,
                Engine = EngineKind.V2,
                IdleRpm = 950f,
                RedlineRpm = 4600f,
                ModelPath = "res://assets/Moto/moto0.fbx"
            });

            sold.Sort((a, b) => a.Price != b.Price ? a.Price.CompareTo(b.Price) : a.PistaIndex.CompareTo(b.PistaIndex));
            list.AddRange(sold);
            return list.ToArray();
        }

        private static (WeaponDef[] Defs, DesertWeaponEntry[] Entries) LoadWeaponsFromCanonicalJson()
        {
            string jsonText = AssetLoader.LoadJsonText(WeaponsJsonPath);
            if (string.IsNullOrEmpty(jsonText))
            {
                GD.PushWarning($"[DesertCatalog] Canonical weapons JSON missing at {WeaponsJsonPath}; using safe starter fallback.");
                var fallback = new WeaponDef
                {
                    id = "p9_pieta",
                    name = Edition.T("PIETÀ P-9"),
                    cls = "PISTOLA",
                    modes = new[] { FireMode.Semi },
                    damage = 25f,
                    rangeNear = 14f,
                    rangeFar = 45f,
                    rpm = 460f,
                    mag = 15,
                    reserve = 90,
                    reserveMax = 150,
                    reload = 1.45f,
                    reloadEmpty = 1.85f,
                    style = ReloadStyle.Pistol
                };
                return (
                    new[] { fallback },
                    new[] { new DesertWeaponEntry(fallback.id, fallback.name, $"{fallback.id}.fbx", fallback.damage, 60f / fallback.rpm, fallback.mag, fallback.rangeFar, fallback) }
                );
            }

            JsonItem root = JsonItem.Parse(jsonText);
            JsonItem arr = root.Get("weapons");
            if (arr == null || !arr.IsArray || arr.Count == 0)
                throw new InvalidOperationException("WEAPON_CATALOG_SCHEMA_INVALID");

            var indices = new int[arr.Count];
            var defs = new WeaponDef[arr.Count];
            var entries = new DesertWeaponEntry[arr.Count];

            for (int i = 0; i < arr.Count; i++)
            {
                JsonItem item = arr[i];
                indices[i] = item.Get("index").AsInt(-1);
                JsonItem d = item.Get("definition");
                if (d == null || !d.IsObject)
                    throw new InvalidOperationException($"WEAPON_DEFINITION_MISSING at {i}");

                WeaponDef def = ParseWeaponDef(d);
                def.name = Edition.T(def.name);
                def.cls = Edition.T(def.cls);
                defs[i] = def;
                float interval = 60f / Math.Max(1f, def.rpm);
                entries[i] = new DesertWeaponEntry(def.id, def.name, $"{def.id}.fbx", def.damage, interval, def.mag, def.rangeFar, def);
            }

            string problem = WeaponCatalogRules.Check(indices, defs);
            if (problem != null)
                throw new InvalidOperationException(problem);

            return (defs, entries);
        }

        private static WeaponDef ParseWeaponDef(JsonItem d)
        {
            var w = new WeaponDef
            {
                id = d.Get("id")?.AsString("") ?? "",
                name = d.Get("name")?.AsString("") ?? "",
                cls = d.Get("cls")?.AsString("") ?? "",
                grade = d.Get("grade")?.AsInt(1) ?? 1,
                price = d.Get("price")?.AsInt(0) ?? 0,
                cityOnly = d.Get("cityOnly")?.AsBool(false) ?? false,
                modes = ParseFireModes(d.Get("modes")),
                damage = (float)(d.Get("damage")?.AsDouble(25.0) ?? 25.0),
                headMult = (float)(d.Get("headMult")?.AsDouble(2.0) ?? 2.0),
                rangeNear = (float)(d.Get("rangeNear")?.AsDouble(15.0) ?? 15.0),
                rangeFar = (float)(d.Get("rangeFar")?.AsDouble(60.0) ?? 60.0),
                farMult = (float)(d.Get("farMult")?.AsDouble(0.6) ?? 0.6),
                pellets = d.Get("pellets")?.AsInt(1) ?? 1,
                cone = (float)(d.Get("cone")?.AsDouble(0.0) ?? 0.0),
                pierce = d.Get("pierce")?.AsInt(0) ?? 0,
                pierceMult = (float)(d.Get("pierceMult")?.AsDouble(0.65) ?? 0.65),
                rpm = (float)(d.Get("rpm")?.AsDouble(600.0) ?? 600.0),
                burst = d.Get("burst")?.AsInt(3) ?? 3,
                burstGap = (float)(d.Get("burstGap")?.AsDouble(0.12) ?? 0.12),
                cycle = (float)(d.Get("cycle")?.AsDouble(0.0) ?? 0.0),
                mag = d.Get("mag")?.AsInt(30) ?? 30,
                reserve = d.Get("reserve")?.AsInt(120) ?? 120,
                reserveMax = d.Get("reserveMax")?.AsInt(240) ?? 240,
                reload = (float)(d.Get("reload")?.AsDouble(1.8) ?? 1.8),
                reloadEmpty = (float)(d.Get("reloadEmpty")?.AsDouble(2.2) ?? 2.2),
                style = ParseEnum(d.Get("style")?.AsString("Mag"), ReloadStyle.Mag),
                shellTime = (float)(d.Get("shellTime")?.AsDouble(0.5) ?? 0.5),
                hip = (float)(d.Get("hip")?.AsDouble(2.0) ?? 2.0),
                ads = (float)(d.Get("ads")?.AsDouble(0.6) ?? 0.6),
                moveSpread = (float)(d.Get("moveSpread")?.AsDouble(1.0) ?? 1.0),
                bloomShot = (float)(d.Get("bloomShot")?.AsDouble(0.35) ?? 0.35),
                bloomMax = (float)(d.Get("bloomMax")?.AsDouble(3.0) ?? 3.0),
                bloomRecover = (float)(d.Get("bloomRecover")?.AsDouble(6.0) ?? 6.0),
                recV = (float)(d.Get("recV")?.AsDouble(1.0) ?? 1.0),
                recH = (float)(d.Get("recH")?.AsDouble(0.3) ?? 0.3),
                recRecover = (float)(d.Get("recRecover")?.AsDouble(8.0) ?? 8.0),
                kick = (float)(d.Get("kick")?.AsDouble(1.0) ?? 1.0),
                adsTime = (float)(d.Get("adsTime")?.AsDouble(0.16) ?? 0.16),
                drawTime = (float)(d.Get("drawTime")?.AsDouble(0.35) ?? 0.35),
                moveMult = (float)(d.Get("moveMult")?.AsDouble(1.0) ?? 1.0),
                adsMoveMult = (float)(d.Get("adsMoveMult")?.AsDouble(0.65) ?? 0.65),
                sight = d.Get("sight")?.AsString("iron") ?? "iron",
                zoom = (float)(d.Get("zoom")?.AsDouble(1.0) ?? 1.0),
                adsFov = (float)(d.Get("adsFov")?.AsDouble(62.0) ?? 62.0),
                adsDist = (float)(d.Get("adsDist")?.AsDouble(0.34) ?? 0.34),
                pattern = d.Get("pattern")?.AsInt(0) ?? 0,
                dotSize = (float)(d.Get("dotSize")?.AsDouble(1.0) ?? 1.0),
                snd = d.Get("snd")?.AsString("rifle") ?? "rifle",
                flash = (float)(d.Get("flash")?.AsDouble(1.0) ?? 1.0),
                suppressed = d.Get("suppressed")?.AsBool(false) ?? false,
                casing = d.Get("casing")?.AsString("rifle") ?? "rifle",
                tracerEvery = (float)(d.Get("tracerEvery")?.AsDouble(3.0) ?? 3.0),
                tracerColor = ParseRgba(d.Get("tracerColor"), new Rgba(1f, 0.82f, 0.5f)),
                tracerWidth = (float)(d.Get("tracerWidth")?.AsDouble(0.01) ?? 0.01),
                tracerPellets = d.Get("tracerPellets")?.AsInt(2) ?? 2,
                beam = d.Get("beam")?.AsBool(false) ?? false,
                fx = d.Get("fx")?.AsString("") ?? "",
                soundEvery = d.Get("soundEvery")?.AsInt(1) ?? 1,
                flashColor = ParseRgba(d.Get("flashColor"), new Rgba(1f, 0.62f, 0.28f)),
                reticle = ParseNullableRgba(d.Get("reticle")),
                hand = (float)(d.Get("hand")?.AsDouble(1.0) ?? 1.0),
                handDrop = (float)(d.Get("handDrop")?.AsDouble(0.0) ?? 0.0),
                magUp = d.Get("magUp")?.AsBool(false) ?? false
            };
            return w;
        }

        private static FireMode[] ParseFireModes(JsonItem arr)
        {
            if (arr == null || !arr.IsArray || arr.Count == 0)
                return new[] { FireMode.Auto };
            var modes = new FireMode[arr.Count];
            for (int i = 0; i < arr.Count; i++)
                modes[i] = ParseEnum(arr[i]?.AsString("Auto"), FireMode.Auto);
            return modes;
        }

        private static T ParseEnum<T>(string value, T fallback) where T : struct, Enum
        {
            return Enum.TryParse(value, ignoreCase: false, out T parsed) ? parsed : fallback;
        }

        private static Rgba ParseRgba(JsonItem arr, Rgba fallback)
        {
            if (arr == null || !arr.IsArray || arr.Count < 4) return fallback;
            return new Rgba(
                (float)arr[0].AsDouble(fallback.r),
                (float)arr[1].AsDouble(fallback.g),
                (float)arr[2].AsDouble(fallback.b),
                (float)arr[3].AsDouble(fallback.a));
        }

        private static Rgba? ParseNullableRgba(JsonItem arr)
        {
            if (arr == null || arr.IsNull || !arr.IsArray || arr.Count < 4) return null;
            return ParseRgba(arr, new Rgba(1f, 0f, 0f, 1f));
        }
    }
}
