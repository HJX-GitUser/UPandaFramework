using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace UPandaGF.GFEditor
{
    /// <summary>
    /// 一键构建入口：统一场景来源、版本号注入与输出目录。
    /// 菜单调用与 CI 调用共用同一套方法，避免"本地能出包、CI 出不了"。
    /// </summary>
    public static class FrameworkBuildPipeline
    {
        [MenuItem("UPandaGF/构建/构建 Windows x64")]
        public static void BuildWindows64() => Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Build/Windows/UPandaGF.exe");
        [MenuItem("UPandaGF/构建/构建 WebGL")]
        public static void BuildWebGL() => Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, "Build/WebGL");
        [MenuItem("UPandaGF/构建/构建 Android")]
        public static void BuildAndroid() => Build(BuildTarget.Android, BuildTargetGroup.Android, "Build/Android/UPandaGF.apk");

        /// <summary>CI 入口：UPANDA_VERSION 环境变量存在时注入 PlayerSettings.bundleVersion。</summary>
        public static BuildReport Build(BuildTarget target, BuildTargetGroup group, string relativeOutput)
            => Build(target, group, relativeOutput, BuildOptions.None);

        private static BuildReport Build(BuildTarget target, BuildTargetGroup group, string relativeOutput, BuildOptions flags)
        {
            // Android Tools 不接受非 ASCII 工程路径；提前给出可操作的错误，而不是在 BuildPlayer 里抛 UnityException。
            if (target == BuildTarget.Android) EnsureAndroidPathIsAscii();

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
                throw new InvalidOperationException("Build Settings 中没有启用的场景，无法构建。");

            AlignGameRootConfig(target);

            string version = Environment.GetEnvironmentVariable("UPANDA_VERSION");
            if (!string.IsNullOrWhiteSpace(version)) PlayerSettings.bundleVersion = version;

            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            string output = Path.Combine(projectRoot, relativeOutput);
            Directory.CreateDirectory(Path.GetDirectoryName(output));

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                targetGroup = group,
                options = flags
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
                Debug.Log($"[FrameworkBuild] {target} 构建成功：{summary.outputPath}，耗时 {summary.totalTime}，大小 {summary.totalSize} 字节。版本 {PlayerSettings.bundleVersion}");
            else
                Debug.LogError($"[FrameworkBuild] {target} 构建失败：{summary.result}，错误 {summary.totalErrors}。详见 Console。");
            return report;
        }

        /// <summary>
        /// CI 构建入口：从命令行参数/环境变量解析目标与输出，失败返回非 0。
        /// <para>参数：<c>-buildTarget &lt;StandaloneWindows64|Android|WebGL|...&gt;</c>、<c>-buildPath &lt;目录或文件&gt;</c>；
        /// 也可用环境变量 <c>UPANDA_BUILD_TARGET</c> / <c>UPANDA_BUILD_OUTPUT</c>（本地脚本更方便）。</para>
        /// <para>退出码：0 成功，1 构建失败，2 参数/配置异常。CI 直接拿退出码判红绿。</para>
        /// </summary>
        public static void BuildFromCommandLine()
        {
            try
            {
                string targetName = Environment.GetEnvironmentVariable("UPANDA_BUILD_TARGET");
                if (string.IsNullOrEmpty(targetName)) targetName = GetCommandLineValue("-buildTarget");
                if (string.IsNullOrEmpty(targetName)) targetName = "StandaloneWindows64";

                BuildTarget target = ParseBuildTarget(targetName);
                BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(target);

                string output = Environment.GetEnvironmentVariable("UPANDA_BUILD_OUTPUT");
                if (string.IsNullOrEmpty(output)) output = GetCommandLineValue("-buildPath");
                output = NormalizeBuildOutput(output, target);

                // 开发包只用于主动请求的性能验证，菜单和常规发布仍构建正式包。
                bool development = Array.Exists(Environment.GetCommandLineArgs(),
                    arg => string.Equals(arg, "-upandaDevelopment", StringComparison.OrdinalIgnoreCase));
                BuildReport report = Build(target, group, output, development ? BuildOptions.Development : BuildOptions.None);
                EditorApplication.Exit(report != null && report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogError("[FrameworkBuild] CI 构建失败：" + e);
                EditorApplication.Exit(2);
            }
        }

        /// <summary>接受 BuildTarget 名（StandaloneWindows64）与常用别名（windows/android/webgl）。</summary>
        public static BuildTarget ParseBuildTarget(string value)
        {
            if (string.IsNullOrEmpty(value)) throw new ArgumentException("构建目标为空。");
            foreach (BuildTarget target in Enum.GetValues(typeof(BuildTarget)))
                if (string.Equals(target.ToString(), value, StringComparison.OrdinalIgnoreCase)) return target;

            switch (value.Trim().ToLowerInvariant())
            {
                case "windows":
                case "win64": return BuildTarget.StandaloneWindows64;
                case "android": return BuildTarget.Android;
                case "webgl": return BuildTarget.WebGL;
                case "ios": return BuildTarget.iOS;
                case "osx":
                case "macos": return BuildTarget.StandaloneOSX;
                case "linux": return BuildTarget.StandaloneLinux64;
                default: throw new ArgumentException("未知构建目标：" + value);
            }
        }

        /// <summary>把 -buildPath 规整成 Player 的完整输出路径；目录样式会补默认文件名。</summary>
        public static string NormalizeBuildOutput(string output, BuildTarget target)
        {
            if (string.IsNullOrEmpty(output)) output = "Build/" + BundleTargetName(target);
            bool looksLikeDirectory = output.EndsWith("/") || output.EndsWith("\\")
                || string.IsNullOrEmpty(Path.GetExtension(output));
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    return looksLikeDirectory ? Path.Combine(output, "UPandaGF.exe") : output;
                case BuildTarget.Android:
                    return looksLikeDirectory ? Path.Combine(output, "UPandaGF.apk") : output;
                case BuildTarget.StandaloneOSX:
                    return looksLikeDirectory ? Path.Combine(output, "UPandaGF.app") : output;
                default:
                    // WebGL 等平台的产物本身就是目录
                    return output;
            }
        }

        private static string GetCommandLineValue(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        /// <summary>Android 构建工具链不支持非 ASCII 工程路径（中文字符会抛 UnityException: Invalid project path）。</summary>
        private static void EnsureAndroidPathIsAscii()
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            if (string.IsNullOrEmpty(projectRoot)) return;
            foreach (char c in projectRoot)
            {
                if (c > 127)
                    throw new InvalidOperationException(
                        "Android 构建要求工程路径只包含 ASCII 字符（Android Tools 不支持中文/非 ASCII 路径）。当前路径："
                        + projectRoot + "\n请把工程移动到纯英文路径后重试。");
            }
        }

        /// <summary>
        /// 构建目标 → AB 目标目录名。与 AB 打包输出目录 <c>AssetBundles/&lt;BuildTarget&gt;</c>、
        /// 以及运行时 <see cref="UPGameRoot"/> 的 RuntimePlatform 映射保持一致。
        /// </summary>
        public static string BundleTargetName(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return "StandaloneWindows64";
                case BuildTarget.Android: return "Android";
                case BuildTarget.iOS: return "iOS";
                case BuildTarget.WebGL: return "WebGL";
                case BuildTarget.StandaloneOSX: return "StandaloneOSX";
                case BuildTarget.StandaloneLinux64: return "StandaloneLinux64";
                default: return target.ToString();
            }
        }

        /// <summary>
        /// 把 GameRootConfig.json 的 bundleTarget / LoadAssetPath 对齐到本次构建目标。
        /// <para>不对齐时，切平台后会连续被 FrameworkConfigBuildValidator 拦下
        /// （bundleTarget 与目标平台不匹配）；即使绕过校验，Player 启动的 Configuration 步骤
        /// 也会因同一项校验失败而进不了 GFLoadedEvent。</para>
        /// <para>构建前由 <see cref="UPGameRootConfigBuildGuard"/> 在写入面板配置后调用。</para>
        /// </summary>
        public static void AlignGameRootConfig(BuildTarget target)
        {
            string path = UPGameRootConfigFile.AbsolutePath;
            if (!File.Exists(path))
                throw new InvalidOperationException("缺少框架启动配置：" + UPGameRootConfigFile.AssetPath
                    + "，请先打开启动场景并保存一次场景（面板会自动写入该文件）。");

            string original = File.ReadAllText(path, Encoding.UTF8);
            var config = UPGameRootConfigPersistence.ParseRoot(original);

            string bundleTarget = BundleTargetName(target);
            bool changed = false;
            if (config.bundleTarget != bundleTarget) { config.bundleTarget = bundleTarget; changed = true; }

            string expectedPath = "AssetBundles/" + bundleTarget + "/";
            if (string.IsNullOrEmpty(config.LoadAssetPath)
                || config.LoadAssetPath.StartsWith("AssetBundles/", StringComparison.Ordinal))
            {
                if (config.LoadAssetPath != expectedPath) { config.LoadAssetPath = expectedPath; changed = true; }
            }
            else
            {
                Debug.LogWarning($"[FrameworkBuild] LoadAssetPath 为自定义路径「{config.LoadAssetPath}」，"
                    + $"请自行确认它与 {bundleTarget} 的 AB 产物一致。");
            }

            ValidateAssetBundleOutput(config);

            if (!changed) return;
            // 只对齐平台字段，日志来源、项目自定义字段和数组内容沿用原文件。
            string changes = JsonUtility.ToJson(new BuildTargetFields { bundleTarget = bundleTarget, LoadAssetPath = config.LoadAssetPath });
            UPGameRootConfigPersistence.WriteJson(path, UPGameRootConfigPersistence.MergeRoot(original, changes), true);
            AssetDatabase.ImportAsset(UPGameRootConfigFile.AssetPath);
            Debug.Log($"[FrameworkBuild] 已把 {UPGameRootConfigFile.AssetPath} 对齐到构建目标 {bundleTarget}"
                + $"（LoadAssetPath={config.LoadAssetPath}）。");
        }

        [Serializable]
        private sealed class BuildTargetFields
        {
            public string bundleTarget;
            public string LoadAssetPath;
        }

        /// <summary>按运行时实际读取的清单逐个核对随包文件。可传入导出目录做离线检查。</summary>
        public static void ValidateAssetBundleOutput(UPGameRootConfig config, string streamingAssetsPath = null)
        {
            if (config == null || config.method != AssetLoaddingMethod.AssetBundle) return;
            string root = streamingAssetsPath ?? Application.streamingAssetsPath;
            var manifest = ReadBundledManifest(config, root);
            if (manifest == null)
            {
                Debug.LogWarning("[FrameworkBuild] 仅使用远程热更新清单，首次启动需要联网，无法预检远程清单中的依赖。");
                return;
            }
            try { AssetReferenceValidation.ValidateBundledFiles(manifest, root, config.LoadAssetPath); }
            catch (InvalidDataException e)
            {
                throw new InvalidOperationException($"请重新生成 {config.bundleTarget} 的 AssetBundle 和资源清单。{e.Message}", e);
            }
        }

        /// <summary>复用运行时解码和结构校验。仅远程主包且开启热更新时允许没有本地清单。</summary>
        public static ABSourcesRelated ReadBundledManifest(UPGameRootConfig config, string streamingAssetsPath = null)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            string path = Path.Combine(streamingAssetsPath ?? Application.streamingAssetsPath, "Data", AssetDataNames.assetData);
            if (!File.Exists(path))
            {
                if (config.enableAssetUpdate && config.AssetAESConfig?.mainBundleLoadPath == ABLoadPath.RemotePath) return null;
                throw new InvalidOperationException("随包资源清单不存在：" + path + "。请先在 AB 包工具中生成清单。");
            }
            try
            {
                return AssetReferenceSerializer.Decode(VersionedDataSerializer.ReadFile(path), config.AssetAESConfig);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"随包资源清单读取失败：{path}。请检查文件与 AES 配置。{e.Message}", e);
            }
        }
    }
}
