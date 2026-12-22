using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UPandaGF.Gameplay.Tasks;

namespace UPandaGF.Tests
{
    public class QuestTurnInTests
    {
        private class Receiver : IRewardReceiver
        {
            public readonly List<string> Grants = new List<string>();
            public Action BeforeGold;
            public string FailedItem;

            public void GrantExperience(int amount) => Grants.Add("xp:" + amount);

            public void GrantGold(int amount)
            {
                BeforeGold?.Invoke();
                Grants.Add("gold:" + amount);
            }

            public void GrantItem(string itemId, int amount)
            {
                if (itemId == FailedItem) throw new InvalidOperationException("背包已满");
                Grants.Add(itemId + ":" + amount);
            }
        }

        private sealed class ReceiptReceiver : Receiver, IQuestRewardReceiver
        {
            public readonly List<int> Attempts = new List<int>();
            public readonly HashSet<int> Paid = new HashSet<int>();

            public void GrantQuestReward(string questId, int completionNumber, QuestReward reward)
            {
                Assert.AreEqual(Id, questId);
                Assert.AreEqual(2, reward.experience);
                Assert.AreEqual(2, reward.items.Count);
                Attempts.Add(completionNumber);
                reward.items.Clear();
                if (Paid.Add(completionNumber) && completionNumber == 1)
                    throw new InvalidOperationException("到账后应答丢失");
            }
        }

        private const string Id = "turn-in";
        private static readonly string[] Rewards = { "xp:2", "gold:3", "herb:1", "ore:4" };
        private QuestDefinition definition;
        private QuestManager manager;
        private Receiver receiver;

        [SetUp]
        public void SetUp()
        {
            definition = ScriptableObject.CreateInstance<QuestDefinition>();
            definition.questId = Id;
            definition.objectives.Add(new QuestObjective { targetId = "wolf" });
            definition.reward = new QuestReward { experience = 2, gold = 3 };
            definition.reward.AddItem("herb", 1);
            definition.reward.AddItem("ore", 4);
            var host = new GameObject(nameof(QuestTurnInTests));
            host.SetActive(false);
            manager = host.AddComponent<QuestManager>();
            manager.DefinitionLoader = () => new[] { definition };
            manager.RewardReceiver = receiver = new Receiver();
            host.SetActive(true);
            Complete();
        }

        [TearDown]
        public void TearDown()
        {
            if (manager != null) UnityEngine.Object.DestroyImmediate(manager.gameObject);
            if (definition != null) UnityEngine.Object.DestroyImmediate(definition);
        }

        private void Complete()
        {
            Assert.IsTrue(manager.AcceptQuest(Id));
            manager.ReportKill("wolf");
            Assert.AreEqual(QuestStatus.Completed, manager.GetQuest(Id).status);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RetryAfterItemFailureKeepsConfirmedRewards(bool reload)
        {
            receiver.FailedItem = "ore";
            Assert.Throws<InvalidOperationException>(() => manager.TurnInQuest(Id));
            Assert.AreEqual(QuestStatus.Completed, manager.GetQuest(Id).status);
            Assert.AreEqual(0, manager.GetQuest(Id).completionCount);
            if (reload)
            {
                string save = manager.SaveToJson();
                manager.Initialize(true);
                Assert.IsTrue(manager.LoadFromJson(save));
            }
            receiver.FailedItem = null;
            Assert.IsTrue(manager.TurnInQuest(Id));
            CollectionAssert.AreEqual(Rewards, receiver.Grants);
            Assert.AreEqual(1, manager.GetQuest(Id).completionCount);
        }

        [Test]
        public void RewardCallbackCannotSubmitTheSameQuestAgain()
        {
            bool nested = false;
            receiver.BeforeGold = () =>
            {
                receiver.BeforeGold = null;
                nested = manager.TurnInQuest(Id);
            };
            Assert.IsTrue(manager.TurnInQuest(Id));
            Assert.IsFalse(nested);
            CollectionAssert.AreEqual(Rewards, receiver.Grants);
            Assert.AreEqual(1, manager.GetQuest(Id).completionCount);
        }

        [Test]
        public void NextDailyRoundStartsWithFreshRewardProgress()
        {
            definition.isRepeatable = true;
            receiver.BeforeGold = () => throw new InvalidOperationException("金币服务暂不可用");
            Assert.Throws<InvalidOperationException>(() => manager.TurnInQuest(Id));
            receiver.BeforeGold = null;
            Assert.IsTrue(manager.TurnInQuest(Id));
            Complete();
            Assert.IsTrue(manager.TurnInQuest(Id));
            CollectionAssert.AreEqual(new List<string>(Rewards) { "xp:2", "gold:3", "herb:1", "ore:4" }, receiver.Grants);
            Assert.AreEqual(2, manager.GetQuest(Id).completionCount);
        }

        [Test]
        public void ReceiptReceiverCanDeduplicateAfterCommitAndReload()
        {
            definition.isRepeatable = true;
            var account = new ReceiptReceiver();
            manager.RewardReceiver = account;
            Assert.Throws<InvalidOperationException>(() => manager.TurnInQuest(Id));
            string save = manager.SaveToJson();
            manager.Initialize(true);
            Assert.IsTrue(manager.LoadFromJson(save));
            Assert.IsTrue(manager.TurnInQuest(Id));
            Complete();
            Assert.IsTrue(manager.TurnInQuest(Id));
            CollectionAssert.AreEqual(new[] { 1, 1, 2 }, account.Attempts);
            Assert.AreEqual(2, account.Paid.Count);
            Assert.IsEmpty(account.Grants);
            Assert.AreEqual(2, definition.reward.items.Count);
        }

        [Test]
        public void ChangedRewardsOrMissingReceiverCannotDiscardPendingItems()
        {
            receiver.FailedItem = "ore";
            Assert.Throws<InvalidOperationException>(() => manager.TurnInQuest(Id));
            var record = JsonUtility.FromJson<QuestSaveData>(manager.SaveToJson());
            byte[] encoded = VersionedDataSerializer.Serialize(record, "save");
            var restored = VersionedDataSerializer.Deserialize<QuestSaveData>(encoded, "save", out bool legacy);
            Assert.IsFalse(legacy);
            manager.Initialize(true);
            Assert.IsTrue(manager.LoadFromJson(JsonUtility.ToJson(restored)));
            receiver.FailedItem = null;
            definition.reward.items.Reverse();
            Assert.IsFalse(manager.TurnInQuest(Id));
            definition.reward.items.Reverse();
            manager.RewardReceiver = null;
            Assert.IsFalse(manager.TurnInQuest(Id));
            Assert.AreEqual(QuestStatus.Completed, manager.GetQuest(Id).status);
            manager.RewardReceiver = receiver;
            Assert.IsTrue(manager.TurnInQuest(Id));
            CollectionAssert.AreEqual(Rewards, receiver.Grants);
        }

        [Test]
        public void VersionOneRecordStartsWithFullReward()
        {
            Assert.IsTrue(manager.LoadFromJson("{\"version\":1,\"quests\":[{\"questId\":\"turn-in\",\"status\":3}]}"));
            manager.RewardReceiver = null;
            Assert.IsFalse(manager.TurnInQuest(Id));
            manager.RewardReceiver = receiver;
            Assert.IsTrue(manager.TurnInQuest(Id));
            CollectionAssert.AreEqual(Rewards, receiver.Grants);
        }

        [Test]
        public void EmptyRewardNeedsNoReceiver()
        {
            definition.reward = null;
            manager.RewardReceiver = null;
            Assert.IsTrue(manager.TurnInQuest(Id));
            Assert.AreEqual(QuestStatus.TurnedIn, manager.GetQuest(Id).status);
        }

        [Test]
        public void WalletObserverFailureDoesNotRepeatCommittedBalance()
        {
            var host = new GameObject("Wallet");
            host.SetActive(false);
            try
            {
                var wallet = host.AddComponent<PlayerRewardService>();
                wallet.OnGoldChanged += amount => throw new InvalidOperationException("金币显示失败");
                manager.RewardReceiver = wallet;
                LogAssert.Expect(LogType.Exception, new Regex("金币显示失败"));
                Assert.IsTrue(manager.TurnInQuest(Id));
                Assert.IsFalse(manager.TurnInQuest(Id));
                Assert.AreEqual(3, wallet.gold);
                Assert.AreEqual(4, wallet.GetItemAmount("ore"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
