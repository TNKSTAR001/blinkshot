// Prairie Static - simulation contract.
// Engine-free math. Conventions match Unity so views can copy values straight across:
//   left-handed, +X east, +Y up, +Z north, metres, seconds, kilograms, radians unless a name says Deg.
//   Compass heading: 0 = north (+Z), 90 = east (+X). A positive yaw about +Y turns north toward east.
using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    [Serializable]
    public struct Vec2 : IEquatable<Vec2>
    {
        public float X, Y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public Vec2(float x, float y) { X = x; Y = y; }
        public static readonly Vec2 Zero = new Vec2(0f, 0f);
        public static readonly Vec2 One = new Vec2(1f, 1f);
        public float SqrLength { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => X * X + Y * Y; }
        public float Length { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => MathF.Sqrt(X * X + Y * Y); }
        public Vec2 Normalized { get { float l = Length; return l > 1e-8f ? new Vec2(X / l, Y / l) : Zero; } }
        /// <summary>Perpendicular, rotated 90 degrees counter-clockwise seen from above when used as (east, north).</summary>
        public Vec2 Perp => new Vec2(-Y, X);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Y * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec2 operator *(float s, Vec2 a) => new Vec2(a.X * s, a.Y * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec2 operator /(Vec2 a, float s) => new Vec2(a.X / s, a.Y / s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
        public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static Vec2 Lerp(Vec2 a, Vec2 b, float t) => new Vec2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        public bool Equals(Vec2 o) => X == o.X && Y == o.Y;
        public override bool Equals(object o) => o is Vec2 v && Equals(v);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => FormattableString.Invariant($"({X:0.###}, {Y:0.###})");
    }

    [Serializable]
    public struct Vec3 : IEquatable<Vec3>
    {
        public float X, Y, Z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static readonly Vec3 Zero = new Vec3(0f, 0f, 0f);
        public static readonly Vec3 One = new Vec3(1f, 1f, 1f);
        public static readonly Vec3 Up = new Vec3(0f, 1f, 0f);
        public static readonly Vec3 Right = new Vec3(1f, 0f, 0f);
        public static readonly Vec3 Forward = new Vec3(0f, 0f, 1f);
        public float SqrLength { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => X * X + Y * Y + Z * Z; }
        public float Length { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => MathF.Sqrt(X * X + Y * Y + Z * Z); }
        public Vec3 Normalized { get { float l = Length; return l > 1e-8f ? new Vec3(X / l, Y / l, Z / l) : Zero; } }
        /// <summary>Horizontal part as (east, north).</summary>
        public Vec2 XZ { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new Vec2(X, Z); }
        public Vec3 Flat { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new Vec3(X, 0f, Z); }
        public static Vec3 FromXZ(Vec2 h, float y) => new Vec3(h.X, y, h.Y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.X * s, a.Y * s, a.Z * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 operator *(float s, Vec3 a) => new Vec3(a.X * s, a.Y * s, a.Z * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 operator /(Vec3 a, float s) => new Vec3(a.X / s, a.Y / s, a.Z / s);
        /// <summary>Component-wise product.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 Scale(Vec3 a, Vec3 b) => new Vec3(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public static float Distance(Vec3 a, Vec3 b) => (a - b).Length;
        public static Vec3 Lerp(Vec3 a, Vec3 b, float t) => new Vec3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        public static Vec3 Min(Vec3 a, Vec3 b) => new Vec3(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Min(a.Z, b.Z));
        public static Vec3 Max(Vec3 a, Vec3 b) => new Vec3(MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y), MathF.Max(a.Z, b.Z));
        public float this[int i] { get => i == 0 ? X : i == 1 ? Y : Z; set { if (i == 0) X = value; else if (i == 1) Y = value; else Z = value; } }
        public bool IsFinite => !(float.IsNaN(X) || float.IsInfinity(X) || float.IsNaN(Y) || float.IsInfinity(Y) || float.IsNaN(Z) || float.IsInfinity(Z));
        public bool Equals(Vec3 o) => X == o.X && Y == o.Y && Z == o.Z;
        public override bool Equals(object o) => o is Vec3 v && Equals(v);
        public override int GetHashCode() => (X.GetHashCode() * 397 ^ Y.GetHashCode()) * 397 ^ Z.GetHashCode();
        public override string ToString() => FormattableString.Invariant($"({X:0.###}, {Y:0.###}, {Z:0.###})");
    }

    [Serializable]
    public struct Quat : IEquatable<Quat>
    {
        public float X, Y, Z, W;
        public Quat(float x, float y, float z, float w) { X = x; Y = y; Z = z; W = w; }
        public static readonly Quat Identity = new Quat(0f, 0f, 0f, 1f);
        public Vec3 Forward => Rotate(Vec3.Forward);
        public Vec3 Right => Rotate(Vec3.Right);
        public Vec3 Up => Rotate(Vec3.Up);
        public Quat Conjugate => new Quat(-X, -Y, -Z, W);
        public Quat Normalized
        {
            get
            {
                float l = MathF.Sqrt(X * X + Y * Y + Z * Z + W * W);
                return l > 1e-12f ? new Quat(X / l, Y / l, Z / l, W / l) : Identity;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vec3 Rotate(Vec3 v)
        {
            float tx = 2f * (Y * v.Z - Z * v.Y), ty = 2f * (Z * v.X - X * v.Z), tz = 2f * (X * v.Y - Y * v.X);
            return new Vec3(v.X + W * tx + (Y * tz - Z * ty), v.Y + W * ty + (Z * tx - X * tz), v.Z + W * tz + (X * ty - Y * tx));
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public Vec3 InverseRotate(Vec3 v) => Conjugate.Rotate(v);
        /// <summary>a * b applies b first, then a (same order as Unity).</summary>
        public static Quat operator *(Quat a, Quat b) => new Quat(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y + a.Y * b.W + a.Z * b.X - a.X * b.Z,
            a.W * b.Z + a.Z * b.W + a.X * b.Y - a.Y * b.X,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
        public static Vec3 operator *(Quat q, Vec3 v) => q.Rotate(v);
        public static Quat AxisAngle(Vec3 axis, float radians)
        {
            Vec3 a = axis.Normalized; float h = radians * 0.5f, s = MathF.Sin(h);
            return new Quat(a.X * s, a.Y * s, a.Z * s, MathF.Cos(h));
        }
        /// <summary>Compass heading in radians (0 north, +90 deg east) as a rotation about +Y.</summary>
        public static Quat Yaw(float radians) => new Quat(0f, MathF.Sin(radians * 0.5f), 0f, MathF.Cos(radians * 0.5f));
        /// <summary>Unity order: roll (Z), then pitch (X), then yaw (Y). Positive pitch looks down.</summary>
        public static Quat YawPitchRoll(float yaw, float pitch, float roll) =>
            Yaw(yaw) * AxisAngle(Vec3.Right, pitch) * AxisAngle(Vec3.Forward, roll);
        public static Quat LookRotation(Vec3 forward, Vec3 up)
        {
            Vec3 f = forward.Normalized; if (f.SqrLength < 0.5f) return Identity;
            Vec3 r = Vec3.Cross(up, f); if (r.SqrLength < 1e-10f) r = Vec3.Cross(MathF.Abs(f.Y) > 0.9f ? Vec3.Forward : Vec3.Up, f);
            r = r.Normalized; Vec3 u = Vec3.Cross(f, r);
            return new Mat3(r, u, f).ToQuat();
        }
        public static Quat FromTo(Vec3 from, Vec3 to)
        {
            Vec3 a = from.Normalized, b = to.Normalized; float d = Vec3.Dot(a, b);
            if (d > 0.999999f) return Identity;
            if (d < -0.999999f) { Vec3 ax = Vec3.Cross(Vec3.Right, a); if (ax.SqrLength < 1e-6f) ax = Vec3.Cross(Vec3.Up, a); return AxisAngle(ax, MathF.PI); }
            Vec3 c = Vec3.Cross(a, b); return new Quat(c.X, c.Y, c.Z, 1f + d).Normalized;
        }
        public static Quat Nlerp(Quat a, Quat b, float t)
        {
            float d = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W, s = d < 0f ? -1f : 1f;
            return new Quat(a.X + (b.X * s - a.X) * t, a.Y + (b.Y * s - a.Y) * t, a.Z + (b.Z * s - a.Z) * t, a.W + (b.W * s - a.W) * t).Normalized;
        }
        /// <summary>Integrates a world-space angular velocity (rad/s) over dt.</summary>
        public Quat Integrate(Vec3 omega, float dt)
        {
            float h = 0.5f * dt;
            var dq = new Quat(omega.X * h, omega.Y * h, omega.Z * h, 0f) * this;
            return new Quat(X + dq.X, Y + dq.Y, Z + dq.Z, W + dq.W).Normalized;
        }
        /// <summary>Compass heading of the rotated forward axis, radians in (-pi, pi].</summary>
        public float Heading { get { Vec3 f = Forward; return MathF.Atan2(f.X, f.Z); } }
        public bool Equals(Quat o) => X == o.X && Y == o.Y && Z == o.Z && W == o.W;
        public override bool Equals(object o) => o is Quat q && Equals(q);
        public override int GetHashCode() => ((X.GetHashCode() * 397 ^ Y.GetHashCode()) * 397 ^ Z.GetHashCode()) * 397 ^ W.GetHashCode();
        public override string ToString() => FormattableString.Invariant($"({X:0.####}, {Y:0.####}, {Z:0.####}, {W:0.####})");
    }

    /// <summary>3x3 matrix stored as columns (the rotated X, Y and Z axes for a rotation).</summary>
    [Serializable]
    public struct Mat3
    {
        public Vec3 Cx, Cy, Cz;
        public Mat3(Vec3 cx, Vec3 cy, Vec3 cz) { Cx = cx; Cy = cy; Cz = cz; }
        public static readonly Mat3 Identity = new Mat3(Vec3.Right, Vec3.Up, Vec3.Forward);
        public static Mat3 Diagonal(Vec3 d) => new Mat3(new Vec3(d.X, 0, 0), new Vec3(0, d.Y, 0), new Vec3(0, 0, d.Z));
        public static Mat3 FromQuat(Quat q) => new Mat3(q.Rotate(Vec3.Right), q.Rotate(Vec3.Up), q.Rotate(Vec3.Forward));
        public static Vec3 operator *(Mat3 m, Vec3 v) => m.Cx * v.X + m.Cy * v.Y + m.Cz * v.Z;
        public static Mat3 operator *(Mat3 a, Mat3 b) => new Mat3(a * b.Cx, a * b.Cy, a * b.Cz);
        public Mat3 Transposed => new Mat3(new Vec3(Cx.X, Cy.X, Cz.X), new Vec3(Cx.Y, Cy.Y, Cz.Y), new Vec3(Cx.Z, Cy.Z, Cz.Z));
        public float Determinant => Vec3.Dot(Cx, Vec3.Cross(Cy, Cz));
        public Mat3 Inverse
        {
            get
            {
                Vec3 r0 = Vec3.Cross(Cy, Cz), r1 = Vec3.Cross(Cz, Cx), r2 = Vec3.Cross(Cx, Cy);
                float d = Vec3.Dot(Cx, r0); float inv = MathF.Abs(d) > 1e-20f ? 1f / d : 0f;
                return new Mat3(new Vec3(r0.X, r1.X, r2.X) * inv, new Vec3(r0.Y, r1.Y, r2.Y) * inv, new Vec3(r0.Z, r1.Z, r2.Z) * inv);
            }
        }
        public Quat ToQuat()
        {
            float m00 = Cx.X, m11 = Cy.Y, m22 = Cz.Z, t = m00 + m11 + m22;
            if (t > 0f) { float s = MathF.Sqrt(t + 1f) * 2f; return new Quat((Cy.Z - Cz.Y) / s, (Cz.X - Cx.Z) / s, (Cx.Y - Cy.X) / s, 0.25f * s).Normalized; }
            if (m00 > m11 && m00 > m22) { float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f; return new Quat(0.25f * s, (Cy.X + Cx.Y) / s, (Cz.X + Cx.Z) / s, (Cy.Z - Cz.Y) / s).Normalized; }
            if (m11 > m22) { float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f; return new Quat((Cy.X + Cx.Y) / s, 0.25f * s, (Cz.Y + Cy.Z) / s, (Cz.X - Cx.Z) / s).Normalized; }
            { float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f; return new Quat((Cz.X + Cx.Z) / s, (Cz.Y + Cy.Z) / s, 0.25f * s, (Cx.Y - Cy.X) / s).Normalized; }
        }
    }

    [Serializable]
    public struct Pose3
    {
        public Vec3 Position; public Quat Rotation;
        public Pose3(Vec3 p, Quat r) { Position = p; Rotation = r; }
        public static readonly Pose3 Identity = new Pose3(Vec3.Zero, Quat.Identity);
        public Vec3 TransformPoint(Vec3 local) => Position + Rotation.Rotate(local);
        public Vec3 TransformDirection(Vec3 local) => Rotation.Rotate(local);
        public Vec3 InverseTransformPoint(Vec3 world) => Rotation.InverseRotate(world - Position);
        public Vec3 InverseTransformDirection(Vec3 world) => Rotation.InverseRotate(world);
        public Pose3 Transform(Pose3 local) => new Pose3(TransformPoint(local.Position), Rotation * local.Rotation);
        public static Pose3 Lerp(Pose3 a, Pose3 b, float t) => new Pose3(Vec3.Lerp(a.Position, b.Position, t), Quat.Nlerp(a.Rotation, b.Rotation, t));
    }

    /// <summary>State of a moving body. Position is the body origin documented by its owner; velocities are world space at that origin.</summary>
    [Serializable]
    public struct MotionState
    {
        public Vec3 Position; public Quat Rotation; public Vec3 Velocity; public Vec3 AngularVelocity;
        public Pose3 Pose => new Pose3(Position, Rotation);
        public Vec3 PointVelocity(Vec3 worldPoint) => Velocity + Vec3.Cross(AngularVelocity, worldPoint - Position);
        public static MotionState At(Vec3 p, Quat r) => new MotionState { Position = p, Rotation = r };
    }

    /// <summary>Axis-aligned horizontal rectangle in (east, north).</summary>
    [Serializable]
    public struct Rect2
    {
        public float MinX, MinZ, MaxX, MaxZ;
        public Rect2(float minX, float minZ, float maxX, float maxZ) { MinX = minX; MinZ = minZ; MaxX = maxX; MaxZ = maxZ; }
        public float Width => MaxX - MinX;
        public float Depth => MaxZ - MinZ;
        public Vec2 Center => new Vec2((MinX + MaxX) * 0.5f, (MinZ + MaxZ) * 0.5f);
        public bool Contains(float x, float z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
        public Rect2 Expanded(float m) => new Rect2(MinX - m, MinZ - m, MaxX + m, MaxZ + m);
    }

    [Serializable]
    public struct Aabb
    {
        public Vec3 Min, Max;
        public Aabb(Vec3 min, Vec3 max) { Min = min; Max = max; }
        public static Aabb Empty => new Aabb(new Vec3(float.MaxValue, float.MaxValue, float.MaxValue), new Vec3(float.MinValue, float.MinValue, float.MinValue));
        public Vec3 Center => (Min + Max) * 0.5f;
        public Vec3 HalfExtents => (Max - Min) * 0.5f;
        public void Encapsulate(Vec3 p) { Min = Vec3.Min(Min, p); Max = Vec3.Max(Max, p); }
        public bool Overlaps(Aabb o) => Min.X <= o.Max.X && Max.X >= o.Min.X && Min.Y <= o.Max.Y && Max.Y >= o.Min.Y && Min.Z <= o.Max.Z && Max.Z >= o.Min.Z;
        public bool Contains(Vec3 p) => p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;
    }
}
