using System;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>
    /// A hand-made supercell that drives the vortex system without the weather module: rotation near the ground builds over a few
    /// minutes, outflow wraps round it, the old centre falls back to the left rear and a new one tightens ahead of it. Magnitudes
    /// follow what the storm model produces. Nothing in here mentions a tornado; whether one forms is up to the system under test.
    /// </summary>
    public sealed class StormCycle : StubSystem
    {
        public readonly SimContext Ctx; public readonly StubWeather Weather; public readonly VortexSystem Vortices; public readonly int CellId;
        public Vec2 Start = new Vec2(-6290f, -745f), Motion = MathX.FromBearing(75f * MathX.Deg2Rad) * 13f;
        /// <summary>Low-level vorticity (1/s) and mesocyclone wind (m/s) at the height of the cycle.</summary>
        public float PeakVorticity = 0.024f, PeakVmax = 29f;
        /// <summary>Seconds at which rotation starts to build, is fully developed, and is cut off by outflow; and when the next centre starts.</summary>
        public float Builds = 40f, Peaks = 210f, Occludes = 430f, NextBuilds = 640f;
        public float RfdCooling = 2.6f, BaseHeight = 980f, WallCloud = 1f, Hook = 0.8f; public bool Cyclic = true;
        /// <summary>Dew-point depression of rain-cooled air behind the storm and of the inflow ahead of it, K.</summary>
        public float RearDepression = 3f, InflowDepression = 8f;
        /// <summary>Scales the wind aloft; 0 gives still air.</summary>
        public float Shear = 1f;

        public StormCycle(SimContext ctx, int cellId = 1)
        {
            Ctx = ctx; CellId = cellId; Weather = (StubWeather)ctx.Weather; Vortices = ctx.Vortices as VortexSystem ?? new VortexSystem(); ctx.Vortices = Vortices; Weather.Vortices = Vortices; if (Weather.WindFunc == null) Weather.WindFunc = Wind; if (Weather.SampleFunc == null) Weather.SampleFunc = Air; Weather.CellList.Add(State(0));
        }
        public static StormCycle Create(ulong seed, string profile = "natural")
        {
            SimContext ctx = TestWorld.Create(seed); ctx.Scenario.Options.TornadoProfile = profile; var s = new StormCycle(ctx); s.Vortices.Init(ctx); return s;
        }
        /// <summary>Runs storm and vortices together.</summary>
        public void Run(double seconds, Action eachTick = null) => TestWorld.Run(Ctx, seconds, eachTick, this, Vortices);

        public override void Tick(double time, float dt)
        {
            for (int i = 0; i < Weather.CellList.Count; i++) if (Weather.CellList[i].Id == CellId) { Weather.CellList[i] = State(time); return; }
        }

        public StormCellState State(double time)
        {
            float t = (float)time, build = MathX.SmootherStep(Builds, Peaks, t), cut = MathX.SmoothStep(Occludes, Occludes + 130f, t), again = Cyclic ? MathX.SmootherStep(NextBuilds, NextBuilds + 170f, t) : 0f;
            // the low-level centre falls back to the left rear while it is being cut off, then the storm turns to a new centre ahead
            float swap = Cyclic ? MathX.SmoothStep(Occludes + 150f, Occludes + 260f, t) : 0f, hold = build * (1f - cut) + again; bool occluding = t > Occludes && (!Cyclic || t < Occludes + 170f); Vec2 right = MathX.FromBearing(165f * MathX.Deg2Rad), rear = MathX.FromBearing(293f * MathX.Deg2Rad);
            var c = new StormCellState
            {
                Id = CellId, Seed = 77, Mode = StormMode.Classic, Phase = occluding ? StormPhase.Occluding : hold > 0.5f ? StormPhase.WallCloud : StormPhase.Mesocyclone, Age = 3000f + t, Position = Start + Motion * t, Motion = Motion, Intensity = 0.9f, BaseHeight = BaseHeight, TopHeight = 14000f,
                UpdraftRadius = 2600f, UpdraftSpeed = 48f, Tilt = new Vec2(0.18f, 0.08f), MesoOffset = right * 700f + rear * (1350f * cut * (1f - swap)), MesoRadius = MathX.Lerp(2300f, 1250f, hold), MesoVmax = MathX.Lerp(15f, PeakVmax, hold), LowLevelVorticity = MathX.Lerp(0.0034f, PeakVorticity, hold),
                WallCloudDepth = 130f + 200f * hold, WallCloudRadius = 800f, WallCloudOpacity = WallCloud * MathX.SmoothStep(0.25f, 0.6f, hold), InflowSpeed = 18f, InflowBearing = 140f * MathX.Deg2Rad, RfdStrength = MathX.Lerp(0.2f, 0.85f, build), RfdSpeed = 24f, RfdBearing = 120f * MathX.Deg2Rad, RfdRadius = 1500f, RfdCooling = RfdCooling, HookStrength = Hook * hold, HookWrap = MathX.Lerp(125f, 235f, build) * MathX.Deg2Rad, GustFrontRadius = 6000f, GustFrontSpeed = 14f
            };
            c.WallCloudOffset = c.MesoOffset; return c;
        }

        /// <summary>Rain-cooled and nearly saturated to the west and south-west of the low-level centre, warm and drier in the inflow.</summary>
        public AtmosphereSample Air(Vec3 p, float h, double t)
        {
            Vec2 d = new Vec2(p.X, p.Z) - Weather.CellList[0].MesoCenter; float rear = MathX.SmoothStep(-150f, 350f, -(d.X * 0.8f + d.Y * 0.6f)), depression = MathX.Lerp(InflowDepression, RearDepression, rear), temperature = MathX.Lerp(27f, 24.5f, rear);
            var inf = VortexInfluence.None; Vortices.Accumulate(p, h, t, ref inf); float hydro = 96000f - SimConstants.RhoSurface * SimConstants.Gravity * h;
            return new AtmosphereSample { Wind = Wind(p, h, t) * inf.BackgroundWeight + inf.Wind, Pressure = hydro - inf.PressureDeficit, PressureDeficit = inf.PressureDeficit, Temperature = temperature, Dewpoint = temperature - depression, Density = SimConstants.RhoSurface, Dust = inf.Dust, DebrisLoad = inf.DebrisLoad, CloudWater = inf.CloudWater, Turbulence = inf.Turbulence, DominantVortex = inf.Dominant, VortexSpeed = inf.DominantSpeed };
        }

        /// <summary>Veering, strengthening wind of a tornado day: south-east at the ground, south-west and three times as strong at 3 km.</summary>
        public Vec3 Wind(Vec3 p, float h, double t)
        {
            float k = MathX.Saturate(h / 3000f), from = MathX.Lerp(150f, 228f, MathF.Sqrt(k)), speed = MathX.Lerp(9f, 24f, k) * MathX.Saturate(MathF.Log(MathF.Max(h, 0.3f) / 0.03f + 1f) / 5.8f) * Shear; Vec2 w = MathX.WindVector(from, speed); return new Vec3(w.X, 0f, w.Y);
        }
    }
}
