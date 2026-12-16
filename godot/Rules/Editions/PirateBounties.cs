using System;
using System.Collections.Generic;
using PryingEyes.Characters;

namespace PryingEyes
{
    /// <summary>
    /// Captain notoriety ranks, naval trophies and per-run corsair bounties for Pirati dei Kalewi.
    /// Persisted in CharacterRecord.extras so v1 saves stay 100% backwards compatible.
    /// </summary>
    public static class PirateBounties
    {
        public const string NotorietyKey = "pirateNotoriety";
        public const string TrophiesKey = "pirateTrophies";

        public readonly struct RankDef
        {
            public readonly string Title;
            public readonly int MinNotoriety;
            public readonly float MarketDiscount;

            public RankDef(string title, int minNotoriety, float marketDiscount)
            {
                Title = title;
                MinNotoriety = minNotoriety;
                MarketDiscount = marketDiscount;
            }
        }

        public static readonly RankDef[] Ranks =
        {
            new("Mozzo", 0, 0f),
            new("Nostromo", 150, 0.05f),
            new("Corsaro", 450, 0.10f),
            new("Capitano", 1000, 0.15f),
            new("Ammiraglio delle Dune", 2000, 0.20f)
        };

        public enum BountyKind { ConquerShip, KillHaulers, KegCollateral, KillSharks, KillLookoutsOrSnipers, DigTreasure }

        public sealed class Bounty
        {
            public readonly BountyKind Kind;
            public readonly string Title;
            public readonly string Description;
            public readonly int Target;
            public readonly int Doubloons;
            public readonly int Notoriety;
            public int Progress;
            public bool Completed => Progress >= Target;

            public Bounty(BountyKind kind, string title, string description, int target, int doubloons, int notoriety)
            {
                Kind = kind;
                Title = title;
                Description = description;
                Target = Math.Max(1, target);
                Doubloons = Math.Max(0, doubloons);
                Notoriety = Math.Max(0, notoriety);
            }

            public bool Advance(int delta = 1)
            {
                if (Completed || delta <= 0) return false;
                Progress = Math.Min(Target, Progress + delta);
                return Completed;
            }
        }

        private static readonly (BountyKind kind, string title, string desc, int target, int doubloons, int notoriety)[] Pool =
        {
            (BountyKind.ConquerShip, "Abbordaggio", "Conquista o affonda 1 nave-isola nemica", 1, 120, 60),
            (BountyKind.KillHaulers, "Taglia le Cime", "Abbatti 5 tiratori alle corde", 5, 70, 35),
            (BountyKind.KegCollateral, "Polveriera", "Fai esplodere un Barilotto in mezzo alla ciurma", 1, 90, 45),
            (BountyKind.KillSharks, "Cacciatore di Dune", "Abbatti 4 Squali delle dune", 4, 80, 40),
            (BountyKind.KillLookoutsOrSnipers, "Occhio di Vedetta", "Elimina 6 Pappagalli o cecchini", 6, 75, 35),
            (BountyKind.DigTreasure, "Caccia al Tesoro", "Scava 1 forziere sepolto nel deserto", 1, 100, 50)
        };

        public static List<Bounty> PickForRun(int seed, int count = 3)
        {
            var rng = new Random(unchecked(seed * 48611 + 173));
            var indices = new List<int>(Pool.Length);
            for (int i = 0; i < Pool.Length; i++) indices.Add(i);
            int take = Math.Clamp(count, 1, Pool.Length);
            var list = new List<Bounty>(take);
            for (int i = 0; i < take; i++)
            {
                int pick = rng.Next(indices.Count);
                var p = Pool[indices[pick]];
                indices.RemoveAt(pick);
                list.Add(new Bounty(p.kind, p.title, p.desc, p.target, p.doubloons, p.notoriety));
            }
            return list;
        }

        public static RankDef RankFor(int notoriety)
        {
            RankDef best = Ranks[0];
            for (int i = 1; i < Ranks.Length; i++)
                if (notoriety >= Ranks[i].MinNotoriety) best = Ranks[i];
            return best;
        }

        public static int GetNotoriety(CharacterRecord rec) => Math.Max(0, rec?.extras?.Int(NotorietyKey) ?? 0);

        public static int AddNotoriety(CharacterRecord rec, int amount)
        {
            if (rec?.extras == null || amount <= 0) return GetNotoriety(rec);
            int next = GetNotoriety(rec) + amount;
            rec.extras.Set(NotorietyKey, next);
            return next;
        }

        public static int GetTrophies(CharacterRecord rec) => Math.Max(0, rec?.extras?.Int(TrophiesKey) ?? 0);

        public static int AddTrophy(CharacterRecord rec)
        {
            if (rec?.extras == null) return GetTrophies(rec);
            int next = GetTrophies(rec) + 1;
            rec.extras.Set(TrophiesKey, next);
            return next;
        }
    }
}
