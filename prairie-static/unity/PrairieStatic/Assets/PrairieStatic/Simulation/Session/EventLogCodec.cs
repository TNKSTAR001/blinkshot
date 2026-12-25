using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The event log as compact blocks. A violent chase leaves ten thousand events, too many for one JSON object each. The log only grows, so a block that is full never changes and is packed once;
    /// a save late in the chase then costs a few milliseconds instead of a visible hitch.
    /// </summary>
    public sealed class EventLogCodec
    {
        const int Block = 512;
        readonly List<string> _packed = new List<string>(); readonly Dictionary<string, int> _words = new Dictionary<string, int>(StringComparer.Ordinal); readonly List<string> _wordList = new List<string>();

        public void Save(IEventLog log, SaveNode node)
        {
            int n = log.Count; node.Set("count", n); SaveNode blocks = node.Array_("blocks");
            for (int from = 0; from < n; from += Block)
            {
                int i = from / Block, to = Math.Min(n, from + Block); if (i < _packed.Count) { blocks.Add(_packed[i]); continue; }
                string s = Pack(log, from, to); blocks.Add(s); if (to - from == Block) _packed.Add(s);
            }
            // Notes repeat; the table is complete only after every block has been packed.
            SaveNode words = node.Array_("notes"); for (int i = 0; i < _wordList.Count; i++) words.Add(_wordList[i]);
        }

        string Pack(IEventLog log, int from, int to)
        {
            var w = new ByteWriter((to - from) * 32); int tick = 0;
            for (int i = from; i < to; i++)
            {
                SimEvent e = log[i]; int f = 0; if (!e.Source.IsNone) f |= 1; if (e.CauseId != 0) f |= 2; if (e.Position.X != 0f || e.Position.Y != 0f || e.Position.Z != 0f) f |= 4; if (e.Value0 != 0f) f |= 8; if (e.Value1 != 0f) f |= 16; if (e.Value2 != 0f) f |= 32; if (e.Note != null) f |= 64;
                w.Byte((byte)f); w.Int(e.Tick - tick); tick = e.Tick; w.Count((uint)e.Type); w.Byte((byte)e.Cause); Entity(w, e.Subject); if ((f & 1) != 0) Entity(w, e.Source); if ((f & 2) != 0) w.Int(e.Id - e.CauseId); if ((f & 4) != 0) w.Vec(e.Position);
                if ((f & 8) != 0) w.Float(e.Value0); if ((f & 16) != 0) w.Float(e.Value1); if ((f & 32) != 0) w.Float(e.Value2); if ((f & 64) != 0) w.Count((uint)Word(e.Note));
            }
            return Convert.ToBase64String(w.ToArray());
        }
        static void Entity(ByteWriter w, EntityRef e) { w.Byte((byte)e.Kind); w.Int(e.Id); w.Int(e.Sub); }
        int Word(string s) { if (_words.TryGetValue(s, out int i)) return i; i = _wordList.Count; _words.Add(s, i); _wordList.Add(s); return i; }

        public List<SimEvent> Load(SaveNode node)
        {
            _packed.Clear(); _words.Clear(); _wordList.Clear(); int n = Math.Max(0, node.GetInt("count")); var events = new List<SimEvent>(n); SaveNode blocks = node["blocks"], words = node["notes"];
            for (int i = 0; i < words.Count; i++) { string s = words[i].AsString ?? ""; _words[s] = i; _wordList.Add(s); }
            for (int b = 0; b < blocks.Count; b++)
            {
                string text = blocks[b].AsString ?? throw new FormatException("Event block is not text"); var r = new ByteReader(Convert.FromBase64String(text)); int tick = 0, first = events.Count;
                while (!r.End)
                {
                    int f = r.Byte(); var e = new SimEvent { Id = events.Count + 1 }; tick += r.Int(); e.Tick = tick; e.Time = tick / (double)SimConstants.TickRate; e.Type = (SimEventType)r.Count(); e.Cause = (CauseKind)r.Byte(); e.Subject = Entity(r); if ((f & 1) != 0) e.Source = Entity(r);
                    if ((f & 2) != 0) e.CauseId = e.Id - r.Int(); if ((f & 4) != 0) e.Position = r.Vec(); if ((f & 8) != 0) e.Value0 = r.Float(); if ((f & 16) != 0) e.Value1 = r.Float(); if ((f & 32) != 0) e.Value2 = r.Float();
                    if ((f & 64) != 0) { int w = (int)r.Count(); if ((uint)w >= (uint)_wordList.Count) throw new FormatException("Event note is missing"); e.Note = _wordList[w]; }
                    events.Add(e);
                }
                if (events.Count - first == Block) _packed.Add(text); else if (b != blocks.Count - 1) throw new FormatException("Event block has the wrong length");
            }
            if (events.Count != n) throw new FormatException("Event log is incomplete"); return events;
        }
        static EntityRef Entity(ByteReader r) { var k = (EntityKind)r.Byte(); int id = r.Int(), sub = r.Int(); return new EntityRef(k, id, sub); }
    }
}
