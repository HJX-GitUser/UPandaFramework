using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UPandaGF.GFEditor
{
    /// <summary>
    /// 面板配置 → <c>StreamingAssets/Data/GameRootConfig.json</c> 的自动落盘。
    /// <para>触发点：保存场景（Ctrl+S）与构建前。编辑器 Play 不读这份 Json，
    /// 它只服务于打包后的运行（Player 启动以它为准）。</para>
    /// </summary>
    [InitializeOnLoad]
    internal static class UPGameRootConfigPersistence
    {
        static UPGameRootConfigPersistence()
        {
            EditorSceneManager.sceneSaved += OnSceneSaved;
        }

        private static void OnSceneSaved(Scene scene)
        {
            // 运行中的 Config 是启动快照，不是面板值；写回去会把面板配置覆盖成旧值
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var root = FindOpenRoot(scene);
            if (root == null) return;
            Write(root, log: true);
        }

        /// <summary>在已打开的场景里找根节点；Prefab 资源 / Prefab Stage 预览场景不算（它们的 Config 不是启动配置）。</summary>
        internal static UPGameRoot FindOpenRoot(Scene savedScene = default)
        {
            var activeScene = SceneManager.GetActiveScene();
            UPGameRoot fallback = null;
            foreach (var candidate in Resources.FindObjectsOfTypeAll<UPGameRoot>())
            {
                if (candidate == null) continue;
                var scene = candidate.gameObject.scene;
                // 构建前需要读取当前打开场景中的根配置，排除 Prefab 预览场景。
                if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene)) continue;
                if (savedScene.IsValid() && scene != savedScene) continue;
                if (scene == activeScene) return candidate;
                if (fallback == null) fallback = candidate;
            }
            return fallback;
        }

        /// <summary>配置修改前先确认可解析且版本受支持，禁止用默认值抢救式覆盖文件。</summary>
        internal static UPGameRootConfig ParseRoot(string json)
        {
            UPGameRootConfig config;
            try { config = UPGameRootConfigFile.FromJson(json); }
            catch (ArgumentException e) { throw new InvalidDataException("GameRootConfig.json 解析失败，已保留原文件。", e); }
            if (config == null) throw new InvalidDataException("GameRootConfig.json 为空，已保留原文件。");
            if (config.schemaVersion != UPGameRootConfig.CurrentSchemaVersion)
                throw new InvalidDataException("不支持的 GameRootConfig 版本：" + config.schemaVersion + "，未写入配置。");
            return config;
        }

        /// <summary>只合并需要修改的字段，禁止解析失败后使用局部补丁覆盖整个根配置。</summary>
        internal static string MergeRoot(string original, string changes)
        {
            try { return SettingsJsonMerge.MergeObjectOrThrow(original, changes); }
            catch (FormatException e) { throw new InvalidDataException("GameRootConfig.json 无法安全合并，已保留原文件。", e); }
        }

        /// <summary>场景面板统一提供启动配置和日志设置。校验面板及原文件，保留项目扩展字段。</summary>
        internal static string BuildSceneJson(UPGameRootConfig panel, string original)
        {
            if (panel == null) throw new ArgumentNullException(nameof(panel));
            string json = UPGameRootConfigFile.ToJson(panel);
            ParseRoot(json);
            if (original == null) return json;
            ParseRoot(original);
            return MergeRoot(original, json);
        }

        /// <summary>同目录内原子替换，避免写到一半破坏现有 JSON，并保留 Unity 的 .meta。</summary>
        internal static void WriteJson(string path, string json, bool replace)
        {
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, "." + Path.GetFileName(path) + "-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                if (replace) ReplaceConfig(temp, path);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        private static void ReplaceConfig(string temp, string path)
        {
            // Windows 上导入器刚定位过的 JSON 可能还被短暂占用。只重试原子替换，持续失败则保留原文件并报告。
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    File.Replace(temp, path, null);
                    return;
                }
                catch (IOException) when (attempt < 3 && File.Exists(path) && File.Exists(temp))
                {
                    if (attempt == 0) AssetDatabase.ReleaseCachedFileHandles();
                    System.Threading.Thread.Sleep(20 << attempt);
                }
            }
        }

        /// <summary>把根节点上的面板配置写成 Json；内容没变则跳过写盘。成功返回 true。</summary>
        internal static bool Write(UPGameRoot root, bool log)
        {
            if (root == null || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            try
            {
                string path = UPGameRootConfigFile.AbsolutePath;
                bool created = !File.Exists(path);
                string original = created ? null : File.ReadAllText(path, Encoding.UTF8);
                string json = BuildSceneJson(root.Config, original);
                if (original == json) return true;
                WriteJson(path, json, !created);

                // 只有新文件需要在 Project 窗口出现；已存在文件的改写不触发导入
                if (created) AssetDatabase.ImportAsset(UPGameRootConfigFile.AssetPath);
                if (log) Debug.Log($"[UPGameRoot] 面板配置已写入 {UPGameRootConfigFile.AssetPath}");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[UPGameRoot] 写入配置失败：{e}");
                return false;
            }
        }
    }

    /// <summary>
    /// 构建前把面板配置再写一次，避免打出「Json 落后于面板」的包。
    /// <para>写入后按构建目标对齐 bundleTarget / LoadAssetPath（与 <see cref="FrameworkBuildPipeline"/> 一致）。
    /// 构建期的合法性校验仍由 <see cref="UPandaGF.EditorTools.FrameworkConfigBuildValidator"/> 负责。</para>
    /// </summary>
    public sealed class UPGameRootConfigBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -2000;

        public void OnPreprocessBuild(BuildReport report)
        {
            var root = UPGameRootConfigPersistence.FindOpenRoot();
            if (root == null)
            {
                Debug.LogWarning("[UPGameRoot] 构建前未找到已打开场景中的 UPGameRoot，跳过面板配置写入；"
                                 + "将使用现有 " + UPGameRootConfigFile.AssetPath + " 构建。");
                return;
            }
            if (!UPGameRootConfigPersistence.Write(root, log: false)) return;
            // 面板里的 bundleTarget 可能还是旧平台，写完立刻按本次构建目标对齐
            FrameworkBuildPipeline.AlignGameRootConfig(report.summary.platform);
            Debug.Log($"[UPGameRoot] 构建前已把面板配置写入 {UPGameRootConfigFile.AssetPath}");
        }
    }
}
