using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Radar moments travel as 8-bit codes, as they do from real weather radars. Steps are fine where a value carries meaning and coarse where the
    /// estimate itself scatters: 0.5 dB above 10 dBZ and 1 dB below, 0.5 m/s for speed and width, 0.0025 for correlation above 0.9 but 0.08 below
    /// 0.7. The sweep arrays handed to players hold exactly the decoded values, so an archived sweep is identical to the one first shown and
    /// saves stay small. Code 0 always means "no signal" and decodes to NaN.
    /// </summary>
    internal static class RadarCodec
    {
        public const int Products = 4, Z = 0, Rho = 1, V = 2, W = 3;
        const float ZMin = -32f, WStep = 0.5f; const int ZHalf = 44, RhoLow = 9, RhoMid = 29; // codes where the step changes: 10 dBZ, 0.70, 0.90

        /// <summary>Velocity resolution: half a metre per second unless the radar can measure beyond +-63 m/s.</summary>
        public static float VelocityStep(float nyquist) => nyquist <= 63.5f ? 0.5f : nyquist / 126f;

        public static byte EncodeZ(float dbz) => (byte)MathX.Clamp(dbz < 9.75f ? (int)MathF.Floor(dbz - ZMin + 0.5f) + 2 : (int)MathF.Floor((dbz - 10f) * 2f + 0.5f) + ZHalf, 1, 255);
        public static float DecodeZ(byte c) => c == 0 ? float.NaN : c < ZHalf ? c - 2 + ZMin : 10f + (c - ZHalf) * 0.5f;
        public static byte EncodeRho(float rho)
        {
            int c = rho < 0.69f ? (int)MathF.Floor((rho - 0.14f) * 12.5f + 0.5f) + 2 : rho < 0.895f ? (int)MathF.Floor((rho - 0.7f) * 100f + 0.5f) + RhoLow : (int)MathF.Floor((rho - 0.9f) * 400f + 0.5f) + RhoMid; return (byte)MathX.Clamp(c, 2, RhoMid + 40);
        }
        public static float DecodeRho(byte c) => c == 0 ? float.NaN : c < RhoLow ? 0.14f + (c - 2) * 0.08f : c < RhoMid ? 0.7f + (c - RhoLow) * 0.01f : 0.9f + (c - RhoMid) * 0.0025f;
        /// <summary>Rounds toward the unambiguous interval so a stored speed never exceeds the Nyquist velocity.</summary>
        public static byte EncodeV(float v, float step, float nyquist)
        {
            int limit = Math.Min(127, (int)MathF.Floor(nyquist / step + 1e-3f)); return (byte)(128 + MathX.Clamp((int)MathF.Floor(v / step + 0.5f), -limit, limit));
        }
        public static float DecodeV(byte c, float step) => c == 0 ? float.NaN : (c - 128) * step;
        public static byte EncodeW(float w) => (byte)MathX.Clamp((int)MathF.Floor(w / WStep + 0.5f) + 1, 1, 255);
        public static float DecodeW(byte c) => c == 0 ? float.NaN : (c - 1) * WStep;
    }

    /// <summary>
    /// Lossless packing of coded rays. Presence is run-length coded, values are predicted from the gates before and the remainder is Rice
    /// coded, which costs a little over one byte per echo gate instead of 16 in memory. Each ray starts on a byte so a half-finished sweep can be
    /// saved and appended to later. Pure integer arithmetic: the same bytes on every platform.
    /// </summary>
    internal sealed class RadarPacker
    {
        const int Escape = 12;
        byte[] _buffer = new byte[1 << 15]; int _length; ulong _acc; int _fill;
        public int Length => _length;
        public void Clear() { _length = 0; _acc = 0; _fill = 0; }
        public byte[] ToArray() { var a = new byte[_length]; Buffer.BlockCopy(_buffer, 0, a, 0, _length); return a; }
        public void Restore(byte[] data) { Clear(); if (data == null) return; Reserve(data.Length); Buffer.BlockCopy(data, 0, _buffer, 0, data.Length); _length = data.Length; }

        void Reserve(int more) { if (_length + more <= _buffer.Length) return; var b = new byte[Math.Max(_buffer.Length * 2, _length + more)]; Buffer.BlockCopy(_buffer, 0, b, 0, _length); _buffer = b; }
        void Put(uint value, int bits) { _acc |= (ulong)value << _fill; _fill += bits; while (_fill >= 8) { _buffer[_length++] = (byte)_acc; _acc >>= 8; _fill -= 8; } }

        /// <summary>codes holds RadarCodec.Products blocks of <paramref name="gates"/> codes in Z, Rho, V, W order.</summary>
        public void AppendRay(byte[] codes, int gates)
        {
            Reserve(gates * RadarCodec.Products * 3 + 64); // worst case is under 22 bits per value plus the presence runs
            for (int p = 0; p < RadarCodec.Products; p++)
            {
                int at = p * gates; bool same = p > 0;
                if (p > 0) { for (int g = 0; g < gates; g++) if ((codes[at + g] == 0) != (codes[at - gates + g] == 0)) { same = false; break; } Put(same ? 1u : 0u, 1); }
                if (!same) PutRuns(codes, at, gates);
                PutValues(codes, at, gates);
            }
            if (_fill > 0) { _buffer[_length++] = (byte)_acc; _acc = 0; _fill = 0; }
        }
        void PutRuns(byte[] codes, int at, int gates)
        {
            int g = 0; bool present = false;
            while (g < gates)
            {
                int s = g; while (g < gates && (codes[at + g] != 0) == present) g++;
                uint n = (uint)(g - s) + 1; int width = 0; while ((n >> (width + 1)) != 0) width++;
                Put(1u << width, width + 1); if (width > 0) Put(n & ((1u << width) - 1u), width); present = !present;
            }
        }
        void PutValues(byte[] codes, int at, int gates)
        {
            int mean = -1, sum = 8, count = 2;
            for (int g = 0; g < gates; g++)
            {
                int c = codes[at + g]; if (c == 0) continue; if (mean < 0) { Put((uint)c, 8); mean = c << 4; continue; }
                int r = c - Predict(mean); mean = Follow(mean, c); uint z = (uint)((r << 1) ^ (r >> 31)); int k = Parameter(sum, count); uint q = z >> k;
                if (q < Escape) { Put((1u << (int)q) - 1u, (int)q + 1); if (k > 0) Put(z & ((1u << k) - 1u), k); } else { Put((1u << Escape) - 1u, Escape); Put(z, 9); }
                sum += (int)z; if (++count == 32) { sum >>= 1; count >>= 1; }
            }
        }
        // A gate is predicted from a running mean (4 fractional bits) that forgets over about three gates: noise is averaged out, edges are followed.
        static int Predict(int mean) => (mean + 8) >> 4;
        static int Follow(int mean, int c) => mean + ((((c << 4) - mean) * 3) >> 3);
        static int Parameter(int sum, int count) { int k = 0; while (k < 8 && (count << k) < sum) k++; return k; }

        /// <summary>Reads rays back in the order they were appended. Damaged input yields empty gates, never an exception.</summary>
        public struct Reader
        {
            readonly byte[] _data; int _at; ulong _acc; int _fill;
            public Reader(byte[] data) { _data = data; _at = 0; _acc = 0; _fill = 0; }
            uint Get(int bits)
            {
                while (_fill < bits) { ulong b = _at < _data.Length ? _data[_at] : 0u; _at++; _acc |= b << _fill; _fill += 8; }
                uint v = (uint)(_acc & ((1ul << bits) - 1ul)); _acc >>= bits; _fill -= bits; return v;
            }
            public void ReadRay(byte[] codes, int gates)
            {
                _acc = 0; _fill = 0; Array.Clear(codes, 0, gates * RadarCodec.Products); if (_data == null || _at >= _data.Length) return;
                for (int p = 0; p < RadarCodec.Products; p++)
                {
                    int at = p * gates;
                    if (p > 0 && Get(1) == 1u) { for (int g = 0; g < gates; g++) codes[at + g] = codes[at - gates + g] != 0 ? (byte)1 : (byte)0; } else GetRuns(codes, at, gates);
                    GetValues(codes, at, gates);
                }
            }
            void GetRuns(byte[] codes, int at, int gates)
            {
                int g = 0; bool present = false;
                while (g < gates)
                {
                    int width = 0; while (width < 24 && Get(1) == 0u) width++;
                    int n = (int)((1u << width) | (width > 0 ? Get(width) : 0u)) - 1; int end = Math.Min(gates, g + n); if (width >= 24) return;
                    if (present) for (int i = g; i < end; i++) codes[at + i] = 1; g = end; present = !present;
                }
            }
            void GetValues(byte[] codes, int at, int gates)
            {
                int mean = -1, sum = 8, count = 2;
                for (int g = 0; g < gates; g++)
                {
                    if (codes[at + g] == 0) continue; if (mean < 0) { int first = (int)Get(8); codes[at + g] = (byte)first; mean = first << 4; continue; }
                    int k = Parameter(sum, count), q = 0; while (q < Escape && Get(1) == 1u) q++;
                    uint z = q < Escape ? ((uint)q << k) | (k > 0 ? Get(k) : 0u) : Get(9);
                    int c = (Predict(mean) + ((int)(z >> 1) ^ -(int)(z & 1u))) & 0xFF; codes[at + g] = (byte)c; mean = Follow(mean, c);
                    sum += (int)z; if (++count == 32) { sum >>= 1; count >>= 1; }
                }
            }
        }
    }
}
