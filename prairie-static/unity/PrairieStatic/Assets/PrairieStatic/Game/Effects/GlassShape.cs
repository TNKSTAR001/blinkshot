using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// The curved surface of a pane, learned from its mesh: metres on the glass (its UVs) to a place in the space of the renderer, as a polynomial of second degree, and the outline. Any vehicle works
    /// that follows the convention of <see cref="IVehicleModels.Pane"/>.
    /// </summary>
    public sealed class GlassShape
    {
        public const int OutlineRows = 24;
        /// <summary>Coefficients of 1, u, v, u2, uv, v2.</summary>
        public readonly Vector4[] Surface = new Vector4[6]; public Rect Area; public readonly float[] Left = new float[OutlineRows], Right = new float[OutlineRows];
        /// <summary>Largest distance between the mesh and the polynomial, m.</summary>
        public float Error { get; private set; }

        public static GlassShape From(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable) return null; Vector3[] at = mesh.vertices; Vector2[] uv = mesh.uv; if (at.Length < 4 || uv.Length != at.Length) return null; var s = new GlassShape(); s.Fit(at, uv); s.Outline(uv, mesh.triangles); return s;
        }
        /// <summary>A flat rectangle, for tests and stand-in vehicles. right and up are unit vectors along the pane.</summary>
        public static GlassShape Flat(Vector3 middleOfBase, Vector3 right, Vector3 up, float width, float height)
        {
            var s = new GlassShape { Area = new Rect(-width * 0.5f, 0f, width, height) }; s.Surface[0] = middleOfBase; s.Surface[1] = right; s.Surface[2] = up; for (int i = 0; i < OutlineRows; i++) { s.Left[i] = -width * 0.5f; s.Right[i] = width * 0.5f; } return s;
        }

        public Vector3 Place(Vector2 p) => (Vector3)Surface[0] + (Vector3)Surface[1] * p.x + (Vector3)Surface[2] * p.y + (Vector3)Surface[3] * (p.x * p.x) + (Vector3)Surface[4] * (p.x * p.y) + (Vector3)Surface[5] * (p.y * p.y);
        public Vector3 AlongU(Vector2 p) => (Vector3)Surface[1] + (Vector3)Surface[3] * (2f * p.x) + (Vector3)Surface[4] * p.y;
        public Vector3 AlongV(Vector2 p) => (Vector3)Surface[2] + (Vector3)Surface[4] * p.x + (Vector3)Surface[5] * (2f * p.y);
        public Vector2 Middle => Area.center;

        /// <summary>Metres on the pane of the spot nearest to a point given in the renderer's space.</summary>
        public Vector2 On(Vector3 point)
        {
            Vector2 p = Middle;
            for (int i = 0; i < 6; i++)
            {
                Vector3 off = point - Place(p), a = AlongU(p), b = AlongV(p); float aa = Vector3.Dot(a, a), ab = Vector3.Dot(a, b), bb = Vector3.Dot(b, b), x = Vector3.Dot(off, a), y = Vector3.Dot(off, b), det = aa * bb - ab * ab; if (det < 1e-9f) break;
                p.x += (x * bb - y * ab) / det; p.y += (y * aa - x * ab) / det;
            }
            return p;
        }

        void Fit(Vector3[] at, Vector2[] uv)
        {
            Vector2 lo = uv[0], hi = uv[0]; var n = new double[6, 9]; var t = new double[6];
            for (int i = 0; i < at.Length; i++)
            {
                lo = Vector2.Min(lo, uv[i]); hi = Vector2.Max(hi, uv[i]); double u = uv[i].x, v = uv[i].y; t[0] = 1.0; t[1] = u; t[2] = v; t[3] = u * u; t[4] = u * v; t[5] = v * v;
                for (int r = 0; r < 6; r++) { for (int c = 0; c < 6; c++) n[r, c] += t[r] * t[c]; n[r, 6] += t[r] * at[i].x; n[r, 7] += t[r] * at[i].y; n[r, 8] += t[r] * at[i].z; }
            }
            Area = new Rect(lo, hi - lo);
            // A pane with few vertices leaves some bends open; a little stiffness keeps those at zero.
            for (int r = 3; r < 6; r++) n[r, r] += 1e-7 * at.Length;
            for (int c = 0; c < 6; c++)
            {
                int best = c; for (int r = c + 1; r < 6; r++) if (System.Math.Abs(n[r, c]) > System.Math.Abs(n[best, c])) best = r; if (System.Math.Abs(n[best, c]) < 1e-14) continue;
                if (best != c) for (int k = 0; k < 9; k++) { double x = n[c, k]; n[c, k] = n[best, k]; n[best, k] = x; }
                for (int r = 0; r < 6; r++) if (r != c) { double f = n[r, c] / n[c, c]; if (f != 0.0) for (int k = c; k < 9; k++) n[r, k] -= f * n[c, k]; }
            }
            for (int r = 0; r < 6; r++) { double d = System.Math.Abs(n[r, r]) < 1e-14 ? 0.0 : 1.0 / n[r, r]; Surface[r] = new Vector4((float)(n[r, 6] * d), (float)(n[r, 7] * d), (float)(n[r, 8] * d), 0f); }
            for (int i = 0; i < at.Length; i++) Error = Mathf.Max(Error, Vector3.Distance(at[i], Place(uv[i])));
        }

        /// <summary>Leftmost and rightmost point of the glass in each row, from the edges of its triangles.</summary>
        void Outline(Vector2[] uv, int[] tris)
        {
            for (int r = 0; r < OutlineRows; r++) { Left[r] = float.MaxValue; Right[r] = float.MinValue; }
            for (int k = 0; k + 2 < tris.Length; k += 3) for (int e = 0; e < 3; e++)
                {
                    Vector2 a = uv[tris[k + e]], b = uv[tris[k + (e + 1) % 3]]; if (a.y > b.y) { Vector2 x = a; a = b; b = x; }
                    for (int r = 0; r < OutlineRows; r++) { float y = Area.yMin + (r + 0.5f) / OutlineRows * Area.height; if (y < a.y || y > b.y) continue; float x = b.y - a.y < 1e-6f ? a.x : Mathf.Lerp(a.x, b.x, (y - a.y) / (b.y - a.y)); Left[r] = Mathf.Min(Left[r], x); Right[r] = Mathf.Max(Right[r], x); }
                }
            for (int r = 0; r < OutlineRows; r++) if (Left[r] > Right[r]) { Left[r] = Area.xMin; Right[r] = Area.xMax; }
        }
    }
}
