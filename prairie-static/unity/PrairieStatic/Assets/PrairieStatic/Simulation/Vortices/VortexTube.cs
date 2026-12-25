using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Horizontal vortex tubes: rolls of cloud a few metres thick that shear peels off near the ground or along the edge of
    /// rear-flank outflow. The tube is a chain of points carried by the air at each point's own height, including the flow round a
    /// nearby tornado, so it trails, bows, is drawn round and up, and stretches. Stretching keeps its volume and circulation: it
    /// thins and spins faster until friction and dry air take it apart.
    ///
    /// Its wind ends at Outer, which is always kept shorter than the lowest point is high. That, and not a special case, is why it
    /// leaves the field below alone.
    /// </summary>
    internal static class VortexTube
    {
        public const int Nodes = 18; public const float MinLength = 80f, MaxLength = 500f;
        const float WaverTime = 6f, HoverTime = 9f, FlowCap = 35f;

        /// <param name="axis">Compass bearing the tube lies along, rad.</param>
        public static void Begin(VortexBody b, Vec2 centre, float lowEnd, float highEnd, float axis, float length, Vec2 motion, VortexSurroundings world)
        {
            SimRandom r = b.Rng; int n = b.Nodes; length = MathX.Clamp(length, MinLength, MaxLength); float bow = r.Range(-0.15f, 0.15f) * length, arch = r.Range(-0.06f, 0.16f) * length, phase = r.Range(0f, MathX.TwoPi); Vec2 a = MathX.FromBearing(axis), side = new Vec2(a.Y, -a.X);
            b.Core = b.CoreTrait = b.PeakCore; b.Speed = 0.5f; b.Decay = b.DecayTrait = 0.95f; b.RestLength = length; b.DriftTrait = r.Range(0.3f, 1.8f); b.PatchTrait = r.Range(0.75f, 1.35f); b.TwistTrait = r.Range(3.2f, 5.6f); b.Steered = false;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1), u = t - 0.5f, hump = 1f - 4f * u * u, off = bow * hump + 0.03f * length * MathF.Sin(6.7f * t + phase); b.X[i] = centre.X + a.X * u * length + side.X * off; b.Z[i] = centre.Y + a.Y * u * length + side.Y * off;
                b.Aux[i] = MathF.Max(Floor(b.Core), MathX.Lerp(lowEnd, highEnd, t) + arch * hump); b.Y[i] = world.Height(b.X[i], b.Z[i]) + b.Aux[i]; b.VX[i] = motion.X; b.VZ[i] = motion.Y; b.VY[i] = 0f; b.NodeCore[i] = b.Core;
            }
            Measure(b); b.BirthLength = b.RestLength = b.Reach;
        }

        /// <summary>Lowest a point may hang, m above ground: at least three core radii, never under 35 m.</summary>
        static float Floor(float core) => MathF.Max(35f, 3.2f * core);

        public static void Tick(VortexBody b, List<VortexBody> all, VortexSurroundings world, double time, float dt)
        {
            b.Age = (float)(time - b.BornAt); b.Slow[VortexBody.Waver].Step(dt, WaverTime, b.Rng); b.Slow[VortexBody.Hover].Step(dt, HoverTime, b.Rng);
            VortexBody main = null; for (int i = 0; i < all.Count; i++) if (all[i].IsColumn && all[i].Id == b.ParentId) main = all[i];
            SampleAir(b, main, world, time, dt); Move(b, main, world, dt); Measure(b); Spin(b, main, time, dt); Cloud(b, time, dt);
            if (b.Age > 2f && b.Speed < 0.4f) b.Finished = true;
        }

        /// <summary>Air speed at each point, three points a tick, smoothed over a second.</summary>
        static void SampleAir(VortexBody b, VortexBody main, VortexSurroundings world, double time, float dt)
        {
            int n = b.Nodes; if (!b.Steered) { for (int i = 0; i < n; i++) { Vec3 w = Air(b, main, world, i, time); b.FlowX[i] = w.X; b.FlowY[i] = w.Y; b.FlowZ[i] = w.Z; } b.Steered = true; return; }
            int tick = (int)Math.Round(b.Age * (double)SimConstants.TickRate); const int stride = 6; float f = MathX.Approach(stride * dt, 1f);
            for (int i = tick % stride; i < n; i += stride) { Vec3 w = Air(b, main, world, i, time); b.FlowX[i] += (w.X - b.FlowX[i]) * f; b.FlowY[i] += (w.Y - b.FlowY[i]) * f; b.FlowZ[i] += (w.Z - b.FlowZ[i]) * f; }
        }
        static Vec3 Air(VortexBody b, VortexBody main, VortexSurroundings world, int i, double time)
        {
            Vec3 w = world.Wind(b.X[i], b.Z[i], b.Aux[i], time); if (main == null) return Cap(w);
            var inf = VortexInfluence.None; Vec3 own = default; var at = new VortexProbe((float)b.X[i], (float)b.Z[i], b.Aux[i], null); VortexField.Upright(new ReadOnlySpan<float>(main.Frame, 0, VortexFrame.Size(main.Nodes)), main.Nodes, main.Spin, false, ref at, ref inf, ref own); return Cap(w * inf.BackgroundWeight + inf.Wind);
        }
        static Vec3 Cap(Vec3 w) { float s = w.Length; return s > FlowCap ? w * (FlowCap / s) : w; }

        static void Move(VortexBody b, VortexBody main, VortexSurroundings world, float dt)
        {
            int n = b.Nodes; float follow = 1f / 1.5f, floor = Floor(b.Core), lift = b.DriftTrait * (1f + 0.6f * b.Slow[VortexBody.Hover].Value), self = 0.5f * b.Core * b.Speed * 2.6f * b.Spin;
            // Drawn out faster than it can yield, the tube pulls back. Squeezed, it does not push: it only grows shorter and thicker.
            // Points are kept evenly spread along it, which has no physical meaning but keeps bends resolved.
            float mean = MathF.Max(1f, b.Reach / (n - 1)), tension = (b.RestLength > 0.9f * MaxLength ? 45f : 9f) * MathF.Max(0f, b.Reach / b.RestLength - 1f);
            Vec3 before = default, here = Point(b, 0), carry = default, slip = default;
            for (int i = 0; i < n; i++)
            {
                Vec3 next = i < n - 1 ? Point(b, i + 1) - here : default; Vec3 a = new Vec3(b.FlowX[i] - b.VX[i], b.FlowY[i] + lift - b.VY[i], b.FlowZ[i] - b.VZ[i]) * follow;
                Vec3 pull = default, rub = default; if (i < n - 1) { float l = MathF.Max(0.1f, next.Length); pull = next * ((tension + 3f * MathX.Clamp(l / mean - 1f, -1f, 2f)) / l); rub = new Vec3(b.VX[i + 1] - b.VX[i], b.VY[i + 1] - b.VY[i], b.VZ[i + 1] - b.VZ[i]) * 1.2f; }
                a += pull - carry + rub - slip; carry = pull; slip = rub;
                if (i > 0 && i < n - 1)
                {
                    // A bent vortex moves itself: velocity along the binormal, in proportion to curvature. This is what makes curls
                    // travel along the tube instead of just being carried.
                    float l0 = MathF.Max(1f, before.Length), l1 = MathF.Max(1f, next.Length); Vec3 t0 = before / l0, t1 = next / l1, bend = (t1 - t0) * (2f / (l0 + l1)), along = t0 + t1; float m = along.Length;
                    if (m > 0.01f) { Vec3 v = Vec3.Cross(bend, along / m) * self; float s = v.Length; if (s > 6f) v *= 6f / s; a += v * follow; } a += (next - before) * 0.45f;
                }
                if (b.Aux[i] < floor + 14f) a.Y += 0.22f * (floor + 14f - b.Aux[i]) - 0.6f * MathF.Min(0f, b.VY[i]); if (b.Aux[i] > 520f) a.Y -= 0.02f * (b.Aux[i] - 520f);
                float big = a.Length; if (big > 14f) a *= 14f / big; b.VX[i] += a.X * dt; b.VY[i] += a.Y * dt; b.VZ[i] += a.Z * dt; before = next; here += next;
            }
            for (int i = 0; i < n; i++)
            {
                b.X[i] += b.VX[i] * (double)dt; b.Z[i] += b.VZ[i] * (double)dt; float ground = world.Height(b.X[i], b.Z[i]), y = b.Y[i] + b.VY[i] * dt;
                if (y - ground < floor) { y = ground + floor; b.VY[i] = MathF.Max(0f, b.VY[i]); } b.Y[i] = y; b.Aux[i] = y - ground;
            }
            if (main != null) { int mid = n / 2; float dx = (float)(b.X[mid] - main.X[0]), dz = (float)(b.Z[mid] - main.Z[0]), near = 1.3f * main.Core + 10f; if (dx * dx + dz * dz < near * near) b.Absorbed = true; }
        }
        static Vec3 Point(VortexBody b, int i) => new Vec3((float)(b.X[i] - b.X[0]), b.Y[i], (float)(b.Z[i] - b.Z[0]));

        static void Measure(VortexBody b)
        {
            int n = b.Nodes; float length = 0f, low = float.MaxValue, high = 0f; for (int i = 0; i < n; i++) { if (i > 0) length += (Point(b, i) - Point(b, i - 1)).Length; low = MathF.Min(low, b.Aux[i]); high = MathF.Max(high, b.Aux[i]); }
            b.Reach = length; b.Bottom = low; b.TopHeight = MathF.Max(1f, high); b.Ground = b.Y[n / 2] - b.Aux[n / 2];
        }

        static void Spin(VortexBody b, VortexBody main, double time, float dt)
        {
            int n = b.Nodes; b.RestLength = MathX.Clamp(b.RestLength + (b.Reach - b.RestLength) * MathX.Approach(dt, 10f), MinLength, MaxLength);
            // volume and circulation are kept as it stretches: thinner and faster
            float thin = MathX.Clamp(b.Reach / MathF.Max(MinLength, b.BirthLength), 0.6f, 3f), core = MathF.Max(2.5f, b.CoreTrait / MathF.Sqrt(thin)); b.Core += (core - b.Core) * MathX.Approach(dt, 2f);
            float life = b.Lifetime, envelope = MathX.SmoothStep(0f, MathF.Min(9f, 0.25f * life), b.Age) * (1f - MathX.SmoothStep(0.62f * life, life, b.Age)), want = b.Absorbed ? 0f : MathF.Min(42f, b.PeakSpeed * MathF.Sqrt(thin)) * envelope * MathX.Clamp(1f + 0.12f * b.Slow[VortexBody.Waver].Value, 0.5f, 1.5f);
            float v0 = b.Speed; b.Speed += (want - b.Speed) * MathX.Approach(dt, b.Absorbed ? 2.5f : 1.2f); b.Trend += ((b.Speed - v0) / dt - b.Trend) * MathX.Approach(dt, 1f); if (b.Speed > b.PeakReached) b.PeakReached = b.Speed;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1), ends = MathX.SmoothStep(0f, 0.2f, t) * MathX.SmoothStep(0f, 0.2f, 1f - t); b.NodeSpeed[i] = b.Speed * ends; b.NodeCore[i] = b.Core * (0.5f + 0.5f * ends) * (1f + 0.12f * SimNoise.Perlin2(i * 0.45f, (float)(time / 5.0), b.Seed)); b.Twist[i] += b.Spin * b.Speed / b.Core * dt;
            }
            b.Outer = MathF.Min(5f * b.Core, 0.9f * b.Bottom); b.Contact = b.SurfaceSpeed = b.DamageRadius = b.Load = 0f; b.Inflow = b.Updraft = b.UpdraftScale = 0f; b.InflowDepth = 1f; b.Swirl = 0.2f;
        }

        /// <summary>
        /// The air it rolled up is outflow that was close to saturation already, so a modest pressure drop is enough. As it weakens
        /// the driest stretches clear first, which is what breaks it into separate translucent pieces.
        /// </summary>
        static void Cloud(VortexBody b, double time, float dt)
        {
            int n = b.Nodes; float rho = SimConstants.RhoSurface, centre = VortexProfile.CentreDeficit(b.Decay), f = MathX.Approach(dt, 0.8f), ageing = MathX.SmoothStep(0.35f, 0.95f, b.Age / MathF.Max(1f, b.Lifetime)), drift = (float)(time / 9.0);
            for (int i = 0; i < n; i++)
            {
                float v2 = b.NodeSpeed[i] * b.NodeSpeed[i], patch = SimNoise.Perlin2(i * 0.36f + 0.3f, drift, b.Seed ^ 0x5BD1E995U), dry = b.PatchTrait * (0.35f + 0.55f * ageing + (0.35f + 0.8f * ageing) * patch), need = MathF.Max(0f, 420f * dry), have = rho * v2 * centre, radius = 0f, water = 0f, opacity = 0f;
                if (have > need && have > 60f)
                {
                    float limit = 1.7f * b.NodeCore[i], x = need > 1f ? VortexProfile.RadiusOfDeficit(need / (rho * v2), b.Decay) * b.NodeCore[i] : 3f * limit; x = MathF.Min(x, 3f * limit); radius = x / MathF.Sqrt(1f + x * x / (limit * limit)); water = MathF.Min(1.2f, VortexColumn.WaterPerMetre * (have - need) / (rho * SimConstants.Gravity)); opacity = 1f - MathF.Exp(-1.33f * VortexColumn.Extinction * water * radius);
                }
                b.CondRadius[i] += (radius - b.CondRadius[i]) * f; b.Water[i] += (water - b.Water[i]) * f; b.CondOpacity[i] += (opacity - b.CondOpacity[i]) * f;
            }
        }
    }
}
