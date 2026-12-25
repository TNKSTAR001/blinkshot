using System;

namespace PrairieStatic.Sim
{
    /// <summary>Short walks around buildings: straight lines that bend at the corners of whatever stands in between, and doors instead of walls. Enough for a farmyard; roads have their own router.</summary>
    internal static class FootPaths
    {
        const float Clear = 1.1f; // m kept from a wall

        /// <summary>Fills way with the points to walk to, ending at the goal, and returns how many.</summary>
        public static int Find(IStructures all, Vec2 from, Vec2 to, Vec2[] way)
        {
            int n = 0, a = Around(all, from), b = Around(all, to); if (a != b) { if (a >= 0) { StructureInstance s = all.All[a]; n = Put(way, n, Door(s, 0f)); n = Put(way, n, Door(s, 1.6f)); } }
            int end = n; if (a != b && b >= 0) { StructureInstance s = all.All[b]; Vec2 outside = Door(s, 1.6f); n = Bend(all, end > 0 ? way[end - 1] : from, outside, way, n, a, b); n = Put(way, n, outside); n = Put(way, n, Door(s, 0f)); } else if (a != b || a < 0) n = Bend(all, end > 0 ? way[end - 1] : from, to, way, n, a, b);
            if (n >= way.Length) n = way.Length - 1; way[n++] = to; return n;
        }
        static int Put(Vec2[] way, int n, Vec2 p) { if (n < way.Length - 1) way[n++] = p; return n; }

        /// <summary>Index of the building whose footprint contains a point, -1 outside.</summary>
        public static int Around(IStructures all, Vec2 p) { for (int i = 0; i < all.All.Count; i++) { StructureInstance s = all.All[i]; if (s.Archetype == null) continue; Vec3 l = s.Pose.InverseTransformPoint(Vec3.FromXZ(p, s.Pose.Position.Y)); Vec3 h = s.Archetype.HalfExtents; if (h.X * h.Z < 260f && MathF.Abs(l.X) < h.X && MathF.Abs(l.Z) < h.Z) return i; } return -1; }

        /// <summary>The entry of a building, moved outward by some metres.</summary>
        public static Vec2 Door(StructureInstance s, float outward)
        {
            Vec3 e = s.Archetype.EntryLocal, h = s.Archetype.HalfExtents; bool side = MathF.Abs(e.X) * h.Z > MathF.Abs(e.Z) * h.X; if (side) e.X += MathF.Sign(e.X) * outward; else e.Z += (e.Z < 0f ? -1f : 1f) * outward; return s.Pose.TransformPoint(e).XZ;
        }

        /// <summary>Goes around at most three buildings, each time by the shorter way.</summary>
        static int Bend(IStructures all, Vec2 from, Vec2 to, Vec2[] way, int n, int skipA, int skipB)
        {
            int last = -1; for (int round = 0; round < 3; round++)
            {
                int hit = -1; float first = 2f; for (int i = 0; i < all.All.Count; i++) { if (i == skipA || i == skipB || i == last) continue; StructureInstance s = all.All[i]; if (s.Archetype == null || Vec2.Distance(s.Pose.Position.XZ, from) > 160f) continue; if (Crosses(s, from, to, out float t) && t < first) { first = t; hit = i; } }
                if (hit < 0) return n; StructureInstance b = all.All[hit]; Vec3 h = b.Archetype.HalfExtents; float best = float.MaxValue; Vec2 p0 = default, p1 = default; bool two = false;
                for (int c = 0; c < 4; c++)
                {
                    Vec2 q = Corner(b, h, c); float one = Vec2.Distance(from, q) + Vec2.Distance(q, to); if (one < best && !Crosses(b, from, q, out _) && !Crosses(b, q, to, out _)) { best = one; p0 = q; two = false; }
                    Vec2 r = Corner(b, h, (c + 1) & 3); float fore = Vec2.Distance(from, q) + Vec2.Distance(q, r) + Vec2.Distance(r, to), back = Vec2.Distance(from, r) + Vec2.Distance(r, q) + Vec2.Distance(q, to);
                    if (fore < best && !Crosses(b, from, q, out _) && !Crosses(b, r, to, out _)) { best = fore; p0 = q; p1 = r; two = true; } if (back < best && !Crosses(b, from, r, out _) && !Crosses(b, q, to, out _)) { best = back; p0 = r; p1 = q; two = true; }
                }
                if (best == float.MaxValue) return n; n = Put(way, n, p0); if (two) n = Put(way, n, p1); from = two ? p1 : p0; last = hit;
            }
            return n;
        }
        static Vec2 Corner(StructureInstance s, Vec3 h, int c) => s.Pose.TransformPoint(new Vec3((c == 0 || c == 3 ? -1f : 1f) * (h.X + Clear), 0f, (c < 2 ? -1f : 1f) * (h.Z + Clear))).XZ;

        /// <summary>Whether a straight walk cuts through a building, by clipping the segment against the footprint grown by a little less than the corner clearance.</summary>
        static bool Crosses(StructureInstance s, Vec2 a, Vec2 b, out float t)
        {
            Vec3 p = s.Pose.InverseTransformPoint(Vec3.FromXZ(a, s.Pose.Position.Y)), q = s.Pose.InverseTransformPoint(Vec3.FromXZ(b, s.Pose.Position.Y)); Vec3 h = s.Archetype.HalfExtents; float hx = h.X + 0.7f * Clear, hz = h.Z + 0.7f * Clear, t0 = 0f, t1 = 1f; t = 0f; if (h.X * h.Z > 260f) return false; // a grain elevator's drive goes underneath
            if (!Clip(p.X, q.X - p.X, hx, ref t0, ref t1) || !Clip(p.Z, q.Z - p.Z, hz, ref t0, ref t1)) return false; t = t0; return true;
        }
        static bool Clip(float p, float d, float h, ref float t0, ref float t1)
        {
            if (MathF.Abs(d) < 1e-6f) return MathF.Abs(p) < h; float a = (-h - p) / d, b = (h - p) / d; if (a > b) { float x = a; a = b; b = x; } if (a > t0) t0 = a; if (b < t1) t1 = b; return t0 < t1;
        }
    }
}
