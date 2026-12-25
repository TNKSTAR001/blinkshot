using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using PrairieStatic.Runner;

namespace PrairieStatic.Runner.Baker;

/// <summary>What the compilers said about one stage. Lines refer to the preprocessed text until the caller maps them back.</summary>
public sealed class StageResult { public StageData Stage; public Dictionary<string, string> Varyings; public List<(int Line, string Message)> Errors = new(); public bool FromCache; }

/// <summary>Preprocessed HLSL to GLSL ES 3.20 plus reflection: glslang, then the SPIR-V changes in <see cref="Spirv"/>, then SPIRV-Cross. Results are kept by content hash.</summary>
public sealed class StageCompiler
{
    /// <summary>Raise when the output for the same input changes.</summary>
    const string Version = "baker 7";
    readonly string cache, toolVersion; int counter;
    public int Compiled, Reused;

    public StageCompiler(string cacheFolder)
    {
        cache = cacheFolder; Directory.CreateDirectory(cache); toolVersion = Version + "\n" + Run("glslangValidator", new[] { "--version" }, null).Output;
    }

    /// <summary>Name of a stage's cache entry: everything that can change the result goes in.</summary>
    public string Key(string hlsl, bool vertex, string entry) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(toolVersion + "\n" + (vertex ? "vert " : "frag ") + entry + "\n" + hlsl)), 0, 20).ToLowerInvariant();

    public StageResult Compile(string key, string hlsl, bool vertex, string entry)
    {
        string kept = Path.Combine(cache, key + ".stage"); if (File.Exists(kept)) { try { var r = Load(kept); Interlocked.Increment(ref Reused); File.SetLastWriteTimeUtc(kept, DateTime.UtcNow); return r; } catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException) { File.Delete(kept); } }
        Interlocked.Increment(ref Compiled); var result = new StageResult(); string temp = Path.Combine(cache, "tmp" + Environment.ProcessId + "_" + Interlocked.Increment(ref counter));
        try
        {
            var a = Run("glslangValidator", new[] { "-D", "-V", "--stdin", "-S", vertex ? "vert" : "frag", "-e", entry, "-fhlsl_functionality1", "--hlsl-dx-position-w", "--auto-map-bindings", "--auto-map-locations", "--target-env", "vulkan1.1", "-o", temp + ".spv" }, hlsl);
            if (a.Code != 0 || !File.Exists(temp + ".spv")) { result.Errors = GlslangErrors(a.Code, a.Output, entry); return result; }
            var module = new Spirv(File.ReadAllBytes(temp + ".spv")); string problem = module.Prepare(vertex); if (problem != null) { result.Errors.Add((0, problem)); return result; } File.WriteAllBytes(temp + ".spv", module.Write());
            var b = Run("spirv-cross", new[] { temp + ".spv", "--es", "--version", "320", "--remove-unused-variables", "--no-support-nonzero-baseinstance", "--output", temp + ".glsl" }, null);
            if (b.Code != 0 || !File.Exists(temp + ".glsl")) { result.Errors.Add((0, "SPIRV-Cross: " + b.Output.Trim())); return result; }
            result.Stage = Finish(File.ReadAllText(temp + ".glsl"), module, vertex, result.Errors); if (result.Errors.Count > 0) { result.Stage = null; return result; } result.Varyings = module.Varyings; Save(kept, temp + ".new", result); return result;
        }
        finally { File.Delete(temp + ".spv"); File.Delete(temp + ".glsl"); File.Delete(temp + ".new"); }
    }

    static List<(int, string)> GlslangErrors(int code, string output, string entry)
    {
        var list = new List<(int, string)>(); foreach (string line in output.Split('\n')) { var m = Regex.Match(line, @"^ERROR: [^:]*:(\d+): (.*)$"); if (m.Success) list.Add((int.Parse(m.Groups[1].Value), m.Groups[2].Value.Trim().TrimEnd(':').Trim())); else if (line.StartsWith("ERROR:") && !line.Contains("compilation errors")) list.Add((0, line.Substring(6).Trim())); }
        if (list.Count == 0) list.Add((0, code is 139 or -11 or 134 ? "glslang crashed on this stage. Known causes are listed in ShaderCompat/README.md; --dump writes the text it was given" : output.Contains("ntry point") ? "no function named " + entry : "glslang: " + output.Trim())); return list;
    }

    static readonly Regex SamplerLine = new(@"^uniform (?:highp|mediump|lowp) (\w+) (\w+);$", RegexOptions.Multiline | RegexOptions.Compiled);
    /// <summary>Gives combined samplers readable names, notes which blocks are left after dead code removal and keeps those.</summary>
    static StageData Finish(string glsl, Spirv module, bool vertex, List<(int, string)> errors)
    {
        var stage = new StageData { Attributes = vertex ? module.Attributes : 0 }; var samplers = new List<SamplerData>(); var rename = new List<(string From, string To)>(); var perTexture = new Dictionary<string, int>();
        foreach (Match m in SamplerLine.Matches(glsl))
        {
            string type = m.Groups[1].Value, name = m.Groups[2].Value; const string Prefix = "SPIRV_Cross_Combined"; if (!name.StartsWith(Prefix)) { errors.Add((0, "unexpected sampler " + name)); continue; } string rest = name.Substring(Prefix.Length), texture = null, sampler = null;
            foreach (var t in module.Textures)
            {
                string tn = Clean(t.Name); if (!rest.StartsWith(tn, StringComparison.Ordinal)) continue; string s = rest.Substring(tn.Length); string found = s == "SPIRV_Cross_DummySampler" ? "" : module.Samplers.FirstOrDefault(x => Clean(x) == s); if (found == null) continue; texture = t.Name; sampler = found; break;
            }
            if (texture == null) { errors.Add((0, "cannot tell which texture " + name + " is")); continue; }
            var info = module.Textures.First(t => t.Name == texture); string plain = texture; int cut = plain.IndexOf('#'); if (cut >= 0) plain = plain.Substring(0, cut); // the compiler splits a texture that is read with and without comparison
            perTexture.TryGetValue(plain, out int n); perTexture[plain] = n + 1; string to = "t" + (plain.StartsWith('_') ? "" : "_") + plain + (n > 0 ? "_s" + n : ""); rename.Add((name, to)); samplers.Add(new SamplerData { Name = to, Texture = plain, Sampler = sampler, Dimension = info.Dimension, Shadow = type.EndsWith("Shadow", StringComparison.Ordinal), Multisample = info.Multisample });
        }
        if (samplers.Count > 16) errors.Add((0, "the stage reads " + samplers.Count + " textures; 16 is the most every device takes")); foreach (var (from, to) in rename) glsl = Regex.Replace(glsl, @"\b" + from + @"\b", to);
        stage.Blocks = module.Blocks.Where(b => Regex.IsMatch(glsl, @"\buniform " + Regex.Escape(Clean(b.Name)) + @"\b")).ToArray(); stage.Samplers = samplers.ToArray(); stage.Source = glsl.Replace("\r", ""); return stage;
    }
    /// <summary>How SPIRV-Cross spells an identifier.</summary>
    static string Clean(string s) { var b = new StringBuilder(); foreach (char c in s) if (char.IsAsciiLetterOrDigit(c) || c == '_') b.Append(c); else b.Append('_'); return b.ToString(); }

    // ---- cache files

    static void Save(string path, string temp, StageResult r)
    {
        using (var f = File.Create(temp)) using (var w = new BinaryWriter(f)) { ShaderPack.WriteStage(w, r.Stage); w.Write(r.Varyings.Count); foreach (var v in r.Varyings) { w.Write(v.Key); w.Write(v.Value); } } File.Move(temp, path, true);
    }
    static StageResult Load(string path)
    {
        using var f = File.OpenRead(path); using var r = new BinaryReader(f); var result = new StageResult { Stage = ShaderPack.ReadStage(r), Varyings = new(), FromCache = true }; int n = r.ReadInt32(); for (int i = 0; i < n; i++) result.Varyings[r.ReadString()] = r.ReadString(); return result;
    }
    /// <summary>Forgets entries nobody has asked for in a month.</summary>
    public void Trim() { foreach (string f in Directory.EnumerateFiles(cache)) if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-30)) File.Delete(f); }

    static (int Code, string Output) Run(string tool, string[] arguments, string input)
    {
        var info = new ProcessStartInfo(tool) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input != null, UseShellExecute = false }; foreach (string a in arguments) info.ArgumentList.Add(a); Process p; try { p = Process.Start(info); } catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(tool + " is not installed (Ubuntu packages: glslang-tools, spirv-cross)"); }
        using (p) { var errors = p.StandardError.ReadToEndAsync(); if (input != null) { try { p.StandardInput.Write(input); p.StandardInput.Close(); } catch (IOException) { /* it stopped reading: its messages say why */ } } string output = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return (p.ExitCode, output + errors.Result); }
    }
}
