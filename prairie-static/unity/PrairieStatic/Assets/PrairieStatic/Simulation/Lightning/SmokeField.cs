using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Smoke as a train of puffs. Each carries grams of soot, rises on its own heat, drifts with the wind it is in and swells by turbulence, so a
    /// change of wind bends the plume where it is instead of swinging it round like a flag.
    /// </summary>
    internal sealed class SmokeField
    {
        public const int Capacity = 224;
        public struct Puff
        {
            public Vec3 Position; /// <summary>Spread to one standard deviation, across and up, m.</summary>
            public float Width, Depth; /// <summary>Soot, g; age, s; buoyancy flux, m4/s3; ground height below, m.</summary>
            public float Mass, Age, Buoyancy, Ground; public Vec3 Air;
        }
        public readonly PoolList<Puff> Puffs = new PoolList<Puff>(Capacity);
        /// <summary>Region that may hold smoke worth noticing, refreshed as puffs move.</summary>
        public Aabb Extent = Aabb.Empty;

        public void Clear() { Puffs.Clear(); Extent = Aabb.Empty; }

        public void Release(in Puff p)
        {
            if (!(p.Mass > 0f) || !p.Position.IsFinite) return; if (Puffs.Count < Capacity) { Puffs.Add(p); return; }
            int thin = 0; float least = float.MaxValue; for (int i = 0; i < Puffs.Count; i++) { float c = Core(Puffs.Items[i]); if (c < least) { least = c; thin = i; } } Puffs.Items[thin] = p; // the faintest one makes room
        }

        /// <summary>Soot density in the middle of a puff, g/m3.</summary>
        static float Core(in Puff p) => p.Mass / (15.75f * p.Width * p.Width * p.Depth);

        /// <summary>Moves and swells a puff. Returns false when it has thinned out of sight.</summary>
        public bool Move(int i, float dt)
        {
            ref Puff p = ref Puffs.Items[i]; p.Age += dt; float u = MathF.Sqrt(p.Air.X * p.Air.X + p.Air.Z * p.Air.Z);
            // Plume rise after Briggs: height 1.6 F^(1/3) x^(2/3) / U, here as its rate of climb; spent after about a minute and a half.
            float climb = p.Age > 90f ? 0f : MathF.Min(12f, 1.07f * MathF.Pow(p.Buoyancy / MathF.Max(1.5f, u), 1f / 3f) * MathF.Pow(p.Age + 1.5f, -1f / 3f)); p.Position += new Vec3(p.Air.X, p.Air.Y + climb, p.Air.Z) * dt;
            if (p.Position.Y < p.Ground + 0.5f * p.Depth) p.Position.Y = p.Ground + 0.5f * p.Depth;
            p.Width += (0.25f + 0.085f * u + 0.15f * climb) * dt; p.Depth += (0.18f + 0.05f * u + 0.12f * climb) * dt; p.Mass *= 1f - MathF.Min(1f, dt / 900f); return p.Age < 420f && Core(p) > 0.00004f;
        }
        public void Remove(int i) => Puffs.RemoveSwap(i);

        public void Measure() { Aabb e = Aabb.Empty; for (int i = 0; i < Puffs.Count; i++) { ref Puff p = ref Puffs.Items[i]; var r = new Vec3(3f * p.Width, 3f * p.Depth, 3f * p.Width); e.Encapsulate(p.Position - r); e.Encapsulate(p.Position + r); } Extent = e; }

        /// <summary>Soot in the air at a point, g/m3. 0.01 leaves about 45 m of visibility, 0.1 about 5 m.</summary>
        public float Density(in Vec3 at)
        {
            if (Puffs.Count == 0 || !at.IsFinite || at.X < Extent.Min.X || at.X > Extent.Max.X || at.Z < Extent.Min.Z || at.Z > Extent.Max.Z) return 0f; float sum = 0f; Puff[] a = Puffs.Items;
            for (int i = 0; i < Puffs.Count; i++)
            {
                ref Puff p = ref a[i]; float dx = at.X - p.Position.X, dz = at.Z - p.Position.Z, w = p.Width * p.Width, r = (dx * dx + dz * dz) / w; if (r > 10f) continue;
                // smoke cannot sink into the ground, so the part that would is folded back up
                float up = (at.Y - p.Position.Y) / p.Depth, below = (at.Y + p.Position.Y - 2f * p.Ground) / p.Depth, v = MathF.Exp(-0.5f * up * up) + MathF.Exp(-0.5f * below * below); if (v < 0.002f) continue; sum += p.Mass / (15.75f * w * p.Depth) * MathF.Exp(-0.5f * r) * v;
            }
            return sum;
        }
    }
}
