# 0.9.0 到 1.0.0-rc.1 升级检查

本次保留原有场景、资源路径、组件脚本 GUID 和公共契约。已使用默认启动流程的工程可以沿用原入口。建议在工程副本中先验证以下行为。

## 从 0.9.9 升级

1. 沿用 `GameRootConfig.json` v2 和内嵌 `logConfig`。[文件输出](../Runtime/Diagnostics/README.md#文件输出)的相对目录统一以 `Application.persistentDataPath` 为准。更新日志收集脚本，历史日志留在原位置。绝对目录需有写入权限。
2. 组件初始化时主动关停会取消就绪等待，后续组件不再注入。业务注册抛错和模块自身取消会触发失败事件，主动关停与单个等待者取消无需弹启动失败提示。详见[启动时序](../Runtime/Composition/GameRoot/README.md)。
3. 查询已打开面板可直接使用 `OpenPanelsByPath`，需要按层遍历时用 `GetOpenPanels` 或复用列表的 `CopyOpenPanelsTo`。详见 [UI 迁移](MIGRATION-UI.md)。
4. 保留默认完整安装时依赖不变。切换[独立分包](MODULES.md)前确认项目是否依赖内置 AssetBundle 打包菜单、Visuals、教学素材或演示。建议先核对[运行时 API](API.md)，再验证业务场景的序列化引用、动态资源路径及存档升级。

## 从 0.9.8 升级

1. 原有完整安装可以继续使用。只需核心或部分玩法时，请在项目副本中按[分包说明](MODULES.md)切换，确认场景、预制体、业务 asmdef 和 Resources 路径均有对应模块。使用教学 Shader、Visuals 或跨模块演示的项目请保留完整安装。
2. `UIManager.panelDic` 已移除。按路径读取用 `OpenPanelsByPath`，遍历时需要关闭面板请用 `GetOpenPanels()` 的快照。自定义 `IUIService` 需要实现 `BeginOpen(Type, object)`，让调用方可以按代次取消加载。
3. 对混用目录和单独分配资源的 AssetBundle 变体重新检查。比较时按区分大小写的文件主名计数，忽略扩展名和路径。若出现新警告，请确认同名文件的份数和额外分配项。
4. 日志设置只保存在 `GameRootConfig.json` 的 `logConfig` 中。已移除独立文件、组件上的日志字段和手动生成、导入工具。升级前若有自定义值，请在 `UPGameRoot → 日志与调试 → 日志输出设置` 填入并保存场景。v1 和未标明版本的根配置读入后统一为 v2，缺少的字段使用默认值。启动代码由根节点初始化日志，项目脚本不再单独初始化 `DebugerInit`。[日志配置说明](../Runtime/Diagnostics/README.md#配置日志输出)
5. `EnableDebugModel=false` 会禁止根节点管理的控制台订阅和打开，包括错误自动弹出。需要保留手动打开时，请开启调试并关闭控制台的 `OpenOnError`。未定义 `OPEN_PLOG` 时，`PLogger.InitLog` 仍会应用 `openError` 等运行设置，请核对根配置的错误开关。

## 从 0.9.5 升级

1. 备份任务存档及对应的钱包数据。任务 v2 可以读取 v1，旧版本无法保证读取 v2。`TurnInQuest` 在奖励接收器缺失时保留有奖任务的待提交状态。接收器抛错后请保存进度，重试会跳过已确认步骤。若业务可能已入账再抛错，请按[整单奖励接口](../Runtime/Game/TaskSystem/README.md#奖励失败后重试)持久化收据。
2. 同时运行多个评分宿主时，`TaskDataManager.Instance` 返回 `null`。把实体放到对应宿主下或显式调用 `BindHost`。保存日志后使用返回的完整路径。WebGL 等待 `SaveReplayLogAsync`，旧日志可从原路径读回。[评分接入](../Runtime/Game/InteractiveTaskScoringSystem/ReadMe.md)
3. 旧输入绑定无需迁移。自定义输入服务驱动载具时，请提供 `CameraOrbitX` 和 `CameraOrbitY`。菜单打开后检查相机不再转动。新输入后端按本次运行的设备 ID 选手柄，断开重连后重新确认映射。[输入说明](../Runtime/Core/Input/README.md)
4. [性能采样](../Runtime/Diagnostics/README.md)默认关闭。需要 GPU 数据时在目标 Player 开启 Frame Timing Stats，采样完成后释放计数器。测试脚本同时检查报告和进程退出码，详见 [CI 说明](../Tools/ci/README.md)。

## 检查安装和模块

- 选择 Assets 源码或 UPM 其中一种安装方式，保留资源的 `.meta`。不要在同一工程中重复安装。升级后运行 `UPandaGF → 框架 → 运行总览 → 校验面板`，检查设置面板只有一份 Resources 资源。工具获取面板实际路径时使用 `SettingsPanelGenerator.ResolvedPrefabPath`。
- 任务、交互评分和回放模块已移除对基础玩法程序集的直接引用。业务代码使用哪一组类型，就在业务 asmdef 中显式引用对应程序集。自定义编译条件开启后也要检查一次。
- 源码方式可省略 Cinemachine。完整 UPM 和单独的相机扩展仍自动安装 2.10.3。相机适配器只支持 2.x。已有虚拟相机绑定的项目请先保留 2.x，避免场景引用失效。

- 用同步脚本导入时，请检查 `Runtime/Shader/ShaderLibrary/Library` 中的组件和 .meta 一并到位。旧拷贝若缺少该目录，可重新同步。教学资源的渲染管线要求见[资料说明](../Runtime/Shader/README.md)。
- UPM 使用 IL2CPP 时，请保留 [link.xml](../Runtime/Assets/Serialization/link.xml) 和包内编辑器程序集。可用包含字典的热更清单做一次完整编码、写入和读回，覆盖裁剪后的运行路径。

## 从 0.9.4 更新示例和 UI

- [任务模板](../Runtime/Game/TaskSystem/README.md)现在会被默认加载器读到。若项目运行过旧版安装器，请先核对 `Resources/Quests` 下的任务路径和 ID。安装器发现冲突时会停止，不会删除或改写已有定义。保留业务任务原有 ID，必要时通过 `DefinitionLoader` 单独加载。
- 启用独立 UI 前检查场景中的 EventSystem。框架只复用活动组件，缓存失效后会在初始化或重设画布时重新查找。若由宿主管理输入，请关闭自动创建并确保有一个已激活的事件系统。
- [UI 相机](../Runtime/UI/UIMgr/README.md)预制体移除了 URP 专属组件。直接引用该组件或依赖其预制体覆盖时，请在宿主中保留需要的设置。框架管理的相机会按当前管线适配。
- [六轴机械臂](../Runtime/Game/RobotCCDIK/README.md)、[暗角](../Runtime/Game/Vignette/README.md)、[体积云和水面](../Runtime/Shader/README.md)已修复随包引用，旧项目复制出的副本需要单独检查。水面法线使用 Normal Map 导入，同一纹理若曾用于普通颜色采样，建议另存颜色版本。
- 体积云去除重复绘制后可能更透明。按场景调节 `_Coverage`，检查实例化开启和关闭时的效果。失效的烘焙引用已断开，原烘焙文件保留，按需在可写副本重新烘焙。

## 检查运行时行为

1. 分别进入游戏根启动的场景和独立 UI 场景。打开运行总览，独立入口应显示 `StandaloneUI`，查看诊断不会创建游戏根。自定义调试器可使用 `FrameworkDiagnostics.CaptureRunning()`。
2. 在相同作用域反复打开、关闭一个池化面板。确认按钮每次只响应一次，关闭后临时登记回到基线。内置作用域的 `Subscribe` 句柄可提前释放。自定义清理可调用 `scope.OwnCleanup(action)`。
3. 打开一个面板，保留另一个空闲实例。通过属性调低 `MaxPooledPerPath` 或调用 `ClearPanelPool()`，确认已打开面板仍能操作。等待 Unity 完成销毁后检查资源引用。游戏根收到低内存通知时会回收空闲池，下一次打开可能重新加载。
4. 计时器回调关闭服务后，待执行的异步延时进入取消状态。调用方应按现有取消流程收尾。检查退出与重新进入场景时没有旧回调。

## 发布前复核

- [回归测试](../Tests/README.md)和[CI 脚本](../Tools/ci/README.md)均要求校验实际通过数。对连续集成任务同时核对编辑器进程退出码。
- 使用项目实际的构建目标、资源清单和持久化数据副本验证启动、读档、场景切换和退出。启用热更的项目另测版本切换与回退。移动端请在设备上检查低内存后的重新打开行为。
- 需要对比性能时，在同一设备、同一构建类型和场景下重复采样。记录冷启动、预热后的面板打开和清池后的引用。编辑器中的单次堆差值不能代表设备上的峰值内存。
