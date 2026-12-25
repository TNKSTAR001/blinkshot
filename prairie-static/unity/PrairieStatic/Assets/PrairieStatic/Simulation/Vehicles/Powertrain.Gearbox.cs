using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class Powertrain
    {
        GearRequest _asked; bool _manual; float _shift, _from, _since = 1f, _transfer; DriveMode _wanted;

        static float Ratio(VehicleDef d, int gear) => gear > 0 ? d.GearRatios[MathX.Clamp(gear - 1, 0, d.GearRatios.Length - 1)] : gear == Reverse ? -d.ReverseRatio : 0f;

        /// <summary>Turbine speed, rpm, at which the box changes up and down for a pedal position. A light foot shifts early, a floored one at the power peak.</summary>
        static float UpRpm(VehicleDef d, float pedal) => MathX.Lerp(2.35f * d.IdleRpm, 0.945f * d.RedlineRpm, pedal * MathF.Sqrt(pedal));
        static float DownRpm(VehicleDef d, float pedal, int gear)
        {
            float step = d.GearRatios[gear - 1] / d.GearRatios[gear - 2]; return MathF.Min(MathX.Lerp(1.6f * d.IdleRpm, 0.60f * d.RedlineRpm, MathF.Pow(pedal, 1.6f)), UpRpm(d, pedal) * step * 0.84f);
        }

        void Begin(VehicleState s, VehicleDef d, int gear)
        {
            if (gear == s.Gear) return; bool moving = s.Gear > 0 && gear > 0; _from = moving ? _ratio : Ratio(d, gear); s.Gear = gear; _shift = moving ? d.ShiftTime : 0f; _since = 0f; if (!moving) { _engage = 0f; _lock = 0f; } s.Shifting = _shift > 0f;
        }

        /// <summary>Selector, automatic changes with hysteresis and kick-down, manual changes on each new press, and the transfer case.</summary>
        void Shift(Rig r, float h)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; ref VehicleControls c = ref s.Controls; float v = s.Speed; _since += h; GearRequest ask = c.Gear; bool pressed = ask != _asked; _asked = ask;
            switch (ask)
            {
                case GearRequest.Park: if (s.Gear != Park) { if (MathF.Abs(v) < 0.6f) Begin(s, d, Park); else Begin(s, d, Neutral); } break;
                case GearRequest.Neutral: Begin(s, d, Neutral); break;
                case GearRequest.Reverse: if (v < 1.2f && s.Gear != Reverse) { Begin(s, d, Reverse); _manual = false; } break;
                case GearRequest.ManualUp: case GearRequest.ManualDown:
                    if (s.Gear <= 0 && v > -1.2f) { Begin(s, d, 1); _manual = true; }
                    else if (pressed && s.Gear > 0) { _manual = true; int g = MathX.Clamp(s.Gear + (ask == GearRequest.ManualUp ? 1 : -1), 1, d.GearRatios.Length); if (TurbineRpm(r, g) < d.RedlineRpm * 0.98f) Begin(s, d, g); }
                    break;
                case GearRequest.Drive: if (s.Gear <= 0 && v > -1.2f) Begin(s, d, 1); _manual = false; break;
                default: // Automatic: leaves park when the driver wants to go, and a truck left alone with the engine off rolls nowhere.
                    if (pressed && s.Gear > 0 && !_manual) _manual = false;
                    if (s.Gear <= 0 && s.EngineRunning && v > -1.2f && (c.Throttle > 0.03f || (s.Gear == Reverse && c.Brake < 0.03f && MathF.Abs(v) < 0.3f && pressed))) { Begin(s, d, 1); _manual = false; }
                    else if (!s.EngineRunning && !c.Ignition && MathF.Abs(v) < 0.3f && s.Gear != Park && r.Vel.Length < 0.3f) Begin(s, d, Park);
                    break;
            }
            if (s.Gear > 0 && _shift <= 0f && s.EngineRunning)
            {
                int top = d.GearRatios.Length, g = s.Gear; float n = TurbineRpm(r, g);
                if (_manual) { if (g > 1 && n < 1.25f * d.IdleRpm) Begin(s, d, g - 1); }
                else if (c.Throttle > 0.92f && g > 1 && _since > 0.35f && TurbineRpm(r, g - 1) < 0.86f * d.RedlineRpm) { while (g > 1 && TurbineRpm(r, g - 1) < 0.86f * d.RedlineRpm) g--; Begin(s, d, g); }
                else if (_since > 0.55f)
                {
                    float up = UpRpm(d, _pedal); if (g < top && n > up && TurbineRpm(r, g + 1) > DownRpm(d, _pedal, g + 1) * 1.06f && !Spinning(r)) Begin(s, d, g + 1);
                    else if (g > 1 && n < DownRpm(d, _pedal, g)) Begin(s, d, g - 1);
                }
            }
            if (_shift > 0f) { _shift = MathF.Max(0f, _shift - h); float t = 1f - _shift / MathF.Max(1e-3f, d.ShiftTime); _ratio = MathX.Lerp(_from, Ratio(d, s.Gear), t * t * (3f - 2f * t)); } else _ratio = Ratio(d, s.Gear);
            s.Shifting = _shift > 0f; _engage = s.Gear == Neutral || s.Gear == Park ? 0f : MathF.Min(1f, _engage + h / 0.35f);

            // Transfer case: four-wheel drive goes in on the move, low range only at a crawl.
            DriveMode want = HasTransfer(d) ? c.Drive : DriveMode.TwoWheel; if (want != _wanted) { _wanted = want; _transfer = 0f; }
            if (want != s.Drive) { bool low = want == DriveMode.FourLow || s.Drive == DriveMode.FourLow; if (low ? MathF.Abs(v) < 1.2f : MathF.Abs(v) < 28f) _transfer += h; if (_transfer > (low ? 1.2f : 0.5f)) { s.Drive = want; _transfer = 0f; } }
        }

        /// <summary>A driven axle turning well past road speed would talk the box into a gear the truck cannot pull.</summary>
        bool Spinning(Rig r) => MathF.Abs(_shaft) * r.Def.Wheels[0].Radius > MathF.Abs(r.S.Speed) * 1.35f + 2.5f;
        float TurbineRpm(Rig r, int gear) => MathF.Abs(_shaft) * r.Def.FinalDrive * (r.S.Drive == DriveMode.FourLow ? r.Def.LowRangeRatio : 1f) * MathF.Abs(Ratio(r.Def, gear)) * Rpm;

        public void Save(SaveNode n)
        {
            n.Set("engine", _engine).Set("shaft", _shaft).Set("lock", _lock).Set("engage", _engage).Set("governor", _governor).Set("pedal", _pedal).Set("crank", _crank).Set("air", _airTemp).Set("airAge", _airAge).Set("ratio", _ratio).Set("asked", (int)_asked).Set("manual", _manual).Set("shift", _shift).Set("from", _from).Set("since", _since).Set("transfer", _transfer).Set("wanted", (int)_wanted).Set("over", _overheated).SetFloats("held", _held);
        }
        public void Load(SaveNode n)
        {
            _engine = n.GetFloat("engine"); _shaft = n.GetFloat("shaft"); _lock = n.GetFloat("lock"); _engage = n.GetFloat("engage"); _governor = n.GetFloat("governor"); _pedal = n.GetFloat("pedal"); _crank = n.GetFloat("crank"); _airTemp = n.GetFloat("air", 25f); _airAge = n.GetInt("airAge"); _ratio = n.GetFloat("ratio"); _asked = (GearRequest)n.GetInt("asked"); _manual = n.GetBool("manual"); _shift = n.GetFloat("shift"); _from = n.GetFloat("from"); _since = n.GetFloat("since", 1f); _transfer = n.GetFloat("transfer"); _wanted = (DriveMode)n.GetInt("wanted"); _overheated = n.GetBool("over");
            float[] held = n.GetFloats("held"); if (held != null) Array.Copy(held, _held, Math.Min(held.Length, _held.Length));
        }
        public void Rest(VehicleState s) { _shaft = 0f; _shift = 0f; _engage = 0f; _lock = 0f; s.Shifting = false; Array.Clear(_held, 0, _held.Length); }
    }
}
