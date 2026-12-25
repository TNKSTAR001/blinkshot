using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// The steering ring. Take hold of it anywhere and move the thumb along the arc; it does not jump to where you touched. Let go and the front wheels pull it straight, faster at speed.
    /// The ring's foot runs off the screen, which leaves a big easy arc without covering the road.
    /// </summary>
    public sealed class Wheel : Control
    {
        /// <summary>How far the ring turns to either side for full lock.</summary>
        public const float Lock = 125f * Mathf.Deg2Rad;
        readonly Sketch _ring, _spokes; float _angle, _drawn = float.NaN; bool _held, _atStop; readonly float _r; float _shareDrawn = -1f;
        /// <summary>Share of full lock that a turn to the stop asks for: all at walking pace, a third on the highway.</summary>
        public float Authority = 1f;
        /// <summary>Speed, m/s, for the pull back to straight.</summary>
        public float Speed;
        public float Steer { get; private set; }

        public Wheel(Element parent, float radius) : base(parent, "Wheel") { _r = radius; Sticky = true; Margin = 0f; _ring = new Sketch(this, "Ring", DrawRing); _spokes = new Sketch(this, "Spokes", DrawSpokes); _spokes.Isolate(); }
        public bool Held => _held;
        public override bool Focusable => false;
        protected override void Resized() { if (_ring == null) return; _ring.Place(0f, 0f, W, H); _spokes.Place(0f, 0f, W, H); }
        public override bool Hit(float x, float y) { float dx = x - W * 0.5f, dy = y - _r, d = Mathf.Sqrt(dx * dx + dy * dy); return d < _r * 1.12f && y < H; }

        float Hollow => _r * 0.7f;
        void DrawRing(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float c = w * 0.5f; pen.Sector(c, _r, Hollow, _r, 0f, Mathf.PI * 2f, _held ? k.Plate : k.PlateLight); pen.Ring(c, _r, _r - 1f, 2f, _held ? k.Bone : k.RuleStrong); pen.Ring(c, _r, Hollow, 1.4f, k.Rule);
            for (int i = -10; i <= 10; i++) { float a = i * 12.5f * Mathf.Deg2Rad; bool big = i % 5 == 0; pen.Spoke(c, _r, _r - (big ? 17f : 9f), _r - 2f, a, big ? 2.4f : 1.4f, big ? k.Dim : k.RuleStrong); }
        }
        void DrawSpokes(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float c = w * 0.5f, a = _angle, mid = (_r + Hollow) * 0.5f, band = _r - Hollow; Color32 ink = _held ? k.Bone : k.Dim;
            // A strip of tape at twelve o'clock, the way rally drivers mark straight ahead.
            pen.Sector(c, _r, Hollow + 3f, _r - 3f, a - 0.062f, a + 0.062f, ink); for (int i = 1; i <= 3; i++) { float s = a + (i == 1 ? -Mathf.PI * 0.5f : i == 2 ? Mathf.PI * 0.5f : Mathf.PI); pen.Spoke(c, _r, _r * 0.33f, Hollow - 2f, s, 5f, Ink.Fade(ink, 0.7f)); }
            pen.Arc(c, _r, mid, a - 1.95f, a - 1.25f, band * 0.34f, Ink.Fade(ink, 0.32f)); pen.Arc(c, _r, mid, a + 1.25f, a + 1.95f, band * 0.34f, Ink.Fade(ink, 0.32f));
            // How much of the lock the road will take right now.
            float reach = Lock; pen.Arc(c, _r, _r + 9f, 0f, Mathf.Clamp(a, -reach, reach), 3f, k.Bone);
        }

        public override void Down(Finger f) { _held = true; _ring.Redraw(); Kit.Feel.Buzz(HapticKind.Tick, 0.4f); }
        public override void Move(Finger f)
        {
            Vector2 p = f.In(this); float x = p.x - W * 0.5f, y = p.y - _r, px = x - f.Delta.x, py = y - f.Delta.y, l = Mathf.Max(Mathf.Sqrt(x * x + y * y), _r * 0.55f), pl = Mathf.Max(Mathf.Sqrt(px * px + py * py), _r * 0.55f);
            // Turning angle of the thumb about the middle; near the middle it is damped so a slip across the hub does not spin the ring.
            float turn = (px * y - py * x) / (l * pl); _angle = Mathf.Clamp(_angle + Mathf.Asin(Mathf.Clamp(turn, -1f, 1f)), -Lock, Lock); bool stop = Mathf.Abs(_angle) >= Lock - 0.001f; if (stop && !_atStop) Kit.Feel.Buzz(HapticKind.Heavy, 0.35f); _atStop = stop;
        }
        public override void Up(Finger f) => Lost(f);
        public override void Lost(Finger f) { _held = false; _ring.Redraw(); }

        /// <summary>Once per frame.</summary>
        public void Step(float dt)
        {
            if (!_held && _angle != 0f) { float rate = Mathf.Lerp(3.2f, 9f, Mathf.Clamp01(Mathf.Abs(Speed) / 20f)); _angle = Mathf.MoveTowards(_angle, 0f, rate * dt); }
            float u = _angle / Lock; Steer = Mathf.Sign(u) * Mathf.Pow(Mathf.Abs(u), 1.25f) * Authority; if (Mathf.Abs(_angle - _drawn) > 0.004f || float.IsNaN(_drawn) || Mathf.Abs(Authority - _shareDrawn) > 0.02f) { _drawn = _angle; _shareDrawn = Authority; _spokes.Redraw(); }
        }
        /// <summary>The truck is being steered by something else (pad, script): show it.</summary>
        public void Follow(float steer) { if (_held) return; float u = Mathf.Clamp(steer / Mathf.Max(0.05f, Authority), -1f, 1f); _angle = Mathf.Sign(u) * Mathf.Pow(Mathf.Abs(u), 0.8f) * Lock; }
        /// <summary>Same share as the pad uses.</summary>
        public static float Share(float speed) => Mathf.Lerp(1f, 0.34f, Mathf.Clamp01((Mathf.Abs(speed) - 4f) / 24f));
        public void Reset() { _held = false; _angle = 0f; Steer = 0f; _ring.Redraw(); _spokes.Redraw(); }
    }

    /// <summary>Steering as a sliding bar, for thumbs that would rather go sideways.</summary>
    public sealed class SteerBar : Control
    {
        readonly Sketch _draw; float _at, _grab, _shown = float.NaN; bool _held; public float Authority = 1f, Speed; public float Steer { get; private set; }
        public SteerBar(Element parent) : base(parent, "Steering bar") { Sticky = true; _draw = new Sketch(this, "Bar", Draw); _draw.Isolate(); Margin = 30f; }
        public override bool Focusable => false; public override bool HoldsHorizontal => true;
        public bool Held => _held;
        protected override void Resized() { _draw?.Place(0f, 0f, W, H); _draw?.Redraw(); }
        float Half => W * 0.5f - 46f;
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float c = w * 0.5f, x = c + _at * Half; pen.Fill(0f, 0f, w, h, _held ? k.Plate : k.PlateLight); pen.Frame(0f, 0f, w, h, _held ? k.Bone : k.RuleStrong); pen.H(46f, w - 46f, h * 0.5f, k.RuleStrong, 2f); pen.Ticks(46f, w - 46f, h * 0.5f + 5f, Half / 10f, 7f, 5, 14f, k.RuleStrong);
            pen.Fill(Mathf.Min(c, x), h * 0.5f - 2f, Mathf.Abs(x - c), 5f, k.Bone); pen.Fill(x - 34f, 9f, 68f, h - 18f, _held ? k.Bone : k.Dim); for (int i = -1; i <= 1; i++) pen.Vert(x + i * 12f, h * 0.32f, h * 0.68f, k.Paper, 2.4f);
        }
        public override void Down(Finger f) { _held = true; _grab = _at * Half - (f.In(this).x - W * 0.5f); if (Mathf.Abs(_grab) > 60f) _grab = 0f; Move(f); Kit.Feel.Buzz(HapticKind.Tick, 0.4f); }
        public override void Move(Finger f) => _at = Mathf.Clamp((f.In(this).x - W * 0.5f + _grab) / Half, -1f, 1f);
        public override void Up(Finger f) => Lost(f);
        public override void Lost(Finger f) { _held = false; _shown = float.NaN; }
        public void Step(float dt)
        {
            if (!_held) _at = Mathf.MoveTowards(_at, 0f, Mathf.Lerp(1.5f, 4.5f, Mathf.Clamp01(Mathf.Abs(Speed) / 20f)) * dt); Steer = Mathf.Sign(_at) * Mathf.Pow(Mathf.Abs(_at), 1.3f) * Authority; if (!(Mathf.Abs(_at - _shown) < 0.003f)) { _shown = _at; _draw.Redraw(); }
        }
        public void Follow(float steer) { if (!_held) _at = Mathf.Clamp(steer / Mathf.Max(0.05f, Authority), -1f, 1f); }
        public void Reset() { _held = false; _at = 0f; Steer = 0f; _shown = float.NaN; }
    }

    /// <summary>Tilt steering needs no touch, only something to see: a level that rolls with the phone.</summary>
    public sealed class TiltGauge : Element
    {
        readonly Sketch _draw; float _roll, _steer; bool _has;
        public TiltGauge(Element parent) : base(parent, "Tilt") { _draw = new Sketch(this, "Level", Draw); _draw.Isolate(); }
        protected override void Resized() { _draw?.Place(0f, 0f, W, H); }
        void Draw(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float cx = w * 0.5f, cy = h * 0.5f, r = Mathf.Min(w, h) * 0.5f - 6f; pen.Disc(cx, cy, r, k.PlateLight); pen.Ring(cx, cy, r, 1.6f, k.RuleStrong); for (int i = -4; i <= 4; i++) { float a = i * 8f * Mathf.Deg2Rad; pen.Spoke(cx, cy, r - (i % 4 == 0 ? 14f : 8f), r - 2f, a, 1.6f, k.Dim); }
            if (!_has) { pen.Line(cx - r * 0.4f, cy, cx + r * 0.4f, cy, 3f, k.Faint); return; }
            float s = Mathf.Sin(_roll), c = Mathf.Cos(_roll); pen.Line(cx - c * r * 0.72f, cy - s * r * 0.72f, cx + c * r * 0.72f, cy + s * r * 0.72f, 4f, k.Bone); pen.Spoke(cx, cy, 0f, r * 0.3f, _roll, 4f, k.Bone); pen.Arc(cx, cy, r + 5f, 0f, _steer * 1.4f, 3f, k.Bone);
        }
        public void Show(float roll, float steer, bool has) { if (has == _has && Mathf.Abs(roll - _roll) < 0.006f && Mathf.Abs(steer - _steer) < 0.01f) return; _roll = roll; _steer = steer; _has = has; _draw.Redraw(); }
    }
}
