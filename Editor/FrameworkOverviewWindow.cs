using System.IO;
using UnityEditor;
using UnityEngine;

namespace UPandaGF.GFEditor
{
    /// <summary>集中访问现有工具。在播放模式低频采集只读快照，不创建游戏对象。</summary>
    public sealed class FrameworkOverviewWindow : EditorWindow
    {
        private FrameworkDiagnosticsSnapshot snapshot;
        private double nextSample;
        private bool frozen;
        private Vector2 scroll;

        [MenuItem("UPandaGF/框架/运行总览", false, 1)]
        public static void Open()
        {
            var window = GetWindow<FrameworkOverviewWindow>("UPanda 总览");
            window.minSize = new Vector2(420, 320);
            window.RefreshSnapshot();
        }

        private void OnInspectorUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                if (snapshot != null) { snapshot = null; Repaint(); }
                return;
            }
            if (!frozen && EditorApplication.timeSinceStartup >= nextSample) RefreshSnapshot();
        }

        private void RefreshSnapshot()
        {
            snapshot = EditorApplication.isPlaying ? FrameworkDiagnostics.CaptureRunning() : null;
            nextSample = EditorApplication.timeSinceStartup + 0.5;
            Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("校验启动配置", EditorStyles.toolbarButton))
                    EditorApplication.ExecuteMenuItem("UPandaGF/框架/校验启动配置");
                if (GUILayout.Button("校验面板", EditorStyles.toolbarButton)) UIPanelValidator.ValidateFromMenu();
                if (GUILayout.Button("事件订阅", EditorStyles.toolbarButton))
                    EditorApplication.ExecuteMenuItem("UPandaGF/Runtime/事件系统/事件调试窗口");
                if (GUILayout.Button("日志诊断", EditorStyles.toolbarButton))
                    EditorApplication.ExecuteMenuItem("UPandaGF/日志系统/日志系统诊断");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("面板脚本")) EditorApplication.ExecuteMenuItem("UPandaGF/UI/面板脚本生成器");
                if (GUILayout.Button("服务安装器")) CreateInstaller();
                if (GUILayout.Button("流程状态")) CreateState();
            }
            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("进入播放模式后，可检查启动步骤、资源引用和当前面板。", MessageType.Info);
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                frozen = GUILayout.Toggle(frozen, "冻结快照");
                if (GUILayout.Button("立即刷新", GUILayout.Width(92))) RefreshSnapshot();
            }
            var data = snapshot;
            if (data == null || data.FrameworkState == "NotCreated")
            {
                EditorGUILayout.HelpBox("尚未找到已激活的 UPGameRoot 或 UIManager。", MessageType.Info);
                return;
            }
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                EditorGUILayout.LabelField(data.FrameworkState, EditorStyles.boldLabel);
                if (!string.IsNullOrEmpty(data.InitializationError))
                    EditorGUILayout.HelpBox(data.InitializationError, MessageType.Error);
                if (data.FrameworkState != "StandaloneUI")
                {
                    EditorGUILayout.LabelField($"启动步骤合计  {data.TotalStartupMilliseconds} ms", EditorStyles.boldLabel);
                    foreach (var step in data.StartupSteps)
                        EditorGUILayout.LabelField(step.Name, $"{step.Milliseconds} ms  {(step.Completed ? "完成" : "中止")}");
                    foreach (var module in data.Modules)
                        if (!string.IsNullOrEmpty(module.Detail)) EditorGUILayout.LabelField(module.Name, module.Detail);
                }
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("资源和生命周期", EditorStyles.boldLabel);
                var res = data.Resources;
                EditorGUILayout.LabelField("Resources 全局缓存", $"条目 {res.CachedEntries}   加载中 {res.LoadingEntries}   引用 {res.TotalReferences}   空闲 {res.ZeroReferenceEntries}");
                if (data.FrameworkState != "StandaloneUI")
                {
                    var ab = data.AssetBundles;
                    EditorGUILayout.LabelField("AssetBundle", $"已加载 {ab.LoadedBundles}   租约 {ab.LeasePins}   旧接口 {ab.LegacyPins}");
                    EditorGUILayout.LabelField("AB 加载中", $"包 {ab.PendingBundles}   资源 {ab.PendingAssets}   等待回收 {ab.RetiringBundles}");
                    EditorGUILayout.LabelField("场景", $"作用域 {data.SceneScopes}   登记 {data.SceneOwnedCount}   计时器 {data.TimerEntries}");
                }
                var ui = data.UI;
                if (ui == null) return;
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("面板栈与实例池", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"打开 {ui.OpenPanels}   加载 {ui.PendingPanels}   空闲 {ui.PooledPanels}   命中 {ui.PoolHits}   未命中 {ui.PoolMisses}");
                foreach (var panel in ui.Panels)
                {
                    EditorGUILayout.LabelField($"{panel.Layer}   {panel.Key}", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"代次 {panel.Generation}   {(panel.Paused ? "暂停" : "活跃")}   加载 {panel.LoadMilliseconds:F2} ms   打开 {panel.OpenMilliseconds:F2} ms");
                }
                foreach (var entry in ui.Pool) EditorGUILayout.LabelField($"池内 {entry.Count}   {entry.Key}");
            }
        }

        [MenuItem("UPandaGF/框架/创建脚本/服务安装器")]
        private static void CreateInstaller() => CreateScript("ServiceInstaller");

        [MenuItem("UPandaGF/框架/创建脚本/流程状态")]
        private static void CreateState() => CreateScript("FlowState");

        private static void CreateScript(string name)
        {
            // Unity 的模板 API 从磁盘读取文件。UPM 虚拟路径需要先映射到包缓存的真实目录。
            string script = AssetDatabase.GUIDToAssetPath("95b782e8a89e4db899f43ca3062e225a");
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(script);
            string folder = package != null ? Path.Combine(package.resolvedPath, "Editor") : Path.GetDirectoryName(script);
            string path = Path.Combine(folder, name + ".txt");
            if (!File.Exists(path)) throw new FileNotFoundException("找不到 UPanda 脚本模板", path);
            ProjectWindowUtil.CreateScriptAssetFromTemplateFile(path, name + ".cs");
        }
    }
}
