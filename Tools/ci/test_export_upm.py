"""分包回归。直接用当前仓库的资产、程序集和许可文件，输出仅在临时目录中生成。"""
import json
from pathlib import Path
import re
import tempfile
import unittest

from export_upm import export_packages, tracked_files, validate_packages

ROOT = Path(__file__).resolve().parents[2]
CORE = "com.upanda.framework"
CM = "com.unity.cinemachine"


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


class WorkingTreeTests(unittest.TestCase):
    def test_export_only_lists_existing_tracked_sources(self):
        files = tracked_files("Editor", "Runtime")
        self.assertIn("Runtime/Assets/UPGameRootConfig.cs", files)
        self.assertEqual([], [name for name in files if not (ROOT / name).is_file()])


class SplitPackageTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(temp.cleanup)
        cls.output = Path(temp.name) / "split"
        cls.core = cls.output / CORE
        export_packages(cls.output)

    def test_install_each_module_with_only_its_declared_dependencies(self):
        source = read_json(ROOT / "package.json")
        self.assertIn(CM, source["dependencies"])
        core = read_json(self.core / "package.json")
        self.assertEqual(core["dependencies"], {k: v for k, v in source["dependencies"].items() if k != CM})
        self.assertNotIn("samples", core)
        self.assertFalse((self.core / "Runtime/Game").exists())
        for module, assembly in (
            ("gameplay", "UPandaGF.Gameplay"), ("tasks", "UPandaGF.Gameplay.Tasks"),
            ("scoring", "UPandaGF.Gameplay.InteractiveScoring"), ("replay", "UPandaGF.Gameplay.Replay"),
            ("cinemachine", "UPandaGF.Cinemachine"),
        ):
            name = CORE + "." + module
            folder = self.output / name
            manifest = read_json(folder / "package.json")
            self.assertEqual(manifest["name"], name)
            self.assertEqual(manifest["version"], source["version"])
            expected = {CORE: source["version"]}
            if module == "cinemachine":
                expected[CM] = source["dependencies"][CM]
            self.assertEqual(manifest["dependencies"], expected)
            self.assertEqual([read_json(p)["name"] for p in (folder / "Runtime").rglob("*.asmdef")], [assembly])

    def test_scene_builders_reference_the_shared_editor_path_utility(self):
        for module in ("gameplay", "replay"):
            editor = self.output / (CORE + "." + module) / "Editor"
            data = read_json(next(editor.glob("*.asmdef")))
            self.assertEqual(data["includePlatforms"], ["Editor"])
            self.assertIn("UPandaGF.Editor", data["references"])

    def test_preserve_asset_guids_without_duplicates(self):
        guids = set()
        for path in self.output.rglob("*.meta"):
            self.assertTrue(path.with_suffix("").exists(), path)
            guid = re.search(r"(?m)^guid: ([a-f0-9]{32})$", path.read_text(encoding="utf-8-sig"))[1]
            self.assertNotIn(guid, guids, path)
            guids.add(guid)
            original = ROOT.joinpath(*path.relative_to(self.output).parts[1:])
            if original.is_file() and not path.with_suffix("").is_dir() and path.parent.parent != self.output:
                self.assertEqual(path.read_bytes(), original.read_bytes(), path)

    def test_exclude_examples_unverified_assets_and_build_tools(self):
        for package in self.output.iterdir():
            self.assertTrue((package / "LICENSE").is_file())
            for path in ("Runtime/Shader", "Runtime/Game/Study", "Runtime/Game/TaskSystem/Demo",
                         "Runtime/Game/InteractiveTaskScoringSystem/Example", "Tests", "Samples~", "Tools", ".git"):
                self.assertFalse((package / path).exists(), path)
            self.assertFalse(list(package.rglob("*.unity")))
        self.assertTrue((self.core / "Documentation~/LICENSES/MIT-ExcelDataReader.txt").exists())
        self.assertTrue((self.core / "Documentation~/LICENSES/Unity-Companion-License-1.0.md").exists())
        self.assertTrue((self.core / "THIRD_PARTY_NOTICES.md").exists())
        self.assertEqual((self.core / "README.md").read_bytes(), (ROOT / "Documentation~/MODULES.md").read_bytes())

    def test_reject_existing_directory_and_source_tree(self):
        with self.assertRaises(ValueError):
            export_packages(self.output)
        with self.assertRaises(ValueError):
            export_packages(ROOT / "split")

    def test_reject_serialized_reference_to_optional_or_excluded_asset(self):
        prefab = next(self.core.rglob("*.prefab"))
        original = prefab.read_bytes()
        try:
            for folder in ("Runtime/Game/TaskSystem", "Runtime/Shader"):
                meta = next((ROOT / folder).rglob("*.cs.meta"))
                guid = re.search(r"(?m)^guid: ([a-f0-9]{32})$", meta.read_text(encoding="utf-8-sig"))[1]
                prefab.write_bytes(original + f"\n  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}\n".encode())
                with self.assertRaisesRegex(ValueError, guid):
                    validate_packages(self.output)
        finally:
            prefab.write_bytes(original)

    def test_reject_unexpected_camera_dependency(self):
        path = self.core / "package.json"
        original = path.read_bytes()
        try:
            manifest = read_json(path)
            manifest["dependencies"][CM] = "2.10.3"
            path.write_text(json.dumps(manifest), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, CM):
                validate_packages(self.output)
        finally:
            path.write_bytes(original)

    def test_reject_hidden_dependency_even_when_other_module_exists(self):
        path = next((self.output / (CORE + ".tasks")).rglob("*.asmdef"))
        original = path.read_bytes()
        try:
            asm = read_json(path)
            asm["references"].append("UPandaGF.Gameplay.Replay")
            path.write_text(json.dumps(asm), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "UPandaGF.Gameplay.Replay"):
                validate_packages(self.output)
        finally:
            path.write_bytes(original)


if __name__ == "__main__":
    unittest.main()
