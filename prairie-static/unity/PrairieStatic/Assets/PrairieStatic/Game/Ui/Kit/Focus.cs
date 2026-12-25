using System.Collections.Generic;
using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Pad and keyboard on pages. The focused control wears four corner marks; a direction moves to the nearest control that way, measured from edge to edge
    /// so that long rows and small buttons both behave.
    /// </summary>
    public sealed class Focus
    {
        const PadButtons Any = PadButtons.Up | PadButtons.Down | PadButtons.Left | PadButtons.Right;
        readonly UiKit _kit; readonly Sketch _marks; readonly List<Control> _found = new List<Control>(128); Area _drawn; float _repeat; bool _dirty;
        public Control Current { get; private set; }
        /// <summary>Element whose controls the pad may reach: the page or sheet in front. Null: the pad drives the truck, not the interface.</summary>
        public Element Scope { get; private set; }

        internal Focus(UiKit kit, Element over) { _kit = kit; _marks = new Sketch(over, "Focus", Draw) { Shown = false }; }
        void Draw(Pen pen, float w, float h) { pen.Corners(0f, 0f, w, h, 22f, _kit.Ink.Bone, 4f); }

        public void SetScope(Element scope, Control first = null) { if (Scope == scope && first == null) return; Scope = scope; Set(first); }
        public void Set(Control c) { Current = c; _dirty = true; }

        public void Update(IPlatformInput input, float dt)
        {
            if (Current != null && (Current.Dead || !Current.Focusable || !Current.ShownInTree)) Current = null;
            bool pad = input.UsingPad && Scope != null && !Scope.Dead;
            if (pad)
            {
                if (Current == null) Current = First(); PadButtons go = input.Pressed & Any, held = input.Held & Any; Vector2 stick = input.MoveStick;
                if (held == 0 && stick.sqrMagnitude > 0.36f) held = Mathf.Abs(stick.x) > Mathf.Abs(stick.y) ? stick.x > 0f ? PadButtons.Right : PadButtons.Left : stick.y > 0f ? PadButtons.Up : PadButtons.Down;
                if (held == 0) _repeat = 0f; else { bool first = _repeat <= 0f; _repeat += dt; if (first) go = held; else if (_repeat > 0.42f) { _repeat -= 0.11f; go = held; } }
                if (go != 0) Go((go & PadButtons.Right) != 0 ? 1 : (go & PadButtons.Left) != 0 ? -1 : 0, (go & PadButtons.Down) != 0 ? 1 : (go & PadButtons.Up) != 0 ? -1 : 0);
                if ((input.Pressed & (PadButtons.Confirm | PadButtons.Action)) != 0 && Current != null) Current.Confirm();
            }
            if (Current == null || !pad) { _marks.Shown = false; return; }
            Area a = Current.FocusArea; a.X += Current.AbsX; a.Y += Current.AbsY; a = a.Grow(7f); _marks.Shown = true; if (_dirty || Mathf.Abs(a.X - _drawn.X) + Mathf.Abs(a.Y - _drawn.Y) + Mathf.Abs(a.W - _drawn.W) + Mathf.Abs(a.H - _drawn.H) > 0.1f) { _drawn = a; _dirty = false; _marks.Place(a); _marks.Redraw(); }
        }

        Control First()
        {
            Collect(); Control best = null; float score = float.MaxValue;
            for (int i = 0; i < _found.Count; i++) { Area a = _found[i].AbsArea; float s = a.Y * 3f + a.X; if (s < score) { score = s; best = _found[i]; } }
            _dirty = true; return best;
        }

        void Go(int dx, int dy)
        {
            if (Current != null && Current.Nudge(dx, dy)) { _dirty = true; return; }
            if (Current == null) return; Collect(); Area from = Current.AbsArea; Control best = null; float score = float.MaxValue;
            for (int i = 0; i < _found.Count; i++)
            {
                Control c = _found[i]; if (c == Current) continue; Area to = c.AbsArea;
                float along = dx > 0 ? to.X - from.Right : dx < 0 ? from.X - to.Right : dy > 0 ? to.Y - from.Bottom : from.Y - to.Bottom; float middle = dx != 0 ? (to.MidX - from.MidX) * dx : (to.MidY - from.MidY) * dy; if (middle < 6f) continue;
                float across = dx != 0 ? Mathf.Max(0f, Mathf.Max(to.Y - from.Bottom, from.Y - to.Bottom)) : Mathf.Max(0f, Mathf.Max(to.X - from.Right, from.X - to.Right)), skew = dx != 0 ? Mathf.Abs(to.MidY - from.MidY) : Mathf.Abs(to.MidX - from.MidX);
                float s = Mathf.Max(0f, along) + across * 3.5f + skew * 0.35f; if (s < score) { score = s; best = c; }
            }
            if (best == null) return; Current = best; _dirty = true; _kit.Feel.Detent(); for (Element e = best.Parent; e != null; e = e.Parent) if (e is Scroll sc) { sc.Reveal(best); break; }
        }

        void Collect() { _found.Clear(); if (Scope != null) Walk(Scope); }
        void Walk(Element e)
        {
            if (!e.Shown || e.Inert || e.Dead) return; if (e is Control c && c.Focusable && !(e is Scroll) && c.W > 0f) _found.Add(c); for (int i = 0; i < e.Kids.Count; i++) Walk(e.Kids[i]);
        }
    }
}
