using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Radial shape of a vortex and the pressure field that balances it. Pure functions of x = radius / core radius.
    ///
    /// Tangential speed is Vtan * Shape(x). The family is Wood and White (2011) with rounding parameter 1/2:
    ///     Shape(x) = x * sqrt((1 + a) / (a + x^(2 + 2a)))
    /// Linear in x at the axis (solid-body core), a single maximum of exactly 1 at x = 1, decay as x^-a outside, and every
    /// derivative is continuous. A true Rankine vortex has a corner at x = 1 that shows up as a kink in every load history.
    ///
    /// Everything is written in u = x*x and q = u^(1 + a), so the caller pays for one logarithm and one exponential and never
    /// divides by a radius.
    /// </summary>
    public static class VortexProfile
    {
        /// <summary>Range of outer decay exponents the pressure table covers. Mobile radar profiles cluster between 0.6 and 0.9.</summary>
        public const float MinDecay = 0.55f, MaxDecay = 1.05f;

        const int DecayRows = 11, Columns = 48;
        const float DecayStep = (MaxDecay - MinDecay) / (DecayRows - 1);
        /// <summary>Beyond this u the deficit has a rapidly converging closed form; the table only covers the inner region.</summary>
        const float TableEnd = 3f;
        const float CellSize = TableEnd / Columns;
        /// <summary>Dimensionless deficit [row * (Columns + 1) + column]. Filled once from the integral, never written again.</summary>
        static readonly float[] Table = BuildTable();

        /// <summary>u^(1 + a), 0 on the axis.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float PowerTerm(float u, float decay) => u > 1e-9f ? MathF.Exp((1f + decay) * MathF.Log(u)) : 0f;

        /// <summary>Shape(x) / x. Finite on the axis, which is what keeps every force bounded there.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ShapeOverX(float q, float decay) => MathF.Sqrt((1f + decay) / (decay + q));

        /// <summary>Tangential speed as a fraction of the peak at x core radii from the axis.</summary>
        public static float Shape(float x, float decay)
        {
            float u = x * x; return x * ShapeOverX(PowerTerm(u, decay), decay);
        }

        /// <summary>
        /// Pressure deficit in units of density * Vtan^2 from cyclostrophic balance: the integral of Shape^2 / x from x outward.
        /// About 1.9 at the axis for a = 0.7 (a sharp-cornered Rankine vortex would give 1.0 to 1.2).
        /// </summary>
        public static float Deficit(float u, float q, float decay)
        {
            if (u >= TableEnd)
            {
                // Series of the outer integral in 1/q; the first three terms are good to 0.1 % from u = 3 outward.
                float n = 1f + decay, inv = 1f / q;
                return n / (2f * decay) * u * inv * (1f - inv * decay * decay / (1f + 2f * decay) * (1f - inv * decay * (1f + 2f * decay) / (2f + 3f * decay)));
            }
            float r = (MathX.Clamp(decay, MinDecay, MaxDecay) - MinDecay) / DecayStep; int row = (int)r; if (row > DecayRows - 2) row = DecayRows - 2; r -= row;
            float c = u / CellSize; int col = (int)c; if (col > Columns - 1) col = Columns - 1; c -= col;
            int at = row * (Columns + 1) + col;
            float lo = Table[at] + (Table[at + 1] - Table[at]) * c, hi = Table[at + Columns + 1] + (Table[at + Columns + 2] - Table[at + Columns + 1]) * c;
            return lo + (hi - lo) * r;
        }

        /// <summary>Deficit at the axis in units of density * Vtan^2, in closed form.</summary>
        public static float CentreDeficit(float decay)
        {
            float n = 1f + decay; return 0.5f * MathF.Pow(decay, 1f / n - 1f) * MathX.Pi / MathF.Sin(MathX.Pi / n);
        }

        /// <summary>Radius in core radii where the deficit has fallen to the given dimensionless value; 0 when the axis never reaches it.</summary>
        public static float RadiusOfDeficit(float deficit, float decay)
        {
            if (deficit >= Deficit(0f, 0f, decay)) return 0f; if (deficit <= 0f) return float.PositiveInfinity;
            float edge = Deficit(TableEnd, PowerTerm(TableEnd, decay), decay);
            if (deficit < edge)
            {
                float n = 1f + decay, u = MathF.Pow(n / (2f * decay * deficit), 1f / decay);
                // one correction for the second term of the tail series
                float q = PowerTerm(u, decay); u = MathF.Pow(n / (2f * decay * deficit) * (1f - decay * decay / ((1f + 2f * decay) * q)), 1f / decay); return MathF.Sqrt(MathF.Max(TableEnd, u));
            }
            // The table falls steadily with u and is linear inside a cell: find the cell, then solve for the exact place in it.
            float r = (MathX.Clamp(decay, MinDecay, MaxDecay) - MinDecay) / DecayStep; int row = (int)r; if (row > DecayRows - 2) row = DecayRows - 2; r -= row; int lo = 0, hi = Columns, at = row * (Columns + 1);
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (Cell(at + mid, r) > deficit) lo = mid; else hi = mid; }
            float d0 = Cell(at + lo, r), d1 = Cell(at + hi, r), c = d0 > d1 ? MathX.Saturate((d0 - deficit) / (d0 - d1)) : 0f; return MathF.Sqrt((lo + c) * CellSize);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Cell(int at, float r) => Table[at] + (Table[at + Columns + 1] - Table[at]) * r;

        /// <summary>
        /// Share of the inflow that still points inward at x: 1 outside, falling toward the axis inside the core. A hollow of 0
        /// lets air converge all the way to the axis (one-celled, low swirl); about 1 turns it upward in a ring near the core wall.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float InflowReach(float u, float hollow) => (u + AxisFloor) / (u + AxisFloor + hollow);

        /// <summary>
        /// Vertical speed that continuity demands above converging inflow, up to the factor (inflow * layer depth / core radius).
        /// This is (1/x) d(x * Shape * InflowReach)/dx written without a division by x, so the ring of rising air sits exactly
        /// where the inflow stops.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float UpdraftShape(float u, float q, float decay, float hollow, float shapeOverX)
        {
            float a = u + AxisFloor, b = a + hollow;
            return shapeOverX * (a / b) * (2f - (1f + decay) * q / (decay + q) + 2f * u * hollow / (a * b));
        }

        /// <summary>Largest value of UpdraftShape over x, so an updraft can be stated as a fraction of Vtan.</summary>
        public static float UpdraftPeak(float decay, float hollow)
        {
            float best = 0f;
            for (int i = 0; i <= 12; i++) { float x = i * 0.1f, u = x * x, q = PowerTerm(u, decay), w = UpdraftShape(u, q, decay, hollow, ShapeOverX(q, decay)); if (w > best) best = w; }
            return best;
        }

        /// <summary>Keeps the hollow-core terms regular on the axis; 0.02 in u is 0.14 core radii.</summary>
        const float AxisFloor = 0.02f;

        static float[] BuildTable()
        {
            var t = new float[DecayRows * (Columns + 1)]; const int sub = 8;
            for (int row = 0; row < DecayRows; row++)
            {
                double a = MinDecay + row * (double)DecayStep, n = 1 + a;
                double centre = 0.5 * Math.Pow(a, 1 / n - 1) * Math.PI / Math.Sin(Math.PI / n), sum = 0, h = CellSize / (double)(2 * sub);
                t[row * (Columns + 1)] = (float)centre;
                for (int c = 0; c < Columns; c++)
                {
                    // Simpson over one cell of (n / 2) / (a + v^n)
                    double u0 = c * (double)CellSize, acc = Inner(u0, a, n) + Inner(u0 + CellSize, a, n);
                    for (int k = 1; k < 2 * sub; k++) acc += Inner(u0 + k * h, a, n) * ((k & 1) == 1 ? 4 : 2);
                    sum += acc * h / 3; t[row * (Columns + 1) + c + 1] = (float)(centre - sum);
                }
            }
            return t;
        }
        static double Inner(double v, double a, double n) => 0.5 * n / (a + (v > 0 ? Math.Pow(v, n) : 0));
    }
}
