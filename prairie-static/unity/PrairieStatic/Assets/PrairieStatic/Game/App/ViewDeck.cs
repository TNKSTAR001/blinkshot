using System;
using System.Collections.Generic;
using System.Diagnostics;
using PrairieStatic.Sim;
using Debug = UnityEngine.Debug;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// The views of the running game, in the order they work. A session view that throws is taken out and reported, so one broken effect cannot end a chase. The interface and the sound are
    /// tried again every frame, because without them the player could not even leave.
    /// </summary>
    public sealed class ViewDeck
    {
        public sealed class Slot
        {
            public IGameView View; public bool Persistent, Built, Broken; public int Errors;
            /// <summary>Main-thread milliseconds of Frame and OnEvent together, smoothed over about half a second.</summary>
            public float Ms; internal long Spent;
        }

        readonly List<Slot> _slots = new List<Slot>(16);
        public IReadOnlyList<Slot> Slots => _slots;
        /// <summary>Exceptions caught since the start, for automated runs.</summary>
        public int Errors { get; private set; }
        public bool Any(bool persistent) { for (int i = 0; i < _slots.Count; i++) if (_slots[i].Persistent == persistent) return true; return false; }

        public Slot Add(IGameView view, bool persistent)
        {
            var s = new Slot { View = view, Persistent = persistent }; int i = 0; while (i < _slots.Count && _slots[i].View.Order <= view.Order) i++; _slots.Insert(i, s); return s;
        }

        public void Event(in SimEvent e)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i]; if (!s.Built || s.Broken) continue; long from = Stopwatch.GetTimestamp();
                try { s.View.OnEvent(in e); } catch (Exception x) { Fail(s, x, "handling " + e.Type); }
                s.Spent += Stopwatch.GetTimestamp() - from;
            }
        }

        /// <summary>One frame for the views whose Order lies in a range. Session views stay still until all of them are built.</summary>
        public void Frame(in FrameInfo f, bool session, int fromOrder, int toOrder)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i]; if (!s.Built || s.Broken || (!s.Persistent && !session) || s.View.Order < fromOrder || s.View.Order > toOrder) continue; long from = Stopwatch.GetTimestamp();
                try { s.View.Frame(in f); } catch (Exception x) { Fail(s, x, "drawing a frame"); }
                float ms = (float)((s.Spent + Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency); s.Spent = 0; s.Ms += (ms - s.Ms) * 0.06f;
            }
        }

        /// <summary>Tells the interface and the sound that a session has started or ended.</summary>
        public void SessionChanged(GameContext g)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i]; if (!s.Persistent || !s.Built || !(s.View is IPersistentView p)) continue;
                try { p.SessionChanged(g); } catch (Exception x) { Fail(s, x, "changing session"); }
            }
        }

        /// <summary>Takes down everything that belongs to the session, last built first.</summary>
        public void DropSession() => Drop(false);
        public void DropAll() { Drop(false); Drop(true); }
        void Drop(bool persistent)
        {
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                Slot s = _slots[i]; if (s.Persistent != persistent) continue; _slots.RemoveAt(i);
                // A view whose Build stopped half way still gets the chance to give back what it has.
                try { s.View.Teardown(); } catch (Exception x) { Fail(s, x, "being taken down"); }
            }
        }

        public void Fail(Slot s, Exception x, string doing)
        {
            Errors++; if (++s.Errors > 3) return; Debug.LogException(x);
            if (s.Persistent) { if (s.Errors == 3) Debug.LogError("View " + s.View.Name + " keeps failing while " + doing + "; further errors from it are not shown."); }
            else { s.Broken = true; Debug.LogError("View " + s.View.Name + " failed while " + doing + " and is switched off for this session."); }
        }
    }
}
