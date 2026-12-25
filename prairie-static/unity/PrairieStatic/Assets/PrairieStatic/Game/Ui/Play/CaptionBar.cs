using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Words for what is said and for sounds that matter. Speech sits in one plate, sounds in a short line above it with an arrow turned toward where they came from, kept true as you look around.
    /// Lives as long as the interface, so a sentence survives a rebuilt screen.
    /// </summary>
    public sealed class CaptionBar
    {
        struct Line { public string Speaker, Text; public float Until, Bearing, Shown; public int Priority; public bool On; public CaptionKind Kind; }
        readonly UiKit _kit; Line _speech, _sound; Element _root, _said, _heard; Sketch _saidPlate, _heardPlate; Label _speaker, _text, _noise; float _width, _arrow; bool _dirty; Area _at; readonly Line[] _waiting = new Line[4]; int _queued;
        public CaptionBar(UiKit kit) { _kit = kit; }

        /// <summary>Puts the bar into a screen. bottom: lower edge; the plates grow upward from it.</summary>
        public void Attach(Element parent, float middle, float bottom, float width)
        {
            _root = new Element(parent, "Captions"); _root.Isolate(); _width = width; _at = new Area(middle - width * 0.5f, bottom, width, 0f); _root.Place(_at.X, 0f, width, bottom); Ink k = _kit.Ink;
            _said = new Element(_root, "Said") { Shown = false }; _saidPlate = new Sketch(_said, "Plate", (p, w, h) => { p.Fill(0f, 0f, w, h, k.Plate); p.Fill(0f, 0f, 4f, h, k.Dim); }); _speaker = new Label(_said, Type.Tiny, "", TextAlignmentOptions.Left, 1.4f).In(k.Dim); _text = new Label(_said, Type.Body, "", TextAlignmentOptions.TopLeft, 1.45f).Wrapped();
            _heard = new Element(_root, "Heard") { Shown = false }; _heardPlate = new Sketch(_heard, "Plate", DrawHeard); _noise = new Label(_heard, Type.Small, "", TextAlignmentOptions.Left, 1.45f); _dirty = true; _arrow = float.NaN;
        }
        void DrawHeard(Pen pen, float w, float h) { Ink k = _kit.Ink; pen.Fill(0f, 0f, w, h, k.Plate); if (!float.IsNaN(_arrow)) { float cx = 26f, cy = h * 0.5f, s = Mathf.Sin(_arrow), c = -Mathf.Cos(_arrow); pen.Line(cx - s * 13f, cy - c * 13f, cx + s * 4f, cy + c * 4f, 3f, k.Bone); pen.Head(cx + s * 15f, cy + c * 15f, _arrow, 15f, 8f, k.Bone); } }

        public void Show(CaptionKind kind, string speaker, string text, float seconds, int priority, float bearing)
        {
            if (string.IsNullOrEmpty(text)) return; seconds = Mathf.Max(seconds, kind == CaptionKind.Sound ? 1.8f : 1.5f + text.Length * 0.045f); var l = new Line { Speaker = speaker, Text = text, Until = _kit.Now + seconds, Shown = seconds, Priority = priority, Bearing = bearing, On = true, Kind = kind };
            if (kind == CaptionKind.Sound) { if (!_sound.On || priority >= _sound.Priority || _kit.Now > _sound.Until - 0.6f) { _sound = l; _dirty = true; } return; }
            if (!_speech.On || priority > _speech.Priority) { _speech = l; _dirty = true; } else if (_queued < _waiting.Length) _waiting[_queued++] = l; else { for (int i = 1; i < _waiting.Length; i++) _waiting[i - 1] = _waiting[i]; _waiting[_queued - 1] = l; }
        }
        public void Clear() { _speech = _sound = default; _queued = 0; _dirty = true; }

        public void Frame(float viewDeg)
        {
            if (_speech.On && _kit.Now > _speech.Until) { _speech.On = false; _dirty = true; } if (!_speech.On && _queued > 0) { _speech = _waiting[0]; _speech.Until = _kit.Now + _speech.Shown; for (int i = 1; i < _queued; i++) _waiting[i - 1] = _waiting[i]; _queued--; _dirty = true; }
            if (_sound.On && _kit.Now > _sound.Until) { _sound.On = false; _dirty = true; } if (_root == null || _root.Dead) return; bool said = _speech.On && _kit.G.Settings.Captions, heard = _sound.On && _kit.G.Settings.SoundCaptions;
            if (_dirty)
            {
                _dirty = false; _said.Shown = said; _heard.Shown = heard; float bottom = _root.H;
                if (said)
                {
                    _speaker.Text = _speech.Speaker; _text.Text = _speech.Text; float pad = 18f, inner = _width - pad * 2f, w = Mathf.Min(inner, _text.TextWidth + 2f), h = _text.HeightAt(w); w = Mathf.Max(w, Mathf.Min(inner, _speaker.TextWidth + 4f)); float top = string.IsNullOrEmpty(_speech.Speaker) ? 9f : _speaker.Line + 9f, tall = top + h + 11f;
                    _said.Place((_width - w - pad * 2f) * 0.5f, bottom - tall, w + pad * 2f, tall); _saidPlate.Place(_said.Inner); _speaker.Place(pad, 8f, w, _speaker.Line); _text.Place(pad, top, w, h); bottom -= tall + 6f;
                }
                if (heard) { _arrow = float.NaN; _noise.Text = _sound.Text; float w = _noise.TextWidth, h = _noise.Line + 12f, x = float.IsNaN(_sound.Bearing) ? 18f : 52f; _heard.Place((_width - w - x - 18f) * 0.5f, bottom - h, w + x + 18f, h); _heardPlate.Place(_heard.Inner); _noise.Place(x, 6f, w + 2f, _noise.Line); }
            }
            if (heard && !float.IsNaN(_sound.Bearing)) { float a = Compass.Turn(_sound.Bearing - viewDeg) * Mathf.Deg2Rad; if (float.IsNaN(_arrow) || Mathf.Abs(a - _arrow) > 0.03f) { _arrow = a; _heardPlate.Redraw(); } }
        }
    }
}
