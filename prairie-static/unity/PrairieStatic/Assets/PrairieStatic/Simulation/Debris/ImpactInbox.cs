using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Reads ICollisionWorld.Impacts exactly once each. The world keeps a report for up to two ticks so that owners ticking before and after the
    /// reporter both see it; this remembers what the previous visit already handled.
    /// </summary>
    internal sealed class ImpactInbox
    {
        ulong[] _seen = new ulong[32], _open = new ulong[32]; int _seenCount, _openCount; IReadOnlyList<ImpactReport> _list;

        public int Open(ICollisionWorld world)
        {
            _list = world?.Impacts; int n = _list?.Count ?? 0; if (_open.Length < n) { Array.Resize(ref _open, n * 2); Array.Resize(ref _seen, n * 2); }
            for (int i = 0; i < n; i++) _open[i] = Key(_list[i]); _openCount = n; return n;
        }
        public bool Take(int index, EntityKind kind, out ImpactReport report)
        {
            report = _list[index]; if (report.Owner.Kind != kind) return false;
            for (int i = 0; i < _seenCount; i++) if (_seen[i] == _open[index]) return false; return true;
        }
        public void Close() { var t = _seen; _seen = _open; _open = t; _seenCount = _openCount; _list = null; }

        static ulong Key(in ImpactReport r)
        {
            uint a = SimRandom.Combine((uint)r.Collider, (uint)BitConverter.SingleToInt32Bits(r.Energy)), b = SimRandom.Combine((uint)BitConverter.SingleToInt32Bits(r.Point.X), (uint)BitConverter.SingleToInt32Bits(r.Point.Z));
            a = SimRandom.Combine(a, (uint)r.Tick); b = SimRandom.Combine(b, (uint)r.CauseEvent); return ((ulong)a << 32) | b;
        }
        public void Save(SaveNode node, string key) { var b = new byte[_seenCount * 8]; Buffer.BlockCopy(_seen, 0, b, 0, b.Length); node.SetBytes(key, b); }
        public void Load(SaveNode node, string key)
        {
            byte[] b = node.GetBytes(key); _seenCount = (b?.Length ?? 0) / 8; if (_seen.Length < _seenCount) { _seen = new ulong[_seenCount * 2]; _open = new ulong[_seenCount * 2]; } if (_seenCount > 0) Buffer.BlockCopy(b, 0, _seen, 0, _seenCount * 8);
        }
    }
}
