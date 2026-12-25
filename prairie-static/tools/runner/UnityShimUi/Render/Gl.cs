using System;
using System.Runtime.InteropServices;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>The OpenGL ES 3.2 entry points this layer uses, loaded straight from the system library so that it does not depend on the renderer's own binding.</summary>
    internal static unsafe class Gl
    {
        public const uint ArrayBuffer = 0x8892, ElementArrayBuffer = 0x8893, UniformBuffer = 0x8A11, DynamicDraw = 0x88E8, StaticDraw = 0x88E4, Float = 0x1406, UnsignedByte = 0x1401, UnsignedInt = 0x1405, Triangles = 4, Texture2D = 0x0DE1, Texture0 = 0x84C0,
            R8 = 0x8229, Red = 0x1903, MinFilter = 0x2801, MagFilter = 0x2800, WrapS = 0x2802, WrapT = 0x2803, Linear = 0x2601, Nearest = 0x2600, LinearMipmapLinear = 0x2703, LinearMipmapNearest = 0x2701, NearestMipmapNearest = 0x2700, ClampToEdge = 0x812F, Repeat = 0x2901, MirroredRepeat = 0x8370, MaxAnisotropy = 0x84FE,
            Blend = 0x0BE2, DepthTest = 0x0B71, CullFace = 0x0B44, ScissorTest = 0x0C11, StencilTest = 0x0B90, One = 1, OneMinusSrcAlpha = 0x0303, FuncAdd = 0x8006, VertexShader = 0x8B31, FragmentShader = 0x8B30, CompileStatus = 0x8B81, LinkStatus = 0x8B82, UnpackAlignment = 0x0CF5, UnpackRowLength = 0x0CF2, PolygonOffsetFill = 0x8037;

        static IntPtr library; static bool ready;
        public static delegate* unmanaged<int, uint*, void> GenBuffers, GenVertexArrays, GenTextures, GenSamplers, DeleteBuffers, DeleteVertexArrays, DeleteTextures, DeleteSamplers;
        public static delegate* unmanaged<uint, uint, void> BindBuffer, BindTexture, BindSampler, AttachShader; public static delegate* unmanaged<uint, void> BindVertexArray, ActiveTexture, UseProgram, CompileShader, LinkProgram, DeleteShader, DeleteProgram, Enable, Disable, BlendEquation, EnableVertexAttribArray;
        public static delegate* unmanaged<uint, IntPtr, void*, uint, void> BufferData; public static delegate* unmanaged<uint, uint, uint, IntPtr, IntPtr, void> BindBufferRange;
        public static delegate* unmanaged<uint, int, uint, byte, int, IntPtr, void> VertexAttribPointer; public static delegate* unmanaged<uint, int, uint, int, IntPtr, void> VertexAttribIPointer;
        public static delegate* unmanaged<uint, int, uint, int, int, void> TexStorage2D; public static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> TexSubImage2D;
        public static delegate* unmanaged<uint, uint, int, void> SamplerParameteri, TexParameteri; public static delegate* unmanaged<uint, int, void> PixelStorei; public static delegate* unmanaged<uint, uint, float, void> SamplerParameterf;
        public static delegate* unmanaged<uint, uint> CreateShader; public static delegate* unmanaged<uint> CreateProgram, GetError; public static delegate* unmanaged<uint, int, byte**, int*, void> ShaderSource; public static delegate* unmanaged<uint, uint, int*, void> GetShaderiv, GetProgramiv; public static delegate* unmanaged<uint, int, int*, byte*, void> GetShaderInfoLog, GetProgramInfoLog;
        public static delegate* unmanaged<uint, byte*, int> GetUniformLocation; public static delegate* unmanaged<uint, byte*, uint> GetUniformBlockIndex; public static delegate* unmanaged<uint, uint, uint, void> UniformBlockBinding;
        public static delegate* unmanaged<int, int, void> Uniform1i; public static delegate* unmanaged<int, float, void> Uniform1f; public static delegate* unmanaged<int, float, float, float, float, void> Uniform4f; public static delegate* unmanaged<int, int, byte, float*, void> UniformMatrix4fv;
        public static delegate* unmanaged<uint, uint, uint, uint, void> BlendFuncSeparate; public static delegate* unmanaged<byte, void> DepthMask; public static delegate* unmanaged<byte, byte, byte, byte, void> ColorMask; public static delegate* unmanaged<int, int, int, int, void> Viewport; public static delegate* unmanaged<uint, int, uint, IntPtr, void> DrawElements;

        static void* Find(string name) => NativeLibrary.TryGetExport(library, name, out IntPtr p) ? (void*)p : throw new EntryPointNotFoundException("The OpenGL ES library has no " + name + ".");
        public static void Load()
        {
            if (ready) return;
            foreach (string name in OperatingSystem.IsAndroid() ? new[] { "libGLESv3.so", "libGLESv2.so" } : new[] { "libGLESv2.so.2", "libGLESv2.so", "libGLESv2" }) if (NativeLibrary.TryLoad(name, out library)) break;
            if (library == IntPtr.Zero) throw new DllNotFoundException("No OpenGL ES library.");
            GenBuffers = (delegate* unmanaged<int, uint*, void>)Find("glGenBuffers"); GenVertexArrays = (delegate* unmanaged<int, uint*, void>)Find("glGenVertexArrays"); GenTextures = (delegate* unmanaged<int, uint*, void>)Find("glGenTextures"); GenSamplers = (delegate* unmanaged<int, uint*, void>)Find("glGenSamplers");
            DeleteBuffers = (delegate* unmanaged<int, uint*, void>)Find("glDeleteBuffers"); DeleteVertexArrays = (delegate* unmanaged<int, uint*, void>)Find("glDeleteVertexArrays"); DeleteTextures = (delegate* unmanaged<int, uint*, void>)Find("glDeleteTextures"); DeleteSamplers = (delegate* unmanaged<int, uint*, void>)Find("glDeleteSamplers");
            BindBuffer = (delegate* unmanaged<uint, uint, void>)Find("glBindBuffer"); BindTexture = (delegate* unmanaged<uint, uint, void>)Find("glBindTexture"); BindSampler = (delegate* unmanaged<uint, uint, void>)Find("glBindSampler"); AttachShader = (delegate* unmanaged<uint, uint, void>)Find("glAttachShader");
            BindVertexArray = (delegate* unmanaged<uint, void>)Find("glBindVertexArray"); ActiveTexture = (delegate* unmanaged<uint, void>)Find("glActiveTexture"); UseProgram = (delegate* unmanaged<uint, void>)Find("glUseProgram"); CompileShader = (delegate* unmanaged<uint, void>)Find("glCompileShader"); LinkProgram = (delegate* unmanaged<uint, void>)Find("glLinkProgram"); DeleteShader = (delegate* unmanaged<uint, void>)Find("glDeleteShader"); DeleteProgram = (delegate* unmanaged<uint, void>)Find("glDeleteProgram");
            Enable = (delegate* unmanaged<uint, void>)Find("glEnable"); Disable = (delegate* unmanaged<uint, void>)Find("glDisable"); BlendEquation = (delegate* unmanaged<uint, void>)Find("glBlendEquation"); EnableVertexAttribArray = (delegate* unmanaged<uint, void>)Find("glEnableVertexAttribArray");
            BufferData = (delegate* unmanaged<uint, IntPtr, void*, uint, void>)Find("glBufferData"); BindBufferRange = (delegate* unmanaged<uint, uint, uint, IntPtr, IntPtr, void>)Find("glBindBufferRange");
            VertexAttribPointer = (delegate* unmanaged<uint, int, uint, byte, int, IntPtr, void>)Find("glVertexAttribPointer"); VertexAttribIPointer = (delegate* unmanaged<uint, int, uint, int, IntPtr, void>)Find("glVertexAttribIPointer");
            TexStorage2D = (delegate* unmanaged<uint, int, uint, int, int, void>)Find("glTexStorage2D"); TexSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Find("glTexSubImage2D"); TexParameteri = (delegate* unmanaged<uint, uint, int, void>)Find("glTexParameteri"); PixelStorei = (delegate* unmanaged<uint, int, void>)Find("glPixelStorei");
            SamplerParameteri = (delegate* unmanaged<uint, uint, int, void>)Find("glSamplerParameteri"); SamplerParameterf = (delegate* unmanaged<uint, uint, float, void>)Find("glSamplerParameterf");
            CreateShader = (delegate* unmanaged<uint, uint>)Find("glCreateShader"); CreateProgram = (delegate* unmanaged<uint>)Find("glCreateProgram"); GetError = (delegate* unmanaged<uint>)Find("glGetError"); ShaderSource = (delegate* unmanaged<uint, int, byte**, int*, void>)Find("glShaderSource");
            GetShaderiv = (delegate* unmanaged<uint, uint, int*, void>)Find("glGetShaderiv"); GetProgramiv = (delegate* unmanaged<uint, uint, int*, void>)Find("glGetProgramiv"); GetShaderInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Find("glGetShaderInfoLog"); GetProgramInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Find("glGetProgramInfoLog");
            GetUniformLocation = (delegate* unmanaged<uint, byte*, int>)Find("glGetUniformLocation"); GetUniformBlockIndex = (delegate* unmanaged<uint, byte*, uint>)Find("glGetUniformBlockIndex"); UniformBlockBinding = (delegate* unmanaged<uint, uint, uint, void>)Find("glUniformBlockBinding");
            Uniform1i = (delegate* unmanaged<int, int, void>)Find("glUniform1i"); Uniform1f = (delegate* unmanaged<int, float, void>)Find("glUniform1f"); Uniform4f = (delegate* unmanaged<int, float, float, float, float, void>)Find("glUniform4f"); UniformMatrix4fv = (delegate* unmanaged<int, int, byte, float*, void>)Find("glUniformMatrix4fv");
            BlendFuncSeparate = (delegate* unmanaged<uint, uint, uint, uint, void>)Find("glBlendFuncSeparate"); DepthMask = (delegate* unmanaged<byte, void>)Find("glDepthMask"); ColorMask = (delegate* unmanaged<byte, byte, byte, byte, void>)Find("glColorMask"); Viewport = (delegate* unmanaged<int, int, int, int, void>)Find("glViewport"); DrawElements = (delegate* unmanaged<uint, int, uint, IntPtr, void>)Find("glDrawElements");
            ready = true;
        }

        public static uint Gen(delegate* unmanaged<int, uint*, void> make) { uint n; make(1, &n); return n; }
        public static void Delete(delegate* unmanaged<int, uint*, void> free, ref uint name) { if (name == 0) return; uint n = name; free(1, &n); name = 0; }

        public static uint Compile(uint kind, string source)
        {
            uint s = CreateShader(kind); byte[] text = System.Text.Encoding.ASCII.GetBytes(source + "\0"); int length = text.Length - 1; fixed (byte* p = text) { byte* q = p; ShaderSource(s, 1, &q, &length); } CompileShader(s); int ok; GetShaderiv(s, CompileStatus, &ok); if (ok != 0) return s;
            byte* log = stackalloc byte[4096]; int n; GetShaderInfoLog(s, 4096, &n, log); throw new InvalidOperationException("Interface shader did not compile: " + Marshal.PtrToStringUTF8((IntPtr)log, n));
        }
        public static uint Link(uint vertex, uint fragment)
        {
            uint p = CreateProgram(); AttachShader(p, vertex); AttachShader(p, fragment); LinkProgram(p); DeleteShader(vertex); DeleteShader(fragment); int ok; GetProgramiv(p, LinkStatus, &ok); if (ok != 0) return p;
            byte* log = stackalloc byte[4096]; int n; GetProgramInfoLog(p, 4096, &n, log); throw new InvalidOperationException("Interface shader did not link: " + Marshal.PtrToStringUTF8((IntPtr)log, n));
        }
        public static int Uniform(uint program, string name) { byte[] b = System.Text.Encoding.ASCII.GetBytes(name + "\0"); fixed (byte* p = b) return GetUniformLocation(program, p); }
        public static void Block(uint program, string name, uint binding) { byte[] b = System.Text.Encoding.ASCII.GetBytes(name + "\0"); fixed (byte* p = b) UniformBlockBinding(program, GetUniformBlockIndex(program, p), binding); }
    }
}
