using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// The river as a carved channel: where its normal surface lies, how deep it runs and how the banks stand.
    /// Lateral distance is positive toward the left bank looking downstream, which is the bluff side in Calloway County (river flows south, bluffs east).
    /// </summary>
    public sealed class RiverChannel
    {
        /// <summary>Fall of the water surface, m per m. Sand-bed plains rivers run 0.5 to 0.8 m per km.</summary>
        public const float WaterSlope = 0.0006f;
        /// <summary>How far the valley floor lies below the crossroads at the origin, m.</summary>
        public const float ValleyDrop = 7f;
        /// <summary>Nothing beyond this lateral distance is shaped by the channel itself, m.</summary>
        public const float Reach = 62f;

        public readonly Centerline Line; public readonly float HalfWidth, NormalDepth, BankAboveWater;
        readonly float _referenceStation; readonly uint _seed; readonly Rect2 _box; readonly Vec2 _mouth, _course;

        public RiverChannel(RiverDef def, uint seed)
        {
            Line = Centerline.Smooth(def.Centerline, 14f); HalfWidth = def.Width * 0.5f; NormalDepth = def.NormalDepth; BankAboveWater = MathF.Max(0.3f, def.BankHeight - def.NormalDepth); _seed = seed ^ 0x51E7u;
            _referenceStation = Line.Project(0f, 0f, 1e6f, out var r) ? r.Station : 0f; var p = Line.Points; _box = new Rect2(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (Vec2 q in p) { _box.MinX = MathF.Min(_box.MinX, q.X); _box.MaxX = MathF.Max(_box.MaxX, q.X); _box.MinZ = MathF.Min(_box.MinZ, q.Y); _box.MaxZ = MathF.Max(_box.MaxZ, q.Y); }
            _mouth = p[p.Length - 1]; _course = (_mouth - p[0]).Normalized;
        }

        /// <summary>Position relative to the river, or false when it is farther than maxDistance from the water.</summary>
        public bool Project(float x, float z, float maxDistance, out Centerline.Projection r)
        {
            if (x < _box.MinX - maxDistance || x > _box.MaxX + maxDistance || z < _box.MinZ - maxDistance || z > _box.MaxZ + maxDistance) { r = default; return false; }
            return Line.Project(x, z, maxDistance, out r);
        }
        /// <summary>Which side a far-off point is on, judged from the general course of the river.</summary>
        public bool IsLeft(float x, float z) => Vec2.Dot(new Vec2(x, z) - _mouth, _course.Perp) > 0f;
        /// <summary>Station level with a far-off point, from the general course.</summary>
        public float StationNear(float x, float z) => MathX.Clamp(Line.Length + Vec2.Dot(new Vec2(x, z) - _mouth, _course), 0f, Line.Length);

        /// <summary>Normal water surface elevation at a station along the river, m.</summary>
        public float NormalWater(float station) => -ValleyDrop - BankAboveWater - WaterSlope * (station - _referenceStation);
        /// <summary>Valley floor (top of the banks) at a station, m.</summary>
        public float ValleyFloor(float station) => NormalWater(station) + BankAboveWater;

        /// <summary>Pools and riffles: normal depth varies about its mean by a third along the reach.</summary>
        float DepthAt(float station) => NormalDepth * (1f + 0.32f * SimNoise.Perlin2(station / 85f, 3.7f, _seed));
        /// <summary>Half width at the normal water line, a little ragged.</summary>
        float EdgeAt(float station, bool left) => HalfWidth + 1.3f * SimNoise.Perlin2(station / 23f, left ? 11.3f : 47.9f, _seed);

        /// <summary>
        /// Horizontal run of the bank from the water line to the valley floor, m. The current undercuts the outside of a bend and drops
        /// sand on the inside, so outer banks stand steep and inner banks are long point bars.
        /// </summary>
        float BankRun(float station, bool left)
        {
            float bend = Line.CurvatureAt(station - 40f) + Line.CurvatureAt(station) + Line.CurvatureAt(station + 40f), outside = (left ? -bend : bend) * 110f;
            return MathX.Clamp(6f * MathF.Exp(-outside), 2.6f, 17f);
        }

        /// <summary>Cuts the channel into the given land surface. Continuous with the land at the top of the bank.</summary>
        public float Carve(float land, float lateral, float station)
        {
            float d = MathF.Abs(lateral); if (d > Reach) return land; bool left = lateral > 0f;
            float edge = EdgeAt(station, left), water = NormalWater(station);
            if (d <= edge) { float u = d / edge, uu = u * u; return water - DepthAt(station) * (1f - uu * uu); }
            float run = BankRun(station, left), t = (d - edge) / run; if (t >= 1f) return land;
            // concave foot, convex lip: the profile of a slumping silt bank
            return MathX.Lerp(water, land, t * t * (3f - 2f * t) * 0.75f + t * 0.25f);
        }
    }
}
