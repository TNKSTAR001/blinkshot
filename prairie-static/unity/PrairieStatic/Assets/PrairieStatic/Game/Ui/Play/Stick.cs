using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Walking. The stick appears where the thumb lands and follows if the thumb wanders off; pushed well past its rim it locks into a run until the thumb comes back.</summary>
    public sealed class Stick : Control
    {
        readonly Sketch _draw; Vector2 _middle, _at; float _radius; bool _held; public Vector2 Value { get; private set; } public bool Running { get; private set; } Vector2 _home;
        public Stick(Element parent, float radius) : base(parent, "Stick") { _radius = radius; Sticky = true; Margin = 0f; Backdrop = true; _draw = new Sketch(this, "Ring", Draw); _draw.Isolate(); }
        public override bool Focusable => false; public override bool HoldsHorizontal => true; public override bool HoldsVertical => true;
        protected override void Resized() { if (_draw == null) return; _draw.Place(0f, 0f, W, H); Metrics m = Kit.M; _home = new Vector2(m.Mirrored ? W - (m.Width - m.Safe.Right) - _radius - 70f : m.Safe.X + _radius + 70f, H - _radius - 58f); if (!_held) _middle = _at = _home; _draw.Redraw(); }
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float r = _radius; float a = _held ? 1f : 0.62f; pen.Sector(_middle.x, _middle.y, r * 0.74f, r, 0f, Mathf.PI * 2f, Ink.Fade(k.PlateLight, a)); pen.Ring(_middle.x, _middle.y, r, 2f, Ink.Fade(k.Bone, _held ? 0.9f : 0.5f));
            for (int i = 0; i < 24; i++) pen.Spoke(_middle.x, _middle.y, r - (i % 6 == 0 ? 15f : 7f), r - 2f, i * Mathf.PI / 12f, i % 6 == 0 ? 2.4f : 1.4f, Ink.Fade(k.Dim, a)); if (Running) pen.Icon(Glyph.Sprint, _middle.x, _middle.y - r - 34f, 44f, k.Bone, 4f, -Mathf.PI * 0.5f);
            pen.Disc(_at.x, _at.y, r * 0.36f, _held ? k.Bone : Ink.Fade(k.Bone, 0.42f)); if (!_held) return; Vector2 d = _at - _middle; if (d.sqrMagnitude > 100f) pen.Line(_middle.x, _middle.y, _at.x, _at.y, 2f, k.RuleStrong);
        }
        public override void Down(Finger f)
        {
            _held = true; Metrics m = Kit.M; Vector2 p = f.In(this); float r = _radius; _middle = new Vector2(Mathf.Clamp(p.x, Mathf.Min(r + 8f, W * 0.5f), Mathf.Max(W - r - 8f, W * 0.5f)), Mathf.Clamp(p.y, r + 8f, H - r - 8f)); _at = p; Running = false; Set(); Kit.Feel.Buzz(HapticKind.Tick, 0.35f);
        }
        public override void Move(Finger f)
        {
            _at = f.In(this); Vector2 d = _at - _middle; float l = d.magnitude; if (l > _radius * 1.7f) _middle += d * ((l - _radius * 1.7f) / l); Set();
        }
        void Set()
        {
            Vector2 d = (_at - _middle) / (_radius * 0.86f); float l = d.magnitude, v = Mathf.Clamp01((l - 0.12f) / 0.88f); v = v * (0.45f + 0.55f * v); Value = l > 0.001f ? new Vector2(d.x, -d.y) / l * v : Vector2.zero; bool past = l > 1.42f && -d.y > Mathf.Abs(d.x) * 0.6f;
            if (past && !Running) { Running = true; Kit.Feel.Buzz(HapticKind.Select, 0.5f); } else if (Running && l < 0.8f) Running = false; _draw.Redraw();
        }
        public override void Up(Finger f) => Lost(f);
        public override void Lost(Finger f) => Reset();
        public void Reset() { _held = false; Running = false; Value = Vector2.zero; _middle = _at = _home; _draw.Redraw(); }
    }

    /// <summary>Everything that is not a control: drag to look, pinch to zoom while the camera is up.</summary>
    public sealed class LookPad : Control
    {
        Finger _one, _two; float _spread; Vector2 _look; float _zoom = 1f;
        public bool Zooms;
        public LookPad(Element parent) : base(parent, "Look") { Margin = 0f; Backdrop = true; }
        public override bool Focusable => false; public override bool HoldsHorizontal => true; public override bool HoldsVertical => true;
        public bool Held => _one != null;
        /// <summary>Movement since the last call, units.</summary>
        public Vector2 TakeLook() { Vector2 l = _look; _look = Vector2.zero; return l; }
        /// <summary>Pinch since the last call: 1 = none.</summary>
        public float TakeZoom() { float z = _zoom; _zoom = 1f; return z; }
        public override void Down(Finger f) { if (_one == null) _one = f; else if (_two == null) { _two = f; _spread = Vector2.Distance(_one.At, _two.At); } }
        public override void Move(Finger f)
        {
            if (Zooms && _two != null && _one != null) { float s = Vector2.Distance(_one.At, _two.At); if (_spread > 20f && s > 20f) _zoom *= s / _spread; _spread = s; _look += f.Delta * 0.5f; return; }
            if (f == _one) _look += f.Delta;
        }
        public override void Up(Finger f) => Lost(f);
        public override void Lost(Finger f) { if (f == _one) { _one = _two; _two = null; } else if (f == _two) _two = null; }
        public void Reset() { _one = _two = null; _look = Vector2.zero; _zoom = 1f; }
    }
}
