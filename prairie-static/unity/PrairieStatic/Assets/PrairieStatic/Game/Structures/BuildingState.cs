using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Where every piece of one building is and what has happened to it, as the texture that StructureLit.shader and StructureGlass.shader read. Moving,
    /// removing or soaking a piece changes four texels; the meshes stay untouched. Layout is described at the top of StructureLit.shader.
    /// </summary>
    public sealed class BuildingState
    {
        public const int Width = 256, Rows = 4, FarPaints = 32;
        public readonly Texture2D Texture; readonly Vector4[] _t; readonly int _height; bool _dirty = true;
        public BuildingState(int pieces, string name)
        {
            _height = Mathf.Max(1, (pieces + Width - 1) / Width) * Rows + 1; _t = new Vector4[Width * _height]; Texture = new Texture2D(Width, _height, TextureFormat.RGBAFloat, false, true) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < Width; i++) _t[(_height - 1) * Width + i] = Vector4.one;
        }
        static int At(int piece, int row) => ((piece >> 8) * Rows + row) * Width + (piece & 255);
        void Put(int at, Vector4 v) { ref Vector4 t = ref _t[at]; if (t.x == v.x && t.y == v.y && t.z == v.z && t.w == v.w) return; t = v; _dirty = true; }

        public void Place(int piece, Vector3 p, Quaternion q) { Put(At(piece, 0), new Vector4(p.x, p.y, p.z, 1f)); Put(At(piece, 1), new Vector4(q.x, q.y, q.z, q.w)); }
        public void Hide(int piece) => Put(At(piece, 0), Vector4.zero);
        public bool Shown(int piece) => _t[At(piece, 0)].w > 0.5f;
        public Vector3 Position(int piece) => _t[At(piece, 0)];
        public Quaternion Rotation(int piece) { Vector4 q = _t[At(piece, 1)]; return new Quaternion(q.x, q.y, q.z, q.w); }
        /// <summary>All 0..1: water film, soot and char, dust, mud.</summary>
        public void Weather(int piece, float wet, float soot, float dust, float mud) => Put(At(piece, 2), new Vector4(wet, soot, dust, mud));
        /// <summary>daylight 0..1; curl 1/m and fold rad of a bent sheet; flutter m.</summary>
        public void Shape(int piece, float daylight, float curl, float fold, float flutter) => Put(At(piece, 3), new Vector4(daylight, curl, fold, flutter));
        public Vector4 ShapeOf(int piece) => _t[At(piece, 3)]; public Vector4 WeatherOf(int piece) => _t[At(piece, 2)];
        /// <summary>rgb multiplies the surface, a its gloss.</summary>
        public void Paint(int number, Color c) => Put((_height - 1) * Width + number, new Vector4(c.r, c.g, c.b, c.a));
        public Color PaintOf(int number) { Vector4 v = _t[(_height - 1) * Width + number]; return new Color(v.x, v.y, v.z, v.w); }

        /// <summary>Sends the texture to the graphics chip if anything changed.</summary>
        public bool Upload() { if (!_dirty) return false; _dirty = false; Texture.SetPixelData(_t, 0); Texture.Apply(false, false); return true; }
        public void Destroy() => UnityEngine.Object.Destroy(Texture);

        /// <summary>What the vertex shader does with a point of a piece, for tests and for the lab. False when the piece is not there.</summary>
        public bool Transform(int piece, ref Vector3 p, ref Vector3 n)
        {
            Vector4 at = _t[At(piece, 0)]; if (at.w < 0.5f) return false; Vector4 s = _t[At(piece, 3)]; Quaternion q = Rotation(piece); float own = piece * 0.754877f + 0.31f; own -= Mathf.Floor(own); float crease = p.y - (own - 0.5f) * 0.7f;
            if (Mathf.Abs(n.z) >= 0.5f) n = (n - new Vector3(0f, (2f * s.y * p.y + (crease >= 0f ? s.z : 0f)) * Mathf.Sign(n.z), 0f)).normalized; p.z += s.y * p.y * p.y + s.z * Mathf.Max(crease, 0f); p = (Vector3)at + q * p; n = q * n; return true;
        }
    }
}
