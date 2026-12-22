# GameRoot 启动与配置

`UPGameRoot` 是框架在 Unity 场景中的装配入口。它管理日志、下载器、资源加载器、旧二进制数据管理器和 UI 子组件，并在启动期间创建 `IGameServices`。同一应用通常只放一个启动根，组件挂在场景顶层对象上，由单例基类跨场景保留。 [UPGameRoot.cs](UPGameRoot.cs)

## 接入

1. 用 `UPandaGF → 创建UPGameRoot` 创建启动对象。菜单仅创建 `UPGameRoot`。要使用 [Startup 示例](../../../Samples~/Startup/GameLaunchExample.cs)，先在 Package Manager 导入 Startup，再把 `GameLaunchExample` 挂在启动场景的活动对象上。源码安装可将 `Samples~/Startup` 整个目录复制到宿主 Assets。
2. 在 Inspector 选择加载模式。编辑器直读时，资源使用 AssetDatabase，场景按 Unity 可直接加载的场景配置。AssetBundle 模式需要准备当前目标的资源包和 `assetData.assetref`。
3. 保存启动场景，并将启动场景加入 Build Settings。使用启动示例时，把 `firstScene` 指向业务场景。AB 场景使用完整的 `Assets/.../Scene.unity` 路径。
4. 业务脚本等待根就绪，再访问 `Services` 或兼容接口 `GetAssetsLoader()`。在 `Awake` 订阅的旧业务可继续使用 `GFLoadedEvent` 与 `GFLoadedFailedEvent`，并在销毁时退订。晚注册的业务可直接等待共享任务。 [启动示例](../../../Samples~/Startup/GameLaunchExample.cs)

```csharp
using System.Threading;
using System.Threading.Tasks;
using UPandaGF;

public static class FirstScene
{
    public static async Task LoadAsync(UPGameRoot root, string scenePath, CancellationToken token)
    {
        await root.WaitUntilReadyAsync(token);
        await root.Services.Scenes.LoadAsync(scenePath, token: token);
    }
}
```

项目应只使用一条首场景加载流程。`GameLaunchExample` 已负责进度面板、可选程序集加载和首场景跳转，使用上例时由调用方负责触发、异常处理和自己的 UI。

## 启动与关闭

| 阶段 | 行为 |
| --- | --- |
| Configuration | 读取、复制并校验启动配置。 |
| Logging / Data | 初始化日志和旧二进制数据服务。 |
| ContentUpdate / Assets | AB 模式准备清单，再初始化主包和资源后端。 |
| Services / Settings / Localization / UI | 组装 `IGameServices`（含设置与本地化服务），加载并应用玩家设置（音频/画质/显示/输入），再加载语言表，最后把资源服务接入 UI。 |
| 外部步骤 | `ConfigureLifecycle` 在启动前同步注册 `IStartupModule`，外部模块按注册顺序在 UI 之后启动。 |
| 发布就绪 | 为已加载场景绑定 `IGameServicesConsumer`，广播 `GFLoadedEvent`。后续场景加载时继续扫描场景中的消费者。 |

`InitializeAsync()` 与 `WaitUntilReadyAsync()` 使用同一次启动。调用方 token 取消自己的等待，根级关闭使用 `ShutdownAsync()`。`State`、`InitializationError` 和 `StartupMetrics` 可定位运行阶段、错误和耗时。内建步骤失败后，协调器逆序执行已进入步骤注册的清理。对计划内重建，先等待旧根关闭，再销毁旧对象和创建新根。 [StartupLifecycle.cs](../../Core/StartupLifecycle.cs)

| 情况 | 等待结果与通知 |
| --- | --- |
| 注册回调抛错 | 尚未进入内建步骤。启动失败一次，原始错误保留在 `InitializationError`，晚到的等待者得到同一次失败。 |
| 启动模块自行抛出 `OperationCanceledException` | 该模块也参与回滚。回滚正常时等待任务为取消状态，根状态为 `Failed`，广播一次 `GFLoadedFailedEvent`。 |
| 调用方取消自己的等待 | 共享启动继续，取消本身不会发布失败通知，也不会改变安全模式计数。 |
| 启动中或首次场景注入时主动关停 | 停止继续注入，正常取消时不发布就绪或失败通知，安全模式计数不变。关停后不再接受新的等待请求。 |

检查 `IsInitFailed` 或 `InitializationError` 可帮助识别模块主动取消。注册和启动回调不能同步阻塞等待整条启动链或关停链结束。关停时即使取消回调发生异常，也会继续执行清理，并通过关停任务报告异常。针对这些边界的回归见 [RootStartupBoundaryTests.cs](../../../Tests/PlayMode/RootStartupBoundaryTests.cs)。

`IGameServicesConsumer.Configure(IGameServices)` 适合接收场景服务。初始场景的 `Awake` 可能早于注入，运行时实例化的对象需要显式装配。外部启动步骤已经位于启动任务内部，应使用自身接收的依赖，避免在 `StartAsync` 中再等待 `WaitUntilReadyAsync()`。 [服务契约](../../Contracts/Services.cs)

## 启动时替换服务

将以下组件挂到 `UPGameRoot` 所在的物体即可替换存档目录。示例会从新目录读写，已有存档不会自动迁移。

```csharp
using System.IO;
using UnityEngine;
using UPandaGF;

public sealed class ProfileInstaller : MonoBehaviour, IGameServiceInstaller
{
    public void Install(GameServiceRegistry registrations)
    {
        string path = Path.Combine(Application.persistentDataPath, "Profiles");
        registrations.Saves = new FileSaveService(path);
    }
}
```

- 每个根启动时新建一份[登记表](../GameServiceRegistry.cs)。Services 阶段按组件顺序调用已启用的安装器，同一项以后一次赋值为准。未填写或赋为 `null` 的项使用默认实现。安装器同步执行，抛出异常会使启动失败并回滚前置步骤。请勿在其中等待根就绪。
- 可填 `Assets`、`Saves`、`Log`、`Audio`、`Http` 和 `InputBackend`。输入上下文、改键和暂停逻辑仍由框架处理。资源替换对 UI、默认音频、池和本地化生效。启动时的资源后端初始化和场景资源准备仍使用 `AssetsLoader`。
- `GameServices` 在构造时读取一次登记表。直接构造时可通过第五个参数传入，原四参数构造和 `IGameServices` 契约保留。外部实例由提供方持有，请等 `ShutdownAsync()` 完成再释放。

## 配置来源

| 环境 | 生效配置 |
| --- | --- |
| Editor Play | 当前启动根 Inspector。要采用磁盘值时，先在面板点击「从 Json 读取」。 |
| Player | 优先读取 `Assets/StreamingAssets/Data/GameRootConfig.json` 对应的随包文件。文件缺失、读不到或解析失败时，回退到场景序列化配置。读到的配置若在 schema、平台或字段上不合法，校验会终止启动。 |
| 保存场景与构建前 | 编辑器持久化工具从已打开场景查找根并写入 JSON。多场景编辑时，留意工具取的是找到的首个有效根。 |

`method` 可选编辑器直读、`NoAssetBundle` 或 `AssetBundle`。Player 可使用后两种。AB 模式下资源路径、主包和目标平台必须配套。`autoCreateEventSystem` 控制 UIManager 在场景无 EventSystem 时是否自动创建，关闭后需在首个 UI 前预置 EventSystem。 [配置校验](../../Assets/UPGameRootConfig.cs) · [配置持久化](../../../Editor/CustomInspector/UPGameRootConfigPersistence.cs)

根配置中的 [`logConfig`](../../Diagnostics/README.md#配置日志输出) 控制日志输出，顶层 `EnableDebugModel` 控制游戏内日志窗口。缺少的日志字段使用默认值。读取 v1 或无版本号的根 JSON 时，框架在内存中统一为 v2，保存场景时写出完整配置。运行中读取 `Config` 会得到启动快照的防御性副本。

## 当前边界

- `SourceRef` 表示启动热更返回给根的清单。关闭热更时，`AssetsLoader` 可以自行读取随包清单，根的 `SourceRef` 此时仍可能为空。就绪以等待任务或根的就绪状态为准。
- 场景绑定会执行用户的 `Configure`，单个组件抛错会隔离并记录。已开始派发的就绪事件按事件中心的监听快照执行。销毁根只发起异步清理，依赖清理完成的逻辑应显式等待关闭。
- `enableAssetUpdate` 控制内容包更新。`GameLaunchExample.loadHotUpdateScripts` 单独控制 DLL 加载。两者的资源准备、失败点和验证不同。

## 相关文档

[应用服务](../../Core/Services/README.md) · [资源与场景加载](../../Assets/SourcesLoadMgr/README.md) · [启动内容更新](../../Assets/HotUpdate/README.md) · [AssetBundle 工具](../../../Editor/AssetBundleTools/README.md) · P0 启动验证记录归档在框架外（不随包发布）
