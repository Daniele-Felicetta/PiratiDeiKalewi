"""CLI helper for the Godot 4 .NET kit and the game.

Subcommands:
    check        Verify the kit's boundary, the engine-free code beside the game and that no Unity folder is back.
    build        Run offline `dotnet build` on godot/DesertPrototype/DesertPrototype.csproj.
    run          Launch the game with the detected Godot 4 .NET executable.
    export-glb   Export a Blender .blend file to .glb under godot/DesertPrototype/assets/.
    fix-imports  Give new textures under assets/ the import settings of 3D surfaces.
    export-exe   Export the Windows build cleanly without broad process killing (--pirati: Pirati dei Kalewi).
    audit-shots  Run the exported game with --desertshots and verify screenshots + logs.
"""

from __future__ import annotations

import argparse
import contextlib
import json
import math
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import zlib
from pathlib import Path
from typing import Iterator
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parent.parent
GODOT_KIT_DIR = ROOT / "godot" / "GodotKit"
DESERT_PROJECT_DIR = ROOT / "godot" / "DesertPrototype"
DESERT_CSPROJ = DESERT_PROJECT_DIR / "DesertPrototype.csproj"

FORBIDDEN_KIT_PATTERNS = (
    re.compile(r"\bPryingEyes\b"),
    re.compile(r"\bDesertPrototype\b"),
    re.compile(r"\bUnityEngine\b"),
    re.compile(r"\bUnityEditor\b"),
    re.compile(r"\bFishNet\b"),
    re.compile(r"\bTMPro\b"),
)

ASSETS_DIR = DESERT_PROJECT_DIR / "assets"

# Engine-free code beside the game: the rules may name the game, the libraries may not; neither knows an engine.
FORBIDDEN_RULES_PATTERNS = (
    re.compile(r"\bGodot\b"),
    re.compile(r"\bUnityEngine\b"),
    re.compile(r"\bUnityEditor\b"),
    re.compile(r"\bFishNet\b"),
    re.compile(r"\bTMPro\b"),
)
FORBIDDEN_LIBRARY_PATTERNS = FORBIDDEN_RULES_PATTERNS + (re.compile(r"\bPryingEyes\b"), re.compile(r"\bDesertPrototype\b"))

_TYPE_DECL_RE = re.compile(r"\b(?:class|struct|enum|interface)\s+([A-Za-z_]\w*)")

_SKIP_GODOT_DIRS = frozenset(("bin", "obj", ".godot", "builds", "assets"))


def _iter_cs_files(root: Path, skip_dirs: frozenset[str] = _SKIP_GODOT_DIRS) -> list[Path]:
    """Walk .cs files under root while pruning heavy/derived directories (bin, obj, .godot, builds, assets)."""
    if not root.is_dir():
        return []
    found: list[Path] = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = sorted(d for d in dirnames if d not in skip_dirs)
        for name in sorted(filenames):
            if name.endswith(".cs"):
                found.append(Path(dirpath) / name)
    return found


def _declared_types(cleaned_source: str) -> list[str]:
    types: list[str] = []
    for match in _TYPE_DECL_RE.finditer(cleaned_source):
        line_prefix = cleaned_source[cleaned_source.rfind("\n", 0, match.start()) + 1:match.start()]
        if line_prefix.rstrip().endswith((":", ",")):
            continue
        types.append(match.group(1))
    return types

_GODOT_ERROR_RE = re.compile(
    r"(?:^|\b)(?:ERROR:|SCRIPT ERROR:|Unhandled [Ee]xception|System\.\w*Exception|Exception:)",
    re.M,
)


def blank(code):
    """The code with comments, strings and characters replaced by spaces (same length, same line breaks).
    The holes of interpolated strings are code, so they stay."""
    out, n = list(code), len(code)

    def wipe(start, stop):
        for k in range(start, min(stop, n)):
            if out[k] != "\n":
                out[k] = " "

    def scan(i, in_hole):
        """Reads code from i. In a hole, returns where its closing brace is; otherwise the end."""
        depth = 0
        while i < n:
            c, two = code[i], code[i:i + 2]
            if two == "//":
                j = code.find("\n", i)
                j = n if j < 0 else j
                wipe(i, j)
            elif two == "/*":
                j = code.find("*/", i + 2)
                j = n if j < 0 else j + 2
                wipe(i, j)
            elif c in '"$@':
                j = literal(i)
            elif c == "'":
                j = i + 1
                while j < n and code[j] not in "'\n":
                    j += 2 if code[j] == "\\" else 1
                j = min(j + 1, n)
                wipe(i, j)
            else:
                if in_hole and c == "{":
                    depth += 1
                elif in_hole and c == "}":
                    if depth == 0:
                        return i
                    depth -= 1
                j = i + 1
            i = j
        return n

    def run(i, ch):
        k = i
        while k < n and code[k] == ch:
            k += 1
        return k - i

    def literal(i):
        """A string starting at i (with its $ and @ prefixes), or just the next character when there is none."""
        k, dollars, verbatim = i, 0, False
        while k < n and code[k] in "$@":
            dollars += code[k] == "$"
            verbatim |= code[k] == "@"
            k += 1
        quotes = run(k, '"')
        if quotes == 0:
            return max(k, i + 1)
        raw = quotes >= 3 and not verbatim
        j = k + (quotes if raw else 1)
        done = i                                   # everything before it is already blanked or kept
        while j < n:
            c = code[j]
            if c == '"':
                if raw:
                    length = run(j, '"')
                    j += length
                    if length >= quotes:
                        break
                    continue
                if verbatim and code[j + 1:j + 2] == '"':
                    j += 2
                    continue
                j += 1
                break
            if c == "\n" and not raw and not verbatim:
                break
            if c == "\\" and not raw and not verbatim:
                j += 2
                continue
            if c == "{" and dollars:
                braces = run(j, "{")
                if raw:
                    if braces < dollars:
                        j += braces
                        continue
                    hole = j + braces
                elif braces % 2 == 0:
                    j += braces
                    continue
                else:
                    hole = j + braces
                wipe(done, hole)
                done = scan(hole, True)
                j = done + (dollars if raw else 1)
                continue
            j += 1
        wipe(done, j)
        return min(j, n)

    scan(0, False)
    return "".join(out)


def strip_comments_and_strings(source: str) -> str:
    """Remove C# line/block comments, char literals, and string literals (including raw strings)."""
    return blank(source)


def check_kit_boundaries(kit_dir: Path = GODOT_KIT_DIR) -> list[str]:
    """Return a list of boundary violation messages for GodotKit C# files."""
    violations: list[str] = []
    if not kit_dir.is_dir():
        return [f"MISSING_KIT_DIR: {kit_dir}"]

    for cs_file in _iter_cs_files(kit_dir):
        cleaned = strip_comments_and_strings(cs_file.read_text(encoding="utf-8", errors="replace"))
        for pat in FORBIDDEN_KIT_PATTERNS:
            if pat.search(cleaned):
                rel = cs_file.relative_to(kit_dir).as_posix()
                violations.append(f"GODOT_KIT_FORBIDDEN_NAME: {rel} matches {pat.pattern}")
    return violations


def _expand_csproj_compile_includes(csproj_path: Path) -> list[tuple[str, Path]]:
    """Parse <Compile Include="..." /> items and return [(normalized_include, resolved_path), ...]."""
    tree = ElementTree.parse(csproj_path)
    out: list[tuple[str, Path]] = []
    for item in tree.iter("Compile"):
        raw = (item.get("Include") or "").replace("\\", "/")
        if not raw or "$(" in raw:
            continue
        parts = raw.split("/")
        fixed = next((idx for idx, part in enumerate(parts) if "*" in part or "?" in part), len(parts))
        base = (csproj_path.parent / "/".join(parts[:fixed])).resolve()
        if fixed == len(parts):
            out.append((raw, base))
        elif base.is_dir():
            for match in sorted(base.glob("/".join(parts[fixed:]))):
                out.append((raw, match.resolve()))
        else:
            out.append((raw, base))
    return out


def check_game_sources(godot_dir: Path = ROOT / "godot") -> list[str]:
    """The engine-free code beside the game knows no engine, the game compiles every file of it and nothing copies it.
    No Unity project may come back into the repository."""
    violations: list[str] = []
    if (godot_dir.parent / "unity").exists():
        violations.append("UNITY_FOLDER: unity/ is back; this repository holds the Godot game only")
    csproj = godot_dir / "DesertPrototype" / "DesertPrototype.csproj"
    if not csproj.is_file():
        return violations + [f"MISSING_DESERT_CSPROJ: {csproj}"]
    try:
        compiled = {path for _, path in _expand_csproj_compile_includes(csproj)}
    except (ElementTree.ParseError, OSError) as exc:
        return violations + [f"DESERT_CSPROJ_INVALID: {csproj}: {exc}"]

    names: dict[str, str] = {}
    types: dict[str, str] = {}
    for folder, patterns in (("Rules", FORBIDDEN_RULES_PATTERNS), ("Libraries", FORBIDDEN_LIBRARY_PATTERNS)):
        files = _iter_cs_files(godot_dir / folder)
        if not files:
            violations.append(f"MISSING_ENGINE_FREE_CODE: godot/{folder} holds no .cs file")
        for cs_file in files:
            rel = cs_file.relative_to(godot_dir).as_posix()
            cleaned = strip_comments_and_strings(cs_file.read_text(encoding="utf-8-sig", errors="replace"))
            for pattern in patterns:
                if pattern.search(cleaned):
                    violations.append(f"ENGINE_FREE_FORBIDDEN_NAME: {rel} matches {pattern.pattern}")
            if cs_file.resolve() not in compiled:
                violations.append(f"DESERT_UNCOMPILED_FILE: {rel}")
            names.setdefault(cs_file.name, rel)
            for name in _declared_types(cleaned):
                types.setdefault(name, rel)

    for folder in ("DesertPrototype", "GodotKit"):
        for cs_file in _iter_cs_files(godot_dir / folder):
            rel = cs_file.relative_to(godot_dir).as_posix()
            if cs_file.name in names:
                violations.append(f"GODOT_DUPLICATE_FILE: {rel} duplicates {names[cs_file.name]}")
            for name in _declared_types(strip_comments_and_strings(cs_file.read_text(encoding="utf-8-sig", errors="replace"))):
                if name in types:
                    violations.append(f"GODOT_DUPLICATE_TYPE: {rel} redeclares {name} of {types[name]}")
    return violations


def _resolve_godot_binary(godot_bin: str | Path | None = None, console: bool = False) -> Path | None:
    """Locate a Godot 4 .NET executable (GUI or console) via --godot, GODOT_BIN, PATH, or standard install folders."""
    def _pick_variant(candidate: Path) -> Path | None:
        if not candidate.is_file():
            return None
        if console and "console" not in candidate.stem.lower():
            sibling = candidate.with_name(candidate.stem + "_console" + candidate.suffix)
            if sibling.is_file():
                return sibling
        if not console and "console" in candidate.stem.lower():
            non_console = candidate.with_name(candidate.stem.replace("_console", "") + candidate.suffix)
            if non_console.is_file():
                return non_console
        return candidate

    if godot_bin is not None:
        return _pick_variant(Path(godot_bin))

    env_bin = os.environ.get("GODOT_BIN")
    if env_bin:
        picked = _pick_variant(Path(env_bin))
        if picked is not None:
            return picked

    which_names = (
        ("godot_console", "godot-mono-console", "godot", "godot4", "godot-mono")
        if console
        else ("godot", "godot4", "godot-mono")
    )
    for name in which_names:
        found = shutil.which(name)
        if found:
            picked = _pick_variant(Path(found))
            if picked is not None:
                return picked

    search_roots = [
        Path(os.environ.get("ProgramFiles", r"C:\Program Files")),
        Path(os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")),
        Path(os.environ.get("LOCALAPPDATA", "")) / "Programs",
        Path(r"C:\Tools\Godot"),
    ]
    globs = ("*Godot*mono*/Godot*mono*win64*.exe", "Godot*mono*win64*.exe")
    for root in search_roots:
        if not root.is_dir():
            continue
        candidates: list[Path] = []
        for pattern in globs:
            candidates.extend(root.glob(pattern))
        candidates = sorted(set(candidates), reverse=True)
        if console:
            for exe in candidates:
                if "console" in exe.name.lower() and exe.is_file():
                    return exe
        for exe in candidates:
            if "console" not in exe.name.lower() and exe.is_file():
                return exe
    return None


def find_godot_binary(godot_bin: str | Path | None = None) -> Path | None:
    """Locate a Godot 4 .NET GUI executable via --godot, GODOT_BIN, PATH, or standard install folders."""
    return _resolve_godot_binary(godot_bin=godot_bin, console=False)


def find_godot_console_binary(godot_bin: str | Path | None = None) -> Path | None:
    """Locate a Godot 4 .NET console executable, falling back to the GUI binary."""
    return _resolve_godot_binary(godot_bin=godot_bin, console=True)


def _appdata_nuget_accessible(appdata: str | None) -> bool:
    """Check whether APPDATA/NuGet/NuGet.Config can be probed/read without PermissionError."""
    if not appdata:
        return False
    base = Path(appdata)
    nuget_dir = base / "NuGet"
    cfg = nuget_dir / "NuGet.Config"
    try:
        try:
            cfg.stat()
            with cfg.open("rb") as handle:
                handle.read(1)
            return True
        except FileNotFoundError:
            pass
        try:
            list(nuget_dir.iterdir())
            return True
        except FileNotFoundError:
            pass
        list(base.iterdir())
        return os.access(base, os.W_OK)
    except OSError:
        return False


@contextlib.contextmanager
def _dotnet_offline_env(base_env: dict[str, str] | None = None) -> Iterator[dict[str, str]]:
    """Yield an environment with writable APPDATA (when sandboxed), preserved USERPROFILE, and offline-only NuGet cache."""
    env = dict(base_env if base_env is not None else os.environ)
    env.setdefault("DOTNET_NOLOGO", "1")
    env.setdefault("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
    env["DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER"] = "1"

    user_profile = env.get("USERPROFILE") or str(Path.home())
    env["USERPROFILE"] = user_profile
    local_nuget = Path(user_profile) / ".nuget" / "packages"
    if local_nuget.is_dir():
        env.setdefault("NUGET_PACKAGES", str(local_nuget))

    temp_dir: Path | None = None
    if not _appdata_nuget_accessible(env.get("APPDATA")):
        temp_dir = Path(tempfile.mkdtemp(prefix="godot_kit_appdata_"))
        nuget_dir = temp_dir / "NuGet"
        nuget_dir.mkdir(parents=True, exist_ok=True)
        sources_xml = "<clear />"
        if local_nuget.is_dir():
            sources_xml += f'\n    <add key="local-cache" value="{local_nuget}" />'
        (nuget_dir / "NuGet.Config").write_text(
            f'<?xml version="1.0" encoding="utf-8"?>\n'
            f"<configuration>\n"
            f"  <packageSources>\n"
            f"    {sources_xml}\n"
            f"  </packageSources>\n"
            f"</configuration>\n",
            encoding="utf-8",
        )
        env["APPDATA"] = str(temp_dir)
    try:
        yield env
    finally:
        if temp_dir is not None:
            shutil.rmtree(temp_dir, ignore_errors=True)


def _prepare_builds_dir(builds_dir: Path) -> None:
    """Create builds/.gdignore before any Godot launch and clean stale temp/import files."""
    builds_dir.mkdir(parents=True, exist_ok=True)
    (builds_dir / ".gdignore").touch(exist_ok=True)
    for pattern in ("*.TMP", "*.tmp"):
        for stale in builds_dir.glob(pattern):
            try:
                stale.unlink()
            except OSError:
                pass
    audit_dir = builds_dir / "audit"
    if audit_dir.is_dir():
        for stale_imp in audit_dir.glob("*.import"):
            try:
                stale_imp.unlink()
            except OSError:
                pass


def cmd_check() -> int:
    violations = check_kit_boundaries() + check_game_sources()
    if violations:
        for v in violations:
            print(v, file=sys.stderr)
        return 1
    print("GodotKit boundary & engine-free code check: OK")
    return 0


def cmd_build(no_restore: bool = True, config: str = "Debug") -> int:
    """Build DesertPrototype (and GodotKit) offline without build servers."""
    cmd = [
        "dotnet",
        "build",
        str(DESERT_CSPROJ),
        "-c",
        config,
        "--disable-build-servers",
        "-p:UseSharedCompilation=false",
    ]
    if no_restore:
        cmd.append("--no-restore")
    else:
        local_cache = Path(os.environ.get("USERPROFILE") or str(Path.home())) / ".nuget" / "packages"
        if local_cache.is_dir():
            cmd.extend(["--source", str(local_cache)])
    with _dotnet_offline_env() as env:
        return subprocess.call(cmd, cwd=ROOT, env=env)


def cmd_run(headless: bool = False, godot_bin: str | Path | None = None) -> int:
    godot = find_godot_binary(godot_bin)
    if godot is None:
        print(
            "Godot 4 .NET executable not found. Set GODOT_BIN, pass --godot, or install Godot 4 .NET.",
            file=sys.stderr,
        )
        return 1
    _prepare_builds_dir(DESERT_PROJECT_DIR / "builds")
    cmd = [str(godot), "--path", str(DESERT_PROJECT_DIR)]
    if headless:
        cmd.append("--headless")
    with _dotnet_offline_env() as env:
        return subprocess.call(cmd, cwd=ROOT, env=env)


def cmd_export_glb(source_blend: Path, out_dir: Path | None = None) -> int:
    """Export a Blender .blend file to .glb under godot/DesertPrototype/assets/."""
    blender = shutil.which("blender")
    if not blender:
        print("Blender executable not found on PATH.", file=sys.stderr)
        return 1
    if not source_blend.is_file():
        print(f"Source .blend not found: {source_blend}", file=sys.stderr)
        return 1
    target_dir = out_dir or (DESERT_PROJECT_DIR / "assets")
    target_dir.mkdir(parents=True, exist_ok=True)
    out_glb = target_dir / (source_blend.stem + ".glb")
    expr = (
        f"import bpy; bpy.ops.export_scene.gltf("
        f"filepath=r'{out_glb}', export_format='GLB', export_apply=True)"
    )
    return subprocess.call([blender, "--background", str(source_blend), "--python-expr", expr], cwd=ROOT)


def _write_texture_import(texture: Path, size_limit: int) -> None:
    """Import settings for a texture seen on 3D surfaces (VRAM compressed, mipmaps), unless Godot has some of its own.
    Godot's untouched defaults (lossless, no mipmaps) are replaced: without mipmaps a tiled stone or sand shimmers."""
    sidecar = Path(str(texture) + ".import")
    if sidecar.is_file():
        current = sidecar.read_text(encoding="utf-8", errors="replace")
        needs_compress = "compress/mode=0" in current and ("mipmaps/generate=false" in current or '"vram_texture": false' in current)
        if not needs_compress:
            m = re.search(r"process/size_limit=(\d+)", current)
            if m and (int(m.group(1)) == 0 or int(m.group(1)) > size_limit):
                updated = re.sub(r"process/size_limit=\d+", f"process/size_limit={size_limit}", current)
                sidecar.write_text(updated, encoding="utf-8")
            return
    params = ["compress/mode=2", "mipmaps/generate=true", f"process/size_limit={size_limit}", "detect_3d/compress_to=0"]
    if texture.stem.endswith("_normal"):
        params.append("compress/normal_map=1")
    if "_mask" in texture.stem:
        params.append("process/fix_alpha_border=false")  # a mask's alpha is data, not transparency
    lines =["[remap]", "", 'importer="texture"', 'type="CompressedTexture2D"', "", "[params]", "", *params, ""]
    sidecar.write_text("\n".join(lines), encoding="utf-8")


def cmd_fix_imports(assets: Path = ASSETS_DIR) -> int:
    """Textures without import settings (or with Godot's untouched ones) get those of 3D surfaces; others stay as they are."""
    written = 0
    for folder, size_limit in (("Models", 512), ("Textures", 1024), ("Deserto", 1024)):
        for texture in sorted((assets / folder).rglob("*")):
            if texture.suffix.lower() not in (".png", ".jpg", ".jpeg"):
                continue
            sidecar = Path(str(texture) + ".import")
            before = sidecar.read_bytes() if sidecar.is_file() else None
            _write_texture_import(texture, size_limit)
            written += (sidecar.read_bytes() if sidecar.is_file() else None) != before
    print(f"import settings written: {written}")
    return 0


def _stale_assemblies(builds_dir: Path) -> list[str]:
    """Assemblies next to the exe that differ from the ones just published (a copy cut short or a file in use)."""
    built = DESERT_PROJECT_DIR / ".godot" / "mono" / "temp" / "bin" / "ExportRelease" / "win-x64"
    return sorted(
        dll.name
        for data in builds_dir.glob("data_*")
        for dll in built.glob("*.dll")
        if (data / dll.name).is_file() and (data / dll.name).read_bytes() != dll.read_bytes()
    )


def _edition(pirati: bool) -> tuple[str, Path]:
    """The export preset of an edition and its exe. Pirati dei Kalewi is the same project with the feature "pirati"."""
    builds = DESERT_PROJECT_DIR / "builds"
    if pirati:
        return "Pirati dei Kalewi", builds / "pirati" / "PiratiDeiKalewi.exe"
    return "Windows Desktop", builds / "DesertPrototype.exe"


def cmd_export_exe(godot_bin: str | Path | None = None, config: str = "Release", pirati: bool = False) -> int:
    """Export the game cleanly, terminating only the spawned Godot child after savepack."""
    godot = find_godot_console_binary(godot_bin)
    if godot is None:
        print("Godot 4 .NET executable not found.", file=sys.stderr)
        return 1

    preset, exe_path = _edition(pirati)
    builds_dir = exe_path.parent
    _prepare_builds_dir(DESERT_PROJECT_DIR / "builds")
    _prepare_builds_dir(builds_dir)

    cmd = [
        str(godot),
        "--headless",
        "--path",
        str(DESERT_PROJECT_DIR),
        "--export-release",
        preset,
        exe_path.relative_to(DESERT_PROJECT_DIR).as_posix(),
    ]
    captured_lines: list[str] = []
    saw_done = False
    build_failed = False

    with _dotnet_offline_env() as env:
        if config:
            env.setdefault("GODOT_DOTNET_CONFIG", config)
        proc = subprocess.Popen(
            cmd,
            cwd=ROOT,
            env=env,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            errors="replace",
        )
        assert proc.stdout is not None
        for line in proc.stdout:
            captured_lines.append(line)
            # A failed C# build still reaches savepack and writes an exe with the previous code.
            build_failed = build_failed or "Failed to build project" in line
            if "ERROR:" in line or "savepack" in line or "dotnet_publish_project" in line:
                print(line, end="", flush=True)
            # Godot colours this line when it can: without stripping the codes the match fails and the export hangs.
            if "[ DONE ] savepack" in re.sub(r"\x1b\[[0-9;]*m", "", line):
                saw_done = True
                break
        try:
            proc.stdout.close()
        except OSError:
            pass
        try:
            # Godot still copies the .NET assemblies after savepack: stopping it here ships the previous code.
            proc.wait(timeout=120)
        except subprocess.TimeoutExpired:
            proc.terminate()
            try:
                proc.wait(timeout=3)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait(timeout=3)

    stale = _stale_assemblies(builds_dir)
    if stale:
        print(f"The export kept old assemblies ({', '.join(stale)}): run it again with the game closed.", file=sys.stderr)
        return 1
    if saw_done and not build_failed and exe_path.is_file():
        print(f"Exported: {exe_path} ({exe_path.stat().st_size} bytes)", flush=True)
        return 0

    if build_failed:
        print("The C# build failed: do not trust the exe. `dotnet build` shows the errors.", file=sys.stderr)
    else:
        print("Export did not finish savepack cleanly.", file=sys.stderr)
    if captured_lines:
        print("--- Export diagnostics (tail) ---", file=sys.stderr)
        for line in captured_lines[-80:]:
            print(line, end="", file=sys.stderr)
    return 1


def _paeth_predictor(a: int, b: int, c: int) -> int:
    p = a + b - c
    pa = abs(p - a)
    pb = abs(p - b)
    pc = abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    if pb <= pc:
        return b
    return c


def _inspect_png(path: Path) -> tuple[int, int, float]:
    """Decode an 8-bit PNG using stdlib only and return (width, height, max_channel_stddev)."""
    data = path.read_bytes()
    if len(data) < 24 or data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"Not a valid PNG signature: {path}")

    pos = 8
    width = height = bit_depth = color_type = 0
    idat_parts: list[bytes] = []
    while pos + 8 <= len(data):
        length, ctype = struct.unpack(">I4s", data[pos:pos + 8])
        pos += 8
        if pos + length + 4 > len(data):
            raise ValueError(f"Truncated PNG chunk {ctype!r}: {path}")
        payload = data[pos:pos + length]
        pos += length + 4
        if ctype == b"IHDR":
            width, height, bit_depth, color_type, _, _, _ = struct.unpack(">IIBBBBB", payload)
        elif ctype == b"IDAT":
            idat_parts.append(payload)
        elif ctype == b"IEND":
            break

    if width <= 0 or height <= 0 or bit_depth != 8:
        raise ValueError(f"Unsupported PNG format ({width}x{height}, depth={bit_depth}): {path}")

    channels = {0: 1, 2: 3, 4: 2, 6: 4}.get(color_type)
    if channels is None:
        raise ValueError(f"Unsupported PNG color_type={color_type}: {path}")

    raw = zlib.decompress(b"".join(idat_parts))
    stride = width * channels
    expected_len = height * (1 + stride)
    if len(raw) < expected_len:
        raise ValueError(f"Incomplete PNG image data: {path}")

    prev = bytearray(stride)
    rgb_channels = min(3, channels)
    sums = [0.0] * rgb_channels
    sq_sums = [0.0] * rgb_channels
    samples = 0
    row_step = max(1, height // 128)
    col_step = max(1, width // 128)

    offset = 0
    for y in range(height):
        flt = raw[offset]
        row = bytearray(raw[offset + 1:offset + 1 + stride])
        offset += 1 + stride
        if flt == 1:
            for i in range(channels, stride):
                row[i] = (row[i] + row[i - channels]) & 0xFF
        elif flt == 2:
            for i in range(stride):
                row[i] = (row[i] + prev[i]) & 0xFF
        elif flt == 3:
            for i in range(stride):
                left = row[i - channels] if i >= channels else 0
                row[i] = (row[i] + ((left + prev[i]) >> 1)) & 0xFF
        elif flt == 4:
            for i in range(stride):
                left = row[i - channels] if i >= channels else 0
                up_left = prev[i - channels] if i >= channels else 0
                row[i] = (row[i] + _paeth_predictor(left, prev[i], up_left)) & 0xFF
        elif flt != 0:
            raise ValueError(f"Unknown PNG filter {flt}: {path}")

        if y % row_step == 0:
            for x in range(0, width, col_step):
                base = x * channels
                for c in range(rgb_channels):
                    val = row[base + c]
                    sums[c] += val
                    sq_sums[c] += val * val
                samples += 1
        prev = row

    if samples == 0:
        return width, height, 0.0
    max_std = 0.0
    for c in range(rgb_channels):
        mean = sums[c] / samples
        var = max(0.0, (sq_sums[c] / samples) - mean * mean)
        max_std = max(max_std, math.sqrt(var))
    return width, height, max_std


def _hidden_window():
    """Start the game with its window hidden, so a screenshot run never shows on the desktop.

    --headless is no use here: it renders nothing. A hidden window still renders on the GPU.
    """
    if os.name != "nt":
        return None
    info = subprocess.STARTUPINFO()
    info.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    info.wShowWindow = subprocess.SW_HIDE
    return info


def cmd_audit_shots(
    expected_shots: int = 10,
    min_bytes: int = 1024,
    min_stddev: float = 2.0,
    pirati: bool = False,
) -> int:
    """Run the exported game with --desertshots and verify PNG count, size, pixel variance, and error-free logs."""
    exe = _edition(pirati)[1]
    builds_dir = exe.parent
    if not exe.is_file():
        print(f"Executable not found: {exe}. Run `python tools/godot_kit.py export-exe` first.", file=sys.stderr)
        return 1

    _prepare_builds_dir(builds_dir)
    audit_dir = builds_dir / "audit"
    audit_dir.mkdir(parents=True, exist_ok=True)
    for old in audit_dir.glob("*.png"):
        old.unlink()

    proc = subprocess.run(
        [str(exe), "--audio-driver", "Dummy", "--desertshots"],  # automated runs must be silent
        cwd=builds_dir,
        startupinfo=_hidden_window(),
        capture_output=True,
        text=True,
        errors="replace",
        timeout=90,
    )
    output = (proc.stdout or "") + "\n" + (proc.stderr or "")
    shots = sorted(audit_dir.glob("*.png"))
    print(f"Audit exit={proc.returncode}, screenshots={len(shots)}: {[p.name for p in shots]}")

    errors = [ln for ln in output.splitlines() if _GODOT_ERROR_RE.search(ln)]
    if errors:
        for ln in errors[:20]:
            print(ln, file=sys.stderr)
        return 1
    if proc.returncode != 0:
        print(f"Audit executable exited with non-zero code {proc.returncode}", file=sys.stderr)
        return 1
    if len(shots) < expected_shots:
        print(f"Expected at least {expected_shots} screenshots, found {len(shots)}.", file=sys.stderr)
        return 1

    for shot in shots:
        size = shot.stat().st_size
        if size < min_bytes:
            print(f"Screenshot too small ({size} < {min_bytes} bytes): {shot.name}", file=sys.stderr)
            return 1
        try:
            width, height, std = _inspect_png(shot)
        except ValueError as exc:
            print(f"Invalid PNG screenshot {shot.name}: {exc}", file=sys.stderr)
            return 1
        if std < min_stddev:
            print(
                f"Screenshot appears solid/blank ({width}x{height}, stddev={std:.2f} < {min_stddev:.2f}): {shot.name}",
                file=sys.stderr,
            )
            return 1

    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Godot 4 .NET kit and DesertPrototype helper")
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("check", help="Check the kit boundary and the engine-free code")

    p_build = sub.add_parser("build", help="Build DesertPrototype (and GodotKit) offline")
    p_build.add_argument(
        "--no-restore",
        dest="no_restore",
        action="store_true",
        default=True,
        help="Pass --no-restore to dotnet build (default: enabled, strictly offline)",
    )
    p_build.add_argument("-c", "--configuration", default="Debug", choices=("Debug", "Release"), help="Build configuration")

    p_run = sub.add_parser("run", help="Launch DesertPrototype in Godot 4 .NET")
    p_run.add_argument("--headless", action="store_true", help="Run Godot in headless mode")
    p_run.add_argument("--godot", type=Path, default=None, help="Explicit path to Godot 4 .NET executable")

    p_glb = sub.add_parser("export-glb", help="Export a Blender .blend file to .glb for Godot")
    p_glb.add_argument("blend", type=Path, help="Path to the source .blend file")

    sub.add_parser("fix-imports", help="Write the 3D import settings of new textures under assets/")

    p_exp = sub.add_parser("export-exe", help="Export Windows DesertPrototype.exe cleanly")
    p_exp.add_argument("--pirati", action="store_true", help="Export Pirati dei Kalewi (builds/pirati/PiratiDeiKalewi.exe)")
    p_exp.add_argument("--godot", type=Path, default=None, help="Explicit path to Godot 4 .NET executable")
    p_exp.add_argument("-c", "--configuration", default="Release", choices=("Debug", "Release"), help="Export build configuration")

    p_audit = sub.add_parser("audit-shots", help="Run DesertPrototype.exe --desertshots and verify screenshots + logs")
    p_audit.add_argument("--pirati", action="store_true", help="Audit Pirati dei Kalewi")
    p_audit.add_argument("--expected-shots", type=int, default=10, help="Minimum expected PNG screenshots (default: 10, the audit's list)")
    p_audit.add_argument("--min-bytes", type=int, default=1024, help="Minimum valid PNG file size in bytes (default: 1024)")
    p_audit.add_argument("--min-stddev", type=float, default=2.0, help="Minimum RGB pixel stddev to reject solid frames")

    args = parser.parse_args(argv)
    if args.command == "check":
        return cmd_check()
    if args.command == "build":
        return cmd_build(no_restore=args.no_restore, config=args.configuration)
    if args.command == "run":
        return cmd_run(headless=args.headless, godot_bin=args.godot)
    if args.command == "export-glb":
        return cmd_export_glb(args.blend)
    if args.command == "fix-imports":
        return cmd_fix_imports()
    if args.command == "export-exe":
        return cmd_export_exe(godot_bin=args.godot, config=args.configuration, pirati=args.pirati)
    if args.command == "audit-shots":
        return cmd_audit_shots(
            expected_shots=args.expected_shots,
            min_bytes=args.min_bytes,
            min_stddev=args.min_stddev,
            pirati=args.pirati,
        )
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
