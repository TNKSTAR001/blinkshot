using System;
using System.Collections.Generic;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>The shipped district, built once for the whole suite. Both objects are read-only after construction.</summary>
    static class WorldFixture
    {
        static readonly Lazy<DistrictDef> LazyDistrict = new Lazy<DistrictDef>(Districts.BridgeAtDusk); static readonly Lazy<Terrain> LazyLand = new Lazy<Terrain>(() => new Terrain(District)); static readonly Lazy<DistrictDef> LazyRange = new Lazy<DistrictDef>(Districts.TestRange); static readonly Lazy<Terrain> LazyRangeLand = new Lazy<Terrain>(() => new Terrain(Range));
        public static DistrictDef District => LazyDistrict.Value;
        public static Terrain Land => LazyLand.Value;
        public static DistrictDef Range => LazyRange.Value;
        public static Terrain RangeLand => LazyRangeLand.Value;

        /// <summary>Context around the real district with stand-ins for every other module.</summary>
        public static SimContext Context(DistrictDef district = null, Terrain land = null, ulong seed = 1)
        {
            var ctx = TestWorld.Create(seed); ctx.District = district ?? District; ctx.Terrain = land ?? (district == null ? Land : new Terrain(district)); ctx.Scenario.SoilMoisture = 0.35f; return ctx;
        }

        public static RoadDef Road(string name, float x, float z)
        {
            RoadDef best = null; float d = float.MaxValue; foreach (RoadDef r in District.Roads) if (r.Name == name) for (int i = 1; i < r.Points.Length; i++) { float q = MathX.DistanceToSegment(new Vec2(x, z), r.Points[i - 1], r.Points[i], out _); if (q < d) { d = q; best = r; } } return best;
        }
        public static StructurePlacement Structure(string name) => Array.Find(District.Structures, s => s.Name == name);
        public static PlaceDef Place(string id) => Array.Find(District.Places, p => p.Id == id);

        /// <summary>Walks a road's centreline: station, position and left-hand normal.</summary>
        public static IEnumerable<(float s, Vec2 p, Vec2 left)> Walk(RoadDef road, float step)
        {
            var line = new Centerline(road.Points); int n = (int)(line.Length / step); for (int i = 0; i <= n; i++) { Vec2 p = line.PointAt(i * step, out Vec2 t); yield return (i * step, p, t.Perp); }
        }
    }
}
