using System;

namespace PrairieStatic.Sim
{
    public sealed partial class VehicleSystem
    {
        /// <summary>Everything that differs from a fresh vehicle. The solver's own body is stored, not the published pose, so a slide continues bit for bit.</summary>
        public void Save(SaveNode node)
        {
            node.Set("nextId", _nextId).Set("nextProbe", _nextProbe); SaveNode list = node.Array_("vehicles");
            foreach (Rig r in _rigs)
            {
                SaveNode n = list.AddObject(); VehicleState s = r.S; n.Set("id", s.Id).Set("model", s.Def.Model).Set("livery", s.Livery).Set("rng", r.Rng).Set("com", r.Com).Set("vel", r.Vel).Set("omega", r.Omega).Set("rot", r.Rot).Set("ride", r.RideOffset).Set("coolant", r.CoolantLevel).Set("pull", r.SteerPull).SetFloats("bend", r.WheelBend).Set("cause", r.CauseEvent);
                Motion(n.Object("body"), s.Body); Motion(n.Object("previous"), s.PreviousBody); Controls(n.Object("controls"), s.Controls);
                n.Set("running", s.EngineRunning).Set("rpm", s.EngineRpm).Set("load", s.EngineLoad).Set("torque", s.EngineTorque).Set("gear", s.Gear).Set("shifting", s.Shifting).Set("drive", (int)s.Drive).Set("fuel", s.Fuel).Set("coolantTemp", s.CoolantTemp).Set("oilTemp", s.OilTemp).Set("battery", s.BatteryVoltage).Set("odometer", s.Odometer).Set("wear", s.EngineWear).Set("speed", s.Speed)
                 .Set("wiperPhase", s.WiperPhase).Set("wiperTime", s.WiperTime).Set("fog", s.GlassFog).Set("water", s.GlassWater).Set("dirt", s.GlassDirt).Set("airborne", s.Airborne).Set("rolled", s.Rolled).Set("stuck", s.Stuck).Set("upright", s.Upright).Set("airborneTime", s.AirborneTime).Set("mud", s.MudLevel)
                 .Set("aeroForce", s.AeroForce).Set("aeroMoment", s.AeroMoment).Set("wind", s.LocalWind).Set("cabin", s.CabinPressureDelta).Set("lastDamage", s.LastDamageEvent).SetFloats("damage", s.PartDamage).SetFloats("doors", s.DoorOpen);
                SaveNode missing = n.Array_("missing"); for (int i = 0; i < s.PartMissing.Length; i++) if (s.PartMissing[i]) missing.Add(i); SaveNode seats = n.Array_("seats"); foreach (int o in s.Occupants) seats.Add(o); SaveNode slots = n.Array_("slots"); foreach (int o in s.SlotItems) slots.Add(o);
                SaveNode wheels = n.Array_("wheels"); for (int i = 0; i < s.Wheels.Length; i++) { SaveNode w = wheels.AddObject(); Wheel(w, s.Wheels[i]); r.Wheels[i].Save(w.Object("rig")); }
                r.Steer.Save(n.Object("steer")); r.Brakes.Save(n.Object("brakes")); r.Power.Save(n.Object("power")); r.Hull.Save(n.Object("hull")); r.Watch.Save(n.Object("watch")); r.Cabin.Save(n.Object("interior")); r.Damage.Save(n.Object("wrecked")); r.Deploy.Save(n.Object("deploy"));
            }
        }
        public void Load(SaveNode node)
        {
            _rigs.Clear(); _all.Clear(); SaveNode list = node["vehicles"];
            for (int k = 0; k < list.Count; k++)
            {
                SaveNode n = list[k]; Rig r = Create(n.GetInt("id"), n.GetString("model"), n.GetString("livery")); VehicleState s = r.S; n.GetRandom("rng", r.Rng); r.Com = n.GetVec3("com"); r.Vel = n.GetVec3("vel"); r.Omega = n.GetVec3("omega"); r.Rot = n.GetQuat("rot"); r.RideOffset = n.GetFloat("ride"); r.CoolantLevel = n.GetFloat("coolant", 1f); r.SteerPull = n.GetFloat("pull"); Fill(n.GetFloats("bend"), r.WheelBend); r.CauseEvent = n.GetInt("cause");
                s.Body = Motion(n["body"]); s.PreviousBody = Motion(n["previous"]); s.Controls = Controls(n["controls"]);
                s.EngineRunning = n.GetBool("running"); s.EngineRpm = n.GetFloat("rpm"); s.EngineLoad = n.GetFloat("load"); s.EngineTorque = n.GetFloat("torque"); s.Gear = n.GetInt("gear"); s.Shifting = n.GetBool("shifting"); s.Drive = (DriveMode)n.GetInt("drive"); s.Fuel = n.GetFloat("fuel"); s.CoolantTemp = n.GetFloat("coolantTemp"); s.OilTemp = n.GetFloat("oilTemp"); s.BatteryVoltage = n.GetFloat("battery"); s.Odometer = n.GetDouble("odometer"); s.EngineWear = n.GetFloat("wear"); s.Speed = n.GetFloat("speed");
                s.WiperPhase = n.GetFloat("wiperPhase"); s.WiperTime = n.GetDouble("wiperTime"); s.GlassFog = n.GetFloat("fog"); s.GlassWater = n.GetFloat("water"); s.GlassDirt = n.GetFloat("dirt"); s.Airborne = n.GetBool("airborne"); s.Rolled = n.GetBool("rolled"); s.Stuck = n.GetBool("stuck"); s.Upright = n.GetBool("upright"); s.AirborneTime = n.GetFloat("airborneTime"); s.MudLevel = n.GetFloat("mud");
                s.AeroForce = n.GetVec3("aeroForce"); s.AeroMoment = n.GetVec3("aeroMoment"); s.LocalWind = n.GetVec3("wind"); s.CabinPressureDelta = n.GetFloat("cabin"); s.LastDamageEvent = n.GetInt("lastDamage"); Fill(n.GetFloats("damage"), s.PartDamage); Fill(n.GetFloats("doors"), s.DoorOpen);
                SaveNode missing = n["missing"]; for (int i = 0; i < missing.Count; i++) s.PartMissing[missing[i].AsInt] = true; Fill(n["seats"], s.Occupants); Fill(n["slots"], s.SlotItems);
                SaveNode wheels = n["wheels"]; for (int i = 0; i < s.Wheels.Length && i < wheels.Count; i++) { s.Wheels[i] = Wheel(wheels[i]); r.Wheels[i].Load(wheels[i]["rig"]); }
                r.Steer.Load(n["steer"]); r.Brakes.Load(n["brakes"]); r.Power.Load(n["power"]); r.Hull.Load(n["hull"]); r.Watch.Load(n["watch"]); r.Cabin.Load(n["interior"]); r.Damage.Load(n["wrecked"]); r.Deploy.Load(n["deploy"]);
            }
            _nextId = node.GetInt("nextId", _nextId); _nextProbe = node.GetInt("nextProbe", 1);
        }

        static void Fill(float[] from, float[] to) { if (from != null) Array.Copy(from, to, Math.Min(from.Length, to.Length)); }
        static void Fill(SaveNode from, int[] to) { for (int i = 0; i < to.Length && i < from.Count; i++) to[i] = from[i].AsInt; }
        static void Motion(SaveNode n, in MotionState m) => n.Set("p", m.Position).Set("r", m.Rotation).Set("v", m.Velocity).Set("w", m.AngularVelocity);
        static MotionState Motion(SaveNode n) => new MotionState { Position = n.GetVec3("p"), Rotation = n.GetQuat("r"), Velocity = n.GetVec3("v"), AngularVelocity = n.GetVec3("w") };
        static void Controls(SaveNode n, in VehicleControls c) => n.Set("steer", c.Steer).Set("throttle", c.Throttle).Set("brake", c.Brake).Set("handbrake", c.Handbrake).Set("gear", (int)c.Gear).Set("drive", (int)c.Drive).Set("wipers", (int)c.Wipers).Set("signal", (int)c.Signal).Set("ignition", c.Ignition).Set("head", c.Headlights).Set("high", c.HighBeams).Set("defrost", c.Defrost).Set("horn", c.Horn).Set("bar", c.LightBar).Set("assist", c.Assist);
        static VehicleControls Controls(SaveNode n) => new VehicleControls { Steer = n.GetFloat("steer"), Throttle = n.GetFloat("throttle"), Brake = n.GetFloat("brake"), Handbrake = n.GetFloat("handbrake"), Gear = (GearRequest)n.GetInt("gear"), Drive = (DriveMode)n.GetInt("drive"), Wipers = (WiperMode)n.GetInt("wipers"), Signal = (TurnSignal)n.GetInt("signal"), Ignition = n.GetBool("ignition"), Headlights = n.GetBool("head"), HighBeams = n.GetBool("high"), Defrost = n.GetBool("defrost"), Horn = n.GetBool("horn"), LightBar = n.GetBool("bar"), Assist = n.GetBool("assist") };
        static void Wheel(SaveNode n, in WheelState w) => n.Set("c", w.Compression).Set("steer", w.SteerAngle).Set("spin", w.SpinRate).Set("angle", w.SpinAngle).Set("contact", w.Contact).Set("at", w.ContactPoint).Set("normal", w.ContactNormal).Set("surface", (int)w.Surface).Set("load", w.Load).Set("fx", w.LongForce).Set("fy", w.LatForce).Set("ratio", w.SlipRatio).Set("slip", w.SlipAngle).Set("fraction", w.SlipFraction).Set("mu", w.Friction).Set("hydro", w.Hydroplane).Set("water", w.WaterDepth).Set("sink", w.SinkDepth).Set("pressure", w.Pressure01).Set("flat", w.Punctured).Set("gone", w.Detached).Set("locked", w.BrakeLocked);
        static WheelState Wheel(SaveNode n) => new WheelState { Compression = n.GetFloat("c"), SteerAngle = n.GetFloat("steer"), SpinRate = n.GetFloat("spin"), SpinAngle = n.GetDouble("angle"), Contact = n.GetBool("contact"), ContactPoint = n.GetVec3("at"), ContactNormal = n.GetVec3("normal"), Surface = (SurfaceType)n.GetInt("surface"), Load = n.GetFloat("load"), LongForce = n.GetFloat("fx"), LatForce = n.GetFloat("fy"), SlipRatio = n.GetFloat("ratio"), SlipAngle = n.GetFloat("slip"), SlipFraction = n.GetFloat("fraction"), Friction = n.GetFloat("mu"), Hydroplane = n.GetFloat("hydro"), WaterDepth = n.GetFloat("water"), SinkDepth = n.GetFloat("sink"), Pressure01 = n.GetFloat("pressure", 1f), Punctured = n.GetBool("flat"), Detached = n.GetBool("gone"), BrakeLocked = n.GetBool("locked") };
    }
}
