using System;
using System.Collections.Generic;
using UnityEngine;

namespace UPandaGF
{
    internal enum PanelState
    {
        Open,
        Closing,
        Closed
    }

    internal sealed class PanelRecord
    {
        public string path;
        public Type panelType;
        public BasePanel panel;
        public ILifetimeScope scope;
        public IDisposable scopeCleanup;
        internal void DetachScope()
        {
            scope = null;
            var cleanup = scopeCleanup;
            scopeCleanup = null;
            cleanup?.Dispose();
        }
        public PanelState state;
        public int generation;
        internal UIPanelHandle snapshotHandle;
        public E_UI_Layer layer;
        public int order;
        public int sequence;
        public bool modal;
        public bool pauseGame;
        public bool closeOnBack;
        public bool pool;
        public bool openCompleted;
        public bool paused;
        public CanvasGroup group;
        public bool initialInteractable;
        public bool initialBlocksRaycasts;
        public IDisposable pauseLease;
        public IDisposable inputLease;
        public double loadMilliseconds;
        public double openMilliseconds;
    }

    /// <summary>维护五层顺序和返回键目标。调用方需要跨回调遍历时显式获取快照。</summary>
    internal sealed class UIPanelLayers
    {
        private int sequenceSeed;
        private int refreshVersion;
        private readonly List<PanelRecord>[] layerStacks =
        {
            new List<PanelRecord>(),
            new List<PanelRecord>(),
            new List<PanelRecord>(),
            new List<PanelRecord>(),
            new List<PanelRecord>()
        };

        internal void Add(PanelRecord record, ILogService log)
        {
            int index = (int)record.layer;
            if (index < 0 || index >= layerStacks.Length)
            {
                log.Error("[UIManager] 非法 UI 层级：" + record.layer);
                return;
            }
            record.sequence = ++sequenceSeed;
            List<PanelRecord> stack = layerStacks[index];
            stack.Remove(record);
            stack.Add(record);
            SortLayer(index);
            RefreshBlocking(log);
        }

        internal void Remove(PanelRecord record)
        {
            int index = (int)record.layer;
            if (index < 0 || index >= layerStacks.Length) return;
            layerStacks[index].Remove(record);
            SortLayer(index);
        }

        private void SortLayer(int index)
        {
            if (index < 0 || index >= layerStacks.Length) return;
            List<PanelRecord> stack = layerStacks[index];
            stack.Sort((left, right) =>
            {
                int orderCompare = left.order.CompareTo(right.order);
                return orderCompare != 0 ? orderCompare : left.sequence.CompareTo(right.sequence);
            });
            for (int i = 0; i < stack.Count; i++)
            {
                if (stack[i].panel != null) stack[i].panel.transform.SetSiblingIndex(i);
            }
        }

        internal void BringToFront(PanelRecord record, ILogService log)
        {
            if (record == null) return;
            int index = (int)record.layer;
            if (index < 0 || index >= layerStacks.Length) return;

            int maxOrder = 0;
            List<PanelRecord> stack = layerStacks[index];
            for (int i = 0; i < stack.Count; i++)
                if (stack[i].order > maxOrder) maxOrder = stack[i].order;
            record.order = maxOrder == int.MaxValue ? int.MaxValue : maxOrder + 1;
            record.sequence = ++sequenceSeed;
            SortLayer(index);
            RefreshBlocking(log);
        }

        internal PanelRecord Top(E_UI_Layer layer)
        {
            int index = (int)layer;
            if (index < 0 || index >= layerStacks.Length) return null;
            List<PanelRecord> stack = layerStacks[index];
            for (int i = stack.Count - 1; i >= 0; i--)
                if (stack[i] != null && stack[i].panel != null) return stack[i];
            return null;
        }

        // 遍历期间没有用户回调。句柄只保存所属管理器和代次，不持有池中面板实例。
        internal void CopyHandles(UIManager owner, List<UIPanelHandle> destination, E_UI_Layer? layer)
        {
            destination.Clear();
            for (int index = 0; index < layerStacks.Length; index++)
            {
                if (layer.HasValue && index != (int)layer.Value) continue;
                var stack = layerStacks[index];
                for (int i = 0; i < stack.Count; i++)
                {
                    PanelRecord record = stack[i];
                    if (record == null || record.panel == null) continue;
                    if (record.snapshotHandle == null)
                        record.snapshotHandle = new UIPanelHandle(owner, record.path, record.panelType,
                            record.layer, record.generation);
                    destination.Add(record.snapshotHandle);
                }
            }
        }

        internal List<PanelRecord> Snapshot()
        {
            List<PanelRecord> result = new List<PanelRecord>();
            for (int layerIndex = 0; layerIndex < layerStacks.Length; layerIndex++)
            {
                List<PanelRecord> stack = layerStacks[layerIndex];
                for (int i = 0; i < stack.Count; i++)
                {
                    if (stack[i] != null && stack[i].panel != null) result.Add(stack[i]);
                }
            }
            return result;
        }

        internal PanelRecord BackTarget()
        {
            for (int i = layerStacks.Length - 1; i >= 0; i--)
            {
                if (i == (int)E_UI_Layer.Toast) continue;
                PanelRecord top = Top((E_UI_Layer)i);
                if (top != null) return top;
            }
            return null;
        }

        internal void Clear()
        {
            refreshVersion++;
            foreach (var stack in layerStacks) stack.Clear();
        }

        internal void RefreshBlocking(ILogService log)
        {
            // 逆向找最高模态，再按原有的自底向上顺序通知。正常刷新无需分配临时列表。
            int version = ++refreshVersion;
            PanelRecord modal = null;
            for (int layer = layerStacks.Length - 1; layer >= 0 && modal == null; layer--)
            {
                var stack = layerStacks[layer];
                for (int i = stack.Count - 1; i >= 0; i--)
                {
                    var item = stack[i];
                    if (!item.modal || item.panel == null || item.state != PanelState.Open) continue;
                    modal = item;
                    break;
                }
            }

            bool blocked = modal != null;
            foreach (var stack in layerStacks)
            {
                for (int i = 0; i < stack.Count; i++)
                {
                    var item = stack[i];
                    if (item.panel == null) continue;
                    if (item == modal) blocked = false;
                    UIPanelModality.SetPaused(item, blocked, log);
                    // 回调可能重入开关面板。内层已按新顺序处理，旧遍历必须立即停止。
                    if (version != refreshVersion) return;
                }
            }
        }
    }
}
