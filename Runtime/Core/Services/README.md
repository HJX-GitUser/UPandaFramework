# 应用服务与场景作用域

资源加载就绪后，`UPGameRoot` 装配 `GameServices`，并向场景中的 `IGameServicesConsumer` 提供接口集合。使用 Unity 对象、调用场景和作用域 API 时应在主线程。接入业务时可以通过构造函数或 `Configure` 传入所需接口，测试可替换后端。 [服务契约](../../Contracts/README.md) · [装配源码](../../Composition/GameServices.cs) · [启动流程](../../Composition/GameRoot/README.md)

## 平台能力服务（HTTP / 池 / 日志）

`GameServices` 同时装配 `Http`、`Pools`、`Log`：

- 默认由容器创建 `HttpManager` 宿主，关闭时调用 `CancelAll` 并销毁宿主。通过[安装器](../../Composition/GameRoot/README.md#启动时替换服务)接入的外部 HTTP 服务由提供方管理，容器关闭时不会取消其全部请求。业务优先使用 `services.Http`，具体视图 `GameServices.HttpManager` 仅在实际实现为该类型时可用。
- `PoolService` 实现 `IPoolService`。`Shared` 随容器关闭而释放，`CreatePool(scope)` 随作用域释放；池内预制体统一经 `IAssetService` 取得租约。
- `LogService` 实现 `ILogService`，转调非 `[Conditional]` 的 `PLogger.Write`，因此未定义 `OPEN_PLOG` 时注入日志仍可观测；每帧/高频路径继续直接用 `PLogger`。

默认装配的根关闭顺序为 `SceneService → Flow → Pools → Http（取消并销毁宿主）→ 摘计时器驱动 → 保存设置 → Localization → Settings → Timer → AppLifecycle → Audio → Input → Time`。 [平台契约](../../Contracts/PlatformServices.cs) · [池服务](../../Assets/PoolService.cs) · [日志实现](../../Diagnostics/LogService.cs)

## 场景、资源和订阅

`Scenes.LoadAsync` 接受场景名或路径、加载模式、取消令牌、超时和单请求进度回调。AB 场景优先使用清单中带 `.unity` 的完整路径；编辑器直读模式由 Unity 场景系统加载。全局 `Progress` 会收到所有请求的进度。场景加载和卸载通过同一个队列串行执行。调用方取消或超时后，已经提交给 Unity 的原生加载仍可能完成并切换场景。 [场景服务](SceneService.cs) · [场景 provider 测试](../../../Tests/EditMode/SceneServiceAssetProviderTests.cs)

`Scenes.GetScope(scene)` 以已加载场景的 handle 查找作用域。作用域可持有 `IDisposable`，例如资源租约、暂停凭据或订阅凭据。释放时先取消令牌，再按登记的逆序归还持有物。`Cancel` 只发取消信号，`ScopeSubscriptions` 注册的监听仍会一直保留到 Dispose。应用代码可用场景作用域组织如下流程。 [作用域](LifetimeScope.cs) · [订阅](ScopeSubscriptions.cs)

```csharp
var scene = await services.Scenes.LoadAsync("Assets/Scenes/Workshop.unity", token: token);
var scope = services.Scenes.GetScope(scene);
var map = await services.AcquireInScopeAsync<Texture2D>(scope, "Icons/Map");
var pool = services.CreatePool(scope);
```

将示例路径替换成实际资源并判空。`AcquireInScopeAsync` 把加载取消及持有登记绑定到作用域，`CreatePool` 在作用域释放时销毁池和借出实例。自行管理资源时，`Assets.AcquireAsync<T>` 返回的租约需要由调用方释放。取消等待后，`AssetService` 会观察底层任务，并归还迟到的租约。 [资源服务](../../Assets/AssetService.cs) · [作用域扩展](../../Composition/GameServices.cs)

在 `Loading(0)` 回调里取消或关闭服务，会跳过原生加载并归还准备好的场景资源。`UnloadAsync` 在 Unity 受理卸载后才取消作用域，卸载完成后归还租约。Unity 拒绝卸载时，原作用域仍能登记资源，也可以重试。自定义 `ISceneBackend` 仅在受理时调用一次 `accepted`，拒绝时直接抛出异常。 [卸载实现](SceneService.cs)

## 输入、暂停和计时

`InputService` 按上下文查找动作。输入后端由 `InputBackendFactory` 按工程的 Active Input Handling 选择：启用新 Input System 时用 `InputSystemBackend`（Keyboard/Mouse/Gamepad 映射），否则用旧 Input Manager。输入轴和键位仍由 `UPGameRootConfig.inputBindings` 提供，切换后端不需要改配置。`PushContext("UI")` 返回上下文凭据，释放后移除该上下文。最上层命中的上下文决定输入，阻断层可屏蔽下面的上下文。暂停还会屏蔽 Gameplay 动作。 [输入系统](../Input/README.md)

0.8.2 起输入契约扩展为“查询 + 重绑”：

- `GetAxis/GetButton/GetButtonDown/GetButtonUp` 查询动作；`GetButtonUp` 用于蓄力/长按等边沿检测。
- `Bind/Unbind/GetBindings` 管理绑定（`Bind` 为拷贝语义，`GetBindings` 返回按注册顺序的快照）。
- 上下文名统一使用 `InputContexts.Gameplay/UI/Rebind/Cutscene`；业务自定义上下文仍可用，但只有 `Gameplay` 会被暂停自动屏蔽。
- `InputBackendFactory.SupportsAxis/SupportsKey` 可在设置 UI/启动校验中判断当前后端能力；`UPGameRootConfigFile.Validate` 已对新后端不支持的轴名/按键 fail-fast。
- 绑定表内部为“上下文 → 动作”两级字典，每帧查询不产生字符串分配；`Dispose` 后 `Get*` 返回 0/false，`Bind/Unbind/PushContext` 抛 `ObjectDisposedException`。

`Pause.Pause(reason)` 返回可嵌套的暂停凭据。首个凭据冻结 `Time.timeScale` 和 `AudioListener.pause`，最后一份释放后恢复旧值。使用 `Clock.SetTimeScale` 可以在暂停期间更新待恢复的倍率。`PauseMenuController` 可挂在菜单外的常驻节点，将 `menuRoot` 绑定到菜单。控制器持有暂停和 UI 上下文凭据，关闭或禁用时归还。 [时间与暂停](GameTimeService.cs) · [菜单控制器](../Input/PauseMenuController.cs)

```csharp
using (services.Pause.Pause("Transition"))
{
    await services.Timer.DelayAsync(0.3f, scope.Token, scaled: false);
}
scope.Own(services.Timer.Every(1f, RefreshHud, scaled: true));
```

默认 scaled 定时器用游戏时钟，暂停会让正常计时停止。`Delay(0)` 在下一次 Tick 执行。周期计时遇到大步长时当帧只触发一次，回调异常会被记录并隔离。计时器由 `PublicMono` 帧驱动，测试可手动调用 `Tick`。回调中释放 `TimerService` 会结束当前遍历并取消尚未完成的异步延时。嵌套调用 `Tick` 会直接返回。 [计时器](TimerService.cs) · [帧驱动](../PublicMono/README.md)

## 配置、流程和应用生命周期

| 服务 | 入口及调用约定 |
| --- | --- |
| `Config` | 用 `Register<T>(key, value, version, validator)` 登记，`ApplyOverrides` 原地覆盖对象，`Validate` 返回问题清单。调用方自行决定 Error 是否阻断进入游戏。配置服务保留传入对象引用，覆盖按条处理，解析失败只记日志。 |
| `Flow` | 注册 `IGameState`，用 `StartAsync` 开始，通过 `GoToAsync` 切换。依次执行进入守卫、旧状态退出、新状态进入。守卫拒绝时保留当前状态。退出或进入抛错、取消时标记 `Failed` 并保留来源 ID。退出未完成时，下次切换或关闭会重试清理。退出已成功时，即使新状态进入失败，也不会重复退出旧状态。 |
| `AppLifecycle` | 订阅 `PauseChanged`、`FocusChanged`、`LowMemory`、`Quitting`。后台暂停和菜单使用同一套暂停凭据。退出通知是同步的，关键存档应在退出前完成或在通知中同步保存。根节点在就绪前不转发暂停、焦点和低内存通知。`UPGameRoot` 就绪时订阅 Unity 的 `Application.lowMemory`，关闭开始时退订。业务层只需监听 `AppLifecycle.LowMemory`。 |
| `Saves` | `Save/Load/Exists/Delete` 同步访问 `Application.persistentDataPath/Saves` 下的槽位文件。槽位名需合法，主文件与备份均缺失时返回 `null`。读取先恢复中断事务。主档缺失或内容损坏（含截断）时读取 `.bak` 并尝试修复主档。主备均损坏会抛 `InvalidDataException` 并保留两份错误。磁盘读取和权限错误向上传递。读取旧格式时不会自动重写槽位。 |
| `Settings` | `ISettingsService`：描述表驱动的玩家设置（音频/画面/显示/输入/语言/辅助功能/隐私），独立存储 `persistentDataPath/Settings/settings.json`（原子写 + `.bak`）；`Set` 即时生效并防抖保存，`PreviewConfirm` 项 15 秒未提交自动回滚；切后台/退出/低内存由 `IAppLifecycle` 触发保存。实现与扩展方式见 [设置系统](../Settings/README.md)。 |
| `Localization` | `ILocalizationService`：内置/项目 catalog、JSON 语言表合并、系统语言回退、`Get/Format` 与 `LocaleChanged`；启动顺序在 Settings 之后、UI 之前，详见 [本地化模块](../../Localization/README.md)。 |

`EnterAsync` 和 `ExitAsync` 执行期间持有流程切换闸门；后续状态切换由外部在当前切换完成后发起。根关闭时先关闭 Scenes，再退出当前流程，状态的退出清理须适配这一顺序。 [配置](ConfigService.cs) · [流程](GameFlowController.cs) · [生命周期](AppLifecycleService.cs) · [存档](../../Save/FileSaveService.cs)

WebGL 上 `Save` 写入 Unity 的虚拟文件系统。需要确认浏览器持久化时，在保存后于正常运行阶段等待 `PlatformStorage.FlushAsync()`，因为 `ISaveService.Save` 自身不会等待提交到 IndexedDB。 [平台存储](../../Contracts/PlatformStorage.cs)

## 诊断和验证

`scope.OwnCleanup(action)` 返回可提前释放的句柄，提前释放和作用域销毁合计只执行一次清理。内置 `LifetimeScope` 会移除提前释放的清理登记，`DiagnosticOwnedCount` 可用于检查反复开关面板和退订前后的持有数。自定义作用域按自己的 `Own` 实现管理句柄。

`TimerService.DiagnosticEntryCount` 包括当前条目与回调期间新增的待处理条目。取消的条目可以保留到下一次 Tick。回调中关闭服务会取消待处理延时，并停止本轮遍历。

`FrameworkDiagnostics.CaptureRunning()` 在主线程查找已激活的游戏根或独立 UI，适合低频调试。已持有根引用时用 `FrameworkDiagnostics.Capture(root)` 可读取场景请求和作用域、流程、前后台状态、面板与资源计数。日志控制台的框架诊断页使用同一份快照。基础服务可在 EditMode 验证，作用域、原生场景和面板所有权用 PlayMode 测试覆盖。 [诊断入口](../../Composition/FrameworkDiagnostics.cs) · [基础服务测试](../../../Tests/EditMode/FoundationServiceTests.cs) · [作用域与场景回归](../../../Tests/PlayMode/P1RegressionTests.cs)
