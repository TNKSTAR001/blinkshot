using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Rain accumulated since the start on a 250 m grid that reaches well beyond the district, because the river rises from rain that fell upstream. A slice of
    /// the grid is brought up to date every tick; each cell is visited every few seconds, which is short against the time a core takes to cross one.
    /// </summary>
    internal sealed class RainGrid
    {
        const float Cell = 250f, Margin = 7000f; const int SweepTicks = 300, MaxCells = 40000;
        readonly float _minX, _minZ, _inv, _size; readonly int _w, _h; readonly float[] _total; int _cursor; double _carry;

        public RainGrid(DistrictDef district)
        {
            Rect2 b = district != null && district.Bounds.Width > 1f && district.Bounds.Depth > 1f ? district.Bounds : new Rect2(-5000f, -5000f, 5000f, 5000f); b = b.Expanded(Margin); _size = MathF.Max(Cell, MathF.Sqrt(b.Width * b.Depth / MaxCells));
            _w = Math.Max(2, (int)MathF.Ceiling(b.Width / _size) + 1); _h = Math.Max(2, (int)MathF.Ceiling(b.Depth / _size) + 1); _minX = b.MinX; _minZ = b.MinZ; _inv = 1f / _size; _total = new float[_w * _h];
        }

        public void Tick(FlowFrame now, float dt)
        {
            _carry += _total.Length / (double)SweepTicks; int n = (int)_carry; _carry -= n; float mm = SweepTicks * dt / 3600f; if (now.Count == 0) { _cursor = (_cursor + n) % _total.Length; return; }
            for (int k = 0; k < n; k++)
            {
                int i = _cursor % _w, j = _cursor / _w; float rain = 0f, hail = 0f, size = 0f, x = _minX + i * _size, z = _minZ + j * _size;
                for (int c = 0; c < now.Count; c++) now.Cells[c].AddPrecipitation(x, z, 0f, false, ref rain, ref hail, ref size); _total[_cursor] += (rain + 0.6f * hail) * mm; if (++_cursor >= _total.Length) _cursor = 0;
            }
        }
        /// <summary>Bilinear total, mm. Beyond the grid the nearest edge value fades out over 2 km.</summary>
        public float Total(float x, float z)
        {
            float fx = (x - _minX) * _inv, fz = (z - _minZ) * _inv, limX = _w - 1.001f, limZ = _h - 1.001f, cx = fx > 0f ? (fx < limX ? fx : limX) : 0f, cz = fz > 0f ? (fz < limZ ? fz : limZ) : 0f, off = MathF.Max(MathF.Abs(fx - cx), MathF.Abs(fz - cz)) * _size; if (!(off < 2000f)) return 0f;
            int i = (int)cx, j = (int)cz, k = j * _w + i; cx -= i; cz -= j; float a = _total[k] + (_total[k + 1] - _total[k]) * cx, b = _total[k + _w] + (_total[k + _w + 1] - _total[k + _w]) * cx; return (a + (b - a) * cz) * (1f - off / 2000f);
        }
        public void Save(SaveNode n) { n.Set("cursor", _cursor).Set("carry", _carry).Set("w", _w).Set("h", _h).SetFloats("mm", _total); }
        public void Load(SaveNode n)
        {
            float[] f = n.GetFloats("mm"); if (f == null || n.GetInt("w") != _w || n.GetInt("h") != _h || f.Length != _total.Length) return; Array.Copy(f, _total, f.Length); _cursor = MathX.Clamp(n.GetInt("cursor"), 0, _total.Length - 1); _carry = n.GetDouble("carry");
        }
    }
}
