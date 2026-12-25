using System;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>
    /// Look-ahead peak limiter for the stereo master. The gain is the lowest value needed in the next few milliseconds, released slowly and then averaged over the
    /// same time, so it is already down when the peak arrives and never overshoots the ceiling or steps.
    /// </summary>
    public sealed class Limiter
    {
        readonly int look;
        readonly float ceiling, release;
        readonly float[] delay;             // interleaved stereo
        readonly float[] minValue; readonly long[] minIndex; int minHead, minCount;     // monotonic queue for the sliding minimum
        readonly float[] box; double boxSum;
        int at; long clock; float held = 1f;

        /// <summary>Lowest gain applied since the last read, for the loudness check.</summary>
        public float LowestGain = 1f;
        public int LatencyFrames => look;

        public Limiter(int rate, float ceilingDb = -1f, float lookMs = 4f, float releaseMs = 120f)
        {
            look = Math.Max(8, (int)(rate * lookMs / 1000)); ceiling = MathF.Pow(10, ceilingDb / 20); release = 1f - MathF.Exp(-1f / (rate * releaseMs / 1000));
            delay = new float[look * 2]; minValue = new float[look + 2]; minIndex = new long[look + 2]; box = new float[look]; Array.Fill(box, 1f); boxSum = look;
        }

        public unsafe void Run(float* lr, int frames)
        {
            int cap = minValue.Length;
            for (int i = 0; i < frames; i++)
            {
                float l = lr[i * 2], r = lr[i * 2 + 1], peak = MathF.Max(MathF.Abs(l), MathF.Abs(r));
                if (!(peak < 1e6f)) { l = r = 0; peak = 0; }        // a NaN from a broken clip must not poison the master
                float need = peak > ceiling ? ceiling / peak : 1f;
                while (minCount > 0 && minValue[(minHead + minCount - 1) % cap] >= need) minCount--;
                int slot = (minHead + minCount) % cap; minValue[slot] = need; minIndex[slot] = clock; minCount++;
                if (minIndex[minHead] < clock - look) { minHead = (minHead + 1) % cap; minCount--; }
                float low = minValue[minHead];
                held = low < held ? low : held + (low - held) * release;
                boxSum += held - box[at]; box[at] = held;
                float g = (float)(boxSum / look); if (g > 1f) g = 1f;
                if (g < LowestGain) LowestGain = g;
                float dl = delay[at * 2], dr = delay[at * 2 + 1]; delay[at * 2] = l; delay[at * 2 + 1] = r;
                lr[i * 2] = dl * g; lr[i * 2 + 1] = dr * g;
                if (++at == look) at = 0;
                clock++;
            }
        }
    }
}
