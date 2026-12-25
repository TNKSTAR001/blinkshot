using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// TextMesh Pro needs its own small set of files in the project, and one signed distance field atlas per typeface. Both are made here from what
    /// is already on disk: the ugui package and the TTF files in Resources/Fonts.
    /// </summary>
    static class TextAssets
    {
        const string FontFolder = "Assets/PrairieStatic/Resources/Fonts", BodyFont = "BarlowCondensed-Regular", SettingsFile = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const string Essentials = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";
        /// <summary>Size in pixels at which the outlines are sampled, and the room round each glyph for its glow and outline. One tenth is TextMesh Pro's own ratio.</summary>
        const int SampleSize = 80, Padding = 8, AtlasWidth = 2048, AtlasHeight = 1024;
        const uint FirstCharacter = 0x20, LastCharacter = 0x2FFF;

        /// <summary>Not taken over from the package: the sample emoji, whose licence is not ours to pass on, and shader graphs that compile for minutes and are never used.</summary>
        static bool Wanted(string path) => !path.Contains("/Sprites") && !path.Contains("/Sprite Assets") && !path.EndsWith(".shadergraph", StringComparison.Ordinal);

        static IEnumerable<string> Typefaces() => AssetDatabase.FindAssets("t:Font", new[] { FontFolder }).Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal);
        static string AtlasPath(string ttf) => FontFolder + "/" + Path.GetFileNameWithoutExtension(ttf) + " SDF.asset";

        public static List<string> Problems()
        {
            var problems = new List<string>(); if (!File.Exists(SettingsFile)) problems.Add("The TextMesh Pro files are missing (" + SettingsFile + ").");
            string[] faces = Typefaces().ToArray(); if (faces.Length == 0) problems.Add("There are no typefaces in " + FontFolder + ".");
            foreach (string ttf in faces) if (!File.Exists(AtlasPath(ttf))) problems.Add("The text atlas for " + Path.GetFileName(ttf) + " has not been built.");
            return problems;
        }

        public static void Apply()
        {
            if (!File.Exists(SettingsFile))
            {
                string package = FileUtil.GetPhysicalPath(Essentials); if (!File.Exists(package)) { Debug.LogError(Essentials + " is not in the ugui package."); return; }
                UnityPackageArchive.Unpack(package, Directory.GetCurrentDirectory(), Wanted); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            foreach (string ttf in Typefaces().ToArray()) if (!File.Exists(AtlasPath(ttf))) Build(ttf);
            TMP_Settings settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(SettingsFile); if (settings == null) return;
            TMP_Settings.defaultSpriteAsset = null; var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AtlasPath(BodyFont)); if (body != null) TMP_Settings.defaultFontAsset = body;
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
        }

        /// <summary>Every character the file has goes into the atlas now, so nothing is rasterised while the game runs.</summary>
        static void Build(string ttf)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttf); TMP_FontAsset face = TMP_FontAsset.CreateFontAsset(font, SampleSize, Padding, GlyphRenderMode.SDFAA, AtlasWidth, AtlasHeight, AtlasPopulationMode.Dynamic, true);
            if (face == null) { Debug.LogError("The typeface " + ttf + " cannot be read. Its importer needs Include Font Data."); return; }
            if (!face.TryAddCharacters(Characters(font), out uint[] missing)) Debug.LogWarning(ttf + ": " + missing.Length + " characters did not fit into the atlas.");
            string path = AtlasPath(ttf), name = Path.GetFileNameWithoutExtension(path); face.name = name; AssetDatabase.CreateAsset(face, path);
            for (int i = 0; i < face.atlasTextures.Length; i++) { Texture2D atlas = face.atlasTextures[i]; if (atlas == null) continue; atlas.name = name + " Atlas " + i; AssetDatabase.AddObjectToAsset(atlas, face); }
            face.material.name = name + " Material"; AssetDatabase.AddObjectToAsset(face.material, face);
            face.atlasPopulationMode = AtlasPopulationMode.Static; EditorUtility.SetDirty(face); AssetDatabase.SaveAssets(); AssetDatabase.ImportAsset(path);
        }

        static uint[] Characters(Font font)
        {
            FontEngine.InitializeFontEngine(); if (FontEngine.LoadFontFace(font, SampleSize) != FontEngineError.Success) return Array.Empty<uint>();
            var found = new List<uint>(); for (uint c = FirstCharacter; c <= LastCharacter; c++) if (FontEngine.TryGetGlyphIndex(c, out uint glyph) && glyph != 0) found.Add(c);
            return found.ToArray();
        }
    }
}
