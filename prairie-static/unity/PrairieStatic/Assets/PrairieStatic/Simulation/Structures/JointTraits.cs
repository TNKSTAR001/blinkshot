namespace PrairieStatic.Sim
{
    /// <summary>
    /// How each kind of fastening behaves between "tight" and "gone". Capacities live in ConnectionDef; this adds what a capacity alone
    /// does not say. Slip is the movement at which the joint reaches its capacity, so stiffness = capacity / slip: loads that arrive at a
    /// component are shared between its joints by this stiffness and by position, exactly as a nail or bolt group is worked by hand.
    /// Slips are typical test values (nail withdrawal 2-4 mm, bolts in wood 2-3 mm, welds and rivets well under 1 mm).
    /// </summary>
    internal readonly struct JointTraits
    {
        /// <summary>Movement at capacity along and across the axis, m.</summary>
        public readonly float SlipTension, SlipShear;
        /// <summary>Radius of gyration of the fastener group, m. Gives the joint its moment stiffness and converts a moment to pull-out.</summary>
        public readonly float Radius;
        /// <summary>Capacity when pushed together, as a multiple of pull-out capacity (bearing of wood on wood, a door against its stop).</summary>
        public readonly float Bearing;
        /// <summary>Default coefficient of variation and fatigue exponent.</summary>
        public readonly float Variability, Fatigue;

        JointTraits(float slipT, float slipS, float radius, float bearing, float cov, float fatigue) { SlipTension = slipT; SlipShear = slipS; Radius = radius; Bearing = bearing; Variability = cov; Fatigue = fatigue; }

        public static JointTraits Of(ConnectionKind kind)
        {
            switch (kind)
            {
                case ConnectionKind.CommonNail: return new JointTraits(0.003f, 0.005f, 0.10f, 12f, 0.22f, 8f);
                case ConnectionKind.RingShankNail: return new JointTraits(0.003f, 0.005f, 0.10f, 12f, 0.17f, 10f);
                case ConnectionKind.ToeNail: return new JointTraits(0.004f, 0.005f, 0.04f, 15f, 0.28f, 7f);
                case ConnectionKind.HurricaneClip: return new JointTraits(0.004f, 0.005f, 0.05f, 15f, 0.15f, 10f);
                case ConnectionKind.AnchorBolt: return new JointTraits(0.002f, 0.003f, 0.05f, 20f, 0.15f, 14f);
                case ConnectionKind.CutNail: return new JointTraits(0.003f, 0.004f, 0.05f, 20f, 0.32f, 8f);
                case ConnectionKind.Screw: return new JointTraits(0.003f, 0.004f, 0.08f, 10f, 0.20f, 7f);
                case ConnectionKind.Bolt: return new JointTraits(0.002f, 0.003f, 0.10f, 6f, 0.12f, 14f);
                case ConnectionKind.Weld: return new JointTraits(0.0006f, 0.0006f, 0.15f, 1.5f, 0.10f, 16f);
                case ConnectionKind.Rivet: return new JointTraits(0.0008f, 0.001f, 0.25f, 1.3f, 0.10f, 16f);
                case ConnectionKind.HingeLatch: return new JointTraits(0.008f, 0.006f, 0.35f, 1.6f, 0.22f, 8f);
                case ConnectionKind.GarageTrack: return new JointTraits(0.020f, 0.010f, 0.60f, 1.05f, 0.15f, 9f);
                case ConnectionKind.GlazingFrame: return new JointTraits(0.008f, 0.005f, 0.30f, 1.0f, 0.24f, 20f);
                case ConnectionKind.Staple: return new JointTraits(0.003f, 0.004f, 0.08f, 10f, 0.30f, 6f);
                case ConnectionKind.Mortar: return new JointTraits(0.0006f, 0.0006f, 0.20f, 400f, 0.28f, 14f);
                case ConnectionKind.Gravity: return new JointTraits(0.001f, 0.004f, 0.15f, 1000f, 0.10f, 20f);
                case ConnectionKind.PostEmbed: return new JointTraits(0.010f, 0.010f, 0.45f, 8f, 0.20f, 10f);
                case ConnectionKind.Strap: return new JointTraits(0.003f, 0.005f, 0.05f, 10f, 0.18f, 10f);
                case ConnectionKind.Pin: return new JointTraits(0.001f, 0.001f, 0.02f, 2f, 0.10f, 16f);
                case ConnectionKind.Cable: return new JointTraits(0.030f, 0.300f, 0.02f, 0.05f, 0.10f, 14f);
                default: return new JointTraits(0.003f, 0.005f, 0.10f, 5f, 0.2f, 8f);
            }
        }
        /// <summary>Plain name for logs and review text.</summary>
        public static string Describe(ConnectionKind kind)
        {
            switch (kind)
            {
                case ConnectionKind.CommonNail: return "nails"; case ConnectionKind.RingShankNail: return "ring-shank nails"; case ConnectionKind.ToeNail: return "toe-nails";
                case ConnectionKind.HurricaneClip: return "hurricane clip"; case ConnectionKind.AnchorBolt: return "anchor bolt"; case ConnectionKind.CutNail: return "cut nails";
                case ConnectionKind.Screw: return "screws"; case ConnectionKind.Bolt: return "bolts"; case ConnectionKind.Weld: return "weld"; case ConnectionKind.Rivet: return "rivets";
                case ConnectionKind.HingeLatch: return "hinges and latch"; case ConnectionKind.GarageTrack: return "door track"; case ConnectionKind.GlazingFrame: return "glazing";
                case ConnectionKind.Staple: return "staples"; case ConnectionKind.Mortar: return "mortar joint"; case ConnectionKind.Gravity: return "bearing"; case ConnectionKind.PostEmbed: return "post footing";
                case ConnectionKind.Strap: return "tie strap"; case ConnectionKind.Pin: return "pin"; case ConnectionKind.Cable: return "cable"; default: return "joint";
            }
        }
    }
}
