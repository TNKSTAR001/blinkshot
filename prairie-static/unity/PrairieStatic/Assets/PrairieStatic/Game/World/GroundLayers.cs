using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// The ground and road materials as three texture arrays (colour, normal, mask), so that one shader can mix any two of them at a pixel. They are copied on the graphics card
    /// from the textures of the shared material sets, in whatever format those were imported.
    /// </summary>
    public sealed class GroundLayers
    {
        /// <summary>Order of the PS_LAYER_ numbers in LandCommon.hlsl.</summary>
        public static readonly string[] Names =
        {
            "ground_prairie_grass", "ground_wheat_soil", "ground_stubble", "ground_dirt_dry", "ground_clay_dry", "ground_clay_wet", "ground_river_mud", "ground_river_gravel",
            "road_gravel_shoulder", "road_gravel", "road_gravel_washboard", "road_asphalt_aged", "road_bridge_deck"
        };
        static readonly int AlbedoId = Shader.PropertyToID("_LayerAlbedo"), NormalId = Shader.PropertyToID("_LayerNormal"), MaskId = Shader.PropertyToID("_LayerMask");

        public Texture2DArray Albedo, Normal, Mask;
        /// <summary>Names of layers that had to be filled with another one.</summary>
        public readonly List<string> Missing = new List<string>();

        public IEnumerator<float> Load(MaterialLibrary library)
        {
            var albedo = new Texture2D[Names.Length]; var normal = new Texture2D[Names.Length]; var mask = new Texture2D[Names.Length];
            for (int i = 0; i < Names.Length; i++)
            {
                albedo[i] = library.Texture(Names[i] + "_a"); yield return (i + 0.33f) / Names.Length * 0.9f; normal[i] = library.Texture(Names[i] + "_n"); yield return (i + 0.66f) / Names.Length * 0.9f;
                mask[i] = library.Texture(Names[i] + "_m"); if (albedo[i] == null || normal[i] == null || mask[i] == null) Missing.Add(Names[i]); yield return (i + 1f) / Names.Length * 0.9f;
            }
            Albedo = Stack("ground colour", albedo, false, new Color32(118, 102, 82, 255)); yield return 0.94f; Normal = Stack("ground normal", normal, true, new Color32(128, 128, 255, 255)); yield return 0.97f; Mask = Stack("ground mask", mask, true, new Color32(0, 255, 128, 60)); yield return 1f;
        }

        static Texture2DArray Stack(string name, Texture2D[] src, bool linear, Color32 plain)
        {
            Texture2D model = null; for (int i = 0; i < src.Length && model == null; i++) model = src[i]; Texture2DArray a;
            if (model == null) { a = new Texture2DArray(4, 4, src.Length, TextureFormat.RGBA32, true, linear) { name = name }; var px = new Color32[16]; for (int i = 0; i < px.Length; i++) px[i] = plain; for (int i = 0; i < src.Length; i++) a.SetPixels32(px, i); a.Apply(true, true); return a; }
            // Without block compression (preview runner) the full size would cost 140 MB; there the finest level is left out.
            bool plainFormat = model.format == TextureFormat.RGBA32 || model.format == TextureFormat.RGB24 || model.format == TextureFormat.ARGB32; int skip = plainFormat && model.width > 512 && model.mipmapCount > 1 ? 1 : 0, mips = model.mipmapCount - skip;
            a = new Texture2DArray(model.width >> skip, model.height >> skip, src.Length, model.format, mips, linear) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 }; a.Apply(false, true);
            for (int i = 0; i < src.Length; i++)
            {
                Texture2D t = src[i]; if (t == null || t.width != model.width || t.height != model.height || t.format != model.format || t.mipmapCount != model.mipmapCount) { if (t != null) Debug.LogWarning(t.name + " differs in size or format from " + model.name + "; the ground uses the latter in its place"); t = model; }
                for (int m = 0; m < mips; m++) Graphics.CopyTexture(t, 0, m + skip, a, i, m);
            }
            return a;
        }

        public void Bind(Material m) { m.SetTexture(AlbedoId, Albedo); m.SetTexture(NormalId, Normal); m.SetTexture(MaskId, Mask); }
        public void Release() { foreach (Texture2DArray t in new[] { Albedo, Normal, Mask }) if (t != null) Object.Destroy(t); Albedo = Normal = Mask = null; }
    }
}
