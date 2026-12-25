using System;
using System.Collections.Generic;

namespace PrairieStatic.Runner
{
    /// <summary>Enabled shader keywords. The version lets a pass keep its chosen variant until something changes.</summary>
    internal sealed class KeywordSet
    {
        readonly List<string> names = new List<string>();
        public int Version { get; private set; }
        public int Count => names.Count;
        public bool Contains(string k) { for (int i = 0; i < names.Count; i++) if (names[i] == k) return true; return false; }
        public void Enable(string k) { if (string.IsNullOrEmpty(k)) throw new ArgumentException("Keyword must not be empty."); if (Contains(k)) return; names.Add(k); Version++; }
        public void Disable(string k) { if (names.Remove(k)) Version++; }
        public void Clear() { if (names.Count == 0) return; names.Clear(); Version++; }
        public string[] ToArray() => names.ToArray();
        public void Set(IEnumerable<string> all) { names.Clear(); if (all != null) foreach (string k in all) if (!string.IsNullOrEmpty(k) && !names.Contains(k)) names.Add(k); Version++; }
    }
}
