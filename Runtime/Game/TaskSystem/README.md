# 通用任务系统

`TaskSystem` 用于主线、支线和可重复任务。任务定义、玩家进度、奖励接收和界面分别维护。代码位于 `UPandaGF.Gameplay.Tasks`，命名空间为 `UPandaGF.Gameplay.Tasks`。任务日志和 HUD 使用 UGUI，任务推进本身可脱离 UI 使用。 [任务定义](Core/QuestDefinition.cs) [任务管理器](Manager/QuestManager.cs)

## 在场景里接入

1. 从 Assets 的创建菜单选 `UPandaGF → 任务系统 → 任务定义 QuestDefinition`，将定义放到任意 `Resources/Quests` 目录。设置唯一且稳定的 `questId`，填目标类型、目标 ID、数量和奖励。前置任务填其他任务的 ID。
2. 把 `QuestManager` 组件放到场景里（一键搭建会自动放）。它不再自动创建，也不再有静态 `Instance`；根节点会在场景加载后通过 `IGameServicesConsumer` 注入日志与存档服务。`autoLoadSaveOnAwake` 在注入完成后读取默认槽位。
3. 在击杀、收集、触发区或对话结束的位置上报事件。确保事件在任务被接受后发出，目标 ID 和任务配置一致。没有开启自动接受时，主动调用 `AcceptQuest`。
4. 目标满足后任务变为 `Completed`。调用 `TurnInQuest` 发奖并解锁后继任务。可重复任务提交后立即回到可接受状态。演示的重复规则没有按日期刷新。

```csharp
using UPandaGF.Gameplay.Tasks;

// 场景里的 QuestManager 通过 Inspector 引用传给业务脚本；不再使用静态单例。
public QuestManager quests;

if (quests != null && quests.AcceptQuest("Quest_KillWolves"))
{
    // 在击杀实际发生时调用。第二个参数可以大于 1。
    GameplayEventBus.RaiseEnemyKilled("wolf", 1);
}
```

其余事件入口为 `RaiseItemCollected(string itemId, int amount = 1)`、`RaiseLocationReached(string locationId)` 和 `RaiseNpcTalked(string npcId)`。管理器启用时订阅，禁用时解除。已有自己的总线时也可以直接调用 `Report(ObjectiveType type, string targetId, int amount = 1)`。 [事件入口](Events/GameplayEventBus.cs) [目标与状态类型](Core/QuestTypes.cs)

## UI、奖励和存档

| 场景 | 入口 |
| --- | --- |
| 查询与追踪 | `GetQuest`、`GetQuestsByStatus`、`GetTrackedQuests`、`TrackQuest` |
| UI 与通知 | `QuestLogPanel` 默认用 J 开关，`QuestHudTracker` 默认显示追踪中的任务。两者需要 Inspector 指向同一个 `QuestManager`（一键搭建会自动绑定） |
| 发奖 | 显式设置 `QuestManager.RewardReceiver`。0.9.6 起，有奖励却没有接收端时，`TurnInQuest` 返回 `false`，任务保留在 `Completed`。无奖励任务可直接提交 |
| 业务存档 | `SaveToJson(bool pretty = true)`、`LoadFromJson(string json)`，可把 JSON 交给业务存储 |
| 槽位存档 | `SaveToSlot(string slot = null)`、`LoadFromSlot(...)`、`HasSave(...)`、`DeleteSave(...)`，走注入的 `ISaveService`，默认槽位 `quests` |

存档按任务 ID 恢复现有定义的进度，加载时先重置当前进度。应为需要跨版本保留的任务和目标维护稳定的 ID。槽位存档使用框架的版本化存档服务（`.save` 文件），旧的 `quests.json` 不会自动迁移。运行中调用 `Initialize(forceReload: true)` 或替换已有定义会重建对应实例，未保存的发奖进度也会丢失。 [任务日志](UI/QuestLogPanel.cs) [任务 HUD](UI/QuestHudTracker.cs) [存档模型](Core/QuestSaveData.cs)

### 奖励失败后重试

- 提交和重试使用 `TurnInQuest`。同一轮发奖期间再次提交同一任务会返回 `false`。接收端抛出的异常仍传给调用方，任务保留在 `Completed`，成功后才累计提交次数。独立调用 `GrantRewards` 会直接发放全额奖励，不记录提交进度。
- 使用 [IRewardReceiver](Rewards/IRewardReceiver.cs) 时，管理器依次发放经验、金币和各项物品，跳过已正常返回的步骤。例如发第二件物品前背包已满，下次只尝试第二件及后续物品。若接收端在到账后才抛错，管理器无法推断本步是否成功。演示钱包会记录通知监听器的异常，已入账的数值仍视为发放成功。
- 需要应对到账后应答丢失时，实现可选的 `IQuestRewardReceiver`。管理器整单调用 `GrantQuestReward(questId, completionNumber, reward)`，传入奖励副本。重试沿用原轮次，从第 1 轮开始计数。由接收端按玩家、存档身份、任务 ID 和轮次，将收据与入账操作一起持久化。重复订单核实已入账后直接返回。重开存档时应使用新的存档身份。
- 任务存档 v2 会保存尚未提交成功的发奖进度，兼容读取 v1。请在捕获异常后显式保存进度，并与玩家钱包保持一致。未保存的进度无法跨进程恢复。重试时若奖励配置、物品顺序或接收方式发生变化，管理器会暂停提交，恢复原配置或核对迁移后再试。升级前请备份旧档，旧版槽位读取器不认识 v2 新字段。

[提交、读档重试和重复任务回归](../../../Tests/PlayMode/QuestTurnInTests.cs)

## 演示与核对

[任务安装器](Demo/Editor/QuestDemoInstaller.cs)随模块提供，和可选的 `Samples~/Tasks` 评分演示分开。选择 `UPandaGF → Runtime → 任务系统 → 一键搭建（任务资产 + UI + 演示场景）`，在当前场景添加演示 UI 和物体。先完成并提交击杀任务，再观察采药任务自动接受、村口任务解锁、每日巡逻重复提交和存档恢复。

### 模板与升级

- [四份模板](Resources/Quests/)已经绑定 `QuestDefinition`。安装器通过自身脚本 GUID 定位，重复运行保留已有配置。源码安装仅补建缺失文件。UPM 安装直接使用包内资源，包内缺失或损坏时应检查安装。
- 默认加载器会读取所有 `Resources/Quests`。演示使用 `Quest_KillWolves`、`Quest_CollectHerbs`、`Quest_ReachGate` 和 `Quest_DailyPatrol`。旧版安装器可能在 `Assets/upanda-framework/Runtime/Game/TaskSystem/Resources/Quests` 留下第二份定义。出现冲突时安装器中止，请先备份并核对两份配置、引用和存档 ID，避免直接删除业务任务。
- 只加载业务任务时，可在 Inspector 关闭 `initializeOnAwake`，在首次初始化前给 `QuestManager.DefinitionLoader` 赋值并主动调用 `Initialize()`。沿用旧存档时保持业务任务和目标 ID 稳定。
