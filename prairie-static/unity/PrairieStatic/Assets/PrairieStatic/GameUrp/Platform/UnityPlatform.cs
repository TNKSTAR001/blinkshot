using PrairieStatic.Game.Platform;
using PrairieStatic.Game.Rendering;
using UnityEngine;

namespace PrairieStatic.Game.Urp
{
    /// <summary>Connects the game to Unity: input, vibration, device facts and picture settings. In place before the first scene loads.</summary>
    public static class UnityPlatform
    {
        static UnityInput _input; static UnityHaptics _haptics; static UnityRenderControl _render;

        /// <summary>Play mode may start without a domain reload, so everything static is cleared by hand.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { Remove(); FramePasses.Clear(); PsFramePass.ForgetFailures(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Install()
        {
            if (_input != null) return;
            PlatformServices.Input = _input = new UnityInput(); PlatformServices.Haptics = _haptics = new UnityHaptics(); PlatformServices.Render = _render = new UnityRenderControl(); PlatformServices.Info = new UnityInfo();
            Application.quitting += Remove;
        }

        static void Remove()
        {
            Application.quitting -= Remove; if (_input == null) return;
            _input.Dispose(); _haptics.Stop(); _render.Restore(); _input = null; _haptics = null; _render = null;
            PlatformServices.Input = null; PlatformServices.Haptics = null; PlatformServices.Info = null; PlatformServices.Render = new FixedRenderControl();
        }
    }
}
