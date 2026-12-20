#!/usr/bin/env bash
# 用标准库解析完整的 NUnit XML，避免按行匹配漏掉多行属性或接受截断报告。
set -euo pipefail
exec "${PYTHON:-python3}" - "$@" <<'PY'
import argparse
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("target", type=Path)
parser.add_argument("--min", type=int, default=0, help="实际通过数下限，跳过不计入")
args = parser.parse_args()
if args.min < 0:
    parser.error("--min 必须非负")
files = sorted(p for p in args.target.rglob("*.xml") if p.is_file()) if args.target.is_dir() else [args.target]
if not files:
    parser.error(f"目录中没有测试结果 XML：{args.target}")

passed = skipped = 0
for path in files:
    try:
        run = ET.parse(path).getroot()
    except (ET.ParseError, OSError) as error:
        parser.error(f"无法读取报告 {path}：{error}")
    counts = [run.get(key, "") for key in ("total", "passed", "failed", "skipped", "inconclusive")]
    if run.tag != "test-run" or not all(re.fullmatch("[0-9]+", n) for n in counts):
        parser.error(f"NUnit 根节点或计数无效：{path}")
    t, p, f, s, i = map(int, counts)
    result = run.get("result")
    print(f"{path.name}: total={t} passed={p} failed={f} skipped={s} inconclusive={i} result={result}")
    if t != p + f + s + i:
        parser.error(f"用例计数不一致：{path}")
    if result != "Passed" or not p or f or i:
        sys.exit(f"报告未通过、无通过用例或有不确定结果：{path}")
    passed += p
    skipped += s

print(f"汇总：passed={passed} skipped={skipped}")
if passed < args.min:
    sys.exit(f"通过数少于期望：{passed} < {args.min}")
PY
