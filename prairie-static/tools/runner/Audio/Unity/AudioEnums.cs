namespace UnityEngine
{
    public enum AudioRolloffMode { Logarithmic = 0, Linear = 1, Custom = 2 }
    public enum AudioVelocityUpdateMode { Auto = 0, Fixed = 1, Dynamic = 2 }
    public enum AudioClipLoadType { DecompressOnLoad = 0, CompressedInMemory = 1, Streaming = 2 }
    public enum AudioDataLoadState { Unloaded = 0, Loading = 1, Loaded = 2, Failed = 3 }
    public enum AudioSpeakerMode { Raw = 0, Mono = 1, Stereo = 2, Quad = 3, Surround = 4, Mode5point1 = 5, Mode7point1 = 6, Prologic = 7 }
    public enum FFTWindow { Rectangular = 0, Triangle = 1, Hamming = 2, Hanning = 3, Blackman = 4, BlackmanHarris = 5 }
    public class AudioBehaviour : Behaviour { }
}
