using System;

namespace PrairieStatic.Sim.VehicleDynamics
{
    /// <summary>One place where bodywork and something else overlap. Normal pushes the vehicle out.</summary>
    internal struct HullTouch
    {
        public Vec3 At, Normal; public float Depth;
        /// <summary>Hull face taking the load: 0..5 for -X +X -Y +Y -Z +Z.</summary>
        public int Face;
    }

    /// <summary>
    /// Overlap of the hull box with a box, an upright cylinder or a sphere. Edges of each box are clipped against the other and the middle of what is left
    /// becomes a contact, which gives a square hit two sides to rest on and a building corner a proper bite. The face to push out of is the one the
    /// point came in through, judged by relative velocity, so a thin wall never spits a truck out on the far side.
    /// </summary>
    internal static class HullShapes
    {
        static readonly sbyte[] Edges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
        static Vec3 Corner(in Vec3 h, int i) => new Vec3((i & 1) == 0 ? -h.X : h.X, (i & 2) == 0 ? -h.Y : h.Y, (i & 4) == 0 ? -h.Z : h.Z);

        /// <summary>Part of segment a-b inside a centred box, as its midpoint. False when it stays outside.</summary>
        static bool Clip(in Vec3 a, in Vec3 b, in Vec3 h, out Vec3 mid)
        {
            float t0 = 0f, t1 = 1f; mid = default; Vec3 d = b - a;
            for (int k = 0; k < 3; k++)
            {
                float p = a[k], v = d[k], e = h[k]; if (MathF.Abs(v) < 1e-7f) { if (MathF.Abs(p) >= e) return false; continue; }
                float u0 = (-e - p) / v, u1 = (e - p) / v; if (u0 > u1) { float s = u0; u0 = u1; u1 = s; } if (u0 > t0) t0 = u0; if (u1 < t1) t1 = u1; if (t0 >= t1) return false;
            }
            mid = a + d * (0.5f * (t0 + t1)); return true;
        }

        /// <summary>Face of a centred box that a point inside it, moving with v relative to the box, most likely entered through.</summary>
        static int EntryFace(in Vec3 p, in Vec3 v, in Vec3 h, out float depth)
        {
            int best = 0; depth = 0f; float soonest = float.MaxValue;
            for (int k = 0; k < 3; k++)
            {
                float speed = MathF.Abs(v[k]), low = p[k] + h[k], high = h[k] - p[k]; bool fromLow = speed > 0.4f ? v[k] > 0f : low < high; float d = MathF.Max(0f, fromLow ? low : high), time = d / MathF.Max(speed, 0.4f);
                if (time < soonest) { soonest = time; best = 2 * k + (fromLow ? 0 : 1); depth = d; }
            }
            return best;
        }
        public static Vec3 FaceNormal(int face) { Vec3 n = Vec3.Zero; n[face >> 1] = (face & 1) == 0 ? -1f : 1f; return n; }

        /// <summary>Fills contacts from index n on and returns the new count. velocity is the hull's at its centre, relative to the shape; spin is ignored here.</summary>
        public static int Overlap(in Pose3 hull, in Vec3 half, in ColliderDef c, in Vec3 velocity, float strongHeight, HullTouch[] list, int n)
        {
            if (c.Shape != ColliderShape.Box) return Round(hull, half, c, velocity, strongHeight, list, n);
            // Hull edges inside the obstacle.
            Vec3 v = c.Pose.InverseTransformDirection(velocity); Span<Vec3> q = stackalloc Vec3[8]; for (int i = 0; i < 8; i++) q[i] = c.Pose.InverseTransformPoint(hull.TransformPoint(Corner(half, i)));
            for (int e = 0; e < 24 && n < list.Length; e += 2)
                if (Clip(q[Edges[e]], q[Edges[e + 1]], c.HalfExtents, out Vec3 mid)) { int f = EntryFace(mid, v, c.HalfExtents, out float depth); Vec3 at = c.Pose.TransformPoint(mid), normal = c.Pose.TransformDirection(FaceNormal(f)); list[n++] = new HullTouch { At = at, Normal = normal, Depth = depth, Face = Facing(hull.InverseTransformDirection(-normal)) }; }
            // Obstacle edges inside the hull.
            v = hull.InverseTransformDirection(-velocity); for (int i = 0; i < 8; i++) q[i] = hull.InverseTransformPoint(c.Pose.TransformPoint(Corner(c.HalfExtents, i)));
            for (int e = 0; e < 24 && n < list.Length; e += 2)
                if (Clip(q[Edges[e]], q[Edges[e + 1]], half, out Vec3 mid)) { int f = EntryFace(mid, v, half, out float depth); list[n++] = new HullTouch { At = hull.TransformPoint(mid), Normal = hull.TransformDirection(-FaceNormal(f)), Depth = depth, Face = f }; }
            return n;
        }
        static int Facing(in Vec3 d) { float x = MathF.Abs(d.X), y = MathF.Abs(d.Y), z = MathF.Abs(d.Z); return x >= y && x >= z ? (d.X < 0f ? 0 : 1) : y >= z ? (d.Y < 0f ? 2 : 3) : d.Z < 0f ? 4 : 5; }

        static int Round(in Pose3 hull, in Vec3 half, in ColliderDef c, in Vec3 velocity, float strongHeight, HullTouch[] list, int n)
        {
            if (n >= list.Length) return n; Vec3 p = hull.InverseTransformPoint(c.Pose.Position);
            if (c.Shape == ColliderShape.Cylinder)
            {
                // A post loads the hull where frame and bumper are, as far as the post reaches that height.
                Vec3 a = hull.InverseTransformPoint(c.Pose.TransformPoint(new Vec3(0f, -c.HalfExtents.Y, 0f))), b = hull.InverseTransformPoint(c.Pose.TransformPoint(new Vec3(0f, c.HalfExtents.Y, 0f))), d = b - a; float t;
                if (MathF.Abs(d.Y) > 0.35f * d.Length) t = (strongHeight - a.Y) / d.Y; else t = MathX.Saturate(-Vec3.Dot(a, d) / MathF.Max(1e-6f, d.SqrLength)); p = a + d * MathX.Saturate(t);
            }
            Vec3 near = new Vec3(MathX.Clamp(p.X, -half.X, half.X), MathX.Clamp(p.Y, -half.Y, half.Y), MathX.Clamp(p.Z, -half.Z, half.Z)), away = p - near; float r = c.HalfExtents.X, dist = away.Length; if (dist >= r) return n;
            if (dist > 1e-5f) { Vec3 dir = away / dist; list[n++] = new HullTouch { At = hull.TransformPoint(near), Normal = hull.TransformDirection(-dir), Depth = r - dist, Face = Facing(dir) }; return n; }
            int f = EntryFace(p, hull.InverseTransformDirection(-velocity), half, out float depth); list[n++] = new HullTouch { At = hull.TransformPoint(near), Normal = hull.TransformDirection(-FaceNormal(f)), Depth = depth + r, Face = f }; return n;
        }
    }
}
