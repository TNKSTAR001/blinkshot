using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>Small geometric tests shared by falling trees, flying debris and conductors.</summary>
    internal static class Shapes
    {
        /// <summary>Clips segment ab against a box centred on the origin. t0..t1 is the part inside. A segment that only touches counts as a hit.</summary>
        public static bool SegmentBox(in Vec3 a, in Vec3 b, in Vec3 half, out float t0, out float t1)
        {
            t0 = 0f; t1 = 1f; Vec3 d = b - a;
            return Slab(a.X, d.X, half.X, ref t0, ref t1) && Slab(a.Y, d.Y, half.Y, ref t0, ref t1) && Slab(a.Z, d.Z, half.Z, ref t0, ref t1);
        }
        static bool Slab(float a, float d, float h, ref float t0, ref float t1)
        {
            if (MathF.Abs(d) < 1e-9f) return a >= -h && a <= h;
            float inv = 1f / d, p = (-h - a) * inv, q = (h - a) * inv; if (p > q) { float s = p; p = q; q = s; }
            if (p > t0) t0 = p; if (q < t1) t1 = q; return t0 <= t1;
        }

        /// <summary>Crossing of two plan segments; s and t are the parameters along ab and cd.</summary>
        public static bool Cross(Vec2 a, Vec2 b, Vec2 c, Vec2 d, out float s, out float t)
        {
            Vec2 u = b - a, v = d - c, w = c - a; float den = Vec2.Cross(u, v); s = t = 0f; if (MathF.Abs(den) < 1e-9f) return false;
            s = Vec2.Cross(w, v) / den; t = Vec2.Cross(w, u) / den; return s >= 0f && s <= 1f && t >= 0f && t <= 1f;
        }

        public static Vec3 Abs(in Vec3 v) => new Vec3(MathF.Abs(v.X), MathF.Abs(v.Y), MathF.Abs(v.Z));
        public static bool Finite(in Quat q) { float s = q.X + q.Y + q.Z + q.W; return !(float.IsNaN(s) || float.IsInfinity(s)); }
        /// <summary>Upright vector tipped by an angle toward a compass heading.</summary>
        public static Vec3 Tipped(float angle, float heading) { float s = MathF.Sin(angle); return new Vec3(s * MathF.Sin(heading), MathF.Cos(angle), s * MathF.Cos(heading)); }
        /// <summary>Rotation that tips an upright object by an angle toward a compass heading.</summary>
        public static Quat Tip(float angle, float heading) => Quat.AxisAngle(new Vec3(MathF.Cos(heading), 0f, -MathF.Sin(heading)), angle);
    }
}
