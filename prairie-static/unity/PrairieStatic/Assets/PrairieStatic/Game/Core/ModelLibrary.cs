using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game
{
    public sealed class ModelNode
    {
        public string Name; public int Parent = -1; public int[] Children = Array.Empty<int>(); public Vector3 Position; public Quaternion Rotation = Quaternion.identity; public Vector3 Scale = Vector3.one; public int Mesh = -1, Skin = -1;
    }
    public sealed class ModelMesh { public string Name; public Mesh Mesh; /** Material names, one per submesh. */ public string[] Materials; }
    public sealed class ModelSkin { public int[] Joints; public Matrix4x4[] BindPoses; public int Root = -1; }

    /// <summary>A parsed model file: engine meshes plus its node tree. Shared by every instance.</summary>
    public sealed class ModelAsset
    {
        public string Name; public ModelNode[] Nodes; public int[] Roots; public ModelMesh[] Meshes; public ModelSkin[] Skins;
        public int Find(string node) { for (int i = 0; i < Nodes.Length; i++) if (Nodes[i].Name == node) return i; return -1; }
        /// <summary>Highest detail level any node name mentions; 0 when the model has only one.</summary>
        public int LastLod { get; internal set; }

        /// <summary>"body_LOD2" gives ("body", 2); names without a suffix give -1.</summary>
        internal static int LodOf(string name)
        {
            int i = name.LastIndexOf("_LOD", StringComparison.Ordinal);
            return i >= 0 && i + 5 == name.Length && name[i + 4] >= '0' && name[i + 4] <= '9' ? name[i + 4] - '0' : -1;
        }
        internal static string LodBase(string name) => LodOf(name) < 0 ? name : name.Substring(0, name.Length - 5);
    }

    /// <summary>One placed copy of a model. Nodes are looked up by name; detail levels switch whole nodes on and off.</summary>
    public sealed class ModelInstance
    {
        public ModelAsset Asset; public GameObject Root; public Transform[] Nodes; public Renderer[] Renderers;
        internal int[] NodeLod, NodeLast; int _lod = -1;
        public Transform Node(string name) { int i = Asset.Find(name); return i < 0 ? null : Nodes[i]; }
        public Renderer RendererOf(string node) { int i = Asset.Find(node); return i < 0 ? null : Renderers[i]; }
        public int Lod => _lod;
        /// <summary>Shows one detail level. A part that has fewer levels keeps its last one.</summary>
        public void SetLod(int lod)
        {
            lod = Mathf.Clamp(lod, 0, Asset.LastLod); if (lod == _lod) return; _lod = lod;
            for (int i = 0; i < Nodes.Length; i++) if (NodeLod[i] >= 0) { bool on = NodeLod[i] == Mathf.Min(lod, NodeLast[i]); if (Nodes[i].gameObject.activeSelf != on) Nodes[i].gameObject.SetActive(on); }
        }
        public void SetVisible(bool visible) { if (Root.activeSelf != visible) Root.SetActive(visible); }
        public void Destroy() { if (Root != null) UnityEngine.Object.Destroy(Root); Root = null; }
    }

    /// <summary>Loads Resources/Models/&lt;name&gt;.glb.bytes once and places copies.</summary>
    public sealed class ModelLibrary
    {
        readonly Dictionary<string, ModelAsset> _assets = new Dictionary<string, ModelAsset>(StringComparer.Ordinal);
        readonly MaterialLibrary _materials;
        public ModelLibrary(MaterialLibrary materials) { _materials = materials; }

        /// <summary>Null when the file is missing or damaged; the reason is logged once.</summary>
        public ModelAsset Load(string name)
        {
            if (_assets.TryGetValue(name, out ModelAsset a)) return a;
            var file = Resources.Load<TextAsset>("Models/" + name + ".glb");
            if (file == null) Debug.LogWarning("No model Models/" + name + ".glb.bytes");
            else
            {
                try { a = GlbLoader.Load(name, file.bytes); }
                catch (Exception e) when (e is FormatException || e is IndexOutOfRangeException || e is ArgumentException) { Debug.LogError("Model " + name + " cannot be read: " + e.Message); }
            }
            _assets[name] = a; return a;
        }

        /// <summary>materialFor lets a caller swap materials by name (liveries, wear); null uses the library as is.</summary>
        public ModelInstance Place(string name, Transform parent, Func<string, Material> materialFor = null) { ModelAsset a = Load(name); return a == null ? null : Place(a, parent, materialFor); }
        public ModelInstance Place(ModelAsset a, Transform parent, Func<string, Material> materialFor = null)
        {
            var root = new GameObject(a.Name); root.transform.SetParent(parent, false); int n = a.Nodes.Length;
            var inst = new ModelInstance { Asset = a, Root = root, Nodes = new Transform[n], Renderers = new Renderer[n], NodeLod = new int[n], NodeLast = new int[n] };
            for (int i = 0; i < n; i++) { inst.Nodes[i] = new GameObject(a.Nodes[i].Name).transform; inst.NodeLod[i] = ModelAsset.LodOf(a.Nodes[i].Name); }
            for (int i = 0; i < n; i++)
            {
                ModelNode d = a.Nodes[i]; Transform t = inst.Nodes[i]; t.SetParent(d.Parent < 0 ? root.transform : inst.Nodes[d.Parent], false); t.localPosition = d.Position; t.localRotation = d.Rotation; t.localScale = d.Scale;
                if (inst.NodeLod[i] < 0) continue; string b = ModelAsset.LodBase(d.Name); int last = 0;
                for (int k = 0; k < n; k++) if (inst.NodeLod[k] > last && ModelAsset.LodBase(a.Nodes[k].Name) == b) last = inst.NodeLod[k]; inst.NodeLast[i] = last;
            }
            for (int i = 0; i < n; i++)
            {
                ModelNode d = a.Nodes[i]; if (d.Mesh < 0) continue; ModelMesh mesh = a.Meshes[d.Mesh]; var mats = new Material[mesh.Materials.Length];
                for (int k = 0; k < mats.Length; k++) { Material custom = materialFor?.Invoke(mesh.Materials[k]); mats[k] = custom != null ? custom : _materials.Get(mesh.Materials[k]); }
                GameObject go = inst.Nodes[i].gameObject;
                if (d.Skin >= 0)
                {
                    ModelSkin skin = a.Skins[d.Skin]; var bones = new Transform[skin.Joints.Length]; for (int k = 0; k < bones.Length; k++) bones[k] = inst.Nodes[skin.Joints[k]];
                    var r = go.AddComponent<SkinnedMeshRenderer>(); r.sharedMesh = mesh.Mesh; r.bones = bones; r.rootBone = skin.Root >= 0 ? inst.Nodes[skin.Root] : bones[0]; r.localBounds = mesh.Mesh.bounds; r.sharedMaterials = mats; inst.Renderers[i] = r;
                }
                else { go.AddComponent<MeshFilter>().sharedMesh = mesh.Mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats; inst.Renderers[i] = r; }
            }
            inst.SetLod(0); return inst;
        }
    }
}
