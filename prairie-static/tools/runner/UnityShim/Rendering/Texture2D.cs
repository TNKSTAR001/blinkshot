using System;
using PrairieStatic.Runner;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public sealed class Texture2D : Texture
    {
        internal PixelStore pixels; TextureFormat fmt; bool readable = true;
        static Texture2D white, black, red, gray, linearGray, normal;

        public Texture2D(int width, int height) : this(width, height, TextureFormat.RGBA32, true, false) { }
        public Texture2D(int width, int height, TextureFormat textureFormat, bool mipChain) : this(width, height, textureFormat, mipChain, false) { }
        public Texture2D(int width, int height, TextureFormat textureFormat, bool mipChain, bool linear) : this(width, height, textureFormat, mipChain ? -1 : 1, linear) { }
        public Texture2D(int width, int height, TextureFormat textureFormat, bool mipChain, bool linear, bool createUninitialized) : this(width, height, textureFormat, mipChain ? -1 : 1, linear) { }
        public Texture2D(int width, int height, TextureFormat textureFormat, int mipCount, bool linear, bool createUninitialized) : this(width, height, textureFormat, mipCount, linear) { }
        public Texture2D(int width, int height, TextureFormat textureFormat, int mipCount, bool linear) { Allocate(width, height, textureFormat, mipCount, !linear); FillInitial(); }
        public Texture2D(int width, int height, DefaultFormat format, TextureCreationFlags flags) : this(width, height, format == DefaultFormat.HDR ? TextureFormat.RGBAHalf : TextureFormat.RGBA32, (flags & TextureCreationFlags.MipChain) != 0 ? -1 : 1, format == DefaultFormat.HDR) { }
        public Texture2D(int width, int height, GraphicsFormat format, TextureCreationFlags flags) : this(width, height, format, (flags & TextureCreationFlags.MipChain) != 0 ? -1 : 1, flags) { }
        public Texture2D(int width, int height, GraphicsFormat format, int mipCount, TextureCreationFlags flags) { var f = Formats.ToTexture(format, out bool s); Allocate(width, height, f, mipCount, s); FillInitial(); }

        void Allocate(int width, int height, TextureFormat f, int mipCount, bool wantSrgb)
        {
            if (width <= 0 || height <= 0) throw new UnityException("Failed to create texture because of invalid parameters."); int full = Formats.MipCount(width, height);
            w = width; h = height; fmt = f; mips = mipCount < 0 ? full : Math.Min(Math.Max(1, mipCount), full); srgb = wantSrgb && Formats.HasSrgb(f); dim = TextureDimension.Tex2D; pixels = new PixelStore(f, width, height, 1, 1, mips); contentVersion++;
        }
        /// <summary>Fresh textures read as opaque white, which is also what Unity shows before the first Apply.</summary>
        void FillInitial() { if (!Formats.IsCompressed(fmt)) Array.Fill(pixels.Bytes, (byte)(fmt == TextureFormat.RGBA32 || fmt == TextureFormat.RGB24 || fmt == TextureFormat.ARGB32 || fmt == TextureFormat.BGRA32 ? 255 : 0)); }

        /// <summary>Wraps pixels made by an importer without copying them.</summary>
        internal static Texture2D FromStore(PixelStore store, bool srgb, string name)
        {
            var t = new Texture2D(1, 1, store.Format, 1, !srgb) { name = name }; t.w = store.Width; t.h = store.Height; t.mips = store.Mips; t.pixels = store; t.contentVersion++; return t;
        }

        public TextureFormat format => fmt;
        public override GraphicsFormat graphicsFormat => Formats.FromTexture(fmt, srgb);
        public override bool isReadable => readable;
        public bool alphaIsTransparency { get; set; }

        static Texture2D Solid(ref Texture2D slot, string name, Color32 c, bool linear)
        {
            if (slot) return slot; slot = new Texture2D(4, 4, TextureFormat.RGBA32, 1, linear) { name = name }; var p = new Color32[16]; Array.Fill(p, c); slot.SetPixels32(p); slot.Apply(false); return slot;
        }
        public static Texture2D whiteTexture => Solid(ref white, "UnityWhite", new Color32(255, 255, 255, 255), false);
        public static Texture2D blackTexture => Solid(ref black, "UnityBlack", new Color32(0, 0, 0, 0), false);
        public static Texture2D redTexture => Solid(ref red, "UnityRed", new Color32(255, 0, 0, 0), false);
        public static Texture2D grayTexture => Solid(ref gray, "UnityGrey", new Color32(127, 127, 127, 127), false);
        public static Texture2D linearGrayTexture => Solid(ref linearGray, "UnityLinearGrey", new Color32(127, 127, 127, 127), true);
        public static Texture2D normalTexture => Solid(ref normal, "UnityNormalMap", new Color32(127, 127, 255, 255), true);

        PixelStore Store { get { ThrowIfDestroyed(); if (pixels == null) throw new UnityException("Texture '" + name + "' is not readable: its CPU copy was released by Apply(..., true)."); return pixels; } }

        /// <summary>Out-of-range coordinates follow the wrap mode, like Unity's accessors.</summary>
        int Wrap(int v, int size, TextureWrapMode mode)
        {
            if (mode == TextureWrapMode.Repeat) { v %= size; return v < 0 ? v + size : v; }
            if (mode == TextureWrapMode.Mirror) { int p = size * 2; v %= p; if (v < 0) v += p; return v < size ? v : p - 1 - v; }
            return Mathf.Clamp(v, 0, size - 1);
        }
        public Color GetPixel(int x, int y) => GetPixel(x, y, 0);
        public Color GetPixel(int x, int y, int mipLevel) { var s = Store; return s.Get(Wrap(x, s.WidthAt(mipLevel), wrapModeU), Wrap(y, s.HeightAt(mipLevel), wrapModeV), 0, 0, mipLevel); }
        public void SetPixel(int x, int y, Color color) => SetPixel(x, y, color, 0);
        public void SetPixel(int x, int y, Color color, int mipLevel) { var s = Store; s.Set(Wrap(x, s.WidthAt(mipLevel), wrapModeU), Wrap(y, s.HeightAt(mipLevel), wrapModeV), 0, 0, mipLevel, color); }
        public Color GetPixelBilinear(float u, float v) => GetPixelBilinear(u, v, 0);
        public Color GetPixelBilinear(float u, float v, int mipLevel)
        {
            var s = Store; float x = u * s.WidthAt(mipLevel) - 0.5f, y = v * s.HeightAt(mipLevel) - 0.5f; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y); float fx = x - x0, fy = y - y0;
            return Color.LerpUnclamped(Color.LerpUnclamped(GetPixel(x0, y0, mipLevel), GetPixel(x0 + 1, y0, mipLevel), fx), Color.LerpUnclamped(GetPixel(x0, y0 + 1, mipLevel), GetPixel(x0 + 1, y0 + 1, mipLevel), fx), fy);
        }
        public Color[] GetPixels() => GetPixels(0);
        public Color[] GetPixels(int miplevel) => Store.GetLevel(0, miplevel);
        public Color[] GetPixels(int x, int y, int blockWidth, int blockHeight) => GetPixels(x, y, blockWidth, blockHeight, 0);
        public Color[] GetPixels(int x, int y, int blockWidth, int blockHeight, int miplevel)
        {
            var s = Store; var r = new Color[blockWidth * blockHeight]; for (int j = 0; j < blockHeight; j++) for (int i = 0; i < blockWidth; i++) r[j * blockWidth + i] = s.Get(x + i, y + j, 0, 0, miplevel); return r;
        }
        public Color32[] GetPixels32() => GetPixels32(0);
        public Color32[] GetPixels32(int miplevel) => Store.GetLevel32(0, miplevel);
        public void SetPixels(Color[] colors) => SetPixels(colors, 0);
        public void SetPixels(Color[] colors, int miplevel) => Store.SetLevel(colors, 0, miplevel);
        public void SetPixels(int x, int y, int blockWidth, int blockHeight, Color[] colors) => SetPixels(x, y, blockWidth, blockHeight, colors, 0);
        public void SetPixels(int x, int y, int blockWidth, int blockHeight, Color[] colors, int miplevel)
        {
            var s = Store; for (int j = 0; j < blockHeight; j++) for (int i = 0; i < blockWidth; i++) s.Set(x + i, y + j, 0, 0, miplevel, colors[j * blockWidth + i]);
        }
        public void SetPixels32(Color32[] colors) => SetPixels32(colors, 0);
        public void SetPixels32(Color32[] colors, int miplevel) => Store.SetLevel32(colors, 0, miplevel);
        public void SetPixels32(int x, int y, int blockWidth, int blockHeight, Color32[] colors) => SetPixels32(x, y, blockWidth, blockHeight, colors, 0);
        public void SetPixels32(int x, int y, int blockWidth, int blockHeight, Color32[] colors, int miplevel)
        {
            var s = Store; for (int j = 0; j < blockHeight; j++) for (int i = 0; i < blockWidth; i++) s.Set(x + i, y + j, 0, 0, miplevel, colors[j * blockWidth + i]);
        }
        public void SetPixelData<T>(T[] data, int mipLevel, int sourceDataStartIndex = 0) where T : struct => Store.SetData(data, 0, mipLevel, sourceDataStartIndex);
        public byte[] GetRawTextureData() => (byte[])Store.Bytes.Clone();
        public void LoadRawTextureData(byte[] data)
        {
            var s = Store; if (data.Length < s.Bytes.Length) throw new UnityException("LoadRawTextureData: not enough data provided (will result in overread)."); Buffer.BlockCopy(data, 0, s.Bytes, 0, s.Bytes.Length);
        }

        public void Apply() => Apply(true, false);
        public void Apply(bool updateMipmaps) => Apply(updateMipmaps, false);
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable)
        {
            var s = Store; if (updateMipmaps && mips > 1 && !Formats.IsCompressed(fmt)) MipBuilder.Build(s, srgb); contentVersion++;
            if (makeNoLongerReadable) { readable = false; GraphicsBackend.Current?.UploadAndForget(this); }
        }
        public bool Reinitialize(int width, int height) => Reinitialize(width, height, fmt, mips > 1);
        public bool Reinitialize(int width, int height, TextureFormat format, bool hasMipMap) { ReleaseResources(); Allocate(width, height, format, hasMipMap ? -1 : 1, srgb); readable = true; return true; }

        /// <summary>Copies from the active render texture, or from the screen when none is active. Waits for the GPU.</summary>
        public void ReadPixels(Rect source, int destX, int destY) => ReadPixels(source, destX, destY, true);
        public void ReadPixels(Rect source, int destX, int destY, bool recalculateMipMaps)
        {
            var backend = GraphicsBackend.Current ?? throw new InvalidOperationException("ReadPixels needs a graphics backend."); int rw = (int)source.width, rh = (int)source.height; if (rw <= 0 || rh <= 0) return;
            var c = new Color[rw * rh]; backend.ReadPixels(RenderTexture.active, (int)source.x, (int)source.y, rw, rh, c); SetPixels(destX, destY, rw, rh, c); if (recalculateMipMaps && mips > 1) MipBuilder.Build(Store, srgb);
        }
        internal override Object CloneAsset() { var t = FromStore(Store.Copy(), srgb, name); CopySamplingTo(t); return t; }
        internal override void ReleaseResources() { base.ReleaseResources(); pixels = null; }
    }

    /// <summary>Volumes. Always linear, like Unity's Texture3D made from a TextureFormat.</summary>
    public sealed class Texture3D : Texture
    {
        internal PixelStore pixels; readonly TextureFormat fmt; bool readable = true;
        public Texture3D(int width, int height, int depth, TextureFormat textureFormat, bool mipChain) : this(width, height, depth, textureFormat, mipChain ? -1 : 1) { }
        public Texture3D(int width, int height, int depth, TextureFormat textureFormat, bool mipChain, bool createUninitialized) : this(width, height, depth, textureFormat, mipChain ? -1 : 1) { }
        public Texture3D(int width, int height, int depth, GraphicsFormat format, TextureCreationFlags flags) : this(width, height, depth, Formats.ToTexture(format, out _), (flags & TextureCreationFlags.MipChain) != 0 ? -1 : 1) { }
        public Texture3D(int width, int height, int depth, GraphicsFormat format, TextureCreationFlags flags, int mipCount) : this(width, height, depth, Formats.ToTexture(format, out _), mipCount) { }
        public Texture3D(int width, int height, int depth, TextureFormat textureFormat, int mipCount)
        {
            if (width <= 0 || height <= 0 || depth <= 0) throw new UnityException("Failed to create texture because of invalid parameters."); int full = Formats.MipCount(width, height, depth);
            w = width; h = height; slices = depth; fmt = textureFormat; mips = mipCount < 0 ? full : Math.Min(Math.Max(1, mipCount), full); dim = TextureDimension.Tex3D; pixels = new PixelStore(fmt, width, height, depth, 1, mips); contentVersion = 1;
        }
        public int depth => slices;
        public TextureFormat format => fmt;
        public override GraphicsFormat graphicsFormat => Formats.FromTexture(fmt, false);
        public override bool isReadable => readable;
        PixelStore Store { get { ThrowIfDestroyed(); return pixels ?? throw new UnityException("Texture '" + name + "' is not readable: its CPU copy was released by Apply(..., true)."); } }
        public Color GetPixel(int x, int y, int z) => Store.Get(x, y, z, 0, 0);
        public Color GetPixel(int x, int y, int z, int mipLevel) => Store.Get(x, y, z, 0, mipLevel);
        public void SetPixel(int x, int y, int z, Color color) => Store.Set(x, y, z, 0, 0, color);
        public void SetPixel(int x, int y, int z, Color color, int mipLevel) => Store.Set(x, y, z, 0, mipLevel, color);
        public Color[] GetPixels() => Store.GetLevel(0, 0);
        public Color[] GetPixels(int miplevel) => Store.GetLevel(0, miplevel);
        public Color32[] GetPixels32() => Store.GetLevel32(0, 0);
        public Color32[] GetPixels32(int miplevel) => Store.GetLevel32(0, miplevel);
        public void SetPixels(Color[] colors) => Store.SetLevel(colors, 0, 0);
        public void SetPixels(Color[] colors, int miplevel) => Store.SetLevel(colors, 0, miplevel);
        public void SetPixels32(Color32[] colors) => Store.SetLevel32(colors, 0, 0);
        public void SetPixels32(Color32[] colors, int miplevel) => Store.SetLevel32(colors, 0, miplevel);
        public void SetPixelData<T>(T[] data, int mipLevel, int sourceDataStartIndex = 0) where T : struct => Store.SetData(data, 0, mipLevel, sourceDataStartIndex);
        public void Apply() => Apply(true, false);
        public void Apply(bool updateMipmaps) => Apply(updateMipmaps, false);
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable)
        {
            var s = Store; if (updateMipmaps && mips > 1 && !Formats.IsCompressed(fmt)) MipBuilder.Build(s, false); contentVersion++;
            if (makeNoLongerReadable) { readable = false; GraphicsBackend.Current?.UploadAndForget(this); }
        }
        internal override void ReleaseResources() { base.ReleaseResources(); pixels = null; }
    }

    public sealed class Texture2DArray : Texture
    {
        internal PixelStore pixels; readonly TextureFormat fmt; bool readable = true;
        public Texture2DArray(int width, int height, int depth, TextureFormat textureFormat, bool mipChain) : this(width, height, depth, textureFormat, mipChain ? -1 : 1, false) { }
        public Texture2DArray(int width, int height, int depth, TextureFormat textureFormat, bool mipChain, bool linear) : this(width, height, depth, textureFormat, mipChain ? -1 : 1, linear) { }
        public Texture2DArray(int width, int height, int depth, TextureFormat textureFormat, bool mipChain, bool linear, bool createUninitialized) : this(width, height, depth, textureFormat, mipChain ? -1 : 1, linear) { }
        public Texture2DArray(int width, int height, int depth, TextureFormat textureFormat, int mipCount, bool linear, bool createUninitialized) : this(width, height, depth, textureFormat, mipCount, linear) { }
        public Texture2DArray(int width, int height, int depth, GraphicsFormat format, TextureCreationFlags flags) : this(width, height, depth, Formats.ToTexture(format, out bool s), (flags & TextureCreationFlags.MipChain) != 0 ? -1 : 1, !s) { }
        public Texture2DArray(int width, int height, int depth, GraphicsFormat format, TextureCreationFlags flags, int mipCount) : this(width, height, depth, Formats.ToTexture(format, out bool s), mipCount, !s) { }
        public Texture2DArray(int width, int height, int depth, TextureFormat textureFormat, int mipCount, bool linear)
        {
            if (width <= 0 || height <= 0 || depth <= 0) throw new UnityException("Failed to create texture because of invalid parameters."); int full = Formats.MipCount(width, height);
            w = width; h = height; slices = depth; fmt = textureFormat; mips = mipCount < 0 ? full : Math.Min(Math.Max(1, mipCount), full); srgb = !linear && Formats.HasSrgb(fmt); dim = TextureDimension.Tex2DArray; pixels = new PixelStore(fmt, width, height, 1, depth, mips); contentVersion = 1;
        }
        public static int allSlices => -1;
        public int depth => slices;
        public TextureFormat format => fmt;
        public override GraphicsFormat graphicsFormat => Formats.FromTexture(fmt, srgb);
        public override bool isReadable => readable;
        PixelStore Store { get { ThrowIfDestroyed(); return pixels ?? throw new UnityException("Texture '" + name + "' is not readable: its CPU copy was released by Apply(..., true)."); } }
        public Color[] GetPixels(int arrayElement) => Store.GetLevel(arrayElement, 0);
        public Color[] GetPixels(int arrayElement, int miplevel) => Store.GetLevel(arrayElement, miplevel);
        public Color32[] GetPixels32(int arrayElement) => Store.GetLevel32(arrayElement, 0);
        public Color32[] GetPixels32(int arrayElement, int miplevel) => Store.GetLevel32(arrayElement, miplevel);
        public void SetPixels(Color[] colors, int arrayElement) => Store.SetLevel(colors, arrayElement, 0);
        public void SetPixels(Color[] colors, int arrayElement, int miplevel) => Store.SetLevel(colors, arrayElement, miplevel);
        public void SetPixels32(Color32[] colors, int arrayElement) => Store.SetLevel32(colors, arrayElement, 0);
        public void SetPixels32(Color32[] colors, int arrayElement, int miplevel) => Store.SetLevel32(colors, arrayElement, miplevel);
        public void SetPixelData<T>(T[] data, int mipLevel, int element, int sourceDataStartIndex = 0) where T : struct => Store.SetData(data, element, mipLevel, sourceDataStartIndex);
        public void Apply() => Apply(true, false);
        public void Apply(bool updateMipmaps) => Apply(updateMipmaps, false);
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable)
        {
            var s = Store; if (updateMipmaps && mips > 1 && !Formats.IsCompressed(fmt)) MipBuilder.Build(s, srgb); contentVersion++;
            if (makeNoLongerReadable) { readable = false; GraphicsBackend.Current?.UploadAndForget(this); }
        }
        internal override void ReleaseResources() { base.ReleaseResources(); pixels = null; }
    }
}
