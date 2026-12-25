namespace PrairieStatic.Sim.Landscape
{
    /// <summary>What a blow does to a wood pole, for everything that can hit one.</summary>
    internal static class PoleImpact
    {
        /// <summary>
        /// Energy that snaps a sound pole 28 cm thick when it is struck well above the ground, J. The wood itself stores about 4 kJ in bending
        /// before it breaks; crushing and setting ten metres of pole in motion takes the rest. Grows with the volume of wood at the break.
        /// </summary>
        const float SnapEnergy = 18e3f;
        public static float MomentRatio(float energy, float diameter) => energy <= 0f ? 0f : System.MathF.Sqrt(energy / (SnapEnergy * MathX.Cube(System.MathF.Max(0.1f, diameter) / 0.28f)));
        public static float MomentRatio(float energy, DistrictDef district, int node)
        {
            var nodes = district?.PowerNodes; if (nodes != null) for (int i = 0; i < nodes.Length; i++) if (nodes[i].Id == node) return MomentRatio(energy, nodes[i].ButtDiameter > 0f ? nodes[i].ButtDiameter : 0.28f); return 0f;
        }
    }
}
