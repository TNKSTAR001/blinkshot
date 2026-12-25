using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One part of the simulation. Implementations have a parameterless constructor, keep no static mutable state, and only talk to
    /// other systems through SimContext. Tick runs at SimConstants.TickRate; a system that needs a slower rate counts ticks itself
    /// and offsets by a fixed phase so work spreads out.
    /// </summary>
    public interface ISimSystem
    {
        string Name { get; }
        void Init(SimContext ctx);
        void Tick(double time, float dt);
        /// <summary>Complete state: Load(Save()) then continuing must match an uninterrupted run.</summary>
        void Save(SaveNode node);
        void Load(SaveNode node);
    }

    [Serializable]
    public sealed class ScenarioOptions
    {
        public bool VehicleDamage = true, PlayerInjury = true, InfiniteFuel = false, Traffic = false, AssistedDriving = true; public float EarningsMultiplier = 1f;
        /// <summary>True when any option makes the run easier; results are filed separately from standard records.</summary>
        public bool Assisted => !VehicleDamage || !PlayerInjury || InfiniteFuel || EarningsMultiplier > 1f;
        public string TornadoProfile = "natural";   // "natural", "multiple-vortex", "satellite", "horizontal", "gap", "elevated", "none"
    }

    /// <summary>Starting conditions. Describes the environment and the storm at t = 0; it never lists tornado positions or damage.</summary>
    [Serializable]
    public sealed class ScenarioDef
    {
        public string Id, Title, Subtitle, DistrictId, MissionId; public ulong Seed;
        /// <summary>Local clock at t = 0 in seconds after midnight.</summary>
        public double StartClock; public double MaxDuration;
        public EnvironmentDef Environment = new EnvironmentDef(); public StormSeedDef[] Storms = Array.Empty<StormSeedDef>();
        public float SoilMoisture, RiverStage; public ScenarioOptions Options = new ScenarioOptions();
    }
    /// <summary>Forecast ingredients the sounding is built from.</summary>
    [Serializable]
    public sealed class EnvironmentDef
    {
        public float SurfaceTemperature = 28.5f, SurfaceDewpoint = 20.5f, SurfacePressure = 96000f, CapTemperature = 13f, CapHeight = 1500f, LapseRate = 8f, TropopauseHeight = 12200f;
        /// <summary>Hodograph control points: height m, from-direction deg, speed m/s triples.</summary>
        public float[] Hodograph = Array.Empty<float>(); public float Gustiness = 0.18f;
    }
    [Serializable]
    public sealed class StormSeedDef
    {
        public Vec2 Position; public Vec2 Motion; public StormMode Mode = StormMode.Classic; public float Age, Intensity = 0.6f, Lifetime = 4800f, UpdraftRadius = 2600f; public uint Seed;
        /// <summary>Seconds until the storm's own cycle is likely to reach its low-level rotation peak, before seeded variation. Genesis still has to succeed.</summary>
        public float CyclePeak = 480f;
    }

    /// <summary>Wiring for one session. SimWorld fills every property before Init; tests may leave unused ones null.</summary>
    public sealed class SimContext
    {
        public ScenarioDef Scenario; public DistrictDef District;
        public int Tick; public double Time;
        /// <summary>Local clock in seconds after midnight.</summary>
        public double Clock => Scenario.StartClock + Time;
        public IEventLog Events; public PlayerCommand Command;
        public ITerrain Terrain; public ICollisionWorld Collision; public IGround Ground; public IRoads Roads;
        public IWeather Weather; public IVortices Vortices; public ICrops Crops; public IVehicles Vehicles; public IPlayer Player; public IStructures Structures;
        public IDebris Debris; public IPower Power; public ILightning Lightning; public IFire Fire; public IRadar Radar; public IInstruments Instruments; public IPhotos Photos;
        public IComms Comms; public IResidents Residents; public IMission Mission; public IRecorder Recorder;
        /// <summary>Independent random stream. Ask once in Init, keep the instance, save and restore its State.</summary>
        public SimRandom Rng(string stream) => SimRandom.ForStream(Scenario.Seed, stream);
        /// <summary>Atmosphere at a ground-relative point using the terrain below it.</summary>
        public AtmosphereSample SampleAt(in Vec3 p) => Weather.SampleAtmosphere(p, Math.Max(0f, p.Y - Terrain.Height(p.X, p.Z)), Time);
    }

    /// <summary>Solar position from the district's calendar. Azimuth is a compass bearing.</summary>
    public static class SolarPosition
    {
        public static void Compute(DistrictDef d, double clockSeconds, out float azimuth, out float elevation)
        {
            float decl = 23.44f * MathX.Deg2Rad * MathF.Sin(MathX.TwoPi * (284 + d.DayOfYear) / 365f), lat = d.Latitude * MathX.Deg2Rad;
            float hour = (float)(clockSeconds / 3600.0 - d.SolarNoon) * 15f * MathX.Deg2Rad;
            float se = MathF.Sin(lat) * MathF.Sin(decl) + MathF.Cos(lat) * MathF.Cos(decl) * MathF.Cos(hour); elevation = MathF.Asin(MathX.Clamp(se, -1f, 1f));
            float east = -MathF.Cos(decl) * MathF.Sin(hour), north = MathF.Sin(decl) * MathF.Cos(lat) - MathF.Cos(decl) * MathF.Sin(lat) * MathF.Cos(hour);
            azimuth = MathX.WrapTwoPi(MathF.Atan2(east, north));
        }
        /// <summary>Unit vector from the ground toward the sun.</summary>
        public static Vec3 Direction(DistrictDef d, double clockSeconds)
        {
            Compute(d, clockSeconds, out float az, out float el); float c = MathF.Cos(el); return new Vec3(c * MathF.Sin(az), MathF.Sin(el), c * MathF.Cos(az));
        }
    }
}
