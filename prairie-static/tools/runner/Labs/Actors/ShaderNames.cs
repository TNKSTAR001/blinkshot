using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner.ActorsLab
{
    /// <summary>Shaders with properties but no code: enough to make materials when only shapes and motion are looked at.</summary>
    public static class ShaderNames
    {
        public static void Load()
        {
            if (Shader.Find("PrairieStatic/Lit") != null) return; var list = new List<ShaderData>();
            foreach (string name in new[] { "Lit", "LitCutout", "LitTwoSided", "Glass", "Emissive", "Skin", "Hair", "Foliage" })
            {
                var p = new List<PropertyData>(); foreach (string t in new[] { "_BaseMap", "_NormalMap", "_MaskMap" }) p.Add(new PropertyData { Name = t, Type = ShaderPropertyType.Texture, DefaultTexture = "white", Dimension = TextureDimension.Tex2D });
                foreach (string c in new[] { "_BaseColor", "_Emission", "_Transmission", "_DustColor", "_MudColor" }) p.Add(new PropertyData { Name = c, Type = ShaderPropertyType.Color, X = 1f, Y = 1f, Z = 1f, W = 1f });
                foreach (string f in new[] { "_Metallic", "_Smoothness", "_NormalScale", "_Cutoff", "_WetResponse", "_OcclusionStrength", "_Reflectance", "_Wetness", "_Dust", "_Mud", "_Porosity", "_Curvature", "_Fade" }) p.Add(new PropertyData { Name = f, Type = ShaderPropertyType.Float });
                list.Add(new ShaderData { Name = "PrairieStatic/" + name, Properties = p.ToArray() });
            }
            var s = new MemoryStream(); ShaderPack.Write(s, list); s.Position = 0; ShaderLibrary.Load(s);
        }
    }
}
