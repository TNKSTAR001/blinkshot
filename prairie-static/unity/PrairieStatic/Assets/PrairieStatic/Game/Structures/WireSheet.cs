using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Structures
{
    /// <summary>Lines that never move, written straight into a mesh for Shaders/WireStrip.shader: fence strands, far fence posts, chain link.</summary>
    internal sealed class WireSheet
    {
        readonly List<Vector3> _pos = new List<Vector3>(4096), _dir = new List<Vector3>(4096); readonly List<Vector2> _uv = new List<Vector2>(4096), _uv2 = new List<Vector2>(4096); readonly List<Color32> _col = new List<Color32>(4096); readonly List<int> _tri = new List<int>(8192);
        public int Triangles => _tri.Count / 3;
        public void Clear() { _pos.Clear(); _dir.Clear(); _uv.Clear(); _uv2.Clear(); _col.Clear(); _tri.Clear(); }
        static Color32 Pack(float tint, float visibility, bool standsIn, float strength) => new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(tint * 31.875f), 0, 255), (byte)(Mathf.Clamp01(visibility) * 255f), (byte)(standsIn ? 255 : 0), (byte)(Mathf.Clamp01(strength) * 255f));
        void Pair(Vector3 p, Vector3 d, float r, Color32 c) { _pos.Add(p); _pos.Add(p); _dir.Add(d); _dir.Add(d); _uv.Add(new Vector2(-1f, 0f)); _uv.Add(new Vector2(1f, 0f)); _uv2.Add(new Vector2(-1f, r)); _uv2.Add(new Vector2(-1f, r)); _col.Add(c); _col.Add(c); }
        void Join(int i) { _tri.Add(i); _tri.Add(i + 2); _tri.Add(i + 1); _tri.Add(i + 1); _tri.Add(i + 2); _tri.Add(i + 3); }

        public void Line(Vector3 p, Vector3 q, float rp, float rq, float tint, float visibility = 1f, bool standsIn = false, float strength = 1f)
        {
            Vector3 d = q - p; float l = d.magnitude; if (l < 1e-5f) return; d /= l; Color32 c = Pack(tint, visibility, standsIn, strength); int i = _pos.Count; Pair(p, d, rp, c); Pair(q, d, rq, c); Join(i);
        }
        /// <summary>One continuous strand through count points.</summary>
        public void Strand(Vector3[] p, int count, float radius, float tint, float visibility = 1f)
        {
            Color32 c = Pack(tint, visibility, false, 1f); int first = _pos.Count; for (int k = 0; k < count; k++) { Vector3 d = p[Mathf.Min(k + 1, count - 1)] - p[Mathf.Max(k - 1, 0)]; Pair(p[k], d.sqrMagnitude < 1e-10f ? Vector3.right : d.normalized, radius, c); if (k > 0) Join(first + (k - 1) * 2); }
        }
        /// <summary>Chain link between two uprights: a, b at the foot, c, d at the top of the same uprights.</summary>
        public void Fabric(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float along, float height)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized; Color32 k = Pack(0f, 1f, false, 1f); int i = _pos.Count; float w = Vector3.Distance(a, b); _pos.Add(a); _pos.Add(b); _pos.Add(c); _pos.Add(d); for (int j = 0; j < 4; j++) { _dir.Add(n); _uv2.Add(new Vector2(-2f, 0f)); _col.Add(k); }
            _uv.Add(new Vector2(along, 0f)); _uv.Add(new Vector2(along + w, 0f)); _uv.Add(new Vector2(along, height)); _uv.Add(new Vector2(along + w, height)); _tri.Add(i); _tri.Add(i + 2); _tri.Add(i + 1); _tri.Add(i + 1); _tri.Add(i + 2); _tri.Add(i + 3);
        }
        public Mesh Fill(Mesh m, string name)
        {
            if (m == null) m = new Mesh { name = name }; m.Clear(); m.indexFormat = _pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16; m.SetVertices(_pos); m.SetNormals(_dir); m.SetUVs(0, _uv); m.SetUVs(1, _uv2); m.SetColors(_col); m.SetTriangles(_tri, 0); m.RecalculateBounds(); Bounds b = m.bounds; b.Expand(1f); m.bounds = b; return m;
        }
    }
}
