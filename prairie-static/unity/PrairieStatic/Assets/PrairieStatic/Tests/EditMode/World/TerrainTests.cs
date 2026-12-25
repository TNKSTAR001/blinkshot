using System;
using System.Collections.Generic;
using NUnit.Framework;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim.Tests
{
    public class TerrainTests
    {
        static DistrictDef D => WorldFixture.District;
        static Terrain Land => WorldFixture.Land;

        /// <summary>Heights along a wheel path every 10 cm, averaged over the 20 cm a tread bridges.</summary>
        static float[] Path(float x, float z, float dx, float dz, float length)
        {
            int n = (int)(length / 0.1f) + 1; var raw = new float[n]; for (int i = 0; i < n; i++) raw[i] = Land.Height(x + dx * i * 0.1f, z + dz * i * 0.1f); var h = new float[n]; for (int i = 0; i < n; i++) h[i] = (raw[Math.Max(0, i - 1)] + raw[i] + raw[Math.Min(n - 1, i + 1)]) / 3f; return h;
        }
        /// <summary>
        /// Two-mass model of one corner of a pickup rolling over a profile: 1.2 Hz body on 11 Hz wheels. Returns RMS and peak body acceleration, m/s2.
        /// </summary>
        static void Ride(float[] path, float speed, out float rms, out float peak)
        {
            const float ms = 500f, mu = 48f, ks = 29000f, cs = 2700f, kt = 235000f, dt = 1f / 960f; float zs = path[0], zu = zs, vs = 0f, vu = 0f; double sum = 0; int n = 0; peak = 0f;
            for (float s = 0f; s < (path.Length - 2) * 0.1f; s += speed * dt)
            {
                float u = s * 10f; int i = (int)u; float road = MathX.Lerp(path[i], path[i + 1], u - i), spring = ks * (zu - zs) + cs * (vu - vs), a = spring / ms; vs += a * dt; vu += (kt * (road - zu) - spring) / mu * dt; zs += vs * dt; zu += vu * dt;
                if (s < speed) continue; sum += a * a; n++; peak = MathF.Max(peak, MathF.Abs(a));
            }
            rms = (float)Math.Sqrt(sum / Math.Max(1, n));
        }

        [Test]
        public void Two_copies_of_the_land_agree_to_the_last_bit_however_they_are_asked()
        {
            var again = new Terrain(D); var rng = new SimRandom(3, 5);
            for (int i = 0; i < 6000; i++)
            {
                float x = rng.Range(-2900f, 4500f), z = rng.Range(-1800f, 3300f); float h = Land.Height(x, z); Assert.That(again.Height(x, z), Is.EqualTo(h)); Land.Describe(x, z, out var d); Assert.That(d.Height, Is.EqualTo(h)); Assert.That(d.Surface, Is.EqualTo(Land.Surface(x, z)));
            }
        }

        [Test]
        public void Ground_has_no_steps_away_from_cut_banks_and_abutments()
        {
            var rng = new SimRandom(7, 1); float worst = 0f; Vec2 at = Vec2.Zero;
            for (int k = 0; k < 120; k++)
            {
                Vec2 p = new Vec2(rng.Range(-2700f, 4300f), rng.Range(-1600f, 3100f)), dir = MathX.FromBearing(rng.Range(0f, MathX.TwoPi)); float last = Land.Height(p.X, p.Y);
                for (int i = 1; i < 1500; i++)
                {
                    Vec2 q = p + dir * (i * 0.05f); float h = Land.Height(q.X, q.Y), step = MathF.Abs(h - last); last = h; if (step <= worst || Land.River.Project(q.X, q.Y, 45f, out _)) continue; worst = step; at = q;
                }
            }
            Assert.That(worst, Is.LessThan(0.05f), "a slope steeper than 45 degrees, or a step, near " + at);
        }

        [Test]
        public void A_combined_probe_gives_the_same_answers_as_separate_questions()
        {
            var rng = new SimRandom(23, 1); int roads = 0;
            for (int i = 0; i < 9000; i++)
            {
                float x, z; if (i % 3 == 0) { x = rng.Range(-2700f, 4300f); z = rng.Range(-1600f, 3100f); } else { RoadDef r = D.Roads[rng.Range(0, D.Roads.Length)]; int k = rng.Range(1, r.Points.Length); Vec2 p = Vec2.Lerp(r.Points[k - 1], r.Points[k], rng.Next01()); x = p.X + rng.Range(-6f, 6f); z = p.Y + rng.Range(-6f, 6f); }
                Land.Probe(x, z, out var d, out Vec3 n); if (d.Road >= 0 && d.RoadDistance < 3f) roads++; Assert.That(d.Height, Is.EqualTo(Land.Height(x, z))); Assert.That(d.Surface, Is.EqualTo(Land.Surface(x, z)), "at " + x + ", " + z); Vec3 m = Land.Normal(x, z); Assert.That(Vec3.Distance(n, m), Is.LessThan(0.004f), "normal at " + x + ", " + z);
            }
            Assert.That(roads, Is.GreaterThan(2000));
        }

        [Test]
        public void Normals_point_up_and_match_the_slope_a_metre_stick_would_find()
        {
            var rng = new SimRandom(11, 1);
            for (int i = 0; i < 4000; i++)
            {
                float x = rng.Range(-2500f, 4100f), z = rng.Range(-1400f, 2900f); Vec3 n = Land.Normal(x, z); Assert.That(n.Length, Is.EqualTo(1f).Within(1e-4f)); Assert.That(n.Y, Is.GreaterThan(0.5f), "at " + x + ", " + z);
                float along = (Land.Height(x + 0.3f, z) - Land.Height(x - 0.3f, z)) / 0.6f; Assert.That(-n.X / n.Y, Is.EqualTo(along).Within(2e-3f + 0.01f * MathF.Abs(along)));
            }
        }

        [Test]
        public void A_truck_body_floats_along_the_blacktop_at_30_metres_per_second()
        {
            foreach (float z in new[] { -2.71f, -0.99f, 2.71f })
            {
                Ride(Path(-2380f, z, 1f, 0f, 4720f), 30f, out float rms, out float peak); TestContext.WriteLine($"CR 14 west of the river, z {z:0.00}: body {rms:0.00} m/s2 rms, {peak:0.00} peak"); Assert.That(rms, Is.LessThan(0.6f)); Assert.That(peak, Is.LessThan(2.6f)); // half of what makes people reach for a handle
                Ride(Path(2447f, z, 1f, 0f, 1400f), 30f, out rms, out peak); TestContext.WriteLine($"CR 14 east of the river, z {z:0.00}: body {rms:0.00} m/s2 rms, {peak:0.00} peak"); Assert.That(rms, Is.LessThan(0.7f)); Assert.That(peak, Is.LessThan(2.8f));
            }
        }

        [Test]
        public void Gravel_is_rougher_than_blacktop_and_washboard_shakes_the_wheels_before_a_stop()
        {
            Ride(Path(-2380f, -1f, 1f, 0f, 1200f), 15f, out float paved, out _); Ride(Path(-1f, 300f, 0f, 1f, 480f), 15f, out float gravel, out float worst); TestContext.WriteLine($"body at 15 m/s: blacktop {paved:0.00}, gravel {gravel:0.00} m/s2 rms, {worst:0.0} peak"); Assert.That(gravel, Is.GreaterThan(paved * 1.5f)); Assert.That(worst, Is.LessThan(5f));
            float Ripple(float z0) { float sum = 0f; for (int i = 0; i < 400; i++) { float z = z0 + i * 0.05f, bump = Land.Height(-1.5f, z) - 0.5f * (Land.Height(-1.5f, z - 0.37f) + Land.Height(-1.5f, z + 0.37f)); sum += bump * bump; } return MathF.Sqrt(sum / 400f); }
            Assert.That(Ripple(25f), Is.GreaterThan(4f * Ripple(500f)), "corrugations belong ahead of the stop at CR 14");
        }

        [Test]
        public void Every_road_can_be_driven_from_end_to_end_without_a_spike()
        {
            foreach (RoadDef road in D.Roads)
            {
                if (road.BridgeId >= 0) continue; float grade = 0f, kink = 0f, tilt = 0f;
                foreach (float side in new[] { 0f, -0.86f, 0.86f })
                {
                    float h0 = float.NaN, h1 = float.NaN;
                    foreach (var (s, p, left) in WorldFixture.Walk(road, 0.5f))
                    {
                        Vec2 q = p + left * side; float h = Land.Height(q.X, q.Y); if (!float.IsNaN(h0)) { grade = MathF.Max(grade, MathF.Abs(h - h0)); kink = MathF.Max(kink, MathF.Abs(h - 2f * h1 + h0)); } h0 = h1; h1 = h;
                        if (side == 0f) tilt = MathF.Max(tilt, MathF.Abs(Land.Height(p.X + left.X * 0.86f, p.Y + left.Y * 0.86f) - Land.Height(p.X - left.X * 0.86f, p.Y - left.Y * 0.86f)) / 1.72f);
                    }
                }
                TestContext.WriteLine($"{road.Id,2} {road.Name,-18} {road.Surface,-8} grade {100f * grade:0.0} %  kink {1000f * kink:0} mm  tilt {100f * tilt:0.0} %");
                Assert.That(grade, Is.LessThan(road.Width < 4.3f ? 0.13f : 0.11f), road.Name + " grade over a metre"); Assert.That(kink, Is.LessThan(0.045f), road.Name + " bump in half a metre"); Assert.That(tilt, Is.LessThan(0.09f), road.Name + " leans");
            }
        }

        [Test]
        public void Road_surfaces_are_where_the_map_says_they_are()
        {
            foreach (RoadDef road in D.Roads) foreach (var (s, p, _) in WorldFixture.Walk(road, 3f))
            {
                SurfaceType got = Land.Surface(p.X, p.Y); if (road.BridgeId >= 0) { Assert.That(got, Is.Not.EqualTo(SurfaceType.BridgeDeck), "the deck is a structure, not ground"); continue; }
                bool other = false; foreach (RoadDef q in D.Roads) if (q != road) for (int i = 1; i < q.Points.Length; i++) if (MathX.DistanceToSegment(p, q.Points[i - 1], q.Points[i], out _) < q.Width) other = true; foreach (PadDef pad in D.Pads) if (Vec2.Distance(pad.Center, p) < pad.HalfSize.Length + 1f) other = true;
                if (!other) Assert.That(got, Is.EqualTo(road.Surface).Or.EqualTo(road.LowWaterCrossing ? SurfaceType.Concrete : road.Surface), road.Name + " at " + p);
            }
        }

        [Test]
        public void The_road_arrives_level_with_the_bridge_deck_at_both_ends()
        {
            BridgeDef b = D.Bridges[0]; Assert.That(Land.Height(b.Start.X - 0.1f, 0f), Is.EqualTo(b.Start.Y).Within(0.02f)); Assert.That(Land.Height(b.End.X + 0.1f, 0f), Is.EqualTo(b.End.Y).Within(0.02f));
            Assert.That(Land.River.Project(2400f, 0f, 60f, out var at), Is.True); float water = Land.River.NormalWater(at.Station); Assert.That(b.Start.Y - water, Is.EqualTo(5.4f).Within(0.05f)); Assert.That(Land.Height(2400f, 0f), Is.LessThan(water), "the river runs under the middle of the bridge");
        }

        [Test]
        public void Quarry_road_dips_to_the_river_and_climbs_out_again()
        {
            float low = float.MaxValue; for (float x = 2340f; x < 2460f; x += 1f) low = MathF.Min(low, Land.Height(x, 1609f)); Assert.That(Land.River.Project(2400f, 1609f, 60f, out var at), Is.True); Assert.That(low, Is.EqualTo(Land.River.NormalWater(at.Station) + Terrain.FordDeck).Within(0.06f));
            Assert.That(Land.Height(2250f, 1609f) - low, Is.GreaterThan(1.2f)); Assert.That(Land.Height(2560f, 1609f) - low, Is.GreaterThan(2.6f)); Assert.That(Land.Height(2400f, 1640f), Is.LessThan(low - 1f), "open channel upstream of the slab");
        }

        [Test]
        public void Paved_and_gravel_roads_shed_water_to_ditches_on_both_sides()
        {
            foreach (var (x, z, along) in new[] { (-1000f, 0f, true), (1300f, 0f, true), (0f, 1000f, false), (-500f, 1609f, true) })
            {
                float H(float off) { float s = 0f; for (int i = -5; i <= 5; i++) s += along ? Land.Height(x + i, z + off) : Land.Height(x + off, z + i); return s / 11f; }
                float crown = H(0f), edge = 0.5f * (H(3.1f) + H(-3.1f)); Assert.That(crown - edge, Is.InRange(0.04f, 0.16f), "crown at " + x + ", " + z);
                foreach (int side in new[] { -1, 1 }) { float low = float.MaxValue; for (float o = 4.5f; o < 11f; o += 0.25f) low = MathF.Min(low, H(side * o)); Assert.That(edge - low, Is.GreaterThan(0.35f), "ditch at " + x + ", " + z); }
            }
        }

        [Test]
        public void The_plain_is_gentle_and_the_east_bluffs_are_not()
        {
            float lo = float.MaxValue, hi = float.MinValue; for (float x = -2500f; x < 1500f; x += 40f) for (float z = -1400f; z < 2900f; z += 40f) { float h = Land.NaturalHeight(x, z); lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); }
            TestContext.WriteLine($"relief west of the valley {hi - lo:0.0} m"); Assert.That(hi - lo, Is.InRange(10f, 17f)); float sum = 0f, least = float.MaxValue; int n = 0;
            for (float s = 0f; s < Land.River.Line.Length; s += 60f)
            {
                Vec2 p = Land.River.Line.PointAt(s, out Vec2 t); if (p.Y < -1400f || p.Y > 2900f) continue; float top = float.MinValue; for (float o = 60f; o <= 271f; o += 10f) { Vec2 q = p + t.Perp * o; top = MathF.Max(top, Land.NaturalHeight(q.X, q.Y)); }
                float rise = top - Land.River.ValleyFloor(s); sum += rise; n++; least = MathF.Min(least, rise);
            }
            TestContext.WriteLine($"bluffs rise {sum / n:0.0} m on average within 250 m, {least:0.0} m at the lowest gap"); Assert.That(sum / n, Is.InRange(12f, 18f));
        }

        [Test]
        public void Draws_run_downhill_and_the_big_ones_reach_the_river()
        {
            int reach = 0; foreach (DrawLine w in Land.Draws)
            {
                if (w.ReachesRiver) reach++; float last = float.MaxValue, climb = 0f;
                for (int i = 0; i < w.Line.Points.Length; i++) { Vec2 p = w.Line.Points[i]; if (!D.Bounds.Contains(p.X, p.Y)) { last = float.MaxValue; continue; } float h = Land.NaturalHeight(p.X, p.Y); if (last < float.MaxValue) climb = MathF.Max(climb, h - last); last = MathF.Min(last, h); }
                Assert.That(climb, Is.LessThan(0.45f), "water would pond in a draw near " + w.Line.Points[w.Line.Points.Length / 2]);
            }
            Assert.That(reach, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void Building_pads_are_level_and_yards_are_nearly_so()
        {
            foreach (PadDef p in D.Pads)
            {
                Vec2 f = MathX.FromBearing(p.Heading), r = new Vec2(f.Y, -f.X); bool shared = false; foreach (PadDef q in D.Pads) if (!q.Equals(p) && Vec2.Distance(q.Center, p.Center) < q.HalfSize.Length + p.HalfSize.Length + 8f) shared = true; foreach (RoadDef road in D.Roads) for (int i = 1; i < road.Points.Length; i++) if (MathX.DistanceToSegment(p.Center, road.Points[i - 1], road.Points[i], out _) < p.HalfSize.Length + 12f) shared = true; if (shared) continue;
                float lo = float.MaxValue, hi = float.MinValue; for (int i = -4; i <= 4; i++) for (int j = -4; j <= 4; j++) { Vec2 q = p.Center + r * (p.HalfSize.X * i / 4.2f) + f * (p.HalfSize.Y * j / 4.2f); float h = Land.Height(q.X, q.Y); lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); }
                float span = 2f * p.HalfSize.Length; Assert.That(hi - lo, Is.LessThan(MathF.Max(p.HalfSize.X, p.HalfSize.Y) <= 22f ? 0.02f : 0.026f * span), "pad at " + p.Center);
            }
        }

        [Test]
        public void Land_out_to_the_radar_site_and_beyond_is_finite_and_continuous()
        {
            var rng = new SimRandom(5, 9); foreach (float reach in new[] { 30000f, 200000f }) for (int i = 0; i < 4000; i++)
            {
                float x = rng.Range(-reach, reach), z = rng.Range(-reach, reach), h = Land.Height(x, z); Assert.That(float.IsNaN(h) || float.IsInfinity(h), Is.False); Assert.That(MathF.Abs(h), Is.LessThan(300f)); Assert.That(Land.Normal(x, z).IsFinite, Is.True); Assert.That(Land.Roughness(x, z), Is.InRange(1e-4f, 2f)); Assert.That(Land.Exposure(x, z), Is.InRange(0.5f, 1f)); Land.Surface(x, z);
            }
            // The hand-over from the detailed district to open country must not show as a wall.
            for (float z = -1700f; z < 3200f; z += 97f) foreach (float edge in new[] { -2940f, -2908f, -2812f, 4408f, 4412f, 4508f, 4540f }) { float a = Land.Height(edge - 0.25f, z), b = Land.Height(edge + 0.25f, z); Assert.That(MathF.Abs(a - b), Is.LessThan(0.2f), "seam at x " + edge + ", z " + z); }
            Assert.That(Land.Height(-14500f, -9200f), Is.InRange(-60f, 60f));
        }

        [Test]
        public void Wheat_drags_the_wind_more_than_water_and_trees_more_than_wheat()
        {
            float wheat = Land.Roughness(400f, 500f), river = Land.Roughness(2400f, 700f), belt = Land.Roughness(690f, 1400f); Assert.That(wheat, Is.InRange(0.04f, 0.13f)); Assert.That(river, Is.LessThan(wheat)); Assert.That(belt, Is.GreaterThan(wheat * 1.8f));
            float lo = 1f, hi = 0f; for (float x = -2000f; x < 2200f; x += 50f) for (float z = -1200f; z < 2500f; z += 50f) { float e = Land.Exposure(x, z); lo = MathF.Min(lo, e); hi = MathF.Max(hi, e); } Assert.That(lo, Is.InRange(0.55f, 0.85f)); Assert.That(hi, Is.EqualTo(1f).Within(0.02f));
        }

        [Test]
        public void The_test_range_is_flat()
        {
            var range = WorldFixture.RangeLand; foreach (var s in WorldFixture.Range.Structures) for (int i = 0; i < 40; i++) { Vec2 p = s.Position.XZ + MathX.FromBearing(i) * (i * 0.9f); Assert.That(MathF.Abs(range.Height(p.X, p.Y)), Is.LessThan(0.12f), s.Name + " at " + p); }
        }
    }
}
