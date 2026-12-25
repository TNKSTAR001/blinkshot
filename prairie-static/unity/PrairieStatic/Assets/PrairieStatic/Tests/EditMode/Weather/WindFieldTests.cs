using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public class WindFieldTests
    {
        static float Speed(Vec3 v) => v.XZ.Length;
        static float FromDeg(Vec2 v) => MathX.WindFromDeg(new Vec3(v.X, 0f, v.Y));

        /// <summary>Mean and peak of a minute of wind at one place, 10 m up.</summary>
        static void Minute(WeatherRig r, Vec2 p, double from, double seconds, out Vec2 mean, out float peak, out float speed)
        {
            mean = Vec2.Zero; peak = 0f; speed = 0f; int n = 0; for (double t = from; t < from + seconds; t += 0.25) { Vec3 w = r.Weather.SampleWind(new Vec3(p.X, 10f, p.Y), 10f, t); mean += w.XZ; speed += Speed(w); peak = Math.Max(peak, Speed(w)); n++; } mean = mean * (1f / n); speed /= n;
        }

        [Test] public void AtThePullOffTheStormArrivesTheWayItShould()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); Vec2 p = WeatherRig.PullOff; double front = -1; for (double t = 60; t < 800 && front < 0; t += 1) if (r.AirAt(p, 10f, t).Temperature < 27.4f) front = t;
            Assert.That(front, Is.InRange(330.0, 620.0), "rear-flank gust front reaches the elevator");
            // Before it: warm, moist, from the south-east, and building.
            Minute(r, p, 0, 60, out Vec2 early, out _, out float early1); Minute(r, p, front - 90, 60, out Vec2 late, out float inflowPeak, out float late1); Assert.That(FromDeg(early), Is.InRange(115f, 165f)); Assert.That(FromDeg(late), Is.InRange(105f, 190f)); Assert.That(late1, Is.GreaterThan(1.35f * early1)); Assert.That(late1, Is.InRange(14f, 24f)); Assert.That(inflowPeak, Is.LessThan(34f));
            for (double t = 0; t < front - 30; t += 20) { AtmosphereSample s = r.AirAt(p, 2f, t); Assert.That(s.Temperature, Is.EqualTo(28.5f).Within(0.8f)); Assert.That(s.Dewpoint, Is.EqualTo(20.5f).Within(0.8f)); Assert.That(s.RainRate, Is.LessThan(0.2f)); }
            // After it: sharply cooler and from the west, with stronger gusts.
            Minute(r, p, front + 45, 90, out Vec2 behind, out float gust, out float behind1); Assert.That(FromDeg(behind), Is.InRange(225f, 330f), "wind swings round to the west"); Assert.That(gust, Is.InRange(24f, 42f)); Assert.That(r.AirAt(p, 2f, front + 60).Temperature, Is.LessThan(27.2f)); Assert.That(r.AirAt(p, 2f, front + 60).Dewpoint, Is.LessThan(20.5f), "air from aloft is drier");
            // Pressure falls as the mesocyclone nears and recovers when it has gone.
            float start = r.AirAt(p, 2f, 0).Pressure, lowest = 1e9f, end = r.AirAt(p, 2f, 900).Pressure; for (double t = 0; t < 900; t += 5) lowest = Math.Min(lowest, r.AirAt(p, 2f, t).Pressure); Assert.That(start - lowest, Is.InRange(250f, 650f), "Pa"); Assert.That(end - lowest, Is.GreaterThan(200f));
            // Rain curtains come and go.
            int wet = 0, changes = 0; bool was = false; for (double t = front; t < 800; t += 2) { bool now = r.AirAt(p, 2f, t).RainRate > 6f; if (now) wet++; if (now != was) changes++; was = now; } Assert.That(wet, Is.GreaterThan(5), "it does rain"); Assert.That(changes, Is.GreaterThanOrEqualTo(3), "with breaks between curtains");
        }

        [Test] public void WindsInEachPartOfTheStormMatchTheBrief()
        {
            var r = new WeatherRig(WeatherRig.Producer).Run(440); StormCellState c = r.Cell; Vec2 m = c.MesoCenter, ahead = c.Motion.Normalized, right = new Vec2(ahead.Y, -ahead.X);
            void Patch(Vec2 at, float size, out Vec2 mean, out float speed, out float peak, out float t) { mean = Vec2.Zero; speed = peak = t = 0f; int n = 0; for (int i = 0; i < 20; i++) for (int j = 0; j < 20; j++) { float x = at.X + (i / 19f - 0.5f) * size, z = at.Y + (j / 19f - 0.5f) * size; AtmosphereSample s = r.Air(x, z); mean += s.Wind.XZ; speed += Speed(s.Wind); peak = Math.Max(peak, Speed(s.Wind)); t += s.Temperature; n++; } mean = mean * (1f / n); speed /= n; t /= n; }
            Patch(m - ahead * 24000f, 2000f, out Vec2 far, out float farSpeed, out _, out float farT); Assert.That(farSpeed, Is.InRange(6.5f, 9.5f), "undisturbed"); Assert.That(FromDeg(far), Is.InRange(148f, 162f));
            Patch(m + right * 1700f + ahead * 1900f, 900f, out Vec2 inflow, out float inflowSpeed, out _, out float inflowT); Assert.That(inflowSpeed, Is.InRange(15f, 24f), "inflow"); Assert.That(FromDeg(inflow), Is.InRange(110f, 200f)); Assert.That(inflowT, Is.EqualTo(farT).Within(0.3f));
            Patch(m + right * 1500f - ahead * 600f, 900f, out Vec2 rfd, out float rfdSpeed, out float rfdPeak, out float rfdT); Assert.That(rfdSpeed, Is.InRange(17f, 27f), "rear-flank downdraft"); Assert.That(rfdPeak, Is.InRange(24f, 42f)); Assert.That(FromDeg(rfd), Is.InRange(225f, 335f)); Assert.That(farT - rfdT, Is.InRange(1.5f, 6.5f), "cooling");
            Vec2 core = c.Position + c.CoreOffset; float strongest = 0f, coldest = 1e9f; for (int k = 0; k < 24; k++) { Patch(core + MathX.FromBearing(k * MathX.TwoPi / 24f) * (0.45f * c.CoreHalfWidth), 400f, out _, out float sp, out _, out float t); strongest = Math.Max(strongest, sp); coldest = Math.Min(coldest, t); } Assert.That(strongest, Is.InRange(9f, 19f), "forward-flank outflow"); Assert.That(farT - coldest, Is.InRange(6.5f, 10.5f), "core cooling");
        }

        [Test] public void GustStripsTravelDownwindAndDoNotShimmer()
        {
            var r = new WeatherRig(WeatherRig.Producer).Run(300);
            foreach (Vec2 at in new[] { new Vec2(2500f, -3000f), new Vec2(-3000f, 7000f) })
            {
                const int n = 50; Vec2 mean = Vec2.Zero; var now = new float[n * n]; for (int i = 0; i < n * n; i++) mean += r.Weather.SampleWind(new Vec3(at.X + i % n * 31f, 10f, at.Y + i / n * 31f), 10f, 290.0).XZ; mean = mean * (1f / (n * n)); Vec2 dir = mean.Normalized;
                float Along(float x, float z, double t) => Vec2.Dot(r.Weather.SampleWind(new Vec3(x, 10f, z), 10f, t).XZ, dir); float[] Field(double t, float shift) { var f = new float[n * n]; for (int i = 0; i < n * n; i++) f[i] = Along(at.X + i % n * 31f + mean.X * shift, at.Y + i / n * 31f + mean.Y * shift, t); return f; }
                float[] first = Field(290.0, 0f); float best = -1f, bestShift = 0f; for (float s = 0f; s <= 12f; s += 0.5f) { float c = Correlation(first, Field(296.0, s)); if (c > best) { best = c; bestShift = s; } }
                float still = Correlation(first, Field(296.0, 0f)); TestContext.WriteLine(FormattableString.Invariant($"after 6 s the pattern matches best ({best:0.00}) when moved {bestShift:0.0} s x mean wind; unmoved {still:0.00}")); Assert.That(best, Is.GreaterThan(0.7f)); Assert.That(bestShift / 6f, Is.InRange(0.95f, 1.35f), "carried at the wind speed a little above the crop"); Assert.That(still, Is.LessThan(best - 0.25f));
            }
        }
        static float Correlation(float[] a, float[] b) { double sa = 0, sb = 0, ab = 0, aa = 0, bb = 0; int n = a.Length; for (int i = 0; i < n; i++) { sa += a[i]; sb += b[i]; ab += a[i] * (double)b[i]; aa += a[i] * (double)a[i]; bb += b[i] * (double)b[i]; } return (float)((ab / n - sa / n * sb / n) / Math.Sqrt((aa / n - sa / n * sa / n) * (bb / n - sb / n * sb / n))); }

        /// <summary>Undisturbed environment wind and nothing else, for measuring the gusts themselves.</summary>
        static WeatherRig OpenAir(float gustiness) => new WeatherRig(WeatherRig.Producer, c => { c.Scenario.Storms = new StormSeedDef[0]; c.Scenario.Environment.Gustiness = gustiness; }).RunCoarse(100);

        [Test] public void GustsHaveTheRightStrengthAndPatchesAreLongerThanWide()
        {
            WeatherRig gusty = OpenAir(0.18f), smooth = OpenAir(0f); Vec2 mean = smooth.Wind(0f, 0f).XZ, d = mean.Normalized, side = new Vec2(-d.Y, d.X); float speed = mean.Length; const int n = 6000; var at = new Vec2[n]; var g0 = new float[n]; double bias = 0, var = 0; var rng = SimRandom.ForStream(3, "test.gusts");
            float Gust(Vec2 p) => (Vec2.Dot(gusty.Wind(p.X, p.Y).XZ, d) - speed) / speed; for (int i = 0; i < n; i++) { at[i] = new Vec2(rng.Range(-4500f, 4500f), rng.Range(-4500f, 4500f)); g0[i] = Gust(at[i]); bias += g0[i] / n; } for (int i = 0; i < n; i++) var += (g0[i] - bias) * (g0[i] - bias) / n;
            // Integral scale: the distance over which one gust stays recognisable, in each direction.
            double Scale(Vec2 dir) { double sum = 0; for (float lag = 5f; lag < 400f; lag += 10f) { double c = 0; for (int i = 0; i < n; i++) c += (g0[i] - bias) * (Gust(at[i] + dir * lag) - bias) / n; sum += Math.Max(0, c / var) * 10; } return sum; }
            double length = Scale(d), width = Scale(side); TestContext.WriteLine(FormattableString.Invariant($"relative gust std {Math.Sqrt(var):0.000}, bias {bias:0.0000}, patches {length:0} m long and {width:0} m wide (integral scales)"));
            Assert.That(Math.Sqrt(var), Is.InRange(0.14, 0.25)); Assert.That(Math.Abs(bias), Is.LessThan(0.015), "gusts average out"); Assert.That(length, Is.InRange(60.0, 200.0)); Assert.That(length / width, Is.InRange(2.0, 4.0), "strips, not blobs");
        }

        [Test] public void AGustHitsFasterThanItFades()
        {
            WeatherRig r = OpenAir(0.18f); float speed = 0f; for (int i = 0; i < 400; i++) speed += Speed(r.Wind(i * 97f % 4000f, i * 211f % 4000f)) / 400f; double rise = 0, fall = 0; int gusts = 0; var g = new float[380]; var rng = SimRandom.ForStream(4, "test.onset");
            for (int k = 0; k < 80; k++)
            {
                var p = new Vec2(rng.Range(-4500f, 4500f), rng.Range(-4500f, 4500f)); for (int i = 0; i < g.Length; i++) g[i] = Speed(r.Weather.SampleWind(new Vec3(p.X, 10f, p.Y), 10f, 2.0 + i * 0.25)) - speed;
                for (int i = 1; i < g.Length - 1; i++) if (g[i] > 0.27f * speed && g[i] >= g[i - 1] && g[i] > g[i + 1]) { int a = i, b = i; while (a > 0 && g[a] > 0.3f * g[i]) a--; while (b < g.Length - 1 && g[b] > 0.3f * g[i]) b++; if (a > 0 && b < g.Length - 1) { rise += (i - a) * 0.25; fall += (b - i) * 0.25; gusts++; } i = b; }
            }
            TestContext.WriteLine(FormattableString.Invariant($"{gusts} strong gusts at fixed points: {rise / gusts:0.0} s to arrive, {fall / gusts:0.0} s to fade, one every {80 * 95.0 / gusts:0} s")); Assert.That(gusts, Is.GreaterThan(40)); Assert.That(fall, Is.GreaterThan(1.3 * rise)); Assert.That(rise / gusts, Is.InRange(1.0, 6.0));
        }

        /// <summary>
        /// Stated bounds: horizontally the wind changes by less than 1.8 m/s per metre, vertically by less than 1.4 m/s per metre above 10 m (below that the logarithmic law rules, tested separately), and by less than
        /// 0.8 m/s from one tick to the next at a fixed point. The steepest places are the leading edges of gusts in the rear-flank outflow.
        /// </summary>
        [Test] public void NothingJumpsInSpaceOrTime()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); var rng = SimRandom.ForStream(9, "test.continuity"); float across = 0f, up = 0f, tick = 0f, stepT = 0f, stepP = 0f, stepRain = 0f, tickT = 0f, tickP = 0f, tickRain = 0f;
            foreach (double at in new[] { 20.0, 210.0, 430.0, 620.0, 700.0, 780.0 })
            {
                Vec2 m = r.CellAt(at).MesoCenter; for (int i = 0; i < 6000; i++)
                {
                    float spread = i % 3 == 0 ? 1500f : i % 3 == 1 ? 5000f : 18000f, h = i % 4 == 0 ? rng.Range(100f, 12000f) : rng.Range(0f, 60f); var p = new Vec3(m.X + rng.Range(-1f, 1f) * spread, h, m.Y + rng.Range(-1f, 1f) * spread); Vec2 d = MathX.FromBearing(rng.Range(0f, MathX.TwoPi)); var q = new Vec3(p.X + d.X, h, p.Z + d.Y); var o = new Vec3(p.X, h + 1f, p.Z);
                    AtmosphereSample a = r.Weather.SampleAtmosphere(p, h, at), b = r.Weather.SampleAtmosphere(q, h, at), c = r.Weather.SampleAtmosphere(p, h, at - SimConstants.TickDt), e = r.Weather.SampleAtmosphere(o, h + 1f, at);
                    across = Math.Max(across, (a.Wind - b.Wind).Length); if (h >= 10f) up = Math.Max(up, (a.Wind - e.Wind).Length); stepT = Math.Max(stepT, Math.Max(Math.Abs(a.Temperature - b.Temperature), Math.Abs(a.Temperature - e.Temperature))); stepP = Math.Max(stepP, Math.Abs(a.Pressure - b.Pressure)); stepRain = Math.Max(stepRain, Math.Abs(a.RainRate - b.RainRate));
                    tick = Math.Max(tick, (a.Wind - c.Wind).Length); tickT = Math.Max(tickT, Math.Abs(a.Temperature - c.Temperature)); tickP = Math.Max(tickP, Math.Abs(a.Pressure - c.Pressure)); tickRain = Math.Max(tickRain, Math.Abs(a.RainRate - c.RainRate));
                }
            }
            TestContext.WriteLine(FormattableString.Invariant($"worst change per metre: wind {across:0.00} m/s horizontally, {up:0.00} vertically, T {stepT:0.000} K, p {stepP:0.0} Pa, rain {stepRain:0.0} mm/h; per tick: wind {tick:0.00} m/s, T {tickT:0.000} K, p {tickP:0.00} Pa, rain {tickRain:0.0} mm/h"));
            Assert.That(across, Is.LessThan(1.8f)); Assert.That(up, Is.LessThan(1.4f)); Assert.That(tick, Is.LessThan(0.8f)); Assert.That(stepT, Is.LessThan(0.08f)); Assert.That(stepP, Is.LessThan(2f)); Assert.That(stepRain, Is.LessThan(4f)); Assert.That(tickT, Is.LessThan(0.03f)); Assert.That(tickP, Is.LessThan(1f)); Assert.That(tickRain, Is.LessThan(3f));
        }

        [Test] public void WindGrowsWithHeightTheWayGroundRoughnessSays()
        {
            float Mean(float z0, float h) { var r = new WeatherRig(1, c => { ((FlatTerrain)c.Terrain).Z0 = z0; c.Scenario.Storms = new StormSeedDef[0]; c.Scenario.Environment.Gustiness = 0f; }); return Speed(r.Wind(300f, 300f, h)); }
            foreach (float z0 in new[] { 0.01f, 0.03f, 0.1f }) Assert.That(Mean(z0, 2f) / Mean(z0, 10f), Is.EqualTo(MathF.Log(1f + 2f / z0) / MathF.Log(1f + 10f / z0)).Within(0.02f), "z0 " + z0);
            Assert.That(Mean(0.5f, 2f), Is.LessThan(0.75f * Mean(0.03f, 2f)), "calmer among trees"); Assert.That(Mean(0.5f, 60f), Is.EqualTo(Mean(0.03f, 60f)).Within(0.2f), "but not far above them"); Assert.That(Mean(0.03f, 0f), Is.LessThan(0.01f), "still at the very ground");
        }

        [Test] public void TheMesocycloneTurnsCyclonicallyAtItsStatedSpeed()
        {
            var r = new WeatherRig(WeatherRig.Producer, c => c.Scenario.Environment.Gustiness = 0f).Run(430); StormCellState c0 = r.Cell; Vec2 m = c0.MesoCenter; float swirl = 0f; const int n = 36;
            for (int k = 0; k < n; k++) { Vec2 e = MathX.FromBearing(k * MathX.TwoPi / n), at = m + e * c0.MesoRadius; Vec3 w = r.Weather.SampleBackgroundWind(new Vec3(at.X, c0.BaseHeight, at.Y), c0.BaseHeight, r.Time); swirl += Vec2.Dot(w.XZ, new Vec2(-e.Y, e.X)) / n; }
            Assert.That(swirl, Is.EqualTo(c0.MesoVmax).Within(0.25f * c0.MesoVmax), "mean tangential wind, counter-clockwise seen from above");
        }

        [Test] public void AirRisesInTheTowerAndSinksBehindTheGustFront()
        {
            var r = new WeatherRig(WeatherRig.Producer, c => c.Scenario.Environment.Gustiness = 0f).Run(430); StormCellState c = r.Cell; float Up(Vec2 p, float h) => r.Weather.SampleBackgroundWind(new Vec3(p.X, h, p.Y), h, r.Time).Y;
            float peak = 0f; for (float h = 500f; h < 13000f; h += 500f) peak = Math.Max(peak, Up(c.Position + c.Tilt * Math.Max(0f, h - c.BaseHeight), h)); Assert.That(peak, Is.EqualTo(c.UpdraftSpeed).Within(0.25f * c.UpdraftSpeed)); Assert.That(Up(c.Position, 0f), Is.EqualTo(0f).Within(1e-4f), "nothing blows through the ground"); Assert.That(Up(c.Position, 1000f), Is.InRange(4f, 0.6f * c.UpdraftSpeed)); Assert.That(Math.Abs(Up(c.Position, 17500f)), Is.LessThan(1f), "it stops at the top");
            Vec2 rear = c.MesoCenter + MathX.FromBearing(MathX.Bearing(c.Motion) + 175f * MathX.Deg2Rad) * 2800f; Assert.That(Up(rear, 600f), Is.LessThan(-0.5f), "rear-flank air is coming down"); Assert.That(Math.Abs(Up(c.Position + new Vec2(-30000f, 0f), 2000f)), Is.LessThan(0.01f));
        }

        [Test] public void OutflowIsShallowAndCoolAirStaysNearTheGround()
        {
            var r = new WeatherRig(WeatherRig.Producer).Run(430); StormCellState c = r.Cell; Vec2 core = c.Position + c.CoreOffset; float Deficit(float h) => r.Weather.SampleAtmosphere(new Vec3(-20000f, h, -20000f), h, r.Time).Temperature - r.Weather.SampleAtmosphere(new Vec3(core.X, h, core.Y), h, r.Time).Temperature;
            Assert.That(Deficit(10f), Is.GreaterThan(6f)); Assert.That(Deficit(700f), Is.InRange(1f, 0.9f * Deficit(10f))); Assert.That(Deficit(2000f), Is.EqualTo(0f).Within(0.3f)); Assert.That(r.Air(core.X, core.Y).PressureDeficit, Is.LessThan(-80f), "the weight of cold air shows on the barometer"); Assert.That(r.Air(c.MesoCenter.X, c.MesoCenter.Y).PressureDeficit, Is.InRange(300f, 600f), "mesocyclone low");
        }

        [Test] public void RainHasAHardEdgeWhereTheInflowMeetsIt()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); double sharp = 0, soft = 0; int n = 0;
            for (double t = 60; t < 560; t += 25)
            {
                StormCellState c = r.CellAt(t); Vec2 core = c.Position + c.CoreOffset, axis = MathX.FromBearing(c.CoreBearing), left = new Vec2(-axis.Y, axis.X); float Rain(float across) { float s = 0f; for (int k = -8; k <= 8; k++) { Vec2 p = core - axis * (0.3f * c.CoreHalfLength) + axis * (k * 90f) + left * across; s += r.AirAt(p, 10f, t).RainRate; } return s / 17f; }
                float peak = 0f; for (float a = -5000f; a < 6000f; a += 50f) peak = Math.Max(peak, Rain(a)); float Edge(float dir) { float first = float.NaN; for (float a = 6500f; a > -2000f; a -= 25f) { float v = Rain(dir * a); if (float.IsNaN(first)) { if (v > 0.04f * peak) first = a; } else if (v > 0.55f * peak) return first - a; } return 1e4f; }
                sharp += Edge(-1f); soft += Edge(1f); n++;
            }
            sharp /= n; soft /= n; TestContext.WriteLine(FormattableString.Invariant($"distance from first drops to heavy rain: {sharp:0} m on the inflow side, {soft:0} m on the far side")); Assert.That(sharp, Is.LessThan(500.0)); Assert.That(soft, Is.GreaterThan(1.8 * sharp));
        }

        [Test] public void TheHookOpensAndClosesForSeconds()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); int gaps = 0; double open = -1, longest = 0; for (double t = 330; t < 600; t += 0.5) { float s = r.CellAt(t).HookStrength; if (s < 0.45f) { if (open < 0) open = t; } else if (open >= 0) { gaps++; longest = Math.Max(longest, t - open); open = -1; } } Assert.That(gaps, Is.GreaterThanOrEqualTo(3)); Assert.That(longest, Is.InRange(2.0, 25.0));
        }

        [Test] public void FarFromTheStormThereIsOnlyTheEnvironment()
        {
            WeatherRig storm = WeatherRig.History(WeatherRig.Producer), none = new WeatherRig(WeatherRig.Producer, c => c.Scenario.Storms = new StormSeedDef[0]).RunCoarse(400);
            for (int k = 0; k < 40; k++) { StormCellState c = storm.CellAt(400); Vec2 p = c.Position + MathX.FromBearing(k * MathX.TwoPi / 40f) * 29000f; AtmosphereSample a = storm.AirAt(p, 10f, 400), b = none.AirAt(p, 10f, 400); Assert.That((a.Wind - b.Wind).Length, Is.LessThan(1e-3f)); Assert.That(a.Temperature, Is.EqualTo(b.Temperature).Within(1e-3f)); Assert.That(a.RainRate, Is.EqualTo(0f)); Assert.That(a.CloudWater, Is.EqualTo(0f)); }
        }
    }
}
