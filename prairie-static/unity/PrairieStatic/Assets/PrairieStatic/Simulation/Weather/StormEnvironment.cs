using System;

namespace PrairieStatic.Sim
{
    /// <summary>What the large-scale environment offers a storm. Derived once from the sounding; the storm model never looks at raw forecast numbers.</summary>
    internal sealed class StormEnvironment
    {
        /// <summary>Updraft speed a fully organised storm reaches, m/s. 60 % of the parcel-theory limit, after entrainment and water loading.</summary>
        public readonly float MaxUpdraft;
        /// <summary>0..1 how organised a storm can become and stay here: buoyancy, deep shear and a lid that lets surface air through.</summary>
        public readonly float Organisation;
        /// <summary>0-1 km and 0-3 km helicity relative to a strong plains setup (285 and 400 m2/s2), 0..1.4.</summary>
        public readonly float LowHelicity, DeepHelicity;
        /// <summary>1 when the cloud base is at or below 1000 m, 0 at 2100 m: high bases mean dry, cold downdrafts and long stretching distances.</summary>
        public readonly float LowBase;
        /// <summary>Cooling a rain core can bring down to the surface, K, and how much colder than normal rear-flank air runs (1 = normal).</summary>
        public readonly float CoreCooling, DownfallChill;
        public readonly float BaseHeight, TopHeight;
        /// <summary>Wind that carries rain and hail out of the tower (3-8 km), the anvil wind (10-12 km) and the 0-1 km inflow layer wind, ground-relative.</summary>
        public readonly Vec2 SteeringWind, AnvilWind, InflowWind;
        /// <summary>Bunkers motions, m/s.</summary>
        public readonly Vec2 RightMover, LeftMover;
        public readonly float Shear06;

        public StormEnvironment(SoundingColumn col, Sounding s)
        {
            MaxUpdraft = 0.6f * MathF.Sqrt(2f * MathF.Max(0f, s.MlCape)); Shear06 = s.Shear06;
            float buoyancy = MathX.SmoothStep(200f, 2400f, s.MlCape), shear = MathX.SmoothStep(8f, 24f, s.Shear06), open = 1f - MathX.SmoothStep(80f, 200f, s.MlCin);
            Organisation = open * MathF.Sqrt(buoyancy) * (0.4f + 0.6f * shear);
            LowHelicity = MathX.Clamp(s.Srh01 / 285f, 0f, 1.4f); DeepHelicity = MathX.Clamp(s.Srh03 / 400f, 0f, 1.4f); LowBase = 1f - MathX.SmoothStep(1000f, 2100f, s.LclHeight);
            float spread = MathX.Clamp((float)(col.T[0] - col.Td[0]), 1f, 25f); CoreCooling = 4.4f + 0.55f * spread; DownfallChill = 0.6f + 0.05f * spread;
            BaseHeight = MathX.Clamp(s.LclHeight, 350f, 3200f); TopHeight = MathX.Clamp(s.ElHeight, BaseHeight + 3500f, 16500f);
            SteeringWind = col.MeanWind(3000, 8000); AnvilWind = col.MeanWind(10000, 12000); InflowWind = col.MeanWind(0, 1000);
            RightMover = s.StormMotionRight; LeftMover = s.StormMotionLeft;
        }
    }
}
