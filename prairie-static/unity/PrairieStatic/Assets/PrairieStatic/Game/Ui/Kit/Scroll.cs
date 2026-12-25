using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// A window onto something longer than itself. Follows the finger exactly, coasts a little, and gives at the ends. Buttons inside work until the finger has clearly
    /// started to scroll. A short bar on a hairline shows where you are.
    /// </summary>
    public sealed class Scroll : Control, IAnimated
    {
        public readonly Element Content; readonly Sketch _mark; public readonly bool Across; float _length, _position, _speed; bool _held; Glide _travel;
        /// <summary>Called after the position or the size changes.</summary>
        public Action Moved;
        public Scroll(Element parent, string name, bool across = false) : base(parent, name) { Across = across; Mask(); Content = new Element(this, "Content"); _mark = new Sketch(this, "Mark", DrawMark); Margin = 0f; Backdrop = true; }

        float View => Across ? W : H;
        float Max => Mathf.Max(0f, _length - View);
        public float Position => _position;
        public bool CanScrollDown => !Across && _length > H + 1f;
        public bool CanScrollAcross => Across && _length > W + 1f;
        public override bool Focusable => false;
        /// <summary>Length of what is inside. Set after filling it.</summary>
        public float Length { get => _length; set { _length = value; Set(_position); } }
        public void To(float position) { _speed = 0f; _travel.Jump(position); Set(position); }
        public void ToEnd() => To(Max);
        public bool AtEnd => _position >= Max - 8f;

        protected override void Resized() { if (_mark == null) return; if (Across) _mark.Place(0f, H - 6f, W, 6f); else _mark.Place(W - 6f, 0f, 6f, H); Set(_position); }
        void Set(float p) { _position = p; float s = -Kit.M.Snap(p); if (Across) Content.Place(s, 0f, Mathf.Max(W, _length), H); else Content.Place(0f, s, W, Mathf.Max(H, _length)); _mark.Redraw(); Moved?.Invoke(); }

        void DrawMark(Pen pen, float w, float h)
        {
            if (Max <= 1f) return; Ink k = Kit.Ink; float view = View, part = view / _length, at = Mathf.Clamp01(_position / Max) * (1f - part);
            if (Across) { pen.H(0f, w, h - 1f, k.Rule); pen.Fill(at * w, h - 4f, part * w, 4f, k.Dim); } else { pen.Vert(w - 1f, 0f, h, k.Rule); pen.Fill(w - 4f, at * h, 4f, part * h, k.Dim); }
        }

        public override void Down(Finger f) { _held = true; _speed = 0f; _travel.Jump(_position); }
        public override void Move(Finger f)
        {
            float d = -(Across ? f.Delta.x : f.Delta.y); if (_position < 0f && d < 0f || _position > Max && d > 0f) d *= 0.4f; if (d != 0f) Set(Mathf.Clamp(_position + d, -View * 0.35f, Max + View * 0.35f));
        }
        public override void Up(Finger f) { _held = false; _speed = Kit.Still ? 0f : Mathf.Clamp(-(Across ? f.Velocity.x : f.Velocity.y), -5200f, 5200f); if (Mathf.Abs(_speed) < 60f) _speed = 0f; Kit.Animate(this); }
        public override void Lost(Finger f) { _held = false; _speed = 0f; Kit.Animate(this); }

        public bool Animate(float dt)
        {
            if (Dead || _held) return false;
            if (_travel.Moving) { _travel.Step(dt, Kit.Still); Set(_travel.Value); return _travel.Moving; }
            float over = _position < 0f ? _position : _position > Max ? _position - Max : 0f;
            if (over != 0f) { _speed = 0f; float left = Kit.Still || Mathf.Abs(over) < 0.8f ? 0f : over * Mathf.Exp(-dt * 16f); Set(_position - over + left); return left != 0f; }
            if (_speed == 0f) return false; _speed *= Mathf.Exp(-dt * 3.4f); if (Mathf.Abs(_speed) < 14f) _speed = 0f; Set(_position + _speed * dt); return true;
        }

        /// <summary>Brings a control into view, for the pad.</summary>
        public void Reveal(Element e)
        {
            float a = 0f; for (Element k = e; k != null && k != Content; k = k.Parent) a += Across ? k.X : k.Y; float b = a + (Across ? e.W : e.H), margin = 40f, to = _position; if (a - margin < _position) to = a - margin; else if (b + margin > _position + View) to = b + margin - View;
            to = Mathf.Clamp(to, 0f, Max); if (Mathf.Abs(to - _position) < 1f) return; _travel.Jump(_position); _travel.To(to, 0.18f); Kit.Animate(this);
        }
    }

    /// <summary>
    /// A long list with only as many rows as fit on the page. Rows may differ in height; a row that scrolls out at one end comes back at the other with new content.
    /// </summary>
    public sealed class ListView
    {
        public readonly Scroll Scroll; readonly Func<Element, Element> _make; readonly Action<Element, int> _bind; readonly Func<int, float> _height;
        readonly List<Element> _free = new List<Element>(), _rows = new List<Element>(); readonly List<int> _index = new List<int>(); float[] _tops = new float[1]; int _count; public float Pad;

        /// <summary>make: builds an empty row inside the given parent. bind: fills a row with item i, already placed and sized. height: height of item i.</summary>
        public ListView(Scroll scroll, Func<Element, Element> make, Action<Element, int> bind, Func<int, float> height) { Scroll = scroll; _make = make; _bind = bind; _height = height; scroll.Moved = Update; }
        public int Count => _count;

        /// <summary>The number of items or their heights changed. keepEnd: a log that was showing its newest entry goes on showing it.</summary>
        public void Reload(int count, bool keepEnd = false)
        {
            bool end = keepEnd && (_count == 0 || Scroll.AtEnd); _count = count; if (_tops.Length < count + 1) _tops = new float[Mathf.NextPowerOfTwo(count + 1)]; float y = Pad; for (int i = 0; i < count; i++) { _tops[i] = y; y += _height(i); }
            _tops[count] = y; for (int i = _rows.Count - 1; i >= 0; i--) Free(i); Scroll.Length = y + Pad; if (end) Scroll.ToEnd(); else Update();
        }
        /// <summary>Fills visible rows again without moving anything.</summary>
        public void Refresh() { for (int i = 0; i < _rows.Count; i++) _bind(_rows[i], _index[i]); }

        void Free(int slot) { Element r = _rows[slot]; r.Shown = false; _free.Add(r); _rows.RemoveAt(slot); _index.RemoveAt(slot); }
        void Update()
        {
            if (Scroll.W <= 0f) return; float from = Scroll.Position - 20f, to = Scroll.Position + Scroll.H + 20f; int first = 0, last = _count; while (first < last) { int m = (first + last) / 2; if (_tops[m + 1] < from) first = m + 1; else last = m; }
            last = first; while (last < _count && _tops[last] <= to) last++;
            for (int i = _rows.Count - 1; i >= 0; i--) if (_index[i] < first || _index[i] >= last) Free(i);
            for (int i = first; i < last; i++)
            {
                if (_index.Contains(i)) continue; Element r; if (_free.Count > 0) { r = _free[_free.Count - 1]; _free.RemoveAt(_free.Count - 1); r.Shown = true; } else r = _make(Scroll.Content);
                _rows.Add(r); _index.Add(i); r.Place(0f, _tops[i], Scroll.W - 14f, _tops[i + 1] - _tops[i]); _bind(r, i);
            }
        }
    }
}
