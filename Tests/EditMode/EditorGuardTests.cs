using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UPandaGF;
using UPandaGF.GFEditor;

namespace UPandaGF.Tests.EditMode
{
    /// <summary>
    /// P1 编辑器护栏回归：破坏性操作的路径判定（可无弹窗测试的部分）与 AB 构建目标校验。
    /// </summary>
    public class EditorGuardTests
    {
        [Test]
        public void PlayerLinkerCanResolveDictionaryPreservationRules()
        {
            const string guid = "4654556eff73033459cec09ef0ee5d83";
            string asset = AssetDatabase.GUIDToAssetPath(guid);
            StringAssert.EndsWith("/Runtime/Assets/Serialization/link.xml", asset);
            var assembly = typeof(FrameworkBuildPipeline).Assembly;
            var processorType = assembly.GetType("UPandaGF.GFEditor.SerializationLinkerProcessor");
            Assert.IsNotNull(processorType, "UPM 安装需要为 UnityLinker 显式提供包内 link.xml");
            var processor = (UnityEditor.Build.IUnityLinkerProcessor)Activator.CreateInstance(processorType);
            string extra = processor.GenerateAdditionalLinkXmlFile(null, default);
            if (asset.StartsWith("Packages/", StringComparison.Ordinal))
                Assert.IsTrue(Path.IsPathRooted(extra), "UPM 虚拟路径应解析为磁盘路径");
            else
                Assert.IsNull(extra, "Assets 目录由 Unity 自行收集，不重复注入");
            var rules = File.ReadAllText(extra ?? asset);
            StringAssert.Contains("property name=\"Comparer\"", rules);
            StringAssert.Contains("property name=\"Default\"", rules);
        }

        [Test]
        public void PathsOverlapDetectsNestedAndDisjointDirectories()
        {
            string root = Path.Combine(Path.GetTempPath(), "upanda-guard");
            string child = Path.Combine(root, "child");
            string sibling = Path.Combine(Path.GetTempPath(), "upanda-guard-2");

            Assert.IsTrue(EditorDestructiveGuard.PathsOverlap(root, child));
            Assert.IsTrue(EditorDestructiveGuard.PathsOverlap(child, root), "包含关系应双向判定");
            Assert.IsFalse(EditorDestructiveGuard.PathsOverlap(root, sibling));
            Assert.IsTrue(EditorDestructiveGuard.IsWithin(child, root));
            Assert.IsFalse(EditorDestructiveGuard.IsWithin(root, child));
        }

        [Test]
        public void IsInsideAssetsRejectsOutsidePathsAndSimilarPrefixes()
        {
            Assert.IsTrue(EditorDestructiveGuard.IsInsideAssets(Path.Combine(Application.dataPath, "Generated")));
            Assert.IsFalse(EditorDestructiveGuard.IsInsideAssets(Path.GetTempPath()));
            // 仅前缀相同但不在 Assets 目录内的路径必须拒绝
            Assert.IsFalse(EditorDestructiveGuard.IsInsideAssets(Application.dataPath + "X"));
        }

        [Test]
        public void ConfirmOverwriteAllowsNewFileWithoutDialog()
        {
            string path = Path.Combine(Path.GetTempPath(), "upanda-guard-" + Guid.NewGuid().ToString("N") + ".txt");
            Assert.IsTrue(EditorDestructiveGuard.ConfirmOverwrite("测试", path));
        }

        [Test]
        public void BundleTargetNameMatchesRuntimeConvention()
        {
            Assert.AreEqual("StandaloneWindows64", FrameworkBuildPipeline.BundleTargetName(BuildTarget.StandaloneWindows64));
            Assert.AreEqual("StandaloneWindows64", FrameworkBuildPipeline.BundleTargetName(BuildTarget.StandaloneWindows));
            Assert.AreEqual("Android", FrameworkBuildPipeline.BundleTargetName(BuildTarget.Android));
            Assert.AreEqual("iOS", FrameworkBuildPipeline.BundleTargetName(BuildTarget.iOS));
            Assert.AreEqual("WebGL", FrameworkBuildPipeline.BundleTargetName(BuildTarget.WebGL));
            Assert.AreEqual("StandaloneOSX", FrameworkBuildPipeline.BundleTargetName(BuildTarget.StandaloneOSX));
            Assert.AreEqual("StandaloneLinux64", FrameworkBuildPipeline.BundleTargetName(BuildTarget.StandaloneLinux64));
        }

        [Test]
        public void ValidateAssetBundleOutputSkipsEditorModeAndRemoteOnlyUpdates()
        {
            var editor = new UPGameRootConfig { method = AssetLoaddingMethod.Editor };
            Assert.DoesNotThrow(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(editor));
            Assert.DoesNotThrow(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(null));

            var remote = new UPGameRootConfig
            {
                method = AssetLoaddingMethod.AssetBundle,
                enableAssetUpdate = true,
                LoadAssetPath = "P1Missing_" + Guid.NewGuid().ToString("N") + "/",
                AssetAESConfig = new AssetBundleClassificationWindowConfig { mainBundleLoadPath = ABLoadPath.RemotePath }
            };
            string empty = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Assert.DoesNotThrow(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(remote, empty));
            remote.enableAssetUpdate = false;
            var error = Assert.Throws<InvalidOperationException>(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(remote, empty));
            StringAssert.Contains(AssetDataNames.assetData, error.Message);
        }

        [Test]
        public void ValidateAssetBundleOutputRejectsMissingDirectory()
        {
            var config = new UPGameRootConfig
            {
                method = AssetLoaddingMethod.AssetBundle,
                LoadAssetPath = "P1Missing_" + Guid.NewGuid().ToString("N") + "/"
            };
            WithBundleRoot(root =>
            {
                WriteManifest(root, ABLoadPath.StreamingAssetsPath);
                var error = Assert.Throws<InvalidOperationException>(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(config, root));
                StringAssert.Contains("main", error.Message);
            });
        }

        [Test]
        public void ValidateAssetBundleOutputRejectsDirectoryWithoutManifest()
        {
            WithBundleRoot(root =>
            {
                var config = new UPGameRootConfig { method = AssetLoaddingMethod.AssetBundle, LoadAssetPath = "Bundles/" };
                string directory = Directory.CreateDirectory(Path.Combine(root, "Bundles")).FullName;
                // 空目录和旧平台的 .manifest 都不能代替运行时读取的清单。
                Assert.Throws<InvalidOperationException>(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(config, root));
                File.WriteAllText(Path.Combine(directory, "obsolete.manifest"), "old");
                var missing = Assert.Throws<InvalidOperationException>(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(config, root));
                StringAssert.Contains(AssetDataNames.assetData, missing.Message);
                File.WriteAllText(Path.Combine(root, "Data", AssetDataNames.assetData), "broken");
                var corrupt = Assert.Throws<InvalidOperationException>(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(config, root));
                StringAssert.Contains(AssetDataNames.assetData, corrupt.Message);
            });
        }

        [TestCase(ABLoadPath.StreamingAssetsPath)]
        [TestCase(ABLoadPath.RemotePath)]
        public void ValidateAssetBundleOutputUsesActualSourcesAndLengths(ABLoadPath mainSource)
        {
            WithBundleRoot(root =>
            {
                var config = new UPGameRootConfig { method = AssetLoaddingMethod.AssetBundle, LoadAssetPath = "Bundles/" };
                config.AssetAESConfig.mainBundleLoadPath = mainSource;
                WriteManifest(root, mainSource);
                string directory = Directory.CreateDirectory(Path.Combine(root, "Bundles", "ui")).FullName;
                if (mainSource == ABLoadPath.StreamingAssetsPath)
                    File.WriteAllBytes(Path.Combine(root, "Bundles", "main"), new byte[] { 1 });
                string panel = Path.Combine(directory, "panel");
                var missing = Assert.Throws<InvalidOperationException>(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(config, root));
                StringAssert.Contains("panel", missing.Message);
                File.WriteAllBytes(panel, new byte[] { 1 });
                Assert.Throws<InvalidOperationException>(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(config, root));
                File.WriteAllBytes(panel, new byte[] { 1, 2 });
                Assert.DoesNotThrow(() => FrameworkBuildPipeline.ValidateAssetBundleOutput(config, root));
            });
        }

        private static void WriteManifest(string root, ABLoadPath mainSource)
        {
            var manifest = new ABSourcesRelated
            {
                mainBundleInfo = new AssetBundleLoadInfo { bundleName = "main", loadPath = mainSource, size = 1 }
            };
            manifest.bundleInfo.Add("ui/panel", new AssetBundleLoadInfo { bundleName = "ui/panel", size = 2 });
            manifest.bundleInfo.Add("audio", new AssetBundleLoadInfo { bundleName = "audio", loadPath = ABLoadPath.RemotePath });
            manifest.sourcesDic.Add("Assets/UI/Panel.prefab", new AssetRelatedArg("ui/panel", "Panel"));
            File.WriteAllBytes(Path.Combine(root, "Data", AssetDataNames.assetData), AssetReferenceSerializer.Encode(manifest));
        }

        private static void WithBundleRoot(Action<string> check)
        {
            // 使用独立目录，避免读取或覆盖项目自己的清单。
            string root = Path.Combine(Path.GetTempPath(), "upanda-ab-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "Data"));
            try { check(root); }
            finally { Directory.Delete(root, true); }
        }
    }
}
