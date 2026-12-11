using System;
using System.Collections.Generic;
using System.Linq;
using Production.Economy;
using PryingEyes.Cattedrale;

// The workshops of the cathedral (Rules/Cathedral/Bottega.cs): recipes, tempers, the rotating round of the market (deals and commissions) and the
// followed project. The main promise is that no round of the market lets anyone make something out of nothing.
static partial class Program
{
    const int Rounds = 600;

    static void Workshop()
    {
        var bancos = new HashSet<string>(Listino.Banchi.Select(b => b.id));
        var wrong = Ricette.Tutte.Where(r => !r.id.StartsWith("ric_") || !bancos.Contains(r.banco) || r.quanti < 1 || r.scorta < 1 || r.ingredienti.IsEmpty
            || !(Rifornimenti.Is(r.prodotto) || Risorse.Of(r.prodotto)?.grado == Grado.Rara)
            || r.ingredienti.Ids.Any(id => Risorse.Of(id) == null || (Risorse.Of(id).grado != Grado.Comune && Risorse.Of(id).grado != Grado.Rara))).Select(r => r.id).ToList();
        Check("WORKSHOP_RECIPES_VALID", wrong.Count == 0 && Ricette.Tutte.Select(r => r.id).Distinct().Count() == Ricette.Tutte.Length, wrong.Count == 0 ? Ricette.Tutte.Length + " recipes" : string.Join(",", wrong),
            "recipes belong to a stall, take common or rare materials and make a supply or a rare material");

        var dear = new List<string>();
        foreach (var r in Ricette.Tutte)
        {
            var buy = Listino.Offerte.Where(o => o.Goods[r.prodotto] > 0 && o.Price[Risorse.Oboli] > 0).Select(o => o.Price[Risorse.Oboli] / (double)o.Goods[r.prodotto]).DefaultIfEmpty(-1).Min();
            double value = r.ingredienti.Sum(e => e.Value * Giro.Valore(e.Key)) / r.quanti;
            if (buy > 0 && value > buy) dear.Add($"{r.id} materials {value:F1} > price {buy:F1}");
        }
        Check("WORKSHOP_RECIPES_WORTH_IT", dear.Count == 0, dear.Count == 0 ? "never dearer than buying" : string.Join("; ", dear), "the materials of a recipe are worth no more than buying what it makes");

        // out of nothing: for every round, the cheapest way to get a unit (buying it, or buying what a recipe needs) stays above the best price anybody pays for it
        var profit = new List<string>();
        var deals = new Dictionary<string, HashSet<string>>(); var asks = new Dictionary<string, HashSet<string>>();
        int gifts = 0, commissions = 0;
        for (int g = 0; g < Rounds && profit.Count < 5; g++)
        {
            var offers = Giro.Offerte(g);
            foreach (var r in Risorse.Tutte.Where(x => x.grado == Grado.Comune || x.grado == Grado.Rara))
            {
                double buy = offers.Where(o => o.Goods[r.id] > 0 && o.Price[Risorse.Oboli] > 0).Select(o => o.Price[Risorse.Oboli] / (double)o.Goods[r.id]).DefaultIfEmpty(double.MaxValue).Min();
                double pays = offers.Where(o => o.Price[r.id] > 0 && o.Goods[Risorse.Oboli] > 0).Select(o => o.Goods[Risorse.Oboli] / (double)o.Price[r.id]).DefaultIfEmpty(0).Max();
                if (pays >= buy) profit.Add($"round {g}: {r.id} buy {buy:F2} sold {pays:F2}");
            }
            foreach (var rec in Ricette.Tutte.Where(x => !Rifornimenti.Is(x.prodotto)))
            {
                double cost = rec.ingredienti.Sum(e => e.Value * offers.Where(o => o.Goods[e.Key] > 0 && o.Price[Risorse.Oboli] > 0).Select(o => o.Price[Risorse.Oboli] / (double)o.Goods[e.Key]).DefaultIfEmpty(double.MaxValue).Min());
                double pays = rec.quanti * offers.Where(o => o.Price[rec.prodotto] > 0 && o.Goods[Risorse.Oboli] > 0).Select(o => o.Goods[Risorse.Oboli] / (double)o.Price[rec.prodotto]).DefaultIfEmpty(0).Max();
                if (pays >= cost) profit.Add($"round {g}: {rec.id} costs {cost:F2} sold {pays:F2}");
            }
            foreach (var b in Listino.Banchi)
            {
                var deal = Giro.Affare(g, b); var ask = Giro.Richiesta(g, b);
                if (!deals.TryGetValue(b.id, out var d)) deals[b.id] = d = new HashSet<string>();
                if (!asks.TryGetValue(b.id, out var a)) asks[b.id] = a = new HashSet<string>();
                if (g < 24) { d.Add(deal ?? "-"); a.Add(ask.risorsa + ask.quanti); }
                commissions++; if (ask.regalo != null) gifts++;
                if (ask.oboli <= 0 || ask.quanti <= 0) profit.Add($"round {g}: {ask.id} asks {ask.quanti} pays {ask.oboli}");
            }
        }
        Check("WORKSHOP_NO_PROFIT_FROM_NOTHING", profit.Count == 0, profit.Count == 0 ? $"{Rounds} rounds" : string.Join("; ", profit), "no round of the market lets buying (or making) and selling again pay");
        // the credit note buys 500 points, and points come back as coins: at the base rate of a return (one every 10) and at the offertory box (one every 15) that must not pay
        var notes = new List<string>();
        for (int g = 0; g < Rounds && notes.Count < 3; g++)
        {
            var note = Giro.Offerte(g).First(o => o.Goods[Rifornimenti.Lettera] > 0 && o.Price[Risorse.Oboli] > 0);
            int back = Math.Max(Listino.OboliDaPunti(500, 10), Listino.OboliDaPunti(Listino.Elemosina, Listino.ElemosinaOgni));
            if (note.Price[Risorse.Oboli] < back) notes.Add($"round {g}: the note costs {note.Price[Risorse.Oboli]} and its points give back {back}");
        }
        Check("WORKSHOP_CREDIT_NOTE", notes.Count == 0, notes.Count == 0 ? $"never under {Listino.OboliDaPunti(500, 10)}" : string.Join("; ", notes), "a credit note is never cheaper than the coins its points turn back into");
        Check("WORKSHOP_ROUNDS_VARY", Listino.Banchi.Where(b => Giro.Affare(0, b) != null).All(b => deals[b.id].Count >= 2) && Listino.Banchi.All(b => asks[b.id].Count >= 3) && gifts > commissions / 6 && gifts < commissions / 2,
            string.Join(" ", Listino.Banchi.Select(b => $"{b.id}:{deals[b.id].Count} deals/{asks[b.id].Count} asks")) + $" gifts {gifts}/{commissions}", "deals and commissions change from round to round");
        bool same = Giro.Offerte(7).Select(o => o.Id + "|" + o.Price + "|" + o.Goods).SequenceEqual(Giro.Offerte(7).Select(o => o.Id + "|" + o.Price + "|" + o.Goods));
        Market round = null; try { round = Giro.Nuovo(3); } catch (Exception ex) { Check("WORKSHOP_ROUND_VALID", false, ex.Message, "a round is a valid market"); }
        if (round != null)
            Check("WORKSHOP_ROUND_VALID", same && Listino.Offerte.All(o => round.Exists(o.Id)) && Ricette.Tutte.All(r => round.Exists(r.id)) && Listino.Banchi.All(b => round.Exists("com_" + b.id) && round.Left("com_" + b.id) == 1),
                round.All.Count + " offers", "every round holds the price list, the recipes and one commission per stall, the same every time");

        var bad = Tempre.Tutte.Where(t => !bancos.Contains(t.banco) || t.costi.Length != Tempre.Gradi || t.richiede.Length != Tempre.Gradi
            || t.richiede.Any(w => w != null && Opere.Of(w) == null) || t.richiede[0] != null
            || t.costi.Any(c => c.Ids.Any(id => Risorse.Of(id) == null || (Risorse.Of(id).grado != Grado.Comune && Risorse.Of(id).grado != Grado.Rara)))
            || Enumerable.Range(1, Tempre.Gradi - 1).Any(i => t.costi[i].Sum(e => e.Value) <= t.costi[i - 1].Sum(e => e.Value))).Select(t => t.id).ToList();
        Check("WORKSHOP_TEMPERS_VALID", bad.Count == 0, bad.Count == 0 ? $"{Tempre.Tutte.Length} tempers" : string.Join(",", bad), "three grades, each dearer than the one before, no boss resource, the first free of any work");
        Check("WORKSHOP_TEMPERS_EFFECT", Tempre.DannoMul(0) == 1f && Math.Abs(Tempre.DannoMul(3) - 1.15f) < 1e-4f && Tempre.Vita(2) == 20f && Math.Abs(Tempre.BottinoMul(9) - 1.3f) < 1e-4f,
            $"{Tempre.DannoMul(3):F2} {Tempre.Vita(3)} {Tempre.BottinoMul(3):F2}", "+15% damage, +30 life, +30% loot at the third grade");

        // the master's stroke: the golden zone stays inside the bar, gets narrower while the mark gets faster, and every swing of the mark passes through it
        var stroke = new List<string>();
        for (int seed = 0; seed < 200 && stroke.Count < 4; seed++)
            for (int n = 0; n < Colpo.Colpi; n++)
            {
                float c = Colpo.Centro(seed, n), w = Colpo.Larghezza(n);
                bool inside = c - w * 0.5f > 0f && c + w * 0.5f < 1f;
                bool reached = false; float period = 2f / Colpo.Velocita(n);
                for (float t = 0f; t <= period && !reached; t += 1f / 240f) reached = Colpo.Centrato(Colpo.Segno(t, n), seed, n);
                if (!inside || !reached || Colpo.Centrato(c + w, seed, n)) stroke.Add($"seed {seed} stroke {n}: centre {c:F2} width {w:F2}");
            }
        bool harder = Enumerable.Range(1, Colpo.Colpi - 1).All(n => Colpo.Larghezza(n) < Colpo.Larghezza(n - 1) && Colpo.Velocita(n) > Colpo.Velocita(n - 1));
        Check("WORKSHOP_STROKE", stroke.Count == 0 && harder && Colpo.Segno(0f, 0) == 0f && Math.Abs(Colpo.Segno(1f / Colpo.Velocita(0), 0) - 1f) < 1e-4f, stroke.Count == 0 ? "200 seeds" : string.Join("; ", stroke),
            "the golden zone is reachable on every stroke and gets harder");

        var rewards = new List<string>();
        foreach (var r in Ricette.Tutte)
        {
            var three = Colpo.Premio(r, 3); var two = Colpo.Premio(r, 2);
            if (three[r.prodotto] != r.quanti || three.Ids.Count() != 1) rewards.Add(r.id + " three strokes " + three);
            if (two.Any(e => e.Value > r.ingredienti[e.Key] * 0.2 + 1e-6)) rewards.Add(r.id + " two strokes " + two);
            if (!Colpo.Premio(r, 1).IsEmpty || !Colpo.Premio(r, 0).IsEmpty) rewards.Add(r.id + " rewards a miss");
        }
        foreach (var t in Tempre.Tutte)
            foreach (var cost in t.costi)
                if (Colpo.PremioTempra(cost, 3).Any(e => e.Value > cost[e.Key] * 0.2 + 1e-6) || Colpo.PremioTempra(cost, 2).Any(e => e.Value > cost[e.Key] * 0.1 + 1e-6) || !Colpo.PremioTempra(cost, 1).IsEmpty) rewards.Add(t.id);
        // a perfect stroke makes one more piece: even so, buying the materials and selling the two pieces never pays
        for (int g = 0; g < Rounds && rewards.Count < 8; g++)
        {
            var offers = Giro.Offerte(g);
            foreach (var rec in Ricette.Tutte.Where(x => !Rifornimenti.Is(x.prodotto)))
            {
                double cost = rec.ingredienti.Sum(e => e.Value * offers.Where(o => o.Goods[e.Key] > 0 && o.Price[Risorse.Oboli] > 0).Select(o => o.Price[Risorse.Oboli] / (double)o.Goods[e.Key]).DefaultIfEmpty(double.MaxValue).Min());
                double pays = (rec.quanti + Colpo.Premio(rec, 3)[rec.prodotto]) * offers.Where(o => o.Price[rec.prodotto] > 0 && o.Goods[Risorse.Oboli] > 0).Select(o => o.Goods[Risorse.Oboli] / (double)o.Price[rec.prodotto]).DefaultIfEmpty(0).Max();
                if (pays >= cost) rewards.Add($"round {g}: {rec.id} perfect costs {cost:F2} sold {pays:F2}");
            }
        }
        Check("WORKSHOP_STROKE_REWARDS", rewards.Count == 0, rewards.Count == 0 ? "one more piece or a part back" : string.Join("; ", rewards), "a good stroke gives a little more, never more than a part back and never profit from nothing");

        var cost0 = Opere.Of("volte").costo;
        var have = new Ledger(); have.Deposit(Risorse.Legno, 30); have.Deposit(Risorse.Acciaio, 50);
        var missing = Progetto.Mancano(cost0, have.Get);
        Check("WORKSHOP_PROJECT", missing[Risorse.Legno] == cost0[Risorse.Legno] - 30 && missing[Risorse.Acciaio] == 0 && Math.Abs(Progetto.Avanzamento(cost0, have.Get) - (30 + cost0[Risorse.Acciaio]) / (float)(cost0[Risorse.Legno] + cost0[Risorse.Acciaio])) < 1e-4f,
            $"missing {missing}, {Progetto.Avanzamento(cost0, have.Get):F2}", "what a followed work still needs");
        var full = new Ledger(); foreach (var r in Risorse.Tutte) full.Deposit(r.id, 1000);
        var surplus = Progetto.Avanzo(Opere.Tutte, id => id != "volte" && id != "organo", full.Get);
        Check("WORKSHOP_SURPLUS", surplus[Risorse.Legno] == 1000 - Opere.Of("volte").costo[Risorse.Legno] - Opere.Of("organo").costo[Risorse.Legno] && surplus[Risorse.Ossa] == 1000 && surplus[Risorse.Reliquie] == 0 && surplus[Risorse.Oboli] == 0,
            surplus.ToString(), "the surplus never touches what the works still to build need, nor boss resources and coins");
    }
}
