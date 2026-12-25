using PrairieStatic.Game.App;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// The one object in the scene. Makes sure the host services and an event system exist, then starts GameApp, which creates everything else.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        /// <summary>A thumb on glass wanders about this far while it means to press.</summary>
        const float TapSlopInches = 0.08f;

        void Awake()
        {
            UnityPlatform.Install(); EnsureEventSystem();
            AppSetup setup = AppSetup.Next ??= new AppSetup(); setup.Pacer ??= new UnityFramePacer(); setup.Launch ??= LaunchReader.Read();
            if (GameApp.Current == null) gameObject.AddComponent<GameApp>();
        }

        void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("Event System"); go.transform.SetParent(transform, false);
            EventSystem events = go.AddComponent<EventSystem>(); go.AddComponent<InputSystemUIInputModule>(); // assigns its own default actions
            if (Screen.dpi > 0f) events.pixelDragThreshold = Mathf.Max(events.pixelDragThreshold, Mathf.RoundToInt(Screen.dpi * TapSlopInches));
        }
    }
}
