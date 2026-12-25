using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PrairieStatic.Runner;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner.Baker;

/// <summary>
/// Reads the compiler's SPIR-V and adjusts it before it becomes GLSL: uniform blocks get std140 offsets (HLSL packs vectors tighter than GLSL ES can
/// express), vertex inputs get the runner's fixed attribute slots, values passed between stages are named by semantic so they link by name, and bindings are
/// dropped because the runtime assigns them. Everything the runtime needs to know about the stage comes from the same tables.
/// </summary>
sealed class Spirv
{
    const int OpName = 5, OpMemberName = 6, OpEntryPoint = 15, OpTypeBool = 20, OpTypeInt = 21, OpTypeFloat = 22, OpTypeVector = 23, OpTypeMatrix = 24, OpTypeImage = 25, OpTypeSampler = 26, OpTypeArray = 28, OpTypeStruct = 30, OpTypePointer = 32, OpConstant = 43, OpVariable = 59, OpDecorate = 71, OpMemberDecorate = 72, OpDecorateString = 5632;
    const uint Block = 2, RowMajor = 4, ArrayStrideD = 6, MatrixStrideD = 7, BuiltIn = 11, Flat = 14, Invariant = 18, Location = 30, Binding = 33, DescriptorSet = 34, OffsetD = 35, UserSemantic = 5635;
    const uint Input = 1, Uniform = 2, Output = 3, UniformConstant = 0, BuiltInPosition = 0, VertexIndex = 42, InstanceIndex = 43;

    sealed class TypeInfo { public int Op; public uint[] Args; }
    readonly uint[] words; readonly Dictionary<uint, string> names = new(); readonly Dictionary<(uint, uint), string> memberNames = new(); readonly Dictionary<uint, TypeInfo> types = new(); readonly Dictionary<uint, uint> constants = new();
    readonly List<(uint Id, uint Pointer, uint Storage)> variables = new(); readonly Dictionary<(uint, uint), uint> decorations = new(), memberDecorations = new(); readonly HashSet<(uint, uint, uint)> memberFlags = new(); readonly Dictionary<uint, string> semantics = new();
    readonly Dictionary<uint, string> renamed = new(); readonly Dictionary<uint, uint> location = new(); readonly HashSet<uint> needFlat = new(), dropLocation = new(), dropBuiltIn = new(), needInvariant = new(); readonly Dictionary<(uint, uint), uint> offsets = new(); readonly Dictionary<uint, uint> strides = new();

    public readonly List<BlockData> Blocks = new(); public readonly List<(string Name, TextureDimension Dimension, bool Shadow, bool Multisample)> Textures = new(); public readonly List<string> Samplers = new();
    /// <summary>Semantic, number of components and base type of what the stage hands on or receives.</summary>
    public readonly Dictionary<string, string> Varyings = new(); public int Attributes;

    public Spirv(byte[] binary)
    {
        words = new uint[binary.Length / 4]; Buffer.BlockCopy(binary, 0, words, 0, words.Length * 4); if (words.Length < 5 || words[0] != 0x07230203) throw new InvalidOperationException("not SPIR-V");
        for (int i = 5; i < words.Length; i += Length(i)) Read(i);
    }
    int Length(int i) => (int)(words[i] >> 16);
    string String(int at, int end) { var b = new List<byte>(); for (int i = at; i < end; i++) for (int k = 0; k < 4; k++) { byte c = (byte)(words[i] >> (8 * k)); if (c == 0) return Encoding.UTF8.GetString(b.ToArray()); b.Add(c); } return Encoding.UTF8.GetString(b.ToArray()); }

    void Read(int i)
    {
        int op = (int)(words[i] & 0xffff), n = Length(i); if (n == 0) throw new InvalidOperationException("damaged SPIR-V"); uint A(int k) => words[i + k];
        switch (op)
        {
            case OpName: names[A(1)] = String(i + 2, i + n); break; case OpMemberName: memberNames[(A(1), A(2))] = String(i + 3, i + n); break;
            case OpTypeBool: case OpTypeInt: case OpTypeFloat: case OpTypeVector: case OpTypeMatrix: case OpTypeImage: case OpTypeSampler: case OpTypeArray: case OpTypeStruct: case OpTypePointer: types[A(1)] = new TypeInfo { Op = op, Args = words.AsSpan(i + 2, n - 2).ToArray() }; break;
            case OpConstant: constants[A(2)] = A(3); break; case OpVariable: variables.Add((A(2), A(1), A(3))); break;
            case OpDecorate: decorations[(A(1), A(2))] = n > 3 ? A(3) : 1; break; case OpMemberDecorate: if (n > 4) memberDecorations[(A(1), A(2) << 16 | A(3))] = A(4); else memberFlags.Add((A(1), A(2), A(3))); break;
            case OpDecorateString: if (A(2) == UserSemantic) semantics[A(1)] = String(i + 3, i + n); break;
        }
    }

    /// <summary>Splits TEXCOORD3 into its name and number. Semantics ignore case.</summary>
    static (string Name, int Index) SplitSemantic(string s) { s = s.ToUpperInvariant(); int e = s.Length; while (e > 0 && char.IsDigit(s[e - 1])) e--; return (s.Substring(0, e), e < s.Length ? int.Parse(s.AsSpan(e)) : 0); }

    /// <summary>Slot of a vertex semantic: the numbers of UnityEngine.Rendering.VertexAttribute.</summary>
    static int AttributeSlot(string name, int index) => name switch { "POSITION" when index == 0 => 0, "NORMAL" when index == 0 => 1, "TANGENT" when index == 0 => 2, "COLOR" when index == 0 => 3, "TEXCOORD" when index < 8 => 4 + index, "BLENDWEIGHT" or "BLENDWEIGHTS" when index == 0 => 12, "BLENDINDICES" when index == 0 => 13, _ => -1 };

    /// <summary>Works out every change. Returns a message for the author when the stage cannot be used, or null.</summary>
    public string Prepare(bool vertex)
    {
        foreach (var (id, pointer, storage) in variables)
        {
            var p = types[pointer]; uint type = p.Args[1]; semantics.TryGetValue(id, out string semantic);
            if (storage is Input or Output)
            {
                bool between = vertex == (storage == Output);
                if (decorations.TryGetValue((id, BuiltIn), out uint builtIn))
                {
                    if (vertex && storage == Output && builtIn == BuiltInPosition) needInvariant.Add(id);
                    // An instance or vertex number handed from the vertex to the fragment stage is an ordinary flat value, whatever its semantic says.
                    if (!between || builtIn is not (InstanceIndex or VertexIndex)) continue; dropBuiltIn.Add(id); string number = builtIn == InstanceIndex ? "SV_INSTANCEID0" : "SV_VERTEXID0"; renamed[id] = "v_" + number; needFlat.Add(id); Varyings[number] = Describe(type); continue;
                }
                if (semantic == null) continue; var (name, index) = SplitSemantic(semantic);
                if (vertex && storage == Input) { int slot = AttributeSlot(name, index); if (slot < 0) return "vertex input semantic " + semantic + " has no mesh attribute"; location[id] = (uint)slot; renamed[id] = "a_" + name + index; Attributes |= 1 << slot; }
                else if (!vertex && storage == Output) { if (name != "SV_TARGET" && name != "COLOR") return "unsupported fragment output " + semantic; location[id] = (uint)index; renamed[id] = "o_Target" + index; }
                else
                {
                    if (name.StartsWith("SV_", StringComparison.Ordinal) && name is not ("SV_INSTANCEID" or "SV_VERTEXID")) return "unsupported semantic " + semantic + (vertex ? " in the vertex output" : " in the fragment input"); string link = name + index; renamed[id] = "v_" + link; dropLocation.Add(id); if (IsInteger(type)) needFlat.Add(id);
                    if (!Varyings.TryAdd(link, Describe(type))) return "semantic " + semantic + " is used twice";
                }
            }
            else if (storage == Uniform && types[type].Op == OpTypeStruct && decorations.ContainsKey((type, Block)))
            {
                names.TryGetValue(type, out string name); bool globals = name == "$Global"; int size = Layout(type, out _); var members = new List<MemberData>(); Reflect(type, 0, "", members); var b = new BlockData { Name = name, Size = Up(size, 16), Members = members.ToArray() };
                // Loose globals differ from shader to shader. Equal lists share a name, so both stages of a pass use one buffer.
                if (globals) { b.Name = "PsGlobals_" + Hash(b).ToString("x8"); renamed[type] = b.Name; } if (b.Size > 16384) return "uniform block " + name + " has " + b.Size + " bytes; 16384 is the most every device takes"; Blocks.Add(b);
            }
            else if (storage == UniformConstant)
            {
                var t = types[type]; names.TryGetValue(id, out string name); if (t.Op == OpTypeSampler) { Samplers.Add(name); continue; } if (t.Op != OpTypeImage) return "arrays of textures are not supported: " + name;
                TextureDimension d = t.Args[1] switch { 1 => t.Args[3] != 0 ? TextureDimension.Tex2DArray : TextureDimension.Tex2D, 2 => TextureDimension.Tex3D, 3 => TextureDimension.Cube, _ => TextureDimension.Unknown }; if (d == TextureDimension.Unknown) return "unsupported kind of texture: " + name; Textures.Add((name, d, t.Args[2] == 1, t.Args[4] != 0));
            }
        }
        return null;
    }
    static uint Hash(BlockData b) { uint h = 2166136261; void Mix(int v) { h = (h ^ (uint)v) * 16777619; } foreach (var m in b.Members) { foreach (char c in m.Name) Mix(c); Mix(m.Offset); Mix(m.Count); Mix((int)m.Type); Mix(m.Rows * 16 + m.Columns); } return h; }

    bool IsInteger(uint type) { var t = types[type]; return t.Op == OpTypeInt || t.Op == OpTypeBool || (t.Op is OpTypeVector or OpTypeArray) && IsInteger(t.Args[0]); }
    string Describe(uint type)
    {
        var t = types[type]; return t.Op switch { OpTypeFloat => "float", OpTypeInt => t.Args[1] != 0 ? "int" : "uint", OpTypeBool => "bool", OpTypeVector => Describe(t.Args[0]) + t.Args[1], OpTypeMatrix => Describe(t.Args[0]) + "x" + t.Args[1], OpTypeArray => Describe(t.Args[0]) + "[" + constants[t.Args[1]] + "]", _ => "struct" };
    }

    // ---- std140

    static int Up(int v, int a) => (v + a - 1) / a * a;
    /// <summary>Size and alignment of a type. Structs and arrays inside get their offsets and strides noted on the way.</summary>
    int Layout(uint type, out int align, bool rowMajor = true)
    {
        var t = types[type];
        switch (t.Op)
        {
            case OpTypeFloat: case OpTypeInt: case OpTypeBool: align = 4; return 4;
            case OpTypeVector: { int n = (int)t.Args[1]; align = n == 2 ? 8 : 16; return n * 4; }
            case OpTypeMatrix: { int columns = (int)t.Args[1], rows = (int)types[t.Args[0]].Args[1]; align = 16; return 16 * (rowMajor ? rows : columns); }
            case OpTypeArray: { int size = Up(Layout(t.Args[0], out _, rowMajor), 16); align = 16; strides[type] = (uint)size; return size * (int)constants[t.Args[1]]; }
            case OpTypeStruct:
            {
                int at = 0; for (uint m = 0; m < t.Args.Length; m++) { int size = Layout(t.Args[m], out int a, memberFlags.Contains((type, m, RowMajor))); at = Up(at, a); offsets[(type, m)] = (uint)at; at += size; }
                align = 16; return Up(at, 16);
            }
        }
        throw new InvalidOperationException("type cannot stand in a uniform block");
    }
    void Reflect(uint structType, int baseOffset, string prefix, List<MemberData> into)
    {
        var s = types[structType];
        for (uint m = 0; m < s.Args.Length; m++)
        {
            int offset = baseOffset + (int)offsets[(structType, m)]; string name = prefix + memberNames[(structType, m)]; uint type = s.Args[m]; int count = 1, stride = 0; if (types[type].Op == OpTypeArray) { count = (int)constants[types[type].Args[1]]; stride = (int)strides[type]; type = types[type].Args[0]; } var t = types[type];
            if (t.Op == OpTypeStruct) { for (int k = 0; k < count; k++) Reflect(type, offset + k * stride, name + (stride > 0 ? "[" + k + "]" : "") + ".", into); continue; }
            var d = new MemberData { Name = name, Offset = offset, Count = count, ArrayStride = stride, Rows = 1, Columns = 1 }; uint scalar = type; if (t.Op == OpTypeVector) { d.Rows = (byte)t.Args[1]; scalar = t.Args[0]; }
            if (t.Op == OpTypeMatrix)
            {
                // Unity stores columns. HLSL's default (column_major) arrives as RowMajor because the compiler transposes, and each stored vector is one HLSL column. The high bit marks declared row_major.
                int columns = (int)t.Args[1], rows = (int)types[t.Args[0]].Args[1]; bool normal = memberFlags.Contains((structType, m, RowMajor)); d.Type = ValueType.Matrix; d.MatrixStride = 16; d.Rows = (byte)(normal ? columns : rows); d.Columns = (byte)(normal ? rows : columns | 0x80);
            }
            else { var x = types[scalar]; d.Type = x.Op switch { OpTypeInt => x.Args[1] != 0 ? ValueType.Int : ValueType.UInt, OpTypeBool => ValueType.Bool, _ => ValueType.Float }; }
            into.Add(d);
        }
    }

    // ---- writing

    public byte[] Write()
    {
        var o = new List<uint>(words.Length + 64); for (int i = 0; i < 5; i++) o.Add(words[i]); bool decorated = false;
        for (int i = 5; i < words.Length; i += Length(i))
        {
            int op = (int)(words[i] & 0xffff), n = Length(i);
            if (op == OpName && renamed.TryGetValue(words[i + 1], out string name)) { PutName(o, words[i + 1], name); continue; }
            if (op == OpDecorate)
            {
                if (!decorated) { decorated = true; foreach (uint id in needFlat) if (!decorations.ContainsKey((id, Flat))) { o.Add(3u << 16 | OpDecorate); o.Add(id); o.Add(Flat); } foreach (uint id in needInvariant) { o.Add(3u << 16 | OpDecorate); o.Add(id); o.Add(Invariant); } }
                uint target = words[i + 1], kind = words[i + 2]; if (kind is Binding or DescriptorSet || kind == Location && dropLocation.Contains(target) || kind == BuiltIn && dropBuiltIn.Contains(target)) continue;
                if (kind == Location && location.TryGetValue(target, out uint slot)) { o.Add(words[i]); o.Add(target); o.Add(kind); o.Add(slot); continue; } if (kind == ArrayStrideD && strides.TryGetValue(target, out uint stride)) { o.Add(words[i]); o.Add(target); o.Add(kind); o.Add(stride); continue; }
            }
            else if (op == OpMemberDecorate)
            {
                uint target = words[i + 1], member = words[i + 2], kind = words[i + 3]; if (kind == OffsetD && offsets.TryGetValue((target, member), out uint offset)) { o.Add(words[i]); o.Add(target); o.Add(member); o.Add(kind); o.Add(offset); continue; } if (kind == MatrixStrideD) { o.Add(words[i]); o.Add(target); o.Add(member); o.Add(kind); o.Add(16); continue; }
            }
            for (int k = 0; k < n; k++) o.Add(words[i + k]);
        }
        var bytes = new byte[o.Count * 4]; Buffer.BlockCopy(o.ToArray(), 0, bytes, 0, bytes.Length); return bytes;
    }
    static void PutName(List<uint> o, uint id, string name)
    {
        var b = Encoding.UTF8.GetBytes(name); int n = b.Length / 4 + 1; o.Add((uint)(n + 2) << 16 | OpName); o.Add(id); for (int w = 0; w < n; w++) { uint v = 0; for (int k = 0; k < 4; k++) if (w * 4 + k < b.Length) v |= (uint)b[w * 4 + k] << (8 * k); o.Add(v); }
    }
}
