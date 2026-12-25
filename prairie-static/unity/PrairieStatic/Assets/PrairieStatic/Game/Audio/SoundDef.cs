using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// One clip together with what was measured and intended when it was made. Levels are dB(A) of the real thing at Radius metres, or at the
    /// listener for a bed (Radius 0): the mix works with real levels and decides itself what a phone can play.
    /// </summary>
    internal sealed class SoundDef
    {
        public string Name, Caption; public SoundGroup Group; public bool Loop, Stereo; public int Priority;
        public float Seconds, Radius, Spl;
        /// <summary>Loudness (LUFS) and true peak (dBFS) of the file.</summary>
        public float Lufs, PeakDb;
        /// <summary>Linear peak, and a cautious RMS: deep sounds count little in LUFS and fill the headroom all the same.</summary>
        public float Peak, Rms;
        /// <summary>The number this variant stands for: wind m/s, rain mm/h, rpm, km/h, joules, stone mm, metres of distance. 0 when it has none.</summary>
        public float Tag;
        /// <summary>Seconds into the file at which the sound proper begins.</summary>
        public float Onset;
        /// <summary>Bytes it takes while decoded, 0 when the engine streams it or keeps it compressed.</summary>
        public int DecodedBytes;
        public AudioClip Clip; public bool Asked, Unloaded; public float LastUsed;
    }
}
