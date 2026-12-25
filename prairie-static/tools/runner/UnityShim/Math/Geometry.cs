using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace UnityEngine
{
    /// <summary>Origin and unit direction.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Ray : IFormattable
    {
        Vector3 m_Origin, m_Direction;
        public Ray(Vector3 origin, Vector3 direction) { m_Origin = origin; m_Direction = direction.normalized; }
        public Vector3 origin { get => m_Origin; set => m_Origin = value; }
        public Vector3 direction { get => m_Direction; set => m_Direction = value.normalized; }
        public Vector3 GetPoint(float distance) => m_Origin + m_Direction * distance;
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider p) => "Origin: " + m_Origin.ToString(format, p) + ", Dir: " + m_Direction.ToString(format, p);
    }

    /// <summary>Points p with dot(normal, p) + distance = 0; the normal side is positive.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Plane : IEquatable<Plane>, IFormattable
    {
        Vector3 m_Normal; float m_Distance;
        public Vector3 normal { get => m_Normal; set => m_Normal = value; }
        public float distance { get => m_Distance; set => m_Distance = value; }
        public Plane(Vector3 inNormal, Vector3 inPoint) { m_Normal = inNormal.normalized; m_Distance = -Vector3.Dot(m_Normal, inPoint); }
        public Plane(Vector3 inNormal, float d) { m_Normal = inNormal.normalized; m_Distance = d; }
        /// <summary>The normal faces the side from which a, b, c appear clockwise.</summary>
        public Plane(Vector3 a, Vector3 b, Vector3 c) { m_Normal = Vector3.Cross(b - a, c - a).normalized; m_Distance = -Vector3.Dot(m_Normal, a); }
        public void SetNormalAndPosition(Vector3 inNormal, Vector3 inPoint) => this = new Plane(inNormal, inPoint);
        public void Set3Points(Vector3 a, Vector3 b, Vector3 c) => this = new Plane(a, b, c);
        public void Flip() { m_Normal = -m_Normal; m_Distance = -m_Distance; }
        public Plane flipped { get { var p = this; p.Flip(); return p; } }
        public void Translate(Vector3 translation) => m_Distance += Vector3.Dot(m_Normal, translation);
        public static Plane Translate(Plane plane, Vector3 translation) { plane.Translate(translation); return plane; }
        public Vector3 ClosestPointOnPlane(Vector3 point) => point - m_Normal * GetDistanceToPoint(point);
        public float GetDistanceToPoint(Vector3 point) => Vector3.Dot(m_Normal, point) + m_Distance;
        public bool GetSide(Vector3 point) => GetDistanceToPoint(point) > 0f;
        public bool SameSide(Vector3 inPt0, Vector3 inPt1) { float a = GetDistanceToPoint(inPt0), b = GetDistanceToPoint(inPt1); return (a > 0f && b > 0f) || (a <= 0f && b <= 0f); }
        /// <summary>False when the ray is parallel (enter = 0) or points away (enter is then negative).</summary>
        public bool Raycast(Ray ray, out float enter)
        {
            float toward = Vector3.Dot(ray.direction, m_Normal), height = -Vector3.Dot(ray.origin, m_Normal) - m_Distance;
            if (Mathf.Approximately(toward, 0f)) { enter = 0f; return false; }
            enter = height / toward; return enter > 0f;
        }
        public static bool operator ==(Plane a, Plane b) => a.m_Normal == b.m_Normal && Mathf.Approximately(a.m_Distance, b.m_Distance);
        public static bool operator !=(Plane a, Plane b) => !(a == b);
        public bool Equals(Plane o) => m_Normal.Equals(o.m_Normal) && m_Distance == o.m_Distance;
        public override bool Equals(object o) => o is Plane p && Equals(p);
        public override int GetHashCode() => HashCode.Combine(m_Normal, m_Distance);
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider p) => "(normal:" + m_Normal.ToString(format, p) + ", distance:" + m_Distance.ToString(string.IsNullOrEmpty(format) ? "F2" : format, p ?? CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>Axis-aligned box as centre and half size.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Bounds : IEquatable<Bounds>, IFormattable
    {
        Vector3 m_Center, m_Extents;
        public Bounds(Vector3 center, Vector3 size) { m_Center = center; m_Extents = size * 0.5f; }
        public Vector3 center { get => m_Center; set => m_Center = value; }
        public Vector3 size { get => m_Extents * 2f; set => m_Extents = value * 0.5f; }
        public Vector3 extents { get => m_Extents; set => m_Extents = value; }
        public Vector3 min { get => m_Center - m_Extents; set => SetMinMax(value, max); }
        public Vector3 max { get => m_Center + m_Extents; set => SetMinMax(min, value); }
        public void SetMinMax(Vector3 min, Vector3 max) { m_Extents = (max - min) * 0.5f; m_Center = min + m_Extents; }
        public void Encapsulate(Vector3 point) => SetMinMax(Vector3.Min(min, point), Vector3.Max(max, point));
        public void Encapsulate(Bounds bounds) => SetMinMax(Vector3.Min(min, bounds.min), Vector3.Max(max, bounds.max));
        public void Expand(float amount) => m_Extents += new Vector3(amount, amount, amount) * 0.5f;
        public void Expand(Vector3 amount) => m_Extents += amount * 0.5f;
        public bool Intersects(Bounds b)
        {
            Vector3 d = m_Center - b.m_Center, e = m_Extents + b.m_Extents; return MathF.Abs(d.x) <= e.x && MathF.Abs(d.y) <= e.y && MathF.Abs(d.z) <= e.z;
        }
        public bool Contains(Vector3 p) { Vector3 d = p - m_Center; return MathF.Abs(d.x) <= m_Extents.x && MathF.Abs(d.y) <= m_Extents.y && MathF.Abs(d.z) <= m_Extents.z; }
        public Vector3 ClosestPoint(Vector3 p) => Vector3.Max(min, Vector3.Min(max, p));
        public float SqrDistance(Vector3 p) => (p - ClosestPoint(p)).sqrMagnitude;
        public bool IntersectRay(Ray ray) => IntersectRay(ray, out _);
        /// <summary>Slab test. From inside the box the distance is negative, back to the entry face, as Unity reports it.</summary>
        public bool IntersectRay(Ray ray, out float distance)
        {
            float tMin = float.NegativeInfinity, tMax = float.PositiveInfinity; Vector3 o = m_Center - ray.origin, d = ray.direction; distance = 0f;
            for (int i = 0; i < 3; i++)
            {
                if (MathF.Abs(d[i]) < 1e-12f) { if (MathF.Abs(o[i]) > m_Extents[i]) return false; continue; }
                float inv = 1f / d[i], a = (o[i] - m_Extents[i]) * inv, b = (o[i] + m_Extents[i]) * inv; if (a > b) { float t = a; a = b; b = t; }
                if (a > tMin) tMin = a; if (b < tMax) tMax = b; if (tMin > tMax || tMax < 0f) return false;
            }
            distance = tMin; return true;
        }
        /// <summary>Box around the transformed box.</summary>
        internal static Bounds Transform(in Bounds b, in Matrix4x4 m)
        {
            Vector3 e = b.m_Extents; Bounds r; r.m_Center = m.MultiplyPoint3x4(b.m_Center);
            r.m_Extents = new Vector3(MathF.Abs(m.m00) * e.x + MathF.Abs(m.m01) * e.y + MathF.Abs(m.m02) * e.z, MathF.Abs(m.m10) * e.x + MathF.Abs(m.m11) * e.y + MathF.Abs(m.m12) * e.z, MathF.Abs(m.m20) * e.x + MathF.Abs(m.m21) * e.y + MathF.Abs(m.m22) * e.z);
            return r;
        }
        public static bool operator ==(Bounds a, Bounds b) => a.m_Center == b.m_Center && a.m_Extents == b.m_Extents;
        public static bool operator !=(Bounds a, Bounds b) => !(a == b);
        public bool Equals(Bounds o) => m_Center.Equals(o.m_Center) && m_Extents.Equals(o.m_Extents);
        public override bool Equals(object o) => o is Bounds b && Equals(b);
        public override int GetHashCode() => HashCode.Combine(m_Center, m_Extents);
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider p) => "Center: " + m_Center.ToString(format, p) + ", Extents: " + m_Extents.ToString(format, p);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect : IEquatable<Rect>, IFormattable
    {
        float m_XMin, m_YMin, m_Width, m_Height;
        public Rect(float x, float y, float width, float height) { m_XMin = x; m_YMin = y; m_Width = width; m_Height = height; }
        public Rect(Vector2 position, Vector2 size) : this(position.x, position.y, size.x, size.y) { }
        public Rect(Rect source) => this = source;
        public static Rect zero => default;
        public static Rect MinMaxRect(float xmin, float ymin, float xmax, float ymax) => new Rect(xmin, ymin, xmax - xmin, ymax - ymin);
        public void Set(float x, float y, float width, float height) => this = new Rect(x, y, width, height);
        public float x { get => m_XMin; set => m_XMin = value; }
        public float y { get => m_YMin; set => m_YMin = value; }
        public float width { get => m_Width; set => m_Width = value; }
        public float height { get => m_Height; set => m_Height = value; }
        public Vector2 position { get => new Vector2(m_XMin, m_YMin); set { m_XMin = value.x; m_YMin = value.y; } }
        public Vector2 size { get => new Vector2(m_Width, m_Height); set { m_Width = value.x; m_Height = value.y; } }
        public Vector2 center { get => new Vector2(m_XMin + m_Width / 2f, m_YMin + m_Height / 2f); set { m_XMin = value.x - m_Width / 2f; m_YMin = value.y - m_Height / 2f; } }
        /// <summary>Moving an edge keeps the opposite edge where it is.</summary>
        public float xMin { get => m_XMin; set { float old = xMax; m_XMin = value; m_Width = old - m_XMin; } }
        public float yMin { get => m_YMin; set { float old = yMax; m_YMin = value; m_Height = old - m_YMin; } }
        public float xMax { get => m_Width + m_XMin; set => m_Width = value - m_XMin; }
        public float yMax { get => m_Height + m_YMin; set => m_Height = value - m_YMin; }
        public Vector2 min { get => new Vector2(xMin, yMin); set { xMin = value.x; yMin = value.y; } }
        public Vector2 max { get => new Vector2(xMax, yMax); set { xMax = value.x; yMax = value.y; } }
        /// <summary>Left and bottom edges are inside, right and top edges are not.</summary>
        public bool Contains(Vector2 point) => point.x >= xMin && point.x < xMax && point.y >= yMin && point.y < yMax;
        public bool Contains(Vector3 point) => Contains((Vector2)point);
        public bool Contains(Vector3 point, bool allowInverse)
        {
            if (!allowInverse) return Contains(point);
            bool x = (m_Width < 0f && point.x <= xMin && point.x > xMax) || (m_Width >= 0f && point.x >= xMin && point.x < xMax);
            return x && ((m_Height < 0f && point.y <= yMin && point.y > yMax) || (m_Height >= 0f && point.y >= yMin && point.y < yMax));
        }
        static Rect Ordered(Rect r) => MinMaxRect(Mathf.Min(r.xMin, r.xMax), Mathf.Min(r.yMin, r.yMax), Mathf.Max(r.xMin, r.xMax), Mathf.Max(r.yMin, r.yMax));
        public bool Overlaps(Rect other) => other.xMax > xMin && other.xMin < xMax && other.yMax > yMin && other.yMin < yMax;
        public bool Overlaps(Rect other, bool allowInverse) => allowInverse ? Ordered(this).Overlaps(Ordered(other)) : Overlaps(other);
        public static Vector2 NormalizedToPoint(Rect r, Vector2 n) => new Vector2(Mathf.Lerp(r.x, r.xMax, n.x), Mathf.Lerp(r.y, r.yMax, n.y));
        public static Vector2 PointToNormalized(Rect r, Vector2 p) => new Vector2(Mathf.InverseLerp(r.x, r.xMax, p.x), Mathf.InverseLerp(r.y, r.yMax, p.y));
        public static bool operator ==(Rect a, Rect b) => a.m_XMin == b.m_XMin && a.m_YMin == b.m_YMin && a.m_Width == b.m_Width && a.m_Height == b.m_Height;
        public static bool operator !=(Rect a, Rect b) => !(a == b);
        public bool Equals(Rect o) => m_XMin.Equals(o.m_XMin) && m_YMin.Equals(o.m_YMin) && m_Width.Equals(o.m_Width) && m_Height.Equals(o.m_Height);
        public override bool Equals(object o) => o is Rect r && Equals(r);
        public override int GetHashCode() => HashCode.Combine(m_XMin, m_YMin, m_Width, m_Height);
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider p)
        {
            if (string.IsNullOrEmpty(format)) format = "F2"; p ??= CultureInfo.InvariantCulture;
            return "(x:" + m_XMin.ToString(format, p) + ", y:" + m_YMin.ToString(format, p) + ", width:" + m_Width.ToString(format, p) + ", height:" + m_Height.ToString(format, p) + ")";
        }
    }

    public sealed class GeometryUtility
    {
        /// <summary>Left, right, bottom, top, near, far; normals point into the frustum. Takes a Unity-style projection (depth -1..1).</summary>
        public static void CalculateFrustumPlanes(Matrix4x4 worldToProjectionMatrix, Plane[] planes)
        {
            if (planes == null) throw new ArgumentNullException(nameof(planes)); if (planes.Length != 6) throw new ArgumentException("Planes array must be of length 6.", nameof(planes));
            CalculateFrustumPlanes(worldToProjectionMatrix, planes.AsSpan());
        }
        public static void CalculateFrustumPlanes(Matrix4x4 m, Span<Plane> planes)
        {
            Vector4 x = m.GetRow(0), y = m.GetRow(1), z = m.GetRow(2), w = m.GetRow(3);
            planes[0] = Make(w + x); planes[1] = Make(w - x); planes[2] = Make(w + y); planes[3] = Make(w - y); planes[4] = Make(w + z); planes[5] = Make(w - z);
        }
        static Plane Make(Vector4 v) { Vector3 n = v; float length = n.magnitude; Plane p = default; p.normal = length > 0f ? n / length : n; p.distance = length > 0f ? v.w / length : v.w; return p; }
        public static Plane[] CalculateFrustumPlanes(Matrix4x4 worldToProjectionMatrix) { var p = new Plane[6]; CalculateFrustumPlanes(worldToProjectionMatrix, p); return p; }
        public static Plane[] CalculateFrustumPlanes(Camera camera) => CalculateFrustumPlanes(camera.projectionMatrix * camera.worldToCameraMatrix);
        public static void CalculateFrustumPlanes(Camera camera, Plane[] planes) => CalculateFrustumPlanes(camera.projectionMatrix * camera.worldToCameraMatrix, planes);
        public static bool TestPlanesAABB(Plane[] planes, Bounds bounds) => TestPlanes(planes, bounds);
        internal static bool TestPlanes(ReadOnlySpan<Plane> planes, in Bounds bounds)
        {
            Vector3 c = bounds.center, e = bounds.extents;
            for (int i = 0; i < planes.Length; i++)
            {
                Vector3 n = planes[i].normal;
                if (n.x * c.x + n.y * c.y + n.z * c.z + planes[i].distance + MathF.Abs(n.x) * e.x + MathF.Abs(n.y) * e.y + MathF.Abs(n.z) * e.z < 0f) return false;
            }
            return true;
        }
        public static Bounds CalculateBounds(Vector3[] positions, Matrix4x4 transform)
        {
            if (positions == null) throw new ArgumentNullException(nameof(positions)); if (positions.Length == 0) throw new ArgumentException("Zero-sized array is not allowed.", nameof(positions));
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity; foreach (var p in positions) { Vector3 q = transform.MultiplyPoint3x4(p); lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); }
            var b = default(Bounds); b.SetMinMax(lo, hi); return b;
        }
    }
}
