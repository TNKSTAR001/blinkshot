using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>What the four tyres do on what they stand on: rolling, sliding, spinning, throwing water and stones, thumping over edges.</summary>
    internal sealed class TyreSound
    {
        enum Ground { Dry, Wet, Gravel, Dirt, Bridge, Mud, Count }
        readonly Ladder[] _roll = new Ladder[(int)Ground.Count]; readonly float[] _share = new float[(int)Ground.Count], _now = new float[(int)Ground.Count]; Emitter _skidDry, _skidWet, _skidLoose, _spin, _flat, _spray, _plane, _rattle, _loose; float _dry, _wet, _slide, _mudSpin, _water, _lift, _shake;
        struct Wheel { public float Compression, Speed, Peak, Rest, Water; public bool Valid; } readonly Wheel[] _wheels = new Wheel[8]; int _id = -1, _tick = -1; double _time; float _splashRest, _pings;

        static Ladder Roll(SoundField f, string on) => new Ladder(f, Hearing.Close, SoundGroup.Vehicle, 0.45f, "tyre_" + on + "_slow", "tyre_" + on + "_mid", "tyre_" + on + "_fast");
        public void Open(SoundField f)
        {
            _roll[0] = Roll(f, "asphalt_dry"); _roll[1] = Roll(f, "asphalt_wet"); _roll[2] = Roll(f, "gravel"); _roll[3] = Roll(f, "dirt"); _roll[4] = Roll(f, "bridge"); _roll[5] = Roll(f, "mud"); var h = Hearing.Close;
            _skidDry = f.Loop("tyre_skid_asphalt", h); _skidWet = f.Loop("tyre_skid_wet", h); _skidLoose = f.Loop("tyre_skid_loose", h); _spin = f.Loop("tyre_spin_mud", h); _flat = f.Loop("tyre_flat", h); _spray = f.Loop("tyre_spray", h); _plane = f.Loop("tyre_hydroplane", h); _rattle = f.Loop("body_rattle_light", h); _loose = f.Loop("body_rattle_heavy", h);
            _id = -1; _dry = _wet = _slide = _mudSpin = _water = _lift = _shake = 0f; System.Array.Clear(_share, 0, _share.Length);
        }
        public void Hush() { foreach (var l in _roll) l.Silence(); _skidDry?.Silence(); _skidWet?.Silence(); _skidLoose?.Silence(); _spin?.Silence(); _flat?.Silence(); _spray?.Silence(); _plane?.Silence(); _rattle?.Silence(); _loose?.Silence(); }

        // The recordings are made beside the wheel. Through the floor most of the treble stays outside.
        static void Lay(SoundScene s, Emitter e, float amount, float db, float pitch = 1f)
        {
            if (e == null) return; if (amount < 0.02f) { e.Silence(); return; } e.Hearing = s.InCab ? Hearing.Close : Hearing.World; e.Width = s.InCab ? 0.5f : 0f; float shut = 1f - s.CabOpen;
            e.Set(e.Sound.Spl + db + Db.FromAmplitude(amount) - (s.InCab ? 11f * shut : 0f), s.TruckPosition + Vector3.up * 0.3f, 0.3f, pitch, s.InCab ? Mathf.Lerp(16000f, 2300f, Mathf.Sqrt(shut)) : 22000f); e.Radius = s.InCab ? 6f : e.Sound.Radius;
        }

        public void Frame(SoundScene s, VehicleState v)
        {
            float dt = s.SimDt, speed = Mathf.Abs(v.Speed), kmh = speed * 3.6f; if (_id != v.Id) { _id = v.Id; for (int i = 0; i < _wheels.Length; i++) _wheels[i] = default; } System.Array.Clear(_now, 0, _now.Length);
            float load = 1f, dry = 0f, wet = 0f, slide = 0f, spin = 0f, water = 0f, lift = 0f, flat = 0f, gravel = 0f; int n = Mathf.Min(v.Wheels.Length, _wheels.Length);
            for (int i = 0; i < n; i++)
            {
                ref var w = ref v.Wheels[i]; if (w.Detached || !w.Contact) continue; float l = Mathf.Max(0f, w.Load); load += l; float x = w.ContactPoint.X, z = w.ContactPoint.Z, film = s.Sim.Ground != null ? s.Sim.Ground.Wetness(x, z) : 0f, deep = w.WaterDepth; int g; bool hard = false;
                switch (w.Surface)
                {
                    case SurfaceType.Asphalt: case SurfaceType.Concrete: hard = true; float t = Mathf.Clamp01((Mathf.Max(film, deep * 400f) - 0.35f) / 0.35f); _now[(int)Ground.Wet] += l * t; _now[(int)Ground.Dry] += l * (1f - t); g = -1; break;
                    case SurfaceType.Gravel: case SurfaceType.Rock: g = (int)Ground.Gravel; gravel += l; break; case SurfaceType.BridgeDeck: case SurfaceType.Metal: case SurfaceType.WoodFloor: g = (int)Ground.Bridge; hard = true; break;
                    case SurfaceType.Mud: g = (int)Ground.Mud; break; case SurfaceType.Clay: g = w.SinkDepth > 0.02f || film > 0.6f ? (int)Ground.Mud : (int)Ground.Dirt; break; default: g = w.SinkDepth > 0.03f ? (int)Ground.Mud : (int)Ground.Dirt; break;
                }
                if (g >= 0) _now[g] += l;
                // Speed at which rubber actually slides over the ground, m/s, once the tyre is past what it can hold.
                float rub = Mathf.Sqrt(Mathf.Pow(w.SlipRatio * Mathf.Max(speed, 1f), 2f) + Mathf.Pow(Mathf.Sin(w.SlipAngle) * speed, 2f)), past = Mathf.Clamp01((w.SlipFraction - 0.8f) / 0.35f) * Mathf.Clamp01(rub / 5f) * Mathf.Clamp01(l / 4000f);
                if (hard) { if (film > 0.5f || deep > 0.001f) wet = Mathf.Max(wet, past); else dry = Mathf.Max(dry, past); } else if (g == (int)Ground.Mud) spin = Mathf.Max(spin, past); else slide = Mathf.Max(slide, past);
                water += 0.25f * Mathf.Clamp01(deep / 0.006f + (hard ? 0.5f * Mathf.Clamp01((film - 0.6f) / 0.4f) : 0f)); lift = Mathf.Max(lift, w.Hydroplane); if (w.Pressure01 < 0.35f || w.Punctured) flat = Mathf.Max(flat, 1f - w.Pressure01); if (dt > 0f) Dip(s, v, i, ref w);
            }
            _time = s.Time; _tick = s.Sim.Tick; for (int i = 0; i < _share.Length; i++) _share[i] += (_now[i] / load - _share[i]) * Conv.Follow(dt, 0.12f);
            // Two surfaces at most: one wheel on the shoulder is heard, a third kind of ground is not.
            int a = 0; for (int i = 1; i < _share.Length; i++) if (_share[i] > _share[a]) a = i; int b = -1; for (int i = 0; i < _share.Length; i++) if (i != a && (b < 0 || _share[i] > _share[b])) b = i;
            float shut = 1f - s.CabOpen, muffled = s.InCab ? Mathf.Lerp(16000f, 2300f, Mathf.Sqrt(shut)) : 22000f; for (int i = 0; i < _roll.Length; i++) { if (i != a && i != b || _share[i] < 0.05f || kmh < 1.5f) { _roll[i].Silence(); continue; } _roll[i].Move(s.InCab ? Hearing.Close : Hearing.World, s.InCab ? 6f : 0f); _roll[i].Set(Mathf.Max(3f, kmh), Db.FromAmplitude(Mathf.Sqrt(_share[i])) - (s.InCab ? 11f * shut : 0f), s.TruckPosition + Vector3.up * 0.3f, 0.3f, s.InCab ? 0.5f : 0f, 1f, muffled); }

            _dry += (dry - _dry) * Conv.Follow(dt, 0.05f); _wet += (wet - _wet) * Conv.Follow(dt, 0.06f); _slide += (slide - _slide) * Conv.Follow(dt, 0.08f); _mudSpin += (spin - _mudSpin) * Conv.Follow(dt, 0.12f); _water += (water - _water) * Conv.Follow(dt, 0.15f); _lift += (lift - _lift) * Conv.Follow(dt, 0.12f);
            Lay(s, _skidDry, _dry, 0f, 0.86f + 0.22f * Mathf.Clamp01(speed / 30f)); Lay(s, _skidWet, _wet, 0f); Lay(s, _skidLoose, _slide, 0f, 0.9f + 0.2f * Mathf.Clamp01(speed / 25f)); Lay(s, _spin, _mudSpin, 0f); Lay(s, _spray, _water, 34f * Mathf.Log10(Mathf.Max(2f, kmh) / 75f), 0.85f + 0.3f * Mathf.Clamp01(kmh / 110f)); Lay(s, _plane, _lift * Mathf.Clamp01(kmh / 60f), 0f); Lay(s, _flat, flat * Mathf.Clamp01(kmh / 12f), 20f * Mathf.Log10(Mathf.Max(5f, kmh) / 50f), Mathf.Clamp(kmh / 40f, 0.35f, 1.8f));
            Rattle(s, v, kmh); if (dt > 0f) Stones(s, gravel / load, kmh, dt);
        }
        /// <summary>Suspension: every quick compression that stops is a thump, as hard as it was fast.</summary>
        void Dip(SoundScene s, VehicleState v, int i, ref WheelState w)
        {
            ref var m = ref _wheels[i]; float dt = (float)(s.Time - _time); if (!m.Valid || dt <= 0f || dt > 0.2f) { m.Compression = w.Compression; m.Valid = true; m.Water = w.WaterDepth; m.Speed = m.Peak = 0f; return; }
            if (_tick == s.Sim.Tick) return; float speed = (w.Compression - m.Compression) / dt; m.Compression = w.Compression; m.Rest -= dt; _shake += speed * speed * dt * 1.4f; if (speed > m.Peak) m.Peak = speed; float travel = i < v.Def.Wheels.Length ? v.Def.Wheels[i].Travel : 0.25f; Vector3 hub = i < v.Def.Wheels.Length ? s.OnTruck(v.Def.Wheels[i].HubLocal) : s.TruckPosition; var hearing = s.InCab ? Hearing.Close : Hearing.World;
            if (speed < 0.5f * m.Peak && m.Peak > 0.35f)
            {
                bool stop = w.Compression > 0.96f * travel && m.Peak > 0.6f; if (m.Rest <= 0f) { float hard = Mathf.Clamp(m.Peak / 2.4f, 0.12f, 1f); s.Field.Shot(stop ? s.Bank.Pick("susp_bottom") : s.Bank.Nearest("susp_thump", hard), hub, stop ? -3f + 4f * hard : -2f + 3f * s.Next(), 0.4f, 0.93f + 0.14f * s.Next(), 22000f, 0.35f, hearing, s.InCab ? 2f : 0f); m.Rest = 0.10f; } m.Peak = 0f;
            }
            else if (speed <= 0f) m.Peak = 0f;
            // Driving into standing water throws it up once; staying in it is the spray's business.
            if (w.WaterDepth > 0.05f && m.Water < 0.03f && Mathf.Abs(v.Speed) > 3f && s.Time > _splashRest) { _splashRest = (float)s.Time + 0.7f; s.Field.Shot(s.Bank.Pick("splash_truck"), hub, 22f * Mathf.Log10(Mathf.Abs(v.Speed) / 14f), 0.3f, 0.95f + 0.1f * s.Next(), s.InCab ? 5000f : 22000f, 0.3f, hearing); } m.Water = w.WaterDepth;
        }
        void Rattle(SoundScene s, VehicleState v, float kmh)
        {
            _shake *= Mathf.Exp(-s.SimDt * 1.4f); float rough = Mathf.Sqrt(Mathf.Max(0f, _shake)), hurt = 0f; for (int p = (int)VehiclePart.Hood; p <= (int)VehiclePart.BumperR; p++) if (!v.PartMissing[p] && (p < (int)VehiclePart.Windshield || p > (int)VehiclePart.GlassRR || p == (int)VehiclePart.DoorFL)) hurt = Mathf.Max(hurt, v.PartDamage[p]);
            float pace = 0.9f + 0.25f * Mathf.Clamp01(kmh / 90f); if (_rattle != null) if (rough > 0.04f && s.TruckDistance < 40f) _rattle.Set(_rattle.Sound.Spl + 24f * Mathf.Log10(rough / 0.45f) + (s.InCab ? 0f : -8f), s.OnTruck(0f, 1.1f, 0.6f), 1f, pace); else _rattle.Silence();
            if (_loose != null) if (rough > 0.05f && hurt > 0.12f) _loose.Set(_loose.Sound.Spl + 22f * Mathf.Log10(rough / 0.6f) + 12f * Mathf.Log10(hurt) + 4f, s.OnTruck(0f, 0.9f, 1.4f), 1f, pace); else _loose.Silence();
        }
        /// <summary>Gravel flung into the wheel wells: more of it, and harder, the faster it goes.</summary>
        void Stones(SoundScene s, float share, float kmh, float dt)
        {
            if (share < 0.2f || kmh < 18f) return; _pings += dt * share * 0.011f * Mathf.Pow(kmh, 1.5f); if (_pings < 1f) return; _pings = Mathf.Min(_pings - 1f, 1f) - 0.5f + s.Next() * 0.5f; var d = s.Bank.Pick("debris_body_small"); float side = s.Next() < 0.5f ? -0.8f : 0.8f, end = s.Next() < 0.35f ? 1.7f : -1.7f;
            s.Field.Shot(d, s.OnTruck(side, 0.5f, end), -19f + 15f * s.Next() * s.Next() + 8f * Mathf.Log10(kmh / 60f), 0.5f, 0.8f + 0.7f * s.Next(), s.InCab ? 3600f : 12000f, 0.2f, s.InCab ? Hearing.Close : Hearing.World, 2f, 0f, 0f, SoundGroup.Vehicle);
        }
        /// <summary>For tests: share of the wheels' load on gravel, and how hard rubber slides, 0..1.</summary>
        public float GravelShare => _share[(int)Ground.Gravel]; public float Sliding => Mathf.Max(_dry, Mathf.Max(_wet, _slide));
    }
}
