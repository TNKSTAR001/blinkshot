using System;
using System.Collections.Generic;
using System.Threading;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Everything the application keeps between runs. The real one is built on SaveStore and Career. Writes must survive the process being killed at any moment: the last complete version
    /// is always still there.
    /// </summary>
    public interface ISaves
    {
        /// <summary>Small documents by name: "settings", "loading". Null when there is none or it cannot be read.</summary>
        SaveNode ReadNote(string name);
        void WriteNote(string name, SaveNode note);

        /// <summary>The chase that was not finished, or null.</summary>
        SavedChase Unfinished { get; }
        /// <summary>The newest autosave that is whole. repaired: the newest one was damaged and this is the one before it. Null when none can be read. Runs on a loading thread.</summary>
        SaveNode ReadUnfinished(out bool repaired);
        /// <summary>Replaces the autosave. Runs on the writing thread.</summary>
        void WriteUnfinished(SaveNode world, SavedChase about);
        void DropUnfinished();

        /// <summary>Puts a finished chase in the books and then drops its autosave. False when the same chase is in the books already: it is paid once, however often it is finished.</summary>
        bool Settle(ChaseResult result);
    }

    /// <summary>
    /// Writes on a thread of its own: turning a world into text and putting it on flash takes longer than a frame. Of each kind only the newest waiting one matters, so a slow
    /// disk never builds a queue.
    /// </summary>
    public sealed class SaveWriter
    {
        readonly ISaves _saves; readonly object _door = new object(); Thread _thread; SaveNode _next; SavedChase _about; readonly Dictionary<string, SaveNode> _notes = new Dictionary<string, SaveNode>(); bool _busy, _quit; Exception _failure;
        public SaveWriter(ISaves saves) { _saves = saves; }

        public void Write(SaveNode world, SavedChase about) { lock (_door) { _next = world; _about = about; Wake(); } }
        public void WriteNote(string name, SaveNode note) { lock (_door) { _notes[name] = note; Wake(); } }
        void Wake() { if (_thread == null) { _thread = new Thread(Work) { IsBackground = true, Name = "Saves" }; _thread.Start(); } Monitor.PulseAll(_door); }
        bool Waiting => _next != null || _notes.Count > 0;

        /// <summary>Waits until everything handed over is on disk. False when that takes longer than the time given.</summary>
        public bool Flush(int milliseconds)
        {
            int end = unchecked(Environment.TickCount + milliseconds);   // the counter wraps after 25 days without a restart, which phones do reach
            lock (_door)
            {
                while (Waiting || _busy) { int left = unchecked(end - Environment.TickCount); if (left <= 0 || !Monitor.Wait(_door, left)) return !Waiting && !_busy; }
                return true;
            }
        }

        /// <summary>What went wrong with the last write, once. Main thread.</summary>
        public Exception TakeFailure() { lock (_door) { Exception e = _failure; _failure = null; return e; } }

        public void Stop()
        {
            Flush(5000); Thread t; lock (_door) { _quit = true; t = _thread; _thread = null; Monitor.PulseAll(_door); } if (t != null) t.Join(2000);
        }

        void Work()
        {
            while (true)
            {
                SaveNode node; SavedChase about = null; string note = null;
                lock (_door)
                {
                    while (!Waiting && !_quit) Monitor.Wait(_door); if (!Waiting) return; _busy = true;
                    if (_next != null) { node = _next; about = _about; _next = null; _about = null; }
                    else { foreach (string k in _notes.Keys) { note = k; break; } node = _notes[note]; _notes.Remove(note); }
                }
                Exception failed = null; try { if (note != null) _saves.WriteNote(note, node); else _saves.WriteUnfinished(node, about); } catch (Exception e) { failed = e; }
                lock (_door) { _busy = false; if (failed != null) _failure = failed; Monitor.PulseAll(_door); }
            }
        }
    }

    /// <summary>When to write the autosave: every 45 seconds of play, whenever the chase enters a new phase, and when asked. Never twice within a few seconds.</summary>
    public sealed class AutosaveTimer
    {
        public const float Every = 45f, Gap = 4f;
        float _since; MissionPhase _phase; bool _known, _asked;

        public void Begin(MissionPhase phase, bool known) { _since = 0f; _phase = phase; _known = known; _asked = false; }
        public void Ask() => _asked = true;
        /// <summary>True when a save is due now. played: seconds of simulation since the last call, 0 while paused.</summary>
        public bool Due(float played, MissionPhase phase)
        {
            _since += played; if (!_known) { _phase = phase; _known = true; } else if (phase != _phase) { _phase = phase; _asked = true; }
            if (_since >= Every) _asked = true;
            return _asked && _since >= Gap;
        }
        /// <summary>A save has been taken, for whatever reason.</summary>
        public void Done() { _since = 0f; _asked = false; }
    }
}
