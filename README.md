# UPandaFramework

Unity 客户端基础框架。`UPGameRoot` 负责启动和服务装配，运行时提供场景、资源、热更、UI、音频、存档、输入、HTTP、对象池、日志、系统设置、本地多语言和帧调度，`Runtime/Game` 提供可选玩法组件，`Editor` 提供打包与内容工具。以源码方式导入时，请一并保留 `.meta`，以便 Unity 恢复脚本、场景、预制体和材质引用。

**0.9.9**　新增[核心包与五个可选扩展](Documentation~/MODULES.md)和[按路径只读查询面板](Runtime/UI/UIMgr/README.md)的接口，修复 [AssetBundle 变体](Editor/AssetBundleTools/README.md)混用文件夹与单个资源时的误报和漏报。现有完整安装可直接升级。

**开发工具**　在 Unity 打开 `UPandaGF → 框架 → 运行总览`，播放时查看启动步骤、资源引用、场景作用域、计时器和面板池。独立 UI 场景也可以直接查看。参见[脚本模板与运行总览](Editor/README.md)和[面板池回收](Runtime/UI/UIMgr/README.md#面板池与诊断)。

安装方式请任选一种。

- **UPM（推荐）**：Package Manager → Add package from git URL，按所在网络环境二选一填写：
  - Gitee：`https://gitee.com/he-jinxian/upanda-framework.git#master`
  - GitHub：`https://github.com/HJX-GitUser/UPandaFramework.git#main`

  两个地址指向同一份代码，分支名取各自默认分支（Gitee 为 `master`，GitHub 为 `main`），也可把后缀换成具体 tag 固定版本。需要宿主已安装 Git，并确认 TextMeshPro、Input System 与 Cinemachine 依赖可解析；UPM 安装时 `com.unity.cinemachine@2.10.3` 会自动安装。
- **源码拷贝**：把整个 `upanda-framework` 目录（含 `.meta`）复制到 `Assets/upanda-framework`。
- **本地分包**　从框架仓库[导出独立 UPM 包](Documentation~/MODULES.md)，先装核心，再按需选装玩法、任务、评分、回放和 Cinemachine。仅核心不引入 Cinemachine。

同一个项目只保留一种安装方式。完整 UPM 项目需要运行包内测试时，在宿主 `Packages/manifest.json` 的顶层 `testables` 数组中加入 `com.upanda.framework`，保留已有条目。设置面板菜单会定位包内资源。源码项目可用该菜单在当前框架目录重新生成。详见[两种安装方式的验证](Tools/ci/README.md#验证两种安装方式)。

最低版本为 **Unity 2021.3 LTS**。框架使用 Unity 2021.3.45f2c1 与 2022.3.53f1c1 做本地验证。输入后端、安装方式和平台覆盖范围见[测试说明](Tests/README.md)。

[Gitee](https://gitee.com/he-jinxian/upanda-framework.git) · [GitHub](https://github.com/HJX-GitUser/UPandaFramework.git) · [常见问题](Documentation~/FAQ.md) · [0.9.9 升级检查](Documentation~/MIGRATION-0.9.md)

> 历史验证报告保存在框架仓库外，随包提供[测试说明和验证范围](Tests/README.md)。

## 集成到 Unity 项目
1. 导入框架目录及 `.meta`，在 Package Manager 确认 uGUI、TextMeshPro、Input System 可用。源码安装时仅在使用虚拟相机集成时需要 Cinemachine 2.x。运行时输入后端按工程的 Active Input Handling 自动选择：启用新 Input System 时使用 `InputSystemBackend`，否则回退旧 Input Manager。0.8.2 起新后端支持方向键、小键盘/标点/系统键、鼠标侧键（Mouse3/4）与 `JoystickButton0–15` 手柄按钮；轴名仍只支持 `Vertical/Horizontal/Mouse X/Mouse Y/Mouse ScrollWheel`，自定义轴请迁移 `InputAction`。设置系统改键使用 `IInputService.Bind/Unbind/GetBindings` 与 `InputContexts` 常量。使用 HybridCLR 程序集加载、URP 效果或运行测试时，再核对对应宿主依赖。
2. 在启动场景通过 `UPandaGF → 创建UPGameRoot` 创建根节点。该菜单只添加根节点。需要示例时先导入 [Startup](Samples~/README.md)，手动挂载 `GameLaunchExample`。每个应用只保留一条启动流程，将启动场景加入 Build Settings。
3. 在 Inspector 选择资源模式。编辑器直读使用 AssetDatabase。Player 可直接使用 `Resources` 目录，或使用 AssetBundle（先按目标平台打包并生成 `assetData.assetref`）。保存场景会把根配置导出到 `Assets/StreamingAssets/Data/GameRootConfig.json`。v2 中的 `logConfig` 负责日志输出，`EnableDebugModel` 负责控制台显示。详见[日志输出设置](Runtime/Diagnostics/README.md#配置日志输出)。
4. 在 `GameLaunchExample` 上将 `firstScene` 改为工程中实际存在的场景路径，或在自己的入口等待根就绪，再调用 `root.Services.Scenes.LoadAsync(...)`。AB 场景使用清单登记的完整路径。接入热更前，先验证随包资源能启动。

**Cinemachine**　完整 UPM 和本地相机扩展会自动解析 `com.unity.cinemachine@2.10.3`，可选适配器程序集 `UPandaGF.Cinemachine` 在检测到 2.x 时启用。业务 asmdef 直接使用 `CinemachineBrain` 或 `CinemachineVirtualCamera` 时需要引用 `Cinemachine`。源码拷贝可按需手动安装同版本。适配器支持 2.x，升级到 3.x 前请检查业务及预制体对旧适配器的引用。设置系统的 `graphics.fieldOfView` 默认由 玩法模块的 `SettingsCameraBinder` 作用于真实 `Camera`。若要驱动虚拟相机，可挂 `SettingsCinemachineBinder`，或在设置变更事件中读取该值并写入 `CinemachineVirtualCamera.m_Lens.FieldOfView`。

[启动与配置](Runtime/Composition/GameRoot/README.md) · [启动示例](Samples~/Startup/GameLaunchExample.cs) · [AssetBundle 打包](Editor/AssetBundleTools/README.md)

```csharp
using System.Threading;
using System.Threading.Tasks;
using UPandaGF;

public static class AppEntry
{
    public static async Task OpenAsync(UPGameRoot root, string scenePath, CancellationToken token)
    {
        await root.WaitUntilReadyAsync(token);
        await root.Services.Scenes.LoadAsync(scenePath, token: token);
    }
}
```

`WaitUntilReadyAsync` 可等待已有的共享启动结果。调用者负责处理异常和自己的加载界面。接入了 `GameLaunchExample` 的场景由该示例负责首场景跳转。根节点会扫描场景中的 `IGameServicesConsumer` 和 `IUIServiceConsumer`。动态创建的对象用 `services.Inject(gameObject, root.UI)` 补注入。省略第二个参数时只注入游戏服务。 [服务装配](Runtime/Core/Services/README.md)

## 按场景选择启动方式

- 完整项目通过 `UPGameRoot` 注入服务。需要替换存档、资源等实现时，参考[启动时替换服务](Runtime/Composition/GameRoot/README.md#启动时替换服务)。
- 只依赖 uGUI 和 Resources 的独立场景可使用 [StandaloneUI](Runtime/UI/UIMgr/README.md#独立场景)。同一场景支持两种入口时，优先使用宿主注入的 `IUIService`，确认没有启动根后再创建独立画布。

## 程序集

| 程序集 | 内容 |
| --- | --- |
| `UPandaGF.Contracts` | 服务接口、公共枚举、资源租约。 |
| `UPandaGF.Diagnostics` | 日志原语（PLogger / LogService / LogConfig）与 uGUI 日志面板；`autoReferenced = true`，默认自动引用。 |
| `UPandaGF.Core` | 启动生命周期、时间/输入/计时器/配置/流程/场景/作用域、系统设置、事件、单例、PublicMono、HTTP。 |
| `UPandaGF.Assets` | Resources / AssetBundle / StreamingAssets、下载、热更、对象池、清单序列化。 |
| `UPandaGF.UI` | UIManager、面板基类、UI 辅助组件、内置设置面板与本地化文本组件。 |
| `UPandaGF.Audio` | AudioMgr、可选的 AudioMixer 设置绑定与试听。 |
| `UPandaGF.Save` | 槽位存档、PlayerPrefs、Excel 表读取。 |
| `UPandaGF.Localization` | 本地多语言：内置/项目 catalog、JSON 表、系统语言与回退、语言切换事件。 |
| `UPandaGF.Gameplay` / `.Tasks` / `.InteractiveScoring` / `.Replay` | 可选玩法模块；`autoReferenced = false`。 |
| `UPandaGF.Cinemachine` | 可选的 Cinemachine 设置联动（`SettingsCinemachineBinder`）；依赖包内声明的 Cinemachine 2.10.3。 |
| `UPandaGF.Runtime` | 组合根（UPGameRoot / GameServices / 日志控制台）。直接引用 Contracts、Core、Assets、UI、Audio、Save、Localization 和 Diagnostics。 |
| `UPandaGF.Visuals` | Shader 目录边界，具体效果仍受渲染管线和材质配置约束。 |
| `UPandaGF.Samples.*` | `Samples~` 内的可选示例（导入后才有 `UPandaGF.Samples.Startup` 等程序集）；模块内演示另有独立程序集。`autoReferenced = false` 只关闭预定义程序集的自动引用。场景、预制体或业务代码引用的运行时演示仍可进入 Player。 |
| `UPandaGF.Editor` | Editor 工具，引用运行时与玩法模块，以及 ExcelDataReader DLL（MIT）。 |
| `UPandaGF.Tests.EditMode` / `UPandaGF.Tests` | EditMode 单元测试与 PlayMode 集成回归。 |

0.4.0 → 0.5.0 的程序集、命名空间与目录迁移见 [迁移指南](Documentation~/MIGRATION-0.5.md)；业务代码需要把 `using UPandaGF.RunTime.*` / `ReplaySystem` / `AssetBundleBrowser` 替换为新命名空间，并补充直接引用的模块程序集。日志面板替换见 [0.6 迁移指南](Documentation~/MIGRATION-0.6.md)，UI 面板生命周期/层栈/绑定升级见 [UI 迁移指南](Documentation~/MIGRATION-UI.md)。

## 核心模块

| 模块 | 文档 |
| --- | --- |
| 启动和应用服务 | [GameRoot](Runtime/Composition/GameRoot/README.md) · [Contracts](Runtime/Contracts/README.md) · [服务与场景作用域](Runtime/Core/Services/README.md) |
| 输入与暂停 | [输入系统](Runtime/Core/Input/README.md) · [暂停/时钟/计时](Runtime/Core/Services/README.md) |
| 系统设置 | [设置服务与扩展](Runtime/Core/Settings/README.md) · [设置面板](Runtime/UI/UIMgr/SettingsPanel.cs) · [设置契约](Runtime/Contracts/Settings/ISettingsService.cs) |
| 本地多语言 | [本地化模块](Runtime/Localization/README.md) · [本地化契约](Runtime/Contracts/Localization/ILocalizationService.cs) |
| 资源与内容更新 | [资源与平台存储](Runtime/Assets/AssetsMgr/README.md) · [AB 加载](Runtime/Assets/AssetsMgr/AssetBundleMgr/README.md) · [资源入口与场景](Runtime/Assets/SourcesLoadMgr/README.md) · [启动热更](Runtime/Assets/HotUpdate/README.md) |
| HTTP 与文件下载 | [HTTPTool](Runtime/Core/HTTPTool/README.md) · [Downloader](Runtime/Assets/DownloadMgr/README.md) |
| UI、音频与复用 | [uGUI](Runtime/UI/UIMgr/README.md) · [音频](Runtime/Audio/AudioMgr/README.md) · [对象池](Runtime/Assets/ObjPool/README.md) |
| 运行基础 | [单例](Runtime/Core/Singleton/README.md) · [事件](Runtime/Core/EventCenterModule/README.md) · [PublicMono](Runtime/Core/PublicMono/README.md) · [扩展方法](Runtime/Core/Extend/README.md) |
| 存档与诊断 | [存档、Excel 与 PlayerPrefs](Runtime/Save/StorageDataMgr/README.md) · [序列化](Runtime/Assets/Serialization/README.md) · [日志](Runtime/Diagnostics/README.md) · [日志控制台](Runtime/Composition/LogConsole/README.md) |

## 玩法与制作工具

| 模块 | 文档 |
| --- | --- |
| 目标与流程 | [任务](Runtime/Game/TaskSystem/README.md) · [交互评分](Runtime/Game/InteractiveTaskScoringSystem/ReadMe.md) · [分层状态机](Runtime/Game/StateMachine/README.md) |
| 模拟与回放 | [场景回放](Runtime/Game/ReplaySystem/README.md) · [机械臂 CCD](Runtime/Game/RobotCCDIK/README.md) · [车辆与相机](Runtime/Game/VehicleSystem/README.md) |
| 视觉与示例 | [自由相机](Runtime/Game/SimpleCameraControl/README.md) · [Cinemachine 设置集成](Runtime/Game/Cinemachine/README.md) · [描边](Runtime/Game/OutLine/README.md) · [暗角](Runtime/Game/Vignette/README.md) · [Shader 与案例](Runtime/Shader/README.md) · [排序示例](Runtime/Game/Study/README.md) |
| 工具链 | [Editor 工具索引](Editor/README.md) · [AssetBundle 打包与发布](Editor/AssetBundleTools/README.md) · [示例入口](Samples~/README.md) |

## 构建与发布

框架的 Player 构建入口会对齐启动配置并执行 Unity 构建。使用随包 AssetBundle 时，需要单独生成目标平台的 AB、主包和资源清单，使它们与 `bundleTarget`、`LoadAssetPath` 和首场景配置一致。编辑器直读和 Player 的资源来源不同，应分别验证首场景加载。Actions 使用 `FrameworkBuildPipeline` 的平台方法。本地脚本 `build-player.ps1` 和 `build-player.sh` 调用 `BuildFromCommandLine`；Android 要求工程路径只含 ASCII 字符（Android Tools 限制）。 [构建入口](Editor/README.md) · [打包与发布](Editor/AssetBundleTools/README.md) · [CI 脚本](Tools/ci/README.md)

资源内容更新由 `enableAssetUpdate` 控制，`GameLaunchExample` 的程序集加载由 `loadHotUpdateScripts` 独立控制。按发布需要启用并分别验收。导入随附示例时，按模块文档检查序列化引用和渲染管线。 [内容更新](Runtime/Assets/HotUpdate/README.md) · [示例索引](Samples~/README.md)

## 验证与源码维护

- 在 Unity Test Runner 中运行 EditMode 与 PlayMode。部分 fixture 会临时创建资源、AB 或修改构建场景，完整测试适合在隔离宿主运行。 [测试入口](Tests/README.md)
- CI 脚本在 `Tools/ci/`：EditMode/PlayMode、结果 XML 校验（通过数须达到基线，失败、全跳过或不确定结果均拦截）与三平台构建；GitHub Actions 工作流见 `.github/workflows/ci.yml`。 [CI 说明](Tools/ci/README.md)
- [分版本验证记录](Tests/README.md#历史与发布验证)列出各版安装方式、场景回归与跨平台检查范围。Android 仍需目标设备验收。
- C# 与 Markdown 文件遵循仓库的编码和行尾配置。新增 Unity 资源或移动资源时保留正确的 `.meta`。运行时调用 UnityEditor API 要处于编辑器编译条件内。 [源码格式](.editorconfig)

框架原创部分采用 MIT 许可。随仓库提供的第三方代码、库和资产遵循各自的许可。 [LICENSE](LICENSE) · [第三方声明](THIRD_PARTY_NOTICES.md)
