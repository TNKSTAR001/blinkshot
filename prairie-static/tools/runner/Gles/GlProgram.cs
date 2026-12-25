using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using static PrairieStatic.Runner.Gles.Gl;

namespace PrairieStatic.Runner.Gles;

/// <summary>Compiles and links a vertex and fragment stage. Errors name the shader and quote the offending lines.</summary>
public static unsafe class GlProgram
{
    /// <summary>Folder for linked programs, so the second launch skips the driver's compiler. Null turns the cache off.</summary>
    public static string BinaryCache { get; set; }

    public static uint Link(GlDevice device, string label, string vertex, string fragment)
    {
        if (!device.ClipControl) vertex = RemapDepth(vertex); string file = null;
        if (BinaryCache != null && device.ProgramBinaries) { file = Path.Combine(BinaryCache, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(device.Renderer + device.Version + vertex + "\0" + fragment)), 0, 16) + ".bin"); uint cached = Load(file); if (cached != 0) return cached; }
        uint v = 0, f = 0, p = 0; bool done = false;
        try
        {
            v = Compile(VERTEX_SHADER, label + " (vertex)", vertex); f = Compile(FRAGMENT_SHADER, label + " (fragment)", fragment); p = glCreateProgram(); if (file != null) glProgramParameteri(p, PROGRAM_BINARY_RETRIEVABLE_HINT, 1); glAttachShader(p, v); glAttachShader(p, f); glLinkProgram(p); int ok; glGetProgramiv(p, LINK_STATUS, &ok);
            if (ok == 0) { int n; glGetProgramiv(p, INFO_LOG_LENGTH, &n); var log = new byte[n + 1]; fixed (byte* b = log) glGetProgramInfoLog(p, n, null, b); throw new GlException("Linking " + label + " failed:\n" + Encoding.UTF8.GetString(log).TrimEnd('\0', '\n', ' ')); }
            glDetachShader(p, v); glDetachShader(p, f); if (file != null) Save(file, p); done = true; return p;
        }
        finally { if (v != 0) glDeleteShader(v); if (f != 0) glDeleteShader(f); if (!done && p != 0) glDeleteProgram(p); }
    }

    static uint Compile(uint type, string label, string source)
    {
        uint s = glCreateShader(type); var bytes = Encoding.UTF8.GetBytes(source); fixed (byte* b = bytes) { byte* p = b; int n = bytes.Length; glShaderSource(s, 1, &p, &n); } glCompileShader(s); int ok; glGetShaderiv(s, COMPILE_STATUS, &ok); if (ok != 0) return s;
        int length; glGetShaderiv(s, INFO_LOG_LENGTH, &length); var log = new byte[length + 1]; fixed (byte* b = log) glGetShaderInfoLog(s, length, null, b); glDeleteShader(s); string text = Encoding.UTF8.GetString(log).TrimEnd('\0', '\n', ' '); throw new GlException("Compiling " + label + " failed:\n" + text + "\n" + Excerpt(source, text));
    }
    /// <summary>The generated line named first in a driver message, with its neighbours.</summary>
    static string Excerpt(string source, string log)
    {
        var m = System.Text.RegularExpressions.Regex.Match(log, @"\b\d+:(\d+)"); if (!m.Success || !int.TryParse(m.Groups[1].Value, out int line)) return ""; var lines = source.Split('\n'); var b = new StringBuilder(); for (int i = Math.Max(1, line - 3); i <= Math.Min(lines.Length, line + 2); i++) b.Append(i == line ? "> " : "  ").Append(i).Append(": ").Append(lines[i - 1]).Append('\n'); return b.ToString();
    }
    /// <summary>Shaders are written for clip space z in 0..w. Without clip control GL expects -w..w; mapping at the very end of the vertex stage gives the same depth values.</summary>
    static string RemapDepth(string vertex) { int end = vertex.LastIndexOf('}'); return end < 0 ? vertex : vertex.Substring(0, end) + "    gl_Position.z = 2.0 * gl_Position.z - gl_Position.w;\n}\n"; }

    static uint Load(string file)
    {
        try
        {
            if (!File.Exists(file)) return 0; var data = File.ReadAllBytes(file); if (data.Length < 8) return 0; uint p = glCreateProgram(); fixed (byte* b = data) glProgramBinary(p, BitConverter.ToUInt32(data, 0), b + 4, data.Length - 4); int ok; glGetProgramiv(p, LINK_STATUS, &ok); if (ok != 0) return p; glDeleteProgram(p); while (glGetError() != NO_ERROR) { } File.Delete(file); return 0;
        }
        catch (IOException) { return 0; }
    }
    static void Save(string file, uint p)
    {
        int n; glGetProgramiv(p, PROGRAM_BINARY_LENGTH, &n); if (n <= 0) return; var data = new byte[n + 4]; uint format; int got; fixed (byte* b = data) glGetProgramBinary(p, n, &got, &format, b + 4); if (glGetError() != NO_ERROR) return; BitConverter.TryWriteBytes(data, format);
        try { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file, data); } catch (IOException) { /* a cache that cannot be written is only slower */ }
    }

    public static int UniformLocation(uint program, string name) { fixed (byte* p = Text.Bytes(name)) return glGetUniformLocation(program, p); }
    public static uint BlockIndex(uint program, string name) { fixed (byte* p = Text.Bytes(name)) return glGetUniformBlockIndex(program, p); }
}

/// <summary>How a texture is read. Wrap values are GL enums.</summary>
public struct SamplerDesc : IEquatable<SamplerDesc>
{
    public int Mag, Min, WrapS, WrapT, WrapR; public float Anisotropy; public bool Compare;
    public readonly bool Equals(SamplerDesc o) => Mag == o.Mag && Min == o.Min && WrapS == o.WrapS && WrapT == o.WrapT && WrapR == o.WrapR && Anisotropy == o.Anisotropy && Compare == o.Compare;
    public override readonly bool Equals(object o) => o is SamplerDesc s && Equals(s);
    public override readonly int GetHashCode() => HashCode.Combine(Mag, Min, WrapS, WrapT, WrapR, Anisotropy, Compare);
}
/// <summary>Sampler objects by description. A game uses a dozen at most, so they are never freed.</summary>
public sealed unsafe class SamplerCache
{
    readonly GlDevice device; readonly System.Collections.Generic.Dictionary<SamplerDesc, uint> made = new(); public SamplerCache(GlDevice device) { this.device = device; }
    public uint Get(in SamplerDesc d)
    {
        if (made.TryGetValue(d, out uint id)) return id; uint s; glGenSamplers(1, &s); glSamplerParameteri(s, TEXTURE_MAG_FILTER, d.Mag); glSamplerParameteri(s, TEXTURE_MIN_FILTER, d.Min); glSamplerParameteri(s, TEXTURE_WRAP_S, d.WrapS); glSamplerParameteri(s, TEXTURE_WRAP_T, d.WrapT); glSamplerParameteri(s, TEXTURE_WRAP_R, d.WrapR);
        if (d.Anisotropy > 1f && device.MaxAnisotropy > 1f) glSamplerParameterf(s, TEXTURE_MAX_ANISOTROPY, Math.Min(d.Anisotropy, device.MaxAnisotropy));
        // Depth is reversed: lit when the receiver is at least as near as the stored caster.
        if (d.Compare) { glSamplerParameteri(s, TEXTURE_COMPARE_MODE, (int)COMPARE_REF_TO_TEXTURE); glSamplerParameteri(s, TEXTURE_COMPARE_FUNC, (int)GEQUAL); } made[d] = s; return s;
    }
    public void Abandon() => made.Clear();
}
