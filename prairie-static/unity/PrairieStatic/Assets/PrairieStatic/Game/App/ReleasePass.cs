using System;
using PrairieStatic.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Not a picture: the last moment of a frame at which anybody on the main thread may look at the world. Both hosts call Prepare on the main thread once the canvases are rebuilt and the
    /// other passes have prepared, which is when the simulation thread may take over. It asks to be skipped every time.
    /// </summary>
    sealed class ReleasePass : IFramePass
    {
        readonly Action<Camera> _then; public ReleasePass(Action<Camera> then) { _then = then; }
        public string Name => "Hand over"; public FramePassEvent Event => FramePassEvent.AfterTransparent; public int Order => int.MaxValue;
        public bool Prepare(Camera camera, int width, int height) { _then(camera); return false; }
        public void Render(CommandBuffer cmd, Camera camera, in FrameTargets targets) { }
    }

    /// <summary>First thing to run in a frame: waits for the simulation thread before the event system or any other script can look at the world.</summary>
    [DefaultExecutionOrder(-31000)]
    sealed class FrameGate : MonoBehaviour { void Update() => GameApp.BeginFrame(); }
}
