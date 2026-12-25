namespace PrairieStatic.Sim
{
    /// <summary>
    /// What feeds and holds an upright vortex this tick. VortexSystem fills it from the storm cell, from the parent vortex or from
    /// the request that made it; the column model does not know or care which.
    /// </summary>
    internal struct VortexDrive
    {
        /// <summary>0 to about 1.2: share of the rotation the circulation needs to hold its own peak.</summary>
        public float Feed;
        /// <summary>
        /// Rate at which the parent lets go of the foot and of the top, 1/s. An occluding storm releases the foot first: the top
        /// stays under the old updraft and is carried off with it.
        /// </summary>
        public float Release, ReleaseHigh;
        /// <summary>Centre the foot belongs to and centre at cloud base, with their velocities.</summary>
        public double LowX, LowZ, HighX, HighZ; public float LowVX, LowVZ, HighVX, HighVZ;
        /// <summary>Where the two ends drift once the parent has let go, m/s.</summary>
        public float FreeLowX, FreeLowZ, FreeHighX, FreeHighZ;
        /// <summary>Height of the cloud base, how far a wall cloud lowers the condensation level, and the depth of the vortex's top node, m above ground.</summary>
        public float CloudBase, Lowering, Top;
        /// <summary>Pressure already missing in the parent circulation, Pa.</summary>
        public float AmbientDeficit;
        /// <summary>Angular rate at which the foot circles the centre it belongs to, rad/s.</summary>
        public float OrbitRate;
        public float RainWrap;
    }
}
