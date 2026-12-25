using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PrairieStatic.Runner;

namespace UnityEngine
{
    [Flags]
    public enum HideFlags { None = 0, HideInHierarchy = 1, HideInInspector = 2, DontSaveInEditor = 4, NotEditable = 8, DontSaveInBuild = 16, DontUnloadUnusedAsset = 32, DontSave = 52, HideAndDontSave = 61 }

    public class MissingReferenceException : SystemException
    {
        public MissingReferenceException() : base("The object you are trying to access has been destroyed.") { }
        public MissingReferenceException(string message) : base(message) { }
    }
    public class MissingComponentException : SystemException { public MissingComponentException(string message) : base(message) { } }
    public class UnityException : SystemException { public UnityException(string message) : base(message) { } }

    /// <summary>
    /// Base of everything the engine owns. After Destroy the managed object lives on but compares equal to null, which is why comparisons go
    /// through the operators and not through the ?. or ?? syntax.
    /// </summary>
    public class Object
    {
        static int lastId;
        readonly int id;
        string ownName = "";
        internal bool destroyed;

        public Object() { id = Interlocked.Increment(ref lastId); }

        public string name { get => NameValue; set => NameValue = value ?? ""; }
        internal virtual string NameValue { get => ownName; set => ownName = value; }
        public HideFlags hideFlags { get; set; }
        public int GetInstanceID() => id;
        public override int GetHashCode() => id;
        public override bool Equals(object other)
        {
            var o = other as Object; if (ReferenceEquals(o, null) && other != null) return false;
            return Same(this, o);
        }
        public override string ToString() => (destroyed ? "null" : name) + " (" + GetType().FullName + ")";

        internal static bool IsNull(Object o) => ReferenceEquals(o, null) || o.destroyed;
        static bool Same(Object a, Object b) { bool an = IsNull(a), bn = IsNull(b); return an || bn ? an && bn : ReferenceEquals(a, b); }
        public static implicit operator bool(Object exists) => !IsNull(exists);
        public static bool operator ==(Object x, Object y) => Same(x, y);
        public static bool operator !=(Object x, Object y) => !Same(x, y);

        internal void ThrowIfDestroyed()
        {
            if (destroyed) throw new MissingReferenceException("The object of type '" + GetType().FullName + "' has been destroyed but you are still trying to access it.");
        }

        /// <summary>Removes the object after this frame's updates and before rendering.</summary>
        public static void Destroy(Object obj) => Destroy(obj, 0f);
        public static void Destroy(Object obj, float t) { if (!IsNull(obj)) PlayerLoop.QueueDestroy(obj, t); }
        public static void DestroyImmediate(Object obj) => DestroyImmediate(obj, false);
        public static void DestroyImmediate(Object obj, bool allowDestroyingAssets) { if (!IsNull(obj)) obj.DestroyNow(); }
        /// <summary>Everything lives in one scene here, so there is nothing to protect it from.</summary>
        public static void DontDestroyOnLoad(Object target) { }

        /// <summary>Runs the type's own teardown, then marks the object dead. Overridden by GameObject and Component to run messages first.</summary>
        internal virtual void DestroyNow() { if (destroyed) return; ReleaseResources(); destroyed = true; }
        /// <summary>Frees CPU copies and tells the backend to drop GPU objects.</summary>
        internal virtual void ReleaseResources() { }
        /// <summary>Copy for Instantiate. Assets override this; scene objects are handled by <see cref="Cloner"/>.</summary>
        internal virtual Object CloneAsset() => throw new NotSupportedException("The runner cannot Instantiate a " + GetType().Name);

        public static Object Instantiate(Object original) => Cloner.Clone(original, null, false, null, null);
        public static Object Instantiate(Object original, Transform parent) => Cloner.Clone(original, parent, false, null, null);
        public static Object Instantiate(Object original, Transform parent, bool instantiateInWorldSpace) => Cloner.Clone(original, parent, instantiateInWorldSpace, null, null);
        public static Object Instantiate(Object original, Vector3 position, Quaternion rotation) => Cloner.Clone(original, null, false, position, rotation);
        public static Object Instantiate(Object original, Vector3 position, Quaternion rotation, Transform parent) => Cloner.Clone(original, parent, false, position, rotation);
        public static T Instantiate<T>(T original) where T : Object => (T)Cloner.Clone(original, null, false, null, null);
        public static T Instantiate<T>(T original, Transform parent) where T : Object => (T)Cloner.Clone(original, parent, false, null, null);
        public static T Instantiate<T>(T original, Transform parent, bool worldPositionStays) where T : Object => (T)Cloner.Clone(original, parent, worldPositionStays, null, null);
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object => (T)Cloner.Clone(original, null, false, position, rotation);
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation, Transform parent) where T : Object => (T)Cloner.Clone(original, parent, false, position, rotation);
    }

    /// <summary>What the trimmer must keep on component types: the constructor, lifecycle methods at any visibility, and fields for Instantiate.</summary>
    internal static class Keep
    {
        public const DynamicallyAccessedMemberTypes Component = DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.NonPublicConstructors
            | DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.NonPublicMethods | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields;
    }
}
