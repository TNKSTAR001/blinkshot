using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PrairieStatic.Runner
{
    internal enum Message { Awake, OnEnable, Start, FixedUpdate, Update, LateUpdate, OnDisable, OnDestroy, OnApplicationPause, OnApplicationFocus, OnApplicationQuit, Count }

    /// <summary>
    /// The frame, in Unity's order: Start for new scripts, FixedUpdate, Update, LateUpdate, delayed destruction, rendering. Scripts added during a phase join
    /// at the next one, so something created in Update gets Start and LateUpdate in the same frame and its first Update in the next.
    /// The host calls <see cref="Update"/> and then <see cref="Render"/> once per frame.
    /// </summary>
    public static class PlayerLoop
    {
        internal sealed class Entry
        {
            public MonoBehaviour Target; public Action Fixed, Update, Late; public int Order; public long Sequence; public bool Alive;
        }

        static readonly List<Entry> Active = new List<Entry>(256), Added = new List<Entry>(64), Starting = new List<Entry>(64);
        static long sequence; static bool dirty;
        struct Doomed { public Object Target; public double At; }
        static readonly List<Doomed> Queue = new List<Doomed>(64);
        static float fixedDebt;

        /// <summary>Hooks for the parts that live in other assemblies: input polling, canvas layout, audio.</summary>
        public static event Action BeforeUpdate, AfterLateUpdate, BeforeRender, AfterRender;
        /// <summary>Exceptions caught in scripts since start. Automated runs fail when this is not zero.</summary>
        public static int ScriptErrors { get; internal set; }
        /// <summary>When true an exception in a script stops the host instead of being logged and skipped.</summary>
        public static bool ThrowOnScriptError { get; set; }
        public static bool QuitRequested { get; internal set; }

        /// <summary>Advances time by one frame and runs scripts.</summary>
        public static void Update(float unscaledDeltaTime)
        {
            Time.Advance(unscaledDeltaTime); Invoke(BeforeUpdate);
            Merge(); RunStarts();
            fixedDebt += Time.deltaTime;
            while (fixedDebt >= Time.fixedDeltaTime) { fixedDebt -= Time.fixedDeltaTime; Time.StepFixed(true); RunPhase(Message.FixedUpdate); Time.StepFixed(false); }
            Merge(); RunStarts(); RunPhase(Message.Update);
            Merge(); RunStarts(); RunPhase(Message.LateUpdate);
            Invoke(AfterLateUpdate);
            FlushDestroyed();
        }
        /// <summary>Draws every enabled camera and the overlay.</summary>
        public static void Render()
        {
            Invoke(BeforeRender); Application.RaiseBeforeRender(); GraphicsBackend.Current?.RenderFrame(); Invoke(AfterRender); UnityEngine.Graphics.ClearQueuedDraws(); Time.CountRendered();
        }
        static void Invoke(Action a) { if (a == null) return; foreach (Action one in a.GetInvocationList()) { try { one(); } catch (Exception e) when (!ThrowOnScriptError) { Fail(e, null); } } }

        public static void Pause(bool paused) { Merge(); foreach (var e in Active.ToArray()) if (e.Alive) Send(e.Target, Message.OnApplicationPause, paused); }
        public static void Focus(bool focused) { Application.SetFocus(focused); Merge(); foreach (var e in Active.ToArray()) if (e.Alive) Send(e.Target, Message.OnApplicationFocus, focused); }
        public static void Quit() { Merge(); foreach (var e in Active.ToArray()) if (e.Alive) Send(e.Target, Message.OnApplicationQuit); Application.RaiseQuitting(); }

        internal static void Register(MonoBehaviour b)
        {
            var info = ComponentInfo.Of(b); var e = b.loopEntry;
            if (e == null)
            {
                e = b.loopEntry = new Entry { Target = b, Order = info.Order };
                e.Fixed = info.Bind(Message.FixedUpdate, b); e.Update = info.Bind(Message.Update, b); e.Late = info.Bind(Message.LateUpdate, b);
            }
            // Re-enabled within the same phase: the old position is still in the list and can simply be revived.
            if (e.Alive) return; e.Alive = true; if (Active.Contains(e) || Added.Contains(e)) return;
            e.Sequence = ++sequence; Added.Add(e);
        }
        internal static void Unregister(MonoBehaviour b) { if (b.loopEntry != null) { b.loopEntry.Alive = false; dirty = true; } }

        static void Merge()
        {
            if (dirty) { Active.RemoveAll(e => !e.Alive); Added.RemoveAll(e => !e.Alive); dirty = false; }
            if (Added.Count == 0) return;
            foreach (var e in Added) { Active.Add(e); if (!e.Target.started) Starting.Add(e); }
            Added.Clear(); Active.Sort(ByOrder); Starting.Sort(ByOrder);
        }
        static readonly Comparison<Entry> ByOrder = (a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Sequence.CompareTo(b.Sequence);

        static void RunStarts()
        {
            // Start may create more scripts, whose Start then also runs before the coming phase.
            for (int guard = 0; Starting.Count > 0 && guard < 64; guard++)
            {
                var batch = Starting.ToArray(); Starting.Clear();
                foreach (var e in batch) if (e.Alive && !e.Target.started) { e.Target.started = true; Send(e.Target, Message.Start); }
                Merge();
            }
        }
        static void RunPhase(Message phase)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                var e = Active[i]; if (!e.Alive) continue; if (!e.Target.started) { e.Target.started = true; Send(e.Target, Message.Start); if (!e.Alive) continue; }
                Action call = phase == Message.Update ? e.Update : phase == Message.LateUpdate ? e.Late : e.Fixed; if (call == null) continue;
                try { call(); } catch (Exception x) when (!ThrowOnScriptError) { Fail(x, e.Target); }
            }
        }

        internal static void Send(MonoBehaviour b, Message message, object argument = null)
        {
            var method = ComponentInfo.Of(b).Methods[(int)message]; if (method == null) return;
            try { method.Invoke(b, BindingFlags.DoNotWrapExceptions, null, argument != null && method.GetParameters().Length == 1 ? new[] { argument } : null, null); }
            catch (Exception x) when (!ThrowOnScriptError) { Fail(x, b); }
        }
        static void Fail(Exception x, Object context) { ScriptErrors++; Debug.LogException(x, context); }

        internal static void QueueDestroy(Object target, float delay) => Queue.Add(new Doomed { Target = target, At = delay > 0f ? Time.timeAsDouble + delay : double.NegativeInfinity });
        /// <summary>Destroys what is due. Destroying may queue more, which is handled in the same pass.</summary>
        internal static void FlushDestroyed()
        {
            for (int i = 0; i < Queue.Count;)
            {
                var d = Queue[i]; if (d.At > Time.timeAsDouble) { i++; continue; }
                Queue.RemoveAt(i); if (!Object.IsNull(d.Target)) { try { d.Target.DestroyNow(); } catch (Exception x) when (!ThrowOnScriptError) { Fail(x, d.Target); } }
            }
        }

        /// <summary>Forgets every script and pending job. For tests, which share the static world.</summary>
        internal static void Reset()
        {
            foreach (var e in Active) e.Alive = false; Active.Clear(); Added.Clear(); Starting.Clear(); Queue.Clear(); fixedDebt = 0f; dirty = false; ScriptErrors = 0; QuitRequested = false;
            BeforeUpdate = AfterLateUpdate = BeforeRender = AfterRender = null; Time.Reset();
        }
    }
}
