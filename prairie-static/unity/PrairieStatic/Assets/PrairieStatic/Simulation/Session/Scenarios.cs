using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The evenings the game ships with. A scenario is a place, a clock, the air and the storms that exist when the clock starts. What comes of them is worked out while the game runs:
    /// there is no tornado, no damage and no ending in here.
    /// </summary>
    public static class Scenarios
    {
        public const string BridgeAtDusk = "bridge_at_dusk", QuietEvening = "quiet_evening", WindLab = "wind_lab", StrikeLab = "strike_lab";
        public const string Default = BridgeAtDusk;
        /// <summary>6:34 p.m. The sun is five degrees up.</summary>
        public const double DuskClock = 18 * 3600 + 34 * 60;

        /// <summary>In the order they are offered. The labs are demonstrations: they have no MissionId, so they pay nothing and are not kept.</summary>
        public static readonly IReadOnlyList<string> Ids = new[] { BridgeAtDusk, QuietEvening, WindLab, StrikeLab };
        public static bool IsLab(string id) => id == WindLab || id == StrikeLab;

        /// <summary>A fresh description the caller may change, or null when there is no such scenario.</summary>
        public static ScenarioDef Create(string id)
        {
            switch (id) { case BridgeAtDusk: return Bridge(); case QuietEvening: return Quiet(); case WindLab: return Wind(); case StrikeLab: return Strike(); default: return null; }
        }

        /// <summary>
        /// A classic supercell nine kilometres out with a normal life ahead of it. Rotation peaks when the storm's own cycle gets there, about seven and a half minutes in with this seed's luck; other seeds
        /// miss, fade or go another way. The air is the default sounding, which is tuned for a day like this.
        /// </summary>
        static ScenarioDef Bridge() => new ScenarioDef
        {
            Id = BridgeAtDusk, Title = "The Bridge at Dusk", Subtitle = "Calloway County, 6:34 p.m. One storm, one road over the river.", DistrictId = "bridge_at_dusk", MissionId = BridgeAtDusk, Seed = 1406, StartClock = DuskClock, MaxDuration = 900,
            Storms = new[] { new StormSeedDef { Position = new Vec2(-6290f, -745f), Motion = MathX.FromBearing(75f * MathX.Deg2Rad) * 13f, Mode = StormMode.Classic, Age = 2700f, Intensity = 0.78f, Lifetime = 7800f, UpdraftRadius = 2600f, Seed = 14, CyclePeak = 450f } },
            // It rained upstream all afternoon: the river is up and rising, the fields are damp but not mud.
            SoilMoisture = 0.38f, RiverStage = 0.55f
        };

        /// <summary>
        /// The same valley under a strong cap with little shear. One tower tries at the start and gives up. An evening for instruments and pictures: storm chasing is mostly days like this, and they pay too.
        /// </summary>
        static ScenarioDef Quiet() => new ScenarioDef
        {
            Id = QuietEvening, Title = "Quiet Evening", Subtitle = "Calloway County, 6:34 p.m. The cap is holding.", DistrictId = "bridge_at_dusk", MissionId = QuietEvening, Seed = 220, StartClock = DuskClock, MaxDuration = 900,
            Environment = new EnvironmentDef
            {
                SurfaceTemperature = 27f, SurfaceDewpoint = 13.5f, CapTemperature = 17.5f, CapHeight = 1700f, LapseRate = 6.8f, Gustiness = 0.14f,
                Hodograph = new[] { 10f, 170f, 4.5f, 500f, 180f, 7f, 1000f, 195f, 7.5f, 3000f, 230f, 8f, 6000f, 250f, 10f, 9000f, 255f, 13f, 12000f, 260f, 15f }
            },
            Storms = new[] { new StormSeedDef { Position = new Vec2(-14500f, 6200f), Motion = new Vec2(4.5f, 1.8f), Mode = StormMode.Multicell, Age = 1500f, Intensity = 0.22f, Lifetime = 1700f, UpdraftRadius = 1500f, Seed = 3, CyclePeak = 3600f } },
            SoilMoisture = 0.24f, RiverStage = 0.05f, Options = new ScenarioOptions { TornadoProfile = "none" }
        };

        /// <summary>
        /// Two houses from the same drawings in still air on level ground. The lab weakens the garage door of one and asks the vortex system for a wide circulation that passes both at the same distance.
        /// No gusts, so that the door is the only difference.
        /// </summary>
        static ScenarioDef Wind() => new ScenarioDef
        {
            Id = WindLab, Title = "Two Houses", Subtitle = "Test range. Same wind, one garage door different.", DistrictId = "test_range", MissionId = null, Seed = 2012, StartClock = 17 * 3600 + 20 * 60, MaxDuration = 420,
            Environment = new EnvironmentDef { SurfaceTemperature = 25f, SurfaceDewpoint = 16f, Gustiness = 0f, Hodograph = new[] { 10f, 200f, 3f, 1000f, 220f, 6f, 6000f, 250f, 12f, 12000f, 260f, 18f } }, SoilMoisture = 0.2f
        };

        /// <summary>One stroke of lightning three times over: on dry grass, on soaked grass and on a shed that keeps its contents dry.</summary>
        static ScenarioDef Strike() => new ScenarioDef
        {
            Id = StrikeLab, Title = "One Strike, Three Places", Subtitle = "Test range. Dry grass, wet grass, a dry roof.", DistrictId = "test_range", MissionId = null, Seed = 77, StartClock = 17 * 3600 + 20 * 60, MaxDuration = 420,
            Environment = new EnvironmentDef { SurfaceTemperature = 31f, SurfaceDewpoint = 9f, Gustiness = 0.12f, Hodograph = new[] { 10f, 225f, 6f, 1000f, 235f, 9f, 6000f, 250f, 14f, 12000f, 260f, 20f } }, SoilMoisture = 0.12f
        };
    }
}
