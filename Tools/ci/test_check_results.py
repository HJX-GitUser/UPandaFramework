"""用同一组临时 NUnit 报告验证 PowerShell 和 Bash 检查器的退出状态。"""
import os
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


def report(passed, failed=0, skipped=0, inconclusive=0, result="Passed"):
    total = passed + failed + skipped + inconclusive
    return (f'<test-run result="{result}" total="{total}" passed="{passed}" '
            f'failed="{failed}" skipped="{skipped}" inconclusive="{inconclusive}"></test-run>')


class CheckResultsTests(unittest.TestCase):
    def test_powershell_timeout_records_phase_and_preserves_result(self):
        here = Path(__file__).resolve().parent
        with tempfile.TemporaryDirectory() as folder:
            host = Path(folder)
            shutil.copy(here / "invoke-unity.ps1", host)
            (host / "result.xml").write_text(report(1))
            probe = host / "probe.ps1"
            probe.write_text("""
function Start-Process {
    Set-Content test.log '[Licensing::IpcConnector] License Client channel disconnected successfully.'
    $options = @{FilePath=(Get-Process -Id $PID).Path; ArgumentList='-NoProfile -Command "Start-Sleep 15"'; PassThru=$true}
    if ($env:OS -eq 'Windows_NT') { $options.WindowStyle = 'Hidden' }
    Microsoft.PowerShell.Management\\Start-Process @options
}
$code = & ./invoke-unity.ps1 -UnityPath stub -ProjectPath . -LogFile test.log -Graphics -TimeoutSeconds 10 -ExitTimeoutSeconds 1 -Arguments @('-testResults','result.xml')
exit $code
""")
            run = subprocess.run([shutil.which("pwsh") or "powershell", "-NoProfile", "-File", str(probe)],
                                 cwd=host, capture_output=True, timeout=22)
            self.assertEqual(run.returncode, 124, (run.stdout, run.stderr))
            details = json.loads((host / "test.log.timeout.json").read_text(encoding="utf-8-sig"))
            self.assertEqual(details["phase"], "after-report")
            self.assertEqual(details["device"], "-force-d3d11")
            self.assertGreaterEqual(details["afterReportSeconds"], 1)
            self.assertGreaterEqual(details["afterReportCpuSeconds"], 0)
            self.assertEqual(details["lastMilestone"], "license-disconnected")
            self.assertEqual(details["reportResult"], "Passed")
            self.assertEqual((host / "result.xml").read_text(), report(1))

    def test_bash_stalled_after_report_fails_without_waiting_for_job_timeout(self):
        here = Path(__file__).resolve().parent
        with tempfile.TemporaryDirectory() as folder:
            host = Path(folder)
            stub = host / "unity-stub.sh"
            stub.write_bytes(b'#!/bin/bash\ncp sample.xml result.xml\nexec sleep 6\n')
            stub.chmod(0o755)
            (host / "sample.xml").write_text(report(1))
            env = dict(os.environ, PYTHON=sys.executable, UNITY_PATH="./unity-stub.sh",
                       PACKAGE_PATH="", UNITY_EXIT_SECONDS="1", UNITY_TIMEOUT_SECONDS="15")
            run = subprocess.run(["bash", str(here / "run-tests.sh"), "PlayMode", ".", "result.xml", "test.log"],
                                 cwd=host, env=env, capture_output=True, timeout=20)
            self.assertEqual(run.returncode, 124, (run.stdout, run.stderr))
            self.assertIn(b"after-report", run.stderr)

    def test_player_requires_complete_output(self):
        # 用返回成功却没写完包的编辑器替身，检查各平台可分发文件。
        here = Path(__file__).resolve().parent
        with tempfile.TemporaryDirectory() as temp:
            host = Path(temp)
            for suffix in ("sh", "ps1"):
                shutil.copy(here / ("build-player." + suffix), host)
            (host / "invoke-unity.ps1").write_text("Write-Output 0\n")
            stub = host / "unity-stub.sh"
            stub.write_bytes(b"#!/bin/bash\nexit 0\n")
            stub.chmod(0o755)
            web = ["index.html", "Build/app.loader.js", "Build/app.framework.js.br",
                   "Build/app.data.br", "Build/app.wasm.br"]
            win = ["UPandaGF.exe", "UnityPlayer.dll", "UPandaGF_Data/globalgamemanagers"]
            cases = [
                ("WebGL", [], False), ("WebGL", web[:-1], False), ("WebGL", web, True),
                ("StandaloneWindows64", win[:1], False), ("StandaloneWindows64", win, True),
                ("Android", ["UPandaGF.apk"], False), ("Android", ["UPandaGF.apk"], True),
            ]
            for i, (target, files, valid) in enumerate(cases):
                output = Path("Build " + str(i))
                (host / output).mkdir()
                for name in files:
                    path = host / output / name
                    path.parent.mkdir(parents=True, exist_ok=True)
                    path.write_bytes(b"" if target == "Android" and not valid else b"content")
                for cmd in (
                    ["bash", "build-player.sh", target, ".", str(output)],
                    [shutil.which("pwsh") or "powershell", "-NoProfile", "-File", "build-player.ps1",
                     "-UnityPath", "./unity-stub.sh", "-ProjectPath", ".", "-Target", target, "-OutputPath", str(output)],
                ):
                    with self.subTest(case=i, shell=cmd[0]):
                        run = subprocess.run(cmd, cwd=host, env=dict(os.environ, UNITY_PATH="./unity-stub.sh",
                                             PACKAGE_PATH=""), capture_output=True, timeout=30)
                        self.assertEqual(run.returncode == 0, valid, run.stdout + run.stderr)

    def test_runner_requires_successful_exit_and_preserves_lock(self):
        # 使用临时替身模拟 Unity 写完有效报告后异常退出，不启动真实编辑器。
        here = Path(__file__).resolve().parent
        with tempfile.TemporaryDirectory() as folder:
            host = Path(folder)
            lock = host / "Temp/UnityLockfile"
            lock.parent.mkdir()
            for script in ("run-tests.ps1", "check-test-results.ps1", "run-tests.sh", "check-test-results.sh"):
                shutil.copy(here / script, host)
            (host / "invoke-unity.ps1").write_text(
                "param($UnityPath,$ProjectPath,$LogFile,$Arguments,$TimeoutSeconds,[switch]$Graphics)\n"
                "Copy-Item -LiteralPath 'sample.xml' -Destination $Arguments[-1]\n"
                "Write-Output ([int]$env:SIMULATED_EXIT)\n")
            stub = host / "unity-stub.sh"
            stub.write_bytes(b'#!/bin/bash\ncp sample.xml result.xml\nexit "$SIMULATED_EXIT"\n')
            stub.chmod(0o755)
            commands = [
                [shutil.which("pwsh") or "powershell", "-NoProfile", "-File", "run-tests.ps1",
                 "-UnityPath", "./unity-stub.sh", "-ProjectPath", ".", "-ResultsPath", "result.xml"],
                ["bash", "run-tests.sh", "EditMode", ".", "result.xml", "test.log"],
            ]
            for code in (0, 7, 124):
                for cmd in commands:
                    with self.subTest(code=code, runner=cmd[0]):
                        lock.touch()
                        (host / "sample.xml").write_text(report(1))
                        env = dict(os.environ, PYTHON=sys.executable, SIMULATED_EXIT=str(code),
                                   UNITY_PATH="./unity-stub.sh", PACKAGE_PATH="", MIN_TOTAL="1")
                        run = subprocess.run(cmd, cwd=host, env=env, capture_output=True, timeout=30)
                        self.assertEqual(run.returncode, code, run.stdout + run.stderr)
                        self.assertTrue(lock.exists())

    def test_exit_status(self):
        cases = [
            ("passed", [report(383)], True),
            ("partial", [report(383, skipped=1)], True),
            ("skipped", [report(0, skipped=383, result="Skipped")], False),
            ("empty", [report(0)], False),
            ("below", [report(382)], False),
            ("insufficient", [report(382, skipped=1)], False),
            ("failed", [report(383, failed=1)], False),
            ("suite failed", [report(383, result="Failed")], False),
            ("inconclusive", [report(383, inconclusive=1)], False),
            ("aggregate", [report(200), report(183)], True),
            ("empty shard", [report(383), report(0, skipped=1, result="Skipped")], False),
            ("inconsistent", [report(383).replace('total="383"', 'total="384"')], False),
            ("malformed", [report(383).split("</")[0]], False),
        ]
        here = Path(__file__).resolve().parent
        shell = shutil.which("pwsh") or "powershell"
        for name, reports, expected in cases:
            with tempfile.TemporaryDirectory() as folder:
                for index, xml in enumerate(reports):
                    (Path(folder) / f"report {index}.xml").write_text(xml, encoding="utf-8")
                target = folder if len(reports) > 1 else str(Path(folder) / "report 0.xml")
                commands = [
                    [shell, "-NoProfile", "-File", "check-test-results.ps1", "-Path", target, "-MinTotal", "383"],
                    ["bash", "check-test-results.sh", target, "--min", "383"],
                ]
                for command in commands:
                    with self.subTest(case=name, shell=command[0]):
                        run = subprocess.run(command, cwd=here, env=dict(os.environ, PYTHON=sys.executable),
                                             capture_output=True, timeout=30)
                        self.assertEqual(run.returncode == 0, expected, run.stdout + run.stderr)


if __name__ == "__main__":
    unittest.main()
