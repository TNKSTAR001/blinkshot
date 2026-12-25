using System;
using System.Collections;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Growable array of structs that owners edit in place and everyone else sees as a read-only list. Grows by doubling, never shrinks.</summary>
    internal sealed class PoolList<T> : IReadOnlyList<T> where T : struct
    {
        public T[] Items; public int Count { get; private set; }
        public PoolList(int capacity) { Items = new T[Math.Max(4, capacity)]; }
        T IReadOnlyList<T>.this[int index] => (uint)index < (uint)Count ? Items[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public int Add(in T value) { if (Count == Items.Length) Array.Resize(ref Items, Count * 2); Items[Count] = value; return Count++; }
        /// <summary>Moves the last element into the gap. Order changes, but always the same way.</summary>
        public void RemoveSwap(int index) { Count--; if (index != Count) Items[index] = Items[Count]; Items[Count] = default; }
        public void Clear() { Array.Clear(Items, 0, Count); Count = 0; }
        public IEnumerator<T> GetEnumerator() { for (int i = 0; i < Count; i++) yield return Items[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
