using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Structures
{
    /// <summary>All fences, cut into stretches of about 110 m that are built, drawn and, once wind or a truck has been through, rebuilt on their own.</summary>
    internal sealed class FenceField
    {
        const float Stretch = 112f;
        sealed class Chunk { public FenceRun Run; public int From, To; public Vector3 Center; public float Radius, Built = -1f; public Mesh Solid, Lines; public Material[] Materials; public int SolidTriangles, LineTriangles; }
        readonly List<Chunk> _chunks = new List<Chunk>(); readonly PropMaterials _materials; readonly MeshBuilder _builder = new MeshBuilder(); readonly WireSheet _sheet = new WireSheet(); readonly Material _wire; int _look;
        public int Count => _chunks.Count; public int Calls, Triangles; public int Rebuilt { get; private set; }

        public FenceField(SimContext sim, PropMaterials materials)
        {
            _materials = materials; _wire = WireBatch.WireMaterial("fence wire"); FenceDef[] all = sim.District?.Fences ?? new FenceDef[0];
            for (int f = 0; f < all.Length; f++) for (int k = 0; all[f].Points != null && k + 1 < all[f].Points.Length; k++)
            {
                var run = new FenceRun(sim, all[f], f, k); if (run.Length < 0.5f) continue; int per = Mathf.Max(4, Mathf.RoundToInt(Stretch / run.Spacing)), n = Mathf.Max(1, Mathf.RoundToInt((float)run.Posts / per));
                for (int c = 0; c < n; c++) { int a = run.Posts * c / n, b = run.Posts * (c + 1) / n; Vector3 p = run.Post(a, 0f).Foot, q = run.Post(b, 0f).Foot; _chunks.Add(new Chunk { Run = run, From = a, To = b, Center = (p + q) * 0.5f + Vector3.up * 0.6f, Radius = Vector3.Distance(p, q) * 0.5f + 2.5f }); }
            }
        }
        /// <summary>Builds one stretch from the present state.</summary>
        public void Make(int i)
        {
            Chunk c = _chunks[i]; float down = c.Run.Down; FenceMesh.Build(c.Run, c.From, c.To, down, _builder, _sheet); c.Built = down; if (c.Solid != null) Object.Destroy(c.Solid);
            c.Solid = _builder.Empty ? null : _builder.ToMesh("fence"); c.Materials = _materials.Get(_builder.Materials); c.SolidTriangles = _builder.TriangleCount; c.Lines = _sheet.Fill(c.Lines, "fence lines"); c.LineTriangles = _sheet.Triangles;
        }

        public void Draw(in PropView view, float detail)
        {
            Calls = Triangles = 0; Rebuilt = 0; float solid = 85f * detail, lines = 600f;
            // One stretch a frame looks up its state again and is rebuilt when it has gone further over. The nearest are looked at more often.
            for (int k = 0; k < 6 && _chunks.Count > 0 && Rebuilt == 0; k++) { _look = (_look + 1) % _chunks.Count; Chunk c = _chunks[_look]; float d = c.Run.Down; if (Mathf.Abs(d - c.Built) > (c.Built < 0.9f && d < 0.99f ? 0.05f : 0.004f)) { Make(_look); Rebuilt++; } }
            foreach (Chunk c in _chunks)
            {
                float d = Mathf.Max(0f, Vector3.Distance(c.Center, view.Eye) - c.Radius); if (d > lines || c.Lines == null) continue; bool sees = view.Sees(c.Center, c.Radius);
                if (sees) { Graphics.RenderMesh(new RenderParams(_wire) { worldBounds = new Bounds(c.Center, Vector3.one * (c.Radius * 2f)), shadowCastingMode = ShadowCastingMode.Off }, c.Lines, 0, Matrix4x4.identity); Calls++; Triangles += c.LineTriangles; }
                if (d > solid || c.Solid == null || !sees && d > 20f) continue; for (int s = 0; s < c.Materials.Length; s++) { Graphics.RenderMesh(new RenderParams(c.Materials[s]) { worldBounds = new Bounds(c.Center, Vector3.one * (c.Radius * 2f)), shadowCastingMode = d < 45f ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true }, c.Solid, s, Matrix4x4.identity); Calls++; } Triangles += c.SolidTriangles;
            }
        }
        public void Destroy() { foreach (Chunk c in _chunks) { if (c.Solid != null) Object.Destroy(c.Solid); if (c.Lines != null) Object.Destroy(c.Lines); } _chunks.Clear(); Object.Destroy(_wire); }
    }
}
