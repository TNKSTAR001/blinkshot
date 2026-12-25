namespace PrairieStatic.Sim
{
    /// <summary>How wind acts on a component.</summary>
    internal enum AeroKind : byte
    {
        /// <summary>Hidden or negligible.</summary>
        None,
        /// <summary>Pressure on a wall panel: stagnation, side suction with a leading-edge peak, wake.</summary>
        Wall,
        /// <summary>Pressure on a roof panel: field, eave, rake, ridge and corner suction.</summary>
        Roof,
        /// <summary>Open on both sides: porch roofs, awnings, canopies. Coefficient is net of both faces.</summary>
        Canopy,
        /// <summary>Drag on a bar, post, tank or lattice: force along the wind, not along a face.</summary>
        Drag,
        /// <summary>Inside the building: loaded by pressure difference between rooms, and by wind once the shell is open.</summary>
        Interior
    }

    /// <summary>
    /// Where a panel lies on its wall or roof, worked out once from the geometry. A strip of width a (10 % of the least plan dimension or
    /// 0.4 h, at least 0.9 m, as in ASCE 7 components-and-cladding zones) along each free edge carries higher suction, but only when the wind
    /// comes across that edge. Fractions are the share of this panel's area inside each strip; for a rectangle the corner share is the product.
    /// </summary>
    internal struct AeroPatch
    {
        public AeroKind Kind;
        /// <summary>Horizontal unit vectors in structure space: A along the panel's width, B pointing from ridge to eave (roofs only).</summary>
        public Vec2 AxisA, AxisB;
        public float EdgeAPlus, EdgeAMinus, EdgeBPlus, EdgeBMinus;
        /// <summary>The -B edge is a ridge against another slope, not a free edge.</summary>
        public bool RidgeAtB;
        /// <summary>Share of the panel beyond the wall line, loaded from below by the wind stopped against the wall, and the side it hangs over.</summary>
        public float Overhang; public Vec2 OverhangDir;
        /// <summary>Drag: coefficient on ExposedArea. Canopy: peak net coefficient.</summary>
        public float Coefficient;
        /// <summary>Drag: long axis of the member, structure space; zero for compact shapes.</summary>
        public Vec3 MemberAxis;
    }

    internal enum JointRole : byte
    {
        /// <summary>A rests on or is held up by B.</summary>
        Support,
        /// <summary>Neighbours tied side by side; not a gravity support.</summary>
        Lateral,
        /// <summary>In-plane stiffness lent by cladding between two frames; exists only while its provider component does.</summary>
        Skin
    }

    /// <summary>
    /// What an archetype generator produces: the shared contract description plus what only the load solver needs. Everything here is
    /// immutable after Build and derived from the generator, so nothing of it is ever saved.
    /// </summary>
    internal sealed class StructureBlueprint
    {
        public StructureArchetype Archetype;
        public AeroPatch[] Aero;
        /// <summary>Component directly behind this layer (shingles - deck, siding - sheathing - framing), -1 when none. A covered layer takes no wind.</summary>
        public int[] Behind;
        /// <summary>Room on the outward (+Z) side of a panel, -1 for outdoors. Ceilings and partitions have rooms on both sides.</summary>
        public int[] FrontRoom;
        /// <summary>Per joint: what it does, the panel it depends on, radius of its fastener group (m) and how much softer than usual it is.</summary>
        public JointRole[] Roles; public int[] Provider; public float[] Radius, Give;
        /// <summary>Mean roof height, m: length scale for how far suction reaches downwind.</summary>
        public float MeanRoofHeight;
        /// <summary>-1 weak for its class .. +1 strong. Shifts the survey between the published lower and upper bound winds.</summary>
        public float ConstructionQuality;
        /// <summary>Level things fall to inside the footprint, m above grade (top of slab or first floor).</summary>
        public float FloorLevel;
        /// <summary>Walls that stand on the ground can be reached by flood water; bridges and towers are handled by their own shapes.</summary>
        public float[] RoomFloor;
    }
}
