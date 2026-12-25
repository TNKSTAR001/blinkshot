using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace PrairieStatic.Runner
{
    /// <summary>Sizes and correspondences of the pixel formats the shim knows.</summary>
    internal static class Formats
    {
        /// <summary>Block edge in texels and bytes per block; uncompressed formats have 1-texel blocks.</summary>
        public static void Block(TextureFormat f, out int edge, out int bytes)
        {
            edge = 1;
            switch (f)
            {
                case TextureFormat.Alpha8: case TextureFormat.R8: bytes = 1; return;
                case TextureFormat.R16: case TextureFormat.RHalf: case TextureFormat.RG16: case TextureFormat.RGB565: case TextureFormat.RGBA4444: case TextureFormat.ARGB4444: bytes = 2; return;
                case TextureFormat.RGB24: bytes = 3; return;
                case TextureFormat.RGBA32: case TextureFormat.ARGB32: case TextureFormat.BGRA32: case TextureFormat.RGHalf: case TextureFormat.RG32: case TextureFormat.RFloat: case TextureFormat.RGB9e5Float: bytes = 4; return;
                case TextureFormat.RGB48: bytes = 6; return;
                case TextureFormat.RGBAHalf: case TextureFormat.RGBA64: case TextureFormat.RGFloat: bytes = 8; return;
                case TextureFormat.RGBAFloat: bytes = 16; return;
                case TextureFormat.DXT1: case TextureFormat.BC4: case TextureFormat.ETC2_RGB: case TextureFormat.ETC2_RGBA1: case TextureFormat.EAC_R: edge = 4; bytes = 8; return;
                case TextureFormat.DXT5: case TextureFormat.BC5: case TextureFormat.BC6H: case TextureFormat.BC7: case TextureFormat.ETC2_RGBA8: case TextureFormat.EAC_RG: case TextureFormat.ASTC_4x4: edge = 4; bytes = 16; return;
                case TextureFormat.ASTC_5x5: edge = 5; bytes = 16; return;
                case TextureFormat.ASTC_6x6: edge = 6; bytes = 16; return;
                case TextureFormat.ASTC_8x8: edge = 8; bytes = 16; return;
                case TextureFormat.ASTC_10x10: edge = 10; bytes = 16; return;
                case TextureFormat.ASTC_12x12: edge = 12; bytes = 16; return;
                default: throw new NotSupportedException("Texture format " + f + " is not supported by the runner.");
            }
        }
        public static bool IsCompressed(TextureFormat f) { Block(f, out int edge, out _); return edge > 1; }
        public static int SliceBytes(TextureFormat f, int width, int height) { Block(f, out int e, out int b); return ((width + e - 1) / e) * ((height + e - 1) / e) * b; }
        public static int MipCount(int width, int height, int depth = 1) { int m = Math.Max(width, Math.Max(height, depth)), n = 1; while (m > 1) { m >>= 1; n++; } return n; }

        /// <summary>Formats whose sRGB variant exists in hardware. Everything else is always linear.</summary>
        public static bool HasSrgb(TextureFormat f)
        {
            switch (f)
            {
                case TextureFormat.RGB24: case TextureFormat.RGBA32: case TextureFormat.ARGB32: case TextureFormat.BGRA32: case TextureFormat.DXT1: case TextureFormat.DXT5: case TextureFormat.BC7:
                case TextureFormat.ETC2_RGB: case TextureFormat.ETC2_RGBA1: case TextureFormat.ETC2_RGBA8:
                case TextureFormat.ASTC_4x4: case TextureFormat.ASTC_5x5: case TextureFormat.ASTC_6x6: case TextureFormat.ASTC_8x8: case TextureFormat.ASTC_10x10: case TextureFormat.ASTC_12x12: return true;
                default: return false;
            }
        }

        public static TextureFormat ToTexture(GraphicsFormat f, out bool srgb)
        {
            srgb = f == GraphicsFormat.R8G8B8A8_SRGB || f == GraphicsFormat.R8G8B8_SRGB || f == GraphicsFormat.B8G8R8A8_SRGB || f == GraphicsFormat.R8_SRGB || f == GraphicsFormat.R8G8_SRGB;
            switch (f)
            {
                case GraphicsFormat.R8_SRGB: case GraphicsFormat.R8_UNorm: return TextureFormat.R8;
                case GraphicsFormat.R8G8_SRGB: case GraphicsFormat.R8G8_UNorm: return TextureFormat.RG16;
                case GraphicsFormat.R8G8B8_SRGB: case GraphicsFormat.R8G8B8_UNorm: return TextureFormat.RGB24;
                case GraphicsFormat.R8G8B8A8_SRGB: case GraphicsFormat.R8G8B8A8_UNorm: return TextureFormat.RGBA32;
                case GraphicsFormat.B8G8R8A8_SRGB: case GraphicsFormat.B8G8R8A8_UNorm: return TextureFormat.BGRA32;
                case GraphicsFormat.R16_UNorm: return TextureFormat.R16; case GraphicsFormat.R16G16_UNorm: return TextureFormat.RG32; case GraphicsFormat.R16G16B16A16_UNorm: return TextureFormat.RGBA64;
                case GraphicsFormat.R16_SFloat: return TextureFormat.RHalf; case GraphicsFormat.R16G16_SFloat: return TextureFormat.RGHalf; case GraphicsFormat.R16G16B16A16_SFloat: return TextureFormat.RGBAHalf;
                case GraphicsFormat.R32_SFloat: return TextureFormat.RFloat; case GraphicsFormat.R32G32_SFloat: return TextureFormat.RGFloat; case GraphicsFormat.R32G32B32A32_SFloat: return TextureFormat.RGBAFloat;
                case GraphicsFormat.E5B9G9R9_UFloatPack32: return TextureFormat.RGB9e5Float; case GraphicsFormat.R5G6B5_UNormPack16: return TextureFormat.RGB565;
                default: throw new NotSupportedException("GraphicsFormat " + f + " is not supported for textures by the runner.");
            }
        }
        public static GraphicsFormat FromTexture(TextureFormat f, bool srgb)
        {
            switch (f)
            {
                case TextureFormat.R8: case TextureFormat.Alpha8: return GraphicsFormat.R8_UNorm; case TextureFormat.RG16: return GraphicsFormat.R8G8_UNorm;
                case TextureFormat.RGB24: return srgb ? GraphicsFormat.R8G8B8_SRGB : GraphicsFormat.R8G8B8_UNorm; case TextureFormat.RGBA32: case TextureFormat.ARGB32: return srgb ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm;
                case TextureFormat.BGRA32: return srgb ? GraphicsFormat.B8G8R8A8_SRGB : GraphicsFormat.B8G8R8A8_UNorm;
                case TextureFormat.R16: return GraphicsFormat.R16_UNorm; case TextureFormat.RG32: return GraphicsFormat.R16G16_UNorm; case TextureFormat.RGBA64: return GraphicsFormat.R16G16B16A16_UNorm;
                case TextureFormat.RHalf: return GraphicsFormat.R16_SFloat; case TextureFormat.RGHalf: return GraphicsFormat.R16G16_SFloat; case TextureFormat.RGBAHalf: return GraphicsFormat.R16G16B16A16_SFloat;
                case TextureFormat.RFloat: return GraphicsFormat.R32_SFloat; case TextureFormat.RGFloat: return GraphicsFormat.R32G32_SFloat; case TextureFormat.RGBAFloat: return GraphicsFormat.R32G32B32A32_SFloat;
                case TextureFormat.RGB9e5Float: return GraphicsFormat.E5B9G9R9_UFloatPack32; case TextureFormat.RGB565: return GraphicsFormat.R5G6B5_UNormPack16;
                default: return GraphicsFormat.None;
            }
        }

        public static RenderTextureFormat ToRenderTexture(GraphicsFormat f, out bool srgb)
        {
            srgb = f == GraphicsFormat.R8G8B8A8_SRGB || f == GraphicsFormat.B8G8R8A8_SRGB;
            switch (f)
            {
                case GraphicsFormat.R8G8B8A8_SRGB: case GraphicsFormat.R8G8B8A8_UNorm: return RenderTextureFormat.ARGB32;
                case GraphicsFormat.B8G8R8A8_SRGB: case GraphicsFormat.B8G8R8A8_UNorm: return RenderTextureFormat.BGRA32;
                case GraphicsFormat.R8_UNorm: return RenderTextureFormat.R8; case GraphicsFormat.R8G8_UNorm: return RenderTextureFormat.RG16;
                case GraphicsFormat.R16_UNorm: return RenderTextureFormat.R16; case GraphicsFormat.R16G16_UNorm: return RenderTextureFormat.RG32; case GraphicsFormat.R16G16B16A16_UNorm: return RenderTextureFormat.ARGB64;
                case GraphicsFormat.R16_SFloat: return RenderTextureFormat.RHalf; case GraphicsFormat.R16G16_SFloat: return RenderTextureFormat.RGHalf; case GraphicsFormat.R16G16B16A16_SFloat: return RenderTextureFormat.ARGBHalf;
                case GraphicsFormat.R32_SFloat: return RenderTextureFormat.RFloat; case GraphicsFormat.R32G32_SFloat: return RenderTextureFormat.RGFloat; case GraphicsFormat.R32G32B32A32_SFloat: return RenderTextureFormat.ARGBFloat;
                case GraphicsFormat.B10G11R11_UFloatPack32: return RenderTextureFormat.RGB111110Float; case GraphicsFormat.A2B10G10R10_UNormPack32: return RenderTextureFormat.ARGB2101010; case GraphicsFormat.R5G6B5_UNormPack16: return RenderTextureFormat.RGB565;
                case GraphicsFormat.None: case GraphicsFormat.D16_UNorm: case GraphicsFormat.D24_UNorm: case GraphicsFormat.D24_UNorm_S8_UInt: case GraphicsFormat.D32_SFloat: case GraphicsFormat.D32_SFloat_S8_UInt: return RenderTextureFormat.Depth;
                default: throw new NotSupportedException("GraphicsFormat " + f + " is not supported for render textures by the runner.");
            }
        }
        public static GraphicsFormat FromRenderTexture(RenderTextureFormat f, bool srgb)
        {
            switch (f)
            {
                case RenderTextureFormat.ARGB32: case RenderTextureFormat.Default: return srgb ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm;
                case RenderTextureFormat.BGRA32: return srgb ? GraphicsFormat.B8G8R8A8_SRGB : GraphicsFormat.B8G8R8A8_UNorm;
                case RenderTextureFormat.R8: return GraphicsFormat.R8_UNorm; case RenderTextureFormat.RG16: return GraphicsFormat.R8G8_UNorm; case RenderTextureFormat.R16: return GraphicsFormat.R16_UNorm;
                case RenderTextureFormat.RG32: return GraphicsFormat.R16G16_UNorm; case RenderTextureFormat.ARGB64: return GraphicsFormat.R16G16B16A16_UNorm;
                case RenderTextureFormat.RHalf: return GraphicsFormat.R16_SFloat; case RenderTextureFormat.RGHalf: return GraphicsFormat.R16G16_SFloat; case RenderTextureFormat.ARGBHalf: return GraphicsFormat.R16G16B16A16_SFloat;
                case RenderTextureFormat.RFloat: return GraphicsFormat.R32_SFloat; case RenderTextureFormat.RGFloat: return GraphicsFormat.R32G32_SFloat; case RenderTextureFormat.ARGBFloat: return GraphicsFormat.R32G32B32A32_SFloat;
                case RenderTextureFormat.RGB111110Float: case RenderTextureFormat.DefaultHDR: return GraphicsFormat.B10G11R11_UFloatPack32; case RenderTextureFormat.ARGB2101010: return GraphicsFormat.A2B10G10R10_UNormPack32;
                case RenderTextureFormat.RGB565: return GraphicsFormat.R5G6B5_UNormPack16;
                default: return GraphicsFormat.None;
            }
        }
        /// <summary>Only 8-bit colour targets can encode sRGB on write.</summary>
        public static bool CanEncodeSrgb(RenderTextureFormat f) => f == RenderTextureFormat.ARGB32 || f == RenderTextureFormat.Default || f == RenderTextureFormat.BGRA32;
        public static bool IsDepth(RenderTextureFormat f) => f == RenderTextureFormat.Depth || f == RenderTextureFormat.Shadowmap;
        public static GraphicsFormat DepthFormat(int bits) => bits <= 0 ? GraphicsFormat.None : bits <= 16 ? GraphicsFormat.D16_UNorm : bits <= 24 ? GraphicsFormat.D24_UNorm_S8_UInt : GraphicsFormat.D32_SFloat_S8_UInt;
        public static int DepthBits(GraphicsFormat f) { switch (f) { case GraphicsFormat.None: return 0; case GraphicsFormat.D16_UNorm: return 16; case GraphicsFormat.D24_UNorm: case GraphicsFormat.D24_UNorm_S8_UInt: return 24; default: return 32; } }
    }
}
