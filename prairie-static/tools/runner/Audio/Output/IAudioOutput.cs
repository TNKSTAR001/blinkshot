namespace PrairieStatic.Runner.Audio
{
    /// <summary>A sound device fed by blocking writes from the mixing thread.</summary>
    public interface IAudioOutput
    {
        string Name { get; }
        /// <summary>Frames per write that suit the device.</summary>
        int PreferredFrames { get; }
        /// <summary>Called first on the mixing thread, for priority settings.</summary>
        void ThreadStarted();
        /// <summary>Writes interleaved 48 kHz stereo, waiting for room. False means the device is gone for the moment; the caller tries again shortly.</summary>
        bool Write(float[] stereo, int frames);
        void Close();
    }
}
