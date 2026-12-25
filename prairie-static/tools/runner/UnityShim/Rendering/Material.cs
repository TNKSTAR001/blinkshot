using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PrairieStatic.Runner;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public class Material : Object
    {
        static readonly int MainTex = Shader.PropertyToID("_MainTex"), MainColor = Shader.PropertyToID("_Color");
        Shader sh; int queue = -1; readonly Dictionary<int, int> stIds = new Dictionary<int, int>(); HashSet<string> disabledPasses; Dictionary<string, string> tagOverrides;
        internal readonly PropertySheet sheet = new PropertySheet();
        internal readonly KeywordSet keywords = new KeywordSet();
        /// <summary>Compiled state per pass, owned by the backend.</summary>
        internal object gpu;

        public Material(Shader shader) { if (IsNull(shader)) throw new ArgumentNullException(nameof(shader)); sh = shader; sheet.CopyFrom(shader.defaults); name = shader.name; }
        public Material(Material source) { if (IsNull(source)) throw new ArgumentNullException(nameof(source)); sh = source.sh; name = source.name; CopyAll(source); }
        void CopyAll(Material m)
        {
            sheet.CopyFrom(m.sheet); keywords.Set(m.keywords.ToArray()); queue = m.queue; enableInstancing = m.enableInstancing; doubleSidedGI = m.doubleSidedGI; globalIlluminationFlags = m.globalIlluminationFlags;
            disabledPasses = m.disabledPasses == null ? null : new HashSet<string>(m.disabledPasses); tagOverrides = m.tagOverrides == null ? null : new Dictionary<string, string>(m.tagOverrides);
        }

        public Shader shader
        {
            get => sh;
            set { if (IsNull(value)) throw new ArgumentNullException(nameof(value)); if (ReferenceEquals(sh, value)) return; var old = new PropertySheet(); old.CopyFrom(sheet); sh = value; sheet.CopyFrom(value.defaults); sheet.Merge(old); GraphicsBackend.Current?.Release(this); gpu = null; }
        }
        public int renderQueue { get => queue >= 0 ? queue : sh.renderQueue; set => queue = value; }
        public int rawRenderQueue => queue;
        public bool enableInstancing { get; set; }
        public bool doubleSidedGI { get; set; }
        public MaterialGlobalIlluminationFlags globalIlluminationFlags { get; set; } = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        public int passCount => sh.passCount;
        public string GetPassName(int pass) => sh.data.Passes[pass].Name;
        public int FindPass(string passName) { for (int i = 0; i < sh.data.Passes.Length; i++) if (string.Equals(sh.data.Passes[i].Name, passName, StringComparison.OrdinalIgnoreCase)) return i; return -1; }
        /// <summary>The name is the pass's LightMode tag value, as in Unity.</summary>
        public void SetShaderPassEnabled(string passName, bool enabled) { if (enabled) disabledPasses?.Remove(passName); else (disabledPasses ??= new HashSet<string>()).Add(passName); }
        public bool GetShaderPassEnabled(string passName) => disabledPasses == null || !disabledPasses.Contains(passName);
        public void SetOverrideTag(string tag, string val) => (tagOverrides ??= new Dictionary<string, string>())[tag] = val;
        public string GetTag(string tag, bool searchFallbacks) => GetTag(tag, searchFallbacks, "");
        public string GetTag(string tag, bool searchFallbacks, string defaultValue) { if (tagOverrides != null && tagOverrides.TryGetValue(tag, out string v)) return v; v = sh.data.Tag(tag); return v.Length > 0 ? v : defaultValue; }
        /// <summary>Immediate drawing is not part of the supported API; use a CommandBuffer.</summary>
        public bool SetPass(int pass) => pass >= 0 && pass < passCount;

        int MainTextureId { get { foreach (var p in sh.data.Properties) if ((p.Flags & ShaderPropertyFlags.MainTexture) != 0) return Shader.PropertyToID(p.Name); return MainTex; } }
        int MainColorId { get { foreach (var p in sh.data.Properties) if ((p.Flags & ShaderPropertyFlags.MainColor) != 0) return Shader.PropertyToID(p.Name); return MainColor; } }
        public Texture mainTexture { get => GetTexture(MainTextureId); set => SetTexture(MainTextureId, value); }
        public Vector2 mainTextureOffset { get => GetTextureOffset(MainTextureId); set => SetTextureOffset(MainTextureId, value); }
        public Vector2 mainTextureScale { get => GetTextureScale(MainTextureId); set => SetTextureScale(MainTextureId, value); }
        public Color color { get => GetColor(MainColorId); set => SetColor(MainColorId, value); }

        public void EnableKeyword(string keyword) => keywords.Enable(keyword);
        public void DisableKeyword(string keyword) => keywords.Disable(keyword);
        public bool IsKeywordEnabled(string keyword) => keywords.Contains(keyword);
        public void EnableKeyword(in LocalKeyword keyword) => keywords.Enable(keyword.name);
        public void DisableKeyword(in LocalKeyword keyword) => keywords.Disable(keyword.name);
        public void SetKeyword(in LocalKeyword keyword, bool value) { if (value) keywords.Enable(keyword.name); else keywords.Disable(keyword.name); }
        public bool IsKeywordEnabled(in LocalKeyword keyword) => keywords.Contains(keyword.name);
        public string[] shaderKeywords { get => keywords.ToArray(); set => keywords.Set(value); }

        public void SetFloat(string name, float value) => SetFloat(Shader.PropertyToID(name), value);
        public void SetFloat(int nameID, float value) => sheet.SetFloat(nameID, value);
        /// <summary>Legacy: stores a float, as Unity does. Use SetInteger for an Integer property.</summary>
        public void SetInt(string name, int value) => SetFloat(Shader.PropertyToID(name), value);
        public void SetInt(int nameID, int value) => sheet.SetFloat(nameID, value);
        public void SetInteger(string name, int value) => SetInteger(Shader.PropertyToID(name), value);
        public void SetInteger(int nameID, int value) => sheet.SetInteger(nameID, value);
        public void SetVector(string name, Vector4 value) => SetVector(Shader.PropertyToID(name), value);
        public void SetVector(int nameID, Vector4 value) => sheet.SetVector(nameID, value);
        /// <summary>Converted from sRGB to linear for the shader, unless the property is declared [HDR].</summary>
        public void SetColor(string name, Color value) => SetColor(Shader.PropertyToID(name), value);
        public void SetColor(int nameID, Color value) => sheet.SetColor(nameID, value, Shader.ToShader(value, sh.FlagsOf(nameID)));
        public void SetMatrix(string name, Matrix4x4 value) => SetMatrix(Shader.PropertyToID(name), value);
        public void SetMatrix(int nameID, Matrix4x4 value) => sheet.SetMatrix(nameID, value);
        public void SetTexture(string name, Texture value) => SetTexture(Shader.PropertyToID(name), value);
        public void SetTexture(int nameID, Texture value) => sheet.SetTexture(nameID, value);
        public void SetTexture(string name, RenderTexture value, RenderTextureSubElement element) => SetTexture(Shader.PropertyToID(name), value, element);
        public void SetTexture(int nameID, RenderTexture value, RenderTextureSubElement element) => sheet.SetTexture(nameID, value, element == RenderTextureSubElement.Depth);
        public void SetFloatArray(string name, float[] values) => SetFloatArray(Shader.PropertyToID(name), values);
        public void SetFloatArray(int nameID, float[] values) => sheet.SetFloatArray(nameID, values);
        public void SetFloatArray(string name, List<float> values) => SetFloatArray(Shader.PropertyToID(name), values);
        public void SetFloatArray(int nameID, List<float> values) => sheet.SetFloatArray(nameID, CollectionsMarshal.AsSpan(values));
        public void SetVectorArray(string name, Vector4[] values) => SetVectorArray(Shader.PropertyToID(name), values);
        public void SetVectorArray(int nameID, Vector4[] values) => sheet.SetVectorArray(nameID, values);
        public void SetVectorArray(string name, List<Vector4> values) => SetVectorArray(Shader.PropertyToID(name), values);
        public void SetVectorArray(int nameID, List<Vector4> values) => sheet.SetVectorArray(nameID, CollectionsMarshal.AsSpan(values));
        public void SetMatrixArray(string name, Matrix4x4[] values) => SetMatrixArray(Shader.PropertyToID(name), values);
        public void SetMatrixArray(int nameID, Matrix4x4[] values) => sheet.SetMatrixArray(nameID, values);
        public void SetMatrixArray(string name, List<Matrix4x4> values) => SetMatrixArray(Shader.PropertyToID(name), values);
        public void SetMatrixArray(int nameID, List<Matrix4x4> values) => sheet.SetMatrixArray(nameID, CollectionsMarshal.AsSpan(values));

        public float GetFloat(string name) => GetFloat(Shader.PropertyToID(name));
        public float GetFloat(int nameID) => sheet.GetFloat(nameID);
        public int GetInt(string name) => (int)GetFloat(name);
        public int GetInt(int nameID) => (int)GetFloat(nameID);
        public int GetInteger(string name) => GetInteger(Shader.PropertyToID(name));
        public int GetInteger(int nameID) => sheet.GetInteger(nameID);
        public Vector4 GetVector(string name) => GetVector(Shader.PropertyToID(name));
        public Vector4 GetVector(int nameID) => sheet.GetVector(nameID);
        public Color GetColor(string name) => GetColor(Shader.PropertyToID(name));
        public Color GetColor(int nameID) => sheet.GetColor(nameID);
        public Matrix4x4 GetMatrix(string name) => GetMatrix(Shader.PropertyToID(name));
        public Matrix4x4 GetMatrix(int nameID) => sheet.GetMatrix(nameID);
        public Texture GetTexture(string name) => GetTexture(Shader.PropertyToID(name));
        public Texture GetTexture(int nameID) => sheet.GetTexture(nameID);
        public float[] GetFloatArray(string name) => GetFloatArray(Shader.PropertyToID(name));
        public float[] GetFloatArray(int nameID) => sheet.GetArray<float>(nameID, PropertyKind.FloatArray);
        public Vector4[] GetVectorArray(string name) => GetVectorArray(Shader.PropertyToID(name));
        public Vector4[] GetVectorArray(int nameID) => sheet.GetArray<Vector4>(nameID, PropertyKind.VectorArray);

        /// <summary>Tiling and offset live in the vector "name_ST", which shaders read through TRANSFORM_TEX.</summary>
        int StId(int texture) { if (!stIds.TryGetValue(texture, out int id)) stIds[texture] = id = Shader.PropertyToID(PropertyIds.Name(texture) + "_ST"); return id; }
        Vector4 St(int id) => sheet.Has(StId(id)) ? sheet.GetVector(StId(id)) : new Vector4(1f, 1f, 0f, 0f);
        public void SetTextureScale(string name, Vector2 value) => SetTextureScale(Shader.PropertyToID(name), value);
        public void SetTextureScale(int nameID, Vector2 value) { var v = St(nameID); sheet.SetVector(StId(nameID), new Vector4(value.x, value.y, v.z, v.w)); }
        public void SetTextureOffset(string name, Vector2 value) => SetTextureOffset(Shader.PropertyToID(name), value);
        public void SetTextureOffset(int nameID, Vector2 value) { var v = St(nameID); sheet.SetVector(StId(nameID), new Vector4(v.x, v.y, value.x, value.y)); }
        public Vector2 GetTextureScale(string name) => GetTextureScale(Shader.PropertyToID(name));
        public Vector2 GetTextureScale(int nameID) { var v = St(nameID); return new Vector2(v.x, v.y); }
        public Vector2 GetTextureOffset(string name) => GetTextureOffset(Shader.PropertyToID(name));
        public Vector2 GetTextureOffset(int nameID) { var v = St(nameID); return new Vector2(v.z, v.w); }

        /// <summary>True for properties the shader declares, whatever has been set.</summary>
        public bool HasProperty(string name) => HasProperty(Shader.PropertyToID(name));
        public bool HasProperty(int nameID) => sh.Declares(nameID);
        bool HasType(int id, ShaderPropertyType a, ShaderPropertyType b) { int i = sh.IndexOf(id); if (i < 0) return false; var t = sh.data.Properties[i].Type; return t == a || t == b; }
        public bool HasFloat(string name) => HasFloat(Shader.PropertyToID(name));
        public bool HasFloat(int nameID) => HasType(nameID, ShaderPropertyType.Float, ShaderPropertyType.Range);
        public bool HasInt(string name) => HasFloat(name);
        public bool HasInt(int nameID) => HasFloat(nameID);
        public bool HasInteger(string name) => HasInteger(Shader.PropertyToID(name));
        public bool HasInteger(int nameID) => HasType(nameID, ShaderPropertyType.Int, ShaderPropertyType.Int);
        public bool HasTexture(string name) => HasTexture(Shader.PropertyToID(name));
        public bool HasTexture(int nameID) => HasType(nameID, ShaderPropertyType.Texture, ShaderPropertyType.Texture);
        public bool HasVector(string name) => HasVector(Shader.PropertyToID(name));
        public bool HasVector(int nameID) => HasType(nameID, ShaderPropertyType.Vector, ShaderPropertyType.Color);
        public bool HasColor(string name) => HasColor(Shader.PropertyToID(name));
        public bool HasColor(int nameID) => HasType(nameID, ShaderPropertyType.Color, ShaderPropertyType.Vector);

        public string[] GetTexturePropertyNames() { var l = new List<string>(); foreach (var p in sh.data.Properties) if (p.Type == ShaderPropertyType.Texture) l.Add(p.Name); return l.ToArray(); }
        public int[] GetTexturePropertyNameIDs() => Array.ConvertAll(GetTexturePropertyNames(), Shader.PropertyToID);
        public void CopyPropertiesFromMaterial(Material mat) => CopyAll(mat);
        public void CopyMatchingPropertiesFromMaterial(Material mat)
        {
            foreach (var p in sh.data.Properties) { int id = Shader.PropertyToID(p.Name); if (!mat.sh.Declares(id)) continue; if (p.Type == ShaderPropertyType.Texture) { SetTexture(id, mat.GetTexture(id)); SetTextureScale(id, mat.GetTextureScale(id)); SetTextureOffset(id, mat.GetTextureOffset(id)); } else if (p.Type == ShaderPropertyType.Color) SetColor(id, mat.GetColor(id)); else if (p.Type == ShaderPropertyType.Vector) SetVector(id, mat.GetVector(id)); else if (p.Type == ShaderPropertyType.Int) SetInteger(id, mat.GetInteger(id)); else SetFloat(id, mat.GetFloat(id)); }
        }
        /// <summary>Blends numbers and colours; textures and keywords stay as they are.</summary>
        public void Lerp(Material start, Material end, float t)
        {
            foreach (var p in sh.data.Properties)
            {
                int id = Shader.PropertyToID(p.Name); if (!start.sh.Declares(id) || !end.sh.Declares(id)) continue;
                if (p.Type == ShaderPropertyType.Color) SetColor(id, Color.Lerp(start.GetColor(id), end.GetColor(id), t)); else if (p.Type == ShaderPropertyType.Vector) SetVector(id, Vector4.Lerp(start.GetVector(id), end.GetVector(id), t));
                else if (p.Type == ShaderPropertyType.Float || p.Type == ShaderPropertyType.Range) SetFloat(id, Mathf.Lerp(start.GetFloat(id), end.GetFloat(id), t));
            }
        }
        internal override Object CloneAsset() => new Material(this);
        internal override void ReleaseResources() { GraphicsBackend.Current?.Release(this); gpu = null; }
    }

    /// <summary>Per-object overrides. Contents are copied when handed to a renderer or a draw call, so one block can be reused.</summary>
    public sealed class MaterialPropertyBlock
    {
        internal readonly PropertySheet sheet = new PropertySheet();
        public bool isEmpty => sheet.IsEmpty;
        public void Clear() => sheet.Clear();
        public void SetFloat(string name, float value) => sheet.SetFloat(Shader.PropertyToID(name), value);
        public void SetFloat(int nameID, float value) => sheet.SetFloat(nameID, value);
        public void SetInt(string name, int value) => sheet.SetFloat(Shader.PropertyToID(name), value);
        public void SetInt(int nameID, int value) => sheet.SetFloat(nameID, value);
        public void SetInteger(string name, int value) => sheet.SetInteger(Shader.PropertyToID(name), value);
        public void SetInteger(int nameID, int value) => sheet.SetInteger(nameID, value);
        public void SetVector(string name, Vector4 value) => sheet.SetVector(Shader.PropertyToID(name), value);
        public void SetVector(int nameID, Vector4 value) => sheet.SetVector(nameID, value);
        public void SetColor(string name, Color value) => sheet.SetColor(Shader.PropertyToID(name), value, value.linear);
        public void SetColor(int nameID, Color value) => sheet.SetColor(nameID, value, value.linear);
        public void SetMatrix(string name, Matrix4x4 value) => sheet.SetMatrix(Shader.PropertyToID(name), value);
        public void SetMatrix(int nameID, Matrix4x4 value) => sheet.SetMatrix(nameID, value);
        static Texture Checked(Texture t) { if (Object.IsNull(t)) throw new ArgumentNullException("value"); return t; }
        public void SetTexture(string name, Texture value) => sheet.SetTexture(Shader.PropertyToID(name), Checked(value));
        public void SetTexture(int nameID, Texture value) => sheet.SetTexture(nameID, Checked(value));
        public void SetTexture(string name, RenderTexture value, RenderTextureSubElement element) => SetTexture(Shader.PropertyToID(name), value, element);
        public void SetTexture(int nameID, RenderTexture value, RenderTextureSubElement element) => sheet.SetTexture(nameID, Checked(value), element == RenderTextureSubElement.Depth);
        public void SetFloatArray(string name, float[] values) => sheet.SetFloatArray(Shader.PropertyToID(name), values);
        public void SetFloatArray(int nameID, float[] values) => sheet.SetFloatArray(nameID, values);
        public void SetFloatArray(string name, List<float> values) => sheet.SetFloatArray(Shader.PropertyToID(name), CollectionsMarshal.AsSpan(values));
        public void SetFloatArray(int nameID, List<float> values) => sheet.SetFloatArray(nameID, CollectionsMarshal.AsSpan(values));
        public void SetVectorArray(string name, Vector4[] values) => sheet.SetVectorArray(Shader.PropertyToID(name), values);
        public void SetVectorArray(int nameID, Vector4[] values) => sheet.SetVectorArray(nameID, values);
        public void SetVectorArray(string name, List<Vector4> values) => sheet.SetVectorArray(Shader.PropertyToID(name), CollectionsMarshal.AsSpan(values));
        public void SetVectorArray(int nameID, List<Vector4> values) => sheet.SetVectorArray(nameID, CollectionsMarshal.AsSpan(values));
        public void SetMatrixArray(string name, Matrix4x4[] values) => sheet.SetMatrixArray(Shader.PropertyToID(name), values);
        public void SetMatrixArray(int nameID, Matrix4x4[] values) => sheet.SetMatrixArray(nameID, values);
        public void SetMatrixArray(string name, List<Matrix4x4> values) => sheet.SetMatrixArray(Shader.PropertyToID(name), CollectionsMarshal.AsSpan(values));
        public void SetMatrixArray(int nameID, List<Matrix4x4> values) => sheet.SetMatrixArray(nameID, CollectionsMarshal.AsSpan(values));
        public float GetFloat(string name) => sheet.GetFloat(Shader.PropertyToID(name));
        public float GetFloat(int nameID) => sheet.GetFloat(nameID);
        public int GetInt(string name) => (int)sheet.GetFloat(Shader.PropertyToID(name));
        public int GetInt(int nameID) => (int)sheet.GetFloat(nameID);
        public int GetInteger(string name) => sheet.GetInteger(Shader.PropertyToID(name));
        public int GetInteger(int nameID) => sheet.GetInteger(nameID);
        public Vector4 GetVector(string name) => sheet.GetVector(Shader.PropertyToID(name));
        public Vector4 GetVector(int nameID) => sheet.GetVector(nameID);
        public Color GetColor(string name) => sheet.GetColor(Shader.PropertyToID(name));
        public Color GetColor(int nameID) => sheet.GetColor(nameID);
        public Matrix4x4 GetMatrix(string name) => sheet.GetMatrix(Shader.PropertyToID(name));
        public Matrix4x4 GetMatrix(int nameID) => sheet.GetMatrix(nameID);
        public Texture GetTexture(string name) => sheet.GetTexture(Shader.PropertyToID(name));
        public Texture GetTexture(int nameID) => sheet.GetTexture(nameID);
        public bool HasProperty(string name) => sheet.Has(Shader.PropertyToID(name));
        public bool HasProperty(int nameID) => sheet.Has(nameID);
        public bool HasFloat(string name) => sheet.Has(Shader.PropertyToID(name), PropertyKind.Float);
        public bool HasFloat(int nameID) => sheet.Has(nameID, PropertyKind.Float);
        public bool HasVector(string name) => sheet.Has(Shader.PropertyToID(name), PropertyKind.Vector);
        public bool HasVector(int nameID) => sheet.Has(nameID, PropertyKind.Vector);
        public bool HasColor(string name) => sheet.Has(Shader.PropertyToID(name), PropertyKind.Color);
        public bool HasColor(int nameID) => sheet.Has(nameID, PropertyKind.Color);
        public bool HasTexture(string name) => sheet.Has(Shader.PropertyToID(name), PropertyKind.Texture);
        public bool HasTexture(int nameID) => sheet.Has(nameID, PropertyKind.Texture);
        public bool HasMatrix(string name) => sheet.Has(Shader.PropertyToID(name), PropertyKind.Matrix);
        public bool HasMatrix(int nameID) => sheet.Has(nameID, PropertyKind.Matrix);
    }
}
