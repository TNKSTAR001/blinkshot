using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Structures
{
    /// <summary>The camera of this frame as the instancing code needs it: what it sees and how large a metre is on the screen.</summary>
    internal struct PropView
    {
        public Vector3 Eye, Forward, Right, Up; float _tanX, _tanY, _cosX, _cosY; /** Pixels per metre at one metre. */ public float Scale; public float ShadowReach;
        public static PropView Of(GameContext g)
        {
            Quaternion q = g.View.Rotation; float fov = Mathf.Clamp(g.View.VerticalFovDeg, 2f, 150f); Camera c = g.Camera; float high = c != null ? Mathf.Max(1, c.pixelHeight) : 1080f, aspect = c != null ? Mathf.Max(0.3f, c.aspect) : 2.16f;
            var v = new PropView { Eye = g.View.Position, Forward = q * Vector3.forward, Right = q * Vector3.right, Up = q * Vector3.up, ShadowReach = g.Quality != null ? g.Quality.ShadowDistance : 120f };
            v._tanY = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad); v._tanX = v._tanY * aspect; v._cosX = 1f / Mathf.Sqrt(1f + v._tanX * v._tanX); v._cosY = 1f / Mathf.Sqrt(1f + v._tanY * v._tanY); v.Scale = high * 0.5f / v._tanY; return v;
        }
        /// <summary>Whether a sphere touches the picture.</summary>
        public bool Sees(Vector3 c, float r)
        {
            Vector3 d = c - Eye; float z = Vector3.Dot(d, Forward); if (z < -r) return false; float x = Mathf.Abs(Vector3.Dot(d, Right)), y = Mathf.Abs(Vector3.Dot(d, Up)); return (x - z * _tanX) * _cosX <= r && (y - z * _tanY) * _cosY <= r;
        }
        /// <summary>Seen, or near enough behind the camera that its shadow may be: the evening sun is low and shadows reach far.</summary>
        public bool Wants(Vector3 c, float r) => (c - Eye).sqrMagnitude < Sqr(r + 45f) || Sees(c, r);
        /// <summary>Size on the screen in pixels of a length seen at a distance.</summary>
        public float Pixels(float length, float distance) => length * Scale / Mathf.Max(0.5f, distance);
        static float Sqr(float x) => x * x;
    }

    /// <summary>One mesh drawn in many places this frame. Matrices are collected with Add and go to the graphics card in one call per material.</summary>
    internal sealed class PropBatch
    {
        const int PerCall = 500;   // two matrices each have to fit a 64 KB constant buffer
        public readonly Mesh Mesh; public readonly Material[] Materials; public int Count { get; private set; } public float Radius; public int Triangles;
        public bool Shadows = true; Matrix4x4[] _at; Vector3 _min, _max;
        public MaterialPropertyBlock Block;

        public PropBatch(Mesh mesh, Material[] materials, int room = 16)
        {
            Mesh = mesh; Materials = materials; _at = new Matrix4x4[Mathf.Max(4, room)]; Bounds b = mesh.bounds; Radius = b.center.magnitude + b.extents.magnitude; for (int i = 0; i < mesh.subMeshCount; i++) Triangles += (int)mesh.GetIndexCount(i) / 3; foreach (Material m in materials) if (m != null && !m.enableInstancing) m.enableInstancing = true;
        }
        public void Clear() { Count = 0; _min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); _max = -_min; }
        public void Add(in Matrix4x4 m)
        {
            if (Count == _at.Length) System.Array.Resize(ref _at, _at.Length * 2); _at[Count++] = m; var p = new Vector3(m.m03, m.m13, m.m23); float r = Radius; _min = Vector3.Min(_min, new Vector3(p.x - r, p.y - r, p.z - r)); _max = Vector3.Max(_max, new Vector3(p.x + r, p.y + r, p.z + r));
        }
        public ref Matrix4x4 this[int i] => ref _at[i];
        /// <summary>Returns the number of draw calls made.</summary>
        public int Draw(bool castShadows)
        {
            if (Count == 0) return 0; int calls = 0; var bounds = new Bounds((_min + _max) * 0.5f, _max - _min);
            for (int s = 0; s < Mesh.subMeshCount && s < Materials.Length; s++)
            {
                var p = new RenderParams(Materials[s]) { worldBounds = bounds, shadowCastingMode = castShadows && Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, matProps = Block };
                for (int at = 0; at < Count; at += PerCall) { Graphics.RenderMeshInstanced(p, Mesh, s, _at, Mathf.Min(PerCall, Count - at), at); calls++; }
            }
            return calls;
        }
    }
}
