using System;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    public enum Side : byte { Left, Right, Bottom }

    /// <summary>Invisible area that takes a tap. Behind a sheet it closes the sheet; behind a dialog it only keeps touches from the page below.</summary>
    public sealed class Catcher : Control
    {
        public Action Tapped; public Catcher(Element parent, Action tapped) : base(parent, "Catcher") { Tapped = tapped; Margin = 0f; Backdrop = true; }
        public override bool Focusable => false;
        public override void Up(Finger f) { if (f.Travel < Pointers.Slop * 2f) Tapped?.Invoke(); }
    }

    /// <summary>A drawer: a plate that slides in from an edge of the screen with a title, a close button and a body to fill.</summary>
    public sealed class Sheet : IAnimated
    {
        public readonly Element Root, Panel, Body; readonly UiKit _kit; readonly Side _side; readonly Catcher _behind; readonly Sketch _plate; readonly float _size; Glide _out = new Glide(0f); bool _closing; public Action Closed; public readonly Button Shut; readonly Label _title; readonly bool _dim; readonly Element _oldScope;

        public Sheet(UiKit kit, Side side, float size, string title, bool dim, Action closed = null)
        {
            _kit = kit; _side = side; _dim = dim; Closed = closed; Metrics m = kit.M; _size = Mathf.Min(size, side == Side.Bottom ? m.Height - 40f : m.Width - 120f); Root = new Element(kit.Sheets, "Sheet"); Root.Place(0f, 0f, m.Width, m.Height);
            _behind = new Catcher(Root, Close); _behind.Place(Root.Inner); _plate = new Sketch(Root, "Scrim", (p, w, h) => p.Fill(0f, 0f, w, h, kit.Ink.Scrim)); _plate.Place(Root.Inner); _plate.Shown = dim;
            Panel = new Element(Root, "Panel") { Solid = true }; new Sketch(Panel, "Plate", DrawPlate).Place(0f, 0f, side == Side.Bottom ? m.Width : _size, side == Side.Bottom ? _size : m.Height);
            float left = side == Side.Left ? m.Safe.X : side == Side.Bottom ? m.Safe.X : 28f, right = side == Side.Left ? _size - 28f : side == Side.Bottom ? m.Safe.Right : _size - (m.Width - m.Safe.Right), touch = m.Touch;
            _title = new Label(Panel, Type.Title, title, TextAlignmentOptions.Left, 1.3f); _title.Place(left, m.Safe.Y + 14f, right - left - touch - 12f, touch); Shut = new Button(Panel, null, ButtonKind.Quiet, Glyph.Close, Close) { Sound = Feel.Close }; Shut.Place(right - touch, m.Safe.Y + 14f, touch, touch);
            float top = m.Safe.Y + 14f + touch + 12f; Body = new Element(Panel, "Body"); Body.Place(left, top, right - left, (side == Side.Bottom ? _size : m.Height) - top - 18f); Panel.Place(0f, 0f, side == Side.Bottom ? m.Width : _size, side == Side.Bottom ? _size : m.Height);
            _oldScope = kit.Focus.Scope; kit.Focus.SetScope(Panel); kit.Feel.Sound(Feel.Open, 0.6f); _out.To(1f, 0.2f); if (kit.Still) _out.Jump(1f); Move(); kit.Animate(this);
        }
        void DrawPlate(Pen pen, float w, float h)
        {
            Ink k = _kit.Ink; pen.Fill(0f, 0f, w, h, k.Paper); if (_side == Side.Left) pen.Vert(w - 1f, 0f, h, k.RuleStrong, 2f); else if (_side == Side.Right) pen.Vert(1f, 0f, h, k.RuleStrong, 2f); else pen.H(0f, w, 1f, k.RuleStrong, 2f);
            float x = Body.X, y = Body.Y - 6f; pen.H(x, x + Body.W, y, k.Rule); pen.Ticks(x, x + Body.W, y, 16f, 5f, 5, 9f, k.Rule);
        }
        public bool Open => !_closing;
        void Move()
        {
            Metrics m = _kit.M; float hidden = 1f - _out.Value; if (_side == Side.Left) Panel.MoveTo(-_size * hidden, 0f); else if (_side == Side.Right) Panel.MoveTo(m.Width - _size * (1f - hidden), 0f); else Panel.MoveTo(0f, m.Height - _size * (1f - hidden)); if (_dim) _plate.Alpha = _out.Value;
        }
        public void Close() { if (_closing) return; _closing = true; Root.Inert = true; _kit.Pointers.Forget(Root); _kit.Focus.SetScope(_oldScope != null && !_oldScope.Dead ? _oldScope : null); _out.To(0f, 0.15f); if (_kit.Still) _out.Jump(0f); _kit.Animate(this); Closed?.Invoke(); }
        /// <summary>Takes it away at once, without a word to anyone.</summary>
        public void Drop() { _closing = true; if (!Root.Dead) Root.Destroy(); }
        public bool Animate(float dt)
        {
            if (Root.Dead) return false; _out.Step(dt, _kit.Still); Move(); if (_out.Moving) return true; if (_closing) Root.Destroy(); return false;
        }
    }

    /// <summary>A question that has to be answered before anything else happens on a page. Never used during a chase.</summary>
    public sealed class Dialog
    {
        readonly Element _root, _oldScope; readonly UiKit _kit; readonly Action _cancel; public bool Open => !_root.Dead;
        /// <summary>The first answer is the safe one; the pad starts on it and Back chooses it.</summary>
        public Dialog(UiKit kit, string title, string text, string safe, Action onSafe, string other = null, Action onOther = null, bool danger = false)
        {
            _kit = kit; _cancel = onSafe; Metrics m = kit.M; _root = new Element(kit.Dialogs, "Dialog") { Solid = true }; _root.Place(0f, 0f, m.Width, m.Height); new Sketch(_root, "Scrim", (p, w, h) => p.Fill(0f, 0f, w, h, kit.Ink.Scrim)).Place(_root.Inner);
            float w = Mathf.Min(m.Text(700f), m.Safe.W - 80f), pad = 36f; var panel = new Element(_root, "Panel") { Solid = true }; var plate = new Sketch(panel, "Plate", (p, pw, ph) => { p.Fill(0f, 0f, pw, ph, kit.Ink.Paper); p.Frame(0f, 0f, pw, ph, kit.Ink.RuleStrong, 2f); });
            var head = new Label(panel, Type.Heading, title).Wrapped(); float y = head.Flow(pad, pad - 4f, w - pad * 2f) + 10f; var body = new Label(panel, Type.Body, text).In(kit.Ink.Dim).Wrapped(); y = body.Flow(pad, y, w - pad * 2f) + 30f; float h = m.Touch;
            Button a = new Button(panel, safe, other == null ? ButtonKind.Primary : ButtonKind.Plate, Glyph.None, () => End(onSafe)), b = other == null ? null : new Button(panel, other, danger ? ButtonKind.Danger : ButtonKind.Primary, Glyph.None, () => End(onOther));
            if (b == null) a.Place(w - pad - 240f, y, 240f, h); else { float half = (w - pad * 2f - 16f) * 0.5f; a.Place(pad, y, half, h); b.Place(pad + half + 16f, y, half, h); }
            y += h + pad; plate.Place(0f, 0f, w, y); panel.Place(m.Safe.MidX - w * 0.5f, m.Safe.MidY - y * 0.5f, w, y); _oldScope = kit.Focus.Scope; kit.Focus.SetScope(panel, a); kit.Feel.Sound(Feel.Open, 0.6f);
        }
        void End(Action then) { Drop(); then?.Invoke(); }
        public void Cancel() => End(_cancel);
        public void Drop() { if (_root.Dead) return; _kit.Focus.SetScope(_oldScope != null && !_oldScope.Dead ? _oldScope : null); _root.Destroy(); }
    }

    /// <summary>Digits for a replay seed. The phone's own keyboard would cover half the page and looks like another program.</summary>
    public sealed class Keypad
    {
        readonly Element _root, _oldScope; readonly UiKit _kit; readonly Label _shown; readonly Button _use; string _text = ""; readonly Action<ulong> _done; public bool Open => !_root.Dead;
        public Keypad(UiKit kit, string title, string note, Action<ulong> done)
        {
            _kit = kit; _done = done; Metrics m = kit.M; float key = Mathf.Max(m.Touch, 88f), gap = 10f, pad = 32f, right = key * 3f + gap * 2f, left = 400f, w = pad * 3f + left + right, h = pad * 2f + key * 4f + gap * 3f; _root = new Element(kit.Dialogs, "Keypad") { Solid = true };
            _root.Place(0f, 0f, m.Width, m.Height); new Sketch(_root, "Scrim", (p, pw, ph) => p.Fill(0f, 0f, pw, ph, kit.Ink.Scrim)).Place(_root.Inner); var panel = new Element(_root, "Panel") { Solid = true }; panel.Place(m.Safe.MidX - w * 0.5f, m.Safe.MidY - h * 0.5f, w, h);
            new Sketch(panel, "Plate", (p, pw, ph) => { p.Fill(0f, 0f, pw, ph, kit.Ink.Paper); p.Frame(0f, 0f, pw, ph, kit.Ink.RuleStrong, 2f); p.H(pad, pad + left, 196f, kit.Ink.Dim, 2f); p.Ticks(pad, pad + left, 196f, left / 20f, 6f, 5, 12f, kit.Ink.Rule); }).Place(panel.Inner);
            new Label(panel, Type.Heading, title, TextAlignmentOptions.Left, 1.3f).Place(pad, pad - 6f, left, 46f); _shown = new Label(panel, Type.Reading, "", TextAlignmentOptions.BottomRight, 1f); _shown.Place(pad, 140f, left, 50f); var n = new Label(panel, Type.Small, note, TextAlignmentOptions.TopLeft, 1.25f).In(kit.Ink.Dim).Wrapped(); n.Place(pad, 222f, left, 120f);
            _use = new Button(panel, "Use this seed", ButtonKind.Primary, Glyph.None, Done) { Enabled = false }; _use.Place(pad, h - pad - m.Touch, left - m.Touch - 10f, m.Touch); new Button(panel, null, ButtonKind.Plate, Glyph.Close, Drop) { Sound = Feel.Close }.Place(pad + left - m.Touch, h - pad - m.Touch, m.Touch, m.Touch);
            float x0 = pad * 2f + left; Button first = null;
            for (int i = 0; i < 12; i++)
            {
                int k = i; var b = i == 9 ? new Button(panel, "Clear", ButtonKind.Quiet, Glyph.None, () => Set("")) : i == 11 ? new Button(panel, null, ButtonKind.Quiet, Glyph.Back, () => Set(_text.Length > 0 ? _text.Substring(0, _text.Length - 1) : "")) : new Button(panel, i == 10 ? "0" : (i + 1).ToString(), ButtonKind.Plate, Glyph.None, () => Set(_text + (k == 10 ? 0 : k + 1)));
                b.Sound = Feel.Tick; b.Place(x0 + i % 3 * (key + gap), pad + i / 3 * (key + gap), key, key); first ??= b;
            }
            _oldScope = kit.Focus.Scope; kit.Focus.SetScope(panel, first); Set("");
        }
        void Set(string t)
        {
            t = t.TrimStart('0'); if (t.Length > 0 && !ulong.TryParse(t, out _) || t.Length > 19) { _kit.Feel.Refused(); return; }
            _text = t; Chars c = _kit.Line.Clear(); for (int i = 0; i < t.Length; i++) { if (i > 0 && (t.Length - i) % 4 == 0) c.Add(' '); c.Add(t[i]); } if (t.Length == 0) c.Add("\u2013"); _shown.Set(c); _shown.Color = t.Length == 0 ? _kit.Ink.Faint : _kit.Ink.Bone; _use.Enabled = t.Length > 0;
        }
        void Done() { if (!ulong.TryParse(_text, out ulong v)) return; Drop(); _done(v); }
        public void Drop() { if (_root.Dead) return; _kit.Focus.SetScope(_oldScope != null && !_oldScope.Dead ? _oldScope : null); _root.Destroy(); }
    }
}
