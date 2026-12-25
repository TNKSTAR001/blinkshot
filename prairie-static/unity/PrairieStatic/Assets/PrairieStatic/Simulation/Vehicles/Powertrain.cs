using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Engine, torque converter with lock-up, automatic gearbox, transfer case, open axles and the heat and fuel that go with them. Step works out what
    /// reaches the ring gear; SolveSpin then turns wheels, axles, brakes and the park pawl together.
    /// VehicleState.Gear: 1..n forward, -1 reverse, 0 neutral, -3 park.
    /// </summary>
    internal sealed partial class Powertrain
    {
        public const int Park = -3, Neutral = 0, Reverse = -1; const float Rpm = 60f / MathX.TwoPi;
        /// <summary>Inertia of turbine, gear train and propeller shaft at the converter, kg m2, and slope of the lock-up clutch, N m s/rad.</summary>
        const float TurbineInertia = 0.075f, ClutchSlope = 26f;
        /// <summary>Engine and ring-gear speed, rad/s; lock-up and garage-shift clutch, 0..1; governor torque, N m; throttle as the shift logic sees it.</summary>
        float _engine, _shaft, _lock, _engage, _governor, _pedal, _crank, _airTemp = 25f; int _airAge;
        /// <summary>Gear ratio in effect (blends during a shift), ring torque, inertia and implicit damping handed to SolveSpin.</summary>
        float _ratio, _torque, _inertia = 1f, _damp; readonly float[] _held = new float[7];

        public static bool HasTransfer(VehicleDef d) => d.LowRangeRatio > 1.01f;
        public bool Drives(Rig r, int wheel) => r.Def.Wheels[wheel].Driven || r.S.Drive != DriveMode.TwoWheel;
        public float ShaftSpeed => _shaft;
        /// <summary>Sets driveline, engine and gear to match a road speed, for a vehicle that is put down already moving.</summary>
        public void Match(Rig r, float speed) { VehicleDef d = r.Def; _shaft = speed / d.Wheels[0].Radius; int g = 1; while (g < d.GearRatios.Length && TurbineRpm(r, g) > 2.9f * d.IdleRpm) g++; r.S.Gear = g; _ratio = Ratio(d, g); _engage = 1f; _engine = MathF.Max(d.IdleRpm, TurbineRpm(r, g)) / Rpm; r.S.EngineRunning = true; r.S.EngineRpm = _engine * Rpm; }

        /// <summary>Pump load and turbine torque of the converter, N m. Torque capacity grows with speed squared and vanishes as the turbine catches up.</summary>
        static void Converter(float capacity, float pump, float turbine, out float load, out float output)
        {
            if (pump >= turbine) { float v = pump > 1f ? MathX.Clamp(turbine / pump, 0f, 1f) : 1f, v4 = v * v * v * v; load = capacity * pump * pump * (1f - v4 * v4); output = load * (v < 0.88f ? MathX.Lerp(1.95f, 1f, v / 0.88f) : 1f); }
            else { float v = MathX.Clamp(pump / turbine, 0f, 1f), v4 = v * v * v * v; load = -0.6f * capacity * turbine * turbine * (1f - v4 * v4); output = load; }
        }

        public void Step(Rig r, SimContext ctx, float h)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; float idle = d.IdleRpm / Rpm, broken = s.PartDamage[(int)VehiclePart.Engine], throttle = MathX.Saturate(s.Controls.Throttle) * r.Brakes.Throttle;
            _pedal += (throttle - _pedal) * MathX.Approach(h, throttle > _pedal ? 0.06f : 0.35f); Shift(r, h);
            float range = s.Drive == DriveMode.FourLow ? d.LowRangeRatio : 1f, gear = _ratio * d.FinalDrive * range, wheelSide = _shaft * gear, turbine = MathX.Lerp(_engine, wheelSide, _engage), rpm = _engine * Rpm;

            // Engine: full-load curve scaled by the pedal, pumping and rubbing when closed, a governor that holds idle, a cut at the redline.
            float friction = (22f + 0.0085f * rpm) * d.TorqueCurve.Y[d.TorqueCurve.Y.Length / 2] / 430f, full = d.TorqueCurve.Evaluate(rpm) * (1f - 0.7f * broken) * (1f - 0.35f * MathX.SmoothStep(114f, 126f, s.CoolantTemp)), torque;
            if (s.EngineRunning)
            {
                float open = 1f - MathF.Pow(1f - throttle, 1f + 0.8f * MathX.Saturate(1f - rpm / d.RedlineRpm)); open *= MathX.Saturate((d.RedlineRpm - rpm) / 120f) * MathX.Saturate((VehicleDefs.TopSpeed(d) - s.Speed) * 0.7f);
                float cold = 1f + 0.35f * MathX.Saturate((50f - s.CoolantTemp) / 40f), miss = idle * cold - _engine; if (_engine < idle * 1.5f) _governor = MathX.Clamp(_governor + miss * 5f * h, 0f, 0.4f * full); else _governor = MathF.Max(0f, _governor - 60f * h);
                torque = full * open - friction * (1f - open) + (_engine < idle * 1.5f ? MathX.Clamp(miss * 5f + _governor, 0f, 0.5f * full) : 0f); s.EngineLoad = MathX.Saturate((torque + friction) / MathF.Max(1f, full + friction));
            }
            else { torque = -friction * MathX.Saturate(_engine / 4f) + (_crank > 0f ? 3.2f * friction * MathX.Saturate(1f - rpm / 260f) : 0f); s.EngineLoad = 0f; }

            // Converter, with the lock-up clutch across it in the upper gears.
            float stall = MathF.Max(1650f, 0.36f * d.RedlineRpm), capacity = d.TorqueCurve.Evaluate(stall) / MathX.Sq(stall / Rpm), open1 = 1f - _lock; Converter(capacity, _engine, turbine, out float load, out float output); Converter(capacity, _engine + 1f, turbine, out float load1, out _); Converter(capacity, _engine, turbine + 1f, out _, out float output1);
            float next = _engine + h * (torque - load * open1 - ClutchSlope * _lock * (_engine - turbine)) / (d.EngineInertia + h * (MathF.Max(0f, load1 - load) * open1 + ClutchSlope * _lock)); float clutch = ClutchSlope * _lock * (next - turbine);
            _engine = MathF.Max(0f, next); s.EngineTorque = torque; s.EngineRpm = _engine * Rpm; float out0 = (output * open1 + clutch) * _engage, slope = (MathF.Max(0f, output - output1) * open1 + ClutchSlope * _lock) * _engage * _engage;
            // Power lost in the gears comes off a driving torque and adds to a dragging one.
            float flow = out0 * MathF.Sign(gear) * MathF.Sign(_shaft == 0f ? gear : _shaft), loss = flow >= 0f ? d.DrivelineEfficiency : 2f - d.DrivelineEfficiency; if (s.Shifting && s.Gear > 1) out0 *= 0.75f;
            _torque = out0 * gear * loss; _damp = slope * gear * gear; _inertia = MathF.Max(0.35f, TurbineInertia * _ratio * _ratio * d.FinalDrive * d.FinalDrive * _engage + 0.35f); Lockup(r, h); Run(r, ctx, h, friction);
        }

        void Lockup(Rig r, float h)
        {
            VehicleState s = r.S; float rpm = MathF.Abs(_shaft * _ratio) * r.Def.FinalDrive * (s.Drive == DriveMode.FourLow ? r.Def.LowRangeRatio : 1f) * Rpm, idle = r.Def.IdleRpm; bool want = s.Gear >= 3 && !s.Shifting && _pedal < 0.8f && rpm > idle * (_lock > 0.5f ? 1.55f : 1.85f) && s.EngineRunning;
            _lock = MathX.MoveTowards(_lock, want ? 1f : 0f, h * (want ? 1.6f : 7f));
        }

        /// <summary>
        /// Wheel speeds after this substep. Unknowns are four wheels and the ring gear; open axles tie the ring to the mean of two wheels, a locked centre
        /// ties both axles to one ring, brakes and rolling resistance hold up to their limit, and park holds the ring. Sequential impulses, warm started.
        /// </summary>
        public void SolveSpin(Rig r, float h)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; Span<float> w = stackalloc float[4], inv = stackalloc float[4], hold = stackalloc float[4]; bool front = Drives(r, 0), rear = Drives(r, 2), locked = s.Drive != DriveMode.TwoWheel;
            for (int i = 0; i < 4; i++)
            {
                WheelRig g = r.Wheels[i]; inv[i] = 1f / (d.Wheels[i].Inertia + h * g.SpinGain); w[i] = s.Wheels[i].SpinRate + h * g.TyreTorque * inv[i]; hold[i] = (g.BrakeTorque + g.RollTorque + 2f) * h;
                _held[i] = MathX.Clamp(_held[i], -hold[i], hold[i]); w[i] += _held[i] * inv[i];
            }
            float invRing = 1f / (_inertia + h * _damp), ring = _shaft + h * _torque * invRing; bool park = s.Gear == Park && MathF.Abs(_shaft) < 4f; float pf = front ? _held[4] : 0f, pr = rear ? _held[5] : 0f, pp = park ? _held[6] : 0f;
            ring += (pp - pf - pr) * invRing; if (front) { w[0] += 0.5f * pf * inv[0]; w[1] += 0.5f * pf * inv[1]; } if (rear) { w[2] += 0.5f * pr * inv[2]; w[3] += 0.5f * pr * inv[3]; }
            for (int it = 0; it < 12; it++)
            {
                if (front && rear && !locked)
                {   // open centre: the ring turns at the mean of both axles and shares its torque evenly
                    float p = (ring - 0.25f * (w[0] + w[1] + w[2] + w[3])) / (invRing + (inv[0] + inv[1] + inv[2] + inv[3]) / 16f); ring -= p * invRing; pf += p * 0.5f; pr += p * 0.5f; for (int i = 0; i < 4; i++) w[i] += 0.25f * p * inv[i];
                }
                else
                {
                    if (rear) { float p = (ring - 0.5f * (w[2] + w[3])) / (invRing + 0.25f * (inv[2] + inv[3])); ring -= p * invRing; pr += p; w[2] += 0.5f * p * inv[2]; w[3] += 0.5f * p * inv[3]; }
                    if (front) { float p = (ring - 0.5f * (w[0] + w[1])) / (invRing + 0.25f * (inv[0] + inv[1])); ring -= p * invRing; pf += p; w[0] += 0.5f * p * inv[0]; w[1] += 0.5f * p * inv[1]; }
                }
                if (park) { float p = -ring / invRing; ring = 0f; pp += p; }
                for (int i = 0; i < 4; i++) { float p = MathX.Clamp(_held[i] - w[i] / inv[i], -hold[i], hold[i]); w[i] += (p - _held[i]) * inv[i]; _held[i] = p; }
            }
            _held[4] = pf; _held[5] = pr; _held[6] = pp; _shaft = ring; Vec3 axle = r.Rot.Right;
            for (int i = 0; i < 4; i++)
            {
                ref WheelState ws = ref s.Wheels[i]; float change = w[i] - ws.SpinRate; r.StepTorque -= axle * (d.Wheels[i].Inertia * change / h); ws.SpinRate = w[i]; ws.SpinAngle += w[i] * h;
                ws.BrakeLocked = MathF.Abs(w[i]) < 0.05f && r.Wheels[i].BrakeTorque > 50f && s.Speed * s.Speed > 1f;
            }
        }
    }
}
