using System;
using UnityEngine;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>Magnitude spectrum of the last 2N output frames, N bins, for level displays.</summary>
    internal static class Spectrum
    {
        static float[] time = new float[0], im = new float[0];

        public static void Of(float[] bins, int channel, FFTWindow window)
        {
            int n = bins.Length * 2; if (n < 128 || n > 16384 || (n & (n - 1)) != 0) { Debug.LogError("Spectrum size must be a power of two between 64 and 8192"); return; }
            if (time.Length != n) { time = new float[n]; im = new float[n]; }
            AudioSystem.Mixer.Recent(time, channel); Array.Clear(im, 0, n); double sum = 0;
            for (int i = 0; i < n; i++) { float w = Window(window, i / (float)(n - 1)); sum += w; time[i] *= w; }
            Fft(time, im); float k = (float)(1.0 / sum);
            for (int i = 0; i < bins.Length; i++) bins[i] = MathF.Sqrt(time[i] * time[i] + im[i] * im[i]) * k;
        }

        static float Window(FFTWindow w, float t)
        {
            float c1 = MathF.Cos(2 * MathF.PI * t), c2 = MathF.Cos(4 * MathF.PI * t), c3 = MathF.Cos(6 * MathF.PI * t);
            switch (w)
            {
                case FFTWindow.Triangle: return 1f - MathF.Abs(2f * t - 1f);
                case FFTWindow.Hamming: return 0.54f - 0.46f * c1;
                case FFTWindow.Hanning: return 0.5f - 0.5f * c1;
                case FFTWindow.Blackman: return 0.42f - 0.5f * c1 + 0.08f * c2;
                case FFTWindow.BlackmanHarris: return 0.35875f - 0.48829f * c1 + 0.14128f * c2 - 0.01168f * c3;
                default: return 1f;
            }
        }

        /// <summary>In-place radix-2 transform.</summary>
        public static void Fft(float[] re, float[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); } }
            for (int len = 2; len <= n; len <<= 1)
            {
                double a = -2 * Math.PI / len;
                for (int k = 0; k < len / 2; k++)
                {
                    float wr = (float)Math.Cos(a * k), wi = (float)Math.Sin(a * k);
                    for (int i = k; i < n; i += len)
                    {
                        int m = i + len / 2; float xr = re[m] * wr - im[m] * wi, xi = re[m] * wi + im[m] * wr;
                        re[m] = re[i] - xr; im[m] = im[i] - xi; re[i] += xr; im[i] += xi;
                    }
                }
            }
        }
    }
}
