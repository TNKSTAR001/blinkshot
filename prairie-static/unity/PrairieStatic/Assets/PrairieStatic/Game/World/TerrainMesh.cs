using System;
using System.Collections.Generic;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// The land as squares of 16 x 16 cells, one mesh drawn many times. Cells are 1 m wide round the camera and double with distance; the vertex shader takes heights from the
    /// textures of GroundMaps and slides every second vertex onto its neighbour before a square is replaced by one of twice the size, so nothing cracks and nothing pops.
    /// </summary>
    sealed class TerrainMesh
    {
        const int Quads = 16, Levels = 6, Block = 128;
        /// <summary>How far cells of 1 m reach. Cells of 2 m reach twice as far, and so on.</summary>
        readonly float _first;
        static readonly int Eye = Shader.PropertyToID("_Eye"), Reach = Shader.PropertyToID("_Reach");

        readonly GroundMaps _maps; readonly Mesh _patch; readonly Material _near, _far; readonly Matrix4x4[] _nearAt = new Matrix4x4[512], _farAt = new Matrix4x4[512]; int _nearCount, _farCount;
        readonly float[] _low, _high; readonly int _bx, _bz; readonly Plane4 _view = new Plane4(); Vector3 _eye; float _up;

        public Material Near => _near; public Material Far => _far; public int Triangles => (_nearCount + _farCount) * Quads * Quads * 2; public int Patches => _nearCount + _farCount; public int Draws => (_nearCount > 0 ? 1 : 0) + (_farCount > 0 ? 1 : 0);

        public TerrainMesh(GroundMaps maps, GroundLayers layers, float first)
        {
            _maps = maps; _first = first; _patch = Patch(); _near = new Material(Shader.Find("PrairieStatic/Terrain")) { name = "land", enableInstancing = true }; _far = new Material(_near.shader) { name = "land far", enableInstancing = true }; _far.EnableKeyword("PS_FAR_LAND"); layers.Bind(_near); layers.Bind(_far);
            // Lowest and highest ground per 128 m block, for culling.
            Rect2 a = maps.Area; _bx = (int)(a.Width / Block); _bz = (int)(a.Depth / Block); _low = new float[_bx * _bz]; _high = new float[_bx * _bz]; int n = (int)(Block / GroundMaps.Step);
            for (int j = 0; j < _bz; j++) for (int i = 0; i < _bx; i++) { float lo = float.MaxValue, hi = float.MinValue; for (int z = 0; z <= n; z++) for (int x = 0; x <= n; x++) { float h = maps.Elevation[(j * n + z) * maps.Nx + i * n + x]; lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h); } _low[j * _bx + i] = lo - 1.5f; _high[j * _bx + i] = hi + 1.5f; }
        }

        static Mesh Patch()
        {
            var p = new Vector3[(Quads + 1) * (Quads + 1)]; var t = new int[Quads * Quads * 6]; int k = 0; for (int z = 0; z <= Quads; z++) for (int x = 0; x <= Quads; x++) p[z * (Quads + 1) + x] = new Vector3(x, 0f, z);
            for (int z = 0; z < Quads; z++) for (int x = 0; x < Quads; x++) { int a = z * (Quads + 1) + x, b = a + Quads + 1; t[k++] = a; t[k++] = b; t[k++] = b + 1; t[k++] = a; t[k++] = b + 1; t[k++] = a + 1; }
            var m = new Mesh { name = "land square", vertices = p, triangles = t, bounds = new Bounds(new Vector3(Quads / 2, 0f, Quads / 2), new Vector3(Quads, 60f, Quads)) }; m.UploadMeshData(true); return m;
        }

        /// <summary>Chooses the squares for this camera and draws them.</summary>
        /// <param name="crops">x y distances over which plants give way to the land shader drawing the crop, z w the same for grass.</param>
        public void Draw(Vector3 eye, Quaternion look, float fov, float aspect, Vector4 crops)
        {
            _eye = eye; _up = Mathf.Max(0.5f, eye.y - _maps.Lattice(eye.x, eye.z)); _view.Set(eye, look, fov, aspect); _nearCount = _farCount = 0; Rect2 a = _maps.Area; int size = Quads << Levels - 1, nx = (int)(a.Width / size), nz = (int)(a.Depth / size);
            // Rings of squares outward from the camera, so near ground hides far ground.
            int cx = Mathf.Clamp((int)((eye.x - a.MinX) / size), 0, nx - 1), cz = Mathf.Clamp((int)((eye.z - a.MinZ) / size), 0, nz - 1), rings = Math.Max(Math.Max(cx, nx - 1 - cx), Math.Max(cz, nz - 1 - cz));
            for (int r = 0; r <= rings; r++) for (int j = cz - r; j <= cz + r; j++) for (int i = cx - r; i <= cx + r; i++) { if (Math.Max(Math.Abs(i - cx), Math.Abs(j - cz)) != r || i < 0 || j < 0 || i >= nx || j >= nz) continue; Visit(a.MinX + i * size, a.MinZ + j * size, Levels - 1); }
            var e = new Vector4(eye.x, _up, eye.z, _first); _near.SetVector(Eye, e); _far.SetVector(Eye, e); _near.SetVector(Reach, crops); _far.SetVector(Reach, crops);
            var bounds = new Bounds(new Vector3(a.Center.X, 0f, a.Center.Y), new Vector3(a.Width, 80f, a.Depth));
            if (_nearCount > 0) Graphics.RenderMeshInstanced(new RenderParams(_near) { worldBounds = bounds, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off }, _patch, 0, _nearAt, _nearCount);
            if (_farCount > 0) Graphics.RenderMeshInstanced(new RenderParams(_far) { worldBounds = bounds, receiveShadows = false, shadowCastingMode = ShadowCastingMode.Off }, _patch, 0, _farAt, _farCount);
        }

        void Visit(float x, float z, int level)
        {
            float cell = 1 << level, size = Quads * cell; Range(x, z, size, out float lo, out float hi); if (!_view.Sees(x, lo, z, x + size, hi, z + size)) return;
            float dx = Mathf.Max(0f, Mathf.Max(x - _eye.x, _eye.x - x - size)), dz = Mathf.Max(0f, Mathf.Max(z - _eye.z, _eye.z - z - size)), d = Mathf.Sqrt(dx * dx + dz * dz + _up * _up);
            if (level > 0 && d < _first * cell * 0.5f)
            {
                float h = size * 0.5f; bool east = _eye.x > x + h, north = _eye.z > z + h; float x0 = east ? x + h : x, x1 = east ? x : x + h, z0 = north ? z + h : z, z1 = north ? z : z + h;
                Visit(x0, z0, level - 1); if (Mathf.Abs(_eye.x - x - h) < Mathf.Abs(_eye.z - z - h)) { Visit(x1, z0, level - 1); Visit(x0, z1, level - 1); } else { Visit(x0, z1, level - 1); Visit(x1, z0, level - 1); } Visit(x1, z1, level - 1); return;
            }
            var m = new Matrix4x4(new Vector4(cell, 0f, 0f, 0f), new Vector4(0f, 1f, 0f, 0f), new Vector4(0f, 0f, cell, 0f), new Vector4(x, 0f, z, 1f)); if (level < 3) { if (_nearCount < _nearAt.Length) _nearAt[_nearCount++] = m; } else if (_farCount < _farAt.Length) _farAt[_farCount++] = m;
        }

        void Range(float x, float z, float size, out float lo, out float hi)
        {
            int i0 = Mathf.Clamp((int)((x - _maps.Area.MinX) / Block), 0, _bx - 1), i1 = Mathf.Clamp((int)((x + size - 0.5f - _maps.Area.MinX) / Block), i0, _bx - 1), j0 = Mathf.Clamp((int)((z - _maps.Area.MinZ) / Block), 0, _bz - 1), j1 = Mathf.Clamp((int)((z + size - 0.5f - _maps.Area.MinZ) / Block), j0, _bz - 1);
            lo = float.MaxValue; hi = float.MinValue; for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) { lo = Mathf.Min(lo, _low[j * _bx + i]); hi = Mathf.Max(hi, _high[j * _bx + i]); }
        }

        public void Release() { foreach (UnityEngine.Object o in new UnityEngine.Object[] { _patch, _near, _far }) if (o != null) UnityEngine.Object.Destroy(o); }

        /// <summary>The four sides of the view.</summary>
        internal sealed class Plane4
        {
            readonly Vector3[] _n = new Vector3[5]; Vector3 _eye;
            public void Set(Vector3 eye, Quaternion look, float fov, float aspect)
            {
                _eye = eye; float v = Mathf.Tan(Mathf.Clamp(fov, 1f, 170f) * 0.5f * Mathf.Deg2Rad) * 1.04f, h = v * aspect; Vector3 f = look * Vector3.forward, r = look * Vector3.right, u = look * Vector3.up;
                _n[0] = f * h + r; _n[1] = f * h - r; _n[2] = f * v + u; _n[3] = f * v - u; _n[4] = f;
            }
            public bool Sees(float x0, float y0, float z0, float x1, float y1, float z1)
            {
                for (int i = 0; i < 5; i++) { Vector3 n = _n[i]; float x = (n.x > 0f ? x1 : x0) - _eye.x, y = (n.y > 0f ? y1 : y0) - _eye.y, z = (n.z > 0f ? z1 : z0) - _eye.z; if (n.x * x + n.y * y + n.z * z < 0f) return false; }
                return true;
            }
        }
    }
}
