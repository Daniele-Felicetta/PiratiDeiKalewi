using System;
using System.Globalization;

namespace PryingEyes
{
    /// <summary>One game, two editions: Prying Eyes, and Pirati dei Kalewi, the same game told as a story of island-ships and
    /// pirates, with nothing religious or occult in it. The edition is chosen once, when the first line is told.
    /// A line the player reads goes through <see cref="T"/> or <see cref="F"/>; its pirate wording is in <see cref="PirateText"/>,
    /// and tools/pirate_text.py finds what is not covered.</summary>
    public static class Edition
    {
        /// <summary>How a game decides, set before any of its code reads a line. Asked once, at the first line, so that it may
        /// ask the engine even when it is set before the engine is up.</summary>
        public static Func<bool> Chooser;

        static bool? pirate;

        public static bool Pirate => pirate ?? (pirate = Chooser != null && Chooser()).Value;

        public static void Use(bool value) => pirate = value;

        public static string Title => Pirate ? "PIRATI DEI KALEWI" : "PRYING EYES";

        /// <summary>A line as this edition tells it.</summary>
        public static string T(string text) => Pirate && text != null && PirateText.Lines.TryGetValue(text, out var told) ? told : text;

        /// <summary>An interpolated line, found by its composite format ("Ondata {0}") and filled with the same values.</summary>
        public static string F(FormattableString text) => Pirate && PirateText.Lines.TryGetValue(text.Format, out var told)
            ? string.Format(CultureInfo.CurrentCulture, told, text.GetArguments())
            : text.ToString();
    }
}
