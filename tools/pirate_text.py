#!/usr/bin/env python3
"""Pirati dei Kalewi: the pirate edition's wording and its check (docs/game/pirates.md). Standard library only.

A line the player reads goes through Edition.T("...") or Edition.F($"...") (Wording in the Godot kit), and its pirate
version is in Rules/Editions/PirateText.cs. This tool finds the religious or occult lines that are not covered.

    python tools/pirate_text.py report          what is not covered yet, file by file
    python tools/pirate_text.py wrap            wraps the lines that already have a pirate version
    python tools/pirate_text.py check           exit 1 when something is not covered (the unit test runs the same check)

tools/pirate_allow.txt lists the lines that stay as they are (internal names): `path|text` or `*|text`, the text in
quotes when it begins or ends with a space.
"""
import io
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
GODOT = ROOT / "godot"
TABLE = GODOT / "Rules/Editions/PirateText.cs"
WEAPONS = GODOT / "DesertPrototype/assets/Data/weapons.json"
ALLOW = ROOT / "tools/pirate_allow.txt"

# Word beginnings that mark a religious or occult line. "campana" is left out: a ship has one too.
STEMS = r"""monac monaster abate abati abbazi cattedral chies catacomb altar crocifiss crocefiss croce croci acquasant acqua[ ]santa
sant[oaie]\b san\b sacr reliqui benedi preghier pregar prega\b rosari cero\b ceri\b cardinal vescov flagell penitent martir angel
arcang serafin trinit apocal profet profez pellegrin confession organo coro\b navat battist chiostr nartec presbiter sacrestia sagrato vetrat
rosone pulpit abside frate\b frati\b prete sacerdot eretic inquisi esorc peccat vangel bibbia salm[oi]\b salteri vespr dio\b divin
cristo madonna consacr offert obol elemosin decima provvidenz grazia liturg incens turibol espiaz redenz paradiso purgator infern
miracol voto\b voti\b votiv ossari sepolc cripta cripte sarcofag mausole tomba\b tombe\b cimiter bara\b bare\b campanil
magi maledi maledett demon diavol strega stregh stregoner negromant necro runa\b rune\b rito\b riti\b ritual sigill pentacol
pentagram dodecaedr grimori incantesim incantat evoc patto spettr fantasm arcan mistic tarocch occult anima\b anime\b spirit
vampir misericordia pieta pietà vigilia veglia veglie processione gloria eremita predicator cappellan cappella cappelle orifiamm
cimbalo vesper bordone malleus calice battesim tonaca saio\b chierich ostia\b sudario purific confratern conte\b profan dannat dannazion idol calvari""".split()
# the d-pad of a controller is a "croce" in Italian: not a cross
DPAD = re.compile(r"(?i)frecce o croce|croce (direzionale|su|giù|sinistra|destra|sx|dx|a destra|a sinistra|in su|in giù|o stick|o levetta)|croce e altro|croce:|croce /|#croce")
BANNED_WORDS = re.compile(r"(?i)(?<![A-Za-zÀ-ÿ])(?:" + "|".join(STEMS).replace("[ ]", " ") + ")")

def banned(text):
    return BANNED_WORDS.search(DPAD.sub("", text))


SKIP_FILE = re.compile(r"(Test|Tests|Probe|Probes|Shots|Review|Bot|ProbeBody)(\.[A-Za-z0-9]+)?\.cs$|(Test|Probe)\.[A-Za-z0-9.]+\.cs$|/Editor/|/Testing/|/Editions/|/\.godot/|/obj/|/bin/")
# lines that write logs and reports, not what the player reads
LOG_LINE = re.compile(r"GD\.Print|GD\.Push|\bRequire\(|Debug\.Log|\blog\.Add\b|TestRun\.|\bReport\(|\bCheck(Eq)?\(|Assert|StartupTrace|Console\.Write|throw new|Exception\(|Debug\.Break")
# what comes right before an internal name (object, asset, comparison, switch label)
INTERNAL_BEFORE = re.compile(r"(new GameObject\(|\.name\s*=|\.Find\(|Resources\.Load(All)?(<[^>]*>)?\(|Shader\.Find\(|\bcase\s|==|!=|\.Equals\(|\.StartsWith\(|\.Contains\()\s*$")
# the game's own code asks Edition; the Godot kit, which knows no game, asks its Wording hook
WRAPPERS = ("Edition.T(", "Edition.F(", "Wording.T(", "Wording.F(")


# ---------------------------------------------------------------- C# string literals
ESCAPES = {"n": "\n", "t": "\t", "r": "\r", "0": "\0", "\\": "\\", '"': '"', "'": "'", "a": "\a", "b": "\b", "f": "\f", "v": "\v"}


class Literal:
    def __init__(self, start, end, interpolated, key):
        self.start, self.end, self.interpolated, self.key = start, end, interpolated, key


def _string_at(text, i):
    j = i
    while j < len(text) and text[j] in "@$":
        j += 1
    return j < len(text) and text[j] == '"' and j - i <= 2


def literals(text):
    """Every string literal of a C# source. `key` is its text, or for an interpolated string the composite format that
    FormattableString.Format gives ("Ondata {0}")."""
    found = []

    def skip_char(i):
        i += 1
        while text[i] != "'":
            i += 2 if text[i] == "\\" else 1
        return i + 1

    def string(i):
        start = i
        prefix = ""
        while text[i] in "@$":
            prefix += text[i]
            i += 1
        verbatim, interpolated = "@" in prefix, "$" in prefix
        i += 1
        out, holes = [], 0
        while True:
            c = text[i]
            if c == '"':
                if verbatim and text[i + 1:i + 2] == '"':
                    out.append('"')
                    i += 2
                    continue
                break
            if c == "\\" and not verbatim:
                e = text[i + 1]
                if e == "u":
                    out.append(chr(int(text[i + 2:i + 6], 16)))
                    i += 6
                else:
                    out.append(ESCAPES.get(e, "\\" + e))
                    i += 2
                continue
            if interpolated and c in "{}" and text[i + 1:i + 2] == c:
                out.append(c + c)
                i += 2
                continue
            if interpolated and c == "{":
                spec, i = hole(i + 1)
                out.append("{%d%s}" % (holes, spec))
                holes += 1
                continue
            out.append(c)
            i += 1
        found.append(Literal(start, i + 1, interpolated, "".join(out)))
        return i + 1

    def hole(i):
        depth = 0
        while True:
            c = text[i]
            if _string_at(text, i):
                i = string(i)
                continue
            if c == "'":
                i = skip_char(i)
                continue
            if c in "([{":
                depth += 1
            elif c in ")]":
                depth -= 1
            elif c == "}":
                if depth == 0:
                    return "", i + 1
                depth -= 1
            elif depth == 0 and c in ":," and text[i + 1:i + 2] != ":" and text[i - 1] != ":":
                j = text.index("}", i)
                return text[i:j], j + 1
            i += 1

    i = 0
    while i < len(text):
        if text.startswith("//", i):
            j = text.find("\n", i)
            i = len(text) if j < 0 else j
        elif text.startswith("/*", i):
            i = text.index("*/", i + 2) + 2
        elif text[i] == "'":
            i = skip_char(i)
        elif _string_at(text, i):
            i = string(i)
        else:
            i += 1
    return sorted(found, key=lambda l: l.start)


# ---------------------------------------------------------------- the table, the allow list, the sources
def read(path):
    with io.open(path, encoding="utf-8-sig", newline="") as f:
        return f.read()


def table_lines(path=TABLE):
    """{original: pirate} as PirateText.cs writes it: pairs of literals in `{ "original", "pirate" },`."""
    if not path.is_file():
        return {}
    text = read(path)
    found = literals(text)
    pairs, duplicates = {}, []
    k = 0
    while k + 1 < len(found):
        a, b = found[k], found[k + 1]
        if text[:a.start].rstrip().endswith("{") and text[a.end:b.start].strip() == ",":
            if a.key in pairs:
                duplicates.append(a.key)
            pairs[a.key] = b.key
            k += 2
        else:
            k += 1
    if duplicates:
        raise SystemExit("PirateText.cs: the same original twice: " + "; ".join(duplicates))
    return pairs


def allow_list(path=ALLOW):
    allowed = set()
    if path.is_file():
        for line in read(path).splitlines():
            if line.strip() and not line.startswith("#"):
                where, _, what = line.partition("|")
                if len(what) >= 2 and what[0] == what[-1] == '"':
                    what = what[1:-1]
                allowed.add((where.strip(), what.replace("\\n", "\n")))
    return allowed


def sources():
    """(name, path) of what can put words on the screen: the rules (named "Rules/..."), the game's scripts and the kit
    (named "godot/..."). The libraries know no game and write nothing of their own."""
    seen = {path.relative_to(GODOT).as_posix(): path for path in (GODOT / "Rules").rglob("*.cs")}
    for folder in ("DesertPrototype", "GodotKit"):
        for path in (GODOT / folder).rglob("*.cs"):
            seen[path.relative_to(ROOT).as_posix()] = path
    for name in sorted(seen):
        if not SKIP_FILE.search("/" + name):
            yield name, seen[name]


def scan(files=None):
    """(name, path, text, literal, line number, wrapped) for every literal the player could read."""
    for rel, path in (sources() if files is None else files):
        text = read(path)
        for lit in literals(text):
            line_start = text.rfind("\n", 0, lit.start) + 1
            line_end = text.find("\n", lit.start)
            line = text[line_start:len(text) if line_end < 0 else line_end]
            before = text[line_start:lit.start]
            wrapped = before.rstrip().endswith(WRAPPERS)
            if not wrapped:
                if LOG_LINE.search(line) or INTERNAL_BEFORE.search(before) or line.lstrip().startswith("["):
                    continue
                if lit.key.startswith(("res://", "user://")):
                    continue
                if re.fullmatch(r"[a-z0-9_./\\\-]*", lit.key) or (re.fullmatch(r"[A-Za-z0-9_./\\\-]+", lit.key) and re.search(r"[_./\\]", lit.key)):
                    continue
            yield rel, path, text, lit, text.count("\n", 0, lit.start) + 1, wrapped


def weapon_texts(path=WEAPONS):
    data = json.loads(read(path))
    return [value for w in data["weapons"] for value in (w["definition"]["name"], w["definition"].get("cls", "")) if value]


def findings(files=None, table=None, allowed=None, weapons=None):
    """What would show a religious or occult line in the pirate edition: (code, where, text)."""
    table = table_lines() if table is None else table
    allowed = allow_list() if allowed is None else allowed
    out = []
    for rel, _, _, lit, line, wrapped in scan(files):
        where = f"{rel}:{line}"
        if wrapped:
            if lit.key not in table:
                if banned(lit.key):
                    out.append(("PIRATE_LINE_MISSING", where, lit.key))
        elif banned(lit.key) and (rel, lit.key) not in allowed and ("*", lit.key) not in allowed:
            out.append(("LINE_NOT_WRAPPED", where, lit.key))
    for text in (weapon_texts() if weapons is None else weapons):
        if banned(text) and text not in table:
            out.append(("PIRATE_LINE_MISSING", "assets/Data/weapons.json", text))
    used = set(weapon_texts() if weapons is None else weapons)
    for _, path in (sources() if files is None else files):
        used.update(lit.key for lit in literals(read(path)))
    for original, pirate in table.items():
        if original not in used:
            out.append(("PIRATE_LINE_UNUSED", "Rules/Editions/PirateText.cs", original))
        if banned(pirate) and ("*", pirate) not in allowed:
            out.append(("PIRATE_LINE_BANNED", "Rules/Editions/PirateText.cs", pirate))
        if sorted(re.findall(r"(?<!\{)\{(\d+)", original)) != sorted(re.findall(r"(?<!\{)\{(\d+)", pirate)):
            out.append(("PIRATE_LINE_PLACEHOLDERS", "Rules/Editions/PirateText.cs", pirate))
    return out


def wrap():
    """Puts Edition.T / Edition.F around every literal that has a pirate version and is not on the allow list."""
    table, allowed = table_lines(), allow_list()
    edits = {}
    for rel, path, text, lit, line, wrapped in scan():
        if not wrapped and lit.key in table and (rel, lit.key) not in allowed and ("*", lit.key) not in allowed:
            edits.setdefault(path, []).append(lit)
    total = 0
    for path, lits in edits.items():
        text = read(path)
        for lit in sorted(lits, key=lambda l: l.start, reverse=True):
            owner = "Wording" if "GodotKit" in path.parts else "Edition"
            call = f"{owner}.F(" if lit.interpolated and "{" in lit.key else f"{owner}.T("
            text = text[:lit.start] + call + text[lit.start:lit.end] + ")" + text[lit.end:]
            total += 1
        # a constant cannot be computed
        text = re.sub(r"\bconst string(\s+\w+\s*=\s*(?:Edition|Wording)\.[TF]\()", r"static readonly string\1", text)
        if path.suffix == ".cs" and "GodotKit" not in path.parts and "Edition." in text and not re.search(r"namespace PryingEyes|using PryingEyes;", text):
            text = re.sub(r"^(using [^\n]*\n)", r"\1using PryingEyes;\n", text, count=1, flags=re.M)
        with io.open(path, "w", encoding="utf-8-sig" if path.read_bytes().startswith(b"\xef\xbb\xbf") else "utf-8", newline="") as f:
            f.write(text)
        print(f"{path.name}: {len(lits)}")
    print("wrapped:", total)


def main(argv):
    mode = argv[0] if argv else "check"
    if mode == "wrap":
        wrap()
        return 0
    found = findings()
    if mode == "report":
        last = None
        for code, where, text in sorted(found, key=lambda f: (f[1].split(":")[0], int(f[1].split(":")[1]) if ":" in f[1] else 0)):
            name = where.split(":")[0]
            if name != last:
                print("\n==", name)
                last = name
            print(f"{where.split(':')[-1] if ':' in where else '-'}: {json.dumps(text, ensure_ascii=False)}" + ("" if code == "LINE_NOT_WRAPPED" else f"   [{code}]"))
        print(f"\n{len(found)} lines")
    else:
        for code, where, text in found:
            print(f"{code} {where}: {json.dumps(text, ensure_ascii=False)}")
        print("PIRATE_TEXT_PASS" if not found else f"PIRATE_TEXT_FAIL {len(found)}")
    return 1 if found and mode == "check" else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main(sys.argv[1:]))
