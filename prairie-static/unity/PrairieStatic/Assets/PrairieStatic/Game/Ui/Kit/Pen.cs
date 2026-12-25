using System;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Draws lines, ticks, arcs and flat shapes into one canvas mesh. Canvas edges get no multisampling, so every slanted edge carries its own
    /// one-pixel fade; straight hairlines snap to pixels instead. Coordinates are units from the element's top left with y down; angles are compass
    /// radians, 0 up and clockwise.
    /// </summary>
    public sealed class Pen
    {
        VertexHelper _vh; float _ox, _oy, _ax, _ay, _scale = 1f, _px = 1f; int _n;
        static readonly Vector4 Uv = new Vector4(0.5f, 0.5f, 0f, 0f);
        static readonly Color32 Clear = new Color32(0, 0, 0, 0);
        Vector2[] _pts = new Vector2[256];

        /// <summary>One screen pixel in units.</summary>
        public float Pixel => _px;

        internal void Begin(VertexHelper vh, Rect rect, float absX, float absY, float scale)
        {
            _vh = vh; _ox = rect.xMin; _oy = rect.yMax; _ax = absX; _ay = absY; _scale = Mathf.Max(0.01f, scale); _px = 1f / _scale; _n = vh.currentVertCount;
        }

        int V(float x, float y, Color32 c) { _vh.AddVert(new Vector3(_ox + x, _oy - y, 0f), c, Uv); return _n++; }
        void Quad(int a, int b, int c, int d) { _vh.AddTriangle(a, b, c); _vh.AddTriangle(a, c, d); }
        static Color32 None(Color32 c) => new Color32(c.r, c.g, c.b, 0);

        public float SnapX(float x) => Mathf.Round((_ax + x) * _scale) * _px - _ax;
        public float SnapY(float y) => Mathf.Round((_ay + y) * _scale) * _px - _ay;

        // ---- straight things, on whole pixels

        public void Fill(float x, float y, float w, float h, Color32 c)
        {
            if (w <= 0f || h <= 0f || c.a == 0) return; float x0 = SnapX(x), y0 = SnapY(y), x1 = SnapX(x + w), y1 = SnapY(y + h); if (x1 <= x0) x1 = x0 + _px; if (y1 <= y0) y1 = y0 + _px;
            int a = V(x0, y0, c); V(x1, y0, c); V(x1, y1, c); V(x0, y1, c); Quad(a, a + 1, a + 2, a + 3);
        }
        /// <summary>Horizontal rule. Weight in units, never thinner than a pixel.</summary>
        public void H(float x0, float x1, float y, Color32 c, float weight = 1.4f) { float t = Thick(weight), top = SnapY(y - t * 0.5f); Raw(SnapX(x0), top, SnapX(x1), top + t, c); }
        public void Vert(float x, float y0, float y1, Color32 c, float weight = 1.4f) { float t = Thick(weight), left = SnapX(x - t * 0.5f); Raw(left, SnapY(y0), left + t, SnapY(y1), c); }
        float Thick(float weight) => Mathf.Max(1f, Mathf.Round(weight * _scale)) * _px;
        void Raw(float x0, float y0, float x1, float y1, Color32 c)
        {
            if (x1 <= x0 || y1 <= y0 || c.a == 0) return; int a = V(x0, y0, c); V(x1, y0, c); V(x1, y1, c); V(x0, y1, c); Quad(a, a + 1, a + 2, a + 3);
        }
        /// <summary>Outline drawn inside the rectangle.</summary>
        public void Frame(float x, float y, float w, float h, Color32 c, float weight = 1.4f)
        {
            float t = Thick(weight), x0 = SnapX(x), y0 = SnapY(y), x1 = SnapX(x + w), y1 = SnapY(y + h); Raw(x0, y0, x1, y0 + t, c); Raw(x0, y1 - t, x1, y1, c); Raw(x0, y0 + t, x0 + t, y1 - t, c); Raw(x1 - t, y0 + t, x1, y1 - t, c);
        }
        /// <summary>Four corner marks, as on a camera's ground glass.</summary>
        public void Corners(float x, float y, float w, float h, float arm, Color32 c, float weight = 2f)
        {
            float t = Thick(weight), x0 = SnapX(x), y0 = SnapY(y), x1 = SnapX(x + w), y1 = SnapY(y + h); arm = Mathf.Min(arm, Mathf.Min(w, h) * 0.45f);
            Raw(x0, y0, x0 + arm, y0 + t, c); Raw(x0, y0 + t, x0 + t, y0 + arm, c); Raw(x1 - arm, y0, x1, y0 + t, c); Raw(x1 - t, y0 + t, x1, y0 + arm, c);
            Raw(x0, y1 - t, x0 + arm, y1, c); Raw(x0, y1 - arm, x0 + t, y1 - t, c); Raw(x1 - arm, y1 - t, x1, y1, c); Raw(x1 - t, y1 - arm, x1, y1 - t, c);
        }
        /// <summary>Ruler ticks hanging from y (negative length: standing on it). Every major-th tick is longer.</summary>
        public void Ticks(float x0, float x1, float y, float step, float length, int major, float majorLength, Color32 c, float weight = 1.4f)
        {
            if (step < 1f) return; float t = Thick(weight); int n = Mathf.FloorToInt((x1 - x0) / step + 0.001f);
            for (int i = 0; i <= n; i++)
            {
                float l = major > 0 && i % major == 0 ? majorLength : length, left = SnapX(x0 + i * step - t * 0.5f), a = SnapY(y), b = SnapY(y + l); Raw(left, Mathf.Min(a, b), left + t, Mathf.Max(a, b), c);
            }
        }
        /// <summary>Ruler ticks to the right of x (negative length: to the left), from y0 down to y1.</summary>
        public void TicksDown(float x, float y0, float y1, float step, float length, int major, float majorLength, Color32 c, float weight = 1.4f)
        {
            if (step < 1f) return; float t = Thick(weight); int n = Mathf.FloorToInt((y1 - y0) / step + 0.001f);
            for (int i = 0; i <= n; i++)
            {
                float l = major > 0 && i % major == 0 ? majorLength : length, top = SnapY(y0 + i * step - t * 0.5f), a = SnapX(x), b = SnapX(x + l); Raw(Mathf.Min(a, b), top, Mathf.Max(a, b), top + t, c);
            }
        }

        // ---- anything slanted, with a one-pixel fade

        public void Line(float x0, float y0, float x1, float y1, float weight, Color32 c)
        {
            float dx = x1 - x0, dy = y1 - y0, l = Mathf.Sqrt(dx * dx + dy * dy); if (l < 1e-4f || c.a == 0) return; dx /= l; dy /= l;
            Half(weight, ref c, out float core, out float outer); Color32 z = None(c); float nx = dy, ny = -dx;
            int a = V(x0 + nx * outer, y0 + ny * outer, z); V(x0 + nx * core, y0 + ny * core, c); V(x0 - nx * core, y0 - ny * core, c); V(x0 - nx * outer, y0 - ny * outer, z);
            V(x1 + nx * outer, y1 + ny * outer, z); V(x1 + nx * core, y1 + ny * core, c); V(x1 - nx * core, y1 - ny * core, c); V(x1 - nx * outer, y1 - ny * outer, z);
            Quad(a, a + 4, a + 5, a + 1); Quad(a + 1, a + 5, a + 6, a + 2); Quad(a + 2, a + 6, a + 7, a + 3);
        }
        /// <summary>Dashes along a straight line, starting with ink.</summary>
        public void Dashes(float x0, float y0, float x1, float y1, float on, float off, float weight, Color32 c)
        {
            float dx = x1 - x0, dy = y1 - y0, l = Mathf.Sqrt(dx * dx + dy * dy); if (l < 1e-3f) return; dx /= l; dy /= l;
            for (float s = 0f; s < l; s += on + off) { float e = Mathf.Min(l, s + on); Line(x0 + dx * s, y0 + dy * s, x0 + dx * e, y0 + dy * e, weight, c); }
        }
        /// <summary>Splits a stroke into its solid half width and the half width where the fade ends. Strokes under a pixel fade in strength instead.</summary>
        void Half(float weight, ref Color32 c, out float core, out float outer)
        {
            if (weight < _px) { c = Ink.Fade(c, weight * _scale); weight = _px; }
            core = Mathf.Max(0f, weight * 0.5f - _px * 0.5f); outer = weight * 0.5f + _px * 0.5f;
        }

        public Vector2[] Scratch(int n) { if (_pts.Length < n) _pts = new Vector2[Mathf.NextPowerOfTwo(n)]; return _pts; }

        /// <summary>Joined stroke. Turns are mitred; a turn sharper than the mitre allows starts a new stroke with a square end, which is how a pen spike looks.</summary>
        public void Path(Vector2[] p, int n, float weight, Color32 c, bool closed = false)
        {
            if (n < 2 || c.a == 0) return; Half(weight, ref c, out float core, out float outer); Color32 z = None(c);
            int segments = closed ? n : n - 1, prev = -1, first = -1; Vector2 dPrev = closed ? Dir(p[n - 1], p[0]) : default; bool open = !closed;
            for (int i = 0; i <= segments; i++)
            {
                Vector2 at = p[i % n], dNext = i < segments ? Dir(p[i % n], p[(i + 1) % n]) : closed ? Dir(p[0], p[1]) : default;
                bool start = open && i == 0, end = open && i == segments;
                if (!start && !end && dNext.sqrMagnitude < 0.5f) dNext = dPrev; if (!start && !end && dPrev.sqrMagnitude < 0.5f) dPrev = dNext;
                float turn = start || end ? 1f : Vector2.Dot(dPrev, dNext);
                if (turn < -0.25f)
                {
                    // Too sharp: finish this stroke a little past the corner and begin again.
                    Vector2 e = at + dPrev * core; int q = Rung(e, new Vector2(dPrev.y, -dPrev.x), core, outer, 1f, c, z); if (prev >= 0) Join(prev, q);
                    e = at - dNext * core; prev = Rung(e, new Vector2(dNext.y, -dNext.x), core, outer, 1f, c, z);
                }
                else
                {
                    Vector2 d = start ? dNext : end ? dPrev : dPrev + dNext; float dl = Mathf.Max(1e-5f, d.magnitude); d /= dl; var nrm = new Vector2(d.y, -d.x);
                    float stretch = 1f; if (!start && !end) { float k = Mathf.Abs(Vector2.Dot(nrm, new Vector2(dNext.y, -dNext.x))); stretch = 1f / Mathf.Max(0.5f, k); }
                    int q = Rung(at, nrm, core, outer, stretch, c, z); if (prev >= 0) Join(prev, q); if (first < 0) first = q; prev = q;
                }
                dPrev = dNext;
            }
        }
        static Vector2 Dir(Vector2 a, Vector2 b) { Vector2 d = b - a; float l = d.magnitude; return l > 1e-5f ? d / l : Vector2.zero; }
        int Rung(Vector2 p, Vector2 n, float core, float outer, float k, Color32 c, Color32 z)
        {
            core *= k; outer *= k; int a = V(p.x + n.x * outer, p.y + n.y * outer, z); V(p.x + n.x * core, p.y + n.y * core, c); V(p.x - n.x * core, p.y - n.y * core, c); V(p.x - n.x * outer, p.y - n.y * outer, z); return a;
        }
        void Join(int a, int b) { Quad(a, b, b + 1, a + 1); Quad(a + 1, b + 1, b + 2, a + 2); Quad(a + 2, b + 2, b + 3, a + 3); }

        int Steps(float radius, float sweep) => Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(sweep) / (2f * Mathf.Acos(1f - Mathf.Min(0.5f, 0.18f / Mathf.Max(1f, radius * _scale))))), 3, 200);

        /// <summary>Stroke along part of a circle; radius to the middle of the stroke.</summary>
        public void Arc(float cx, float cy, float radius, float from, float to, float weight, Color32 c)
        {
            if (radius <= 0f || c.a == 0) return; Half(weight, ref c, out float core, out float outer); Color32 z = None(c); int n = Steps(radius + outer, to - from), prev = -1;
            for (int i = 0; i <= n; i++)
            {
                float a = from + (to - from) * i / n, s = Mathf.Sin(a), k = -Mathf.Cos(a); int q = V(cx + s * (radius + outer), cy + k * (radius + outer), z); V(cx + s * (radius + core), cy + k * (radius + core), c);
                float r1 = Mathf.Max(0f, radius - core), r2 = Mathf.Max(0f, radius - outer); V(cx + s * r1, cy + k * r1, c); V(cx + s * r2, cy + k * r2, z); if (prev >= 0) Join(prev, q); prev = q;
            }
        }
        public void Ring(float cx, float cy, float radius, float weight, Color32 c) => Arc(cx, cy, radius, 0f, Mathf.PI * 2f, weight, c);
        public void Disc(float cx, float cy, float radius, Color32 c) => Sector(cx, cy, 0f, radius, 0f, Mathf.PI * 2f, c);

        /// <summary>Filled ring segment (a pie slice when inner is 0) with soft curved edges.</summary>
        public void Sector(float cx, float cy, float inner, float outer, float from, float to, Color32 c)
        {
            if (outer <= inner || c.a == 0) return; Color32 z = None(c); int n = Steps(outer, to - from), prev = -1; float h = _px * 0.5f; bool hole = inner > 0.01f;
            for (int i = 0; i <= n; i++)
            {
                float a = from + (to - from) * i / n, s = Mathf.Sin(a), k = -Mathf.Cos(a), r0 = Mathf.Max(0f, hole ? inner + h : 0f), r1 = Mathf.Max(r0, outer - h);
                int q = V(cx + s * (outer + h), cy + k * (outer + h), z); V(cx + s * r1, cy + k * r1, c); V(cx + s * r0, cy + k * r0, c); if (hole) { float r = Mathf.Max(0f, inner - h); V(cx + s * r, cy + k * r, z); }
                if (prev >= 0) { Quad(prev, q, q + 1, prev + 1); Quad(prev + 1, q + 1, q + 2, prev + 2); if (hole) Quad(prev + 2, q + 2, q + 3, prev + 3); }
                prev = q;
            }
        }
        /// <summary>Tick across a circle between two radii.</summary>
        public void Spoke(float cx, float cy, float r0, float r1, float angle, float weight, Color32 c) { float s = Mathf.Sin(angle), k = -Mathf.Cos(angle); Line(cx + s * r0, cy + k * r0, cx + s * r1, cy + k * r1, weight, c); }

        // ---- filled shapes

        public void Triangle(Vector2 a, Vector2 b, Vector2 d, Color32 c)
        {
            int i = V(a.x, a.y, c); V(b.x, b.y, c); V(d.x, d.y, c); _vh.AddTriangle(i, i + 1, i + 2);
            // A hair of the same ink round the edge hides the stair steps.
            Vector2[] p = Scratch(8); p[0] = a; p[1] = b; p[2] = d; if (c.a > 200) Path(p, 3, _px, c, true);
        }
        /// <summary>Solid arrowhead: tip position, direction as a compass angle, length and half width.</summary>
        public void Head(float x, float y, float angle, float length, float half, Color32 c)
        {
            float s = Mathf.Sin(angle), k = -Mathf.Cos(angle); var tip = new Vector2(x, y); var back = new Vector2(x - s * length, y - k * length); var side = new Vector2(-k * half, s * half); Triangle(tip, back + side, back - side, c);
        }
        public void Diamond(float cx, float cy, float r, Color32 c, bool solid, float weight = 2f)
        {
            Vector2[] p = Scratch(8); p[0] = new Vector2(cx, cy - r); p[1] = new Vector2(cx + r, cy); p[2] = new Vector2(cx, cy + r); p[3] = new Vector2(cx - r, cy);
            if (solid) { int a = V(cx, cy - r, c); V(cx + r, cy, c); V(cx, cy + r, c); V(cx - r, cy, c); Quad(a, a + 1, a + 2, a + 3); Path(p, 4, _px, c, true); } else Path(p, 4, weight, c, true);
        }
        /// <summary>Flat colour between two curves that share their x positions.</summary>
        public void Between(Vector2[] upper, Vector2[] lower, int n, Color32 c)
        {
            if (n < 2 || c.a == 0) return; int prev = -1; for (int i = 0; i < n; i++) { int q = V(upper[i].x, upper[i].y, c); V(lower[i].x, lower[i].y, c); if (prev >= 0) Quad(prev, q, q + 1, prev + 1); prev = q; }
        }
        /// <summary>Any simple polygon, by clipping ears. Meant for outlines of a few dozen points.</summary>
        public void Polygon(Vector2[] p, int n, Color32 c)
        {
            if (n < 3 || c.a == 0) return; if (n > 128) n = 128;
            float area = 0f; for (int i = 0, j = n - 1; i < n; j = i++) area += p[j].x * p[i].y - p[i].x * p[j].y; float wind = area < 0f ? -1f : 1f;
            Span<int> left = stackalloc int[128]; int count = n, start = _n; for (int i = 0; i < n; i++) { left[i] = i; V(p[i].x, p[i].y, c); }
            int guard = n * n;
            for (int i = 0; count > 3 && guard-- > 0;)
            {
                int ia = left[(i + count - 1) % count], ib = left[i % count], ic = left[(i + 1) % count]; Vector2 a = p[ia], b = p[ib], d = p[ic]; bool ear = Cross(b - a, d - b) * wind > 0f;
                for (int k = 0; ear && k < count; k++) { int o = left[k]; if (o != ia && o != ib && o != ic && Inside(p[o], a, b, d, wind)) ear = false; }
                if (!ear) { i = (i + 1) % count; continue; }
                _vh.AddTriangle(start + ia, start + ib, start + ic); int at = i % count; for (int k = at; k < count - 1; k++) left[k] = left[k + 1]; count--; if (i >= count) i = 0; guard = count * count + 4;
            }
            if (count == 3) _vh.AddTriangle(start + left[0], start + left[1], start + left[2]);
        }
        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c, float wind) => Cross(b - a, p - a) * wind > 0f && Cross(c - b, p - b) * wind > 0f && Cross(a - c, p - c) * wind > 0f;

        /// <summary>Slanted pen strokes inside a rectangle, the way a map maker shades. Used where a tint alone would lean on colour.</summary>
        public void Hatch(float x, float y, float w, float h, float gap, float weight, Color32 c)
        {
            for (float s = -h + Mathf.Repeat(-(_ax + x + _ay + y), gap); s < w; s += gap)
            {
                float x0 = Mathf.Max(0f, s), y0 = h - (x0 - s), x1 = Mathf.Min(w, s + h), y1 = h - (x1 - s); if (x1 > x0) Line(x + x0, y + y0, x + x1, y + y1, weight, c);
            }
        }

        public void Icon(Glyph glyph, float cx, float cy, float size, Color32 c, float weight = 0f) => Glyphs.Draw(this, glyph, cx, cy, size, c, weight, 0f);
        public void Icon(Glyph glyph, float cx, float cy, float size, Color32 c, float weight, float turn) => Glyphs.Draw(this, glyph, cx, cy, size, c, weight, turn);
    }
}
