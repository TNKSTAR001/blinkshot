using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace PrairieStatic.Runner.Gallery
{
    internal static class Program
    {
        static int Main(string[] args)
        {
            RunnerHost.SetLogSink((type, text) => { if (type != LogType.Log) Warnings++; Console.WriteLine("  [" + type + "] " + text); });
            string resources = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "Resources").Value; AssetLibrary.MountDirectory(resources);
            string what = args.Length > 0 ? args[0] : "checks"; if (what == "checks") return Checks.Everything(args.Length > 1 ? args[1] : null); if (what == "shots") { string folder = args.Length > 1 ? args[1] : "."; Directory.CreateDirectory(folder); return Shots.Take(folder, args.Skip(2).ToArray()); }
            Console.WriteLine("usage: UiGallery checks [widths.tsv] | shots <folder> [page ...]"); return 2;
        }
        public static int Warnings;
    }
}
