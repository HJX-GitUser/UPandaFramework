"""从框架 Git 工作树导出核心包与五个可独立选装的 UPM 扩展。"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[2]
CORE = "com.upanda.framework"
CAMERA = "com.unity.cinemachine"
MODULES = {
    "gameplay": "UPandaGF.Gameplay",
    "tasks": "UPandaGF.Gameplay.Tasks",
    "scoring": "UPandaGF.Gameplay.InteractiveScoring",
    "replay": "UPandaGF.Gameplay.Replay",
    "cinemachine": "UPandaGF.Cinemachine",
}
# 先匹配子目录，余下的 Game 脚本继续属于原玩法程序集。
ROUTES = {
    "Runtime/Game/TaskSystem": "tasks",
    "Runtime/Game/InteractiveTaskScoringSystem": "scoring",
    "Runtime/Game/ReplaySystem": "replay",
    "Runtime/Game/Cinemachine": "cinemachine",
    "Runtime/Game": "gameplay",
    "Editor/CustomInspector/InteractiveTaskScoringSystem": "scoring",
    "Editor/OutlineEditor": "gameplay",
    "Editor/VerticalSceneEditor": "gameplay",
    "Editor/ReplaySystemEditor": "replay",
}
# 教学素材与 Browser 的上游版本尚未核清。演示依赖多个可选程序集，不随单模块导出。
EXCLUDE = (
    "Runtime/Shader", "Runtime/Game/Study", "Runtime/Game/RobotCCDIK/Sample",
    "Runtime/Game/TaskSystem/Demo", "Runtime/Game/InteractiveTaskScoringSystem/Example",
    "Runtime/Save/StorageDataMgr/BinaryMgr/Test", "Runtime/Save/StorageDataMgr/PlayerPrefs/Test",
    "Editor/AssetBundleTools", "Editor/EditorStu", "Editor/PLogger/LogConsoleIconDesign",
)
CORE_NOTICES = (
    "THIRD_PARTY_NOTICES.md", "Documentation~/LICENSES/README.md",
    "Documentation~/LICENSES/MIT-ExcelDataReader.txt",
    "Documentation~/LICENSES/Unity-Companion-License-1.0.md",
)
# 与 THIRD_PARTY_NOTICES.md 对照。替换第三方二进制时要同时复核版本、声明和校验值。
DLL_SHA256 = {
    "Libraries/ExcelDataReader.dll": "FE5129647F6E46CDF51C59DD5198527EBA24512439DCBAB8C32D8BD1A8809F19",
    "Libraries/ExcelDataReader.DataSet.dll": "ED43E87D86EE8EA5385F55BCE311CE12427BD25C7DA5DA125404F12F5E51CF97",
}


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def tracked_files(*patterns):
    # 未暂存的删除仍会出现在 Git 索引中，导出应与工作树中实际保留的脚本和资产一致。
    def list_paths(*flags):
        listing = subprocess.check_output(["git", "ls-files", "-z", *flags, "--", *patterns], cwd=ROOT)
        return listing.decode("utf-8").split("\0")[:-1]

    deleted = set(list_paths("--deleted"))
    return [path for path in list_paths() if path not in deleted]


def write_json(path, data):
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def owner(path):
    for prefix in EXCLUDE:
        if path == prefix or path.startswith(prefix + "/"):
            return None
    for prefix, module in ROUTES.items():
        if path == prefix or path.startswith(prefix + "/"):
            return CORE + "." + module
    return CORE


def write_meta(package, path):
    # 共享父目录和新建的编辑器程序集需要各自稳定的 GUID。原脚本和资产始终复用源 meta。
    key = path.relative_to(package.parent).as_posix()
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "upanda://" + key).hex
    importer = "AssemblyDefinitionImporter" if path.suffix == ".asmdef" else "DefaultImporter"
    folder = "folderAsset: yes\n" if path.is_dir() else ""
    Path(str(path) + ".meta").write_text(
        f"fileFormatVersion: 2\nguid: {guid}\n{folder}{importer}:\n  externalObjects: {{}}\n",
        encoding="utf-8")


def copy_files(output):
    # 只收录已纳入版本控制的工作树文件，避免将本地临时资源或生成物带入发布目录。
    files = tracked_files("Runtime", "Editor", "Libraries", "Documentation~/LICENSES")
    parents = set()
    for rel in files:
        if rel.endswith((".meta", ".md")) and not rel.startswith("Documentation~/"):
            continue
        name = owner(rel)
        if not name:
            continue
        src = ROOT / rel
        if src.suffix.lower() in (".unity", ".rar", ".zip", ".unitypackage"):
            raise ValueError(f"分包发现未审核的场景或归档 {rel}")
        if src.resolve(strict=True) != src:
            raise ValueError(f"不支持链接路径 {rel}")
        package = output / name
        dst = package / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, dst)
        if any(part.endswith("~") for part in Path(rel).parts):
            continue
        shutil.copyfile(str(src) + ".meta", str(dst) + ".meta")
        folder = dst.parent
        while folder != package and folder not in parents:
            parents.add(folder)
            key = folder.relative_to(package).as_posix()
            if owner(key) == name:
                shutil.copyfile(ROOT / (key + ".meta"), str(folder) + ".meta")
            else:
                write_meta(package, folder)
            folder = folder.parent


def configure_packages(output):
    source = read_json(ROOT / "package.json")
    if source["name"] != CORE:
        raise ValueError("请在框架仓库中导出")
    core = output / CORE
    source.pop("samples", None)
    source["displayName"] = "UPandaFramework Core"
    source["description"] = "UPandaFramework 核心服务和编辑器。玩法、任务、评分、回放和 Cinemachine 可独立安装。"
    version = source["dependencies"].pop(CAMERA)
    editor_path = core / "Editor/UPandaGF.Editor.asmdef"
    editor = read_json(editor_path)
    editor["references"] = [r for r in editor["references"] if r not in MODULES.values()]
    write_json(editor_path, editor)
    for filename in ("THIRD_PARTY_NOTICES.md", "LICENSE", "package.json.meta",
                     "THIRD_PARTY_NOTICES.md.meta", "LICENSE.meta"):
        shutil.copyfile(ROOT / filename, core / filename)
    shutil.copyfile(ROOT / "Documentation~/MODULES.md", core / "README.md")
    shutil.copyfile(ROOT / "README.md.meta", core / "README.md.meta")
    write_json(core / "package.json", source)
    for module, assembly in MODULES.items():
        name = CORE + "." + module
        package = output / name
        dependencies = {CORE: source["version"]}
        if module == "cinemachine":
            dependencies[CAMERA] = version
        write_json(package / "package.json", dict(source, name=name, dependencies=dependencies,
                   displayName="UPanda " + module.title(), description=f"{assembly} 可选模块"))
        shutil.copyfile(ROOT / "LICENSE", package / "LICENSE")
        for filename in ("LICENSE", "package.json"):
            write_meta(package, package / filename)
        # 编辑器分包只依赖自己的运行时和核心，避免间接带入别的玩法。
        if (package / "Editor").is_dir():
            path = package / "Editor" / (assembly + ".Editor.asmdef")
            references = [assembly, *editor["references"]]
            if module in ("gameplay", "replay"):
                references.append(editor["name"])  # 场景生成器复用 EditorAssetPathUtility。
            write_json(path, {"name": assembly + ".Editor", "includePlatforms": ["Editor"],
                              "references": references, "autoReferenced": False})
            write_meta(package, path)


def asset_guid(meta):
    with meta.open("rb") as stream:
        match = re.search(rb"(?m)^guid: ([0-9a-f]{32})\r?$", stream.read(512))
    if not match:
        raise ValueError(f"缺少 GUID {meta}")
    return match[1].decode("ascii")


def validate_asset_references(output, guids):
    # 只对仓库自身的 GUID 作归属判断，宿主的内置资源、uGUI 等外部引用由 Unity 安装验证。
    known = {asset_guid(ROOT / rel): rel[:-5] for rel in tracked_files("*.meta")}
    for guid in guids.keys() & known.keys():
        if owner(known[guid]) is None:
            raise ValueError(f"分包保留了已排除资产的 GUID {guid} {known[guid]}")
    for asset in output.rglob("*"):
        if asset.suffix.lower() not in (".asset", ".prefab", ".mat", ".anim", ".controller", ".guiskin"):
            continue
        package = asset.relative_to(output).parts[0]
        for guid in set(re.findall(rb"guid:\s*([a-f0-9]{32})", asset.read_bytes())):
            key = guid.decode("ascii")
            if (key in known or key in guids) and guids.get(key) not in (CORE, package):
                raise ValueError(f"{asset.name} 引用其他扩展或未导出的资产 {key}")


def validate_distribution(folder):
    # 复核最终输出，防止其他生成步骤把排除的资源或未核实的 DLL 重新带入某个扩展。
    is_core = folder.name == CORE
    required = ("LICENSE", *CORE_NOTICES) if is_core else ("LICENSE",)
    for rel in required:
        path = folder / rel
        if not path.is_file() or not path.stat().st_size or path.read_bytes() != (ROOT / rel).read_bytes():
            raise ValueError(f"分包缺少许可或声明，或内容与仓库不符 {path}")
    for path in folder.rglob("*"):
        if not path.is_file():
            continue
        rel = path.relative_to(folder).as_posix()
        if owner(rel) is None:
            raise ValueError(f"分包包含已排除的文件 {path}")
        if path.suffix.lower() == ".dll" and not (is_core and rel in DLL_SHA256):
            raise ValueError(f"分包包含未核实的 DLL {path}")
    if is_core:
        notices = (folder / "THIRD_PARTY_NOTICES.md").read_text(encoding="utf-8-sig")
        for rel, expected in DLL_SHA256.items():
            path = folder / rel
            if not path.is_file() or hashlib.sha256(path.read_bytes()).hexdigest().upper() != expected:
                raise ValueError(f"分包缺少 DLL 或 SHA-256 不符 {path}")
            if expected not in notices:
                raise ValueError(f"第三方声明未记录 DLL 的 SHA-256 {path}")


def validate_packages(output):
    packages = {p.name: read_json(p / "package.json") for p in output.iterdir()}
    guids, assemblies, definitions = {}, {}, {}
    for name, manifest in packages.items():
        folder = output / name
        validate_distribution(folder)
        if manifest["name"] != name or manifest["version"] != packages[CORE]["version"]:
            raise ValueError(f"包名或版本不匹配 {name}")
        dependencies = manifest["dependencies"]
        if (CAMERA in dependencies) != (name == CORE + ".cinemachine"):
            raise ValueError(f"{name} 中的 {CAMERA} 依赖不正确")
        if name != CORE and dependencies.get(CORE) != manifest["version"]:
            raise ValueError(f"{name} 未声明同版本核心包")
        for meta in folder.rglob("*.meta"):
            guid = asset_guid(meta)
            if guid in guids or not meta.with_suffix("").exists():
                raise ValueError(f"重复或孤立的 meta 文件 {meta}")
            guids[guid] = name
        for path in folder.rglob("*.asmdef"):
            data = read_json(path)
            if data["name"] in assemblies:
                raise ValueError(f"重复程序集 {path}")
            assemblies[data["name"]] = name
            definitions[path] = data
    for module, assembly in MODULES.items():
        if assemblies.get(assembly) != CORE + "." + module:
            raise ValueError(f"程序集缺失或分包不正确 {assembly}")
    for path, data in definitions.items():
        name = assemblies[data["name"]]
        for ref in data.get("references", []):
            if ref.startswith("GUID:"):
                target = guids.get(ref[5:])
            elif ref.startswith("UPandaGF."):
                target = assemblies.get(ref)
            elif ref == "Cinemachine":
                target = CORE + ".cinemachine"
            else:
                continue
            if target not in (CORE, name):
                raise ValueError(f"{path.name} 引用了未声明的程序集 {ref}")
    validate_asset_references(output, guids)


def export_packages(output):
    output = output.expanduser()
    if output.is_symlink():
        raise ValueError("输出目录不能为符号链接")
    output = output.resolve()
    if output.exists() or ROOT in output.parents:
        raise ValueError("请指定仓库外尚不存在的输出目录")
    # 同级创建新目录以继承输出路径的访问权限，避免 Windows 临时目录的专用 ACL 随包移交。
    stage = output.parent / (".upanda-" + uuid.uuid4().hex)
    stage.mkdir()
    try:
        copy_files(stage)
        configure_packages(stage)
        validate_packages(stage)
        stage.rename(output)
    except BaseException:
        shutil.rmtree(stage)
        raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="已存在的父目录下的新目录")
    args = parser.parse_args()
    try:
        export_packages(args.output)
        print(f"已生成核心包与 {len(MODULES)} 个扩展包：{args.output}")
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError) as error:
        parser.error(str(error))
