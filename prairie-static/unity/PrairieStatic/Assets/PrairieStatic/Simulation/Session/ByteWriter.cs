using System;
using System.Text;

namespace PrairieStatic.Sim
{
    /// <summary>Growing byte buffer for the long logs of a save (events, commands, route), which would be ten times as large as JSON numbers. Little-endian on every platform.</summary>
    internal sealed class ByteWriter
    {
        byte[] _b; int _n;
        public ByteWriter(int capacity = 256) { _b = new byte[Math.Max(16, capacity)]; }
        public int Length => _n;
        public void Clear() { _n = 0; }
        public byte[] ToArray() { var r = new byte[_n]; Buffer.BlockCopy(_b, 0, r, 0, _n); return r; }

        void Room(int more) { if (_n + more > _b.Length) Array.Resize(ref _b, Math.Max(_b.Length * 2, _n + more)); }
        public void Byte(byte v) { Room(1); _b[_n++] = v; }
        public void Bool(bool v) => Byte(v ? (byte)1 : (byte)0);
        public void Bits(uint v) { Room(4); _b[_n++] = (byte)v; _b[_n++] = (byte)(v >> 8); _b[_n++] = (byte)(v >> 16); _b[_n++] = (byte)(v >> 24); }
        public void Float(float v) => Bits(unchecked((uint)BitConverter.SingleToInt32Bits(v)));
        public void Double(double v) { ulong u = unchecked((ulong)BitConverter.DoubleToInt64Bits(v)); Bits((uint)u); Bits((uint)(u >> 32)); }
        public void Vec(Vec3 v) { Float(v.X); Float(v.Y); Float(v.Z); }
        /// <summary>Seven bits per byte: small counts take one byte.</summary>
        public void Count(uint v) { Room(5); while (v >= 0x80) { _b[_n++] = (byte)(v | 0x80); v >>= 7; } _b[_n++] = (byte)v; }
        /// <summary>Signed variant; small magnitudes of either sign stay short.</summary>
        public void Int(int v) => Count(unchecked((uint)((v << 1) ^ (v >> 31))));
        public void Text(string s)
        {
            if (s == null) { Count(0); return; } int n = Encoding.UTF8.GetByteCount(s); Count((uint)n + 1); Room(n); _n += Encoding.UTF8.GetBytes(s, 0, s.Length, _b, _n);
        }
    }
}
