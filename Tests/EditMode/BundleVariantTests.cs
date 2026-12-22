using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UPandaGF.AssetBundleBrowser;

namespace UPandaGF.Tests.EditMode
{
    public class BundleVariantTests
    {
        // 只构造浏览器的内部模型，不创建资源、不改 AssetImporter 或切换全局数据源。
        private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;

        private static Type ModelType(string name)
        {
            return typeof(AssetBundleBrowserMain).Assembly.GetType(
                "UPandaGF.AssetBundleBrowser.AssetBundleModel." + name, true);
        }

        private static object Create(string type, string name, object parent)
        {
            return Activator.CreateInstance(ModelType(type), Instance, null, new[] { name, parent }, null);
        }

        private object group;
        private object low;
        private object high;

        [SetUp]
        public void SetUp()
        {
            group = Create("BundleVariantFolderInfo", "ui", null);
            low = Create("BundleVariantDataInfo", "ui.low", group);
            high = Create("BundleVariantDataInfo", "ui.high", group);
            var addChild = group.GetType().GetMethod("AddChild", Instance);
            addChild.Invoke(group, new[] { low });
            addChild.Invoke(group, new[] { high });
        }

        private static void AddAsset(object variant, string path, bool inFolder = false, bool isFolder = false)
        {
            var asset = Create("AssetInfo", path, "");
            asset.GetType().GetProperty("isFolder", Instance).SetValue(asset, isFolder);
            var field = inFolder ? "m_FolderIncludeAssets" : "m_ConcreteAssets";
            ((IList)variant.GetType().GetField(field, Instance).GetValue(variant)).Add(asset);
        }

        private void AssertMismatch(bool lowExtra, bool highExtra)
        {
            group.GetType().GetMethod("ValidateVariants", Instance).Invoke(group, null);
            var isSet = ModelType("BundleInfo").GetMethod("IsMessageSet", Instance);
            var flag = Enum.Parse(isSet.GetParameters()[0].ParameterType, "VariantBundleMismatch");
            Assert.AreEqual(lowExtra || highExtra, isSet.Invoke(group, new[] { flag }), "变体组");
            Assert.AreEqual(lowExtra, isSet.Invoke(low, new[] { flag }), "ui.low");
            Assert.AreEqual(highExtra, isSet.Invoke(high, new[] { flag }), "ui.high");
        }

        [Test]
        public void MixedVariantsDetectExtraExplicitAssetAndClearWarningAfterRepair()
        {
            AddAsset(low, "Assets/Low", isFolder: true);
            AddAsset(low, "Assets/Low/icon.png", inFolder: true);
            AddAsset(high, "Assets/High", isFolder: true);
            AddAsset(high, "Assets/High/icon.png", inFolder: true);
            AddAsset(high, "Assets/Other/label.prefab");
            AssertMismatch(false, true);

            AddAsset(low, "Assets/More/label.prefab");
            AssertMismatch(false, false);
        }

        [Test]
        public void FolderAndExplicitAssignmentsWithSameContentsMatch()
        {
            AddAsset(low, "Assets/Low", isFolder: true);
            AddAsset(low, "Assets/Low/icon.png", inFolder: true);
            AddAsset(high, "Assets/High/icon.png");
            AssertMismatch(false, false);
        }

        [Test]
        public void ExplicitVariantsStillFlagBothSidesWhenNamesDiffer()
        {
            AddAsset(low, "Assets/Low/icon.png");
            AddAsset(high, "Assets/High/label.prefab");
            AssertMismatch(true, true);
        }

        [Test]
        public void RepeatedDisplayNamesAreComparedByCountOnBothSides()
        {
            AddAsset(low, "Assets/Low/icon.png");
            AddAsset(high, "Assets/High/icon.png");
            AddAsset(high, "Assets/Other/icon.png");
            AssertMismatch(false, true);

            AddAsset(low, "Assets/More/icon.jpg");
            AssertMismatch(false, false);

            AddAsset(low, "Assets/Extra/icon.png");
            AssertMismatch(true, false);
        }

        [Test]
        public void RemovingOneOfTwoVariantsClearsMismatchAndKeepsOtherWarnings()
        {
            AddAsset(low, "Assets/Low/icon.png");
            AddAsset(low, "Assets/Low/label.prefab");
            AddAsset(high, "Assets/High/icon.png");
            var bundle = ModelType("BundleInfo");
            var isSet = bundle.GetMethod("IsMessageSet", Instance);
            var duplicate = Enum.Parse(isSet.GetParameters()[0].ParameterType, "AssetsDuplicatedInMultBundles");
            bundle.GetMethod("SetMessageFlag", Instance).Invoke(low, new[] { duplicate, true });
            AssertMismatch(true, false);
            var highest = bundle.GetMethod("HighestMessage", Instance);
            var previous = highest.Invoke(low, null);

            group.GetType().GetMethod("HandleChildRename", Instance).Invoke(group, new object[] { "high", "" });
            AssertMismatch(false, false);
            Assert.IsTrue((bool)isSet.Invoke(low, new[] { duplicate }), "保留同级的重复依赖警告");
            Assert.AreNotSame(previous, highest.Invoke(low, null), "应刷新树节点的缓存提示");
        }
    }
}
