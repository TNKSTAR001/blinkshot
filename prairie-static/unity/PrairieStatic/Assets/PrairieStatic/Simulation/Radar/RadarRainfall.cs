using System;

namespace PrairieStatic.Sim
{
    /// <summary>Radar-estimated rain since the start on a polar grid of its own, coarser than the sweeps. Rays start at north and run clockwise.</summary>
    public sealed class RadarRainMap
    {
        public int Rays, Gates; public float GateSpacing, FirstGate;
        /// <summary>Hundredths of a millimetre, [ray * Gates + gate].</summary>
        public ushort[] Hundredths;
        public float Millimetres(int ray, int gate) => ray < 0 || gate < 0 || ray >= Rays || gate >= Gates ? float.NaN : Hundredths[ray * Gates + gate] * 0.01f;
    }

    /// <summary>
    /// Rain accumulation as the radar believes it: the lowest tilt's echo converted with Z = 300 R^1.4 and summed between sweeps. It differs from
    /// what fell. Hail is capped at 53 dBZ so it does not count as a cloudburst, insects are ignored below 18 dBZ, and distant rain is judged by
    /// what is falling hundreds of metres up.
    /// </summary>
    internal sealed class RadarRainfall
    {
        public readonly RadarRainMap Map; readonly int _along, _around; readonly float[] _rate = new float[256]; double _last = double.NaN; RadarScan _scan; float _hours; int _ray;
        public bool Busy => _scan != null;

        public RadarRainfall(int rays, int gates, float spacing, float firstGate)
        {
            _along = Math.Max(1, (int)MathF.Round(500f / spacing)); _around = Math.Max(1, rays / 360); int g = (gates + _along - 1) / _along, r = rays / _around;
            Map = new RadarRainMap { Rays = r, Gates = g, GateSpacing = _along * spacing, FirstGate = firstGate + 0.5f * (_along - 1) * spacing, Hundredths = new ushort[r * g] };
            for (int c = 1; c < 256; c++) { float dbz = RadarCodec.DecodeZ((byte)c); _rate[c] = dbz < 18f ? 0f : RadarScattering.RainRate(MathF.Min(dbz, 53f)); }
        }

        public void Begin(RadarScan scan)
        {
            // each sweep speaks for the time since the one before; after an outage only for its own five minutes
            _hours = (float)(double.IsNaN(_last) ? scan.EndTime - scan.StartTime : Math.Min(300.0, scan.StartTime - _last)) / 3600f; _last = scan.StartTime; _ray = 0; _scan = _hours > 0f ? scan : null;
        }
        public void Cancel() { _scan = null; }

        /// <summary>Adds up to a number of map rays. True when nothing is left to add.</summary>
        public bool Step(int rays)
        {
            if (_scan == null) return true; float share = _hours * 100f / (_along * _around);
            for (; rays > 0 && _ray < Map.Rays; rays--, _ray++)
                for (int g = 0; g < Map.Gates; g++)
                {
                    float sum = 0f; int end = Math.Min(_scan.Gates, (g + 1) * _along);
                    for (int r = _ray * _around, i = 0; i < _around; i++, r++) for (int k = g * _along; k < end; k++) { float z = _scan.Reflectivity[r * _scan.Gates + k]; if (z >= 18f) sum += _rate[RadarCodec.EncodeZ(z)]; }
                    if (sum <= 0f) continue; ref ushort at = ref Map.Hundredths[_ray * Map.Gates + g]; at = (ushort)Math.Min(65535, at + (int)(sum * share + 0.5f));
                }
            if (_ray < Map.Rays) return false; _scan = null; return true;
        }

        public void Save(SaveNode node)
        {
            if (!double.IsNaN(_last)) node.Set("last", _last); node.Set("hours", _hours).Set("ray", _scan != null ? _ray : -1); var b = new byte[Map.Hundredths.Length * 2]; Buffer.BlockCopy(Map.Hundredths, 0, b, 0, b.Length); node.SetBytes("map", b);
        }
        /// <summary><paramref name="pending"/> is the sweep that was being added when the game was saved, or null.</summary>
        public void Load(SaveNode node, RadarScan pending)
        {
            _last = node.GetDouble("last", double.NaN); _hours = node.GetFloat("hours"); _ray = node.GetInt("ray", -1); _scan = _ray >= 0 ? pending : null; if (_ray < 0) _ray = 0;
            var b = node.GetBytes("map"); if (b != null && b.Length == Map.Hundredths.Length * 2) Buffer.BlockCopy(b, 0, Map.Hundredths, 0, b.Length); else Array.Clear(Map.Hundredths, 0, Map.Hundredths.Length);
        }
    }
}
