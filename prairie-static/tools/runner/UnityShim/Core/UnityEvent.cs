using System;
using System.Collections.Generic;
using PrairieStatic.Runner;

namespace UnityEngine.Events
{
    public delegate void UnityAction();
    public delegate void UnityAction<T0>(T0 arg0);
    public delegate void UnityAction<T0, T1>(T0 arg0, T1 arg1);

    /// <summary>Listener list. A listener that throws is reported and the rest still run, as in Unity.</summary>
    public abstract class UnityEventBase
    {
        private protected readonly List<Delegate> calls = new List<Delegate>();
        public void RemoveAllListeners() => calls.Clear();
        public int GetPersistentEventCount() => 0;
        private protected static void Report(Exception e) { PlayerLoop.ScriptErrors++; Debug.LogException(e); }
    }
    public class UnityEvent : UnityEventBase
    {
        public void AddListener(UnityAction call) => calls.Add(call);
        public void RemoveListener(UnityAction call) => calls.Remove(call);
        public void Invoke() { foreach (var c in calls.ToArray()) { try { ((UnityAction)c)(); } catch (Exception e) when (!PlayerLoop.ThrowOnScriptError) { Report(e); } } }
    }
    public class UnityEvent<T0> : UnityEventBase
    {
        public void AddListener(UnityAction<T0> call) => calls.Add(call);
        public void RemoveListener(UnityAction<T0> call) => calls.Remove(call);
        public void Invoke(T0 arg0) { foreach (var c in calls.ToArray()) { try { ((UnityAction<T0>)c)(arg0); } catch (Exception e) when (!PlayerLoop.ThrowOnScriptError) { Report(e); } } }
    }
    public class UnityEvent<T0, T1> : UnityEventBase
    {
        public void AddListener(UnityAction<T0, T1> call) => calls.Add(call);
        public void RemoveListener(UnityAction<T0, T1> call) => calls.Remove(call);
        public void Invoke(T0 arg0, T1 arg1) { foreach (var c in calls.ToArray()) { try { ((UnityAction<T0, T1>)c)(arg0, arg1); } catch (Exception e) when (!PlayerLoop.ThrowOnScriptError) { Report(e); } } }
    }
}
