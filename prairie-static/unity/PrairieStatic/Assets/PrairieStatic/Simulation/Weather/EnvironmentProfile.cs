using System;

namespace PrairieStatic.Sim
{
    /// <summary>The undisturbed column as float tables for sampling: wind above the surface layer, temperature, dew point and pressure every 100 m to 18 km.</summary>
    internal sealed class EnvironmentProfile
    {
        const int Count = 181; const float Inv = 1f / 100f;
        /// <summary>Top of the layer where wind follows the logarithmic law, m.</summary>
        public const float SurfaceLayer = 60f;
        /// <summary>Ratio of the 60 m wind to the 10 m wind over open ground with a 0.03 m roughness length: ln(1+60/z0) / ln(1+10/z0).</summary>
        public const float TenToSixty = 1.3083f;
        readonly float[] _u = new float[Count], _v = new float[Count], _t = new float[Count], _td = new float[Count], _p = new float[Count];
        /// <summary>10 m wind over open ground.</summary>
        public readonly Vec2 Surface; public readonly float SurfacePressure;

        public EnvironmentProfile(SoundingColumn c)
        {
            Surface = c.Wind(0); SurfacePressure = (float)c.P[0]; Vec2 top = c.Wind(SurfaceLayer + 40); float speed = Surface.Length * TenToSixty; Vec2 dir = Surface.SqrLength > 0.01f ? Surface.Normalized : top.Normalized;
            for (int i = 0; i < Count; i++) { double z = i * 100.0; _u[i] = (float)c.At(c.U, z); _v[i] = (float)c.At(c.V, z); _t[i] = (float)c.At(c.T, z); _td[i] = (float)c.At(c.Td, z); _p[i] = (float)c.At(c.P, z); }
            Sixty = dir * speed;
        }
        /// <summary>Wind at the top of the surface layer. Same direction as the surface wind.</summary>
        public readonly Vec2 Sixty;

        /// <summary>Wind at or above 60 m. Between 60 and 300 m it eases from the surface-layer value into the sounding.</summary>
        public void Wind(float h, out float u, out float v)
        {
            float f = h * Inv; int i = (int)f; if (i >= Count - 1) { u = _u[Count - 1]; v = _v[Count - 1]; return; } f -= i; u = _u[i] + (_u[i + 1] - _u[i]) * f; v = _v[i] + (_v[i + 1] - _v[i]) * f;
            if (h < 300f) { float k = MathX.SmoothStep(SurfaceLayer, 300f, h); u = Sixty.X + (u - Sixty.X) * k; v = Sixty.Y + (v - Sixty.Y) * k; }
        }
        public float Temperature(float h) => At(_t, h);
        public float Dewpoint(float h) => At(_td, h);
        /// <summary>Hydrostatic pressure, Pa. Linear between levels; the error is below 2 Pa. Extends below the reference ground for draws and river beds.</summary>
        public float Pressure(float z) => z < 0f ? _p[0] + (_p[1] - _p[0]) * z * Inv : At(_p, z);
        static float At(float[] a, float h) { if (!(h > 0f)) return a[0]; float f = h * Inv; int i = (int)f; return i >= Count - 1 ? a[Count - 1] : a[i] + (a[i + 1] - a[i]) * (f - i); }
    }
}
