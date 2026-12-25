using System;
using System.Runtime.InteropServices;

namespace UnityEngine
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Vector2Int : IEquatable<Vector2Int>
    {
        int m_X, m_Y;
        public int x { get => m_X; set => m_X = value; }
        public int y { get => m_Y; set => m_Y = value; }
        public Vector2Int(int x, int y) { m_X = x; m_Y = y; }
        public void Set(int x, int y) { m_X = x; m_Y = y; }
        public int this[int index]
        {
            get { switch (index) { case 0: return m_X; case 1: return m_Y; default: throw new IndexOutOfRangeException($"Invalid Vector2Int index addressed: {index}!"); } }
            set { switch (index) { case 0: m_X = value; break; case 1: m_Y = value; break; default: throw new IndexOutOfRangeException($"Invalid Vector2Int index addressed: {index}!"); } }
        }
        public static Vector2Int zero => default;
        public static Vector2Int one => new Vector2Int(1, 1);
        public static Vector2Int up => new Vector2Int(0, 1);
        public static Vector2Int down => new Vector2Int(0, -1);
        public static Vector2Int left => new Vector2Int(-1, 0);
        public static Vector2Int right => new Vector2Int(1, 0);
        public float magnitude => MathF.Sqrt(m_X * m_X + m_Y * m_Y);
        public int sqrMagnitude => m_X * m_X + m_Y * m_Y;
        public static float Distance(Vector2Int a, Vector2Int b) => (a - b).magnitude;
        public static Vector2Int Min(Vector2Int lhs, Vector2Int rhs) => new Vector2Int(Math.Min(lhs.m_X, rhs.m_X), Math.Min(lhs.m_Y, rhs.m_Y));
        public static Vector2Int Max(Vector2Int lhs, Vector2Int rhs) => new Vector2Int(Math.Max(lhs.m_X, rhs.m_X), Math.Max(lhs.m_Y, rhs.m_Y));
        public static Vector2Int Scale(Vector2Int a, Vector2Int b) => new Vector2Int(a.m_X * b.m_X, a.m_Y * b.m_Y);
        public void Clamp(Vector2Int min, Vector2Int max) { m_X = Math.Clamp(m_X, min.m_X, max.m_X); m_Y = Math.Clamp(m_Y, min.m_Y, max.m_Y); }
        public static Vector2Int FloorToInt(Vector2 v) => new Vector2Int(Mathf.FloorToInt(v.x), Mathf.FloorToInt(v.y));
        public static Vector2Int CeilToInt(Vector2 v) => new Vector2Int(Mathf.CeilToInt(v.x), Mathf.CeilToInt(v.y));
        public static Vector2Int RoundToInt(Vector2 v) => new Vector2Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y));
        public static implicit operator Vector2(Vector2Int v) => new Vector2(v.m_X, v.m_Y);
        public static explicit operator Vector3Int(Vector2Int v) => new Vector3Int(v.m_X, v.m_Y, 0);
        public static Vector2Int operator -(Vector2Int v) => new Vector2Int(-v.m_X, -v.m_Y);
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new Vector2Int(a.m_X + b.m_X, a.m_Y + b.m_Y);
        public static Vector2Int operator -(Vector2Int a, Vector2Int b) => new Vector2Int(a.m_X - b.m_X, a.m_Y - b.m_Y);
        public static Vector2Int operator *(Vector2Int a, Vector2Int b) => new Vector2Int(a.m_X * b.m_X, a.m_Y * b.m_Y);
        public static Vector2Int operator *(int a, Vector2Int b) => new Vector2Int(a * b.m_X, a * b.m_Y);
        public static Vector2Int operator *(Vector2Int a, int b) => new Vector2Int(a.m_X * b, a.m_Y * b);
        public static Vector2Int operator /(Vector2Int a, int b) => new Vector2Int(a.m_X / b, a.m_Y / b);
        public static bool operator ==(Vector2Int lhs, Vector2Int rhs) => lhs.m_X == rhs.m_X && lhs.m_Y == rhs.m_Y;
        public static bool operator !=(Vector2Int lhs, Vector2Int rhs) => !(lhs == rhs);
        public override bool Equals(object other) => other is Vector2Int v && Equals(v);
        public bool Equals(Vector2Int other) => m_X == other.m_X && m_Y == other.m_Y;
        public override int GetHashCode() => HashCode.Combine(m_X, m_Y);
        public override string ToString() => $"({m_X}, {m_Y})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vector3Int : IEquatable<Vector3Int>
    {
        int m_X, m_Y, m_Z;
        public int x { get => m_X; set => m_X = value; }
        public int y { get => m_Y; set => m_Y = value; }
        public int z { get => m_Z; set => m_Z = value; }
        public Vector3Int(int x, int y) { m_X = x; m_Y = y; m_Z = 0; }
        public Vector3Int(int x, int y, int z) { m_X = x; m_Y = y; m_Z = z; }
        public void Set(int x, int y, int z) { m_X = x; m_Y = y; m_Z = z; }
        public int this[int index]
        {
            get { switch (index) { case 0: return m_X; case 1: return m_Y; case 2: return m_Z; default: throw new IndexOutOfRangeException($"Invalid Vector3Int index addressed: {index}!"); } }
            set { switch (index) { case 0: m_X = value; break; case 1: m_Y = value; break; case 2: m_Z = value; break; default: throw new IndexOutOfRangeException($"Invalid Vector3Int index addressed: {index}!"); } }
        }
        public static Vector3Int zero => default;
        public static Vector3Int one => new Vector3Int(1, 1, 1);
        public static Vector3Int up => new Vector3Int(0, 1, 0);
        public static Vector3Int down => new Vector3Int(0, -1, 0);
        public static Vector3Int left => new Vector3Int(-1, 0, 0);
        public static Vector3Int right => new Vector3Int(1, 0, 0);
        public static Vector3Int forward => new Vector3Int(0, 0, 1);
        public static Vector3Int back => new Vector3Int(0, 0, -1);
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public int sqrMagnitude => m_X * m_X + m_Y * m_Y + m_Z * m_Z;
        public static float Distance(Vector3Int a, Vector3Int b) => (a - b).magnitude;
        public static Vector3Int Min(Vector3Int lhs, Vector3Int rhs) => new Vector3Int(Math.Min(lhs.m_X, rhs.m_X), Math.Min(lhs.m_Y, rhs.m_Y), Math.Min(lhs.m_Z, rhs.m_Z));
        public static Vector3Int Max(Vector3Int lhs, Vector3Int rhs) => new Vector3Int(Math.Max(lhs.m_X, rhs.m_X), Math.Max(lhs.m_Y, rhs.m_Y), Math.Max(lhs.m_Z, rhs.m_Z));
        public static Vector3Int FloorToInt(Vector3 v) => new Vector3Int(Mathf.FloorToInt(v.x), Mathf.FloorToInt(v.y), Mathf.FloorToInt(v.z));
        public static Vector3Int CeilToInt(Vector3 v) => new Vector3Int(Mathf.CeilToInt(v.x), Mathf.CeilToInt(v.y), Mathf.CeilToInt(v.z));
        public static Vector3Int RoundToInt(Vector3 v) => new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
        public static implicit operator Vector3(Vector3Int v) => new Vector3(v.m_X, v.m_Y, v.m_Z);
        public static explicit operator Vector2Int(Vector3Int v) => new Vector2Int(v.m_X, v.m_Y);
        public static Vector3Int operator -(Vector3Int a) => new Vector3Int(-a.m_X, -a.m_Y, -a.m_Z);
        public static Vector3Int operator +(Vector3Int a, Vector3Int b) => new Vector3Int(a.m_X + b.m_X, a.m_Y + b.m_Y, a.m_Z + b.m_Z);
        public static Vector3Int operator -(Vector3Int a, Vector3Int b) => new Vector3Int(a.m_X - b.m_X, a.m_Y - b.m_Y, a.m_Z - b.m_Z);
        public static Vector3Int operator *(Vector3Int a, Vector3Int b) => new Vector3Int(a.m_X * b.m_X, a.m_Y * b.m_Y, a.m_Z * b.m_Z);
        public static Vector3Int operator *(Vector3Int a, int b) => new Vector3Int(a.m_X * b, a.m_Y * b, a.m_Z * b);
        public static Vector3Int operator *(int a, Vector3Int b) => new Vector3Int(a * b.m_X, a * b.m_Y, a * b.m_Z);
        public static Vector3Int operator /(Vector3Int a, int b) => new Vector3Int(a.m_X / b, a.m_Y / b, a.m_Z / b);
        public static bool operator ==(Vector3Int lhs, Vector3Int rhs) => lhs.m_X == rhs.m_X && lhs.m_Y == rhs.m_Y && lhs.m_Z == rhs.m_Z;
        public static bool operator !=(Vector3Int lhs, Vector3Int rhs) => !(lhs == rhs);
        public override bool Equals(object other) => other is Vector3Int v && Equals(v);
        public bool Equals(Vector3Int other) => this == other;
        public override int GetHashCode() => HashCode.Combine(m_X, m_Y, m_Z);
        public override string ToString() => $"({m_X}, {m_Y}, {m_Z})";
    }

    public struct RectInt : IEquatable<RectInt>
    {
        int m_XMin, m_YMin, m_Width, m_Height;
        public RectInt(int xMin, int yMin, int width, int height) { m_XMin = xMin; m_YMin = yMin; m_Width = width; m_Height = height; }
        public RectInt(Vector2Int position, Vector2Int size) : this(position.x, position.y, size.x, size.y) { }
        public int x { get => m_XMin; set => m_XMin = value; }
        public int y { get => m_YMin; set => m_YMin = value; }
        public int width { get => m_Width; set => m_Width = value; }
        public int height { get => m_Height; set => m_Height = value; }
        public int xMin { get => Math.Min(m_XMin, m_XMin + m_Width); set { int old = xMax; m_XMin = value; m_Width = old - m_XMin; } }
        public int yMin { get => Math.Min(m_YMin, m_YMin + m_Height); set { int old = yMax; m_YMin = value; m_Height = old - m_YMin; } }
        public int xMax { get => Math.Max(m_XMin, m_XMin + m_Width); set => m_Width = value - m_XMin; }
        public int yMax { get => Math.Max(m_YMin, m_YMin + m_Height); set => m_Height = value - m_YMin; }
        public Vector2 center => new Vector2(m_XMin + m_Width / 2f, m_YMin + m_Height / 2f);
        public Vector2Int position { get => new Vector2Int(m_XMin, m_YMin); set { m_XMin = value.x; m_YMin = value.y; } }
        public Vector2Int size { get => new Vector2Int(m_Width, m_Height); set { m_Width = value.x; m_Height = value.y; } }
        public bool Contains(Vector2Int p) => p.x >= xMin && p.y >= yMin && p.x < xMax && p.y < yMax;
        public bool Overlaps(RectInt o) => o.xMin < xMax && o.xMax > xMin && o.yMin < yMax && o.yMax > yMin;
        public bool Equals(RectInt o) => m_XMin == o.m_XMin && m_YMin == o.m_YMin && m_Width == o.m_Width && m_Height == o.m_Height;
        public override bool Equals(object o) => o is RectInt r && Equals(r);
        public static bool operator ==(RectInt a, RectInt b) => a.Equals(b);
        public static bool operator !=(RectInt a, RectInt b) => !a.Equals(b);
        public override int GetHashCode() => HashCode.Combine(m_XMin, m_YMin, m_Width, m_Height);
        public override string ToString() => $"(x:{m_XMin}, y:{m_YMin}, width:{m_Width}, height:{m_Height})";
    }
}
