using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Runner
{
    /// <summary>The built-in shapes with Unity's sizes: unit cube, sphere of diameter 1, capsule and cylinder 2 high, plane 10 x 10, quad 1 x 1 facing -z.</summary>
    internal static class PrimitiveMeshes
    {
        static readonly Dictionary<PrimitiveType, Mesh> Cache = new Dictionary<PrimitiveType, Mesh>();
        public static Mesh Get(PrimitiveType t)
        {
            if (Cache.TryGetValue(t, out var m) && m) return m;
            switch (t) { case PrimitiveType.Sphere: m = Round(0f, 24, 16); break; case PrimitiveType.Capsule: m = Round(1f, 24, 16); break; case PrimitiveType.Cylinder: m = Cylinder(24); break; case PrimitiveType.Cube: m = Cube(); break; case PrimitiveType.Plane: m = Plane(); break; default: m = Quad(); break; }
            m.name = t.ToString(); m.RecalculateTangents(); Cache[t] = m; return m;
        }

        static Mesh Make(List<Vector3> p, List<Vector3> n, List<Vector2> uv, List<int> tri) { var m = new Mesh(); m.SetVertices(p); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); return m; }
        static void Face(List<Vector3> p, List<Vector3> n, List<Vector2> uv, List<int> tri, Vector3 origin, Vector3 right, Vector3 up, int cells)
        {
            int first = p.Count; Vector3 normal = Vector3.Cross(up, right).normalized; for (int y = 0; y <= cells; y++) for (int x = 0; x <= cells; x++) { float u = (float)x / cells, v = (float)y / cells; p.Add(origin + right * u + up * v); n.Add(normal); uv.Add(new Vector2(u, v)); }
            for (int y = 0; y < cells; y++) for (int x = 0; x < cells; x++) { int a = first + y * (cells + 1) + x, b = a + cells + 1; tri.Add(a); tri.Add(b); tri.Add(b + 1); tri.Add(a); tri.Add(b + 1); tri.Add(a + 1); }
        }
        static Mesh Cube()
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            foreach (Vector3 f in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, Vector3.up, Vector3.down })
            {
                // Seen from outside: up is up (or toward +z on top), and right follows from the left-handed cross product.
                Vector3 up = Mathf.Abs(f.y) > 0.5f ? Vector3.forward * Mathf.Sign(f.y) : Vector3.up, right = Vector3.Cross(f, up); right = -right; Face(p, n, uv, tri, f * 0.5f - right * 0.5f - up * 0.5f, right, up, 1);
            }
            return Make(p, n, uv, tri);
        }
        static Mesh Quad() { var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); Face(p, n, uv, tri, new Vector3(-0.5f, -0.5f, 0f), Vector3.right, Vector3.up, 1); return Make(p, n, uv, tri); }
        static Mesh Plane() { var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); Face(p, n, uv, tri, new Vector3(-5f, 0f, -5f), Vector3.right * 10f, Vector3.forward * 10f, 10); return Make(p, n, uv, tri); }

        /// <summary>A sphere of radius 0.5 split at the equator by a straight section.</summary>
        static Mesh Round(float straight, int around, int down)
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); int rings = straight > 0f ? down + 2 : down + 1;
            for (int r = 0; r < rings; r++)
            {
                int step = straight > 0f && r > down / 2 ? r - 1 : r; float offset = straight > 0f ? (r <= down / 2 ? straight * 0.5f : -straight * 0.5f) : 0f, a = Mathf.PI * step / down, y = Mathf.Cos(a), s = Mathf.Sin(a);
                for (int i = 0; i <= around; i++) { float b = 2f * Mathf.PI * i / around; var d = new Vector3(s * Mathf.Cos(b), y, s * Mathf.Sin(b)); p.Add(d * 0.5f + Vector3.up * offset); n.Add(d); uv.Add(new Vector2((float)i / around, (y * 0.5f + offset + 0.5f + straight * 0.5f) / (1f + straight))); }
            }
            for (int r = 0; r + 1 < rings; r++) for (int i = 0; i < around; i++) { int a = r * (around + 1) + i, b = a + around + 1; if (r > 0) { tri.Add(a); tri.Add(a + 1); tri.Add(b); } if (r + 2 < rings) { tri.Add(a + 1); tri.Add(b + 1); tri.Add(b); } }
            return Make(p, n, uv, tri);
        }
        static Mesh Cylinder(int around)
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i <= around; i++) { float b = 2f * Mathf.PI * i / around; var d = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)); p.Add(d * 0.5f + Vector3.up); p.Add(d * 0.5f - Vector3.up); n.Add(d); n.Add(d); uv.Add(new Vector2((float)i / around, 1f)); uv.Add(new Vector2((float)i / around, 0f)); }
            for (int i = 0; i < around; i++) { int a = i * 2; tri.Add(a); tri.Add(a + 2); tri.Add(a + 1); tri.Add(a + 2); tri.Add(a + 3); tri.Add(a + 1); }
            foreach (float side in new[] { 1f, -1f })
            {
                int c = p.Count; p.Add(new Vector3(0f, side, 0f)); n.Add(new Vector3(0f, side, 0f)); uv.Add(new Vector2(0.5f, 0.5f)); for (int i = 0; i <= around; i++) { float b = 2f * Mathf.PI * i / around; p.Add(new Vector3(Mathf.Cos(b) * 0.5f, side, Mathf.Sin(b) * 0.5f)); n.Add(new Vector3(0f, side, 0f)); uv.Add(new Vector2(Mathf.Cos(b) * 0.5f + 0.5f, Mathf.Sin(b) * 0.5f + 0.5f)); }
                for (int i = 0; i < around; i++) { tri.Add(c); if (side > 0f) { tri.Add(c + i + 2); tri.Add(c + i + 1); } else { tri.Add(c + i + 1); tri.Add(c + i + 2); } }
            }
            return Make(p, n, uv, tri);
        }
    }
}
