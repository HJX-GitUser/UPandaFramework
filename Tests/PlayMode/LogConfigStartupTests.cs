using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UPandaGF.Tests
{
    /// <summary>启动时仅从根设置取得日志参数，文件测试使用独立临时目录。</summary>
    public class LogConfigStartupTests
    {
        private static readonly FieldInfo StreamingRoot = typeof(StreamingAssetsLoader)
            .GetField("streamingAssetsPath", BindingFlags.NonPublic | BindingFlags.Static);
        private string previousRoot;
        private string scratch;
        private LogConfig previousConfig;
        private bool wasInitialized;

        [SetUp]
        public void SetUp()
        {
            previousRoot = StreamingAssetsLoader.StreamingAssetsPath;
            previousConfig = PLogger.cfg;
            wasInitialized = PLogger.IsInitialized;
            PLogger.cfg = new LogConfig();
            scratch = Path.Combine(Application.temporaryCachePath, "UPandaLog-" + Guid.NewGuid().ToString("N"));
            StreamingRoot.SetValue(null, scratch);
        }

        [TearDown]
        public void TearDown()
        {
            StreamingRoot.SetValue(null, previousRoot);
            PLogger.cfg = previousConfig;
            typeof(PLogger).GetProperty(nameof(PLogger.IsInitialized)).SetValue(null, wasInitialized);
            if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
        }

        [Test]
        public void DebugComponentDoesNotOwnLogSettingsOrFilePath()
        {
            foreach (var field in typeof(DebugerInit).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                Assert.AreNotEqual(typeof(LogConfig), field.FieldType, "日志设置只能由根配置持有。");
            Assert.IsNull(typeof(LogConfig).GetField("RelativePath"));
            Assert.IsNull(typeof(LogConfig).GetMethod("FromJson"));
        }

        [TestCase("{}")]
        [TestCase("{\"schemaVersion\":1}")]
        [TestCase("{\"schemaVersion\":2}")]
        public void MissingEmbeddedSettingsUseDefaults(string json)
        {
            var config = UPGameRootConfigFile.FromJson(json);
            Assert.AreEqual(UPGameRootConfig.CurrentSchemaVersion, config.schemaVersion);
            Assert.AreEqual(new LogConfig(), config.logConfig);
            Assert.IsTrue(config.logConfig.openError);
            Assert.IsFalse(config.logConfig.logSave);
            StringAssert.Contains("\"logConfig\"", UPGameRootConfigFile.ToJson(config));
        }

        [Test]
        public void PartialSettingsPreserveDefaultsAndFilterErrorsWithoutMacro()
        {
            const string json = "{\"logConfig\":{\"openError\":false,\"logHeadFix\":\"partial\"}}";
            var config = UPGameRootConfigFile.FromJson(json);
            PLogger.InitLog(config.logConfig);
            Assert.IsTrue(PLogger.IsInitialized);
            Assert.AreEqual("partial", PLogger.cfg.logHeadFix);
            Assert.IsTrue(PLogger.cfg.openWarning);
            Assert.IsFalse(PLogger.cfg.openError);
            PLogger.LogError("不应输出的测试日志");
            PLogger.Write(LogLevel.Error, "不应输出的注入日志");
        }

        [Test]
        public void FileOutputFollowsBuildSymbolAndStopsWhenTurnedOff()
        {
            var config = new LogConfig { logFileSavePath = scratch, logSave = true, saveOverwrite = true };
            string path = Path.Combine(scratch, config.LogFileName);
            try
            {
                PLogger.InitLog(config);
                Debug.Log("FILE_OUTPUT_BEFORE_STOP");
            }
            finally { PLogger.InitLog(new LogConfig()); }
            Debug.Log("FILE_OUTPUT_AFTER_STOP");
#if OPEN_PLOG
            string text = File.ReadAllText(path);
            StringAssert.Contains("FILE_OUTPUT_BEFORE_STOP", text);
            StringAssert.DoesNotContain("FILE_OUTPUT_AFTER_STOP", text);
#else
            Assert.IsFalse(File.Exists(path));
#endif
        }

        [Test]
        public void OlderRootPreservesEmbeddedSettingsInSnapshotsAndJson()
        {
            const string json = "{\"schemaVersion\":1,\"logConfig\":{\"logHeadFix\":\"根配置\",\"openLog\":false}}";
            var source = UPGameRootConfigFile.FromJson(json);
            var copy = UPGameRootConfigFile.SnapshotAndValidate(source, true);
            Assert.AreEqual(UPGameRootConfig.CurrentSchemaVersion, copy.schemaVersion);
            StringAssert.Contains("根配置", UPGameRootConfigFile.ToJson(copy));
            Assert.IsTrue(copy.logConfig.openError);
            Assert.IsTrue(copy.logConfig.openWarning);
            Assert.AreEqual("Output Log/", copy.logConfig.logFileSavePath);
            Assert.IsFalse(copy.logConfig.openLog);
            Assert.AreNotSame(source.logConfig, copy.logConfig);
            source.schemaVersion = 99;
            Assert.Throws<InvalidDataException>(() => UPGameRootConfigFile.SnapshotAndValidate(source, true));
        }

        [UnityTest]
        public IEnumerator RootUsesEmbeddedSettingsAndProtectsStartupSnapshot()
        {
            yield return CheckRootLogging(UPGameRootConfig.CurrentSchemaVersion);
        }

        [UnityTest]
        public IEnumerator OlderSceneRootUsesEmbeddedSettingsAndProtectsStartupSnapshot()
        {
            yield return CheckRootLogging(1);
        }

        private IEnumerator CheckRootLogging(int version)
        {
            var go = new GameObject("LogConfigRoot");
            go.SetActive(false);
            var root = go.AddComponent<UPGameRoot>();
            var source = new UPGameRootConfig
            {
                schemaVersion = version,
                method = AssetLoaddingMethod.NoAssetBundle,
                logConfig = new LogConfig { logHeadFix = "embedded", openError = false }
            };
            root.SetConfig(source);
            try
            {
                go.SetActive(true);
                var ready = root.WaitUntilReadyAsync();
                while (!ready.IsCompleted) yield return null;
                Assert.IsTrue(root.IsInited, ready.Exception?.ToString());
                Assert.AreEqual(UPGameRootConfig.CurrentSchemaVersion, root.Config.schemaVersion);
                Assert.IsTrue(PLogger.IsInitialized);
                Assert.AreEqual("embedded", PLogger.cfg.logHeadFix);
                Assert.IsFalse(PLogger.cfg.openError);
                PLogger.cfg.logHeadFix = "temporary";
                root.Config.logConfig.logHeadFix = "another copy";
                Assert.AreEqual("embedded", source.logConfig.logHeadFix);
                Assert.AreEqual("embedded", root.Config.logConfig.logHeadFix);
                Assert.IsFalse(Directory.Exists(scratch), "启动不得创建包内目录。");
                var shutdown = root.ShutdownAsync();
                while (!shutdown.IsCompleted) yield return null;
                Assert.IsFalse(shutdown.IsFaulted, shutdown.Exception?.ToString());
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator MissingRequiredTextStillReportsError()
        {
            LogAssert.Expect(LogType.Error, new Regex(@"RequiredProbe\.txt.*加载失败"));
            bool called = false;
            yield return StreamingAssetsLoader.LoadTextFileAsync("Data/RequiredProbe.txt", text =>
            {
                called = true;
                Assert.IsNull(text);
            });
            Assert.IsTrue(called);
        }
    }
}
