using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace UPandaGF
{

public class LogListenerManager : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] public GameObject logPanel;
    [SerializeField] public Text logText;  // 使用标准Text组件
    [SerializeField] public ScrollRect logScrollRect;
    [SerializeField] public InputField filterInput;
    [SerializeField] public Toggle autoScrollToggle;
    [SerializeField] public Button clearButton;
    [SerializeField] public Button saveButton;
    [SerializeField] public Button closeButton;
    [SerializeField] public Text statusText;
    [SerializeField] public Button copyButton;
    [SerializeField] public Button exportButton;

    [Header("Filter Toggles")]
    [SerializeField] public Toggle infoToggle;
    [SerializeField] public Toggle warningToggle;
    [SerializeField] public Toggle errorToggle;
    [SerializeField] public Toggle exceptionToggle;

    [Header("Display Settings")]
    [Min(1)] public int maximumQueuedLogs = 4096;
    [Min(1)] public int logsPerFrame = 128;
    [SerializeField] public int maxLogLines = 1000;
    [SerializeField] public int maxDisplayLines = 500;  // 实际显示的行数
    [SerializeField] public float updateInterval = 0.1f;
    [SerializeField] public bool showOnError = true;
    [SerializeField] public bool autoStart = true;
    [SerializeField] public string[] filterKeywords = new string[0];
    [SerializeField] public Font logFont;
    [SerializeField] public int fontSize = 14;

    [Header("Colors")]
    [SerializeField] public Color infoColor = Color.white;
    [SerializeField] public Color warningColor = Color.yellow;
    [SerializeField] public Color errorColor = Color.red;
    [SerializeField] public Color exceptionColor = new Color(1f, 0.5f, 0f);
    [SerializeField] public Color timestampColor = new Color(0.6f, 0.8f, 1f, 0.8f);

    [Header("UI Settings")]
    [SerializeField] public KeyCode toggleKey = KeyCode.F12;
    [SerializeField] public bool ctrlRequired = true;
    [SerializeField] public float panelOpacity = 0.95f;

    // 限制单条原文与整段显示文本，避免单个 uGUI Text 超过网格顶点上限。
    private const int MaxDisplayCharacters = 15000;
    private readonly Queue<LogEntry> logQueue = new Queue<LogEntry>();
    private readonly List<LogEntry> logEntries = new List<LogEntry>();
    private readonly List<string> visibleLines = new List<string>();
    private readonly StringBuilder logContent = new StringBuilder();
#if UNITY_WEBGL && !UNITY_EDITOR
    private Coroutine cooperativeReader;
#else
    private Thread logThread;
#endif
    private volatile StreamReader activeReader;
    private string logFilePath;
    private int currentLineCount;
    private long droppedCount;
    private float lastUpdateTime, lastStatusTime;
    private bool needsUpdate;
    private System.DateTime lastLogTime = System.DateTime.Now;

    public int PendingCount { get { lock (logQueue) return logQueue.Count; } }
    public long DroppedCount { get { lock (logQueue) return droppedCount; } }

#if ENABLE_INPUT_SYSTEM
    private KeyCode cachedKeyCode;
    private Key cachedKey;
#endif

    // 日志类型过滤器
    private bool showInfo = true;
    private bool showWarning = true;
    private bool showError = true;
    private bool showException = true;

    public CanvasGroup canvasGroup;

    private bool HasSeparatePanel => logPanel != null && !transform.IsChildOf(logPanel.transform);

    private void SetEnable(bool isEnable)
    {
        // 生成的预制体把面板和管理器放在同一对象上，停用它会使快捷键永久失效。
        if (HasSeparatePanel)
        {
            logPanel.SetActive(isEnable);
            return;
        }

        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = isEnable ? 1f : 0f;
        canvasGroup.interactable = isEnable;
        canvasGroup.blocksRaycasts = isEnable;
    }

    private sealed class LogEntry
    {
        public string text;
        public string rawText;
        public string stackInfo;
        public LogType type;
        public System.DateTime time;
        public bool fromFile;
    }

    private static LogListenerManager instance;
    public static LogListenerManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<LogListenerManager>();
                if (instance == null)
                {
                    GameObject obj = new GameObject("LogListenerManager");
                    instance = obj.AddComponent<LogListenerManager>();
                }
            }
            return instance;
        }
    }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
            // 嵌在宿主 Canvas 中的面板跟随场景销毁。
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
        }
        else if (instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Initialize();
    }

    private void Start()
    {
        SetupUIEvents();

        if (autoStart && activeReader == null)
        {
            AutoDetectLogFile();

            if (!string.IsNullOrEmpty(logFilePath) && File.Exists(logFilePath))
            {
                StartListening();
            }
        }

        // 初始化日志字体
        if (logFont != null && logText != null)
        {
            logText.font = logFont;
        }

        UpdateStatus("日志监听器已初始化");
        SetEnable(false);
    }

    private void Initialize()
    {
        Application.logMessageReceived += HandleUnityLog;

        // 获取日志文件路径
        logFilePath = GetLogFilePath();

        // 写入初始化日志
        WriteInitialLog();
    }

    private void SetupUIEvents()
    {
        if (clearButton != null)
        {
            clearButton.onClick.RemoveAllListeners();
            clearButton.onClick.AddListener(ClearLogs);
        }

        if (saveButton != null)
        {
            saveButton.onClick.RemoveAllListeners();
            saveButton.onClick.AddListener(SaveLogs);
        }

        if (copyButton != null)
        {
            copyButton.onClick.RemoveAllListeners();
            copyButton.onClick.AddListener(CopyLogsToClipboard);
        }

        if (exportButton != null)
        {
            exportButton.onClick.RemoveAllListeners();
            exportButton.onClick.AddListener(ExportLogs);
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(TogglePanel);
        }

        if (filterInput != null)
        {
            filterInput.onValueChanged.RemoveAllListeners();
            filterInput.onValueChanged.AddListener(OnFilterChanged);
        }

        if (infoToggle != null)
        {
            infoToggle.onValueChanged.RemoveAllListeners();
            infoToggle.onValueChanged.AddListener(value => {
                showInfo = value;
                needsUpdate = true;
            });
        }

        if (warningToggle != null)
        {
            warningToggle.onValueChanged.RemoveAllListeners();
            warningToggle.onValueChanged.AddListener(value => {
                showWarning = value;
                needsUpdate = true;
            });
        }

        if (errorToggle != null)
        {
            errorToggle.onValueChanged.RemoveAllListeners();
            errorToggle.onValueChanged.AddListener(value => {
                showError = value;
                needsUpdate = true;
            });
        }

        if (exceptionToggle != null)
        {
            exceptionToggle.onValueChanged.RemoveAllListeners();
            exceptionToggle.onValueChanged.AddListener(value => {
                showException = value;
                needsUpdate = true;
            });
        }

        if (autoScrollToggle != null && autoScrollToggle.isOn && logScrollRect != null)
        {
            logScrollRect.onValueChanged.AddListener((Vector2 pos) => {
                autoScrollToggle.isOn = Mathf.Approximately(pos.y, 0f);
            });
        }
    }

    private void Update()
    {
        if (TogglePressed()) TogglePanel();

        // 消费预算不受 UI 刷新频率、暂停状态、面板可见性或 Text 绑定影响。
        DrainPending();
        float now = Time.unscaledTime;
        if (needsUpdate && logText != null && IsPanelVisible && now - lastUpdateTime >= updateInterval)
        {
            UpdateLogDisplay();
            lastUpdateTime = now;
            needsUpdate = false;
        }

        if (now - lastStatusTime >= 1f && IsPanelVisible)
        {
            UpdateStatusDisplay();
            lastStatusTime = now;
        }
    }

    private bool TogglePressed()
    {
        if (toggleKey == KeyCode.None) return false;
#if ENABLE_INPUT_SYSTEM
        if (toggleKey != cachedKeyCode)
        {
            cachedKeyCode = toggleKey;
            cachedKey = ToKeyboardKey(toggleKey);
        }
        if (cachedKey != Key.None)
        {
            var keyboard = Keyboard.current;
            return keyboard != null && (!ctrlRequired || keyboard.ctrlKey.isPressed)
                && keyboard[cachedKey].wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return (!ctrlRequired || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            && Input.GetKeyDown(toggleKey);
#else
        return false;
#endif
    }

#if ENABLE_INPUT_SYSTEM
    // 兼容预制体已有的 KeyCode。只在更改快捷键时解析枚举，诊断程序集无需反向依赖 Core。
    private static Key ToKeyboardKey(KeyCode code)
    {
        // Input System 主键盘数字从 1 起，0 排在 9 之后。
        if (code == KeyCode.Alpha0) return Key.Digit0;
        if (code >= KeyCode.Alpha1 && code <= KeyCode.Alpha9)
            return (Key)((int)Key.Digit1 + (int)(code - KeyCode.Alpha1));
        if (code >= KeyCode.Keypad0 && code <= KeyCode.Keypad9)
            return (Key)((int)Key.Numpad0 + (int)(code - KeyCode.Keypad0));
        switch (code)
        {
            case KeyCode.LeftControl: return Key.LeftCtrl;
            case KeyCode.RightControl: return Key.RightCtrl;
            case KeyCode.Return: return Key.Enter;
            case KeyCode.KeypadEnter: return Key.NumpadEnter;
            case KeyCode.KeypadDivide: return Key.NumpadDivide;
            case KeyCode.KeypadMultiply: return Key.NumpadMultiply;
            case KeyCode.KeypadPlus: return Key.NumpadPlus;
            case KeyCode.KeypadMinus: return Key.NumpadMinus;
            case KeyCode.KeypadPeriod: return Key.NumpadPeriod;
            case KeyCode.KeypadEquals: return Key.NumpadEquals;
            case KeyCode.Menu: return Key.ContextMenu;
            case KeyCode.Print: return Key.PrintScreen;
        }
        return System.Enum.IsDefined(typeof(KeyCode), code) &&
            System.Enum.TryParse(code.ToString(), true, out Key mapped) ? mapped : Key.None;
    }
#endif

    public void StartListening()
    {
        if (activeReader != null || string.IsNullOrEmpty(logFilePath)) return;

        try
        {
            if (!File.Exists(logFilePath))
            {
                string directory = Path.GetDirectoryName(logFilePath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(logFilePath, $"=== Log Started at {System.DateTime.Now:yyyy-MM-dd HH:mm:ss} ===\n");
            }

            var reader = new StreamReader(new FileStream(logFilePath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite), Encoding.UTF8);
            activeReader = reader;
#if UNITY_WEBGL && !UNITY_EDITOR
            cooperativeReader = StartCoroutine(ReadCooperatively(reader));
#else
            logThread = new Thread(() => ReadLogFile(reader)) { IsBackground = true, Name = "UPandaLogListener" };
            logThread.Start();
#endif
            UpdateStatus("正在监听日志...");
            AddLog("开始监听日志文件: " + logFilePath);
        }
        catch (System.Exception e)
        {
            activeReader?.Dispose();
            activeReader = null;
            AddLog($"启动监听失败: {e.Message}", LogType.Error);
        }
    }

    public void StopListening()
    {
        StreamReader previous;
        lock (logQueue)
        {
            previous = activeReader;
            if (previous == null) return;
            activeReader = null;
#if !UNITY_WEBGL || UNITY_EDITOR
            Monitor.PulseAll(logQueue);
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        if (cooperativeReader != null) StopCoroutine(cooperativeReader);
        cooperativeReader = null;
        previous.Dispose();
#else
        // 即便旧文件 I/O 延迟，旧线程也只拥有自己的 reader，不能继续投递或关闭新文件。
        if (logThread != null && logThread.IsAlive) logThread.Join(1000);
        logThread = null;
#endif
        UpdateStatus("已停止监听");
        AddLog("停止监听日志");
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    private IEnumerator ReadCooperatively(StreamReader reader)
    {
        while (ReadBatch(reader)) yield return null;
        reader.Dispose();
    }
#else
    private void ReadLogFile(StreamReader reader)
    {
        using (reader)
        {
            while (ReadBatch(reader))
            {
                // 等待期间释放锁，切换或销毁时主动唤醒，避免主线程等待完整轮询周期。
                lock (logQueue)
                {
                    if (reader == activeReader) Monitor.Wait(logQueue, 50);
                }
            }
        }
    }
#endif

    private bool ReadBatch(StreamReader reader)
    {
        try
        {
            int budget = System.Math.Max(1, logsPerFrame);
            for (int i = 0; i < budget && reader == activeReader; i++)
            {
                string line = reader.ReadLine();
                if (line == null) break;
                if (!string.IsNullOrWhiteSpace(line)) Enqueue(line, ParseLogType(line), null, reader);
            }
            return reader == activeReader;
        }
        catch (System.Exception e)
        {
            Enqueue($"[监听错误] {e.Message}", LogType.Exception, null, reader);
            lock (logQueue)
            {
                if (activeReader == reader) activeReader = null;
            }
            return false;
        }
    }

    private LogType ParseLogType(string line)
    {
        if (line.Contains("[ERROR]") || line.Contains("Error:"))
            return LogType.Error;
        else if (line.Contains("[WARN]") || line.Contains("Warning:"))
            return LogType.Warning;
        else if (line.Contains("[EXCEPTION]") || line.Contains("Exception:"))
            return LogType.Exception;
        else
            return LogType.Log;
    }

    private void HandleUnityLog(string logString, string stackTrace, LogType type)
    {
        Enqueue(logString, type, stackTrace);
        if (showOnError && (type == LogType.Error || type == LogType.Exception) && !IsPanelVisible)
        {
            SetEnable(true);
            AddLog("检测到错误，自动显示日志面板", LogType.Warning);
        }
    }

    public void AddLog(string message, LogType type = LogType.Log)
    {
        Enqueue(message, type, null);
    }

    // 可从工作线程调用。颜色、UI 与筛选都留给主线程，文件读取不持有队列锁。
    private void Enqueue(string message, LogType type, string stack, StreamReader source = null)
    {
        var entry = new LogEntry
        {
            rawText = Limit(message ?? string.Empty),
            stackInfo = Limit(stack),
            type = type,
            fromFile = source != null,
            time = System.DateTime.Now
        };
        lock (logQueue)
        {
            if (source != null && source != activeReader) return;
            int capacity = System.Math.Max(1, maximumQueuedLogs);
            while (logQueue.Count >= capacity)
            {
                logQueue.Dequeue();
                droppedCount++;
            }
            logQueue.Enqueue(entry);
        }
    }

    private static string Limit(string text) => text == null || text.Length <= MaxDisplayCharacters
        ? text : text.Substring(0, MaxDisplayCharacters - 1) + "…";

    private void DrainPending()
    {
        lock (logQueue)
        {
            int count = System.Math.Min(logQueue.Count, System.Math.Max(1, logsPerFrame));
            if (count == 0) return;
            for (int i = 0; i < count; i++) logEntries.Add(logQueue.Dequeue());
            currentLineCount += count;
        }

        lastLogTime = logEntries[logEntries.Count - 1].time;
        int excess = logEntries.Count - System.Math.Max(1, maxLogLines);
        if (excess > 0) logEntries.RemoveRange(0, excess);
        needsUpdate = true;
    }

    private string GetLogTypeString(LogType type)
    {
        switch (type)
        {
            case LogType.Log: return "INFO";
            case LogType.Warning: return "WARN";
            case LogType.Error: return "ERROR";
            case LogType.Exception: return "EXCEPTION";
            case LogType.Assert: return "ASSERT";
            default: return "UNKNOWN";
        }
    }

    private void UpdateLogDisplay()
    {
        // 从最新消息开始挑选，筛选条件变化时可用已有历史重绘，不必等待下一条日志。
        visibleLines.Clear();
        int remaining = MaxDisplayCharacters;
        for (int i = logEntries.Count - 1; i >= 0 && visibleLines.Count < maxDisplayLines; i--)
        {
            var entry = logEntries[i];
            if (!ShouldDisplayEntry(entry)) continue;
            string line = ApplyColor(entry);
            int size = line.Length + System.Environment.NewLine.Length;
            if (size > remaining)
            {
                if (visibleLines.Count == 0) visibleLines.Add(Limit(entry.rawText));
                break;
            }
            visibleLines.Add(line);
            remaining -= size;
        }

        logContent.Clear();
        for (int i = visibleLines.Count - 1; i >= 0; i--) logContent.AppendLine(visibleLines[i]);
        logText.text = logContent.ToString();

        if (autoScrollToggle != null && autoScrollToggle.isOn && logScrollRect != null)
        {
            Canvas.ForceUpdateCanvases();
            logScrollRect.verticalNormalizedPosition = 0f;
        }
    }

    private bool ShouldDisplayEntry(LogEntry entry)
    {
        if (string.IsNullOrEmpty(entry.rawText)) return false;
        switch (entry.type)
        {
            case LogType.Log: if (!showInfo) return false; break;
            case LogType.Warning: if (!showWarning) return false; break;
            case LogType.Error:
            case LogType.Assert: if (!showError) return false; break;
            case LogType.Exception: if (!showException) return false; break;
        }

        string filter = filterInput != null ? filterInput.text : null;
        if (!string.IsNullOrEmpty(filter) &&
            entry.rawText.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0) return false;

        if (filterKeywords == null || filterKeywords.Length == 0) return true;
        foreach (var keyword in filterKeywords)
        {
            if (!string.IsNullOrEmpty(keyword) &&
                entry.rawText.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    private string ApplyColor(LogEntry entry)
    {
        if (entry.text != null) return entry.text;
        Color color = infoColor;
        switch (entry.type)
        {
            case LogType.Error:
            case LogType.Assert: color = errorColor; break;
            case LogType.Warning: color = warningColor; break;
            case LogType.Exception: color = exceptionColor; break;
        }

        string prefix = entry.fromFile ? string.Empty :
            $"[<color=#{ColorUtility.ToHtmlStringRGBA(timestampColor)}>{entry.time:HH:mm:ss.fff}</color>] [{GetLogTypeString(entry.type)}] ";
        string stack = string.IsNullOrEmpty(entry.stackInfo) ? string.Empty : "\n" + entry.stackInfo;
        entry.text = $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{prefix}{entry.rawText}</color>{stack}";
        return entry.text;
    }

    public void ClearLogs()
    {
        lock (logQueue)
        {
            logQueue.Clear();
            droppedCount = 0;
        }

        logEntries.Clear();
        visibleLines.Clear();
        logContent.Clear();
        currentLineCount = 0;
        if (logText != null) logText.text = "";
        UpdateStatus("日志已清空");
    }

    public void SaveLogs()
    {
        try
        {
            string logDir = Path.Combine(Application.persistentDataPath, "SavedLogs");
            if (!Directory.Exists(logDir))
            {
                Directory.CreateDirectory(logDir);
            }

            string savePath = Path.Combine(logDir, $"log_{System.DateTime.Now:yyyyMMdd_HHmmss}.txt");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"=== Log Export at {System.DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
            sb.AppendLine($"Total Entries: {logEntries.Count}");
            sb.AppendLine("=".PadRight(50, '='));

            foreach (var entry in logEntries)
            {
                string typeStr = GetLogTypeString(entry.type);
                string timestamp = entry.time.ToString("yyyy-MM-dd HH:mm:ss.fff");
                sb.AppendLine($"[{timestamp}] [{typeStr}] {entry.rawText}");
            }

            File.WriteAllText(savePath, sb.ToString());
            AddLog($"日志已保存到: {savePath}", LogType.Log);

            // 在编辑器中打开文件夹
#if UNITY_EDITOR
            UnityEditor.EditorUtility.RevealInFinder(savePath);
#endif
        }
        catch (System.Exception e)
        {
            AddLog($"保存日志失败: {e.Message}", LogType.Error);
        }
    }

    public void CopyLogsToClipboard()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (var entry in logEntries)
            {
                string typeStr = GetLogTypeString(entry.type);
                string timestamp = entry.time.ToString("HH:mm:ss");
                sb.AppendLine($"[{timestamp}] [{typeStr}] {entry.rawText}");
            }

            GUIUtility.systemCopyBuffer = sb.ToString();
            AddLog("日志已复制到剪贴板", LogType.Log);
        }
        catch (System.Exception e)
        {
            AddLog($"复制失败: {e.Message}", LogType.Error);
        }
    }

    public void ExportLogs()
    {
        SaveLogs(); // 目前与保存功能相同
    }

    public void TogglePanel()
    {
        bool show = !IsPanelVisible;
        SetEnable(show);
        if (show) needsUpdate = true;
        AddLog(show ? "日志面板已打开" : "日志面板已关闭");
    }

    private void UpdateStatusDisplay()
    {
        if (statusText != null)
        {
            string status = activeReader != null ? "监听中" : "已停止";
            string timeStr = lastLogTime.ToString("HH:mm:ss");
            statusText.text = $"状态: {status} | 日志: {currentLineCount} | 待处理: {PendingCount} | 丢弃: {DroppedCount} | 最后: {timeStr}";
        }
    }

    private void UpdateStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }
    }

    public void SetLogFilePath(string path)
    {
        StopListening();
        logFilePath = null;
        if (string.IsNullOrEmpty(path)) return;
        try { logFilePath = LogConfig.ResolveLogPath(path); }
        catch (System.Exception e)
        {
            AddLog($"监听路径无效: {e.Message}", LogType.Warning);
            return;
        }
        StartListening();
    }

    private void AutoDetectLogFile()
    {
        string detectedPath = GetLogFilePath();

        if (File.Exists(detectedPath))
        {
            logFilePath = detectedPath;
            UpdateStatus($"找到日志文件: {Path.GetFileName(detectedPath)}");
        }
        else
        {
            // 尝试其他可能的位置
            string[] possiblePaths =
            {
                Path.Combine(Application.persistentDataPath, "Player.log"),
                Path.Combine(Application.dataPath, "../Logs/Player.log"),
                Path.Combine(Application.dataPath, "../output_log.txt"),
                Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                          Application.companyName,
                          Application.productName,
                          "Player.log")
            };

            foreach (var path in possiblePaths)
            {
                if (File.Exists(path))
                {
                    logFilePath = path;
                    UpdateStatus($"找到日志文件: {Path.GetFileName(path)}");
                    return;
                }
            }

            UpdateStatus("未找到日志文件，将使用默认位置");
        }
    }

    private string GetLogFilePath()
    {
#if UNITY_EDITOR
        return Path.Combine(Application.dataPath, "../Logs/Player.log");
#elif UNITY_STANDALONE_WIN
            return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                               Application.companyName,
                               Application.productName,
                               "Player.log");
#elif UNITY_STANDALONE_OSX
            return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.Personal),
                               "Library/Logs/Unity",
                               Application.productName,
                               "Player.log");
#elif UNITY_ANDROID
            return Path.Combine(Application.persistentDataPath, "Player.log");
#elif UNITY_IOS
            return Path.Combine(Application.persistentDataPath, "Player.log");
#else
            return Path.Combine(Application.persistentDataPath, "Player.log");
#endif
    }

    private void WriteInitialLog()
    {
        string initialLog = $"\n=== Log Listener Started at {System.DateTime.Now:yyyy-MM-dd HH:mm:ss} ===";
        initialLog += $"\nUnity Version: {Application.unityVersion}";
        initialLog += $"\nPlatform: {Application.platform}";
        initialLog += $"\nProduct: {Application.productName}";
        initialLog += $"\nCompany: {Application.companyName}";
        initialLog += $"\nLog File: {logFilePath}";
        initialLog += $"\n========================================\n";

        AddLog(initialLog, LogType.Log);
    }

    private void OnFilterChanged(string filter)
    {
        needsUpdate = true;
    }

    private void OnDestroy()
    {
        Application.logMessageReceived -= HandleUnityLog;
        StopListening();
        if (instance == this) instance = null;
    }

    // 公开接口
    public void ShowPanel() { if (!IsPanelVisible) TogglePanel(); }
    public void HidePanel() { if (IsPanelVisible) TogglePanel(); }
    public bool IsPanelVisible => HasSeparatePanel ? logPanel.activeSelf : canvasGroup != null && canvasGroup.alpha > 0f;
    public int LogCount => currentLineCount;
    public string CurrentLogPath => logFilePath;

    // 静态方法，方便从其他地方调用
    public static void Log(string message) => Instance.AddLog(message, LogType.Log);
    public static void LogWarning(string message) => Instance.AddLog(message, LogType.Warning);
    public static void LogError(string message) => Instance.AddLog(message, LogType.Error);
    public static void LogException(string message) => Instance.AddLog(message, LogType.Exception);
}

}
