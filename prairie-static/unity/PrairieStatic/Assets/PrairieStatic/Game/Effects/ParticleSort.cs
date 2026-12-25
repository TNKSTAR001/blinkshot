using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>Back-to-front order for a few thousand things in two linear passes. Depth is kept to 16 bits on a logarithmic scale, finer than any two puffs can be told apart.</summary>
    public sealed class ParticleSort
    {
        readonly ushort[] _keys; readonly int[] _order, _spare; readonly int[] _low = new int[257], _high = new int[257]; int _count;
        public ParticleSort(int capacity) { _keys = new ushort[capacity]; _order = new int[capacity]; _spare = new int[capacity]; }

        public int Count => _count;
        public int this[int i] => _order[i];
        public void Clear() => _count = 0;

        /// <summary>Adds item number id at a distance along the view, m. Items at or behind the eye come last.</summary>
        public void Add(int id, float depth) { if (_count >= _order.Length) return; _keys[id] = Key(depth); _order[_count++] = id; }

        /// <summary>Far things get small keys. 24 steps per percent of distance up to 60 km.</summary>
        static ushort Key(float depth) { float k = 65535f - Mathf.Log(1f + Mathf.Max(0f, depth)) * 5950f; return k <= 0f ? (ushort)0 : (ushort)k; }

        public void Run()
        {
            System.Array.Clear(_low, 0, 257); System.Array.Clear(_high, 0, 257);
            for (int i = 0; i < _count; i++) { ushort k = _keys[_order[i]]; _low[(k & 255) + 1]++; _high[(k >> 8) + 1]++; }
            for (int i = 0; i < 256; i++) { _low[i + 1] += _low[i]; _high[i + 1] += _high[i]; }
            for (int i = 0; i < _count; i++) { int id = _order[i]; _spare[_low[_keys[id] & 255]++] = id; }
            for (int i = 0; i < _count; i++) { int id = _spare[i]; _order[_high[_keys[id] >> 8]++] = id; }
        }
    }
}
