using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>Small numeric helpers shared by every module. Pure functions only.</summary>
    public static class MathX
    {
        public const float Pi = MathF.PI, TwoPi = MathF.PI * 2f, HalfPi = MathF.PI * 0.5f;
        public const float Deg2Rad = MathF.PI / 180f, Rad2Deg = 180f / MathF.PI;
        public const float MphPerMs = 2.2369363f, KmhPerMs = 3.6f, KnotsPerMs = 1.9438445f, FeetPerMetre = 3.2808399f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Saturate(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        public static float InverseLerp(float a, float b, float v) => MathF.Abs(b - a) < 1e-12f ? 0f : Saturate((v - a) / (b - a));
        public static float Remap(float v, float inLo, float inHi, float outLo, float outHi) => Lerp(outLo, outHi, InverseLerp(inLo, inHi, v));
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float SmoothStep(float lo, float hi, float v) { float t = Saturate((v - lo) / (hi - lo)); return t * t * (3f - 2f * t); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float SmootherStep(float lo, float hi, float v) { float t = Saturate((v - lo) / (hi - lo)); return t * t * t * (t * (t * 6f - 15f) + 10f); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Sq(float v) => v * v;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Cube(float v) => v * v * v;
        public static float Gauss(float x, float sigma) => MathF.Exp(-0.5f * x * x / (sigma * sigma));
        /// <summary>Frame-rate independent approach factor: value += (target - value) * Approach(dt, tau).</summary>
        public static float Approach(float dt, float tau) => tau <= 1e-6f ? 1f : 1f - MathF.Exp(-dt / tau);
        public static float MoveTowards(float v, float target, float maxDelta) => MathF.Abs(target - v) <= maxDelta ? target : v + MathF.Sign(target - v) * maxDelta;
        public static float WrapPi(float a) { a = (a + Pi) % TwoPi; if (a < 0f) a += TwoPi; return a - Pi; }
        public static float WrapTwoPi(float a) { a %= TwoPi; return a < 0f ? a + TwoPi : a; }
        public static float DeltaAngle(float from, float to) => WrapPi(to - from);

        /// <summary>Compass bearing in radians [0, 2pi) of a horizontal (east, north) vector.</summary>
        public static float Bearing(Vec2 d) => WrapTwoPi(MathF.Atan2(d.X, d.Y));
        /// <summary>Unit horizontal vector pointing along a compass bearing.</summary>
        public static Vec2 FromBearing(float radians) => new Vec2(MathF.Sin(radians), MathF.Cos(radians));
        /// <summary>Meteorological direction in degrees: the compass direction the wind blows FROM.</summary>
        public static float WindFromDeg(Vec3 wind) => Bearing(new Vec2(-wind.X, -wind.Z)) * Rad2Deg;
        /// <summary>Horizontal air motion for a meteorological wind (from-direction in degrees, speed m/s).</summary>
        public static Vec2 WindVector(float fromDeg, float speed) => FromBearing((fromDeg + 180f) * Deg2Rad) * speed;

        /// <summary>Distance from p to segment ab, with the clamped parameter t.</summary>
        public static float DistanceToSegment(Vec3 p, Vec3 a, Vec3 b, out float t)
        {
            Vec3 ab = b - a; float d = ab.SqrLength; t = d > 1e-12f ? Saturate(Vec3.Dot(p - a, ab) / d) : 0f;
            return (p - (a + ab * t)).Length;
        }
        public static float DistanceToSegment(Vec2 p, Vec2 a, Vec2 b, out float t)
        {
            Vec2 ab = b - a; float d = ab.SqrLength; t = d > 1e-12f ? Saturate(Vec2.Dot(p - a, ab) / d) : 0f;
            return (p - (a + ab * t)).Length;
        }
        /// <summary>Closest approach of two segments; returns distance and both parameters.</summary>
        public static float SegmentSegmentDistance(Vec3 p1, Vec3 q1, Vec3 p2, Vec3 q2, out float s, out float t)
        {
            Vec3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2; float a = d1.SqrLength, e = d2.SqrLength, f = Vec3.Dot(d2, r);
            if (a <= 1e-12f && e <= 1e-12f) { s = t = 0f; return r.Length; }
            if (a <= 1e-12f) { s = 0f; t = Saturate(f / e); }
            else
            {
                float c = Vec3.Dot(d1, r);
                if (e <= 1e-12f) { t = 0f; s = Saturate(-c / a); }
                else
                {
                    float b = Vec3.Dot(d1, d2), den = a * e - b * b;
                    s = den > 1e-12f ? Saturate((b * f - c * e) / den) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Saturate(-c / a); } else if (t > 1f) { t = 1f; s = Saturate((b - c) / a); }
                }
            }
            return ((p1 + d1 * s) - (p2 + d2 * t)).Length;
        }
        /// <summary>Catmull-Rom interpolation through p1..p2.</summary>
        public static Vec3 CatmullRom(Vec3 p0, Vec3 p1, Vec3 p2, Vec3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (p1 * 2f + (p2 - p0) * t + (p0 * 2f - p1 * 5f + p2 * 4f - p3) * t2 + (p1 * 3f - p0 - p2 * 3f + p3) * t3) * 0.5f;
        }
    }

    /// <summary>Piecewise-linear lookup table with clamped ends.</summary>
    [Serializable]
    public sealed class LinearCurve
    {
        public readonly float[] X, Y;
        public LinearCurve(params float[] xyPairs)
        {
            int n = xyPairs.Length / 2; X = new float[n]; Y = new float[n];
            for (int i = 0; i < n; i++) { X[i] = xyPairs[i * 2]; Y[i] = xyPairs[i * 2 + 1]; }
        }
        public float Evaluate(float x)
        {
            int n = X.Length; if (n == 0) return 0f; if (x <= X[0]) return Y[0]; if (x >= X[n - 1]) return Y[n - 1];
            int lo = 0, hi = n - 1; while (hi - lo > 1) { int m = (lo + hi) >> 1; if (X[m] <= x) lo = m; else hi = m; }
            return Y[lo] + (Y[hi] - Y[lo]) * ((x - X[lo]) / (X[hi] - X[lo]));
        }
    }
}
