using System;
using System.Collections.Generic;
using System.Text;
using PrairieStatic.Runner.Gles;
using UnityEngine;
using UnityEngine.Rendering;
using ValueType = PrairieStatic.Runner.ValueType;

namespace PrairieStatic.Runner;

/// <summary>Where the contents of a uniform block come from. The numbers are the binding points; blocks of loose globals follow from <see cref="FirstLoose"/>.</summary>
internal enum BlockKind { View = 0, Frame = 1, Shadow = 2, Draw = 3, Instances = 4, Material = 5, Loose = 6 }

internal struct BlockMember { public int Id, Source; public string Name; public ValueType Type; public int Rows, Columns; public bool Transpose; public int Offset, Count, ArrayStride, MatrixStride; }

/// <summary>Layout of one uniform block. Blocks with the same contents share an instance, so values filled for one variant serve the others.</summary>
internal sealed class BlockLayout
{
    public string Name; public int Size; public BlockKind Kind; public BlockMember[] Members;
    /// <summary>Contains X_TexelSize values, which follow the bound texture and not a property.</summary>
    public bool HasTexelSize;
    readonly HashSet<int> ids = new();

    // Loose globals as last written, for draws that override none of them.
    public long Frame = -1; public int Globals = -1; public Slice Slice;

    public BlockLayout(BlockData b, BlockKind kind)
    {
        Name = b.Name; Size = b.Size; Kind = kind; Members = new BlockMember[b.Members.Length];
        for (int i = 0; i < Members.Length; i++)
        {
            var m = b.Members[i]; int source = 0; if (m.Name.EndsWith("_TexelSize", StringComparison.Ordinal)) { source = PropertyIds.Get(m.Name.Substring(0, m.Name.Length - 10)); HasTexelSize = true; }
            Members[i] = new BlockMember { Id = PropertyIds.Get(m.Name), Source = source, Name = m.Name, Type = m.Type, Rows = m.Rows, Columns = m.Columns & 0x7f, Transpose = (m.Columns & 0x80) != 0, Offset = m.Offset, Count = Math.Max(1, m.Count), ArrayStride = m.ArrayStride, MatrixStride = m.MatrixStride };
            ids.Add(Members[i].Id); if (source != 0) ids.Add(source);
        }
    }
    /// <summary>True when the sheet defines at least one member.</summary>
    public bool Touches(PropertySheet s) { if (s == null) return false; foreach (ref readonly var slot in s.Slots) if (ids.Contains(slot.Id)) return true; return false; }

    public static string Signature(BlockData b)
    {
        var s = new StringBuilder(b.Name).Append('|').Append(b.Size); foreach (var m in b.Members) s.Append('|').Append(m.Name).Append(',').Append((int)m.Type).Append(',').Append(m.Rows).Append(',').Append(m.Columns).Append(',').Append(m.Offset).Append(',').Append(m.Count).Append(',').Append(m.ArrayStride).Append(',').Append(m.MatrixStride); return s.ToString();
    }

    /// <summary>Writes every member from the first sheet that has it: block, then material, then globals. The rest is zero. True when a global was used.</summary>
    public unsafe bool Fill(byte* dst, PropertySheet block, PropertySheet material, PropertySheet globals, HashSet<string> missing)
    {
        new Span<byte>(dst, Size).Clear(); bool usedGlobal = false;
        foreach (ref readonly var m in Members.AsSpan())
        {
            if (m.Source != 0 && Lookup(m.Source, block, material, globals, out var from, out int t) && from.At(t).Kind == PropertyKind.Texture)
            {
                var texture = from.TextureAt(t); if (!UnityEngine.Object.IsNull(texture)) { float* v = (float*)(dst + m.Offset); v[0] = 1f / texture.w; v[1] = 1f / texture.h; v[2] = texture.w; v[3] = texture.h; } else { float* v = (float*)(dst + m.Offset); v[0] = v[1] = v[2] = v[3] = 1f; } continue;
            }
            if (Lookup(m.Id, block, material, globals, out var sheet, out int i)) { usedGlobal |= ReferenceEquals(sheet, globals); Write(dst, m, sheet.At(i).Kind, sheet.ValuesAt(i)); } else missing?.Add(m.Name);
        }
        return usedGlobal;
    }
    public static bool Lookup(int id, PropertySheet a, PropertySheet b, PropertySheet c, out PropertySheet sheet, out int index)
    {
        if (a != null && (index = a.Find(id)) >= 0) { sheet = a; return true; } if (b != null && (index = b.Find(id)) >= 0) { sheet = b; return true; } sheet = c; index = c.Find(id); return index >= 0;
    }

    static unsafe void Write(byte* dst, in BlockMember m, PropertyKind kind, ReadOnlySpan<float> v)
    {
        if (v.Length == 0) return; dst += m.Offset;
        fixed (float* src = v)
        {
            if (m.Type == ValueType.Matrix)
            {
                if (kind != PropertyKind.Matrix && kind != PropertyKind.MatrixArray) return; int n = Math.Min(m.Count, v.Length / 16);
                for (int k = 0; k < n; k++) for (int c = 0; c < m.Columns; c++) { float* d = (float*)(dst + k * m.ArrayStride + c * m.MatrixStride), s = src + k * 16; for (int r = 0; r < m.Rows; r++) d[r] = m.Transpose ? s[r * 4 + c] : s[c * 4 + r]; }
                return;
            }
            int perItem = kind == PropertyKind.VectorArray ? 4 : 1, items = kind == PropertyKind.FloatArray || kind == PropertyKind.VectorArray ? Math.Min(m.Count, v.Length / perItem) : 1, width = kind is PropertyKind.Vector or PropertyKind.Color or PropertyKind.VectorArray ? Math.Min(4, m.Rows) : 1;
            // A float array set on an array of vectors, or a matrix read as vectors, is laid out one after the other, as the native engines do.
            if (kind == PropertyKind.Matrix || kind == PropertyKind.MatrixArray) { perItem = 4; items = Math.Min(m.Count, v.Length / 4); width = Math.Min(4, m.Rows); }
            for (int k = 0; k < items; k++)
            {
                byte* d = dst + k * m.ArrayStride; float* s = src + k * perItem;
                if (m.Type == ValueType.Float) for (int r = 0; r < width; r++) ((float*)d)[r] = s[r];
                else if (m.Type == ValueType.Bool) for (int r = 0; r < width; r++) ((int*)d)[r] = s[r] != 0f ? 1 : 0;
                // Integers set as integers keep their bits; anything else is rounded towards zero.
                else if (kind == PropertyKind.Int) *(int*)d = BitConverter.SingleToInt32Bits(s[1]); else for (int r = 0; r < width; r++) ((int*)d)[r] = (int)s[r];
            }
        }
    }
}

/// <summary>A sampler of a program: which texture property feeds its unit and how it is read.</summary>
internal struct SamplerSlot { public int Texture, SamplerTexture; public TextureDimension Dimension; public bool Shadow, Fetch, Fixed; public uint Sampler; public string DefaultName, Name; }

internal sealed class PassProgram
{
    public uint Id; public string Label; public BlockLayout[] Blocks; public int[] Bindings; public SamplerSlot[] Samplers; public int Attributes; public bool Instanced, Broken;
}

/// <summary>A pass's fixed-function state in GL terms. Entries that name a property are resolved per material.</summary>
internal sealed class PassState
{
    public uint Cull, DepthFunc; public bool DepthWrite, AlphaToMask; public float OffsetFactor, OffsetUnits; public BlendState[] Blend; public int[] Mask;
}

/// <summary>Per shader: linked programs and the passes that belong to each stage of the frame.</summary>
internal sealed class GpuShader
{
    public readonly ShaderData Data; public readonly Dictionary<long, PassProgram> Linked = new(); public readonly int[] Forward; public readonly int DepthOnly, ShadowCaster;
    /// <summary>Textures and state do not depend on properties, so one state serves all materials.</summary>
    public readonly PassState[] FixedState; public readonly int Order; static int made;

    public GpuShader(ShaderData d)
    {
        Data = d; Order = made++; var forward = new List<int>(); DepthOnly = ShadowCaster = -1;
        for (int i = 0; i < d.Passes.Length; i++)
            switch (d.Passes[i].LightMode)
            {
                case "UniversalForward": case "UniversalForwardOnly": case "SRPDefaultUnlit": case "": forward.Add(i); break; case "DepthOnly": if (DepthOnly < 0) DepthOnly = i; break; case "ShadowCaster": if (ShadowCaster < 0) ShadowCaster = i; break;
            }
        Forward = forward.ToArray(); FixedState = new PassState[d.Passes.Length];
    }
}

/// <summary>What one material last put into one block.</summary>
internal sealed class MaterialBlock { public BlockLayout Layout; public byte[] Bytes; public int Version = -1, Globals = -1; public long Frame = -1; public Slice Slice; public bool Touches, UsesGlobals; public int TouchVersion = -1; }

/// <summary>Per material: programs chosen for its keywords, its state and its uniform block.</summary>
internal sealed class GpuMaterial
{
    public GpuShader Shader; public int Keywords = -1, GlobalKeywords = -1, StateVersion = -1; public PassProgram[] Programs; public PassState[] States; public readonly List<MaterialBlock> Blocks = new(2); public readonly int Order; static int made; public GpuMaterial() { Order = made++; }
    public MaterialBlock BlockFor(BlockLayout l) { foreach (var b in Blocks) if (ReferenceEquals(b.Layout, l)) return b; var n = new MaterialBlock { Layout = l, Bytes = new byte[l.Size] }; Blocks.Add(n); return n; }
}

/// <summary>Turns baked passes into linked programs and materials into GL state.</summary>
internal sealed class GpuPrograms
{
    readonly GlDevice device; readonly GpuTextures textures; readonly Dictionary<string, BlockLayout> layouts = new(); readonly Dictionary<ShaderData, GpuShader> shaders = new();
    public int Linked { get; private set; } public double LinkMilliseconds { get; private set; }
    /// <summary>Failures, one line each: shader, pass and the driver's words.</summary>
    public readonly List<string> Errors = new();
    Material errorMaterial;

    public GpuPrograms(GlDevice device, GpuTextures textures) { this.device = device; this.textures = textures; }

    public GpuShader For(ShaderData d) { if (!shaders.TryGetValue(d, out var s)) shaders[d] = s = new GpuShader(d); return s; }

    /// <summary>Magenta. Null when no shader pack is loaded.</summary>
    public Material Error
    {
        get { if (UnityEngine.Object.IsNull(errorMaterial)) { var s = Shader.Find("Hidden/PrairieStatic/Runner/Error"); if (UnityEngine.Object.IsNull(s)) return null; errorMaterial = new Material(s) { name = "Missing material", enableInstancing = true }; } return errorMaterial; }
    }

    public GpuMaterial For(Material m)
    {
        var g = (GpuMaterial)m.gpu; var data = m.shader.data; if (g == null || !ReferenceEquals(g.Shader.Data, data)) { m.gpu = g = new GpuMaterial { Shader = For(data), Programs = new PassProgram[data.Passes.Length * 2], States = new PassState[data.Passes.Length] }; }
        if (g.Keywords != m.keywords.Version || g.GlobalKeywords != Shader.GlobalKeywords.Version) { Array.Clear(g.Programs); g.Keywords = m.keywords.Version; g.GlobalKeywords = Shader.GlobalKeywords.Version; }
        if (g.StateVersion != m.sheet.Version) { Array.Clear(g.States); g.StateVersion = m.sheet.Version; } return g;
    }

    // ---- programs

    /// <summary>Null when the pass has no code: it failed to bake, and there is nothing sensible to draw in its place.</summary>
    public PassProgram Program(Material m, GpuMaterial g, int pass, bool instanced)
    {
        var p = g.Shader.Data.Passes[pass]; if (!p.Instanced) instanced = false; ref var slot = ref g.Programs[pass * 2 + (instanced ? 1 : 0)]; if (slot != null) return slot.Broken ? null : slot;
        if (p.Variants.Length == 0) { slot = Broken; return null; } int variant = 0, stride = 1;
        foreach (var line in p.Keywords)
        {
            int pick = 0; bool found = false; for (int i = 0; i < line.Options.Length && !found; i++) { string k = line.Options[i]; if (k.Length > 0 && (k == "INSTANCING_ON" ? instanced : m.keywords.Contains(k) || !line.Local && Shader.GlobalKeywords.Contains(k))) { pick = i; found = true; } }
            // Nothing enabled: the empty option, or the first one when every option has a name.
            if (!found) for (int i = 0; i < line.Options.Length; i++) if (line.Options[i].Length == 0) { pick = i; break; }
            variant += pick * stride; stride *= line.Options.Length;
        }
        slot = Link(g.Shader, pass, p.Variants[variant * 2], p.Variants[variant * 2 + 1], instanced); return slot.Broken ? null : slot;
    }
    static readonly PassProgram Broken = new PassProgram { Broken = true };

    public PassProgram Link(GpuShader s, int pass, int vertex, int fragment, bool instanced)
    {
        long key = (long)vertex << 32 | (uint)fragment; if (s.Linked.TryGetValue(key, out var done)) return done; var p = s.Data.Passes[pass]; string label = s.Data.Name + " / " + (p.Name.Length > 0 ? p.Name : "pass " + pass); var clock = System.Diagnostics.Stopwatch.StartNew();
        try { done = Build(s, label, s.Data.Stages[vertex], s.Data.Stages[fragment], instanced); Linked++; }
        catch (GlException e) { done = Broken; Errors.Add(e.Message); Debug.LogError(e.Message); }
        LinkMilliseconds += clock.Elapsed.TotalMilliseconds; s.Linked[key] = done; return done;
    }

    PassProgram Build(GpuShader s, string label, StageData vertex, StageData fragment, bool instanced)
    {
        var p = new PassProgram { Label = label, Attributes = vertex.Attributes, Instanced = instanced, Id = GlProgram.Link(device, label, vertex.Source, fragment.Source) }; if (GpuTextures.Labels) GlDevice.Label(0x82E2 /* PROGRAM */, p.Id, label);
        var blocks = new List<BlockLayout>(); var bindings = new List<int>(); int loose = (int)BlockKind.Loose;
        foreach (var stage in new[] { vertex, fragment })
            foreach (var b in stage.Blocks)
            {
                if (blocks.Exists(x => x.Name == b.Name)) continue; string key = BlockLayout.Signature(b); if (!layouts.TryGetValue(key, out var l)) layouts[key] = l = new BlockLayout(b, KindOf(b.Name)); CheckBuiltin(label, l);
                uint index = GlProgram.BlockIndex(p.Id, b.Name); if (index == Gl.INVALID_INDEX) continue; int binding = l.Kind == BlockKind.Loose ? loose++ : (int)l.Kind; if (binding >= GlDevice.MaxUniformBindings) throw new GlException(label + " uses too many uniform blocks."); Gl.glUniformBlockBinding(p.Id, index, (uint)binding); blocks.Add(l); bindings.Add(binding);
            }
        p.Blocks = blocks.ToArray(); p.Bindings = bindings.ToArray(); var samplers = new List<SamplerSlot>(); device.UseProgram(p.Id);
        foreach (var stage in new[] { vertex, fragment })
            foreach (var t in stage.Samplers)
            {
                if (samplers.Exists(x => x.Name == t.Name)) continue; int location = GlProgram.UniformLocation(p.Id, t.Name); if (location < 0) continue; if (samplers.Count >= GlDevice.MaxUnits - 1) throw new GlException(label + " uses too many textures.");
                Gl.glUniform1i(location, samplers.Count); samplers.Add(Describe(s, t));
            }
        p.Samplers = samplers.ToArray(); GlDevice.Check("setting up " + label); return p;
    }

    static BlockKind KindOf(string name) => name switch { "PsView" => BlockKind.View, "PsFrame" => BlockKind.Frame, "PsShadow" => BlockKind.Shadow, "UnityPerDraw" => BlockKind.Draw, "PsInstances" => BlockKind.Instances, "UnityPerMaterial" => BlockKind.Material, _ => BlockKind.Loose };
    static void CheckBuiltin(string label, BlockLayout l)
    {
        int size = l.Kind switch { BlockKind.View => 480, BlockKind.Frame => 96, BlockKind.Shadow => 432, BlockKind.Draw => 144, BlockKind.Instances => Drawer.MaxInstances * 48, _ => l.Size }; if (l.Size != size) throw new GlException(label + ": block " + l.Name + " has " + l.Size + " bytes where the pipeline writes " + size + ". Bake the shaders again.");
    }

    SamplerSlot Describe(GpuShader s, SamplerData t)
    {
        var slot = new SamplerSlot { Name = t.Name, Texture = PropertyIds.Get(t.Texture), SamplerTexture = -1, Dimension = t.Dimension, Shadow = t.Shadow, DefaultName = "" }; foreach (var p in s.Data.Properties) if (p.Name == t.Texture) slot.DefaultName = p.DefaultTexture;
        if (string.IsNullOrEmpty(t.Sampler)) { slot.Fetch = true; return slot; } string n = t.Sampler.StartsWith("sampler", StringComparison.Ordinal) ? t.Sampler.Substring(7) : t.Sampler;
        // sampler_X borrows the settings of texture X; any other name describes the state itself, as in sampler_LinearClamp.
        if (n == t.Texture) { slot.SamplerTexture = slot.Texture; return slot; } string low = n.ToLowerInvariant(); bool point = low.Contains("point"), trilinear = low.Contains("trilinear"), linear = low.Contains("linear");
        if (!point && !linear) { slot.SamplerTexture = PropertyIds.Get(n); return slot; }
        int aniso = 0, at = low.IndexOf("aniso", StringComparison.Ordinal); if (at >= 0) { int end = at + 5; while (end < low.Length && char.IsDigit(low[end])) aniso = aniso * 10 + low[end++] - '0'; }
        slot.Fixed = true; slot.Sampler = textures.Get(point ? FilterMode.Point : trilinear ? FilterMode.Trilinear : FilterMode.Bilinear, Axis(low, 'u'), Axis(low, 'v'), Axis(low, 'w'), aniso, t.Shadow); return slot;
    }
    /// <summary>Wrap mode of one axis in an inline sampler name: "clamp" for all, or "clampu_repeatv" for each.</summary>
    static TextureWrapMode Axis(string name, char axis)
    {
        TextureWrapMode all = TextureWrapMode.Repeat; foreach (var (word, mode) in Wraps) { int i = -1; while ((i = name.IndexOf(word, i + 1, StringComparison.Ordinal)) >= 0) { int e = i + word.Length; char next = e < name.Length ? name[e] : '_'; if (next == axis) return mode; if (next is not ('u' or 'v' or 'w')) all = mode; } } return all;
    }
    static readonly (string, TextureWrapMode)[] Wraps = { ("repeat", TextureWrapMode.Repeat), ("clamp", TextureWrapMode.Clamp), ("mirror", TextureWrapMode.Mirror), ("mirroronce", TextureWrapMode.MirrorOnce) };

    // ---- state

    public PassState State(Material m, GpuMaterial g, int pass)
    {
        ref var slot = ref g.States[pass]; if (slot != null) return slot; var shared = g.Shader.FixedState[pass]; if (shared != null) return slot = shared; bool varies = false; var made = Resolve(g.Shader.Data.Passes[pass].State, m.sheet, ref varies); if (!varies) g.Shader.FixedState[pass] = made; return slot = made;
    }
    static float Value(in StateValue v, PropertySheet s, ref bool varies) { if (v.Property == null) return v.Constant; varies = true; return s.GetFloat(PropertyIds.Get(v.Property)); }
    static PassState Resolve(StateData d, PropertySheet s, ref bool varies)
    {
        var r = new PassState { Cull = (int)Value(d.Cull, s, ref varies) switch { 0 => 0, 1 => Gl.FRONT, _ => Gl.BACK }, DepthWrite = Value(d.ZWrite, s, ref varies) != 0f, DepthFunc = Compare((int)Value(d.ZTest, s, ref varies)), AlphaToMask = Value(d.AlphaToMask, s, ref varies) != 0f, OffsetFactor = Value(d.OffsetFactor, s, ref varies), OffsetUnits = Value(d.OffsetUnits, s, ref varies) };
        r.Blend = new BlendState[d.Blend.Length]; for (int i = 0; i < r.Blend.Length; i++)
        {
            var b = d.Blend[i]; var o = new BlendState { Enabled = b.Enabled, Src = Factor(b.Source, s, ref varies), Dst = Factor(b.Destination, s, ref varies), SrcAlpha = Factor(b.SourceAlpha, s, ref varies), DstAlpha = Factor(b.DestinationAlpha, s, ref varies), Op = Operation(b.Op, s, ref varies), OpAlpha = Operation(b.OpAlpha, s, ref varies) };
            // Blending that changes nothing is switched off, which lets a tile renderer skip reading the target.
            if (o.Src == Gl.ONE && o.Dst == Gl.ZERO && o.SrcAlpha == Gl.ONE && o.DstAlpha == Gl.ZERO && o.Op == Gl.FUNC_ADD && o.OpAlpha == Gl.FUNC_ADD) o.Enabled = false; r.Blend[i] = o;
        }
        r.Mask = new int[d.ColorMask.Length]; for (int i = 0; i < r.Mask.Length; i++) r.Mask[i] = (int)Value(d.ColorMask[i], s, ref varies); return r;
    }
    /// <summary>Depth is reversed, so nearer means greater.</summary>
    static uint Compare(int f) => (CompareFunction)f switch { CompareFunction.Never => Gl.NEVER, CompareFunction.Less => Gl.GREATER, CompareFunction.Equal => Gl.EQUAL, CompareFunction.LessEqual => Gl.GEQUAL, CompareFunction.Greater => Gl.LESS, CompareFunction.NotEqual => Gl.NOTEQUAL, CompareFunction.GreaterEqual => Gl.LEQUAL, _ => Gl.ALWAYS };
    static uint Factor(in StateValue v, PropertySheet s, ref bool varies) => (BlendMode)(int)Value(v, s, ref varies) switch
    {
        BlendMode.Zero => Gl.ZERO, BlendMode.One => Gl.ONE, BlendMode.DstColor => Gl.DST_COLOR, BlendMode.SrcColor => Gl.SRC_COLOR, BlendMode.OneMinusDstColor => Gl.ONE_MINUS_DST_COLOR, BlendMode.SrcAlpha => Gl.SRC_ALPHA, BlendMode.OneMinusSrcColor => Gl.ONE_MINUS_SRC_COLOR,
        BlendMode.DstAlpha => Gl.DST_ALPHA, BlendMode.OneMinusDstAlpha => Gl.ONE_MINUS_DST_ALPHA, BlendMode.SrcAlphaSaturate => Gl.SRC_ALPHA_SATURATE, _ => Gl.ONE_MINUS_SRC_ALPHA
    };
    static uint Operation(in StateValue v, PropertySheet s, ref bool varies) => (BlendOp)(int)Value(v, s, ref varies) switch { BlendOp.Subtract => Gl.FUNC_SUBTRACT, BlendOp.ReverseSubtract => Gl.FUNC_REVERSE_SUBTRACT, BlendOp.Min => Gl.MIN, BlendOp.Max => Gl.MAX, _ => Gl.FUNC_ADD };

    /// <summary>Links every variant of every loaded shader, so that nothing has to be compiled during play. Returns how many are left when the time is up.</summary>
    public int Warm(double milliseconds)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); int left = 0;
        foreach (var shader in ShaderLibrary.All)
        {
            var d = shader.data; var s = For(d); for (int i = 0; i < d.Passes.Length; i++) { var p = d.Passes[i]; for (int v = 0; v < p.VariantCount; v++) { long key = (long)p.Variants[v * 2] << 32 | (uint)p.Variants[v * 2 + 1]; if (s.Linked.ContainsKey(key)) continue; if (clock.Elapsed.TotalMilliseconds > milliseconds) { left++; continue; } Link(s, i, p.Variants[v * 2], p.Variants[v * 2 + 1], IsInstanced(p, v)); } }
        }
        return left;
    }
    static bool IsInstanced(PassData p, int variant) { foreach (var l in p.Keywords) { string k = l.Options[variant % l.Options.Length]; if (k == "INSTANCING_ON") return true; variant /= l.Options.Length; } return false; }
}
