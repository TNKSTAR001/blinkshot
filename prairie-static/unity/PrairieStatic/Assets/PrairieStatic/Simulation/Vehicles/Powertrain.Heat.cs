using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class Powertrain
    {
        bool _overheated;

        /// <summary>Water instead of air: the engine stops at once. Returns the event that says so.</summary>
        public int Drown(Rig r, SimContext ctx)
        {
            VehicleState s = r.S; s.EngineRunning = false; _crank = _governor = 0f; _engine = 0f; return ctx.Events == null ? 0 : ctx.Events.Add(new SimEvent { Type = SimEventType.EngineStopped, Subject = new EntityRef(EntityKind.Vehicle, s.Id, (int)VehiclePart.Engine), Cause = CauseKind.Water, CauseId = r.CauseEvent, Position = s.Body.Position, Value0 = s.CoolantTemp, Note = "water in the engine" });
        }

        /// <summary>Starting and stopping, fuel burnt, and the heat balance that turns a holed radiator into a dead engine some minutes later.</summary>
        void Run(Rig r, SimContext ctx, float h, float friction)
        {
            VehicleDef d = r.Def; VehicleState s = r.S; float rpm = s.EngineRpm, broken = s.PartDamage[(int)VehiclePart.Engine]; bool fuel = s.Fuel > 0f, battery = !(s.BatteryVoltage > 0f && s.BatteryVoltage < 9.3f);
            if (s.EngineRunning)
            {
                string why = !s.Controls.Ignition ? null : !fuel ? "out of fuel" : broken >= 0.98f ? "engine failed" : rpm < 0.42f * d.IdleRpm ? "stalled" : "";
                if (why != "") { s.EngineRunning = false; _crank = 0f; _governor = 0f; if (why != null) ctx.Events?.Add(new SimEvent { Type = SimEventType.EngineStopped, Subject = new EntityRef(EntityKind.Vehicle, s.Id, (int)VehiclePart.Engine), Cause = _overheated ? CauseKind.LossOfSupport : CauseKind.None, CauseId = s.LastDamageEvent, Position = s.Body.Position, Value0 = s.CoolantTemp, Note = _overheated ? "overheated" : why }); }
            }
            else if (s.Controls.Ignition && fuel && broken < 0.98f && battery && !r.Water.Intake) { _crank += h; if (_crank > 0.85f && rpm > 120f) { s.EngineRunning = true; _crank = 0f; _governor = 60f; _engine = MathF.Max(_engine, 0.9f * d.IdleRpm / Rpm); } else if (_crank > 6f) _crank = 0f; }
            else _crank = 0f;

            float power = s.EngineRunning ? MathF.Max(0f, s.EngineTorque) * _engine * 0.001f : 0f;
            if (s.EngineRunning && !(ctx.Scenario?.Options != null && ctx.Scenario.Options.InfiniteFuel))
            {
                // Indicated work: brake power at the full-load figure plus the fuel that only keeps the engine turning.
                float litres = d.IdleFuelRate * MathF.Pow(rpm / d.IdleRpm, 0.75f) + power * d.SpecificFuel / 0.745f; s.Fuel = MathF.Max(0f, s.Fuel - litres * h / 3600f);
            }

            if (_airAge-- <= 0) { _airAge = 480; if (ctx.Weather != null) _airTemp = ctx.Weather.SampleAtmosphere(s.Body.Position + new Vec3(0f, 1f, 0f), 1f, ctx.Time).Temperature; }
            float level = MathX.Saturate(r.CoolantLevel), size = d.Mass / 2350f, heat = s.EngineRunning ? 3.6f * rpm * 0.001f * size + 0.78f * power : 0f; // kW into the coolant
            float air = MathF.Max(0f, s.Speed), core = (1f - MathX.Saturate(s.PartDamage[(int)VehiclePart.Radiator]) * 0.5f) * MathX.SmoothStep(0.12f, 0.7f, level), fan = s.EngineRunning ? 0.5f + 0.35f * MathX.SmoothStep(98f, 106f, s.CoolantTemp) : 0f;
            float away = (0.025f + core * MathX.SmoothStep(84f, 97f, s.CoolantTemp) * (fan + 0.10f * air)) * size * (s.CoolantTemp - _airTemp), store = (40f + 75f * level) * size; // kW, kJ/K
            s.CoolantTemp += (heat - away) * h / store; s.OilTemp += (s.CoolantTemp + 3f + 16f * power / (100f * size) + 4f * rpm / d.RedlineRpm - s.OilTemp) * h / 140f;
            // Past the boil the head gasket and then the bearings go.
            float hot = MathF.Max(0f, s.CoolantTemp - 124f); if (hot > 0f && s.EngineRunning) { _overheated = true; s.PartDamage[(int)VehiclePart.Engine] = MathF.Min(1f, broken + hot * 0.0011f * h); } else if (s.CoolantTemp < 105f) _overheated = false;
            if (s.EngineRunning) s.EngineWear = MathF.Min(1f, s.EngineWear + h * (MathX.Sq(rpm / d.RedlineRpm) * 1.6e-7f * (1f + 3f * s.EngineLoad) + hot * 4e-6f + (s.OilTemp < 40f ? 4e-8f * rpm / d.IdleRpm : 0f)));
        }
    }
}
