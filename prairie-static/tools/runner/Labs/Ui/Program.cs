using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace PrairieStatic.UiLab
{
    /// <summary>One picture: a screen, a state of the world and what the hands do before it is taken.</summary>
    sealed class Shot
    {
        public string Name; public int Width = 2340, Height = 1080; public float Dpi = 425f; public UnityEngine.Rect Safe; public int Scene = 1; public Action<Shot> Run;
    }

    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length == 0) { Console.WriteLine("UiLab <output folder> [part of a name ...]   |   UiLab --list"); return 1; }
            var shots = new List<Shot>(); Shots.Add(shots); if (args[0] == "--list") { foreach (Shot s in shots) Console.WriteLine(s.Name); return 0; }
            string output = args[0]; string assets = Environment.GetEnvironmentVariable("PS_ASSETS"); if (string.IsNullOrEmpty(assets)) assets = FindAssets(); LabHost.Start(Path.Combine(assets, "Resources")); int bad = 0, done = 0;
            foreach (Shot s in shots)
            {
                bool wanted = args.Length == 1; for (int i = 1; i < args.Length; i++) if (s.Name.Contains(args[i], StringComparison.OrdinalIgnoreCase)) wanted = true; if (!wanted) continue;
                var clock = Stopwatch.StartNew();
                try
                {
                    UnityEngine.Rect safe = s.Safe.width > 0f ? s.Safe : new UnityEngine.Rect(0f, 0f, s.Width, s.Height); LabHost.Size(s.Width, s.Height, s.Dpi, safe); s.Run(s); string file = Path.Combine(output, s.Name + ".png"); LabHost.Save(file); done++;
                    Console.WriteLine($"{s.Name}  {clock.ElapsedMilliseconds} ms  draws {LabHost.Stats}");
                }
                catch (Exception e) { bad++; Console.WriteLine("FAILED " + s.Name + "\n" + e); }
            }
            Console.WriteLine($"{done} pictures, {bad} failures"); return bad == 0 ? 0 : 2;
        }
        static string FindAssets()
        {
            for (string d = AppContext.BaseDirectory; d != null; d = Path.GetDirectoryName(d)) { string a = Path.Combine(d, "unity/PrairieStatic/Assets/PrairieStatic"); if (Directory.Exists(a)) return a; } string here = Path.GetFullPath("unity/PrairieStatic/Assets/PrairieStatic"); return here;
        }
    }
}
