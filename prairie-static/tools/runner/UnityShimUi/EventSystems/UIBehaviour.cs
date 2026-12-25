namespace UnityEngine.EventSystems
{
    /// <summary>Base of interface components: a MonoBehaviour that also hears about layout and hierarchy changes.</summary>
    public abstract class UIBehaviour : MonoBehaviour
    {
        protected virtual void Awake() { }
        protected virtual void OnEnable() { }
        protected virtual void Start() { }
        protected virtual void OnDisable() { }
        protected virtual void OnDestroy() { }
        public virtual bool IsActive() => isActiveAndEnabled;
        /// <summary>Safe to call after destruction.</summary>
        public bool IsDestroyed() => this == null;

        protected virtual void OnRectTransformDimensionsChange() { }
        protected virtual void OnBeforeTransformParentChanged() { }
        protected virtual void OnTransformParentChanged() { }
        protected virtual void OnDidApplyAnimationProperties() { }
        protected virtual void OnCanvasGroupChanged() { }
        protected virtual void OnCanvasHierarchyChanged() { }

        internal void SendDimensionsChange() => OnRectTransformDimensionsChange();
        internal void SendParentChanging() => OnBeforeTransformParentChanged();
        internal void SendParentChanged() => OnTransformParentChanged();
        internal void SendGroupChanged() => OnCanvasGroupChanged();
        internal void SendCanvasChanged() => OnCanvasHierarchyChanged();
    }
}
