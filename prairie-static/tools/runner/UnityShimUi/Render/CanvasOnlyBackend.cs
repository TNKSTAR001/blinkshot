using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>
    /// The least a renderer has to do so that an interface shows: textures reach the GPU, render textures exist and can be cleared. No cameras, no meshes. For the gallery and for
    /// a phone build made without the 3D pipeline.
    /// </summary>
    public sealed unsafe class CanvasOnlyBackend : GraphicsBackend
    {
        sealed class Slot { public uint Name; public int Seen = -1, Epoch; }
        int epoch;

        /// <summary>All names died with the context. Textures that kept their pixels come back by themselves; render textures come back empty.</summary>
        public void ContextLost() => epoch++;
        /// <summary>Paints what a camera would have painted: the host's framebuffer is bound and cleared by the host.</summary>
        public Action Frame;
        public override string DeviceName => "Canvas only";
        public override string DeviceVersion => "OpenGL ES 3.2";
        public override int MaxTextureSize => 4096;
        public override bool SupportsRenderTextureFormat(RenderTextureFormat format) => format == RenderTextureFormat.ARGB32 || format == RenderTextureFormat.Default;
        public override bool SupportsTextureFormat(TextureFormat format) => Describe(format, false, out _, out _, out _);

        static bool Describe(TextureFormat f, bool srgb, out uint inner, out uint layout, out uint type)
        {
            type = Gl.UnsignedByte; layout = 0x1908; inner = srgb ? 0x8C43u : 0x8058u;
            switch (f)
            {
                case TextureFormat.RGBA32: return true; case TextureFormat.RGB24: layout = 0x1907; inner = srgb ? 0x8C41u : 0x8051u; return true; case TextureFormat.R8: case TextureFormat.Alpha8: layout = Gl.Red; inner = Gl.R8; return true; case TextureFormat.RG16: layout = 0x8227; inner = 0x822B; return true;
                case TextureFormat.RGBAHalf: type = 0x140B; inner = 0x881A; return true; default: return false;
            }
        }
        static PixelStore Pixels(Texture t) => t is Texture2D d ? d.pixels : null;

        internal override IntPtr NativeTexture(Texture t)
        {
            if (t is RenderTexture r) { if (!(r.gpu is Slot q) || q.Epoch != epoch) CreateTarget(r); return (IntPtr)((Slot)r.gpu).Name; }
            var s = t.gpu as Slot; if (s != null && s.Epoch != epoch) t.gpu = s = null; if (s != null && s.Seen == t.contentVersion) return (IntPtr)s.Name; var p = Pixels(t); if (p == null) return s != null ? (IntPtr)s.Name : IntPtr.Zero;
            if (!Describe(p.Format, t.isDataSRGB, out uint inner, out uint layout, out uint type)) throw new NotSupportedException("The canvas-only backend cannot upload " + p.Format + " ('" + t.name + "').");
            Gl.Load(); if (s == null) { t.gpu = s = new Slot { Name = Gl.Gen(Gl.GenTextures), Epoch = epoch }; Gl.BindTexture(Gl.Texture2D, s.Name); Gl.TexStorage2D(Gl.Texture2D, p.Mips, inner, p.Width, p.Height); if (p.Format == TextureFormat.Alpha8) { Gl.TexParameteri(Gl.Texture2D, 0x8E42, 0); Gl.TexParameteri(Gl.Texture2D, 0x8E43, 0); Gl.TexParameteri(Gl.Texture2D, 0x8E44, 0); Gl.TexParameteri(Gl.Texture2D, 0x8E45, 0x1903); } }
            Gl.BindTexture(Gl.Texture2D, s.Name); Gl.PixelStorei(Gl.UnpackAlignment, 1); for (int m = 0; m < p.Mips; m++) fixed (byte* q = p.Level(0, m)) Gl.TexSubImage2D(Gl.Texture2D, m, 0, 0, p.WidthAt(m), p.HeightAt(m), layout, type, q); Gl.PixelStorei(Gl.UnpackAlignment, 4); s.Seen = t.contentVersion; return (IntPtr)s.Name;
        }
        internal override void UploadAndForget(Texture t) { NativeTexture(t); if (t is Texture2D d) d.pixels = null; }
        internal override void CreateTarget(RenderTexture r) { Gl.Load(); var s = new Slot { Name = Gl.Gen(Gl.GenTextures), Epoch = epoch }; r.gpu = s; Gl.BindTexture(Gl.Texture2D, s.Name); Gl.TexStorage2D(Gl.Texture2D, 1, r.isDataSRGB ? 0x8C43u : 0x8058u, r.width, r.height); Gl.BindTexture(Gl.Texture2D, 0); }
        internal override void Release(Texture t) { if (!(t.gpu is Slot s)) return; if (s.Epoch == epoch) Gl.Delete(Gl.DeleteTextures, ref s.Name); t.gpu = null; }
        internal override void RenderFrame() => Frame?.Invoke();
        internal override void RenderCamera(Camera camera) { }
        internal override void Execute(CommandBuffer buffer) { }
        internal override void ReadPixels(RenderTexture source, int x, int y, int width, int height, Color[] destination) => Array.Clear(destination, 0, destination.Length);
        internal override void Upload(Mesh mesh) { }
        internal override void GenerateMips(RenderTexture target) { }
        internal override void Release(Mesh mesh) { }
        internal override void Release(Material material) { }
        internal override void Release(Renderer renderer) { }
    }
}
