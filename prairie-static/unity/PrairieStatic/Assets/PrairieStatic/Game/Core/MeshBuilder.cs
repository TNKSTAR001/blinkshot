using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game
{
    [Flags] public enum BoxFaces : byte { None = 0, Right = 1, Left = 2, Top = 4, Bottom = 8, Front = 16, Back = 32, Sides = Right | Left | Front | Back, All = 63 }

    /// <summary>
    /// Builds meshes in code, one submesh per material name. Everything passes through Position and Rotation, UVs are metres (the material's
    /// tiling turns them into repeats), front faces are clockwise as in Unity. Vertex colour: R ambient occlusion, G dirt and wear, B how readily water
    /// gathers, A free for the shader in use.
    /// </summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> _pos = new List<Vector3>(); readonly List<Vector3> _nrm = new List<Vector3>(); readonly List<Vector2> _uv = new List<Vector2>(); readonly List<Vector2> _uv2 = new List<Vector2>(); readonly List<Color32> _col = new List<Color32>();
        readonly List<string> _names = new List<string>(); readonly List<List<int>> _tris = new List<List<int>>(); List<int> _current; bool _anyUv2;

        public Vector3 Position = Vector3.zero; public Quaternion Rotation = Quaternion.identity;
        public Color32 Color = new Color32(255, 0, 0, 255);
        /// <summary>Added to generated UVs, in metres, so neighbouring pieces do not show the same knot or stain.</summary>
        public Vector2 UvOffset;
        /// <summary>Written to the second UV set of every vertex, for example a component id or a random number.</summary>
        public Vector2 Uv2;

        public int VertexCount => _pos.Count;
        public int TriangleCount { get { int n = 0; foreach (var t in _tris) n += t.Count / 3; return n; } }
        public bool Empty => TriangleCount == 0;

        public MeshBuilder Clear()
        {
            _pos.Clear(); _nrm.Clear(); _uv.Clear(); _uv2.Clear(); _col.Clear(); _names.Clear(); _tris.Clear(); _current = null; _anyUv2 = false;
            Position = Vector3.zero; Rotation = Quaternion.identity; Color = new Color32(255, 0, 0, 255); UvOffset = Uv2 = Vector2.zero; return this;
        }
        public MeshBuilder Material(string name)
        {
            int i = _names.IndexOf(name); if (i < 0) { i = _names.Count; _names.Add(name); _tris.Add(new List<int>()); } _current = _tris[i]; return this;
        }
        public MeshBuilder At(Vector3 position, Quaternion rotation) { Position = position; Rotation = rotation; return this; }

        public int Vertex(Vector3 p, Vector3 n, Vector2 uv)
        {
            _pos.Add(Position + Rotation * p); _nrm.Add(Rotation * n); _uv.Add(uv + UvOffset); _uv2.Add(Uv2); _anyUv2 |= Uv2 != Vector2.zero; _col.Add(Color); return _pos.Count - 1;
        }
        public void Triangle(int a, int b, int c) { if (_current == null) Material("default"); _current.Add(a); _current.Add(b); _current.Add(c); }

        /// <summary>Flat quad. Corners clockwise seen from the front, starting at the lower left; UV u runs a to d, v runs a to b, in metres from uv.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv = default)
        {
            Vector3 n = Vector3.Cross(b - a, d - a); if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(c - b, d - b); n.Normalize();
            float w0 = Vector3.Distance(a, d), w1 = Vector3.Distance(b, c), h0 = Vector3.Distance(a, b), h1 = Vector3.Distance(d, c);
            int i = Vertex(a, n, uv); Vertex(b, n, uv + new Vector2(0f, h0)); Vertex(c, n, uv + new Vector2(w1, h1)); Vertex(d, n, uv + new Vector2(w0, 0f)); Triangle(i, i + 1, i + 2); Triangle(i, i + 2, i + 3);
        }

        /// <summary>Box with metre UVs on every face. bevel cuts the vertical and horizontal edges with one smooth-shaded strip.</summary>
        public void Box(Vector3 center, Vector3 half, BoxFaces faces = BoxFaces.All, float bevel = 0f) => Box(center, half, Quaternion.identity, faces, bevel);
        public void Box(Vector3 center, Vector3 half, Quaternion rotation, BoxFaces faces = BoxFaces.All, float bevel = 0f)
        {
            bevel = Mathf.Min(bevel, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.95f); Vector3 keepP = Position; Quaternion keepR = Rotation; Position = Position + Rotation * center; Rotation = Rotation * rotation;
            for (int f = 0; f < 6; f++)
            {
                if (((int)faces & 1 << f) == 0) continue; Vector3 n = Normals[f], u = Us[f], v = Vector3.Cross(u, n);   // left-handed: right x outward = up on the face
                float hn = Dot(half, n), hu = Dot(half, u), hv = Dot(half, v), iu = hu - bevel, iv = hv - bevel;
                int i = Vertex(n * hn - u * iu - v * iv, n, new Vector2(-iu, -iv)); Vertex(n * hn - u * iu + v * iv, n, new Vector2(-iu, iv)); Vertex(n * hn + u * iu + v * iv, n, new Vector2(iu, iv)); Vertex(n * hn + u * iu - v * iv, n, new Vector2(iu, -iv));
                Triangle(i, i + 1, i + 2); Triangle(i, i + 2, i + 3);
            }
            if (bevel > 1e-5f) Bevels(half, bevel);
            Position = keepP; Rotation = keepR;
        }
        static float Dot(Vector3 half, Vector3 axis) => Mathf.Abs(half.x * axis.x) + Mathf.Abs(half.y * axis.y) + Mathf.Abs(half.z * axis.z);
        // Order matches BoxFaces. U is the direction to the viewer's right when looking at the face.
        static readonly Vector3[] Normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] Us = { Vector3.forward, Vector3.back, Vector3.right, Vector3.right, Vector3.left, Vector3.right };

        void Bevels(Vector3 h, float b)
        {
            for (int axis = 0; axis < 3; axis++)
                for (int q = 0; q < 4; q++)
                {
                    int p = (axis + 1) % 3, r = (axis + 2) % 3; float sp = (q & 1) == 0 ? 1f : -1f, sr = (q & 2) == 0 ? 1f : -1f; Vector3 along = Axis(axis), np = Axis(p) * sp, nr = Axis(r) * sr;
                    float len = h[axis] - b; Vector3 e0 = np * h[p] + nr * (h[r] - b), e1 = np * (h[p] - b) + nr * h[r]; float width = b * 1.41421f;
                    int i = Vertex(e0 - along * len, np, new Vector2(-len, 0f)); Vertex(e0 + along * len, np, new Vector2(len, 0f)); Vertex(e1 + along * len, nr, new Vector2(len, width)); Vertex(e1 - along * len, nr, new Vector2(-len, width));
                    if (Vector3.Dot(Vector3.Cross(2f * len * along, e1 - e0), np + nr) > 0f) { Triangle(i, i + 1, i + 2); Triangle(i, i + 2, i + 3); } else { Triangle(i, i + 2, i + 1); Triangle(i, i + 3, i + 2); }
                }
            for (int c = 0; c < 8; c++)
            {
                Vector3 s = new Vector3((c & 1) == 0 ? 1f : -1f, (c & 2) == 0 ? 1f : -1f, (c & 4) == 0 ? 1f : -1f), k = new Vector3(s.x * (h.x - b), s.y * (h.y - b), s.z * (h.z - b));
                Vector3 a = k + Vector3.right * (s.x * b), d = k + Vector3.up * (s.y * b), e = k + Vector3.forward * (s.z * b);
                int i = Vertex(a, Vector3.right * s.x, Vector2.zero); Vertex(d, Vector3.up * s.y, new Vector2(0f, b)); Vertex(e, Vector3.forward * s.z, new Vector2(b, 0f));
                if (Vector3.Dot(Vector3.Cross(d - a, e - a), s) > 0f) Triangle(i, i + 1, i + 2); else Triangle(i, i + 2, i + 1);
            }
        }
        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        /// <summary>Round bar, pipe, post or cone from a to b. U runs round in metres, V along.</summary>
        public void Cylinder(Vector3 a, Vector3 b, float ra, float rb, int sides, bool caps = true)
        {
            Vector3 d = b - a; float len = d.magnitude; if (len < 1e-6f || sides < 3) return; d /= len; Vector3 x = Vector3.Cross(Mathf.Abs(d.y) < 0.95f ? Vector3.up : Vector3.right, d).normalized, y = Vector3.Cross(x, d); float slope = (ra - rb) / len, around = Mathf.PI * (ra + rb);
            int first = _pos.Count;
            for (int i = 0; i <= sides; i++)
            {
                float t = (float)i / sides, an = t * Mathf.PI * 2f; Vector3 o = x * Mathf.Cos(an) + y * Mathf.Sin(an), n = (o + d * slope).normalized; Vertex(a + o * ra, n, new Vector2(t * around, 0f)); Vertex(b + o * rb, n, new Vector2(t * around, len));
            }
            for (int i = 0; i < sides; i++) { int k = first + i * 2; Face(k, k + 1, k + 3, k + 2, x * Mathf.Cos((i + 0.5f) / sides * Mathf.PI * 2f) + y * Mathf.Sin((i + 0.5f) / sides * Mathf.PI * 2f)); }
            if (!caps) return; if (ra > 1e-4f) Disc(a, -d, x, y, ra, sides); if (rb > 1e-4f) Disc(b, d, x, y, rb, sides);
        }
        void Disc(Vector3 c, Vector3 n, Vector3 x, Vector3 y, float r, int sides)
        {
            int m = Vertex(c, n, Vector2.zero); for (int i = 0; i < sides; i++) { float an = i * Mathf.PI * 2f / sides, cs = Mathf.Cos(an), sn = Mathf.Sin(an); Vertex(c + (x * cs + y * sn) * r, n, new Vector2(cs * r, sn * r)); }
            bool flip = Vector3.Dot(Vector3.Cross(x, y), n) < 0f; for (int i = 0; i < sides; i++) { int p = m + 1 + i, q = m + 1 + (i + 1) % sides; if (flip) Triangle(m, q, p); else Triangle(m, p, q); }
        }
        /// <summary>Two triangles over four existing vertices, turned to face the given local direction.</summary>
        void Face(int a, int b, int c, int d, Vector3 toward)
        {
            Vector3 n = Vector3.Cross(_pos[b] - _pos[a], _pos[c] - _pos[a]); if (n.sqrMagnitude < 1e-16f) n = Vector3.Cross(_pos[c] - _pos[a], _pos[d] - _pos[a]);
            if (Vector3.Dot(n, Rotation * toward) >= 0f) { Triangle(a, b, c); Triangle(a, c, d); } else { Triangle(a, c, b); Triangle(a, d, c); }
        }

        /// <summary>
        /// Sweeps an open or closed profile (x right, y up, metres) along a path of at least two points, mitred at bends. Profile order: clockwise seen looking along the path
        /// puts the surface outside. smooth shares normals along the profile; otherwise every profile edge is flat.
        /// </summary>
        public void Sweep(IReadOnlyList<Vector2> profile, bool closed, IReadOnlyList<Vector3> path, Vector3 up, bool smooth = false)
        {
            int edges = closed ? profile.Count : profile.Count - 1, stations = path.Count; if (edges < 1 || stations < 2) return;
            float run = 0f; var right = new Vector3[stations]; var above = new Vector3[stations]; var along = new float[stations];
            for (int s = 0; s < stations; s++)
            {
                Vector3 before = s > 0 ? (path[s] - path[s - 1]).normalized : Vector3.zero, after = s + 1 < stations ? (path[s + 1] - path[s]).normalized : Vector3.zero, dir = (before + after).normalized;
                if (dir.sqrMagnitude < 0.5f) dir = after.sqrMagnitude > 0f ? after : before; if (s > 0) run += Vector3.Distance(path[s], path[s - 1]); along[s] = run;
                Vector3 r = Vector3.Cross(up, dir).normalized; float miter = 1f / Mathf.Max(0.35f, Vector3.Dot(dir, s > 0 ? before : after)); right[s] = r * miter; above[s] = Vector3.Cross(dir, r);
            }
            float across = 0f;
            for (int e = 0; e < edges; e++)
            {
                Vector2 p = profile[e], q = profile[(e + 1) % profile.Count]; float w = Vector2.Distance(p, q); Vector2 n0 = EdgeNormal(p, q), n1 = n0;
                if (smooth) { n0 = (n0 + Neighbour(profile, closed, e - 1, n0)).normalized; n1 = (n1 + Neighbour(profile, closed, e + 1, n1)).normalized; }
                int first = _pos.Count;
                for (int s = 0; s < stations; s++)
                {
                    Vector3 rn = right[s].normalized; Vertex(path[s] + right[s] * p.x + above[s] * p.y, (rn * n0.x + above[s] * n0.y).normalized, new Vector2(across, along[s])); Vertex(path[s] + right[s] * q.x + above[s] * q.y, (rn * n1.x + above[s] * n1.y).normalized, new Vector2(across + w, along[s]));
                }
                Vector2 m = EdgeNormal(p, q); for (int s = 0; s + 1 < stations; s++) { int k = first + s * 2; Face(k, k + 2, k + 3, k + 1, right[s] * m.x + above[s] * m.y); }
                across += w;
            }
        }
        static Vector2 EdgeNormal(Vector2 p, Vector2 q) { Vector2 d = q - p; float l = d.magnitude; return l < 1e-9f ? Vector2.up : new Vector2(-d.y / l, d.x / l); }
        static Vector2 Neighbour(IReadOnlyList<Vector2> f, bool closed, int e, Vector2 fallback) { int n = f.Count, edges = closed ? n : n - 1; if (closed) e = (e % edges + edges) % edges; return e < 0 || e >= edges ? fallback : EdgeNormal(f[e], f[(e + 1) % n]); }

        /// <summary>Appends another builder's geometry through this builder's transform.</summary>
        public void Append(MeshBuilder other)
        {
            int first = _pos.Count; for (int i = 0; i < other._pos.Count; i++) { _pos.Add(Position + Rotation * other._pos[i]); _nrm.Add(Rotation * other._nrm[i]); _uv.Add(other._uv[i]); _uv2.Add(other._uv2[i]); _col.Add(other._col[i]); }
            _anyUv2 |= other._anyUv2; for (int m = 0; m < other._names.Count; m++) { Material(other._names[m]); foreach (int t in other._tris[m]) _current.Add(first + t); }
        }

        /// <summary>Material names in submesh order; empty submeshes are left out.</summary>
        public string[] Materials { get { var l = new List<string>(); for (int i = 0; i < _names.Count; i++) if (_tris[i].Count > 0) l.Add(_names[i]); return l.ToArray(); } }

        public Mesh ToMesh(string name, bool tangents = true)
        {
            var parts = new List<int[]>(); for (int i = 0; i < _tris.Count; i++) if (_tris[i].Count > 0) parts.Add(_tris[i].ToArray()); int[][] tris = parts.ToArray();
            var mesh = new Mesh { name = name }; if (_pos.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_pos); mesh.SetNormals(_nrm); mesh.SetUVs(0, _uv); if (_anyUv2) mesh.SetUVs(1, _uv2); mesh.SetColors(_col); if (tangents) mesh.SetTangents(Shading.Tangents(_pos, _nrm, _uv, tris));
            mesh.subMeshCount = Mathf.Max(1, tris.Length); for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i); mesh.RecalculateBounds(); return mesh;
        }

        /// <summary>Finished object with library materials, ready to place.</summary>
        public GameObject ToObject(string name, Transform parent, MaterialLibrary library)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.AddComponent<MeshFilter>().sharedMesh = ToMesh(name); string[] names = Materials; var mats = new Material[names.Length]; for (int i = 0; i < mats.Length; i++) mats[i] = library.Get(names[i]);
            go.AddComponent<MeshRenderer>().sharedMaterials = mats; return go;
        }
    }
}
