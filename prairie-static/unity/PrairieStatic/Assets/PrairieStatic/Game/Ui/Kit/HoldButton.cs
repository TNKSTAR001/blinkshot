using System;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// For choices that cannot be taken back while everything is moving: hold for a moment and it fills up. A brush of the hand does nothing, and there is no second question to answer.
    /// </summary>
    public sealed class HoldButton : Control
    {
        public const float Seconds = 0.6f; readonly Sketch _back; readonly Label _title, _detail; readonly Glyph _mark; float _held = -1f, _shown = -1f; bool _done; public Action Chosen; readonly string _reason; const float Left = 74f;
        public HoldButton(Element parent, Glyph mark, string title, string detail, string reason, Action chosen) : base(parent, title)
        {
            _mark = mark; Chosen = chosen; _reason = reason; Sticky = true; _back = new Sketch(this, "Back", Draw); _title = new Label(this, Type.Strong, title, limit: 1.45f).Wrapped(); _detail = new Label(this, Type.Small, reason ?? detail, limit: 1.35f).In(Kit.Ink.Dim).Wrapped(); if (reason != null) { Enabled = false; _title.Color = Kit.Ink.Faint; }
        }
        public float Need(float w) => Mathf.Max(Kit.M.Touch, _title.HeightAt(w - Left - 16f) + _detail.HeightAt(w - Left - 16f) + 24f);
        protected override void Resized() { if (_title == null) return; _back.Place(0f, 0f, W, H); float w = W - Left - 16f, a = _title.HeightAt(w), b = _detail.HeightAt(w), y = (H - a - b) * 0.5f; _title.Place(Left, y, w, a); _detail.Place(Left, y + a, w, b); _back.Redraw(); }
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float u = Mathf.Clamp01(_held); pen.Fill(0f, 0f, w, h, k.Raised); if (u > 0f) pen.Fill(0f, 0f, w * u, h, Ink.Fade(k.Bone, 0.3f)); pen.Frame(0f, 0f, w, h, _held >= 0f ? k.Bone : _reason != null ? k.Rule : k.RuleStrong, _held >= 0f ? 2.4f : 1.4f); pen.Icon(_mark, 37f, h * 0.5f, 34f, _reason != null ? k.Faint : k.Bone); if (u > 0f) pen.Vert(w * u, 0f, h, k.Bone, 3f);
        }
        /// <summary>Once per frame while shown.</summary>
        public void Step(float dt) { if (_held < 0f || _done) return; _held += dt / Seconds; if (_held >= 1f) { _done = true; Kit.Feel.Buzz(Platform.HapticKind.Select, 0.8f); Kit.Feel.Sound(Feel.Press); Chosen?.Invoke(); } if (Mathf.Abs(_held - _shown) > 0.02f) { _shown = _held; _back.Redraw(); } }
        public override void Down(Finger f) { _held = 0f; _done = false; Kit.Feel.Buzz(Platform.HapticKind.Tick, 0.5f); _back.Redraw(); }
        public override void Move(Finger f) { Vector2 p = f.In(this); if (Inner.Distance(p.x, p.y) > 40f) Lost(f); }
        public override void Up(Finger f) => Lost(f);
        public override void Lost(Finger f) { _held = -1f; _shown = -1f; _back.Redraw(); }
        public override void Confirm() { Chosen?.Invoke(); }
    }
}
