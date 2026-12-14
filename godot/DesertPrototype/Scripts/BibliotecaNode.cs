#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using Production.Economy;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    public partial class BibliotecaNode : Node3D
    {
        public const float RenewDelaySeconds = 45f;
        public const float HoldRange = 5f;   // the books wait while someone is this close (Unity)

        // Names and effects from Unity's Perks.All. PassiDiCenere and Velo are left out as in Unity's desert:
        // there is no stealth here, whoever has noticed you hunts you.
        public static readonly PerkOffer[] Catalog =
        {
            new(PerkId.PelleDiPietra, Edition.T("Il Libro della Pietra"), Edition.T("Pelle di pietra"), "+50% di vita", new Color(0.90f, 0.46f, 0.30f)),
            new(PerkId.ManiSvelte, Edition.T("Il Libro delle Dita"), "Mani svelte", "ricarichi il 40% più in fretta", new Color(0.40f, 0.66f, 1.00f)),
            new(PerkId.DoppioColpo, Edition.T("Il Libro del Doppio"), "Doppio colpo", "cadenza di fuoco +33%", new Color(0.98f, 0.80f, 0.30f)),
            new(PerkId.Rinascita, Edition.T("Il Libro della Fenice"), Edition.T("Rinascita"), Edition.T("una rinascita al giorno, sul posto"), new Color(0.46f, 0.88f, 0.52f)),
            new(PerkId.SeteDiSangue, Edition.T("Il Libro del Sangue"), Edition.T("Sete di sangue"), "le uccisioni col coltello ti curano", new Color(0.92f, 0.20f, 0.24f)),
            new(PerkId.Occhio, Edition.T("Il Libro dell'Occhio"), Edition.T("Occhio della Torre"), "testa ×1,25; [G] vedi i nemici nei muri", new Color(0.30f, 0.90f, 0.78f))
        };

        public static string NameOf(PerkId id)
        {
            foreach (PerkOffer offer in Catalog)
                if (offer.Id == id) return offer.Name;
            return id.ToString();
        }

        public readonly List<BookStandNode> Stands = new();
        public bool Chosen { get; private set; }
        private float _renewCountdown = -1f;
        private Node3D? _viewer;
        private PlayerPerks _perks = null!;
        private Func<Vector3, bool>? _someoneNear;
        private Func<PerkId, bool>? _everyoneHas;

        public static BibliotecaNode Place(Node3D parent, Vector3 pos, bool alongX, Node3D? viewer, PlayerPerks perks,
            Func<Vector3, bool>? someoneNear = null, Func<PerkId, bool>? everyoneHas = null)
        {
            var lib = new BibliotecaNode
            {
                Name = Edition.T("Biblioteca"),
                Position = pos,
                _viewer = viewer,
                _perks = perks,
                _someoneNear = someoneNear,
                _everyoneHas = everyoneHas
            };
            parent.AddChild(lib);

            const float spacing = 1.75f;
            var offers = lib.PickOffers(3);
            for (int i = 0; i < offers.Count; i++)
            {
                float off = (i - (offers.Count - 1) * 0.5f) * spacing;
                Vector3 lp = alongX ? new Vector3(off, 0f, 0f) : new Vector3(0f, 0f, off);
                lib.Stands.Add(BookStandNode.Create(lib, lp, offers[i], i * 1.4f));
            }
            return lib;
        }

        public void OnStandBought(BookStandNode taken)
        {
            Chosen = true;
            _renewCountdown = RenewDelaySeconds;
            for (int i = 0; i < Stands.Count; i++)
            {
                if (Stands[i] == taken) Stands[i].Take();
                else Stands[i].Seal();
            }
        }

        public void RenewNow()
        {
            Chosen = false;
            _renewCountdown = -1f;
            var offers = PickOffers(Stands.Count);
            for (int i = 0; i < Stands.Count && i < offers.Count; i++)
                Stands[i].SetOffer(offers[i]);
        }

        public override void _Process(double delta)
        {
            if (_renewCountdown < 0f) return;
            if (_someoneNear?.Invoke(GlobalPosition) ?? (_viewer != null && IsInstanceValid(_viewer) && _viewer.GlobalPosition.DistanceTo(GlobalPosition) < HoldRange))
                return;

            _renewCountdown -= (float)delta;
            if (_renewCountdown <= 0f)
                RenewNow();
        }

        private List<PerkOffer> PickOffers(int count)
        {
            var pool = new List<PerkOffer>();
            for (int i = 0; i < Catalog.Length; i++)
            {
                if (!(_everyoneHas?.Invoke(Catalog[i].Id) ?? _perks.Has(Catalog[i].Id))) pool.Add(Catalog[i]);
            }
            if (pool.Count == 0) pool.AddRange(Catalog);
            int seed = unchecked((int)Time.GetTicksMsec() ^ (Stands.Count * 97));
            var rng = new Rng(seed);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            if (pool.Count > count) pool.RemoveRange(count, pool.Count - count);
            return pool;
        }
    }
}
