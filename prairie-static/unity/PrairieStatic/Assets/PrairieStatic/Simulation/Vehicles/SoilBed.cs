using System;

namespace PrairieStatic.Sim.VehicleDynamics
{
    /// <summary>
    /// Ground that gives way under one wheel: a rut whose depth follows load and moisture, and a hole that a spinning tyre digs for itself. The hole is a
    /// smooth dip at a place in the world. Its slope pushes the wheel back and its depth lowers the wheel by the same shape, so climbing out costs exactly
    /// the height gained, rocking the truck back and forth works, and driving out leaves the hole behind.
    /// </summary>
    internal struct SoilBed
    {
        /// <summary>Depth of the rut and of the middle of the dug hole, m, the hole's middle in the world, and how deep the wheel stands now.</summary>
        public float Rut, Hole; public float HoleX, HoleZ, Depth;

        /// <summary>Share of the work done on the soil that is not given back when the wheel has passed; metres dug per metre of slip.</summary>
        const float Lost = 0.6f, Digging = 0.0028f;

        /// <summary>Updates the depths and returns the force along the wheel's rolling direction, N; the hole's push to the wheel's right comes out as well.</summary>
        public float Step(in SurfaceGrip g, in Vec3 at, in Vec3 forward, float load, float vx, float slide, float radius, float h, out float across)
        {
            float speed = MathF.Abs(vx), target = MathF.Min(g.SinkPerNewton * load / (1f + speed / 12f), radius * 0.5f); across = 0f;
            // Fresh ground arrives with distance; a standing wheel settles over a couple of seconds.
            float rate = speed / 0.35f + (target > Rut ? 0.6f : 0f); Rut += (target - Rut) * MathX.Approach(h * rate, 1f); if (g.SinkPerNewton <= 0f && Rut < 1e-4f) Rut = 0f;
            float force = -load * Lost * MathF.Sqrt(Rut / (2f * radius)) * MathX.Clamp(vx / 0.12f, -1f, 1f); Depth = Rut;

            float soft = MathX.Saturate(g.SinkPerNewton * 5800f / 0.06f), dug = soft * Digging * MathF.Max(0f, slide - 0.6f) * h * MathX.Saturate(1f - speed / 4f); if (Hole <= 0f && dug <= 0f) return force;
            if (Hole <= 0f) { HoleX = at.X; HoleZ = at.Z; }
            if (dug > 0f) { float move = MathX.Saturate(dug / (Hole + dug)); HoleX += (at.X - HoleX) * move; HoleZ += (at.Z - HoleZ) * move; Hole = MathF.Min(Hole + dug, radius * 0.55f); }
            float dx = at.X - HoleX, dz = at.Z - HoleZ, half = MathF.Sqrt(2f * radius * MathF.Max(Hole, 0.01f)), u = (dx * forward.X + dz * forward.Z) / half, w = (dx * forward.Z - dz * forward.X) / half, in2 = 1f - u * u - w * w;
            if (in2 <= 0f) { Hole = 0f; return force; }
            float slope = 4f * load * Hole * in2; Depth = Rut + Hole * in2 * in2; across = -slope * w / half; return force - slope * u / half;
        }
        /// <summary>The wheel has hopped clear for a moment: rut and hole stay where they are and pass away only as the wheel moves on.</summary>
        public void Hop(in Vec3 at, float speed, float radius, float h)
        {
            Rut -= Rut * MathX.Approach(h * speed / 0.35f, 1f); if (Rut < 1e-4f) Rut = 0f; Depth = Rut; if (Hole <= 0f) return; float dx = at.X - HoleX, dz = at.Z - HoleZ, in2 = 1f - (dx * dx + dz * dz) / (2f * radius * MathF.Max(Hole, 0.01f)); if (in2 <= 0f) Hole = 0f; else Depth += Hole * in2 * in2;
        }
        public void Clear() { this = default; }
        public void Save(SaveNode n) { n.Set("rut", Rut).Set("hole", Hole).Set("hx", HoleX).Set("hz", HoleZ).Set("depth", Depth); }
        public void Load(SaveNode n) { Rut = n.GetFloat("rut"); Hole = n.GetFloat("hole"); HoleX = n.GetFloat("hx"); HoleZ = n.GetFloat("hz"); Depth = n.GetFloat("depth"); }
    }
}
