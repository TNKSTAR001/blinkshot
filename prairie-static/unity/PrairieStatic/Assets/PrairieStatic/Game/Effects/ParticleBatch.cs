using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// One draw of many quads whose vertices are written afresh each frame. All four corners of a quad carry the same record and the vertex shader
    /// works out which corner it is from the vertex number, so the main thread only fills in what it knows and never touches a corner.
    /// </summary>
    public sealed class ParticleBatch<T> where T : struct
    {
        const MeshUpdateFlags Quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        readonly T[] _vertices; readonly Mesh _mesh; readonly Material _material; readonly int _capacity; int _count;

        public ParticleBatch(string name, int capacity, VertexAttributeDescriptor[] layout, Material material)
        {
            _capacity = Mathf.Max(1, capacity); _material = material; _vertices = new T[_capacity * 4]; _mesh = new Mesh { name = name, indexFormat = _capacity * 4 > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(_capacity * 4, layout); var index = new int[_capacity * 6];
            for (int i = 0, v = 0; i < index.Length; i += 6, v += 4) { index[i] = v; index[i + 1] = v + 2; index[i + 2] = v + 1; index[i + 3] = v + 1; index[i + 4] = v + 2; index[i + 5] = v + 3; }
            _mesh.SetVertexBufferData(_vertices, 0, 0, _vertices.Length, 0, Quick); _mesh.SetIndices(index, MeshTopology.Triangles, 0, false);
        }

        public Material Material => _material;
        public Mesh Mesh => _mesh;
        public int Count => _count;
        public int Capacity => _capacity;
        public T[] Vertices => _vertices;
        public void Clear() => _count = 0;

        /// <summary>Adds a quad. False when the batch is full; what comes last should therefore matter least.</summary>
        public bool Add(in T v)
        {
            if (_count >= _capacity) return false; int at = _count++ * 4; _vertices[at] = v; _vertices[at + 1] = v; _vertices[at + 2] = v; _vertices[at + 3] = v; return true;
        }

        public void Draw(Vector3 centre)
        {
            if (_count == 0) return; _mesh.SetVertexBufferData(_vertices, 0, 0, _count * 4, 0, Quick);
            // Everything here surrounds the camera, so a box that always passes culling is cheaper than an exact one.
            var box = new Bounds(centre, new Vector3(60000f, 30000f, 60000f)); _mesh.SetSubMesh(0, new SubMeshDescriptor(0, _count * 6) { bounds = box, firstVertex = 0, vertexCount = _count * 4 }, Quick); _mesh.bounds = box;
            var p = new RenderParams(_material) { worldBounds = box, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }; Graphics.RenderMesh(p, _mesh, 0, Matrix4x4.identity);
        }

        public void Destroy() { if (_mesh) Object.Destroy(_mesh); if (_material) Object.Destroy(_material); }
    }
}
