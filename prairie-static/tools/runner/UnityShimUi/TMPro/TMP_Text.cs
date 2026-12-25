using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PrairieStatic.Runner.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace TMPro
{
    /// <summary>
    /// Text with distance-field letters: what is written, how it looks, how it is set. Sizes are in canvas units per em; character, word, line and paragraph spacing are in
    /// hundredths of an em. The layout itself is in TextLayout.
    /// </summary>
    public abstract class TMP_Text : MaskableGraphic
    {
        static readonly HashSet<string> Told = new HashSet<string>();
        string str = ""; char[] chars; int charCount; bool fromChars; TMP_FontAsset fontAsset; Material shared, own; Color tint = Color.white; bool gradient; VertexGradient corners = new VertexGradient(Color.white); bool ignoreTags;
        float size = 36f, sizeMin = 18f, sizeMax = 72f, usedSize = 36f; bool auto; FontWeight weightValue = FontWeight.Regular; FontStyles styleValue; TextAlignmentOptions align = TextAlignmentOptions.TopLeft; float charSpace, wordSpace, lineSpace, paraSpace; TextWrappingModes wrap = TextWrappingModes.Normal; TextOverflowModes over;
        bool rich = true, escapes = true, preferredKnown; int firstVisible, maxChars = 99999, maxWords = 99999, maxLines = 99999, page = 1; Vector4 pad; protected TMP_TextInfo info; Vector2 preferred; internal bool overflowing, cut; internal int overflowAt = -1; internal float shownWidth, shownHeight; internal Bounds ink; int materialSeen;

        protected TMP_Text() { }

        /// <summary>The text as given, tags included.</summary>
        public virtual string text
        {
            get { if (fromChars) { fromChars = false; str = new string(chars, 0, charCount); } return str; }
            set { value ??= ""; if (!fromChars && str == value) return; str = value; fromChars = false; Changed(); }
        }
        internal ReadOnlySpan<char> Source => fromChars ? new ReadOnlySpan<char>(chars, 0, charCount) : str.AsSpan();
        internal Color32 VertexColor => tint;
        internal float UsedSize => usedSize;

        protected void Changed() { preferredKnown = false; SetVerticesDirty(); SetLayoutDirty(); }
        void Restyled() { SetVerticesDirty(); }
        void Set<T>(ref T field, T value) where T : struct { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; Changed(); }

        // ---------------------------------------------------------------- look

        public TMP_FontAsset font
        {
            get => fontAsset ? fontAsset : fontAsset = TMP_Settings.defaultFontAsset;
            set { if (ReferenceEquals(fontAsset, value)) return; fontAsset = value; shared = own = null; Changed(); }
        }
        /// <summary>Material used by every text of this look. Changing it changes them all.</summary>
        public virtual Material fontSharedMaterial { get => shared ? shared : font.material; set { if (ReferenceEquals(shared, value) && !own) return; shared = value; own = null; Restyled(); } }
        /// <summary>A copy that belongs to this text alone, made on first use.</summary>
        public Material fontMaterial { get { if (!own) { own = new Material(fontSharedMaterial); own.name = fontSharedMaterial.name + " (Instance)"; Restyled(); } return own; } set { own = value; Restyled(); } }
        internal Material Look => own ? own : fontSharedMaterial;
        public override Material material { get => fontSharedMaterial; set => fontSharedMaterial = value; }
        public override Material defaultMaterial => font.material;
        public override Texture mainTexture => null;
        /// <summary>True when somebody edited the material since the last mesh.</summary>
        internal bool MaterialChanged() { var m = Look; int v = m.sheet.Version * 397 ^ m.keywords.Version; if (v == materialSeen) return false; materialSeen = v; return true; }

        public override Color color { get => tint; set { if (tint == value) return; tint = value; SetVerticesDirty(); } }
        public float alpha { get => tint.a; set { if (tint.a == value) return; tint.a = value; SetVerticesDirty(); } }
        public bool enableVertexGradient { get => gradient; set { if (gradient == value) return; gradient = value; Restyled(); } }
        public VertexGradient colorGradient { get => corners; set { corners = value; Restyled(); } }
        public bool overrideColorTags { get => ignoreTags; set { if (ignoreTags == value) return; ignoreTags = value; Restyled(); } }
        public Color32 faceColor { get => Look.GetColor(ShaderUtilities.ID_FaceColor); set { fontMaterial.SetColor(ShaderUtilities.ID_FaceColor, value); Restyled(); } }
        public Color32 outlineColor { get => Look.GetColor(ShaderUtilities.ID_OutlineColor); set { fontMaterial.SetColor(ShaderUtilities.ID_OutlineColor, value); Restyled(); } }
        /// <summary>0..1; at 1 the line reaches a twentieth of an em to either side of the edge.</summary>
        public float outlineWidth { get => Look.GetFloat(ShaderUtilities.ID_OutlineWidth); set { fontMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, Mathf.Clamp01(value)); fontMaterial.EnableKeyword(ShaderUtilities.Keyword_Outline); Restyled(); } }

        public float fontSize { get => auto && isActiveAndEnabled ? usedSize : size; set { if (size == value && !auto) return; size = value; usedSize = value; Changed(); } }
        public FontWeight fontWeight { get => weightValue; set => Set(ref weightValue, value); }
        public FontStyles fontStyle { get => styleValue; set => Set(ref styleValue, value); }
        public bool isUsingBold => (styleValue & FontStyles.Bold) != 0;
        /// <summary>Picks the largest size between the limits at which the text fits its box.</summary>
        public bool enableAutoSizing { get => auto; set { if (auto == value) return; auto = value; if (!value) usedSize = size; Changed(); } }
        public float fontSizeMin { get => sizeMin; set => Set(ref sizeMin, value); }
        public float fontSizeMax { get => sizeMax; set => Set(ref sizeMax, value); }
        public float characterWidthAdjustment { get; set; }
        public float lineSpacingAdjustment { get; set; }
        public float pixelsPerUnit => canvas ? canvas.scaleFactor : 1f;

        // ---------------------------------------------------------------- setting

        public TextAlignmentOptions alignment { get => align; set => Set(ref align, value); }
        public HorizontalAlignmentOptions horizontalAlignment { get => (HorizontalAlignmentOptions)((int)align & 0xff); set => Set(ref align, (TextAlignmentOptions)((int)align & 0xff00 | (int)value)); }
        public VerticalAlignmentOptions verticalAlignment { get => (VerticalAlignmentOptions)((int)align & 0xff00); set => Set(ref align, (TextAlignmentOptions)((int)align & 0xff | (int)value)); }
        public float characterSpacing { get => charSpace; set => Set(ref charSpace, value); }
        public float wordSpacing { get => wordSpace; set => Set(ref wordSpace, value); }
        public float lineSpacing { get => lineSpace; set => Set(ref lineSpace, value); }
        public float paragraphSpacing { get => paraSpace; set => Set(ref paraSpace, value); }
        public TextWrappingModes textWrappingMode { get => wrap; set => Set(ref wrap, value); }
        [Obsolete("The enabledWordWrapping property is now obsolete. Please use the textWrappingMode property.")]
        public bool enableWordWrapping { get => wrap == TextWrappingModes.Normal || wrap == TextWrappingModes.PreserveWhitespace; set => textWrappingMode = value ? TextWrappingModes.Normal : TextWrappingModes.NoWrap; }
        public float wordWrappingRatios { get; set; } = 0.4f;
        public TextOverflowModes overflowMode { get => over; set => Set(ref over, value); }
        public bool isTextOverflowing { get { Settle(); return overflowing; } }
        public bool isTextTruncated { get { Settle(); return cut; } }
        public int firstOverflowCharacterIndex { get { Settle(); return overflowAt; } }
        [Obsolete("The \"enableKerning\" property has been deprecated. Use the \"fontFeatures\" property to control what features are enabled on the text component.")]
        public bool enableKerning { get => true; set { } }
        public bool extraPadding { get; set; }
        public bool richText { get => rich; set => Set(ref rich, value); }
        public bool parseCtrlCharacters { get => escapes; set => Set(ref escapes, value); }
        public bool isRightToLeftText { get => false; set { if (value) Tell("rtl", "Right to left text is not supported by the runner."); } }
        public bool isOverlay { get; set; }
        public bool isOrthographic { get; set; } = true;
        public bool enableCulling { get; set; }
        public TextRenderFlags renderMode { get; set; } = TextRenderFlags.Render;
        public int firstVisibleCharacter { get => firstVisible; set { if (firstVisible == value) return; firstVisible = value; Restyled(); } }
        /// <summary>For text that types itself: characters beyond this count are laid out but not drawn.</summary>
        public int maxVisibleCharacters { get => maxChars; set { if (maxChars == value) return; maxChars = value; Restyled(); } }
        public int maxVisibleWords { get => maxWords; set { if (maxWords == value) return; maxWords = value; Restyled(); } }
        public int maxVisibleLines { get => maxLines; set { if (maxLines == value) return; maxLines = value; Restyled(); } }
        public bool useMaxVisibleDescender { get; set; } = true;
        public int pageToDisplay { get => page; set { if (page == value) return; page = value; Restyled(); } }
        /// <summary>Left, top, right, bottom. Positive values move the text inwards.</summary>
        public virtual Vector4 margin { get => pad; set => Set(ref pad, value); }
        public bool havePropertiesChanged { get; set; }

        // ---------------------------------------------------------------- results

        /// <summary>Characters, lines, words and links as laid out. Kept up to date from the first time it is asked for.</summary>
        public TMP_TextInfo textInfo { get { if (info == null) { info = new TMP_TextInfo(this); Generate(); } else Settle(); return info; } }
        public Bounds textBounds { get { Settle(); return ink; } }
        public Bounds bounds => textBounds;
        public virtual float renderedWidth { get { Settle(); return shownWidth; } }
        public virtual float renderedHeight { get { Settle(); return shownHeight; } }
        public Vector2 GetRenderedValues() => new Vector2(renderedWidth, renderedHeight);
        public Vector2 GetRenderedValues(bool onlyVisibleCharacters) => GetRenderedValues();
        /// <summary>Width on one line, and height at the present width.</summary>
        public virtual float preferredWidth { get { Measure(); return preferred.x; } }
        public virtual float preferredHeight { get { Measure(); return preferred.y; } }
        public float minWidth => 0f;
        public float minHeight => 0f;
        public float maxWidth => 0f;
        public float maxHeight => 0f;
        public float flexibleWidth => -1f;
        public float flexibleHeight => -1f;
        public int layoutPriority => 0;

        void Measure()
        {
            if (preferredKnown) return; preferredKnown = true; float s = auto ? sizeMax : size; Vector2 one = Size(Source, float.MaxValue, TextWrappingModes.NoWrap, s); float w = rectTransform.rect.width - pad.x - pad.z; preferred = new Vector2(one.x + Mathf.Max(0f, pad.x) + Mathf.Max(0f, pad.z), (wrap == TextWrappingModes.NoWrap || one.x <= w ? one.y : Size(Source, w, wrap, auto ? usedSize : size).y) + Mathf.Max(0f, pad.y) + Mathf.Max(0f, pad.w));
        }
        Vector2 Size(ReadOnlySpan<char> s, float width, TextWrappingModes mode, float at) { var l = TextLayout.Shared; l.Read(this, s, at, width < 1e30f ? width : 0f); l.Break(this, width, mode, at); return new Vector2(l.width, l.height); }
        public Vector2 GetPreferredValues() => new Vector2(preferredWidth, preferredHeight);
        /// <summary>Room the current text needs when it may use the given width.</summary>
        public Vector2 GetPreferredValues(float width, float height) => Size(Source, width, wrap, auto ? sizeMax : size);
        public Vector2 GetPreferredValues(string text) => Size((text ?? "").AsSpan(), float.MaxValue, TextWrappingModes.NoWrap, auto ? sizeMax : size);
        public Vector2 GetPreferredValues(string text, float width, float height) => Size((text ?? "").AsSpan(), width, wrap, auto ? sizeMax : size);

        /// <summary>Runs layout and mesh now if something changed since the last time.</summary>
        internal abstract void Settle();
        internal abstract void Generate();
        public virtual void ForceMeshUpdate(bool ignoreActiveState = false, bool forceTextReparsing = false) { if (ignoreActiveState || isActiveAndEnabled) Generate(); }
        public virtual TMP_TextInfo GetTextInfo(string text) { this.text = text; Generate(); return textInfo; }
        public virtual void UpdateMeshPadding() => Restyled();
        public virtual void UpdateVertexData() { }
        public virtual void UpdateVertexData(TMP_VertexDataUpdateFlags flags) { }
        public virtual void ClearMesh() => canvasRenderer.Clear();
        public virtual void ComputeMarginSize() { }
        /// <summary>The text without tags.</summary>
        public virtual string GetParsedText() { var l = TextLayout.Shared; l.Read(this, Source, size, 0f); var s = new StringBuilder(l.count); for (int i = 0; i < l.count; i++) { int c = l.cells[i].Code; if (c > 0xffff) s.Append(char.ConvertFromUtf32(c)); else if (!l.cells[i].Is(CellFlags.Place) && c != 0x2060) s.Append((char)c); } return s.ToString(); }

        // ---------------------------------------------------------------- setting text without garbage

        char[] Room(int n) { if (chars == null || chars.Length < n) Array.Resize(ref chars, Mathf.NextPowerOfTwo(Mathf.Max(16, n))); return chars; }
        void Took(int n) { charCount = n; fromChars = true; Changed(); }
        public void SetCharArray(char[] sourceText) => SetCharArray(sourceText, 0, sourceText?.Length ?? 0);
        public void SetCharArray(char[] sourceText, int start, int length)
        {
            if (sourceText == null) { Took(0); return; } if (start < 0 || length < 0 || start + length > sourceText.Length) throw new ArgumentOutOfRangeException(nameof(length));
            var src = new ReadOnlySpan<char>(sourceText, start, length); if (Source.SequenceEqual(src)) return; src.CopyTo(Room(length)); Took(length);
        }
        public void SetText(string sourceText) => text = sourceText;
        public void SetText(char[] sourceText) => SetCharArray(sourceText);
        public void SetText(char[] sourceText, int start, int length) => SetCharArray(sourceText, start, length);
        public void SetText(StringBuilder sourceText)
        {
            int n = sourceText?.Length ?? 0; Room(n); bool same = fromChars && n == charCount; if (n > 0) { int at = 0; foreach (var chunk in sourceText.GetChunks()) { var to = chars.AsSpan(at, chunk.Length); if (same && !chunk.Span.SequenceEqual(to)) same = false; chunk.Span.CopyTo(to); at += chunk.Length; } } if (!same) Took(n);
        }
        public void SetText(string sourceText, float arg0) => Format(sourceText, 1, arg0, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
        public void SetText(string sourceText, float arg0, float arg1) => Format(sourceText, 2, arg0, arg1, 0f, 0f, 0f, 0f, 0f, 0f);
        public void SetText(string sourceText, float arg0, float arg1, float arg2) => Format(sourceText, 3, arg0, arg1, arg2, 0f, 0f, 0f, 0f, 0f);
        public void SetText(string sourceText, float arg0, float arg1, float arg2, float arg3) => Format(sourceText, 4, arg0, arg1, arg2, arg3, 0f, 0f, 0f, 0f);
        public void SetText(string sourceText, float arg0, float arg1, float arg2, float arg3, float arg4) => Format(sourceText, 5, arg0, arg1, arg2, arg3, arg4, 0f, 0f, 0f);
        public void SetText(string sourceText, float arg0, float arg1, float arg2, float arg3, float arg4, float arg5) => Format(sourceText, 6, arg0, arg1, arg2, arg3, arg4, arg5, 0f, 0f);
        public void SetText(string sourceText, float arg0, float arg1, float arg2, float arg3, float arg4, float arg5, float arg6) => Format(sourceText, 7, arg0, arg1, arg2, arg3, arg4, arg5, arg6, 0f);
        public void SetText(string sourceText, float arg0, float arg1, float arg2, float arg3, float arg4, float arg5, float arg6, float arg7) => Format(sourceText, 8, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7);

        /// <summary>{0} prints a number as short as possible, {0:2} with two decimals, {0:000.0} with leading zeros and one decimal.</summary>
        void Format(string f, int args, float a0, float a1, float a2, float a3, float a4, float a5, float a6, float a7)
        {
            Span<float> v = stackalloc float[8] { a0, a1, a2, a3, a4, a5, a6, a7 }; Span<char> o = stackalloc char[1024]; int n = 0; f ??= "";
            for (int i = 0; i < f.Length && n < o.Length - 48; i++)
            {
                char c = f[i]; if (c != '{' || i + 2 >= f.Length || f[i + 1] < '0' || f[i + 1] > '7') { o[n++] = c; continue; }
                int end = f.IndexOf('}', i); if (end < 0) { o[n++] = c; continue; } int which = f[i + 1] - '0', whole = 0, decimals = -1;
                if (f[i + 2] == ':') { var spec = f.AsSpan(i + 3, end - i - 3); if (spec.Length == 1 && spec[0] >= '1' && spec[0] <= '9') decimals = spec[0] - '0'; else { int dot = spec.IndexOf('.'); whole = dot < 0 ? spec.Length : dot; decimals = dot < 0 ? 0 : spec.Length - dot - 1; } }
                if (which < args) n += Number(o.Slice(n), v[which], whole, decimals); i = end;
            }
            var made = o.Slice(0, n); if (Source.SequenceEqual(made)) return; made.CopyTo(Room(n)); Took(n);
        }
        static int Number(Span<char> o, float value, int whole, int decimals)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) { o[0] = '-'; o[1] = '-'; return 2; } double v = Math.Abs((double)(decimal)Math.Clamp(value, -1e15f, 1e15f)); int d = decimals < 0 ? 5 : Math.Min(decimals, 9); long scale = 1; for (int i = 0; i < d; i++) scale *= 10; double all = Math.Floor(v * scale + 0.5); if (all > 9e18) all = 9e18; long total = (long)all, left = total / scale, right = total % scale;
            if (decimals < 0) while (d > 0 && right % 10 == 0) { right /= 10; d--; } int n = 0; if (value < 0f && total != 0) o[n++] = '-'; Span<char> digits = stackalloc char[20]; int k = 0; do { digits[k++] = (char)('0' + left % 10); left /= 10; } while (left > 0); for (int i = k; i < whole; i++) o[n++] = '0'; while (k > 0) o[n++] = digits[--k];
            if (d > 0) { o[n++] = '.'; for (int i = d - 1; i >= 0; i--) { o[n + i] = (char)('0' + right % 10); right /= 10; } n += d; } return n;
        }

        // ---------------------------------------------------------------- notices, once each

        internal void Tell(string key, string message) { if (!TMP_Settings.warningsDisabled && Told.Add(key)) Debug.LogWarning(message, this); }
        internal void ReportMissing(int code) => Tell("glyph" + code, "The baked fonts have no character U+" + code.ToString("X4") + "; a box is shown instead. Add it in FontBaker.");
        internal void ReportTag(ReadOnlySpan<char> name) { string n = name.ToString(); Tell("tag" + n, "The runner reads but ignores the text tag <" + n + ">."); }
        internal void UseSize(float s) => usedSize = s;
        internal float BaseSize => size;
        internal VertexGradient Corners => corners;
        protected override void OnRectTransformDimensionsChange() { preferredKnown = false; base.OnRectTransformDimensionsChange(); }
    }
}
