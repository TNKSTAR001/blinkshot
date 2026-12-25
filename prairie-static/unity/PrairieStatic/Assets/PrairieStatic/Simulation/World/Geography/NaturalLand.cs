using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// The land before anyone built on it: swells, valley, bluffs and draws, without the river channel, roads or yards.
    /// Inside the district it is a smooth surface over a 16 m lattice (cubic B-spline, continuous curvature); outside it is evaluated
    /// directly from noise, so distant ground out to the radar site is still real land.
    /// </summary>
    public sealed class NaturalLand
    {
        const float Cell = 16f, InvCell = 1f / Cell, Margin = 340f, BlendBand = 96f;
        /// <summary>Valley and bluffs shape the land this far from the water, m.</summary>
        const float ValleyReach = 950f;
        readonly uint _seed; readonly float _datum, _x0, _z0, _coreMaxX, _coreMaxZ, _coreMinX, _coreMinZ; readonly float[] _height, _draw, _exposure; readonly int _nx, _nz;
        public readonly RiverChannel River; public readonly DrawLine[] Draws = Array.Empty<DrawLine>(); public readonly bool Flat;
        /// <summary>Region covered by the lattice.</summary>
        public readonly Rect2 Area;

        /// <summary>A terrain seed of 0 means a level test range.</summary>
        public NaturalLand(DistrictDef d)
        {
            _seed = d.TerrainSeed; Flat = d.TerrainSeed == 0; Area = d.Bounds.Expanded(Margin); if (d.River != null && d.River.Centerline != null && d.River.Centerline.Length >= 2) River = new RiverChannel(d.River, _seed);
            if (Flat) return;
            _datum = Swells(0f, 0f); _x0 = Area.MinX; _z0 = Area.MinZ; _nx = Math.Max(8, (int)MathF.Ceiling(Area.Width / Cell) + 1); _nz = Math.Max(8, (int)MathF.Ceiling(Area.Depth / Cell) + 1); float inset = 2f * Cell + BlendBand;
            _coreMinX = Area.MinX + inset; _coreMinZ = Area.MinZ + inset; _coreMaxX = Area.MaxX - inset; _coreMaxZ = Area.MaxZ - inset; _height = new float[_nx * _nz]; _draw = new float[_nx * _nz];
            for (int j = 0; j < _nz; j++) for (int i = 0; i < _nx; i++) _height[j * _nx + i] = Undissected(_x0 + i * Cell, _z0 + j * Cell);
            FillHollows(new Drainage(d, River, Area, Lattice, true)); var water = new Drainage(d, River, Area, Lattice); WearValleys(water); FillHollows(new Drainage(d, River, Area, Lattice, true)); Draws = water.Trace(Lattice); CarveDraws(); _exposure = BuildExposure();
        }

        // ---- analytic land

        /// <summary>Upland swells. Longest waves run 700 to 1800 m crest to crest; the whole plain leans gently toward the river.</summary>
        float Swells(float x, float z)
        {
            float lean = -0.0011f * x / (1f + MathF.Abs(x) / 11000f);
            return lean + 6.0f * SimNoise.Perlin2(x / 900f + 3.1f, z / 900f - 1.7f, _seed) + 2.6f * SimNoise.Perlin2(x / 510f - 7.4f, z / 510f + 5.2f, _seed ^ 0x1111u) + 0.9f * SimNoise.Perlin2(x / 330f, z / 330f, _seed ^ 0x2222u) + 0.24f * SimNoise.Perlin2(x / 135f, z / 135f, _seed ^ 0x3333u);
        }

        /// <summary>Everything except draws: plain, valley floor, east bluffs and the upland behind them.</summary>
        float Undissected(float x, float z)
        {
            float plain = Swells(x, z) - _datum; if (River == null) return plain;
            if (!River.Project(x, z, ValleyReach, out var r)) return River.IsLeft(x, z) ? Upland(x, z, plain, ValleyReach) + River.ValleyFloor(River.StationNear(x, z)) : plain;
            float floor = River.ValleyFloor(r.Station) + 0.35f * SimNoise.Perlin2(x / 120f, z / 120f, _seed ^ 0x4444u), d = MathF.Abs(r.Lateral) - River.HalfWidth;
            if (r.Lateral < 0f)
            {
                // Open side: old terraces step up over a quarter to three quarters of a kilometre.
                float reach = 470f + 260f * SimNoise.Perlin2(z / 640f, 9.1f, _seed ^ 0x5555u) + 90f * SimNoise.Perlin2(z / 210f, 4.4f, _seed ^ 0x5556u); return MathX.Lerp(floor, plain, MathX.SmootherStep(30f, reach, d + 45f * SimNoise.Perlin2(x / 260f, z / 260f, _seed ^ 0x5557u)));
            }
            return floor + Upland(x, z, plain, d);
        }
        /// <summary>
        /// Height above the valley floor on the bluff side. 12 to 18 m within 250 m of the water, with spurs and gullies made by moving
        /// the foot of the slope in and out.
        /// </summary>
        float Upland(float x, float z, float plain, float d)
        {
            float rise = 15f + 4.2f * SimNoise.Perlin2(z / 610f, 21.7f, _seed ^ 0x6666u), spur = 38f * SimNoise.Perlin2(z / 143f, x / 420f, _seed ^ 0x7777u) + 17f * SimNoise.Perlin2(z / 58f, x / 150f, _seed ^ 0x8888u), s = MathX.SmoothStep(18f, 205f, d + spur * MathX.SmoothStep(8f, 70f, d));
            return rise * s + 0.5f * plain * MathX.SmoothStep(260f, 850f, d) + 2f * SimNoise.Perlin2(x / 290f, z / 290f, _seed ^ 0x9999u) * MathX.SmoothStep(150f, 420f, d);
        }

        // ---- lattice

        /// <summary>Straight linear lookup while the lattice is still being shaped.</summary>
        float Lattice(float x, float z)
        {
            float u = MathX.Clamp((x - _x0) * InvCell, 0f, _nx - 1.001f), v = MathX.Clamp((z - _z0) * InvCell, 0f, _nz - 1.001f); int i = (int)u, j = (int)v; u -= i; v -= j; int o = j * _nx + i;
            return MathX.Lerp(MathX.Lerp(_height[o], _height[o + 1], u), MathX.Lerp(_height[o + _nx], _height[o + _nx + 1], u), v);
        }

        /// <summary>Value of a drainage-grid field at a lattice point.</summary>
        static float Coarse(float[] f, int nx, int nz, int i, int j)
        {
            float u = MathX.Clamp(i * Cell / Drainage.Cell - 0.5f, 0f, nx - 1.001f), v = MathX.Clamp(j * Cell / Drainage.Cell - 0.5f, 0f, nz - 1.001f); int a = (int)u, b = (int)v; u -= a; v -= b; int o = b * nx + a;
            return MathX.Lerp(MathX.Lerp(f[o], f[o + 1], u), MathX.Lerp(f[o + nx], f[o + nx + 1], u), v);
        }
        void FillHollows(Drainage water) { var fill = water.Hollows(out int nx, out int nz); for (int j = 0; j < _nz; j++) for (int i = 0; i < _nx; i++) _height[j * _nx + i] += Coarse(fill, nx, nz, i, j); }
        void WearValleys(Drainage water)
        {
            var dep = water.Valleys(out int nx, out int nz);
            for (int j = 0; j < _nz; j++) for (int i = 0; i < _nx; i++)
            {
                int c = j * _nx + i; float worn = Coarse(dep, nx, nz, i, j), x = _x0 + i * Cell, z = _z0 + j * Cell;
                if (River == null || !River.Project(x, z, ValleyReach, out var r)) { _height[c] -= worn; continue; }
                // A side valley can be no lower than the river it empties into: it opens onto the flood plain with a slight fall toward the water.
                float d = MathF.Abs(r.Lateral) - River.HalfWidth, floor = River.ValleyFloor(r.Station) - 0.9f + 0.0012f * d - 9f * MathX.SmoothStep(650f, ValleyReach, d); worn *= MathX.SmoothStep(25f, 330f, d); _height[c] = MathF.Max(_height[c] - worn, MathF.Min(_height[c], floor));
            }
        }

        void CarveDraws()
        {
            var cutTo = (float[])_height.Clone();
            for (int k = 0; k < Draws.Length; k++)
            {
                DrawLine w = Draws[k]; var pts = w.Line.Points;
                for (int s = 0; s < pts.Length - 1; s++)
                {
                    // Walk segment by segment: each lattice point is settled by the segment it projects onto.
                    float reach = MathF.Max(w.HalfWidth[s], w.HalfWidth[s + 1]); Vec2 a = pts[s], b = pts[s + 1];
                    int i0 = MathX.Clamp((int)((MathF.Min(a.X, b.X) - reach - _x0) * InvCell), 0, _nx - 1), i1 = MathX.Clamp((int)((MathF.Max(a.X, b.X) + reach - _x0) * InvCell) + 1, 0, _nx - 1), j0 = MathX.Clamp((int)((MathF.Min(a.Y, b.Y) - reach - _z0) * InvCell), 0, _nz - 1), j1 = MathX.Clamp((int)((MathF.Max(a.Y, b.Y) + reach - _z0) * InvCell) + 1, 0, _nz - 1);
                    for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                    {
                        float dist = MathX.DistanceToSegment(new Vec2(_x0 + i * Cell, _z0 + j * Cell), a, b, out float t), half = MathX.Lerp(w.HalfWidth[s], w.HalfWidth[s + 1], t), u = dist / half; if (u >= 1f) continue;
                        // flat bed for a tenth of the width, then long concave sides
                        int c = j * _nx + i; float near = 1f - MathX.SmootherStep(0.1f, 1f, u); cutTo[c] = MathF.Min(cutTo[c], MathX.Lerp(_height[c], MathF.Min(_height[c], MathX.Lerp(w.Bed[s], w.Bed[s + 1], t)), near)); _draw[c] = MathF.Max(_draw[c], near * MathX.SmoothStep(30f, 180f, w.Line.Stations[s]));
                    }
                }
            }
            Array.Copy(cutTo, _height, cutTo.Length);
        }

        /// <summary>Openness to the wind from the height above the surrounding quarter kilometre: swales near 0.6, flat ground about 0.93, crests 1.</summary>
        float[] BuildExposure()
        {
            int n = _nx * _nz; var sum = new double[(_nx + 1) * (_nz + 1)]; var e = new float[n]; int rad = (int)(250f / Cell);
            for (int j = 0; j < _nz; j++) { double row = 0; for (int i = 0; i < _nx; i++) { row += _height[j * _nx + i]; sum[(j + 1) * (_nx + 1) + i + 1] = sum[j * (_nx + 1) + i + 1] + row; } }
            for (int j = 0; j < _nz; j++) for (int i = 0; i < _nx; i++)
            {
                int a = Math.Max(0, i - rad), b = Math.Min(_nx, i + rad + 1), c = Math.Max(0, j - rad), f = Math.Min(_nz, j + rad + 1);
                float mean = (float)((sum[f * (_nx + 1) + b] - sum[c * (_nx + 1) + b] - sum[f * (_nx + 1) + a] + sum[c * (_nx + 1) + a]) / ((b - a) * (f - c))), rel = _height[j * _nx + i] - mean;
                e[j * _nx + i] = MathX.Clamp(0.93f + (rel > 0f ? 0.035f : 0.17f) * rel, 0.55f, 1f);
            }
            return e;
        }

        public float Height(float x, float z)
        {
            if (Flat) return 0f;
            if (x > _coreMinX && z > _coreMinZ && x < _coreMaxX && z < _coreMaxZ) return Spline(x, z);
            float inset = MathF.Min(MathF.Min(x - Area.MinX, Area.MaxX - x), MathF.Min(z - Area.MinZ, Area.MaxZ - z)) - 2f * Cell; if (!(inset > 0f)) return Undissected(x, z);
            return MathX.Lerp(Undissected(x, z), Spline(x, z), MathX.SmootherStep(0f, BlendBand, inset));
        }
        /// <summary>Uniform cubic B-spline over the lattice. The caller guarantees two cells of margin.</summary>
        float Spline(float x, float z)
        {
            float u = (x - _x0) * InvCell, v = (z - _z0) * InvCell; int i = (int)u, j = (int)v; u -= i; v -= j;
            float s = 1f - u, uu = u * u, a = s * s * s, b = 3f * uu * u - 6f * uu + 4f, d = uu * u, c = 6f - a - b - d; s = 1f - v; uu = v * v; float e = s * s * s, f = 3f * uu * v - 6f * uu + 4f, h = uu * v, g = 6f - e - f - h; int o = (j - 1) * _nx + i - 1;
            var p = new ReadOnlySpan<float>(_height, o, 4); float r0 = p[0] * a + p[1] * b + p[2] * c + p[3] * d; p = new ReadOnlySpan<float>(_height, o + _nx, 4); float r1 = p[0] * a + p[1] * b + p[2] * c + p[3] * d;
            p = new ReadOnlySpan<float>(_height, o + 2 * _nx, 4); float r2 = p[0] * a + p[1] * b + p[2] * c + p[3] * d; p = new ReadOnlySpan<float>(_height, o + 3 * _nx, 4); float r3 = p[0] * a + p[1] * b + p[2] * c + p[3] * d;
            return (r0 * e + r1 * f + r2 * g + r3 * h) * (1f / 36f);
        }

        float Bilinear(float[] f, float x, float z, float outside)
        {
            if (f == null) return outside; float u = (x - _x0) * InvCell, v = (z - _z0) * InvCell; if (!(u >= 0f && v >= 0f && u < _nx - 1 && v < _nz - 1)) return outside; int i = (int)u, j = (int)v; u -= i; v -= j; int o = j * _nx + i;
            return MathX.Lerp(MathX.Lerp(f[o], f[o + 1], u), MathX.Lerp(f[o + _nx], f[o + _nx + 1], u), v);
        }
        /// <summary>0..1 how much a point lies in the bed of a draw: grassed, never ploughed.</summary>
        public float DrawCore(float x, float z) => Bilinear(_draw, x, z, 0f);
        public float Exposure(float x, float z) => Bilinear(_exposure, x, z, 0.93f);
    }
}
