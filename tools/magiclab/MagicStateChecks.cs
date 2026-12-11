using System;
using PryingEyes;

// The magic state of one player (Rules/Magic/MagicState.cs): buying and choosing, casting and paying, cooldowns, essence over time, the seals
// on the two weapons, kills, death and a new run. Every local player owns one; none is shared.
static partial class Program
{
    static MagicState Owning(uint witch = 0, uint arsenal = 0) => new MagicState { Witch = witch, Arsenal = arsenal };

    static void MagicStateChecks()
    {
        var W = Grimoire.Book.Stregoneria; var A = Grimoire.Book.Arsenale;
        var m = new MagicState();
        Check(m.Essence == MagicState.StartEssence && MagicState.StartEssence == 60f && m.EssenceMax == 100f && m.Witch == 0 && m.Arsenal == 0
              && m.SelectedSpell == -1 && m.SelectedInfusion == -1 && !m.AnySpell && !m.AnyInfusion, "A new player has 60 essence of 100 and no node");

        // Buying and choosing.
        int changed = 0; m.Changed += () => changed++;
        Check(m.Buy(W, 0) && m.HasW(0) && m.SelectedSpell == -1 && changed == 1, "Buying an outer node chooses no spell and says so once");
        Check(!m.Buy(W, 0) && changed == 1, "A node cannot be bought twice");
        Check(!m.Buy(W, 13) && !m.HasW(13), "An inner node cannot be bought before one of its outer nodes");
        Check(m.Buy(W, 12) && m.SelectedSpell == 12 && m.AnySpell, "Buying a spell chooses it");
        Check(m.Buy(A, 1) && m.Buy(A, 12) && m.SelectedInfusion == 12 && m.AnyInfusion && m.Witch == Bits(0, 12) && m.Arsenal == Bits(1, 12),
            "The two books keep their own nodes and their own choice");
        var other = new MagicState();
        Check(other.Witch == 0 && other.Arsenal == 0 && other.Essence == MagicState.StartEssence, "Another local player does not inherit nodes");
        var deep = new MagicState();
        Check(deep.Buy(W, 10) && deep.EssenceMax == 140f && deep.Essence == 100f, "Pozzo Profondo raises the reserve by 40 and fills 40 of it");

        var picker = Owning(Bits(0, 2, 4, 6, 12, 13, 14, 15, 18)); picker.SelectedSpell = 12;
        Check(!picker.Select(W, 16) && !picker.Select(W, 3) && picker.SelectedSpell == 12, "Only a bought spell can be chosen, never an outer node");
        Check(picker.Cycle(W) && picker.SelectedSpell == 13, "The next spell is the next one bought");
        picker.Select(W, 15);
        Check(picker.Cycle(W) && picker.SelectedSpell == Grimoire.Supreme, "The supreme comes after the last inner spell");
        Check(picker.Cycle(W) && picker.SelectedSpell == 12, "After the supreme the choice goes back to the first spell");
        var single = Owning(Bits(0, 12)); single.SelectedSpell = 12;
        Check(!single.Cycle(W) && single.SelectedSpell == 12, "With one spell there is nothing to change to");

        // Casting and paying.
        var none = new MagicState();
        Check(!none.CanCast(12, false, 100f, out var why) && why == "Nessuna magia" && !none.CanCast(12, true, 100f, out var whySeal)
              && whySeal == "Nessun sigillo per l'arma", "Nothing can be cast before a spell or a seal is bought");
        var caster = Owning(Bits(0, 12));
        Check(!caster.CanCast(3, false, 100f, out _) && caster.CanCast(12, false, 100f, out _), "A bought spell can be cast, an outer node cannot");
        caster.Essence = 10f;
        Check(!caster.CanCast(12, false, 100f, out why) && why == "Essenza insufficiente", "A spell cannot be cast without enough essence");
        var pact = Owning(Bits(0, 6, 12)); pact.Essence = 10f;
        Check(pact.CanCast(12, false, 40f, out _) && !pact.CanCast(12, false, 39f, out _),
            "Patto di Sangue pays the missing essence with life while 20 health would remain");
        pact.Pay(12, false, out float hpCost);
        Check(Near(hpCost, 20) && pact.Essence == 0f, "Patto di Sangue takes the missing essence from life");

        var payer = Owning(Bits(0, 12));
        payer.Pay(12, false, out hpCost);
        Check(Near(payer.Essence, 30) && hpCost == 0f && Near(payer.Cooldown(12), MagicState.SpellCooldown(12)) && Near(MagicState.SpellCooldown(12), 2.5),
            "A spell takes its essence and starts its own cooldown");
        Check(!payer.CanCast(12, false, 100f, out why) && why.StartsWith("Ancora"), "A spell cannot be cast again before its cooldown ends");
        payer.Tick(2.5f, false);
        Check(payer.Cooldown(12) == 0f && payer.CanCast(12, false, 100f, out _), "The cooldown runs out with time");

        var echo = Owning(Bits(0, 8, 12)); int free = 0;
        for (int n = 0; n < 1000; n++) { echo.Essence = 100f; echo.Pay(12, false, out _); if (echo.Essence == 100f) free++; }
        var plain = Owning(Bits(0, 12)); int plainFree = 0;
        for (int n = 0; n < 1000; n++) { plain.Essence = 100f; plain.Pay(12, false, out _); if (plain.Essence == 100f) plainFree++; }
        Console.WriteLine("  (with Eco del Rito " + free + " spells of 1000 were free)");
        Check(free > 150 && free < 250 && plainFree == 0, "Eco del Rito makes about one spell in five free, and nothing else does");

        var smith = Owning(arsenal: Bits(0, 12, 13, 14, 15, 18)); smith.Essence = 100f;
        smith.Pay(13, true, out _);
        Check(Near(smith.Essence, 60) && smith.Cooldown(13) == 0f && smith.CooldownFrac(13, true) == 0f,
            "Tracing an elemental seal costs 40 essence and has no cooldown");
        smith.Essence = 100f; smith.Pay(Grimoire.Supreme, true, out _);
        Check(Near(smith.Essence, 40) && Near(smith.Cooldown(Grimoire.Supreme), 90) && Near(smith.CooldownFrac(Grimoire.Supreme, true), 1),
            "Tracing the Arma Maledetta costs 60 essence and waits 90 s");
        smith.Tick(45f, false);
        Check(Near(smith.CooldownFrac(Grimoire.Supreme, true), 0.5), "The cooldown bar empties with time");

        // Essence over time, and the Essenza Maledetta.
        var clock = new MagicState(); clock.Essence = 0f;
        clock.Tick(1f, false);
        Check(Near(clock.Essence, 2), "Essence comes back at 2 a second");
        float before = clock.Essence;
        clock.Tick(float.NaN, false); clock.Tick(-1f, false); clock.Tick(0f, false);
        Check(clock.Essence == before, "A step of time that is not a number, negative or zero changes nothing");
        clock.Tick(1000f, false);
        Check(clock.Essence == clock.EssenceMax, "Essence never grows past the reserve");
        var core = Owning(Bits(1, 12)); core.Essence = 0f; core.StartEssenza();     // outer node 1 (range) leaves damage, cooldowns and essence alone
        bool castsFree = core.CanCast(12, false, 1f, out _);
        core.Pay(12, false, out hpCost);
        Check(castsFree && core.Essence == 0f && hpCost == 0f && Near(core.SpellDamage, 1.6) && Near(core.CooldownMult, 0.25) && Near(core.Regen(false), 6),
            "In the Essenza Maledetta spells cost nothing, cooldowns are a quarter, damage is +60% and essence comes back three times as fast");
        core.Tick(MagicState.EssenzaTime, false);
        Check(core.EssenzaLeft == 0f && core.SpellDamage == 1f && core.CooldownMult == 1f, "The Essenza Maledetta ends after its time");

        // The seals on the two weapons.
        var seals = new MagicState(); int seen = 0; seals.Changed += () => seen++;
        seals.ApplyInfusion(13, 0);
        Check(seals.InfusionOn(0) == 13 && seals.InfusionOn(1) == -1 && MagicState.InfusionTime == 45f && Near(seals.SlotInfusionLeft[0], 45),
            "An elemental seal stays on its own weapon for 45 s");
        seals.Tick(44.9f, false); bool stillOn = seals.InfusionOn(0) == 13; seals.Tick(0.2f, false);
        Check(stillOn && seals.InfusionOn(0) == -1, "A seal goes out when its time ends");
        seals.ApplyInfusion(Grimoire.Supreme, 1);
        Check(seals.CursedOn(1) && !seals.CursedOn(0) && MagicState.CursedTime == 15f && Near(seals.CursedLeft, 15), "The Arma Maledetta takes one weapon for 15 s");
        int was = seen; seals.ApplyInfusion(13, 2); seals.ApplyInfusion(13, -1);
        Check(seen == was && seals.InfusionOn(0) == -1 && seals.InfusionOn(2) == -1, "A seal for a weapon slot that does not exist is ignored");

        // Kills, death and a new run.
        var reaper = new MagicState(); reaper.Essence = 0f; reaper.OnKill();
        Check(Near(reaper.Essence, MagicState.KillEssence) && MagicState.KillEssence == 3f, "A kill gives back 3 essence");
        var full = Owning(Bits(7)); full.Essence = full.EssenceMax; full.OnKill();
        Check(full.Essence == full.EssenceMax, "A kill never fills the reserve past its top");
        var lead = Owning(arsenal: Bits(11)); lead.ApplyInfusion(14, 0); lead.ApplyInfusion(15, 1); lead.SlotInfusionLeft[1] = 59f;
        lead.OnKill();
        var noLead = new MagicState(); noLead.ApplyInfusion(14, 0); noLead.OnKill();
        Check(Near(lead.SlotInfusionLeft[0], 46.5) && Near(lead.SlotInfusionLeft[1], 60) && Near(noLead.SlotInfusionLeft[0], 45),
            "Only Clessidra di Piombo lengthens the seals with kills, and never past 60 s");
        var dying = Owning(Bits(0, 12), Bits(0, 12)); dying.SelectedSpell = 12;
        dying.ApplyInfusion(12, 0); dying.ApplyInfusion(Grimoire.Supreme, 1); dying.StartEssenza();
        dying.OnDeath();
        Check(dying.Essence == 0f && dying.InfusionOn(0) == -1 && !dying.CursedOn(1) && dying.EssenzaLeft == 0f && dying.Witch == Bits(0, 12)
              && dying.Arsenal == Bits(0, 12) && dying.SelectedSpell == 12, "Death empties the essence and puts out the seals, but keeps the nodes");
        dying.ResetRun();
        Check(dying.Witch == 0 && dying.Arsenal == 0 && dying.Essence == MagicState.StartEssence && dying.SelectedSpell == -1 && dying.SelectedInfusion == -1
              && dying.CursedSlot == -1 && dying.Cooldown(12) == 0f, "A new run starts from nothing");
    }
}
