using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// Paint jobs by material swap. A livery called "county_roads" uses the material "veh_paint_county_roads" where the library has one in place of "veh_paint", and so on for every other material of the
    /// model; what it does not have stays as it is. Liveries without a picture of their own are mixed from the plain paint here.
    /// </summary>
    internal static class VehicleLivery
    {
        struct Mix { public string Livery; public Color Tint; public float Smoothness, Dust; }
        // Tints are linear and multiply the plain paint; they matter only until a livery has its own texture.
        static readonly Mix[] Mixes =
        {
            new Mix { Livery = "faded_red", Tint = new Color(0.46f, 0.075f, 0.052f), Smoothness = 0.62f, Dust = 0.10f }, new Mix { Livery = "county_roads", Tint = new Color(0.86f, 0.52f, 0.055f), Smoothness = 0.74f, Dust = 0.05f },
            new Mix { Livery = "loaner_white", Tint = new Color(0.74f, 0.74f, 0.71f), Smoothness = 0.70f, Dust = 0.12f }, new Mix { Livery = "silver", Tint = new Color(0.40f, 0.42f, 0.43f), Smoothness = 0.82f }, new Mix { Livery = "dark_green", Tint = new Color(0.035f, 0.085f, 0.055f), Smoothness = 0.78f },
            new Mix { Livery = "blue", Tint = new Color(0.045f, 0.095f, 0.22f), Smoothness = 0.80f }, new Mix { Livery = "tan", Tint = new Color(0.42f, 0.33f, 0.22f), Smoothness = 0.70f }, new Mix { Livery = "black", Tint = new Color(0.022f, 0.022f, 0.024f), Smoothness = 0.84f }
        };
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Smoothness = Shader.PropertyToID("_Smoothness"), Coat = Shader.PropertyToID("_Coat");

        /// <summary>A material of the model in a livery, as a copy that belongs to the caller.</summary>
        public static Material Own(MaterialLibrary library, string name, string livery)
        {
            string special = string.IsNullOrEmpty(livery) ? null : name + "_" + livery; if (special != null && library.Has(special)) return library.Clone(special);
            Material m = library.Clone(name); if (name != "veh_paint" && name != "veh_paint_in" || library.Has(name) && (livery == "faded_red" || string.IsNullOrEmpty(livery))) return m;
            Mix mix = Find(livery); m.SetColor(BaseColor, mix.Tint.gamma); m.SetFloat(Smoothness, mix.Smoothness); if (name == "veh_paint") m.SetFloat(Coat, 0.75f); return m;
        }
        static Mix Find(string livery)
        {
            for (int i = 0; i < Mixes.Length; i++) if (Mixes[i].Livery == livery) return Mixes[i];
            uint h = 2166136261u; foreach (char c in livery ?? "") h = (h ^ c) * 16777619u; return Mixes[h % (uint)Mixes.Length];                       // an unknown name still gets one colour, always the same
        }
        /// <summary>How much dust the paint shows on a dry day before anything has happened to it.</summary>
        public static float OldDust(string livery) => Find(livery).Dust;
    }

    /// <summary>
    /// The materials of one vehicle. Everything outside is a copy of its own, because rain, dust and mud lie on each vehicle differently; the cab uses the library's shared ones. Also remembers which renderer
    /// slot holds which material, so that lamps, tyres, mirrors and screens can be given theirs.
    /// </summary>
    internal sealed class VehicleMaterials
    {
        public readonly ModelInstance Model; readonly MaterialLibrary _library; readonly string _livery; readonly Dictionary<string, Material> _own = new Dictionary<string, Material>(StringComparer.Ordinal); readonly List<Material> _all = new List<Material>();
        public readonly bool[] Inside;

        public VehicleMaterials(ModelInstance model, MaterialLibrary library, string livery)
        {
            Model = model; _library = library; _livery = livery; Inside = new bool[model.Nodes.Length];
            for (int i = 0; i < Inside.Length; i++) Inside[i] = Under(model.Asset, i, "interior") || Under(model.Asset, i, "roof_inner");
            for (int i = 0; i < model.Renderers.Length; i++)
            {
                Renderer r = model.Renderers[i]; if (r == null || Inside[i]) continue; string[] names = Names(i); Material[] m = r.sharedMaterials;
                for (int k = 0; k < m.Length; k++) m[k] = Shared(names[k]); r.sharedMaterials = m;
            }
        }

        static bool Under(ModelAsset a, int node, string ancestor) { for (int i = node; i >= 0; i = a.Nodes[i].Parent) if (a.Nodes[i].Name == ancestor) return true; return false; }
        /// <summary>Material names of a node's mesh, one per slot.</summary>
        public string[] Names(int node) { int mesh = Model.Asset.Nodes[node].Mesh; return mesh < 0 ? Array.Empty<string>() : Model.Asset.Meshes[mesh].Materials; }

        /// <summary>This vehicle's copy of a material, one for all the outside parts that use it.</summary>
        public Material Shared(string name)
        {
            if (_own.TryGetValue(name, out Material m)) return m; m = VehicleLivery.Own(_library, name, _livery); m.name = name; _own.Add(name, m); _all.Add(m); return m;
        }
        /// <summary>One more copy, for a part that changes on its own: a lens, a pane, a tyre.</summary>
        public Material Another(string name) { Material m = VehicleLivery.Own(_library, name, _livery); m.name = name; _all.Add(m); return m; }
        /// <summary>Leaves a material out of the weather that lies on the body: panes and lamps in the dry, screens.</summary>
        public void Keep(Material m) => _dry.Add(m);
        public bool Weathers(Material m) => !_dry.Contains(m); readonly HashSet<Material> _dry = new HashSet<Material>();
        public Material Another(string name, Shader shader) { Material from = Another(name); if (shader == null) return from; var m = new Material(shader) { name = name }; m.CopyPropertiesFromMaterial(from); if (m.shader != shader) m.shader = shader; _all.Remove(from); UnityEngine.Object.Destroy(from); _all.Add(m); return m; }

        /// <summary>Replaces a material on every node at or under one node. Returns how many slots took it.</summary>
        public int Give(Transform node, string name, Material material)
        {
            int n = 0; if (node == null) return 0;
            for (int i = 0; i < Model.Renderers.Length; i++)
            {
                Renderer r = Model.Renderers[i]; if (r == null || !IsUnder(Model.Nodes[i], node)) continue; string[] names = Names(i); Material[] m = null;
                for (int k = 0; k < names.Length; k++) if (names[k] == name) { m = m ?? r.sharedMaterials; m[k] = material; n++; }
                if (m != null) r.sharedMaterials = m;
            }
            return n;
        }
        /// <summary>The first material at or under a node whose name starts like this, or null.</summary>
        public string Named(Transform node, string start)
        {
            for (int i = 0; i < Model.Renderers.Length; i++) { if (Model.Renderers[i] == null || !IsUnder(Model.Nodes[i], node)) continue; foreach (string n in Names(i)) if (n.StartsWith(start, StringComparison.Ordinal)) return n; } return null;
        }
        public bool Uses(Transform node, string name)
        {
            for (int i = 0; i < Model.Renderers.Length; i++) if (Model.Renderers[i] != null && IsUnder(Model.Nodes[i], node) && Array.IndexOf(Names(i), name) >= 0) return true; return false;
        }
        static bool IsUnder(Transform t, Transform root) { for (; t != null; t = t.parent) if (ReferenceEquals(t, root) || t == root) return true; return false; }

        public List<Material> All => _all;
        public void Destroy() { foreach (Material m in _all) if (m != null) UnityEngine.Object.Destroy(m); _all.Clear(); _own.Clear(); }
    }
}
