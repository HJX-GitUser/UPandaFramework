#!/usr/bin/env bash
# 运行 Unity EditMode/PlayMode 测试并做结果判定。
# 用法：run-tests.sh <EditMode|PlayMode> [project-path] [results-xml] [log-file]
# 环境变量：UNITY_PATH（必填）、PACKAGE_PATH（可选：测试前把包同步进工程）、
#           MIN_TOTAL（可选：期望的最少通过数，默认 0）
set -euo pipefail

TEST_PLATFORM="${1:?用法: run-tests.sh <EditMode|PlayMode> [project-path] [results-xml] [log-file]}"
PROJECT_PATH="${2:-${UNITY_PROJECT_PATH:-}}"
RESULTS_PATH="${3:-test-results/${TEST_PLATFORM}.xml}"
LOG_PATH="${4:-test-results/${TEST_PLATFORM}.log}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

[ -n "${UNITY_PATH:-}" ] || { echo "缺少环境变量 UNITY_PATH" >&2; exit 2; }
[ -n "$PROJECT_PATH" ] || { echo "缺少工程路径（参数 2 或 UNITY_PROJECT_PATH）" >&2; exit 2; }
[ -x "$UNITY_PATH" ] || { echo "Unity 不可执行：$UNITY_PATH" >&2; exit 2; }

if [ -n "${PACKAGE_PATH:-}" ]; then
    bash "$SCRIPT_DIR/sync-package.sh" "$PROJECT_PATH" "$PACKAGE_PATH"
fi

mkdir -p "$(dirname "$RESULTS_PATH")" "$(dirname "$LOG_PATH")"
rm -f "$RESULTS_PATH" "$LOG_PATH"

set +e
"${PYTHON:-python3}" - "$UNITY_PATH" "$PROJECT_PATH" "$TEST_PLATFORM" "$RESULTS_PATH" "$LOG_PATH" <<'PY'
import os
from pathlib import Path
import subprocess
import sys
from time import monotonic
import xml.etree.ElementTree as ET

unity, project, platform, report, log = sys.argv[1:]
total = int(os.environ.get("UNITY_TIMEOUT_SECONDS", "1800"))
grace = int(os.environ.get("UNITY_EXIT_SECONDS", "60"))
if total < 1 or not 1 <= grace <= 60:
    sys.exit("总超时需为正整数，报告写完后的退出时限需在 1 到 60 秒之间")
command = ["bash", unity] if os.name == "nt" and unity.lower().endswith(".sh") else [unity]
command.extend(["-batchmode", "-nographics", "-projectPath", project, "-runTests",
                "-testPlatform", platform, "-testResults", report, "-logFile", log])
deadline = monotonic() + total
phase = "running"
process = subprocess.Popen(command)
try:
    while True:
        try:
            sys.exit(process.wait(timeout=max(0, min(1, deadline - monotonic()))))
        except subprocess.TimeoutExpired:
            if monotonic() >= deadline:
                print(f"Unity timeout ({phase}), pid={process.pid}, log={log}", file=sys.stderr)
                sys.exit(124)
            if phase == "running" and Path(report).is_file():
                try:
                    if ET.parse(report).getroot().tag == "test-run":
                        phase = "after-report"
                        deadline = min(deadline, monotonic() + grace)
                except (OSError, ET.ParseError):
                    continue
finally:
    if process.poll() is None:
        process.kill()
        process.wait()
PY
UNITY_EXIT=$?
set -e

if [ -f "$LOG_PATH" ] && grep -q 'error CS' "$LOG_PATH"; then
    echo "编译错误："
    grep 'error CS' "$LOG_PATH" | head -n 20 || true
fi

# 进程异常或报告不合格都必须拦截。
if [ "$UNITY_EXIT" -eq 124 ]; then exit 124; fi
bash "$SCRIPT_DIR/check-test-results.sh" "$RESULTS_PATH" --min "${MIN_TOTAL:-0}" || {
    echo "Unity 退出码：$UNITY_EXIT" >&2
    exit 1
}
exit "$UNITY_EXIT"
