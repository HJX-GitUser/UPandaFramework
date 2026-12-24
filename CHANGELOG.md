# Changelog

所有 Notable 变更记录在此文件。版本号遵循 [SemVer](https://semver.org/lang/zh-CN/)；UI 框架的分阶段验证证据保存在仓库外的 `优化记录/`，不随 UPM 包发布。

## [Unreleased]

- `IUIService.BeginOpen` 在加载中即可返回句柄。按代次取消、关闭和刷新面板，避免快速重开时的旧请求操作新面板。移除可写的 `panelDic` 和 `SetResourcesLoader`。
- 模态遮挡和同帧返回同时约束键盘、手柄导航。热重置统一收尾 Toast、面板请求、输入和暂停凭据。运行总览在独立 UI 入口也显示全局 Resources 引用。
- 场景加载提交前再次检查取消，后端受理卸载后才取消作用域。修复 NoAssetBundle 裸对象与程序集读取时机，合并同一 AB 资源的并发加载，按包释放租约。
- 编辑器和热更新按清单核对随包文件。面板校验器检查根组件、交互控件重名和 AB 资源路径。详见[公开接口变更](Documentation~/API.md)。
- 面板脚本分为业务文件和可重新生成的 `.Bindings.cs`。编辑器查找程序集时保留名称中的点号。

## [1.0.0-rc.1]

本次候选版合并以下三个优化阶段。0.9.10、0.9.11 和 0.9.12 用于区分变更范围，未单独发布。

- 以 15 个运行时程序集的[公开 API 基线](Documentation~/API.md)核对新增或缺失的签名。保留源项目已有的脚本 GUID 和 UI 兼容字段。
- [分包](Documentation~/MODULES.md)校验随附 DLL 及许可文件，排除版本待核实的 Asset Bundle Browser 和 Shader 教学素材。需要原有 AB 打包菜单时保留完整仓库。完整仓库的[第三方清单](THIRD_PARTY_NOTICES.md)仍有待核实项。
- 完整安装最低通过数为 187 项 EditMode、479 项 PlayMode，宿主和示例用例另计。

### 0.9.12 性能与跨平台

- 面板快照复用同一代的句柄，按层查询时直接遍历层栈。GPU 时序有时间戳时过滤重复结果，Windows 构建脚本可显式选择开发包进行性能验证。
- Unity 2022.2 起保留显示器的原始分数刷新率，存档与设置界面仍用整数 Hz。回放结束时还原原有物理模拟模式，支持按 Update 自动模拟的项目。

### 0.9.11 日志与 UI

- 日志目录显示、写入和文件跟读统一相对路径解析。相对路径以 `Application.persistentDataPath` 为根，绝对路径沿用原位置。无法写入时关闭文件输出并提示。
- 独立 uGUI 面板支持新输入后端，限制队列容量和每帧消费量，记录丢弃数量，修复面板隐藏后无法唤回及更改筛选后日志缺失。
- `UIManager.CopyOpenPanelsTo` 支持重用列表。建议按路径读取时使用 `OpenPanelsByPath`。保留 `panelDic` 和原有 `IUIService`。

### 0.9.10 启动与 CI

- 组件注入中触发关停时中断后续注入和就绪事件。注册失败及模块自行取消会通知失败，等待者取消只结束自己的等待。取消回调重入或抛错仍会执行关停清理。
- CI 在未配置外部宿主时生成独立项目，保留外部宿主选项。授权预检、工具回归与 Unity 验证分开报告。进程退出超时仍失败，PowerShell 额外记录报告写出后的时间、CPU 消耗与日志里程碑。

## [0.9.9]

### 0.9.9 可选模块与发布检查

- 提供本地 UPM 导出工具，生成核心包及玩法、任务、交互评分、回放、Cinemachine 五个可选扩展。保留原运行时程序集名与资产 GUID，默认完整包依赖不变。导出时排除跨模块示例和待核对的 Shader 教学素材。
- 新增 `UIManager.OpenPanelsByPath` 实时只读视图。保留 `panelDic` 兼容字段，修复外部置空后关闭模态面板中断、输入和暂停未释放的问题。
- AssetBundle 变体合并比较显式资源与文件夹收录项，按文件主名计数，移除变体后清理失效提示并保留其他同级警告。
- 日志设置统一到 `GameRootConfig.json` 的 `logConfig`，删除独立文件加载、组件上的重复配置、生成和导入菜单以及诊断窗口写盘功能。启动时缺少字段会补默认值。旧版根 JSON 读入后统一为 v2。
- 日志设置由 `UPGameRoot` Inspector 随场景保存，构建时对齐平台字段会保留日志和项目扩展设置。
- 修复出包后 `EnableDebugModel=false` 仍能打开预挂控制台的问题。配置生效前及关闭时停止订阅和显示，保留场景对象及图标。未定义 `OPEN_PLOG` 时也会应用错误过滤、格式和注入日志设置。
- 增加分包校验、19 项 EditMode 和 15 项 PlayMode 回归，框架最低通过数分别提高到 186 和 461。

### 0.9.8 性能采样与跨平台验证

- 新增可按需创建的 `FramePerformanceSampler`，记录帧间隔分位数、GC 分配、Unity 已分配内存采样峰值和可选 GPU 帧耗时。没有读数时显示样本数为零。
- 通过本地 HTTP 测试服务在下载中途断开连接，验证截断文件不能提交、旧版本仍可读、完整重试后新版本可用。
- 框架 PlayMode 通过数下限由 416 提升至 446。新输入后端另有模拟双手柄回归。

### 0.9.7 输入与载具

- 添加可选的组合键与长短按识别、虚拟按钮和摇杆。新输入后端可按设备 ID 隔离手柄并监听增删。保留原有 `IInputService` 和默认绑定。
- 载具环绕相机读取车辆输入服务，响应暂停和阻断 Gameplay 的上下文。无自定义动作时沿用鼠标轴。

### 0.9.6 任务提交、评分与测试进程

- 提交奖励时防止同一任务重入，重试跳过已确认步骤。任务存档 v2 兼容读取 v1。奖励到账后的异常可通过整单接收接口和业务端收据处理。
- 评分实体按宿主登记，多宿主时须指定目标。日志移至 `persistentDataPath/ScoringLogs`，支持异步持久化。
- Bash 测试脚本增加执行和退出时限。PowerShell 超时记录所处阶段与进程信息，Windows 可切换 Direct3D 11 复核。

### 0.9.5 示例资源与独立 UI

- 修复四个任务模板、六轴机械臂场景、体积云场景、暗角预制体与水面材质的旧引用，保留原 GUID。水面法线贴图改用线性 Normal Map 导入。
- 任务安装器按当前源码或包目录定位，验证已有定义，遇到重复 ID 或相同 Resources 路径时中止。源码模式仅补建缺失项，UPM 模式复用随包模板。
- 体积云复用矩阵和 MaterialPropertyBlock，避免改写共享材质。每组只走一次实例化绘制或逐片回退，空配置跳过绘制。
- UIManager 重设画布时重新检查缓存的 EventSystem。已禁用、父节点停用的事件系统不参与复用。基础 UI 相机预制体移除 URP 附加组件的固定引用，管线适配仍由 UIManager 负责。
- 新增 13 项 EditMode 和 2 项 PlayMode 回归，框架通过数下限分别调整为 167 和 416。详见[升级检查](Documentation~/MIGRATION-0.9.md)。

### 0.9.4 候选版（含 0.9.2 和 0.9.3 阶段）

- 0.9.2 生命周期与内存。面板关闭和事件提前退订时移除内置作用域中的登记。修复计时器回调关闭服务时的越界异常，释放已结束计时器持有的回调。降低面板池上限会立即回收超额空闲实例，新增 `UIManager.ClearPanelPool()`，游戏根收到低内存通知时也会清池。
- 0.9.3 程序集依赖。移除 26 条未使用的直接引用，任务、交互评分与回放模块不再引用基础玩法程序集。CI 检查可选模块的依赖方向。Cinemachine 适配器只匹配 2.x，保留 UPM 的 2.10.3 依赖。
- 0.9.4 开发工具。新增运行总览、服务安装器和流程状态脚本模板。日志控制台与编辑器共用 `FrameworkDiagnostics.CaptureRunning()`，避免查看独立 UI 时创建游戏根。
- 发布前验证。UPM 通过 UnityLinker 构建回调注册字典比较器裁剪规则。修复源码同步时漏掉内层 `ShaderLibrary/Library` 的问题，保留该目录原有的资产元数据。构建脚本与 Actions 检查非空平台产物。
- 补充 2 项 EditMode 和 4 项 PlayMode 回归，框架通过数下限分别提高到 154 和 414。

## [0.9.1] - 2026-12-21

### Fixed

- 设置面板生成器按脚本 GUID 定位安装目录，源码模式支持改名，UPM 模式校验并定位包内预制体，避免在 Assets 生成同名 Resources 资源。保留原 `PrefabPath` 常量，新增 `ResolvedPrefabPath`。
- 补齐 Tasks 示例编辑器对交互评分演示程序集的引用，修复导入示例时找不到 `DemoTaskHud` 和 `DemoInteractiveEntity` 的编译错误。
- 同步脚本拒绝包和宿主目录嵌套、重复安装或覆盖目标 Git 工作树。测试脚本检查进程退出码与 NUnit 报告，保留项目锁。PowerShell 只清理本轮启动的进程，完整报告写入后最多等待 60 秒退出。

### Changed

- CI 分别检出宿主与框架，覆盖 Assets 源码和本地 UPM 两种方式，UPM 的 EditMode 作业一并编译示例。只统计框架测试程序集，EditMode 最低 152 项通过，PlayMode 最低 410 项通过。
- 增加安装边界、清单合并、异常退出和设置面板资源回归。

## [0.9.0] - 2026-12-20

### Added

- `UPGameRoot` 在 Services 阶段调用同物体上的 `IGameServiceInstaller`，支持按根替换资源、存档、日志、音频、HTTP 和输入后端。原构造函数及默认装配保留。
- 单场景可通过 `StandaloneUI.Create(scene)` 创建 Overlay 画布和面板管理器，支持自定义参考分辨率及资源、日志服务。

### Changed

- 从 `UIManager` 分离路径注册、加载装配、面板池、层栈和模态控制。保留原有面板入口、序列化字段和资源租约语义。刷新模态遮挡时直接遍历层栈，避免为每次刷新创建临时列表。

### Fixed

- 在 `OnPause` 中关闭刚打开的模态面板时，停止已经过时的遮挡通知，避免其他面板仍处于暂停状态。
- 同路径注册不同面板类型时保留原映射。查询或关闭其他类型不会返回原面板或取消其加载请求。

## [0.8.4] - 2026-12-20

### Fixed

- **描边** 重建目标时排除整个代理层级，防止 URP 的 Fill 子节点被再次描边。测试分别校验 URP 的模板材质和外扩材质。
- **UI 相机** URP 下外部注册的 UI 相机使用与内置相机相同的最低深度，保留更高的业务设置。
- **UI 层栈** 已有模态窗口时，新打开的底层面板在 `OnOpen` 完成后接收 `OnPause`。交互和射线仍从入栈起阻断。
- **应用生命周期** 根节点就绪后订阅 `Application.lowMemory` 并转发给 `IAppLifecycle`，关闭时退订。
- **本地化** 并发加载共享一次成功初始化。取消后可重新加载，释放后丢弃迟到的语言表。

## [0.8.3] - 2026-12-20

### Fixed

- **池化面板** 每次出池在激活前创建新的 `OpenEvents`，刷新保留当前订阅，入池只释放本次打开的订阅。
- **存档恢复** 内存解码时遇到截断会保留原异常并报告数据损坏，允许从有效的 `.bak` 恢复。磁盘读错误仍向上传递。
- **流程切换** 新状态进入失败后保留来源 ID，关闭或重试不再重复退出旧状态。退出抛错或取消也会离开 `Transitioning`。
- **CI 判定** 每份 NUnit 报告必须至少有一个通过用例，失败或不确定结果会阻止通过。基线按通过数计算，跳过不计入。Bash 检查器使用 Python 3 标准库解析 XML。

- **DebugerInit FPS 在暂停时不断变大**：原实现用 `Time.deltaTime` 做 EMA，设置面板 `pauseGame` 把
  `Time.timeScale` 设为 0 后 `deltaTime` 衰减到 0、FPS 被算成无穷大。改为 `FrameRateCounter` +
  `Time.unscaledDeltaTime` 的固定窗口统计，暂停时仍显示真实帧率。
- **出包后帧率上限无效**：`Application.targetFrameRate` 在 `QualitySettings.vSyncCount > 0` 时被平台忽略，
  而默认 `display.vsync = true`。新增 `FrameRateSettingsApplier`（Order 90，最后应用）；修改帧率时自动关闭
  VSync，冲突时记录警告；`Unlimited` 仍是平台默认值 `-1`，不保证真正无上限。

### Added

- **Cinemachine 依赖**：`package.json` 新增 `com.unity.cinemachine@2.10.3`，UPM 导入时自动安装；
  源码拷贝需手动安装同版本。框架不强制引用 Cinemachine 程序集；新增可选程序集 `UPandaGF.Cinemachine`
  与 `SettingsCinemachineBinder`，可把 `graphics.fieldOfView` 写入虚拟相机镜头。
- **UI EventSystem 自动创建开关**：新增 `UIManager.AutoCreateEventSystem` 与
  `UPGameRootConfig.autoCreateEventSystem`（默认 true）。关闭后 UIManager 不再自动生成 EventSystem，
  缺少时输出一次警告；适合宿主已有统一 EventSystem/输入模块的项目。
- **设置消费与合规补强**：
  - 新增 `graphics.fieldOfView`，新增 `SettingsCameraBinder`（相机 FOV）与 `SettingsInputProfile`
    （鼠标/手柄灵敏度、死区、反转、震动、瞄准方式），供控制器/相机读取。
  - `GraphicsSettingsApplier` 消费 `graphics.renderScale`（`ScalableBufferManager`）。
  - 新增 `SettingsAudioMixerBinder`，
    支持 AudioMixer 五通道、全部静音和失焦静音；新增设置面板“试听音效”（运行时生成短音）。
  - 新增 `display.monitor` 与显示器下拉；`DisplaySettingsApplier` 通过 `Screen.GetDisplayLayout` /
    `Screen.MoveMainWindowTo` 切换显示器。
  - 新增 `SettingsVolumeBrightnessBinder`：反射写 URP/HDRP `ColorAdjustments.postExposure`，
    不硬依赖渲染管线程序集。
  - 新增 `privacy.termsVersion` / `privacy.consentUtc` 与 `SettingsConsent` 扩展
    （`NeedsConsent` / `Accept` / `Decline`），首启隐私流程可直接复用。
  - 分辨率行升级为 uGUI 下拉（支持“自动”与平台分辨率列表）；所有多选项设置（枚举、语言、显示器、分辨率）统一使用下拉框。
  - 修复设置面板内下拉列表被 `ScrollRect` 的 `RectMask2D` 裁剪、以及 Game 视图不显示的问题：模板/列表生成到独立的 `DropdownOverlay`，`SettingsDropdownCanvasFixer` 对齐列表 Canvas 的相机/平面距离；不再关闭 viewport 遮罩。
  - 修复下拉列表项 RectTransform 高度为负导致列表只显示一条细线的问题；模板/Item 改为显式 `anchoredPosition + sizeDelta`。
  - `SettingsJsonMerge` 支持对象数组按 `key`/`id`/`name` 合并，保留元素未知字段。
- **显示健壮性 / 安全模式 / 迁移**：
  - `DisplaySettingsApplier` 通过 `Screen.resolutions` 选择精确或最近分辨率，不支持时回退并写回实际值；
    应用异常自动回退窗口化 1280×720；Player 下两帧后校验实际分辨率。
  - 设置面板把 `display.width/height/refreshRate` 合并成一行“分辨率”，通过下拉选择平台支持的模式。
  - 新增 `SettingsSafeMode`：连续启动失败 2 次后强制窗口化、1280×720、低画质、UI 缩放 1；
    完整启动成功后清除；设置面板显示安全模式提示。
  - 新增 `ISettingsMigration` / `SettingsMigrationChain`：旧文件缺少 `schemaVersion` 按 0 迁移，
    未来版本/缺步骤迁移失败时回退默认值且不覆盖原文件；`SettingsStore` 用探针读取原始版本。
  - 新增 `SettingsMigrationRegistry`，项目可在启动前注册自定义迁移；新增 `SettingsJsonMerge`，
    保存时保留未知字段（对象递归合并、对象数组按 key 合并、无 key 数组整体替换）。
  - 新增迁移、安全模式、未知字段保留、分辨率选择测试。
- **设置体验补强**：
  - `graphics.preset` 现在会展开到 AA/阴影/纹理/渲染缩放子项，修复“预设 Low 但面板子项仍显示 High、
    切 Custom 后效果跳变”的问题；加载旧数据时也会按非 Custom 预设归一化。
  - `accessibility.uiScale` 由 `UIManager` 直接消费：启动和设置变化时自动 `SetUiScale`，不再需要业务手动接。
  - 设置面板接入 `UIFocusNavigator` + `UIFocusInputBinder`（手柄/键盘焦点、Cancel 关闭），移动端自动挂
    `UISafeArea`；新增“恢复本页默认”和预览剩余秒数。
- **本地多语言模块（P0）**：新增 `UPandaGF.Localization` 程序集与 `ILocalizationService`
  （内置 `zh-Hans`/`en`、catalog 合并、项目覆盖表、系统语言回退、缺失 key 策略、`Get/Format`）。
  `GameServices` 暴露 `Localization`；`UPGameRoot` 在 `Settings` 与 `UI` 之间新增 `Localization` 启动步骤。
- 设置面板接入本地化：标题/分类/设置项/选项/改键提示全部走 key，语言行可切换“跟随系统 + catalog 语言”；
  `SettingsText` 仅保留为无本地化服务时的中文兜底。新增 `LocalizedText`、`LocalizedTMPText`、`LocalizationBinder`。
- 新增编辑器工具 `UPandaGF/本地化/导入 CSV...`：CSV（key + 语言列）→ 项目 catalog + JSON 表，校验重复 key、
  语言码、占位符一致性与缺失翻译；输出到 `Assets/UPandaFrameworkLocalization/Resources/LocalizationProject/`。
- 新增配置 `UPGameRootConfig.localization`（内置/项目 catalog 路径、加载方式、预加载、缺失策略），
  并加入配置校验。
- 新增测试：本地化服务（加载/回退/覆盖/设置联动/损坏表）、CSV 解析校验、PlayMode 真实 Resources + `LocalizedText` 刷新。
- **系统设置面板（P0）**：`SettingsPanel` + `SettingsPresenter`，由描述表自动生成分区/设置行，支持
  即时生效、预览确认条、恢复默认（二次确认）、键位捕获改绑与冲突提示；面板布局运行时构建，
  预制体只需根节点（`Runtime/Resources/UI/SettingsPanel.prefab`），新增设置项不改面板。
  生成器菜单：`UPandaGF/UI/生成设置面板预制体`。
- 新增 Presenter/预制体 EditMode 测试：行生成、双向绑定、分区过滤、移动端隐藏“显示”、键位列表、预制体存在性。
- **系统设置服务（P0 核心）**：`ISettingsService` + `SettingsData` + `SettingsRegistry` 描述表 +
  `SettingsStore`（JSON 原子写/`.bak` 回退）+ Applier 管线（音频/画质/显示/输入）+ 预览提交/回滚/
  恢复默认/切后台与退出保存。设置与存档分离，默认路径 `persistentDataPath/Settings/settings.json`。
- 契约新增 `ISettingsService Settings`（`IGameServices`）；`UPGameRoot` 在 `Services` 与 `UI` 之间新增
  `Settings` 启动步骤，保证语言/UI 缩放/画质/分辨率在首个面板与首场景之前生效。
- 新增 EditMode 测试 `SettingsServiceTests`：描述表自检、字段↔描述一致性、默认值、归一化、
  持久化、预览提交/超时回滚、损坏备份恢复、平台可用性、键位覆盖、生命周期保存。
- 新增 [`Runtime/Core/Settings/README.md`](Runtime/Core/Settings/README.md) 作为设置系统入口与扩展说明。
- 新增可选示例 `Samples~/Settings`：`SettingsDemoController` 演示打开设置面板、消费 UI 缩放/灯光亮度/鼠标灵敏度、
  推荐配置/提交预览/恢复默认；`Settings/Editor/SettingsDemoBuilder` 可一键生成示例场景
  （`Assets/UPandaFrameworkDemos/Settings/SettingsDemo.unity`）。已加入 `package.json` 的 Samples 列表。

### Changed

- `IGameServices` 新增 `ISettingsService Settings`：自定义实现与测试替身需补该成员（未使用时可返回 `null`），
  属于契约破坏性变更；`GameServices` 已装配，`UPGameRoot` 已在 `Services` 与 `UI` 之间插入 `Settings` 启动步骤。

### Planned

- 基于 `ISettingsService` 的设置面板纵切（UI 框架已具备 `UISettingList`/`UISettingRow` 与 Observable）、
  1.0 前 API 冻结评审、旧 `panelDic` 收口。

## [0.8.2] - 2026-11-13

### Fixed

- 修复新输入后端数字键映射：`KeyCode.Alpha1–Alpha9` 不再错误映射到
  `LeftShift/RightShift/LeftAlt/…/ContextMenu`，默认 `Camera1/2/3` 恢复可用。
- `InputSystemBackend.Vertical/Horizontal` 补齐方向键；未映射按键改为只警告一次，不再静默。
- `UPGameRootConfigFile.Validate` 增加输入映射快速失败：axis 与 positive/negative 互斥、
  空数组、新后端不支持的轴名/按键。
- `InputService.Dispose` 后的行为与注释统一（Get* 返回 0/false，Bind/Unbind/PushContext 抛异常）。

### Added

- 输入后端映射补齐：小键盘、标点、`Insert/CapsLock/NumLock/ScrollLock/Print/Pause/Menu`、修饰键、
  鼠标侧键 `Mouse3/4`、手柄按钮 `KeyCode.JoystickButton0–15`。
- 契约扩展：`IInputService.GetButtonUp/Bind/Unbind/GetBindings`；`InputBinding` 下沉
  `UPandaGF.Contracts` 并新增 `Clone()`；新增 `InputContexts` 常量。
- **运行时改键基础设施**：`TryRebind`（保留键 + 同上下文冲突校验）、`TryCaptureKey`（捕获下一键）、
  `ResetToDefaults`、`GetDefaultBindings`、`ExportOverrides/ApplyOverrides`、`BindingsChanged` 事件；
  `InputBindingOverlay` + `InputBindingOverlayStore`（JSON 原子写 + `.bak` 回退）。
- **UI 焦点输入接线**：新增可选组件 `UIFocusInputBinder`（方向重复导航/Confirm/Cancel），
  默认绑定新增 `NavigateVertical`/`NavigateHorizontal`（UI 上下文）。
- `InputBackendFactory.UsesInputSystemBackend/SupportsAxis/SupportsKey` 与 `InputKeyMapping` 查询接口。
- 新增 EditMode 测试：映射回归（含 P0 数字键）、契约/上下文/暂停/Dispose、配置校验。

### Changed

- `InputService` 绑定表改为“上下文 → 动作”两级字典并维护有序快照；每帧查询不再拼接
  `"context/action"` 字符串，消除固定 GC 分配。
- Runtime/示例 7 个文件、34 行 `UnityEngine.Input` 直读迁移到 `InputBackendFactory.Create()` 后端；
  `VehicleInput`/`DemoPlayerController` fallback 不再硬编码旧后端；`LogListenerManager` 在 New-only 下
  禁用旧快捷键并一次性告警。
- `PauseMenuController`/`UIManager` 改用 `InputContexts` 常量；输入相关文档与 FAQ 更新。
- **输入系统代码整理**：实现集中到 `Runtime/Core/Input/`（`InputService`/`InputBackend`/`InputSystemBackend`/`PauseMenuController`），
  契约集中到 `Runtime/Contracts/Input/`（`IInputService`/`InputBinding`/`InputContexts`）；
  `InputAndTime.cs` 拆分为 `InputService.cs`、`InputBackend.cs` 与 `Runtime/Core/Services/GameTimeService.cs`；
  新增 [`Runtime/Core/Input/README.md`](Runtime/Core/Input/README.md) 作为输入系统说明入口。

## [0.8.1] - 2026-11-12

### Added

- UI 面板对象池：`[UILoadInfo(..., pool = true)]`、`UIManager.MaxPooledPerPath`、池命中/创建/回收诊断。
- 五层 UI 栈（`Background/Main/Popup/Guide/Toast`）与 `UIPanelHandle`：`OpenAsync`/`OpenInScopeAsync`/`CloseAsync`、`CloseTop`/`CloseAll`、`HandleBack`、模态暂停/输入上下文、Toast 队列。
- 热更新友好入口：非泛型 `OpenAsync(Type)`/`ClosePanel(Type)`/`GetPanel(Type)`/`ShowToastAsync(Type)`、`RegisterPanel`/`RegisterPanels`、`ResetForHotUpdate`。
- `UIEventScope`：`BasePanel.Events`/`OpenEvents` 自动解绑 UnityEvent、EventBus、EventCenter 与任意 `IDisposable`。
- 数据绑定：`Observable<T>`、`BoolObservable`/`FloatObservable`/`IntObservable`/`StringObservable`/`ColorObservable`、`CompositeDisposable`、`UIBinder`、`TMPUIBinder`、`UISafeArea`。
- 动态列表与设置行：`UIItemPool`、`UISettingItem`、`UISettingRow`（Toggle/Slider/Dropdown/Button/ReadOnly）、`UISettingList`（描述表驱动 + 行复用）。
- 焦点与缩放：`UIFocusNavigator`（默认焦点/方向导航/Submit/Cancel/Remember/Restore）、`UICanvasScale`、`UIManager.SetUiScale`/`IUIService.UiScale`。
- UI 相机渲染管线适配：`UICameraPipeline` 自动识别 Built-in/URP/HDRP；URP 默认方案 B（UI 相机 Overlay + 主相机 Camera Stack，无主相机时回退 Base），HDRP 追加 `HDAdditionalCameraData`（clearDepth），运行时切换管线会重新适配且不硬依赖 SRP 程序集。
- 工具链：`UIPanelValidator`（菜单 `UPandaGF/UI/校验面板配置`，CI 入口 `ValidateForCI`）、重写的 `UIAutoGenerator`（partial BasePanel + UILoadInfo + 事件桩，TMP 类型，无 `EditorApplication.update` 残留）、`Tools/ci/validate-ui-panels.*`。
- 文档：`Documentation~/MIGRATION-UI.md`。

### Changed

- `UIManager` 不再依赖静态单例；通过 `IUIService` 注入；面板实例化后注入 `IGameServices`/`IUIService` 到整棵子树。
- 重复打开已存在面板默认置顶并调用 `OnRefresh`，不再重复执行 `OnOpen`。
- 加载中关闭会取消本地 CTS；迟到资源只归还，不再注册/打开。
- `E_UI_Layer` 新增语义名（与旧名同值）与 `Toast` 层；场景层节点兼容新旧命名。
- `BasePanel` 控件缓存改为一次遍历，支持 TMP_InputField/TMP_Dropdown/Scrollbar/ToggleGroup，并跳过嵌套面板子树。
- `UICanvasRegister`/`UICameraRegister` 不再覆盖 Inspector 赋值；`ResetCanvas` 拒绝在有面板/加载中时切换。

### Fixed

- 预配置为 Overlay 的 URP UI 相机被 `UICameraPipeline` 强制改回 Base；现在保留 Overlay 与 Camera Stack。
- `UIAutoGenerator` 生成的脚本缺少 `OnOpen`/`OnClose`、包含不存在的类型名、`EditorApplication.update` 退订无效。
- 自定义 Canvas 缺层、EventSystem 输入模块不匹配、默认隐藏预制体未先激活导致的打开失败。
- 面板被外部销毁后记录残留；`OnOpen` 内自关闭的返回值语义。

## [0.8.0] - 2026-11-11

### Added

- 新 Input System 支持：`com.unity.inputsystem@1.11.2` 依赖、`InputSystemBackend`、按 Active Input Handling 自动选择后端。
- `InputSystemIntegrationTests`。

### Changed

- 输入轴映射：`Vertical`/`Horizontal` 支持键盘与手柄左摇杆；`Mouse X/Y`、`Mouse ScrollWheel` 保持旧观感。

## [0.7.1] - 2026-11-10

### Fixed

- URP 下描边不可见：改为双单 Pass 代理 Renderer（模板 + 描边），按渲染队列顺序绘制。
- Built-in 保持双 Pass 方案；序列化字段与组件 API 不变。

## [0.7.0] - 2026-11-09

### Added

- MIT 许可的 ExcelDataReader、三平台构建校验、UPM 包校验、中国版 CI 镜像说明。

### Changed

- `Samples~` 按示例拆分程序集；移除 Sword.rar。
