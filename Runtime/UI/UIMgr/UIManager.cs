using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace UPandaGF
{
    /// <summary>
    /// UI 层级。旧名 Bot/Mid/Top/System 与新名同值，保留源码与场景兼容。
    /// </summary>
    public enum E_UI_Layer
    {
        Background = 0,
        Main = 1,
        Popup = 2,
        Guide = 3,
        Toast = 4,

        Bot = Background,
        Mid = Main,
        Top = Popup,
        System = Guide
    }

    /// <summary>
    /// UI管理器：管理所有显示的面板，提供显示/隐藏等接口。
    /// <para>由 UPGameRoot 创建并持有（不再有静态单例）。依赖 IAssetService、IGameServices 与 ILogService，
    /// 都通过 <see cref="Configure(IAssetService, ILogService)"/> 或 <see cref="Configure(IGameServices)"/> 注入；
    /// 不再回退到 ResourcesLoader 全局实例。</para>
    /// <para>需要 UI 能力的场景组件实现 <see cref="IUIServiceConsumer"/>，由根节点注入 <see cref="IUIService"/>。</para>
    /// </summary>
    public class UIManager : MonoBehaviour, IUIService
    {
        /// <summary>
        /// 旧代码按路径读取面板的兼容字段。请勿写入或替换，按路径查询请使用 <see cref="OpenPanelsByPath"/>。
        /// </summary>
        public Dictionary<string, BasePanel> panelDic = new Dictionary<string, BasePanel>();
        private Dictionary<string, BasePanel> legacyPanelMirror;

        /// <summary>
        /// 按 UILoadInfo.loadPath 查询已打开面板的实时只读视图。请在主线程读取，遍历期间不要开关面板。
        /// 按层序遍历或需要在遍历中关闭面板时，请先调用 <see cref="GetOpenPanels"/> 获取句柄快照。
        /// </summary>
        public IReadOnlyDictionary<string, BasePanel> OpenPanelsByPath =>
            openPanelsByPath ?? (openPanelsByPath = new OpenPanelView(panelRecords));

        private OpenPanelView openPanelsByPath;

        /// <summary>直接读取管理器记录，避免向调用方暴露可写字典或内部记录。</summary>
        private sealed class OpenPanelView : IReadOnlyDictionary<string, BasePanel>
        {
            private readonly Dictionary<string, PanelRecord> records;

            public OpenPanelView(Dictionary<string, PanelRecord> records) => this.records = records;

            public int Count => records.Count;
            public BasePanel this[string path] => records[path].panel;
            public IEnumerable<string> Keys
            {
                get
                {
                    foreach (var path in records.Keys) yield return path;
                }
            }

            public IEnumerable<BasePanel> Values
            {
                get
                {
                    foreach (var record in records.Values) yield return record.panel;
                }
            }

            public bool ContainsKey(string path) => records.ContainsKey(path);

            public bool TryGetValue(string path, out BasePanel panel)
            {
                bool found = records.TryGetValue(path, out PanelRecord record);
                panel = found ? record.panel : null;
                return found;
            }

            public IEnumerator<KeyValuePair<string, BasePanel>> GetEnumerator()
            {
                foreach (var pair in records)
                    yield return new KeyValuePair<string, BasePanel>(pair.Key, pair.Value.panel);
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private sealed class PendingPanel
        {
            public string path;
            public Type panelType;
            public object panelArg;
            public ILifetimeScope scope;
            public CancellationTokenSource requestCts;
            public CancellationTokenRegistration cancellation;
            public int generation;
            public bool closed;
            public float startedAt;
            public readonly TaskCompletionSource<BasePanel> completion =
                new TaskCompletionSource<BasePanel>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private sealed class ToastRequest
        {
            public Func<Task<UIPanelHandle>> open;
            public Action<UIPanelHandle> complete;
            public float duration;
        }

        private readonly Dictionary<string, PanelRecord> panelRecords = new Dictionary<string, PanelRecord>();
        private readonly Dictionary<string, PendingPanel> pendingPanels = new Dictionary<string, PendingPanel>();
        private readonly UIPanelRegistry registry = new UIPanelRegistry();
        private readonly Transform[] layerParents = new Transform[5];
        private readonly UIPanelLayers layers = new UIPanelLayers();
        private readonly Queue<ToastRequest> toastQueue = new Queue<ToastRequest>();
        private readonly UIPanelPool panelPool = new UIPanelPool();
        [SerializeField] private int maxPooledPerPath = 2;
        private int instancesCreated;
        private int instancesDestroyed;
        private int generationSeed;
        private bool toastPumpRunning;
        private bool destroyed;
        private bool pipelineHooked;
        private bool sceneLoadedHooked;
        private Camera uiCameraStackOwner;

        /// <summary>每个面板路径最多缓存的空闲实例数；0 表示不缓存。</summary>
        public int MaxPooledPerPath
        {
            get { return maxPooledPerPath; }
            set
            {
                maxPooledPerPath = Mathf.Max(0, value);
                instancesDestroyed += panelPool.Trim(maxPooledPerPath, log);
            }
        }

        /// <summary>释放全部空闲面板和对应资源租约。已打开面板、加载请求和路径注册保持不变。</summary>
        public void ClearPanelPool() => instancesDestroyed += panelPool.Clear(log);

        public Camera uiCamera;
        public Canvas uiCanvas;
        private EventSystem uiEventSystem;
        private RectTransform canvasRectTransform;
        private bool ownsCanvas;
        private bool ownsCamera;
        private bool warnedInputModule;
        private bool warnedMissingEventSystem;
        private bool autoCreateEventSystem = true;
        private float uiScale = 1f;

        private IAssetService assetService;
        private IGameServices gameServices;
        private ILogService log = LogService.Default;

        public int DiagnosticOpenPanelCount => panelRecords.Count;
        public int DiagnosticPendingPanelCount => pendingPanels.Count;
        public int DiagnosticPooledPanelCount => panelPool.Count;

        /// <summary>采集面板状态表与对象池统计；主线程调用。</summary>
        public UIDiagnosticsSnapshot CaptureDiagnostics()
        {
            UIDiagnosticsSnapshot snapshot = new UIDiagnosticsSnapshot
            {
                OpenPanels = panelRecords.Count,
                PendingPanels = pendingPanels.Count,
                PooledPanels = DiagnosticPooledPanelCount,
                PoolHits = panelPool.Hits,
                PoolMisses = panelPool.Misses,
                InstancesCreated = instancesCreated,
                InstancesReturned = panelPool.Returned,
                InstancesDestroyed = instancesDestroyed
            };

            List<PanelRecord> ordered = layers.Snapshot();
            for (int i = 0; i < ordered.Count; i++)
            {
                PanelRecord record = ordered[i];
                if (record == null) continue;
                snapshot.Panels.Add(new UIPanelDiagnostic
                {
                    Key = record.path,
                    PanelType = record.panelType != null ? record.panelType.Name : "null",
                    Layer = record.layer,
                    State = record.state == PanelState.Open ? UIPanelState.Opened : UIPanelState.Closing,
                    Order = record.order,
                    Modal = record.modal,
                    Paused = record.paused,
                    Pooled = record.pool,
                    LoadMilliseconds = record.loadMilliseconds,
                    OpenMilliseconds = record.openMilliseconds,
                    Generation = record.generation
                });
            }

            panelPool.AppendDiagnostics(snapshot.Pool);
            return snapshot;
        }

        /// <summary>注入 UI 的资源与日志依赖。资源服务必填；日志为空时使用默认 LogService。</summary>
        public void Configure(IAssetService service, ILogService logger = null)
        {
            assetService = service ?? throw new ArgumentNullException(nameof(service));
            if (logger != null) log = logger;
        }

        /// <summary>
        /// 注入完整服务集合。面板实例化后会把 <see cref="IGameServicesConsumer"/> 与
        /// <see cref="IUIServiceConsumer"/> 注入到面板整棵子树。
        /// </summary>
        public void Configure(IGameServices services)
        {
            DetachSettingsEvents();
            gameServices = services ?? throw new ArgumentNullException(nameof(services));
            assetService = services.Assets ?? throw new ArgumentException("IGameServices.Assets 不能为空。", nameof(services));
            if (services.Log != null) log = services.Log;
            if (services.Settings != null)
            {
                services.Settings.Changed += OnSettingsChanged;
                ApplyUiScaleFromSettings();
            }
        }

        /// <summary>设置里的 accessibility.uiScale 是 UI 缩放的唯一玩家来源；手动 SetUiScale 仍可用于调试。</summary>
        private void OnSettingsChanged(SettingsChange change)
        {
            if (change.Key == "accessibility.uiScale") ApplyUiScaleFromSettings();
        }

        private void ApplyUiScaleFromSettings()
        {
            if (gameServices == null || gameServices.Settings == null || !gameServices.Settings.IsLoaded) return;
            try
            {
                float scale = gameServices.Settings.Get<float>("accessibility.uiScale");
                uiScale = UICanvasScale.ClampScale(scale);
                if (uiCanvas != null) ApplyUiScale();
            }
            catch (Exception exception)
            {
                log.Warning("[UIManager] 读取 accessibility.uiScale 失败：" + exception.Message);
            }
        }

        private void DetachSettingsEvents()
        {
            if (gameServices != null && gameServices.Settings != null)
                gameServices.Settings.Changed -= OnSettingsChanged;
        }


        /// <summary>
        /// 兼容旧接入：把旧的资源门面转成 IAssetService（内部仍然只有一条加载路径）。
        /// </summary>
        [Obsolete("UIManager 只通过 IAssetService 取资源；请改用 Configure(IAssetService) 或 services.Assets。")]
        public void SetResourcesLoader(IAssetsLoader loader, ResourcesLoader resources)
        {
            if (assetService != null) return;
            log.Warning("[UIManager] SetResourcesLoader 已过时：内部将转换为 IAssetService。");
            if (loader != null && !(loader is AssetsLoader))
                log.Warning("[UIManager] 传入的 IAssetsLoader 不是 AssetsLoader，无法转换，已忽略。");
            if (resources == null && !(loader is AssetsLoader)) return;
            Configure(new AssetService(resources, loader as AssetsLoader), log);
        }

        void Reset()
        {
            Init();
        }

        /// <summary>
        /// 重置Canvas。已有面板或加载中请求时拒绝切换，避免打开到一半的面板落在旧 Canvas 上。
        /// 自定义 Canvas 缺少层级节点时会自动补齐。
        /// </summary>
        public void ResetCanvas(Canvas arg)
        {
            if (arg == null)
            {
                log.Error("[UIManager] ResetCanvas 收到 null。");
                return;
            }

            if (ReferenceEquals(uiCanvas, arg))
            {
                canvasRectTransform = arg.transform as RectTransform;
                EnsureCanvasSettings();
                EnsureLayers();
                EnsureEventSystem();
                return;
            }

            if (panelRecords.Count > 0 || pendingPanels.Count > 0)
            {
                log.Error("[UIManager] 已有面板打开或正在加载，拒绝切换 Canvas；请先关闭面板。");
                return;
            }

            RectTransform rect = arg.transform as RectTransform;
            if (rect == null)
            {
                log.Error("[UIManager] ResetCanvas 的 Canvas 根节点需要 RectTransform。");
                return;
            }

            Canvas previous = uiCanvas;
            uiCanvas = arg;
            canvasRectTransform = rect;
            if (!arg.gameObject.activeSelf) arg.gameObject.SetActive(true);

            EnsureCanvasSettings();
            EnsureLayers();
            EnsureEventSystem();
            if (!Mathf.Approximately(uiScale, 1f)) ApplyUiScale();

            if (previous != null && previous != arg && ownsCanvas)
                previous.gameObject.SetActive(false);
            ownsCanvas = false;
        }

        /// <summary>
        /// 重置相机。只停用管理器自己创建的旧相机，避免误停用场景相机。
        /// </summary>
        public void ResetCamera(Camera arg)
        {
            if (arg == null)
            {
                log.Error("[UIManager] ResetCamera 收到 null。");
                return;
            }
            if (ReferenceEquals(uiCamera, arg))
            {
                ApplyUiCameraPipeline();
                return;
            }

            Camera previous = uiCamera;
            DetachOverlay();
            uiCamera = arg;
            if (uiCanvas != null && uiCanvas.renderMode == RenderMode.ScreenSpaceCamera)
                uiCanvas.worldCamera = arg;
            ApplyUiCameraPipeline();
            if (previous != null && previous != arg && ownsCamera)
                previous.gameObject.SetActive(false);
            ownsCamera = false;
        }

        public void Init()
        {
            if (destroyed) return;

            if (uiCamera == null)
            {
                uiCamera = InitCamera();
                ownsCamera = true;
            }
            HookPipelineChanges();
            HookSceneLoaded();
            ApplyUiCameraPipeline();
            if (uiCanvas == null)
            {
                uiCanvas = InitUICanvas(uiCamera);
                ownsCanvas = true;
            }

            canvasRectTransform = uiCanvas != null ? uiCanvas.transform as RectTransform : null;
            if (canvasRectTransform == null)
            {
                log.Error("[UIManager] Canvas 根节点缺少 RectTransform，UI 无法初始化。");
                return;
            }

            EnsureCanvasSettings();
            EnsureLayers();
            EnsureEventSystem();
            if (!Mathf.Approximately(uiScale, 1f)) ApplyUiScale();
        }

        private void HookPipelineChanges()
        {
            if (pipelineHooked) return;
            RenderPipelineManager.activeRenderPipelineTypeChanged += OnActiveRenderPipelineChanged;
            pipelineHooked = true;
        }

        private void UnhookPipelineChanges()
        {
            if (!pipelineHooked) return;
            RenderPipelineManager.activeRenderPipelineTypeChanged -= OnActiveRenderPipelineChanged;
            pipelineHooked = false;
        }

        /// <summary>画质档位切换 SRP 时补/更新 URP Camera Stack 与 HDRP 数据，不重建 Canvas。</summary>
        private void OnActiveRenderPipelineChanged()
        {
            if (destroyed) return;
            DetachOverlay();
            ApplyUiCameraPipeline();
            log.Info("[UIManager] 渲染管线变化为 " + UICameraPipeline.Detect() + "，已重新适配 UI 相机。");
            EnsureCanvasSettings();
        }

        private void HookSceneLoaded()
        {
            if (sceneLoadedHooked) return;
            SceneManager.sceneLoaded += OnSceneLoaded;
            sceneLoadedHooked = true;
        }

        private void UnhookSceneLoaded()
        {
            if (!sceneLoadedHooked) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            sceneLoadedHooked = false;
        }

        /// <summary>主相机通常随场景加载出现；场景切换后重新尝试加入 URP Camera Stack。</summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (destroyed) return;
            ApplyUiCameraPipeline();
        }

        /// <summary>
        /// 重新协商 UI 相机与主相机的关系：
        /// URP 优先方案 B（UI 相机 Overlay + 主相机 Camera Stack）；没有主相机时回退 Base，
        /// Built-in/HDRP 继续使用 Base/HDRP 适配。
        /// </summary>
        private void ApplyUiCameraPipeline()
        {
            if (destroyed || uiCamera == null) return;

            UIRenderPipelineKind kind = UICameraPipeline.Detect();
            if (kind == UIRenderPipelineKind.Universal)
            {
                // URP 的 Overlay 和 Base 分支都会提前返回，外部注册的相机也需满足最低深度。
                if (uiCamera.depth < UICameraPipeline.DefaultDepth)
                    uiCamera.depth = UICameraPipeline.DefaultDepth;
                Camera main = Camera.main;
                if (main != null && main != uiCamera && main.isActiveAndEnabled)
                {
                    if (uiCameraStackOwner != null && uiCameraStackOwner != main)
                        UICameraPipeline.RemoveFromStack(uiCameraStackOwner, uiCamera);
                    if (UICameraPipeline.ConfigureOverlay(main, uiCamera))
                    {
                        uiCameraStackOwner = main;
                        return;
                    }
                }

                if (uiCameraStackOwner != null)
                {
                    UICameraPipeline.RemoveFromStack(uiCameraStackOwner, uiCamera);
                    uiCameraStackOwner = null;
                }
                UICameraPipeline.MakeBase(uiCamera);
                return;
            }

            DetachOverlay();
            UICameraPipeline.Adapt(uiCamera, kind);
        }

        /// <summary>手动重新适配（例如运行中才生成/切换主相机）。</summary>
        public void RefreshCameraStack()
        {
            ApplyUiCameraPipeline();
        }

        /// <summary>当前持有 URP Camera Stack 的主相机；未使用 Camera Stack 时为 null。</summary>
        public Camera UiCameraStackOwner => uiCameraStackOwner;

        private void DetachOverlay()
        {
            if (uiCameraStackOwner != null && uiCamera != null)
                UICameraPipeline.RemoveFromStack(uiCameraStackOwner, uiCamera);
            uiCameraStackOwner = null;
        }

        /// <summary>
        /// 设置 UI 缩放（0.5–2，1 为设计分辨率）。Canvas 尚未初始化时先记录，初始化后生效。
        /// 需要 Canvas 上有 CanvasScaler；没有时记录错误并保持原缩放。
        /// </summary>
        public void SetUiScale(float scale)
        {
            uiScale = UICanvasScale.ClampScale(scale);
            ApplyUiScale();
        }

        /// <summary>当前 UI 缩放；Canvas 上有 <see cref="UICanvasScale"/> 时以其值为准。</summary>
        public float UiScale
        {
            get
            {
                if (uiCanvas != null)
                {
                    UICanvasScale adapter = uiCanvas.GetComponent<UICanvasScale>();
                    if (adapter != null) return adapter.Scale;
                }
                return uiScale;
            }
        }

        private void ApplyUiScale()
        {
            if (destroyed || uiCanvas == null) return;
            if (uiCanvas.GetComponent<CanvasScaler>() == null)
            {
                log.Error("[UIManager] 当前 Canvas 没有 CanvasScaler，无法应用 UI 缩放。");
                return;
            }

            UICanvasScale adapter = uiCanvas.GetComponent<UICanvasScale>();
            if (adapter == null) adapter = uiCanvas.gameObject.AddComponent<UICanvasScale>();
            adapter.Scale = uiScale;
        }

        private Camera InitCamera()
        {
            GameObject obj = new GameObject("UICamera");
            obj.transform.SetParent(transform, false);
            Camera camera = obj.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Depth;
            camera.cullingMask = 1 << UiLayer;
            camera.depth = UICameraPipeline.DefaultDepth;
            UICameraPipeline.Adapt(camera);
            return camera;
        }

        private Canvas InitUICanvas(Camera camera)
        {
            GameObject obj = new GameObject("Canvas", typeof(RectTransform));
            RectTransform canvasRect = obj.GetComponent<RectTransform>();
            canvasRect.SetParent(transform, false);
            canvasRect.localScale = Vector3.one;
            obj.layer = UiLayer;
            Canvas canvas = obj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.sortingOrder = -10;
            CanvasScaler canvasScaler = obj.AddComponent<CanvasScaler>();
            canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasScaler.referenceResolution = new Vector2(1920, 1080);
            canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            canvasScaler.referencePixelsPerUnit = 100;
            obj.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private void EnsureCanvasSettings()
        {
            if (uiCanvas == null) return;
            if (!uiCanvas.gameObject.activeSelf) uiCanvas.gameObject.SetActive(true);
            if (uiCanvas.GetComponent<GraphicRaycaster>() == null)
                uiCanvas.gameObject.AddComponent<GraphicRaycaster>();
            if (uiCanvas.renderMode == RenderMode.ScreenSpaceCamera && uiCanvas.worldCamera == null)
                uiCanvas.worldCamera = uiCamera;
        }

        /// <summary>
        /// 查找层级节点；旧场景的 Bot/Mid/Top/System 与新命名 Background/Main/Popup/Guide/Toast 都兼容。
        /// 缺失节点会自动创建，避免 ResetCanvas 后 GetLayerFather 永久为 null。
        /// </summary>
        private void EnsureLayers()
        {
            if (canvasRectTransform == null) return;
            layerParents[0] = EnsureLayer("Background", "Bot", 0);
            layerParents[1] = EnsureLayer("Main", "Mid", 1);
            layerParents[2] = EnsureLayer("Popup", "Top", 2);
            layerParents[3] = EnsureLayer("Guide", "System", 3);
            layerParents[4] = EnsureLayer("Toast", null, 4);
        }

        private Transform EnsureLayer(string primaryName, string legacyName, int siblingIndex)
        {
            Transform node = canvasRectTransform.Find(primaryName);
            if (node == null && !string.IsNullOrEmpty(legacyName))
                node = canvasRectTransform.Find(legacyName);

            if (node == null)
            {
                GameObject go = new GameObject(primaryName, typeof(RectTransform));
                node = go.transform;
                node.SetParent(canvasRectTransform, false);
                SetRect((RectTransform)node, canvasRectTransform);
            }

            if (!node.gameObject.activeSelf) node.gameObject.SetActive(true);
            if (node is RectTransform rect) SetRect(rect, canvasRectTransform);
            node.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, canvasRectTransform.childCount - 1));
            return node;
        }

        private void SetRect(RectTransform rect, RectTransform parent)
        {
            rect.SetParent(parent, false);
            rect.localPosition = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.gameObject.layer = UiLayer;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static int UiLayer
        {
            get
            {
                int layer = LayerMask.NameToLayer("UI");
                return layer >= 0 ? layer : 5;
            }
        }

        /// <summary>
        /// 没有 EventSystem 时是否由 UIManager 自动创建，默认 true。
        /// 关闭后请确保首个 UI 面板打开前场景中已有 EventSystem 和输入模块，否则 UI 点击/导航失效。
        /// </summary>
        public bool AutoCreateEventSystem
        {
            get { return autoCreateEventSystem; }
            set { autoCreateEventSystem = value; }
        }

        /// <summary>确保场景中有可用的 EventSystem；默认输入模块按当前 Input Handling 选择。</summary>
        private void EnsureEventSystem()
        {
            if (uiEventSystem != null && uiEventSystem.isActiveAndEnabled)
            {
                EnsureInputModule(uiEventSystem);
                return;
            }

            EventSystem found = FindEventSystem();
            if (found == null)
            {
                if (!autoCreateEventSystem)
                {
                    if (!warnedMissingEventSystem && log != null)
                    {
                        warnedMissingEventSystem = true;
                        log.Warning("[UIManager] 已关闭自动创建 EventSystem，但场景中未找到可用的 EventSystem；UI 点击和焦点导航将不可用。");
                    }
                    uiEventSystem = null;
                    return;
                }

                GameObject eventObj = new GameObject("EventSystem");
                Transform parent = transform.parent != null ? transform.parent : transform;
                eventObj.transform.SetParent(parent, false);
                eventObj.layer = UiLayer;
                found = eventObj.AddComponent<EventSystem>();
                AddDefaultInputModule(eventObj);
            }
            else
            {
                EnsureInputModule(found);
            }

            uiEventSystem = found;
        }

        private static EventSystem FindEventSystem()
        {
            // activeSelf 无法反映父节点停用或组件被禁用。不要激活宿主有意关闭的输入链路。
            EventSystem current = EventSystem.current;
            if (current != null && current.isActiveAndEnabled) return current;

            // 编辑器 Reset 或场景初始化期间，当前事件系统可能尚未登记。
            foreach (EventSystem candidate in UnityEngine.Object.FindObjectsOfType<EventSystem>())
            {
                if (candidate.isActiveAndEnabled) return candidate;
            }
            return null;
        }

        private void EnsureInputModule(EventSystem eventSystem)
        {
            if (eventSystem == null) return;
            BaseInputModule module = eventSystem.GetComponent<BaseInputModule>();
            if (module != null)
            {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
                // Input System-only 工程里 StandaloneInputModule 不能驱动 UGUI，替换为官方模块。
                if (module is StandaloneInputModule)
                {
                    module.enabled = false;
                    Destroy(module);
                    AddDefaultInputModule(eventSystem.gameObject);
                    log.Warning("[UIManager] 已将 StandaloneInputModule 替换为 InputSystemUIInputModule。");
                    return;
                }
#endif
#if ENABLE_INPUT_SYSTEM
                if (!warnedInputModule && module is StandaloneInputModule)
                {
                    warnedInputModule = true;
                    log.Warning("[UIManager] 当前 EventSystem 使用 StandaloneInputModule；New Input System 工程请改用 InputSystemUIInputModule。");
                }
#endif
                return;
            }
            AddDefaultInputModule(eventSystem.gameObject);
        }

        /// <summary>
        /// 按工程 Active Input Handling 给 EventSystem 添加默认输入模块：
        /// 启用新 Input System 时优先 InputSystemUIInputModule，否则/包缺失时回退 StandaloneInputModule。
        /// <para>公开给演示生成器/测试复用，避免在 New-only 工程里硬加 StandaloneInputModule。</para>
        /// </summary>
        public static void AddDefaultInputModule(GameObject eventSystem)
        {
#if ENABLE_INPUT_SYSTEM
            // 通过类型名引用，避免 UI 程序集硬依赖 Unity.InputSystem；
            // 包不存在时回退旧输入模块，保证嵌入源码的项目也能编译。
            Type inputSystemModule = Type.GetType(
                "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (inputSystemModule != null)
            {
                eventSystem.AddComponent(inputSystemModule);
                return;
            }
#endif
            eventSystem.AddComponent<StandaloneInputModule>();
        }

        /// <summary>
        /// 通过层级枚举 得到对应层级的父对象
        /// </summary>
        public Transform GetLayerFather(E_UI_Layer layer)
        {
            if (layerParents[0] == null && canvasRectTransform != null) EnsureLayers();
            int index = (int)layer;
            return index >= 0 && index < layerParents.Length ? layerParents[index] : null;
        }

        /// <summary>回调与 Task API 共用加载流程，同一路径并发请求只创建一个面板。</summary>
        public async void ShowPanel<T>(object panelArg = null, UnityAction<T> callBack = null) where T : BasePanel
        {
            T panel = null;
            try { panel = await ShowPanelAsync<T>(panelArg); }
            catch (Exception e) { log.LogException(e); }
            ResourcesLoader.InvokeCallbacks(callBack, panel);
        }

        public Task<T> ShowPanelAsync<T>(object panelArg = null) where T : BasePanel => ShowPanelCoreAsync<T>(null, panelArg);

        public Task<T> ShowPanelInScopeAsync<T>(ILifetimeScope scope, object panelArg = null) where T : BasePanel
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            return ShowPanelCoreAsync<T>(scope, panelArg);
        }

        public async Task<UIPanelHandle<T>> OpenAsync<T>(object panelArg = null) where T : BasePanel
        {
            BasePanel panel = await ShowPanelCoreAsync<T>(null, panelArg);
            return CreateHandle<T>(panel);
        }

        public async Task<UIPanelHandle<T>> OpenInScopeAsync<T>(ILifetimeScope scope, object panelArg = null) where T : BasePanel
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            BasePanel panel = await ShowPanelCoreAsync<T>(scope, panelArg);
            return CreateHandle<T>(panel);
        }

        /// <summary>
        /// 非泛型打开：热更新程序集在运行时才知道面板类型时使用；只依赖 Type，不触发 AOT 泛型实例化。
        /// </summary>
        public async Task<UIPanelHandle> OpenAsync(Type panelType, object panelArg = null)
        {
            BasePanel panel = await ShowPanelCoreAsync(panelType, null, panelArg);
            return CreateHandle(panel);
        }

        public async Task<UIPanelHandle> OpenInScopeAsync(Type panelType, ILifetimeScope scope, object panelArg = null)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            BasePanel panel = await ShowPanelCoreAsync(panelType, scope, panelArg);
            return CreateHandle(panel);
        }

        /// <summary>按 UILoadInfo.loadPath 打开已注册的面板类型；适合热更配置/表驱动。</summary>
        public async Task<UIPanelHandle> OpenAsync(string loadPath, object panelArg = null)
        {
            Type panelType = registry.ResolvePanelType(loadPath, log);
            if (panelType == null)
            {
                log.Error("[UIManager] 未注册的面板路径：" + loadPath);
                return null;
            }
            return await OpenAsync(panelType, panelArg);
        }

        public Task<UIPanelHandle<T>> ShowToastAsync<T>(object panelArg = null, float duration = 1.5f) where T : BasePanel
        {
            if (destroyed) return Task.FromResult<UIPanelHandle<T>>(null);

            UILoadInfoAttribute info = registry.GetLoadInfo(typeof(T));
            if (info == null || info.ui_Layer != E_UI_Layer.Toast)
            {
                log.Error("[UIManager] Toast 面板必须声明 UILoadInfo(E_UI_Layer.Toast)："
                          + typeof(T).Name);
                return Task.FromResult<UIPanelHandle<T>>(null);
            }

            TaskCompletionSource<UIPanelHandle<T>> completion =
                new TaskCompletionSource<UIPanelHandle<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
            toastQueue.Enqueue(new ToastRequest
            {
                open = async () => (UIPanelHandle)await OpenAsync<T>(panelArg),
                complete = handle => completion.TrySetResult(handle as UIPanelHandle<T>),
                duration = duration
            });
            if (!toastPumpRunning) _ = PumpToastQueueAsync();
            return completion.Task;
        }

        public Task<UIPanelHandle> ShowToastAsync(Type panelType, object panelArg = null, float duration = 1.5f)
        {
            if (destroyed) return Task.FromResult<UIPanelHandle>(null);

            UILoadInfoAttribute info = registry.GetLoadInfo(panelType);
            if (info == null || info.ui_Layer != E_UI_Layer.Toast)
            {
                log.Error("[UIManager] Toast 面板必须声明 UILoadInfo(E_UI_Layer.Toast)："
                          + (panelType != null ? panelType.Name : "null"));
                return Task.FromResult<UIPanelHandle>(null);
            }

            TaskCompletionSource<UIPanelHandle> completion =
                new TaskCompletionSource<UIPanelHandle>(TaskCreationOptions.RunContinuationsAsynchronously);
            toastQueue.Enqueue(new ToastRequest
            {
                open = () => OpenAsync(panelType, panelArg),
                complete = handle => completion.TrySetResult(handle),
                duration = duration
            });
            if (!toastPumpRunning) _ = PumpToastQueueAsync();
            return completion.Task;
        }

        private async Task PumpToastQueueAsync()
        {
            if (toastPumpRunning) return;
            toastPumpRunning = true;
            try
            {
                while (!destroyed && toastQueue.Count > 0)
                {
                    ToastRequest request = toastQueue.Dequeue();
                    UIPanelHandle handle = null;
                    try { handle = await request.open(); }
                    catch (Exception e) { log.LogException(e); }

                    request.complete?.Invoke(handle);
                    if (handle == null) continue;

                    if (request.duration > 0f)
                    {
                        try { await Task.Delay(TimeSpan.FromSeconds(request.duration)); }
                        catch (Exception e) { log.LogException(e); }
                    }
                    if (handle.IsOpen) await handle.CloseAsync();
                }
            }
            finally
            {
                toastPumpRunning = false;
                if (!destroyed && toastQueue.Count > 0) _ = PumpToastQueueAsync();
            }
        }

        private UIPanelHandle CreateHandle(BasePanel panel)
        {
            if (panel == null) return null;
            UILoadInfoAttribute info = registry.GetLoadInfo(panel.GetType());
            if (info == null) return null;
            if (!panelRecords.TryGetValue(info.loadPath, out PanelRecord record)) return null;
            return new UIPanelHandle(this, record.path, record.panelType, record.layer, record.generation);
        }

        private UIPanelHandle<T> CreateHandle<T>(BasePanel panel) where T : BasePanel
        {
            UIPanelHandle handle = CreateHandle(panel);
            if (handle == null) return null;
            return new UIPanelHandle<T>(this, handle.path, handle.panelType, handle.layer, handle.generation);
        }

        private async Task<T> ShowPanelCoreAsync<T>(ILifetimeScope scope, object panelArg) where T : BasePanel
        {
            BasePanel panel = await ShowPanelCoreAsync(typeof(T), scope, panelArg);
            return panel as T;
        }

        private async Task<BasePanel> ShowPanelCoreAsync(Type panelType, ILifetimeScope scope, object panelArg)
        {
            if (destroyed || (scope != null && scope.Token.IsCancellationRequested)) return null;
            if (!registry.TryRegister(panelType, log, out UILoadInfoAttribute info)) return null;

            string path = info.loadPath;
            if (panelRecords.TryGetValue(path, out PanelRecord record))
            {
                if (record.panel == null)
                {
                    RemoveRecord(record);
                }
                else
                {
                    if (record.panelType != panelType)
                    {
                        log.Error("[UIManager] 同一路径不能绑定不同面板类型：" + path);
                        return null;
                    }
                    if (!ScopeMatches(record.scope, scope))
                    {
                        log.Error("[UIManager] 同一路径面板不能由不同作用域共享：" + path);
                        return null;
                    }
                    if (record.state != PanelState.Open) return null;

                    // 已打开：默认置顶并刷新，不重复执行 OnOpen，避免重复订阅。
                    layers.BringToFront(record, log);
                    if (!IsCurrent(record)) return null;
                    try { record.panel.OnRefresh(panelArg); }
                    catch (Exception e) { log.LogException(e); }
                    return record.panel;
                }
            }

            if (pendingPanels.TryGetValue(path, out PendingPanel pending))
            {
                if (pending.panelType != panelType)
                {
                    log.Error("[UIManager] 同一路径正在加载不同面板类型：" + path);
                    return null;
                }
                if (!ScopeMatches(pending.scope, scope))
                {
                    log.Error("[UIManager] 同一路径面板不能由不同作用域共享：" + path);
                    return null;
                }

                BasePanel shared = await pending.completion.Task;
                return ValidateResult(path, shared, panelType, scope);
            }

            pending = new PendingPanel
            {
                path = path,
                panelType = panelType,
                panelArg = panelArg,
                scope = scope,
                generation = ++generationSeed,
                startedAt = Time.realtimeSinceStartup
            };
            pendingPanels[path] = pending;
            if (scope != null)
                pending.cancellation = scope.Token.Register(() => CancelPending(path, pending));

            _ = CreatePanel(info, pending);

            BasePanel panel = await pending.completion.Task;
            return ValidateResult(path, panel, panelType, scope);
        }

        private async Task CreatePanel(UILoadInfoAttribute info, PendingPanel pending)
        {
            string path = info.loadPath;
            GameObject instance = null;
            AssetLease<GameObject> prefabLease = null;

            try
            {
                Transform parent = GetLayerFather(info.ui_Layer);
                if (parent == null)
                {
                    Init();
                    parent = GetLayerFather(info.ui_Layer);
                }
                if (parent == null) throw new InvalidOperationException("UI 层级不存在：" + info.ui_Layer);
                if (!parent.gameObject.activeSelf) parent.gameObject.SetActive(true);

                bool fromPool = info.pool && panelPool.TryTake(path, out instance);
                if (!fromPool)
                {
                    // 作用域取消已通过 CancelPending 转发。只有真实资源请求需要取消源。
                    if (!IsPendingActive(path, pending)) return;
                    pending.requestCts = new CancellationTokenSource();
                    prefabLease = await UIPanelLoader.AcquireAsync(assetService, info, pending.requestCts.Token);
                    if (!IsPendingActive(path, pending) || pending.requestCts.IsCancellationRequested) return;

                    GameObject prefab = prefabLease?.Asset;
                    if (prefab == null) throw new InvalidOperationException("UI 资源加载失败：" + path);

                    instance = Instantiate(prefab, parent, false);
                    instancesCreated++;
                }

                BasePanel panel = UIPanelLoader.Prepare(instance, pending.panelType, parent, fromPool,
                    info.placement, this, gameServices, log);

                if (!IsPendingActive(path, pending)) return;

                if (prefabLease != null)
                {
                    AttachResourceLease(instance, prefabLease, path, panel);
                    prefabLease = null;
                }

                CanvasGroup group = panel.GetComponent<CanvasGroup>();
                if (group == null) group = panel.gameObject.AddComponent<CanvasGroup>();

                PanelRecord record = new PanelRecord
                {
                    path = path,
                    panelType = pending.panelType,
                    panel = panel,
                    scope = pending.scope,
                    state = PanelState.Open,
                    generation = pending.generation,
                    layer = info.ui_Layer,
                    order = info.order,
                    modal = info.modal,
                    pauseGame = info.pauseGame,
                    closeOnBack = info.closeOnBack,
                    pool = info.pool,
                    group = group,
                    initialInteractable = group.interactable,
                    initialBlocksRaycasts = group.blocksRaycasts,
                    loadMilliseconds = (Time.realtimeSinceStartup - pending.startedAt) * 1000.0
                };
                panelRecords[path] = record;
                SyncLegacyPanel(path);
                pendingPanels.Remove(path);

                // 从这里开始面板对象由记录和销毁回调接管，finally 不再重复 Destroy。
                instance = null;

                try
                {
                    layers.Add(record, log);
                    // 下层的 OnPause 可以同步关闭刚入栈的弹窗。失效记录不能继续申请凭据或执行 OnOpen。
                    if (!IsCurrent(record)) return;
                    UIPanelModality.Acquire(record, gameServices, log);
                    if (!IsCurrent(record)) return;
                }
                catch
                {
                    CloseRecord(record);
                    throw;
                }

                if (pending.scope != null)
                {
                    try
                    {
                        record.scopeCleanup = pending.scope.OwnCleanup(() => CloseIfCurrent(path, panel, record));
                    }
                    catch
                    {
                        CloseRecord(record);
                        throw;
                    }
                }

                if (!IsCurrent(record)) return;
                float openStartedAt = Time.realtimeSinceStartup;
                try
                {
                    panel.OnOpen(pending.panelArg);
                    // 已有模态层时先阻断射线，等面板完成初始化再通知最终的遮挡状态。
                    // OnOpen 可能自行关闭面板，或在回调中开关其他弹窗。
                    if (IsCurrent(record) && record.state == PanelState.Open)
                    {
                        record.openCompleted = true;
                        if (record.paused) UIPanelModality.NotifyPauseChanged(record, log);
                    }
                }
                catch (Exception e)
                {
                    log.LogException(e);
                    record.openMilliseconds = (Time.realtimeSinceStartup - openStartedAt) * 1000.0;
                    CloseRecord(record);
                    pending.completion.TrySetResult(null);
                    return;
                }
                record.openMilliseconds = (Time.realtimeSinceStartup - openStartedAt) * 1000.0;

                // OnOpen 内可能自关闭或重开；只有记录仍是当前实例且仍处于 Open 才算成功。
                if (!IsCurrent(record) || record.state != PanelState.Open)
                {
                    pending.completion.TrySetResult(null);
                    return;
                }

                pending.completion.TrySetResult(panel);
            }
            catch (OperationCanceledException)
            {
                // 关闭或作用域取消：等待者由 ClosePanel/CancelPending 结束。
            }
            catch (Exception e)
            {
                log.LogException(e);
            }
            finally
            {
                pending.cancellation.Dispose();
                pending.requestCts?.Dispose();
                prefabLease?.Dispose();
                if (instance != null)
                {
                    Destroy(instance);
                    instancesDestroyed++;
                }
                if (IsPendingActive(path, pending)) pendingPanels.Remove(path);
                pending.completion.TrySetResult(null);
            }
        }

        // 实例租约可能跨越多次开关。单独创建销毁回调，避免与首次打开的作用域、参数共用闭包。
        private void AttachResourceLease(GameObject instance, AssetLease<GameObject> lease, string path, BasePanel panel)
        {
            instance.AddComponent<PanelResourceLease>().Initialize(lease, () => OnPanelDestroyed(path, panel));
        }

        private BasePanel ValidateResult(string path, BasePanel panel, Type panelType, ILifetimeScope scope)
        {
            if (destroyed || panel == null) return null;
            if (scope != null && scope.Token.IsCancellationRequested) return null;
            if (!panelRecords.TryGetValue(path, out PanelRecord record) ||
                !ReferenceEquals(record.panel, panel) ||
                record.state != PanelState.Open)
                return null;

            if (panelType == null || !panelType.IsInstanceOfType(panel))
            {
                log.Error("[UIManager] 面板类型与请求不匹配：" + path);
                return null;
            }
            return panel;
        }

        private void CancelPending(string path, PendingPanel pending)
        {
            if (pending == null) return;
            pending.closed = true;
            if (pendingPanels.TryGetValue(path, out PendingPanel active) && ReferenceEquals(active, pending))
                pendingPanels.Remove(path);

            try { pending.requestCts?.Cancel(); }
            catch (Exception e) { log.LogException(e); }
            pending.completion.TrySetResult(null);
        }

        /// <summary>关闭已显示面板，并使尚未完成的打开请求返回 null。</summary>
        public void ClosePanel<T>() where T : BasePanel
        {
            ClosePanel(typeof(T));
        }

        /// <summary>按 Type 关闭面板；热更新代码使用此入口避免 AOT 泛型实例化。</summary>
        public void ClosePanel(Type panelType)
        {
            UILoadInfoAttribute info = registry.GetLoadInfo(panelType);
            if (info == null) throw new ArgumentException((panelType != null ? panelType.Name : "null") + " 必须标记 UILoadInfo 特性");
            string path = info.loadPath;

            if (pendingPanels.TryGetValue(path, out PendingPanel pending))
            {
                if (pending.panelType != panelType)
                {
                    log.Error("[UIManager] 关闭类型与正在加载的面板不匹配：" + path);
                    return;
                }
                CancelPending(path, pending);
            }

            if (!panelRecords.TryGetValue(path, out PanelRecord record)) return;
            if (record.panelType != panelType)
            {
                log.Error("[UIManager] 关闭类型与已打开面板不匹配：" + path);
                return;
            }
            CloseRecord(record);
        }

        public Task<bool> CloseAsync(UIPanelHandle handle)
        {
            if (handle == null || handle.owner != this) return Task.FromResult(false);

            if (pendingPanels.TryGetValue(handle.path, out PendingPanel pending) &&
                pending.generation == handle.generation)
            {
                CancelPending(handle.path, pending);
                return Task.FromResult(true);
            }

            if (!panelRecords.TryGetValue(handle.path, out PanelRecord record) ||
                record.generation != handle.generation)
                return Task.FromResult(false);

            CloseRecord(record);
            return Task.FromResult(true);
        }

        public bool CloseTop(E_UI_Layer layer)
        {
            PanelRecord record = layers.Top(layer);
            if (record == null) return false;
            CloseRecord(record);
            return true;
        }

        public int CloseAll(E_UI_Layer? layer = null)
        {
            List<PanelRecord> records = layers.Snapshot();
            int closed = 0;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                PanelRecord record = records[i];
                if (record == null) continue;
                if (layer.HasValue && record.layer != layer.Value) continue;
                if (!IsCurrent(record)) continue;
                CloseRecord(record);
                closed++;
            }
            return closed;
        }

        /// <summary>
        /// 返回键处理：Toast 不参与返回栈；顶层面板若 closeOnBack=false 则拦截，
        /// 不会越过它关闭更下层面板。
        /// </summary>
        public bool HandleBack()
        {
            if (destroyed) return false;

            PanelRecord record = layers.BackTarget();
            if (record == null || !record.closeOnBack) return false;
            CloseRecord(record);
            return true;
        }

        public IReadOnlyList<UIPanelHandle> GetOpenPanels(E_UI_Layer? layer = null)
        {
            var result = new List<UIPanelHandle>(panelRecords.Count);
            CopyOpenPanelsTo(result, layer);
            return result;
        }

        /// <summary>
        /// 按层序将已打开的面板句柄写入调用方列表，先清空原内容。主线程调用，可复用列表做高频查询。
        /// 同一代面板复用句柄，关闭再打开不会让之前的句柄重新生效。
        /// </summary>
        public void CopyOpenPanelsTo(List<UIPanelHandle> destination, E_UI_Layer? layer = null)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            layers.CopyHandles(this, destination, layer);
        }

        internal UIPanelState GetPanelState(string path, int generation)
        {
            if (destroyed) return UIPanelState.Closed;
            if (pendingPanels.TryGetValue(path, out PendingPanel pending) && pending.generation == generation)
                return UIPanelState.Loading;
            if (!panelRecords.TryGetValue(path, out PanelRecord record) || record.generation != generation)
                return UIPanelState.Closed;

            switch (record.state)
            {
                case PanelState.Open: return UIPanelState.Opened;
                case PanelState.Closing: return UIPanelState.Closing;
                default: return UIPanelState.Closed;
            }
        }

        internal BasePanel GetPanelForHandle(string path, int generation)
        {
            if (!panelRecords.TryGetValue(path, out PanelRecord record)) return null;
            if (record.generation != generation) return null;
            return record.state == PanelState.Open ? record.panel : null;
        }

        private void CloseIfCurrent(string path, BasePanel expected, PanelRecord record)
        {
            if (!panelRecords.TryGetValue(path, out PanelRecord current)) return;
            if (!ReferenceEquals(current, record) || !ReferenceEquals(record.panel, expected)) return;
            CloseRecord(record);
        }

        /// <summary>正常开关只同步一项。字段被替换时恢复原引用，条目数量异常时从管理器记录重建。</summary>
        private void SyncLegacyPanel(string path = null)
        {
            if (legacyPanelMirror == null)
            {
                legacyPanelMirror = panelDic != null && ReferenceEquals(panelDic.Comparer, EqualityComparer<string>.Default)
                    ? panelDic : new Dictionary<string, BasePanel>();
            }
            panelDic = legacyPanelMirror;
            if (path != null)
            {
                if (panelRecords.TryGetValue(path, out PanelRecord record)) legacyPanelMirror[path] = record.panel;
                else legacyPanelMirror.Remove(path);
            }
            if (legacyPanelMirror.Count == panelRecords.Count) return;
            legacyPanelMirror.Clear();
            foreach (var pair in panelRecords) legacyPanelMirror.Add(pair.Key, pair.Value.panel);
        }

        private void DetachRecord(PanelRecord record)
        {
            panelRecords.Remove(record.path);
            SyncLegacyPanel(record.path);
            record.DetachScope();
            layers.Remove(record);
            UIPanelModality.Release(record, log);
        }

        private void CloseRecord(PanelRecord record)
        {
            if (record == null) return;
            if (record.state == PanelState.Closing || record.state == PanelState.Closed) return;

            record.state = PanelState.Closing;
            DetachRecord(record);

            BasePanel panel = record.panel;
            if (panel == null)
            {
                record.state = PanelState.Closed;
                layers.RefreshBlocking(log);
                return;
            }

            try { panel.OnClose(); }
            catch (Exception e) { log.LogException(e); }
            finally
            {
                bool pooled = record.pool && panelPool.TryReturn(record, transform, maxPooledPerPath);
                try
                {
                    if (pooled) panel.DisposeOpenEvents();
                    else panel.DisposeEventScopes();
                }
                catch (Exception e) { log.LogException(e); }

                if (!pooled && panel != null)
                {
                    Destroy(panel.gameObject);
                    instancesDestroyed++;
                }
                record.state = PanelState.Closed;
                layers.RefreshBlocking(log);
            }
        }

        private void RemoveRecord(PanelRecord record)
        {
            if (record == null) return;
            DetachRecord(record);
            record.state = PanelState.Closed;
            layers.RefreshBlocking(log);
        }

        private void OnPanelDestroyed(string path, BasePanel panel)
        {
            if (!panelRecords.TryGetValue(path, out PanelRecord record)) return;
            if (!ReferenceEquals(record.panel, panel)) return;
            if (record.state == PanelState.Closing || record.state == PanelState.Closed) return;

            // 外部销毁也走一次 OnClose，保证业务的关闭逻辑不会因绕开 ClosePanel 而丢失。
            record.state = PanelState.Closing;
            DetachRecord(record);
            try { panel.OnClose(); }
            catch (Exception e) { log.LogException(e); }
            try { panel.DisposeEventScopes(); }
            catch (Exception e) { log.LogException(e); }
            record.state = PanelState.Closed;
            instancesDestroyed++;
            layers.RefreshBlocking(log);
            log.Warning("[UIManager] 面板被外部销毁，已从管理器移除：" + path);
        }

        private bool IsPendingActive(string path, PendingPanel pending)
        {
            return !destroyed &&
                   !pending.closed &&
                   pendingPanels.TryGetValue(path, out PendingPanel active) &&
                   ReferenceEquals(active, pending);
        }

        private bool IsCurrent(PanelRecord record)
        {
            return record != null &&
                   !destroyed &&
                   panelRecords.TryGetValue(record.path, out PanelRecord current) &&
                   ReferenceEquals(current, record);
        }

        private static bool ScopeMatches(ILifetimeScope left, ILifetimeScope right)
        {
            return ReferenceEquals(left, right);
        }

        /// <summary>注册面板类型。重复注册同一类型是幂等的，路径冲突保留原类型。</summary>
        public bool RegisterPanel(Type panelType)
        {
            return registry.TryRegister(panelType, log, out _);
        }

        /// <summary>扫描并注册热更新程序集内的面板，返回注册成功的类型数。</summary>
        public int RegisterPanels(Assembly assembly)
        {
            return registry.RegisterPanels(assembly, log);
        }

        /// <summary>
        /// 热更新卸载/重载前的收口：取消 pending、关闭所有面板、清空 Toast 队列与类型缓存。
        /// 调用方应在卸载旧程序集之前调用；之后用 RegisterPanels 注册新程序集。
        /// </summary>
        public void ResetForHotUpdate()
        {
            if (destroyed) return;

            while (toastQueue.Count > 0)
            {
                ToastRequest toast = toastQueue.Dequeue();
                try { toast.complete?.Invoke(null); }
                catch (Exception e) { log.LogException(e); }
            }

            List<PendingPanel> requests = new List<PendingPanel>(pendingPanels.Values);
            for (int i = 0; i < requests.Count; i++)
                CancelPending(requests[i].path, requests[i]);

            CloseAll();
            instancesDestroyed += panelPool.Clear(log);
            registry.Clear();
        }

        public void Shutdown()
        {
            if (destroyed) return;
            destroyed = true;
            DetachSettingsEvents();
            DetachOverlay();
            UnhookSceneLoaded();
            UnhookPipelineChanges();

            while (toastQueue.Count > 0)
            {
                ToastRequest toast = toastQueue.Dequeue();
                try { toast.complete?.Invoke(null); }
                catch (Exception e) { log.LogException(e); }
            }

            List<PendingPanel> requests = new List<PendingPanel>(pendingPanels.Values);
            pendingPanels.Clear();
            for (int i = 0; i < requests.Count; i++)
            {
                PendingPanel request = requests[i];
                if (request == null) continue;
                request.closed = true;
                try { request.requestCts?.Cancel(); }
                catch (Exception e) { log.LogException(e); }
                request.completion.TrySetResult(null);
                try { request.cancellation.Dispose(); }
                catch (Exception) { /* 取消登记已失效时无需处理。 */ }
            }

            List<PanelRecord> records = new List<PanelRecord>(panelRecords.Values);
            panelRecords.Clear();
            SyncLegacyPanel();
            layers.Clear();
            registry.Clear();

            for (int i = 0; i < records.Count; i++)
            {
                PanelRecord record = records[i];
                if (record == null) continue;
                record.state = PanelState.Closing;
                record.DetachScope();
                UIPanelModality.Release(record, log);
                BasePanel panel = record.panel;
                if (panel == null)
                {
                    record.state = PanelState.Closed;
                    continue;
                }
                try { panel.OnClose(); }
                catch (Exception e) { log.LogException(e); }
                try { panel.DisposeEventScopes(); }
                catch (Exception e) { log.LogException(e); }
                Destroy(panel.gameObject);
                instancesDestroyed++;
                record.state = PanelState.Closed;
            }

            instancesDestroyed += panelPool.Clear(log);
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        /// <summary>
        /// 得到某一个已经显示的面板 方便外部使用
        /// </summary>
        public T GetPanel<T>() where T : BasePanel
        {
            return GetPanel(typeof(T)) as T;
        }

        /// <summary>按 Type 查询已打开面板；热更新代码使用此入口。</summary>
        public BasePanel GetPanel(Type panelType)
        {
            UILoadInfoAttribute info = registry.GetLoadInfo(panelType);
            if (info == null)
            {
                log.Error($"继承自BasePanel的类:({(panelType != null ? panelType.Name : "null")})必须标记UILoadInfo特性！！！");
                return null;
            }

            if (panelRecords.TryGetValue(info.loadPath, out PanelRecord record) &&
                record.panelType == panelType && record.state == PanelState.Open)
                return record.panel;
            return null;
        }

        /// <summary>
        /// 给控件添加自定义事件监听
        /// </summary>
        public static void AddCustomEventListener(UIBehaviour control, EventTriggerType type, UnityAction<BaseEventData> callBack)
        {
            EventTrigger trigger = control.gameObject.GetOrAddComponent<EventTrigger>();
            EventTrigger.Entry entry = new EventTrigger.Entry();
            entry.eventID = type;
            entry.callback.AddListener(callBack);
            trigger.triggers.Add(entry);
        }
    }
}
