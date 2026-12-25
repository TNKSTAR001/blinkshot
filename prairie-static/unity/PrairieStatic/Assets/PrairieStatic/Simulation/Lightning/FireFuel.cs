using System;

namespace PrairieStatic.Sim
{
    /// <summary>What covers a 4 m ground cell, as far as fire is concerned.</summary>
    public enum GroundFuel : byte { Unknown, Barrier, Building, Grass, Wheat, Stubble, Milo, Fallow, Lawn }

    /// <summary>
    /// The physics of what burns: how much of it there is, how wet it is, how much heat it takes to light, and how fast flames cross it.
    /// Pure functions, so ignition by a strike, a power arc and a flying ember all follow the same rules and the tests can check them directly.
    ///
    /// Sources: head-fire speed and curing after Cheney, Gould and Catchpole (1998) and Cruz et al. (2015) for Australian grassland, fuel moisture
    /// after Simard (1968), ellipse shape after Luke and McArthur (1978), flame length after Byram (1959), damping toward the moisture of
    /// extinction in the spirit of Rothermel (1972). Rounded to what a game needs, but every trend points the way the papers do.
    /// </summary>
    public static class FireFuel
    {
        /// <summary>Usable heat of dry plant matter and timber, MJ/kg.</summary>
        public const float HeatContent = 18f;
        /// <summary>Heat needed to warm and boil off a kilogram of water, MJ.</summary>
        public const float WaterHeat = 2.6f;
        /// <summary>Ground flames slower than this go out instead of creeping on, m/s.</summary>
        public const float CreepLimit = 0.004f;

        public readonly struct GroundTraits
        {
            /// <summary>Dry fuel kg/m2 at the usual height, that height in m, moisture at which flames die, seconds a spot keeps flaming.</summary>
            public readonly float Load, Height, Extinction, Residence;
            /// <summary>Spread relative to natural pasture, cured share when the field says nothing, ignition heat score when bone dry, smoulder share of that heat.</summary>
            public readonly float Pace, Cured, Heat, Smoulder;
            public GroundTraits(float load, float height, float extinction, float residence, float pace, float cured, float heat, float smoulder) { Load = load; Height = height; Extinction = extinction; Residence = residence; Pace = pace; Cured = cured; Heat = heat; Smoulder = smoulder; }
        }
        static readonly GroundTraits[] Ground =
        {
            default, default, default,
            new GroundTraits(0.35f, 0.32f, 0.24f, 10f, 1.00f, 0.92f, 0.50f, 0.55f), // grass: last year's standing growth and verges
            new GroundTraits(0.75f, 0.85f, 0.25f, 20f, 1.05f, 0.55f, 0.55f, 0.60f), // standing wheat
            new GroundTraits(0.30f, 0.24f, 0.25f, 9f, 1.30f, 0.98f, 0.50f, 0.50f),  // stubble: cured, open and airy, so it runs
            new GroundTraits(0.10f, 0.11f, 0.20f, 10f, 0.35f, 0.10f, 0.90f, 0.60f), // milo seedlings, green and far apart
            new GroundTraits(0.05f, 0.03f, 0.20f, 8f, 0.10f, 0.95f, 0.90f, 0.60f),  // fallow: scraps of residue between bare soil
            new GroundTraits(0.12f, 0.07f, 0.20f, 7f, 0.55f, 0.25f, 0.60f, 0.60f)   // mown lawn
        };
        public static GroundTraits Traits(GroundFuel fuel) => Ground[(int)fuel];
        public static bool Burns(GroundFuel fuel) => fuel >= GroundFuel.Grass;

        // ---------------------------------------------------------------- moisture

        /// <summary>Relative humidity in per cent from temperature and dew point in deg C.</summary>
        public static float RelativeHumidity(float temperature, float dewpoint) =>
            MathX.Clamp(100f * MathF.Exp(17.625f * dewpoint / (243.04f + dewpoint) - 17.625f * temperature / (243.04f + temperature)), 1f, 100f);

        /// <summary>Moisture that dead grass and thin wood settle to in this air, as a fraction of dry mass. About 0.04 on a desert-dry afternoon, 0.11 on a humid storm day.</summary>
        public static float DeadMoisture(float temperature, float humidity)
        {
            float t = MathX.Clamp(temperature, -10f, 55f) * 1.8f + 32f, h = MathX.Clamp(humidity, 1f, 100f), m = h < 10f ? 0.03229f + 0.281073f * h - 0.000578f * h * t : h < 50f ? 2.22749f + 0.160107f * h - 0.01478f * t : 21.0606f + 0.005565f * h * h - 0.00035f * h * t - 0.483199f * h;
            return MathX.Clamp(m * 0.01f, 0.02f, 0.30f);
        }

        /// <summary>Share of a stand that has died and dried, from the water still in the plants (FieldDef.Moisture). 0.1 is straw, 0.4 is grain turning gold, 0.65 is green.</summary>
        public static float Curing(float plantMoisture) => 1f - 0.95f * MathX.SmoothStep(0.10f, 0.65f, plantMoisture);
        /// <summary>How green growth holds flames back, 0..1. Steep between half and four-fifths cured.</summary>
        public static float CuringFactor(float cured) { float c = MathX.Saturate(cured) * 100f; return c < 15f ? 0f : MathF.Min(1f, 1.036f / (1f + 103.989f * MathF.Exp(-0.0996f * (c - 20f)))); }

        // ---------------------------------------------------------------- spread

        /// <summary>Speed of a wide, fully developed head fire through cured, oven-dry natural grass, m/s, from the 10 m wind in m/s.</summary>
        public static float HeadSpeed(float wind)
        {
            float u = MathX.Clamp(wind, 0f, 32f) * MathX.KmhPerMs; return (u <= 5f ? 0.054f + 0.269f * u : 1.4f + 0.838f * MathF.Pow(u - 5f, 0.844f)) / MathX.KmhPerMs;
        }
        /// <summary>Slowing by moisture in dead fuel, 1 bone dry to 0 at the point where flames go out (20 % in light air, 24 % in wind).</summary>
        public static float MoistureFactor(float moisture, float wind)
        {
            float m = moisture * 100f; if (m <= 12f) return MathF.Exp(-0.108f * MathF.Max(0f, m)); return MathF.Max(0f, wind * MathX.KmhPerMs <= 10f ? 0.684f - 0.0342f * m : 0.547f - 0.0228f * m);
        }
        /// <summary>Eccentricity of the elliptical shape a fire takes in this wind: 0 is a circle, near 1 a long tongue.</summary>
        public static float Eccentricity(float wind)
        {
            float u = MathX.Clamp(wind, 0f, 32f) * MathX.KmhPerMs, ratio = u < 1f ? 1f + 0.1f * u : MathF.Max(1.1f, 1.1f * MathF.Pow(u, 0.464f)); return MathF.Sqrt(MathF.Max(0f, 1f - 1f / (ratio * ratio)));
        }
        /// <summary>
        /// Share of the head speed in a direction whose angle off the wind has the given cosine: the ellipse seen from its rear focus. The first
        /// six degrees keep full speed, because flames step from point to point and seldom find one exactly downwind.
        /// </summary>
        public static float Heading(float eccentricity, float cosine)
        {
            float near = cosine * 0.99452f + MathF.Sqrt(MathF.Max(0f, 1f - cosine * cosine)) * 0.10453f; if (cosine > 0.99452f) near = 1f; return (1f - eccentricity) / (1f - eccentricity * near);
        }
        /// <summary>Fire doubles its speed for every ten degrees uphill and halves it downhill.</summary>
        public static float SlopeFactor(float risePerMetre) => MathX.Clamp(MathF.Exp(0.0693f * MathX.Rad2Deg * MathF.Atan(risePerMetre)), 0.25f, 4f);
        /// <summary>Flame length, m, from the heat released per metre of fire front, kW/m.</summary>
        public static float FlameLength(float kilowattsPerMetre) => kilowattsPerMetre <= 1f ? 0f : 0.0775f * MathF.Pow(kilowattsPerMetre, 0.46f);

        // ---------------------------------------------------------------- building materials

        public readonly struct SolidTraits
        {
            /// <summary>Ignition heat score when bone dry, share of it that starts a smoulder, moisture at which it stops burning, seconds it burns once alight.</summary>
            public readonly float Heat, Smoulder, Extinction, BurnTime;
            /// <summary>Seconds in contact with flames before it lights, seconds of flame it survives, grams of soot per gram burnt.</summary>
            public readonly float Catch, Fail, Soot;
            public SolidTraits(float heat, float smoulder, float extinction, float burnTime, float @catch, float fail, float soot) { Heat = heat; Smoulder = smoulder; Extinction = extinction; BurnTime = burnTime; Catch = @catch; Fail = fail; Soot = soot; }
        }
        /// <summary>
        /// Traits of a building part. Stout members (posts, beams, joists) catch slowly and last, boards and panels catch and burn through in
        /// minutes, plated trusses lose their joints before the wood is gone.
        /// </summary>
        public static SolidTraits Solid(MaterialKind material, ComponentKind kind)
        {
            bool stout = kind == ComponentKind.Post || kind == ComponentKind.Beam || kind == ComponentKind.FloorJoists || kind == ComponentKind.PorchPost || kind == ComponentKind.SillPlate || kind == ComponentKind.WallFrame || kind == ComponentKind.Stairs, truss = kind == ComponentKind.Truss;
            switch (material)
            {
                case MaterialKind.Vegetation: return new SolidTraits(0.80f, 0.35f, 0.30f, 900f, 25f, 300f, 0.02f);   // hay, straw
                // board protects what is behind it for a quarter of an hour, then its paper and the studs go
                case MaterialKind.Drywall: return kind == ComponentKind.InteriorWall ? new SolidTraits(4.50f, 0.50f, 0.30f, 1300f, 650f, 420f, 0.012f) : new SolidTraits(4.50f, 0.90f, 0.30f, 240f, 900f, 60f, 0.012f);
                case MaterialKind.Insulation: return new SolidTraits(2.20f, 0.30f, 0.35f, 900f, 45f, 420f, 0.04f);
                case MaterialKind.Fabric: return new SolidTraits(1.60f, 0.35f, 0.40f, 600f, 35f, 240f, 0.06f);       // furnishings
                case MaterialKind.AsphaltShingle: return new SolidTraits(3.20f, 0.90f, 0.40f, 600f, 90f, 420f, 0.10f);
                case MaterialKind.VinylSiding: case MaterialKind.Plastic: case MaterialKind.Rubber: return new SolidTraits(2.60f, 0.90f, 0.60f, 420f, 60f, 240f, 0.12f);
                case MaterialKind.ClapboardSiding: case MaterialKind.PlankBoard: case MaterialKind.Plywood: case MaterialKind.Osb: return new SolidTraits(2.60f, 0.27f, 0.30f, 850f, 70f, 420f, 0.015f);
                default: return stout ? new SolidTraits(3.00f, 0.30f, 0.30f, 1700f, 110f, 900f, 0.015f) : truss ? new SolidTraits(2.60f, 0.27f, 0.30f, 1150f, 80f, 480f, 0.015f) : new SolidTraits(2.60f, 0.27f, 0.30f, 1150f, 80f, 600f, 0.015f);
            }
        }

        // ---------------------------------------------------------------- ignition

        /// <summary>
        /// Heat score a spark, arc or ember must bring to start flames: more for wet fuel, which has to be dried first, and none is enough at the
        /// moisture of extinction. Score 1 is a 30 kA stroke followed by 70 ms of continuing current.
        /// </summary>
        public static float HeatToFlame(float dryHeat, float moisture, float extinction, float cured = 1f)
        {
            float x = moisture / extinction; if (!(x < 1f)) return float.PositiveInfinity; float green = CuringFactor(cured); if (green < 0.01f) return float.PositiveInfinity;
            return dryHeat * (1f + 4.46f * MathF.Max(0f, moisture)) / ((1f - x * x) * MathF.Sqrt(green));
        }
        /// <summary>The one rule for every ignition source. Enough heat gives flames, a good part of it leaves a smoulder in fuel that is not too damp.</summary>
        public static IgnitionOutcome Outcome(float energy, float heatToFlame, float smoulderShare, float moisture, float extinction) =>
            float.IsInfinity(heatToFlame) || !(energy > 0f) ? IgnitionOutcome.None : energy >= heatToFlame ? IgnitionOutcome.Flame : energy >= heatToFlame * smoulderShare && moisture < 0.8f * extinction ? IgnitionOutcome.Smolder : IgnitionOutcome.None;
        /// <summary>Energy score of an electrical arc or fault, from its energy in joules: about 1 for the 60 kJ flash of a distribution line on the ground.</summary>
        public static float ArcScore(float joules) => MathX.Clamp(MathF.Pow(MathF.Max(0f, joules) / 60000f, 0.4f), 0f, 4.5f);
    }
}
