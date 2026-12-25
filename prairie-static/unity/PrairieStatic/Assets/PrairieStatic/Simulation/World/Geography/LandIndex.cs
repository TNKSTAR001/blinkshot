using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// Which roads, pads and fields can matter in each 32 m square of the district. Built once; read-only afterwards, so terrain queries
    /// are safe from any thread. Lists are packed back to back: items of cell c are Items[Start[c] .. Start[c + 1]).
    /// </summary>
    public sealed class LandIndex
    {
        public const float Cell = 32f; const float HalfDiagonal = Cell * 0.7072f;
        public sealed class Lists
        {
            public int[] Start, Items; readonly List<int>[] _open;
            public Lists(int cells) { _open = new List<int>[cells]; Start = new int[cells + 1]; Items = Array.Empty<int>(); }
            public void Add(int cell, int item) { var l = _open[cell] ?? (_open[cell] = new List<int>(2)); if (l.Count == 0 || l[l.Count - 1] != item) l.Add(item); }
            public void Pack() { int n = 0; for (int c = 0; c < _open.Length; c++) { Start[c] = n; n += _open[c]?.Count ?? 0; } Start[_open.Length] = n; Items = new int[n]; for (int c = 0; c < _open.Length; c++) _open[c]?.CopyTo(Items, Start[c]); }
        }

        public readonly Rect2 Area; public readonly int Nx, Nz;
        /// <summary>Range of river segments that can be nearest to a point of the cell; first is -1 away from the channel.</summary>
        readonly int[] _riverFirst, _riverLast; readonly RiverChannel _river;
        /// <summary>Road items hold chain index * 65536 + segment, small roads first.</summary>
        public readonly Lists Roads, Pads, Fields;

        public LandIndex(Rect2 area, RiverChannel river)
        {
            Area = area; Nx = Math.Max(1, (int)MathF.Ceiling(area.Width / Cell)); Nz = Math.Max(1, (int)MathF.Ceiling(area.Depth / Cell)); int n = Nx * Nz; _river = river; _riverFirst = new int[n]; _riverLast = new int[n]; Roads = new Lists(n); Pads = new Lists(n); Fields = new Lists(n);
            for (int c = 0; c < n; c++) if (river == null || !river.Line.Candidates(Center(c), HalfDiagonal, RiverChannel.Reach + 2f, out _riverFirst[c], out _riverLast[c])) _riverFirst[c] = -1;
        }

        /// <summary>Position in the river's own frame, or false when the point lies outside the channel's reach.</summary>
        public bool RiverAt(int cell, float x, float z, out Centerline.Projection r)
        {
            int first = _riverFirst[cell]; if (first < 0) { r = default; return false; } return _river.Line.ProjectWithin(x, z, RiverChannel.Reach, first, _riverLast[cell], out r);
        }

        public Vec2 Center(int cell) => new Vec2(Area.MinX + (cell % Nx + 0.5f) * Cell, Area.MinZ + (cell / Nx + 0.5f) * Cell);
        public int At(float x, float z)
        {
            float u = (x - Area.MinX) / Cell, v = (z - Area.MinZ) / Cell; if (!(u >= 0f && v >= 0f && u < Nx && v < Nz)) return -1; return (int)v * Nx + (int)u;
        }
        void Range(float minX, float minZ, float maxX, float maxZ, out int i0, out int j0, out int i1, out int j1)
        {
            i0 = MathX.Clamp((int)MathF.Floor((minX - Area.MinX) / Cell), 0, Nx - 1); i1 = MathX.Clamp((int)MathF.Floor((maxX - Area.MinX) / Cell), 0, Nx - 1);
            j0 = MathX.Clamp((int)MathF.Floor((minZ - Area.MinZ) / Cell), 0, Nz - 1); j1 = MathX.Clamp((int)MathF.Floor((maxZ - Area.MinZ) / Cell), 0, Nz - 1);
        }
        public void AddSegment(Lists into, Vec2 a, Vec2 b, float reach, int item)
        {
            if (MathF.Max(a.X, b.X) + reach < Area.MinX || MathF.Min(a.X, b.X) - reach > Area.MaxX || MathF.Max(a.Y, b.Y) + reach < Area.MinZ || MathF.Min(a.Y, b.Y) - reach > Area.MaxZ) return;
            Range(MathF.Min(a.X, b.X) - reach, MathF.Min(a.Y, b.Y) - reach, MathF.Max(a.X, b.X) + reach, MathF.Max(a.Y, b.Y) + reach, out int i0, out int j0, out int i1, out int j1);
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) { int c = j * Nx + i; if (MathX.DistanceToSegment(Center(c), a, b, out _) <= reach + HalfDiagonal) into.Add(c, item); }
        }
        public void AddRect(Lists into, Rect2 r, int item)
        {
            if (r.MaxX < Area.MinX || r.MinX > Area.MaxX || r.MaxZ < Area.MinZ || r.MinZ > Area.MaxZ) return;
            Range(r.MinX, r.MinZ, r.MaxX, r.MaxZ, out int i0, out int j0, out int i1, out int j1); for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) into.Add(j * Nx + i, item);
        }
    }
}
