using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    internal sealed partial class VehicleDamage
    {
        public void Repair(Rig r, VehiclePart part)
        {
            int i = (int)part; if (i < 0 || i >= N) return; VehicleState s = r.S; s.PartDamage[i] = 0f; s.PartMissing[i] = false; s.DoorOpen[i] = 0f; _event[i] = 0; _worst[i] = _told[i] = 0f;
            if (part >= VehiclePart.WheelFL && part <= VehiclePart.WheelRR)
            {
                int w = part - VehiclePart.WheelFL; _leak[w] = 0f; r.WheelBend[w] = 0f; if (w < s.Wheels.Length) { s.Wheels[w].Punctured = s.Wheels[w].Detached = false; s.Wheels[w].Pressure01 = 1f; }
            }
            else if (part == VehiclePart.Radiator) r.CoolantLevel = 1f; else if (part == VehiclePart.Steering) r.SteerPull = 0f; else if (part == VehiclePart.Hood) _hoodSprung = false; else if (part == VehiclePart.Engine) _engineSeen = 0f;
        }
        /// <summary>What a recovery crew does at the roadside: tyres and rims, hoses and a coolant plug, an engine that runs, steering that holds.</summary>
        public void RepairMinimum(Rig r)
        {
            for (VehiclePart w = VehiclePart.WheelFL; w <= VehiclePart.WheelRR; w++) Repair(r, w); Ease(r, VehiclePart.Radiator, 0.02f); r.CoolantLevel = 1f; Ease(r, VehiclePart.Engine, 0.5f); Ease(r, VehiclePart.Transmission, 0.5f); Ease(r, VehiclePart.Steering, 0.2f); Ease(r, VehiclePart.Electrics, 0.3f); Ease(r, VehiclePart.FuelTank, 0.1f); r.SteerPull *= 0.2f;
        }
        void Ease(Rig r, VehiclePart part, float to) { int i = (int)part; if (r.S.PartDamage[i] <= to) return; r.S.PartDamage[i] = to; _told[i] = MathF.Min(_told[i], to); if (part == VehiclePart.Engine) _engineSeen = MathF.Min(_engineSeen, to); }

        /// <summary>
        /// One line per damaged part. Glass is replaced once it is cracked across, everything else once more than about half of it is ruined; below that the
        /// bill is labour that grows with the damage. A flat tyre is a tyre, not a wheel.
        /// </summary>
        public float Cost(Rig r, List<RepairLine> lines)
        {
            float sum = 0f, scale = r.Def.Model == "calder_sedan" ? 0.85f : r.Def.Model == "bulwark_6" ? 2.6f : 1f; VehicleState s = r.S;
            for (int i = 0; i < N; i++)
            {
                var part = (VehiclePart)i; float d = s.PartDamage[i]; bool gone = s.PartMissing[i]; if (d < 0.02f && !gone) continue; float price = VehicleDefs.TraitOf(part).Price * scale; bool replace; float cost;
                if (IsGlass(part)) { replace = gone || d > (part == VehiclePart.Windshield ? 0.2f : 0.3f); cost = replace ? price : MathF.Min(90f, price * 0.3f); }
                else if (part >= VehiclePart.WheelFL && part <= VehiclePart.WheelRR) { replace = gone || d > 0.45f; int w = part - VehiclePart.WheelFL; cost = replace ? price : (w < s.Wheels.Length && s.Wheels[w].Punctured ? price * 0.68f : 0f) + (d > 0.21f ? price * 0.35f : 0f); if (cost <= 0f) cost = price * 0.15f; }
                else { replace = gone || d > 0.55f; cost = replace ? price : price * (0.08f + 1.1f * d); }
                cost = MathF.Round(cost / 5f) * 5f; sum += cost; lines?.Add(new RepairLine { Part = part, Damage = d, Cost = cost, Replace = replace, CauseEvent = _event[i] });
            }
            return sum;
        }
    }
}
