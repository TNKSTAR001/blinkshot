using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// The cab at work: needles on their springs, the steering wheel, wiper arms, lit dials and screens, the tablet with its radar picture. Everything shows what the state says and is slower, stickier or
    /// shakier than it, the way instruments in a twenty-year-old truck are.
    /// </summary>
    internal sealed class CockpitLife
    {
        enum Reads : byte { Rpm, Speed, Fuel, Oil, Temp, Volts }
        struct Needle { public Reads What; public VehicleJoint Joint; public float From, To, Stick, Omega, Zeta, Held, Sent; public Spring1 Move; }

        readonly Needle[] _needles; readonly VehicleJoint _wheel, _wiperL, _wiperR, _visorL, _visorR, _handset; readonly Material _dials, _pointers, _radio, _screen; readonly CockpitTablet _tablet; readonly CockpitLamps _lamps;
        float _sentDash = -1f, _sentRadio = -1f, _sentScreen = -1f, _wheelSent = float.NaN, _wipeSent = float.NaN; Spring1 _wheelShake;
        static readonly int Emission = Shader.PropertyToID("_Emission"), EmissionMap = Shader.PropertyToID("_EmissionMap");
        /// <summary>Colour of the bulbs behind the dials: old incandescent, a little green from the filter.</summary>
        static readonly Color DialLight = new Color(0.62f, 1f, 0.52f), NeedleLight = new Color(1f, 0.16f, 0.035f);

        public CockpitLife(VehicleRig rig, GameContext g)
        {
            var l = new System.Collections.Generic.List<Needle>(); void Add(string name, Reads what, float from, float to, float stick, float omega, float zeta) { VehicleJoint j = rig.Joint(name); if (j != null) l.Add(new Needle { What = what, Joint = j, From = from, To = to, Stick = stick, Omega = omega, Zeta = zeta, Held = float.NaN, Sent = float.NaN }); }
            Add("needle_rpm", Reads.Rpm, -125f, 125f, 0.35f, 15f, 0.62f); Add("needle_speed", Reads.Speed, -125f, 125f, 0.55f, 11f, 0.50f); Add("needle_fuel", Reads.Fuel, -60f, 60f, 0.5f, 1.6f, 0.9f); Add("needle_oil", Reads.Oil, -60f, 60f, 0.8f, 6f, 0.8f); Add("needle_temp", Reads.Temp, -60f, 60f, 0.6f, 1.6f, 1f); Add("needle_volts", Reads.Volts, -60f, 60f, 0.6f, 5f, 0.85f); _needles = l.ToArray();
            _wheel = rig.Joint("steering_wheel"); _wiperL = rig.Joint("wiper_l"); _wiperR = rig.Joint("wiper_r"); _visorL = rig.Joint("visor_l"); _visorR = rig.Joint("visor_r"); _handset = rig.Joint("radio_handset");
            Transform cab = rig.Joint("interior")?.Node; if (cab != null)
            {
                _dials = Take(rig, cab, "veh_gauge"); _pointers = Take(rig, cab, "veh_needle"); _radio = Take(rig, cab, "veh_lcd"); VehicleJoint screen = rig.Joint("screen_radar");
                if (screen != null) { _glow = screen; _screen = Screen(rig, screen); _tablet = new CockpitTablet(rig.State.Id); }
            }
            _lamps = CockpitLamps.For(rig, g);
        }
        static Material Take(VehicleRig rig, Transform node, string name) { if (!rig.Materials.Uses(node, name)) return null; Material m = rig.Materials.Another(name); rig.Materials.Keep(m); rig.Materials.Give(node, name, m); return m; }
        static Material Screen(VehicleRig rig, VehicleJoint j)
        {
            Shader s = Shader.Find("PrairieStatic/Emissive"); Material m; string name = rig.Materials.Named(j.Node, "veh_screen") ?? "veh_screen"; if (s == null) m = rig.Materials.Another(name); else { m = rig.Materials.Another(name, s); m.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.022f)); m.SetFloat("_Smoothness", 0.86f); m.SetFloat("_Metallic", 0f); } rig.Materials.Keep(m); rig.Materials.Give(j.Node, name, m); return m;
        }

        public void Frame(VehicleRig rig, GameContext g, in FrameInfo f, bool seated)
        {
            VehicleState s = rig.State; float dt = f.SimDt; bool volts = s.BatteryVoltage > 7.5f && s.PartDamage[(int)VehiclePart.Electrics] < 0.92f, key = volts && (s.Controls.Ignition || s.EngineRunning), near = seated || rig.Distance < 14f; Wipe(rig); if (!near) return;
            float shake = rig.Tremble, jolt = rig.Motion.Acceleration.y * 0.02f; for (int i = 0; i < _needles.Length; i++) Point(rig, ref _needles[i], key, dt, f.Time, shake, jolt, i);
            if (_wheel != null)
            {
                // The rim shakes with the front wheels' hop and with whatever kicks back through the box.
                float kick = 0f; for (int i = 0; i < 2; i++) kick += Mathf.Clamp((s.Wheels[i].LatForce - s.Wheels[1 - i].LatForce) * 1e-5f, -0.02f, 0.02f) * (i == 0 ? 1f : -1f); if (dt > 0f) _wheelShake.Step(kick, 46f, 0.35f, dt);
                float deg = -(rig.Motion.SteerWheel + _wheelShake.Value) * Mathf.Rad2Deg; if (!(Mathf.Abs(deg - _wheelSent) < 0.01f)) { _wheelSent = deg; _wheel.Turn(Vector3.forward, deg); }
            }
            float dash = rig.Lamps.Dash; if (_dials != null && Mathf.Abs(dash - _sentDash) > 0.004f) { _dials.SetColor(Emission, DialLight * (0.055f * dash * dash)); if (_pointers != null) _pointers.SetColor(Emission, NeedleLight * (0.30f * dash * dash)); }
            _sentDash = dash; float radio = key ? 1f : 0f; if (_radio != null && radio != _sentRadio) { _sentRadio = radio; _radio.SetColor(Emission, new Color(0.18f, 0.72f, 0.52f) * (0.16f * radio)); }
            _lamps?.Frame(rig, key, f.Time); Tablet(rig, g, in f, volts);
        }

        /// <summary>A needle sticks until its spring is wound up far enough, then hops; the hop overshoots a little and the glass-smooth motion that software draws never happens.</summary>
        void Point(VehicleRig rig, ref Needle n, bool key, float dt, double time, float tremble, float jolt, int row)
        {
            VehicleState s = rig.State; float v = 0f;
            switch (n.What)
            {
                case Reads.Rpm: v = key ? Mathf.Max(0f, rig.Motion.EngineRpm) / 6000f : 0f; break;
                case Reads.Speed: { float spin = 0f; int c = 0; for (int i = 0; i < 4; i++) if (!s.Wheels[i].Detached) { spin += Mathf.Abs(rig.Motion.Wheels[i].SpinRate) * s.Def.Wheels[i].Radius; c++; } v = c > 0 ? spin / c * 2.23694f / 120f : 0f; break; }
                case Reads.Fuel: v = key ? Mathf.Clamp01(s.Fuel / Mathf.Max(1f, s.Def.FuelCapacity)) + Mathf.Clamp(rig.Motion.Acceleration.z * 0.006f, -0.03f, 0.03f) : 0f; break;                       // the float in the tank feels the brakes
                case Reads.Oil: v = key && s.EngineRunning ? (Mathf.Min(62f, 14f + s.EngineRpm * 0.0125f) - Mathf.Clamp((s.OilTemp - 90f) * 0.25f, 0f, 16f)) / 80f * (1f - 0.8f * Mathf.Clamp01(s.PartDamage[(int)VehiclePart.Engine] * 1.3f - 0.4f)) : 0f; break;
                case Reads.Temp: v = key ? Mathf.Clamp01((s.CoolantTemp - 40f) / 85f) : 0f; break; case Reads.Volts: v = key ? Mathf.Clamp01((s.BatteryVoltage - 8f) / 10f) : 0f; break;
            }
            float want = Mathf.LerpUnclamped(n.From, n.To, Mathf.Clamp(v, -0.01f, 1.03f)); if (float.IsNaN(n.Held) || rig.Motion.Jumped) { n.Held = want; n.Move.Value = want; n.Move.Velocity = 0f; }
            if (Mathf.Abs(want - n.Held) > n.Stick * (1f - 0.6f * tremble)) n.Held = want; if (dt > 0f) { n.Move.Velocity += (jolt * (n.What == Reads.Speed ? 5f : 2f)) * dt * n.Omega; n.Move.Step(n.Held, n.Omega, n.Zeta, dt); }
            float deg = Mathf.Clamp(n.Move.Value, n.From - 1.5f, n.To + 3f) + tremble * 0.35f * SimNoise.Time1(time * 23.0 + row * 13.7, 5u); if (Mathf.Abs(deg - n.Sent) < 0.03f) return; n.Sent = deg; n.Joint.Turn(Vector3.forward, -deg);
        }

        /// <summary>
        /// The arms follow the crank of the motor. On a wet windshield they glide; on a dry one the rubber sticks and lets go every few degrees, which depends on where the arm is, not on a clock, so a stopped
        /// wiper is still. The reversal at the top bends the arm a little further.
        /// </summary>
        void Wipe(VehicleRig rig)
        {
            if (_wiperL == null && _wiperR == null) return; VehicleState s = rig.State; float p = rig.Motion.WiperPhase, dry = Mathf.Clamp01(1f - s.GlassWater * 9f); if (Mathf.Abs(p - _wipeSent) < 0.0004f) return; bool up = p > _wipeSent; _wipeSent = p; float deg = p * 91f, t = Mathf.Repeat(deg, 3.4f) / 3.4f;
            float chatter = dry * Mathf.Clamp01(p * 12f) * ((up ? t : 1f - t) - 0.5f) * 1.9f, bad = rig.State.PartDamage[(int)VehiclePart.Windshield]; if (_wiperL != null) { _wiperL.Show(!s.PartMissing[(int)VehiclePart.Windshield] || rig.Hash(41) > 0.5f); _wiperL.Turn(Quaternion.AngleAxis(deg + chatter, Vector3.up) * Quaternion.Euler(0f, 0f, bad > 0.7f ? (bad - 0.7f) * 18f : 0f)); }
            _wiperR?.Turn(Vector3.up, deg * 0.985f + chatter * 0.8f);
        }

        void Tablet(VehicleRig rig, GameContext g, in FrameInfo f, bool volts)
        {
            if (_screen == null) return; float dark = 1f; if (g.Sim.Player?.State != null && g.Sim.Player.State.Vehicle != rig.State.Id) dark = 0f; Texture picture = g.TabletPicture; if (picture == null && dark > 0f) picture = _tablet.Picture(g, rig, in f);
            // An LCD is as bright as it is set to be: about a quarter of a white card in the open. At night its owner turns it down.
            float level = picture == null ? 0f : dark * 0.26f * (1f - 0.62f * rig.Lamps.Dash); if (!ReferenceEquals(picture, _shown)) { _shown = picture; _screen.SetTexture(EmissionMap, picture); }
            if (Mathf.Abs(level - _sentScreen) > 0.002f) { _sentScreen = level; _screen.SetColor(Emission, Color.white * level); }
            if (level > 0.02f && rig.Distance < 12f) { LocalLight l = LocalLight.Spot(_glow.Node.position - _glow.Node.forward * 0.03f, -_glow.Node.forward, new Color(0.55f, 0.75f, 0.9f) * (level * 0.012f), 1.4f, 30f, 85f); l.Importance = 1.2f; g.Lights.Submit(in l); }
        }
        Texture _shown; readonly VehicleJoint _glow;

        public void Destroy() { _tablet?.Destroy(); _lamps?.Destroy(); }
    }
}
