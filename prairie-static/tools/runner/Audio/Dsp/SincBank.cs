using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>
    /// Band-limited interpolation. Each bank is a Kaiser-windowed sinc cut into 256 phases; the coefficients between two phases are blended, which
    /// keeps the interpolation error near -94 dB. Playing a sound faster than its own rate needs a lower cutoff or its top octave folds back as
    /// inharmonic whistling (very audible on engine loops), so there is one bank per speed range with a kernel that widens to match.
    /// </summary>
    public sealed class SincBank
    {
        public const int Phases = 256;
        const int BaseTaps = 32, MaxTaps = 160;
        const double StopBand = 72;     // dB; sets the Kaiser beta

        /// <summary>Highest source-frames-per-output-frame this bank is meant for.</summary>
        public readonly float MaxStep;
        public readonly int Taps;
        /// <summary>(Phases + 1) rows of Taps coefficients.</summary>
        public readonly float[] Rows;

        static readonly SincBank[] Banks = Build();
        public static int WidestTaps => MaxTaps;
        /// <summary>Largest step that is still filtered properly.</summary>
        public static float Limit => Banks[Banks.Length - 1].MaxStep;

        static SincBank[] Build()
        {
            var b = new SincBank[10];
            for (int i = 0; i < b.Length; i++) b[i] = new SincBank((float)Math.Pow(2, i / 3.0));
            return b;
        }

        public static SincBank For(float step)
        {
            for (int i = 0; i < Banks.Length; i++) if (step <= Banks[i].MaxStep * 1.0005f) return Banks[i];
            return Banks[Banks.Length - 1];
        }

        SincBank(float maxStep)
        {
            MaxStep = maxStep;
            Taps = Math.Min(MaxTaps, (int)Math.Ceiling(BaseTaps * maxStep / 4) * 4);
            Rows = new float[(Phases + 1) * Taps];
            double fc = 0.5 / maxStep, beta = 0.1102 * (StopBand - 8.7), norm = Bessel0(beta), half = Taps * 0.5;
            var row = new double[Taps];
            for (int p = 0; p <= Phases; p++)
            {
                double frac = p / (double)Phases, sum = 0;
                for (int k = 0; k < Taps; k++)
                {
                    double t = k - (Taps / 2 - 1) - frac, x = 2 * fc * t, u = t / half;
                    double s = Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
                    row[k] = Math.Abs(u) >= 1 ? 0 : s * Bessel0(beta * Math.Sqrt(1 - u * u)) / norm;
                    sum += row[k];
                }
                for (int k = 0; k < Taps; k++) Rows[p * Taps + k] = (float)(row[k] / sum);
            }
        }

        static double Bessel0(double x)
        {
            double s = 1, t = 1, q = x * x / 4;
            for (int k = 1; k < 40; k++) { t *= q / (k * (double)k); s += t; if (t < s * 1e-14) break; }
            return s;
        }

        /// <summary>
        /// Resamples one channel. src[0] is the source frame number (Taps / 2 - 1) frames before the integer part of pos = 0, i.e. pos is relative to
        /// src[Taps / 2 - 1]. The step moves linearly from step to step + count * stepSlope.
        /// </summary>
        public unsafe void Run(float* src, double pos, double step, double stepSlope, float* dst, int count)
        {
            int taps = Taps;
            fixed (float* rows = Rows)
            {
                if (Vector128.IsHardwareAccelerated)
                {
                    for (int i = 0; i < count; i++)
                    {
                        int ip = (int)pos; double ph = (pos - ip) * Phases; int p = (int)ph;
                        var a = Vector128.Create((float)(ph - p));
                        float* c0 = rows + p * taps, c1 = c0 + taps, s = src + ip;
                        var s0 = Vector128<float>.Zero; var s1 = Vector128<float>.Zero;
                        int k = 0;
                        for (; k + 8 <= taps; k += 8)
                        {
                            var u = Vector128.Load(c0 + k); var v = Vector128.Load(c0 + k + 4);
                            u += (Vector128.Load(c1 + k) - u) * a; v += (Vector128.Load(c1 + k + 4) - v) * a;
                            s0 += u * Vector128.Load(s + k); s1 += v * Vector128.Load(s + k + 4);
                        }
                        for (; k < taps; k += 4) { var u = Vector128.Load(c0 + k); u += (Vector128.Load(c1 + k) - u) * a; s0 += u * Vector128.Load(s + k); }
                        dst[i] = Vector128.Sum(s0 + s1);
                        pos += step; step += stepSlope;
                    }
                }
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        int ip = (int)pos; double ph = (pos - ip) * Phases; int p = (int)ph; float a = (float)(ph - p), sum = 0;
                        float* c0 = rows + p * taps, c1 = c0 + taps, s = src + ip;
                        for (int k = 0; k < taps; k++) sum += s[k] * (c0[k] + (c1[k] - c0[k]) * a);
                        dst[i] = sum;
                        pos += step; step += stepSlope;
                    }
                }
            }
        }
    }
}
