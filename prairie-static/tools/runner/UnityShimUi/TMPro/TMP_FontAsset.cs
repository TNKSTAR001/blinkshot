using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PrairieStatic.Runner;
using PrairieStatic.Runner.Ui;
using UnityEngine;
using UnityEngine.TextCore;

namespace TMPro
{
    public abstract class TMP_Asset : ScriptableObject
    {
        protected FaceInfo m_FaceInfo; protected Material m_Material;
        public string version => "1.1.0";
        public int instanceID => GetInstanceID();
        public int hashCode { get; set; }
        public FaceInfo faceInfo { get => m_FaceInfo; set => m_FaceInfo = value; }
        public Material material { get => m_Material; set => m_Material = value; }
        public int materialHashCode { get; set; }
    }

    /// <summary>
    /// A typeface ready for distance-field text. The faces come baked with this assembly; loading "Fonts/BarlowCondensed-SemiBold" (or the same with " SDF") from Resources, or
    /// creating an asset from the Font of that name, gives the baked one.
    /// </summary>
    public class TMP_FontAsset : TMP_Asset
    {
        static readonly Dictionary<FaceData, TMP_FontAsset> Known = new Dictionary<FaceData, TMP_FontAsset>(); internal FaceData face;
        public float normalStyle, normalSpacingOffset, boldStyle = 0.75f, boldSpacing = 7f; public byte italicStyle = 35, tabSize = 10; public Texture2D atlas;
        List<TMP_FontAsset> fallbacks = new List<TMP_FontAsset>();

        internal static TMP_FontAsset Of(FaceData f)
        {
            if (f == null) return null; if (Known.TryGetValue(f, out var have) && have && have.m_Material) return have; var a = CreateInstance<TMP_FontAsset>(); a.name = f.File + " SDF"; a.face = f; float e = f.Texels;
            a.m_FaceInfo = new FaceInfo { familyName = f.Family, styleName = f.Style, pointSize = e, scale = 1f, lineHeight = f.LineHeight * e, ascentLine = f.Ascent * e, capLine = f.CapHeight * e, meanLine = f.XHeight * e, descentLine = f.Descent * e, superscriptOffset = f.SuperOffset * e, superscriptSize = f.SuperSize, subscriptOffset = f.SubOffset * e, subscriptSize = f.SubSize, underlineOffset = f.UnderlineOffset * e, underlineThickness = f.UnderlineThickness * e, strikethroughOffset = f.StrikeOffset * e, strikethroughThickness = f.StrikeThickness * e, tabWidth = f.TabWidth * e };
            a.m_Material = new Material(BuiltinShaders.Text) { name = f.File + " Atlas Material" }; return Known[f] = a;
        }
        internal static void RegisterImporters()
        {
            AssetLibrary.Register(typeof(TMP_FontAsset), new[] { ".ttf", ".otf", ".asset" }, (path, file) => Of(FontData.Shared.Find(Path.GetFileNameWithoutExtension(path))));
            AssetLibrary.Register(typeof(Font), new[] { ".ttf", ".otf" }, (path, file) => new Font(Path.GetFileNameWithoutExtension(path)));
        }

        public static TMP_FontAsset CreateFontAsset(Font font)
        {
            var f = font ? FontData.Shared.Find(font.name) : null; if (f == null) Debug.LogError("The runner has no baked text for font '" + (font ? font.name : "null") + "'. Add it to FontBaker/bake_sdf.py."); return Of(f);
        }
        public static TMP_FontAsset CreateFontAsset(string familyName, string styleName, int pointSize = 90) { foreach (var f in FontData.Shared.Faces) if (string.Equals(f.Family, familyName, StringComparison.OrdinalIgnoreCase) && string.Equals(f.Style, styleName, StringComparison.OrdinalIgnoreCase)) return Of(f); return null; }

        public Font sourceFontFile => new Font(face.File);
        /// <summary>The atlas belongs to the canvas renderer and is not readable as a texture.</summary>
        public Texture2D atlasTexture => atlas;
        public int atlasWidth => FontData.Shared.Width;
        public int atlasHeight => FontData.Shared.Height;
        public int atlasPadding => (int)FontData.Shared.Spread;
        /// <summary>Asked in order for characters this face lacks. The other baked faces are tried after them.</summary>
        public List<TMP_FontAsset> fallbackFontAssetTable { get => fallbacks; set => fallbacks = value ?? new List<TMP_FontAsset>(); }
        public void ReadFontAssetDefinition() { }
        public bool HasCharacter(int character) => face.Find(character) >= 0;
        public bool HasCharacter(char character, bool searchFallbacks = false, bool tryAddCharacter = false) { if (face.Find(character) >= 0) return true; if (searchFallbacks) foreach (var f in fallbacks) if (f && f.face.Find(character) >= 0) return true; return false; }
        public bool HasCharacters(string text) { foreach (var r in text.EnumerateRunes()) if (face.Find(r.Value) < 0) return false; return true; }
        public bool HasCharacters(string text, out List<char> missingCharacters) { missingCharacters = new List<char>(); foreach (char c in text) if (face.Find(c) < 0) missingCharacters.Add(c); return missingCharacters.Count == 0; }
        public static string GetCharacters(TMP_FontAsset fontAsset) { var s = new StringBuilder(); foreach (var g in fontAsset.face.Glyphs) s.Append(char.ConvertFromUtf32(g.Code)); return s.ToString(); }
        public bool TryAddCharacters(string characters, bool includeFontFeatures = false) => HasCharacters(characters);
    }
}
