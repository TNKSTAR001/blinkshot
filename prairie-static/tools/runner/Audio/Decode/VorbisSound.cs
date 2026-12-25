using System;
using System.IO;
using NVorbis;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>An Ogg Vorbis file held compressed in memory: its header, a one-shot full decode, or a streaming cursor.</summary>
    public sealed class VorbisSound
    {
        readonly byte[] data;
        public readonly int Channels, Rate; public readonly long Frames;

        public VorbisSound(byte[] data)
        {
            this.data = data;
            using (var v = Open()) { Channels = v.Channels; Rate = v.SampleRate; Frames = v.TotalSamples; }
        }

        VorbisReader Open() => new VorbisReader(new MemoryStream(data, false), true) { ClipSamples = false };
        public int DecodedBytes => (int)Math.Min(int.MaxValue, Frames * Channels * 2);

        public PcmSource Decode()
        {
            using (var v = Open())
            {
                var pcm = new short[Frames * Channels]; var buf = new float[8192 * Channels]; long at = 0; uint noise = 0x9E3779B9;
                while (at < pcm.Length)
                {
                    int n = v.ReadSamples(buf, 0, (int)Math.Min(buf.Length, pcm.Length - at)); if (n <= 0) break;
                    for (int i = 0; i < n; i++)
                    {
                        // Triangular dither: quiet fades in wind beds would otherwise end in audible 16-bit steps.
                        noise = noise * 1664525u + 1013904223u; float a = (noise >> 16) * (1f / 65536f); noise = noise * 1664525u + 1013904223u; float b = (noise >> 16) * (1f / 65536f);
                        float x = buf[i] * 32767f; if (buf[i] != 0) x += a - b;
                        pcm[at + i] = (short)Math.Clamp((int)MathF.Round(x), -32768, 32767);
                    }
                    at += n;
                }
                return new PcmSource(pcm, Channels, Rate);
            }
        }

        public StreamSource.IDecoder OpenStream() => new Cursor(this);

        sealed class Cursor : StreamSource.IDecoder
        {
            readonly VorbisSound sound; readonly VorbisReader v; long at;
            public Cursor(VorbisSound s) { sound = s; v = s.Open(); }
            public int Channels => sound.Channels; public int Rate => sound.Rate; public long Frames => sound.Frames;
            public int Read(float[] dst, int frames)
            {
                int c = sound.Channels, got = 0; frames = (int)Math.Min(frames, sound.Frames - at);
                while (got < frames) { int n = v.ReadSamples(dst, got * c, (frames - got) * c) / c; if (n <= 0) break; got += n; }
                at += got; return got;
            }
            public void Seek(long frame) { at = Math.Clamp(frame, 0, sound.Frames); v.SeekTo(at); }
            public void Dispose() => v.Dispose();
        }
    }
}
