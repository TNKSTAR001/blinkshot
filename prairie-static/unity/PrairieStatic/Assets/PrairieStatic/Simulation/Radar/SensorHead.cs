using System;

namespace PrairieStatic.Sim
{
    /// <summary>Field equipment as sold, one table per kind of instrument. Spreads are one standard deviation between units of the same model.</summary>
    internal sealed class SensorSpec
    {
        /// <summary>Wind below which the propeller stands still and above which the reading saturates, m/s; calibration spread as a fraction; how far off north it is set up, rad.</summary>
        public readonly float Stall, FullScale, Gain, Aim;
        /// <summary>Share of the wind's dynamic pressure that leaks into the barometer through its port, mean and spread, and the barometer's own offset, Pa.</summary>
        public readonly float Port, PortSpread, Barometer;
        SensorSpec(float stall, float fullScale, float gain, float aimDeg, float port, float portSpread, float barometer) { Stall = stall; FullScale = fullScale; Gain = gain; Aim = aimDeg * MathX.Deg2Rad; Port = port; PortSpread = portSpread; Barometer = barometer; }

        /// <summary>Ground pod: hardened, with a well-made static port because pressure is what it is for.</summary>
        public static SensorSpec Pod() => new SensorSpec(0.6f, 90f, 0.012f, 2.5f, -0.05f, 0.03f, 30f);
        /// <summary>Roof station: good sensors in bad air above a cab.</summary>
        public static SensorSpec Roof() => new SensorSpec(0.8f, 75f, 0.02f, 3f, -0.12f, 0.05f, 50f);
        /// <summary>Handheld: small impeller, direction judged by eye against a compass.</summary>
        public static SensorSpec Hand() => new SensorSpec(0.6f, 60f, 0.03f, 8f, -0.2f, 0.1f, 120f);
        /// <summary>Fixed tower: the best siting of all.</summary>
        public static SensorSpec Tower() => new SensorSpec(0.8f, 100f, 0.01f, 1.5f, -0.03f, 0.02f, 25f);
    }

    /// <summary>
    /// One set of weather sensors: propeller and vane, a barometer behind a static port, a shielded thermometer and a tipping-bucket rain gauge. It is fed the true
    /// air 20 times a second and answers like the real thing: late, slightly off, grainy, and only up to its full scale.
    /// </summary>
    internal sealed class SensorHead
    {
        public const int Rate = 20, GustSamples = 3 * Rate; public const float Step = 1f / Rate;
        /// <summary>Metres of air that pass before the propeller, or the vane, has followed 63 % of a change. A light wind is therefore tracked slowly and a strong one at once.</summary>
        const float PropellerRun = 2.7f, VaneRun = 1.3f;
        /// <summary>Size of the eddies that go by a sensor near the ground, m. An unresolved gust lasts as long as one takes to pass.</summary>
        const float EddySize = 15f;
        /// <summary>Lags in still air, s: barometer tubing, thermometer in its shield (less in wind), humidity element. Rain that fills the gauge once, mm.</summary>
        const float BarometerLag = 0.25f, ThermometerLag = 25f, HumidityLag = 30f, Bucket = 0.2f;

        readonly SensorSpec _spec; readonly float[] _east = new float[GustSamples], _north = new float[GustSamples], _speed = new float[GustSamples], _maxima = new float[30];
        float _gain, _aim, _offset, _port, _thermo, _hygro, _along, _across, _propeller, _pressure, _temperature, _dewpoint, _water, _rain; Vec2 _vane = new Vec2(0f, 1f); double _tipped; int _cursor, _filled, _clock; bool _clipped, _started;

        /// <summary>True air movement past the sensor at the last sample, small gusts included. Loads use this, readings never do.</summary>
        public Vec2 Flow { get; private set; }
        /// <summary>Unrounded running means over 3 s and 1 s, m/s, the direction of the 3 s mean, and the highest 3 s mean of the last half minute.</summary>
        public float Mean3 { get; private set; } public float Mean1 { get; private set; } public float FromDeg { get; private set; } public float RecentGust { get; private set; }
        public float Pressure => MathF.Round((_pressure + _offset) * 0.1f) * 10f;
        /// <summary>A gust is a 3 s mean, so nothing counts as one until 3 s have been measured.</summary>
        public bool Ready => _filled >= GustSamples;

        public SensorHead(SensorSpec spec, SimRandom rng)
        {
            _spec = spec; _gain = spec.Gain * Bounded(rng); _aim = spec.Aim * Bounded(rng); _offset = spec.Barometer * Bounded(rng); _port = spec.Port + spec.PortSpread * Bounded(rng); _thermo = 0.2f * Bounded(rng); _hygro = 0.5f * Bounded(rng);
        }
        /// <summary>Units outside 2.5 standard deviations do not leave the factory.</summary>
        static float Bounded(SimRandom rng) => MathX.Clamp(rng.Gaussian(), -2.5f, 2.5f);

        /// <summary>Someone set it up again, so it points a slightly different way.</summary>
        public void Align(SimRandom rng, float scale = 1f) => _aim = _spec.Aim * scale * Bounded(rng);
        public void Restart() { _filled = _cursor = _clock = 0; _started = false; _along = _across = 0f; _clipped = false; Mean3 = Mean1 = RecentGust = 0f; Array.Clear(_maxima, 0, _maxima.Length); }

        /// <param name="relative">Air past the sensor, m/s (east, north).</param><param name="addBack">Movement of the sensor that its electronics add to the result; zero when it stands still.</param>
        public void Sample(in AtmosphereSample air, Vec2 relative, Vec2 addBack, double time, SimRandom rng)
        {
            // Gusts too small for the weather model to resolve: their strength is known, so they are drawn here with that strength.
            float v = relative.Length, keep = MathF.Exp(-Step / MathX.Clamp(EddySize / MathF.Max(v, 1f), 0.15f, 8f)), kick = MathF.Max(0f, air.Turbulence) * MathF.Sqrt(1f - keep * keep);
            _along = _along * keep + kick * rng.Gaussian(); _across = _across * keep + 0.75f * kick * rng.Gaussian(); Vec2 way = v > 0.1f ? relative / v : _vane.Normalized; Flow = relative + way * _along + way.Perp * _across; float s = Flow.Length;
            if (!_started) { _started = true; _propeller = s; if (s > 0.3f) _vane = Flow / s; _pressure = air.Pressure; _temperature = air.Temperature; _dewpoint = air.Dewpoint; _water = _rain = 0f; _tipped = time; }

            _propeller += ((s < _spec.Stall ? 0f : s) - _propeller) * MathX.Approach(Step, PropellerRun / MathF.Max(s, 0.5f)); if (s > 0.3f) _vane += (Flow / s - _vane) * MathX.Approach(Step, VaneRun / s);
            float raw = _propeller < 0.5f * _spec.Stall ? 0f : MathF.Max(0f, _propeller * (1f + _gain) + rng.Gaussian() * (0.15f + 0.006f * _propeller)); _clipped = raw > _spec.FullScale; if (_clipped) raw = _spec.FullScale;
            float a = _aim + 0.03f * rng.Gaussian(), ca = MathF.Cos(a), sa = MathF.Sin(a); Vec2 d = _vane.Normalized; var wind = new Vec2(d.X * ca + d.Y * sa, d.Y * ca - d.X * sa) * raw + addBack;
            _east[_cursor] = wind.X; _north[_cursor] = wind.Y; _speed[_cursor] = wind.Length; _cursor = (_cursor + 1) % GustSamples; if (_filled < GustSamples) _filled++; Average();

            // Wind across the port raises or lowers what the barometer feels. This is why every probe trace shows small dips in gusts.
            float q = 0.5f * air.Density * s * s; _pressure += (air.Pressure + _port * q + 5f * rng.Gaussian() - _pressure) * MathX.Approach(Step, BarometerLag);
            _temperature += (air.Temperature - _temperature) * MathX.Approach(Step, MathX.Clamp(ThermometerLag * MathF.Sqrt(5f / MathF.Max(s, 1f)), 6f, 50f)); _dewpoint += (air.Dewpoint - _dewpoint) * MathX.Approach(Step, HumidityLag);
            // Drops are carried past the gauge in strong wind: it catches about 80 % at 10 m/s and a third at 30 m/s.
            _water += MathF.Max(0f, air.RainRate) / (1f + MathX.Sq(s / 22f)) * (Step / 3600f); if (_water >= Bucket) { _water -= Bucket; _rain = Bucket * 3600f / (float)Math.Max(Step, time - _tipped); _tipped = time; }
            _clock++;
        }

        void Average()
        {
            float e = 0f, n = 0f, s = 0f, last = 0f; int seconds = Math.Min(_filled, Rate); for (int i = 0; i < _filled; i++) { e += _east[i]; n += _north[i]; s += _speed[i]; } for (int i = 1; i <= seconds; i++) last += _speed[(_cursor - i + GustSamples) % GustSamples];
            Mean3 = s / _filled; Mean1 = last / seconds; if (e * e + n * n > 1e-4f) FromDeg = MathX.WindFromDeg(new Vec3(e, 0f, n)); if (_filled < GustSamples) return;
            int slot = _clock / Rate % _maxima.Length; if (_clock % Rate == 0) _maxima[slot] = 0f; if (Mean3 > _maxima[slot]) _maxima[slot] = Mean3; float top = 0f; for (int i = 0; i < _maxima.Length; i++) if (_maxima[i] > top) top = _maxima[i]; RecentGust = top;
        }

        /// <summary>What goes on the screen and into the log: rounded to what the instrument resolves.</summary>
        public InstrumentSample Read(double time, in Vec3 position, SampleFlags flags)
        {
            var r = new InstrumentSample { Time = time, Position = position, Flags = flags, Temperature = Tenth(_temperature + _thermo), Dewpoint = Tenth(MathF.Min(_dewpoint + _hygro, _temperature + _thermo)) };
            if ((flags & SampleFlags.WindSensorFailed) == 0) { r.WindSpeed = Tenth(Mean3); r.Gust = Tenth(MathF.Max(RecentGust, Mean3)); r.WindFromDeg = r.WindSpeed > 0f ? MathF.Round(FromDeg) % 360f : 0f; if (_clipped) r.Flags |= SampleFlags.Clipped; }
            if ((flags & SampleFlags.PressureFailed) == 0) r.Pressure = Pressure;
            // Between tips the rate can only be known to be no higher than one bucket over the time waited so far.
            float since = (float)(time - _tipped), rate = since > 0.1f ? MathF.Min(_rain, Bucket * 3600f / since) : _rain; r.RainRate = rate < 0.5f ? 0f : Tenth(rate); return r;
        }
        static float Tenth(float v) => MathF.Round(v * 10f) / 10f;

        public void Save(SaveNode n)
        {
            n.SetFloats("east", _east).SetFloats("north", _north).SetFloats("speed", _speed).SetFloats("maxima", _maxima).Set("vane", _vane).Set("flow", Flow).Set("tipped", _tipped).Set("cursor", _cursor).Set("filled", _filled).Set("clock", _clock).Set("clipped", _clipped).Set("started", _started);
            n.SetFloats("state", new[] { _gain, _aim, _offset, _port, _thermo, _hygro, _along, _across, _propeller, _pressure, _temperature, _dewpoint, _water, _rain, Mean3, Mean1, FromDeg, RecentGust });
        }
        public void Load(SaveNode n)
        {
            Fill(n, "east", _east); Fill(n, "north", _north); Fill(n, "speed", _speed); Fill(n, "maxima", _maxima); _vane = n.GetVec2("vane", new Vec2(0f, 1f)); Flow = n.GetVec2("flow"); _tipped = n.GetDouble("tipped"); _cursor = MathX.Clamp(n.GetInt("cursor"), 0, GustSamples - 1); _filled = MathX.Clamp(n.GetInt("filled"), 0, GustSamples); _clock = n.GetInt("clock"); _clipped = n.GetBool("clipped"); _started = n.GetBool("started");
            float[] s = n.GetFloats("state"); if (s == null || s.Length < 18) return;
            _gain = s[0]; _aim = s[1]; _offset = s[2]; _port = s[3]; _thermo = s[4]; _hygro = s[5]; _along = s[6]; _across = s[7]; _propeller = s[8]; _pressure = s[9]; _temperature = s[10]; _dewpoint = s[11]; _water = s[12]; _rain = s[13]; Mean3 = s[14]; Mean1 = s[15]; FromDeg = s[16]; RecentGust = s[17];
        }
        static void Fill(SaveNode n, string key, float[] into) { float[] v = n.GetFloats(key); if (v != null) Array.Copy(v, into, Math.Min(v.Length, into.Length)); }
    }
}
