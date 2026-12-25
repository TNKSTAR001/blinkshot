using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>A weather system on its own in the test world, with the first chase's storm unless a test asks for another.</summary>
    public sealed class WeatherRig
    {
        /// <summary>The hero viewpoint beside the elevator.</summary>
        public static readonly Vec2 PullOff = new Vec2(62f, 24f);
        /// <summary>A seed whose storm tightens on time and passes north of the pull-off, one whose cold rear-flank air kills it, and one that never finds enough rotation.</summary>
        public const ulong Producer = 12, ColdBust = 24, WeakBust = 31;

        public readonly SimContext Ctx; public readonly WeatherSystem Weather; public readonly EventLog Log;

        public WeatherRig(ulong seed, Action<SimContext> setup = null)
        {
            Ctx = TestWorld.Create(seed); Ctx.Scenario.Storms = new[] { FirstChase((uint)seed) }; setup?.Invoke(Ctx); Log = Ctx.Events as EventLog; Weather = new WeatherSystem(); Ctx.Weather = Weather; Weather.Init(Ctx);
        }
        /// <summary>The storm of the first chase: low-level centre west-south-west of the crossroads, moving 13 m/s toward 075 degrees.</summary>
        public static StormSeedDef FirstChase(uint seed) => new StormSeedDef { Position = new Vec2(-6290f, -745f), Motion = MathX.FromBearing(75f * MathX.Deg2Rad) * 13f, Mode = StormMode.Classic, Age = 2400f, Intensity = 0.62f, Lifetime = 7200f, UpdraftRadius = 2600f, Seed = seed, CyclePeak = 455f };

        public double Time => Ctx.Time;
        public StormCellState Cell => Weather.Cells[0];
        public WeatherRig Run(double seconds, Action eachTick = null) { TestWorld.Run(Ctx, seconds, eachTick, Weather); return this; }
        /// <summary>Same storm on a 10 Hz clock. The storm does not depend on the tick rate (there is a test for that), so long runs need not pay for 60.</summary>
        public WeatherRig RunCoarse(double seconds, Action eachTick = null) => RunAt(10, seconds, eachTick);
        /// <summary>Same storm on a 2 Hz clock, for sweeps over many seeds that only look at the storm. Rain totals are too rough at this rate.</summary>
        public WeatherRig RunSweep(double seconds, Action eachTick = null) => RunAt(2, seconds, eachTick);
        WeatherRig RunAt(int rate, double seconds, Action eachTick)
        {
            int n = (int)Math.Round(seconds * rate); for (int i = 0; i < n; i++) { Ctx.Tick += SimConstants.TickRate / rate; Ctx.Time = Ctx.Tick / (double)SimConstants.TickRate; if (Log != null) { Log.CurrentTick = Ctx.Tick; Log.CurrentTime = Ctx.Time; } Weather.Tick(Ctx.Time, 1f / rate); eachTick?.Invoke(); } return this;
        }
        public WeatherRig RunTo(double time, Action eachTick = null) => Run(time - Ctx.Time, eachTick);
        public Vec3 Wind(float x, float z, float height = 10f) => Weather.SampleWind(new Vec3(x, height, z), height, Ctx.Time);
        public AtmosphereSample Air(float x, float z, float height = 10f) => Weather.SampleAtmosphere(new Vec3(x, height, z), height, Ctx.Time);

        public List<SimEvent> Events(SimEventType type) { var l = new List<SimEvent>(); for (int i = 0; i < Ctx.Events.Count; i++) if (Ctx.Events[i].Type == type) l.Add(Ctx.Events[i]); return l; }

        // Runs that only look at the finished history share one storm per seed.
        static readonly Dictionary<ulong, WeatherRig> Finished = new Dictionary<ulong, WeatherRig>();
        public const double FinishedLength = 1260;
        /// <summary>A storm that has run 21 minutes. Tests may read it, never tick it.</summary>
        public static WeatherRig History(ulong seed) { lock (Finished) { if (!Finished.TryGetValue(seed, out WeatherRig r)) Finished[seed] = r = new WeatherRig(seed).RunCoarse(FinishedLength); return r; } }
        readonly StormCellState[] _one = new StormCellState[1];
        public StormCellState CellAt(double time) { Weather.GetCells(time, _one); return _one[0]; }
        public AtmosphereSample AirAt(Vec2 p, float height, double time) => Weather.SampleAtmosphere(new Vec3(p.X, height, p.Y), height, time);
    }
}
