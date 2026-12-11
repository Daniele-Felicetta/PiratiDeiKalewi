#nullable enable
using System;
using PryingEyes;
using System.Collections.Generic;
using System.Linq;
using Production.Economy;
using PryingEyes.Cattedrale;

namespace DesertPrototype
{
    /// <summary>One line of a master's bench: what it says, whether it can be chosen now, and what choosing it does. A line
    /// with a blow (<see cref="Strike"/>) is first struck on the anvil; the number of good hits is handed to it.</summary>
    public sealed class WorkshopRow
    {
        public string Text = "";
        public bool Open = true;
        public Func<string>? Act;
        public Func<int, string>? Strike;
        public int Seed;
    }

    /// <summary>The market in rounds, the masters' works and tempers and the altar's candles (Unity's Fabbrica over
    /// Rules/Cathedral/Bottega.cs). A round turns at each dawn on the sand and when an expedition below has counted.</summary>
    public partial class DesertCathedralWorks
    {
        public int Round { get; private set; }
        public string Blessing { get; private set; } = "";
        private readonly List<string> _candles = new();
        private readonly Dictionary<string, int> _tempers = new(StringComparer.Ordinal);

        /// <summary>A candle was lit or went out, or a temper was struck: what they give has changed.</summary>
        public event Action? OnBoonsChanged;
        /// <summary>A player stands at a master's bench and asks for it.</summary>
        public Action<BancoDef>? BenchRequested;
        /// <summary>The work being collected for ("" none).</summary>
        public string Followed { get; private set; } = "";

        /// <summary>Follows a work, or lets it go if it was the one followed.</summary>
        public string Follow(string id)
        {
            Followed = Followed == id ? "" : id;
            Persist();
            return Followed == id ? "La segui: in alto vedi cosa manca." : "Non la segui più.";
        }

        /// <summary>The followed work and what is still missing for it, in one line.</summary>
        public string ProjectText()
        {
            var d = Followed.Length > 0 ? Opere.Of(Followed) : null;
            if (d == null || CathedralWorks.Stands(Followed)) return "";
            Bundle miss = Progetto.Mancano(d.costo, Bank.Get);
            return miss.IsEmpty ? $"{d.nome}: hai tutto, costruiscila" : $"{d.nome}: mancano {Risorse.Testo(miss)}";
        }

        private void RestoreWorkshop(DesertCathedralData record)
        {
            Round = Math.Max(0, record.Giro);
            Followed = Opere.Of(record.Progetto) != null ? record.Progetto : "";
            Blessing = Benedizioni.Of(record.Benedizione) != null ? record.Benedizione : "";
            _candles.Clear();
            _candles.AddRange(record.Ceri.Where(id => Benedizioni.Of(id) != null));
            _tempers.Clear();
            foreach (var t in record.Tempre) _tempers[t.Key] = t.Value;
        }

        private void PersistWorkshop(DesertCathedralData record)
        {
            record.Giro = Round;
            record.Progetto = Followed;
            record.Benedizione = Blessing;
            record.Ceri.Clear();
            record.Ceri.AddRange(_candles);
            record.Tempre.Clear();
            foreach (var t in _tempers) record.Tempre[t.Key] = t.Value;
        }

        // ------------------------------------------------------------------ the rounds and the candles

        /// <summary>New deals, new commissions, full shelves.</summary>
        public void NewRound()
        {
            Round++;
            CathedralMarket = Giro.Nuovo(Round);
            Persist();
        }

        /// <summary>A dawn on the sand: a new round, yesterday's candle out and three new ones on the altar.</summary>
        public void Dawn()
        {
            Blessing = "";
            _candles.Clear();
            NewRound();
            OnBoonsChanged?.Invoke();
        }

        public IReadOnlyList<string> AltarBlessings()
        {
            if (_candles.Count != 3)
            {
                var rng = new System.Random(unchecked((_record?.Spedizioni ?? 0) * 7919 + Round * 131 + 17));
                _candles.Clear();
                _candles.AddRange(Benedizioni.TreA(rng.NextDouble));
                Persist();
            }
            return _candles;
        }

        public string Bless(string id)
        {
            var b = Benedizioni.Of(id);
            if (b == null) return "";
            if (Blessing == id) return $"{b.Cero} è già acceso.";
            Blessing = id;
            Persist();
            OnBoonsChanged?.Invoke();
            return $"{b.nome}: {b.effetto}, fino all'alba.";
        }

        private float Lit(string blessing, float value) => Blessing == blessing ? value : 1f;

        // what the candle and the tempers give, on top of what the standing works give
        public float BoonDamage => Lit("furia", 1.2f) * Tempre.DannoMul(TemperGrade(Tempre.Lame));
        public float BoonHealth => (Blessing == "grazia" ? 30f : 0f) + Tempre.Vita(TemperGrade(Tempre.Cuoio));
        public float BoonLoot => Lit("raccolto", 1.5f) * Tempre.BottinoMul(TemperGrade(Tempre.Rosario));
        public float BoonDrops => Lit("provvidenza", 2f);
        public float BoonKillPoints => Lit("decima", 1.25f);
        public float BoonDoorPrice => Lit("porte", 0.7f);

        // ------------------------------------------------------------------ the masters

        public int TemperGrade(string id) => _tempers.TryGetValue(id, out int g) ? Tempre.Clamp(g) : 0;

        /// <summary>Pays the next grade of a temper; the good hits of the blow give part of the material back.</summary>
        public string Temper(string id, int hits)
        {
            var t = Tempre.Of(id);
            if (t == null) return "";
            int g = TemperGrade(id);
            if (g >= Tempre.Gradi || (t.richiede[g] != null && !CathedralWorks.Stands(t.richiede[g])) || !Bank.TryPay(t.costi[g])) return "Non ancora.";
            _tempers[id] = g + 1;
            Bundle back = Colpo.PremioTempra(t.costi[g], hits);
            if (!back.IsEmpty) Bank.Deposit(back);
            Persist();
            OnBoonsChanged?.Invoke();
            return $"{t.nome}, grado {g + 1}." + (back.IsEmpty ? "" : $" Il maestro ti rende {Risorse.Testo(back)}.");
        }

        /// <summary>A master's work: paid at the stall's price, three good hits make one piece more.</summary>
        private string Craft(RicettaDef r, int hits)
        {
            if (TryBuyMarketOffer(r.id) != Market.Check.Ok) return "Mancano gli ingredienti.";
            Bundle more = Colpo.Premio(r, hits);
            if (!more.IsEmpty) Bank.Deposit(more);
            Persist();
            return $"{r.nome}: fatto." + (more.IsEmpty ? "" : $" In più: {Risorse.Testo(more)}.");
        }

        /// <summary>What the stall would buy of what is left over beyond the costs of every work still to raise.</summary>
        private Bundle Surplus(BancoDef banco, out int oboli)
        {
            oboli = 0;
            var left = Progetto.Avanzo(Opere.Elenco, id => CathedralWorks.Stands(id), Bank.Get);
            var sold = Bundle.Empty;
            foreach (string id in banco.offerte)
            {
                if (!CathedralMarket.Exists(id)) continue;
                var o = CathedralMarket.Get(id);
                if (o.Goods[Risorse.Oboli] <= 0) continue;
                foreach (var e in o.Price)
                {
                    int lots = left[e.Key] / e.Value;
                    if (o.Stock >= 0) lots = Math.Min(lots, CathedralMarket.Left(id));
                    if (lots <= 0) continue;
                    sold = sold.Plus(Bundle.One(e.Key, lots * e.Value));
                    oboli += lots * o.Goods[Risorse.Oboli];
                }
            }
            return sold;
        }

        private string SellSurplus(BancoDef banco)
        {
            Bundle sold = Surplus(banco, out _);
            int got = 0;
            foreach (string id in banco.offerte)
            {
                if (!CathedralMarket.Exists(id)) continue;
                var o = CathedralMarket.Get(id);
                if (o.Goods[Risorse.Oboli] <= 0) continue;
                foreach (var e in o.Price)
                    for (int k = sold[e.Key] / e.Value; k > 0; k--)
                        if (TryBuyMarketOffer(id) == Market.Check.Ok) got += o.Goods[Risorse.Oboli];
            }
            return got > 0 ? Edition.F($"Venduto l'avanzo: {got} oboli.") : "Non c'è niente che avanzi.";
        }

        /// <summary>Supplies waiting in the warehouse go onto whoever stands here, as far as they can be carried.</summary>
        public void TakeSupplies()
        {
            foreach (var supply in Rifornimenti.Tutti)
            {
                if (supply.id == Rifornimenti.Mappa) continue;
                while (Bank.Get(supply.id) > 0 && CanUseSupply?.Invoke(supply.id) != false && UseSupply != null && Bank.TryWithdraw(supply.id, 1))
                    UseSupply(supply.id);
            }
        }

        /// <summary>The lines of a stall's bench, as things stand now.</summary>
        public List<WorkshopRow> BenchRows(BancoDef banco)
        {
            var rows = new List<WorkshopRow>();

            var ask = Giro.Richiesta(Round, banco);
            bool open = CathedralMarket.Exists(ask.id);
            bool done = open && CathedralMarket.Left(ask.id) == 0;
            string gift = ask.regalo != null ? $" e {Risorse.Testo(Bundle.One(ask.regalo, 1))}" : "";
            rows.Add(new WorkshopRow
            {
                Text = done ? "Commissione evasa: il mercante ne avrà un'altra al prossimo giro."
                    : Edition.F($"COMMISSIONE · {ask.testo}\nConsegna {Risorse.Testo(Bundle.One(ask.risorsa, ask.quanti))} (ne hai {Bank.Get(ask.risorsa)}): {ask.oboli} oboli{gift}"),
                Open = open && !done && Bank.Get(ask.risorsa) >= ask.quanti,
                Act = () =>
                {
                    if (TryBuyMarketOffer(ask.id) != Market.Check.Ok) return "Non ne hai abbastanza.";
                    TakeSupplies();
                    return Edition.F($"Consegnato: {ask.oboli} oboli{gift}.");
                }
            });

            foreach (var r in Ricette.Tutte)
            {
                if (r.banco != banco.id || r.prodotto == Rifornimenti.Mappa || !CathedralMarket.Exists(r.id)) continue;
                int stock = CathedralMarket.Left(r.id);
                rows.Add(new WorkshopRow
                {
                    Text = $"{r.nome.ToUpperInvariant()} · {Risorse.Testo(r.ingredienti)} → {Risorse.Testo(Bundle.One(r.prodotto, r.quanti))}" +
                           (stock == 0 ? "  (il maestro ha finito per questo giro)" : stock > 0 ? $"  (ancora {stock})" : "") + $"\n{r.testo}",
                    Open = stock != 0 && Bank.Has(r.ingredienti),
                    Seed = unchecked(Round * 31 + r.id.Length * 977 + stock),
                    Strike = hits =>
                    {
                        string told = Craft(r, hits);
                        TakeSupplies();
                        return told;
                    }
                });
            }

            foreach (var t in Tempre.Tutte)
            {
                if (t.banco != banco.id) continue;
                int g = TemperGrade(t.id);
                if (g >= Tempre.Gradi)
                {
                    rows.Add(new WorkshopRow { Text = $"{t.nome.ToUpperInvariant()} · grado massimo — {t.effetto}", Open = false });
                    continue;
                }
                string need = t.richiede[g] != null && !CathedralWorks.Stands(t.richiede[g]) ? Opere.Of(t.richiede[g])?.nome ?? t.richiede[g] : "";
                rows.Add(new WorkshopRow
                {
                    Text = $"{t.nome.ToUpperInvariant()} · grado {g} → {g + 1} — {t.effetto}\n" +
                           (need.Length > 0 ? $"Prima serve: {need}" : CostText(t.costi[g])),
                    Open = need.Length == 0 && Bank.Has(t.costi[g]),
                    Seed = unchecked(Round * 31 + g * 977 + t.id.Length),
                    Strike = hits => Temper(t.id, hits)
                });
            }

            Bundle spare = Surplus(banco, out int pays);
            if (banco.offerte.Any(id => CathedralMarket.Exists(id) && CathedralMarket.Get(id).Goods[Risorse.Oboli] > 0))
                rows.Add(new WorkshopRow
                {
                    Text = pays > 0 ? Edition.F($"VENDI L'AVANZO · {Risorse.Testo(spare)} per {pays} oboli") : "VENDI L'AVANZO · niente oltre quello che serve alle opere",
                    Open = pays > 0,
                    Act = () => SellSurplus(banco)
                });
            return rows;
        }
    }

    /// <summary>One of the three votive candles before the high altar: its flame shows while its blessing is lit.</summary>
    public partial class AltarCandleNode : Godot.Node3D
    {
        public DesertCathedralWorks Works = null!;
        public int Index;
        public Godot.Node3D Flame = null!;

        public override void _Process(double delta) => Flame.Visible = Works.Blessing == Works.AltarBlessings()[Index];
    }
}
