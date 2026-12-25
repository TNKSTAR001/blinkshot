using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>
    /// Materials by name from Resources/Data/Materials/*.json (format in docs/design/ASSETS.md). Textures load on first use and are shared.
    /// Surface value = scalar x mask channel, so an entry with a mask map normally leaves metallic and smoothness at 1.
    /// </summary>
    public sealed class MaterialLibrary
    {
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), BaseColor = Shader.PropertyToID("_BaseColor"), NormalMap = Shader.PropertyToID("_NormalMap"), MaskMap = Shader.PropertyToID("_MaskMap"),
            Metallic = Shader.PropertyToID("_Metallic"), Smoothness = Shader.PropertyToID("_Smoothness"), NormalScale = Shader.PropertyToID("_NormalScale"), Cutoff = Shader.PropertyToID("_Cutoff"), Emission = Shader.PropertyToID("_Emission"),
            WetResponse = Shader.PropertyToID("_WetResponse"), Occlusion = Shader.PropertyToID("_OcclusionStrength");

        readonly SortedDictionary<string, SaveNode> _entries = new SortedDictionary<string, SaveNode>(StringComparer.Ordinal);
        readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>(StringComparer.Ordinal);
        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly HashSet<string> _missing = new HashSet<string>(StringComparer.Ordinal);
        Texture2D _white, _flat, _clear;

        public IEnumerable<string> Names => _entries.Keys;
        public bool Has(string name) => name != null && _entries.ContainsKey(name);
        /// <summary>Names that were asked for and do not exist, for the asset report. Never silently empty when something is wrong.</summary>
        public IEnumerable<string> Missing => _missing;

        public void LoadAll()
        {
            foreach (TextAsset pack in Resources.LoadAll<TextAsset>("Data/Materials"))
            {
                try { AddPack(pack.name, pack.text); }
                catch (FormatException e) { Debug.LogError("Material pack " + pack.name + " is not valid JSON: " + e.Message); }
            }
        }

        public void AddPack(string packName, string json)
        {
            SaveNode list = SaveNode.Parse(json)["materials"];
            foreach (string name in list.Keys)
            {
                if (_entries.ContainsKey(name)) Debug.LogWarning("Material " + name + " is defined twice; the one in " + packName + " is ignored.");
                else _entries.Add(name, list[name]);
            }
        }

        /// <summary>Shared material. Do not change its properties; use a MaterialPropertyBlock or Clone.</summary>
        public Material Get(string name)
        {
            name = name ?? string.Empty; if (_materials.TryGetValue(name, out Material m) && m != null) return m;
            if (!_entries.TryGetValue(name, out SaveNode e)) { if (_missing.Add(name)) Debug.LogWarning("No material named '" + name + "'"); e = SaveNode.NewObject(); }
            m = Create(name, e); _materials[name] = m; return m;
        }
        public Material Clone(string name) { Material source = Get(name); return new Material(source) { name = source.name + " (own)" }; }

        /// <summary>Repeats per UV unit. Shared materials are laid on UVs in metres, so there it is one over the size of a tile.</summary>
        public Vector2 Tiling(string name) { SaveNode t = _entries.TryGetValue(name ?? string.Empty, out SaveNode e) ? e["tiling"] : null; return t != null && t.Count == 2 ? new Vector2(t[0].AsFloat, t[1].AsFloat) : Vector2.one; }

        Material Create(string name, SaveNode e)
        {
            string kind = e.GetString("shader", "Lit"); if (kind == "Lit" && e.GetFloat("cutoff") > 0f) kind = "LitCutout"; else if (kind == "Lit" && e.GetBool("doubleSided")) kind = "LitTwoSided";
            Shader shader = Shader.Find("PrairieStatic/" + kind);
            if (shader == null) { Debug.LogError("Shader PrairieStatic/" + kind + " is missing (material " + name + ")"); shader = Shader.Find("PrairieStatic/Lit"); }
            var m = new Material(shader) { name = name.Length > 0 ? name : "unnamed" };
            SaveNode c = e["color"]; Color color = c.Count >= 3 ? new Color(c[0].AsFloat, c[1].AsFloat, c[2].AsFloat, c.Count > 3 ? c[3].AsFloat : 1f) : Color.white;
            bool glass = kind == "Glass";                                                                                 // there the albedo is what lies on the pane, so none means clean
            m.SetColor(BaseColor, color); m.SetTexture(BaseMap, Texture(e.GetString("albedo")) ?? (glass ? Clear : White));
            m.SetTexture(NormalMap, Texture(e.GetString("normal")) ?? Flat); m.SetTexture(MaskMap, Texture(e.GetString("mask")) ?? White);
            Vector2 tiling = Tiling(name); m.SetTextureScale(BaseMap, tiling);
            bool masked = e.GetString("mask") != null;
            m.SetFloat(Metallic, e.GetFloat("metallic", masked ? 1f : 0f)); m.SetFloat(Smoothness, e.GetFloat("smoothness", masked ? 1f : glass ? 0.97f : 0.35f)); m.SetFloat(NormalScale, e.GetFloat("normalScale", 1f)); m.SetFloat(Occlusion, e.GetFloat("occlusion", 1f));
            m.SetFloat(Cutoff, e.GetFloat("cutoff", 0.4f)); m.SetFloat(WetResponse, e.GetFloat("wetness", 1f));
            SaveNode glow = e["emission"]; m.SetColor(Emission, glow.Count >= 3 ? new Color(glow[0].AsFloat, glow[1].AsFloat, glow[2].AsFloat, 1f) : Color.black);
            // Shader-specific numbers and textures that have no common meaning: { "floats": {"_Curvature": 0.3}, "colors": {"_Underside": [1.3, 1.3, 1.2]}, "textures": {"_FlakeMap": "veh_flake_n"} }
            SaveNode f = e["floats"]; foreach (string key in f.Keys) m.SetFloat(Shader.PropertyToID(key), f.GetFloat(key));
            SaveNode k = e["colors"]; foreach (string key in k.Keys) { SaveNode v = k[key]; if (v.Count >= 3) m.SetColor(Shader.PropertyToID(key), new Color(v[0].AsFloat, v[1].AsFloat, v[2].AsFloat, v.Count > 3 ? v[3].AsFloat : 1f)); }
            SaveNode tx = e["textures"]; foreach (string key in tx.Keys) { Texture2D t = Texture(tx.GetString(key)); if (t != null) m.SetTexture(Shader.PropertyToID(key), t); }
            return m;
        }

        /// <summary>Texture under Resources/Textures by file name without extension. Null when missing (reported once).</summary>
        public Texture2D Texture(string name)
        {
            if (string.IsNullOrEmpty(name)) return null; if (_textures.TryGetValue(name, out Texture2D t)) return t;
            t = Resources.Load<Texture2D>("Textures/" + name); if (t == null) { _missing.Add("Textures/" + name); Debug.LogWarning("No texture Textures/" + name); }
            _textures[name] = t; return t;
        }
        public Texture2D White => _white != null ? _white : _white = Solid("white", new Color32(255, 255, 255, 255));
        public Texture2D Clear => _clear != null ? _clear : _clear = Solid("clear", new Color32(0, 0, 0, 0));
        public Texture2D Flat => _flat != null ? _flat : _flat = Solid("flat normal", new Color32(128, 128, 255, 255));
        static Texture2D Solid(string name, Color32 c)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = name }; var p = new Color32[16]; for (int i = 0; i < 16; i++) p[i] = c; t.SetPixels32(p); t.Apply(false, false); return t;
        }
    }
}
