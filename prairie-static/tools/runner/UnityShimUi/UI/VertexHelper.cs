using System;
using System.Collections.Generic;

namespace UnityEngine.UI
{
    /// <summary>Collects the triangles of one graphic. Reused between graphics, so nothing is allocated once it has grown to the largest one.</summary>
    public class VertexHelper : IDisposable
    {
        internal UIVertex[] v = new UIVertex[64]; internal int[] t = new int[96]; internal int vc, tc;
        static readonly Vector4 DefaultTangent = new Vector4(1f, 0f, 0f, -1f); static readonly Vector3 DefaultNormal = Vector3.back;

        public VertexHelper() { }
        public VertexHelper(Mesh m)
        {
            var p = m.vertices; var c = m.colors32; var u = m.uv; var n = m.normals; var tan = m.tangents; var tri = m.triangles;
            for (int i = 0; i < p.Length; i++) AddVert(p[i], i < c.Length ? c[i] : new Color32(255, 255, 255, 255), i < u.Length ? (Vector4)u[i] : default, default, i < n.Length ? n[i] : DefaultNormal, i < tan.Length ? tan[i] : DefaultTangent);
            for (int i = 0; i + 2 < tri.Length; i += 3) AddTriangle(tri[i], tri[i + 1], tri[i + 2]);
        }
        public void Dispose() => Clear();
        public void Clear() { vc = 0; tc = 0; }
        public int currentVertCount => vc;
        public int currentIndexCount => tc;

        public void AddVert(UIVertex vert) { if (vc == v.Length) Array.Resize(ref v, vc * 2); v[vc++] = vert; }
        public void AddVert(Vector3 position, Color32 color, Vector4 uv0) => AddVert(position, color, uv0, default, DefaultNormal, DefaultTangent);
        public void AddVert(Vector3 position, Color32 color, Vector4 uv0, Vector4 uv1, Vector3 normal, Vector4 tangent) => AddVert(position, color, uv0, uv1, default, default, normal, tangent);
        public void AddVert(Vector3 position, Color32 color, Vector4 uv0, Vector4 uv1, Vector4 uv2, Vector4 uv3, Vector3 normal, Vector4 tangent)
        {
            if (vc == v.Length) Array.Resize(ref v, vc * 2); ref UIVertex x = ref v[vc++]; x.position = position; x.color = color; x.uv0 = uv0; x.uv1 = uv1; x.uv2 = uv2; x.uv3 = uv3; x.normal = normal; x.tangent = tangent;
        }
        public void AddTriangle(int idx0, int idx1, int idx2) { if (tc + 3 > t.Length) Array.Resize(ref t, t.Length * 2); t[tc] = idx0; t[tc + 1] = idx1; t[tc + 2] = idx2; tc += 3; }
        public void AddUIVertexQuad(UIVertex[] verts) { int s = vc; for (int i = 0; i < 4; i++) AddVert(verts[i]); AddTriangle(s, s + 1, s + 2); AddTriangle(s + 2, s + 3, s); }
        public void AddUIVertexStream(List<UIVertex> verts, List<int> indices)
        {
            int s = vc; if (verts != null) for (int i = 0; i < verts.Count; i++) AddVert(verts[i]); if (indices != null) for (int i = 0; i + 2 < indices.Count; i += 3) AddTriangle(s + indices[i], s + indices[i + 1], s + indices[i + 2]);
        }
        /// <summary>Three vertices per triangle.</summary>
        public void AddUIVertexTriangleStream(List<UIVertex> verts)
        {
            if (verts == null) return; for (int i = 0; i + 2 < verts.Count; i += 3) { int s = vc; AddVert(verts[i]); AddVert(verts[i + 1]); AddVert(verts[i + 2]); AddTriangle(s, s + 1, s + 2); }
        }
        public void GetUIVertexStream(List<UIVertex> stream) { if (stream == null) return; stream.Clear(); for (int i = 0; i < tc; i++) stream.Add(v[t[i]]); }
        public void PopulateUIVertex(ref UIVertex vertex, int i) => vertex = v[i];
        public void SetUIVertex(UIVertex vertex, int i) => v[i] = vertex;

        public void FillMesh(Mesh mesh)
        {
            mesh.Clear(); var p = new Vector3[vc]; var c = new Color32[vc]; var u = new Vector2[vc]; var idx = new int[tc]; for (int i = 0; i < vc; i++) { p[i] = v[i].position; c[i] = v[i].color; u[i] = v[i].uv0; }
            Array.Copy(t, idx, tc); mesh.vertices = p; mesh.colors32 = c; mesh.uv = u; mesh.triangles = idx; mesh.RecalculateBounds();
        }
    }
}
