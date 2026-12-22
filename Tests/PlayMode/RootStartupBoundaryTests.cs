using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace UPandaGF.Tests
{
    public class ShutdownOnConfigure : MonoBehaviour, IGameServicesConsumer, IUIServiceConsumer
    {
        public UPGameRoot Root;
        public Task Shutdown;
        public int UiCalls;
        public void Configure(IGameServices services) => Shutdown = Root.ShutdownAsync();
        public void ConfigureUi(IUIService ui) => UiCalls++;
    }

    /// <summary>根节点启动、通知和关停重入必须共享同一个结果。</summary>
    public class RootStartupBoundaryTests
    {
        private static readonly FieldInfo SafeModeField = typeof(SettingsSafeMode)
            .GetField("defaultInstance", BindingFlags.NonPublic | BindingFlags.Static);
        private SettingsSafeMode previousSafeMode;
        private LogConfig previousLog;
        private bool previousInitialized;
        private UPGameRoot root;
        private GameObject consumer;
        private Action<StartupLifecycle> configure;
        private int readyCount;
        private int failureCount;
        private string failureMessage;

        [SetUp]
        public void SetUp()
        {
            previousSafeMode = SettingsSafeMode.Default;
            SafeModeField.SetValue(null, new SettingsSafeMode(Path.Combine(Application.temporaryCachePath,
                "upanda-startup-" + Guid.NewGuid().ToString("N") + ".json")));
            previousLog = PLogger.cfg;
            previousInitialized = PLogger.IsInitialized;
            PLogger.cfg = new LogConfig { openError = false };
            readyCount = failureCount = 0;
            failureMessage = null;
            var go = new GameObject("RootStartupBoundary");
            go.SetActive(false);
            root = go.AddComponent<UPGameRoot>();
            root.SetConfig(new UPGameRootConfig
            {
                method = AssetLoaddingMethod.NoAssetBundle,
                EnableDebugModel = false,
                logConfig = new LogConfig { openError = false }
            });
            EventCenter.Instance.AddEventListener<GFLoadedEvent>(OnReady);
            EventCenter.Instance.AddEventListener<GFLoadedFailedEvent>(OnFailure);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            UPGameRoot.ConfigureLifecycle -= configure;
            configure = null;
            EventCenter.Instance.RemoveEventListener<GFLoadedEvent>(OnReady);
            EventCenter.Instance.RemoveEventListener<GFLoadedFailedEvent>(OnFailure);
            try
            {
                if (root != null) yield return Await(root.ShutdownAsync());
            }
            finally
            {
                if (consumer != null) Object.DestroyImmediate(consumer);
                if (root != null) Object.DestroyImmediate(root.gameObject);
                SettingsSafeMode.Default.Clear();
                SafeModeField.SetValue(null, previousSafeMode);
                PLogger.cfg = previousLog;
                typeof(PLogger).GetProperty(nameof(PLogger.IsInitialized)).SetValue(null, previousInitialized);
            }
        }

        private void OnReady(GFLoadedEvent message) => readyCount++;
        private void OnFailure(GFLoadedFailedEvent message)
        {
            failureCount++;
            failureMessage = message.message;
        }

        private static IEnumerator Await(Task task)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(task.IsCompleted, "启动或关停等待超时");
        }

        private Task Start(Action<StartupLifecycle> registration = null)
        {
            configure = registration;
            UPGameRoot.ConfigureLifecycle += configure;
            root.gameObject.SetActive(true);
            return root.WaitUntilReadyAsync();
        }

        private void AssertNoSubscriptions()
        {
#if UNITY_EDITOR
            // 只检查本次测试根节点的委托，避免向其他插件或工程对象广播事件。
            foreach (var source in new[] { typeof(Application), typeof(SceneManager) })
            {
                string name = source == typeof(Application) ? "lowMemory" : "sceneLoaded";
                var field = source.GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
                Assert.IsNotNull(field, name);
                var handlers = field.GetValue(null) as Delegate;
                Assert.IsFalse(handlers?.GetInvocationList().Any(d => ReferenceEquals(d.Target, root)) ?? false, name);
            }
#endif
        }

        [UnityTest]
        public IEnumerator ShutdownFromSceneConfigureCancelsReadyAndStopsInjection()
        {
            consumer = new GameObject("ShutdownDuringConfigure");
            var target = consumer.AddComponent<ShutdownOnConfigure>();
            target.Root = root;
            SettingsSafeMode.Default.RecordFailure();
            var start = Start();
            yield return Await(start);
            Assert.IsNotNull(target.Shutdown);
            yield return Await(target.Shutdown);
            Assert.AreEqual(0, readyCount, "关停后不能广播就绪");
            Assert.AreEqual(0, target.UiCalls, "关停后不能继续注入 UI");
            Assert.AreEqual(0, failureCount);
            Assert.IsTrue(start.IsCanceled);
            Assert.IsFalse(root.IsInited || root.IsInitFailed);
            Assert.AreEqual(StartupState.Stopped, root.State);
            Assert.AreEqual(1, SettingsSafeMode.Default.FailureCount, "关停不能算作启动成功或失败");
            AssertNoSubscriptions();
        }

        [UnityTest]
        public IEnumerator RegistrationFailureNotifiesOnceAndDoesNotRetry()
        {
            int attempts = 0;
            int starts = 0;
            Task nested = null;
            var error = new InvalidOperationException("registration-probe");
            var start = Start(lifecycle =>
            {
                attempts++;
                nested = root.WaitUntilReadyAsync();
                lifecycle.Add("NeverEntered", ct => { starts++; return Task.CompletedTask; });
                throw error;
            });
            yield return Await(start);
            yield return Await(nested);
            var late = root.WaitUntilReadyAsync();
            yield return Await(late);
            Assert.IsTrue(start.IsFaulted && nested.IsFaulted && late.IsFaulted);
            Assert.AreSame(error, start.Exception.GetBaseException());
            Assert.AreSame(error, nested.Exception.GetBaseException());
            Assert.AreSame(error, late.Exception.GetBaseException());
            Assert.AreEqual(1, attempts);
            Assert.AreEqual(0, starts);
            AssertFailure(error);
        }

        [UnityTest]
        public IEnumerator ModuleCancellationRollsBackAndNotifiesOnce()
        {
            int stopped = 0;
            var error = new OperationCanceledException("module-probe");
            var start = Start(lifecycle => lifecycle.Add("SelfCancel", ct => throw error,
                () => { stopped++; return Task.CompletedTask; }));
            yield return Await(start);
            Assert.IsTrue(start.IsCanceled);
            AssertFailure(error);
            yield return Await(root.ShutdownAsync());
            Assert.AreEqual(1, stopped);
        }

        private void AssertFailure(Exception error)
        {
            Assert.AreEqual(0, readyCount);
            Assert.AreEqual(1, failureCount);
            StringAssert.Contains(error.Message, failureMessage);
            Assert.IsTrue(root.IsInitFailed);
            Assert.IsFalse(root.IsInited);
            Assert.AreEqual(StartupState.Failed, root.State);
            Assert.AreSame(error, root.InitializationError);
            Assert.AreEqual(1, SettingsSafeMode.Default.FailureCount);
            AssertNoSubscriptions();
        }

        [UnityTest]
        public IEnumerator CancelingAWaiterDoesNotFailSharedRoot()
        {
            var start = Start();
            using (var caller = new CancellationTokenSource())
            {
                var canceled = root.WaitUntilReadyAsync(caller.Token);
                caller.Cancel();
                yield return Await(canceled);
                Assert.IsTrue(canceled.IsCanceled);
            }
            yield return Await(start);
            Assert.AreEqual(TaskStatus.RanToCompletion, start.Status, start.Exception?.ToString());
            Assert.IsTrue(root.IsInited);
            Assert.IsFalse(root.IsInitFailed);
            Assert.AreEqual(1, readyCount);
            Assert.AreEqual(0, failureCount);
        }

        [UnityTest]
        public IEnumerator ShutdownWhileModuleWaitsIsNotAStartupFailure()
        {
            int stopped = 0;
            var entered = new TaskCompletionSource<bool>();
            var start = Start(lifecycle => lifecycle.Add("Pending", async ct =>
            {
                entered.SetResult(true);
                await Task.Delay(Timeout.Infinite, ct);
            }, () => { stopped++; return Task.CompletedTask; }));
            yield return Await(entered.Task);
            var shutdown = root.ShutdownAsync();
            yield return Await(shutdown);
            yield return Await(start);
            Assert.IsTrue(start.IsCanceled);
            Assert.IsFalse(shutdown.IsFaulted, shutdown.Exception?.ToString());
            Assert.AreEqual(1, stopped);
            Assert.AreEqual(0, readyCount + failureCount);
            Assert.AreEqual(StartupState.Stopped, root.State);
            Assert.AreEqual(0, SettingsSafeMode.Default.FailureCount);
            AssertNoSubscriptions();
        }

        [UnityTest]
        public IEnumerator RegistrationCanWaitAndAddAStepWithoutStartingTwice()
        {
            Task nested = null;
            int starts = 0;
            var start = Start(lifecycle =>
            {
                nested = root.WaitUntilReadyAsync();
                lifecycle.Add("Once", ct => { starts++; return Task.CompletedTask; });
            });
            yield return Await(start);
            yield return Await(nested);
            Assert.AreEqual(TaskStatus.RanToCompletion, start.Status, start.Exception?.ToString());
            Assert.AreEqual(TaskStatus.RanToCompletion, nested.Status, nested.Exception?.ToString());
            Assert.AreEqual(1, starts);
            Assert.AreEqual(1, readyCount);
            Assert.AreEqual(0, failureCount);
        }

        [UnityTest]
        public IEnumerator ShutdownBeforeFirstFrameCancelsEvenWithoutSteps()
        {
            var lifecycle = new StartupLifecycle();
            var start = lifecycle.InitializeAsync();
            var shutdown = lifecycle.ShutdownAsync();
            yield return Await(shutdown);
            Assert.IsTrue(start.IsCanceled);
            Assert.AreEqual(StartupState.Stopped, lifecycle.State);
        }

        [UnityTest]
        public IEnumerator ShutdownReentryAndThrowingCancellationDoNotSkipCleanup()
        {
            Task reentrant = null;
            int stopped = 0;
            var lifecycle = new StartupLifecycle();
            lifecycle.Add("Reentrant", ct =>
            {
                ct.Register(() =>
                {
                    reentrant = lifecycle.ShutdownAsync();
                    throw new InvalidOperationException("cancel-probe");
                });
                return Task.CompletedTask;
            }, () => { stopped++; return Task.CompletedTask; });
            yield return Await(lifecycle.InitializeAsync());
            var shutdown = lifecycle.ShutdownAsync();
            yield return Await(shutdown);
            Assert.AreSame(shutdown, reentrant);
            Assert.IsTrue(shutdown.IsFaulted);
            Assert.AreEqual("cancel-probe", shutdown.Exception.GetBaseException().Message);
            Assert.AreEqual(StartupState.Stopped, lifecycle.State);
            Assert.AreEqual(1, stopped);
        }
    }
}
