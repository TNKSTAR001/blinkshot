using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PrairieStatic.Game;
using PrairieStatic.Game.Structures;
using UnityEngine;

/// <summary>
/// Writes what is on display as plain arrays for look.py: every layer that is switched on, each vertex moved the way the vertex shader does it, with the paint, weather and shade it would get.
/// Numbers are little-endian floats; a text header names the finishes. +Y up, left-handed; look.py mirrors X.
/// </summary>
static class Export
{
    public static void Write(string path, LabWorld w, string only = null)
    {
        var data = new List<float>(); var index = new List<int>(); var head = new StringBuilder(); int triangles = 0;
        foreach (BuildingInstance b in w.View.Buildings) for (int l = 0; l < b.M.Layers.Length; l++)
        {
            MeshLayer layer = b.M.Layers[l]; if (layer.Mesh == null) continue; string name = ((Layer)l).ToString(); bool shown = only != null ? only.Contains(name.ToLowerInvariant()) : b.Shows((Layer)l); if (!shown) continue; Matrix4x4 at = b.Root.localToWorldMatrix; Vector3[] p = layer.Mesh.vertices, n = layer.Mesh.normals; Vector2[] uv = layer.Mesh.uv, id = layer.Mesh.uv2; Color32[] c = layer.Mesh.colors32;
            int first = data.Count / 20; var there = new bool[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                int piece = (int)(id[i].x + 0.5f); there[i] = b.State.Transform(piece, ref p[i], ref n[i]); Vector3 q = at.MultiplyPoint3x4(p[i]), m = at.MultiplyVector(n[i]); Vector4 weather = b.State.WeatherOf(piece), shape = b.State.ShapeOf(piece); Color paint = (Layer)l == Layer.Glass ? Color.white : b.State.PaintOf((int)id[i].y);
                data.Add(q.x); data.Add(q.y); data.Add(q.z); data.Add(m.x); data.Add(m.y); data.Add(m.z); data.Add(uv[i].x); data.Add(uv[i].y); data.Add(c[i].r / 255f); data.Add(c[i].g / 255f); data.Add(c[i].b / 255f); data.Add(c[i].a / 255f); data.Add(paint.r); data.Add(paint.g); data.Add(paint.b); data.Add(paint.a); data.Add(weather.x); data.Add(weather.y); data.Add(weather.z + weather.w); data.Add(shape.x);
            }
            for (int s = 0; s < layer.Mesh.subMeshCount; s++)
            {
                int start = index.Count; int[] t = layer.Mesh.GetTriangles(s); for (int i = 0; i < t.Length; i += 3) { if (!there[t[i]]) continue; index.Add(first + t[i]); index.Add(first + t[i + 1]); index.Add(first + t[i + 2]); } triangles += (index.Count - start) / 3; Finish f = Finish.Of(layer.Finishes[s]);
                head.Append(layer.Finishes[s]).Append(' ').Append(start).Append(' ').Append(index.Count - start).Append(' ').Append(f.Plain.r).Append(' ').Append(f.Plain.g).Append(' ').Append(f.Plain.b).Append(' ').Append(f.Smoothness).Append(' ').Append(f.Library.Length > 0 ? f.Library[f.Library.Length - 1] : "-").Append('\n');
            }
        }
        using (var o = new BinaryWriter(File.Create(path))) { byte[] h = Encoding.UTF8.GetBytes(head.ToString()); o.Write(h.Length); o.Write(h); o.Write(data.Count); foreach (float v in data) o.Write(v); o.Write(index.Count); foreach (int v in index) o.Write(v); }
        Console.WriteLine($"{path}: {triangles} triangles, {data.Count / 20} vertices");
    }
}
