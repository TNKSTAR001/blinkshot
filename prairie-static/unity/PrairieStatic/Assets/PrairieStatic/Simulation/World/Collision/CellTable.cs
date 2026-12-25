using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// Which shapes stand in each 8 m square, as a hash of chains so that empty country costs nothing. Reading it changes nothing, so any
    /// number of threads may look things up between ticks.
    /// </summary>
    public sealed class CellTable
    {
        public const float Size = 8f; const int Buckets = 1 << 13;
        readonly int[] _head = new int[Buckets]; int[] _next = new int[2048], _item = new int[2048], _x = new int[2048], _z = new int[2048]; int _free = -1, _used;

        public CellTable() { Array.Fill(_head, -1); }

        public static int Cell(float v) => (int)MathF.Floor(MathX.Clamp(v, -4e6f, 4e6f) * (1f / Size));
        static int Bucket(int x, int z) => (int)(((unchecked((uint)x * 73856093u) ^ unchecked((uint)z * 19349663u)) * 2654435769u) >> 19);

        /// <summary>First entry of a square, or -1. Follow with Next.</summary>
        public int First(int x, int z) => Skip(_head[Bucket(x, z)], x, z);
        public int Next(int node, int x, int z) => Skip(_next[node], x, z);
        int Skip(int n, int x, int z) { while (n >= 0 && (_x[n] != x || _z[n] != z)) n = _next[n]; return n; }
        public int Item(int node) => _item[node];

        public void Add(int item, int x, int z)
        {
            int n; if (_free >= 0) { n = _free; _free = _next[n]; } else { if (_used == _next.Length) { int size = _used * 2; Array.Resize(ref _next, size); Array.Resize(ref _item, size); Array.Resize(ref _x, size); Array.Resize(ref _z, size); } n = _used++; }
            int b = Bucket(x, z); _item[n] = item; _x[n] = x; _z[n] = z; _next[n] = _head[b]; _head[b] = n;
        }
        public void Remove(int item, int x, int z)
        {
            int b = Bucket(x, z), before = -1; for (int n = _head[b]; n >= 0; before = n, n = _next[n]) { if (_item[n] != item || _x[n] != x || _z[n] != z) continue; if (before < 0) _head[b] = _next[n]; else _next[before] = _next[n]; _next[n] = _free; _free = n; return; }
        }
    }
}
