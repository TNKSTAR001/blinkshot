using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using UnityEngine;

namespace PrairieStatic.Runner
{
    /// <summary>What the engine needs to know about a component type, looked up once. Uses reflection only on types reached through AddComponent, whose members are annotated for the trimmer.</summary>
    internal sealed class ComponentInfo
    {
        static readonly Dictionary<Type, ComponentInfo> Cache = new Dictionary<Type, ComponentInfo>();
        static readonly string[] Names = { "Awake", "OnEnable", "Start", "FixedUpdate", "Update", "LateUpdate", "OnDisable", "OnDestroy", "OnApplicationPause", "OnApplicationFocus", "OnApplicationQuit" };

        public readonly MethodInfo[] Methods = new MethodInfo[(int)Message.Count];
        public readonly List<Type> Required = new List<Type>();
        public readonly Type SingleInstance;
        public readonly int Order;
        [DynamicallyAccessedMembers(Keep.Component)] readonly Type type;

        ComponentInfo([DynamicallyAccessedMembers(Keep.Component)] Type type)
        {
            this.type = type;
            foreach (RequireComponent r in type.GetCustomAttributes(typeof(RequireComponent), true))
            {
                if (r.m_Type0 != null) Required.Add(r.m_Type0); if (r.m_Type1 != null) Required.Add(r.m_Type1); if (r.m_Type2 != null) Required.Add(r.m_Type2);
            }
            for (var t = type; t != null && t != typeof(Component); t = t.BaseType) if (t.IsDefined(typeof(DisallowMultipleComponent), false)) SingleInstance = t;
            if (type.GetCustomAttribute(typeof(DefaultExecutionOrder), true) is DefaultExecutionOrder o) Order = o.order;
            if (typeof(MonoBehaviour).IsAssignableFrom(type)) for (int i = 0; i < Names.Length; i++) Methods[i] = FindMessage(type, Names[i]);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "Base types of a kept component keep the methods that the walk needs through the same annotation on AddComponent.")]
        [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "See above.")]
        [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "See above.")]
        static MethodInfo FindMessage(Type type, string name)
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                foreach (var m in t.GetMethods(Flags))
                {
                    if (m.Name != name || m.IsGenericMethod) continue; int n = m.GetParameters().Length; bool takesFlag = name == "OnApplicationPause" || name == "OnApplicationFocus";
                    if (n != 0 && !(takesFlag && n == 1 && m.GetParameters()[0].ParameterType == typeof(bool))) continue;
                    if (m.ReturnType != typeof(void)) { Debug.LogError(t.Name + "." + name + " must return void: coroutines are not part of the supported API."); continue; }
                    return m;
                }
            return null;
        }

        /// <summary>A delegate to the message on one instance, or null when the type does not define it.</summary>
        public Action Bind(Message message, MonoBehaviour target) { var m = Methods[(int)message]; return m == null ? null : (Action)Delegate.CreateDelegate(typeof(Action), target, m); }

        public Component Create()
        {
            try { return (Component)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DoNotWrapExceptions, null, null, null); }
            catch (MissingMethodException) { throw new MissingMethodException(type.FullName + " needs a parameterless constructor to be added as a component."); }
        }

        /// <summary>For a live component, whose type AddComponent has already looked up.</summary>
        [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "AddComponent kept the members of every live component's type.")]
        public static ComponentInfo Of(Component c) => Get(c.GetType());
        public static ComponentInfo Get([DynamicallyAccessedMembers(Keep.Component)] Type type)
        {
            if (Cache.TryGetValue(type, out var info)) return info;
            info = new ComponentInfo(type); Cache[type] = info; return info;
        }
    }
}
