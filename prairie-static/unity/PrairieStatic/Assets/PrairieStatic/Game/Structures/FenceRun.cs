using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    internal enum FenceKind : byte { Barbed, Pipe, ChainLink }
    internal enum FencePostKind : byte { Steel, Wood, Corner, Pipe }
    /// <summary>One post as it stands or lies now: base on the ground, turned out of the upright.</summary>
    internal struct FencePost { public Vector3 Foot; public Quaternion Turn; public float Height, Radius, Down; public FencePostKind Kind; public uint Seed; public Vector3 At(float y, float x = 0f, float z = 0f) => Foot + Turn * new Vector3(x, y, z); }

    /// <summary>
    /// The piece of a fence between two points of its definition, as the simulation keeps its state. The state is one number for a run that may be half a mile
    /// long, so which posts are really down follows from what the ground beside them shows, and for a truck or a tree from where it went through.
    /// </summary>
    internal sealed class FenceRun
    {
        public int Fence, Index, Posts; public FenceKind Kind; public Vector2 A, B; public float Length, Height, Spacing; readonly SimContext _sim; readonly uint _seed; readonly Vector3 _along, _across; readonly float _side;

        public FenceRun(SimContext sim, FenceDef d, int fence, int index)
        {
            _sim = sim; Fence = fence; Index = index; A = Conv.V(d.Points[index]); B = Conv.V(d.Points[index + 1]); Vector2 v = B - A; Length = v.magnitude; Height = d.Height > 0.3f ? d.Height : 1.22f; Kind = d.BarbedWire ? FenceKind.Barbed : Height > 1.9f ? FenceKind.ChainLink : FenceKind.Pipe;
            Posts = Mathf.Max(1, Mathf.RoundToInt(Length / Mathf.Max(1f, d.PostSpacing))); Spacing = Length / Posts; _seed = (uint)(d.Id * 131 + index * 7 + 5); v /= Mathf.Max(1e-3f, Length); _along = new Vector3(v.x, 0f, v.y); _across = new Vector3(v.y, 0f, -v.x); _side = R(0, 99u) < 0.5f ? -1f : 1f;
        }
        public Vector3 Along => _along; public Vector3 Across => _across;
        float R(int i, uint k) => SimRandom.Value01(_seed + (uint)i * 2654435u, k);
        public float Down { get { var f = _sim.Crops?.Fences; if (f == null || Fence >= f.Count) return 0f; float[] s = f[Fence].SegmentDown; return s != null && Index < s.Length ? s[Index] : 0f; } }
        Vector3 Ground(float u, float across = 0f) { Vector3 p = new Vector3(A.x, 0f, A.y) + _along * u + _across * across; p.y = _sim.Terrain != null ? _sim.Terrain.Height(p.x, p.z) : 0f; return p; }
        /// <summary>Height field under any point near the run.</summary>
        public float Floor(Vector3 p) => _sim.Terrain != null ? _sim.Terrain.Height(p.x, p.z) : 0f;

        /// <summary>0..1 how far over the fence is at a place along the run, and toward which side.</summary>
        float Local(float u, float down, out float toward)
        {
            toward = _side; if (down <= 0.002f) return 0f; Vector3 p = Ground(u); float n = Smooth(u / 11f, 3u) * 0.65f + Smooth(u / 3.7f, 4u) * 0.35f, over = Mathf.SmoothStep(0f, 1f, (down * 1.35f - n) / 0.35f); var map = _sim.Crops?.Map;
            if (map != null && map.ToCell(p.x, p.z, out int cx, out int cz) && cx >= 0 && cz >= 0)
            {
                // Laid-over crop and stripped soil within a few metres tell that the wind which took the fence was here.
                float seen = 0f, ex = 0f, ez = 0f; for (int k = -2; k <= 2; k++) { int x = cx + (int)(_across.x * k * 5f / map.CellSize), z = cz + (int)(_across.z * k * 5f / map.CellSize); if (x < 0 || z < 0 || x >= map.Width || z >= map.Height) continue; int c = (z * map.Width + x) * 4; float s = Mathf.Max(map.Data[c], map.Data[c + 2] * 2f) / 255f; seen = Mathf.Max(seen, s); float a = map.Data[c + 1] / 255f * Mathf.PI * 2f; ex += Mathf.Sin(a) * s; ez += Mathf.Cos(a) * s; }
                float side = ex * _across.x + ez * _across.z; if (Mathf.Abs(side) > 0.02f) toward = Mathf.Sign(side); over = down * Mathf.Clamp01(seen * 1.9f - 0.35f + (n - 0.5f) * 0.5f) + 0.10f * down * n;
            }
            var log = _sim.Events; int e = _sim.Crops.Fences[Fence].LastEvent; if (log != null && e > 0 && log.TryGet(e, out SimEvent ev) && ev.Subject.Sub == Index && ev.Cause != CauseKind.Wind) { float d = new Vector2(p.x - ev.Position.X, p.z - ev.Position.Z).magnitude; over = Mathf.Max(over, down * Mathf.SmoothStep(1f, 0f, (d - 4f) / 12f)); }
            return Mathf.Clamp01(over);
        }
        float Smooth(float x, uint k) { int i = Mathf.FloorToInt(x); float f = x - i; return Mathf.Lerp(R(i, k), R(i + 1, k), f * f * (3f - 2f * f)); }

        /// <summary>Post i of 0..Posts.</summary>
        public FencePost Post(int i, float down)
        {
            bool end = i == 0 || i == Posts; float u = Mathf.Clamp(i * Spacing + (end || Kind != FenceKind.Barbed ? 0f : (R(i, 1u) - 0.5f) * 0.5f), 0f, Length); var p = new FencePost { Seed = _seed + (uint)i * 31u, Foot = Ground(u, end || Kind != FenceKind.Barbed ? 0f : (R(i, 2u) - 0.5f) * 0.10f) };
            float over = Local(u, down, out float toward); p.Down = over; float yaw = Mathf.Atan2(_along.x, _along.z) * Mathf.Rad2Deg; Quaternion stand = Quaternion.Euler(0f, yaw, 0f); float a = 0f, b = 0f;
            switch (Kind)
            {
                case FenceKind.Barbed:
                    // Every fourth or fifth post is wood, mostly crooked hedge; the rest are driven steel.
                    bool wood = end || i % 5 == (int)(R(0, 7u) * 4.99f) || R(i, 8u) < 0.07f; p.Kind = end ? FencePostKind.Corner : wood ? FencePostKind.Wood : FencePostKind.Steel; p.Radius = end ? 0.095f : wood ? 0.050f + 0.028f * R(i, 9u) : 0.019f; p.Height = Height + (end ? 0.22f : wood ? 0.02f + 0.20f * R(i, 10u) : 0.10f + 0.10f * R(i, 10u));
                    a = (R(i, 11u) - 0.5f) * (end ? 2f : wood ? 9f : 6f); b = (R(i, 12u) - 0.5f) * (end ? 2f : 7f); break;
                case FenceKind.Pipe: p.Kind = FencePostKind.Pipe; p.Radius = 0.037f; p.Height = Height; a = (R(i, 11u) - 0.5f) * 1.2f; break;
                default: p.Kind = FencePostKind.Pipe; p.Radius = end ? 0.038f : 0.024f; p.Height = Height; break;
            }
            // Bent over at the ground line, some all the way, some held half up by the wire, a few dragged round.
            float full = Mathf.Lerp(60f, 89f, Mathf.Sqrt(R(i, 13u))), tilt = over * full * toward; p.Turn = Quaternion.AngleAxis(over * (R(i, 14u) - 0.5f) * 50f, Vector3.up) * stand * Quaternion.Euler(b * (1f - over), 0f, a * (1f - over) - tilt); if (over > 0.8f && R(i, 15u) < 0.3f) p.Foot += _across * (toward * 0.4f * R(i, 16u)); return p;
        }
        public uint Seed(int i) => _seed + (uint)i * 977u;
    }
}
