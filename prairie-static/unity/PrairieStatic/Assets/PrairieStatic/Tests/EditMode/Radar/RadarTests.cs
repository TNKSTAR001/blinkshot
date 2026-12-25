using System;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public sealed class RadarTests
    {
        static readonly EntityRef Site = new EntityRef(EntityKind.RadarSite, 1);
        static SimContext World(ulong seed = 7, params RadarSiteDef[] sites) { var ctx = TestWorld.Create(seed); ctx.District.Radars = sites.Length > 0 ? sites : new[] { ScriptedStorm.Kvsp() }; return ctx; }
        static RadarSystem Start(SimContext ctx) { var r = new RadarSystem(); r.Init(ctx); ctx.Radar = r; return r; }
        static StubWeather Air(SimContext ctx) => (StubWeather)ctx.Weather;
        static bool Rotational(RadarMarker m) => m.Kind == RadarMarkerKind.Rotation || m.Kind == RadarMarkerKind.TornadicRotation;
        /// <summary>Mean echo of the gates within a distance of a point, no-signal gates counted as -10 dBZ.</summary>
        static float Echo(RadarSystem radar, RadarScan s, Vec2 at, float radius)
        {
            var site = radar.Sites[0]; float sum = 0; int n = 0;
            for (int r = 0; r < s.Rays; r++) for (int g = 0; g < s.Gates; g++) if (Vec2.Distance(RadarGeometry.GatePosition(site, s, r, g), at) < radius) { float z = s.Reflectivity[r * s.Gates + g]; sum += float.IsNaN(z) ? -10f : z; n++; }
            Assert.That(n, Is.GreaterThan(0), "no gates near the point"); return sum / n;
        }
        static float MeanValid(float[] a, Func<int, bool> pick = null) { double sum = 0; int n = 0; for (int i = 0; i < a.Length; i++) if (!float.IsNaN(a[i]) && (pick == null || pick(i))) { sum += a[i]; n++; } return n == 0 ? float.NaN : (float)(sum / n); }

        /// <summary>Two and a half minutes of the scripted storm, shared by the tests that need a long record.</summary>
        static SimContext _long; static readonly ScriptedStorm LongStorm = new ScriptedStorm();
        static SimContext Long()
        {
            if (_long != null) return _long; var ctx = World(); LongStorm.Drive(Air(ctx)); Air(ctx).Sounding = new Sounding { StormMotionRight = new Vec2(8, 8) }; var radar = Start(ctx); TestWorld.Run(ctx, 150, radar); return _long = ctx;
        }

        static RadarScan Next(SimContext ctx, RadarSystem radar, int site = 1) { int n = radar.Scans(site).Count; for (int i = 0; i < 40 && radar.Scans(site).Count == n; i++) TestWorld.Run(ctx, 1, radar); Assert.That(radar.Scans(site).Count, Is.GreaterThan(n), "no sweep within 40 s"); return radar.Scans(site)[radar.Scans(site).Count - 1]; }

        // ---------------------------------------------------------------- geometry and timing

        [Test] public void BeamClimbsWithRangeAndEarthCurvature()
        {
            var ctx = World(); var radar = Start(ctx);
            // slant range x sin(tilt) plus the drop of a 4/3 earth, plus the 20 m tower
            Assert.That(radar.BeamHeight(1, 0.5f, 17000f), Is.EqualTo(20f + 148f + 17f).Within(3f)); Assert.That(radar.BeamHeight(1, 0.5f, 60000f), Is.EqualTo(20f + 524f + 212f).Within(8f)); Assert.That(radar.BeamHeight(1, 0.5f, 100000f), Is.EqualTo(20f + 873f + 589f).Within(15f));
            Assert.That(radar.BeamHeight(1, 4f, 17000f), Is.GreaterThan(1100f)); Assert.That(radar.BeamHeight(99, 0.5f, 17000f), Is.Zero);
        }

        [Test] public void ASweepIsNotVisibleUntilTheDishHasFinishedIt()
        {
            var ctx = World(); Air(ctx).RainRate = 10f; var radar = new RadarSystem { PrimeFirstSweep = false }; radar.Init(ctx); double seen = 0;
            TestWorld.Run(ctx, 35, () => { foreach (var s in radar.Scans(1)) Assert.That(s.EndTime, Is.LessThanOrEqualTo(ctx.Time)); if (seen == 0 && radar.Scans(1).Count > 0) seen = ctx.Time; }, radar);
            Assert.That(seen, Is.InRange(14.0, 18.0)); Assert.That(radar.Scans(1).Count, Is.EqualTo(2)); Assert.That(radar.Scans(1)[1].StartTime, Is.EqualTo(radar.Scans(1)[0].EndTime));
        }

        [Test] public void APictureIsAvailableSoonAfterTheChaseStarts()
        {
            var ctx = World(); new ScriptedStorm().Drive(Air(ctx)); var radar = Start(ctx); double seen = 0; TestWorld.Run(ctx, 8, () => { if (seen == 0 && radar.Latest(1, 0.5f) != null) seen = ctx.Time; }, radar); Assert.That(seen, Is.InRange(0.5, 7.0));
        }

        [Test] public void EachRayShowsTheMomentTheDishPassed()
        {
            // rain begins everywhere at once half way through a sweep: the first half of the circle must still be dry
            var ctx = World(); var air = Air(ctx); air.SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(0, 0, 10), RainRate = t > 7 ? 30f : 0f, Pressure = 96000f }; var radar = new RadarSystem { PrimeFirstSweep = false }; radar.Init(ctx); TestWorld.Run(ctx, 18, radar);
            var s = radar.Latest(1, 0.5f); int half = s.Rays / 2; float early = MeanValid(s.Reflectivity, i => i / s.Gates < half - 40), late = MeanValid(s.Reflectivity, i => i / s.Gates > half + 40);
            Assert.That(early, Is.LessThan(15f)); Assert.That(late, Is.GreaterThan(38f)); Assert.That(s.RayTime(half), Is.EqualTo(7.0).Within(0.05));
        }

        // ---------------------------------------------------------------- products

        [Test] public void ReflectivityFollowsRainRate()
        {
            foreach (var (rain, dbz) in new[] { (5f, 34.6f), (20f, 43f), (100f, 52.8f) })
            {
                var ctx = World(); Air(ctx).RainRate = rain; Air(ctx).Wind = new Vec3(5, 0, 5); var radar = Start(ctx); TestWorld.Run(ctx, 6, radar); var s = radar.Latest(1, 0.5f);
                Assert.That(MeanValid(s.Reflectivity), Is.EqualTo(dbz).Within(1.2f), $"{rain} mm/h"); Assert.That(MeanValid(s.Correlation), Is.InRange(0.965f, 1f));
            }
        }

        [Test] public void ASupercellShowsAHookAndADryInflowNotch()
        {
            var ctx = World(); var storm = new ScriptedStorm { DebrisLoad = 0 }.Drive(Air(ctx)); var radar = Start(ctx); TestWorld.Run(ctx, 20, radar); var s = radar.Scans(1)[1]; Vec2 m = storm.Meso(8);
            float core = Echo(radar, s, m + new Vec2(6500, 6500), 900), hook = Echo(radar, s, m + new Vec2(-1500, -1300), 500), notch = Echo(radar, s, m + new Vec2(1900, 1000), 500), clear = Echo(radar, s, m + new Vec2(4000, -9000), 900);
            Assert.That(core, Is.GreaterThan(45f)); Assert.That(hook, Is.GreaterThan(38f)); Assert.That(notch, Is.LessThan(hook - 15f)); Assert.That(clear, Is.LessThan(15f));
        }

        [Test] public void VelocityIsMeasuredAlongTheBeamOnly()
        {
            var ctx = World(); Air(ctx).RainRate = 15f; Air(ctx).Wind = new Vec3(0, 0, 20); var radar = Start(ctx); TestWorld.Run(ctx, 6, radar); var s = radar.Latest(1, 0.5f); float At(int deg) { int r = deg * s.Rays / 360; return MeanValid(s.Velocity, i => i / s.Gates == r); }
            Assert.That(At(0), Is.EqualTo(20f).Within(1f), "southerly wind blows away from the radar to its north"); Assert.That(At(180), Is.EqualTo(-20f).Within(1f)); Assert.That(At(90), Is.EqualTo(0f).Within(1f)); Assert.That(At(60), Is.EqualTo(10f).Within(1f));
        }

        [Test] public void SpeedsBeyondTheNyquistLimitFold()
        {
            var ctx = World(); Air(ctx).RainRate = 15f; Air(ctx).Wind = new Vec3(0, 0, 38); var radar = Start(ctx); TestWorld.Run(ctx, 6, radar); var s = radar.Latest(1, 0.5f); float north = MeanValid(s.Velocity, i => i / s.Gates == 0);
            Assert.That(north, Is.EqualTo(38f - 56f).Within(1.5f)); Assert.That(s.Velocity.Where(v => !float.IsNaN(v)).Max(MathF.Abs), Is.LessThanOrEqualTo(28f));
        }

        [Test] public void WeakEchoIsLostWithRange()
        {
            var ctx = World(7, ScriptedStorm.Kvsp(360, 250f, 120000f)); Air(ctx).RainRate = 0.05f; Air(ctx).Wind = new Vec3(8, 0, 8); // about 6.6 dBZ
            var radar = Start(ctx); var s = Next(ctx, radar); float Share(float from, float to) { int n = 0, hit = 0; for (int r = 0; r < s.Rays; r++) for (int g = 0; g < s.Gates; g++) { float d = RadarGeometry.GateRange(s, g); if (d < from || d > to) continue; n++; if (!float.IsNaN(s.Reflectivity[r * s.Gates + g])) hit++; } return hit / (float)n; }
            Assert.That(Share(20000, 40000), Is.GreaterThan(0.95f)); float edge = Share(66000, 76000); Assert.That(edge, Is.InRange(0.1f, 0.95f), "ragged, not a clean edge"); Assert.That(Share(105000, 118000), Is.LessThan(0.08f));
        }

        [Test] public void ShallowRainIsOvershotFarAway()
        {
            var ctx = World(7, ScriptedStorm.Kvsp(360, 250f, 120000f)); Air(ctx).SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(5, 0, 5), RainRate = h < 500f ? 20f : 0f, Pressure = 96000f }; var radar = Start(ctx); var s = Next(ctx, radar);
            float Mean(float km) => MeanValid(s.Reflectivity, i => MathF.Abs(RadarGeometry.GateRange(s, i % s.Gates) - km * 1000f) < 2000f); Assert.That(Mean(20), Is.GreaterThan(41f)); Assert.That(Mean(45), Is.InRange(33f, 43f), "half the beam is above the rain"); int seen = 0; for (int i = 0; i < s.Reflectivity.Length; i++) if (RadarGeometry.GateRange(s, i % s.Gates) > 95000f && s.Reflectivity[i] > 20f) seen++; Assert.That(seen, Is.Zero);
        }

        [Test] public void AHillHidesWhatIsBehindItFromTheLowestTilt()
        {
            var site = ScriptedStorm.Kvsp(); site.Position = Vec3.Zero; site.Tilts = new[] { 0.5f, 4f }; var ctx = World(7, site); ((FlatTerrain)ctx.Terrain).HeightFunc = (x, z) => 260f * MathF.Exp(-MathX.Sq((z - 9000f) / 900f)) * (z > 0 ? 1f : 0f); Air(ctx).RainRate = 20f; Air(ctx).Wind = new Vec3(3, 0, 3); var radar = Start(ctx); TestWorld.Run(ctx, 20, radar);
            float Behind(RadarScan s) => Echo(radar, s, new Vec2(0, 16000), 800); Assert.That(Behind(radar.Latest(1, 0.5f)), Is.LessThan(20f)); Assert.That(Behind(radar.Latest(1, 4f)), Is.GreaterThan(38f)); Assert.That(Echo(radar, radar.Latest(1, 0.5f), new Vec2(0, -16000), 800), Is.GreaterThan(38f));
        }

        [Test] public void TheValuePickerReadsTheGateUnderTheFinger()
        {
            var ctx = World(); Air(ctx).RainRate = 20f; Air(ctx).Wind = new Vec3(0, 0, 20); var radar = Start(ctx); TestWorld.Run(ctx, 10, radar); var s = radar.Latest(1, 0.5f); var site = radar.Sites[0]; Vec2 north = site.Position.XZ + new Vec2(0, 30000);
            var z = RadarProducts.Read(site, s, RadarProduct.Reflectivity, north, Vec2.Zero, ctx.Time); Assert.That(z.Valid); Assert.That(z.Value, Is.EqualTo(43f).Within(8f)); Assert.That(z.Range, Is.EqualTo(30000f).Within(1f)); Assert.That(z.BeamHeight, Is.EqualTo(radar.BeamHeight(1, 0.5f, 30000f)).Within(5f)); Assert.That(z.Age, Is.InRange(0f, 30f));
            // storm-relative velocity takes the storm's motion out
            Assert.That(RadarProducts.Read(site, s, RadarProduct.StormRelativeVelocity, north, new Vec2(0, 14), ctx.Time).Value, Is.EqualTo(6f).Within(3f)); Assert.That(RadarProducts.Read(site, s, RadarProduct.Reflectivity, north + new Vec2(0, 90000), Vec2.Zero, ctx.Time).Valid, Is.False);
        }

        [Test] public void RainTotalsBuildUpFromTheLowestTilt()
        {
            var ctx = World(); Air(ctx).RainRate = 40f; Air(ctx).Wind = new Vec3(5, 0, 5); var radar = Start(ctx); TestWorld.Run(ctx, 180, radar); float mm = 0; for (int i = 0; i < 24; i++) mm += radar.RainEstimate(1, radar.Sites[0].Position.XZ + MathX.FromBearing(i * 15 * MathX.Deg2Rad) * 25000f) / 24f;
            Assert.That(mm, Is.EqualTo(40f * 180f / 3600f).Within(0.3f)); Assert.That(radar.RainEstimate(1, new Vec2(500000, 0)), Is.NaN);
        }

        // ---------------------------------------------------------------- what the workstation marks

        [Test] public void AStrongTornadoNearTheRadarShowsACouplet()
        {
            var ctx = World(); var storm = new ScriptedStorm().Drive(Air(ctx)); var radar = Start(ctx); TestWorld.Run(ctx, 62, radar); int found = 0, sweeps = 0;
            foreach (var s in radar.Scans(1).Skip(1)) { sweeps++; foreach (var m in s.Markers) if (m.Kind == RadarMarkerKind.TornadicRotation && Vec2.Distance(m.Position, storm.Tornado(m.Time)) < 900f) { found++; Assert.That(m.Strength, Is.InRange(17f, 60f)); Assert.That(m.Confidence, Is.InRange(0.3f, 0.95f)); break; } }
            Assert.That(sweeps, Is.GreaterThanOrEqualTo(3)); Assert.That(found, Is.EqualTo(sweeps)); var last = radar.Latest(1, 0.5f); int folded = 0; for (int r = 0; r < last.Rays; r++) for (int g = 1; g < last.Gates; g++) if (MathF.Abs(last.Velocity[r * last.Gates + g] - last.Velocity[r * last.Gates + g - 1]) > 40f) folded++; Assert.That(folded, Is.GreaterThan(5), "a 75 m/s tornado exceeds a 28 m/s Nyquist limit");
        }

        [Test] public void AWeakTornadoFarAwayDoesNot()
        {
            var ctx = World(7, ScriptedStorm.Kvsp(360, 250f, 110000f)); new ScriptedStorm { Start = new Vec2(52000, 45000), Vmax = 32f, Core = 45f, Depth = 700f, MesoVmax = 8f, RfdSpeed = 14f, DebrisLoad = 1f }.Drive(Air(ctx)); var radar = Start(ctx); TestWorld.Run(ctx, 45, radar);
            foreach (var s in radar.Scans(1)) foreach (var m in s.Markers) { Assert.That(m.Kind, Is.Not.EqualTo(RadarMarkerKind.TornadicRotation)); Assert.That(m.Kind, Is.Not.EqualTo(RadarMarkerKind.DebrisSignature)); }
        }

        [Test] public void ADebrisSignatureNeedsLoftedDebris()
        {
            foreach (bool lofted in new[] { true, false })
            {
                var ctx = World(); var storm = new ScriptedStorm { DebrisLoad = lofted ? 6f : 0f }.Drive(Air(ctx)); var radar = Start(ctx); TestWorld.Run(ctx, 48, radar); int n = 0;
                foreach (var s in radar.Scans(1)) foreach (var m in s.Markers) if (m.Kind == RadarMarkerKind.DebrisSignature) { n++; Assert.That(Vec2.Distance(m.Position, storm.Tornado(m.Time)), Is.LessThan(1200f)); }
                if (lofted) Assert.That(n, Is.GreaterThanOrEqualTo(3)); else Assert.That(n, Is.Zero, "same wind, no debris");
            }
        }

        [Test] public void AQuietEveningHasNoMarkers()
        {
            foreach (ulong seed in new ulong[] { 1, 2, 3 })
            {
                var ctx = World(seed); Air(ctx).SampleFunc = (p, h, t) => { Vec2 w = Vec2.Lerp(MathX.WindVector(155f, 8f), MathX.WindVector(230f, 24f), MathX.Saturate(h / 3000f)); return new AtmosphereSample { Wind = new Vec3(w.X, 0, w.Y), Turbulence = 1.5f, Pressure = 96000f }; };
                var radar = Start(ctx); TestWorld.Run(ctx, 48, radar); Assert.That(radar.Scans(1).Count, Is.GreaterThanOrEqualTo(3)); foreach (var s in radar.Scans(1)) Assert.That(s.Markers, Is.Empty, $"seed {seed}");
            }
        }

        [Test] public void AGustFrontIsNotMistakenForATornado()
        {
            // 40 km of outflow boundary passing close to the radar: strong shear, but in a line
            var ctx = World(); Vec2 a = new Vec2(-14500, -9200) + new Vec2(9000, 0); Air(ctx).SampleFunc = (p, h, t) => { float side = Vec2.Dot(p.XZ - a, MathX.FromBearing(65f * MathX.Deg2Rad)) - 14f * (float)t; Vec2 w = Vec2.Lerp(MathX.WindVector(280f, 22f), MathX.WindVector(150f, 9f), MathX.SmoothStep(-150f, 150f, side)); return new AtmosphereSample { Wind = new Vec3(w.X, 0, w.Y), RainRate = side < -800f ? 25f : 0f, Turbulence = 2f, Pressure = 96000f }; };
            var radar = Start(ctx); TestWorld.Run(ctx, 62, radar); foreach (var s in radar.Scans(1)) foreach (var m in s.Markers) if (Rotational(m)) Assert.That(m.Confidence, Is.LessThan(0.45f), $"{m.Kind} {m.Strength:0} m/s");
        }

        [Test] public void AHailCoreIsMarkedAndHeavyRainIsNot()
        {
            var ctx = World(); var storm = new ScriptedStorm { Vmax = 0f, HailSize = 45f }.Drive(Air(ctx)); var radar = Start(ctx); TestWorld.Run(ctx, 20, radar); var hail = radar.Latest(1, 0.5f).Markers.Where(m => m.Kind == RadarMarkerKind.HailCore).ToArray();
            Assert.That(hail.Length, Is.EqualTo(1)); Assert.That(Vec2.Distance(hail[0].Position, storm.Meso(15) + new Vec2(2900, 4700)), Is.LessThan(1200f)); Assert.That(hail[0].Strength, Is.InRange(20f, 80f), "size estimate, mm");
            ctx = World(); Air(ctx).RainRate = 110f; Air(ctx).Wind = new Vec3(5, 0, 5); radar = Start(ctx); TestWorld.Run(ctx, 6, radar); Assert.That(radar.Latest(1, 0.5f).Markers.Any(m => m.Kind == RadarMarkerKind.HailCore), Is.False);
        }

        [Test] public void MarkersLearnTheStormsMotion()
        {
            var ctx = Long(); var radar = (RadarSystem)ctx.Radar; var storm = LongStorm;
            Assert.That(Vec2.Distance(radar.StormMotion(1), storm.Motion), Is.LessThan(5f)); var m = radar.Latest(1, 0.5f).Markers.First(Rotational); Assert.That(Vec2.Distance(m.Position + m.Motion * 60f, storm.Tornado(m.Time + 60)), Is.LessThan(RadarProducts.ProjectionUncertainty(radar.Sites[0], m, 60f) + 700f));
        }

        [Test] public void MarkersAreExplainedByWhatWasReallyThere()
        {
            var ctx = World(); var storm = new ScriptedStorm().Drive(Air(ctx), true); ctx.Vortices = new SimpleVortex { Id = 1, Start = storm.Tornado(0), Motion = storm.Motion, Vmax = storm.Vmax, Core = storm.Core };
            int touchdown = ctx.Events.Add(new SimEvent { Type = SimEventType.TornadoTouchdown, Subject = new EntityRef(EntityKind.Vortex, 1), Cause = CauseKind.Wind }); var radar = Start(ctx); TestWorld.Run(ctx, 34, radar);
            var log = Enumerable.Range(0, ctx.Events.Count).Select(i => ctx.Events[i]).ToArray(); var rotation = log.First(e => e.Type == SimEventType.RotationMarker); Assert.That(rotation.Subject.Kind, Is.EqualTo(EntityKind.RadarSite)); Assert.That(rotation.Source, Is.EqualTo(new EntityRef(EntityKind.Vortex, 1))); Assert.That(rotation.CauseId, Is.EqualTo(touchdown));
            Assert.That(log.Any(e => e.Type == SimEventType.DebrisSignature && e.CauseId == touchdown)); Assert.That(log.Count(e => e.Type == SimEventType.RadarScanCompleted), Is.EqualTo(radar.Scans(1).Count)); Assert.That(log.Count(e => e.Type == SimEventType.RotationMarker), Is.LessThanOrEqualTo(3), "one storm does not flood the log");
        }

        // ---------------------------------------------------------------- operation

        [Test] public void ADeadFeederStopsTheDishAndKeepsTheOldPictures()
        {
            var ctx = World(); ctx.District.PowerNodes = new[] { new PowerNodeDef { Id = 1, Serves = Site } }; var power = (StubPower)ctx.Power; Air(ctx).RainRate = 20f; var radar = Start(ctx); TestWorld.Run(ctx, 34, radar); int before = radar.Scans(1).Count; Assert.That(radar.SiteOnline(1)); Assert.That(before, Is.GreaterThanOrEqualTo(2));
            power.Energized = false; TestWorld.Run(ctx, 40, radar); Assert.That(radar.SiteOnline(1), Is.False); Assert.That(radar.Scans(1).Count, Is.EqualTo(before)); Assert.That(radar.Latest(1, 0.5f), Is.Not.Null, "last good picture stays, with its old time stamp"); Assert.That(radar.AntennaBearing(1, ctx.Time), Is.EqualTo(-1f));
            power.Energized = true; double back = ctx.Time; TestWorld.Run(ctx, 20, radar); Assert.That(radar.SiteOnline(1)); Assert.That(radar.Latest(1, 0.5f).StartTime, Is.GreaterThanOrEqualTo(back));
        }

        [Test] public void ATruckRadarMustBeSetUpAndSeesFinerDetailNearby()
        {
            var truck = new RadarSiteDef { Id = 2, Code = "DOW", Mobile = true, AntennaHeight = 4f, BeamWidth = 0.9f, GateSpacing = 60f, MaxRange = 18000f, Nyquist = 32f, SecondsPerTilt = 12f, Tilts = new[] { 1f }, RaysPerScan = 360 };
            var ctx = World(7, ScriptedStorm.Kvsp(), truck); var storm = new ScriptedStorm().Drive(Air(ctx)); var radar = Start(ctx); TestWorld.Run(ctx, 15, radar); Assert.That(radar.SiteOnline(2), Is.False); Assert.That(radar.Scans(2).Count, Is.Zero); Vec3 spot = new Vec3(2500f, 0f, -4200f);
            var ground = (FlatTerrain)ctx.Terrain; ground.HeightFunc = (x, z) => 0.2f * z; Assert.That(radar.CanDeploy(2, spot, out string why), Is.False); StringAssert.Contains("slopes 11 degrees", why); ground.HeightFunc = null; Assert.That(radar.CanDeploy(1, spot, out _), Is.False, "a fixed site cannot move");
            Assert.That(radar.Deploy(2, spot)); TestWorld.Run(ctx, RadarSystem.RaiseSeconds - 1, radar); Assert.That(radar.SiteOnline(2), Is.False); TestWorld.Run(ctx, 2, radar); Assert.That(radar.SiteOnline(2)); var near = Next(ctx, radar, 2);
            var m = near.Markers.Where(Rotational).OrderByDescending(k => k.Strength).First(); var far = radar.Latest(1, 0.5f).Markers.Where(Rotational).OrderByDescending(k => k.Strength).First(); Assert.That(m.Strength, Is.GreaterThan(far.Strength * 1.15f), "a narrow beam close by resolves more of the wind"); Assert.That(Vec2.Distance(m.Position, storm.Tornado(m.Time)), Is.LessThan(500f));
            Assert.That(radar.CanDeploy(2, Vec3.Zero, out why), Is.False); StringAssert.Contains("Stow", why); Assert.That(radar.Stow(2)); TestWorld.Run(ctx, RadarSystem.StowSeconds + 0.5, radar); Assert.That(radar.TruckState(2), Is.EqualTo(RadarTruckState.Stowed));
        }

        [Test] public void OldSweepsKeepTheStormButNotTheInsects()
        {
            var ctx = Long(); var radar = (RadarSystem)ctx.Radar; var storm = LongStorm; var scans = radar.Scans(1); Assert.That(scans.Count, Is.GreaterThan(9)); int Valid(RadarScan s) => s.Reflectivity.Count(z => !float.IsNaN(z)); int old = Valid(scans[0]), fresh = Valid(scans[scans.Count - 1]);
            Assert.That(old, Is.LessThan(fresh / 2)); Assert.That(Echo(radar, scans[0], storm.Meso(0) + new Vec2(-1500, -1300), 500), Is.GreaterThan(38f)); Assert.That(scans[0].Markers.Any(Rotational));
        }

        [Test] public void NothingBreaksWithoutRadarsWeatherOrSense()
        {
            var ctx = TestWorld.Create(); ctx.District.Radars = null; var radar = new RadarSystem(); radar.Init(ctx); TestWorld.Run(ctx, 1, radar); Assert.That(radar.Sites, Is.Empty); Assert.That(radar.Scans(1), Is.Empty); Assert.That(radar.Latest(1, 0.5f), Is.Null); Assert.That(radar.SiteOnline(1), Is.False);
            // a definition with nothing filled in still becomes an ordinary radar, and broken air never reaches the screen
            ctx = World(1, new RadarSiteDef { Id = 4 }); ctx.Vortices = null; ctx.Terrain = null; ctx.Power = null; Air(ctx).SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(float.NaN, 0, 0), RainRate = p.X > 0 ? float.NaN : 1e9f, HailSize = -5f, HailRate = 10f, DebrisLoad = float.PositiveInfinity }; radar = Start(ctx); TestWorld.Run(ctx, 20, radar);
            foreach (var s in radar.Scans(4)) { foreach (float v in s.Reflectivity) Assert.That(float.IsInfinity(v), Is.False); foreach (float v in s.Velocity) Assert.That(float.IsNaN(v) || MathF.Abs(v) <= 28f); }
        }

        // ---------------------------------------------------------------- determinism, saves, cost

        static void SameScans(RadarSystem a, RadarSystem b, int site = 1)
        {
            var x = a.Scans(site); var y = b.Scans(site); Assert.That(y.Count, Is.EqualTo(x.Count));
            for (int i = 0; i < x.Count; i++) { var p = x[i]; var q = y[i]; Assert.That(q.Index, Is.EqualTo(p.Index)); Assert.That(q.StartTime, Is.EqualTo(p.StartTime)); Assert.That(q.Reflectivity.AsSpan().SequenceEqual(p.Reflectivity)); Assert.That(q.Velocity.AsSpan().SequenceEqual(p.Velocity)); Assert.That(q.Correlation.AsSpan().SequenceEqual(p.Correlation)); Assert.That(q.Width.AsSpan().SequenceEqual(p.Width)); Assert.That(q.Markers.Count, Is.EqualTo(p.Markers.Count)); for (int k = 0; k < p.Markers.Count; k++) Assert.That(q.Markers[k], Is.EqualTo(p.Markers[k])); }
        }

        [Test] public void TheSameSeedGivesTheSameSweeps()
        {
            RadarSystem Run(ulong seed) { var ctx = World(seed); new ScriptedStorm().Drive(Air(ctx)); var r = Start(ctx); TestWorld.Run(ctx, 34, r); return r; } var a = Run(7); SameScans(a, Run(7)); Assert.That(Run(8).Scans(1)[1].Reflectivity.AsSpan().SequenceEqual(a.Scans(1)[1].Reflectivity), Is.False, "another seed, other noise");
        }

        [Test] public void LoadingRestoresSweepsInProgress([Values(5.3, 15.2, 24.7)] double at)
        {
            // 5.3 s: still examining the first sweep's rays; 15.2 s: a finished sweep half analysed; 24.7 s: mid-sweep
            var ctx = World(); var storm = new ScriptedStorm(); storm.Drive(Air(ctx)); ctx.District.Radars[0].Tilts = new[] { 0.5f, 1.3f }; var a = Start(ctx); TestWorld.Run(ctx, at, a); var node = SaveNode.NewObject(); a.Save(node); string json = node.ToJson(); int tick = ctx.Tick, events = ctx.Events.Count;
            var other = World(); storm.Drive(Air(other)); other.District.Radars[0].Tilts = new[] { 0.5f, 1.3f }; other.Tick = tick; other.Time = ctx.Time; for (int i = 0; i < events; i++) other.Events.Add(ctx.Events[i]); var b = Start(other); b.Load(SaveNode.Parse(json)); var again = SaveNode.NewObject(); b.Save(again); Assert.That(again.ToJson(), Is.EqualTo(json), "saving a loaded game gives the same file");
            TestWorld.Run(ctx, 32, a); TestWorld.Run(other, 32, b); SameScans(a, b); Assert.That(other.Events.Count, Is.EqualTo(ctx.Events.Count)); for (int i = 0; i < 40; i++) { Vec2 p = storm.Meso(0) + MathX.FromBearing(i) * (i * 300f); Assert.That(b.RainEstimate(1, p), Is.EqualTo(a.RainEstimate(1, p))); }
        }

        [Test] public void ALongChaseStaysSmallInASave()
        {
            // eight sweeps are kept whole; every older one must add little: 130 of them are half an hour
            var radar = (RadarSystem)Long().Radar; var node = SaveNode.NewObject(); radar.Save(node); var scans = node["sites"][0]["scans"]; int whole = scans[scans.Count - 1].ToJson().Length / 1024, old = scans[0].ToJson().Length / 1024; TestContext.WriteLine($"{scans.Count} sweeps, {node.ToJson().Length / 1024} KB; a new sweep {whole} KB, an old one {old} KB"); Assert.That(8 * whole + 130 * old, Is.LessThan(3000)); Assert.That(old, Is.LessThan(16));
        }

        [Test] public void ATickOfRadarIsCheap()
        {
            // The same 30 s three times over; the fastest of three for each tick removes interruptions by other programs on the machine.
            const int n = 1800; var best = new double[n]; for (int i = 0; i < n; i++) best[i] = double.MaxValue; int samples = 0, most = 0;
            for (int run = 0; run < 3; run++)
            {
                var site = ScriptedStorm.Kvsp(720, 250f, 150000f); site.Tilts = new[] { 0.5f, 1.3f, 2.4f, 4f }; var ctx = World(7, site); var storm = new ScriptedStorm(); int used = 0; var clock = new Stopwatch(); Air(ctx).SampleFunc = (p, h, t) => { used++; return storm.Sample(p, h, t); }; var radar = Start(ctx); TestWorld.Run(ctx, 10, radar);
                for (int i = 0; i < n; i++) { ctx.Tick++; ctx.Time = ctx.Tick / 60.0; used = 0; clock.Restart(); radar.Tick(ctx.Time, SimConstants.TickDt); best[i] = Math.Min(best[i], clock.Elapsed.TotalMilliseconds); samples += used; most = Math.Max(most, used); }
            }
            double mean = best.Average(); TestContext.WriteLine($"mean {mean:0.000} ms, worst {best.Max():0.00} ms, samples mean {samples / (3.0 * n):0} most {most}"); Assert.That(samples / (3.0 * n), Is.LessThan(120)); Assert.That(most, Is.LessThan(500)); Assert.That(mean, Is.LessThan(0.4));
        }

#if PS_STANDALONE_TESTS
        [Test] public void TicksDuringASweepDoNotAllocate()
        {
            var ctx = World(); var storm = new ScriptedStorm(); storm.Drive(Air(ctx)); ctx.Vortices = new StubVortices(); var radar = Start(ctx); TestWorld.Run(ctx, 34, radar); while (radar.Scans(1).Count < 3) TestWorld.Run(ctx, 0.1, radar);
            long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 240; i++) { ctx.Tick++; ctx.Time = ctx.Tick / 60.0; radar.Tick(ctx.Time, SimConstants.TickDt); } Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }
#endif
    }
}
