import io
import json
import os
import struct
import subprocess
import sys
import tempfile
import unittest
import zlib
from pathlib import Path
from unittest import mock

_TOOLS_DIR = str(Path(__file__).resolve().parent)
if _TOOLS_DIR not in sys.path:
    sys.path.insert(0, _TOOLS_DIR)

import godot_kit


def _write_png(path: Path, width: int, height: int, solid: bool = False) -> None:
    """Write a minimal valid 8-bit RGB PNG using stdlib zlib."""
    rows = bytearray()
    for y in range(height):
        rows.append(0)  # filter = None
        for x in range(width):
            if solid:
                rows.extend((0, 0, 0))
            else:
                rows.extend(((x * 7 + y * 3) & 0xFF, (x * 13 + y * 5) & 0xFF, (y * 17) & 0xFF))

    def chunk(ctype: bytes, payload: bytes) -> bytes:
        crc = zlib.crc32(ctype + payload) & 0xFFFFFFFF
        return struct.pack(">I4s", len(payload), ctype) + payload + struct.pack(">I", crc)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    idat = zlib.compress(bytes(rows))
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b"")
    path.write_bytes(data)


def _build_minimal_game(root: Path) -> Path:
    """Create a synthetic repository: kit, game with its project file, one engine-free library and one rule. Returns godot/."""
    godot = root / "godot"
    files = {
        "GodotKit/Kit.cs": "namespace GodotKit { public class Kit {} }\n",
        "Libraries/Weapons/WeaponsCore.cs": "namespace Production.Weapons { public class WeaponsCore {} }\n",
        "Rules/Magic/MagicRule.cs": "namespace PryingEyes.Magic { public class MagicRule {} }\n",
        "DesertPrototype/Scripts/Main.cs": "public class Main {}\n",
        "DesertPrototype/DesertPrototype.csproj": (
            '<Project Sdk="Godot.NET.Sdk/4.7.2">\n  <ItemGroup>\n'
            '    <Compile Include="..\\Libraries\\**\\*.cs" />\n'
            '    <Compile Include="..\\Rules\\**\\*.cs" />\n'
            "  </ItemGroup>\n</Project>\n"
        ),
    }
    for name, content in files.items():
        target = godot / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(content, encoding="utf-8")
    return godot


class GodotKitBoundaryTests(unittest.TestCase):
    def test_real_godot_kit_has_no_violations(self):
        self.assertEqual(godot_kit.check_kit_boundaries(), [])

    def test_the_real_game_sources_pass(self):
        self.assertEqual(godot_kit.check_game_sources(), [])

    def test_detects_all_forbidden_tokens_and_skips_bin_obj(self):
        for token in ("PryingEyes", "DesertPrototype", "UnityEngine", "UnityEditor", "FishNet", "TMPro"):
            with self.subTest(token=token), tempfile.TemporaryDirectory() as tmp:
                kit = Path(tmp)
                (kit / "Bad.cs").write_text(f"using {token};\nclass Bad {{}}\n", encoding="utf-8")
                (kit / "bin").mkdir()
                (kit / "bin" / "Generated.cs").write_text("using UnityEngine;\n", encoding="utf-8")
                (kit / "obj").mkdir()
                (kit / "obj" / "Generated2.cs").write_text("using TMPro;\n", encoding="utf-8")
                violations = godot_kit.check_kit_boundaries(kit)
                self.assertEqual(len(violations), 1)
                self.assertIn("GODOT_KIT_FORBIDDEN_NAME", violations[0])
                self.assertIn("Bad.cs", violations[0])

    def test_ignores_comments_and_strings_including_raw_literals(self):
        src = (
            '// PryingEyes UnityEngine DesertPrototype\n'
            '/* TMPro FishNet UnityEditor */\n'
            'class Clean {\n'
            '  string a = "FishNet TMPro DesertPrototype";\n'
            '  string b = @"PryingEyes ""UnityEngine""";\n'
            '  string c = $"UnityEditor {1}";\n'
            '  string d = $@"TMPro ""DesertPrototype""";\n'
            '  string e = """\n'
            '    PryingEyes.Deserto UnityEngine TMPro\n'
            '  """;\n'
            '  string f = $"""DesertPrototype {1} FishNet""";\n'
            '  string g = """"raw """ with UnityEngine inside"""";\n'
            '}\n'
        )
        with tempfile.TemporaryDirectory() as tmp:
            kit = Path(tmp)
            (kit / "Clean.cs").write_text(src, encoding="utf-8")
            self.assertEqual(godot_kit.check_kit_boundaries(kit), [])

    def test_blank_raw_strings_preserve_lines(self):
        src = 'int x = 1;\nvar s = """line1\nPryingEyes\nline3""";\nint y = 2;\n'
        blanked = godot_kit.blank(src)
        self.assertEqual(src.count("\n"), blanked.count("\n"))
        self.assertNotIn("PryingEyes", blanked)
        self.assertIn("int x = 1;", blanked)
        self.assertIn("int y = 2;", blanked)


class GameSourcesTests(unittest.TestCase):
    def _codes(self, change) -> set[str]:
        with tempfile.TemporaryDirectory() as tmp:
            godot = _build_minimal_game(Path(tmp))
            self.assertEqual(godot_kit.check_game_sources(godot), [])
            change(godot)
            return {violation.split(":")[0] for violation in godot_kit.check_game_sources(godot)}

    def test_a_file_the_project_does_not_compile(self):
        def drop_rules(godot):
            csproj = godot / "DesertPrototype" / "DesertPrototype.csproj"
            csproj.write_text("\n".join(l for l in csproj.read_text(encoding="utf-8").splitlines() if "Rules" not in l), encoding="utf-8")
        self.assertEqual(self._codes(drop_rules), {"DESERT_UNCOMPILED_FILE"})

    def test_no_engine_in_rules_or_libraries_and_no_game_name_in_libraries(self):
        for name, source in (("Rules/Magic/Bad.cs", "using Godot;\n"), ("Libraries/Weapons/Bad.cs", "using PryingEyes;\n")):
            with self.subTest(file=name):
                codes = self._codes(lambda godot: (godot / name).write_text(source, encoding="utf-8"))
                self.assertEqual(codes, {"ENGINE_FREE_FORBIDDEN_NAME"})
        self.assertEqual(self._codes(lambda godot: (godot / "Rules/Magic/Fine.cs").write_text("using PryingEyes;\n", encoding="utf-8")), set())

    def test_a_copy_of_a_rule_in_the_game_but_not_in_build_folders(self):
        def copy_in(folder):
            def change(godot):
                target = godot / "DesertPrototype" / folder / "MagicRule.cs"
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_text("public class MagicRule {}\n", encoding="utf-8")
            return change
        self.assertEqual(self._codes(copy_in("obj")), set())
        self.assertEqual(self._codes(copy_in("Scripts")), {"GODOT_DUPLICATE_FILE", "GODOT_DUPLICATE_TYPE"})

    def test_no_unity_folder_comes_back(self):
        self.assertEqual(self._codes(lambda godot: (godot.parent / "unity").mkdir()), {"UNITY_FOLDER"})


class GodotToolchainTests(unittest.TestCase):
    def test_find_godot_binary_precedence_and_console_sibling(self):
        with tempfile.TemporaryDirectory() as tmp:
            base = Path(tmp)
            cli_gui = base / "cli" / "Godot_mono_win64.exe"
            cli_con = base / "cli" / "Godot_mono_win64_console.exe"
            env_gui = base / "env" / "Godot_env_win64.exe"
            cli_gui.parent.mkdir(parents=True)
            env_gui.parent.mkdir(parents=True)
            cli_gui.write_bytes(b"mz")
            cli_con.write_bytes(b"mz")
            env_gui.write_bytes(b"mz")

            with mock.patch.dict(os.environ, {"GODOT_BIN": str(env_gui)}, clear=False):
                self.assertEqual(godot_kit.find_godot_binary(cli_gui), cli_gui)
                self.assertEqual(godot_kit.find_godot_console_binary(cli_gui), cli_con)
                self.assertEqual(godot_kit.find_godot_binary(), env_gui)
                self.assertEqual(godot_kit.find_godot_console_binary(), env_gui)

    def test_fix_imports_writes_3d_settings_once_and_keeps_chosen_ones(self):
        with tempfile.TemporaryDirectory() as tmp:
            assets = Path(tmp)
            for name in ("Models/a_normal.png", "Models/chosen.png", "Armi/reticle.png"):
                (assets / name).parent.mkdir(parents=True, exist_ok=True)
                (assets / name).write_bytes(b"png")
            (assets / "Models/chosen.png.import").write_text("compress/mode=2\n", encoding="utf-8")
            with mock.patch("sys.stdout", io.StringIO()) as out:
                self.assertEqual(godot_kit.cmd_fix_imports(assets), 0)
                self.assertEqual(godot_kit.cmd_fix_imports(assets), 0)
            self.assertEqual(out.getvalue().split(), "import settings written: 1 import settings written: 0".split())
            written = (assets / "Models/a_normal.png.import").read_text(encoding="utf-8")
            self.assertIn("process/size_limit=1024", written)
            self.assertIn("compress/normal_map=1", written)
            self.assertEqual((assets / "Models/chosen.png.import").read_text(encoding="utf-8"), "compress/mode=2\n")
            self.assertFalse((assets / "Armi/reticle.png.import").exists())

    def test_cmd_build_offline_appdata_fallback_and_release(self):
        captured = {}

        def fake_call(cmd, cwd=None, env=None):
            captured["cmd"] = cmd
            captured["env"] = dict(env or {})
            captured["appdata_exists"] = Path(captured["env"]["APPDATA"]).is_dir()
            cfg = Path(captured["env"]["APPDATA"]) / "NuGet" / "NuGet.Config"
            captured["nuget_cfg"] = cfg.read_text(encoding="utf-8") if cfg.is_file() else ""
            return 0

        with mock.patch.object(godot_kit, "_appdata_nuget_accessible", return_value=False), \
             mock.patch.object(subprocess, "call", side_effect=fake_call):
            rc = godot_kit.cmd_build(config="Release")

        self.assertEqual(rc, 0)
        self.assertIn("--no-restore", captured["cmd"])
        self.assertIn("--disable-build-servers", captured["cmd"])
        self.assertIn("-p:UseSharedCompilation=false", captured["cmd"])
        self.assertIn("Release", captured["cmd"])
        self.assertTrue(captured["appdata_exists"])
        self.assertIn("<clear />", captured["nuget_cfg"])
        self.assertNotIn("nuget.org", captured["nuget_cfg"].lower())

    def test_prepare_builds_dir_creates_gdignore_and_cleans_stale(self):
        with tempfile.TemporaryDirectory() as tmp:
            builds = Path(tmp) / "builds"
            audit = builds / "audit"
            audit.mkdir(parents=True)
            (builds / "DesertPrototype.TMP").write_bytes(b"tmp")
            (audit / "01.png.import").write_text("x", encoding="utf-8")

            godot_kit._prepare_builds_dir(builds)
            self.assertTrue((builds / ".gdignore").is_file())
            self.assertFalse((builds / "DesertPrototype.TMP").exists())
            self.assertFalse((audit / "01.png.import").exists())

    def test_cmd_export_exe_terminates_child_only_and_reports_diagnostics(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            fake_godot = root / "Godot_console.exe"
            fake_godot.write_bytes(b"mz")
            desert_dir = root / "godot" / "DesertPrototype"
            desert_dir.mkdir(parents=True)

            fake_proc = mock.MagicMock()
            fake_proc.stdout = io.StringIO("ERROR: shader failed\n[ DONE ] other\n")
            fake_proc.wait.side_effect = [subprocess.TimeoutExpired("godot", 4), subprocess.TimeoutExpired("godot", 3), 1]

            stderr = io.StringIO()
            with mock.patch.object(godot_kit, "DESERT_PROJECT_DIR", desert_dir), \
                 mock.patch.object(godot_kit, "find_godot_console_binary", return_value=fake_godot), \
                 mock.patch.object(subprocess, "Popen", return_value=fake_proc), \
                 mock.patch("sys.stderr", stderr):
                rc = godot_kit.cmd_export_exe()

            self.assertEqual(rc, 1)
            fake_proc.terminate.assert_called_once()
            fake_proc.kill.assert_called_once()
            self.assertIn("ERROR: shader failed", stderr.getvalue())
            self.assertTrue((desert_dir / "builds" / ".gdignore").is_file())

    def test_cmd_export_exe_fails_when_an_old_assembly_is_left_next_to_the_exe(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            fake_godot = root / "Godot_console.exe"
            fake_godot.write_bytes(b"mz")
            desert_dir = root / "godot" / "DesertPrototype"
            builds = desert_dir / "builds"
            built = desert_dir / ".godot" / "mono" / "temp" / "bin" / "ExportRelease" / "win-x64"
            data = builds / "data_DesertPrototype_windows_x86_64"
            built.mkdir(parents=True)
            data.mkdir(parents=True)
            (built / "DesertPrototype.dll").write_bytes(b"new")
            (data / "DesertPrototype.dll").write_bytes(b"old")

            def fake_popen(*args, **kwargs):
                (builds / "DesertPrototype.exe").write_bytes(b"mz")
                proc = mock.MagicMock()
                proc.stdout = io.StringIO("[ DONE ] savepack\n")
                return proc

            stderr = io.StringIO()
            with mock.patch.object(godot_kit, "DESERT_PROJECT_DIR", desert_dir), \
                 mock.patch.object(godot_kit, "find_godot_console_binary", return_value=fake_godot), \
                 mock.patch.object(subprocess, "Popen", side_effect=fake_popen), \
                 mock.patch("sys.stdout", io.StringIO()), \
                 mock.patch("sys.stderr", stderr):
                self.assertEqual(godot_kit.cmd_export_exe(), 1)
            self.assertIn("DesertPrototype.dll", stderr.getvalue())

    def test_cmd_export_exe_fails_when_the_csharp_build_failed(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            fake_godot = root / "Godot_console.exe"
            fake_godot.write_bytes(b"mz")
            desert_dir = root / "godot" / "DesertPrototype"
            builds = desert_dir / "builds"
            builds.mkdir(parents=True)

            def fake_popen(*args, **kwargs):
                (builds / "DesertPrototype.exe").write_bytes(b"mz")  # Godot writes the exe anyway
                proc = mock.MagicMock()
                proc.stdout = io.StringIO("ERROR: Export .NET Project: Failed to build project.\n[ DONE ] savepack\n")
                return proc

            with mock.patch.object(godot_kit, "DESERT_PROJECT_DIR", desert_dir), \
                 mock.patch.object(godot_kit, "find_godot_console_binary", return_value=fake_godot), \
                 mock.patch.object(subprocess, "Popen", side_effect=fake_popen), \
                 mock.patch("sys.stdout", io.StringIO()), \
                 mock.patch("sys.stderr", io.StringIO()):
                self.assertEqual(godot_kit.cmd_export_exe(), 1)

    def test_cmd_audit_shots_checks_count_size_variance_and_errors(self):
        with tempfile.TemporaryDirectory() as tmp:
            desert_dir = Path(tmp) / "DesertPrototype"
            builds = desert_dir / "builds"
            audit = builds / "audit"
            audit.mkdir(parents=True)
            exe = builds / "DesertPrototype.exe"
            exe.write_bytes(b"mz")

            def fake_run_ok(*args, **kwargs):
                for i in range(7):
                    _write_png(audit / f"0{i + 1}.png", 64, 64, solid=False)
                return subprocess.CompletedProcess(args[0], 0, stdout="ok\n", stderr="")

            with mock.patch.object(godot_kit, "DESERT_PROJECT_DIR", desert_dir), \
                 mock.patch.object(subprocess, "run", side_effect=fake_run_ok):
                self.assertEqual(godot_kit.cmd_audit_shots(expected_shots=7, min_bytes=100, min_stddev=2.0), 0)

            def fake_run_solid(*args, **kwargs):
                for i in range(7):
                    _write_png(audit / f"0{i + 1}.png", 64, 64, solid=(i == 3))
                return subprocess.CompletedProcess(args[0], 0, stdout="ok\n", stderr="")

            with mock.patch.object(godot_kit, "DESERT_PROJECT_DIR", desert_dir), \
                 mock.patch.object(subprocess, "run", side_effect=fake_run_solid), \
                 mock.patch("sys.stderr", io.StringIO()):
                self.assertEqual(godot_kit.cmd_audit_shots(expected_shots=7, min_bytes=100, min_stddev=2.0), 1)

            def fake_run_err(*args, **kwargs):
                for i in range(7):
                    _write_png(audit / f"0{i + 1}.png", 64, 64, solid=False)
                return subprocess.CompletedProcess(args[0], 0, stdout="SCRIPT ERROR: NullReferenceException\n", stderr="")

            with mock.patch.object(godot_kit, "DESERT_PROJECT_DIR", desert_dir), \
                 mock.patch.object(subprocess, "run", side_effect=fake_run_err), \
                 mock.patch("sys.stderr", io.StringIO()):
                self.assertEqual(godot_kit.cmd_audit_shots(expected_shots=7, min_bytes=100, min_stddev=2.0), 1)


if __name__ == "__main__":
    unittest.main()
