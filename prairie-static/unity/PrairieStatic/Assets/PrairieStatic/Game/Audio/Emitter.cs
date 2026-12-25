using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>Which walls and which rules apply to a sound.</summary>
    internal enum Hearing : byte
    {
        /// <summary>Out in the open: cab and building walls stand between it and the ears. With a place it also loses to distance, air, ground and wind.</summary>
        World,
        /// <summary>In the cab or the room with the listener, or recorded as heard from there.</summary>
        Close,
        /// <summary>Speech over the radio: laid over the world, which makes a little room for it.</summary>
        Speech,
        /// <summary>Buttons and pages. Goes on while the world stands still.</summary>
        Interface
    }

    /// <summary>One sounding thing. It exists whether or not one of the 48 voices is spent on it.</summary>
    internal sealed class Emitter
    {
        public SoundDef Sound; public SoundGroup Group; public Hearing Hearing; public bool Live, Shot, Placed, Leaving; public int Generation;
        /// <summary>dB(A) at Radius, set by whoever owns the emitter; Db.Silent turns it off without losing it.</summary>
        public float Level = Db.Silent, Radius, Pitch = 1f, Lowpass = 22000f;
        /// <summary>0 a point, 1 all around. A tornado next door is wide; a snapping twig is not.</summary>
        public float Width;
        public Vector3 Position; /** Metres above the ground, for wind shadow and the ground reflection. */ public float Height;
        /// <summary>Distance, air and ground are already in Level and in the recording, as for thunder made for four kilometres: only walls still apply.</summary>
        public bool Baked;
        /// <summary>Extra dB decided by the mix rather than by the thing itself.</summary>
        public float Trim;
        /// <summary>Seconds this voice trails its original: an echo.</summary>
        public float Late;

        public float Age, Fade = 1f, FadeRate, PlayFrom;
        /// <summary>Level at the ear dB(A) and low-pass corner after the way here; where it goes in the head's frame; its loudness in the mix, LUFS.</summary>
        public float Heard, Cutoff, Blend, Out; public Vector3 Side; public float LastDistance;
        /// <summary>Volume asked of the engine, and which voice carries it (-1 none).</summary>
        public float Volume; public int Voice = -1;

        public float Length => Sound.Seconds / Mathf.Max(0.05f, Pitch);
        /// <summary>How far a one-shot has died away by itself, dB: its peak comes early and the rest is tail.</summary>
        public float Decay => Shot ? -28f * Mathf.Clamp01((Age - 0.25f - Sound.Onset) / Mathf.Max(0.2f, Length)) : 0f;

        public void Set(float level, float pitch = 1f, float lowpass = 22000f) { Level = level; Pitch = pitch; Lowpass = lowpass; }
        public void Set(float level, in Vector3 position, float height, float pitch = 1f, float lowpass = 22000f) { Level = level; Placed = true; Position = position; Height = height; Pitch = pitch; Lowpass = lowpass; }
        public void Silence() => Level = Db.Silent;
        /// <summary>Fades out and gives itself back.</summary>
        public void Leave(float seconds) { Leaving = true; FadeRate = 1f / Mathf.Max(0.02f, seconds); }
    }
}
