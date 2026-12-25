using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>The truck as a thing one sits in: engine and tyres, and everything on it that opens, sweeps, clicks, creaks, breaks and warns.</summary>
    internal sealed class TruckSound : SoundPart
    {
        readonly EngineSound _engine = new EngineSound(); readonly TyreSound _tyres = new TyreSound(); public EngineSound Engine => _engine; public TyreSound Tyres => _tyres;
        static readonly VehiclePart[] Doors = { VehiclePart.DoorFL, VehiclePart.DoorFR, VehiclePart.DoorRL, VehiclePart.DoorRR, VehiclePart.Tailgate, VehiclePart.Hood }; readonly float[] _door = new float[6], _doorSpeed = new float[6];
        Emitter _horn, _wiperMotor, _scrape; VehicleControls _was; float _phase, _phaseSpeed, _pressure, _popped, _belt, _chime; bool _first = true, _belted; int _id = -1, _beats; double _blink;

        public override void Open(SoundScene s)
        {
            _engine.Open(s.Field); _tyres.Open(s.Field); _horn = s.Field.Loop("horn_loop", Hearing.World); _wiperMotor = s.Field.Loop("wiper_motor", Hearing.Close); _scrape = s.Field.Loop("metal_scrape", Hearing.World); _first = true; _id = -1; _belt = -1f; _belted = true; _chime = 0f;
        }
        public override void Frame(SoundScene s)
        {
            var v = s.Truck; if (v == null) { _engine.Hush(); _tyres.Hush(); _horn?.Silence(); _wiperMotor?.Silence(); _scrape?.Silence(); _id = -1; return; } if (v.Id != _id) { _id = v.Id; _first = true; }
            _engine.Frame(s, v); _tyres.Frame(s, v); if (_first) { Remember(s, v); _first = false; return; } DoorsAndHatches(s, v); Wipers(s, v); Switches(s, v); Body(s, v); Belt(s, v); _was = v.Controls;
        }
        void Remember(SoundScene s, VehicleState v) { _was = v.Controls; _phase = v.WiperPhase; _phaseSpeed = 0f; _pressure = _popped = v.CabinPressureDelta; for (int i = 0; i < Doors.Length; i++) { _door[i] = v.DoorOpen[(int)Doors[i]]; _doorSpeed[i] = 0f; } }

        static Hearing Where(SoundScene s) => s.InCab ? Hearing.Close : Hearing.World;
        void Click(SoundScene s, string name, float db = 0f, float x = -0.05f, float y = 1.05f, float z = 0.75f) => s.Field.Shot(s.Bank.Pick(name), s.OnTruck(x, y, z), db + 3f * (s.Next() - 0.5f), 1f, 0.95f + 0.1f * s.Next(), 22000f, 0.25f, Where(s), 0f, 0f, 0f, SoundGroup.Vehicle);

        void DoorsAndHatches(SoundScene s, VehicleState v)
        {
            float dt = s.SimDt; if (dt <= 0f) return; string place = s.InCab ? "_in" : "_out";
            for (int i = 0; i < Doors.Length; i++)
            {
                float now = v.DoorOpen[(int)Doors[i]], was = _door[i], speed = (now - was) / dt; Vector3 at = i < 4 ? s.OnTruck(i % 2 == 0 ? -0.95f : 0.95f, 1.1f, i < 2 ? 0.4f : -0.6f) : i == 4 ? s.OnTruck(0f, 1f, -2.7f) : s.OnTruck(0f, 1.2f, 1.9f); var hearing = Where(s);
                if (was < 0.02f && now > 0.02f) s.Field.Shot(s.Bank.Pick(i < 4 ? "door_open" + place : i == 4 ? "tailgate_open" : "hood_open"), at, 0f, 1.1f, 0.96f + 0.08f * s.Next(), 22000f, 0.2f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle);
                else if (was > 0.02f && now <= 0.02f)
                {
                    float hard = Mathf.Clamp(-Mathf.Min(speed, _doorSpeed[i]) / 3.2f, 0.3f, 1.4f); bool slammed = i < 4 && hard > 0.9f && s.Resolved > 15f; string name = slammed ? "door_wind_slam" : i < 4 ? "door_close" + place : i == 4 ? "tailgate_close" : "hood_close"; s.Field.Shot(i < 4 && !slammed ? s.Bank.Nearest(name, Mathf.Clamp(hard, 0.55f, 1f), 0.1f) : s.Bank.Pick(name), at, 0f, 1.1f, 0.97f + 0.06f * s.Next(), 22000f, 0.2f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle);
                }
                _doorSpeed[i] = Mathf.Min(0f, Mathf.Lerp(_doorSpeed[i], speed, 0.5f)); _door[i] = now;
            }
        }

        /// <summary>The blades: one stroke out, one stroke back, each on its own sweep, and a stutter when the glass is nearly dry.</summary>
        void Wipers(SoundScene s, VehicleState v)
        {
            float dt = s.SimDt; if (dt <= 0f) return; float speed = (v.WiperPhase - _phase) / dt; bool fast = v.Controls.Wipers == WiperMode.High, moving = Mathf.Abs(speed) > 0.05f; if (_wiperMotor != null) if (moving) _wiperMotor.Set(_wiperMotor.Sound.Spl, s.OnTruck(0f, 1.05f, 1.15f), 1f, fast ? 1.25f : 1f); else _wiperMotor.Silence();
            bool starts = moving && (Mathf.Abs(_phaseSpeed) <= 0.05f || Mathf.Sign(speed) != Mathf.Sign(_phaseSpeed));
            if (starts)
            {
                var d = s.Bank.Find((fast ? "wiper_fast_" : "wiper_slow_") + (speed > 0f ? "out" : "back")); if (d != null) { float stroke = 1f / Mathf.Max(0.3f, Mathf.Abs(speed)) , pitch = d.Tag > 0f ? Mathf.Clamp(d.Tag / Mathf.Clamp(stroke, 0.25f, 1.1f), 0.85f, 1.2f) : 1f; s.Field.Shot(d, s.OnTruck(speed > 0f ? -0.35f : 0.35f, 1.3f, 1.1f), v.GlassWater > 0.25f ? 0f : 3f, 1.3f, pitch, 22000f, 0.5f, Where(s), 0f, 0f, 0f, SoundGroup.Vehicle); }
                if (v.GlassWater < 0.12f && s.Next() < 0.5f) s.Field.Shot(s.Bank.Pick("wiper_squeak"), s.OnTruck(0.2f, 1.35f, 1.1f), 0f, 1.3f, 0.93f + 0.14f * s.Next(), 22000f, 0.4f, Where(s), 0f, 0.08f, 0f, SoundGroup.Vehicle);
            }
            _phase = v.WiperPhase; _phaseSpeed = moving ? speed : 0f;
        }

        void Switches(SoundScene s, VehicleState v)
        {
            var c = v.Controls; bool dead = v.BatteryVoltage < 6f; if (_horn != null) { if (c.Horn && !dead) { _horn.Hearing = Where(s); _horn.Width = s.InCab ? 0.4f : 0f; _horn.Set(_horn.Sound.Spl - (s.InCab ? 14f : 0f), s.OnTruck(0f, 0.8f, 2.4f), 0.9f, 1f, s.InCab ? 5000f : 22000f); } else _horn.Silence(); }
            if (!s.InCab && s.TruckDistance > 12f) return; if (c.Ignition != _was.Ignition) Click(s, "key_turn", 0f, 0.1f, 0.95f, 0.8f); if (c.Headlights != _was.Headlights || c.HighBeams != _was.HighBeams) Click(s, "switch_rocker", 0f, -0.6f); if (c.Defrost != _was.Defrost || c.Wipers != _was.Wipers) Click(s, "switch_knob"); if (c.LightBar != _was.LightBar) Click(s, c.LightBar ? "switch_toggle_on" : "switch_toggle_off", 0f, 0.05f, 1.9f, 0.3f);
            if (c.Drive != _was.Drive) Click(s, "switch_heavy"); if (c.Gear != _was.Gear && c.Gear != GearRequest.ManualUp && c.Gear != GearRequest.ManualDown && _was.Gear != GearRequest.ManualUp && _was.Gear != GearRequest.ManualDown) Click(s, "gear_lever", 0f, 0.15f, 0.9f, 0.55f); if (c.Handbrake > 0.5f != _was.Handbrake > 0.5f) Click(s, c.Handbrake > 0.5f ? "handbrake_on" : "handbrake_off", 0f, 0.1f, 0.7f, 0.2f);
            // Relay under the dash, three beats every two seconds, like the lamps.
            if (c.Signal != TurnSignal.Off && !dead) { double beat = s.Time * 3.0; if (System.Math.Floor(beat) != System.Math.Floor(_blink)) Click(s, ((long)System.Math.Floor(beat) & 1) == 0 ? "indicator_tick" : "indicator_tock", 0f, -0.3f, 0.95f, 0.85f); _blink = beat; } else _blink = s.Time * 3.0;
        }

        void Body(SoundScene s, VehicleState v)
        {
            float speed = Conv.V(v.Body.Velocity).magnitude, dt = s.SimDt; bool drags = v.Rolled || Lost(v); if (_scrape != null) if (drags && speed > 0.8f && !v.Airborne) { _scrape.Hearing = Where(s); _scrape.Set(_scrape.Sound.Spl + 16f * Mathf.Log10(speed / 10f) - (s.InCab ? 6f : 0f), s.OnTruck(0f, 0.4f, 0f), 0.2f, Mathf.Clamp(0.8f + speed / 40f, 0.8f, 1.3f), s.InCab ? 6000f : 22000f); } else _scrape.Silence(); if (dt <= 0f) return;
            // The frame works when it twists: on rough ground, and standing broadside to a gale.
            float twist = Conv.V(v.Body.AngularVelocity).magnitude, lean = s.InCab ? Mathf.Clamp01((s.Resolved - 16f) / 26f) : 0f; if (s.InCab && s.Chance(0.9f * Mathf.Clamp01((twist - 0.12f) / 0.5f) + 1.1f * lean)) s.Field.Shot(s.Bank.Pick("cab_creak"), s.OnTruck(s.Next() < 0.5f ? -0.8f : 0.8f, 1.5f, 0.6f * (s.Next() - 0.4f)), -3f + 8f * Mathf.Max(lean, Mathf.Clamp01(twist)), 1.5f, 0.9f + 0.2f * s.Next(), 22000f, 0.2f, Hearing.Close);
            // Ears pop when the pressure falls faster than they follow: about 250 Pa within a few seconds.
            float outside = s.Air.PressureDeficit; _popped += (outside - _popped) * Conv.Follow(dt, 6f); if (Mathf.Abs(outside - _popped) > 280f) { _popped = outside; var d = s.Bank.Pick("pressure_pop"); if (d != null) s.Field.Flat(d, -4f, Hearing.Close, SoundGroup.Vehicle); }
        }
        static bool Lost(VehicleState v) { for (int i = 0; i < v.Wheels.Length; i++) if (v.Wheels[i].Detached) return true; return false; }

        /// <summary>Getting in: belt out, a click. Turning the key or rolling off with a door open earns the chime.</summary>
        void Belt(SoundScene s, VehicleState v)
        {
            if (!s.InCab) { _belt = -1f; _belted = false; _beats = 0; return; } float dt = s.SimDt; if (dt <= 0f) return;
            if (!_belted) { if (_belt < 0f) _belt = 1.5f; float was = _belt; _belt -= dt; if (was > 0.75f && _belt <= 0.75f) Click(s, "belt_pull", 0f, -0.8f, 1.3f, -0.1f); if (_belt <= 0f) { Click(s, "belt_latch", 0f, 0.1f, 0.7f, 0f); _belted = true; _belt = -1f; } }
            bool open = v.DoorOpen[(int)VehiclePart.DoorFL] > 0.05f || v.DoorOpen[(int)VehiclePart.DoorFR] > 0.05f, warn = v.Controls.Ignition && v.BatteryVoltage > 9f && (open || !_belted && v.EngineRunning); if (!warn) { _beats = 0; _chime = 0.4f; return; }
            if ((_chime -= dt) > 0f || _beats >= 6 || !s.Bank.Has("belt_chime")) return; _chime = 0.85f; _beats++; Click(s, "belt_chime", 0f, -0.3f, 1f, 0.9f);
        }

        public override void Event(SoundScene s, in SimEvent e)
        {
            if (e.Subject.Kind != EntityKind.Vehicle) return; bool mine = s.InCab && s.Truck != null && s.Truck.Id == e.Subject.Id; var hearing = mine ? Hearing.Close : Hearing.World; Vector3 at = Conv.V(e.Position); float low = mine ? 9000f : 22000f; if (at == Vector3.zero && s.Truck != null) at = s.TruckPosition;
            switch (e.Type)
            {
                case SimEventType.VehicleCollision: bool heavy = e.Value0 > 9000f || e.Value1 > 7f; s.Field.Shot(s.Bank.Pick(heavy ? "crash_heavy" : "crash_light"), at, Mathf.Clamp(10f * Mathf.Log10(Mathf.Max(60f, e.Value0) / (heavy ? 30000f : 3000f)), -14f, 5f), 0.8f, 0.94f + 0.12f * s.Next(), low, 0.3f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); break;
                case SimEventType.VehicleRollover: s.Field.Shot(s.Bank.Pick("rollover_hit"), at, 0f, 0.8f, 1f, low, 0.4f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); break;
                case SimEventType.VehicleLanded: s.Field.Shot(s.Bank.Pick("susp_bottom"), at, 2f, 0.4f, 0.95f, low, 0.4f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); s.Field.Shot(s.Bank.Pick("tyre_chirp"), at, -6f, 0.3f, 1f, low, 0.4f, hearing, 0f, 0.05f, 0f, SoundGroup.Vehicle); break;
                case SimEventType.VehicleGlassBroken: bool shield = e.Subject.Sub == (int)VehiclePart.Windshield; s.Field.Shot(s.Bank.Pick(shield ? "windshield_crack" : "glass_side_window"), at, shield ? 3f : 0f, 1.4f, 0.95f + 0.1f * s.Next(), 22000f, 0.15f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); s.Field.Shot(s.Bank.Pick("glass_tinkle"), at, 0f, 1f, 1f, 22000f, 0.3f, hearing, 0f, 0.35f, 0f, SoundGroup.Vehicle); break;
                case SimEventType.VehiclePartDamaged: if (e.Subject.Sub == (int)VehiclePart.Windshield && e.Value0 < 0.95f) s.Field.Shot(s.Bank.Pick("windshield_crack"), at, 0f, 1.4f, 0.95f + 0.1f * s.Next(), 22000f, 0.2f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); break;
                case SimEventType.TireFailed: s.Field.Shot(s.Bank.Pick("tyre_burst"), at, 0f, 0.3f, 1f, low, 0.2f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); break;
                case SimEventType.VehicleRecovered: _first = true; break;
            }
        }
    }
}
