using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Decides what a downward leader connects to, by the electrogeometric method engineers use for lightning protection: the leader comes
    /// straight down over (x, z) and jumps to the first thing that comes within striking distance r = 10 I^0.65 (m, kA). A tall object is
    /// reached while the leader is still high, so height wins within that radius and nothing outside it matters. Strong strokes reach further.
    /// </summary>
    internal static class StrikeAttachment
    {
        /// <summary>Distance over which the last jump happens, m. 30 kA gives 91 m.</summary>
        public static float StrikingDistance(float peakKa) => 10f * MathF.Pow(MathX.Clamp(MathF.Abs(peakKa), 3f, 300f), 0.65f);

        /// <param name="maxOffset">Only consider things this close to the given point, m. Natural strikes pass infinity.</param>
        public static void Find(SimContext ctx, float x, float z, float peakKa, float maxOffset, out EntityRef struck, out Vec3 point)
        {
            float reach = StrikingDistance(peakKa), best; ITerrain land = ctx.Terrain; float ground = land != null ? land.Height(x, z) : 0f;
            point = new Vec3(x, ground, z); struck = new EntityRef(EntityKind.GroundCell, GroundCells.Id(x, z));
            // Earth itself: striking distance to flat ground is a little shorter than to a conductor. Rises nearby count as raised ground.
            float groundReach = 0.9f * reach; best = ground + groundReach;
            if (land != null && maxOffset > 30f)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * (MathX.TwoPi / 8f) + (i < 8 ? 0f : 0.39f), d = reach * (i < 8 ? 0.35f : 0.7f), px = x + MathF.Sin(a) * d, pz = z + MathF.Cos(a) * d; var p = new Vec3(px, land.Height(px, pz), pz);
                    if (Closer(p, x, z, groundReach, ref best)) { point = p; struck = new EntityRef(EntityKind.GroundCell, GroundCells.Id(px, pz)); }
                }
            }
            Structures(ctx, x, z, reach, maxOffset, ref best, ref struck, ref point);
            Poles(ctx, x, z, reach, maxOffset, ref best, ref struck, ref point);
            Trees(ctx, x, z, reach, maxOffset, ref best, ref struck, ref point);
            Vehicles(ctx, x, z, reach, maxOffset, ref best, ref struck, ref point);
        }

        /// <summary>Raises best to the leader height at which it would jump to p, when p is in reach and earlier than anything so far.</summary>
        static bool Closer(Vec3 p, float x, float z, float reach, ref float best)
        {
            float dx = p.X - x, dz = p.Z - z, left = reach * reach - dx * dx - dz * dz; if (!(left > 0f)) return false;
            float at = p.Y + MathF.Sqrt(left); if (at <= best) return false; best = at; return true;
        }

        static void Structures(SimContext ctx, float x, float z, float reach, float maxOffset, ref float best, ref EntityRef struck, ref Vec3 point)
        {
            var all = ctx.Structures?.All; if (all == null) return;
            for (int s = 0; s < all.Count; s++)
            {
                StructureInstance inst = all[s]; StructureArchetype a = inst?.Archetype; if (a == null) continue;
                Vec3 at = inst.Pose.Position; float radius = MathF.Sqrt(a.HalfExtents.X * a.HalfExtents.X + a.HalfExtents.Z * a.HalfExtents.Z), top = MathF.Max(a.RidgeHeight, 2f * a.HalfExtents.Y);
                float dx = at.X - x, dz = at.Z - z, d = MathF.Sqrt(dx * dx + dz * dz); if (d - radius > MathF.Min(reach, maxOffset)) continue;
                ComponentDef[] defs = a.Components; ComponentState[] now = inst.Components;
                if (defs == null || defs.Length == 0 || now == null)
                {
                    // no parts to pick from: treat the building as one block of its ridge height
                    Vec3 l = inst.Pose.InverseTransformPoint(new Vec3(x, at.Y, z)); l = new Vec3(MathX.Clamp(l.X, -a.HalfExtents.X, a.HalfExtents.X), top, MathX.Clamp(l.Z, -a.HalfExtents.Z, a.HalfExtents.Z));
                    Vec3 w = inst.Pose.TransformPoint(l); if (Within(w, x, z, maxOffset) && Closer(w, x, z, reach, ref best)) { point = w; struck = new EntityRef(EntityKind.Structure, inst.Id); }
                    continue;
                }
                int n = Math.Min(defs.Length, now.Length);
                for (int c = 0; c < n; c++)
                {
                    if (now[c].Status > ComponentStatus.Loosened || defs[c] == null) continue; Vec3 w = TopPoint(inst, defs[c], now[c].Offset.Position, x, z);
                    if (Within(w, x, z, maxOffset) && Closer(w, x, z, reach, ref best)) { point = w; struck = new EntityRef(EntityKind.StructureComponent, inst.Id, defs[c].Id); }
                }
            }
        }

        /// <summary>Highest point of a component box; along level edges the spot nearest the leader.</summary>
        static Vec3 TopPoint(StructureInstance inst, ComponentDef def, Vec3 sag, float x, float z)
        {
            Quat r = inst.Pose.Rotation * def.Local.Rotation; Vec3 c = inst.Pose.TransformPoint(def.Local.Position + sag), h = def.HalfExtents, p = c;
            for (int k = 0; k < 3; k++)
            {
                Vec3 axis = r.Rotate(k == 0 ? Vec3.Right : k == 1 ? Vec3.Up : Vec3.Forward); float half = h[k]; if (half <= 0f) continue;
                float s = MathF.Abs(axis.Y) > 0.12f ? half * MathF.Sign(axis.Y) : MathX.Clamp((x - c.X) * axis.X + (z - c.Z) * axis.Z, -half, half); p += axis * s;
            }
            return p;
        }

        static void Poles(SimContext ctx, float x, float z, float reach, float maxOffset, ref float best, ref EntityRef struck, ref Vec3 point)
        {
            PowerNodeDef[] defs = ctx.District?.PowerNodes; if (defs == null) return; var now = ctx.Power?.Nodes;
            for (int i = 0; i < defs.Length; i++)
            {
                PowerNodeDef d = defs[i]; if (d == null || d.Height < 1f || d.Kind == PowerNodeKind.Consumer) continue; if (now != null && i < now.Count && now[i].Status >= PoleStatus.Snapped) continue;
                var p = new Vec3(d.Position.X, Base(ctx, d.Position) + d.Height, d.Position.Z);
                if (Within(p, x, z, maxOffset) && Closer(p, x, z, reach, ref best)) { point = p; struck = new EntityRef(EntityKind.Pole, d.Id); }
            }
        }

        static void Trees(SimContext ctx, float x, float z, float reach, float maxOffset, ref float best, ref EntityRef struck, ref Vec3 point)
        {
            TreeDef[] defs = ctx.District?.Trees; if (defs == null) return; var now = ctx.Crops?.Trees;
            for (int i = 0; i < defs.Length; i++)
            {
                if (now != null && i < now.Count && now[i].Fallen) continue; var p = new Vec3(defs[i].Position.X, 0f, defs[i].Position.Y); p.Y = Base(ctx, p) + defs[i].Height;
                // a living tree is a poor conductor next to a mast or a wired pole, so it is reached a little later
                if (Within(p, x, z, MathF.Max(maxOffset, maxOffset < 30f ? defs[i].CrownRadius : 0f)) && Closer(p, x, z, 0.95f * reach, ref best)) { point = p; struck = new EntityRef(EntityKind.Tree, defs[i].Id); }
            }
        }

        static void Vehicles(SimContext ctx, float x, float z, float reach, float maxOffset, ref float best, ref EntityRef struck, ref Vec3 point)
        {
            var all = ctx.Vehicles?.All; if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                VehicleState v = all[i]; if (v == null) continue; Vec3 p = v.Body.Position; p.Y += v.Def != null ? v.Def.Height : 1.8f;
                // low, on rubber and moving: last in line, only struck when the leader is nearly overhead on open ground
                if (Within(p, x, z, maxOffset) && Closer(p, x, z, 0.89f * reach, ref best)) { point = p; struck = new EntityRef(EntityKind.Vehicle, v.Id); }
            }
        }

        static bool Within(Vec3 p, float x, float z, float maxOffset) { float dx = p.X - x, dz = p.Z - z; return dx * dx + dz * dz <= maxOffset * maxOffset; }
        static float Base(SimContext ctx, Vec3 p) => ctx.Terrain != null ? ctx.Terrain.Height(p.X, p.Z) : p.Y;
    }

    /// <summary>
    /// The 4 m ground cells fires burn in, as stable ids for EntityRef(GroundCell, id). Covers 65 km either side of the origin.
    /// </summary>
    public static class GroundCells
    {
        public const float Size = 4f, Area = Size * Size; const int Half = 16384, Row = 32768;
        public static int Index(float v) => MathX.Clamp((int)MathF.Floor(v / Size), -Half, Half - 1);
        public static int Id(float x, float z) => Pack(Index(x), Index(z));
        public static int Pack(int ix, int iz) => (iz + Half) * Row + (ix + Half);
        public static void Unpack(int id, out int ix, out int iz) { ix = (id & (Row - 1)) - Half; iz = (id >> 15) - Half; }
        /// <summary>Centre of a cell in metres (east, north).</summary>
        public static Vec2 Center(int id) { Unpack(id, out int ix, out int iz); return new Vec2((ix + 0.5f) * Size, (iz + 0.5f) * Size); }
    }
}
