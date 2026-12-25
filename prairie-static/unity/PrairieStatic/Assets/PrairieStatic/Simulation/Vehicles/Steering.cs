using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// From the player's stick to two road wheels. The range narrows with speed to what the tyres can use, plus room to steer into a slide, because a
    /// thumb has no 900 degrees of travel. The column is not rigid: tyre moments twist it, which is where understeer, kerb kicks and a flat's pull come from.
    /// </summary>
    internal sealed class Steering
    {
        /// <summary>Angle at the middle of the axle, rad, positive right. Times SteerRatio this is the steering wheel in the cabin.</summary>
        public float Angle;
        float _hand, _allow = 0.12f;
        /// <summary>What the driver holds, before the column gives: turn of the steering wheel divided by the ratio, rad.</summary>
        public float Hand => _hand;

        /// <summary>Steering a driver can ask for at this speed, rad: the curve at 8.5 m/s2 plus the slip angle that takes the front tyres to their peak.</summary>
        public static float Range(VehicleDef d, float speed, float slip) => MathF.Min(d.MaxSteerAngle, d.Wheelbase * 8.5f / MathF.Max(1f, speed * speed) + slip);

        public void Step(Rig r, float h)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; Vec3 v = r.Rot.InverseRotate(r.Vel), w = r.Rot.InverseRotate(r.Omega); float ahead = d.Wheels[0].HubLocal.Z - d.CenterOfMass.Z, vz = v.Z, vx = v.X + w.Y * ahead, speed = MathF.Abs(vz);
            // Loose ground needs more angle to reach the peak; the range follows the surface over half a second so it never jumps.
            float peak = 0.5f * (r.Wheels[0].SlipPeak + r.Wheels[1].SlipPeak) * d.Tire.PeakSlipAngle / d.Tire.PeakSlipRatio; if (s.Wheels[0].Contact || s.Wheels[1].Contact) _allow += (MathX.Clamp(peak * 0.8f, 0.09f, 0.26f) - _allow) * h * 2f;
            float range = Range(d, speed, _allow), slide = vz > 3f ? MathX.Clamp(MathF.Atan2(vx, vz), -0.6f, 0.6f) : 0f, stick = MathX.Clamp(s.Controls.Steer, -1f, 1f), broken = s.PartDamage[(int)VehiclePart.Steering];
            float want = stick > 0f ? stick * (range + MathF.Max(0f, slide)) : stick * (range + MathF.Max(0f, -slide)); want = MathX.Clamp(want, -d.MaxSteerAngle, d.MaxSteerAngle);
            // Two and a half turns a second is as fast as anyone winds a wheel; a dead engine takes the power assistance with it.
            float rate = 16f / d.SteerRatio * (s.EngineRunning ? 1f : MathX.Lerp(0.25f, 0.8f, MathX.Saturate(speed / 12f))) * (1f - 0.6f * broken); _hand = MathX.MoveTowards(_hand, want, rate * h);
            float stiff = 26000f * (0.4f + 0.6f * d.Mass / 2350f) * (1f - 0.75f * broken), twist = MathX.Clamp((r.Wheels[0].AlignMoment + r.Wheels[1].AlignMoment) / stiff, -0.09f, 0.09f);
            Angle += (_hand + twist + r.SteerPull - Angle) * MathX.Approach(h, 0.018f); Angle = MathX.Clamp(Angle, -d.MaxSteerAngle, d.MaxSteerAngle);
            // Ackermann, 75 % of the full geometry as on most road vehicles.
            float t = MathF.Tan(Angle); for (int i = 0; i < d.Wheels.Length; i++) s.Wheels[i].SteerAngle = d.Wheels[i].Steered ? MathF.Atan(t / (1f - 0.75f * t * d.Wheels[i].HubLocal.X / d.Wheelbase)) : 0f;
        }
        public void Rest() { Angle = _hand = 0f; }
        public void Save(SaveNode n) { n.Set("angle", Angle).Set("hand", _hand).Set("allow", _allow); }
        public void Load(SaveNode n) { Angle = n.GetFloat("angle"); _hand = n.GetFloat("hand"); _allow = n.GetFloat("allow", 0.12f); }
    }
}
