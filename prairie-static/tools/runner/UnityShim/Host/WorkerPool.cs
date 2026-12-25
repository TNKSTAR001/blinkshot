using System;
using System.Threading;

namespace PrairieStatic.Runner
{
    /// <summary>
    /// A few standing threads for data-parallel work inside a frame. Items are claimed one at a time; the caller works too and returns when all are done.
    /// Starting a batch allocates nothing. Calls must not nest.
    /// </summary>
    internal static class WorkerPool
    {
        public delegate void Body(int index);
        static Thread[] threads; static readonly SemaphoreSlim Wake = new SemaphoreSlim(0); static readonly ManualResetEventSlim Finished = new ManualResetEventSlim(true);
        static Body body; static int next, total, running; static Exception failure; static int limit = Math.Clamp(Environment.ProcessorCount / 2, 1, 3);

        /// <summary>Threads used beside the calling one. Set before first use.</summary>
        public static int Helpers { get => limit - 1; set => limit = Math.Max(0, value) + 1; }

        public static void For(int count, Body work)
        {
            if (count <= 0) return; if (count == 1 || limit <= 1) { for (int i = 0; i < count; i++) work(i); return; }
            if (threads == null) Start(); int helpers = Math.Min(threads.Length, count - 1);
            body = work; next = 0; total = count; failure = null; running = helpers; Finished.Reset(); Wake.Release(helpers);
            Drain(); Finished.Wait(); body = null; if (failure != null) throw new InvalidOperationException("A worker failed: " + failure.Message, failure);
        }
        static void Drain()
        {
            var work = body; int n = total; for (int i; (i = Interlocked.Increment(ref next) - 1) < n;) { try { work(i); } catch (Exception e) { failure = e; } }
        }
        static void Start()
        {
            threads = new Thread[limit - 1]; for (int i = 0; i < threads.Length; i++) { threads[i] = new Thread(Loop) { IsBackground = true, Name = "Runner worker " + i }; threads[i].Start(); }
        }
        static void Loop() { while (true) { Wake.Wait(); Drain(); if (Interlocked.Decrement(ref running) == 0) Finished.Set(); } }
    }
}
