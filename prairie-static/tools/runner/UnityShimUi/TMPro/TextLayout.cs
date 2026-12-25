using System;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Runner.Ui
{
    [Flags]
    internal enum CellFlags : ushort { None = 0, Underline = 1, Strike = 2, Mark = 4, Italic = 8, Heavy = 16, NoBreak = 32, Space = 64, NewLine = 128, Place = 256, Tab = 512, Scaled = 1024 }

    /// <summary>One character after reading the tags. Lengths are in the text object's units.</summary>
    internal struct Cell
    {
        public int Code, Source; public short Glyph, Link; public byte Face, Align; public CellFlags Flags;
        /// <summary>Units per em of this letter, and of the text around it (they differ for small capitals, superscript and subscript).</summary>
        public float Size, LineSize; public float Raise;
        /// <summary>Pen movement, the part of it that is letter spacing, and where the glyph starts inside it. For a tab: distance between stops, nothing, and the stop it reached.</summary>
        public float Advance, Trail, Shift; public float X; public float Indent, FirstIndent, LineHeight; public Color32 Color, MarkColor;
        public bool Is(CellFlags f) => (Flags & f) != 0;
        /// <summary>Pen position after this character, on its line.</summary>
        public float After => Is(CellFlags.Tab) ? Shift : Is(CellFlags.Place) ? X : X + Advance;
    }
    internal struct LineBox
    {
        /// <summary>First cell, one past the last, and one past the last that shows (without trailing spaces).</summary>
        public int First, End, Shown; public float Width, Ascent, Descent, Baseline, Indent, X, Stretch; public bool EndsParagraph; public byte Align; public int Stretches;
    }
    internal struct LinkSpan { public int IdStart, IdLength, First, Last; }

    /// <summary>
    /// Reads marked-up text, breaks it into lines and cuts what does not fit. One instance serves every text, so laying out costs no memory once its arrays have grown.
    /// </summary>
    internal sealed class TextLayout
    {
        public static readonly TextLayout Shared = new TextLayout();
        public Cell[] cells = new Cell[128]; public int count; public LineBox[] lines = new LineBox[16]; public int lineCount; public LinkSpan[] links = new LinkSpan[4]; public int linkCount;
        /// <summary>Extent of the laid out text: widest line, and first ascender to last descender.</summary>
        public float width, height; public bool wordBroken, truncated; public int firstOverflow;

        struct Stack<T> { readonly T[] a; int n; public Stack(int size) { a = new T[size]; n = 0; } public void Clear() => n = 0; public void Push(T v) { if (n < a.Length) a[n++] = v; } public T Pop(T fallback) => n > 0 ? a[--n] : fallback; }
        Stack<Color32> colors = new Stack<Color32>(16); Stack<float> sizes = new Stack<float>(16), indents = new Stack<float>(8); Stack<FaceData> faces = new Stack<FaceData>(8); Stack<byte> aligns = new Stack<byte>(8);

        // What the tags have switched on at the current character.
        TMP_Text text; FaceData face, drawn; Color32 color, baseColor, markColor; float size, baseSize, raise, cspace, mspace, indent, firstIndent, lineHeight, script, boxWidth; int bold, italic, under, strike, mark, upper, lower, small, still, weight; bool duo, raw, heavy; byte align; short link;

        // ---------------------------------------------------------------- reading

        public void Read(TMP_Text t, ReadOnlySpan<char> s, float fontSize, float width)
        {
            text = t; count = linkCount = 0; boxWidth = width; face = t.font.face; size = baseSize = fontSize; baseColor = color = t.VertexColor; colors.Clear(); sizes.Clear(); indents.Clear(); faces.Clear(); aligns.Clear(); raise = cspace = mspace = indent = firstIndent = lineHeight = script = 0f; bold = italic = under = strike = mark = upper = lower = small = still = 0; duo = raw = false; link = -1; align = (byte)t.horizontalAlignment; weight = (int)t.fontWeight;
            FontStyles f = t.fontStyle; if ((f & FontStyles.Bold) != 0) bold++; if ((f & FontStyles.Italic) != 0) italic++; if ((f & FontStyles.Underline) != 0) under++; if ((f & FontStyles.Strikethrough) != 0) strike++; if ((f & FontStyles.UpperCase) != 0) upper++; if ((f & FontStyles.LowerCase) != 0) lower++; if ((f & FontStyles.SmallCaps) != 0) small++; if ((f & FontStyles.Superscript) != 0) script = 1f; if ((f & FontStyles.Subscript) != 0) script = -1f; if ((f & FontStyles.Highlight) != 0) { mark++; } markColor = new Color32(255, 255, 0, 64); Choose();
            bool rich = t.richText, escapes = t.parseCtrlCharacters;
            for (int i = 0; i < s.Length;)
            {
                int at = i, c = s[i++]; if (c == 0) break; if (c >= 0xD800 && c < 0xDC00 && i < s.Length && char.IsLowSurrogate(s[i])) c = char.ConvertToUtf32((char)c, s[i++]);
                if (c == '<' && rich) { int end = Tag(s, i); if (end > 0) { i = end; continue; } }
                if (c == '\\' && escapes && i < s.Length) c = Escape(s, ref i); if (c == '\r') { if (i < s.Length && s[i] == '\n') continue; c = '\n'; }
                Put(c, at);
            }
            text = null;
        }
        static int Escape(ReadOnlySpan<char> s, ref int i)
        {
            switch (s[i])
            {
                case 'n': i++; return '\n'; case 'r': i++; return '\r'; case 't': i++; return '\t'; case 'v': i++; return '\v'; case '\\': i++; return '\\';
                case 'u': case 'U': { int n = s[i] == 'u' ? 4 : 8, v = 0; if (i + n >= s.Length) return '\\'; for (int k = 1; k <= n; k++) { int h = Hex(s[i + k]); if (h < 0) return '\\'; v = v << 4 | h; } i += n + 1; return v; }
                default: return '\\';
            }
        }

        void Choose()
        {
            drawn = weight != 400 ? FontData.Shared.Weighted(face, weight) : face; heavy = false; if (bold <= 0) return; if (drawn.Bolder != drawn) drawn = drawn.Bolder; else heavy = true;
        }

        void Put(int code, int source)
        {
            if (count == cells.Length) Array.Resize(ref cells, count * 2); ref Cell c = ref cells[count]; c = default; c.Source = source; c.Glyph = -1; c.Link = link; c.Align = align; c.Color = color; c.MarkColor = markColor; c.Indent = indent; c.FirstIndent = firstIndent; c.LineHeight = lineHeight; c.LineSize = c.Size = size; var f = drawn;
            if (still > 0) c.Flags |= CellFlags.NoBreak; if (italic > 0) c.Flags |= CellFlags.Italic; if (under > 0) c.Flags |= CellFlags.Underline; if (strike > 0) c.Flags |= CellFlags.Strike; if (mark > 0) c.Flags |= CellFlags.Mark; if (heavy) c.Flags |= CellFlags.Heavy;
            float spacing = text.characterSpacing * 0.01f * size + cspace; c.Face = (byte)f.Index; c.Code = code;
            if (code == '\n' || code == '\v' || code == 0x2028 || code == 0x2029) { c.Flags |= CellFlags.NewLine; count++; return; }
            if (code == '\t') { c.Flags |= CellFlags.Tab | CellFlags.Space; c.Advance = f.TabWidth * size; count++; return; }
            float blank = Blank(code, f); if (blank >= 0f)
            {
                if (code == 0x20 || code == 0x3000 || code >= 0x2000 && code <= 0x200A || code == 0x205F || code == 0x200B || code == 0xAD) c.Flags |= CellFlags.Space; else c.Flags |= CellFlags.NoBreak;
                bool wide = blank > 0f; c.Trail = wide ? spacing : 0f; c.Advance = (mspace > 0f && wide ? mspace : blank * size) + (wide ? spacing + text.wordSpacing * 0.01f * size : 0f); if (wide) { c.Glyph = (short)f.Find(' '); Kern(ref c, f); } count++; return;
            }
            // Case changes happen on the way in, so measuring and drawing agree.
            float factor = 1f; if (small > 0 && code < 0x10000 && char.IsLower((char)code)) { code = char.ToUpperInvariant((char)code); factor = 0.8f; c.Flags |= CellFlags.Scaled; } else if (upper > 0 && code < 0x10000) code = char.ToUpperInvariant((char)code); else if (lower > 0 && code < 0x10000) code = char.ToLowerInvariant((char)code);
            if (script > 0f) { factor *= f.SuperSize; c.Raise = f.SuperOffset * size; c.Flags |= CellFlags.Scaled; } else if (script < 0f) { factor *= f.SubSize; c.Raise = f.SubOffset * size; c.Flags |= CellFlags.Scaled; }
            int g = f.Find(code); if (g < 0) g = Elsewhere(ref f, ref code); c.Code = code; c.Face = (byte)f.Index; c.Glyph = (short)g; c.Size = size * factor; c.Raise += raise; ref GlyphData d = ref f.Glyphs[g]; c.Trail = spacing; float own = d.Advance * c.Size;
            if (mspace > 0f) { float cell = duo && (code == '.' || code == ':' || code == ',') ? mspace * 0.5f : mspace; c.Shift = (cell - own) * 0.5f; c.Advance = cell + spacing; } else { c.Advance = own + spacing; Kern(ref c, f); }
            count++;
        }
        void Kern(ref Cell c, FaceData f) { if (count == 0 || mspace > 0f) return; ref Cell p = ref cells[count - 1]; if (p.Glyph < 0 || p.Face != c.Face || p.Size != c.Size) return; p.Advance += f.Kern(p.Glyph, c.Glyph) * c.Size; }
        /// <summary>Width in em of characters that leave no mark, or -1 for all others.</summary>
        static float Blank(int c, FaceData f)
        {
            switch (c)
            {
                case ' ': case 0xA0: return f.SpaceWidth; case 0xAD: case 0x200B: case 0x200C: case 0x200D: case 0x2060: case 0xFEFF: return 0f; case 0x2000: case 0x2002: return 0.5f; case 0x2001: case 0x2003: case 0x3000: return 1f; case 0x2004: return 1f / 3f; case 0x2005: return 0.25f; case 0x2006: return 1f / 6f; case 0x2009: case 0x202F: return 0.2f; case 0x200A: return 0.1f; case 0x205F: return 4f / 18f;
                case 0x2007: { int z = f.Find('0'); return z >= 0 ? f.Glyphs[z].Advance : f.SpaceWidth; } case 0x2008: { int z = f.Find('.'); return z >= 0 ? f.Glyphs[z].Advance : f.SpaceWidth; } default: return c < 0x20 ? 0f : -1f;
            }
        }
        /// <summary>Looks in the fallbacks and the other faces. What nobody has shows as an empty box, so it is noticed.</summary>
        int Elsewhere(ref FaceData f, ref int code)
        {
            int g; foreach (var a in text.font.fallbackFontAssetTable) if (a && (g = a.face.Find(code)) >= 0) { f = a.face; return g; }
            foreach (var o in FontData.Shared.Faces) if (o.Weight == f.Weight && (g = o.Find(code)) >= 0) { f = o; return g; } foreach (var o in FontData.Shared.Faces) if ((g = o.Find(code)) >= 0) { f = o; return g; }
            text.ReportMissing(code); foreach (int box in new[] { 0x25A1, 0x25A0, '?' }) if ((g = f.Find(box)) >= 0) { code = box; return g; } code = ' '; return Math.Max(0, f.Find(' '));
        }

        // ---------------------------------------------------------------- tags

        static int Hex(char c) => c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
        static bool Same(ReadOnlySpan<char> a, string b) => a.Equals(b.AsSpan(), StringComparison.OrdinalIgnoreCase);
        static ReadOnlySpan<char> Bare(ReadOnlySpan<char> v) { v = v.Trim(); return v.Length >= 2 && (v[0] == '"' || v[0] == '\'') && v[v.Length - 1] == v[0] ? v.Slice(1, v.Length - 2) : v; }

        static bool Colour(ReadOnlySpan<char> v, byte alpha, out Color32 c)
        {
            v = Bare(v); c = new Color32(255, 255, 255, alpha); if (v.Length == 0) return false;
            if (v[0] == '#')
            {
                int n = v.Length - 1; Span<int> h = stackalloc int[8]; if (n != 3 && n != 4 && n != 6 && n != 8) return false; for (int i = 0; i < n; i++) if ((h[i] = Hex(v[i + 1])) < 0) return false;
                if (n <= 4) { c.r = (byte)(h[0] * 17); c.g = (byte)(h[1] * 17); c.b = (byte)(h[2] * 17); if (n == 4) c.a = (byte)(h[3] * 17); } else { c.r = (byte)(h[0] << 4 | h[1]); c.g = (byte)(h[2] << 4 | h[3]); c.b = (byte)(h[4] << 4 | h[5]); if (n == 8) c.a = (byte)(h[6] << 4 | h[7]); } return true;
            }
            if (Same(v, "red")) c = new Color32(255, 0, 0, alpha); else if (Same(v, "lightblue")) c = new Color32(173, 216, 230, alpha); else if (Same(v, "blue")) c = new Color32(0, 0, 255, alpha); else if (Same(v, "grey")) c = new Color32(128, 128, 128, alpha); else if (Same(v, "black")) c = new Color32(0, 0, 0, alpha); else if (Same(v, "green")) c = new Color32(0, 255, 0, alpha); else if (Same(v, "white")) c = new Color32(255, 255, 255, alpha); else if (Same(v, "orange")) c = new Color32(255, 128, 0, alpha); else if (Same(v, "purple")) c = new Color32(160, 32, 240, alpha); else if (Same(v, "yellow")) c = new Color32(255, 235, 4, alpha); else return false; return true;
        }
        /// <summary>A length: plain or px in units, em of the current size, percent of the given whole.</summary>
        bool Length(ReadOnlySpan<char> v, float whole, out float r)
        {
            v = Bare(v); r = 0f; float unit = 1f; if (v.EndsWith("em".AsSpan(), StringComparison.OrdinalIgnoreCase)) { unit = size; v = v.Slice(0, v.Length - 2); } else if (v.EndsWith("px".AsSpan(), StringComparison.OrdinalIgnoreCase)) v = v.Slice(0, v.Length - 2); else if (v.Length > 0 && v[v.Length - 1] == '%') { unit = whole * 0.01f; v = v.Slice(0, v.Length - 1); }
            if (!float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n)) return false; r = n * unit; return true;
        }
        void Paint(Color32 c) { if (!text.overrideColorTags) color = Lower(c); }
        /// <summary>The label's own opacity stays the upper limit.</summary>
        Color32 Lower(Color32 c) { if (baseColor.a < c.a) c.a = baseColor.a; return c; }

        /// <summary>Handles the tag that starts before position i. Returns the position after it, or 0 when it is not a tag and has to be shown.</summary>
        int Tag(ReadOnlySpan<char> s, int i)
        {
            int end = -1; for (int k = i; k < s.Length && k < i + 160; k++) { if (s[k] == '>') { end = k; break; } if (s[k] == '<') return 0; } if (end <= i) return 0; var body = s.Slice(i, end - i); int after = end + 1;
            if (raw) { if (!Same(body, "/noparse")) return 0; raw = false; return after; }
            if (body[0] == '#') { if (!Colour(body, 255, out Color32 q)) return 0; colors.Push(color); Paint(q); return after; }
            bool close = body[0] == '/'; if (close) body = body.Slice(1); int cut = body.IndexOfAny('=', ' '); var name = cut < 0 ? body : body.Slice(0, cut); var value = cut < 0 ? default : body.Slice(cut + 1); var first = value; bool quoted = value.Length > 0 && value[0] == '"';
            if (value.Length > 0 && !quoted) { int sp = value.IndexOf(' '); if (sp >= 0) first = value.Slice(0, sp); } float n;
            switch (name.Length)
            {
                case 1:
                    switch (name[0] | 32) { case 'b': bold += close ? -1 : 1; Choose(); return after; case 'i': italic += close ? -1 : 1; return after; case 'u': under += close ? -1 : 1; return after; case 's': strike += close ? -1 : 1; return after; case 'a': return Link(close, value, i + cut + 1, after); }
                    return 0;
                case 2: if (Same(name, "br") || Same(name, "cr")) { Put('\n', i - 1); return after; } return 0;
                case 3:
                    if (Same(name, "sup")) { script = close ? 0f : 1f; return after; } if (Same(name, "sub")) { script = close ? 0f : -1f; return after; } if (Same(name, "shy")) { Put(0xAD, i - 1); return after; } if (Same(name, "zwj")) { Put(0x200D, i - 1); return after; }
                    if (Same(name, "pos")) { if (!Length(first, boxWidth, out n)) return 0; Put(0x2060, i - 1); ref Cell c = ref cells[count - 1]; c.Flags |= CellFlags.Place; c.Advance = n; return after; } return 0;
                case 4:
                    if (Same(name, "size")) { if (close) { size = sizes.Pop(baseSize); return after; } bool step = first.Length > 0 && (first[0] == '+' || first[0] == '-'); if (!Length(first, step ? size : baseSize, out n)) return 0; sizes.Push(size); size = Mathf.Max(0f, step ? size + n : n); return after; }
                    if (Same(name, "nobr")) { still += close ? -1 : 1; return after; } if (Same(name, "nbsp")) { Put(0xA0, i - 1); return after; } if (Same(name, "zwsp")) { Put(0x200B, i - 1); return after; } if (Same(name, "link")) return Link(close, value, i + cut + 1, after); if (Same(name, "page")) { Put('\n', i - 1); return after; }
                    if (Same(name, "font")) { if (close) { face = faces.Pop(text.font.face); Choose(); return after; } var f = FontData.Shared.Find(Bare(quoted ? Quoted(value) : first).ToString()); if (f == null) return 0; faces.Push(face); face = f; Choose(); return after; }
                    if (Same(name, "mark")) { if (!close && value.Length > 0 && Colour(first, 255, out Color32 m)) markColor = Lower(m); mark += close ? -1 : 1; return after; } return 0;
                case 5:
                    if (Same(name, "color")) { if (close) { color = colors.Pop(baseColor); return after; } if (!Colour(first, 255, out Color32 q)) return 0; colors.Push(color); Paint(q); return after; }
                    if (Same(name, "alpha")) { if (close) { Paint(new Color32(color.r, color.g, color.b, 255)); return after; } first = Bare(first); if (first.Length != 3 || first[0] != '#' || Hex(first[1]) < 0 || Hex(first[2]) < 0) return 0; Paint(new Color32(color.r, color.g, color.b, (byte)(Hex(first[1]) << 4 | Hex(first[2])))); return after; }
                    if (Same(name, "align")) { if (close) { align = aligns.Pop((byte)text.horizontalAlignment); return after; } first = Bare(first); byte a = Same(first, "left") ? (byte)1 : Same(first, "center") ? (byte)2 : Same(first, "right") ? (byte)4 : Same(first, "justified") ? (byte)8 : Same(first, "flush") ? (byte)16 : (byte)0; if (a == 0) return 0; aligns.Push(align); align = a; return after; }
                    if (Same(name, "space")) { if (!Length(first, size, out n)) return 0; Put(0x2060, i - 1); cells[count - 1].Advance = n; return after; } if (Same(name, "style") || Same(name, "width")) return Ignored(name, after); return 0;
                case 6:
                    if (Same(name, "mspace")) { if (close) { mspace = 0f; duo = false; return after; } if (!Length(first, size, out n)) return 0; mspace = n; duo = value.IndexOf("duospace=1".AsSpan(), StringComparison.OrdinalIgnoreCase) >= 0; return after; } if (Same(name, "cspace")) { if (close) { cspace = 0f; return after; } if (!Length(first, size, out n)) return 0; cspace = n; return after; }
                    if (Same(name, "indent")) { if (close) { indent = indents.Pop(0f); return after; } if (!Length(first, boxWidth, out n)) return 0; indents.Push(indent); indent = n; return after; } if (Same(name, "sprite") || Same(name, "margin") || Same(name, "rotate")) return Ignored(name, after); return 0;
                case 7: if (Same(name, "voffset")) { if (close) { raise = 0f; return after; } if (!Length(first, size, out n)) return 0; raise = n; return after; } if (Same(name, "noparse")) { raw = !close; return after; } if (Same(name, "allcaps")) { upper += close ? -1 : 1; return after; } return 0;
                case 8: return Same(name, "gradient") ? Ignored(name, after) : 0;
                case 9: if (Same(name, "uppercase")) { upper += close ? -1 : 1; return after; } if (Same(name, "lowercase")) { lower += close ? -1 : 1; return after; } if (Same(name, "smallcaps")) { small += close ? -1 : 1; return after; } return 0;
                case 11:
                    if (Same(name, "line-indent")) { if (close) { firstIndent = 0f; return after; } if (!Length(first, boxWidth, out n)) return 0; firstIndent = n; return after; }
                    if (Same(name, "line-height")) { if (close) { lineHeight = 0f; return after; } if (!Length(first, face.LineHeight * size, out n)) return 0; lineHeight = n; return after; }
                    if (Same(name, "font-weight")) { if (close) { weight = (int)text.fontWeight; Choose(); return after; } if (!Length(first, 1f, out n)) return 0; weight = (int)n; Choose(); return after; } if (Same(name, "margin-left")) return Ignored(name, after); return 0;
                default: return Same(name, "margin-right") ? Ignored(name, after) : 0;
            }
        }
        static ReadOnlySpan<char> Quoted(ReadOnlySpan<char> v) { int e = v.Slice(1).IndexOf('"'); return e < 0 ? v : v.Slice(0, e + 2); }
        int Ignored(ReadOnlySpan<char> name, int after) { text.ReportTag(name); return after; }
        int Link(bool close, ReadOnlySpan<char> value, int at, int after)
        {
            if (close) { if (link >= 0) links[link].Last = count - 1; link = -1; return after; } if (linkCount == links.Length) Array.Resize(ref links, linkCount * 2); int href = value.IndexOf('='); if (href >= 0 && value.Slice(0, href).Trim().Equals("href".AsSpan(), StringComparison.OrdinalIgnoreCase)) { value = value.Slice(href + 1); at += href + 1; }
            bool q = value.Length > 0 && value[0] == '"'; var id = Bare(q ? Quoted(value) : value); link = (short)linkCount; links[linkCount++] = new LinkSpan { IdStart = at + (q ? 1 : 0), IdLength = id.Length, First = count, Last = -1 }; return after;
        }

        // ---------------------------------------------------------------- lines

        /// <summary>Dashes and slashes may end a line when a letter follows, so "3-4 mi" and "-5" stay together.</summary>
        bool MayBreakAfter(int i)
        {
            int c = cells[i].Code; if (c != '-' && c != 0x2010 && c != 0x2013 && c != 0x2014 && c != '/') return false; if (i + 1 >= count || cells[i].Is(CellFlags.NoBreak)) return false; int n = cells[i + 1].Code; if (c == 0x2014) return true; return n < 0x10000 && char.IsLetter((char)n) && i > 0 && cells[i - 1].Code < 0x10000 && char.IsLetterOrDigit((char)cells[i - 1].Code);
        }

        /// <summary>Fills the lines array for the given width. Positions run from the start of each line.</summary>
        public void Break(TMP_Text t, float maxWidth, TextWrappingModes mode, float fontSize)
        {
            bool wrap = mode == TextWrappingModes.Normal || mode == TextWrappingModes.PreserveWhitespace, keep = mode >= TextWrappingModes.PreserveWhitespace; lineCount = 0; width = height = 0f; wordBroken = truncated = false; firstOverflow = -1; if (count == 0) return; var own = t.font.face; int i = 0; bool fresh = true;
            while (true)
            {
                if (lineCount == lines.Length) Array.Resize(ref lines, lineCount * 2); ref LineBox line = ref lines[lineCount]; line = default; line.First = i; if (i < count) { line.Indent = cells[i].Indent + (fresh ? cells[i].FirstIndent : 0f); line.Align = cells[i].Align; } else line.Align = (byte)t.horizontalAlignment;
                float limit = maxWidth - line.Indent, x = 0f; int chance = -1, j = i; bool ink = false, ended = false;
                for (; j < count; j++)
                {
                    ref Cell c = ref cells[j]; if (c.Is(CellFlags.NewLine)) { c.X = x; j++; ended = true; break; } if (c.Is(CellFlags.Place)) { x = c.Advance; c.X = x; continue; }
                    if (c.Is(CellFlags.Tab)) { float stop = Mathf.Max(0.01f, c.Advance); c.X = x; float next = (Mathf.Floor(x / stop + 0.001f) + 1f) * stop; x = next; chance = j + 1; c.Shift = next; continue; }
                    bool space = c.Is(CellFlags.Space); if (!space && wrap && ink && x + c.Advance - c.Trail > limit + 0.005f) { if (chance > i) j = chance; else wordBroken = true; break; }
                    c.X = x; x += c.Advance; if (space) { if (!c.Is(CellFlags.NoBreak)) chance = j + 1; } else { if (c.Glyph >= 0) ink = true; if (MayBreakAfter(j)) chance = j + 1; }
                }
                line.End = j; int v = j; if (ended) v--; if (!keep) while (v > i && cells[v - 1].Is(CellFlags.Space)) v--; line.Shown = v; line.EndsParagraph = ended || j >= count; if (v > i) { ref Cell l = ref cells[v - 1]; line.Width = l.Is(CellFlags.Place) ? l.X : l.Is(CellFlags.Tab) ? l.Shift : l.X + l.Advance - l.Trail; }
                float up = float.MinValue, down = float.MaxValue; for (int k = i; k < j; k++) { ref Cell c = ref cells[k]; var f = FontData.Shared.Faces[c.Face]; float lift = c.Is(CellFlags.Scaled) ? 0f : c.Raise; up = Mathf.Max(up, f.Ascent * c.LineSize + lift); down = Mathf.Min(down, f.Descent * c.LineSize + lift); }
                if (j == i) { up = own.Ascent * fontSize; down = own.Descent * fontSize; } line.Ascent = up; line.Descent = down;
                if (lineCount > 0)
                {
                    ref LineBox p = ref lines[lineCount - 1]; float fixedHeight = i < count ? cells[i].LineHeight : 0f, step = fixedHeight > 0f ? fixedHeight : up - p.Descent + (own.LineHeight - own.Ascent + own.Descent) * fontSize; step += t.lineSpacing * 0.01f * fontSize; if (p.EndsParagraph) step += t.paragraphSpacing * 0.01f * fontSize; line.Baseline = p.Baseline - step;
                }
                width = Mathf.Max(width, line.Width + line.Indent); lineCount++; fresh = ended; i = j; if (i >= count && !ended) break;
            }
            ref LineBox last = ref lines[lineCount - 1]; height = lines[0].Ascent - last.Baseline - last.Descent;
        }

        /// <summary>Removes what lies outside the box, for modes that cut. Returns false when nothing at all fits.</summary>
        public bool Fit(TMP_Text t, float boxWidth, float boxHeight, TextOverflowModes mode)
        {
            if (lineCount == 0) return true; bool cuts = mode == TextOverflowModes.Ellipsis || mode == TextOverflowModes.Truncate || mode == TextOverflowModes.Page || mode == TextOverflowModes.Linked; int fit = lineCount;
            for (int k = 0; k < lineCount; k++) if (lines[0].Ascent - lines[k].Baseline - lines[k].Descent > boxHeight + 0.01f) { fit = k; break; }
            if (fit < lineCount) { firstOverflow = lines[fit].First; if (cuts) { truncated = true; if (mode == TextOverflowModes.Ellipsis && fit > 0) Dots(fit - 1, boxWidth); lineCount = fit; } }
            for (int k = 0; k < lineCount; k++)
            {
                ref LineBox l = ref lines[k]; if (l.Width + l.Indent <= boxWidth + 0.01f) continue; int over = l.First; while (over < l.Shown - 1 && cells[over].X + cells[over].Advance - cells[over].Trail + l.Indent <= boxWidth + 0.01f) over++; if (firstOverflow < 0 || over < firstOverflow) firstOverflow = over; if (!cuts) continue;
                truncated = true; if (mode == TextOverflowModes.Ellipsis) { Dots(k, boxWidth); continue; } while (l.Shown > l.First && cells[l.Shown - 1].X + cells[l.Shown - 1].Advance - cells[l.Shown - 1].Trail + l.Indent > boxWidth + 0.01f) l.Shown--; l.Width = l.Shown > l.First ? cells[l.Shown - 1].X + cells[l.Shown - 1].Advance - cells[l.Shown - 1].Trail : 0f;
            }
            return lineCount > 0;
        }
        void Dots(int k, float boxWidth)
        {
            ref LineBox l = ref lines[k]; int end = l.Shown; if (end == l.First) return; float limit = boxWidth - l.Indent, wide = 0f; int g = -1; FaceData f = null;
            while (true)
            {
                ref Cell c = ref cells[Math.Max(l.First, end - 1)]; f = FontData.Shared.Faces[c.Face]; g = f.Find(0x2026); if (g < 0) { f = FontData.Shared.Faces[0]; g = f.Find(0x2026); } wide = f.Glyphs[g].Advance * c.LineSize;
                if (end <= l.First || !c.Is(CellFlags.Space) && c.X + c.Advance + wide <= limit + 0.01f) break; end--;
            }
            Cell style = cells[Math.Max(l.First, end - 1)]; float x = end > l.First ? style.X + style.Advance : 0f; if (end >= count) { if (count == cells.Length) Array.Resize(ref cells, count * 2); count++; }
            style.Code = 0x2026; style.Glyph = (short)g; style.Face = (byte)f.Index; style.Size = style.LineSize; style.Raise = 0f; style.X = x; style.Shift = 0f; style.Trail = 0f; style.Advance = wide; style.Flags &= ~(CellFlags.Space | CellFlags.NewLine | CellFlags.Place | CellFlags.Tab | CellFlags.Scaled); style.Source = end < count ? cells[end].Source : style.Source; cells[end] = style; l.Shown = end + 1; l.End = Math.Max(l.End, end + 1); l.Width = x + wide;
        }

        /// <summary>Works out where each line starts, and how far justified lines stretch their spaces.</summary>
        public void Align(float boxWidth)
        {
            for (int k = 0; k < lineCount; k++)
            {
                ref LineBox l = ref lines[k]; float free = boxWidth - l.Indent - l.Width; l.X = l.Indent; l.Stretch = 0f; l.Stretches = 0;
                switch ((HorizontalAlignmentOptions)l.Align)
                {
                    case HorizontalAlignmentOptions.Center: l.X += free * 0.5f; break; case HorizontalAlignmentOptions.Right: l.X += free; break;
                    case HorizontalAlignmentOptions.Geometry: { if (l.Shown <= l.First) break; ref Cell a = ref cells[l.First]; ref Cell b = ref cells[l.Shown - 1]; float left = Ink(a, false), right = Ink(b, true); l.X += (boxWidth - l.Indent - (right - left)) * 0.5f - left; break; }
                    case HorizontalAlignmentOptions.Justified:
                    case HorizontalAlignmentOptions.Flush:
                        if (free <= 0f || l.EndsParagraph && l.Align == (byte)HorizontalAlignmentOptions.Justified) break; for (int i = l.First; i < l.Shown; i++) if (cells[i].Is(CellFlags.Space)) l.Stretches++; if (l.Stretches > 0) l.Stretch = free / l.Stretches; break;
                }
            }
        }
        float Ink(in Cell c, bool right) { if (c.Glyph < 0) return right ? c.X + c.Advance : c.X; ref GlyphData g = ref FontData.Shared.Faces[c.Face].Glyphs[c.Glyph]; return c.X + c.Shift + (right ? g.X1 : g.X0) * c.Size; }
    }
}
