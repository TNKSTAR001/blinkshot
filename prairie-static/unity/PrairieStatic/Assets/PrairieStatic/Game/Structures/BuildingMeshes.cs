using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>One drawable layer: a mesh and the finish of each submesh.</summary>
    public sealed class MeshLayer { public Mesh Mesh; public readonly List<string> Finishes = new List<string>(); public int Triangles, Vertices; }

    /// <summary>
    /// Everything that all buildings of one kind share: the meshes, which piece hangs on which, how far each piece reaches. Made once while loading, a few components at a time.
    /// </summary>
    public sealed class BuildingMeshes
    {
        public readonly StructureArchetype Archetype; public readonly MeshLayer[] Layers = new MeshLayer[(int)Layer.Count];
        /// <summary>Components come first, then what stays behind when one goes (see Remainder).</summary>
        public Remainder[] Remainders; public int Pieces => Archetype.Components.Length + Remainders.Length;
        /// <summary>Finish and paint of each colour of the far version.</summary>
        public Look[] FarLooks; public Bounds Bounds;
        /// <summary>Buildings one can see into at any time: no wall covering hides the frame.</summary>
        public bool Open; public float Radius; public int BuildMilliseconds;
        /// <summary>Layer that each component is drawn in.</summary>
        public Layer[] LayerOf; public bool[] Covered;
        /// <summary>Room on the inner side of each component, -1 for none.</summary>
        public int[] RoomOf;

        static readonly ComponentMesher Mesher = new ComponentMesher(); static readonly BuildingOcclusion Shut = new BuildingOcclusion(), Bared = new BuildingOcclusion();

        public BuildingMeshes(StructureArchetype a) { Archetype = a; }

        public ComponentDef Owner(int piece) { int n = Archetype.Components.Length; return Archetype.Components[piece < n ? piece : Remainders[piece - n].Component]; }

        /// <summary>Yields the share done after every few milliseconds of work.</summary>
        public IEnumerator<float> Build()
        {
            StructureArchetype a = Archetype; int n = a.Components.Length; var clock = System.Diagnostics.Stopwatch.StartNew(); long spent = 0; Mesher.Begin(a); LayerOf = new Layer[n]; Covered = new bool[n]; int hidden = 0;
            for (int i = 0; i < n; i++)
            {
                Mesher.Add(i); LayerOf[i] = Mesher.LayerOfPiece(i, out Covered[i]); if (LayerOf[i] == Layer.Rooms || a.Components[i].Kind == ComponentKind.InteriorWall) hidden++;
                if (clock.ElapsedMilliseconds > 6) { spent += clock.ElapsedMilliseconds; yield return 0.4f * i / n; clock.Restart(); }
            }
            Mesher.End(); RoomOf = Mesher.RoomsBehind(); Remainders = Mesher.Remainders.ToArray(); FarLooks = Mesher.FarLooks.ToArray(); Open = hidden == 0; spent += clock.ElapsedMilliseconds; yield return 0.4f; clock.Restart();

            // Outside surfaces are shaded by the whole building. Frames and rooms are shaded by themselves only: how much of the sky gets in depends on what is
            // still standing and is worked out while the game runs (BuildingState).
            Shut.Fill(a, false); spent += clock.ElapsedMilliseconds; yield return 0.45f; clock.Restart(); Bared.Fill(a, true); spent += clock.ElapsedMilliseconds; yield return 0.5f; clock.Restart();
            for (int l = 0; l < Mesher.Layers.Length; l++)
            {
                PieceBuffer b = Mesher.Layers[l]; bool inside = l == (int)Layer.Core || l == (int)Layer.Rooms || l == (int)Layer.FarCore; if (l != (int)Layer.Glass)
                    for (int i = 0; i < b.Count; i += 2048) { (inside && !Open ? Bared : Shut).Shade(b, i, Mathf.Min(b.Count, i + 2048), Owner); if (clock.ElapsedMilliseconds > 6) { spent += clock.ElapsedMilliseconds; yield return 0.5f + 0.45f * (l + i / (float)b.Count) / Mesher.Layers.Length; clock.Restart(); } }
                var m = new MeshLayer { Vertices = b.Count, Triangles = b.TriangleCount }; Layers[l] = m; if (b.Count > 0) { m.Mesh = b.ToMesh(a.Id + " " + (Layer)l, m.Finishes); }
                spent += clock.ElapsedMilliseconds; yield return 0.5f + 0.45f * (l + 1f) / Mesher.Layers.Length; clock.Restart();
            }
            Vector3 lo = Vector3.one * 1e9f, hi = -lo; foreach (ComponentDef c in a.Components) { float r = Reach(c); Vector3 p = Conv.V(c.Local.Position); lo = Vector3.Min(lo, p - Vector3.one * r); hi = Vector3.Max(hi, p + Vector3.one * r); } var box = new Bounds(); box.SetMinMax(lo, hi); Bounds = box; Radius = box.extents.magnitude;
            foreach (MeshLayer m in Layers) if (m.Mesh != null) { m.Mesh.bounds = Bounds; m.Mesh.UploadMeshData(false); } BuildMilliseconds = (int)(spent + clock.ElapsedMilliseconds);
        }
        /// <summary>Distance from the middle of a component to its farthest corner.</summary>
        public static float Reach(ComponentDef c) => Conv.V(c.HalfExtents).magnitude;
        public void Destroy() { foreach (MeshLayer m in Layers) if (m?.Mesh != null) UnityEngine.Object.Destroy(m.Mesh); }
    }
}
