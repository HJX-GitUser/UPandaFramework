"""创建一次性 Unity 验证宿主，框架本身由同步或 UPM 安装脚本接入。"""
import argparse
import json
from pathlib import Path
import shutil
import uuid


HERE = Path(__file__).resolve().parent
PACKAGE = HERE.parents[1]
VERSIONS = ("2021.3.45f2c1", "2022.3.53f1c1")
# 两版编辑器共同的内置模块，空工程无需继承业务项目的插件、资产或缓存。
MODULES = """
    ai androidjni animation assetbundle audio cloth director imageconversion imgui
    jsonserialize particlesystem physics physics2d screencapture terrain terrainphysics
    tilemap ui uielements umbra unityanalytics unitywebrequest unitywebrequestassetbundle
    unitywebrequestaudio unitywebrequesttexture unitywebrequestwww vehicles video vr wind xr
""".split()


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def create_host(project, version, install, player):
    project = project.resolve()
    if project == PACKAGE or PACKAGE in project.parents or project in PACKAGE.parents:
        raise ValueError("宿主与框架应放在独立目录")
    dependencies = {"com.unity.test-framework": "1.1.33", "com.unity.ugui": "1.0.0"}
    dependencies.update({"com.unity.modules." + name: "1.0.0" for name in MODULES})
    # 源码安装时 Unity 不会自动读取 Assets 内的 package.json。UPM 模式则必须
    # 让包自身声明的依赖参与真实解析，避免空工程直接安装依赖掩盖漏项。
    if install == "assets":
        package = json.loads((PACKAGE / "package.json").read_text(encoding="utf-8-sig"))
        dependencies.update(package["dependencies"])

    project.mkdir()  # 拒绝复用已有目录，避免覆盖开发者工程或沿用旧产物。
    (project / "Assets").mkdir()
    (project / "Packages").mkdir()
    write_json(project / "Packages/manifest.json", {"dependencies": dependencies})
    settings = project / "ProjectSettings"
    settings.mkdir()
    (settings / "ProjectVersion.txt").write_text(f"m_EditorVersion: {version}\n", encoding="utf-8")
    # 测试同时覆盖两套输入，并允许编辑器回环 HTTP 夹具。Player 保留单输入及默认网络策略。
    identity = uuid.uuid4().hex
    (settings / "ProjectSettings.asset").write_text(f"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!129 &1
PlayerSettings:
  productGUID: {identity}
  companyName: UPandaQA
  productName: UPandaCI{identity[:8]}
  activeInputHandler: {0 if player else 2}
  insecureHttpOption: {0 if player else 1}
""", encoding="utf-8")
    if player:
        editor = project / "Assets/Editor"
        editor.mkdir()
        write_json(editor / "UPandaCIBuild.asmdef", {
            "name": "UPandaCIBuild",
            "includePlatforms": ["Editor"],
            "references": ["UPandaGF.Runtime", "UPandaGF.Assets", "UPandaGF.Contracts",
                           "UPandaGF.Core", "UPandaGF.Diagnostics", "UPandaGF.Editor"],
            "autoReferenced": False,
        })
        shutil.copyfile(HERE / "UPandaCIBuild.cs.txt", editor / "UPandaCIBuild.cs")
    print(f"已创建 Unity {version} 宿主 {project}，待安装 {install} 模式框架。")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path, help="尚不存在的宿主目录")
    parser.add_argument("--unity-version", choices=VERSIONS, required=True)
    parser.add_argument("--install", choices=("assets", "upm"), required=True)
    parser.add_argument("--player", action="store_true", help="生成 Player 构建入口")
    args = parser.parse_args()
    try:
        create_host(args.project, args.unity_version, args.install, args.player)
    except (OSError, ValueError, KeyError) as error:
        parser.error(str(error))
