using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public sealed class InstrumentTests
    {
        static readonly EntityRef Me = FieldKit.Player;
        static SimEvent Only(SimContext ctx, SimEventType type) { var l = FieldKit.Of(ctx, type); Assert.That(l.Count, Is.EqualTo(1), $"expected one {type}, found {l.Count}"); return l[0]; }
        static float Percentile(List<float> v, float p) { v.Sort(); return v[(int)(p * (v.Count - 1))]; }

        /// <summary>A tornado heading for the probe, with its touchdown in the log so that events have something to point at.</summary>
        static int Approach(SimContext ctx, float vmax, float miss, float seconds = 40f, float core = 70f)
        {
            var v = new SimpleVortex { Vmax = vmax, Core = core, Motion = new Vec2(14f, 0f), Start = new Vec2(-14f * seconds, FieldKit.Spot.Z + miss) }; ctx.Vortices = v; var air = FieldKit.Air(ctx); air.SampleFunc = null; air.Vortices = v; air.Wind = new Vec3(4f, 0f, 6f);
            return ctx.Events.Add(new SimEvent { Type = SimEventType.TornadoTouchdown, Subject = new EntityRef(EntityKind.Vortex, v.Id), Value0 = vmax });
        }

        // ---------------------------------------------------------------- gear

        [Test] public void ProbesComeFromTheGearListsInOrderAndSitInTheirCradles()
        {
            var ctx = FieldKit.World(3, "Ground-Probe", "camera", "probe", "roof-station"); ctx.District.Vehicles = new[] { ctx.District.Vehicles[0], new VehicleSpawnDef { Id = 2, Gear = new[] { "probe" } }, new VehicleSpawnDef { Id = 3 } }; ((StubVehicles)ctx.Vehicles).List.Add(FieldKit.Truck(2, new Vec3(50f, 0f, 0f)));
            var s = FieldKit.Instruments(ctx); Assert.That(s.Probes.Select(p => p.Id), Is.EqualTo(new[] { 1, 2, 3 })); Assert.That(s.Probes.Select(p => p.Vehicle), Is.EqualTo(new[] { 1, 1, 2 })); Assert.That(s.Probes.All(p => p.Status == ProbeStatus.InVehicle)); Assert.That(ctx.Vehicles.All[0].SlotItems, Is.EqualTo(new[] { 1, 2, 0 })); Assert.That(ctx.Vehicles.All[1].SlotItems[0], Is.EqualTo(3));
            Assert.That(s.Stations.Count, Is.EqualTo(1)); Assert.That(s.Stations[0].Mount, Is.EqualTo(new EntityRef(EntityKind.Vehicle, 1, (int)VehiclePart.RoofStation)));
            // the probe rides along with the truck
            var truck = ctx.Vehicles.All[0]; truck.Body.Position = new Vec3(500f, 3f, 20f); TestWorld.Run(ctx, 0.1, s); Assert.That((s.Probes[0].Pose.Position - truck.Body.Position).Length, Is.LessThan(3f)); Assert.That(s.Probes[0].Pose.Position.Y, Is.GreaterThan(3.3f), "it sits in the bed, not on the road");
        }

        [Test] public void ProbesAlreadyInTheCradlesKeepTheirNumbers()
        {
            var ctx = FieldKit.World(); FieldKit.Truck(ctx).SlotItems[0] = 2; FieldKit.Truck(ctx).SlotItems[1] = 1; var s = FieldKit.Instruments(ctx); Assert.That(s.Probes[0].Slot, Is.EqualTo(1)); Assert.That(s.Probes[1].Slot, Is.EqualTo(0)); Assert.That(FieldKit.Truck(ctx).SlotItems, Is.EqualTo(new[] { 2, 1, 0 }));
            Assert.That(s.AddProbe(1), Is.EqualTo(3)); Assert.That(s.Probes[2].Slot, Is.EqualTo(-1), "a third probe has no cradle left");
        }

        [Test] public void AProbeIsTakenPlacedFetchedAndStowedWithEachStepLeadingToTheNext()
        {
            var ctx = FieldKit.World(); var s = FieldKit.Instruments(ctx); var truck = FieldKit.Truck(ctx); var p = s.Probes[0]; FieldKit.Wind(ctx, 8f);
            Assert.That(s.PickUp(1, Me)); Assert.That(p.Status, Is.EqualTo(ProbeStatus.Carried)); Assert.That(truck.SlotItems[0], Is.EqualTo(-1)); Assert.That(s.PickUp(1, Me), Is.False, "it is already in their arms");
            Assert.That(s.Place(1, FieldKit.Spot, 1f, Me)); Assert.That(p.Status, Is.EqualTo(ProbeStatus.Deployed)); Assert.That((p.Pose.Position - FieldKit.Spot).Length, Is.LessThan(0.01f)); Assert.That(MathX.DeltaAngle(p.Pose.Rotation.Heading, 1f), Is.EqualTo(0f).Within(0.01f)); TestWorld.Run(ctx, 20, s);
            Assert.That(p.Log.Count, Is.InRange(14, 19), "a reading a second after three seconds of warming up"); Assert.That(s.Stow(1, 1, 0), Is.False, "it is on the ground");
            ((StubPlayer)ctx.Player).State.Position = new Vec3(400f, 0f, 0f); Assert.That(s.PickUp(1, Me), Is.False, "nobody reaches that far"); ((StubPlayer)ctx.Player).State.Position = Vec3.Zero + new Vec3(3f, 0f, 5f); Assert.That(s.PickUp(1, Me)); Assert.That(s.Stow(1, 1, 1), Is.False, "that cradle is taken"); Assert.That(s.Stow(1, 1, -1)); Assert.That(p.Status, Is.EqualTo(ProbeStatus.InVehicle)); Assert.That(truck.SlotItems[0], Is.EqualTo(1));
            var carried = FieldKit.Of(ctx, SimEventType.ProbeCarried)[0]; var down = Only(ctx, SimEventType.ProbeDeployed); var back = Only(ctx, SimEventType.ProbeRetrieved); Assert.That(down.CauseId, Is.EqualTo(carried.Id)); Assert.That(p.DeployEvent, Is.EqualTo(down.Id)); Assert.That(back.CauseId, Is.EqualTo(down.Id)); Assert.That(down.Source, Is.EqualTo(Me));
        }

        // ---------------------------------------------------------------- placement

        [TestCase("slope", "steep", PlacementLimit.Slope)] [TestCase("puddle", "water", PlacementLimit.Water)] [TestCase("river", "water", PlacementLimit.Water)] [TestCase("bridge", "bridge", PlacementLimit.Surface)] [TestCase("floor", "roof", PlacementLimit.Indoors)] [TestCase("mud", "soft", PlacementLimit.SoftGround)]
        [TestCase("wet clay", "soft", PlacementLimit.SoftGround)] [TestCase("wall", "building", PlacementLimit.Clearance)] [TestCase("tree", "tree", PlacementLimit.Clearance)] [TestCase("vehicle", "vehicle", PlacementLimit.Vehicle)] [TestCase("other", "other probe", PlacementLimit.OtherProbe)] [TestCase("outside", "outside", PlacementLimit.OutOfArea)] [TestCase("nowhere", "no ground", PlacementLimit.OutOfArea)]
        public void ABadSpotIsRefusedWithAReasonAnyoneUnderstands(string what, string word, PlacementLimit limit)
        {
            var ctx = FieldKit.World(); var land = (FlatTerrain)ctx.Terrain; var ground = (StubGround)ctx.Ground; Vec3 at = FieldKit.Spot;
            switch (what)
            {
                case "slope": land.HeightFunc = (x, z) => 0.3f * x; at.Y = 0.3f * at.X; break; case "puddle": ground.WaterDepthValue = 0.12f; break; case "river": land.Type = SurfaceType.Water; break; case "bridge": land.Type = SurfaceType.BridgeDeck; break; case "floor": land.Type = SurfaceType.WoodFloor; break; case "mud": land.Type = SurfaceType.Mud; break;
                case "wet clay": land.Type = SurfaceType.Clay; ground.SoilMoistureValue = 0.95f; break; case "wall": FieldKit.AddBox(ctx, new EntityRef(EntityKind.StructureComponent, 4, 7), at + new Vec3(0.8f, 1.2f, 0f), new Vec3(0.1f, 1.2f, 2f)); break; case "tree": FieldKit.AddBox(ctx, new EntityRef(EntityKind.Tree, 9), at + new Vec3(0f, 2f, -0.9f), new Vec3(0.2f, 2f, 0.2f)); break;
                case "vehicle": at = new Vec3(-4f, 0f, 1f); break; case "outside": at = new Vec3(9000f, 0f, 0f); break; case "nowhere": at = new Vec3(float.NaN, 0f, 0f); break;
            }
            var s = FieldKit.Instruments(ctx); if (what == "other") { s.PickUp(2, Me); Assert.That(s.Place(2, at + new Vec3(2f, 0f, 0f), 0f, Me)); } s.PickUp(1, Me); int events = ctx.Events.Count;
            Assert.That(s.CanPlace(1, at, out string reason), Is.False); Assert.That(reason.ToLowerInvariant(), Does.Contain(word)); PlacementReport r = s.CheckPlacement(1, at); Assert.That(r.Limits & limit, Is.EqualTo(limit)); Assert.That(r.Quality, Is.EqualTo(0f));
            Assert.That(s.Place(1, at, 0f, Me), Is.False); Assert.That(s.Probes[0].Status, Is.EqualTo(ProbeStatus.Carried), "it stays in their hands"); Assert.That(ctx.Events.Count, Is.EqualTo(events));
        }

        [Test] public void AGoodSpotIsAcceptedAndAPoorOneComesWithACaution()
        {
            var ctx = FieldKit.World(); var s = FieldKit.Instruments(ctx); Assert.That(s.CanPlace(1, new Vec3(80f, 0f, 0f), out string far), Is.False); Assert.That(far, Does.Contain("truck")); Assert.That(s.CanPlace(9, FieldKit.Spot, out _), Is.False); s.PickUp(1, Me);
            Assert.That(s.CanPlace(1, FieldKit.Spot, out string reason)); Assert.That(reason, Is.Null, "nothing to say about open level grass"); var open = s.CheckPlacement(1, FieldKit.Spot); Assert.That(open.Quality, Is.GreaterThan(0.97f)); Assert.That(open.HoldsTo, Is.InRange(60f, 80f), "a pod on dry grass holds in most tornadoes");
            FieldKit.Radio(ctx).Signal = 0.1f; Assert.That(s.CanPlace(1, FieldKit.Spot, out reason)); Assert.That(reason, Does.Contain("relay")); FieldKit.Radio(ctx).Signal = 1f;
            // a barn thirty metres to the west does not forbid it, but the data is worth less
            FieldKit.AddBox(ctx, new EntityRef(EntityKind.StructureComponent, 1, 1), new Vec3(-12f, 3f, 6f), new Vec3(4f, 3f, 25f)); var lee = s.CheckPlacement(1, FieldKit.Spot); Assert.That(lee.Allowed); Assert.That(lee.OpenSky, Is.LessThan(open.OpenSky)); Assert.That(lee.Quality, Is.LessThan(open.Quality - 0.05f)); Assert.That(s.Place(1, FieldKit.Spot, 0f, Me)); Assert.That(s.Detail(1).PlacementQuality, Is.EqualTo(lee.Quality).Within(1e-4f));
        }

        [Test] public void ABarnUpwindMakesTheProbeReadLow()
        {
            float Reading(bool barn) { var ctx = FieldKit.World(5); FieldKit.Wind(ctx, 20f); if (barn) FieldKit.AddBox(ctx, new EntityRef(EntityKind.StructureComponent, 1, 1), new Vec3(-12f, 3f, 6f), new Vec3(4f, 3f, 25f)); var s = FieldKit.Instruments(ctx); FieldKit.Deploy(s); TestWorld.Run(ctx, 20, s); return s.Probes[0].Latest.WindSpeed; }
            float open = Reading(false), lee = Reading(true); Assert.That(open, Is.EqualTo(20f).Within(1.5f)); Assert.That(lee, Is.LessThan(0.75f * open));
        }

        // ---------------------------------------------------------------- readings

        [TestCase(6f)] [TestCase(20f)] [TestCase(45f)] public void ReadingsAreCloseToTheTruthButNeverExact(float wind)
        {
            // 24 different probes in the same air: their spread is what a player has to allow for.
            var speed = new List<float>(); var direction = new List<float>(); var pressure = new List<float>(); var temperature = new List<float>(); double bias = 0;
            for (ulong seed = 1; seed <= 24; seed++) { var ctx = FieldKit.World(seed); FieldKit.Wind(ctx, wind, 0.35f + 0.06f * wind); var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); TestWorld.Run(ctx, 25, s); foreach (var r in p.Log) { bias += r.WindSpeed - wind; speed.Add(MathF.Abs(r.WindSpeed - wind)); direction.Add(MathF.Abs(MathX.WrapPi((r.WindFromDeg - 270f) * MathX.Deg2Rad)) * MathX.Rad2Deg); pressure.Add(MathF.Abs(r.Pressure - 96000f)); temperature.Add(MathF.Abs(r.Temperature - 28f)); } }
            Assert.That(Math.Abs(bias / speed.Count), Is.LessThan(0.03 * wind + 0.15), "no hidden bias"); Assert.That(Percentile(speed, 0.5f), Is.InRange(0.01f * wind, 0.06f * wind + 0.3f), "typical wind error"); Assert.That(Percentile(speed, 0.95f), Is.LessThan(0.12f * wind + 1f)); Assert.That(Percentile(direction, 0.5f), Is.InRange(0.5f, 7f)); Assert.That(Percentile(direction, 0.95f), Is.LessThan(20f));
            Assert.That(Percentile(pressure, 0.5f), Is.InRange(5f, 60f + 0.04f * wind * wind), "barometer offset plus what the wind does to the port"); Assert.That(Percentile(temperature, 0.95f), Is.LessThan(0.8f)); Assert.That(speed.Distinct().Count(), Is.GreaterThan(5));
        }

        [Test] public void AOneSecondBurstShowsInTheOneSecondPeakAndIsSmoothedInTheThreeSecondGust()
        {
            var ctx = FieldKit.World(); FieldKit.Air(ctx).SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(t > 15 && t < 16 ? 42f : 15f, 0f, 0f), Pressure = 96000f, Temperature = 28f, Dewpoint = 20f, Density = 1.12f }; var s = FieldKit.Instruments(ctx); var pr = FieldKit.Deploy(s); TestWorld.Run(ctx, 30, s); var d = s.Detail(1);
            Assert.That(d.PeakGust1s, Is.InRange(34f, 42.5f)); Assert.That(pr.PeakGust, Is.InRange(20f, 27f), "a third of the time at 42, the rest at 15"); Assert.That(d.PeakGust1sTime, Is.InRange(15.3, 16.6), "the record is late by the lag of the propeller"); Assert.That(pr.PeakGustTime, Is.GreaterThanOrEqualTo(d.PeakGust1sTime));
            Assert.That(pr.Log.All(r => r.Gust >= r.WindSpeed)); Assert.That(pr.Latest.Gust, Is.EqualTo(pr.PeakGust).Within(0.11f), "the highest gust of the last half minute stays on the screen"); var e = FieldKit.Of(ctx, SimEventType.ProbePeakGust); Assert.That(e.Last().Value0, Is.EqualTo(pr.PeakGust)); Assert.That(e.Last().Value1, Is.EqualTo(270f).Within(10f));
        }

        [Test] public void ThermometersLagBehindAGustFront()
        {
            var ctx = FieldKit.World(); FieldKit.Air(ctx).SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(8f, 0f, 0f), Pressure = 96000f, Temperature = t > 20 ? 19f : 29f, Dewpoint = 15f, Density = 1.12f, RainRate = t > 20 ? 60f : 0f }; var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s);
            TestWorld.Run(ctx, 24, s); Assert.That(p.Latest.Temperature, Is.InRange(25f, 28.6f), "four seconds in, the shield is still warm"); Assert.That(p.Latest.RainRate, Is.EqualTo(0f), "the gauge has not filled once"); TestWorld.Run(ctx, 100, s); Assert.That(p.Latest.Temperature, Is.EqualTo(19f).Within(0.8f)); Assert.That(p.Latest.RainRate, Is.InRange(35f, 62f), "some of the rain blows past the gauge");
        }

        [Test] public void APassingTornadoIsRecordedWithItsCause()
        {
            var ctx = FieldKit.World(); int touchdown = Approach(ctx, 55f, 90f); var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); TestWorld.Run(ctx, 75, s);
            var falls = FieldKit.Of(ctx, SimEventType.ProbePressureFall); Assert.That(falls.Count, Is.GreaterThanOrEqualTo(2)); Assert.That(falls.Select(e => e.Value0), Is.Ordered, "each report is a deeper fall"); foreach (var e in falls) { Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.Vortex, 1))); Assert.That(e.CauseId, Is.EqualTo(touchdown)); Assert.That(e.Value0, Is.GreaterThanOrEqualTo(200f)); Assert.That(e.Value1, Is.InRange(0.5f, 60f)); }
            var peak = FieldKit.Of(ctx, SimEventType.ProbePeakGust).Last(); Assert.That(peak.Source.Kind, Is.EqualTo(EntityKind.Vortex)); Assert.That(peak.CauseId, Is.EqualTo(touchdown)); Assert.That(p.PeakGust, Is.InRange(45f, 75f)); Assert.That(p.PeakGust, Is.EqualTo(peak.Value0));
            // 90 m from the centre of a 70 m core the fall should be about half of density x speed squared x (core / distance)^2
            float expected = 0.5f * SimConstants.RhoSurface * 55f * 55f * MathX.Sq(70f / 90f); Assert.That(s.Detail(1).PressureFall, Is.EqualTo(expected).Within(0.3f * expected)); Assert.That(p.MinPressureTime, Is.EqualTo(40.0).Within(3.0)); Assert.That(p.Status, Is.EqualTo(ProbeStatus.Deployed), "it held its ground");
            int fast = p.Log.Count(r => r.Time > 36 && r.Time < 44), slow = p.Log.Count(r => r.Time > 5 && r.Time < 13); Assert.That(slow, Is.InRange(7, 9)); Assert.That(fast, Is.GreaterThan(60), "ten readings a second while it matters"); var chain = new List<SimEvent>(); ctx.Events.GetChain(peak.Id, chain); Assert.That(chain[0].Type, Is.EqualTo(SimEventType.TornadoTouchdown));
        }

        // ---------------------------------------------------------------- radio

        [Test] public void TheLastGoodReadingSurvivesSignalLossAndTheRestArrivesLater()
        {
            var ctx = FieldKit.World(); FieldKit.Air(ctx).SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(12f + 0.1f * (float)t, 0f, 0f), Pressure = 96000f - 2f * (float)t, Temperature = 28f, Dewpoint = 20f, Density = 1.12f }; var me = ((StubPlayer)ctx.Player).State; var s = FieldKit.Instruments(ctx); var pr = FieldKit.Deploy(s); TestWorld.Run(ctx, 20, s); Assert.That(pr.Signal, Is.GreaterThan(0.9f)); Assert.That(pr.Latest.Flags, Is.EqualTo(SampleFlags.None));
            // drive ten kilometres away while the relay is out of reach too
            me.Position = new Vec3(0f, 0f, 4000f); FieldKit.Truck(ctx).Body.Position = new Vec3(5f, 0f, 4000f); me.Position = new Vec3(0f, 0f, 9000f); FieldKit.Truck(ctx).Body.Position = new Vec3(5f, 0f, 9000f); FieldKit.Radio(ctx).Signal = 0f; TestWorld.Run(ctx, 10, s); var good = pr.LastGood; int known = pr.Log.Count; var lost = Only(ctx, SimEventType.ProbeSignalLost);
            Assert.That(pr.Signal, Is.LessThan(0.15f)); Assert.That(pr.Latest.Flags & SampleFlags.Stale, Is.Not.EqualTo(SampleFlags.None)); Assert.That(pr.Latest.Flags & SampleFlags.OutOfRange, Is.Not.EqualTo(SampleFlags.None)); Assert.That(pr.FailReason, Does.Contain("far")); Assert.That(good.Flags, Is.EqualTo(SampleFlags.None)); Assert.That(good.Time, Is.InRange(18.0, 25.0), "its own time stamp, not now"); Assert.That(pr.CameraLive, Is.False);
            TestWorld.Run(ctx, 30, s); Assert.That(pr.LastGood, Is.EqualTo(good), "nothing touches the last good reading"); Assert.That(pr.Log.Count, Is.EqualTo(known)); Assert.That(s.Detail(1).Unsent, Is.InRange(30, 42)); Assert.That(pr.PeakGust, Is.GreaterThan(15f), "the pod itself keeps recording");
            me.Position = Vec3.Zero; FieldKit.Truck(ctx).Body.Position = new Vec3(-6f, 0f, 0f); TestWorld.Run(ctx, 15, s); var back = Only(ctx, SimEventType.ProbeSignalRestored); Assert.That(back.CauseId, Is.EqualTo(lost.Id)); Assert.That(pr.Latest.Time, Is.GreaterThan(ctx.Time - 1.1)); Assert.That(s.Detail(1).Unsent, Is.EqualTo(0));
            for (int i = 1; i < pr.Log.Count; i++) Assert.That(pr.Log[i].Time - pr.Log[i - 1].Time, Is.EqualTo(1.0).Within(0.06), "one unbroken record, in order");
        }

        [Test] public void FetchingAProbeSavesWhatTheRadioNeverDelivered()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 10f); FieldKit.Radio(ctx).Signal = 0f; var me = ((StubPlayer)ctx.Player).State; var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); me.Position = new Vec3(0f, 0f, 9000f); FieldKit.Truck(ctx).Body.Position = new Vec3(5f, 0f, 9000f); TestWorld.Run(ctx, 40, s); int before = p.Log.Count; int waiting = s.Detail(1).Unsent; Assert.That(waiting, Is.GreaterThan(25));
            me.Position = FieldKit.Spot; Assert.That(s.PickUp(1, Me)); Assert.That(p.Log.Count, Is.EqualTo(before + waiting)); Assert.That(p.Latest.Time, Is.GreaterThan(38.0));
        }

        [Test] public void ARelayWithoutPowerIsNamedAsTheCauseOfTheSilence()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 10f); ctx.District.Structures = new[] { new StructurePlacement { Id = 7, Archetype = "relay_station" } }; var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); ((StubPlayer)ctx.Player).State.Position = new Vec3(0f, 0f, 7000f); FieldKit.Truck(ctx).Body.Position = new Vec3(5f, 0f, 7000f); TestWorld.Run(ctx, 15, s); Assert.That(p.Signal, Is.GreaterThan(0.8f), "by way of the relay");
            ctx.Events.Add(new SimEvent { Type = SimEventType.ConsumerLostPower, Subject = new EntityRef(EntityKind.Structure, 7), Cause = CauseKind.ElectricalFault }); int relay = ctx.Events.Add(new SimEvent { Type = SimEventType.ConsumerLostPower, Subject = new EntityRef(EntityKind.Structure, 7), Cause = CauseKind.ElectricalFault }); ctx.Events.Add(new SimEvent { Type = SimEventType.ConsumerLostPower, Subject = new EntityRef(EntityKind.Structure, 2), Cause = CauseKind.ElectricalFault }); FieldKit.Radio(ctx).Signal = 0f; TestWorld.Run(ctx, 8, s);
            var lost = Only(ctx, SimEventType.ProbeSignalLost); Assert.That(lost.Cause, Is.EqualTo(CauseKind.ElectricalFault)); Assert.That(lost.CauseId, Is.EqualTo(relay)); Assert.That(p.FailReason, Does.Contain("relay"));
        }

        [Test] public void SignalFallsWithDistanceHillsBuildingsAndRain()
        {
            var ctx = FieldKit.World(); var s = FieldKit.Instruments(ctx); Vec3 a = new Vec3(0f, 1.2f, 0f); float At(float d) => s.SignalAt(a, new Vec3(0f, 2.4f, d)); Assert.That(At(300f), Is.GreaterThan(0.95f)); Assert.That(At(2700f), Is.InRange(0.35f, 0.65f)); Assert.That(At(6000f), Is.LessThan(0.05f)); for (float d = 200f; d < 5000f; d += 200f) Assert.That(At(d + 200f), Is.LessThanOrEqualTo(At(d)));
            float clear = At(1500f); ((FlatTerrain)ctx.Terrain).HeightFunc = (x, z) => 15f * MathF.Exp(-MathX.Sq((z - 700f) / 120f)); var hill = s.LinkAt(a, new Vec3(0f, 2.4f, 1500f)); Assert.That(hill.Quality, Is.LessThan(clear - 0.25f)); Assert.That(hill.Terrain, Is.GreaterThan(8f)); ((FlatTerrain)ctx.Terrain).HeightFunc = null;
            int barn = FieldKit.AddBox(ctx, new EntityRef(EntityKind.Structure, 3), new Vec3(0f, 4f, 40f), new Vec3(8f, 4f, 5f)); Assert.That(At(1500f), Is.LessThan(clear - 0.2f)); ctx.Collision.Remove(barn); FieldKit.Air(ctx).RainRate = 110f; Assert.That(At(1500f), Is.LessThan(clear - 0.15f)); Assert.That(s.SignalAt(a, a), Is.EqualTo(1f));
        }

        // ---------------------------------------------------------------- what happens to a probe

        [Test] public void AViolentCoreCarriesAProbeAwayAndAModerateOneDoesNot()
        {
            (ProbeState, SimContext, InstrumentSystem) Pass(float vmax) { var ctx = FieldKit.World(11); Approach(ctx, vmax, 25f, 30f); var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); TestWorld.Run(ctx, 60, s); return (p, ctx, s); }
            var (calm, _, cs) = Pass(48f); Assert.That(calm.Status, Is.EqualTo(ProbeStatus.Deployed)); Assert.That(cs.Detail(1).Moved, Is.LessThan(1f)); Assert.That(cs.Detail(1).WindSensorOk);
            var (thrown, w, ts) = Pass(110f); Assert.That(thrown.Status, Is.EqualTo(ProbeStatus.Displaced).Or.EqualTo(ProbeStatus.Destroyed)); Assert.That((thrown.Pose.Position - FieldKit.Spot).Length, Is.GreaterThan(5f)); Assert.That(ts.Detail(1).WindSensorOk, Is.False); Assert.That(thrown.FailReason, Is.Not.Null); var e = FieldKit.Of(w, SimEventType.ProbeDisplaced)[0]; Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.Vortex, 1))); Assert.That(e.CauseId, Is.EqualTo(1)); Assert.That(e.Value0, Is.GreaterThan(60f));
            Assert.That(thrown.Pose.Position.IsFinite); Assert.That(thrown.Pose.Position.Y, Is.InRange(-0.1f, 0.6f), "it ends up on the ground"); Assert.That(thrown.PeakGust, Is.GreaterThan(40f), "what it saw before it went is kept");
        }

        [Test] public void DebrisBreaksTheSensorAndTheChainLeadsBackToTheHouseItCameFrom()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 30f); int house = ctx.Events.Add(new SimEvent { Type = SimEventType.ComponentDetached, Subject = new EntityRef(EntityKind.StructureComponent, 3, 14) }); var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); TestWorld.Run(ctx, 8, s); var debris = (StubDebris)ctx.Debris;
            Vec3 v = new Vec3(26f, 0f, 0f); debris.Spawn(new DebrisBody { Shape = DebrisShape.Board, Mass = 9f, HalfExtents = new Vec3(0.05f, 0.05f, 1.2f), Body = new MotionState { Position = FieldKit.Spot + new Vec3(-20f, 0.8f, 0f), Rotation = Quat.Identity, Velocity = v } }, house);
            TestWorld.Run(ctx, 2, () => { var b = debris.List[0]; b.PreviousBody = b.Body; b.Body.Position += b.Body.Velocity * SimConstants.TickDt; debris.List[0] = b; }, s); var broken = FieldKit.Of(ctx, SimEventType.SensorFailed)[0]; Assert.That(broken.Cause, Is.EqualTo(CauseKind.DebrisImpact)); Assert.That(broken.Source, Is.EqualTo(new EntityRef(EntityKind.Debris, 1))); var chain = new List<SimEvent>(); ctx.Events.GetChain(broken.Id, chain); Assert.That(chain.Select(e => e.Type), Is.EqualTo(new[] { SimEventType.ComponentDetached, SimEventType.DebrisImpact, SimEventType.SensorFailed }));
            Assert.That(FieldKit.Of(ctx, SimEventType.DebrisImpact).Count, Is.EqualTo(1), "one board, one blow"); TestWorld.Run(ctx, 3, s); Assert.That(p.Latest.Flags & SampleFlags.WindSensorFailed, Is.Not.EqualTo(SampleFlags.None)); Assert.That(p.Latest.Pressure, Is.EqualTo(96000f).Within(300f), "the barometer is inside and still works"); Assert.That(p.LastGood.Flags, Is.EqualTo(SampleFlags.None)); Assert.That(p.LastGood.WindSpeed, Is.GreaterThan(20f)); Assert.That(p.FailReason, Does.Contain("Wind sensor"));
            Assert.That(s.RepairCost(1), Is.GreaterThan(200f)); s.PickUp(1, Me); Assert.That(s.Repair(1)); Assert.That(s.RepairCost(1), Is.EqualTo(0f)); Assert.That(s.Detail(1).WindSensorOk);
        }

        [Test] public void ATruckThatDrivesOverAProbeDestroysItButNotItsMemory()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 10f); FieldKit.Radio(ctx).Signal = 0f; var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); ((StubPlayer)ctx.Player).State.Position = new Vec3(0f, 0f, 9000f); TestWorld.Run(ctx, 20, s); var truck = FieldKit.Truck(ctx); truck.Body.Velocity = new Vec3(0f, 0f, 5f); truck.Body.Position = FieldKit.Spot + new Vec3(0.85f, 0f, -8f);
            TestWorld.Run(ctx, 3, () => truck.Body.Position += truck.Body.Velocity * SimConstants.TickDt, s); Assert.That(p.Status, Is.EqualTo(ProbeStatus.Destroyed)); Assert.That(p.FailReason, Does.Contain("vehicle")); Assert.That(FieldKit.Of(ctx, SimEventType.SensorFailed).Last().Source, Is.EqualTo(new EntityRef(EntityKind.Vehicle, 1)));
            ((StubPlayer)ctx.Player).State.Position = FieldKit.Spot; Assert.That(s.PickUp(1, Me)); Assert.That(p.Log.Count, Is.GreaterThan(12)); Assert.That(s.CanPlace(1, FieldKit.Spot, out string why), Is.False); Assert.That(why, Does.Contain("wrecked"));
        }

        [Test] public void HighWaterStopsThePressureReadingUntilItDrains()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 5f); var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); TestWorld.Run(ctx, 8, s); ((StubGround)ctx.Ground).WaterDepthValue = 0.3f; TestWorld.Run(ctx, 4, s); Assert.That(p.Latest.Flags & SampleFlags.PressureFailed, Is.Not.EqualTo(SampleFlags.None)); Assert.That(p.FailReason, Does.Contain("ater"));
            ((StubGround)ctx.Ground).WaterDepthValue = 0f; TestWorld.Run(ctx, 4, s); Assert.That(p.Latest.Flags, Is.EqualTo(SampleFlags.None)); ((StubGround)ctx.Ground).WaterDepthValue = 0.9f; TestWorld.Run(ctx, 2, s); Assert.That(p.Status, Is.EqualTo(ProbeStatus.Destroyed)); Assert.That(FieldKit.Of(ctx, SimEventType.SensorFailed).All(e => e.Cause == CauseKind.Water));
        }

        [Test] public void ABatteryRunsDownInTheFieldAndChargesInTheTruck()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 5f); var s = FieldKit.Instruments(ctx); var p = FieldKit.Deploy(s); float full = p.Battery; TestWorld.Run(ctx, 60, s); float used = full - p.Battery; Assert.That(p.CameraLive, "close by there is room for pictures"); Assert.That(used * 60f, Is.InRange(0.1f, 0.4f), "four hours with the camera running, share used per hour"); s.PickUp(1, Me); s.Stow(1, 1, -1); FieldKit.Truck(ctx).EngineRunning = true; float low = p.Battery; TestWorld.Run(ctx, 20, s); Assert.That(p.Battery, Is.GreaterThan(low));
        }

        // ---------------------------------------------------------------- roof station and hand meter

        [Test] public void ARoofStationIsGoodWhenParkedAndRoughOnTheMove()
        {
            (float bias, float worst) Drive(Func<double, float> speed)
            {
                double sum = 0; float worst = 0f; int n = 0; for (ulong seed = 1; seed <= 8; seed++)
                {
                    var ctx = FieldKit.World(seed); FieldKit.Wind(ctx, 12f); var truck = FieldKit.Truck(ctx); var s = FieldKit.Instruments(ctx); ((StubPlayer)ctx.Player).State.Mode = PlayerMode.Driving; ((StubPlayer)ctx.Player).State.Vehicle = 1;
                    TestWorld.Run(ctx, 40, () => { float v = speed(ctx.Time); truck.Body.Velocity = new Vec3(0f, 0f, v); truck.Body.Position += truck.Body.Velocity * SimConstants.TickDt; }, s); foreach (var r in s.Stations[0].Log) { Vec2 w = MathX.WindVector(r.WindFromDeg, r.WindSpeed) - new Vec2(12f, 0f); sum += w.Length; worst = MathF.Max(worst, w.Length); n++; }
                }
                return ((float)(sum / n), worst);
            }
            var parked = Drive(t => 0f); var steady = Drive(t => 30f); var hard = Drive(t => 15f + 13f * MathF.Sin((float)t * 0.45f)); Assert.That(parked.bias, Is.LessThan(1.6f)); Assert.That(steady.bias, Is.GreaterThan(1.4f * parked.bias)); Assert.That(steady.bias, Is.LessThan(8f), "still far better than the 32 m/s that blow in the driver's face"); Assert.That(hard.worst, Is.GreaterThan(steady.bias), "braking and accelerating shows most");
        }

        [Test] public void ALostRoofStationNamesTheBlowThatTookIt()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 14f); var s = FieldKit.Instruments(ctx); TestWorld.Run(ctx, 10, s); var st = s.Stations[0]; Assert.That(st.Latest.WindSpeed, Is.EqualTo(14f).Within(2.5f)); var good = st.LastGood; var truck = FieldKit.Truck(ctx); truck.LastDamageEvent = ctx.Events.Add(new SimEvent { Type = SimEventType.VehiclePartDamaged, Cause = CauseKind.DebrisImpact, Source = new EntityRef(EntityKind.Debris, 5), Subject = new EntityRef(EntityKind.Vehicle, 1) }); truck.PartMissing[(int)VehiclePart.RoofStation] = true;
            TestWorld.Run(ctx, 5, s); Assert.That(st.Failed); Assert.That(st.LastGood, Is.EqualTo(good)); var e = Only(ctx, SimEventType.SensorFailed); Assert.That(e.Subject, Is.EqualTo(new EntityRef(EntityKind.WeatherStation, 1))); Assert.That(e.CauseId, Is.EqualTo(truck.LastDamageEvent)); Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.Debris, 5))); Assert.That(e.Cause, Is.EqualTo(CauseKind.DebrisImpact));
            truck.PartMissing[(int)VehiclePart.RoofStation] = false; TestWorld.Run(ctx, 6, s); Assert.That(st.Failed, Is.False, "a new one works"); Assert.That(st.LastGood.Time, Is.GreaterThan(good.Time));
        }

        [Test] public void AHandMeterReadsLowWithItsUsersBackToTheWind()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 12f, 0.3f); var s = FieldKit.Instruments(ctx); var me = ((StubPlayer)ctx.Player).State; me.Held = HeldItem.Anemometer; me.ViewYaw = 270f * MathX.Deg2Rad; TestWorld.Run(ctx, 8, s); var facing = s.ReadHandheld(ctx.Player.EyePosition); Assert.That(facing.WindSpeed, Is.EqualTo(12f).Within(2f)); Assert.That(facing.Flags, Is.EqualTo(SampleFlags.None));
            me.ViewYaw = 90f * MathX.Deg2Rad; TestWorld.Run(ctx, 8, s); var turned = s.ReadHandheld(ctx.Player.EyePosition); Assert.That(turned.WindSpeed, Is.LessThan(0.7f * facing.WindSpeed)); Assert.That(turned.Flags, Is.EqualTo(SampleFlags.Obstructed)); me.Mode = PlayerMode.Passenger; TestWorld.Run(ctx, 5, s); Assert.That(s.ReadHandheld(ctx.Player.EyePosition).WindSpeed, Is.LessThan(2f), "inside the cab there is no wind to measure");
            string before = FieldKit.Json(s); for (int i = 0; i < 50; i++) s.ReadHandheld(new Vec3(i, 2f, 0f)); Assert.That(FieldKit.Json(s), Is.EqualTo(before), "looking at it changes nothing"); Assert.That(s.ReadHandheld(new Vec3(200f, 2f, 0f)).WindSpeed, Is.EqualTo(12f).Within(2f));
        }

        // ---------------------------------------------------------------- tower cameras

        static SimContext Tower() { var ctx = FieldKit.World(); ctx.District.Cameras = new[] { new TowerCameraDef { Id = 1, Name = "Co-op tower camera", Position = new Vec3(120f, 39f, 92f), Heading = 5.5f, Pitch = 0.05f, FieldOfView = 46f, PowerNode = 12, Structure = 1 } }; FieldKit.Wind(ctx, 10f); return ctx; }

        [Test] public void LosingPowerFreezesTheTowerCameraAndTheChainExplainsWhy()
        {
            var ctx = Tower(); var s = FieldKit.Instruments(ctx); TestWorld.Run(ctx, 3, s); Assert.That(s.Cameras[0].Live); var me = new EntityRef(EntityKind.TowerCamera, 1);
            int panel = ctx.Events.Add(new SimEvent { Type = SimEventType.ComponentDetached }), wire = ctx.Events.Add(new SimEvent { Type = SimEventType.ConductorFailed, CauseId = panel }), trip = ctx.Events.Add(new SimEvent { Type = SimEventType.BreakerTripped, CauseId = wire }), dark = ctx.Events.Add(new SimEvent { Type = SimEventType.ConsumerLostPower, Subject = me, CauseId = trip }); ctx.Events.Add(new SimEvent { Type = SimEventType.ConsumerLostPower, Subject = new EntityRef(EntityKind.Structure, 8), CauseId = trip }); ((StubPower)ctx.Power).Energized = false; TestWorld.Run(ctx, 2, s);
            var lost = Only(ctx, SimEventType.CameraFeedLost); Assert.That(s.Cameras[0].Live, Is.False); Assert.That(s.Cameras[0].FrozenAt, Is.EqualTo(3.0).Within(0.2)); Assert.That(lost.Subject, Is.EqualTo(me)); Assert.That(s.Cameras[0].LastEvent, Is.EqualTo(lost.Id)); var chain = new List<SimEvent>(); ctx.Events.GetChain(lost.Id, chain); Assert.That(chain.Select(e => e.Id), Is.EqualTo(new[] { panel, wire, trip, dark, lost.Id })); Assert.That(s.AimCamera(1, 1f, 0f, 20f), Is.False, "a dead camera does not turn");
            ((StubPower)ctx.Power).Energized = true; int on = ctx.Events.Add(new SimEvent { Type = SimEventType.ConsumerPowerRestored, Subject = me, CauseId = dark }); TestWorld.Run(ctx, 5, s); Assert.That(s.Cameras[0].Live, Is.False, "it has to start up again"); TestWorld.Run(ctx, 5, s); Assert.That(s.Cameras[0].Live); Assert.That(Only(ctx, SimEventType.CameraFeedRestored).CauseId, Is.EqualTo(on));
            Assert.That(s.AimCamera(1, 1f, 0f, 20f)); TestWorld.Run(ctx, 1, s); Assert.That(MathF.Abs(MathX.DeltaAngle(s.Cameras[0].Heading, 1f)), Is.GreaterThan(0.5f), "motors take time"); TestWorld.Run(ctx, 12, s); Assert.That(s.Cameras[0].Heading, Is.EqualTo(1f).Within(0.01f)); Assert.That(s.Cameras[0].FieldOfView, Is.EqualTo(20f).Within(0.01f));
        }

        [Test] public void RainBlursTheLensAndBigHailWearsTheHousingOut()
        {
            var ctx = Tower(); float hail = 0f, size = 0f; FieldKit.Air(ctx).SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(14f, 0f, -14f), Pressure = 96000f, Density = 1.1f, RainRate = 50f, HailRate = hail, HailSize = size }; var s = FieldKit.Instruments(ctx); TestWorld.Run(ctx, 60, s); Assert.That(s.Cameras[0].LensWater, Is.GreaterThan(0.4f), "it faces into the rain"); Assert.That(s.Cameras[0].Damage, Is.EqualTo(0f)); hail = 25f; size = 15f; TestWorld.Run(ctx, 60, s); Assert.That(s.Cameras[0].Damage, Is.EqualTo(0f), "pea-sized hail does nothing");
            size = 50f; TestWorld.Run(ctx, 120, s); float bruised = s.Cameras[0].Damage; Assert.That(bruised, Is.InRange(0.03f, 0.6f)); Assert.That(s.Cameras[0].Live); size = 90f; TestWorld.Run(ctx, 240, s); Assert.That(s.Cameras[0].Damage, Is.EqualTo(1f)); Assert.That(s.Cameras[0].Live, Is.False); Assert.That(Only(ctx, SimEventType.CameraFeedLost).Cause, Is.EqualTo(CauseKind.Hail));
        }

        [Test] public void ACameraGoesDownWithTheRoofItIsBoltedTo()
        {
            var ctx = Tower(); var a = new StructureArchetype { Id = "tower", Components = new[] { new ComponentDef { Id = 0, Local = new Pose3(new Vec3(0f, 10f, 0f), Quat.Identity), HalfExtents = new Vec3(4f, 10f, 4f) }, new ComponentDef { Id = 1, Local = new Pose3(new Vec3(0f, 38f, 0f), Quat.Identity), HalfExtents = new Vec3(2f, 0.1f, 2f) } } }; var b = new StructureInstance { Id = 1, Archetype = a, Pose = new Pose3(new Vec3(120f, 0f, 92f), Quat.Identity), Components = new ComponentState[2] }; ((StubStructures)ctx.Structures).List.Add(b);
            var s = FieldKit.Instruments(ctx); TestWorld.Run(ctx, 3, s); Assert.That(s.Cameras[0].Live); b.Components[1].Status = ComponentStatus.Detached; b.Components[1].LastEvent = ctx.Events.Add(new SimEvent { Type = SimEventType.ComponentDetached }); TestWorld.Run(ctx, 2, s); var e = Only(ctx, SimEventType.CameraFeedLost); Assert.That(e.Cause, Is.EqualTo(CauseKind.LossOfSupport)); Assert.That(e.CauseId, Is.EqualTo(b.Components[1].LastEvent)); Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.StructureComponent, 1, 1)));
        }

        // ---------------------------------------------------------------- rules every system keeps

        [Test] public void LoadingInTheMiddleOfAPassContinuesExactly()
        {
            SimContext Make(out InstrumentSystem s) { var ctx = FieldKit.World(21); Approach(ctx, 85f, 40f, 30f); ctx.District.Cameras = Tower().District.Cameras; s = FieldKit.Instruments(ctx); return ctx; }
            foreach (double at in new[] { 12.35, 29.8, 33.0 })
            {
                var ctx = Make(out var one); FieldKit.Deploy(one); ((StubPlayer)ctx.Player).State.Held = HeldItem.Anemometer; ((StubPlayer)ctx.Player).State.Position = new Vec3(30f, 0f, 900f); TestWorld.Run(ctx, at, one); string saved = FieldKit.Json(one); var log = new List<SimEvent>(); for (int i = 0; i < ctx.Events.Count; i++) log.Add(ctx.Events[i]);
                var other = Make(out var two); ((EventLog)other.Events).Restore(log); other.Tick = ctx.Tick; other.Time = ctx.Time; ((StubPlayer)other.Player).State.Held = HeldItem.Anemometer; ((StubPlayer)other.Player).State.Position = new Vec3(30f, 0f, 900f); FieldKit.Truck(other).SlotItems[0] = -1; two.Load(SaveNode.Parse(saved)); Assert.That(FieldKit.Json(two), Is.EqualTo(saved), "loading and saving again changes nothing"); TestWorld.Run(ctx, 20, one); TestWorld.Run(other, 20, two); Assert.That(FieldKit.Json(two), Is.EqualTo(FieldKit.Json(one)), $"diverged after loading at {at} s"); Assert.That(other.Events.Count, Is.EqualTo(ctx.Events.Count));
            }
        }

        [Test] public void TheSameSeedGivesTheSameReadings()
        {
            string Go(ulong seed) { var ctx = FieldKit.World(seed); Approach(ctx, 60f, 60f, 15f); var s = FieldKit.Instruments(ctx); FieldKit.Deploy(s); TestWorld.Run(ctx, 25, s); return FieldKit.Json(s); } Assert.That(Go(4), Is.EqualTo(Go(4))); Assert.That(Go(4), Is.Not.EqualTo(Go(5)));
        }

        [Test] public void NothingBreaksWhenNeighboursAreMissing()
        {
            var ctx = FieldKit.World(); ctx.Vortices = null; ctx.Vehicles = null; ctx.Player = null; ctx.Structures = null; ctx.Debris = null; ctx.Power = null; ctx.Fire = null; ctx.Lightning = null; ctx.Comms = null; ctx.Crops = null; ctx.Ground = null; ctx.Roads = null; ctx.Collision = null; ctx.District.Cameras = Tower().District.Cameras; FieldKit.Wind(ctx, 90f, 3f); var s = FieldKit.Instruments(ctx); Assert.That(s.Probes.Count, Is.EqualTo(2)); s.PickUp(1, Me); Assert.That(s.Place(1, FieldKit.Spot, 0f, Me)); TestWorld.Run(ctx, 20, s); Assert.That(s.Probes[0].Pose.Position.IsFinite); s.ReadHandheld(Vec3.Zero); FieldKit.Json(s);
            var empty = TestWorld.Create(); empty.District = null; empty.Weather = null; empty.Terrain = null; var e = FieldKit.Instruments(empty); TestWorld.Run(empty, 1, e); Assert.That(e.Probes, Is.Empty); Assert.That(e.Cameras, Is.Empty); Assert.That(e.CanPlace(1, Vec3.Zero, out string why), Is.False); Assert.That(why, Is.Not.Empty);
        }

#if PS_STANDALONE_TESTS
        [Test] public void MeasuringDoesNotAllocateAndCostsLittle()
        {
            var ctx = FieldKit.World(); FieldKit.Wind(ctx, 32f, 2f); ctx.District.Cameras = Tower().District.Cameras; ((StubPlayer)ctx.Player).State.Held = HeldItem.Anemometer; var s = FieldKit.Instruments(ctx); FieldKit.Deploy(s, 1); FieldKit.Deploy(s, 2, FieldKit.Spot + new Vec3(300f, 0f, 0f)); s.Place(2, FieldKit.Spot + new Vec3(8f, 0f, 0f), 0f, Me); TestWorld.Run(ctx, 20, s); Assert.That(s.Probes.All(p => p.Status == ProbeStatus.Deployed));
            long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 1800; i++) { ctx.Tick++; ctx.Time = ctx.Tick / 60.0; s.Tick(ctx.Time, SimConstants.TickDt); s.CheckPlacement(1, FieldKit.Spot); } Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0), "bytes in thirty seconds of ticks");
        }
#endif
    }
}
