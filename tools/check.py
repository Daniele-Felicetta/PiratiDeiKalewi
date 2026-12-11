#!/usr/bin/env python3
"""Every check of the project in one go: the project's boundaries, the pirate wording, the unit tests and the rule labs.
Needs Python and the .NET SDK, not Godot. Exit code 1 when anything fails.

    python tools/check.py
"""
import subprocess
import sys
import tempfile
from pathlib import Path

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parent
CATALOG = ROOT / "godot/DesertPrototype/assets/Data/weapons.json"


def labs(report):
    """Each lab and what it is asked: most take the report to write, two also the weapon list, planlab is run by the unit tests."""
    return {
        "admissionlab": [report], "combatlab": [CATALOG, report], "desertlab": ["--report", report], "economylab": [report],
        "magiclab": [report], "saveslab": [report], "survivallab": [report], "tracklab": [report], "weaponslab": [CATALOG, report],
    }


def run(name, command, cwd=ROOT):
    result = subprocess.run([str(part) for part in command], cwd=cwd, capture_output=True, encoding="utf-8", errors="replace", timeout=900)
    print(f"{'ok  ' if result.returncode == 0 else 'FAIL'} {name}", flush=True)
    if result.returncode:
        print("\n".join((result.stdout + result.stderr).splitlines()[-30:]))
    return result.returncode == 0


def main():
    passed = [
        run("project boundaries", [sys.executable, TOOLS / "godot_kit.py", "check"]),
        run("pirate wording", [sys.executable, TOOLS / "pirate_text.py", "check"]),
        run("unit tests", [sys.executable, "-m", "unittest", "discover", "-s", TOOLS, "-p", "test_*.py"]),
    ]
    with tempfile.TemporaryDirectory() as folder:
        for lab, arguments in labs(Path(folder) / "report.json").items():
            passed.append(run(lab, ["dotnet", "run", "-c", "Release", "--project", TOOLS / lab, "--", *arguments]))
    print("CHECK_PASS" if all(passed) else f"CHECK_FAIL: {passed.count(False)} of {len(passed)}")
    return 0 if all(passed) else 1


if __name__ == "__main__":
    sys.exit(main())
