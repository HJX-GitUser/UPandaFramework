using UnityEngine;

namespace UPandaGF
{
    /// <summary>
    /// 把 <see cref="IInputService"/> 的 UI 上下文动作映射到 <see cref="UIFocusNavigator"/>：
    /// 方向键/摇杆移动焦点、Confirm 提交、Cancel 返回，并在按住方向时自动重复。
    /// <para>托管面板仅由当前返回栈顶接收输入，一次按键最多交给一个面板。
    /// 挂载后由 <see cref="IGameServicesConsumer.Configure"/> 注入输入服务。</para>
    /// <para>默认动作名：NavigateVertical/NavigateHorizontal（UI 上下文轴）、Confirm、Cancel。</para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("UPandaGF/UI/Focus Input Binder")]
    public sealed class UIFocusInputBinder : MonoBehaviour, IGameServicesConsumer
    {
        [Tooltip("要驱动的焦点导航器；留空则从自身/子节点查找。")]
        [SerializeField] private UIFocusNavigator navigator;
        [Tooltip("方向轴超过该阈值才算一次导航。")]
        [SerializeField] private float axisThreshold = 0.5f;
        [Tooltip("首次按住方向后，开始重复导航前的延迟（秒，unscaled）。")]
        [SerializeField] private float repeatDelay = 0.4f;
        [Tooltip("按住方向重复导航的间隔（秒，unscaled）。")]
        [SerializeField] private float repeatInterval = 0.12f;
        [SerializeField] private string verticalAction = "NavigateVertical";
        [SerializeField] private string horizontalAction = "NavigateHorizontal";
        [SerializeField] private string submitAction = "Confirm";
        [SerializeField] private string cancelAction = "Cancel";

        private IInputService input;
        private BasePanel panel;
        private Vector2 lastDirection;
        private float nextRepeatTime;

        /// <summary>由 UPGameRoot/GameServices 注入；未注入时 Update 不处理。</summary>
        public void Configure(IGameServices services)
        {
            input = services?.Input;
            if (navigator == null) ResolveNavigator();
            if (navigator != null) panel = navigator.GetComponentInParent<BasePanel>(true);
        }

        private void Awake() => ResolveNavigator();

        private void Update()
        {
            if (input == null || navigator == null || !navigator.isActiveAndEnabled ||
                (panel != null && !panel.CanReceiveFocusInput))
            {
                lastDirection = Vector2.zero;
                return;
            }

            bool cancel = input.GetButtonDown(cancelAction, InputContexts.UI);
            if (cancel || input.GetButtonDown(submitAction, InputContexts.UI))
            {
                if (panel != null && !panel.TryClaimFocusInput()) return;
                if (cancel) navigator.Cancel();
                else navigator.Submit();
                return;
            }

            float vertical = input.GetAxis(verticalAction, InputContexts.UI);
            float horizontal = input.GetAxis(horizontalAction, InputContexts.UI);
            var direction = new Vector2(
                Mathf.Abs(horizontal) >= axisThreshold ? Mathf.Sign(horizontal) : 0f,
                Mathf.Abs(vertical) >= axisThreshold ? Mathf.Sign(vertical) : 0f);

            if (direction == Vector2.zero)
            {
                lastDirection = Vector2.zero;
                return;
            }

            bool first = lastDirection == Vector2.zero || direction != lastDirection;
            if (!first && Time.unscaledTime < nextRepeatTime) return;
            if (panel != null && !panel.TryClaimFocusInput()) return;

            navigator.NavigateOrAdjust(direction);
            lastDirection = direction;
            nextRepeatTime = Time.unscaledTime + (first ? repeatDelay : repeatInterval);
        }

        private void ResolveNavigator()
        {
            if (navigator != null) return;
            navigator = GetComponent<UIFocusNavigator>();
            if (navigator == null) navigator = GetComponentInChildren<UIFocusNavigator>(true);
        }
    }
}
