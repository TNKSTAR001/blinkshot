using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace PrairieStatic.Runner.Host
{
    /// <summary>Writes eight-bit RGB pictures. Rows are filtered by the simplest rule that works well: whichever of "as is", "left" and "above" leaves the smallest numbers.</summary>
    public static class Png
    {
        /// <summary>rgba: rows from the top, four bytes per pixel; the fourth is dropped.</summary>
        public static void Write(string path, byte[] rgba, int width, int height)
        {
            int row = width * 3; var raw = new byte[height * (row + 1)]; var now = new byte[row]; var above = new byte[row]; var tries = new[] { new byte[row], new byte[row], new byte[row] };
            for (int y = 0; y < height; y++)
            {
                int from = y * width * 4; for (int x = 0; x < width; x++) { now[x * 3] = rgba[from + x * 4]; now[x * 3 + 1] = rgba[from + x * 4 + 1]; now[x * 3 + 2] = rgba[from + x * 4 + 2]; }
                int best = 0; long least = long.MaxValue;
                for (int f = 0; f < 3; f++) { long sum = 0; byte[] t = tries[f]; for (int i = 0; i < row; i++) { byte v = (byte)(now[i] - (f == 1 ? i >= 3 ? now[i - 3] : 0 : f == 2 ? above[i] : 0)); t[i] = v; sum += v < 128 ? v : 256 - v; } if (sum < least) { least = sum; best = f; } }
                raw[y * (row + 1)] = (byte)best; Buffer.BlockCopy(tries[best], 0, raw, y * (row + 1) + 1, row); byte[] swap = above; above = now; now = swap;
            }
            using (var f = File.Create(path + ".part"))
            {
                f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }); var head = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(head, width); BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height); head[8] = 8; head[9] = 2; Chunk(f, "IHDR", head, 13); Chunk(f, "sRGB", new byte[1], 1);
                var packed = new MemoryStream(); using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length); Chunk(f, "IDAT", packed.GetBuffer(), (int)packed.Length); Chunk(f, "IEND", new byte[0], 0);
            }
            File.Move(path + ".part", path, true);
        }

        static void Chunk(Stream s, string kind, byte[] data, int length)
        {
            var n = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(n, length); s.Write(n); byte[] k = Encoding.ASCII.GetBytes(kind); s.Write(k); s.Write(data, 0, length); uint c = Crc(Crc(0xffffffffu, k, 4), data, length) ^ 0xffffffffu; BinaryPrimitives.WriteUInt32BigEndian(n, c); s.Write(n);
        }
        static readonly uint[] Table = MakeTable();
        static uint[] MakeTable() { var t = new uint[256]; for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1; t[i] = c; } return t; }
        static uint Crc(uint c, byte[] b, int n) { for (int i = 0; i < n; i++) c = Table[(c ^ b[i]) & 255] ^ (c >> 8); return c; }
    }
}
