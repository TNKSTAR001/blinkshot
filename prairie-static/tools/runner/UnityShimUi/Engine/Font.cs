using System;

namespace UnityEngine
{
    public enum TextAnchor { UpperLeft = 0, UpperCenter = 1, UpperRight = 2, MiddleLeft = 3, MiddleCenter = 4, MiddleRight = 5, LowerLeft = 6, LowerCenter = 7, LowerRight = 8 }
    public enum FontStyle { Normal = 0, Bold = 1, Italic = 2, BoldAndItalic = 3 }

    /// <summary>A named typeface. Here it only leads to the baked text font of the same name, see TMPro.TMP_FontAsset.CreateFontAsset.</summary>
    public sealed class Font : Object
    {
        public Font() { }
        public Font(string name) { this.name = name; }
        public string[] fontNames { get => new[] { name }; set { } }
        public bool dynamic => true;
        public int fontSize => 0;
        public int lineHeight => 0;
        public int ascent => 0;
        public static string[] GetOSInstalledFontNames() => Array.Empty<string>();
    }
}
