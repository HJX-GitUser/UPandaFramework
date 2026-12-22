# 框架测试与验证

测试分为 `UPandaGF.Tests.EditMode` 与 `UPandaGF.Tests`。使用 Unity Test Framework，在 `Window → General → Test Runner` 分别选择 EditMode 和 PlayMode。需要聚焦单一模块时，可以按类名或程序集筛选。 [EditMode 程序集](EditMode/UPandaGF.Tests.EditMode.asmdef) · [PlayMode 程序集](PlayMode/UPandaGF.Tests.asmdef)

## 用例索引

| 范围 | 入口 |
| --- | --- |
| 计时、配置、流程、启动指标和场景归属 | [FoundationServiceTests](EditMode/FoundationServiceTests.cs) · [场景分类](EditMode/ScenePathClassificationTests.cs) · [场景提供者](EditMode/SceneServiceAssetProviderTests.cs) |
| 数据管线与编辑器护栏 | [Excel 二进制 v2](EditMode/ExcelBinaryV2Tests.cs) · [Excel 生成端链路](EditMode/ExcelGenerationPipelineTests.cs) · [编辑器护栏/AB 构建校验](EditMode/EditorGuardTests.cs) · [PlayerPrefs](EditMode/ExcelAndPlayerPrefsTests.cs) |
| 启动、回滚、状态机、槽位存档恢复和根装配 | [P0RegressionTests](PlayMode/P0RegressionTests.cs) · [P1RegressionTests](PlayMode/P1RegressionTests.cs) |
| 输入映射/契约/配置校验 | [InputMappingTests](EditMode/Input/InputMappingTests.cs) · [InputServiceContractTests](EditMode/Input/InputServiceContractTests.cs) · [InputRebindTests](EditMode/Input/InputRebindTests.cs) · [InputSystemIntegrationTests](EditMode/Input/InputSystemIntegrationTests.cs) |
| 输入改键与 UI 焦点接线 | [InputRebindTests](EditMode/Input/InputRebindTests.cs) · [UIFocusInputBinderTests](PlayMode/UIFocusInputBinderTests.cs) |
| 资源、请求协调、事件与销毁 | [FrameworkRegressionTests](PlayMode/FrameworkRegressionTests.cs) · [LifecycleRegressionTests](PlayMode/LifecycleRegressionTests.cs) · [CoordinationRegressionTests](PlayMode/CoordinationRegressionTests.cs) |
| UI 面板生命周期与打开竞态 | [UIPhase1RegressionTests](PlayMode/UIPhase1RegressionTests.cs) |
| UI 五层栈、模态、返回与 Toast | [UIPhase2LayerStackTests](PlayMode/UIPhase2LayerStackTests.cs) |
| UI 事件绑定/解绑与控件缓存 | [UIEventScopeTests](PlayMode/UIEventScopeTests.cs) |
| UI 面板池与诊断快照 | [UIPhase2LayerStackTests](PlayMode/UIPhase2LayerStackTests.cs)（`PooledPanelReusesInstanceWithoutReload`） |
| UI Observable 与数据绑定/安全区 | [UIBindingTests](PlayMode/UIBindingTests.cs) |
| UI 行池/设置描述表/焦点导航/UI 缩放 | [UIListAndFocusTests](PlayMode/UIListAndFocusTests.cs) |
| UI 面板校验器/脚本生成器 | [UIPanelToolingTests](EditMode/UIPanelToolingTests.cs) |
| UI 相机渲染管线适配 | [UICameraPipelineTests](PlayMode/UICameraPipelineTests.cs) |
| 系统设置服务/面板/迁移/安全模式 | [SettingsServiceTests](EditMode/Settings/SettingsServiceTests.cs) · [SettingsPresenterTests](EditMode/Settings/SettingsPresenterTests.cs) · [SettingsMigrationAndSafeModeTests](EditMode/Settings/SettingsMigrationAndSafeModeTests.cs) · [SettingsPanelSmokeTests](PlayMode/SettingsPanelSmokeTests.cs) |
| 本地化服务/CSV/场景刷新 | [LocalizationServiceTests](EditMode/Localization/LocalizationServiceTests.cs) · [LocalizationCsvTests](EditMode/Localization/LocalizationCsvTests.cs) · [LocalizationPlayModeTests](PlayMode/LocalizationPlayModeTests.cs) |
| 帧率统计 | [FrameRateCounterTests](EditMode/FrameRateCounterTests.cs) |
| 描边代理渲染、网格共享与层级接管 | [OutlinePlayModeTests](PlayMode/OutlinePlayModeTests.cs) |
| 平台、热更、序列化、回放与日志 | [PlatformCompatibilityTests](PlayMode/PlatformCompatibilityTests.cs) · [HotUpdateRegressionTests](PlayMode/HotUpdateRegressionTests.cs) · [SerializationMigrationTests](PlayMode/SerializationMigrationTests.cs) · [ReplayPerformanceTests](PlayMode/ReplayPerformanceTests.cs) · [LogConsoleRegressionTests](PlayMode/LogConsoleRegressionTests.cs) · [日志图标绑定](EditMode/LogConsoleIconTests.cs) |

部分 PlayMode fixture 会生成临时资产、构建 AssetBundle 或暂时修改场景列表。整套测试适合在隔离宿主中运行，并核对 fixture 清理结果。Editor 菜单中的日志、事件和交互评分自检是额外验证入口。 [生命周期 fixture](PlayMode/LifecycleFixtures.cs) · [协调 fixture](PlayMode/CoordinationFixtures.cs) · [回放 fixture](PlayMode/ReplayPerformanceFixtures.cs)

GitHub Actions 使用 GameCI 按程序集运行测试，再用 `check-test-results.sh` 校验 NUnit XML。每份报告必须有通过用例，失败或不确定结果都会阻止通过，跳过不计入通过数基线。本地 `run-tests.ps1` 传入 `-PackagePath` 时默认先用 `-quit` 预热编译，`run-tests.sh` 同步后直接运行测试。两种本地脚本均按测试平台运行，包含宿主测试。 [CI 说明](../Tools/ci/README.md)

## 1.0.0-rc.1 定向回归

- [启动边界](PlayMode/RootStartupBoundaryTests.cs)覆盖组件注入中关停、注册抛错、模块取消、等待者取消和清理重入。
- [文件输出与独立日志面板](PlayMode/LogOutputAndListenerTests.cs)覆盖绝对与相对目录、不可写降级、文件切换、并发积压、隐藏唤回和输入后端。
- [面板查询](PlayMode/UIPhase2LayerStackTests.cs)检查复用的句柄不会跨代生效。[性能采样](PlayMode/P1RegressionTests.cs)检查无效及重复 GPU 数据。
- [分辨率](EditMode/Settings/SettingsMigrationAndSafeModeTests.cs)与[物理回放](PlayMode/ReplayPerformanceTests.cs)同时覆盖旧版和新版 Unity 的不同平台接口。编译后可另行[核对公开 API](../Documentation~/API.md)。

## 0.9.9 定向回归

- EditMode 筛选 [LogConfigEditorTests](EditMode/LogConfigEditorTests.cs)，覆盖移除独立配置入口、根配置保存、无效文件保护、未知字段与元数据保留。

- PlayMode 筛选 [LogConfigStartupTests](PlayMode/LogConfigStartupTests.cs)，覆盖不同版本根配置的内嵌值、缺字段默认值、快照隔离、级别过滤、文件写入关闭和必需文本缺失。文件输出请在启用和未启用 `OPEN_PLOG` 的构建中分别验证。
- [LogConsoleRegressionTests](PlayMode/LogConsoleRegressionTests.cs) 覆盖预挂控制台、动态挂入和根节点显式引用的实例。验证关闭时阻止错误弹出、手动打开与后台入队，并核对根关闭后的退订和独立控制台行为。

- EditMode 筛选 `BundleVariantTests`，覆盖文件夹与显式分配、同名数量、修复后清理及其他警告保留。
- PlayMode 筛选 `UIPhase2LayerStackTests`，新增旧字段置空时的模态关闭、只读视图与旧字段隔离、销毁与重置回归。
- 在框架 Git 仓库运行 `python3 -B Tools/ci/test_export_upm.py`。分包的安装步骤及引用检查范围见[核心包与扩展](../Documentation~/MODULES.md)。

## 0.9.6 到 0.9.8 定向回归

- [任务提交](PlayMode/QuestTurnInTests.cs)覆盖逐项重试、入账收据、重入、读档续发、旧档和下一轮日常任务。[交互评分](PlayMode/ScoringHostTests.cs)覆盖同名实体、嵌套宿主、换绑、销毁和持久化日志。
- [输入扩展](PlayMode/InputExtensionsTests.cs)覆盖组合键、长短按、暂停、指针与摇杆。开启 `ENABLE_INPUT_SYSTEM` 后，用两个模拟手柄检查独占输入、按键捕获和设备移除。
- 在 [P1 回归](PlayMode/P1RegressionTests.cs) 中筛选 `VehicleOrbit` 和 `PerformanceWindow`。前者检查暂停、UI 阻断、旧表回退与禁用。后者检查采样上限、同帧去重和计数器释放。
- [下载中断](PlayMode/HotUpdateRegressionTests.cs)通过本机回环 HTTP 提前结束响应，核对旧清单、旧文件、重试结果与重新打开后的版本。

## 0.9.5 定向回归

- [模板完整性](EditMode/QuestTemplateAssetTests.cs)与[安装器](EditMode/QuestInstallerTests.cs)校验四个任务的 GUID、目标、前置关系、重复调用、同 ID 和同资源路径冲突。
- [六轴场景与相机](EditMode/RuntimeSampleAssetTests.cs)检查关节链、末端、材质与可选管线依赖。Git 包只读场景在临时副本中打开，测试结束后清理。
- [体积云](EditMode/CloudSampleTests.cs)检查场景和材质依赖、空引用、逐片回退、矩阵复用及材质隔离。[水面与暗角](EditMode/VignetteAndWaterAssetTests.cs)检查具体的 Shader、贴图导入设置及 FBX 子网格。画面仍需在 Built-in 图形环境下检查。
- [独立 UI](PlayMode/FrameworkRegressionTests.cs)检查停用父节点下的事件系统、缓存组件被禁用后重设画布，以及保留禁止自动创建的配置。

## 0.9.2 至 0.9.4 定向回归

- EditMode 的 `Timer_DisposeInsideCallbackCancelsPendingWork` 检查回调中关闭服务时能否安全取消新增的异步延时。
- PlayMode 的 `EarlyUnsubscribeRemovesRegistrationFromLongLivedScope` 覆盖提前退订，`ScopedPoolCyclesDoNotAccumulateCloseCallbacks` 检查预热后 256 次面板复用，均要求内置作用域登记回到基线。
- `ReducingPoolLimitReleasesIdleLeasesWithoutClosingLivePanels` 检查缩容、清池与租约归还，同时保留已打开和加载中的面板。`ConsoleDiagnosticsObserveStandaloneUIWithoutStartingGameRoot` 检查独立 UI 诊断不会拉起游戏根。
- 在 PlayMode 日志中搜索 `[UPandaPerf]`。耗时、Mono 堆变化和 GC 次数用于同环境对照。分配计数探针不可用时 `allocatedBytes=-1`。堆变化不能换算成总分配量，运行时间和堆变化均不作为通过条件。

## 安装与 CI 回归

- EditMode 的 `PlayerLinkerCanResolveDictionaryPreservationRules` 检查源码与 UPM 安装时的字典反射保留规则。升级时还需在开启裁剪的 Player 中执行字典编码、热更提交与重新读取。
- 构建脚本回归使用临时替身，验证空目录、缺少运行依赖、WebGL 关键文件不完整或零字节 APK 均不能通过。复制回归检查保留嵌套的 `ShaderLibrary/Library`，排除包根缓存。

- 分别使用 Assets 源码和 UPM 安装。EditMode 的 `SettingsPanelAssetTests` 校验预制体 GUID、运行时资源路径、生成器定位和包模式下的重复生成。仅在包安装时调用生成菜单，保留项目中已有的源码预制体。
- 按程序集筛选 `UPandaGF.Tests.EditMode` 和 `UPandaGF.Tests`，分别要求至少 187 和 479 项通过。宿主自带测试不计入框架基线。
- 在仓库根运行 `python3 Tools/ci/test_package_install.py` 与 `python3 Tools/ci/test_check_results.py`，验证同步目录、清单合并、重复安装、异常退出和报告校验。参见 [CI 指南](../Tools/ci/README.md)。

## 0.9.0 定向回归

在 PlayMode 中按类名筛选以下用例。

- `UIPhase1RegressionTests` 覆盖同路径注册冲突、按路径打开、错误类型查询与关闭、热更后重新注册。
- `UIPhase2LayerStackTests` 覆盖暂停回调中关闭模态面板、独立画布释放、迟到资源归还以及宿主画布保留。
- `P1RootCompositionTests` 对照默认装配与六项替换，检查资源读取、输入捕获、HTTP 宿主数量及外部服务的释放责任。

## 0.8.4 定向回归

- EditMode 筛选 `LocalizationServiceTests`，验证并发初始化、单个等待者取消、末表返回时取消并重试、服务释放后的迟到结果。
- PlayMode 筛选 `OutlinePlayModeTests` 和 `UICameraPipelineTests`，验证反复重建、材质和相机深度。在 URP 宿主验证模板与外扩两个渲染器。
- PlayMode 筛选 `UIPhase2LayerStackTests` 和 `P1RootCompositionTests`，验证模态层先后打开时的回调顺序和低内存事件。编辑器用例通过反射只调用测试根节点的订阅，避免向其他插件广播。升级 Unity 时应核对该事件的私有字段名称。

## 0.8.3 定向回归

- EditMode 筛选 `GameFlow_`，覆盖进入失败后关闭、重试、转入其他状态、重新进入来源状态，以及退出异常与取消。
- PlayMode 筛选 `PooledPanelReusesInstanceWithoutReload` 和 `SaveService`，覆盖 100 次面板复用、刷新、关闭、清池、主档截断、主备均损坏和文件占用。
- 在仓库根目录运行 `python3 Tools/ci/test_check_results.py`，对比两个检查器处理相同 NUnit 样本时的退出状态。定向测试不替代全量基线校验。

## 历史与发布验证

1.0.0-rc.1 在 Windows 本地通过下列测试。结果按环境分别统计，同一条用例可在不同环境重复执行。

| 测试环境 | EditMode | 框架 PlayMode | 独立用例 |
| --- | ---: | ---: | --- |
| Unity 2021.3.45f2c1 源码，旧输入 | 187 | 479 | 太空场景 2 项 |
| Unity 2021.3.45f2c1 本地 Git UPM，旧输入 | 187 | 479 | 太空场景 2 项 |
| Unity 2022.3.53f1c1 完整 `file:` 安装，Both | 259 | 481 | 示例 1 项 |

以上各组失败和跳过均为 0。独立太空场景、场景自带根和外部注入均经过观测、驾驶和返回。分包的仅核心、核心加任务与回放、全部扩展三种组合各通过 6 项。Windows Mono 下的 8 组根配置和控制台校验也已复跑。Android 仅构建 APK 并校验产物与签名，真机行为待验。

在本机用 [CI 宿主生成器](../Tools/ci/create_host.py) 再创建两套空白工程，分别使用 Unity 2021.3 源码与 Unity 2022.3 本地 UPM。Both 输入、无图形模式下各通过 259 项 EditMode 和 481 项框架 PlayMode。Windows IL2CPP 验证了 0.9.0 存档升级和损坏热更资源回退。WebGL 在同一独立 Edge 配置中先后启动两次，验证了旧档、资源清单和更新失败后的重新提交。

公开 API 与 0.9.9 完整 Both 安装对比，3,305 条原签名全部保留，新增 6 条。比对方法见[运行时 API](../Documentation~/API.md)。本地结果与 Actions 状态分开核对。

0.9.9 在 Unity 2021.3.45f2c1 源码和本地 Git UPM 宿主分别通过 186 项 EditMode、461 项 PlayMode 和 2 项太空场景测试。Unity 2022.3.53f1c1 空白工程安装完整 `file:` 包，启用 Both 双输入后端，导入六组示例并编译两份模板，通过 258 项 EditMode、462 项框架 PlayMode 和 1 项示例 PlayMode。上述各组无跳过。源码版 EditMode 写出报告后曾退出超时，单独复跑通过且退出码为 0。

在 Windows Mono 包中分别启用和禁用 `OPEN_PLOG`，每个包独立启动四次。验证无版本号时使用默认值、v1 内嵌设置和 v2 控制台开关。检查包内 Data 只有一份根 JSON，核对预挂控制台的订阅、入队、错误弹出和手动打开行为，以及 `openError` 过滤、启动快照隔离和运行期间文件内容不变。

分包使用三个额外的独立空白工程。Unity 2022.3 分别验证仅核心、核心加全部扩展，Unity 2021.3 验证核心加任务与回放。每种组合通过 6 项 PlayMode 冒烟测试，核对事件派发、实际程序集、类型和锁文件。未安装相机扩展的两组均未引入 Cinemachine。

0.9.8 的隔离宿主实测如下。两种安装方式包含相同用例。开启新输入后端后会额外编译输入映射和模拟手柄测试。

| 宿主 | 通过数 |
| --- | --- |
| Unity 2021.3.45f2c1，源码与本地 Git UPM | 每种方式分别通过 167 项 EditMode、446 项 PlayMode、2 项太空场景，包含外部注入、场景自带根和独立入口。 |
| Unity 2022.3.53f1c1，空白工程本地 `file:` 包，Active Input Handling 为 Both | 239 项 EditMode、447 项框架 PlayMode、1 项示例 PlayMode，另导入六组示例、编译两份脚本模板。 |

以上运行均无跳过，各测试进程正常退出。Windows IL2CPP 用 0.9.0 创建的存档和场景核对升级，覆盖交互日志读回、拒绝损坏的暂存资源及重试成功。HTTP 中断回归使用本地回环服务。实体手柄和移动设备仍需单独验收。

0.9.5 在 Unity 2021.3.45f2c1 的源码宿主（Direct3D 11）和本地 Git UPM 宿主各通过一轮完整验证。每轮包含 167 项 EditMode、416 项 PlayMode、2 项太空场景测试，零跳过，所有进程正常退出。场景测试覆盖主工程入口（外部注入和场景自带游戏根）及独立启动。

Unity 2022.3.53f1c1 空白工程通过本地 `file:` 包导入六组示例并编译两份脚本模板，验证了 167 项 EditMode 与 3 项 PlayMode。两版 Unity 的无图形批处理都出现过写完 XML 后退出超时，超时的运行按失败记录。复测时请同时核对进程退出码和测试结果。

0.9.4 候选版的隔离工程记录如下，原始报告保存在框架仓库外。这些数字描述当次验证范围，复测时请单独记录结果。

| 环境 | 已验证范围 |
| --- | --- |
| Unity 2021.3.45f2c1，源码与本地 Git UPM | 每种安装方式均通过 154 项 EditMode、414 项 PlayMode，另通过主工程和独立入口各一项太空场景验证。场景用例单列，不计入框架基线。 |
| Unity 2022.3.53f1c1，空白宿主与本地 file 包 | 导入六组示例并编译两份脚本模板，通过 154 项 EditMode 与 3 项 PlayMode。未在此宿主执行全量 PlayMode。 |
| Windows Player | Unity 2021 运行独立太空场景。Unity 2022 从 0.9.0 Mono 升级至 0.9.4 IL2CPP，读回旧档，拒绝损坏的本地热更包并成功重试。 |
| WebGL 与 Android | WebGL 在无头 Edge 中完成启动、资源加载、存档读写和关闭。Android 完成 APK 构建、包内容与签名检查，尚需真机运行验证。 |

发布前还需在目标项目复核首场景、目标平台主包与清单、可选热更、存储恢复和所用玩法。
