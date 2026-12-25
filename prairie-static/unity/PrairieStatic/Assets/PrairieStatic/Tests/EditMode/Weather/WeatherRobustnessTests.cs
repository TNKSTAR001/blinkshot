using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public class WeatherRobustnessTests
    {
        static void AllFinite(AtmosphereSample s, string at) { Assert.That(s.Wind.IsFinite, at); foreach (float v in new[] { s.Pressure, s.PressureDeficit, s.Temperature, s.Dewpoint, s.Density, s.RainRate, s.HailRate, s.HailSize, s.Turbulence, s.Dust, s.DebrisLoad, s.CloudWater }) Assert.That(float.IsNaN(v) || float.IsInfinity(v), Is.False, at); }

        [Test] public void NoNeighboursNoDistrictAndNoStormsIsStillAWorldWithWeather()
        {
            var bare = new SimContext { Scenario = new ScenarioDef { Seed = 3 } }; var w = new WeatherSystem(); w.Init(bare); for (int i = 1; i <= 120; i++) w.Tick(i / 60.0, SimConstants.TickDt); AtmosphereSample s = w.SampleAtmosphere(new Vec3(10f, 2f, 10f), 2f, 2.0); AllFinite(s, "bare"); Assert.That(s.Wind.Length, Is.InRange(2f, 12f)); Assert.That(w.Cells.Count, Is.EqualTo(0)); Assert.That(w.CloudShade(0f, 0f, 1.0), Is.EqualTo(0f)); Assert.That(w.RainTotal(0f, 0f), Is.EqualTo(0f)); Assert.That(w.GetCells(1.0, new StormCellState[2]), Is.EqualTo(0)); Assert.That(w.GetCells(1.0, null), Is.EqualTo(0));
            var empty = new SimContext(); var e = new WeatherSystem(); e.Init(empty); e.Tick(1 / 60.0, SimConstants.TickDt); AllFinite(e.SampleAtmosphere(new Vec3(0f, 10f, 0f), 10f, 0.01), "nothing at all"); SaveNode n = SaveNode.NewObject(); e.Save(n); e.Load(SaveNode.Parse(n.ToJson())); AllFinite(e.SampleAtmosphere(new Vec3(0f, 10f, 0f), 10f, 0.01), "after loading");
        }

        [Test] public void StormsRunWithoutAnyoneToTell()
        {
            var alone = new SimContext { Scenario = new ScenarioDef { Seed = 12, Storms = new[] { WeatherRig.FirstChase(12), null } } }; var w = new WeatherSystem(); w.Init(alone); for (int i = 1; i <= 5000; i++) w.Tick(i / 10.0, 0.1f); Assert.That(w.Cells.Count, Is.EqualTo(1)); Assert.That(w.Cells[0].LowLevelVorticity, Is.GreaterThan(0.004f));
        }

        [Test] public void OddPlacesAndTimesGiveOrdinaryAnswers()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); double t = 440; StormCellState c = r.CellAt(t); Vec2 core = c.Position + c.CoreOffset, m = c.MesoCenter; var places = new List<Vec2> { c.Position, m, core, new Vec2(0f, 0f), new Vec2(30000f, -30000f), new Vec2(-30000f, 30000f), new Vec2(1e6f, 1e6f), new Vec2(-3e7f, 5f), m + new Vec2(1e-4f, 0f), c.Position + c.AnvilOffset };
            foreach (Vec2 p in places) foreach (float h in new[] { -50f, 0f, 0.001f, 10f, 60f, 300f, c.BaseHeight, 5000f, c.TopHeight, 18000f, 60000f }) foreach (double at in new[] { -100.0, 0.0, 1e-9, 0.25, t, r.Time, r.Time + 500 }) { AtmosphereSample s = r.Weather.SampleAtmosphere(new Vec3(p.X, h, p.Y), h, at); AllFinite(s, p + " h " + h + " t " + at); Assert.That(s.Wind.Length, Is.LessThan(110f)); Assert.That(s.Pressure, Is.GreaterThanOrEqualTo(1000f)); }
            AtmosphereSample early = r.AirAt(WeatherRig.PullOff, 10f, -5), start = r.AirAt(WeatherRig.PullOff, 10f, 0), late = r.AirAt(WeatherRig.PullOff, 10f, r.Time + 60), now = r.AirAt(WeatherRig.PullOff, 10f, r.Time); Assert.That(early.Wind, Is.EqualTo(start.Wind), "before the start is the start"); Assert.That(late.Wind, Is.EqualTo(now.Wind), "the future is not known yet");
        }

        [Test] public void GarbageCoordinatesDoNotCrash()
        {
            WeatherRig r = WeatherRig.History(WeatherRig.Producer); foreach (float v in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue }) { Assert.DoesNotThrow(() => { r.Weather.SampleAtmosphere(new Vec3(v, 10f, 0f), 10f, 100); r.Weather.SampleWind(new Vec3(0f, v, v), v, 100); r.Weather.SampleBackgroundWind(new Vec3(0f, 5f, 0f), 5f, v); r.Weather.CloudShade(v, 0f, 100); r.Weather.RainTotal(v, v); r.Weather.GetCells(v, new StormCellState[1]); }, "value " + v); }
            AllFinite(r.Air(10f, 10f), "and the next caller is unharmed");
        }

        [Test] public void NonsenseStormsAreTamed()
        {
            var bad = new[]
            {
                new StormSeedDef { Position = new Vec2(float.NaN, 0f), Motion = new Vec2(float.PositiveInfinity, 1f), Intensity = float.NaN, Age = -50f, Lifetime = 0f, UpdraftRadius = 0f, CyclePeak = 0f, Mode = (StormMode)99 },
                new StormSeedDef { Position = new Vec2(1000f, 1000f), Motion = Vec2.Zero, Intensity = 50f, Age = 1e9f, Lifetime = -1f, UpdraftRadius = 1e9f, CyclePeak = float.NaN },
                new StormSeedDef { Position = Vec2.Zero, Motion = new Vec2(500f, 0f), Intensity = 0f, Mode = StormMode.HighPrecipitation }
            };
            foreach (StormSeedDef d in bad) { var r = new WeatherRig(1, c => c.Scenario.Storms = new[] { d }).RunCoarse(400); foreach (StormCellState c in r.Weather.Cells) { Assert.That(c.MesoCenter.Length, Is.LessThan(60000f)); Assert.That(c.UpdraftRadius, Is.InRange(100f, 12000f)); } for (float x = -8000f; x <= 8000f; x += 1000f) { AllFinite(r.Air(x, 500f), "x " + x); Assert.That(r.Wind(x, 500f).Length, Is.LessThan(80f)); } }
        }

        [Test] public void ACrowdedSkyIsHandled()
        {
            var r = new WeatherRig(9, c => { var l = new List<StormSeedDef>(); for (int i = 0; i < 9; i++) { StormSeedDef d = WeatherRig.FirstChase((uint)i); d.Position = new Vec2(-12000f + i % 3 * 9000f, -12000f + i / 3 * 9000f); d.Mode = (StormMode)(i % 5); d.Intensity = 0.25f + 0.08f * i; d.Age = 600f; l.Add(d); } c.Scenario.Storms = l.ToArray(); }); Assert.That(r.Weather.Cells.Count, Is.EqualTo(9)); int most = 0; r.RunCoarse(900, () => most = Math.Max(most, r.Weather.Cells.Count)); Assert.That(most, Is.GreaterThanOrEqualTo(9));
            var two = new StormCellState[2]; Assert.That(r.Weather.GetCells(400, two), Is.EqualTo(2)); Assert.That(two[0].Id, Is.Not.EqualTo(two[1].Id)); var ids = new HashSet<int>(); foreach (StormCellState c in r.Weather.Cells) Assert.That(ids.Add(c.Id), "every storm has its own id"); for (int i = 0; i < 500; i++) AllFinite(r.Air(-14000f + i * 56f, 300f), "crowded");
            SaveNode n = SaveNode.NewObject(); r.Weather.Save(n); var b = new WeatherRig(9, c => c.Scenario = r.Ctx.Scenario); b.Weather.Load(SaveNode.Parse(n.ToJson())); Assert.That(b.Weather.Cells.Count, Is.EqualTo(r.Weather.Cells.Count)); for (int i = 0; i < b.Weather.Cells.Count; i++) Assert.That(b.Weather.Cells[i].Position, Is.EqualTo(r.Weather.Cells[i].Position));
        }

        [Test] public void ADamagedSaveDoesNotTakeTheGameDown()
        {
            foreach (string text in new[] { "{}", "{\"entry\":-5,\"time\":-1}", "{\"entry\":12,\"time\":1e30,\"cells\":[{\"id\":1}],\"contacts\":[1,2],\"rain\":{\"mm\":\"AAAA\"}}" }) { var r = new WeatherRig(4); Assert.DoesNotThrow(() => r.Weather.Load(SaveNode.Parse(text)), text); r.Run(5); AllFinite(r.Air(0f, 0f), text); }
        }

        [Test] public void TheGustFrontIsReportedOnceForEachPlaceAndSaysWhatItWas()
        {
            var places = new[] { new PlaceDef { Name = "Elevator pull-off", Position = new Vec3(62f, 0f, 24f) }, new PlaceDef { Name = "South farm", Position = new Vec3(300f, 0f, -1500f) }, new PlaceDef { Name = "Far south", Position = new Vec3(-300f, 0f, -14000f) } }; var r = new WeatherRig(WeatherRig.Producer, c => c.District.Places = places); r.RunCoarse(560); List<SimEvent> all = r.Events(SimEventType.GustFrontArrived);
            foreach (string name in new[] { "Elevator pull-off", "South farm" }) { List<SimEvent> here = all.FindAll(x => x.Note.EndsWith(name)); Assert.That(here.Count, Is.EqualTo(1), name); SimEvent e = here[0]; Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.StormCell, 1))); Assert.That(e.Cause, Is.EqualTo(CauseKind.Wind)); Assert.That(e.CauseId, Is.GreaterThan(0)); Assert.That(e.Note, Does.StartWith("rear-flank gust front")); Assert.That(e.Value0, Is.InRange(18f, 45f)); Vec2 at = e.Position.XZ; Assert.That(r.AirAt(at, 10f, e.Time - 40).Temperature - r.AirAt(at, 10f, e.Time + 40).Temperature, Is.GreaterThan(1f), "it does turn colder there then"); }
            Assert.That(all.Exists(x => x.Note.EndsWith("Far south")), Is.False);
        }
    }
}
