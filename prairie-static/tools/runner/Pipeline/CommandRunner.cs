using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Gles;
using UnityEngine;
using UnityEngine.Rendering;
using static PrairieStatic.Runner.Gles.Gl;
using Object = UnityEngine.Object;

namespace PrairieStatic.Runner;

/// <summary>Plays command buffers and keeps track of what is being drawn to.</summary>
internal sealed unsafe class CommandRunner
{
    readonly Drawer drawer; readonly GlDevice device; readonly GpuTextures textures;
    readonly Dictionary<int, RenderTexture> temporaries = new(); readonly PropertySheet blit = new(); Mesh quad; Material copy;
    static readonly int MainTex = Shader.PropertyToID("_MainTex"), MainTexSt = Shader.PropertyToID("_MainTex_ST"), Encode = Shader.PropertyToID("_Encode");

    /// <summary>What "camera target" means at the moment. Null colour is the window.</summary>
    public RenderTexture BaseColor, BaseDepth;
    /// <summary>The window's framebuffer and size, or 0 x 0 when there is none.</summary>
    public int WindowWidth, WindowHeight;

    // ---- current target
    readonly GpuTexture[] colors = new GpuTexture[4]; readonly RenderTexture[] owners = new RenderTexture[4]; int colorCount; GpuTexture depth; bool window; int mip, slice;
    public int Width { get; private set; }
    public int Height { get; private set; }

    public CommandRunner(Drawer drawer) { this.drawer = drawer; device = drawer.Device; textures = drawer.Textures; }

    struct Place { public RenderTexture Rt; public Texture Texture; public bool Window, DepthPart, None; }
    Place Resolve(in RenderTargetIdentifier id)
    {
        switch (id.Kind)
        {
            case BuiltinRenderTextureType.None: return new Place { None = true };
            case BuiltinRenderTextureType.CameraTarget: return BaseColor is null ? new Place { Window = true } : new Place { Rt = BaseColor, Texture = BaseColor };
            case BuiltinRenderTextureType.CurrentActive: return window ? new Place { Window = true } : colorCount > 0 ? new Place { Rt = owners[0], Texture = owners[0] } : new Place { None = true };
            case BuiltinRenderTextureType.Depth: return BaseDepth is null ? new Place { None = true } : new Place { Rt = BaseDepth, Texture = BaseDepth, DepthPart = true };
            case BuiltinRenderTextureType.PropertyName:
                if (temporaries.TryGetValue(id.NameId, out var temp)) return new Place { Rt = temp, Texture = temp, DepthPart = id.DepthPart }; var t = Shader.Globals.GetTexture(id.NameId); if (!Object.IsNull(t)) return new Place { Rt = t as RenderTexture, Texture = t, DepthPart = id.DepthPart };
                throw new InvalidOperationException("no temporary or global texture is called " + PropertyIds.Name(id.NameId));
            default: if (Object.IsNull(id.Texture)) throw new InvalidOperationException("the target texture was destroyed"); return new Place { Rt = id.Texture as RenderTexture, Texture = id.Texture, DepthPart = id.DepthPart };
        }
    }

    // ---- targets

    /// <summary>Binds a render texture with its own depth, or the window for null.</summary>
    public void Target(RenderTexture color, RenderTexture depthFrom = null, bool discard = false)
    {
        Leave(); if (color is null && depthFrom is null) { ToWindow(); return; } colorCount = 0; depth = null; mip = slice = 0; window = false; if (color is not null) AddColor(color, false); if (depthFrom is not null) depth = Depth(depthFrom); Bind(discard, discard);
    }
    void ToWindow()
    {
        window = true; colorCount = 0; depth = null; mip = slice = 0; Width = WindowWidth; Height = WindowHeight; device.BindFramebuffer(0); device.SetViewport(0, 0, Width, Height); device.DisableScissor();
    }
    GpuTexture Depth(RenderTexture rt) => textures.CreateTarget(rt).Depth;
    void AddColor(RenderTexture rt, bool depthPart)
    {
        var parts = textures.CreateTarget(rt); rt.lastUsedFrame = Time.frameCount; if (parts.Color == null || depthPart) { depth = parts.Depth; return; } owners[colorCount] = rt; colors[colorCount++] = parts.Color; if (depth == null) depth = parts.Depth;
    }
    void SetTarget(CommandBuffer b, in Command c)
    {
        Leave(); var loadColor = (RenderBufferLoadAction)c.D; var loadDepth = (RenderBufferLoadAction)c.E; colorCount = 0; depth = null; window = false; mip = slice = 0; bool toWindow = false;
        for (int i = 0; i < c.B; i++)
        {
            ref readonly var id = ref b.targets[c.A + i]; var p = Resolve(id); if (p.None) continue; if (p.Window) { toWindow = true; continue; } if (p.Rt is null) throw new InvalidOperationException("'" + p.Texture.name + "' is not a render texture"); mip = id.Mip; slice = id.Slice; AddColor(p.Rt, p.DepthPart);
        }
        if (toWindow) { ToWindow(); return; }
        if (c.C == 1) { ref readonly var id = ref b.targets[c.A + c.B]; var p = Resolve(id); depth = p.None || p.Window || p.Rt is null ? null : Depth(p.Rt); if (colorCount == 0) { mip = id.Mip; slice = id.Slice; } }
        if (colorCount == 0 && depth == null) throw new InvalidOperationException("the target has neither colour nor depth"); Bind(loadColor == RenderBufferLoadAction.DontCare, loadDepth == RenderBufferLoadAction.DontCare);
    }
    void Bind(bool discardColor, bool discardDepth)
    {
        device.BindFramebuffer(textures.Framebuffer(colors.AsSpan(0, colorCount), depth, mip, slice)); var first = colorCount > 0 ? colors[0] : depth; Width = Math.Max(1, first.Width >> mip); Height = Math.Max(1, first.Height >> mip); device.SetViewport(0, 0, Width, Height); device.DisableScissor();
        // Telling the driver that old contents are not needed saves a tile renderer from loading them.
        uint* list = stackalloc uint[5]; int n = 0; if (discardColor) for (int i = 0; i < colorCount; i++) list[n++] = COLOR_ATTACHMENT0 + (uint)i; if (discardDepth && depth != null) list[n++] = DEPTH_ATTACHMENT; if (n > 0) glInvalidateFramebuffer(FRAMEBUFFER, n, list);
    }
    /// <summary>Called when a target is left: builds its mips when it asked for that.</summary>
    void Leave() { for (int i = 0; i < colorCount; i++) { var o = owners[i]; if (o is not null && o.mips > 1 && mip == 0 && o.autoGenerateMips && !Object.IsNull(o)) GenerateMips(o); owners[i] = null; } colorCount = 0; }
    public void Finish() { Leave(); window = false; depth = null; }
    /// <summary>The depth buffer's contents are not needed any more.</summary>
    public void DiscardDepth() { if (depth == null) return; uint a = DEPTH_ATTACHMENT; glInvalidateFramebuffer(FRAMEBUFFER, 1, &a); }

    public void GenerateMips(RenderTexture rt)
    {
        var g = textures.CreateTarget(rt).Color; if (g == null || g.Levels < 2) return; device.BindForEdit(g.Target, g.Id); glGenerateMipmap(g.Target);
    }

    public void Clear(RTClearFlags flags, Color color, float farness)
    {
        Span<float> c = stackalloc float[4] { color.r, color.g, color.b, color.a }; device.Clear(window ? 1 : colorCount, c, (flags & RTClearFlags.Color) != 0, (flags & RTClearFlags.Depth) != 0 && depth != null, 1f - farness, false, 0);
    }

    // ---- playback

    /// <summary>Runs a buffer. Errors name the buffer and the call; the rest of the buffer is skipped.</summary>
    public void Run(CommandBuffer b)
    {
        int at = 0, groups = 0; try { for (; at < b.count; at++) Step(b, ref b.commands[at], ref groups); }
        catch (Exception e) when (e is InvalidOperationException or GlException or NotSupportedException) { throw new InvalidOperationException("Command buffer '" + b.name + "', command " + at + " (" + b.commands[at].Kind + "): " + e.Message, e); }
        finally
        {
            while (groups-- > 0) GlDevice.PopGroup(); foreach (var t in temporaries.Values) RenderTexture.ReleaseTemporary(t); temporaries.Clear(); drawer.InvertCulling = GL.invertCulling; drawer.Bias = drawer.SlopeBias = 0f; device.DisableScissor();
        }
    }

    void Step(CommandBuffer b, ref Command c, ref int groups)
    {
        switch (c.Kind)
        {
            case CommandKind.SetTarget: SetTarget(b, c); break;
            case CommandKind.Clear: Clear((RTClearFlags)c.A, c.Color, c.F0); break;
            case CommandKind.Viewport: device.SetViewport(Round(c.Rect.x), Round(c.Rect.y), Round(c.Rect.width), Round(c.Rect.height)); break;
            case CommandKind.Scissor: device.SetScissor(Round(c.Rect.x), Round(c.Rect.y), Round(c.Rect.width), Round(c.Rect.height)); break;
            case CommandKind.ScissorOff: device.DisableScissor(); break;
            case CommandKind.GetTemporary:
                {
                    if (temporaries.Remove(c.A, out var old)) RenderTexture.ReleaseTemporary(old); var d = c.Descriptor; if (d.width <= 0) d.width = Math.Max(1, Width / Math.Max(1, -d.width)); if (d.height <= 0) d.height = Math.Max(1, Height / Math.Max(1, -d.height));
                    var t = RenderTexture.GetTemporary(d); t.filterMode = (FilterMode)c.B; temporaries[c.A] = t; Shader.Globals.SetTexture(c.A, t); break;
                }
            case CommandKind.ReleaseTemporary: if (temporaries.Remove(c.A, out var done)) RenderTexture.ReleaseTemporary(done); break;
            case CommandKind.SetGlobal: Shader.Globals.Merge(c.Block); break;
            case CommandKind.SetGlobalTexture: { var p = Resolve(c.Source); Shader.Globals.SetTexture(c.A, p.Texture, c.B == 1 || p.DepthPart); break; }
            case CommandKind.KeywordOn: Shader.GlobalKeywords.Enable((string)c.Object0); break;
            case CommandKind.KeywordOff: Shader.GlobalKeywords.Disable((string)c.Object0); break;
            case CommandKind.MaterialKeywordOn: ((Material)c.Object1).keywords.Enable((string)c.Object0); break;
            case CommandKind.MaterialKeywordOff: ((Material)c.Object1).keywords.Disable((string)c.Object0); break;
            case CommandKind.ViewProjection: { var v = drawer.View; v.Set((c.A & 1) != 0 ? c.Matrix : v.V, (c.A & 2) != 0 ? c.Matrix2 : FromGpu(v.P)); if ((c.A & 1) != 0) v.CameraPosition = new Vector4(v.InverseV.m03, v.InverseV.m13, v.InverseV.m23, 0f); drawer.SetView(v); break; }
            case CommandKind.InvertCulling: drawer.InvertCulling = c.A != 0; break;
            case CommandKind.DepthBias: drawer.Bias = c.F0; drawer.SlopeBias = c.F1; break;
            case CommandKind.DrawMesh: { var m = (Material)c.Object1; for (int p = First(c.B), end = Last(c.B, m); p < end; p++) drawer.Mesh((Mesh)c.Object0, c.A, m, p, c.Block, c.Matrix); break; }
            case CommandKind.DrawMeshInstanced: { var m = (Material)c.Object1; for (int p = First(c.B), end = Last(c.B, m); p < end; p++) drawer.Instanced((Mesh)c.Object0, c.A, m, p, c.Block, b.matrices.AsSpan(c.C, c.D), default, false); break; }
            case CommandKind.DrawProcedural: { var m = (Material)c.Object1; for (int p = First(c.B), end = Last(c.B, m); p < end; p++) drawer.Procedural(m, p, c.Block, c.Matrix, (MeshTopology)c.A, c.C, c.D); break; }
            case CommandKind.DrawRenderer: { var m = (Material)c.Object1; for (int p = First(c.B), end = Last(c.B, m); p < end; p++) One((Renderer)c.Object0, c.A, m, p); break; }
            case CommandKind.Blit: Blit(c); break;
            case CommandKind.CopyTexture: Copy(c); break;
            case CommandKind.GenerateMips: { var p = Resolve(c.Source); if (p.Rt is not null) GenerateMips(p.Rt); break; }
            case CommandKind.SampleBegin: GlDevice.PushGroup((string)c.Object0); groups++; break;
            case CommandKind.SampleEnd: if (groups > 0) { GlDevice.PopGroup(); groups--; } break;
            // Whether a depth texture is compared or read raw follows from the sampler the shader uses.
            case CommandKind.DisableShadowCompare: break;
        }
    }
    static int Round(float v) => (int)MathF.Round(v);
    static int First(int pass) => pass < 0 ? 0 : pass;
    static int Last(int pass, Material m) => pass < 0 ? m.shader.data.Passes.Length : pass + 1;
    /// <summary>Back from the reversed 0..1 form to OpenGL's.</summary>
    static Matrix4x4 FromGpu(Matrix4x4 p) { p.m20 = p.m30 - 2f * p.m20; p.m21 = p.m31 - 2f * p.m21; p.m22 = p.m32 - 2f * p.m22; p.m23 = p.m33 - 2f * p.m23; return p; }

    /// <summary>Draws one submesh of a renderer. Skinned renderers use the pose of this frame.</summary>
    public void One(Renderer r, int submesh, Material m, int pass)
    {
        if (r is SkinnedMeshRenderer s) { if (Object.IsNull(s.sharedMesh)) return; var posed = Pose(s, out Matrix4x4 space); var o = drawer.Object(space, out bool mirrored); drawer.Mesh(s.sharedMesh, submesh, m, pass, r.BlockFor(submesh), o, mirrored, posed, false); }
        else if (r is MeshRenderer mr && mr.Mesh is { } mesh) drawer.Mesh(mesh, submesh, m, pass, r.BlockFor(submesh), r.go.tr.LocalToWorld);
    }

    sealed class SkinState { public long Frame = -1; public Drawer.Posed Posed; public Matrix4x4 Space; }
    /// <summary>Skins a renderer once per frame, however many passes draw it.</summary>
    public Drawer.Posed Pose(SkinnedMeshRenderer r, out Matrix4x4 space)
    {
        var s = (SkinState)r.gpu; if (s == null) r.gpu = s = new SkinState(); space = s.Space; if (s.Frame == drawer.Frame) return s.Posed; int n = r.sharedMesh.vertexCount; space = s.Space = r.SkinSpace; s.Frame = drawer.Frame;
        var p = drawer.Ring.Allocate(n * Skinning.PositionStride, 16); var f = drawer.Ring.Allocate(n * Skinning.FrameStride, 16); Skinning.Run(r, space, p.Data, f.Data); return s.Posed = new Drawer.Posed { Positions = p, Frames = f, Valid = true };
    }

    // ---- copies

    void Blit(in Command c)
    {
        var from = Resolve(c.Source); var to = Resolve(c.Target); if (from.Texture is null) throw new InvalidOperationException("the window cannot be a blit source"); if (to.Window) { Leave(); ToWindow(); } else if (to.Rt is null) throw new InvalidOperationException("'" + to.Texture?.name + "' is not a render texture"); else { Leave(); colorCount = 0; depth = null; window = false; mip = c.Target.Mip; slice = c.Target.Slice; AddColor(to.Rt, to.DepthPart); Bind(false, false); }
        blit.Clear(); blit.SetTexture(MainTex, from.Texture, from.DepthPart); blit.SetVector(MainTexSt, c.Vector); if (c.Object1 is not Material m) { CopyMaterialDraw(); return; }
        // As in Unity, a material blit draws a unit quad with positions and texture coordinates, seen by a camera that maps 0..1 to the target.
        var keep = drawer.View; var v = keep; v.Set(Matrix4x4.identity, Matrix4x4.Ortho(0f, 1f, 0f, 1f, -1f, 1f)); drawer.SetView(v); for (int p = First(c.B), end = Last(c.B, m); p < end; p++) drawer.Mesh(Quad, 0, m, p, blit, Matrix4x4.identity); drawer.SetView(keep);
    }
    void CopyMaterialDraw()
    {
        if (Object.IsNull(copy)) { var s = Shader.Find("Hidden/PrairieStatic/Runner/Blit") ?? throw new InvalidOperationException("the shader pack does not contain the runner's own shaders"); copy = new Material(s) { name = "Blit" }; } drawer.Procedural(copy, 0, blit, Matrix4x4.identity, MeshTopology.Triangles, 3, 1);
    }
    /// <summary>Copies a texture over the whole current target. encode applies the sRGB curve in the shader, for windows that cannot.</summary>
    public void Fill(Texture source, bool encode) { blit.Clear(); blit.SetTexture(MainTex, source); blit.SetVector(MainTexSt, new Vector4(1f, 1f, 0f, 0f)); blit.SetFloat(Encode, encode ? 1f : 0f); CopyMaterialDraw(); }
    Mesh Quad
    {
        get
        {
            if (!Object.IsNull(quad)) return quad; quad = new Mesh { name = "Blit quad", vertices = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, 0f, 0f) }, uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } }; return quad;
        }
    }

    void Copy(in Command c)
    {
        var from = Resolve(c.Source); var to = Resolve(c.Target); if (from.Texture is null || to.Texture is null) throw new InvalidOperationException("CopyTexture needs two textures"); var s = Part(from); var d = Part(to); int sm = c.Source.Mip, dm = c.Target.Mip, x = (int)c.Rect.x, y = (int)c.Rect.y, w = (int)c.Rect.width, h = (int)c.Rect.height;
        if (c.C == 1) { for (int m = 0; m < Math.Min(s.Levels, d.Levels); m++) Region(s, m, 0, 0, 0, d, m, 0, 0, 0, Math.Max(1, s.Width >> m), Math.Max(1, s.Height >> m), s.Target == TEXTURE_3D ? Math.Max(1, s.Depth >> m) : s.Depth); return; }
        if (w <= 0) { w = Math.Max(1, s.Width >> sm); h = Math.Max(1, s.Height >> sm); } Region(s, sm, x, y, Math.Max(0, c.Source.Slice), d, dm, c.A, c.B, Math.Max(0, c.Target.Slice), w, h, 1);
    }
    GpuTexture Part(in Place p) { if (p.Rt is not null) { var t = textures.CreateTarget(p.Rt); return p.DepthPart || t.Color == null ? t.Depth : t.Color; } return textures.For(p.Texture) ?? throw new InvalidOperationException("'" + p.Texture.name + "' has no pixels"); }
    static void Region(GpuTexture s, int sm, int sx, int sy, int sz, GpuTexture d, int dm, int dx, int dy, int dz, int w, int h, int n)
    {
        while (glGetError() != NO_ERROR) { } glCopyImageSubData(s.Id, s.Target, sm, sx, sy, sz, d.Id, d.Target, dm, dx, dy, dz, w, h, n); GlDevice.Check("CopyTexture from format 0x" + s.Internal.ToString("X") + " to 0x" + d.Internal.ToString("X"));
    }
    /// <summary>Copies a whole depth buffer into another one of the same size and format.</summary>
    public void CopyDepth(RenderTexture from, RenderTexture to) { var s = textures.CreateTarget(from).Depth; var d = textures.CreateTarget(to).Depth; glCopyImageSubData(s.Id, s.Target, 0, 0, 0, 0, d.Id, d.Target, 0, 0, 0, 0, s.Width, s.Height, 1); }
}
