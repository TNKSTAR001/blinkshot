using System;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Runs the fixed clock. The moment on screen always lies between the last two finished ticks, so views can interpolate and never extrapolate.
    ///
    /// Inline mode runs ticks inside Advance. Worker mode also runs, on a thread of its own, the ticks the next frame is expected to need: Release starts them at the end of a frame, Hold waits for
    /// them at the start of the next. Between the two the world belongs to that thread and nobody else may look at it. The ticks and their commands are the same in both modes, so the results are too.
    /// </summary>
    public sealed class SimPump
    {
        /// <summary>Below 12 frames per second the world slows down rather than asking a struggling phone for ever more ticks per frame.</summary>
        public const int MostTicksPerFrame = 5;
        const double Rate = SimConstants.TickRate;

        readonly IWorld _world; readonly SimContext _ctx; readonly bool _threaded;
        readonly PlayerCommand[] _given = new PlayerCommand[MostTicksPerFrame]; int _givenCount;
        double _shown; bool _held = true;

        // Shared with the worker, always under _door.
        enum Phase : byte { Idle, Given, Back, Quit }
        readonly object _door = new object(); Phase _phase; Thread _thread; ExceptionDispatchInfo _failure; IPilot _givenPilot; long _givenCost;

        public SimPump(IWorld world, bool threaded) { _world = world; _ctx = world.Context; _threaded = threaded; _shown = _ctx.Tick; Settle(); }

        /// <summary>Wins over Commands when set.</summary>
        public IPilot Pilot;
        public ICommandSource Commands;

        public bool Threaded => _threaded;
        /// <summary>True while the world stands still and may be read.</summary>
        public bool Held => _held;
        /// <summary>Simulation time on screen, its place between the last two ticks, and how far the last Advance moved it.</summary>
        public double Time { get; private set; }
        public float Alpha { get; private set; }
        public float SimDt { get; private set; }
        /// <summary>Milliseconds one tick costs, averaged over about a second of play; ticks since the last frame; main-thread milliseconds spent waiting for the worker.</summary>
        public float TickMs { get; private set; }
        public int TicksThisFrame { get; private set; }
        public float WaitMs { get; private set; }

        /// <summary>Waits until the world stands still. Cheap to call again. Throws what the simulation threw on its own thread.</summary>
        public void Hold()
        {
            if (_held) return; long from = Stopwatch.GetTimestamp();
            lock (_door) { while (_phase == Phase.Given) Monitor.Wait(_door); if (_phase == Phase.Back) _phase = Phase.Idle; }
            _held = true; WaitMs = Ms(Stopwatch.GetTimestamp() - from); TicksThisFrame = _givenCount; Count(_givenCost, _givenCount); _givenCount = 0;
            if (_failure != null) { ExceptionDispatchInfo f = _failure; _failure = null; f.Throw(); }
        }

        /// <summary>Moves the picture on by a step of real time and runs whatever ticks are still missing for it. 0 keeps everything where it is.</summary>
        public void Advance(float step)
        {
            if (!_held) throw new InvalidOperationException("The world is still running: call Hold before Advance.");
            double before = _shown, target = _shown + Math.Min(Ticks(step), MostTicksPerFrame); int missing = Needed(target) - _ctx.Tick;
            if (missing > 0)
            {
                long from = Stopwatch.GetTimestamp();
                for (int i = 0; i < missing; i++) { if (Pilot != null) Pilot.Next(_ctx, out _given[0]); else if (Commands != null) Commands.Next(out _given[0]); else _given[0] = default; _world.Tick(in _given[0]); }
                Count(Stopwatch.GetTimestamp() - from, missing); TicksThisFrame += missing;
            }
            // The worker may have run a tick more than a short frame needed. Older states than the last two are gone, so the picture skips a few milliseconds ahead instead.
            _shown = Math.Max(target, _ctx.Tick - 1); SimDt = (float)((_shown - before) / Rate); Settle();
        }

        /// <summary>Gives the world away until the next Hold. nextStep is the step the next Advance will most likely ask for.</summary>
        public void Release(float nextStep)
        {
            TicksThisFrame = 0; WaitMs = 0f; if (!_threaded || !_held) return;
            int count = Math.Min(Needed(_shown + Math.Min(Ticks(nextStep), MostTicksPerFrame)) - _ctx.Tick, MostTicksPerFrame); if (count <= 0) return;
            if (Pilot == null) for (int i = 0; i < count; i++) if (Commands != null) Commands.Next(out _given[i]); else _given[i] = default;
            _givenCount = count; _held = false;
            lock (_door)
            {
                if (_thread == null) { _thread = new Thread(Work, 4 << 20) { IsBackground = true, Name = "Simulation" }; _thread.Start(); }
                _givenPilot = Pilot; _phase = Phase.Given; Monitor.PulseAll(_door);
            }
        }

        /// <summary>Runs ticks at once without showing them: fast-forward for automated runs.</summary>
        public void Skip(int ticks)
        {
            Hold(); long from = Stopwatch.GetTimestamp();
            for (int i = 0; i < ticks; i++) { if (Pilot != null) Pilot.Next(_ctx, out _given[0]); else if (Commands != null) Commands.Next(out _given[0]); else _given[0] = default; _world.Tick(in _given[0]); }
            Count(Stopwatch.GetTimestamp() - from, ticks); _shown = _ctx.Tick; SimDt = 0f; Settle();
        }

        /// <summary>Finishes what is running and ends the thread. Whatever the simulation threw last is dropped: the world is being thrown away.</summary>
        public void Stop()
        {
            try { Hold(); } catch (Exception) { }
            Thread t = _thread; if (t == null) return; lock (_door) { _phase = Phase.Quit; Monitor.PulseAll(_door); } t.Join(); _thread = null;
        }

        void Work()
        {
            while (true)
            {
                lock (_door) { while (_phase != Phase.Given && _phase != Phase.Quit) Monitor.Wait(_door); if (_phase == Phase.Quit) return; }
                long from = Stopwatch.GetTimestamp();
                try { for (int i = 0; i < _givenCount; i++) { if (_givenPilot != null) _givenPilot.Next(_ctx, out _given[i]); _world.Tick(in _given[i]); } }
                catch (Exception e) { _failure = ExceptionDispatchInfo.Capture(e); }
                _givenCost = Stopwatch.GetTimestamp() - from;
                lock (_door) { _phase = Phase.Back; Monitor.PulseAll(_door); }
            }
        }

        void Settle() { int tick = _ctx.Tick; double a = _shown - (tick - 1); Alpha = a < 0 ? 0f : a > 1 ? 1f : (float)a; Time = Math.Min(_shown, tick) / Rate; }

        /// <summary>Ticks that must be finished to show a moment. The small allowance keeps rounding from costing a tick per frame when frames and ticks run in step.</summary>
        static int Needed(double shown) => (int)Math.Ceiling(shown - 1e-3);
        /// <summary>Seconds to ticks, put back on the half tick when a float carried it a hair off, so a fixed-step run stays in step for hours.</summary>
        static double Ticks(float seconds) { double t = seconds * Rate, half = Math.Round(t * 2.0) * 0.5; return t <= 0 ? 0 : Math.Abs(t - half) < 1e-4 ? half : t; }

        void Count(long cost, int ticks) { if (ticks <= 0) return; float one = Ms(cost) / ticks; TickMs = TickMs <= 0f ? one : TickMs + (one - TickMs) * Math.Min(1f, ticks / 60f); }
        static float Ms(long stamps) => (float)(stamps * 1000.0 / Stopwatch.Frequency);
    }
}
