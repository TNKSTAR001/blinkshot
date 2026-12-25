using System;
using System.Diagnostics;
using System.Threading;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>What to open: a scenario from its first moment, the unfinished chase, or a given saved world.</summary>
    public sealed class ChaseTicket
    {
        public string Scenario; public ulong? Seed; public ScenarioOptions Options;
        /// <summary>Open the unfinished chase from the autosave.</summary>
        public bool Resume;
        /// <summary>JSON of a saved world, or the tree itself.</summary>
        public string Save; public SaveNode Kept;
        /// <summary>The living district behind the title page: nobody plays, nothing is saved.</summary>
        public bool Backdrop;
    }

    /// <summary>One world on its way. Everything but Done belongs to the thread until Done is true.</summary>
    public sealed class WorldJob
    {
        internal Func<WorldJob, IWorld> Make; volatile bool _done; readonly Stopwatch _clock = Stopwatch.StartNew();
        public bool Done { get => _done; internal set => _done = value; }
        public ChaseTicket Ticket; public IWorld World; public Exception Error;
        /// <summary>The newest save was damaged and an older one was opened.</summary>
        public bool Repaired;
        /// <summary>Milliseconds the work took, and since it was asked for.</summary>
        public float Took; public float Waited => (float)_clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>
    /// Makes worlds on a thread of its own, one at a time. A job that is still waiting when a newer one arrives is dropped, so leafing through scenarios never builds a queue; one that has
    /// started is finished and forgotten.
    /// </summary>
    public sealed class WorldMaker
    {
        readonly object _door = new object(); WorldJob _next; Thread _thread; bool _quit;

        public WorldJob Begin(ChaseTicket ticket, Func<WorldJob, IWorld> make)
        {
            var job = new WorldJob { Ticket = ticket, Make = make };
            lock (_door)
            {
                if (_next != null) { _next.Error = new OperationCanceledException(); _next.Done = true; }
                _next = job; if (_thread == null) { _thread = new Thread(Work, 16 << 20) { IsBackground = true, Name = "World maker" }; _thread.Start(); }
                Monitor.PulseAll(_door);
            }
            return job;
        }

        /// <summary>Blocks until a job is done. For automated runs, where the number of frames must not depend on the speed of the machine.</summary>
        public void Wait(WorldJob job) { lock (_door) while (!job.Done) Monitor.Wait(_door); }
        /// <summary>Lets the thread go. A world being made is finished in the background and then dropped.</summary>
        public void Stop() { lock (_door) { _quit = true; if (_next != null) { _next.Error = new OperationCanceledException(); _next.Done = true; _next = null; } _thread = null; Monitor.PulseAll(_door); } }

        void Work()
        {
            while (true)
            {
                WorldJob job; lock (_door) { while (_next == null && !_quit) Monitor.Wait(_door); if (_next == null) return; job = _next; _next = null; }
                var clock = Stopwatch.StartNew();
                try { job.World = job.Make(job); } catch (Exception e) { job.Error = e; }
                job.Took = (float)clock.Elapsed.TotalMilliseconds; job.Make = null; lock (_door) { job.Done = true; Monitor.PulseAll(_door); }
            }
        }
    }
}
