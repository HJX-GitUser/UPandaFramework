namespace UPandaGF.Gameplay.Tasks
{
    /// <summary>
    /// 奖励接收端：任务系统只负责"说出要发什么"，由具体实现决定发给谁、怎么发。
    /// 默认实现见 PlayerRewardService（也可自行实现，接到背包 / 角色属性系统上）。
    /// </summary>
    public interface IRewardReceiver
    {
        void GrantExperience(int amount);
        void GrantGold(int amount);
        void GrantItem(string itemId, int amount);
    }

    /// <summary>
    /// 可选的整单发奖接口。接收端按玩家、任务 ID 和提交轮次持久化去重，重试时已到账的订单直接返回。
    /// 轮次从 1 开始。发生异常时管理器保留本轮进度，下一次提交会使用相同轮次。
    /// </summary>
    public interface IQuestRewardReceiver : IRewardReceiver
    {
        void GrantQuestReward(string questId, int completionNumber, QuestReward reward);
    }
}
