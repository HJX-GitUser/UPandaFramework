# 交互任务评分系统

该模块用场景实体组织实训流程，支持按顺序或按完成数量推进操作、难度评分、引导、跳过和动作日志。程序集和命名空间均为 `UPandaGF.Gameplay.InteractiveScoring`。步骤配置保存在 `TaskConfig`，`TaskProgress` 与 `TaskStepRuntime` 保存本轮运行状态。宿主借助框架 EventCenter 广播提示。 [任务配置](Data/TaskConfig.cs) [宿主与运行状态](Task/TaskDataManager.cs) [核心逻辑](Core/)

## 运行演示

先从 Package Manager 导入 [Tasks 示例](../../../Samples~/README.md)，或把 `Samples~/Tasks` 整个目录复制到宿主 Assets。再在 Unity 菜单中选择 `UPandaGF → Runtime → 交互任务评分系统 → 创建演示场景`。生成器在 `Assets/UPandaFrameworkDemos/InteractiveScoring` 下保存配置、实体预制体和场景。Play 后先点 A 再点 B，再以任意顺序点 C、D。G 引导，K 跳过当前步骤，S 保存动作日志。在同一菜单下可打开任务流程校验器、运行逻辑自检和回放复盘查看器。 [演示生成](../../../Samples~/Tasks/Editor/InteractiveTaskDemoBuilder.cs) [演示 HUD](Example/DemoTaskHud.cs) [Editor 工具](../../../Editor/CustomInspector/InteractiveTaskScoringSystem/)

## 搭建业务流程

1. 每条流程创建一个 `TaskDataManager`，为它绑定 `TaskConfig`，填写步骤 ID、基础分等参数。宿主自动查找自己层级里的 `TaskStepBase`，跳过嵌套的其他宿主。每个宿主的节点数需与其配置步骤数一致。
2. 每个步骤下放一个顶层 `SeriesOperationGroup` 或 `ParallelOperationGroup`。串行按当前节点推进；平行组的 `completeCount` 为 0 或更小时需全部完成。组内可放叶操作或嵌套组。
3. 给叶操作配置 `OperatingStepID`，在对应实体的 `StepIDGroup` 中填同一 ID。编辑器的 Reset 可按父 ID 与同级序号生成操作 ID，重排层级后用校验器检查。交互对象必须把鼠标、射线或业务输入转给 `TaskEntityBase`，例如挂带 Collider 的对象并用 `TaskTriggerExample`。
4. 实体实现 `EnableInteractive`、`DisableInteractive`、`EnableGuide` 与 `Execute(UnityAction callback)` 等抽象方法。在动作真正结束时调用完成回调，否则操作会停留在执行阶段。需要额外判定时实现 `EntityOperationCheck`。
5. 在任务流程校验器中检查空组、重复 ID、缺失实体、数量或顺序错误。修改后重新进入 Play 复核推进与评分。

[实体接口](TaskInteractive/TaskEntityBase.cs) [串行操作组](Operation/SeriesOperationGroup.cs) [平行操作组](Operation/ParallelOperationGroup.cs) [鼠标触发示例](../../../Samples~/Tasks/TaskTriggerExample.cs)

## 评分与对外入口

- 默认评分下，0 次错误得基础分，1 次得一半，2 次及以上得 0。步骤完成后累加总分，跳过步骤不计分。可通过 `TaskDataManager.scorePolicy` 换成 `DifficultyScorePolicy` 或自定义 `IScorePolicy`。支持的扩展策略可按超时扣分。
- `OperationInstructions()` 引导当前步骤，`SkipTask()` 跳过当前步骤，`RestartTask()` 重建本轮运行状态。实体自己的表现状态由对应组件重置。
- `OnStepStarted`、`OnStepCompleted`、`OnTaskCompleted` 提供进度通知。读取 `currentStepIndex`、`totalScore` 或 `GetRuntime(int index)` 查看状态。
- `SaveReplayLog(string fileName = null)` 将动作时间线保存为 JSON，`TaskDataManager.LoadReplayLog(string path)` 从返回的完整路径读回。回放查看器用于复盘或导出，场景物体动作重演需另接 [ReplaySystem](../ReplaySystem/README.md)。

[默认评分策略](Core/ScorePolicy.cs) [难度策略](Core/DifficultyScorePolicy.cs) [动作日志](Core/ReplayLog.cs)

## 多宿主和旧场景

- 0.9.6 起，实体优先使用 Inspector 指定的 `Host`，其次使用最近的父级宿主。旧场景里独立放置的实体也可以绑定到同场景唯一的宿主。多个宿主共用场景时，请把实体放进所属层级或显式绑定。运行时生成实体可在激活前填好 `StepIDGroup`，调用 `BindHost(manager)`。自定义生命周期方法请调用基类的 `Awake` 和 `OnDestroy`。
- 操作 ID 在同一宿主内唯一。不同宿主可使用相同 ID。用 `TaskEntityManager.Instance.FindEntity(manager, id)` 查找本流程实体。销毁宿主时只释放自己的实体表。手动清理时使用 `Clear(manager)`，旧的无参 `Clear()` 会清空全部宿主。
- `TaskDataManager.Instance` 和不带宿主的 `FindEntity(id)` 供单宿主场景使用。多个宿主并存时 `Instance` 返回 `null`，示例 HUD 暂停全局 G、K、S 快捷键。使用 `TaskTipsInfoEvent.Host` 区分提示来源。查看当前会话日志时，可先在层级面板选中要查看的宿主。

## 日志存储

动作日志写到 `Application.persistentDataPath/ScoringLogs`。默认使用带时间和随机标识的文件名，指定文件名时只接受单个合法名称，例如 `lesson.json`。同名文件会尝试替换，失败时返回 `null`。复盘查看器同时列出新目录的 JSON 文件和旧 `StreamingAssets` 目录中名称含 `replay` 的 JSON 日志，旧文件不会自动迁移。

WebGL 请在 Unity 主线程调用 `await manager.SaveReplayLogAsync()`，等待浏览器完成持久化后再提示成功。同步方法只确认文件系统写入。异步方法也在主线程执行 JSON 序列化和文件写入。保存失败或浏览器未能完成写回时，异步方法返回 `null`。

[实体注册表](TaskInteractive/TaskEntityManager.cs) [日志保存实现](Task/TaskDataManager.cs) [运行逻辑自检](../../../Editor/CustomInspector/InteractiveTaskScoringSystem/InteractiveTaskSelfCheck.cs) [宿主和日志回归](../../../Tests/PlayMode/ScoringHostTests.cs)
