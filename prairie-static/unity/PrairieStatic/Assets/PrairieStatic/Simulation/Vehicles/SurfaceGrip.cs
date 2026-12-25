using System;

namespace PrairieStatic.Sim.VehicleDynamics
{
    /// <summary>
    /// What one patch of ground offers one tyre right now, after rain, soil moisture and standing water.
    /// Coefficients are for a road tyre at its nominal load; the tyre applies its own load sensitivity.
    /// </summary>
    public struct SurfaceGrip
    {
        /// <summary>Peak friction coefficient, and friction at full slide divided by the peak (above 1 on loose stone, which ploughs).</summary>
        public float Peak, Slide;
        /// <summary>Slip ratio and tangent of slip angle at which the peak is reached, and slip stiffness relative to dry asphalt.</summary>
        public float SlipPeak, AnglePeak, Stiffness;
        /// <summary>Tyre rolling resistance as a fraction of load (a torque on the wheel).</summary>
        public float Rolling;
        /// <summary>How deep a slow wheel presses in per newton of load, m/N, 0 on hard ground.</summary>
        public float SinkPerNewton;
        /// <summary>0..1 share of the contact patch carried by water, and water drag on the tyre, N s2/m2.</summary>
        public float Hydroplane, WaterDrag;
        /// <summary>Friction of bare bodywork dragging on this surface.</summary>
        public float Scrape;
        /// <summary>0..1 how much bodywork and sideways wheels dig in (soil trips a sliding vehicle, asphalt does not).</summary>
        public float Dig;
    }

    /// <summary>
    /// Grip data by surface. Peak values follow the design brief (dry asphalt 0.95, wet 0.70, gravel 0.60, wet gravel 0.52,
    /// dirt 0.62, clay 0.68 falling to 0.18, grass 0.50 to 0.32), which sit inside the ranges in Wong, "Theory of Ground Vehicles",
    /// and accident-reconstruction drag-factor tables.
    /// </summary>
    public static class SurfaceTable
    {
        struct Row
        {
            public float MuDry, MuWet, SlideDry, SlideWet, SlipScale, StiffScale, RollDry, RollWet;
            /// <summary>0..1 how far soil moisture softens this ground, and friction of steel bodywork on it, and how much it digs.</summary>
            public float Soil, Scrape, Dig;
            public Row(float muDry, float muWet, float slideDry, float slideWet, float slipScale, float stiffScale, float rollDry, float rollWet, float soil, float scrape, float dig)
            { MuDry = muDry; MuWet = muWet; SlideDry = slideDry; SlideWet = slideWet; SlipScale = slipScale; StiffScale = stiffScale; RollDry = rollDry; RollWet = rollWet; Soil = soil; Scrape = scrape; Dig = dig; }
        }

        // Indexed by SurfaceType.
        static readonly Row[] Rows =
        {
            //        mu dry wet   slide dry wet  slip  stiff roll dry  wet     soil  scrape dig
            new Row(0.50f, 0.32f, 0.86f, 0.80f, 1.45f, 0.60f, 0.055f, 0.075f, 0.45f, 0.55f, 0.55f), // Grass
            new Row(0.48f, 0.30f, 0.86f, 0.80f, 1.55f, 0.55f, 0.075f, 0.100f, 0.60f, 0.58f, 0.70f), // Wheat: straw wraps and drags
            new Row(0.52f, 0.34f, 0.88f, 0.82f, 1.50f, 0.58f, 0.060f, 0.085f, 0.60f, 0.60f, 0.70f), // Stubble
            new Row(0.62f, 0.40f, 0.94f, 0.86f, 1.60f, 0.62f, 0.028f, 0.060f, 0.70f, 0.60f, 0.65f), // Dirt
            new Row(0.68f, 0.18f, 0.88f, 0.86f, 1.35f, 0.72f, 0.022f, 0.050f, 1.00f, 0.55f, 0.70f), // Clay
            new Row(0.60f, 0.52f, 1.08f, 1.04f, 1.90f, 0.52f, 0.024f, 0.030f, 0.10f, 0.62f, 0.35f), // Gravel
            new Row(0.95f, 0.70f, 0.80f, 0.70f, 1.00f, 1.00f, 0.012f, 0.014f, 0.00f, 0.45f, 0.00f), // Asphalt
            new Row(0.92f, 0.68f, 0.82f, 0.72f, 1.00f, 1.00f, 0.011f, 0.013f, 0.00f, 0.42f, 0.00f), // Concrete
            new Row(0.84f, 0.55f, 0.80f, 0.70f, 1.00f, 1.00f, 0.012f, 0.014f, 0.00f, 0.42f, 0.00f), // BridgeDeck
            new Row(0.45f, 0.38f, 0.95f, 0.92f, 1.70f, 0.50f, 0.080f, 0.100f, 0.35f, 0.60f, 0.60f), // RiverBed
            new Row(0.30f, 0.30f, 0.90f, 0.90f, 1.60f, 0.50f, 0.100f, 0.100f, 0.60f, 0.40f, 0.30f), // Water (bed unknown)
            new Row(0.80f, 0.58f, 0.85f, 0.75f, 1.05f, 0.95f, 0.018f, 0.020f, 0.00f, 0.50f, 0.05f), // Rock
            new Row(0.62f, 0.40f, 0.85f, 0.78f, 1.05f, 0.95f, 0.016f, 0.018f, 0.00f, 0.40f, 0.00f), // WoodFloor
            new Row(0.55f, 0.30f, 0.82f, 0.72f, 1.00f, 1.00f, 0.012f, 0.014f, 0.00f, 0.30f, 0.00f), // Metal
            new Row(0.36f, 0.16f, 0.90f, 0.86f, 1.60f, 0.45f, 0.090f, 0.120f, 1.00f, 0.50f, 0.80f), // Mud
        };

        /// <summary>Water film thickness on a fully wet but undrained road, m.</summary>
        const float FilmDepth = 0.0008f;

        /// <summary>Speed at which a tyre rides fully on standing water, m/s. Horne and Dreher (NASA TN D-2056): 6.35 sqrt(p kPa) km/h.</summary>
        public static float HydroplaneSpeed(float pressureKpa) => 6.35f * MathF.Sqrt(MathF.Max(10f, pressureKpa)) / MathX.KmhPerMs;

        /// <summary>Peak friction with no speed or water-depth effects; used by assists and deployment checks to describe a surface.</summary>
        public static float NominalFriction(SurfaceType surface, float wetness, float soilMoisture)
        {
            Row r = Rows[(int)surface]; return MathX.Lerp(r.MuDry, r.MuWet, WetFactor(r, wetness, soilMoisture));
        }

        /// <summary>
        /// 0 dry .. 1 fully wet for grip. A thin film already costs most of the difference. Soil loses strength with the water it holds:
        /// clay is firm to about 0.25 and has nothing left past 0.65.
        /// </summary>
        static float WetFactor(in Row r, float wetness, float soilMoisture)
        {
            float film = 1f - (1f - MathX.Saturate(wetness)) * (1f - MathX.Saturate(wetness));
            if (r.Soil <= 0.3f) return film;
            float soil = MathX.SmoothStep(0.22f, 0.66f, soilMoisture);
            return MathF.Max(soil, film * 0.45f);
        }

        /// <param name="speed">Speed over the ground, m/s.</param>
        /// <param name="clearedWater">0..1 share of the water already swept aside by a wheel ahead of this one.</param>
        public static SurfaceGrip Evaluate(in GroundHit g, TireDef tire, float speed, float pressureKpa, float clearedWater)
        {
            Row r = Rows[MathX.Clamp((int)g.Surface, 0, Rows.Length - 1)];
            float wet = WetFactor(r, g.Wetness, g.SoilMoisture);
            var s = new SurfaceGrip
            {
                Peak = MathX.Lerp(r.MuDry, r.MuWet, wet), Slide = MathX.Lerp(r.SlideDry, r.SlideWet, wet),
                Stiffness = r.StiffScale, Rolling = MathX.Lerp(r.RollDry, r.RollWet, wet), Scrape = r.Scrape * MathX.Lerp(1f, 0.8f, wet), Dig = r.Dig
            };
            // Tread blocks clear mud from the patch; an aggressive tyre keeps more of the dry value.
            if (r.Soil > 0.3f) s.Peak *= MathX.Lerp(1f, tire.MudFactor, wet);
            else s.Peak *= 1f - 0.0035f * wet * MathF.Max(0f, speed - 10f); // wet friction fades with speed as drainage time shortens
            // Slip needed for the peak shrinks with friction on hard ground because the carcass stiffness stays the same.
            float hard = r.Soil <= 0.3f && r.StiffScale > 0.9f ? s.Peak / MathF.Max(0.2f, r.MuDry) : 1f;
            s.SlipPeak = tire.PeakSlipRatio * r.SlipScale * MathF.Max(0.45f, hard); s.AnglePeak = tire.PeakSlipAngle * r.SlipScale * MathF.Max(0.45f, hard);

            // Soil carries p = k z^0.5 (Bekker, cohesive soil) over a patch that grows with sinkage, which makes depth proportional to load.
            // k falls exponentially with moisture: 9 mm at 0.2, 35 mm at 0.4, 100 mm at 0.55 for a 5.8 kN wheel on clay.
            if (r.Soil > 0f)
            {
                float k = 293000f * MathF.Exp(-7f * (MathX.Clamp(g.SoilMoisture, 0f, 1f) * r.Soil - 0.55f));
                s.SinkPerNewton = 1f / (0.197f * k) * MathX.SmoothStep(0.12f, 0.3f, g.SoilMoisture * r.Soil + (g.Surface == SurfaceType.Mud ? 0.2f : 0f));
            }

            float depth = MathF.Max(0f, g.WaterDepth) * (1f - 0.7f * clearedWater) + FilmDepth * MathX.Saturate(g.Wetness) * (r.Soil <= 0f ? 1f : 0.2f);
            if (depth > 0.001f)
            {
                // Grooves pump out a couple of millimetres; past that the patch lifts from the front as (V/Vh) grows.
                float drained = 0.0009f + 0.15f * MathF.Max(0f, tire.TreadDepth);
                float flood = MathX.SmoothStep(0f, 1f, (depth - drained) / 0.0045f);
                s.Hydroplane = flood * MathX.SmoothStep(0.50f, 1.05f, speed / HydroplaneSpeed(pressureKpa));
                s.Peak = MathX.Lerp(s.Peak, 0.035f, s.Hydroplane);
                s.WaterDrag = 0.5f * 1000f * 0.75f * MathF.Min(depth, 0.5f);
            }
            return s;
        }
    }
}
