using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Lossless packing of a GroundDamageMap for saves. Plain run lengths fail on this data: the four channels are interleaved and a lodged
    /// field is a smooth, slightly noisy picture. So the map is stored tile by tile, untouched tiles cost one bit, and every channel of a
    /// touched tile is predicted from its neighbours with the remainder Rice coded. A mile of tornado track comes to a few hundred kilobytes
    /// instead of sixteen megabytes, and packing cost grows with the damage, not with the map.
    /// </summary>
    public static class GroundMapCodec
    {
        public const int Tile = 64;
        const byte Version = 1;
        const int EscapeRun = 15; // that many one-bits announce a raw byte
        static int ChannelAt(int i) => i == 0 ? 0 : i == 1 ? 2 : i == 2 ? 3 : 1; // direction last: it is only stored where something is lodged

        /// <param name="touched">One flag per tile, row-major; a false flag promises that every byte of the tile is zero.</param>
        public static byte[] Pack(byte[] data, int width, int height, bool[] touched)
        {
            var w = new BitWriter(4096); w.Write(Version, 8); w.Write((uint)width, 16); w.Write((uint)height, 16);
            int tx = (width + Tile - 1) / Tile, tz = (height + Tile - 1) / Tile; var residual = new byte[Tile * Tile];
            for (int z = 0; z < tz; z++)
                for (int x = 0; x < tx; x++)
                {
                    bool on = touched == null || touched[z * tx + x]; w.Write(on ? 1u : 0u, 1); if (!on) continue;
                    int x0 = x * Tile, z0 = z * Tile, nx = Math.Min(Tile, width - x0), nz = Math.Min(Tile, height - z0);
                    for (int c = 0; c < 4; c++) PackChannel(w, data, width, x0, z0, nx, nz, ChannelAt(c), residual);
                }
            return w.ToArray();
        }

        /// <summary>Restores into an existing array of the same size. Tiles that were not stored are cleared. Throws FormatException on damage.</summary>
        public static void Unpack(byte[] packed, byte[] data, int width, int height, bool[] touched)
        {
            var r = new BitReader(packed); if (r.Read(8) != Version) throw new FormatException("Unknown ground map version");
            if (r.Read(16) != (uint)width || r.Read(16) != (uint)height) throw new FormatException("Ground map size differs from the district");
            Array.Clear(data, 0, data.Length); int tx = (width + Tile - 1) / Tile, tz = (height + Tile - 1) / Tile;
            for (int z = 0; z < tz; z++)
                for (int x = 0; x < tx; x++)
                {
                    bool on = r.Read(1) != 0; if (touched != null) touched[z * tx + x] = on; if (!on) continue;
                    int x0 = x * Tile, z0 = z * Tile, nx = Math.Min(Tile, width - x0), nz = Math.Min(Tile, height - z0);
                    for (int c = 0; c < 4; c++) UnpackChannel(r, data, width, x0, z0, nx, nz, ChannelAt(c));
                }
        }

        // Channel modes: 0 all zero, 1 one value, 2 coded, 3 coded direction including cells that are not lodged.
        static void PackChannel(BitWriter w, byte[] d, int width, int x0, int z0, int nx, int nz, int ch, byte[] residual)
        {
            int first = d[(z0 * width + x0) * 4 + ch]; bool constant = true, stray = false;
            for (int z = 0; z < nz; z++)
            {
                int o = ((z0 + z) * width + x0) * 4 + ch;
                for (int x = 0; x < nx; x++, o += 4) { if (d[o] != first) constant = false; if (ch == 1 && d[o] != 0 && d[o - 1] == 0) stray = true; }
            }
            if (constant) { if (first == 0) { w.Write(0, 2); return; } w.Write(1, 2); w.Write((uint)first, 8); return; }
            bool lodgedOnly = ch == 1 && !stray; int n = 0, sum = 0, last = 0;
            for (int z = 0; z < nz; z++)
            {
                int o = ((z0 + z) * width + x0) * 4 + ch;
                for (int x = 0; x < nx; x++, o += 4)
                {
                    if (lodgedOnly && d[o - 1] == 0) continue;
                    int e = (sbyte)(byte)(d[o] - Predict(d, o, x, z, width, lodgedOnly, last)), m = e >= 0 ? e * 2 : -e * 2 - 1; last = d[o]; residual[n++] = (byte)m; sum += m;
                }
            }
            int k = 0, best = int.MaxValue; for (int i = 0; i < 8; i++) { int cost = (sum >> i) + n * (1 + i); if (cost < best) { best = cost; k = i; } }
            w.Write(stray ? 3u : 2u, 2); w.Write((uint)k, 3);
            for (int i = 0; i < n; i++)
            {
                uint m = residual[i], q = m >> k;
                if (q >= EscapeRun) { w.Write((1u << EscapeRun) - 1, EscapeRun); w.Write(m, 8); }
                else { w.Write((1u << (int)q) - 1, (int)q + 1); if (k > 0) w.Write(m & ((1u << k) - 1), k); }
            }
        }

        static void UnpackChannel(BitReader r, byte[] d, int width, int x0, int z0, int nx, int nz, int ch)
        {
            uint mode = r.Read(2); if (mode == 0) return; if (mode == 3 && ch != 1) throw new FormatException("Bad ground map channel");
            uint value = mode == 1 ? r.Read(8) : 0; int k = mode >= 2 ? (int)r.Read(3) : 0, last = 0; bool lodgedOnly = ch == 1 && mode == 2;
            for (int z = 0; z < nz; z++)
            {
                int o = ((z0 + z) * width + x0) * 4 + ch;
                for (int x = 0; x < nx; x++, o += 4)
                {
                    if (mode == 1) { d[o] = (byte)value; continue; }
                    if (lodgedOnly && d[o - 1] == 0) continue;
                    uint q = 0; while (q < EscapeRun && r.Read(1) != 0) q++;
                    uint m = q >= EscapeRun ? r.Read(8) : (q << k) | (k > 0 ? r.Read(k) : 0u);
                    int e = (m & 1) == 0 ? (int)(m >> 1) : -(int)((m + 1) >> 1), v = (byte)(Predict(d, o, x, z, width, lodgedOnly, last) + e); d[o] = (byte)v; last = v;
                }
            }
        }

        /// <summary>Uses only bytes already coded. Direction wraps, so it averages the short way round between lodged neighbours.</summary>
        static int Predict(byte[] d, int o, int x, int z, int width, bool lodgedOnly, int last)
        {
            int stride = width * 4;
            if (lodgedOnly)
            {
                bool left = x > 0 && d[o - 5] != 0, up = z > 0 && d[o - stride - 1] != 0;
                if (left && up) return (byte)(d[o - 4] + (sbyte)(byte)(d[o - stride] - d[o - 4]) / 2);
                return left ? d[o - 4] : up ? d[o - stride] : last;
            }
            if (x == 0) return z == 0 ? 0 : d[o - stride]; if (z == 0) return d[o - 4];
            int a = d[o - 4], b = d[o - stride], c = d[o - stride - 4], hi = Math.Max(a, b), lo = Math.Min(a, b);
            return c >= hi ? lo : c <= lo ? hi : a + b - c; // median edge detector
        }

        sealed class BitWriter
        {
            byte[] _b; int _n; ulong _acc; int _bits;
            public BitWriter(int capacity) { _b = new byte[capacity]; }
            public void Write(uint v, int bits)
            {
                _acc |= (ulong)v << _bits; _bits += bits;
                while (_bits >= 8) { if (_n == _b.Length) Array.Resize(ref _b, _n * 2); _b[_n++] = (byte)_acc; _acc >>= 8; _bits -= 8; }
            }
            public byte[] ToArray() { if (_bits > 0) Write(0, 8 - _bits); var r = new byte[_n]; Buffer.BlockCopy(_b, 0, r, 0, _n); return r; }
        }

        sealed class BitReader
        {
            readonly byte[] _b; int _i; ulong _acc; int _bits;
            public BitReader(byte[] b) { _b = b; }
            public uint Read(int bits)
            {
                while (_bits < bits) { if (_i >= _b.Length) throw new FormatException("Ground map ends early"); _acc |= (ulong)_b[_i++] << _bits; _bits += 8; }
                uint v = (uint)(_acc & ((1UL << bits) - 1)); _acc >>= bits; _bits -= bits; return v;
            }
        }
    }
}
