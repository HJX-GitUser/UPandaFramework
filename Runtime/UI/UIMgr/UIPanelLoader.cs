using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace UPandaGF
{
    /// <summary>
    /// 负责预制体资源请求和新建、复用实例的装配。等待期间的取消与租约移交由 UIManager 统一处理。
    /// </summary>
    internal static class UIPanelLoader
    {
        internal static Task<AssetLease<GameObject>> AcquireAsync(IAssetService assets, UILoadInfoAttribute info,
            CancellationToken token)
        {
            if (assets == null)
                throw new InvalidOperationException("UIManager 尚未注入 IAssetService：请通过 GameServices/UPGameRoot 装配后再打开面板。");
            return assets.AcquireAsync<GameObject>(info.loadPath, info.loadMethod, token);
        }

        internal static BasePanel Prepare(GameObject instance, Type panelType, Transform parent, bool fromPool,
            UIPanelPlacement placement, UIManager owner, IGameServices gameServices, ILogService log)
        {
            BasePanel panel = null;
            if (fromPool)
            {
                // 激活会同步触发 OnEnable，须先准备本次打开的监听作用域。
                panel = GetOrAddPanelComponent(instance, panelType);
                panel.PrepareForReuse();
                instance.transform.SetParent(parent, false);
            }

            RectTransform rect = instance.transform as RectTransform;
            if (rect == null) throw new InvalidOperationException("UI 预制体根节点需要 RectTransform");

            // 默认隐藏的预制体在 inactive 状态下不会执行 Awake；先激活再绑定控件。
            if (!instance.activeSelf) instance.SetActive(true);
            ApplyPlacement(rect, placement);
            if (!fromPool) panel = GetOrAddPanelComponent(instance, panelType);
            panel.AttachManager(owner);
            panel.AttachServices(gameServices);
            InjectPanel(panel.gameObject, owner, gameServices, log);
            return panel;
        }

        private static void ApplyPlacement(RectTransform rect, UIPanelPlacement placement)
        {
            if (rect == null || placement == UIPanelPlacement.Preserve) return;

            rect.localPosition = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;

            if (placement == UIPanelPlacement.Window)
            {
                rect.anchoredPosition = Vector2.zero;
                return;
            }

            // FullScreen：保留旧行为，铺满所在层级。
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// 非泛型获取/添加面板组件。热更新程序集里的面板类型不能在 AOT 代码中调用
        /// <c>AddComponent&lt;T&gt;</c>，必须走 Type 重载。
        /// </summary>
        private static BasePanel GetOrAddPanelComponent(GameObject instance, Type panelType)
        {
            if (instance == null || panelType == null)
                throw new ArgumentNullException(panelType == null ? nameof(panelType) : nameof(instance));

            using (UnityEngine.Pool.ListPool<BasePanel>.Get(out var attached))
            {
                instance.GetComponents(attached);
                if (attached.Count > 1)
                    throw new InvalidOperationException("UI 预制体根节点只能挂载一个 BasePanel：" + instance.name);
                if (attached.Count == 1)
                {
                    BasePanel existing = attached[0];
                    if (existing.GetType() != panelType)
                        throw new InvalidOperationException("UI 预制体已挂载其他 BasePanel 类型：" + existing.GetType().Name);
                    return existing;
                }
            }

            Component component = instance.GetComponent(panelType);
            if (component == null) component = instance.AddComponent(panelType);
            BasePanel panel = component as BasePanel;
            if (panel == null)
                throw new InvalidOperationException("面板类型不是 BasePanel：" + panelType.FullName);
            return panel;
        }

        private static void InjectPanel(GameObject root, UIManager owner, IGameServices gameServices, ILogService log)
        {
            if (root == null) return;
            // 子组件注入时可以同步打开另一个面板，每次调用独占一份临时列表。
            using (UnityEngine.Pool.ListPool<MonoBehaviour>.Get(out var behaviours))
            {
                root.GetComponentsInChildren(true, behaviours);
                for (int i = 0; i < behaviours.Count; i++)
                {
                    MonoBehaviour behaviour = behaviours[i];
                    if (behaviour == null) continue;
                    try
                    {
                        if (gameServices != null && behaviour is IGameServicesConsumer servicesConsumer)
                            servicesConsumer.Configure(gameServices);
                        if (behaviour is IUIServiceConsumer uiConsumer)
                            uiConsumer.ConfigureUi(owner);
                    }
                    catch (Exception e)
                    {
                        log.LogException(e);
                    }
                }
            }
        }
    }
}
