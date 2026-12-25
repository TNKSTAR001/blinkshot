using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Writes what the wind does to the ground into the GroundDamageMap. The only input is IAtmosphere: a curved streak appears because the
    /// air was fast there, never because a pattern was stamped.
    ///
    /// Three passes share one per-cell rule:
    ///  - every tile of the map is probed once in two seconds and marched if the air at its middle is fast enough to matter (outflow, inflow, hail);
    ///  - tiles where a vortex blows hard enough to do damage are marched twice a second on a lattice of wind samples about 16 m apart. Every
    ///    visit lays crop down; every second one also combs what already lies and strips the ground, which change more slowly;
    ///  - a core too small or too quick for that lattice (subvortices, drill bits, gustnadoes) gets its own fine window that moves with it and
    ///    is marched often enough that successive windows overlap, so a subvortex leaves a continuous thin scar and not a row of spots.
    /// The coarse lattice looks around such cores so that one lucky sample cannot blot out a tile.
    ///
    /// The map bytes are the state. Growth smaller than one byte step is carried by ordered dithering, which keeps slow lodging unbiased and
    /// means a save needs nothing beyond the map and the time each tile was last visited.
    /// </summary>
    public sealed class GroundMarch
    {
        public const int Tile = GroundMapCodec.Tile;
        /// <summary>Height above ground at which crops are loaded, m. See CropTraits.</summary>
        public const float SampleHeight = 3f;
        const int BlockShift = 2, Bins = 256;            // cover is resolved in 4 x 4 cell blocks; speeds in half metres per second up to 128
        const float BinsPerMs = 2f;
        const int InnerTicks = 30, CombTicks = 60, BroadTicks = 120;
        const float InnerSpeed = 32f;                    // vortex wind that earns a tile the fast rate, m/s; slower air changes little in two seconds
        const float ProbeSpeed = 15f, SkipSpeed = 14f;   // below this nothing in CropTraits moves by a byte in minutes
        const float LatticeSpacing = 16f;                // m, largest gap between coarse wind samples
        const float SmallCore = 40f;                     // m, cores below this get a fine window
        const float WindowCores = 2.5f, CoreKeepOut = 2.2f; const int WindowCells = 10;
        const int MaxSwirls = 24, MaxCorners = 132;

        /// <summary>Damage added to one field since it was last reported.</summary>
        public struct Parcel
        {
            public CropType Crop; public int Traits; public FieldDef Field;
            /// <summary>Area laid down and stripped, m2, and the damage-weighted sum of positions.</summary>
            public float Lodged, Scoured, SumX, SumZ, HailArea;
            /// <summary>Fastest air that did it, where and when.</summary>
            public float PeakSpeed, PeakX, PeakZ; public int PeakTick, LastChange, LastReport;
        }
        struct Swirl { public int Id; public Vec2 Foot; public float Core, Inner, Near, Speed; public bool Fine; }
        /// <summary>Wind along one row of block corners: speed, components and weight of the exposure.</summary>
        sealed class CornerRow { public readonly float[] Speed = new float[MaxCorners], U = new float[MaxCorners], W = new float[MaxCorners], K = new float[MaxCorners]; }

        readonly SimContext _ctx; readonly Rect2 _area; readonly float _cell;
        public readonly GroundDamageMap Map; public readonly int TilesX, TilesZ;
        /// <summary>Tiles that hold any mark at all.</summary>
        public readonly bool[] Touched;
        /// <summary>Tick each tile was last visited, and the fastest air seen there on that visit in half m/s.</summary>
        readonly int[] _last; readonly byte[] _wind;
        public readonly Parcel[] Parcels; readonly int _fieldCount;
        readonly bool[] _ready; readonly ushort[] _cover; readonly byte[] _gain; readonly int _blocksX; // built per tile on first use, from the district
        readonly float[] _groundY; readonly int _gx, _gz; const float GroundStep = 32f;

        // Response tables, per crop and half metre per second. The three rate tables are built once per time step length in use.
        static readonly int[] StepTicks = { 4, 6, 10, 20, 30, 60, 90, 120 };
        readonly float[] _share; readonly float[][] _lodge, _relay, _scour;
        readonly sbyte[] _grain = new sbyte[4096]; readonly float[] _gainOf = new float[256]; readonly int[] _dither = new int[4096]; // three independent bytes per entry

        readonly VortexState[] _vortices = new VortexState[MaxSwirls]; readonly Swirl[] _swirls = new Swirl[MaxSwirls]; int _swirlCount;
        readonly float[] _nu, _nw, _nk, _ru, _rw, _rk; int _latticeCells; CornerRow _upper = new CornerRow(), _lower = new CornerRow();
        /// <summary>No cell of a 4 x 4 block is lodged less than this. Lodging never decreases, so a block that already meets the wind's demand can be passed over.</summary>
        readonly byte[] _floor;

        // Constants of the march in progress, set by BeginMarch and Shuffle.
        float[] _l, _r, _s; bool _combs; float _wet = 1f; int _shift, _tick; double _time; bool _changed; int _minX, _maxX, _minZ, _maxZ; float _cellArea;

        public GroundMarch(SimContext ctx)
        {
            _ctx = ctx; Rect2 a = ctx.District != null ? ctx.District.GroundMap : default;
            if (!(a.Width > 1f) || !(a.Depth > 1f)) { a = new Rect2(-512f, -512f, 512f, 512f); Map = new GroundDamageMap(a, 64, 64); } // nothing defined: keep a small valid map
            else
            {
                // 2048 cells along the longer side, square cells, the other side to match
                float cell = MathF.Max(a.Width, a.Depth) / 2048f; int w = MathX.Clamp((int)MathF.Round(a.Width / cell), 1, 2048); cell = a.Width / w;
                Map = new GroundDamageMap(a, w, MathX.Clamp((int)MathF.Round(a.Depth / cell), 1, 4096));
            }
            _area = a; _cell = Map.CellSize; _cellArea = _cell * _cell; TilesX = (Map.Width + Tile - 1) / Tile; TilesZ = (Map.Height + Tile - 1) / Tile; int tiles = TilesX * TilesZ;
            Touched = new bool[tiles]; _last = new int[tiles]; _wind = new byte[tiles]; _ready = new bool[tiles];
            _blocksX = TilesX * (Tile >> BlockShift); int blocks = _blocksX * TilesZ * (Tile >> BlockShift); _cover = new ushort[blocks]; _gain = new byte[blocks]; _floor = new byte[blocks];
            _latticeCells = 4; while (_latticeCells < Tile / 2 && _latticeCells * 2 * _cell <= LatticeSpacing) _latticeCells *= 2;
            int nodes = Math.Max(Tile / _latticeCells, WindowCells) + 1; _nu = new float[nodes * nodes]; _nw = new float[nodes * nodes]; _nk = new float[nodes * nodes]; _ru = new float[nodes]; _rw = new float[nodes]; _rk = new float[nodes];

            var fields = ctx.District?.Fields ?? Array.Empty<FieldDef>(); _fieldCount = Math.Min(fields.Length, 60000);
            Parcels = new Parcel[_fieldCount + 1 + 4]; // 0 = no cover, then the fields, then cover that belongs to no field
            for (int i = 0; i < _fieldCount; i++) Parcels[i + 1] = new Parcel { Crop = fields[i].Crop, Field = fields[i] };
            Parcels[_fieldCount + 1].Crop = CropType.Pasture; Parcels[_fieldCount + 2].Crop = CropType.WinterWheat; Parcels[_fieldCount + 3].Crop = CropType.Stubble; Parcels[_fieldCount + 4].Crop = CropType.Fallow;
            for (int i = 0; i < Parcels.Length; i++) Parcels[i].Traits = (int)Parcels[i].Crop * Bins;

            _gx = 2 + (int)(a.Width / GroundStep); _gz = 2 + (int)(a.Depth / GroundStep); _groundY = new float[_gx * _gz];
            if (ctx.Terrain != null) for (int z = 0; z < _gz; z++) for (int x = 0; x < _gx; x++) _groundY[z * _gx + x] = ctx.Terrain.Height(a.MinX + x * GroundStep, a.MinZ + z * GroundStep);

            int crops = (int)CropType.Lawn + 1; _share = new float[crops * Bins]; _lodge = new float[StepTicks.Length][]; _relay = new float[StepTicks.Length][]; _scour = new float[StepTicks.Length][];
            for (int c = 0; c < crops; c++) { CropTraits t = CropTraits.For((CropType)c); for (int q = 0; q < Bins; q++) _share[c * Bins + q] = 255f * t.LodgedShare((q + 0.5f) / BinsPerMs); }
            for (int k = 0; k < StepTicks.Length; k++)
            {
                float dt = StepTicks[k] * SimConstants.TickDt; _lodge[k] = new float[crops * Bins]; _relay[k] = new float[crops * Bins]; _scour[k] = new float[crops * Bins];
                for (int c = 0; c < crops; c++)
                {
                    CropTraits t = CropTraits.For((CropType)c);
                    for (int q = 0; q < Bins; q++)
                    {
                        float v = (q + 0.5f) / BinsPerMs; int i = c * Bins + q;
                        _lodge[k][i] = 1f - MathF.Exp(-t.LodgingRate(v) * dt); _relay[k][i] = 1f - MathF.Exp(-t.RelayRate(v) * dt); _scour[k][i] = 1f - MathF.Exp(-t.ScourPace(v) * dt);
                    }
                }
            }
            for (uint i = 0; i < 4096; i++)
            {
                _grain[i] = (sbyte)((SimRandom.Value01(i, 11u) + SimRandom.Value01(i, 12u) + SimRandom.Value01(i, 13u) - 1.5f) * 64f); // plant to plant, bell-shaped, 32 = one standard deviation
                _dither[i] = (int)(SimRandom.Hash32(i * 2654435761u + 17u) & 0xFFFFFFu);
            }
            for (int i = 0; i < 256; i++) _gainOf[i] = BinsPerMs * (0.75f + i / 255f * 0.5f);
        }

        /// <summary>Fastest air seen lately near a point, m/s, at most two seconds old; -1 outside the map. Lets trees and fences sleep for free.</summary>
        public float RecentWind(float x, float z) => TileAt(x, z, out int t) ? _wind[t] * 0.5f : -1f;
        bool TileAt(float x, float z, out int tile)
        {
            tile = -1; if (!Map.ToCell(x, z, out int cx, out int cz) || cx < 0 || cz < 0) return false; tile = cz / Tile * TilesX + cx / Tile; return true;
        }

        /// <summary>Spreads tiles over ticks so neighbours never fall due together. One number serves both rates because 30 divides 120.</summary>
        static int Phase(int tx, int tz) => (tx * 7 + tz * 43) % BroadTicks;

        public void Tick(int tick, double time)
        {
            if (_ctx.Weather == null) return;
            _tick = tick; _time = time; GatherSwirls(time);
            for (int tz = 0, t = 0; tz < TilesZ; tz++)
                for (int tx = 0; tx < TilesX; tx++, t++)
                {
                    int due = (tick + Phase(tx, tz)) % BroadTicks; if (due % InnerTicks != 0) continue;
                    if (IsInner(t, tx, tz)) MarchTile(t, tx, tz, _latticeCells, due % CombTicks == 0 ? CombTicks : 0); else if (due == 0) Probe(t, tx, tz);
                }
            for (int i = 0; i < _swirlCount; i++) if (_swirls[i].Fine) MarchWindow(ref _swirls[i]);
        }

        void GatherSwirls(double time)
        {
            _swirlCount = 0; if (_ctx.Vortices == null) return;
            int n = _ctx.Vortices.GetVortices(time, _vortices);
            for (int i = 0; i < n; i++)
            {
                VortexState v = _vortices[i]; if (v.NodeCount <= 0 || v.Nodes == null || !v.ReachesSurface) continue;
                VortexNode foot = v.Nodes[0]; float core = foot.CoreRadius; if (!(core > 0.1f) || !foot.Position.IsFinite) continue;
                float decay = MathF.Max(0.3f, v.DecayExponent), outer = v.OuterRadius > core ? v.OuterRadius : core * 12f;
                _swirls[_swirlCount++] = new Swirl
                {
                    Id = v.Id, Foot = foot.Position.XZ, Core = core, Fine = core < SmallCore, Speed = foot.Velocity.Flat.Length,
                    Inner = Reach(core, v.SurfaceVmax, InnerSpeed, decay, outer), Near = Reach(core, v.SurfaceVmax, 0.6f * InnerSpeed, decay, outer)
                };
            }
        }
        /// <summary>Radius to which a vortex blows harder than a given speed, from its outer profile.</summary>
        static float Reach(float core, float vmax, float speed, float decay, float outer) =>
            vmax <= speed ? 0f : MathF.Min(outer, core * MathF.Pow(1.08f * vmax / speed, 1f / decay));

        /// <summary>True where a vortex alone does damage, or where helped by its own motion and the inflow it did so at the last visit.</summary>
        bool IsInner(int t, int tx, int tz)
        {
            float x = _area.MinX + (tx + 0.5f) * Tile * _cell, z = _area.MinZ + (tz + 0.5f) * Tile * _cell, margin = 0.72f * Tile * _cell; bool gusty = _wind[t] >= InnerSpeed * 2f;
            for (int i = 0; i < _swirlCount; i++)
            {
                float reach = gusty ? _swirls[i].Near : _swirls[i].Inner; if (reach <= 0f) continue; float dx = x - _swirls[i].Foot.X, dz = z - _swirls[i].Foot.Y; reach += margin; if (dx * dx + dz * dz < reach * reach) return true;
            }
            return false;
        }

        void Probe(int t, int tx, int tz)
        {
            float x = _area.MinX + (tx + 0.5f) * Tile * _cell, z = _area.MinZ + (tz + 0.5f) * Tile * _cell;
            AtmosphereSample s = _ctx.Weather.SampleAtmosphere(new Vec3(x, GroundAt(x, z) + SampleHeight, z), SampleHeight, _time);
            float v = s.Wind.Flat.Length; if (float.IsNaN(v)) v = 0f;
            if (v >= ProbeSpeed) MarchTile(t, tx, tz, Math.Min(_latticeCells * 2, Tile), BroadTicks); else { _last[t] = _tick; _wind[t] = Pack(v); }
            if (s.HailRate > 2f && s.HailSize > 12f) HailTile(t, tx, tz, s);
        }
        static byte Pack(float speed) => (byte)MathF.Min(255f, speed * 2f);

        /// <summary>Chooses the response tables for the time since the last visit, and for the time since straw was last combed; 0 leaves that for the next visit.</summary>
        void BeginMarch(int dtTicks, int combTicks)
        {
            _l = _lodge[StepIndex(dtTicks)]; _combs = combTicks > 0; _r = _relay[StepIndex(combTicks)]; _s = _scour[StepIndex(combTicks)]; _changed = false; _minX = _minZ = int.MaxValue; _maxX = _maxZ = -1;
        }
        static int StepIndex(int ticks) { int k = StepTicks.Length - 1; while (k > 0 && StepTicks[k] > ticks) k--; return k; }
        void EndMarch() { if (_maxX < 0) return; Map.MarkDirty(_minX, _minZ); Map.MarkDirty(_maxX, _maxZ); }
        void Shuffle(uint key) => _shift = (int)(SimRandom.Combine((uint)_tick, key) & 4095);

        void MarchTile(int t, int tx, int tz, int cellsPerNode, int combTicks)
        {
            Prepare(t, tx, tz); int dt = MathX.Clamp((_tick - _last[t]) / InnerTicks * InnerTicks, InnerTicks, BroadTicks); _last[t] = _tick;
            int n = Tile / cellsPerNode; float step = cellsPerNode * _cell, x0 = _area.MinX + tx * Tile * _cell, z0 = _area.MinZ + tz * Tile * _cell, top = 0f;
            for (int j = 0, k = 0; j <= n; j++) for (int i = 0; i <= n; i++, k++) { SampleAround(x0 + i * step, z0 + j * step, out _nu[k], out _nw[k]); _nk[k] = 1f; top = MathF.Max(top, _nu[k] * _nu[k] + _nw[k] * _nw[k]); }
            _wind[t] = Pack(MathF.Sqrt(top)); if (top < SkipSpeed * SkipSpeed) return;
            _wet = Softening(x0 + n * step * 0.5f, z0 + n * step * 0.5f); BeginMarch(dt, combTicks); Shuffle((uint)t);
            MarchLattice(x0, z0, step, n, 4); if (_changed) Touched[t] = true; EndMarch();
        }

        void MarchWindow(ref Swirl s)
        {
            // Longest of the tabulated steps that moves the core by no more than 0.6 of its own radius.
            int k = 3; while (k > 0 && s.Speed * StepTicks[k] * SimConstants.TickDt > 0.6f * s.Core) k--;
            int every = StepTicks[k]; if ((_tick + s.Id * 3) % every != 0) return;
            float half = MathF.Max(WindowCores * s.Core, 3f * _cell), step = 2f * half / WindowCells, x0 = s.Foot.X - half, z0 = s.Foot.Y - half, top = 0f;
            if (x0 > _area.MaxX || z0 > _area.MaxZ || x0 + 2f * half < _area.MinX || z0 + 2f * half < _area.MinZ) return;
            for (int j = 0, i0 = 0; j <= WindowCells; j++)
                for (int i = 0; i <= WindowCells; i++, i0++)
                {
                    float x = x0 + i * step, z = z0 + j * step, dx = x - s.Foot.X, dz = z - s.Foot.Y; Sample(x, z, out _nu[i0], out _nw[i0]);
                    _nk[i0] = 1f - MathX.SmoothStep(0.72f * half, half, MathF.Sqrt(dx * dx + dz * dz)); top = MathF.Max(top, _nu[i0] * _nu[i0] + _nw[i0] * _nw[i0]);
                }
            if (top < SkipSpeed * SkipSpeed) return;
            int tx0 = TileClampX(x0), tx1 = TileClampX(x0 + 2f * half), tz0 = TileClampZ(z0), tz1 = TileClampZ(z0 + 2f * half);
            for (int tz = tz0; tz <= tz1; tz++) for (int tx = tx0; tx <= tx1; tx++) { Prepare(tz * TilesX + tx, tx, tz); byte w = Pack(MathF.Sqrt(top)); if (_wind[tz * TilesX + tx] < w) _wind[tz * TilesX + tx] = w; }
            _wet = Softening(MathX.Clamp(s.Foot.X, _area.MinX, _area.MaxX), MathX.Clamp(s.Foot.Y, _area.MinZ, _area.MaxZ)); BeginMarch(every, every); Shuffle((uint)s.Id + 0x10000u);
            MarchLattice(x0, z0, step, WindowCells, s.Core > 14f * _cell ? 4 : s.Core > 6f * _cell ? 2 : 1);
            if (_changed) for (int tz = _minZ / Tile; tz <= _maxZ / Tile; tz++) for (int tx = _minX / Tile; tx <= _maxX / Tile; tx++) Touched[tz * TilesX + tx] = true;
            EndMarch();
        }
        int TileClampX(float x) => MathX.Clamp((int)((x - _area.MinX) / _cell) / Tile, 0, TilesX - 1);
        int TileClampZ(float z) => MathX.Clamp((int)((z - _area.MinZ) / _cell) / Tile, 0, TilesZ - 1);

        /// <summary>First cell whose centre is at or beyond an offset from the map edge.</summary>
        int FirstCell(float offset) => (int)MathF.Ceiling(offset / _cell - 0.5f);
        static int Bin(float bins) => bins < Bins - 1 ? (int)bins : Bins - 1;

        /// <summary>
        /// Applies the wind on an n x n lattice to the cells beneath it, block by block. Wind is interpolated to the corners of each block and
        /// the crop's answer from corner to corner, so neither the lattice nor the blocks show. The lattice need not line up with either.
        /// </summary>
        void MarchLattice(float x0, float z0, float step, int n, int size)
        {
            int xa = Math.Max(0, FirstCell(x0 - _area.MinX)), xb = Math.Min(Map.Width, FirstCell(x0 + n * step - _area.MinX)), za = Math.Max(0, FirstCell(z0 - _area.MinZ)), zb = Math.Min(Map.Height, FirstCell(z0 + n * step - _area.MinZ));
            if (xa >= xb || za >= zb) return; int bx = xa / size, bz = za / size, columns = Math.Min((xb - 1) / size - bx + 1, MaxCorners - 1), rows = (zb - 1) / size - bz + 1;
            Corners(_lower, x0, z0, step, n, size, bx, bz, columns);
            for (int j = 0; j < rows; j++)
            {
                CornerRow t = _upper; _upper = _lower; _lower = t; Corners(_lower, x0, z0, step, n, size, bx, bz + j + 1, columns);
                int z = Math.Max(za, (bz + j) * size), zEnd = Math.Min(zb, (bz + j + 1) * size);
                for (int i = 0; i < columns; i++) Block(i, (bx + i) * size, (bz + j) * size, size, Math.Max(xa, (bx + i) * size), Math.Min(xb, (bx + i + 1) * size), z, zEnd);
            }
        }

        void Corners(CornerRow row, float x0, float z0, float step, int n, int size, int bx, int bz, int columns)
        {
            float inv = 1f / step, fz = MathX.Clamp((_area.MinZ + bz * size * _cell - z0) * inv, 0f, n); int j = Math.Min(n - 1, (int)fz); fz -= j; int a = j * (n + 1), b = a + n + 1;
            for (int i = 0; i <= n; i++) { _ru[i] = _nu[a + i] + (_nu[b + i] - _nu[a + i]) * fz; _rw[i] = _nw[a + i] + (_nw[b + i] - _nw[a + i]) * fz; _rk[i] = _nk[a + i] + (_nk[b + i] - _nk[a + i]) * fz; }
            float at = (_area.MinX + bx * size * _cell - x0) * inv, per = size * _cell * inv;
            for (int i = 0; i <= columns; i++, at += per)
            {
                float fx = MathX.Clamp(at, 0f, n); int k = Math.Min(n - 1, (int)fx); fx -= k; float u = _ru[k] + (_ru[k + 1] - _ru[k]) * fx, w = _rw[k] + (_rw[k + 1] - _rw[k]) * fx;
                row.U[i] = u; row.W[i] = w; row.K[i] = _rk[k] + (_rk[k + 1] - _rk[k]) * fx; row.Speed[i] = MathF.Sqrt(u * u + w * w);
            }
        }

        /// <summary>One block of cells between four corners. x, z = its first cell; the ranges are the part of it inside this march.</summary>
        void Block(int i, int x, int z, int size, int xa, int xb, int za, int zb)
        {
            CornerRow p = _upper, q = _lower; float sa = p.Speed[i], sb = p.Speed[i + 1], sc = q.Speed[i], sd = q.Speed[i + 1], top = MathF.Max(MathF.Max(sa, sb), MathF.Max(sc, sd)); if (top < SkipSpeed) return;
            int cover = (z >> BlockShift) * _blocksX + (x >> BlockShift), parcel = _cover[cover]; if (parcel == 0) return; float weight = 0.25f * (p.K[i] + p.K[i + 1] + q.K[i] + q.K[i + 1]); if (weight <= 0f) return;
            int lut = Parcels[parcel].Traits; float gain = _gainOf[_gain[cover]] * _wet, mean = 0.25f * (sa + sb + sc + sd) * gain; int at = lut + Bin(mean); float[] share = _share;
            float grow = _l[at] * weight, comb = _combs ? _r[at] * weight : 0f, strip = _combs ? _s[at] * weight : 0f, ta = share[lut + Bin(sa * gain)], tb = share[lut + Bin(sb * gain)], tc = share[lut + Bin(sc * gain)], td = share[lut + Bin(sd * gain)];
            // the same wind meets stronger and weaker plants: 5.5 % spread in strength, turned into spread of the share laid down
            float vary = 0.25f * (share[lut + Bin(mean * 1.11f)] - share[lut + Bin(mean * 0.89f)]); bool turns = comb * 255f > 0.02f, strips = strip * 255f > 0.02f, grows = MathF.Max(MathF.Max(ta, tb), MathF.Max(tc, td)) + 3f * vary >= _floor[cover] + 1f;
            if (!grows && !turns && !strips) return;

            // Hot loops of the module. Whole numbers with 8 bits of fraction, so the map comes out the same on every machine, and hardly a branch,
            // because the dither would make every one of them a coin toss for the processor.
            int heading = (int)(MathX.Bearing(new Vec2(p.U[i] + p.U[i + 1] + q.U[i] + q.U[i + 1], p.W[i] + p.W[i + 1] + q.W[i] + q.W[i + 1])) * (256f / MathX.TwoPi) + 0.5f);
            int stripBy = (int)(strip * 65536f), laid = 0, stripped = 0, least = 255, shift = _shift, columns = xb - xa; byte[] data = Map.Data; int[] dither = _dither; short[] turn = Turn;
            if (grows)
            {
                int growBy = (int)(grow * 16384f), combBy = (int)(comb * 4096f), varyBy = (int)(vary * 8f); float inv = 1f / size; byte[] rowOf = RowOf; int[] reciprocal = Reciprocal; sbyte[] grain = _grain;
                for (int j = za; j < zb; j++)
                {
                    float fz = (j - z + 0.5f) * inv, tl = ta + (tc - ta) * fz, across = (tb + (td - tb) * fz - tl) * inv; int target = (int)((tl + across * (xa - x + 0.5f)) * 256f), step = (int)(across * 256f), o = (j * Map.Width + xa) * 4, g = (j & 63) << 6;
                    for (int k = xa; k < xb; k++, o += 4, target += step)
                    {
                        int was = data[o], c = g | (k & 63), noise = dither[(c + shift) & 4095], goal = target + varyBy * grain[c]; if (goal > 65280) goal = 65280;
                        int gap = goal - (was << 8); gap &= ~(gap >> 31); // never stands up again
                        int now = ((was << 8) + ((gap * growBy) >> 14) + (noise & 255)) >> 8; if (data[o + 3] > 200) continue; // burnt off: nothing left to lodge
                        if (now < least) least = now; laid += now - was; data[o] = (byte)now;
                        // Turn the lie of the crop toward the wind by the share of stems that moved. Straw already lying downwind stays exactly where it is.
                        int moved = ((((now - was) << 12) + was * combBy) * reciprocal[now]) >> 12, dir = data[o + 1], by = turn[(rowOf[moved] << 8) | ((heading - dir) & 255)] & -((now + 255) >> 8);
                        data[o + 1] = (byte)(((dir << 8) + by + ((noise >> 8) & 255)) >> 8);
                    }
                }
                if (size == 4 && columns == 4 && zb - za == 4 && least > _floor[cover]) _floor[cover] = (byte)least;
            }
            else if (turns)
            {
                int row = (int)(MathF.Sqrt(MathX.Saturate(comb)) * (TurnRows - 1) + 0.5f) << 8;
                for (int j = za; j < zb; j++)
                    for (int k = 0, o = (j * Map.Width + xa) * 4, c = (((j & 63) << 6) | (xa & 63)) + shift; k < columns; k++, o += 4, c++)
                    {
                        int dir = data[o + 1], by = turn[row | ((heading - dir) & 255)] & -((data[o] + 255) >> 8); data[o + 1] = (byte)(((dir << 8) + by + ((dither[c & 4095] >> 8) & 255)) >> 8);
                    }
            }
            if (strips)
                for (int j = za; j < zb; j++)
                    for (int k = 0, o = (j * Map.Width + xa) * 4, c = (((j & 63) << 6) | (xa & 63)) + shift; k < columns; k++, o += 4, c++)
                    {
                        if (data[o + 3] > 200) continue; // ash blowing off a burnt field is not soil loss
                        int before = data[o + 2], after = ((before << 8) + (((255 - before) * stripBy) >> 8) + (dither[c & 4095] >> 16)) >> 8; data[o + 2] = (byte)after; stripped += after - before;
                    }
            _changed = true; if (xa < _minX) _minX = xa; if (xb - 1 > _maxX) _maxX = xb - 1; if (za < _minZ) _minZ = za; if (zb - 1 > _maxZ) _maxZ = zb - 1; if (laid + stripped == 0) return;
            ref Parcel r = ref Parcels[parcel]; float scale = _cellArea / 255f, added = (laid + stripped) * scale; r.Lodged += laid * scale; r.Scoured += stripped * scale; r.SumX += added * x; r.SumZ += added * z; r.LastChange = _tick;
            if (top > r.PeakSpeed) { r.PeakSpeed = top; r.PeakX = x; r.PeakZ = z; r.PeakTick = _tick; }
        }

        /// <summary>
        /// How far straw turns when a share of it is laid afresh along the wind: the bearing of (1 - share) old + share new. Rows are shares,
        /// spaced as squares because most visits move only a few percent; columns are the angle from the lie to the wind in 1/256 turns; values
        /// are 1/256 of such a step.
        /// </summary>
        static readonly short[] Turn = BuildTurn(); const int TurnRows = 64;
        /// <summary>Row of Turn for a share in 1/4096, and 4096 / n for n up to 255.</summary>
        static readonly byte[] RowOf = BuildRows(); static readonly int[] Reciprocal = BuildReciprocal();
        static byte[] BuildRows() { var t = new byte[4200]; for (int i = 0; i < t.Length; i++) t[i] = (byte)(MathF.Sqrt(MathX.Saturate(i / 4096f)) * (TurnRows - 1) + 0.5f); return t; }
        static int[] BuildReciprocal() { var t = new int[256]; for (int i = 1; i < 256; i++) t[i] = 4096 / i; return t; }
        static short[] BuildTurn()
        {
            var t = new short[TurnRows * 256];
            for (int r = 0; r < TurnRows; r++)
                for (int d = 0; d < 256; d++)
                {
                    float share = MathX.Sq(r / (TurnRows - 1f)), angle = (d < 128 ? d : d - 256) * (MathX.TwoPi / 256f), a = MathF.Atan2(share * MathF.Sin(angle), 1f - share + share * MathF.Cos(angle)); // 128 = dead against the lie
                    t[(r << 8) | d] = (short)MathX.Clamp(MathF.Round(a * (65536f / MathX.TwoPi)), -32767f, 32767f);
                }
            return t;
        }

        /// <summary>Stones flatten and shred in proportion to the kinetic energy they deliver; 300 to 500 J/m2 is a lost wheat crop.</summary>
        void HailTile(int t, int tx, int tz, in AtmosphereSample s)
        {
            Prepare(t, tx, tz); float fall = 4.5f * MathF.Sqrt(s.HailSize), energy = s.HailRate / 3600f * 0.5f * fall * fall * BroadTicks * SimConstants.TickDt; // J/m2 this visit
            float lay = 255f * energy / 520f, shred = 255f * energy / 1500f; float heading = MathX.Bearing(s.Wind.XZ) * (256f / MathX.TwoPi); Shuffle((uint)t ^ 0x5A5A00u); BeginMarch(BroadTicks, BroadTicks);
            int x1 = Math.Min(Map.Width, (tx + 1) * Tile), z1 = Math.Min(Map.Height, (tz + 1) * Tile);
            for (int z = tz * Tile; z < z1; z++)
                for (int x = tx * Tile, o = (z * Map.Width + x) * 4; x < x1; x++, o += 4)
                {
                    int parcel = _cover[(z >> BlockShift) * _blocksX + (x >> BlockShift)]; if (parcel == 0 || _share[Parcels[parcel].Traits + Bins - 1] <= 0f || Map.Data[o + 3] > 200) continue;
                    int noise = _dither[(((z & 63) << 6 | (x & 63)) + _shift) & 4095], was = Map.Data[o], now = Math.Min(255, (int)(was + (255 - was) / 255f * lay + (noise & 255) / 256f));
                    int cut = Map.Data[o + 2], more = cut >= 110 ? cut : Math.Min(110, (int)(cut + shred + (noise >> 16) / 256f)); // bruised and stripped, never dug out
                    if (now == was && more == cut) continue;
                    if (was == 0) Map.Data[o + 1] = (byte)(int)(heading + 256f + (((noise >> 8) & 255) - 128) * 0.2f);
                    Map.Data[o] = (byte)now; Map.Data[o + 2] = (byte)more; Parcels[parcel].HailArea += (now - was + more - cut) * _cellArea / 255f; Parcels[parcel].LastChange = _tick; _changed = true;
                    if (x < _minX) _minX = x; if (x > _maxX) _maxX = x; if (z < _minZ) _minZ = z; if (z > _maxZ) _maxZ = z;
                }
            if (_changed) Touched[t] = true; EndMarch();
        }

        void Sample(float x, float z, out float u, out float w)
        {
            Vec3 v = _ctx.Weather.SampleWind(new Vec3(x, GroundAt(x, z) + SampleHeight, z), SampleHeight, _time); if (!v.IsFinite) v = Vec3.Zero; u = v.X; w = v.Z;
        }
        /// <summary>Coarse sample that steps out of any core too small for this lattice.</summary>
        void SampleAround(float x, float z, out float u, out float w)
        {
            for (int i = 0; i < _swirlCount; i++)
            {
                if (!_swirls[i].Fine) continue; float keep = CoreKeepOut * _swirls[i].Core, dx = x - _swirls[i].Foot.X, dz = z - _swirls[i].Foot.Y, d2 = dx * dx + dz * dz; if (d2 >= keep * keep) continue;
                float d = MathF.Sqrt(d2); if (d < 1e-3f) { dx = 1f; dz = 0f; d = 1f; } x = _swirls[i].Foot.X + dx / d * keep; z = _swirls[i].Foot.Y + dz / d * keep;
            }
            Sample(x, z, out u, out w);
        }

        float GroundAt(float x, float z)
        {
            float fx = MathX.Clamp((x - _area.MinX) / GroundStep, 0f, _gx - 1.001f), fz = MathX.Clamp((z - _area.MinZ) / GroundStep, 0f, _gz - 1.001f); int ix = (int)fx, iz = (int)fz; fx -= ix; fz -= iz; int o = iz * _gx + ix;
            float a = _groundY[o] + (_groundY[o + 1] - _groundY[o]) * fx, b = _groundY[o + _gx] + (_groundY[o + _gx + 1] - _groundY[o + _gx]) * fx; return a + (b - a) * fz;
        }
        /// <summary>Rain-soaked stems are heavier and wet soil lets roots turn, so the same wind counts for more: up to 15 %.</summary>
        float Softening(float x, float z) => _ctx.Ground == null ? 1f : 1f + 0.10f * MathX.Saturate(_ctx.Ground.SoilMoisture(x, z)) + 0.05f * MathX.Saturate(_ctx.Ground.Wetness(x, z));

        /// <summary>Resolves what grows in a tile the first time anything happens there.</summary>
        void Prepare(int t, int tx, int tz)
        {
            if (_ready[t]) return; _ready[t] = true; const int side = Tile >> BlockShift; uint seed = (_ctx.District?.TerrainSeed ?? 0u) ^ 0xC309u;
            for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++)
                {
                    int bx = tx * side + i, bz = tz * side + j, b = bz * _blocksX + bx; float x = _area.MinX + (bx + 0.5f) * 4f * _cell, z = _area.MinZ + (bz + 0.5f) * 4f * _cell;
                    _cover[b] = (ushort)CoverAt(x, z);
                    // fertility, variety and tramlines: patches of weaker and stronger straw 10 to 40 m across
                    // (sampled on turned axes, so the lattice of the noise never lines up with field edges)
                    float patch = 0.12f * SimNoise.Perlin2((0.87f * x + 0.49f * z) / 41f, (0.87f * z - 0.49f * x) / 41f, seed) + 0.07f * SimNoise.Perlin2((0.36f * x - 0.93f * z) / 13f, (0.36f * z + 0.93f * x) / 13f, seed + 7u); _gain[b] = (byte)MathX.Clamp((int)((0.25f + patch) * 510f), 0, 255);
                }
        }

        int CoverAt(float x, float z)
        {
            SurfaceType s = _ctx.Terrain != null ? _ctx.Terrain.Surface(x, z) : SurfaceType.Grass;
            switch (s) { case SurfaceType.Grass: case SurfaceType.Wheat: case SurfaceType.Stubble: case SurfaceType.Dirt: case SurfaceType.Mud: break; default: return 0; }
            int f = FieldIndex(x, z); if (f >= 0) return f + 1;
            return _fieldCount + (s == SurfaceType.Wheat ? 2 : s == SurfaceType.Stubble ? 3 : s == SurfaceType.Grass ? 1 : 4);
        }
        /// <summary>Smallest field containing the point, so a yard drawn inside a quarter section wins over the quarter section.</summary>
        public int FieldIndex(float x, float z)
        {
            int best = -1; float area = float.MaxValue; for (int i = 0; i < _fieldCount; i++) { Rect2 r = Parcels[i + 1].Field.Area; if (!r.Contains(x, z)) continue; float a = r.Width * r.Depth; if (a < area) { area = a; best = i; } } return best;
        }

        /// <summary>Lays a disc flat along a heading. A strip narrower than a cell marks it in proportion to the part it covers.</summary>
        public void Flatten(float x, float z, float radius, float amount, float heading)
        {
            float cover = MathX.Saturate(2f * radius / _cell), r = MathF.Max(radius, 0.5f * _cell); int value = (int)(255f * MathX.Saturate(amount) * cover); if (value <= 0 || !(r < 200f)) return;
            byte dir = (byte)(int)(MathX.WrapTwoPi(heading) * (256f / MathX.TwoPi) + 0.5f); Disc(x, z, r, 0, value, dir);
        }
        public void Burn(float x, float z, float radius, float amount) { int value = (int)(255f * MathX.Saturate(amount)); if (value > 0 && radius < 500f) Disc(x, z, MathF.Max(radius, 0.5f * _cell), 3, value, 0); }

        void Disc(float x, float z, float r, int channel, int value, byte dir)
        {
            if (float.IsNaN(x) || float.IsNaN(z)) return;
            int x0 = Math.Max(0, FirstCell(x - r - _area.MinX)), x1 = Math.Min(Map.Width, FirstCell(x + r - _area.MinX)), z0 = Math.Max(0, FirstCell(z - r - _area.MinZ)), z1 = Math.Min(Map.Height, FirstCell(z + r - _area.MinZ));
            if (r <= 0.5f * _cell && Map.ToCell(x, z, out int cx, out int cz) && cx >= 0 && cz >= 0) { x0 = cx; x1 = cx + 1; z0 = cz; z1 = cz + 1; }
            for (int j = z0; j < z1; j++)
                for (int i = x0; i < x1; i++)
                {
                    float dx = (i + 0.5f) * _cell + _area.MinX - x, dz = (j + 0.5f) * _cell + _area.MinZ - z; if (r > 0.5f * _cell && dx * dx + dz * dz > r * r) continue;
                    int o = (j * Map.Width + i) * 4; if (Map.Data[o + channel] >= value) continue;
                    if (channel == 0) { int t = j / Tile * TilesX + i / Tile; Prepare(t, i / Tile, j / Tile); if (_cover[(j >> BlockShift) * _blocksX + (i >> BlockShift)] == 0) continue; Map.Data[o + 1] = dir; }
                    Map.Data[o + channel] = (byte)value; Touched[j / Tile * TilesX + i / Tile] = true; Map.MarkDirty(i, j);
                }
        }

        public void Save(SaveNode node)
        {
            node.SetBytes("map", GroundMapCodec.Pack(Map.Data, Map.Width, Map.Height, Touched));
            // only the age of the last visit matters, and it is never used beyond one broad interval
            var age = new byte[_last.Length]; for (int i = 0; i < age.Length; i++) age[i] = (byte)MathX.Clamp(_tick - _last[i], 0, BroadTicks);
            node.Set("tick", _tick).SetBytes("age", age); node.SetBytes("wind", _wind);
            var p = node.Array_("parcels");
            for (int i = 0; i < Parcels.Length; i++)
            {
                Parcel c = Parcels[i]; if (c.LastChange == 0 && c.LastReport == 0) continue;
                var o = p.AddObject(); o.Set("i", i).Set("l", c.Lodged).Set("s", c.Scoured).Set("x", c.SumX).Set("z", c.SumZ).Set("h", c.HailArea).Set("v", c.PeakSpeed).Set("px", c.PeakX).Set("pz", c.PeakZ).Set("pt", c.PeakTick).Set("lc", c.LastChange).Set("lr", c.LastReport);
            }
        }

        public void Load(SaveNode node)
        {
            byte[] map = node.GetBytes("map"); if (map != null) GroundMapCodec.Unpack(map, Map.Data, Map.Width, Map.Height, Touched); else { Array.Clear(Map.Data, 0, Map.Data.Length); Array.Clear(Touched, 0, Touched.Length); }
            Map.MarkDirty(0, 0); Map.MarkDirty(Map.Width - 1, Map.Height - 1); Array.Clear(_floor, 0, _floor.Length); // only a shortcut: it fills again as blocks are visited
            _tick = node.GetInt("tick"); byte[] age = node.GetBytes("age"), wind = node.GetBytes("wind");
            for (int i = 0; i < _last.Length; i++) { _last[i] = _tick - (age != null && i < age.Length ? age[i] : BroadTicks); _wind[i] = wind != null && i < wind.Length ? wind[i] : (byte)0; }
            for (int i = 0; i < Parcels.Length; i++) { Parcel c = Parcels[i]; Parcels[i] = new Parcel { Crop = c.Crop, Traits = c.Traits, Field = c.Field }; }
            var p = node["parcels"];
            for (int k = 0; k < p.Count; k++)
            {
                var o = p[k]; int i = o.GetInt("i", -1); if (i < 0 || i >= Parcels.Length) continue; ref Parcel c = ref Parcels[i];
                c.Lodged = o.GetFloat("l"); c.Scoured = o.GetFloat("s"); c.SumX = o.GetFloat("x"); c.SumZ = o.GetFloat("z"); c.HailArea = o.GetFloat("h"); c.PeakSpeed = o.GetFloat("v"); c.PeakX = o.GetFloat("px"); c.PeakZ = o.GetFloat("pz");
                c.PeakTick = o.GetInt("pt"); c.LastChange = o.GetInt("lc"); c.LastReport = o.GetInt("lr");
            }
        }
    }
}
