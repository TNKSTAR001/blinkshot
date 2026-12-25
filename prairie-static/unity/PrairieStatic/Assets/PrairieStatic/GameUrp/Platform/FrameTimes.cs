using UnityEngine;

namespace PrairieStatic.Game.Urp
{
    /// <summary>What the last measured frame cost. Needs "Frame Timing Stats" in the player settings; a device that cannot measure reports -1.</summary>
    static class FrameTimes
    {
        static readonly FrameTiming[] Latest = new FrameTiming[1];
        static int _frame = -1; static bool _known;

        static bool Read()
        {
            if (_frame == Time.frameCount) return _known;
            _frame = Time.frameCount; FrameTimingManager.CaptureFrameTimings(); _known = FrameTimingManager.GetLatestTimings(1, Latest) > 0; return _known;
        }

        public static float GpuMilliseconds => Read() && Latest[0].gpuFrameTime > 0.0 ? (float)Latest[0].gpuFrameTime : -1f;
        /// <summary>Main thread only, without the time it stood waiting for the display.</summary>
        public static float CpuMilliseconds => Read() && Latest[0].cpuMainThreadFrameTime > 0.0 ? (float)System.Math.Max(0.0, Latest[0].cpuMainThreadFrameTime - Latest[0].cpuMainThreadPresentWaitTime) : -1f;
    }
}
