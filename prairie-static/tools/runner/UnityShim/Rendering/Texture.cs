using System;
using PrairieStatic.Runner;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public class Texture : Object
    {
        public static readonly int GenerateAllMips = -1;
        internal int w, h, slices = 1, mips = 1; internal TextureDimension dim = TextureDimension.Tex2D; internal bool srgb;
        FilterMode filter = FilterMode.Bilinear; TextureWrapMode wrapU, wrapV, wrapW; int aniso = 1; float bias;
        /// <summary>GPU object owned by the backend.</summary>
        internal object gpu;
        /// <summary>Bumped when pixels change, so the backend uploads on next use.</summary>
        internal int contentVersion;
        uint updates;

        protected Texture() { }
        public virtual int width { get => w; set => throw new NotSupportedException("Not implemented"); }
        public virtual int height { get => h; set => throw new NotSupportedException("Not implemented"); }
        public virtual TextureDimension dimension { get => dim; set => throw new NotSupportedException("Not implemented"); }
        public virtual bool isReadable => true;
        public virtual GraphicsFormat graphicsFormat => GraphicsFormat.None;
        public int mipmapCount => mips;
        public bool isDataSRGB => srgb;
        public FilterMode filterMode { get => filter; set => filter = value; }
        public TextureWrapMode wrapMode { get => wrapU; set => wrapU = wrapV = wrapW = value; }
        public TextureWrapMode wrapModeU { get => wrapU; set => wrapU = value; }
        public TextureWrapMode wrapModeV { get => wrapV; set => wrapV = value; }
        public TextureWrapMode wrapModeW { get => wrapW; set => wrapW = value; }
        /// <summary>0 forbids anisotropic filtering, 1 is off unless forced, 2..16 is the sample count.</summary>
        public int anisoLevel { get => aniso; set => aniso = value; }
        public float mipMapBias { get => bias; set => bias = value; }
        public Vector2 texelSize => new Vector2(1f / Mathf.Max(1, w), 1f / Mathf.Max(1, h));
        public uint updateCount => updates;
        public void IncrementUpdateCount() => updates++;
        public static AnisotropicFiltering anisotropicFiltering { get; set; } = AnisotropicFiltering.Enable;
        public IntPtr GetNativeTexturePtr() => GraphicsBackend.Current?.NativeTexture(this) ?? IntPtr.Zero;

        internal override void ReleaseResources() { GraphicsBackend.Current?.Release(this); gpu = null; }
        private protected void CopySamplingTo(Texture t) { t.filter = filter; t.wrapU = wrapU; t.wrapV = wrapV; t.wrapW = wrapW; t.aniso = aniso; t.bias = bias; }
    }

    /// <summary>CPU pixels shared by the 2D, array and 3D textures: every mip of every slice in one buffer, bottom row first, as Unity stores them.</summary>
    internal sealed class PixelStore
    {
        public readonly TextureFormat Format; public readonly int Width, Height, Depth, Layers, Mips; public byte[] Bytes; readonly int[] mipStart;
        /// <summary>Depth shrinks with each mip in a 3D texture; the layer count of an array does not.</summary>
        public PixelStore(TextureFormat format, int width, int height, int depth, int layers, int mips)
        {
            Format = format; Width = width; Height = height; Depth = depth; Layers = layers; Mips = mips; mipStart = new int[mips + 1];
            for (int m = 0; m < mips; m++) mipStart[m + 1] = checked(mipStart[m] + SliceBytes(m) * DepthAt(m));
            Bytes = new byte[checked(mipStart[mips] * layers)];
        }
        public int WidthAt(int mip) => Math.Max(1, Width >> mip);
        public int HeightAt(int mip) => Math.Max(1, Height >> mip);
        public int DepthAt(int mip) => Math.Max(1, Depth >> mip);
        public int SliceBytes(int mip) => Formats.SliceBytes(Format, WidthAt(mip), HeightAt(mip));
        /// <summary>Layers are stored one after another, each with its whole mip chain.</summary>
        public int Offset(int layer, int mip) => layer * mipStart[Mips] + mipStart[mip];
        public int LevelBytes(int mip) => mipStart[mip + 1] - mipStart[mip];
        public Span<byte> Level(int layer, int mip) => Bytes.AsSpan(Offset(layer, mip), LevelBytes(mip));

        int PixelOffset(int x, int y, int z, int layer, int mip, out int size)
        {
            Formats.Block(Format, out int edge, out size); if (edge > 1) throw new UnityException("Pixels of a compressed texture cannot be accessed one by one.");
            int pw = WidthAt(mip), ph = HeightAt(mip); return Offset(layer, mip) + ((z * ph + y) * pw + x) * size;
        }
        public Color Get(int x, int y, int z, int layer, int mip) { int o = PixelOffset(x, y, z, layer, mip, out int size); return PixelCodec.Read(Format, Bytes.AsSpan(o, size)); }
        public void Set(int x, int y, int z, int layer, int mip, Color c) { int o = PixelOffset(x, y, z, layer, mip, out int size); PixelCodec.Write(Format, Bytes.AsSpan(o, size), c); }

        public Color[] GetLevel(int layer, int mip)
        {
            int n = WidthAt(mip) * HeightAt(mip) * DepthAt(mip), o = PixelOffset(0, 0, 0, layer, mip, out int size); var r = new Color[n]; for (int i = 0; i < n; i++) r[i] = PixelCodec.Read(Format, Bytes.AsSpan(o + i * size, size)); return r;
        }
        public Color32[] GetLevel32(int layer, int mip)
        {
            int n = WidthAt(mip) * HeightAt(mip) * DepthAt(mip), o = PixelOffset(0, 0, 0, layer, mip, out int size); var r = new Color32[n];
            if (Format == TextureFormat.RGBA32) System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Color32>(Bytes.AsSpan(o, n * 4)).CopyTo(r); else for (int i = 0; i < n; i++) r[i] = PixelCodec.Read(Format, Bytes.AsSpan(o + i * size, size));
            return r;
        }
        public void SetLevel(Color[] c, int layer, int mip)
        {
            int n = WidthAt(mip) * HeightAt(mip) * DepthAt(mip), o = PixelOffset(0, 0, 0, layer, mip, out int size); if (c.Length < n) throw new UnityException("SetPixels: array size must be at least " + n + " but is " + c.Length);
            if (Format == TextureFormat.RGBAFloat) System.Runtime.InteropServices.MemoryMarshal.Cast<Color, byte>(c.AsSpan(0, n)).CopyTo(Bytes.AsSpan(o)); else for (int i = 0; i < n; i++) PixelCodec.Write(Format, Bytes.AsSpan(o + i * size, size), c[i]);
        }
        public void SetLevel32(Color32[] c, int layer, int mip)
        {
            int n = WidthAt(mip) * HeightAt(mip) * DepthAt(mip), o = PixelOffset(0, 0, 0, layer, mip, out int size); if (c.Length < n) throw new UnityException("SetPixels32: array size must be at least " + n + " but is " + c.Length);
            if (Format == TextureFormat.RGBA32) System.Runtime.InteropServices.MemoryMarshal.Cast<Color32, byte>(c.AsSpan(0, n)).CopyTo(Bytes.AsSpan(o)); else for (int i = 0; i < n; i++) PixelCodec.Write(Format, Bytes.AsSpan(o + i * size, size), c[i]);
        }
        public void SetData<T>(T[] data, int layer, int mip, int start) where T : struct
        {
            var src = System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan(start)); var dst = Level(layer, mip);
            if (src.Length < dst.Length) throw new UnityException("SetPixelData: source has " + src.Length + " bytes but mip " + mip + " needs " + dst.Length); src.Slice(0, dst.Length).CopyTo(dst);
        }
        public PixelStore Copy() { var c = new PixelStore(Format, Width, Height, Depth, Layers, Mips); Bytes.CopyTo(c.Bytes, 0); return c; }
    }

    internal static class PixelCodec
    {
        static ushort U16(ReadOnlySpan<byte> b, int i) => System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(i * 2));
        static float F16(ReadOnlySpan<byte> b, int i) => Mathf.HalfToFloat(U16(b, i));
        static float F32(ReadOnlySpan<byte> b, int i) => BitConverter.ToSingle(b.Slice(i * 4));
        static byte B(float v) => (byte)MathF.Round(Mathf.Clamp01(v) * 255f);
        static void P16(Span<byte> b, int i, ushort v) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(i * 2), v);
        static void P32(Span<byte> b, int i, float v) => BitConverter.TryWriteBytes(b.Slice(i * 4), v);
        static ushort N16(float v) => (ushort)MathF.Round(Mathf.Clamp01(v) * 65535f);

        public static Color Read(TextureFormat f, ReadOnlySpan<byte> b)
        {
            switch (f)
            {
                case TextureFormat.RGBA32: return new Color32(b[0], b[1], b[2], b[3]);
                case TextureFormat.ARGB32: return new Color32(b[1], b[2], b[3], b[0]);
                case TextureFormat.BGRA32: return new Color32(b[2], b[1], b[0], b[3]);
                case TextureFormat.RGB24: return new Color32(b[0], b[1], b[2], 255);
                case TextureFormat.Alpha8: return new Color(1f, 1f, 1f, b[0] / 255f);
                case TextureFormat.R8: return new Color(b[0] / 255f, 0f, 0f, 1f);
                case TextureFormat.RG16: return new Color(b[0] / 255f, b[1] / 255f, 0f, 1f);
                case TextureFormat.R16: return new Color(U16(b, 0) / 65535f, 0f, 0f, 1f);
                case TextureFormat.RG32: return new Color(U16(b, 0) / 65535f, U16(b, 1) / 65535f, 0f, 1f);
                case TextureFormat.RGBA64: return new Color(U16(b, 0) / 65535f, U16(b, 1) / 65535f, U16(b, 2) / 65535f, U16(b, 3) / 65535f);
                case TextureFormat.RHalf: return new Color(F16(b, 0), 0f, 0f, 1f);
                case TextureFormat.RGHalf: return new Color(F16(b, 0), F16(b, 1), 0f, 1f);
                case TextureFormat.RGBAHalf: return new Color(F16(b, 0), F16(b, 1), F16(b, 2), F16(b, 3));
                case TextureFormat.RFloat: return new Color(F32(b, 0), 0f, 0f, 1f);
                case TextureFormat.RGFloat: return new Color(F32(b, 0), F32(b, 1), 0f, 1f);
                case TextureFormat.RGBAFloat: return new Color(F32(b, 0), F32(b, 1), F32(b, 2), F32(b, 3));
                case TextureFormat.RGB565: { int v = U16(b, 0); return new Color((v >> 11) / 31f, (v >> 5 & 63) / 63f, (v & 31) / 31f, 1f); }
                default: throw new NotSupportedException("Reading pixels of format " + f + " is not supported by the runner.");
            }
        }
        public static void Write(TextureFormat f, Span<byte> b, Color c)
        {
            switch (f)
            {
                case TextureFormat.RGBA32: b[0] = B(c.r); b[1] = B(c.g); b[2] = B(c.b); b[3] = B(c.a); return;
                case TextureFormat.ARGB32: b[1] = B(c.r); b[2] = B(c.g); b[3] = B(c.b); b[0] = B(c.a); return;
                case TextureFormat.BGRA32: b[2] = B(c.r); b[1] = B(c.g); b[0] = B(c.b); b[3] = B(c.a); return;
                case TextureFormat.RGB24: b[0] = B(c.r); b[1] = B(c.g); b[2] = B(c.b); return;
                case TextureFormat.Alpha8: b[0] = B(c.a); return;
                case TextureFormat.R8: b[0] = B(c.r); return;
                case TextureFormat.RG16: b[0] = B(c.r); b[1] = B(c.g); return;
                case TextureFormat.R16: P16(b, 0, N16(c.r)); return;
                case TextureFormat.RG32: P16(b, 0, N16(c.r)); P16(b, 1, N16(c.g)); return;
                case TextureFormat.RGBA64: P16(b, 0, N16(c.r)); P16(b, 1, N16(c.g)); P16(b, 2, N16(c.b)); P16(b, 3, N16(c.a)); return;
                case TextureFormat.RHalf: P16(b, 0, Mathf.FloatToHalf(c.r)); return;
                case TextureFormat.RGHalf: P16(b, 0, Mathf.FloatToHalf(c.r)); P16(b, 1, Mathf.FloatToHalf(c.g)); return;
                case TextureFormat.RGBAHalf: P16(b, 0, Mathf.FloatToHalf(c.r)); P16(b, 1, Mathf.FloatToHalf(c.g)); P16(b, 2, Mathf.FloatToHalf(c.b)); P16(b, 3, Mathf.FloatToHalf(c.a)); return;
                case TextureFormat.RFloat: P32(b, 0, c.r); return;
                case TextureFormat.RGFloat: P32(b, 0, c.r); P32(b, 1, c.g); return;
                case TextureFormat.RGBAFloat: P32(b, 0, c.r); P32(b, 1, c.g); P32(b, 2, c.b); P32(b, 3, c.a); return;
                case TextureFormat.RGB565: P16(b, 0, (ushort)((int)MathF.Round(Mathf.Clamp01(c.r) * 31f) << 11 | (int)MathF.Round(Mathf.Clamp01(c.g) * 63f) << 5 | (int)MathF.Round(Mathf.Clamp01(c.b) * 31f))); return;
                default: throw new NotSupportedException("Writing pixels of format " + f + " is not supported by the runner.");
            }
        }
    }
}
