using System;
using System.Collections.Generic;
using Production.Economy;

namespace PryingEyes.Cattedrale
{
    // Il catalogo della cattedrale e delle catacombe: risorse, rami, opere, mercato, bottino. Niente UnityEngine: lo compila anche
    // tools/economylab, che controlla i numeri (ogni risorsa si trova, ogni opera si raggiunge, quante spedizioni servono).

    public enum Grado { Comune, Rara, Boss, Moneta, Rifornimento }

    public sealed class RisorsaDef
    {
        public string id, nome, uno;      // "Ossa" e "osso": il nome di una quantita' e quello di un pezzo
        public Grado grado;
        public float r, g, b;             // il colore dell'icona, del bagliore a terra e della scritta
        public string descrizione;
    }

    /// <summary>Le risorse. Comuni: ossa, legno, acciaio. Rare: brace, cuori, sangue. Dei boss (una per ramo): reliquie, cristalli d'oscurita',
    /// cristalli di fede, gemme. Gli oboli sono la moneta del mercato (i punti che riporti); i rifornimenti sono quello che compri per la
    /// prossima spedizione.</summary>
    public static class Risorse
    {
        public const string Ossa = "ossa", Legno = "legno", Acciaio = "acciaio";
        public const string Brace = "brace", Cuori = "cuori", Sangue = "sangue";
        public const string Reliquie = "reliquie", Oscurita = "cristalli_oscurita", Fede = "cristalli_fede", Gemme = "gemme";
        public const string Oboli = "oboli";

        public static readonly RisorsaDef[] Tutte =
        {
            new RisorsaDef { id = Ossa, nome = "Ossa", uno = "osso", grado = Grado.Comune, r = 0.93f, g = 0.89f, b = 0.78f, descrizione = Edition.T("Le ossa dei frati e dei pellegrini: la calce delle volte, l'ossario.") },
            new RisorsaDef { id = Legno, nome = "Legno", uno = "legno", grado = Grado.Comune, r = 0.62f, g = 0.40f, b = 0.22f, descrizione = Edition.T("Bastoni, rosari, schegge di banchi: travi, organo, confessionali.") },
            new RisorsaDef { id = Acciaio, nome = "Acciaio", uno = "acciaio", grado = Grado.Comune, r = 0.70f, g = 0.75f, b = 0.82f, descrizione = "Chiavi, aghi, catene: cancelli, forgia, campane." },
            new RisorsaDef { id = Brace, nome = "Brace", uno = "brace", grado = Grado.Rara, r = 1.00f, g = 0.46f, b = 0.10f, descrizione = Edition.T("Il fuoco che resta nelle Veglie: accende la forgia e le canne d'organo.") },
            new RisorsaDef { id = Cuori, nome = Edition.T("Cuori"), uno = "cuore", grado = Grado.Rara, r = 0.92f, g = 0.14f, b = 0.22f, descrizione = Edition.T("Cuori che battono ancora: gli altari li vogliono.") },
            new RisorsaDef { id = Sangue, nome = Edition.T("Sangue"), uno = "sangue", grado = Grado.Rara, r = 0.62f, g = 0.03f, b = 0.06f, descrizione = Edition.T("Sangue in ampolle: l'acqua della fonte, l'inchiostro dei voti.") },
            new RisorsaDef { id = Reliquie, nome = Edition.T("Reliquie"), uno = "reliquia", grado = Grado.Boss, r = 1.00f, g = 0.76f, b = 0.30f, descrizione = Edition.T("Del Cardinale, signore dell'Ossario.") },
            new RisorsaDef { id = Oscurita, nome = "Cristalli d'oscurità", uno = "cristallo d'oscurità", grado = Grado.Boss, r = 0.52f, g = 0.22f, b = 1.00f, descrizione = "Intrisi del buio del Teatro sepolto: li porta il Direttore." },
            new RisorsaDef { id = Fede, nome = Edition.T("Cristalli di fede"), uno = Edition.T("cristallo di fede"), grado = Grado.Boss, r = 1.00f, g = 0.95f, b = 0.70f, descrizione = Edition.T("Le preghiere dei malati, cristallizzate: le custodisce il Primario.") },
            new RisorsaDef { id = Gemme, nome = "Gemme", uno = "gemma", grado = Grado.Boss, r = 0.30f, g = 1.00f, b = 0.78f, descrizione = Edition.T("Il tesoro del Conte, in fondo al suo Guardaroba.") },
            new RisorsaDef { id = Oboli, nome = Edition.T("Oboli"), uno = "obolo", grado = Grado.Moneta, r = 0.86f, g = 0.72f, b = 0.40f, descrizione = Edition.T("I punti che riporti dalle catacombe. Si spendono al mercato.") },
        };

        static readonly Dictionary<string, RisorsaDef> byId = Index();
        static Dictionary<string, RisorsaDef> Index()
        {
            var d = new Dictionary<string, RisorsaDef>(StringComparer.Ordinal);
            foreach (var r in Tutte) d[r.id] = r;
            foreach (var s in Rifornimenti.Tutti) d[s.id] = new RisorsaDef { id = s.id, nome = s.nome, uno = s.nome, grado = Grado.Rifornimento, r = 0.80f, g = 0.86f, b = 0.95f, descrizione = s.effetto };
            return d;
        }

        public static RisorsaDef Of(string id) => id != null && byId.TryGetValue(id, out var r) ? r : null;
        public static string Nome(string id) => Of(id)?.nome ?? id;
        public static bool IsMaterial(string id) { var r = Of(id); return r != null && r.grado <= Grado.Boss; }

        /// <summary>Quanta parte di una risorsa portata si salva se muori: meta' delle comuni (tutte con l'Ossario), niente delle rare (meta'
        /// con l'Ossario). Le risorse dei boss non si portano: vanno subito nella cattedrale.</summary>
        public static double Tenuta(string id, bool ossario)
        {
            var r = Of(id);
            if (r == null) return 0;
            switch (r.grado)
            {
                case Grado.Comune: return ossario ? 1.0 : 0.5;
                case Grado.Rara: return ossario ? 0.5 : 0.0;
                default: return 1.0;
            }
        }

        /// <summary>"12 Ossa, 3 Brace" per i messaggi.</summary>
        public static string Testo(Bundle b, string vuoto = "niente")
        {
            if (b == null || b.IsEmpty) return vuoto;
            var parts = new List<string>();
            foreach (var r in Tutte) if (b[r.id] > 0) parts.Add(b[r.id] + " " + r.nome);
            foreach (var e in b) if (Of(e.Key) == null || Of(e.Key).grado == Grado.Rifornimento) parts.Add(e.Value + " " + Nome(e.Key));
            return string.Join(", ", parts);
        }
    }

    // ---------------------------------------------------------------- i rami delle catacombe
    public sealed class RamoDef
    {
        public int indice;
        public string nome, sottotitolo;
        public int tema;                  // il valore di PryingEyes.Proc.Theme (0 albergo e chiesa, 1 teatro, 2 sanatorio, 3 guardaroba; -1 a caso)
        public string bossTipo;           // il nome di Enemy.EnemyType del boss
        public string bossTitolo;
        public string esclusiva;          // la risorsa del boss
        public string cancello;           // l'opera che apre il ramo (null: aperto dall'inizio)
    }

    /// <summary>Le catacombe sotto la cattedrale: quattro rami, ognuno di tre livelli, l'ultimo con il suo boss; l'Abisso (senza fondo) si apre
    /// quando la cattedrale e' consacrata. Il piano 'globale' (quello che scala la difficolta' del gioco) e' ramo * 3 + livello: l'Ossario
    /// tiene i piani 1-3, il Teatro 4-6, il Sanatorio 7-9, il Guardaroba 10-12, l'Abisso dal 13.</summary>
    public static class Rami
    {
        public const int LivelliPerRamo = 3;
        public const int Abisso = 4;

        public static readonly RamoDef[] Tutti =
        {
            new RamoDef { indice = 0, nome = Edition.T("L'Ossario"), sottotitolo = Edition.T("L'albergo e la chiesa sepolti sotto la cattedrale"), tema = 0, bossTipo = "Cardinale", bossTitolo = Edition.T("Il Cardinale"), esclusiva = Risorse.Reliquie },
            new RamoDef { indice = 1, nome = "Il Teatro sepolto", sottotitolo = "La sala, il palcoscenico e le quinte, sotto terra", tema = 1, bossTipo = "Direttore", bossTitolo = "Il Direttore", esclusiva = Risorse.Oscurita, cancello = "cancello_teatro" },
            new RamoDef { indice = 2, nome = "Il Sanatorio", sottotitolo = "Le corsie dove nessuno guarisce", tema = 2, bossTipo = "Primario", bossTitolo = "Il Primario", esclusiva = Risorse.Fede, cancello = "cancello_sanatorio" },
            new RamoDef { indice = 3, nome = Edition.T("Il Guardaroba del Conte"), sottotitolo = Edition.T("Armadi, bare e lava: il castello sotto il castello"), tema = 3, bossTipo = "Cardinale", bossTitolo = Edition.T("Il Conte"), esclusiva = Risorse.Gemme, cancello = "cancello_conte" },
            new RamoDef { indice = 4, nome = "L'Abisso", sottotitolo = Edition.T("Le catacombe senza fondo"), tema = -1, bossTipo = "Cardinale", bossTitolo = "Il Custode dell'Abisso", esclusiva = null, cancello = "rosone" },
        };

        public static int Piano(int ramo, int livello) => ramo * LivelliPerRamo + livello;
        /// <summary>Il ramo di un piano globale (l'Abisso tiene tutto cio' che sta sotto il dodicesimo).</summary>
        public static int RamoDi(int piano) => piano < 1 ? 0 : Math.Min(Abisso, (piano - 1) / LivelliPerRamo);
        public static int LivelloDi(int piano) => piano < 1 ? 1 : piano - RamoDi(piano) * LivelliPerRamo;
        /// <summary>Ogni terzo livello c'e' il boss (anche nell'Abisso, ogni tre).</summary>
        public static bool LivelloDelBoss(int piano) => piano >= 1 && piano % LivelliPerRamo == 0;

        /// <summary>Il boss dell'Abisso cambia ogni tre livelli: i quattro a turno.</summary>
        public static RamoDef BossDi(int piano)
        {
            int r = RamoDi(piano);
            if (r < Abisso) return Tutti[r];
            return Tutti[((piano - 1) / LivelliPerRamo) % 4];
        }

        /// <summary>La risorsa del boss di un piano (nell'Abisso, quella del boss di turno).</summary>
        public static string EsclusivaDi(int piano) => BossDi(piano).esclusiva;

        public static bool Aperto(int ramo, Func<string, bool> costruita) => Tutti[ramo].cancello == null || costruita(Tutti[ramo].cancello);

        public static string NomeLivello(int piano)
        {
            int r = RamoDi(piano);
            string[] num = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };
            int l = LivelloDi(piano);
            return Tutti[r].nome + " · livello " + (l <= num.Length ? num[l - 1] : l.ToString());
        }
    }

    // ---------------------------------------------------------------- le opere della cattedrale
    public sealed class OperaDef
    {
        public string id, nome, luogo, effetto;
        /// <summary>Che cosa da' nel deserto, quando e' diverso (i rami delle catacombe li' si raggiungono dai dungeon sulla sabbia).</summary>
        public string deserto;
        public Bundle costo;
        public string[] richiede = new string[0];
        public string Effetto(bool nelDeserto) => nelDeserto && !string.IsNullOrEmpty(deserto) ? deserto : effetto;
    }

    /// <summary>Le venti opere. Ognuna ha un posto nella cattedrale (un cantiere finche' non c'e'), un costo e un effetto sulle spedizioni.</summary>
    public static class Opere
    {
        static Bundle B(params (string, int)[] items) => Bundle.Of(items);

        public static readonly OperaDef[] Tutte =
        {
            // le fondamenta: solo risorse comuni
            new OperaDef { id = "volte", nome = Edition.T("Le Volte della navata"), luogo = Edition.T("Navata"), costo = B((Risorse.Legno, 40), (Risorse.Acciaio, 20)),
                effetto = Edition.T("La navata torna ad avere un tetto e i fedeli tornano: +250 punti all'inizio di ogni spedizione.") },
            new OperaDef { id = "fonte", nome = Edition.T("La Fonte battesimale"), luogo = Edition.T("Nartece"), costo = B((Risorse.Ossa, 15), (Risorse.Acciaio, 15), (Risorse.Sangue, 2)),
                effetto = Edition.T("Un'acqua santa in più: a ogni livello delle catacombe ne hai almeno tre.") },
            new OperaDef { id = "sacrestia", nome = Edition.T("La Sacrestia"), luogo = Edition.T("Sacrestia"), costo = B((Risorse.Legno, 30), (Risorse.Acciaio, 25)),
                effetto = Edition.T("La rastrelliera della sacrestia: prima di scendere scegli un'arma migliore della pistola.") },
            new OperaDef { id = "ossario", nome = Edition.T("L'Ossario"), luogo = Edition.T("Cripta"), costo = B((Risorse.Ossa, 60), (Risorse.Legno, 10)),
                effetto = Edition.T("Le ossa ricordano: se muori conservi tutte le risorse comuni e metà delle rare.") },
            // il cuore della chiesa: servono le risorse rare
            new OperaDef { id = "altare", nome = Edition.T("L'Altare maggiore"), luogo = Edition.T("Presbiterio"), costo = B((Risorse.Ossa, 30), (Risorse.Legno, 20), (Risorse.Cuori, 3)), richiede = new[] { "volte" },
                effetto = Edition.T("Prima di ogni spedizione accendi uno dei tre ceri dell'altare: una benedizione per tutta la discesa.") },
            new OperaDef { id = "organo", nome = Edition.T("L'Organo"), luogo = Edition.T("Navata"), costo = B((Risorse.Legno, 50), (Risorse.Acciaio, 30), (Risorse.Brace, 4)), richiede = new[] { "volte" },
                effetto = Edition.T("L'inno: ogni ondata superata ti cura del tutto e porta lo scudo a 100.") },
            new OperaDef { id = "confessionale", nome = Edition.T("Il Confessionale"), luogo = Edition.T("Navata"), costo = B((Risorse.Legno, 25), (Risorse.Sangue, 4)), richiede = new[] { "volte" },
                effetto = Edition.T("Il perdono: se muori, i punti che avevi valgono comunque un obolo ogni 20.") },
            new OperaDef { id = "forgia", nome = "La Forgia", luogo = Edition.T("Sacrestia"), costo = B((Risorse.Acciaio, 50), (Risorse.Legno, 15), (Risorse.Brace, 6)), richiede = new[] { "sacrestia" },
                effetto = "La tempra: +15% di danno con tutte le armi." },
            new OperaDef { id = "tesoro", nome = "Il Tesoro", luogo = Edition.T("Sacrestia"), costo = B((Risorse.Acciaio, 30), (Risorse.Ossa, 30), (Risorse.Cuori, 2)), richiede = new[] { "sacrestia" },
                effetto = Edition.T("I punti che riporti valgono di più: un obolo ogni 6 punti invece che ogni 10.") },
            // i rami: ognuno chiede il trofeo del boss di quello prima
            new OperaDef { id = "cancello_teatro", nome = "Il Cancello del Teatro", luogo = Edition.T("Cripta"), costo = B((Risorse.Acciaio, 30), (Risorse.Ossa, 30), (Risorse.Reliquie, 1)),
                effetto = Edition.T("Apre il secondo ramo delle catacombe: il Teatro sepolto e il suo Direttore."),
                deserto = "Nel deserto il Teatro si raggiunge dai dungeon sulla sabbia: qui apre solo il cantiere del cancello dopo." },
            new OperaDef { id = "cancello_sanatorio", nome = "Il Cancello del Sanatorio", luogo = Edition.T("Cripta"), costo = B((Risorse.Acciaio, 45), (Risorse.Legno, 30), (Risorse.Brace, 3), (Risorse.Oscurita, 1)), richiede = new[] { "cancello_teatro" },
                effetto = "Apre il terzo ramo: il Sanatorio e il suo Primario.",
                deserto = "Nel deserto il Sanatorio si raggiunge dai dungeon sulla sabbia: qui apre solo il cantiere del cancello dopo." },
            new OperaDef { id = "cancello_conte", nome = Edition.T("Il Cancello del Conte"), luogo = Edition.T("Cripta"), costo = B((Risorse.Acciaio, 60), (Risorse.Sangue, 5), (Risorse.Fede, 1)), richiede = new[] { "cancello_sanatorio" },
                effetto = Edition.T("Apre il quarto ramo: il Guardaroba del Conte."),
                deserto = Edition.T("Nel deserto il Guardaroba si raggiunge dai dungeon sulla sabbia: questo cancello non cambia niente.") },
            new OperaDef { id = "campanile", nome = Edition.T("Il Campanile"), luogo = Edition.T("Campanile"), costo = B((Risorse.Acciaio, 40), (Risorse.Legno, 30), (Risorse.Brace, 5), (Risorse.Reliquie, 1)), richiede = new[] { "volte" },
                effetto = Edition.T("La campanella del ritorno: una volta per spedizione, dal menu di pausa, torni alla cattedrale con tutto il bottino.") },
            new OperaDef { id = "cappella_pietra", nome = Edition.T("La Cappella della Pietra"), luogo = Edition.T("Navata"), costo = B((Risorse.Ossa, 40), (Risorse.Cuori, 4), (Risorse.Reliquie, 2)), richiede = new[] { "altare" },
                effetto = Edition.T("Scendi già con Pelle di pietra (+50% di vita); occupa uno dei posti dei perk.") },
            new OperaDef { id = "cappella_mani", nome = Edition.T("La Cappella delle Mani"), luogo = Edition.T("Navata"), costo = B((Risorse.Legno, 40), (Risorse.Brace, 4), (Risorse.Oscurita, 2)), richiede = new[] { "altare" },
                effetto = "Scendi già con Mani svelte (ricarica più rapida); occupa uno dei posti dei perk." },
            // le vetrate: il trofeo di ogni boss, alla luce
            new OperaDef { id = "vetrata_cardinale", nome = Edition.T("La Vetrata del Cardinale"), luogo = Edition.T("Navata"), costo = B((Risorse.Reliquie, 3), (Risorse.Legno, 20)), richiede = new[] { "volte" },
                effetto = "+25% di danno ai boss." },
            new OperaDef { id = "vetrata_direttore", nome = Edition.T("La Vetrata del Direttore"), luogo = Edition.T("Navata"), costo = B((Risorse.Oscurita, 3), (Risorse.Acciaio, 20)), richiede = new[] { "volte" },
                effetto = "Le porte delle aree costano il 25% in meno." },
            new OperaDef { id = "vetrata_primario", nome = Edition.T("La Vetrata del Primario"), luogo = Edition.T("Navata"), costo = B((Risorse.Fede, 3), (Risorse.Ossa, 20)), richiede = new[] { "volte" },
                effetto = "+25 di vita massima." },
            new OperaDef { id = "vetrata_conte", nome = Edition.T("La Vetrata del Conte"), luogo = Edition.T("Navata"), costo = B((Risorse.Gemme, 3), (Risorse.Sangue, 5)), richiede = new[] { "volte" },
                effetto = Edition.T("I libri dei perk costano il 40% in meno.") },
            new OperaDef { id = "rosone", nome = Edition.T("Il Rosone"), luogo = Edition.T("Facciata"),
                costo = B((Risorse.Reliquie, 3), (Risorse.Oscurita, 3), (Risorse.Fede, 3), (Risorse.Gemme, 3), (Risorse.Ossa, 100), (Risorse.Legno, 100), (Risorse.Acciaio, 100)),
                richiede = new[] { "vetrata_cardinale", "vetrata_direttore", "vetrata_primario", "vetrata_conte" },
                effetto = Edition.T("La cattedrale è consacrata. Sotto la cripta si apre l'Abisso: le catacombe senza fondo."),
                deserto = Edition.T("La cattedrale è consacrata. Nel deserto l'Abisso resta chiuso.") },
        };

        /// <summary>Le due opere del deserto (la modalita' "il deserto"): in giro per la sabbia non si trovano ne' i libri dei perk ne' la consacrazione
        /// delle armi, stanno nella cattedrale e si sbloccano qui, con le risorse che si portano dal deserto. Sono nell'albero e nel registro solo
        /// quando <see cref="IncludeDesert"/> e' acceso (lo accende DesertMode.Begin): nelle altre modalita' le opere restano le venti di sempre.</summary>
        public static readonly OperaDef[] Deserto =
        {
            new OperaDef { id = "biblioteca_voti", nome = Edition.T("La Biblioteca dei Voti"), luogo = Edition.T("Navata"),
                costo = B((Risorse.Legno, 30), (Risorse.Ossa, 30), (Risorse.Sangue, 2)),
                effetto = Edition.T("Nel deserto: i libri dei perk tornano sui leggii della navata (si comprano a punti).") },
            new OperaDef { id = "consacrazione", nome = Edition.T("L'Altare della Consacrazione"), luogo = Edition.T("Presbiterio"),
                costo = B((Risorse.Acciaio, 40), (Risorse.Brace, 5), (Risorse.Cuori, 3), (Risorse.Reliquie, 1)), richiede = new[] { "altare" },
                effetto = Edition.T("Nel deserto: l'altare che consacra le armi, il pack-a-punch (si paga a punti).") },
        };

        /// <summary>Acceso dalla modalita' "il deserto": le sue opere entrano nell'albero e nel registro.</summary>
        public static bool IncludeDesert;

        /// <summary>Le opere di questa modalita': le venti di sempre, con quelle del deserto se la modalita' e' accesa.</summary>
        public static IEnumerable<OperaDef> Elenco
        {
            get
            {
                foreach (var o in Tutte) yield return o;
                if (IncludeDesert) foreach (var o in Deserto) yield return o;
            }
        }

        static readonly Dictionary<string, OperaDef> byId = Index();
        static Dictionary<string, OperaDef> Index()
        {
            var d = new Dictionary<string, OperaDef>(StringComparer.Ordinal);
            foreach (var o in Tutte) d[o.id] = o;
            foreach (var o in Deserto) d[o.id] = o;
            return d;
        }
        public static OperaDef Of(string id) => id != null && byId.TryGetValue(id, out var o) ? o : null;

        public static WorkTree Albero()
        {
            var list = new List<WorkTree.Work>();
            foreach (var o in Elenco) list.Add(new WorkTree.Work(o.id, o.costo, o.richiede));
            return new WorkTree(list);
        }
    }

    // ---------------------------------------------------------------- benedizioni dell'altare
    public sealed class BenedizioneDef
    {
        public string id, nome, effetto;
        /// <summary>Come si dice il suo cero: "il cero della Furia", "del Raccolto", "delle Porte d'oro".</summary>
        public string di = "della";
        public string Cero => Edition.T("il cero ") + di + " " + nome;
    }

    public static class Benedizioni
    {
        public static readonly BenedizioneDef[] Tutte =
        {
            new BenedizioneDef { id = "furia", nome = "Furia", effetto = "+20% di danno" },
            new BenedizioneDef { id = "grazia", nome = Edition.T("Grazia"), effetto = "+30 di vita massima" },
            new BenedizioneDef { id = "raccolto", nome = Edition.T("Raccolto"), di = "del", effetto = "il bottino dei nemici vale una volta e mezza" },
            new BenedizioneDef { id = "provvidenza", nome = Edition.T("Provvidenza"), effetto = "i potenziamenti cadono il doppio" },
            new BenedizioneDef { id = "decima", nome = Edition.T("Decima"), effetto = "+25% di punti dalle uccisioni" },
            new BenedizioneDef { id = "porte", nome = "Porte d'oro", di = "delle", effetto = "le porte costano il 30% in meno" },
        };
        public static BenedizioneDef Of(string id) { foreach (var b in Tutte) if (b.id == id) return b; return null; }

        /// <summary>Tre benedizioni diverse, scelte da 'uniform' (deterministico con lo stesso seme).</summary>
        public static string[] TreA(Func<double> uniform)
        {
            var ids = new List<string>(); foreach (var b in Tutte) ids.Add(b.id);
            for (int i = ids.Count - 1; i > 0; i--) { int j = (int)(uniform() * (i + 1)); if (j > i) j = i; (ids[i], ids[j]) = (ids[j], ids[i]); }
            return new[] { ids[0], ids[1], ids[2] };
        }
    }

    // ---------------------------------------------------------------- rifornimenti e mercato
    public sealed class RifornimentoDef { public string id, nome, effetto; }

    public static class Rifornimenti
    {
        public const string Acquasanta = "rif_acquasanta", Carillon = "rif_carillon", Mina = "rif_mina", Lettera = "rif_lettera", Cero = "rif_cero", Mappa = "rif_mappa";
        public static readonly RifornimentoDef[] Tutti =
        {
            new RifornimentoDef { id = Acquasanta, nome = Edition.T("Ampolla d'acqua santa"), effetto = Edition.T("un'acqua santa in più alla partenza") },
            new RifornimentoDef { id = Carillon, nome = "Carillon", effetto = "un carillon in più alla partenza" },
            new RifornimentoDef { id = Mina, nome = Edition.T("Mina del reliquiario"), effetto = "una mina in più alla partenza" },
            new RifornimentoDef { id = Lettera, nome = Edition.T("Lettera di credito"), effetto = "+500 punti alla partenza" },
            new RifornimentoDef { id = Cero, nome = Edition.T("Cero votivo"), effetto = Edition.T("scendi con il libro della Rinascita") },
            new RifornimentoDef { id = Mappa, nome = "Mappa del cartografo", effetto = "le piante di tutti i livelli della spedizione" },
        };
        public static bool Is(string id) => id != null && id.StartsWith("rif_", StringComparison.Ordinal);
    }

    public sealed class BancoDef { public string id, nome, mercante; public string[] offerte; }

    /// <summary>Il listino del mercato sul sagrato: quattro banchi. Si paga in oboli; le scorte tornano piene a ogni giro nuovo (<see cref="Giro"/>). I mercanti
    /// comprano e vendono le risorse comuni e rare; quelle dei boss no.</summary>
    public static class Listino
    {
        static Market.Offer Compra(string id, int oboli, string cosa, int quanti, int scorta) =>
            new Market.Offer(id, Bundle.One(Risorse.Oboli, oboli), Bundle.One(cosa, quanti), scorta);
        static Market.Offer Vendi(string id, string cosa, int quanti, int oboli) =>
            new Market.Offer(id, Bundle.One(cosa, quanti), Bundle.One(Risorse.Oboli, oboli));

        public static readonly Market.Offer[] Offerte =
        {
            Compra("rif_acquasanta", 30, Rifornimenti.Acquasanta, 1, 3),
            Compra("rif_carillon", 25, Rifornimenti.Carillon, 1, 2),
            Compra("rif_mina", 45, Rifornimenti.Mina, 1, 2),
            Compra("rif_lettera", 60, Rifornimenti.Lettera, 1, 2),
            Compra("rif_cero", 120, Rifornimenti.Cero, 1, 1),
            Compra("rif_mappa", 20, Rifornimenti.Mappa, 1, 1),
            Compra("compra_ossa", 25, Risorse.Ossa, 10, 3),
            Compra("compra_legno", 30, Risorse.Legno, 10, 3),
            Compra("compra_acciaio", 40, Risorse.Acciaio, 10, 3),
            Compra("compra_brace", 35, Risorse.Brace, 1, 2),
            Compra("compra_cuori", 40, Risorse.Cuori, 1, 2),
            Compra("compra_sangue", 30, Risorse.Sangue, 1, 2),
            Vendi("vendi_ossa", Risorse.Ossa, 10, 8),
            Vendi("vendi_legno", Risorse.Legno, 10, 10),
            Vendi("vendi_acciaio", Risorse.Acciaio, 10, 12),
            Vendi("vendi_brace", Risorse.Brace, 1, 10),
            Vendi("vendi_cuori", Risorse.Cuori, 1, 12),
            Vendi("vendi_sangue", Risorse.Sangue, 1, 9),
        };

        public static readonly BancoDef[] Banchi =
        {
            new BancoDef { id = "speziale", nome = "La bottega della speziale", mercante = "La speziale", offerte = new[] { "rif_acquasanta", "rif_cero", "rif_mappa" } },
            new BancoDef { id = "armaiolo", nome = "Il banco dell'armaiolo", mercante = "L'armaiolo", offerte = new[] { "rif_mina", "rif_carillon", "rif_lettera" } },
            new BancoDef { id = "ossaio", nome = "Il carro dell'ossaio", mercante = "L'ossaio", offerte = new[] { "compra_ossa", "compra_legno", "compra_acciaio", "vendi_ossa", "vendi_legno", "vendi_acciaio" } },
            new BancoDef { id = "cerusico", nome = "La tenda del cerusico", mercante = "Il cerusico", offerte = new[] { "compra_brace", "compra_cuori", "compra_sangue", "vendi_brace", "vendi_cuori", "vendi_sangue" } },
        };

        public static Market Nuovo() => new Market(Offerte);

        /// <summary>Gli oboli che valgono i punti riportati: uno ogni 10 (ogni 6 con il Tesoro). Morendo, uno ogni 20 con il Confessionale.</summary>
        public static int OboliDaPunti(int punti, int ogni) => ogni <= 0 || punti <= 0 ? 0 : punti / ogni;

        /// <summary>La cassetta delle elemosine nei livelli: versi 500 punti e diventano subito oboli, uno ogni 15 (al sicuro anche se muori).</summary>
        public const int Elemosina = 500, ElemosinaOgni = 15;

        // I punti di partenza sono un regalo del gioco e non devono diventare oboli da soli: senza queste due regole bastava scendere e
        // risalire subito (o versarli nella cassetta, o morire col Confessionale) per avere oboli e un mercato nuovo senza aver combattuto.

        /// <summary>La spedizione conta (i punti diventano oboli risalendo, morendo o nella cassetta; il mercato fa un giro nuovo; la risalita vale
        /// esperienza): nelle spedizioni dalla cattedrale dopo la prima ondata superata. Il bottino diretto non ha ritorni e conta sempre.</summary>
        public static bool SpedizioneConta(bool diretta, bool ondataFatta) => diretta || ondataFatta;

        /// <summary>Quanti punti mancano, a chi ne ha 'punti', per versarne <see cref="Elemosina"/> nella cassetta (0: si puo'). Nel bottino diretto
        /// (il deserto) i punti di partenza non si versano: si offre solo quello che si ha in piu'.</summary>
        public static int ElemosinaMancano(int punti, int diPartenza, bool diretta) => Math.Max(0, Elemosina + (diretta ? Math.Max(0, diPartenza) : 0) - Math.Max(0, punti));
    }

    // ---------------------------------------------------------------- bottino dei nemici
    /// <summary>Cosa lascia ogni nemico: una tabella delle comuni e una delle rare, per nome del tipo (Enemy.EnemyType). Piu' in fondo
    /// (ramo piu' alto) le quantita' crescono del 15% a ramo; il coltello raddoppia la probabilita' delle comuni (il raccolto attento).</summary>
    public static class Bottino
    {
        static LootTable.Entry E(string id, double w, int min = 1, int max = 1) => new LootTable.Entry(id, w, min, max);
        static LootTable T(double chance, params LootTable.Entry[] e) => new LootTable(chance, 1, e);

        sealed class Coppia { public LootTable comuni, rare; }

        static readonly Dictionary<string, Coppia> tabelle = new Dictionary<string, Coppia>(StringComparer.Ordinal)
        {
            ["Monaco"] = new Coppia { comuni = T(0.22, E(Risorse.Ossa, 6, 1, 2), E(Risorse.Legno, 4, 1, 2)), rare = T(0.025, E(Risorse.Sangue, 5), E(Risorse.Cuori, 3), E(Risorse.Brace, 2)) },
            ["Abate"] = new Coppia { comuni = T(0.50, E(Risorse.Ossa, 5, 2, 3), E(Risorse.Acciaio, 5, 2, 3)), rare = T(0.09, E(Risorse.Cuori, 6), E(Risorse.Sangue, 4)) },
            ["Occhio"] = new Coppia { comuni = T(0.15, E(Risorse.Ossa, 1, 1, 2)), rare = T(0.04, E(Risorse.Sangue, 7), E(Risorse.Cuori, 3)) },
            ["Veglia"] = new Coppia { comuni = T(0.16, E(Risorse.Legno, 7, 1, 2), E(Risorse.Ossa, 3)), rare = T(0.05, E(Risorse.Brace, 1)) },
            ["Medusa"] = new Coppia { comuni = T(0.18, E(Risorse.Ossa, 1, 1, 2)), rare = T(0.06, E(Risorse.Sangue, 1)) },
            ["Portachiavi"] = new Coppia { comuni = T(0.55, E(Risorse.Acciaio, 1, 2, 3)), rare = T(0.04, E(Risorse.Brace, 1)) },
            ["Maschera"] = new Coppia { comuni = T(0.24, E(Risorse.Legno, 6, 1, 2), E(Risorse.Ossa, 4)), rare = T(0.03, E(Risorse.Brace, 6), E(Risorse.Sangue, 4)) },
            ["Direttore"] = new Coppia { comuni = T(0.50, E(Risorse.Acciaio, 6, 2, 3), E(Risorse.Legno, 4, 2, 3)), rare = T(0.09, E(Risorse.Cuori, 6), E(Risorse.Brace, 4)) },
            ["Infermiere"] = new Coppia { comuni = T(0.24, E(Risorse.Acciaio, 5, 1, 2), E(Risorse.Ossa, 5)), rare = T(0.04, E(Risorse.Sangue, 1)) },
            ["Primario"] = new Coppia { comuni = T(0.50, E(Risorse.Acciaio, 6, 2, 3), E(Risorse.Ossa, 4, 2, 3)), rare = T(0.09, E(Risorse.Cuori, 6), E(Risorse.Sangue, 4)) },
            ["Appestato"] = new Coppia { comuni = T(0.26, E(Risorse.Ossa, 1, 1, 2)), rare = T(0.06, E(Risorse.Sangue, 7), E(Risorse.Cuori, 3)) },
            ["Flagellante"] = new Coppia { comuni = T(0.26, E(Risorse.Legno, 5, 1, 2), E(Risorse.Ossa, 5)), rare = T(0.06, E(Risorse.Sangue, 1)) },
            ["Statua"] = new Coppia { comuni = T(0.75, E(Risorse.Acciaio, 5, 3, 5), E(Risorse.Ossa, 5, 3, 5)), rare = T(0.15, E(Risorse.Brace, 5), E(Risorse.Cuori, 5)) },
            ["Cardinale"] = new Coppia { comuni = T(1.0, E(Risorse.Ossa, 3, 6, 10), E(Risorse.Legno, 3, 6, 10), E(Risorse.Acciaio, 3, 6, 10)), rare = T(1.0, E(Risorse.Brace, 1, 1, 2), E(Risorse.Cuori, 1, 1, 2), E(Risorse.Sangue, 1, 1, 2)) },
            // Pirati dei Kalewi's own (Rules/Combat/Corsairs.cs): the shark's teeth, the bones of the drowned, the crew's iron and powder
            ["Squalo"] = new Coppia { comuni = T(0.55, E(Risorse.Ossa, 1, 2, 3)), rare = T(0.08, E(Risorse.Sangue, 5), E(Risorse.Cuori, 3)) },
            ["Arpioniere"] = new Coppia { comuni = T(0.40, E(Risorse.Acciaio, 5, 1, 2), E(Risorse.Legno, 5, 1, 2)), rare = T(0.06, E(Risorse.Cuori, 1)) },
            ["Granatiere"] = new Coppia { comuni = T(0.40, E(Risorse.Acciaio, 6, 1, 2), E(Risorse.Legno, 3)), rare = T(0.07, E(Risorse.Brace, 1)) },
            ["Barilotto"] = new Coppia { comuni = T(0.30, E(Risorse.Legno, 1, 1, 2)), rare = T(0.06, E(Risorse.Brace, 1)) },
            ["Arrembatore"] = new Coppia { comuni = T(0.30, E(Risorse.Acciaio, 5, 1, 2), E(Risorse.Ossa, 4)), rare = T(0.04, E(Risorse.Sangue, 4), E(Risorse.Cuori, 3)) },
            ["Naufrago"] = new Coppia { comuni = T(0.25, E(Risorse.Ossa, 1, 1, 2)), rare = T(0.03, E(Risorse.Cuori, 1)) },
            ["Alatore"] = new Coppia { comuni = T(0.35, E(Risorse.Legno, 4, 1, 2), E(Risorse.Acciaio, 2)), rare = T(0.03, E(Risorse.Sangue, 1)) },
            ["Pappagallo"] = new Coppia { comuni = T(0.15, E(Risorse.Ossa, 1)), rare = T(0.05, E(Risorse.Sangue, 1)) },
            // the people with guns (Rules/Combat): what they carry is wood and steel more than bones; a tower's sniper is worth the climb
            ["Predone"] = new Coppia { comuni = T(0.30, E(Risorse.Legno, 5, 1, 2), E(Risorse.Acciaio, 3), E(Risorse.Ossa, 2, 1, 2)), rare = T(0.03, E(Risorse.Sangue, 3), E(Risorse.Brace, 2), E(Risorse.Cuori, 2)) },
            ["Soldato"] = new Coppia { comuni = T(0.38, E(Risorse.Acciaio, 7, 1, 2), E(Risorse.Legno, 2), E(Risorse.Ossa, 2, 1, 2)), rare = T(0.05, E(Risorse.Brace, 4), E(Risorse.Cuori, 3), E(Risorse.Sangue, 2)) },
            ["PredoneCecchino"] = new Coppia { comuni = T(0.60, E(Risorse.Legno, 5, 2, 3), E(Risorse.Acciaio, 5, 2, 3)), rare = T(0.10, E(Risorse.Brace, 5), E(Risorse.Sangue, 3)) },
            ["SoldatoCecchino"] = new Coppia { comuni = T(0.65, E(Risorse.Acciaio, 7, 2, 4), E(Risorse.Legno, 3, 1, 2)), rare = T(0.12, E(Risorse.Brace, 5), E(Risorse.Cuori, 4)) },
        };
        static readonly Coppia nessuno = new Coppia { comuni = T(0.12, E(Risorse.Ossa, 1)), rare = T(0.02, E(Risorse.Sangue, 1)) };

        public static bool Conosciuto(string tipo) => tipo != null && tabelle.ContainsKey(tipo);
        public static IEnumerable<string> Tipi => tabelle.Keys;

        /// <summary>Il bottino di un'uccisione. 'ramo' 0..4 (le quantita' crescono in fondo), 'coltello' raddoppia la probabilita' delle comuni,
        /// 'mul' moltiplica le quantita' (la benedizione del Raccolto).</summary>
        public static Bundle Uccisione(string tipo, int ramo, bool coltello, double mul, Func<double> uniform)
        {
            var c = tipo != null && tabelle.TryGetValue(tipo, out var found) ? found : nessuno;
            double qty = (1 + 0.15 * Math.Max(0, Math.Min(Rami.Abisso, ramo))) * Math.Max(0, mul);
            var a = c.comuni.Roll(uniform, coltello ? 2 : 1, qty);
            var b = c.rare.Roll(uniform, 1, qty);
            return a.Plus(b);
        }

        /// <summary>Il trofeo del boss di un ramo: la sua risorsa (tre la prima volta, poi due) piu' comuni e rare, sempre.</summary>
        public static Bundle Boss(int piano, bool primaVolta, Func<double> uniform)
        {
            var ramo = Rami.BossDi(piano);
            int r = Rami.RamoDi(piano);
            double qty = 1 + 0.15 * r;
            var comuni = new LootTable(1, 3, new[] { E(Risorse.Ossa, 1, 4, 6), E(Risorse.Legno, 1, 4, 6), E(Risorse.Acciaio, 1, 4, 6) }).Roll(uniform, 1, qty);
            var rare = new LootTable(1, 3, new[] { E(Risorse.Brace, 1), E(Risorse.Cuori, 1), E(Risorse.Sangue, 1) }).Roll(uniform, 1, qty);
            var esclusiva = ramo.esclusiva == null ? Bundle.Empty : Bundle.One(ramo.esclusiva, primaVolta ? 3 : 2);
            return comuni.Plus(rare).Plus(esclusiva);
        }

        /// <summary>La media di una risorsa per uccisione di un tipo (per il laboratorio e per tarare).</summary>
        public static double Atteso(string tipo, string risorsa)
        {
            var c = tipo != null && tabelle.TryGetValue(tipo, out var found) ? found : nessuno;
            return c.comuni.Expected(risorsa) + c.rare.Expected(risorsa);
        }
    }
}
