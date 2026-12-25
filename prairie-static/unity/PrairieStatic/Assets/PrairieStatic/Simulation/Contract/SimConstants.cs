namespace PrairieStatic.Sim
{
    /// <summary>Clock, physical constants and version numbers used everywhere.</summary>
    public static class SimConstants
    {
        /// <summary>Authoritative ticks per second. Rendering interpolates; nothing in the simulation reads frame time.</summary>
        public const int TickRate = 60;
        public const float TickDt = 1f / TickRate;
        /// <summary>Vehicle suspension and tyres run at TickRate * VehicleSubsteps.</summary>
        public const int VehicleSubsteps = 4;

        public const float Gravity = 9.81f;
        /// <summary>Dry-air gas constant, J/(kg K).</summary>
        public const float Rd = 287.05f;
        /// <summary>Specific heat of dry air at constant pressure, J/(kg K).</summary>
        public const float Cp = 1004.7f;
        public const float KelvinOffset = 273.15f;
        /// <summary>Typical near-surface density for the plains, kg/m3. Prefer AtmosphereSample.Density.</summary>
        public const float RhoSurface = 1.12f;
        public const float SpeedOfSound = 346f;

        /// <summary>Bump when saved data changes shape; add a migration in the same commit.</summary>
        public const int SaveVersion = 1;
    }
}
