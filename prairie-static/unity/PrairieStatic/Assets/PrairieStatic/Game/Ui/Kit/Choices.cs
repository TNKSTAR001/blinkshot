using System;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Pick one of a few. The chosen word is underlined with a solid bar as well as brighter, so it reads without colour.</summary>
    public sealed class Segmented : Control
    {
        readonly Sketch _back; readonly Label[] _labels; int _value, _pressed = -1; public Action<int> Changed; readonly bool[] _off;
        public Segmented(Element parent, string[] options, int value, Action<int> changed) : base(parent, "Segmented")
        {
            _value = value; Changed = changed; _back = new Sketch(this, "Back", Draw); _labels = new Label[options.Length]; _off = new bool[options.Length]; for (int i = 0; i < options.Length; i++) _labels[i] = new Label(this, Type.Button, options[i], TextAlignmentOptions.Center, 1.35f); Recolor();
        }
        public int Value { get => _value; set { if (_value == value) return; _value = value; Recolor(); _back.Redraw(); } }
        public void SetEnabled(int option, bool on) { _off[option] = !on; Recolor(); }
        public override bool HoldsHorizontal => false;
        float Cell => W / _labels.Length;
        protected override void Resized() { if (_labels == null) return; _back.Place(0f, 0f, W, H); for (int i = 0; i < _labels.Length; i++) { float line = _labels[i].Line; _labels[i].Place(i * Cell, (H - line) * 0.5f - 1f, Cell, line); } _back.Redraw(); }
        void Recolor() { for (int i = 0; i < _labels.Length; i++) _labels[i].Color = !Enabled || _off[i] ? Kit.Ink.Faint : i == _pressed ? Kit.Ink.Paper : i == _value ? Kit.Ink.Bone : Kit.Ink.Dim; }
        protected override void EnabledChanged() { Recolor(); _back.Redraw(); }
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; pen.Fill(0f, 0f, w, h, k.Raised); if (_value >= 0 && _value < _labels.Length) pen.Fill(_value * Cell, 0f, Cell, h, k.Selected); if (_pressed >= 0) pen.Fill(_pressed * Cell, 0f, Cell, h, k.Bone);
            pen.Frame(0f, 0f, w, h, k.Rule); for (int i = 1; i < _labels.Length; i++) pen.Vert(i * Cell, 0f, h, k.Rule); if (_value >= 0 && _value < _labels.Length && _pressed != _value) pen.Fill(_value * Cell, h - 5f, Cell, 5f, Enabled ? k.Bone : k.Faint);
        }
        int At(Finger f) { Vector2 p = f.In(this); if (Inner.Distance(p.x, p.y) > 34f) return -1; int i = Mathf.Clamp((int)(p.x / Cell), 0, _labels.Length - 1); return _off[i] ? -1 : i; }
        void Press(int i) { if (_pressed == i) return; _pressed = i; Recolor(); _back.Redraw(); }
        public override void Down(Finger f) { Press(At(f)); if (_pressed >= 0) Kit.Feel.Buzz(Platform.HapticKind.Tick, 0.5f); }
        public override void Move(Finger f) => Press(At(f));
        public override void Up(Finger f) { int i = _pressed; Press(-1); if (i >= 0) Choose(i); }
        public override void Lost(Finger f) => Press(-1);
        void Choose(int i) { if (i == _value) return; Value = i; Kit.Feel.Sound(Feel.Tick, 0.6f); Changed?.Invoke(i); }
        public override bool Nudge(int dx, int dy)
        {
            if (dx == 0) return false; int i = _value + dx; while (i >= 0 && i < _labels.Length && _off[i]) i += dx; if (i < 0 || i >= _labels.Length) return false; Choose(i); return true;
        }
    }

    /// <summary>A pointer on a ruler. Touch anywhere on the ruler; the pointer jumps there or, when touched itself, follows without a jump.</summary>
    public sealed class Slider : Control
    {
        readonly Sketch _draw; float _value, _grab; readonly float _min, _max, _step; int _detent; public Action<float> Changed, Settled; public int Major = 5; bool _held; public float Rest = float.NaN;
        public Slider(Element parent, float min, float max, float step, float value, Action<float> changed) : base(parent, "Slider") { _min = min; _max = max; _step = step; _value = Mathf.Clamp(value, min, max); Changed = changed; _draw = new Sketch(this, "Ruler", Draw); _detent = Detent(_value); }
        public float Value { get => _value; set { value = Mathf.Clamp(value, _min, _max); if (Mathf.Abs(_value - value) < 1e-6f) return; _value = value; _draw.Redraw(); } }
        public override bool HoldsHorizontal => true;
        const float Edge = 14f;
        float Along => W - Edge * 2f;
        float XOf(float v) => Edge + (v - _min) / (_max - _min) * Along;
        int Detent(float v) => Mathf.RoundToInt((v - _min) / _step);
        protected override void Resized() { if (_draw == null) return; _draw.Place(0f, 0f, W, H); _draw.Redraw(); }
        protected override void EnabledChanged() => _draw.Redraw();
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float y = h * 0.5f, x = XOf(_value); int n = Mathf.RoundToInt((_max - _min) / _step), show = n > 60 ? Mathf.CeilToInt(n / 40f) : 1; Color32 ink = Enabled ? k.Bone : k.Faint;
            pen.H(Edge, w - Edge, y, k.Rule, 2f); for (int i = 0; i <= n; i += show) { bool big = Major > 0 && i / show % Major == 0; float tx = XOf(_min + i * _step); pen.Vert(tx, y + 4f, y + (big ? 18f : 11f), big ? k.RuleStrong : k.Rule); }
            pen.H(Edge, x, y, ink, 5f); if (!float.IsNaN(Rest)) { float r = XOf(Rest); pen.Head(r, y - 6f, Mathf.PI, 9f, 6f, k.Faint); }
            pen.Fill(x - 6f, y - 21f, 12f, 42f, ink); if (_held) pen.Frame(x - 13f, y - 28f, 26f, 56f, ink, 2f);
        }
        void Slide(float v, bool feel)
        {
            v = Mathf.Clamp(_min + Mathf.Round((v - _min) / _step) * _step, _min, _max); if (v == _value) return; _value = v; int d = Detent(v); if (d != _detent) { _detent = d; if (feel) Kit.Feel.Detent(); } _draw.Redraw(); Changed?.Invoke(v);
        }
        public override void Down(Finger f) { _held = true; float x = f.In(this).x, at = XOf(_value); _grab = Mathf.Abs(x - at) < 40f ? at - x : 0f; Slide(_min + (x + _grab - Edge) / Along * (_max - _min), true); _draw.Redraw(); }
        public override void Move(Finger f) => Slide(_min + (f.In(this).x + _grab - Edge) / Along * (_max - _min), true);
        public override void Up(Finger f) => Lost(f);
        public override void Lost(Finger f) { _held = false; _draw.Redraw(); Settled?.Invoke(_value); }
        public override bool Nudge(int dx, int dy) { if (dx == 0) return false; float was = _value; float step = Mathf.Max(_step, (_max - _min) / 40f); Slide(_value + dx * step, true); if (was != _value) Settled?.Invoke(_value); return true; }
    }

    /// <summary>On or off. The whole row is the target; the rocker at its right end shows which way it lies.</summary>
    public sealed class Switch : Control, IAnimated
    {
        readonly Sketch _draw; readonly Label _title, _note; bool _on, _over; public Action<bool> Changed; Glide _slide;
        public Switch(Element parent, string title, string note, bool on, Action<bool> changed) : base(parent, "Switch")
        {
            _on = on; Changed = changed; _slide.Jump(on ? 1f : 0f); _draw = new Sketch(this, "Rocker", Draw); _title = new Label(this, Type.Body, title); if (!string.IsNullOrEmpty(note)) _note = new Label(this, Type.Small, note).In(Kit.Ink.Dim).Wrapped();
        }
        public bool On { get => _on; set { if (_on == value) return; _on = value; _slide.To(value ? 1f : 0f, 0.12f); Kit.Animate(this); } }
        const float Rocker = 92f;
        /// <summary>Height this row needs at a width.</summary>
        public float Need(float w) => Mathf.Max(Kit.M.Touch, _title.Line + (_note != null ? _note.HeightAt(w - Rocker - 30f) + 4f : 0f) + 24f);
        protected override void Resized()
        {
            if (_title == null) return; _draw.Place(0f, 0f, W, H); float room = W - Rocker - 30f, note = _note != null ? _note.HeightAt(room) + 4f : 0f, top = (H - _title.Line - note) * 0.5f; _title.Place(0f, top, room, _title.Line); _note?.Place(0f, top + _title.Line + 2f, room, note); _draw.Redraw();
        }
        protected override void EnabledChanged() { _title.Color = Enabled ? Kit.Ink.Bone : Kit.Ink.Faint; _draw.Redraw(); }
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float x = w - Rocker, y = h * 0.5f - 20f, s = _slide.Value; Color32 ink = Enabled ? k.Bone : k.Faint; if (_over) pen.Fill(-10f, 0f, w + 20f, h, Ink.Fade(k.Bone, 0.1f));
            pen.Fill(x, y, Rocker, 40f, k.Raised); pen.Fill(x, y, Rocker * 0.5f + s * Rocker * 0.5f, 40f, Ink.Fade(ink, s * 0.28f)); pen.Frame(x, y, Rocker, 40f, _over ? ink : k.RuleStrong); float kx = x + 5f + s * (Rocker * 0.5f);
            // The knob is filled when on and hollow when off.
            if (s > 0.5f) { pen.Fill(kx, y + 5f, Rocker * 0.5f - 10f, 30f, ink); pen.Vert(kx + Rocker * 0.25f - 5f, y + 12f, y + 28f, k.Paper, 3f); } else { pen.Frame(kx, y + 5f, Rocker * 0.5f - 10f, 30f, k.Dim, 3f); pen.Ring(kx + Rocker * 0.25f - 5f, y + 20f, 6f, 2.4f, k.Dim); }
        }
        void Press(bool on) { if (_over == on) return; _over = on; if (on) Kit.Feel.Buzz(Platform.HapticKind.Tick, 0.5f); _draw.Redraw(); }
        public override void Down(Finger f) => Press(true);
        public override void Move(Finger f) { Vector2 p = f.In(this); Press(Inner.Distance(p.x, p.y) <= 34f); }
        public override void Up(Finger f) { bool was = _over; Press(false); if (was) Confirm(); }
        public override void Lost(Finger f) => Press(false);
        public override void Confirm() { On = !_on; Kit.Feel.Sound(Feel.Press, 0.6f); Changed?.Invoke(_on); }
        public override bool Nudge(int dx, int dy) { if (dx == 0 || dx > 0 == _on) return dx != 0; Confirm(); return true; }
        public bool Animate(float dt) { if (Dead) return false; if (_slide.Step(dt, Kit.Still)) _draw.Redraw(); return _slide.Moving; }
    }
}
