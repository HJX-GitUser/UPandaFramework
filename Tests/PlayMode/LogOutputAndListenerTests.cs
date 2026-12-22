using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Devices = UnityEngine.InputSystem.InputSystem;
#endif

namespace UPandaGF.Tests
{
    public class LogOutputAndListenerTests
    {
        private GameObject owner;
        private string directoryName;
        private string scratch;

        [SetUp]
        public void SetUp()
        {
            owner = new GameObject("LogOutputTest");
            directoryName = "UPandaLogTest-" + Guid.NewGuid().ToString("N");
            scratch = Path.GetFullPath(Path.Combine(Application.persistentDataPath, directoryName));
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(owner);
            if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            // 兼容回归前的实现，测试失败也不在宿主工程目录留下日志。
            if (Directory.Exists(directoryName)) Directory.Delete(directoryName, true);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DisplayedDirectoryMatchesActualWriter(bool absolute)
        {
            var config = new LogConfig { logFileSavePath = absolute ? scratch : directoryName };
            var helper = owner.AddComponent<PLogHelper>();
            helper.useBackgroundThread = false;
            helper.InitLogFileModule(config.logFileSavePath, "probe.log");
            Assert.AreEqual(scratch, config.LogFileSavePath);
            Assert.AreEqual(Path.Combine(scratch, "probe.log"), helper.LogFilePath);
            Debug.Log("OUTPUT_DIRECTORY_PROBE");
            helper.StopSafely();
            StringAssert.Contains("OUTPUT_DIRECTORY_PROBE", File.ReadAllText(helper.LogFilePath));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnwritableOrInvalidReplacementStopsOldWriterAndAllowsRecovery(bool invalidPath)
        {
            var helper = owner.AddComponent<PLogHelper>();
            helper.useBackgroundThread = false;
            helper.InitLogFileModule(scratch, "old.log");
            var oldFile = helper.LogFilePath;
            // 已存在的普通文件不能同时作为目录，不依赖当前用户权限。
            LogAssert.Expect(LogType.Warning, new Regex(@"\[PLogger\].*已跳过文件落盘"));
            helper.InitLogFileModule(invalidPath ? "\0" : oldFile, "failed.log");
            Assert.IsFalse(helper.IsRunning);
            Assert.IsNull(helper.LogFilePath);
            Debug.Log("OUTPUT_MUST_NOT_LEAK");
            Assert.AreEqual(0, helper.PendingCount);
            helper.InitLogFileModule(scratch, "new.log");
            Assert.IsTrue(helper.IsRunning);
            helper.StopSafely();
            StringAssert.DoesNotContain("OUTPUT_MUST_NOT_LEAK", File.ReadAllText(oldFile));
            StringAssert.DoesNotContain("OUTPUT_MUST_NOT_LEAK", File.ReadAllText(helper.LogFilePath));
        }

        private LogListenerManager CreateListener()
        {
            var manager = owner.AddComponent<LogListenerManager>();
            manager.autoStart = false;
            manager.logPanel = owner;
            manager.updateInterval = 0;
            manager.SendMessage("Start");
            manager.ClearLogs();
            return manager;
        }

        [Test]
        public void SelfBoundPanelRemainsActiveForShortcutsAndExplicitShowIsIdempotent()
        {
            var manager = CreateListener();
            Assert.IsTrue(owner.activeSelf);
            Assert.IsFalse(manager.IsPanelVisible);
            manager.ShowPanel();
            manager.ShowPanel();
            Assert.IsTrue(manager.IsPanelVisible);
            manager.HidePanel();
            Assert.IsFalse(manager.IsPanelVisible);
            Assert.IsTrue(owner.activeSelf);
        }

        [Test]
        public void ConcurrentBurstIsBoundedAndContinuesWithoutNewMessagesOrText()
        {
            var manager = CreateListener();
            // 默认只保留最近 4096 条，每帧最多消费 128 条。
            Parallel.For(0, 4, worker =>
            {
                for (int i = 0; i < 1200; i++) manager.AddLog("burst" + worker);
            });
            Assert.AreEqual(4096, manager.PendingCount);
            Assert.AreEqual(704, manager.DroppedCount);
            manager.SendMessage("Update");
            Assert.AreEqual(128, manager.LogCount);
            Assert.AreEqual(4096 - 128, manager.PendingCount);
            for (int i = 0; i < 32; i++) manager.SendMessage("Update");
            Assert.AreEqual(4096, manager.LogCount);
            Assert.AreEqual(0, manager.PendingCount);
            manager.ClearLogs();
            manager.SendMessage("Update");
            Assert.AreEqual(0, manager.LogCount);
            Assert.AreEqual(0, manager.DroppedCount);
        }

        [Test]
        public void BurstKeepsNewestMessagesAndRebuildsDisplayAfterFilterChanges()
        {
            var manager = CreateListener();
            manager.logText = new GameObject("Output", typeof(RectTransform)).AddComponent<Text>();
            manager.logText.transform.SetParent(owner.transform, false);
            manager.maximumQueuedLogs = 3;
            manager.maxDisplayLines = 2;
            manager.ShowPanel();
            manager.ClearLogs();
            manager.AddLog("discarded-oldest");
            manager.AddLog("hidden-first");
            manager.AddLog("visible-second");
            manager.AddLog("visible-third");
            manager.SendMessage("Update");
            Assert.AreEqual(1, manager.DroppedCount);
            StringAssert.DoesNotContain("hidden-first", manager.logText.text);
            StringAssert.Contains("visible-third", manager.logText.text);
            manager.filterInput = new GameObject("Filter", typeof(RectTransform)).AddComponent<InputField>();
            manager.filterInput.transform.SetParent(owner.transform, false);
            manager.filterInput.text = "first";
            manager.SendMessage("OnFilterChanged", "first");
            manager.SendMessage("Update");
            StringAssert.Contains("hidden-first", manager.logText.text);
            StringAssert.DoesNotContain("visible-third", manager.logText.text);
        }

        [UnityTest]
        public IEnumerator SwitchingFilesReadsNewLinesAndReleasesBothHandles()
        {
            Directory.CreateDirectory(scratch);
            string first = Path.Combine(scratch, "first.log");
            string second = Path.Combine(scratch, "second.log");
            File.WriteAllText(first, "OLD_SESSION_MARKER\n");
            File.WriteAllText(second, string.Empty);
            var manager = owner.AddComponent<LogListenerManager>();
            manager.autoStart = false;
            manager.logPanel = owner;
            manager.logText = new GameObject("Output", typeof(RectTransform)).AddComponent<Text>();
            manager.logText.transform.SetParent(owner.transform, false);
            manager.updateInterval = 0;
            yield return null;
            manager.ShowPanel();
            manager.SetLogFilePath(Path.Combine(directoryName, "first.log"));
            Assert.AreEqual(first, manager.CurrentLogPath);
            yield return WaitForText(manager, "OLD_SESSION_MARKER");
            manager.SetLogFilePath(second);
            Assert.AreEqual(second, manager.CurrentLogPath);
            using (File.Open(first, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            manager.ClearLogs();
            File.AppendAllText(first, "STALE_MARKER\n");
            File.AppendAllText(second, "NEW_SESSION_MARKER\n");
            yield return WaitForText(manager, "NEW_SESSION_MARKER");
            StringAssert.DoesNotContain("STALE_MARKER", manager.logText.text);
            manager.StopListening();
            using (File.Open(second, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }

        private static IEnumerator WaitForText(LogListenerManager manager, string marker)
        {
            float deadline = Time.realtimeSinceStartup + 4f;
            while (!manager.logText.text.Contains(marker) && Time.realtimeSinceStartup < deadline)
                yield return null;
            StringAssert.Contains(marker, manager.logText.text);
        }

#if ENABLE_INPUT_SYSTEM
        [Test]
        public void NewKeyboardRequiresControlAndRespectsConfiguredToggleKey()
        {
            var manager = CreateListener();
            var keyboard = Devices.AddDevice<Keyboard>();
            try
            {
                if (!keyboard.enabled) Devices.EnableDevice(keyboard);
                InputState.Change(keyboard, new KeyboardState(Key.F12), InputUpdateType.Dynamic);
                manager.SendMessage("Update");
                Assert.IsFalse(manager.IsPanelVisible);
                InputState.Change(keyboard, new KeyboardState(), InputUpdateType.Dynamic);
                InputState.Change(keyboard, new KeyboardState(Key.RightCtrl, Key.F12), InputUpdateType.Dynamic);
                manager.SendMessage("Update");
                Assert.IsTrue(manager.IsPanelVisible);
                manager.ctrlRequired = false;
                manager.toggleKey = KeyCode.BackQuote;
                InputState.Change(keyboard, new KeyboardState(Key.Backquote), InputUpdateType.Dynamic);
                manager.SendMessage("Update");
                Assert.IsFalse(manager.IsPanelVisible);
                manager.toggleKey = KeyCode.Alpha2;
                InputState.Change(keyboard, new KeyboardState(Key.Digit2), InputUpdateType.Dynamic);
                manager.SendMessage("Update");
                Assert.IsTrue(manager.IsPanelVisible);
            }
            finally { Devices.RemoveDevice(keyboard); }
        }
#endif
    }
}
