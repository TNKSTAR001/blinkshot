using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Remembers what has been said, so that nobody says the same thing twice in a row and nobody talks all the time.</summary>
    internal sealed class LineBook
    {
        sealed class Entry { public string Group; public double Last; public int Used, Index = -1; }
        readonly List<Entry> _entries = new List<Entry>(); readonly SimRandom _rng;
        public LineBook(SimRandom rng) { _rng = rng; }

        Entry Find(string group) { for (int i = 0; i < _entries.Count; i++) if (_entries[i].Group == group) return _entries[i]; return null; }
        /// <summary>Seconds since anything of this group was said. Very large when never.</summary>
        public double Since(string group, double now) { Entry e = Find(group); return e == null ? 1e9 : now - e.Last; }

        /// <summary>
        /// Picks one of the alternatives of a group, or null when the group was used less than cooldown seconds ago. Alternatives come up in random order and none returns before all have been heard;
        /// with once set, the group then falls silent for the evening.
        /// </summary>
        public string Pick(string group, double now, double cooldown, bool once)
        {
            Entry e = Find(group); if (e != null && now - e.Last < cooldown) return null; int n = RadioScript.Alternatives(group); if (n == 0 && !RadioScript.Has(group)) throw new ArgumentException("There is no radio line '" + group + "'.");
            if (e == null) _entries.Add(e = new Entry { Group = group }); if (n == 0) { if (once && e.Used != 0) return null; e.Used = 1; e.Last = now; return group; }
            int all = (1 << n) - 1; if ((e.Used & all) == all) { if (once) return null; e.Used = e.Index >= 0 && n > 1 ? 1 << e.Index : 0; }
            int free = 0; for (int i = 0; i < n; i++) if ((e.Used >> i & 1) == 0) free++; int k = _rng.Range(0, free), pick = 0; for (int i = 0; i < n; i++) if ((e.Used >> i & 1) == 0 && k-- == 0) pick = i;
            e.Used |= 1 << pick; e.Index = pick; e.Last = now; return group + "." + (char)('1' + pick);
        }

        public void Save(SaveNode n) { n.Set("rng", _rng); SaveNode a = n.Array_("said"); foreach (Entry e in _entries) a.AddObject().Set("g", e.Group).Set("t", e.Last).Set("u", e.Used).Set("i", e.Index); }
        public void Load(SaveNode n) { n.GetRandom("rng", _rng); _entries.Clear(); SaveNode a = n["said"]; for (int i = 0; i < a.Count; i++) _entries.Add(new Entry { Group = a[i].GetString("g", ""), Last = a[i].GetDouble("t"), Used = a[i].GetInt("u"), Index = a[i].GetInt("i", -1) }); }
    }
}
