using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PrairieStatic.Runner;

/// <summary>Contents of PsShadow in PsRunnerCompat.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ShadowBlock { public Matrix4x4 M0, M1, M2, M3, Unused; public Vector4 Sphere0, Sphere1, Sphere2, Sphere3, Radii, Params, Size; }

internal sealed class Cascade
{
    public Vector3 Centre; public float Radius, Texel; public Matrix4x4 View, Projection; public int X, Y, Tile;
    /// <summary>Sides and far end. There is no near plane: anything between the light and the cascade casts into it.</summary>
    public readonly Plane[] Planes = new Plane[5];
}

/// <summary>
/// Places up to four orthographic views along the camera's frustum. Each covers a bounding sphere, whose size does not change when the camera turns, and moves
/// in whole texels, so shadow edges stay still while the camera moves.
/// </summary>
internal sealed class ShadowCascades
{
    /// <summary>Texels kept free around a tile, so that a wide filter does not read the neighbouring cascade.</summary>
    const int Border = 8;

    public int Count, Width, Height; public ShadowBlock Block; public readonly Cascade[] Items = { new Cascade(), new Cascade(), new Cascade(), new Cascade() }; Vector3 right, up, forward; readonly Plane[] six = new Plane[6];

    public void Place(Camera camera, Light light, int size, int cascades, float distance)
    {
        Count = Mathf.Clamp(cascades, 1, 4); int tile = Count == 1 ? size : size / 2; Width = size; Height = Count == 2 ? tile : size; var turn = light.transform.rotation; right = turn * Vector3.right; up = turn * Vector3.up; forward = turn * Vector3.forward;
        Matrix4x4 p = camera.projectionMatrix, toWorld = camera.cameraToWorldMatrix; Vector3 eye = new Vector3(toWorld.m03, toWorld.m13, toWorld.m23), look = -new Vector3(toWorld.m02, toWorld.m12, toWorld.m22); float near = camera.nearClipPlane, far = Mathf.Min(distance, camera.farClipPlane);
        bool ortho = p.m33 == 1f; float tx = (1f + Mathf.Abs(ortho ? p.m03 : p.m02)) / Mathf.Abs(p.m00), ty = (1f + Mathf.Abs(ortho ? p.m13 : p.m12)) / Mathf.Abs(p.m11), k = tx * tx + ty * ty; float start = near;
        for (int i = 0; i < Count; i++)
        {
            float end = i == Count - 1 ? far : near + Split(i) * (far - near), middle, radius;
            if (ortho) { middle = (start + end) * 0.5f; radius = Mathf.Sqrt(k + (end - start) * (end - start) * 0.25f); }
            else if (k * (end + start) >= end - start) { middle = end; radius = end * Mathf.Sqrt(k); }
            else { middle = 0.5f * (end + start) * (1f + k); radius = Mathf.Sqrt((end - middle) * (end - middle) + end * end * k); }
            var c = Items[i]; c.Tile = tile; c.X = (i & 1) * tile; c.Y = (i >> 1) * tile; c.Radius = Mathf.Ceil(radius * 16f) / 16f; float half = c.Radius * tile / (tile - 2f * Border), texel = 2f * half / tile; c.Texel = texel; Vector3 at = eye + look * middle;
            // Whole texels from the world's origin, along the light's own axes.
            float x = Vector3.Dot(at, right), y = Vector3.Dot(at, up); at += right * (Mathf.Round(x / texel) * texel - x) + up * (Mathf.Round(y / texel) * texel - y); c.Centre = at; Look(c, half, c.Radius);
            GeometryUtility.CalculateFrustumPlanes(c.Projection * c.View, six); c.Planes[0] = six[0]; c.Planes[1] = six[1]; c.Planes[2] = six[2]; c.Planes[3] = six[3]; c.Planes[4] = six[5]; start = end;
        }
        float strength = light.shadowStrength, limit = distance * distance, begin = limit * 0.8f * 0.8f; Block = new ShadowBlock { Params = new Vector4(strength, light.shadows == LightShadows.Soft ? 1f : 0f, 1f / (limit - begin), -begin / (limit - begin)), Size = new Vector4(1f / Width, 1f / Height, Width, Height) };
    }
    float Split(int i)
    {
        if (Count == 2) return QualitySettings.shadowCascade2Split; if (Count == 3) return i == 0 ? 0.1f : 0.3f; Vector3 s = QualitySettings.shadowCascade4Split; return i == 0 ? s.x : i == 1 ? s.y : s.z;
    }
    /// <summary>The light's view of a cascade. reach is how far towards the light the near plane lies from the centre.</summary>
    void Look(Cascade c, float half, float reach)
    {
        Vector3 at = c.Centre - forward * reach; var v = Matrix4x4.identity; v.m00 = right.x; v.m01 = right.y; v.m02 = right.z; v.m03 = -Vector3.Dot(right, at); v.m10 = up.x; v.m11 = up.y; v.m12 = up.z; v.m13 = -Vector3.Dot(up, at); v.m20 = -forward.x; v.m21 = -forward.y; v.m22 = -forward.z; v.m23 = Vector3.Dot(forward, at);
        c.View = v; c.Projection = Matrix4x4.Ortho(-half, half, -half, half, 0f, reach + c.Radius);
    }
    /// <summary>How far a caster reaches from the cascade's centre towards the light, in metres. Negative when it lies beyond the cascade.</summary>
    public float Reach(int i, in Bounds b) { Vector3 e = b.extents; float r = Mathf.Abs(forward.x) * e.x + Mathf.Abs(forward.y) * e.y + Mathf.Abs(forward.z) * e.z; return Vector3.Dot(Items[i].Centre - b.center, forward) + r; }

    /// <summary>
    /// Moves the near plane to the casters. Steps of an eighth keep it still from frame to frame; the depth buffer has 65536 steps, a few millimetres each
    /// for the nearest cascade even when a grain elevator 200 m away throws its shadow here.
    /// </summary>
    public void Fit(int i, float reach)
    {
        var c = Items[i]; reach = Mathf.Clamp(reach, c.Radius, 1500f); float step = Mathf.Pow(2f, Mathf.Ceil(Mathf.Log(Mathf.Max(reach, 1f), 2f)) - 3f); reach = Mathf.Ceil(reach / step) * step; float half = c.Radius * c.Tile / (c.Tile - 2f * Border); Look(c, half, reach);
        Matrix4x4 m = GL.GetGPUProjectionMatrix(c.Projection, true) * c.View; float sx = 0.5f * c.Tile / Width, sy = 0.5f * c.Tile / Height, ox = (c.X + 0.5f * c.Tile) / Width, oy = (c.Y + 0.5f * c.Tile) / Height; var t = Matrix4x4.identity; t.m00 = sx; t.m03 = ox; t.m11 = sy; t.m13 = oy; m = t * m;
        var sphere = new Vector4(c.Centre.x, c.Centre.y, c.Centre.z, c.Radius * c.Radius); Block.Radii[i] = sphere.w;
        switch (i) { case 0: Block.M0 = m; Block.Sphere0 = sphere; break; case 1: Block.M1 = m; Block.Sphere1 = sphere; break; case 2: Block.M2 = m; Block.Sphere2 = sphere; break; default: Block.M3 = m; Block.Sphere3 = sphere; break; }
    }
}
