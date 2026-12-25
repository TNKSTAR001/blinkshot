using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Reads a finished tick and says in words what state the vehicle is in: airborne, on its roof, stuck, aquaplaning. Writes the event the first time
    /// each of these becomes true and arms it again only after it is clearly over.
    /// </summary>
    internal sealed class RigWatch
    {
        float _hydro, _stuck, _grounded, _overFor; bool _hydroOn, _airOn, _overOn; float _fall; int _airEvent; readonly float[] _lift = new float[4]; readonly bool[] _liftOn = new bool[4];
        /// <summary>Last tick any bodywork touched something, set by the hull contacts.</summary>
        public bool HullTouch;

        public void Clear() { _hydro = _stuck = _grounded = _overFor = _fall = 0f; _hydroOn = _airOn = _overOn = HullTouch = false; _airEvent = 0; Array.Clear(_lift, 0, 4); Array.Clear(_liftOn, 0, 4); }

        static int Log(Rig r, SimContext ctx, SimEventType type, int part, CauseKind cause, int causeId, float v0 = 0f, float v1 = 0f, string note = null) => ctx?.Events == null ? 0 :
            ctx.Events.Add(new SimEvent { Type = type, Subject = new EntityRef(EntityKind.Vehicle, r.S.Id, part), Cause = causeId > 0 && cause == CauseKind.None ? CauseKind.Wind : cause, CauseId = causeId, Position = r.S.Body.Position, Value0 = v0, Value1 = v1, Note = note });

        public void Tick(Rig r, SimContext ctx, float dt)
        {
            VehicleState s = r.S; int down = 0; float water = 0f, spin = 0f, mud = 0f; for (int i = 0; i < 4; i++) { ref WheelState w = ref s.Wheels[i]; if (w.Contact && w.Load > 30f) down++; water += w.Hydroplane; float slip = MathF.Abs(w.SpinRate) * r.Def.Wheels[i].Radius - MathF.Abs(s.Speed); if (r.Power.Drives(r, i)) spin = MathF.Max(spin, slip); mud += w.SinkDepth; }
            float ground = r.Vel.Flat.Length, up = r.Rot.Up.Y; s.Speed = Vec3.Dot(r.Vel, r.Rot.Forward); s.Upright = up > 0.70f; if (down > 0) s.Odometer += MathF.Abs(s.Speed) * dt;

            // Airborne: nothing touches the ground, neither rubber nor bodywork.
            if (down == 0 && !HullTouch) { s.AirborneTime += dt; _grounded = 0f; _fall = MathF.Min(_fall, r.Vel.Y); }
            else { _grounded += dt; if (_grounded > 0.03f) { if (_airOn) Log(r, ctx, SimEventType.VehicleLanded, -1, CauseKind.None, _airEvent, s.AirborneTime, -_fall); _airOn = false; s.AirborneTime = 0f; _fall = 0f; } }
            s.Airborne = s.AirborneTime > 0.10f; if (s.AirborneTime > 0.18f && !_airOn) { _airOn = true; _airEvent = Log(r, ctx, SimEventType.VehicleAirborne, -1, CauseKind.None, r.CauseEvent, r.Vel.Length); }
            HullTouch = false;

            // Over: past the point where the wheels can carry it.
            _overFor = up < 0.26f ? _overFor + dt : 0f; if (up < 0.10f && !_overOn) { _overOn = true; Log(r, ctx, SimEventType.VehicleRollover, -1, CauseKind.None, r.CauseEvent, MathF.Acos(MathX.Clamp(up, -1f, 1f)) * MathX.Rad2Deg, ground); } if (s.Upright) _overOn = false; s.Rolled = _overOn && (up < 0.5f || _overFor > 0f);

            // Stuck: the driver asks for motion, the wheels answer and the truck does not; or it lies on its side.
            bool trying = s.Controls.Throttle > 0.25f && s.EngineRunning && (s.Gear > 0 || s.Gear == Powertrain.Reverse) && s.Controls.Brake < 0.1f; bool dug = trying && MathF.Abs(s.Speed) < 0.45f && (spin > 0.8f || mud > 0.10f || down < 3);
            _stuck = dug || (s.Rolled && ground < 0.3f) ? _stuck + dt : MathF.Max(0f, _stuck - dt * (MathF.Abs(s.Speed) > 0.8f ? 3f : 0.15f)); if (_stuck > 2.5f && !s.Stuck) { s.Stuck = true; Log(r, ctx, SimEventType.VehicleStuck, -1, s.Rolled ? CauseKind.LossOfSupport : mud > 0.05f ? CauseKind.Water : CauseKind.None, s.Rolled ? r.CauseEvent : 0, mud * 0.25f, 0f, s.Rolled ? "on its side" : mud > 0.05f ? "wheels dug in" : "no traction"); } if (_stuck < 0.4f) s.Stuck = false; if (_stuck > 4f) _stuck = 4f;

            // Riding on water with the steering gone.
            float front = MathF.Max(0.5f * (s.Wheels[0].Hydroplane + s.Wheels[1].Hydroplane), 0.25f * water); if (front > 0.6f && ground > 8f) { _hydro += dt; if (_hydro > 0.12f && !_hydroOn) { _hydroOn = true; Log(r, ctx, SimEventType.VehicleHydroplaned, -1, CauseKind.Water, 0, ground, s.Wheels[0].WaterDepth); } } else { _hydro = MathF.Max(0f, _hydro - dt * 0.5f); if (front < 0.15f && _hydro <= 0f) _hydroOn = false; }

            // One or two wheels up while the rest still carry: the moment before a slide turns into a roll.
            for (int i = 0; i < 4; i++) { bool lifted = !s.Wheels[i].Contact && !s.Wheels[i].Detached && down >= 2 && MathF.Abs(r.Rot.Right.Y) > 0.03f; _lift[i] = lifted ? _lift[i] + dt : MathF.Max(0f, _lift[i] - dt * 0.4f); if (_lift[i] > 0.3f && !_liftOn[i]) { _liftOn[i] = true; Log(r, ctx, SimEventType.VehicleWheelLifted, (int)VehiclePart.WheelFL + i, CauseKind.None, r.CauseEvent, r.S.LocalWind.Length); } if (_lift[i] <= 0f) _liftOn[i] = false; if (_lift[i] > 1f) _lift[i] = 1f; }

            // Clay thrown by turning wheels sticks; rain slowly takes it off again.
            float throwUp = 0f; for (int i = 0; i < 4; i++) { ref WheelState w = ref s.Wheels[i]; bool soft = w.Surface == SurfaceType.Clay || w.Surface == SurfaceType.Mud || w.Surface == SurfaceType.Dirt; if (w.Contact && soft && w.SinkDepth > 0.012f) throwUp += MathF.Min(12f, MathF.Abs(w.SpinRate) * r.Def.Wheels[i].Radius) * MathF.Min(0.08f, w.SinkDepth); }
            s.MudLevel = MathX.Saturate(s.MudLevel + throwUp * 0.006f * dt * (1f - s.MudLevel) - s.GlassWater * 0.0008f * dt);
        }

        public void Save(SaveNode n) { n.Set("hydro", _hydro).Set("stuck", _stuck).Set("grounded", _grounded).Set("over", _overFor).Set("hydroOn", _hydroOn).Set("airOn", _airOn).Set("overOn", _overOn).Set("fall", _fall).Set("airEvent", _airEvent).Set("touch", HullTouch).SetFloats("lift", _lift); SaveNode a = n.Array_("liftOn"); for (int i = 0; i < 4; i++) a.Add(_liftOn[i] ? 1 : 0); }
        public void Load(SaveNode n)
        {
            _hydro = n.GetFloat("hydro"); _stuck = n.GetFloat("stuck"); _grounded = n.GetFloat("grounded"); _overFor = n.GetFloat("over"); _hydroOn = n.GetBool("hydroOn"); _airOn = n.GetBool("airOn"); _overOn = n.GetBool("overOn"); _fall = n.GetFloat("fall"); _airEvent = n.GetInt("airEvent"); HullTouch = n.GetBool("touch");
            float[] lift = n.GetFloats("lift"); SaveNode a = n["liftOn"]; for (int i = 0; i < 4; i++) { _lift[i] = lift != null && i < lift.Length ? lift[i] : 0f; _liftOn[i] = i < a.Count && a[i].AsInt != 0; }
        }
    }
}
