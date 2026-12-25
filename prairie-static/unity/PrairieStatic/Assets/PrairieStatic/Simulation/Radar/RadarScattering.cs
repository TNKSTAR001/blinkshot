using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// How strongly the contents of the air return a radar pulse. Reflectivity factors are linear, mm^6 per m^3; 10 log10 of them is dBZ.
    /// Everything here is a property of the target, not of the weather: amounts and sizes always come from AtmosphereSample.
    /// </summary>
    public static class RadarScattering
    {
        /// <summary>Marshall-Palmer family relation used operationally for convective rain: Z = 300 R^1.4, R in mm/h.</summary>
        public static float Rain(float rainRate) => rainRate > 1e-3f ? 300f * MathF.Exp(1.4f * MathF.Log(rainRate)) : 0f;

        /// <summary>Rain rate that would explain a reflectivity, mm/h. What the workstation believes, right or wrong.</summary>
        public static float RainRate(float dbz) => MathF.Exp((dbz * 0.1f * 2.3025851f - 5.7037825f) / 1.4f);

        /// <summary>
        /// Hail from its liquid-equivalent flux and largest common stone. For stones of diameter D (mm) falling at V (m/s) the flux
        /// R = 1.885e-3 N D^3 V gives N, and Z = N D^6 = R D^3 / (1.885e-3 V). The size that dominates the echo is about 0.65 of the largest
        /// common stone. Stones reaching the lowest levels are half wet (0.6 of the return of water), and above about 32 mm they are no longer
        /// small against a 10 cm wave, so the return stops growing with D^6. That keeps severe cores in the observed 60 to 70 dBZ range.
        /// </summary>
        public static float Hail(float hailRate, float largestStoneMm)
        {
            if (!(hailRate > 1e-3f)) return 0f;
            float d = 0.65f * MathX.Clamp(largestStoneMm > 1f ? largestStoneMm : 10f, 5f, 150f), v = HailFallSpeed(d), q = d * (1f / 32f); q *= q;
            return hailRate * d * d * d * 0.6f / (1.885e-3f * v * (1f + q * q));
        }

        /// <summary>
        /// Lofted boards, tin, branches and crop, g/m3. Far too large and irregular for Rayleigh scattering, so this is an empirical fit:
        /// tornadic debris signatures run 30 to 60 dBZ and loadings at beam height run about 0.05 to 20 g/m3.
        /// </summary>
        public static float Debris(float load) => load > 1e-4f ? 3.0e4f * load : 0f;

        /// <summary>Soil. Fine grains are nearly invisible at 10 cm; the coarse tail gives about 9 dBZ per g/m3.</summary>
        public static float Dust(float dust) => dust > 1e-3f ? 8f * dust : 0f;

        /// <summary>Cloud droplets: Z = 0.05 M^2, about -3 dBZ in the thickest cloud. A weak-echo updraft stays weak.</summary>
        public static float Cloud(float liquidWater) => liquidWater > 1e-3f ? 0.05f * liquidWater * liquidWater : 0f;

        /// <summary>Terminal speed of hail of diameter D mm, m/s (about 9 m/s at 10 mm, 27 m/s at 40 mm).</summary>
        public static float HailFallSpeed(float d) => 9f * MathF.Pow(MathF.Max(1f, d) * 0.1f, 0.8f);

        /// <summary>Reflectivity-weighted fall speed of rain, m/s.</summary>
        public static float RainFallSpeed(float rainZ) => rainZ > 1f ? MathX.Clamp(3.8f * MathF.Pow(rainZ, 0.0714f), 3f, 9.5f) : 3f;

        /// <summary>
        /// Co-polar correlation of each kind of target. Rain drops look alike to both polarisations; tumbling hail less so; boards, tin and
        /// branches hardly at all, which is the whole basis of a debris signature.
        /// </summary>
        public const float RainCorrelation = 0.987f, DustCorrelation = 0.62f, InsectCorrelation = 0.58f;
        public static float HailCorrelation(float largestStoneMm) => MathX.Clamp(0.965f - 0.0022f * largestStoneMm, 0.80f, 0.965f);
        public static float DebrisCorrelation(float load) => MathX.Clamp(0.70f - 0.11f * MathF.Log(1f + MathF.Max(0f, load)), 0.30f, 0.80f);

        /// <summary>
        /// Two-way attenuation of a 3 cm beam in rain, dB per km (ITU-R P.838 at 9.4 GHz, 0.0088 R^1.28 one way). Applies to truck-mounted
        /// radars only: the 10 cm fixed sites see through heavy rain, a small dish does not.
        /// </summary>
        public static float ShortWaveAttenuation(float rainRate) => rainRate > 0.1f ? 0.0176f * MathF.Pow(rainRate, 1.28f) : 0f;

        public static float ToDbz(float z) => z > 1e-9f ? 4.3429448f * MathF.Log(z) : -90f;
        public static float FromDbz(float dbz) => MathF.Exp(dbz * 0.23025851f);
    }
}
