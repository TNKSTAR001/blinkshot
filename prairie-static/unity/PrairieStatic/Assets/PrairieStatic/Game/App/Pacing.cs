using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>The rhythm of frames. A host that can line up with the display or read its own CPU time supplies one through AppSetup; PlainPacer does for everything else.</summary>
    public interface IFramePacer
    {
        /// <summary>Asks for 30, 60 or 120 frames per second.</summary>
        void SetTarget(int framesPerSecond);
        /// <summary>Main-thread milliseconds of the last frame without the wait for the display, -1 when unknown.</summary>
        float CpuMilliseconds { get; }
    }

    /// <summary>Neutral default: passes the wish on to the platform and measures nothing.</summary>
    public sealed class PlainPacer : IFramePacer
    {
        int _now; public float CpuMilliseconds => -1f;
        public void SetTarget(int framesPerSecond) { if (framesPerSecond == _now) return; _now = framesPerSecond; PlatformServices.Info?.SetFrameRate(framesPerSecond); }
    }

    /// <summary>
    /// Holds the frame time by moving the 3D resolution between the quality level's floor and its normal size, and gives way to heat early: a phone that is allowed to get hot loses far more later. Resolution
    /// drops within a third of a second and comes back slowly; a size that has just proved too much is not tried again for a while, so the picture does not breathe.
    /// </summary>
    public sealed class ResolutionGovernor
    {
        const float Step = 0.05f;
        float _load = 0.8f, _over, _under, _wait, _patience = 3f, _tried, _hot, _heatHold; int _target = 60;

        /// <summary>Frames per second to aim for now: the player's choice, or less when the phone runs hot.</summary>
        public int Fps { get; private set; } = 60;
        public float Heat => _hot;
        /// <summary>GPU time against its budget, 1 = exactly full. Smoothed.</summary>
        public float Load => _load;

        public void Begin(int targetFps) { _target = Fps = targetFps; _load = 0.8f; _over = _under = _wait = _tried = 0f; _patience = 3f; }

        /// <summary>Once per frame. frameSeconds is measured, gpuMs and cpuMs may be -1. Returns the size to use.</summary>
        public float Update(Quality q, float scale, float frameSeconds, float gpuMs, float cpuMs, float thermal01, bool allowed)
        {
            float dt = Mathf.Min(frameSeconds, 0.1f); if (thermal01 >= 0f) _hot += (thermal01 - _hot) * Mathf.Min(1f, dt / 4f); Rate(dt);
            if (!allowed) return q.RenderScale;
            float budget = 1000f / Fps, cap = Snap(Mathf.Lerp(q.RenderScale, q.MinRenderScale, Mathf.SmoothStep(0f, 1f, (_hot - 0.5f) / 0.4f)));
            // Without GPU times the only sign is a frame that came late, and only when our own thread is not to blame. A frame on time says nothing about how much room is left.
            bool known = gpuMs > 0f; float ms = frameSeconds * 1000f, now = known ? gpuMs / (budget * 0.88f) : ms > budget * 1.2f && !(cpuMs > budget * 0.9f) ? 1.25f : 0.9f;
            if (ms > budget * 6f) return Mathf.Clamp(scale, q.MinRenderScale, cap);   // a stall, not a load
            _load += (now - _load) * Mathf.Min(1f, dt / 0.12f); _wait -= dt; _tried += dt;
            _over = _load > 1f ? _over + dt : 0f; _under = _load < (known ? 0.8f : 0.95f) ? _under + dt : 0f;
            if (scale > cap) return Mathf.Max(cap, scale - (_wait > 0f ? 0f : Settle(0.5f, Step)));
            if (_over > 0.2f && _wait <= 0f && scale > q.MinRenderScale)
            {
                // Going straight back up after a failed try: be more patient before the next one.
                if (_tried < 4f) _patience = Mathf.Min(60f, _patience * 2f); return Snap(Mathf.Max(q.MinRenderScale, scale - Settle(0.35f, _load > 1.25f ? 2f * Step : Step)));
            }
            if (_under > _patience && _wait <= 0f && scale < cap - 0.01f) { _tried = 0f; if (known) _patience = Mathf.Max(3f, _patience * 0.8f); return Snap(Mathf.Min(cap, scale + Settle(1f, Step))); }
            return scale;
        }
        float Settle(float wait, float by) { _wait = wait; _over = _under = 0f; return by; }

        /// <summary>120 gives way to 60 while the phone is only warm; 30 is for a phone about to throttle by itself. Steps are held for half a minute so the rhythm does not hunt.</summary>
        void Rate(float dt)
        {
            _heatHold -= dt; int want = _target; if (_hot > 0.95f) want = 30; else if (_hot > 0.65f) want = Mathf.Min(want, 60); else if (_hot > 0.55f || (_hot > 0.85f && Fps == 30)) want = Mathf.Min(want, Fps);
            if (want < Fps || (want > Fps && _heatHold <= 0f)) { if (want < Fps) _heatHold = 30f; Fps = want; }
        }
        static float Snap(float v) => Mathf.Round(v / Step) * Step;
    }
}
