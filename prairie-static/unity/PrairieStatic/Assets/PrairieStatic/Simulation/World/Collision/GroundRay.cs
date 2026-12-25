using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// Finds where a straight line first meets the ground. Rays that pass well above a 16 m block skip it whole; near the ground the step
    /// follows the clearance, because prairie does not rise faster than a river bank does.
    /// </summary>
    public sealed class GroundRay
    {
        const float Block = 16f; const int Samples = 4;
        readonly ITerrain _terrain; readonly Rect2 _area; readonly int _nx, _nz;
        /// <summary>Highest ground in each block, worked out the first time a ray crosses it. Every thread would write the same number, so a race does no harm.</summary>
        readonly float[] _high;

        public GroundRay(ITerrain terrain, Rect2 area)
        {
            _terrain = terrain; if (!(area.Width > 0f) || !(area.Depth > 0f) || area.Width * area.Depth > 4e8f) area = new Rect2(0f, 0f, 0f, 0f); _area = area; _nx = (int)MathF.Ceiling(area.Width / Block); _nz = (int)MathF.Ceiling(area.Depth / Block); _high = new float[_nx * _nz]; Array.Fill(_high, float.NaN);
        }

        float High(int block)
        {
            float h = _high[block]; if (!float.IsNaN(h)) return h; float x = _area.MinX + block % _nx * Block, z = _area.MinZ + block / _nx * Block, step = 0f; h = float.MinValue; Span<float> last = stackalloc float[Samples + 1];
            for (int j = 0; j <= Samples; j++) { float left = 0f; for (int i = 0; i <= Samples; i++) { float y = _terrain.Height(x + i * (Block / Samples), z + j * (Block / Samples)); h = MathF.Max(h, y); if (i > 0) step = MathF.Max(step, MathF.Abs(y - left)); if (j > 0) step = MathF.Max(step, MathF.Abs(y - last[i])); last[i] = left = y; } }
            // Between samples the ground can stand a little higher, more so where it is steep.
            h += 0.15f + 0.4f * step; _high[block] = h; return h;
        }

        /// <summary>Distance along a unit direction to the ground, if the ray reaches it within max.</summary>
        public bool Cast(in Vec3 o, in Vec3 d, float max, out float hit)
        {
            hit = 0f; if (o.Y <= _terrain.Height(o.X, o.Z)) return true; float across = MathF.Sqrt(d.X * d.X + d.Z * d.Z), t = 0f, last = 0f;
            if (across < 1e-4f) { hit = d.Y < 0f ? o.Y - _terrain.Height(o.X, o.Z) : float.MaxValue; return hit <= max; }
            // Nothing in the district climbs steeper than about 45 degrees; a downward ray closes in faster.
            float closing = 1.05f * across + MathF.Max(0f, -d.Y);
            for (int guard = 0; t < max && guard < 60000; guard++)
            {
                float x = o.X + d.X * t, y = o.Y + d.Y * t, z = o.Z + d.Z * t, u = (x - _area.MinX) / Block, v = (z - _area.MinZ) / Block; bool inside = u >= 0f && v >= 0f && u < _nx && v < _nz;
                if (inside)
                {
                    int i = (int)u, j = (int)v; float ex = d.X > 0f ? (_area.MinX + (i + 1) * Block - o.X) / d.X : d.X < 0f ? (_area.MinX + i * Block - o.X) / d.X : float.MaxValue, ez = d.Z > 0f ? (_area.MinZ + (j + 1) * Block - o.Z) / d.Z : d.Z < 0f ? (_area.MinZ + j * Block - o.Z) / d.Z : float.MaxValue, leave = MathF.Min(MathF.Min(ex, ez), max);
                    if (MathF.Min(y, o.Y + d.Y * leave) > High(j * _nx + i)) { last = t; t = MathF.Max(leave + 0.002f * Block, t + 0.01f); continue; }
                }
                float clear = y - _terrain.Height(x, z); if (clear <= 0f) { hit = Refine(o, d, last, t); return hit <= max; }
                last = t; t += MathX.Clamp(clear / closing, inside ? 0.3f : 2f, inside ? Block : 60f);
            }
            float end = o.Y + d.Y * max - _terrain.Height(o.X + d.X * max, o.Z + d.Z * max); if (end > 0f) return false; hit = Refine(o, d, last, max); return true;
        }
        float Refine(in Vec3 o, in Vec3 d, float above, float below)
        {
            for (int i = 0; i < 14; i++) { float m = 0.5f * (above + below); if (o.Y + d.Y * m > _terrain.Height(o.X + d.X * m, o.Z + d.Z * m)) above = m; else below = m; } return below;
        }
    }
}
