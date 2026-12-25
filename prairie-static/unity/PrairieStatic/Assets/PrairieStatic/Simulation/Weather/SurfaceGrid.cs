using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Roughness, exposure and erodibility of the ground, averaged onto a coarse grid at start-up. Two reasons: wind adjusts to a new surface over a hundred metres or
    /// so and must not jump at a field edge, and SampleWind cannot afford to ask the terrain a hundred thousand times a second.
    /// </summary>
    internal sealed class SurfaceGrid
    {
        const float OpenRoughness = 0.05f; const int MaxCells = 224;
        readonly float _minX, _minZ, _inv, _limX, _limZ; readonly int _w, _h; /// <summary>1/z0, 1/ln(1 + 60 m / z0) and shelter, interleaved so one sample touches two short runs of memory.</summary>
        readonly float[] _v, _erodible;

        public SurfaceGrid(ITerrain terrain, DistrictDef district)
        {
            _w = _h = 2; _inv = 1e-6f; _v = new float[12]; for (int i = 0; i < 4; i++) Put(i, OpenRoughness, 1f); _erodible = new float[4]; _limX = _limZ = 0.999f;
            Rect2 b = district != null ? district.Bounds : default; if (terrain == null || !(b.Width > 1f) || !(b.Depth > 1f)) return;
            float size = MathF.Max(40f, MathF.Max(b.Width, b.Depth) / (MaxCells - 2)); _w = (int)MathF.Ceiling(b.Width / size) + 2; _h = (int)MathF.Ceiling(b.Depth / size) + 2; _minX = b.MinX; _minZ = b.MinZ; _inv = 1f / size; _limX = _w - 1.001f; _limZ = _h - 1.001f; _v = new float[_w * _h * 3]; _erodible = new float[_w * _h];
            for (int j = 0; j < _h; j++) for (int i = 0; i < _w; i++)
            {
                float x = _minX + i * size, z = _minZ + j * size, q = 0.25f * size, log = 0f, open = 0f, loose = 0f;
                for (int k = 0; k < 4; k++) { float px = x + ((k & 1) == 0 ? -q : q), pz = z + ((k & 2) == 0 ? -q : q); log += MathF.Log(MathX.Clamp(terrain.Roughness(px, pz), 1e-4f, 2f)); open += MathX.Clamp(terrain.Exposure(px, pz), 0f, 1.2f); loose += Erodibility(terrain.Surface(px, pz)); }
                float z0 = MathF.Exp(log * 0.25f); Put(j * _w + i, z0 > 0f ? z0 : OpenRoughness, 0.68f + 0.32f * MathF.Min(1f, open * 0.25f)); _erodible[j * _w + i] = loose * 0.25f;
            }
        }

        void Put(int cell, float z0, float shelter) { _v[cell * 3] = 1f / z0; _v[cell * 3 + 1] = 1f / MathF.Log(1f + EnvironmentProfile.SurfaceLayer / z0); _v[cell * 3 + 2] = shelter; }

        /// <summary>1/z0 (1/m), 1/ln(1 + 60/z0) and the fraction of open-ground wind left at the surface by local shelter.</summary>
        public void Sample(float x, float z, out float invZ0, out float invLog, out float shelter)
        {
            float fx = (x - _minX) * _inv, fz = (z - _minZ) * _inv; fx = fx > 0f ? (fx < _limX ? fx : _limX) : 0f; fz = fz > 0f ? (fz < _limZ ? fz : _limZ) : 0f; int i = (int)fx, j = (int)fz, k = (j * _w + i) * 3, m = k + _w * 3; fx -= i; fz -= j;
            float w3 = fx * fz, w1 = fx - w3, w2 = fz - w3, w0 = 1f - fx - w2; float[] v = _v; invZ0 = v[k] * w0 + v[k + 3] * w1 + v[m] * w2 + v[m + 3] * w3; invLog = v[k + 1] * w0 + v[k + 4] * w1 + v[m + 1] * w2 + v[m + 4] * w3; shelter = v[k + 2] * w0 + v[k + 5] * w1 + v[m + 2] * w2 + v[m + 5] * w3;
        }
        /// <summary>0..1 how readily dry ground here blows: bare tilled soil 1, growing crops and pavement almost nothing.</summary>
        public float Erodible(float x, float z)
        {
            float fx = (x - _minX) * _inv, fz = (z - _minZ) * _inv; if (!(fx > 0f) || !(fz > 0f) || fx > _limX || fz > _limZ) return 0f; int i = (int)fx, j = (int)fz, k = j * _w + i; fx -= i; fz -= j;
            float a = _erodible[k] + (_erodible[k + 1] - _erodible[k]) * fx, b = _erodible[k + _w] + (_erodible[k + _w + 1] - _erodible[k + _w]) * fx; return a + (b - a) * fz;
        }
        static float Erodibility(SurfaceType s) => s switch { SurfaceType.Dirt => 1f, SurfaceType.Clay => 0.7f, SurfaceType.Stubble => 0.4f, SurfaceType.Gravel => 0.35f, SurfaceType.Wheat => 0.04f, SurfaceType.Grass => 0.03f, _ => 0f };
    }
}
