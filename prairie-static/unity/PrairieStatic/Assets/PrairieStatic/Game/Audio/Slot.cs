using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>One voice serving the nearest of many places. When another place takes over, the sound fades out here before it comes up there.</summary>
    internal struct Slot
    {
        int _id; float _fade; bool _set;
        /// <summary>The place to play now, -1 for none.</summary>
        public int Id => _set ? _id : -1;
        /// <summary>dB to add while changing over.</summary>
        public float Db => _fade >= 0.999f ? 0f : Audio.Db.FromAmplitude(_fade);
        public bool Follow(int wanted, float dt, float seconds = 0.6f)
        {
            if (!_set) { _id = wanted; _fade = 1f; _set = true; } // a chase that is just being picked up starts in full sound
            if (_id != wanted) { _fade -= dt / seconds; if (_fade <= 0f || _id < 0) { _id = wanted; _fade = 0f; } } else if (_fade < 1f) _fade = Mathf.Min(1f, _fade + dt / seconds);
            return _id >= 0;
        }
    }
}
