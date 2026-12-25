using System;
using System.IO;
using System.IO.Compression;
using PrairieStatic.Runner.Gles;
using UnityEngine;
using GL = PrairieStatic.Runner.Gles.Gl;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>An sRGB framebuffer without a window, and a way to get its pixels into a file.</summary>
    internal sealed unsafe class Offscreen : IDisposable
    {
        EglContext context; uint texture, target; public int Width { get; private set; } public int Height { get; private set; } public string Device { get; private set; }

        public Offscreen(int width, int height) { Open(); Resize(width, height); }
        void Open() { context = EglContext.CreateHeadless(false); Device = System.Runtime.InteropServices.Marshal.PtrToStringAnsi((IntPtr)GL.glGetString(GL.RENDERER)); }
        public void Resize(int width, int height)
        {
            if (width == Width && height == Height && target != 0) return; Width = width; Height = height; uint t, f; if (texture != 0) { t = texture; GL.glDeleteTextures(1, &t); f = target; GL.glDeleteFramebuffers(1, &f); }
            GL.glGenTextures(1, &t); texture = t; GL.glBindTexture(GL.TEXTURE_2D, t); GL.glTexStorage2D(GL.TEXTURE_2D, 1, GL.SRGB8_ALPHA8, width, height); GL.glGenFramebuffers(1, &f); target = f; GL.glBindFramebuffer(GL.FRAMEBUFFER, f); GL.glFramebufferTexture2D(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, t, 0); GL.glBindTexture(GL.TEXTURE_2D, 0);
            if (GL.glCheckFramebufferStatus(GL.FRAMEBUFFER) != GL.FRAMEBUFFER_COMPLETE) throw new InvalidOperationException("No sRGB framebuffer.");
        }
        /// <summary>Throws the context away with everything in it, as a phone may do while the game is in the background.</summary>
        public void Lose() { context.Dispose(); texture = target = 0; int w = Width, h = Height; Open(); Resize(w, h); }
        public void Clear(Color srgb) { GL.glBindFramebuffer(GL.FRAMEBUFFER, target); Color c = srgb.linear; float* v = stackalloc float[] { c.r, c.g, c.b, 1f }; GL.glDisable(GL.SCISSOR_TEST); GL.glColorMask(1, 1, 1, 1); GL.glClearBufferfv(GL.COLOR, 0, v); }
        /// <summary>RGBA, bottom row first.</summary>
        public byte[] Read() { var b = new byte[Width * Height * 4]; GL.glBindFramebuffer(GL.FRAMEBUFFER, target); GL.glPixelStorei(0x0D05, 1); fixed (byte* p = b) GL.glReadPixels(0, 0, Width, Height, GL.RGBA, GL.UNSIGNED_BYTE, p); uint e = GL.glGetError(); if (e != 0) throw new InvalidOperationException("GL error 0x" + e.ToString("X")); return b; }
        public void Dispose() => context.Dispose();

        public void Save(string path)
        {
            byte[] b = Read(); var raw = new byte[Height * (Width * 3 + 1)]; int o = 0; for (int y = Height - 1; y >= 0; y--) { raw[o++] = 0; int i = y * Width * 4; for (int x = 0; x < Width; x++, i += 4) { raw[o++] = b[i]; raw[o++] = b[i + 1]; raw[o++] = b[i + 2]; } }
            using var f = File.Create(path); f.Write(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10 }); var head = new byte[13]; Big(head, 0, Width); Big(head, 4, Height); head[8] = 8; head[9] = 2; Chunk(f, "IHDR", head); using var m = new MemoryStream(); using (var z = new ZLibStream(m, CompressionLevel.Fastest, true)) z.Write(raw); Chunk(f, "IDAT", m.ToArray()); Chunk(f, "IEND", Array.Empty<byte>());
        }
        static void Big(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
        static readonly uint[] Table = MakeTable(); static uint[] MakeTable() { var t = new uint[256]; for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ c >> 1 : c >> 1; t[i] = c; } return t; }
        static void Chunk(Stream f, string kind, byte[] data)
        {
            var n = new byte[4]; Big(n, 0, data.Length); f.Write(n); var k = System.Text.Encoding.ASCII.GetBytes(kind); f.Write(k); f.Write(data); uint c = 0xffffffff; foreach (byte x in k) c = Table[(c ^ x) & 255] ^ c >> 8; foreach (byte x in data) c = Table[(c ^ x) & 255] ^ c >> 8; Big(n, 0, (int)~c); f.Write(n);
        }
    }
}
