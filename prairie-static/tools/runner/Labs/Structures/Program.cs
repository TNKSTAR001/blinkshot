using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PrairieStatic.Game.Structures;
using PrairieStatic.Sim;
using UnityEngine;

static class Program
{
    const string Help = """
        stats [id,...]                         triangles, draws and build time of each kind of building
        still <id> <out.bin> [paint] [layers]  one building as built (layers: shell,core,rooms,glass,far,farcore)
        blow <id> <folder> [paint] [peak m/s] [bearing] [frames]  the building in rising wind, one scene per frame
        """;
    static int Main(string[] a)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; if (a.Length == 0 || a[0] == "help") { Console.WriteLine(Help); return 0; }
        string Arg(int i, string other) => a.Length > i && a[i] != "-" ? a[i] : other;
        switch (a[0])
        {
            case "stats": foreach (string id in a.Length > 1 ? a[1].Split(',') : Ids()) Stats(id); return 0;
            case "still": { var w = World(a[1], Arg(3, "white"), t => 5f, 0f); w.Build(); Pose(w, a[1]); Export.Write(a[2], w, Arg(4, null)); return 0; }
            case "blow": Blow(a[1], a[2], Arg(3, "white"), float.Parse(Arg(4, "70")), float.Parse(Arg(5, "0")), int.Parse(Arg(6, "12"))); return 0;
            default: Console.WriteLine(Help); return 1;
        }
    }
    static string[] Ids() => ArchetypeLibrary.Ids.ToArray();
    static LabWorld World(string id, string paint, Func<double, float> wind, float bearing, params string[] options) => new LabWorld(new[] { new StructurePlacement { Id = 1, Archetype = id, Name = id, Paint = paint, Seed = 11, Options = options } }, wind, bearing);
    static void Pose(LabWorld w, string id) => w.Frame(new Vector3(0f, 1.6f, 14f));

    static void Stats(string id)
    {
        var w = World(id, "white", t => 5f, 0f); if (w.Structures.All.Count == 0) { Console.WriteLine(id + ": not in the library yet"); return; } var clock = Stopwatch.StartNew(); w.Build(); BuildingMeshes m = w.View.Buildings[0].M;
        Console.WriteLine($"{id}: {m.Archetype.Components.Length} components, {m.Remainders.Length} remainders, built in {clock.ElapsedMilliseconds} ms (work {m.BuildMilliseconds}); " + string.Join("; ", m.Layers.Select((l, i) => l.Mesh == null ? null : $"{(Layer)i} {l.Triangles} tri {l.Vertices} vtx [{string.Join(" ", l.Finishes)}]").Where(s => s != null))); if (w.View.Materials.Missing.Count > 0) Console.WriteLine("  stand-ins: " + string.Join(", ", w.View.Materials.Missing));
    }

    static void Blow(string id, string folder, string paint, float peak, float bearing, int frames)
    {
        Directory.CreateDirectory(folder); float rate = 1.5f; double first = -1.0; var w = World(id, paint, t => MathF.Min(peak, 26f + rate * (float)t), bearing); w.Build(); StructureInstance s = w.Structures.All[0]; var eye = new Vector3(0f, 1.6f, 14f); w.Frame(eye); int all = s.RemainingComponents;
        // pictures start when the first part goes and end when the wind has done its worst
        double end = (peak - 26f) / rate + 6.0; for (; w.Sim.Time < end && !s.AnyDamage;) w.Run(0.1); first = Math.Max(0.0, w.Sim.Time - 0.2); double step = Math.Max(0.25, (end - first) / (frames - 1)); Export.Write(Path.Combine(folder, "00.bin"), w);
        for (int i = 1; i < frames; i++) { int ticks = (int)Math.Round(step * 60.0); for (int k = 0; k < ticks; k++) { w.Run(1.0 / 60.0); w.Frame(eye); } Export.Write(Path.Combine(folder, i.ToString("00") + ".bin"), w); Console.WriteLine($"  t {w.Sim.Time:0.0} s, wind {Math.Min(peak, 26f + rate * w.Sim.Time):0} m/s, {s.RemainingComponents}/{all} parts left"); }
    }
}
