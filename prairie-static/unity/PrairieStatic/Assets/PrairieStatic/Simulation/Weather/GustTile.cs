using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One seamless square of gust sources: smooth noise with only its crests kept, so most of the air is ordinary and some of it is a gust. Baked once per scenario because the wind is sampled far
    /// too often to evaluate noise from scratch. The pattern repeats after 32 patches (about 4 km); random placement, rotation and a new layer every half life keep that from showing.
    /// </summary>
    internal sealed class GustTile
    {
        public const int Size = 256, PerPatch = 8; const int Stride = Size + 1, Patches = Size / PerPatch, Mask = Size - 1;
        /// <summary>Keeps coordinates positive so that truncation rounds down. A multiple of Size, so the pattern does not move.</summary>
        const float Bias = 131072f;
        readonly float[] _v = new float[Stride * Stride];
        /// <summary>Mean of the along-wind sum, and factors that give both components unit variance.</summary>
        public readonly float Mean, Along, Across;

        public GustTile(uint seed)
        {
            var gx = new float[Patches * Patches]; var gy = new float[Patches * Patches]; for (int i = 0; i < gx.Length; i++) { float a = SimRandom.Value01(seed, (uint)i) * MathX.TwoPi; gx[i] = MathF.Cos(a); gy[i] = MathF.Sin(a); }
            for (int j = 0; j <= Size; j++) for (int i = 0; i <= Size; i++)
            {
                // Gradient noise on a wrapped lattice.
                int ci = i / PerPatch, cj = j / PerPatch; float fx = (i % PerPatch) / (float)PerPatch, fy = (j % PerPatch) / (float)PerPatch, wx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f), wy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
                float Corner(int a, int b) { int k = (cj + b) % Patches * Patches + (ci + a) % Patches; return gx[k] * (fx - a) + gy[k] * (fy - b); }
                float n = MathX.Lerp(MathX.Lerp(Corner(0, 0), Corner(1, 0), wx), MathX.Lerp(Corner(0, 1), Corner(1, 1), wx), wy) * 1.41421f + 0.12f; _v[j * Stride + i] = n > 0f ? n * n : 0f;
            }
            // Measure the finished sums so that gusts average to nothing and carry exactly the strength asked for, whatever the seed.
            double m = 0, v = 0, c = 0; const int probes = 8192; for (int i = 0; i < probes; i++)
            {
                float a = SimRandom.Value01(seed ^ 0x9E37u, (uint)i) * MathX.TwoPi; GustField.Sums(this, SimRandom.Value01(seed ^ 0x51u, (uint)i) * Size, SimRandom.Value01(seed ^ 0x52u, (uint)i) * Size, SimRandom.Value01(seed ^ 0x53u, (uint)i) * Size, SimRandom.Value01(seed ^ 0x54u, (uint)i) * Size, MathF.Cos(a), MathF.Sin(a), out float along, out float across); m += along; v += along * (double)along; c += across * (double)across;
            }
            m /= probes; Mean = (float)m; Along = (float)(1.0 / Math.Sqrt(Math.Max(1e-9, v / probes - m * m))); Across = (float)(1.0 / Math.Sqrt(Math.Max(1e-9, c / probes)));
        }

        /// <summary>Value at a position in texels, bilinear, periodic.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float At(float x, float y)
        {
            x += Bias; y += Bias; int i = (int)x, j = (int)y; x -= i; y -= j; int k = (j & Mask) * Stride + (i & Mask); float[] v = _v; float a = v[k], b = v[k + Stride]; a += (v[k + 1] - a) * x; b += (v[k + Stride + 1] - b) * x; return a + (b - a) * y;
        }
    }
}
