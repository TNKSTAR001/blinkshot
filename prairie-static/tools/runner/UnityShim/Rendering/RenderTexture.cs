using System;
using System.Collections.Generic;
using PrairieStatic.Runner;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public struct RenderTextureDescriptor
    {
        int m_Mips; bool m_Srgb; RenderTextureFormat m_Color;
        public RenderTextureDescriptor(int width, int height) : this(width, height, RenderTextureFormat.Default, 0) { }
        public RenderTextureDescriptor(int width, int height, RenderTextureFormat colorFormat) : this(width, height, colorFormat, 0) { }
        public RenderTextureDescriptor(int width, int height, RenderTextureFormat colorFormat, int depthBufferBits) : this(width, height, colorFormat, depthBufferBits, 0, RenderTextureReadWrite.Default) { }
        public RenderTextureDescriptor(int width, int height, RenderTextureFormat colorFormat, int depthBufferBits, int mipCount) : this(width, height, colorFormat, depthBufferBits, mipCount, RenderTextureReadWrite.Default) { }
        public RenderTextureDescriptor(int width, int height, RenderTextureFormat colorFormat, int depthBufferBits, int mipCount, RenderTextureReadWrite readWrite) : this()
        {
            this.width = width; this.height = height; m_Color = colorFormat; m_Srgb = RenderTexture.WantsSrgb(colorFormat, readWrite); this.depthBufferBits = Formats.IsDepth(colorFormat) && depthBufferBits == 0 ? 32 : depthBufferBits;
            m_Mips = mipCount; msaaSamples = 1; volumeDepth = 1; dimension = TextureDimension.Tex2D; autoGenerateMips = true; shadowSamplingMode = colorFormat == RenderTextureFormat.Shadowmap ? ShadowSamplingMode.CompareDepths : ShadowSamplingMode.None;
        }
        public RenderTextureDescriptor(int width, int height, GraphicsFormat colorFormat, int depthBufferBits) : this(width, height, colorFormat, Formats.DepthFormat(depthBufferBits), 0) { }
        public RenderTextureDescriptor(int width, int height, GraphicsFormat colorFormat, int depthBufferBits, int mipCount) : this(width, height, colorFormat, Formats.DepthFormat(depthBufferBits), mipCount) { }
        public RenderTextureDescriptor(int width, int height, GraphicsFormat colorFormat, GraphicsFormat depthStencilFormat) : this(width, height, colorFormat, depthStencilFormat, 0) { }
        public RenderTextureDescriptor(int width, int height, GraphicsFormat colorFormat, GraphicsFormat depthStencilFormat, int mipCount) : this(width, height, Formats.ToRenderTexture(colorFormat, out bool s), Formats.DepthBits(depthStencilFormat), mipCount) { m_Srgb = s; }

        public int width { get; set; }
        public int height { get; set; }
        public int msaaSamples { get; set; }
        /// <summary>Depth of a volume target, or layer count of an array target.</summary>
        public int volumeDepth { get; set; }
        public int mipCount { get => m_Mips; set => m_Mips = value; }
        public RenderTextureFormat colorFormat { get => m_Color; set { m_Color = value; if (!Formats.CanEncodeSrgb(value)) m_Srgb = false; } }
        public GraphicsFormat graphicsFormat { get => Formats.FromRenderTexture(m_Color, m_Srgb); set => m_Color = Formats.ToRenderTexture(value, out m_Srgb); }
        public GraphicsFormat depthStencilFormat { get => Formats.DepthFormat(depthBufferBits); set => depthBufferBits = Formats.DepthBits(value); }
        public GraphicsFormat stencilFormat { get; set; }
        public bool sRGB { get => m_Srgb; set => m_Srgb = value && Formats.CanEncodeSrgb(m_Color); }
        public int depthBufferBits { get; set; }
        public TextureDimension dimension { get; set; }
        public ShadowSamplingMode shadowSamplingMode { get; set; }
        public VRTextureUsage vrUsage { get; set; }
        public RenderTextureMemoryless memoryless { get; set; }
        public bool useMipMap { get; set; }
        public bool autoGenerateMips { get; set; }
        public bool enableRandomWrite { get; set; }
        public bool bindMS { get; set; }
        public bool useDynamicScale { get; set; }

        /// <summary>Equality of everything that decides whether two targets are interchangeable.</summary>
        internal bool SameSurface(in RenderTextureDescriptor o) => width == o.width && height == o.height && Math.Max(1, msaaSamples) == Math.Max(1, o.msaaSamples) && Math.Max(1, volumeDepth) == Math.Max(1, o.volumeDepth) && m_Mips == o.m_Mips
            && m_Color == o.m_Color && m_Srgb == o.m_Srgb && depthBufferBits == o.depthBufferBits && dimension == o.dimension && shadowSamplingMode == o.shadowSamplingMode && useMipMap == o.useMipMap && autoGenerateMips == o.autoGenerateMips;
    }

    /// <summary>One attachment of a render texture.</summary>
    public struct RenderBuffer
    {
        internal RenderTexture owner; internal bool isDepth;
        public IntPtr GetNativeRenderBufferPtr() => owner ? owner.GetNativeTexturePtr() : IntPtr.Zero;
    }

    public class RenderTexture : Texture
    {
        RenderTextureDescriptor desc; bool created;
        /// <summary>GPU state beside the texture itself, owned by the backend.</summary>
        internal object gpuTarget;
        internal bool isTemporary, inPool; internal int lastUsedFrame;
        internal static bool WantsSrgb(RenderTextureFormat f, RenderTextureReadWrite rw) => rw != RenderTextureReadWrite.Linear && Formats.CanEncodeSrgb(f);

        public RenderTexture(RenderTextureDescriptor desc) { Assign(desc); }
        public RenderTexture(RenderTexture textureToCopy) { Assign(textureToCopy.desc); filterMode = textureToCopy.filterMode; wrapMode = textureToCopy.wrapMode; }
        public RenderTexture(int width, int height, int depth) : this(width, height, depth, RenderTextureFormat.Default, RenderTextureReadWrite.Default) { }
        public RenderTexture(int width, int height, int depth, RenderTextureFormat format) : this(width, height, depth, format, RenderTextureReadWrite.Default) { }
        public RenderTexture(int width, int height, int depth, RenderTextureFormat format, RenderTextureReadWrite readWrite) { Assign(new RenderTextureDescriptor(width, height, format, depth, 0, readWrite)); }
        public RenderTexture(int width, int height, int depth, RenderTextureFormat format, int mipCount) { Assign(new RenderTextureDescriptor(width, height, format, depth, mipCount) { useMipMap = mipCount != 1 }); }
        public RenderTexture(int width, int height, int depth, DefaultFormat format) : this(width, height, depth, format == DefaultFormat.HDR ? RenderTextureFormat.DefaultHDR : format == DefaultFormat.Shadow ? RenderTextureFormat.Shadowmap : format == DefaultFormat.DepthStencil ? RenderTextureFormat.Depth : RenderTextureFormat.Default) { }
        public RenderTexture(int width, int height, int depth, GraphicsFormat format) { Assign(new RenderTextureDescriptor(width, height, format, depth)); }
        public RenderTexture(int width, int height, int depth, GraphicsFormat format, int mipCount) { Assign(new RenderTextureDescriptor(width, height, format, depth, mipCount) { useMipMap = mipCount != 1 }); }
        public RenderTexture(int width, int height, GraphicsFormat colorFormat, GraphicsFormat depthStencilFormat) { Assign(new RenderTextureDescriptor(width, height, colorFormat, depthStencilFormat)); }
        public RenderTexture(int width, int height, GraphicsFormat colorFormat, GraphicsFormat depthStencilFormat, int mipCount) { Assign(new RenderTextureDescriptor(width, height, colorFormat, depthStencilFormat, mipCount) { useMipMap = mipCount != 1 }); }

        void Assign(RenderTextureDescriptor d)
        {
            if (d.width <= 0 || d.height <= 0) throw new ArgumentException("RenderTexture.Create failed: width & height must be larger than 0"); if (d.msaaSamples < 1) d.msaaSamples = 1; if (d.volumeDepth < 1) d.volumeDepth = 1;
            if (d.dimension <= TextureDimension.None) d.dimension = TextureDimension.Tex2D; desc = d; w = d.width; h = d.height; slices = d.dimension == TextureDimension.Tex2D ? 1 : d.volumeDepth; dim = d.dimension; srgb = d.sRGB; wrapMode = TextureWrapMode.Clamp;
            int full = Formats.MipCount(d.width, d.height, d.dimension == TextureDimension.Tex3D ? d.volumeDepth : 1); mips = !d.useMipMap ? 1 : d.mipCount > 0 ? Math.Min(d.mipCount, full) : full;
        }
        RenderTextureDescriptor Edit { set { if (created) { Debug.LogError("Setting properties of an already created render texture is not supported: call Release first."); return; } Assign(value); } }

        public RenderTextureDescriptor descriptor { get => desc; set => Edit = value; }
        public override int width { get => w; set { var d = desc; d.width = value; Edit = d; } }
        public override int height { get => h; set { var d = desc; d.height = value; Edit = d; } }
        public override TextureDimension dimension { get => dim; set { var d = desc; d.dimension = value; Edit = d; } }
        public new GraphicsFormat graphicsFormat { get => desc.graphicsFormat; set { var d = desc; d.graphicsFormat = value; Edit = d; } }
        public RenderTextureFormat format { get => desc.colorFormat; set { var d = desc; d.colorFormat = value; Edit = d; } }
        public GraphicsFormat depthStencilFormat { get => desc.depthStencilFormat; set { var d = desc; d.depthStencilFormat = value; Edit = d; } }
        public int depth { get => desc.depthBufferBits; set { var d = desc; d.depthBufferBits = value; Edit = d; } }
        public int volumeDepth { get => desc.volumeDepth; set { var d = desc; d.volumeDepth = value; Edit = d; } }
        public int antiAliasing { get => desc.msaaSamples; set { var d = desc; d.msaaSamples = value; Edit = d; } }
        public bool useMipMap { get => desc.useMipMap; set { var d = desc; d.useMipMap = value; Edit = d; } }
        public bool autoGenerateMips { get => desc.autoGenerateMips; set => desc.autoGenerateMips = value; }
        public bool enableRandomWrite { get => desc.enableRandomWrite; set => desc.enableRandomWrite = value; }
        public bool useDynamicScale { get => desc.useDynamicScale; set => desc.useDynamicScale = value; }
        public bool bindTextureMS { get => desc.bindMS; set => desc.bindMS = value; }
        public RenderTextureMemoryless memorylessMode { get => desc.memoryless; set => desc.memoryless = value; }
        public bool sRGB => srgb;
        public RenderBuffer colorBuffer => new RenderBuffer { owner = this };
        public RenderBuffer depthBuffer => new RenderBuffer { owner = this, isDepth = true };

        /// <summary>Target of the next immediate draw or ReadPixels. Null is the screen.</summary>
        public static RenderTexture active { get; set; }

        /// <summary>Allocates now. Otherwise the first use does it.</summary>
        public bool Create() { ThrowIfDestroyed(); created = true; GraphicsBackend.Current?.CreateTarget(this); return true; }
        public bool IsCreated() => created && !destroyed;
        internal void MarkCreated() => created = true;
        /// <summary>Frees GPU memory. The object stays usable and is allocated again, with undefined content, on next use.</summary>
        public void Release() { GraphicsBackend.Current?.Release(this); gpu = null; gpuTarget = null; created = false; }
        public void DiscardContents() { }
        public void DiscardContents(bool discardColor, bool discardDepth) { }
        public void GenerateMips() => GraphicsBackend.Current?.GenerateMips(this);
        public void SetGlobalShaderProperty(string propertyName) => Shader.SetGlobalTexture(propertyName, this);
        internal override void ReleaseResources() { Release(); if (ReferenceEquals(active, this)) active = null; }

        // Temporaries: a flat pool, trimmed when a surface has been idle for a while.
        static readonly List<RenderTexture> Pool = new List<RenderTexture>();
        const int IdleFrames = 15;
        public static RenderTexture GetTemporary(RenderTextureDescriptor desc)
        {
            if (desc.msaaSamples < 1) desc.msaaSamples = 1; if (desc.volumeDepth < 1) desc.volumeDepth = 1; if (desc.dimension <= TextureDimension.None) desc.dimension = TextureDimension.Tex2D;
            for (int i = Pool.Count - 1; i >= 0; i--) if (Pool[i].desc.SameSurface(desc))
                {
                    var hit = Pool[i]; Pool.RemoveAt(i); hit.inPool = false; hit.filterMode = FilterMode.Bilinear; hit.wrapMode = TextureWrapMode.Clamp; hit.anisoLevel = 1; return hit;
                }
            return new RenderTexture(desc) { isTemporary = true, name = "TempBuffer " + desc.width + "x" + desc.height + " " + desc.colorFormat };
        }
        public static RenderTexture GetTemporary(int width, int height) => GetTemporary(width, height, 0, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 1);
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer) => GetTemporary(width, height, depthBuffer, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 1);
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer, RenderTextureFormat format) => GetTemporary(width, height, depthBuffer, format, RenderTextureReadWrite.Default, 1);
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer, RenderTextureFormat format, RenderTextureReadWrite readWrite) => GetTemporary(width, height, depthBuffer, format, readWrite, 1);
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer, RenderTextureFormat format, RenderTextureReadWrite readWrite, int antiAliasing) => GetTemporary(new RenderTextureDescriptor(width, height, format, depthBuffer, 0, readWrite) { msaaSamples = antiAliasing });
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer, GraphicsFormat format) => GetTemporary(width, height, depthBuffer, format, 1);
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer, GraphicsFormat format, int antiAliasing) => GetTemporary(new RenderTextureDescriptor(width, height, format, depthBuffer) { msaaSamples = antiAliasing });
        public static void ReleaseTemporary(RenderTexture temp)
        {
            if (IsNull(temp) || temp.inPool) return; if (!temp.isTemporary) { Debug.LogError("Attempting to release a RenderTexture that was not created with GetTemporary."); return; }
            temp.inPool = true; temp.lastUsedFrame = Time.frameCount; if (ReferenceEquals(active, temp)) active = null; Pool.Add(temp);
        }
        internal static void TrimPool()
        {
            for (int i = Pool.Count - 1; i >= 0; i--) if (Time.frameCount - Pool[i].lastUsedFrame > IdleFrames) { var t = Pool[i]; Pool.RemoveAt(i); t.DestroyNow(); }
        }
        internal static void EmptyPool() { foreach (var t in Pool) t.DestroyNow(); Pool.Clear(); }
        internal static int PooledCount => Pool.Count;
    }
}
