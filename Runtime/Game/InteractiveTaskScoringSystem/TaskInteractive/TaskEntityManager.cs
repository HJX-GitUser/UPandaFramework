using System.Collections.Generic;
using UnityEngine;

namespace UPandaGF.Gameplay.InteractiveScoring
{
    /// <summary>
    /// 任务交互对象管理器
    /// </summary>
    public class TaskEntityManager : LazySingletonBase<TaskEntityManager>
    {
        private readonly Dictionary<TaskDataManager, Dictionary<string, TaskEntityBase>> registries =
            new Dictionary<TaskDataManager, Dictionary<string, TaskEntityBase>>();

        /// <summary>是否注册过实体（静态判断，不会触发单例创建）</summary>
        public static bool HasRegistered { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistration() => HasRegistered = false;

        public void Register(TaskEntityBase arg)
        {
            if (arg == null || arg.StepIDGroup == null) return;
            TaskDataManager owner = arg.Host;
            if (owner == null) return;
            foreach (string id in arg.StepIDGroup)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (!registries.TryGetValue(owner, out var registry))
                {
                    registry = new Dictionary<string, TaskEntityBase>();
                    registries.Add(owner, registry);
                    HasRegistered = true;
                }
                if (registry.TryGetValue(id, out var existing) && existing != null && existing != arg)
                {
                    PLogger.LogError($"步骤ID「{id}」重复注册！\n新对象：{arg.name}\n已注册：{existing.name}");
                    continue;
                }
                registry[id] = arg;
            }
        }

        internal void Unregister(TaskDataManager owner, TaskEntityBase entity)
        {
            if (!registries.TryGetValue(owner, out var registry) || entity.StepIDGroup == null) return;
            foreach (string id in entity.StepIDGroup)
                if (!string.IsNullOrEmpty(id) && registry.TryGetValue(id, out var current) && current == entity)
                    registry.Remove(id);
            if (registry.Count == 0) Clear(owner);
        }

        public TaskEntityBase FindEntity(string id) => FindEntity(TaskDataManager.Instance, id);

        public TaskEntityBase FindEntity(TaskDataManager owner, string id)
        {
            if (owner != null && !string.IsNullOrEmpty(id) && registries.TryGetValue(owner, out var registry)
                && registry.TryGetValue(id, out var entity) && entity != null && entity.Host == owner) return entity;
            Debug.LogError($"无法在指定的评分宿主中找到交互实体 {id}，请检查宿主与步骤 ID。");
            return null;
        }

        public void Clear(TaskDataManager owner)
        {
            if (ReferenceEquals(owner, null)) return;
            registries.Remove(owner);
            HasRegistered = registries.Count > 0;
        }

        public void Clear()
        {
            registries.Clear();
            HasRegistered = false;
        }
    }
}

