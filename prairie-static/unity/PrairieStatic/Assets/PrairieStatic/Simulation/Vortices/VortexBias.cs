namespace PrairieStatic.Sim
{
    /// <summary>
    /// How a scenario's named tornado profile shifts the odds. These are ingredients (moisture, size, how often a rare companion
    /// is tried), never outcomes: every profile runs through the same equations and may still fail to deliver.
    /// </summary>
    internal struct VortexBias
    {
        /// <summary>Multipliers on the median peak strength, core radius and swirl of a new circulation.</summary>
        public float Strength, Core, Swirl;
        /// <summary>Multiplier on how much core radius and swirl scatter from one circulation to the next.</summary>
        public float Spread;
        /// <summary>Multiplier on how dry the ingested air is, and extra depth of dry patches at single heights.</summary>
        public float Dryness, Patch;
        /// <summary>Multipliers on the rate at which companions are tried.</summary>
        public float Satellite, Tube;
        /// <summary>Added to the odds that rotation aloft fails to connect to the ground.</summary>
        public float Elevated;
        /// <summary>No tornado may form.</summary>
        public bool Quiet;

        public static VortexBias For(string profile)
        {
            var b = new VortexBias { Strength = 1f, Core = 1f, Swirl = 1f, Spread = 1f, Dryness = 1f, Satellite = 1f, Tube = 1f };
            switch (profile)
            {
                case "multiple-vortex": b.Core = 2.8f; b.Swirl = 1.9f; b.Spread = 0.45f; b.Strength = 1.1f; break;
                case "satellite": b.Satellite = 90f; b.Strength = 1.2f; break;
                case "horizontal": b.Tube = 32f; break;
                case "gap": b.Dryness = 1.45f; b.Patch = 0.55f; break;
                case "elevated": b.Elevated = 0.95f; break;
                case "none": b.Quiet = true; break;
            }
            return b;
        }
    }
}
