using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// One vehicle between two ticks: pose, wheels and panels as they stand on screen, and the acceleration everything loose inside it feels. The simulation keeps a previous body but no previous wheels,
    /// so the numbers of the last tick seen are remembered here. Used by the vehicle on screen and, on its own, by the camera of whoever sits in it.
    /// </summary>
    internal sealed class VehicleMotion
    {
        public struct Wheel { public float Compression, Steer, SpinRate, Load, Pressure01, Slip; public double Spin; public bool Contact, Detached, Punctured; }

        /// <summary>Pose of the vehicle origin on screen, velocity of that point and body rates in the vehicle's own axes (engine order: x pitch, y yaw, z roll, rad/s).</summary>
        public Vector3 Position; public Quaternion Rotation = Quaternion.identity; public Vector3 Velocity, Rates;
        /// <summary>Change of velocity at the origin and of the body rates over the last ticks, in the vehicle's own axes, without gravity. m/s2 and rad/s2.</summary>
        public Vector3 Acceleration, Twist;
        /// <summary>Gravity in the vehicle's own axes, m/s2.</summary>
        public Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        public readonly Wheel[] Wheels = new Wheel[4]; public readonly float[] Open = new float[(int)VehiclePart.Count];
        /// <summary>Air past the cab in the vehicle's axes, engine speed and other slow values, between ticks.</summary>
        public Vector3 Wind; public float EngineRpm, WiperPhase, SteerWheel, Throttle, Brake, Speed;
        /// <summary>True in the frame the vehicle was put somewhere else.</summary>
        public bool Jumped;

        readonly Wheel[] _wheelFrom = new Wheel[4], _wheelTo = new Wheel[4]; readonly float[] _openFrom = new float[(int)VehiclePart.Count], _openTo = new float[(int)VehiclePart.Count];
        Vector3 _velFrom, _velTo, _ratesFrom, _ratesTo, _windFrom, _windTo; float _rpmFrom, _rpmTo, _wipeFrom, _wipeTo, _steerFrom, _steerTo, _gasFrom, _gasTo, _brakeFrom, _brakeTo; int _tickFrom, _tickTo = int.MinValue;

        public void Reset() { _tickTo = int.MinValue; }

        public void Advance(VehicleState s, in FrameInfo f)
        {
            Jumped = false; bool first = _tickTo == int.MinValue || f.Tick < _tickTo; int ticks = first ? 1 : f.Tick - _tickTo;
            if (first || ticks > 0) Take(s, f.Tick, first, ticks);
            float span = Mathf.Max(1, _tickTo - _tickFrom), t = Mathf.Clamp01((_tickTo - 1 + f.Alpha - _tickFrom) / span);
            Pose3 p = Conv.Between(s.PreviousBody, s.Body, f.Alpha); Position = Conv.V(p.Position); Rotation = Conv.Q(p.Rotation); Velocity = Vector3.Lerp(Conv.V(s.PreviousBody.Velocity), Conv.V(s.Body.Velocity), f.Alpha); Quaternion inverse = Quaternion.Inverse(Rotation);
            Gravity = inverse * new Vector3(0f, -9.81f, 0f); Rates = Vector3.Lerp(_ratesFrom, _ratesTo, t); Wind = Vector3.Lerp(_windFrom, _windTo, t); EngineRpm = Mathf.Lerp(_rpmFrom, _rpmTo, t); WiperPhase = Mathf.Lerp(_wipeFrom, _wipeTo, t); SteerWheel = Mathf.Lerp(_steerFrom, _steerTo, t);
            Throttle = Mathf.Lerp(_gasFrom, _gasTo, t); Brake = Mathf.Lerp(_brakeFrom, _brakeTo, t); Speed = s.Speed;
            for (int i = 0; i < 4; i++)
            {
                ref Wheel a = ref _wheelFrom[i], b = ref _wheelTo[i]; Wheels[i] = b; Wheels[i].Compression = Mathf.Lerp(a.Compression, b.Compression, t); Wheels[i].Steer = Mathf.Lerp(a.Steer, b.Steer, t); Wheels[i].SpinRate = Mathf.Lerp(a.SpinRate, b.SpinRate, t);
                Wheels[i].Spin = a.Spin + (b.Spin - a.Spin) * t; Wheels[i].Load = Mathf.Lerp(a.Load, b.Load, t); Wheels[i].Pressure01 = Mathf.Lerp(a.Pressure01, b.Pressure01, t);
            }
            for (int i = 0; i < VehicleParts.Hinged.Length; i++) { int k = (int)VehicleParts.Hinged[i]; Open[k] = Mathf.Lerp(_openFrom[k], _openTo[k], t); }
        }

        void Take(VehicleState s, int tick, bool first, int ticks)
        {
            Vector3 vel = Conv.V(s.Body.Velocity), rates = Conv.V(s.Body.Rotation.InverseRotate(s.Body.AngularVelocity));
            Jumped = first || (s.Body.Position - s.PreviousBody.Position).SqrLength > 100f; if (Jumped) { _velTo = vel; _ratesTo = rates; }
            _tickFrom = first ? tick - 1 : _tickTo; _tickTo = tick; _velFrom = _velTo; _velTo = vel; _ratesFrom = _ratesTo; _ratesTo = rates; float per = SimConstants.TickRate / (float)ticks;
            Acceleration = Quaternion.Inverse(Conv.Q(s.Body.Rotation)) * ((_velTo - _velFrom) * per); Twist = (_ratesTo - _ratesFrom) * per; if (Jumped) Acceleration = Twist = Vector3.zero;
            _windFrom = _windTo; _rpmFrom = _rpmTo; _wipeFrom = _wipeTo; _steerFrom = _steerTo; _gasFrom = _gasTo; _brakeFrom = _brakeTo; _windTo = Conv.V(s.LocalWind); _rpmTo = s.EngineRpm; _wipeTo = s.WiperPhase; _gasTo = s.Controls.Throttle; _brakeTo = s.Controls.Brake;
            int n = Mathf.Min(4, s.Wheels.Length); float steer = 0f; int steered = 0;
            for (int i = 0; i < n; i++)
            {
                _wheelFrom[i] = _wheelTo[i]; ref WheelState w = ref s.Wheels[i]; if (s.Def.Wheels[i].Steered) { steer += w.SteerAngle; steered++; }
                _wheelTo[i] = new Wheel { Compression = w.Compression, Steer = w.SteerAngle, SpinRate = w.SpinRate, Spin = w.SpinAngle, Load = w.Load, Pressure01 = w.Pressure01, Slip = w.SlipFraction, Contact = w.Contact, Detached = w.Detached, Punctured = w.Punctured };
                // The angle may be wrapped by the simulation now and then; a jump of many turns would spin the wheel backwards for one frame.
                if (Math.Abs(_wheelTo[i].Spin - _wheelFrom[i].Spin) > 60.0) _wheelFrom[i].Spin = _wheelTo[i].Spin - w.SpinRate * ticks / SimConstants.TickRate;
            }
            _steerTo = steered > 0 ? steer / steered * s.Def.SteerRatio : 0f;
            for (int i = 0; i < VehicleParts.Hinged.Length; i++) { int k = (int)VehicleParts.Hinged[i]; _openFrom[k] = _openTo[k]; _openTo[k] = s.DoorOpen[k]; }
            if (!Jumped) return; _windFrom = _windTo; _rpmFrom = _rpmTo; _wipeFrom = _wipeTo; _steerFrom = _steerTo; _gasFrom = _gasTo; _brakeFrom = _brakeTo; Array.Copy(_wheelTo, _wheelFrom, 4); Array.Copy(_openTo, _openFrom, _openTo.Length);
        }

        /// <summary>
        /// What an accelerometer bolted to the body at a point would push back with, in the vehicle's axes, m/s2: the body's own acceleration there, minus gravity. Standing still it reads +9.81 upward.
        /// Something loose at that point falls the other way.
        /// </summary>
        public Vector3 FeltAt(Vector3 local) => Acceleration + Vector3.Cross(Twist, local) + Vector3.Cross(Rates, Vector3.Cross(Rates, local)) - Gravity;

        public Vector3 ToWorld(Vector3 local) => Position + Rotation * local;
    }

    /// <summary>
    /// Heights the simulation keeps to itself, worked out from the definition the same way it does: how far a wheel is compressed when parked and how flat its tyre is then.
    /// The hub of a model stands at its designed height exactly when the truck is parked on level ground.
    /// </summary>
    internal sealed class VehicleStance
    {
        public readonly float[] RestCompression = new float[4], RestSquash = new float[4];
        public VehicleStance(VehicleDef d)
        {
            int n = Mathf.Min(4, d.Wheels.Length); if (n == 0) return; float zf = d.Wheels[0].HubLocal.Z, zr = d.Wheels[d.Wheels.Length - 1].HubLocal.Z, share = Mathf.Clamp01((d.CenterOfMass.Z - zr) / Mathf.Max(0.1f, zf - zr));
            for (int i = 0; i < n; i++)
            {
                WheelDef w = d.Wheels[i]; float load = d.Mass * SimConstants.Gravity * 0.5f * (w.HubLocal.Z > d.CenterOfMass.Z ? share : 1f - share); RestCompression[i] = Mathf.Min(load / Mathf.Max(1f, w.SpringRate), 0.55f * w.Travel);
                RestSquash[i] = load / Mathf.Max(1f, Carcass(d, w, 1f));
            }
        }
        public static float Carcass(VehicleDef d, WheelDef w, float pressure01) => 3900f * (d.Tire != null ? d.Tire.PressureKpa : 220f) * w.Width * (0.10f + 0.90f * pressure01);
        /// <summary>How far the hub stands above its place in the model.</summary>
        public float Lift(int wheel, float compression) => compression - RestCompression[wheel] - RestSquash[wheel];
    }
}
