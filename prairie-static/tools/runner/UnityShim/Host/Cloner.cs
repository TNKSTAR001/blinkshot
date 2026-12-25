using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PrairieStatic.Runner
{
    /// <summary>Object.Instantiate: copies an object tree with its components, or an asset. References that point inside the tree follow the copy.</summary>
    internal static class Cloner
    {
        internal sealed class Map
        {
            readonly Dictionary<Object, Object> pairs = new Dictionary<Object, Object>(ReferenceEqualityComparer.Instance);
            public void Add(Object from, Object to) => pairs[from] = to;
            public T Get<T>(T from) where T : Object => !ReferenceEquals(from, null) && pairs.TryGetValue(from, out var to) ? (T)to : from;
            public Object GetAny(Object from) => !ReferenceEquals(from, null) && pairs.TryGetValue(from, out var to) ? to : from;
        }

        public static Object Clone(Object original, Transform parent, bool worldStays, Vector3? position, Quaternion? rotation)
        {
            if (Object.IsNull(original)) throw new ArgumentException("The Object you want to instantiate is null.");
            GameObject source = original as GameObject ?? (original as Component)?.gameObject;
            if (ReferenceEquals(source, null)) { var asset = original.CloneAsset(); asset.name = original.name + "(Clone)"; return asset; }

            var map = new Map(); var made = new List<(GameObject from, GameObject to)>(); var copy = CloneTree(source, map, made); copy.name = source.name + "(Clone)";
            copy.transform.SetParent(parent, worldStays);
            if (position.HasValue) copy.transform.SetPositionAndRotation(position.Value, rotation ?? Quaternion.identity);
            foreach (var (from, to) in made) for (int i = 1; i < from.components.Count; i++)
                {
                    var c = map.Get(from.components[i]); if (from.components[i] is Behaviour b) ((Behaviour)c).PresetEnabled(b.enabled);
                    from.components[i].CopyTo(c, map);
                }
            // Children first, so that activating the root wakes a complete tree in one pass.
            for (int i = made.Count - 1; i >= 0; i--) if (made[i].from.activeSelf) made[i].to.SetActive(true);
            return original is GameObject ? copy : map.Get((Component)original);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "The original was made through AddComponent, which kept everything the copy needs.")]
        static GameObject CloneTree(GameObject source, Map map, List<(GameObject, GameObject)> made)
        {
            var copy = new GameObject(source.name) { layer = source.layer, tag = source.tag, isStatic = source.isStatic }; copy.PresetInactive(); map.Add(source, copy); made.Add((source, copy));
            if (source.transform.GetType() != typeof(Transform)) copy.AddComponent(source.transform.GetType());
            source.transform.CopyTo(copy.transform, map); map.Add(source.transform, copy.transform);
            // RequireComponent may already have added some of these.
            var used = new HashSet<Component>(ReferenceEqualityComparer.Instance);
            for (int i = 1; i < source.components.Count; i++)
            {
                var type = source.components[i].GetType(); Component c = null; foreach (var existing in copy.components) if (existing.GetType() == type && !used.Contains(existing)) { c = existing; break; }
                if (ReferenceEquals(c, null)) c = copy.AddComponent(type); used.Add(c); map.Add(source.components[i], c);
            }
            for (int i = 0; i < source.transform.childCount; i++) CloneTree(source.transform.GetChild(i).gameObject, map, made).transform.SetParent(copy.transform, false);
            return copy;
        }

        /// <summary>Public fields and [SerializeField] fields, like Unity's serializer. Other state starts fresh.</summary>
        [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Fields of component types are kept by AddComponent.")]
        internal static void CopySerializedFields(object from, object to, Map map)
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (var t = from.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(Flags))
                {
                    if (f.IsInitOnly || (f.Attributes & (FieldAttributes)0x80) != 0 || !(f.IsPublic || f.IsDefined(typeof(SerializeField), false))) continue;
                    if (TryCopy(f.GetValue(from), map, 0, out var value)) f.SetValue(to, value);
                }
        }
        [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Only makes more objects of types that already have live instances, whose constructors ran.")]
        static bool TryCopy(object value, Map map, int depth, out object copy)
        {
            copy = value; if (value == null) return true; var type = value.GetType();
            if (value is Object o) { copy = map.GetAny(o); return true; }
            if (type.IsValueType || value is string) return true;
            if (type.IsArray) { var a = (Array)((Array)value).Clone(); if (!type.GetElementType().IsPrimitive) for (int i = 0; i < a.Length; i++) if (TryCopy(a.GetValue(i), map, depth + 1, out var e)) a.SetValue(e, i); copy = a; return true; }
            if (value is IList list && type.IsGenericType) { var fresh = (IList)Activator.CreateInstance(type); foreach (var item in list) fresh.Add(TryCopy(item, map, depth + 1, out var e) ? e : item); copy = fresh; return true; }
            if (depth < 7 && type.IsDefined(typeof(SerializableAttribute), false) && !typeof(Delegate).IsAssignableFrom(type)) { copy = Activator.CreateInstance(type); CopySerializedFields(value, copy, map); return true; }
            return false;
        }
    }
}
