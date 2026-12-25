using System;

namespace PrairieStatic.Sim
{
    /// <summary>How good a data link is, 0..1, and what each obstacle took from it, dB. The largest loss is the reason given when a link drops.</summary>
    public struct LinkBudget
    {
        public float Distance, Spreading, Terrain, Buildings, Rain, Quality;
    }

    /// <summary>
    /// Data radio near 915 MHz with one watt and small antennas close to the ground. Beyond a few hundred metres the wave reflected by the ground cancels most of
    /// the direct one, so loss grows with the fourth power of distance and antenna height matters as much as distance: a pod reaches a truck's roof antenna about
    /// 4 km over open country and a person's hand unit about 2.5 km. Ridges, buildings, wet antennas and static from blowing dust all take their share.
    /// </summary>
    internal static class RadioLink
    {
        /// <summary>Quality below which packets stop, above which a dropped link comes back, and above which there is room for pictures.</summary>
        public const float Dropped = 0.15f, Restored = 0.25f, Picture = 0.35f;
        const float Wavelength = 0.33f, OneMetreLoss = 31.6f;
        /// <summary>Transmit power, antenna gains and receiver sensitivity together, dB, and the margin that counts as a perfect link.</summary>
        const float Reach = 138f, FullMargin = 22f, LeastMargin = -2f;
        const int ProfilePoints = 24;

        public static LinkBudget Between(SimContext ctx, in Vec3 a, in Vec3 b, float extraLoss = 0f)
        {
            var r = new LinkBudget(); if (ctx == null || !a.IsFinite || !b.IsFinite) return r; float d = MathF.Max(1f, (b.XZ - a.XZ).Length); r.Distance = d;
            float ga = Height(ctx, a), gb = Height(ctx, b), ha = MathF.Max(1f, a.Y - ga), hb = MathF.Max(1f, b.Y - gb); float log = 20f * MathF.Log10(d);
            r.Spreading = MathF.Max(OneMetreLoss + log, 2f * log - 20f * MathF.Log10(ha * hb));

            // Ridges: bending over the worst edge between the two antennas, counted only as far as it exceeds what flat ground already takes.
            if (ctx.Terrain != null && d > 60f)
            {
                for (int i = 1; i < ProfilePoints; i++)
                {
                    float t = i / (float)ProfilePoints, flat = MathX.Lerp(ga, gb, t), rise = ctx.Terrain.Height(MathX.Lerp(a.X, b.X, t), MathX.Lerp(a.Z, b.Z, t)) - flat; if (rise <= 0.2f) continue;
                    float scale = MathF.Sqrt(2f / (Wavelength * d * t * (1f - t))), line = MathX.Lerp(ha, hb, t), loss = Edge((rise - line) * scale) - Edge(-line * scale); if (loss > r.Terrain) r.Terrain = loss;
                }
            }
            // The first building or tree in the way. Several in a row are no worse in practice: the wave finds its way round.
            if (ctx.Collision != null && d > 2f)
            {
                Vec3 from = new Vec3(a.X, ga + ha, a.Z), to = new Vec3(b.X, gb + hb, b.Z), way = to - from; float length = way.Length;
                if (ctx.Collision.Raycast(from, way / length, length - 0.5f, ColliderFlags.BlocksSight, out RayHit hit) && !hit.Terrain) r.Buildings = hit.Owner.Kind == EntityKind.Tree ? 5f : hit.Surface == SurfaceType.Concrete || hit.Surface == SurfaceType.Metal ? 15f : 9f;
            }
            // Water on both antennas, a little along the path, and the crackle that dry blowing dust makes on an antenna.
            if (ctx.Weather != null)
            {
                Vec3 mid = Vec3.Lerp(a, b, 0.5f); AtmosphereSample sa = ctx.Weather.SampleAtmosphere(a, ha, ctx.Time), sb = ctx.Weather.SampleAtmosphere(b, hb, ctx.Time); float rain = sa.RainRate + sb.RainRate; if (d > 500f) rain = 0.5f * rain + ctx.Weather.SampleAtmosphere(mid, 10f, ctx.Time).RainRate;
                r.Rain = 3.5f * (MathX.Saturate(sa.RainRate / 60f) + MathX.Saturate(sb.RainRate / 60f)) + 0.006f * rain * d * 0.001f + 5f * MathX.Saturate((sa.Dust + sb.Dust) / 0.4f);
            }
            float margin = Reach - r.Spreading - r.Terrain - r.Buildings - r.Rain - extraLoss; r.Quality = MathX.Saturate((margin - LeastMargin) / (FullMargin - LeastMargin)); return r;
        }

        /// <summary>Knife-edge diffraction loss, dB, from the usual clearance parameter; nothing once the path clears the edge comfortably.</summary>
        static float Edge(float v) => v < -0.78f ? 0f : 6.9f + 20f * MathF.Log10(MathF.Sqrt((v - 0.1f) * (v - 0.1f) + 1f) + v - 0.1f);
        static float Height(SimContext ctx, in Vec3 p) => ctx.Terrain != null ? ctx.Terrain.Height(p.X, p.Z) : 0f;

        /// <summary>Why a link is weak, for a screen that has room for one line.</summary>
        public static string Reason(in LinkBudget r)
        {
            if (r.Terrain > 6f && r.Terrain >= r.Buildings) return "No signal: high ground is in the way."; if (r.Buildings > 6f) return "No signal: a building is in the way."; if (r.Rain > 5f && r.Distance < 3500f) return "No signal: rain and static are drowning it."; return "No signal: too far away.";
        }
    }
}
