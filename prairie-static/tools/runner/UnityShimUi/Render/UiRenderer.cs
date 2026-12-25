using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>Uploads canvas streams and draws them. Works inside whatever GL context is current and expects the target framebuffer to be bound.</summary>
    internal static unsafe class UiRenderer
    {
        sealed class Buffers { public uint Vertices, Indices, Uniforms, Layout; public int Version = -1, Epoch; }

        const int ClipBytes = CanvasStream.PageSize * 32, StyleBytes = CanvasStream.PageSize * 48;
        static uint program, font; static int epoch = 1, uMatrix, uAlpha, uImage, uFont, uSpread, uEncode, uOuterRect, uOuterSoft; static float[] table = new float[(ClipBytes + StyleBytes) / 4]; static readonly Dictionary<int, uint> Samplers = new Dictionary<int, uint>(); static readonly List<Buffers> Everyone = new List<Buffers>();
        static Matrix4x4 screen; static Texture bound; static uint boundName; static uint boundSampler; static readonly CustomDraws Customs = new CustomDraws();

        /// <summary>GL names died with the context: drop them without deleting.</summary>
        public static void Forget() { program = font = 0; epoch++; Samplers.Clear(); Everyone.Clear(); }

        static void Prepare()
        {
            if (program != 0) return; Gl.Load(); while (Gl.GetError() != 0) { }
            program = Gl.Link(Gl.Compile(Gl.VertexShader, UiShaders.Vertex), Gl.Compile(Gl.FragmentShader, UiShaders.Fragment)); uMatrix = Gl.Uniform(program, "uMatrix"); uAlpha = Gl.Uniform(program, "uAlpha"); uImage = Gl.Uniform(program, "uImage"); uFont = Gl.Uniform(program, "uFont"); uSpread = Gl.Uniform(program, "uSpread"); uEncode = Gl.Uniform(program, "uEncode"); uOuterRect = Gl.Uniform(program, "uOuterRect"); uOuterSoft = Gl.Uniform(program, "uOuterSoft");
            Gl.Block(program, "Clips", 0); Gl.Block(program, "Styles", 1);
            var data = FontData.Shared; byte[] texels = data.Unpack(); font = Gl.Gen(Gl.GenTextures); Gl.ActiveTexture(Gl.Texture0 + 1); Gl.BindTexture(Gl.Texture2D, font); Gl.TexStorage2D(Gl.Texture2D, 1, Gl.R8, data.Width, data.Height); Gl.PixelStorei(Gl.UnpackAlignment, 1); Gl.PixelStorei(Gl.UnpackRowLength, 0);
            fixed (byte* p = texels) Gl.TexSubImage2D(Gl.Texture2D, 0, 0, 0, data.Width, data.Height, Gl.Red, Gl.UnsignedByte, p); Gl.PixelStorei(Gl.UnpackAlignment, 4);
            Gl.TexParameteri(Gl.Texture2D, Gl.MinFilter, (int)Gl.Linear); Gl.TexParameteri(Gl.Texture2D, Gl.MagFilter, (int)Gl.Linear); Gl.TexParameteri(Gl.Texture2D, Gl.WrapS, (int)Gl.ClampToEdge); Gl.TexParameteri(Gl.Texture2D, Gl.WrapT, (int)Gl.ClampToEdge);
            uint error = Gl.GetError(); if (error != 0) throw new InvalidOperationException("Interface renderer setup failed with GL error 0x" + error.ToString("X") + ".");
        }

        public static void Draw(List<Canvas> order, int width, int height, bool srgb, ref UiStats stats)
        {
            bool any = false; for (int i = 0; i < order.Count; i++) if (order[i].live && order[i].stream.batchCount > 0) { any = true; break; } if (!any) return; Prepare(); FreeUnused();
            screen = Matrix4x4.identity; screen.m00 = 2f / width; screen.m11 = 2f / height; screen.m03 = -1f; screen.m13 = -1f; screen.m22 = 0f;
            Gl.Viewport(0, 0, width, height); State(srgb);
            for (int i = 0; i < order.Count; i++)
            {
                var c = order[i]; if (!c.live) continue; Matrix4x4 view = screen; if (c.renderMode != RenderMode.ScreenSpaceOverlay) { var cam = c.rootCanvas.worldCamera; if (!cam) cam = Camera.main; if (cam) { if (cam.targetTexture) continue; view = cam.projectionMatrix * cam.worldToCameraMatrix; } else if (c.renderMode == RenderMode.WorldSpace) continue; }
                float alpha = c.isRootCanvas ? 1f : UiSystem.InheritedAlpha(c.go.tr.parentTr); Canvases(c, view, alpha, CanvasStream.Clip.None, srgb, ref stats);
            }
            // Leave the plain state behind that a fresh context has, so the next user can assume it.
            Gl.BindVertexArray(0); Gl.UseProgram(0); Gl.Disable(Gl.Blend); Gl.DepthMask(1); Gl.ActiveTexture(Gl.Texture0 + 1); Gl.BindTexture(Gl.Texture2D, 0); Gl.BindSampler(1, 0); Gl.ActiveTexture(Gl.Texture0); Gl.BindTexture(Gl.Texture2D, 0); Gl.BindSampler(0, 0); Gl.BindBuffer(Gl.ArrayBuffer, 0); Gl.BindBuffer(Gl.UniformBuffer, 0); bound = null; boundName = 0;
        }

        static void State(bool srgb)
        {
            Gl.UseProgram(program); Gl.Enable(Gl.Blend); Gl.BlendEquation(Gl.FuncAdd); Gl.BlendFuncSeparate(Gl.One, Gl.OneMinusSrcAlpha, Gl.One, Gl.OneMinusSrcAlpha); Gl.Disable(Gl.DepthTest); Gl.Disable(Gl.CullFace); Gl.Disable(Gl.ScissorTest); Gl.Disable(Gl.StencilTest); Gl.Disable(Gl.PolygonOffsetFill); Gl.DepthMask(0); Gl.ColorMask(1, 1, 1, 1);
            Gl.Uniform1i(uImage, 0); Gl.Uniform1i(uFont, 1); Gl.Uniform1f(uSpread, FontData.Shared.Spread * 2f); Gl.Uniform1i(uEncode, srgb ? 0 : 1); Gl.ActiveTexture(Gl.Texture0 + 1); Gl.BindTexture(Gl.Texture2D, font); Gl.BindSampler(1, 0); Gl.ActiveTexture(Gl.Texture0); bound = null; boundName = 0; boundSampler = uint.MaxValue;
        }

        static void Canvases(Canvas canvas, in Matrix4x4 view, float alpha, CanvasStream.Clip outer, bool srgb, ref UiStats stats)
        {
            var s = canvas.stream; if (s.batchCount == 0) return; var g = canvas.rt.group; if (!ReferenceEquals(g, null)) alpha = g.ignoreParentGroups ? g.alpha : alpha * g.alpha; if (alpha <= 0.001f) return;
            var b = Upload(s); Matrix4x4 matrix = view * canvas.rt.LocalToWorld; stats.Vertices += s.vertexCount; bool fresh = true; int clipPage = -1, stylePage = -1, clipPages = (s.clipCount + CanvasStream.PageSize - 1) / CanvasStream.PageSize;
            for (int i = 0; i < s.batchCount; i++)
            {
                ref CanvasStream.Batch d = ref s.batches[i];
                if (!ReferenceEquals(d.Nested, null)) { if (d.Nested.live) Canvases(d.Nested, view, alpha * d.Alpha, Outer(canvas, d.Nested, s.clips[d.Clip], outer), srgb, ref stats); fresh = true; continue; }
                if (d.Count == 0) continue;
                if (d.Material != null) { if (Customs.Draw(s, d, matrix, d.Material, alpha)) { stats.DrawCalls++; State(srgb); } fresh = true; continue; }
                if (fresh)
                {
                    fresh = false; clipPage = stylePage = -1; Gl.BindVertexArray(b.Layout); Matrix4x4 m = matrix; Gl.UniformMatrix4fv(uMatrix, 1, 0, (float*)&m); Gl.Uniform1f(uAlpha, alpha); Gl.Uniform4f(uOuterRect, outer.X0, outer.Y0, outer.X1, outer.Y1); Gl.Uniform4f(uOuterSoft, outer.Kx, outer.Ky, outer.Bias, 0f);
                }
                int cp = Math.Max(0, d.ClipPage), sp = Math.Max(0, d.StylePage); if (cp != clipPage) { clipPage = cp; Gl.BindBufferRange(Gl.UniformBuffer, 0, b.Uniforms, (IntPtr)(cp * ClipBytes), (IntPtr)ClipBytes); } if (sp != stylePage) { stylePage = sp; Gl.BindBufferRange(Gl.UniformBuffer, 1, b.Uniforms, (IntPtr)(clipPages * ClipBytes + sp * StyleBytes), (IntPtr)StyleBytes); }
                if (d.Texture != null) Bind(d.Texture); Gl.DrawElements(Gl.Triangles, d.Count, Gl.UnsignedInt, (IntPtr)(d.First * 4)); stats.DrawCalls++;
            }
        }

        /// <summary>The clip around a nested canvas, brought into its own space.</summary>
        static CanvasStream.Clip Outer(Canvas parent, Canvas child, CanvasStream.Clip inner, in CanvasStream.Clip outer)
        {
            var c = inner; bool none = c.X0 <= -1e8f, above = outer.X0 > -1e8f; if (above) { if (none) c = outer; else { c.X0 = Mathf.Max(c.X0, outer.X0); c.Y0 = Mathf.Max(c.Y0, outer.Y0); c.X1 = Mathf.Min(c.X1, outer.X1); c.Y1 = Mathf.Min(c.Y1, outer.Y1); } } if (none && !above) return c;
            Matrix4x4 m = child.rt.worldToLocalMatrix * parent.rt.LocalToWorld; Vector3 a = m.MultiplyPoint3x4(new Vector3(c.X0, c.Y0)), b = m.MultiplyPoint3x4(new Vector3(c.X1, c.Y1)); float k = Mathf.Max(1e-6f, Mathf.Sqrt(m.m00 * m.m00 + m.m10 * m.m10)); c.X0 = Mathf.Min(a.x, b.x); c.X1 = Mathf.Max(a.x, b.x); c.Y0 = Mathf.Min(a.y, b.y); c.Y1 = Mathf.Max(a.y, b.y); c.Kx /= k; c.Ky /= k; return c;
        }

        static void Bind(Texture t)
        {
            uint name = (uint)t.GetNativeTexturePtr(), sampler = Sampler(t); if (sampler != boundSampler) { boundSampler = sampler; Gl.BindSampler(0, sampler); } if (name == boundName && ReferenceEquals(bound, t)) return; bound = t; boundName = name; Gl.BindTexture(Gl.Texture2D, name);
        }
        /// <summary>Own sampler objects, so filtering is right whatever the texture object itself was set to.</summary>
        static uint Sampler(Texture t)
        {
            bool mips = t.mipmapCount > 1 && !(t is RenderTexture r && !r.useMipMap); int aniso = mips ? Mathf.Clamp(t.anisoLevel, 1, 8) : 1, key = (int)t.filterMode | (int)t.wrapModeU << 4 | (int)t.wrapModeV << 8 | (mips ? 1 << 12 : 0) | aniso << 16; if (Samplers.TryGetValue(key, out uint s)) return s;
            s = Gl.Gen(Gl.GenSamplers); bool point = t.filterMode == FilterMode.Point; uint min = !mips ? point ? Gl.Nearest : Gl.Linear : point ? Gl.NearestMipmapNearest : t.filterMode == FilterMode.Trilinear ? Gl.LinearMipmapLinear : Gl.LinearMipmapNearest;
            Gl.SamplerParameteri(s, Gl.MinFilter, (int)min); Gl.SamplerParameteri(s, Gl.MagFilter, (int)(point ? Gl.Nearest : Gl.Linear)); Gl.SamplerParameteri(s, Gl.WrapS, Wrap(t.wrapModeU)); Gl.SamplerParameteri(s, Gl.WrapT, Wrap(t.wrapModeV)); if (aniso > 1) { Gl.SamplerParameterf(s, Gl.MaxAnisotropy, aniso); while (Gl.GetError() != 0) { } } Samplers[key] = s; return s;
        }
        static int Wrap(TextureWrapMode m) => (int)(m == TextureWrapMode.Repeat ? Gl.Repeat : m == TextureWrapMode.Mirror ? Gl.MirroredRepeat : Gl.ClampToEdge);

        static Buffers Upload(CanvasStream s)
        {
            var b = s.gpu as Buffers; if (b == null || b.Epoch != epoch)
            {
                s.gpu = b = new Buffers { Epoch = epoch, Vertices = Gl.Gen(Gl.GenBuffers), Indices = Gl.Gen(Gl.GenBuffers), Uniforms = Gl.Gen(Gl.GenBuffers), Layout = Gl.Gen(Gl.GenVertexArrays) }; Everyone.Add(b);
                Gl.BindVertexArray(b.Layout); Gl.BindBuffer(Gl.ArrayBuffer, b.Vertices); Gl.BindBuffer(Gl.ElementArrayBuffer, b.Indices); for (uint i = 0; i < 4; i++) Gl.EnableVertexAttribArray(i);
                Gl.VertexAttribPointer(0, 2, Gl.Float, 0, 24, IntPtr.Zero); Gl.VertexAttribPointer(1, 2, Gl.Float, 0, 24, (IntPtr)8); Gl.VertexAttribPointer(2, 4, Gl.UnsignedByte, 1, 24, (IntPtr)16); Gl.VertexAttribIPointer(3, 4, Gl.UnsignedByte, 24, (IntPtr)20);
            }
            if (b.Version == s.version) return b; b.Version = s.version;
            Gl.BindVertexArray(b.Layout); Gl.BindBuffer(Gl.ArrayBuffer, b.Vertices); fixed (UiVertex* p = s.vertices) Gl.BufferData(Gl.ArrayBuffer, (IntPtr)(s.vertexCount * 24), p, Gl.DynamicDraw); Gl.BindBuffer(Gl.ElementArrayBuffer, b.Indices); fixed (int* p = s.indices) Gl.BufferData(Gl.ElementArrayBuffer, (IntPtr)(s.indexCount * 4), p, Gl.DynamicDraw);
            int cp = (s.clipCount + CanvasStream.PageSize - 1) / CanvasStream.PageSize, sp = (s.styles.Count + CanvasStream.PageSize - 1) / CanvasStream.PageSize, floats = (cp * ClipBytes + sp * StyleBytes) / 4; if (table.Length < floats) table = new float[floats];
            // Each page holds first all rectangles' pairs: rect, then softness.
            for (int i = 0; i < s.clipCount; i++) { ref CanvasStream.Clip c = ref s.clips[i]; int o = i * 8; table[o] = c.X0; table[o + 1] = c.Y0; table[o + 2] = c.X1; table[o + 3] = c.Y1; table[o + 4] = c.Kx; table[o + 5] = c.Ky; table[o + 6] = c.Bias; table[o + 7] = 0f; }
            for (int i = 0, o = cp * ClipBytes / 4; i < s.styles.Count; i++, o += 12) { var t = s.styles[i]; Set(o, t.Shape); Set(o + 4, new Vector4(t.UnderlaySoftness, 0f, 0f, 0f)); Set(o + 8, t.Outline); }
            Gl.BindBuffer(Gl.UniformBuffer, b.Uniforms); fixed (float* p = table) Gl.BufferData(Gl.UniformBuffer, (IntPtr)(floats * 4), p, Gl.DynamicDraw); return b;
        }
        static void Set(int o, Vector4 v) { table[o] = v.x; table[o + 1] = v.y; table[o + 2] = v.z; table[o + 3] = v.w; }

        /// <summary>Buffers of canvases that were destroyed.</summary>
        static void FreeUnused()
        {
            int alive = Canvas.Live.Count; if (Everyone.Count <= alive + 8) return;
            var used = new HashSet<Buffers>(); foreach (var c in Canvas.Live) if (c.stream.gpu is Buffers b) used.Add(b); for (int i = Everyone.Count - 1; i >= 0; i--) { var b = Everyone[i]; if (used.Contains(b)) continue; Gl.Delete(Gl.DeleteBuffers, ref b.Vertices); Gl.Delete(Gl.DeleteBuffers, ref b.Indices); Gl.Delete(Gl.DeleteBuffers, ref b.Uniforms); Gl.Delete(Gl.DeleteVertexArrays, ref b.Layout); b.Epoch = -1; Everyone.RemoveAt(i); }
        }
    }
}
