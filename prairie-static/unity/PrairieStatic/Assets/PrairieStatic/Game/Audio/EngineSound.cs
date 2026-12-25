using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// Engine and driveline. Recordings at seven steady speeds, each pulling and trailing, heard from the seat (intake, firewall, floor) and from
    /// outside (exhaust, fan). At any moment two speeds, one or two loads and one or two places sound: four to eight voices at most.
    /// </summary>
    internal sealed class EngineSound
    {
        static readonly int[] Speeds = { 650, 1000, 1500, 2200, 3000, 4200, 5200 };
        Ladder _onIn, _offIn, _onOut, _offOut; Emitter _gearbox, _axle, _fan; bool _running, _first; float _rpm, _load, _up, _inside, _limp, _knock; int _gear; double _startedAt; int _id = -1;

        static Ladder Bank(SoundField f, Hearing h, string load, string place) { var n = new string[Speeds.Length]; for (int i = 0; i < n.Length; i++) n[i] = "engine_" + Speeds[i] + "_" + load + "_" + place; return new Ladder(f, h, SoundGroup.Vehicle, 1f, n); }
        public void Open(SoundField f)
        {
            _onIn = Bank(f, Hearing.Close, "on", "in"); _offIn = Bank(f, Hearing.Close, "off", "in"); _onOut = Bank(f, Hearing.World, "on", "out"); _offOut = Bank(f, Hearing.World, "off", "out"); _gearbox = f.Loop("trans_whine", Hearing.Close); _axle = f.Loop("diff_whine", Hearing.Close); _fan = f.Loop("cab_fan_low", Hearing.Close); _first = true; _id = -1; _limp = 0f; _up = 0f;
        }
        public void Hush() { _onIn.Silence(); _offIn.Silence(); _onOut.Silence(); _offOut.Silence(); _gearbox?.Silence(); _axle?.Silence(); _fan?.Silence(); }

        public void Frame(SoundScene s, VehicleState v)
        {
            float dt = s.SimDt; if (_id != v.Id) { _id = v.Id; _first = true; } Vector3 bay = s.OnTruck(0f, 0.95f, v.Def.Wheelbase * 0.5f + 0.1f), pipe = s.OnTruck(0.75f, 0.45f, -v.Def.Wheelbase * 0.5f - 0.9f);
            if (_first) { _running = v.EngineRunning; _rpm = v.EngineRpm; _load = v.EngineLoad; _gear = v.Gear; _up = _running ? 1f : 0f; _inside = s.InCab ? 1f : 0f; _startedAt = -100; _first = false; }
            Turn(s, v, bay);
            // The crankshaft's inertia is in the simulation already; this only takes the steps out of 60 ticks a second.
            _rpm += (v.EngineRpm - _rpm) * Conv.Follow(dt, 0.035f); _load += (Mathf.Clamp01(v.EngineLoad) - _load) * Conv.Follow(dt, 0.09f); _inside += ((s.InCab ? 1f : 0f) - _inside) * Conv.Follow(s.RealDt, 0.12f);
            _up = Mathf.MoveTowards(_up, _running && s.Time - _startedAt > 2.0 ? 1f : 0f, dt / (_running ? 0.5f : 0.12f));
            if (_up <= 0.001f || _rpm < 150f) { Hush(); Fan(s, v); return; }

            // Boiled dry or beaten up it misses: the pitch sags and single cylinders drop out.
            float hurt = Mathf.Max(v.PartDamage[(int)VehiclePart.Engine], Mathf.Max(0.8f * v.PartDamage[(int)VehiclePart.Radiator], Mathf.Clamp01((v.CoolantTemp - 112f) / 14f))); _limp += (hurt - _limp) * Conv.Follow(dt, 1.5f);
            if (_limp > 0.15f && s.Chance(7f * _limp)) _knock = 1f; _knock *= Mathf.Exp(-dt / 0.05f); float sag = 1f - 0.05f * _limp * _knock, miss = -7f * _limp * _knock, rpm = Mathf.Max(350f, _rpm * sag);
            float on = Mathf.Sin(Mathf.Clamp01(0.08f + _load) * 1.5707963f), off = Mathf.Cos(Mathf.Clamp01(0.08f + _load) * 1.5707963f), up = Db.FromAmplitude(_up) + miss, seat = _inside, street = Mathf.Max(1f - _inside, Mathf.Sqrt(s.CabOpen) * 0.9f);
            if (seat > 0.02f) { float g = up + Db.FromAmplitude(seat); _onIn.Set(rpm, g + Db.FromAmplitude(on), bay, 0.9f, 0.55f); _offIn.Set(rpm, g + Db.FromAmplitude(off), bay, 0.9f, 0.55f); } else { _onIn.Silence(); _offIn.Silence(); }
            if (street > 0.05f && (!s.InCab || s.CabOpen > 0.05f)) { float g = up + Db.FromAmplitude(1f - 0.4f * _inside); Vector3 at = Vector3.Lerp(bay, pipe, 0.35f + 0.4f * _load); _onOut.Set(rpm, g + Db.FromAmplitude(on), at, 0.8f, 0.15f); _offOut.Set(rpm, g + Db.FromAmplitude(off), at, 0.8f, 0.15f); } else { _onOut.Silence(); _offOut.Silence(); }

            float kmh = Mathf.Abs(v.Speed) * 3.6f; if (_gearbox != null) if (kmh > 6f && s.InCab) { bool low = v.Drive == DriveMode.FourLow; float r = kmh / _gearbox.Sound.Tag * (low ? 2.6f : v.Gear < 0 ? 2.1f : 1f); _gearbox.Set(_gearbox.Sound.Spl + 16f * Mathf.Log10(Mathf.Max(0.1f, r)) + 5f * _load - 3f + (low || v.Gear < 0 ? 7f : 0f), s.OnTruck(0f, 0.6f, 0.3f), 0.5f, Mathf.Clamp(r, 0.2f, 2.4f)); } else _gearbox.Silence();
            if (_axle != null) if (kmh > 25f && s.InCab) _axle.Set(_axle.Sound.Spl + 20f * Mathf.Log10(kmh / 100f) + 3f * Mathf.Abs(_load - 0.3f), s.OnTruck(0f, 0.4f, -1.2f), 0.4f, Mathf.Clamp(kmh / 100f, 0.25f, 1.7f)); else _axle.Silence();
            if (v.Gear != _gear) { if (!s.Frozen) { float jerk = 0.3f + _load; s.Field.Shot(s.Bank.Pick("driveline_clunk"), s.OnTruck(0f, 0.4f, -0.8f), 9f * Mathf.Log10(jerk), 0.4f, 0.94f + 0.12f * s.Next(), 22000f, 0.4f, s.InCab ? Hearing.Close : Hearing.World); } _gear = v.Gear; }
            Fan(s, v);
        }

        void Turn(SoundScene s, VehicleState v, Vector3 bay)
        {
            if (v.EngineRunning == _running) return; string place = s.InCab ? "in" : "out"; var hearing = s.InCab ? Hearing.Close : Hearing.World;
            if (v.EngineRunning) { var d = s.Bank.Find("engine_start_" + place); s.Field.Shot(d, bay, 0f, 0.9f, 1f, 22000f, 0.4f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); _startedAt = d == null ? -100 : s.Time; }
            else { bool stalled = v.Controls.Ignition; s.Field.Shot(s.Bank.Find((stalled ? "engine_stall_" : "engine_stop_") + place), bay, 0f, 0.9f, 1f, 22000f, 0.4f, hearing, 0f, 0f, 0f, SoundGroup.Vehicle); }
            _running = v.EngineRunning;
        }
        void Fan(SoundScene s, VehicleState v) { if (_fan == null) return; if (s.InCab && v.Controls.Ignition && v.BatteryVoltage > 9f && v.PartDamage[(int)VehiclePart.Electrics] < 0.9f) _fan.Set(_fan.Sound.Spl + (v.Controls.Defrost ? 9f : 0f), s.OnTruck(0f, 1.25f, 1f), 1.2f, v.Controls.Defrost ? 1.12f : 0.95f); else _fan.Silence(); }
        /// <summary>For tests: the engine as the ears have it, rev/min and pull 0..1.</summary>
        public float Rpm => _rpm; public float Load => _load; public bool Idle => _up <= 0.001f;
    }
}
