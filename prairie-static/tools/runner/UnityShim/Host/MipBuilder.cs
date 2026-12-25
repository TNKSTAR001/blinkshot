using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PrairieStatic.Runner
{
    /// <summary>
    /// CPU mip chains: a box filter over each 2x2 (or 2x2x2) footprint, exact for odd sizes too. sRGB colour is averaged in linear light, so distant
    /// foliage and road markings keep their brightness; alpha is always averaged as stored.
    /// </summary>
    internal static class MipBuilder
    {
        static readonly float[] ToLinear = MakeToLinear(); static readonly byte[] ToSrgb = MakeToSrgb();
        static float[] MakeToLinear() { var t = new float[256]; for (int i = 0; i < 256; i++) t[i] = Mathf.GammaToLinearSpace(i / 255f); return t; }
        /// <summary>Indexed by round(linear * 4095): enough steps that every 8-bit code survives the round trip.</summary>
        static byte[] MakeToSrgb() { var t = new byte[4096]; for (int i = 0; i < 4096; i++) t[i] = (byte)MathF.Round(Mathf.LinearToGammaSpace(i / 4095f) * 255f); return t; }

        public static void Build(PixelStore s, bool srgb)
        {
            for (int layer = 0; layer < s.Layers; layer++) for (int m = 1; m < s.Mips; m++)
                {
                    int sw = s.WidthAt(m - 1), sh = s.HeightAt(m - 1), sd = s.DepthAt(m - 1), dw = s.WidthAt(m), dh = s.HeightAt(m), dd = s.DepthAt(m); var src = s.Level(layer, m - 1); var dst = s.Level(layer, m);
                    bool even = sd == 1 && dd == 1 && (sw & 1) == 0 && (sh & 1) == 0;
                    if (even && s.Format == TextureFormat.RGBA32) Half8(src, dst, dw, dh, sw, 4, srgb);
                    else if (even && s.Format == TextureFormat.RGB24) Half8(src, dst, dw, dh, sw, 3, srgb);
                    else if (even && (s.Format == TextureFormat.R8 || s.Format == TextureFormat.Alpha8)) Half8(src, dst, dw, dh, sw, 1, false);
                    else General(s.Format, src, dst, sw, sh, sd, dw, dh, dd, srgb);
                }
        }
        static void Half8(ReadOnlySpan<byte> src, Span<byte> dst, int dw, int dh, int sw, int channels, bool srgb)
        {
            int stride = sw * channels;
            for (int y = 0; y < dh; y++)
            {
                int a = y * 2 * stride, b = a + stride, o = y * dw * channels;
                for (int x = 0; x < dw; x++, a += channels * 2, b += channels * 2, o += channels)
                    for (int c = 0; c < channels; c++)
                    {
                        if (srgb && c < 3) { float v = ToLinear[src[a + c]] + ToLinear[src[a + channels + c]] + ToLinear[src[b + c]] + ToLinear[src[b + channels + c]]; dst[o + c] = ToSrgb[(int)(v * (4095f * 0.25f) + 0.5f)]; }
                        else dst[o + c] = (byte)(src[a + c] + src[a + channels + c] + src[b + c] + src[b + channels + c] + 2 >> 2);
                    }
            }
        }
        static void General(TextureFormat f, ReadOnlySpan<byte> src, Span<byte> dst, int sw, int sh, int sd, int dw, int dh, int dd, bool srgb)
        {
            Formats.Block(f, out _, out int size);
            for (int z = 0; z < dd; z++) for (int y = 0; y < dh; y++) for (int x = 0; x < dw; x++)
                    {
                        // The footprint of an odd size is wider than two texels; its ends count by the fraction they cover.
                        float x0 = (float)x * sw / dw, x1 = (float)(x + 1) * sw / dw, y0 = (float)y * sh / dh, y1 = (float)(y + 1) * sh / dh, z0 = (float)z * sd / dd, z1 = (float)(z + 1) * sd / dd; Color sum = default; float total = 0f;
                        for (int k = (int)z0; k < sd && k < z1; k++) for (int j = (int)y0; j < sh && j < y1; j++) for (int i = (int)x0; i < sw && i < x1; i++)
                                {
                                    float weight = (Math.Min(i + 1, x1) - Math.Max(i, x0)) * (Math.Min(j + 1, y1) - Math.Max(j, y0)) * (Math.Min(k + 1, z1) - Math.Max(k, z0)); if (weight <= 1e-5f) continue;
                                    Color c = PixelCodec.Read(f, src.Slice(((k * sh + j) * sw + i) * size, size)); if (srgb) c = c.linear; sum += c * weight; total += weight;
                                }
                        sum = sum / total; if (srgb) sum = sum.gamma; PixelCodec.Write(f, dst.Slice(((z * dh + y) * dw + x) * size, size), sum);
                    }
        }
    }
}
