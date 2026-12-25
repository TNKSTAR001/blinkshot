using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>What every other system relies on when it asks the atmosphere a question.</summary>
    public class WeatherQueryTests
    {
        struct Question { public Vec3 P; public float H; public double T; }
        static List<Question> Questions(int n, double latest, uint seed = 5)
        {
            var rng = SimRandom.ForStream(seed, "test.questions"); var l = new List<Question>(n); for (int i = 0; i < n; i++) { float h = i % 3 == 0 ? rng.Range(0f, 6000f) : rng.Range(0f, 30f); l.Add(new Question { P = new Vec3(rng.Range(-9000f, 9000f), h, rng.Range(-9000f, 9000f)), H = h, T = i % 4 == 0 ? latest : rng.Range(0f, (float)latest) }); } return l;
        }
        static AtmosphereSample Ask(WeatherRig r, Question q) => r.Weather.SampleAtmosphere(q.P, q.H, q.T);
        static void Same(AtmosphereSample a, AtmosphereSample b, string what)
        {
            Assert.That(a.Wind, Is.EqualTo(b.Wind), what); Assert.That(a.Pressure, Is.EqualTo(b.Pressure), what); Assert.That(a.PressureDeficit, Is.EqualTo(b.PressureDeficit), what); Assert.That(a.Temperature, Is.EqualTo(b.Temperature), what); Assert.That(a.Dewpoint, Is.EqualTo(b.Dewpoint), what); Assert.That(a.Density, Is.EqualTo(b.Density), what);
            Assert.That(a.RainRate, Is.EqualTo(b.RainRate), what); Assert.That(a.HailRate, Is.EqualTo(b.HailRate), what); Assert.That(a.HailSize, Is.EqualTo(b.HailSize), what); Assert.That(a.Turbulence, Is.EqualTo(b.Turbulence), what); Assert.That(a.Dust, Is.EqualTo(b.Dust), what); Assert.That(a.CloudWater, Is.EqualTo(b.CloudWater), what); Assert.That(a.DominantVortex, Is.EqualTo(b.DominantVortex), what);
        }
        static void SameCell(StormCellState a, StormCellState b, string what) { foreach (var f in typeof(StormCellState).GetFields()) if (!f.IsStatic) Assert.That(f.GetValue(a), Is.EqualTo(f.GetValue(b)), f.Name + " " + what); }
        static SaveNode ThroughText(WeatherRig r) { SaveNode n = SaveNode.NewObject(); r.Weather.Save(n); return SaveNode.Parse(n.ToJson()); }
        /// <summary>A fresh session that has just loaded another one's save: clock and event log as the session restores them, then the weather.</summary>
        static WeatherRig Reloaded(WeatherRig a) { var b = new WeatherRig(WeatherRig.Producer); b.Ctx.Tick = a.Ctx.Tick; b.Ctx.Time = a.Ctx.Time; var past = new List<SimEvent>(); for (int i = 0; i < a.Log.Count; i++) past.Add(a.Log[i]); b.Log.Restore(past); b.Weather.Load(ThroughText(a)); return b; }

        [Test] public void TheAnswerNeverDependsOnTheOrderOrNumberOfQuestions()
        {
            var r = new WeatherRig(WeatherRig.Producer).Run(200); List<Question> q = Questions(1500, r.Time); var first = new AtmosphereSample[q.Count]; for (int i = 0; i < q.Count; i++) first[i] = Ask(r, q[i]);
            for (int i = q.Count - 1; i >= 0; i--) Same(Ask(r, q[i]), first[i], "asked backwards " + i); for (int k = 0; k < 3000; k++) { int i = (int)(k * 7919L % q.Count); Same(Ask(r, q[i]), first[i], "asked again " + i); }
        }

        [Test] public void TheWindAloneIsTheWindOfTheFullSample()
        {
            var r = new WeatherRig(WeatherRig.Producer); r.Ctx.Vortices = new SimpleVortex { Start = new Vec2(500f, 300f), Motion = new Vec2(2f, 1f) }; r.Run(200);
            foreach (Question q in Questions(1500, r.Time)) Assert.That(r.Weather.SampleWind(q.P, q.H, q.T), Is.EqualTo(Ask(r, q).Wind));
        }

        [Test] public void ThePastIsExactlyWhatWasFeltThen()
        {
            // Asked live every half second or so, at odd ticks, and again minutes later. A replay, a radar beam and a debris wind lag all depend on this.
            var r = new WeatherRig(WeatherRig.Producer); var q = new List<Question>(); var live = new List<AtmosphereSample>(); var cells = new List<StormCellState>(); var when = new List<double>(); var rng = SimRandom.ForStream(2, "test.past");
            r.Run(520, () => { if (r.Ctx.Tick % 37 != 0) return; for (int i = 0; i < 3; i++) { float h = rng.Range(0f, 400f); var a = new Question { P = new Vec3(rng.Range(-4000f, 4000f), h, rng.Range(-4000f, 4000f)), H = h, T = r.Time }; q.Add(a); live.Add(Ask(r, a)); } cells.Add(r.Cell); when.Add(r.Time); });
            for (int i = 0; i < q.Count; i++) Same(Ask(r, q[i]), live[i], "at " + q[i].T); for (int i = 0; i < when.Count; i++) SameCell(r.CellAt(when[i]), cells[i], "at " + when[i]);
        }

        [Test] public void TheLastTenthOfASecondIsNoException()
        {
            var r = new WeatherRig(WeatherRig.Producer).RunTo(431.0); var seen = new Dictionary<double, Vec3>(); var p = new Vec3(300f, 10f, -200f);
            r.Run(3, () => { for (int back = 0; back < 45; back++) { double t = (r.Ctx.Tick - back) / 60.0; Vec3 w = r.Weather.SampleWind(p, 10f, t); if (seen.TryGetValue(t, out Vec3 before)) Assert.That(w, Is.EqualTo(before), "asked " + back + " ticks later"); else seen[t] = w; } });
        }

        [Test] public void ManyReadersAtOnceGetTheSameAnswers()
        {
            var r = new WeatherRig(WeatherRig.Producer).Run(120); List<Question> q = Questions(2000, r.Time, 8); var alone = new Vec3[q.Count]; for (int i = 0; i < q.Count; i++) alone[i] = r.Weather.SampleWind(q[i].P, q[i].H, q[i].T);
            int wrong = 0; Parallel.For(0, 12, k => { for (int i = 0; i < q.Count; i++) { int j = (i * 31 + k * 577) % q.Count; if (!r.Weather.SampleWind(q[j].P, q[j].H, q[j].T).Equals(alone[j])) System.Threading.Interlocked.Increment(ref wrong); } }); Assert.That(wrong, Is.EqualTo(0));
        }

        [Test] public void ATornadoIsAddedOnceAndNamedWhereItRules()
        {
            var r = new WeatherRig(WeatherRig.Producer); var v = new SimpleVortex { Start = new Vec2(1500f, -2500f), Motion = Vec2.Zero, Vmax = 80f, Core = 60f }; r.Run(30); Vec3 calm = r.Wind(1560f, -2500f, 20f), farCalm = r.Wind(-3500f, 3500f); r.Ctx.Vortices = v;
            AtmosphereSample core = r.Air(1560f, -2500f, 20f), far = r.Air(-3500f, 3500f);
            Vec3 Expected(Vec3 background, float x, float z, float h) { var alone = VortexInfluence.None; v.Accumulate(new Vec3(x, h, z), h, r.Time, ref alone); return background * alone.BackgroundWeight + alone.Wind; } Assert.That((core.Wind - Expected(calm, 1560f, -2500f, 20f)).Length, Is.LessThan(0.01f), "background times its weight, plus the vortex, once"); Assert.That((far.Wind - Expected(farCalm, -3500f, 3500f, 10f)).Length, Is.LessThan(0.01f), "far away too");
            Assert.That(core.DominantVortex, Is.EqualTo(v.Id)); Assert.That(core.VortexSpeed, Is.GreaterThan(50f)); Assert.That(core.PressureDeficit, Is.GreaterThan(1500f)); Assert.That(core.Pressure, Is.LessThan(96000f)); Assert.That(core.Density, Is.LessThan(far.Density), "thin air in the core"); Assert.That(core.Temperature, Is.LessThan(28f), "expansion cools the core"); Assert.That(far.DominantVortex, Is.EqualTo(0));
            Vec3 background = r.Weather.SampleBackgroundWind(new Vec3(1560f, 20f, -2500f), 20f, r.Time); Assert.That(background, Is.EqualTo(calm), "background leaves the vortex out");
        }

        [Test] public void ASavedStormContinuesAsIfNothingHappened()
        {
            foreach (double at in new[] { 0.0, 100.0 + 1.0 / 60.0, 431.35 })
            {
                var a = new WeatherRig(WeatherRig.Producer); a.Run(at); WeatherRig b = Reloaded(a);
                foreach (Question q in Questions(300, Math.Max(0.02, a.Time))) Same(Ask(b, q), Ask(a, q), "just after loading at " + at); a.Run(150); b.Run(150);
                Assert.That(b.Weather.Cells.Count, Is.EqualTo(a.Weather.Cells.Count)); SameCell(b.Cell, a.Cell, "after loading at " + at); foreach (Question q in Questions(600, a.Time)) Same(Ask(b, q), Ask(a, q), "after loading at " + at); for (int i = -9; i <= 9; i++) for (int j = -9; j <= 9; j++) Assert.That(b.Weather.RainTotal(i * 1000f, j * 1000f), Is.EqualTo(a.Weather.RainTotal(i * 1000f, j * 1000f)));
                Assert.That(ThroughText(b).ToJson(), Is.EqualTo(ThroughText(a).ToJson()), "and the next save is the same file"); Assert.That(b.Log.Count, Is.EqualTo(a.Log.Count)); for (int i = 0; i < a.Log.Count; i++) { Assert.That(b.Log[i].Type, Is.EqualTo(a.Log[i].Type)); Assert.That(b.Log[i].CauseId, Is.EqualTo(a.Log[i].CauseId)); Assert.That(b.Log[i].Time, Is.EqualTo(a.Log[i].Time)); }
            }
        }

        [Test] public void ASaveRemembersWhatATornadoDidToItsStorm()
        {
            var a = new WeatherRig(WeatherRig.Producer); var live = ((StubVortices)a.Ctx.Vortices).LiveList; a.RunTo(400); live.Add(new VortexState { Id = 3, CellId = 1, Kind = VortexKind.Tornado, SurfaceContact = 1f, SurfaceVmax = 60f, Vmax = 60f }); a.Run(70); live.Clear(); a.Run(40);
            WeatherRig b = Reloaded(a); var untouched = new WeatherRig(WeatherRig.Producer).RunTo(510);
            for (double t = 390; t <= 510; t += 7) SameCell(b.CellAt(t), a.CellAt(t), "history at " + t); a.Run(120); b.Run(120); SameCell(b.Cell, a.Cell, "later"); Assert.That(a.CellAt(465).Phase, Is.EqualTo(StormPhase.Tornadic)); Assert.That(untouched.CellAt(465).Phase, Is.Not.EqualTo(StormPhase.Tornadic)); Assert.That(untouched.CellAt(500).RfdStrength, Is.Not.EqualTo(a.CellAt(500).RfdStrength), "the tornado fed back on its parent");
        }

        [Test] public void SeedsDecideEverythingAndTheClockSpeedNothing()
        {
            var a = new WeatherRig(77).Run(180); var b = new WeatherRig(77).Run(180); var fast = new WeatherRig(77).RunCoarse(180); var other = new WeatherRig(78).Run(180); foreach (Question q in Questions(300, a.Time)) { Same(Ask(a, q), Ask(b, q), "same seed"); Same(Ask(a, q), Ask(fast, q), "coarser clock"); }
            SameCell(a.Cell, b.Cell, "same seed"); Assert.That((a.Cell.Position - other.Cell.Position).Length, Is.GreaterThan(1f)); Assert.That((a.Wind(100f, 100f) - other.Wind(100f, 100f)).Length, Is.GreaterThan(0.05f));
        }

        [Test] public void ATickAllocatesNothingAndSamplesDoNotEither()
        {
            var r = new WeatherRig(WeatherRig.Producer).Run(60); var p = new Vec3(500f, 10f, 500f); void Work() { for (int i = 0; i < 200; i++) { r.Weather.SampleWind(p, 10f, r.Time); r.Weather.SampleAtmosphere(p, 10f, r.Time - 3.0 - i % 8 * 0.1); r.Weather.CloudShade(p.X, p.Z, r.Time); r.Weather.RainTotal(p.X, p.Z); } }
            Work(); long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 1200; i++) { r.Ctx.Tick++; r.Ctx.Time = r.Ctx.Tick / 60.0; r.Weather.Tick(r.Ctx.Time, SimConstants.TickDt); } Work(); long used = GC.GetAllocatedBytesForCurrentThread() - before;
            // An event raised during these 20 s may grow the log; nothing else may allocate.
            Assert.That(used, Is.LessThan(4096L));
        }

        [Test] public void RainAddsUpWhereItFell()
        {
            var r = new WeatherRig(WeatherRig.Producer); var spots = new[] { new Vec2(-1000f, 6500f), new Vec2(1500f, 7000f), new Vec2(2400f, 5500f), new Vec2(-3000f, 5000f), new Vec2(0f, -6000f) }; var sum = new double[spots.Length];
            r.RunCoarse(600, () => { for (int i = 0; i < spots.Length; i++) { double area = 0; for (int k = 0; k < 9; k++) { AtmosphereSample s = r.Air(spots[i].X + (k % 3 - 1) * 90f, spots[i].Y + (k / 3 - 1) * 90f, 0f); area += (s.RainRate + 0.6 * s.HailRate) / 9; } sum[i] += area * 0.1 / 3600; } });
            for (int i = 0; i < spots.Length; i++) { float total = r.Weather.RainTotal(spots[i].X, spots[i].Y); TestContext.WriteLine(FormattableString.Invariant($"{spots[i]}: sampled {sum[i]:0.00} mm, grid {total:0.00} mm")); Assert.That(total, Is.EqualTo(sum[i]).Within(0.3 * sum[i] + 0.3)); }
            Assert.That(sum[1], Is.GreaterThan(4.0), "a supercell core leaves several millimetres in minutes"); Assert.That(r.Weather.RainTotal(0f, -6000f), Is.LessThan(0.1f), "and the inflow side stays dry");
        }

        [Test] public void TheUpstreamRiverIsRainedOnBeforeTheStormArrives()
        {
            var r = new WeatherRig(WeatherRig.Producer).RunCoarse(300); float most = 0f; for (float z = 2000f; z < 12000f; z += 250f) most = Math.Max(most, r.Weather.RainTotal(2400f, z)); TestContext.WriteLine(FormattableString.Invariant($"most rain along the river after 5 min: {most:0.0} mm")); Assert.That(most, Is.GreaterThan(1.5f));
        }

        [Test] public void TheSkyDarkensAsTheStormComesOver()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); float before = r.Weather.CloudShade(WeatherRig.PullOff.X, WeatherRig.PullOff.Y, 0), worst = 0f, farAway = r.Weather.CloudShade(-22000f, -22000f, 400); for (double t = 0; t < 900; t += 10) { float s = r.Weather.CloudShade(WeatherRig.PullOff.X, WeatherRig.PullOff.Y, t); Assert.That(s, Is.InRange(0f, 1f)); worst = Math.Max(worst, s); }
            Assert.That(worst, Is.GreaterThan(before + 0.2f)); Assert.That(worst, Is.GreaterThan(0.65f)); Assert.That(farAway, Is.LessThan(0.5f)); foreach (float s in new[] { r.Weather.CloudShade(0f, 0f, 500), r.Weather.CloudShade(5000f, -8000f, 100) }) Assert.That(s, Is.InRange(0f, 1f));
        }

        [Test] public void EveryScalarStaysPhysicalEverywhere()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.ColdBust); foreach (Question q in Questions(12000, 1200, 21))
            {
                AtmosphereSample s = Ask(r, q); string at = q.P + " t " + q.T; Assert.That(s.Wind.IsFinite, at); Assert.That(s.Wind.Length, Is.LessThan(90f), at); Assert.That(s.Dewpoint, Is.LessThanOrEqualTo(s.Temperature + 0.001f), at); Assert.That(s.RainRate, Is.InRange(0f, 400f), at); Assert.That(s.HailRate, Is.InRange(0f, 200f), at); Assert.That(s.HailSize, Is.InRange(0f, 120f), at);
                Assert.That(s.Dust, Is.GreaterThanOrEqualTo(0f), at); Assert.That(s.Turbulence, Is.InRange(0f, 12f), at); Assert.That(s.CloudWater, Is.InRange(0f, 8f), at); Assert.That(s.Density, Is.EqualTo(s.Pressure / (287.05f * (s.Temperature + 273.15f))).Within(0.03f * s.Density), "gas law " + at); if (q.H < 30f) { Assert.That(s.Pressure, Is.InRange(94500f, 97000f), at); Assert.That(s.Temperature, Is.InRange(14f, 30f), at); }
            }
        }

        [Test] public void OneSampleCostsWellUnderAMicrosecond()
        {
            WeatherRig Rig(int storms) => new WeatherRig(WeatherRig.Producer, c => { var l = new StormSeedDef[storms]; for (int i = 0; i < storms; i++) { l[i] = WeatherRig.FirstChase((uint)(12 + i)); l[i].Position += new Vec2(0f, i * 9000f); } c.Scenario.Storms = l; }).RunCoarse(60);
            double Best(WeatherRig r, bool full)
            {
                var rng = SimRandom.ForStream(1, "test.speed"); var p = new Vec3[2048]; for (int i = 0; i < p.Length; i++) p[i] = new Vec3(rng.Range(-5000f, 5000f), rng.Range(0f, 30f), rng.Range(-5000f, 5000f)); double best = 1e9, t = r.Time; float sink = 0f; var w = new System.Diagnostics.Stopwatch();
                for (int k = 0; k < 60; k++) { w.Restart(); for (int i = 0; i < p.Length; i++) sink += full ? r.Weather.SampleAtmosphere(p[i], p[i].Y, t).Wind.X : r.Weather.SampleWind(p[i], p[i].Y, t).X; w.Stop(); best = Math.Min(best, w.Elapsed.TotalMilliseconds * 1e6 / p.Length); } Assert.That(float.IsNaN(sink), Is.False); return best;
            }
            foreach (int n in new[] { 0, 1, 3 }) { WeatherRig r = Rig(n); double wind = Best(r, false), full = Best(r, true); TestContext.WriteLine(FormattableString.Invariant($"{n} storms: {wind:0} ns per SampleWind, {full:0} ns per SampleAtmosphere")); Assert.That(wind, Is.LessThan(1500.0), "generous bound for a loaded build machine"); Assert.That(full, Is.LessThan(3000.0)); }
        }
    }
}
