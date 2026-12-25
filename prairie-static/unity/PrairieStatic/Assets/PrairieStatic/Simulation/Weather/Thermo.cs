using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Moist thermodynamics in SI units (Pa, kg/kg), temperatures in deg C unless a name ends in K. Double precision because parcel
    /// buoyancy is a small difference of large numbers. Saturation vapour pressure and LCL temperature follow Bolton (1980).
    /// </summary>
    internal static class Thermo
    {
        public const double G = 9.81, Rd = 287.05, Cp = 1004.7, Lv = 2.501e6, Eps = 0.622, Kelvin = 273.15, Kappa = Rd / Cp;
        /// <summary>Dry-adiabatic lapse rate, K per m.</summary>
        public const double DryLapse = G / Cp;

        public static double VapourPressure(double tC) => 611.2 * Math.Exp(17.67 * tC / (tC + 243.5));
        /// <summary>Mixing ratio of air whose dew point is tC. Capped where water vapour would be half of the pressure, which only near-vacuum inputs reach.</summary>
        public static double MixingRatio(double tC, double p) { double e = Math.Min(VapourPressure(tC), 0.5 * p); return Eps * e / (p - e); }
        public static double Dewpoint(double w, double p)
        {
            double e = Math.Max(w, 1e-7) * p / (Eps + Math.Max(w, 1e-7)), l = Math.Log(e / 611.2); return 243.5 * l / (17.67 - l);
        }
        public static double VirtualK(double tK, double w) => tK * (1.0 + w / Eps) / (1.0 + w);
        /// <summary>Temperature at which a parcel lifted dry-adiabatically saturates (Bolton 1980, eq. 15).</summary>
        public static double LclTemperatureK(double tK, double tdK) => 1.0 / (1.0 / (tdK - 56.0) + Math.Log(tK / tdK) / 800.0) + 56.0;
        /// <summary>Pseudo-adiabatic dT/dp (K per Pa) of saturated air.</summary>
        public static double MoistDtDp(double tK, double p)
        {
            double ws = MixingRatio(tK - Kelvin, p);
            return (Rd * tK + Lv * ws) / (Cp + Lv * Lv * ws * Eps / (Rd * tK * tK)) / p;
        }
        /// <summary>Moves a saturated parcel from p0 to p1 with a midpoint step. Accurate to about 0.01 K for 10 hPa steps.</summary>
        public static double MoistStep(double tK, double p0, double p1)
        {
            double pm = 0.5 * (p0 + p1), tm = tK + MoistDtDp(tK, p0) * (pm - p0); return tK + MoistDtDp(tm, pm) * (p1 - p0);
        }
    }
}
