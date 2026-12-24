using System;
using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UPandaGF.Tests
{
    /// <summary>仅使用 Resources 目录时的启动与加载回归。</summary>
    public class NoAssetBundleModeTests
    {
#if UNITY_EDITOR
        [Test]
        public void EditorAssemblyLookupPreservesDottedName()
        {
            var go = new GameObject("EditorAssemblyLookup");
            try
            {
                var loader = go.AddComponent<AssetsLoader>();
                var expected = typeof(AssetsLoader).Assembly;
                string name = expected.GetName().Name;
                StringAssert.Contains(".", name);
                foreach (string suffix in new[] { ".dll.bytes", ".dll", ".bytes", "", ".DLL.BYTES" })
                {
                    string path = "Assets/HotUpdate/" + name + suffix;
                    var lookup = loader.LoadAssemblyAsync(path);
                    Assert.IsTrue(lookup.IsCompleted, "Editor 只查找已加载程序集，无需等待资源加载");
                    Assert.AreSame(expected, lookup.GetAwaiter().GetResult(), path);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
#endif

        [UnityTest]
        public IEnumerator RawTextAssetSurvivesTaskAndCallbackWithoutOwningALease()
        {
            const string path = "LogConsoleResourcesProbe";
            var go = new GameObject("RawResourcesLoader");
            var loader = go.AddComponent<AssetsLoader>();
            try
            {
                yield return P1TestWait.For(loader.Init(AssetLoaddingMethod.NoAssetBundle, "", "", null));
                var generic = loader.LoadAsync<TextAsset>(path);
                yield return P1TestWait.For(generic);
                Assert.IsTrue(generic.Result != null, "返回裸对象前不能卸载 TextAsset");
                Assert.AreEqual("resources-probe", generic.Result.text.Trim());
                var typed = loader.LoadAsync(path, typeof(TextAsset));
                yield return P1TestWait.For(typed);
                Assert.AreSame(generic.Result, typed.Result);
                var callback = new TaskCompletionSource<TextAsset>();
                loader.LoadAsync<TextAsset>(path, asset => callback.TrySetResult(asset));
                yield return P1TestWait.For(callback.Task);
                var lease = loader.AcquireAsync<TextAsset>(path);
                yield return P1TestWait.For(lease);
                lease.Result.Dispose();
                yield return null;
                Assert.AreEqual("resources-probe", callback.Task.Result.text.Trim());
                Assert.AreEqual(0, ResourcesLoader.Instance.GetAssetsRefCount<TextAsset>(path));
                Assert.AreEqual(0, ResourcesLoader.Instance.GetAssetsRefCount(path, typeof(TextAsset)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [UnityTest]
        public IEnumerator AssetsLoaderInitializesAndLoadsResourcesWithoutManifest()
        {
            var go = new GameObject("ResourcesAssetsLoader");
            var loader = go.AddComponent<AssetsLoader>();
            try
            {
                Task init = loader.Init(AssetLoaddingMethod.NoAssetBundle, "", "", null);
                while (!init.IsCompleted) yield return null;
                Assert.IsFalse(init.IsFaulted, init.Exception?.ToString());
                Assert.IsTrue(loader.IsInitialized, "NoAssetBundle 模式初始化后应立即可用，不依赖 AB 清单/主包。");
                Assert.IsNull(loader.BundleLoader, "NoAssetBundle 模式不应创建 ABLoadMgr。");
                Assert.IsNull(SceneService.SelectAssetProvider(AssetLoaddingMethod.NoAssetBundle, loader),
                    "NoAssetBundle 模式的场景应直接走 Build Settings，不装配 AB provider。");

                Task<AssetLease<TextAsset>> load = loader.AcquireAsync<TextAsset>("LogConsoleResourcesProbe");
                while (!load.IsCompleted) yield return null;
                Assert.IsFalse(load.IsFaulted, load.Exception?.ToString());
                Assert.IsNotNull(load.Result, "Resources 探针资源未加载到。");
                Assert.AreEqual("resources-probe", load.Result.Asset.text.Trim());
                load.Result.Dispose();
            }
            finally
            {
                loader.Shutdown();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NoAssetBundleConfigDoesNotRequireBundleSettings()
        {
            var config = new UPGameRootConfig
            {
                method = AssetLoaddingMethod.NoAssetBundle,
                LoadAssetPath = "",
                remoteURL = "",
                enableAssetUpdate = false,
            };
            Assert.IsEmpty(UPGameRootConfigFile.Validate(config, false), "NoAssetBundle 模式应允许空的 AB 路径/URL。");

            config.enableAssetUpdate = true;
            Assert.IsNotEmpty(UPGameRootConfigFile.Validate(config, false), "NoAssetBundle 模式不应允许资源热更。");
        }

        [UnityTest]
        public IEnumerator GameRootCreatesMissingLogConsoleAtRuntime()
        {
            var go = new GameObject("MissingLogConsoleRoot");
            go.SetActive(false);
            var root = go.AddComponent<UPGameRoot>();
            root.SetConfig(new UPGameRootConfig
            {
                method = AssetLoaddingMethod.NoAssetBundle,
                enableAssetUpdate = false,
                EnableDebugModel = true,
            });
            go.SetActive(true);

            Task start = root.WaitUntilReadyAsync();
            while (!start.IsCompleted) yield return null;
            for (int i = 0; i < 3 && root.logConsole == null; i++) yield return null;
            Exception failure = null;
            try
            {
                Assert.IsFalse(start.IsFaulted, start.Exception?.ToString());
                Assert.IsNotNull(root.logConsole, "URL/UPM 导入且场景中没有控制台时，运行时应自动创建。");
            }
            catch (Exception e) { failure = e; }

            Task shutdown = root.ShutdownAsync();
            while (!shutdown.IsCompleted) yield return null;
            UnityEngine.Object.DestroyImmediate(go);
            if (failure != null) throw failure;
        }

        [UnityTest]
        public IEnumerator GameRootStartsInNoAssetBundleMode()
        {
            var go = new GameObject("ResourcesGameRoot");
            go.SetActive(false);
            var root = go.AddComponent<UPGameRoot>();
            root.SetConfig(new UPGameRootConfig
            {
                method = AssetLoaddingMethod.NoAssetBundle,
                enableAssetUpdate = false,
                EnableDebugModel = false,
            });
            go.SetActive(true);

            Task start = root.WaitUntilReadyAsync();
            while (!start.IsCompleted) yield return null;
            Exception failure = null;
            try
            {
                Assert.IsFalse(start.IsFaulted, start.Exception?.ToString());
                Assert.IsTrue(root.IsInited, "NoAssetBundle 模式启动应到达 Ready。");
                Assert.IsTrue(((AssetsLoader)root.GetAssetsLoader()).IsInitialized);
                Assert.AreEqual(AssetLoaddingMethod.NoAssetBundle, root.Config.method);
            }
            catch (Exception e) { failure = e; }

            Task shutdown = root.ShutdownAsync();
            while (!shutdown.IsCompleted) yield return null;
            UnityEngine.Object.DestroyImmediate(go);
            if (failure != null) throw failure;
        }
    }
}
