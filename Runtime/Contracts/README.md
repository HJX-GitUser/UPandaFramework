# 服务契约

`UPandaGF.Contracts` 定义运行时服务的调用接口、场景进度、加载方式和资源租约。该程序集直接使用 Unity 类型，程序集引用表没有其他项目程序集。服务由 `UPGameRoot` 通过 `GameServices` 装配。 [程序集定义](UPandaGF.Contracts.asmdef) · [服务装配](../Core/Services/README.md)

## 接入

1. 使用 asmdef 的业务程序集添加对 `UPandaGF.Contracts` 的引用，然后在 C# 中引入 `UPandaGF` 命名空间。
2. 让场景组件实现 `IGameServicesConsumer.Configure(IGameServices services)`，保存实际需要的接口。启动完成后，根节点扫描当前场景，以后在场景加载通知中再次扫描。
3. 在组件的 `Configure` 或更晚阶段使用注入的服务。调用 `services.Inject` 扩展方法或 `UPGameRoot.WaitUntilReadyAsync` 的程序集还需引用 `UPandaGF.Runtime`（组合根）。只消费游戏服务契约的组件可保留对 `UPandaGF.Contracts` 的单一依赖。

[消费者接口](Services.cs) · [根节点](../Composition/GameRoot/README.md)

## 接口索引

| 接口 | 能力 |
| --- | --- |
| `IAssetService` | `AcquireAsync<T>(path, method, token)`，取得可释放的 Unity 资源租约。 |
| `ISceneService`、`ILifetimeScope` | 串行场景请求、进度、场景作用域和作用域持有物。 |
| `IAudioService`、`ISaveService` | 背景音乐及独占音效，以及按槽位读写存档。叠加音效入口见具体音频管理器。 |
| `IInputService`、`IPauseService`、`IGameClock` | 动作输入、输入上下文、可嵌套暂停和时钟；0.8.2 起输入契约集中在 [`Input/`](Input/README.md)（`IInputService`/`InputBinding`/`InputContexts`）。 |
| `ISettingsService`、`SettingDescriptor` | 玩家系统设置：描述表、默认值、平台可用性、预览提交/回滚、保存与恢复默认；数据与存档分离，见 [`Settings/ISettingsService.cs`](Settings/ISettingsService.cs)。迁移/安全模式/未知字段保留见 [设置系统 README](../Core/Settings/README.md)。 |
| `ILocalizationService`、`LocaleInfo` | 本地多语言：内置/项目语言表、系统语言回退、`Get/Format` 与语言切换事件；见 [`Localization/`](Localization/ILocalizationService.cs)。 |
| `ITimerService` | `Delay`、`Every`、`DelayAsync`，支持 scaled 和 unscaled 时间。 |
| `IConfigService`、`IGameFlowService`、`IAppLifecycle` | 运行期配置、业务流程状态机、应用生命周期通知。 |
| `IHttpService`、`HttpResult<T>` | 可取消的 Task HTTP 请求、全局请求头、并发上限；失败以结果返回。 |
| `IPoolService`、`IPool` | 创建根生命周期池 / 作用域池，异步取还实例、预热与容量控制。 |
| `ILogService` | 不参与 `OPEN_PLOG` 编译期剔除的可注入日志；级别查询与异常输出。 |

`IGameServices` 聚合这些接口（另有 `Http`、`Pools`、`Log`、`Settings`、`Localization`）。自定义实现和测试替身须实现当前成员；只验证部分功能的替身可以对未涉及的服务返回 `null`。动态创建的对象用 `services.Inject(gameObject)` 补注入游戏服务。若子树中还有 `IUIServiceConsumer`，请引用 `UPandaGF.UI` 并调用 `services.Inject(gameObject, ui)`，传入有效的 `IUIService`。 [通用契约](Services.cs) · [基础契约](FoundationServices.cs) · [平台能力契约](PlatformServices.cs) · [音频管理器](../Audio/AudioMgr/README.md)

## 资源持有

`AssetLoadMethod.Resources` 对应相对 Resources 路径，通常省略扩展名。`AssetLoadMethod.AssetBundle` 对应清单中的资源路径，通常使用带扩展名的 `Assets/…` 全路径。应用级的资源模式由根节点配置，决定后一个入口走 AssetBundle 还是在编辑器中直读。 [加载方式](PublicEnum.cs) · [加载器](../Assets/SourcesLoadMgr/AssetsLoader.cs)

`AssetLease<T>` 的每个句柄可重复释放。调用 `Retain()` 可获得独立句柄，最后一份句柄释放时执行加载器的归还动作。读取资源、保留和释放都应在 Unity 主线程完成。底层找不到资源时租约可以为空；使用前同时检查租约及 `Asset`。需要超出当前方法生命周期时，把句柄交给明确的所有者，例如场景作用域。

```csharp
using (var lease = await assets.AcquireAsync<Texture2D>("Icons/Map", token: token))
{
    if (lease?.Asset != null)
        UseTexture(lease.Asset);
}
```

此片段假设 `UseTexture` 只在调用期间使用资源。跨帧保留资源的对象应继续持有自己的租约。 [租约实现](AssetLease.cs) · [作用域扩展](../Composition/GameServices.cs)
