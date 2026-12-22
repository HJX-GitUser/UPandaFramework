# 输入契约（Contracts/Input）

本目录是输入系统的**契约层**（`UPandaGF.Contracts` 程序集），实现位于
[`Runtime/Core/Input`](../../Core/Input/README.md)。

| 文件 | 内容 |
| --- | --- |
| `IInputService.cs` | 对外输入服务：查询、`Bind/Unbind/GetBindings`、`PushContext`、`TryRebind/TryCaptureKey/ResetToDefaults/ExportOverrides/ApplyOverrides`、`BindingsChanged` |
| [IVirtualInputService.cs](IVirtualInputService.cs) | 可选的触控输入契约，按动作注册独立控件，重置或释放时取消按压 |
| `InputBinding.cs` | 绑定模型（action/context/axis/positive/negative）、`Clone()`、`Defaults()` |
| `InputContexts.cs` | 上下文常量 `Gameplay/UI/Rebind/Cutscene` |
| `InputRebindRules.cs` | 保留键（默认 F1–F12）与同上下文冲突检测 |
| `InputRebindResult.cs` | `TryRebind` 结果（Success/InvalidBinding/Conflict/ReservedKey） |
| `InputBindingOverlay.cs` | 玩家键位覆盖层 POCO（JSON 持久化、只保存相对默认表的变化） |

约定：

- 业务只依赖 `IInputService`，不要 `as InputService` 强转；
- `IGameServices.Input` 暴露本契约；
- 0.9.7 保留 `IInputService` 的既有签名。自定义服务可另行实现 `IVirtualInputService` 接入触屏控件，在 `IsAvailable` 为真时用 `CreateVirtualControl` 取得独立句柄。动作查询、上下文和暂停规则仍由服务执行。
- `Bind` 为拷贝语义，`GetBindings` 返回快照；
- 详细架构、后端能力矩阵与扩展方法见 [输入系统 README](../../Core/Input/README.md)。
