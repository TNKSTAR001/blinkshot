using System;
using PrairieStatic.Runner.Audio;
using UnityEngine;

namespace PrairieStatic.Runner.AudioChecks
{
    /// <summary>Signals and meters for the checks.</summary>
    static class Measure
    {
        public const int Rate = Mixer.Rate;

        public static float[] Sine(double hz, int frames, int rate, float amp = 0.5f, double phase = 0) { var s = new float[frames]; for (int i = 0; i < frames; i++) s[i] = amp * (float)Math.Sin(2 * Math.PI * hz * i / rate + phase); return s; }
        public static double Db(double x) => 20 * Math.Log10(Math.Max(1e-12, x));
        public static float[] Channel(float[] stereo, int c) { var r = new float[stereo.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = stereo[i * 2 + c]; return r; }
        public static float Peak(float[] x, int from = 0, int to = -1) { float p = 0; for (int i = from; i < (to < 0 ? x.Length : to); i++) p = MathF.Max(p, MathF.Abs(x[i])); return p; }
        public static double Rms(float[] x, int from = 0, int to = -1) { if (to < 0) to = x.Length; double s = 0; for (int i = from; i < to; i++) s += x[i] * (double)x[i]; return Math.Sqrt(s / Math.Max(1, to - from)); }

        /// <summary>Amplitude of one frequency, by least squares against sine and cosine. The rest is left in residual.</summary>
        public static double Tone(float[] x, int from, int n, double hz, out double residualRms)
        {
            double ss = 0, cc = 0, sc = 0, xs = 0, xc = 0, w = 2 * Math.PI * hz / Rate;
            for (int i = 0; i < n; i++) { double s = Math.Sin(w * i), c = Math.Cos(w * i); ss += s * s; cc += c * c; sc += s * c; xs += x[from + i] * s; xc += x[from + i] * c; }
            double det = ss * cc - sc * sc, a = (xs * cc - xc * sc) / det, b = (xc * ss - xs * sc) / det, r = 0;
            for (int i = 0; i < n; i++) { double e = x[from + i] - a * Math.Sin(w * i) - b * Math.Cos(w * i); r += e * e; }
            residualRms = Math.Sqrt(r / n); return Math.Sqrt(a * a + b * b);
        }

        /// <summary>Strongest component in a band, from a windowed spectrum (Blackman-Harris). Returns its amplitude.</summary>
        public static double StrongestIn(float[] x, int from, double lowHz, double highHz, out double atHz)
        {
            const int N = 16384; var re = new float[N]; var im = new float[N]; double sum = 0;
            for (int i = 0; i < N; i++) { double t = i / (double)(N - 1), w = 0.35875 - 0.48829 * Math.Cos(2 * Math.PI * t) + 0.14128 * Math.Cos(4 * Math.PI * t) - 0.01168 * Math.Cos(6 * Math.PI * t); sum += w; re[i] = (float)(x[from + i] * w); }
            Spectrum.Fft(re, im); double best = 0; atHz = 0;
            for (int i = 1; i < N / 2; i++) { double hz = i * (double)Rate / N; if (hz < lowHz || hz > highHz) continue; double m = Math.Sqrt(re[i] * (double)re[i] + im[i] * (double)im[i]) * 2 / sum; if (m > best) { best = m; atHz = hz; } }
            return best;
        }

        /// <summary>
        /// Click detector: high-passes at 7 kHz (four poles twice) and returns the loudest leftover. A smooth fade of a low tone leaves almost nothing there, a step or a
        /// corner leaves a burst.
        /// </summary>
        public static float Click(float[] x, int from, int to)
        {
            var y = (float[])x.Clone(); double g = Math.Tan(Math.PI * 7000 / Rate);
            foreach (double q in new[] { 0.5412, 1.3066, 0.5412, 1.3066 })
            {
                double k = 1 / q, a1 = 1 / (1 + g * (g + k)), a2 = g * a1, a3 = g * a2, c1 = 0, c2 = 0;
                for (int i = 0; i < y.Length; i++) { double v3 = y[i] - c2, v1 = a1 * c1 + a2 * v3, v2 = c2 + a2 * c1 + a3 * v3; c1 = 2 * v1 - c1; c2 = 2 * v2 - c2; y[i] = (float)(y[i] - k * v1 - v2); }
            }
            return Peak(y, from, to);
        }

        public static AudioClip Clip(float[] interleaved, int channels, int rate, string name = "test") { var c = AudioClip.Create(name, interleaved.Length / channels, channels, rate, false); c.SetData(interleaved, 0); return c; }
    }

    /// <summary>A small world with ears at the origin looking along +z, advanced frame by frame with the mixer in step.</summary>
    sealed class Stage
    {
        public readonly AudioListener Ears; public readonly System.Collections.Generic.List<float> Out = new System.Collections.Generic.List<float>(); readonly System.Collections.Generic.List<GameObject> made = new System.Collections.Generic.List<GameObject>();
        public Stage() { var g = new GameObject("Ears"); made.Add(g); Ears = g.AddComponent<AudioListener>(); }

        public AudioSource Source(AudioClip clip, bool loop = false, float spatial = 0f)
        {
            var g = new GameObject("Source"); made.Add(g); var s = g.AddComponent<AudioSource>(); s.playOnAwake = false; s.clip = clip; s.loop = loop; s.spatialBlend = spatial; s.dopplerLevel = 0f; return s;
        }
        /// <summary>Runs whole 60 Hz frames: settings are picked up once per frame, then 800 frames of sound are mixed.</summary>
        public void Run(double seconds, Action<double> everyFrame = null)
        {
            int n = (int)Math.Round(seconds * 60); var block = new float[1600];
            for (int i = 0; i < n; i++) { everyFrame?.Invoke(i / 60.0); PlayerLoop.Update(1f / 60f); AudioSystem.Update(1f / 60f); AudioSystem.Render(block); Out.AddRange(block); }
        }
        public float[] Take(int channel) { var r = Measure.Channel(Out.ToArray(), channel); return r; }
        public void Clear() => Out.Clear();
        public void End() { foreach (var g in made) if (g) UnityEngine.Object.DestroyImmediate(g); PlayerLoop.Update(0f); AudioSystem.Update(0f); var tail = new float[1600]; for (int i = 0; i < 12; i++) AudioSystem.Render(tail); }
    }
}
