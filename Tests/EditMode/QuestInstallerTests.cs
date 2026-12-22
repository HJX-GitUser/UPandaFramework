using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UPandaGF.EditorTools;
using UPandaGF.Gameplay.Tasks;

namespace UPandaGF.Tests.EditMode
{
    public class QuestInstallerTests
    {
        private static readonly string[] Ids =
        {
            "Quest_KillWolves", "Quest_CollectHerbs", "Quest_ReachGate", "Quest_DailyPatrol"
        };

        private static QuestDefinition[] ReadExistingTemplates()
        {
            // 测试只能复用完整模板，不能在宿主缺少文件时触发补建。
            string script = AssetDatabase.GUIDToAssetPath("3d64b21fb15097a4fa61b4c52a9a9cc6");
            const string suffix = "/Demo/Editor/QuestDemoInstaller.cs";
            StringAssert.EndsWith(suffix, script);
            string folder = script.Substring(0, script.Length - suffix.Length) + "/Resources/Quests/";
            var templates = new QuestDefinition[Ids.Length];
            for (int i = 0; i < Ids.Length; i++)
            {
                string path = folder + Ids[i] + ".asset";
                templates[i] = AssetDatabase.LoadAssetAtPath<QuestDefinition>(path);
                Assert.IsNotNull(templates[i], path);
            }
            return templates;
        }

        [Test]
        public void InstallerReusesTheShippedQuestsAcrossRepeatedInvocations()
        {
            var templates = ReadExistingTemplates();
            var original = System.Array.ConvertAll(templates, t => EditorJsonUtility.ToJson(t));
            var selection = Selection.objects;
            try
            {
                QuestDemoInstaller.CreateSampleQuests();
                QuestDemoInstaller.CreateSampleQuests();
                for (int i = 0; i < Ids.Length; i++)
                {
                    string legacyPath = "Assets/upanda-framework/Runtime/Game/TaskSystem/Resources/Quests/" + Ids[i] + ".asset";
                    if (AssetDatabase.GetAssetPath(templates[i]) != legacyPath)
                        Assert.IsFalse(File.Exists(legacyPath), "不应在旧路径再创建同名资源");
                    Assert.AreEqual(original[i], EditorJsonUtility.ToJson(templates[i]));
                    Assert.AreSame(templates[i], Resources.Load<QuestDefinition>("Quests/" + Ids[i]));
                }
            }
            finally { Selection.objects = selection; }
        }

        [TestCase("Quest_KillWolves", "custom_id")]
        [TestCase("CustomWolves", "Quest_KillWolves")]
        public void InstallerRejectsDuplicateResourcePathOrQuestId(string name, string id)
        {
            var templates = ReadExistingTemplates();
            string folderName = "UPandaQuestCheck_" + System.Guid.NewGuid().ToString("N");
            string folder = "Assets/" + folderName;
            var selection = Selection.objects;
            Assert.IsNotEmpty(AssetDatabase.CreateFolder("Assets", folderName));
            try
            {
                AssetDatabase.CreateFolder(folder, "Resources");
                AssetDatabase.CreateFolder(folder + "/Resources", "Quests");
                string path = folder + "/Resources/Quests/" + name + ".asset";
                var other = Object.Instantiate(templates[0]);
                other.questId = id;
                AssetDatabase.CreateAsset(other, path);
                var error = Assert.Throws<System.InvalidOperationException>(QuestDemoInstaller.CreateSampleQuests);
                StringAssert.Contains(path, error.Message);
                Assert.AreEqual(id, AssetDatabase.LoadAssetAtPath<QuestDefinition>(path).questId);
            }
            finally
            {
                Selection.objects = selection;
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
