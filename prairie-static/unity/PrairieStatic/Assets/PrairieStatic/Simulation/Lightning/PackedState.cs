using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Writes saved tables as little-endian bytes. A fire has thousands of small records and a storm hundreds of flashes; as packed columns
    /// they cost a fraction of the same data spelled out in JSON, and floats come back bit for bit.
    /// </summary>
    internal sealed class PackWriter
    {
        byte[] _b = new byte[4096]; int _n;
        void Room(int k) { if (_n + k > _b.Length) Array.Resize(ref _b, Math.Max(_b.Length * 2, _n + k)); }
        public void Byte(byte v) { Room(1); _b[_n++] = v; }
        public void Bool(bool v) => Byte(v ? (byte)1 : (byte)0);
        public void UInt(uint v) { Room(4); _b[_n] = (byte)v; _b[_n + 1] = (byte)(v >> 8); _b[_n + 2] = (byte)(v >> 16); _b[_n + 3] = (byte)(v >> 24); _n += 4; }
        public void Int(int v) => UInt(unchecked((uint)v));
        public void Float(float v) => Int(BitConverter.SingleToInt32Bits(v));
        public void Double(double v) { ulong u = unchecked((ulong)BitConverter.DoubleToInt64Bits(v)); UInt((uint)u); UInt((uint)(u >> 32)); }
        public void Vec(Vec3 v) { Float(v.X); Float(v.Y); Float(v.Z); }
        public void Entity(EntityRef e) { Byte((byte)e.Kind); Int(e.Id); Int(e.Sub); }
        public void Floats(float[] a, int start, int count) { for (int i = 0; i < count; i++) Float(a[start + i]); }
        public byte[] ToArray() { var r = new byte[_n]; Buffer.BlockCopy(_b, 0, r, 0, _n); return r; }
    }

    /// <summary>Reads what PackWriter wrote. Running past the end means a damaged save and throws, so the caller can fall back.</summary>
    internal sealed class PackReader
    {
        readonly byte[] _b; int _n;
        public PackReader(byte[] data) { _b = data ?? Array.Empty<byte>(); }
        public bool AtEnd => _n >= _b.Length;
        public byte Byte() { if (_n >= _b.Length) throw new FormatException("Saved table ends early"); return _b[_n++]; }
        public bool Bool() => Byte() != 0;
        public uint UInt() { uint a = Byte(), b = Byte(), c = Byte(), d = Byte(); return a | b << 8 | c << 16 | d << 24; }
        public int Int() => unchecked((int)UInt());
        public float Float() => BitConverter.Int32BitsToSingle(Int());
        public double Double() { ulong lo = UInt(), hi = UInt(); return BitConverter.Int64BitsToDouble(unchecked((long)(lo | hi << 32))); }
        public Vec3 Vec() { float x = Float(), y = Float(), z = Float(); return new Vec3(x, y, z); }
        public EntityRef Entity() { var k = (EntityKind)Byte(); int id = Int(), sub = Int(); return new EntityRef(k, id, sub); }
        public void Floats(float[] a, int start, int count) { for (int i = 0; i < count; i++) a[start + i] = Float(); }
    }
}
