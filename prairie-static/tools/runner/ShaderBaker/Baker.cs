using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PrairieStatic.Runner;

namespace PrairieStatic.Runner.Baker;

public sealed class BakeOptions
{
    public List<string> ShaderFolders = new(), IncludeFolders = new(); public string Cache, ProjectRoot, DumpFolder, Only; public int Jobs = 2; public Dictionary<string, string> Defines = new();
}
/// <summary>One line of the report, in the "file(line): error: text" form editors understand.</summary>
public sealed record Message(bool IsError, string File, int Line, string Text) { public override string ToString() => $"{File}({Line}): {(IsError ? "error" : "warning")}: {Text}"; }
public sealed class BakeResult { public List<ShaderData> Shaders = new(); public List<Message> Messages = new(); public int Stages, Variants, Compiled, Reused, Failed; public bool Ok => !Messages.Exists(m => m.IsError); }

/// <summary>Turns .shader files into shader data: parses, lists the variants, preprocesses each stage of each, compiles the distinct ones and puts the pieces together.</summary>
public sealed class ShaderBake
{
    /// <summary>One distinct stage text waiting for its result.</summary>
    sealed class Job { public string Key, Text, Entry; public bool Vertex; public Preprocessor Origin; public StageResult Result; public CodeBlock Program; }
    sealed class Line { public string[] Options; public bool Local; }
    sealed class PassWork { public ShaderSource Shader; public PassSource Pass; public string VertexEntry, FragmentEntry; public List<Line> Lines = new(); public Job[] Jobs; public List<string> Dependencies = new(); }

    readonly BakeOptions options; readonly StageCompiler compiler; readonly SourceCache sources; readonly BakeResult result = new(); readonly HashSet<string> said = new();
    ShaderBake(BakeOptions options) { this.options = options; compiler = new StageCompiler(options.Cache); sources = new SourceCache(options.IncludeFolders, options.ProjectRoot); }

    public static BakeResult Run(BakeOptions options) => new ShaderBake(options).Run();

    void Say(bool error, string file, int line, string text) { var m = new Message(error, Short(file), line, text); if (said.Add(m.ToString())) result.Messages.Add(m); }
    /// <summary>A mistake in a shared include breaks every pass that uses it. It is reported once, with the first pass it was seen in and the number of others.</summary>
    void SayCompile(string file, int line, string text, string where)
    {
        string key = file + ":" + line; if (broken.TryGetValue(key, out var seen)) { if (seen.Passes.Add(where)) result.Messages[seen.Index] = seen.First with { Text = seen.First.Text + " and " + (seen.Passes.Count - 1) + " more" }; return; }
        var m = new Message(true, Short(file), line, text + where); broken[key] = (result.Messages.Count, m, new HashSet<string> { where }); result.Messages.Add(m);
    }
    readonly Dictionary<string, (int Index, Message First, HashSet<string> Passes)> broken = new();
    string Short(string file) { if (options.ProjectRoot != null && file.StartsWith(options.ProjectRoot, StringComparison.Ordinal)) return file.Substring(options.ProjectRoot.Length).TrimStart('/'); string cwd = Directory.GetCurrentDirectory(); return file.StartsWith(cwd + "/", StringComparison.Ordinal) ? file.Substring(cwd.Length + 1) : file; }

    BakeResult Run()
    {
        var work = new List<PassWork>(); var parsed = new List<ShaderSource>(); var byName = new Dictionary<string, string>();
        foreach (string folder in options.ShaderFolders) foreach (string file in Directory.EnumerateFiles(folder, "*.shader", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            ShaderSource s; try { s = ShaderLab.Parse(Path.GetFullPath(file)); } catch (SourceException e) { Say(true, e.File, e.Line, e.Message); continue; }
            if (options.Only != null && s.Data.Name.IndexOf(options.Only, StringComparison.OrdinalIgnoreCase) < 0) continue; if (!byName.TryAdd(s.Data.Name, file)) { Say(true, file, 1, "shader \"" + s.Data.Name + "\" also exists in " + Short(byName[s.Data.Name])); continue; }
            foreach (string w in s.Warnings) result.Messages.Add(new Message(false, Short(file), 1, w)); s.Data.SourceFile = Short(s.File); parsed.Add(s); foreach (var p in s.Passes) work.Add(new PassWork { Shader = s, Pass = p });
        }

        // Preprocessing decides what has to be compiled; equal texts are one job.
        var jobs = new Dictionary<string, Job>(); foreach (var w in work) { try { Pragmas(w); Preprocess(w, jobs); } catch (SourceException e) { Say(true, e.File, e.Line, e.Message + Where(w, null)); w.Jobs = null; } }
        Parallel.ForEach(jobs.Values, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Jobs) }, j => j.Result = compiler.Compile(j.Key, j.Text, j.Vertex, j.Entry));

        errorPass = work.FirstOrDefault(w => w.Shader.Data.Name == "Hidden/PrairieStatic/Runner/Error"); foreach (var s in parsed) { Assemble(s, work.Where(w => w.Shader == s).ToList()); result.Shaders.Add(s.Data); }
        result.Stages = jobs.Count; result.Compiled = compiler.Compiled; result.Reused = compiler.Reused; if (options.DumpFolder != null) Dump(work); compiler.Trim(); return result;
    }

    static string Where(PassWork w, string stage) => "  [" + w.Shader.Data.Name + " / " + (w.Pass.Data.Name.Length > 0 ? w.Pass.Data.Name : "pass " + w.Shader.Passes.IndexOf(w.Pass)) + (stage != null ? " / " + stage : "") + "]";

    // ---- pragmas and variants

    void Pragmas(PassWork w)
    {
        foreach (var block in w.Pass.Includes.Append(w.Pass.Program))
        {
            var lines = block.Text.Split('\n'); for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim(); if (!l.StartsWith('#') || !l.AsSpan(1).TrimStart().StartsWith("pragma")) continue; int comment = l.IndexOf("//", StringComparison.Ordinal); if (comment >= 0) l = l.Substring(0, comment); var t = l.Substring(l.IndexOf("pragma", StringComparison.Ordinal) + 6).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (t.Length == 0) continue; int at = block.Line + i;
                switch (t[0])
                {
                    case "vertex": w.VertexEntry = Name(t, block, at); break; case "fragment": w.FragmentEntry = Name(t, block, at); break;
                    case "multi_compile_instancing": w.Lines.Add(new Line { Options = new[] { "", "INSTANCING_ON" } }); w.Pass.Data.Instanced = true; break;
                    case "geometry": case "hull": case "domain": case "kernel": throw new SourceException(block.File, at, "#pragma " + t[0] + ": only vertex and fragment stages are allowed");
                    case "multi_compile_fog": case "target": case "instancing_options": case "only_renderers": case "exclude_renderers": case "prefer_hlslcc": case "require": case "enable_d3d11_debug_symbols": case "editor_sync_compilation": case "skip_variants": case "warning": case "once": case "never_use_dxc": case "use_dxc": case "enable_cbuffer": case "disable_fastmath": break;
                    default:
                        bool feature = t[0].StartsWith("shader_feature", StringComparison.Ordinal); if (!feature && !t[0].StartsWith("multi_compile", StringComparison.Ordinal)) { Say(false, block.File, at, "unknown #pragma " + t[0]); break; }
                        var names = t.Skip(1).Select(x => x.Trim('_').Length == 0 ? "" : x).Distinct().ToList(); if (names.Count == 0) throw new SourceException(block.File, at, "#pragma " + t[0] + " needs keywords"); if (feature && names.Count == 1 && names[0] != "") names.Insert(0, ""); w.Lines.Add(new Line { Options = names.ToArray(), Local = t[0].Contains("_local") }); break;
                }
            }
        }
        if (w.VertexEntry == null || w.FragmentEntry == null) throw new SourceException(w.Pass.Program.File, w.Pass.Program.Line, "the pass needs #pragma vertex and #pragma fragment"); long n = 1; foreach (var l in w.Lines) n *= l.Options.Length; if (n > 512) throw new SourceException(w.Pass.Program.File, w.Pass.Program.Line, "the pass has " + n + " variants; keep it below 512");
    }
    static string Name(string[] t, CodeBlock b, int line) => t.Length > 1 ? t[1] : throw new SourceException(b.File, line, "#pragma " + t[0] + " needs a function name");

    /// <summary>Options of variant v: the first line counts fastest.</summary>
    static List<string> Keywords(PassWork w, int v) { var k = new List<string>(); foreach (var l in w.Lines) { string s = l.Options[v % l.Options.Length]; v /= l.Options.Length; if (s.Length > 0 && !k.Contains(s)) k.Add(s); } return k; }

    void Preprocess(PassWork w, Dictionary<string, Job> jobs)
    {
        int count = 1; foreach (var l in w.Lines) count *= l.Options.Length; w.Jobs = new Job[count * 2]; result.Variants += count;
        for (int v = 0; v < count; v++) for (int stage = 0; stage < 2; stage++)
        {
            bool vertex = stage == 0; var p = new Preprocessor(sources); p.Define("PS_RUNNER", "1"); p.Define("SHADER_API_GLES3", "1"); p.Define("SHADER_API_MOBILE", "1"); p.Define("SHADER_TARGET", "45"); p.Define("UNITY_VERSION", "60000331"); p.Define(vertex ? "SHADER_STAGE_VERTEX" : "SHADER_STAGE_FRAGMENT", "1");
            foreach (var d in options.Defines) p.Define(d.Key, d.Value); foreach (string k in Keywords(w, v)) p.Define(k, "1"); foreach (var b in w.Pass.Includes) p.Run(new SourceText(b.File, b.Line, b.Text)); p.Run(new SourceText(w.Pass.Program.File, w.Pass.Program.Line, w.Pass.Program.Text));
            string text = PlainSwizzles(OneSamplerEach(p)), entry = vertex ? w.VertexEntry : w.FragmentEntry, key = compiler.Key(text, vertex, entry); if (!jobs.TryGetValue(key, out var job)) jobs[key] = job = new Job { Key = key, Text = text, Entry = entry, Vertex = vertex, Origin = p, Program = w.Pass.Program }; w.Jobs[v * 2 + stage] = job; if (v == 0) w.Dependencies.AddRange(p.Includes);
        }
    }
    /// <summary>glslang crashes on some matrix swizzles of several elements (m._m00_m10_m20), so they are spelled out. Assignments to one stay as they are.</summary>
    static string PlainSwizzles(string text) => text.Contains("_m") ? MatrixSwizzle.Replace(text, m => { var parts = m.Groups[2].Captures; var b = new StringBuilder("float").Append(parts.Count).Append('('); for (int i = 0; i < parts.Count; i++) b.Append(i > 0 ? ", " : "").Append(m.Groups[1].Value).Append('.').Append(parts[i].Value); return b.Append(')').ToString(); }) : text;
    static readonly Regex MatrixSwizzle = new(@"(\b[A-Za-z_]\w*(?:\[[^\[\]]*\])?)\.(_m[0-3][0-3]){2,4}\b(?!\s*[-+*/]?=[^=])", RegexOptions.Compiled);
    static readonly Regex SamplerDeclaration = new(@"\bSampler(?:Comparison)?State\s+(\w+)\s*;", RegexOptions.Compiled);
    /// <summary>Declaring the same sampler twice is an error in Unity. Here it is reported and the repeat is blanked, so one slip does not stop everybody.</summary>
    string OneSamplerEach(Preprocessor p)
    {
        string text = p.Output; var seen = new HashSet<string>(); StringBuilder changed = null;
        foreach (Match m in SamplerDeclaration.Matches(text))
        {
            string name = m.Groups[1].Value; if (seen.Add(name)) continue; int line = 1; for (int i = 0; i < m.Index; i++) if (text[i] == '\n') line++; var (file, at) = p.Origin(line); Say(false, file, at, "SamplerState " + name + " is declared twice; Unity rejects that. PsCore.hlsl already provides sampler_PointClamp, sampler_LinearClamp, sampler_PointRepeat and sampler_LinearRepeat."); changed ??= new StringBuilder(text); for (int i = 0; i < m.Length; i++) if (changed[m.Index + i] != '\n') changed[m.Index + i] = ' ';
        }
        return changed?.ToString() ?? text;
    }

    // ---- assembly

    void Assemble(ShaderSource s, List<PassWork> passes)
    {
        var stages = new List<StageData>(); var index = new Dictionary<StageData, int>(); int Add(StageData d) { if (!index.TryGetValue(d, out int i)) { i = stages.Count; stages.Add(d); index[d] = i; } return i; }
        BlockData material = null; string materialPass = null; var properties = s.Data.Properties.Where(p => p.Type != UnityEngine.Rendering.ShaderPropertyType.Texture).Select(p => p.Name).ToHashSet();
        foreach (var w in passes)
        {
            var d = w.Pass.Data; d.Keywords = w.Lines.Select(l => new KeywordLine { Options = l.Options, Local = l.Local }).ToArray(); bool failed = w.Jobs == null; var loose = new SortedSet<string>();
            if (!failed) foreach (var j in w.Jobs.Distinct()) foreach (var (line, message) in j.Result.Errors) { failed = true; var (file, at) = line > 0 ? j.Origin.Origin(line) : (w.Pass.Program.File, w.Pass.Program.Line); SayCompile(file, at, message, Where(w, j.Vertex ? "vertex" : "fragment")); }
            if (!failed) for (int v = 0; v < w.Jobs.Length; v += 2) failed |= !Links(w, v);
            if (failed) { result.Failed++; Stand(d, Add); continue; }
            d.Variants = w.Jobs.Select(j => Add(j.Result.Stage)).ToArray();
            foreach (var j in w.Jobs) foreach (var b in j.Result.Stage.Blocks)
            {
                if (b.Name == "UnityPerMaterial") { if (material == null) { material = b; materialPass = d.Name; } else if (!Same(material, b)) Say(false, s.File, w.Pass.Line, "UnityPerMaterial differs from the one in pass " + materialPass + ": the SRP Batcher needs the same block in every pass"); }
                else if (b.Name.StartsWith("PsGlobals_", StringComparison.Ordinal)) foreach (var m in b.Members) if (properties.Contains(m.Name)) loose.Add(m.Name);
            }
            if (loose.Count > 0) Say(false, s.File, w.Pass.Line, "material properties outside UnityPerMaterial: " + string.Join(", ", loose) + ". It works but cannot be batched in Unity.");
        }
        s.Data.Stages = stages.ToArray();
    }
    static bool Same(BlockData a, BlockData b) { if (a.Members.Length != b.Members.Length) return false; for (int i = 0; i < a.Members.Length; i++) if (a.Members[i].Name != b.Members[i].Name || a.Members[i].Offset != b.Members[i].Offset) return false; return true; }

    /// <summary>GLSL links by name and type, HLSL by semantic: everything the fragment stage reads must have been written with the same type.</summary>
    bool Links(PassWork w, int v)
    {
        var from = w.Jobs[v].Result.Varyings; bool ok = true;
        foreach (var (semantic, type) in w.Jobs[v + 1].Result.Varyings) { if (from.TryGetValue(semantic, out string given) && given == type) continue; ok = false; Say(true, w.Pass.Program.File, w.Pass.Program.Line, given == null ? "the fragment stage reads " + semantic + " which the vertex stage does not write" + Where(w, null) : semantic + " is " + given + " in the vertex stage but " + type + " in the fragment stage" + Where(w, null)); }
        return ok;
    }

    /// <summary>A pass that does not compile is drawn by the runner's error shader: loud magenta, as in Unity. Shadow and depth passes are left empty.</summary>
    void Stand(PassData d, Func<StageData, int> add)
    {
        if (errorPass?.Jobs == null || errorPass.Jobs.Any(j => j.Result.Stage == null) || d.LightMode is "ShadowCaster" or "DepthOnly") { d.Variants = Array.Empty<int>(); d.Keywords = Array.Empty<KeywordLine>(); return; }
        d.Keywords = errorPass.Lines.Select(l => new KeywordLine { Options = l.Options, Local = l.Local }).ToArray(); d.Variants = errorPass.Jobs.Select(j => add(j.Result.Stage)).ToArray(); d.State = new StateData();
    }
    PassWork errorPass;

    void Dump(List<PassWork> work)
    {
        Directory.CreateDirectory(options.DumpFolder);
        foreach (var w in work)
        {
            if (w.Jobs == null) continue; for (int i = 0; i < w.Jobs.Length; i++)
            {
                string name = Regex.Replace(w.Shader.Data.Name + "." + (w.Pass.Data.Name.Length > 0 ? w.Pass.Data.Name : w.Shader.Passes.IndexOf(w.Pass).ToString()) + "." + string.Join("+", Keywords(w, i / 2)), "[^A-Za-z0-9_+.]", "-").TrimEnd('.') + (i % 2 == 0 ? ".vert" : ".frag"); File.WriteAllText(Path.Combine(options.DumpFolder, name + ".hlsl"), w.Jobs[i].Text); if (w.Jobs[i].Result.Stage != null) File.WriteAllText(Path.Combine(options.DumpFolder, name + ".glsl"), w.Jobs[i].Result.Stage.Source);
            }
        }
    }
}
