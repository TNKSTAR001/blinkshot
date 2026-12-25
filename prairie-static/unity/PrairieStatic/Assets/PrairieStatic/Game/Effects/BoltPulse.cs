using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// Turns the true course of a lightning flash into light that is safe on a full screen. Return strokes follow one another every 40 to 80 ms, far more
    /// than three a second. The first stroke is let through; while the next would come too soon the light holds and sinks slowly instead of going dark and flaring again,
    /// so the eye still reads one long, uneven flash. The thin channel itself may flicker: it covers next to nothing.
    /// </summary>
    public sealed class BoltPulse
    {
        /// <summary>Seconds that must pass between two rises of the light on the whole scene.</summary>
        public const float Gap = 0.36f;
        double _rise = double.NegativeInfinity, _last = double.NegativeInfinity; float _level, _peak; bool _rising;
        /// <summary>Light after limiting, same units as what is fed in.</summary>
        public float Level => _level;
        public void Clear() { _rise = _last = double.NegativeInfinity; _level = _peak = 0f; _rising = false; }

        /// <summary>raw is the unlimited sum of all flashes now. active is true while any flash may still have strokes to come. clock must be time the player sees, not simulated time.</summary>
        public float Next(float raw, bool active, double clock, float dt)
        {
            if (clock < _last) Clear(); _last = clock; float sink = _level * Mathf.Exp(-dt / (active ? 0.42f : 0.10f));
            if (raw > _level * 1.02f + 1e-5f)
            {
                if (clock - _rise >= Gap) { _rise = clock; _rising = true; _peak = 0f; }
                // A rise may take a few frames; after that this flash of light is counted and done.
                if (_rising) { if (clock - _rise > 0.05) _rising = false; else { _level = Mathf.Max(raw, sink); _peak = Mathf.Max(_peak, _level); return _level; } }
            }
            else _rising = false;
            // In between the light follows the flash down, but never faster than sink, and a later stroke at most keeps it where it is.
            _level = Mathf.Max(raw < _level ? Mathf.Max(raw, sink) : _level, 0f); if (_level < 1e-4f) _level = 0f; return _level;
        }
    }
}
