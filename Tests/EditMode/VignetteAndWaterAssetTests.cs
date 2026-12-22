using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UPandaGF.Tests.EditMode
{
    /// <summary>验证 Unity 实际导入的对象引用，不依赖宿主启用的渲染管线或安装目录。</summary>
    public class VignetteAndWaterAssetTests
    {
        private const string ShaderFolderGuid = "022abb37f48a1e04aa284afd0ba96b60";
        private const string Vignette = "ShaderLibrary/Library/BuildIn/Tunneling Vignette/TunnelingVignette";
        private const string Water = "UnityShader学习文档/案例/9.水效果/";

        private static T Load<T>(string relativePath) where T : Object
        {
            string root = AssetDatabase.GUIDToAssetPath(ShaderFolderGuid);
            Assert.IsNotEmpty(root, "未找到 Runtime/Shader 目录，请检查 meta 文件");
            T asset = AssetDatabase.LoadAssetAtPath<T>(root + "/" + relativePath);
            Assert.IsNotNull(asset, relativePath);
            return asset;
        }

        [Test]
        public void VignettePrefabUsesImportedHemisphereMesh()
        {
            var prefab = Load<GameObject>(Vignette + ".prefab");
            var filter = prefab.GetComponent<MeshFilter>();
            Assert.IsNotNull(filter);
            var mesh = Load<Mesh>(Vignette + "Hemisphere.fbx");
            Assert.Greater(mesh.vertexCount, 0);
            // FBX 的主资源是模型，预制体必须引用其中的 Mesh 子资源。
            Assert.IsTrue(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh, out string guid, out long fileId));
            Assert.AreEqual(mesh, filter.sharedMesh, $"半球网格应引用 GUID {guid}，fileID {fileId}");
        }

        [Test]
        public void VignettePrefabUsesBundledMaterialAndShader()
        {
            var renderer = Load<GameObject>(Vignette + ".prefab").GetComponent<MeshRenderer>();
            Assert.IsNotNull(renderer);
            var material = Load<Material>(Vignette + ".mat");
            Assert.AreEqual(material, renderer.sharedMaterial);
            Assert.AreEqual(Load<Shader>(Vignette + ".shader"), material.shader);
        }

        [Test]
        public void WaterUsesBundledShaderAndBothNormalMapSlots()
        {
            var material = Load<Material>(Water + "Water_Surface_Builtin.mat");
            Assert.AreEqual(Load<Shader>(Water + "Water_Surface_Builtin.shader"), material.shader);
            var normal = Load<Texture2D>(Water + "WaterBump.jpeg");
            Assert.AreEqual(normal, material.GetTexture("_NormalMap1"));
            Assert.AreEqual(normal, material.GetTexture("_NormalMap2"));
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal));
            Assert.AreEqual(TextureImporterType.NormalMap, importer.textureType);
            Assert.IsFalse(importer.sRGBTexture, "法线数据应按线性空间导入");
        }
    }
}
