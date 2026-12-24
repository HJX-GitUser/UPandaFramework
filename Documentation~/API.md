# 公开 API 基线

[PublicAPI.txt](PublicAPI.txt) 记录完整安装在 Unity Editor 中编译出的运行时签名，供候选版本期间核对兼容性。基线覆盖核心、玩法、任务、评分、回放、Cinemachine 适配及 Visuals 共 15 个运行时程序集。示例、测试和专属 Editor 程序集不在范围内。

## 当前工作树相对 1.0.0-rc.1

完整安装共 3,312 条签名。以下改动已同步到 [PublicAPI.txt](PublicAPI.txt)。

| 接口 | 当前用法 |
| --- | --- |
| `IUIService.BeginOpen(Type, object)`、`UIManager.BeginOpen` | 在加载期间取得句柄，用 `CloseAsync()` 取消该代请求。需要等待加载完成时可继续使用 `OpenAsync`。 |
| `UIManager` | 移除 `panelDic` 和 `SetResourcesLoader`。查询用 `OpenPanelsByPath`，注入用 `Configure`。 |
| `ISceneBackend.UnloadAsync`、`UnitySceneBackend.UnloadAsync` | 新增 `Action accepted`，在后端成功提交卸载后立即通知一次。拒绝时保留原场景作用域。业务层仍调用 `ISceneService.UnloadAsync`。 |
| `AssetReferenceValidation.ValidateBundledFiles` | 校验已解码清单中随包文件是否存在、非空，已声明大小的文件还需长度一致。 |
| `HotUpdateStorage.PrepareAsync` | 新增可选的 `streamingAssetsPath`，传入本地文件系统根目录时，准备更新前核对随包依赖。 |

## 1.0.0-rc.1 与 0.9.9 的差异

完整安装使用相同输入配置和依赖编译后共 3,311 条签名。0.9.9 的 3,305 条均保留。新增成员如下。

| 类型 | 新增成员 |
| --- | --- |
| `DisplayResolutionResolver` | `GetRefreshRateHz` |
| `LogListenerManager` | `logsPerFrame`、`maximumQueuedLogs`、`PendingCount`、`DroppedCount` |
| `UIManager` | `CopyOpenPanelsTo` |

## 校验

在独立宿主中完整安装待检版本，选择 Both 输入并安装包清单所列的 Cinemachine 2.x。等待 Unity 重新编译并通过测试。确认没有遗留旧 DLL 后，在框架仓库根目录用 PowerShell 7 运行以下命令。将示例路径换成实际路径。

```powershell
pwsh -NoProfile -File ./Tools/ci/check-public-api.ps1 `
    -Assemblies 'D:/UnityHost/Library/ScriptAssemblies' `
    -CecilPath 'D:/Unity/2022.3.53f1c1/Editor/Data/Managed/Unity.Cecil.dll'
```

[校验脚本](../Tools/ci/check-public-api.ps1) 用 Unity 随附的 Cecil [读取程序集元数据](../Tools/ci/PublicApi.cs.txt)。需指定可信的 Unity 安装目录。切换编辑器版本时使用独立的 PowerShell 进程。脚本不启动 Unity，也不负责检查 DLL 对应的源码版本。

| 参数 | 适用场景 |
| --- | --- |
| 默认 | 完整运行时模块，启用新输入或 Both，包含 Cinemachine。 |
| `-LegacyInputOnly` | 纯旧输入宿主。只排除受 `ENABLE_INPUT_SYSTEM` 控制的 `InputSystemBackend` 与 `InputKeyMapping` 两种类型。 |
| `-WithoutCinemachine` | 未安装 Cinemachine 的源码宿主。只排除 `UPandaGF.Cinemachine` 程序集。 |
| `-Baseline <文件>` | 使用指定文件，例如比较上一个候选版本的基线。 |
| `-WriteBaseline` | 显式生成或覆盖基线。只允许完整组合，可配合 `-Baseline` 先生成临时文件。 |

前两个兼容开关可组合使用。若开关与实际程序集不符、运行时 DLL 缺失或签名有差异，脚本以非零退出码结束。出现差异时，`-` 表示基线中原有的签名，`+` 表示本次编译的签名。兼容性检查也会报告新增重载，便于审查调用歧义。仅安装核心或部分扩展的工程请使用[分包验证](MODULES.md)，不能用于刷新完整基线。

## 评审与更新

- 每行按程序集、类型全名、声明记录一条签名。包括公开、受保护及外部子类可见的嵌套类型，基类、接口、泛型约束、字段、常量、枚举值、构造函数、方法、属性访问器和事件。保留参数名、可选值和常用编译特性，如 `Conditional` 与 `Obsolete`。类型使用 Cecil 元数据写法，`&` 代表按引用传递。
- 变更接口时核对当前项目的调用方及重载选择，更新受影响的用例与说明。先审查差异，再用完整组合生成基线并复查 Git 差异。
- 该检查不判断行为、性能、Unity 序列化、资产 GUID 或第三方依赖的二进制兼容性。特定平台宏、裁剪及 IL2CPP 行为由目标平台构建和运行验证覆盖。发布前仍需检查[启动与关闭](../Runtime/Composition/GameRoot/README.md)、[UI 迁移](MIGRATION-UI.md)和宿主场景中的已有引用。
