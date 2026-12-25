using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>A part of a prop that keeps its shape: the body, or something that turns, is shown only on some copies, or gives off light. Drawn with one batch per level of detail.</summary>
    internal sealed class PropPart
    {
        public string Name; /** Part it hangs on, -1 for the prop itself. */ public int Parent = -1; public Matrix4x4 Rest = Matrix4x4.identity; public PropBatch[] Lods; public bool Lamp; /** The same lamp switched off. */ public PropBatch[] Dark;
        public PropBatch At(int lod, bool dark = false) { PropBatch[] l = dark && Dark != null ? Dark : Lods; return l == null || l.Length == 0 ? null : l[Mathf.Min(lod, l.Length - 1)]; }
    }

    /// <summary>
    /// A model from the library made ready for drawing many copies: everything that never moves is merged into one mesh per level of detail, with one submesh
    /// per material. When the file is missing a plain body of the right size takes its place.
    /// </summary>
    internal sealed class PropModel
    {
        static readonly HashSet<string> Moving = new HashSet<string> { "head", "wheel", "tail", "leaf", "arm", "arm_lamps", "flasher_r", "flasher_l", "lamp", "lamp_r", "lamp_l", "panel_closed", "face_55", "face_35", "face_25", "blade_x", "blade_z", "blade_x_plain", "blade_z_plain" };
        static readonly int Emission = Shader.PropertyToID("_Emission");
        public string Name; public PropPart[] Parts; public Bounds Bounds; public float Radius; public int Lods = 1; public bool StandIn; public readonly List<Mesh> Meshes = new List<Mesh>();
        public int Find(string part) { for (int i = 0; i < Parts.Length; i++) if (Parts[i].Name == part) return i; return -1; }
        /// <summary>Rest pose of a part in the frame of the prop.</summary>
        public Matrix4x4 RestOf(int part) { Matrix4x4 m = Parts[part].Rest; for (int p = Parts[part].Parent; p >= 0; p = Parts[p].Parent) m = Parts[p].Rest * m; return m; }

        public static PropModel From(ModelAsset a, PropMaterials materials)
        {
            int n = a.Nodes.Length; var part = new int[n]; var local = new Matrix4x4[n]; var parts = new List<PropPart> { new PropPart { Name = "" } }; var order = new List<int>(n); foreach (int r in a.Roots) order.Add(r); for (int k = 0; k < order.Count; k++) foreach (int c in a.Nodes[order[k]].Children) order.Add(c);
            foreach (int i in order)
            {
                ModelNode d = a.Nodes[i]; Matrix4x4 t = Matrix4x4.TRS(d.Position, d.Rotation, d.Scale); int up = d.Parent < 0 ? 0 : part[d.Parent]; if (d.Parent >= 0) t = local[d.Parent] * t;
                if (Moving.Contains(d.Name)) { part[i] = parts.Count; parts.Add(new PropPart { Name = d.Name, Parent = up, Rest = t }); local[i] = Matrix4x4.identity; } else { part[i] = up; local[i] = t; }
            }
            var m = new PropModel { Name = a.Name, Lods = a.LastLod + 1 }; bool first = true;
            for (int p = 0; p < parts.Count; p++)
            {
                var levels = new List<PropBatch>(); for (int lod = 0; lod < m.Lods; lod++)
                {
                    // Every mesh of this part at this level, sorted by material.
                    var by = new Dictionary<string, List<CombineInstance>>(); var names = new List<string>();
                    foreach (int i in order)
                    {
                        ModelNode d = a.Nodes[i]; if (part[i] != p || d.Mesh < 0) continue; int own = ModelAsset.LodOf(d.Name); if (own >= 0) { int last = 0; string b = ModelAsset.LodBase(d.Name); foreach (ModelNode o in a.Nodes) if (ModelAsset.LodOf(o.Name) > last && ModelAsset.LodBase(o.Name) == b) last = ModelAsset.LodOf(o.Name); if (own != Mathf.Min(lod, last)) continue; }
                        ModelMesh mesh = a.Meshes[d.Mesh]; for (int s = 0; s < mesh.Materials.Length; s++) { string name = mesh.Materials[s]; if (!by.TryGetValue(name, out var l)) { by[name] = l = new List<CombineInstance>(); names.Add(name); } l.Add(new CombineInstance { mesh = mesh.Mesh, subMeshIndex = s, transform = local[i] }); }
                    }
                    if (names.Count == 0) continue; Mesh whole = Merge(m, by, names, a.Name + " " + parts[p].Name); var mats = new Material[names.Count]; for (int s = 0; s < mats.Length; s++) mats[s] = materials.Get(names[s]); levels.Add(new PropBatch(whole, mats)); levels[levels.Count - 1].Clear();
                    if (lod == 0) { Bounds b = Moved(whole.bounds, m, parts, p); if (first) { m.Bounds = b; first = false; } else m.Bounds.Encapsulate(b); }
                }
                parts[p].Lods = levels.ToArray(); parts[p].Lamp = parts[p].Name.Contains("lamp") || parts[p].Name.StartsWith("flasher"); if (parts[p].Lamp) parts[p].Dark = Darkened(levels, materials);
            }
            m.Parts = parts.ToArray(); m.Radius = m.Bounds.extents.magnitude; return m;
        }
        static Bounds Moved(Bounds b, PropModel m, List<PropPart> parts, int p)
        {
            Matrix4x4 t = parts[p].Rest; for (int u = parts[p].Parent; u >= 0; u = parts[u].Parent) t = parts[u].Rest * t; var r = new Bounds(t.MultiplyPoint3x4(b.center), Vector3.zero); for (int k = 0; k < 8; k++) r.Encapsulate(t.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1)))); return r;
        }
        static Mesh Merge(PropModel m, Dictionary<string, List<CombineInstance>> by, List<string> names, string name)
        {
            var groups = new CombineInstance[names.Count]; for (int s = 0; s < groups.Length; s++) { var g = new Mesh { name = name }; g.CombineMeshes(by[names[s]].ToArray(), true, true); groups[s] = new CombineInstance { mesh = g, subMeshIndex = 0, transform = Matrix4x4.identity }; }
            Mesh whole; if (groups.Length == 1) whole = groups[0].mesh; else { whole = new Mesh { name = name }; whole.CombineMeshes(groups, false, false); foreach (CombineInstance g in groups) Object.Destroy(g.mesh); } whole.RecalculateBounds(); m.Meshes.Add(whole); return whole;
        }
        static PropBatch[] Darkened(List<PropBatch> lit, PropMaterials materials)
        {
            var l = new PropBatch[lit.Count]; Material[] dark = null; for (int i = 0; i < l.Length; i++)
            {
                if (dark == null || dark.Length != lit[i].Materials.Length) { dark = new Material[lit[i].Materials.Length]; for (int s = 0; s < dark.Length; s++) { dark[s] = materials.Own(new Material(lit[i].Materials[s])); dark[s].SetColor(Emission, Color.black); dark[s].enableInstancing = true; } }
                l[i] = new PropBatch(lit[i].Mesh, dark); l[i].Clear();
            }
            return l;
        }

        /// <summary>From builders of our own: one per level of detail, all of them one still part.</summary>
        public static PropModel From(string name, PropMaterials materials, params MeshBuilder[] levels)
        {
            var m = new PropModel { Name = name, Lods = levels.Length, StandIn = true }; var p = new PropPart { Name = "", Lods = new PropBatch[levels.Length] }; for (int i = 0; i < levels.Length; i++) { Mesh mesh = levels[i].ToMesh(name + " " + i); m.Meshes.Add(mesh); p.Lods[i] = new PropBatch(mesh, materials.Get(levels[i].Materials)); p.Lods[i].Clear(); if (i == 0) m.Bounds = mesh.bounds; }
            m.Parts = new[] { p }; m.Radius = m.Bounds.extents.magnitude; return m;
        }
        /// <summary>A cheaper mesh for when the thing is only a few pixels high; every other part is left out at that distance.</summary>
        public void AddFar(MeshBuilder b, PropMaterials materials)
        {
            Mesh mesh = b.ToMesh(Name + " far"); Meshes.Add(mesh); var far = new PropBatch(mesh, materials.Get(b.Materials)); far.Clear(); var l = new List<PropBatch>(Parts[0].Lods); while (l.Count < Lods) l.Add(l[l.Count - 1]); l.Add(far); Parts[0].Lods = l.ToArray(); Lods++;
        }
        public void Clear() { foreach (PropPart p in Parts) { if (p.Lods != null) foreach (PropBatch b in p.Lods) b.Clear(); if (p.Dark != null) foreach (PropBatch b in p.Dark) b.Clear(); } }
        public void Destroy() { foreach (Mesh m in Meshes) Object.Destroy(m); Meshes.Clear(); }
    }
}
