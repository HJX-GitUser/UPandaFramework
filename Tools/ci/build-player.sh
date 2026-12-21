#!/usr/bin/env bash
# CI 构建入口：调用 FrameworkBuildPipeline.BuildFromCommandLine（内部用 EditorApplication.Exit 返回 0/1/2）。
# 用法：build-player.sh <StandaloneWindows64|Android|WebGL> [project-path] [output-path] [log-file]
# 环境变量：UNITY_PATH（必填）、PACKAGE_PATH（可选：构建前把包同步进工程）
set -euo pipefail

CHECK_ONLY=0
if [[ "${1:-}" == "--check-only" ]]; then CHECK_ONLY=1; shift; fi
TARGET="${1:?用法: build-player.sh <StandaloneWindows64|Android|WebGL> [project-path] [output-path] [log-file]}"
PROJECT_PATH="${2:-${UNITY_PROJECT_PATH:-}}"
OUTPUT_PATH="${3:-Build}"
LOG_PATH="${4:-build-${TARGET}.log}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# 在本地构建和 GameCI 归档前复用同一检查，空目录和零字节文件都不算成功。
require_file() {
    [[ -f "$1" && -s "$1" ]] || { echo "产物缺失或为空：$1" >&2; exit 1; }
}
check_output() {
    local dir="$OUTPUT_PATH" suffix candidate found
    case "$dir" in
        /*|[a-zA-Z]:/*) ;;
        *) dir="${PROJECT_PATH%/}/$dir" ;;
    esac
    case "$TARGET" in
        StandaloneWindows64)
            require_file "$dir/UPandaGF.exe"
            require_file "$dir/UnityPlayer.dll"
            [[ -s "$dir/UPandaGF_Data/data.unity3d" ]] || require_file "$dir/UPandaGF_Data/globalgamemanagers"
            ;;
        Android) require_file "$dir/UPandaGF.apk" ;;
        WebGL)
            require_file "$dir/index.html"
            for suffix in loader.js framework.js data wasm; do
                found=0
                for candidate in "$dir/Build/"*."$suffix"{,.br,.gz,.unityweb}; do
                    if [[ -f "$candidate" && -s "$candidate" ]]; then found=1; break; fi
                done
                [[ "$found" == 1 ]] || { echo "WebGL 产物缺失或为空：$dir/Build/*.$suffix" >&2; exit 1; }
            done ;;
        *) echo "不支持的构建目标：$TARGET" >&2; exit 2 ;;
    esac
    echo "产物检查通过：$dir"
}

if (( CHECK_ONLY )); then
    check_output
    exit 0
fi
[ -n "${UNITY_PATH:-}" ] || { echo "缺少环境变量 UNITY_PATH" >&2; exit 2; }
[ -n "$PROJECT_PATH" ] || { echo "缺少工程路径（参数 2 或 UNITY_PROJECT_PATH）" >&2; exit 2; }
[ -x "$UNITY_PATH" ] || { echo "Unity 不可执行：$UNITY_PATH" >&2; exit 2; }

if [ -n "${PACKAGE_PATH:-}" ]; then
    bash "$SCRIPT_DIR/sync-package.sh" "$PROJECT_PATH" "$PACKAGE_PATH"
fi

mkdir -p "$(dirname "$LOG_PATH")"
rm -f "$LOG_PATH"

export UPANDA_BUILD_TARGET="$TARGET"
export UPANDA_BUILD_OUTPUT="$OUTPUT_PATH"

set +e
"$UNITY_PATH" -batchmode -nographics -buildTarget "$TARGET" -projectPath "$PROJECT_PATH" \
    -executeMethod UPandaGF.GFEditor.FrameworkBuildPipeline.BuildFromCommandLine \
    -logFile "$LOG_PATH"
EXIT_CODE=$?
set -e

if [ "$EXIT_CODE" -ne 0 ]; then
    echo "构建失败（退出码 $EXIT_CODE），日志末尾：" >&2
    tail -n 40 "$LOG_PATH" >&2 || true
    exit "$EXIT_CODE"
fi

check_output
