"""只在临时目录验证安装路径。嵌套用例放在旧脚本已排除的 Library 下，避免递归复制。"""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


HERE = Path(__file__).resolve().parent


class PackageInstallTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.package = Path(temp.name) / "package root"
        self.package.mkdir()
        (self.package / "package.json").write_text('{"name":"com.upanda.framework"}')
        self.host = Path(temp.name) / "host"
        self.init_host(self.host)

    def init_host(self, host):
        (host / "ProjectSettings").mkdir(parents=True)
        (host / "ProjectSettings/ProjectVersion.txt").touch()
        (host / "Packages").mkdir()
        (host / "Packages/manifest.json").write_text(json.dumps({
            "dependencies": {"com.example.other": "1.0.0"}, "testables": ["com.example.other"]}))

    def run_install(self, mode, host, ok=True):
        if mode == "upm":
            cmd = [sys.executable, "configure_upm.py", host, self.package]
        elif mode == "bash":
            cmd = ["bash", "sync-package.sh", host.as_posix(), self.package.as_posix()]
        else:
            cmd = [shutil.which("pwsh") or "powershell", "-NoProfile", "-File",
                   "sync-package.ps1", "-ProjectPath", host, "-PackagePath", self.package]
        result = subprocess.run(cmd, cwd=HERE, capture_output=True, timeout=30)
        self.assertEqual(ok, result.returncode == 0, result.stdout + result.stderr)

    def test_nested_host_is_rejected_before_writing(self):
        host = self.package / "Library/host"
        self.init_host(host)
        for mode in ("bash", "pwsh", "upm"):
            with self.subTest(mode=mode):
                self.run_install(mode, host, False)
                self.assertFalse((host / "Assets").exists())

    def test_assets_copy(self):
        # 只忽略包根的缓存，ShaderLibrary/Library 中有真实组件和资源。
        nested = Path("Runtime/Shader/ShaderLibrary/Library/CloudsVolume.cs")
        (self.package / nested).parent.mkdir(parents=True)
        (self.package / nested).write_bytes(b"source")
        for name in ("Library", "Temp", "Logs", "obj"):
            (self.package / name).mkdir()
            (self.package / name / "cache").touch()
        for mode in (["bash", "pwsh"] if os.name == "nt" else ["bash"]):
            with self.subTest(mode=mode):
                host = self.host / mode
                self.init_host(host)
                self.run_install(mode, host)
                installed = host / "Assets/upanda-framework"
                self.assertTrue((installed / "package.json").is_file())
                self.assertTrue((installed / nested).is_file())
                for name in ("Library", "Temp", "Logs", "obj"):
                    self.assertFalse((installed / name).exists())

    def test_upm_preserves_manifest_and_enables_tests_once(self):
        for _ in range(2):
            self.run_install("upm", self.host)
        path = self.host / "Packages/manifest.json"
        data = json.loads(path.read_text())
        self.assertEqual(["com.example.other", "com.upanda.framework"], data["testables"])
        self.assertEqual("1.0.0", data["dependencies"]["com.example.other"])
        self.assertEqual("file:../../package root", data["dependencies"]["com.upanda.framework"])
        for mode in ("bash", "pwsh"):
            with self.subTest(mode=mode):
                self.run_install(mode, self.host, False)
                self.assertFalse((self.host / "Assets").exists())

    def test_upm_rejects_duplicate_assets(self):
        (self.host / "Assets/upanda-framework").mkdir(parents=True)
        path = self.host / "Packages/manifest.json"
        original = path.read_bytes()
        self.run_install("upm", self.host, False)
        self.assertEqual(original, path.read_bytes())


if __name__ == "__main__":
    unittest.main()
