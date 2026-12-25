using System;
using System.Collections.Generic;
using PrairieStatic.Sim.Content;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// Shapes that come with the district rather than with a system: props, fences, and a plain deck for each bridge. Whoever registers a shape for
    /// the same thing takes over from the one here. Fences go when the wind or a truck has laid them down; a prop goes when it is hit
    /// harder than its footing holds, and carries on as a piece of debris.
    /// </summary>
    internal sealed class Fixtures
    {
        struct Seed { public ColliderDef Def; public int Id, Piece; public float Along; }
        const float FenceBox = 24f; // m, longest straight box; keeps wire within a hand of rolling ground
        readonly DistrictDef _d; readonly Seed[] _seeds; readonly int[] _fence; readonly int _deck; int _debrisSeen;

        public Fixtures(DistrictDef district, ITerrain terrain)
        {
            _d = district ?? new DistrictDef(); var list = new List<Seed>(); var shapes = new List<ColliderDef>(); foreach (PropDef p in _d.Props) PropShapes.Build(p, terrain, shapes); foreach (ColliderDef c in shapes) list.Add(new Seed { Def = c });
            _fence = new int[_d.Fences.Length + 1]; for (int f = 0; f < _d.Fences.Length; f++) { _fence[f] = list.Count; Fence(_d.Fences[f], terrain, list); } _fence[_d.Fences.Length] = _deck = list.Count;
            foreach (BridgeDef b in _d.Bridges)
            {
                Vec3 run = b.End - b.Start; float length = run.Length; if (length < 0.5f || b.Width <= 0f) continue; float t = MathF.Max(0.1f, b.DeckThickness); Quat q = Quat.LookRotation(run / length, Vec3.Up);
                list.Add(new Seed { Def = new ColliderDef { Owner = new EntityRef(EntityKind.Bridge, b.Id), Shape = ColliderShape.Box, Pose = new Pose3((b.Start + b.End) * 0.5f - q.Up * (t * 0.5f), q), HalfExtents = new Vec3(b.Width * 0.5f, t * 0.5f, length * 0.5f), Flags = ColliderFlags.Solid | ColliderFlags.Walkable | ColliderFlags.BlocksSight | ColliderFlags.BlocksWind, Surface = SurfaceType.BridgeDeck }, Piece = b.StructureId });
            }
            _seeds = list.ToArray();
        }

        static void Fence(FenceDef d, ITerrain terrain, List<Seed> list)
        {
            if (d.Points == null) return; float total = 0f, run = 0f; for (int i = 1; i < d.Points.Length; i++) total += Vec2.Distance(d.Points[i - 1], d.Points[i]); if (total < 0.1f) return;
            for (int i = 1; i < d.Points.Length; i++)
            {
                Vec2 a = d.Points[i - 1], b = d.Points[i]; float l = Vec2.Distance(a, b); int n = Math.Max(1, (int)MathF.Ceiling(l / FenceBox)); if (l < 0.05f) continue;
                for (int k = 0; k < n; k++)
                {
                    Vec2 p = Vec2.Lerp(a, b, k / (float)n), q = Vec2.Lerp(a, b, (k + 1) / (float)n); Vec3 u = new Vec3(p.X, terrain?.Height(p.X, p.Y) ?? 0f, p.Y), v = new Vec3(q.X, terrain?.Height(q.X, q.Y) ?? 0f, q.Y), way = v - u; float half = 0.5f * d.Height + 0.2f; Quat turn = Quat.LookRotation(way.Normalized, Vec3.Up);
                    // Wire stops a person and a tumbling sheet of tin, not a truck, the view or the wind.
                    list.Add(new Seed { Piece = i - 1, Along = (run + l * (k + 0.5f) / n) / total, Def = new ColliderDef { Owner = new EntityRef(EntityKind.Fence, d.Id, i - 1), Shape = ColliderShape.Box, Pose = new Pose3((u + v) * 0.5f + turn.Up * (half - 0.4f), turn), HalfExtents = new Vec3(0.05f, half, 0.5f * way.Length), Flags = ColliderFlags.Breakaway, Surface = SurfaceType.Metal, BreakEnergy = d.BarbedWire ? 4500f : 2600f } });
                }
                run += l;
            }
        }

        public void Register(CollisionWorld world) { for (int i = 0; i < _seeds.Length; i++) _seeds[i].Id = world.Insert(_seeds[i].Def); }
        void Release(CollisionWorld world, int i) { if (_seeds[i].Id == 0) return; int id = _seeds[i].Id; _seeds[i].Id = 0; world.Remove(id); }

        /// <summary>Someone registers a shape: if it stands for one of ours, ours goes.</summary>
        public void Yield(CollisionWorld world, in ColliderDef def)
        {
            EntityRef o = def.Owner;
            if (o.Kind == EntityKind.Prop) DropProp(world, o.Id);
            else if (o.Kind == EntityKind.Fence) { for (int i = _fence[0]; i < _deck; i++) if (_seeds[i].Def.Owner.Id == o.Id && (o.Sub < 0 || o.Sub == _seeds[i].Piece)) Release(world, i); }
            else if ((def.Flags & ColliderFlags.Walkable) != 0 && (o.Kind == EntityKind.StructureComponent || o.Kind == EntityKind.Structure || o.Kind == EntityKind.Bridge)) for (int i = _deck; i < _seeds.Length; i++) if (_seeds[i].Id != 0 && (o.Kind == EntityKind.Bridge ? _seeds[i].Def.Owner.Id == o.Id : _seeds[i].Piece == o.Id)) Release(world, i);
        }
        bool DropProp(CollisionWorld world, int id) { bool any = false; for (int i = 0; i < _fence[0]; i++) if (_seeds[i].Def.Owner.Id == id && _seeds[i].Id != 0) { Release(world, i); any = true; } return any; }

        public void Tick(CollisionWorld world, SimContext ctx)
        {
            if (ctx == null) return; var fences = ctx.Crops?.Fences;
            if (fences != null)
            {
                int n = Math.Min(fences.Count, _fence.Length - 1);
                for (int f = ctx.Tick & 3; f < n; f += 4)
                {
                    float[] down = fences[f].SegmentDown; if (down == null || down.Length == 0) continue; bool pieces = down.Length == _d.Fences[f].Points.Length - 1;
                    for (int i = _fence[f]; i < _fence[f + 1]; i++) if (_seeds[i].Id != 0 && down[pieces ? _seeds[i].Piece : Math.Min(down.Length - 1, (int)(_seeds[i].Along * down.Length))] >= 0.5f) Release(world, i);
                }
            }
            if (_fence[0] == 0) return;
            for (int i = 0; i < world.Impacts.Count; i++) { ImpactReport r = world.Impacts[i]; if (r.Tick == ctx.Tick - 1 && r.Owner.Kind == EntityKind.Prop) Knock(world, ctx, r); }
            var bodies = ctx.Debris?.Bodies; if (bodies == null || (ctx.Tick & 7) != 3) return; int top = _debrisSeen; for (int i = 0; i < bodies.Count; i++) { DebrisBody b = bodies[i]; if (b.Id <= _debrisSeen) continue; top = Math.Max(top, b.Id); if (b.Origin.Kind == EntityKind.Prop) DropProp(world, b.Origin.Id); } _debrisSeen = top;
        }

        /// <summary>A prop struck harder than it is planted leaves its place and becomes a loose body with the speed the blow gave it.</summary>
        void Knock(CollisionWorld world, SimContext ctx, in ImpactReport r)
        {
            float hold = float.MaxValue; for (int i = 0; i < _fence[0]; i++) if (_seeds[i].Def.Owner.Id == r.Owner.Id && _seeds[i].Id != 0) hold = _seeds[i].Def.BreakEnergy; if (hold <= 0f || r.Energy < hold) return; DropProp(world, r.Owner.Id); if (ctx.Debris == null) return;
            var bodies = ctx.Debris.Bodies; for (int i = 0; bodies != null && i < bodies.Count; i++) if (bodies[i].Origin.Kind == EntityKind.Prop && bodies[i].Origin.Id == r.Owner.Id) return; PropDef p = Array.Find(_d.Props, new Match(r.Owner.Id).Is); if (p == null) return;
            // What the footing took is gone; the rest shows as speed along the blow, no faster than the thing that struck it.
            float mass = MathF.Max(5f, p.Mass), push = r.Impulse.Length, speed = push > 0f ? MathF.Min(MathF.Min(push / mass, 2f * r.Energy / push), MathF.Sqrt(2f * MathF.Max(0f, r.Energy - 0.5f * hold) / mass)) : 0f; Vec3 way = push > 0f ? r.Impulse / push : Vec3.Zero, centre = p.Pose.Position + Vec3.Up * (p.HalfExtents.Y + 0.02f);
            MotionState m = MotionState.At(centre, p.Pose.Rotation); m.Velocity = way * speed + Vec3.Up * MathF.Min(1.5f, 0.15f * speed); m.AngularVelocity = Vec3.Cross(Vec3.Up, way) * MathF.Min(6f, speed / MathF.Max(0.5f, p.HalfExtents.Y));
            ctx.Debris.Spawn(new DebrisBody { Shape = Form(p), Material = p.Model.StartsWith("round_bale", StringComparison.Ordinal) ? MaterialKind.Vegetation : MaterialKind.StructuralSteel, Style = p.Model, Origin = r.Owner, Body = m, PreviousBody = m, HalfExtents = p.HalfExtents, Mass = mass, Hazard = mass > 25f, SpawnTime = ctx.Time, CauseEvent = r.CauseEvent }, r.CauseEvent);
        }
        readonly struct Match { readonly int _id; public Match(int id) { _id = id; } public bool Is(PropDef p) => p.Id == _id; }
        static DebrisShape Form(PropDef p)
        {
            if (p.Model.StartsWith("round_bale", StringComparison.Ordinal)) return DebrisShape.Bale; Vec3 h = p.HalfExtents; float lo = MathF.Min(h.X, MathF.Min(h.Y, h.Z)), hi = MathF.Max(h.X, MathF.Max(h.Y, h.Z)), mid = h.X + h.Y + h.Z - lo - hi; return lo < 0.2f * mid ? DebrisShape.Panel : mid < 0.35f * hi ? DebrisShape.Board : DebrisShape.Chunk;
        }

        public void Save(SaveNode node) { var b = new byte[_seeds.Length]; for (int i = 0; i < b.Length; i++) b[i] = _seeds[i].Id != 0 ? (byte)1 : (byte)0; node.SetBytes("fixtures", b).Set("debris", _debrisSeen); }
        public void Load(CollisionWorld world, SaveNode node)
        {
            _debrisSeen = node.GetInt("debris"); byte[] b = node.GetBytes("fixtures"); if (b == null) return; for (int i = 0; i < Math.Min(b.Length, _seeds.Length); i++) if (b[i] == 0) Release(world, i); else if (_seeds[i].Id == 0) _seeds[i].Id = world.Insert(_seeds[i].Def);
        }
    }
}
