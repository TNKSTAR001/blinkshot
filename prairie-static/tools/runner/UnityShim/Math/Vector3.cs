using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace UnityEngine
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Vector3 : IEquatable<Vector3>, IFormattable
    {
        public const float kEpsilon = 0.00001F;
        public const float kEpsilonNormalSqrt = 1e-15F;
        public float x, y, z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0f; }
        public float this[int index]
        {
            get { switch (index) { case 0: return x; case 1: return y; case 2: return z; default: throw new IndexOutOfRangeException("Invalid Vector3 index!"); } }
            set { switch (index) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; default: throw new IndexOutOfRangeException("Invalid Vector3 index!"); } }
        }

        public static Vector3 zero => default;
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public static Vector3 back => new Vector3(0f, 0f, -1f);
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 down => new Vector3(0f, -1f, 0f);
        public static Vector3 left => new Vector3(-1f, 0f, 0f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 positiveInfinity => new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        public static Vector3 negativeInfinity => new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

        public void Set(float newX, float newY, float newZ) { x = newX; y = newY; z = newZ; }
        public float magnitude { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => MathF.Sqrt(x * x + y * y + z * z); }
        public float sqrMagnitude { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => x * x + y * y + z * z; }
        public Vector3 normalized { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Normalize(this); }
        public void Normalize() => this = Normalize(this);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 Normalize(Vector3 value) { float m = value.magnitude; return m > kEpsilon ? new Vector3(value.x / m, value.y / m, value.z / m) : default; }
        public static float Magnitude(Vector3 vector) => vector.magnitude;
        public static float SqrMagnitude(Vector3 vector) => vector.sqrMagnitude;
        public void Scale(Vector3 scale) { x *= scale.x; y *= scale.y; z *= scale.z; }
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Dot(Vector3 lhs, Vector3 rhs) => lhs.x * rhs.x + lhs.y * rhs.y + lhs.z * rhs.z;
        /// <summary>Same component formula as Unity: with +x right and +y up it gives +z forward (left-hand rule).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 Cross(Vector3 lhs, Vector3 rhs) => new Vector3(lhs.y * rhs.z - lhs.z * rhs.y, lhs.z * rhs.x - lhs.x * rhs.z, lhs.x * rhs.y - lhs.y * rhs.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Min(Vector3 lhs, Vector3 rhs) => new Vector3(Mathf.Min(lhs.x, rhs.x), Mathf.Min(lhs.y, rhs.y), Mathf.Min(lhs.z, rhs.z));
        public static Vector3 Max(Vector3 lhs, Vector3 rhs) => new Vector3(Mathf.Max(lhs.x, rhs.x), Mathf.Max(lhs.y, rhs.y), Mathf.Max(lhs.z, rhs.z));
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);

        public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistanceDelta)
        {
            Vector3 to = target - current; float sqr = to.sqrMagnitude;
            if (sqr == 0f || (maxDistanceDelta >= 0f && sqr <= maxDistanceDelta * maxDistanceDelta)) return target;
            return current + to * (maxDistanceDelta / MathF.Sqrt(sqr));
        }

        public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime, float maxSpeed)
            => SmoothDamp(current, target, ref currentVelocity, smoothTime, maxSpeed, Time.deltaTime);
        public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime)
            => SmoothDamp(current, target, ref currentVelocity, smoothTime, Mathf.Infinity, Time.deltaTime);
        /// <summary>Vector form of <see cref="Mathf.SmoothDamp(float,float,ref float,float,float,float)"/>; the speed limit applies to the length.</summary>
        public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime, float maxSpeed, float deltaTime)
        {
            smoothTime = Mathf.Max(0.0001f, smoothTime);
            float omega = 2f / smoothTime, s = omega * deltaTime;
            float decay = 1f / (1f + s + 0.48f * s * s + 0.235f * s * s * s);
            Vector3 goal = target, change = ClampMagnitude(current - target, maxSpeed * smoothTime);
            target = current - change;
            Vector3 temp = (currentVelocity + omega * change) * deltaTime;
            currentVelocity = (currentVelocity - omega * temp) * decay;
            Vector3 output = target + (change + temp) * decay;
            if (Dot(goal - current, output - goal) > 0f) { output = goal; currentVelocity = default; }
            return output;
        }

        public static Vector3 Reflect(Vector3 inDirection, Vector3 inNormal) => inDirection - 2f * Dot(inNormal, inDirection) * inNormal;
        public static Vector3 Project(Vector3 vector, Vector3 onNormal)
        {
            float sqr = onNormal.sqrMagnitude; return sqr < Mathf.Epsilon ? default : onNormal * (Dot(vector, onNormal) / sqr);
        }
        public static Vector3 ProjectOnPlane(Vector3 vector, Vector3 planeNormal)
        {
            float sqr = planeNormal.sqrMagnitude; return sqr < Mathf.Epsilon ? vector : vector - planeNormal * (Dot(vector, planeNormal) / sqr);
        }
        public static float Angle(Vector3 from, Vector3 to)
        {
            float denominator = MathF.Sqrt(from.sqrMagnitude * to.sqrMagnitude);
            return denominator < kEpsilonNormalSqrt ? 0f : MathF.Acos(Mathf.Clamp(Dot(from, to) / denominator, -1f, 1f)) * Mathf.Rad2Deg;
        }
        public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis) => Angle(from, to) * Mathf.Sign(Dot(axis, Cross(from, to)));
        public static Vector3 ClampMagnitude(Vector3 vector, float maxLength)
        {
            float sqr = vector.sqrMagnitude; return sqr > maxLength * maxLength ? vector * (maxLength / MathF.Sqrt(sqr)) : vector;
        }

        static Vector3 AnyPerpendicular(Vector3 v) => (MathF.Abs(v.x) < 0.7f ? Cross(right, v) : Cross(up, v)).normalized;

        public static Vector3 Slerp(Vector3 a, Vector3 b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));
        /// <summary>Turns the direction at constant angular speed while the length changes linearly.</summary>
        public static Vector3 SlerpUnclamped(Vector3 a, Vector3 b, float t)
        {
            float la = a.magnitude, lb = b.magnitude;
            if (la < kEpsilon || lb < kEpsilon) return LerpUnclamped(a, b, t);
            Vector3 na = a / la, nb = b / lb; float dot = Mathf.Clamp(Dot(na, nb), -1f, 1f), length = la + (lb - la) * t;
            if (dot > 0.99999f) return LerpUnclamped(na, nb, t).normalized * length;
            float angle = MathF.Acos(dot) * t;
            Vector3 side = dot < -0.99999f ? AnyPerpendicular(na) : (nb - na * dot).normalized;
            return (na * MathF.Cos(angle) + side * MathF.Sin(angle)) * length;
        }

        public static Vector3 RotateTowards(Vector3 current, Vector3 target, float maxRadiansDelta, float maxMagnitudeDelta)
        {
            float lc = current.magnitude, lt = target.magnitude;
            if (lc < kEpsilon || lt < kEpsilon) return MoveTowards(current, target, maxMagnitudeDelta);
            float length = Mathf.MoveTowards(lc, lt, maxMagnitudeDelta);
            Vector3 nc = current / lc, nt = target / lt; float dot = Mathf.Clamp(Dot(nc, nt), -1f, 1f), angle = MathF.Acos(dot);
            // A negative step turns away from the target but never past the opposite direction.
            float step = maxRadiansDelta >= 0f ? Mathf.Min(maxRadiansDelta, angle) : -Mathf.Min(-maxRadiansDelta, Mathf.PI - angle);
            if (step == angle) return nt * length;
            Vector3 side = MathF.Abs(dot) > 0.99999f ? AnyPerpendicular(nc) : (nt - nc * dot).normalized;
            return (nc * MathF.Cos(step) + side * MathF.Sin(step)) * length;
        }

        public static void OrthoNormalize(ref Vector3 normal, ref Vector3 tangent)
        {
            normal = normal.magnitude > kEpsilon ? normal.normalized : right;
            Vector3 t = tangent - normal * Dot(normal, tangent);
            tangent = t.magnitude > kEpsilon ? t.normalized : AnyPerpendicular(normal);
        }
        public static void OrthoNormalize(ref Vector3 normal, ref Vector3 tangent, ref Vector3 binormal)
        {
            OrthoNormalize(ref normal, ref tangent);
            Vector3 b = binormal - normal * Dot(normal, binormal); b -= tangent * Dot(tangent, b);
            binormal = b.magnitude > kEpsilon ? b.normalized : Cross(normal, tangent);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static bool operator ==(Vector3 lhs, Vector3 rhs) => (lhs - rhs).sqrMagnitude < kEpsilon * kEpsilon;
        public static bool operator !=(Vector3 lhs, Vector3 rhs) => !(lhs == rhs);

        public override int GetHashCode() => HashCode.Combine(x, y, z);
        public override bool Equals(object other) => other is Vector3 v && Equals(v);
        public bool Equals(Vector3 other) => x == other.x && y == other.y && z == other.z;
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider formatProvider)
        {
            if (string.IsNullOrEmpty(format)) format = "F2"; formatProvider ??= CultureInfo.InvariantCulture;
            return "(" + x.ToString(format, formatProvider) + ", " + y.ToString(format, formatProvider) + ", " + z.ToString(format, formatProvider) + ")";
        }
    }
}
