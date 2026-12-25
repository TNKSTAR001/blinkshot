using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PrairieStatic.Runner;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public sealed class Shader : Object
    {
        internal static readonly PropertySheet Globals = new PropertySheet();
        internal static readonly KeywordSet GlobalKeywords = new KeywordSet();
        internal readonly ShaderData data;
        /// <summary>Values from the Properties block, copied into every new material.</summary>
        internal readonly PropertySheet defaults = new PropertySheet();
        readonly Dictionary<int, int> byId = new Dictionary<int, int>();

        internal Shader(ShaderData data)
        {
            this.data = data; name = data.Name;
            for (int i = 0; i < data.Properties.Length; i++)
            {
                var p = data.Properties[i]; int id = PropertyToID(p.Name); byId[id] = i;
                switch (p.Type)
                {
                    case ShaderPropertyType.Color: { var c = new Color(p.X, p.Y, p.Z, p.W); defaults.SetColor(id, c, ToShader(c, p.Flags)); break; }
                    case ShaderPropertyType.Vector: defaults.SetVector(id, new Vector4(p.X, p.Y, p.Z, p.W)); break;
                    case ShaderPropertyType.Int: defaults.SetInteger(id, (int)p.X); break;
                    case ShaderPropertyType.Texture: defaults.SetTexture(id, null); if ((p.Flags & ShaderPropertyFlags.NoScaleOffset) == 0) defaults.SetVector(PropertyToID(p.Name + "_ST"), new Vector4(1f, 1f, 0f, 0f)); break;
                    default: defaults.SetFloat(id, p.X); break;
                }
            }
        }
        /// <summary>Colours are authored in sRGB and shaders work in linear light. HDR colours are already linear.</summary>
        internal static Color ToShader(Color c, ShaderPropertyFlags flags) => (flags & ShaderPropertyFlags.HDR) != 0 ? c : c.linear;
        internal ShaderPropertyFlags FlagsOf(int id) => byId.TryGetValue(id, out int i) ? data.Properties[i].Flags : ShaderPropertyFlags.None;
        internal bool Declares(int id) => byId.ContainsKey(id);
        internal int IndexOf(int id) => byId.TryGetValue(id, out int i) ? i : -1;

        /// <summary>Null when no loaded pack contains the shader.</summary>
        public static Shader Find(string name) => ShaderLibrary.Find(name);
        public static int PropertyToID(string name) => PropertyIds.Get(name);
        public bool isSupported => true;
        public int renderQueue => data.Queue;
        public int passCount => data.Passes.Length;
        public int subshaderCount => 1;
        public int maximumLOD { get; set; } = int.MaxValue;
        public static int globalMaximumLOD { get; set; } = int.MaxValue;
        public static string globalRenderPipeline { get; set; } = "UniversalPipeline";
        public static void WarmupAllShaders() => GraphicsBackend.Current?.Warmup();

        public int GetPropertyCount() => data.Properties.Length;
        public int FindPropertyIndex(string propertyName) => IndexOf(PropertyToID(propertyName));
        public string GetPropertyName(int propertyIndex) => data.Properties[propertyIndex].Name;
        public int GetPropertyNameId(int propertyIndex) => PropertyToID(data.Properties[propertyIndex].Name);
        public ShaderPropertyType GetPropertyType(int propertyIndex) => data.Properties[propertyIndex].Type;
        public string GetPropertyDescription(int propertyIndex) => data.Properties[propertyIndex].Description;
        public ShaderPropertyFlags GetPropertyFlags(int propertyIndex) => data.Properties[propertyIndex].Flags;
        public float GetPropertyDefaultFloatValue(int propertyIndex) => data.Properties[propertyIndex].X;
        public int GetPropertyDefaultIntValue(int propertyIndex) => (int)data.Properties[propertyIndex].X;
        public Vector4 GetPropertyDefaultVectorValue(int propertyIndex) { var p = data.Properties[propertyIndex]; return new Vector4(p.X, p.Y, p.Z, p.W); }
        public Vector2 GetPropertyRangeLimits(int propertyIndex) { var p = data.Properties[propertyIndex]; return new Vector2(p.Min, p.Max); }
        public string GetPropertyTextureDefaultName(int propertyIndex) => data.Properties[propertyIndex].DefaultTexture;
        public TextureDimension GetPropertyTextureDimension(int propertyIndex) => data.Properties[propertyIndex].Dimension;

        public static void EnableKeyword(string keyword) => GlobalKeywords.Enable(keyword);
        public static void DisableKeyword(string keyword) => GlobalKeywords.Disable(keyword);
        public static bool IsKeywordEnabled(string keyword) => GlobalKeywords.Contains(keyword);
        public static void EnableKeyword(in GlobalKeyword keyword) => GlobalKeywords.Enable(keyword.name);
        public static void DisableKeyword(in GlobalKeyword keyword) => GlobalKeywords.Disable(keyword.name);
        public static void SetKeyword(in GlobalKeyword keyword, bool value) { if (value) GlobalKeywords.Enable(keyword.name); else GlobalKeywords.Disable(keyword.name); }
        public static bool IsKeywordEnabled(in GlobalKeyword keyword) => GlobalKeywords.Contains(keyword.name);

        public static void SetGlobalFloat(string name, float value) => Globals.SetFloat(PropertyToID(name), value);
        public static void SetGlobalFloat(int nameID, float value) => Globals.SetFloat(nameID, value);
        /// <summary>Legacy: stores a float. Use SetGlobalInteger for a shader variable declared int.</summary>
        public static void SetGlobalInt(string name, int value) => Globals.SetFloat(PropertyToID(name), value);
        public static void SetGlobalInt(int nameID, int value) => Globals.SetFloat(nameID, value);
        public static void SetGlobalInteger(string name, int value) => Globals.SetInteger(PropertyToID(name), value);
        public static void SetGlobalInteger(int nameID, int value) => Globals.SetInteger(nameID, value);
        public static void SetGlobalVector(string name, Vector4 value) => Globals.SetVector(PropertyToID(name), value);
        public static void SetGlobalVector(int nameID, Vector4 value) => Globals.SetVector(nameID, value);
        /// <summary>Converted from sRGB to linear for the shader. Pass linear light through SetGlobalVector instead.</summary>
        public static void SetGlobalColor(string name, Color value) => Globals.SetColor(PropertyToID(name), value, value.linear);
        public static void SetGlobalColor(int nameID, Color value) => Globals.SetColor(nameID, value, value.linear);
        public static void SetGlobalMatrix(string name, Matrix4x4 value) => Globals.SetMatrix(PropertyToID(name), value);
        public static void SetGlobalMatrix(int nameID, Matrix4x4 value) => Globals.SetMatrix(nameID, value);
        public static void SetGlobalTexture(string name, Texture value) => Globals.SetTexture(PropertyToID(name), value);
        public static void SetGlobalTexture(int nameID, Texture value) => Globals.SetTexture(nameID, value);
        public static void SetGlobalTexture(string name, RenderTexture value, RenderTextureSubElement element) => Globals.SetTexture(PropertyToID(name), value, element == RenderTextureSubElement.Depth);
        public static void SetGlobalTexture(int nameID, RenderTexture value, RenderTextureSubElement element) => Globals.SetTexture(nameID, value, element == RenderTextureSubElement.Depth);
        public static void SetGlobalFloatArray(string name, float[] values) => Globals.SetFloatArray(PropertyToID(name), values);
        public static void SetGlobalFloatArray(int nameID, float[] values) => Globals.SetFloatArray(nameID, values);
        public static void SetGlobalFloatArray(string name, List<float> values) => Globals.SetFloatArray(PropertyToID(name), CollectionsMarshal.AsSpan(values));
        public static void SetGlobalFloatArray(int nameID, List<float> values) => Globals.SetFloatArray(nameID, CollectionsMarshal.AsSpan(values));
        public static void SetGlobalVectorArray(string name, Vector4[] values) => Globals.SetVectorArray(PropertyToID(name), values);
        public static void SetGlobalVectorArray(int nameID, Vector4[] values) => Globals.SetVectorArray(nameID, values);
        public static void SetGlobalVectorArray(string name, List<Vector4> values) => Globals.SetVectorArray(PropertyToID(name), CollectionsMarshal.AsSpan(values));
        public static void SetGlobalVectorArray(int nameID, List<Vector4> values) => Globals.SetVectorArray(nameID, CollectionsMarshal.AsSpan(values));
        public static void SetGlobalMatrixArray(string name, Matrix4x4[] values) => Globals.SetMatrixArray(PropertyToID(name), values);
        public static void SetGlobalMatrixArray(int nameID, Matrix4x4[] values) => Globals.SetMatrixArray(nameID, values);
        public static void SetGlobalMatrixArray(string name, List<Matrix4x4> values) => Globals.SetMatrixArray(PropertyToID(name), CollectionsMarshal.AsSpan(values));
        public static void SetGlobalMatrixArray(int nameID, List<Matrix4x4> values) => Globals.SetMatrixArray(nameID, CollectionsMarshal.AsSpan(values));

        public static float GetGlobalFloat(string name) => Globals.GetFloat(PropertyToID(name));
        public static float GetGlobalFloat(int nameID) => Globals.GetFloat(nameID);
        public static int GetGlobalInt(string name) => (int)Globals.GetFloat(PropertyToID(name));
        public static int GetGlobalInt(int nameID) => (int)Globals.GetFloat(nameID);
        public static int GetGlobalInteger(string name) => Globals.GetInteger(PropertyToID(name));
        public static int GetGlobalInteger(int nameID) => Globals.GetInteger(nameID);
        public static Vector4 GetGlobalVector(string name) => Globals.GetVector(PropertyToID(name));
        public static Vector4 GetGlobalVector(int nameID) => Globals.GetVector(nameID);
        public static Color GetGlobalColor(string name) => Globals.GetColor(PropertyToID(name));
        public static Color GetGlobalColor(int nameID) => Globals.GetColor(nameID);
        public static Matrix4x4 GetGlobalMatrix(string name) => Globals.GetMatrix(PropertyToID(name));
        public static Matrix4x4 GetGlobalMatrix(int nameID) => Globals.GetMatrix(nameID);
        public static Texture GetGlobalTexture(string name) => Globals.GetTexture(PropertyToID(name));
        public static Texture GetGlobalTexture(int nameID) => Globals.GetTexture(nameID);
        public static float[] GetGlobalFloatArray(string name) => Globals.GetArray<float>(PropertyToID(name), PropertyKind.FloatArray);
        public static float[] GetGlobalFloatArray(int nameID) => Globals.GetArray<float>(nameID, PropertyKind.FloatArray);
        public static Vector4[] GetGlobalVectorArray(string name) => Globals.GetArray<Vector4>(PropertyToID(name), PropertyKind.VectorArray);
        public static Vector4[] GetGlobalVectorArray(int nameID) => Globals.GetArray<Vector4>(nameID, PropertyKind.VectorArray);
        public static Matrix4x4[] GetGlobalMatrixArray(string name) => Globals.GetArray<Matrix4x4>(PropertyToID(name), PropertyKind.MatrixArray);
        public static Matrix4x4[] GetGlobalMatrixArray(int nameID) => Globals.GetArray<Matrix4x4>(nameID, PropertyKind.MatrixArray);
    }
}

namespace UnityEngine.Rendering
{
    public readonly struct GlobalKeyword
    {
        readonly string text;
        public GlobalKeyword(string name) { text = name; }
        public static GlobalKeyword Create(string name) => new GlobalKeyword(name);
        public string name => text;
        public override string ToString() => text;
    }
    /// <summary>A keyword of one shader. The runner matches keywords by name, so this is only a typed name.</summary>
    public readonly struct LocalKeyword : IEquatable<LocalKeyword>
    {
        readonly string text;
        public LocalKeyword(Shader shader, string name) { text = name; }
        public string name => text;
        public bool isValid => text != null;
        public bool Equals(LocalKeyword rhs) => text == rhs.text;
        public override bool Equals(object o) => o is LocalKeyword k && Equals(k);
        public override int GetHashCode() => text?.GetHashCode() ?? 0;
        public override string ToString() => text;
        public static bool operator ==(LocalKeyword lhs, LocalKeyword rhs) => lhs.Equals(rhs);
        public static bool operator !=(LocalKeyword lhs, LocalKeyword rhs) => !lhs.Equals(rhs);
    }
}
