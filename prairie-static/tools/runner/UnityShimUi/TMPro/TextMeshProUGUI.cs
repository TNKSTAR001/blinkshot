using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace TMPro
{
    /// <summary>Text on a canvas.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class TextMeshProUGUI : TMP_Text, ILayoutElement
    {
        /// <summary>
        /// How far the shader's settings reach, in em. Unity scales them by the atlas padding of the font asset; these are the values for its usual asset, sampled at 90 points with
        /// 9 texels of padding, so the same numbers look the same in both hosts.
        /// </summary>
        const float OutlineReach = 0.05f, DilateReach = 0.041f, UnderlayReach = 0.081f, SoftReach = 0.081f, Slant = 0.2f;

        internal static readonly List<TextMeshProUGUI> Live = new List<TextMeshProUGUI>();
        static readonly TextStyle Reading = new TextStyle(); TextStyle style = TextStyle.Plain; bool stale = true, underlay; Color32 underlayColor, faceTint; Vector2 underlayShift; bool tinted;
        public TextMeshProUGUI() { raycastTarget = TMP_Settings.enableRaycastTarget; }

        protected override void OnEnable() { Live.Add(this); base.OnEnable(); }
        protected override void OnDisable() { Live.Remove(this); base.OnDisable(); }
        public override void SetVerticesDirty() { stale = true; base.SetVerticesDirty(); }
        protected override void UpdateMaterial() { canvasRenderer.SetMaterial(null, 0); canvasRenderer.SetTexture(null); }
        protected override void UpdateGeometry() { if (stale) Generate(); }
        internal override void Settle() { if (stale) Generate(); }
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
        public void CalculateLayoutInputHorizontal() { }
        public void CalculateLayoutInputVertical() { }
        public Vector4 maskOffset { get; set; }
        public new CanvasRenderer canvasRenderer => base.canvasRenderer;

        /// <summary>Texts whose material was edited since their last mesh.</summary>
        internal static void WatchMaterials() { for (int i = 0; i < Live.Count; i++) if (Live[i].MaterialChanged()) Live[i].SetVerticesDirty(); }

        void ReadMaterial()
        {
            var m = Look; bool known = BuiltinShaders.IsText(m), mobile = known && m.shader.name.Contains("Mobile"); if (!known) { style = TextStyle.Plain; underlay = tinted = false; return; }
            float N(int id) => m.GetFloat(id); float face = N(ShaderUtilities.ID_FaceDilate), soft = N(ShaderUtilities.ID_OutlineSoftness), line = !mobile || m.IsKeywordEnabled(ShaderUtilities.Keyword_Outline) ? Mathf.Clamp01(N(ShaderUtilities.ID_OutlineWidth)) : 0f; underlay = m.IsKeywordEnabled(ShaderUtilities.Keyword_Underlay);
            var s = Reading; s.Shape = new Vector4(face * DilateReach * 2f, soft * SoftReach, line * OutlineReach, (face * 2f + N(ShaderUtilities.ID_UnderlayDilate)) * DilateReach); s.UnderlaySoftness = N(ShaderUtilities.ID_UnderlaySoftness) * SoftReach;
            // The shader's colours are marked HDR: their numbers are linear light already.
            Color o = m.GetColor(ShaderUtilities.ID_OutlineColor), u = m.GetColor(ShaderUtilities.ID_UnderlayColor), f = m.GetColor(ShaderUtilities.ID_FaceColor); s.Outline = new Vector4(o.r, o.g, o.b, o.a); if (!s.Same(style)) style = s.Copy();
            Color g = u.gamma; g.a = u.a; underlayColor = g; underlayShift = new Vector2(N(ShaderUtilities.ID_UnderlayOffsetX), N(ShaderUtilities.ID_UnderlayOffsetY)) * UnderlayReach; if (u.a <= 0f) underlay = false; Color t = f.gamma; t.a = f.a; faceTint = t; tinted = f != Color.white;
        }

        internal override void Generate()
        {
            stale = false; MaterialChanged(); ReadMaterial(); var l = TextLayout.Shared; Rect r = rectTransform.rect; Vector4 m = margin; float w = r.width - m.x - m.z, h = r.height - m.y - m.w; if (enableAutoSizing) UseSize(Largest(l, w, h)); else UseSize(BaseSize);
            float size = UsedSize; l.Read(this, Source, size, w); l.Break(this, w, textWrappingMode, size); float fullHeight = l.height;
            if (!l.Fit(this, w, h, overflowMode) && l.truncated) Tell("hidden" + name, "Text '" + name + "' is " + h.ToString("0.#") + " units high but one line needs " + fullHeight.ToString("0.#") + "; with overflow mode " + overflowMode + " nothing of it shows.");
            overflowing = l.firstOverflow >= 0; cut = l.truncated; overflowAt = l.firstOverflow; l.Align(w); shownWidth = 0f; for (int i = 0; i < l.lineCount; i++) shownWidth = Mathf.Max(shownWidth, l.lines[i].Width + l.lines[i].Indent);
            shownHeight = l.lineCount > 0 ? l.lines[0].Ascent - l.lines[l.lineCount - 1].Baseline - l.lines[l.lineCount - 1].Descent : 0f; var g = canvasRenderer.geometry; g.Clear(); g.hasModes = true; Emit(l, g, r, m, w, size); canvasRenderer.style = style; canvasRenderer.Changed();
        }

        /// <summary>Largest size at which everything fits without breaking a word, to a twentieth of a unit.</summary>
        float Largest(TextLayout l, float w, float h)
        {
            float lo = Mathf.Max(0.1f, fontSizeMin), hi = Mathf.Max(lo, fontSizeMax); if (Fits(hi)) return hi; for (int i = 0; i < 14 && hi - lo > 0.05f; i++) { float mid = (lo + hi) * 0.5f; if (Fits(mid)) lo = mid; else hi = mid; }
            return Mathf.Max(fontSizeMin, Mathf.Floor(lo * 20f) / 20f);
            bool Fits(float s) { l.Read(this, Source, s, w); l.Break(this, w, textWrappingMode, s); return !l.wordBroken && l.width <= w + 0.01f && l.height <= h + 0.01f; }
        }

        // ---------------------------------------------------------------- mesh

        void Emit(TextLayout l, UiGeometry g, Rect r, Vector4 m, float w, float size)
        {
            ink = default; if (info != null) Report(l, 0f, 0f); if (l.lineCount == 0 || renderMode == TextRenderFlags.DontRender) return; ref LineBox top = ref l.lines[0]; float left = r.xMin + m.x, high = r.yMax - m.y, low = r.yMin + m.w, y;
            switch (verticalAlignment)
            {
                case VerticalAlignmentOptions.Middle: y = (high + low + shownHeight) * 0.5f - top.Ascent; break; case VerticalAlignmentOptions.Bottom: y = low + shownHeight - top.Ascent; break; case VerticalAlignmentOptions.Baseline: y = (r.yMin + r.yMax) * 0.5f; break;
                case VerticalAlignmentOptions.Capline: y = (high + low) * 0.5f - font.face.CapHeight * size * 0.5f; break; case VerticalAlignmentOptions.Geometry: { Letters(l, out float a, out float b); y = (high + low - a - b) * 0.5f; break; } default: y = high - top.Ascent; break;
            }
            float scale = PixelsPerUnit(); int shown = VisibleLimit(l); Marks(l, g, left, y, shown); if (underlay) Glyphs(l, g, left, y, shown, scale, true); Glyphs(l, g, left, y, shown, scale, false); Rules(l, g, left, y, shown, scale); if (info != null) Report(l, left, y);
        }
        float PixelsPerUnit()
        {
            var c = canvas; if (!c || c.renderMode == RenderMode.WorldSpace) return 0f; Matrix4x4 a = rectTransform.LocalToWorld; float s = Mathf.Sqrt(a.m00 * a.m00 + a.m10 * a.m10 + a.m20 * a.m20); if (c.renderMode != RenderMode.ScreenSpaceOverlay) { float root = c.rootCanvas.rt.lossyScale.x; s = root > 0f ? s / root * c.scaleFactor : 0f; } return s;
        }
        int VisibleLimit(TextLayout l)
        {
            int n = maxVisibleCharacters; if (maxVisibleWords < 99999) { int words = 0; bool inside = false; for (int i = 0; i < l.count; i++) { bool letter = l.cells[i].Glyph >= 0 && !l.cells[i].Is(CellFlags.Space); if (letter && !inside && ++words > maxVisibleWords) { n = Math.Min(n, i); break; } inside = letter; } } return n;
        }
        /// <summary>Highest and lowest ink relative to the first baseline.</summary>
        void Letters(TextLayout l, out float up, out float down)
        {
            up = float.MinValue; down = float.MaxValue; for (int k = 0; k < l.lineCount; k++) for (int i = l.lines[k].First; i < l.lines[k].Shown; i++) { ref Cell c = ref l.cells[i]; if (c.Glyph < 0) continue; ref GlyphData d = ref FontData.Shared.Faces[c.Face].Glyphs[c.Glyph]; if (!d.HasInk) continue; float b = l.lines[k].Baseline + c.Raise; up = Mathf.Max(up, b + d.Y1 * c.Size); down = Mathf.Min(down, b + d.Y0 * c.Size); }
            if (up < down) up = down = 0f;
        }

        void Glyphs(TextLayout l, UiGeometry g, float left, float y, int shown, float scale, bool behind)
        {
            var data = FontData.Shared; float iw = 1f / data.Width, ih = 1f / data.Height, reach = behind ? Mathf.Max(0f, style.Shape.w) + style.UnderlaySoftness : Mathf.Max(0f, style.Shape.x + style.Shape.z) + style.Shape.y; int lineLimit = Math.Min(l.lineCount, maxVisibleLines); bool any = false; float x0 = 0f, y0 = 0f, x1 = 0f, y1 = 0f; g.Reserve(g.vertexCount + l.count * 4, g.indexCount + l.count * 6);
            for (int k = 0; k < lineLimit; k++)
            {
                ref LineBox line = ref l.lines[k]; float shift = left + line.X, pushed = 0f, baseline = y + line.Baseline;
                for (int i = line.First; i < line.Shown; i++)
                {
                    ref Cell c = ref l.cells[i]; if (c.Is(CellFlags.Space)) { pushed += line.Stretch; continue; } if (c.Glyph < 0 || i < firstVisibleCharacter || i >= shown) continue; var f = data.Faces[c.Face]; ref GlyphData d = ref f.Glyphs[c.Glyph]; if (!d.HasInk) continue;
                    // Around the letter there must be room for the soft edge (a pixel) and for whatever the effects add; no more, because every extra texel is overdraw.
                    float pixel = scale > 0f ? f.Texels / (c.Size * scale) : 8f, border = Mathf.Clamp(reach * f.Texels + pixel * 1.1f + 0.5f, 1f, data.Spread), e = border / f.Texels, s = c.Size, px = shift + pushed + c.X + c.Shift, py = baseline + c.Raise; Color32 q = c.Color; if (behind) { byte a = q.a; q = underlayColor; q.a = (byte)(q.a * a / 255); } else if (tinted) q = Multiply(q, faceTint);
                    float ax = px + (d.X0 - e) * s, ay = (d.Y0 - e) * s, bx = px + (d.X1 + e) * s, by = (d.Y1 + e) * s; if (behind) { ax += underlayShift.x * s; bx += underlayShift.x * s; ay += underlayShift.y * s; by += underlayShift.y * s; }
                    float u0 = (d.Tx - border) * iw, v0 = (d.Ty - border) * ih, u1 = (d.Tx + d.Tw + border) * iw, v1 = (d.Ty + d.Th + border) * ih; int at = g.vertexCount; float lean = c.Is(CellFlags.Italic) ? Slant : 0f; g.AddQuad(ax, ay, bx, by, u0, v0, u1, v1, q, behind ? PaintMode.Underlay : PaintMode.Glyph, (byte)f.Texels, lean); for (int n = 0; n < 4; n++) g.v[at + n].Y += py;
                    if (enableVertexGradient && !behind) { var q4 = Corners; Tint(ref g.v[at], q4.bottomLeft); Tint(ref g.v[at + 1], q4.topLeft); Tint(ref g.v[at + 2], q4.topRight); Tint(ref g.v[at + 3], q4.bottomRight); }
                    if (c.Is(CellFlags.Heavy) && !behind) { int more = g.vertexCount; g.AddQuad(ax + 0.022f * s, ay, bx + 0.022f * s, by, u0, v0, u1, v1, q, PaintMode.Glyph, (byte)f.Texels, lean); for (int n = 0; n < 4; n++) { g.v[more + n].Y += py; g.v[more + n].Color = g.v[at + n].Color; } }
                    if (behind) continue; float ix0 = px + d.X0 * s, ix1 = px + d.X1 * s, iy0 = py + d.Y0 * s, iy1 = py + d.Y1 * s; if (!any) { any = true; x0 = ix0; x1 = ix1; y0 = iy0; y1 = iy1; } else { x0 = Mathf.Min(x0, ix0); x1 = Mathf.Max(x1, ix1); y0 = Mathf.Min(y0, iy0); y1 = Mathf.Max(y1, iy1); }
                }
            }
            if (any) ink = new Bounds(new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f), new Vector3(x1 - x0, y1 - y0));
        }
        static Color32 Multiply(Color32 a, Color32 b) => new Color32((byte)(a.r * b.r / 255), (byte)(a.g * b.g / 255), (byte)(a.b * b.b / 255), (byte)(a.a * b.a / 255));
        static void Tint(ref UiVertex v, Color c) => v.Color = Multiply(v.Color, c);

        /// <summary>Runs of cells that share a flag and a colour, per line.</summary>
        void Marks(TextLayout l, UiGeometry g, float left, float y, int shown)
        {
            for (int k = 0; k < l.lineCount && k < maxVisibleLines; k++)
            {
                ref LineBox line = ref l.lines[k]; float pushed = 0f; for (int i = line.First; i < line.Shown;)
                {
                    if (l.cells[i].Is(CellFlags.Space)) pushed += line.Stretch; if (!l.cells[i].Is(CellFlags.Mark) || i >= shown) { i++; continue; } float from = l.cells[i].X + pushed - (l.cells[i].Is(CellFlags.Space) ? line.Stretch : 0f); Color32 c = l.cells[i].MarkColor; int j = i; while (j < line.Shown && j < shown && l.cells[j].Is(CellFlags.Mark) && Equals(l.cells[j].MarkColor, c)) { if (j > i && l.cells[j].Is(CellFlags.Space)) pushed += line.Stretch; j++; }
                    float to = l.cells[j - 1].After - l.cells[j - 1].Trail + pushed, x = left + line.X, b = y + line.Baseline; g.AddQuad(x + from, b + line.Descent, x + to, b + line.Ascent, 0f, 0f, 0f, 0f, c, PaintMode.Solid, 0); i = j;
                }
            }
        }
        void Rules(TextLayout l, UiGeometry g, float left, float y, int shown, float scale)
        {
            for (int k = 0; k < l.lineCount && k < maxVisibleLines; k++) { Rule(l, g, ref l.lines[k], left, y, shown, scale, CellFlags.Underline); Rule(l, g, ref l.lines[k], left, y, shown, scale, CellFlags.Strike); }
        }
        void Rule(TextLayout l, UiGeometry g, ref LineBox line, float left, float y, int shown, float scale, CellFlags flag)
        {
            float pushed = 0f; for (int i = line.First; i < line.Shown;)
            {
                bool space = l.cells[i].Is(CellFlags.Space); if (!l.cells[i].Is(flag) || i >= shown) { if (space) pushed += line.Stretch; i++; continue; } ref Cell a = ref l.cells[i]; float from = a.X + pushed; int j = i; while (j < line.Shown && j < shown && l.cells[j].Is(flag) && Equals(l.cells[j].Color, a.Color)) { if (l.cells[j].Is(CellFlags.Space)) pushed += line.Stretch; j++; }
                float to = l.cells[j - 1].After - l.cells[j - 1].Trail + pushed; var f = FontData.Shared.Faces[a.Face]; bool under = flag == CellFlags.Underline; float half = (under ? f.UnderlineThickness : f.StrikeThickness) * a.LineSize * 0.5f, middle = y + line.Baseline + (under ? f.UnderlineOffset : f.StrikeOffset) * a.LineSize - half, soft = scale > 0f ? 1f / scale : half, reach = half + soft, x = left + line.X; if (half <= 0f) half = a.LineSize * 0.03f;
                int at = g.vertexCount; Color32 q = tinted ? Multiply(a.Color, faceTint) : a.Color; g.AddQuad(x + from, middle - reach, x + to, middle + reach, 0f, 0f, 0f, 0f, q, PaintMode.Rule, 0); g.v[at].U = g.v[at + 3].U = -reach; g.v[at + 1].U = g.v[at + 2].U = reach; for (int n = 0; n < 4; n++) g.v[at + n].V = half; i = j;
            }
        }
        static bool Equals(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        // ---------------------------------------------------------------- textInfo

        void Report(TextLayout l, float left, float y)
        {
            var o = info; int n = l.lineCount > 0 ? l.count : 0; o.characterCount = n; o.lineCount = l.lineCount; o.spaceCount = o.wordCount = o.linkCount = 0; o.pageCount = 1; o.materialCount = 1; if (o.characterInfo.Length < n) TMP_TextInfo.Resize(ref o.characterInfo, n); if (o.lineInfo.Length < l.lineCount) TMP_TextInfo.Resize(ref o.lineInfo, l.lineCount); int shown = VisibleLimit(l);
            for (int k = 0; k < l.lineCount; k++)
            {
                ref LineBox line = ref l.lines[k]; var li = new TMP_LineInfo { firstCharacterIndex = line.First, lastCharacterIndex = Math.Max(line.First, line.End - 1), characterCount = line.End - line.First, firstVisibleCharacterIndex = line.First, lastVisibleCharacterIndex = Math.Max(line.First, line.Shown - 1), visibleCharacterCount = 0, length = line.Width, ascender = y + line.Baseline + line.Ascent, baseline = y + line.Baseline, descender = y + line.Baseline + line.Descent, lineHeight = line.Ascent - line.Descent, maxAdvance = left + line.X + line.Width, width = rectTransform.rect.width, alignment = (HorizontalAlignmentOptions)line.Align, marginLeft = margin.x, marginRight = margin.z }; float pushed = 0f; bool word = false; float x0 = float.MaxValue, x1 = float.MinValue;
                for (int i = line.First; i < line.End && i < n; i++)
                {
                    ref Cell c = ref l.cells[i]; bool space = c.Is(CellFlags.Space), drawn = i < line.Shown && i < shown && i >= firstVisibleCharacter && k < maxVisibleLines && c.Glyph >= 0 && !space; float x = left + line.X + c.X + pushed, b = y + line.Baseline + c.Raise; var f = FontData.Shared.Faces[c.Face]; if (space) { pushed += line.Stretch; o.spaceCount++; li.spaceCount++; }
                    var ci = new TMP_CharacterInfo { character = c.Code < 0x10000 ? (char)c.Code : '?', index = c.Source, stringLength = c.Code < 0x10000 ? 1 : 2, fontAsset = TMP_FontAsset.Of(f), pointSize = c.Size, lineNumber = k, origin = x, xAdvance = left + line.X + c.After + pushed, baseLine = y + line.Baseline, ascender = b + f.Ascent * c.Size, descender = b + f.Descent * c.Size, scale = c.Size / f.Texels, aspectRatio = 1f, color = c.Color, underlineColor = c.Color, strikethroughColor = c.Color, highlightColor = c.MarkColor, isVisible = drawn, material = Look, style = Style(c) };
                    if (c.Glyph >= 0) { ref GlyphData d = ref f.Glyphs[c.Glyph]; float s = c.Size, gx = x + c.Shift; ci.bottomLeft = new Vector3(gx + d.X0 * s, b + d.Y0 * s); ci.topRight = new Vector3(gx + d.X1 * s, b + d.Y1 * s); } else { ci.bottomLeft = new Vector3(x, b); ci.topRight = new Vector3(ci.xAdvance, b + f.Ascent * c.Size); }
                    ci.topLeft = new Vector3(ci.bottomLeft.x, ci.topRight.y); ci.bottomRight = new Vector3(ci.topRight.x, ci.bottomLeft.y); o.characterInfo[i] = ci; if (drawn) { li.visibleCharacterCount++; x0 = Mathf.Min(x0, ci.bottomLeft.x); x1 = Mathf.Max(x1, ci.topRight.x); }
                    bool letter = c.Code < 0x10000 && char.IsLetterOrDigit((char)c.Code) || word && (c.Code == '\'' || c.Code == 0x2019 || c.Code == '-');
                    if (letter && !word) { word = true; li.wordCount++; if (o.wordInfo.Length <= o.wordCount) TMP_TextInfo.Resize(ref o.wordInfo, o.wordCount + 1); o.wordInfo[o.wordCount++] = new TMP_WordInfo { textComponent = this, firstCharacterIndex = i, lastCharacterIndex = i, characterCount = 1 }; } else if (letter) { ref TMP_WordInfo wi = ref o.wordInfo[o.wordCount - 1]; wi.lastCharacterIndex = i; wi.characterCount++; } else word = false;
                }
                if (x1 >= x0) li.lineExtents = new Extents(new Vector2(x0, li.descender), new Vector2(x1, li.ascender)); o.lineInfo[k] = li;
            }
            if (o.linkInfo.Length < l.linkCount) TMP_TextInfo.Resize(ref o.linkInfo, l.linkCount); for (int i = 0; i < l.linkCount; i++) { var s = l.links[i]; int last = s.Last >= 0 ? s.Last : l.count - 1; if (last < s.First) continue; o.linkInfo[o.linkCount++] = new TMP_LinkInfo { textComponent = this, linkIdFirstCharacterIndex = s.IdStart, linkIdLength = s.IdLength, linkTextfirstCharacterIndex = s.First, linkTextLength = last - s.First + 1 }; }
        }
        static FontStyles Style(in Cell c) => (c.Is(CellFlags.Underline) ? FontStyles.Underline : 0) | (c.Is(CellFlags.Strike) ? FontStyles.Strikethrough : 0) | (c.Is(CellFlags.Italic) ? FontStyles.Italic : 0) | (c.Is(CellFlags.Mark) ? FontStyles.Highlight : 0) | (c.Is(CellFlags.Heavy) ? FontStyles.Bold : 0);
    }

    /// <summary>Finds characters, words and links under a point. The camera is null for overlay canvases.</summary>
    public static class TMP_TextUtilities
    {
        public static int FindIntersectingLink(TMP_Text text, Vector3 position, Camera camera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(text.rectTransform, position, camera, out Vector2 p)) return -1; var t = text.textInfo;
            for (int i = 0; i < t.linkCount; i++) for (int c = 0; c < t.linkInfo[i].linkTextLength; c++) { var ci = t.characterInfo[t.linkInfo[i].linkTextfirstCharacterIndex + c]; if (p.x >= ci.origin && p.x <= ci.xAdvance && p.y >= ci.descender && p.y <= ci.ascender) return i; } return -1;
        }
        public static int FindIntersectingCharacter(TMP_Text text, Vector3 position, Camera camera, bool visibleOnly)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(text.rectTransform, position, camera, out Vector2 p)) return -1; var t = text.textInfo; for (int i = 0; i < t.characterCount; i++) { var ci = t.characterInfo[i]; if (visibleOnly && !ci.isVisible) continue; if (p.x >= ci.origin && p.x <= ci.xAdvance && p.y >= ci.descender && p.y <= ci.ascender) return i; } return -1;
        }
    }
}
