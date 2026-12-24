using System.Collections.Generic;

namespace UPandaGF
{
    /// <summary>主线程诊断快照；数值表示框架缓存与请求状态，不代表 Unity 原生资源内存。</summary>
    public sealed class FrameworkDiagnosticsSnapshot
    {
        public string FrameworkState { get; internal set; } = "NotCreated";
        public string CurrentStep { get; internal set; }
        public string InitializationError { get; internal set; }
        public long TotalStartupMilliseconds { get; internal set; }
        public readonly List<FrameworkModuleDiagnostic> Modules = new List<FrameworkModuleDiagnostic>();
        public readonly List<StartupStepMetric> StartupSteps = new List<StartupStepMetric>();
        public ResourceLoaderDiagnostics Resources { get; internal set; }
        public AssetBundleDiagnostics AssetBundles { get; internal set; }
        public int SceneScopes { get; internal set; }
        public int SceneOwnedCount { get; internal set; }
        public int TimerEntries { get; internal set; }
        public int PendingSceneRequests { get; internal set; }
        public int OpenPanels { get; internal set; }
        public int PendingPanels { get; internal set; }
        /// <summary>UI 面板状态表、加载/打开耗时与对象池统计。</summary>
        public UIDiagnosticsSnapshot UI { get; internal set; }
    }

    public static class FrameworkDiagnostics
    {
        /// <summary>只读取已激活对象。独立 UI 不会因查看诊断而隐式启动游戏根。</summary>
        public static FrameworkDiagnosticsSnapshot CaptureRunning()
        {
            var root = UnityEngine.Object.FindObjectOfType<UPGameRoot>();
            var snapshot = Capture(root);
            if (root != null) return snapshot;
            var ui = UnityEngine.Object.FindObjectOfType<UIManager>();
            if (ui != null)
            {
                snapshot.FrameworkState = "StandaloneUI";
                // 独立入口与主工程共用 ResourcesLoader。只采集已激活的全局加载器，
                // 避免调试窗口为自定义 IAssetService 凭空创建单例。
                var loader = UnityEngine.Object.FindObjectOfType<ResourcesLoader>();
                if (loader != null) snapshot.Resources = loader.GetDiagnostics();
                CaptureUI(snapshot, ui);
            }
            return snapshot;
        }

        public static FrameworkDiagnosticsSnapshot Capture(UPGameRoot root)
        {
            var snapshot = new FrameworkDiagnosticsSnapshot();
            if (root == null) return snapshot;
            snapshot.FrameworkState = root.State.ToString();
            snapshot.CurrentStep = root.CurrentStartupStep;
            snapshot.InitializationError = root.InitializationError?.Message;
            if (root.Lifecycle != null) snapshot.Modules.AddRange(root.Lifecycle.GetModuleDiagnostics());
            if (root.StartupMetrics != null)
            {
                snapshot.StartupSteps.AddRange(root.StartupMetrics);
                foreach (var step in root.StartupMetrics) snapshot.TotalStartupMilliseconds += step.Milliseconds;
            }

            var services = root.RuntimeServices;
            if (services != null)
            {
                if (services.ResourceLoader != null) snapshot.Resources = services.ResourceLoader.GetDiagnostics();
                snapshot.SceneScopes = services.SceneService.DiagnosticScopeCount;
                snapshot.SceneOwnedCount = services.SceneService.DiagnosticOwnedCount;
                snapshot.TimerEntries = services.TimerService.DiagnosticEntryCount;
                snapshot.PendingSceneRequests = services.SceneService.DiagnosticPendingRequestCount;
                snapshot.Modules.Add(new FrameworkModuleDiagnostic("SceneService",
                    services.SceneService.HasPendingRequests ? FrameworkModuleState.Running : FrameworkModuleState.Ready,
                    detail: $"作用域 {snapshot.SceneScopes} / 请求 {snapshot.PendingSceneRequests}"));
                snapshot.Modules.Add(new FrameworkModuleDiagnostic("GameFlow",
                    services.FlowController.Status == GameFlowStatus.Failed ? FrameworkModuleState.Failed : FrameworkModuleState.Ready,
                    detail: services.FlowController.Status + " / " + (services.FlowController.CurrentStateId ?? "未进入")));
                snapshot.Modules.Add(new FrameworkModuleDiagnostic("AppLifecycle", FrameworkModuleState.Ready,
                    detail: (services.AppLifecycleService.IsPaused ? "后台" : "前台") + " / " + (services.AppLifecycleService.IsFocused ? "有焦点" : "无焦点")));
            }

            var bundleLoader = root.AssetLoader != null ? root.AssetLoader.BundleLoader : null;
            if (bundleLoader != null) snapshot.AssetBundles = bundleLoader.GetDiagnostics();
            if (root.RootUIManager != null) CaptureUI(snapshot, root.RootUIManager);
            return snapshot;
        }

        private static void CaptureUI(FrameworkDiagnosticsSnapshot snapshot, UIManager ui)
        {
            snapshot.UI = ui.CaptureDiagnostics();
            snapshot.OpenPanels = snapshot.UI.OpenPanels;
            snapshot.PendingPanels = snapshot.UI.PendingPanels;
            snapshot.Modules.Add(new FrameworkModuleDiagnostic("UI",
                snapshot.UI.PendingPanels > 0 ? FrameworkModuleState.Running : FrameworkModuleState.Ready,
                detail: $"打开 {snapshot.UI.OpenPanels} / 加载 {snapshot.UI.PendingPanels} / 池 {snapshot.UI.PooledPanels}"));
        }
    }
}
