using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Air motion, pressure and suspended matter of one vortex at one point, read from a VortexFrame. This is the hot path of the
    /// whole simulation: every wheel, wall panel, crop tile, debris body and radar gate comes through here.
    ///
    /// The flow is an axisymmetric vortex relative to its own moving centre plus that centre's motion. Inflow and updraft come
    /// from one stream function, so the air that converges near the ground is exactly the air that rises around the core.
    /// </summary>
    internal static class VortexField
    {
        /// <summary>Below this height the log law takes over. The boundary layer under a vortex is thinned by its own inflow, so it is shallower than in ordinary wind.</summary>
        public const float FrictionTop = 20f;
        /// <summary>Queries closer to the ground than this read the wind at this height; the log law has no meaning among the stalks.</summary>
        public const float LowestHeight = 0.25f;
        /// <summary>Above the top node the vortex blends into the mesocyclone over this depth, m.</summary>
        public const float CloudFade = 450f;
        /// <summary>Terrain shelter and exposure matter below this height, m.</summary>
        const float ShelterTop = 40f;
        /// <summary>Background is replaced by the vortex's own motion inside about this many core radii squared (u at which half remains).</summary>
        const float EntrainedU = 6f;

        /// <summary>Upright vortex: tornado, satellite, subvortex, elevated funnel or gustnado.</summary>
        /// <param name="embedded">A subvortex already rides on its parent's flow: it adds circulation only, never translation, and leaves the background to the parent.</param>
        /// <param name="own">Accumulates the wind of the parent vortex and its subvortices, for deciding which circulation dominates here.</param>
        public static void Upright(ReadOnlySpan<float> f, int nodes, int spin, bool embedded, ref VortexProbe at, ref VortexInfluence inf, ref Vec3 own)
        {
            float px = at.X, pz = at.Z, h = at.H, top = f[VortexFrame.Top], fade = 1f;
            if (h > top) { fade = 1f - MathX.SmoothStep(top, top + CloudFade, h); if (fade <= 0f) return; }

            int i = VortexFrame.Segment(h, top, nodes, out float g); ReadOnlySpan<float> n = f.Slice(VortexFrame.Header + i * VortexFrame.Stride, 2 * VortexFrame.Stride);
            const int N = VortexFrame.Stride;

            float dx = px - Mix(n[VortexFrame.X], n[N + VortexFrame.X], g), dz = pz - Mix(n[VortexFrame.Z], n[N + VortexFrame.Z], g), d2 = dx * dx + dz * dz;
            float outer = f[VortexFrame.Outer]; if (d2 >= 4f * outer * outer) return;
            float core = Mix(n[VortexFrame.Core], n[N + VortexFrame.Core], g), inv = 1f / core;

            // Distance to a leaning axis. Close in, the flow circles the local axis; far out it only knows the vortex as a whole, and
            // at the ground the footprint is centred on the foot because air cannot cross the surface. Letting the local lean fade
            // with distance and toward the ground gives one smooth field, where a hard nearest-point search would tear along the
            // inside of every bend.
            float reach = 2.5f * core + 80f, lean = reach * reach / (reach * reach + d2); if (h < 60f) lean *= MathX.SmoothStep(0f, 60f, h);
            float mx = Mix(n[VortexFrame.SlopeX], n[N + VortexFrame.SlopeX], g) * lean, mz = Mix(n[VortexFrame.SlopeZ], n[N + VortexFrame.SlopeZ], g) * lean;
            float len2 = 1f + mx * mx + mz * mz, up = (dx * mx + dz * mz) / len2;
            float ex = dx - up * mx, ey = -up, ez = dz - up * mz, r2 = ex * ex + ey * ey + ez * ez;
            if (r2 >= outer * outer) return;

            float u = r2 * inv * inv, decay = f[VortexFrame.Decay], q = VortexProfile.PowerTerm(u, decay), shape = VortexProfile.ShapeOverX(q, decay);
            float taper = fade; float inner = 0.4f * outer; if (r2 > inner * inner) taper *= 1f - MathX.SmoothStep(inner, outer, MathF.Sqrt(r2));
            float vt = Mix(n[VortexFrame.Tan], n[N + VortexFrame.Tan], g) * taper;

            if (vt > 0.01f)
            {
                float low = 1f;
                if (h < ShelterTop)
                {
                    if (h < FrictionTop) low = MathF.Log(MathF.Max(h, LowestHeight) * f[VortexFrame.RoughInverse] + 1f) * f[VortexFrame.FrictionNorm];
                    // Ridges get the full wind; a draw at exposure 0.6 loses a sixth of it at the surface.
                    low *= 1f - 0.4f * (1f - at.Exposure()) * (1f - h / ShelterTop);
                }
                float axis = 1f / MathF.Sqrt(len2), ax = mx * axis, ay = axis, az = mz * axis;

                // Swirl around the axis: e x a turns counter-clockwise seen from above for spin +1.
                float swirl = vt * shape * inv, swirlLow = swirl * low * spin;
                float wx = (ey * az - ez * ay) * swirlLow, wy = (ez * ax - ex * az) * swirlLow, wz = (ex * ay - ey * ax) * swirlLow;

                // Inflow sheet and the updraft it feeds. The sheet's depth profile is sech^2, whose integral is tanh, so the mass
                // drawn in below any height is known exactly and rises where the inflow stops.
                float inflow = f[VortexFrame.Inflow], scale = f[VortexFrame.UpdraftScale];
                if (scale > 0f || inflow > 0f)
                {
                    float hollow = f[VortexFrame.Hollow], e = MathF.Exp(-2f * h / f[VortexFrame.InflowDepth]), k = 1f / (1f + e), lifted = (1f - e) * k;
                    float radial = swirl * inflow * low * 4f * e * k * k * VortexProfile.InflowReach(u, hollow);
                    float rise = vt * scale * lifted * VortexProfile.UpdraftShape(u, q, decay, hollow, shape), down = f[VortexFrame.CoreDown];
                    if (down > 0.01f && u < 2f) rise -= vt * 0.45f * down * lifted * MathF.Exp(-5f * u);
                    wx += ax * rise - ex * radial; wy += ay * rise; wz += az * rise - ez * radial;
                }
                if (!embedded)
                {
                    // The core carries its own air along: inside it the environment is replaced by the motion of the centre, once.
                    float carry = taper * MathX.SmoothStep(4f, 18f, vt) * (EntrainedU * EntrainedU) / (EntrainedU * EntrainedU + u * u), move = carry * low;
                    wx += Mix(n[VortexFrame.VX], n[N + VortexFrame.VX], g) * move; wz += Mix(n[VortexFrame.VZ], n[N + VortexFrame.VZ], g) * move;
                    inf.BackgroundWeight *= 1f - carry;
                }
                inf.Wind.X += wx; inf.Wind.Y += wy; inf.Wind.Z += wz; own.X += wx; own.Y += wy; own.Z += wz;
                inf.PressureDeficit += SimConstants.RhoSurface * vt * vt * VortexProfile.Deficit(u, q, decay);
                // Unresolved gusts: a tenth of the local swirl, more in the shear just inside the core wall near the ground.
                inf.Turbulence += vt * shape * MathF.Sqrt(u) * (h < 80f ? 0.17f - 0.07f * h / 80f : 0.10f);
            }

            float load = f[VortexFrame.Load];
            if (load > 1e-4f)
            {
                float ra = r2 / (1.6f * f[VortexFrame.CloudRadius] * f[VortexFrame.CloudRadius] + 1f), ha = h / (1.4f * f[VortexFrame.CloudHeight] + 1f);
                if (ra < 1f && ha < 1f)
                {
                    float c = load * MathX.Sq(1f - ra) * MathX.Sq(1f - ha), rubble = f[VortexFrame.Rubble];
                    inf.Dust += c * (1f - rubble); inf.DebrisLoad += c * rubble;
                }
            }
            float cond = Mix(n[VortexFrame.CondRadius], n[N + VortexFrame.CondRadius], g);
            if (cond > 0.5f && r2 < 1.44f * cond * cond && h <= top)
                inf.CloudWater += Mix(n[VortexFrame.Water], n[N + VortexFrame.Water], g) * (1f - MathX.SmoothStep(0.7f, 1.2f, MathF.Sqrt(r2) / cond));
        }

        /// <summary>
        /// Horizontal tube: air circles the nearest point of a polyline and nothing else is touched. Its influence ends a few core
        /// radii out, well short of the ground, so a tube overhead can shake a tall mast but cannot carve a track in the field below.
        /// </summary>
        public static void Tube(ReadOnlySpan<float> f, int nodes, int spin, ref VortexProbe place, ref VortexInfluence inf, ref Vec3 own)
        {
            float px = place.X, pz = place.Z, h = place.H, outer = f[VortexFrame.Outer], best = outer * outer, bestT = 0f; int at = -1; const int N = VortexFrame.Stride;
            for (int i = 0, o = VortexFrame.Header; i < nodes - 1; i++, o += N)
            {
                float ax = f[o + VortexFrame.X], ay = f[o + VortexFrame.Height], az = f[o + VortexFrame.Z];
                float bx = f[o + N + VortexFrame.X] - ax, by = f[o + N + VortexFrame.Height] - ay, bz = f[o + N + VortexFrame.Z] - az, qx = px - ax, qy = h - ay, qz = pz - az;
                float l2 = bx * bx + by * by + bz * bz, t = l2 > 1e-6f ? MathX.Saturate((qx * bx + qy * by + qz * bz) / l2) : 0f;
                qx -= bx * t; qy -= by * t; qz -= bz * t; float d = qx * qx + qy * qy + qz * qz; if (d < best) { best = d; bestT = t; at = o; }
            }
            if (at < 0) return;
            ReadOnlySpan<float> n = f.Slice(at, 2 * N); float g = bestT;
            float core = MathF.Max(0.5f, Mix(n[VortexFrame.Core], n[N + VortexFrame.Core], g)), inv = 1f / core, u = best * inv * inv, decay = f[VortexFrame.Decay];
            float q = VortexProfile.PowerTerm(u, decay), shape = VortexProfile.ShapeOverX(q, decay), r = MathF.Sqrt(best);
            float vt = Mix(n[VortexFrame.Tan], n[N + VortexFrame.Tan], g) * (1f - MathX.SmoothStep(0.45f * outer, outer, r)) * MathX.SmoothStep(3f, 18f, h);
            float cond = Mix(n[VortexFrame.CondRadius], n[N + VortexFrame.CondRadius], g);
            if (cond > 0.3f && r < 1.2f * cond) inf.CloudWater += Mix(n[VortexFrame.Water], n[N + VortexFrame.Water], g) * (1f - MathX.SmoothStep(0.7f, 1.2f, r / cond));
            if (vt <= 0.01f) return;
            float ex = px - Mix(n[VortexFrame.X], n[N + VortexFrame.X], g), ey = h - Mix(n[VortexFrame.Height], n[N + VortexFrame.Height], g), ez = pz - Mix(n[VortexFrame.Z], n[N + VortexFrame.Z], g);
            // tangents are blended between nodes so the swirl plane turns smoothly round a bend
            float tx = Mix(n[VortexFrame.SlopeX], n[N + VortexFrame.SlopeX], g), ty = Mix(n[VortexFrame.SlopeY], n[N + VortexFrame.SlopeY], g), tz = Mix(n[VortexFrame.SlopeZ], n[N + VortexFrame.SlopeZ], g);
            float tl = tx * tx + ty * ty + tz * tz; if (tl < 1e-6f) return; float w = vt * shape * inv * spin / MathF.Sqrt(tl);
            float wx = (ey * tz - ez * ty) * w, wy = (ez * tx - ex * tz) * w, wz = (ex * ty - ey * tx) * w;
            inf.Wind.X += wx; inf.Wind.Y += wy; inf.Wind.Z += wz; own.X += wx; own.Y += wy; own.Z += wz;
            inf.PressureDeficit += SimConstants.RhoSurface * vt * vt * VortexProfile.Deficit(u, q, decay); inf.Turbulence += 0.1f * vt * shape * r * inv;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Mix(float a, float b, float t) => a + (b - a) * t;
    }
}
