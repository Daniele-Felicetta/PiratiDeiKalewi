"""The floor generator against its committed fingerprint, run for real: in co-op every player builds the floor from the seed, so a plan
must not move by accident."""
import json
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
FIXTURE = ROOT / "tools/fixtures/plan-fingerprint.json"
UPDATE = "dotnet run --project tools/planlab -c Release -- fingerprint --update tools/fixtures/plan-fingerprint.json"


def plans(path):
    return {f"{p['layout']} seed {p['seed']} floor {p['floor']}": p["sha256"] for p in json.loads(path.read_text(encoding="utf-8"))["plans"]}


class PlanFingerprint(unittest.TestCase):
    def test_the_floors_are_the_ones_of_the_fixture(self):
        with tempfile.TemporaryDirectory() as folder:
            report = Path(folder) / "plan.json"
            lab = subprocess.run(["dotnet", "run", "-c", "Release", "--project", str(ROOT / "tools/planlab"), "--", "fingerprint", "--report", str(report)],
                                 cwd=ROOT, capture_output=True, encoding="utf-8", errors="replace", timeout=600)
            self.assertTrue(report.is_file(), lab.stdout[-2000:] + lab.stderr[-2000:])
            self.assertEqual(plans(FIXTURE), plans(report), f"the floors changed: if on purpose, run `{UPDATE}` and commit the fixture")


if __name__ == "__main__":
    unittest.main()
