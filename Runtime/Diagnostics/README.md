# 日志与运行诊断

本模块提供日志格式化、可选文件输出和两套运行时面板。日志设置统一保存在 `Assets/StreamingAssets/Data/GameRootConfig.json` 的 `logConfig` 中。[PLogger.cs](PLogger.cs) · [根节点](../Composition/GameRoot/UPGameRoot.cs) · [根配置](../Assets/UPGameRootConfig.cs)

## 配置日志输出

在 `UPGameRoot` Inspector 的 **日志与调试** 中修改 **日志输出设置**，保存启动场景。框架会把设置连同资源加载方式、输入等字段一起写入根配置。`EnableDebugModel` 单独控制游戏内日志窗口。`DebugerInit` 只负责显示帧率和控制台入口。

启动时只使用根配置中的日志设置。缺少 `logConfig` 或其中部分字段时，使用对应的默认值。读取 v1 或未标明版本的根 JSON 后，框架在内存中统一为 v2。既有工程如需保留以前单独维护的自定义值，请将它们填入根面板并保存场景。

以下是 v2 根配置的**局部示例**，请保留原有资源模式、输入和热更等字段。关闭控制台后仍能输出错误。

```json
{
    "schemaVersion": 2,
    "EnableDebugModel": false,
    "logConfig": {
        "openLog": false,
        "openWarning": false,
        "openError": true,
        "logSave": false
    }
}
```

Editor Play 使用根面板。Player 在启动时优先读取随包根文件，桌面包修改 `<程序名>_Data/StreamingAssets/Data/GameRootConfig.json` 后需要重启。日志诊断窗口仅在播放时临时调整 `PLogger.cfg`，不会改写启动快照或保存配置。

## 输出开关

| 开关 | 行为 |
| --- | --- |
| `OPEN_PLOG` | 控制普通日志、颜色日志、警告和文件模块初始化调用的编译。菜单在 `UPandaGF → 日志系统` 下。各构建目标的宏需要单独核对。 |
| `openLog` | 控制普通日志和警告。 |
| `openWarning` / `openError` | 前者额外控制警告。错误与异常始终编译，只受 `openError` 过滤，不依赖 `openLog`。 |
| `addHeadFix`、`logHeadFix`、`openTime`、`showThreadID` | 控制格式化。 |
| `maxLogLength` | 大于零时截断 PLogger 格式化的消息，零表示不限。 |
| `logSave`、`saveOverwrite`、`logFileSavePath` | 启用文件写入、选择固定或带时间戳的文件名、指定文件输出目录。 |

Unity 原生日志和异常可独立进入 Console。日志控制台和文件监听订阅的是 Unity 日志回调，因此它们还能收到其他组件的 Unity 日志。 [LogConfig.cs](Data/LogConfig.cs)

在业务脚本的方法内可直接调用以下入口，脚本需导入 `UPandaGF` 命名空间。

```csharp
PLogger.Log("场景加载开始");
PLogger.LogWarning("使用随包清单");
PLogger.LogError("资源初始化失败");
```

## 可注入日志（ILogService）

需要把日志作为依赖注入（或希望在未定义 `OPEN_PLOG` 时仍然可观测）时，使用 `IGameServices.Log`：

```csharp
services.Log.Info("场景加载开始");
services.Log.Warning("使用随包清单");
services.Log.Error("资源初始化失败");
services.Log.LogException(exception);
```

`LogService` 转调 `PLogger.Write/WriteException`（**不带** `[Conditional]`），因此调用不会被编译期剔除，但仍受 `openLog/openWarning/openError` 运行时开关控制。代价是调用点实参总会求值：每帧/高频路径继续使用 `PLogger.Log/LogWarning`，把编译期零成本留在热路径上。 [LogService.cs](LogService.cs)

## 文件输出

启用当前目标的 `OPEN_PLOG` 和 `logSave` 后，`LogConfig.LogFileSavePath` 和文件写入器使用同一套路径规则。自 0.9.11 起，默认目录为 `Application.persistentDataPath/Output Log/`。相对目录都从 `Application.persistentDataPath` 开始解析，绝对目录保留原位置。以前从进程工作目录采集文件的脚本需更新，旧日志不会自动搬迁。诊断页优先显示 `PLogHelper.LogFilePath`，这是当前文件的实际路径。

目录无效、无写权限或文件被占用时会停止原写入器并输出警告。其他日志输出和根节点启动仍可继续。修复目录后重新初始化即可恢复。`PLogHelper` 使用有界队列接收线程日志，常规平台由后台线程写入，WebGL 使用每帧处理预算。停止时会尝试退订、排空并关闭文件。 [PLogger.cs](PLogger.cs) · [PLogHelper.cs](PLogHelper.cs) · [平台存储](../Assets/AssetsMgr/README.md)

文件输出辅助对象独立常驻。再次调用 `PLogger.InitLog` 会停止并释放上次由它创建的文件监听者，再按当前设置决定是否启动文件输出。

## 运行时面板

| 面板 | 使用方式 | 数据路径 |
| --- | --- | --- |
| 日志控制台 | 在 `UPGameRoot` Inspector 打开“启动日志窗口”，保存场景后自动创建 `logConsole`；运行时点 FPS 按钮或调用 `root.logConsole.Show()`（先确认根实例和控制台均已就绪）。 | 直接捕获 Unity 日志，有独立队列、日志保留预算与框架诊断页。 |
| uGUI 日志面板 | 使用 `UPandaGF → 日志系统 → UGUI日志面板创建器` 生成预制体。通过 `SetLogFilePath` 可指定要跟读的文件，相对路径同样从 `Application.persistentDataPath` 开始解析。 | 可同时接收 Unity 回调和文件行。按帧处理队列，支持筛选、复制和导出保留的历史。 |

`EnableDebugModel` 管理根节点下的控制台和 `root.logConsole` 显式引用的实例。关闭后停止日志订阅，禁止错误自动弹出、快捷键和手动打开。`showFPS` 可在编辑器单独显示帧率文字。独立挂载的控制台和 uGUI 面板各自管理显示。 [日志控制台](../Composition/LogConsole/README.md) · [uGUI 面板](UGUIDebug/LogListenerManager.cs)

- uGUI 面板默认快捷键为 `Ctrl + F12`，支持旧输入和新 Input System。Both 模式优先使用新键盘后端。管理器与面板绑定在同一对象时，隐藏会通过 `CanvasGroup` 关闭交互，快捷键仍然生效。
- `maximumQueuedLogs` 默认 4096，队满时淘汰最旧消息。`logsPerFrame` 默认 128，限制每次 Update 消费的条数。`PendingCount`、`DroppedCount` 分别表示待处理条数和因队满被丢弃的条数。`ClearLogs()` 清空队列、历史与计数。
- `maxLogLines` 限制历史条数，`maxDisplayLines` 限制显示条数。原文和堆栈各截到 15000 字符，渲染时另限制整段文本长度。UI 仅在面板可见时按 `updateInterval` 刷新，筛选不会删除历史。 [路径、队列与快捷键回归](../../Tests/PlayMode/LogOutputAndListenerTests.cs)

## 诊断和验证

### 按窗口采集帧耗时

[FramePerformanceSampler](FramePerformanceSampler.cs) 只在主动创建后工作。在主线程每帧调用一次 `Sample()`，建议从场景预热完成后开始采样。以下示例放在返回 `System.Collections.IEnumerator` 的协程中。

```csharp
using (var sampler = new UPandaGF.FramePerformanceSampler(180, captureGpu: true))
{
    for (int frame = 0; frame < 180; frame++)
    {
        yield return null;
        sampler.Sample();
    }
    var report = sampler.Snapshot();
    UnityEngine.Debug.Log($"样本 {report.Samples}，P95 {report.P95FrameMs:F2} ms");
}
```

- 同一帧重复采样或窗口已满时返回 `false`。`Snapshot()` 在已有数组中排序，按最近秩法返回 P50、P95 和最慢帧。建议在采样完成后读出，避免把排序耗时混入窗口。
- 帧间隔使用 `Time.unscaledDeltaTime`，包含同步、等待和项目其他工作。`PeakAllocatedMemoryBytes` 是采样期间 Unity 分配器报告的已分配内存最高值。进程工作集和显存另测。
- `MeanGcBytes` 来自 `GC Allocated In Frame`，覆盖整帧。GPU 帧耗时来自 `FrameTimingManager`，需目标平台支持并在 Player 中开启 Frame Timing Stats，结果可能延迟。相邻读数具有相同的非零时间戳时只计一次。正式包没有 GC 读数时，可使用[开发包参数](../../Tools/ci/README.md)另行测量，并注明构建类型。读取均值或 P95 前先检查 `GcSamples` 和 `GpuSamples`。没有有效读数时样本数为 0，指标值为 -1。
- 在相同场景、分辨率、图形接口和构建类型下多次运行。编辑器、无图形模式和图形播放器应分别记录。

`FrameworkDiagnostics.Capture(root)` 读取根状态、启动步骤耗时、资源引用、AB 在途请求、场景作用域和 UI 面板计数。诊断计数是采样结果，判断服务可用性仍以根状态和实际调用结果为准。编辑器工具提供宏开关、配置面板、诊断窗口与日志自检。 [FrameworkDiagnostics.cs](../Composition/FrameworkDiagnostics.cs) · [日志自检](../../Editor/PLogger/PLoggerSelfCheck.cs) · [日志控制台回归](../../Tests/PlayMode/LogConsoleRegressionTests.cs)
