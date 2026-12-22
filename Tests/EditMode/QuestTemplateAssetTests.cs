using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UPandaGF.Gameplay.Tasks;

namespace UPandaGF.Tests.EditMode
{
    public class QuestTemplateAssetTests
    {
        [Test]
        public void BundledQuestsLoadWithOriginalIdsObjectivesAndPrerequisites()
        {
            // 与 QuestManager 使用相同的入口。只核对随包模板，允许宿主另外添加业务任务。
            var quests = Resources.LoadAll<QuestDefinition>(QuestDefinition.ResourceFolder);
            var wolves = RequireTemplate(quests, "Quest_KillWolves", "a135ebdeb5c0959459e0266734c7dc39");
            var herbs = RequireTemplate(quests, "Quest_CollectHerbs", "1fc5fe6ae6c38f8498ce4efb23e66c4f");
            var gate = RequireTemplate(quests, "Quest_ReachGate", "7150e0e1f5ff3bd448576bc712eb5d73");
            var patrol = RequireTemplate(quests, "Quest_DailyPatrol", "e27e0d26a3de27448a0549b6060dd358");

            Assert.IsEmpty(wolves.prerequisites);
            Assert.IsEmpty(patrol.prerequisites);
            CollectionAssert.AreEqual(new[] { wolves.GetQuestId() }, herbs.prerequisites);
            CollectionAssert.AreEqual(new[] { wolves.GetQuestId() }, gate.prerequisites);
            Assert.IsTrue(herbs.autoStart);
            Assert.IsTrue(patrol.isRepeatable);

            AssertObjective(wolves.objectives.Single(), ObjectiveType.Kill, "wolf", 5);
            AssertObjective(patrol.objectives.Single(), ObjectiveType.Kill, "wolf", 2);
            AssertObjective(gate.objectives.Single(), ObjectiveType.ReachLocation, "village_gate", 1);
            Assert.AreEqual(2, herbs.objectives.Count);
            AssertObjective(herbs.objectives[0], ObjectiveType.Collect, "herb", 3);
            AssertObjective(herbs.objectives[1], ObjectiveType.TalkToNPC, "elder", 1);
        }

        private static QuestDefinition RequireTemplate(QuestDefinition[] quests, string id, string guid)
        {
            var matches = quests.Where(q => q != null && q.GetQuestId() == id).ToArray();
            Assert.AreEqual(1, matches.Length, "任务模板缺失或 ID 重复：" + id);
            var quest = matches[0];
            // 避免同名的宿主副本掩盖包内脚本丢失，确保旧场景引用的资产仍有效。
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(quest)), id);
            var errors = new List<string>();
            Assert.IsTrue(quest.ValidateQuest(errors), id + "：" + string.Join("，", errors));
            Assert.IsFalse(quest.reward.IsEmpty, id);
            return quest;
        }

        private static void AssertObjective(QuestObjective objective, ObjectiveType type, string target, int amount)
        {
            Assert.AreEqual(type, objective.type);
            Assert.AreEqual(target, objective.targetId);
            Assert.AreEqual(amount, objective.requiredAmount);
            Assert.AreEqual(type + "_" + target, objective.GetObjectiveId());
        }
    }
}
