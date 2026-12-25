using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Gles;
using UnityEngine;
using UnityEngine.Rendering;
using static PrairieStatic.Runner.Gles.Gl;

namespace PrairieStatic.Runner;

/// <summary>One GL texture with what is needed to bind it.</summary>
internal sealed class GpuTexture
{
    public uint Id, Target, Internal; public int Width, Height, Depth, Levels; public bool IsDepth, Filterable = true;
    /// <summary>Content version of the shim object that was uploaded, and how many of its largest mips were left out.</summary>
    public int Version = -1, Dropped;
    /// <summary>The sampler that goes with the texture's own settings, kept until they change.</summary>
    public int SamplerKey = -1; public uint Sampler;
}
/// <summary>What a render texture owns beside the texture that shaders see.</summary>
internal sealed class GpuTargetParts { public GpuTexture Color, Depth; public bool NeedsMips; }

internal struct PixelLayout { public uint Internal, Format, Type; public bool Depth, Unfilterable, Convert; public uint Swizzle; }

/// <summary>Creates, fills and frees textures and the framebuffers that point at them.</summary>
internal sealed unsafe class GpuTextures
{
    readonly GlDevice device; readonly SamplerCache samplers; readonly bool floatFilter;
    readonly GpuTexture[,] defaults = new GpuTexture[5, 4];
    public long Bytes { get; private set; }

    public GpuTextures(GlDevice device)
    {
        this.device = device; samplers = new SamplerCache(device); floatFilter = device.Has("GL_OES_texture_float_linear"); MakeDefaults();
        fetch = samplers.Get(new SamplerDesc { Mag = NEAREST, Min = NEAREST_MIPMAP_NEAREST, WrapS = CLAMP_TO_EDGE, WrapT = CLAMP_TO_EDGE, WrapR = CLAMP_TO_EDGE });
        ShadowSampler = Get(FilterMode.Bilinear, TextureWrapMode.Clamp, TextureWrapMode.Clamp, TextureWrapMode.Clamp, 0, true);
    }

    // ---- formats

    public PixelLayout Layout(TextureFormat f, bool srgb)
    {
        switch (f)
        {
            case TextureFormat.RGBA32: return new PixelLayout { Internal = srgb ? SRGB8_ALPHA8 : RGBA8, Format = RGBA, Type = UNSIGNED_BYTE };
            case TextureFormat.ARGB32: case TextureFormat.BGRA32: return new PixelLayout { Internal = srgb ? SRGB8_ALPHA8 : RGBA8, Format = RGBA, Type = UNSIGNED_BYTE, Convert = true };
            case TextureFormat.RGB24: return new PixelLayout { Internal = srgb ? SRGB8 : RGB8, Format = RGB, Type = UNSIGNED_BYTE };
            case TextureFormat.Alpha8: return new PixelLayout { Internal = R8, Format = RED, Type = UNSIGNED_BYTE, Swizzle = ALPHA };
            case TextureFormat.R8: return new PixelLayout { Internal = R8, Format = RED, Type = UNSIGNED_BYTE };
            case TextureFormat.RG16: return new PixelLayout { Internal = RG8, Format = RG, Type = UNSIGNED_BYTE };
            case TextureFormat.R16: return device.Norm16 ? new PixelLayout { Internal = R16, Format = RED, Type = UNSIGNED_SHORT } : new PixelLayout { Internal = R16F, Format = RED, Type = HALF_FLOAT, Convert = true };
            case TextureFormat.RG32: return device.Norm16 ? new PixelLayout { Internal = RG16, Format = RG, Type = UNSIGNED_SHORT } : new PixelLayout { Internal = RG16F, Format = RG, Type = HALF_FLOAT, Convert = true };
            case TextureFormat.RGBA64: return device.Norm16 ? new PixelLayout { Internal = RGBA16, Format = RGBA, Type = UNSIGNED_SHORT } : new PixelLayout { Internal = RGBA16F, Format = RGBA, Type = HALF_FLOAT, Convert = true };
            case TextureFormat.RHalf: return new PixelLayout { Internal = R16F, Format = RED, Type = HALF_FLOAT };
            case TextureFormat.RGHalf: return new PixelLayout { Internal = RG16F, Format = RG, Type = HALF_FLOAT };
            case TextureFormat.RGBAHalf: return new PixelLayout { Internal = RGBA16F, Format = RGBA, Type = HALF_FLOAT };
            case TextureFormat.RFloat: return new PixelLayout { Internal = R32F, Format = RED, Type = FLOAT, Unfilterable = !floatFilter };
            case TextureFormat.RGFloat: return new PixelLayout { Internal = RG32F, Format = RG, Type = FLOAT, Unfilterable = !floatFilter };
            case TextureFormat.RGBAFloat: return new PixelLayout { Internal = RGBA32F, Format = RGBA, Type = FLOAT, Unfilterable = !floatFilter };
            case TextureFormat.RGB565: return new PixelLayout { Internal = RGB565, Format = RGB, Type = UNSIGNED_SHORT_5_6_5 };
            case TextureFormat.RGB9e5Float: return new PixelLayout { Internal = RGB9_E5, Format = RGB, Type = 0x8C3E /* UNSIGNED_INT_5_9_9_9_REV */ };
            case TextureFormat.ETC2_RGB: return new PixelLayout { Internal = srgb ? 0x9275u : 0x9274u };
            case TextureFormat.ETC2_RGBA1: return new PixelLayout { Internal = srgb ? 0x9277u : 0x9276u };
            case TextureFormat.ETC2_RGBA8: return new PixelLayout { Internal = srgb ? 0x9279u : 0x9278u };
            case TextureFormat.EAC_R: return new PixelLayout { Internal = 0x9270 };
            case TextureFormat.EAC_RG: return new PixelLayout { Internal = 0x9272 };
            case TextureFormat.ASTC_4x4: return new PixelLayout { Internal = srgb ? 0x93D0u : 0x93B0u };
            case TextureFormat.ASTC_5x5: return new PixelLayout { Internal = srgb ? 0x93D2u : 0x93B2u };
            case TextureFormat.ASTC_6x6: return new PixelLayout { Internal = srgb ? 0x93D4u : 0x93B4u };
            case TextureFormat.ASTC_8x8: return new PixelLayout { Internal = srgb ? 0x93D7u : 0x93B7u };
            case TextureFormat.ASTC_10x10: return new PixelLayout { Internal = srgb ? 0x93DBu : 0x93BBu };
            case TextureFormat.ASTC_12x12: return new PixelLayout { Internal = srgb ? 0x93DDu : 0x93BDu };
            default: return default;
        }
    }
    public bool Supports(TextureFormat f) => Layout(f, false).Internal != 0;

    public PixelLayout Layout(RenderTextureFormat f, bool srgb)
    {
        switch (f)
        {
            case RenderTextureFormat.ARGB32: case RenderTextureFormat.Default: case RenderTextureFormat.BGRA32: return new PixelLayout { Internal = srgb ? SRGB8_ALPHA8 : RGBA8, Format = RGBA, Type = UNSIGNED_BYTE };
            case RenderTextureFormat.R8: return new PixelLayout { Internal = R8, Format = RED, Type = UNSIGNED_BYTE };
            case RenderTextureFormat.RG16: return new PixelLayout { Internal = RG8, Format = RG, Type = UNSIGNED_BYTE };
            // 16-bit normalised targets are an extension; half floats hold the same range with enough precision for what the game keeps in them.
            case RenderTextureFormat.R16: return device.Norm16 ? new PixelLayout { Internal = R16, Format = RED, Type = UNSIGNED_SHORT } : new PixelLayout { Internal = R16F, Format = RED, Type = HALF_FLOAT };
            case RenderTextureFormat.RG32: return device.Norm16 ? new PixelLayout { Internal = RG16, Format = RG, Type = UNSIGNED_SHORT } : new PixelLayout { Internal = RG16F, Format = RG, Type = HALF_FLOAT };
            case RenderTextureFormat.ARGB64: return device.Norm16 ? new PixelLayout { Internal = RGBA16, Format = RGBA, Type = UNSIGNED_SHORT } : new PixelLayout { Internal = RGBA16F, Format = RGBA, Type = HALF_FLOAT };
            case RenderTextureFormat.RHalf: return new PixelLayout { Internal = R16F, Format = RED, Type = HALF_FLOAT };
            case RenderTextureFormat.RGHalf: return new PixelLayout { Internal = RG16F, Format = RG, Type = HALF_FLOAT };
            case RenderTextureFormat.ARGBHalf: return new PixelLayout { Internal = RGBA16F, Format = RGBA, Type = HALF_FLOAT };
            case RenderTextureFormat.RFloat: return device.FloatTargets ? new PixelLayout { Internal = R32F, Format = RED, Type = FLOAT, Unfilterable = !floatFilter } : default;
            case RenderTextureFormat.RGFloat: return device.FloatTargets ? new PixelLayout { Internal = RG32F, Format = RG, Type = FLOAT, Unfilterable = !floatFilter } : default;
            case RenderTextureFormat.ARGBFloat: return device.FloatTargets ? new PixelLayout { Internal = RGBA32F, Format = RGBA, Type = FLOAT, Unfilterable = !floatFilter } : default;
            case RenderTextureFormat.RGB111110Float: case RenderTextureFormat.DefaultHDR: return new PixelLayout { Internal = R11F_G11F_B10F, Format = RGB, Type = FLOAT };
            case RenderTextureFormat.ARGB2101010: return new PixelLayout { Internal = RGB10_A2, Format = RGBA, Type = UNSIGNED_INT_2_10_10_10_REV };
            case RenderTextureFormat.RGB565: return new PixelLayout { Internal = RGB565, Format = RGB, Type = UNSIGNED_SHORT_5_6_5 };
            case RenderTextureFormat.Depth: case RenderTextureFormat.Shadowmap: return DepthLayout(32);
            default: return default;
        }
    }
    public bool Supports(RenderTextureFormat f) => Layout(f, false).Internal != 0;
    static PixelLayout DepthLayout(int bits) => new PixelLayout { Internal = bits <= 16 ? DEPTH_COMPONENT16 : bits <= 24 ? DEPTH_COMPONENT24 : DEPTH_COMPONENT32F, Depth = true };

    static uint TargetOf(TextureDimension d) => d switch { TextureDimension.Tex3D => TEXTURE_3D, TextureDimension.Tex2DArray => TEXTURE_2D_ARRAY, TextureDimension.Cube => TEXTURE_CUBE_MAP, _ => TEXTURE_2D };

    // ---- creation

    GpuTexture Create(uint target, in PixelLayout l, int w, int h, int d, int levels, string name)
    {
        if (w > device.MaxTextureSize || h > device.MaxTextureSize) throw new GlException("Texture '" + name + "' is " + w + " x " + h + "; this device stops at " + device.MaxTextureSize + "."); uint id; glGenTextures(1, &id); device.BindForEdit(target, id);
        if (target == TEXTURE_3D || target == TEXTURE_2D_ARRAY) glTexStorage3D(target, levels, l.Internal, w, h, d); else glTexStorage2D(target, levels, l.Internal, w, h);
        if (l.Swizzle == ALPHA) { glTexParameteri(target, TEXTURE_SWIZZLE_R, (int)ZERO); glTexParameteri(target, TEXTURE_SWIZZLE_G, (int)ZERO); glTexParameteri(target, TEXTURE_SWIZZLE_B, (int)ZERO); glTexParameteri(target, TEXTURE_SWIZZLE_A, (int)RED); }
        GlDevice.Check("texture '" + name + "' (" + w + " x " + h + (d > 1 ? " x " + d : "") + ", " + levels + " levels, format 0x" + l.Internal.ToString("X") + ")"); if (Labels && !string.IsNullOrEmpty(name)) GlDevice.Label(0x1702 /* TEXTURE */, id, name);
        return new GpuTexture { Id = id, Target = target, Internal = l.Internal, Width = w, Height = h, Depth = d, Levels = levels, IsDepth = l.Depth, Filterable = !l.Depth && !l.Unfilterable };
    }
    /// <summary>Names GL objects after the engine's, for captures.</summary>
    public static bool Labels;

    /// <summary>The GL texture behind a shim texture, uploaded if its pixels changed. Null for a texture that never had any.</summary>
    public GpuTexture For(Texture t)
    {
        if (t is RenderTexture rt) { if (rt.gpu == null) CreateTarget(rt); return (GpuTexture)rt.gpu; }
        var g = (GpuTexture)t.gpu; if (g != null && g.Version == t.contentVersion) return g; return Upload(t, g);
    }
    static PixelStore PixelsOf(Texture t) => t switch { Texture2D a => a.pixels, Texture3D b => b.pixels, Texture2DArray c => c.pixels, _ => null };

    GpuTexture Upload(Texture t, GpuTexture g)
    {
        var p = PixelsOf(t); if (p == null) return g; int drop = 0; if (t is Texture2D) while (drop < QualitySettings.globalTextureMipmapLimit && drop < p.Mips - 1 && Math.Max(p.WidthAt(drop), p.HeightAt(drop)) > 64) drop++;
        var l = Layout(p.Format, t.srgb); if (l.Internal == 0) { Debug.LogError("Texture '" + t.name + "' has format " + p.Format + ", which this device cannot read."); return g; }
        uint target = TargetOf(t.dim); int w = p.WidthAt(drop), h = p.HeightAt(drop), d = target == TEXTURE_2D_ARRAY ? p.Layers : p.DepthAt(drop), levels = p.Mips - drop;
        if (g != null && (g.Internal != l.Internal || g.Width != w || g.Height != h || g.Depth != d || g.Levels != levels)) { Delete(g); g = null; }
        if (g == null) { t.gpu = g = Create(target, l, w, h, d, levels, t.name); Bytes += p.Bytes.Length; } else device.BindForEdit(target, g.Id);
        bool packed = Formats.IsCompressed(p.Format); byte[] source = l.Convert ? Converted(p, l) : p.Bytes; int scale = l.Convert ? SizeOf(l) : 0;
        fixed (byte* bytes = source)
            for (int m = drop; m < p.Mips; m++)
            {
                int mw = p.WidthAt(m), mh = p.HeightAt(m), md = p.DepthAt(m), size = p.LevelBytes(m);
                for (int layer = 0; layer < p.Layers; layer++)
                {
                    byte* at = bytes + (scale > 0 ? p.Offset(layer, m) / BytesPerPixel(p.Format) * scale : p.Offset(layer, m)); int z = target == TEXTURE_2D_ARRAY ? layer : 0, dz = target == TEXTURE_2D_ARRAY ? 1 : md;
                    if (target == TEXTURE_2D) { if (packed) glCompressedTexSubImage2D(target, m - drop, 0, 0, mw, mh, l.Internal, size, at); else glTexSubImage2D(target, m - drop, 0, 0, mw, mh, l.Format, l.Type, at); }
                    else if (packed) glCompressedTexSubImage3D(target, m - drop, 0, 0, z, mw, mh, dz, l.Internal, size, at); else glTexSubImage3D(target, m - drop, 0, 0, z, mw, mh, dz, l.Format, l.Type, at);
                }
            }
        g.Version = t.contentVersion; g.Dropped = drop; return g;
    }
    static int BytesPerPixel(TextureFormat f) { Formats.Block(f, out _, out int b); return b; }
    static int SizeOf(in PixelLayout l) => (l.Format == RED ? 1 : l.Format == RG ? 2 : 4) * (l.Type == HALF_FLOAT ? 2 : 1);
    /// <summary>Formats the device lacks, pixel by pixel. Only small or rare textures come this way.</summary>
    static byte[] Converted(PixelStore p, in PixelLayout l)
    {
        int from = BytesPerPixel(p.Format), to = SizeOf(l), n = p.Bytes.Length / from; var r = new byte[n * to]; var f = l.Type == UNSIGNED_BYTE ? TextureFormat.RGBA32 : l.Format == RED ? TextureFormat.RHalf : l.Format == RG ? TextureFormat.RGHalf : TextureFormat.RGBAHalf;
        for (int i = 0; i < n; i++) PixelCodec.Write(f, r.AsSpan(i * to, to), PixelCodec.Read(p.Format, p.Bytes.AsSpan(i * from, from))); return r;
    }

    // ---- render textures

    public GpuTargetParts CreateTarget(RenderTexture t)
    {
        if (t.gpuTarget is GpuTargetParts have) return have; var d = t.descriptor; bool depthOnly = Formats.IsDepth(d.colorFormat); uint target = TargetOf(d.dimension); var parts = new GpuTargetParts(); string name = t.name.Length > 0 ? t.name : "Render texture"; int depth = target == TEXTURE_2D ? 1 : d.volumeDepth;
        if (!depthOnly)
        {
            var l = Layout(d.colorFormat, d.sRGB); if (l.Internal == 0) throw new GlException("Render texture '" + name + "': format " + d.colorFormat + " cannot be drawn to on " + device.Renderer + "."); parts.Color = Create(target, l, d.width, d.height, depth, t.mips, name);
        }
        if (depthOnly || d.depthBufferBits > 0) parts.Depth = Create(target == TEXTURE_3D ? TEXTURE_2D : target, DepthLayout(d.depthBufferBits), d.width, d.height, target == TEXTURE_3D ? 1 : depth, depthOnly ? t.mips : 1, name + " depth");
        t.gpuTarget = parts; t.gpu = parts.Color ?? parts.Depth; t.MarkCreated(); return parts;
    }

    // ---- framebuffers

    readonly struct FrameKey : IEquatable<FrameKey>
    {
        public readonly uint C0, C1, C2, C3, D; public readonly int Mip, Slice;
        public FrameKey(ReadOnlySpan<GpuTexture> c, GpuTexture d, int mip, int slice) { C0 = Id(c, 0); C1 = Id(c, 1); C2 = Id(c, 2); C3 = Id(c, 3); D = d?.Id ?? 0; Mip = mip; Slice = slice; }
        static uint Id(ReadOnlySpan<GpuTexture> c, int i) => i < c.Length && c[i] != null ? c[i].Id : 0;
        public bool Uses(uint id) => C0 == id || C1 == id || C2 == id || C3 == id || D == id;
        public bool Equals(FrameKey o) => C0 == o.C0 && C1 == o.C1 && C2 == o.C2 && C3 == o.C3 && D == o.D && Mip == o.Mip && Slice == o.Slice;
        public override bool Equals(object o) => o is FrameKey k && Equals(k);
        public override int GetHashCode() => HashCode.Combine(C0, C1, C2, C3, D, Mip, Slice);
    }
    readonly Dictionary<FrameKey, uint> frames = new(); readonly List<FrameKey> doomed = new();

    /// <summary>A framebuffer with these attachments. The depth texture is always attached at mip 0; slice -1 stands for 0.</summary>
    public uint Framebuffer(ReadOnlySpan<GpuTexture> colors, GpuTexture depth, int mip, int slice)
    {
        slice = Math.Max(0, slice); var key = new FrameKey(colors, depth, mip, slice); if (frames.TryGetValue(key, out uint f)) return f; glGenFramebuffers(1, &f); device.BindFramebuffer(f); uint* buffers = stackalloc uint[4]; int n = 0;
        for (int i = 0; i < colors.Length; i++) { buffers[i] = colors[i] == null ? NONE : COLOR_ATTACHMENT0 + (uint)i; if (colors[i] != null) { Attach(COLOR_ATTACHMENT0 + (uint)i, colors[i], mip, slice); n = i + 1; } }
        if (depth != null) Attach(DEPTH_ATTACHMENT, depth, colors.Length == 0 ? mip : 0, depth.Target == TEXTURE_2D ? 0 : slice); if (n == 0) { buffers[0] = NONE; glDrawBuffers(1, buffers); glReadBuffer(NONE); } else { glDrawBuffers(n, buffers); glReadBuffer(COLOR_ATTACHMENT0); }
        uint status = glCheckFramebufferStatus(FRAMEBUFFER); if (status != FRAMEBUFFER_COMPLETE) throw new GlException("Framebuffer is not complete (0x" + status.ToString("X") + "): " + Describe(colors, depth, mip, slice)); frames[key] = f; return f;
    }
    static void Attach(uint point, GpuTexture t, int mip, int slice) { if (t.Target == TEXTURE_2D) glFramebufferTexture2D(FRAMEBUFFER, point, TEXTURE_2D, t.Id, mip); else glFramebufferTextureLayer(FRAMEBUFFER, point, t.Id, mip, slice); }
    static string Describe(ReadOnlySpan<GpuTexture> c, GpuTexture d, int mip, int slice)
    {
        string s = "mip " + mip + ", slice " + slice; foreach (var t in c) s += t == null ? ", no colour" : ", colour 0x" + t.Internal.ToString("X") + " " + t.Width + " x " + t.Height; return s + (d == null ? "" : ", depth 0x" + d.Internal.ToString("X") + " " + d.Width + " x " + d.Height);
    }

    // ---- release

    public void Delete(GpuTexture g)
    {
        if (g == null || g.Id == 0) return; uint id = g.Id; doomed.Clear(); foreach (var k in frames.Keys) if (k.Uses(id)) doomed.Add(k); foreach (var k in doomed) { uint f = frames[k]; glDeleteFramebuffers(1, &f); device.ForgetFramebuffer(f); frames.Remove(k); }
        glDeleteTextures(1, &id); device.ForgetTexture(id); g.Id = 0;
    }
    public void Release(Texture t)
    {
        if (t is RenderTexture rt) { if (rt.gpuTarget is GpuTargetParts p) { Delete(p.Color); Delete(p.Depth); } rt.gpuTarget = null; rt.gpu = null; return; }
        if (t.gpu is GpuTexture g) Delete(g); t.gpu = null;
    }

    // ---- defaults for textures nobody set

    static readonly byte[][] DefaultPixels = { new byte[] { 255, 255, 255, 255 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 127, 127, 127, 127 }, new byte[] { 128, 128, 255, 255 }, new byte[] { 255, 0, 0, 0 } };
    void MakeDefaults()
    {
        uint[] targets = { TEXTURE_2D, TEXTURE_3D, TEXTURE_2D_ARRAY, TEXTURE_CUBE_MAP }; var l = new PixelLayout { Internal = RGBA8, Format = RGBA, Type = UNSIGNED_BYTE };
        for (int c = 0; c < 5; c++) for (int k = 0; k < 4; k++)
            {
                var g = Create(targets[k], l, 1, 1, 1, 1, "Default"); g.Version = 0; defaults[c, k] = g; fixed (byte* p = DefaultPixels[c])
                {
                    if (k == 0) glTexSubImage2D(TEXTURE_2D, 0, 0, 0, 1, 1, RGBA, UNSIGNED_BYTE, p); else if (k == 3) for (uint f = 0; f < 6; f++) glTexSubImage2D(0x8515 + f, 0, 0, 0, 1, 1, RGBA, UNSIGNED_BYTE, p); else glTexSubImage3D(targets[k], 0, 0, 0, 0, 1, 1, 1, RGBA, UNSIGNED_BYTE, p);
                }
            }
    }
    GpuTexture noShadow;
    /// <summary>Stands in for a shadow map: every comparison says lit.</summary>
    public GpuTexture NoShadow
    {
        get
        {
            if (noShadow != null) return noShadow; noShadow = Create(TEXTURE_2D, DepthLayout(16), 1, 1, 1, 1, "No shadow"); ushort far = 0; glTexSubImage2D(TEXTURE_2D, 0, 0, 0, 1, 1, DEPTH_COMPONENT, UNSIGNED_SHORT, &far); return noShadow;
        }
    }
    /// <summary>The texture named in a Properties block. As in Unity, no name or an unknown one means mid grey.</summary>
    public GpuTexture Default(string name, TextureDimension dim)
    {
        int c = name switch { "white" => 0, "black" => 1, "bump" => 3, "red" => 4, _ => 2 }, k = dim switch { TextureDimension.Tex3D => 1, TextureDimension.Tex2DArray => 2, TextureDimension.Cube => 3, _ => 0 }; return defaults[c, k];
    }

    // ---- samplers

    /// <summary>For texel fetches, and for formats that cannot be filtered.</summary>
    readonly uint fetch;
    public uint FetchSampler => fetch;
    /// <summary>Compares with the four nearest texels and blends the answers.</summary>
    public readonly uint ShadowSampler;
    static int Wrap(TextureWrapMode m) => m switch { TextureWrapMode.Repeat => REPEAT, TextureWrapMode.Mirror => MIRRORED_REPEAT, TextureWrapMode.MirrorOnce => MIRRORED_REPEAT, _ => CLAMP_TO_EDGE };
    /// <summary>Sampler with the texture's own filter and wrap settings.</summary>
    public uint Own(Texture t, GpuTexture g, bool compare)
    {
        int aniso = Texture.anisotropicFiltering == AnisotropicFiltering.Disable ? 0 : Texture.anisotropicFiltering == AnisotropicFiltering.ForceEnable && t.anisoLevel > 0 ? Math.Max(9, t.anisoLevel) : t.anisoLevel; var filter = t.filterMode; if (compare) { filter = FilterMode.Bilinear; aniso = 0; } else if (!g.Filterable) return PointLike(t);
        int key = (int)filter | (int)t.wrapModeU << 2 | (int)t.wrapModeV << 4 | (int)t.wrapModeW << 6 | aniso << 8 | (compare ? 1 << 16 : 0); if (g.SamplerKey == key) return g.Sampler;
        g.SamplerKey = key; return g.Sampler = Get(filter, t.wrapModeU, t.wrapModeV, t.wrapModeW, filter == FilterMode.Point || g.Levels < 2 ? 0 : aniso, compare);
    }
    uint PointLike(Texture t) => Get(FilterMode.Point, t.wrapModeU, t.wrapModeV, t.wrapModeW, 0, false);
    public uint Get(FilterMode filter, TextureWrapMode u, TextureWrapMode v, TextureWrapMode w, int aniso, bool compare)
        => samplers.Get(new SamplerDesc { Mag = filter == FilterMode.Point ? NEAREST : LINEAR, Min = filter == FilterMode.Point ? NEAREST_MIPMAP_NEAREST : filter == FilterMode.Bilinear ? LINEAR_MIPMAP_NEAREST : LINEAR_MIPMAP_LINEAR, WrapS = Wrap(u), WrapT = Wrap(v), WrapR = Wrap(w), Anisotropy = aniso, Compare = compare });
}
