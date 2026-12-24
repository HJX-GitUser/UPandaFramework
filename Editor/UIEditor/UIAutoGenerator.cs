using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UPandaGF.GFEditor;

namespace UPandaGF
{
    /// <summary>生成脚本时识别到的一个 UI 控件。</summary>
    public sealed class UIAutoControl
    {
        public string TypeName;
        public string FieldName;
        public string GameObjectName;
        public UIAutoControlEvent Event;
    }

    public enum UIAutoControlEvent
    {
        None,
        Click,
        BoolChanged,
        FloatChanged,
        IntChanged,
        StringEndEdit
    }

    /// <summary>UI 面板脚本生成设置；与 EditorWindow 解耦，便于测试模板。</summary>
    public sealed class UIAutoGeneratorSettings
    {
        public string ScriptName = "UIWindow";
        public string NamespaceName = "Game.UI";
        public E_UI_Layer Layer = E_UI_Layer.Popup;
        public AssetLoadMethod LoadMethod = AssetLoadMethod.Resources;
        public string LoadPath = "UI/UIWindow";
        public UIPanelPlacement Placement = UIPanelPlacement.FullScreen;
        public bool Modal;
        public bool PauseGame;
        public bool CloseOnBack = true;
        public bool Pool;
        public int Order;
        public bool GenerateBindCode = true;
        public bool GenerateEventStubs = true;
    }

    /// <summary>
    /// 面板脚本生成器（UI-051 重写）。
    /// <para>生成 partial <see cref="BasePanel"/> 子类：UILoadInfo、控件字段、OnAwake 控件缓存、
    /// OnOpen/OnClose 模板与可选事件桩；使用 <c>TryGetControl</c> 按名称取控件，不依赖层级路径。</para>
    /// <para>不再使用 EditorApplication.update / 自动反射初始化，生成后不会残留编辑器回调；
    /// 组件由业务挂到预制体根节点，或由 UIManager 在打开时按 Type 添加。</para>
    /// </summary>
    public class UIAutoGenerator : EditorWindow
    {
        private const string MenuWindow = "UPandaGF/UI/面板脚本生成器";
        private const string MenuSelection = "GameObject/UPandaGF/UI/生成面板脚本";

        private static readonly HashSet<string> SupportedTypes = new HashSet<string>
        {
            "Image",
            "RawImage",
            "Text",
            "TextMeshProUGUI",
            "Button",
            "Toggle",
            "Slider",
            "Scrollbar",
            "ScrollRect",
            "InputField",
            "TMP_InputField",
            "Dropdown",
            "TMP_Dropdown",
            "ToggleGroup"
        };

        private static readonly HashSet<string> Keywords = new HashSet<string>
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
            "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
            "void", "volatile", "while", "value", "var"
        };

        private UIAutoGeneratorSettings settings = new UIAutoGeneratorSettings();
        private Vector2 scrollPos;
        private string detectedSummary = "尚未检测";

        [MenuItem(MenuWindow)]
        public static void ShowWindow()
        {
            GetWindow<UIAutoGenerator>("UI 面板脚本生成器");
        }

        [MenuItem(MenuSelection, false, 49)]
        private static void GenerateForSelection()
        {
            if (Selection.activeGameObject == null)
            {
                EditorUtility.DisplayDialog("生成面板脚本", "请先选择一个 UI 根节点。", "确定");
                return;
            }

            UIAutoGenerator generator = CreateInstance<UIAutoGenerator>();
            try { generator.GenerateScript(Selection.activeGameObject); }
            finally { DestroyImmediate(generator); }
        }

        private void OnGUI()
        {
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("UI 面板脚本生成器", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("业务脚本只创建一次。重新生成时只更新同名 .Bindings.cs 中的面板配置和控件绑定。",
                MessageType.Info);

            EditorGUILayout.Space(8);
            settings.ScriptName = EditorGUILayout.TextField("类名", settings.ScriptName);
            settings.NamespaceName = EditorGUILayout.TextField("命名空间", settings.NamespaceName);
            settings.Layer = (E_UI_Layer)EditorGUILayout.EnumPopup("UI 层级", settings.Layer);
            settings.LoadMethod = (AssetLoadMethod)EditorGUILayout.EnumPopup("加载方式", settings.LoadMethod);
            settings.LoadPath = EditorGUILayout.TextField("资源路径", settings.LoadPath);
            settings.Placement = (UIPanelPlacement)EditorGUILayout.EnumPopup("布局策略", settings.Placement);
            settings.Modal = EditorGUILayout.Toggle("模态", settings.Modal);
            settings.PauseGame = EditorGUILayout.Toggle("打开时暂停", settings.PauseGame);
            settings.CloseOnBack = EditorGUILayout.Toggle("可返回关闭", settings.CloseOnBack);
            settings.Pool = EditorGUILayout.Toggle("关闭后入池", settings.Pool);
            settings.Order = EditorGUILayout.IntField("同层排序", settings.Order);
            settings.GenerateBindCode = EditorGUILayout.Toggle("生成控件缓存", settings.GenerateBindCode);
            settings.GenerateEventStubs = EditorGUILayout.Toggle("自动绑定交互事件", settings.GenerateEventStubs);

            EditorGUILayout.Space(6);
            if (GUILayout.Button("扫描选中节点", GUILayout.Height(24)) && Selection.activeGameObject != null)
            {
                List<UIAutoControl> controls = CollectControls(Selection.activeGameObject);
                detectedSummary = controls.Count + " 个控件：" +
                                  string.Join(", ", controls.Select(c => c.GameObjectName + "(" + c.TypeName + ")").ToArray());
                if (string.IsNullOrEmpty(settings.LoadPath) || settings.LoadPath == "UI/UIWindow")
                    settings.LoadPath = DeriveLoadPath(Selection.activeGameObject, settings.LoadMethod);
            }
            EditorGUILayout.LabelField("检测结果", detectedSummary);

            EditorGUILayout.Space(8);
            if (GUILayout.Button("生成面板脚本", GUILayout.Height(36)))
            {
                if (Selection.activeGameObject == null)
                    EditorUtility.DisplayDialog("生成面板脚本", "请先选择一个 UI 根节点。", "确定");
                else
                    GenerateScript(Selection.activeGameObject);
            }

            EditorGUILayout.EndScrollView();
        }

        /// <summary>生成并保存脚本；保存成功返回 Assets 相对路径，取消/失败返回 null。</summary>
        public string GenerateScript(GameObject uiRoot)
        {
            if (uiRoot == null)
            {
                Debug.LogError("[UIAutoGenerator] UI 根节点为空。");
                return null;
            }
            if (!IsValidIdentifier(settings.ScriptName))
            {
                EditorUtility.DisplayDialog("生成面板脚本", "类名必须是合法 C# 标识符。", "确定");
                return null;
            }
            if (!string.IsNullOrEmpty(settings.NamespaceName) && !IsValidNamespace(settings.NamespaceName))
            {
                EditorUtility.DisplayDialog("生成面板脚本", "命名空间格式不合法。", "确定");
                return null;
            }

            if (string.IsNullOrEmpty(settings.LoadPath) || settings.LoadPath == "UI/UIWindow")
                settings.LoadPath = DeriveLoadPath(uiRoot, settings.LoadMethod);
            if (string.IsNullOrEmpty(settings.LoadPath))
            {
                EditorUtility.DisplayDialog("生成面板脚本", "请选择预制体或填写 AssetBundle 清单中的完整路径。", "确定");
                return null;
            }
            string directory = EditorUtility.OpenFolderPanel("选择面板脚本目录", Application.dataPath, "");
            if (string.IsNullOrEmpty(directory)) return null;
            string fullPath = Path.Combine(directory, settings.ScriptName + ".cs");
            if (!EditorDestructiveGuard.IsInsideAssets(fullPath))
            {
                EditorUtility.DisplayDialog("生成面板脚本", "请选择 Assets 内的目录。", "确定");
                return null;
            }
            bool created = !File.Exists(fullPath);
            try { WriteScripts(directory, settings, CollectControls(uiRoot)); }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("生成面板脚本失败", e.Message, "确定");
                return null;
            }

            string path = FileUtil.GetProjectRelativePath(fullPath.Replace('\\', '/'));
            string bindingPath = Path.ChangeExtension(path, "Bindings.cs").Replace('\\', '/');
            AssetDatabase.ImportAsset(bindingPath);
            if (created) AssetDatabase.ImportAsset(path);
            EditorUtility.DisplayDialog("生成面板脚本", (created ? "业务脚本已创建" : "已保留业务脚本") +
                "\n" + path + "\n\n控件绑定已生成\n" + bindingPath +
                "\n\n可在业务脚本中处理交互。请运行 UPandaGF/UI/校验面板配置。", "确定");
            return path;
        }

        // 事件入口按参数类型固定。增删控件或关闭自动监听时，已有业务实现仍有相应的 partial 声明。
        private static readonly string[] Hooks =
        {
            "OnButtonClick(string name)",
            "OnValueChanged(string name, bool value)",
            "OnValueChanged(string name, float value)",
            "OnValueChanged(string name, int value)",
            "OnEndEdit(string name, string value)"
        };

        /// <summary>无弹窗写入面板脚本。业务只创建一次，只允许更新本生成器为同一完整类名写出的绑定文件。</summary>
        public static void WriteScripts(string directory, UIAutoGeneratorSettings settings,
            IReadOnlyList<UIAutoControl> controls)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("请选择脚本目录。", nameof(directory));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (!IsValidIdentifier(settings.ScriptName) ||
                (!string.IsNullOrEmpty(settings.NamespaceName) && !IsValidNamespace(settings.NamespaceName)))
                throw new ArgumentException("面板类名或命名空间不合法。", nameof(settings));

            string business = Path.Combine(directory, settings.ScriptName + ".cs");
            string bindings = Path.Combine(directory, settings.ScriptName + ".Bindings.cs");
            // 两个目标都先核对，防止一个文件冲突时写出另一个孤立脚本。
            CheckTarget(business, Marker(settings, false));
            CheckTarget(bindings, Marker(settings, true));
            string generated = BuildBindingsContent(settings, controls);
            Directory.CreateDirectory(directory);
            if (!File.Exists(business)) CreateScript(business, BuildBusinessContent(settings));
            if (!File.Exists(bindings)) CreateScript(bindings, generated);
            else if (File.ReadAllText(bindings) != generated)
                File.WriteAllText(bindings, generated, new UTF8Encoding(false));
        }

        private static string Marker(UIAutoGeneratorSettings settings, bool bindings)
        {
            string type = string.IsNullOrEmpty(settings.NamespaceName) ? settings.ScriptName :
                settings.NamespaceName + "." + settings.ScriptName;
            return bindings ? "// <auto-generated by=\"UPandaGF.UI.Bindings\" type=\"" + type + "\" />" :
                "// <UPandaGF.UI.Panel type=\"" + type + "\" />";
        }

        private static void CheckTarget(string path, string marker)
        {
            if (Directory.Exists(path) || (File.Exists(path) && File.ReadLines(path).FirstOrDefault() != marker))
                throw new InvalidOperationException("同名文件缺少匹配的 UPanda 面板标记，已停止写入。\n" + path +
                    "\n请检查类名和命名空间，或选择其他输出目录。");
        }

        private static void CreateScript(string path, string content)
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                writer.Write(content);
        }

        /// <summary>业务模板只在首次生成时写入，控件变化不会改写本文件。</summary>
        public static string BuildBusinessContent(UIAutoGeneratorSettings settings)
        {
            var sb = BeginScript(settings, false, false, out string body);
            sb.AppendLine(body + "public override void OnOpen(object panelArg = null)");
            sb.AppendLine(body + "{");
            sb.AppendLine(body + "    BindOpenEvents();");
            sb.AppendLine(body + "    // 根据 panelArg 刷新显示。");
            sb.AppendLine(body + "}");
            sb.AppendLine();
            sb.AppendLine(body + "public override void OnClose()");
            sb.AppendLine(body + "{");
            sb.AppendLine(body + "    // 停止计时器或试听。OpenEvents 由框架清理。");
            sb.AppendLine(body + "}");
            if (settings.GenerateEventStubs)
            {
                sb.AppendLine();
                sb.AppendLine(body + "// name 是控件节点名。只保留需要的回调即可。");
                foreach (string signature in Hooks)
                    sb.AppendLine(body + "partial void " + signature + " { }");
            }
            return EndScript(sb, settings);
        }

        /// <summary>生成可独立刷新的面板特性、控件字段、缓存与本次打开的事件绑定。</summary>
        public static string BuildBindingsContent(UIAutoGeneratorSettings settings, IReadOnlyList<UIAutoControl> controls)
        {
            controls = controls ?? Array.Empty<UIAutoControl>();
            bool usesTmp = controls.Any(c => c.TypeName == "TextMeshProUGUI" ||
                c.TypeName == "TMP_InputField" || c.TypeName == "TMP_Dropdown");
            var sb = BeginScript(settings, true, usesTmp, out string body);
            foreach (var control in controls)
                sb.AppendLine(body + "[SerializeField] private " + control.TypeName + " " + control.FieldName + ";");

            if (settings.GenerateBindCode)
            {
                sb.AppendLine();
                sb.AppendLine(body + "protected override void OnAwake()");
                sb.AppendLine(body + "{");
                foreach (var control in controls)
                {
                    string name = Escape(control.GameObjectName);
                    sb.AppendLine(body + "    TryGetControl(\"" + name + "\", out " + control.FieldName + ");");
                    sb.AppendLine(body + "    if (" + control.FieldName + " == null)");
                    sb.AppendLine(body + "        Debug.LogError(\"[" + settings.ScriptName + "] 找不到控件 “" +
                                  name + "” (" + control.TypeName + ")\", this);");
                }
                sb.AppendLine(body + "}");
            }
            sb.AppendLine();
            sb.AppendLine(body + "private void BindOpenEvents()");
            sb.AppendLine(body + "{");
            if (settings.GenerateEventStubs)
            {
                foreach (var control in controls)
                {
                    string listener = BuildListener(control);
                    if (listener != null) sb.AppendLine(body + "    " + listener);
                }
            }
            sb.AppendLine(body + "}");
            sb.AppendLine();
            foreach (string signature in Hooks)
                sb.AppendLine(body + "partial void " + signature + ";");
            return EndScript(sb, settings);
        }

        private static StringBuilder BeginScript(UIAutoGeneratorSettings settings, bool bindings, bool usesTmp,
            out string body)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            var sb = new StringBuilder();
            sb.AppendLine(Marker(settings, bindings));
            sb.AppendLine(bindings ? "// 自动生成的控件绑定。重新生成时会更新本文件。" :
                "// 在此编写业务逻辑。请保留首行标记，重新生成时只更新同名 .Bindings.cs。");
            sb.AppendLine("using UPandaGF;");
            if (bindings)
            {
                sb.AppendLine("using UnityEngine;");
                sb.AppendLine("using UnityEngine.UI;");
                if (usesTmp) sb.AppendLine("using TMPro;");
            }
            sb.AppendLine();
            string indent = string.Empty;
            if (!string.IsNullOrEmpty(settings.NamespaceName))
            {
                sb.AppendLine("namespace " + settings.NamespaceName);
                sb.AppendLine("{");
                indent = "    ";
            }
            if (bindings) sb.AppendLine(indent + "[" + BuildLoadInfo(settings) + "]");
            sb.AppendLine(indent + "public partial class " + settings.ScriptName + (bindings ? "" : " : BasePanel"));
            sb.AppendLine(indent + "{");
            body = indent + "    ";
            return sb;
        }

        private static string EndScript(StringBuilder sb, UIAutoGeneratorSettings settings)
        {
            if (!string.IsNullOrEmpty(settings.NamespaceName)) sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        /// <summary>从选中节点收集可绑定控件；跳过嵌套的其它 BasePanel 子树。</summary>
        public static List<UIAutoControl> CollectControls(GameObject root, Action<string, string> duplicate = null)
        {
            var result = new List<UIAutoControl>();
            if (root == null) return result;
            var usedFields = new HashSet<string>();
            var seen = new HashSet<(string name, string type)>();
            var warned = new HashSet<(string name, string type)>();
            foreach (var component in root.GetComponentsInChildren<UIBehaviour>(true))
            {
                if (component == null) continue;
                var type = component.GetType();
                if ((type.Namespace != "UnityEngine.UI" && type.Namespace != "TMPro") ||
                    !SupportedTypes.Contains(type.Name)) continue;
                var owner = component.GetComponentInParent<BasePanel>(true);
                if (owner != null && owner.gameObject != root) continue;

                string name = component.gameObject.name;
                var key = (name, type.Name);
                var interaction = ResolveEvent(type.Name);
                if (!seen.Add(key))
                {
                    if (interaction != UIAutoControlEvent.None && duplicate != null && warned.Add(key))
                        duplicate(name, type.Name);
                    continue;
                }
                result.Add(new UIAutoControl
                {
                    TypeName = type.Name,
                    GameObjectName = name,
                    FieldName = BuildFieldName(name, type.Name, usedFields),
                    Event = interaction
                });
            }
            return result;
        }

        private static string BuildLoadInfo(UIAutoGeneratorSettings settings)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("UILoadInfo(E_UI_Layer.").Append(settings.Layer)
              .Append(", AssetLoadMethod.").Append(settings.LoadMethod)
              .Append(", \"").Append(Escape(settings.LoadPath)).Append("\"");
            if (settings.Placement != UIPanelPlacement.FullScreen)
                sb.Append(", placement = UIPanelPlacement.").Append(settings.Placement);
            if (settings.Modal) sb.Append(", modal = true");
            if (settings.PauseGame) sb.Append(", pauseGame = true");
            if (!settings.CloseOnBack) sb.Append(", closeOnBack = false");
            if (settings.Pool) sb.Append(", pool = true");
            if (settings.Order != 0) sb.Append(", order = ").Append(settings.Order);
            sb.Append(")");
            return sb.ToString();
        }

        private static string BuildListener(UIAutoControl control)
        {
            if (control.Event == UIAutoControlEvent.None) return null;
            string name = "\"" + Escape(control.GameObjectName) + "\"";
            string callback;
            switch (control.Event)
            {
                case UIAutoControlEvent.Click: callback = "() => OnButtonClick(" + name + ")"; break;
                case UIAutoControlEvent.StringEndEdit: callback = "value => OnEndEdit(" + name + ", value)"; break;
                default: callback = "value => OnValueChanged(" + name + ", value)"; break;
            }
            return "if (" + control.FieldName + " != null) OpenEvents.Listen(" +
                   control.FieldName + "." + GetUnityEventName(control.Event) + ", " + callback + ");";
        }

        private static string GetUnityEventName(UIAutoControlEvent controlEvent)
        {
            switch (controlEvent)
            {
                case UIAutoControlEvent.Click: return "onClick";
                case UIAutoControlEvent.StringEndEdit: return "onEndEdit";
                default: return "onValueChanged";
            }
        }

        private static UIAutoControlEvent ResolveEvent(string typeName)
        {
            switch (typeName)
            {
                case "Button": return UIAutoControlEvent.Click;
                case "Toggle": return UIAutoControlEvent.BoolChanged;
                case "Slider":
                case "Scrollbar": return UIAutoControlEvent.FloatChanged;
                case "Dropdown":
                case "TMP_Dropdown": return UIAutoControlEvent.IntChanged;
                case "InputField":
                case "TMP_InputField": return UIAutoControlEvent.StringEndEdit;
                default: return UIAutoControlEvent.None;
            }
        }

        private static string BuildFieldName(string gameObjectName, string typeName, HashSet<string> used)
        {
            string clean = Regex.Replace(gameObjectName ?? string.Empty, "[^A-Za-z0-9_]", string.Empty);
            if (string.IsNullOrEmpty(clean)) clean = "ui";
            if (char.IsDigit(clean[0])) clean = "_" + clean;
            clean = char.ToLowerInvariant(clean[0]) + clean.Substring(1);
            if (Keywords.Contains(clean)) clean += "Field";

            if (used.Add(clean)) return clean;
            string suffix = typeName.StartsWith("TMP_", StringComparison.Ordinal)
                ? "TMP" : typeName;
            string candidate = clean + suffix;
            int index = 2;
            while (!used.Add(candidate)) candidate = clean + suffix + index++;
            return candidate;
        }

        private static string DeriveLoadPath(GameObject root, AssetLoadMethod method)
        {
            string assetPath = AssetDatabase.GetAssetPath(root);
            if (string.IsNullOrEmpty(assetPath)) assetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
            if (method == AssetLoadMethod.AssetBundle) return assetPath;
            if (!string.IsNullOrEmpty(assetPath))
            {
                int index = assetPath.IndexOf("/Resources/", StringComparison.Ordinal);
                if (index >= 0)
                {
                    string relative = assetPath.Substring(index + "/Resources/".Length);
                    return Path.ChangeExtension(relative, null).Replace('\\', '/');
                }
            }
            return "UI/" + (root != null ? root.name : "UIWindow");
        }

        private static bool IsValidIdentifier(string value)
        {
            return !string.IsNullOrEmpty(value) &&
                   Regex.IsMatch(value, @"^[A-Za-z_][A-Za-z0-9_]*\z") &&
                   !Keywords.Contains(value);
        }

        private static bool IsValidNamespace(string value)
        {
            string[] parts = value.Split('.');
            for (int i = 0; i < parts.Length; i++)
                if (!IsValidIdentifier(parts[i])) return false;
            return true;
        }

        private static string Escape(string value)
        {
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t")
                .Replace("\u0085", "\\u0085").Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029");
        }
    }

    /// <summary>标记字段由生成器自动绑定；保留给旧脚本/自定义 Inspector 使用。</summary>
    public class AutoBindAttribute : PropertyAttribute
    {
        public string Path { get; private set; }
        public Type ComponentType { get; private set; }

        public AutoBindAttribute(string path, Type componentType = null)
        {
            Path = path;
            ComponentType = componentType;
        }
    }
}
