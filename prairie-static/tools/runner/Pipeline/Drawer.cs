using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PrairieStatic.Runner.Gles;
using UnityEngine;
using UnityEngine.Rendering;
using static PrairieStatic.Runner.Gles.Gl;
using Object = UnityEngine.Object;

namespace PrairieStatic.Runner;

/// <summary>Contents of PsView in PsRunnerCompat.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ViewBlock
{
    public Matrix4x4 V, InverseV, P, InverseP, VP, InverseVP; public Vector4 Screen, ScaledScreen, Projection, ZBuffer, Ortho, CameraPosition;

    /// <param name="projection">In OpenGL convention, as Camera.projectionMatrix.</param>
    public static ViewBlock Make(in Matrix4x4 view, in Matrix4x4 projection, Vector3 position, float near, float far, Vector4 ortho, int width, int height, int scaledWidth, int scaledHeight)
    {
        var b = new ViewBlock { CameraPosition = position, Screen = new Vector4(width, height, 1f + 1f / width, 1f + 1f / height), ScaledScreen = new Vector4(scaledWidth, scaledHeight, 1f + 1f / scaledWidth, 1f + 1f / scaledHeight), Projection = new Vector4(1f, near, far, 1f / far), Ortho = ortho };
        float x = far / near - 1f; b.ZBuffer = new Vector4(x, 1f, x / far, 1f / far); b.Set(view, projection); return b;
    }
    public void Set(in Matrix4x4 view, in Matrix4x4 projection) { V = view; InverseV = view.inverse; P = GL.GetGPUProjectionMatrix(projection, true); InverseP = P.inverse; VP = P * V; InverseVP = InverseV * InverseP; }
}
/// <summary>Contents of PsFrame.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FrameBlock { public Vector4 Time, SinTime, CosTime, DeltaTime, LightPosition, LightColor; }
/// <summary>Contents of UnityPerDraw.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DrawBlock { public Matrix4x4 ObjectToWorld, WorldToObject; public Vector4 Params; }

/// <summary>Binds everything a draw needs and issues it. State that did not change costs a comparison.</summary>
internal sealed unsafe class Drawer
{
    /// <summary>Instances per draw call: three rows each in a 16 KB uniform block. Must match PsRunnerCompat.hlsl.</summary>
    public const int MaxInstances = 340;

    public readonly GlDevice Device; public readonly RingBuffer Ring; public readonly GpuTextures Textures; public readonly GpuMeshes Meshes; public readonly GpuPrograms Programs;
    /// <summary>Names of uniforms that no material, block or global had set when they were needed. Null unless diagnostics are on.</summary>
    public HashSet<string> Missing; public bool Diagnose; readonly HashSet<string> said = new();
    readonly PropertySheet globals = Shader.Globals; readonly int align; long frame = 1;

    Slice view, frameData, shadow; public ViewBlock View;
    /// <summary>Added to every draw: positive values push away from the camera. Used while shadow maps are drawn.</summary>
    public float Bias, SlopeBias; public bool InvertCulling;

    PassProgram lastProgram; Material lastMaterial; PropertySheet lastBlock; int lastSheet, lastGlobals; long lastFrame;

    public Drawer(GlDevice device)
    {
        Device = device; Ring = new RingBuffer(device, 1 << 20); Textures = new GpuTextures(device); Meshes = new GpuMeshes(device); Programs = new GpuPrograms(device, Textures); align = device.UniformAlignment;
        GpuTextures.Labels = false;
    }

    /// <summary>Closes the frame: everything handed out by the ring is gone afterwards.</summary>
    public void EndFrame(int maxQueued) { Ring.EndFrame(maxQueued); frame++; view = frameData = shadow = default; lastProgram = null; Missing?.Clear(); }
    public void ForgetBindings() => lastProgram = null;
    public long Frame => frame;

    // ---- shared blocks

    Slice Put<T>(in T value) where T : unmanaged { var s = Ring.Allocate(sizeof(T), align); *(T*)s.Data = value; return s; }
    public void SetView(in ViewBlock v) { View = v; view = Put(v); }
    public void SetFrame(in FrameBlock f) => frameData = Put(f);
    public void SetShadow(in ShadowBlock s) => shadow = Put(s);
    /// <summary>Work outside a camera still finds valid blocks: identity matrices, the last light and no shadows.</summary>
    void EnsureBlocks()
    {
        if (view.Buffer == 0) SetView(ViewBlock.Make(Matrix4x4.identity, Matrix4x4.identity, Vector3.zero, 0.3f, 1000f, new Vector4(1f, 1f, 0f, 1f), Math.Max(1, UnityEngine.Screen.width), Math.Max(1, UnityEngine.Screen.height), Math.Max(1, UnityEngine.Screen.width), Math.Max(1, UnityEngine.Screen.height)));
        if (frameData.Buffer == 0) SetFrame(FrameData()); if (shadow.Buffer == 0) SetShadow(default);
    }
    public static FrameBlock FrameData()
    {
        float t = Time.time, dt = Time.deltaTime, smooth = Time.smoothDeltaTime; Light sun = MainLight(); var b = new FrameBlock
        {
            Time = new Vector4(t / 20f, t, t * 2f, t * 3f), SinTime = new Vector4(MathF.Sin(t / 8f), MathF.Sin(t / 4f), MathF.Sin(t / 2f), MathF.Sin(t)), CosTime = new Vector4(MathF.Cos(t / 8f), MathF.Cos(t / 4f), MathF.Cos(t / 2f), MathF.Cos(t)),
            DeltaTime = new Vector4(dt, dt > 0f ? 1f / dt : 0f, smooth, smooth > 0f ? 1f / smooth : 0f), LightPosition = new Vector4(0f, 1f, 0f, 0f)
        };
        if (sun != null) { Vector3 f = -sun.transform.forward; Color c = sun.color.linear * sun.intensity; b.LightPosition = new Vector4(f.x, f.y, f.z, 0f); b.LightColor = new Vector4(c.r, c.g, c.b, 1f); }
        return b;
    }
    /// <summary>The brightest directional light, or null.</summary>
    public static Light MainLight() { Light best = null; foreach (var l in Light.Live) if (l.type == LightType.Directional && l.intensity > 0f && (best == null || l.intensity * l.color.grayscale > best.intensity * best.color.grayscale)) best = l; return best; }

    // ---- per object

    public Slice Object(in Matrix4x4 m, out bool mirrored)
    {
        mirrored = m.determinant < 0f; Matrix4x4 inverse = m.inverse; var s = Ring.Allocate(sizeof(DrawBlock), align); var d = (DrawBlock*)s.Data; d->ObjectToWorld = m; d->WorldToObject = inverse; d->Params = new Vector4(0f, 0f, 0f, mirrored ? -1f : 1f); return s;
    }

    // ---- material side

    void Bind(int binding, in Slice s, int size) => Device.BindUniform(binding, s.Buffer, s.Offset, size);

    /// <summary>Program, state, blocks and textures of a pass. Null when there is nothing to draw with.</summary>
    PassProgram Begin(Material m, int pass, PropertySheet block, bool instanced, bool mirrored, bool twoSided)
    {
        if (Object_IsNull(m) || (uint)pass >= (uint)m.shader.data.Passes.Length) return null; var g = Programs.For(m); var p = Programs.Program(m, g, pass, instanced); if (p == null) return null; EnsureBlocks(); Device.UseProgram(p.Id); var s = Programs.State(m, g, pass);
        Device.SetCull(twoSided ? 0 : s.Cull, mirrored != InvertCulling); Device.SetDepth(s.DepthFunc, s.DepthWrite); Device.SetPolygonOffset(-(s.OffsetFactor + SlopeBias), -(s.OffsetUnits + Bias)); Device.SetAlphaToCoverage(s.AlphaToMask);
        if (s.Blend.Length == 1) Device.SetBlend(s.Blend[0]); else Device.SetBlend(s.Blend.AsSpan()); if (s.Mask.Length == 1) Device.SetColorMask(s.Mask[0]); else Device.SetColorMask(s.Mask.AsSpan());
        for (int i = 0; i < p.Blocks.Length; i++)
        {
            var l = p.Blocks[i]; int at = p.Bindings[i];
            switch (l.Kind)
            {
                case BlockKind.View: Bind(at, view, l.Size); break; case BlockKind.Frame: Bind(at, frameData, l.Size); break; case BlockKind.Shadow: Bind(at, shadow, l.Size); break;
                case BlockKind.Material: case BlockKind.Loose: Bind(at, Values(l, m, g, block), l.Size); break;
            }
        }
        if (p != lastProgram || !ReferenceEquals(m, lastMaterial) || block != null || lastBlock != null || lastSheet != m.sheet.Version || lastGlobals != globals.Version || lastFrame != frame)
        {
            BindTextures(p, m, block); lastProgram = p; lastMaterial = m; lastBlock = block; lastSheet = m.sheet.Version; lastGlobals = globals.Version; lastFrame = frame;
        }
        return p;
    }
    static bool Object_IsNull(Object o) => Object.IsNull(o);

    /// <summary>A filled block. Blocks that depend on the material alone, or on globals alone, are written once per frame and version.</summary>
    Slice Values(BlockLayout l, Material m, GpuMaterial g, PropertySheet block)
    {
        if (block != null && l.Touches(block)) { var own = Ring.Allocate(l.Size, align); l.Fill(own.Data, block, m.sheet, globals, Missing); return own; }
        var b = g.BlockFor(l); int version = m.sheet.Version; if (l.Kind == BlockKind.Loose && b.TouchVersion != version) { b.Touches = l.Touches(m.sheet); b.TouchVersion = version; }
        if (l.Kind == BlockKind.Loose && !b.Touches)
        {
            if (l.Frame == frame && l.Globals == globals.Version) return l.Slice; l.Slice = Ring.Allocate(l.Size, align); l.Fill(l.Slice.Data, null, null, globals, Missing); l.Frame = frame; l.Globals = globals.Version; return l.Slice;
        }
        bool fresh = b.Version == version && !l.HasTexelSize && (!b.UsesGlobals || b.Globals == globals.Version); if (fresh && b.Frame == frame) return b.Slice;
        if (!fresh) { fixed (byte* p = b.Bytes) b.UsesGlobals = l.Fill(p, null, m.sheet, globals, Missing); if (l.HasTexelSize && b.Version == version && b.Frame == frame && b.Bytes.AsSpan().SequenceEqual(new ReadOnlySpan<byte>(b.Slice.Data, l.Size))) return b.Slice; b.Version = version; b.Globals = globals.Version; }
        b.Slice = Ring.Allocate(l.Size, align); b.Bytes.CopyTo(new Span<byte>(b.Slice.Data, l.Size)); b.Frame = frame; return b.Slice;
    }

    void BindTextures(PassProgram p, Material m, PropertySheet block)
    {
        for (int u = 0; u < p.Samplers.Length; u++)
        {
            ref readonly var slot = ref p.Samplers[u]; Texture t = null; bool depthPart = false; if (BlockLayout.Lookup(slot.Texture, block, m.sheet, globals, out var sheet, out int i) && sheet.At(i).Kind == PropertyKind.Texture) { t = sheet.TextureAt(i); depthPart = sheet.At(i).Count == 1; if (Object.IsNull(t)) t = null; } else Missing?.Add(PropertyIds.Name(slot.Texture));
            var g = t == null ? null : Textures.For(t); if (depthPart && t is RenderTexture rt && rt.gpuTarget is GpuTargetParts parts && parts.Depth != null) g = parts.Depth;
            if (g != null && g.Target != TargetFor(slot.Dimension)) { Say(p.Label + ": texture '" + t.name + "' for " + PropertyIds.Name(slot.Texture) + " is " + t.dim + " but the shader declares " + slot.Dimension + "."); g = null; }
            if (slot.Shadow) { if (g == null || !g.IsDepth) g = Textures.NoShadow; Device.BindTexture(u, g.Target, g.Id, Textures.ShadowSampler); continue; }
            if (g == null) { g = Textures.Default(slot.DefaultName, slot.Dimension); t = null; } uint s;
            if (g.IsDepth || slot.Fetch) s = Textures.FetchSampler; else if (slot.Fixed) s = g.Filterable ? slot.Sampler : Textures.FetchSampler;
            else
            {
                Texture settings = slot.SamplerTexture == slot.Texture ? t : BlockLayout.Lookup(slot.SamplerTexture, block, m.sheet, globals, out sheet, out i) && sheet.At(i).Kind == PropertyKind.Texture && !Object.IsNull(sheet.TextureAt(i)) ? sheet.TextureAt(i) : t;
                s = settings == null ? Textures.FetchSampler : Textures.Own(settings, ReferenceEquals(settings, t) ? g : Textures.For(settings) ?? g, false);
            }
            Device.BindTexture(u, g.Target, g.Id, s);
        }
    }
    static uint TargetFor(TextureDimension d) => d switch { TextureDimension.Tex3D => TEXTURE_3D, TextureDimension.Tex2DArray => TEXTURE_2D_ARRAY, TextureDimension.Cube => TEXTURE_CUBE_MAP, _ => TEXTURE_2D };
    void Say(string text) { if (said.Add(text)) Debug.LogWarning(text); }

    // ---- draws

    /// <summary>Vertices of a skinned renderer as posed for this frame.</summary>
    public struct Posed { public Slice Positions, Frames; public bool Valid; }

    public void Mesh(Mesh mesh, int submesh, Material m, int pass, PropertySheet block, in Matrix4x4 matrix) { var o = Object(matrix, out bool mirrored); Mesh(mesh, submesh, m, pass, block, o, mirrored, default, false); }

    public void Mesh(Mesh mesh, int submesh, Material m, int pass, PropertySheet block, in Slice obj, bool mirrored, in Posed posed, bool twoSided)
    {
        if (mesh.vertexCount == 0 || (uint)submesh >= (uint)mesh.subMeshCount) return; var p = Begin(m, pass, block, false, mirrored, twoSided); if (p == null) return; Bind((int)BlockKind.Draw, obj, sizeof(DrawBlock));
        var g = Meshes.For(mesh); CheckAttributes(p, g, mesh); if (posed.Valid) Meshes.BindSkinned(g, posed.Positions, posed.Frames); else Meshes.Bind(g); Elements(g, mesh.GetSubMesh(submesh), 0);
    }

    /// <summary>Any number of instances. With planes, those outside are left out, unless the block has arrays that are indexed by instance.</summary>
    public void Instanced(Mesh mesh, int submesh, Material m, int pass, PropertySheet block, ReadOnlySpan<Matrix4x4> all, ReadOnlySpan<Plane> planes, bool twoSided)
    {
        if (all.Length == 0 || mesh.vertexCount == 0 || (uint)submesh >= (uint)mesh.subMeshCount || (uint)pass >= (uint)m.shader.data.Passes.Length) return; if (!m.shader.data.Passes[pass].Instanced) { Say("Shader '" + m.shader.name + "' has no '#pragma multi_compile_instancing' but '" + m.name + "' is drawn instanced; drawing one by one."); foreach (ref readonly var one in all) Mesh(mesh, submesh, m, pass, block, one); return; }
        if (block != null && HasArrays(block)) planes = default; var box = mesh.bounds; Vector3 centre = box.center; float radius = box.extents.magnitude; PassProgram p = null; GpuMesh g = null; var sub = mesh.GetSubMesh(submesh);
        for (int i = 0; i < all.Length;)
        {
            var s = Ring.Allocate(MaxInstances * 48, align); float* row = (float*)s.Data; int n = 0; bool mirrored = false;
            for (; i < all.Length && n < MaxInstances; i++)
            {
                ref readonly var w = ref all[i]; if (planes.Length > 0 && Outside(w, centre, radius, planes)) continue; if (n++ == 0) mirrored = w.determinant < 0f;
                row[0] = w.m00; row[1] = w.m01; row[2] = w.m02; row[3] = w.m03; row[4] = w.m10; row[5] = w.m11; row[6] = w.m12; row[7] = w.m13; row[8] = w.m20; row[9] = w.m21; row[10] = w.m22; row[11] = w.m23; row += 12;
            }
            Ring.Shrink(ref s, n * 48); if (n == 0) continue; if (p == null) { p = Begin(m, pass, block, true, mirrored, twoSided); if (p == null) return; g = Meshes.For(mesh); CheckAttributes(p, g, mesh); Meshes.Bind(g); }
            Bind((int)BlockKind.Instances, s, MaxInstances * 48); Elements(g, sub, n);
        }
    }
    static bool HasArrays(PropertySheet b) { foreach (ref readonly var s in b.Slots) if (s.Kind is PropertyKind.FloatArray or PropertyKind.VectorArray or PropertyKind.MatrixArray) return true; return false; }
    static bool Outside(in Matrix4x4 m, Vector3 c, float radius, ReadOnlySpan<Plane> planes)
    {
        float x = m.m00 * c.x + m.m01 * c.y + m.m02 * c.z + m.m03, y = m.m10 * c.x + m.m11 * c.y + m.m12 * c.z + m.m13, z = m.m20 * c.x + m.m21 * c.y + m.m22 * c.z + m.m23;
        float a = m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20, b = m.m01 * m.m01 + m.m11 * m.m11 + m.m21 * m.m21, d = m.m02 * m.m02 + m.m12 * m.m12 + m.m22 * m.m22; float r = -radius * MathF.Sqrt(MathF.Max(a, MathF.Max(b, d)));
        foreach (ref readonly var p in planes) { Vector3 n = p.normal; if (n.x * x + n.y * y + n.z * z + p.distance < r) return true; } return false;
    }

    public void Procedural(Material m, int pass, PropertySheet block, in Matrix4x4 matrix, MeshTopology topology, int vertices, int instances)
    {
        if (vertices <= 0 || instances <= 0) return; var o = Object(matrix, out bool mirrored); var p = Begin(m, pass, block, false, mirrored, false); if (p == null) return; Bind((int)BlockKind.Draw, o, sizeof(DrawBlock)); Device.BindVertexArray(Meshes.Empty); Ring.Flush();
        uint mode = GpuMeshes.Mode(topology); if (instances == 1) glDrawArrays(mode, 0, vertices); else glDrawArraysInstanced(mode, 0, vertices, instances); Device.DrawCalls++; if (topology == MeshTopology.Triangles) Device.Triangles += vertices / 3 * (long)instances;
    }

    void Elements(GpuMesh g, in SubMeshDescriptor s, int instances)
    {
        if (s.indexCount == 0) return; Ring.Flush(); uint mode = GpuMeshes.Mode(s.topology), type = g.Short ? UNSIGNED_SHORT : UNSIGNED_INT; void* at = (void*)((nint)s.indexStart * (g.Short ? 2 : 4));
        if (instances == 0) { if (s.baseVertex == 0) glDrawElements(mode, s.indexCount, type, at); else glDrawElementsBaseVertex(mode, s.indexCount, type, at, s.baseVertex); }
        else if (s.baseVertex == 0) glDrawElementsInstanced(mode, s.indexCount, type, at, instances); else glDrawElementsInstancedBaseVertex(mode, s.indexCount, type, at, instances, s.baseVertex);
        Device.DrawCalls++; if (s.topology == MeshTopology.Triangles) Device.Triangles += s.indexCount / 3 * (long)Math.Max(1, instances);
    }

    /// <summary>In Unity a missing attribute reads as zero without a word, which shows up as black or flickering normal maps.</summary>
    void CheckAttributes(PassProgram p, GpuMesh g, Mesh mesh)
    {
        if (!Diagnose) return; int lacks = p.Attributes & ~g.Attributes & 0x3fff & ~(1 << (int)VertexAttribute.Color); if (lacks == 0) return; string names = ""; for (int i = 0; i < 14; i++) if ((lacks >> i & 1) != 0) names += (names.Length > 0 ? ", " : "") + (VertexAttribute)i; Say("Mesh '" + mesh.name + "' has no " + names + ", which " + p.Label + " reads.");
    }
}
