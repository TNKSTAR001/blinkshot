using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PrairieStatic.Runner;

namespace UnityEngine
{
    public sealed class GameObject : Object
    {
        internal Transform tr;
        internal readonly List<Component> components = new List<Component>(4);
        bool selfActive = true;
        /// <summary>Cached: active itself and every ancestor active.</summary>
        internal bool activeInTree = true;
        int layerIndex;
        string tagName = "Untagged";

        public GameObject() : this("New Game Object") { }
        public GameObject(string name) { base.name = name; SetTransform(new Transform()); }
        [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "typeof() arguments keep their constructors, and lifecycle methods are kept by the assemblies that define them.")]
        public GameObject(string name, params Type[] components) : this(name) { if (components != null) foreach (var c in components) AddComponent(c); }

        void SetTransform(Transform t) { tr = t; t.go = this; components.Insert(0, t); t.live = true; }

        public Transform transform { get { ThrowIfDestroyed(); return tr; } }
        public GameObject gameObject => this;
        public int layer
        {
            get => layerIndex;
            set { if ((uint)value > 31u) throw new ArgumentException("Layer must be in 0..31"); layerIndex = value; }
        }
        public string tag { get => tagName; set => tagName = value ?? "Untagged"; }
        public bool CompareTag(string tag) => tagName == tag;
        public bool isStatic { get; set; }
        public bool activeSelf => selfActive;
        public bool activeInHierarchy => !destroyed && activeInTree;

        public void SetActive(bool value)
        {
            ThrowIfDestroyed(); if (selfActive == value) return; selfActive = value; RefreshActive();
        }
        /// <summary>Presets the flag without messages: used while a clone is being assembled.</summary>
        internal void PresetInactive() { selfActive = false; activeInTree = false; }

        /// <summary>Recomputes activity after SetActive or reparenting and runs OnEnable/OnDisable down the tree.</summary>
        internal void RefreshActive()
        {
            bool now = selfActive && (ReferenceEquals(tr.parentTr, null) || tr.parentTr.go.activeInTree); if (now == activeInTree) return;
            activeInTree = now; SceneEvents.ActiveChanged?.Invoke(this);
            // Index loops: a message may add components or children, which then take their own activation path.
            int count = components.Count;
            for (int i = 0; i < count && i < components.Count && activeInTree == now; i++)
            {
                var c = components[i]; if (now) c.OnObjectActivated(); if (activeInTree == now) c.RefreshLive();
            }
            if (activeInTree != now) return;
            var kids = tr.kids; for (int i = 0; i < kids.Count && activeInTree == now; i++) kids[i].go.RefreshActive();
        }

        public T AddComponent<[DynamicallyAccessedMembers(Keep.Component)] T>() where T : Component => (T)AddComponent(typeof(T));
        [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Types named by RequireComponent are typeof() arguments; hosts root the assemblies that define components.")]
        public Component AddComponent([DynamicallyAccessedMembers(Keep.Component)] Type componentType)
        {
            ThrowIfDestroyed();
            if (componentType == null) throw new ArgumentNullException(nameof(componentType));
            if (componentType.IsAbstract || !typeof(Component).IsAssignableFrom(componentType)) { Debug.LogError("Can't add component '" + componentType.Name + "': it is abstract or not a Component."); return null; }
            if (typeof(Transform).IsAssignableFrom(componentType)) return ReplaceTransform(componentType);
            var info = ComponentInfo.Get(componentType);
            if (info.SingleInstance != null && !IsNull(GetComponent(info.SingleInstance)))
            {
                Debug.LogError("Can't add '" + componentType.Name + "' to " + name + " because a '" + info.SingleInstance.Name + "' is already added to the game object!"); return null;
            }
            foreach (var required in info.Required) if (IsNull(GetComponent(required))) AddComponent(required);
            var c = info.Create(); c.go = this; components.Add(c); c.OnAttached(); SceneEvents.ComponentAdded?.Invoke(c);
            if (activeInTree) { c.OnObjectActivated(); if (!c.destroyed) c.RefreshLive(); }
            return c;
        }

        /// <summary>Adding a RectTransform swaps the Transform for it, keeping place, parent and children.</summary>
        Component ReplaceTransform([DynamicallyAccessedMembers(Keep.Component)] Type type)
        {
            if (type.IsInstanceOfType(tr)) return tr;
            var fresh = (Transform)ComponentInfo.Get(type).Create(); var old = tr; components[0] = fresh; fresh.go = this; fresh.live = true; tr = fresh; fresh.Adopt(old);
            old.live = false; old.go = null; old.destroyed = true; fresh.OnAttached(); SceneEvents.ComponentAdded?.Invoke(fresh); return fresh;
        }

        public T GetComponent<T>() { ThrowIfDestroyed(); for (int i = 0; i < components.Count; i++) if (components[i] is T t) return t; return default; }
        public Component GetComponent(Type type) { ThrowIfDestroyed(); for (int i = 0; i < components.Count; i++) if (type.IsInstanceOfType(components[i])) return components[i]; return null; }
        public bool TryGetComponent<T>(out T component)
        {
            ThrowIfDestroyed(); for (int i = 0; i < components.Count; i++) if (components[i] is T t) { component = t; return true; }
            component = default; return false;
        }
        public bool TryGetComponent(Type type, out Component component) { component = GetComponent(type); return !IsNull(component); }
        public T[] GetComponents<T>() { var l = new List<T>(); GetComponents(l); return l.ToArray(); }
        public Component[] GetComponents(Type type) { var l = new List<Component>(); GetComponents(type, l); return l.ToArray(); }
        public void GetComponents<T>(List<T> results) { ThrowIfDestroyed(); results.Clear(); for (int i = 0; i < components.Count; i++) if (components[i] is T t) results.Add(t); }
        public void GetComponents(Type type, List<Component> results) { ThrowIfDestroyed(); results.Clear(); for (int i = 0; i < components.Count; i++) if (type.IsInstanceOfType(components[i])) results.Add(components[i]); }
        public int GetComponentCount() => components.Count;
        public Component GetComponentAtIndex(int index) => components[index];
        public int GetComponentIndex(Component component) => components.IndexOf(component);

        public T GetComponentInChildren<T>() => GetComponentInChildren<T>(false);
        public T GetComponentInChildren<T>(bool includeInactive)
        {
            ThrowIfDestroyed();
            if (includeInactive || activeInTree) for (int i = 0; i < components.Count; i++) if (components[i] is T t) return t;
            var kids = tr.kids; for (int i = 0; i < kids.Count; i++) { T t = kids[i].go.GetComponentInChildren<T>(includeInactive); if (t != null) return t; }
            return default;
        }
        public Component GetComponentInChildren(Type type) => GetComponentInChildren(type, false);
        public Component GetComponentInChildren(Type type, bool includeInactive)
        {
            ThrowIfDestroyed(); if (includeInactive || activeInTree) { var c = GetComponent(type); if (!IsNull(c)) return c; }
            var kids = tr.kids; for (int i = 0; i < kids.Count; i++) { var c = kids[i].go.GetComponentInChildren(type, includeInactive); if (!IsNull(c)) return c; }
            return null;
        }
        public T[] GetComponentsInChildren<T>() => GetComponentsInChildren<T>(false);
        public T[] GetComponentsInChildren<T>(bool includeInactive) { var l = new List<T>(); GetComponentsInChildren(includeInactive, l); return l.ToArray(); }
        public void GetComponentsInChildren<T>(List<T> results) => GetComponentsInChildren(false, results);
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) { ThrowIfDestroyed(); results.Clear(); CollectDown(includeInactive, results); }
        void CollectDown<T>(bool includeInactive, List<T> results)
        {
            if (includeInactive || activeInTree) for (int i = 0; i < components.Count; i++) if (components[i] is T t) results.Add(t);
            var kids = tr.kids; for (int i = 0; i < kids.Count; i++) kids[i].go.CollectDown(includeInactive, results);
        }
        public T GetComponentInParent<T>() => GetComponentInParent<T>(false);
        public T GetComponentInParent<T>(bool includeInactive)
        {
            ThrowIfDestroyed();
            for (var t = tr; !ReferenceEquals(t, null); t = t.parentTr) if (includeInactive || t.go.activeInTree) for (int i = 0; i < t.go.components.Count; i++) if (t.go.components[i] is T c) return c;
            return default;
        }
        public Component GetComponentInParent(Type type) => GetComponentInParent(type, false);
        public Component GetComponentInParent(Type type, bool includeInactive)
        {
            ThrowIfDestroyed();
            for (var t = tr; !ReferenceEquals(t, null); t = t.parentTr) if (includeInactive || t.go.activeInTree) { var c = t.go.GetComponent(type); if (!IsNull(c)) return c; }
            return null;
        }
        public T[] GetComponentsInParent<T>() => GetComponentsInParent<T>(false);
        public T[] GetComponentsInParent<T>(bool includeInactive) { var l = new List<T>(); GetComponentsInParent(includeInactive, l); return l.ToArray(); }
        public void GetComponentsInParent<T>(bool includeInactive, List<T> results)
        {
            ThrowIfDestroyed(); results.Clear();
            for (var t = tr; !ReferenceEquals(t, null); t = t.parentTr) if (includeInactive || t.go.activeInTree) for (int i = 0; i < t.go.components.Count; i++) if (t.go.components[i] is T c) results.Add(c);
        }

        internal override void DestroyNow()
        {
            if (destroyed) return;
            // Every OnDisable in the tree runs before the first OnDestroy.
            if (activeInTree) { selfActive = false; RefreshActive(); }
            if (destroyed) return; tr.DetachFromParent(); DestroyTree();
        }
        void DestroyTree()
        {
            if (destroyed) return;
            for (int i = tr.kids.Count - 1; i >= 0; i--) tr.kids[i].go.DestroyTree();
            for (int i = 1; i < components.Count; i++) components[i].Teardown();
            tr.kids.Clear(); tr.Teardown(); destroyed = true;
        }

        public static GameObject CreatePrimitive(PrimitiveType type)
        {
            var g = new GameObject(type.ToString()); g.AddComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Get(type); g.AddComponent<MeshRenderer>(); return g;
        }
    }

    public enum PrimitiveType { Sphere = 0, Capsule = 1, Cylinder = 2, Cube = 3, Plane = 4, Quad = 5 }
}
