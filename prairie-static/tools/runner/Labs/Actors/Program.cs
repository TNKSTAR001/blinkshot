using System;
using System.IO;
using UnityEngine;
using PrairieStatic.Game;

namespace PrairieStatic.Runner.ActorsLab
{
    public static class Program
    {
        public static string Out; public static string Clips;
        public static int Main(string[] a)
        {
            if (a.Length < 2) { Console.WriteLine("ActorsLab <scene> <out folder> [extra Resources folder ...]"); return 2; }
            Out = a[1]; Directory.CreateDirectory(Out); string repo = Repo(); AssetLibrary.MountDirectory(Path.Combine(repo, "unity/PrairieStatic/Assets/PrairieStatic/Resources")); for (int i = 2; i < a.Length; i++) if (Directory.Exists(a[i])) AssetLibrary.MountDirectory(a[i]);
            foreach (string scene in a[0].Split(',')) Scenes.Run(scene); return 0;
        }
        static string Repo()
        {
            for (string d = Directory.GetCurrentDirectory(); d != null; d = Path.GetDirectoryName(d)) if (Directory.Exists(Path.Combine(d, "unity/PrairieStatic"))) return d;
            for (string d = AppContext.BaseDirectory; d != null; d = Path.GetDirectoryName(d)) if (Directory.Exists(Path.Combine(d, "unity/PrairieStatic"))) return d;
            return Environment.GetEnvironmentVariable("PRAIRIE") ?? throw new DirectoryNotFoundException("run from inside prairie-static or set PRAIRIE");
        }
    }
}
