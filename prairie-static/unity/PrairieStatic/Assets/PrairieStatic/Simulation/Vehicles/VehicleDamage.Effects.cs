using System;

namespace PrairieStatic.Sim
{
    /// <summary>What a damaged part does afterwards: tyres go down, coolant runs out, a sprung hood flies up, and hail and wind work on what is left.</summary>
    internal sealed partial class VehicleDamage
    {
        float _hail, _engineSeen; bool _hoodSprung;
        /// <summary>The hood latch no longer holds.</summary>
        public bool HoodSprung => _hoodSprung;

        void Tyre(Rig r, SimContext ctx, int wheel, float energy, float sharpness, in Vec3 at, CauseKind cause, EntityRef source, int why)
        {
            if (wheel >= r.S.Wheels.Length || r.S.Wheels[wheel].Detached) return;
            // A cut goes flat by its size, from a nail (over a minute) to a slashed sidewall (two seconds). A blunt hit has to pinch the carcass on the rim.
            float cut = energy * sharpness * sharpness, pinch = energy * (1f - sharpness), rate = cut > 22f ? MathX.Lerp(1f / 70f, 1f / 1.6f, MathX.Saturate((cut - 22f) / 700f)) : pinch > 3000f ? MathX.Lerp(1f / 20f, 1f / 1.2f, MathX.Saturate((pinch - 3000f) / 7000f)) : 0f;
            if (rate > _leak[wheel]) Puncture(r, ctx, wheel, rate, at, cause, source, why);
        }
        public void Puncture(Rig r, SimContext ctx, int wheel, float rate, in Vec3 at, CauseKind cause, EntityRef source, int why)
        {
            bool first = !r.S.Wheels[wheel].Punctured; _leak[wheel] = rate; r.S.Wheels[wheel].Punctured = true; int part = (int)VehiclePart.WheelFL + wheel; r.S.PartDamage[part] = MathF.Max(r.S.PartDamage[part], 0.2f); _told[part] = MathF.Max(_told[part], 0.2f);
            if (!first || ctx?.Events == null) return; int id = ctx.Events.Add(new SimEvent { Type = SimEventType.TireFailed, Cause = cause, Subject = Me(r, (VehiclePart)part), Source = source, CauseId = why, Position = at, Value0 = 1f / rate, Note = VehicleDefs.TraitOf((VehiclePart)part).Name });
            if (_event[part] == 0) _event[part] = id; r.S.LastDamageEvent = id;
        }

        /// <summary>A strike finds the antenna, the wiring and often a tyre on its way to the ground.</summary>
        void Struck(Rig r, SimContext ctx, in Vec3 at, float energy, EntityRef source, int why)
        {
            int id = Raise(r, ctx, VehiclePart.Electrics, r.S.PartDamage[(int)VehiclePart.Electrics] + r.Rng.Range(0.35f, 1f), at, CauseKind.LightningStrike, source, why, null); if (id == 0) id = why;
            Raise(r, ctx, VehiclePart.Antenna, 1f, at, CauseKind.LightningStrike, source, id, null); if (r.Rng.Chance(0.35f)) Puncture(r, ctx, r.Rng.Range(0, Math.Min(4, r.S.Wheels.Length)), 0.3f, at, CauseKind.LightningStrike, source, id);
        }

        void Consequences(Rig r, SimContext ctx, VehiclePart part, float old, float to, in Vec3 at, CauseKind cause, EntityRef source, int why, float side)
        {
            VehicleState s = r.S; bool done = to >= 0.999f;
            switch (part)
            {
                case VehiclePart.DoorFL: case VehiclePart.DoorFR: case VehiclePart.DoorRL: case VehiclePart.DoorRR:
                    if (to > 0.55f) Raise(r, ctx, part - VehiclePart.DoorFL + VehiclePart.GlassFL, 1f, at, cause, source, why, null);
                    // Crushed shut it stays where it is; only an open door, or one the wind has by the hinge, comes off.
                    if (done && (cause == CauseKind.Wind || s.DoorOpen[(int)part] > 0.05f)) Lose(r, ctx, part, why); break;
                case VehiclePart.Hood: if (to > 0.55f) _hoodSprung = true; if (done && (cause == CauseKind.Wind || s.DoorOpen[(int)part] > 0.05f)) Lose(r, ctx, part, why); break;
                case VehiclePart.Roof:
                    // Buckled pillars let go of the glass.
                    if (to > 0.3f) Raise(r, ctx, VehiclePart.Windshield, MathF.Max(s.PartDamage[(int)VehiclePart.Windshield], (to - 0.3f) * 1.3f), at, cause, source, why, null);
                    if (to > 0.6f) { for (VehiclePart g = VehiclePart.GlassFL; g <= VehiclePart.GlassRR; g++) Raise(r, ctx, g, 1f, at, cause, source, why, null); Raise(r, ctx, VehiclePart.RearGlass, 1f, at, cause, source, why, null); } break;
                case VehiclePart.WheelFL: case VehiclePart.WheelFR: case VehiclePart.WheelRL: case VehiclePart.WheelRR:
                    int w = part - VehiclePart.WheelFL; r.WheelBend[w] = 0.014f * to; if (done && w < s.Wheels.Length) { s.Wheels[w].Detached = true; Lose(r, ctx, part, why); } break;
                case VehiclePart.Steering: r.SteerPull = MathX.Clamp(r.SteerPull + (side < 0f ? -1f : 1f) * 0.05f * (to - old), -0.08f, 0.08f); break;
                case VehiclePart.Tailgate: case VehiclePart.BumperF: case VehiclePart.BumperR: case VehiclePart.MirrorL: case VehiclePart.MirrorR: case VehiclePart.LightBar: case VehiclePart.RoofStation: case VehiclePart.Antenna: case VehiclePart.ProbeRack:
                    if (done) Lose(r, ctx, part, why); break;
            }
        }

        /// <summary>A part leaves the vehicle and becomes debris that remembers where it came from.</summary>
        void Lose(Rig r, SimContext ctx, VehiclePart part, int why)
        {
            int i = (int)part; VehicleState s = r.S; if (s.PartMissing[i]) return; s.PartMissing[i] = true; s.DoorOpen[i] = 0f; if (ctx?.Debris == null) return;
            Vec3 half, local; float mass; if (!Shape(r, part, out local, out half, out mass)) return; Vec3 at = r.ToWorld(local), away = r.Rot.Rotate(new Vec3(MathF.Sign(local.X) * (MathF.Abs(local.X) > 0.5f ? 1f : 0f), 0.6f, MathF.Abs(local.Z) > 2f ? MathF.Sign(local.Z) : 0f)); Vec3 v = r.PointVelocity(at) + away * 2f;
            var body = new MotionState { Position = at + away * 0.35f, Rotation = r.Rot, Velocity = v, AngularVelocity = r.Omega };
            ctx.Debris.Spawn(new DebrisBody { Shape = part >= VehiclePart.WheelFL && part <= VehiclePart.WheelRR ? DebrisShape.Cylinder : DebrisShape.Panel, Material = part >= VehiclePart.WheelFL && part <= VehiclePart.WheelRR ? MaterialKind.Rubber : MaterialKind.CorrugatedSteel, Style = "vehicle " + part, Origin = Me(r, part), Body = body, PreviousBody = body, HalfExtents = half, Mass = mass, SpawnTime = ctx.Time, CauseEvent = why, Vortex = r.Air.Air.DominantVortex }, why);
        }
        bool Shape(Rig r, VehiclePart part, out Vec3 local, out Vec3 half, out float mass)
        {
            for (int k = 0; k < r.Hinges.Length; k++) if (r.Hinges[k].Part == part) { ref HingeDef h = ref r.Hinges[k]; local = h.Center(r.S.DoorOpen[(int)part]); float l = h.Arm.Length, b = h.Area / (4f * l); half = MathF.Abs(h.Arm.Z) > 0.3f ? MathF.Abs(h.Outward.Y) > 0.5f ? new Vec3(b, 0.03f, l) : new Vec3(0.05f, b, l) : new Vec3(b, l, 0.04f); mass = h.Mass; return true; }
            if (_boxes == null) _boxes = VehicleDefs.PartBoxes(r.Def);
            for (int k = 0; k < _boxes.Length; k++) if (_boxes[k].Part == part) { local = (_boxes[k].Min + _boxes[k].Max) * 0.5f; half = (_boxes[k].Max - _boxes[k].Min) * 0.5f; mass = part >= VehiclePart.WheelFL && part <= VehiclePart.WheelRR ? 34f : part == VehiclePart.BumperF || part == VehiclePart.BumperR ? 18f : part == VehiclePart.ProbeRack ? 16f : 3f; return part != VehiclePart.Antenna; }
            local = half = Vec3.Zero; mass = 0f; return false;
        }

        public void Tick(Rig r, SimContext ctx, double time, float dt)
        {
            if (ctx == null) return; VehicleState s = r.S; AirLoads air = r.Air;
            if (r.CauseEvent != 0 && time > _causeUntil) r.CauseEvent = 0;
            if (r.CauseEvent == 0 && air.Q > 300f && (ctx.Tick + s.Id * 7) % 30 == 0) { WindBlame.Resolve(ctx, air.Air, s.Body.Position, out _, out int why); if (why != 0) Explain(r, ctx, why, 1f); }
            if (!Lasting(ctx)) return;
            for (int i = 0; i < 4 && i < s.Wheels.Length; i++) if (_leak[i] > 0f && s.Wheels[i].Pressure01 > 0f) { float p = s.Wheels[i].Pressure01 * MathF.Exp(-_leak[i] * dt) - 0.02f * _leak[i] * dt; s.Wheels[i].Pressure01 = p < 0.01f ? 0f : p; }
            // Coolant leaves faster hot, because the system is under pressure: about ten minutes from a pinhole, half a minute from a split core.
            float hole = s.PartDamage[(int)VehiclePart.Radiator]; if (hole > 0.03f && r.CoolantLevel > 0f) r.CoolantLevel = MathF.Max(0f, r.CoolantLevel - (0.0012f + 0.030f * hole * hole) * (0.35f + 0.65f * MathX.SmoothStep(70f, 100f, s.CoolantTemp)) * dt);
            float tank = s.PartDamage[(int)VehiclePart.FuelTank]; if (tank > 0.15f && s.Fuel > 0f) s.Fuel = MathF.Max(0f, s.Fuel - 0.12f * tank * tank * dt);
            // The engine cooks itself in the powertrain; here it gets a cause.
            float engine = s.PartDamage[(int)VehiclePart.Engine]; if (engine > _engineSeen + 0.1f || (engine >= 0.98f && _engineSeen < 0.98f)) { if (engine > _told[(int)VehiclePart.Engine]) Overheated(r, ctx, engine); _engineSeen = engine; }
            if ((ctx.Tick + s.Id) % 6 == 0) { Hail(r, ctx, dt * 6f); Blow(r, ctx); }
        }

        void Overheated(Rig r, SimContext ctx, float to)
        {
            int e = (int)VehiclePart.Engine, why = _event[(int)VehiclePart.Radiator]; _told[e] = to; if (ctx.Events == null) return;
            int id = ctx.Events.Add(new SimEvent { Type = SimEventType.VehiclePartDamaged, Cause = why != 0 ? CauseKind.LossOfSupport : CauseKind.None, Subject = Me(r, VehiclePart.Engine), Source = why != 0 ? Me(r, VehiclePart.Radiator) : EntityRef.None, CauseId = why, Position = r.S.Body.Position, Value0 = to, Value1 = r.S.CoolantTemp, Note = "Engine overheated" });
            _event[e] = id; r.S.LastDamageEvent = id;
        }

        /// <summary>
        /// Stones near the largest size do the harm; they are about a third of the ice. Each one is counted on the panel it meets and hits with its fall speed
        /// plus the wind and the vehicle's own speed, so driving into it costs the windscreen and parking under it costs the hood.
        /// </summary>
        void Hail(Rig r, SimContext ctx, float dt)
        {
            AirLoads air = r.Air; ref AtmosphereSample a = ref air.Air; if (!(a.HailRate > 0.05f) || a.HailSize < 15f) return; Vec3 here = r.S.Body.Position; if (ctx.Structures != null && ctx.Structures.IsSheltered(here + new Vec3(0f, 1f, 0f), out _, out _)) return;
            float size = a.HailSize * 0.001f, typical = 471f * MathX.Cube(size * 0.8f), number = a.HailRate / 3600f * 0.33f / typical, fall = 11.5f * MathF.Sqrt(size * 100f); Vec3 v = r.Rot.InverseRotate(new Vec3(0f, -fall, 0f)) + air.Flow[0]; EntityRef storm = default; bool named = false;
            for (int i = 0; i < r.Def.Panels.Length; i++)
            {
                ref AeroPanelDef p = ref r.Def.Panels[i]; float into = -Vec3.Dot(v, p.NormalLocal); if (p.Underbody || into <= 2f || Absent(r.S, p.Part)) continue;
                float expected = number * p.Area * into / fall * dt; int hits = (int)(expected + r.Rng.Next01()); if (hits > 6) hits = 6;
                for (int k = 0; k < hits; k++)
                {
                    float d = size * r.Rng.Range(0.62f, 1f), energy = 0.5f * 471f * d * d * d * into * into; if (energy < 4f) continue; if (!named) { storm = WindBlame.Storm(ctx, here); named = true; }
                    if (IsGlass(p.Part)) Dent(r, ctx, p.Part, energy, 0.3f, r.ToWorld(p.CenterLocal), CauseKind.Hail, storm, 0, 0f);
                    else { ref readonly PartTrait t = ref VehicleDefs.TraitOf(p.Part); if (energy > 0.45f * t.Start) Raise(r, ctx, p.Part, r.S.PartDamage[(int)p.Part] + MathF.Min(0.02f, 0.15f * MathF.Pow(energy / t.Ruin, 0.75f)) * (1f - r.S.PartDamage[(int)p.Part]), r.ToWorld(p.CenterLocal), CauseKind.Hail, storm, 0, null); }
                }
            }
            _hail += a.HailRate * dt / 3600f;
        }

        /// <summary>Wind alone: glass blown in or sucked out, and what is bolted to the roof.</summary>
        void Blow(Rig r, SimContext ctx)
        {
            AirLoads air = r.Air; if (air.Q < 700f) return; float up = 0.5f * SimConstants.RhoSurface * air.Flow[6].SqrLength, tough = r.Def.Model == "bulwark_6" ? 5f : 1f;
            for (int i = 0; i < r.Def.Panels.Length; i++)
            {
                VehiclePart p = r.Def.Panels[i].Part; if (!IsGlass(p) || Absent(r.S, p)) continue; float load = MathF.Abs(air.Pressure[i] - air.CabinPa) / (1f - 0.7f * r.S.PartDamage[(int)p]);
                if (load > (p == VehiclePart.Windshield ? 9500f : 6500f) * tough) Torn(r, ctx, p);
            }
            if (!r.S.PartMissing[(int)VehiclePart.RoofStation] && up > 2600f * tough) Torn(r, ctx, VehiclePart.RoofStation); if (!r.S.PartMissing[(int)VehiclePart.LightBar] && up > 6200f * tough) Torn(r, ctx, VehiclePart.LightBar);
            if (!r.S.PartMissing[(int)VehiclePart.Antenna] && up > 4200f * tough) Torn(r, ctx, VehiclePart.Antenna);
        }
        /// <summary>The wind bends or takes a part. Also called by the cabin when a hinge gives.</summary>
        public void Torn(Rig r, SimContext ctx, VehiclePart part, float to = 1f)
        {
            if (!Lasting(ctx) || r.S.PartDamage[(int)part] >= to) return; if (to < 1f && to - _told[(int)part] < 0.08f && _told[(int)part] > 0f) { r.S.PartDamage[(int)part] = to; return; }
            WindBlame.Resolve(ctx, r.Air.Air, r.S.Body.Position, out EntityRef source, out int why); if (why == 0) why = r.CauseEvent; if (part == VehiclePart.Hood && _event[(int)part] != 0) why = _event[(int)part];
            Raise(r, ctx, part, to, r.S.Body.Position + r.Rot.Rotate(new Vec3(0f, 1.2f, 0f)), CauseKind.Wind, source, why, null);
        }
        /// <summary>A hood that flies up at speed ends on the windscreen.</summary>
        public void HoodSlam(Rig r, SimContext ctx, float energy)
        {
            if (!Lasting(ctx) || Absent(r.S, VehiclePart.Windshield)) return; int why = _event[(int)VehiclePart.Hood]; WindBlame.Resolve(ctx, r.Air.Air, r.S.Body.Position, out EntityRef source, out int wind);
            Dent(r, ctx, VehiclePart.Windshield, energy * 0.35f, 0.15f, r.ToWorld(new Vec3(0f, r.Def.Height * 0.8f, r.Def.Wheels[0].HubLocal.Z * 0.5f)), CauseKind.Wind, source, why != 0 ? why : wind, 0f);
        }
    }
}
