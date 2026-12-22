# 选择核心包与扩展

现有项目可继续使用完整 Git UPM 或 Assets 源码。需要精简依赖时，可以从同一份 Git 工作树导出六个本地 UPM 包。核心与完整包都使用 `com.upanda.framework` 这个包名。切换前请备份项目，在副本中移除原安装，避免重复的程序集、资源 GUID 和 Resources 路径。

## 导出

在框架 Git 仓库根目录运行以下命令。需要 Git 和 Python 3.9 或更新版本，无需额外 Python 库。

```sh
python3 -B Tools/ci/test_export_upm.py
python3 -B Tools/ci/export_upm.py ~/UPandaPackages
```

Windows 也可使用 `py -3`。请把示例输出路径替换为 **Unity 项目外** 的新目录，其父目录须已存在。若框架检出在 `Assets/upanda-framework`，请使用 `../../../UPandaPackages` 或项目外的绝对路径。导出读取 Git 跟踪文件的当前内容，包含未提交修改。要复现某个发布版本，请使用对应提交的干净检出。导出不会替换已有目录，也不会修改项目清单。

## 安装

在 Unity Package Manager 中选择 **Add package from disk**，先打开核心目录下的 `package.json`，再依次添加需要的扩展。也可直接编辑宿主 `Packages/manifest.json`。以下片段假设 Unity 工程和 `UPandaPackages` 是同级目录，请合并到原有 `dependencies`，保留宿主的其他条目。

```json
{
  "dependencies": {
    "com.upanda.framework": "file:../../UPandaPackages/com.upanda.framework",
    "com.upanda.framework.tasks": "file:../../UPandaPackages/com.upanda.framework.tasks"
  }
}
```

| 包名 | 主要程序集 | 内容 |
|---|---|---|
| `com.upanda.framework` | `UPandaGF.Runtime` 等 | 启动、契约、基础服务、资源、UI、音频、存档、多语言、诊断与通用编辑器工具。保留 Input System 和 TextMeshPro 依赖。 |
| `com.upanda.framework.gameplay` | `UPandaGF.Gameplay` | 载具、机械臂、描边、自由相机、状态机和设置绑定。 |
| `com.upanda.framework.tasks` | `UPandaGF.Gameplay.Tasks` | 任务系统及随附的 Resources 任务定义。 |
| `com.upanda.framework.scoring` | `UPandaGF.Gameplay.InteractiveScoring` | 交互评分与检查工具。 |
| `com.upanda.framework.replay` | `UPandaGF.Gameplay.Replay` | 录制、回放与编辑器工具。 |
| `com.upanda.framework.cinemachine` | `UPandaGF.Cinemachine` | 虚拟相机设置绑定，单独引入 `com.unity.cinemachine@2.10.3`。 |

每个扩展仅依赖同版本核心包及表中注明的外部包。使用扩展类型的业务 asmdef 仍需显式引用对应运行时程序集。切换前检查场景、预制体和代码中依赖的组件，特别是 `SettingsCameraBinder` 属于玩法包，`SettingsCinemachineBinder` 属于相机扩展。扩展编辑器代码分别编入对应的 `.Editor` 程序集，使用程序集名反射查找这些编辑器工具的脚本需要调整。

## 校验和发布边界

- 分包保留运行时程序集名、原脚本和资产的 `.meta`。共用父目录及新生成的 asmdef 分配稳定的独立 GUID。导出检查内部程序集依赖、重复 GUID 及常用 Unity 文本资产对其他扩展或已剔除资产的引用。外部包、运行时字符串加载和用户项目中的序列化引用仍需在 Unity 中验证。
- 生成的包不含 `Tests`、`Samples~`、跨模块演示、教学场景和 `Runtime/Shader`。需要 `UPandaGF.Visuals`、暗角预制体、教学 Shader 或完整回归环境时，请保留完整安装。不要把完整包的示例直接导入只装了核心的工程。
- 核心包随附完整仓库的第三方声明和许可文本。其中 Shader 教学素材、XR 暗角资产及其引用路径仅存在于完整仓库。发布前请复核第三方声明、上游版本和本次导出的文件清单。导出命令只生成本地目录，不发布到注册表。
