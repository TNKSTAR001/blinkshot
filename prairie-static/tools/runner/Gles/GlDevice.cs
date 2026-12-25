using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static PrairieStatic.Runner.Gles.Gl;

namespace PrairieStatic.Runner.Gles;

/// <summary>Blending of one colour target. Factors and equations are GL enums.</summary>
public struct BlendState : IEquatable<BlendState>
{
    public bool Enabled; public uint Src, Dst, SrcAlpha, DstAlpha, Op, OpAlpha;
    public readonly bool Equals(BlendState o) => Enabled == o.Enabled && (!Enabled || Src == o.Src && Dst == o.Dst && SrcAlpha == o.SrcAlpha && DstAlpha == o.DstAlpha && Op == o.Op && OpAlpha == o.OpAlpha);
}

/// <summary>
/// The context's capabilities and a shadow of its state, so that repeated settings cost a comparison instead of a driver call. Code that calls GL
/// directly must be followed by <see cref="Invalidate"/>. Everything is single threaded and tied to the thread that owns the context.
/// </summary>
public sealed unsafe class GlDevice
{
    public const int MaxUnits = 32, MaxTargets = 4, MaxUniformBindings = 24;

    // ---- capabilities
    public string Vendor { get; } public string Renderer { get; } public string Version { get; }
    readonly HashSet<string> extensions = new();
    public int MaxTextureSize { get; } public int UniformAlignment { get; } public int MaxUniformBlock { get; } public int MaxSamples { get; } public float MaxAnisotropy { get; } public int MaxFragmentTextures { get; }
    /// <summary>Depth runs from 1 at the near plane to 0 far away in the 0..1 range (EXT_clip_control). Without it, vertex shaders remap z; see GlProgram.</summary>
    public bool ClipControl { get; } public bool BufferStorage { get; } public bool HalfFloatTargets { get; } public bool FloatTargets { get; } public bool Norm16 { get; } public bool TimerQueries { get; } public bool ProgramBinaries { get; }
    public bool Has(string extension) => extensions.Contains(extension);
    readonly delegate* unmanaged<uint, nint, void*, uint, void> bufferStorage; readonly delegate* unmanaged<uint, uint, void> clipControl;

    // ---- shadow state
    uint program, vao, drawFbo, readFbo; readonly uint[] unitTexture = new uint[MaxUnits], unitSampler = new uint[MaxUnits]; int activeUnit; readonly (uint Buffer, nint Offset, nint Size)[] uniform = new (uint, nint, nint)[MaxUniformBindings];
    int cull, frontFace; bool depthWrite, scissorOn, polygonOffsetOn, alphaToCoverage; uint depthFunc; float offsetFactor, offsetUnits; readonly BlendState[] blend = new BlendState[MaxTargets]; bool blendUniform; readonly byte[] colorMask = new byte[MaxTargets]; bool maskUniform; int vx, vy, vw, vh, sx, sy, sw, sh;
    /// <summary>Counters since the last <see cref="ResetCounters"/>.</summary>
    public int DrawCalls, ProgramSwitches, TextureBinds; public long Triangles;
    public void ResetCounters() { DrawCalls = ProgramSwitches = TextureBinds = 0; Triangles = 0; }

    public GlDevice(bool debug)
    {
        Vendor = Text.From(glGetString(VENDOR)); Renderer = Text.From(glGetString(RENDERER)); Version = Text.From(glGetString(VERSION)); if (Version.Length == 0) throw new GlException("No OpenGL ES context is current on this thread.");
        if (!Version.Contains("ES 3.2") && !Version.Contains("ES 4")) throw new GlException("OpenGL ES 3.2 is required, this device has: " + Version); int n = Int(NUM_EXTENSIONS); for (uint i = 0; i < n; i++) extensions.Add(Text.From(glGetStringi(EXTENSIONS, i)));
        MaxTextureSize = Int(MAX_TEXTURE_SIZE); UniformAlignment = Math.Max(16, Int(UNIFORM_BUFFER_OFFSET_ALIGNMENT)); MaxUniformBlock = Int(MAX_UNIFORM_BLOCK_SIZE); MaxSamples = Int(MAX_SAMPLES); MaxFragmentTextures = Int(MAX_TEXTURE_IMAGE_UNITS); if (Has("GL_EXT_texture_filter_anisotropic")) { float a; glGetFloatv(MAX_TEXTURE_MAX_ANISOTROPY, &a); MaxAnisotropy = a; } else MaxAnisotropy = 1f;
        clipControl = (delegate* unmanaged<uint, uint, void>)(Has("GL_EXT_clip_control") ? Egl.Proc("glClipControlEXT") : 0); ClipControl = clipControl != null; bufferStorage = (delegate* unmanaged<uint, nint, void*, uint, void>)(Has("GL_EXT_buffer_storage") ? Egl.Proc("glBufferStorageEXT") : 0); BufferStorage = bufferStorage != null;
        HalfFloatTargets = Has("GL_EXT_color_buffer_half_float") || Has("GL_EXT_color_buffer_float"); FloatTargets = Has("GL_EXT_color_buffer_float"); Norm16 = Has("GL_EXT_texture_norm16"); TimerQueries = Has("GL_EXT_disjoint_timer_query"); ProgramBinaries = Int(NUM_PROGRAM_BINARY_FORMATS) > 0;
        if (debug) EnableDebugOutput(); Invalidate();
    }
    static int Int(uint name) { int v = 0; glGetIntegerv(name, &v); return v; }

    /// <summary>Puts every cached setting back into a known state, for use after foreign GL code or a context change.</summary>
    public void Invalidate()
    {
        program = uint.MaxValue; vao = uint.MaxValue; drawFbo = readFbo = uint.MaxValue; Array.Fill(unitTexture, uint.MaxValue); Array.Fill(unitSampler, uint.MaxValue); activeUnit = -1; Array.Clear(uniform); glDisable(DITHER); glDisable(STENCIL_TEST); glPixelStorei(UNPACK_ALIGNMENT, 1); glPixelStorei(PACK_ALIGNMENT, 1); glPixelStorei(UNPACK_ROW_LENGTH, 0); glBindBuffer(PIXEL_UNPACK_BUFFER, 0); glBindBuffer(PIXEL_PACK_BUFFER, 0);
        // The depth test stays enabled: writing depth needs it, and "off" is the comparison ALWAYS.
        glEnable(DEPTH_TEST); cull = -1; frontFace = -1; glDepthMask(1); depthWrite = true; depthFunc = 0; glDisable(SCISSOR_TEST); scissorOn = false; glDisable(POLYGON_OFFSET_FILL); polygonOffsetOn = false; offsetFactor = offsetUnits = float.NaN; glDisable(SAMPLE_ALPHA_TO_COVERAGE); alphaToCoverage = false; glDisable(BLEND); Array.Clear(blend); blendUniform = true; glColorMask(1, 1, 1, 1); Array.Fill(colorMask, (byte)15); maskUniform = true; vw = vh = sw = sh = -1;
        if (clipControl != null) clipControl(0x8CA1 /* LOWER_LEFT */, 0x935F /* ZERO_TO_ONE */);
    }

    // ---- setters

    public void UseProgram(uint id) { if (program == id) return; program = id; ProgramSwitches++; glUseProgram(id); }
    public void BindVertexArray(uint id) { if (vao == id) return; vao = id; glBindVertexArray(id); }
    public void BindFramebuffer(uint id) { if (drawFbo == id && readFbo == id) return; drawFbo = readFbo = id; glBindFramebuffer(FRAMEBUFFER, id); }
    public void BindDrawFramebuffer(uint id) { if (drawFbo == id) return; drawFbo = id; glBindFramebuffer(DRAW_FRAMEBUFFER, id); }
    public void BindReadFramebuffer(uint id) { if (readFbo == id) return; readFbo = id; glBindFramebuffer(READ_FRAMEBUFFER, id); }
    void Activate(int unit) { if (activeUnit == unit) return; activeUnit = unit; glActiveTexture(TEXTURE0 + (uint)unit); }
    /// <summary>One texture is expected per unit; a program never mixes targets on a unit.</summary>
    public void BindTexture(int unit, uint target, uint id, uint sampler)
    {
        if (unitTexture[unit] != id) { Activate(unit); glBindTexture(target, id); unitTexture[unit] = id; TextureBinds++; } if (unitSampler[unit] != sampler) { glBindSampler((uint)unit, sampler); unitSampler[unit] = sampler; }
    }
    /// <summary>Binds for upload or parameter changes on a unit no program samples from.</summary>
    public void BindForEdit(uint target, uint id) { Activate(MaxUnits - 1); glBindTexture(target, id); unitTexture[MaxUnits - 1] = id; }
    /// <summary>GL drops deleted textures from all units, so their ids may come back meaning something else.</summary>
    public void ForgetTexture(uint id) { for (int i = 0; i < MaxUnits; i++) if (unitTexture[i] == id) unitTexture[i] = uint.MaxValue; }
    public void ForgetVertexArray(uint id) { if (vao == id) vao = uint.MaxValue; }
    public void ForgetFramebuffer(uint id) { if (drawFbo == id) drawFbo = uint.MaxValue; if (readFbo == id) readFbo = uint.MaxValue; }
    public void ForgetProgram(uint id) { if (program == id) program = uint.MaxValue; }
    public void ForgetBuffer(uint id) { for (int i = 0; i < uniform.Length; i++) if (uniform[i].Buffer == id) uniform[i] = default; }
    public void BindUniform(int binding, uint buffer, nint offset, nint size)
    {
        ref var u = ref uniform[binding]; if (u.Buffer == buffer && u.Offset == offset && u.Size == size) return; u = (buffer, offset, size); glBindBufferRange(UNIFORM_BUFFER, (uint)binding, buffer, offset, size);
    }
    /// <summary>0 draws both sides, otherwise the GL face to drop. Front faces are clockwise as in Unity unless mirrored.</summary>
    public void SetCull(uint face, bool mirrored)
    {
        if (cull != (int)face) { if (face == 0) glDisable(CULL_FACE); else { if (cull <= 0) glEnable(CULL_FACE); glCullFace(face); } cull = (int)face; } int f = (int)(mirrored ? CCW : CW); if (frontFace != f) { frontFace = f; glFrontFace((uint)f); }
    }
    public void SetDepth(uint func, bool write) { if (depthFunc != func) { depthFunc = func; glDepthFunc(func); } if (depthWrite != write) { depthWrite = write; glDepthMask(write ? (byte)1 : (byte)0); } }
    /// <summary>Raw glPolygonOffset values: the caller has already turned them round for reversed depth.</summary>
    public void SetPolygonOffset(float factor, float units)
    {
        bool on = factor != 0f || units != 0f; if (polygonOffsetOn != on) { polygonOffsetOn = on; if (on) glEnable(POLYGON_OFFSET_FILL); else glDisable(POLYGON_OFFSET_FILL); } if (on && (offsetFactor != factor || offsetUnits != units)) { offsetFactor = factor; offsetUnits = units; glPolygonOffset(factor, units); }
    }
    public void SetAlphaToCoverage(bool on) { if (alphaToCoverage == on) return; alphaToCoverage = on; if (on) glEnable(SAMPLE_ALPHA_TO_COVERAGE); else glDisable(SAMPLE_ALPHA_TO_COVERAGE); }
    public void SetBlend(in BlendState s)
    {
        if (blendUniform && blend[0].Equals(s)) return; if (!blendUniform || blend[0].Enabled != s.Enabled) { if (s.Enabled) glEnable(BLEND); else glDisable(BLEND); } if (s.Enabled) { glBlendFuncSeparate(s.Src, s.Dst, s.SrcAlpha, s.DstAlpha); glBlendEquationSeparate(s.Op, s.OpAlpha); } Array.Fill(blend, s); blendUniform = true;
    }
    public void SetBlend(ReadOnlySpan<BlendState> each)
    {
        for (int i = 0; i < Math.Min(each.Length, MaxTargets); i++)
        {
            if (blend[i].Equals(each[i])) continue; var s = each[i]; if (s.Enabled) { glEnablei(BLEND, (uint)i); glBlendFuncSeparatei((uint)i, s.Src, s.Dst, s.SrcAlpha, s.DstAlpha); glBlendEquationSeparatei((uint)i, s.Op, s.OpAlpha); } else glDisablei(BLEND, (uint)i); blend[i] = s; blendUniform = false;
        }
    }
    /// <summary>Bits: 8 red, 4 green, 2 blue, 1 alpha.</summary>
    public void SetColorMask(int mask) { if (maskUniform && colorMask[0] == mask) return; glColorMask(Bit(mask, 8), Bit(mask, 4), Bit(mask, 2), Bit(mask, 1)); Array.Fill(colorMask, (byte)mask); maskUniform = true; }
    public void SetColorMask(ReadOnlySpan<int> each) { for (int i = 0; i < Math.Min(each.Length, MaxTargets); i++) if (colorMask[i] != each[i]) { int m = each[i]; glColorMaski((uint)i, Bit(m, 8), Bit(m, 4), Bit(m, 2), Bit(m, 1)); colorMask[i] = (byte)m; maskUniform = false; } }
    static byte Bit(int mask, int bit) => (mask & bit) != 0 ? (byte)1 : (byte)0;
    public void SetViewport(int x, int y, int w, int h) { if (vx == x && vy == y && vw == w && vh == h) return; vx = x; vy = y; vw = w; vh = h; glViewport(x, y, w, h); }
    public void SetScissor(int x, int y, int w, int h) { if (!scissorOn) { scissorOn = true; glEnable(SCISSOR_TEST); } if (sx == x && sy == y && sw == w && sh == h) return; sx = x; sy = y; sw = w; sh = h; glScissor(x, y, w, h); }
    public void DisableScissor() { if (!scissorOn) return; scissorOn = false; glDisable(SCISSOR_TEST); }

    /// <summary>Clears what is bound. Masks are opened first, since they apply to clears too.</summary>
    public void Clear(int colorTargets, ReadOnlySpan<float> color, bool clearColor, bool clearDepth, float depth, bool clearStencil, int stencil)
    {
        if (clearColor) { SetColorMask(15); fixed (float* c = color) for (int i = 0; i < colorTargets; i++) glClearBufferfv(COLOR, i, c); }
        if (clearDepth) { SetDepth(depthFunc == 0 ? ALWAYS : depthFunc, true); if (clearStencil) glClearBufferfi(DEPTH_STENCIL, 0, depth, stencil); else glClearBufferfv(DEPTH, 0, &depth); } else if (clearStencil) glClearBufferiv(STENCIL, 0, &stencil);
    }

    /// <summary>Immutable storage mapped for the life of the buffer. Null when the extension is missing.</summary>
    internal byte* CreatePersistent(uint target, nint size, out uint id)
    {
        uint b; glGenBuffers(1, &b); id = b; glBindBuffer(target, b); if (bufferStorage == null) { glBufferData(target, size, null, STREAM_DRAW); return null; }
        const uint Access = MAP_WRITE_BIT | MAP_PERSISTENT_BIT | MAP_COHERENT_BIT; bufferStorage(target, size, null, Access); return (byte*)glMapBufferRange(target, 0, size, Access);
    }

    // ---- errors

    /// <summary>Throws with all pending errors. Costly on some drivers: call it at frame boundaries and after resource creation only.</summary>
    public static void Check(string where)
    {
        uint e = glGetError(); if (e == NO_ERROR) return; string s = Name(e); for (int i = 0; i < 8 && (e = glGetError()) != NO_ERROR; i++) s += ", " + Name(e); throw new GlException("OpenGL error in " + where + ": " + s);
    }
    static string Name(uint e) => e switch { INVALID_ENUM => "INVALID_ENUM", INVALID_VALUE => "INVALID_VALUE", INVALID_OPERATION => "INVALID_OPERATION", OUT_OF_MEMORY => "OUT_OF_MEMORY", INVALID_FRAMEBUFFER_OPERATION => "INVALID_FRAMEBUFFER_OPERATION", 0x0507 => "CONTEXT_LOST", _ => "0x" + e.ToString("X4") };

    /// <summary>Receives driver messages when the context was made with debug output. The bool is true for errors.</summary>
    public static Action<string, bool> DebugMessage;
    void EnableDebugOutput()
    {
        glEnable(DEBUG_OUTPUT); glEnable(DEBUG_OUTPUT_SYNCHRONOUS); glDebugMessageCallback(&OnDebug, null); glDebugMessageControl(DONT_CARE, DONT_CARE, DEBUG_SEVERITY_NOTIFICATION, 0, null, 0);
        // Mesa and others report ordinary recompiles as performance notes.
        glDebugMessageControl(DONT_CARE, DEBUG_TYPE_PERFORMANCE, DONT_CARE, 0, null, 0);
    }
    [UnmanagedCallersOnly]
    static void OnDebug(uint source, uint type, uint id, uint severity, int length, byte* message, void* user)
    {
        try { DebugMessage?.Invoke(length >= 0 ? System.Text.Encoding.UTF8.GetString(message, length) : Text.From(message), type == DEBUG_TYPE_ERROR || type == DEBUG_TYPE_UNDEFINED_BEHAVIOR); } catch { /* must not throw into the driver */ }
    }
    /// <summary>Names a section for driver messages and frame debuggers. Pair with <see cref="PopGroup"/>.</summary>
    public static void PushGroup(string name) { fixed (byte* p = Text.Bytes(name)) glPushDebugGroup(DEBUG_SOURCE_APPLICATION, 0, -1, p); }
    public static void PopGroup() => glPopDebugGroup();
    public static void Label(uint kind, uint id, string name) { fixed (byte* p = Text.Bytes(name)) glObjectLabel(kind, id, -1, p); }
}
