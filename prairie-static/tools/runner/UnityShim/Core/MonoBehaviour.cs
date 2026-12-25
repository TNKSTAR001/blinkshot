using System;
using System.Threading;
using PrairieStatic.Runner;

namespace UnityEngine
{
    /// <summary>
    /// Scripts. Messages are found by name at any visibility, most derived first: Awake, OnEnable, Start, FixedUpdate, Update, LateUpdate,
    /// OnDisable, OnDestroy, OnApplicationPause(bool), OnApplicationFocus(bool), OnApplicationQuit. Coroutines are not available.
    /// </summary>
    public class MonoBehaviour : Behaviour
    {
        internal bool awoken, started;
        internal PlayerLoop.Entry loopEntry;
        CancellationTokenSource cancelOnDestroy;

        public bool didAwake => awoken;
        public bool didStart => started;
        public bool useGUILayout { get; set; } = true;
        public CancellationToken destroyCancellationToken { get { cancelOnDestroy ??= new CancellationTokenSource(); return cancelOnDestroy.Token; } }
        public static void print(object message) => Debug.Log(message);

        internal override void OnObjectActivated() { if (awoken) return; awoken = true; PlayerLoop.Send(this, Message.Awake); }
        internal override void OnLive() { PlayerLoop.Register(this); PlayerLoop.Send(this, Message.OnEnable); }
        internal override void OnNotLive() { PlayerLoop.Unregister(this); PlayerLoop.Send(this, Message.OnDisable); }
        internal override void OnFinalMessage()
        {
            // An object that was never active has not seen Awake and gets no OnDestroy either.
            if (awoken) PlayerLoop.Send(this, Message.OnDestroy);
            if (cancelOnDestroy != null) { cancelOnDestroy.Cancel(); cancelOnDestroy.Dispose(); }
        }
        internal override void CopyTo(Component target, Cloner.Map map) => Cloner.CopySerializedFields(this, target, map);
    }

    /// <summary>Data objects created with CreateInstance. There is no asset database behind them here.</summary>
    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }
}
