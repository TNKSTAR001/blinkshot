using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Ground a fire can cross, as 4 m cells in 32 m pages that exist only where flames, embers or water have been. A page also holds the air
    /// above it, sampled twice a second while fire is near, so a thousand burning cells need only a few dozen atmosphere queries.
    /// Each cell is represented by a point scattered inside it instead of its centre. Fire on a regular lattice grows into polygons aligned
    /// with the lattice; on scattered points it keeps the shape the wind gives it, and flames do not stand in rows.
    /// A slot is page * 64 + cell and never changes once handed out.
    /// </summary>
    internal sealed class FireGrid
    {
        public const int Side = 8, Cells = Side * Side, Directions = 16, MaxPages = 4096;
        /// <summary>Eight neighbours plus eight knight's moves, clockwise from north. Sixteen directions keep a round fire round.</summary>
        public static readonly int[] StepX = { 0, 1, 1, 2, 1, 2, 1, 1, 0, -1, -1, -2, -1, -2, -1, -1 }, StepZ = { 1, 2, 1, 1, 0, -1, -1, -2, -1, -2, -1, -1, 0, 1, 1, 2 };

        public struct Page
        {
            public int X, Z;
            /// <summary>10 m wind (east, north) m/s, rain mm/h, moisture of dead fuel in this air, air temperature deg C, rain held by the fuel kg/m2.</summary>
            public Vec2 Wind; public float Rain, Dead, Air, Film;
            /// <summary>Derived from the wind: head-fire speed through dry cured grass m/s, shape of the ellipse, direction the wind blows toward.</summary>
            public float Head, Stretch; public Vec2 Toward;
            /// <summary>Ground wetness 0..1 in the four quarters of the page.</summary>
            public float Wet0, Wet1, Wet2, Wet3;
            /// <summary>Last tick a flame looked at this page. Pages nobody looks at are not sampled.</summary>
            public int Touched;
            /// <summary>Smoke made here since the last puff, g, with the heat that lifts it, MJ, and where it came from.</summary>
            public float SmokeMass, SmokeHeat; public Vec3 SmokeAt; public double SmokeSince;
            /// <summary>When the air was last sampled, s.</summary>
            public double Sampled;
            public int TreeStart, TreeCount;
        }
        public Page[] Pages = new Page[128]; public int PageCount;
        /// <summary>Per cell: burning node or -1, share of fuel already burnt (0..255), hose water on the fuel kg/m2.</summary>
        public int[] Node; public byte[] Burned; public float[] Hose;
        /// <summary>Per cell, derived: fuel class, dry load kg/m2, cured share, ground height, uneven growth 0.8..1.2, and spread factor of the fuel as wet as it is now.</summary>
        public byte[] Fuel; public float[] Load, Cured, Height, Patch, Ready;
        public readonly List<int> Trees = new List<int>();

        SimContext _ctx; int[] _hash = new int[512]; // page index + 1, 0 = free; power of two, at most half full
        Rect2 _bounds; bool _bounded; uint _seed;

        public FireGrid() { Allocate(Pages.Length); }
        void Allocate(int pages)
        {
            int n = pages * Cells, old = Node?.Length ?? 0; Array.Resize(ref Pages, pages); Array.Resize(ref Node, n); Array.Resize(ref Burned, n); Array.Resize(ref Hose, n); Array.Resize(ref Fuel, n); Array.Resize(ref Load, n); Array.Resize(ref Cured, n); Array.Resize(ref Height, n); Array.Resize(ref Patch, n); Array.Resize(ref Ready, n);
            for (int i = old; i < n; i++) Node[i] = -1;
        }

        public void Init(SimContext ctx)
        {
            _ctx = ctx; DistrictDef d = ctx.District; _seed = SimRandom.Hash32((d?.TerrainSeed ?? 0u) ^ 0xF12EF1E1u); _bounded = d != null && d.Bounds.Width > 0f; if (_bounded) _bounds = d.Bounds.Expanded(120f); PageCount = 0; Trees.Clear(); Array.Clear(_hash, 0, _hash.Length); Array.Clear(Burned, 0, Burned.Length); Array.Clear(Hose, 0, Hose.Length); Array.Clear(Fuel, 0, Fuel.Length); Array.Clear(Pages, 0, Pages.Length);
            for (int i = 0; i < Node.Length; i++) Node[i] = -1;
        }

        // ---------------------------------------------------------------- lookup

        static int HashOf(int px, int pz, int mask) => (int)(SimRandom.Hash32(unchecked((uint)px * 73856093u ^ (uint)pz * 19349663u)) & (uint)mask);
        /// <summary>Slot of a cell, or -1 when no page covers it yet.</summary>
        public int Find(int ix, int iz)
        {
            int px = ix >> 3, pz = iz >> 3, mask = _hash.Length - 1, h = HashOf(px, pz, mask);
            while (true) { int p = _hash[h] - 1; if (p < 0) return -1; if (Pages[p].X == px && Pages[p].Z == pz) return p * Cells + ((iz & 7) << 3) + (ix & 7); h = (h + 1) & mask; }
        }
        /// <summary>Slot of a cell, creating its page. -1 outside the district or when the whole budget of burnt land is used up.</summary>
        public int Slot(int ix, int iz, out bool created)
        {
            created = false; int found = Find(ix, iz); if (found >= 0) return found; float x = (ix + 0.5f) * GroundCells.Size, z = (iz + 0.5f) * GroundCells.Size;
            if (PageCount >= MaxPages || (_bounded && !_bounds.Contains(x, z))) return -1; AddPage(ix >> 3, iz >> 3); created = true; return (PageCount - 1) * Cells + ((iz & 7) << 3) + (ix & 7);
        }
        public void AddPage(int px, int pz)
        {
            if (PageCount == Pages.Length) Allocate(Pages.Length * 2); int p = PageCount++; Pages[p] = new Page { X = px, Z = pz, Touched = int.MinValue };
            if (PageCount * 2 > _hash.Length) { _hash = new int[_hash.Length * 2]; for (int i = 0; i < PageCount; i++) Insert(i); } else Insert(p);
            float x0 = px * Side * GroundCells.Size, z0 = pz * Side * GroundCells.Size, w = Side * GroundCells.Size; Pages[p].TreeStart = Trees.Count; TreeDef[] trees = _ctx.District?.Trees;
            if (trees != null) for (int i = 0; i < trees.Length; i++) { Vec2 t = trees[i].Position; if (t.X >= x0 && t.X < x0 + w && t.Y >= z0 && t.Y < z0 + w) Trees.Add(i); }
            Pages[p].TreeCount = Trees.Count - Pages[p].TreeStart;
        }
        void Insert(int p) { int mask = _hash.Length - 1, h = HashOf(Pages[p].X, Pages[p].Z, mask); while (_hash[h] != 0) h = (h + 1) & mask; _hash[h] = p + 1; }

        public void Cell(int slot, out int ix, out int iz) { ref Page p = ref Pages[slot / Cells]; ix = (p.X << 3) + (slot & 7); iz = (p.Z << 3) + ((slot >> 3) & 7); }
        /// <summary>The point that stands for a cell: anywhere in it except within 30 cm of the edge, always the same.</summary>
        public Vec3 Point(int slot)
        {
            Cell(slot, out int ix, out int iz); uint h = SimRandom.Combine(_seed, unchecked((uint)GroundCells.Pack(ix, iz))); return new Vec3((ix + 0.075f + 0.85f * ((h & 0xFFFF) / 65535f)) * GroundCells.Size, Height[slot], (iz + 0.075f + 0.85f * ((h >> 16) / 65535f)) * GroundCells.Size);
        }

        // ---------------------------------------------------------------- what is there

        /// <summary>Fuel class of a cell, worked out from field, surface and buildings the first time anyone asks.</summary>
        public GroundFuel FuelAt(int slot) { if (Fuel[slot] == 0) Classify(slot); return (GroundFuel)Fuel[slot]; }

        void Classify(int slot)
        {
            Cell(slot, out int ix, out int iz); float x = (ix + 0.5f) * GroundCells.Size, z = (iz + 0.5f) * GroundCells.Size; ITerrain land = _ctx.Terrain; Height[slot] = land != null ? land.Height(x, z) : 0f;
            SurfaceType surface = land != null ? land.Surface(x, z) : SurfaceType.Grass; FieldDef field = _ctx.Crops?.FieldAt(x, z); GroundFuel fuel = Cover(surface, field); if (fuel != GroundFuel.Barrier && InsideBuilding(x, z)) fuel = GroundFuel.Building;
            Fuel[slot] = (byte)fuel; Patch[slot] = 1f + MathX.Clamp(0.28f * SimNoise.Perlin2(x * 0.055f, z * 0.055f, _seed), -0.2f, 0.2f);
            if (FireFuel.Burns(fuel))
            {
                FireFuel.GroundTraits t = FireFuel.Traits(fuel); bool known = field != null; Cured[slot] = known && field.Moisture > 0f && fuel != GroundFuel.Fallow ? FireFuel.Curing(field.Moisture) : t.Cured; if (fuel == GroundFuel.Milo) Cured[slot] = MathF.Min(Cured[slot], 0.35f); // a growing crop, whatever the field says
                // taller stands carry more; green stems largely survive, so only part of them is fuel
                Load[slot] = t.Load * (known && field.Height > 0f ? MathX.Clamp(field.Height / t.Height, 0.5f, 1.6f) : 1f) * (0.45f + 0.55f * Cured[slot]) * Patch[slot];
            }
            Refresh(slot);
        }
        static GroundFuel Cover(SurfaceType surface, FieldDef field)
        {
            switch (surface)
            {
                case SurfaceType.Grass: case SurfaceType.Wheat: case SurfaceType.Stubble: break;
                // tilled ground still carries whatever grows or lies on it
                case SurfaceType.Dirt: case SurfaceType.Clay: if (field == null) return GroundFuel.Barrier; break;
                default: return GroundFuel.Barrier; // roads, water, rock, slabs, river bed, open mud
            }
            if (field == null) return surface == SurfaceType.Wheat ? GroundFuel.Wheat : surface == SurfaceType.Stubble ? GroundFuel.Stubble : GroundFuel.Grass;
            switch (field.Crop) { case CropType.WinterWheat: return GroundFuel.Wheat; case CropType.Stubble: return GroundFuel.Stubble; case CropType.Milo: return GroundFuel.Milo; case CropType.Fallow: return GroundFuel.Fallow; case CropType.Lawn: return GroundFuel.Lawn; default: return GroundFuel.Grass; }
        }
        bool InsideBuilding(float x, float z)
        {
            var all = _ctx.Structures?.All; if (all == null) return false;
            for (int i = 0; i < all.Count; i++)
            {
                StructureInstance s = all[i]; if (s?.Archetype == null) continue; Vec3 h = s.Archetype.HalfExtents, l = s.Pose.InverseTransformPoint(new Vec3(x, s.Pose.Position.Y, z)); if (MathF.Abs(l.X) <= h.X && MathF.Abs(l.Z) <= h.Z) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- how wet it is

        /// <summary>Moisture of the fuel in a cell, fraction of dry mass: what the air gives it, dew or rain on the ground, rain and hose water on the stems.</summary>
        public float Moisture(int slot)
        {
            ref Page p = ref Pages[slot / Cells]; int c = slot & 63; float wet = (c & 4) == 0 ? (c < 32 ? p.Wet0 : p.Wet2) : c < 32 ? p.Wet1 : p.Wet3;
            return p.Dead + 1.2f * wet * MathF.Sqrt(MathF.Max(0f, wet)) + (p.Film + Hose[slot]) / MathF.Max(0.05f, Load[slot]);
        }
        /// <summary>Works the cell's spread factor out again. Called whenever its moisture may have changed, so it is always a pure function of saved state.</summary>
        public void Refresh(int slot)
        {
            var fuel = (GroundFuel)Fuel[slot]; if (!FireFuel.Burns(fuel)) { Ready[slot] = 0f; return; } ref Page p = ref Pages[slot / Cells];
            Ready[slot] = FireFuel.MoistureFactor(Moisture(slot), p.Wind.Length) * FireFuel.CuringFactor(Cured[slot]) * FireFuel.Traits(fuel).Pace * Patch[slot];
        }

        /// <summary>Samples the air over a page and brings its cells up to date.</summary>
        public void Sample(int page, double time, bool first)
        {
            ref Page p = ref Pages[page]; float seconds = first ? 0f : MathX.Clamp((float)(time - p.Sampled), 0f, 60f); p.Sampled = time; float w = Side * GroundCells.Size, x = (p.X + 0.5f) * w, z = (p.Z + 0.5f) * w, g = _ctx.Terrain != null ? _ctx.Terrain.Height(x, z) : 0f, humidity = 45f; p.Air = 25f; p.Rain = 0f; p.Wind = Vec2.Zero;
            if (_ctx.Weather != null)
            {
                AtmosphereSample a = _ctx.Weather.SampleAtmosphere(new Vec3(x, g + 10f, z), 10f, time); if (a.Wind.IsFinite) p.Wind = a.Wind.XZ;
                p.Rain = MathX.Clamp(a.RainRate, 0f, 400f) + 0.5f * MathX.Clamp(a.HailRate, 0f, 400f); if (!(p.Rain >= 0f)) p.Rain = 0f; if (a.Temperature > -60f && a.Temperature < 70f) { p.Air = a.Temperature; if (a.Dewpoint > -80f && a.Dewpoint < 45f) humidity = FireFuel.RelativeHumidity(a.Temperature, a.Dewpoint); }
            }
            p.Dead = FireFuel.DeadMoisture(p.Air, humidity); float u = p.Wind.Length;
            // Stems catch about a third of the rain until they are dripping, and dry again at a few tenths of a millimetre an hour.
            p.Film = MathX.Clamp(p.Film + seconds * (0.35f * p.Rain - (0.10f + 0.06f * u) * (1f - 0.01f * humidity)) / 3600f, 0f, 0.25f);
            IGround soil = _ctx.Ground; if (soil != null) { float q = 0.25f * w; p.Wet0 = Clean(soil.Wetness(x - q, z - q)); p.Wet1 = Clean(soil.Wetness(x + q, z - q)); p.Wet2 = Clean(soil.Wetness(x - q, z + q)); p.Wet3 = Clean(soil.Wetness(x + q, z + q)); }
            float dried = seconds * (0.10f + 0.06f * u) * (1f - 0.01f * humidity) / 3600f; int slot = page * Cells;
            for (int i = 0; i < Cells; i++, slot++) { if (Hose[slot] > 0f && Node[slot] < 0) Hose[slot] = MathF.Max(0f, Hose[slot] - dried); if (Fuel[slot] >= (byte)GroundFuel.Grass) Refresh(slot); }
            SetPace(page);
        }
        static float Clean(float v) => v > 0f ? MathF.Min(v, 1f) : 0f;

        /// <summary>Spread speed and shape for the page's wind.</summary>
        public void SetPace(int page) { ref Page p = ref Pages[page]; float u = p.Wind.Length; p.Head = FireFuel.HeadSpeed(u); p.Stretch = FireFuel.Eccentricity(u); p.Toward = p.Wind.Normalized; }
    }
}
