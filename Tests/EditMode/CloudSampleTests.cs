using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UPandaGF.Gameplay.ShaderControl;

namespace UPandaGF.Tests.EditMode
{
    public class CloudSampleTests
    {
        // 从 GUID 定位，兼容宿主 Assets 源码与 Packages 下的只读包。
        private static string PathOf(string guid)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Assert.IsNotEmpty(path, guid);
            return path;
        }

        private const string MaterialGuid = "11931aa4033c317488f33c4caf574cd3";
        private const string ShaderGuid = "109ce3d5957c85d43ace22922c80335c";

        [Test]
        public void SceneReferencesCloudComponentCameraAndMaterial()
        {
            // 只读取直接依赖，避免打开示例时触发编辑模式脚本或改变用户当前场景。
            string scene = PathOf("aa2bd347ac378ed4b861cf8f7b987106");
            string[] dependencies = AssetDatabase.GetDependencies(scene, false);
            string script = PathOf("bf8d20bfbb7e0a343a995245864a2232");
            Assert.AreEqual(typeof(CloudsVolume), AssetDatabase.LoadAssetAtPath<MonoScript>(script).GetClass());
            CollectionAssert.Contains(dependencies, script);
            CollectionAssert.Contains(dependencies, PathOf("4b9c45721c7b8544598cc57bb80656eb"));
            CollectionAssert.Contains(dependencies, PathOf(MaterialGuid));
            CollectionAssert.Contains(dependencies, PathOf("aecaf6797ff44ed4fb301ea85278b725"), "水面材质");
        }

        [Test]
        public void MaterialBindsBundledShaderAndBothNoiseTextures()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(PathOf(MaterialGuid));
            Assert.IsNotNull(material);
            Assert.AreEqual(PathOf(ShaderGuid), AssetDatabase.GetAssetPath(material.shader));
            Assert.IsTrue(material.enableInstancing);
            Assert.AreEqual(PathOf("29d928a9cfcfb084d92f16a1c1756b84"), AssetDatabase.GetAssetPath(material.GetTexture("_Noise01")));
            Assert.AreEqual(PathOf("fd85d2866921fd64b842960ec43dae99"), AssetDatabase.GetAssetPath(material.GetTexture("_Noise02")));
        }

        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        private static void Tick(CloudsVolume volume)
        {
            typeof(CloudsVolume).GetMethod("Update", PrivateInstance).Invoke(volume, null);
        }

        [Test]
        public void UnconfiguredVolumeSkipsDrawingInEditMode()
        {
            var go = new GameObject("CloudWithMissingAssets");
            try
            {
                var volume = go.AddComponent<CloudsVolume>();
                Assert.DoesNotThrow(() => Tick(volume));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void NonInstancedVolumeReusesMatricesAndDoesNotModifySharedMaterial()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(PathOf(ShaderGuid)));
            try
            {
                material.enableInstancing = false;
                material.SetFloat("_cloudsPosition", -37f);
                var volume = go.AddComponent<CloudsVolume>();
                volume.Coludmesh = go.GetComponent<MeshFilter>().sharedMesh;
                volume.cloudsMaterial = material;
                var field = typeof(CloudsVolume).GetField("matrices", PrivateInstance);
                volume.volumeSamples = -1;
                Tick(volume);
                Assert.IsNull(field.GetValue(volume), "无效切片数量不应触发分配");
                volume.volumeSamples = 4;
                volume.volumeSize = 16f;
                Tick(volume);
                var matrices = (Matrix4x4[])field.GetValue(volume);
                Assert.IsNotNull(matrices);
                go.transform.position = Vector3.up * 10f;
                Tick(volume);
                Assert.AreSame(matrices, field.GetValue(volume));
                Assert.AreEqual(14f, matrices[0].m13);
                Assert.AreEqual(8f, matrices[3].m13);
                Assert.AreEqual(-37f, material.GetFloat("_cloudsPosition"));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(material);
            }
        }
    }
}
