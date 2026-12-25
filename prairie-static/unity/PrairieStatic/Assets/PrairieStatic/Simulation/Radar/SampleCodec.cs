using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Packs instrument logs for a save, about 15 bytes a record instead of 56. Readings are already rounded by the instrument, so they fit small whole numbers; any
    /// value that would not come back exactly is stored in full instead.
    /// </summary>
    internal static class SampleCodec
    {
        const int Fields = 7, FullTime = 1 << 7, FullPlace = 1 << 8;
        static readonly float[] Scale = { 10f, 1f, 10f, 0.1f, 10f, 10f, 10f };
        static float Get(in InstrumentSample s, int f) { switch (f) { case 0: return s.WindSpeed; case 1: return s.WindFromDeg; case 2: return s.Gust; case 3: return s.Pressure; case 4: return s.Temperature; case 5: return s.Dewpoint; default: return s.RainRate; } }
        static void Put(ref InstrumentSample s, int f, float v) { switch (f) { case 0: s.WindSpeed = v; break; case 1: s.WindFromDeg = v; break; case 2: s.Gust = v; break; case 3: s.Pressure = v; break; case 4: s.Temperature = v; break; case 5: s.Dewpoint = v; break; default: s.RainRate = v; break; } }
        /// <summary>The same arithmetic the instrument uses to round, so a whole number leads back to the identical float.</summary>
        static float Whole(int n, int f) => f == 3 ? n * 10f : n / Scale[f];

        public static byte[] Pack(IReadOnlyList<InstrumentSample> list, int from = 0)
        {
            int count = Math.Max(0, list.Count - from); var o = new List<byte>(16 + count * 18); Int(o, count); int tick = 0; Vec3 at = default; Span<int> whole = stackalloc int[Fields];
            for (int i = from; i < list.Count; i++)
            {
                InstrumentSample s = list[i]; int head = 0, now = Whole(s.Time * SimConstants.TickRate); if (now / (double)SimConstants.TickRate != s.Time) head |= FullTime; if (i == from || !Same(s.Position, at)) head |= FullPlace;
                for (int f = 0; f < Fields; f++) { float v = Get(s, f); int n = Whole(v * (double)Scale[f]); whole[f] = n; if (n < short.MinValue || n > short.MaxValue || !Same(Whole(n, f), v)) head |= 1 << f; }
                o.Add((byte)head); o.Add((byte)(head >> 8)); o.Add((byte)s.Flags); if ((head & FullTime) != 0) Long(o, BitConverter.DoubleToInt64Bits(s.Time)); else { Int(o, now - tick); tick = now; }
                if ((head & FullPlace) != 0) { at = s.Position; Int(o, Bits(at.X)); Int(o, Bits(at.Y)); Int(o, Bits(at.Z)); }
                for (int f = 0; f < Fields; f++) if ((head & 1 << f) != 0) Int(o, Bits(Get(s, f))); else { o.Add((byte)whole[f]); o.Add((byte)(whole[f] >> 8)); }
            }
            return o.ToArray();
        }

        public static void Unpack(byte[] d, List<InstrumentSample> into)
        {
            into.Clear(); if (d == null || d.Length < 4) return; int p = 0, count = Int(d, ref p), tick = 0; Vec3 at = default;
            for (int i = 0; i < count; i++)
            {
                int head = d[p] | d[p + 1] << 8; var s = new InstrumentSample { Flags = (SampleFlags)d[p + 2] }; p += 3; if ((head & FullTime) != 0) { long l = (uint)Int(d, ref p); l |= (long)Int(d, ref p) << 32; s.Time = BitConverter.Int64BitsToDouble(l); } else { tick += Int(d, ref p); s.Time = tick / (double)SimConstants.TickRate; }
                if ((head & FullPlace) != 0) at = new Vec3(Float(Int(d, ref p)), Float(Int(d, ref p)), Float(Int(d, ref p))); s.Position = at;
                for (int f = 0; f < Fields; f++) if ((head & 1 << f) != 0) Put(ref s, f, Float(Int(d, ref p))); else { Put(ref s, f, Whole((short)(d[p] | d[p + 1] << 8), f)); p += 2; }
                into.Add(s);
            }
        }

        public static void Save(SaveNode n, string key, in InstrumentSample s) { var one = new List<InstrumentSample>(1) { s }; n.Set(key, Convert.ToBase64String(Pack(one))); }
        public static InstrumentSample Load(SaveNode n, string key) { string t = n.GetString(key); if (t == null) return default; var one = new List<InstrumentSample>(1); Unpack(Convert.FromBase64String(t), one); return one.Count > 0 ? one[0] : default; }
        public static void Save(SaveNode n, string key, IReadOnlyList<InstrumentSample> list, int from = 0) => n.Set(key, Convert.ToBase64String(Pack(list, from)));
        public static void Load(SaveNode n, string key, List<InstrumentSample> into) { string t = n.GetString(key); if (t == null) into.Clear(); else Unpack(Convert.FromBase64String(t), into); }

        static int Whole(double v) => v > -2e9 && v < 2e9 ? (int)Math.Round(v) : 0;
        static int Bits(float v) => BitConverter.SingleToInt32Bits(v); static float Float(int b) => BitConverter.Int32BitsToSingle(b);
        /// <summary>Bit for bit, so that a negative zero or a NaN survives too.</summary>
        static bool Same(float a, float b) => Bits(a) == Bits(b); static bool Same(in Vec3 a, in Vec3 b) => Same(a.X, b.X) && Same(a.Y, b.Y) && Same(a.Z, b.Z);
        static void Int(List<byte> o, int v) { o.Add((byte)v); o.Add((byte)(v >> 8)); o.Add((byte)(v >> 16)); o.Add((byte)(v >> 24)); }
        static void Long(List<byte> o, long v) { Int(o, (int)v); Int(o, (int)(v >> 32)); }
        static int Int(byte[] d, ref int p) { int v = d[p] | d[p + 1] << 8 | d[p + 2] << 16 | d[p + 3] << 24; p += 4; return v; }
    }
}
