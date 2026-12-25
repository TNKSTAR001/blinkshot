using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>A shallow drainageway. Points run downstream from the head to the mouth.</summary>
    public sealed class DrawLine
    {
        public Centerline Line;
        /// <summary>Bed elevation, m, half width of the swale, m, and catchment feeding each point, km2. Bed never rises downstream.</summary>
        public float[] Bed, HalfWidth, Catchment;
        /// <summary>Index of the draw this one joins, or -1 when it reaches the river or the edge of the district.</summary>
        public int Joins = -1; public bool ReachesRiver;
        /// <summary>Station on the parent draw where this one enters, and the lowest the mouth may lie when it meets the river, m.</summary>
        public float JoinStation, RiverFloor = float.NegativeInfinity;
        public float ValueAt(float[] values, int segment, float station)
        {
            float a = Line.Stations[segment], b = Line.Stations[segment + 1]; return MathX.Lerp(values[segment], values[segment + 1], b - a > 1e-6f ? MathX.Saturate((station - a) / (b - a)) : 0f);
        }
    }

    /// <summary>
    /// Finds where water runs and lets it shape the land. The surface is flooded inward from the river and the district edges, every cell
    /// drains to the neighbour that reached it first, and cells that collect enough catchment become draws. Building pads push water aside
    /// and roads are cheapest to cross squarely, so draws pass farmsteads and duck under roads the way real ones do.
    /// </summary>
    public sealed class Drainage
    {
        public const float Cell = 32f;
        /// <summary>Catchment that keeps a grassed waterway open, km2.</summary>
        const float MinCatchment = 0.13f;
        /// <summary>Least fall along a draw, m per m.</summary>
        const float MinFall = 0.0009f;

        struct HeapItem { public float Key; public int Order, Cell; }
        sealed class Heap
        {
            HeapItem[] _a = new HeapItem[1024]; int _n; int _order;
            public int Count => _n;
            static bool Less(in HeapItem a, in HeapItem b) => a.Key < b.Key || (a.Key == b.Key && a.Order < b.Order);
            public void Push(float key, int cell)
            {
                if (_n == _a.Length) Array.Resize(ref _a, _n * 2); int i = _n++; var it = new HeapItem { Key = key, Cell = cell, Order = _order++ };
                while (i > 0) { int p = (i - 1) >> 1; if (!Less(it, _a[p])) break; _a[i] = _a[p]; i = p; }
                _a[i] = it;
            }
            public HeapItem Pop()
            {
                var top = _a[0]; var it = _a[--_n]; int i = 0;
                while (true) { int c = i * 2 + 1; if (c >= _n) break; if (c + 1 < _n && Less(_a[c + 1], _a[c])) c++; if (!Less(_a[c], it)) break; _a[i] = _a[c]; i = c; }
                _a[i] = it; return top;
            }
        }

        readonly Rect2 _area; readonly int _nx, _nz; readonly RiverChannel _river; readonly uint _seed; readonly float[] _elev, _catchment, _level; readonly int[] _receiver, _order; readonly bool[] _outlet;

        /// <summary>With bare land the flood only finds closed hollows; otherwise yards, roads and local roughness steer the water too.</summary>
        public Drainage(DistrictDef d, RiverChannel river, Rect2 area, Func<float, float, float> land, bool bare = false)
        {
            _area = area; _river = river; _seed = d.TerrainSeed; _nx = Math.Max(3, (int)(area.Width / Cell)); _nz = Math.Max(3, (int)(area.Depth / Cell)); int n = _nx * _nz; _elev = new float[n]; _outlet = new bool[n]; _receiver = new int[n]; _order = new int[n]; _catchment = new float[n]; _level = new float[n];
            var obstacle = bare ? null : Obstacles(d);
            for (int c = 0; c < n; c++)
            {
                Vec2 p = Center(c); float x = p.X, z = p.Y;
                // Local roughness makes water hunt from side to side instead of running along the eight grid directions.
                _elev[c] = land(x, z) + (bare ? 0f : 1.5f * SimNoise.Perlin2(x / 290f, z / 290f, _seed ^ 0xD3A0u) + 1.1f * SimNoise.Perlin2(x / 118f, z / 118f, _seed ^ 0xD3A1u) + 0.45f * SimNoise.Perlin2(x / 61f, z / 61f, _seed ^ 0xD3A2u) + obstacle[c]); _receiver[c] = -1;
                if (river != null && river.Project(x, z, river.HalfWidth + 6f, out var r)) { _outlet[c] = true; _elev[c] = river.NormalWater(r.Station) - 3f; }
            }
            Flood(bare ? 0f : 1.5f);
        }

        Vec2 Center(int c) => new Vec2(_area.MinX + (c % _nx + 0.5f) * Cell, _area.MinZ + (c / _nx + 0.5f) * Cell);

        void Flood(float rim)
        {
            int n = _elev.Length, visited = 0; var seen = new bool[n]; var heap = new Heap();
            for (int c = 0; c < n; c++) { int i = c % _nx, j = c / _nx; bool edge = i == 0 || j == 0 || i == _nx - 1 || j == _nz - 1; if (!_outlet[c] && !edge) continue; seen[c] = true; heap.Push(_outlet[c] ? _elev[c] : _elev[c] + rim, c); }
            while (heap.Count > 0)
            {
                var it = heap.Pop(); int c = it.Cell, ci = c % _nx, cj = c / _nx; _order[visited++] = c; _level[c] = it.Key;
                for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                {
                    int i = ci + di, j = cj + dj; if (i < 0 || j < 0 || i >= _nx || j >= _nz) continue; int q = j * _nx + i; if (seen[q]) continue;
                    seen[q] = true; _receiver[q] = c; heap.Push(MathF.Max(_elev[q], it.Key + 1e-4f), q);
                }
            }
            for (int k = visited - 1; k >= 0; k--) { int c = _order[k]; _catchment[c] += Cell * Cell * 1e-6f; if (_receiver[c] >= 0 && !_outlet[c]) _catchment[_receiver[c]] += _catchment[c]; }
        }

        /// <summary>How far each cell lies below the rim of a closed hollow, m. Silt filled such hollows long ago; without this, water would have to climb out of them.</summary>
        public float[] Hollows(out int nx, out int nz)
        {
            nx = _nx; nz = _nz; var fill = new float[_elev.Length]; for (int c = 0; c < fill.Length; c++) if (!_outlet[c]) fill[c] = MathF.Max(0f, _level[c] - _elev[c]); Smooth(fill, _nx, _nz); return fill;
        }

        /// <summary>
        /// Broad valley each draw has worn over time, as depth below the original swells on this grid, m. This is what turns separate
        /// hills into ridges and hollows that all lead somewhere.
        /// </summary>
        public float[] Valleys(out int nx, out int nz)
        {
            nx = _nx; nz = _nz; var dep = new float[_elev.Length];
            for (int c = 0; c < dep.Length; c++)
            {
                float a = _catchment[c]; if (a < MinCatchment * 0.8f || _outlet[c]) continue; float depth = MathF.Min(3.1f, 1.75f * MathF.Pow(a, 0.36f)), width = 105f + 95f * MathF.Pow(a, 0.32f); int span = (int)(width * 1.7f / Cell) + 1, ci = c % _nx, cj = c / _nx;
                for (int j = Math.Max(0, cj - span); j <= Math.Min(_nz - 1, cj + span); j++) for (int i = Math.Max(0, ci - span); i <= Math.Min(_nx - 1, ci + span); i++)
                {
                    float u = Cell * Cell * ((i - ci) * (i - ci) + (j - cj) * (j - cj)) / (width * width), v = depth / ((1f + u) * (1f + u)) ; int q = j * _nx + i; if (v > dep[q]) dep[q] = v;
                }
            }
            for (int pass = 0; pass < 3; pass++) Smooth(dep, _nx, _nz); return dep;
        }
        static void Smooth(float[] f, int nx, int nz)
        {
            var t = new float[f.Length]; for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) { int o = j * nx; t[o + i] = 0.5f * f[o + i] + 0.25f * (f[o + Math.Max(0, i - 1)] + f[o + Math.Min(nx - 1, i + 1)]); }
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) f[j * nx + i] = 0.5f * t[j * nx + i] + 0.25f * (t[Math.Max(0, j - 1) * nx + i] + t[Math.Min(nz - 1, j + 1) * nx + i]);
        }

        /// <summary>Follows every channel upstream from its mouth, always up the larger branch, and queues the smaller ones as tributaries.</summary>
        public DrawLine[] Trace(Func<float, float, float> land)
        {
            int n = _elev.Length; var draws = new List<DrawLine>(); var pending = new List<int>(); var parentOf = new List<int>(); var branches = new List<int>(); var taken = new bool[n]; var path = new List<int>(256);
            for (int c = 0; c < n; c++) if (!_outlet[c] && _receiver[c] >= 0 && _outlet[_receiver[c]] && _catchment[c] >= MinCatchment) { pending.Add(c); parentOf.Add(-1); }
            for (int c = 0; c < n; c++) { int i = c % _nx, j = c / _nx; if (!_outlet[c] && (i == 0 || j == 0 || i == _nx - 1 || j == _nz - 1) && _catchment[c] >= MinCatchment) { pending.Add(c); parentOf.Add(-1); } }
            for (int k = 0; k < pending.Count && draws.Count < 160; k++)
            {
                int c = pending[k], parent = parentOf[k]; if (taken[c]) continue; path.Clear(); branches.Clear();
                while (true)
                {
                    path.Add(c); taken[c] = true; int main = -1, ci = c % _nx, cj = c / _nx;
                    for (int pass = 0; pass < 2; pass++) for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                    {
                        int i = ci + di, j = cj + dj; if (i < 0 || j < 0 || i >= _nx || j >= _nz) continue; int q = j * _nx + i;
                        if (_receiver[q] != c || _outlet[q] || taken[q] || _catchment[q] < MinCatchment) continue;
                        if (pass == 0) { if (main < 0 || _catchment[q] > _catchment[main]) main = q; } else if (q != main) branches.Add(q);
                    }
                    if (main < 0) break; c = main;
                }
                if (path.Count < 7) continue; // shorter than 220 m: a dip, not a draw
                foreach (int b in branches) { pending.Add(b); parentOf.Add(draws.Count); }
                var made = Shape(path, parent >= 0 ? draws[parent] : null, parent, land); draws.Add(made); if (parent >= 0) CutDown(draws, draws[parent], made.JoinStation, made.Bed[made.Bed.Length - 1]);
            }
            return draws.ToArray();
        }

        /// <summary>Extra height water has to climb: pads and their yards are walls, roads are low ridges.</summary>
        float[] Obstacles(DistrictDef d)
        {
            var o = new float[_elev.Length]; const float yard = 85f, verge = 65f;
            foreach (PadDef pad in d.Pads)
            {
                Vec2 f = MathX.FromBearing(pad.Heading), r = new Vec2(f.Y, -f.X); float reach = pad.HalfSize.Length + yard; Box(pad.Center, pad.Center, reach, out int i0, out int j0, out int i1, out int j1);
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                {
                    int c = j * _nx + i; Vec2 q = Center(c) - pad.Center; float u = MathF.Max(0f, MathF.Abs(Vec2.Dot(q, r)) - pad.HalfSize.X), v = MathF.Max(0f, MathF.Abs(Vec2.Dot(q, f)) - pad.HalfSize.Y); o[c] = MathF.Max(o[c], 9f * (1f - MathX.Saturate(MathF.Sqrt(u * u + v * v) / yard)));
                }
            }
            var ridge = new float[o.Length];
            foreach (RoadDef road in d.Roads) for (int k = 1; k < road.Points.Length; k++)
            {
                Vec2 a = road.Points[k - 1], b = road.Points[k]; Box(a, b, verge, out int i0, out int j0, out int i1, out int j1);
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) { int c = j * _nx + i; ridge[c] = MathF.Max(ridge[c], 1.5f * (1f - MathX.Saturate((MathX.DistanceToSegment(Center(c), a, b, out _) - 20f) / (verge - 20f)))); }
            }
            for (int c = 0; c < o.Length; c++) o[c] += ridge[c]; return o;
        }
        void Box(Vec2 a, Vec2 b, float reach, out int i0, out int j0, out int i1, out int j1)
        {
            i0 = MathX.Clamp((int)((MathF.Min(a.X, b.X) - reach - _area.MinX) / Cell), 0, _nx - 1); i1 = MathX.Clamp((int)((MathF.Max(a.X, b.X) + reach - _area.MinX) / Cell) + 1, 0, _nx - 1);
            j0 = MathX.Clamp((int)((MathF.Min(a.Y, b.Y) - reach - _area.MinZ) / Cell), 0, _nz - 1); j1 = MathX.Clamp((int)((MathF.Max(a.Y, b.Y) + reach - _area.MinZ) / Cell) + 1, 0, _nz - 1);
        }

        /// <summary>Makes sure water arriving at a station can keep falling: cuts the draw deeper downstream, and whatever it drains into.</summary>
        static void CutDown(List<DrawLine> draws, DrawLine w, float station, float level)
        {
            for (int guard = 0; guard < 16; guard++)
            {
                var at = w.Line.Stations; int n = at.Length; for (int i = 0; i < n; i++) { if (at[i] < station - 7f) continue; float most = MathF.Max(level - MinFall * MathF.Max(0f, at[i] - station), w.RiverFloor + MinFall * (w.Line.Length - at[i])); if (w.Bed[i] > most) w.Bed[i] = most; }
                if (w.Joins < 0) return; level = w.Bed[n - 1]; station = w.JoinStation; w = draws[w.Joins];
            }
        }

        DrawLine Shape(List<int> path, DrawLine parentDraw, int parent, Func<float, float, float> land)
        {
            int m = path.Count; var raw = new Vec2[m + 1]; var acc = new float[m + 1]; for (int k = 0; k < m; k++) { int c = path[m - 1 - k]; raw[k] = Center(c); acc[k] = _catchment[c]; }
            int down = _receiver[path[0]]; bool toRiver = parentDraw == null && down >= 0 && _outlet[down]; raw[m] = down >= 0 ? Center(down) : raw[m - 1]; acc[m] = acc[m - 1];
            // Gaussian smoothing along the path turns grid steps into bends; the ends stay put.
            var smooth = new Vec2[m + 1];
            for (int k = 0; k <= m; k++) { Vec2 s = Vec2.Zero; float w = 0f; int span = Math.Min(6, Math.Min(k, m - k)); for (int j = -span; j <= span; j++) { float g = MathX.Gauss(j, 1.9f); s += raw[k + j] * g; w += g; } smooth[k] = s / w; }
            // Small streams meander on top of that, more freely as they grow.
            uint seed = _seed ^ SimRandom.Hash32((uint)path[0]);
            for (int k = 1; k < m; k++)
            {
                Vec2 side = (smooth[Math.Min(m, k + 1)] - smooth[k - 1]).Normalized.Perp; float ends = MathX.Saturate(MathF.Min(k, m - k) / 4f), swing = 8f + 9f * MathF.Pow(acc[k], 0.3f);
                smooth[k] += side * (ends * swing * (1.3f * SimNoise.Perlin2(k * 0.46f, 0.5f, seed) + 0.5f * SimNoise.Perlin2(k * 0.93f, 7.5f, seed)));
            }
            float joinStation = 0f; if (parentDraw != null && parentDraw.Line.Project(smooth[m].X, smooth[m].Y, 400f, out var join)) { joinStation = join.Station; smooth[m] = parentDraw.Line.PointAt(joinStation, out _); }
            var line = Centerline.Smooth(smooth, 13f); int count = line.Points.Length; var draw = new DrawLine { Line = line, Bed = new float[count], HalfWidth = new float[count], Catchment = new float[count], Joins = parentDraw != null ? parent : -1, JoinStation = joinStation, ReachesRiver = toRiver };
            for (int i = 0; i < count; i++)
            {
                float fromHead = line.Stations[i], u = fromHead / line.Length * m, toMouth = line.Length - fromHead; int k = Math.Min(m - 1, (int)u); float a = MathX.Lerp(acc[k], acc[k + 1], u - k);
                draw.Catchment[i] = a; draw.HalfWidth[i] = (13f + 17f * MathF.Pow(a, 0.36f)) * (1f + 0.3f * SimNoise.Perlin2(fromHead / 70f, 3.3f, seed));
                float depth = 0.62f * MathF.Pow(a / 0.5f, 0.4f) * MathX.SmoothStep(0f, 260f, fromHead); if (toRiver) depth += 1.1f * MathX.SmoothStep(240f, 20f, toMouth); draw.Bed[i] = land(line.Points[i].X, line.Points[i].Y) - depth;
            }
            // Water never climbs: cut through any rise from the head down, and meet whatever lies at the mouth.
            for (int i = 1; i < count; i++) draw.Bed[i] = MathF.Min(draw.Bed[i], draw.Bed[i - 1] - MinFall * (line.Stations[i] - line.Stations[i - 1]));
            Vec2 mouth = line.Points[count - 1];
            if (toRiver && _river.Project(mouth.X, mouth.Y, 400f, out var at))
            {
                draw.RiverFloor = _river.NormalWater(at.Station) + 0.15f; for (int i = count - 1; i >= 0; i--) { float least = draw.RiverFloor + MinFall * (line.Length - line.Stations[i]); if (draw.Bed[i] >= least) break; draw.Bed[i] = least; }
            }
            return draw;
        }
    }
}
