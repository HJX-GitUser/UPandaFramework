using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UPandaGF.Tests
{
    /// <summary>日志控制台回归：容量淘汰、折叠/搜索、线程队列、显隐 API 和根节点调试开关。</summary>
    public class LogConsoleRegressionTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            objects.Clear();
        }

        private static LogConsoleEntry Entry(string message, LogConsoleLevel level = LogConsoleLevel.Info, string stack = "")
        {
            return new LogConsoleEntry
            {
                Message = message,
                StackTrace = stack,
                Level = level,
                TimestampUtc = DateTime.UtcNow,
                SceneName = "test",
            };
        }

        [Test]
        public void StoreEvictsOldestByCountAndByteBudget()
        {
            var store = new LogConsoleStore(5, 0);
            for (int i = 0; i < 100; i++) store.Add(Entry("message " + i));
            Assert.AreEqual(5, store.Count);
            Assert.AreEqual(5, store.InfoCount);
            Assert.AreEqual("message 95", store.Snapshot()[0].Message);

            var bytes = new LogConsoleStore(1000, 600);
            for (int i = 0; i < 20; i++) bytes.Add(Entry("message" + i));
            Assert.Greater(bytes.Count, 0);
            Assert.Less(bytes.Count, 20);
            Assert.LessOrEqual(bytes.EstimatedBytes, 600);
        }

        [Test]
        public void CollapseGroupsBySeverityAndMessage()
        {
            var store = new LogConsoleStore();
            for (int i = 0; i < 100; i++) store.Add(Entry("repeat"));
            store.Add(Entry("repeat", LogConsoleLevel.Error, "Frame.StackTarget"));

            var visible = new List<LogConsoleEntry>();
            store.CopyVisible(visible, true, true, false, true, "");
            Assert.AreEqual(2, visible.Count);
            Assert.AreEqual(100, visible.Find(x => x.Level == LogConsoleLevel.Info).RepeatCount);
            Assert.AreEqual(1, visible.Find(x => x.Level == LogConsoleLevel.Error).RepeatCount);

            store.CopyVisible(visible, true, true, false, true, "stacktarget");
            Assert.AreEqual(1, visible.Count);
            Assert.AreEqual(LogConsoleLevel.Error, visible[0].Level);

            store.Clear();
            Assert.AreEqual(0, store.Count);
            Assert.AreEqual(0L, store.EstimatedBytes);
            Assert.AreEqual(0, store.InfoCount);
        }

        [Test]
        public void SeverityAndSearchFilterVisibleEntries()
        {
            var store = new LogConsoleStore();
            store.Add(Entry("info"));
            store.Add(Entry("warn", LogConsoleLevel.Warning));
            store.Add(Entry("error", LogConsoleLevel.Error, "stack"));

            var visible = new List<LogConsoleEntry>();
            store.CopyVisible(visible, false, true, false, false, "");
            Assert.AreEqual(1, visible.Count);
            store.CopyVisible(visible, false, false, true, true, "");
            Assert.AreEqual(2, visible.Count);
            store.CopyVisible(visible, false, true, true, true, "err");
            Assert.AreEqual(1, visible.Count);
        }

        [Test]
        public void VisibleRangeIsBoundedByViewportAndOverscan()
        {
            int first, last;
            LogConsoleStore.GetVisibleRange(3000, 40000f, 40f, 400f, out first, out last);
            Assert.AreEqual(998, first);
            Assert.AreEqual(1012, last);

            LogConsoleStore.GetVisibleRange(0, 0f, 40f, 400f, out first, out last);
            Assert.AreEqual(0, first);
            Assert.AreEqual(0, last);
        }

        private UPandaLogConsole CreateConsole()
        {
            var go = new GameObject("LogConsoleTest");
            objects.Add(go);
            var console = go.AddComponent<UPandaLogConsole>();
            console.enabled = false; // 测试期间不接管 Unity 自身日志
            // 日志面板会把显示偏好写进 PlayerPrefs；测试必须显式重置，避免受宿主上一次会话影响。
            console.SetSeverity(true, true, true);
            console.SetCollapse(false);
            console.SetFilter("");
            console.Clear();
            return console;
        }

        [UnityTest]
        public IEnumerator WorkerBurstIsBoundedAndDrainedInBatches()
        {
            var console = CreateConsole();
            console.MaxQueuedEntries = 10;
            console.MaxStoredEntries = 5;
            console.MaxDrainPerFrame = 3;

            Task task = Task.Run(() =>
            {
                for (int i = 0; i < 100; i++) console.Capture("worker " + i, "", LogConsoleLevel.Info);
            });
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) throw task.Exception;

            Assert.LessOrEqual(console.PendingCount, 10);
            Assert.Greater(console.DroppedCount, 0);

            console.ProcessPending(3);
            Assert.LessOrEqual(console.RetainedCount, 5);
            while (console.PendingCount > 0) console.ProcessPending(3);
            Assert.AreEqual(0, console.PendingCount);
            Assert.AreEqual(5, console.RetainedCount);

            console.Clear();
            Assert.AreEqual(0, console.RetainedCount);
            Assert.AreEqual(0, console.PendingCount);
        }

        [Test]
        public void PendingQueueAlsoHasAByteBudget()
        {
            var console = CreateConsole();
            console.MaxQueuedEntries = 1000;
            console.MaxQueuedBytes = 1024L * 1024L;
            string text = new string('x', 32000);
            for (int i = 0; i < 40; i++) console.Capture(text, text, LogConsoleLevel.Info);

            Assert.Less(console.PendingCount, 40);
            Assert.Greater(console.DroppedCount, 0);
        }

        [Test]
        public void ShowHideClearAndFilterWork()
        {
            var console = CreateConsole();
            console.Capture("hello", "", LogConsoleLevel.Info);
            console.ProcessPending(10);
            Assert.AreEqual(1, console.RetainedCount);

            console.Show();
            Assert.IsTrue(console.IsVisible);
            Assert.AreEqual(1, console.SnapshotVisible().Count);

            console.SetFilter("missing");
            Assert.AreEqual(0, console.SnapshotVisible().Count);
            console.SetFilter("hello");
            Assert.AreEqual(1, console.SnapshotVisible().Count);

            console.Hide();
            Assert.IsFalse(console.IsVisible);

            console.Clear();
            Assert.AreEqual(0, console.RetainedCount);
        }

        [UnityTest]
        public IEnumerator VisibleConsoleDrawsGuiWithoutExternalAssets()
        {
            var console = CreateConsole();
            console.enabled = true;
            console.Show();
            console.SetFilter("drawn message");
            console.Capture("drawn message", "Frame.Stack", LogConsoleLevel.Info);
            console.ProcessPending(10);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(console.IsVisible);
            Assert.AreEqual(1, console.SnapshotVisible().Count);
            console.Hide();
            console.enabled = false;
        }

        [UnityTest]
        public IEnumerator SettingsAndDiagnosticsPagesRenderWithoutErrors()
        {
            var console = CreateConsole();
            console.enabled = true;
            console.Show();
            console.ShowScene = true;
            console.ShowFps = true;
            console.PauseCapture = true;
            console.PanelScale = 1.15f;
            console.OpenSettings();
            yield return null;
            yield return null;
            console.OpenDiagnostics();
            yield return null;
            yield return null;
            Assert.IsTrue(console.IsVisible);
            Assert.IsTrue(console.ShowScene);
            Assert.IsTrue(console.ShowFps);
            Assert.IsTrue(console.PauseCapture);
            Assert.AreEqual(1.15f, console.PanelScale, 0.001f);

            console.ShowScene = false;
            console.ShowFps = false;
            console.PauseCapture = false;
            console.PanelScale = 1f;
            console.Hide();
            console.enabled = false;
        }
        [Test]
        public void ErrorOpensConsoleOnlyWhenEnabled()
        {
            var console = CreateConsole();
            console.OpenOnError = true;
            console.Capture("boom", "", LogConsoleLevel.Error);
            console.ProcessPending(10);
            Assert.IsTrue(console.IsVisible);

            console.Hide();
            console.OpenOnError = false;
            console.Capture("boom2", "", LogConsoleLevel.Error);
            console.ProcessPending(10);
            Assert.IsFalse(console.IsVisible);
        }

        [UnityTest]
        public IEnumerator DisabledRootRejectsErrorsAndManualOpenOnPreinstalledConsole()
        {
            // 模拟场景按 true 预挂控制台，Player 在配置阶段读到 false。
            var go = new GameObject("DisabledDebugRoot");
            objects.Add(go);
            go.SetActive(false);
            var root = go.AddComponent<UPGameRoot>();
            root.Config.EnableDebugModel = true;
            var child = new GameObject("LogConsole");
            child.transform.SetParent(go.transform, false);
            var console = child.AddComponent<UPandaLogConsole>();
            console.OpenOnError = true;
            root.logConsole = console;
            root.SetConfig(new UPGameRootConfig
            {
                method = AssetLoaddingMethod.NoAssetBundle,
                EnableDebugModel = false,
            });
            go.SetActive(true);
            Task ready = root.WaitUntilReadyAsync();
            while (!ready.IsCompleted) yield return null;
            yield return null;
            bool started = root.IsInited && !root.Config.EnableDebugModel;

            console.Capture("automatic", "", LogType.Error);
            console.ProcessPending(int.MaxValue);
            bool autoOpened = console.IsVisible;
            console.Hide();
            console.Show();
            bool manuallyOpened = console.IsVisible;
            console.Hide();
            console.Toggle();
            bool toggled = console.IsVisible;
            console.Hide();
            console.OpenSettings();
            bool settingsOpened = console.IsVisible;
            console.Hide();
            console.OpenDiagnostics();
            bool diagnosticsOpened = console.IsVisible;
            console.Hide();

            // 即使外部重新启用组件、显式初始化，也不能恢复订阅或接受后台线程入队。
            console.enabled = false;
            console.enabled = true;
            console.Initialize();
            Debug.Log("DisabledConsoleSubscriptionProbe");
            int pending = console.PendingCount;
            Task capture = Task.Run(() => console.Capture("background", "", LogType.Exception));
            while (!capture.IsCompleted) yield return null;
            int accepted = console.PendingCount + console.RetainedCount;

            // 独立控制台可以使用，运行中挂到根下时必须立即收起并清空旧记录。
            var added = new GameObject("LateConsole");
            objects.Add(added);
            var other = added.AddComponent<UPandaLogConsole>();
            other.Show();
            bool standaloneOpened = other.IsVisible;
            other.Capture("before parenting", "", LogType.Log);
            added.transform.SetParent(go.transform, false);
            other.Capture("after parenting", "", LogType.Log);
            other.Show();
            bool blockedAfterParenting = !other.IsVisible && other.PendingCount == 0;
            Task shutdown = root.ShutdownAsync();
            while (!shutdown.IsCompleted) yield return null;

            Assert.IsTrue(started, ready.Exception?.ToString());
            Assert.IsFalse(shutdown.IsFaulted, shutdown.Exception?.ToString());
            Assert.IsFalse(capture.IsFaulted, capture.Exception?.ToString());
            Assert.IsFalse(autoOpened, "预挂控制台不应因错误自动显示。");
            Assert.IsFalse(manuallyOpened || toggled || settingsOpened || diagnosticsOpened, "手动入口必须遵守根开关。");
            Assert.AreEqual(0, pending, "重新启用组件不能恢复日志订阅。");
            Assert.AreEqual(0, accepted, "已禁用的控制台不能接收后台日志。");
            Assert.IsTrue(standaloneOpened, "独立控制台不受其他根节点影响。");
            Assert.IsTrue(blockedAfterParenting, "动态挂入的控制台也必须遵守根开关。");
        }

        [UnityTest]
        public IEnumerator EnabledRootAllowsReferencedConsoleUntilShutdown()
        {
            var external = new GameObject("ReferencedConsole");
            objects.Add(external);
            var console = external.AddComponent<UPandaLogConsole>();
            console.OpenOnError = true;

            var go = new GameObject("EnabledDebugRoot");
            objects.Add(go);
            go.SetActive(false);
            var root = go.AddComponent<UPGameRoot>();
            root.logConsole = console; // 显式引用的控制台可以在根层级之外。
            root.SetConfig(new UPGameRootConfig
            {
                method = AssetLoaddingMethod.NoAssetBundle,
                EnableDebugModel = true,
            });
            go.SetActive(true);
            Task ready = root.WaitUntilReadyAsync();
            while (!ready.IsCompleted) yield return null;
            bool started = root.IsInited;

            console.Clear();
            Debug.Log("EnabledConsoleSubscriptionProbe");
            bool subscribed = console.PendingCount > 0;
            console.Capture("allowed", "", LogType.Error);
            console.ProcessPending();
            bool opened = console.IsVisible && console.ErrorCount > 0;
            console.Capture("pending", "", LogType.Error);

            Task shutdown = root.ShutdownAsync();
            while (!shutdown.IsCompleted) yield return null;
            Assert.IsTrue(started, ready.Exception?.ToString());
            Assert.IsFalse(shutdown.IsFaulted, shutdown.Exception?.ToString());
            Assert.IsTrue(subscribed, "配置确认允许调试后，预挂实例应恢复订阅。");
            Assert.IsTrue(opened, "允许调试时，错误仍应自动打开控制台。");
            Assert.IsFalse(console.IsVisible, "关闭根节点时必须收起已打开的面板。");
            console.Capture("after shutdown", "", LogType.Error);
            Assert.AreEqual(0, console.PendingCount);
            Assert.AreEqual(0, console.RetainedCount);
            console.Show();
            Assert.IsFalse(console.IsVisible, "已关闭的根节点不能重新打开面板。");
        }
    }
}

