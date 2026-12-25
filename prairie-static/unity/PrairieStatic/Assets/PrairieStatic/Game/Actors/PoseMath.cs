using System.Runtime.CompilerServices;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>Rotations, springs and the two-joint solver behind every pose. Angles are radians. Nothing here allocates.</summary>
    public static class PoseMath
    {
        public const float Deg = Mathf.PI / 180f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Quaternion RotX(float a) { a *= 0.5f; return new Quaternion(Mathf.Sin(a), 0f, 0f, Mathf.Cos(a)); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Quaternion RotY(float a) { a *= 0.5f; return new Quaternion(0f, Mathf.Sin(a), 0f, Mathf.Cos(a)); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Quaternion RotZ(float a) { a *= 0.5f; return new Quaternion(0f, 0f, Mathf.Sin(a), Mathf.Cos(a)); }
        /// <summary>Rotation about a unit axis.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Quaternion Rot(in Vector3 axis, float a) { a *= 0.5f; float s = Mathf.Sin(a); return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(a)); }
        /// <summary>Heading, then nose down, then roll to the right.</summary>
        public static Quaternion Euler(float pitch, float yaw, float roll) => RotY(yaw) * RotX(pitch) * RotZ(roll);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Quaternion Conj(in Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Quaternion Unit(in Quaternion q)
        {
            float n = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w; if (n < 1e-12f) return new Quaternion(0f, 0f, 0f, 1f);
            n = 1f / Mathf.Sqrt(n); return new Quaternion(q.x * n, q.y * n, q.z * n, q.w * n);
        }
        /// <summary>Shortest-arc blend. Good to a fraction of a degree for the angles met between poses.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Quaternion Blend(in Quaternion a, in Quaternion b, float t)
        {
            float u = 1f - t; if (a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0f) t = -t;
            return Unit(new Quaternion(a.x * u + b.x * t, a.y * u + b.y * t, a.z * u + b.z * t, a.w * u + b.w * t));
        }
        /// <summary>Part of a rotation, 0 none to 1 all of it. May go beyond either end.</summary>
        public static Quaternion Part(in Quaternion q, float t) => Exp(Log(q) * t);

        /// <summary>Rotation vector: axis times angle, angle at most a half turn.</summary>
        public static Vector3 Log(in Quaternion q)
        {
            float s = q.w < 0f ? -1f : 1f, w = q.w * s, n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z); if (n < 1e-7f) return Vector3.zero;
            float k = 2f * Mathf.Atan2(n, w) / n * s; return new Vector3(q.x * k, q.y * k, q.z * k);
        }
        public static Quaternion Exp(in Vector3 v)
        {
            float a = Mathf.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z); if (a < 1e-6f) return Unit(new Quaternion(v.x * 0.5f, v.y * 0.5f, v.z * 0.5f, 1f));
            float s = Mathf.Sin(a * 0.5f) / a; return new Quaternion(v.x * s, v.y * s, v.z * s, Mathf.Cos(a * 0.5f));
        }

        /// <summary>How far a rotation turns about its own X or Y axis.</summary>
        public static float TwistX(in Quaternion q) => 2f * Mathf.Atan2(q.w < 0f ? -q.x : q.x, Mathf.Abs(q.w));
        public static float TwistY(in Quaternion q) => 2f * Mathf.Atan2(q.w < 0f ? -q.y : q.y, Mathf.Abs(q.w));

        /// <summary>Smallest rotation from one unit vector to another.</summary>
        public static Quaternion FromTo(in Vector3 a, in Vector3 b)
        {
            float d = Vector3.Dot(a, b); if (d < -0.99999f) { Vector3 side = Vector3.Cross(a, Mathf.Abs(a.x) < 0.8f ? Vector3.right : Vector3.up).normalized; return new Quaternion(side.x, side.y, side.z, 0f); }
            Vector3 c = Vector3.Cross(a, b); return Unit(new Quaternion(c.x, c.y, c.z, 1f + d));
        }
        /// <summary>The rotation that carries +X to x and +Y as near as possible to y.</summary>
        public static Quaternion Frame(Vector3 x, Vector3 y)
        {
            x = Vector3.Normalize(x); Vector3 z = Vector3.Cross(x, y); float n = z.magnitude; if (n < 1e-5f) { z = Vector3.Cross(x, Mathf.Abs(x.y) < 0.9f ? Vector3.up : Vector3.forward); n = z.magnitude; }
            z *= 1f / n; y = Vector3.Cross(z, x); float t = x.x + y.y + z.z; Quaternion q;
            if (t > 0f) { float s = Mathf.Sqrt(t + 1f) * 2f; q = new Quaternion((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, 0.25f * s); }
            else if (x.x > y.y && x.x > z.z) { float s = Mathf.Sqrt(1f + x.x - y.y - z.z) * 2f; q = new Quaternion(0.25f * s, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s); }
            else if (y.y > z.z) { float s = Mathf.Sqrt(1f + y.y - x.x - z.z) * 2f; q = new Quaternion((y.x + x.y) / s, 0.25f * s, (z.y + y.z) / s, (z.x - x.z) / s); }
            else { float s = Mathf.Sqrt(1f + z.z - x.x - y.y) * 2f; q = new Quaternion((z.x + x.z) / s, (z.y + y.z) / s, 0.25f * s, (x.y - y.x) / s); }
            return Unit(q);
        }

        // ---------------------------------------------------------------- time

        public static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        /// <summary>Smoothest reach from rest to rest, the way an arm moves.</summary>
        public static float Reach(float x) { x = Mathf.Clamp01(x); return x * x * x * (10f + x * (6f * x - 15f)); }
        public static float Ramp(float x, float from, float to) => Smooth((x - from) / (to - from));
        /// <summary>Share of the way to go in dt when half of it takes halfLife.</summary>
        public static float Ease(float dt, float halfLife) => halfLife <= 0f ? 1f : 1f - Mathf.Exp(-0.6931472f * dt / halfLife);
        public static float Wrap(float a) { a = Mathf.Repeat(a + Mathf.PI, 2f * Mathf.PI) - Mathf.PI; return a; }
        public static float Frac(float a) => a - Mathf.Floor(a);

        /// <summary>Critically damped approach; exact for any step.</summary>
        public static void Spring(ref float x, ref float v, float goal, float halfLife, float dt)
        {
            float y = 1.3862944f / Mathf.Max(1e-4f, halfLife), j0 = x - goal, j1 = v + j0 * y, e = Mathf.Exp(-y * dt); x = e * (j0 + j1 * dt) + goal; v = e * (v - j1 * y * dt);
        }
        public static void Spring(ref Vector3 x, ref Vector3 v, in Vector3 goal, float halfLife, float dt)
        {
            float y = 1.3862944f / Mathf.Max(1e-4f, halfLife), e = Mathf.Exp(-y * dt); Vector3 j0 = x - goal, j1 = v + j0 * y; x = (j0 + j1 * dt) * e + goal; v = (v - j1 * (y * dt)) * e;
        }
        /// <summary>A mass on a spring that may overshoot: natural frequency in Hz, damping below 1. Exact for any step.</summary>
        public static void Swing(ref float x, ref float v, float goal, float hertz, float damping, float dt)
        {
            float w = 2f * Mathf.PI * hertz, z = Mathf.Clamp(damping, 0.02f, 0.999f), wd = w * Mathf.Sqrt(1f - z * z), j0 = x - goal, j1 = (v + z * w * j0) / wd, e = Mathf.Exp(-z * w * dt), c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt);
            float p = j0 * c + j1 * s; x = goal + e * p; v = e * (wd * (j1 * c - j0 * s) - z * w * p);
        }
        public static void Swing(ref Vector3 x, ref Vector3 v, in Vector3 goal, float hertz, float damping, float dt)
        {
            float w = 2f * Mathf.PI * hertz, z = Mathf.Clamp(damping, 0.02f, 0.999f), wd = w * Mathf.Sqrt(1f - z * z), e = Mathf.Exp(-z * w * dt), c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt); Vector3 j0 = x - goal, j1 = (v + j0 * (z * w)) / wd;
            Vector3 p = j0 * c + j1 * s; x = goal + p * e; v = ((j1 * c - j0 * s) * wd - p * (z * w)) * e;
        }

        /// <summary>Smooth noise from -1 to 1, one bump about every unit of t.</summary>
        public static float Noise(float t, int seed)
        {
            int i = Mathf.FloorToInt(t); float f = t - i; return Mathf.Lerp(Hash(i, seed), Hash(i + 1, seed), f * f * (3f - 2f * f)) * 2f - 1f;
        }
        /// <summary>A fixed value from 0 to 1 for a pair of numbers.</summary>
        public static float Hash(int i, int seed)
        {
            unchecked { uint h = (uint)i * 374761393u + (uint)seed * 668265263u; h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16; return (h & 0xFFFFFF) / 16777216f; }
        }

        // ---------------------------------------------------------------- limbs

        /// <summary>What a limb looks like in the T-pose: which way it points and the hinge its lower half folds about.</summary>
        public static readonly Quaternion LegRest = Conj(Frame(Vector3.down, Vector3.right)), LeftArmRest = Conj(Frame(Vector3.left, Vector3.up)), RightArmRest = Conj(Frame(Vector3.right, Vector3.down));

        /// <summary>Eases the last centimetres before a limb is straight, so that knees and elbows never snap.</summary>
        public static float SoftReach(float distance, float length, float soft)
        {
            float from = length - soft; return distance <= from ? distance : length - soft * Mathf.Exp(-(distance - from) / soft);
        }

        /// <summary>
        /// Bends a limb of two bones so that its end meets the goal. pole is where the middle joint points, measured from the line between the ends.
        /// Returns the world rotations of both bones, the middle joint and the end that was really reached.
        /// </summary>
        public static void Limb(in Vector3 from, in Vector3 goal, float upper, float lower, in Vector3 pole, in Quaternion rest, float soft, out Quaternion upperRotation, out Quaternion lowerRotation, out Vector3 middle, out Vector3 end)
        {
            Vector3 d = goal - from; float n = d.magnitude; Vector3 dir = n > 1e-5f ? d / n : Vector3.down;
            n = Mathf.Max(SoftReach(n, (upper + lower) * 0.9995f, soft), Mathf.Abs(upper - lower) * 1.02f + 0.01f);
            Vector3 p = pole - dir * Vector3.Dot(pole, dir); float m = p.magnitude; if (m < 1e-4f) { p = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.forward); m = p.magnitude; }
            p *= 1f / m; float cos = Mathf.Clamp((upper * upper + n * n - lower * lower) / (2f * upper * n), -1f, 1f), sin = Mathf.Sqrt(1f - cos * cos);
            middle = from + (dir * cos + p * sin) * upper; end = from + dir * n; Vector3 hinge = Vector3.Cross(p, dir);
            upperRotation = Frame(middle - from, hinge) * rest; lowerRotation = Frame(end - middle, hinge) * rest;
        }
    }
}
