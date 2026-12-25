using System;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;
using Land = PrairieStatic.Sim.Terrain;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// The ground round the camera at 1 m: height, slopes and what it is made of. Texel (x mod 512, z mod 512) holds the spot (x, z), so texels never move; when the camera does,
    /// strips are added in front of it and forgotten behind. After a jump the window grows again from the new place while the 8 m lattice stands in.
    /// </summary>
    public sealed class GroundWindow
    {
        const int Size = GroundMaps.Window, Mask = Size - 1, Strip = 8, Half = Size / 2 - 2; const int FirstSize = 48;

        readonly ITerrain _terrain; readonly Land _land; readonly RoadNet _roads; readonly float[] _height = new float[Size * Size]; readonly byte[] _low = new byte[Size * Size]; readonly Color32[] _kind = new Color32[Size * Size];
        Texture2D _shape, _made, _shapeRow, _shapeColumn, _madeRow, _madeColumn; readonly ushort[] _shapeBuffer = new ushort[Size * Strip * 4]; readonly Color32[] _madeBuffer = new Color32[Size * Strip];
        int _x0, _z0, _x1, _z1; bool _any;   // spots that are filled: x0 <= x < x1
        /// <summary>Spots looked up since the start, for the cost report.</summary>
        public long Looked { get; private set; }

        public GroundWindow(ITerrain terrain, RoadNet roads)
        {
            _terrain = terrain; _land = terrain as Land; _roads = roads;
            _shape = Make("land near", Size, Size, TextureFormat.RGBAHalf, TextureWrapMode.Repeat); _made = Make("land near kind", Size, Size, TextureFormat.RGBA32, TextureWrapMode.Repeat);
            _shapeRow = Make("strip", Size, Strip, TextureFormat.RGBAHalf, TextureWrapMode.Clamp); _shapeColumn = Make("strip", Strip, Size, TextureFormat.RGBAHalf, TextureWrapMode.Clamp); _madeRow = Make("strip", Size, Strip, TextureFormat.RGBA32, TextureWrapMode.Clamp); _madeColumn = Make("strip", Strip, Size, TextureFormat.RGBA32, TextureWrapMode.Clamp);
            Shader.SetGlobalTexture(PsGlobals.LandNearTex, _shape); Shader.SetGlobalTexture(PsGlobals.LandKindTex, _made); Shader.SetGlobalVector(PsGlobals.LandNearRect, new Vector4(0f, 0f, -1f, 1f / Size));
        }
        static Texture2D Make(string name, int w, int h, TextureFormat f, TextureWrapMode wrap) { var t = new Texture2D(w, h, f, false, true) { name = name, wrapMode = wrap, filterMode = FilterMode.Bilinear, anisoLevel = 1 }; t.Apply(false, false); return t; }

        /// <summary>Follows the camera. budget = spots that may be looked up now; one spot costs about a third of a microsecond.</summary>
        public void Follow(float x, float z, int budget)
        {
            int cx = Mathf.RoundToInt(x), cz = Mathf.RoundToInt(z), tx0 = cx - Half, tz0 = cz - Half, tx1 = cx + Half, tz1 = cz + Half;
            // Keep what is still inside the new window.
            if (_any) { _x0 = Math.Max(_x0, tx0); _z0 = Math.Max(_z0, tz0); _x1 = Math.Min(_x1, tx1); _z1 = Math.Min(_z1, tz1); if (cx - _x0 < 8 || _x1 - cx < 8 || cz - _z0 < 8 || _z1 - cz < 8) _any = false; }
            if (!_any) { const int r = FirstSize / 2; _x0 = cx - r; _x1 = cx - r; _z0 = cz - r; _z1 = cz + r; _any = true; while (_x1 < cx + r) { AddColumns(_x1, Strip); budget -= Strip * FirstSize; } }
            // Grow the side that is closest to the camera first; strips are at most 8 wide so each fits the staging texture.
            for (int guard = 0; guard < 256 && budget > 0; guard++)
            {
                int w = _x0 > tx0 ? cx - _x0 : int.MaxValue, e = _x1 < tx1 ? _x1 - cx : int.MaxValue, s = _z0 > tz0 ? cz - _z0 : int.MaxValue, n = _z1 < tz1 ? _z1 - cz : int.MaxValue, least = Math.Min(Math.Min(w, e), Math.Min(s, n)); if (least == int.MaxValue) break;
                if (least == w || least == e) { int depth = _z1 - _z0, k = Math.Max(1, Math.Min(Strip, budget / depth)); if (least == w) { k = Math.Min(k, _x0 - tx0); _x0 -= k; AddColumns(_x0, k, true); } else { k = Math.Min(k, tx1 - _x1); AddColumns(_x1, k); } budget -= k * depth; }
                else { int width = _x1 - _x0, k = Math.Max(1, Math.Min(Strip, budget / width)); if (least == s) { k = Math.Min(k, _z0 - tz0); _z0 -= k; AddRows(_z0, k, true); } else { k = Math.Min(k, tz1 - _z1); AddRows(_z1, k); } budget -= k * width; }
            }
            // The rim has slopes from one side only, so two spots less than what is filled.
            float reach = Mathf.Min(Mathf.Min(x - _x0, _x1 - 1 - x), Mathf.Min(z - _z0, _z1 - 1 - z)) - 2f; Shader.SetGlobalVector(PsGlobals.LandNearRect, new Vector4(x, z, Mathf.Max(0f, reach), 1f / Size));
        }

        void AddColumns(int x, int count, bool before = false)
        {
            if (!before) _x1 = x + count; for (int z = _z0; z < _z1; z++) for (int i = 0; i < count; i++) LookUp(x + i, z);
            // The neighbours that had no one on this side get their slopes put right as well.
            SendColumns(x, count); if (before) SendColumns(x + count, 1); else if (x > _x0) SendColumns(x - 1, 1);
        }
        void AddRows(int z, int count, bool before = false)
        {
            if (!before) _z1 = z + count; for (int j = 0; j < count; j++) for (int x = _x0; x < _x1; x++) LookUp(x, z + j);
            SendRows(z, count); if (before) SendRows(z + count, 1); else if (z > _z0) SendRows(z - 1, 1);
        }

        void LookUp(int x, int z)
        {
            int o = (z & Mask) * Size + (x & Mask); GroundMaps.Look(_land, _terrain, x, z, out float h, out Color32 kind); _height[o] = h; _kind[o] = kind; float inside = _roads.Inside(x, z); _low[o] = (byte)(inside > 0f ? 255 : 0); Looked++;
        }

        void Shape(int x, int z, int at)
        {
            int o = (z & Mask) * Size + (x & Mask); float w = x > _x0 ? _height[(z & Mask) * Size + (x - 1 & Mask)] : _height[o], e = x < _x1 - 1 ? _height[(z & Mask) * Size + (x + 1 & Mask)] : _height[o], s = z > _z0 ? _height[(z - 1 & Mask) * Size + (x & Mask)] : _height[o], n = z < _z1 - 1 ? _height[(z + 1 & Mask) * Size + (x & Mask)] : _height[o];
            _shapeBuffer[at * 4] = Mathf.FloatToHalf(_height[o]); _shapeBuffer[at * 4 + 1] = Mathf.FloatToHalf((e - w) * 0.5f); _shapeBuffer[at * 4 + 2] = Mathf.FloatToHalf((n - s) * 0.5f); _shapeBuffer[at * 4 + 3] = Mathf.FloatToHalf(_low[o] != 0 ? GroundMaps.UnderRoad : 0f); _madeBuffer[at] = _kind[o];
        }
        void SendColumns(int x, int count)
        {
            // Two pieces where the window wraps, in either direction.
            for (int done = 0; done < count;)
            {
                int to = x + done & Mask, k = Math.Min(count - done, Size - to); for (int z = _z0; z < _z1; z++) for (int i = 0; i < k; i++) Shape(x + done + i, z, (z & Mask) * Strip + i);
                _shapeColumn.SetPixelData(_shapeBuffer, 0); _shapeColumn.Apply(false, false); _madeColumn.SetPixels32(_madeBuffer); _madeColumn.Apply(false, false);
                int a = _z0 & Mask, length = _z1 - _z0, first = Math.Min(length, Size - a); Copy(_shapeColumn, _madeColumn, 0, a, k, first, to, a); if (first < length) Copy(_shapeColumn, _madeColumn, 0, 0, k, length - first, to, 0); done += k;
            }
        }
        void SendRows(int z, int count)
        {
            for (int done = 0; done < count;)
            {
                int to = z + done & Mask, k = Math.Min(count - done, Size - to); for (int j = 0; j < k; j++) for (int x = _x0; x < _x1; x++) Shape(x, z + done + j, j * Size + (x & Mask));
                _shapeRow.SetPixelData(_shapeBuffer, 0); _shapeRow.Apply(false, false); _madeRow.SetPixels32(_madeBuffer); _madeRow.Apply(false, false);
                int a = _x0 & Mask, length = _x1 - _x0, first = Math.Min(length, Size - a); Copy(_shapeRow, _madeRow, a, 0, first, k, a, to); if (first < length) Copy(_shapeRow, _madeRow, 0, 0, length - first, k, 0, to); done += k;
            }
        }
        void Copy(Texture2D shape, Texture2D made, int sx, int sy, int w, int h, int dx, int dy) { Graphics.CopyTexture(shape, 0, 0, sx, sy, w, h, _shape, 0, 0, dx, dy); Graphics.CopyTexture(made, 0, 0, sx, sy, w, h, _made, 0, 0, dx, dy); }

        public void Release() { foreach (Texture2D t in new[] { _shape, _made, _shapeRow, _shapeColumn, _madeRow, _madeColumn }) if (t != null) UnityEngine.Object.Destroy(t); _shape = _made = null; }
        public long Bytes => Size * Size * 12L + Size * Strip * 24L;
    }
}
