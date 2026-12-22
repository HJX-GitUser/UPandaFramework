using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UPandaGF
{
    /// <summary>
    /// 框架初始化完成事件（<see cref="UPGameRoot.OnInited"/> 广播）。
    /// 订阅方应在自己的 Awake 里订阅，收到后再去取资源加载器 / 加载场景。
    /// </summary>
    public class GFLoadedEvent : EventArgBase
    {

    }

    /// <summary>
    /// 框架初始化失败事件（失败时 <see cref="GFLoadedEvent"/> 不会再来）。
    /// 带上失败原因，便于上层给出用户可见提示或做重试，而不是"卡在加载界面且没有日志"。
    /// </summary>
    public class GFLoadedFailedEvent : EventArgBase
    {
        /// <summary>失败原因（异常信息，含堆栈）</summary>
        public string message;

        public GFLoadedFailedEvent(string message)
        {
            this.message = message;
        }
    }

    [AddComponentMenu("UPandaGF/GameRoot")]
    // 让根节点比业务脚本更早 Awake：业务脚本通常在 Awake 里订阅 GFLoadedEvent，
    // 这里只保证"根节点先启动"，真正的完成时机由异步初始化决定（至少跨一帧）
    [DefaultExecutionOrder(-100)]
    public class UPGameRoot : EagerMonoSingletonBase<UPGameRoot>
    {
        #region Component
        private DebugerInit debugerInit;//帧率及控制台入口
        private Downloader downloader;//下载器
        private AssetsLoader sourcesLoadMgr;//资源加载组件
        private BinaryDataMgrInit binaryDataMgr;//数据管理
        private UIManager _UIManager;//UI

        public Downloader Downloader => downloader;
        #endregion

        #region Config
        /// <summary>
        /// 面板 / Json 配置（唯一真源）。
        /// <para>编辑器：始终以面板为准，启动时不读 Json；面板改动在保存场景（Ctrl+S）时自动写入 Json。</para>
        /// <para>Player：启动第一步读 StreamingAssets/Data/GameRootConfig.json，读到就以它为准，
        /// 读不到 / 解析失败才用打包时序列化进场景的值。</para>
        /// </summary>
        [SerializeField] private UPGameRootConfig config = new UPGameRootConfig();

        /// <summary>启动期冻结的配置（只读；运行期修改请重建根节点或走 SetConfig 之前的阶段）。</summary>
        private UPGameRootConfig runtimeConfig;
        private GameServices services;

        /// <summary>
        /// 当前配置的防御性副本。每次访问都会复制，适合诊断/低频读取；不要放在每帧路径里。
        /// <para>框架内部需要高频读取时使用 <see cref="ConfigRuntime"/>（同程序集 internal）。</para>
        /// </summary>
        public UPGameRootConfig Config => runtimeConfig != null ? UPGameRootConfigFile.Snapshot(runtimeConfig) : config;

        /// <summary>运行期配置本体（只读约定，不复制）；仅供框架内部高频读取。</summary>
        internal UPGameRootConfig ConfigRuntime => runtimeConfig != null ? runtimeConfig : config;

        public IGameServices Services => IsInited && State == StartupState.Ready ? services : throw new InvalidOperationException("请先等待框架就绪。");

        /// <summary>整体替换配置（读 Json / 工具回填用），并做空值兜底</summary>
        public void SetConfig(UPGameRootConfig newConfig)
        {
            if (runtimeConfig != null) throw new InvalidOperationException("启动配置已冻结；请重建根节点后修改。");
            config = newConfig ?? new UPGameRootConfig();
            EnsureConfigValid();
        }

        /// <summary>配置项兜底：Json 缺字段 / 手改 Json 漏项 / 旧数据升级时用</summary>
        private void EnsureConfigValid()
        {
            if (config == null) config = new UPGameRootConfig();
            if (config.hotUpdate == null) config.hotUpdate = new HotUpdateSettings();
            if (config.localization == null) config.localization = new LocalizationSettings();
            if (config.logConfig == null) config.logConfig = new LogConfig();
            if (config.AssetAESConfig == null)
                config.AssetAESConfig = new AssetBundleClassificationWindowConfig { enable = false };
            if (string.IsNullOrEmpty(config.LoadAssetPath))
                config.LoadAssetPath = "AssetBundles/StandaloneWindows64/";
        }

        public const string assetData = "assetData.assetref";
        public const string tempAssetData = "TempAssetData.assetref";
        #endregion

        public UPandaLogConsole logConsole;

        /// <summary>配置就绪前保持关闭，防止场景预挂的控制台在异步读取期间抢先响应错误。</summary>
        internal bool DebugConsoleAllowed { get; private set; }

        private void ApplyDebugConsolePolicy(bool allowed)
        {
            DebugConsoleAllowed = allowed;
            // 同时覆盖显式引用（可能在根节点外）和场景内所有归属本根的控制台。
            if (logConsole != null) logConsole.SetDebugAllowed(allowed);
            if (this == null) return;
            foreach (var console in GetComponentsInChildren<UPandaLogConsole>(true))
            {
                if (console == logConsole || console.GetComponentInParent<UPGameRoot>(true) != this) continue;
                console.SetDebugAllowed(allowed);
                if (logConsole == null) logConsole = console;
            }
            if (!allowed || logConsole != null) return;

            // URL/UPM 导入的场景可能没有预制控制台，保留纯文本回退。
            var consoleObject = new GameObject("LogConsole");
            consoleObject.transform.SetParent(debugerInit.transform, false);
            logConsole = consoleObject.AddComponent<UPandaLogConsole>();
            logConsole.Initialize();
            Debug.LogWarning("[UPandaLogConsole] 场景缺少日志控制台，已自动创建文本模式实例；如需图标，请在 UPGameRoot Inspector 重新同步。");
        }

        private ABSourcesRelated sourceRef = null;
        public ABSourcesRelated SourceRef { get => sourceRef; }

        #region 状态
        /// <summary>框架初始化是否已完成（等价于"GFLoadedEvent 是否已广播"）</summary>
        public bool IsInited { get; private set; }

        /// <summary>初始化是否失败（失败后 IsInited 始终为 false，并会广播 GFLoadedFailedEvent）</summary>
        public bool IsInitFailed { get; private set; }

        private bool destroyed;
        private StartupLifecycle lifecycle;
        private ContentUpdateService contentUpdate;
        public StartupState State => lifecycle?.State ?? StartupState.Created;
        public Exception InitializationError => lifecycle?.Error;
        internal StartupLifecycle Lifecycle => lifecycle;
        internal string CurrentStartupStep => lifecycle?.CurrentStep;
        internal GameServices RuntimeServices => services;
        internal AssetsLoader AssetLoader => sourcesLoadMgr;
        internal UIManager RootUIManager => _UIManager;

        /// <summary>UI 服务（根节点持有；未就绪前为 null）。场景组件优先实现 <see cref="IUIServiceConsumer"/> 拿注入。</summary>
        public IUIService UI => _UIManager;

        /// <summary>最近一次热更的文件阶段统计（下载等待时间另计）。</summary>
        public HotUpdateStatistics LastHotUpdateStatistics => contentUpdate?.LastHotUpdateStatistics;

        /// <summary>各启动步骤耗时；启动失败时也保留已执行步骤，便于定位慢在哪一步。</summary>
        public IReadOnlyList<StartupStepMetric> StartupMetrics => lifecycle?.Metrics;

        /// <summary>
        /// 外部模块自注册入口：在根节点创建 StartupLifecycle 后、开始初始化前回调。
        /// 用法：在 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] 里订阅，
        /// 回调中 lifecycle.Add(new MyStartupModule())。模块失败会走统一的回滚与 GFLoadedFailedEvent。
        /// </summary>
        public static event Action<StartupLifecycle> ConfigureLifecycle;
        #endregion

        private void Reset()
        {
             SetComponent();
        }

        protected override void OnAwake()
        {
            // 重复实例不会走到这里：基类 Awake 已改为对重复实例 Destroy + return，不再执行 OnAwake。
            // （原补丁 `if (Instance != this) return;` 于 2026-09-24 移除，历史故障见基类 Awake 注释。）
            SetComponent();
            InitAsync();
        }

        private async void InitAsync()
        {
            try { await InitializeAsync(); }
            catch (OperationCanceledException) when (!IsInitFailed) { }
            catch (Exception e) { if (!destroyed) PLogger.LogError($"UPGameRoot 初始化失败：{e}"); }
        }

        /// <summary>同一根节点只启动一次。token 只取消本调用者等待；关闭整套服务请调用 ShutdownAsync。</summary>
        public Task InitializeAsync(CancellationToken token = default)
        {
            if (destroyed) return Task.FromCanceled(new CancellationToken(true));
            if (State == StartupState.Stopping || State == StartupState.Stopped)
                return Task.FromException(new InvalidOperationException("根节点已关闭，请创建新根节点后再启动。"));
            if (lifecycle == null)
            {
                ApplyDebugConsolePolicy(false);
                lifecycle = new StartupLifecycle();
                var configure = ConfigureLifecycle;
                Exception registrationError = null;
                // 注册回调同步执行。异常交给首个步骤处理，让等待者和失败事件共享同一结果。
                if (configure != null)
                    lifecycle.Add(nameof(ConfigureLifecycle), ct => registrationError == null
                        ? Task.CompletedTask : Task.FromException(registrationError));
                lifecycle.Add("Configuration", async ct => {
                    // 编辑器里始终以面板为准（Json 只是打包运行时的载体，想套用就点面板上的「从 Json 读取」）；
                    // Player 里以 Json 为准，读不到 / 解析失败才退回打包时序列化进场景的值。
                    if (Application.isEditor) EnsureConfigValid();
                    else await LoadConfigAsync();
                    ct.ThrowIfCancellationRequested();
                    string target = Application.isEditor ? null : BundleTargetFor(Application.platform);
                    runtimeConfig = UPGameRootConfigFile.SnapshotAndValidate(config, Application.isEditor, target);
                    ApplyDebugConsolePolicy(runtimeConfig.EnableDebugModel);
                    if (Application.isEditor)
                        PLogger.Log($"[UPGameRoot] 编辑器模式：使用面板配置（加载方式={config.method}，热更={config.enableAssetUpdate}，URL={config.remoteURL}）");
                });
                lifecycle.Add("Logging", ct => {
                    // 诊断窗口可以调整当前日志输出，不能共享启动快照的引用。
                    PLogger.InitLog(new LogConfig(runtimeConfig.logConfig));
                    return Task.CompletedTask;
                });
                lifecycle.Add("Data", async ct => { await binaryDataMgr.InitAsync(ct); });
                lifecycle.Add("ContentUpdate", async ct => {
                    contentUpdate = new ContentUpdateService(runtimeConfig, downloader);
                    if (runtimeConfig.method == AssetLoaddingMethod.AssetBundle)
                        sourceRef = await contentUpdate.ExecuteAsync();
                    ct.ThrowIfCancellationRequested();
                }, async () => { if (contentUpdate != null) await contentUpdate.ShutdownAsync(); sourceRef = null; });
                lifecycle.Add("Assets", async ct => {
                    sourcesLoadMgr.AssetAESConfig = runtimeConfig.AssetAESConfig;
                    await sourcesLoadMgr.Init(runtimeConfig.method, runtimeConfig.remoteURL, runtimeConfig.LoadAssetPath, sourceRef);
                    ct.ThrowIfCancellationRequested();
                    if (!sourcesLoadMgr.IsInitialized) throw new InvalidOperationException("资源系统初始化失败，框架未就绪。");
                }, () => { sourcesLoadMgr?.Shutdown(); return Task.CompletedTask; });
                lifecycle.Add("Services", ct => {
                    // 安装器只作用于当前根节点。先完整收集再构造，安装失败时由启动链回滚前置步骤。
                    var registrations = new GameServiceRegistry();
                    foreach (var component in GetComponents<MonoBehaviour>())
                    {
                        if (component != null && component.isActiveAndEnabled && component is IGameServiceInstaller installer)
                            installer.Install(registrations);
                    }
                    services = new GameServices(ResourcesLoader.Instance, sourcesLoadMgr, runtimeConfig,
                        Path.Combine(Application.persistentDataPath, "Saves"), registrations);
                    sourcesLoadMgr.ConfigureScenes(services.Scenes);
                    return Task.CompletedTask;
                }, async () => {
                    if (services != null) await services.ShutdownAsync();
                });
                // 设置必须在 UI 之前就绪：语言/UI 缩放/画质/分辨率都要在首个面板与首场景之前生效。
                lifecycle.Add("Settings", async ct => {
                    await services.Settings.LoadAsync(ct);
                    await services.Settings.ApplyBootAsync(ct);
                });
                // 本地化必须在 UI 之前：面板/场景 LocalizedText 打开时语言表已就绪。
                lifecycle.Add("Localization", async ct => {
                    await services.Localization.LoadAsync(ct);
                });
                lifecycle.Add("UI", ct => {
                    _UIManager.AutoCreateEventSystem = runtimeConfig.autoCreateEventSystem;
                    _UIManager.Configure(services);
                    _UIManager.Init();
                    return Task.CompletedTask;
                }, () => { _UIManager?.Shutdown(); return Task.CompletedTask; });
                if (configure != null)
                {
                    // 注册期间即使有调用方再次等待就绪，也不能提前封闭注册表。
                    var registered = new TaskCompletionSource<bool>();
                    initializationNotification = InitializeAndNotifyCoreAsync(registered.Task);
                    try { configure(lifecycle); }
                    catch (Exception e) { registrationError = e; }
                    finally { registered.SetResult(true); }
                }
                else initializationNotification = InitializeAndNotifyCoreAsync(Task.CompletedTask);
            }
            return StartupLifecycle.WaitAsync(initializationNotification, token);
        }
        private Task initializationNotification;
        private async Task InitializeAndNotifyCoreAsync(Task registration)
        {
            try
            {
                await registration;
                if (State == StartupState.Stopping || State == StartupState.Stopped)
                    throw new OperationCanceledException("UPGameRoot 注册期间已关停");
                await lifecycle.InitializeAsync();
                OnInited();
            }
            catch (Exception e)
            {
                // 模块自行取消也属于启动失败。主动关停和单个调用方取消等待不会进入失败分支。
                if (!destroyed && State == StartupState.Failed)
                {
                    IsInitFailed = true;
                    SettingsSafeMode.Default.RecordFailure();
                    EventCenter.Instance.EventTrigger(new GFLoadedFailedEvent((InitializationError ?? e).ToString()));
                }
                throw;
            }
        }
        public Task WaitUntilReadyAsync(CancellationToken token = default) => InitializeAsync(token);

        /// <summary>终止启动，逆序释放根节点管理的服务。关闭后重新创建根节点才能重启。</summary>
        public Task ShutdownAsync()
        {
            IsInited = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Application.lowMemory -= OnApplicationLowMemory;
            var stopping = lifecycle?.ShutdownAsync() ?? Task.CompletedTask;
            ApplyDebugConsolePolicy(false);
            contentUpdate?.Cancel();
            return stopping;
        }

        /// <summary>
        /// 读配置文件（StreamingAssets/Data/GameRootConfig.json）并覆盖当前配置。
        /// <para>只在 Player 里调用：编辑器以面板为准，不读这份 Json。</para>
        /// <para>用 StreamingAssetsLoader 的异步接口：Android / WebGL 上 StreamingAssets 在包内，
        /// 不能用 File 直读；桌面平台它内部走 Task.Run，不会卡主线程。</para>
        /// <para>任何异常都只降级（用打包时序列化进场景的值），不能影响启动链。</para>
        /// </summary>
        private async Task LoadConfigAsync()
        {
            EnsureConfigValid();

            // 桌面 / 编辑器：文件不存在就直接跳过，避免 StreamingAssetsLoader 打一条"加载失败"的错误日志
            bool canCheckFile = Application.platform != RuntimePlatform.Android
                                && Application.platform != RuntimePlatform.WebGLPlayer;
            if (canCheckFile && !File.Exists(UPGameRootConfigFile.AbsolutePath))
            {
                PLogger.Log($"[UPGameRoot] 未找到配置文件 {UPGameRootConfigFile.AssetPath}，使用打包时序列化进场景的配置"
                            + "（打包前保存一次场景即可自动生成该文件）");
                return;
            }

            string json;
            try { json = await StreamingAssetsLoader.LoadTextFileAsync(UPGameRootConfigFile.RelativePath); }
            catch (Exception e)
            {
                PLogger.LogWarning("读取配置失败，使用面板配置：" + e.Message);
                return;
            }
            if (string.IsNullOrEmpty(json))
            {
                PLogger.LogWarning($"[UPGameRoot] 配置文件读取失败或内容为空：{UPGameRootConfigFile.AssetPath}，使用面板 / 代码里的配置");
                return;
            }

            UPGameRootConfig loaded;
            try
            {
                loaded = UPGameRootConfigFile.FromJson(json);
            }
            catch (Exception e)
            {
                PLogger.LogError($"[UPGameRoot] 配置解析失败，使用面板 / 代码里的配置：{UPGameRootConfigFile.AssetPath}\n{e.Message}");
                return;
            }

            if (loaded == null)
            {
                PLogger.LogError($"[UPGameRoot] 配置解析结果为空，使用面板 / 代码里的配置：{UPGameRootConfigFile.AssetPath}");
                return;
            }

            SetConfig(loaded);
            PLogger.Log($"[UPGameRoot] 配置已加载：{UPGameRootConfigFile.AssetPath}（加载方式={config.method}，热更={config.enableAssetUpdate}，URL={config.remoteURL}）");
        }

        /// <summary>
        /// 装配根节点拥有的组件，实际初始化由 StartupLifecycle 排序。
        /// </summary>
        private void SetComponent()
        {
            // 配置项兜底（AES 默认关闭：随包清单 assetData.assetref 是明文，误开会让清单解密失败、AB 模式整体不可用；
            // 需要加密时必须"打包端加密 + 这里开启"成对配置）
            EnsureConfigValid();

            if (debugerInit == null) debugerInit = InitComponent<DebugerInit>();
            if (downloader == null) downloader = InitComponent<Downloader>();
            if (sourcesLoadMgr == null) sourcesLoadMgr = InitComponent<AssetsLoader>();
            if (binaryDataMgr == null) binaryDataMgr = InitComponent<BinaryDataMgrInit>();
            if (_UIManager == null) _UIManager = InitComponent<UIManager>();
        }

        private T InitComponent<T>() where T : Component
        {
            // includeInactive: true —— 子节点被禁用时也要找得到，否则会重复创建一个同名组件
            T component = GetComponentInChildren<T>(true);
            if (component == null)
            {
                GameObject obj = new GameObject(typeof(T).Name);
                obj.transform.parent = transform;
                component = obj.AddComponent<T>();
            }
            return component;
        }

        private void OnInited()
        {
            RequireReady();
            IsInitFailed = false;
            IsInited = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            // 低内存通过 Unity 静态事件分发，必须与根节点关闭时的退订配对。
            Application.lowMemory += OnApplicationLowMemory;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                BindScene(SceneManager.GetSceneAt(i));
                RequireReady();
            }
            long startupMs = 0;
            if (lifecycle?.Metrics != null)
                foreach (var metric in lifecycle.Metrics) startupMs += metric.Milliseconds;
            PLogger.Log_white($"GameRoot Initialization completed in {startupMs} ms!");
            // 场景注入及日志监听均可能触发关停。确认仍可用后再清除安全模式计数、广播就绪。
            RequireReady();
            SettingsSafeMode.Default.MarkSuccess();
            EventCenter.Instance.EventTrigger(new GFLoadedEvent());
        }

        /// <summary>
        /// 获取资源加载接口。
        /// <para>⚠ <see cref="IsInited"/> 为 false 时它还没被真正初始化（加载方式仍是默认值、
        /// 清单还是 null），访问会抛出异常；请先等待 WaitUntilReadyAsync。</para>
        /// </summary>
        public IAssetsLoader GetAssetsLoader()
        {
            if (!IsInited || State != StartupState.Ready)
                throw new InvalidOperationException("资源系统尚未就绪，请先等待 WaitUntilReadyAsync。");
            return sourcesLoadMgr;
        }

        private static string BundleTargetFor(RuntimePlatform platform)
        {
            switch (platform)
            {
                case RuntimePlatform.WindowsPlayer: return "StandaloneWindows64";
                case RuntimePlatform.Android: return "Android";
                case RuntimePlatform.IPhonePlayer: return "iOS";
                case RuntimePlatform.WebGLPlayer: return "WebGL";
                case RuntimePlatform.OSXPlayer: return "StandaloneOSX";
                case RuntimePlatform.LinuxPlayer: return "StandaloneLinux64";
                default: return platform.ToString();
            }
        }
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) { if (IsInited) BindScene(scene); }
        private void BindScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            services.SceneService.GetScope(scene);
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!IsInited || State != StartupState.Ready) break;
                services.Inject(root, _UIManager, lifecycle);
            }
        }
        private void OnApplicationPause(bool paused)
        {
            if (!IsInited || services == null) return;
            services.AppLifecycleService.NotifyPause(paused);
        }
        private void OnApplicationFocus(bool focused)
        {
            if (!IsInited || services == null) return;
            services.AppLifecycleService.NotifyFocus(focused);
        }
        private void OnApplicationLowMemory()
        {
            if (!IsInited || services == null) return;
            if (_UIManager != null) _UIManager.ClearPanelPool();
            services.AppLifecycleService.NotifyLowMemory();
        }
        private void OnApplicationQuit()
        {
            services?.AppLifecycleService.NotifyQuitting();
        }

        private static async void ObserveShutdown(Task task)
        {
            try { await task; } catch (Exception e) { Debug.LogException(e); }
        }

        private void RequireReady()
        {
            if (destroyed || this == null || State != StartupState.Ready)
                throw new OperationCanceledException("UPGameRoot 已关停或销毁");
        }

        protected override void OnDestroyed()
        {
            destroyed = true;
            ObserveShutdown(ShutdownAsync());
            IsInited = false;
            base.OnDestroyed();
            PLogger.LogWarning("UPGameRoot Destory!!!");
        }
    }
}
