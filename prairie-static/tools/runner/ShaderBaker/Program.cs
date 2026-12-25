using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace PrairieStatic.Runner.Baker;

static class Program
{
    const string Help = """
        Bakes ShaderLab + HLSL into one pack of GLSL ES 3.20 for the runner.

          dotnet ShaderBaker.dll [options]

          --out FILE        pack to write (default: <runner>/.work/shaders.pspk)
          --shaders DIR     folder with .shader files, may be repeated (default: the game's Shaders, ShaderCompat/Builtin and UnityShimUi/Shaders)
          --include DIR     extra include folder, may be repeated
          --cache DIR       compiled stages by content (default: <runner>/.work/shader-cache)
          --only TEXT       only shaders whose name contains TEXT
          --define NAME=1   extra macro, may be repeated
          --jobs N          compilers at once (default 2)
          --dump DIR        also write the preprocessed HLSL and the GLSL of every variant
          --list            print shaders, passes, keywords and textures
          --quiet           errors only

        Exit code 0 when every shader compiled, 1 otherwise. The pack is written either way; passes that failed draw in magenta.
        """;

    static int Main(string[] args)
    {
        var o = new BakeOptions(); string output = null, root = Root(); bool list = false, quiet = false;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                string Value() => i + 1 < args.Length ? args[++i] : throw new ArgumentException(args[i] + " needs a value");
                switch (args[i])
                {
                    case "--out": output = Value(); break; case "--shaders": o.ShaderFolders.Add(Path.GetFullPath(Value())); break; case "--include": o.IncludeFolders.Add(Path.GetFullPath(Value())); break; case "--cache": o.Cache = Value(); break; case "--only": o.Only = Value(); break; case "--jobs": o.Jobs = int.Parse(Value()); break; case "--dump": o.DumpFolder = Value(); break; case "--list": list = true; break; case "--quiet": quiet = true; break;
                    case "--define": { string d = Value(); int e = d.IndexOf('='); o.Defines[e < 0 ? d : d.Substring(0, e)] = e < 0 ? "1" : d.Substring(e + 1); break; }
                    case "--help": case "-h": Console.WriteLine(Help); return 0; default: throw new ArgumentException("unknown option " + args[i] + "; try --help");
                }
            }
            string game = Path.GetFullPath(Path.Combine(root, "../../unity/PrairieStatic/Assets/PrairieStatic/Shaders")), compat = Path.Combine(root, "ShaderCompat"); if (o.ShaderFolders.Count == 0) foreach (string f in new[] { game, Path.Combine(compat, "Builtin"), Path.Combine(root, "UnityShimUi/Shaders") }) if (Directory.Exists(f)) o.ShaderFolders.Add(f);
            foreach (string f in new[] { compat, game, Path.Combine(game, "Include") }) if (Directory.Exists(f)) o.IncludeFolders.Add(f); o.ProjectRoot = Path.GetFullPath(Path.Combine(root, "../../unity/PrairieStatic")); o.Cache ??= Path.Combine(root, ".work/shader-cache"); output ??= Path.Combine(root, ".work/shaders.pspk");

            var clock = Stopwatch.StartNew(); var r = ShaderBake.Run(o); foreach (var m in r.Messages) if (m.IsError || !quiet) Console.Error.WriteLine(m); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))); string temp = output + ".new"; using (var f = File.Create(temp)) ShaderPack.Write(f, r.Shaders); File.Move(temp, output, true); if (list) List(r);
            if (!quiet) Console.WriteLine($"{r.Shaders.Count} shaders, {r.Variants} variants, {r.Stages} distinct stages ({r.Compiled} compiled, {r.Reused} from cache), {r.Failed} passes failed, {new FileInfo(output).Length / 1024} KB, {clock.Elapsed.TotalSeconds:0.0} s -> {output}"); return r.Ok ? 0 : 1;
        }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException or FormatException) { Console.Error.WriteLine("shaderbaker: " + e.Message); return 2; }
    }

    static void List(BakeResult r)
    {
        foreach (var s in r.Shaders)
        {
            Console.WriteLine(s.Name + "  (" + s.SourceFile + ", queue " + s.Queue + ")"); foreach (var p in s.Passes)
            {
                Console.WriteLine("  pass \"" + p.Name + "\" LightMode=" + (p.LightMode.Length > 0 ? p.LightMode : "-") + " variants=" + p.VariantCount + (p.Keywords.Length > 0 ? " keywords: " + string.Join(" | ", p.Keywords.Select(k => string.Join(" ", k.Options.Select(x => x.Length == 0 ? "_" : x)))) : ""));
                if (p.VariantCount == 0) continue; foreach (int stage in new[] { p.Variants[0], p.Variants[1] }) { var d = s.Stages[stage]; Console.WriteLine((stage == p.Variants[0] ? "    vertex:   " : "    fragment: ") + string.Join(", ", d.Blocks.Select(b => b.Name + " " + b.Size)) + (d.Samplers.Length > 0 ? "; " + string.Join(", ", d.Samplers.Select(x => x.Texture + (x.Sampler.Length > 0 ? ":" + x.Sampler : ""))) : "")); }
            }
        }
    }
    static string Root() { string env = Environment.GetEnvironmentVariable("PS_RUNNER_ROOT"); if (!string.IsNullOrEmpty(env)) return Path.GetFullPath(env); foreach (var a in Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()) if (a.Key == "RunnerRoot") return Path.GetFullPath(a.Value); return Directory.GetCurrentDirectory(); }
}
