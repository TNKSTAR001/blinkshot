using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Outside pressure on panels as a multiple of q = 1/2 rho V^2 at the panel. One curve over the angle between wind and face covers windward
    /// walls (+0.8), side walls (-0.75), leeward faces (-0.5) and roof slopes in between; strips along free edges add suction when the wind
    /// comes across that edge, most where two such edges meet. Values follow the building-code tables for low buildings (fields -0.9, edges -1.8, corners -2.8).
    /// </summary>
    internal static class WindPressure
    {
        // cosine between the direction the wind comes from and the outward normal, pressure coefficient
        static readonly LinearCurve FaceCurve = new LinearCurve(-1f, -0.50f, -0.7f, -0.58f, -0.38f, -0.62f, -0.1f, -0.70f, 0f, -0.75f, 0.1f, -0.72f, 0.2f, -0.58f, 0.3f, -0.38f, 0.385f, -0.22f, 0.5f, 0.05f, 0.6f, 0.22f, 0.707f, 0.40f, 0.87f, 0.64f, 1f, 0.80f);
        // distance behind the upwind edge in roof heights, multiplier on suction over surfaces that lie along the wind
        static readonly LinearCurve RoofReach = new LinearCurve(0f, 1.2f, 0.9f, 1.2f, 1.6f, 0.78f, 2.6f, 0.5f, 5f, 0.4f);
        static readonly LinearCurve WallReach = new LinearCurve(0f, 1.05f, 0.9f, 1.0f, 1.6f, 0.8f, 2.6f, 0.6f, 5f, 0.45f);
        static readonly float[] Face40 = Tabulate(FaceCurve, -1f, 1f, 80), Roof50 = Tabulate(RoofReach, 0f, 5f, 50), Wall50 = Tabulate(WallReach, 0f, 5f, 50);

        static float[] Tabulate(LinearCurve c, float lo, float hi, int n) { var t = new float[n + 2]; for (int i = 0; i <= n + 1; i++) t[i] = c.Evaluate(lo + (hi - lo) * i / n); return t; }
        static float Look(float[] t, float u) { u = MathX.Clamp(u, 0f, t.Length - 2); int i = (int)u; return t[i] + (t[i + 1] - t[i]) * (u - i); }

        public static float OnFace(float cosine) => Look(Face40, (cosine + 1f) * 40f);

        /// <summary>0 when the wind runs along or away from an edge, 1 when it comes across it at more than about 35 degrees.</summary>
        static float Across(float cosine) => MathX.SmoothStep(0.1f, 0.6f, cosine);

        /// <param name="toward">Unit direction the wind blows toward, structure space, horizontal.</param>
        /// <param name="cosine">Cosine between where the wind comes from and the panel's outward normal, in three dimensions.</param>
        /// <param name="behind">Distance of the panel behind the upwind edge of the building, in mean roof heights.</param>
        /// <param name="aspect">Building length along the wind over its width across it.</param>
        /// <param name="frame">Coefficient that acts at the same moment over the whole panel group and reaches the frame.</param>
        /// <param name="local">Peak coefficient over this panel alone, for its own fasteners.</param>
        public static void Panel(in AeroPatch p, Vec2 toward, float cosine, float behind, float aspect, float area, out float frame, out float local)
        {
            float cp = OnFace(cosine); bool roof = p.Kind == AeroKind.Roof;
            if (cp < 0f)
            {
                float along = 1f - MathX.SmoothStep(0.15f, 0.38f, MathF.Abs(cosine)), wake = MathX.Lerp(1f, 0.6f, MathX.Saturate((aspect - 1f) / 1.5f));
                cp *= MathX.Lerp(wake, Look(roof ? Roof50 : Wall50, behind * 10f), along);
            }
            frame = local = cp; float fade = 1f - MathX.SmoothStep(0.30f, 0.62f, cosine); if (fade <= 0f) return;
            float a = Vec2.Dot(toward, p.AxisA), b = Vec2.Dot(toward, p.AxisB), ea = p.EdgeAPlus * Across(-a) + p.EdgeAMinus * Across(a), extra;
            if (!roof) extra = 0.7f * ea;
            else
            {
                float eb = p.EdgeBPlus * Across(-b), over = p.EdgeBMinus * Across(b); if (!p.RidgeAtB) { eb += over; over = 0f; }
                float corner = ea * eb; extra = 0.9f * (ea + eb - corner) + corner + 0.45f * over;
            }
            // a peak that covers a hand's breadth does not cover a whole sheet: code curves fall by a quarter per decade of area
            extra *= fade * MathX.Clamp(1f - 0.25f * MathF.Log10(MathF.Max(0.93f, area) / 0.93f), 0.6f, 1f); local -= extra; frame -= extra * 0.6f;
        }
    }
}
