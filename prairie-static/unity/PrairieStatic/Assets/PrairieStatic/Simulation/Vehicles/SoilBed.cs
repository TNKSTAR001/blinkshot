using System;

namespace PrairieStatic.Sim.VehicleDynamics
{
    /// <summary>
    /// Ground that gives way under one wheel: a rut whose depth follows load and moisture, and a hole that a spinning tyre digs for itself. The hole is a
    /// place, so rocking the truck back and forth works and driving out of it leaves it behind.
    /// </summary>
    internal struct SoilBed
    {
        /// <summary>Depth of the rut under the patch and of the dug hole, m, and the hole's middle in the world.</summary>
        public float Rut, Hole; public float HoleX, HoleZ;
        public float Depth => Rut + Hole;

        /// <summary>Share of the work done on the soil that is not given back when the wheel has passed.</summary>
        const float Lost = 0.6f;

        /// <summary>Updates the depths and returns the force along the wheel's rolling direction, N.</summary>
        public float Step(in SurfaceGrip g, in Vec3 at, in Vec3 forward, float load, float vx, float slide, float radius, float h)
        {
            float speed = MathF.Abs(vx), target = MathF.Min(g.SinkPerNewton * load / (1f + speed / 12f), radius * 0.5f);
            // Fresh ground arrives with distance; a standing wheel settles over a couple of seconds.
            float rate = speed / 0.35f + (target > Rut ? 0.6f : 0f); Rut += (target - Rut) * MathX.Approach(h * rate, 1f); if (g.SinkPerNewton <= 0f && Rut < 1e-4f) Rut = 0f;
            float force = -load * Lost * MathF.Sqrt(Rut / (2f * radius)) * MathX.Clamp(vx / 0.12f, -1f, 1f);

            float soft = MathX.Saturate(g.SinkPerNewton * 5800f / 0.06f);
            if (Hole <= 0f) { HoleX = at.X; HoleZ = at.Z; }
            float x = (at.X - HoleX) * forward.X + (at.Z - HoleZ) * forward.Z, y = (at.X - HoleX) * forward.Z - (at.Z - HoleZ) * forward.X, half = MathF.Sqrt(2f * radius * MathF.Max(Hole, 0.004f));
            if (MathF.Abs(x) > half || MathF.Abs(y) > 0.3f) { Hole = 0f; HoleX = at.X; HoleZ = at.Z; x = 0f; }
            float dug = soft * 0.0065f * MathF.Max(0f, slide - 0.6f) * h * MathX.Saturate(1f - speed / 4f); if (dug > 0f) { float move = MathX.Saturate(dug / (Hole + dug)); HoleX += (at.X - HoleX) * move; HoleZ += (at.Z - HoleZ) * move; Hole = MathF.Min(Hole + dug, radius * 0.55f); }
            if (Hole > 0f) { float u = x / half; force -= load * Hole * 4f * u / half * (1f - u * u); }
            return force;
        }
        public void Clear() { this = default; }
        public void Save(SaveNode n) { n.Set("rut", Rut).Set("hole", Hole).Set("hx", HoleX).Set("hz", HoleZ); }
        public void Load(SaveNode n) { Rut = n.GetFloat("rut"); Hole = n.GetFloat("hole"); HoleX = n.GetFloat("hx"); HoleZ = n.GetFloat("hz"); }
    }
}
