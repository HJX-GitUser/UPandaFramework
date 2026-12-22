using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace UPandaGF.Gameplay.InteractiveScoring
{
    /// <summary>
    /// 交互触发接口
    /// </summary>
    public interface InteractiveTrigger
    {
        void OnEnter();
        void OnExit();
        void OnStay();
        void OnSelect();

        void OnSelectExit();

    }

    /// <summary>
    /// 任务交互对象
    /// </summary>
    public abstract class TaskEntityBase : MonoBehaviour, InteractiveTrigger
    {
        public string[] StepIDGroup;
        [SerializeField, Tooltip("跨层级实体可显式指定宿主。留空时使用最近的父级宿主，或同场景唯一宿主。")]
        private TaskDataManager host;
        public TaskDataManager Host => ReferenceEquals(host, null) ? TaskDataManager.ResolveHost(this) : host;

        protected float outlineWidth = 4;


        protected virtual void Awake()
        {
            host = Host;
            if (host != null) TaskEntityManager.Instance.Register(this);
            else Debug.LogWarning($"交互实体 {name} 找不到唯一的评分宿主，请显式绑定。", this);
            // 修复：不再自动挂载示例触发器，请显式挂载 TaskTriggerExample（或自行实现 InteractiveTrigger 触发器）
        }

        public void BindHost(TaskDataManager owner)
        {
            if (Application.isPlaying && host != null && TaskEntityManager.HasRegistered)
                TaskEntityManager.Instance.Unregister(host, this);
            host = owner;
            if (Application.isPlaying && host != null && gameObject.activeInHierarchy)
                TaskEntityManager.Instance.Register(this);
        }

        protected virtual void OnDestroy()
        {
            if (host != null && TaskEntityManager.HasRegistered)
                TaskEntityManager.Instance.Unregister(host, this);
        }


        /// <summary>
        /// 执行动作,任务检查通过后调用
        /// </summary>
        /// <param name="callback"></param>
        public abstract void Execute(UnityAction callback);

        /// <summary>
        /// 激活交互
        /// </summary>
        public abstract void EnableInteractive();

        /// <summary>
        /// 关闭交互
        /// </summary>
        public abstract void DisableInteractive();

        /// <summary>
        /// 启动引导
        /// </summary>
        public abstract void EnableGuide();


        #region 交互触发接口
        public abstract void OnEnter();

        public abstract void OnExit();

        public abstract void OnStay();

        public virtual void OnSelect()
        {
            //Debug.Log($"{id} OnSelect");
            if (host == null)
            {
                Debug.LogError("场景中缺少 TaskDataManager，无法进行任务检查");
                return;
            }
            host.OperationCheck(this);
        }

        public abstract void OnSelectExit();

        public abstract void Skip();

        #endregion

        public bool IsPointerOverUI()
        {
            // EventSystem.current.IsPointerOverGameObject() 是 Unity 内置方法
            // 注意：这个方法在触摸屏上可能有一些特殊情况
            return EventSystem.current != null &&
                   EventSystem.current.IsPointerOverGameObject();
        }
    }
}

