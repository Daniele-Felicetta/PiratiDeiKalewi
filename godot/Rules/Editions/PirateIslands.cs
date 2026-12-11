using System;
using PryingEyes.Characters;

namespace PryingEyes
{
    /// <summary>The islands a captain of Pirati dei Kalewi can sail: the same island with its own life and its own sails.
    /// The choice changes only what is seen, and lives in the character's file under 'extras', so no file already written
    /// changes its meaning and the other edition keeps it without reading it.</summary>
    public static class PirateIslands
    {
        public const string ExtrasKey = "pirateIsland";

        public static readonly string[] Ids = { "palme", "corallo", "funghi" };
        public static readonly string[] Names = { "Isola delle Palme", "Isola del Corallo", "Isola dei Funghi" };
        public static readonly string[] Blurbs =
        {
            "Palme, erba e fiori che di notte fanno luce. Vele chiare.",
            "Alberi di corallo rosso cresciuti sulla roccia. Vele rosse.",
            "Funghi alti tre volte un uomo, che brillano al buio. Vele nere."
        };

        /// <summary>Which island the character sails: the first one when the file says nothing it knows.</summary>
        public static int Of(CharacterRecord rec) => Math.Max(0, Array.IndexOf(Ids, rec?.extras?.Str(ExtrasKey) ?? ""));

        public static void Choose(CharacterRecord rec, int island)
        {
            if (rec?.extras == null) return;
            rec.extras.Set(ExtrasKey, Ids[Math.Max(0, Math.Min(Ids.Length - 1, island))]);
        }
    }
}
