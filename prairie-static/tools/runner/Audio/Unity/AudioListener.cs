using PrairieStatic.Runner.Audio;

namespace UnityEngine
{
    /// <summary>The ears. One should be active at a time; with none, nothing is heard.</summary>
    public sealed class AudioListener : AudioBehaviour
    {
        static float level = 1f;
        /// <summary>Game sound volume, 0 to 1.</summary>
        public static float volume { get => level; set => level = Mathf.Max(0f, value); }
        /// <summary>Pauses every source that does not ignore it.</summary>
        public static bool pause { get; set; }
        public AudioVelocityUpdateMode velocityUpdateMode { get; set; }

        internal override void OnLive() => AudioSystem.Listeners.Add(this);
        internal override void OnNotLive() => AudioSystem.Listeners.Remove(this);

        public static void GetOutputData(float[] samples, int channel) => AudioSystem.Mixer.Recent(samples, channel);
        public static void GetSpectrumData(float[] samples, int channel, FFTWindow window) => Spectrum.Of(samples, channel, window);
    }
}
