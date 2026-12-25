using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// One corner of a building. Positions are in the frame of the component it belongs to, so moving a component means changing its pose and
    /// never its vertices. Colour: R sky it can see, G dirt and wear, B where water gathers, A grime streaks. Piece: x component number, y use depends on the shader (sheets: how
    /// much they flutter, glass: random number of the window).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PieceVertex
    {
        public Vector3 Position; public short Nx, Ny, Nz, Nw; public sbyte Tx, Ty, Tz, Tw; public Color32 Color; public Vector2 Uv; public Vector2 Piece;

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4), new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2)
        };
        public Vector3 Normal { get => new Vector3(Nx / 32767f, Ny / 32767f, Nz / 32767f); set { Nx = (short)(value.x * 32767f); Ny = (short)(value.y * 32767f); Nz = (short)(value.z * 32767f); Nw = 0; } }
        public Vector4 Tangent { get => new Vector4(Tx / 127f, Ty / 127f, Tz / 127f, Tw / 127f); set { Tx = (sbyte)(value.x * 127f); Ty = (sbyte)(value.y * 127f); Tz = (sbyte)(value.z * 127f); Tw = (sbyte)(value.w * 127f); } }
    }

    /// <summary>Which way a surface pattern runs on a bar: wood fibre, brushed metal, corrugation.</summary>
    public enum Grain : byte { AlongV, AlongU }

    /// <summary>
    /// Collects the geometry of many components: one vertex list, one triangle list per finish. All shapes pass through Origin and Turn, which place
    /// the current solid in its component. UVs are metres. Front faces are clockwise.
    /// </summary>
    public sealed class PieceBuffer
    {
        public PieceVertex[] Vertices = new PieceVertex[8192]; public int Count;
        readonly List<string> _names = new List<string>(); readonly List<List<int>> _tris = new List<List<int>>(); List<int> _current; string _finish;

        public Vector3 Origin = Vector3.zero; public Quaternion Turn = Quaternion.identity; public int Piece; public float Extra;
        public Vector2 UvOffset; public Grain Grain = Grain.AlongV; public byte Wear, Water, Streak;
        /// <summary>Longest edge left undivided, metres. Shade and dirt are kept per vertex, so large plain faces need a few inside.</summary>
        public float Cell = 1e9f;

        public IReadOnlyList<string> Finishes => _names; public List<int> Triangles(int finish) => _tris[finish];
        public int TriangleCount { get { int n = 0; foreach (List<int> t in _tris) n += t.Count / 3; return n; } }
        public string Finish { get => _finish; set { if (_finish == value && _current != null) return; _finish = value; int i = _names.IndexOf(value); if (i < 0) { i = _names.Count; _names.Add(value); _tris.Add(new List<int>(1024)); } _current = _tris[i]; } }

        public PieceBuffer Clear()
        {
            Count = 0; _names.Clear(); _tris.Clear(); _current = null; _finish = null; Origin = Vector3.zero; Turn = Quaternion.identity; UvOffset = Vector2.zero; Grain = Grain.AlongV; Wear = Water = Streak = 0; Extra = 0f; Cell = 1e9f; return this;
        }
        public void Place(Vector3 origin, Quaternion turn) { Origin = origin; Turn = turn; }

        public int Vertex(Vector3 p, Vector3 n, Vector3 t, float handed, Vector2 uv)
        {
            if (Count == Vertices.Length) Array.Resize(ref Vertices, Count * 2);
            ref PieceVertex v = ref Vertices[Count]; v.Position = Origin + Turn * p; v.Normal = Turn * n; Vector3 tt = Turn * t; v.Tangent = new Vector4(tt.x, tt.y, tt.z, handed); v.Uv = uv + UvOffset; v.Color = new Color32(255, Wear, Water, Streak); v.Piece = new Vector2(Piece, Extra); return Count++;
        }
        public void Triangle(int a, int b, int c) { _current.Add(a); _current.Add(b); _current.Add(c); }
        void Four(int i) { _current.Add(i); _current.Add(i + 1); _current.Add(i + 2); _current.Add(i); _current.Add(i + 2); _current.Add(i + 3); }

        /// <summary>Flat quad, corners clockwise from the front: lower left, upper left, upper right, lower right. uv is given for a, then U a to d and V a to b in metres.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv)
        {
            Vector3 n = Vector3.Cross(c - a, d - a); if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(b - a, c - a); n = n.normalized; Vector3 u = d - a; if (u.sqrMagnitude < 1e-12f) u = c - b; u = u.normalized; Vector3 v = Vector3.Cross(u, n);
            int nu = Steps(Mathf.Max(Vector3.Distance(a, d), Vector3.Distance(b, c))), nv = Steps(Mathf.Max(Vector3.Distance(a, b), Vector3.Distance(d, c)));
            if (nu == 1 && nv == 1) { int i = Flat(a, a, n, u, v, uv); Flat(b, a, n, u, v, uv); Flat(c, a, n, u, v, uv); Flat(d, a, n, u, v, uv); Four(i); return; }
            int first = Count;
            for (int y = 0; y <= nv; y++) for (int x = 0; x <= nu; x++) { float fx = x / (float)nu, fy = y / (float)nv; Flat(Vector3.Lerp(Vector3.Lerp(a, d, fx), Vector3.Lerp(b, c, fx), fy), a, n, u, v, uv); }
            for (int y = 0; y < nv; y++) for (int x = 0; x < nu; x++) { int i = first + y * (nu + 1) + x; Triangle(i, i + nu + 1, i + nu + 2); Triangle(i, i + nu + 2, i + 1); }
        }
        int Steps(float length) => length <= Cell ? 1 : Mathf.Min(24, Mathf.CeilToInt(length / Cell));
        int Flat(Vector3 p, Vector3 a, Vector3 n, Vector3 u, Vector3 v, Vector2 uv) => Vertex(p, n, u, -1f, uv + new Vector2(Vector3.Dot(p - a, u), Vector3.Dot(p - a, v)));

        /// <summary>Quad with its own normal on every corner, for rounded edges and corrugation. uvA belongs to a, uvC to c; U runs a to d.</summary>
        public void Curved(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector2 uvA, Vector2 uvC)
        {
            Vector3 u = (d - a).normalized; int i = Vertex(a, na, u, -1f, uvA); Vertex(b, nb, u, -1f, new Vector2(uvA.x, uvC.y)); Vertex(c, nc, u, -1f, uvC); Vertex(d, nd, u, -1f, new Vector2(uvC.x, uvA.y)); Four(i);
        }

        // Faces of a box: +X -X +Y -Y +Z -Z. Bit f of a mask leaves face f in.
        public const int All = 63, Right = 1, Left = 2, Top = 4, Bottom = 8, Front = 16, Back = 32;
        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        /// <summary>
        /// Box whose pattern follows its longest side. bevel rounds the four edges along that side, which is where light catches a board; the end faces stay sharp.
        /// </summary>
        public void Box(Vector3 center, Vector3 half, int faces = All, float bevel = 0f)
        {
            int g = half.x >= half.y ? half.x >= half.z ? 0 : 2 : half.y >= half.z ? 1 : 2, p = (g + 1) % 3, q = (g + 2) % 3; bevel = Mathf.Min(bevel, 0.45f * Mathf.Min(half[p], half[q])); if (bevel < 0.0006f || faces != All) bevel = 0f;
            for (int f = 0; f < 6; f++)
            {
                if ((faces & 1 << f) == 0) continue; int a = f >> 1; float sign = (f & 1) == 0 ? 1f : -1f; Vector3 n = Axis(a) * sign; bool end = a == g; int run = end ? p == a ? q : p : g; if (end) run = half[p] >= half[q] ? p : q;
                // the pattern runs up (V) or across (U) the face depending on how the texture was drawn
                Vector3 along = Axis(run), v = Grain == Grain.AlongV ? along : Vector3.Cross(along, n), u = Vector3.Cross(n, v); float hu = Reach(half, u), hv = Reach(half, v), hn = half[a]; float bu = bevel, bv = bevel;
                if (bevel > 0f && !end) { if (Mathf.Abs(Vector3.Dot(u, along)) > 0.5f) bu = 0f; else bv = 0f; }
                if (end && bevel > 0f) { Cap(center + n * hn, n, u, v, hu, hv, bevel); continue; }
                Vector3 o = center + n * hn; hu -= bu; hv -= bv; Quad(o - u * hu - v * hv, o - u * hu + v * hv, o + u * hu + v * hv, o + u * hu - v * hv, new Vector2(-hu, -hv) + Shift(a));
            }
            if (bevel <= 0f) return; Vector3 dir = Axis(g) * half[g];
            for (int k = 0; k < 4; k++)
            {
                Vector3 np = Axis(p) * ((k & 1) == 0 ? 1f : -1f), nq = Axis(q) * ((k & 2) == 0 ? 1f : -1f), e0 = center + np * half[p] + nq * (half[q] - bevel), e1 = center + np * (half[p] - bevel) + nq * half[q]; float l = half[g], w = bevel * 1.4f;
                if (Vector3.Dot(Vector3.Cross(dir, e1 - e0), np + nq) < 0f) { Vector3 t = e0; e0 = e1; e1 = t; t = np; np = nq; nq = t; }
                if (Grain == Grain.AlongV) Curved(e0 - dir, e0 + dir, e1 + dir, e1 - dir, np, np, nq, nq, new Vector2(0f, -l), new Vector2(w, l)); else Curved(e1 - dir, e0 - dir, e0 + dir, e1 + dir, nq, np, np, nq, new Vector2(-l, 0f), new Vector2(l, w));
            }
        }
        /// <summary>Faces of one board do not repeat each other.</summary>
        static Vector2 Shift(int axis) => axis == 0 ? new Vector2(0.137f, 0.31f) : axis == 1 ? new Vector2(0.271f, 0.62f) : Vector2.zero;
        static float Reach(Vector3 half, Vector3 axis) => Mathf.Abs(half.x * axis.x) + Mathf.Abs(half.y * axis.y) + Mathf.Abs(half.z * axis.z);
        void Cap(Vector3 o, Vector3 n, Vector3 u, Vector3 v, float hu, float hv, float b)
        {
            int i = Count; Corner(o, n, u, v, -hu, b - hv); Corner(o, n, u, v, -hu, hv - b); Corner(o, n, u, v, b - hu, hv); Corner(o, n, u, v, hu - b, hv); Corner(o, n, u, v, hu, hv - b); Corner(o, n, u, v, hu, b - hv); Corner(o, n, u, v, hu - b, -hv); Corner(o, n, u, v, b - hu, -hv);
            for (int k = 1; k < 7; k++) Triangle(i, i + k, i + k + 1);
        }
        void Corner(Vector3 o, Vector3 n, Vector3 u, Vector3 v, float x, float y) => Vertex(o + u * x + v * y, n, u, -1f, new Vector2(x, y));

        /// <summary>Convex outline (counter-clockwise, X right, Y up) between z0 and z1. front is the +Z face.</summary>
        public void Prism(IReadOnlyList<Vector2> outline, float z0, float z1, bool front = true, bool back = true, bool sides = true)
        {
            int n = outline.Count; if (n < 3) return;
            // seen from +Z the X axis points left, so the outline runs clockwise there and the front keeps its order
            if (front) { int i = Count; for (int k = 0; k < n; k++) Vertex(new Vector3(outline[k].x, outline[k].y, z1), Vector3.forward, Vector3.left, -1f, new Vector2(-outline[k].x, outline[k].y)); for (int k = 1; k < n - 1; k++) Triangle(i, i + k, i + k + 1); }
            if (back) { int i = Count; for (int k = 0; k < n; k++) Vertex(new Vector3(outline[k].x, outline[k].y, z0), Vector3.back, Vector3.right, -1f, new Vector2(outline[k].x, outline[k].y)); for (int k = 1; k < n - 1; k++) Triangle(i, i + k + 1, i + k); }
            if (!sides) return; float run = 0f;
            for (int k = 0; k < n; k++)
            {
                Vector2 a = outline[k], b = outline[(k + 1) % n]; float l = Vector2.Distance(a, b); if (l < 1e-5f) continue;
                Quad(new Vector3(b.x, b.y, z0), new Vector3(b.x, b.y, z1), new Vector3(a.x, a.y, z1), new Vector3(a.x, a.y, z0), new Vector2(run, z0)); run += l;
            }
        }

        /// <summary>Round bar or cone from a to b. V runs along it, U round it.</summary>
        public void Rod(Vector3 a, Vector3 b, float ra, float rb, int sides, bool capA = true, bool capB = true, int rings = 1)
        {
            Vector3 d = b - a; float len = d.magnitude; if (len < 1e-5f) return; d /= len; Vector3 x = Vector3.Cross(Mathf.Abs(d.y) < 0.95f ? Vector3.up : Vector3.right, d).normalized, y = Vector3.Cross(d, x); float slope = (ra - rb) / len, round = Mathf.PI * (ra + rb); int first = Count;
            for (int r = 0; r <= rings; r++) for (int i = 0; i <= sides; i++)
            {
                float t = i / (float)sides, h = r / (float)rings, an = t * Mathf.PI * 2f; Vector3 o = x * Mathf.Cos(an) + y * Mathf.Sin(an), n = (o + d * slope).normalized;
                // seen from outside with d up, the angle grows to the left
                bool across = Grain == Grain.AlongU; Vertex(a + d * (len * h) + o * Mathf.Lerp(ra, rb, h), n, across ? d : Vector3.Cross(o, d), -1f, across ? new Vector2(h * len, t * round) : new Vector2((1f - t) * round, h * len));
            }
            for (int r = 0; r < rings; r++) for (int i = 0; i < sides; i++) { int k = first + r * (sides + 1) + i, m = k + sides + 1; Outward(k, m, m + 1, k + 1, a, d); }
            if (capA && ra > 1e-4f) Disc(a, -d, x, y, ra, sides); if (capB && rb > 1e-4f) Disc(b, d, x, y, rb, sides);
        }
        void Outward(int a, int b, int c, int d, Vector3 on, Vector3 axis)
        {
            Vector3 pa = Vertices[a].Position, pb = Vertices[b].Position, pc = Vertices[c].Position, pd = Vertices[d].Position, n = Vector3.Cross(pb - pa, pc - pa); if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(pc - pa, pd - pa); Vector3 mid = (pa + pb + pc + pd) * 0.25f - (Origin + Turn * on), ax = Turn * axis, o = mid - ax * Vector3.Dot(mid, ax);
            if (Vector3.Dot(n, o) >= 0f) { Triangle(a, b, c); Triangle(a, c, d); } else { Triangle(a, c, b); Triangle(a, d, c); }
        }
        void Disc(Vector3 c, Vector3 n, Vector3 x, Vector3 y, float r, int sides)
        {
            bool flip = Vector3.Dot(Vector3.Cross(x, y), n) < 0f; float hand = flip ? -1f : 1f; int m = Vertex(c, n, x, hand, Vector2.zero); for (int i = 0; i < sides; i++) { float an = i * Mathf.PI * 2f / sides, cs = Mathf.Cos(an) * r, sn = Mathf.Sin(an) * r; Vertex(c + x * cs + y * sn, n, x, hand, new Vector2(cs, sn)); }
            for (int i = 0; i < sides; i++) { int p = m + 1 + i, q = m + 1 + (i + 1) % sides; if (flip) Triangle(m, q, p); else Triangle(m, p, q); }
        }

        /// <summary>Mesh with one submesh per finish, in the order of Finishes. Finishes without triangles are left out of names.</summary>
        public Mesh ToMesh(string name, List<string> names)
        {
            names.Clear(); var mesh = new Mesh { name = name, indexFormat = Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; mesh.SetVertexBufferParams(Count, PieceVertex.Layout); mesh.SetVertexBufferData(Vertices, 0, 0, Count);
            int used = 0; foreach (List<int> t in _tris) if (t.Count > 0) used++; mesh.subMeshCount = Mathf.Max(1, used); int at = 0; for (int i = 0; i < _tris.Count; i++) if (_tris[i].Count > 0) { mesh.SetTriangles(_tris[i], at++, false); names.Add(_names[i]); } return mesh;
        }
    }
}
