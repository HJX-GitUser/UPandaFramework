using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UPandaGF;

namespace UPandaGF.Tests
{
    [UILoadInfo(E_UI_Layer.Background, AssetLoadMethod.Resources, "UI/Phase2Background")]
    public class Phase2BackgroundPanel : BasePanel
    {
        public Action WhenPaused;
        public override void OnPause() { WhenPaused?.Invoke(); }
        public override void OnOpen(object panelArg = null) { }
        public override void OnClose() { }
    }

    [UILoadInfo(E_UI_Layer.Main, AssetLoadMethod.Resources, "UI/Phase2Main")]
    public class Phase2MainPanel : BasePanel
    {
        public int Paused;
        public int Resumed;
        public readonly List<string> Calls = new List<string>();
        public override void OnOpen(object panelArg = null) { Calls.Add("Open"); }
        public override void OnClose() { }
        public override void OnPause() { Paused++; Calls.Add("Pause"); }
        public override void OnResume() { Resumed++; Calls.Add("Resume"); }
    }

    [UILoadInfo(E_UI_Layer.Popup, AssetLoadMethod.Resources, "UI/Phase2Popup",
        modal = true, pauseGame = true)]
    public class Phase2PopupPanel : BasePanel
    {
        public Action WhenClosed;
        public override void OnOpen(object panelArg = null) { }
        public override void OnClose() { WhenClosed?.Invoke(); }
    }

    [UILoadInfo(E_UI_Layer.Popup, AssetLoadMethod.Resources, "UI/Phase2Blocking",
        modal = true, closeOnBack = false)]
    public class Phase2BlockingPanel : BasePanel
    {
        public override void OnOpen(object panelArg = null) { }
        public override void OnClose() { }
    }

    [UILoadInfo(E_UI_Layer.Guide, AssetLoadMethod.Resources, "UI/Phase2Guide")]
    public class Phase2GuidePanel : BasePanel
    {
        public override void OnOpen(object panelArg = null) { }
        public override void OnClose() { }
    }

    [UILoadInfo(E_UI_Layer.Toast, AssetLoadMethod.Resources, "UI/Phase2Toast")]
    public class Phase2ToastPanel : BasePanel
    {
        public override void OnOpen(object panelArg = null) { }
        public override void OnClose() { }
    }

    [UILoadInfo(E_UI_Layer.Main, AssetLoadMethod.Resources, "UI/Phase3Pooled", pool = true)]
    public class Phase3PooledPanel : BasePanel
    {
        public Action WhenClosed;
        public override void OnRefresh(object panelArg = null) => (panelArg as Action)?.Invoke();
        public bool HasButton(string name) => TryGetControl(name, out UnityEngine.UI.Button _);
        public int Opened;
        public int Closed;
        public readonly UnityEngine.UI.Button.ButtonClickedEvent Click = new UnityEngine.UI.Button.ButtonClickedEvent();
        public int InstanceHits, OpenHits;
        public UIEventScope CurrentScope => OpenEvents;
        protected override void OnAwake() { Events.Listen(Click, () => InstanceHits++); }
        public override void OnOpen(object panelArg = null)
        {
            Opened++;
            OpenEvents.Listen(Click, () => OpenHits++);
        }
        public override void OnClose() { Closed++; WhenClosed?.Invoke(); WhenClosed = null; }
    }

    /// <summary>
    /// Phase 2 层栈、模态暂停/恢复、返回键、Toast 与句柄代次回归。
    /// </summary>
    public class UIPhase2LayerStackTests
    {
        private sealed class CaptureLog : ILogService
        {
            public readonly List<string> Errors = new List<string>();
            public bool IsEnabled(LogLevel level) { return true; }
            public void Log(LogLevel level, object message)
            {
                if (level == LogLevel.Error || level == LogLevel.Exception)
                    Errors.Add(message != null ? message.ToString() : "null");
            }
            public void LogException(Exception exception) { Errors.Add(exception != null ? exception.ToString() : "null"); }
        }

        private sealed class DeferredAssets : IAssetService
        {
            public bool CompleteInline;
            public readonly Queue<TaskCompletionSource<UnityEngine.Object>> Requests =
                new Queue<TaskCompletionSource<UnityEngine.Object>>();
            public int Released;

            public TaskCompletionSource<UnityEngine.Object> Next()
            {
                Assert.Greater(Requests.Count, 0, "没有待完成的资源请求");
                return Requests.Dequeue();
            }

            public Task<AssetLease<T>> AcquireAsync<T>(string path, AssetLoadMethod method = AssetLoadMethod.Resources,
                CancellationToken token = default) where T : UnityEngine.Object
            {
                TaskCompletionSource<UnityEngine.Object> request =
                    new TaskCompletionSource<UnityEngine.Object>(CompleteInline
                        ? TaskCreationOptions.None : TaskCreationOptions.RunContinuationsAsynchronously);
                Requests.Enqueue(request);
                return Await<T>(request.Task);
            }

            private async Task<AssetLease<T>> Await<T>(Task<UnityEngine.Object> loading) where T : UnityEngine.Object
            {
                UnityEngine.Object asset = await loading;
                return asset != null ? new AssetLease<T>((T)asset, () => Released++) : null;
            }
        }

        private sealed class FakePause : IPauseService
        {
            public int Holds;
            public bool IsPaused => Holds > 0;
            public IDisposable Pause(string reason = "Gameplay")
            {
                Holds++;
                return new DisposableAction(() => Holds = Math.Max(0, Holds - 1));
            }
        }

        private sealed class FakeInput : IInputService
        {
            public int Contexts;
            public bool Cancel;
            public event Action BindingsChanged;
            public float GetAxis(string action, string context = InputContexts.Gameplay) { return 0f; }
            public bool GetButton(string action, string context = InputContexts.Gameplay) { return false; }
            public bool GetButtonDown(string action, string context = InputContexts.Gameplay) => Cancel && action == "Cancel";
            public bool GetButtonUp(string action, string context = InputContexts.Gameplay) { return false; }
            public void Bind(InputBinding binding) { BindingsChanged?.Invoke(); }
            public bool Unbind(string action, string context = InputContexts.Gameplay) { return false; }
            public System.Collections.Generic.IReadOnlyList<InputBinding> GetBindings()
            {
                return System.Array.Empty<InputBinding>();
            }
            public InputRebindResult TryRebind(InputBinding binding, bool allowReservedKey = false) { return InputRebindResult.Success; }
            public bool TryCaptureKey(out KeyCode key) { key = KeyCode.None; return false; }
            public bool ResetToDefaults() { return false; }
            public System.Collections.Generic.IReadOnlyList<InputBinding> GetDefaultBindings()
            {
                return System.Array.Empty<InputBinding>();
            }
            public InputBinding[] ExportOverrides() { return System.Array.Empty<InputBinding>(); }
            public void ApplyOverrides(System.Collections.Generic.IEnumerable<InputBinding> overrides) { }
            public IDisposable PushContext(string context, bool blockLower = true)
            {
                Contexts++;
                return new DisposableAction(() => Contexts = Math.Max(0, Contexts - 1));
            }
        }

        private sealed class FakeServices : IGameServices
        {
            public IAssetService Assets { get; set; }
            public ILogService Log { get; set; }
            public IPauseService Pause { get; set; }
            public IInputService Input { get; set; }
            public ISettingsService Settings => null;
            public ILocalizationService Localization => null;
            public IAudioService Audio => null;
            public ISaveService Saves => null;
            public ISceneService Scenes => null;
            public IGameClock Clock => null;
            public ITimerService Timer => null;
            public IConfigService Config => null;
            public IGameFlowService Flow => null;
            public IAppLifecycle AppLifecycle => null;
            public IHttpService Http => null;
            public IPoolService Pools => null;
        }

        private UIManager ui;
        private DeferredAssets assets;
        private CaptureLog log;
        private FakePause pause;
        private FakeInput input;
        private GameObject prefab;
        private readonly List<GameObject> objects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            GameObject uiObject = new GameObject("Phase2UI");
            objects.Add(uiObject);
            ui = uiObject.AddComponent<UIManager>();
            assets = new DeferredAssets();
            log = new CaptureLog();
            pause = new FakePause();
            input = new FakeInput();
            ui.Configure(new FakeServices { Assets = assets, Log = log, Pause = pause, Input = input });
            ui.Init();

            prefab = new GameObject("Phase2PanelPrefab", typeof(RectTransform));
            objects.Add(prefab);
        }

        [TearDown]
        public void TearDown()
        {
            if (ui != null) ui.Shutdown();
            for (int i = 0; i < objects.Count; i++)
                if (objects[i] != null) UnityEngine.Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        private static IEnumerator Wait(Task task, float seconds = 10f)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(task.IsCompleted, "UI 异步请求没有结束");
            if (task.IsFaulted) throw task.Exception;
        }

        [UnityTest]
        public IEnumerator FiveLayersAndCloseTopCloseAllKeepOrder()
        {
            Task<UIPanelHandle<Phase2BackgroundPanel>> background = ui.OpenAsync<Phase2BackgroundPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(background);

            Task<UIPanelHandle<Phase2MainPanel>> main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);

            Task<UIPanelHandle<Phase2PopupPanel>> popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);

            Task<UIPanelHandle<Phase2GuidePanel>> guide = ui.OpenAsync<Phase2GuidePanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(guide);

            Task<UIPanelHandle<Phase2ToastPanel>> toast = ui.OpenAsync<Phase2ToastPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(toast);

            Assert.IsNotNull(background.Result);
            Assert.IsNotNull(main.Result);
            Assert.IsNotNull(popup.Result);
            Assert.IsNotNull(guide.Result);
            Assert.IsNotNull(toast.Result);
            Assert.AreEqual(E_UI_Layer.Background, background.Result.Layer);
            Assert.AreEqual(E_UI_Layer.Main, main.Result.Layer);
            Assert.AreEqual(E_UI_Layer.Popup, popup.Result.Layer);
            Assert.AreEqual(E_UI_Layer.Guide, guide.Result.Layer);
            Assert.AreEqual(E_UI_Layer.Toast, toast.Result.Layer);

            IReadOnlyList<UIPanelHandle> open = ui.GetOpenPanels();
            Assert.AreEqual(5, open.Count);
            Assert.AreEqual(E_UI_Layer.Toast, open[4].Layer);

            Assert.IsTrue(ui.CloseTop(E_UI_Layer.Popup));
            Assert.IsNull(ui.GetPanel<Phase2PopupPanel>());
            Assert.IsNotNull(ui.GetPanel<Phase2GuidePanel>());

            Assert.AreEqual(1, ui.CloseAll(E_UI_Layer.Main));
            Assert.IsNull(ui.GetPanel<Phase2MainPanel>());
            Assert.IsNotNull(ui.GetPanel<Phase2BackgroundPanel>());
            Assert.IsNotNull(ui.GetPanel<Phase2GuidePanel>());
        }

        [UnityTest]
        public IEnumerator ClosingModalInsidePauseDoesNotBlockRemainingPanels()
        {
            var background = ui.OpenAsync<Phase2BackgroundPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(background);
            var main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);

            // 暂停回调同步改变层栈，外层刷新不得继续使用已失效的遮挡顺序。
            background.Result.Panel.WhenPaused = () => ui.ClosePanel(typeof(Phase2PopupPanel));
            var popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);
            Assert.IsNull(popup.Result);
            Assert.IsNull(ui.GetPanel<Phase2PopupPanel>());
            Assert.AreEqual(0, main.Result.Panel.Paused);
            Assert.IsTrue(main.Result.Panel.GetComponent<CanvasGroup>().interactable);
            Assert.AreEqual(0, pause.Holds);
            Assert.AreEqual(0, input.Contexts);
        }

        [UnityTest]
        public IEnumerator StandaloneOverlayOwnsOnlyItsCanvasAndPendingRequests()
        {
            var host = StandaloneUI.Create(ui.gameObject.scene, new Vector2(1440, 810), assets, log);
            var manager = host.Manager;
            try
            {
                Assert.AreEqual(RenderMode.ScreenSpaceOverlay, manager.uiCanvas.renderMode);
                Assert.IsNull(manager.uiCamera);
                Assert.AreEqual(new Vector2(1440, 810), manager.GetComponent<UnityEngine.UI.CanvasScaler>().referenceResolution);
                Assert.IsNotNull(manager.transform.Find("Popup"));
                var opened = manager.OpenAsync<Phase3PooledPanel>();
                assets.Next().SetResult(prefab);
                yield return Wait(opened);
                Assert.IsNull(opened.Result.Panel.Services);
                yield return Wait(opened.Result.CloseAsync());
                var late = manager.OpenAsync<Phase2MainPanel>();
                var request = assets.Next();
                host.Dispose();
                host.Dispose();
                request.SetResult(prefab);
                yield return Wait(late);
                Assert.IsNull(late.Result);
                for (int i = 0; i < 30 && assets.Released < 2; i++) yield return null;
                Assert.AreEqual(2, assets.Released, "清池和迟到的加载各归还一次");
                Assert.IsTrue(manager == null);
                Assert.IsTrue(ui != null && ui.uiCanvas != null, "不得关闭其他管理器");
            }
            finally { host.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ConsoleDiagnosticsObserveStandaloneUIWithoutStartingGameRoot()
        {
            Assert.IsNull(UnityEngine.Object.FindObjectOfType<UPGameRoot>());
            var opened = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(opened);
            var host = new GameObject("DiagnosticProbe");
            objects.Add(host);
            host.SetActive(false);
            var console = host.AddComponent<UPandaLogConsole>();
            var method = typeof(UPandaLogConsole).GetMethod("GetDiagnostics",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(method);
            var snapshot = (FrameworkDiagnosticsSnapshot)method.Invoke(console, null);
            Assert.IsNull(UnityEngine.Object.FindObjectOfType<UPGameRoot>(), "查看诊断不能启动游戏根");
            Assert.AreEqual(1, snapshot.OpenPanels);
            Assert.AreEqual("UI/Phase2Main", snapshot.UI.Panels[0].Key);
        }

        [UnityTest]
        public IEnumerator ScopedPoolCyclesDoNotAccumulateCloseCallbacks()
        {
            using (var scope = new LifetimeScope("长驻场景"))
            {
                var first = ui.OpenInScopeAsync<Phase3PooledPanel>(scope);
                assets.Next().SetResult(prefab);
                yield return Wait(first);
                var panel = first.Result.Panel;
                ui.ClosePanel<Phase3PooledPanel>();
                // 首次加载和预热不计入采样。池命中时在同一帧完成，避免跨帧混入其他系统的分配。
                const int cycles = 256;
                var watch = new System.Diagnostics.Stopwatch();
                var counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
                var allocated = counter == null ? null : (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
                long probe = allocated?.Invoke() ?? 0;
                GC.KeepAlive(new byte[1024]);
                if (allocated != null && allocated() == probe) allocated = null;
                long heap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                int collections = GC.CollectionCount(0);
                long before = allocated?.Invoke() ?? 0;
                watch.Start();
                for (int i = 0; i < cycles; i++)
                {
                    var task = ui.OpenInScopeAsync<Phase3PooledPanel>(scope);
                    if (!task.IsCompleted || !ReferenceEquals(task.Result?.Panel, panel))
                        Assert.Fail("预热后的池化面板未同步复用");
                    ui.ClosePanel<Phase3PooledPanel>();
                }
                watch.Stop();
                long bytes = allocated == null ? -1 : allocated() - before;
                heap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - heap;
                collections = GC.CollectionCount(0) - collections;
                int retained = scope.DiagnosticOwnedCount;
                Debug.Log($"[UPandaPerf] cycles={cycles} totalMs={watch.Elapsed.TotalMilliseconds:F3} allocatedBytes={bytes} heapDelta={heap} collections={collections} retained={retained}");
                Assert.AreEqual(0, retained, "已关闭面板不应在长驻作用域中累积关闭回调");
                Assert.AreEqual(cycles, ui.CaptureDiagnostics().PoolHits);
                Assert.AreEqual(1, ui.CaptureDiagnostics().InstancesCreated);
                Assert.AreEqual(0, assets.Released);
                // 低内存清池不会清空面板注册，加载中的请求仍应完成。
                var main = ui.OpenAsync<Phase2MainPanel>();
                var request = assets.Next();
                ui.ClearPanelPool();
                request.SetResult(prefab);
                yield return Wait(main);
                yield return null;
                Assert.IsTrue(main.Result.IsOpen);
                Assert.AreEqual(0, ui.DiagnosticPooledPanelCount);
                Assert.AreEqual(1, assets.Released);
                ui.ResetForHotUpdate();
                yield return null;
                Assert.AreEqual(2, assets.Released);
            }
        }

        [UnityTest]
        public IEnumerator ReducingPoolLimitReleasesIdleLeasesWithoutClosingLivePanels()
        {
            var first = ui.OpenAsync<Phase3PooledPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(first);
            ui.ClosePanel<Phase3PooledPanel>();
            var main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);
            ui.MaxPooledPerPath = 0;
            Assert.AreEqual(0, ui.CaptureDiagnostics().PooledPanels);
            yield return null;
            Assert.AreEqual(1, assets.Released);
            Assert.IsTrue(main.Result.IsOpen);
        }

        [UnityTest]
        public IEnumerator ZeroCapacityDestroysPanelAndReturnsLease()
        {
            ui.MaxPooledPerPath = 0;
            var first = ui.OpenAsync<Phase3PooledPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(first);
            var original = first.Result.Panel;
            yield return Wait(first.Result.CloseAsync());
            yield return null;
            Assert.IsTrue(original == null);
            Assert.AreEqual(1, assets.Released);
            var snapshot = ui.CaptureDiagnostics();
            Assert.AreEqual(0, snapshot.PooledPanels);
            Assert.AreEqual(0, snapshot.Pool.Count);
            Assert.AreEqual(0, snapshot.PoolHits);
            Assert.AreEqual(1, snapshot.PoolMisses);
            Assert.AreEqual(1, snapshot.InstancesDestroyed);
        }

        [UnityTest]
        public IEnumerator ModalAlreadyOpenPausesNewLowerPanelAfterOnOpen()
        {
            var popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);
            var main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);
            var panel = main.Result.Panel;
            var group = panel.GetComponent<CanvasGroup>();
            CollectionAssert.AreEqual(new[] { "Open", "Pause" }, panel.Calls);
            Assert.IsFalse(group.interactable);
            Assert.IsFalse(group.blocksRaycasts);
            yield return Wait(ui.OpenAsync<Phase2MainPanel>());
            yield return Wait(popup.Result.CloseAsync());
            CollectionAssert.AreEqual(new[] { "Open", "Pause", "Resume" }, panel.Calls);
            Assert.IsTrue(group.interactable);
            Assert.IsTrue(group.blocksRaycasts);
        }

        [UnityTest]
        public IEnumerator ModalPausesLowerPanelAndReleasesPauseAndInput()
        {
            Task<UIPanelHandle<Phase2MainPanel>> main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);
            Phase2MainPanel mainPanel = main.Result.Panel;
            Assert.IsNotNull(mainPanel);

            Task<UIPanelHandle<Phase2PopupPanel>> popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);
            Assert.IsNotNull(popup.Result);

            Assert.AreEqual(1, mainPanel.Paused);
            CanvasGroup mainGroup = mainPanel.GetComponent<CanvasGroup>();
            Assert.IsNotNull(mainGroup);
            Assert.IsFalse(mainGroup.interactable);
            Assert.IsFalse(mainGroup.blocksRaycasts);
            Assert.AreEqual(1, pause.Holds);
            Assert.AreEqual(1, input.Contexts);

            Task<bool> closePopup = popup.Result.CloseAsync();
            yield return Wait(closePopup);
            Assert.IsTrue(closePopup.Result);

            Assert.AreEqual(1, mainPanel.Resumed);
            Assert.IsTrue(mainGroup.interactable);
            Assert.IsTrue(mainGroup.blocksRaycasts);
            Assert.AreEqual(0, pause.Holds);
            Assert.AreEqual(0, input.Contexts);
            Assert.IsNotNull(ui.GetPanel<Phase2MainPanel>());
        }

        [UnityTest]
        public IEnumerator HandleBackClosesOnlyTopAndBlockingPanelStopsIt()
        {
            Task<UIPanelHandle<Phase2MainPanel>> main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);

            Task<UIPanelHandle<Phase2PopupPanel>> popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);

            Assert.IsTrue(ui.HandleBack());
            Assert.IsNull(ui.GetPanel<Phase2PopupPanel>());
            Assert.IsNotNull(ui.GetPanel<Phase2MainPanel>());

            Task<UIPanelHandle<Phase2BlockingPanel>> blocking = ui.OpenAsync<Phase2BlockingPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(blocking);

            Assert.IsFalse(ui.HandleBack());
            Assert.IsNotNull(ui.GetPanel<Phase2BlockingPanel>());
            Assert.IsNotNull(ui.GetPanel<Phase2MainPanel>());
        }

        [UnityTest]
        public IEnumerator ToastAutoClosesAndDoesNotParticipateInBackStack()
        {
            Task<UIPanelHandle<Phase2MainPanel>> main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);

            Task<UIPanelHandle<Phase2ToastPanel>> toast = ui.ShowToastAsync<Phase2ToastPanel>(null, 0.1f);
            assets.Next().SetResult(prefab);
            yield return Wait(toast);
            Assert.IsNotNull(toast.Result);
            Assert.IsTrue(toast.Result.IsOpen);

            Assert.IsTrue(ui.HandleBack());
            Assert.IsNull(ui.GetPanel<Phase2MainPanel>());
            Assert.IsNotNull(ui.GetPanel<Phase2ToastPanel>());

            yield return new WaitForSeconds(0.2f);
            Assert.IsFalse(toast.Result.IsOpen);
            Assert.IsNull(ui.GetPanel<Phase2ToastPanel>());
        }

        [UnityTest]
        public IEnumerator ToastQueueShowsOneAtATime()
        {
            Task<UIPanelHandle<Phase2ToastPanel>> first = ui.ShowToastAsync<Phase2ToastPanel>(null, 0.1f);
            assets.Next().SetResult(prefab);
            yield return Wait(first);
            Assert.IsNotNull(first.Result);
            Assert.IsTrue(first.Result.IsOpen);

            Task<UIPanelHandle<Phase2ToastPanel>> second = ui.ShowToastAsync<Phase2ToastPanel>(null, 0.1f);
            yield return null;
            Assert.IsFalse(second.IsCompleted);

            yield return new WaitForSeconds(0.2f);
            Assert.Greater(assets.Requests.Count, 0);
            assets.Next().SetResult(prefab);
            yield return Wait(second);

            Assert.IsNotNull(second.Result);
            Assert.IsTrue(second.Result.IsOpen);
            Assert.IsFalse(first.Result.IsOpen);
        }

        [UnityTest]
        public IEnumerator NonGenericOpenAndCloseByType()
        {
            Task<UIPanelHandle> open = ui.OpenAsync(typeof(Phase2MainPanel));
            assets.Next().SetResult(prefab);
            yield return Wait(open);

            Assert.IsNotNull(open.Result);
            Assert.IsInstanceOf<Phase2MainPanel>(open.Result.Panel);
            Assert.AreSame(open.Result.Panel, ui.GetPanel(typeof(Phase2MainPanel)));

            ui.ClosePanel(typeof(Phase2MainPanel));
            Assert.IsNull(ui.GetPanel(typeof(Phase2MainPanel)));
            Assert.AreEqual(UIPanelState.Closed, open.Result.State);
        }

        [UnityTest]
        public IEnumerator CopyOpenPanelsReusesHandlesOnlyWithinOneGeneration()
        {
            var buffer = new List<UIPanelHandle>();
            Assert.Throws<ArgumentNullException>(() => ui.CopyOpenPanelsTo(null));
            var open = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(open);
            ui.CopyOpenPanelsTo(buffer);
            Assert.AreEqual(1, buffer.Count);
            var original = buffer[0];
            Assert.AreSame(open.Result.Panel, original.Panel);
            ui.CopyOpenPanelsTo(buffer, E_UI_Layer.Popup);
            Assert.AreEqual(0, buffer.Count);
            ui.CopyOpenPanelsTo(buffer, E_UI_Layer.Main);
            Assert.AreSame(original, buffer[0]);
            var snapshot = ui.GetOpenPanels();
            ui.ClosePanel(typeof(Phase2MainPanel));
            ui.CopyOpenPanelsTo(buffer);
            Assert.AreEqual(0, buffer.Count);
            Assert.AreEqual(1, snapshot.Count);
            Assert.IsFalse(original.IsOpen);

            var reopened = ui.OpenAsync<Phase2MainPanel>();
            if (!reopened.IsCompleted) assets.Next().SetResult(prefab);
            yield return Wait(reopened);
            ui.CopyOpenPanelsTo(buffer);
            Assert.AreEqual(1, buffer.Count);
            Assert.AreNotSame(original, buffer[0]);
            Assert.IsFalse(original.IsOpen);
            Assert.IsTrue(buffer[0].IsOpen);
        }

        [UnityTest]
        public IEnumerator ClearingPanelSnapshotCannotInterruptModalClose()
        {
            var popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);
            Assert.AreSame(popup.Result.Panel, ui.OpenPanelsByPath["UI/Phase2Popup"]);
            Assert.AreEqual(1, pause.Holds);
            Assert.AreEqual(1, input.Contexts);

            var snapshot = new List<UIPanelHandle>();
            ui.CopyOpenPanelsTo(snapshot);
            snapshot.Clear();
            ui.ClosePanel(typeof(Phase2PopupPanel));
            Assert.AreEqual(UIPanelState.Closed, popup.Result.State);
            Assert.AreEqual(0, pause.Holds);
            Assert.AreEqual(0, input.Contexts);
            Assert.AreEqual(0, ui.GetOpenPanels().Count);
            Assert.AreEqual(0, ui.OpenPanelsByPath.Count);
        }

        [UnityTest]
        public IEnumerator OpenPanelsByPathTracksLifecycleAndIgnoresSnapshotWrites()
        {
            const string path = "UI/Phase2Main";
            IReadOnlyDictionary<string, BasePanel> view = ui.OpenPanelsByPath;
            Assert.IsFalse(view is IDictionary<string, BasePanel>);
            Assert.IsFalse(view is IDictionary);

            var open = ui.OpenAsync<Phase2MainPanel>();
            Assert.AreEqual(0, view.Count);
            assets.Next().SetResult(prefab);
            yield return Wait(open);
            var panel = open.Result.Panel;
            Assert.AreSame(panel, view[path]);
            Assert.AreSame(view, ui.OpenPanelsByPath);

            var snapshot = new Dictionary<string, BasePanel>();
            foreach (var pair in view) snapshot.Add(pair.Key, pair.Value);
            snapshot.Clear();
            snapshot["UI/Fake"] = panel;
            Assert.AreEqual(1, view.Count);
            Assert.IsFalse(view.ContainsKey("UI/Fake"));
            Assert.IsTrue(view.TryGetValue(path, out var found));
            Assert.AreSame(panel, found);
            Assert.AreSame(panel, ui.GetPanel<Phase2MainPanel>());
            CollectionAssert.AreEqual(new[] { path }, view.Keys);
            CollectionAssert.AreEqual(new BasePanel[] { panel }, view.Values);
            CollectionAssert.AreEqual(new[] { new KeyValuePair<string, BasePanel>(path, panel) }, view);

            ui.ClosePanel(typeof(Phase2MainPanel));
            Assert.AreEqual(0, view.Count);
            Assert.IsFalse(view.TryGetValue(path, out var missing));
            Assert.IsNull(missing);
            Assert.IsNull(ui.GetPanel<Phase2MainPanel>());
        }

        [UnityTest]
        public IEnumerator OpenPanelsByPathRemovesDestroyedResetAndShutdownPanels()
        {
            var view = ui.OpenPanelsByPath;
            var first = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(first);
            Assert.AreEqual(1, view.Count);
            UnityEngine.Object.Destroy(first.Result.Panel.gameObject);
            yield return null;
            Assert.AreEqual(0, view.Count);

            var second = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(second);
            Assert.AreEqual(1, view.Count);
            ui.ResetForHotUpdate();
            Assert.AreEqual(0, view.Count);

            var third = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(third);
            Assert.AreEqual(1, view.Count);
            ui.Shutdown();
            Assert.AreEqual(0, view.Count);
        }

        [UnityTest]
        public IEnumerator RegisterPanelThenOpenByLoadPath()
        {
            Assert.IsTrue(ui.RegisterPanel(typeof(Phase2BackgroundPanel)));

            Task<UIPanelHandle> open = ui.OpenAsync("UI/Phase2Background");
            assets.Next().SetResult(prefab);
            yield return Wait(open);

            Assert.IsNotNull(open.Result);
            Assert.AreEqual(E_UI_Layer.Background, open.Result.Layer);
            Assert.IsInstanceOf<Phase2BackgroundPanel>(open.Result.Panel);
        }

        [UnityTest]
        public IEnumerator NonGenericToastAndResetForHotUpdate()
        {
            Task<UIPanelHandle> toast = ui.ShowToastAsync(typeof(Phase2ToastPanel), null, 10f);
            assets.Next().SetResult(prefab);
            yield return Wait(toast);
            Assert.IsNotNull(toast.Result);
            Assert.IsTrue(toast.Result.IsOpen);

            ui.ResetForHotUpdate();
            yield return null;

            Assert.IsFalse(toast.Result.IsOpen);
            Assert.IsNull(ui.GetPanel(typeof(Phase2ToastPanel)));
            Assert.AreEqual(0, ui.GetOpenPanels().Count);

            var next = ui.ShowToastAsync<Phase2ToastPanel>(null, 5f);
            Assert.AreEqual(1, assets.Requests.Count, "重置后的 Toast 不应等待上一代的十秒计时");
            assets.Next().SetResult(prefab);
            yield return Wait(next);
            Assert.IsTrue(next.Result.IsOpen);
        }

        [UnityTest]
        public IEnumerator PooledPanelReusesInstanceWithoutReload()
        {
            ui.MaxPooledPerPath = 2;
            Task<UIPanelHandle<Phase3PooledPanel>> first = ui.OpenAsync<Phase3PooledPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(first);
            Assert.IsNotNull(first.Result);
            Phase3PooledPanel instance = first.Result.Panel;
            var click = instance.Click;
            click.Invoke();
            Assert.AreEqual(1, instance.OpenHits);

            yield return Wait(first.Result.CloseAsync());
            click.Invoke();
            Assert.AreEqual(1, instance.OpenHits);
            Assert.AreEqual(1, ui.DiagnosticPooledPanelCount);
            Assert.AreEqual(0, assets.Requests.Count);

            for (int i = 0; i < 100; i++)
            {
                Task<UIPanelHandle<Phase3PooledPanel>> open = ui.OpenAsync<Phase3PooledPanel>();
                Assert.AreEqual(0, assets.Requests.Count, "命中池后面板不应再请求资源");
                yield return Wait(open);
                Assert.IsNotNull(open.Result);
                Assert.AreSame(instance, open.Result.Panel);
                var scope = instance.CurrentScope;
                // 已打开时再次请求仅刷新，不能丢失监听或重复订阅。
                yield return Wait(ui.OpenAsync<Phase3PooledPanel>());
                Assert.AreSame(scope, instance.CurrentScope);
                click.Invoke();
                Assert.AreEqual(i + 2, instance.OpenHits, "每次重开后只响应一次");
                yield return Wait(open.Result.CloseAsync());
                Assert.IsTrue(scope.IsDisposed);
                click.Invoke();
                Assert.AreEqual(i + 2, instance.OpenHits, "入池后不再响应本次打开的事件");
                Assert.AreEqual(2 * (i + 2), instance.InstanceHits, "入池保留实例级监听");
            }

            Assert.AreEqual(0, ui.DiagnosticOpenPanelCount);
            Assert.AreEqual(1, ui.DiagnosticPooledPanelCount);
            Assert.AreEqual(0, assets.Released);
            Assert.AreEqual(101, instance.Opened);
            Assert.AreEqual(101, instance.Closed);

            UIDiagnosticsSnapshot diagnostics = ui.CaptureDiagnostics();
            Assert.AreEqual(1, diagnostics.InstancesCreated);
            Assert.AreEqual(100, diagnostics.PoolHits);
            Assert.AreEqual(0, diagnostics.OpenPanels);
            Assert.AreEqual(1, diagnostics.PooledPanels);

            ui.ResetForHotUpdate();
            click.Invoke();
            Assert.AreEqual(202, instance.InstanceHits, "清池时释放实例级监听");
            yield return null;
            Assert.AreEqual(0, ui.DiagnosticPooledPanelCount);
            Assert.AreEqual(1, assets.Released);
        }

        [UnityTest]
        public IEnumerator OldWaitersCannotReceiveReusedPanelAndRefreshCannotReturnReplacement()
        {
            // 加载在主线程内完成，让关开操作落在 OnOpen 与异步等待者恢复之间。
            assets.CompleteInline = true;
            var first = ui.OpenAsync<Phase3PooledPanel>();
            var shared = ui.OpenAsync(typeof(Phase3PooledPanel));
            var immediate = ui.BeginOpen(typeof(Phase3PooledPanel));
            Assert.AreEqual(UIPanelState.Loading, immediate.State);
            assets.Next().SetResult(prefab);
            var instance = immediate.Panel;
            Assert.IsNotNull(instance);
            Assert.IsTrue(immediate.CloseAsync().Result);
            var second = ui.BeginOpen(typeof(Phase3PooledPanel));
            Assert.AreSame(instance, second.Panel);
            yield return Wait(first);
            yield return Wait(shared);
            Assert.IsNull(first.Result);
            Assert.IsNull(shared.Result);
            Assert.IsFalse(immediate.CloseAsync().Result);
            Assert.IsTrue(second.IsOpen);

            UIPanelHandle replacement = null;
            var refresh = ui.OpenAsync<Phase3PooledPanel>((Action)(() =>
            {
                ui.ClosePanel<Phase3PooledPanel>();
                replacement = ui.BeginOpen(typeof(Phase3PooledPanel));
            }));
            yield return Wait(refresh);
            Assert.IsNull(refresh.Result);
            Assert.AreSame(instance, replacement.Panel);
            Assert.IsFalse(second.CloseAsync().Result);
        }

        [UnityTest]
        public IEnumerator LoadingHandleCancelsOnlyItsOwnGenerationAndReportsFailure()
        {
            var first = ui.BeginOpen(typeof(Phase2MainPanel));
            var request = assets.Next();
            var shared = ui.OpenAsync<Phase2MainPanel>();
            Assert.IsTrue(first.CloseAsync().Result);
            Assert.AreEqual(UIPanelState.Closed, first.State);
            var next = ui.BeginOpen(typeof(Phase2MainPanel));
            Assert.IsFalse(first.CloseAsync().Result);
            request.SetResult(prefab);
            assets.Next().SetResult(null);
            yield return Wait(shared);
            yield return WaitUntilSettled(next);
            Assert.IsNull(shared.Result);
            Assert.AreEqual(UIPanelState.Failed, next.State);
            Assert.AreEqual(1, assets.Released);
            Assert.AreEqual(0, ui.DiagnosticPendingPanelCount);
        }

        private static IEnumerator WaitUntilSettled(UIPanelHandle handle)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (handle.State == UIPanelState.Loading && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreNotEqual(UIPanelState.Loading, handle.State);
        }

        [UnityTest]
        public IEnumerator ResetRejectsReentrantOpenAndShutdownInsideCloseCannotRepool()
        {
            var popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);
            Task<UIPanelHandle<Phase2MainPanel>> reentrant = null;
            popup.Result.Panel.WhenClosed = () => reentrant = ui.OpenAsync<Phase2MainPanel>();
            ui.ResetForHotUpdate();
            Assert.AreEqual(0, assets.Requests.Count);
            yield return Wait(reentrant);
            Assert.IsNull(reentrant.Result);
            Assert.AreEqual(0, pause.Holds);
            Assert.AreEqual(0, input.Contexts);

            var pooled = ui.OpenAsync<Phase3PooledPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(pooled);
            pooled.Result.Panel.WhenClosed = ui.Shutdown;
            ui.ClosePanel<Phase3PooledPanel>();
            Assert.AreEqual(0, ui.DiagnosticPendingPanelCount);
            Assert.AreEqual(0, ui.DiagnosticOpenPanelCount);
            Assert.AreEqual(0, ui.DiagnosticPooledPanelCount);
            yield return null;
            Assert.AreEqual(2, assets.Released);
        }

        [UnityTest]
        public IEnumerator MissingSettingsDependencyFailsWithoutBlockingTheStack()
        {
            var request = ui.BeginOpen(typeof(SettingsPanel));
            assets.Next().SetResult(prefab);
            yield return WaitUntilSettled(request);
            Assert.AreEqual(UIPanelState.Failed, request.State);
            Assert.AreEqual(0, ui.DiagnosticOpenPanelCount);
            Assert.AreEqual(0, pause.Holds);
            Assert.AreEqual(0, input.Contexts);
            Assert.IsTrue(log.Errors.Exists(message => message.Contains("IGameServices.Settings")));
        }

        [UnityTest]
        public IEnumerator ModalCancelCannotReachLowerBinderEvenAfterSynchronousClose()
        {
            var main = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(main);
            var popup = ui.OpenAsync<Phase2PopupPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(popup);
            var lower = main.Result.Panel.gameObject;
            var upper = popup.Result.Panel.gameObject;
            int lowerHits = 0;
            var navigator = lower.AddComponent<UIFocusNavigator>();
            navigator.BackRequested += () => lowerHits++;
            lower.AddComponent<UIFocusInputBinder>().Configure(main.Result.Panel.Services);
            upper.AddComponent<UIFocusNavigator>().BackRequested += () => ui.ClosePanel<Phase2PopupPanel>();
            upper.AddComponent<UIFocusInputBinder>().Configure(popup.Result.Panel.Services);
            input.Cancel = true;
            lower.SendMessage("Update");
            upper.SendMessage("Update");
            lower.SendMessage("Update");
            input.Cancel = false;
            Assert.IsFalse(popup.Result.IsOpen);
            Assert.AreEqual(0, lowerHits);
            yield return null;
            input.Cancel = true;
            lower.SendMessage("Update");
            input.Cancel = false;
            Assert.AreEqual(1, lowerHits);
        }

        [UnityTest]
        public IEnumerator DefaultNamedNodeCanBindBothImageAndButton()
        {
            var node = new GameObject("Image", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            node.transform.SetParent(prefab.transform, false);
            var open = ui.OpenAsync<Phase3PooledPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(open);
            Assert.IsTrue(open.Result.Panel.HasButton("Image"));
        }

        [UnityTest]
        public IEnumerator StaleHandleCannotCloseReopenedPanel()
        {
            Task<UIPanelHandle<Phase2MainPanel>> first = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(first);
            Assert.IsNotNull(first.Result);

            Task<bool> closeFirst = first.Result.CloseAsync();
            yield return Wait(closeFirst);
            Assert.IsTrue(closeFirst.Result);

            Task<UIPanelHandle<Phase2MainPanel>> second = ui.OpenAsync<Phase2MainPanel>();
            assets.Next().SetResult(prefab);
            yield return Wait(second);
            Assert.IsNotNull(second.Result);

            Task<bool> closeStale = first.Result.CloseAsync();
            yield return Wait(closeStale);
            Assert.IsFalse(closeStale.Result);
            Assert.IsTrue(second.Result.IsOpen);
            Assert.IsNotNull(ui.GetPanel<Phase2MainPanel>());
        }
    }
}
