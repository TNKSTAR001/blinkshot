using PrairieStatic.Game.App;
using PrairieStatic.Game.Platform;

namespace PrairieStatic.Game.Urp
{
    /// <summary>Android lines frames up with the display by itself (Optimized Frame Pacing), so this passes the wish on and adds the CPU time Unity measures.</summary>
    public sealed class UnityFramePacer : IFramePacer
    {
        int _target;
        public void SetTarget(int framesPerSecond) { if (framesPerSecond == _target) return; _target = framesPerSecond; PlatformServices.Info?.SetFrameRate(framesPerSecond); }
        public float CpuMilliseconds => FrameTimes.CpuMilliseconds;
    }
}
