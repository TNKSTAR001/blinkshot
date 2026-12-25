using System.Collections.Generic;

namespace UnityEngine.EventSystems
{
    public abstract class BaseRaycaster : UIBehaviour
    {
        internal static readonly List<BaseRaycaster> All = new List<BaseRaycaster>();
        public abstract Camera eventCamera { get; }
        public virtual int sortOrderPriority => int.MinValue;
        public virtual int renderOrderPriority => int.MinValue;
        public BaseRaycaster rootRaycaster => this;
        public abstract void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList);
        protected override void OnEnable() { base.OnEnable(); if (!All.Contains(this)) All.Add(this); }
        protected override void OnDisable() { All.Remove(this); base.OnDisable(); }
    }

    /// <summary>Turns device input into events. Hosts of the runner feed UiSystem instead of writing modules.</summary>
    [RequireComponent(typeof(EventSystem))]
    public abstract class BaseInputModule : UIBehaviour
    {
        protected readonly List<RaycastResult> m_RaycastResultCache = new List<RaycastResult>();
        protected EventSystem eventSystem => EventSystem.current;
        public bool sendPointerHoverToParent { get; set; } = true;
        protected override void OnEnable() { base.OnEnable(); if (TryGetComponent(out EventSystem s)) s.UpdateModules(); }
        protected override void OnDisable() { if (TryGetComponent(out EventSystem s)) s.UpdateModules(); base.OnDisable(); }
        public abstract void Process();
        public virtual bool IsPointerOverGameObject(int pointerId) => false;
        public virtual bool ShouldActivateModule() => enabled && gameObject.activeInHierarchy;
        public virtual void DeactivateModule() { }
        public virtual void ActivateModule() { }
        public virtual void UpdateModule() { }
        public virtual bool IsModuleSupported() => true;
        public virtual int ConvertUIToolkitPointerId(PointerEventData sourcePointerData) => sourcePointerData.pointerId;
        protected static RaycastResult FindFirstRaycast(List<RaycastResult> candidates) { for (int i = 0; i < candidates.Count; i++) if (candidates[i].gameObject != null) return candidates[i]; return default; }
    }

    /// <summary>Component form of the built-in input route, for scenes that add a module themselves.</summary>
    public class StandaloneInputModule : BaseInputModule { public override void Process() { } }
}
