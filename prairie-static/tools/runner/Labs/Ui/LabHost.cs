using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using PrairieStatic.Runner;
using PrairieStatic.Runner.Gles;
using PrairieStatic.Runner.Ui;
using UnityEngine;

namespace PrairieStatic.UiLab
{
    /// <summary>An off-screen screen: a context without a window, one sRGB framebuffer and a way to get it into a file.</summary>
    static unsafe class LabHost
    {
        static EglContext context; static uint fbo, color; static int width, height; static uint backProgram, backVao; static Color32[] pixels;
        public static int Width => width; public static int Height => height;

        public static void Start(string resources)
        {
            context = EglContext.CreateHeadless(false); GraphicsBackend.Current = new CanvasOnlyBackend(); UiSystem.Install(); if (Directory.Exists(resources)) AssetLibrary.MountDirectory(resources); PlayerLoop.ThrowOnScriptError = true; RunnerHost.SetLogSink((t, m) => { if (t != LogType.Log) Console.WriteLine("[" + t + "] " + m); });
        }
        public static void Size(int w, int h, float dpi, Rect safe)
        {
            RunnerHost.ScreenWidth = w; RunnerHost.ScreenHeight = h; RunnerHost.Dpi = dpi; RunnerHost.SafeArea = safe; if (w == width && h == height) return; width = w; height = h; uint c = color, f = fbo; if (c != 0) { Gl.glDeleteTextures(1, &c); Gl.glDeleteFramebuffers(1, &f); }
            Gl.glGenTextures(1, &c); color = c; Gl.glBindTexture(Gl.TEXTURE_2D, color); Gl.glTexStorage2D(Gl.TEXTURE_2D, 1, 0x8C43 /* SRGB8_ALPHA8 */, w, h); Gl.glGenFramebuffers(1, &f); fbo = f; Gl.glBindFramebuffer(Gl.FRAMEBUFFER, fbo); Gl.glFramebufferTexture2D(Gl.FRAMEBUFFER, Gl.COLOR_ATTACHMENT0, Gl.TEXTURE_2D, color, 0);
            if (Gl.glCheckFramebufferStatus(Gl.FRAMEBUFFER) != Gl.FRAMEBUFFER_COMPLETE) throw new Exception("The lab's framebuffer is not complete.");
        }
        /// <summary>One frame of the canvas layer over a backdrop. scene 0: plain slate, 1: evening storm, 2: noon glare, 3: night.</summary>
        public static void Draw(int scene, float dt, bool present)
        {
            PlayerLoop.Update(dt); UiSystem.UpdateCanvases(); if (!present) return; Gl.glBindFramebuffer(Gl.FRAMEBUFFER, fbo); Gl.glViewport(0, 0, width, height); Backdrop.Draw(scene, width, height); UiSystem.Render(width, height, true);
        }
        public static UiStats Stats => UiSystem.Stats;
        public static void Save(string file, float scale = 1f)
        {
            byte[] raw = new byte[width * height * 4]; Gl.glBindFramebuffer(Gl.FRAMEBUFFER, fbo); fixed (byte* p = raw) Gl.glReadPixels(0, 0, width, height, 0x1908, 0x1401, p); uint e = Gl.glGetError(); if (e != 0) Console.WriteLine("GL error 0x" + e.ToString("X")); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))); Png.Write(file, raw, width, height, true);
        }
        public static byte[] Read() { byte[] raw = new byte[width * height * 4]; Gl.glBindFramebuffer(Gl.FRAMEBUFFER, fbo); fixed (byte* p = raw) Gl.glReadPixels(0, 0, width, height, 0x1908, 0x1401, p); return raw; }
    }

    /// <summary>
    /// Something to see the instruments against: a dusk storm in a few lines of shader, a glaring noon and a night. It stands in for the game's picture so that contrast can be judged; it is not the
    /// game's picture.
    /// </summary>
    static unsafe class Backdrop
    {
        static uint program, vao; static int uScene, uSize;
        const string Vertex = "#version 320 es\nout vec2 uv; void main(){ vec2 p = vec2(float((gl_VertexID<<1)&2), float(gl_VertexID&2)); uv = p; gl_Position = vec4(p*2.0-1.0,0.0,1.0); }";
        const string Fragment = "#version 320 es\nprecision highp float; in vec2 uv; out vec4 o; uniform int scene; uniform vec2 size;\n" +
            "float h(vec2 p){ return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5453); } float n(vec2 p){ vec2 i=floor(p),f=fract(p); f=f*f*(3.0-2.0*f); return mix(mix(h(i),h(i+vec2(1,0)),f.x),mix(h(i+vec2(0,1)),h(i+vec2(1,1)),f.x),f.y); }\n" +
            "float fbm(vec2 p){ float a=0.5,s=0.0; for(int i=0;i<6;i++){ s+=a*n(p); p=p*2.03+17.0; a*=0.5; } return s; }\n" +
            "void main(){ vec2 p=vec2((uv.x-0.5)*size.x/size.y,uv.y); if(scene==0){ o=vec4(0.0045,0.0062,0.0078,1); return; } float hz=0.40+0.006*fbm(vec2(p.x*6.0,1.0)); vec3 c;\n" +
            " if(uv.y>hz){ float t=(uv.y-hz)/(1.0-hz); float base=smoothstep(0.17,0.30,t+0.10*fbm(p*vec2(3.0,7.0))-0.06*exp(-pow((p.x+0.25)*3.0,2.0))); vec3 glow=mix(vec3(0.95,0.52,0.20),vec3(0.36,0.42,0.44),smoothstep(0.0,0.2,t)); vec3 cloud=mix(vec3(0.030,0.040,0.050),vec3(0.20,0.24,0.27),fbm(p*vec2(2.2,5.0)+3.0)*smoothstep(0.2,1.0,t)*1.5); c=mix(glow,cloud,base); float f=exp(-pow((p.x+0.30+0.05*sin(t*9.0))/(0.025+0.16*t),2.0))*(1.0-smoothstep(0.22,0.30,t)); c=mix(c,vec3(0.055,0.060,0.064),f*0.95); float r=smoothstep(0.35,0.9,p.x+0.2*fbm(vec2(p.x*20.0,t*2.0)))*(1.0-0.5*t); c=mix(c,vec3(0.12,0.14,0.15),r*0.7); }\n" +
            " else { float d=(hz-uv.y)/hz; float w=fbm(vec2(p.x*60.0/(0.15+d),1.0/(0.02+d)*2.0)); c=mix(vec3(0.42,0.30,0.13),vec3(0.16,0.12,0.05),w)*(0.45+0.6*d); float road=abs(p.x+0.05)-0.015-d*0.62; c=mix(vec3(0.05,0.05,0.052)*(0.8+0.5*fbm(p*90.0)),c,smoothstep(0.0,0.012,road)); if(abs(p.x+0.05)<0.004+d*0.012&&fract(1.6/(d+0.03))<0.55) c=vec3(0.5,0.42,0.18); }\n" +
            " if(scene==2){ c=uv.y>hz?mix(vec3(0.85,0.90,0.95),vec3(0.30,0.48,0.75),(uv.y-hz)/(1.0-hz)):c*2.6; } if(scene==3) c*=0.035; o=vec4(c,1.0); }";
        public static void Draw(int scene, int w, int h)
        {
            if (program == 0) { program = Link(); uint v; Gl.glGenVertexArrays(1, &v); vao = v; fixed (byte* a = Z("scene")) uScene = Gl.glGetUniformLocation(program, a); fixed (byte* a = Z("size")) uSize = Gl.glGetUniformLocation(program, a); }
            Gl.glDisable(Gl.BLEND); Gl.glDisable(0x0B71); Gl.glDisable(0x0B44); Gl.glDisable(0x0C11); Gl.glColorMask(1, 1, 1, 1); Gl.glUseProgram(program); Gl.glBindVertexArray(vao); Gl.glUniform1i(uScene, scene); Gl.glUniform2f(uSize, w, h); Gl.glDrawArrays(4, 0, 3); Gl.glBindVertexArray(0); Gl.glUseProgram(0);
        }
        static byte[] Z(string s) => System.Text.Encoding.ASCII.GetBytes(s + "\0");
        static uint Compile(uint kind, string text) { uint s = Gl.glCreateShader(kind); byte[] b = Z(text); int n = b.Length - 1; fixed (byte* p = b) { byte* q = p; Gl.glShaderSource(s, 1, &q, &n); } Gl.glCompileShader(s); int ok; Gl.glGetShaderiv(s, Gl.COMPILE_STATUS, &ok); if (ok == 0) { byte* log = stackalloc byte[2048]; int l; Gl.glGetShaderInfoLog(s, 2048, &l, log); throw new Exception(System.Text.Encoding.UTF8.GetString(log, l)); } return s; }
        static uint Link() { uint p = Gl.glCreateProgram(); Gl.glAttachShader(p, Compile(Gl.VERTEX_SHADER, Vertex)); Gl.glAttachShader(p, Compile(Gl.FRAGMENT_SHADER, Fragment)); Gl.glLinkProgram(p); return p; }
    }

    static class Png
    {
        static readonly uint[] Table = MakeTable(); static uint[] MakeTable() { var t = new uint[256]; for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[i] = c; } return t; }
        /// <summary>RGBA rows, bottom first when flipped. Written without alpha.</summary>
        public static void Write(string file, byte[] rgba, int w, int h, bool flip)
        {
            using var f = File.Create(file); f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }); var head = new byte[13]; Put(head, 0, w); Put(head, 4, h); head[8] = 8; head[9] = 2; Chunk(f, "IHDR", head);
            using var m = new MemoryStream(); using (var z = new ZLibStream(m, CompressionLevel.Fastest, true)) { var row = new byte[w * 3 + 1]; for (int y = 0; y < h; y++) { int s = (flip ? h - 1 - y : y) * w * 4; for (int x = 0; x < w; x++) { row[1 + x * 3] = rgba[s + x * 4]; row[2 + x * 3] = rgba[s + x * 4 + 1]; row[3 + x * 3] = rgba[s + x * 4 + 2]; } z.Write(row); } }
            Chunk(f, "IDAT", m.ToArray()); Chunk(f, "IEND", Array.Empty<byte>());
        }
        static void Put(byte[] b, int at, int v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
        static void Chunk(Stream f, string name, byte[] data) { var b = new byte[4]; Put(b, 0, data.Length); f.Write(b); var n = System.Text.Encoding.ASCII.GetBytes(name); f.Write(n); f.Write(data); uint c = 0xFFFFFFFF; foreach (byte x in n) c = Table[(c ^ x) & 255] ^ (c >> 8); foreach (byte x in data) c = Table[(c ^ x) & 255] ^ (c >> 8); Put(b, 0, (int)~c); f.Write(b); }
    }
}
