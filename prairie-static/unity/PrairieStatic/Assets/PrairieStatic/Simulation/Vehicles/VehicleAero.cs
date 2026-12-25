using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Air on every panel, relative to the moving body, including the gap under the floor. Nothing here knows about sliding or tipping: it only turns the
    /// wind at a dozen points into pressures, and the pressures into one force and one moment.
    /// </summary>
    internal static class VehicleAero
    {
        /// <summary>Share of the crosswind suction that is left when the air streams along the body; how much stronger suction, and pressure at a slant, are near the upwind edge.</summary>
        const float Attached = 0.30f, EdgeGain = 0.50f, LeadGain = 0.70f;
        /// <summary>Extra suction on upward-facing skin when the wind comes in over a corner: the two edge vortices that lift roofs, strongest at 45 degrees.</summary>
        const float CornerLift = 0.35f;

        /// <summary>Adds this tick's loads and fills S.AeroForce, AeroMoment (world), LocalWind (air past the cab in vehicle axes) and CabinPressureDelta.</summary>
        public static void Apply(Rig r, SimContext ctx, double time)
        {
            AirLoads a = r.Air; VehicleState s = r.S; float dt = SimConstants.TickDt;
            if (ctx?.Weather == null) { s.AeroForce = s.AeroMoment = s.LocalWind = Vec3.Zero; s.CabinPressureDelta = 0f; return; }
            Vec3 at = r.ToWorld(a.At[0]); float before = a.Air.Pressure; a.Air = ctx.Weather.SampleAtmosphere(at, HeightAbove(ctx, at), time);
            // Gusts smaller than the weather resolves arrive as a standard deviation; an eddy the size of the truck lasts about its length over the wind speed.
            float keep = MathF.Exp(-dt * (a.Air.Wind.Length + 3f) / 9f), kick = a.Air.Turbulence * MathF.Sqrt(1f - keep * keep);
            a.Gust = a.Gust * keep; if (kick > 1e-4f) a.Gust += new Vec3(r.Rng.Gaussian(), 0.5f * r.Rng.Gaussian(), r.Rng.Gaussian()) * kick;
            Vec3 carry = a.Gust - r.Vel; a.Flow[0] = r.Rot.InverseRotate(a.Air.Wind + carry);
            for (int i = 1; i < AirLoads.Points; i++) { Vec3 p = r.ToWorld(a.At[i]); a.Flow[i] = r.Rot.InverseRotate(ctx.Weather.SampleWind(p, HeightAbove(ctx, p), time) + carry); }
            Clearance(r, ctx); a.Reshade(s.PartMissing);
            // A closed cab holds its old pressure for a moment when a vortex pulls the outside down.
            if (before > 1000f) a.CabinPa += before - a.Air.Pressure;
            Evaluate(a, r.Def, r.Hinges, s, r.Rot.InverseRotate(r.Omega), a.Air.Density > 0.2f ? a.Air.Density : SimConstants.RhoSurface, dt, out Vec3 force, out Vec3 moment);
            s.AeroForce = r.Rot.Rotate(force); s.AeroMoment = r.Rot.Rotate(moment); s.LocalWind = a.Flow[0]; s.CabinPressureDelta = a.CabinPa; r.TickForce += s.AeroForce; r.TickTorque += s.AeroMoment;
        }

        static float HeightAbove(SimContext ctx, in Vec3 p) => MathF.Max(0.05f, ctx.Terrain == null ? p.Y : p.Y - ctx.Terrain.Height(p.X, p.Z));

        /// <summary>Gap between floor and ground at the middle of each side. A deck under the truck counts, open air below it does not.</summary>
        static void Clearance(Rig r, SimContext ctx)
        {
            AirLoads a = r.Air;
            for (int j = 0; j < 4; j++)
            {
                var side = new Vec3(j == AirLoads.Left ? -a.HalfWidth : j == AirLoads.Right ? a.HalfWidth : 0f, a.FloorHeight, j == AirLoads.Front ? a.HalfLength * 0.8f : j == AirLoads.Rear ? -a.HalfLength * 0.8f : 0f); Vec3 p = r.ToWorld(side); float ground;
                if (ctx.Collision != null && ctx.Collision.ProbeGround(p, 0.6f, 8f, out GroundHit g)) ground = g.Height; else if (ctx.Terrain != null) ground = ctx.Terrain.Height(p.X, p.Z); else ground = p.Y - a.FloorHeight;
                a.Gap[j] = MathX.Clamp(p.Y - ground, 0.02f, 8f); a.Seal[j] = r.Deploy.State.SkirtSeal[j];
            }
        }

        /// <summary>0 while the air streams along the body, 1 once it has let go of the lee side, which is complete by about 45 degrees of yaw.</summary>
        static float Crossing(float along) => MathX.SmoothStep(0.10f, 0.85f, MathF.Sqrt(MathF.Max(0f, 1f - along * along)));

        /// <summary>
        /// Mean pressure coefficient of a patch. c is the cosine between the patch normal and the direction the wind comes from: 1 square on, 0 along the
        /// patch, -1 in the wake. cross is 0 when the air streams along the body and 1 when it crosses it: a long body keeps its flow attached, a broad one
        /// sheds it at every edge. The shape follows wall pressures on low bluff bodies (0.7 square on, zero near 65 degrees, deepest suction along the
        /// face, about two thirds of that in the wake).
        /// </summary>
        static float Coefficient(float c, float cross, float edge, float pressure, float suction)
        {
            float k = suction * (Attached + (1f - Attached) * cross) * (1f + EdgeGain * edge * (1f - c * c)); if (c <= 0f) return -k * (1f + 0.36f * c * (2f + c));
            float g = 1f - c; return pressure * (1f + LeadGain * edge * g) * c * MathF.Sqrt(c) - k * g * MathF.Sqrt(MathF.Max(0f, g));
        }

        /// <summary>Pressures and net load for the air now in a.Flow. Local axes, moment about the centre of mass. State may be null for an intact vehicle.</summary>
        public static void Evaluate(AirLoads a, VehicleDef d, HingeDef[] hinges, VehicleState s, in Vec3 spin, float rho, float dt, out Vec3 force, out Vec3 moment)
        {
            force = moment = Vec3.Zero; Vec3 main = a.Flow[0]; float speed = main.Length; a.Q = 0.5f * rho * speed * speed; Floor(a, d, rho); AeroPanelDef[] panels = d.Panels; float openSum = 0f, openPa = 0f, openArea = 0f;
            float flat = MathF.Sqrt(main.X * main.X + main.Z * main.Z), ux = flat > 0.1f ? -main.X / flat : 0f, uz = flat > 0.1f ? -main.Z / flat : 1f, extent = MathF.Abs(ux) * a.HalfWidth + MathF.Abs(uz) * a.HalfLength, level = speed > 0.1f ? flat / speed : 1f;
            for (int i = 0; i < panels.Length; i++)
            {
                ref AeroPanelDef p = ref panels[i]; Vec3 v = a.Flow[a.Group[i]] - Vec3.Cross(spin, p.CenterLocal - d.CenterOfMass); float v2 = v.SqrLength; if (v2 < 0.01f) { a.Pressure[i] = 0f; continue; }
                float len = MathF.Sqrt(v2), c = -Vec3.Dot(v, p.NormalLocal) / len, q = 0.5f * rho * v2, along = v.Z / len, cross = Crossing(along), edge = (p.CenterLocal.X * ux + p.CenterLocal.Z * uz) / extent;
                float suction = p.SuctionCoefficient; if (p.NormalLocal.Y > 0.5f) suction *= 1f + CornerLift * 4f * along * along * (1f - along * along);
                float cp = Coefficient(c, cross, MathX.Clamp(edge, -1f, 1f), p.PressureCoefficient, suction);
                if (p.Underbody) { float near = 1f - MathX.SmoothStep(0.55f, 1.7f, MeanGap(a)); a.Pressure[i] = MathX.Lerp(cp * q, FloorAt(a, p.CenterLocal), near); }
                else
                {
                    float shade = a.ShadeFor(i, ux, uz) * level; if (shade > 0f) cp = MathX.Lerp(cp, -0.5f * p.SuctionCoefficient * (Attached + (1f - Attached) * cross), shade);
                    a.Pressure[i] = cp * q;
                }
                float open = CabinOpening(s, p.Part, out bool cabin); if (cabin) { float w = p.Area * (0.004f + open); openSum += w; openPa += w * a.Pressure[i]; openArea += p.Area * open; }
            }
            // Air finds its way through seams in a third of a second and through a broken window at once.
            if (openSum > 0f) a.CabinPa += (openPa / openSum - a.CabinPa) * MathX.Approach(dt, 0.03f + 0.3f / (1f + 40f * openArea));
            for (int i = 0; i < panels.Length; i++)
            {
                ref AeroPanelDef p = ref panels[i]; float open = CabinOpening(s, p.Part, out bool cabin), pa = cabin ? MathX.Lerp(a.Pressure[i], a.CabinPa, open) : a.Pressure[i] * Remaining(s, p.Part);
                Vec3 f = p.NormalLocal * (-pa * p.Area); force += f; moment += Vec3.Cross(p.CenterLocal - d.CenterOfMass, f);
            }
            // Wheels, cooling and seams: drag that no panel owns.
            { var f = new Vec3(0f, 0f, 0.5f * rho * a.Rest * speed * main.Z); force += f; moment += Vec3.Cross(new Vec3(0f, 0.45f, 0f) - d.CenterOfMass, f); }
            for (int i = 0; i < hinges.Length; i++) Plate(a, d, ref hinges[i], s, spin, rho, ux, uz, ref force, ref moment);
        }

        static float MeanGap(AirLoads a) => (a.Gap[0] + a.Gap[1] + a.Gap[2] + a.Gap[3]) * 0.25f;

        /// <summary>
        /// Air under the floor comes in where the pressure is high and leaves where it is low, through four gaps. Each side counts by its length, its open
        /// height and how near it is, so a lifted windward sill or skirt puts the stagnation pressure under the whole floor.
        /// </summary>
        static void Floor(AirLoads a, VehicleDef d, float rho)
        {
            Vec3 v = (a.Flow[10] + a.Flow[11]) * 0.5f; float v2 = v.SqrLength; if (v2 < 0.01f) { for (int j = 0; j < 4; j++) a.SidePa[j] = 0f; a.UnderPa = 0f; return; }
            float len = MathF.Sqrt(v2), q = 0.5f * rho * v2, cross = Crossing(v.Z / len);
            a.SidePa[AirLoads.Front] = q * Coefficient(-v.Z / len, cross, 0.5f, 0.55f, 0.55f); a.SidePa[AirLoads.Rear] = q * Coefficient(v.Z / len, cross, 0.5f, 0.55f, 0.55f);
            a.SidePa[AirLoads.Left] = q * Coefficient(v.X / len, cross, 0f, 0.75f, 0.62f); a.SidePa[AirLoads.Right] = q * Coefficient(-v.X / len, cross, 0f, 0.75f, 0.62f);
            // Air rushing through the gap is itself below ambient; a sealed or a very tall gap has none of that.
            float through = MathX.Saturate((1f - a.Seal[2] * a.Seal[3]) * MathF.Min(1f, MeanGap(a) / 0.3f)); a.Rush = -q * (0.02f + 0.10f * cross) * through; a.UnderPa = FloorAt(a, Vec3.Zero);
        }
        static float FloorAt(AirLoads a, in Vec3 p)
        {
            float wf = Way(a, 0, a.HalfWidth, a.HalfLength - p.Z), wr = Way(a, 1, a.HalfWidth, a.HalfLength + p.Z), wl = Way(a, 2, a.HalfLength, a.HalfWidth + p.X), wr2 = Way(a, 3, a.HalfLength, a.HalfWidth - p.X), sum = wf + wr + wl + wr2;
            return sum > 1e-6f ? (wf * a.SidePa[0] + wr * a.SidePa[1] + wl * a.SidePa[2] + wr2 * a.SidePa[3]) / sum + a.Rush : 0f;
        }
        static float Way(AirLoads a, int side, float half, float distance) => 2f * half * MathF.Min(a.Gap[side], 1.2f) * (1f - a.Seal[side]) / (MathF.Max(0f, distance) + 0.4f) + 1e-4f;

        /// <summary>How open a piece of the cab is, 0..1. Glass goes with the door that carries it.</summary>
        static float CabinOpening(VehicleState s, VehiclePart part, out bool cabin)
        {
            cabin = part == VehiclePart.Roof || (part >= VehiclePart.Windshield && part <= VehiclePart.GlassRR); if (!cabin || s == null) return 0f;
            if (Gone(s, part)) return 1f; int i = (int)part; if (part >= VehiclePart.GlassFL && part <= VehiclePart.GlassRR) { i -= VehiclePart.GlassFL - VehiclePart.DoorFL; if (s.PartMissing[i]) return 1f; } else if (part < VehiclePart.DoorFL || part > VehiclePart.DoorRR) return 0f;
            return MathX.Saturate(s.DoorOpen[i] * 4f);
        }
        static bool Gone(VehicleState s, VehiclePart p) => s.PartMissing[(int)p];
        /// <summary>Share of the outside load that still acts where a part used to be: a missing plate carries none, a missing hood exposes what is under it.</summary>
        static float Remaining(VehicleState s, VehiclePart p)
        {
            if (s == null) return 1f; int i = (int)p; bool gone = s.PartMissing[i];
            switch (p)
            {
                case VehiclePart.Hood: return gone ? 0.35f : 1f - 0.65f * MathX.Saturate(s.DoorOpen[i] * 3f);
                case VehiclePart.Tailgate: return gone ? 0f : 1f - MathX.Saturate(s.DoorOpen[i] * 1.5f);
                case VehiclePart.MirrorL: case VehiclePart.MirrorR: case VehiclePart.LightBar: case VehiclePart.RoofStation: case VehiclePart.WheelFL: case VehiclePart.WheelFR: case VehiclePart.WheelRL: case VehiclePart.WheelRR: return gone ? 0f : 1f;
                default: return gone ? 0.45f : 1f;
            }
        }

        /// <summary>
        /// A door, tailgate or hood on its hinge. Just off its seal it feels the difference between the cab and the outside; swung out it is a plate in the
        /// wind. On the lee side the wake shelters it, but the wake's suction is what pulls it out of the hand in the first place.
        /// </summary>
        static void Plate(AirLoads a, VehicleDef d, ref HingeDef h, VehicleState s, in Vec3 spin, float rho, float ux, float uz, ref Vec3 force, ref Vec3 moment)
        {
            int part = (int)h.Part; if (s == null || s.PartMissing[part]) { a.HingeTorque[part] = 0f; return; }
            float open = s.DoorOpen[part], outside = 0f, area = 0f; for (int i = 0; i < d.Panels.Length; i++) if (d.Panels[i].Part == h.Part && Vec3.Dot(d.Panels[i].NormalLocal, h.Outward) > 0.5f) { outside += a.Pressure[i] * d.Panels[i].Area; area += d.Panels[i].Area; }
            bool cabin = h.Part >= VehiclePart.DoorFL && h.Part <= VehiclePart.DoorRR; float inside = cabin ? a.CabinPa : h.Part == VehiclePart.Hood ? a.UnderPa * 0.5f : 0f, shut = area > 0f ? h.Area * (inside - outside / area) : 0f, load = shut, b = MathX.SmoothStep(0.02f, 0.28f, open);
            if (b > 0f)
            {
                Vec3 at = h.Center(open), n = h.Normal(open), v = Nearest(a, at) - Vec3.Cross(spin, at - d.CenterOfMass); float lee = MathX.Saturate(-(h.Outward.X * ux + h.Outward.Z * uz)), wake = 1f - 0.65f * lee;
                // The low pressure of a wake sits a step away from the wall, so a lee door is pulled outward until it reaches the stop.
                float swung = 0.6f * rho * wake * wake * v.Length * Vec3.Dot(v, n) * h.Area + 0.32f * lee * a.Q * h.Area * (1f - 0.4f * open); load = MathX.Lerp(shut, swung, b); Vec3 f = n * (swung * b); force += f; moment += Vec3.Cross(at - d.CenterOfMass, f);
            }
            a.HingeTorque[part] = load * h.Arm.Length;
        }
        static Vec3 Nearest(AirLoads a, in Vec3 p) { int k = 0; float best = float.MaxValue; for (int i = 1; i < 10; i++) { float q = (a.At[i] - p).SqrLength; if (q < best) { best = q; k = i; } } return a.Flow[k]; }

        /// <summary>
        /// Loads per unit dynamic pressure on an intact, shut vehicle standing on level ground in a uniform wind: force in m2 and moment in m3 about the ground
        /// point under the middle, local axes. Yaw 0 is wind on the nose, 90 degrees wind on the right side. For tests, calibration and the developer overlay.
        /// </summary>
        public static void Coefficients(VehicleDef d, AirLoads a, float yaw, out Vec3 forceArea, out Vec3 momentVolume)
        {
            const float v = 40f; var flow = new Vec3(-MathF.Sin(yaw) * v, 0f, -MathF.Cos(yaw) * v); for (int i = 0; i < AirLoads.Points; i++) a.Flow[i] = flow; for (int j = 0; j < 4; j++) a.Gap[j] = a.FloorHeight;
            Evaluate(a, d, Array.Empty<HingeDef>(), null, Vec3.Zero, 1.2f, 10f, out Vec3 f, out Vec3 m); float q = 0.6f * v * v; forceArea = f / q; momentVolume = (m + Vec3.Cross(d.CenterOfMass, f)) / q;
        }
        /// <summary>Gives wheels and seams the part of FrontalDrag that the panels do not explain.</summary>
        public static void Calibrate(VehicleDef d, AirLoads a) { a.Rest = 0f; Coefficients(d, a, 0f, out Vec3 f, out _); a.Rest = MathF.Max(0.05f, d.FrontalDrag + f.Z); a.CabinPa = 0f; }
    }
}
