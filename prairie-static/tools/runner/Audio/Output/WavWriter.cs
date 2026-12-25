using System;
using System.IO;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>16-bit or float WAV file, for headless recordings and checks.</summary>
    public sealed class WavWriter : IDisposable
    {
        readonly BinaryWriter w; readonly int channels, rate; readonly bool asFloat; long frames;

        public WavWriter(string path, int rate = Mixer.Rate, int channels = 2, bool asFloat = false)
        {
            this.rate = rate; this.channels = channels; this.asFloat = asFloat; w = new BinaryWriter(File.Create(path)); w.Write(new byte[44]);
        }
        public void Write(ReadOnlySpan<float> interleaved)
        {
            for (int i = 0; i < interleaved.Length; i++) if (asFloat) w.Write(interleaved[i]); else w.Write((short)Math.Clamp((int)MathF.Round(interleaved[i] * 32767f), -32768, 32767));
            frames += interleaved.Length / channels;
        }
        public void Dispose()
        {
            int size = asFloat ? 4 : 2; long data = frames * channels * size; w.Seek(0, SeekOrigin.Begin);
            w.Write(0x46464952); w.Write((int)(36 + data)); w.Write(0x45564157); w.Write(0x20746D66); w.Write(16); w.Write((short)(asFloat ? 3 : 1)); w.Write((short)channels); w.Write(rate);
            w.Write(rate * channels * size); w.Write((short)(channels * size)); w.Write((short)(size * 8)); w.Write(0x61746164); w.Write((int)data); w.Dispose();
        }
    }
}
