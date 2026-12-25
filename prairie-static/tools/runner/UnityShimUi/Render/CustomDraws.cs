using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>
    /// Graphics with a material of their own go through the core's command buffer and the host's backend, like any other mesh. The mesh carries canvas-space positions; the shader
    /// sees the canvas matrix as unity_ObjectToWorld and an identity view with a projection straight to the screen.
    /// </summary>
    internal sealed class CustomDraws
    {
        readonly List<Vector3> points = new List<Vector3>(); readonly List<Vector2> uvs = new List<Vector2>(); readonly List<Color32> colors = new List<Color32>(); readonly List<int> triangles = new List<int>(); readonly List<Mesh> meshes = new List<Mesh>(); int used, frame = -1;
        CommandBuffer commands; static readonly int MainTex = Shader.PropertyToID("_MainTex"); readonly Dictionary<Texture, MaterialPropertyBlock> blocks = new Dictionary<Texture, MaterialPropertyBlock>();

        public bool Draw(CanvasStream s, in CanvasStream.Batch b, in Matrix4x4 clip, Material material, float alpha)
        {
            var backend = GraphicsBackend.Current; if (backend == null) return false; if (frame != Time.frameCount) { frame = Time.frameCount; used = 0; }
            points.Clear(); uvs.Clear(); colors.Clear(); triangles.Clear();
            for (int i = 0; i < b.Count; i++) { ref UiVertex v = ref s.vertices[s.indices[b.First + i]]; points.Add(new Vector3(v.X, v.Y, 0f)); uvs.Add(new Vector2(v.U, v.V)); Color32 c = v.Color; c.a = (byte)(c.a * alpha + 0.5f); colors.Add(c); triangles.Add(i); }
            if (used == meshes.Count) { var fresh = new Mesh { name = "Canvas batch", indexFormat = IndexFormat.UInt32 }; fresh.MarkDynamic(); meshes.Add(fresh); } var m = meshes[used++]; m.Clear(); m.SetVertices(points); m.SetUVs(0, uvs); m.SetColors(colors); m.SetTriangles(triangles, 0);
            commands ??= new CommandBuffer { name = "Canvas" }; commands.Clear(); commands.SetViewProjectionMatrices(Matrix4x4.identity, clip); MaterialPropertyBlock block = null;
            if (b.Texture != null) { if (!blocks.TryGetValue(b.Texture, out block)) { if (blocks.Count > 64) blocks.Clear(); blocks[b.Texture] = block = new MaterialPropertyBlock(); block.SetTexture(MainTex, b.Texture); } }
            commands.DrawMesh(m, Matrix4x4.identity, material, 0, 0, block); backend.Execute(commands); return true;
        }
    }
}
