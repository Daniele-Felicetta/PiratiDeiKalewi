import json
import re
import sys
import unittest
from pathlib import Path
from xml.etree import ElementTree

_TOOLS_DIR = Path(__file__).resolve().parent
_ROOT = _TOOLS_DIR.parent
if str(_TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(_TOOLS_DIR))

import godot_kit

GODOT_DIR = _ROOT / "godot"
KIT_DIR = GODOT_DIR / "GodotKit"
DESERT_DIR = GODOT_DIR / "DesertPrototype"
SCRIPTS_DIR = DESERT_DIR / "Scripts"
SHADERS_DIR = DESERT_DIR / "Shaders"
ASSETS_DIR = DESERT_DIR / "assets"

REQUIRED_SHADERS = {
    "desert_sand.gdshader": ("spatial", ("fragment", "vertex")),
    "desert_sky.gdshader": ("sky", ("sky",)),
    "desert_lake.gdshader": ("spatial", ("fragment", "vertex")),
    "lake_underwater.gdshader": ("spatial", ("fragment", "vertex")),
    "desert_prop.gdshader": ("spatial", ("fragment", "vertex")),
    "desert_track.gdshader": ("spatial", ("fragment", "vertex")),
    "desert_print.gdshader": ("spatial", ("fragment", "vertex")),
    "desert_grade.gdshader": ("canvas_item", ("fragment",)),
}

SHADER_ROLE_MAP = {
    "Sky": "desert_sky.gdshader",
    "Terrain": "desert_sand.gdshader",
    "Lake": "desert_lake.gdshader",
    "Underwater": "lake_underwater.gdshader",
    "Prop": "desert_prop.gdshader",
    "Track": "desert_track.gdshader",
    "Print": "desert_print.gdshader",
}

FORBIDDEN_CS_APIS = (
    ("Process.Start / ProcessStartInfo", re.compile(r"\b(?:Process\.Start|ProcessStartInfo)\b")),
    ("UnsafeDeserialization", re.compile(r"\b(?:BinaryFormatter|SoapFormatter|NetDataContractSerializer|TypeNameHandling)\b")),
    ("DynamicCodeLoad", re.compile(r"\b(?:NativeLibrary\.Load|LoadLibrary|Assembly\.Load(?:From|File)?|CSharpCodeProvider)\b")),
    ("NetworkDownloadClient", re.compile(r"\b(?:HttpClient|WebClient|WebRequest)\b")),
    ("TaskkillCommand", re.compile(r"\btaskkill\b", re.I)),
)

FORBIDDEN_TOOL_TOKENS = (
    ("curl", re.compile(r"\bcurl\b", re.I)),
    ("wget", re.compile(r"\bwget\b", re.I)),
    ("Invoke-WebRequest", re.compile(r"\bInvoke-WebRequest\b", re.I)),
    ("Invoke-RestMethod", re.compile(r"\bInvoke-RestMethod\b", re.I)),
    ("urllib.request", re.compile(r"\burllib\.request\b")),
    ("requests", re.compile(r"(?:^|\b)(?:import\s+requests|from\s+requests\b|requests\.(?:get|post|put|Session))", re.M)),
    ("taskkill", re.compile(r"\btaskkill\b", re.I)),
    ("check_presentation.py", re.compile(r"\bcheck_presentation\.py\b")),
    ("-uitest", re.compile(r"(?<!\w)-uitest\b")),
    ("nuget.org", re.compile(r"nuget\.org", re.I)),
)

SECRET_PATTERNS = (
    re.compile(r"\bAKIA[0-9A-Z]{16}\b"),
    re.compile(r"\bghp_[A-Za-z0-9]{20,}\b"),
    re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----"),
    re.compile(r"""(?:api_key|apikey|secret_key|password|auth_token)\s*[:=]\s*["'][^"']{8,}["']""", re.I),
)


def _strip_gdshader_comments(source: str) -> str:
    out = re.sub(r"//.*?$", "", source, flags=re.M)
    return re.sub(r"/\*.*?\*/", "", out, flags=re.S)


def _shader_declared_uniforms(source: str) -> set[str]:
    cleaned = _strip_gdshader_comments(source)
    return set(re.findall(r"^\s*uniform\s+\S+\s+([A-Za-z_]\w*)", cleaned, flags=re.M))


def _cs_files_under(folder: Path) -> list[Path]:
    return godot_kit._iter_cs_files(folder)


class DesertArchitectureAndCatalogTests(unittest.TestCase):
    def test_the_game_compiles_all_its_engine_free_code_with_zero_duplicates(self):
        self.assertEqual(godot_kit.check_kit_boundaries(KIT_DIR), [])
        self.assertEqual(godot_kit.check_game_sources(), [])

        tree = ElementTree.parse(DESERT_DIR / "DesertPrototype.csproj")
        includes = [(item.get("Include") or "").replace("\\", "/") for item in tree.iter("Compile")]
        self.assertEqual(["../Libraries/**/*.cs", "../Rules/**/*.cs"], includes)

        self.assertTrue((KIT_DIR / "BiomePropMeshes.cs").is_file())
        self.assertFalse((KIT_DIR / "DesertPropMeshes.cs").exists())

    def test_desert_catalog_binds_canonical_sources_without_duplicated_tables(self):
        catalog_path = SCRIPTS_DIR / "DesertCatalog.cs"
        self.assertTrue(catalog_path.is_file())
        raw = catalog_path.read_text(encoding="utf-8-sig")
        blanked = godot_kit.blank(raw)

        for required_symbol in (
            "CharacterLooks.Count",
            "CharacterLooks.Ids",
            "CharacterLooks.Names",
            "Bikes.Count",
            "Bikes.Get",
            "Economy.Price",
            "BikeJump.Height",
            "DesertFlight.TopSpeed",
            "Risorse.Tutte",
            "Rami.Tutti",
            "Opere.Elenco",
            "Benedizioni.Tutte",
            "Rifornimenti.Tutti",
            "Grimoire.Witch",
            "Grimoire.Arsenal",
            "WeaponCatalogRules.Check",
        ):
            self.assertIn(required_symbol, blanked, f"DesertCatalog.cs must bind {required_symbol}")

        for api_symbol in (
            "struct DesertWeaponEntry",
            "struct DesertEnemyArchetype",
            "class DesertBikeEntry",
            "Weapons =>",
            "Survivors =>",
            "Enemies =>",
            "BikesCatalog =>",
            "FindWeaponDef(",
            "FindBike(",
        ):
            self.assertIn(api_symbol, blanked, f"DesertCatalog.cs missing public API {api_symbol}")

        self.assertIn('"res://assets/Data/weapons.json"', raw)

        weapons = json.loads((ASSETS_DIR / "Data" / "weapons.json").read_text(encoding="utf-8")).get("weapons", [])
        self.assertGreaterEqual(len(weapons), 28)
        for item in weapons:
            wid = item["definition"]["id"]
            self.assertTrue((ASSETS_DIR / "Models" / "Armi" / f"{wid}.fbx").is_file(), f"Missing weapon FBX for {wid}")


class DesertSecurityAndSafetyTests(unittest.TestCase):
    def test_godot_cs_and_shaders_have_zero_forbidden_apis_or_secrets(self):
        cs_files = _cs_files_under(GODOT_DIR)
        self.assertGreater(len(cs_files), 20)

        for cs_file in cs_files:
            rel = cs_file.relative_to(_ROOT).as_posix()
            raw = cs_file.read_text(encoding="utf-8-sig", errors="replace")
            blanked = godot_kit.blank(raw)
            for label, pat in FORBIDDEN_CS_APIS:
                self.assertIsNone(pat.search(blanked), f"{rel} uses forbidden {label}")
            for pat in SECRET_PATTERNS:
                self.assertIsNone(pat.search(raw), f"{rel} contains secret-like literal")
            self.assertNotIn("check_presentation.py", raw, f"{rel} must not invoke check_presentation.py")
            # DesertSaveController only checks incoming argv for "-uitest" to force test save isolation;
            # no godot source may launch/emit -uitest or touch Windows Registry.
            self.assertNotIn("Registry.", blanked, f"{rel} must not access Windows Registry")
            if cs_file.name != "DesertSaveController.cs":
                self.assertNotIn("-uitest", raw, f"{rel} must not reference -uitest")

        for shader in sorted(SHADERS_DIR.glob("*.gdshader")):
            raw = shader.read_text(encoding="utf-8-sig", errors="replace")
            for pat in SECRET_PATTERNS:
                self.assertIsNone(pat.search(raw), f"{shader.name} contains secret-like literal")

    def test_godot_kit_tool_obeys_offline_and_safety_rules(self):
        tool_text = (_TOOLS_DIR / "godot_kit.py").read_text(encoding="utf-8-sig")
        for label, pat in FORBIDDEN_TOOL_TOKENS:
            self.assertIsNone(pat.search(tool_text), f"tools/godot_kit.py contains forbidden token {label}")

    def test_desert_save_controller_enforces_isolation_and_path_containment(self):
        save_ctrl = (SCRIPTS_DIR / "DesertSaveController.cs").read_text(encoding="utf-8-sig")
        blanked = godot_kit.blank(save_ctrl)

        self.assertIn('"characters-prova"', save_ctrl)
        self.assertIn('"--desertshots"', save_ctrl)
        self.assertIn('"-autotest"', save_ctrl)
        self.assertIn('"--headless"', save_ctrl)
        self.assertIn("CharacterOrigin.Test", blanked)
        self.assertIn("new SaveStore(", blanked)
        self.assertIn("CharacterSchema.Format", blanked)
        self.assertIn("RunSchema.Format", blanked)
        self.assertIn("CathedralJson.Overlay", blanked)
        self.assertIn("CathedralJson.Tidy", blanked)
        self.assertIn("LoadStatus.TooNew", blanked)
        self.assertIn("_tooNewIds.Contains(", blanked)
        self.assertIn("ResolveContainedPath", blanked)
        self.assertIn("Path.GetFullPath", blanked)
        self.assertIn("Path.IsPathRooted", blanked)
        self.assertIn('".."', save_ctrl)
        self.assertIn("SaveStore.ValidId", blanked)

    def test_coop_session_and_controller_enforce_loopback_auth_and_bounds(self):
        session_src = (KIT_DIR / "CoopSession.cs").read_text(encoding="utf-8-sig")
        session_blanked = godot_kit.blank(session_src)
        coop_ctrl = (SCRIPTS_DIR / "DesertCoopController.cs").read_text(encoding="utf-8-sig")
        coop_blanked = godot_kit.blank(coop_ctrl)

        self.assertIn('"127.0.0.1"', session_src)
        self.assertIn("ForceLoopbackOnly", session_blanked)
        self.assertIn("DetectAutomatedRun()", session_blanked)
        self.assertIn("allowLanOptIn", session_blanked)
        self.assertIn("IsLoopbackAddress", session_blanked)
        self.assertIn("float.IsFinite", session_blanked)
        self.assertIn("ClampWorldPosition", session_blanked)
        self.assertIn("18_000f", session_blanked)
        self.assertIn("CheckPeerRate", session_blanked)

        # Every [Rpc] method body in CoopSession.cs must call Multiplayer.GetRemoteSenderId()
        rpc_blocks = re.split(r"\[Rpc\(", session_blanked)
        self.assertGreaterEqual(len(rpc_blocks), 10)
        for block in rpc_blocks[1:]:
            self.assertIn(
                "Multiplayer.GetRemoteSenderId()",
                block[:600],
                "Every [Rpc] handler in CoopSession.cs must authenticate Multiplayer.GetRemoteSenderId()",
            )

        self.assertIn("AdmissionGate", coop_blanked)
        self.assertIn("SessionAdmission", coop_blanked)
        self.assertIn("SessionRoster", coop_blanked)
        self.assertIn("UseCathedralOnSand", coop_blanked)
        self.assertIn('"-noisola"', coop_ctrl)
        self.assertIn("TryValidateHitClaim", coop_blanked)
        self.assertIn("CoopSession.IsFinite", coop_blanked)


class DesertShadersAndAssetsTests(unittest.TestCase):
    def test_all_8_shaders_exist_and_match_material_uniform_contracts(self):
        shader_texts: dict[str, str] = {}
        shader_uniforms: dict[str, set[str]] = {}

        for filename, (expected_type, entrypoints) in REQUIRED_SHADERS.items():
            path = SHADERS_DIR / filename
            self.assertTrue(path.is_file(), f"Missing required shader: {filename}")
            raw = path.read_text(encoding="utf-8-sig")
            cleaned = _strip_gdshader_comments(raw)
            shader_texts[filename] = cleaned
            shader_uniforms[filename] = _shader_declared_uniforms(raw)

            self.assertRegex(
                cleaned,
                rf"^\s*shader_type\s+{re.escape(expected_type)}\s*;",
                f"{filename} must declare shader_type {expected_type};",
            )
            self.assertEqual(
                cleaned.count("{"),
                cleaned.count("}"),
                f"{filename} has unbalanced braces",
            )
            for fn in entrypoints:
                self.assertRegex(
                    cleaned,
                    rf"\bvoid\s+{re.escape(fn)}\s*\(\s*\)",
                    f"{filename} missing void {fn}()",
                )

        # Verify every uniform set in ProceduralMaterials.ApplyAtmosphereToMaterial exists in the target shader
        proc_mat = (KIT_DIR / "ProceduralMaterials.cs").read_text(encoding="utf-8-sig")
        # a uniform is named in place ("_DSFog") or by a cached StringName (UDSFog = "_DSFog")
        cached_names = dict(re.findall(r'StringName\s+(\w+)\s*=\s*"([^"]+)"', proc_mat))

        def set_params(code: str) -> set[str]:
            found = set(re.findall(r'SetShaderParameter\(\s*"([^"]+)"', code))
            found |= {cached_names[n] for n in re.findall(r'SetShaderParameter\(\s*(\w+)\s*,', code) if n in cached_names}
            return found

        switch_match = re.search(r"switch\s*\(role\)\s*\{(.*?)\n\s*\}", proc_mat, flags=re.S)
        self.assertIsNotNone(switch_match)
        switch_body = switch_match.group(1)

        for role, shader_name in SHADER_ROLE_MAP.items():
            case_match = re.search(
                rf"case\s+AtmosphereMaterialRole\.{role}:(?:\s*case\s+AtmosphereMaterialRole\.\w+:)*\s*(.*?)\bbreak\s*;",
                switch_body,
                flags=re.S,
            )
            self.assertIsNotNone(case_match, f"ProceduralMaterials missing case for {role}")
            params = set_params(case_match.group(1))
            self.assertGreater(len(params), 0)
            missing = params - shader_uniforms[shader_name]
            self.assertEqual(
                missing,
                set(),
                f"{shader_name} missing uniforms set by ProceduralMaterials.{role}: {sorted(missing)}",
            )

        # Verify CreateProp / CreateLakeWater / CreateTrack / CreatePrint uniforms exist
        for factory_name, shader_name in (
            ("CreateLakeWater", "desert_lake.gdshader"),
            ("CreateProp", "desert_prop.gdshader"),
            ("CreateTrack", "desert_track.gdshader"),
            ("CreatePrint", "desert_print.gdshader"),
        ):
            fn_match = re.search(rf"\b{factory_name}\b.*?\n\s*\}}", proc_mat, flags=re.S)
            self.assertIsNotNone(fn_match)
            params = set_params(fn_match.group(0))
            missing = params - shader_uniforms[shader_name]
            self.assertEqual(missing, set(), f"{shader_name} missing uniforms from {factory_name}: {sorted(missing)}")

        # Verify DesertAtmosphere._gradeMat uniforms (the film grain) exist in desert_grade.gdshader
        atmo_src = (SCRIPTS_DIR / "DesertAtmosphere.cs").read_text(encoding="utf-8-sig")
        grade_params = set(re.findall(r'_gradeMat\.SetShaderParameter\(\s*"([^"]+)"', atmo_src))
        self.assertGreater(len(grade_params), 0)
        missing_grade = grade_params - shader_uniforms["desert_grade.gdshader"]
        self.assertEqual(missing_grade, set(), f"desert_grade.gdshader missing uniforms: {sorted(missing_grade)}")

        # The colour grading is a compute pass: FilmicGradeEffect pushes exactly the block filmic_grade.glsl declares
        effect_src = (KIT_DIR / "FilmicGradeEffect.cs").read_text(encoding="utf-8-sig")
        pushed = int(re.search(r"const int Floats = (\d+);", effect_src).group(1))
        glsl = (SHADERS_DIR / "filmic_grade.glsl").read_text(encoding="utf-8")
        block = re.search(r"uniform Params \{(.*?)\}\s*p;", glsl, flags=re.S).group(1)
        declared = sum(int(size) for size in re.findall(r"^\s*vec([24])\s", block, flags=re.M))
        self.assertEqual(declared, pushed, "filmic_grade.glsl push constant block and FilmicGradeEffect disagree")

    def test_all_required_assets_exist_and_parse(self):
        required_binary_assets = (
            "Models/Haulers/anziano.fbx",
            "Models/Haulers/robusto.fbx",
            "Models/Haulers/giovane.fbx",
            "Models/Mani/mani.fbx",
            "Moto/moto0.fbx",
            "Moto/moto1.fbx",
            "Moto/moto2.fbx",
            "Deserto/SandGrain.png",
            "Deserto/BiomeGround.png",
            "Deserto/BiomeCanopy.png",
        )
        for rel in required_binary_assets:
            path = ASSETS_DIR / rel
            self.assertTrue(path.is_file(), f"Missing asset: assets/{rel}")
            self.assertGreater(path.stat().st_size, 0, f"Empty asset: assets/{rel}")

        for rel in (
            "Data/presa_destra.json",
            "Data/presa_sinistra.json",
            "Data/weapons.json",
            "Data/rooms.json",
            "Grimori/tavole.json",
        ):
            path = ASSETS_DIR / rel
            self.assertTrue(path.is_file(), f"Missing JSON: assets/{rel}")
            parsed = json.loads(path.read_text(encoding="utf-8-sig"))
            self.assertTrue(isinstance(parsed, (dict, list)) and len(parsed) > 0, f"Empty JSON: assets/{rel}")

        grimori_bytes = list((ASSETS_DIR / "Grimori").glob("*.bytes"))
        self.assertGreaterEqual(len(grimori_bytes), 4, "Missing Grimori .bytes plates")
        armi_fbxs = list((ASSETS_DIR / "Models" / "Armi").glob("*.fbx"))
        self.assertGreaterEqual(len(armi_fbxs), 28, "Missing Models/Armi/*.fbx weapon models")
        sentinel_fbxs = list((ASSETS_DIR / "Sentinel").glob("*.fbx"))
        self.assertGreaterEqual(len(sentinel_fbxs), 1, "Missing Sentinel/*.fbx assets")


if __name__ == "__main__":
    unittest.main()
