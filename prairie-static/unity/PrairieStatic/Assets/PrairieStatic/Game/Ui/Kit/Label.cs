using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Text. Readings that change use Set(Chars), which costs nothing when the characters are the same as last time.</summary>
    public sealed class Label : Element
    {
        public readonly TextMeshProUGUI Tmp; readonly TypeStyle _style; char[] _last = System.Array.Empty<char>(); int _lastLength = -1; Color32 _color; string _text; readonly float _limit;

        /// <summary>limit: the largest text scale this label follows, for places that cannot grow.</summary>
        public Label(Element parent, in TypeStyle style, string text = null, TextAlignmentOptions align = TextAlignmentOptions.Left, float limit = 9f) : base(parent, "Text")
        {
            _style = style; _limit = limit; Tmp = Go.AddComponent<TextMeshProUGUI>(); Tmp.raycastTarget = false; Tmp.font = Kit.Fonts.Get(style.Face); Tmp.fontSize = Kit.M.TextUpTo(style.Size, limit); Tmp.characterSpacing = style.Spacing; Tmp.lineSpacing = style.Leading;
            Tmp.textWrappingMode = TextWrappingModes.NoWrap; Tmp.overflowMode = TextOverflowModes.Overflow; Tmp.richText = false; Tmp.alignment = align; _color = Kit.Ink.Bone; Tmp.color = _color; if (text != null) Text = text;
        }

        public float Size => Tmp.fontSize;
        /// <summary>Room one line needs, with a little air.</summary>
        public float Line => Tmp.fontSize * 1.2f;

        public string Text
        {
            get => _text; set { if (_lastLength < 0 && value == _text) return; _text = value; _lastLength = -1; _widthCache = -1f; Tmp.text = _style.Upper && value != null ? value.ToUpperInvariant() : value ?? string.Empty; }
        }
        /// <summary>True when the text changed.</summary>
        public bool Set(Chars c)
        {
            if (_style.Upper) c.Upper(); if (c.Length == _lastLength) { int i = 0; while (i < _lastLength && _last[i] == c.Buffer[i]) i++; if (i == _lastLength) return false; }
            if (_last.Length < c.Length) _last = new char[Mathf.Max(16, c.Length * 2)]; System.Array.Copy(c.Buffer, _last, c.Length); _lastLength = c.Length; _text = null; _widthCache = -1f; Tmp.SetCharArray(_last, 0, _lastLength); return true;
        }
        public Color32 Color { get => _color; set { if (_color.r == value.r && _color.g == value.g && _color.b == value.b && _color.a == value.a) return; _color = value; Tmp.color = value; } }
        public Label In(Color32 c) { Color = c; return this; }
        public TextAlignmentOptions Align { set => Tmp.alignment = value; }

        /// <summary>Wraps at the element's width. Long unbroken words still overflow, so keep them out of narrow columns.</summary>
        public Label Wrapped() { Tmp.textWrappingMode = TextWrappingModes.Normal; return this; }
        public Label Rich() { Tmp.richText = true; return this; }
        /// <summary>Cuts a line that does not fit and says so with three dots. Only for names, never for instructions.</summary>
        public Label Cut() { Tmp.overflowMode = TextOverflowModes.Ellipsis; return this; }

        float _widthCache = -1f;
        /// <summary>Width of the text as last measured; for drawings that have to sit beside it.</summary>
        public float TextWidthCached { get { if (_widthCache < 0f) _widthCache = TextWidth; return _widthCache; } }
        public float TextWidth => Mathf.Ceil(Tmp.GetPreferredValues(100000f, 100000f).x + 1f);
        public float HeightAt(float width) => Mathf.Ceil(Tmp.GetPreferredValues(width, 100000f).y);
        /// <summary>Places the text at the top left with the height it needs. Returns the bottom edge.</summary>
        public float Flow(float x, float y, float w) { float h = HeightAt(w); Place(x, y, w, h); return y + h; }
    }
}
