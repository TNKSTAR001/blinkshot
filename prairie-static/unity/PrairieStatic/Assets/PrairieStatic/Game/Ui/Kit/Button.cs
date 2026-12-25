using System;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    public enum ButtonKind : byte
    {
        /// <summary>Framed, for pages.</summary>
        Plate,
        /// <summary>Solid ink: the one thing the page is for.</summary>
        Primary,
        /// <summary>No frame until touched.</summary>
        Quiet,
        /// <summary>In play: a dark tab with a mark above a short word.</summary>
        Tool,
        /// <summary>Framed in red: cannot be undone.</summary>
        Danger
    }

    /// <summary>
    /// A press stamps the button: paper and ink swap at once and swap back as the thumb leaves. The press counts when the finger lifts on the button;
    /// sliding off cancels it and sliding back takes it up again.
    /// </summary>
    public class Button : Control, IAnimated
    {
        /// <summary>How far a finger may drift outside before the press is off, in units. Generous, because the truck shakes.</summary>
        const float Drift = 34f;

        public Action Clicked; public readonly ButtonKind Kind; readonly Sketch _back; public readonly Label Caption; Label _sub, _value; Glyph _glyph; bool _on, _over, _attention; Glide _press; float _progress = -1f; float _glyphTurn;
        /// <summary>Why it is switched off, told when someone taps it anyway.</summary>
        public string Reason;
        public bool LeftAligned; public float GlyphSize; public string Sound = Feel.Press; public Color32? InkOverride;

        public Button(Element parent, string text, ButtonKind kind = ButtonKind.Plate, Glyph glyph = Glyph.None, Action clicked = null) : base(parent, text ?? "Button")
        {
            Kind = kind; _glyph = glyph; Clicked = clicked; _back = new Sketch(this, "Back", Draw); Caption = new Label(this, kind == ButtonKind.Tool ? Type.Tiny : Type.Button, text, TextAlignmentOptions.Center, kind == ButtonKind.Tool ? 1.25f : 1.45f); GlyphSize = kind == ButtonKind.Tool ? 40f : 32f; Recolor();
        }

        public string Text { get => Caption.Text; set { if (Caption.Text == value) return; Caption.Text = value; Arrange(); } }
        public Glyph Glyph { get => _glyph; set { if (_glyph == value) return; _glyph = value; Arrange(); _back.Redraw(); } }
        /// <summary>Rotation of the mark, radians.</summary>
        public float GlyphTurn { set { if (Mathf.Abs(_glyphTurn - value) < 0.01f) return; _glyphTurn = value; _back.Redraw(); } }
        /// <summary>A switch that is on: a thick bar along the foot, so it does not depend on colour.</summary>
        public bool On { get => _on; set { if (_on == value) return; _on = value; Recolor(); _back.Redraw(); } }
        /// <summary>Amber edge: worth a look, never a demand.</summary>
        public bool Attention { get => _attention; set { if (_attention == value) return; _attention = value; _back.Redraw(); } }
        /// <summary>0..1 fills the button from the left while something takes time; below 0 shows nothing.</summary>
        public float Progress { set { if (Mathf.Abs(value - _progress) < 0.004f) return; _progress = value; _back.Redraw(); } }
        public Button Left() { LeftAligned = true; Arrange(); return this; }
        /// <summary>Second line in smaller type.</summary>
        public string Sub { set { if (_sub == null) { if (string.IsNullOrEmpty(value)) return; _sub = new Label(this, Type.Small, null, TextAlignmentOptions.Left, 1.45f); } if (_sub.Text == value) return; _sub.Text = value; Recolor(); Arrange(); } }
        /// <summary>Reading at the right end.</summary>
        public string Value { set { if (_value == null) { if (value == null) return; _value = new Label(this, Type.Value, null, TextAlignmentOptions.Right, 1.45f); } if (_value.Text == value) return; _value.Text = value; Recolor(); Arrange(); } }
        public bool Pressed => _over;

        protected override void Resized() => Arrange();
        void Arrange()
        {
            if (_back == null) return; _back.Place(0f, 0f, W, H); _back.Redraw(); float line = Caption.Line; bool text = !string.IsNullOrEmpty(Caption.Text);
            if (Kind == ButtonKind.Tool) { Caption.Align = TextAlignmentOptions.Center; float foot = text ? line + 3f : 0f; Caption.Place(-20f, H - foot - 5f, W + 40f, line); return; }
            float pad = LeftAligned ? 20f : 0f, icon = _glyph != Glyph.None ? GlyphSize + 14f : 0f;
            if (LeftAligned)
            {
                Caption.Align = TextAlignmentOptions.Left; float right = _value != null ? 170f : 0f; bool two = _sub != null && !string.IsNullOrEmpty(_sub.Text);
                if (two) { float total = line + _sub.Line, top = (H - total) * 0.5f; Caption.Place(pad + icon, top, W - pad * 2f - icon - right, line); _sub.Align = TextAlignmentOptions.Left; _sub.Place(pad + icon, top + line, W - pad * 2f - icon - right, _sub.Line); }
                else Caption.Place(pad + icon, (H - line) * 0.5f, W - pad * 2f - icon - right, line);
                _value?.Place(W - pad - right, (H - _value.Line) * 0.5f, right, _value.Line);
            }
            else if (_sub != null && !string.IsNullOrEmpty(_sub.Text))
            {
                float total = line + _sub.Line, top = (H - total) * 0.5f; Caption.Align = TextAlignmentOptions.Center; Caption.Place(icon * 0.5f, top, W - icon * 0.5f, line); _sub.Align = TextAlignmentOptions.Center; _sub.Place(0f, top + line, W, _sub.Line);
            }
            else { Caption.Align = TextAlignmentOptions.Center; Caption.Place(icon * 0.5f, (H - line) * 0.5f, W - icon * 0.5f, line); }
        }

        Color32 InkNow()
        {
            Ink k = Kit.Ink; if (!Enabled) return k.Faint; Color32 rest = Kind == ButtonKind.Primary ? k.Paper : Kind == ButtonKind.Danger ? k.Red : InkOverride ?? k.Bone; return Ink.Mix(rest, k.Paper, Kind == ButtonKind.Primary ? 0f : _press.Value);
        }
        void Recolor()
        {
            Color32 ink = InkNow(); Caption.Color = ink; if (_sub != null) _sub.Color = Enabled ? Ink.Mix(Kind == ButtonKind.Primary ? Kit.Ink.Track : Kit.Ink.Dim, Kit.Ink.Paper, _press.Value) : Kit.Ink.Faint; if (_value != null) _value.Color = ink;
        }
        protected override void EnabledChanged() { _over = false; _press.Jump(0f); Recolor(); _back.Redraw(); }

        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float p = _press.Value; Color32 ink = InkNow();
            switch (Kind)
            {
                case ButtonKind.Primary: pen.Fill(0f, 0f, w, h, Enabled ? Ink.Mix(k.Bone, k.Faint, p * 0.6f) : k.Track); break;
                case ButtonKind.Quiet: if (p > 0f) pen.Fill(0f, 0f, w, h, Ink.Fade(k.Bone, p)); else if (_on) pen.Fill(0f, 0f, w, h, k.Selected); break;
                case ButtonKind.Tool: pen.Fill(0f, 0f, w, h, Ink.Mix(k.PlateLight, k.Bone, p)); break;
                default: pen.Fill(0f, 0f, w, h, Ink.Mix(k.Raised, Kind == ButtonKind.Danger ? k.Red : k.Bone, p)); pen.Frame(0f, 0f, w, h, Enabled ? Kind == ButtonKind.Danger ? k.Red : k.RuleStrong : k.Rule); break;
            }
            if (_progress >= 0f) pen.Fill(0f, 0f, w * Mathf.Clamp01(_progress), h, Ink.Fade(Kind == ButtonKind.Primary ? k.Paper : k.Bone, 0.28f));
            if (_on && Kind != ButtonKind.Primary) { if (Kind == ButtonKind.Quiet) pen.Fill(0f, 0f, 6f, h, ink); else pen.Fill(0f, h - 6f, w, 6f, ink); }
            if (_attention && p < 0.5f) pen.Frame(0f, 0f, w, h, k.Amber, 4f);
            if (_glyph == Glyph.None) return;
            if (Kind == ButtonKind.Tool) { float foot = string.IsNullOrEmpty(Caption.Text) ? 0f : Caption.Line; pen.Icon(_glyph, w * 0.5f, (h - foot) * 0.5f + p, GlyphSize, ink, 0f, _glyphTurn); }
            else if (LeftAligned) pen.Icon(_glyph, 20f + GlyphSize * 0.5f, h * 0.5f, GlyphSize, ink, 0f, _glyphTurn);
            else if (string.IsNullOrEmpty(Caption.Text)) pen.Icon(_glyph, w * 0.5f, h * 0.5f, GlyphSize, ink, 0f, _glyphTurn);
            else { float half = Caption.TextWidthCached * 0.5f; pen.Icon(_glyph, w * 0.5f + (GlyphSize + 14f) * 0.25f - half - 14f - GlyphSize * 0.25f, h * 0.5f, GlyphSize, ink, 0f, _glyphTurn); }
        }

        void Press(bool on) { if (_over == on) return; _over = on; if (on) { _press.Jump(1f); Kit.Feel.Buzz(Platform.HapticKind.Tick, 0.6f); } else { _press.To(0f, 0.16f); Kit.Animate(this); } Recolor(); _back.Redraw(); }
        public bool Animate(float dt) { bool moved = _press.Step(dt, Kit.Still); if (moved && !Dead) { Recolor(); _back.Redraw(); } return _press.Moving && !Dead; }

        public override void Down(Finger f) { Press(true); }
        public override void Move(Finger f) { Vector2 p = f.In(this); Press(Inner.Distance(p.x, p.y) <= Drift); }
        public override void Up(Finger f) { bool was = _over; Press(false); if (was) Fire(); }
        public override void Lost(Finger f) => Press(false);
        public override void Confirm() { _press.Jump(1f); _press.To(0f, 0.2f); Kit.Animate(this); Fire(); }
        void Fire() { if (!string.IsNullOrEmpty(Sound)) Kit.Feel.Sound(Sound, 0.7f); Clicked?.Invoke(); }
    }
}
