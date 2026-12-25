using System;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.World
{
    /// <summary>The pyramid the camera sees this frame, for boxes full of plants.</summary>
    struct PlantView
    {
        public Vector3 Eye, Forward; public float Pixel; Vector3 _a, _b, _c, _d;

        /// <summary>pixel: metres a pixel covers one metre away.</summary>
        public static PlantView From(ViewState view, float aspect, int pixelsHigh)
        {
            Vector3 f = view.Rotation * Vector3.forward, r = view.Rotation * Vector3.right, u = view.Rotation * Vector3.up; float ty = Mathf.Tan(view.VerticalFovDeg * 0.5f * Mathf.Deg2Rad), tx = ty * aspect;
            return new PlantView { Eye = view.Position, Forward = f, Pixel = 2f * ty / Mathf.Max(1, pixelsHigh), _a = f * tx - r, _b = f * tx + r, _c = f * ty - u, _d = f * ty + u };
        }
        /// <summary>False when the box is certainly out of the picture.</summary>
        public bool Sees(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            float cx = (x0 + x1) * 0.5f - Eye.x, cy = (y0 + y1) * 0.5f - Eye.y, cz = (z0 + z1) * 0.5f - Eye.z, ex = (x1 - x0) * 0.5f, ey = (y1 - y0) * 0.5f, ez = (z1 - z0) * 0.5f;
            return In(_a, cx, cy, cz, ex, ey, ez) && In(_b, cx, cy, cz, ex, ey, ez) && In(_c, cx, cy, cz, ex, ey, ez) && In(_d, cx, cy, cz, ex, ey, ez);
        }
        static bool In(in Vector3 n, float cx, float cy, float cz, float ex, float ey, float ez) => n.x * cx + n.y * cy + n.z * cz + Math.Abs(n.x) * ex + Math.Abs(n.y) * ey + Math.Abs(n.z) * ez >= 0f;
    }

    /// <summary>What a square of land carries, for deciding what to draw there.</summary>
    sealed class PlantLand
    {
        public struct Square { public int Kinds; public bool RowsEast; public float Low, High; }
        readonly ITerrain _terrain; readonly FieldDef[] _fields; readonly Rect2 _bounds;

        public PlantLand(DistrictDef district, ITerrain terrain) { _terrain = terrain; _fields = district.Fields; _bounds = district.Bounds; }

        /// <summary>Kinds has one bit per CropType that may grow in the square; pasture stands for everything outside the fields too.</summary>
        public Square Look(float x, float z, float size)
        {
            Square s = default; float x1 = x + size, z1 = z + size, covered = 0f, best = 0f; if (x1 < _bounds.MinX - 200f || z1 < _bounds.MinZ - 200f || x > _bounds.MaxX + 200f || z > _bounds.MaxZ + 200f) return s;
            for (int i = 0; i < _fields.Length; i++)
            {
                Rect2 a = _fields[i].Area; float w = Mathf.Min(x1, a.MaxX) - Mathf.Max(x, a.MinX), d = Mathf.Min(z1, a.MaxZ) - Mathf.Max(z, a.MinZ); if (w <= 0f || d <= 0f) continue;
                float share = w * d; covered += share; s.Kinds |= 1 << (int)_fields[i].Crop; if (share > best) { best = share; s.RowsEast = Mathf.Abs(Mathf.Sin(_fields[i].RowHeading)) > 0.7071f; }
            }
            if (covered < size * size * 0.999f) s.Kinds |= 1 << (int)CropType.Pasture;
            float a0 = _terrain.Height(x, z), a1 = _terrain.Height(x1, z), a2 = _terrain.Height(x, z1), a3 = _terrain.Height(x1, z1), a4 = _terrain.Height(x + size * 0.5f, z + size * 0.5f), slack = size > 4f ? Mathf.Min(2.5f, size * 0.09f) : 0.15f;
            s.Low = Mathf.Min(a4, Mathf.Min(Mathf.Min(a0, a1), Mathf.Min(a2, a3))) - slack; s.High = Mathf.Max(a4, Mathf.Max(Mathf.Max(a0, a1), Mathf.Max(a2, a3))) + slack; return s;
        }
    }

    /// <summary>One level of a plant: a mesh repeated on a grid of squares that is fixed to the world, drawn where the squares reach into a ring round the eye.</summary>
    sealed class PlantRing
    {
        /// <summary>Instances per call. Both hosts split longer lists; shorter ones keep the uniform buffers of phones happy.</summary>
        public const int PerDraw = 250;
        public readonly string Name; public readonly Mesh Mesh; public readonly Material Material; public readonly float Size; public readonly int Mask; public float Near, Far, Tall;
        public int Count { get; private set; } public int Triangles => Count * _triangles;

        struct Kept { public int X, Z; public PlantLand.Square Land; }
        readonly int _triangles; int _reach, _span; Kept[] _kept; short[] _order; float[] _from; Matrix4x4[] _items;

        /// <summary>mask: CropType bits the mesh serves. tall: metres the plants reach above the ground.</summary>
        public PlantRing(string name, Mesh mesh, Material material, float size, float near, float far, int mask, float tall)
        {
            Name = name; Mesh = mesh; Material = material; Size = size; Mask = mask; Tall = tall; _triangles = (int)(mesh.GetIndexCount(0) / 3); SetRange(near, far);
        }

        public void SetRange(float near, float far)
        {
            if (near == Near && far == Far && _items != null) return; Near = near; Far = far; _reach = Mathf.CeilToInt(far * 1.08f / Size) + 1; _span = 2 * _reach + 1; int n = _span * _span;
            _kept = new Kept[n]; for (int i = 0; i < n; i++) _kept[i].X = int.MinValue; _items = new Matrix4x4[n]; _order = new short[n * 2]; _from = new float[n]; var keys = new float[n]; var ids = new int[n];
            for (int i = 0; i < n; i++) { int dx = i % _span - _reach, dz = i / _span - _reach; keys[i] = dx * dx + dz * dz; ids[i] = i; } Array.Sort(keys, ids);
            // Nearest first, so that what is in front hides what is behind before it is shaded.
            for (int i = 0; i < n; i++) { int dx = ids[i] % _span - _reach, dz = ids[i] / _span - _reach; _order[i * 2] = (short)dx; _order[i * 2 + 1] = (short)dz; _from[i] = Mathf.Max(0f, Mathf.Sqrt(keys[i]) - 1.42f) * Size; }
        }

        /// <summary>Picks the squares to draw. pad: metres a plant may lean out of its square.</summary>
        public void Gather(in PlantView view, PlantLand land, float pad)
        {
            Count = 0; int cx = Mathf.FloorToInt(view.Eye.x / Size), cz = Mathf.FloorToInt(view.Eye.z / Size); float ex = view.Eye.x, ez = view.Eye.z, far = Far / 0.93f, near = Near / 1.07f;
            for (int i = 0; i < _from.Length && _from[i] < far; i++)
            {
                int ix = cx + _order[i * 2], iz = cz + _order[i * 2 + 1]; float x = ix * Size, z = iz * Size, x1 = x + Size, z1 = z + Size;
                float nx = Math.Max(0f, Math.Max(x - ex, ex - x1)), nz = Math.Max(0f, Math.Max(z - ez, ez - z1)); if (nx * nx + nz * nz >= far * far) continue;
                float fx = Math.Max(Math.Abs(x - ex), Math.Abs(x1 - ex)), fz = Math.Max(Math.Abs(z - ez), Math.Abs(z1 - ez)); if (fx * fx + fz * fz < near * near) continue;
                ref Kept k = ref _kept[Mod(iz) * _span + Mod(ix)]; if (k.X != ix || k.Z != iz) { k.X = ix; k.Z = iz; k.Land = land.Look(x, z, Size); }
                if ((k.Land.Kinds & Mask) == 0 || !view.Sees(x - pad, k.Land.Low - 0.1f, z - pad, x1 + pad, k.Land.High + Tall, z1 + pad)) continue;
                ref Matrix4x4 m = ref _items[Count++]; m.m00 = k.Land.RowsEast ? 0f : 1f; m.m11 = Near; m.m22 = Far; m.m33 = 1f; m.m03 = x; m.m23 = z;
            }
        }
        int Mod(int v) { v %= _span; return v < 0 ? v + _span : v; }

        public void Draw(in Bounds everywhere)
        {
            if (Count == 0) return; var rp = new RenderParams(Material) { worldBounds = everywhere, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
            for (int i = 0; i < Count; i += PerDraw) Graphics.RenderMeshInstanced(rp, Mesh, 0, _items, Math.Min(PerDraw, Count - i), i);
        }
        public int Draws => (Count + PerDraw - 1) / PerDraw;
        public void Release() { if (Mesh != null) UnityEngine.Object.Destroy(Mesh); if (Material != null) UnityEngine.Object.Destroy(Material); }
    }
}
