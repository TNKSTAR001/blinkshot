using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>Matches the volume sliders in settings.</summary>
    public enum SoundGroup : byte { Weather, Vehicle, Effects, Radio, Interface }

    /// <summary>Implemented by the audio director. Clip names are file names under Resources/Audio without extension; unknown names are logged once and stay silent.</summary>
    public interface ISoundBus
    {
        /// <summary>
        /// One-shot in the world. Distance attenuation, air absorption, cab and building muffling and the travel time of sound are applied for you;
        /// radius is the distance in metres at which it is still at full level.
        /// </summary>
        void Play(string clip, in Vector3 position, float gain = 1f, float pitch = 1f, float radius = 4f, SoundGroup group = SoundGroup.Effects);
        /// <summary>Not positioned.</summary>
        void PlayUi(string clip, float gain = 1f);
        /// <summary>Returns a handle, 0 when the clip is missing. Loops start silent; set them every frame.</summary>
        int StartLoop(string clip, float radius, SoundGroup group);
        void SetLoop(int handle, in Vector3 position, float gain, float pitch = 1f, float lowpassHz = 22000f);
        void StopLoop(int handle, float fadeSeconds = 0.2f);
    }

    public enum CaptionKind : byte { Radio, Sound, Person }

    /// <summary>On-screen words for speech and for sounds that matter. Implemented by the interface, fed by the audio director.</summary>
    public interface ICaptions
    {
        /// <summary>bearingDeg: compass direction the sound comes from, NaN when it has none. Higher priority replaces lower.</summary>
        void Show(CaptionKind kind, string speaker, string text, float seconds, int priority = 0, float bearingDeg = float.NaN);
    }

    public sealed class SilentSound : ISoundBus
    {
        public static readonly SilentSound Instance = new SilentSound();
        public void Play(string clip, in Vector3 position, float gain, float pitch, float radius, SoundGroup group) { }
        public void PlayUi(string clip, float gain) { }
        public int StartLoop(string clip, float radius, SoundGroup group) => 0;
        public void SetLoop(int handle, in Vector3 position, float gain, float pitch, float lowpassHz) { }
        public void StopLoop(int handle, float fadeSeconds) { }
    }
    public sealed class NoCaptions : ICaptions
    {
        public static readonly NoCaptions Instance = new NoCaptions();
        public void Show(CaptionKind kind, string speaker, string text, float seconds, int priority, float bearingDeg) { }
    }
}
