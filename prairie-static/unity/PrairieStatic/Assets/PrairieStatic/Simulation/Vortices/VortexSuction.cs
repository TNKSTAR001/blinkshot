using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Suction vortices: short-lived whirls inside a tornado whose core has turned into a ring. Each circles the parent at its own
    /// fraction of the local flow, is pushed about by its neighbours' circulation, and so bunches, pairs up, merges or dies on its
    /// own. Nothing holds them at equal spacing.
    ///
    /// Position is parent axis plus an offset; velocity is the exact per-tick difference of that, so the two always agree and the
    /// archive can rebuild the circles from half-second frames.
    /// </summary>
    internal static class VortexSuction
    {
        public const int Nodes = 12, MaxPerParent = 5;
        /// <summary>Strongest combined swirl allowed where a subvortex rides on its parent, m/s.</summary>
        public const float SpeedCap = 132f;
        /// <summary>
        /// Two whirls turning the same way wind round each other for good once their centres are within about 3.2 core radii
        /// (experiments put the limit between 3.3 and 4.5 times the core size of a Gaussian vortex, 1.12 of which is its core radius).
        /// </summary>
        const float MergeReach = 1.6f;
        const float WaverTime = 2.6f, PaceTime = 4.5f, ReachTime = 6f, BreadthTime = 5f;

        /// <summary>Draws the traits. Returns false when no free spot is found round the ring.</summary>
        public static bool Begin(VortexBody b, VortexBody p, List<VortexBody> all, double time)
        {
            SimRandom r = b.Rng; b.Spin = p.Spin; b.Natural = true; b.Lifetime = MathX.Clamp(r.LogNormal(11f, 0.5f), 5f, 30f); float u = r.Next01(); b.CoreTrait = MathX.Lerp(0.10f, 0.28f, u * u); b.StrengthTrait = r.Range(0.25f, 0.60f);
            b.DriftTrait = r.Range(0.60f, 1f); b.Distance = b.DriftTrait * r.Range(0.85f, 1.1f); b.PaceTrait = r.Range(0.40f, 0.80f); b.TwistTrait = r.Range(0.15f, 1.1f); b.Core = MathF.Max(3f, b.CoreTrait * p.Core); b.PeakCore = b.Core;
            b.Reach = MathF.Min(0.45f * p.TopHeight, 4f * p.Core + 100f) * r.Range(0.65f, 1.05f); b.Decay = b.DecayTrait = 0.92f; b.DrynessTrait = 1f; b.Speed = 0.5f; b.Coupling = b.CouplingHigh = 1f; bool clear = false;
            for (int k = 0; k < 8 && !clear; k++)
            {
                b.Bearing = r.Range(0f, MathX.TwoPi); clear = true;
                for (int i = 0; i < all.Count; i++) if (IsSibling(all[i], b, p)) { Gap(b, all[i], p, out float dx, out float dz); if (dx * dx + dz * dz < MathX.Sq(1.9f * (b.Core + all[i].Core))) clear = false; }
            }
            if (!clear) return false; b.BearingRate = p.Spin * b.PaceTrait * LocalRate(b.Distance, p); b.TopHeight = 0.35f * b.Reach; Place(b, p, SimConstants.TickDt, true); return true;
        }

        static bool IsSibling(VortexBody o, VortexBody b, VortexBody p) => !ReferenceEquals(o, b) && o.Kind == VortexKind.Subvortex && o.ParentId == p.Id && !o.Absorbed;
        /// <summary>Angular speed of the parent's flow at a distance given in its core radii, rad/s.</summary>
        static float LocalRate(float x, VortexBody p) => p.Speed * VortexProfile.ShapeOverX(VortexProfile.PowerTerm(x * x, p.Decay), p.Decay) / p.Core;
        static void Gap(VortexBody a, VortexBody o, VortexBody p, out float dx, out float dz)
        {
            dx = p.Core * (a.Distance * MathF.Cos(a.Bearing) - o.Distance * MathF.Cos(o.Bearing)); dz = p.Core * (a.Distance * MathF.Sin(a.Bearing) - o.Distance * MathF.Sin(o.Bearing));
        }

        public static void Tick(VortexBody b, VortexBody p, List<VortexBody> all, double time, float dt)
        {
            b.Age = (float)(time - b.BornAt); if (p == null) { Adrift(b, dt); return; } if (p.Speed < 8f) b.Absorbed = true;
            b.Slow[VortexBody.Waver].Step(dt, WaverTime, b.Rng); b.Slow[VortexBody.OrbitPace].Step(dt, PaceTime, b.Rng); b.Slow[VortexBody.OrbitReach].Step(dt, ReachTime, b.Rng); b.Slow[VortexBody.Breadth].Step(dt, BreadthTime, b.Rng);

            float life = b.Lifetime, envelope = MathX.SmoothStep(0f, MathF.Min(3.4f, 0.3f * life), b.Age) * (1f - MathX.SmoothStep(0.6f * life, life, b.Age)), room = MathF.Max(0f, SpeedCap - p.Speed);
            float want = b.Absorbed ? 0f : MathF.Min(room, b.StrengthTrait * p.Speed) * envelope * MathX.Clamp(1f + 0.32f * b.Slow[VortexBody.Waver].Value, 0.2f, 1.5f) * p.Contact; float before = b.Speed; b.Speed += (want - b.Speed) * MathX.Approach(dt, b.Absorbed ? 1.5f : 0.6f);
            b.Trend += ((b.Speed - before) / dt - b.Trend) * MathX.Approach(dt, 0.8f); if (b.Speed > b.PeakReached) b.PeakReached = b.Speed; b.PeakSpeed = MathF.Max(b.PeakSpeed, want);
            float core = MathF.Max(3f, b.CoreTrait * p.Core * MathX.Clamp(1f + 0.18f * b.Slow[VortexBody.Breadth].Value, 0.6f, 1.5f)); b.Core += (core - b.Core) * MathX.Approach(dt, 2f);

            // carried round by the parent, shoved about by the others
            Neighbours(b, p, all, out float radial, out float tangential); float x = MathF.Max(0.25f, b.Distance);
            float pace = p.Spin * b.PaceTrait * MathX.Clamp(1f + 0.28f * b.Slow[VortexBody.OrbitPace].Value, 0.4f, 1.6f) * LocalRate(x, p) + tangential / (x * p.Core), rate = (b.DriftTrait * (1f + 0.2f * b.Slow[VortexBody.OrbitReach].Value) - b.Distance) / 4.5f + radial / p.Core;
            if (b.Into != 0) WindIn(b, all, ref pace, ref rate);
            b.BearingRate += (pace - b.BearingRate) * MathX.Approach(dt, 0.5f); b.Bearing += b.BearingRate * dt; b.DistanceRate += (rate - b.DistanceRate) * MathX.Approach(dt, 0.5f); b.Distance += b.DistanceRate * dt;
            if (b.Distance < 0.3f) { b.Distance = 0.3f; b.DistanceRate = MathF.Max(0f, b.DistanceRate); } else if (b.Distance > 1.5f) { b.Distance = 1.5f; b.DistanceRate = MathF.Min(0f, b.DistanceRate); }

            float top = b.Reach * (0.35f + 0.65f * MathX.SmoothStep(0f, 0.35f * life, b.Age)); b.TopHeight += (top - b.TopHeight) * MathX.Approach(dt, 1f); Place(b, p, dt, false); Flow(b, p, dt); Cloud(b, p, dt); Dust(b, p, dt);
            if (b.Age > 0.5f && b.Speed < 0.5f && (b.Absorbed || b.Age > life) && b.Load < 0.03f) b.Finished = true;
        }

        /// <summary>Like-signed vortices circle one another; the sum over the others gives pairing, leapfrogging and ejection.</summary>
        static void Neighbours(VortexBody b, VortexBody p, List<VortexBody> all, out float radial, out float tangential)
        {
            radial = tangential = 0f; float cos = MathF.Cos(b.Bearing), sin = MathF.Sin(b.Bearing);
            for (int i = 0; i < all.Count; i++)
            {
                VortexBody o = all[i]; if (!IsSibling(o, b, p)) continue; Gap(b, o, p, out float dx, out float dz); float both = b.Core + o.Core, d2 = dx * dx + dz * dz;
                if (!b.Absorbed && b.Age > 1.5f && o.Age > 1.5f && b.Speed > 3f && o.Speed > 3f && d2 < MathX.Sq(MergeReach * both)) { Merge(b, o); if (b.Absorbed) return; continue; }
                float k = p.Spin * o.Core * o.Speed / (d2 + 0.3f * both * both), vx = -dz * k, vz = dx * k; radial += vx * cos + vz * sin; tangential += vz * cos - vx * sin;
            }
            radial = MathX.Clamp(radial, -14f, 14f); tangential = MathX.Clamp(tangential, -14f, 14f);
        }

        /// <summary>The stronger takes over part of the weaker one's circulation and lives a little longer; the weaker is wound into it and fades.</summary>
        static void Merge(VortexBody a, VortexBody o)
        {
            VortexBody keep = a.Core * a.Speed >= o.Core * o.Speed ? a : o, lose = ReferenceEquals(keep, a) ? o : a; lose.Absorbed = true; lose.Into = keep.Id;
            keep.CoreTrait = MathF.Min(0.34f, MathF.Sqrt(keep.CoreTrait * keep.CoreTrait + 0.55f * lose.CoreTrait * lose.CoreTrait)); keep.StrengthTrait = MathF.Min(0.66f, keep.StrengthTrait + 0.15f * lose.StrengthTrait);
            keep.Lifetime = MathF.Min(32f, MathF.Max(keep.Lifetime, keep.Age + 4f)); keep.Merges++;
        }

        /// <summary>Draws a whirl that has lost to a neighbour in toward it, on top of circling it.</summary>
        static void WindIn(VortexBody b, List<VortexBody> all, ref float pace, ref float rate)
        {
            for (int i = 0; i < all.Count; i++) if (all[i].Id == b.Into) { VortexBody k = all[i]; pace = k.BearingRate + 0.6f * MathX.WrapPi(k.Bearing - b.Bearing) + 0.35f * (pace - k.BearingRate); rate = 0.6f * (k.Distance - b.Distance) + 0.35f * rate; return; }
        }

        /// <summary>Axis of an upright vortex at a height above its foot, m.</summary>
        static void Axis(VortexBody p, float h, out double x, out double z)
        {
            float g = VortexFrame.NodeAt(h / p.TopHeight, p.Nodes); int i = MathX.Clamp((int)g, 0, p.Nodes - 2); g -= i;
            // the same straight segments the wind query uses, so the rider sits exactly in the flow it feels
            x = p.X[i] + (p.X[i + 1] - p.X[i]) * g; z = p.Z[i] + (p.Z[i + 1] - p.Z[i]) * g;
        }

        static void Place(VortexBody b, VortexBody p, float dt, bool first)
        {
            float grown = MathX.SmoothStep(0f, 4f, b.Age); int n = b.Nodes; b.Ground = p.Ground; b.GroundRate = p.GroundRate;
            for (int i = 0; i < n; i++)
            {
                // The ground holds the foot back, so the tube trails downward in a helix that winds up over its first seconds.
                float s = VortexFrame.HeightFraction(i, n), h = s * b.TopHeight, turn = b.Bearing + p.Spin * b.TwistTrait * grown * h / 100f, r = b.Distance * p.Core * (1f + 0.22f * s);
                Axis(p, h, out double ax, out double az); float cos = MathF.Cos(turn), sin = MathF.Sin(turn); double x = ax + r * cos, z = az + r * sin; float y = p.Ground + h;
                if (first) { float w = b.BearingRate * r; b.VX[i] = p.VX[0] - w * sin; b.VZ[i] = p.VZ[0] + w * cos; b.VY[i] = p.GroundRate; }
                else { b.VX[i] = (float)((x - b.X[i]) / dt); b.VZ[i] = (float)((z - b.Z[i]) / dt); b.VY[i] = (y - b.Y[i]) / dt; }
                b.X[i] = x; b.Z[i] = z; b.Y[i] = y; b.Aux[i] = turn;
            }
        }

        static void Flow(VortexBody b, VortexBody p, float dt)
        {
            int n = b.Nodes; float spin = 0f;
            for (int i = 0; i < n; i++)
            {
                float s = VortexFrame.HeightFraction(i, n); b.NodeCore[i] = b.Core * (1f + 0.5f * s); b.NodeSpeed[i] = b.Speed * (1f - MathX.SmoothStep(0.5f, 1f, s)); spin = b.Speed / b.Core; b.Twist[i] += b.Spin * spin * (1f - 0.35f * s) * dt;
            }
            b.Contact = p.Contact; b.RoughInverse = p.RoughInverse; b.FrictionNorm = p.FrictionNorm; b.InflowDepth = MathX.Clamp(0.7f * b.Core + 4f, 5f, 35f); b.Inflow = 0.3f * b.Contact; b.Hollow = 0.03f; b.CoreDown = 0f; b.Swirl = 0.3f;
            b.Updraft = 0.6f; b.UpdraftScale = b.Updraft / VortexProfile.UpdraftPeak(b.Decay, b.Hollow); b.Outer = MathF.Min(5.5f * b.Core + 8f, 1.5f * p.Core + 30f);
            float low = MathF.Log(10f * b.RoughInverse + 1f) * b.FrictionNorm, x = b.Distance; b.SurfaceSpeed = b.Speed * low * b.Contact;
            // damaging reach of the whirl on top of the parent flow it sits in, counted only as far as the whirl itself is felt
            float host = p.SurfaceSpeed * VortexProfile.Shape(x, p.Decay); b.DamageRadius = b.SurfaceSpeed < 4f ? 0f : MathF.Min(2.5f * b.Core, VortexColumn.DamageReach(b.SurfaceSpeed, b.Core, b.Decay, b.Inflow, host, b.Outer));
            if (b.Contact > 0.02f && b.SurfaceSpeed > 5f) b.Path += MathF.Sqrt(b.VX[0] * b.VX[0] + b.VZ[0] * b.VZ[0]) * dt;
        }

        /// <summary>Its own pressure drop is added to what the parent has already taken away at that radius.</summary>
        static void Cloud(VortexBody b, VortexBody p, float dt)
        {
            int n = b.Nodes; float rho = SimConstants.RhoSurface, u = b.Distance * b.Distance, shared = VortexProfile.Deficit(u, VortexProfile.PowerTerm(u, p.Decay), p.Decay), centre = VortexProfile.CentreDeficit(b.Decay), f = MathX.Approach(dt, 0.5f);
            for (int i = 0; i < n; i++)
            {
                float h = VortexFrame.HeightFraction(i, n) * b.TopHeight, g = VortexFrame.NodeAt(h / p.TopHeight, p.Nodes); int k = MathX.Clamp((int)g, 0, p.Nodes - 2); g -= k;
                float host = MathX.Lerp(p.NodeSpeed[k], p.NodeSpeed[k + 1], g), need = MathX.Lerp(p.Need[k], p.Need[k + 1], g) - rho * host * host * shared, v2 = b.NodeSpeed[i] * b.NodeSpeed[i], have = rho * v2 * centre, radius = 0f, water = 0f, opacity = 0f;
                if (have > need && have > 20f)
                {
                    float limit = 1.5f * b.NodeCore[i] + 2f, x = need > 0f ? VortexProfile.RadiusOfDeficit(need / (rho * v2), b.Decay) * b.NodeCore[i] : 4f * limit; x = MathF.Min(x, 4f * limit); radius = x / MathF.Sqrt(1f + x * x / (limit * limit));
                    water = MathF.Min(2f, VortexColumn.WaterPerMetre * (have - MathF.Max(0f, need)) / (rho * SimConstants.Gravity)); opacity = 1f - MathF.Exp(-1.33f * VortexColumn.Extinction * water * radius);
                }
                b.Need[i] = need; b.CondRadius[i] += (radius - b.CondRadius[i]) * f; b.Water[i] += (water - b.Water[i]) * f; b.CondOpacity[i] += (opacity - b.CondOpacity[i]) * f;
            }
        }

        static void Dust(VortexBody b, VortexBody p, float dt)
        {
            float wind = b.SurfaceSpeed + 0.7f * p.SurfaceSpeed, over = MathF.Max(0f, wind - p.LoftThreshold), lift = over / (over + 28f) * MathX.Saturate(b.SurfaceSpeed / 12f), load = 6f * p.Erodibility * lift * b.Contact; b.Load += (load - b.Load) * MathX.Approach(dt, load > b.Load ? 1.6f : 3.5f);
            b.Rubble = p.Rubble; b.Redness = p.Redness; b.CloudRadius += (2f * b.Core + 4f - b.CloudRadius) * MathX.Approach(dt, 1.5f); b.CloudHeight += (MathF.Min(b.TopHeight, 18f + 0.9f * over) - b.CloudHeight) * MathX.Approach(dt, 3f);
        }

        /// <summary>Its parent has gone: it coasts and dies within a couple of seconds.</summary>
        static void Adrift(VortexBody b, float dt)
        {
            b.Absorbed = true; float keep = 1f - MathX.Approach(dt, 0.8f); b.Speed *= keep; b.SurfaceSpeed *= keep; b.Load *= keep; b.DamageRadius *= keep; b.Contact *= keep;
            for (int i = 0; i < b.Nodes; i++) { b.X[i] += b.VX[i] * (double)dt; b.Z[i] += b.VZ[i] * (double)dt; b.Y[i] += b.VY[i] * dt; b.NodeSpeed[i] *= keep; b.CondOpacity[i] *= keep; b.Water[i] *= keep; }
            if (b.Speed < 0.3f && b.Load < 0.02f) b.Finished = true;
        }
    }
}
