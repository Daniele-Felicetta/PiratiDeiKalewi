using System.Linq;
using System.Text.RegularExpressions;
using PryingEyes;

// What the open book tells the player against what the game does: the titles and tier texts of the two books, the essence written on each
// spell, and the number written on each node whose effect MagicState carries (Rules/Magic/MagicState.cs keeps all of them, so the hooks in
// Weapon, PlayerController and MagicCaster only ask). Effects whose numbers live in the caster or the weapon (how much a spell slows, how
// often a shot explodes) are checked here only for being switched on.
static partial class Program
{
    static void BookTextChecks()
    {
        var W = Grimoire.Book.Stregoneria; var A = Grimoire.Book.Arsenale;
        var allTiers = new[] { Grimoire.Tier.Esterno, Grimoire.Tier.Interno, Grimoire.Tier.Supremo };
        foreach (var book in Books)
            Check(!string.IsNullOrWhiteSpace(Grimoire.Title(book)) && Grimoire.Subtitle(book).Contains(Grimoire.Count.ToString())
                  && allTiers.All(t => !string.IsNullOrWhiteSpace(Grimoire.TierName(book, t)) && !string.IsNullOrWhiteSpace(Grimoire.TierText(book, t))),
                "A book has a title, a subtitle that counts its nineteen nodes, and a name and a text for each tier");

        var witch = Grimoire.Of(W); var arsenal = Grimoire.Of(A);
        for (int i = Grimoire.FirstInner; i < Grimoire.Supreme; i++)
        {
            var written = Regex.Match(witch[i].effect, @"\((\d+)(?: di essenza)?\)$");
            Check(written.Success && int.Parse(written.Groups[1].Value) == (int)MagicState.SpellCost(i), "The essence written on a spell is the essence it costs");
        }

        var bare = new MagicState();
        Check(bare.SpellDamage == 1f && bare.SpellRange == 1f && bare.CooldownMult == 1f && bare.CastSpeed == 1f && !bare.SpellSlows && !bare.BloodPact
              && !bare.Echo && bare.DamageTakenMult == 1f && bare.SpreadMult == 1f && bare.ExecuteMult(0.1f) == 1f && bare.ExtraPierce == 0
              && bare.ImpactMult == 1f && bare.RateMult == 1f && !bare.Detonation && !bare.GhostAmmo && bare.MagMult == 1f && bare.HandlingMult == 1f
              && !bare.AutoReload && bare.RecoilMult == 1f && !bare.KillsExtend, "With no node every effect is neutral");

        void Says(Grimoire.Node node, bool holds) => Check(holds, node.name + " does what its node says");
        Says(witch[0], Near(Owning(Bits(0)).SpellDamage, 1.25));                                    // le magie fanno il 25% di danno in piu'
        Says(witch[1], Near(Owning(Bits(1)).SpellRange, 1.35));                                     // gittata e raggio delle magie +35%
        Says(witch[2], Near(Owning(Bits(2)).CooldownMult, 0.7));                                    // i tempi di recupero delle magie -30%
        Says(witch[3], Near(Owning(Bits(3)).CastSpeed, 1.25));                                      // la mano compie i gesti il 25% piu' in fretta
        Says(witch[4], Owning(Bits(4)).SpellSlows);                                                 // chi e' colpito da una magia rallenta
        var roots = Owning(Bits(5));
        Says(witch[5], Near(roots.Regen(true), 2 * MagicState.BaseRegen) && Near(roots.Regen(false), MagicState.BaseRegen));   // fermo, il doppio
        Says(witch[6], Owning(Bits(6)).BloodPact);                                                  // paghi il resto con la vita
        Says(witch[7], Near(Owning(Bits(7)).KillGain, MagicState.KillEssence + 5));                 // ogni uccisione 5 di essenza in piu'
        Says(witch[8], Owning(Bits(8)).Echo);                                                       // una magia su cinque (the share: magic state)
        var skin = Owning(Bits(0, 9, 12)); skin.Pay(12, false, out _);
        Says(witch[9], Near(skin.DamageTakenMult, 0.65) && Near(skin.RuneLeft, 2.5));              // 35% di danno in meno per 2,5 s
        Says(witch[10], Near(Owning(Bits(10)).EssenceMax, MagicState.BaseMax + 40));                // essenza massima +40
        Says(witch[11], Near(Owning(Bits(11)).Regen(false), MagicState.BaseRegen * 1.6));           // l'essenza torna il 60% piu' in fretta
        var core = Owning(Bits(1, 12)); core.Essence = 0f; core.StartEssenza();     // outer node 1 (range) leaves damage, cooldowns and essence alone
        Says(witch[18], Near(core.EssenzaLeft, 12) && core.CanCast(12, false, 1f, out _) && Near(core.SpellDamage, 1.6)
                        && Near(core.Regen(false), 3 * MagicState.BaseRegen));                      // per 12 s non costano, +60% danno, ti rigeneri

        Says(arsenal[0], Near(Owning(arsenal: Bits(0)).SpreadMult, 0.7));                           // dispersione dei colpi -30%
        var grace = Owning(arsenal: Bits(1));
        Says(arsenal[1], Near(grace.ExecuteMult(0.3f), 1.4) && grace.ExecuteMult(0.5f) == 1f);     // +40% a chi ha meno di un terzo della vita
        Says(arsenal[2], Owning(arsenal: Bits(2)).ExtraPierce == 1);                                // attraversano un nemico in piu'
        Says(arsenal[3], Near(Owning(arsenal: Bits(3)).ImpactMult, 1.15));                          // +15% di danno
        Says(arsenal[4], Near(Owning(arsenal: Bits(4)).RateMult, 1.12));                            // cadenza di fuoco +12%
        Says(arsenal[5], Owning(arsenal: Bits(5)).Detonation);                                      // un colpo su sedici esplode
        Says(arsenal[6], Owning(arsenal: Bits(6)).GhostAmmo);                                       // un colpo su otto non consuma munizioni
        Says(arsenal[7], Near(Owning(arsenal: Bits(7)).MagMult, 1.25));                             // caricatori piu' capienti del 25%
        Says(arsenal[8], Near(Owning(arsenal: Bits(8)).HandlingMult, 1.2));                         // mira e ricarica piu' rapide del 20%
        Says(arsenal[9], Owning(arsenal: Bits(9)).AutoReload);                                      // l'arma nella fondina si ricarica da sola
        Says(arsenal[10], Near(Owning(arsenal: Bits(10)).RecoilMult, 0.7));                         // rinculo -30%
        var lead = Owning(arsenal: Bits(11)); lead.ApplyInfusion(13, 0); lead.OnKill();
        Says(arsenal[11], Near(lead.SlotInfusionLeft[0], MagicState.InfusionTime + 1.5));           // ogni uccisione allunga il sigillo di 1,5 s
        var cursed = new MagicState(); cursed.ApplyInfusion(Grimoire.Supreme, 0);
        Says(arsenal[18], cursed.CursedOn(0) && Near(cursed.CursedLeft, 15));                       // per 15 s
    }
}
