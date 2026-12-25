using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner
{
    /// <summary>A number in ShaderLab state: a literal, or the name of a material property in square brackets.</summary>
    public struct StateValue
    {
        public float Constant; public string Property;
        public StateValue(float constant) { Constant = constant; Property = null; }
        public static StateValue From(string property) => new StateValue { Property = property };
    }

    public sealed class PropertyData
    {
        public string Name = "", Description = "", DefaultTexture = ""; public ShaderPropertyType Type; public ShaderPropertyFlags Flags; public float X, Y, Z, W, Min, Max; public TextureDimension Dimension = TextureDimension.Tex2D;
    }
    /// <summary>Render state of a pass as authored. Values are Unity's enum numbers.</summary>
    public sealed class StateData
    {
        public StateValue Cull = new StateValue((float)CullMode.Back), ZWrite = new StateValue(1f), ZTest = new StateValue((float)CompareFunction.LessEqual), ZClip = new StateValue(1f), OffsetFactor, OffsetUnits, AlphaToMask;
        /// <summary>Blend per target: [0] serves every target unless Blend N was given.</summary>
        public BlendData[] Blend = { new BlendData() }; public StateValue[] ColorMask = { new StateValue((float)ColorWriteMask.All) };
    }
    public sealed class BlendData
    {
        public bool Enabled; public StateValue Source = new StateValue((float)BlendMode.One), Destination = new StateValue((float)BlendMode.Zero), SourceAlpha = new StateValue((float)BlendMode.One), DestinationAlpha = new StateValue((float)BlendMode.Zero), Op, OpAlpha;
    }

    public enum ValueType : byte { Float, Int, UInt, Bool, Matrix }
    /// <summary>One variable of a uniform block. Rows is the vector size (or matrix rows), Columns above 1 is a matrix.</summary>
    public sealed class MemberData { public string Name; public ValueType Type; public byte Rows, Columns; public int Offset, Count, ArrayStride, MatrixStride; }
    public sealed class BlockData { public string Name; public int Size; public MemberData[] Members; }
    /// <summary>A combined sampler of the GLSL program and the HLSL texture and sampler it came from.</summary>
    public sealed class SamplerData { public string Name, Texture, Sampler; public TextureDimension Dimension; public bool Shadow, Multisample; }
    public sealed class StageData { public string Source; public BlockData[] Blocks; public SamplerData[] Samplers; /** Vertex stage only: bit per VertexAttribute that is read. */ public int Attributes; }

    /// <summary>One multi_compile or shader_feature line: exactly one option holds, "" standing for none.</summary>
    public sealed class KeywordLine { public string[] Options; public bool Local; }
    public sealed class PassData
    {
        public string Name = "", LightMode = ""; public KeyValuePair<string, string>[] Tags = Array.Empty<KeyValuePair<string, string>>(); public StateData State = new StateData(); public KeywordLine[] Keywords = Array.Empty<KeywordLine>();
        /// <summary>Stage indices per variant, two entries each: vertex, fragment. Variants count through the keyword lines with the first line fastest.</summary>
        public int[] Variants = Array.Empty<int>();
        public bool Instanced;
        public int VariantCount => Variants.Length / 2;
    }
    public sealed class ShaderData
    {
        public string Name = "", SourceFile = ""; public PropertyData[] Properties = Array.Empty<PropertyData>(); public int Queue = 2000; public KeyValuePair<string, string>[] Tags = Array.Empty<KeyValuePair<string, string>>(); public PassData[] Passes = Array.Empty<PassData>(); public StageData[] Stages = Array.Empty<StageData>();
        public string Tag(string name) { foreach (var t in Tags) if (string.Equals(t.Key, name, StringComparison.OrdinalIgnoreCase)) return t.Value; return ""; }
    }

    /// <summary>The file the baker writes and hosts load: every shader with its variants as GLSL ES text plus reflection, deflated.</summary>
    public static class ShaderPack
    {
        const uint Magic = 0x4b505350; // "PSPK"
        const int FormatVersion = 3;

        public static void Write(Stream stream, IReadOnlyList<ShaderData> shaders)
        {
            using (var head = new BinaryWriter(stream, Encoding.UTF8, true)) { head.Write(Magic); head.Write(FormatVersion); }
            using var z = new DeflateStream(stream, CompressionLevel.Optimal, true); using var w = new BinaryWriter(z, Encoding.UTF8);
            w.Write(shaders.Count); foreach (var s in shaders) WriteShader(w, s);
        }
        public static List<ShaderData> Read(Stream stream)
        {
            using (var head = new BinaryReader(stream, Encoding.UTF8, true))
            {
                if (head.ReadUInt32() != Magic) throw new InvalidDataException("Not a shader pack."); int v = head.ReadInt32(); if (v != FormatVersion) throw new InvalidDataException("Shader pack version " + v + " does not match this runner (" + FormatVersion + "). Bake again.");
            }
            using var z = new DeflateStream(stream, CompressionMode.Decompress, true); using var r = new BinaryReader(z, Encoding.UTF8);
            var list = new List<ShaderData>(); int n = r.ReadInt32(); for (int i = 0; i < n; i++) list.Add(ReadShader(r)); return list;
        }

        static void WriteArray<T>(BinaryWriter w, T[] a, Action<BinaryWriter, T> one) { w.Write(a.Length); foreach (var x in a) one(w, x); }
        static T[] ReadArray<T>(BinaryReader r, Func<BinaryReader, T> one) { var a = new T[r.ReadInt32()]; for (int i = 0; i < a.Length; i++) a[i] = one(r); return a; }
        static readonly Action<BinaryWriter, string> PutString = (w, s) => w.Write(s ?? ""); static readonly Func<BinaryReader, string> GetString = r => r.ReadString();
        static readonly Action<BinaryWriter, int> PutInt = (w, i) => w.Write(i); static readonly Func<BinaryReader, int> GetInt = r => r.ReadInt32();
        static readonly Action<BinaryWriter, KeyValuePair<string, string>> PutTag = (w, t) => { w.Write(t.Key); w.Write(t.Value); }; static readonly Func<BinaryReader, KeyValuePair<string, string>> GetTag = r => new KeyValuePair<string, string>(r.ReadString(), r.ReadString());
        static readonly Action<BinaryWriter, StateValue> PutValue = (w, v) => { w.Write(v.Constant); w.Write(v.Property ?? ""); };
        static readonly Func<BinaryReader, StateValue> GetValue = r => { float c = r.ReadSingle(); string p = r.ReadString(); return new StateValue { Constant = c, Property = p.Length > 0 ? p : null }; };

        static void WriteShader(BinaryWriter w, ShaderData s)
        {
            w.Write(s.Name); w.Write(s.SourceFile); w.Write(s.Queue); WriteArray(w, s.Tags, PutTag);
            WriteArray(w, s.Properties, (b, p) => { b.Write(p.Name); b.Write(p.Description); b.Write(p.DefaultTexture); b.Write((byte)p.Type); b.Write((int)p.Flags); b.Write(p.X); b.Write(p.Y); b.Write(p.Z); b.Write(p.W); b.Write(p.Min); b.Write(p.Max); b.Write((byte)p.Dimension); });
            WriteArray(w, s.Stages, WriteStage);
            WriteArray(w, s.Passes, (b, p) => { b.Write(p.Name); b.Write(p.LightMode); b.Write(p.Instanced); WriteArray(b, p.Tags, PutTag); WriteState(b, p.State); WriteArray(b, p.Keywords, (c, k) => { c.Write(k.Local); WriteArray(c, k.Options, PutString); }); WriteArray(b, p.Variants, PutInt); });
        }
        static ShaderData ReadShader(BinaryReader r)
        {
            var s = new ShaderData { Name = r.ReadString(), SourceFile = r.ReadString(), Queue = r.ReadInt32(), Tags = ReadArray(r, GetTag) };
            s.Properties = ReadArray(r, b => new PropertyData { Name = b.ReadString(), Description = b.ReadString(), DefaultTexture = b.ReadString(), Type = (ShaderPropertyType)b.ReadByte(), Flags = (ShaderPropertyFlags)b.ReadInt32(), X = b.ReadSingle(), Y = b.ReadSingle(), Z = b.ReadSingle(), W = b.ReadSingle(), Min = b.ReadSingle(), Max = b.ReadSingle(), Dimension = (TextureDimension)b.ReadByte() });
            s.Stages = ReadArray(r, ReadStage);
            s.Passes = ReadArray(r, b => new PassData { Name = b.ReadString(), LightMode = b.ReadString(), Instanced = b.ReadBoolean(), Tags = ReadArray(b, GetTag), State = ReadState(b), Keywords = ReadArray(b, c => new KeywordLine { Local = c.ReadBoolean(), Options = ReadArray(c, GetString) }), Variants = ReadArray(b, GetInt) });
            return s;
        }
        static void WriteState(BinaryWriter w, StateData s)
        {
            PutValue(w, s.Cull); PutValue(w, s.ZWrite); PutValue(w, s.ZTest); PutValue(w, s.ZClip); PutValue(w, s.OffsetFactor); PutValue(w, s.OffsetUnits); PutValue(w, s.AlphaToMask); WriteArray(w, s.ColorMask, PutValue);
            WriteArray(w, s.Blend, (b, x) => { b.Write(x.Enabled); PutValue(b, x.Source); PutValue(b, x.Destination); PutValue(b, x.SourceAlpha); PutValue(b, x.DestinationAlpha); PutValue(b, x.Op); PutValue(b, x.OpAlpha); });
        }
        static StateData ReadState(BinaryReader r) => new StateData
        {
            Cull = GetValue(r), ZWrite = GetValue(r), ZTest = GetValue(r), ZClip = GetValue(r), OffsetFactor = GetValue(r), OffsetUnits = GetValue(r), AlphaToMask = GetValue(r), ColorMask = ReadArray(r, GetValue),
            Blend = ReadArray(r, b => new BlendData { Enabled = b.ReadBoolean(), Source = GetValue(b), Destination = GetValue(b), SourceAlpha = GetValue(b), DestinationAlpha = GetValue(b), Op = GetValue(b), OpAlpha = GetValue(b) })
        };
        internal static void WriteStage(BinaryWriter w, StageData s)
        {
            w.Write(s.Source); w.Write(s.Attributes);
            WriteArray(w, s.Blocks, (b, k) => { b.Write(k.Name); b.Write(k.Size); WriteArray(b, k.Members, (c, m) => { c.Write(m.Name); c.Write((byte)m.Type); c.Write(m.Rows); c.Write(m.Columns); c.Write(m.Offset); c.Write(m.Count); c.Write(m.ArrayStride); c.Write(m.MatrixStride); }); });
            WriteArray(w, s.Samplers, (b, x) => { b.Write(x.Name); b.Write(x.Texture); b.Write(x.Sampler ?? ""); b.Write((byte)x.Dimension); b.Write(x.Shadow); b.Write(x.Multisample); });
        }
        internal static StageData ReadStage(BinaryReader r) => new StageData
        {
            Source = r.ReadString(), Attributes = r.ReadInt32(),
            Blocks = ReadArray(r, b => new BlockData { Name = b.ReadString(), Size = b.ReadInt32(), Members = ReadArray(b, c => new MemberData { Name = c.ReadString(), Type = (ValueType)c.ReadByte(), Rows = c.ReadByte(), Columns = c.ReadByte(), Offset = c.ReadInt32(), Count = c.ReadInt32(), ArrayStride = c.ReadInt32(), MatrixStride = c.ReadInt32() }) }),
            Samplers = ReadArray(r, b => new SamplerData { Name = b.ReadString(), Texture = b.ReadString(), Sampler = b.ReadString(), Dimension = (TextureDimension)b.ReadByte(), Shadow = b.ReadBoolean(), Multisample = b.ReadBoolean() })
        };
    }

    /// <summary>Shaders available to Shader.Find. Packs loaded later replace shaders of the same name.</summary>
    public static class ShaderLibrary
    {
        static readonly Dictionary<string, Shader> Loaded = new Dictionary<string, Shader>();
        public static int Count => Loaded.Count;
        public static IEnumerable<string> Names => Loaded.Keys;
        public static void Load(Stream pack) { foreach (var s in ShaderPack.Read(pack)) Loaded[s.Name] = new Shader(s); }
        public static void LoadFile(string path) { using var f = File.OpenRead(path); Load(f); }
        internal static void Add(ShaderData s) => Loaded[s.Name] = new Shader(s);
        internal static Shader Find(string name) => name != null && Loaded.TryGetValue(name, out var s) ? s : null;
        internal static IEnumerable<Shader> All => Loaded.Values;
        internal static void Clear() => Loaded.Clear();
    }
}
