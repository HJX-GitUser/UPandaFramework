using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UPandaGF.GFEditor;

namespace UPandaGF.Tests.EditMode
{
    /// <summary>根面板是日志设置的唯一持久化入口。用临时目录测试写盘，避免改动宿主配置。</summary>
    public class LogConfigEditorTests
    {
        private static readonly Type Persistence = typeof(UPGameRootEditor).Assembly
            .GetType("UPandaGF.GFEditor.UPGameRootConfigPersistence", true);

        private static object Invoke(string method, params object[] args)
        {
            var target = Persistence.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(target);
            return target.Invoke(null, args);
        }

        private static string Render(UPGameRootConfig panel, string original = null)
        {
            return (string)Invoke("BuildSceneJson", panel, original);
        }

        [Test]
        public void LoggerMenuOnlyManagesCompilationSymbols()
        {
            var commands = typeof(PLoggerEditor).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .SelectMany(method => method.GetCustomAttributesData())
                .Where(attribute => attribute.AttributeType == typeof(MenuItem))
                .Select(attribute => (string)attribute.ConstructorArguments[0].Value);
            CollectionAssert.AreEquivalent(new[] { "UPandaGF/日志系统/启动日志", "UPandaGF/日志系统/剔除日志" }, commands);
        }

        [Test]
        public void DebugComponentDoesNotSerializeDuplicateOutputSettings()
        {
            var fields = typeof(DebugerInit).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.IsPublic || f.IsDefined(typeof(SerializeField), false)).ToArray();
            Assert.IsTrue(fields.Any(f => f.Name == nameof(DebugerInit.showFPS)));
            Assert.IsFalse(fields.Any(f => f.FieldType == typeof(LogConfig)));
        }

        [Test]
        public void NewRootWritesPanelAndOutputSettingsTogether()
        {
            var panel = new UPGameRootConfig
            {
                EnableDebugModel = true, downloadBatchTimeout = 736f,
                logConfig = new LogConfig { openLog = false, openError = true, maxLogLength = 512 }
            };
            var loaded = UPGameRootConfigFile.FromJson(Render(panel));
            Assert.AreEqual(UPGameRootConfig.CurrentSchemaVersion, loaded.schemaVersion);
            Assert.IsTrue(loaded.EnableDebugModel);
            Assert.AreEqual(736f, loaded.downloadBatchTimeout);
            Assert.AreEqual(panel.logConfig, loaded.logConfig);
        }

        [TestCase(1, 2)]
        [TestCase(2, 1)]
        [TestCase(1, 1)]
        public void SceneSaveAlwaysUsesPanelLogSettings(int diskVersion, int sceneVersion)
        {
            string json = "{\"schemaVersion\":" + diskVersion + ",\"logConfig\":{\"logHeadFix\":\"磁盘\"}}";
            var panel = new UPGameRootConfig
            {
                schemaVersion = sceneVersion,
                logConfig = new LogConfig { logHeadFix = "面板", openWarning = false }
            };
            var result = UPGameRootConfigFile.FromJson(Render(panel, json));
            Assert.AreEqual(UPGameRootConfig.CurrentSchemaVersion, result.schemaVersion);
            Assert.AreEqual(panel.logConfig, result.logConfig);
            Assert.AreEqual(sceneVersion, panel.schemaVersion, "序列化不应改写传入的面板对象");
        }

        [Test]
        public void UnversionedRootKeepsProjectAndNestedExtensions()
        {
            const string json = "{\"project\":{\"flag\":81},\"logConfig\":{\"extra\":\"自定义\"}}";
            var panel = new UPGameRootConfig { logConfig = new LogConfig { openError = false } };
            string output = Render(panel, json);
            StringAssert.Contains("\"flag\": 81", output);
            StringAssert.Contains("\"extra\": \"自定义\"", output);
            Assert.IsFalse(UPGameRootConfigFile.FromJson(output).logConfig.openError);
        }

        [TestCase("")]
        [TestCase("{broken")]
        [TestCase("{\"schemaVersion\":0}")]
        [TestCase("{\"schemaVersion\":777}")]
        public void SaveRefusesUnreadableOrUnsupportedRoot(string original)
        {
            var error = Assert.Throws<TargetInvocationException>(() => Render(new UPGameRootConfig(), original));
            Assert.IsInstanceOf<InvalidDataException>(error.InnerException);
        }

        [Test]
        public void StrictRootMergeRejectsBrokenDocumentsAndLeavesSettingsFallbackAlone()
        {
            const string patch = "{\"schemaVersion\":2}";
            Assert.Throws<FormatException>(() => SettingsJsonMerge.MergeObjectOrThrow("{", patch));
            Assert.Throws<FormatException>(() => SettingsJsonMerge.MergeObjectOrThrow("{} trailing", patch));
            Assert.Throws<FormatException>(() => SettingsJsonMerge.MergeObjectOrThrow("[]", patch));
            Assert.Throws<FormatException>(() => SettingsJsonMerge.MergeObjectOrThrow("{\"x\":1,\"x\":2}", patch));
            Assert.AreEqual(patch, SettingsJsonMerge.Merge("{", patch));
        }

        [Test]
        public void RootWriteCreatesOnlyOneFileAndPreservesAssetMetadata()
        {
            string root = Path.Combine(Application.temporaryCachePath, "UPandaRootEditor-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(root, UPGameRootConfigFile.SubFolder, UPGameRootConfigFile.FileName + ".json");
            try
            {
                var panel = new UPGameRootConfig();
                Invoke("WriteJson", file, Render(panel), false);
                CollectionAssert.AreEquivalent(new[] { Path.GetFullPath(file) }, Directory.GetFiles(Path.GetFullPath(root), "*", SearchOption.AllDirectories));
                File.WriteAllText(file + ".meta", "root-guid");
                panel.logConfig.logHeadFix = "更新";
                string json = Render(panel, File.ReadAllText(file));
                Invoke("WriteJson", file, json, true);
                Assert.AreEqual(panel.logConfig, UPGameRootConfigFile.FromJson(File.ReadAllText(file)).logConfig);
                Assert.AreEqual("root-guid", File.ReadAllText(file + ".meta"));
                Assert.AreEqual(2, Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Test]
        public void PlatformAlignmentPreservesEmbeddedSettingsAndUnrelatedArrays()
        {
            const string original = "{\"schemaVersion\":2,\"logConfig\":{\"logHeadFix\":\"构建日志\"},"
                                    + "\"inputBindings\":[{\"action\":\"Use\",\"custom\":\"额外属性\"}]}";
            const string target = "{\"bundleTarget\":\"Android\",\"LoadAssetPath\":\"AssetBundles/Android/\"}";
            string json = (string)Invoke("MergeRoot", original, target);
            var result = UPGameRootConfigFile.FromJson(json);
            Assert.AreEqual("Android", result.bundleTarget);
            Assert.AreEqual("构建日志", result.logConfig.logHeadFix);
            StringAssert.Contains("\"custom\": \"额外属性\"", json);
        }
    }
}
