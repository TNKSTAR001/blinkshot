using System;
using PrairieStatic.Runner.Ui;
using UnityEngine;

namespace UnityEngine.TextCore
{
    /// <summary>Metrics of a face in font asset units, which here are texels at the sampling size.</summary>
    [Serializable]
    public struct FaceInfo
    {
        public string familyName { get; set; }
        public string styleName { get; set; }
        public float pointSize { get; set; }
        public float scale { get; set; }
        public float lineHeight { get; set; }
        public float ascentLine { get; set; }
        public float capLine { get; set; }
        public float meanLine { get; set; }
        public float baseline { get; set; }
        public float descentLine { get; set; }
        public float superscriptOffset { get; set; }
        public float superscriptSize { get; set; }
        public float subscriptOffset { get; set; }
        public float subscriptSize { get; set; }
        public float underlineOffset { get; set; }
        public float underlineThickness { get; set; }
        public float strikethroughOffset { get; set; }
        public float strikethroughThickness { get; set; }
        public float tabWidth { get; set; }
    }
}
namespace TMPro
{
    [Flags] public enum HorizontalAlignmentOptions { Left = 1, Center = 2, Right = 4, Justified = 8, Flush = 16, Geometry = 32 }
    [Flags] public enum VerticalAlignmentOptions { Top = 256, Middle = 512, Bottom = 1024, Baseline = 2048, Geometry = 4096, Capline = 8192 }
    public enum TextAlignmentOptions
    {
        TopLeft = 257, Top = 258, TopRight = 260, TopJustified = 264, TopFlush = 272, TopGeoAligned = 288, Left = 513, Center = 514, Right = 516, Justified = 520, Flush = 528, CenterGeoAligned = 544, BottomLeft = 1025, Bottom = 1026, BottomRight = 1028, BottomJustified = 1032, BottomFlush = 1040, BottomGeoAligned = 1056,
        BaselineLeft = 2049, Baseline = 2050, BaselineRight = 2052, BaselineJustified = 2056, BaselineFlush = 2064, BaselineGeoAligned = 2080, MidlineLeft = 4097, Midline = 4098, MidlineRight = 4100, MidlineJustified = 4104, MidlineFlush = 4112, MidlineGeoAligned = 4128, CaplineLeft = 8193, Capline = 8194, CaplineRight = 8196, CaplineJustified = 8200, CaplineFlush = 8208, CaplineGeoAligned = 8224, Converted = 65535
    }
    public enum TextOverflowModes { Overflow = 0, Ellipsis = 1, Masking = 2, Truncate = 3, ScrollRect = 4, Page = 5, Linked = 6 }
    public enum TextWrappingModes { NoWrap = 0, Normal = 1, PreserveWhitespace = 2, PreserveWhitespaceNoWrap = 3 }
    [Flags] public enum FontStyles { Normal = 0, Bold = 1, Italic = 2, Underline = 4, LowerCase = 8, UpperCase = 16, SmallCaps = 32, Strikethrough = 64, Superscript = 128, Subscript = 256, Highlight = 512 }
    public enum FontWeight { Thin = 100, ExtraLight = 200, Light = 300, Regular = 400, Medium = 500, SemiBold = 600, Bold = 700, Heavy = 800, Black = 900 }
    public enum TextRenderFlags { DontRender = 0, Render = 255 }
    [Flags] public enum TMP_VertexDataUpdateFlags { None = 0, Vertices = 1, Uv0 = 2, Uv2 = 4, Uv4 = 8, Colors32 = 16, All = 255 }
    public enum TMP_TextElementType { Character = 0, Sprite = 1 }

    [Serializable]
    public struct VertexGradient
    {
        public Color topLeft, topRight, bottomLeft, bottomRight;
        public VertexGradient(Color color) { topLeft = topRight = bottomLeft = bottomRight = color; }
        public VertexGradient(Color color0, Color color1, Color color2, Color color3) { topLeft = color0; topRight = color1; bottomLeft = color2; bottomRight = color3; }
    }
    public struct Extents
    {
        public Vector2 min, max; public Extents(Vector2 min, Vector2 max) { this.min = min; this.max = max; }
        public override string ToString() => "Min (" + min.x + ", " + min.y + ")   Max (" + max.x + ", " + max.y + ")";
    }

    /// <summary>One character after layout. Positions are in the text object's space.</summary>
    public struct TMP_CharacterInfo
    {
        public TMP_TextElementType elementType; public char character; public int index, stringLength; public TMP_FontAsset fontAsset; public Material material; public int materialReferenceIndex; public bool isUsingAlternateTypeface; public float pointSize; public int lineNumber, pageNumber, vertexIndex;
        public Vector3 topLeft, bottomLeft, topRight, bottomRight; public float origin, xAdvance, ascender, baseLine, descender, aspectRatio, scale; public Color32 color, underlineColor, strikethroughColor, highlightColor; public int underlineVertexIndex, strikethroughVertexIndex; public FontStyles style; public bool isVisible;
    }
    public struct TMP_LineInfo
    {
        public int characterCount, visibleCharacterCount, spaceCount, visibleSpaceCount, wordCount, firstCharacterIndex, firstVisibleCharacterIndex, lastCharacterIndex, lastVisibleCharacterIndex; public float length, lineHeight, ascender, baseline, descender, maxAdvance, width, marginLeft, marginRight; public HorizontalAlignmentOptions alignment; public Extents lineExtents;
    }
    public struct TMP_WordInfo
    {
        public TMP_Text textComponent; public int firstCharacterIndex, lastCharacterIndex, characterCount;
        public string GetWord() { var c = textComponent.textInfo.characterInfo; var s = new System.Text.StringBuilder(); for (int i = firstCharacterIndex; i <= lastCharacterIndex; i++) s.Append(c[i].character); return s.ToString(); }
    }
    public struct TMP_LinkInfo
    {
        public TMP_Text textComponent; public int hashCode, linkIdFirstCharacterIndex, linkIdLength, linkTextfirstCharacterIndex, linkTextLength;
        public string GetLinkText() { var c = textComponent.textInfo.characterInfo; var s = new System.Text.StringBuilder(); for (int i = 0; i < linkTextLength; i++) s.Append(c[linkTextfirstCharacterIndex + i].character); return s.ToString(); }
        public string GetLinkID() => textComponent.text.Substring(linkIdFirstCharacterIndex, linkIdLength);
        public string GetLink() => GetLinkID();
    }
    public struct TMP_PageInfo { public int firstCharacterIndex, lastCharacterIndex; public float ascender, baseLine, descender; }

    /// <summary>Result of the last layout. Filled only for texts whose textInfo has been asked for. Meshes are not exposed.</summary>
    public class TMP_TextInfo
    {
        public TMP_Text textComponent; public int characterCount, spriteCount, spaceCount, wordCount, linkCount, lineCount, pageCount, materialCount; public TMP_CharacterInfo[] characterInfo = Array.Empty<TMP_CharacterInfo>(); public TMP_WordInfo[] wordInfo = Array.Empty<TMP_WordInfo>(); public TMP_LinkInfo[] linkInfo = Array.Empty<TMP_LinkInfo>(); public TMP_LineInfo[] lineInfo = Array.Empty<TMP_LineInfo>(); public TMP_PageInfo[] pageInfo = new TMP_PageInfo[1];
        public TMP_TextInfo() { }
        public TMP_TextInfo(TMP_Text textComponent) { this.textComponent = textComponent; }
        public static void Resize<T>(ref T[] array, int size) => Array.Resize(ref array, Mathf.NextPowerOfTwo(Mathf.Max(4, size)));
    }

    /// <summary>Ids and keywords of the text shader's settings.</summary>
    public static class ShaderUtilities
    {
        public static int ID_MainTex = Shader.PropertyToID("_MainTex"), ID_FaceColor = Shader.PropertyToID("_FaceColor"), ID_FaceDilate = Shader.PropertyToID("_FaceDilate"), ID_OutlineColor = Shader.PropertyToID("_OutlineColor"), ID_OutlineWidth = Shader.PropertyToID("_OutlineWidth"), ID_OutlineSoftness = Shader.PropertyToID("_OutlineSoftness"),
            ID_UnderlayColor = Shader.PropertyToID("_UnderlayColor"), ID_UnderlayOffsetX = Shader.PropertyToID("_UnderlayOffsetX"), ID_UnderlayOffsetY = Shader.PropertyToID("_UnderlayOffsetY"), ID_UnderlayDilate = Shader.PropertyToID("_UnderlayDilate"), ID_UnderlaySoftness = Shader.PropertyToID("_UnderlaySoftness"), ID_WeightNormal = Shader.PropertyToID("_WeightNormal"), ID_WeightBold = Shader.PropertyToID("_WeightBold"), ID_Sharpness = Shader.PropertyToID("_Sharpness");
        public static string Keyword_Bevel = "BEVEL_ON", Keyword_Glow = "GLOW_ON", Keyword_Underlay = "UNDERLAY_ON", Keyword_Ratios = "RATIOS_OFF", Keyword_Outline = "OUTLINE_ON";
        public static void GetShaderPropertyIDs() { }
        public static bool IsMaskingEnabled(Material material) => false;
    }

    /// <summary>Project defaults for new texts.</summary>
    public class TMP_Settings : ScriptableObject
    {
        static TMP_Settings one; static TMP_FontAsset font;
        public static TMP_Settings instance => one ? one : one = ScriptableObject.CreateInstance<TMP_Settings>();
        public static TMP_FontAsset defaultFontAsset { get => font ? font : font = TMP_FontAsset.Of(FontData.Shared.Faces[0]); set => font = value; }
        public static float defaultFontSize { get; set; } = 36f;
        public static float defaultTextAutoSizingMinRatio { get; set; } = 0.5f;
        public static float defaultTextAutoSizingMaxRatio { get; set; } = 2f;
        public static Vector2 defaultTextMeshProUITextContainerSize { get; set; } = new Vector2(200f, 50f);
        public static bool enableRaycastTarget { get; set; } = true;
        public static bool enableParseEscapeCharacters { get; set; } = true;
        public static bool warningsDisabled { get; set; }
        public static string version => "1.4.0";
    }
}
