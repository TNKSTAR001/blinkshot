using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One pass over a vortex's state that either writes it to a save node or reads it back. Using the same code for both
    /// directions means a field cannot be saved and then forgotten on load. Fields are stored by name, and a missing name leaves
    /// the current value, so later versions can add state without breaking old saves.
    /// </summary>
    internal sealed class VortexStateIo
    {
        readonly SaveNode _node; readonly bool _writing;
        VortexStateIo(SaveNode node, bool writing) { _node = node; _writing = writing; }
        public static VortexStateIo Writer(SaveNode node) => new VortexStateIo(node, true);
        public static VortexStateIo Reader(SaveNode node) => new VortexStateIo(node, false);
        public bool Writing => _writing;

        public void Sync(string key, ref float v) { if (_writing) _node.Set(key, v); else v = _node.GetFloat(key, v); }
        public void Sync(string key, ref double v) { if (_writing) _node.Set(key, v); else v = _node.GetDouble(key, v); }
        public void Sync(string key, ref int v) { if (_writing) _node.Set(key, v); else v = _node.GetInt(key, v); }
        public void Sync(string key, ref bool v) { if (_writing) _node.Set(key, v); else v = _node.GetBool(key, v); }
        public void Sync(string key, ref uint v) { if (_writing) _node.Set(key, (double)v); else v = (uint)_node.GetDouble(key, v); }
        public void Sync(string key, ref Vec2 v) { if (_writing) _node.Set(key, v); else v = _node.GetVec2(key, v); }
        public void Sync(string key, SimRandom rng) { if (_writing) _node.Set(key, rng); else _node.GetRandom(key, rng); }
        public void Sync(string key, ref VortexKind v) { int i = (int)v; Sync(key, ref i); v = (VortexKind)i; }
        public void Sync(string key, ref VortexStage v) { int i = (int)v; Sync(key, ref i); v = (VortexStage)i; }

        /// <summary>First <paramref name="count"/> entries, bit for bit.</summary>
        public void Sync(string key, float[] v, int count)
        {
            if (_writing) { var b = new byte[count * 4]; Buffer.BlockCopy(v, 0, b, 0, b.Length); _node.SetBytes(key, b); return; }
            byte[] from = _node.GetBytes(key); if (from != null) Buffer.BlockCopy(from, 0, v, 0, Math.Min(from.Length, v.Length * 4));
        }
        public void Sync(string key, double[] v, int count)
        {
            if (_writing) { var b = new byte[count * 8]; Buffer.BlockCopy(v, 0, b, 0, b.Length); _node.SetBytes(key, b); return; }
            byte[] from = _node.GetBytes(key); if (from != null) Buffer.BlockCopy(from, 0, v, 0, Math.Min(from.Length, v.Length * 8));
        }
        public void Sync(string key, VortexDrift[] v)
        {
            for (int i = 0; i < v.Length; i++) v[i].Sync(this, key + i);
        }
    }
}
