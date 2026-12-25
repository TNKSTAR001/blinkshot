using System;
using System.Collections.Generic;
using PrairieStatic.Sim.VehicleDynamics;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Bodywork against ground, posts, walls, props and other vehicles. Impulses are solved together each substep. Sheet metal and frame only carry so
    /// much: past that the face crushes, which is what makes a crash last a tenth of a second instead of one tick. Objects with a BreakEnergy take that
    /// much out of the vehicle and give way. The first touch of a hit goes to the owner and to the damage model with the energy it brought.
    /// </summary>
    internal sealed class HullContacts
    {
        struct Contact { public Vec3 At, N, Slide; public float Depth, Mass, Limit, Mu, Push, Restore; public int Key, Face; public Rig Other; }
        struct Memory { public int Key; public float Age; public bool Broken; }
        const float Slop = 0.004f; const int VehicleKey = -1000;
        readonly Contact[] _c = new Contact[72]; readonly ContactHit[] _hits = new ContactHit[24]; readonly HullTouch[] _touch = new HullTouch[24]; readonly Memory[] _memory = new Memory[24]; int _n, _memories, _phase;
        readonly int[] _near = new int[24], _nearAge = new int[24]; int _nearCount; Vec3[] _points; bool[] _low; bool _others;
        /// <summary>Permanent set of each face, m: -X +X -Y +Y -Z +Z. The hull box shrinks by it.</summary>
        public readonly float[] Crush = new float[6];

        /// <summary>Force each face carries before it folds, N, for a 2350 kg pickup: rails ahead, bed behind, doors, roof, floor (NHTSA crash pulses, FMVSS 216).</summary>
        static float Strength(int face) => face == 5 ? 3.9e5f : face == 4 ? 3.4e5f : face == 3 ? 1.1e5f : face == 2 ? 6e5f : 2.6e5f;

        void Points(VehicleDef d)
        {
            var list = new List<Vec3>(); if (d.HullPoints != null) list.AddRange(d.HullPoints); if (list.Count == 0) for (int i = 0; i < 8; i++) list.Add(d.HullCenter + new Vec3((i & 1) == 0 ? -d.HullHalfExtents.X : d.HullHalfExtents.X, (i & 2) == 0 ? -d.HullHalfExtents.Y : d.HullHalfExtents.Y, (i & 4) == 0 ? -d.HullHalfExtents.Z : d.HullHalfExtents.Z));
            // Tyre sidewalls carry a vehicle that lies on its side.
            foreach (WheelDef w in d.Wheels) for (int k = -1; k <= 1; k += 2) list.Add(w.HubLocal + new Vec3(MathF.Sign(w.HubLocal.X) * w.Width * 0.5f, k * 0.55f * w.Radius, 0f)); _points = list.ToArray(); _low = new bool[_points.Length];
        }
        /// <summary>A hull point, or a sidewall point, which rides up and down with its hub.</summary>
        Vec3 Point(Rig r, int i) { int w = i - (_points.Length - 8); Vec3 p = _points[i]; if (w >= 0) p.Y += r.S.Wheels[w >> 1].Compression - r.Wheels[w >> 1].RestCompression; return p; }
        static bool Ground(SimContext ctx, in Vec3 p, float rise, float drop, out GroundHit g)
        {
            if (ctx.Collision != null && ctx.Collision.ProbeGround(p, rise, drop, out g)) return true; g = default; if (ctx.Terrain == null) return false; g.Height = ctx.Terrain.Height(p.X, p.Z); if (g.Height < p.Y - drop) return false; g.Normal = ctx.Terrain.Normal(p.X, p.Z); g.Surface = ctx.Terrain.Surface(p.X, p.Z); return true;
        }
        int Find(int key) { for (int i = 0; i < _memories; i++) if (_memory[i].Key == key) return i; return -1; }
        void Remember(int key, bool broken) { int i = Find(key); if (i < 0) { if (_memories < _memory.Length) i = _memories++; else { i = 0; for (int k = 1; k < _memories; k++) if (_memory[k].Age > _memory[i].Age) i = k; } } _memory[i] = new Memory { Key = key, Broken = broken }; }

        /// <summary>Once a tick: what could be reached before the next one.</summary>
        void Broad(Rig r, SimContext ctx)
        {
            VehicleDef d = r.Def; if (_points == null) Points(d); float reach = (r.Vel.Length + r.Omega.Length * 0.5f * d.Length) * SimConstants.TickDt * 1.2f + 0.06f; int keep = 0; for (int i = 0; i < _memories; i++) { _memory[i].Age += SimConstants.TickDt; if (_memory[i].Age < (_memory[i].Broken ? 0.6f : 0.25f)) _memory[keep++] = _memory[i]; } _memories = keep;
            for (int i = 0; i < _points.Length; i++) _low[i] = Ground(ctx, r.ToWorld(Point(r, i)), 0.5f, reach, out _);
            // Colliders within a quarter second stay on the list for as long again, so a coarse overlap query that catches a thin wall once is enough.
            keep = 0; for (int i = 0; i < _nearCount; i++) if (++_nearAge[i] < 16) { _near[keep] = _near[i]; _nearAge[keep++] = _nearAge[i]; } _nearCount = keep;
            if (ctx.Collision != null)
            {
                // An empty first query is repeated half a tick of travel closer in; thin panels would otherwise fall between two ticks.
                var pose = new Pose3(r.ToWorld(d.HullCenter), r.Rot); const ColliderFlags mask = ColliderFlags.Solid | ColliderFlags.Breakaway | ColliderFlags.Loose; float wide = reach * 2f + 0.3f, step = r.Vel.Length * 0.5f * SimConstants.TickDt; int n = ctx.Collision.OverlapBox(pose, d.HullHalfExtents + new Vec3(wide, wide, wide), mask, _hits);
                if (n == 0 && step > 0.02f) { wide -= step; n = ctx.Collision.OverlapBox(pose, d.HullHalfExtents + new Vec3(wide, wide, wide), mask, _hits); }
                for (int i = 0; i < n; i++) { int at = Array.IndexOf(_near, _hits[i].Collider, 0, _nearCount); if (at < 0) { if (_nearCount == _near.Length) continue; at = _nearCount++; _near[at] = _hits[i].Collider; } _nearAge[at] = 0; } Array.Sort(_near, _nearAge, 0, _nearCount);
            }
            _others = false; if (ctx.Vehicles is VehicleSystem all) foreach (Rig o in all.Rigs) if (o != r && (o.Com - r.Com).Length < 0.55f * (d.Length + o.Def.Length) + reach + 0.3f) _others = true;
        }

        void Box(VehicleDef d, out Vec3 center, out Vec3 half) { Vec3 lo = d.HullCenter - d.HullHalfExtents + new Vec3(Crush[0], Crush[2], Crush[4]), hi = d.HullCenter + d.HullHalfExtents - new Vec3(Crush[1], Crush[3], Crush[5]); center = (lo + hi) * 0.5f; half = (hi - lo) * 0.5f; }

        public void Step(Rig r, SimContext ctx, double time, float h)
        {
            if (_phase++ % SimConstants.VehicleSubsteps == 0) Broad(r, ctx); _n = 0; VehicleDef d = r.Def; float size = MathF.Pow(d.Mass / 2350f, 0.9f);
            for (int i = 0; i < _points.Length && _n < _c.Length; i++)
            {
                if (!_low[i] || (i >= _points.Length - 8 && r.S.Wheels[(i - _points.Length + 8) >> 1].Detached)) continue; Vec3 p = r.ToWorld(Point(r, i)); if (!Ground(ctx, p, 0.5f, 0.02f, out GroundHit g)) continue; Vec3 n = g.Normal.SqrLength > 0.5f ? g.Normal : Vec3.Up; float depth = (g.Height - p.Y) * n.Y; if (depth <= 0f) continue;
                SurfaceGrip s = SurfaceTable.Evaluate(g, d.Tire, 0f, d.Tire.PressureKpa, 1f); _c[_n++] = new Contact { At = p, N = n, Depth = depth, Key = -1 - i, Face = -1, Limit = 3.2e5f * size * h, Mu = s.Scrape * (1f + 0.6f * s.Dig) }; r.Watch.HullTouch = true; Land(r, ctx, p, n, -1 - i, g);
            }
            if (_nearCount > 0 || _others)
            {
                Box(d, out Vec3 center, out Vec3 half); var pose = new Pose3(r.ToWorld(center), r.Rot); Vec3 v = r.PointVelocity(pose.Position); float strong = 1.55f * d.Wheels[0].Radius - center.Y;
                for (int i = 0; i < _nearCount; i++) { if (!ctx.Collision.TryGet(_near[i], out ColliderDef c)) continue; int m = Find(_near[i]); int count = HullShapes.Overlap(pose, half, c, v, strong, _touch, 0); if (count == 0) continue; if (m >= 0 && _memory[m].Broken) { _memory[m].Age = MathF.Min(_memory[m].Age, 0.3f); continue; } Meet(r, ctx, count, _near[i], c, null, size, h); }
                if (_others) foreach (Rig o in ((VehicleSystem)ctx.Vehicles).Rigs) { if (o == r) continue; o.Hull.Box(o.Def, out Vec3 oc, out Vec3 oh); var c = new ColliderDef { Owner = new EntityRef(EntityKind.Vehicle, o.S.Id), Shape = ColliderShape.Box, Pose = new Pose3(o.ToWorld(oc), o.Rot), HalfExtents = oh, Flags = ColliderFlags.Solid }; int count = HullShapes.Overlap(pose, half, c, v - o.PointVelocity(pose.Position), strong, _touch, 0); if (count > 0) Meet(r, ctx, count, VehicleKey - o.S.Id, c, o, size, h); }
            }
            if (_n > 0) Solve(r, h);
        }

        /// <summary>A point of the bodywork comes down on the ground. Rolling and scraping are not hits; the owner of a floor or deck hears about hard ones.</summary>
        void Land(Rig r, SimContext ctx, in Vec3 at, in Vec3 n, int key, in GroundHit g)
        {
            float speed = -Vec3.Dot(r.PointVelocity(at), n); int m = Find(key); if (m >= 0) { _memory[m].Age = 0f; return; } if (speed < 0.8f) return; float mass = r.EffectiveMass(at, n), energy = 0.5f * mass * speed * speed; if (energy < 200f) return;
            Remember(key, false); r.Damage.Hit(r, ctx, at, n * (mass * speed), energy, 0.1f, g.Owner.IsNone ? new EntityRef(EntityKind.World, 0) : g.Owner, CauseKind.Collision, r.CauseEvent);
        }

        static float Inverse(Rig r, in Contact c, in Vec3 dir) => 1f / r.EffectiveMass(c.At, dir) + (c.Other != null ? 1f / c.Other.EffectiveMass(c.At, dir) : 0f);
        static Vec3 Closing(Rig r, in Contact c) => c.Other == null ? r.PointVelocity(c.At) : r.PointVelocity(c.At) - c.Other.PointVelocity(c.At);
        static void Apply(Rig r, in Contact c, in Vec3 impulse) { r.AddImpulse(c.At, impulse); c.Other?.AddImpulse(c.At, -impulse); }

        /// <summary>Turns the overlaps with one object into contacts, after settling whether the object gives way and telling everyone about a real hit.</summary>
        void Meet(Rig r, SimContext ctx, int count, int key, in ColliderDef c, Rig other, float size, float h)
        {
            var mid = new Contact { Other = other, Key = key }; float fastest = 0f; for (int i = 0; i < count; i++) { mid.At += _touch[i].At * (1f / count); float a = -Vec3.Dot(r.PointVelocity(_touch[i].At) - (other?.PointVelocity(_touch[i].At) ?? Vec3.Zero), _touch[i].Normal); if (a > fastest) { fastest = a; mid.N = _touch[i].Normal; mid.Face = _touch[i].Face; } }
            bool thin = c.Shape == ColliderShape.Cylinder && c.HalfExtents.X < 0.35f, loose = (c.Flags & ColliderFlags.Loose) != 0;
            if (fastest > 0.35f)
            {
                float closing = -Vec3.Dot(Closing(r, mid), mid.N), mass = 1f / Inverse(r, mid, mid.N), speed = MathF.Max(closing, 0.6f * fastest), energy = 0.5f * mass * speed * speed, hold = c.BreakEnergy > 0f ? c.BreakEnergy : loose ? 150f : 0f; bool gives = hold > 0f && energy > hold; int m = Find(key);
                if (gives || (m < 0 && speed > 0.8f))
                {
                    // What gives way takes its share and is gone for this vehicle; its owner removes or bends it on its next tick.
                    float left = gives ? MathF.Sqrt(MathF.Max(0f, speed * speed - 2f * hold / mass)) : 0f; Vec3 impulse = mid.N * (mass * (speed - left)); if (gives) Apply(r, mid, impulse); Remember(key, gives); other?.Hull.Remember(VehicleKey - r.S.Id, false);
                    float felt = gives ? MathF.Min(energy, hold) * 0.6f : energy, sharp = thin ? 0.85f : c.Shape == ColliderShape.Box && MathF.Min(c.HalfExtents.X, c.HalfExtents.Z) < 0.2f ? 0.5f : 0.25f; var me = new EntityRef(EntityKind.Vehicle, r.S.Id); int before = r.CauseEvent;
                    // The damage model writes the collision event. Something that gives way without a dent (a mailbox) still belongs in the record.
                    r.Damage.Hit(r, ctx, mid.At, impulse, other == null ? felt : 0.5f * energy, sharp, c.Owner, CauseKind.Collision, before); int id = r.CauseEvent;
                    if (id == before && gives && speed > 2f && ctx.Events != null) id = ctx.Events.Add(new SimEvent { Type = SimEventType.VehicleCollision, Subject = me, Source = c.Owner, Cause = CauseKind.Collision, CauseId = before, Position = mid.At, Value0 = MathF.Min(energy, hold), Value1 = speed });
                    if (other == null) ctx.Collision?.ReportImpact(key, mid.At, -impulse, energy, me, id); else other.Damage.Hit(other, ctx, mid.At, -impulse, 0.5f * energy, 0.25f, me, CauseKind.Collision, id);
                }
                else if (m >= 0) _memory[m].Age = 0f;
                if (gives) return;
            }
            float strength = Strength(mid.Face) * size * (thin ? 0.6f : 1f); if (other != null) strength = MathF.Min(strength, Strength(mid.Face) * MathF.Pow(other.Def.Mass / 2350f, 0.9f)); strength *= 1f + 5f * Crush[mid.Face] * Crush[mid.Face];
            for (int i = 0; i < count && _n < _c.Length; i++) _c[_n++] = new Contact { At = _touch[i].At, N = _touch[i].Normal, Depth = _touch[i].Depth, Face = _touch[i].Face, Key = key, Other = other, Mu = 0.42f, Limit = strength * h / count };
        }

        void Solve(Rig r, float h)
        {
            for (int i = 0; i < _n; i++) { ref Contact c = ref _c[i]; c.Mass = 1f / Inverse(r, c, c.N); float a = -Vec3.Dot(Closing(r, c), c.N); c.Restore = a > 2.5f && c.Face < 0 ? 0.08f * a : 0f; }
            for (int it = 0; it < 8; it++)
                for (int i = 0; i < _n; i++)
                {
                    ref Contact c = ref _c[i]; Vec3 v = Closing(r, c); float push = MathX.Clamp(c.Push + (c.Restore - Vec3.Dot(v, c.N)) * c.Mass, 0f, c.Limit), add = push - c.Push; c.Push = push; if (add != 0f) { Apply(r, c, c.N * add); v = Closing(r, c); }
                    Vec3 along = v - c.N * Vec3.Dot(v, c.N); float speed = along.Length; if (speed > 1e-5f && c.Push > 0f) { Vec3 dir = along * (1f / speed), was = c.Slide, now = was - dir * (speed / Inverse(r, c, dir)); float most = c.Mu * c.Push, l = now.Length; if (l > most) now *= most / l; c.Slide = now; Apply(r, c, now - was); }
                }
            Span<float> fold = stackalloc float[6]; fold.Clear();
            for (int i = 0; i < _n; i++)
            {
                ref Contact c = ref _c[i]; float over = c.Depth - Slop;
                if (c.Face >= 0 && c.Push >= c.Limit * 0.999f) { float a = -Vec3.Dot(Closing(r, c), c.N) * h; if (a > fold[c.Face]) fold[c.Face] = a; }
                else if (over > 0f) { float part = c.Other == null ? 1f : c.Other.Def.Mass / (c.Other.Def.Mass + r.Def.Mass), move = MathF.Min(over * 0.18f, 0.006f); r.Nudge(c.At, c.N, move * part); c.Other?.Nudge(c.At, -c.N, move * (1f - part)); }
            }
            for (int f = 0; f < 6; f++) if (fold[f] > 0f) Crush[f] = MathF.Min(Crush[f] + fold[f], 0.28f * r.Def.HullHalfExtents[f >> 1]);
        }

        /// <summary>A new part takes the crush of the face it closes with it.</summary>
        public void Straighten(VehiclePart part)
        {
            switch (part)
            {
                case VehiclePart.Hood: case VehiclePart.BumperF: Crush[5] = 0f; break; case VehiclePart.Tailgate: case VehiclePart.BumperR: Crush[4] = 0f; break; case VehiclePart.Roof: Crush[3] = 0f; break; case VehiclePart.Frame: Array.Clear(Crush, 0, 6); break;
                case VehiclePart.DoorFL: case VehiclePart.DoorRL: Crush[0] = 0f; break; case VehiclePart.DoorFR: case VehiclePart.DoorRR: Crush[1] = 0f; break;
            }
        }
        public void Rest() { _memories = _nearCount = _phase = 0; }
        public void Save(SaveNode n) { n.Set("phase", _phase).SetFloats("crush", Crush); SaveNode a = n.Array_("memory"); for (int i = 0; i < _memories; i++) a.AddObject().Set("key", _memory[i].Key).Set("age", _memory[i].Age).Set("broken", _memory[i].Broken); a = n.Array_("near"); for (int i = 0; i < _nearCount; i++) { a.Add(_near[i]); a.Add(_nearAge[i]); } }
        public void Load(SaveNode n) { _phase = n.GetInt("phase"); float[] f = n.GetFloats("crush"); if (f != null) Array.Copy(f, Crush, 6); SaveNode a = n["memory"]; _memories = Math.Min(a.Count, _memory.Length); for (int i = 0; i < _memories; i++) _memory[i] = new Memory { Key = a[i].GetInt("key"), Age = a[i].GetFloat("age"), Broken = a[i].GetBool("broken") }; a = n["near"]; _nearCount = Math.Min(a.Count / 2, _near.Length); for (int i = 0; i < _nearCount; i++) { _near[i] = a[2 * i].AsInt; _nearAge[i] = a[2 * i + 1].AsInt; } }
    }
}
