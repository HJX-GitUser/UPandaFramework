# 输入系统（Input）

> 0.8.2 起，输入系统代码集中在本目录（实现）与 [`Runtime/Contracts/Input`](../../Contracts/Input/README.md)（契约）。
> 本目录是阅读/扩展输入系统的入口；后台映射、上下文、暂停与 UI 联动都在这里说明。

## 1. 定位

输入系统解决两件事：

1. **业务按“动作名”取输入**：业务只调用 `services.Input.GetAxis/GetButton/GetButtonDown/GetButtonUp`，
   不直接接触 `Input` 或 `Keyboard.current`，从而同时适配旧 Input Manager 与新 Input System。
2. **新旧输入后端可切换**：绑定仍是“轴名 + KeyCode”，通过 `InputBackendFactory` 在
   `UnityLegacyInputBackend` 与 `InputSystemBackend` 之间按工程 Active Input Handling 自动选择，
   `UPGameRootConfig.inputBindings` 无需改写。

0.9.7 新增动作组合、短按和长按、触控按钮与摇杆。新 Input System 后端还支持指定手柄和监听插拔。原有 14 条默认绑定、玩家覆盖层与 `IInputService` 签名保持兼容，上述功能均可按需启用。

## 2. 分层与目录

```text
业务 / UI / PauseMenuController
        │ IInputService（Contracts/Input）
        ▼
InputService（本目录）—— 绑定表 + 上下文栈 + 暂停屏蔽
        │ IInputBackend
        ▼
InputBackendFactory
   ├─ InputSystemBackend（Keyboard/Mouse/Gamepad 直读）
   └─ UnityLegacyInputBackend（UnityEngine.Input）
        ▲
UPGameRootConfig.inputBindings ← GameRootConfig.json / Inspector
```

| 路径 | 程序集 | 职责 |
| --- | --- | --- |
| [`Runtime/Contracts/Input/IInputService.cs`](../../Contracts/Input/IInputService.cs) | Contracts | 对外契约：查询、上下文、运行时绑定/改键/覆盖层 |
| [`Runtime/Contracts/Input/InputBinding.cs`](../../Contracts/Input/InputBinding.cs) | Contracts | 绑定模型、`Clone()`、`Defaults()` |
| [`Runtime/Contracts/Input/InputContexts.cs`](../../Contracts/Input/InputContexts.cs) | Contracts | `Gameplay/UI/Rebind/Cutscene` 上下文常量 |
| [`Runtime/Contracts/Input/InputRebindRules.cs`](../../Contracts/Input/InputRebindRules.cs) | Contracts | 保留键与同上下文冲突检测规则 |
| [`Runtime/Contracts/Input/InputRebindResult.cs`](../../Contracts/Input/InputRebindResult.cs) | Contracts | 改键结果枚举 |
| [`Runtime/Contracts/Input/InputBindingOverlay.cs`](../../Contracts/Input/InputBindingOverlay.cs) | Contracts | 玩家键位覆盖层 JSON POCO |
| [`InputService.cs`](InputService.cs) | Core | 动作映射、上下文栈、暂停屏蔽、绑定管理、改键/捕获/覆盖层 |
| [InputGesture.cs](InputGesture.cs) | Core | 按动作名跟踪组合键、短按与长按 |
| [IVirtualInputService.cs](../../Contracts/Input/IVirtualInputService.cs) · [InputService.Virtual.cs](InputService.Virtual.cs) | Contracts · Core | 可选的触控输入契约与每个服务独立的虚拟控件 |
| [VirtualInputControl.cs](../../UI/UIMgr/VirtualInputControl.cs) | UI | 用 uGUI 的指针事件驱动按键或二维摇杆 |
| [`InputBackend.cs`](InputBackend.cs) | Core | `IInputBackend` 抽象 + 旧 Input Manager 实现 + 可捕获键表 |
| [`InputSystemBackend.cs`](InputSystemBackend.cs) | Core | 新 Input System 后端、工厂、`InputKeyMapping` |
| [`InputBindingOverlayStore.cs`](InputBindingOverlayStore.cs) | Core | 覆盖层 JSON 原子写/备份读取（轻量持久化） |
| [`PauseMenuController.cs`](PauseMenuController.cs) | Core | 可复用暂停菜单（暂停凭据 + UI 上下文 + Pause/Cancel） |
| [`Runtime/UI/UIMgr/UIFocusInputBinder.cs`](../../UI/UIMgr/UIFocusInputBinder.cs) | UI | 把 `IInputService` UI 动作接到 `UIFocusNavigator` 的组件 |
| [`Runtime/Core/Services/GameTimeService.cs`](../Services/GameTimeService.cs) | Core | 可嵌套暂停凭据/游戏时钟（被 InputService 读取 IsPaused） |
| [`Runtime/Assets/UPGameRootConfig.cs`](../../Assets/UPGameRootConfig.cs) | Assets | `inputBindings` 配置、JSON 读写与校验 |
| [`Runtime/UI/UIMgr/UIFocusNavigator.cs`](../../UI/UIMgr/UIFocusNavigator.cs) | UI | 焦点导航 API（需宿主把 IInputService 动作接进来） |
| [`Tests/EditMode/Input`](../../../Tests/EditMode/Input) | Tests | 映射/契约/配置校验测试 |

## 3. 快速使用

```csharp
// 查询（context 默认 InputContexts.Gameplay）
float move = services.Input.GetAxis("MoveVertical");
if (services.Input.GetButtonDown("Jump")) Jump();
if (services.Input.GetButtonUp("Jump")) OnJumpReleased();

// 压入 UI 上下文：Gameplay 被阻断，UI 动作仍可读
using (services.Input.PushContext(InputContexts.UI))
{
    if (services.Input.GetButtonDown("Cancel", InputContexts.UI)) Close();
}
```

运行时改键 / 枚举绑定（设置系统用）：

```csharp
services.Input.Bind(new InputBinding
{
    action = "Jump",
    context = InputContexts.Gameplay,
    positive = KeyCode.Space
});

foreach (var binding in services.Input.GetBindings())
{
    // 展示/保存到玩家覆盖层
}

services.Input.Unbind("Jump", InputContexts.Gameplay);
```

注意：

- `Bind` 是拷贝语义；要覆盖同一 `context/action` 再调用一次 `Bind` 即可。
- `Bind/Unbind/PushContext` 在 `IInputService.Dispose` 后抛 `ObjectDisposedException`；
  `Get*` 返回 0/false。
- 轴类动作（`MoveVertical/MoveHorizontal`）的轴名不可运行时改绑（旧 Input Manager 限制）。

### 3.1 运行时改键（设置面板）

```csharp
// 用 TryRebind：自动做保留键与同上下文冲突校验
var result = services.Input.TryRebind(new InputBinding
{
    action = "Jump", context = InputContexts.Gameplay, positive = KeyCode.Q
});
switch (result)
{
    case InputRebindResult.Success: /* 已生效，可落盘 */ break;
    case InputRebindResult.Conflict: /* 提示“该键已被其它动作占用” */ break;
    case InputRebindResult.ReservedKey: /* F1–F12 等保留键 */ break;
    case InputRebindResult.InvalidBinding: /* 配置非法 */ break;
}

// 捕获态：压 Rebind 上下文屏蔽普通操作，然后每帧尝试捕获
using (services.Input.PushContext(InputContexts.Rebind))
{
    while (capturing)
    {
        if (services.Input.TryCaptureKey(out var key)) { Apply(key); break; }
        yield return null;
    }
}

// 恢复默认 / 导出与恢复玩家覆盖层
services.Input.ResetToDefaults();
var overrides = services.Input.ExportOverrides();
string json = InputBindingOverlay.ToJson(new InputBindingOverlay { bindings = overrides });
InputBindingOverlayStore.Save(InputBindingOverlayStore.DefaultPath, new InputBindingOverlay { bindings = overrides }, out var error);
var loaded = InputBindingOverlayStore.Load(InputBindingOverlayStore.DefaultPath, out error);
if (loaded != null) services.Input.ApplyOverrides(loaded.bindings);
```

- `InputRebindRules.DefaultReservedKeys` 默认 F1–F12；`TryRebind(..., allowReservedKey: true)` 可放行。
- `ExportOverrides()` 只导出相对默认表变化的部分，新版本新增默认动作时旧覆盖层不会误覆盖。
- `InputBindingOverlayStore` 是独立使用输入模块时可选的持久化入口。内置设置面板通过 `settings.Set("input.bindings", input.ExportOverrides())` 保存玩家覆盖层。使用设置服务时避免同时维护两份键位文件。

### 3.2 按动作识别组合键与长按

为每个玩家的每个手势保留一个 `InputGesture`，在 `Update` 里每帧调用一次 `Sample`，禁用时调用 `Reset()`。示例中先把 `Sprint` 绑定到左 Shift，再按原有的 `Jump`。修改任一动作的绑定后，手势会读取新键位。

```csharp
private readonly InputGesture jump = new InputGesture("Jump", holdSeconds: 0.5f, modifier: "Sprint");

private void ConfigureJump(IInputService input)
{
    input.Bind(new InputBinding { action = "Sprint", positive = KeyCode.LeftShift });
}

private void PollJump(IInputService input)
{
    switch (jump.Sample(input))
    {
        case GestureEvent.Tapped: Debug.Log("短按跳跃"); break;
        case GestureEvent.HoldStarted: Debug.Log("开始蓄力"); break;
        case GestureEvent.HoldReleased: Debug.Log("释放蓄力"); break;
        case GestureEvent.Canceled: Debug.Log("取消动作"); break;
    }
}
```

省略 `modifier` 即可只用一个动作。组合键要求主键按下时修饰动作已经按住，两者在同一上下文中查询。修饰键提前松开、暂停或上下文遮挡会取消跟踪。组合生效后两键同帧松开按正常结束处理。手势只读取输入，仍可从原始动作读取单键事件，是否同时处理由业务决定。

计时采用 `Time.unscaledTimeAsDouble`。按住达到阈值的首帧报告 `HoldStarted`，可用 `IsHolding` 持续查询。若在两次采样之间越过阈值并松开，直接报告 `HoldReleased`。在禁用后重新启用的组件上应从下一次按下开始跟踪。

### 3.3 触屏按钮与虚拟摇杆

1. 在包含活动 `EventSystem` 和图形射线检测器的画布放置可接收射线的 Image，挂载 [VirtualInputControl](../../UI/UIMgr/VirtualInputControl.cs)。鼠标左键或单个触点可操作一个控件。多指同时操作时每个控件只跟踪最先按下的指针。
2. 按钮模式默认使用 `Jump`。勾选 `joystick` 会输出 `MoveHorizontal`、`MoveVertical`，在底盘短边半径内归一化，按 `deadZone` 去掉中心死区。可把居中锚定的子节点拖至 `handle` 显示摇杆柄。
3. 用 `services.Inject` 注入服务或调用 `control.SetInput(input)`。更改控件动作名或模式后重新注入。自定义输入服务需要实现 [IVirtualInputService](../../Contracts/Input/IVirtualInputService.cs)。控件读取当前服务已经绑定的动作，按钮需要主键，摇杆需要两个不同的轴动作。
4. 在原有的 `GetButton*` 与 `GetAxis` 代码中读取。物理和虚拟输入同时存在时轴取绝对值较大的值，相等时物理输入优先。任一来源仍按住时，另一来源松开不会让动作提前结束。

每个动作的虚拟值在该帧第一次查询时采样。若本帧已经查询，随后到达的指针事件会留给下一帧，快速点击也会保留下按与抬起两条边沿。边沿只在目标帧有效，跳过查询后不会补发。失焦、应用暂停和禁用会清空控件状态。手动使用 `CreateVirtualControl` 时，调用 `SetValue` 写入 -1 到 1 的值，按钮在 0.5 起生效。取消时调 `Reset`，不用时调 `Dispose`。虚拟输入和硬件依照同一套上下文和暂停规则过滤。

## 4. 上下文与暂停

- 上下文是字符串栈，栈顶优先；`PushContext(ctx, blockLower: true)` 会阻断更低层上下文，
  直到该凭据 `Dispose()`。
- 暂停（`IPauseService.IsPaused`）只自动屏蔽 `InputContexts.Gameplay`；`UI` 等其它上下文不屏蔽。
  这是“打开菜单后 Gameplay 失效、菜单还能操作”的基础。
- `PauseMenuController` 是标准组合示例：`Pause("Menu")` + `PushContext(InputContexts.UI)` + 显示菜单，
  关闭时逆序释放；`OnDisable` 兜底，避免 `timeScale` 卡 0。
- `UIManager` 的模态面板（`modal=true`）打开时自动压 `UI` 上下文、关闭释放；
  `pauseGame=true` 则另外申请暂停凭据。

完整时序与边界示例见 [`Runtime/Core/Services/README.md`](../Services/README.md)。

`InputService.GetAxisOrDefault(action, defaultAxis, context)` 只在动作缺失且上下文可用时读取后备轴。已有动作返回 0 时保持为 0。此入口供载具相机等需要兼容旧版配置的组件使用。

## 5. 后端与能力矩阵

后端由编译宏自动选择（`InputBackendFactory.Create()`）：

| Active Input Handling | 宏 | 后端 |
| --- | --- | --- |
| Input Manager (Old) | `ENABLE_LEGACY_INPUT_MANAGER` | `UnityLegacyInputBackend` |
| Input System (New) | `ENABLE_INPUT_SYSTEM` | `InputSystemBackend` |
| Both | 两者都有 | `InputSystemBackend`（优先新系统） |

`InputBackendFactory.UsesInputSystemBackend/SupportsAxis/SupportsKey` 与 `InputKeyMapping`
（`MapToKeyValue/IsSupported`）可用于设置 UI 展示和配置校验。

新后端支持以下设备与映射。

- **轴**：`Vertical`（W/S + 方向键 + 左摇杆）、`Horizontal`（A/D + 方向键 + 左摇杆）、
  `Mouse X`、`Mouse Y`、`Mouse ScrollWheel`。其它轴名返回 0 并只警告一次。
- **键盘**：A–Z、Alpha0–9、F1–F12、小键盘、方向键、标点、修饰键、
  `Insert/CapsLock/NumLock/ScrollLock/Print/Pause/Menu` 等。
- **鼠标**：Mouse0/1/2 + Mouse3（后退）/Mouse4（前进）；Mouse5/6 不支持。
- **手柄**：`KeyCode.JoystickButton0–15` → A/B/X/Y、LB/RB、Back/Start、L3/R3、Dpad、LT/RT
  （框架约定顺序）。要区分玩家，请用设备 ID 选择手柄。
- 未映射的键会打印一次告警；轴名同样只警告一次。完整边界见
  [`RELEASE-NOTES-0.8.2.md`](../../../Documentation~/RELEASE-NOTES-0.8.2.md)。

### 5.1 为每名玩家选择手柄

启用新输入系统时，可通过 `InputSystemBackend.GetGamepadIds()` 获取当前设备 ID 快照。为各玩家创建独立的后端和输入服务，保留相应实例。基础设置仍然使用 `KeyCode.JoystickButton0` 等通用按钮。以下例子创建一个只接受指定手柄的后端，可交给服务安装器的 `InputBackend` 或单独的 `InputService`。

```csharp
#if ENABLE_INPUT_SYSTEM
private InputSystemBackend UsePad(int deviceId)
{
    return new InputSystemBackend { SelectedGamepadId = deviceId, GamepadOnly = true };
}

private System.IDisposable ListenForPads()
{
    return InputSystemBackend.WatchGamepads((id, connected) =>
        Debug.Log($"手柄 {id} 连接状态 {connected}"));
}
#endif
```

`SelectedGamepadId` 默认 0，跟随 `Gamepad.current`。指定非零 ID 后，左摇杆、按钮与按键捕获都使用该设备。目标设备移除或禁用时，手柄输入归零，其他手柄不会接管。默认仍可用键鼠，独占手柄时设 `GamepadOnly = true`。设备 ID 只用于本次运行，重新连接可能产生新 ID。业务应根据加入与移除通知重新确认玩家归属，退出时释放 `WatchGamepads` 返回的订阅。该订阅仅监听设备加入与移除，初始设备请主动枚举。

## 6. 默认绑定

`InputBinding.Defaults()`（`Contracts/Input`）提供 14 条默认动作；实际值可被
`UPGameRootConfig.inputBindings` / `GameRootConfig.json` 覆盖：

| 动作 | 上下文 | 默认键位 |
| --- | --- | --- |
| MoveVertical / MoveHorizontal | Gameplay | 轴 Vertical / Horizontal |
| Handbrake | Gameplay | Space |
| CameraCycle | Gameplay | C |
| Camera1/2/3 | Gameplay | Alpha1/2/3 |
| Pause | Gameplay | Escape |
| Interact | Gameplay | E |
| Jump | Gameplay | Space |
| Confirm / Cancel | UI | Return / Escape |
| NavigateVertical / NavigateHorizontal | UI | 轴 Vertical / Horizontal（UIFocusInputBinder 使用） |

## 7. 配置与校验

配置对象是 `UPGameRootConfig.inputBindings`（Player 从 `StreamingAssets/Data/GameRootConfig.json` 读，
Editor 以面板为准）。`UPGameRootConfigFile.Validate` 会对输入做快速失败校验：

- `action/context` 非空、同 `context/action` 不重复；
- `KeyCode` 合法、动作未绑定检查；
- `axis` 与 `positive/negative` 二选一；
- 输入数组不能为空；
- 新输入后端下：轴名/按键必须在支持列表内（`InputBackendFactory.SupportsAxis/SupportsKey`）。

校验失败会阻止 `SnapshotAndValidate` 返回，避免“配置合法但运行期静默无输入”。

## 8. 测试

| 范围 | 位置 |
| --- | --- |
| 映射回归（含 Alpha0–9 P0 回归、方向键、小键盘、标点、鼠标/手柄支持面） | [`Tests/EditMode/Input/InputMappingTests.cs`](../../../Tests/EditMode/Input/InputMappingTests.cs) |
| 契约/上下文/暂停/Dispose/配置校验 | [`Tests/EditMode/Input/InputServiceContractTests.cs`](../../../Tests/EditMode/Input/InputServiceContractTests.cs) |
| 改键/冲突/保留键/捕获/重置/覆盖层持久化 | [`Tests/EditMode/Input/InputRebindTests.cs`](../../../Tests/EditMode/Input/InputRebindTests.cs) |
| 后端工厂选型 | [`Tests/EditMode/Input/InputSystemIntegrationTests.cs`](../../../Tests/EditMode/Input/InputSystemIntegrationTests.cs) |
| UI 焦点输入接线 | [`Tests/PlayMode/UIFocusInputBinderTests.cs`](../../../Tests/PlayMode/UIFocusInputBinderTests.cs) |
| 后备轴、组合动作、长短按、虚拟按键、摇杆与双手柄热插拔 | [InputExtensionsTests.cs](../../../Tests/PlayMode/InputExtensionsTests.cs)。手柄用例仅在新输入系统启用时运行，用模拟设备验证 |
| PlayMode 中的暂停/上下文/模态集成 | `Tests/PlayMode/P1RegressionTests.cs`、`UIPhase2LayerStackTests.cs` |

0.8.2 的 Old、Both 和 New-only 验证属于[历史版本记录](../../../Documentation~/RELEASE-NOTES-0.8.2.md)。当前通过数要求见[回归测试说明](../../../Tests/README.md)，切换 Active Input Handling 后需重新编译并检查对应设备。

## 9. 已知限制与后续方向

- 新后端通过设备 ID 选择手柄。`Joystick1..8ButtonN` 槽位键和 Unity `InputActionAsset` 自动导入仍未提供。旧 Input Manager 的硬件映射由工程配置决定。
- 触控功能通过 uGUI 指针事件工作。键位捕获和设置覆盖层仍以物理 `KeyCode` 为单位。真机触控和目标平台手柄布局需单独验收。
- 新后端采用 Input System 对设备轴的处理，可能与旧 Input Manager 死区不同。`SettingsInputProfile.GamepadDeadzone` 暴露玩家偏好，需由玩法消费，不会直接修改设备处理器。
- [内置设置面板](../../UI/UIMgr/SettingsPanel.cs)由 [SettingsPresenter](../../UI/UIMgr/SettingsPresenter.cs) 捕获按键并调用 `TryRebind`，成功后把覆盖层写入 `input.bindings`。轴绑定不可改键，冲突和保留键会被拒绝。
- 内置设置面板会自动补挂 `UIFocusInputBinder`。其他面板可按需挂载或自行派发输入。旧配置缺少 `NavigateVertical` 和 `NavigateHorizontal` 时需补齐 UI 上下文绑定。
- 多面板同时启用 binder 会争抢焦点，应只让当前活动面板启用。

## 10. 扩展指南

| 需求 | 改动位置 |
| --- | --- |
| 新增一个默认动作/键位 | `Contracts/Input/InputBinding.Defaults()` + 业务查询；必要时更新 `UPGameRootConfig` 默认 JSON |
| 新增上下文常量 | `Contracts/Input/InputContexts.cs`（暂停屏蔽仍只识别 `Gameplay`） |
| 新增后端可读键/轴 | `InputSystemBackend.ToKey/SupportsKey/Axis`（补测试） |
| 增加新后端（如 InputAction） | 新增 `IInputBackend` 实现 + `InputBackendFactory` 分支；保留 `InputService` 不变 |
| 设置系统改键 | `IInputService.TryRebind` 校验后，向设置服务提交 `input.bindings` |
| UI 焦点/返回键 | 宿主组件监听 `IInputService` → `UIFocusNavigator.Navigate/Submit/Cancel` |

## 11. 相关文档

- [系统设置和改键](../Settings/README.md)
- [`RELEASE-NOTES-0.8.2.md`](../../../Documentation~/RELEASE-NOTES-0.8.2.md)
- [`Runtime/Core/Services/README.md`](../Services/README.md)（暂停/时钟/计时）
- [`Runtime/Contracts/Input/README.md`](../../Contracts/Input/README.md)（契约入口）
