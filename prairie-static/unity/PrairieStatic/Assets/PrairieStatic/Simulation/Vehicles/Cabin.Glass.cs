using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class Cabin
    {
        /// <summary>Wiper crank position in strokes there and back, wait before the next intermittent stroke, battery charge 0..1, cabin air temperature, deg C, and water vapour, g/kg.</summary>
        float _crank, _wait, _charge = 1f, _warm = float.NaN, _vapour; double _strokes; float _puddle;

        /// <summary>Everything between the driver's eyes and the road, and the current that keeps it clear.</summary>
        void Glass(Rig r, SimContext ctx, double time, float dt)
        {
            VehicleState s = r.S; ref AtmosphereSample air = ref r.Air.Air; bool weather = ctx?.Weather != null;
            // The cabin runs before the aerodynamics, so on a vehicle's first tick nobody has looked at the air yet.
            if (weather && !(air.Pressure > 1000f)) { Vec3 at = r.ToWorld(r.Air.At[0]); air = ctx.Weather.SampleAtmosphere(at, MathF.Max(0.05f, ctx.Terrain == null ? at.Y : at.Y - ctx.Terrain.Height(at.X, at.Z)), time); }
            float outside = weather ? air.Temperature : 20f, dew = weather ? MathF.Min(air.Dewpoint, outside) : 8f, rain = weather ? air.RainRate + 0.4f * air.HailRate : 0f;
            float wiring = 1f - s.PartDamage[(int)VehiclePart.Electrics]; bool live = wiring > 0.25f; if (weather && rain > 0f && Covered(r, ctx)) rain = 0f;

            // Current: alternator while the engine turns, otherwise a 70 Ah battery that starts at the same place every used truck does.
            bool blower = s.Controls.Defrost && live, wiping = s.Controls.Wipers != WiperMode.Off; float amps = 1.2f + (s.Controls.Headlights ? 9f : 0f) + (s.Controls.HighBeams ? 6f : 0f) + (s.Controls.LightBar ? 11f : 0f) + (s.Controls.Signal != TurnSignal.Off ? 2f : 0f) + (wiping ? 5f : 0f) + (blower ? 14f : 0f) + (s.Controls.Horn ? 6f : 0f) + (s.Controls.Ignition ? 8f : 0f);
            if (s.EngineRunning && live) { _charge = MathF.Min(1f, _charge + (120f * MathX.SmoothStep(400f, 1500f, s.EngineRpm) + 20f - amps) * dt / 252000f); s.BatteryVoltage += (14.1f - 0.004f * amps - s.BatteryVoltage) * MathX.Approach(dt, 0.4f); }
            else
            {
                bool cranking = s.Controls.Ignition && !s.EngineRunning && s.EngineRpm > 60f && s.EngineRpm < 450f; float draw = amps + (cranking ? 190f : 0f); _charge = MathF.Max(0f, _charge - draw * dt / 252000f);
                float rest = 11.6f + 1.1f * _charge - 1.8f * MathX.Saturate(1f - _charge * 8f); s.BatteryVoltage += (MathF.Max(0f, rest - draw * 0.009f) * (live ? 1f : 0.4f) - s.BatteryVoltage) * MathX.Approach(dt, 0.15f);
            }
            float power = live ? MathX.Saturate((s.BatteryVoltage - 8f) / 4.5f) * MathX.Saturate(wiring * 2f) : 0f;

            float swept = Wipe(s, power, dt); s.WiperTime += swept;

            // Water on the screen: rain meets the glass at the speed of the truck, more of it the faster it goes. Fast air drags it off, blades take 85 % a pass.
            float ahead = MathF.Max(0f, -r.Air.Flow[0].Z), film = rain / 3600f * (0.76f + 0.645f * ahead / 7f) / 0.12f, wetRoad = 0f, deep = 0f; for (int i = 0; i < 2 && i < s.Wheels.Length; i++) { deep = MathF.Max(deep, s.Wheels[i].Contact ? s.Wheels[i].WaterDepth : 0f); }
            if (ctx?.Ground != null) wetRoad = ctx.Ground.Wetness(s.Body.Position.X, s.Body.Position.Z); float speed = MathF.Abs(s.Speed); film += wetRoad * 0.10f * MathX.SmoothStep(12f, 32f, speed) + Traffic(r, ctx, wetRoad);
            // Hitting standing water throws a sheet over the hood.
            float splash = deep * MathF.Max(0f, speed - 6f); if (splash > 0.35f && _puddle < 0.1f) s.GlassWater = MathF.Min(1f, s.GlassWater + MathX.Saturate(splash * 0.5f)); _puddle += (deep - _puddle) * MathX.Approach(dt, 0.5f);
            float off = 0.03f + 0.35f * MathX.SmoothStep(16f, 38f, ahead) + (rain < 0.2f ? 0.01f : 0f); s.GlassWater = MathX.Saturate((s.GlassWater + film * dt) / (1f + (film + off) * dt)); s.GlassWater *= 1f - 0.85f * MathF.Min(1f, swept * 2f);

            // Dirt settles out of dusty air and gravel spray; rain and the blades wash it off, dry blades only smear it.
            float dust = weather ? air.Dust : 0f, soil = 0f; for (int i = 0; i < s.Wheels.Length; i++) if (s.Wheels[i].Contact && (s.Wheels[i].Surface == SurfaceType.Gravel || s.Wheels[i].Surface == SurfaceType.Dirt || s.Wheels[i].Surface == SurfaceType.Clay)) soil += 0.25f;
            float settle = 0.004f * dust * (1f + 0.2f * ahead) + 0.00018f * soil * MathX.SmoothStep(4f, 20f, speed) * (1f + 2f * s.MudLevel); s.GlassDirt = MathX.Saturate(s.GlassDirt + settle * (1f - s.GlassDirt) * dt); if (s.GlassWater > 0.05f) s.GlassDirt *= 1f - MathF.Min(1f, (0.012f * s.GlassWater + 0.0f) * dt + 0.22f * swept);

            Fog(r, s, outside, dew, power, blower, dt);
        }

        /// <summary>Turns the crank and returns how much of a full there-and-back it moved. Switched off mid-stroke it finishes and parks.</summary>
        float Wipe(VehicleState s, float power, float dt)
        {
            float rate = 0f; bool parked = _crank <= 0f;
            switch (s.Controls.Wipers)
            {
                case WiperMode.Low: rate = 0.75f; break; case WiperMode.High: rate = 1.1f; break;
                case WiperMode.Intermittent: if (parked) { _wait -= dt; if (_wait <= 0f) { rate = 0.75f; _wait = 4.5f; } } else rate = 0.75f; break;
                default: _wait = 0f; if (!parked) rate = 0.75f; break;
            }
            // Dry glass drags on the rubber; weak current turns the motor slowly.
            rate *= power * (s.GlassWater < 0.04f ? 0.88f : 1f); if (s.PartDamage[(int)VehiclePart.Windshield] >= 0.999f) rate *= 0.6f; if (rate <= 0f) return 0f;
            float turned = rate * dt; _crank += turned; if (_crank >= 1f) { _crank -= 1f; _strokes += 1.0; if (s.Controls.Wipers == WiperMode.Off || s.Controls.Wipers == WiperMode.Intermittent) _crank = 0f; }
            s.WiperPhase = 0.5f - 0.5f * MathF.Cos(MathX.TwoPi * _crank); return turned;
        }

        /// <summary>Spray from a vehicle close ahead on a wet road.</summary>
        static float Traffic(Rig r, SimContext ctx, float wet)
        {
            if (wet < 0.25f || ctx.Vehicles == null) return 0f; var all = ctx.Vehicles.All; float sum = 0f; Vec3 at = r.S.Body.Position;
            for (int i = 0; i < all.Count; i++) { VehicleState o = all[i]; if (o == r.S) continue; float v = MathF.Abs(o.Speed); if (v < 10f) continue; Vec3 d = r.Rot.InverseRotate(o.Body.Position - at); if (d.Z < 3f || d.Z > 45f || MathF.Abs(d.X) > 6f) continue; sum += wet * MathX.SmoothStep(10f, 28f, v) * (1f - d.Z / 45f) * (1f - MathF.Abs(d.X) / 6f); }
            return 0.5f * sum;
        }
        static bool Covered(Rig r, SimContext ctx) => ctx.Structures != null && ctx.Structures.IsSheltered(r.S.Body.Position + new Vec3(0f, 1f, 0f), out _, out _);

        /// <summary>
        /// Fog is dew: it forms when the inside of the glass is colder than the dew point of the cabin air. People and wet clothes add vapour, an open door or
        /// broken pane swaps the air, the defroster dries and warms it.
        /// </summary>
        void Fog(Rig r, VehicleState s, float outside, float dew, float power, bool blower, float dt)
        {
            float fresh = Vapour(dew); if (float.IsNaN(_warm)) { _warm = outside + 1f; _vapour = Vapour(MathF.Min(dew, outside - 1f)); }
            float open = 0f; for (VehiclePart d = VehiclePart.DoorFL; d <= VehiclePart.DoorRR; d++) open += s.PartMissing[(int)d] ? 1f : s.DoorOpen[(int)d]; for (VehiclePart g = VehiclePart.GlassFL; g <= VehiclePart.GlassRR; g++) if (s.PartDamage[(int)g] >= 0.999f) open += 0.4f; if (s.PartDamage[(int)VehiclePart.Windshield] >= 0.999f || s.PartDamage[(int)VehiclePart.RearGlass] >= 0.999f) open += 1f;
            int people = 0; for (int i = 0; s.Occupants != null && i < s.Occupants.Length; i++) if (s.Occupants[i] >= 0) people++;
            float wind = r.Air.Flow[0].Length, leak = 0.0012f + 0.00012f * wind + open * (0.12f + 0.04f * wind), fan = blower ? power * 0.045f : 0f, wetClothes = s.GlassWater > 0.1f ? 1.6f : 1f;
            // 4 kg of cabin air; a person gives off about 0.03 g/s of water, more in wet clothes.
            _vapour += (fresh - _vapour) * MathX.Approach(dt, 1f / leak) + people * 0.03f * wetClothes / 4f * dt; if (fan > 0f) _vapour += (MathF.Min(_vapour, 6.5f) - _vapour) * fan * dt;
            float heat = s.EngineRunning ? MathX.SmoothStep(45f, 80f, s.CoolantTemp) : 0f; _warm += (outside - _warm) * (0.004f + leak) * dt + people * 0.012f * dt + (blower ? (outside + 14f * heat - _warm) * fan * dt : 0f); if (!blower && _warm > 23f) _warm += (23f - _warm) * 0.006f * dt * (s.EngineRunning ? 1f : 0f);
            // Rain cools the pane to the outside air; the defroster warms it from within.
            float pane = outside + (_warm - outside) * (0.32f - 0.18f * MathX.Saturate(s.GlassWater * 3f)) + (blower ? 15f * heat * power : 0f), edge = DewPoint(_vapour) - pane;
            s.GlassFog = edge > 0f ? s.GlassFog + edge * 0.010f * (1f - s.GlassFog) * dt : s.GlassFog + edge * (0.006f + fan * 0.35f + 0.03f * open) * (0.15f + s.GlassFog) * dt; if (s.PartDamage[(int)VehiclePart.Windshield] >= 0.999f) s.GlassFog = 0f; s.GlassFog = MathX.Saturate(s.GlassFog);
        }
        /// <summary>Mixing ratio at saturation, g/kg, near 960 hPa (Magnus), and back.</summary>
        static float Vapour(float dewpoint) { float e = 6.112f * MathF.Exp(17.62f * dewpoint / (243.12f + dewpoint)); return 622f * e / (960f - e); }
        static float DewPoint(float gramsPerKilo) { float e = 960f * gramsPerKilo / (622f + gramsPerKilo), l = MathF.Log(MathF.Max(0.01f, e) / 6.112f); return 243.12f * l / (17.62f - l); }

        void SaveGlass(SaveNode n) => n.Set("crank", _crank).Set("wait", _wait).Set("charge", _charge).Set("warm", float.IsNaN(_warm) ? -999f : _warm).Set("vapour", _vapour).Set("strokes", _strokes).Set("puddle", _puddle);
        void LoadGlass(SaveNode n) { _crank = n.GetFloat("crank"); _wait = n.GetFloat("wait"); _charge = n.GetFloat("charge", 1f); _warm = n.GetFloat("warm", -999f); if (_warm < -900f) _warm = float.NaN; _vapour = n.GetFloat("vapour"); _strokes = n.GetDouble("strokes"); _puddle = n.GetFloat("puddle"); }
    }
}
