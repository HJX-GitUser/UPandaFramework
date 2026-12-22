"""在临时目录验证 Actions 两种宿主的依赖、构建入口及写入边界。"""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


HERE = Path(__file__).resolve().parent
PACKAGE = HERE.parents[1]


class CreateHostTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.host = Path(temp.name) / "host project"

    def create(self, mode, version="2021.3.45f2c1", *options, ok=True):
        result = subprocess.run([sys.executable, "create_host.py", self.host,
                                 "--unity-version", version, "--install", mode, *options],
                                cwd=HERE, capture_output=True, timeout=30)
        self.assertEqual(0 if ok else 2, result.returncode, result.stdout + result.stderr)
        if not ok:
            self.assertIn(b"create_host.py:", result.stderr)

    def read(self, path):
        return (self.host / path).read_text(encoding="utf-8-sig")

    def test_assets_host_has_direct_package_dependencies(self):
        self.create("assets")
        deps = json.loads(self.read("Packages/manifest.json"))["dependencies"]
        self.assertNotIn("com.upanda.framework", deps)
        package = json.loads((PACKAGE / "package.json").read_text(encoding="utf-8-sig"))
        for name, version in package["dependencies"].items():
            self.assertEqual(version, deps[name])
        self.assertIn("com.unity.test-framework", deps)
        self.assertIn("com.unity.ugui", deps)
        self.assertIn("com.unity.modules.assetbundle", deps)
        self.assertIn("activeInputHandler: 2", self.read("ProjectSettings/ProjectSettings.asset"))
        self.assertEqual([], list((self.host / "Assets").iterdir()))

    def test_upm_host_resolves_sibling_package_and_testables(self):
        package = self.host.parent / "framework"
        package.mkdir()
        shutil.copyfile(PACKAGE / "package.json", package / "package.json")
        self.create("upm", "2022.3.53f1c1")
        self.assertIn("2022.3.53f1c1", self.read("ProjectSettings/ProjectVersion.txt"))
        subprocess.run([sys.executable, "configure_upm.py", self.host, package],
                       cwd=HERE, check=True, timeout=30)
        data = json.loads(self.read("Packages/manifest.json"))
        self.assertEqual(["com.upanda.framework"], data["testables"])
        self.assertEqual("file:../../framework", data["dependencies"]["com.upanda.framework"])
        self.assertNotIn("com.unity.cinemachine", data["dependencies"])

    def test_player_includes_editor_only_scene_builder(self):
        self.create("assets", "2021.3.45f2c1", "--player")
        self.assertIn("activeInputHandler: 0", self.read("ProjectSettings/ProjectSettings.asset"))
        assembly = json.loads(self.read("Assets/Editor/UPandaCIBuild.asmdef"))
        self.assertEqual(["Editor"], assembly["includePlatforms"])
        self.assertTrue({"UPandaGF.Editor", "UPandaGF.Assets", "UPandaGF.Contracts",
                         "UPandaGF.Core", "UPandaGF.Runtime"}.issubset(assembly["references"]))
        source = self.read("Assets/Editor/UPandaCIBuild.cs")
        self.assertIn("AssetLoaddingMethod.NoAssetBundle", source)
        self.assertIn("FrameworkBuildPipeline.Build(", source)

    def test_existing_project_is_never_reused(self):
        self.host.mkdir()
        (self.host / "content").write_bytes(b"keep")
        self.create("assets", ok=False)
        self.assertEqual(["content"], [path.name for path in self.host.iterdir()])
        self.assertEqual("keep", self.read("content"))

    def test_invalid_version_rejected_before_writing(self):
        self.create("assets", "bad\nversion", ok=False)
        self.assertFalse(self.host.exists())


if __name__ == "__main__":
    unittest.main()
