using UnityEngine;

namespace UPandaGF
{
    /// <summary>显示帧率和控制台入口。日志初始化由 UPGameRoot 统一负责。</summary>
    public class DebugerInit : MonoBehaviour
    {
        [Header("显示FPS")]
        [Tooltip("仅编辑器模式下可以显示")]
        public bool showFPS = false;

        private readonly FrameRateCounter frameRate = new FrameRateCounter(0.5f);
        private UPGameRoot root;
        private bool DebugEnabled => root != null && root.IsInited && root.DebugConsoleAllowed;
        private bool wasShowingFps;
        GUIStyle mStyle;
        Rect rect = new Rect(0, 0, 500, 300);
        Rect buttonRect = new Rect(0, 0, 200, 50);

        void Awake()
        {
            root = GetComponentInParent<UPGameRoot>(true);
            mStyle = new GUIStyle();
            mStyle.alignment = TextAnchor.UpperLeft;
            mStyle.normal.background = null;
            mStyle.fontSize = 35;
            mStyle.normal.textColor = Color.white;
#if !UNITY_EDITOR
            showFPS = false;
#endif
        }

        void Update()
        {
            bool show = showFPS || DebugEnabled;
            if (show && !wasShowingFps) frameRate.Reset();
            wasShowingFps = show;
            // 用 unscaledDeltaTime：设置面板 pauseGame 会把 timeScale 设为 0，
            // 用 Time.deltaTime 时 deltaTime 会衰减到 0，FPS 会被算成无穷大。
            if (show) frameRate.Tick(Time.unscaledDeltaTime);
        }

        void OnGUI()
        {
            bool debugModelEnabled = DebugEnabled;
            if (!showFPS && !debugModelEnabled) return;

            float fps = frameRate.Fps;
            string text = string.Format(" FPS:{0:N0} ", fps);
            if (debugModelEnabled)
            {
                if (root.logConsole != null && !root.logConsole.IsVisible)
                {
                    if (GUI.Button(buttonRect, text))
                    {
                        root.logConsole.Show();
                    }
                }
            }
            else
            {
                GUI.Label(rect, text, mStyle);
            }
        }
    }
}

