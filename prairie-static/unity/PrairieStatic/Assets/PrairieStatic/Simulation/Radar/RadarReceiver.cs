using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// What the receiver makes of an echo. A volume of air has a true mean echo, speed, variance and correlation; this turns them into the
    /// moments a dual-polarisation Doppler radar reports. Sampling errors follow the standard pulse-pair results (Zrnic 1977; Doviak and
    /// Zrnic 1993, ch. 6): they shrink with more independent pulses and blow up when echo is weak or when motion inside the beam decorrelates
    /// it, which is exactly the situation in a tornado.
    /// </summary>
    internal sealed class RadarReceiver
    {
        public readonly float Nyquist, VelocityStep, Wavelength;
        /// <summary>Moments of the current ray as RadarCodec codes: Products blocks of one code per gate.</summary>
        public readonly byte[] Codes;
        readonly int _gates; readonly float _pulses, _coherence; readonly float[] _noise; readonly float[] _normal = new float[1024];

        public RadarReceiver(RadarSiteDef def, int rays, int gates, float[] range)
        {
            _gates = gates; Codes = new byte[gates * RadarCodec.Products]; Nyquist = def.Nyquist; VelocityStep = RadarCodec.VelocityStep(Nyquist); _coherence = -4.934802f / (Nyquist * Nyquist);
            // fixed sites are 10 cm (S band); a truck carries a small 3 cm dish that sees finer detail nearby but loses power in rain
            Wavelength = def.Mobile ? 0.032f : 0.107f;
            // Pulse repetition follows from the Nyquist velocity (PRF = 4 Va / wavelength); pulses per ray from how long the beam dwells.
            _pulses = MathX.Clamp(4f * Nyquist / Wavelength * def.SecondsPerTilt / rays, 8f, 256f);
            // weakest echo above noise: this many dBZ at 1 km, growing with 20 log10(range)
            float noise = RadarScattering.FromDbz(def.Mobile ? -22f : -31f); _noise = new float[gates]; for (int g = 0; g < gates; g++) _noise[g] = noise * MathX.Sq(range[g] * 1e-3f);
            // Quantiles of a unit normal at evenly spaced probabilities: a lookup that turns 10 hash bits into Gaussian noise.
            for (int i = 0; i < _normal.Length; i++) _normal[i] = InverseNormal((i + 0.5f) / _normal.Length);
        }

        public float Normal(uint bits) => _normal[bits & 1023u];

        public void Measure(RadarScan scan, int ray, int g, float z, float v, float variance, float rho, uint h)
        {
            float n = _noise[g]; if (!(z > 0.12f * n)) { Clear(scan, ray, g); return; }
            uint h2 = SimRandom.Hash32(h ^ 0x6D2B79F5u); float g1 = Normal(h2), g2 = Normal(h2 >> 10), g3 = Normal(h2 >> 20), g4 = Normal(h ^ (h2 >> 7));
            float width = MathF.Sqrt(variance + 0.4f), ratio = n / z, looks = 3f * MathX.Clamp(_pulses * 1.7725f * width / Nyquist, 2f, _pulses);
            // Received power scatters by a factor, never below zero. Mean noise is subtracted from it, so near the threshold a gate flickers in and
            // out: the ragged edge of every real echo.
            float scatter = 1f / MathF.Sqrt(looks), power = (z + n) * MathF.Exp(scatter * (g1 - 0.5f * scatter)) - n; if (power < 1.6f * n) { Clear(scan, ray, g); return; }
            byte cz = RadarCodec.EncodeZ(RadarScattering.ToDbz(power)), cr = RadarCodec.EncodeRho(MathX.Clamp(rho / (1f + 0.5f * ratio) + (1f - rho * rho + 0.25f * ratio) * g2 / MathF.Sqrt(2f * looks), 0.14f, 1f)), cv = 0, cw = 0;
            if (power > 2.2f * n)
            {
                float coherence = MathF.Exp(_coherence * width * width), q = (1f + ratio) / MathF.Max(0.02f, coherence), sd = Nyquist / (4.442883f * MathF.Sqrt(_pulses)) * MathF.Sqrt(MathF.Max(0f, q * q - 1f));
                cv = RadarCodec.EncodeV(Fold(v + MathF.Min(sd, 2f * Nyquist) * g3, Nyquist), VelocityStep, Nyquist);
                cw = RadarCodec.EncodeW(MathX.Clamp(MathF.Min(width, Nyquist * 0.57735f) * (1f + 0.12f * g4) + 0.4f * ratio, 0f, Nyquist * 0.6f));
            }
            Codes[g] = cz; Codes[_gates + g] = cr; Codes[2 * _gates + g] = cv; Codes[3 * _gates + g] = cw; Show(scan, ray, g);
        }
        public void Clear(RadarScan scan, int ray, int g)
        {
            int at = ray * _gates + g; Codes[g] = Codes[_gates + g] = Codes[2 * _gates + g] = Codes[3 * _gates + g] = 0; scan.Reflectivity[at] = scan.Correlation[at] = scan.Velocity[at] = scan.Width[at] = float.NaN;
        }
        /// <summary>Decodes one gate of the current ray into the sweep's arrays.</summary>
        public void Show(RadarScan scan, int ray, int g)
        {
            int at = ray * _gates + g; scan.Reflectivity[at] = RadarCodec.DecodeZ(Codes[g]); scan.Correlation[at] = RadarCodec.DecodeRho(Codes[_gates + g]); scan.Velocity[at] = RadarCodec.DecodeV(Codes[2 * _gates + g], VelocityStep); scan.Width[at] = RadarCodec.DecodeW(Codes[3 * _gates + g]);
        }

        /// <summary>Speeds beyond the Nyquist velocity come back with the wrong sign: +35 reads as -21 when the limit is 28.</summary>
        public static float Fold(float v, float nyquist) => v - 2f * nyquist * MathF.Floor((v + nyquist) / (2f * nyquist));

        /// <summary>Acklam's rational approximation to the inverse normal distribution, good to 1e-4 here.</summary>
        public static float InverseNormal(float p)
        {
            double q = MathX.Clamp(p, 1e-5f, 1f - 1e-5f), r, s;
            if (q < 0.02425) { r = Math.Sqrt(-2.0 * Math.Log(q)); return (float)((((((-7.784894002430293e-03 * r - 3.223964580411365e-01) * r - 2.400758277161838) * r - 2.549732539343734) * r + 4.374664141464968) * r + 2.938163982698783) / ((((7.784695709041462e-03 * r + 3.224671290700398e-01) * r + 2.445134137142996) * r + 3.754408661907416) * r + 1.0)); }
            if (q > 1.0 - 0.02425) return -InverseNormal((float)(1.0 - q));
            s = q - 0.5; r = s * s;
            return (float)((((((-3.969683028665376e+01 * r + 2.209460984245205e+02) * r - 2.759285104469687e+02) * r + 1.383577518672690e+02) * r - 3.066479806614716e+01) * r + 2.506628277459239) * s / (((((-5.447609879822406e+01 * r + 1.615858368580409e+02) * r - 1.556989798598866e+02) * r + 6.680131188771972e+01) * r - 1.328068155288572e+01) * r + 1.0));
        }
    }
}
