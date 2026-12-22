using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UPandaGF.Gameplay.RobotCCDIK;

namespace UPandaGF.Tests.EditMode
{
    public class RuntimeSampleAssetTests
    {
        [Test]
        public void RobotSceneBindsSixJointsRecorderAndMaterials()
        {
            string path = AssetDatabase.GUIDToAssetPath("dfa5b92903901af4987f492e26a2f65d");
            Assert.IsNotEmpty(path);
            // Unity 2021 不允许直接打开 Git 包的只读场景。只打开临时副本，
            // 保留外部脚本和材质 GUID，同时与已打开、未保存的业务场景隔离。
            string copy = "Assets/UPandaRobotScene_" + System.Guid.NewGuid().ToString("N") + ".unity";
            Assert.IsTrue(AssetDatabase.CopyAsset(path, copy), path);
            Scene scene = default;
            try
            {
                scene = EditorSceneManager.OpenScene(copy, OpenSceneMode.Additive);
                var controllers = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<CCDIKController>(true)).ToArray();
                Assert.AreEqual(1, controllers.Length, "六轴示例须绑定 CCDIKController");
                var robot = controllers[0];
                Assert.IsNotNull(robot.GetComponent<RobotAngleRecoder>());
                Assert.AreEqual(6, robot.joints.Length);
                Transform parent = robot.transform;
                for (int i = 0; i < robot.joints.Length; i++)
                {
                    Transform joint = robot.joints[i].joint;
                    Assert.IsNotNull(joint);
                    Assert.AreEqual("J" + (i + 1), joint.name);
                    Assert.IsTrue(joint.IsChildOf(parent), joint.name);
                    parent = joint;
                }
                Assert.IsNotNull(robot.endEffector);
                Assert.IsTrue(robot.endEffector.IsChildOf(parent));
                var renderers = robot.GetComponentsInChildren<MeshRenderer>(true);
                Assert.IsNotEmpty(renderers);
                foreach (var renderer in renderers)
                    Assert.IsNotNull(renderer.sharedMaterial, renderer.name + " 的材质已丢失");
            }
            finally
            {
                if (scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                Assert.IsTrue(AssetDatabase.DeleteAsset(copy), copy);
            }
        }

        [Test]
        public void UiCameraResourceDoesNotRequireOptionalRenderPipeline()
        {
            var prefab = Resources.Load<GameObject>("UI/UICamera");
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(prefab.GetComponent<Camera>());
            Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(prefab));
            // 即使在安装 URP 的宿主里也要排除预制体对可选管线的硬引用。
            string[] dependencies = AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(prefab));
            Assert.IsFalse(dependencies.Any(p => p.StartsWith("Packages/com.unity.render-pipelines.")),
                "基础相机预制体应由 UIManager 在运行时按管线补齐组件。");
        }
    }
}
