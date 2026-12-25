using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// How one kind of ground cover answers the wind. A field is a population of stems of differing strength, so wind of a given speed does not
    /// "break" it: it lays down the share of stems weaker than that speed and then stops. That is why outflow leaves broad half-lodged patches
    /// while a vortex core flattens everything. Speeds are what SampleWind returns at GroundMarch.SampleHeight, about three canopy heights up,
    /// where the gusts that reach into a crop come from; over open farmland that is close to 0.8 of the 10 m wind.
    /// </summary>
    public readonly struct CropTraits
    {
        /// <summary>Speed that lodges half of the stems, and the spread between weak and strong ones, m/s. Median 0 = nothing to lodge.</summary>
        public readonly float LodgeMedian, LodgeSpread;
        /// <summary>Speed at which plants start to be stripped and soil starts to go, m/s, and the pace at twice that speed, 1/s.</summary>
        public readonly float ScourOnset, ScourRate;
        /// <summary>Dry matter that can be lofted, kg/m2.</summary>
        public readonly float Biomass;
        CropTraits(float median, float spread, float onset, float rate, float biomass) { LodgeMedian = median; LodgeSpread = spread; ScourOnset = onset; ScourRate = rate; Biomass = biomass; }

        // Ripe wheat lodges in gusts of roughly 20 to 35 m/s at 10 m depending on variety and soil (stem and anchorage failure models of
        // Baker, Berry and others). Short grass bends rather than breaks and its sod holds; stubble has no head to catch wind; seedlings shred.
        public static CropTraits For(CropType crop)
        {
            switch (crop)
            {
                case CropType.WinterWheat: return new CropTraits(26f, 4.6f, 46f, 0.40f, 0.9f);
                case CropType.Stubble: return new CropTraits(48f, 7.5f, 50f, 0.42f, 0.25f);
                case CropType.Milo: return new CropTraits(36f, 6f, 45f, 0.55f, 0.08f);
                case CropType.Fallow: return new CropTraits(0f, 1f, 42f, 0.50f, 0f);
                case CropType.Lawn: return new CropTraits(54f, 8f, 66f, 0.40f, 0.1f);
                default: return new CropTraits(39f, 7f, 58f, 0.40f, 0.3f); // pasture and verges
            }
        }

        /// <summary>0..1 share of stems that end up on the ground if this speed keeps blowing.</summary>
        public float LodgedShare(float speed) => LodgeMedian <= 0f ? 0f : NormalCdf((speed - LodgeMedian) / LodgeSpread);
        /// <summary>1/s at which that share is approached. A stem well past its strength goes over in a fraction of its own sway period.</summary>
        public float LodgingRate(float speed) { if (LodgeMedian <= 0f) return 0f; float x = speed / LodgeMedian; x *= x; return 0.38f * x * x; }
        /// <summary>
        /// 1/s at which stems already lying down are combed round to a new wind direction. A flat mat hides in the slow air at the ground, so it
        /// takes well over the wind that laid it; the flanks of a swath therefore keep the direction of the first gust and the middle that of the last.
        /// </summary>
        public float RelayRate(float speed) { if (LodgeMedian <= 0f) return 0f; float x = speed / LodgeMedian; return x <= 1.15f ? 0f : 0.25f * (x - 1.15f) * x * x; }
        /// <summary>
        /// 1/s at which cover and then soil is removed. Steep on purpose: transport starts at a threshold, grows with the cube of the wind and feeds
        /// itself, because what is torn loose scrubs the rest. A minute just above the threshold thins a field; two seconds under a subvortex bare it.
        /// </summary>
        public float ScourPace(float speed) { float x = speed / ScourOnset - 1f; return x <= 0f ? 0f : ScourRate * x * x * x; }

        /// <summary>Logistic fit to the normal distribution, within 0.01 everywhere.</summary>
        public static float NormalCdf(float z) => 1f / (1f + MathF.Exp(-1.702f * MathX.Clamp(z, -12f, 12f)));
    }
}
