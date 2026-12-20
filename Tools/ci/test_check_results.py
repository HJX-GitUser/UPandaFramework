"""用同一组临时 NUnit 报告验证 PowerShell 和 Bash 检查器的退出状态。"""
import os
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
