using UnityEditor;
using UnityEngine;

namespace UPandaGF.GFEditor
{
    /// <summary>
    /// 生成系统设置面板预制体。面板布局在运行时构建，预制体只需要根节点（RectTransform + CanvasGroup + 组件），
    /// 这样新增设置项不需要重新生成预制体。
    /// <para>菜单：UPandaGF/UI/生成设置面板预制体；CI/批处理可用 -executeMethod 调用本类。</para>
    /// </summary>
    public static class SettingsPanelGenerator
    {
        /// <summary>兼容旧代码的默认源码路径。当前安装路径请使用 ResolvedPrefabPath。</summary>
        public const string PrefabPath = "Assets/upanda-framework/Runtime/Resources/UI/SettingsPanel.prefab";
        private const string GeneratorGuid = "51528f20a0644cfc96a286bd9c746c17";
        private const string ScriptSuffix = "/Editor/UIEditor/SettingsPanelGenerator.cs";

        /// <summary>根据生成器脚本的 GUID 定位包根，兼容源码目录改名和 UPM 安装。</summary>
        public static string ResolvedPrefabPath
        {
            get
            {
                string script = AssetDatabase.GUIDToAssetPath(GeneratorGuid);
                if (!script.EndsWith(ScriptSuffix, System.StringComparison.Ordinal))
                    throw new System.InvalidOperationException("无法定位 UPanda 安装目录，请检查生成器脚本及 .meta。");
                return script.Substring(0, script.Length - ScriptSuffix.Length) + "/Runtime/Resources/UI/SettingsPanel.prefab";
            }
        }

        [MenuItem("UPandaGF/UI/生成设置面板预制体")]
        public static void Generate()
        {
            string path = ResolvedPrefabPath;
            // 不写包缓存，也不在 Assets 下创建第二份同路径的 Resources 资源。
            if (path.StartsWith("Packages/", System.StringComparison.Ordinal))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || prefab.GetComponent<SettingsPanel>() == null)
                    throw new System.InvalidOperationException("包内设置面板缺失或无效，请检查包安装：" + path);
                if (!Application.isBatchMode) Selection.activeObject = prefab;
                Debug.Log("[SettingsPanelGenerator] 使用包内设置面板：" + path);
                return;
            }
            if (!path.StartsWith("Assets/", System.StringComparison.Ordinal))
                throw new System.InvalidOperationException("无法识别设置面板目标路径：" + path);
            EnsureDirectory(path.Substring(0, path.LastIndexOf('/')));

            var root = new GameObject("SettingsPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(SettingsPanel));
            try
            {
                root.GetComponent<RectTransform>().sizeDelta = new Vector2(960f, 640f);
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved) throw new System.IO.IOException("设置面板保存失败：" + path);
                Debug.Log("[SettingsPanelGenerator] 已生成：" + path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void EnsureDirectory(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            string name = path.Substring(path.LastIndexOf('/') + 1);
            EnsureDirectory(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
