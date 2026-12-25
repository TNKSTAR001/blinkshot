using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>
    /// The decoder thread: keeps streaming voices topped up and decodes short clips in the background. In offline rendering there is no thread; Pump does the same
    /// work in step with the mixer so results are repeatable.
    /// </summary>
    internal static class AudioFeed
    {
        static readonly List<StreamSource> Streams = new List<StreamSource>(); static readonly Queue<AudioClip> Loads = new Queue<AudioClip>();
        static readonly AutoResetEvent Wake = new AutoResetEvent(false); static Thread thread; static volatile bool running;

        public static void Load(AudioClip clip) { if (!running) { clip.LoadNow(); return; } lock (Loads) Loads.Enqueue(clip); Wake.Set(); }

        public static StreamSource Track(StreamSource s) { lock (Streams) Streams.Add(s); if (running) Wake.Set(); else s.Fill(4); return s; }

        public static void StartThread()
        {
            if (running) return; running = true;
            thread = new Thread(Loop) { IsBackground = true, Name = "AudioFeed", Priority = ThreadPriority.AboveNormal }; thread.Start();
        }
        public static void StopThread() { if (!running) return; running = false; Wake.Set(); thread.Join(1000); thread = null; }

        /// <summary>One round of filling. Returns true if there may be more to do right away.</summary>
        public static bool Pump()
        {
            bool busy = false;
            for (int i = 0; ; i++)
            {
                StreamSource s; lock (Streams) { if (i >= Streams.Count) break; s = Streams[i]; }
                if (s.Released) { lock (Streams) Streams.Remove(s); s.CloseDecoder(); i--; continue; }
                try { busy |= s.Fill(2); } catch (Exception e) { Debug.LogError("Audio stream stopped: " + e.Message); s.Release(); }
            }
            AudioClip c = null; lock (Loads) if (Loads.Count > 0) c = Loads.Dequeue();
            if (c != null) { c.LoadNow(); busy = true; }
            return busy;
        }

        static void Loop() { while (running) if (!Pump()) Wake.WaitOne(20); }
    }
}
