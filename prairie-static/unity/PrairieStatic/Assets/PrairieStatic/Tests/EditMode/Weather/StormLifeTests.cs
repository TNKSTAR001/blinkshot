using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public class StormLifeTests
    {
        /// <summary>What a tornado needs from its parent before the vortex system will consider one: low-level rotation and a tight mesocyclone, held for 15 s.</summary>
        const float ReadyVorticity = 0.013f, ReadyVmax = 20f;

        struct Outcome { public double Ready, Occluded, SecondReady; public float Peak, SecondPeak; public bool Tightened, Collapsed; }
        static Outcome Follow(ulong seed, Action<SimContext> setup = null, double seconds = 1400)
        {
            var rig = new WeatherRig(seed, setup); var o = new Outcome { Ready = -1, Occluded = -1, SecondReady = -1 }; double held = 0; int cycle = 0;
            rig.RunSweep(seconds, () =>
            {
                if (rig.Weather.Cells.Count == 0) return; StormCellState c = rig.Cell; bool good = c.LowLevelVorticity > ReadyVorticity && c.MesoVmax > ReadyVmax; held = good ? held + 0.5 : 0;
                if (cycle == 0) { o.Peak = Math.Max(o.Peak, c.LowLevelVorticity); if (o.Ready < 0 && held > 15) o.Ready = rig.Time; if (c.Phase == StormPhase.Occluding) { o.Occluded = rig.Time; cycle = 1; } }
                else if (cycle == 1) { if (c.Phase != StormPhase.Occluding) { cycle = 2; held = 0; } }
                else { o.SecondPeak = Math.Max(o.SecondPeak, c.LowLevelVorticity); if (o.SecondReady < 0 && held > 15) o.SecondReady = rig.Time; }
            });
            o.Tightened = rig.Events(SimEventType.MesocycloneTightened).Count > 0; o.Collapsed = rig.Events(SimEventType.RotationCollapsed).Count > 0; return o;
        }

        [Test] public void StormsOftenButNotAlwaysBecomeAbleToProduceATornadoOnTime()
        {
            const int n = 40; var times = new List<double>(); int late = 0, never = 0, second = 0;
            for (ulong seed = 1; seed <= n; seed++) { Outcome o = Follow(seed); if (o.Ready < 0) never++; else if (o.Ready > 560) late++; else times.Add(o.Ready); if (o.SecondReady > 0) second++; }
            times.Sort(); double median = times[times.Count / 2]; TestContext.WriteLine(FormattableString.Invariant($"{n} seeds: ready by 9:20 {times.Count}, later {late}, never {never}, second cycle ready {second}; median ready {median:0} s, range {times[0]:0} to {times[times.Count - 1]:0} s"));
            Assert.That(times.Count, Is.InRange(n * 50 / 100, n * 85 / 100), "most storms get there, plenty do not"); Assert.That(never, Is.GreaterThanOrEqualTo(2), "some never do"); Assert.That(second, Is.GreaterThanOrEqualTo(n / 5), "longer runs can produce again");
            Assert.That(median, Is.InRange(330.0, 450.0), "with 30 to 90 s of spin-up the typical tornado is 6.5 to 8 minutes in"); Assert.That(times[times.Count - 1] - times[0], Is.GreaterThan(90.0), "timing varies with the seed");
        }

        [Test] public void CyclePeakMovesTheFirstPeakButDoesNotGuaranteeIt()
        {
            double[] medians = new double[3]; float[] peaks = { 300f, 480f, 700f };
            for (int k = 0; k < 3; k++) { var t = new List<double>(); for (ulong seed = 20; seed < 32; seed++) { Outcome o = Follow(seed, c => c.Scenario.Storms[0].CyclePeak = peaks[k], 900); if (o.Ready > 0) t.Add(o.Ready); } t.Sort(); medians[k] = t[t.Count / 2]; Assert.That(t.Count, Is.LessThan(12), "no scenario setting forces a tornado"); }
            Assert.That(medians[0], Is.LessThan(medians[1] - 60)); Assert.That(medians[1], Is.LessThan(medians[2] - 60));
        }

        [Test] public void ColdRearFlankAirKillsAPromisingStorm()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.ColdBust); List<SimEvent> tight = r.Events(SimEventType.MesocycloneTightened), collapse = r.Events(SimEventType.RotationCollapsed); Assert.That(tight, Is.Not.Empty); Assert.That(collapse, Is.Not.Empty);
            SimEvent c = collapse[0]; Assert.That(c.CauseId, Is.EqualTo(tight[0].Id), "the collapse points back at the rotation it ended"); Assert.That(c.Time, Is.GreaterThan(tight[0].Time + 20)); Assert.That(c.Note, Does.Contain("cold"));
            StormCellState before = r.CellAt(tight[0].Time + 10), after = r.CellAt(c.Time + 60); Assert.That(after.LowLevelVorticity, Is.LessThan(0.6f * before.LowLevelVorticity)); Assert.That(before.RfdCooling, Is.GreaterThan(3f));
            float warm = 0f; for (double t = 300; t < 560; t += 10) warm = Math.Max(warm, WeatherRig.History(WeatherRig.Producer).CellAt(t).RfdCooling); Assert.That(warm, Is.LessThan(before.RfdCooling), "the storm that made it had milder outflow");
        }

        [Test] public void AnOccludedStormGrowsANewCentreAndTriesAgain()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); double occluded = -1, renewed = -1; float firstPeak = 0f, low = 1f, second = 0f; Vec2 stormRelativeOld = default;
            for (double t = 0; t <= WeatherRig.FinishedLength; t += 1)
            {
                StormCellState c = r.CellAt(t); if (occluded < 0) { firstPeak = Math.Max(firstPeak, c.LowLevelVorticity); if (c.Phase == StormPhase.Occluding) occluded = t; continue; }
                if (renewed < 0) { low = Math.Min(low, c.LowLevelVorticity); if (c.Phase != StormPhase.Occluding) { renewed = t; stormRelativeOld = c.MesoOffset; } continue; }
                if (t < renewed + 150) low = Math.Min(low, c.LowLevelVorticity); else second = Math.Max(second, c.LowLevelVorticity);
            }
            Assert.That(occluded, Is.InRange(450.0, 800.0)); Assert.That(renewed, Is.GreaterThan(occluded + 60)); Assert.That(low, Is.LessThan(0.35f * firstPeak)); Assert.That(second, Is.GreaterThan(0.013f), "second peak"); Assert.That(second, Is.GreaterThan(2f * low));
            // The old centre is left behind to the left rear of the storm; the new one forms back under the right flank.
            StormCellState mature = r.CellAt(occluded - 60), fresh = r.CellAt(renewed + 160); Vec2 ahead = mature.Motion.Normalized, right = new Vec2(ahead.Y, -ahead.X);
            Assert.That(Vec2.Dot(stormRelativeOld - mature.MesoOffset, ahead), Is.LessThan(-500f), "drifted rearward"); Assert.That(Vec2.Dot(stormRelativeOld - mature.MesoOffset, right), Is.LessThan(-300f), "and to the left"); Assert.That((fresh.MesoOffset - mature.MesoOffset).Length, Is.LessThan(600f), "new centre is back on the inflow side");
        }

        [Test] public void PhasesAreNamesForWhatTheStormIsDoing()
        {
            var seen = new HashSet<StormPhase>();
            foreach (ulong seed in new[] { WeatherRig.Producer, WeatherRig.ColdBust, WeatherRig.WeakBust, 3UL, 7UL }) for (double t = 0; t <= WeatherRig.FinishedLength; t += 2)
            {
                StormCellState c = WeatherRig.History(seed).CellAt(t); seen.Add(c.Phase); string at = "seed " + seed + " t " + t;
                switch (c.Phase)
                {
                    case StormPhase.WallCloud: Assert.That(c.WallCloudOpacity, Is.GreaterThan(0.38f), at); Assert.That(c.LowLevelVorticity, Is.GreaterThan(0.004f), at); break;
                    case StormPhase.Mesocyclone: Assert.That(c.MesoVmax, Is.GreaterThan(13f), at); break;
                    case StormPhase.Tornadic: Assert.Fail("no tornado exists here: " + at); break;
                }
            }
            foreach (StormPhase p in new[] { StormPhase.Organizing, StormPhase.Mesocyclone, StormPhase.WallCloud, StormPhase.Occluding }) Assert.That(seen.Contains(p), p + " happens");
        }

        [Test] public void ATornadoOnTheGroundMakesTheStormTornadicAndSaysWhich()
        {
            var r = new WeatherRig(WeatherRig.Producer); var live = ((StubVortices)r.Ctx.Vortices).LiveList; r.RunTo(420); Assert.That(r.Cell.Phase, Is.EqualTo(StormPhase.WallCloud));
            int touchdown = r.Ctx.Events.Add(new SimEvent { Type = SimEventType.TornadoTouchdown, Subject = new EntityRef(EntityKind.Vortex, 7), Source = new EntityRef(EntityKind.StormCell, 1) });
            live.Add(new VortexState { Id = 7, CellId = 1, Kind = VortexKind.Tornado, SurfaceContact = 1f, SurfaceVmax = 55f, Vmax = 60f }); live.Add(new VortexState { Id = 8, CellId = 99, Kind = VortexKind.Tornado, SurfaceContact = 1f, SurfaceVmax = 90f, Vmax = 90f }); r.Run(2); Assert.That(r.Cell.Phase, Is.EqualTo(StormPhase.Tornadic));
            List<SimEvent> phases = r.Events(SimEventType.StormPhaseChanged); SimEvent e = phases[phases.Count - 1]; Assert.That((StormPhase)(int)e.Value0, Is.EqualTo(StormPhase.Tornadic)); Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.Vortex, 7))); Assert.That(e.CauseId, Is.EqualTo(touchdown));
            live.Clear(); r.Run(15); Assert.That(r.Cell.Phase, Is.Not.EqualTo(StormPhase.Tornadic)); r.RunTo(1000); Assert.That(r.Events(SimEventType.RotationCollapsed), Is.Empty, "rotation that produced did not fail");
        }

        [Test] public void EventsFormAChainFromTheFirstChangeToTheLast()
        {
            var types = new HashSet<SimEventType>(); foreach (ulong seed in new[] { WeatherRig.Producer, WeatherRig.ColdBust, 7UL })
            {
                WeatherRig r = WeatherRig.History(seed); var chain = new List<SimEvent>();
                for (int i = 0; i < r.Ctx.Events.Count; i++) { SimEvent e = r.Ctx.Events[i]; types.Add(e.Type); Assert.That(e.Subject, Is.EqualTo(new EntityRef(EntityKind.StormCell, 1))); Assert.That(e.Source.Kind, Is.EqualTo(EntityKind.StormCell)); Assert.That(e.CauseId, Is.LessThan(e.Id)); Assert.That(e.Note, Is.Not.Empty); StormCellState c = r.CellAt(e.Time); if (e.Type != SimEventType.GustFrontArrived) Assert.That((e.Position.XZ - c.Position).Length, Is.LessThan(16000f), "happens at the storm"); }
                SimEvent wall = r.Events(SimEventType.WallCloudFormed)[0]; r.Ctx.Events.GetChain(wall.Id, chain); Assert.That(chain.Count, Is.GreaterThanOrEqualTo(2)); Assert.That(chain[0].Type, Is.EqualTo(SimEventType.StormPhaseChanged));
            }
            foreach (SimEventType t in new[] { SimEventType.StormPhaseChanged, SimEventType.MesocycloneTightened, SimEventType.WallCloudFormed, SimEventType.DownburstStarted, SimEventType.RotationCollapsed, SimEventType.GustFrontArrived }) if (t != SimEventType.GustFrontArrived || WeatherRig.History(WeatherRig.Producer).Ctx.Player != null) Assert.That(types.Contains(t), t + " is reported");
        }

        [Test] public void DryAndWetStormsLookAndBehaveDifferently()
        {
            WeatherRig Of(StormMode m, ulong seed) => new WeatherRig(seed, c => c.Scenario.Storms[0].Mode = m).RunSweep(450); float[] rain = new float[3], wrap = new float[3], cold = new float[3], shade = new float[3], slot = new float[3];
            for (ulong seed = 1; seed <= 8; seed++) for (int m = 0; m < 3; m++) { WeatherRig r = Of((StormMode)m, seed); StormCellState c = r.Cell; rain[m] += c.PeakRain; wrap[m] += c.HookWrap; cold[m] += c.RfdCooling; slot[m] += c.ClearSlotStrength; Vec2 rear = c.MesoCenter - c.Motion.Normalized * 1500f; shade[m] += r.Air(rear.X, rear.Y).RainRate; }
            Assert.That(rain[0], Is.LessThan(0.6f * rain[1])); Assert.That(rain[2], Is.GreaterThan(1.15f * rain[1])); Assert.That(cold[0], Is.LessThan(cold[1])); Assert.That(cold[2], Is.GreaterThan(cold[1])); Assert.That(wrap[2], Is.GreaterThan(wrap[1])); Assert.That(slot[2], Is.LessThan(slot[1]), "a wet storm hides its clear slot"); Assert.That(shade[2], Is.GreaterThan(shade[0]), "and rains into the back of the mesocyclone");
        }

        [Test] public void OrdinaryStormsDoNotSpinUp()
        {
            foreach (StormMode m in new[] { StormMode.Multicell, StormMode.SquallLine }) for (ulong seed = 1; seed <= 6; seed++) { Outcome o = Follow(seed, c => c.Scenario.Storms[0].Mode = m, 900); Assert.That(o.Peak, Is.LessThan(0.008f), m + " seed " + seed); Assert.That(o.Tightened, Is.False); }
            for (ulong seed = 1; seed <= 12; seed++) Assert.That(Follow(seed, c => c.Scenario.Options.TornadoProfile = "none", 900).Ready, Is.LessThan(0), "profile none, seed " + seed);
        }

        [Test] public void AStormWithoutFuelDies()
        {
            foreach (Action<EnvironmentDef> poor in new Action<EnvironmentDef>[] { e => { e.SurfaceDewpoint = 9f; }, e => e.CapTemperature = 21f })
            {
                var r = new WeatherRig(3, c => poor(c.Scenario.Environment)); float start = r.Cell.Intensity; r.RunSweep(900); Assert.That(r.Cell.Intensity, Is.LessThan(0.45f * start)); Assert.That(r.Cell.Phase, Is.EqualTo(StormPhase.Weakening)); Assert.That(r.Events(SimEventType.MesocycloneTightened), Is.Empty);
                r.RunSweep(1800); Assert.That(r.Weather.Cells.Count, Is.EqualTo(0), "gone in the end"); SimEvent last = r.Events(SimEventType.StormPhaseChanged)[r.Events(SimEventType.StormPhaseChanged).Count - 1]; Assert.That((StormPhase)(int)last.Value0, Is.EqualTo(StormPhase.Dissipated));
            }
        }

        [Test] public void StormsThatMeetMergeAndTheWeakerOneFades()
        {
            var r = new WeatherRig(5, c => { StormSeedDef a = WeatherRig.FirstChase(5), b = WeatherRig.FirstChase(6); b.Position = a.Position + new Vec2(4500f, 5000f); b.Motion = MathX.FromBearing(120f * MathX.Deg2Rad) * 11f; b.Intensity = 0.4f; b.Mode = StormMode.Multicell; c.Scenario.Storms = new[] { a, b }; });
            Assert.That(r.Weather.Cells.Count, Is.EqualTo(2)); int merged = -1; r.RunSweep(1000, () => { if (merged < 0 && r.Weather.Cells.Count > 1 && r.Weather.Cells[1].Phase == StormPhase.Weakening) merged = r.Ctx.Tick; }); Assert.That(merged, Is.GreaterThan(0), "they met"); Assert.That(r.Weather.Cells.Count, Is.EqualTo(1)); Assert.That(r.Cell.Id, Is.EqualTo(1));
            SimEvent e = r.Events(SimEventType.StormPhaseChanged).Find(x => x.Subject.Id == 2 && (StormPhase)(int)x.Value0 == StormPhase.Weakening); Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.StormCell, 1)), "the survivor is named as the reason");
            var buffer = new StormCellState[4]; Assert.That(r.Weather.GetCells(60, buffer), Is.EqualTo(2), "history still has both");
        }

        [Test] public void AYoungStormInStrongShearSplits()
        {
            var r = new WeatherRig(4, c => { c.Scenario.Storms[0].Intensity = 0.2f; c.Scenario.Storms[0].Age = 300f; }); Assert.That(r.Cell.Phase, Is.EqualTo(StormPhase.Towering)); r.RunSweep(1100); Assert.That(r.Weather.Cells.Count, Is.EqualTo(2)); StormCellState right = r.Weather.Cells[0], left = r.Weather.Cells[1];
            Vec2 apart = left.Position - right.Position; Assert.That(apart.Length, Is.GreaterThan(2500f)); Assert.That(Vec2.Cross(right.Motion, apart), Is.GreaterThan(0f), "the twin leaves to the left"); Assert.That(left.LowLevelVorticity, Is.LessThan(right.LowLevelVorticity));
        }

        [Test] public void TheCloudIsBuiltLikeASupercell()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); Sounding s = r.Weather.Sounding; Vec2 aloft = default; foreach (SoundingLevel l in s.Levels) if (Math.Abs(l.Height - 11000f) < 600f) aloft = l.Wind;
            float Off(float a, float b) => Math.Abs(MathX.DeltaAngle(a, b)) * MathX.Rad2Deg; float slotFirst = -1f, slotLast = 0f, wrapFirst = -1f, wrapLast = 0f;
            for (double t = 0; t < 600; t += 5)
            {
                StormCellState c = r.CellAt(t); float motion = MathX.Bearing(c.Motion); Assert.That(c.BaseHeight, Is.EqualTo(s.LclHeight).Within(120f)); Assert.That(c.TopHeight, Is.InRange(0.8f * s.ElHeight, 1.05f * s.ElHeight));
                Assert.That(Off(MathX.Bearing(c.AnvilOffset), MathX.Bearing(aloft - c.Motion)), Is.LessThan(20f), "anvil streams downwind aloft"); Assert.That(c.AnvilRadius, Is.GreaterThan(2f * c.UpdraftRadius)); Assert.That((c.WallCloudOffset - c.MesoOffset).Length, Is.LessThan(1f)); Assert.That(c.WallCloudRadius, Is.LessThan(c.UpdraftRadius));
                Assert.That(MathX.DeltaAngle(motion, c.FlankBearing) * MathX.Rad2Deg, Is.InRange(120f, 175f), "flanking line to the right rear"); Assert.That(MathX.DeltaAngle(motion, MathX.Bearing(c.MesoOffset)) * MathX.Rad2Deg, Is.InRange(60f, 175f), "low-level centre on the right flank");
                Assert.That(Off(c.TailCloudBearing, MathX.Bearing(c.CoreOffset - c.MesoOffset)), Is.LessThan(40f), "tail cloud reaches toward the rain"); Assert.That(Off(MathX.Bearing(c.CoreOffset), motion), Is.LessThan(45f), "forward flank is ahead"); Assert.That(MathX.DeltaAngle(motion, MathX.Bearing(c.CoreOffset)), Is.LessThan(0f), "and to the left of the track");
                Assert.That(MathX.DeltaAngle(motion, c.InflowBearing) * MathX.Rad2Deg, Is.InRange(20f, 110f), "moist air arrives from the right front"); if (slotFirst < 0f) { slotFirst = Off(c.ClearSlotBearing, motion); wrapFirst = c.HookWrap; } slotLast = Off(c.ClearSlotBearing, motion); wrapLast = c.HookWrap;
            }
            Assert.That(slotLast, Is.LessThan(slotFirst - 40f), "clear slot wraps forward with the rear-flank air"); Assert.That(wrapLast, Is.GreaterThan(wrapFirst + 0.8f), "so does the hook");
        }

        [Test] public void EveryStormFieldIsFiniteInRangeAndMovesSmoothly()
        {
            FieldInfo[] fields = typeof(StormCellState).GetFields(BindingFlags.Public | BindingFlags.Instance);
            foreach (ulong seed in new[] { WeatherRig.Producer, WeatherRig.ColdBust })
            {
                var top = new Dictionary<string, float>(); var step = new Dictionary<string, float>(); object last = null; var r = new WeatherRig(seed);
                r.Run(1000, () =>
                {
                    if (r.Ctx.Tick % 2 != 0) return; object now = r.Cell;
                    foreach (FieldInfo f in fields)
                    {
                        Vec2 a, b = default; bool angle = f.Name.EndsWith("Bearing"); if (f.FieldType == typeof(float)) { a = new Vec2((float)f.GetValue(now), 0f); if (last != null) b = new Vec2((float)f.GetValue(last), 0f); } else if (f.FieldType == typeof(Vec2)) { a = (Vec2)f.GetValue(now); if (last != null) b = (Vec2)f.GetValue(last); } else continue;
                        if (float.IsNaN(a.X + a.Y) || float.IsInfinity(a.X + a.Y)) Assert.Fail(f.Name + " at " + r.Time); if (f.Name.EndsWith("Opacity") || f.Name.EndsWith("Strength") || f.Name == "Intensity") { if (a.X < 0f || a.X > 1.0001f) Assert.Fail(f.Name + " " + a.X); }
                        top.TryGetValue(f.Name, out float m); top[f.Name] = Math.Max(m, angle ? MathX.TwoPi : a.Length); if (last != null) { step.TryGetValue(f.Name, out float d); step[f.Name] = Math.Max(d, angle ? Math.Abs(MathX.DeltaAngle(a.X, b.X)) : (a - b).Length); }
                    }
                    last = now;
                });
                // Per 1/30 s: positions no faster than 45 m/s, anything else at most 3 % of its own largest value.
                foreach (FieldInfo f in fields) if (step.TryGetValue(f.Name, out float d)) { float limit = f.Name == "Position" || f.Name == "MesoOffset" || f.Name == "WallCloudOffset" ? 45f / 30f : 0.03f * top[f.Name]; Assert.That(d, Is.LessThanOrEqualTo(limit), f.Name + " jumps, seed " + seed); Assert.That(top[f.Name], Is.GreaterThan(0f), f.Name + " is never filled in"); }
            }
        }

        [Test] public void StormCrossesTheDistrictWhereTheDesignExpects()
        {
            var z = new List<float>(); for (ulong seed = 1; seed <= 24; seed++) { var r = new WeatherRig(seed); float at = float.NaN; r.RunSweep(620, () => { if (float.IsNaN(at) && r.Cell.MesoCenter.X >= 0f) at = r.Cell.MesoCenter.Y; }); Assert.That(at, Is.InRange(0f, 1900f), "seed " + seed); z.Add(at); }
            z.Sort(); Assert.That(z[z.Count / 2], Is.EqualTo(900f).Within(200f), "typical track crosses Section 31 near z = 900"); Assert.That(z[z.Count - 3] - z[2], Is.GreaterThan(250f), "tracks differ from seed to seed");
        }
    }
}
