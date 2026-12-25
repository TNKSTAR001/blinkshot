using System;
using System.Text;

namespace PrairieStatic.Sim
{
    /// <summary>Reads what ByteWriter wrote. Running past the end throws FormatException, so a damaged block sends the caller to the previous save instead of crashing.</summary>
    internal sealed class ByteReader
    {
        readonly byte[] _b; int _n;
        public ByteReader(byte[] data) { _b = data ?? throw new FormatException("Missing block"); }
        public bool End => _n >= _b.Length;

        public byte Byte() => _n < _b.Length ? _b[_n++] : throw new FormatException("Block ends early");
        public bool Bool() => Byte() != 0;
        public uint Bits() { if (_n + 4 > _b.Length) throw new FormatException("Block ends early"); uint v = _b[_n] | (uint)_b[_n + 1] << 8 | (uint)_b[_n + 2] << 16 | (uint)_b[_n + 3] << 24; _n += 4; return v; }
        public float Float() => BitConverter.Int32BitsToSingle(unchecked((int)Bits()));
        public double Double() { ulong lo = Bits(), hi = Bits(); return BitConverter.Int64BitsToDouble(unchecked((long)(lo | hi << 32))); }
        public Vec3 Vec() { float x = Float(), y = Float(), z = Float(); return new Vec3(x, y, z); }
        public uint Count() { uint v = 0; int shift = 0; while (true) { byte b = Byte(); v |= (uint)(b & 0x7F) << shift; if ((b & 0x80) == 0) return v; shift += 7; if (shift > 28) throw new FormatException("Bad count"); } }
        public int Int() { uint u = Count(); return unchecked((int)(u >> 1) ^ -(int)(u & 1)); }
        public string Text()
        {
            uint n = Count(); if (n == 0) return null; n--; if (n > (uint)(_b.Length - _n)) throw new FormatException("Block ends early"); string s = Encoding.UTF8.GetString(_b, _n, (int)n); _n += (int)n; return s;
        }
    }
}
