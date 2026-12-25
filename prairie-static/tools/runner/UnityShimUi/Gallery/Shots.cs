using System;
using System.IO;
using UnityEngine;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>Renders the pages at the resolution of the reference phone.</summary>
    internal static class Shots
    {
        public static int Take(string folder, string[] only)
        {
            using var bench = new Bench(2340, 1080); Console.WriteLine("GPU: " + bench.Target.Device); int errors = PlayerLoop.ScriptErrors;
            void Page(string name, Action<Transform> build, Action after = null)
            {
                if (only.Length > 0 && Array.IndexOf(only, name) < 0) return; bench.Fresh(); build(bench.Root.transform); bench.Frame(); after?.Invoke(); bench.Frame(); string path = Path.Combine(folder, name + ".png"); bench.Target.Save(path); var s = Ui.UiSystem.Stats; Console.WriteLine(name + ": " + s.Canvases + " canvases, " + s.DrawCalls + " draw calls, " + s.Vertices + " vertices -> " + path);
            }
            Page("type", TypePage.Build); Page("sky", SkyPage.Build);
            return PlayerLoop.ScriptErrors == errors ? 0 : 1;
        }
    }
}
