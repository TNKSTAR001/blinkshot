using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Decides who gets the blame for a wind load, with the same rule every module uses: a vortex owns the damage when it supplies at least
    /// 60 % of the local speed, otherwise it is straight-line wind from the parent storm. The cause event of vortex wind is that vortex's
    /// touchdown. Everything here is read back from the event log, so none of it is saved.
    /// </summary>
    internal sealed class WindAttribution
    {
        const float VortexShare = 0.6f;
        struct Entry { public int Vortex, Event; public bool Touchdown; }
        Entry[] _entries = new Entry[32]; int _count, _cursor;

        public void Reset() { _count = 0; _cursor = 0; }

        /// <summary>Reads events added since the last call. Cheap when nothing happened.</summary>
        public void Scan(IEventLog log)
        {
            if (log == null) return;
            int n = log.Count; if (_cursor > n) Reset(); // the log was replaced by an older one (load)
            for (; _cursor < n; _cursor++)
            {
                SimEvent e = log[_cursor]; if (e.Subject.Kind != EntityKind.Vortex) continue;
                if (e.Type != SimEventType.TornadoTouchdown && e.Type != SimEventType.VortexFormed) continue;
                if (_count == _entries.Length) Array.Resize(ref _entries, _count * 2);
                _entries[_count++] = new Entry { Vortex = e.Subject.Id, Event = e.Id, Touchdown = e.Type == SimEventType.TornadoTouchdown };
            }
        }

        /// <summary>
        /// Event that put this vortex on the ground: its latest touchdown, else the event that formed it, else the same for its parent
        /// (subvortices live and die inside a parent that did the touching down). 0 when the log knows nothing about it.
        /// </summary>
        public int CauseEvent(int vortexId, IVortices vortices)
        {
            for (int depth = 0; vortexId != 0 && depth < 4; depth++)
            {
                int formed = 0;
                for (int i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].Vortex != vortexId) continue;
                    if (_entries[i].Touchdown) return _entries[i].Event;
                    if (formed == 0) formed = _entries[i].Event;
                }
                if (formed != 0) return formed;
                int parent = ParentOf(vortexId, vortices); if (parent == vortexId) break; vortexId = parent;
            }
            return 0;
        }

        static int ParentOf(int vortexId, IVortices vortices)
        {
            var live = vortices?.Live; if (live == null) return 0;
            for (int i = 0; i < live.Count; i++) { VortexState v = live[i]; if (v.Id == vortexId) return v.ParentId; }
            return 0;
        }

        /// <summary>Source and cause event for damage done by this sample of air. Source is None when there is neither a vortex nor a storm to name.</summary>
        public void Resolve(in AtmosphereSample s, in Vec3 position, SimContext ctx, out EntityRef source, out int causeEvent)
        {
            float speed = s.Wind.Length;
            if (s.DominantVortex != 0 && s.VortexSpeed >= VortexShare * speed)
            {
                source = new EntityRef(EntityKind.Vortex, s.DominantVortex); causeEvent = CauseEvent(s.DominantVortex, ctx.Vortices); return;
            }
            causeEvent = 0; source = NearestStorm(position, ctx.Weather);
        }

        public static EntityRef NearestStorm(in Vec3 position, IWeather weather)
        {
            var cells = weather?.Cells; if (cells == null || cells.Count == 0) return EntityRef.None;
            int best = 0; float bestSqr = float.MaxValue;
            for (int i = 0; i < cells.Count; i++)
            {
                StormCellState c = cells[i]; float d = (c.MesoCenter - position.XZ).SqrLength;
                if (d < bestSqr) { bestSqr = d; best = c.Id; }
            }
            return new EntityRef(EntityKind.StormCell, best);
        }
    }
}
