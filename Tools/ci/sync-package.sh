#!/usr/bin/env bash
# 把本包镜像到宿主的 Unity 工程里（用于 CI / 本地验证“以包形式导入”的编译与测试）。
# 用法：sync-package.sh <project-path> [package-path]
set -euo pipefail

PROJECT_PATH="${1:?用法: sync-package.sh <project-path> [package-path]}"
PACKAGE_PATH="${2:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"

[ -f "$PROJECT_PATH/ProjectSettings/ProjectVersion.txt" ] || {
    echo "不是 Unity 工程（缺少 ProjectSettings/ProjectVersion.txt）：$PROJECT_PATH" >&2
    exit 2
}
[ -f "$PACKAGE_PATH/package.json" ] || {
    echo "包目录缺少 package.json：$PACKAGE_PATH" >&2
    exit 2
}

PROJECT_PATH="$(cd "$PROJECT_PATH" && pwd -P)"
PACKAGE_PATH="$(cd "$PACKAGE_PATH" && pwd -P)"
TARGET="$PROJECT_PATH/Assets/upanda-framework"
# 写入前拒绝同步源和宿主互相包含，避免 rsync 或 tar 再次复制宿主自身。
if [[ "$PROJECT_PATH/" == "$PACKAGE_PATH/"* || "$PACKAGE_PATH/" == "$PROJECT_PATH/"* ]]; then
    echo "框架和宿主工程应检出到独立目录" >&2
    exit 2
fi
if [[ -L "$PROJECT_PATH/Assets" || -L "$TARGET" || -e "$TARGET/.git" ]]; then
    echo "同步目标不能是链接或 Git 工作树：$TARGET" >&2
    exit 2
fi
if [[ -d "$PROJECT_PATH/Packages/com.upanda.framework" ]] ||
   grep -Eq '"com\.upanda\.framework"[[:space:]]*:' "$PROJECT_PATH/Packages/manifest.json" 2>/dev/null; then
    echo "宿主已安装 UPanda UPM 包，请勿重复导入源码" >&2
    exit 2
fi
mkdir -p "$TARGET"
if command -v rsync >/dev/null 2>&1; then
    rsync -a --delete \
        --exclude '.git' --exclude '/Library/' --exclude '/Temp/' --exclude '/Logs/' --exclude '/obj/' \
        "$PACKAGE_PATH/" "$TARGET/"
else
    # 无 rsync 时用 tar 复制；不做删除，CI 的干净工作区足够。
    (cd "$PACKAGE_PATH" && tar --exclude=.git --exclude=./Library --exclude=./Temp --exclude=./Logs --exclude=./obj -cf - .) \
        | (cd "$TARGET" && tar -xf -)
fi
echo "已同步 $PACKAGE_PATH -> $TARGET"
