using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UPandaGF
{
    /// <summary>
    /// 每个 UIManager 独占的空闲实例池。资源租约始终挂在实例的 PanelResourceLease 上，
    /// 归还不释放预制体，清池销毁时才释放。打开记录和句柄由管理器负责。
    /// </summary>
    internal sealed class UIPanelPool
    {
        private readonly Dictionary<string, Stack<GameObject>> entries = new Dictionary<string, Stack<GameObject>>();
        private Transform root;
        internal int Hits { get; private set; }
        internal int Misses { get; private set; }
        internal int Returned { get; private set; }
        internal int Count
        {
            get
            {
                int count = 0;
                foreach (var stack in entries.Values) count += stack.Count;
                return count;
            }
        }

        internal bool TryTake(string path, out GameObject instance)
        {
            if (entries.TryGetValue(path, out var stack))
            {
                while (stack.Count > 0)
                {
                    instance = stack.Pop();
                    if (instance == null) continue;
                    Hits++;
                    return true;
                }
            }
            instance = null;
            Misses++;
            return false;
        }

        internal bool TryReturn(PanelRecord record, Transform owner, int capacity)
        {
            if (capacity <= 0 || record.panel == null) return false;
            if (!entries.TryGetValue(record.path, out var stack))
            {
                stack = new Stack<GameObject>();
                entries.Add(record.path, stack);
            }
            if (stack.Count >= capacity) return false;

            if (record.group != null)
            {
                record.group.interactable = record.initialInteractable;
                record.group.blocksRaycasts = record.initialBlocksRaycasts;
            }
            if (root == null)
            {
                root = new GameObject("UIPanelPool").transform;
                root.SetParent(owner, false);
                root.gameObject.SetActive(false);
            }
            GameObject instance = record.panel.gameObject;
            instance.transform.SetParent(root, false);
            instance.SetActive(false);
            stack.Push(instance);
            Returned++;
            return true;
        }

        internal void AppendDiagnostics(List<UIPoolEntryDiagnostic> output)
        {
            foreach (var pair in entries)
                if (pair.Value.Count > 0)
                    output.Add(new UIPoolEntryDiagnostic { Key = pair.Key, Count = pair.Value.Count });
        }

        internal int Clear(ILogService log)
        {
            int destroyed = 0;
            foreach (var stack in entries.Values)
            {
                while (stack.Count > 0)
                {
                    GameObject instance = stack.Pop();
                    if (instance == null) continue;
                    try { instance.GetComponent<BasePanel>()?.DisposeEventScopes(); }
                    catch (Exception e) { log.LogException(e); }
                    Object.Destroy(instance);
                    destroyed++;
                }
            }
            entries.Clear();
            if (root != null) Object.Destroy(root.gameObject);
            root = null;
            return destroyed;
        }
    }
}
