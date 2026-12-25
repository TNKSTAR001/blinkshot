using System;

namespace PrairieStatic.Sim
{
    /// <summary>The profile on a fine, even grid, and the parcel and wind integrals over it. Built once per scenario.</summary>
    internal sealed class SoundingColumn
    {
        public const double Dz = 50.0;
        public const int Count = 361; // 0 to 18 km
        /// <summary>Temperature and dew point deg C, pressure Pa, mixing ratio kg/kg, wind east and north m/s, all at i * Dz above ground.</summary>
        public readonly double[] T = new double[Count], Td = new double[Count], P = new double[Count], W = new double[Count], U = new double[Count], V = new double[Count];
        readonly double _mixedTop, _nose;

        public SoundingColumn(EnvironmentDef d, float[] hodograph)
        {
            // Keep authored values inside what the formulas can represent, so a typo gives a dull day and not a NaN.
            double ts = Clamp(d.SurfaceTemperature, -40, 50, 25), tds = Math.Min(Clamp(d.SurfaceDewpoint, -50, 32, 10), ts - 0.2), ps = Clamp(d.SurfacePressure, 60000, 108000, 96000);
            double lapse = Clamp(d.LapseRate, 4, 9.6, 7) * 1e-3, trop = Clamp(d.TropopauseHeight, 7000, 17000, 12000); _nose = Clamp(d.CapHeight, 300, 4000, 1500);
            double lidTop = _nose + SoundingBuilder.LidDepth, tLidTop = Clamp(d.CapTemperature, -40, 45, 13);

            // Late-day surface layer: the lowest tens of metres are half a degree warmer than the well-mixed air above.
            const double skin = 0.5; double w0 = Thermo.MixingRatio(tds, ps);
            double tk = ts - skin + Thermo.Kelvin, lclK = Thermo.LclTemperatureK(tk, Math.Min(tds + Thermo.Kelvin, tk - 0.1)); double lcl = Math.Max(50, (tk - lclK) / Thermo.DryLapse);
            _mixedTop = Math.Max(100, Math.Min(0.94 * lcl, _nose - 250)); double wTop = w0 * 0.96;
            // With a low cloud base the moist layer still reaches up to the lid; it is just cloudy in its upper part.
            double moistTop = Math.Max(_mixedTop, _nose - 620);

            P[0] = ps;
            for (int i = 0; i < Count; i++)
            {
                double z = i * Dz, dry = ts - skin * (1 - Math.Exp(-z / 40)) - Thermo.DryLapse * z, lid = Lid(z, lidTop, tLidTop, lapse, trop), t;
                if (z <= _mixedTop) t = dry;
                else if (z < _nose) { double k = (z - _mixedTop) / (_nose - _mixedTop), dryTop = ts - skin - Thermo.DryLapse * _mixedTop, nose = Lid(_nose, lidTop, tLidTop, lapse, trop); t = dryTop + (nose - dryTop) * k + 0.8 * Math.Sin(Math.PI * k) * (1 - 0.35 * k); }
                else t = lid;
                // Anything steeper than the dry adiabat overturns at once, so a cool lid simply lets the mixed layer deepen through it.
                T[i] = Math.Max(t, dry);
                if (i > 0) P[i] = P[i - 1] * Math.Exp(-Thermo.G * Dz / (Thermo.Rd * Thermo.VirtualK(0.5 * (T[i] + T[i - 1]) + Thermo.Kelvin, W[i - 1])));

                double ws = Thermo.MixingRatio(T[i], P[i]), w;
                if (z <= _mixedTop) w = w0 + (wTop - w0) * z / _mixedTop;
                else
                {
                    // Elevated mixed layer: dry at its base, relatively moister toward its top, then a dry upper troposphere.
                    double free = Math.Min(LidMixingRatio(ps, lidTop, tLidTop, lapse, trop), ws * FreeHumidity(z, trop)), k = Smooth((z - moistTop) / Math.Max(150, (_nose - moistTop) * 0.8)); w = wTop + (free - wTop) * k;
                }
                W[i] = Math.Min(w, ws * 0.97); Td[i] = Math.Min(T[i], Thermo.Dewpoint(W[i], P[i]));
            }
            BuildWind(hodograph);
        }

        static double Clamp(double v, double lo, double hi, double fallback) => double.IsNaN(v) || double.IsInfinity(v) ? fallback : v < lo ? lo : v > hi ? hi : v;
        static double Smooth(double t) { t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }
        /// <summary>Elevated mixed layer: authored lapse rate through mid levels, easing by a fifth toward the tropopause, near isothermal above.</summary>
        static double Lid(double z, double lidTop, double tLidTop, double lapse, double trop)
        {
            const double ease = 5600; double top = Math.Min(z, trop), t = tLidTop - lapse * (top - lidTop); if (top > ease && trop > ease + 1) { double x = top - ease; t += 0.20 * lapse * x * Math.Sqrt(Math.Min(1, x / (trop - ease))); }
            if (z > trop) t += 1.0e-3 * (z - trop); return t;
        }
        double LidMixingRatio(double ps, double lidTop, double tLidTop, double lapse, double trop) { double tn = Lid(_nose, lidTop, tLidTop, lapse, trop), pn = ps * Math.Exp(-_nose / 8600.0); return 0.42 * Thermo.MixingRatio(tn, pn); }
        static double FreeHumidity(double z, double trop) => z < 5500 ? 0.68 : z < trop ? 0.68 - 0.30 * (z - 5500) / (trop - 5500) : Math.Max(0.05, 0.38 - 0.33 * (z - trop) / 1500);

        /// <summary>Monotone cubic (Fritsch-Carlson) through the control points, separately in each component, so the hodograph is smooth and never overshoots.</summary>
        void BuildWind(float[] hodo)
        {
            int n = hodo.Length / 3; var z = new double[n]; var u = new double[n]; var v = new double[n]; int m = 0;
            for (int i = 0; i < n; i++)
            {
                double h = hodo[i * 3]; float from = hodo[i * 3 + 1], speed = hodo[i * 3 + 2]; if (!(h >= 0 && h < 40000) || !(MathF.Abs(from) <= 720f) || !(speed >= 0f && speed <= 150f)) continue; // also rejects NaN
                if (m > 0 && h <= z[m - 1] + 1) continue; // heights must increase; ignore repeats
                Vec2 w = MathX.WindVector(from, speed); z[m] = h; u[m] = w.X; v[m] = w.Y; m++;
            }
            if (m == 0) { BuildWind(SoundingBuilder.DefaultHodograph()); return; }
            double[] mu = Slopes(z, u, m), mv = Slopes(z, v, m); int s = 0;
            for (int i = 0; i < Count; i++)
            {
                double h = i * Dz; if (h <= z[0]) { U[i] = u[0]; V[i] = v[0]; continue; } if (h >= z[m - 1]) { U[i] = u[m - 1]; V[i] = v[m - 1]; continue; }
                while (z[s + 1] < h) s++; double dz = z[s + 1] - z[s], t = (h - z[s]) / dz; U[i] = Hermite(u[s], mu[s] * dz, u[s + 1], mu[s + 1] * dz, t); V[i] = Hermite(v[s], mv[s] * dz, v[s + 1], mv[s + 1] * dz, t);
            }
        }
        static double Hermite(double a, double ma, double b, double mb, double t) { double t2 = t * t, t3 = t2 * t; return a * (2 * t3 - 3 * t2 + 1) + ma * (t3 - 2 * t2 + t) + b * (3 * t2 - 2 * t3) + mb * (t3 - t2); }
        static double[] Slopes(double[] x, double[] y, int n)
        {
            var m = new double[Math.Max(n, 1)]; if (n < 2) return m;
            for (int i = 0; i < n; i++)
            {
                double a = i > 0 ? (y[i] - y[i - 1]) / (x[i] - x[i - 1]) : 0, b = i < n - 1 ? (y[i + 1] - y[i]) / (x[i + 1] - x[i]) : 0;
                if (i == 0) m[i] = b; else if (i == n - 1) m[i] = a; else if (a * b <= 0) m[i] = 0; else { double ha = x[i] - x[i - 1], hb = x[i + 1] - x[i], w1 = 2 * hb + ha, w2 = hb + 2 * ha; m[i] = (w1 + w2) / (w1 / a + w2 / b); }
            }
            return m;
        }

        // ---------------------------------------------------------------- lookups

        public double At(double[] field, double z)
        {
            double f = z / Dz; if (!(f > 0)) return field[0]; int i = (int)f; if (i >= Count - 1) return field[Count - 1]; return field[i] + (field[i + 1] - field[i]) * (f - i);
        }
        public double HeightOfPressure(double p) { for (int i = 1; i < Count; i++) if (P[i] <= p) return (i - 1 + (P[i - 1] - p) / (P[i - 1] - P[i])) * Dz; return (Count - 1) * Dz; }
        public Vec2 Wind(double z) => new Vec2((float)At(U, z), (float)At(V, z));
        /// <summary>Unweighted layer-mean wind, as used by Bunkers.</summary>
        public Vec2 MeanWind(double z0, double z1)
        {
            double su = 0, sv = 0; int n = 0; for (int i = 0; i < Count; i++) { double z = i * Dz; if (z < z0 - 1 || z > z1 + 1) continue; su += U[i]; sv += V[i]; n++; }
            return n > 0 ? new Vec2((float)(su / n), (float)(sv / n)) : Wind(z0);
        }
        /// <summary>Storm-relative helicity from the surface to a height for a storm motion: twice the area swept on the hodograph, positive for veering.</summary>
        public double Helicity(double top, Vec2 c)
        {
            double sum = 0; for (int i = 1; i < Count && i * Dz <= top + 1; i++) { double u0 = U[i - 1] - c.X, v0 = V[i - 1] - c.Y, u1 = U[i] - c.X, v1 = V[i] - c.Y; sum += u1 * v0 - u0 * v1; }
            return sum;
        }

        // ---------------------------------------------------------------- parcels

        internal struct Parcel { public double Cape, Cin, Lcl, Lfc, El, T500; }

        /// <summary>
        /// Lifts a parcel from the surface with virtual temperature correction and no water loading. The LFC and EL bound the deepest-energy buoyant layer;
        /// CIN is all negative area below that LFC. With no buoyant layer CAPE, LFC and EL are 0 and CIN is the negative area in the lowest 3 km.
        /// </summary>
        public Parcel Lift(double tC, double w)
        {
            double t0 = tC + Thermo.Kelvin, td = Math.Min(Thermo.Dewpoint(w, P[0]) + Thermo.Kelvin, t0 - 1e-3), tl = Thermo.LclTemperatureK(t0, td), pl = P[0] * Math.Pow(tl / t0, 1.0 / Thermo.Kappa);
            var r = new Parcel { Lcl = HeightOfPressure(pl) }; double t = t0, prevB = 0, p500 = 50000, area = 0, best = 0, neg = 0, negAtStart = 0, neg3 = 0, start = 0, prevT = t0;
            bool inside = false; r.T500 = double.NaN;
            for (int i = 0; i < Count; i++)
            {
                double p = P[i], wp;
                if (p >= pl) { t = t0 * Math.Pow(p / P[0], Thermo.Kappa); wp = w; }
                else { double from = i > 0 && P[i - 1] < pl ? P[i - 1] : pl; if (from == pl) t = tl; t = Thermo.MoistStep(t, from, p); wp = Thermo.MixingRatio(t - Thermo.Kelvin, p); }
                if (double.IsNaN(r.T500) && p <= p500 && i > 0) r.T500 = prevT + (t - prevT) * (P[i - 1] - p500) / (P[i - 1] - p) - Thermo.Kelvin;
                double te = Thermo.VirtualK(T[i] + Thermo.Kelvin, W[i]), b = Thermo.G * (Thermo.VirtualK(t, wp) - te) / te;
                if (i > 0)
                {
                    double z0 = (i - 1) * Dz, cross = prevB * b < 0 ? prevB / (prevB - b) : 1.0, a1 = 0.5 * prevB * cross * Dz, a2 = cross < 1 ? 0.5 * b * (1 - cross) * Dz : 0; if (cross >= 1) a1 = 0.5 * (prevB + b) * Dz;
                    Add(a1, z0, z0 + cross * Dz); if (a2 != 0) Add(a2, z0 + cross * Dz, i * Dz);
                    if (i * Dz <= 3000) neg3 = neg;
                }
                prevB = b; prevT = t;
            }
            if (inside) Close((Count - 1) * Dz); if (double.IsNaN(r.T500)) r.T500 = t - Thermo.Kelvin; if (best <= 0) r.Cin = 0 - neg3; r.Cape = best; return r;

            void Add(double a, double from, double to)
            {
                if (a >= 0) { if (!inside) { inside = true; start = from; area = 0; negAtStart = neg; } area += a; }
                else { if (inside) Close(from); neg += a; }
            }
            void Close(double at) { inside = false; if (area > best) { best = area; r.Lfc = Math.Max(start, r.Lcl); r.El = Math.Max(at, r.Lfc); r.Cin = 0 - negAtStart; } }
        }
        /// <summary>Mean potential temperature and mixing ratio of the lowest 100 hPa, returned as surface values.</summary>
        public void MixedParcel(out double tC, out double w)
        {
            double sumT = 0, sumW = 0, sumP = 0; for (int i = 1; i < Count && P[i - 1] > P[0] - 10000; i++)
            {
                double dp = P[i - 1] - Math.Max(P[i], P[0] - 10000), pm = 0.5 * (P[i - 1] + P[i]), th = (0.5 * (T[i] + T[i - 1]) + Thermo.Kelvin) * Math.Pow(P[0] / pm, Thermo.Kappa);
                sumT += th * dp; sumW += 0.5 * (W[i] + W[i - 1]) * dp; sumP += dp;
            }
            tC = sumT / sumP - Thermo.Kelvin; w = sumW / sumP;
        }

        public Sounding ToSounding(string name)
        {
            var s = new Sounding { Name = name ?? "Forecast sounding" };
            // Close spacing where the lid and the low-level jet are, coarser aloft; about sixty levels for the panel to draw.
            int n = 0; for (int i = 0; i < Count; i++) if (Keep(i)) n++; s.Levels = new SoundingLevel[n]; n = 0;
            for (int i = 0; i < Count; i++) if (Keep(i)) s.Levels[n++] = new SoundingLevel { Height = (float)(i * Dz), Pressure = (float)P[i], Temperature = (float)T[i], Dewpoint = (float)Td[i], Wind = new Vec2((float)U[i], (float)V[i]) };

            Parcel sb = Lift(T[0], W[0]); MixedParcel(out double tm, out double wm); Parcel ml = Lift(tm, wm);
            s.SbCape = (float)sb.Cape; s.SbCin = (float)sb.Cin; s.MlCape = (float)ml.Cape; s.MlCin = (float)ml.Cin; s.LclHeight = (float)ml.Lcl; s.LfcHeight = (float)ml.Lfc; s.ElHeight = (float)ml.El;
            double z7 = HeightOfPressure(70000), z5 = HeightOfPressure(50000); s.LiftedIndex = (float)(At(T, z5) - ml.T500); s.LapseRate75 = (float)((At(T, z7) - At(T, z5)) / (z5 - z7) * 1000);
            double pw = 0; for (int i = 1; i < Count; i++) pw += 0.5 * (W[i] + W[i - 1]) * (P[i - 1] - P[i]) / Thermo.G; s.PrecipitableWater = (float)pw;

            Vec2 sfc = Wind(0), mean = MeanWind(0, 6000), sh = MeanWind(5500, 6000) - MeanWind(0, 500), dir = sh.Normalized, right = new Vec2(dir.Y, -dir.X);
            s.MeanWind06 = mean; s.StormMotionRight = mean + right * SoundingBuilder.BunkersDeviation; s.StormMotionLeft = mean - right * SoundingBuilder.BunkersDeviation;
            s.Shear01 = (Wind(1000) - sfc).Length; s.Shear06 = (Wind(6000) - sfc).Length; s.Srh01 = (float)Helicity(1000, s.StormMotionRight); s.Srh03 = (float)Helicity(3000, s.StormMotionRight);

            // Composites after Thompson et al. (2003, 2004) with fixed layers and the operational limits: supercell uses 0-3 km helicity over 50 and 0-6 km
            // shear over 20 (none below 10, no more than 1); significant tornado uses 0-1 km helicity over 150 and shear over 20 (none below 12.5, at most 1.5).
            float scShear = s.Shear06 < 10f ? 0f : MathF.Min(s.Shear06 / 20f, 1f); s.SupercellComposite = MathF.Max(0f, s.SbCape / 1000f * (s.Srh03 / 50f) * scShear);
            float lclTerm = MathX.Saturate((2000f - (float)sb.Lcl) / 1000f), shearTerm = s.Shear06 < 12.5f ? 0f : MathF.Min(s.Shear06, 30f) / 20f;
            s.TornadoComposite = MathF.Max(0f, s.SbCape / 1500f * lclTerm * (s.Srh01 / 150f) * shearTerm); return s;
        }
        static bool Keep(int i) { double z = i * Dz; return z <= 2500 ? i % 2 == 0 : z <= 6000 ? i % 5 == 0 : i % 10 == 0; }
    }
}
