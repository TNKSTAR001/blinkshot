using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Small impeller meter held at arm's length. Whoever holds it is part of the measurement: with their back to the wind their own body shelters it, and inside a cab
    /// or a house it measures almost nothing. It remembers three seconds, like the ones people carry.
    /// </summary>
    internal sealed class HandMeter
    {
        readonly SimContext _ctx; readonly SimRandom _rng; readonly SensorHead _head; readonly uint _seed; bool _held; float _cover = 1f;
        public HandMeter(SimContext ctx) { _ctx = ctx; _rng = ctx.Rng("Instruments.Hand"); _head = new SensorHead(SensorSpec.Hand(), _rng); _seed = _rng.NextUInt(); }

        public void Tick(double time, int tick)
        {
            PlayerState p = _ctx.Player?.State; if (p == null || p.Held != HeldItem.Anemometer || _ctx.Weather == null) { _held = false; return; } if (!_held) { _held = true; _head.Restart(); } if (tick % (SimConstants.TickRate / SensorHead.Rate) != 0) return;
            Vec3 at = _ctx.Player.EyePosition; AtmosphereSample air = _ctx.Weather.SampleAtmosphere(at, Above(at), time); _cover = Cover(p, at, air.Wind); _head.Sample(air, air.Wind.XZ * _cover - p.Velocity.XZ, Vec2.Zero, time, _rng);
        }

        float Above(in Vec3 p) => MathF.Max(0.3f, _ctx.Terrain != null ? p.Y - _ctx.Terrain.Height(p.X, p.Z) : p.Y);

        float Cover(PlayerState p, in Vec3 at, in Vec3 wind)
        {
            if (p.Mode == PlayerMode.Driving || p.Mode == PlayerMode.Passenger || p.Sheltered || _ctx.Structures != null && _ctx.Structures.IsSheltered(at, out _, out _)) return 0.08f;
            float s = wind.XZ.Length, back = s > 0.3f ? Vec2.Dot(wind.XZ / s, MathX.FromBearing(p.ViewYaw)) : 0f; return (1f - 0.55f * MathX.SmoothStep(0.2f, 0.95f, back)) * PlacementRules.Wake(_ctx, at, wind.XZ);
        }

        /// <summary>Changes nothing, so it may be asked at any time and from anywhere. Away from the person holding it the answer is a single unfiltered look.</summary>
        public InstrumentSample Read(in Vec3 position)
        {
            if (_held && _ctx.Player != null && (position - _ctx.Player.EyePosition).SqrLength < 9f && _head.Mean3 > 0f) return _head.Read(_ctx.Time, position, _cover < 0.8f ? SampleFlags.Obstructed : SampleFlags.None);
            if (_ctx.Weather == null || !position.IsFinite) return new InstrumentSample { Time = _ctx.Time, Position = position, Flags = SampleFlags.WindSensorFailed | SampleFlags.PressureFailed };
            AtmosphereSample a = _ctx.Weather.SampleAtmosphere(position, Above(position), _ctx.Time); uint now = SimRandom.Combine(_seed, (uint)(int)(_ctx.Time * 2.0)); float speed = a.Wind.XZ.Length, r1 = SimRandom.Value01(now, 1u) + SimRandom.Value01(now, 2u) - 1f, r2 = SimRandom.Value01(now, 3u) + SimRandom.Value01(now, 4u) - 1f;
            speed = MathF.Max(0f, speed * (1f + 0.05f * r1) + 0.8f * a.Turbulence * r2); return new InstrumentSample
            {
                Time = _ctx.Time, Position = position, WindSpeed = speed < 0.6f ? 0f : MathF.Round(speed * 10f) / 10f, Gust = speed < 0.6f ? 0f : MathF.Round((speed + 0.5f * a.Turbulence) * 10f) / 10f, WindFromDeg = MathF.Round(MathX.WindFromDeg(a.Wind) + 8f * r1 + 360f) % 360f,
                Pressure = MathF.Round(a.Pressure * 0.1f) * 10f, Temperature = MathF.Round(a.Temperature * 10f) / 10f, Dewpoint = MathF.Round(a.Dewpoint * 10f) / 10f
            };
        }

        public void Save(SaveNode n) { n.Set("held", _held).Set("cover", _cover).Set("rng", _rng); _head.Save(n.Object("head")); }
        public void Load(SaveNode n) { _held = n.GetBool("held"); _cover = n.GetFloat("cover", 1f); n.GetRandom("rng", _rng); _head.Load(n["head"]); }
    }
}
