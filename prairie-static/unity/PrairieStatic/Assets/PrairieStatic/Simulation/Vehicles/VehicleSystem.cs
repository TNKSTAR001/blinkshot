using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// All vehicles. One tick: controls, cabin, air, anchors, then VehicleSubsteps of steering, brakes, driveline, suspension, tyres and contacts, then
    /// damage, then the public state is published and anything worth remembering goes to the event log.
    /// </summary>
    public sealed partial class VehicleSystem : IVehicles
    {
        readonly List<Rig> _rigs = new List<Rig>(); readonly List<VehicleState> _all = new List<VehicleState>(); SimContext _ctx; int _nextId = 1, _nextProbe = 1;
        /// <summary>Velocity of running water at (x, z), m/s. The contract has no river current, so whoever builds the world may hand it in; null means still water.</summary>
        public Func<float, float, Vec3> WaterCurrent;
        public string Name => "Vehicles";
        public IReadOnlyList<VehicleState> All => _all;
        public VehicleState Get(int id) => RigOf(id)?.S;
        internal Rig RigOf(int id) { for (int i = 0; i < _rigs.Count; i++) if (_rigs[i].S.Id == id) return _rigs[i]; return null; }
        /// <summary>Seen by contacts between vehicles, which look at every other rig.</summary>
        internal List<Rig> Rigs => _rigs;

        public void Init(SimContext ctx) { _ctx = ctx; _rigs.Clear(); _all.Clear(); _nextId = _nextProbe = 1; if (ctx.District?.Vehicles != null) foreach (VehicleSpawnDef d in ctx.District.Vehicles) Spawn(d); }

        void Spawn(VehicleSpawnDef d)
        {
            if (Array.IndexOf(VehicleDefs.Models, d.Model) < 0 || RigOf(d.Id) != null) return; Rig r = Create(d.Id, d.Model, d.Livery); Place(r, new Pose3(d.Position, Quat.Yaw(d.Heading)));
            // Probes are numbered from 1 in district order, which is the order the instruments give them out in; fixed equipment that fills a slot counts as 0.
            if (d.Gear != null) foreach (string item in d.Gear) { int id = item == "probe" ? _nextProbe++ : 0; for (int k = 0; k < r.S.SlotItems.Length; k++) if (r.S.SlotItems[k] < 0 && r.Def.Slots[k].Accepts != null && r.Def.Slots[k].Accepts.Contains(item)) { r.S.SlotItems[k] = id; break; } }
        }
        public int Spawn(string model, in Pose3 pose, string livery) { Rig r = Create(_nextId, model, livery); Place(r, pose); return r.S.Id; }
        public void SetControls(int id, in VehicleControls controls) { Rig r = RigOf(id); if (r != null) r.S.Controls = controls; }

        Rig Create(int id, string model, string livery)
        {
            VehicleDef d = VehicleDefs.Create(model); var s = new VehicleState { Id = id, Def = d, Livery = livery, Wheels = new WheelState[d.Wheels.Length], Fuel = d.FuelCapacity * 0.75f, CoolantTemp = 60f, OilTemp = 55f, Gear = Powertrain.Park, Upright = true, Occupants = new int[d.Seats.Length], SlotItems = new int[d.Slots.Length] };
            for (int i = 0; i < s.Wheels.Length; i++) s.Wheels[i].Pressure01 = 1f; for (int i = 0; i < s.Occupants.Length; i++) s.Occupants[i] = -1; for (int i = 0; i < s.SlotItems.Length; i++) s.SlotItems[i] = -1;
            var r = new Rig(s, new SimRandom(_ctx?.Scenario != null ? _ctx.Scenario.Seed : 0UL, SimRandom.Hash64("Vehicles." + id))); _rigs.Add(r); _all.Add(s); _nextId = Math.Max(_nextId, id + 1); return r;
        }

        float GroundHeight(float x, float y, float z)
        {
            if (_ctx.Collision != null && _ctx.Collision.ProbeGround(new Vec3(x, y, z), 2.5f, 8f, out GroundHit g)) return g.Height; return _ctx.Terrain != null ? _ctx.Terrain.Height(x, z) : y;
        }

        /// <summary>Stands a vehicle on its wheels at a position and heading, following the slope under it, at rest height and at rest.</summary>
        void Place(Rig r, in Pose3 pose)
        {
            VehicleDef d = r.Def; Quat yaw = Quat.Yaw(pose.Rotation.Heading); Span<float> hs = stackalloc float[4]; Vec3 p = pose.Position;
            for (int i = 0; i < 4; i++) { Vec3 q = p + yaw.Rotate(new Vec3(d.Wheels[i].HubLocal.X, 0f, d.Wheels[i].HubLocal.Z)); hs[i] = GroundHeight(q.X, p.Y, q.Z); }
            float track = d.Wheels[1].HubLocal.X - d.Wheels[0].HubLocal.X, length = d.Wheels[0].HubLocal.Z - d.Wheels[2].HubLocal.Z, mid = d.Wheels[0].HubLocal.Z + d.Wheels[2].HubLocal.Z;
            Vec3 forward = yaw.Rotate(new Vec3(0f, 0.5f * (hs[0] + hs[1] - hs[2] - hs[3]), length)), right = yaw.Rotate(new Vec3(track, 0.5f * (hs[1] + hs[3] - hs[0] - hs[2]), 0f)); float y = 0.25f * (hs[0] + hs[1] + hs[2] + hs[3]) - 0.5f * mid * forward.Y / length;
            r.Teleport(new Pose3(new Vec3(p.X, y, p.Z), Quat.LookRotation(forward, Vec3.Cross(forward, right))), Vec3.Zero); r.Power.Rest(r.S); r.Steer.Rest(); r.Brakes.Rest(); r.Hull.Rest(); r.Water.Rest();
            for (int i = 0; i < 4; i++) r.Wheels[i].Rest(ref r.S.Wheels[i], r.Wheels[i].RestCompression);
            // Let the springs find their loads while the truck is held in place, so it does not bob when the player first sees it.
            Quat hold = r.Rot; const float h = SimConstants.TickDt / SimConstants.VehicleSubsteps; float x0 = r.Com.X, z0 = r.Com.Z;
            for (int k = 0; k < 240; k++) { for (int i = 0; i < 4; i++) r.Wheels[i].Step(r, _ctx, i, h); r.TickForce = r.TickTorque = Vec3.Zero; r.Integrate(h); r.Vel = new Vec3(0f, r.Vel.Y * 0.97f, 0f); Vec3 w = r.Rot.InverseRotate(r.Omega); r.Omega = r.Rot.Rotate(new Vec3(w.X * 0.97f, 0f, w.Z * 0.97f)); r.Com.X = x0; r.Com.Z = z0; }
            r.Vel = r.Omega = Vec3.Zero; r.Publish(); r.S.PreviousBody = r.S.Body; r.S.Speed = 0f; r.S.Airborne = r.S.Rolled = r.S.Stuck = false; r.S.AirborneTime = 0f; r.S.Upright = true; r.Watch.Clear();
        }

        public void Tick(double time, float dt)
        {
            for (int i = 0; i < _rigs.Count; i++)
            {
                Rig r = _rigs[i]; r.S.PreviousBody = r.S.Body; r.TickForce = r.TickTorque = Vec3.Zero; ShareWater(r);
                r.Cabin.Tick(r, _ctx, time, dt); VehicleAero.Apply(r, _ctx, time); r.Water.Tick(r, _ctx, WaterCurrent, dt); r.Deploy.Tick(r, _ctx, time, dt);
                float h = dt / SimConstants.VehicleSubsteps; for (int k = 0; k < SimConstants.VehicleSubsteps; k++) Substep(r, time + k * h, h);
                r.Damage.Tick(r, _ctx, time, dt); r.Publish(); r.Watch.Tick(r, _ctx, dt);
            }
        }
        void Substep(Rig r, double time, float h)
        {
            r.S.Speed = Vec3.Dot(r.Vel, r.Rot.Forward); r.Steer.Step(r, h); r.Brakes.Step(r, h); r.Power.Step(r, _ctx, h); for (int i = 0; i < r.Wheels.Length; i++) r.Wheels[i].Step(r, _ctx, i, h);
            r.Power.SolveSpin(r, h); r.Deploy.Step(r, _ctx, h); r.ApplyForces(h); r.Hull.Step(r, _ctx, time, h); r.Move(h);
        }

        /// <summary>The leading axle sweeps a path through standing water. A wheel behind gets the benefit as far as it follows in that path.</summary>
        static void ShareWater(Rig r)
        {
            VehicleDef d = r.Def; Vec3 v = r.Rot.InverseRotate(r.Vel); int lead = v.Z >= 0f ? 0 : 2;
            for (int i = 0; i < 4; i++)
            {
                bool behind = i / 2 != lead / 2; if (!behind || MathF.Abs(v.Z) < 3f || !r.S.Wheels[i ^ 2].Contact) { r.Wheels[i].Cleared = 0f; continue; }
                float off = MathF.Abs(d.Wheels[i].HubLocal.X - d.Wheels[i ^ 2].HubLocal.X + d.Wheelbase * v.X / MathF.Abs(v.Z)); r.Wheels[i].Cleared = MathX.Saturate(1f - off / d.Wheels[i].Width) * MathX.Saturate(1.4f - 0.5f * r.S.Wheels[i ^ 2].Hydroplane);
            }
        }

        public void ApplyImpact(int id, in Vec3 point, in Vec3 impulse, float energy, float sharpness, EntityRef source, int causeEvent)
        {
            Rig r = RigOf(id); if (r == null) return; r.AddImpulse(point, impulse); CauseKind cause = source.Kind == EntityKind.Lightning ? CauseKind.LightningStrike : source.Kind == EntityKind.Debris ? CauseKind.DebrisImpact : CauseKind.Collision;
            r.Damage.Hit(r, _ctx, point, impulse, energy, sharpness, source, cause, causeEvent);
        }

        /// <summary>Back on its wheels at a safe spot. The minimum repair is what a tow driver does to make it roll and run: wheels, steering, cooling, engine.</summary>
        public void Recover(int id, in Pose3 pose, bool repairMinimum)
        {
            Rig r = RigOf(id); if (r == null) return; VehicleState s = r.S;
            if (repairMinimum) { r.Damage.RepairMinimum(r); s.Fuel = MathF.Max(s.Fuel, 0.08f * r.Def.FuelCapacity); s.CoolantTemp = MathF.Min(s.CoolantTemp, 95f); }
            Place(r, pose); _ctx?.Events?.Add(new SimEvent { Type = SimEventType.VehicleRecovered, Subject = new EntityRef(EntityKind.Vehicle, id), Cause = CauseKind.Human, CauseId = s.LastDamageEvent, Position = s.Body.Position });
        }
        public void Repair(int id, VehiclePart part)
        {
            Rig r = RigOf(id); if (r == null) return; r.Damage.Repair(r, part); r.Hull.Straighten(part);
        }
        public float RepairCost(int id, List<RepairLine> lines) { Rig r = RigOf(id); lines?.Clear(); return r == null ? 0f : r.Damage.Cost(r, lines); }
        public void SetDoor(int id, VehiclePart door, float open01) { Rig r = RigOf(id); r?.Cabin.SetDoor(r, door, open01); }
    }
}
