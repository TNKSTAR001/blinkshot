using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Pedal, handbrake and the driver aids. Assist works like the real systems: it releases or applies a wheel brake or takes throttle away, and never
    /// pushes the truck itself. Without assist the pedal reaches the pads as it is and wheels lock.
    /// </summary>
    internal sealed class Brakes
    {
        /// <summary>Throttle the aids let through, 0..1, and whether they are holding a stopped truck.</summary>
        public float Throttle = 1f; public bool Holding;
        /// <summary>True while ABS or stability control is working, for the dashboard lamp and the pulsing pedal.</summary>
        public bool AbsActive, StabilityActive;
        float _pedal, _cut; readonly float[] _abs = { 1f, 1f, 1f, 1f }, _spin = new float[4], _yaw = new float[4], _peak = { 1f, 1f, 1f, 1f }; readonly bool[] _letting = new bool[4];

        public void Step(Rig r, float h)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; ref VehicleControls c = ref s.Controls; bool assist = c.Assist && s.PartDamage[(int)VehiclePart.Electrics] < 0.6f; float speed = MathF.Abs(s.Speed);
            Holding = assist && c.Throttle < 0.03f && r.Vel.Length < 0.25f && (c.Gear == GearRequest.Automatic || c.Gear == GearRequest.Drive || c.Gear == GearRequest.Reverse) && (Holding || r.Vel.Length < 0.12f);
            float want = MathF.Max(MathX.Saturate(c.Brake), Holding ? 0.45f : 0f); _pedal += (want - _pedal) * MathX.Approach(h, want > _pedal ? 0.055f : 0.035f); AbsActive = false;
            float hand = MathX.Saturate(c.Handbrake) * 0.8f * d.Mass * SimConstants.Gravity * 0.25f * d.Wheels[0].Radius;
            for (int i = 0; i < 4; i++)
            {
                WheelDef w = d.Wheels[i]; WheelRig rig = r.Wheels[i]; ref WheelState ws = ref s.Wheels[i]; float turn = MathF.Abs(ws.SpinRate) * rig.Radius, slip = MathF.Max(0f, speed - turn), over = slip / (MathF.Max(0.05f, rig.SlipPeak) * MathF.Max(speed, 7f));
                // Let go when the wheel falls past the peak, come straight back to a little under the pressure that locked it, then feel upward. Below walking
                // pace the slip needed is measured in metres per second, so the last turn of the wheel locks as it does in a real stop.
                if (assist && speed > 0.9f && ws.Contact && _pedal > 0.02f)
                {
                    if (over > 1.35f) { if (!_letting[i]) { _letting[i] = true; _peak[i] = _abs[i]; } _abs[i] -= 11f * h; AbsActive = true; }
                    else { _letting[i] = false; if (over < 1.05f) _abs[i] += (_abs[i] < 0.86f * _peak[i] ? 14f : 1.1f) * h; }
                }
                else { _letting[i] = false; _abs[i] += 5f * h; _peak[i] = MathF.Min(1f, _peak[i] + h); }
                _abs[i] = MathX.Clamp(_abs[i], 0.05f, 1f);
                float torque = w.BrakeTorque * _pedal * _abs[i] + (w.Handbrake ? hand : 0f) + _spin[i] + _yaw[i]; rig.BrakeTorque = torque * (1f - 0.9f * s.PartDamage[(int)VehiclePart.WheelFL + i]); if (ws.Detached) rig.BrakeTorque = 1e5f;
            }
            Traction(r, assist, speed, h); Stability(r, assist, speed, h); Throttle = 1f - MathX.Saturate(_cut);
        }

        /// <summary>Holds back a wheel that spins away from its mate, so an open axle still pulls, and trims throttle when the whole axle spins.</summary>
        void Traction(Rig r, bool assist, float speed, float h)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; float worst = 0f; bool on = assist && s.Controls.Throttle > 0.05f;
            for (int i = 0; i < 4; i++)
            {
                float mine = MathF.Abs(s.Wheels[i].SpinRate) * d.Wheels[i].Radius, mate = MathF.Abs(s.Wheels[i ^ 1].SpinRate) * d.Wheels[i].Radius, peak = MathF.Max(0.05f, r.Wheels[i].SlipPeak), ahead = mine - mate - (0.6f + 0.1f * speed); bool driven = r.Power.Drives(r, i);
                float want = on && driven && ahead > 0f ? MathF.Min(ahead * 900f, d.Wheels[i].BrakeTorque * 0.6f) : 0f; _spin[i] = MathX.MoveTowards(_spin[i], want, 9000f * h);
                if (on && driven && s.Wheels[i].Contact) worst = MathF.Max(worst, (mine - speed) / MathF.Max(speed, 2.5f) / peak);
            }
            // A little spin digs through slush and gravel; past two and a half times the peak it only polishes. In a bend the same tyres have to steer as well,
            // so there the aid allows no more than the slip that still leaves them side grip.
            float mu = 0.5f * (r.Wheels[2].Mu + r.Wheels[3].Mu), bend = MathX.Saturate(1.4f * MathF.Abs(Vec3.Dot(r.Omega, r.Rot.Up) * s.Speed) / (MathF.Max(0.15f, mu) * SimConstants.Gravity)), allow = MathX.Lerp(2.5f, 0.7f, bend), cut = on ? MathX.Saturate((worst - allow) * MathX.Lerp(0.35f, 0.9f, bend)) * MathX.Lerp(0.8f, 0.95f, bend) : 0f; _cut += (cut - _cut) * MathX.Approach(h, cut > _cut ? 0.05f : 0.25f);
        }

        /// <summary>Compares yaw rate with what the steering asks for and the road can give; brakes one wheel to turn the difference back.</summary>
        void Stability(Rig r, bool assist, float speed, float h)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; StabilityActive = false; float yaw = Vec3.Dot(r.Omega, r.Rot.Up), mu = 0.25f * (r.Wheels[0].Mu + r.Wheels[1].Mu + r.Wheels[2].Mu + r.Wheels[3].Mu), v = s.Speed; int hit = -1; float torque = 0f;
            if (assist && v > 6f && !s.Airborne)
            {
                float limit = MathF.Max(0.2f, mu) * SimConstants.Gravity / v, wish = MathX.Clamp(v * r.Steer.Angle / (d.Wheelbase * (1f + v * v / 900f)), -limit, limit), error = yaw - wish; Vec3 local = r.Rot.InverseRotate(r.Vel); float beta = MathF.Atan2(local.X, v);
                // Turning more than asked, or already crossed up: brake the outer front wheel. Turning less: brake the inner rear and ease the throttle.
                bool more = error * yaw > 0f && MathF.Abs(error) > 0.12f + 1.2f / v, crossed = MathF.Abs(beta) > 0.22f && beta * yaw < 0f; if (more || crossed) { hit = yaw > 0f ? 0 : 1; torque = d.Wheels[0].BrakeTorque * MathX.Saturate((MathF.Abs(error) - 0.1f) * 1.6f + (crossed ? 0.35f : 0f)) * 0.7f; _cut = MathF.Max(_cut, crossed ? 0.95f : 0.6f); }
                else if (error * wish < 0f && MathF.Abs(error) > 0.16f + 1.5f / v && s.Controls.Throttle > 0.1f) { hit = wish > 0f ? 3 : 2; torque = d.Wheels[2].BrakeTorque * 0.4f; _cut = MathF.Max(_cut, 0.4f); }
            }
            for (int i = 0; i < 4; i++) { _yaw[i] = MathX.MoveTowards(_yaw[i], i == hit ? torque : 0f, 16000f * h); if (_yaw[i] > 50f) StabilityActive = true; }
        }
        public void Rest() { _pedal = _cut = 0f; Throttle = 1f; Holding = false; for (int i = 0; i < 4; i++) { _abs[i] = _peak[i] = 1f; _letting[i] = false; _spin[i] = _yaw[i] = 0f; } }
        public void Save(SaveNode n) { n.Set("pedal", _pedal).Set("cut", _cut).Set("throttle", Throttle).Set("hold", Holding).SetFloats("abs", _abs).SetFloats("spin", _spin).SetFloats("yaw", _yaw).SetFloats("peak", _peak); SaveNode a = n.Array_("letting"); for (int i = 0; i < 4; i++) a.Add(_letting[i] ? 1 : 0); }
        public void Load(SaveNode n) { _pedal = n.GetFloat("pedal"); _cut = n.GetFloat("cut"); Throttle = n.GetFloat("throttle", 1f); Holding = n.GetBool("hold"); Copy(n.GetFloats("abs"), _abs); Copy(n.GetFloats("spin"), _spin); Copy(n.GetFloats("yaw"), _yaw); Copy(n.GetFloats("peak"), _peak); SaveNode a = n["letting"]; for (int i = 0; i < 4; i++) _letting[i] = i < a.Count && a[i].AsInt != 0; }
        static void Copy(float[] from, float[] to) { if (from != null) Array.Copy(from, to, Math.Min(from.Length, to.Length)); }
    }
}
