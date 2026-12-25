using System;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The changing half of the ground. Every 120 m square of country keeps its own small water budget (film on paving, film on leaves, water in packed
    /// clay and in loam, water standing in wheel tracks on hard and on soft roads) fed by the rain that really falls there; a query blends the four nearest
    /// budgets and then looks at the shape of the ground to decide where that water lies: in a rut, a ditch, a hollow in the yard, the river.
    /// Each square is brought up to date every four seconds.
    /// </summary>
    public sealed class GroundSystem : IGround
    {
        const float Size = 120f, StepTime = Period * SimConstants.TickDt; const int Period = 240;
        /// <summary>Water between bone dry and saturated in the top of a packed clay lane and in the plough layer, mm.</summary>
        const float ClayRoom = 14f, LoamRoom = 24f;
        /// <summary>Water that stays between the stones of a worn asphalt surface, mm.</summary>
        const float Texture = 0.3f;

        struct Column { public float Paved, Leaves, Clay, Loam, Tracks, Pools; }
        SimContext _ctx; Terrain _land; Rect2 _area; int _nx, _nz; Column[] _c = new Column[1]; RiverFlow _flow; readonly HoseWater _hose = new HoseWater(); FieldDef[] _fields = Array.Empty<FieldDef>(); float _level;

        public string Name => "Ground";
        public float RiverStage => _flow?.Stage ?? 0f;
        /// <summary>How fast the river is coming up, m per minute.</summary>
        public float RiverTrend => _flow?.Trend ?? 0f;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _land = ctx.Terrain as Terrain; DistrictDef d = ctx.District; _fields = d?.Fields ?? Array.Empty<FieldDef>(); Rect2 b = d?.Bounds ?? default; if (!(b.Width > 0f) || !(b.Depth > 0f)) b = new Rect2(-600f, -600f, 600f, 600f); _area = b.Expanded(180f);
            _nx = MathX.Clamp((int)MathF.Ceiling(_area.Width / Size) + 1, 2, 400); _nz = MathX.Clamp((int)MathF.Ceiling(_area.Depth / Size) + 1, 2, 400); _c = new Column[_nx * _nz]; _level = MathX.Saturate(ctx.Scenario?.SoilMoisture ?? 0.2f);
            for (int i = 0; i < _c.Length; i++) _c[i] = new Column { Clay = _level * ClayRoom, Loam = _level * LoamRoom }; _flow = new RiverFlow(d?.River, d?.River != null ? ctx.Scenario?.RiverStage ?? 0f : 0f);
        }

        // ---------------------------------------------------------------- water budget

        public void Tick(double time, float dt)
        {
            if (_ctx?.Weather == null) return; for (int i = _ctx.Tick % Period; i < _c.Length; i += Period)
            {
                float x = _area.MinX + i % _nx * Size, z = _area.MinZ + i / _nx * Size; AtmosphereSample a = _ctx.Weather.SampleAtmosphere(new Vec3(x, (_ctx.Terrain?.Height(x, z) ?? 0f) + 2f, z), 2f, time); Step(ref _c[i], a);
            }
            _flow.Tick(_ctx, _level);
        }

        /// <summary>Evaporation from a wet surface, mm/h: Penman's wind and humidity term. About 0.9 in the warm inflow ahead of a storm, near nothing in the rain.</summary>
        static float Drying(in AtmosphereSample a) { float gap = Vapour(a.Temperature) - Vapour(a.Dewpoint); return gap > 0f ? 0.0108f * (1f + 0.54f * MathF.Min(30f, a.Wind.Flat.Length)) * gap : 0f; }
        static float Vapour(float t) => 6.112f * MathF.Exp(17.67f * t / (t + 243.5f));

        static void Step(ref Column c, in AtmosphereSample a)
        {
            const float h = StepTime / 3600f; float rain = MathF.Max(0f, a.RainRate) + 0.35f * MathF.Max(0f, a.HailRate), fall = rain * h, dry = Drying(a) * h; if (float.IsNaN(fall + dry)) return;
            // Paving: a film runs off a 2 % crown faster the thicker it is. 100 mm/h keeps about 1.6 mm above the stones in the wheel path (Gallaway 1979).
            c.Paved = MathF.Max(0f, c.Paved + fall - dry); float over = c.Paved - Texture; if (over > 0f) { float rate = 100f * MathF.Pow(over / 1.6f, 1.695f) * h; c.Paved = Texture + over / (1f + rate / over); }
            // Worn tracks gather water from the whole lane and let it out along the road within a few minutes.
            c.Tracks = MathX.Clamp(c.Tracks + 2.5f * fall - c.Tracks * (StepTime / 180f) - dry, 0f, 9f);
            // Leaves hold about a millimetre, the rest drips through.
            float caught = MathF.Min(0.7f * fall, MathF.Max(0f, 1.1f - c.Leaves)); c.Leaves = MathF.Max(0f, c.Leaves + caught - dry); float through = fall - caught;
            float loam = c.Loam / LoamRoom, clay = c.Clay / ClayRoom, into = MathF.Min(through, (12f + 70f * MathX.Sq(1f - MathX.Saturate(loam))) * h); c.Loam += into; c.Loam = MathX.Clamp(c.Loam - 0.3f * dry * loam - 1.5f * h * MathF.Pow(MathX.Saturate(loam), 6f), 0f, LoamRoom);
            // Packed clay takes little and slowly. What it refuses stands in the ruts and keeps soaking after the shower has gone.
            float thirst = (3f + 50f * MathF.Pow(1f - MathX.Saturate(clay), 1.5f)) * h, soak = MathF.Min(fall, thirst), late = MathF.Min(c.Pools * 0.35f, 0.6f * (thirst - soak)); c.Clay = MathX.Clamp(c.Clay + soak + 0.4f * late - (fall > 0f ? 0f : 0.25f * dry * clay), 0f, ClayRoom);
            c.Pools = MathX.Clamp(c.Pools + 2.5f * (fall - soak) + 0.6f * (through - into) - late - dry - c.Pools * (StepTime / 1500f), 0f, 60f);
        }

        Column At(float x, float z)
        {
            float u = MathX.Clamp((x - _area.MinX) / Size, 0f, _nx - 1.001f), v = MathX.Clamp((z - _area.MinZ) / Size, 0f, _nz - 1.001f); if (float.IsNaN(u + v)) return default; int i = (int)u, j = (int)v; u -= i; v -= j; int o = j * _nx + i; ref readonly Column a = ref _c[o], b = ref _c[o + 1], c = ref _c[o + _nx], d = ref _c[o + _nx + 1]; float wa = (1f - u) * (1f - v), wb = u * (1f - v), wc = (1f - u) * v, wd = u * v;
            return new Column { Paved = a.Paved * wa + b.Paved * wb + c.Paved * wc + d.Paved * wd, Leaves = a.Leaves * wa + b.Leaves * wb + c.Leaves * wc + d.Leaves * wd, Clay = a.Clay * wa + b.Clay * wb + c.Clay * wc + d.Clay * wd, Loam = a.Loam * wa + b.Loam * wb + c.Loam * wc + d.Loam * wd, Tracks = a.Tracks * wa + b.Tracks * wb + c.Tracks * wc + d.Tracks * wd, Pools = a.Pools * wa + b.Pools * wb + c.Pools * wc + d.Pools * wd };
        }

        // ---------------------------------------------------------------- questions

        /// <summary>Condition of a point whose shape is already known. Wetness 0..1, depth of water above the ground in m, soil moisture 0..1.</summary>
        public void Sample(float x, float z, in Terrain.Detail d, out float wetness, out float depth, out float soil)
        {
            Column c = At(x, z); float hosed = 0f, soaked = 0f; if (_hose.Any) _hose.Read(x, z, _ctx.Time, out hosed, out soaked); float mm = 0f, loam = MathX.Saturate((c.Loam + soaked) / LoamRoom), clay = MathX.Saturate((c.Clay + 0.6f * soaked) / ClayRoom), level = 1f + MathX.Sq(d.Grade / 0.012f);
            switch (d.Surface)
            {
                case SurfaceType.Asphalt: case SurfaceType.Concrete: case SurfaceType.BridgeDeck: case SurfaceType.Metal: case SurfaceType.Rock: case SurfaceType.WoodFloor:
                {
                    float film = c.Paved + hosed; wetness = MathX.SmoothStep(0f, 0.45f, film); mm = MathF.Max(0f, film - Texture); if (d.Rut > 0f) mm += Fill(d.Rut, d.RutFull, MathF.Min(1000f * d.RutFull, c.Tracks / level)); soil = loam; break;
                }
                case SurfaceType.Gravel:
                {
                    wetness = MathX.SmoothStep(0f, 0.8f, c.Leaves + hosed); if (d.Rut > 0f) mm = Fill(d.Rut, d.RutFull, MathF.Min(1000f * d.RutFull, 0.6f * c.Pools / level)); if (c.Pools > 1f) mm = MathF.Max(mm, 0.6f * Hollow(x, z, c.Pools) / level); soil = 0.5f * clay; break;
                }
                case SurfaceType.Clay: case SurfaceType.Dirt: case SurfaceType.Mud:
                {
                    bool field = d.Field >= 0; soil = field ? loam : clay; wetness = MathF.Max(MathX.SmoothStep(0f, 1f, c.Leaves + hosed), MathX.SmoothStep(0.5f, 0.95f, soil)); float hold = 1f + MathX.Sq(d.Grade / 0.03f);
                    if (d.Rut > 0f) { mm = Fill(d.Rut, d.RutFull, MathF.Min(1000f * d.RutFull, 1.6f * c.Pools / hold)); soil = MathX.Saturate(soil + 0.12f * MathX.Saturate(mm / 20f)); } if (c.Pools > 1f) mm = MathF.Max(mm, Hollow(x, z, c.Pools) / hold); if (d.Surface == SurfaceType.Mud) { soil = MathF.Max(soil, 0.7f); wetness = MathF.Max(wetness, 0.55f); } break;
                }
                case SurfaceType.RiverBed: case SurfaceType.Water: wetness = 1f; soil = 1f; break;
                default: wetness = MathX.SmoothStep(0f, 1f, c.Leaves + hosed); soil = loam; if (c.Pools > 5f) mm = 0.5f * Hollow(x, z, c.Pools - 5f); break;
            }
            // Side ditches take the runoff of road and field; the grassed bed of a draw carries it away as a shallow sheet.
            if (d.Ditch > 0.02f) { mm = MathF.Max(mm, Fill(d.Ditch, d.DitchFull, MathF.Min(650f * d.DitchFull, 6f * c.Pools / (1f + MathX.Sq(d.Grade / 0.03f))))); soil = MathF.Min(1f, soil + 0.12f * MathX.Saturate(d.Ditch / 0.3f)); }
            if (d.Draw > 0.6f) { mm = MathF.Max(mm, 4f * c.Pools * MathX.SmoothStep(0.6f, 1f, d.Draw)); soil = MathF.Min(1f, soil + 0.15f * d.Draw); }
            if (d.Field >= 0 && d.Field < _fields.Length) Plot(_fields[d.Field], ref wetness, ref soil);
            depth = 0.001f * mm; if (_land != null && _land.RiverNear(x, z, out var r)) depth = MathF.Max(depth, _land.River.NormalWater(r.Station) + RiverStage - d.Height); if (depth > 0.0015f) wetness = 1f; if (depth > 0.02f) soil = MathF.Max(soil, MathX.Saturate(0.6f + 2f * depth));
        }
        /// <summary>mm of water at a point that lies some way down a groove whose lowest line holds the given depth.</summary>
        static float Fill(float here, float bottom, float water) => MathF.Max(0f, water - 1000f * MathF.Max(0f, bottom - here));
        /// <summary>Yards and lanes are not flat: about a third of the surface lies in shallow hollows where water gathers.</summary>
        static float Hollow(float x, float z, float pools) { float n = MathX.SmoothStep(0.05f, 0.6f, SimNoise.Perlin2(x / 6.5f, z / 6.5f, 0x9Du)); return n <= 0f ? 0f : MathF.Min(45f, MathF.Max(0f, 1.8f * pools * n - 2f)); }
        /// <summary>Plots of the test range that were watered or dried on purpose keep that state for about an hour.</summary>
        void Plot(FieldDef f, ref float wetness, ref float soil) { if (f.Crop != CropType.Pasture) return; if (f.Moisture > 0.9f) { float left = MathF.Exp(-(float)_ctx.Time / 3600f); wetness = MathF.Max(wetness, f.Moisture * left); soil = MathF.Max(soil, f.Moisture * left); } else if (f.Moisture < 0.08f) soil = MathF.Min(soil, f.Moisture + 0.3f * wetness); }

        void Ask(float x, float z, out float wetness, out float depth, out float soil)
        {
            Terrain.Detail d; if (_land != null) _land.Describe(x, z, out d); else { d = new Terrain.Detail { Road = -1, Field = -1 }; if (_ctx?.Terrain != null) { d.Height = _ctx.Terrain.Height(x, z); d.Surface = _ctx.Terrain.Surface(x, z); } } Sample(x, z, d, out wetness, out depth, out soil);
        }
        public float Wetness(float x, float z) { Ask(x, z, out float w, out _, out _); return w; }
        public float SoilMoisture(float x, float z) { Ask(x, z, out _, out _, out float s); return s; }
        public float WaterDepth(float x, float z) { Ask(x, z, out _, out float d, out _); return d; }

        /// <summary>Wetness and film on a deck under open sky, m.</summary>
        public void OpenDeck(float x, float z, out float wetness, out float depth) { Column c = At(x, z); wetness = MathX.SmoothStep(0f, 0.45f, c.Paved); depth = 0.001f * MathF.Max(0f, c.Paved - Texture); }
        /// <summary>Elevation of open water at a point whose ground lies at the given height, or negative infinity where there is none.</summary>
        public float StandingLevel(float x, float z, float ground) { if (_land == null || !_land.RiverNear(x, z, out var r)) return float.NegativeInfinity; float y = _land.River.NormalWater(r.Station) + RiverStage; return y > ground ? y : float.NegativeInfinity; }

        public float RiverSurface(float x, float z)
        {
            if (_land?.River == null) return (_ctx?.Terrain?.Height(x, z) ?? 0f) - 3f + RiverStage; float station = _land.RiverNear(x, z, out var r) ? r.Station : _land.River.StationNear(x, z); return _land.River.NormalWater(station) + RiverStage;
        }
        /// <summary>Velocity of the river at a point, m/s. Over the slab of the low-water crossing it runs as over a weir, much faster than its depth suggests.</summary>
        public Vec3 CurrentAt(float x, float z)
        {
            if (_land == null || !_land.RiverNear(x, z, out var r)) return Vec3.Zero; float depth = _land.River.NormalWater(r.Station) + RiverStage - _land.Height(x, z); if (depth <= 0.02f) return Vec3.Zero; float v = RiverFlow.Velocity(depth); if (_land.Surface(x, z) == SurfaceType.Concrete) v = MathF.Max(v, 2.4f * MathF.Sqrt(depth)); return new Vec3(r.Left.Y * v, 0f, -r.Left.X * v);
        }
        public void AddWater(float x, float z, float litres, float radius) => _hose.Add(x, z, litres, radius, _ctx?.Time ?? 0.0);

        // ---------------------------------------------------------------- saves

        public void Save(SaveNode node)
        {
            var f = new float[_c.Length]; for (int k = 0; k < 6; k++) { for (int i = 0; i < f.Length; i++) f[i] = k == 0 ? _c[i].Paved : k == 1 ? _c[i].Leaves : k == 2 ? _c[i].Clay : k == 3 ? _c[i].Loam : k == 4 ? _c[i].Tracks : _c[i].Pools; node.SetFloats("w" + (char)('0' + k), f); } _flow.Save(node.Object("river")); _hose.Save(node);
        }
        public void Load(SaveNode node)
        {
            for (int k = 0; k < 6; k++) { float[] f = node.GetFloats("w" + (char)('0' + k)); if (f == null || f.Length != _c.Length) continue; for (int i = 0; i < f.Length; i++) { ref Column c = ref _c[i]; if (k == 0) c.Paved = f[i]; else if (k == 1) c.Leaves = f[i]; else if (k == 2) c.Clay = f[i]; else if (k == 3) c.Loam = f[i]; else if (k == 4) c.Tracks = f[i]; else c.Pools = f[i]; } } _flow.Load(node["river"]); _hose.Load(node);
        }
    }
}
