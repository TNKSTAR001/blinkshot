using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Flat cladding with relief of its own: lapped boards, shingles, corrugated sheet, plain panels. The pattern is laid out over the whole wall or
    /// roof, so courses and waves run on from one panel to the next and still sit on the right place of a panel that has blown away. Relief lies where
    /// the texture's normal map has it; the vertices keep the normal of the wall, or the same step would be shaded twice.
    /// </summary>
    internal sealed class ComponentSheets
    {
        /// <summary>Where the pattern starts on the wall or roof this panel belongs to, metres up the panel's own Y direction.</summary>
        public float Phase;
        readonly PieceBuffer _b; readonly List<Vector2> _panel = new List<Vector2>(8), _strip = new List<Vector2>(12), _work = new List<Vector2>(12); Vector3 _half; Vector2 _at;

        public ComponentSheets(PieceBuffer buffer) { _b = buffer; }
        public IReadOnlyList<Vector2> Panel => _panel;

        /// <summary>Takes the outline of a panel and its place in the wall. All methods below draw this panel.</summary>
        public void Begin(ComponentDef c, in ComponentStyle style, List<Vec2> scratch)
        {
            _half = Conv.V(c.HalfExtents); _panel.Clear(); if (style.GetOutline(scratch)) foreach (Vec2 p in scratch) _panel.Add(Conv.V(p)); else { _panel.Add(new Vector2(-_half.x, -_half.y)); _panel.Add(new Vector2(_half.x, -_half.y)); _panel.Add(new Vector2(_half.x, _half.y)); _panel.Add(new Vector2(-_half.x, _half.y)); }
            _at = Place(c);
        }
        /// <summary>Position of a panel's centre along its own X and Y directions, measured in the building.</summary>
        public static Vector2 Place(ComponentDef c) { Vec3 p = c.Local.Position; return new Vector2(Vec3.Dot(p, c.Local.Rotation.Right), Vec3.Dot(p, c.Local.Rotation.Up)); }
        /// <summary>UV on the outward face: U runs to the right as seen from outside, V up.</summary>
        Vector2 Out(float x, float y) => new Vector2(-_at.x - x, _at.y - Phase + y);
        Vector2 In(float x, float y) => new Vector2(_at.x + x, _at.y - Phase + y);

        /// <summary>
        /// Boards or shingles that overlap like scales. exposure: height of a course on this building, drawn: height of a course in the texture, lip: how far the lower edge stands
        /// off the course below.
        /// </summary>
        public void Courses(float exposure, float drawn, float lip, bool back)
        {
            float lo = Low(), hi = High(), v0 = _at.y - Phase, z = _half.z, k = drawn / exposure; int first = Mathf.FloorToInt((v0 + lo) / exposure + 0.02f), last = Mathf.CeilToInt((v0 + hi) / exposure - 0.02f);
            for (int i = first; i < last; i++)
            {
                float y0 = i * exposure - v0, y1 = y0 + exposure; if (!Strip(Mathf.Max(y0, lo), Mathf.Min(y1, hi))) continue; int n = _strip.Count, at = _b.Count;
                for (int j = 0; j < n; j++) { Vector2 p = _strip[j]; float t = Mathf.Clamp01((p.y - y0) / exposure); Vector2 uv = Out(p.x, p.y); int id = _b.Vertex(new Vector3(p.x, p.y, z - lip * t), Vector3.forward, Vector3.left, -1f, new Vector2(uv.x, uv.y * k)); _b.Vertices[id].Color.r = (byte)(t > 0.7f ? 214 : 255); }
                for (int j = 1; j < n - 1; j++) _b.Triangle(at, at + j, at + j + 1);
                // the lower edge, seen from below
                float a = float.MaxValue, c = float.MinValue, y = Mathf.Max(y0, lo); for (int j = 0; j < n; j++) if (_strip[j].y < y + 1e-4f) { a = Mathf.Min(a, _strip[j].x); c = Mathf.Max(c, _strip[j].x); } if (c - a < 0.01f) continue; float ov = (i * exposure) * k + 0.002f; int e = _b.Count;
                _b.Vertex(new Vector3(c, y, z), Vector3.down, Vector3.left, -1f, new Vector2(Out(c, 0f).x, ov)); _b.Vertex(new Vector3(c, y, z - lip - 0.004f), Vector3.down, Vector3.left, -1f, new Vector2(Out(c, 0f).x, ov + 0.003f)); _b.Vertex(new Vector3(a, y, z - lip - 0.004f), Vector3.down, Vector3.left, -1f, new Vector2(Out(a, 0f).x, ov + 0.003f)); _b.Vertex(new Vector3(a, y, z), Vector3.down, Vector3.left, -1f, new Vector2(Out(a, 0f).x, ov));
                for (int j = 0; j < 4; j++) _b.Vertices[e + j].Color.r = (byte)(j == 0 || j == 3 ? 200 : 90); _b.Triangle(e, e + 2, e + 1); _b.Triangle(e, e + 3, e + 2);
            }
            if (back) Back(); Rim(-z, z - lip);
        }

        /// <summary>
        /// Corrugated sheet: one layer, seen from both sides, waves across X. Rows are left in it so that a loose sheet can curl.
        /// </summary>
        public void Waves(float pitch, float height, int perWave)
        {
            float step = pitch / perWave, x0 = float.MaxValue, x1 = float.MinValue; foreach (Vector2 p in _panel) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); } int rows = Mathf.Clamp(Mathf.CeilToInt((High() - Low()) / 0.8f), 1, 10), before = -1; float zc = 0f;
            // sample places fall on crests and troughs of the drawn waves, plus the two edges
            float u = Mathf.Ceil((_at.x + x0) / step + 0.02f) * step - _at.x;
            for (float x = x0; ;)
            {
                if (Column(x, out float lo, out float hi))
                {
                    float z = zc + height * Mathf.Cos((_at.x + x) / pitch * Mathf.PI * 2f); int row = _b.Count; for (int r = 0; r <= rows; r++) { float y = Mathf.Lerp(lo, hi, r / (float)rows); _b.Vertex(new Vector3(x, y, z), Vector3.forward, Vector3.left, -1f, Out(x, y)); }
                    if (before >= 0) for (int r = 0; r < rows; r++) { int a = row + r, b = before + r; _b.Triangle(a, a + 1, b + 1); _b.Triangle(a, b + 1, b); } before = row;
                }
                if (x >= x1 - 1e-4f) break; x = u; u += step; if (x > x1 - 1e-4f) x = x1; else if (u > x1 && x1 - x < step * 0.05f) x = x1;
            }
        }

        /// <summary>Plain panel. Faces are divided by the buffer's Cell so that shade can vary across them.</summary>
        public void Slab(bool front, bool back, bool rim) { if (front) Face(true, _half.z); if (back) Face(false, -_half.z); if (rim) Rim(-_half.z, _half.z); }
        public void Slab(float z0, float z1, bool front, bool back, bool rim) { if (front) Face(true, z1); if (back) Face(false, z0); if (rim) Rim(z0, z1); }
        void Back() { float cell = _b.Cell; _b.Cell = 1e9f; Face(false, -_half.z); _b.Cell = cell; }

        void Face(bool front, float z)
        {
            float lo = Low(), hi = High(); int rows = _b.Cell > 100f ? 1 : Mathf.Clamp(Mathf.CeilToInt((hi - lo) / _b.Cell), 1, 16); Vector3 n = front ? Vector3.forward : Vector3.back, t = front ? Vector3.left : Vector3.right;
            float x0 = float.MaxValue, x1 = float.MinValue; foreach (Vector2 p in _panel) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); } int cols = _b.Cell > 100f ? 1 : Mathf.Clamp(Mathf.CeilToInt((x1 - x0) / _b.Cell), 1, 16);
            if (_panel.Count == 4 && IsRectangle())
            {
                int first = _b.Count; for (int y = 0; y <= rows; y++) for (int x = 0; x <= cols; x++) { float px = Mathf.Lerp(x0, x1, x / (float)cols), py = Mathf.Lerp(lo, hi, y / (float)rows); _b.Vertex(new Vector3(px, py, z), n, t, -1f, front ? Out(px, py) : In(px, py)); }
                for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) { int i = first + y * (cols + 1) + x, j = i + cols + 1; if (front) { _b.Triangle(i, i + 1, j + 1); _b.Triangle(i, j + 1, j); } else { _b.Triangle(i, j, j + 1); _b.Triangle(i, j + 1, i + 1); } } return;
            }
            for (int y = 0; y < rows; y++)
            {
                if (!Strip(Mathf.Lerp(lo, hi, y / (float)rows), Mathf.Lerp(lo, hi, (y + 1f) / rows))) continue; int at = _b.Count, m = _strip.Count; for (int j = 0; j < m; j++) _b.Vertex(new Vector3(_strip[j].x, _strip[j].y, z), n, t, -1f, front ? Out(_strip[j].x, _strip[j].y) : In(_strip[j].x, _strip[j].y));
                for (int j = 1; j < m - 1; j++) if (front) _b.Triangle(at, at + j, at + j + 1); else _b.Triangle(at, at + j + 1, at + j);
            }
        }
        /// <summary>The narrow edge all round.</summary>
        public void Rim(float z0, float z1)
        {
            float cell = _b.Cell; _b.Cell = 1e9f; int n = _panel.Count; for (int k = 0; k < n; k++)
            {
                Vector2 a = _panel[k], b = _panel[(k + 1) % n]; if ((a - b).sqrMagnitude < 1e-8f) continue; _b.Quad(new Vector3(b.x, b.y, z0), new Vector3(b.x, b.y, z1), new Vector3(a.x, a.y, z1), new Vector3(a.x, a.y, z0), new Vector2(0f, 0f));
            }
            _b.Cell = cell;
        }

        bool IsRectangle() { Vector2 a = _panel[0], b = _panel[1], c = _panel[2], d = _panel[3]; return Mathf.Abs(a.y - b.y) < 1e-4f && Mathf.Abs(c.y - d.y) < 1e-4f && Mathf.Abs(a.x - d.x) < 1e-4f && Mathf.Abs(b.x - c.x) < 1e-4f; }
        float Low() { float v = float.MaxValue; foreach (Vector2 p in _panel) v = Mathf.Min(v, p.y); return v; }
        float High() { float v = float.MinValue; foreach (Vector2 p in _panel) v = Mathf.Max(v, p.y); return v; }

        /// <summary>Part of the outline between two heights, into _strip, still counter-clockwise.</summary>
        bool Strip(float y0, float y1) { Clip(_panel, _work, y0, 1f); Clip(_work, _strip, y1, -1f); return _strip.Count >= 3 && y1 - y0 > 1e-4f; }
        static void Clip(List<Vector2> src, List<Vector2> dst, float y, float keepAbove)
        {
            dst.Clear(); int n = src.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = src[i], b = src[(i + 1) % n]; float da = (a.y - y) * keepAbove, db = (b.y - y) * keepAbove;
                if (da >= 0f) dst.Add(a); if (da > 0f && db < 0f || da < 0f && db > 0f) dst.Add(Vector2.Lerp(a, b, da / (da - db)));
            }
        }
        bool Column(float x, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue; int n = _panel.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = _panel[i], b = _panel[(i + 1) % n]; if (a.x < x - 1e-4f && b.x < x - 1e-4f || a.x > x + 1e-4f && b.x > x + 1e-4f) continue; float t = Mathf.Abs(b.x - a.x) < 1e-5f ? 0f : Mathf.Clamp01((x - a.x) / (b.x - a.x)), y = Mathf.Lerp(a.y, b.y, t); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
                if (Mathf.Abs(b.x - a.x) < 1e-5f) { lo = Mathf.Min(lo, b.y); hi = Mathf.Max(hi, b.y); }
            }
            return hi >= lo;
        }
    }
}
