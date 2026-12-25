using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>Four scripted fingers on the driving controls, with their paths drawn over the page.</summary>
    internal static class HandScript
    {
        public static void Play(Bench bench, string folder)
        {
            var page = bench.Root.GetComponentInChildren<HandsPage>(); float k = page.GetComponent<Canvas>().scaleFactor; Vector2 P(float x, float y) => new Vector2(x * k, bench.Target.Height - y * k);
            var over = Kit.Sheet(bench.Root.transform, "Fingers", 50).transform; var marks = new Dictionary<int, (RectTransform Ring, Trace Path, List<Vector2> Points)>();
            void Move(int id, Vector2 p, bool first)
            {
                bench.Touch(id, p.x, p.y); if (!marks.TryGetValue(id, out var m)) { var ring = Kit.Box(over, 0f, 0f, 64f, 64f, Kit.C(0xECE4D2, 60)); ring.sprite = Kit.Disc; ring.raycastTarget = false; ring.rectTransform.pivot = new Vector2(0.5f, 0.5f); var path = Kit.Add<Trace>(over, "Path", 0f, 0f, 1600f, 740f); path.raycastTarget = false; path.color = Kit.C(0xECE4D2, 150); path.Width = 2f; Kit.Text(ring.transform, id.ToString(), 0f, 0f, 64f, 64f, 24f, Kit.Mono, Kit.Bone, TMPro.TextAlignmentOptions.Center); marks[id] = m = (ring.rectTransform, path, new List<Vector2>()); }
                var u = new Vector2(p.x / k, p.y / k - bench.Target.Height / k); m.Ring.anchoredPosition = u; if (m.Points.Count == 0 || (m.Points[m.Points.Count - 1] - u).magnitude > 3f) { m.Points.Add(u); m.Path.Points = m.Points.ToArray(); m.Path.Changed(); }
            }
            Vector2 Rim(float degrees) { float a = degrees * Mathf.Deg2Rad; return P(240f + 136f * Mathf.Sin(a), 532f - 136f * Mathf.Cos(a)); }
            for (int f = 0; f < 150; f++)
            {
                float t = f / 60f; if (f >= 5) Move(0, Rim(-70f + 95f * Mathf.SmoothStep(0f, 1f, (f - 5) / 80f)), f == 5); if (f >= 25) Move(3, P(1440f, 640f - 190f * Mathf.SmoothStep(0f, 1f, (f - 25) / 50f)), f == 25); if (f >= 40 && f <= 130) Move(4, P(660f + 230f * Mathf.SmoothStep(0f, 1f, (f - 40) / 90f), 330f - 90f * Mathf.Sin((f - 40) / 90f * Mathf.PI)), f == 40); if (f == 131) bench.Lift(4);
                if (f == 70) Move(5, P(790f, 596f), true); if (f == 78) { bench.Lift(5); marks[5].Ring.gameObject.SetActive(false); } bench.Step(); if (f == 100) { bench.Draw(); bench.Target.Save(Path.Combine(folder, "hands-moving.png")); }
            }
            Console.WriteLine("hands: steer " + page.Steer.Degrees.ToString("0") + ", gas " + page.Gas.Value.ToString("0.00") + ", brake " + page.Brake.Value.ToString("0.00") + ", look " + page.Look.Angles + ", horn " + page.Horns);
        }
    }
}
