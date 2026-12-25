using System;
using System.Collections.Generic;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// The wheat. Whole stems near the eye in four levels of detail, single heads above a sheet further out, and the sheet alone beyond. All of it is placed on grids fixed to the
    /// world and shaped in the vertex shader from the land, wind and damage textures; the processor only decides which squares are in the picture.
    /// </summary>
    sealed class CropField
    {
        const int SheetCells = 16; const float FinestTile = 8f, Span = 720f;
        readonly PlantLand _land; readonly List<PlantRing> _rings = new List<PlantRing>(); Mesh _sheet; Material _sheetMaterial; Matrix4x4[] _tiles = new Matrix4x4[512]; int _tileCount; int _levels; float _reach; Quality _quality;
        public int Triangles { get; private set; } public int Draws { get; private set; }

        public CropField(PlantLand land) { _land = land; }

        public IEnumerator<float> Build(Quality q)
        {
            const int wheat = 1 << (int)CropType.WinterWheat; const float tile = CropMeshes.Tile;
            Add("wheat heads", CropMeshes.Stalks("wheat 0", 0, 1, 1f), tile, wheat, CropMeshes.AwnFine); yield return 0.3f; Add("wheat stems", CropMeshes.Stalks("wheat 1", 1, 2, 1f), tile * 2f, wheat, CropMeshes.AwnPlain); yield return 0.5f;
            Add("wheat tufts", CropMeshes.Stalks("wheat 2", 2, 4, 0.42f), tile * 4f, wheat, CropMeshes.AwnPlain); yield return 0.65f; Add("wheat spindles", CropMeshes.Stalks("wheat 3", 3, 8, 0.16f), tile * 8f, wheat, CropMeshes.AwnPlain); yield return 0.8f;
            Add("wheat tips", CropMeshes.Stalks("wheat 4", 4, 16, 0.052f), tile * 16f, wheat, CropMeshes.AwnPlain); yield return 0.9f; Add("wheat tips far", CropMeshes.Stalks("wheat 5", 4, 32, 0.0065f), tile * 32f, wheat, CropMeshes.AwnPlain); yield return 0.95f;
            _sheet = CropMeshes.Sheet("wheat sheet", SheetCells); _sheetMaterial = Vegetation.NewMaterial("CropFar"); _sheetMaterial.SetFloat("_Cells", SheetCells); SetQuality(q); yield return 1f;
        }
        void Add(string name, Mesh mesh, float size, int mask, float awn)
        {
            Material m = Vegetation.NewMaterial("Crop"); m.SetFloat("_TileSize", CropMeshes.Tile); m.SetFloat("_FullHeight", CropMeshes.FullHeight); m.SetFloat("_AwnWidth", awn); _rings.Add(new PlantRing(name, mesh, m, size, 0f, 1f, mask, 1.15f));
        }

        public void SetQuality(Quality q)
        {
            _quality = q; float dense = Mathf.Sqrt(Mathf.Clamp(q.VegetationDensity, 0.3f, 1.5f)), a = 1.5f * dense, b = 4.2f * dense, c = Mathf.Max(b + 1f, q.CropNear * 0.33f), d = q.CropNear, f = q.CropMid, e = Mathf.Lerp(d, f, 0.27f);
            float[] at = { 0f, a, b, c, d, e, f }; for (int i = 0; i < _rings.Count; i++) _rings[i].SetRange(at[i], at[i + 1]);
            // Tiles are 8 m to this distance, 16 m to twice as far, and so on.
            _reach = 24f; _levels = 7;
        }

        public void Frame(in PlantView view, float lean)
        {
            Vector4 near = new Vector4(_quality.CropNear * 0.28f, _quality.CropNear * 0.85f, 0f, 0f); Shader.SetGlobalVector(PsGlobals.CropView, new Vector4(view.Pixel, 0.12f, 2.5f, _quality.CropNear)); Shader.SetGlobalVector(PsGlobals.CropSink, new Vector4(0f, 0.16f, 0.03f, _quality.CropMid)); Shader.SetGlobalVector(PsGlobals.CropNear, near);
            Triangles = Draws = 0; var everywhere = new Bounds(view.Eye, new Vector3(4f * Span, 2000f, 4f * Span));
            foreach (PlantRing r in _rings) { r.Gather(view, _land, 0.10f + 0.75f * lean); r.Draw(everywhere); Triangles += r.Triangles; Draws += r.Draws; }
            _tileCount = 0; float top = FinestTile * (1 << (_levels - 1)); int n = Mathf.CeilToInt(Span / top) + 1, cx = Mathf.FloorToInt(view.Eye.x / top), cz = Mathf.FloorToInt(view.Eye.z / top);
            for (int j = -n; j <= n; j++) for (int i = -n; i <= n; i++) Walk(view, (cx + i) * top, (cz + j) * top, top, _levels - 1);
            if (_tileCount > 0)
            {
                var rp = new RenderParams(_sheetMaterial) { worldBounds = everywhere, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
                for (int i = 0; i < _tileCount; i += PlantRing.PerDraw) { Graphics.RenderMeshInstanced(rp, _sheet, 0, _tiles, Math.Min(PlantRing.PerDraw, _tileCount - i), i); Draws++; }
            }
            Triangles += _tileCount * SheetCells * SheetCells * 2;
        }

        /// <summary>Quadtree over the sheet: a tile is split while it lies within the reach of the next finer level.</summary>
        void Walk(in PlantView view, float x, float z, float size, int level)
        {
            float dx = Math.Max(0f, Math.Max(x - view.Eye.x, view.Eye.x - x - size)), dz = Math.Max(0f, Math.Max(z - view.Eye.z, view.Eye.z - z - size)), d = Mathf.Sqrt(dx * dx + dz * dz); if (d > Span) return;
            Heights(x, z, size, out PlantLand.Square s); if ((s.Kinds & 1 << (int)CropType.WinterWheat) == 0) return;
            // Shadows of the stand reach ten metres into the picture from tiles beside it.
            float pad = d < _quality.ShadowDistance ? 11f : 1f; if (!view.Sees(x - pad, s.Low - 0.5f, z - pad, x + size + pad, s.High + 1.2f, z + size + pad)) return;
            if (level > 0 && d < _reach * (1 << (level - 1))) { float h = size * 0.5f; Walk(view, x, z, h, level - 1); Walk(view, x + h, z, h, level - 1); Walk(view, x, z + h, h, level - 1); Walk(view, x + h, z + h, h, level - 1); return; }
            if (_tileCount == _tiles.Length) Array.Resize(ref _tiles, _tiles.Length * 2); float reach = _reach * (1 << level); ref Matrix4x4 m = ref _tiles[_tileCount++]; m = default; m.m00 = size; m.m11 = reach * 0.98f; m.m22 = reach * 0.72f; m.m33 = 1f; m.m03 = x; m.m23 = z;
        }

        // What each tile holds never changes, so it is looked up once per tile and kept.
        readonly Dictionary<long, PlantLand.Square> _seen = new Dictionary<long, PlantLand.Square>(4096);
        void Heights(float x, float z, float size, out PlantLand.Square s)
        {
            long key = ((long)(int)Mathf.Round(x / FinestTile) << 36) ^ ((long)(int)Mathf.Round(z / FinestTile) << 8 & 0xFFFFFFF00L) ^ (long)Mathf.RoundToInt(size / FinestTile); if (_seen.TryGetValue(key, out s)) return; s = _land.Look(x, z, size); _seen[key] = s;
        }

        public void Release() { foreach (PlantRing r in _rings) r.Release(); _rings.Clear(); if (_sheet != null) UnityEngine.Object.Destroy(_sheet); if (_sheetMaterial != null) UnityEngine.Object.Destroy(_sheetMaterial); }
        public IReadOnlyList<PlantRing> Rings => _rings;
    }
}
