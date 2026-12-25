using System;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// The simulation's ground damage map on the graphics card: slice 0 a window of full detail that wraps round the camera, slice 1 the whole map at a quarter of the detail. Both are kept in tiles of 64 cells, and only
    /// tiles that changed or came into the window are sent. The simulation's map is 16 MB; this is 2.
    /// </summary>
    sealed class DamageSheets
    {
        const int Tile = 64, Size = 512, Across = Size / Tile, Fold = 4, Small = Tile / Fold;
        readonly GroundDamageMap _map; readonly int _tilesX, _tilesZ; readonly bool[] _nearDue, _farDue; readonly int[] _holds = new int[Across * Across]; int _due, _cursor;
        Texture2DArray _sheets; Texture2D _nearTile, _farTile; readonly Color32[] _nearPx = new Color32[Tile * Tile], _farPx = new Color32[Small * Small];
        static readonly float[] Sin = new float[256], Cos = new float[256];
        static DamageSheets() { for (int i = 0; i < 256; i++) { Sin[i] = Mathf.Sin(i * Mathf.PI * 2f / 256f); Cos[i] = Mathf.Cos(i * Mathf.PI * 2f / 256f); } }
        /// <summary>Tiles sent since the start.</summary>
        public int Sent { get; private set; }

        public DamageSheets(GroundDamageMap map)
        {
            _map = map; _tilesX = (map.Width + Tile - 1) / Tile; _tilesZ = (map.Height + Tile - 1) / Tile; _nearDue = new bool[_tilesX * _tilesZ]; _farDue = new bool[_tilesX * _tilesZ]; for (int i = 0; i < _holds.Length; i++) _holds[i] = -1;
            _sheets = new Texture2DArray(Size, Size, 2, TextureFormat.RGBA32, false, true) { name = "ground damage", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 1 }; var clear = new Color32[Size * Size]; _sheets.SetPixels32(clear, 0); _sheets.SetPixels32(clear, 1); _sheets.Apply(false, true);
            _nearTile = new Texture2D(Tile, Tile, TextureFormat.RGBA32, false, true) { name = "damage tile" }; _farTile = new Texture2D(Small, Small, TextureFormat.RGBA32, false, true) { name = "damage tile" };
            Mark(0, 0, map.Width - 1, map.Height - 1); Shader.SetGlobalTexture(PsGlobals.DamageTex, _sheets); float w = Size * map.CellSize; Shader.SetGlobalVector(PsGlobals.DamageRect, new Vector4(1f / w, 1f / w, -map.Area.MinX / w, -map.Area.MinZ / w)); Shader.SetGlobalVector(PsGlobals.DamageWindow, new Vector4(0f, 0f, -1f, 0f));
        }

        void Mark(int x0, int z0, int x1, int z1)
        {
            x0 = Mathf.Clamp(x0 / Tile, 0, _tilesX - 1); x1 = Mathf.Clamp(x1 / Tile, 0, _tilesX - 1); z0 = Mathf.Clamp(z0 / Tile, 0, _tilesZ - 1); z1 = Mathf.Clamp(z1 / Tile, 0, _tilesZ - 1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { int t = z * _tilesX + x; if (!_nearDue[t]) { _nearDue[t] = true; _due++; } if (!_farDue[t]) { _farDue[t] = true; _due++; } }
        }

        /// <summary>Takes over what changed and sends up to that many tiles, those near the camera first.</summary>
        public void Update(float x, float z, int tiles)
        {
            if (_map.HasDirty) { Mark(_map.DirtyMinX, _map.DirtyMinZ, _map.DirtyMaxX, _map.DirtyMaxZ); _map.ClearDirty(); }
            // The window is the 8 x 8 tiles round the camera; each tile has one place in the texture it always goes to.
            int cx = Mathf.RoundToInt((x - _map.Area.MinX) / _map.CellSize / Tile), cz = Mathf.RoundToInt((z - _map.Area.MinZ) / _map.CellSize / Tile), missing = 0;
            for (int j = cz - Across / 2; j < cz + Across / 2; j++) for (int i = cx - Across / 2; i < cx + Across / 2; i++)
            {
                int place = Mod(j) * Across + Mod(i), id = i < 0 || j < 0 || i >= _tilesX || j >= _tilesZ ? -2 : j * _tilesX + i; if (id == _holds[place] && (id < 0 || !_nearDue[id])) continue; if (tiles <= 0) { missing++; continue; }
                SendNear(i, j, id); if (id >= 0 && _nearDue[id]) { _nearDue[id] = false; _due--; } _holds[place] = id; tiles--;
            }
            for (int k = 0; k < _farDue.Length && tiles > 0 && _due > 0; k++) { _cursor = (_cursor + 1) % _farDue.Length; if (!_farDue[_cursor]) continue; SendFar(_cursor % _tilesX, _cursor / _tilesX); _farDue[_cursor] = false; _due--; tiles--; }
            float half = Across / 2 * Tile * _map.CellSize, mx = _map.Area.MinX + cx * Tile * _map.CellSize, mz = _map.Area.MinZ + cz * Tile * _map.CellSize; Shader.SetGlobalVector(PsGlobals.DamageWindow, new Vector4(mx, mz, missing == 0 ? half : 0f, 1f / Fold));
        }
        static int Mod(int v) => (v % Across + Across) % Across;

        void SendNear(int tx, int tz, int id)
        {
            byte[] d = _map.Data; for (int j = 0; j < Tile; j++) for (int i = 0; i < Tile; i++) { int x = tx * Tile + i, z = tz * Tile + j; if (id < 0 || x >= _map.Width || z >= _map.Height) { _nearPx[j * Tile + i] = default; continue; } int o = (z * _map.Width + x) * 4; _nearPx[j * Tile + i] = new Color32(d[o], d[o + 1], d[o + 2], d[o + 3]); }
            _nearTile.SetPixels32(_nearPx); _nearTile.Apply(false, false); Graphics.CopyTexture(_nearTile, 0, 0, 0, 0, Tile, Tile, _sheets, 0, 0, Mod(tx) * Tile, Mod(tz) * Tile); Sent++;
        }
        void SendFar(int tx, int tz)
        {
            if ((tx + 1) * Small > Size || (tz + 1) * Small > Size) return; byte[] d = _map.Data;
            for (int j = 0; j < Small; j++) for (int i = 0; i < Small; i++)
            {
                int lodge = 0, scour = 0, burn = 0; float e = 0f, n = 0f;
                for (int k = 0; k < Fold; k++) for (int m = 0; m < Fold; m++) { int x = (tx * Small + i) * Fold + m, z = (tz * Small + j) * Fold + k; if (x >= _map.Width || z >= _map.Height) continue; int o = (z * _map.Width + x) * 4; lodge += d[o]; scour += d[o + 2]; burn += d[o + 3]; e += Sin[d[o + 1]] * d[o]; n += Cos[d[o + 1]] * d[o]; }
                float turn = lodge > 0 ? Mathf.Atan2(e, n) / (Mathf.PI * 2f) : 0f; _farPx[j * Small + i] = new Color32((byte)(lodge / 16), (byte)((int)(Mathf.Repeat(turn, 1f) * 256f) & 255), (byte)(scour / 16), (byte)(burn / 16));
            }
            _farTile.SetPixels32(_farPx); _farTile.Apply(false, false); Graphics.CopyTexture(_farTile, 0, 0, 0, 0, Small, Small, _sheets, 1, 0, tx * Small, tz * Small); Sent++;
        }
        public void Release() { if (_sheets != null) UnityEngine.Object.Destroy(_sheets); if (_nearTile != null) UnityEngine.Object.Destroy(_nearTile); if (_farTile != null) UnityEngine.Object.Destroy(_farTile); _sheets = null; }
        public long Bytes => Size * Size * 8L;
    }
}
