using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// One rectangle of the interface. Children are placed in units from its top left corner; the engine's anchors are never used, so a layout reads the
    /// same in both hosts and a touch can be matched to it without asking the engine.
    /// </summary>
    public class Element
    {
        public readonly UiKit Kit; public readonly GameObject Go; public readonly RectTransform T; public readonly Element Parent;
        public readonly List<Element> Kids = new List<Element>();
        public float X { get; private set; }
        public float Y { get; private set; }
        public float W { get; private set; }
        public float H { get; private set; }
        /// <summary>Touches outside this rectangle do not reach the children (scrolled lists).</summary>
        public bool Clips;
        /// <summary>Swallows touches that land on it and hit nothing inside, so a panel never steers the truck behind it.</summary>
        public bool Solid;
        /// <summary>The element and everything in it ignores touches and pad.</summary>
        public bool Inert;
        public bool Dead { get; private set; }
        bool _shown = true; float _alpha = 1f; CanvasGroup _group;

        public Element(Element parent, string name) : this(parent.Kit, parent, name) { }
        internal Element(UiKit kit, Element parent, string name)
        {
            Kit = kit; Parent = parent; Go = new GameObject(name, typeof(RectTransform)); T = Go.GetComponent<RectTransform>();
            T.SetParent(parent != null ? parent.T : kit.CanvasRoot, false); T.anchorMin = T.anchorMax = T.pivot = new Vector2(0f, 1f); T.anchoredPosition = Vector2.zero; T.sizeDelta = Vector2.zero; parent?.Kids.Add(this);
        }

        public Area Bounds => new Area(X, Y, W, H);
        /// <summary>The element's own surface: origin zero.</summary>
        public Area Inner => new Area(0f, 0f, W, H);

        public Element Place(in Area a) => Place(a.X, a.Y, a.W, a.H);
        public Element Place(float x, float y, float w, float h)
        {
            Metrics m = Kit.M; x = m.Snap(x); y = m.Snap(y); bool moved = x != X || y != Y, sized = w != W || h != H; X = x; Y = y; W = w; H = h;
            if (moved) T.anchoredPosition = new Vector2(x, -y); if (sized) { T.sizeDelta = new Vector2(w, h); Resized(); }
            return this;
        }
        public void MoveTo(float x, float y) => Place(x, y, W, H);
        /// <summary>Called after the size changes. Widgets lay out their own parts here.</summary>
        protected virtual void Resized() { }

        public bool Shown { get => _shown; set { if (_shown == value || Dead) return; _shown = value; Go.SetActive(value); if (!value) Kit.Pointers.Forget(this); } }
        /// <summary>Fades the element with everything in it. Fully transparent elements also ignore touches.</summary>
        public float Alpha
        {
            get => _alpha;
            set
            {
                value = Mathf.Clamp01(value); if (Mathf.Abs(value - _alpha) < 0.002f && value != 0f && value != 1f || value == _alpha) return; _alpha = value;
                if (_group == null) { _group = Go.AddComponent<CanvasGroup>(); _group.interactable = false; _group.blocksRaycasts = false; } _group.alpha = value;
            }
        }

        /// <summary>Own canvas, so redrawing what is inside every frame does not rebuild the rest.</summary>
        public Element Isolate()
        {
            if (Go.GetComponent<Canvas>() == null) { Canvas c = Go.AddComponent<Canvas>(); c.additionalShaderChannels = UiKit.Channels; }
            return this;
        }
        public Element Mask() { Clips = true; if (Go.GetComponent<UnityEngine.UI.RectMask2D>() == null) Go.AddComponent<UnityEngine.UI.RectMask2D>(); return this; }
        public void ToFront() { T.SetAsLastSibling(); if (Parent != null) { Parent.Kids.Remove(this); Parent.Kids.Add(this); } }

        /// <summary>Position on the canvas, scrolling included.</summary>
        public float AbsX { get { float x = X; for (Element e = Parent; e != null; e = e.Parent) x += e.X; return x; } }
        public float AbsY { get { float y = Y; for (Element e = Parent; e != null; e = e.Parent) y += e.Y; return y; } }
        public Area AbsArea => new Area(AbsX, AbsY, W, H);
        public bool ShownInTree { get { for (Element e = this; e != null; e = e.Parent) if (!e._shown || e.Dead) return false; return true; } }
        public bool IsInside(Element ancestor) { for (Element e = this; e != null; e = e.Parent) if (e == ancestor) return true; return false; }

        public void Clear() { for (int i = Kids.Count - 1; i >= 0; i--) Kids[i].Destroy(); Kids.Clear(); }
        public void Destroy()
        {
            if (Dead) return; Kit.Pointers.Forget(this); Parent?.Kids.Remove(this); Bury(); Go.SetActive(false); Object.Destroy(Go);
        }
        void Bury() { Dead = true; Disposed(); for (int i = 0; i < Kids.Count; i++) Kids[i].Bury(); }
        protected virtual void Disposed() { }

        /// <summary>
        /// Control under a point given in this element's own coordinates. The exact rectangle wins; otherwise the nearest control whose finger margin reaches the point.
        /// </summary>
        public Control Find(float x, float y, out bool swallowed)
        {
            swallowed = false; Control best = null; float bestDistance = float.MaxValue; Search(x, y, ref best, ref bestDistance, ref swallowed); return best;
        }
        bool Search(float x, float y, ref Control best, ref float bestDistance, ref bool swallowed)
        {
            if (!_shown || Inert || _alpha < 0.02f) return false; bool inside = x >= 0f && y >= 0f && x < W && y < H; if (Clips && !inside) return false;
            for (int i = Kids.Count - 1; i >= 0; i--) { Element k = Kids[i]; if (k.Search(x - k.X, y - k.Y, ref best, ref bestDistance, ref swallowed)) return true; }
            if (this is Control c && c.Enabled && c.Touchable)
            {
                // A backdrop (look area, map) gives way to a button in front of it that was only just missed.
                if (c.Hit(x, y)) { if (!c.Backdrop || best == null) { best = c; bestDistance = 0f; } return true; }
                float d = c.Reach(x, y); if (d >= 0f && d < bestDistance) { best = c; bestDistance = d; }
            }
            // A solid panel ends the search: what is behind it must not react. A near miss on one of its own buttons still counts.
            if (Solid && inside) { swallowed = best == null; return true; }
            return false;
        }
    }
}
