using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// What the vortices ask of the rest of the world, with quiet fallbacks when a neighbour is missing (tests and early builds).
    /// Read-only: nothing here changes another module.
    /// </summary>
    internal sealed class VortexSurroundings
    {
        readonly SimContext _ctx; readonly uint _soilSeed;
        public VortexSurroundings(SimContext ctx) { _ctx = ctx; _soilSeed = SimRandom.Combine(ctx?.District != null ? ctx.District.TerrainSeed : 0U, 0x50115EEDU); }

        public ITerrain Terrain => _ctx.Terrain;
        public float Height(double x, double z) => _ctx.Terrain != null ? _ctx.Terrain.Height((float)x, (float)z) : 0f;

        /// <summary>Storm-scale wind with no vortex in it, at a height above local ground.</summary>
        public Vec3 Wind(double x, double z, float height, double time)
        {
            if (_ctx.Weather == null) return Vec3.Zero;
            var p = new Vec3((float)x, Height(x, z) + height, (float)z); Vec3 w = _ctx.Weather.SampleBackgroundWind(p, height, time);
            return w.IsFinite ? w : Vec3.Zero;
        }

        /// <summary>Dew-point depression of the air near the ground, K. Small in rain-cooled outflow, 6 to 10 in warm inflow.</summary>
        public float DewpointDepression(double x, double z, double time)
        {
            if (_ctx.Weather == null) return 6f;
            var p = new Vec3((float)x, Height(x, z) + 10f, (float)z); AtmosphereSample s = _ctx.Weather.SampleAtmosphere(p, 10f, time); float d = s.Temperature - s.Dewpoint;
            return float.IsNaN(d) ? 6f : MathX.Clamp(d, 0f, 20f);
        }

        /// <summary>Mass of rubble the debris system has in the air around the foot, g/m3.</summary>
        public float Rubble(double x, double z, float radius)
        {
            if (_ctx.Debris == null) return 0f;
            float r = _ctx.Debris.AirborneLoad(new Vec3((float)x, Height(x, z) + 30f, (float)z), radius); return float.IsNaN(r) ? 0f : MathX.Clamp(r, 0f, 50f);
        }

        /// <summary>
        /// Aerodynamic roughness (as ln z0), how readily the surface gives up soil (0..1) and the wind at which it starts, m/s,
        /// averaged over the core. Air under a vortex has crossed all of that ground, so a road seven metres wide does not get
        /// its own wind profile.
        /// </summary>
        public void Surface(double x, double z, float radius, out float lnRoughness, out float erodibility, out float threshold)
        {
            lnRoughness = 0f; erodibility = 0f; threshold = 0f; if (_ctx.Terrain == null) { lnRoughness = -3f; erodibility = 0.35f; threshold = 20f; return; }
            const int points = 5; float r = MathX.Clamp(radius, 15f, 250f);
            for (int i = 0; i < points; i++)
            {
                float px = (float)x + (i == 1 ? r : i == 2 ? -r : 0f), pz = (float)z + (i == 3 ? r : i == 4 ? -r : 0f);
                lnRoughness += MathF.Log(MathX.Clamp(_ctx.Terrain.Roughness(px, pz), 0.0005f, 1.5f)); Soil(_ctx.Terrain.Surface(px, pz), out float e, out float t);
                if (_ctx.Ground != null) e *= 1f - 0.75f * MathX.Saturate(MathF.Max(_ctx.Ground.Wetness(px, pz), 1.4f * _ctx.Ground.SoilMoisture(px, pz) - 0.35f));
                erodibility += e; threshold += t;
            }
            lnRoughness /= points; erodibility /= points; threshold /= points;
        }

        /// <summary>Share of loose soil and the near-surface wind that lifts it. Bare ploughed ground goes at about 15 m/s, standing crop shelters its soil to about 25.</summary>
        static void Soil(SurfaceType s, out float erodibility, out float threshold)
        {
            switch (s)
            {
                case SurfaceType.Dirt: erodibility = 1f; threshold = 15f; break;
                case SurfaceType.Clay: erodibility = 0.75f; threshold = 17f; break;
                case SurfaceType.Stubble: erodibility = 0.6f; threshold = 18f; break;
                case SurfaceType.Gravel: erodibility = 0.55f; threshold = 17f; break;
                case SurfaceType.Wheat: erodibility = 0.36f; threshold = 21f; break;
                case SurfaceType.Grass: erodibility = 0.3f; threshold = 22f; break;
                case SurfaceType.RiverBed: erodibility = 0.3f; threshold = 18f; break;
                case SurfaceType.Water: erodibility = 0.22f; threshold = 20f; break; // spray
                case SurfaceType.Mud: erodibility = 0.12f; threshold = 26f; break;
                default: erodibility = 0.04f; threshold = 24f; break;
            }
        }

        /// <summary>0..1 how red the lofted soil is. Red beds come and go over a few kilometres.</summary>
        public float SoilTint(double x, double z)
        {
            float n = SimNoise.Fbm2((float)x / 2600f + 11.3f, (float)z / 2600f - 4.7f, 2, _soilSeed);
            float t = 0.5f + 0.65f * n; if (_ctx.Terrain != null && _ctx.Terrain.Surface((float)x, (float)z) == SurfaceType.Clay) t += 0.2f; return MathX.Saturate(t);
        }
    }
}
