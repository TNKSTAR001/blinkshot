using System;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>Channel count, rate and length read straight from the Ogg pages, so loading a clip costs microseconds and decoding can wait.</summary>
    public static class OggInfo
    {
        public static bool Read(ReadOnlySpan<byte> d, out int channels, out int rate, out long frames)
        {
            channels = rate = 0; frames = 0;
            if (d.Length < 60 || d[0] != 'O' || d[1] != 'g' || d[2] != 'g' || d[3] != 'S') return false;
            int body = 27 + d[26]; if (body + 30 > d.Length) return false;
            var id = d.Slice(body);
            if (id[0] != 1 || id[1] != 'v' || id[2] != 'o' || id[3] != 'r' || id[4] != 'b' || id[5] != 'i' || id[6] != 's') return false;
            channels = id[11]; rate = id[12] | id[13] << 8 | id[14] << 16 | id[15] << 24;
            // The last page's granule position is the number of frames in the stream.
            for (int i = d.Length - 27; i >= 0; i--)
                if (d[i] == 'O' && d[i + 1] == 'g' && d[i + 2] == 'g' && d[i + 3] == 'S')
                {
                    long g = 0; for (int b = 7; b >= 0; b--) g = g << 8 | d[i + 6 + b];
                    if (g >= 0) { frames = g; break; }
                }
            return channels > 0 && rate > 0;
        }
    }
}
