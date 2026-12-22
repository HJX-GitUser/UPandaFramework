using System;
using UnityEngine;
using UnityEngine.Events;

namespace UPandaGF.Gameplay.InteractiveScoring
{
    public interface OperationStepCheck
    {
        /// <summary>
        /// 操作检查启动
        /// </summary>
        void OperationEnable();

        /// <summary>
        /// 检查操作是否正确
        /// </summary>
        /// <param name="arg"></param>
        /// <returns></returns>
        bool CheckOperation(TaskEntityBase arg);

        /// <summary>
        /// 操作引导
        /// </summary>
        void OperationInstructions();

        /// <summary>
        /// 操作执行
        /// </summary>
        /// <param name="callback"></param>
        void OpearationExecute(UnityAction callback);

        OperationPhase GetOperationPhase { get; }

        void OperationSkip();
    }

    /// <summary>
    /// 操作实体实现该接口后，由该操作自行判断满足条件
    /// </summary>
    public interface EntityOperationCheck
    {
        bool ConditionMet(TaskEntityBase arg);
    }

    /// <summary>
    /// 可重置的操作（修复：重新开始任务时把操作状态机复位，
    /// 否则上一轮残留的 Execute/Complete 状态会让本轮点击被忽略、任务卡住）
    /// </summary>
    public interface OperationResettable
    {
        void ResetOperation();
    }

    public enum OperationPhase
    {
        Prepare,        // 准备
        TargetCheck,    // 目标检查阶段
        Execute,        // 执行阶段
        Complete        // 完成
    }

    /// <summary>
    /// 操作步骤，判断操作是否正确
    /// </summary>
    public class OperationCheckBase : MonoBehaviour, OperationStepCheck,GetUniTaskID, OperationResettable
    {
        public string OperatingStepID;
        public OperationPhase operationPhase = OperationPhase.Prepare;
        // public OperatingStepData stepData;

        public TaskEntityBase TargetEntity;
        private TaskDataManager owner;
        private bool OwnsTarget => owner != null && TargetEntity != null && TargetEntity.Host == owner;
        EntityOperationCheck OpCheck;
        public OperationPhase GetOperationPhase => operationPhase;

        public string GetID => OperatingStepID;

        public bool AutoExecute = false;


        private void Reset()
        {
            GetUniTaskID Tid = transform.parent.GetComponent<GetUniTaskID>();
            if (Tid != null)
                OperatingStepID = Tid.GetID + "-" + transform.GetSiblingIndex();
            else OperatingStepID = null;
        }

        public void Start()
        {
            ResolveTarget();
        }

        private bool ResolveTarget()
        {
            TaskStepBase step = GetComponentInParent<TaskStepBase>(true);
            owner = step != null && step.Host != null ? step.Host : TaskDataManager.ResolveHost(this);
            if (TargetEntity == null)
            {
                TargetEntity = TaskEntityManager.Instance.FindEntity(owner, OperatingStepID);
                if (TargetEntity == null) return false;
            }
            if (!OwnsTarget)
            {
                Debug.LogError($"操作 {OperatingStepID} 的实体不属于当前评分宿主。", this);
                return false;
            }
            OpCheck = TargetEntity.GetComponent<EntityOperationCheck>();   // 修复：手工指定 TargetEntity 时同样要获取接口实现
            return true;
        }



        /// <summary>
        /// 操作启动
        /// </summary>
        public virtual void OperationEnable()
        {
            if (!ResolveTarget()) return;
            operationPhase = OperationPhase.TargetCheck;
            if (string.IsNullOrEmpty(OperatingStepID) || AutoExecute)  // 目标检查阶段自动通过 直接完成
            {
                if (TargetEntity == null) { Debug.LogWarning($"{name} 未配置目标实体，无法自动完成"); return; }   // 修复：空引用保护
                TargetEntity.OnSelect();
            }
            else
            {
                TargetEntity?.EnableInteractive();
            }
        }


        /// <summary>
        /// 操作执行
        /// </summary>
        /// <param name="callback"></param>
        public virtual void OpearationExecute(UnityAction callback)
        {
            if (!OwnsTarget) return;
            if (operationPhase == OperationPhase.Execute || operationPhase == OperationPhase.Complete)
            {
                Debug.Log("操作执行中，或已完成");
                EventCenter.Instance.EventTrigger(new TaskTipsInfoEvent("操作执行中,请等待", owner));
                return;
            }
            operationPhase = OperationPhase.Execute;//目标检查通过，切换执行阶段
            TargetEntity.Execute(() =>
            {
                if (this == null || !OwnsTarget || operationPhase != OperationPhase.Execute) return;
                operationPhase = OperationPhase.Complete;
                callback?.Invoke();
            });
        }

        /// <summary>
        /// 操作检查
        /// </summary>
        /// <param name="arg">触发的任务实体对象</param>
        /// <returns></returns>
        public virtual bool CheckOperation(TaskEntityBase arg)
        {
            if (!OwnsTarget || arg == null || arg.Host != owner) return false;
            switch (operationPhase)
            {
                case OperationPhase.Prepare:
                    return false;
                case OperationPhase.TargetCheck:
                    if (AutoExecute) return true;
                    if (OpCheck == null)
                    {
                        if (arg != TargetEntity) return false;
                    }
                    else
                    {
                        return OpCheck.ConditionMet(arg);
                    }
                    break;
                case OperationPhase.Execute:
                    // 说明：此处返回 true 以兼容只做引用比对的旧配置；重复点击不会重复执行（OpearationExecute 内有阶段拦截）
                    if (OpCheck != null)
                    {
                        return OpCheck.ConditionMet(arg);
                    }
                    break;
                case OperationPhase.Complete:
                    break;
            }
            return true;
        }

        public virtual void OperationInstructions()
        {
            if (!OwnsTarget) return;
            if (operationPhase == OperationPhase.TargetCheck)
                TargetEntity.EnableGuide();
            else
            {
                Debug.LogWarning("任务步骤没有处于检测状态，不执行引导");
                if (operationPhase == OperationPhase.Execute)
                    EventCenter.Instance.EventTrigger(new TaskTipsInfoEvent("步骤执行中,请等待", owner));
            }
        }

        public void OperationSkip()
        {
            if (!OwnsTarget) { Debug.LogWarning($"{name} 未找到本宿主的目标实体，跳过无效"); return; }
            TargetEntity.Skip();
        }

        /// <summary>
        /// 复位操作状态机（重新开始任务时调用）
        /// </summary>
        public virtual void ResetOperation()
        {
            operationPhase = OperationPhase.Prepare;
        }
    }
}


