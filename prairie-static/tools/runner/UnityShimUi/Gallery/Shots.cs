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
            Page("widgets", WidgetsPage.Build, () =>
            {
                Vector2 At(Component c, float u = 0.5f, float v = 0.5f) { var r = (RectTransform)c.transform; return r.TransformPoint(new Vector3(Mathf.Lerp(r.rect.xMin, r.rect.xMax, u), Mathf.Lerp(r.rect.yMin, r.rect.yMax, v))); }
                Vector2 hover = At(WidgetsPage.Hovered), held = At(WidgetsPage.Held), list = At(WidgetsPage.List, 0.5f, 0.3f), knob = At(WidgetsPage.Dragged, 0.65f); bench.Mouse(hover.x, hover.y, false); bench.Touch(0, held.x, held.y); bench.Touch(1, list.x, list.y); bench.Touch(2, knob.x, knob.y); bench.Step(); for (int i = 1; i <= 20; i++) { bench.Touch(1, list.x, list.y + i * 9f); bench.Touch(2, knob.x + i * 4f, knob.y); bench.Step(); }
            });
            Page("masks", MasksPage.Build);
            Page("hands", root => HandsPage.Build(root), () => HandScript.Play(bench, folder));
            return PlayerLoop.ScriptErrors == errors ? 0 : 1;
        }
    }
}
