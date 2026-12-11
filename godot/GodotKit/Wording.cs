using System;
using System.Globalization;

namespace GodotKit
{
    /// <summary>The words the kit puts on screen, told the game's way: the game sets <see cref="Translate"/> once at start-up, the
    /// kit asks for every line (an interpolated one by its composite format, "Wave {0}").</summary>
    public static class Wording
    {
        public static Func<string, string> Translate = text => text;

        public static string T(string text) => Translate(text);

        public static string F(FormattableString text) => string.Format(CultureInfo.CurrentCulture, Translate(text.Format), text.GetArguments());
    }
}
