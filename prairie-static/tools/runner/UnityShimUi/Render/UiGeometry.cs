using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>What the fragment shader does with a triangle. Kept per vertex, so pictures, flat shapes and text share one draw call.</summary>
    internal enum PaintMode : byte { Image = 0, Glyph = 1, Solid = 2, Underlay = 3, Rule = 4 }

    /// <summary>24 bytes on the GPU. Clip and Style index the tables of the canvas; Extra is the atlas resolution of a glyph in texels per em.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct UiVertex { public float X, Y, U, V; public Color32 Color; public byte Clip, Style; public PaintMode Mode; public byte Extra; }

    /// <summary>Triangles of one graphic in its own space.</summary>
    internal sealed class UiGeometry
    {
        public UiVertex[] v = Array.Empty<UiVertex>(); public int[] t = Array.Empty<int>(); public int vertexCount, indexCount, version;
        /// <summary>True when modes were set per vertex (text), false when the graphic's texture decides.</summary>
        public bool hasModes;

        public void Clear() { vertexCount = indexCount = 0; hasModes = false; }
        public void Reserve(int vertices, int indices)
        {
            if (v.Length < vertices) Array.Resize(ref v, Math.Max(vertices, v.Length * 3 / 2)); if (t.Length < indices) Array.Resize(ref t, Math.Max(indices, t.Length * 3 / 2));
        }
        public void Take(VertexHelper vh)
        {
            Clear(); int n = vh.vc, m = vh.tc; Reserve(n, m); var src = vh.v;
            for (int i = 0; i < n; i++) { ref UIVertex s = ref src[i]; ref UiVertex d = ref v[i]; d.X = s.position.x; d.Y = s.position.y; d.U = s.uv0.x; d.V = s.uv0.y; d.Color = s.color; d.Mode = PaintMode.Image; d.Extra = 0; }
            Array.Copy(vh.t, t, m); vertexCount = n; indexCount = m;
        }
        /// <summary>Two triangles from four corners: lower left, upper left, upper right, lower right.</summary>
        public void AddQuad(float x0, float y0, float x1, float y1, float u0, float v0, float u1, float v1, Color32 c, PaintMode mode, byte extra, float slant = 0f)
        {
            Reserve(vertexCount + 4, indexCount + 6); int i = vertexCount; float s0 = y0 * slant, s1 = y1 * slant;
            Put(i, x0 + s0, y0, u0, v0, c, mode, extra); Put(i + 1, x0 + s1, y1, u0, v1, c, mode, extra); Put(i + 2, x1 + s1, y1, u1, v1, c, mode, extra); Put(i + 3, x1 + s0, y0, u1, v0, c, mode, extra);
            t[indexCount] = i; t[indexCount + 1] = i + 1; t[indexCount + 2] = i + 2; t[indexCount + 3] = i + 2; t[indexCount + 4] = i + 3; t[indexCount + 5] = i; indexCount += 6; vertexCount += 4;
        }
        void Put(int i, float x, float y, float tu, float tv, Color32 c, PaintMode mode, byte extra) { ref UiVertex d = ref v[i]; d.X = x; d.Y = y; d.U = tu; d.V = tv; d.Color = c; d.Mode = mode; d.Extra = extra; }
    }

    internal static class MeshReader
    {
        public static void Read(Mesh mesh, UiGeometry g, List<Vector3> points, List<Vector2> uvs, List<Color32> colors, List<int> triangles)
        {
            mesh.GetVertices(points); mesh.GetUVs(0, uvs); mesh.GetColors(colors); g.Clear(); g.Reserve(points.Count, 6); var white = new Color32(255, 255, 255, 255);
            for (int i = 0; i < points.Count; i++) { ref UiVertex d = ref g.v[i]; d.X = points[i].x; d.Y = points[i].y; Vector2 uv = i < uvs.Count ? uvs[i] : default; d.U = uv.x; d.V = uv.y; d.Color = i < colors.Count ? colors[i] : white; d.Mode = PaintMode.Image; d.Extra = 0; }
            g.vertexCount = points.Count; for (int s = 0; s < mesh.subMeshCount; s++) { mesh.GetTriangles(triangles, s); g.Reserve(0, g.indexCount + triangles.Count); for (int i = 0; i < triangles.Count; i++) g.t[g.indexCount++] = triangles[i]; }
        }
    }

    /// <summary>Text effects in em, as the shader wants them. Compared by value, so labels with equal looks batch together.</summary>
    internal sealed class TextStyle
    {
        /// <summary>x face dilate, y face softness, z half the outline width, w underlay dilate.</summary>
        public Vector4 Shape;
        public float UnderlaySoftness;
        /// <summary>Linear light, straight alpha.</summary>
        public Vector4 Outline;
        public static readonly TextStyle Plain = new TextStyle();
        public TextStyle Copy() => (TextStyle)MemberwiseClone();
        public bool Same(TextStyle o) => ReferenceEquals(this, o) || Shape.Equals(o.Shape) && UnderlaySoftness == o.UnderlaySoftness && Outline.Equals(o.Outline);
    }
}
