# UPandaFramework CI

本目录提供与平台无关的 Unity 批处理脚本，GitHub Actions 工作流在仓库根目录 `.github/workflows/ci.yml`。Actions 通过 GameCI 运行测试和构建，本地脚本直接调用 Unity。两者使用相同的 NUnit 报告判定规则和构建产物检查。

## 前置条件

| 项 | 说明 |
| --- | --- |
| Unity | 设置 `UNITY_PATH` 指向 `Unity.exe`（Windows）或 `Unity`（Linux/macOS）。CI 用 GameCI 镜像，无需手动安装。 |
| 宿主工程 | 测试与构建必须在一个真实 Unity 工程里跑：本仓库是 UPM 包，不包含 `ProjectSettings`、测试场景和测试资源。宿主与框架分别检出到同级目录，使用未安装框架的独立验证工程。 |
| License | CI 需要 `UNITY_LICENSE` secret（或 `UNITY_EMAIL` / `UNITY_PASSWORD` / `UNITY_SERIAL`）。本地已登录的编辑器不需要。 |
| AB 产物 | 构建 Player 前，宿主工程的 `StreamingAssets/<LoadAssetPath>` 必须有 AB 与 `.manifest`；`method=Editor` 的工程不要求。 |

PlayMode 回归依赖宿主工程里的测试场景/资源（`LifecycleFixtures`、`CoordinationFixtures` 等会读取 `Assets/Scenes` 与预构建 AB），因此不能在一个空工程里直接跑全量 PlayMode。

## 验证独立分包

在框架 Git 仓库根目录运行 `python3 -B Tools/ci/test_export_upm.py`。该命令在临时目录中实际导出核心和五个扩展，检查依赖、编辑器程序集、常用 Unity 文本资产引用、GUID、许可文件和目标目录边界。CI 在包元数据作业中运行这组测试。生成可保留的本地目录时请按[分包说明](../../Documentation~/MODULES.md)操作。完整安装的 Unity 测试仍使用下述两种模式。

## 验证两种安装方式

将仓库和宿主分别检出到 `framework` 与 `host-project`。两种模式各使用一份干净的宿主，避免同一 GUID 被重复导入。以下命令从这两个目录的共同上级执行。

```bash
# 源码模式。镜像目录内的旧文件可能被移除，请使用专门的验证副本。
bash framework/Tools/ci/sync-package.sh host-project framework

# UPM 模式。在另一份宿主中运行，使用当前工作树，无需先发布。
python3 framework/Tools/ci/configure_upm.py host-project framework
```

UPM 模式把相对 `Packages/manifest.json` 的 `file:../../framework` 加入 dependencies，并将 `com.upanda.framework` 加入 testables。保留其他包配置。两种模式都拒绝目录嵌套。UPM 模式不再向 run-tests 传入 `-PackagePath`，Bash 调用前取消 `PACKAGE_PATH` 环境变量。Git URL 安装还应另查 `Packages/packages-lock.json` 的来源与提交哈希。

## 脚本

| 脚本 | 用途 |
| --- | --- |
| `sync-package.ps1` / `.sh` | 把本包镜像到宿主工程 `Assets/upanda-framework`（排除 Git 元数据和包根缓存，保留嵌套的资源目录）。 |
| `invoke-unity.ps1` | 只管理本次启动的进程。完整报告写入后最多等待 60 秒退出，总超时仍生效。保留 Unity 项目锁。 |
| `run-tests.ps1` / `.sh` | 运行 EditMode 或 PlayMode 并检查进程退出码、结果 XML。`-MinTotal`/`MIN_TOTAL` 可设实际通过数下限。 |
| `check-test-results.ps1` / `.sh` | 按 NUnit XML 判定每份报告，汇总通过数后检查基线。 |
| `validate-ui-panels.ps1` / `.sh` | 调 `UPandaGF.GFEditor.UIPanelValidator.ValidateForCI` 校验 UI 面板配置；失败返回非 0。 |
| `build-player.ps1` / `.sh` | 调 `FrameworkBuildPipeline.BuildFromCommandLine`，按目标校验产物是否存在。 |

本地 Bash 测试默认总时限为 1800 秒，可设置 `UNITY_TIMEOUT_SECONDS`。完整 NUnit XML 写入后另有最多 60 秒退出时间，可用 `UNITY_EXIT_SECONDS` 缩短至 1–60 秒，始终受总时限约束。超时返回 124。`running` 表示仍在等待完整报告，`after-report` 表示报告已完成但进程没有及时退出。

Windows 的 `run-tests.ps1` 支持 `-Graphics`，使用 Direct3D 11 复核无图形运行的问题。`invoke-unity.ps1` 在超时时尝试把阶段、进程 CPU 时间、内存与线程状态写到 `<日志路径>.timeout.json`。复跑使用新的输出路径，保留第一次失败的报告。Actions 使用 GameCI，执行时间由工作流控制。

PowerShell 脚本执行策略受限时，用 `powershell -ExecutionPolicy Bypass -File ...` 运行。

带 `-PackagePath` 时，`run-tests.ps1` / `build-player.ps1` 会在同步后先做一次 `-quit` 预热编译（`-SkipWarmup` 可关闭），避免 Unity 增量导入时序导致首轮编译漏文件。`invoke-unity.ps1` 会为含空格的工程/结果路径加引号，因此 `Framework Validation` 这类带空格的工程也可以直接批处理。

## NUnit 结果判定

每份报告的 `result` 必须是 `Passed`，`passed` 至少为 1，`failed` 与 `inconclusive` 都须为 0。计数必须完整且总数相符。目录中任何一份空报告、全跳过报告或无效 XML 都会导致失败。允许部分跳过，`-MinTotal` 和 `--min` 比较所有报告的通过数之和。例如，基线为 414 时，413 通过加 1 跳过会失败，414 通过加 1 跳过可通过。即便报告通过，异常退出或超时也会导致脚本失败。

Bash 版需要 Python 3.7+，默认使用 `python3`，可用环境变量 `PYTHON` 指定解释器。PowerShell 版使用 .NET XML 解析器。安装 Bash、PowerShell 和 Python 后，在仓库根目录执行 `python3 Tools/ci/test_check_results.py` 可对两套检查器运行相同样本。

本地 `run-tests.ps1` 和 `run-tests.sh` 没有传入 `-assemblyNames`，默认下限为 0，仍要求每份报告至少有一项通过。宿主自带测试也会计数。复核框架基线时，应与 Actions 一样在 Unity 测试命令中按程序集筛选，EditMode 用 `UPandaGF.Tests.EditMode`，PlayMode 用 `UPandaGF.Tests`，再分别校验通过数。

## 本地用法（Windows）

```powershell
$unity = 'D:\Unity\2021.3.45f2c1\Editor\Unity.exe'

# EditMode
powershell -ExecutionPolicy Bypass -File Tools/ci/run-tests.ps1 `
    -UnityPath $unity -ProjectPath D:\work\MyGame -PackagePath . -TestPlatform EditMode

# PlayMode
powershell -ExecutionPolicy Bypass -File Tools/ci/run-tests.ps1 `
    -UnityPath $unity -ProjectPath D:\work\MyGame -PackagePath . -TestPlatform PlayMode

# Windows Player
powershell -ExecutionPolicy Bypass -File Tools/ci/build-player.ps1 `
    -UnityPath $unity -ProjectPath D:\work\MyGame -PackagePath . `
    -Target StandaloneWindows64 -OutputPath Build

# UI 面板配置校验（不跑完整测试）
powershell -ExecutionPolicy Bypass -File Tools/ci/validate-ui-panels.ps1 `
    -UnityPath $unity -ProjectPath D:\work\MyGame -PackagePath .
```

Linux/macOS：

```bash
export UNITY_PATH=/opt/unity/Editor/Unity
export PACKAGE_PATH="$PWD"
bash Tools/ci/run-tests.sh EditMode /path/to/MyGame test-results/EditMode.xml test-results/EditMode.log
bash Tools/ci/run-tests.sh PlayMode /path/to/MyGame test-results/PlayMode.xml test-results/PlayMode.log
bash Tools/ci/build-player.sh Android /path/to/MyGame Build build-android.log
```

## 检查构建产物

同步脚本只在包根目录排除 `Library`、`Temp`、`Logs`、`obj`。内层同名目录可能包含实际 Unity 资产，包括体积云组件和材质，不能统一过滤。

本地构建会在 Unity 正常退出后检查输出。Actions 在归档前执行同样的 Bash 检查。也可以跳过 Unity，单独检查已生成的输出目录。

```powershell
pwsh -File Tools/ci/build-player.ps1 -CheckOnly -ProjectPath D:/work/MyGame -Target StandaloneWindows64 -OutputPath Build/Windows
```

```bash
bash Tools/ci/build-player.sh --check-only WebGL /path/to/MyGame Build/WebGL
```

| 平台 | 非空文件 |
| --- | --- |
| Windows x64 | `UPandaGF.exe`、`UnityPlayer.dll` 及 `UPandaGF_Data` 中的 `globalgamemanagers` 或 `data.unity3d` |
| Android | `UPandaGF.apk` |
| WebGL | `index.html` 和 Build 下的 loader、framework、data、wasm，支持 br、gz、unityweb 后缀 |

此检查面向框架默认命名的标准包。请使用独立输出目录，避免旧文件干扰。文件检查无法判断资源内容、签名、设备兼容性或运行时启动结果。

## 退出码

| 码 | 含义 |
| --- | --- |
| `0` | 成功 |
| `1` | 测试存在失败 / 构建失败 / 产物缺失 |
| `2` | 参数、Unity 路径或工程路径无效 |
| `124` | 超时（脚本已强制结束 Unity 进程） |

## GitHub Actions

`.github/workflows/ci.yml` 需要配置：

- 仓库变量 `UNITY_PROJECT_REPOSITORY`：宿主 Unity 工程仓库（`owner/repo`）。
- 私有宿主仓库需提供有读取权限的 `HOST_PROJECT_TOKEN`。Unity 授权见上方前置条件。
- 若 GameCI 默认镜像没有对应的中国版编辑器，请配置 `UNITY_IMAGE_2021_3`、`UNITY_IMAGE_2022_3` 指向匹配版本的镜像。

工作流行为：

1. 校验 `package.json` / `CHANGELOG.md` 元数据，并执行 `check_asmdef_settings.py`（Diagnostics 必须自动引用，Samples/测试不得自动引用。另检查非示例运行时程序集对玩法、示例和相机适配器的反向依赖，Cinemachine 由适配器引用）；
2. 对 Unity `2021.3.45f2c1` 与 `2022.3.53f1c1` 分别执行源码和本地 UPM 模式的 EditMode、PlayMode 测试。UPM 的 EditMode 作业一并编译示例。只统计指定的框架程序集，EditMode 至少 186 项通过，PlayMode 至少 461 项通过。EditMode 中的 `PackagePanelsPassValidation` 同时检查 UI 面板配置。
3. 使用源码模式对每个平台（Windows / Android / WebGL）构建 Player 并归档 `Build/`，2022.3 额外构建一次 Windows；
4. 测试 XML 与构建日志作为 artifact 上传；
5. 测试结果由 `check-test-results` 判定，全跳过或不确定结果也失败。

> 未配置宿主仓库时，`test` 作业会在检出前提示配置 `UNITY_PROJECT_REPOSITORY` 并失败，依赖测试成功的 `build` 作业会跳过；`package` 元数据校验仍可独立通过。

## 中国版 Unity 镜像

GameCI 官方镜像只覆盖国际版 Unity；中国版（`2021.3.45f2c1`、`2022.3.53f1c1` 这类带 `c1` 的版本）需要自建镜像并在工作流里指定：

1. 用 Unity Hub 安装对应中国版编辑器与目标平台模块（Windows/Android/WebGL），为当前 `ubuntu-latest` 运行器制作 Linux 容器镜像（可参考 GameCI 的 `unityci/editor` 构建脚本）。
2. 推送到可被 Actions 拉取的仓库（GHCR / 私有 registry，私有需配置 `docker login` 步骤）。
3. 在仓库 **Variables** 中设置：
   - `UNITY_IMAGE_2021_3`：例如 `ghcr.io/<owner>/unity-2021.3.45f2c1:latest`
   - `UNITY_IMAGE_2022_3`：例如 `ghcr.io/<owner>/unity-2022.3.53f1c1:latest`
4. 工作流会把变量作为 `customImage` 传给 `game-ci/unity-test-runner` 与 `unity-builder`；**变量留空时使用 GameCI 默认镜像**（国际版）。

> 镜像内需要包含对应平台的 PlaybackEngines（Android 还需 SDK/NDK/OpenJDK），否则 `build` 作业会在构建阶段失败。
