using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Shade and dirt of an intact building, worked out once and kept in the vertex colours: how much sky each corner can see, where rain splashes and
    /// runs, where water stands. The building is filled into a grid of blocks; summed volumes then give the filled share of any box in eight lookups, so four box sizes per
    /// vertex cost next to nothing.
    /// </summary>
    internal sealed class BuildingOcclusion
    {
        const int MaxCells = 520000; static readonly float[] Reach = { 0.16f, 0.42f, 1.05f, 2.5f }, Weight = { 0.42f, 0.50f, 0.55f, 0.50f };
        float[] _sum; Vector3 _min; float _cell; int _nx, _ny, _nz; StructureArchetype _a;

        /// <summary>bare: leave out everything that closes the building off, so that only frame, floors and partitions shade each other.</summary>
        public void Fill(StructureArchetype a, bool bare)
        {
            _a = a; var lo = new Vector3(float.MaxValue, 0f, float.MaxValue); var hi = new Vector3(float.MinValue, 1f, float.MinValue); foreach (ComponentDef c in a.Components) { Vector3 p = Conv.V(c.Local.Position), e = Extent(c, Conv.V(c.HalfExtents)); lo = Vector3.Min(lo, p - e); hi = Vector3.Max(hi, p + e); }
            lo -= new Vector3(1f, 0.8f, 1f); hi += Vector3.one; Vector3 size = hi - lo; _cell = Mathf.Clamp(Mathf.Pow(size.x * size.y * size.z / MaxCells, 1f / 3f), 0.12f, 1.5f); _min = lo; _nx = Mathf.CeilToInt(size.x / _cell) + 1; _ny = Mathf.CeilToInt(size.y / _cell) + 1; _nz = Mathf.CeilToInt(size.z / _cell) + 1;
            var fill = new float[(_nx + 1) * (_ny + 1) * (_nz + 1)]; _sum = fill;
            for (int y = 0; y < _ny; y++) { float under = Mathf.Clamp01((0f - (lo.y + y * _cell)) / _cell) * 0.35f; if (under <= 0f) break; for (int z = 0; z < _nz; z++) for (int x = 0; x < _nx; x++) fill[At(x + 1, y + 1, z + 1)] = under; }
            foreach (ComponentDef c in a.Components) { if (bare && Closes(c.Kind)) continue; float w = Density(c); if (w > 0f) Stamp(c, bare && c.Kind == ComponentKind.WallFrame ? 0.22f * w : w); }
            for (int y = 1; y <= _ny; y++) for (int z = 1; z <= _nz; z++) { float row = 0f; for (int x = 1; x <= _nx; x++) { row += fill[At(x, y, z)]; fill[At(x, y, z)] = row + fill[At(x, y - 1, z)] + fill[At(x, y, z - 1)] - fill[At(x, y - 1, z - 1)]; } }
        }
        int At(int x, int y, int z) => (y * (_nz + 1) + z) * (_nx + 1) + x;
        static Vector3 Extent(ComponentDef c, Vector3 h) { Quaternion q = Conv.Q(c.Local.Rotation); Vector3 x = q * Vector3.right * h.x, y = q * Vector3.up * h.y, z = q * Vector3.forward * h.z; return new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)); }

        static bool Closes(ComponentKind k)
        {
            switch (k) { case ComponentKind.Siding: case ComponentKind.WallSheathing: case ComponentKind.RoofDeck: case ComponentKind.RoofCover: case ComponentKind.MetalWallPanel: case ComponentKind.MetalRoofPanel: case ComponentKind.Gable: case ComponentKind.Ceiling: case ComponentKind.Window: case ComponentKind.Door: case ComponentKind.GarageDoor: case ComponentKind.SlidingDoor: return true; default: return false; }
        }
        /// <summary>Share of light a piece's box holds back.</summary>
        static float Density(ComponentDef c)
        {
            switch (c.Kind)
            {
                case ComponentKind.Truss: return 0.10f; case ComponentKind.Brace: case ComponentKind.Antenna: case ComponentKind.BridgeRail: case ComponentKind.Catwalk: return 0.15f; case ComponentKind.Mast: return c.Style != null && c.Style.StartsWith("mast-lattice", StringComparison.Ordinal) ? 0.1f : 0.8f;
                case ComponentKind.BridgeTrussMember: return 0.55f; case ComponentKind.Purlin: case ComponentKind.Girt: return 0.5f; case ComponentKind.Window: return 0.7f; case ComponentKind.Furnishing: return 0.6f; case ComponentKind.FloorJoists: return 0.7f; default: return 1f;
            }
        }
        void Stamp(ComponentDef c, float weight)
        {
            Vector3 h = Conv.V(c.HalfExtents), p = Conv.V(c.Local.Position); Quaternion q = Conv.Q(c.Local.Rotation); Vector3 ax = q * Vector3.right, ay = q * Vector3.up, az = q * Vector3.forward; float half = _cell * 0.5f;
            // sheets get the thickness of a block, inward, so that their outer face stays where it is
            if (h.z < half) { p -= az * (half - h.z); h.z = half; } h.x = Mathf.Max(h.x, half); h.y = Mathf.Max(h.y, half);
            Vector3 e = new Vector3(Mathf.Abs(ax.x) * h.x + Mathf.Abs(ay.x) * h.y + Mathf.Abs(az.x) * h.z, Mathf.Abs(ax.y) * h.x + Mathf.Abs(ay.y) * h.y + Mathf.Abs(az.y) * h.z, Mathf.Abs(ax.z) * h.x + Mathf.Abs(ay.z) * h.y + Mathf.Abs(az.z) * h.z) + Vector3.one * half;
            int x0 = Cell(p.x - e.x - _min.x, _nx), x1 = Cell(p.x + e.x - _min.x, _nx), y0 = Cell(p.y - e.y - _min.y, _ny), y1 = Cell(p.y + e.y - _min.y, _ny), z0 = Cell(p.z - e.z - _min.z, _nz), z1 = Cell(p.z + e.z - _min.z, _nz); float inv = 1f / _cell;
            for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
            {
                Vector3 d = _min + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * _cell - p; float u = Mathf.Clamp01((h.x + half - Mathf.Abs(Vector3.Dot(d, ax))) * inv); if (u <= 0f) continue; float v = Mathf.Clamp01((h.y + half - Mathf.Abs(Vector3.Dot(d, ay))) * inv); if (v <= 0f) continue; float w = Mathf.Clamp01((h.z + half - Mathf.Abs(Vector3.Dot(d, az))) * inv);
                float f = u * v * w * weight; ref float s = ref _sum[At(x + 1, y + 1, z + 1)]; if (f > s) s = f;
            }
        }
        int Cell(float v, int n) => Mathf.Clamp(Mathf.FloorToInt(v / _cell), 0, n - 1);

        /// <summary>Filled share of a box around a point.</summary>
        float Filled(Vector3 c, float r)
        {
            float k = 1f / _cell; Vector3 a = (c - Vector3.one * r - _min) * k, b = (c + Vector3.one * r - _min) * k; float v = Sum(b.x, b.y, b.z) - Sum(a.x, b.y, b.z) - Sum(b.x, a.y, b.z) - Sum(b.x, b.y, a.z) + Sum(a.x, a.y, b.z) + Sum(a.x, b.y, a.z) + Sum(b.x, a.y, a.z) - Sum(a.x, a.y, a.z); return v / ((b.x - a.x) * (b.y - a.y) * (b.z - a.z));
        }
        /// <summary>Volume filled below a point, between cells by straight lines.</summary>
        float Sum(float x, float y, float z)
        {
            x = Mathf.Clamp(x, 0f, _nx - 0.001f); y = Mathf.Clamp(y, 0f, _ny - 0.001f); z = Mathf.Clamp(z, 0f, _nz - 0.001f); int ix = (int)x, iy = (int)y, iz = (int)z; float fx = x - ix, fy = y - iy, fz = z - iz; int i = At(ix, iy, iz), dy = (_nz + 1) * (_nx + 1), dz = _nx + 1;
            float a = _sum[i] + (_sum[i + 1] - _sum[i]) * fx, b = _sum[i + dz] + (_sum[i + dz + 1] - _sum[i + dz]) * fx, c = _sum[i + dy] + (_sum[i + dy + 1] - _sum[i + dy]) * fx, d = _sum[i + dy + dz] + (_sum[i + dy + dz + 1] - _sum[i + dy + dz]) * fx; a += (b - a) * fz; c += (d - c) * fz; return a + (c - a) * fy;
        }
        /// <summary>1 under an open sky .. 0 in a crack.</summary>
        public float Sky(Vector3 p, Vector3 n)
        {
            float open = 1f; for (int i = 0; i < Reach.Length; i++) { float r = Mathf.Max(Reach[i], _cell * 0.75f); if (r > Reach[i] * 1.6f) continue; float f = Mathf.Clamp01((Filled(p + n * (r * 1.12f), r) - 0.05f) / 0.80f); open *= 1f - Weight[i] * f; } return open;
        }

        /// <summary>Writes shade and dirt into every vertex from first to last. Pieces are numbered as in the mesher.</summary>
        public void Shade(PieceBuffer b, int first, int last, Func<int, ComponentDef> ownerOf)
        {
            int piece = -1; ComponentDef c = null; Vector3 at = Vector3.zero; Quaternion turn = Quaternion.identity; bool outside = false;
            for (int i = first; i < last; i++)
            {
                ref PieceVertex v = ref b.Vertices[i]; int k = (int)v.Piece.x; if (k != piece) { piece = k; c = ownerOf(k); at = Conv.V(c.Local.Position); turn = Conv.Q(c.Local.Rotation); outside = c.Zone != CpZone.Interior && c.Kind != ComponentKind.Ceiling && c.Kind != ComponentKind.InteriorWall && c.Kind != ComponentKind.Furnishing; }
                Vector3 p = at + turn * v.Position, n = turn * v.Normal; float sky = Sky(p + n * 0.01f, n), own = v.Color.r / 255f; float wear = 0f, water = 0f, streak = 0f;
                if (outside)
                {
                    float noise = Mathf.PerlinNoise(p.x * 0.7f + p.z * 0.9f + 31f, p.y * 0.5f + 7f); wear = 0.10f + 0.30f * noise * noise; if (Mathf.Abs(n.y) < 0.5f) { wear += 0.75f * Mathf.Exp(-Mathf.Max(0f, p.y - 0.12f) / 0.22f); streak = 0.25f + 0.55f * noise; if (c.Kind == ComponentKind.Siding || c.Kind == ComponentKind.MetalWallPanel) { float s = BelowSill(p, n); wear += 0.35f * s; streak = Mathf.Max(streak, s); } }
                    else if (n.y > 0.5f) { wear += 0.15f; water = 0.35f + 0.5f * n.y; } if (n.y < -0.5f) wear += 0.12f; if (p.y < 0.3f) water = Mathf.Max(water, 0.7f);
                }
                v.Color = new Color32((byte)(255f * Mathf.Clamp01(sky * own)), (byte)(255f * Mathf.Clamp01(Mathf.Max(wear, v.Color.g / 255f))), (byte)(255f * Mathf.Clamp01(water)), (byte)(255f * Mathf.Clamp01(streak)));
            }
        }
        float BelowSill(Vector3 p, Vector3 n)
        {
            float most = 0f; foreach (ComponentDef w in _a.Components)
            {
                if (w.Kind != ComponentKind.Window) continue; Vector3 d = p - Conv.V(w.Local.Position), wn = Conv.V(w.Local.Rotation.Forward); if (Vector3.Dot(wn, n) < 0.8f || Mathf.Abs(Vector3.Dot(d, wn)) > 0.4f) continue; float x = Mathf.Abs(Vector3.Dot(d, Conv.V(w.Local.Rotation.Right))) - w.HalfExtents.X, y = -d.y - w.HalfExtents.Y; if (x > 0.12f || y < 0f || y > 1.3f) continue; most = Mathf.Max(most, 1f - y / 1.3f);
            }
            return most;
        }
    }
}
