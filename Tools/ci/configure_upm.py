"""在独立验证宿主中使用当前检出的本地 UPM 包，保留其它依赖与测试包。"""
import argparse
import json
import os
from pathlib import Path


def configure(project, package):
    project = project.resolve(strict=True)
    package = package.resolve(strict=True)
    if project == package or package in project.parents or project in package.parents:
        raise ValueError("框架和宿主工程应检出到独立目录")
    if not (project / "ProjectSettings/ProjectVersion.txt").is_file():
        raise ValueError("找不到 Unity 工程版本文件")
    name = "com.upanda.framework"
    if json.loads((package / "package.json").read_text(encoding="utf-8-sig"))["name"] != name:
        raise ValueError("请选择 UPanda 包根目录")
    if (project / "Assets/upanda-framework").exists() or (project / "Packages" / name).exists():
        raise ValueError("宿主已有框架源码或嵌入包，请使用干净的验证宿主")
    path = project / "Packages/manifest.json"
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    # 相对于 manifest.json，避免把 runner 主机路径写进 GameCI 容器。
    dependency = "file:" + Path(os.path.relpath(package, path.parent)).as_posix()
    tests = data.setdefault("testables", [])
    if not isinstance(tests, list):
        raise ValueError("testables 必须为数组")
    if name not in tests:
        tests.append(name)
    data["dependencies"][name] = dependency
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{name} -> {dependency}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    parser.add_argument("package", type=Path)
    args = parser.parse_args()
    try:
        configure(args.project, args.package)
    except (OSError, ValueError, KeyError) as error:
        parser.error(str(error))
