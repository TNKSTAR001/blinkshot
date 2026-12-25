using System;

namespace PrairieStatic.Sim
{
    /// <summary>Storm history, two snapshots a second from t = 0 to just past the clock. Append only; entries never change once written, so reading them is safe from any thread.</summary>
    internal sealed class StormArchive
    {
        /// <summary>Model steps between entries, and the time between them.</summary>
        public const int StepsPerEntry = 5; public const float Interval = StepsPerEntry * StormCellModel.Dt;
        CellSnapshot[] _cells; int[] _start; int _entries, _used;

        public StormArchive(double expectedSeconds, int expectedCells)
        {
            // Sized for the planned session so ordinary play never grows it; an unusually long one grows in large, rare steps.
            double seconds = expectedSeconds > 0 && !double.IsInfinity(expectedSeconds) ? Math.Min(expectedSeconds + 60, 3600) : 1200; int entries = (int)(seconds / Interval) + 8; _start = new int[entries + 1]; _cells = new CellSnapshot[entries * Math.Max(1, expectedCells)];
        }
        public int Entries => _entries; public double LastTime => (_entries - 1) * (double)Interval;

        public void Add(CellSnapshot[] cells, int count)
        {
            if (_entries + 1 >= _start.Length) Array.Resize(ref _start, _start.Length + _start.Length / 2 + 16); if (_used + count > _cells.Length) Array.Resize(ref _cells, Math.Max(_used + count, _cells.Length + _cells.Length / 2 + 16));
            Array.Copy(cells, 0, _cells, _used, count); _used += count; _entries++; _start[_entries] = _used;
        }
        /// <summary>Takes back the newest entry. Only used while restoring a save, before anyone reads.</summary>
        public void RemoveLast() { if (_entries > 0) { _entries--; _used = _start[_entries]; } }

        /// <summary>Entry at or before a time, and how far the time lies toward the next one, 0..1. Times outside the record give its first or last entry.</summary>
        public int Find(double time, out float t)
        {
            t = 0f; double e = time / Interval; if (!(e > 0.0)) return 0; if (e >= _entries - 1) return _entries - 1; int i = (int)e; t = (float)(e - i); return i;
        }
        public int CountAt(int entry) => _start[entry + 1] - _start[entry];
        /// <summary>One storm of an entry, moved on by the fraction t toward the next entry. A storm missing from the next entry had already faded to nothing.</summary>
        public void Read(int entry, int index, float t, out CellSnapshot s)
        {
            ref readonly CellSnapshot a = ref _cells[_start[entry] + index]; if (t > 0f && entry + 1 < _entries) for (int i = _start[entry + 1]; i < _start[entry + 2]; i++) if (_cells[i].S.Id == a.S.Id) { CellSnapshot.Lerp(a, _cells[i], t, Interval, out s); return; } s = a;
        }
    }
}
