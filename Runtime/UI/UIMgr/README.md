# uGUI 面板管理

`UIManager` 按资源路径管理面板。框架启动时由根节点创建，注入 `IAssetService`、`IGameServices` 与 `ILogService`，初始化 Canvas、相机和 Background、Main、Popup、Guide、Toast 五个层级。`UIManager` 不再是单例；需要打开面板的场景组件实现 `IUIServiceConsumer`，由根节点注入 `IUIService`。`BasePanel` 在 Awake 收集子控件，在 `OnOpen`、`OnPause`、`OnResume`、`OnClose` 调用业务逻辑。 [管理器](UIManager.cs) · [面板基类](BasePanel.cs) · [UI 契约](IUIService.cs)

## 独立场景

只需要 uGUI 的场景，可在场景加载完成后从主线程创建 [StandaloneUI](StandaloneUI.cs)。默认使用 Resources、1920 × 1080 和 Expand 缩放，不需要启动根或 UI 相机。下例仅用于独立入口。

```csharp
using UnityEngine;
using UPandaGF;

public sealed class SceneUI : MonoBehaviour
{
    private StandaloneUI standalone;
    public IUIService UI => standalone?.Manager;

    private void Start()
    {
        standalone = StandaloneUI.Create(gameObject.scene, new Vector2(1440, 810));
    }

    private void OnDestroy() => standalone?.Dispose();
}
```

- 需要其他资源后端或日志时可传入 `assets` 和 `log`。外部服务由传入方管理。独立入口提供五层画布和面板遮挡，不装配全局暂停、输入上下文或玩家设置。
- 重复调用 `Dispose()` 安全。首次释放会取消加载、关闭页面、清池并销毁独立画布。优先复用已启用且在层级中激活的 EventSystem。停用的宿主节点和禁用的组件保持原状，无可用实例时默认在独立画布下创建。
- 同时支持主工程入口时，先等待现有根注入 `IUIService`。退出时只关闭自己持有的页面，独立入口的持有者负责释放 `StandaloneUI`。不要关闭宿主的管理器。

## 接入一个面板

1. 在 `Resources/UI/InventoryPanel.prefab` 创建预制体，或将它纳入 AssetBundle 清单。预制体根节点须是 `RectTransform`；默认隐藏的预制体会在打开时先激活。
2. 编写 `BasePanel` 子类，用 `UILoadInfo` 标注层级、资源方式和路径。Resources 路径不带扩展名，AB 路径使用清单中的全路径。
3. 在框架就绪后，从 Unity 主线程调用 `OpenAsync<T>`（需要句柄/状态）或兼容入口 `ShowPanelAsync<T>`。如果面板随场景销毁，传入场景的作用域。对空结果作失败或关闭处理。

```csharp
using UPandaGF;

[UILoadInfo(E_UI_Layer.Main, AssetLoadMethod.Resources, "UI/InventoryPanel")]
public sealed class InventoryPanel : BasePanel
{
    public override void OnOpen(object panelArg = null)
    {
        // 根据参数刷新显示。
    }

    public override void OnPause()
    {
        // 被上层模态面板遮挡：停输入/动画。
    }

    public override void OnResume()
    {
        // 上层模态关闭：恢复。
    }

    public override void OnClose()
    {
        // 清理面板开启时登记的监听。
    }
}
```

```csharp
// 场景组件同时实现两个消费者接口：根节点在场景加载后注入。
public sealed class InventoryLauncher : MonoBehaviour, IUIServiceConsumer, IGameServicesConsumer
{
    private IUIService ui;
    private IGameServices services;

    public void ConfigureUi(IUIService value) { ui = value; }
    public void Configure(IGameServices value) { services = value; }

    public async Task OpenInSceneScope()
    {
        var scope = services.Scenes.GetScope(gameObject.scene);
        var handle = await ui.OpenInScopeAsync<InventoryPanel>(scope);
        if (handle == null)
            return;

        // 主动关闭：await handle.CloseAsync()，或 ui.ClosePanel<InventoryPanel>()。
    }
}
```

`BasePanel.uiManager`、`BasePanel.UI` 与 `BasePanel.Services` 由 `UIManager` 在实例化后注入，`OnOpen`/`OnClose` 中可用；Awake/OnEnable 阶段还没有注入，不要在这两个方法里访问它们。通过 `UIManager.Configure(IGameServices)` 装配时，面板整棵子树中实现 `IGameServicesConsumer`/`IUIServiceConsumer` 的组件也会一并收到注入。

`GetControl<T>(name)` 按 GameObject 名称和控件类型检索子控件。为业务控件使用唯一且稳定的名称。`ShowPanel<T>(panelArg, callBack)` 是回调兼容入口，`GetPanel<T>()` 查询已存在的面板。 [面板声明](UIAttribute/UILoadInfoAttribute.cs) · [加载面板示例](SimpleLoadUI.cs)

`UILoadInfo.placement` 控制根节点布局：`FullScreen`（默认，铺满层级）、`Window`（保留预制体尺寸/锚点并居中）、`Preserve`（完全保留预制体布局）。`modal` 开启模态遮挡，`pauseGame` 申请暂停凭据，`closeOnBack` 控制返回键（默认 true），`order` 控制同层排序，`pool = true` 让面板关闭后进入空闲池复用。

## 查询已打开的面板

使用 `IUIService` 时，按类型调用 `GetPanel<T>()` 或 `GetPanel(Type)`。需要按层序遍历或在循环中关闭面板时，先用 `GetOpenPanels()` 取得句柄快照。

持有 `UIManager` 时可以按路径读取 `OpenPanelsByPath`。键沿用 `UILoadInfo.loadPath`，大小写必须匹配。

```csharp
public static InventoryPanel FindInventory(UIManager manager)
{
    var panels = manager.OpenPanelsByPath;
    return panels.TryGetValue("UI/InventoryPanel", out var panel) ? panel as InventoryPanel : null;
}
```

`OpenPanelsByPath` 是实时的 `IReadOnlyDictionary<string, BasePanel>`。同一管理器返回同一视图，加载中的请求和池中空闲实例不在其中。关闭、外部销毁、热更重置和管理器关闭都会同步移除对应记录。请在主线程读取，遍历期间不要开关面板。只读限制适用于字典，查询结果仍是面板实例。

按层查询需要在遍历途中关闭面板时，可以使用 `GetOpenPanels()` 的独立列表。高频查询可在调用方保留一个 `List<UIPanelHandle>`，每次调用 `manager.CopyOpenPanelsTo(buffer, E_UI_Layer.Popup)`。该方法会先清空列表，再按层序写入当前句柄。省略层参数可查询全部层。同一代句柄可复用，面板关闭后旧句柄失效，即使池中实例被再次打开也不会恢复。

### 加载中切换页面

需要在加载中取消页面时，使用 `IUIService.BeginOpen(Type, arg)` 立即取得句柄。收到切页指令时调用一次，后续直接通过句柄读取面板。

```csharp
private UIPanelHandle current;

public void SwitchTo(IUIService ui, System.Type next, object arg)
{
    if (current != null) _ = current.CloseAsync();
    current = next == null ? null : ui.BeginOpen(next, arg);
}
```

请求被拒绝时返回 `null`。加载中 `State` 为 `Loading`，面板打开后通过 `current?.Panel` 读取实例。加载或初始化失败返回 `Failed`，取消、关闭或重置后返回 `Closed`。同路径、同类型和同作用域的并发请求共享一次打开，关闭该代次会结束所有等待。后续重开即使复用同一对象，旧句柄也无法关闭新页面。

## 管理器内部职责

`UIManager` 统一管理进行中的请求、取消、资源租约移交和句柄代次。业务继续使用 `IUIService` 和原有面板 API。

| 模块 | 职责 |
| --- | --- |
| [UIPanelRegistry](UIPanelRegistry.cs) | 缓存类型特性，校验路径归属，按程序集或路径查找面板。 |
| [UIPanelLoader](UIPanelLoader.cs) | 请求预制体，准备复用实例，应用布局并注入依赖。 |
| [UIPanelPool](UIPanelPool.cs) | 按路径缓存空闲实例，维护容量和命中统计。 |
| [UIPanelLayers](UIPanelLayers.cs) | 维护层内顺序、返回键目标和遮挡范围。回调触发新的层栈刷新时，停止旧遍历。 |
| [UIPanelModality](UIPanelModality.cs) | 保存和恢复交互状态，发送暂停与恢复通知，成对申请和释放暂停、输入凭据。 |

## 层、栈、模态与返回

| 层 | 语义 |
| --- | --- |
| `Background` | 背景/常驻底图 |
| `Main` | 主页面、HUD 页面 |
| `Popup` | 弹窗、设置、确认框（通常配 `modal = true`） |
| `Guide` | 新手引导/强制说明 |
| `Toast` | 轻提示；不参与返回栈 |

- `OpenAsync<T>` 返回 [`UIPanelHandle<T>`](UIPanelHandle.cs)；`handle.CloseAsync()` 只关闭该代次的面板，旧句柄不会误关重开的新实例。
- `GetOpenPanels()` 按层与同层顺序返回快照；`CloseTop(layer)` 关闭指定层栈顶；`CloseAll(layer?)` 关闭全部/指定层。
- 模态面板会调用下方未暂停面板的 `OnPause`，并把它们的 CanvasGroup 设为不可交互/不拦截射线；关闭后恢复并调用 `OnResume`。若模态层先打开，底层新面板从入栈起阻断交互，等 `OnOpen` 成功返回后才按最终遮挡状态通知 `OnPause`。
- `HandleBack()` 只处理栈顶可关闭面板；顶层面板 `closeOnBack=false` 时会拦截，不会越过它关闭下层。Toast 不参与返回栈。
- `ShowToastAsync<T>(arg, duration)` 要求面板声明 `E_UI_Layer.Toast`，返回后按 duration 自动关闭。

## 生命周期

- 同路径并发打开共享一份加载和面板实例，只有首次成功打开执行 `OnOpen`；已打开时再次请求会置顶并调用 `OnRefresh(panelArg)`，不会重复执行 `OnOpen`。同一路径须对应一个面板类型和一个作用域；跨作用域或跨类型请求会记录错误并返回空。
- 主动关闭或释放所属作用域会先从登记表移除面板，调用 `OnClose` 后按池化配置和剩余容量回收或销毁。取消加载中的请求时，管理器会取消已创建的资源请求令牌，等待者返回空；底层加载的迟到租约仍会归还。面板资源租约由实例销毁时归还，业务无需再手动卸载。外部直接销毁面板时也会清理记录并补调一次 `OnClose`。
- `ResetForHotUpdate()` 和 `Shutdown()` 都会取消加载和 Toast 计时、释放模态凭据、关闭面板并清池。清理期间回调发起的新打开请求会被拒绝。热重置完成后可以重新注册并打开面板，关停后管理器不可复用。
- 默认隐藏的预制体会在绑定控件前被激活，确保 `Awake` 先完成控件缓存。`OnOpen` 内允许自关闭或重新打开；管理器会用记录身份复核，避免把已关闭实例当成功返回。`Awake/OnEnable` 阶段仍建议只做自身初始化，不要发起同路径打开/关闭。
- 面板的 `Events`/`OpenEvents` 是 [`UIEventScope`](UIEventScope.cs)：实例级控件监听和 `AddCustomEventListener` 使用 `Events`，入池保留，清池或销毁时释放。业务订阅在 `OnOpen` 中登记到 `OpenEvents`，关闭时释放，出池激活前创建新作用域。`OnRefresh` 沿用本次作用域，无需重复绑定。`BasePanel` 的控件缓存现在一次遍历完成，并支持 TMP_InputField、TMP_Dropdown、Scrollbar、ToggleGroup。

## 面板池与诊断

- `[UILoadInfo(..., pool = true)]` 的面板在关闭时尝试移入 `UIPanelPool`。池已满或禁用时会销毁实例，命中时复用实例和控件缓存。
- `UIManager.MaxPooledPerPath` 控制每个路径的空闲实例上限（默认 2，`0` 关闭缓存）。通过该属性调低上限时立即移出超额实例。关闭面板时解除本次打开的作用域登记，复用时重新登记。
- `UIManager.ClearPanelPool()` 只清空空闲实例，保留已打开面板与加载请求。`UPGameRoot` 收到低内存通知时清空所属 UI 的空闲池。独立入口可自行调用。热更重置和关闭管理器也会清池。Unity 延迟销毁对象，检查预制体租约归还时请等到销毁完成。
- 复用实例保留 `Events` 控件绑定；每次关闭先调用 `OnClose`，随后释放 `OpenEvents`，每次打开重新调用 `OnOpen`。业务订阅应放在 `OpenEvents`，不要放进 `Events`。
- `UIManager.CaptureDiagnostics()` 返回 `UIDiagnosticsSnapshot`，包含面板状态/层级/排序/模态/暂停/池标记、加载与打开耗时、池命中/未命中/创建/回收/销毁；`FrameworkDiagnostics.Capture(root).UI` 和日志控制台诊断页也会展示。

## 数据绑定与安全区

- `Observable<T>`（以及热更友好的 `BoolObservable`/`FloatObservable`/`IntObservable`/`StringObservable`/`ColorObservable`）只在值变化时推送；UI 不轮询。
- `UIBinder` 提供 Text、Toggle、Slider、Dropdown、Selectable、GameObject、Graphic、Button 的常用绑定；TMP_Text/TMP_Dropdown 在 `TMPUIBinder` 中，避免不引用 TMP 的程序集被动依赖。绑定返回 `IDisposable`，推荐加入 `BasePanel.OpenEvents` 自动释放。
- Toggle/Slider/Dropdown 使用 `SetValueWithoutNotify` 防止双向绑定回环；ui 改动会回写 Observable。
- 本地化：`LocalizedText`（uGUI）/`LocalizedTMPText`（TMP）填 key 即可，组件由 `IGameServicesConsumer` 注入 `ILocalizationService`，语言切换自动刷新；动态代码可用 `LocalizationBinder.Bind(localization, text, key, args)`，返回 `IDisposable` 加入 `BasePanel.OpenEvents`。语言行/设置面板的 key 约定见 [本地化 README](../../Localization/README.md)。
- 设置面板自带 `UIFocusNavigator`/`UIFocusInputBinder`（手柄/键盘焦点、Cancel 关闭）；`accessibility.uiScale` 由 `UIManager.Configure(IGameServices)` 自动消费，移动端自动挂 `UISafeArea`。
- [VirtualInputControl](VirtualInputControl.cs) 可把 uGUI 指针接到已绑定的动作。按钮模式使用 `action`，摇杆模式使用 `horizontalAction` 和 `verticalAction`。启用射线检测并注入输入服务，详细设置见[输入模块](../../Core/Input/README.md)。
- `UIManager.AutoCreateEventSystem`（默认 `true`）控制初始化或重设画布时没有可用 EventSystem 是否自动创建。通过 `UPGameRootConfig.autoCreateEventSystem` 配置。关闭后需在首个 UI 打开前预置 EventSystem 和输入模块，否则点击/焦点导航不可用。
- 设置面板多选项统一使用下拉；列表在 ScrollRect 外的 `DropdownOverlay` 上生成，避免被 viewport 的 `RectMask2D` 裁剪。`SettingsDropdownCanvasFixer` 把列表 Canvas 的 worldCamera/planeDistance 对齐根 Canvas，避免 Scene 可见但 Game 不可见；Template/Item 使用显式 `anchoredPosition + sizeDelta`，不要用负高度 offset。
- `UISafeArea` 把 RectTransform 锚定到 `Screen.safeArea`，仅在安全区/分辨率变化时重算。

```csharp
StringObservable title = new StringObservable("Settings");
UIBinder.AddTo(OpenEvents, UIBinder.BindText(titleLabel, title));
BoolObservable muted = new BoolObservable(false);
UIBinder.AddTo(OpenEvents, UIBinder.BindToggle(muteToggle, muted));
```

## 动态列表与设置行

- [`UISettingItem`](UISettingItem.cs) 是设置行的视图描述（Key/Label/Description/控件类型/Observable/选项/范围），不依赖 `ISettingsService`；业务 Presenter 负责把设置服务包装成 `BoolObservable`/`FloatObservable`/`IntObservable`/`StringObservable`。
- [`UISettingList`](UISettingList.cs) 按控件类型从行池取用行预制体；同索引同类型只重新绑定（不重新实例化），控件类型变化时换行，行数减少时回到池中。`CreatedRows`/`ReusedRows`/`ReleasedRows`/`PooledRows` 用于诊断复用效果。
- 行预制体根节点挂 [`UISettingToggleRow`](UISettingRows.cs)/`UISettingSliderRow`/`UISettingDropdownRow`/`UISettingButtonRow`/`UISettingReadOnlyRow`；`UISettingList` 把 `Key` 归入 `Button`，两者共用行预制体和池。`Label`/`Value`/`Description` 可按名称自动查找，uGUI Text 与 TMP_Text 都支持。
- Slider 支持 Min/Max/Step 吸附与数值文本；Dropdown 选项来自描述；Button/Key 的点击由 `Action` 承接。行的 `Bind` 会先释放上一次订阅，池化复用不会叠加监听。
- [`UIItemPool`](UIItemPool.cs) 是不限于设置面板的通用行池，也可用于背包/任务等滚动列表；空闲上限、清理与计数见代码。
- 框架内置系统设置面板：[`SettingsPresenter`](SettingsPresenter.cs) 把 `ISettingsService` 描述表转成 `UISettingItem`（含键位捕获、预览确认、分区过滤）；[`SettingsPanel`](SettingsPanel.cs) 在运行时构建布局，预制体只需根节点（`Resources/UI/SettingsPanel`）。内置面板自行创建行，下面的 `UISettingList` 示例适用于自定义面板。通过注入的 `IUIService ui` 调用 `await ui.ShowPanelAsync<SettingsPanel>()`，新增设置项不需要改面板。

```csharp
// 在自定义面板的子节点添加 UISettingList，先在 Inspector 注册 Slider 和 Dropdown 行。
// toggleRowPrefab 引用 Toggle 行预制体根节点上的 UISettingToggleRow。
UISettingList list = GetComponentInChildren<UISettingList>(true);
if (list == null) return;
list.SetRowPrefab(UISettingControl.Toggle, toggleRowPrefab); // 也可在 Inspector 注册
list.SetItems(new[]
{
    UISettingItem.CreateToggle("audio.mute", "静音", muted),
    UISettingItem.CreateSlider("audio.volume", "音量", volume, 0f, 1f, 0.05f),
    UISettingItem.CreateDropdown("display.mode", "显示模式", mode, new[] { "全屏", "窗口" })
});
```

## 焦点导航与 UI 缩放

- [`UIFocusNavigator`](UIFocusNavigator.cs) 管理面板/页签内焦点：`FocusFirst` 默认选中、`Navigate` 方向移动、`NavigateOrAdjust` 在滑块上左右微调、`Submit` 确认、`Cancel` 走 `BackRequested`、`RememberFocus`/`RestoreFocus` 切页恢复；只接管本节点子树，不会抢其它面板的选中项。
- [`UIFocusInputBinder`](UIFocusInputBinder.cs) 可选组件：把 `IInputService` 的 UI 上下文动作（`NavigateVertical/NavigateHorizontal/Confirm/Cancel`）接到导航器，支持按住方向键重复导航；通用面板按需挂载，内置设置面板会自动挂载。
- `UIFocusInputBinder` 将 `IInputService` 的动作映射到导航器。托管面板只允许可交互的返回栈顶处理，每帧由一个面板接收，关闭上层时同次按键不会继续传给下层。禁用的控件不能提交或调整。独立菜单可以直接绑定导航器。
- [`UICanvasScale`](UICanvasScale.cs) 把设计分辨率按缩放系数换算到 `CanvasScaler.referenceResolution`（0.5–2，1 为基准）；`UIManager.SetUiScale`/`IUIService.UiScale` 控制框架 Canvas，也可 `Bind(FloatObservable)` 跟随设置项。它只改参考分辨率，不改 match 模式或像素密度。`UIManager.Configure(IGameServices)` 会自动消费 `accessibility.uiScale`。
- 与 [`UISafeArea`](UISafeArea.cs) 组合覆盖 0.8–1.3 缩放、刘海屏与 21:9。

```csharp
// 在自定义 BasePanel 的 OnOpen 中登记。内置 SettingsPanel 已处理返回。
// DisposableAction 来自 UPandaGF.Core，随本次关闭解除订阅。
navigator.SetDefault(firstButton);
var current = navigator;
System.Action onBack = () => UI.ClosePanel(GetType());
current.BackRequested += onBack;
OpenEvents.Add(new DisposableAction(() => current.BackRequested -= onBack));

// 以下逻辑放在输入控制器中。已有 UIFocusInputBinder 时跳过，避免重复派发。
if (services.Input.GetButtonDown("Cancel", InputContexts.UI)) navigator.Cancel();
```

## 渲染管线适配

- `UIManager` 在创建或接收 UI 相机后自动调用 [`UICameraPipeline`](UICameraPipeline.cs) 协商相机关系：
  - **Built-in**：保证 `depth >= 10`，保持 Canvas 的 `ScreenSpaceCamera`。
  - **URP（方案 B）**：注册或重新适配时将 UI 相机的 `depth` 提升到至少 `UICameraPipeline.DefaultDepth`，保留更高值。若场景存在 `Camera.main`，把 UI 相机设为 `Overlay` 并加入主相机的 Camera Stack，关闭 UI 相机的后处理；主相机保持 `Base`。主相机尚未加载时先回退 Base，随后在 `SceneManager.sceneLoaded`、管线切换或手动 `RefreshCameraStack()` 时重试。
  - **HDRP**：反射追加 `HDAdditionalCameraData` 并开启 `clearDepth`。
- 随包的 `Resources/UI/UICamera` 预制体保留 Camera 和 PhysicsRaycaster，不再序列化 URP 专属组件。若项目直接实例化该预制体，请通过 `ResetCamera` 注册，或自行调用 `UICameraPipeline.Adapt`。升级时检查对原 URP 附加组件的直接引用与预制体覆盖。
- 不引用 URP/HDRP 程序集：未安装对应管线时只记录一次警告，Built-in 工程照常工作。`RenderPipelineManager.activeRenderPipelineTypeChanged` 会在运行时切换 SRP 后重新适配，无需重建 Canvas。
- `UICameraPipeline.Detect()` 返回 `BuiltIn`/`Universal`/`HighDefinition`/`Unknown`；`ConfigureOverlay`/`RemoveFromStack`/`MakeBase` 可供自定义相机流程使用。`UIManager.UiCameraStackOwner` 可查询当前持有 UI 相机的主相机。
- 通过 `UICameraRegister`/`ResetCamera` 注册的场景 UI 相机走同一流程；若相机已预先配置为 Overlay 并加入 stack，`UICameraPipeline` 会保留该配置，不会改回 Base。

## 校验与脚本生成

- 菜单 **UPandaGF/UI/校验面板配置** 检查运行时面板的特性、路径、层级与加载方式。Resources 预制体根节点必须是 `RectTransform`，可以留空让管理器添加面板，或只挂一个匹配的 `BasePanel`。校验也会报告丢失的脚本引用与同名同类型交互控件。
- AssetBundle 路径使用完整清单键，例如 `Assets/UI/Demo.prefab`。启用 AssetBundle 且存在随包清单时，校验器精确核对 `sourcesDic`。没有随包清单时提示跳过映射检查，远程清单由项目自行核对。
- CI/批处理入口：[`UIPanelValidator.ValidateForCI`](../../../Editor/UIEditor/UIPanelValidator.cs) 或 `Tools/ci/validate-ui-panels.ps1` / `.sh`；EditMode 用例 `PackagePanelsPassValidation` 也会在 CI 中失败。默认跳过测试/示例/Editor 程序集，宿主 `Assembly-CSharp` 的业务面板会纳入。
- 通过 **UPandaGF/UI/面板脚本生成器** 或 `GameObject/UPandaGF/UI/生成面板脚本` 选择输出目录。首次创建 `<类名>.cs` 与 `<类名>.Bindings.cs` 两个 partial 文件。业务文件只创建一次，重新生成只更新绑定文件内的 `[UILoadInfo]`、字段、`OnAwake` 缓存和事件监听。保留两份文件的首行标记，标记、类型或命名空间不匹配时生成器会停止写入。
- 在业务文件的 `OnOpen` 保留 `BindOpenEvents();`。启用自动绑定交互事件后，按节点名处理 `OnButtonClick`、`OnValueChanged` 或 `OnEndEdit`。这些 partial 回调可选，增删控件后不必同步增删函数。业务代码里直接引用过的字段若被删除或改名，仍需调整对应引用。
- 生成器与运行时按节点名称和组件类型绑定，包含未激活节点并跳过嵌套面板。一个节点可同时绑定 Image 和 Button。重名同类只取首个，包含 TMP 控件。自动缓存找不到控件时会记录错误并跳过对应监听。
- 生成后按提示把组件挂到预制体根节点（或让 `UIManager` 按 Type 添加），并运行面板校验。旧项目升级见 [MIGRATION-UI.md](../../../Documentation~/MIGRATION-UI.md)。

## 热更新接入

同一个管理器中，一条路径只登记一个面板类型。首次显式注册或通过类型校验的打开请求会登记路径。重复注册同一类型成功，冲突注册返回 `false`，冲突打开返回空结果。查询和关闭只匹配原类型，不改变登记，也不会取消其他类型的加载。关闭页面后路径仍保留，替换类型前请调用 `ResetForHotUpdate()`。

- 面板脚本可放在热更新程序集；推荐预制体只保留 AOT 视觉节点，由 `UIManager` 在打开时通过 Type 添加面板组件。管理器使用 `AddComponent(Type)`，不会从 AOT 代码调用 `AddComponent<T>`。
- 热更程序集加载完成后调用 `RegisterPanels(assembly)` 或 `RegisterPanel(type)`；`GameLaunchExample` 已在加载每个程序集后注册。按 `UILoadInfo.loadPath` 打开时，未显式注册也会从已加载程序集兜底扫描。
- 热更代码使用非泛型入口：`OpenAsync(Type)`、`OpenInScopeAsync(Type, scope)`、`OpenAsync(loadPath)`、`ClosePanel(Type)`、`GetPanel(Type)`、`ShowToastAsync(Type)`。泛型 API 只用于 AOT 已知类型。
- 卸载/重载程序集前调用 `ResetForHotUpdate()`：取消加载中请求、关闭面板、清空 Toast 队列和类型缓存；之后注册新程序集。不要继续使用旧句柄或旧 Type。
- HybridCLR 的 AOT 元数据/泛型注册仍由宿主启动流程负责；UI 程序集不直接依赖 HybridCLR API。

[面板加载和关闭](UIManager.cs) · [资源凭据](PanelResourceLease.cs) · [Phase 1 UI 回归](../../../Tests/PlayMode/UIPhase1RegressionTests.cs) · [Phase 2 层栈回归](../../../Tests/PlayMode/UIPhase2LayerStackTests.cs) · [列表/焦点回归](../../../Tests/PlayMode/UIListAndFocusTests.cs) · [作用域回归](../../../Tests/PlayMode/P1RegressionTests.cs)

## 场景 UI 组件

| 组件 | 使用方法和边界 |
| --- | --- |
| [UICanvasRegister](UICanvasRegister.cs)、[UICameraRegister](UICameraRegister.cs) | 在 Start 注册场景的 Canvas 或 Camera。自定义 Canvas 缺少层级时会自动补层（新名 `Background/Main/Popup/Guide/Toast`，兼容旧名 `Bot/Mid/Top/System`）；已有面板或加载中请求时 `ResetCanvas` 会拒绝切换，避免面板落到旧 Canvas。EventSystem 缺失时会创建，并按当前 Input Handling 选择默认输入模块。 |
| [SimpleLoadUI](SimpleLoadUI.cs) | 使用随框架提供的 `UI/SimpleLoadUI` 预制体，调用 `SetMessage(progress, message)` 推进显示。由业务连接场景进度，预制体需保留 `ProgressSlider`、`message` 和 CanvasGroup。 |
| [DragArea](UITool/DragArea.cs) | 将脚本挂到带 Image 的交互节点，指定要拖动的 RectTransform。使用其父 RectTransform 的坐标系更新位置，拖拽范围及放置规则由业务实现。 |
| [WorldSpaceOverlayUI](UIRender/WorldSpaceOverlayUI.cs) | 在 Start 为指定或当时找到的 Graphic、TextMeshProUGUI 复制材质并设置 `unity_GUIZTestMode`。效果取决于 shader 是否读取该属性。组件销毁时恢复材质；后来生成的控件需要单独接入。 |
| [UnityBuiltinFont](UnityBuiltinFont.cs) | 编辑器生成资产可用 `Get()` 获取内置字体。运行期 `GetDefault()` 优先尝试系统 CJK 字体，设备无相应字形时回退。`ReplaceBuiltinFonts(root)` 只处理普通 uGUI Text。 |

[加载面板预制体](../../Resources/UI/SimpleLoadUI.prefab)
