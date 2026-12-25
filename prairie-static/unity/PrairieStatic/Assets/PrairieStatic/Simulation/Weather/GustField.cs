using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>One of the two overlapping generations of the gust pattern at a given time.</summary>
    internal struct GustPhase
    {
        /// <summary>Blend weight (squares of the two generations add to 1), seconds of drift from this generation's midlife, random placement in texels and orientation of the tile.</summary>
        public float Weight, Drift, BroadX, BroadY, FineX, FineY, Cos, Sin;
    }

    /// <summary>
    /// Resolved gusts: patches of faster air 60 to 300 m long, about three times longer than wide, carried along by the mean wind at the sample point.
    ///
    /// Carrying a pattern by a wind that varies in space shears it without limit, so two generations with finite lives overlap: each is
    /// displaced by wind x time since its midlife, fades in and out, and is re-placed while invisible. Between those moments a patch really travels downwind, which is what
    /// makes the dark strips cross the wheat. Everything is a pure function of position, time and the local mean wind.
    ///
    /// Within a patch the wind jumps up at the front and eases off behind it: each source is smeared upwind only, with falling weight.
    /// </summary>
    internal struct GustField
    {
        /// <summary>Pattern life, s. Inflow is smooth and can carry a pattern for a minute; outflow shears it faster.</summary>
        const double WarmLife = 60.0, ColdLife = 36.0;
        /// <summary>Texels per metre for patches 118 m and 47 m across.</summary>
        const float Broad = GustTile.PerPatch / 118f, Fine = GustTile.PerPatch / 47f;
        /// <summary>Upwind taps, texels, and their weights.</summary>
        const float Step1 = 0.85f * GustTile.PerPatch, Step2 = 1.7f * GustTile.PerPatch, W1 = 0.62f, W2 = 0.36f, FineStep = 0.9f * GustTile.PerPatch, FineW = 0.5f, FineShare = 0.55f;

        public GustTile Tile; public GustPhase Warm0, Warm1, Cold0, Cold1;

        public static GustField At(GustTile tile, double time, uint seed) => new GustField { Tile = tile, Warm0 = Phase(time, WarmLife, 0, seed ^ 0x1u), Warm1 = Phase(time, WarmLife, 1, seed ^ 0x1u), Cold0 = Phase(time, ColdLife, 0, seed ^ 0x2u), Cold1 = Phase(time, ColdLife, 1, seed ^ 0x2u) };
        static GustPhase Phase(double time, double life, int which, uint seed)
        {
            double c = time / life + 0.5 * which, n = Math.Floor(c), age = c - n; uint k = SimRandom.Combine(seed, unchecked((uint)((long)n * 2 + which))); float turn = SimRandom.Value01(k, 5) * MathX.TwoPi;
            return new GustPhase { Weight = (float)Math.Sin(Math.PI * age), Drift = (float)((age - 0.5) * life), BroadX = SimRandom.Value01(k, 1) * GustTile.Size, BroadY = SimRandom.Value01(k, 2) * GustTile.Size, FineX = SimRandom.Value01(k, 3) * GustTile.Size, FineY = SimRandom.Value01(k, 4) * GustTile.Size, Cos = MathF.Cos(turn), Sin = MathF.Sin(turn) };
        }

        /// <summary>Along-wind and cross-wind gust at a point, zero mean and unit variance, for air moving with (vx, vz).</summary>
        public readonly void Warm(float x, float z, float vx, float vz, out float along, out float across) { along = across = 0f; float inv = 1f / (MathF.Sqrt(vx * vx + vz * vz) + 0.5f); Add(Tile, Warm0, x, z, vx, vz, inv, ref along, ref across); Add(Tile, Warm1, x, z, vx, vz, inv, ref along, ref across); }
        public readonly void Cold(float x, float z, float vx, float vz, out float along, out float across) { along = across = 0f; float inv = 1f / (MathF.Sqrt(vx * vx + vz * vz) + 0.5f); Add(Tile, Cold0, x, z, vx, vz, inv, ref along, ref across); Add(Tile, Cold1, x, z, vx, vz, inv, ref along, ref across); }

        static void Add(GustTile tile, in GustPhase p, float x, float z, float vx, float vz, float inv, ref float along, ref float across)
        {
            // Follow the air back to where this parcel was at the generation's midlife, in the tile's own axes.
            float ax = x - vx * p.Drift, az = z - vz * p.Drift, qx = ax * p.Cos - az * p.Sin, qy = ax * p.Sin + az * p.Cos, tx = (vx * p.Cos - vz * p.Sin) * inv, ty = (vx * p.Sin + vz * p.Cos) * inv;
            Sums(tile, qx * Broad + p.BroadX, qy * Broad + p.BroadY, qx * Fine + p.FineX, qy * Fine + p.FineY, tx, ty, out float a, out float c); along += p.Weight * tile.Along * (a - tile.Mean); across += p.Weight * tile.Across * c;
        }
        /// <summary>Raw sums. Sampling the sources downwind of the point puts their trail upwind of them.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Sums(GustTile tile, float bx, float by, float fx, float fy, float tx, float ty, out float along, out float across)
        {
            float s0 = tile.At(bx, by), s1 = tile.At(bx + tx * Step1, by + ty * Step1), s2 = tile.At(bx + tx * Step2, by + ty * Step2), t0 = tile.At(fx, fy), t1 = tile.At(fx + tx * FineStep, fy + ty * FineStep);
            along = s0 + W1 * s1 + W2 * s2 + FineShare * (t0 + FineW * t1); across = s0 - s2 + 0.8f * (t0 - t1);
        }
    }
}
