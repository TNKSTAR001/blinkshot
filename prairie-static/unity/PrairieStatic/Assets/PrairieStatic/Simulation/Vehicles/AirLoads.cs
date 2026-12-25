using System;

namespace PrairieStatic.Sim
{
    /// <summary>A coarse solid of the body that keeps the wind off whatever stands behind it.</summary>
    internal struct ShadeBox { public VehiclePart Part; public Vec3 Min, Max; public ShadeBox(VehiclePart part, float x0, float y0, float z0, float x1, float y1, float z1) { Part = part; Min = new Vec3(x0, y0, z0); Max = new Vec3(x1, y1, z1); } }

    /// <summary>
    /// What one vehicle remembers about the air around it: where it samples, which skin patches are shaded from which side, and the pressures of
    /// this tick for the cabin, the doors and the damage model to read. Local axes throughout.
    /// </summary>
    internal sealed class AirLoads
    {
        public const int Points = 12, Dirs = 16;
        public const int Front = 0, Rear = 1, Left = 2, Right = 3;

        /// <summary>Sample points: cab centre first, then around the skin and under the floor. Flow is the air's velocity past each point if the body did not rotate.</summary>
        public readonly Vec3[] At = new Vec3[Points], Flow = new Vec3[Points];
        /// <summary>For every panel: nearest sample point, and shade 0..1 for wind from each of 16 directions.</summary>
        public readonly int[] Group; public readonly float[] Shade;
        /// <summary>Outside pressure on each panel relative to still air, Pa, this tick.</summary>
        public readonly float[] Pressure;
        /// <summary>Clearance between the sill and the ground on each side (front, rear, left, right), m, and how well a skirt closes it, 0..1.</summary>
        public readonly float[] Gap = new float[4], Seal = new float[4];
        /// <summary>Half width, half length and floor height of the body.</summary>
        public readonly float HalfWidth, HalfLength, FloorHeight;
        /// <summary>Drag area that belongs to wheels, cooling and seams instead of a panel, so that the total straight ahead is VehicleDef.FrontalDrag.</summary>
        public float Rest;
        /// <summary>Pressure inside the cab and under the floor relative to still air, Pa. Dynamic pressure at the cab, Pa.</summary>
        public float CabinPa, UnderPa, Q;
        /// <summary>Pressure just outside each of the four gaps, and the extra suction of the air rushing through them, Pa.</summary>
        public readonly float[] SidePa = new float[4]; public float Rush;
        /// <summary>Torque of the air on each hinged part about its hinge, N m, positive when it opens it.</summary>
        public readonly float[] HingeTorque = new float[(int)VehiclePart.Count];
        /// <summary>The air at the cab this tick, and the small gust the weather only knows as a standard deviation.</summary>
        public AtmosphereSample Air; public Vec3 Gust;
        readonly VehicleDef _d; readonly ShadeBox[] _boxes; uint _lost = uint.MaxValue;

        public AirLoads(VehicleDef d)
        {
            _d = d; int n = d.Panels.Length; Group = new int[n]; Shade = new float[n * Dirs]; Pressure = new float[n]; _boxes = VehicleDefs.ShadeBoxes(d);
            HalfWidth = d.Width * 0.5f - 0.03f; HalfLength = d.Length * 0.5f; FloorHeight = 0.42f; float sum = 0f, area = 0f;
            for (int i = 0; i < n; i++) if (d.Panels[i].Underbody) { sum += d.Panels[i].CenterLocal.Y * d.Panels[i].Area; area += d.Panels[i].Area; }
            if (area > 0f) FloorHeight = sum / area;
            float w = HalfWidth, l = HalfLength, h = d.Height, f = FloorHeight;
            At[0] = new Vec3(0f, h * 0.62f, 0f); At[1] = new Vec3(0f, h * 0.45f, l); At[2] = new Vec3(-w, h * 0.5f, l * 0.65f); At[3] = new Vec3(w, h * 0.5f, l * 0.65f);
            At[4] = new Vec3(-w, h * 0.7f, 0f); At[5] = new Vec3(w, h * 0.7f, 0f); At[6] = new Vec3(0f, h, 0f); At[7] = new Vec3(-w, h * 0.55f, -l * 0.68f); At[8] = new Vec3(w, h * 0.55f, -l * 0.68f);
            At[9] = new Vec3(0f, h * 0.55f, -l); At[10] = new Vec3(0f, f, l * 0.5f); At[11] = new Vec3(0f, f, -l * 0.5f);
            for (int i = 0; i < n; i++)
            {
                float best = float.MaxValue; for (int k = 1; k < Points; k++) { if (d.Panels[i].Underbody != (k >= 10)) continue; float q = (d.Panels[i].CenterLocal - At[k]).SqrLength; if (q < best) { best = q; Group[i] = k; } }
            }
            for (int j = 0; j < 4; j++) Gap[j] = FloorHeight;
            Reshade(null); if (n > 0) VehicleAero.Calibrate(d, this);
        }

        /// <summary>Recomputes the shading when a part that throws shade has gone or come back.</summary>
        public void Reshade(bool[] missing)
        {
            uint lost = 0; if (missing != null) for (int b = 0; b < _boxes.Length; b++) if (missing[(int)_boxes[b].Part]) lost |= 1u << b;
            if (lost == _lost) return; _lost = lost;
            for (int i = 0; i < _d.Panels.Length; i++)
                for (int k = 0; k < Dirs; k++)
                {
                    float a = k * MathX.TwoPi / Dirs; var toWind = new Vec3(MathF.Sin(a), 0f, MathF.Cos(a)); Shade[i * Dirs + k] = 0f; AeroPanelDef p = _d.Panels[i];
                    if (p.Underbody || Vec3.Dot(p.NormalLocal, toWind) < -0.15f) continue; Vec3 from = p.CenterLocal + p.NormalLocal * 0.05f; float shade = 0f;
                    for (int b = 0; b < _boxes.Length; b++)
                    {
                        if ((lost & 1u << b) != 0 || !Hit(_boxes[b], from, toWind, out float x)) continue;
                        // The wake of a wall closes about seven wall heights downstream; inside that a patch sits in dead air.
                        float tall = MathF.Max(0.05f, _boxes[b].Max.Y - from.Y); shade = MathF.Max(shade, MathX.Saturate(1.35f - x / (8f * tall)));
                    }
                    Shade[i * Dirs + k] = shade;
                }
        }
        static bool Hit(in ShadeBox b, in Vec3 o, in Vec3 dir, out float enter)
        {
            enter = 0f; float exit = float.MaxValue; if (o.Y < b.Min.Y || o.Y > b.Max.Y) return false;
            for (int k = 0; k < 3; k += 2)
            {
                float v = dir[k], lo = b.Min[k] - o[k], hi = b.Max[k] - o[k]; if (MathF.Abs(v) < 1e-5f) { if (lo > 0f || hi < 0f) return false; continue; }
                float t0 = lo / v, t1 = hi / v; if (t0 > t1) { float s = t0; t0 = t1; t1 = s; } enter = MathF.Max(enter, t0); exit = MathF.Min(exit, t1);
            }
            return exit > enter && exit > 0.02f && enter > 0.001f;
        }
        /// <summary>Shade on a panel for wind from a horizontal direction (unit vector toward the wind).</summary>
        public float ShadeFor(int panel, float windX, float windZ)
        {
            float a = MathX.WrapTwoPi(MathF.Atan2(windX, windZ)) * (Dirs / MathX.TwoPi); int k = (int)a; float f = a - k; int o = panel * Dirs; return MathX.Lerp(Shade[o + k % Dirs], Shade[o + (k + 1) % Dirs], f);
        }

        /// <summary>What the next tick still reads of this one: the gust filter, the cab's own pressure and the air the cabin felt.</summary>
        public void Save(SaveNode n)
        {
            n.Set("gust", Gust).Set("cabin", CabinPa).Set("flow", Flow[0]).SetFloats("hinge", HingeTorque); n.Set("wind", Air.Wind).Set("pressure", Air.Pressure).Set("temperature", Air.Temperature).Set("dewpoint", Air.Dewpoint).Set("density", Air.Density);
            n.Set("rain", Air.RainRate).Set("hail", Air.HailRate).Set("stone", Air.HailSize).Set("dust", Air.Dust).Set("vortex", Air.DominantVortex).Set("vortexSpeed", Air.VortexSpeed);
        }
        public void Load(SaveNode n)
        {
            Gust = n.GetVec3("gust"); CabinPa = n.GetFloat("cabin"); Flow[0] = n.GetVec3("flow"); float[] h = n.GetFloats("hinge"); if (h != null) Array.Copy(h, HingeTorque, Math.Min(h.Length, HingeTorque.Length));
            Air = new AtmosphereSample { Wind = n.GetVec3("wind"), Pressure = n.GetFloat("pressure"), Temperature = n.GetFloat("temperature"), Dewpoint = n.GetFloat("dewpoint"), Density = n.GetFloat("density"), RainRate = n.GetFloat("rain"), HailRate = n.GetFloat("hail"), HailSize = n.GetFloat("stone"), Dust = n.GetFloat("dust"), DominantVortex = n.GetInt("vortex"), VortexSpeed = n.GetFloat("vortexSpeed") };
        }
    }
}
