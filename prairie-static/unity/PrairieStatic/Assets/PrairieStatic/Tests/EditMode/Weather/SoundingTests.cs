using System;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public class SoundingTests
    {
        static EnvironmentDef Day(Action<EnvironmentDef> change = null) { var e = new EnvironmentDef { SurfaceTemperature = 28.5f, SurfaceDewpoint = 20.5f }; change?.Invoke(e); return e; }

        [Test] public void HeroDayHasTheForecastTheDesignAsksFor()
        {
            Sounding s = SoundingBuilder.Build(Day());
            TestContext.WriteLine(FormattableString.Invariant($"MLCAPE {s.MlCape:0} MLCIN {s.MlCin:0} SBCAPE {s.SbCape:0} SBCIN {s.SbCin:0} LCL {s.LclHeight:0} LFC {s.LfcHeight:0} EL {s.ElHeight:0} LI {s.LiftedIndex:0.0} SRH {s.Srh01:0}/{s.Srh03:0} shear {s.Shear01:0.0}/{s.Shear06:0.0} PW {s.PrecipitableWater:0} SCP {s.SupercellComposite:0.0} STP {s.TornadoComposite:0.0} RM {s.StormMotionRight}"));
            Assert.That(s.MlCape, Is.InRange(2800f, 3800f), "MLCAPE"); Assert.That(s.MlCin, Is.InRange(20f, 60f), "MLCIN"); Assert.That(s.SbCin, Is.InRange(20f, 60f), "SBCIN"); Assert.That(s.LclHeight, Is.InRange(900f, 1100f), "LCL");
            Assert.That(s.Srh01, Is.InRange(250f, 320f), "0-1 km helicity"); Assert.That(s.Srh03, Is.GreaterThan(s.Srh01)); Assert.That(s.Shear06, Is.InRange(27f, 31f), "0-6 km shear"); Assert.That(s.LiftedIndex, Is.InRange(-12f, -7f)); Assert.That(s.LapseRate75, Is.InRange(7f, 9f));
            Assert.That(s.PrecipitableWater, Is.InRange(28f, 48f)); Assert.That(s.SupercellComposite, Is.GreaterThan(8f)); Assert.That(s.TornadoComposite, Is.GreaterThan(3f));
            Assert.That(s.StormMotionRight.Length, Is.InRange(11f, 16f)); Assert.That(MathX.Bearing(s.StormMotionRight) * MathX.Rad2Deg, Is.EqualTo(75f).Within(10f), "right movers go the way the first chase's storm goes");
        }

        [Test] public void MoreLowLevelMoistureLowersTheCloudBaseAndAddsEnergy()
        {
            float cape = -1f, lcl = 1e9f, cin = 1e9f;
            for (float td = 12f; td <= 23.1f; td += 1f) { Sounding s = SoundingBuilder.Build(Day(e => e.SurfaceDewpoint = td)); Assert.That(s.SbCape, Is.GreaterThan(cape), "CAPE at Td " + td); Assert.That(s.LclHeight, Is.LessThan(lcl), "LCL at Td " + td); Assert.That(s.SbCin, Is.LessThanOrEqualTo(cin + 0.5f), "CIN at Td " + td); cape = s.SbCape; lcl = s.LclHeight; cin = s.SbCin; }
        }

        [Test] public void AStrongerLidHoldsMoreAndSteeperLapseRatesReleaseMore()
        {
            float cin = -1f; for (float cap = 10f; cap <= 18f; cap += 1f) { Sounding s = SoundingBuilder.Build(Day(e => e.CapTemperature = cap)); Assert.That(s.MlCin, Is.GreaterThan(cin), "cap " + cap); cin = s.MlCin; }
            float cape = -1f; for (float g = 6f; g <= 9f; g += 0.5f) { Sounding s = SoundingBuilder.Build(Day(e => e.LapseRate = g)); Assert.That(s.MlCape, Is.GreaterThan(cape), "lapse rate " + g); cape = s.MlCape; }
        }

        [Test] public void EveryLevelIsHydrostaticAndPhysical()
        {
            Sounding s = SoundingBuilder.Build(Day()); Assert.That(s.Levels.Length, Is.GreaterThan(30)); Assert.That(s.LclHeight, Is.LessThan(s.LfcHeight)); Assert.That(s.LfcHeight, Is.LessThan(s.ElHeight));
            Assert.That(s.Levels[0].Temperature, Is.EqualTo(28.5f).Within(0.05f)); Assert.That(s.Levels[0].Dewpoint, Is.EqualTo(20.5f).Within(0.05f)); Assert.That(s.Levels[0].Pressure, Is.EqualTo(96000f).Within(1f));
            for (int i = 1; i < s.Levels.Length; i++)
            {
                SoundingLevel a = s.Levels[i - 1], b = s.Levels[i]; Assert.That(b.Height, Is.GreaterThan(a.Height)); Assert.That(b.Dewpoint, Is.LessThanOrEqualTo(b.Temperature + 0.01f), "no supersaturation at " + b.Height);
                if (a.Height > 150f) Assert.That((a.Temperature - b.Temperature) / (b.Height - a.Height) * 1000f, Is.LessThan(10.2f), "above the sun-heated surface skin nothing is steeper than dry adiabatic at " + b.Height);
                // Hypsometric thickness from mean virtual temperature must equal the height difference.
                float Tv(SoundingLevel l) { float e = 611.2f * MathF.Exp(17.67f * l.Dewpoint / (l.Dewpoint + 243.5f)); return (l.Temperature + 273.15f) / (1f - 0.378f * e / l.Pressure); }
                float dz = 287.05f * 0.5f * (Tv(a) + Tv(b)) / 9.80665f * MathF.Log(a.Pressure / b.Pressure); Assert.That(dz, Is.EqualTo(b.Height - a.Height).Within(0.012f * (b.Height - a.Height) + 0.5f), "thickness below " + b.Height);
            }
        }

        [Test] public void WindProfileIsTheAuthoredOne()
        {
            float[] hodograph = { 10f, 160f, 8f, 1000f, 200f, 18f, 3000f, 230f, 22f, 6000f, 250f, 32f, 12000f, 255f, 45f }, mirrored = (float[])hodograph.Clone(); for (int i = 1; i < mirrored.Length; i += 3) mirrored[i] = 360f - mirrored[i];
            Sounding s = SoundingBuilder.Build(Day(e => e.Hodograph = hodograph)), m = SoundingBuilder.Build(Day(e => e.Hodograph = mirrored)); Assert.That(s.Srh01, Is.GreaterThan(100f)); Assert.That(m.Srh01, Is.LessThan(0f), "backing winds spin the other way");
            foreach (SoundingLevel l in s.Levels) if (Math.Abs(l.Height - 1000f) < 1f || Math.Abs(l.Height - 6000f) < 1f) { Vec2 w = l.Height < 2000f ? MathX.WindVector(200f, 18f) : MathX.WindVector(250f, 32f); Assert.That((l.Wind - w).Length, Is.LessThan(0.6f), "authored wind at " + l.Height); }
            Sounding calm = SoundingBuilder.Build(Day(e => e.Hodograph = new[] { 10f, 180f, 5f, 12000f, 180f, 5f })); Assert.That(calm.SupercellComposite, Is.EqualTo(0f)); Assert.That(calm.TornadoComposite, Is.EqualTo(0f)); Assert.That(calm.Shear06, Is.LessThan(0.1f));
        }

        [Test] public void CloudBaseAgreesWithTheSpreadRule()
        {
            // Independent check: a lifted surface parcel saturates about 125 m up per degree of dew point spread. The lowest 100 hPa taken together is a little drier, more so when the well-mixed layer is shallow.
            foreach (float spread in new[] { 3f, 5f, 8f, 12f, 16f }) { Sounding s = SoundingBuilder.Build(Day(e => { e.SurfaceTemperature = 30f; e.SurfaceDewpoint = 30f - spread; })); float rule = 125f * spread; Assert.That(s.LclHeight, Is.InRange(0.9f * rule, 1.1f * rule + MathF.Max(0f, 0.5f * (900f - rule))), "spread " + spread); }
        }

        [Test] public void NonsenseInputStillGivesAUsableSounding()
        {
            var bad = new[] { null, new EnvironmentDef { SurfaceTemperature = float.NaN, SurfaceDewpoint = 99f, SurfacePressure = 0f, CapHeight = -5f, CapTemperature = 200f, LapseRate = 50f, TropopauseHeight = 1f }, new EnvironmentDef { Hodograph = new[] { 0f, 0f } }, new EnvironmentDef { Hodograph = new[] { 500f, float.NaN, 10f, 100f, 90f, 1e9f, 100f, 90f, 5f } } };
            foreach (EnvironmentDef e in bad)
            {
                Sounding s = SoundingBuilder.Build(e); foreach (float v in new[] { s.SbCape, s.SbCin, s.MlCape, s.MlCin, s.LclHeight, s.LfcHeight, s.ElHeight, s.LiftedIndex, s.LapseRate75, s.PrecipitableWater, s.Srh01, s.Srh03, s.Shear01, s.Shear06, s.SupercellComposite, s.TornadoComposite, s.StormMotionRight.X, s.StormMotionLeft.Y }) Assert.That(float.IsNaN(v) || float.IsInfinity(v), Is.False);
                foreach (SoundingLevel l in s.Levels) Assert.That(float.IsNaN(l.Temperature + l.Dewpoint + l.Pressure + l.Wind.X + l.Wind.Y), Is.False);
            }
        }
    }
}
