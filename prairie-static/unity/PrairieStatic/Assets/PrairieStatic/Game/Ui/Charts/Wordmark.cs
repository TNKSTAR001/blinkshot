using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// The name of the game, underlined by its own instrument: the pen runs quiet under the first word, falls between the two as something passes, and stays unsettled under the
    /// second. The line is the same drawing at every size.
    /// </summary>
    public sealed class Wordmark : Element
    {
        readonly Label _a, _b; readonly Sketch _line; float _split, _end; float _drawn = 1f; readonly float _size;
        public Wordmark(Element parent, float size) : base(parent, "Wordmark")
        {
            _size = size; var style = new TypeStyle(Face.SemiBold, size, 1f); _a = new Label(this, style, "PRAIRIE", limit: 1f); _b = new Label(this, style, "STATIC", limit: 1f); _line = new Sketch(this, "Pen", Draw);
            float a = _a.TextWidth, b = _b.TextWidth, gap = size * 0.42f, line = size * 1.02f; _a.Place(0f, 0f, a, line); _b.Place(a + gap, 0f, b, line); _split = a + gap * 0.5f; _end = a + gap + b; _line.Place(0f, 0f, _end, size * 1.42f);
        }
        public float Width => _end;
        public float Height => _size * 1.42f;
        /// <summary>0..1 of the line written.</summary>
        public float Drawn { set { if (Mathf.Abs(value - _drawn) < 0.002f) return; _drawn = value; _line.Redraw(); } }

        static float Noise(float x) { float a = Mathf.Sin(x * 1.7f) + Mathf.Sin(x * 3.1f + 1.3f) * 0.6f + Mathf.Sin(x * 7.3f + 0.4f) * 0.35f + Mathf.Sin(x * 13.7f + 2.2f) * 0.2f; return a / 2.15f; }
        /// <summary>Height of the pen above its rest, in units of the letter size, at a distance along the line in the same units.</summary>
        static float Pen01(float u, float split)
        {
            float d = u - split, calm = Noise(u * 9f) * 0.012f, fall = d < 0f ? -0.05f * Mathf.Exp(d * 1.1f) : 0f;
            // Slow fall, a sharp notch, an overshoot, then static.
            float notch = -0.30f * Mathf.Exp(-(d * d) / 0.0042f), over = 0.13f * Mathf.Exp(-(d - 0.13f) * (d - 0.13f) / 0.0022f), after = d > 0f ? (1f - Mathf.Exp(-d * 6f)) * Noise(u * 31f) * 0.05f * (0.55f + 0.45f * Mathf.Exp(-d * 0.55f)) : 0f; return calm + fall + notch + over + after;
        }
        void Draw(Pen pen, float w, float h)
        {
            float s = _size, y = s * 1.14f, split = _split / s; int n = Mathf.Clamp((int)(w / 2.2f), 80, 900); Vector2[] p = pen.Scratch(n + 1); int m = 0; float stop = w * _drawn;
            for (int i = 0; i <= n; i++) { float x = w * i / n; if (x > stop) break; p[m++] = new Vector2(x, y - Pen01(x / s, split) * s); }
            pen.Path(p, m, Mathf.Max(1.6f, s * 0.026f), Kit.Ink.Bone); pen.Ticks(0f, w, y + s * 0.2f, s * 0.12f, s * 0.03f, 5, s * 0.07f, Ink.Fade(Kit.Ink.Bone, 0.55f), Mathf.Max(1.2f, s * 0.012f));
        }
    }
}
