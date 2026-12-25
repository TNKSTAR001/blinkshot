using System;

namespace PrairieStatic.Sim
{
    /// <summary>What a workstation shows for one spot on the map: the value, how old it is and how high the beam was.</summary>
    public struct RadarReading { public float Value, BeamHeight, Range, BearingDeg, Age; public int Ray, Gate; public bool Valid; }

    /// <summary>Turns stored sweeps into the products a person looks at. Pure functions of the sweep; nothing here knows the true weather.</summary>
    public static class RadarProducts
    {
        /// <summary>
        /// Value of a product in one gate, NaN for no signal. Storm-relative velocity takes the storm's own motion out of the measured speed and folds
        /// the result again, so ambiguous gates stay ambiguous. Rain totals live in <see cref="RadarSystem.RainTotals"/>, not in a sweep.
        /// </summary>
        public static float Value(RadarScan scan, RadarProduct product, int ray, int gate, Vec2 stormMotion, float nyquist)
        {
            if (scan == null || scan.Reflectivity == null || ray < 0 || gate < 0 || ray >= scan.Rays || gate >= scan.Gates) return float.NaN; int i = ray * scan.Gates + gate;
            switch (product)
            {
                case RadarProduct.Reflectivity: return scan.Reflectivity[i];
                case RadarProduct.Velocity: return scan.Velocity[i];
                case RadarProduct.CorrelationCoefficient: return scan.Correlation[i];
                case RadarProduct.SpectrumWidth: return scan.Width[i];
                case RadarProduct.StormRelativeVelocity:
                    float v = scan.Velocity[i]; if (float.IsNaN(v)) return v; float az = RadarGeometry.RayAzimuth(scan.Rays, ray), along = (stormMotion.X * MathF.Sin(az) + stormMotion.Y * MathF.Cos(az)) * MathF.Cos(scan.Tilt * MathX.Deg2Rad);
                    return RadarReceiver.Fold(v - along, nyquist);
                default: return float.NaN;
            }
        }

        /// <summary>Value picker: reads the gate over a map position.</summary>
        public static RadarReading Read(RadarSiteDef site, RadarScan scan, RadarProduct product, Vec2 position, Vec2 stormMotion, double now)
        {
            var r = new RadarReading { Value = float.NaN }; if (site == null || scan == null) return r; Vec2 d = position - site.Position.XZ; r.Range = d.Length; r.BearingDeg = MathX.Bearing(d) * MathX.Rad2Deg;
            r.BeamHeight = site.AntennaHeight + RadarGeometry.Rise(scan.Tilt, RadarGeometry.SlantRange(scan.Tilt, r.Range));
            if (!RadarGeometry.TryLocate(site, scan, position, out r.Ray, out r.Gate)) return r;
            r.Valid = true; r.Age = (float)(now - scan.RayTime(r.Ray)); r.Value = Value(scan, product, r.Ray, r.Gate, stormMotion, site.Nyquist); return r;
        }

        /// <summary>
        /// Where a marker may be after some time, m from its projected position. Position is known to about a beam width, storm motion to a few m/s,
        /// so the circle grows with time.
        /// </summary>
        public static float ProjectionUncertainty(RadarSiteDef site, in RadarMarker marker, float seconds)
        {
            float range = Vec2.Distance(site.Position.XZ, marker.Position); return MathF.Max(150f, 0.5f * RadarGeometry.BeamWidthAt(site, range)) + MathF.Abs(seconds) * MathX.Lerp(6f, 2.5f, marker.Confidence);
        }
    }
}
