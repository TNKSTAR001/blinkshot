using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Flat layout of one vortex at one instant: a header of scalars followed by nodes of Stride floats. The wind query, the
    /// archive and the published VortexState are all read from this one block, so a past time cannot disagree with what the
    /// same code saw live. Heights are metres above local ground because that is what callers of the wind query supply.
    /// </summary>
    internal static class VortexFrame
    {
        // ---- header
        public const int Vmax = 0, SurfaceVmax = 1, Decay = 2, Outer = 3, Inflow = 4, Updraft = 5, CoreDown = 6, Swirl = 7, MoveX = 8, MoveZ = 9, Contact = 10,
            Load = 11, CloudRadius = 12, CloudHeight = 13, Rubble = 14, Redness = 15, RainWrap = 16, DamageRadius = 17, Path = 18, Stage = 19,
            /// <summary>Terrain elevation under the foot, and height of the top node above it, m.</summary>
            Ground = 20, Top = 21,
            /// <summary>Depth scale of the surface inflow layer, m; hollow factor of the inflow.</summary>
            InflowDepth = 22, Hollow = 23,
            /// <summary>Surface friction around the core: 1 / z0, and 1 / ln(FrictionTop / z0 + 1), for the log-law factor.</summary>
            RoughInverse = 24, FrictionNorm = 25,
            /// <summary>Vtan-relative updraft divided by the peak of its shape function, so the query needs no search.</summary>
            UpdraftScale = 26,
            /// <summary>Horizontal box outside which this vortex contributes exactly nothing, m, and the height range of the same.</summary>
            MinX = 27, MaxX = 28, MinZ = 29, MaxZ = 30, MinH = 31, MaxH = 32,
            Header = 33;

        // ---- node
        public const int X = 0, Y = 1, Z = 2, VX = 3, VY = 4, VZ = 5, Core = 6, Tan = 7, CondRadius = 8, CondOpacity = 9, Twist = 10,
            /// <summary>
            /// Upright vortices: horizontal displacement of the axis per metre of height, with SlopeY unused.
            /// Horizontal tubes: unit tangent of the tube.
            /// </summary>
            SlopeX = 11, SlopeY = 12, SlopeZ = 13,
            /// <summary>Condensed water inside the funnel, g/m3, and node height above local ground, m.</summary>
            Water = 14, Height = 15, Stride = 16;

        public const int MaxNodes = 24;
        public const int MaxSize = Header + MaxNodes * Stride;
        public static int Size(int nodes) => Header + nodes * Stride;

        // ---- node spacing of upright vortices
        /// <summary>
        /// Node i sits at Top * (A t + (1 - A) t^2) with t = i / (n - 1). With 24 nodes under a 950 m base the lowest spacings are
        /// about 7, 10 and 13 m and the highest about 78 m: fine where friction and debris act, coarse where only the
        /// silhouette matters. The quadratic can be inverted with one square root, so the query finds its segment without a search.
        /// </summary>
        public const float SpacingA = 0.12f;
        public static float HeightFraction(int i, int n) { float t = i / (float)(n - 1); return t * (SpacingA + (1f - SpacingA) * t); }
        /// <summary>Inverse of HeightFraction: fractional node index at a height given as a fraction of the top.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float NodeAt(float s, int n) { const float a = SpacingA, b = 1f - a; return (MathF.Sqrt(a * a + 4f * b * MathX.Saturate(s)) - a) * (0.5f / b) * (n - 1); }

        /// <summary>
        /// Fills in the direction of the axis at each node by central differences: horizontal metres per metre of height for upright
        /// vortices, a unit tangent for tubes. Live and archived frames both come through here.
        /// </summary>
        public static void Slopes(Span<float> f, int nodes, bool tube)
        {
            for (int i = 0; i < nodes; i++)
            {
                int o = Header + i * Stride, lo = i > 0 ? o - Stride : o, hi = i < nodes - 1 ? o + Stride : o; float dx = f[hi + X] - f[lo + X], dz = f[hi + Z] - f[lo + Z], dy = tube ? f[hi + Y] - f[lo + Y] : f[hi + Height] - f[lo + Height];
                float l = tube ? MathF.Sqrt(dx * dx + dy * dy + dz * dz) : dy, inv = l > 1e-3f ? 1f / l : 0f; f[o + SlopeX] = dx * inv; f[o + SlopeY] = tube ? dy * inv : 0f; f[o + SlopeZ] = dz * inv;
            }
        }

        /// <summary>Segment of an upright vortex that holds a height above ground, and the fraction g along it.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Segment(float h, float top, int n, out float g)
        {
            g = NodeAt(h < top ? h / top : 1f, n); int i = (int)g; if (i > n - 2) i = n - 2; if (i < 0) i = 0; g -= i; return i;
        }

        /// <summary>
        /// Interpolates two instants of the same vortex. Positions use the stored velocities (cubic Hermite), which keeps
        /// half-second archive frames within centimetres of the true path even for subvortices on tight circles; everything else
        /// varies slowly and is linear.
        /// </summary>
        public static void Blend(ReadOnlySpan<float> a, ReadOnlySpan<float> b, float w, float interval, int nodes, Span<float> to)
        {
            BlendHeader(a, b, w, to); BlendNodes(a, b, w, interval, 0, nodes, to);
        }
        public static void BlendHeader(ReadOnlySpan<float> a, ReadOnlySpan<float> b, float w, Span<float> to)
        {
            for (int i = 0; i < Header; i++) to[i] = a[i] + (b[i] - a[i]) * w;
            to[Stage] = w < 0.5f ? a[Stage] : b[Stage];
            to[MinX] = MathF.Min(a[MinX], b[MinX]); to[MaxX] = MathF.Max(a[MaxX], b[MaxX]); to[MinZ] = MathF.Min(a[MinZ], b[MinZ]); to[MaxZ] = MathF.Max(a[MaxZ], b[MaxZ]);
            to[MinH] = MathF.Min(a[MinH], b[MinH]); to[MaxH] = MathF.Max(a[MaxH], b[MaxH]);
        }
        /// <summary>Nodes from first up to but not including end. A wind query needs only the two around its height.</summary>
        public static void BlendNodes(ReadOnlySpan<float> a, ReadOnlySpan<float> b, float w, float interval, int first, int end, Span<float> to)
        {
            float w2 = w * w, w3 = w2 * w, h01 = 3f * w2 - 2f * w3, h10 = (w3 - 2f * w2 + w) * interval, h11 = (w3 - w2) * interval;
            for (int n = first, o = Header + first * Stride; n < end; n++, o += Stride)
            {
                for (int i = o; i < o + Stride; i++) to[i] = a[i] + (b[i] - a[i]) * w;
                // relative to the first instant, so nothing is lost to cancellation far from the origin
                to[o + X] = a[o + X] + h01 * (b[o + X] - a[o + X]) + h10 * a[o + VX] + h11 * b[o + VX];
                to[o + Y] = a[o + Y] + h01 * (b[o + Y] - a[o + Y]) + h10 * a[o + VY] + h11 * b[o + VY];
                to[o + Z] = a[o + Z] + h01 * (b[o + Z] - a[o + Z]) + h10 * a[o + VZ] + h11 * b[o + VZ];
            }
        }
    }

    /// <summary>One place being asked about. Terrain exposure is looked up at most once, however many vortices reach it.</summary>
    internal struct VortexProbe
    {
        public readonly float X, Z, H; readonly ITerrain _terrain; float _exposure;
        public VortexProbe(float x, float z, float h, ITerrain terrain) { X = x; Z = z; H = h; _terrain = terrain; _exposure = -1f; }
        /// <summary>1 on open ground and ridges, less in hollows.</summary>
        public float Exposure()
        {
            if (_exposure >= 0f) return _exposure; float e = _terrain != null ? _terrain.Exposure(X, Z) : 1f; return _exposure = e >= 0f ? MathF.Min(1f, e) : 0f;
        }
        /// <summary>Outside the box around everything this vortex touches.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Misses(ReadOnlySpan<float> f) => X < f[VortexFrame.MinX] || X > f[VortexFrame.MaxX] || Z < f[VortexFrame.MinZ] || Z > f[VortexFrame.MaxZ] || H < f[VortexFrame.MinH] || H > f[VortexFrame.MaxH];
    }
}
