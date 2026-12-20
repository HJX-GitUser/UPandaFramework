using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UPandaGF
{
    /// <summary>
    /// 单场景 Overlay 入口。只装配画布、UIManager 和资源接口，不启动 UPGameRoot 或创建 UI 相机。
    /// 持有方退出时调用 Dispose。场景直接卸载时，UIManager.OnDestroy 也会执行关闭流程。
    /// </summary>
    public sealed class StandaloneUI : IDisposable
    {
        public UIManager Manager { get; private set; }

        private StandaloneUI(UIManager manager) { Manager = manager; }

        /// <summary>在主线程为已加载场景创建独立画布。未提供资源服务时只使用 Resources。</summary>
        public static StandaloneUI Create(Scene scene, Vector2? referenceResolution = null,
            IAssetService assets = null, ILogService log = null, string name = "UPanda UI")
        {
            if (!scene.IsValid() || !scene.isLoaded)
                throw new ArgumentException("独立 UI 需要已加载的场景。", nameof(scene));
            Vector2 size = referenceResolution ?? new Vector2(1920, 1080);
            if (!(size.x > 0 && size.y > 0) || float.IsInfinity(size.x) || float.IsInfinity(size.y))
                throw new ArgumentOutOfRangeException(nameof(referenceResolution));

            var root = new GameObject(name, typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            try
            {
                if (root.scene != scene) SceneManager.MoveGameObjectToScene(root, scene);
                int layer = LayerMask.NameToLayer("UI");
                root.layer = layer >= 0 ? layer : 5;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = size;
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

                var manager = root.AddComponent<UIManager>();
                manager.Configure(assets ?? new AssetService(ResourcesLoader.Instance, null), log);
                // ResetCanvas 已补齐五层和事件系统。调用 Init 会额外创建相机。
                manager.ResetCanvas(canvas);
                return new StandaloneUI(manager);
            }
            catch
            {
                DestroyRoot(root);
                throw;
            }
        }

        public void Dispose()
        {
            var manager = Manager;
            Manager = null;
            if (manager == null) return;
            GameObject root = manager.gameObject;
            try { manager.Shutdown(); }
            finally { if (root != null) DestroyRoot(root); }
        }

        private static void DestroyRoot(GameObject root)
        {
            root.SetActive(false);
            if (Application.isPlaying) Object.Destroy(root);
            else Object.DestroyImmediate(root);
        }
    }
}
