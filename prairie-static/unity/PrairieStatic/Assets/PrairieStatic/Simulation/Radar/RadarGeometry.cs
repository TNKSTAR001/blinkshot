using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Where a radar beam goes and how sweep arrays map onto the ground. The radar, the workstation map and the tests all use these
    /// functions so a gate is drawn where it was measured. Ray 0 points north and rays run clockwise; ray and gate indices name the
    /// CENTRE of their cell, and FirstGate is the slant range to the centre of gate 0.
    /// </summary>
    public static class RadarGeometry
    {
        /// <summary>4/3 of the mean earth radius (6371 km), m. Standard refraction bends a low beam slightly downward; pretending the earth
        /// is a third larger and the beam straight gives the same height (Doviak and Zrnic, 1993).</summary>
        public const double EffectiveEarthRadius = 8494667.0;

        /// <summary>Rise of the beam centre above the antenna at a slant range, m.</summary>
        public static float Rise(float tiltDeg, float slantRange)
        {
            // sqrt(a^2 + r^2 + 2 r a sin) - a, rewritten so two numbers near 8.5 million are never subtracted
            double r = slantRange, a = EffectiveEarthRadius, n = r * r + 2.0 * r * a * Math.Sin(tiltDeg * (Math.PI / 180.0));
            return (float)(n / (Math.Sqrt(a * a + n) + a));
        }

        /// <summary>Distance along the ground to the point below the beam, m.</summary>
        public static float GroundRange(float tiltDeg, float slantRange)
        {
            double a = EffectiveEarthRadius, c = slantRange * Math.Cos(tiltDeg * (Math.PI / 180.0));
            return (float)(a * Math.Asin(c / (a + Rise(tiltDeg, slantRange))));
        }

        /// <summary>Slant range that lies above a ground range, m. Inverse of GroundRange to within a metre at any range in use.</summary>
        public static float SlantRange(float tiltDeg, float groundRange)
        {
            float r = groundRange / MathF.Max(0.05f, MathF.Cos(tiltDeg * MathX.Deg2Rad));
            for (int i = 0; i < 3; i++) r += (groundRange - GroundRange(tiltDeg, r)) / MathF.Max(0.05f, MathF.Cos(tiltDeg * MathX.Deg2Rad));
            return r;
        }

        /// <summary>Compass bearing of a ray's centre, radians.</summary>
        public static float RayAzimuth(int rays, int ray) => ray * (MathX.TwoPi / Math.Max(1, rays));

        /// <summary>Ray whose cell contains a compass bearing.</summary>
        public static int RayAt(int rays, float azimuth)
        {
            rays = Math.Max(1, rays); int i = (int)MathF.Floor(MathX.WrapTwoPi(azimuth) / MathX.TwoPi * rays + 0.5f); return i >= rays ? i - rays : i;
        }

        public static float GateRange(RadarScan scan, int gate) => scan.FirstGate + gate * scan.GateSpacing;

        /// <summary>Ground position (east, north) of a gate centre.</summary>
        public static Vec2 GatePosition(RadarSiteDef site, RadarScan scan, int ray, int gate)
            => site.Position.XZ + MathX.FromBearing(RayAzimuth(scan.Rays, ray)) * GroundRange(scan.Tilt, GateRange(scan, gate));

        /// <summary>Finds the gate over a map position. False when the point is inside the first gate or beyond the last.</summary>
        public static bool TryLocate(RadarSiteDef site, RadarScan scan, Vec2 position, out int ray, out int gate)
        {
            ray = gate = 0; if (site == null || scan == null || scan.Gates <= 0 || scan.Rays <= 0 || !(scan.GateSpacing > 0f)) return false;
            Vec2 d = position - site.Position.XZ; float slant = SlantRange(scan.Tilt, d.Length);
            ray = RayAt(scan.Rays, MathX.Bearing(d)); gate = (int)MathF.Floor((slant - scan.FirstGate) / scan.GateSpacing + 0.5f);
            return gate >= 0 && gate < scan.Gates;
        }

        /// <summary>Width of one ray's half-power beam at a range, m. This is the detail limit: features smaller than this are smeared.</summary>
        public static float BeamWidthAt(RadarSiteDef site, float slantRange) => slantRange * site.BeamWidth * MathX.Deg2Rad;
    }
}
