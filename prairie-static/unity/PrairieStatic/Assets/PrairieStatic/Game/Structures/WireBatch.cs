using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Many lines in one draw call: conductors, guys, far poles. The mesh only says which line a vertex belongs to and how far along; where the line is
    /// comes from a small float texture, so a swinging span costs four texels and no mesh work. See Shaders/WireStrip.shader for the layout.
    /// </summary>
    internal sealed class WireBatch
    {
        public const int Columns = 256, Nodes = 32;
        /// <summary>Colours the shader knows by number. Arc gives off light; more than 8 is brighter.</summary>
        public const float Aluminium = 0f, Timber = 1f, Rust = 2f, Black = 3f, Yellow = 4f, Paint = 5f, Straw = 6f, White = 7f, Arc = 8f;
        static readonly int WireTex = Shader.PropertyToID("_WireTex"), WirePathTex = Shader.PropertyToID("_WirePathTex");

        readonly Vector4[] _records, _nodes; readonly int[] _segments; readonly int _capacity, _rows; int _count, _rowCount;
        Texture2D _tex, _paths; Mesh _mesh; Material _material; RenderParams _params; bool _dirty = true, _pathsDirty = true;

        /// <summary>capacity: lines. rows: broken wires that can be shown at once, 32 nodes each.</summary>
        public WireBatch(int capacity, int rows)
        {
            _capacity = (Mathf.Max(1, capacity) + Columns - 1) / Columns * Columns; _rows = Mathf.Max(1, rows); _records = new Vector4[_capacity * 4]; _nodes = new Vector4[_rows * Nodes]; _segments = new int[_capacity];
        }

        public int Count => _count;
        /// <summary>Reserves a line drawn with this many straight pieces. It stays hidden until Set.</summary>
        public int Add(int segments) { if (_count >= _capacity) return -1; _segments[_count] = Mathf.Clamp(segments, 1, Nodes - 1); return _count++; }
        /// <summary>Reserves a row of nodes for Follow, or -1 when they are all in use.</summary>
        public int AddRow() => _rowCount < _rows ? _rowCount++ : -1;

        /// <summary>A parabola from a to b whose middle hangs away from the chord by hang. visibility below 1 keeps thin lines darker than their width deserves.</summary>
        public void Set(int id, Vector3 a, float radiusA, Vector3 b, float radiusB, Vector3 hang, float tint, float visibility = 1f, bool standsIn = false)
        {
            if (id < 0) return; int k = id * 4; _records[k] = new Vector4(a.x, a.y, a.z, radiusA); _records[k + 1] = new Vector4(b.x, b.y, b.z, radiusB); _records[k + 2] = new Vector4(hang.x, hang.y, hang.z, 1f);
            _records[k + 3] = new Vector4(tint, visibility, standsIn ? 1f : 0f, 0f); _dirty = true;
        }
        /// <summary>Only the moving part of a line that is already set.</summary>
        public void Hang(int id, Vector3 hang) { if (id < 0) return; int k = id * 4 + 2; _records[k].x = hang.x; _records[k].y = hang.y; _records[k].z = hang.z; _dirty = true; }
        public void Ends(int id, Vector3 a, Vector3 b) { if (id < 0) return; int k = id * 4; _records[k].x = a.x; _records[k].y = a.y; _records[k].z = a.z; k++; _records[k].x = b.x; _records[k].y = b.y; _records[k].z = b.z; _dirty = true; }
        /// <summary>Draws the line through a row of nodes instead.</summary>
        public void Follow(int id, int row, float radius, float tint, float visibility = 1f)
        {
            if (id < 0 || row < 0) return; int k = id * 4; _records[k].w = _records[k + 1].w = radius; _records[k + 2] = new Vector4(0f, 0f, 0f, 2f); _records[k + 3] = new Vector4(tint, visibility, 0f, row); _dirty = true;
        }
        public void Node(int row, int i, Vector3 p, float show = 1f) { _nodes[row * Nodes + i] = new Vector4(p.x, p.y, p.z, show); _pathsDirty = true; }
        public void Hide(int id) { if (id < 0 || _records[id * 4 + 2].w == 0f) return; _records[id * 4 + 2].w = 0f; _dirty = true; }
        public Vector3 A(int id) => _records[id * 4]; public Vector3 B(int id) => _records[id * 4 + 1]; public Vector3 HangOf(int id) => _records[id * 4 + 2];
        public int Triangles { get { int n = 0; for (int i = 0; i < _count; i++) n += _segments[i] * 2; return n; } }

        /// <summary>Creates the mesh, textures and material. Call once after the last Add.</summary>
        public void Finish(string name)
        {
            int verts = 0; for (int i = 0; i < _count; i++) verts += (_segments[i] + 1) * 2; var pos = new Vector3[verts]; var uv = new Vector2[verts]; var uv2 = new Vector2[verts]; var tris = new int[Triangles * 3]; int v = 0, q = 0;
            for (int i = 0; i < _count; i++)
            {
                int n = _segments[i]; for (int s = 0; s <= n; s++) { float t = (float)s / n; uv[v] = new Vector2(-1f, t); uv2[v++] = new Vector2(i, 0f); uv[v] = new Vector2(1f, t); uv2[v++] = new Vector2(i, 0f); }
                int f = v - (n + 1) * 2; for (int s = 0; s < n; s++, f += 2) { tris[q++] = f; tris[q++] = f + 2; tris[q++] = f + 1; tris[q++] = f + 1; tris[q++] = f + 2; tris[q++] = f + 3; }
            }
            var huge = new Bounds(Vector3.zero, new Vector3(4e4f, 4e4f, 4e4f)); _mesh = new Mesh { name = name, indexFormat = verts > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _mesh.SetVertices(pos); _mesh.SetUVs(0, uv); _mesh.SetUVs(1, uv2); if (tris.Length > 0) _mesh.SetTriangles(tris, 0); _mesh.bounds = huge;
            _tex = Floats(name, Columns * 4, _capacity / Columns); _paths = Floats(name + " paths", Nodes, _rows); _material = WireMaterial(name); _material.SetTexture(WireTex, _tex); _material.SetTexture(WirePathTex, _paths);
            _params = new RenderParams(_material) { worldBounds = huge, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }; _dirty = _pathsDirty = true;
        }
        public static Material WireMaterial(string name) { Shader s = Shader.Find("PrairieStatic/WireStrip"); if (s == null) { Debug.LogError("Shader PrairieStatic/WireStrip is missing"); s = Shader.Find("PrairieStatic/Lit"); } return new Material(s) { name = name }; }
        static Texture2D Floats(string name, int w, int h) => new Texture2D(w, h, TextureFormat.RGBAFloat, false, true) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };

        public void Draw()
        {
            if (_mesh == null || _count == 0) return;
            if (_dirty) { _tex.SetPixelData(_records, 0); _tex.Apply(false, false); _dirty = false; }
            if (_pathsDirty) { _paths.SetPixelData(_nodes, 0); _paths.Apply(false, false); _pathsDirty = false; }
            Graphics.RenderMesh(_params, _mesh, 0, Matrix4x4.identity);
        }
        public void Destroy() { Object.Destroy(_mesh); Object.Destroy(_tex); Object.Destroy(_paths); Object.Destroy(_material); _mesh = null; }
    }
}
