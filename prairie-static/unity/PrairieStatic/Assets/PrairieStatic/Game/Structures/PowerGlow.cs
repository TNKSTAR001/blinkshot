using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>Lamps, lit air, reflectors and scorches in one instanced draw. What the twelve numbers of each matrix mean is written in Shaders/WireGlow.shader.</summary>
    internal sealed class PowerGlow
    {
        readonly Mesh _quad; readonly Material _material; readonly PropBatch _batch;
        public PowerGlow()
        {
            _quad = new Mesh { name = "glow" }; _quad.SetVertices(new[] { new Vector3(-1f, -1f, 0f), new Vector3(-1f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, -1f, 0f) }); _quad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0); _quad.RecalculateBounds();
            Shader s = Shader.Find("PrairieStatic/WireGlow"); if (s == null) { Debug.LogError("Shader PrairieStatic/WireGlow is missing"); s = Shader.Find("PrairieStatic/Lit"); } _material = new Material(s) { name = "line glow", enableInstancing = true };
            _batch = new PropBatch(_quad, new[] { _material }, 64) { Shadows = false, Radius = 40f }; _batch.Clear();
        }
        public void Clear() => _batch.Clear(); public int Count => _batch.Count;
        void Add(Color light, float size, float second, float kind, Vector3 direction, Vector3 at)
        {
            var m = new Matrix4x4 { m00 = light.r, m10 = light.g, m20 = light.b, m01 = size, m11 = second, m21 = kind, m02 = direction.x, m12 = direction.y, m22 = direction.z, m03 = at.x, m13 = at.y, m23 = at.z, m33 = 1f }; _batch.Add(m);
        }
        /// <summary>luminance of the lens in scene units; bare 0 = shaded from the side and above, 1 = seen alike from everywhere.</summary>
        public void Lamp(Vector3 at, Vector3 direction, Color luminance, float radius, float bare) => Add(luminance, radius, bare, 0f, direction, at);
        /// <summary>intensity: light on a card one metre away.</summary>
        public void Beam(Vector3 at, Vector3 direction, Color intensity, float length, float tangent) => Add(intensity, length, tangent, 1f, direction, at);
        public void Reflector(Vector3 at, Vector3 facing, Color color, float radius) => Add(color, radius, 0f, 2f, facing, at);
        public void Scorch(Vector3 at, Vector3 normal, float radius, float dark) => Add(new Color(dark, 0f, 0f), radius, 0f, 3f, normal, at);
        public int Draw() => _batch.Draw(false);
        public void Destroy() { Object.Destroy(_quad); Object.Destroy(_material); }
    }
}
