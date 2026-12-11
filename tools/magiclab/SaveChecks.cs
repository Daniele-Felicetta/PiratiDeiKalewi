using System.Linq;
using Production.Saves;
using PryingEyes;

// What a suspended run keeps of a player's magic (MagicState.Capture and RestoreFrom, stored as RunRecord.state["magic"]): the nodes, the
// essence and the choices. Rule 14 of AGENTS.md asks that a save survive every version, so the names of the fields and a save written
// today are pinned here, and a save from another version must not buy anything unknown.
static partial class Program
{
    static void SaveChecks()
    {
        var m = Owning(Bits(0, 1, 10, 12, 13), Bits(2, 13)); m.Essence = 77.5f; m.SelectedSpell = 13; m.SelectedInfusion = 13;
        m.Pay(12, false, out _); m.ApplyInfusion(13, 0); m.StartEssenza();
        string text = m.Capture().ToJson();
        Check(new[] { "witch", "arsenal", "essence", "spell", "infusion" }.All(field => text.Contains("\"" + field + "\"")),
            "A saved magic state keeps the five field names that older saves use");
        var back = new MagicState(); int changed = 0; back.Changed += () => changed++;
        back.RestoreFrom(JsonItem.Parse(text));
        Check(back.Witch == m.Witch && back.Arsenal == m.Arsenal && Near(back.Essence, m.Essence) && back.SelectedSpell == 13 && back.SelectedInfusion == 13
              && changed > 0, "A run puts back the nodes, the essence and the choices it saved");
        Check(back.Cooldown(12) == 0f && back.InfusionOn(0) == -1 && back.EssenzaLeft == 0f, "Cooldowns and seals are not saved: they start again from zero");

        var written = new MagicState();
        written.RestoreFrom(JsonItem.Parse("{\"witch\":4097,\"arsenal\":8194,\"essence\":42.5,\"spell\":12,\"infusion\":13}"));
        Check(written.Witch == Bits(0, 12) && written.Arsenal == Bits(1, 13) && Near(written.Essence, 42.5) && written.SelectedSpell == 12
              && written.SelectedInfusion == 13, "A save written in the format of today still loads");

        var odd = JsonItem.Object().Set("witch", (1L << 19) | (1L << 3)).Set("arsenal", -5L).Set("essence", 1e9).Set("spell", 7).Set("infusion", 40);
        var strict = new MagicState(); strict.RestoreFrom(odd);
        Check(strict.Witch == Bits(3) && strict.Arsenal == 0 && strict.Essence == strict.EssenceMax && strict.SelectedSpell == -1 && strict.SelectedInfusion == -1,
            "A save from another version buys nothing unknown, keeps the essence within its limits and drops a choice that is not owned");
        var low = new MagicState(); low.RestoreFrom(JsonItem.Object().Set("essence", -3.0));
        Check(low.Essence == 0f && low.Witch == 0, "Negative essence in a save loads as none");

        var kept = Owning(Bits(0)); kept.RestoreFrom(null); kept.RestoreFrom(JsonItem.Parse("[1,2]"));
        Check(kept.Witch == Bits(0), "Something that is not a saved object changes nothing");
    }
}
