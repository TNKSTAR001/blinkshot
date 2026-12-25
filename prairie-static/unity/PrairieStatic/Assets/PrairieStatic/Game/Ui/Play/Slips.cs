using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Paper slips under the strip: what is wrong and what to do about it, one or two at a time. A slip stays long enough to read twice, then tucks itself away; a red one stays until the trouble does.
    /// </summary>
    public sealed class Slips
    {
        sealed class Slip : IAnimated
        {
            public int Key; public readonly Element Root; readonly Sketch _plate; readonly UiKit _kit; readonly Glyph _mark; readonly Color32 _color; public float Until, Height; Glide _in = new Glide(0f); public float Y = float.NaN, Want; public bool Leaving; readonly bool _fromRight;
            public Slip(UiKit kit, Element parent, int key, Glyph mark, Color32 color, string title, string text, float w, string fix, Action act, bool fromRight, Action shut)
            {
                _kit = kit; Key = key; _mark = mark; _color = color; _fromRight = fromRight; Root = new Element(parent, "Slip") { Solid = true }; _plate = new Sketch(Root, "Plate", Draw); float x = mark != Glyph.None ? 70f : 24f, tw = w - x - 18f, y = 13f;
                if (!string.IsNullOrEmpty(title)) { var t = new Label(Root, Type.Strong, title, limit: 1.4f).Wrapped(); y = t.Flow(x, y, tw - (shut != null ? 34f : 0f)); } var b = new Label(Root, Type.Small, text, limit: 1.35f).In(kit.Ink.Dim).Wrapped(); y = b.Flow(x, y + 1f, tw) + 14f; if (fix != null) { var f = new Button(Root, fix, ButtonKind.Plate, Glyph.None, act); f.Place(x, y - 2f, Mathf.Min(tw, 240f), 60f); y += 72f; }
                if (shut != null) { var c = new Catcher(Root, shut); c.Place(0f, 0f, w, fix != null ? y - 72f : y); c.Backdrop = true; }
                Height = y; Root.Place(0f, 0f, w, y); _plate.Place(Root.Inner); _in.To(1f, 0.18f); if (kit.Still) _in.Jump(1f); kit.Animate(this);
            }
            void Draw(Pen pen, float w, float h) { Ink k = _kit.Ink; pen.Fill(0f, 0f, w, h, k.Plate); pen.Fill(0f, 0f, 6f, h, _color); pen.H(6f, w, h - 0.7f, k.Rule); if (_mark != Glyph.None) pen.Icon(_mark, 38f, 32f, 34f, _color); }
            public void Leave() { if (Leaving) return; Leaving = true; Root.Inert = true; _in.To(0f, 0.16f); if (_kit.Still) _in.Jump(0f); _kit.Animate(this); }
            public void Put() { Root.MoveTo((1f - _in.Value) * (_fromRight ? 60f : -60f), Y); Root.Alpha = _in.Value; }
            public bool Animate(float dt) { if (Root.Dead) return false; _in.Step(dt, _kit.Still); Put(); return _in.Moving; }
            public bool Gone => Leaving && !_in.Moving;
        }

        readonly UiKit _kit; readonly Element _root; readonly List<Slip> _live = new List<Slip>(4); readonly List<int> _dismissed = new List<int>(8); readonly bool _fromRight; readonly int _most;
        public Slips(UiKit kit, Element parent, in Area at, bool fromRight, int most = 2) { _kit = kit; _root = new Element(parent, "Slips"); _root.Place(at); _fromRight = fromRight; _most = most; }
        public Element Root => _root;
        public bool Any => _live.Count > 0;
        public float Bottom { get { float b = 0f; for (int i = 0; i < _live.Count; i++) if (!_live[i].Leaving) b = Mathf.Max(b, _live[i].Want + _live[i].Height); return b; } }
        public bool Room { get { int n = 0; for (int i = 0; i < _live.Count; i++) if (!_live[i].Leaving) n++; return n < _most; } }

        /// <summary>Shows a slip, or keeps one that is already there for as long again. seconds: infinity stays until Drop.</summary>
        public void Show(int key, Glyph mark, Color32 color, string title, string text, float seconds, string fix = null, Action act = null)
        {
            for (int i = 0; i < _live.Count; i++) if (_live[i].Key == key && !_live[i].Leaving) { _live[i].Until = _kit.Now + seconds; return; } if (!Room) Oldest()?.Leave();
            Slip s = null; s = new Slip(_kit, _root, key, mark, color, title, text, _root.W, fix, act, _fromRight, () => { _dismissed.Add(key); s.Leave(); }) { Until = _kit.Now + seconds }; _live.Add(s); Arrange(true); _kit.Feel.Sound(Feel.Attention, 0.5f);
        }
        public bool Has(int key) { for (int i = 0; i < _live.Count; i++) if (_live[i].Key == key && !_live[i].Leaving) return true; return false; }
        /// <summary>Swept away by hand since it was last dropped.</summary>
        public bool Dismissed(int key) => _dismissed.Contains(key);
        /// <summary>The reason is gone.</summary>
        public void Drop(int key) { _dismissed.Remove(key); for (int i = 0; i < _live.Count; i++) if (_live[i].Key == key) _live[i].Leave(); }
        Slip Oldest() { Slip o = null; for (int i = 0; i < _live.Count; i++) if (!_live[i].Leaving && (o == null || _live[i].Until < o.Until)) o = _live[i]; return o; }

        public void Frame(float dt)
        {
            bool changed = false; for (int i = _live.Count - 1; i >= 0; i--) { Slip s = _live[i]; if (!s.Leaving && _kit.Now > s.Until) s.Leave(); if (s.Gone) { s.Root.Destroy(); _live.RemoveAt(i); changed = true; } } if (changed) Arrange(false);
            for (int i = 0; i < _live.Count; i++) { Slip s = _live[i]; if (s.Y == s.Want) continue; s.Y = _kit.Still || Mathf.Abs(s.Want - s.Y) < 0.6f ? s.Want : Mathf.Lerp(s.Y, s.Want, Conv.Follow(dt, 0.05f)); s.Put(); }
        }
        void Arrange(bool fresh) { float y = 0f; for (int i = 0; i < _live.Count; i++) { Slip s = _live[i]; s.Want = y; if (float.IsNaN(s.Y)) s.Y = y; y += s.Height + 8f; s.Put(); } }
        public void Clear() { for (int i = 0; i < _live.Count; i++) _live[i].Root.Destroy(); _live.Clear(); _dismissed.Clear(); }
    }
}
