"""The Italian the player reads is written with real accents: "è", "più", "già", never "e'", "piu'", "gia'" (and "perché", "né" with the
acute one). Reads the string literals of the game's scripts and engine-free rules; comments, tests, logs and developer diagnostics are not
shown to anyone playing and are left alone. Hermetic: only the sources of the repository."""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
GAME = ROOT / "godot"
# the apostrophes Italian really writes after a vowel: words cut short ("un po'", "a mo' di", "va'", "di'")
CUT_SHORT = {"po", "mo", "va", "fa", "sta", "da", "di", "be"}
WRONG_ACCENT = re.compile(r"(?i)\b(?:\w*chè|nè|sè)\b")


def literals(source):
    """(line, text) of every string literal of a C# source. Comments and char literals are skipped; the holes of an interpolated string
    are code, read like the rest."""
    found = []
    i, line, end = 0, 1, len(source)

    def code(in_hole):
        nonlocal i, line
        depth = 0
        while i < end:
            c = source[i]
            if source.startswith("//", i):
                j = source.find("\n", i)
                i = end if j < 0 else j
            elif source.startswith("/*", i):
                j = source.find("*/", i + 2)
                j = end if j < 0 else j + 2
                line += source.count("\n", i, j)
                i = j
            elif c == "'":
                i += 1
                while i < end and source[i] not in "'\n":
                    i += 2 if source[i] == "\\" else 1
                if i < end and source[i] == "'":
                    i += 1
            elif c == '"':
                prefix = source[max(0, i - 2):i]
                string("@" in prefix, "$" in prefix)
            elif in_hole and c == "}" and depth == 0:
                return
            else:
                if in_hole and c in "{}":
                    depth += 1 if c == "{" else -1
                line += c == "\n"
                i += 1

    def string(verbatim, interpolated):
        nonlocal i, line
        first, text = line, []
        i += 1
        while i < end:
            c = source[i]
            if c == '"':
                if verbatim and source.startswith('""', i):
                    text.append('"')
                    i += 2
                    continue
                i += 1
                break
            if c == "\\" and not verbatim:
                escaped = source[i + 1:i + 2]
                text.append(escaped if escaped in "'\"\\" else " ")          # "\nÈ" is a new line and È, not the word "nÈ"
                i += 2
            elif interpolated and source.startswith("{{", i):
                text.append("{")
                i += 2
            elif interpolated and c == "{":
                i += 1
                code(True)
                i += 1
                text.append("{}")
            elif c == "\n" and not verbatim:
                break
            else:
                line += c == "\n"
                text.append(c)
                i += 1
        found.append((first, "".join(text)))

    code(False)
    return found


def apostrophes_for_accents(text):
    """The words of a text that end in a vowel and an apostrophe standing for the accent. An elision ("l'uscita") and the closing mark of
    a quotation ('Via!') are not that."""
    words, quoting = [], False
    for mark in re.finditer("'", text):
        k = mark.start()
        before, after = text[k - 1:k], text[k + 1:k + 2]
        if not before.isalpha():
            quoting = not quoting and after.isalnum()
        elif after.isalpha():
            continue
        elif quoting:
            quoting = False
        else:
            word = re.search(r"[^\W\d_]+$", text[:k]).group(0)
            if word[-1] in "aeiouAEIOU" and word.lower() not in CUT_SHORT:
                words.append(word + "'")
    return words


def player_sources():
    for folder in ("DesertPrototype/Scripts", "GodotKit", "Rules"):
        for path in sorted((GAME / folder).rglob("*.cs")):
            if "Testing" not in path.parts and not path.name.endswith("Test.cs") and "Test." not in path.name:
                yield path


def developer_line(path, line):
    if any(mark in line for mark in ("GD.Print", "GD.Push", "[PryingEyes]", "BotLine(")):
        return True
    return path.parent.name == "Plan" and ("faults.Add(" in line or "why = " in line)          # the validators of a floor plan


class PlayerTextTest(unittest.TestCase):
    def test_accents_are_real_letters(self):
        wrong, read = [], 0
        for path in player_sources():
            source = path.read_text(encoding="utf-8-sig")
            lines = source.split("\n")
            for number, text in literals(source):
                read += 1
                words = apostrophes_for_accents(text) + WRONG_ACCENT.findall(text)
                if words and not developer_line(path, lines[number - 1]):
                    wrong.append(f"{path.relative_to(ROOT).as_posix()}:{number}: {', '.join(words)} in \"{text[:90]}\"")
        self.assertGreater(read, 1000, "no sources read: has the game moved?")
        self.assertEqual([], wrong, "write the accented letter (è, à, ù, ò, ì, é) in what the player reads:\n" + "\n".join(wrong))

    def test_what_counts(self):
        sample = "\n".join([
            "// il commento puo' restare cosi'",
            "var a = \"L'uscita e' li'\"; /* piu' */ var q = '\"';",
            "var b = $\"{who.Replace(\"x\", \"citta'\")} puo' {{ok}} {n:F1}\";",
            "var c = \"un po' di 'Via!' e della 'moto nuova' gia'\";",
            "var d = @\"E' \"\"qui\"\"",
            "perchè\";",
        ])
        read = literals(sample)
        self.assertEqual(["e'", "li'", "citta'", "puo'", "gia'", "E'"], [w for _, text in read for w in apostrophes_for_accents(text)])
        self.assertEqual(["perchè"], [w for _, text in read for w in WRONG_ACCENT.findall(text)])
        self.assertEqual(5, read[-1][0], "a string that spans lines is reported where it starts")


if __name__ == "__main__":
    unittest.main()
