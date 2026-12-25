using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PrairieStatic.Runner;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shaders with properties but no code, so that tests can make materials without a baked shader pack. Unity runs the same tests with the real ones. Outside any namespace, so it covers all of them.</summary>
[SetUpFixture]
public sealed class ShaderStandIns
{
    static readonly string[] Names = { "Lit", "LitCutout", "LitTwoSided", "Glass", "Emissive", "Skin", "Hair", "Foliage" }, Floats = { "_Metallic", "_Smoothness", "_NormalScale", "_Cutoff", "_WetResponse", "_OcclusionStrength", "_Reflectance", "_Wetness", "_Dust", "_Mud" };

    [OneTimeSetUp] public void Load()
    {
        if (Shader.Find("PrairieStatic/Lit") != null) return;
        var list = new List<ShaderData>();
        foreach (string name in Names)
        {
            var p = new List<PropertyData>();
            foreach (string t in new[] { "_BaseMap", "_NormalMap", "_MaskMap" }) p.Add(new PropertyData { Name = t, Type = ShaderPropertyType.Texture, DefaultTexture = "white", Dimension = TextureDimension.Tex2D });
            foreach (string c in new[] { "_BaseColor", "_Emission", "_Transmission" }) p.Add(new PropertyData { Name = c, Type = ShaderPropertyType.Color, X = 1f, Y = 1f, Z = 1f, W = 1f });
            foreach (string f in Floats) p.Add(new PropertyData { Name = f, Type = ShaderPropertyType.Float });
            list.Add(new ShaderData { Name = "PrairieStatic/" + name, Properties = p.ToArray() });
        }
        var s = new MemoryStream(); ShaderPack.Write(s, list); s.Position = 0; ShaderLibrary.Load(s);
    }
}
