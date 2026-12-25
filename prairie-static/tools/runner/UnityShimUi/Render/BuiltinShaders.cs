using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>
    /// Shaders that Unity ships and that code asks for by name. Here they are only property lists: the canvas renderer draws both itself and reads the values it knows.
    /// </summary>
    internal static class BuiltinShaders
    {
        static Shader ui, text;
        public static Shader UiDefault => ui ??= Make("UI/Default", new[] { Tex("_MainTex", "white"), Col("_Color", 1f, 1f, 1f, 1f, false) });
        public static Shader Text => text ??= Make("TextMeshPro/Mobile/Distance Field", TextProperties());
        static readonly string[] TextNames = { "TextMeshPro/Distance Field", "TextMeshPro/Mobile/Distance Field - Masking", "TextMeshPro/Mobile/Distance Field Overlay", "TextMeshPro/Distance Field Overlay" };

        public static void Register()
        {
            if (ShaderLibrary.Find("UI/Default") == null) { ui = null; var ignored = UiDefault; } if (ShaderLibrary.Find("TextMeshPro/Mobile/Distance Field") != null) return;
            text = null; var alsoIgnored = Text; foreach (string n in TextNames) Make(n, TextProperties());
        }
        public static bool IsText(Material m) => m != null && m.shader.name.StartsWith("TextMeshPro/", System.StringComparison.Ordinal);

        static Shader Make(string name, PropertyData[] properties)
        {
            var known = ShaderLibrary.Find(name); if (known != null) return known; ShaderLibrary.Add(new ShaderData { Name = name, SourceFile = "built in", Queue = 3000, Properties = properties }); return ShaderLibrary.Find(name);
        }
        static PropertyData Tex(string name, string fallback) => new PropertyData { Name = name, Type = ShaderPropertyType.Texture, DefaultTexture = fallback };
        static PropertyData Col(string name, float r, float g, float b, float a, bool hdr) => new PropertyData { Name = name, Type = ShaderPropertyType.Color, X = r, Y = g, Z = b, W = a, Flags = hdr ? ShaderPropertyFlags.HDR : ShaderPropertyFlags.None };
        static PropertyData Num(string name, float v, float min, float max) => new PropertyData { Name = name, Type = ShaderPropertyType.Range, X = v, Min = min, Max = max };
        static PropertyData[] TextProperties() => new[]
        {
            Tex("_MainTex", "white"), Col("_FaceColor", 1f, 1f, 1f, 1f, true), Num("_FaceDilate", 0f, -1f, 1f), Col("_OutlineColor", 0f, 0f, 0f, 1f, true), Num("_OutlineWidth", 0f, 0f, 1f), Num("_OutlineSoftness", 0f, 0f, 1f),
            Col("_UnderlayColor", 0f, 0f, 0f, 0.5f, true), Num("_UnderlayOffsetX", 0f, -1f, 1f), Num("_UnderlayOffsetY", 0f, -1f, 1f), Num("_UnderlayDilate", 0f, -1f, 1f), Num("_UnderlaySoftness", 0f, 0f, 1f), Num("_WeightNormal", 0f, -1f, 1f), Num("_WeightBold", 0.5f, -1f, 1f), Num("_Sharpness", 0f, -1f, 1f)
        };
    }
}
