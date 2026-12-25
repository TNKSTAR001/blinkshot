using System;
using System.Threading;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>Something a voice can read frames from. Reads happen on the mixing thread and never allocate or block.</summary>
    public abstract class SampleSource
    {
        public int Channels { get; protected set; }
        public int Rate { get; protected set; }
        /// <summary>Length in frames.</summary>
        public long Frames { get; protected set; }

        /// <summary>
        /// Copies count frames starting at frame first, counted from the start of the first pass and never wrapped: a looping sound keeps counting. Frames before zero
        /// and from end on are silent. r is ignored for mono sources.
        /// </summary>
        public abstract unsafe void Read(long first, int count, float* l, float* r, long end);
        /// <summary>The mixing thread will not ask for frames before this one again.</summary>
        public virtual void Advance(long firstNeeded) { }
        /// <summary>Called by the game thread when the voice that owned this source is finished with it.</summary>
        public virtual void Release() { }
        /// <summary>False until enough data is there to start.</summary>
        public virtual bool Ready => true;
    }

    /// <summary>Decoded sound held in memory as 16-bit samples, or as floats when the game built it.</summary>
    public sealed class PcmSource : SampleSource
    {
        public readonly short[] Pcm16; public readonly float[] PcmFloat;

        public PcmSource(short[] interleaved, int channels, int rate) { Pcm16 = interleaved; Channels = channels; Rate = rate; Frames = interleaved.Length / channels; }
        public PcmSource(float[] interleaved, int channels, int rate) { PcmFloat = interleaved; Channels = channels; Rate = rate; Frames = interleaved.Length / channels; }

        public override unsafe void Read(long first, int count, float* l, float* r, long end)
        {
            int done = 0; bool stereo = Channels > 1;
            while (done < count)
            {
                long at = first + done; int n;
                if (at < 0 || Frames == 0 || at >= end)
                {
                    n = at < 0 ? (int)Math.Min(count - done, -at) : count - done;
                    new Span<float>(l + done, n).Clear(); if (stereo) new Span<float>(r + done, n).Clear();
                }
                else
                {
                    long i = at % Frames; n = (int)Math.Min(count - done, Math.Min(Frames - i, end - at));
                    if (Pcm16 != null) Copy16(i, n, l + done, r + done, stereo); else CopyFloat(i, n, l + done, r + done, stereo);
                }
                done += n;
            }
        }

        unsafe void Copy16(long i, int n, float* l, float* r, bool stereo)
        {
            const float k = 1f / 32768f;
            fixed (short* p = Pcm16)
            {
                if (!stereo) { short* s = p + i; for (int j = 0; j < n; j++) l[j] = s[j] * k; return; }
                short* q = p + i * Channels; int c = Channels;
                for (int j = 0; j < n; j++, q += c) { l[j] = q[0] * k; r[j] = q[1] * k; }
            }
        }

        unsafe void CopyFloat(long i, int n, float* l, float* r, bool stereo)
        {
            fixed (float* p = PcmFloat)
            {
                if (!stereo) { Buffer.MemoryCopy(p + i, l, n * 4L, n * 4L); return; }
                float* q = p + i * Channels; int c = Channels;
                for (int j = 0; j < n; j++, q += c) { l[j] = q[0]; r[j] = q[1]; }
            }
        }
    }

    /// <summary>
    /// Playback cursor over a compressed sound. A decoder thread keeps a ring of frames ahead of the voice; the voice only copies out of the ring. If the
    /// decoder falls behind, the missing frames are silent and counted.
    /// </summary>
    public sealed class StreamSource : SampleSource
    {
        /// <summary>Delivers decoded interleaved frames in order, wrapping at the end when asked to.</summary>
        public interface IDecoder : IDisposable { int Channels { get; } int Rate { get; } long Frames { get; } int Read(float[] dst, int frames); void Seek(long frame); }

        const int Ring = 1 << 16, Mask = Ring - 1, Chunk = 4096;
        readonly IDecoder decoder; readonly float[] ring, chunk; readonly long begin;
        long written, needed;       // frames counted from the start of playback; written belongs to the decoder, needed to the mixer
        int released, looping; bool ended;
        public static int Underruns;

        public StreamSource(IDecoder decoder, long startFrame, bool loop)
        {
            this.decoder = decoder; Channels = decoder.Channels; Rate = decoder.Rate; Frames = decoder.Frames; ring = new float[Ring * Channels]; chunk = new float[Chunk * Channels];
            begin = startFrame; written = needed = startFrame; looping = loop ? 1 : 0; if (startFrame > 0) decoder.Seek(startFrame);
        }

        public void SetLoop(bool loop) => Volatile.Write(ref looping, loop ? 1 : 0);
        public override bool Ready => Volatile.Read(ref written) - begin >= Chunk || ended;
        public override void Advance(long firstNeeded) { if (firstNeeded > needed) Volatile.Write(ref needed, firstNeeded); }
        public override void Release() => Volatile.Write(ref released, 1);
        public bool Released => Volatile.Read(ref released) != 0;

        /// <summary>Decoder thread: tops the ring up. Returns true if it did any work.</summary>
        public bool Fill(int maxChunks)
        {
            bool any = false;
            while (maxChunks-- > 0 && !ended && !Released && written - Volatile.Read(ref needed) <= Ring - Chunk)
            {
                int n = decoder.Read(chunk, Chunk);
                if (n == 0)
                {
                    if (Volatile.Read(ref looping) == 0 || Frames == 0) { ended = true; break; }
                    decoder.Seek(0); continue;
                }
                int at = (int)(written & Mask), first = Math.Min(n, Ring - at), c = Channels;
                Array.Copy(chunk, 0, ring, at * c, first * c); if (n > first) Array.Copy(chunk, first * c, ring, 0, (n - first) * c);
                Volatile.Write(ref written, written + n); any = true;
            }
            return any;
        }

        public void CloseDecoder() => decoder.Dispose();

        public override unsafe void Read(long first, int count, float* l, float* r, long end)
        {
            long have = Volatile.Read(ref written); int c = Channels; bool stereo = c > 1, late = false;
            fixed (float* p = ring)
                for (int i = 0; i < count; i++)
                {
                    long at = first + i; bool ok = at >= begin && at < have && at < end && at >= have - Ring;
                    if (!ok) { l[i] = 0; if (stereo) r[i] = 0; late |= at >= have && at < end && !ended; continue; }
                    float* q = p + (at & Mask) * c; l[i] = q[0]; if (stereo) r[i] = q[1];
                }
            if (late) Interlocked.Increment(ref Underruns);
        }
    }
}
