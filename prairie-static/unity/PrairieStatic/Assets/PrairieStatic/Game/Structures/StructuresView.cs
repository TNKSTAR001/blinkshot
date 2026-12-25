using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// All buildings, the bridge, towers and every piece that came off them. Order 40. Meshes are made once per kind of building while loading; from then on a
    /// building costs a scan when its Version changes, a few hundred poses a frame while it comes apart, and one small texture upload.
    /// </summary>
    public sealed class StructuresView : IGameView
    {
        public string Name => "Structures"; public int Order => 40;
        readonly Dictionary<StructureArchetype, BuildingMeshes> _kinds = new Dictionary<StructureArchetype, BuildingMeshes>(); readonly Dictionary<string, BuildingMeshes> _byId = new Dictionary<string, BuildingMeshes>(); readonly List<BuildingInstance> _buildings = new List<BuildingInstance>(); GameContext _g; StructuresMaterials _kit; Transform _root;
        public IReadOnlyList<BuildingInstance> Buildings => _buildings; public StructuresMaterials Materials => _kit;

        public IEnumerator<float> Build(GameContext g)
        {
            _g = g; _kit = new StructuresMaterials(g.Materials); _root = new GameObject("Structures").transform; _root.SetParent(g.Root, false); IReadOnlyList<StructureInstance> all = g.Sim.Structures.All;
            for (int i = 0; i < all.Count; i++) { IEnumerator<float> work = Prepare(all[i].Archetype); while (work.MoveNext()) yield return (i + work.Current) / all.Count; Add(all[i]); yield return (i + 1f) / all.Count; }
        }
        IEnumerator<float> Prepare(StructureArchetype a)
        {
            // buildings of one kind differ only in the compass names of their parts, so they share their meshes
            if (_byId.ContainsKey(a.Id)) yield break; var m = new BuildingMeshes(a); IEnumerator<float> work = m.Build(); while (work.MoveNext()) yield return work.Current; _byId[a.Id] = m;
        }
        void Add(StructureInstance s) => _buildings.Add(new BuildingInstance(_g, s, _byId[s.Archetype.Id], _kit, _root));

        public void OnEvent(in SimEvent e) { }

        public void Frame(in FrameInfo f)
        {
            IReadOnlyList<StructureInstance> all = _g.Sim.Structures.All; if (_buildings.Count < all.Count) Late(all[_buildings.Count]); Vector3 camera = _g.View.Position; int inside = -1; if (_g.Sim.Structures.IsSheltered(Conv.S(camera), out int building, out _)) inside = building; float detail = _g.Quality.StructureDetailDistance * 0.45f;
            foreach (BuildingInstance b in _buildings) b.Frame(f, camera, detail + b.M.Radius * 0.4f, b.S.Id == inside);
        }
        /// <summary>A building placed while the game runs (wind lab). Its meshes are made on the spot, which costs one long frame.</summary>
        void Late(StructureInstance s) { IEnumerator<float> work = Prepare(s.Archetype); while (work.MoveNext()) { } Add(s); }

        public void Teardown() { foreach (BuildingInstance b in _buildings) b.Destroy(); _buildings.Clear(); foreach (BuildingMeshes m in _byId.Values) m.Destroy(); _byId.Clear(); _kinds.Clear(); _kit?.Destroy(); if (_root != null) Object.Destroy(_root.gameObject); _root = null; }
    }
}
