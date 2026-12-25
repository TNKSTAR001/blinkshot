using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Turns forecast ingredients into a vertical profile and derives every index from it. Usable on its own, e.g. by the forecast
    /// screen, with no storm running.
    ///
    /// How the EnvironmentDef numbers are read:
    ///  - The surface parcel sets the mixed layer: dry adiabatic, nearly constant mixing ratio, topped just below its own LCL so the
    ///    layer never becomes saturated.
    ///  - The lid is the bottom of the warm, dry elevated mixed layer. Its warm nose sits at CapHeight. CapTemperature is measured at the top
    ///    of the capping layer, LidDepth above the nose, where storm air normally becomes buoyant for good; below that the lid air
    ///    follows LapseRate down to the nose. Each degree added to CapTemperature adds 30-45 J/kg of inhibition: 13 is breakable, 16 usually holds.
    ///  - LapseRate continues above the lid and eases off toward the tropopause.
    /// </summary>
    public static class SoundingBuilder
    {
        /// <summary>Depth of the capping layer above its warm nose, m. Together with the default EnvironmentDef this gives CIN near 40 J/kg.</summary>
        public const float LidDepth = 780f;
        /// <summary>Deviation of the right and left movers from the mean wind, m/s (Bunkers et al. 2000).</summary>
        public const float BunkersDeviation = 7.5f;

        // Backed 8 m/s surface wind under a strong southerly low-level jet, veering to west-south-west aloft: a classic late-spring
        // plains hodograph. Fitted so the right mover goes 13 m/s toward 075 deg with 0-1 km helicity near 285 m2/s2.
        static readonly float[] Hodograph =
        {
            10f, 155f, 8f,  250f, 161f, 13f,  500f, 169f, 16.5f,  1000f, 193f, 18.5f,  2000f, 221f, 17.5f,  3000f, 239f, 19f,
            6000f, 255f, 27f,  9000f, 254f, 36f,  12000f, 256f, 43f
        };
        /// <summary>Copy of the wind profile used when EnvironmentDef.Hodograph is empty: height m, from-direction deg, speed m/s triples.</summary>
        public static float[] DefaultHodograph() => (float[])Hodograph.Clone();

        public static Sounding Build(EnvironmentDef def, string name = null) => Column(def).ToSounding(name);

        internal static SoundingColumn Column(EnvironmentDef def)
        {
            def ??= new EnvironmentDef(); float[] h = def.Hodograph != null && def.Hodograph.Length >= 3 ? def.Hodograph : Hodograph;
            return new SoundingColumn(def, h);
        }
    }
}
