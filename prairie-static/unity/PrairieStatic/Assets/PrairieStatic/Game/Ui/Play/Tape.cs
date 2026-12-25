using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Compass as a ruler sliding behind a fixed mark. The mark is where you look; a small wedge is where the truck points. Things worth finding hang on it: the next task, rotation from the radar,
    /// probes, and where a sound came from.
    /// </summary>
    public sealed class Tape : Element
    {
        public struct Bug { public float Deg; public Glyph Mark; public Color32 Color; public bool Edge; }
        const float Span = 110f; readonly Sketch _draw; readonly Label[] _words = new Label[5]; static readonly string[] Names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" }; float _look, _nose; bool _hasNose; readonly Bug[] _bugs = new Bug[8]; int _count; float _drawn = float.NaN; int _drawnCount; readonly string[] _shown = new string[5];
        public Tape(Element parent) : base(parent, "Heading") { Mask(); _draw = new Sketch(this, "Ruler", Draw); for (int i = 0; i < _words.Length; i++) _words[i] = new Label(this, Type.Label, "N", TextAlignmentOptions.Center, 1.1f); }
        protected override void Resized() { if (_draw == null) return; _draw.Place(0f, 0f, W, H); _drawn = float.NaN; }
        float PerDeg => W / Span;
        float Along(float deg) => W * 0.5f + Compass.Turn(deg - _look) * PerDeg;

        public void Begin() => _count = 0;
        /// <summary>edge: stays at the end of the ruler with an arrow when it is off to the side.</summary>
        public void Add(float deg, Glyph mark, Color32 color, bool edge) { if (_count < _bugs.Length) _bugs[_count++] = new Bug { Deg = deg, Mark = mark, Color = color, Edge = edge }; }
        public void Show(float lookDeg, float noseDeg, bool hasNose)
        {
            float key = Compass.Wrap(lookDeg) + noseDeg * 0.37f; for (int i = 0; i < _count; i++) key += _bugs[i].Deg * (0.11f + i * 0.07f) + (int)_bugs[i].Mark; if (Mathf.Abs(key - _drawn) < 0.12f && _count == _drawnCount) return; _drawn = key; _drawnCount = _count;
            _look = Compass.Wrap(lookDeg); _nose = noseDeg; _hasNose = hasNose; _draw.Redraw(); int first = Mathf.CeilToInt((_look - Span * 0.5f - 8f) / 45f);
            for (int i = 0; i < _words.Length; i++)
            {
                float deg = (first + i) * 45f, x = Along(deg); bool on = Mathf.Abs(deg - _look) < Span * 0.5f + 8f; _words[i].Shown = on; if (!on) continue; string name = Names[((first + i) % 8 + 8) % 8]; if (_shown[i] != name) { _shown[i] = name; _words[i].Text = name; }
                float d = Mathf.Abs(x - W * 0.5f); _words[i].Color = Ink.Fade(Kit.Ink.Bone, Mathf.Clamp01((W * 0.5f - d) / 40f)); _words[i].T.anchoredPosition = new Vector2(Mathf.Round((x - 40f) * Kit.M.Scale) / Kit.M.Scale, -Kit.M.Snap(H * 0.13f)); _words[i].T.sizeDelta = new Vector2(80f, _words[i].Line);
            }
        }
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float c = w * 0.5f, foot = h - 3f, first = Mathf.Ceil((_look - Span * 0.5f) / 5f) * 5f; for (float d = first; d < _look + Span * 0.5f; d += 5f) { float x = c + (d - _look) * PerDeg, fade = Mathf.Clamp01((c - Mathf.Abs(x - c)) / 40f); int n = Mathf.RoundToInt(d); bool major = n % 45 == 0, mid = n % 15 == 0; pen.Vert(x, foot - (major ? 15f : mid ? 11f : 6f), foot, Ink.Fade(major ? k.Bone : k.Dim, fade * (mid ? 1f : 0.65f)), major ? 2.2f : 1.3f); }
            pen.H(0f, w, foot, k.Rule); if (_hasNose) { float x = Along(_nose); if (x > 6f && x < w - 6f) pen.Triangle(new Vector2(x, foot - 11f), new Vector2(x + 7f, foot + 1f), new Vector2(x - 7f, foot + 1f), k.Bone); }
            for (int i = 0; i < _count; i++)
            {
                Bug b = _bugs[i]; float x = Along(b.Deg), lo = 15f, hi = w - 15f; if (x < lo || x > hi) { if (!b.Edge) continue; bool left = x < lo; x = left ? lo + 9f : hi - 9f; pen.Head(left ? 2f : w - 2f, h * 0.4f, left ? -Mathf.PI * 0.5f : Mathf.PI * 0.5f, 9f, 6f, b.Color); }
                pen.Fill(x - 14f, h * 0.4f - 14f, 28f, 28f, k.Paper); pen.Icon(b.Mark, x, h * 0.4f, 23f, b.Color, 2.4f); pen.Vert(x, h * 0.4f + 14f, foot, b.Color, 1.6f);
            }
            pen.Vert(c, 0f, h * 0.16f, k.Bone, 3f); pen.Vert(c, h - 12f, h, k.Bone, 3f);
        }
    }
}
