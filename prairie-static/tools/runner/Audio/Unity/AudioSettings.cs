using PrairieStatic.Runner.Audio;

namespace UnityEngine
{
    public static class AudioSettings
    {
        /// <summary>Seconds of sound produced so far; the clock for PlayScheduled.</summary>
        public static double dspTime => AudioSystem.Mixer.Clock / (double)Mixer.Rate;
        public static int outputSampleRate { get => Mixer.Rate; set { } }
        public static AudioSpeakerMode speakerMode { get => AudioSpeakerMode.Stereo; set { } }
        public static AudioSpeakerMode driverCapabilities => AudioSpeakerMode.Stereo;
        public static void GetDSPBufferSize(out int bufferLength, out int numBuffers) { bufferLength = Mixer.Block; numBuffers = 4; }
    }
}
