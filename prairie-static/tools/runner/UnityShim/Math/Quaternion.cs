using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace UnityEngine
{
    /// <summary>
    /// Unit quaternion. a * b applies b first. Euler angles are applied z, then x, then y, all about the fixed axes, so
    /// Euler(x, y, z) == AngleAxis(y, up) * AngleAxis(x, right) * AngleAxis(z, forward).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Quaternion : IEquatable<Quaternion>, IFormattable
    {
        public float x, y, z, w;
        public const float kEpsilon = 0.000001F;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public float this[int index]
        {
            get { switch (index) { case 0: return x; case 1: return y; case 2: return z; case 3: return w; default: throw new IndexOutOfRangeException("Invalid Quaternion index!"); } }
            set { switch (index) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; case 3: w = value; break; default: throw new IndexOutOfRangeException("Invalid Quaternion index!"); } }
        }
        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);
        public void Set(float newX, float newY, float newZ, float newW) { x = newX; y = newY; z = newZ; w = newW; }

        public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        public Quaternion normalized => Normalize(this);
        public void Normalize() => this = Normalize(this);
        public static Quaternion Normalize(Quaternion q)
        {
            float m = MathF.Sqrt(Dot(q, q)); return m < Mathf.Epsilon ? identity : new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
        }
        public static Quaternion Inverse(Quaternion rotation)
        {
            float sqr = Dot(rotation, rotation); if (sqr < Mathf.Epsilon) return rotation;
            float k = 1f / sqr; return new Quaternion(-rotation.x * k, -rotation.y * k, -rotation.z * k, rotation.w * k);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
            a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 operator *(Quaternion q, Vector3 p)
        {
            // p + 2 * cross(q.xyz, cross(q.xyz, p) + q.w * p)
            float tx = 2f * (q.y * p.z - q.z * p.y), ty = 2f * (q.z * p.x - q.x * p.z), tz = 2f * (q.x * p.y - q.y * p.x);
            return new Vector3(p.x + q.w * tx + (q.y * tz - q.z * ty), p.y + q.w * ty + (q.z * tx - q.x * tz), p.z + q.w * tz + (q.x * ty - q.y * tx));
        }

        public static bool operator ==(Quaternion lhs, Quaternion rhs) => Dot(lhs, rhs) > 1f - kEpsilon;
        public static bool operator !=(Quaternion lhs, Quaternion rhs) => !(lhs == rhs);

        public static Quaternion AngleAxis(float angle, Vector3 axis)
        {
            float m = axis.magnitude; if (m < Vector3.kEpsilon) return identity;
            float half = angle * Mathf.Deg2Rad * 0.5f, s = MathF.Sin(half) / m;
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, MathF.Cos(half));
        }
        public void ToAngleAxis(out float angle, out Vector3 axis)
        {
            Quaternion q = normalized; if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            float s = MathF.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z);
            angle = 2f * MathF.Atan2(s, q.w) * Mathf.Rad2Deg;
            axis = s > 1e-6f ? new Vector3(q.x / s, q.y / s, q.z / s) : Vector3.right;
        }

        public static Quaternion Euler(Vector3 euler) => Euler(euler.x, euler.y, euler.z);
        public static Quaternion Euler(float x, float y, float z)
        {
            const float Half = Mathf.Deg2Rad * 0.5f;
            float sx = MathF.Sin(x * Half), cx = MathF.Cos(x * Half), sy = MathF.Sin(y * Half), cy = MathF.Cos(y * Half), sz = MathF.Sin(z * Half), cz = MathF.Cos(z * Half);
            return new Quaternion(cy * sx * cz + sy * cx * sz, sy * cx * cz - cy * sx * sz, cy * cx * sz - sy * sx * cz, cy * cx * cz + sy * sx * sz);
        }
        /// <summary>Degrees in 0..360 for the z, x, y order; pitch folds at the poles and roll is then reported as zero.</summary>
        public Vector3 eulerAngles
        {
            get
            {
                Quaternion q = normalized;
                float sinX = 2f * (q.x * q.w - q.y * q.z);
                Vector3 e;
                if (MathF.Abs(sinX) > 0.999999f)
                    e = new Vector3(MathF.CopySign(Mathf.PI * 0.5f, sinX), MathF.Atan2(-2f * (q.x * q.z - q.y * q.w), 1f - 2f * (q.y * q.y + q.z * q.z)), 0f);
                else
                    e = new Vector3(MathF.Asin(sinX), MathF.Atan2(2f * (q.x * q.z + q.y * q.w), 1f - 2f * (q.x * q.x + q.y * q.y)), MathF.Atan2(2f * (q.x * q.y + q.z * q.w), 1f - 2f * (q.x * q.x + q.z * q.z)));
                e *= Mathf.Rad2Deg; e.x = Wrap(e.x); e.y = Wrap(e.y); e.z = Wrap(e.z); return e;
            }
            set => this = Euler(value);
        }
        // Rounding noise just below zero stays there instead of jumping to 359.99.
        static float Wrap(float degrees) => degrees < -0.005f ? degrees + 360f : degrees > 359.995f ? degrees - 360f : degrees;

        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);
        public static Quaternion LookRotation(Vector3 forward, Vector3 upwards)
        {
            float length = forward.magnitude;
            if (length < Vector3.kEpsilon) { Debug.Log("Look rotation viewing vector is zero"); return identity; }
            Vector3 fz = forward / length, fx = Vector3.Cross(upwards, fz); float side = fx.magnitude;
            if (side < 1e-6f * Mathf.Max(1f, upwards.magnitude)) return FromToRotation(Vector3.forward, fz);
            fx /= side; return FromAxes(fx, Vector3.Cross(fz, fx), fz);
        }
        public void SetLookRotation(Vector3 view) => this = LookRotation(view);
        public void SetLookRotation(Vector3 view, Vector3 up) => this = LookRotation(view, up);

        /// <summary>Quaternion of the rotation matrix whose columns are the given orthonormal axes.</summary>
        internal static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z)
        {
            float m00 = x.x, m10 = x.y, m20 = x.z, m01 = y.x, m11 = y.y, m21 = y.z, m02 = z.x, m12 = z.y, m22 = z.z, trace = m00 + m11 + m22; Quaternion q;
            if (trace > 0f) { float s = MathF.Sqrt(trace + 1f) * 2f; q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s); }
            else if (m00 > m11 && m00 > m22) { float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f; q = new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s); }
            else if (m11 > m22) { float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f; q = new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s); }
            else { float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f; q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s); }
            return Normalize(q);
        }

        public static Quaternion FromToRotation(Vector3 fromDirection, Vector3 toDirection)
        {
            Vector3 a = fromDirection.normalized, b = toDirection.normalized; float d = Vector3.Dot(a, b);
            if (a.sqrMagnitude < 0.5f || b.sqrMagnitude < 0.5f) return identity;
            if (d > 1f - 1e-7f) return identity;
            if (d < -1f + 1e-6f)
            {
                Vector3 axis = Vector3.Cross(Vector3.right, a); if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(Vector3.up, a);
                axis.Normalize(); return new Quaternion(axis.x, axis.y, axis.z, 0f);
            }
            Vector3 c = Vector3.Cross(a, b); return Normalize(new Quaternion(c.x, c.y, c.z, 1f + d));
        }
        public void SetFromToRotation(Vector3 fromDirection, Vector3 toDirection) => this = FromToRotation(fromDirection, toDirection);

        public static Quaternion Lerp(Quaternion a, Quaternion b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
        /// <summary>Component blend along the shorter arc, renormalised.</summary>
        public static Quaternion LerpUnclamped(Quaternion a, Quaternion b, float t)
        {
            float s = Dot(a, b) >= 0f ? t : -t, k = 1f - t;
            return Normalize(new Quaternion(a.x * k + b.x * s, a.y * k + b.y * s, a.z * k + b.z * s, a.w * k + b.w * s));
        }
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t)
        {
            float d = Dot(a, b); if (d < 0f) { d = -d; b = new Quaternion(-b.x, -b.y, -b.z, -b.w); }
            if (d > 0.9995f) return LerpUnclamped(a, b, t);
            float angle = MathF.Acos(d), inv = 1f / MathF.Sin(angle), ka = MathF.Sin((1f - t) * angle) * inv, kb = MathF.Sin(t * angle) * inv;
            return new Quaternion(a.x * ka + b.x * kb, a.y * ka + b.y * kb, a.z * ka + b.z * kb, a.w * ka + b.w * kb);
        }
        public static float Angle(Quaternion a, Quaternion b)
        {
            float d = Mathf.Min(MathF.Abs(Dot(a, b)), 1f); return d > 1f - kEpsilon ? 0f : MathF.Acos(d) * 2f * Mathf.Rad2Deg;
        }
        public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegreesDelta)
        {
            float angle = Angle(from, to); return angle == 0f ? to : SlerpUnclamped(from, to, Mathf.Min(1f, maxDegreesDelta / angle));
        }

        /// <summary>D * Rot(q) * D for a mirror D = diag(sign): the same turn seen through mirrored axes.</summary>
        internal static Quaternion Mirror(Quaternion q, Vector3 scale)
        {
            float sx = scale.x < 0f ? -1f : 1f, sy = scale.y < 0f ? -1f : 1f, sz = scale.z < 0f ? -1f : 1f;
            return new Quaternion(q.x * sy * sz, q.y * sx * sz, q.z * sx * sy, q.w);
        }

        public override int GetHashCode() => HashCode.Combine(x, y, z, w);
        public override bool Equals(object other) => other is Quaternion q && Equals(q);
        public bool Equals(Quaternion other) => x == other.x && y == other.y && z == other.z && w == other.w;
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider formatProvider)
        {
            if (string.IsNullOrEmpty(format)) format = "F5"; formatProvider ??= CultureInfo.InvariantCulture;
            return "(" + x.ToString(format, formatProvider) + ", " + y.ToString(format, formatProvider) + ", " + z.ToString(format, formatProvider) + ", " + w.ToString(format, formatProvider) + ")";
        }
    }
}
