using System;
using System.Runtime.InteropServices;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>
    /// Android's native stream API (Android 8 and later) through P/Invoke, used with blocking writes from our own thread. A managed callback on the system's realtime
    /// thread would stall it during garbage collection; a writer thread with two or three bursts in hand does not. Reopens itself when headphones come or go.
    /// </summary>
    public sealed unsafe class AAudioOutput : IAudioOutput
    {
        const string Lib = "libaaudio.so";
        [DllImport(Lib)] static extern int AAudio_createStreamBuilder(out IntPtr builder);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setPerformanceMode(IntPtr builder, int mode);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setSharingMode(IntPtr builder, int mode);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setFormat(IntPtr builder, int format);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setChannelCount(IntPtr builder, int channels);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setSampleRate(IntPtr builder, int rate);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setUsage(IntPtr builder, int usage);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setContentType(IntPtr builder, int type);
        [DllImport(Lib)] static extern void AAudioStreamBuilder_setBufferCapacityInFrames(IntPtr builder, int frames);
        [DllImport(Lib)] static extern int AAudioStreamBuilder_openStream(IntPtr builder, out IntPtr stream);
        [DllImport(Lib)] static extern int AAudioStreamBuilder_delete(IntPtr builder);
        [DllImport(Lib)] static extern int AAudioStream_requestStart(IntPtr stream);
        [DllImport(Lib)] static extern int AAudioStream_requestStop(IntPtr stream);
        [DllImport(Lib)] static extern int AAudioStream_close(IntPtr stream);
        [DllImport(Lib)] static extern int AAudioStream_write(IntPtr stream, float* buffer, int frames, long timeoutNanos);
        [DllImport(Lib)] static extern int AAudioStream_getFramesPerBurst(IntPtr stream);
        [DllImport(Lib)] static extern int AAudioStream_setBufferSizeInFrames(IntPtr stream, int frames);
        [DllImport(Lib)] static extern int AAudioStream_getXRunCount(IntPtr stream);
        [DllImport(Lib)] static extern int AAudioStream_getSampleRate(IntPtr stream);
        const int LowLatency = 12, Shared = 1, PcmFloat = 2, UsageGame = 14, ContentSonification = 4, Disconnected = -899;

        IntPtr stream; int burst = 240, room, xruns; readonly Action<string> log; readonly Action threadSetup;

        AAudioOutput(Action<string> log, Action threadSetup) { this.log = log; this.threadSetup = threadSetup; }

        /// <summary>Returns null when the device refuses a stereo float stream at 48 kHz, so the host can fall back.</summary>
        public static AAudioOutput TryOpen(Action<string> log, Action threadSetup)
        {
            var o = new AAudioOutput(log, threadSetup); try { return o.Open() ? o : null; } catch (Exception e) { log("AAudio is not available: " + e.Message); return null; }
        }

        bool Open()
        {
            if (AAudio_createStreamBuilder(out var b) != 0) return false;
            AAudioStreamBuilder_setPerformanceMode(b, LowLatency); AAudioStreamBuilder_setSharingMode(b, Shared); AAudioStreamBuilder_setFormat(b, PcmFloat); AAudioStreamBuilder_setChannelCount(b, 2);
            AAudioStreamBuilder_setSampleRate(b, Mixer.Rate); AAudioStreamBuilder_setBufferCapacityInFrames(b, Mixer.Rate / 5);
            // Usage and content type arrived in Android 9, below our minimum.
            AAudioStreamBuilder_setUsage(b, UsageGame); AAudioStreamBuilder_setContentType(b, ContentSonification);
            int r = AAudioStreamBuilder_openStream(b, out stream); AAudioStreamBuilder_delete(b); if (r != 0) { stream = IntPtr.Zero; log("AAudio open failed: " + r); return false; }
            if (AAudioStream_getSampleRate(stream) != Mixer.Rate) { log("AAudio runs at another rate"); AAudioStream_close(stream); stream = IntPtr.Zero; return false; }
            burst = Math.Clamp(AAudioStream_getFramesPerBurst(stream), 96, 1024);
            // About 40 ms in hand: this is a driving game, not an instrument, and a garbage collection must not be heard.
            room = AAudioStream_setBufferSizeInFrames(stream, Math.Max(burst * 3, Mixer.Rate * 40 / 1000)); xruns = 0;
            r = AAudioStream_requestStart(stream); if (r != 0) { log("AAudio start failed: " + r); AAudioStream_close(stream); stream = IntPtr.Zero; return false; }
            log("AAudio open: burst " + burst + ", buffer " + room + " frames"); return true;
        }

        public string Name => "AAudio";
        public int PreferredFrames => burst;
        public void ThreadStarted() => threadSetup?.Invoke();

        public bool Write(float[] stereo, int frames)
        {
            if (stream == IntPtr.Zero && !Open()) return false;
            fixed (float* p = stereo)
            {
                int done = 0;
                while (done < frames)
                {
                    int r = AAudioStream_write(stream, p + done * 2, frames - done, 200_000_000);
                    if (r < 0) { log("AAudio write: " + r + (r == Disconnected ? " (device changed)" : "")); AAudioStream_close(stream); stream = IntPtr.Zero; return false; }
                    if (r == 0) return false; done += r;
                }
            }
            int x = AAudioStream_getXRunCount(stream);
            // Grow the cushion when the device ran dry.
            if (x > xruns) { xruns = x; int grown = AAudioStream_setBufferSizeInFrames(stream, room + burst); if (grown > room) room = grown; }
            return true;
        }

        public void Close() { if (stream == IntPtr.Zero) return; AAudioStream_requestStop(stream); AAudioStream_close(stream); stream = IntPtr.Zero; }
    }
}
