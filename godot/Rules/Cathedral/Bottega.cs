using System;
using System.Collections.Generic;
using Production.Economy;

namespace PryingEyes.Cattedrale
{
    // Le botteghe della cattedrale: il lavoro dei maestri (ricette fatte con le tue risorse), le tempre, il giro del mercato (l'affare e la
    // commissione di ogni banco) e il progetto seguito. Niente UnityEngine: lo compila anche tools/economylab, che controlla che nessun giro del
    // mercato permetta di guadagnare dal nulla.

    /// <summary>Un lavoro che un mercante fa con le tue risorse: ingredienti in cambio di un rifornimento o di una risorsa piu' rara.</summary>
    public sealed class RicettaDef
    {
        public string id, banco, nome, prodotto, testo;
        public int quanti = 1, scorta = 3;
        public Bundle ingredienti;
    }

    public static class Ricette
    {
        static Bundle B(params (string, int)[] items) => Bundle.Of(items);

        public static readonly RicettaDef[] Tutte =
        {
            new RicettaDef { id = "ric_acquasanta", banco = "speziale", nome = Edition.T("Benedire un'ampolla"), prodotto = Rifornimenti.Acquasanta,
                ingredienti = B((Risorse.Sangue, 1), (Risorse.Ossa, 6)), testo = Edition.T("Ossa pestate nell'acqua della fonte, una goccia di sangue: la speziale non spiega altro.") },
            new RicettaDef { id = "ric_cero", banco = "speziale", nome = Edition.T("Colare un cero votivo"), prodotto = Rifornimenti.Cero, scorta = 1,
                ingredienti = B((Risorse.Cuori, 2), (Risorse.Legno, 8), (Risorse.Brace, 1)), testo = Edition.T("Cera, due cuori che battono ancora, la brace per accenderli. Brucia finché non cadi.") },
            new RicettaDef { id = "ric_mappa", banco = "speziale", nome = "Disegnare la mappa", prodotto = Rifornimenti.Mappa, scorta = 1,
                ingredienti = B((Risorse.Legno, 6), (Risorse.Ossa, 6)), testo = "Una tavoletta e uno stilo d'osso: il cartografo è suo cugino." },
            new RicettaDef { id = "ric_mina", banco = "armaiolo", nome = "Forgiare una mina", prodotto = Rifornimenti.Mina,
                ingredienti = B((Risorse.Acciaio, 12), (Risorse.Brace, 1)), testo = Edition.T("Un reliquiario cavo, schegge d'acciaio, la brace nel cuore.") },
            new RicettaDef { id = "ric_carillon", banco = "armaiolo", nome = "Montare un carillon", prodotto = Rifornimenti.Carillon,
                ingredienti = B((Risorse.Legno, 8), (Risorse.Acciaio, 6)), testo = "Il pettine di acciaio, la cassa di noce. La canzone non si sceglie." },
            new RicettaDef { id = "ric_brace", banco = "ossaio", nome = "Ardere il legno in brace", prodotto = Risorse.Brace, scorta = 2,
                ingredienti = B((Risorse.Legno, 25)), testo = Edition.T("Il carro dell'ossaio è anche una carbonaia: il legno dei banchi torna fuoco.") },
            new RicettaDef { id = "ric_sangue", banco = "cerusico", nome = Edition.T("Distillare dalle ossa"), prodotto = Risorse.Sangue, scorta = 2,
                ingredienti = B((Risorse.Ossa, 30)), testo = Edition.T("Trenta ossa nell'alambicco, una notte intera: un'ampolla scura.") },
            new RicettaDef { id = "ric_cuore", banco = "cerusico", nome = Edition.T("Ridestare un cuore"), prodotto = Risorse.Cuori, scorta = 2,
                ingredienti = B((Risorse.Sangue, 2), (Risorse.Ossa, 15)), testo = Edition.T("Due ampolle e le ossa giuste: il cerusico gira la testa mentre ricomincia a battere.") },
        };

        public static RicettaDef Of(string id) { foreach (var r in Tutte) if (r.id == id) return r; return null; }
    }

    /// <summary>Una tempra: un miglioramento fatto dai maestri, a gradi, con le risorse. Vale per sempre e subito.</summary>
    public sealed class TempraDef
    {
        public string id, nome, banco, effetto;
        public Bundle[] costi;                  // costi[0] il primo grado
        public string[] richiede;               // l'opera che serve per ogni grado (null: nessuna)
    }

    public static class Tempre
    {
        public const string Lame = "tempra_lame", Cuoio = "tempra_cuoio", Rosario = "tempra_rosario";
        public const int Gradi = 3;
        static Bundle B(params (string, int)[] items) => Bundle.Of(items);

        public static readonly TempraDef[] Tutte =
        {
            new TempraDef { id = Lame, banco = "armaiolo", nome = "Le lame temprate", effetto = "+5% di danno con tutte le armi, a grado",
                costi = new[] { B((Risorse.Acciaio, 40), (Risorse.Brace, 3)), B((Risorse.Acciaio, 80), (Risorse.Brace, 7)), B((Risorse.Acciaio, 140), (Risorse.Brace, 12), (Risorse.Cuori, 3)) },
                richiede = new[] { null, "forgia", "forgia" } },
            new TempraDef { id = Cuoio, banco = "cerusico", nome = Edition.T("Il cuoio del pellegrino"), effetto = "+10 di vita massima, a grado",
                costi = new[] { B((Risorse.Legno, 30), (Risorse.Ossa, 30), (Risorse.Cuori, 2)), B((Risorse.Legno, 60), (Risorse.Ossa, 60), (Risorse.Cuori, 5)),
                    B((Risorse.Legno, 100), (Risorse.Ossa, 100), (Risorse.Cuori, 9), (Risorse.Sangue, 4)) },
                richiede = new[] { null, "ossario", "ossario" } },
            new TempraDef { id = Rosario, banco = "speziale", nome = Edition.T("Il rosario del cercatore"), effetto = "+10% di risorse dai nemici, a grado",
                costi = new[] { B((Risorse.Ossa, 40), (Risorse.Sangue, 3)), B((Risorse.Ossa, 80), (Risorse.Sangue, 6)), B((Risorse.Ossa, 130), (Risorse.Sangue, 9), (Risorse.Cuori, 4)) },
                richiede = new[] { null, "tesoro", "tesoro" } },
        };

        public static TempraDef Of(string id) { foreach (var t in Tutte) if (t.id == id) return t; return null; }
        public static float DannoMul(int grado) => 1f + 0.05f * Clamp(grado);
        public static float Vita(int grado) => 10f * Clamp(grado);
        public static float BottinoMul(int grado) => 1f + 0.10f * Clamp(grado);
        public static int Clamp(int grado) => Math.Max(0, Math.Min(Gradi, grado));
    }

    /// <summary>Il colpo del maestro, il minigioco dell'officina: il segno va e viene sulla barra e si colpisce quando e' sull'oro. Tre colpi, ogni volta con la zona piu' stretta e il segno
    /// piu' svelto. Tre centri: un pezzo in piu' (per una tempra, un quinto dei materiali torna indietro); due: un quinto (un decimo). Sbagliare, o lasciar fare al maestro, non toglie mai niente.</summary>
    public static class Colpo
    {
        public const int Colpi = 3;

        /// <summary>Quante barre al secondo fa il segno, e quanto e' larga la zona d'oro (frazione della barra), al colpo numero 'n' (0, 1, 2).</summary>
        public static float Velocita(int n) => 0.80f + 0.22f * Indice(n);
        public static float Larghezza(int n) => 0.19f - 0.035f * Indice(n);
        static int Indice(int n) => Math.Max(0, Math.Min(Colpi - 1, n));

        /// <summary>Dove sta il segno (0..1) dopo 't' secondi del colpo 'n': va a destra e torna.</summary>
        public static float Segno(float t, int n)
        {
            float v = Math.Max(0f, t) * Velocita(n) % 2f;
            return v <= 1f ? v : 2f - v;
        }

        /// <summary>Il centro della zona d'oro del colpo 'n': cambia da un colpo all'altro e da un lavoro all'altro ('seme'), mai attaccato al bordo da cui il segno parte.</summary>
        public static float Centro(int seme, int n)
        {
            unchecked
            {
                uint h = (uint)seme * 2246822519u ^ (uint)(Indice(n) + 1) * 3266489917u;
                h ^= h >> 15; h *= 668265263u; h ^= h >> 13;
                return 0.32f + 0.56f * (h % 1000u) / 999f;
            }
        }

        public static bool Centrato(float segno, int seme, int n) => Math.Abs(segno - Centro(seme, n)) <= Larghezza(n) * 0.5f + 1e-5f;

        /// <summary>Il premio di una ricetta con 'centri' colpi andati a segno.</summary>
        public static Bundle Premio(RicettaDef r, int centri) => centri >= Colpi ? Bundle.One(r.prodotto, r.quanti) : centri == Colpi - 1 ? Quota(r.ingredienti, 0.2) : Bundle.Empty;

        /// <summary>Il premio di una tempra: solo materiali indietro (un grado non si regala).</summary>
        public static Bundle PremioTempra(Bundle costo, int centri) => centri >= Colpi ? Quota(costo, 0.2) : centri == Colpi - 1 ? Quota(costo, 0.1) : Bundle.Empty;

        /// <summary>La parte 'quota' di un mucchio, per difetto, risorsa per risorsa.</summary>
        public static Bundle Quota(Bundle b, double quota)
        {
            var parte = new List<KeyValuePair<string, int>>();
            foreach (var e in b) { int n = (int)Math.Floor(e.Value * quota + 1e-9); if (n > 0) parte.Add(new KeyValuePair<string, int>(e.Key, n)); }
            return new Bundle(parte);
        }
    }

    /// <summary>La commissione di un banco in un giro: il mercante cerca una risorsa e la paga meglio di quanto la comprerebbe, una volta sola.</summary>
    public sealed class Commissione
    {
        public string id, banco, risorsa, regalo, testo;
        public int quanti, oboli;
    }

    /// <summary>Il giro del mercato: si rinnova alla fine di ogni spedizione che conta (<see cref="Listino.SpedizioneConta"/>) e, nel deserto, a ogni alba. Ogni banco ha un affare (un oggetto in
    /// vendita scontato) e una commissione. Tutto dipende solo dal numero del giro: lo stesso giro da' sempre lo stesso mercato.</summary>
    public static class Giro
    {
        public const double Sconto = 0.6, Premio = 1.6;

        static uint Mescola(int giro, int banco, int sale)
        {
            unchecked
            {
                uint h = (uint)giro * 2654435761u ^ (uint)(banco + 1) * 40503u ^ (uint)sale * 1000003u;
                h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
                return h;
            }
        }

        static int IndiceBanco(BancoDef banco) { for (int i = 0; i < Listino.Banchi.Length; i++) if (Listino.Banchi[i] == banco) return i; return 0; }

        static bool InVendita(Market.Offer o) => o.Price[Risorse.Oboli] > 0;

        /// <summary>L'oggetto che il banco sconta in questo giro (null se il banco non vende niente). Mai la lettera di credito: vale punti, e i
        /// punti riportati su tornano oboli (scontata, comprarla e risalire pagherebbe).</summary>
        public static string Affare(int giro, BancoDef banco)
        {
            var vende = new List<string>();
            foreach (var o in Listino.Offerte) if (Array.IndexOf(banco.offerte, o.Id) >= 0 && InVendita(o) && o.Goods[Rifornimenti.Lettera] == 0) vende.Add(o.Id);
            return vende.Count == 0 ? null : vende[(int)(Mescola(giro, IndiceBanco(banco), 1) % (uint)vende.Count)];
        }

        public static int Scontato(int oboli) => Math.Max(1, (int)Math.Round(oboli * Sconto));

        /// <summary>Gli oboli che un banco da' per un pezzo di una risorsa quando la compra (0 se nessuno la compra).</summary>
        public static double Valore(string risorsa)
        {
            double best = 0;
            foreach (var o in Listino.Offerte) if (o.Price[risorsa] > 0 && o.Goods[Risorse.Oboli] > 0) best = Math.Max(best, o.Goods[Risorse.Oboli] / (double)o.Price[risorsa]);
            return best;
        }

        static readonly Dictionary<string, string[]> cerca = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["speziale"] = new[] { Risorse.Sangue, Risorse.Cuori, Risorse.Ossa },
            ["armaiolo"] = new[] { Risorse.Acciaio, Risorse.Brace, Risorse.Legno },
            ["ossaio"] = new[] { Risorse.Ossa, Risorse.Legno, Risorse.Acciaio },
            ["cerusico"] = new[] { Risorse.Cuori, Risorse.Sangue, Risorse.Brace },
        };
        static readonly Dictionary<string, string> regali = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["speziale"] = Rifornimenti.Acquasanta, ["armaiolo"] = Rifornimenti.Mina, ["ossaio"] = Rifornimenti.Carillon, ["cerusico"] = Rifornimenti.Acquasanta,
        };
        static readonly string[] richieste =
        {
            "{0} ne cerca {1}: paga bene, oggi.",
            Edition.T("Una confraternita ha ordinato {1}. {0} non ne ha abbastanza."),
            "{0} conta le monete due volte: {1}, subito.",
            "\"{1}\", dice {0}, \"e non chiedere per chi.\"",
        };

        /// <summary>La commissione di un banco in un giro.</summary>
        public static Commissione Richiesta(int giro, BancoDef banco)
        {
            int b = IndiceBanco(banco);
            var lista = cerca.TryGetValue(banco.id, out var l) ? l : new[] { Risorse.Ossa };
            string risorsa = lista[(int)(Mescola(giro, b, 2) % (uint)lista.Length)];
            var def = Risorse.Of(risorsa);
            int quanti = def.grado == Grado.Comune ? 20 + 10 * (int)(Mescola(giro, b, 3) % 3u) : 2 + (int)(Mescola(giro, b, 3) % 3u);
            int oboli = (int)Math.Floor(quanti * Valore(risorsa) * Premio);
            string regalo = Mescola(giro, b, 4) % 3u == 0 && regali.TryGetValue(banco.id, out var r) ? r : null;
            string quanto = quanti + " " + (quanti == 1 ? def.uno : def.nome.ToLowerInvariant());
            string testo = string.Format(richieste[(int)(Mescola(giro, b, 5) % (uint)richieste.Length)], banco.mercante, quanto);
            return new Commissione { id = "com_" + banco.id, banco = banco.id, risorsa = risorsa, quanti = quanti, oboli = oboli, regalo = regalo, testo = testo };
        }

        /// <summary>Tutte le offerte di un giro: il listino (con gli affari scontati), le commissioni (una volta sola) e le ricette dei maestri.</summary>
        public static List<Market.Offer> Offerte(int giro)
        {
            var scontate = new HashSet<string>(StringComparer.Ordinal);
            foreach (var b in Listino.Banchi) { var a = Affare(giro, b); if (a != null) scontate.Add(a); }
            var list = new List<Market.Offer>();
            foreach (var o in Listino.Offerte)
                list.Add(scontate.Contains(o.Id) ? new Market.Offer(o.Id, Bundle.One(Risorse.Oboli, Scontato(o.Price[Risorse.Oboli])), o.Goods, o.Stock) : o);
            foreach (var b in Listino.Banchi)
            {
                var c = Richiesta(giro, b);
                var paga = Bundle.One(Risorse.Oboli, c.oboli);
                if (c.regalo != null) paga = paga.Plus(Bundle.One(c.regalo, 1));
                list.Add(new Market.Offer(c.id, Bundle.One(c.risorsa, c.quanti), paga, 1));
            }
            foreach (var r in Ricette.Tutte) list.Add(new Market.Offer(r.id, r.ingredienti, Bundle.One(r.prodotto, r.quanti), r.scorta));
            return list;
        }

        public static Market Nuovo(int giro) => new Market(Offerte(giro));
    }

    /// <summary>Il progetto seguito (un'opera messa in vista) e quello che si puo' vendere senza toccare le opere ancora da fare.</summary>
    public static class Progetto
    {
        /// <summary>Quello che manca per un'opera, contando 'have'.</summary>
        public static Bundle Mancano(Bundle costo, Func<string, int> have)
        {
            var manca = new List<KeyValuePair<string, int>>();
            foreach (var e in costo) { int n = e.Value - Math.Max(0, have(e.Key)); if (n > 0) manca.Add(new KeyValuePair<string, int>(e.Key, n)); }
            return new Bundle(manca);
        }

        /// <summary>Quanta parte del costo c'e' gia' (0..1): ogni pezzo vale uno.</summary>
        public static float Avanzamento(Bundle costo, Func<string, int> have)
        {
            int tot = 0, ci = 0;
            foreach (var e in costo) { tot += e.Value; ci += Math.Min(e.Value, Math.Max(0, have(e.Key))); }
            return tot == 0 ? 1f : ci / (float)tot;
        }

        /// <summary>Quello che avanza: di ogni risorsa comune o rara, quanta ce n'e' oltre la somma dei costi delle opere ancora da costruire.</summary>
        public static Bundle Avanzo(IEnumerable<OperaDef> opere, Func<string, bool> fatta, Func<string, int> have)
        {
            var serve = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var o in opere)
            {
                if (fatta(o.id)) continue;
                foreach (var e in o.costo) serve[e.Key] = (serve.TryGetValue(e.Key, out var n) ? n : 0) + e.Value;
            }
            var avanza = new List<KeyValuePair<string, int>>();
            foreach (var r in Risorse.Tutte)
            {
                if (r.grado != Grado.Comune && r.grado != Grado.Rara) continue;
                int n = have(r.id) - (serve.TryGetValue(r.id, out var s) ? s : 0);
                if (n > 0) avanza.Add(new KeyValuePair<string, int>(r.id, n));
            }
            return new Bundle(avanza);
        }
    }
}
