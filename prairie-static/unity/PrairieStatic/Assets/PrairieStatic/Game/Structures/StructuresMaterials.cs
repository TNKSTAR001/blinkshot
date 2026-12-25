using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Makes the materials of buildings. Colour, normal and mask maps come from the material library under the names in Finish.All; the shader is the one that reads a building's
    /// state texture. A finish whose material does not exist gets a plain stand-in of about the right colour and is listed in Missing.
    /// </summary>
    public sealed class StructuresMaterials
    {
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), BaseColor = Shader.PropertyToID("_BaseColor"), NormalMap = Shader.PropertyToID("_NormalMap"), MaskMap = Shader.PropertyToID("_MaskMap"), GrimeMap = Shader.PropertyToID("_GrimeMap"), PoseMap = Shader.PropertyToID("_PoseMap"), Metallic = Shader.PropertyToID("_Metallic"),
            Smoothness = Shader.PropertyToID("_Smoothness"), NormalScale = Shader.PropertyToID("_NormalScale"), Occlusion = Shader.PropertyToID("_OcclusionStrength"), Porosity = Shader.PropertyToID("_Porosity"), Cutoff = Shader.PropertyToID("_Cutoff"), Sheet = Shader.PropertyToID("_Sheet"), Cull = Shader.PropertyToID("_Cull"), Transmission = Shader.PropertyToID("_Transmission"), Grime = Shader.PropertyToID("_Grime"), Emission = Shader.PropertyToID("_Emission");
        readonly MaterialLibrary _library; readonly Dictionary<string, Material> _patterns = new Dictionary<string, Material>(StringComparer.Ordinal); readonly List<string> _missing = new List<string>(); readonly Shader _lit, _glass; Texture2D _grime;
        public IReadOnlyList<string> Missing => _missing;

        public StructuresMaterials(MaterialLibrary library)
        {
            _library = library; _lit = Shader.Find("PrairieStatic/StructureLit"); _glass = Shader.Find("PrairieStatic/StructureGlass"); if (_lit == null) { Debug.LogError("Shader PrairieStatic/StructureLit is missing"); _lit = Shader.Find("PrairieStatic/Lit"); }
            _grime = Resources.Load<Texture2D>("Textures/bld_grime"); if (_grime == null) _missing.Add("Textures/bld_grime");
        }

        /// <summary>Own material of one building for one finish. The caller destroys it.</summary>
        public Material Create(string finish, Texture state, StructureArchetype a) { var m = new Material(Pattern(finish)) { name = finish }; m.SetTexture(PoseMap, state); return m; }

        Material Pattern(string finish)
        {
            if (_patterns.TryGetValue(finish, out Material m)) return m; Finish f = Finish.Of(finish); m = new Material(finish == Finish.Glass && _glass != null ? _glass : _lit) { name = finish }; string from = null; foreach (string n in f.Library) if (_library.Has(n)) { from = n; break; }
            if (from != null)
            {
                Material s = _library.Get(from); m.SetTexture(BaseMap, s.GetTexture(BaseMap)); m.SetTextureScale(BaseMap, s.GetTextureScale(BaseMap)); if (s.HasProperty(NormalMap)) m.SetTexture(NormalMap, s.GetTexture(NormalMap)); if (s.HasProperty(MaskMap)) m.SetTexture(MaskMap, s.GetTexture(MaskMap));
                m.SetColor(BaseColor, s.GetColor(BaseColor)); Copy(s, m, Metallic); Copy(s, m, Smoothness); Copy(s, m, NormalScale); Copy(s, m, Occlusion);
            }
            else
            {
                m.SetTexture(BaseMap, _library.White); m.SetTexture(NormalMap, _library.Flat); m.SetTexture(MaskMap, _library.White); m.SetColor(BaseColor, f.Plain); m.SetFloat(Metallic, f.Metallic); m.SetFloat(Smoothness, f.Smoothness); if (f.Library.Length > 0) _missing.Add(finish + " (" + f.Library[0] + ")");
            }
            m.SetTexture(GrimeMap, _grime != null ? _grime : _library.Clear); m.SetFloat(Porosity, f.Porosity); m.SetFloat(Grime, f.Grime); m.SetFloat(Sheet, f.Sheet ? 1f : 0f); m.SetFloat(Cull, f.Sheet ? 0f : 2f); m.SetFloat(Cutoff, f.Cutout ? 0.4f : 0f); if (finish == Finish.Cloth) m.SetColor(Transmission, new Color(0.35f, 0.33f, 0.28f, 0f)); if (finish == Finish.Glow) m.SetColor(Emission, Color.white);
            if (finish == Finish.Far) { m.SetFloat(Metallic, 0f); m.SetFloat(Smoothness, 1f); m.SetColor(BaseColor, Color.white); } _patterns[finish] = m; return m;
        }
        static void Copy(Material from, Material to, int property) { if (from.HasProperty(property)) to.SetFloat(property, from.GetFloat(property)); }

        /// <summary>Colour of a finish from so far away that its pattern has blurred, times the paint on it. Alpha is its smoothness.</summary>
        public Color FarColor(Look look, Color[] paints) { Finish f = Finish.Of(look.Finish); Color c = f.Plain.linear, p = look.Paint == Paint.None ? Color.white : paints[(int)look.Paint]; return new Color(c.r * p.r, c.g * p.g, c.b * p.b, f.Smoothness * p.a); }

        public void Destroy() { foreach (Material m in _patterns.Values) UnityEngine.Object.Destroy(m); _patterns.Clear(); }
    }
}
