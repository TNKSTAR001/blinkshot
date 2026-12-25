using System;
using System.Collections.Generic;
using PrairieStatic.Runner;

namespace UnityEngine
{
    public class Component : Object
    {
        internal GameObject go;
        /// <summary>True while the engine should see the component: object active, component enabled, not destroyed.</summary>
        internal bool live;

        internal override string NameValue { get { ThrowIfDestroyed(); return go.name; } set { ThrowIfDestroyed(); go.name = value; } }
        public GameObject gameObject { get { ThrowIfDestroyed(); return go; } }
        public Transform transform { get { ThrowIfDestroyed(); return go.tr; } }
        public string tag { get => gameObject.tag; set => gameObject.tag = value; }
        public bool CompareTag(string tag) => gameObject.CompareTag(tag);
        public int GetComponentIndex() => gameObject.GetComponentIndex(this);

        public T GetComponent<T>() => gameObject.GetComponent<T>();
        public Component GetComponent(Type type) => gameObject.GetComponent(type);
        public bool TryGetComponent<T>(out T component) => gameObject.TryGetComponent(out component);
        public bool TryGetComponent(Type type, out Component component) => gameObject.TryGetComponent(type, out component);
        public T[] GetComponents<T>() => gameObject.GetComponents<T>();
        public Component[] GetComponents(Type type) => gameObject.GetComponents(type);
        public void GetComponents<T>(List<T> results) => gameObject.GetComponents(results);
        public void GetComponents(Type type, List<Component> results) => gameObject.GetComponents(type, results);
        public T GetComponentInChildren<T>() => gameObject.GetComponentInChildren<T>(false);
        public T GetComponentInChildren<T>(bool includeInactive) => gameObject.GetComponentInChildren<T>(includeInactive);
        public Component GetComponentInChildren(Type t) => gameObject.GetComponentInChildren(t, false);
        public Component GetComponentInChildren(Type t, bool includeInactive) => gameObject.GetComponentInChildren(t, includeInactive);
        public T[] GetComponentsInChildren<T>() => gameObject.GetComponentsInChildren<T>(false);
        public T[] GetComponentsInChildren<T>(bool includeInactive) => gameObject.GetComponentsInChildren<T>(includeInactive);
        public void GetComponentsInChildren<T>(List<T> results) => gameObject.GetComponentsInChildren(false, results);
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) => gameObject.GetComponentsInChildren(includeInactive, result);
        public T GetComponentInParent<T>() => gameObject.GetComponentInParent<T>(false);
        public T GetComponentInParent<T>(bool includeInactive) => gameObject.GetComponentInParent<T>(includeInactive);
        public Component GetComponentInParent(Type t) => gameObject.GetComponentInParent(t, false);
        public Component GetComponentInParent(Type t, bool includeInactive) => gameObject.GetComponentInParent(t, includeInactive);
        public T[] GetComponentsInParent<T>() => gameObject.GetComponentsInParent<T>(false);
        public T[] GetComponentsInParent<T>(bool includeInactive) => gameObject.GetComponentsInParent<T>(includeInactive);
        public void GetComponentsInParent<T>(bool includeInactive, List<T> results) => gameObject.GetComponentsInParent(includeInactive, results);

        /// <summary>The component's own switch: Behaviour and Renderer have one, a MeshFilter does not.</summary>
        internal virtual bool SelfEnabled => true;
        /// <summary>Called once when the component is attached, before any message.</summary>
        internal virtual void OnAttached() { }
        /// <summary>The object became active in the hierarchy, whatever the component's own switch says. MonoBehaviour runs Awake here.</summary>
        internal virtual void OnObjectActivated() { }
        internal virtual void OnLive() { }
        internal virtual void OnNotLive() { }

        internal void RefreshLive()
        {
            bool want = !destroyed && !ReferenceEquals(go, null) && !go.destroyed && go.activeInTree && SelfEnabled; if (want == live) return;
            live = want; if (want) OnLive(); else OnNotLive();
        }

        internal override void DestroyNow()
        {
            if (destroyed) return;
            if (this is Transform) { Debug.LogError("Can't destroy Transform component of '" + name + "'. Destroy the GameObject instead."); return; }
            GameObject owner = go; if (!ReferenceEquals(owner, null)) owner.components.Remove(this);
            Teardown();
        }
        /// <summary>Disable, final message, release. The owner has already dropped the component, or is going away itself.</summary>
        internal void Teardown()
        {
            if (destroyed) return;
            if (live) { live = false; OnNotLive(); }
            OnFinalMessage(); ReleaseResources(); destroyed = true; SceneEvents.ComponentDestroyed?.Invoke(this);
        }
        internal virtual void OnFinalMessage() { }
        /// <summary>Copies settings to a freshly added component of the same type. References inside the cloned tree are remapped by the caller's map.</summary>
        internal virtual void CopyTo(Component target, Cloner.Map map) { }
    }

    public class Behaviour : Component
    {
        bool on = true;
        public bool enabled { get => on; set { if (on == value) return; on = value; if (!destroyed) RefreshLive(); } }
        public bool isActiveAndEnabled => !destroyed && live;
        internal override bool SelfEnabled => on;
        /// <summary>Sets the switch without running messages, for clones that are still inactive.</summary>
        internal void PresetEnabled(bool value) => on = value;
    }
}
