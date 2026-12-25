using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Turns measured frame times into even steps. The display shows frames at fixed intervals, but the time between two updates wobbles by a millisecond or two, and moving the world by the raw number makes
    /// fence posts shiver at speed. Frames that arrive about when expected all get the same step; what that leaves over is paid back a little at a time, so the world never drifts from the clock.
    /// Because a punctual frame's step is known beforehand, the simulation thread can run exactly the ticks the next frame will ask for.
    /// </summary>
    public sealed class FrameClock
    {
        float _period, _owed; int _off; float _offSum;

        /// <summary>False passes measured times straight through: automated runs feed exact steps and want them back.</summary>
        public bool Smooth = true;
        /// <summary>The step the next frame gets if it is on time.</summary>
        public float Next => _period + Mathf.Clamp(_owed * 0.1f, -0.08f * _period, 0.08f * _period);

        public void Expect(int framesPerSecond) { _period = 1f / Mathf.Clamp(framesPerSecond, 10, 240); _owed = 0f; _off = 0; _offSum = 0f; }

        public float Step(float raw)
        {
            raw = Mathf.Clamp(raw, 0f, 0.25f); if (!Smooth || _period <= 0f) { _period = raw; _owed = 0f; return raw; }
            float next = Next;
            if (Mathf.Abs(raw - _period) < 0.35f * _period) { _owed += raw - next; _period += (raw - _period) * 0.02f; _off = 0; _offSum = 0f; return next; }
            // Late or early by a good part of a frame: take it at once. After a handful in a row the rhythm itself has changed.
            _offSum += raw; if (++_off >= 5) { _period = Mathf.Max(0.002f, _offSum / _off); _off = 0; _offSum = 0f; }
            float step = Mathf.Max(0f, raw + _owed); _owed = 0f; return step;
        }
    }
}
