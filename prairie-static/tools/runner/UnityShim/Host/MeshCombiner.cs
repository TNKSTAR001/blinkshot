using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner
{
    /// <summary>Gathers transformed copies of submeshes for Mesh.CombineMeshes. An attribute present in any part is filled with a neutral value for the others.</summary>
    internal sealed class MeshCombiner
    {
        readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>(); readonly List<Vector4> tan = new List<Vector4>(), uv0 = new List<Vector4>(), uv1 = new List<Vector4>(); readonly List<Color32> col = new List<Color32>(); readonly List<int[]> parts = new List<int[]>(); bool anyNrm, anyTan, anyUv0, anyUv1, anyCol;
        readonly List<Vector4> scratch = new List<Vector4>();

        public void Add(Mesh m, int sub, Matrix4x4 at)
        {
            int[] src = m.GetIndices(sub); if (m.GetTopology(sub) != MeshTopology.Triangles) throw new NotSupportedException("CombineMeshes handles triangles only."); var p = m.vertices; var n = m.normals; var t = m.tangents; var c = m.colors32; var remap = new Dictionary<int, int>(); var dst = new int[src.Length];
            bool mirrored = at.determinant < 0f; Matrix4x4 turn = at.inverse.transpose; m.GetUVs(0, scratch); var a = scratch.ToArray(); m.GetUVs(1, scratch); var b = scratch.ToArray(); anyNrm |= n.Length > 0; anyTan |= t.Length > 0; anyCol |= c.Length > 0; anyUv0 |= a.Length > 0; anyUv1 |= b.Length > 0;
            for (int i = 0; i < src.Length; i++)
            {
                int s = src[i]; if (!remap.TryGetValue(s, out int d))
                {
                    remap[s] = d = pos.Count; pos.Add(at.MultiplyPoint3x4(p[s])); nrm.Add(n.Length > 0 ? turn.MultiplyVector(n[s]).normalized : Vector3.up); Vector4 g = t.Length > 0 ? t[s] : new Vector4(1f, 0f, 0f, 1f); Vector3 td = at.MultiplyVector(g).normalized; tan.Add(new Vector4(td.x, td.y, td.z, mirrored ? -g.w : g.w));
                    col.Add(c.Length > 0 ? c[s] : new Color32(255, 255, 255, 255)); uv0.Add(a.Length > 0 ? a[s] : default); uv1.Add(b.Length > 0 ? b[s] : default);
                }
                dst[i] = d;
            }
            if (mirrored) for (int i = 0; i + 2 < dst.Length; i += 3) (dst[i + 1], dst[i + 2]) = (dst[i + 2], dst[i + 1]); parts.Add(dst);
        }
        public void Write(Mesh m, bool merge)
        {
            m.Clear(); if (pos.Count > 65535) m.indexFormat = IndexFormat.UInt32; m.SetVertices(pos); if (anyNrm) m.SetNormals(nrm); if (anyTan) m.SetTangents(tan); if (anyCol) m.SetColors(col); if (anyUv0) SetUv(m, 0, uv0); if (anyUv1) SetUv(m, 1, uv1);
            if (merge) { var all = new List<int>(); foreach (var p in parts) all.AddRange(p); m.SetTriangles(all, 0); } else { m.subMeshCount = parts.Count; for (int i = 0; i < parts.Count; i++) m.SetTriangles(parts[i], i, false); }
            m.RecalculateBounds();
        }
        static void SetUv(Mesh m, int channel, List<Vector4> v) { bool wide = v.Exists(x => x.z != 0f || x.w != 0f); if (wide) m.SetUVs(channel, v); else m.SetUVs(channel, v.ConvertAll(x => new Vector2(x.x, x.y))); }
    }
}
