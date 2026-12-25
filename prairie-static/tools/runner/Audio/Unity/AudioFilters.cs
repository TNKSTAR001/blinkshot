namespace UnityEngine
{
    /// <summary>12 dB per octave low-pass on the source it sits next to, or on everything heard when it sits next to the listener.</summary>
    public sealed class AudioLowPassFilter : Behaviour
    {
        float cutoff = 5000f, q = 1f;
        public float cutoffFrequency { get => cutoff; set => cutoff = Mathf.Clamp(value, 0f, 22000f); }
        public float lowpassResonanceQ { get => q; set => q = Mathf.Clamp(value, 1f, 10f); }
    }

    /// <summary>12 dB per octave high-pass.</summary>
    public sealed class AudioHighPassFilter : Behaviour
    {
        float cutoff = 5000f, q = 1f;
        public float cutoffFrequency { get => cutoff; set => cutoff = Mathf.Clamp(value, 10f, 22000f); }
        public float highpassResonanceQ { get => q; set => q = Mathf.Clamp(value, 1f, 10f); }
    }
}
