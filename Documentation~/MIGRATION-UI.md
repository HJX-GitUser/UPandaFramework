# UI 框架迁移指南（0.8 → 0.9）

> 适用于从 `UI Phase 0/1`（0.8.0 工作树）及更早版本升级到当前 UI Phase 4/5 的项目。
> `UIManager.Instance` 已移除，旧调用必须迁移。层级枚举的旧名和部分面板方法仍可用，见下文。

## 1. UIManager 不再是单例

旧代码：

```csharp
UIManager.Instance.ShowPanelAsync<SettingsPanel>();
```

场景组件实现 `IUIServiceConsumer`，等 `ConfigureUi` 注入后再打开。也可以从已就绪的根实例取得 `root.UI`。以下代码返回句柄供调用方在需要时关闭。

```csharp
public sealed class SettingsLauncher : MonoBehaviour, IUIServiceConsumer
{
    private IUIService ui;
    public void ConfigureUi(IUIService service) { ui = service; }

    public Task<UIPanelHandle<SettingsPanel>> OpenAsync()
    {
        return ui.OpenAsync<SettingsPanel>();
    }
}
```

常规打开使用 `OpenAsync` 并检查空结果。需要在加载中切换页面时，用 `ui.BeginOpen(typeof(InventoryPanel), arg)` 立即取得本代次句柄。请求被拒绝返回 null，加载中可调用 `CloseAsync()`。同代次等待者共享一次加载，取消后都返回空。使用 `State` 区分加载失败（`Failed`）和主动关闭（`Closed`）。

## 2. 生命周期

| 阶段 | 调用时机 | 说明 |
| --- | --- | --- |
| `Awake` / `OnAwake` | 每个实例仅一次，池复用时跳过 | 只做自身初始化、控件缓存；此时 `UI`/`Services` 尚未注入 |
| `OnOpen` | 每次成功打开 | 应用参数、刷新显示；`OpenEvents` 可用 |
| `OnRefresh` | 已打开时再次请求 | 只置顶+刷新，不重复 `OnOpen` |
| `OnPause` / `OnResume` | 被上层模态遮挡/恢复 | 停输入、动画、计时器 |
| `OnClose` | 每次关闭 | 停止逻辑；`OpenEvents` 由框架释放 |

必须实现抽象的 `OnOpen(object panelArg = null)` 与 `OnClose()`。`OnAwake` 是可选的 `protected override`。

> 注意：`BasePanel.Awake` 负责一次性控件缓存并调用 `OnAwake`，业务不要覆盖 `Awake`；如需初始化重写 `OnAwake`。

## 3. 层级枚举

新名与旧名同值，序列化不会错位：

| 新名 | 旧名 | 值 | 用途 |
| --- | --- | --- | --- |
| `Background` | `Bot` | 0 | 背景/常驻底图 |
| `Main` | `Mid` | 1 | 主页面、HUD |
| `Popup` | `Top` | 2 | 弹窗、设置、确认框 |
| `Guide` | `System` | 3 | 引导、强制说明 |
| `Toast` | （新增） | 4 | 轻提示 |

场景节点同时兼容 `Background/Main/Popup/Guide/Toast` 与 `Bot/Mid/Top/System`；缺失节点由 `UIManager` 自动补建。新预制体/场景建议直接用新名。

```csharp
// 旧
[UILoadInfo(E_UI_Layer.Top, AssetLoadMethod.Resources, "UI/SettingsPanel")]
// 新（同值，推荐）
[UILoadInfo(E_UI_Layer.Popup, AssetLoadMethod.Resources, "UI/SettingsPanel", modal = true)]
```

`UILoadInfo` 新增可选属性：`placement`、`modal`、`pauseGame`、`closeOnBack`、`order`、`pool`；三参数构造函数保持不变。

## 4. 打开/关闭与竞态

- 同路径并发打开共享一次加载，只有首次成功打开执行 `OnOpen`；已打开时再次请求会置顶并调用 `OnRefresh`。
- 加载中关闭会取消本次请求；迟到的资源租约只归还，不再注册/`OnOpen`。
- 同一路径只能对应一个面板类型与一个作用域；跨类型/跨作用域请求会记录错误并返回 null。
- `OpenAsync<T>`/`OpenInScopeAsync<T>`/`OpenAsync(Type)`/`OpenAsync(loadPath)` 返回句柄；旧句柄带代次，不会误关重开的新实例。
- 返回键：`UIManager.HandleBack()` 只关栈顶可关闭面板；`closeOnBack=false` 会拦截。
- Toast：`ShowToastAsync<T>(arg, duration)` 要求面板声明 `E_UI_Layer.Toast`，队列串行、不参与返回栈。

```csharp
Task<UIPanelHandle<SettingsPanel>> opening = ui.OpenAsync<SettingsPanel>(arg);
// 用户立刻关闭
ui.ClosePanel<SettingsPanel>();
var handle = await opening;
// 加载中关闭会得到 null。若已先完成打开，返回的句柄可能已关闭，使用前检查 handle?.IsOpen。
```

## 5. 事件自动解绑

旧写法：

```csharp
closeButton.onClick.AddListener(Close);
settings.Changed += OnSettingsChanged;
// OnClose 里手动 RemoveListener/退订，容易漏
```

新写法在面板作用域内登记。这里假设面板实现了总线消息对应的 `IEventListener<T>`，`settings` 是 `ISettingsService`，`OnSettingsChanged` 接受 `SettingsChange`。`DisposableAction` 位于 `UPandaGF.Core`。

```csharp
protected override void OnAwake()
{
    // 控件级、随面板实例存活
    Events.Listen(closeButton.onClick, Close);
}

public override void OnOpen(object panelArg = null)
{
    // 每次打开登记，关闭/池化复用时自动释放
    OpenEvents.Listen(slider.onValueChanged, OnVolumeChanged);
    OpenEvents.Subscribe(bus, this);
    var source = settings;
    source.Changed += OnSettingsChanged;
    OpenEvents.Add(new DisposableAction(() => source.Changed -= OnSettingsChanged));
}
```

框架在 `OnClose` 后释放 `OpenEvents`。回到池中时保留 `Events`，实例退出复用或销毁时再释放。不要在 `OnClose` 里重复退订同一事件；自定义 `IDisposable` 可直接 `OpenEvents.Add`。

`UIManager.AddCustomEventListener` 静态版本仍保留；面板内优先用 `Events.Add`/`BasePanel.AddCustomEventListener`，它们会随面板释放。

## 6. 面板池

```csharp
[UILoadInfo(E_UI_Layer.Main, AssetLoadMethod.Resources, "UI/Inventory", pool = true)]
```

- 关闭后实例移入池，再次打开优先复用；`UIManager.MaxPooledPerPath` 控制空闲上限（默认 2，0 关闭）。
- 每次关闭调用 `OnClose` 并释放 `OpenEvents`；每次打开重新 `OnOpen`。
- 每次在 `OnOpen` 重置滚动位置、动画和临时文本，在 `OnClose` 停止计时器。`OnAwake` 只负责实例首次初始化。
- 业务订阅放 `OpenEvents`，不要放 `Events`；否则复用时仍持有旧监听。

## 7. 数据绑定

旧写法：在 `Update` 里读 Model、手动刷新；或每次打开读一次。

新写法：

```csharp
private readonly BoolObservable muted = new BoolObservable();
private readonly FloatObservable volume = new FloatObservable();

public override void OnOpen(object panelArg = null)
{
    UIBinder.AddTo(OpenEvents, UIBinder.BindToggle(muteToggle, muted));
    UIBinder.AddTo(OpenEvents, UIBinder.BindSlider(volumeSlider, volume));
    OpenEvents.Add(volume.Subscribe(v => volumeLabel.text = v.ToString("P0"), invokeCurrent: true));
}
```

- `Observable<T>` 只在值变化时推送；UI 不轮询。
- Toggle/Slider/Dropdown 双向绑定使用 `SetValueWithoutNotify` 防回环。
- TMP 绑定在 `TMPUIBinder`；不引用 TMP 的程序集只依赖 `UIBinder`。
- 绑定返回 `IDisposable`，放进 `OpenEvents` 即可随关闭释放。

## 8. 动态列表与设置行

自定义面板可在子节点添加 `UISettingList`，先在 Inspector 注册 Toggle、Slider、Dropdown 三种行预制体，再传入描述表。内置 `SettingsPanel` 按描述动态创建行，无需挂载此列表。

```csharp
// UISettingList 是 MonoBehaviour，不能传给要求 UIBehaviour 的 GetControl<T>。
UISettingList list = GetComponentInChildren<UISettingList>(true);
if (list == null) return;
list.SetItems(new[]
{
    UISettingItem.CreateToggle("audio.mute", "静音", muted),
    UISettingItem.CreateSlider("audio.volume", "音量", volume, 0f, 1f, 0.05f),
    UISettingItem.CreateDropdown("display.mode", "显示模式", mode, new[] { "全屏", "窗口" })
});
```

- 行预制体根节点挂 `UISettingToggleRow`/`UISettingSliderRow`/`UISettingDropdownRow`/`UISettingButtonRow`/`UISettingReadOnlyRow`，在 `UISettingList` Inspector 注册；`Key` 与 `Button` 共用同一个注册位置，请为两者配置 Button 行。
- 新增设置项只加一条描述；控件类型变化时换行，行数减少时回收。
- `UIItemPool` 是通用行池，也可用于背包/任务列表。
- 行描述 `UISettingItem` 不依赖 `ISettingsService`；Presenter 负责把设置服务包装成 Observable 并写回。

## 9. 焦点与缩放

以下示例适用于自定义 `BasePanel`。内置 `SettingsPanel` 已处理返回并自动添加 `UIFocusInputBinder`，无需重复订阅。

```csharp
[SerializeField] private UIFocusNavigator navigator;

public override void OnOpen(object panelArg = null)
{
    navigator.SetDefault(firstButton);
    var current = navigator;
    System.Action onBack = () => UI.ClosePanel(GetType());
    current.BackRequested += onBack;
    OpenEvents.Add(new DisposableAction(() => current.BackRequested -= onBack));
}
```

- `FocusFirst`/`Navigate`/`NavigateOrAdjust`/`Submit`/`Cancel`/`RememberFocus`/`RestoreFocus`；只接管自身子树，不抢其它面板焦点。
- 使用 `UIFocusInputBinder` 将输入动作交给导航器。托管面板仅允许可交互的返回栈顶接收动作，同次按键不会穿透到下层。提交与调节前会复核控件是否可交互。
- `UIManager.SetUiScale(1.25f)`（或 `UICanvasScale.Scale`/`Bind(FloatObservable)`）按反比换算 CanvasScaler 参考分辨率；与 `UISafeArea` 组合覆盖 0.8–1.3 缩放、刘海与 21:9。

### UI 相机与渲染管线

- `UIManager` 自建或通过 `UICameraRegister`/`ResetCamera` 接收的相机都会自动协商：Built-in 保证 `depth >= 10`；URP 使用方案 B（UI 相机 Overlay + 主相机 Camera Stack），没有主相机时先回退 Base，并在场景加载/管线切换/`RefreshCameraStack()` 时重试；HDRP 追加 `HDAdditionalCameraData` 并开启 `clearDepth`。
- 不需要在业务里手动 `AddComponent<UniversalAdditionalCameraData>()`；包不引用 SRP 程序集，未安装对应管线时只警告一次。URP 主相机需要是 `Camera.main`（Tag = MainCamera）；多主相机项目可在切换后调用 `UIManager.RefreshCameraStack()`，或用 `UiCameraStackOwner` 查询当前持有者。
- 运行时切换画质/渲染管线后会自动重新适配，并从旧主相机 stack 移除 UI 相机；已预先配置为 Overlay 并加入 stack 的相机不会被改回 Base。

## 10. 校验器与脚本生成器

- 菜单 **UPandaGF/UI/校验面板配置**：扫描运行时程序集里的 `BasePanel` 子类，检查 `[UILoadInfo]`、路径唯一性/格式、层级、Resources 预制体根 RectTransform、重名交互控件。
- CI/批处理：`Tools/ci/validate-ui-panels.ps1` / `.sh`，或直接 `-executeMethod UPandaGF.GFEditor.UIPanelValidator.ValidateForCI`；EditMode 用例 `PackagePanelsPassValidation` 也会在 CI 中失败。
- 通过 **UPandaGF/UI/面板脚本生成器** 或 **GameObject/UPandaGF/UI/生成面板脚本** 选择输出目录。业务代码放在首次创建的 `<类名>.cs`，生成器只会更新 `<类名>.Bindings.cs`。请保留两份文件的首行标记。与目标角色、完整类型名不符的同名文件会阻止生成。
- 在 `OnOpen` 调用 `BindOpenEvents()`。可选择实现 `partial void OnButtonClick(string name)`、`OnValueChanged` 或 `OnEndEdit`，通过原节点名判断事件来源。增删按钮后重新生成绑定即可。业务代码直接使用的控件字段若已删除，请一并调整。
- 脚本按节点名称与控件类型绑定，支持同一节点挂 Image 和 Button。嵌套面板单独处理，重名同类型只绑定首个。校验器会报告同名同类型交互控件、缺失脚本与根面板类型冲突。
- 只有生成的字段使用 TMP 类型时才引入 `TMPro`。此时自定义 asmdef 需要添加 `Unity.TextMeshPro` 引用。

## 11. 兼容性检查清单

- [ ] 所有 `BasePanel` 子类都有 `[UILoadInfo]` 与 `OnOpen`/`OnClose` 实现。
- [ ] 旧层级枚举名（`Bot/Mid/Top/System`）可继续编译；新代码改用新名。
- [ ] 面板内不再直接 `Resources.Load` / `FindObjectOfType<UIManager>`，改用 `IAssetService` / 注入的 `IUIService`。
- [ ] 手动 `AddListener`/`RemoveListener` 已迁移到 `Events`/`OpenEvents`（或确认成对且覆盖所有路径）。
- [ ] 池化面板的 `OnClose`/`OnAwake` 会重置滚动、动画、计时器与临时文本。
- [ ] 模态面板的 `OnPause`/`OnResume` 能停止/恢复输入与计时器。
- [ ] 自定义设置列表按描述表显示行，检查复用后旧订阅是否已释放。
- [ ] 手柄焦点、返回键、UI 缩放与安全区在目标设备复测。
- [ ] 运行 `UPandaGF/UI/校验面板配置`，0 error。

## 12. 已知限制

- 按路径读取使用 `UIManager.OpenPanelsByPath`，按类型查询用 `GetPanel`，按层遍历或关闭面板用 `GetOpenPanels` 获取快照。频繁查询可用 `CopyOpenPanelsTo(list, layer)` 复用列表。可写镜像 `panelDic` 和旧资源入口 `SetResourcesLoader` 已移除，资源服务通过 `Configure` 注入。
- `UIPanelHandle` 关闭后 `Panel` 为 null；不要缓存 `Panel` 引用越过关闭。
- HybridCLR 的 AOT 元数据/泛型注册仍由宿主启动流程负责；热更面板按 `RegisterPanels`/`RegisterPanel` 注册。
- Input System-only 宿主仍需用 `InputSystemUIInputModule`（UIManager 会尝试替换旧模块）。
- AssetBundle 使用完整清单键，如 `Assets/UI/Demo.prefab`。项目配置 AssetBundle 且存在随包清单时按 `sourcesDic` 精确检查路径和大小写，无本地清单时仅提示跳过。
- 宿主使用自定义 asmdef 显式引用 `UPandaGF.UI` 和实际使用的依赖。源码同步会覆盖目标包目录，请把业务改动留在宿主的独立目录。
