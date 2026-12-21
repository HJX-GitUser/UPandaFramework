# 示例（可选导入）

这些教学示例放在 `Samples~` 目录，**不会随包自动导入**。在 Unity 的 `Package Manager → UPandaFramework → Samples` 中按需点击 **Import**，示例会复制到 `Assets/Samples/UPandaFramework/<版本>/`。

| 示例 | 内容 | 主要涉及模块（完整引用见各目录 asmdef） |
|---|---|---|
| `Startup` | `GameLaunchExample`：UPGameRoot 启动、`GFLoadedEvent`、首场景跳转 | Runtime / UI |
| `Pooling` | `TestPoolMgr`：对象池取用/回收，附带一键生成示例场景的编辑器工具 | Assets |
| `Coroutines` | `HowUseMonoMgr`：PublicMono 协程与线程调度 | Core |
| `StateMachine` | Idle/Move/Walk/Run/Attack 状态机示例 | Gameplay |
| `Tasks` | 交互任务评分演示场景生成器 + `TaskTriggerExample` | Gameplay.Tasks / Gameplay.InteractiveScoring |
| `Settings` | 系统设置示例：打开 `SettingsPanel`、消费 UI 缩放/亮度/灵敏度、推荐配置与恢复默认；附场景生成器 | Contracts / UI，编辑器工具另引用 Runtime 等程序集 |

`UPandaGF → 创建UPGameRoot` 仅创建启动根。导入 Startup 后手动添加 `GameLaunchExample`，把 `firstScene` 指向实际的首场景。脚本在 `Awake` 订阅 `GFLoadedEvent` 与 `GFLoadedFailedEvent`，可通过 `onAssemblyLoaded` 接收程序集加载完成通知。

源码安装时将对应示例目录连同 .meta 和 asmdef 复制到宿主 Assets 下的独立目录。不要与 Package Manager 的导入副本重复安装。

每个示例目录自带 asmdef（`UPandaGF.Samples.*`），导入多个示例不会互相覆盖。示例编辑器工具（`Pooling/Editor`、`Tasks/Editor`、`Settings/Editor`）生成的内容写到工程内 `Assets/UPandaFrameworkDemos/`，不会写进只读的包目录。

## 模块内演示脚本

`Runtime/Game/TaskSystem/Demo`、`Runtime/Game/InteractiveTaskScoringSystem/Example`、`Runtime/Game/Study`、`Runtime/Save/StorageDataMgr/*/Test` 这些随模块分发的演示脚本已改为独立程序集（`UPandaGF.Samples.TaskSystemDemo` 等，`autoReferenced = false`）：它们随包编译，不依赖可选示例。`autoReferenced = false` 控制预定义程序集的引用，不能保证 Player 排除场景或代码实际引用的组件。只有标记为 Editor 平台的工具程序集限定在编辑器。

迁移说明见 [0.7 迁移指南](../Documentation~/RELEASE-NOTES-0.7.0.md)。
