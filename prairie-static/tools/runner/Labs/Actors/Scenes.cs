using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PrairieStatic.Game;
using PrairieStatic.Game.Actors;

namespace PrairieStatic.Runner.ActorsLab
{
    public static partial class Scenes
    {
        public static void Run(string name)
        {
            var m = typeof(Scenes).GetMethod(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.IgnoreCase); if (m == null) { Console.WriteLine("no scene " + name); return; }
            var t = System.Diagnostics.Stopwatch.StartNew(); m.Invoke(null, null); Console.WriteLine($"{name}: {t.ElapsedMilliseconds} ms");
        }
        /// <summary>A body moved by a script: velocity in body axes and turning, with the inertia the game gives the player.</summary>
        sealed class Walker
        {
            public Vector3 Place, Velocity; public float Heading, Turning; public Func<float, (Vector3 v, float turn)> Script; public float Time, Quick = 9f;
            public void Step(float dt) { (Vector3 v, float turn) = Script(Time); Time += dt; Turning = turn; Heading += turn * dt; Vector3 to = PoseMath.RotY(Heading) * v; Velocity = Vector3.MoveTowards(Velocity, to, Quick * dt); Place += Velocity * dt; }
        }
        static Vector3 V(float x, float z) => new Vector3(x, 0f, z);

        static void Walk()
        {
            var f = new Figure("char_plain"); var ground = new PersonGround(0f, PrairieStatic.Sim.SurfaceType.Grass); var p = new Person(f.Rig, ClipPack.Shared(), ground); const float dt = 1f / 60f; const int cols = 12, tw = 150, th = 210;
            var runs = new (string name, Func<float, (Vector3, float)> script, float from, float step)[]
            {
                ("START", t => (V(0, t < 0.5f ? 0 : 1.6f), 0), 0.42f, 0.1f), ("WALK 1.6", t => (V(0, 1.6f), 0), 2f, 0.09f), ("STOP", t => (V(0, t < 2f ? 1.6f : 0), 0), 1.95f, 0.1f), ("JOG 3.4", t => (V(0, 3.4f), 0), 2f, 0.07f), ("SPRINT 5.6", t => (V(0, 5.6f), 0), 2f, 0.06f),
                ("BACK 1.2", t => (V(0, -1.2f), 0), 2f, 0.1f), ("LEFT 1.3", t => (V(-1.3f, 0), 0), 2f, 0.1f), ("DIAGONAL", t => (V(1.1f, 1.1f), 0), 2f, 0.1f), ("TURN IN PLACE", t => (V(0, 0), t > 0.5f && t < 1.5f ? 1.6f : 0f), 0.6f, 0.12f)
            };
            var sheet = new Sheet(cols * tw, runs.Length * th); var csv = new StringBuilder("run,t,lx,lz,rx,rz,lp,rp,hip,drop,slipL,slipR\n"); var r = new Raster(tw, th);
            for (int k = 0; k < runs.Length; k++)
            {
                var (name, script, from, step) = runs[k]; var w = new Walker { Script = script }; var g = new GaitWish { Feet = true, Place = w.Place }; p.Gait.Reset(g, p.Rig, p.Feet); int shot = 0; Vector3 lc = default, rc = default; bool lp = false, rp = false; float worst = 0f, total = 0f; int planted = 0; float reach = 0f;
                for (int i = 0; i < 400; i++)
                {
                    w.Step(dt); g.Place = w.Place; g.Velocity = w.Velocity; g.Heading = w.Heading; g.Turning = w.Turning; p.Frame(g, dt); f.At(w.Place, w.Heading); float t = (i + 1) * dt;
                    Vector3 a = Sole(p, 0, w), b = Sole(p, 1, w); float sl = lp && p.Feet.F[0].Planted ? (a - lc).magnitude : 0f, sr = rp && p.Feet.F[1].Planted ? (b - rc).magnitude : 0f; worst = Mathf.Max(worst, Mathf.Max(sl, sr)); total += sl + sr; planted += (p.Feet.F[0].Planted ? 1 : 0) + (p.Feet.F[1].Planted ? 1 : 0); reach = Mathf.Max(reach, Mathf.Max(Miss(p, 0, w), Miss(p, 1, w)));
                    lp = p.Feet.F[0].Planted; rp = p.Feet.F[1].Planted; lc = a; rc = b; csv.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.000},{2:0.0000},{3:0.0000},{4:0.0000},{5:0.0000},{6},{7},{8:0.0000},{9:0.0000},{10:0.00000},{11:0.00000}", name, t, a.x, a.z, b.x, b.z, lp ? 1 : 0, rp ? 1 : 0, p.Rig.P[1].y, p.Feet.Drop, sl, sr));
                    if (shot < cols && t >= from + shot * step - 1e-4f) { r.Look(w.Place + new Vector3(2.7f, 1.15f, 0.9f), w.Place + new Vector3(0f, 0.86f, 0f), 36f); r.Floor(w.Place, 6f); f.Draw(r); r.To(sheet, shot, k, shot == 0 ? name : t.ToString("0.00", CultureInfo.InvariantCulture)); shot++; }
                }
                Console.WriteLine($"{name,-14} worst slip per frame {worst * 1000f:0.00} mm, sum {total * 1000f:0.0} mm, planted {planted / 8f:0}%, sole off target {reach * 1000f:0.0} mm");
            }
            sheet.Save(Path.Combine(Program.Out, "walk.png")); File.WriteAllText(Path.Combine(Program.Out, "walk.csv"), csv.ToString());
        }
        /// <summary>The sole point that should carry the weight, from the drawn bones.</summary>
        static Vector3 Sole(Person p, int i, Walker w) { int b = PoseBones.Foot + i * PoseBones.LegStep; Vector3 l = p.Feet.F[i].Now.Pitch > 0f ? p.Rig.Ball : p.Rig.Heel; l.x = 0f; return w.Place + PoseMath.RotY(w.Heading) * (p.Rig.P[b] + p.Rig.W[b] * l); }
        static float Miss(Person p, int i, Walker w) { if (!p.Feet.F[i].Planted) return 0f; Vector3 d = Sole(p, i, w) - p.Feet.Contact(p.Rig, i); return d.magnitude; }
    }
}
