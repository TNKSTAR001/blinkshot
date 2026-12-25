using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Water deep enough to reach the body. Four columns of the hull displace water, lighten the wheels and in the end float the vehicle; the same columns
    /// drag against still or running water. The cab leaks full, the engine stops when its air intake goes under. Tyre drag and aquaplaning belong to the wheels.
    /// </summary>
    internal sealed class Wading
    {
        const float Rho = 1000f; const float Shallow = 0.15f;
        /// <summary>Depth of water over the ground at the middle of the vehicle, m, share of the cab that has filled, 0..1, and whether the intake is under water.</summary>
        public float Depth, Flood; public bool Intake;
        float _gulp;

        /// <summary>
        /// Share of the hull box that keeps water out: cab, tyres, engine bay for a moment. Set so that a small car lifts off near 0.6 m and a big off-roader
        /// near 1 m, as measured full size (Smith, Modra and Felder 2019).
        /// </summary>
        static float Tight(VehicleDef d) => d.Class == "sedan" ? 0.41f : d.Class == "pickup" ? 0.31f : 0.45f;

        public void Tick(Rig r, SimContext ctx, Func<float, float, Vec3> current, float dt)
        {
            VehicleState s = r.S; VehicleDef d = r.Def; float seen = 0f; int down = 0; for (int i = 0; i < s.Wheels.Length; i++) if (s.Wheels[i].Contact) { down++; seen = MathF.Max(seen, s.Wheels[i].WaterDepth); }
            // Cheap way out for the usual case. A vehicle whose wheels have left the ground asks the water itself.
            if (down < s.Wheels.Length && seen <= Shallow && ctx.Ground != null) seen = ctx.Ground.WaterDepth(r.Com.X, r.Com.Z); Depth = 0f; Intake = false; if (Flood > 0f) Flood = MathF.Max(0f, Flood - dt / 45f * (seen > Shallow ? 0f : 1f)); if (seen <= Shallow) { _gulp = 0f; return; }

            Vec3 half = d.HullHalfExtents, up = r.Rot.Up, right = r.Rot.Right, ahead = r.Rot.Forward; float plan = half.X * half.Z, reach = 0.5f * MathF.Abs(right.Y) * half.X + MathF.Abs(up.Y) * half.Y + 0.5f * MathF.Abs(ahead.Y) * half.Z, tight = Tight(d) * (1f - 0.92f * Flood), head = 0f, level = float.NegativeInfinity;
            for (int k = 0; k < 4; k++)
            {
                Vec3 c = r.ToWorld(d.HullCenter + new Vec3((k & 1) == 0 ? -0.5f * half.X : 0.5f * half.X, 0f, (k & 2) == 0 ? 0.5f * half.Z : -0.5f * half.Z)); if (!Surface(ctx, c, out float top, out float deep)) continue; Depth += 0.25f * deep; level = MathF.Max(level, top);
                float share = MathX.Saturate((top - c.Y + reach) / (2f * reach)); if (share <= 0f) continue; float under = share * 2f * reach; Vec3 at = new Vec3(c.X, c.Y - reach + 0.5f * under, c.Z), v = r.PointVelocity(at) - (current != null ? current(c.X, c.Z) : Vec3.Zero); head = MathF.Max(head, under);
                // Lift, then drag on nose, flank and floor, then what the waves carry away from a bobbing hull.
                float lift = Rho * SimConstants.Gravity * plan * under * tight, wet = MathX.Saturate(under / 0.12f), vx = Vec3.Dot(v, right), vy = Vec3.Dot(v, up), vz = Vec3.Dot(v, ahead);
                Vec3 drag = right * Drag(vx, 1.05f * 0.5f * half.Z * under, d.Mass, dt) + ahead * Drag(vz, 0.80f * 0.5f * half.X * under, d.Mass, dt) + up * (Drag(vy, 1.1f * plan * wet, d.Mass, dt) - vy * wet * 0.55f * d.Mass); r.AddTickForce(at, new Vec3(0f, lift, 0f) + drag);
            }
            // Door seams weep; an open door or a broken pane pours.
            float sill = head - 0.10f; if (sill > 0f) Flood = MathF.Min(1f, Flood + dt * MathF.Sqrt(sill) * (0.016f + 0.22f * Openings(s)));
            if (Flood > 0.5f && s.PartDamage[(int)VehiclePart.Electrics] < 0.85f && level > r.ToWorld(d.HullCenter).Y - 0.2f) r.Damage.Raise(r, ctx, VehiclePart.Electrics, MathF.Min(0.85f, s.PartDamage[(int)VehiclePart.Electrics] + dt / 25f), r.Com, CauseKind.Water, EntityRef.None, r.CauseEvent, "wiring under water");

            // The bow wave stands up in front of the grille, which is where the engine breathes.
            float speed = MathF.Max(0f, s.Speed), bow = MathF.Min(0.25f, speed * speed / (2f * SimConstants.Gravity) * 0.35f); Vec3 mouth = r.ToWorld(new Vec3(0f, VehicleDefs.StationsOf(d).Hood * (d.Class == "interceptor" ? 1.05f : 0.78f), d.Wheels[0].HubLocal.Z)); Intake = level + bow > mouth.Y;
            _gulp = Intake ? _gulp + dt : 0f; if (_gulp > 0.35f && s.EngineRunning) { bool hard = s.EngineRpm > 1600f; int id = r.Power.Drown(r, ctx); r.Damage.Raise(r, ctx, VehiclePart.Engine, MathF.Max(s.PartDamage[(int)VehiclePart.Engine], hard ? 0.8f : 0.3f), mouth, CauseKind.Water, EntityRef.None, id, hard ? "bent rods" : "wet cylinders"); }
        }

        /// <summary>Quadratic drag of one column along one axis, N, never more than it takes to stop a quarter of the vehicle in a tick.</summary>
        static float Drag(float v, float area, float mass, float dt) { float f = 0.5f * Rho * area * MathF.Abs(v), most = 0.2f * mass / dt; return -v * MathF.Min(f, most); }
        static bool Surface(SimContext ctx, in Vec3 at, out float top, out float deep)
        {
            top = deep = 0f; if (ctx.Collision != null && ctx.Collision.ProbeGround(at, 1.5f, 6f, out GroundHit g)) { deep = g.WaterDepth; top = g.Height + deep; } else if (ctx.Terrain != null && ctx.Ground != null) { deep = ctx.Ground.WaterDepth(at.X, at.Z); top = ctx.Terrain.Height(at.X, at.Z) + deep; } return deep > 0.05f;
        }
        static float Openings(VehicleState s)
        {
            float open = 0f; for (int k = 0; k < 4; k++) { int door = (int)VehiclePart.DoorFL + k, glass = (int)VehiclePart.GlassFL + k; open += s.PartMissing[door] ? 1f : MathF.Max(MathX.Saturate(s.DoorOpen[door] * 3f), s.PartDamage[glass] >= 0.999f ? 0.35f : 0f); } return MathF.Min(1f, open);
        }
        public void Rest() { Depth = Flood = _gulp = 0f; Intake = false; }
        public void Save(SaveNode n) { n.Set("depth", Depth).Set("flood", Flood).Set("intake", Intake).Set("gulp", _gulp); }
        public void Load(SaveNode n) { Depth = n.GetFloat("depth"); Flood = n.GetFloat("flood"); Intake = n.GetBool("intake"); _gulp = n.GetFloat("gulp"); }
    }
}
