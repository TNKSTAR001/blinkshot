using System;
using System.Collections.Generic;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The unchanging shape of the land: natural ground, then the river channel, ditches, graded yards and finally road beds laid over
    /// the top. Every query computes the same surface, so a tyre, a boot, a pole and a radar beam agree on where the ground is.
    /// Immutable after construction and safe to read from any thread.
    /// </summary>
    public sealed class Terrain : ITerrain
    {
        /// <summary>Farthest a road's earthworks can reach from its centreline, m.</summary>
        const float RoadReach = 46f;
        const int MaxRoads = 8;
        /// <summary>
        /// The low-water crossing is a concrete slab with pipes through it. Its top stands this far above the normal water line, so it is dry on an
        /// ordinary day and the river runs over it once it has come up by that much, m.
        /// </summary>
        public const float FordDeck = 0.42f;

        /// <summary>What a point on the ground is part of, for systems that need more than height: water collects in ruts and ditches.</summary>
        public struct Detail
        {
            public float Height; public SurfaceType Surface;
            /// <summary>Index into District.Roads, or -1; distance from its centreline and station along the chain.</summary>
            public int Road; public float RoadDistance, RoadStation;
            /// <summary>Depth below the crowned surface in a wheel track, and below the road edge in a ditch, m; then how deep each is at its bottom here.</summary>
            public float Rut, Ditch, RutFull, DitchFull;
            /// <summary>Climb of the road along its length, m per m. Water does not stand on a hill.</summary>
            public float Grade;
            /// <summary>Index into District.Fields or -1.</summary>
            public int Field;
            /// <summary>0..1 inside the grassed bed of a draw.</summary>
            public float Draw;
            public bool InChannel;
        }
        struct RoadHit { public int Chain, Slot; public float Station, Distance, Half, Crown, Ditch, Track, Lateral; public Vec2 Left; }
        struct PadShape { public Vec2 Center, Right, Forward, Half; public float Level, GradeRight, GradeForward, Blend; public SurfaceType Surface; }

        readonly DistrictDef _def; readonly NaturalLand _land; readonly RoadChain[] _chains; readonly LandIndex _index; readonly PadShape[] _pads; readonly bool _flat;
        readonly float[] _logZ0; readonly int _rx, _rz; const float RoughCell = 48f;

        public Terrain(DistrictDef district)
        {
            _def = district ?? new DistrictDef { Bounds = new Rect2(-1000f, -1000f, 1000f, 1000f) }; _land = new NaturalLand(_def); _flat = _land.Flat; _chains = RoadChain.BuildAll(_def);
            for (int i = _chains.Length - 1; i >= 0; i--) _chains[i].Solve(CarvedLand, FindJunctions(i));
            _index = new LandIndex(_land.Area, _land.River);
            for (int c = 0; c < _chains.Length; c++) for (int s = 0; s < _chains[c].Line.SegmentCount; s++) _index.AddSegment(_index.Roads, _chains[c].Line.Points[s], _chains[c].Line.Points[s + 1], RoadReach, c * 65536 + s);
            _index.Roads.Pack();
            for (int i = 0; i < _def.Fields.Length; i++) _index.AddRect(_index.Fields, _def.Fields[i].Area, i);
            _index.Fields.Pack(); _pads = new PadShape[_def.Pads.Length];
            for (int i = 0; i < _pads.Length; i++) _pads[i] = Grade(_def.Pads[i], i);
            for (int i = 0; i < _pads.Length; i++) { PadDef p = _def.Pads[i]; float r = p.HalfSize.Length + p.Blend; _index.AddRect(_index.Pads, new Rect2(p.Center.X - r, p.Center.Y - r, p.Center.X + r, p.Center.Y + r), i); }
            _index.Pads.Pack(); _logZ0 = BuildRoughness(out _rx, out _rz);
        }

        public RiverChannel River => _land.River;
        public IReadOnlyList<DrawLine> Draws => _land.Draws;
        public DistrictDef District => _def;

        /// <summary>Undeveloped ground including the river channel.</summary>
        float CarvedLand(float x, float z)
        {
            float h = _land.Height(x, z); if (_land.River != null && _land.River.Project(x, z, RiverChannel.Reach, out var r)) h = _land.River.Carve(h, r.Lateral, r.Station); return h;
        }
        public float NaturalHeight(float x, float z) => CarvedLand(x, z);
        /// <summary>Position in the river's own frame, or false away from the channel and its banks. Quick, because almost every square of the district answers no at once.</summary>
        public bool RiverNear(float x, float z, out Centerline.Projection r)
        {
            r = default; if (_land.River == null) return false; int cell = _index.At(x, z); return cell >= 0 ? _index.RiverAt(cell, x, z, out r) : _land.River.Project(x, z, RiverChannel.Reach, out r);
        }

        // ---------------------------------------------------------------- roads

        /// <summary>Finds where a chain meets bigger roads, decks and fords, and returns the elevations it must pass through.</summary>
        List<RoadChain.Pin> FindJunctions(int index)
        {
            RoadChain c = _chains[index]; var pins = new List<RoadChain.Pin>(); var met = new List<RoadChain.Junction>();
            for (int k = 0; k < c.Roads.Length; k++)
            {
                RoadDef r = _def.Roads[c.Roads[k]];
                if (r.BridgeId >= 0) AddDeckPins(c, k, r, pins); if (r.LowWaterCrossing && _land.River != null) AddFordPins(c, k, pins);
                for (int end = 0; end < 2; end++)
                {
                    float station = end == 0 ? c.RoadStart[k] : c.RoadEnd[k]; if (end == 0 && k > 0) continue; Vec2 p = c.Line.PointAt(station, out _);
                    for (int j = index + 1; j < _chains.Length; j++)
                    {
                        RoadChain big = _chains[j]; if (!big.Line.Project(p.X, p.Y, 1.5f, out var at)) continue; int slot = big.SlotAt(at.Station); RoadDef road = _def.Roads[big.Roads[slot]]; RoadBuild b = big.Build[slot]; float half = road.Width * 0.5f + b.Shoulder;
                        met.Add(new RoadChain.Junction { Station = station, HalfWidth = half, Stop = r.SpeedLimit > 9f && r.Surface == SurfaceType.Gravel && r.Width > 5f });
                        // Meet the edge of the bigger road, and arrive on a nearly level landing so a truck does not ground its hitch.
                        float edge = big.Elevation(at.Station) - Drop(b.Crown, road.Width * 0.5f) - b.Shoulder * b.ShoulderSlope; for (int side = -1; side <= 1; side++) { float s = station + side * (half + 5f); if (s >= -0.01f && s <= c.Line.Length + 0.01f) pins.Add(new RoadChain.Pin { Station = s, Elevation = edge - (side == 0 ? 0f : 0.04f) }); }
                        if (station < 0.5f) c.JoinedAtStart = true; if (station > c.Line.Length - 0.5f) c.JoinedAtEnd = true; break;
                    }
                }
            }
            c.Junctions = met.ToArray(); return pins;
        }
        void AddDeckPins(RoadChain c, int k, RoadDef r, List<RoadChain.Pin> pins)
        {
            BridgeDef b = null; foreach (var q in _def.Bridges) if (q.Id == r.BridgeId) b = q; if (b == null) return; Vec2 from = c.Line.PointAt(c.RoadStart[k], out _); bool forward = Vec2.Distance(from, b.Start.XZ) <= Vec2.Distance(from, b.End.XZ); float y0 = forward ? b.Start.Y : b.End.Y, y1 = forward ? b.End.Y : b.Start.Y, len = c.RoadEnd[k] - c.RoadStart[k];
            // Carry the deck line past both abutments so the approach arrives level with it.
            for (float s = -16f; s <= len + 16f; s += 8f) { float at = c.RoadStart[k] + s; if (at < 0f || at > c.Line.Length) continue; pins.Add(new RoadChain.Pin { Station = at, Elevation = MathX.Lerp(y0, y1, s / len) }); }
        }
        void AddFordPins(RoadChain c, int k, List<RoadChain.Pin> pins)
        {
            var river = _land.River;
            for (float s = c.RoadStart[k]; s <= c.RoadEnd[k]; s += 4f) { Vec2 p = c.Line.PointAt(s, out _); if (river.Project(p.X, p.Y, river.HalfWidth + 2f, out var at)) pins.Add(new RoadChain.Pin { Station = s, Elevation = river.NormalWater(at.Station) + FordDeck }); }
        }

        /// <summary>Fall from the crown at a distance from the centreline; rounded over the middle metre.</summary>
        static float Drop(float crown, float d) => crown * (MathF.Sqrt(d * d + 0.25f) - 0.5f);

        /// <summary>Nearest point on each road close enough to shape this spot, small roads first.</summary>
        int GatherRoads(int cell, float x, float z, Span<RoadHit> hits)
        {
            int count = 0, a = _index.Roads.Start[cell], end = _index.Roads.Start[cell + 1]; var items = _index.Roads.Items; var q = new Vec2(x, z);
            while (a < end)
            {
                int chain = items[a] >> 16, seg = -1; RoadChain c = _chains[chain]; float best = RoadReach * RoadReach; var pts = c.Line.Points;
                for (; a < end && items[a] >> 16 == chain; a++) { int s = items[a] & 0xFFFF; MathX.DistanceToSegment(q, pts[s], pts[s + 1], out float t); float dd = (q - Vec2.Lerp(pts[s], pts[s + 1], t)).SqrLength; if (dd < best) { best = dd; seg = s; } }
                if (seg < 0 || count == hits.Length) continue; var p = c.Line.OnSegment(q, seg); if (p.Overshoot > 0f && (p.AtStart ? c.JoinedAtStart : c.JoinedAtEnd)) continue; int slot = c.SlotAt(p.Station);
                ref RoadHit h = ref hits[count++]; h.Chain = chain; h.Slot = slot; h.Station = p.Station; h.Distance = p.Distance; h.Lateral = p.Overshoot > 0f ? float.NaN : p.Lateral; h.Left = p.Left; h.Half = c.HalfWidth(p.Station, _def.Roads[c.Roads[slot]]); c.SectionAt(slot, p.Station, out h.Crown, out h.Ditch, out h.Track);
            }
            return count;
        }

        /// <summary>0 over a bridge gap, 1 on the approaches; the last few metres are the abutment slope.</summary>
        static float Earthworks(RoadChain c, float station) => station <= c.BridgeStart || station >= c.BridgeEnd ? 1f : 1f - MathX.SmoothStep(0.6f, 4.4f, MathF.Min(station - c.BridgeStart, c.BridgeEnd - station));

        /// <summary>Travelled way and shoulder: crown, wheel tracks, unevenness and washboard. Past the shoulder it holds the lip elevation.</summary>
        float Bed(in RoadHit hit, float x, float z, out float rut)
        {
            RoadChain c = _chains[hit.Chain]; ref readonly RoadBuild b = ref c.Build[hit.Slot]; float d = hit.Distance, half = hit.Half;
            float bed = c.Elevation(hit.Station) - Drop(hit.Crown, MathF.Min(d, half)) - b.ShoulderSlope * MathX.Clamp(d - half, 0f, b.Shoulder); rut = 0f; if (d >= half + 0.3f) return bed;
            float worn = d <= half ? 1f : 1f - MathX.SmoothStep(half, half + 0.3f, d);
            if (hit.Track > 0f && b.TrackHalf > 0f)
            {
                float u = (d - b.TrackInner) / b.TrackHalf, v = b.TrackOuter > 0f ? (d - b.TrackOuter) / b.TrackHalf : 9f; rut = worn * hit.Track * (MathF.Exp(-0.5f * u * u) + (MathF.Abs(v) < 4f ? MathF.Exp(-0.5f * v * v) : 0f)); bed -= rut;
            }
            bed += worn * Unevenness(b, x, z, c.NearDeck(hit.Station));
            for (int i = 0; i < c.Junctions.Length; i++)
            {
                // Braking wheels hammer corrugations into gravel ahead of every stop: about 0.74 m apart, 15 mm trough to crest.
                if (!c.Junctions[i].Stop) continue; float past = MathF.Abs(hit.Station - c.Junctions[i].Station) - c.Junctions[i].HalfWidth; if (past < 3f || past > 85f) continue;
                float amount = MathX.SmoothStep(3f, 14f, past) * (1f - MathX.SmoothStep(42f, 85f, past)) * (1f - MathX.SmoothStep(half - 0.7f, half, d)); bed += 0.0075f * amount * MathF.Sin(hit.Station * (MathX.TwoPi / 0.74f) + 1.4f * SimNoise.Perlin2(hit.Station / 7f, d * 0.4f, 0xC3u));
            }
            return bed;
        }
        static float Unevenness(in RoadBuild b, float x, float z, float settle) => settle * b.WaveA * SimNoise.Perlin2(x / b.LengthA, z / b.LengthA, 0xA0u) + b.WaveB * SimNoise.Perlin2(x / b.LengthB, z / b.LengthB, 0xA1u) + b.WaveC * SimNoise.Perlin2(x / b.LengthC, z / b.LengthC, 0xB2u);
        /// <summary>True where nothing but the road itself decides the height, so the land below need not be evaluated.</summary>
        bool OnBed(in RoadHit hit) { RoadChain c = _chains[hit.Chain]; return hit.Distance <= hit.Half + c.Build[hit.Slot].Shoulder && (hit.Station <= c.BridgeStart || hit.Station >= c.BridgeEnd); }

        /// <summary>Cross-section at one road: the bed with its shoulder, then foreslope, ditch and backslope down or up to natural ground.</summary>
        void Section(in RoadHit hit, float x, float z, float natural, out float bed, out float bedWeight, out float side, out float sideWeight, out float rut)
        {
            RoadChain c = _chains[hit.Chain]; ref readonly RoadBuild b = ref c.Build[hit.Slot]; float half = hit.Half; bed = Bed(hit, x, z, out rut);
            float lip = c.Elevation(hit.Station) - Drop(hit.Crown, half) - b.ShoulderSlope * b.Shoulder;
            // Ditch bottom where the land stands above it, otherwise the fill simply runs out onto natural ground.
            float bottom = lip - hit.Ditch, ground = natural - 0.03f, gap = MathF.Max(0f, 0.3f - MathF.Abs(bottom - ground)) / 0.3f; side = MathF.Min(bottom, ground) - gap * gap * 0.075f;
            float fill = MathF.Max(0f, lip - side), run = MathX.Clamp(fill * MathX.Lerp(3.6f, 2.4f, MathX.SmoothStep(0.8f, 3f, fill)), 1.2f, 18f), back = MathX.Clamp((natural - side) * 3.2f, 2.5f, 26f), e = hit.Distance - half - b.Shoulder, foot = run + 0.1f + 0.7f * MathX.Saturate(hit.Ditch / 0.3f), open = Earthworks(c, hit.Station);
            bedWeight = open * (1f - MathX.SmoothStep(0f, run, e)); sideWeight = open * (1f - MathX.SmootherStep(foot, foot + back, e));
        }

        // ---------------------------------------------------------------- pads

        static float PadWeight(in PadShape p, float x, float z, out float u, out float v)
        {
            float dx = x - p.Center.X, dz = z - p.Center.Y; u = dx * p.Right.X + dz * p.Right.Y; v = dx * p.Forward.X + dz * p.Forward.Y; float a = MathF.Max(0f, MathF.Abs(u) - p.Half.X), b = MathF.Max(0f, MathF.Abs(v) - p.Half.Y);
            if (a + b <= 0f) return 1f; float dist = MathF.Sqrt(a * a + b * b); return dist >= p.Blend ? 0f : 1f - MathX.SmootherStep(0f, p.Blend, dist);
        }

        /// <summary>Slabs and paving have a straight edge. Loose gravel spreads into the grass and grass creeps back, so its edge wanders by most of a metre.</summary>
        static bool OnPad(in PadShape p, float u, float v, float x, float z)
        {
            float past = MathF.Max(MathF.Abs(u) - p.Half.X, MathF.Abs(v) - p.Half.Y); if (p.Surface == SurfaceType.Concrete || p.Surface == SurfaceType.Asphalt || p.Surface == SurfaceType.Grass) return past <= 0f;
            float wander = 0.7f * SimNoise.Perlin2(x / 5.3f, z / 5.3f, 0xF6u) + 0.35f * SimNoise.Perlin2(x / 1.7f, z / 1.7f, 0xF7u), corner = MathF.Min(p.Half.X, p.Half.Y) * 0.16f, a = MathF.Max(0f, MathF.Abs(u) - p.Half.X + corner), b = MathF.Max(0f, MathF.Abs(v) - p.Half.Y + corner);
            return MathF.Max(past, MathF.Sqrt(a * a + b * b) - corner) <= wander;
        }

        /// <summary>
        /// Small pads are building pads and are dead level. Large ones are yards: a plane of at most 2.5 % that follows the land and
        /// meets the edge of any road it touches.
        /// </summary>
        PadShape Grade(in PadDef def, int index)
        {
            Vec2 f = MathX.FromBearing(def.Heading); var p = new PadShape { Center = def.Center, Forward = f, Right = new Vec2(f.Y, -f.X), Half = def.HalfSize, Blend = MathF.Max(0.5f, def.Blend), Surface = def.Surface }; if (!def.AutoElevation) { p.Level = def.Elevation; return p; }
            bool yard = MathF.Max(def.HalfSize.X, def.HalfSize.Y) > 22f; double sw = 0, su = 0, sv = 0, suu = 0, svv = 0, suv = 0, sh = 0, suh = 0, svh = 0;
            for (int i = -3; i <= 3; i++) for (int j = -3; j <= 3; j++)
            {
                float u = def.HalfSize.X * i / 3f, v = def.HalfSize.Y * j / 3f; Vec2 q = def.Center + p.Right * u + p.Forward * v; float h = GroundForPad(q.X, q.Y, index, out bool road); double w = road ? 9 : 1;
                sw += w; su += w * u; sv += w * v; suu += w * u * u; svv += w * v * v; suv += w * u * v; sh += w * h; suh += w * u * h; svh += w * v * h;
            }
            double mu = su / sw, mv = sv / sw, mh = sh / sw; if (!yard) { p.Level = (float)mh + def.Elevation; return p; }
            double a = suu / sw - mu * mu, b = svv / sw - mv * mv, c = suv / sw - mu * mv, k = suh / sw - mu * mh, l = svh / sw - mv * mh, det = a * b - c * c, gu = det > 1e-6 ? (k * b - l * c) / det : 0, gv = det > 1e-6 ? (l * a - k * c) / det : 0, g = Math.Sqrt(gu * gu + gv * gv);
            if (g > 0.025) { gu *= 0.025 / g; gv *= 0.025 / g; }
            p.GradeRight = (float)gu; p.GradeForward = (float)gv; p.Level = (float)(mh - gu * mu - gv * mv) + def.Elevation; return p;
        }
        /// <summary>Ground a pad has to match: natural land, earlier pads and road beds, but not the ditch it will be built across.</summary>
        float GroundForPad(float x, float z, int padLimit, out bool onRoad)
        {
            float h = CarvedLand(x, z); onRoad = false; int cell = _index.At(x, z); if (cell < 0) return h;
            for (int i = 0; i < padLimit; i++) { float w = PadWeight(_pads[i], x, z, out float u, out float v); if (w > 0f) h = MathX.Lerp(h, _pads[i].Level + _pads[i].GradeRight * u + _pads[i].GradeForward * v, w); }
            Span<RoadHit> hits = stackalloc RoadHit[MaxRoads]; int n = GatherRoads(cell, x, z, hits);
            for (int i = 0; i < n; i++) { Section(hits[i], x, z, h, out float bed, out float w, out _, out _, out _); if (w > 0.35f) { h = MathX.Lerp(h, bed, w); onRoad = true; } }
            return h;
        }

        // ---------------------------------------------------------------- queries

        public float Height(float x, float z)
        {
            int cell = _index.At(x, z); Span<RoadHit> hits = stackalloc RoadHit[MaxRoads]; int n = cell >= 0 && _index.Roads.Start[cell + 1] > _index.Roads.Start[cell] ? GatherRoads(cell, x, z, hits) : 0;
            if (n > 0 && OnBed(hits[n - 1])) return Bed(hits[n - 1], x, z, out _);
            float h = _land.Height(x, z); if (cell < 0) return _land.River != null && _land.River.Project(x, z, RiverChannel.Reach, out var far) ? _land.River.Carve(h, far.Lateral, far.Station) : h;
            if (_index.RiverAt(cell, x, z, out var r)) h = _land.River.Carve(h, r.Lateral, r.Station);
            float cover = 0f;
            if (n > 0) h = WithRoads(cell, hits.Slice(0, n), x, z, h, ref cover); else if (_index.Pads.Start[cell + 1] > _index.Pads.Start[cell]) h = WithPads(cell, x, z, h, ref cover);
            return cover >= 1f || _flat ? h : h + (1f - cover) * Clods(x, z);
        }

        /// <summary>Tillage and turf: a few centimetres of unevenness a truck feels as soon as it leaves the road.</summary>
        static float Clods(float x, float z) => 0.026f * SimNoise.Perlin2(x / 4.1f, z / 4.1f, 0xD4u) + 0.011f * SimNoise.Perlin2(x / 1.3f, z / 1.3f, 0xE5u);

        float WithPads(int cell, float x, float z, float h, ref float cover)
        {
            for (int k = _index.Pads.Start[cell]; k < _index.Pads.Start[cell + 1]; k++)
            {
                ref readonly PadShape p = ref _pads[_index.Pads.Items[k]]; float w = PadWeight(p, x, z, out float u, out float v); if (w <= 0f) continue; h = MathX.Lerp(h, p.Level + p.GradeRight * u + p.GradeForward * v, w); cover = MathF.Max(cover, w);
            }
            return h;
        }
        float WithRoads(int cell, ReadOnlySpan<RoadHit> hits, float x, float z, float natural, ref float cover)
        {
            Span<Vec2> beds = stackalloc Vec2[MaxRoads]; int n = hits.Length; float h = natural;
            for (int i = 0; i < n; i++) { Section(hits[i], x, z, natural, out float bed, out float w, out float side, out float sw, out _); beds[i] = new Vec2(bed, w); if (sw > 0f) h = MathX.Lerp(h, side, sw); cover = MathF.Max(cover, sw * 0.7f); }
            h = WithPads(cell, x, z, h, ref cover);
            for (int i = 0; i < n; i++) if (beds[i].Y > 0f) { h = MathX.Lerp(h, beds[i].X, beds[i].Y); cover = MathF.Max(cover, beds[i].Y); }
            return h;
        }

        public Vec3 Normal(float x, float z)
        {
            const float e = 0.3f; return new Vec3(Height(x - e, z) - Height(x + e, z), 2f * e, Height(x, z - e) - Height(x, z + e)).Normalized;
        }

        public SurfaceType Surface(float x, float z) { Classify(x, z, out var d, false); return d.Surface; }

        /// <summary>Height, surface and the features that decide where water stands.</summary>
        public void Describe(float x, float z, out Detail d)
        {
            int cell = _index.At(x, z);
            if (cell >= 0 && _index.Roads.Start[cell + 1] > _index.Roads.Start[cell])
            {
                Span<RoadHit> hits = stackalloc RoadHit[MaxRoads]; int n = GatherRoads(cell, x, z, hits); if (n > 0 && OnRunningSurface(hits[n - 1])) { DescribeBed(hits[n - 1], x, z, out d); return; }
            }
            Classify(x, z, out d, true);
        }

        /// <summary>Everything a tyre or a boot asks about the ground in one go. Same answers as Height, Normal and Describe, but on a road the neighbours share one projection.</summary>
        public void Probe(float x, float z, out Detail d, out Vec3 normal)
        {
            const float e = 0.3f; int cell = _index.At(x, z);
            if (cell >= 0 && _index.Roads.Start[cell + 1] > _index.Roads.Start[cell])
            {
                Span<RoadHit> hits = stackalloc RoadHit[MaxRoads]; int n = GatherRoads(cell, x, z, hits);
                if (n > 0 && OnRunningSurface(hits[n - 1]))
                {
                    ref RoadHit h = ref hits[n - 1]; DescribeBed(h, x, z, out d); RoadChain c = _chains[h.Chain];
                    if (h.Distance + e < h.Half && h.Station > e && h.Station < c.Line.Length - e && (c.BridgeStart >= c.BridgeEnd || h.Station < c.BridgeStart - e || h.Station > c.BridgeEnd + e))
                    {
                        // Travel direction is the left-hand normal turned back a quarter circle.
                        Vec2 l = h.Left; normal = new Vec3(Shifted(h, -e, 0f, l, x, z) - Shifted(h, e, 0f, l, x, z), 2f * e, Shifted(h, 0f, -e, l, x, z) - Shifted(h, 0f, e, l, x, z)).Normalized; return;
                    }
                    normal = Normal(x, z); return;
                }
            }
            Classify(x, z, out d, true); normal = Normal(x, z);
        }
        float Shifted(RoadHit h, float dx, float dz, Vec2 left, float x, float z)
        {
            h.Station += dx * left.Y - dz * left.X; h.Lateral += dx * left.X + dz * left.Y; h.Distance = MathF.Abs(h.Lateral); return Bed(h, x + dx, z + dz, out _);
        }
        /// <summary>On the travelled way, where nothing but the road decides anything.</summary>
        bool OnRunningSurface(in RoadHit h) { RoadChain c = _chains[h.Chain]; return h.Distance <= h.Half && !float.IsNaN(h.Lateral) && (h.Station <= c.BridgeStart || h.Station >= c.BridgeEnd) && !_def.Roads[c.Roads[h.Slot]].LowWaterCrossing; }
        void DescribeBed(in RoadHit h, float x, float z, out Detail d)
        {
            RoadChain c = _chains[h.Chain]; int road = c.Roads[h.Slot]; SurfaceType s = _def.Roads[road].Surface; d = new Detail { Road = road, RoadDistance = h.Distance, RoadStation = h.Station, Field = -1, Surface = s == SurfaceType.BridgeDeck ? SurfaceType.Asphalt : s, RutFull = h.Track, Grade = GradeAt(c, h.Station) }; d.Height = Bed(h, x, z, out d.Rut);
        }
        static float GradeAt(RoadChain c, float station) => (c.Elevation(station + 3f) - c.Elevation(station - 3f)) * (1f / 6f);

        void Classify(float x, float z, out Detail o, bool full)
        {
            o = new Detail { Road = -1, Field = -1, Surface = SurfaceType.Grass }; int cell = _index.At(x, z); if (full) { o.Height = Height(x, z); o.Draw = _land.DrawCore(x, z); }
            if (cell < 0) { o.Surface = Beyond(x, z, out o.InChannel); return; }
            bool rock = false; RiverChannel river = _land.River; float bank = float.MaxValue;
            if (_index.RiverAt(cell, x, z, out var r)) { bank = MathF.Abs(r.Lateral) - river.HalfWidth; o.InChannel = bank < 0.4f; }
            if (_index.Roads.Start[cell + 1] > _index.Roads.Start[cell])
            {
                Span<RoadHit> hits = stackalloc RoadHit[MaxRoads]; int n = GatherRoads(cell, x, z, hits); float natural = full && n > 0 ? CarvedLand(x, z) : 0f;
                for (int i = n - 1; i >= 0; i--)
                {
                    RoadChain c = _chains[hits[i].Chain]; RoadDef road = _def.Roads[c.Roads[hits[i].Slot]]; RoadBuild b = c.Build[hits[i].Slot]; float e = hits[i].Distance - hits[i].Half, open = Earthworks(c, hits[i].Station);
                    if (full) { Section(hits[i], x, z, natural, out float bed, out float w, out float side, out float sw, out float rut); if (o.Road < 0 || hits[i].Distance < o.RoadDistance) { o.Road = c.Roads[hits[i].Slot]; o.RoadDistance = hits[i].Distance; o.RoadStation = hits[i].Station; } if (e <= 0f) { if (rut >= o.Rut) { o.Rut = rut; o.RutFull = hits[i].Track; } o.Grade = GradeAt(c, hits[i].Station); } else { float dig = MathX.Saturate(sw) * (1f - w) * MathF.Min(hits[i].Ditch, MathF.Max(0f, natural - side)); if (dig > o.Ditch) { o.Ditch = dig; o.DitchFull = hits[i].Ditch; o.Grade = GradeAt(c, hits[i].Station); } } }
                    if (open < 0.98f) { if (open > 0.02f && e < b.Shoulder + 6f) rock = true; continue; }
                    if (e <= 0f) { o.Surface = road.LowWaterCrossing && bank < 4f ? SurfaceType.Concrete : road.Surface == SurfaceType.BridgeDeck ? SurfaceType.Asphalt : road.Surface; return; }
                    if (e <= b.Shoulder) { o.Surface = road.Surface == SurfaceType.Asphalt ? SurfaceType.Gravel : road.Surface; return; }
                    if (road.LowWaterCrossing && bank < 3f && e < 5f) rock = true;
                }
            }
            for (int k = _index.Pads.Start[cell + 1] - 1; k >= _index.Pads.Start[cell]; k--) { ref readonly PadShape p = ref _pads[_index.Pads.Items[k]]; if (PadWeight(p, x, z, out float u, out float v) > 0f && OnPad(p, u, v, x, z)) { o.Surface = p.Surface; return; } }
            if (rock) { o.Surface = SurfaceType.Rock; return; }
            if (o.InChannel) { o.Surface = SurfaceType.RiverBed; return; }
            // bare silt on the steep part of the bank, turf above
            if (bank < 3.2f) { o.Surface = SurfaceType.Mud; return; }
            for (int k = _index.Fields.Start[cell]; k < _index.Fields.Start[cell + 1]; k++) { int i = _index.Fields.Items[k]; if (!_def.Fields[i].Area.Contains(x, z)) continue; o.Field = i; o.Surface = _land.DrawCore(x, z) > 0.62f ? SurfaceType.Grass : SurfaceOf(_def.Fields[i].Crop); return; }
        }

        public static SurfaceType SurfaceOf(CropType crop)
        {
            switch (crop) { case CropType.WinterWheat: return SurfaceType.Wheat; case CropType.Stubble: return SurfaceType.Stubble; case CropType.Milo: case CropType.Fallow: return SurfaceType.Dirt; default: return SurfaceType.Grass; }
        }

        /// <summary>
        /// Country outside the district continues on the same mile grid: quarter sections keyed to their own corner, gravel section
        /// roads between them, pasture on the bluff side. Nobody can drive there, but the storm crosses it and the horizon shows it.
        /// </summary>
        SurfaceType Beyond(float x, float z, out bool channel)
        {
            channel = false; if (_flat) return SurfaceType.Grass; const float mile = 1609f, quarter = mile * 0.5f; float mx = x - mile * MathF.Round(x / mile), mz = z - mile * MathF.Round(z / mile);
            if (_land.River != null && _land.River.Project(x, z, 900f, out var r)) { if (MathF.Abs(r.Lateral) < _land.River.HalfWidth + 0.4f) { channel = true; return SurfaceType.RiverBed; } if (r.Lateral > 0f || r.Lateral > -90f) return SurfaceType.Grass; }
            if (MathF.Abs(mx) < 3.3f || MathF.Abs(mz) < 3.3f) return SurfaceType.Gravel; if (MathF.Abs(mx) < 10f || MathF.Abs(mz) < 10f) return SurfaceType.Grass;
            int qx = (int)MathF.Floor(MathX.Clamp(x, -1e6f, 1e6f) / quarter), qz = (int)MathF.Floor(MathX.Clamp(z, -1e6f, 1e6f) / quarter); float u = SimRandom.Value01(unchecked((uint)(qx * 73 + qz * 977)), _def.TerrainSeed);
            return u < 0.6f ? SurfaceType.Wheat : u < 0.76f ? SurfaceType.Grass : u < 0.87f ? SurfaceType.Stubble : SurfaceType.Dirt;
        }

        public float Exposure(float x, float z) => _flat ? 1f : _land.Exposure(x, z);

        // ---------------------------------------------------------------- roughness

        /// <summary>Roughness length of a surface, m. Standing wheat at 0.85 m drags like a tenth of its height (Wieringa 1993).</summary>
        static float SurfaceZ0(SurfaceType s)
        {
            switch (s)
            {
                case SurfaceType.Wheat: return 0.09f; case SurfaceType.Stubble: return 0.03f; case SurfaceType.Grass: return 0.03f; case SurfaceType.Dirt: case SurfaceType.Clay: case SurfaceType.Mud: return 0.012f;
                case SurfaceType.Water: case SurfaceType.RiverBed: return 0.001f; case SurfaceType.Asphalt: case SurfaceType.Concrete: case SurfaceType.BridgeDeck: case SurfaceType.Gravel: return 0.01f; default: return 0.03f;
            }
        }

        /// <summary>
        /// Wind near the ground feels a few hundred metres of upwind surface, not the square metre below it, so roughness is averaged in
        /// the logarithm over that fetch. It also keeps the wind profile free of steps at field edges. Trees and buildings add drag.
        /// </summary>
        float[] BuildRoughness(out int nx, out int nz)
        {
            Rect2 a = _land.Area; nx = Math.Max(2, (int)MathF.Ceiling(a.Width / RoughCell) + 1); nz = Math.Max(2, (int)MathF.Ceiling(a.Depth / RoughCell) + 1); var log = new float[nx * nz]; var rough = new float[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                float s = 0f; for (int k = 0; k < 5; k++) s += MathF.Log(SurfaceZ0(Surface(a.MinX + (i + (k == 1 ? 0.3f : k == 2 ? -0.3f : 0f)) * RoughCell, a.MinZ + (j + (k == 3 ? 0.3f : k == 4 ? -0.3f : 0f)) * RoughCell))); log[j * nx + i] = s / 5f;
            }
            foreach (var t in _def.Trees) AddDrag(rough, nx, nz, t.Position, t.CrownRadius * t.Height * 1.3f);
            foreach (var s in _def.Structures) AddDrag(rough, nx, nz, s.Position.XZ, 95f);
            // Lettau (1969): z0 is about half the obstacle height times the silhouette area per ground area.
            for (int c = 0; c < log.Length; c++) if (rough[c] > 0f) log[c] = MathF.Log(MathF.Exp(log[c]) + MathF.Min(0.9f, 3.2f * rough[c] / (RoughCell * RoughCell)));
            for (int pass = 0; pass < 3; pass++) { Blur(log, nx, nz, 1, nx); Blur(log, nx, nz, nx, nz); }
            return log;
        }
        void AddDrag(float[] f, int nx, int nz, Vec2 p, float silhouette)
        {
            float u = (p.X - _land.Area.MinX) / RoughCell, v = (p.Y - _land.Area.MinZ) / RoughCell; int i = (int)MathF.Round(u), j = (int)MathF.Round(v); if (i >= 0 && j >= 0 && i < nx && j < nz) f[j * nx + i] += silhouette;
        }
        static void Blur(float[] f, int nx, int nz, int stride, int length)
        {
            int lines = f.Length / length, other = stride == 1 ? nx : 1; var tmp = new float[length];
            for (int l = 0; l < lines; l++) { int o = l * other; for (int i = 0; i < length; i++) tmp[i] = f[o + i * stride]; for (int i = 0; i < length; i++) f[o + i * stride] = 0.5f * tmp[i] + 0.25f * (tmp[Math.Max(0, i - 1)] + tmp[Math.Min(length - 1, i + 1)]); }
        }

        public float Roughness(float x, float z)
        {
            if (_logZ0 == null) return 0.03f; float u = MathX.Clamp((x - _land.Area.MinX) / RoughCell, 0f, _rx - 1.001f), v = MathX.Clamp((z - _land.Area.MinZ) / RoughCell, 0f, _rz - 1.001f); int i = (int)u, j = (int)v; u -= i; v -= j; int o = j * _rx + i;
            // Far outside, settle on the average of mixed cropland.
            float away = MathF.Max(MathF.Max(_land.Area.MinX - x, x - _land.Area.MaxX), MathF.Max(_land.Area.MinZ - z, z - _land.Area.MaxZ)), log = MathX.Lerp(MathX.Lerp(_logZ0[o], _logZ0[o + 1], u), MathX.Lerp(_logZ0[o + _rx], _logZ0[o + _rx + 1], u), v);
            if (away > 0f) log = MathX.Lerp(log, -2.9f, MathX.SmoothStep(0f, 600f, away)); return MathF.Exp(log);
        }
    }
}
