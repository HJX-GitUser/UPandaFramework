# UPandaGF 编辑器工具

`UPandaGF.Editor` 只在 Unity Editor 中编译。工具管理宿主项目的配置、资源和场景，也包含模块自检与示例生成入口。 [程序集](UPandaGF.Editor.asmdef)

## 运行总览与脚本模板

打开 `UPandaGF → 框架 → 运行总览`。编辑模式可校验启动配置、检查面板、查看事件订阅和日志诊断，也可打开面板脚本生成器。播放时约每 0.5 秒采集一次快照，勾选“冻结快照”后可用“立即刷新”逐次对比。

- 主工程显示启动耗时、模块详情、Resources 引用、AssetBundle 租约、场景作用域与登记数、计时器、面板栈和池命中情况。
- 独立 UI 场景显示面板、对象池和已激活的全局 `ResourcesLoader` 统计。面板入池时继续持有预制体，清池后等实例销毁再看引用数。直接调用 `UnityEngine.Resources.Load` 的缓存和自定义加载器不计入这里。查看总览不会创建单例或游戏根。
- 在 Project 中选中 `Assets` 下的业务目录，用 `UPandaGF → 框架 → 创建脚本 → 服务安装器` 或 `流程状态` 创建脚本，用合法的 C# 类名命名。使用自定义 asmdef 时检查 `UPandaGF.Runtime` 与 `UPandaGF.Contracts` 引用。
- 将服务安装器挂在 `UPGameRoot` 所在物体上，在 `Install` 中登记服务。流程状态在启动后通过 `services.Flow.Register(new MyState())` 注册，再由业务驱动切换。

## 框架、配置和发布

| 功能 | 入口与输出 |
| --- | --- |
| 项目初始化 | `UPandaGF → Tools → 创建常用目录文件夹` 创建约定目录。`UPandaGF → 创建UPGameRoot` 添加启动根。要使用启动示例，先导入 [Startup](../Samples~/README.md)，再手动添加 `GameLaunchExample`。清理丢失脚本的菜单处理当前选中的层级。 [FrameWorkInitEditor.cs](FrameWorkInitEditor.cs) |
| 启动配置 | `UPGameRoot` Inspector 配置加载方式、热更、AES 与调试。保存场景时，持久化工具取已打开场景中找到的根，写入 `Assets/StreamingAssets/Data/GameRootConfig.json`。多场景有多个根时，确认导出内容来自实际启动场景。 [Inspector](CustomInspector/UPGameRootEditor.cs) · [持久化](CustomInspector/UPGameRootConfigPersistence.cs) |
| Player 构建 | `UPandaGF → 构建` 提供 Windows x64、WebGL、Android 入口，也可从编辑器代码调用 `FrameworkBuildPipeline.Build(...)`。读取启用场景、对齐 JSON 并调用 Unity 构建。环境变量 `UPANDA_VERSION` 可设置版本。目标平台 AB 需要独立生成。 [构建入口](Build/FrameworkBuildPipeline.cs) · [配置校验](FrameworkConfigBuildValidator.cs) |
| AB 工具 | `UPandaGF → AB包工具 → AssetBundle Browser` 分组、构建、检查、生成清单与部署。 [使用说明](AssetBundleTools/README.md) |
| 编码规范 | `UPandaGF → 框架 → 校验编码规范` 检查部分直接输入、资源和对象查找调用。`FrameworkConventionValidator.Validate()` 返回命中数。检查基于文本规则，程序集可构建性仍需用 Unity 验证。 [规则](EditorConfig/FrameworkConventionValidator.cs) |
| 工具配置 | `UPandaGFConfig` 在宿主 `Assets/Editor/EditorConfig` 下读写工具 JSON。 [工具配置](EditorConfig/UPandaGFConfig.cs) |

## 内容和代码生成

| 工具 | 入口与边界 |
| --- | --- |
| Excel | `UPandaGF → Tools → Excel配置工具`。按约定的表头、类型和主键生成数据类、容器与二进制表，并写入 `StreamingAssets/Data/BinaryData/BinaryDataIndex.txt`；Android/WebGL 运行时靠该索引安装表。当前写入器的 `bool` 宽度与旧读取器不一致，含该字段的表需要验证生成物。 [ExcelTool.cs](Excel/ExcelTool.cs) · [数据读取](../Runtime/Save/StorageDataMgr/README.md) |
| UI | 从 `UPandaGF → UI → 面板脚本生成器` 或 `GameObject → UPandaGF → UI → 生成面板脚本` 生成脚本。业务写在 `面板名.cs`，保留首行标记。增删控件后选择相同目录、类名和命名空间，重新生成只更新 `面板名.Bindings.cs`。用 `校验面板配置` 检查根组件、资源路径与同名控件。 [UIAutoGenerator.cs](UIEditor/UIAutoGenerator.cs) |
| HybridCLR | `UPandaGF → Tools → HybridCLR DLL Copy Tool` 按规则复制 DLL，可生成 `.dll.bytes`。启用清空时会先确认，并拒绝源/目标互相包含或工程根/Assets 根；源目录没有匹配文件时不清空目标。该工具用于准备拷贝产物，程序集生成和 AOT 元数据由宿主的 HybridCLR 流程处理。 [DLLCopyConfigWindow.cs](HyBridCLREditor/DLLCopyConfigWindow.cs) |
| Cubemap | `UPandaGF → Tools → 立方体纹理生成工具` 按相机六面渲染输出 Cubemap。覆盖同路径时会删除旧资产再创建，已有 GUID 引用需要核对。 [CubemapTextureGenerator.cs](CubemapTextureGenerator.cs) |
| 路径与碰撞体 | 资源路径工具复制 Resources 路径、完整路径或 GUID。目录工具打开常用位置。碰撞体生成器从 Renderer 或 Mesh 拟合多个 Collider 类型，快速模式会替换现有碰撞体。 [EditorTools](EditorTools/) |

## 模块工具

- 在 `UPGameRoot` Inspector 的“日志与调试”中编辑控制台开关和日志输出，保存场景时写入根配置。日志诊断窗口只在播放时调整内存中的设置。日志菜单还提供编译宏、诊断、自检和 uGUI 面板生成。[日志输出设置](../Runtime/Diagnostics/README.md#配置日志输出) · [日志控制台](../Runtime/Composition/LogConsole/README.md)
- 事件系统有订阅调试窗口与自检。交互评分有流程校验器、Inspector、自检、日志复盘和演示生成。多宿主按实体的归属检查步骤 ID，复盘窗口同时查找持久化目录与旧日志。任务系统提供任务资产、UI 与 3D 演示安装器。 [事件工具](CustomInspector/EventCenterModule/) · [评分工具](CustomInspector/InteractiveTaskScoringSystem/) · [任务安装器](../Runtime/Game/TaskSystem/Demo/Editor/QuestDemoInstaller.cs) · [交互评分示例](../Samples~/Tasks/Editor/)
- 导入 [Pooling 示例](../Samples~/README.md)后才有对象池场景生成器。交互评分的演示生成器来自 Tasks 示例。对象池、回放、描边、载具可从 `UPandaGF → Runtime` 下对应菜单生成示例。可新建场景或向当前场景追加内容。描边模块的菜单在 `UPandaGF → Runtime → OutLine`，另有描边材质修复工具。 [示例索引](../Samples~/README.md)
- `EditorStu` 的控件备忘录和开发案例展示 IMGUI、SerializedObject、Undo、拖放、菜单和资产工作流。 [EditorStu](EditorStu/)
