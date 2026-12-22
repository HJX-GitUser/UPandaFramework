using UnityEngine;
using UnityEngine.EventSystems;

namespace UPandaGF
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    [AddComponentMenu("UPandaGF/UI/Virtual Input Control")]
    public sealed class VirtualInputControl : MonoBehaviour, IGameServicesConsumer,
        IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        [Tooltip("按钮使用 action，摇杆使用 horizontalAction 与 verticalAction。")]
        public bool joystick;
        public string context = InputContexts.Gameplay;
        public string action = "Jump";
        public string horizontalAction = "MoveHorizontal";
        public string verticalAction = "MoveVertical";
        [Range(0f, 0.95f)] public float deadZone = 0.1f;
        [Tooltip("可选摇杆柄，应为以父级中心为锚点的直接子节点。")]
        public RectTransform handle;

        private IVirtualInputService source;
        private IVirtualControl primary, vertical;
        private int? pointer;

        public void Configure(IGameServices services) => SetInput(services?.Input);

        public void SetInput(IInputService input)
        {
            Detach();
            source = input as IVirtualInputService;
            if (isActiveAndEnabled) Attach();
        }

        private void OnEnable() => Attach();
        private void OnDisable() => Detach();

        private void Attach()
        {
            if (source == null || !source.IsAvailable) return;
            primary = source.CreateVirtualControl(joystick ? horizontalAction : action, context);
            if (joystick) vertical = source.CreateVirtualControl(verticalAction, context);
        }

        private void Detach()
        {
            ResetInput();
            primary?.Dispose();
            vertical?.Dispose();
            primary = vertical = null;
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (joystick) eventData.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (primary == null || pointer.HasValue || eventData.button != PointerEventData.InputButton.Left) return;
            pointer = eventData.pointerId;
            if (vertical == null) primary.SetValue(1f);
            else OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (pointer != eventData.pointerId || vertical == null) return;
            var area = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, eventData.position,
                eventData.pressEventCamera, out var local)) return;
            float radius = Mathf.Min(area.rect.width, area.rect.height) * 0.5f;
            Vector2 position = radius > 0f ? Vector2.ClampMagnitude((local - area.rect.center) / radius, 1f) : Vector2.zero;
            if (handle != null) handle.anchoredPosition = position * radius;
            float magnitude = Mathf.InverseLerp(deadZone, 1f, position.magnitude);
            Vector2 output = position.normalized * magnitude;
            primary.SetValue(output.x);
            vertical.SetValue(output.y);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (pointer != eventData.pointerId) return;
            pointer = null;
            primary.SetValue(0f);
            vertical?.SetValue(0f);
            CenterHandle();
        }

        private void ResetInput()
        {
            pointer = null;
            primary?.Reset();
            vertical?.Reset();
            CenterHandle();
        }

        private void CenterHandle()
        {
            if (handle != null) handle.anchoredPosition = Vector2.zero;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ResetInput();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ResetInput();
        }
    }
}
