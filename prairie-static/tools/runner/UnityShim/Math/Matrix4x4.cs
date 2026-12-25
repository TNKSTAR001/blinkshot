using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace UnityEngine
{
    [StructLayout(LayoutKind.Sequential)]
    public struct FrustumPlanes { public float left, right, bottom, top, zNear, zFar; }

    /// <summary>
    /// Column-major storage, column vectors: m[row, column], translation in m03 m13 m23. Memory order is what a column_major HLSL
    /// constant buffer expects, so matrices are uploaded without a transpose.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public partial struct Matrix4x4 : IEquatable<Matrix4x4>, IFormattable
    {
        public float m00, m10, m20, m30;
        public float m01, m11, m21, m31;
        public float m02, m12, m22, m32;
        public float m03, m13, m23, m33;

        public Matrix4x4(Vector4 column0, Vector4 column1, Vector4 column2, Vector4 column3)
        {
            m00 = column0.x; m10 = column0.y; m20 = column0.z; m30 = column0.w;
            m01 = column1.x; m11 = column1.y; m21 = column1.z; m31 = column1.w;
            m02 = column2.x; m12 = column2.y; m22 = column2.z; m32 = column2.w;
            m03 = column3.x; m13 = column3.y; m23 = column3.z; m33 = column3.w;
        }

        public float this[int row, int column] { get => this[row + column * 4]; set => this[row + column * 4] = value; }
        public float this[int index]
        {
            get { if ((uint)index > 15u) throw new IndexOutOfRangeException("Invalid matrix index!"); return Unsafe.Add(ref m00, index); }
            set { if ((uint)index > 15u) throw new IndexOutOfRangeException("Invalid matrix index!"); Unsafe.Add(ref m00, index) = value; }
        }

        public static Matrix4x4 zero => default;
        public static Matrix4x4 identity { get { Matrix4x4 m = default; m.m00 = m.m11 = m.m22 = m.m33 = 1f; return m; } }
        public bool isIdentity => this == identity;

        public Vector4 GetColumn(int index)
        {
            switch (index)
            {
                case 0: return new Vector4(m00, m10, m20, m30); case 1: return new Vector4(m01, m11, m21, m31);
                case 2: return new Vector4(m02, m12, m22, m32); case 3: return new Vector4(m03, m13, m23, m33);
                default: throw new IndexOutOfRangeException("Invalid column index!");
            }
        }
        public Vector4 GetRow(int index)
        {
            switch (index)
            {
                case 0: return new Vector4(m00, m01, m02, m03); case 1: return new Vector4(m10, m11, m12, m13);
                case 2: return new Vector4(m20, m21, m22, m23); case 3: return new Vector4(m30, m31, m32, m33);
                default: throw new IndexOutOfRangeException("Invalid row index!");
            }
        }
        public void SetColumn(int index, Vector4 column) { this[0, index] = column.x; this[1, index] = column.y; this[2, index] = column.z; this[3, index] = column.w; }
        public void SetRow(int index, Vector4 row) { this[index, 0] = row.x; this[index, 1] = row.y; this[index, 2] = row.z; this[index, 3] = row.w; }
        public Vector3 GetPosition() => new Vector3(m03, m13, m23);

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static Matrix4x4 operator *(Matrix4x4 a, Matrix4x4 b)
        {
            Matrix4x4 r;
            r.m00 = a.m00 * b.m00 + a.m01 * b.m10 + a.m02 * b.m20 + a.m03 * b.m30; r.m01 = a.m00 * b.m01 + a.m01 * b.m11 + a.m02 * b.m21 + a.m03 * b.m31;
            r.m02 = a.m00 * b.m02 + a.m01 * b.m12 + a.m02 * b.m22 + a.m03 * b.m32; r.m03 = a.m00 * b.m03 + a.m01 * b.m13 + a.m02 * b.m23 + a.m03 * b.m33;
            r.m10 = a.m10 * b.m00 + a.m11 * b.m10 + a.m12 * b.m20 + a.m13 * b.m30; r.m11 = a.m10 * b.m01 + a.m11 * b.m11 + a.m12 * b.m21 + a.m13 * b.m31;
            r.m12 = a.m10 * b.m02 + a.m11 * b.m12 + a.m12 * b.m22 + a.m13 * b.m32; r.m13 = a.m10 * b.m03 + a.m11 * b.m13 + a.m12 * b.m23 + a.m13 * b.m33;
            r.m20 = a.m20 * b.m00 + a.m21 * b.m10 + a.m22 * b.m20 + a.m23 * b.m30; r.m21 = a.m20 * b.m01 + a.m21 * b.m11 + a.m22 * b.m21 + a.m23 * b.m31;
            r.m22 = a.m20 * b.m02 + a.m21 * b.m12 + a.m22 * b.m22 + a.m23 * b.m32; r.m23 = a.m20 * b.m03 + a.m21 * b.m13 + a.m22 * b.m23 + a.m23 * b.m33;
            r.m30 = a.m30 * b.m00 + a.m31 * b.m10 + a.m32 * b.m20 + a.m33 * b.m30; r.m31 = a.m30 * b.m01 + a.m31 * b.m11 + a.m32 * b.m21 + a.m33 * b.m31;
            r.m32 = a.m30 * b.m02 + a.m31 * b.m12 + a.m32 * b.m22 + a.m33 * b.m32; r.m33 = a.m30 * b.m03 + a.m31 * b.m13 + a.m32 * b.m23 + a.m33 * b.m33;
            return r;
        }
        /// <summary>Product of two affine matrices (last row 0 0 0 1), about a third cheaper than the full product.</summary>
        internal static void MultiplyAffine(in Matrix4x4 a, in Matrix4x4 b, out Matrix4x4 r)
        {
            float b00 = b.m00, b10 = b.m10, b20 = b.m20, b01 = b.m01, b11 = b.m11, b21 = b.m21, b02 = b.m02, b12 = b.m12, b22 = b.m22, b03 = b.m03, b13 = b.m13, b23 = b.m23;
            float a00 = a.m00, a01 = a.m01, a02 = a.m02, a03 = a.m03, a10 = a.m10, a11 = a.m11, a12 = a.m12, a13 = a.m13, a20 = a.m20, a21 = a.m21, a22 = a.m22, a23 = a.m23;
            r.m00 = a00 * b00 + a01 * b10 + a02 * b20; r.m10 = a10 * b00 + a11 * b10 + a12 * b20; r.m20 = a20 * b00 + a21 * b10 + a22 * b20; r.m30 = 0f;
            r.m01 = a00 * b01 + a01 * b11 + a02 * b21; r.m11 = a10 * b01 + a11 * b11 + a12 * b21; r.m21 = a20 * b01 + a21 * b11 + a22 * b21; r.m31 = 0f;
            r.m02 = a00 * b02 + a01 * b12 + a02 * b22; r.m12 = a10 * b02 + a11 * b12 + a12 * b22; r.m22 = a20 * b02 + a21 * b12 + a22 * b22; r.m32 = 0f;
            r.m03 = a00 * b03 + a01 * b13 + a02 * b23 + a03; r.m13 = a10 * b03 + a11 * b13 + a12 * b23 + a13; r.m23 = a20 * b03 + a21 * b13 + a22 * b23 + a23; r.m33 = 1f;
        }

        public static Vector4 operator *(Matrix4x4 m, Vector4 v) => new Vector4(
            m.m00 * v.x + m.m01 * v.y + m.m02 * v.z + m.m03 * v.w, m.m10 * v.x + m.m11 * v.y + m.m12 * v.z + m.m13 * v.w,
            m.m20 * v.x + m.m21 * v.y + m.m22 * v.z + m.m23 * v.w, m.m30 * v.x + m.m31 * v.y + m.m32 * v.z + m.m33 * v.w);

        /// <summary>Transforms a position and divides by w: use for projections.</summary>
        public Vector3 MultiplyPoint(Vector3 point)
        {
            float w = 1f / (m30 * point.x + m31 * point.y + m32 * point.z + m33);
            Vector3 r = MultiplyPoint3x4(point); r.x *= w; r.y *= w; r.z *= w; return r;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 MultiplyPoint3x4(Vector3 p) => new Vector3(m00 * p.x + m01 * p.y + m02 * p.z + m03, m10 * p.x + m11 * p.y + m12 * p.z + m13, m20 * p.x + m21 * p.y + m22 * p.z + m23);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 MultiplyVector(Vector3 v) => new Vector3(m00 * v.x + m01 * v.y + m02 * v.z, m10 * v.x + m11 * v.y + m12 * v.z, m20 * v.x + m21 * v.y + m22 * v.z);
        /// <summary>A plane transforms by the inverse transpose.</summary>
        public Plane TransformPlane(Plane plane)
        {
            Matrix4x4 i = inverse; Vector3 n = plane.normal; float d = plane.distance;
            return new Plane(new Vector3(i.m00 * n.x + i.m10 * n.y + i.m20 * n.z + i.m30 * d, i.m01 * n.x + i.m11 * n.y + i.m21 * n.z + i.m31 * d, i.m02 * n.x + i.m12 * n.y + i.m22 * n.z + i.m32 * d),
                i.m03 * n.x + i.m13 * n.y + i.m23 * n.z + i.m33 * d);
        }

        public static Matrix4x4 Scale(Vector3 vector) { Matrix4x4 m = default; m.m00 = vector.x; m.m11 = vector.y; m.m22 = vector.z; m.m33 = 1f; return m; }
        public static Matrix4x4 Translate(Vector3 vector) { Matrix4x4 m = identity; m.m03 = vector.x; m.m13 = vector.y; m.m23 = vector.z; return m; }
        public static Matrix4x4 Rotate(Quaternion q) => TRS(Vector3.zero, q, Vector3.one);
        public static Matrix4x4 TRS(Vector3 pos, Quaternion q, Vector3 s) { ComposeTRS(pos, q, s, out var m); return m; }
        public void SetTRS(Vector3 pos, Quaternion q, Vector3 s) => ComposeTRS(pos, q, s, out this);
        internal static void ComposeTRS(in Vector3 pos, in Quaternion q, in Vector3 s, out Matrix4x4 m)
        {
            float x2 = q.x + q.x, y2 = q.y + q.y, z2 = q.z + q.z, xx = q.x * x2, yy = q.y * y2, zz = q.z * z2, xy = q.x * y2, xz = q.x * z2, yz = q.y * z2, wx = q.w * x2, wy = q.w * y2, wz = q.w * z2;
            m.m00 = (1f - (yy + zz)) * s.x; m.m10 = (xy + wz) * s.x; m.m20 = (xz - wy) * s.x; m.m30 = 0f;
            m.m01 = (xy - wz) * s.y; m.m11 = (1f - (xx + zz)) * s.y; m.m21 = (yz + wx) * s.y; m.m31 = 0f;
            m.m02 = (xz + wy) * s.z; m.m12 = (yz - wx) * s.z; m.m22 = (1f - (xx + yy)) * s.z; m.m32 = 0f;
            m.m03 = pos.x; m.m13 = pos.y; m.m23 = pos.z; m.m33 = 1f;
        }

        public Matrix4x4 transpose => Transpose(this);
        public static Matrix4x4 Transpose(Matrix4x4 m) => new Matrix4x4(m.GetRow(0), m.GetRow(1), m.GetRow(2), m.GetRow(3));
        public float determinant => Determinant(this);
        public static float Determinant(Matrix4x4 m)
        {
            double a = m.m00, b = m.m01, c = m.m02, d = m.m03, e = m.m10, f = m.m11, g = m.m12, h = m.m13, i = m.m20, j = m.m21, k = m.m22, l = m.m23, n = m.m30, o = m.m31, p = m.m32, q = m.m33;
            double kq = k * q - l * p, jq = j * q - l * o, jp = j * p - k * o, iq = i * q - l * n, ip = i * p - k * n, io = i * o - j * n;
            return (float)(a * (f * kq - g * jq + h * jp) - b * (e * kq - g * iq + h * ip) + c * (e * jq - f * iq + h * io) - d * (e * jp - f * ip + g * io));
        }
        public Matrix4x4 inverse => Inverse(this);
        /// <summary>General inverse, computed in double precision because view matrices carry kilometre translations. Singular input gives zero.</summary>
        public static Matrix4x4 Inverse(Matrix4x4 m)
        {
            double a = m.m00, b = m.m01, c = m.m02, d = m.m03, e = m.m10, f = m.m11, g = m.m12, h = m.m13, i = m.m20, j = m.m21, k = m.m22, l = m.m23, n = m.m30, o = m.m31, p = m.m32, q = m.m33;
            double kq = k * q - l * p, jq = j * q - l * o, jp = j * p - k * o, iq = i * q - l * n, ip = i * p - k * n, io = i * o - j * n;
            double c0 = f * kq - g * jq + h * jp, c1 = -(e * kq - g * iq + h * ip), c2 = e * jq - f * iq + h * io, c3 = -(e * jp - f * ip + g * io);
            double det = a * c0 + b * c1 + c * c2 + d * c3; if (det == 0.0 || double.IsNaN(det)) return default;
            double inv = 1.0 / det; Matrix4x4 r;
            r.m00 = (float)(c0 * inv); r.m10 = (float)(c1 * inv); r.m20 = (float)(c2 * inv); r.m30 = (float)(c3 * inv);
            r.m01 = (float)(-(b * kq - c * jq + d * jp) * inv); r.m11 = (float)((a * kq - c * iq + d * ip) * inv); r.m21 = (float)(-(a * jq - b * iq + d * io) * inv); r.m31 = (float)((a * jp - b * ip + c * io) * inv);
            double gq = g * q - h * p, fq = f * q - h * o, fp = f * p - g * o, eq = e * q - h * n, ep = e * p - g * n, eo = e * o - f * n;
            r.m02 = (float)((b * gq - c * fq + d * fp) * inv); r.m12 = (float)(-(a * gq - c * eq + d * ep) * inv); r.m22 = (float)((a * fq - b * eq + d * eo) * inv); r.m32 = (float)(-(a * fp - b * ep + c * eo) * inv);
            double gl = g * l - h * k, fl = f * l - h * j, fk = f * k - g * j, el = e * l - h * i, ek = e * k - g * i, ej = e * j - f * i;
            r.m03 = (float)(-(b * gl - c * fl + d * fk) * inv); r.m13 = (float)((a * gl - c * el + d * ek) * inv); r.m23 = (float)(-(a * fl - b * el + d * ej) * inv); r.m33 = (float)((a * fk - b * ek + c * ej) * inv);
            return r;
        }
        public static bool Inverse3DAffine(Matrix4x4 input, ref Matrix4x4 result)
        {
            if (!InverseAffine(input, out var r)) return false;
            result = r; return true;
        }
        internal static bool InverseAffine(in Matrix4x4 m, out Matrix4x4 r)
        {
            double a = m.m00, b = m.m01, c = m.m02, e = m.m10, f = m.m11, g = m.m12, i = m.m20, j = m.m21, k = m.m22;
            double c0 = f * k - g * j, c1 = g * i - e * k, c2 = e * j - f * i, det = a * c0 + b * c1 + c * c2;
            if (det == 0.0 || double.IsNaN(det)) { r = default; return false; }
            double inv = 1.0 / det, tx = m.m03, ty = m.m13, tz = m.m23;
            double r00 = c0 * inv, r01 = (c * j - b * k) * inv, r02 = (b * g - c * f) * inv, r10 = c1 * inv, r11 = (a * k - c * i) * inv, r12 = (c * e - a * g) * inv, r20 = c2 * inv, r21 = (b * i - a * j) * inv, r22 = (a * f - b * e) * inv;
            r.m00 = (float)r00; r.m01 = (float)r01; r.m02 = (float)r02; r.m03 = (float)-(r00 * tx + r01 * ty + r02 * tz);
            r.m10 = (float)r10; r.m11 = (float)r11; r.m12 = (float)r12; r.m13 = (float)-(r10 * tx + r11 * ty + r12 * tz);
            r.m20 = (float)r20; r.m21 = (float)r21; r.m22 = (float)r22; r.m23 = (float)-(r20 * tx + r21 * ty + r22 * tz);
            r.m30 = r.m31 = r.m32 = 0f; r.m33 = 1f; return true;
        }

        /// <summary>Column lengths, with a mirror reported on x.</summary>
        public Vector3 lossyScale
        {
            get
            {
                Vector3 x = new Vector3(m00, m10, m20), y = new Vector3(m01, m11, m21), z = new Vector3(m02, m12, m22);
                float sign = Vector3.Dot(Vector3.Cross(x, y), z) < 0f ? -1f : 1f; return new Vector3(x.magnitude * sign, y.magnitude, z.magnitude);
            }
        }
        public Quaternion rotation
        {
            get
            {
                Vector3 s = lossyScale; if (s.x == 0f || s.y == 0f || s.z == 0f) return Quaternion.identity;
                Vector3 z = new Vector3(m02, m12, m22) / s.z, y = new Vector3(m01, m11, m21) / s.y;
                y = (y - z * Vector3.Dot(y, z)).normalized; return Quaternion.FromAxes(Vector3.Cross(y, z), y, z);
            }
        }
        public bool ValidTRS()
        {
            if (m30 != 0f || m31 != 0f || m32 != 0f || m33 != 1f) return false;
            Vector3 x = new Vector3(m00, m10, m20).normalized, y = new Vector3(m01, m11, m21).normalized, z = new Vector3(m02, m12, m22).normalized;
            return x != default && y != default && z != default && MathF.Abs(Vector3.Dot(x, y)) < 1e-3f && MathF.Abs(Vector3.Dot(x, z)) < 1e-3f && MathF.Abs(Vector3.Dot(y, z)) < 1e-3f;
        }

        /// <summary>Right-handed view space (camera looks down -z), depth -1 at the near plane to +1 at the far plane, on every platform.</summary>
        public static Matrix4x4 Perspective(float fov, float aspect, float zNear, float zFar)
        {
            float cot = 1f / MathF.Tan(fov * 0.5f * Mathf.Deg2Rad); Matrix4x4 m = default;
            m.m00 = cot / aspect; m.m11 = cot; m.m22 = -(zFar + zNear) / (zFar - zNear); m.m23 = -2f * zFar * zNear / (zFar - zNear); m.m32 = -1f; return m;
        }
        public static Matrix4x4 Ortho(float left, float right, float bottom, float top, float zNear, float zFar)
        {
            Matrix4x4 m = identity; m.m00 = 2f / (right - left); m.m11 = 2f / (top - bottom); m.m22 = -2f / (zFar - zNear);
            m.m03 = -(right + left) / (right - left); m.m13 = -(top + bottom) / (top - bottom); m.m23 = -(zFar + zNear) / (zFar - zNear); return m;
        }
        public static Matrix4x4 Frustum(FrustumPlanes fp) => Frustum(fp.left, fp.right, fp.bottom, fp.top, fp.zNear, fp.zFar);
        public static Matrix4x4 Frustum(float left, float right, float bottom, float top, float zNear, float zFar)
        {
            Matrix4x4 m = default; m.m00 = 2f * zNear / (right - left); m.m11 = 2f * zNear / (top - bottom); m.m02 = (right + left) / (right - left); m.m12 = (top + bottom) / (top - bottom);
            m.m22 = -(zFar + zNear) / (zFar - zNear); m.m23 = -2f * zFar * zNear / (zFar - zNear); m.m32 = -1f; return m;
        }
        /// <summary>Object-to-world matrix of something at from whose forward axis points at to. Not a view matrix.</summary>
        public static Matrix4x4 LookAt(Vector3 from, Vector3 to, Vector3 up) => TRS(from, to == from ? Quaternion.identity : Quaternion.LookRotation(to - from, up), Vector3.one);
        public FrustumPlanes decomposeProjection
        {
            get
            {
                FrustumPlanes p;
                if (m33 == 0f)
                {
                    p.zNear = m23 / (m22 - 1f); p.zFar = m23 / (m22 + 1f);
                    p.left = p.zNear * (m02 - 1f) / m00; p.right = p.zNear * (m02 + 1f) / m00; p.bottom = p.zNear * (m12 - 1f) / m11; p.top = p.zNear * (m12 + 1f) / m11;
                }
                else
                {
                    p.zNear = (m23 + 1f) / m22; p.zFar = (m23 - 1f) / m22;
                    p.left = (-1f - m03) / m00; p.right = (1f - m03) / m00; p.bottom = (-1f - m13) / m11; p.top = (1f - m13) / m11;
                }
                return p;
            }
        }

        public static bool operator ==(Matrix4x4 a, Matrix4x4 b) => a.GetColumn(0) == b.GetColumn(0) && a.GetColumn(1) == b.GetColumn(1) && a.GetColumn(2) == b.GetColumn(2) && a.GetColumn(3) == b.GetColumn(3);
        public static bool operator !=(Matrix4x4 a, Matrix4x4 b) => !(a == b);
        public override int GetHashCode() => HashCode.Combine(GetColumn(0), GetColumn(1), GetColumn(2), GetColumn(3));
        public override bool Equals(object other) => other is Matrix4x4 m && Equals(m);
        public bool Equals(Matrix4x4 o) => GetColumn(0).Equals(o.GetColumn(0)) && GetColumn(1).Equals(o.GetColumn(1)) && GetColumn(2).Equals(o.GetColumn(2)) && GetColumn(3).Equals(o.GetColumn(3));
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider formatProvider)
        {
            if (string.IsNullOrEmpty(format)) format = "F5"; formatProvider ??= CultureInfo.InvariantCulture; var s = new System.Text.StringBuilder();
            for (int r = 0; r < 4; r++) { for (int c = 0; c < 4; c++) { if (c > 0) s.Append('\t'); s.Append(this[r, c].ToString(format, formatProvider)); } s.Append('\n'); }
            return s.ToString();
        }
    }
}
