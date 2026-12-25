using System;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>
    /// A supercell written down as a formula, for looking at with a radar: forward-flank core with hail, a hook curling round the mesocyclone, a dry
    /// inflow notch, rear-flank outflow behind a gust front, and a tornado at the tip of the hook. Every part can be switched off or resized.
    /// </summary>
    public sealed class ScriptedStorm
    {
        /// <summary>Mesocyclone centre at t = 0 and storm motion, (east, north).</summary>
        public Vec2 Start = new Vec2(-3000f, 0f), Motion = MathX.FromBearing(75f * MathX.Deg2Rad) * 13f;
        public float RainScale = 1f, HailSize = 45f, MesoVmax = 20f, MesoRadius = 1900f, RfdSpeed = 24f;
        /// <summary>Tornado relative to the mesocyclone, its peak wind, core radius, depth and lofted debris at the ground, g/m3.</summary>
        public Vec2 TornadoOffset = new Vec2(350f, -550f); public float Vmax = 75f, Core = 80f, Alpha = 0.75f, Depth = 2500f, DebrisLoad = 6f; public uint Seed = 11;
        public int VortexId = 1;

        public Vec2 Meso(double t) => Start + Motion * (float)t;
        public Vec2 Tornado(double t) => Meso(t) + TornadoOffset;

        public AtmosphereSample Sample(Vec3 p, float agl, double t)
        {
            Vec2 m = p.XZ - Meso(t); float r = m.Length, bearing = MathX.Bearing(m); var a = new AtmosphereSample { Temperature = 26f, Dewpoint = 19f, Density = 1.1f, Pressure = 96000f - 10.8f * agl, Turbulence = 1.2f };

            // ---- wind: veering environment, outflow behind a gust front, then the two rotations
            Vec2 env = Vec2.Lerp(MathX.WindVector(152f, 9f), MathX.WindVector(238f, 27f), MathX.SmoothStep(0f, 3500f, agl)); env += new Vec2(SimNoise.Perlin3(p.X / 260f, p.Z / 260f, agl / 200f + (float)t / 20f, Seed), SimNoise.Perlin3(p.X / 260f, p.Z / 260f, agl / 200f - (float)t / 20f, Seed + 5u)) * 2.2f;
            float around = MathX.WrapTwoPi(345f * MathX.Deg2Rad - bearing), behind = 1f - MathX.SmoothStep(3.6f, 4.3f, around), front = MathX.Lerp(4200f, 2300f, MathX.Saturate(around / 3.7f)), rfd = behind * (1f - MathX.SmoothStep(front - 250f, front + 250f, r)) * MathX.SmoothStep(500f, 1500f, r);
            Vec2 wind = Vec2.Lerp(env, MathX.WindVector(292f, RfdSpeed), rfd); a.Turbulence += 2.2f * rfd;
            float mt = r < MesoRadius ? r / MesoRadius : MathF.Pow(r / MesoRadius, -1.1f); if (r > 1f) wind += new Vec2(-m.Y, m.X) / r * (MesoVmax * mt);
            Vec2 d = p.XZ - Tornado(t); float dist = d.Length, x = dist / Core, f = x < 1f ? x : MathF.Pow(x, -Alpha) * (1f - MathX.SmoothStep(1500f, 2500f, dist)), up = 1f - MathX.SmoothStep(0.8f * Depth, 1.2f * Depth, agl), vt = Vmax * f * up;
            if (Vmax > 0f && dist > 0.5f) { float w = MathX.Saturate(f) * up; wind = wind * (1f - w) + Motion * w + new Vec2(-d.Y, d.X) / dist * vt - d / dist * (0.25f * vt * MathF.Exp(-agl / 150f)); a.PressureDeficit = 1.1f * Vmax * Vmax * up * (x < 1f ? 1f - 0.5f * x * x : 0.5f / (x * x)); if (vt > 3f) { a.DominantVortex = VortexId; a.VortexSpeed = vt; } }
            a.Wind = new Vec3(wind.X, 0.25f * vt, wind.Y); a.Pressure -= a.PressureDeficit;

            // ---- rain: core with a sharp southern edge, then the hook
            Vec2 c = m - new Vec2(6300f, 6200f), axis = MathX.FromBearing(58f * MathX.Deg2Rad); float along = Vec2.Dot(c, axis), across = Vec2.Cross(axis, c); float q = MathF.Sqrt(MathX.Sq(along / 9500f) + MathX.Sq(across / (across < 0f ? 3600f : 5400f)));
            float grain = 0.75f + 0.55f * SimNoise.Fbm2(p.X / 900f + agl / 700f, p.Z / 900f, 3, Seed + 9u), core = MathX.SmoothStep(1.1f, 0.2f, q); a.RainRate = 105f * core * core * MathF.Max(0.1f, grain);
            float turn = MathX.Saturate(around / 3.75f), reach = MathX.Lerp(3400f, 750f, MathF.Pow(turn, 0.75f)), thick = MathX.Lerp(850f, 330f, turn), hook = MathF.Exp(-MathX.Sq((r - reach) / thick)) * (around < 3.75f ? 1f : MathF.Exp(-MathX.Sq((around - 3.75f) / 0.35f)));
            a.RainRate = (a.RainRate + MathX.Lerp(70f, 26f, turn) * hook * MathF.Max(0.15f, grain)) * RainScale; if (a.RainRate < 0.02f) a.RainRate = 0f;
            Vec2 h = m - new Vec2(2900f, 4700f); float hail = MathF.Exp(-h.SqrLength / (1700f * 1700f)); if (HailSize > 0f && hail > 0.1f) { a.HailRate = 16f * hail * RainScale; a.HailSize = HailSize * MathF.Sqrt(hail); }
            if (DebrisLoad > 0f && Vmax > 0f) { a.DebrisLoad = DebrisLoad * MathF.Exp(-MathX.Sq(dist / 320f)) * MathF.Exp(-agl / 700f); a.Dust = 1.5f * MathF.Exp(-MathX.Sq(dist / 600f)) * MathF.Exp(-agl / 400f); }
            return a;
        }

        /// <summary>Points a stub weather system at this storm and gives it one matching cell.</summary>
        public ScriptedStorm Drive(StubWeather w, bool withCell = false)
        {
            w.SampleFunc = Sample; w.WindFunc = (p, h, t) => Sample(p, h, t).Wind;
            if (withCell) { w.CellList.Clear(); w.CellList.Add(new StormCellState { Id = 1, Position = Start, Motion = Motion, MesoVmax = MesoVmax, MesoRadius = MesoRadius, BaseHeight = 1000f, TopHeight = 14000f, UpdraftRadius = 2600f, Intensity = 1f, Phase = StormPhase.Tornadic, WallCloudRadius = 900f, WallCloudDepth = 250f, WallCloudOpacity = 0.8f }); }
            return this;
        }

        /// <summary>The district's fixed radar: 17 km west-south-west of the crossroads.</summary>
        public static RadarSiteDef Kvsp(int rays = 360, float gate = 250f, float range = 60000f) => new RadarSiteDef { Id = 1, Code = "KVSP", Name = "Vesper", Position = new Vec3(-14500f, 0f, -9200f), AntennaHeight = 20f, BeamWidth = 0.95f, GateSpacing = gate, MaxRange = range, Nyquist = 28f, SecondsPerTilt = 14f, Tilts = new[] { 0.5f }, RaysPerScan = rays };
    }
}
