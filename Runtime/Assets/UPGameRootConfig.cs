// =============================================================================
//  UPGameRootConfig.cs —— UPGameRoot 的配置对象（Inspector 面板与 Json 共用一个对象）
// -----------------------------------------------------------------------------
//  真源与优先级：
//      ① Player：启动第一步读 StreamingAssets/Data/GameRootConfig.json，读到就以它为准
//         （读不到 / 解析失败才用打包时序列化进场景的面板值）；
//      ② 编辑器：始终以面板为准，启动时不读 Json；
//      ③ 面板改动在保存场景（Ctrl+S）时自动写回 Json，构建前再写一次并按 Player 规则校验；
//      ④ 手改 Json 仍然有效（打包运行时生效；想在编辑器里套用，点面板的「从 Json 读取」）。
//
//  为什么放 StreamingAssets：随包发布、不走 AB 就能被读到（Android 上也能用
//  StreamingAssetsLoader 的 UnityWebRequest 分支读）。
//
//  ⚠ 改字段名注意：JsonUtility 按字段名序列化，改名会让旧 Json 里的对应项失效（回落默认值）。
//     需要兼容旧文件就自己写迁移，或保留旧字段。
// =============================================================================

using System;
using System.IO;
using UnityEngine;

namespace UPandaGF
{
    /// <summary>
    /// UPGameRoot 的配置（Inspector 面板与 GameRootConfig.json 共用这一个对象）。
    /// <para>字段默认值 = 旧版 UPGameRoot 上散字段的默认值，升级后行为与之前一致。</para>
    /// </summary>
    [Serializable]
    public class UPGameRootConfig
    {
        /// <summary>保存时使用的根配置版本。</summary>
        public const int CurrentSchemaVersion = 2;
        public int schemaVersion = CurrentSchemaVersion;
        [Tooltip("AB 构建目标，与 Unity BuildTarget 名称一致；Player 启动和构建前校验")]
        public string bundleTarget = "StandaloneWindows64";
        public InputBinding[] inputBindings = InputBinding.Defaults();
        [Tooltip("资源加载模式：Editor=编辑器直读（仅编辑器）；AssetBundle=初始化 AB 清单/主包；NoAssetBundle=跳过 AB 初始化，使用 Resources / 随包资源")]
        public AssetLoaddingMethod method = AssetLoaddingMethod.Editor;

        [Tooltip("是否启动资源热更（从 remoteURL 下载清单并做增量更新）")]
        public bool enableAssetUpdate = false;

        [Tooltip("资源相对路径；同时决定远端 URL 与 persistentDataPath 下的子目录")]
        public string LoadAssetPath = "AssetBundles/StandaloneWindows64/";

        [Tooltip("远端（热更）根地址")]
        public string remoteURL = "http://127.0.0.1:80/";

        [Tooltip("等待一批下载完成的超时（秒）；<= 0 表示不超时")]
        public float downloadBatchTimeout = 300f;

        public HotUpdateSettings hotUpdate = new HotUpdateSettings();

        [Tooltip("本地多语言：内置 catalog / 项目覆盖 catalog 路径与加载方式；留空项目路径只用内置 zh-Hans/en")]
        public LocalizationSettings localization = new LocalizationSettings();

        [Tooltip("没有 EventSystem 时是否由 UIManager 自动创建；关闭后请在首个 UI 前手动放置 EventSystem")]
        public bool autoCreateEventSystem = true;

        [Tooltip("启用运行时日志控制台，正式包建议关闭")]
        public bool EnableDebugModel = false;

        [Tooltip("日志输出、格式和文件设置。运行时控制台由 EnableDebugModel 单独控制。")]
        public LogConfig logConfig = new LogConfig();

        [Tooltip("资源清单 AES 配置：必须与打包端一致，随包清单是明文时保持关闭")]
        public AssetBundleClassificationWindowConfig AssetAESConfig = new AssetBundleClassificationWindowConfig { enable = false };
    }

    /// <summary>
    /// 配置文件（StreamingAssets/Data/GameRootConfig.json）的路径与序列化。
    /// 路径规则集中在这里，运行时与编辑器共用，避免两边写死不一致。
    /// </summary>
    public static class UPGameRootConfigFile
    {
        /// <summary>StreamingAssets 下的配置目录。</summary>
        public const string SubFolder = "Data";

        /// <summary>文件名（不含扩展名）</summary>
        public const string FileName = "GameRootConfig";

        /// <summary>工程内路径（提示 / 文档用）</summary>
        public static string AssetPath { get { return "Assets/StreamingAssets/" + SubFolder + "/" + FileName + ".json"; } }

        /// <summary>绝对路径（编辑器读写；桌面平台也能直接 File 读写）</summary>
        public static string AbsolutePath { get { return Path.Combine(Application.streamingAssetsPath, SubFolder, FileName + ".json"); } }

        /// <summary>相对 StreamingAssets 的路径（给 StreamingAssetsLoader 用，必须以 '/' 开头）</summary>
        public static string RelativePath { get { return "/" + SubFolder + "/" + FileName + ".json"; } }

        /// <summary>深复制各模块配置。启动后允许诊断工具调整日志副本，不会改变启动快照。</summary>
        public static UPGameRootConfig Snapshot(UPGameRootConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            return FromJson(JsonUtility.ToJson(config));
        }
        public static UPGameRootConfig SnapshotAndValidate(UPGameRootConfig config, bool isEditor, string expectedBundleTarget = null)
        {
            var snapshot = Snapshot(config);
            var errors = Validate(snapshot, isEditor, expectedBundleTarget);
            if (errors.Count > 0) throw new InvalidDataException("框架配置无效：\n" + string.Join("\n", errors));
            return snapshot;
        }
        public static System.Collections.Generic.List<string> Validate(UPGameRootConfig value, bool isEditor, string expectedBundleTarget = null)
        {
            var errors = new System.Collections.Generic.List<string>();
            if (value == null) { errors.Add("配置为空"); return errors; }
            if (value.schemaVersion != 1 && value.schemaVersion != UPGameRootConfig.CurrentSchemaVersion)
                errors.Add("不支持的 schemaVersion：" + value.schemaVersion);
            if (!Enum.IsDefined(typeof(AssetLoaddingMethod), value.method)) errors.Add("资源加载模式无效");
            if (!isEditor && value.method == AssetLoaddingMethod.Editor) errors.Add("Player 禁止使用 Editor 资源加载模式");
            if (value.method == AssetLoaddingMethod.NoAssetBundle && value.enableAssetUpdate) errors.Add("NoAssetBundle 模式不支持资源热更，请关闭 enableAssetUpdate");
            if (float.IsNaN(value.downloadBatchTimeout) || float.IsInfinity(value.downloadBatchTimeout) || value.downloadBatchTimeout < 0) errors.Add("下载超时必须为非负有限值");
            if (value.method == AssetLoaddingMethod.AssetBundle)
            {
                if (string.IsNullOrWhiteSpace(value.LoadAssetPath) || Path.IsPathRooted(value.LoadAssetPath)) errors.Add("LoadAssetPath 必须为非空相对路径");
                else try { AssetLocation.Combine("root", value.LoadAssetPath); } catch (ArgumentException) { errors.Add("LoadAssetPath 包含非法路径段"); }
                if (!Uri.TryCreate(value.remoteURL, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https")) errors.Add("remoteURL 必须为 HTTP/HTTPS 地址");
                if (!string.IsNullOrEmpty(expectedBundleTarget) && value.bundleTarget != expectedBundleTarget) errors.Add("bundleTarget 与目标平台不匹配：" + expectedBundleTarget);
            }
            if (value.hotUpdate == null) errors.Add("hotUpdate 配置为空");
            else if (value.hotUpdate.minimumFreeSpaceMB < 0 || value.hotUpdate.maximumStagingMB < 0 || value.hotUpdate.maximumManagedCacheMB < 0
                || value.hotUpdate.retainedManifestCount < 1 || value.hotUpdate.retainedManifestCount > 10) errors.Add("热更容量或清单保留数量无效");
            if (value.localization == null) errors.Add("本地化配置为空");
            else
            {
                if (string.IsNullOrWhiteSpace(value.localization.builtInCatalogPath)) errors.Add("本地化内置 catalog 路径为空");
                if (!string.IsNullOrWhiteSpace(value.localization.projectCatalogPath)
                    && Path.IsPathRooted(value.localization.projectCatalogPath)) errors.Add("本地化项目 catalog 必须为相对路径");
                if (!Enum.IsDefined(typeof(AssetLoadMethod), value.localization.projectLoadMethod)) errors.Add("本地化项目表加载方式无效");
            }
            if (value.AssetAESConfig == null) errors.Add("AES 配置为空");
            else if (value.AssetAESConfig.enable)
            {
                int key = System.Text.Encoding.UTF8.GetByteCount(value.AssetAESConfig.AESKEY ?? "");
                if ((key != 16 && key != 24 && key != 32) || System.Text.Encoding.UTF8.GetByteCount(value.AssetAESConfig.AESIV ?? "") != 16) errors.Add("AES Key/IV 字节长度无效");
            }
            var actions = new System.Collections.Generic.HashSet<string>();
            if (value.inputBindings == null) errors.Add("输入映射为空");
            else if (value.inputBindings.Length == 0) errors.Add("输入映射为空数组");
            else foreach (var binding in value.inputBindings)
            {
                if (binding == null || string.IsNullOrWhiteSpace(binding.action) || string.IsNullOrWhiteSpace(binding.context)) { errors.Add("输入动作或上下文为空"); continue; }
                if (!actions.Add(binding.context + "/" + binding.action)) errors.Add("输入动作重复：" + binding.context + "/" + binding.action);
                if (!Enum.IsDefined(typeof(KeyCode), binding.positive) || !Enum.IsDefined(typeof(KeyCode), binding.negative)) errors.Add("输入按键无效：" + binding.action);
                if (string.IsNullOrEmpty(binding.axis) && binding.positive == KeyCode.None && binding.negative == KeyCode.None) errors.Add("输入动作未绑定：" + binding.action);
                if (!string.IsNullOrEmpty(binding.axis) && (binding.positive != KeyCode.None || binding.negative != KeyCode.None))
                    errors.Add("axis 与 positive/negative 只能二选一：" + binding.context + "/" + binding.action);
                if (InputBackendFactory.UsesInputSystemBackend)
                {
                    if (!string.IsNullOrEmpty(binding.axis) && !InputBackendFactory.SupportsAxis(binding.axis))
                        errors.Add("新输入后端不支持的轴名：" + binding.axis + "（动作 " + binding.action + "）");
                    if (!InputBackendFactory.SupportsKey(binding.positive))
                        errors.Add("新输入后端不支持的按键：" + binding.positive + "（动作 " + binding.action + "）");
                    if (!InputBackendFactory.SupportsKey(binding.negative))
                        errors.Add("新输入后端不支持的按键：" + binding.negative + "（动作 " + binding.action + "）");
                }
            }
            return errors;
        }
        public static string ToJson(UPGameRootConfig config)
        {
            // 旧场景也输出完整根配置，写盘时不改动 Inspector 对象。
            if (config == null) config = new UPGameRootConfig();
            else if (config.schemaVersion == 1) config = Snapshot(config);
            return JsonUtility.ToJson(config, true);
        }

        /// <summary>
        /// Json 文本 → 配置；文本为空返回 null。
        /// <para>Json 非法时 <see cref="JsonUtility.FromJson{T}"/> 会抛异常，调用方自行 catch 并打日志。</para>
        /// </summary>
        public static UPGameRootConfig FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            // 缺少字段时保留类型默认值。旧根数据统一为当前结构，未知版本仍交给校验器拒绝。
            var result = new UPGameRootConfig();
            JsonUtility.FromJsonOverwrite(json, result);
            if (result.schemaVersion == 1) result.schemaVersion = UPGameRootConfig.CurrentSchemaVersion;
            if (result.logConfig == null) result.logConfig = new LogConfig();
            if (result.hotUpdate == null) result.hotUpdate = new HotUpdateSettings();
            if (result.localization == null) result.localization = new LocalizationSettings();
            return result;
        }
    }
}
